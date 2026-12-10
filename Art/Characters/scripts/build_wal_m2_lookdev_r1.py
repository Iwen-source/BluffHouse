"""从通过 A/C 的原文件生成 CH01 M2 R1 独立贴图、材质、工作副本及色卡实测。"""

from hashlib import sha256
import json
from pathlib import Path
import sys

import bmesh
import bpy

sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from phase0_character_geometry import is_detachable
from verify_wal_geometry_r1 import protected_assets
from wal_m2_atlas import SETS, face_groups, prepare
from wal_m2_bake import bake, summarize
from wal_m2_geometry import build


ROOT=Path(__file__).resolve().parents[1]
NAME="CH01_WAL_M2_lookdev_r1"
SOURCE=ROOT/"approved"/"CH01_WAL_A_approved_v1.blend"
OUTPUT=ROOT/"work"/(NAME+".blend")
TEXTURES=ROOT/"textures"/"CH01_WAL"
REPORTS=ROOT/"audit_reports"
MAX_BYTES=10_000_000


def material(group,files):
    mat=bpy.data.materials.new("MAT_CHR_WAL_"+group)
    mat.use_backface_culling=False
    nodes=mat.node_tree.nodes
    links=mat.node_tree.links
    pbr=next(n for n in nodes if n.type=="BSDF_PRINCIPLED")
    output=next(n for n in nodes if n.type=="OUTPUT_MATERIAL")
    texcoord=nodes.new("ShaderNodeUVMap")
    texcoord.uv_map="UVMap"
    texcoord.location=(-770,100)
    tex={}
    for i,(label,path) in enumerate(files.items()):
        image=bpy.data.images.load(str(path),check_existing=False)
        image.filepath="//../textures/CH01_WAL/"+path.name
        image.colorspace_settings.name="sRGB" if label=="BaseColor" else "Non-Color"
        if label=="Mask":
            image.alpha_mode="CHANNEL_PACKED"
        node=nodes.new("ShaderNodeTexImage")
        node.image=image
        node.label=label
        node.location=(-560,230-i*300)
        links.new(texcoord.outputs["UV"],node.inputs["Vector"])
        tex[label]=node
    links.new(tex["BaseColor"].outputs["Color"],pbr.inputs["Base Color"])
    normal=nodes.new("ShaderNodeNormalMap")
    normal.uv_map="UVMap"
    normal.location=(-230,-68)
    links.new(tex["Normal"].outputs["Color"],normal.inputs["Color"])
    links.new(normal.outputs["Normal"],pbr.inputs["Normal"])
    channel=nodes.new("ShaderNodeSeparateColor")
    channel.label="Mask R 金属 / G AO / B 皮肤"
    channel.location=(-215,-384)
    links.new(tex["Mask"].outputs["Color"],channel.inputs["Color"])
    links.new(channel.outputs["Red"],pbr.inputs["Metallic"])
    rough=nodes.new("ShaderNodeMath")
    rough.operation="SUBTRACT"
    rough.inputs[0].default_value=1
    rough.location=(-22,-351)
    links.new(tex["Mask"].outputs["Alpha"],rough.inputs[1])
    links.new(rough.outputs[0],pbr.inputs["Roughness"])
    if group=="HeadHand":
        strength=nodes.new("ShaderNodeMath")
        strength.operation="MULTIPLY"
        strength.inputs[1].default_value=.18
        strength.location=(-10,-540)
        links.new(channel.outputs["Blue"],strength.inputs[0])
        links.new(strength.outputs[0],pbr.inputs["Subsurface Weight"])
        pbr.inputs["Subsurface Radius"].default_value=(1.,.45,.25)
        pbr.inputs["Subsurface Scale"].default_value=.012
        mat["skin_subsurface_weight"]=.18
    if group=="Eye":
        pbr.inputs["Coat Weight"].default_value=1
        pbr.inputs["Coat Roughness"].default_value=.03
        pbr.inputs["Coat IOR"].default_value=1.38
        pbr.inputs["IOR"].default_value=1.38
    if group=="FurCard":
        mat.surface_render_method="DITHERED"
        clip=nodes.new("ShaderNodeMath")
        clip.operation="GREATER_THAN"
        clip.inputs[1].default_value=.45
        clip.location=(-210,355)
        clip.label="Alpha Clip 0.45"
        links.new(tex["BaseColor"].outputs["Alpha"],clip.inputs[0])
        links.new(clip.outputs[0],pbr.inputs["Alpha"])
        mat["urp_alpha_clipping"]=True
        mat["urp_alpha_clip_threshold"]=.45
        mat["urp_render_face"]="Both"
    mat["urp_mask_channels"]="R Metallic / G AO / B skin or detail / A Smoothness"
    mat["source_set_resolution"]=SETS[group]
    return mat


def assign(groups, textures, objects):
    prev_materials=set(bpy.data.materials)
    prev_images=set(bpy.data.images)
    for obj in objects:
        obj.data.materials.clear()
    for mat in prev_materials:
        if mat.users==0:
            bpy.data.materials.remove(mat)
    for img in prev_images:
        if img.users==0 and img.source=="FILE":
            bpy.data.images.remove(img)
    for group in SETS:
        mat=material(group,textures[group])
        slots={}
        for obj,i,_ in groups[group]:
            if obj not in slots:
                slots[obj]=len(obj.data.materials)
                obj.data.materials.append(mat)
            obj.data.polygons[i].material_index=slots[obj]


def geometry_gate(rig,skin,objects):
    counts={"character_triangles":0,"scene_triangles":0,"bones":len(rig.data.bones),
            "shape_keys":len(skin.data.shape_keys.key_blocks)-1,"unweighted":0,"nonmanifold":0,
            "flipped_winding":0,"degenerate_faces":0}
    deform={b.name for b in rig.data.bones if b.use_deform}
    for obj in objects:
        m=obj.data
        m.calc_loop_triangles()
        counts["scene_triangles"]+=len(m.loop_triangles)
        if not is_detachable(obj):
            counts["character_triangles"]+=len(m.loop_triangles)
        indices={g.index for g in obj.vertex_groups if g.name in deform}
        for v in m.vertices:
            weights=[w.weight for w in v.groups if w.group in indices and w.weight>1e-6]
            counts["unweighted"]+=not weights
            if weights and (len(weights)>4 or abs(sum(weights)-1)>1e-4):
                raise RuntimeError(f"权重超出限制：{obj.name} {v.index}")
        bm=bmesh.new()
        bm.from_mesh(m)
        counts["nonmanifold"]+=sum(not e.is_manifold for e in bm.edges)
        counts["flipped_winding"]+=sum(e.is_manifold and not e.is_contiguous for e in bm.edges)
        counts["degenerate_faces"]+=sum(f.calc_area()<1e-12 for f in bm.faces)
        bm.free()
    if (counts["character_triangles"]>25000 or counts["bones"]!=62 or counts["shape_keys"]!=8
        or any(counts[k] for k in ("unweighted","nonmanifold","flipped_winding","degenerate_faces"))):
        raise RuntimeError(f"几何红线失败：{counts}")
    print(f"WAL_M2 geometry {counts}",flush=True)
    return counts


def triangulate_ngons(objects):
    # MikkTSpace 的输入只接受三角面与四边面。仅拆分已有 n 边形，
    # 顶点和权重保持原样，带形态键的皮肤已经符合条件。
    for obj in objects:
        if not any(len(p.vertices)>4 for p in obj.data.polygons):
            continue
        if obj.data.shape_keys:
            raise RuntimeError(f"含形态键的网格存在 n 边形：{obj.name}")
        bm=bmesh.new()
        bm.from_mesh(obj.data)
        bmesh.ops.triangulate(bm,faces=[p for p in bm.faces if len(p.verts)>4],ngon_method="EAR_CLIP")
        bm.to_mesh(obj.data)
        bm.free()
        obj.data.update()


def write_report(textures, stats, uv, metrics, before):
    rows=[{"atlas":group,"role":label,"path":str(p),"pixels":f"{SETS[group]} × {SETS[group]}",
           "bytes":p.stat().st_size} for group,entries in textures.items() for label,p in entries.items()]
    size=sum(row["bytes"] for row in rows)
    report={"source_sha256":before,"geometry":metrics,"bytes_total":size,"files":rows,
            "uv_density":uv,"samples":summarize(stats)}
    (REPORTS/(NAME+"_color_check.json")).write_text(json.dumps(report,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
    lines=["# CH01 M2 R1 色卡参数实测", "",
           "以 15 项定案色卡为准。色值为实际写入 PNG 的可见区域像素均值，"
           "混合边、磨边、根尖过渡和污渍纳入均值。Roughness 从 Mask A 反算，Metallic 读取 Mask R。"
           "两者以 8 位 PNG 储存。角膜由独立 Eye 材质设置 Coat 1.0、IOR 1.38、Coat Roughness 0.03。","",
           "护腕和铁箍的数值按色卡验收。铁箍磨边和氧化轮廓由法线和 Mask G 表达，"
           "Roughness 与 Metallic 沿用色卡单值。","",
           "| 部件 | 目标 Hex | 目标 Roughness | 目标 Metallic | BaseColor 均值 | R 均值（范围） | M 均值（范围） | 样本数 |",
           "|---|---|---|---|---|---|---|---:|"]
    for part,row in report["samples"].items():
        abbreviate=lambda k: f'{row[k+"_mean"]:.4f}（{row[k+"_range"][0]:.4f}–{row[k+"_range"][1]:.4f}）'
        lines.append(f'| {part} | {row["target_hex"]} | {row["target_roughness"]} | {row["target_metallic"]} | '
                     f'{row["mean_hex"]} | {abbreviate("roughness")} | {abbreviate("metallic")} | {row["texel_samples"]:,} |')
    lines.extend(["","## 外部贴图","",
                  f"总大小 **{size:,} 字节（{size/1_000_000:.3f} MB）**。Mask R = Metallic，"
                  "G = AO，B = 皮肤/Detail，A = Smoothness。Normal 为 OpenGL Y+。"
                  "FurCard BaseColor 为 RGBA，Alpha Clip Threshold 0.45，URP Render Face = Both。","",
                  "| 贴图 | 分辨率 | 字节 |","|---|---|---:|"])
    for row in rows:
        lines.append(f'| `{row["path"]}` | {row["pixels"]} | {row["bytes"]:,} |')
    lines.extend(["","## UV 与资产预算","",
                  f'角色 {metrics["character_triangles"]:,} tris，场景含配件 {metrics["scene_triangles"]:,} tris。'
                  "各组以共同面积比对齐 UV 岛，再由 Blender 无重叠装箱。",
                  "", "| UV 集 | UV 岛 | 覆盖率 | 每部件线性密度最大偏差 |","|---|---:|---:|---:|"])
    for group,row in uv.items():
        lines.append(f'| {group} | {row["islands"]} | {row["coverage"]:.2%} | {row["max_relative_density_deviation"]:.3%} |')
    (REPORTS/(NAME+"_color_check.md")).write_text("\n".join(lines)+"\n",encoding="utf-8")
    print(f"WAL_M2 external textures {size} bytes across {len(rows)} PNG",flush=True)
    return size


def main():
    if Path(bpy.data.filepath).resolve()!=SOURCE.resolve():
        raise RuntimeError(f"请用 Blender 后台打开 {SOURCE}")
    before=sha256(SOURCE.read_bytes()).hexdigest()
    protected_assets(ROOT)
    rig=next(obj for obj in bpy.context.scene.objects if obj.type=="ARMATURE")
    skin=bpy.data.objects["SM_CHR_WAL_RigSkin"]
    build(rig,skin)
    bpy.context.view_layer.update()
    objects=[x for x in bpy.context.scene.objects if x.type=="MESH"]
    triangulate_ngons(objects)
    metrics=geometry_gate(rig,skin,objects)
    groups=face_groups(objects)
    TEXTURES.mkdir(parents=True,exist_ok=True)
    uv={}
    textures={}
    stats={}
    for group in SETS:
        records,uv[group]=prepare(groups[group],group)
        textures[group]=bake(group,records,TEXTURES,stats,{"HeadHand":.060,"BodyOutfit":.059,
                                                        "Eye":.035,"FurCard":.045}[group])
    size=sum(p.stat().st_size for group in textures.values() for p in group.values())
    if size>MAX_BYTES:
        raise RuntimeError(f"当前贴图 {size:,} 字节，超过十进制 10 MB")
    assign(groups,textures,objects)
    if sha256(SOURCE.read_bytes()).hexdigest()!=before:
        raise RuntimeError("批准资产哈希变化")
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(OUTPUT),relative_remap=False,copy=True,compress=True)
    write_report(textures,stats,uv,metrics,before)


if __name__=="__main__":
    main()
