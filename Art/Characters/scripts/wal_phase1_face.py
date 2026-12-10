"""重建球眼、可闭合眼睑和耳孔，保留其他形态键的原 UV 和权重。"""

import math
from collections import defaultdict

import bpy
from mathutils import Vector

from wal_phase1_mesh import Source, bind, boundary, smooth


EYE_X, EYE_Y, EYE_Z, RADIUS = .126, -.177, 1.649, .055


class FaceEdit:
    def __init__(self, skin):
        self.skin = skin
        self.mesh = skin.data
        self.keys = list(self.mesh.shape_keys.key_blocks)
        self.names = [g.name for g in skin.vertex_groups]
        self.vertices = [v.co.copy() for v in self.mesh.vertices]
        self.weights = [{self.names[w.group]: w.weight for w in v.groups} for v in self.mesh.vertices]
        self.deltas = [[(k.data[i].co-p) for k in self.keys[1:]] for i,p in enumerate(self.vertices)]
        self.faces = []
        old_uv = self.mesh.uv_layers.active.uv
        nail = self.mesh.attributes.get("wal_nail_id")
        self.original = [tuple(f.vertices) for f in self.mesh.polygons]
        self.records = [(f.material_index, [old_uv[i].vector.copy() for i in f.loop_indices],
                         nail.data[f.index].value if nail else 0) for f in self.mesh.polygons]
        eye_ids = {i for i,w in enumerate(self.weights) if any(k.startswith("EyeSource_") for k in w)}
        self.remove = {i for i,f in enumerate(self.original) if any(j in eye_ids for j in f)}
        self.surface = Source(skin, lambda p: p.index not in self.remove)
        self.head_material = self.records[next(iter(self.remove))][0]

    def vertex(self, p, weights, deltas=None):
        i = len(self.vertices)
        self.vertices.append(p)
        self.weights.append(weights)
        self.deltas.append(deltas or [Vector() for _ in self.keys[1:]])
        return i

    def add(self, faces, sample):
        for face in faces:
            self.faces.append((tuple(face), self.head_material, sample([self.vertices[i] for i in face]), 0))

    def write(self, rig):
        obj = self.skin
        data = bpy.data.meshes.new(obj.name+"_A_R1")
        faces = [(f, *r) for i,(f,r) in enumerate(zip(self.original, self.records)) if i not in self.remove]
        faces.extend(self.faces)
        used = sorted({i for face,*_ in faces for i in face})
        remap = {old: new for new,old in enumerate(used)}
        data.from_pydata([self.vertices[i] for i in used], [], [[remap[i] for i in f] for f,*_ in faces])
        for material in self.mesh.materials:
            data.materials.append(material)
        uv = data.uv_layers.new(name=self.mesh.uv_layers.active.name).uv
        nail = data.attributes.new(name="wal_nail_id", type="INT", domain="FACE")
        for polygon, (_, material, coords, nail_id) in zip(data.polygons, faces):
            polygon.use_smooth = True
            polygon.material_index = material
            nail.data[polygon.index].value = nail_id
            for i, point in zip(polygon.loop_indices, coords):
                uv[i].vector = point
        data.update()
        obj.data = data
        obj.vertex_groups.clear()
        bind(obj, rig, [{k:w for k,w in self.weights[i].items() if k in rig.data.bones} for i in used])
        semantic = defaultdict(list)
        for new,old in enumerate(used):
            for k in self.weights[old]:
                if k not in rig.data.bones:
                    semantic[k].append(new)
        for name, ids in semantic.items():
            obj.vertex_groups.new(name=name).add(ids, 1, "REPLACE")
        copied = []
        for index, old_key in enumerate(self.keys):
            new_key = obj.shape_key_add(name=old_key.name, from_mix=False)
            if index:
                for j,i in enumerate(used):
                    new_key.data[j].co = self.vertices[i] + self.deltas[i][index-1]
                new_key.relative_key = copied[self.keys.index(old_key.relative_key)]
            new_key.slider_min, new_key.slider_max = old_key.slider_min, old_key.slider_max
            new_key.value = old_key.value
            copied.append(new_key)
        if not self.mesh.users:
            bpy.data.meshes.remove(self.mesh)


def strips(rows):
    return [(a[i], a[(i+1)%len(a)], b[(i+1)%len(a)], b[i])
            for a,b in zip(rows, rows[1:]) for i in range(len(a))]


def front_of_eye(dx, dz, gap):
    return EYE_Y-math.sqrt(max(0.0, (RADIUS+gap)**2-dx*dx-dz*dz))


def socket(edit, side, sign):
    center = Vector((sign*EYE_X, EYE_Y, EYE_Z))
    cut_width,cut_height = .080,.060
    def in_patch(p):
        dx = abs(p.x)-EYE_X
        dz = p.z-EYE_Z-.10*dx
        return p.x*sign>0 and p.y<-.105 and (dx/cut_width)**2+(dz/cut_height)**2 < 1

    cut = [i for i,face in enumerate(edit.original) if i not in edit.remove
           and in_patch(sum((edit.vertices[j] for j in face), Vector())/len(face))]
    rim = boundary([edit.original[i] for i in cut])
    edit.remove.update(cut)
    smooth_rim = [edit.vertices[i].lerp((edit.vertices[rim[j-1]]+
                 edit.vertices[rim[(j+1)%len(rim)]])*.5,.21) for j,i in enumerate(rim)]
    for index,point in zip(rim,smooth_rim):
        point.y = min(point.y,front_of_eye(point.x-center.x,point.z-EYE_Z,.018)-.004)
        edit.vertices[index] = point
    raw = [(edit.vertices[i]-center) for i in rim]
    winding = math.copysign(1,sum(a.x*b.z-a.z*b.x for a,b in zip(raw,raw[1:]+raw[:1])))
    phase = [math.atan2(p.z/cut_height,p.x/cut_width)-winding*math.tau*i/len(rim)
             for i,p in enumerate(raw)]
    start = math.atan2(sum(math.sin(p) for p in phase),sum(math.cos(p) for p in phase))
    angles = [start+winding*math.tau*i/len(rim) for i in range(len(rim))]
    rows = [rim]
    clearance = .0045
    for ring in range(8):
        row = []
        for vertex, angle in zip(rim, angles):
            dx = .047*math.cos(angle)
            tilt = .10*sign*dx
            dz = tilt + .021*math.sin(angle) + .0023*abs(math.sin(angle))
            closed_z = tilt+math.copysign(.0009,math.sin(angle))
            span = math.hypot(dx,dz)
            phi_start = math.asin(span/(RADIUS+clearance))
            azimuth = math.atan2(dz, dx)
            open_point = Vector((center.x+dx, front_of_eye(dx,dz,clearance),EYE_Z+dz))
            closed_point = Vector((center.x+dx,front_of_eye(dx,closed_z,clearance+.006),EYE_Z+closed_z))
            if ring == 0:
                point = edit.vertices[vertex].lerp(open_point, .68)
                point.y = min(point.y-.003, front_of_eye(point.x-center.x, point.z-EYE_Z, .018)-.002)
                change = Vector()
            elif ring == 1:
                point, change = open_point, closed_point-open_point
            else:
                # 球面后的折返皮肤与眼球留隙，第一圈相对唇边的弧长约 4 mm。
                fraction = (ring-2)/5
                front_phi = phi_start+.078
                phi = front_phi+(2.78-front_phi)*fraction
                radial = RADIUS+clearance+.004*smooth(fraction*2)
                direction = Vector((math.cos(azimuth)*math.sin(phi),-math.cos(phi),
                                    math.sin(azimuth)*math.sin(phi)))
                point = center+direction*radial
                change = (closed_point-open_point)*(.72*(1-fraction)**5)
            delta = [change if k.name=="SK_Blink_"+side else Vector() for k in edit.keys[1:]]
            weights = {"JNT_Head":1, "Lid_"+side:1} if ring<4 else {"JNT_Head":1}
            row.append(edit.vertex(point, weights, delta))
        rows.append(row)
    cap = edit.vertex(center+Vector((0,RADIUS+.012,0)), {"JNT_Head":1})
    faces = strips(rows) + [(rows[-1][i], rows[-1][(i+1)%len(rim)], cap) for i in range(len(rim))]
    edit.add(faces, edit.surface.uv_polygon)
    # 保持旧表情控制眼周皮肤，移除旧眨眼在新眼眶边缘的位移。
    for i in rim:
        for j,k in enumerate(edit.keys[1:]):
            if k.name == "SK_Blink_"+side:
                edit.deltas[i][j] = Vector()


def eyeball(edit, side, sign):
    group = "EyeSource_"+side
    old = Source(edit.skin, lambda f: group in edit.weights[f.vertices[0]])
    center = Vector((sign*EYE_X, EYE_Y, EYE_Z))
    weights = {"JNT_Eye_"+side:1, group:1}
    top = edit.vertex(center+Vector((0,-RADIUS,0)), weights)
    bottom = edit.vertex(center+Vector((0,RADIUS,0)), weights)
    rows = []
    for angle in (.24,.48,.72,1.00,1.38,1.80,2.24,2.70):
        ring = []
        for j in range(16):
            theta = math.tau*j/16
            p = center+RADIUS*Vector((math.sin(angle)*math.cos(theta), -math.cos(angle),
                                      math.sin(angle)*math.sin(theta)))
            ring.append(edit.vertex(p, weights))
        rows.append(ring)
    faces = [(top, rows[0][(j+1)%16], rows[0][j]) for j in range(16)]
    faces += strips(rows)
    faces += [(rows[-1][j], rows[-1][(j+1)%16], bottom) for j in range(16)]
    a,b,c = [edit.vertices[i] for i in faces[0]]
    if (b-a).cross(c-a).dot(a-center) < 0:
        faces = [tuple(reversed(f)) for f in faces]

    def projection(p):
        x = center.x+(p.x-center.x)*.98
        z = EYE_Z+(p.z-EYE_Z)*.84+.13*(abs(x)-.127)
        hit, _, _, _ = old.tree.ray_cast(Vector((x,-1,z)),Vector((0,1,0)))
        return hit if hit is not None else Vector((x,-.25,z))

    edit.add(faces, lambda coords: old.uv_polygon(coords,[projection(p) for p in coords]))


def ears(edit):
    # 在耳位命中的旧三角片上创建 9 边完整闭口窝，保留边界顶点与相邻三角片。
    for sign in (-1,1):
        p, normal, tri = edit.surface.cast_out(Vector((0,.021,1.631)), Vector((sign,0,0)))
        index = edit.surface.parts[tri].polygon_index
        outer = edit.original[index]
        if index in edit.remove or len(outer)!=3:
            raise RuntimeError("未能定位独立耳孔面")
        edit.remove.add(index)
        a,b,c = [edit.vertices[i] for i in outer]
        normal = (b-a).cross(c-a).normalized()
        center = (a+b+c)/3
        axis = (a-center).normalized()
        up = normal.cross(axis)
        angular = [math.atan2((v-center).dot(up), (v-center).dot(axis)) % math.tau for v in (a,b,c)]
        angular[0] = 0
        angular.append(math.tau)
        angles = [start+(end-start)*k/3 for start,end in zip(angular, angular[1:]) for k in range(3)]
        rows = []
        for radius, depth in ((.0074,0),(.0061,.0035),(.0035,.010)):
            rows.append([edit.vertex(center+radius*(axis*math.cos(t)+up*math.sin(t))-normal*depth,
                                     {"JNT_Head":1}) for t in angles])
        faces = []
        for i in range(3):
            first = i*3
            indices = [rows[0][j%9] for j in range(first,first+4)]
            faces.append((outer[i],outer[(i+1)%3],indices[-1]))
            faces.extend((outer[i],b,a) for a,b in zip(indices,indices[1:]))
        cap = edit.vertex(center-normal*.011, {"JNT_Head":1})
        faces += strips(rows)
        faces += [(rows[-1][i],rows[-1][(i+1)%9],cap) for i in range(9)]
        edit.add(faces, edit.surface.uv_polygon)


def knuckle_loops(edit,rig):
    """在每根指的近端关节插入闭环，插值原 UV、蒙皮及表情位移。"""
    added = {}
    count = 0
    for side in ("L","R"):
        for digit in ("Thumb","Index","Middle","Ring","Little"):
            key = f"JNT_{digit}_"
            # 拇指近端嵌入鱼际，从独立指段的下一关节切环。
            joint = 2 if digit=="Thumb" else 1
            proximal = rig.data.bones[f"{key}{joint:02}_{side}"]
            distal = rig.data.bones[f"{key}{joint+1:02}_{side}"]
            center = distal.head_local.copy()
            axis = ((proximal.tail_local-proximal.head_local).normalized()+
                    (distal.tail_local-distal.head_local).normalized()).normalized()
            center += axis*.0032
            distances = [(v-center).dot(axis) for v in edit.vertices]
            candidates = {}
            incident = defaultdict(list)
            for i,face in enumerate(edit.original):
                if i in edit.remove or len(face)!=3:
                    continue
                edges = []
                for a,b in zip(face,(*face[1:],face[0])):
                    if distances[a]*distances[b] >= 0:
                        continue
                    x,y = sorted((a,b))
                    t = distances[x]/(distances[x]-distances[y])
                    hit = edit.vertices[x].lerp(edit.vertices[y],t)
                    if (hit-center).length<.10:
                        edges.append((x,y))
                if len(edges)==2:
                    candidates[i]=edges
                    for e in edges:
                        incident[e].append(i)
            pending=set(candidates)
            cycles=[]
            while pending:
                seed=min(pending)
                pending.remove(seed)
                component=[seed]
                for index in component:
                    for e in candidates[index]:
                        for item in incident[e]:
                            if item in pending:
                                pending.remove(item)
                                component.append(item)
                if len(component)>=5 and all(len(incident[e])==2 for i in component for e in candidates[i]):
                    ids={v for i in component for v in edit.original[i]}
                    labeled=sum(any(n.startswith(key) and n.endswith("_"+side) for n in edit.weights[v])
                                for v in ids)
                    if labeled < len(ids)*.55:
                        continue
                    cycles.append(component)
            if not cycles:
                raise RuntimeError(f"未形成闭合指节环线：{digit} {side}")
            ring=min(cycles,key=lambda c: sum(min((edit.vertices[v]-center).length
                     for e in candidates[i] for v in e) for i in c)/len(c))
            if any(i in added for i in ring):
                raise RuntimeError(f"指节环线重复切面：{digit} {side}")
            split={}
            for i in ring:
                for a,b in candidates[i]:
                    if (a,b) in split:
                        continue
                    t=distances[a]/(distances[a]-distances[b])
                    p=edit.vertices[a].lerp(edit.vertices[b],t)
                    wa,wb=edit.weights[a],edit.weights[b]
                    weights={k:wa.get(k,0)*(1-t)+wb.get(k,0)*t for k in wa.keys() | wb.keys()}
                    delta=[a.lerp(b,t) for a,b in zip(edit.deltas[a],edit.deltas[b])]
                    split[(a,b)]=(edit.vertex(p,weights,delta),t)
            for i in ring:
                face=edit.original[i]
                material,old_uv,nail=edit.records[i]
                pieces=[([],[]),([],[])]
                for j,a in enumerate(face):
                    k=(j+1)%3
                    b=face[k]
                    ids,uv=pieces[distances[a]>0]
                    ids.append(a)
                    uv.append(old_uv[j])
                    edge=tuple(sorted((a,b)))
                    if edge in split:
                        v,t=split[edge]
                        point=old_uv[j].lerp(old_uv[k],t if a<b else 1-t)
                        for ids,uv in pieces:
                            ids.append(v)
                            uv.append(point)
                for ids,uv in pieces:
                    edit.faces.append((tuple(ids),material,uv,nail))
                added[i]=True
            count+=1
    edit.remove.update(added)
    print(f"WAL_A_R1 new closed knuckle loops {count}/10",flush=True)
    return count
