"""批量构建 BluffHouse 六款灰模和统一身高阵容图。"""

import argparse
import math
from pathlib import Path
import sys

sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

from batch6_forms import FORMS, body, skull, ears, eye, beak, antlers
from m1_wal_blockout import setup_stage
from m2a_wal_body_limbs import load_hand
from build_wal_ref_v2 import trees


COLLECTIONS=("Body","Head","Outfit","Acc")


def collection(name,scene):
    col=bpy.data.collections.new(name)
    scene.collection.children.link(col)
    return col


def stage(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene=bpy.context.scene
    scene.name=name
    scene.unit_settings.system="METRIC"
    scene.unit_settings.length_unit="METERS"
    scene.unit_settings.scale_length=1.
    studio=collection("Studio",scene)
    mat=setup_stage(scene,studio)
    mat.name="Clay_0.5"
    scene.camera.name="CAM_Clay_50mm"
    return scene,mat


def audit(form,objects,strict=True):
    """比较三角面内部，允许分件颈环共边，检出自交、跨件穿插和坏边。"""
    total=quads=polys=nm_count=self_count=cross_count=0
    records=[]
    for obj in objects:
        import bmesh
        bm=bmesh.new()
        bm.from_mesh(obj.data)
        nm=sum(not e.is_manifold or not e.is_contiguous for e in bm.edges)
        broken=sum(not v.is_manifold for v in bm.verts)+sum(f.calc_area()<1e-10 for f in bm.faces)
        bm.free()
        obj.data.calc_loop_triangles()
        tris=[tuple(t.vertices) for t in obj.data.loop_triangles]
        pts=[obj.matrix_world@v.co for v in obj.data.vertices]
        interior=[]
        for indices in tris:
            p,q,r=[pts[i] for i in indices]
            center=(p+q+r)/3
            interior.extend(v.lerp(center,.00045) for v in (p,q,r))
        tree=BVHTree.FromPolygons(interior,[(i,i+1,i+2) for i in range(0,len(interior),3)],all_triangles=True)
        self_pairs=[(a,b) for a,b in tree.overlap(tree) if a<b]
        if self_pairs:
            print(f"BATCH_SELF {form.code} {obj.name} pairs={len(self_pairs)} "
                  f"sample={tuple(round(t,4) for t in interior[self_pairs[0][0]*3])}")
        for n,peer,ref in records:
            overlap=peer.overlap(tree)
            if overlap:
                print(f"BATCH_CROSS {form.code} {n}/{obj.name} pairs={len(overlap)} "
                      f"sample={tuple(round(t,4) for t in ref[overlap[0][0]*3])}")
                cross_count+=len(overlap)
        records.append((obj.name,tree,interior))
        total+=len(tris)
        polys+=len(obj.data.polygons)
        quads+=sum(len(f.vertices)==4 for f in obj.data.polygons)
        nm_count+=nm+broken
        self_count+=len(self_pairs)
    print(f"BATCH_AUDIT {form.code} objects={len(objects)} tris={total} quads={quads} "
          f"quad_pct={100*quads/polys:.2f}% nonmanifold={nm_count} self_pairs={self_count} "
          f"cross_pairs={cross_count}",flush=True)
    if strict and (nm_count or self_count or cross_count or not 12000<=total<=24000 or quads<=polys/2):
        raise RuntimeError(f"{form.code} 网格审计失败")
    return total,nm_count,self_count,cross_count


def measure(form,body_obj,skull_obj,objects):
    ground=min((body_obj.matrix_world@v.co).z for v in body_obj.data.vertices)
    top=max((skull_obj.matrix_world@v.co).z for v in skull_obj.data.vertices)
    chin=min((skull_obj.matrix_world@v.co).z for v in skull_obj.data.vertices)
    highest=max((o.matrix_world@v.co).z for o in objects for v in o.data.vertices)
    standing=(top if form.species=="STG" else highest)-ground
    # 头高以颅顶到下颌测量。鹿角额外报总高；猞猁总高含耳尖。
    heads=standing/(top-chin)
    height_error=100*abs(standing-form.height)/form.height
    heads_error=100*abs(heads-form.heads)/form.heads
    print(f"BATCH_MEASURE {form.code} height={standing:.6f}m target={form.height:.3f}m "
          f"height_error={height_error:.3f}% heads={heads:.5f} target_heads={form.heads:.2f} "
          f"heads_error={heads_error:.3f}% skull_top={top:.5f}m chin={chin:.5f}m "
          f"head_height={top-chin:.5f}m max_height={highest:.5f}m ground={ground:.6f}m",flush=True)
    return height_error,heads_error,highest


def construct(form,raw,faces,with_outfits=True):
    scene,mat=stage(form.code+"_Clay")
    body_col,head_col,outfit_col,acc_col=[collection(n,scene) for n in COLLECTIONS]
    skin,rim,cuff=body(form,raw,faces,body_col,mat)
    head=skull(form,rim,head_col,mat)
    face_tree=trees(head)[2]
    for side in (1,-1):
        eye(form,side,face_tree,head_col,mat)
    ears(form,face_tree,head_col,mat)
    if form.species=="RAV":
        beak(form,face_tree,head_col,mat)
    if form.species=="STG":
        antlers(form,face_tree,head_col,mat)
    if with_outfits:
        from batch6_outfits import dress
        dress(form,skin,head,cuff,outfit_col,acc_col,mat)
    bpy.context.view_layer.update()
    return scene,skin,head


def raw_hand(characters):
    root=characters/"_thirdparty/blender_human_base_meshes/human-base-meshes-bundle-v1.4.1"
    return load_hand(root/"human_base_meshes_bundle.blend")


def isolated_views(scene,form,folder,preview):
    folder.mkdir(parents=True,exist_ok=True)
    scene.render.resolution_x,scene.render.resolution_y=1200,1500
    scene.render.resolution_percentage=42 if preview else 100
    scene.cycles.samples=12 if preview else 32
    camera=scene.camera
    target=Vector((0,-.013,form.height/2+(.080 if form.species=="STG" else .008)))
    for suffix,degrees in (("front",0),("34",32)):
        angle=math.radians(degrees)
        radius=4.18
        camera.location=(radius*math.sin(angle),-radius*math.cos(angle),target.z)
        camera.rotation_euler=(target-camera.location).to_track_quat("-Z","Y").to_euler()
        scene.render.filepath=str(folder/f"{form.code}_clay_{suffix}.png")
        bpy.ops.render.render(write_still=True)


def check(form,scene,strict=True):
    objects=[o for o in scene.objects if o.type=="MESH"]
    skin=bpy.data.objects[form.species+"_Continuous_Body"]
    head=bpy.data.objects[form.species+"_Head_Sculpt"]
    nails=skin.data.attributes["nail_id"]
    assert len({v.value for v in nails.data if v.value})==10
    assert len(skin.vertex_groups)==2
    assert set(COLLECTIONS).issubset({c.name for c in scene.collection.children})
    materials={m for obj in objects for m in obj.data.materials}
    assert len(materials)==1
    mat=next(iter(materials))
    shader=next(n for n in mat.node_tree.nodes if n.type=="BSDF_PRINCIPLED")
    assert tuple(shader.inputs["Base Color"].default_value)==(.5,.5,.5,1.)
    assert not any(n.type=="TEX_IMAGE" for n in mat.node_tree.nodes)
    h,r,top=measure(form,skin,head,objects)
    if strict and (h>=2 or r>=2 or (form.species=="STG" and abs(top-2.150)>1e-4)):
        raise RuntimeError(f"{form.code} 比例超出容差")
    audit(form,objects,strict=strict)


def frame_front(scene,form):
    target=Vector((0,-.013,form.height/2+(.080 if form.species=="STG" else .008)))
    cam=scene.camera
    cam.location=(0,-4.18,target.z)
    cam.rotation_euler=(target-cam.location).to_track_quat("-Z","Y").to_euler()
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type=="VIEW_3D":
                area.spaces.active.region_3d.view_perspective="CAMERA"


def lineup(characters,folder,renders,preview):
    scene,mat=stage("Batch_1_Lineup")
    paths=[characters/"CH01_WAL_ref_v2.blend",*[folder/f"{f.code}_clay.blend" for f in FORMS]]
    widths=[]
    labels=["WAL",*[f.species for f in FORMS]]
    for name,path in zip(labels,paths):
        with bpy.data.libraries.load(str(path),link=False) as (available,take):
            take.objects=list(available.objects)
        models=[o for o in take.objects if o is not None and o.type=="MESH"]
        m=min((o.matrix_world@v.co).x for o in models for v in o.data.vertices)
        M=max((o.matrix_world@v.co).x for o in models for v in o.data.vertices)
        widths.append((name,models,m,M))
    space=.152
    length=sum(M-m for _,_,m,M in widths)+(len(widths)-1)*space
    cursor=-length/2
    for name,models,m,M in widths:
        col=collection(name,scene)
        delta=cursor-m
        for o in models:
            col.objects.link(o)
            o.location.x+=delta
            o.data.materials.clear()
            o.data.materials.append(mat)
        data=bpy.data.curves.new(name+"_Code","FONT")
        meters={"WAL":"1.82 m","STG":"1.98 / 2.15 m"}
        meters.update({f.species:f"{f.height:.2f} m" for f in FORMS if f.species!="STG"})
        data.body=name+"\n"+meters[name]
        data.size=.116
        data.align_x="CENTER"
        data.materials.append(mat)
        label=bpy.data.objects.new(data.name,data)
        col.objects.link(label)
        label.location=(cursor+(M-m)/2,-.04,-.207)
        label.rotation_euler.x=math.pi/2
        cursor+=(M-m)+space
    scene.render.resolution_x,scene.render.resolution_y=2400,1200
    scene.render.resolution_percentage=50 if preview else 100
    scene.cycles.samples=14 if preview else 40
    scene.camera.data.type="ORTHO"
    scene.camera.data.sensor_fit="HORIZONTAL"
    scene.camera.data.ortho_scale=length+.74
    scene.camera.location=(0,-15,1.015)
    scene.camera.rotation_euler=(Vector((0,0,1.015))-scene.camera.location).to_track_quat("-Z","Y").to_euler()
    light_settings=(
        ((-4.9,-6.5,7.2),4850,8.0),
        ((5.2,-5.3,4.0),1550,7.5),
        ((1.35,4.8,6.0),4200,8.7),
    )
    for light,(position,energy,size) in zip((o for o in scene.collection.children["Studio"].objects
                                           if o.type=="LIGHT"),light_settings):
        light.location=position
        light.rotation_euler=(Vector((0,0,.85))-light.location).to_track_quat("-Z","Y").to_euler()
        light.data.energy=energy
        light.data.size=size
    scene.render.filepath=str(renders/"LINEUP_7_characters_clay.png")
    bpy.ops.render.render(write_still=True)
    print(f"BATCH_LINEUP labels={labels} equal_scale=1 wal_source={paths[0]}",flush=True)


def run(args):
    batch=args.output_dir/"batch_v2"
    renders=args.output_dir/"renders/batch6_clay"
    selected=[f for f in FORMS if not args.codes or f.species in args.codes]
    if args.verify:
        for form in selected:
            bpy.ops.wm.open_mainfile(filepath=str(batch/f"{form.code}_clay.blend"),load_ui=False)
            check(form,bpy.context.scene)
            print(f"BATCH_REOPEN {form.code} pass",flush=True)
        return
    if args.lineup_only:
        lineup(args.characters,batch,renders,args.preview)
        return
    batch.mkdir(parents=True,exist_ok=True)
    raw,faces=raw_hand(args.characters)
    for form in selected:
        scene,skin,head=construct(form,raw,faces)
        check(form,scene,strict=not args.preview)
        frame_front(scene,form)
        skin.select_set(True)
        bpy.context.view_layer.objects.active=skin
        scene.render.resolution_x,scene.render.resolution_y=1200,1500
        scene.render.resolution_percentage=100
        scene.render.filepath=f"//../renders/batch6_clay/{form.code}_clay_front.png"
        bpy.context.preferences.filepaths.save_version=0
        bpy.ops.wm.save_as_mainfile(filepath=str(batch/f"{form.code}_clay.blend"),relative_remap=False)
        if not args.skip_render:
            isolated_views(scene,form,renders,args.preview)
    if not args.codes and not args.skip_render:
        lineup(args.characters,batch,renders,args.preview)


if __name__=="__main__":
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--characters",type=Path,default=Path(__file__).resolve().parents[1])
    p.add_argument("--output-dir",type=Path)
    p.add_argument("--codes",nargs="+",choices=[f.species for f in FORMS])
    p.add_argument("--preview",action="store_true")
    p.add_argument("--verify",action="store_true")
    p.add_argument("--skip-render",action="store_true")
    p.add_argument("--lineup-only",action="store_true")
    cfg=p.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    cfg.characters=cfg.characters.resolve()
    cfg.output_dir=(cfg.output_dir or cfg.characters).resolve()
    if cfg.preview and cfg.output_dir==cfg.characters:
        p.error("预览必须输出到单独目录")
    run(cfg)
