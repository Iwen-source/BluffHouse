"""在六款签字灰模的独立副本中展开 UV0、烘焙 URP 贴图与统一彩模审阅图。"""

import argparse
from collections import defaultdict
import hashlib
import math
from pathlib import Path
import sys

sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

from batch6_forms import FORMS
from batch6_pbr import PALETTES, TAGS, IDS, shades, textile
import build_batch6_clay as clay
from texture_wal_ref_v2 import skin_signature, triangle_tables, occlusion_vertices, raster_ids, pads, png


GROUPS=("HeadHand","BodyOutfit")
LAYERS=("BaseColor","Normal","Mask")
FULL_SIZE=2048


def signature(obj):
    """签字校验覆盖点位、面序、权重、辅助属性和每个对象的变换。"""
    data=obj.data
    fingerprint=hashlib.sha256(skin_signature(obj).encode())
    for name in ("nail_id","tailor_torso"):
        layer=data.attributes.get(name)
        if layer:
            fingerprint.update(name.encode())
            fingerprint.update(bytes(entry.value for entry in layer.data))
    return fingerprint.hexdigest()


def mesh_objects(scene):
    return [o for o in scene.objects if o.type=="MESH"]


def part_for(obj):
    name=obj.name
    roles=(
        ("Head_Sculpt","Face"),("Eye_","Eye"),("_Ear_","Ear"),
        ("Cheek_Ruff","Cheek"),("Antler","Antler"),("Throat_Feather","Feather"),
        ("Beak","Beak"),("Folded_Lapel","Lapel"),("Crocodile","Scale"),
        ("Vest_Button","Button"),("Bowtie","Silk"),("Monocle","Gold"),
        ("Faceted_Brooch","Gem"),("Brooch_Bezel","Pin"),("Bracer","Leather"),
        ("BDG_Harness","Leather"),("Holster","Leather"),("Stitch","Stitch"),
        ("Pearl","Pearl"),("Eardrop_Loop","Pearl"),("Sash","Sash"))
    return next((role for token,role in roles if token in name),"Tailored")


def face_entries(objects):
    groups={group:[] for group in GROUPS}
    face_parts={"Face","Eye","Ear","Cheek","Antler","Feather","Beak"}
    for obj in objects:
        mesh=obj.data
        if obj.name.endswith("_Continuous_Body"):
            ids={g.index for g in obj.vertex_groups if g.name.startswith("CC0_Hand_")}
            hands={v.index for v in mesh.vertices if any(w.group in ids for w in v.groups)}
            nails=mesh.attributes["nail_id"].data
            for face in mesh.polygons:
                if nails[face.index].value:
                    group,role="HeadHand","Nail"
                elif all(index in hands for index in face.vertices):
                    group,role="HeadHand","Hands"
                else:
                    group,role="BodyOutfit","Body"
                groups[group].append((obj,face.index,TAGS[role]))
        else:
            role=part_for(obj)
            group="HeadHand" if role in face_parts else "BodyOutfit"
            groups[group].extend((obj,f.index,TAGS[role]) for f in mesh.polygons)
    return groups


def uv_cross(a,b):
    return a[...,0]*b[...,1]-a[...,1]*b[...,0]


def overlap_pairs(source):
    """二维包围盒分桶和凸多边形分离轴，检测正面积交集并排除共边。"""
    uv=np.asarray(source,dtype=np.float64).copy()
    signed=uv_cross(uv[:,1]-uv[:,0],uv[:,2]-uv[:,0])
    uv[signed<0]=uv[signed<0][:,[0,2,1]]
    lo,hi=uv.min(axis=1),uv.max(axis=1)
    lower,upper=np.floor(lo*64).astype(int),np.floor(hi*64).astype(int)
    buckets=defaultdict(list)
    for i,((x,y),(a,b)) in enumerate(zip(lower,upper)):
        for k in range(x,a+1):
            for l in range(y,b+1):
                buckets[k,l].append(i)

    def contained_side(a,b):
        edges=np.roll(a,-1,axis=1)-a
        offset=b[:,None,:,:]-a[:,:,None,:]
        cross=uv_cross(edges[:,:,None,:],offset)
        return np.min(np.max(cross,axis=2),axis=1)

    collisions=[]
    for (x,y),entries in buckets.items():
        if len(entries)<2:
            continue
        ids=np.asarray(entries)
        a,b=np.triu_indices(len(ids),1)
        i,j=ids[a],ids[b]
        # 交叠的包围盒只在其最左下格检测一次。
        valid=((np.maximum(lower[i],lower[j])==[x,y]).all(axis=1)&
               (np.minimum(hi[i],hi[j])>=np.maximum(lo[i],lo[j])).all(axis=1))
        a,b=i[valid],j[valid]
        score=np.minimum(contained_side(uv[a],uv[b]),contained_side(uv[b],uv[a]))
        collisions.extend((i,j) for i,j,v in zip(a,b,score) if v>1e-13)
    return collisions


def check_uv(uv,label,owners):
    signed=uv_cross(uv[:,1]-uv[:,0],uv[:,2]-uv[:,0])
    degenerate=int(np.count_nonzero(abs(signed)<1e-12))
    outside=int(np.count_nonzero((uv<0)|(uv>1)))
    overlaps=overlap_pairs(uv)
    print(f"BATCH2_UV {label} triangles={len(uv)} area={abs(signed).sum()/2:.4f} "
          f"overlap={len(overlaps)} out_of_bounds={outside} degenerate={degenerate}",flush=True)
    if overlaps or outside or degenerate:
        examples=[(owners[a],owners[b]) for a,b in overlaps[:3]]
        raise RuntimeError(f"{label} UV 验收失败 {examples}")


def repair_projection(data):
    """仅将投影折叠的面拆成凸形岛，正常岛继续共享原 UV 边。"""
    data.calc_loop_triangles()
    layer=data.uv_layers.active.uv
    tris=list(data.loop_triangles)
    uv=np.array([[tuple(layer[i].vector) for i in t.loops] for t in tris])
    pairs=overlap_pairs(uv)
    signed=uv_cross(uv[:,1]-uv[:,0],uv[:,2]-uv[:,0])
    selected={tris[i].polygon_index for i in np.flatnonzero(abs(signed)<1e-12)}
    graph=defaultdict(set)
    for a,b in pairs:
        i,j=tris[a].polygon_index,tris[b].polygon_index
        if i==j:
            selected.add(i)
        else:
            graph[i].add(j)
            graph[j].add(i)
    for i in selected:
        for neighbor in graph.pop(i,set()):
            graph[neighbor].discard(i)
    while graph:
        face,near=max(graph.items(),key=lambda item:(len(item[1]),-item[0]))
        if not near:
            break
        selected.add(face)
        for neighbor in graph.pop(face):
            graph[neighbor].discard(face)
    for i,index in enumerate(sorted(selected)):
        poly=data.polygons[index]
        loops=tuple(poly.loop_indices)
        coords=[data.vertices[j].co for j in poly.vertices]
        original=np.array([tuple(layer[j].vector) for j in loops])
        area=abs(uv_cross(original,np.roll(original,-1,axis=0)).sum())*.5
        aspect=1.
        if len(coords)==4:
            width=(coords[0]-coords[1]).length+(coords[2]-coords[3]).length
            height=(coords[1]-coords[2]).length+(coords[3]-coords[0]).length
            aspect=min(5,max(.2,width/max(1e-8,height)))
        a=min(.055,max(.0010,(max(area,8e-7)*aspect)**.5))
        b=min(.055,max(.0010,(max(area,8e-7)/aspect)**.5))
        x,y=1.20+.080*(i%15),1.20+.080*(i//15)
        corners=((x,y),(x+a,y),(x+a,y+b),(x,y+b)) if len(loops)==4 else ((x,y),(x+a,y),(x,y+b))
        for loop,position in zip(loops,corners):
            layer[loop].vector=position
    return len(selected)


def unwrap(groups,angle):
    """在临时代理上一次排全角色 UV0，两套贴图在同一坐标内占不同岛屿。"""
    scene=bpy.context.scene
    indices,coords,polys={},[],[]
    records=[]
    for group,entries in groups.items():
        for obj,index,_ in entries:
            poly=obj.data.polygons[index]
            face=[]
            for vertex in poly.vertices:
                key=(group,obj.name,vertex)
                if key not in indices:
                    indices[key]=len(coords)
                    co=obj.matrix_world@obj.data.vertices[vertex].co
                    coords.append(co*(1.52 if group=="HeadHand" else 1.))
                face.append(indices[key])
            polys.append(face)
            records.append((obj,poly))
    data=bpy.data.meshes.new("Batch_UV0_Work")
    data.from_pydata(coords,[],polys)
    data.update()
    work=bpy.data.objects.new(data.name,data)
    scene.collection.objects.link(work)
    bpy.ops.object.select_all(action="DESELECT")
    work.select_set(True)
    bpy.context.view_layer.objects.active=work
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(angle),island_margin=.004,
                             area_weight=.18,scale_to_bounds=False)
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True,rotate_method="CARDINAL",scale=True,
                            shape_method="CONCAVE",margin_method="FRACTION",margin=.0044)
    bpy.ops.object.mode_set(mode="OBJECT")
    repaired=repair_projection(data)
    if repaired:
        print(f"BATCH2_UV_REPAIR local_convex_islands={repaired} smart_angle={angle}",flush=True)
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.uv.select_all(action="SELECT")
        bpy.ops.uv.pack_islands(rotate=True,rotate_method="CARDINAL",scale=True,
                                shape_method="CONVEX",margin_method="FRACTION",margin=.0044)
        bpy.ops.object.mode_set(mode="OBJECT")
    src=data.uv_layers.active.uv
    for p,(obj,original) in zip(data.polygons,records):
        layers=obj.data.uv_layers
        uv=layers.get("UVMap") or layers.new(name="UVMap")
        for a,b in zip(p.loop_indices,original.loop_indices):
            uv.uv[b].vector=src[a].vector
    bpy.data.objects.remove(work,do_unlink=True)
    bpy.data.meshes.remove(data)


def atlas_audit(groups,code):
    tables={group:triangle_tables(entries) for group,entries in groups.items()}
    for group,table in tables.items():
        check_uv(table[0],f"{code}_{group}",table[4])
    check_uv(np.concatenate([table[0] for table in tables.values()]),f"{code}_UV0_Global",
             [entry for table in tables.values() for entry in table[4]])
    return tables


def bake(form,group,table,ao,folder,size):
    uv,positions,parts,normals,owners,tangents=table
    winner=raster_ids(uv,size)
    fields={
        "BaseColor":np.full((size,size,3),43,np.uint8),
        "Normal":np.full((size,size,3),128,np.uint8),
        "Mask":np.zeros((size,size,4),np.uint8),
    }
    fields["Normal"][:,:,2]=255
    fields["Mask"][:,:,1:3]=255
    fields["Mask"][:,:,3]=90
    occlusion=np.array([ao[name][list(indices)] for name,_,indices in owners])
    uvs=uv.astype(np.float32)*size
    e,f=uvs[:,1]-uvs[:,0],uvs[:,2]-uvs[:,0]
    det=e[:,0]*f[:,1]-e[:,1]*f[:,0]
    for row in range(0,size,80):
        yy,xx=np.nonzero(winner[row:row+80]>=0)
        yy+=row
        idx=winner[yy,xx]
        if not len(idx):
            continue
        dx,dy=xx+.5-uvs[idx,0,0],yy+.5-uvs[idx,0,1]
        u=((dx*f[idx,1]-dy*f[idx,0])/det[idx]).astype(np.float32)
        v=((e[idx,0]*dy-e[idx,1]*dx)/det[idx]).astype(np.float32)
        w=np.stack((1-u-v,u,v),axis=1)

        def blend(table):
            return (table[idx]*w[:,:,None]).sum(axis=1)

        q=blend(positions)
        n=blend(normals)
        n/=np.maximum(1e-9,np.linalg.norm(n,axis=1,keepdims=True))
        basis=blend(tangents)
        t=basis[:,:3]-n*(basis[:,:3]*n).sum(axis=1,keepdims=True)
        t/=np.maximum(1e-9,np.linalg.norm(t,axis=1,keepdims=True))
        b=np.cross(n,t)*np.where(basis[:,3,None]<0,-1,1)
        occ=(occlusion[idx]*w).sum(axis=1)
        ids=parts[idx]
        for tag in np.unique(ids):
            part=IDS[tag]
            mask=ids==tag
            p=q[mask]
            color,rough,metal,ao_value=shades(p,n[mask],occ[mask],part,form)
            step=.00063
            tw=t[mask]*step
            bw=b[mask]*step
            nx=(textile(p-tw,part,form)-textile(p+tw,part,form))/(2*step)
            ny=(textile(p-bw,part,form)-textile(p+bw,part,form))/(2*step)
            vec=np.stack((nx,ny,np.ones(len(p))),axis=1)
            vec/=np.linalg.norm(vec,axis=1,keepdims=True)
            dest=yy[mask],xx[mask]
            fields["BaseColor"][dest]=np.rint(np.clip(color,0,255)).astype(np.uint8)
            fields["Normal"][dest]=np.rint((vec*.5+.5)*255).astype(np.uint8)
            fields["Mask"][dest]=np.rint(np.stack((metal,ao_value,np.ones(len(p)),1-rough),axis=1)*255).astype(np.uint8)
    grow,src=pads(winner>=0,max(3,round(size*.00380)))
    output={}
    for layer,data in fields.items():
        data[grow]=data.reshape(-1,data.shape[2])[src]
        path=folder/f"T_CHR_{form.species}_{group}_{layer}.png"
        png(path,data)
        output[layer]=path
    print(f"BATCH2_MAPS {form.code}/{group} size={size} covered_texels={int(np.count_nonzero(winner>=0))} files=3",flush=True)
    return output


def create_material(form,group,files,entries):
    name=f"MAT_CHR_{form.species}_{group}"
    mat=bpy.data.materials.new(name)
    tree=mat.node_tree
    shader=next(n for n in tree.nodes if n.type=="BSDF_PRINCIPLED")
    shader.inputs["Subsurface Weight"].default_value=0.
    maps={}
    for i,(key,path) in enumerate(files.items()):
        image=bpy.data.images.load(str(path),check_existing=False)
        image.colorspace_settings.name="sRGB" if key=="BaseColor" else "Non-Color"
        image.filepath=f"//../exports/batch6_v2/textures/{form.species}/{path.name}"
        if key=="Mask":
            image.alpha_mode="CHANNEL_PACKED"
        node=tree.nodes.new("ShaderNodeTexImage")
        node.image=image
        node.label=key
        node.extension="EXTEND"
        node.location=(-660,360-i*300)
        maps[key]=node
    split=tree.nodes.new("ShaderNodeSeparateColor")
    split.label="URP R Metallic / G Occlusion / A Smoothness"
    split.location=(-373,-253)
    gloss=tree.nodes.new("ShaderNodeMath")
    gloss.operation="SUBTRACT"
    gloss.inputs[0].default_value=1
    gloss.location=(-120,-340)
    norm=tree.nodes.new("ShaderNodeNormalMap")
    norm.space="TANGENT"
    norm.uv_map="UVMap"
    norm.location=(-270,85)
    tree.links.new(maps["BaseColor"].outputs["Color"],shader.inputs["Base Color"])
    tree.links.new(maps["Normal"].outputs["Color"],norm.inputs["Color"])
    tree.links.new(norm.outputs["Normal"],shader.inputs["Normal"])
    tree.links.new(maps["Mask"].outputs["Color"],split.inputs["Color"])
    tree.links.new(split.outputs["Red"],shader.inputs["Metallic"])
    tree.links.new(maps["Mask"].outputs["Alpha"],gloss.inputs[1])
    tree.links.new(gloss.outputs[0],shader.inputs["Roughness"])
    slots={}
    for obj,idx,_ in entries:
        if obj.name not in slots:
            slots[obj.name]=len(obj.data.materials)
            obj.data.materials.append(mat)
        obj.data.polygons[idx].material_index=slots[obj.name]
    return mat


def ao_tree(objects):
    points,triangles=[],[]
    for obj in objects:
        mesh=obj.data
        mesh.calc_loop_triangles()
        off=len(points)
        triangles.extend(tuple(off+i for i in t.vertices) for t in mesh.loop_triangles)
        points.extend(obj.matrix_world@v.co for v in mesh.vertices)
    return BVHTree.FromPolygons(points,triangles,all_triangles=True)


def groups_from_materials(scene,form):
    groups={group:[] for group in GROUPS}
    for obj in mesh_objects(scene):
        for face in obj.data.polygons:
            group=obj.data.materials[face.material_index].name.removeprefix(f"MAT_CHR_{form.species}_")
            groups[group].append((obj,face.index,1))
    return groups


def opened(form,characters,batch):
    gray=characters/"batch_v2"/f"{form.code}_clay.blend"
    bpy.ops.wm.open_mainfile(filepath=str(gray),load_ui=False)
    baseline={obj.name:signature(obj) for obj in mesh_objects(bpy.context.scene)}
    path=batch/f"{form.code}_textured.blend"
    bpy.ops.wm.open_mainfile(filepath=str(path),load_ui=False)
    scene=bpy.context.scene
    objects=mesh_objects(scene)
    assert baseline=={obj.name:signature(obj) for obj in objects}
    assert baseline==dict(scene["Batch2_Geometry_Fingerprints"])
    assert set(clay.COLLECTIONS).issubset({col.name for col in scene.collection.children})
    assert len(bpy.data.materials)==2
    assert all(obj.data.uv_layers.active.name=="UVMap" and len(obj.data.uv_layers)==1 for obj in objects)
    atlas_audit(groups_from_materials(scene,form),form.code+"_Reopen")
    images=0
    for group in GROUPS:
        mat=bpy.data.materials[f"MAT_CHR_{form.species}_{group}"]
        shader=next(n for n in mat.node_tree.nodes if n.type=="BSDF_PRINCIPLED")
        weight=shader.inputs["Subsurface Weight"]
        assert weight.default_value==0 and not weight.is_linked
        norms=next(n for n in mat.node_tree.nodes if n.type=="NORMAL_MAP")
        assert norms.space=="TANGENT" and norms.uv_map=="UVMap"
        image_nodes=[n for n in mat.node_tree.nodes if n.type=="TEX_IMAGE"]
        assert {n.label for n in image_nodes}==set(LAYERS)
        for node in image_nodes:
            key=node.label
            im=node.image
            source=Path(bpy.path.abspath(im.filepath))
            assert source.is_file() and not im.packed_file
            assert source.name==f"T_CHR_{form.species}_{group}_{key}.png"
            assert tuple(im.size)==(FULL_SIZE,FULL_SIZE) and len(im.pixels)>0
            assert im.colorspace_settings.name==("sRGB" if key=="BaseColor" else "Non-Color")
            if key=="Mask":
                assert im.alpha_mode=="CHANNEL_PACKED"
            images+=1
            print(f"BATCH2_MAP_REOPEN {form.code} {source.name} {im.size[0]}x{im.size[1]} "
                  f"{im.colorspace_settings.name}")
    assert images==6
    skin=bpy.data.objects[form.species+"_Continuous_Body"]
    head=bpy.data.objects[form.species+"_Head_Sculpt"]
    ms,hs,_=clay.measure(form,skin,head,objects)
    assert ms<2 and hs<2
    clay.audit(form,objects)
    print(f"BATCH2_REOPEN {form.code} geometry_exact={len(baseline)} textures=6 missing=0 "
          "subsurface=0 uv_layers=1",flush=True)


def angles(scene,form,folder,preview):
    target=Vector((0,-.013,form.height/2+(.080 if form.species=="STG" else .008)))
    camera=scene.camera
    scene.render.resolution_percentage=44 if preview else 100
    scene.cycles.samples=14 if preview else 36
    for view,degrees in (("front",0),("34",32)):
        a=math.radians(degrees)
        camera.location=(4.18*math.sin(a),-4.18*math.cos(a),target.z)
        camera.rotation_euler=(target-camera.location).to_track_quat("-Z","Y").to_euler()
        scene.render.filepath=str(folder/f"{form.code}_tex_{view}.png")
        bpy.ops.render.render(write_still=True)


def one(form,args,batch,renders):
    path=args.characters/"batch_v2"/f"{form.code}_clay.blend"
    bpy.ops.wm.open_mainfile(filepath=str(path),load_ui=False)
    scene=bpy.context.scene
    scene.name=form.code+"_Textured"
    objects=mesh_objects(scene)
    baseline={obj.name:signature(obj) for obj in objects}
    groups=face_entries(objects)
    for degrees in (54,48,42):
        unwrap(groups,degrees)
        try:
            tables=atlas_audit(groups,form.code)
        except RuntimeError as error:
            if degrees==42:
                raise
            print(f"BATCH2_UV_REPACK {form.code} angle={degrees} {error}",flush=True)
        else:
            break
    tree=ao_tree(objects)
    occ=occlusion_vertices(objects,tree)
    folder=args.output_dir/"exports/batch6_v2/textures"/form.species
    folder.mkdir(parents=True,exist_ok=True)
    for obj in objects:
        obj.data.materials.clear()
    for group in GROUPS:
        maps=bake(form,group,tables[group],occ,folder,512 if args.preview else FULL_SIZE)
        create_material(form,group,maps,groups[group])
    bpy.context.view_layer.update()
    assert baseline=={obj.name:signature(obj) for obj in objects}
    scene["Batch2_Geometry_Fingerprints"]=baseline
    scene["Batch2_Palette"]=" | ".join(PALETTES[form.species])
    scene["Batch2_URP_Mask"]="R Metallic | G Ambient Occlusion | B Reserved | A Smoothness"
    bpy.ops.object.select_all(action="DESELECT")
    skin=bpy.data.objects[form.species+"_Continuous_Body"]
    bpy.context.view_layer.objects.active=skin
    scene.view_settings.view_transform="AgX"
    scene.view_settings.exposure=.22
    scene.render.resolution_x,scene.render.resolution_y=1200,1500
    scene.render.resolution_percentage=100
    scene.render.filepath=f"//../renders/batch6_textured/{form.code}_tex_front.png"
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type=="VIEW_3D":
                area.spaces.active.shading.type="MATERIAL"
    bpy.context.preferences.filepaths.save_version=0
    bpy.data.orphans_purge(do_recursive=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(batch/f"{form.code}_textured.blend"),relative_remap=False)
    print(f"BATCH2_LOCK {form.code} geometry_exact={len(baseline)} source={path.name}",flush=True)
    if not args.skip_render:
        angles(scene,form,renders,args.preview)


def make_lineup(args,batch,renders):
    scene,label_mat=clay.stage("Batch_2_Textured_Lineup")
    paths=[args.characters/"CH01_WAL_v2_textured.blend",*[batch/f"{f.code}_textured.blend" for f in FORMS]]
    species=["WAL",*[f.species for f in FORMS]]
    widths=[]
    for code,path in zip(species,paths):
        folder=(args.characters/"exports/wal_v2/textures" if code=="WAL" else
                args.output_dir/"exports/batch6_v2/textures"/code)
        with bpy.data.libraries.load(str(path),link=False) as (available,take):
            take.objects=list(available.objects)
        model=[o for o in take.objects if o is not None and o.type=="MESH"]
        for mat in {entry for obj in model for entry in obj.data.materials}:
            for node in mat.node_tree.nodes:
                if node.type=="TEX_IMAGE":
                    src=node.image.filepath.replace(chr(92),"/").rsplit("/",1)[-1]
                    target=folder/src
                    assert target.is_file(),target
                    node.image.filepath=str(target)
                    node.image.reload()
        xmin=min((o.matrix_world@v.co).x for o in model for v in o.data.vertices)
        xmax=max((o.matrix_world@v.co).x for o in model for v in o.data.vertices)
        widths.append((code,model,xmin,xmax))
    gap=.152
    length=sum(xmax-xmin for _,_,xmin,xmax in widths)+gap*(len(widths)-1)
    cursor=-length*.5
    heights={f.species:f"{f.height:.2f} m" for f in FORMS}
    heights.update(WAL="1.82 m",STG="1.98 / 2.15 m")
    for code,model,xmin,xmax in widths:
        col=clay.collection(code,scene)
        delta=cursor-xmin
        for obj in model:
            world=obj.matrix_world.copy()
            world.translation.x+=delta
            col.objects.link(obj)
            obj.parent=None
            obj.matrix_world=world
        text=bpy.data.curves.new(code+"_Code","FONT")
        text.body=code+"\n"+heights[code]
        text.size=.116
        text.align_x="CENTER"
        text.materials.append(label_mat)
        label=bpy.data.objects.new(text.name,text)
        col.objects.link(label)
        label.location=(cursor+(xmax-xmin)/2,-.04,-.207)
        label.rotation_euler.x=math.pi/2
        cursor+=xmax-xmin+gap
    scene.camera.data.type="ORTHO"
    scene.camera.data.sensor_fit="HORIZONTAL"
    scene.camera.data.ortho_scale=length+.74
    scene.camera.location=(0,-15,1.015)
    scene.camera.rotation_euler=Vector((0,1,0)).to_track_quat("-Z","Y").to_euler()
    scene.render.resolution_x,scene.render.resolution_y=2400,1200
    scene.render.resolution_percentage=55 if args.preview else 100
    scene.cycles.samples=16 if args.preview else 44
    scene.view_settings.view_transform="AgX"
    scene.view_settings.exposure=.20
    settings=(((-4.9,-6.5,7.2),5080,8.0),((5.2,-5.3,4.0),1940,7.5),((1.35,4.8,6.0),4280,8.7))
    lights=(o for o in scene.collection.children["Studio"].objects if o.type=="LIGHT")
    for light,(position,energy,size) in zip(lights,settings):
        light.location=position
        light.rotation_euler=(Vector((0,0,.85))-light.location).to_track_quat("-Z","Y").to_euler()
        light.data.energy=energy
        light.data.size=size
    scene.render.filepath=str(renders/"LINEUP_7_characters_textured.png")
    bpy.ops.render.render(write_still=True)
    print(f"BATCH2_LINEUP equal_scale=1 order={species} wal_source={paths[0].name}",flush=True)


def run(args):
    batch=args.output_dir/"batch_v2"
    renders=args.output_dir/"renders/batch6_textured"
    selected=[f for f in FORMS if not args.codes or f.species in args.codes]
    if args.verify:
        for form in selected:
            opened(form,args.characters,batch)
        return
    batch.mkdir(parents=True,exist_ok=True)
    renders.mkdir(parents=True,exist_ok=True)
    if not args.lineup_only:
        for form in selected:
            one(form,args,batch,renders)
    if args.lineup_only or (not args.codes and not args.skip_render):
        make_lineup(args,batch,renders)


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--characters",type=Path,default=Path(__file__).resolve().parents[1])
    parser.add_argument("--output-dir",type=Path)
    parser.add_argument("--codes",nargs="+",choices=[f.species for f in FORMS])
    parser.add_argument("--preview",action="store_true")
    parser.add_argument("--skip-render",action="store_true")
    parser.add_argument("--lineup-only",action="store_true")
    parser.add_argument("--verify",action="store_true")
    cfg=parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    cfg.characters=cfg.characters.resolve()
    cfg.output_dir=(cfg.output_dir or cfg.characters).resolve()
    if cfg.preview and cfg.output_dir==cfg.characters:
        parser.error("预览须输出至独立目录")
    run(cfg)
