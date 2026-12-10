"""从 M2 R1 生成 CH01 M2 R2。供 Blender 后台执行，可先输出到暂存根目录。"""

import argparse
from collections import defaultdict
from hashlib import sha256
from itertools import combinations
import json
from pathlib import Path
from random import Random
import shutil
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_wal_m2_lookdev_r1 import geometry_gate, assign, MAX_BYTES
from phase0_character_geometry import Surface
from texture_wal_ref_v2 import check_uv, pads, raster_ids, triangle_tables
from verify_wal_geometry_r1 import eye_measurement, garment_metrics, protected_assets
from wal_m2_atlas import NAME, ID, SETS, prepare, face_groups
from wal_m2_bake import R_LIMITS, coordinates, observe, summarize, vec_normal, write_png
from wal_m2_geometry import alpha_card, mantle_weights, mesh_object
from wal_m2_palette import ROLE, bound, color_blend, peak, ramp, relief, shade, waves
from wal_phase1_mesh import Patch, Source

NAME_R2 = "CH01_WAL_M2_lookdev_r2"
MANTLE = "WAL_Fur_Asymmetric_Mantle"
FUR_SUBDIR = Path("textures/CH01_WAL/r2")
GRAIN = np.random.default_rng(2418).random((64, 64, 64), dtype=np.float32)
Z_DOWN = Vector((0, 0, -1))
FRONT = Vector((0, -1, 0))


def noise(p, frequency):
    # 共享的连续三维标量场，跨 UV 缝一致。
    scaled = p * frequency
    cell = np.floor(scaled).astype(np.int32)
    fx, fy, fz = ramp(scaled-cell).T
    i, j, k = (cell & 63).T
    ni, nj, nk = ((cell+1) & 63).T
    a = (1-fx)*GRAIN[i,j,k] + fx*GRAIN[ni,j,k]
    b = (1-fx)*GRAIN[i,nj,k] + fx*GRAIN[ni,nj,k]
    c = (1-fx)*GRAIN[i,j,nk] + fx*GRAIN[ni,j,nk]
    d = (1-fx)*GRAIN[i,nj,nk] + fx*GRAIN[ni,nj,nk]
    return ((1-fy)*a + fy*b)*(1-fz) + ((1-fy)*c + fy*d)*fz


def spot_field(p):
    x, y, z = p.T
    side = abs(x)
    f = ramp((-y-.055)/.26)
    zones = np.maximum.reduce((
        peak(z,1.32,.10)*peak(side,.38,.30)*ramp((y+.12)/.22),
        peak(side,.25,.076)*peak(z,1.64,.071)*peak(y,.023,.176),
        .92*f*peak(z,1.697,.066)*peak(side,.191,.096),
        peak(side,.62,.15)*peak(z,1.09,.15),
        peak(side,.446,.115)*peak(z,.88,.23)*ramp((-y+.03)/.35),
        .52*peak(z,1.331,.052)*f*peak(side,.13,.15),
        .46*f*peak(z,1.545,.089)*peak(side,.212,.109),
    ))
    # 低频斑块由较密的次级斑驳打断，避免网格式排列。
    ink = .60*noise(p,57) + .28*noise(p,99) + .12*noise(p,165)
    return ink-.28*(1-zones)


def skin_features(p):
    x,y,z=p.T
    ax=abs(x)
    front=ramp((-y-.027)/.13)
    neck=ramp((.320-ax)/.14)*ramp((-y-.017)/.09)
    fold=z-.27*x*x-.012*np.sin(8*x+4*y)
    neck_fold=.52*peak(fold,1.287,.010)+.86*peak(fold,1.326,.009)+.50*peak(fold,1.357,.0065)
    corner=peak(ax,.188,.064)*peak(z,1.627-.24*(ax-.188),.054)*front
    corner_phase=460*(z-1.641)+19*(ax-.164)+812*(ax-.164)**2
    pad=peak(ax,.108,.112)*peak(z,1.514,.055)*front*ramp((-y-.14)/.1)
    ear=peak(ax,.251,.042)*peak(z,1.631,.061)
    hand=peak(z,.76,.126)*ramp((ax-.59)/.13)
    face=front*peak(z,1.61,.151)
    return neck, neck_fold, corner, corner_phase, pad, ear, hand, face


def fur_grain(p):
    x,y,z=p.T
    # 对横跨皮基的流向拉伸噪声，控制根缝、长纤维和小撮交接。
    side=x+.17*y+.12*np.sin(4.5*y+3.2*z)
    across=y+.21*x+.035*np.sin(14*x+9*z)
    return np.stack((side,across,z*.27),axis=1)


def mantle_finish(p):
    q=fur_grain(p)
    fibers=noise(q,196)
    locks=noise(q,49)
    nap=noise(q,25)
    tip=bound(.21+.56*locks+.23*fibers+.15*(nap-.5))
    seam=.79*ramp((.42-locks)/.32)*ramp((.56-nap)/.32)
    dust=ramp((p[:,1]-.29)/.18)*ramp((1.273-p[:,2])/.115)
    color=color_blend("6F5844","C4B39A",tip)
    color=color_blend(color,"3E291E",seam+.19*dust)
    return color, .81+.065*locks+.028*dust, 1-.28*seam-.18*dust


def whisker_pigment(v, strand):
    color=color_blend("4A3B31","9A8A76",ramp((v-.13)/.88))
    return color*(.91+.09*strand[:,None])


def look(kind,p,n,local,spot_threshold):
    c,r,m,ao,sss,alpha,roles=shade("mantle_base" if kind=="mantle_outer" else kind,p,n,local)
    if kind=="mantle_outer":
        c,r,ao=mantle_finish(p)
    elif kind=="mantle_tuft":
        v=local[:,1]
        q=fur_grain(p)
        flow=.67*noise(q,108)+.33*noise(q,228)
        c=color_blend("6F5844","C4B39A",bound(.075+.43*ramp((v-.02)/.99)+.43*flow))
        c=color_blend(c,"6F5844",.16*ramp((p[:,1]-.31)/.16)*ramp((1.28-p[:,2])/.13))
        r=.80+.067*flow
    elif kind=="mantle_card":
        u,v=local.T
        lateral=u-.5+.027*np.sin(9*v)
        taper=.47*(1-.72*v**1.2)
        fibers=.64+.36*np.cos(109*lateral+6*v+1.7*np.sin(12*lateral-5*v))
        alpha=ramp((taper-abs(lateral))/.124)*ramp((1-v)/.25)
        alpha*=1-.59*(1-fibers)*ramp((v-.16)/.65)
        c=color_blend("6F5844","C4B39A",bound(.19+.59*ramp((v-.12)/.94)+.23*(fibers-.5)))
    elif kind in {"mustache","mustache_card"}:
        u,v=local.T
        strand=noise(p*np.array((.19,1,1)),213)
        c=whisker_pigment(v,strand)
        r=.83+.05*v
        if kind=="mustache_card":
            lateral=u-.5+.023*np.sin(6*v)
            taper=.46*(1-.69*v**1.4)
            filaments=.71+.29*np.cos(103*lateral+8*v+1.8*np.sin(16*lateral-6*v))
            alpha=ramp((taper-abs(lateral))/.15)*ramp((1-v)/.27)
            alpha*=1-.64*(1-filaments)*ramp((v-.16)/.67)
    elif kind=="skin":
        x,y,z=p.T
        variation=bound(.5+.24*waves(x,y,z))
        front=ramp((-y-.010)/.145)
        ax=abs(x)
        belly=np.maximum.reduce((
            front*ramp((.41-ax)/.115)*ramp((1.36-z)/.135)*ramp((z-.66)/.09),
            front*peak(z,1.431,.056)*ramp((.27-ax)/.090),
            ramp((y-.057)/.050)*ramp((ax-.52)/.09)*peak(z,.751,.119)))
        brow=front*peak(z,1.649,.061)*peak(ax,.125,.084)
        r=(.70+.034*variation)*(1-brow)+.52*brow
        r=r*(1-belly)+(.68+.10*variation)*belly
        c=color_blend("5A4A42","8E7766",belly)
        neck,neck_fold,corner,cphase,pad,ear,hand,face=skin_features(p)
        pits=ramp((.34-noise(p,258))/.25)
        groove=.18*neck*neck_fold+.115*corner*peak(np.sin(cphase),-1,.37)
        groove+=.11*pad*pits+.11*ear*peak(np.cos(260*z+180*y),-1,.27)
        ink=ramp((spot_field(p)-spot_threshold)/.165)
        c=color_blend(c,"382A24",ink*(.86+.14*noise(p,223)))
        c*=1-(groove+.044*face*pits+.039*hand*pits)[:,None]
        r=r*(1-ink)+.78*ink
        roles[:]=ROLE["皮肤主色"]
        roles[belly>=.5]=ROLE["腹部浅色"]
        roles[ink>=.65]=ROLE["皮肤斑点"]
        mouth=front*peak(z,1.437+.075*ax,.012)*ramp((.132-ax)/.040)*ramp((-y-.226)/.065)
        c=color_blend(c,"4E2326",mouth)
        r=r*(1-mouth)+(.28+.10*variation)*mouth
        roles[mouth>=.61]=ROLE["口腔与唇内缘"]
        ao=1-groove-.13*ink-.10*mouth
    return c,r,m,ao,sss,alpha,roles


def surface_relief(kind,p,local):
    if kind=="skin":
        x,y,z=p.T
        neck,neck_fold,corner,cphase,pad,ear,hand,face=skin_features(p)
        pores=peak(noise(p,253),.22,.205)
        follicles=ramp((.46-noise(p,172))/.34)**2
        pore_noise=noise(p,372)-.5
        return (-.0010*neck_fold*neck+.00034*np.sin(cphase)*corner
                -.00072*follicles*pad-.00033*pores*(face+.42*hand)
                +.00024*pore_noise*(face+.5*hand)
                +.00018*np.cos(260*z+180*y)*ear
                +.00031*np.cos(258*z+70*abs(x)+2*np.sin(23*x))*hand)
    if kind in {"boot","sole"}:
        # 交错坐标打破三维格点的相关性，两个尺度共享球形起伏。
        x,y,z=p.T
        q=np.stack((.80*x+.60*z,.36*x+.80*y-.48*z,-.48*x+.60*y+.64*z),axis=1)
        fine=noise(q,330)
        pebble=ramp((noise(q,187)-.18)/.63)
        return (.00011 if kind=="sole" else .00024)*pebble + .000066*fine
    if kind.startswith("mantle"):
        q=fur_grain(p)
        return .00049*noise(q,219)+.00034*noise(q,64)+.00014*noise(q,317)
    if kind.startswith("mustache"):
        return .00020*noise(p*np.array((.16,1,1)),256)
    return relief(kind,p,local)


def mantle_outside(garment, body):
    exterior = set()
    for polygon in garment.data.polygons:
        point, normal, _, _ = body.tree.find_nearest(polygon.center)
        if polygon.normal.dot(normal) > .30 and (polygon.center-point).dot(normal) > .0065:
            exterior.add(polygon.index)
    return exterior


def triangle_surface(points, faces):
    return BVHTree.FromPolygons(points, faces)


def self_overlap(tree,faces):
    return sum(a<b and not set(faces[a]).intersection(faces[b]) for a,b in tree.overlap(tree))


def append_patch(destination, source):
    start = len(destination.points)
    destination.points.extend(source.points)
    destination.faces.extend(tuple(start+i for i in face) for face in source.faces)


def mantle_patch(outside, position, normal, direction, width, depth, reach, card):
    def raised(offset, height):
        target = position + direction*offset
        point, n, _, distance = outside.tree.find_nearest(target)
        # 允许肩前缘的毛梢挑出少量余量，根部始终留在外侧。
        if offset and target.y < .043 and distance > .007:
            point = point.lerp(target, min(.60,.016/distance))
        return point+n*height

    right = direction.cross(normal).normalized()
    root = raised(0, .0023 if card else .0043)
    end = raised(reach, .0062 if card else .0048)
    patch = Patch(None)
    if card:
        alpha_card(patch,root,end,right,normal,width)
    else:
        mid = raised(reach*.53,.0030+depth*.5)
        patch.tufts((root,mid,end),normal,
                    ((width*.26,.0014),(width*.50,depth*.5),(.0021,.00060)),sections=5)
        patch.faces=[(face[0],face[i],face[i+1]) for face in patch.faces for i in range(1,len(face)-1)]
    return patch


def groom_mantle(rig, body, exterior):
    garment = bpy.data.objects[MANTLE]
    outside = Source(garment, keep=lambda poly: poly.index in exterior)
    shell = Source(garment)
    random = Random(691)
    areas = np.asarray([tri.area for tri in outside.parts])
    selected = random.choices(outside.parts, weights=areas, k=1800)
    samples=[]
    for tri in selected:
        a,b = random.random(), random.random()
        if a+b>1:
            a,b=1-a,1-b
        p,q,r = (outside.points[i] for i in tri.vertices)
        point=p+(q-p)*a+(r-p)*b
        samples.append((point,tri.normal.copy()))
    placed=[]
    details={}
    tiers=((.012,16,.050,.076,5),(.009,21,.040,.069,7),
           (.006,28,.030,.062,9),(0,50,.026,.048,15))
    for tier,(depth,count,width,reach,front_quota) in enumerate(tiers):
        batch=Patch(None)
        roots=[]
        rejects=set()
        length=[]
        for index in range(count):
            for _ in range(150):
                front_only=index<front_quota
                candidates=random.sample(range(len(samples)),100)
                indices=[i for i in candidates if i not in rejects
                         and (not front_only or samples[i][0].y<.074)]
                if not indices:
                    continue
                def spacing(i):
                    p,_=samples[i]
                    same=min(((p-q).length_squared for q in roots),default=.06)
                    across=min(((p-q).length_squared for q,_ in placed),default=.06)
                    return min(same,.0025)+.88*across
                chosen=max(indices,key=spacing)
                p,n=samples[chosen]
                outward=Vector((.34 if p.x>.05 else -.26, -.68 if p.y<.211 else .48, -.72))
                outward+=Vector((.23*(random.random()-.5),.44*(random.random()-.5),0))
                direction=(outward-n*outward.dot(n)).normalized()
                actual_reach=reach*(.83+.25*random.random())
                piece=mantle_patch(outside,p,n,direction,width,depth,actual_reach,not depth)
                test=triangle_surface(piece.points,piece.faces)
                if (self_overlap(test,piece.faces) or test.overlap(shell.tree) or test.overlap(body.tree)
                    or any(test.overlap(other) for q,other in placed if (p-q).length<.23)):
                    rejects.add(chosen)
                    continue
                append_patch(batch,piece)
                placed.append((p,test))
                roots.append(p)
                length.append(actual_reach)
                break
            else:
                raise RuntimeError(f"披肩第 {tier+1} 层只排入 {index}/{count} 束")
        name = f"WAL_Mantle_Fur_Tier_{tier+1}" if depth else "WAL_Mantle_FurCard"
        obj=mesh_object(name,batch,rig,garment.users_collection[0],mantle_weights,bpy.data.objects[name])
        obj["fur_tuft_width_m"]=width
        obj["fur_thickness_m"]=depth
        obj["fur_count"]=count
        details[name]={"pieces":count,"front_roots":sum(p.y<.074 for p in roots),
                       "shoulder_top_roots":sum(p.z>=1.32 for p in roots),
                       "width_m":width,"nominal_reach_m":sum(length)/count}
    return details


def groom_whiskers(rig, body):
    counts={}
    for side in ("L","R"):
        core=bpy.data.objects["WAL_Mustache_"+side]
        output=bpy.data.objects["WAL_Mustache_FurCard_"+side]
        surface=Source(core)
        patch=Patch(None)
        accepted=[]
        for index in range(10):
            points=surface.points[index*18:(index+1)*18]
            start=sum(points[9:12],Vector())/3
            shoulder=sum(points[12:15],Vector())/3
            tip=sum(points[15:18],Vector())/3
            axis=(tip-start).normalized()
            across=axis.cross(FRONT).normalized()
            for trim,wide in ((.0,.017),(.13,.016),(.27,.0145),(.40,.0125)):
                root=start.lerp(shoulder,trim)
                end=tip.lerp(shoulder,.16+trim*.40)+axis*.001
                mid=shoulder.lerp(end,trim*.25)
                half=wide*(1-.13*index/9)
                piece=Patch(None)
                perimeter=[root-across*half*.38,root+across*half*.38,mid+across*half*.43,
                           end+across*half*.17,end-across*half*.17,mid-across*half*.43]
                for section in ((0,1),(2,5),(3,4)):
                    a,b=(perimeter[j] for j in section)
                    center=a.lerp(b,.5)
                    origins=(Vector((p.x,-1,p.z)) for p in (a,center,b))
                    hits=[tree.ray_cast(origin,-FRONT)[0] for origin in origins for tree in (surface.tree,body.tree)]
                    y=min([center.y]+[hit.y for hit in hits if hit is not None])-.0022
                    a.y=b.y=y
                center=perimeter[2].lerp(perimeter[5],.5)+FRONT*.0019
                piece.ring(perimeter+[center+FRONT*.00009,center-FRONT*.00009])
                for i in range(6):
                    j=(i+1)%6
                    piece.faces.extend(((i,j,6),(j,i,7)))
                for _ in range(17):
                    probe=triangle_surface(piece.points,piece.faces)
                    if not (self_overlap(probe,piece.faces) or probe.overlap(body.tree) or probe.overlap(surface.tree)
                            or any(probe.overlap(other) for other in accepted)):
                        append_patch(patch,piece)
                        accepted.append(probe)
                        break
                    for point in piece.points:
                        point.y-=.001
                else:
                    continue
                break
        if len(accepted)<6:
            raise RuntimeError(f"八字须 {side} 只排入 {len(accepted)} 束")
        mesh_object(output.name,patch,rig,core.users_collection[0],lambda p:{"JNT_Head":1},output)
        counts[side]=len(accepted)
    return counts


def world_areas(pos):
    return np.linalg.norm(np.cross(pos[:,1]-pos[:,0],pos[:,2]-pos[:,0]),axis=1)*.5


def calibrate_spots(pos):
    # 按每个三角面的等面积子样本求阈值，最终覆盖率另从烘焙像素复测。

    barycentrics=[]
    for i in range(8):
        for j in range(8-i):
            a,b = (i+1/3)/8,(j+1/3)/8
            barycentrics.append((1-a-b,a,b))
            if i+j<7:
                a,b=(i+2/3)/8,(j+2/3)/8
                barycentrics.append((1-a-b,a,b))
    sample=np.einsum("ij,tjk->tik",np.asarray(barycentrics,np.float32),pos).reshape(-1,3)
    values=spot_field(sample)
    weights=np.repeat(world_areas(pos)/len(barycentrics),len(barycentrics))
    order=np.argsort(values)
    cutoff=values[order[np.searchsorted(np.cumsum(weights[order]),weights.sum()*.898)]]
    return float(cutoff)-.165*.60139


def existing_atlas(entries,group):
    table=triangle_tables(entries)
    check_uv(table[0],group,table[4])
    return table


def area_bucket(data,name,weight):
    data[name]+=float(weight.sum())


def bake_atlas(group,tables,textures,stats,areas,skin_threshold,exterior):
    uv,pos,parts,normals,owners,tangents=tables
    size=SETS[group]
    coords_local=coordinates(owners,parts)
    for i in np.flatnonzero(parts==ID["mantle_tuft"]):
        coords_local[i,:,1]=(np.asarray(owners[i][2])%15//5)*.5
    whisker_grid=np.array(((0,0),(1,0),(1,.54),(1,1),(0,1),(0,.54),(.5,.54),(.5,.54)),np.float32)
    for i in np.flatnonzero(parts==ID["mustache_card"]):
        coords_local[i]=whisker_grid[np.asarray(owners[i][2])%8]
    exterior_tri=np.array([name==MANTLE and face in exterior for name,face,_ in owners])
    ids=raster_ids(uv,size)
    uvpx=(uv*size).astype(np.float32)
    e,f=uvpx[:,1]-uvpx[:,0],uvpx[:,2]-uvpx[:,0]
    det=e[:,0]*f[:,1]-e[:,1]*f[:,0]
    area_per_pixel=world_areas(pos)/(.5*abs(det))
    color=np.zeros((size,size,4 if group=="FurCard" else 3),np.uint8)
    normal=np.full((size,size,3),[128,128,255],np.uint8)
    mask=np.full((size,size,4),[0,255,0,76],np.uint8)
    resolution={"HeadHand":.060,"BodyOutfit":.059,"FurCard":.045}[group]
    for lo in range(0,size,80):
        yy,xx=np.nonzero(ids[lo:lo+80]>=0)
        yy+=lo
        t=ids[yy,xx]
        dx,dy=xx+.5-uvpx[t,0,0],yy+.5-uvpx[t,0,1]
        u=((dx*f[t,1]-dy*f[t,0])/det[t]).astype(np.float32)
        v=((e[t,0]*dy-e[t,1]*dx)/det[t]).astype(np.float32)
        bary=np.stack((1-u-v,u,v),axis=1)
        def interp(table):
            return np.einsum("ij,ijk->ik",bary,table[t])
        points=interp(pos)
        n=vec_normal(interp(normals))
        frame=interp(tangents)
        tx=vec_normal(frame[:,:3]-n*np.sum(frame[:,:3]*n,axis=1,keepdims=True))
        ty=np.cross(n,tx)*np.where(frame[:,3,None]<0,np.float32(-1),np.float32(1))
        local=interp(coords_local)
        kinds=parts[t].copy()
        kinds[exterior_tri[t]]=-1
        for tag in np.unique(kinds):
            mark=kinds==tag
            kind="mantle_outer" if tag==-1 else NAME[tag]
            p,lc=points[mark],local[mark]
            c,r,m,ao,sss,alpha,roles=look(kind,p,n[mark],lc,skin_threshold)
            for role in np.unique(roles):
                if role in R_LIMITS:
                    chosen=roles==role
                    r[chosen]=np.clip(r[chosen],*R_LIMITS[role])
            coords=yy[mark],xx[mark]
            if color.shape[2]==4:
                color[coords]=np.rint(np.column_stack((c,np.rint(alpha*21)*255/21))).astype(np.uint8)
            else:
                color[coords]=(2*np.rint(c/2) if kind=="skin" else np.rint(c)).astype(np.uint8)
            ao_steps=31 if kind=="skin" else 63
            channels=np.stack((m,np.rint(ao*ao_steps)/ao_steps,sss,1-np.rint(r*100)/100),axis=1)
            mask[coords]=np.rint(channels*255).astype(np.uint8)
            eps=.00051
            ex,ey=tx[mark]*eps,ty[mark]*eps
            sx=-(surface_relief(kind,p+ex,lc)-surface_relief(kind,p-ex,lc))/(2*eps)
            sy=-(surface_relief(kind,p+ey,lc)-surface_relief(kind,p-ey,lc))/(2*eps)
            step=.035 if kind in {"boot","sole"} else resolution
            sx,sy=np.rint(sx/step)*step,np.rint(sy/step)*step
            bump=vec_normal(np.stack((sx,sy,np.ones_like(sx)),axis=1))
            normal[coords]=np.rint((bump*.5+.5)*255).astype(np.uint8)
            observe(stats,group,np.full(len(p),ID["mantle_base"] if tag==-1 else tag),
                    roles,alpha,color[coords],mask[coords])
            weight=area_per_pixel[t[mark]]
            if kind=="skin":
                area_bucket(areas,"skin",weight[roles!=ROLE["口腔与唇内缘"]])
                area_bucket(areas,"spots",weight[roles==ROLE["皮肤斑点"]])
            elif kind=="mantle_outer":
                # 与根尖色段的距离小于与皮基色的距离，才算纤维可见区域。
                pixel=color[coords].astype(np.float32)
                root=np.array([111,88,68])
                axis=np.array([196,179,154])-root
                t_color=bound(np.sum((pixel-root)*axis,axis=1)/(axis@axis))
                fur_distance=np.linalg.norm(pixel-(root+t_color[:,None]*axis),axis=1)
                leather_distance=np.linalg.norm(pixel-np.array([62,41,30]),axis=1)
                area_bucket(areas,"mantle_outer",weight)
                area_bucket(areas,"mantle_fur",weight[(fur_distance<.85*leather_distance)&(t_color>=.13)])
    filled=ids>=0
    pad,index=pads(filled,6 if size>=2048 else 4)
    files=[]
    for label,data in (("BaseColor",color),("Normal",normal),("Mask",mask)):
        data[pad]=data.reshape(-1,data.shape[2])[index]
        path=textures/f"T_CHR_WAL_{group}_{label}.png"
        write_png(path,data)
        files.append(path)
    print(f"WAL_M2_R2 bake {group} covered={filled.sum()} bytes={sum(p.stat().st_size for p in files)}",flush=True)
    return files


def asset_signature(rig,objects,changed):
    bones=tuple((b.name,b.parent.name if b.parent else None,tuple(b.matrix_local[i][:] for i in range(4)),
                 b.use_deform) for b in rig.data.bones)
    signature={}
    for obj in objects:
        if obj.name in changed:
            continue
        mesh=obj.data
        keys=mesh.shape_keys.key_blocks if mesh.shape_keys else ()
        signature[obj.name]=(tuple(tuple(v.co) for v in mesh.vertices),
                             tuple(tuple(f.vertices) for f in mesh.polygons),
                             tuple(tuple((g.group,g.weight) for g in v.groups) for v in mesh.vertices),
                             tuple((k.name,tuple(tuple(p.co) for p in k.data)) for k in keys))
    return bones,signature


def validate_colors(rows):
    # 容许单个 8 位通道的量化步长。混色条目按规范锚点间通道范围核验。
    limits=((.52,.74,0,0),(.68,.78,0,0),(.78,.78,0,0),(.35,.58,0,0),
            (.28,.38,0,0),(.12,.12,0,0),(.08,.08,0,0),(.78,.88,0,0),
            (.88,.94,0,0),(.45,.68,0,0),(.22,.55,.35,.92),(.28,.46,.35,.90),
            (.84,.92,0,0),(.40,.88,0,0),(.42,.68,0,.85))
    for (name,row),(lo,hi,mlo,mhi) in zip(rows.items(),limits,strict=True):
        r,m=row["roughness_mean"],row["metallic_mean"]
        if not (lo-1/255<=r<=hi+1/255 and mlo-1/255<=m<=mhi+1/255):
            raise RuntimeError(f"色卡粗糙度或金属均值超界：{name}, R={r}, M={m}")
        # 规范给 Hex 锚点，无 RGB 数值容差。RGB 均值展示在报告中供目审。
        row["roughness_metallic_pass"]=True


def write_report(folder, textures, rows, uv, areas, groom, geometry, hashes):
    size=sum(p.stat().st_size for p in textures)
    mantle=areas["mantle_fur"]/areas["mantle_outer"]
    spots=areas["spots"]/areas["skin"]
    if not (mantle>=.70 and .08<=spots<=.12 and len(textures)==12 and size<=MAX_BYTES):
        raise RuntimeError(f"覆盖或贴图超界：披肩 {mantle:.2%}，斑点 {spots:.2%}，{size} 字节")
    validate_colors(rows)
    report={"measurements":{"mantle_exterior_fur_fraction":mantle,"skin_spot_fraction":spots,
                            "sampled_surface_m2":dict(areas)},
            "geometry":geometry,"groom":groom,"samples":rows,"uv_density":uv,
            "sources_sha256":hashes,
            "textures":{"bytes_total":size,"directory":FUR_SUBDIR.as_posix(),
                        "pngs":{p.name:p.stat().st_size for p in sorted(textures)}}}

    lines=["# CH01 海象 M2 Round 2 色卡实测","",
           "BaseColor 为通过 Alpha Clip 的 RGBA 图素或 RGB 图素的 sRGB 均值，保留根尖过渡、阴影、磨边和局部污渍。"
           "粗糙度由 Mask A 反算，金属度读取 Mask R。数值验收允许一个 8 位量化步长。皮肤色每通道最大量化差 1，精细法线保持独立。"
           "规范 Hex 是各层配色锚点，混合后的实测均值列在下表。角膜保持 Coat 1.0、IOR 1.38、Roughness 0.03。",
           "",
           "| 部件 | 目标 Hex | R 规范 | M 规范 | BaseColor 均值 | R 均值 | M 均值 | 图素数 |",
           "|---|---|---|---|---|---:|---:|---:|"]
    for name,row in rows.items():
        lines.append(f'| {name} | {row["target_hex"]} | {row["target_roughness"]} | {row["target_metallic"]} | '
                     f'{row["mean_hex"]} | {row["roughness_mean"]:.4f} | {row["metallic_mean"]:.4f} | {row["texel_samples"]:,} |')
    lines+=["","## 面积与毛簇分布","",
            f'- **披肩外表面毛皮覆盖 {mantle:.2%}**（{areas["mantle_fur"]:.4f} / {areas["mantle_outer"]:.4f} m²）。'
            "外侧由闭合皮基相对身体外法向和贴体距离筛选。图素按所在三角面的 UV 至实际面积比例加权，"
            "颜色须比皮基色更接近根尖色段，且达到根尖色段长度的 13%。只统计皮基表层，毛簇与毛卡不重复计面积。",
            f'- **皮肤斑点面积 {spots:.2%}**（{areas["spots"]:.4f} / {areas["skin"]:.4f} m²）。'
            "采用同样的面积加权。斑点混合权重达到 0.65 才计入，口腔、眼睛、獠牙和服饰不计入分母。",
            f'- 八字须左侧 {groom["whiskers"]["L"]} 束、右侧 {groom["whiskers"]["R"]} 束毛卡，目标根色 `#4A3B31`、梢色 `#9A8A76`。'
            "水手靴的着色与粗糙度配方沿用 R1，鞋面法线采用两级随机粒纹。",
            "",
            "| 披肩分层 | 束数 | 前肩及前胸根部 | 肩顶根部 | 平均延展 |",
            "|---|---:|---:|---:|---:|"]
    for name,row in groom["mantle"].items():
        lines.append(f'| {name} | {row["pieces"]} | {row["front_roots"]} | {row["shoulder_top_roots"]} | '
                     f'{row["nominal_reach_m"]*100:.1f} cm |')
    lines+=["","## UV 与贴图","",
            f'- {geometry["character_triangles"]:,} 角色 tris，含可拆附件 {geometry["scene_triangles"]:,} tris。'
            f'本轮 12 张外部 PNG 共 **{size/1_000_000:.3f} MB**（{size:,} 字节），位于 `{FUR_SUBDIR.as_posix()}`。'
            "R1 的贴图仍在上一层，可独立打开。",
            "- Alpha Clip 阈值为 0.45，双面。Normal 为 OpenGL Y+。Mask R/G/B/A 分别为金属度、AO、皮肤/Detail、光滑度。",
            "",
            "| UV 集 | UV 岛 | 覆盖率 | 部件线密度最大偏差 |",
            "|---|---:|---:|---:|"]
    for group,row in uv.items():
        lines.append(f'| {group} | {row["islands"]} | {row["coverage"]:.2%} | {row["max_relative_density_deviation"]:.3%} |')
    lines+=["","| 外部 PNG | 字节 |","|---|---:|"]
    for path in sorted(textures):
        lines.append(f"| `{path.name}` | {path.stat().st_size:,} |")
    (folder/(NAME_R2+"_color_check.md")).write_text("\n".join(lines)+"\n",encoding="utf-8")
    print(f"WAL_M2_R2 acceptance spots={spots:.4%} mantle={mantle:.4%} texture_bytes={size}",flush=True)
    return report


def soft_accessories():
    return [obj for obj in bpy.context.scene.objects if obj.type=="MESH" and
            ("Mantle_Fur" in obj.name or "Mustache_FurCard" in obj.name)]


def build(source_root,output_root):
    r1=source_root/"work/CH01_WAL_M2_lookdev_r1.blend"
    approved=source_root/"approved/CH01_WAL_A_approved_v1.blend"
    if Path(bpy.data.filepath).resolve()!=r1:
        raise RuntimeError(f"请用 Blender 后台打开 {r1}")
    sources={p.name:sha256(p.read_bytes()).hexdigest() for p in (r1,approved)}
    protected_assets(source_root)
    skin=bpy.data.objects["SM_CHR_WAL_RigSkin"]
    rig=skin.parent
    body=Source(skin)
    objects=[x for x in bpy.context.scene.objects if x.type=="MESH"]
    changed={obj.name for obj in soft_accessories()}
    before=asset_signature(rig,objects,changed)
    exterior=mantle_outside(bpy.data.objects[MANTLE],body)
    groom={"mantle":groom_mantle(rig,body,exterior),"whiskers":groom_whiskers(rig,body)}
    print(f"WAL_M2_R2 groom {groom}",flush=True)
    bpy.context.view_layer.update()
    after=asset_signature(rig,objects,changed)
    if before!=after or not all(b.name.startswith("JNT_") for b in rig.data.bones):
        raise RuntimeError("骨架或保留网格发生变化")
    if not all(k.name.startswith("SK_") for k in list(skin.data.shape_keys.key_blocks)[1:]):
        raise RuntimeError("形态键名称不符合约束")
    metrics=geometry_gate(rig,skin,objects)
    groups=face_groups(objects)
    folder=output_root/FUR_SUBDIR
    reports=output_root/"audit_reports"
    work=output_root/"work"
    for path in (folder,reports,work):
        path.mkdir(parents=True,exist_ok=True)
    original=json.loads((source_root/"audit_reports/CH01_WAL_M2_lookdev_r1_color_check.json").read_text(encoding="utf-8"))
    uv={}
    stats={}
    areas=defaultdict(float)
    files=[]
    for group in SETS:
        if group in {"HeadHand","Eye"}:
            table=existing_atlas(groups[group],group)
            uv[group]=original["uv_density"][group]
        else:
            table,uv[group]=prepare(groups[group],group)
        if group=="Eye":
            for p in sorted((source_root/"textures/CH01_WAL").glob("T_CHR_WAL_Eye_*.png")):
                to=folder/p.name
                shutil.copyfile(p,to)
                files.append(to)
            continue
        threshold=calibrate_spots(table[1][table[2]==ID["skin"]]) if group=="HeadHand" else 0.
        files.extend(bake_atlas(group,table,folder,stats,areas,threshold,exterior))
    # 眼睛贴图及 UV 原样保留。沿用 R1 对同一份 PNG 的采样。
    eye_rows=("巩膜","虹膜与瞳孔")
    rows=summarize({**stats,**{name:{"count":1,"rgb_sum":np.zeros(3),"rough_sum":0,"metal_sum":0,
                                  "rough_min":0,"rough_max":0,"metal_min":0,"metal_max":0,"atlases":set()}
                            for name in eye_rows}})
    for name in eye_rows:
        rows[name]=original["samples"][name]
    report=write_report(reports,files,rows,uv,areas,groom,metrics,sources)
    bpy.context.scene["wal_m2_round2_report"]=json.dumps(report,ensure_ascii=False)
    textures={group:{label:folder/f"T_CHR_WAL_{group}_{label}.png" for label in ("BaseColor","Normal","Mask")}
              for group in SETS}
    assign(groups,textures,objects)
    for entry in textures.values():
        for path in entry.values():
            image=next(im for im in bpy.data.images if Path(im.filepath).name==path.name)
            image.filepath="//../"+(FUR_SUBDIR/path.name).as_posix()
    if any(sha256(p.read_bytes()).hexdigest()!=sources[p.name] for p in (r1,approved)):
        raise RuntimeError("R1 或 A 类批准文件哈希变化")
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(work/(NAME_R2+".blend")),relative_remap=False,copy=True,compress=True)


def verify(source_root,output_root):
    skin=bpy.data.objects["SM_CHR_WAL_RigSkin"]
    depsgraph=bpy.context.evaluated_depsgraph_get()
    garments={obj.name:Surface.read(obj,depsgraph,1) for obj in soft_accessories()}
    core_names=(MANTLE,"WAL_Mustache_L","WAL_Mustache_R")
    cores={name:Surface.read(bpy.data.objects[name],depsgraph,1) for name in core_names}
    body=Surface.read(skin,depsgraph,1)
    body_checks={name:garment_metrics(body,surface) for name,surface in (garments|{MANTLE:cores[MANTLE]}).items()}
    stacks={name:surface.tree() for name,surface in (garments|cores).items()}
    changed_pairs={}
    for a,b in combinations(stacks,2):
        if a in garments or b in garments:
            changed_pairs[a+" / "+b]=len(stacks[a].overlap(stacks[b]))
    self_pairs={}
    for name,surface in garments.items():
        faces=surface.triangles
        self_pairs[name]=self_overlap(stacks[name],faces)
    eye_checks={}
    for value in (0,.25,.5,.75,1):
        for side in ("L","R"):
            skin.data.shape_keys.key_blocks["SK_Blink_"+side].value=value
        bpy.context.view_layer.update()
        eye_checks[str(value)]=eye_measurement(skin,depsgraph,value)
    images=[im for im in bpy.data.images if im.source=="FILE"]
    files=[Path(bpy.path.abspath(im.filepath)).resolve() for im in images]
    if len(files)!=12 or any(im.packed_file for im in images) or any(
        not p.is_file() or p.parent!=output_root/FUR_SUBDIR for p in files):
        raise RuntimeError(f"外链贴图路径或打包状态异常：{files}")
    metrics=geometry_gate(skin.parent,skin,[o for o in bpy.context.scene.objects if o.type=="MESH"])
    baseline_count=protected_assets(source_root)
    counters={
        "body_or_shell_overlap":sum(sum(row.values()) for row in body_checks.values()),
        "groom_intersections":sum(changed_pairs.values()),
        "groom_self_intersections":sum(self_pairs.values()),
        "eyelid_eye_overlap":sum(m[key] for m in eye_checks.values()
                                  for key in ("intersecting_triangle_pairs","lid_vertices_inside_eye",
                                              "socket_self_intersection_pairs")),
    }
    print(f"WAL_M2_R2 intersections {counters} blink_samples={len(eye_checks)} baseline_pairs={baseline_count}",flush=True)
    if any(counters.values()):
        raise RuntimeError(f"局部穿插检查失败：{body_checks} {changed_pairs} {self_pairs} {eye_checks}")
    target=output_root/"audit_reports/json"/(NAME_R2+".json")
    audit=json.loads(target.read_text(encoding="utf-8"))
    report=json.loads(bpy.context.scene["wal_m2_round2_report"])
    audit["round2"]={"geometry":metrics,"textures":report["textures"],"coverage":report["measurements"],
                     "color_samples":report["samples"],"uv_density":report["uv_density"],"groom":report["groom"],
                     "baseline_pairs":baseline_count,"sources_sha256":report["sources_sha256"],
                     "body_overlaps":body_checks,"groom_cross_triangle_pairs":changed_pairs,
                     "groom_self_triangle_pairs":self_pairs,"blink_samples":eye_checks}
    r1_audit=json.loads((source_root/"audit_reports/json/CH01_WAL_M2_lookdev_r1.json").read_text(encoding="utf-8"))
    def shoulder_candidates(data):
        return data["character_measurements"]["key_region_intersections"]["shoulder_mantle"]["penetrating_vertex_count"]
    audit["round2"]["shoulder_mantle_screening"]={
        "r1_nearest_normal_candidates":shoulder_candidates(r1_audit),
        "r2_nearest_normal_candidates":shoulder_candidates(audit),
        "explanation":"最近面法向仅筛候选点。穿插以各闭合部件的三角面求交与双向体积包含复测为准。",
    }
    target.write_text(json.dumps(audit,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
    print(f"WAL_M2_R2 verification {target}",flush=True)


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source-root",type=Path,default=Path(__file__).resolve().parents[1])
    parser.add_argument("--output-root",type=Path)
    parser.add_argument("--verify",action="store_true")
    argv=sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
    options=parser.parse_args(argv)
    source=options.source_root.resolve()
    output=options.output_root.resolve() if options.output_root else source
    (verify if options.verify else build)(source,output)
