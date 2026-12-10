"""只读复测 M2 成品，记录披肩各层接触和眨眼。"""

from hashlib import sha256
import json
from pathlib import Path
import sys

import bpy

sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from build_wal_m2_lookdev_r1 import geometry_gate, MAX_BYTES, NAME, REPORTS, SOURCE, TEXTURES
from phase0_character_geometry import Surface
from verify_wal_geometry_r1 import eye_measurement, garment_metrics, protected_assets


def run():
    report=json.loads((REPORTS/(NAME+"_color_check.json")).read_text(encoding="utf-8"))
    if sha256(SOURCE.read_bytes()).hexdigest()!=report["source_sha256"]:
        raise RuntimeError("批准版哈希变化")
    assets=protected_assets(SOURCE.parents[1])
    textures={}
    for img in bpy.data.images:
        if img.source!="FILE":
            continue
        p=Path(bpy.path.abspath(img.filepath)).resolve()
        if p.parent!=TEXTURES or not p.is_file() or img.packed_file:
            raise RuntimeError(f"贴图未审批或不是外部链接：{img.name}")
        textures[p.name]={"bytes":p.stat().st_size,"pixels":list(img.size)}
    if len(textures)!=12 or sum(r["bytes"] for r in textures.values())>MAX_BYTES:
        raise RuntimeError("贴图数量或体积越界")
    skin=bpy.data.objects["SM_CHR_WAL_RigSkin"]
    objects=[o for o in bpy.context.scene.objects if o.type=="MESH"]
    names={mat.name for obj in objects for mat in obj.data.materials}
    if names!={"MAT_CHR_WAL_"+s for s in ("HeadHand","BodyOutfit","Eye","FurCard")}:
        raise RuntimeError(f"材质集名称不匹配：{sorted(names)}")
    metrics=geometry_gate(skin.parent,skin,objects)
    depsgraph=bpy.context.evaluated_depsgraph_get()
    body=Surface.read(skin,depsgraph,1)
    garments={}
    layers={}
    for obj in objects:
        if any(k in obj.name for k in ("Asymmetric_Mantle","Mantle_Fur_","Mantle_FurCard","Mustache_FurCard")):
            garments[obj.name]=garment_metrics(body,Surface.read(obj,depsgraph,1))
        if "Mantle_Fur" in obj.name:
            layers[obj.name]={"tuft_width_m":obj.get("fur_tuft_width_m"),
                              "thickness_m":obj.get("fur_thickness_m",.00016)}
    eyes={}
    for value in (0,.25,.5,.75,1):
        for side in ("L","R"):
            skin.data.shape_keys.key_blocks["SK_Blink_"+side].value=value
        bpy.context.view_layer.update()
        eyes[str(value)]=eye_measurement(skin,depsgraph,value)
    out={"geometry":metrics,"external_textures":textures,"baseline_pairs":assets,
         "references":{"approved_sha256":report["source_sha256"]},
         "mantle_to_body":garments,"fur_layers":layers,"blink_samples":eyes}
    path=REPORTS/"json"/(NAME+"_verify.json")
    path.write_text(json.dumps(out,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
    if any(any(x.values()) for x in garments.values()) or any(
        any(m[k] for k in ("intersecting_triangle_pairs","lid_vertices_inside_eye",
                           "socket_self_intersection_pairs")) for m in eyes.values()):
        raise RuntimeError(f"局部穿插详见 {path}")
    print(f"WAL_M2 verified {path}",flush=True)


if __name__=="__main__":
    run()
