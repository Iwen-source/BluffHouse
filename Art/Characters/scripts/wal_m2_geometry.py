"""在获准网格的工作副本添加披肩分层、闭合薄毛卡和织物包边。"""

from collections import defaultdict
import math

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

from wal_phase1_mesh import Patch, Source, bind, smooth
from wal_phase1_r2_outfit import fringe_arc
from verify_wal_geometry_r2 import shell_vertex_ids


def mesh_object(name, patch, rig, collection, weights, obj=None):
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata(patch.points,[],patch.faces)
    bm=bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    for face in mesh.polygons:
        face.use_smooth=True
    if obj:
        previous=obj.data
        obj.data=mesh
        obj.vertex_groups.clear()
        if not previous.users:
            bpy.data.meshes.remove(previous)
    else:
        obj=bpy.data.objects.new(name,mesh)
        collection.objects.link(obj)
        obj.parent=rig
    bind(obj,rig,[weights(p) for p in patch.points])
    return obj


def mantle_weights(p):
    side="L" if p.x>=0 else "R"
    arm=.31*smooth((abs(p.x)-.34)/.24)
    clavicle=.36*smooth((abs(p.x)-.11)/.40)
    spine=.20*smooth((p.y-.15)/.24)
    return {"JNT_Chest":1-arm-clavicle-spine,"JNT_UpperArm_"+side:arm,
            "JNT_Clavicle_"+side:clavicle,"JNT_Spine_02":spine}


def past_surface(point, body, margin):
    hit,normal,_,_=body.tree.find_nearest(point)
    distance=(point-hit).dot(normal)
    return point+normal*max(0,margin-distance)


def positions(path, count, phase=0):
    arc=[0.]
    for a,b in zip(path,path[1:]):
        arc.append(arc[-1]+(b-a).length)
    for i in range(count):
        s=arc[-1]*(i+.5+phase)/count
        j=next(k for k in range(len(path)-1) if arc[k+1]>=s)
        tangent=(path[j+1]-path[j]).normalized()
        yield path[j]+tangent*(s-arc[j]),tangent,arc[-1]/count


def alpha_card(patch, root, end, right, normal, width):
    # 同边界的双面弧片；中线有亚毫米间隔，镜头两侧均由外向面着色。
    root_width=width*.39
    tip_width=width*.24
    start=len(patch.points)
    center=root.lerp(end,.47)+normal*.004
    patch.ring([root-right*root_width,root+right*root_width,end+right*tip_width,
                end-right*tip_width,center+normal*.00008,center-normal*.00008])
    for i in range(4):
        j=(i+1)%4
        patch.faces.extend(((start+i,start+j,start+4),(start+j,start+i,start+5)))


def fur(body, rig):
    old=bpy.data.objects["WAL_Fur_Asymmetric_Mantle"]
    collection=old.users_collection[0]
    keep=shell_vertex_ids(old)
    shell=Patch(None)
    selected=sorted(keep)
    remap={k:i for i,k in enumerate(selected)}
    shell.ring([old.data.vertices[i].co.copy() for i in selected])
    shell.faces=[tuple(remap[i] for i in f.vertices) for f in old.data.polygons if f.vertices[0] in keep]
    # 皮基沿用审批版的闭合网格；只替换表面的三条装饰带。
    guide=fringe_arc(shell.points,body)
    mesh_object(old.name,shell,rig,collection,mantle_weights,old)
    foundation=BVHTree.FromPolygons(shell.points,shell.faces)
    layers=((.012,16,.001),(.009,21,.023),(.006,28,.044))
    cards=Patch(None)
    for index,(depth,count,inset) in enumerate(layers):
        patch=Patch(None)
        for i,(p,tangent,width) in enumerate(positions(guide,count,.18*(index%2))):
            contact,n,_,_=body.tree.find_nearest(p)
            across=tangent.cross(n).normalized()
            root=contact-across*(inset+.016)+n*(.015+.004*index)
            seat,_,_,_=foundation.find_nearest(root)
            root=past_surface(seat.lerp(root,.17),body,.006)
            reach=.037+.009*math.sin(2.14*i+.8*index)
            mid=root+across*reach*.50+n*(.020+.007*index)
            tip=root+across*reach+n*(.019+.008*index)
            tip.z-=.013*smooth((p.y-.26)/.15)
            start=len(patch.points)
            patch.tufts((root,mid,tip),n,((width*.395,depth*.30),(width*.50,depth*.50),
                         (.0012,.0012)),sections=4,twist=.042*i)
            for j in range(start,len(patch.points)):
                patch.points[j]=past_surface(patch.points[j],body,.005)
        obj=mesh_object(f"WAL_Mantle_Fur_Tier_{index+1}",patch,rig,collection,mantle_weights)
        obj["fur_thickness_m"]=depth
        obj["fur_tuft_width_m"]=sum(w for _,_,w in positions(guide,count))/count
    for p,tangent,width in positions(guide,34,.16):
        contact,n,_,_=body.tree.find_nearest(p)
        direction=tangent.cross(n).normalized()
        root=past_surface(contact-direction*.059+n*.026,body,.007)
        seat,_,_,_=foundation.find_nearest(root)
        root=past_surface(seat.lerp(root,.27),body,.007)
        end=past_surface(root+direction*.032+n*.006,body,.007)
        alpha_card(cards,root,end,tangent,n,width)
    obj=mesh_object("WAL_Mantle_FurCard",cards,rig,collection,mantle_weights)
    obj["fur_tuft_width_m"]=sum(w for _,_,w in positions(guide,34))/34
    for sign,side in ((1,"L"),(-1,"R")):
        patch=Patch(None)
        old=bpy.data.objects["WAL_Mustache_"+side]
        components=defaultdict(list)
        for i,v in enumerate(old.data.vertices):
            components[i//18].append(v.co.copy())
        for i,group in sorted(components.items()):
            if len(group)!=18:
                raise RuntimeError("八字须的控制截面数量异常")
            a=sum(group[9:12],Vector())/3
            b=sum(group[15:18],Vector())/3
            axis=(b-a).normalized()
            n=Vector((0,-1,0))
            right=axis.cross(n).normalized()
            stagger=(i%3-1)*.0027 + ((i*7)%9-4)*.0008
            root=past_surface(a+n*(.006+stagger),body,.003)
            end=past_surface(b+axis*.014+n*(.011+stagger),body,.003)
            start=len(patch.points)
            prior=len(patch.faces)
            alpha_card(patch,root,end,right,n,.010+.003*(1-i/10))
            shift=0.
            for point in patch.points[start:]:
                hit,_,_,_=body.tree.ray_cast(Vector((point.x,-1,point.z)),Vector((0,1,0)))
                if hit is not None:
                    shift=min(shift,hit.y-.003-point.y)
            for point in patch.points[start:]:
                point.y+=shift-(.007 if side=="R" and i==1 else 0.)
            faces=[tuple(j-start for j in f) for f in patch.faces[prior:]]
            for _ in range(12):
                if not BVHTree.FromPolygons(patch.points[start:],faces,all_triangles=True).overlap(body.tree):
                    break
                for point in patch.points[start:]:
                    point.y-=.002
            else:
                del patch.points[start:]
                del patch.faces[prior:]
        mesh_object(f"WAL_Mustache_FurCard_{side}",patch,rig,old.users_collection[0],
                    lambda p:{"JNT_Head":1})


def edge_binding(obj, rig, name, center, length, count, weights):
    surface=Source(obj)
    patch=Patch(None)
    rows=[]
    # 两层轮廓经裁边后相隔 3.5 mm；收圆上下缘。
    for height,offset in ((-.5,.002),(-.35,.0055),(.35,.0055),(.5,.002)):
        xyz=[]
        for j in range(count):
            angle=math.tau*j/count
            n=Vector((math.sin(angle),-math.cos(angle),0))
            origin=center.copy()
            origin.z+=height*length
            p,_,_=surface.cast_out(origin,n,.44)
            xyz.append(p+n*offset)
        rows.append(patch.ring(xyz))
    for a,b in zip(rows,rows[1:]+rows[:1]):
        patch.join(a,b)
    trim=mesh_object(name,patch,rig,obj.users_collection[0],lambda p:weights)
    trim["cloth_binding_thickness_m"]=.0035


def build(rig, skin):
    fur(Source(skin),rig)
    hat=bpy.data.objects["WAL_Sailor_Cap"]
    edge_binding(hat,rig,"WAL_Hat_Worn_Binding",Vector((0,.0127,1.758)),.008,32,{"JNT_Hat":1})
    for side,sign in (("L",1),("R",-1)):
        cuff=bpy.data.objects["WAL_Trouser_Cuff_"+side]
        edge_binding(cuff,rig,"WAL_Trouser_Worn_Binding_"+side,Vector((sign*.284,.048, .185)),.007,
                     20,{"JNT_Calf_"+side:.86,"JNT_Foot_"+side:.14})
