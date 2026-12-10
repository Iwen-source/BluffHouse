"""将审批角色导出为 Unity 版 FBX，复制独立贴图并回读网格与动作。"""

import argparse
from hashlib import sha256
import json
from math import sin, tau
from pathlib import Path
import shutil
import sys

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from phase0_character_geometry import is_detachable
from wal_rig import move, reset_pose, turn

DEFAULT_CODE = "CH01_WAL"
SEATED_HEIGHT = .460
RUG_TOP = .008
POSE_FPS = 30


def model_objects():
    objects = list(bpy.context.scene.objects)
    rigs = [o for o in objects if o.type=="ARMATURE"]
    if len(rigs)!=1:
        raise RuntimeError(f"需要且仅允许一套骨架，实际 {len(rigs)}")
    rig = rigs[0]
    meshes = [o for o in objects if o.type=="MESH"
              and any(m.type=="ARMATURE" and m.object==rig for m in o.modifiers)]
    if not meshes:
        raise RuntimeError("未找到绑定到该骨架的网格")
    return rig,meshes


def counts(rig,meshes):
    bones = sorted(b.name for b in rig.data.bones)
    if any(not b.startswith("JNT_") for b in bones):
        raise RuntimeError("骨骼命名不符合 JNT_ 要求")
    keys = []
    total = char = 0
    for obj in meshes:
        mesh = obj.data
        mesh.calc_loop_triangles()
        total += len(mesh.loop_triangles)
        if not is_detachable(obj):
            char += len(mesh.loop_triangles)
        if mesh.shape_keys:
            keys.extend(k.name for k in list(mesh.shape_keys.key_blocks)[1:])
    if any(not k.startswith("SK_") for k in keys) or len(keys)!=len(set(keys)):
        raise RuntimeError(f"形态键名称或唯一性不符合要求：{keys}")
    return {"bones":bones,"shapes":sorted(keys),"total_triangles":total,"character_triangles":char}


def mesh_topology(mesh):
    return len(mesh.vertices),tuple(tuple(f.vertices) for f in mesh.polygons)


def bake_non_armature(obj):
    # 对 Basis 和每个形态键分别计算同一套修改器，保持源骨架与蒙皮权重。
    probe = obj.copy()
    scratch = probe.data = obj.data.copy()
    bpy.context.scene.collection.objects.link(probe)
    probe.animation_data_clear()
    probe.shape_key_clear()
    for modifier in tuple(probe.modifiers):
        if modifier.type=="ARMATURE":
            probe.modifiers.remove(modifier)
    try:
        keys = obj.data.shape_keys
        if keys is None:
            bpy.context.view_layer.update()
            graph = bpy.context.evaluated_depsgraph_get()
            result = bpy.data.meshes.new_from_object(probe.evaluated_get(graph),preserve_all_data_layers=True,depsgraph=graph)
            samples = []
        else:
            samples = []
            for key in keys.key_blocks:
                for vertex,original in zip(scratch.vertices,key.data):
                    vertex.co = original.co
                scratch.update()
                bpy.context.view_layer.update()
                graph = bpy.context.evaluated_depsgraph_get()
                evaluated = probe.evaluated_get(graph)
                if not samples:
                    result = bpy.data.meshes.new_from_object(evaluated,preserve_all_data_layers=True,depsgraph=graph)
                    signature = mesh_topology(result)
                if mesh_topology(evaluated.data)!=signature:
                    raise RuntimeError(f"修改器使 {obj.name}/{key.name} 的顶点对应关系变化")
                samples.append((key,[v.co.copy() for v in evaluated.data.vertices]))
        obj.data = result
        for key,points in samples:
            new_key = obj.shape_key_add(name=key.name)
            new_key.slider_min,new_key.slider_max = key.slider_min,key.slider_max
            new_key.vertex_group = key.vertex_group
            for vertex,point in zip(new_key.data,points):
                vertex.co = point
        for key,_ in samples:
            obj.data.shape_keys.key_blocks[key.name].relative_key = obj.data.shape_keys.key_blocks[key.relative_key.name]
        for modifier in tuple(obj.modifiers):
            if modifier.type!="ARMATURE":
                obj.modifiers.remove(modifier)
    finally:
        bpy.data.objects.remove(probe,do_unlink=True)
        bpy.data.meshes.remove(scratch)


def apply_modifiers(meshes):
    for obj in meshes:
        if any(m.type!="ARMATURE" for m in obj.modifiers):
            bake_non_armature(obj)


def set_world_bone(bone, head, aim=None, original_scale=True):
    rest = bone.bone.matrix_local.copy()
    rest.translation = head
    if aim is not None:
        direction = aim-head
        axis = rest.to_3x3().col[1]
        rotation = axis.rotation_difference(direction.normalized()).to_matrix().to_4x4()
        rest = rotation @ bone.bone.matrix_local
        rest.translation = head
        if not original_scale:
            rest @= Matrix.Diagonal((1,direction.length/bone.bone.length,1,1))
    bone.matrix = rest
    bpy.context.view_layer.update()


def boot_floor(meshes,side):
    obj = next(o for o in meshes if o.name=="WAL_Boot_Sole_"+side)
    dg = bpy.context.evaluated_depsgraph_get()
    evaluated = obj.evaluated_get(dg)
    return min((evaluated.matrix_world @ v.co).z for v in evaluated.data.vertices)


def seat_support(skin,scale):
    dg = bpy.context.evaluated_depsgraph_get()
    obj = skin.evaluated_get(dg)
    shell = [obj.matrix_world @ v.co for v in obj.data.vertices]
    hips = skin.vertex_groups["JNT_Hips"].index
    return min(p.z*scale for v,p in zip(skin.data.vertices,shell)
               if any(g.group==hips and g.weight>=.20 for g in v.groups)
               and (Vector((p.x,p.y)).length*scale)<.201)


def wal_seated(rig,meshes,time,look,scale):
    reset_pose(rig)
    for bone in rig.pose.bones:
        bone.scale = (1,1,1)
    # 米制网格保持审批高度，动作按最终 Prefab 站高适配现有椅面和地毯。
    skin = next(o for o in meshes if o.data.shape_keys)
    torso = .15+ .55*sin(tau*time)
    # 骨盆靠后落座，膝盖向两侧打开，为实际桌沿和木椅让出空间。
    hip_y = .103
    hip_z = .29
    move(rig,"Hips",(0,hip_y,hip_z))
    turn(rig,"Spine",5+torso)
    turn(rig,"Chest",look*3,(0,0,1))
    turn(rig,"Head",look*12,(0,0,1))
    for side,sign in (("L",1),("R",-1)):
        turn(rig,"UpperArm_"+side,sign*10,(0,0,1))
        turn(rig,"LowerArm_"+side,-30)
        turn(rig,"Hand_"+side,sign*8,(0,0,1))
    bpy.context.view_layer.update()

    for _ in range(4):
        move(rig,"Hips",(0,hip_y,hip_z))
        bpy.context.view_layer.update()
        for side,sign in (("L",1),("R",-1)):
            thigh = rig.pose.bones["JNT_Thigh_"+side]
            calf = rig.pose.bones["JNT_Calf_"+side]
            foot = rig.pose.bones["JNT_Foot_"+side]
            hip = thigh.head.copy()
            set_world_bone(thigh,hip,hip+Vector((sign*.240,-.145,.018)))
            knee = calf.head.copy()
            rest_axes = foot.bone.matrix_local.to_3x3().col
            down = max((axis.copy() for axis in rest_axes),key=lambda axis:abs(axis.z))
            if down.z>0:
                down.negate()
            sole = next(o for o in meshes if o.name=="WAL_Boot_Sole_"+side)
            rest_floor = min((sole.matrix_world @ v.co).z for v in sole.data.vertices)
            ankle_z = foot.bone.head_local.z-rest_floor+RUG_TOP/scale
            # 小腿沿靴骨的一条主轴伸展，子骨可精确抵消尺度，鞋底保持平面。
            for _ in range(2):
                ankle = knee + down*((ankle_z-knee.z)/down.z)
                set_world_bone(calf,knee,ankle,False)
                set_world_bone(foot,ankle)
                ankle_z += RUG_TOP/scale-boot_floor(meshes,side)
        hip_z += (SEATED_HEIGHT+.001-seat_support(skin,scale))/scale


def actions(rig,meshes,profile,requested,standing_height):
    scene = bpy.context.scene
    scene.render.fps = POSE_FPS
    scene.render.fps_base = 1
    if profile=="wal":
        rig.animation_data_clear()
        for action in list(bpy.data.actions):
            bpy.data.actions.remove(action)
        for name,seconds in (("Idle_Breath",3),("TurnLook",3)):
            slot = rig.animation_data_create()
            slot.action = bpy.data.actions.new(name)
            for index in range(0,seconds*POSE_FPS+1,5):
                frame = index+1
                scene.frame_set(frame)
                t = index/(seconds*POSE_FPS)
                wal_seated(rig,meshes,t,0 if name=="Idle_Breath" else sin(tau*t),1.50/standing_height)
                for bone in rig.pose.bones:
                    for channel in ("location","rotation_quaternion","scale"):
                        bone.keyframe_insert(data_path=channel,frame=frame,group=bone.name)
        rig.animation_data.action = None
        return {"Idle_Breath","TurnLook"}
    names = set(requested)
    if len(names)<2 or any(bpy.data.actions.get(name) is None for name in names):
        raise RuntimeError("其他角色须提供至少两个已创作的 Armature Action")
    rig.animation_data_clear()
    for action in list(bpy.data.actions):
        if action.name not in names:
            bpy.data.actions.remove(action)
    return names


def copy_textures(folder,destination):
    files = sorted(folder.glob("*.png"))
    if not files or sum(p.stat().st_size for p in files)>10_000_000:
        raise RuntimeError(f"贴图清单为空或超过 10 MB：{folder}")
    destination.mkdir(parents=True,exist_ok=True)
    for file in files:
        target = destination/file.name
        if target.resolve()!=file.resolve():
            shutil.copyfile(file,target)
    for image in bpy.data.images:
        if image.source!="FILE":
            continue
        target = destination/Path(image.filepath).name
        if image.packed_file or not target.is_file():
            raise RuntimeError(f"源模型贴图引用异常：{image.name}")
        image.filepath = str(target)
    return {p.name:p.stat().st_size for p in files}


def validate_binary(path,names):
    from io_scene_fbx import parse_fbx
    root,_ = parse_fbx.parse(str(path))
    objects = next(e for e in root.elems if e.id==b"Objects")
    stacks = {e.props[1].split(b"\x00\x01")[0].decode().rsplit("|",1)[-1] for e in objects.elems if e.id==b"AnimationStack"}
    if stacks!=names:
        raise RuntimeError(f"FBX 动作不符合预期：{stacks}")
    media = [e for e in objects.elems if e.id==b"Video"]
    if any(item.props and item.props[0] for e in media for item in e.elems if item.id==b"Content"):
        raise RuntimeError("FBX 不允许内嵌贴图")
    return sorted(stacks)


def mesh_bounds(meshes):
    vertices = [obj.matrix_world @ v.co for obj in meshes if not is_detachable(obj) for v in obj.data.vertices]
    return [round(max(p[i] for p in vertices)-min(p[i] for p in vertices),6) for i in range(3)]


def main(args):
    source = args.blend.resolve()
    if Path(bpy.data.filepath).resolve()!=source:
        raise RuntimeError(f"请在 Blender 中打开 {source}")
    start = sha256(source.read_bytes()).hexdigest()
    scene = bpy.context.scene
    if abs(scene.unit_settings.scale_length-1)>1e-6:
        raise RuntimeError("审批源必须采用 1 米场景单位")
    rig,meshes = model_objects()
    bpy.ops.object.select_all(action="DESELECT")
    apply_modifiers(meshes)
    expected = counts(rig,meshes)
    if len(expected["bones"])!=args.bones or len(expected["shapes"])!=args.shapes or expected["character_triangles"]>25000:
        raise RuntimeError(f"导出预算失败：{expected}")
    reset_pose(rig)
    bounds = mesh_bounds(meshes)
    names = actions(rig,meshes,args.profile,args.action,bounds[2])
    reset_pose(rig)
    for bone in rig.pose.bones:
        bone.scale = (1,1,1)
    for obj in [rig,*meshes]:
        obj.select_set(True)
        if obj.type=="MESH" and obj.data.shape_keys:
            obj.data.shape_keys.animation_data_clear()
            for key in obj.data.shape_keys.key_blocks:
                key.value = 0.0
    bpy.context.view_layer.objects.active = rig
    scene.frame_set(1)
    dest = args.output.resolve()
    pngs = copy_textures(args.textures.resolve(),dest.parent/"Textures")
    result = bpy.ops.export_scene.fbx(filepath=str(dest),use_selection=True,object_types={"MESH","ARMATURE"},
        axis_forward="-Z",axis_up="Y",global_scale=1.0,apply_unit_scale=True,apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=False,use_mesh_modifiers=True,use_triangles=True,mesh_smooth_type="FACE",
        use_tspace=True,add_leaf_bones=False,use_armature_deform_only=False,path_mode="AUTO",embed_textures=False,
        bake_anim=True,bake_anim_use_all_bones=True,bake_anim_use_nla_strips=False,bake_anim_use_all_actions=True,
        bake_anim_force_startend_keying=True,bake_anim_step=1.0,bake_anim_simplify_factor=0.0)
    if result!={"FINISHED"} or sha256(source.read_bytes()).hexdigest()!=start:
        raise RuntimeError("FBX 导出失败或审批源哈希变化")
    stacks = validate_binary(dest,names)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if bpy.ops.import_scene.fbx(filepath=str(dest),use_anim=True,use_image_search=False)!={"FINISHED"}:
        raise RuntimeError("FBX 不能回读")
    rig,meshes = model_objects()
    # FBX 回读一般继承物体名称，附件计数按统一命名识别。
    actual = counts(rig,meshes)
    if actual!=expected or any(abs(s-1)>1e-4 for s in rig.scale):
        raise RuntimeError(f"FBX 回读不一致：{actual}，骨架比例 {tuple(rig.scale)}")
    imported_actions = [a.name for a in bpy.data.actions if a.users and any(n in a.name for n in names)]
    if len(imported_actions)<len(names):
        raise RuntimeError(f"FBX 回读缺少动作：{imported_actions}")
    output = {"source_sha256":start,"source_standing_size_m":bounds,
              **actual,"actions":stacks,"pngs":pngs,"png_bytes":sum(pngs.values()),"fbx_bytes":dest.stat().st_size}
    print("WAL_M3_FBX "+json.dumps(output,ensure_ascii=False),flush=True)
    if args.report:
        args.report.write_text(json.dumps(output,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")


if __name__=="__main__":
    project = Path(__file__).resolve().parents[3]
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--blend",type=Path,default=project/"Art/Characters/approved/CH01_WAL_M2_approved_v1.blend")
    parser.add_argument("--output",type=Path,default=project/f"Assets/_Project/Art/Characters/{DEFAULT_CODE}/SK_{DEFAULT_CODE}.fbx")
    parser.add_argument("--textures",type=Path,default=project/"Art/Characters/textures/CH01_WAL/r3")
    parser.add_argument("--profile",choices=("wal","actions"),default="wal")
    parser.add_argument("--action",action="append",default=[])
    parser.add_argument("--bones",type=int,default=62)
    parser.add_argument("--shapes",type=int,default=8)
    parser.add_argument("--report",type=Path)
    main(parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []))
