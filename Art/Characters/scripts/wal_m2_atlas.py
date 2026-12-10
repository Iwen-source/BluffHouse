"""按材质集展开互不重叠的 UV，并提供逐三角形的烘焙输入。"""

from collections import defaultdict
import math

import bpy
import numpy as np
from mathutils import Vector

from texture_wal_ref_v2 import check_uv, triangle_tables


SETS={"HeadHand":4096,"BodyOutfit":2048,"Eye":1024,"FurCard":1024}
KINDS=("skin","tusk","mustache","hat","hat_trim","belt","buckle","bracer",
       "trousers","cuff","boot","sole","tankard_wood","tankard_iron","mantle_base",
       "mantle_tuft","mantle_card","mustache_card","eye")
ID={s:i+1 for i,s in enumerate(KINDS)}
NAME={i:s for s,i in ID.items()}


def tag(obj, polygon, eyes, hands):
    name=obj.name
    if "RigSkin" in name:
        if all(i in eyes for i in polygon.vertices):
            return "Eye","eye"
        if any(i in hands for i in polygon.vertices):
            return "HeadHand","skin"
        z=polygon.center.z
        if z<.160:
            return "BodyOutfit","boot"
        if z<.632:
            return "BodyOutfit","trousers"
        return "HeadHand","skin"
    if "FurCard" in name:
        return "FurCard",("mustache_card" if "Mustache" in name else "mantle_card")
    by_name=(("Tusk","HeadHand","tusk"),("Mustache","HeadHand","mustache"),
             ("Hat_Worn","BodyOutfit","hat_trim"),("Sailor_Cap","BodyOutfit","hat"),
             ("Wide_Belt","BodyOutfit","belt"),("Hanger","BodyOutfit","belt"),
             ("Buckle","BodyOutfit","buckle"),("Anchor_Relief","BodyOutfit","buckle"),
             ("Bracer","BodyOutfit","bracer"),("Trouser","BodyOutfit","cuff"),
             ("Boot_Sole","BodyOutfit","sole"),("Tankard_Iron","BodyOutfit","tankard_iron"),
             ("Tankard","BodyOutfit","tankard_wood"),("Mantle_Fur","BodyOutfit","mantle_tuft"),
             ("Asymmetric_Mantle","BodyOutfit","mantle_base"))
    for token,group,kind in by_name:
        if token in name:
            return group,kind
    raise RuntimeError(f"未定义材质部件：{name}")


def face_groups(objects):
    groups=defaultdict(list)
    for obj in objects:
        mesh=obj.data
        mesh.update()
        if not mesh.uv_layers.get("UVMap"):
            mesh.uv_layers.new(name="UVMap")
        mesh.uv_layers.active=mesh.uv_layers["UVMap"]
        eye_indices={g.index for g in obj.vertex_groups if g.name.startswith("EyeSource_")}
        hand_indices={g.index for g in obj.vertex_groups if g.name.startswith("hand_")}
        eyes={v.index for v in mesh.vertices if any(g.group in eye_indices for g in v.groups)}
        hands={v.index for v in mesh.vertices if any(g.group in hand_indices for g in v.groups)}
        for p in mesh.polygons:
            group,kind=tag(obj,p,eyes,hands)
            groups[group].append((obj,p.index,ID[kind]))
    return groups


def atlas_mesh(entries, group):
    vertices=[]
    faces=[]
    existing={}
    for obj,index,part in entries:
        poly=obj.data.polygons[index]
        face=[]
        for i in poly.vertices:
            key=(obj.name,i,part)
            if key not in existing:
                existing[key]=len(vertices)
                vertices.append(tuple(obj.matrix_world@obj.data.vertices[i].co))
            face.append(existing[key])
        faces.append(tuple(face))
    m=bpy.data.meshes.new("WAL_M2_UV_"+group)
    m.from_pydata(vertices,[],faces)
    m.update()
    return m


def island_density(mesh):
    """每岛按真实面积统一线性密度，再由 Blender 整体装箱。"""
    mesh.calc_loop_triangles()
    uv=mesh.uv_layers.active.uv
    parent=list(range(len(mesh.polygons)))
    def root(i):
        while parent[i]!=i:
            parent[i]=parent[parent[i]]
            i=parent[i]
        return i
    edges={}
    for f in mesh.polygons:
        loops=list(f.loop_indices)
        for a,b in zip(loops,loops[1:]+loops[:1]):
            av,bv=mesh.loops[a].vertex_index,mesh.loops[b].vertex_index
            x,y=uv[a].vector,uv[b].vector
            if av>bv:
                x,y=y,x
                av,bv=bv,av
            key=(av,bv,*(round(v,7) for point in (x,y) for v in point))
            previous=edges.setdefault(key,f.index)
            parent[root(f.index)]=root(previous)
    areas=defaultdict(lambda:[0.,0.])
    loops_by_island=defaultdict(list)
    for t in mesh.loop_triangles:
        a,b,c=[uv[i].vector for i in t.loops]
        sample=areas[root(t.polygon_index)]
        sample[0]+=abs((b-a).cross(c-a))*.5
        sample[1]+=t.area
    for p in mesh.polygons:
        loops_by_island[root(p.index)].extend(p.loop_indices)
    overall=math.sqrt(sum(a[0] for a in areas.values())/sum(a[1] for a in areas.values()))
    for i,indices in loops_by_island.items():
        current,world=areas[i]
        if current<=1e-12 or world<=1e-12:
            raise RuntimeError(f"岛的面积退化：{i}, UV {current}, world {world}")
        factor=overall*math.sqrt(world/current)
        center=sum((uv[j].vector for j in indices),Vector((0,0)))/len(indices)
        for j in indices:
            uv[j].vector=center+(uv[j].vector-center)*factor
    return len(areas)


def unwrap(entries, group):
    mesh=atlas_mesh(entries,group)
    work=bpy.data.objects.new(mesh.name,mesh)
    bpy.context.scene.collection.objects.link(work)
    for obj in bpy.context.selected_objects:
        obj.select_set(False)
    work.select_set(True)
    bpy.context.view_layer.objects.active=work
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(61),island_margin=.002,area_weight=.12,
                             scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    count=island_density(mesh)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    small=SETS[group]==1024
    bpy.ops.uv.pack_islands(rotate=True,rotate_method="CARDINAL",scale=True,
                           margin_method="ADD" if small else "FRACTION",
                           margin=.008 if small else .0035,
                           shape_method="AABB" if small else "CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")
    layout=mesh.uv_layers.active.uv
    for p,(obj,i,_) in zip(mesh.polygons,entries):
        out=obj.data.uv_layers["UVMap"].uv
        for a,b in zip(p.loop_indices,obj.data.polygons[i].loop_indices):
            out[b].vector=layout[a].vector
    bpy.data.objects.remove(work,do_unlink=True)
    bpy.data.meshes.remove(mesh)
    return count


def prepare(entries, group):
    print(f"WAL_M2 preparing atlas {group} faces={len(entries)}",flush=True)
    count=unwrap(entries,group)
    uv,pos,parts,normals,owners,tangents=triangle_tables(entries)
    check_uv(uv,group,owners)
    world=np.linalg.norm(np.cross(pos[:,1]-pos[:,0],pos[:,2]-pos[:,0]),axis=1)*.5
    a,b=uv[:,1]-uv[:,0],uv[:,2]-uv[:,0]
    area=np.abs(a[:,0]*b[:,1]-a[:,1]*b[:,0])*.5
    density={}
    for k in sorted(set(parts)):
        same=parts==k
        density[NAME[k]]=float(SETS[group]*np.sqrt(area[same].sum()/world[same].sum()))
    avg=SETS[group]*np.sqrt(area.sum()/world.sum())
    spread=max(abs(x/avg-1) for x in density.values())
    if spread>.15:
        raise RuntimeError(f"{group} 线密度偏差 {spread:.2%} 超出 15%")
    detail={"islands":count,"coverage":float(area.sum()),"overall_px_per_m":float(avg),
            "part_px_per_m":density,"max_relative_density_deviation":float(spread)}
    print(f"WAL_M2 UV {group} islands={count} density_deviation={spread:.4%} coverage={area.sum():.4%}",flush=True)
    return (uv,pos,parts,normals,owners,tangents),detail
