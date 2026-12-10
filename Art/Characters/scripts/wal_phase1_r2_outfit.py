"""R2 弧形八字须、9 mm 披肩皮基和错落毛簇带。"""

from collections import defaultdict
import math

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

from wal_phase1_mesh import Patch, Source, boundary, replace_patch, smooth


def whiskers(body, rig):
    for side, sign in (("L", 1), ("R", -1)):
        obj=bpy.data.objects["WAL_Mustache_"+side]
        patch=Patch(Source(obj))
        rows=((0,.0034,.0036),(.17,.010,.006),(.35,.0125,.0085),(.57,.0118,.008),
              (.79,.008,.006),(1,.00085,.0010))
        for i in range(10):
            t=i/9
            x0=.014+.050*t+.008*math.sin(i*1.84)
            length=.241-.075*t+.012*math.sin(i*2.06)
            z0=1.531-.065*t
            spine=[]
            for u,_,_ in rows:
                x=x0+length*u
                z=z0+.009*math.sin(math.pi*u)-(.078+.018*t)*u**1.78
                surface,_,_=body.cast_out(Vector((sign*min(x,.222),0,max(z,1.447))),Vector((0,-1,0)))
                recess=.010*(1-smooth(u/.23))
                arch=.047*math.sin(math.pi*.82*u)
                y=surface.y+recess-arch+.010*math.sin(i*2.2)*math.sin(math.pi*u)
                spine.append(Vector((sign*x,y,z)))
            patch.tufts(spine,Vector((0,-1,0)),[(w,d) for _,w,d in rows],
                        sections=3,twist=.16*i+(.12 if sign<0 else 0))
        replace_patch(obj,patch,rig,[{"JNT_Head":1}]*len(patch.points))


def original_shell(obj):
    mesh=obj.data
    graph=defaultdict(set)
    for edge in mesh.edges:
        a,b=edge.vertices
        graph[a].add(b)
        graph[b].add(a)
    seen={0}
    stack=[0]
    for a in stack:
        next_ids=graph[a]-seen
        stack.extend(sorted(next_ids))
        seen.update(next_ids)
    n=len(seen)//2
    if seen!=set(range(2*n)) or any(
            abs((mesh.vertices[i+n].co-mesh.vertices[i].co).length-.005)>1e-4 for i in range(n)):
        raise RuntimeError("R1 披肩上下皮基拓扑不符")
    points=[mesh.vertices[i].co.copy() for i in range(n)]
    faces=[tuple(reversed(p.vertices)) for p in mesh.polygons if max(p.vertices)<n]
    return points,faces


def closed_base(points, faces, body, fraction):
    data=bpy.data.meshes.new("WAL_R2_MantleFit")
    data.from_pydata(points,[],faces)
    obj=bpy.data.objects.new(data.name,data)
    bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active=obj
    obj.select_set(True)
    decimate=obj.modifiers.new("皮基简化","DECIMATE")
    decimate.ratio=fraction
    bpy.ops.object.modifier_apply(modifier=decimate.name)
    data=obj.data
    face_ids=[tuple(p.vertices) for p in data.polygons]
    border=boundary(face_ids)
    for vertex in data.vertices:
        p,n,_,_=body.tree.find_nearest(vertex.co)
        vertex.co=p+n*.003
    smooth_points=[v.co.copy() for v in data.vertices]
    # 外层厚度从投影面沿法线生成，倒角只磨掉尖锐的皮边。
    data.update()
    solidify=obj.modifiers.new("皮基厚度 9 mm","SOLIDIFY")
    solidify.thickness=.009
    solidify.offset=1
    solidify.use_even_offset=False
    bpy.ops.object.modifier_apply(modifier=solidify.name)
    data=obj.data
    # 唯一需要明确倒角的是外翻的主皮边。只给其后半圈外边赋权，避免
    # 把整片肩背的低模曲线误当作硬边，产生额外三角片。
    weights=data.attributes.new(name="bevel_weight_edge",type="FLOAT",domain="EDGE")
    n_surface=len(smooth_points)
    contour={tuple(sorted((a+n_surface,b+n_surface))) for a,b in zip(border,border[1:]+border[:1])}
    for edge in data.edges:
        a,b=edge.vertices
        if tuple(sorted((a,b))) in contour and (data.vertices[a].co.y+data.vertices[b].co.y)/2>.322:
            weights.data[edge.index].value=1
    bevel=obj.modifiers.new("皮边倒角","BEVEL")
    bevel.width=.0011
    bevel.segments=1
    bevel.limit_method="WEIGHT"
    bpy.ops.object.modifier_apply(modifier=bevel.name)
    data=obj.data
    data.calc_loop_triangles()
    p=[v.co.copy() for v in data.vertices]
    f=[tuple(poly.vertices) for poly in data.polygons]
    ftri=[tuple(tri.vertices) for tri in data.loop_triangles]
    bpy.data.objects.remove(obj,do_unlink=True)
    bpy.data.meshes.remove(data)
    # 少量简化后的长边采用局部补偿，让面片在 3 mm 贴合设计附近仍不穿体。
    for _ in range(12):
        overlap=BVHTree.FromPolygons(p,ftri,all_triangles=True).overlap(body.tree)
        if not overlap:
            tree=BVHTree.FromPolygons(p,ftri,all_triangles=True)
            conflicts=[(a,b) for a,b in tree.overlap(tree) if a<b and not set(ftri[a]).intersection(ftri[b])]
            if conflicts:
                raise RuntimeError(f"皮基闭合后自交 {fraction} / {len(conflicts)}")
            return p,f,[smooth_points[i] for i in border]
        for i in {i for a,_ in overlap for i in ftri[a]}:
            _,normal,_,_=body.tree.find_nearest(p[i])
            p[i]+=normal*.001
    raise RuntimeError(f"披肩皮基无法在贴合间隙内消除穿插 {fraction} / {len(overlap)} / {tuple(p[ftri[overlap[0][0]][0]])}")


def fringe_arc(border,body):
    # 沿肩峰到后背布置顺序导点。对原皮基边缘取近邻后平滑，
    # 不沿着三角片锯齿走一圈，毛簇宽度按实际弧长计算。
    guides=[Vector(p) for p in ((.520,-.044,1.278),(.548,.071,1.31),(.553,.210,1.305),
                               (.488,.324,1.267),(.405,.404,1.233),
                               (.266,.444,1.215),(.128,.443,1.217),(.075,.432,1.236))]
    points=[]
    for guide in guides:
        neighbors=sorted(border,key=lambda p:(p-guide).length_squared)[:4]
        local=sum(neighbors,Vector())/len(neighbors)
        point,_,_,_=body.tree.find_nearest(guide.lerp(local,.31))
        points.append(point)
    smoothed=[]
    for i,(a,b) in enumerate(zip(points,points[1:])):
        before=points[max(0,i-1)]
        after=points[min(i+2,len(points)-1)]
        for j in range(5):
            t=j/5
            p=.5*(2*a+(b-before)*t+(2*before-5*a+4*b-after)*t*t+
                  (-before+3*a-3*b+after)*t*t*t)
            smoothed.append(body.tree.find_nearest(p)[0])
    smoothed.append(points[-1])
    return smoothed


def ribbon(patch, path, body, layer, teeth):
    spans=[0.]
    for a,b in zip(path,path[1:]):
        spans.append(spans[-1]+(b-a).length)
    total=spans[-1]
    sections=[]
    for i in range(2*teeth+1):
        s=(i+.25*(layer%2))*total/(2*teeth+.25*(layer%2))
        j=next((k for k in range(len(path)-1) if spans[k+1]>=s),len(path)-2)
        axis=(path[j+1]-path[j]).normalized()
        guide=path[j]+axis*(s-spans[j])
        contact,n,_,_=body.tree.find_nearest(guide)
        flow=axis.cross(n).normalized()
        wave=(.5-.5*math.cos(math.pi*i+.32*layer))*(.83+.17*math.sin(1.91*i+.72*layer))
        run=.016+.023*wave
        root=contact-flow*(.013+.023*(2-layer))+n*(.011+.0018*layer)
        belly=root+flow*(run*.53)+n*(.010+.002*wave+.0025*layer)
        tip=root+flow*run+n*(.007+.004*wave+.004*layer)
        tip.z-=(.006+.019*wave)*smooth((contact.y-.280)/.118)
        # 皮面侧的三角截面与外轮廓连成一条带，单独锁毛无需穿过躯干。
        row=[root,belly,tip]
        for p in row:
            seat,normal,_,_=body.tree.find_nearest(p)
            distance=(p-seat).dot(normal)
            if distance<.006:
                p+=normal*(.006-distance)
        sections.append(row)
    p=[]
    stations=[]
    for i,(root,belly,tip) in enumerate(sections):
        if i%2:
            stations.append((len(p),))
            p.append(tip)
        else:
            stations.append(tuple(range(len(p),len(p)+3)))
            p.extend((root,belly,tip))
    faces=[]
    for i in range(teeth):
        a,b,c=stations[2*i]
        peak=stations[2*i+1][0]
        d,e,f=stations[2*i+2]
        faces.extend(((a,b,e,d),(b,c,peak),(b,peak,e),(e,peak,f),
                      (c,a,peak),(a,d,peak),(d,f,peak)))
    faces.extend((tuple(reversed(stations[0])),stations[-1]))
    for _ in range(6):
        overlaps=BVHTree.FromPolygons(p,faces).overlap(body.tree)
        if not overlaps:
            break
        for i in {i for a,_ in overlaps for i in faces[a]}:
            _,normal,_,_=body.tree.find_nearest(p[i])
            p[i]+=normal*.0015
    else:
        raise RuntimeError(f"披肩第 {layer+1} 层毛簇与体表相交")
    start=len(patch.points)
    patch.ring(p)
    patch.faces.extend(tuple(start+i for i in face) for face in faces)
    return total/teeth


def mantle(body, rig, budget):
    obj=bpy.data.objects["WAL_Fur_Asymmetric_Mantle"]
    points,faces=original_shell(obj)
    old=Source(obj)
    for fraction in (.70,.69,.68,.67,.66,.65,.64,.63,.62,.58,.52):
        patch=Patch(old)
        try:
            outer,solid,border=closed_base(points,faces,body,fraction)
        except RuntimeError as failure:
            print(f"WAL_R2 mantle shell trial: {failure}",flush=True)
            continue
        patch.ring(outer)
        patch.faces.extend(solid)
        path=fringe_arc(border,body)
        arc=sum((b-a).length for a,b in zip(path,path[1:]))
        teeth=math.ceil(arc/.050)
        tris=sum(len(f)-2 for f in patch.faces)+3*(teeth*8+2)
        print(f"WAL_R2 mantle trial: ratio {fraction}, arc {arc:.3f} m, {tris}/{budget} tris",flush=True)
        if tris<=budget:
            widths=[ribbon(patch,path,body,layer,teeth) for layer in range(3)]
            break
    else:
        raise RuntimeError(f"披肩无法收进 {budget} 个三角面预算")
    def weights(p):
        side="L" if p.x>=0 else "R"
        arm=.31*smooth((abs(p.x)-.34)/.24)
        clavicle=.36*smooth((abs(p.x)-.11)/.40)
        spine=.20*smooth((p.y-.15)/.24)
        return {"JNT_Chest":1-arm-clavicle-spine,"JNT_UpperArm_"+side:arm,
                "JNT_Clavicle_"+side:clavicle,"JNT_Spine_02":spine}
    replace_patch(obj,patch,rig,[weights(p) for p in patch.points])
    print(f"WAL_R2 mantle: 3 bands / {teeth} tufts per band / average width {widths[0]:.4f} m / {tris} tris")
