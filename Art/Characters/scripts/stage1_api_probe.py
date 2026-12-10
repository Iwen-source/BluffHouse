from pathlib import Path
import bpy

assert bpy.ops.wm.read_factory_settings(use_empty=True) == {"FINISHED"}
scene, view = bpy.context.scene, bpy.context.view_layer
scene.unit_settings.system, scene.unit_settings.length_unit = "METRIC", "METERS"
scene.unit_settings.scale_length = 1.0
mesh = bpy.data.meshes.new("ProbeMesh")
mesh.from_pydata([(0, -0.5, 0), (0.5, -0.5, 0), (0.5, 0.5, 0), (0, 0.5, 0),
                  (0, -0.5, 1), (0.5, -0.5, 1), (0.5, 0.5, 1), (0, 0.5, 1)], [],
                 [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6)])
obj = bpy.data.objects.new("ProbeMesh", mesh)
scene.collection.objects.link(obj)
view.objects.active = obj
print(f"[1] Mesh: vertices={len(mesh.vertices)}, faces={len(mesh.polygons)}", flush=True)
for kind in ("MIRROR", "SUBSURF"):
    assert bpy.ops.object.modifier_apply(modifier=obj.modifiers.new(kind, kind).name) == {"FINISHED"}
assert not obj.modifiers and len(obj.data.vertices) == 42 and len(obj.data.polygons) == 40
print(f"[2] Mirror + Subdivision: vertices={len(obj.data.vertices)}, faces={len(obj.data.polygons)}", flush=True)
basis = obj.shape_key_add(name="Basis")
shape = obj.shape_key_add(name="ProbeShape", from_mix=False)
shape.data[0].co.z += 0.1
shape.value = 0.0
print(f"[3] Shape Key: {shape.name}, vertex[0] delta_z={shape.data[0].co.z - basis.data[0].co.z:.3f} m", flush=True)
rig = bpy.data.objects.new("ProbeRig", bpy.data.armatures.new("ProbeRig"))
scene.collection.objects.link(rig)
view.objects.active = rig
assert bpy.ops.object.mode_set(mode="EDIT") == {"FINISHED"}
bone = rig.data.edit_bones.new("ProbeBone")
bone.tail.z = 1.0
assert bpy.ops.object.mode_set(mode="OBJECT") == {"FINISHED"}
group = obj.vertex_groups.new(name="ProbeBone")
group.add(list(range(len(obj.data.vertices))), 1.0, "REPLACE")
obj.parent = rig
obj.modifiers.new("Armature", "ARMATURE").object = rig
print(f"[4] Armature: bones={len(rig.data.bones)}, min_weight={min(group.weight(v.index) for v in obj.data.vertices):.1f}", flush=True)
path = Path(__file__).resolve().parents[1] / "exports" / "_probe_stage1.fbx"
assert bpy.ops.export_scene.fbx(filepath=str(path), object_types={"MESH", "ARMATURE"}, use_mesh_modifiers=False,
                                apply_scale_options="FBX_SCALE_ALL", embed_textures=False, add_leaf_bones=False, bake_anim=False) == {"FINISHED"}
print(f"[5] FBX: bytes={path.stat().st_size}, units={scene.unit_settings.length_unit}, embed_textures=False", flush=True)
