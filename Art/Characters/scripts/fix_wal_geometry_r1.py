"""从 CH01 只读基线重建本轮工作副本。Blender 后台，以 -- --output 指定路径。"""

import argparse
import math
from pathlib import Path
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from phase0_character_geometry import bounds, measure_points
from wal_phase1_face import EYE_Y, FaceEdit, ears, eyeball, knuckle_loops, socket
from wal_phase1_mesh import Source, bell, clamp, smooth
from wal_phase1_outfit import belt, boots, mantle, mustache


def hand_shape(point, groups, rig):
    x,y,z = point
    if not any(k.startswith("hand_") for k in groups):
        return point
    fingers = [(name, weight) for name,weight in groups.items()
               if any("_"+digit+"_" in name for digit in ("Thumb","Index","Middle","Ring","Little"))]
    if fingers:
        # 原手部沿各指已有足够密度，用三节骨轴与原权重控制指节、腱面和节间收窄。
        radial = Vector()
        for name, weight in fingers:
            bone = rig.data.bones[name]
            start, direction = bone.head_local, bone.tail_local-bone.head_local
            along = clamp((point-start).dot(direction)/direction.length_squared)
            axis = start+direction*along
            ridge = .17*bell(along,.19,.20)+.07*bell(along,.82,.15)-.09*bell(along,.52,.22)
            radial += (point-axis)*ridge*weight
        return point+radial
    if .704 < z < .885:
        bump = .019*bell(abs(x),.621,.033)*bell(z,.776,.049)
        bump += .012*bell(abs(x),.734,.027)*bell(z,.766,.047)
        tendons = sum(.005*bell(abs(x),j,.012) for j in (.626,.675,.719,.755))
        p = point.copy()
        if y>0.012:
            p.y += bump*smooth((y-.012)/.055)
        else:
            p.y -= tendons*bell(z,.755,.056)*smooth((.012-y)/.044)
        return p
    return point


def sculpt(edit, rig):
    for i, point in enumerate(edit.vertices):
        weights = edit.weights[i]
        if any(k.startswith("EyeSource_") for k in weights):
            continue
        x,y,z = point
        u = abs(x)
        p = hand_shape(point,weights,rig).copy()
        if .79 < z < 1.34 and u < .46 and y < -.060:
            front = smooth((-y-.060)/.15)
            soften = .052*bell(u,.244,.136)*bell(z,1.12,.132)
            blend = .030*bell(x,0,.205)*bell(z,.969,.185)
            p.y += (soften-blend)*front
        if 1.29 < z < 1.480 and u < .43:
            neck = bell(z,1.376,.048)*(1-smooth((u-.31)/.12))
            p.z += neck*.026
            p.x *= 1-.105*neck
            p.y += neck*(.044 if y<.064 else -.030)
            if y < -.06:
                p.y -= .010*(bell(z,1.348+.035*u,.010)+.008/.010*bell(z,1.376+.018*u,.009))*neck
            if u < .30:
                factor = .60*neck
                for k in list(weights):
                    if k in rig.data.bones:
                        weights[k] *= 1-factor
                weights["JNT_Neck"] = weights.get("JNT_Neck",0)+factor
        if 1.43 < z < 1.595 and y<-.218:
            # 两侧须垫用平缓高原曲面和圆钝外角衔接象牙。
            pad = math.exp(-((u-.119)/.115)**4-((z-1.505)/.058)**4)
            p.y -= .048*pad*smooth((-y-.218)/.13)
            p.x += math.copysign(.019*pad,x)
        if z<.29:
            foot = x-math.copysign(.292,x)
            boot = smooth((.158-z)/.095)
            p.y += .025*boot*bell(z,.046,.041)*smooth((-y-.050)/.13)
            p.x += foot*.10*boot*bell(z,.081,.045)
            fold = bell(z,.210,.043)
            p.x += foot*fold*.09
            p.y += (y+.011)*fold*.08*math.cos(84*z+foot*24)
            p.z = max(.004,p.z)
        edit.vertices[i] = p


def tune_rest_pose(rig):
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    bones = rig.data.edit_bones
    try:
        neck, head = bones["JNT_Neck"], bones["JNT_Head"]
        neck.tail.y += .018
        neck.tail.z += .017
        if not head.use_connect:
            head.head = neck.tail
        head.tail.y += .006
        for side in ("L","R"):
            eye = bones["JNT_Eye_"+side]
            offset = EYE_Y-eye.head.y
            eye.head.y += offset
            eye.tail.y += offset
    finally:
        bpy.ops.object.mode_set(mode="OBJECT")


def center_at_soles(skin, rig):
    bpy.context.view_layer.update()
    points = measure_points(skin,bpy.context.evaluated_depsgraph_get())
    low,_ = bounds(points)
    a,b = bounds([p for p in points if p.z <= low.z+.035])
    sole = (a+b)*.5
    sole.z = min(low.z,*(min(v.co.z for v in bpy.data.objects["WAL_Boot_Sole_"+side].data.vertices)
                         for side in ("L","R")))
    scene = bpy.context.scene
    delta = Matrix.Translation(-sole)
    # 先重设脚底枢轴，再把位移烘进绑定姿态及所有网格与形态键。
    for obj in scene.objects:
        if obj.type=="MESH" and obj.parent==rig:
            local = obj.matrix_world.inverted()@delta@obj.matrix_world
            obj.data.transform(local,shape_keys=True)
    prior = {bone.name: (bone.head_local.copy(),bone.tail_local.copy()) for bone in rig.data.bones}
    rig.data.transform(delta)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    try:
        root = rig.data.edit_bones["JNT_Root"]
        if not any(b.parent==root and b.use_connect for b in rig.data.edit_bones):
            length = root.tail-root.head
            root.head = (0,0,0)
            root.tail = length
    finally:
        bpy.ops.object.mode_set(mode="OBJECT")
    bpy.context.view_layer.update()
    for bone in rig.data.bones:
        if bone.name=="JNT_Root":
            continue
        head,tail = prior[bone.name]
        if max((bone.head_local-head-delta.translation).length,
               (bone.tail_local-tail-delta.translation).length)>1e-5:
            raise RuntimeError(f"重基准后骨骼相对定位改变：{bone.name}")
    print("WAL_A_R1 origin_rebase_m", list(delta.translation), flush=True)


def check_topology(rig):
    triangles = 0
    deform = {b.name for b in rig.data.bones if b.use_deform}
    for obj in bpy.context.scene.objects:
        if obj.type!="MESH":
            continue
        data = obj.data
        data.calc_loop_triangles()
        triangles += len(data.loop_triangles)
        group_ids = {g.index for g in obj.vertex_groups if g.name in deform}
        for v in data.vertices:
            weights = [w.weight for w in v.groups if w.group in group_ids and w.weight>1e-6]
            if not 1<=len(weights)<=4 or abs(sum(weights)-1)>1e-4:
                raise RuntimeError(f"顶点权重异常 {obj.name}/{v.index}")
        bm = bmesh.new()
        try:
            bm.from_mesh(data)
            inverted = sum(e.is_manifold and not e.is_contiguous for e in bm.edges)
            nonmanifold = sum(not e.is_manifold for e in bm.edges)
            degenerate = sum(f.calc_area()<1e-12 for f in bm.faces)
            if inverted or nonmanifold or degenerate:
                raise RuntimeError(f"网格拓扑异常 {obj.name}，非流形 {nonmanifold}，绕序 {inverted}，退化 {degenerate}")
        finally:
            bm.free()
    if triangles>22000 or len(rig.data.bones)!=62:
        raise RuntimeError(f"面数或骨数越界：{triangles} tris / {len(rig.data.bones)} bones")
    print(f"WAL_A_R1 {triangles} tris / 62 bones / 0 unweighted / 0 nonmanifold",flush=True)


def retain_image_links(root, output):
    for image in bpy.data.images:
        if image.source!="FILE" or image.packed_file:
            continue
        from_original = root / image.filepath.removeprefix("//").replace("\\","/")
        if not from_original.is_file():
            raise RuntimeError(f"原贴图路径不存在：{from_original}")
        image.filepath = bpy.path.relpath(str(from_original),start=str(output.parent))


def main(output):
    root = Path(__file__).resolve().parents[1]
    baseline = root/"baseline_audit"/"CH01_WAL_v2_rigged_baseline.blend"
    output = output.resolve()
    work = (root/"work").resolve()
    if output.parent!=work or output.suffix!=".blend":
        raise ValueError("输出必须写入 Art/Characters/work 内的新 .blend")
    if Path(bpy.data.filepath).resolve()!=baseline.resolve():
        raise RuntimeError(f"请通过后台打开只读基线 {baseline}")
    output.parent.mkdir(parents=True,exist_ok=True)
    skin=bpy.data.objects["SM_CHR_WAL_RigSkin"]
    rig=skin.parent
    edit=FaceEdit(skin)
    for side,sign in (("L",1),("R",-1)):
        socket(edit,side,sign)
        eyeball(edit,side,sign)
    ears(edit)
    sculpt(edit,rig)
    knuckle_loops(edit,rig)
    edit.write(rig)
    tune_rest_pose(rig)
    body=Source(skin)
    mustache(body,rig)
    belt(skin,rig)
    offset=mantle(skin,rig)
    boots(body,rig,skin)
    center_at_soles(skin,rig)
    if len(skin.data.shape_keys.key_blocks)!=9:
        raise RuntimeError("形态键数量异常")
    check_topology(rig)
    retain_image_links(root,output)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(output),copy=True,relative_remap=False,compress=True)
    print(f"WAL_A_R1 saved {output} | mantle inner offset {offset:.4f} m",flush=True)


if __name__ == "__main__":
    args=argparse.ArgumentParser(description=__doc__)
    args.add_argument("--output",required=True,type=Path)
    main(args.parse_args(sys.argv[sys.argv.index("--")+1:]).output)
