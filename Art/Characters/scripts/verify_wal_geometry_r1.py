"""对工作副本复测腰带、披肩、眼睑闭合与脚底原点。只读 Blender 文件。"""

import argparse
from hashlib import sha256
import json
from pathlib import Path
import sys

import bpy
from mathutils import Vector

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from phase0_character_geometry import Surface, bounds, point_inside


def inside_count(points, target, faces=None):
    ids = {i for face in (target.triangles if faces is None else faces) for i in face}
    low,high = bounds([target.points[i] for i in ids])
    tree = target.tree(faces)
    hits = 0
    for p in points:
        if not all(low[d]<p[d]<high[d] for d in range(3)):
            continue
        _, _, _, distance = tree.find_nearest(p)
        if distance>0.001 and point_inside(tree,p):
            hits += 1
    return hits


def garment_metrics(body, garment):
    return {"intersecting_triangle_pairs":len(body.tree().overlap(garment.tree())),
            "body_vertices_inside_garment":inside_count(body.points,garment),
            "garment_vertices_inside_body":inside_count(garment.points,body)}


def eye_measurement(skin, depsgraph, size):
    surface = Surface.read(skin,depsgraph,1)
    eyes = surface.groups["eyesource_l"] | surface.groups["eyesource_r"]
    lids = surface.groups["lid_l"] | surface.groups["lid_r"]
    face = [f for f in surface.triangles if not eyes.intersection(f)]
    eye = [f for f in surface.triangles if eyes.issuperset(f)]
    body_tree, eye_tree = surface.tree(face), surface.tree(eye)
    socket = [f for f in face if 1.59<sum(surface.points[i].z for i in f)/3<1.70
              and sum(surface.points[i].y for i in f)/3<-.09]
    shell = surface.tree(socket)
    self_pairs = sum(i<j and not set(socket[i]).intersection(socket[j])
                     and bool(lids.intersection((*socket[i],*socket[j]))) for i,j in shell.overlap(shell))
    visible = {}
    for side in ("l","r"):
        side_ids = surface.groups["eyesource_"+side]
        low,high = bounds([surface.points[i] for i in side_ids])
        mid=(low+high)*.5
        hits=0
        for xi in range(23):
            for zi in range(21):
                x=mid.x+(xi-11)*.004
                z=mid.z+(zi-10)*.0025
                origin=Vector((x,mid.y-1,z))
                _,_,i,distance = eye_tree.ray_cast(origin,Vector((0,1,0)))
                _,_,_,occluder = body_tree.ray_cast(origin,Vector((0,1,0)))
                if i is not None and (occluder is None or distance<occluder):
                    hits += 1
        visible[side.upper()]=hits
        if size==0:
            radii = [(surface.points[i]-mid).length for i in side_ids]
            if max(abs(radius-.055) for radius in radii)>.001:
                raise RuntimeError(f"眼球 {side} 偏离 55 mm 球面")
    return {"intersecting_triangle_pairs":len(body_tree.overlap(eye_tree)),
            "lid_vertices_inside_eye":inside_count([surface.points[i] for i in lids],surface,eye),
            "socket_self_intersection_pairs":self_pairs,
            "visible_samples_out_of_483":visible}


def protected_assets(root):
    manifest = json.loads((root/"audit_reports"/"baseline_manifest.json").read_text(encoding="utf-8-sig"))
    for row in manifest:
        source, backup = Path(row["source"]),Path(row["baseline"])
        if not backup.stat().st_file_attributes & 1:
            raise RuntimeError(f"基线只读属性失效：{backup}")
        for path in (source,backup):
            if sha256(path.read_bytes()).hexdigest().upper()!=row["sha256"]:
                raise RuntimeError(f"原资产或基线哈希变化：{path}")
    return len(manifest)


def verify():
    root=Path(__file__).resolve().parents[1]
    pairs=protected_assets(root)
    skin = bpy.data.objects["SM_CHR_WAL_RigSkin"]
    depsgraph = bpy.context.evaluated_depsgraph_get()
    expected_images = root/"exports"/"wal_v2"/"textures"
    images = {image.name:str(Path(bpy.path.abspath(image.filepath)).resolve())
              for image in bpy.data.images if image.source=="FILE"}
    if len(images)!=6 or any(Path(p).parent!=expected_images or not Path(p).is_file()
                            for p in images.values()):
        raise RuntimeError("未完整复用原有六张贴图")
    body = Surface.read(skin,depsgraph,1)
    garments = {}
    for name in ("WAL_Wide_Belt","WAL_Fur_Asymmetric_Mantle"):
        mesh = Surface.read(bpy.data.objects[name],depsgraph,1)
        garments[name]=garment_metrics(body,mesh)
    floor={}
    for side in ("L","R"):
        sole=Surface.read(bpy.data.objects["WAL_Boot_Sole_"+side],depsgraph,1)
        low,high=bounds(sole.points)
        floor[side]={"min_z_m":low.z,"sole_max_thickness_m":high.z-low.z}
    blink = {}
    keys = skin.data.shape_keys.key_blocks
    for value in (0,.25,.50,.75,1):
        for side in ("L","R"):
            keys["SK_Blink_"+side].value=value
        bpy.context.view_layer.update()
        blink[str(value)]=eye_measurement(skin,depsgraph,value)
    for side in ("L","R"):
        keys["SK_Blink_"+side].value=0
    return {"protected_source_and_baseline_pairs":pairs, "garment_contact_at_saved_pose":garments,
            "blink_samples":blink,"shoe_sole":floor,"existing_images":images}


if __name__=="__main__":
    args=argparse.ArgumentParser(description=__doc__)
    args.add_argument("--output",required=True,type=Path)
    output=args.parse_args(sys.argv[sys.argv.index("--")+1:]).output.resolve()
    data=verify()
    output.write_text(json.dumps(data,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
    print(f"WAL_A_R1_VERIFY {output}")
    print(json.dumps(data,ensure_ascii=False))
    garments=data["garment_contact_at_saved_pose"].values()
    blinks=data["blink_samples"].values()
    if any(any(metrics.values()) for metrics in garments) or any(
            step["intersecting_triangle_pairs"] or step["lid_vertices_inside_eye"]
            or step["socket_self_intersection_pairs"] for step in blinks):
        raise RuntimeError("保存姿态或眨眼动作存在穿插")
