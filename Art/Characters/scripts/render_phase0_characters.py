"""固定机位预设。通过 Blender 后台运行，原资产只读，输出四张 PNG。"""

import argparse
from math import radians, sin, cos
from pathlib import Path
import sys

import bpy
from mathutils import Vector

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from phase0_character_geometry import character_objects, is_detachable, measure_points, bounds, head_points


VIEWS = {"front": (0, False), "side90": (90, False),
         "side45": (45, False), "head": (0, True)}
RESOLUTION = 960
SAMPLES = 32
LIGHTS = (
    ("Key", (-3.2, -4.0, 4.4), 640, 3.0, (1.0, .88, .78)),
    ("Fill", (3.2, -2.8, 2.8), 350, 3.2, (.77, .88, 1.0)),
    ("Rim", (1.0, 3.0, 3.9), 560, 2.4, (.84, .91, 1.0)),
)


def stage(source_scene):
    scene = bpy.data.scenes.new("Phase0_Transient_Studio")
    items = character_objects(source_scene.objects)
    for obj in items:
        if not obj.hide_render:
            scene.collection.objects.link(obj)
    scene.frame_set(source_scene.frame_current, subframe=source_scene.frame_subframe)
    bpy.context.window.scene = scene

    world = bpy.data.worlds.new("Phase0_Neutral")
    background = next(node for node in world.node_tree.nodes if node.type == "BACKGROUND")
    background.inputs["Color"].default_value = (.14, .17, .21, 1)
    background.inputs["Strength"].default_value = .42
    scene.world = world
    for name, position, power, size, color in LIGHTS:
        light = bpy.data.lights.new("Phase0_" + name, "AREA")
        light.energy, light.shape, light.size, light.color = power, "DISK", size, color
        obj = bpy.data.objects.new(light.name, light)
        scene.collection.objects.link(obj)
        obj.location = position
        obj.rotation_euler = (Vector((0, 0, 1.03))-obj.location).to_track_quat("-Z", "Y").to_euler()

    scene.render.engine = "CYCLES"
    scene.cycles.samples = SAMPLES
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 5
    scene.render.resolution_x = scene.render.resolution_y = RESOLUTION
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "AgX"
    scene.render.use_compositing = False
    scene.render.use_sequencer = False
    return scene, [o for o in items if o.type == "MESH" and not o.hide_render]


def configure_device(scene, device):
    if device == "CPU":
        scene.cycles.device = "CPU"
        return
    prefs = bpy.context.preferences.addons["cycles"].preferences
    prefs.compute_device_type = device
    prefs.refresh_devices()
    found = False
    for entry in prefs.devices:
        entry.use = entry.type == device
        found |= entry.use
    if not found:
        raise RuntimeError(f"没有可用的 Cycles {device} 设备")
    scene.cycles.device = "GPU"


def render(folder, device, views):
    folder = folder.resolve()
    scene, meshes = stage(bpy.context.scene)
    configure_device(scene, device)
    depsgraph = bpy.context.evaluated_depsgraph_get()
    points = [p for obj in meshes if not is_detachable(obj) for p in measure_points(obj, depsgraph)]
    low, high = bounds(points)
    full = [p for obj in meshes for p in measure_points(obj, depsgraph)]
    head = head_points(meshes, depsgraph, points, low, high)
    details = ("_sailor_cap", "_ear_", "_antler_", "_cheek_ruff_", "_monocle_frame")
    head += [p for obj in meshes if any(key in obj.name.lower() for key in details)
             for p in measure_points(obj, depsgraph)]
    camera_data = bpy.data.cameras.new("Phase0_Ortho")
    camera_data.type = "ORTHO"
    camera = bpy.data.objects.new(camera_data.name, camera_data)
    scene.collection.objects.link(camera)
    scene.camera = camera
    folder.mkdir(parents=True, exist_ok=True)
    for name in views:
        degrees, close = VIEWS[name]
        angle = radians(degrees)
        forward = Vector((sin(angle), -cos(angle), 0))
        right = Vector((cos(angle), sin(angle), 0))
        framed = head if close else full
        xmin, xmax = min(p.dot(right) for p in framed), max(p.dot(right) for p in framed)
        zmin, zmax = min(p.z for p in framed), max(p.z for p in framed)
        center = right*((xmin+xmax)/2) + Vector((0, 0, (zmin+zmax)/2))
        center += forward*((low+high).dot(forward)/2)
        camera.location = center + forward*6.0
        camera.rotation_euler = (-forward).to_track_quat("-Z", "Y").to_euler()
        camera_data.ortho_scale = max(xmax-xmin, zmax-zmin) * (1.33 if close else 1.17)
        scene.render.filepath = str(folder / (name + ".png"))
        bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--device", default="CPU", choices=("CPU", "OPTIX", "CUDA"))
    parser.add_argument("--view", choices=VIEWS, action="append", help="仅重渲染指定角度，可重复提供")
    argv = sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
    args = parser.parse_args(argv)
    render(args.output, args.device, args.view or VIEWS)
