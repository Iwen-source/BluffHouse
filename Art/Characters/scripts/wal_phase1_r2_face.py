"""R2 的下眼睑、眼球投影、颈肩松弛与须垫塑形。"""

from collections import defaultdict
import math

import bpy
from mathutils import Vector
from mathutils.geometry import delaunay_2d_cdt

from wal_phase1_face import EYE_X, EYE_Z, RADIUS, strips
from wal_phase1_mesh import bell, boundary, smooth


def connectivity(faces):
    adjacent, edge_faces = defaultdict(set), defaultdict(set)
    for i, face in enumerate(faces):
        for a, b in zip(face, (*face[1:], face[0])):
            adjacent[a].add(b)
            adjacent[b].add(a)
            edge_faces[tuple(sorted((a, b)))].add(i)
    return adjacent, edge_faces


def lower_lid(edit):
    """将右眼下方翻折四边形连同邻域投影重三角化，接缝仍用 R1 顶点。"""
    _, _, index, _ = edit.surface.tree.ray_cast(Vector((-.128, -1, 1.600)), Vector((0, 1, 0)))
    seed = edit.surface.parts[index].polygon_index
    adjacent, edge_faces = connectivity(edit.original)
    selected = {seed}
    vertices=edit.original[seed]
    neighbors={j for a,b in zip(vertices,(*vertices[1:],vertices[0]))
               for j in edge_faces[tuple(sorted((a,b)))]}
    selected.update(j for j in neighbors if j not in edit.remove and
                    max(edit.vertices[k].z for k in edit.original[j])<1.632)
    ids = sorted({j for i in selected for j in edit.original[i]})
    rim = boundary([edit.original[i] for i in sorted(selected)])
    inner = set(ids).difference(rim)
    for i in inner:
        old = edit.vertices[i]
        mean = sum((edit.vertices[j] for j in adjacent[i]), Vector()) / len(adjacent[i])
        normal = edit.mesh.vertices[i].normal.copy()
        if normal.y > -.20:
            normal = Vector((normal.x*.24, -1, normal.z*.24)).normalized()
        offset = min(.004, max(.002, (mean-old).dot(normal)*.2+.003))
        edit.vertices[i] = Vector((old.x, (old.y+mean.y)*.5, old.z)) + normal*offset
    by_id = {j:i for i,j in enumerate(ids)}
    projected = [edit.vertices[j].xz for j in ids]
    rim_ids = [by_id[j] for j in rim]
    signed = sum(projected[a].cross(projected[b]) for a,b in zip(rim_ids, rim_ids[1:]+rim_ids[:1]))
    if signed < 0:
        rim_ids.reverse()
    _, _, faces, origins, _, _ = delaunay_2d_cdt(projected, [], [rim_ids], 1, 1e-8)
    if any(len(pair) != 1 for pair in origins):
        raise RuntimeError(f"下眼睑投影边界异常：{[[round(i,4) for i in projected[j]] for j in rim_ids]}")
    rebuilt = []
    for face in faces:
        if len(face)!=3:
            continue
        tri = [ids[origins[j][0]] for j in face]
        a,b,c = (edit.vertices[j] for j in tri)
        if (b-a).cross(c-a).y > 0:
            tri.reverse()
        rebuilt.append(tuple(tri))
    if set(boundary(rebuilt)) != set(rim):
        raise RuntimeError("下眼睑缝合边界不完整")
    edit.remove.update(selected)
    edit.add(rebuilt,edit.surface.uv_polygon)
    print(f"WAL_R2 right lower lid: {len(selected)} → {len(rebuilt)} faces, {len(inner)} relaxed vertices")


def neck_and_muzzle(edit):
    adjacent,_ = connectivity(edit.original)
    weight = {}
    for i,p in enumerate(edit.vertices):
        if any(k.startswith("EyeSource_") for k in edit.weights[i]):
            continue
        x,y,z=p
        side = abs(x)
        strength = smooth((z-1.205)/.095)*smooth((1.490-z)/.064)
        strength *= smooth((.54-side)/.13)*smooth((y+.245)/.145)
        if strength>.001:
            weight[i]=strength
        # 只钝化吻尖，鼻梁、耳孔、象牙座与眼窝不参与。
        muzzle = smooth((-y-.255)/.110)*bell(z,1.491,.068)*smooth((.254-side)/.080)
        if muzzle>.001:
            p.y += .019*muzzle
            p.z -= .016*muzzle
            p.x += math.copysign(.007*muzzle,x)
    for _ in range(3):
        # 拉普拉斯正负两步降低高频折棱，抵消一次平滑造成的整体缩颈。
        for factor in (.66,-.39):
            moved={}
            for i,strength in weight.items():
                old=edit.vertices[i]
                avg=sum((edit.vertices[j] for j in adjacent[i]),Vector())/len(adjacent[i])
                moved[i]=old+(avg-old)*(factor*strength)
            for i,p in moved.items():
                edit.vertices[i]=p


def original_eye_data(root):
    """读取旧彩图的虹膜 UV 岛和前半球拓扑，复用现有贴图像素。"""
    prior = set(bpy.data.libraries)
    names = ("WAL_Eye_L","WAL_Eye_R")
    source = root/"CH01_WAL_v2_textured.blend"
    with bpy.data.libraries.load(str(source),link=True) as (_, result):
        result.meshes=list(names)
    eye_data={}
    try:
        for side,mesh in zip(("L","R"),result.meshes):
            # 旧眼球环 6 至末端包住完整虹膜，沿用该区的逐面 UV，避免跨岛插值。
            faces=[p for p in mesh.polygons if min(p.vertices)>=169]
            ids=sorted({i for f in faces for i in f.vertices})
            rims=set(boundary([tuple(f.vertices) for f in faces]))
            sclera={}
            for p in mesh.polygons:
                indices=tuple(p.vertices)
                if len(indices)!=4 or sum(i in rims for i in indices)!=2:
                    continue
                uv=[mesh.uv_layers.active.uv[j].vector.copy() for j in p.loop_indices]
                for j,a in enumerate(indices):
                    k=(j+1)%4
                    b=indices[k]
                    if a in rims and b in rims:
                        sclera[a,b]=(uv[j],uv[k],uv[(j+2)%4],uv[(j+3)%4])
                        sclera[b,a]=(uv[k],uv[j],uv[(j+3)%4],uv[(j+2)%4])
            eye_data[side]=({i:mesh.vertices[i].co.copy() for i in ids},
                            [(tuple(p.vertices),[mesh.uv_layers.active.uv[i].vector.copy() for i in p.loop_indices])
                             for p in faces],sclera)
    finally:
        for library in set(bpy.data.libraries)-prior:
            bpy.data.libraries.remove(library)
    return eye_data


def spherical_eyes(edit, eye_data):
    for side,sign in (("L",1),("R",-1)):
        label="EyeSource_"+side
        previous=[p for p,w in zip(edit.vertices,edit.weights) if label in w]
        center=Vector((sign*EYE_X,(min(p.y for p in previous)+max(p.y for p in previous))/2,EYE_Z))
        weights={label:1,"JNT_Eye_"+side:1}
        coords, atlas_faces, sclera = eye_data[side]
        source_rim=boundary([face for face,_ in atlas_faces])
        remap={}
        for index,p in coords.items():
            dx=(p.x-sign*EYE_X)*.96
            dz=(p.z-EYE_Z-.13*(abs(p.x)-.127))*1.12
            dy=-math.sqrt(RADIUS**2-dx*dx-dz*dz)
            remap[index]=edit.vertex(center+Vector((dx,dy,dz)),weights)
        for src,uv in atlas_faces:
            face=tuple(remap[i] for i in src)
            a,b,c=(edit.vertices[i] for i in face[:3])
            if (b-a).cross(c-a).dot(a-center)<0:
                face=tuple(reversed(face))
                uv=list(reversed(uv))
            edit.faces.append((face,edit.head_material,uv,0))

        rim=boundary([f for f,_,_,_ in edit.faces[-len(atlas_faces):]])
        n=len(rim)
        if n!=len(source_rim) or n!=24:
            raise RuntimeError(f"旧虹膜环线规格不匹配：{side}/{n}")
        angles=[math.atan2((edit.vertices[i]-center).z,(edit.vertices[i]-center).x) for i in rim]
        rows=[rim]
        for phi in (1.48,):
            rows.append([edit.vertex(center+RADIUS*Vector((math.sin(phi)*math.cos(t),-math.cos(phi),
                          math.sin(phi)*math.sin(t))),weights) for t in angles])
        inverse={i:j for j,i in remap.items()}
        rear=edit.vertex(center+Vector((0,RADIUS,0)),weights)
        for a,b,c,d in strips(rows):
            # 每个眼白条带四角来自旧眼球同一 UV 片，保持原图集边界。
            u,v,w,q=sclera[inverse[a],inverse[b]]
            edit.faces.append(((d,c,b,a),edit.head_material,[q,w,v,u],0))
            edit.faces.append(((c,d,rear),edit.head_material,[w,q,(u+v+w+q)*.25],0))
