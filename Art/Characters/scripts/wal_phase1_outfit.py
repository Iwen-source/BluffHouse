"""用体表投影重建腰带、披肩、毛束、裤脚与靴底，复用原材质。"""

import math
from collections import Counter, defaultdict

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

from wal_phase1_mesh import Patch, Source, bell, boundary, new_patch, replace_patch, smooth


def ring_direction(i, count):
    a = math.tau*i/count
    return Vector((math.sin(a), -math.cos(a), 0))


def mustache(skin_surface, rig):
    for sign, side in ((1,"L"),(-1,"R")):
        obj = bpy.data.objects["WAL_Mustache_"+side]
        original = Source(obj)
        patch = Patch(original)
        for i in range(10):
            t = i/9
            x0 = .022+.075*t
            z0 = 1.542-.070*t
            distance = .248-.119*t + .009*math.sin(i*2.4)
            anchors = []
            for step in (0.0,.37,.74,1.0):
                x = x0+distance*step
                z = z0 + .011*math.sin(step*math.pi) - (.055+.020*t)*step**1.45
                probe = Vector((sign*min(x,.209),0,max(1.45,z)))
                front, _, _ = skin_surface.cast_out(probe, Vector((0,-1,0)))
                # 根部贴入须垫，远端渐薄并向下垂。
                layer = (.0055 if i%2==0 else -.0055)*math.sin(math.pi*.83*step)
                y = front.y - (.008+.036*math.sin(math.pi*step*.82)) + layer
                anchors.append(Vector((sign*x,y,z)))
            patch.tufts(anchors, Vector((0,-1,0)),
                        ((.011,.006),(.014,.008),(.009,.006),(.0010,.0012)),
                        sections=5, twist=.24*i+(.13 if side=="R" and i==8 else 0))
        replace_patch(obj, patch, rig, [{"JNT_Head":1}]*len(patch.points))


def belt(skin, rig):
    obj = bpy.data.objects["WAL_Wide_Belt"]
    source = Source(obj)
    hand = {g.index for g in skin.vertex_groups if g.name.startswith("hand_")}
    hand_vertices = {v.index for v in skin.data.vertices if any(w.group in hand for w in v.groups)}
    body = Source(skin,lambda f: not hand_vertices.intersection(f.vertices))
    shell = Patch(source)
    count = 56
    rows = []
    profile = ((.583,.010),(.629,.010),(.682,.010),(.682,.020),(.629,.020),(.583,.020))
    for z, offset in profile:
        points = []
        for j in range(count):
            direction = ring_direction(j,count)
            height = z + .016*max(0,direction.y) - .012*max(0,-direction.y)
            hit, _, _ = body.cast_out(Vector((0,-.022,height)),direction)
            points.append(hit+direction*offset)
        rows.append(shell.ring(points))
    for p,q in zip(rows, rows[1:]+rows[:1]):
        shell.join(p,q)
    replace_patch(obj,shell,rig,[{"JNT_Hips":1}]*len(shell.points))
    front = shell.points[rows[4][0]].y
    buckle = bpy.data.objects["WAL_Buckle_Plate"]
    buckle_delta = front-max(v.co.y for v in buckle.data.vertices)+.002
    for name in ("WAL_Buckle_Plate","WAL_Anchor_Relief"):
        part = bpy.data.objects[name]
        for vertex in part.data.vertices:
            vertex.co.y += buckle_delta
    # 腰挂按左后方新皮带外表面重新定位，保留酒杯与其挂点的相对位置。
    hanger = bpy.data.objects["WAL_Belt_Tankard_Hanger"]
    pivot = Vector((-.405,.263,.670))
    point = min((shell.points[i] for i in rows[4]),key=lambda p: (p-pivot).length_squared)
    shift = Vector((point.x-pivot.x,point.y-pivot.y,0))*.55
    for v in hanger.data.vertices:
        v.co += shift
    for part in bpy.context.scene.objects:
        if "_Tankard_" in part.name and "_Hanger" not in part.name and part.type=="MESH":
            for v in part.data.vertices:
                v.co += shift


def largest_patch(faces):
    neighbors = defaultdict(set)
    for i,face in enumerate(faces):
        for a,b in zip(face,(*face[1:],face[0])):
            neighbors[tuple(sorted((a,b)))].add(i)
    unseen = set(range(len(faces)))
    components = []
    while unseen:
        seed = min(unseen)
        unseen.remove(seed)
        stack, found = [seed], [seed]
        while stack:
            face = faces[stack.pop()]
            for a,b in zip(face,(*face[1:],face[0])):
                joined = neighbors[tuple(sorted((a,b)))] & unseen
                unseen.difference_update(joined)
                stack.extend(joined)
                found.extend(joined)
        components.append(found)
    return [faces[i] for i in sorted(max(components,key=len))]


def shoulder_surface(skin):
    mesh = skin.data
    selected = []
    for poly in mesh.polygons:
        x,y,z = poly.center
        theta = math.atan2(y-.073,z-1.102)
        inner = .285+.043*bell(theta,0,.43)-.578*smooth((theta-.36)/.79)
        outer = .592-.065*smooth((theta+1.10)/2.34)
        if inner<x<outer and -1.18<theta<1.34 and 1.16<z<1.417:
            selected.append(tuple(poly.vertices))
    selected = largest_patch(selected)
    while True:
        edges = Counter(tuple(sorted((a,b))) for f in selected for a,b in zip(f,(*f[1:],f[0])))
        degree = Counter(i for edge,n in edges.items() if n==1 for i in edge)
        pinches = {i for i,n in degree.items() if n!=2}
        if not pinches:
            break
        selected = largest_patch([f for f in selected if not pinches.intersection(f)])
    ids = sorted({i for f in selected for i in f})
    remap = {i:j for j,i in enumerate(ids)}
    return ([mesh.vertices[i].co.copy() for i in ids], [mesh.vertices[i].normal.copy() for i in ids],
            [tuple(remap[i] for i in f) for f in selected])


def mantle(skin, rig):
    obj = bpy.data.objects["WAL_Fur_Asymmetric_Mantle"]
    source = Source(obj)
    shell = Patch(source)
    base, directions, faces = shoulder_surface(skin)
    # 复用肩背原三角片做贴体皮基，4–6 mm 的厚度与体表间距独立。
    body = Source(skin)
    for step in range(7):
        offset = .003+.0015*step
        inner = [p+n*offset for p,n in zip(base,directions)]
        pairs = BVHTree.FromPolygons(inner,faces,all_triangles=True).overlap(body.tree)
        if not pairs:
            break
    else:
        raise RuntimeError(f"披肩皮基投影仍与体表相交，{len(pairs)} 对，位置 "
                           f"{[tuple(inner[faces[i][0]]) for i,_ in pairs[:6]]}")
    outer = [p+n*(offset+.005) for p,n in zip(base,directions)]
    inside_ids = shell.ring(inner)
    outside_ids = shell.ring(outer)
    for f in faces:
        shell.faces.append(tuple(inside_ids[i] for i in reversed(f)))
        shell.faces.append(tuple(outside_ids[i] for i in f))
    border = boundary(faces)
    shell.join([inside_ids[i] for i in border],[outside_ids[i] for i in border])
    fur_edges = [i for i in range(len(border)) if outer[border[i]].x>.34 or outer[border[i]].y>.30]
    # 三层错开根部与尖端，同一披肩绑到肩带骨、上臂和脊柱。
    for layer in range(3):
        for j in range(7):
            index = fur_edges[round((j+.4*(layer%2))*(len(fur_edges)-1)/7)]
            edge = border[index]
            n = directions[edge]
            edge_axis = (outer[border[(index+1)%len(border)]]-outer[border[index-1]]).normalized()
            flow = edge_axis.cross(n).normalized()
            length = .037+.011*layer+.009*math.sin(j*2.0+layer)
            root = outer[edge]-flow*(.009+.009*(2-layer)) - n*.003
            middle = root+flow*(length*.63)+n*(.009+.002*layer)
            end = root+flow*length+n*(.009+.003*layer)+Vector((0,0,-.010-.003*layer))
            start = len(shell.points)
            face_start = len(shell.faces)
            shell.tufts((root,middle,end),n,((.018,.004),(.014,.008),(.0012,.001)),
                        sections=4)
            tuft_faces = [tuple(v-start for v in f) for f in shell.faces[face_start:]]
            for lift in range(7):
                tree = BVHTree.FromPolygons(shell.points[start:],tuft_faces)
                if not tree.overlap(body.tree):
                    break
                for v in shell.points[start:]:
                    v += n*.002
            else:
                raise RuntimeError(f"披肩第 {layer+1} 层第 {j+1} 簇仍穿入皮肤")

    def weights(p):
        side = "L" if p.x>=0 else "R"
        arm = .32*smooth((abs(p.x)-.35)/.25)
        clavicle = .38*smooth((abs(p.x)-.10)/.40)
        spine = .20*smooth((p.y-.09)/.24)
        return {"JNT_Chest":1-arm-clavicle-spine,"JNT_UpperArm_"+side:arm,
                "JNT_Clavicle_"+side:clavicle,"JNT_Spine_02":spine}
    replace_patch(obj,shell,rig,[weights(p) for p in shell.points])
    return offset


def boots(body, rig, skin):
    material = bpy.data.materials["MAT_CHR_WAL_BodyOutfit"]
    collection = skin.users_collection[0]
    for sign,side in ((1,"L"),(-1,"R")):
        sole = Patch(body)
        cx,cy = sign*.294,-.064
        rows = []
        for z, scale in ((0,.91),(.004,1.0),(.022,1.0),(.030,.93)):
            points = []
            for i in range(18):
                direction = ring_direction(i,18)
                hit, _, _ = body.cast_out(Vector((cx,cy,.042)),direction, .40)
                x = cx + (hit.x-cx)*scale + direction.x*.007
                y = cy + (hit.y-cy)*scale + direction.y*.009
                # 平实后跟与短宽圆头，保留后脚跟厚度。
                y = min(cy+.184, y)
                x = cx + (x-cx)*(1-.10*bell(y,-.037,.054))
                arch = .0022*smooth((y+.115)/.048)*(1-smooth((y-.008)/.052))
                points.append(Vector((x,y,z+arch*(1-z/.030))))
            rows.append(sole.ring(points))
        sole.capped(rows)
        new_patch("WAL_Boot_Sole_"+side,sole,rig,material,collection,
                  [{"JNT_Foot_"+side:1}]*len(sole.points))
        cuff = Patch(body)
        rows = []
        for z, offset in ((.174,-.003),(.165,.009),(.177,.018),(.207,.014),(.214,-.003)):
            points = []
            for i in range(16):
                direction=ring_direction(i,16)
                height=z+.005*math.sin(math.tau*i/16*3+.4*sign)
                hit, _, _ = body.cast_out(Vector((sign*.285,-.005,height)),direction,.34)
                points.append(hit+direction*offset)
            rows.append(cuff.ring(points))
        for a,b in zip(rows,rows[1:]+rows[:1]):
            cuff.join(a,b)
        new_patch("WAL_Trouser_Cuff_"+side,cuff,rig,material,collection,
                  [{"JNT_Calf_"+side:.86,"JNT_Foot_"+side:.14}]*len(cuff.points))
