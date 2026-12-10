"""从 CH01 Round 1 工作副本派生 Round 2，原材质和贴图随副本复用。"""

from hashlib import sha256
from pathlib import Path
import sys

import bpy

sys.dont_write_bytecode = True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from fix_wal_geometry_r1 import check_topology
from wal_phase1_face import FaceEdit
from wal_phase1_mesh import Source
from wal_phase1_r2_face import lower_lid, neck_and_muzzle, original_eye_data, spherical_eyes
from wal_phase1_r2_outfit import mantle, whiskers


def mesh_budget():
    total=0
    for obj in bpy.context.scene.objects:
        if obj.type=="MESH" and obj.name!="WAL_Fur_Asymmetric_Mantle":
            obj.data.calc_loop_triangles()
            total+=len(obj.data.loop_triangles)
    return 22000-total


def main():
    root=Path(__file__).resolve().parents[1]
    source=root/"work"/"CH01_WAL_A_fix_r1.blend"
    output=root/"work"/"CH01_WAL_A_fix_r2.blend"
    if Path(bpy.data.filepath).resolve()!=source.resolve():
        raise RuntimeError(f"后台应打开基准工作副本 {source}")
    digest=sha256(source.read_bytes()).hexdigest()
    eye_data=original_eye_data(root)
    skin=bpy.data.objects["SM_CHR_WAL_RigSkin"]
    rig=skin.parent
    edit=FaceEdit(skin)
    lower_lid(edit)
    neck_and_muzzle(edit)
    spherical_eyes(edit,eye_data)
    edit.write(rig)
    skin.data.name=skin.name+"_A_R2"
    body=Source(skin)
    whiskers(body,rig)
    mantle(body,rig,mesh_budget())
    check_topology(rig)
    if len(skin.data.shape_keys.key_blocks)!=9:
        raise RuntimeError("形态键数量失配")
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(output),copy=True,relative_remap=False,compress=True)
    if sha256(source.read_bytes()).hexdigest()!=digest:
        raise RuntimeError("R1 工作副本发生变化")
    print(f"WAL_R2 saved {output} | R1 SHA256 {digest}")


if __name__=="__main__":
    main()
