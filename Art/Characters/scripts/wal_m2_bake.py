"""以获准网格的 UV、世界坐标和 MikkTSpace 切线烘焙外部 PNG。"""

from pathlib import Path
import struct
import zlib

import numpy as np

from texture_wal_ref_v2 import pads, raster_ids
from wal_m2_atlas import NAME, SETS
from wal_m2_palette import CARD, ROLE, relief, shade


def write_png(path,array):
    channels=array.shape[2]
    def chunk(key,value):
        return struct.pack(">I",len(value))+key+value+struct.pack(">I",zlib.crc32(key+value))
    image=array[::-1]
    # 四种预测器中逐行选绝对修正量最小的一种，保持贴图精度且减少磁盘体积。
    left=np.zeros_like(image)
    left[:,1:]=image[:,:-1]
    up=np.zeros_like(image)
    up[1:]=image[:-1]
    rowdata=np.empty((image.shape[0],image.shape[1]*channels+1),dtype=np.uint8)
    for row in range(len(image)):
        a=image[row]
        l,u=left[row],up[row]
        filters=(a,a-l,a-u,a-((l.astype(np.uint16)+u)//2).astype(np.uint8))
        kind=min(range(len(filters)),key=lambda i: np.abs(filters[i].view(np.int8).astype(np.int16)).sum())
        rowdata[row,0]=kind
        rowdata[row,1:]=filters[kind].ravel()
    del left,up
    header=struct.pack(">2I5B",array.shape[1],array.shape[0],8,{1:0,3:2,4:6}[channels],0,0,0)
    compressed=zlib.compress(memoryview(rowdata),9)
    path.write_bytes(b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",header)+chunk(b"IDAT",compressed)+chunk(b"IEND",b""))


def coordinates(owners,parts):
    grid=((0,0),(1,0),(1,1),(0,1),(.5,.47),(.5,.47))
    out=[]
    for (_,_,indices),kind in zip(owners,parts):
        tag=NAME[kind]
        if tag.endswith("_card"):
            out.append([grid[i%6] for i in indices])
        elif tag=="mantle_tuft":
            out.append([(.5,(i%12//4)*.5) for i in indices])
        elif tag=="mustache":
            out.append([(.5,(i%18//3)/5) for i in indices])
        else:
            out.append([(.5,.5)]*3)
    return np.asarray(out,np.float32)


def vec_normal(x):
    return x/np.maximum(np.linalg.norm(x,axis=1,keepdims=True),1e-8)


def observe(stats, group, parts, roles, alpha, color, mask):
    for i, name in enumerate(CARD):
        which=roles==i
        which &= alpha>=.45
        if i==ROLE["毛皮披肩"]:
            which &= ~np.isin(parts,[k for k,v in NAME.items() if v.startswith("mustache")])
        if not np.any(which):
            continue
        pixel=color[which,:3]
        masks=mask[which]
        r=1-masks[:,3].astype(np.float64)/255
        m=masks[:,0].astype(np.float64)/255
        row=stats.setdefault(name,{"count":0,"rgb_sum":np.zeros(3),"rough_sum":0.,"metal_sum":0.,
                                   "rough_min":1.,"rough_max":0.,"metal_min":1.,"metal_max":0.,"atlases":set()})
        row["count"]+=len(pixel)
        row["rgb_sum"]+=pixel.sum(axis=0)
        row["rough_sum"]+=r.sum()
        row["metal_sum"]+=m.sum()
        row["rough_min"]=min(row["rough_min"],float(r.min()))
        row["rough_max"]=max(row["rough_max"],float(r.max()))
        row["metal_min"]=min(row["metal_min"],float(m.min()))
        row["metal_max"]=max(row["metal_max"],float(m.max()))
        row["atlases"].add(group)


R_LIMITS={
    ROLE["皮肤主色"]:(.52,.74), ROLE["腹部浅色"]:(.68,.78),ROLE["皮肤斑点"]:(.78,.78),
    ROLE["口腔与唇内缘"]:(.28,.38),ROLE["巩膜"]:(.12,.12),ROLE["虹膜与瞳孔"]:(.08,.08),
}


def bake(group,tables,folder,stats,density_level=.032):
    uv,pos,parts,normals,owners,tangents=tables
    size=SETS[group]
    source_coord=coordinates(owners,parts)
    triangles=raster_ids(uv,size)
    px=(uv*size).astype(np.float32)
    e,f=px[:,1]-px[:,0],px[:,2]-px[:,0]
    det=e[:,0]*f[:,1]-e[:,1]*f[:,0]
    color=np.zeros((size,size,4 if group=="FurCard" else 3),np.uint8)
    normal=np.empty((size,size,3),np.uint8)
    normal[:]=[128,128,255]
    mask=np.empty((size,size,4),np.uint8)
    mask[:]=[0,255,0,76]
    for start in range(0,size,80):
        yy,xx=np.nonzero(triangles[start:start+80]>=0)
        yy+=start
        t=triangles[yy,xx]
        delta_x,delta_y=xx+.5-px[t,0,0],yy+.5-px[t,0,1]
        u=((delta_x*f[t,1]-delta_y*f[t,0])/det[t]).astype(np.float32)
        v=((e[t,0]*delta_y-e[t,1]*delta_x)/det[t]).astype(np.float32)
        weight=np.stack((1-u-v,u,v),axis=1)
        def interp(table):
            return np.sum(table[t]*weight[:,:,None],axis=1)
        old=interp(pos)
        norm=vec_normal(interp(normals))
        basis=interp(tangents)
        tx=vec_normal(basis[:,:3]-norm*np.sum(basis[:,:3]*norm,axis=1,keepdims=True))
        ty=np.cross(norm,tx)*np.where(basis[:,3,None]<0,-1,1)
        lc=interp(source_coord)
        for tag in np.unique(parts[t]):
            mark=parts[t]==tag
            kind=NAME[tag]
            p=old[mark]
            local=lc[mark]
            c,r,m,ao,sss,alpha,roles=shade(kind,p,norm[mark],local)
            for role in np.unique(roles):
                if role in R_LIMITS:
                    chosen=roles==role
                    r[chosen]=np.clip(r[chosen],*R_LIMITS[role])
            # 6 mm 针迹等几何频率保留，低振幅通道以分级量化压缩。
            coords=yy[mark],xx[mark]
            if color.shape[2]==4:
                color[coords]=np.rint(np.column_stack((c,np.rint(alpha*21)*255/21))).astype(np.uint8)
            else:
                color[coords]=np.rint(c).astype(np.uint8)
            code=np.stack((m, np.rint(ao*63)/63, sss,1-np.rint(r*100)/100),axis=1)
            mask[coords]=np.rint(code*255).astype(np.uint8)
            eps=.00051
            ex,ey=tx[mark]*eps,ty[mark]*eps
            dx=-(relief(kind,p+ex,local)-relief(kind,p-ex,local))/(2*eps)
            dy=-(relief(kind,p+ey,local)-relief(kind,p-ey,local))/(2*eps)
            sx=np.rint(dx/density_level)*density_level
            sy=np.rint(dy/density_level)*density_level
            bump=vec_normal(np.stack((sx,sy,np.ones_like(sx)),axis=1))
            normal[coords]=np.rint((bump*.5+.5)*255).astype(np.uint8)
            observe(stats,group,np.full(len(p),tag),roles,alpha,color[coords],mask[coords])
    filled=triangles>=0
    pad,index=pads(filled,6 if size>=2048 else 4)
    files={}
    for label,data in (("BaseColor",color),("Normal",normal),("Mask",mask)):
        data[pad]=data.reshape(-1,data.shape[2])[index]
        path=Path(folder)/f"T_CHR_WAL_{group}_{label}.png"
        write_png(path,data)
        files[label]=path
    print(f"WAL_M2 bake {group} {size}px covered={filled.sum()} bytes={sum(p.stat().st_size for p in files.values())}",flush=True)
    return files


def summarize(stats):
    result={}
    for name,target in CARD.items():
        s=stats[name]
        n=s["count"]
        rgb_mean=s["rgb_sum"]/n
        result[name]={"target_hex":target[0],"target_roughness":target[1],"target_metallic":target[2],
                      "mean_srgb":rgb_mean.round(2).tolist(),
                      "mean_hex":"#"+"".join(f"{int(i):02X}" for i in rgb_mean.round()),
                      "roughness_mean":round(float(s["rough_sum"]/n),4),
                      "roughness_range":[round(s["rough_min"],4),round(s["rough_max"],4)],
                      "metallic_mean":round(float(s["metal_sum"]/n),4),
                      "metallic_range":[round(s["metal_min"],4),round(s["metal_max"],4)],
                      "texel_samples":n,"atlases":sorted(s["atlases"])}
    return result
