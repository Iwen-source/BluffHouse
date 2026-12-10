"""以签字灰模为基准制作 WAL 彩模、UV 及 Unity URP 贴图。"""

import argparse
import hashlib
import math
from pathlib import Path
import struct
import sys
import zlib

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_wal_ref_v2 as clay
from m2a_wal_body_limbs import Surface
from m1_wal_blockout import interpolate

TAU = math.tau
SETS = ("HeadHand", "BodyOutfit")
DENSITY = {"HeadHand": 4096, "BodyOutfit": 2048}
PART = {name: i for i, name in enumerate(
    ("Skin", "Face", "Fingers", "Nail", "Eye", "Mustache", "Ivory", "Fur",
     "Leather", "Brass", "Hat", "Wood", "Iron"), 1)}
CAMERAS = (("front", 0), ("side", 90), ("34", -35), ("back", 180), ("head_hand", -25))


def collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def skin_signature(obj):
    mesh = obj.data
    nail = mesh.attributes.get("wal_nail_id")
    stream = hashlib.sha256()
    for v in mesh.vertices:
        stream.update(struct.pack("<3f", *v.co))
        for group in v.groups:
            stream.update(struct.pack("<If", group.group, group.weight))
        stream.update(b"|")
    for p in mesh.polygons:
        stream.update(struct.pack(f"<I{len(p.vertices)}I", len(p.vertices), *p.vertices))
    if nail:
        stream.update(bytes(item.value for item in nail.data))
    stream.update(repr(tuple(tuple(row) for row in obj.matrix_world)).encode())
    return stream.hexdigest()


def hat(col, material, skull):
    """帽冠沿头顶射线外扩，卷边与帽身共用封闭网格。"""
    tree = clay.trees(skull)[2]
    anchor = Vector((0, -.044, 1.619))
    surface = Surface()
    n = 56
    profile = ((0, .007), (.025, .015), (.079, .027), (.193, .031), (.250, .028),
               (.275, .018), (.345, .033), (.46, .050), (.58, .061), (.70, .067),
               (.80, .069), (.90, .066), (.966, .061))
    rows = [(t, d) for t,d in profile] + [(t, .005) for t,_ in profile[::-1]]
    first = previous = None
    for t, thickness in rows:
        points = []
        for j in range(n):
            a = TAU*j/n
            hem = 1.035 + .207*(1-math.cos(a))/2 + .025*math.sin(a)
            polar = hem*(1-t)
            ray = Vector((math.sin(polar)*math.sin(a), -math.sin(polar)*math.cos(a),
                          math.cos(polar)))
            hit, _, _, _ = tree.ray_cast(anchor, ray)
            if hit is None:
                raise RuntimeError("帽檐射线未与颅顶相交")
            knit = .0018*math.cos(36*a) * min(1, 4*(1-t))
            extra = knit if thickness > .01 else 0
            point = hit + ray*(thickness+extra)
            point.y += max(0, thickness-.007)*.50*t
            points.append(point)
        rim = surface.ring(points)
        if first is None:
            first = rim
        if previous is not None and t == .966 and thickness == .005:
            # 顶部的外冠和里衬分别收平，中间保留空气层。
            surface.cap(previous, lift=.002)
            surface.cap(rim, lift=.001)
        elif previous is not None:
            surface.bridge(previous, rim)
        previous = rim
    surface.bridge(previous, first)
    return clay.mesh_object("WAL_Sailor_Cap", surface, col, material)


def radial_mesh(name, center, rows, n, col, mat, flute=None):
    surf = Surface()
    loops = []
    for z, radius in rows:
        points = []
        for j in range(n):
            a = TAU*j/n
            r = radius + (flute(z, radius, a) if flute is not None else 0)
            points.append((center.x+r*math.sin(a), center.y+r*math.cos(a), center.z+z))
        loops.append(surf.ring(points))
    for a,b in zip(loops, loops[1:]):
        surf.bridge(a,b)
    surf.cap(loops[0])
    surf.cap(loops[-1])
    return clay.mesh_object(name, surf, col, mat)


def hollow_band(name, center, z, r, h, col, mat):
    profile = ((-.5,-.001), (-.47,.004), (-.32,.006), (.32,.006),
               (.47,.004), (.5,-.001), (.38,-.003), (-.38,-.003))
    rows = []
    for t,w in profile:
        rows.append([(center.x+(r+w)*math.sin(TAU*j/48), center.y+(r+w)*math.cos(TAU*j/48),
                      center.z+z+h*t) for j in range(48)])
    return clay.mesh_object(name, clay.shell(rows, True), col, mat)


def tube(name, path, radii, section, col, mat, loop=False):
    surf = Surface()
    rings = []
    pts = [Vector(p) for p in path]
    for i,p in enumerate(pts):
        tangent = ((pts[(i+1)%len(pts)]-pts[i-1]) if loop else
                   (pts[min(i+1,len(pts)-1)]-pts[max(0,i-1)])).normalized()
        axis = tangent.cross(Vector((0,1,0))).normalized()
        cross = tangent.cross(axis)
        rings.append(surf.ring([p+radii[i]*(axis*math.cos(TAU*j/section)
                                  + cross*math.sin(TAU*j/section)) for j in range(section)]))
    for a,b in zip(rings,rings[1:]):
        surf.bridge(a,b)
    if loop:
        surf.bridge(rings[-1],rings[0])
    else:
        surf.cap(rings[0])
        surf.cap(rings[-1])
    return clay.mesh_object(name, surf, col, mat)


def tankard(col, belt_col, material):
    # 人物右后腰位置，木壶根节点可整体隐藏或单独绑定。
    c = Vector((-.522,.372,.545))
    bottom = ((-.123,.067), (-.121,.083), (-.114,.097), (-.098,.102), (-.072,.110),
              (-.050,.113), (.000,.115), (.050,.112), (.081,.107), (.113,.102),
              (.128,.101), (.134,.096), (.135,.089), (.129,.084), (.111,.083),
              (.037,.090), (-.034,.090), (-.087,.086), (-.098,.077), (-.102,.065))

    def stave(z, r, angle):
        groove = max(0, math.cos(angle*12))**20
        edge = min(1., max(0., (r-.092)/.010))
        return -.0032 * groove * edge + .0012*edge*math.sin(12*angle+.8)

    vessel = radial_mesh("WAL_Tankard_Staves",c,bottom,72,col,material,stave)
    bands = [hollow_band(f"WAL_Tankard_Iron_{suffix}",c,z,r,.027,col,material)
             for suffix,z,r in (("Lower",-.080,.120),("Upper",.088,.116))]
    handle_path = [(c.x-.141-.060*math.sin(math.pi*j/23), c.y+.009,
                    c.z+.086*math.cos(math.pi*j/23)) for j in range(24)]
    handle = tube("WAL_Tankard_Handle",handle_path,[.014]*len(handle_path),12,col,material)
    root = bpy.data.objects.new("WAL_Tankard_Detachable", None)
    col.objects.link(root)
    root.location = c
    root.empty_display_size = .065
    root.empty_display_type = "PLAIN_AXES"
    bpy.context.view_layer.update()
    for obj in [vessel,*bands,handle]:
        obj.parent = root
        obj.matrix_parent_inverse = root.matrix_world.inverted()
    root["Wear position"] = "Right rear belt / removable as a unit"

    path = []
    for j in range(32):
        a = TAU*j/32
        path.append((-.411+.022*math.cos(a), .283+.022*math.cos(a), .683+.033*math.sin(a)))
    tube("WAL_Belt_Tankard_Hanger",path,[.006]*len(path),12,belt_col,material,loop=True)
    return root


def classify(obj, face, hand_ids):
    name = obj.name
    if name == "WAL_Body_Hands":
        mesh = obj.data
        if mesh.attributes["wal_nail_id"].data[face.index].value:
            return "HeadHand", "Nail"
        if all(v in hand_ids for v in face.vertices):
            return "HeadHand", "Fingers"
        return "BodyOutfit", "Skin"
    for token,group,kind in (
        ("Head_Sculpt","HeadHand","Face"),("Eye_","HeadHand","Eye"),
        ("Mustache","HeadHand","Mustache"),("Tusk","HeadHand","Ivory"),
        ("Fur_","BodyOutfit","Fur"),("Wide_Belt","BodyOutfit","Leather"),
        ("Buckle","BodyOutfit","Brass"),("Anchor_Relief","BodyOutfit","Brass"),
        ("Bracer","BodyOutfit","Brass"),("Sailor","BodyOutfit","Hat"),
        ("Iron","BodyOutfit","Iron"),("Hanger","BodyOutfit","Iron"),
        ("Tankard","BodyOutfit","Wood")):
        if token in name:
            return group, kind
    raise ValueError(name)


def unwrap(model):
    by_atlas = {name: [] for name in SETS}
    for obj in model:
        skin = obj.data
        skin.uv_layers.new(name="UVMap")
        digits = {g.index for g in obj.vertex_groups if g.name.startswith("hand_")}
        hand_ids = {v.index for v in skin.vertices if any(g.group in digits for g in v.groups)}
        for face in skin.polygons:
            group, kind = classify(obj,face,hand_ids)
            by_atlas[group].append((obj, face.index, PART[kind]))

    # 两张贴图共享一份全局无重叠的 UV0。材质边界在临时副本中切开，
    # 给每张图的边缘留出独立扩色空间，同时保留游戏网格的连续拓扑。
    entries = [(group, obj, i) for group, faces in by_atlas.items() for obj,i,_ in faces]
    coords, faces, indices = [], [], {}
    for group,obj,i in entries:
        ids = []
        for v in obj.data.polygons[i].vertices:
            key = (group,obj.name,v)
            if key not in indices:
                indices[key] = len(coords)
                density = 1.72 if group == "HeadHand" else 1.0
                coords.append((obj.matrix_world @ obj.data.vertices[v].co)*density)
            ids.append(indices[key])
        faces.append(ids)
    mesh = bpy.data.meshes.new("WAL_UV0_Work")
    mesh.from_pydata(coords, [], faces)
    mesh.update()
    work = bpy.data.objects.new(mesh.name, mesh)
    bpy.context.scene.collection.objects.link(work)
    for obj in bpy.context.selected_objects:
        obj.select_set(False)
    work.select_set(True)
    bpy.context.view_layer.objects.active = work
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(55), island_margin=.004,
                             area_weight=.18, scale_to_bounds=False)
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True, rotate_method="CARDINAL", scale=True,
                            shape_method="CONCAVE", margin_method="FRACTION", margin=.0042)
    bpy.ops.object.mode_set(mode="OBJECT")
    uv = mesh.uv_layers.active.uv
    for p,(_,obj,i) in zip(mesh.polygons,entries):
        out = obj.data.uv_layers.active.uv
        for a,b in zip(p.loop_indices,obj.data.polygons[i].loop_indices):
            out[b].vector = uv[a].vector
    bpy.data.objects.remove(work, do_unlink=True)
    bpy.data.meshes.remove(mesh)
    return by_atlas


def geometry_audit(model):
    arrays = []
    nonmanifold = degenerate = self_intersections = cross_intersections = total = 0
    vertices = []
    triangles = []
    for obj in model:
        mesh = obj.data
        mesh.calc_loop_triangles()
        points = [obj.matrix_world @ v.co for v in mesh.vertices]
        indices = [tuple(t.vertices) for t in mesh.loop_triangles]
        triangles.extend(tuple(i+len(vertices) for i in tri) for tri in indices)
        vertices.extend(points)
        checked = bmesh.new()
        checked.from_mesh(mesh)
        nm = sum(not e.is_manifold for e in checked.edges)
        broken = sum(not v.is_manifold for v in checked.verts) + sum(
            f.calc_area() <= 1e-10 for f in checked.faces)
        checked.free()
        trimmed = []
        for tri in indices:
            a,b,c = [points[i] for i in tri]
            middle = (a+b+c)/3
            trimmed.extend(p.lerp(middle,.0004) for p in (a,b,c))
        tree = BVHTree.FromPolygons(trimmed,[(i,i+1,i+2) for i in range(0,len(trimmed),3)],
                                   all_triangles=True)
        self_pairs = [(a,b) for a,b in tree.overlap(tree) if a<b]
        nonmanifold += nm
        degenerate += broken
        self_intersections += len(self_pairs)
        total += len(indices)
        print(f"WAL_COLOR_PART {obj.name} tris={len(indices)} nonmanifold={nm} "
              f"degenerate_or_nonmanifold_vertices={broken} self_pairs={len(self_pairs)}")
        arrays.append((obj.name,tree,trimmed))
    for i,(name,tree,points) in enumerate(arrays):
        for other,peer,_ in arrays[i+1:]:
            hits = tree.overlap(peer)
            if hits:
                print(f"WAL_COLOR_CROSS {name}/{other} pairs={len(hits)} "
                      f"sample={tuple(round(v,4) for v in points[3*hits[0][0]])}")
                cross_intersections += len(hits)
    print(f"WAL_COLOR_AUDIT objects={len(model)} tris={total} nonmanifold_edges={nonmanifold} "
          f"degenerate_or_nonmanifold_vertices={degenerate} self_pairs={self_intersections} "
          f"cross_pairs={cross_intersections}",flush=True)
    if nonmanifold or degenerate or self_intersections or cross_intersections:
        raise RuntimeError("彩模几何审计失败")
    return BVHTree.FromPolygons(vertices,triangles,all_triangles=True)


def triangle_tables(entries):
    uv, xyz, kind, norms, owner, tangent_basis = [], [], [], [], [], []
    tags = {(o.name,i): part for o,i,part in entries}
    for obj in dict.fromkeys(o for o,_,_ in entries):
        mesh = obj.data
        mesh.calc_loop_triangles()
        tex = mesh.uv_layers.active.uv
        mesh.calc_tangents(uvmap="UVMap")
        coords = [tuple(obj.matrix_world @ v.co) for v in mesh.vertices]
        rotation = obj.matrix_world.to_3x3()
        normal = [tuple((rotation @ v.vector).normalized()) for v in mesh.corner_normals]
        tangents = [(*tuple((rotation @ corner.tangent).normalized()), corner.bitangent_sign)
                    for corner in mesh.loops]
        for t in mesh.loop_triangles:
            part = tags.get((obj.name,t.polygon_index))
            if part:
                uv.append([tuple(tex[j].vector) for j in t.loops])
                xyz.append([coords[j] for j in t.vertices])
                norms.append([normal[j] for j in t.loops])
                tangent_basis.append([tangents[j] for j in t.loops])
                kind.append(part)
                owner.append((obj.name,t.polygon_index,tuple(t.vertices)))
    return np.array(uv), np.array(xyz,dtype=np.float32), np.array(kind), np.array(norms,dtype=np.float32), owner, np.array(tangent_basis,dtype=np.float32)


def check_uv(uv, group, owners):
    def cross(a,b):
        return a[...,0]*b[...,1]-a[...,1]*b[...,0]

    e = uv[:,1]-uv[:,0]
    f = uv[:,2]-uv[:,0]
    signed = cross(e,f)
    bad = np.flatnonzero(np.abs(signed)<1e-12)
    outside = int(np.count_nonzero((uv < -1e-7) | (uv > 1+1e-7)))
    if len(bad) or outside:
        raise RuntimeError(f"{group} 退化UV={len(bad)} 越界坐标={outside} {[(owners[i],uv[i]) for i in bad[:4]]}")
    uv = uv.copy()
    uv[signed<0] = uv[signed<0][:,[0,2,1]]
    points = [Vector((x,y,0)) for u in uv for x,y in u]
    tree = BVHTree.FromPolygons(points,[(j,j+1,j+2) for j in range(0,len(points),3)],
                               all_triangles=True)
    pairs = np.asarray([(a,b) for a,b in tree.overlap(tree) if a<b],dtype=np.int32)
    count = 0
    if len(pairs):
        p,q = uv[pairs[:,0]],uv[pairs[:,1]]

        def separates(a,b):
            edges = np.roll(a,-1,axis=1)-a
            delta = b[:,None,:,:]-a[:,:,None,:]
            return np.any(np.max(cross(edges[:,:,None,:],delta),axis=2) <= 1e-11,axis=1)

        overlap = ~(separates(p,q)|separates(q,p))
        count = int(overlap.sum())
        for a,b in pairs[overlap][:10]:
            print(f"WAL_COLOR_UV_OVERLAP {group} {owners[a]} / {owners[b]}")
    print(f"WAL_COLOR_UV {group} triangles={len(uv)} area={abs(signed).sum()/2:.4f} "
          f"overlap={count} out_of_bounds={outside} degenerate={len(bad)}",flush=True)
    if count:
        raise RuntimeError(f"{group} 有正面积 UV 重叠")


def setup(args):
    bpy.ops.wm.open_mainfile(filepath=str(args.characters/"CH01_WAL_ref_v2.blend"),load_ui=False)
    scene = bpy.context.scene
    scene.name = "CH01_WAL_Original_Port_Tavern_PBR"
    approved = [o for o in scene.objects if o.type=="MESH"]
    baseline = {o.name:skin_signature(o) for o in approved}
    base_material = bpy.data.materials[0]
    hat(collection("Acc_Hat"),base_material,bpy.data.objects["WAL_Head_Sculpt"])
    tankard(collection("Prop_Tankard"),bpy.data.collections["Acc_BeltAnchor"],base_material)
    bpy.context.view_layer.update()
    model = [o for o in scene.objects if o.type=="MESH"]
    if any(skin_signature(o)!=baseline[o.name] for o in approved):
        raise RuntimeError("签字网格发生变化")
    print(f"WAL_COLOR_BASELINE meshes={len(approved)} vertex_topology_transform_exact=1",flush=True)
    return scene, model, baseline


def clamp(x):
    return np.clip(x,0,1)


def smooth(x):
    t = clamp(x)
    return t*t*(3-2*t)


def grain(p,f):
    x,y,z = (p*f).T
    return (.46*np.sin(x*1.23+y*.76-z*.58 + .64*np.sin(z*.89+x*.27))
            + .32*np.sin(z*1.19-y*.95+x*.44 + .85*np.cos(x*.51+y*.32))
            + .22*np.cos(y*1.78+z*.53-x*.64))


def textile(p,part):
    x,y,z = p.T
    if part == PART["Hat"]:
        a = np.arctan2(x,-y-.044)
        stitch = 94*a + 1.55*np.sin(z*550 + 2.7*np.sin(a*47))
        cuff = np.sin(72*a) * np.exp(-((z-1.762)/.054)**4)
        return .00056*(.67*np.cos(stitch)+.43*cuff+.3*grain(p,390))
    if part == PART["Fur"]:
        a = np.arctan2(x,-y+.08)
        flow = 220*a + 26*z + 1.65*np.sin(43*a-61*z)
        return .00150*(.55*np.sin(flow)+.28*np.sin(2.43*flow+2*z)+.21*grain(p,370))
    if part == PART["Mustache"]:
        flow = 391*z + 102*abs(x) - 53*y + 1.45*np.sin(56*abs(x)+45*z)
        return .00145*(.63*np.sin(flow)+.30*np.sin(3.15*flow)+.12*grain(p,430))
    if part == PART["Wood"]:
        a = np.arctan2(x+.522,y-.372)
        vein = 107*a + 7*z + 1.4*np.sin(z*21+a*15) + .61*np.sin(46*z+9*a)
        return .00105*(.67*np.sin(vein)+.32*np.sin(3.47*vein)+.25*grain(p,170))
    if part in (PART["Ivory"],PART["Nail"]):
        return .00070*(.64*np.sin(290*x+320*y+2.2*np.sin(z*38))+.38*grain(p,220))
    if part in (PART["Brass"],PART["Iron"]):
        return .00048*(.7*grain(p,195)+.3*grain(p,410))
    return .00049*(.60*grain(p,176)+.27*grain(p,369)+.13*grain(p,660))


def shades(p, normal, occlusion, part):
    """色值以 sRGB 调色，粗糙度、金属度和遮蔽按线性通道输出。"""
    x,y,z = p.T
    noise = grain(p,26)
    detail = grain(p,115)
    wear = smooth((grain(p,62)+.58)/1.10)
    height = textile(p,part)
    color = np.empty((len(p),3),np.float32)
    rough = np.full(len(p),.56,np.float32)
    metal = np.zeros(len(p),np.float32)
    ao = occlusion.copy()
    if part in (PART["Skin"],PART["Face"],PART["Fingers"]):
        warm = clamp((.27+.24*noise+.26*(-normal[:,1])+.10*np.cos(z*8)))
        color[:] = (61,67,71)
        color += warm[:,None]*np.array((39,26,15))
        color += (noise*12 + detail*3)[:,None]
        dark_spot = smooth((grain(p,72)-.32)/.60)
        color -= dark_spot[:,None]*np.array((10,9,8))
        rough = np.clip(.55+.06*noise+.014*detail,.48,.62)
        if part == PART["Face"]:
            u = abs(x)
            front = smooth((-y-.13)/.14)
            nose = np.exp(-((u-.039)/.096)**2-((z-1.583)/.042)**2) * front
            eyelid = np.exp(-((u-.127)/.080)**2-((z-1.649)/.044)**2)*front
            lips = np.exp(-(u/.165)**2-((z-(1.429+.26*u-.69*u*u))/.027)**2)*front
            blush = clamp(.85*nose+.82*eyelid+.72*lips)
            color += blush[:,None]*np.array((47,15,9))
            nasal = np.exp(-((u-.054)/.027)**2-((z-1.582)/.022)**2)*front
            wet = smooth((np.maximum(nasal,lips)-.22)/.49)
            rough = rough*(1-wet)+(.23+.03*detail)*wet
            ao -= .10*np.exp(-((u-.127)/.082)**2-((z-1.654)/.039)**2)*front
        if part == PART["Fingers"]:
            knuckle = (.54+.46*np.cos(55*z+2.7*abs(x))) * smooth((.82-z)/.159)
            color += knuckle[:,None]*np.array((34,11,6))
        ao -= smooth((detail-.08)/.75)*.045
    elif part == PART["Eye"]:
        u = abs(x)-.126
        v = z-1.649-.13*(abs(x)-.127)
        r = np.sqrt((u/.021)**2+(v/.018)**2)
        theta = np.arctan2(v/.018,u/.021)
        iris = 1-smooth((r-.77)/.27)
        pupil = 1-smooth((r-.32)/.14)
        radial = .48+.26*np.sin(14*theta+15*r)+.24*np.sin(27*theta-10*r)
        iris_color = np.array((65,51,38))+radial[:,None]*np.array((51,36,16))
        color[:] = (213,202,182)
        eye_edge = smooth((np.sqrt((u/.054)**2+(v/.024)**2)-.67)/.35)
        color -= eye_edge[:,None]*np.array((85,91,79))
        color = color*(1-iris[:,None])+iris[:,None]*iris_color
        color = color*(1-pupil[:,None])+pupil[:,None]*np.array((27,28,29))
        rough = .062+.017*noise
        height *= .03
    elif part in (PART["Ivory"],PART["Nail"]):
        color[:] = (192,169,129) if part==PART["Ivory"] else (92,76,65)
        fade = smooth((1.44-z)/.19) if part==PART["Ivory"] else .37+.19*noise
        color += fade[:,None]*np.array((42,45,43))
        color += (grain(p,85)*7+detail*4)[:,None]
        rough = .39+.11*noise if part==PART["Ivory"] else .47+.07*noise
    elif part == PART["Fur"]:
        color[:] = (181,164,135)
        color += (22*noise+7700*height)[:,None] * np.array((1,.88,.75))
        color += (33*smooth((1.33-z)/.184))[:,None]
        rough = .83+.08*detail
        ao -= smooth((-height+.00015)*310)*.16
    elif part == PART["Mustache"]:
        color[:] = (72,66,59)
        color += (16*noise+11000*height)[:,None]
        color += (.59+.41*np.sin(113*z+40*x+3*noise))[:,None]*np.array((30,27,23))
        rough = .78+.10*detail
        ao -= smooth(-height*610)*.17
    elif part in (PART["Leather"],PART["Hat"]):
        color[:] = (37,40,43) if part==PART["Hat"] else (43,46,49)
        fade = 10*noise + (7300 if part==PART["Hat"] else 4200)*height
        color += fade[:,None]
        if part==PART["Leather"]:
            color += (15*smooth((normal[:,2]-.25)*1.72))[:,None]*np.array((1,.85,.72))
        rough = .78+.08*noise if part==PART["Hat"] else .68+.10*noise
    elif part == PART["Brass"]:
        edge = smooth((abs(normal[:,2])-.28)/.72)
        oxide = smooth((.15-noise+(.88-ao)*.9)/.88)
        color[:] = (181,139,66)
        color += edge[:,None]*np.array((48,48,31))
        color -= oxide[:,None]*np.array((93,68,35))
        color += (11*detail)[:,None]
        metal = .89+.066*wear
        rough = np.clip(.25+.17*oxide+.06*(1-edge),.22,.42)
    elif part == PART["Iron"]:
        color[:] = (70,72,72)
        color += (12*noise+15*wear+18*abs(normal[:,2]))[:,None]
        metal = .79+.09*wear
        rough = .60+.06*noise
    elif part == PART["Wood"]:
        a = np.arctan2(x+.522,y-.372)
        stave = np.cos(np.floor((a+math.pi)/TAU*12)*7.11)
        color[:] = (89,72,54)
        color += (13*stave+12*noise+14000*height)[:,None]*np.array((1,.85,.68))
        rough = .72+.10*noise
        ao -= smooth(-height*580)*.10
    return color,rough,metal,ao


def occlusion_vertices(model, tree):
    result = {}
    for obj in model:
        samples = []
        for vertex in obj.data.vertices:
            p = obj.matrix_world @ vertex.co
            n = (obj.matrix_world.to_3x3() @ vertex.normal).normalized()
            t = n.cross(Vector((0,0,1)) if abs(n.z)<.93 else Vector((1,0,0))).normalized()
            b = n.cross(t)
            total = 0.0
            for j in range(12):
                a = j*2.399963
                r = math.sqrt((j+.5)/12)
                direction = n*math.sqrt(1-r*r)+r*(t*math.cos(a)+b*math.sin(a))
                _,_,_,d = tree.ray_cast(p+.0020*n,direction,.105)
                if d is not None:
                    total += (1-d/.105)**1.2
            samples.append(max(.34,1-.69*total/12))
        result[obj.name] = np.array(samples,dtype=np.float32)
    return result


def png(path,array):
    channels = array.shape[2]
    # 在底部朝上的 UV 栅格与文件的顶部首行之间翻转，像素直接写入 PNG。
    def chunk(key,data):
        return struct.pack(">I",len(data))+key+data+struct.pack(">I",zlib.crc32(key+data))

    height,width,_ = array.shape
    header = struct.pack(">2I5B",width,height,8,6 if channels==4 else 2,0,0,0)
    filtered = np.empty((height,width*channels+1),np.uint8)
    filtered[:,0] = 1
    filtered[:,1:channels+1] = array[::-1,0]
    filtered[:,channels+1:] = (array[::-1,1:]-array[::-1,:-1]).reshape(height,-1)
    with path.open("wb") as file:
        file.write(b"\x89PNG\r\n\x1a\n")
        file.write(chunk(b"IHDR",header))
        file.write(chunk(b"IDAT",zlib.compress(memoryview(filtered),5)))
        file.write(chunk(b"IEND",b""))


def raster_ids(uv,size):
    image = np.full((size,size),-1,np.int32)
    for i,(p,q,r) in enumerate(uv*size):
        min_x,min_y = np.maximum(0,np.floor(np.minimum(np.minimum(p,q),r))).astype(int)
        max_x,max_y = np.minimum(size,np.ceil(np.maximum(np.maximum(p,q),r))).astype(int)
        if min_x>=max_x or min_y>=max_y:
            continue
        x = np.arange(min_x,max_x,dtype=np.float32)[None,:]+.5-p[0]
        y = np.arange(min_y,max_y,dtype=np.float32)[:,None]+.5-p[1]
        a,b = q-p,r-p
        determinant = a[0]*b[1]-a[1]*b[0]
        u = (x*b[1]-y*b[0])/determinant
        v = (a[0]*y-a[1]*x)/determinant
        inside = (u>=-1e-6)&(v>=-1e-6)&(u+v<=1+1e-6)
        image[min_y:max_y,min_x:max_x][inside] = i
    return image


def pads(filled,width):
    index = np.arange(filled.size,dtype=np.int32).reshape(filled.shape)
    index[~filled] = -1
    for _ in range(width):
        for dst,src in ((index[1:],index[:-1]), (index[:-1],index[1:]),
                        (index[:,1:],index[:,:-1]), (index[:,:-1],index[:,1:])):
            missing = (dst<0)&(src>=0)
            dst[missing] = src[missing]
    grow = (~filled)&(index>=0)
    return grow,index[grow]


def bake(group,tables,ao,folder,size):
    uv, pos, parts, normals, owners, tangents = tables
    atlas = raster_ids(uv,size)
    color = np.full((size,size,3),43,np.uint8)
    normal = np.full((size,size,3),128,np.uint8)
    normal[:,:,2] = 255
    mask = np.zeros((size,size,4),np.uint8)
    mask[:,:,1:3] = 255
    mask[:,:,3] = 114
    occ = np.array([ao[name][list(ia)] for name,_,ia in owners])
    px = uv.astype(np.float32)*size
    e,f = px[:,1]-px[:,0],px[:,2]-px[:,0]
    det = e[:,0]*f[:,1]-e[:,1]*f[:,0]
    for start in range(0,size,96):
        part = atlas[start:start+96]
        yy, xx = np.nonzero(part>=0)
        yy += start
        t = atlas[yy,xx]
        delta_x,delta_y = xx+.5-px[t,0,0], yy+.5-px[t,0,1]
        u = ((delta_x*f[t,1]-delta_y*f[t,0])/det[t]).astype(np.float32)
        v = ((e[t,0]*delta_y-e[t,1]*delta_x)/det[t]).astype(np.float32)
        weights = np.stack((1-u-v,u,v),axis=1)

        def interpolate_tri(values):
            return (values[t]*weights[:,:,None]).sum(axis=1)

        source = interpolate_tri(pos)
        n = interpolate_tri(normals)
        n /= np.maximum(1e-9,np.linalg.norm(n,axis=1,keepdims=True))
        basis = interpolate_tri(tangents)
        tangent = basis[:,:3]-n*(basis[:,:3]*n).sum(axis=1,keepdims=True)
        tangent /= np.maximum(1e-9,np.linalg.norm(tangent,axis=1,keepdims=True))
        bitangent = np.cross(n,tangent)
        bitangent *= np.where(basis[:,3,None]<0,-1,1)
        socc = (occ[t]*weights).sum(axis=1)
        for tag in np.unique(parts[t]):
            pick = parts[t]==tag
            p = source[pick]
            c,r,m,o = shades(p,n[pick],socc[pick],tag)
            h = .00058
            dx = tangent[pick]*h
            dy = bitangent[pick]*h
            bx = -(textile(p+dx,tag)-textile(p-dx,tag))/(2*h)
            by = -(textile(p+dy,tag)-textile(p-dy,tag))/(2*h)
            nb = np.stack((bx,by,np.full(len(p),1)),axis=1)
            nb /= np.linalg.norm(nb,axis=1,keepdims=True)
            coords = yy[pick],xx[pick]
            color[coords] = np.rint(np.clip(c,0,255)).astype(np.uint8)
            normal[coords] = np.rint((nb*.5+.5)*255).astype(np.uint8)
            mask[coords] = (np.stack((clamp(m),clamp(o),np.ones(len(m)),1-clamp(r)),axis=1)*255+.5).astype(np.uint8)
    pad,index = pads(atlas>=0,max(3,round(size*.00375)))
    files = {}
    for label,data in (("BaseColor",color),("Normal",normal),("Mask",mask)):
        path = folder / f"T_CHR_WAL_{group}_{label}.png"
        data[pad] = data.reshape(-1,data.shape[2])[index]
        png(path,data)
        files[label] = path
    print(f"WAL_COLOR_TEXTURE {group} dimension={size} covered_texels={int(np.count_nonzero(atlas>=0))} files=3",flush=True)
    return files


def install_material(group, files, faces):
    material = bpy.data.materials.new(f"MAT_CHR_WAL_{group}")
    material.diffuse_color = (.22,.18,.15,1)
    tree = material.node_tree
    shader = next(n for n in tree.nodes if n.type=="BSDF_PRINCIPLED")
    nodes = {}
    for i,(label,path) in enumerate(files.items()):
        image = bpy.data.images.load(str(path),check_existing=False)
        image.colorspace_settings.name = "sRGB" if label=="BaseColor" else "Non-Color"
        if label == "Mask":
            image.alpha_mode = "CHANNEL_PACKED"
        image.filepath = "//exports/wal_v2/textures/"+path.name
        node = tree.nodes.new("ShaderNodeTexImage")
        node.image = image
        node.label = label
        node.extension = "EXTEND"
        node.location = (-650,360-i*300)
        nodes[label] = node

    cut = tree.nodes.new("ShaderNodeSeparateColor")
    cut.label = "URP R Metallic / G Occlusion / A Smoothness"
    cut.location = (-350,-255)
    rough = tree.nodes.new("ShaderNodeMath")
    rough.operation = "SUBTRACT"
    rough.inputs[0].default_value = 1
    rough.location = (-120,-310)
    nmap = tree.nodes.new("ShaderNodeNormalMap")
    nmap.uv_map = "UVMap"
    nmap.location = (-270,80)
    tree.links.new(nodes["BaseColor"].outputs["Color"],shader.inputs["Base Color"])
    # 数据贴图的 Alpha 作为 Smoothness，保留原值和独立的 AO 通道。
    tree.links.new(nodes["Mask"].outputs["Color"],cut.inputs["Color"])
    tree.links.new(cut.outputs["Red"],shader.inputs["Metallic"])
    tree.links.new(nodes["Mask"].outputs["Alpha"],rough.inputs[1])
    tree.links.new(rough.outputs[0],shader.inputs["Roughness"])
    tree.links.new(nodes["Normal"].outputs["Color"],nmap.inputs["Color"])
    tree.links.new(nmap.outputs["Normal"],shader.inputs["Normal"])
    slots = {}
    for obj,i,_ in faces:
        if obj.name not in slots:
            slots[obj.name] = len(obj.data.materials)
            obj.data.materials.append(material)
        obj.data.polygons[i].material_index = slots[obj.name]


def render(scene, model, folder, labels):
    from mathutils import Matrix
    folder.mkdir(parents=True,exist_ok=True)
    front = scene.camera
    root = bpy.data.objects["WAL_Tankard_Detachable"]
    turns = [obj for obj in model if obj.parent is None]+[root]
    original = {obj: obj.matrix_world.copy() for obj in turns}
    camera = bpy.data.cameras.new("CAM_WAL_Color_Head_Hands_60mm")
    camera.lens = 60
    camera.sensor_fit = "VERTICAL"
    camera.sensor_height = 36
    detail = bpy.data.objects.new(camera.name,camera)
    bpy.data.collections["Studio"].objects.link(detail)
    detail.location = (.07,-3.34,1.40)
    target = Vector((.045,-.052,1.22))
    detail.rotation_euler = (target-detail.location).to_track_quat("-Z","Y").to_euler()
    for label, angle in CAMERAS:
        if labels and label not in labels:
            continue
        rotation = Matrix.Rotation(math.radians(angle),4,"Z")
        for obj in turns:
            obj.matrix_world = rotation @ original[obj]
        scene.camera = detail if label=="head_hand" else front
        scene.render.filepath = str(folder/f"CH01_WAL_v2_tex_{label}.png")
        bpy.ops.render.render(write_still=True)
    for obj in turns:
        obj.matrix_world = original[obj]
    scene.camera = front
    bpy.data.objects.remove(detail,do_unlink=True)


def run(args):
    scene,objects,baseline = setup(args)
    combined = geometry_audit(objects)
    atlases = unwrap(objects)
    tables = {}
    for group, entries in atlases.items():
        tables[group] = triangle_tables(entries)
        check_uv(tables[group][0],group,tables[group][4])
    check_uv(np.concatenate([tables[g][0] for g in SETS]), "UV0_Global",
             [face for g in SETS for face in tables[g][4]])

    output = args.output_dir
    texture_dir = output/"exports/wal_v2/textures"
    texture_dir.mkdir(parents=True,exist_ok=True)
    ao = occlusion_vertices(objects,combined)
    for obj in objects:
        obj.data.materials.clear()
    for group in SETS:
        resolution = DENSITY[group]//4 if args.preview else DENSITY[group]
        files = bake(group,tables[group],ao,texture_dir,resolution)
        install_material(group,files,atlases[group])

    for obj in objects:
        obj.select_set(False)
        if obj.name in baseline and skin_signature(obj)!=baseline[obj.name]:
            raise RuntimeError(f"{obj.name} 签字几何与输出副本不一致")
    skin = bpy.data.objects["WAL_Body_Hands"]
    skin.select_set(True)
    bpy.context.view_layer.objects.active = skin
    scene["WAL_LOCKED_MESH_SIGNATURES"] = baseline
    scene["WAL_PBR_MASK"] = "R Metallic | G Occlusion | B reserved (1) | A Smoothness"
    scene.render.resolution_x,scene.render.resolution_y = 1600,2000
    scene.render.resolution_percentage = 38 if args.preview else 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.exposure = .38
    scene.cycles.samples = 14 if args.preview else 48
    scene.render.filepath = "//renders/wal_v2_textured/CH01_WAL_v2_tex_front.png"
    bpy.context.preferences.filepaths.save_version = 0
    bpy.data.orphans_purge(do_recursive=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(output/"CH01_WAL_v2_textured.blend"),relative_remap=False)
    if not args.skip_render:
        render(scene,objects,output/"renders/wal_v2_textured",args.views)


if __name__=="__main__":
    argspec = argparse.ArgumentParser(description=__doc__)
    argspec.add_argument("--characters",type=Path,default=Path(__file__).resolve().parents[1])
    argspec.add_argument("--output-dir",type=Path)
    argspec.add_argument("--preview",action="store_true")
    argspec.add_argument("--skip-render",action="store_true")
    argspec.add_argument("--views",nargs="+",choices=[v for v,_ in CAMERAS])
    config = argspec.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    config.characters = config.characters.resolve()
    config.output_dir = (config.output_dir or config.characters).resolve()
    if config.preview and config.characters==config.output_dir:
        argspec.error("预览必须指定单独的 --output-dir")
    run(config)
