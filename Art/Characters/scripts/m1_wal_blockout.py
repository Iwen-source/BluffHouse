"""从空 Blender 场景生成 WAL M1 灰模，并输出正视校准图和体块分区图。"""

import argparse
import json
import math
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile


STEM = "CH01_WAL"
WIDTH, HEIGHT = 1600, 2000
TARGETS = (
    ("height", "总身高", 1.820),
    ("head_height", "头高", 0.492),
    ("head_width", "头宽", 0.580),
    ("shoulder_width", "肩宽", 1.353),
    ("chest_width", "胸廓最宽", 1.037),
    ("belly_floor", "腹底高度", 0.519),
    ("inseam", "腿长（胯至地面）", 0.437),
    ("arm_length", "臂长（肩峰至指尖）", 0.819),
    ("hand_length", "手长（腕至指尖）", 0.418),
    ("foot_length", "脚长（Y 向）", 0.382),
)
SHOULDER_Z, ELBOW_Z, WRIST_Z = 1.293, 1.105, 0.917


def interpolate(rows, fraction=4):
    """以保形三次曲线插值截面，在指定尺寸的极值处保持相切。"""
    columns = list(zip(*rows))
    levels = columns[0]
    steps = [b - a for a, b in zip(levels, levels[1:])]
    tangents = []
    for column in columns[1:]:
        slopes = [(b - a) / dz for a, b, dz in zip(column, column[1:], steps)]
        tangents.append([slopes[0], *[
            2 * a * b / (a + b) if a * b > 0 else 0.0
            for a, b in zip(slopes, slopes[1:])
        ], slopes[-1]])
    for i, dz in enumerate(steps):
        for j in range(fraction):
            t = j / fraction
            t2, t3 = t * t, t * t * t
            yield (levels[i] + dz * t, *[
                (2 * t3 - 3 * t2 + 1) * a + (t3 - 2 * t2 + t) * dz * m[i]
                + (-2 * t3 + 3 * t2) * b + (t3 - t2) * dz * m[i + 1]
                for a, b, m in zip(rows[i][1:], rows[i + 1][1:], tangents)
            ])
    yield rows[-1]


def loft(rows, points, faces, side=1):
    """以水平超椭圆截面放样。各行依次为 Z、中心 X/Y、半宽/半深、方圆指数。"""
    count = 64
    rings = []
    centers = {}
    for z, x, y, rx, ry, power in interpolate(rows):
        ring = []
        for i in range(count):
            angle = math.tau * i / count
            c, s = math.cos(angle), math.sin(angle)
            ring.append(len(points))
            points.append((side * (x + rx * math.copysign(abs(c) ** (2 / power), c)),
                           y + ry * math.copysign(abs(s) ** (2 / power), s), z))
        rings.append(ring)
        positive, negative = points[ring[0]], points[ring[count // 2]]
        centers[z] = tuple((a + b) * 0.5 for a, b in zip(positive, negative))

    local_faces = []
    for bottom, top in zip(rings, rings[1:]):
        for i in range(count):
            j = (i + 1) % count
            local_faces.append((bottom[i], bottom[j], top[j], top[i]))
    for row, ring, top in ((rows[0], rings[0], False), (rows[-1], rings[-1], True)):
        z, x, y = row[:3]
        center = len(points)
        points.append((side * x, y, z))
        for i in range(count):
            j = (i + 1) % count
            local_faces.append((center, ring[i], ring[j]) if top else (center, ring[j], ring[i]))
    faces.extend(local_faces if side == 1 else [tuple(reversed(face)) for face in local_faces])
    return centers


def build_masses():
    from mathutils.bvhtree import BVHTree

    points, faces, surfaces = [], [], {}

    def add(name, sections, side=1):
        first = len(faces)
        centers = loft(sections, points, faces, side)
        surfaces[name] = BVHTree.FromPolygons(points, faces[first:])
        return centers

    # 桶身的前腹向下向前坠，肩背向后堆起，胯部在垂腹后方承重。
    add("torso", (
        (.519, 0, -.289, .008, .008, 2.0), (.535, 0, -.272, .136, .095, 2.0),
        (.582, 0, -.213, .290, .214, 2.25), (.666, 0, -.133, .420, .333, 2.45),
        (.786, 0, -.070, .491, .382, 2.55), (.900, 0, -.026, .514, .377, 2.55),
        (1.001, 0, .016, .5185, .350, 2.55), (1.105, 0, .048, .510, .317, 2.5),
        (1.215, 0, .074, .488, .291, 2.45), (1.307, 0, .102, .437, .246, 2.25),
        (1.355, 0, .133, .326, .197, 2.1), (1.410, 0, .148, .011, .011, 2.0),
    ))
    add("pelvis", (
        (.437, 0, .071, .009, .009, 2.0), (.458, 0, .068, .154, .100, 2.0),
        (.502, 0, .064, .298, .188, 2.2), (.579, 0, .067, .361, .242, 2.2),
        (.684, 0, .065, .355, .251, 2.2), (.747, 0, .058, .247, .180, 2.0),
        (.800, 0, .060, .009, .009, 2.0),
    ))
    add("neck", (
        (1.174, 0, .129, .011, .011, 2.0), (1.251, 0, .127, .294, .243, 2.2),
        (1.337, 0, .114, .270, .239, 2.2), (1.422, 0, .067, .228, .206, 2.2),
        (1.516, 0, .014, .171, .146, 2.0), (1.565, 0, .011, .009, .009, 2.0),
    ))
    # 方吻、颊部和厚下颌共用连续截面。前深后浅的变化只表达大形。
    add("head", (
        (1.328, 0, -.223, .013, .010, 2.0), (1.343, 0, -.207, .130, .096, 2.35),
        (1.377, 0, -.183, .210, .152, 3.0), (1.423, 0, -.155, .264, .224, 3.35),
        (1.477, 0, -.137, .286, .284, 3.65), (1.529, 0, -.128, .290, .301, 3.5),
        (1.580, 0, -.101, .283, .273, 3.10), (1.634, 0, -.060, .265, .226, 2.7),
        (1.701, 0, -.048, .229, .183, 2.55), (1.754, 0, -.048, .174, .147, 2.35),
        (1.792, 0, -.049, .103, .101, 2.1), (1.813, 0, -.049, .043, .049, 2.0),
        (1.820, 0, -.049, .010, .011, 2.0),
    ))

    paths = {}
    for side, label in ((1, "L"), (-1, "R")):
        arm = add(f"arm_{label}", (
            (.872, .682, -.012, .025, .034, 2.0),
            (WRIST_Z, .676, -.001, .088, .090, 2.15),
            (.975, .666, .007, .110, .116, 2.26),
            (1.037, .645, .030, .112, .129, 2.26),
            (ELBOW_Z, .628, .056, .104, .137, 2.18),
            (1.165, .591, .063, .112, .153, 2.22),
            (1.230, .546, .063, .1305, .173, 2.26),
            (1.267, .546, .053, .129, .161, 2.20),
            (SHOULDER_Z, .550, .041, .109, .128, 2.15),
            (1.310, .508, .066, .107, .125, 2.12),
            (1.332, .429, .096, .098, .108, 2.0),
            (1.357, .315, .128, .012, .012, 2.0),
        ), side)
        paths[label] = [arm[z] for z in (SHOULDER_Z, ELBOW_Z, WRIST_Z)]
        fingertip = .917 - math.sqrt(.418 ** 2 - .051 ** 2 - .072 ** 2)
        add(f"hand_{label}", (
            (fingertip, .727, -.073, .014, .012, 2.0),
            (.523, .728, -.074, .060, .046, 2.15), (.559, .726, -.068, .091, .075, 2.65),
            (.631, .724, -.057, .109, .095, 2.7), (.706, .706, -.044, .117, .108, 2.6),
            (.771, .683, -.032, .122, .121, 2.38), (.830, .677, -.016, .112, .106, 2.2),
            (.885, .680, -.007, .094, .095, 2.15), (WRIST_Z, .676, -.001, .088, .090, 2.15),
            (.945, .668, .003, .065, .069, 2.0), (.972, .658, .009, .008, .009, 2.0),
        ), side)
        add(f"leg_{label}", (
            (.051, .286, -.008, .010, .010, 2.0), (.097, .284, -.007, .105, .100, 2.14),
            (.156, .277, .013, .122, .112, 2.18), (.228, .270, -.008, .148, .142, 2.2),
            (.298, .259, -.024, .153, .154, 2.18), (.382, .247, .006, .171, .166, 2.16),
            (.463, .228, .043, .172, .174, 2.2), (.550, .207, .058, .158, .164, 2.15),
            (.637, .203, .061, .009, .009, 2.0),
        ), side)
        add(f"foot_{label}", (
            (.000, .299, -.066, .134, .163, 2.8), (.014, .299, -.066, .151, .183, 2.8),
            (.048, .299, -.066, .162, .191, 2.8), (.083, .296, -.060, .158, .177, 2.7),
            (.116, .287, -.039, .134, .146, 2.5), (.144, .277, -.013, .106, .102, 2.2),
            (.189, .269, .012, .008, .008, 2.0),
        ), side)
    return points, faces, surfaces, paths


def make_sculpt(collection):
    import bpy
    import numpy as np

    points, faces, surfaces, paths = build_masses()
    mesh = bpy.data.meshes.new("WAL_M1_Sculpt")
    mesh.from_pydata(points, [], faces)
    mesh.update()
    sculpt = bpy.data.objects.new("WAL_M1_Sculpt", mesh)
    collection.objects.link(sculpt)
    bpy.context.view_layer.objects.active = sculpt
    sculpt.select_set(True)

    # 熔合相交体块并放松接缝，保留一整片可继续雕刻的闭合表面。
    mesh.remesh_voxel_size = .007
    if bpy.ops.object.voxel_remesh() != {"FINISHED"}:
        raise RuntimeError("WAL 灰模体块熔合失败")
    smooth = sculpt.modifiers.new("体块接缝放松", "SMOOTH")
    smooth.factor = .70
    smooth.iterations = 8
    if bpy.ops.object.modifier_apply(modifier=smooth.name) != {"FINISHED"}:
        raise RuntimeError("WAL 灰模接缝放松失败")

    mesh = sculpt.data
    # 在肩根局部放松过渡，保留肩峰、肘、手腕和四肢的外缘尺寸。
    shoulder_root = sculpt.vertex_groups.new(name="肩根过渡")
    for vert in mesh.vertices:
        x, _, z = vert.co
        weight = max(0.0, 1.0 - ((abs(x) - .435) / .145) ** 2 - ((z - 1.285) / .14) ** 2)
        if weight > 0:
            shoulder_root.add([vert.index], weight, "REPLACE")
    smooth = sculpt.modifiers.new("肩根过渡", "SMOOTH")
    smooth.factor = .76
    smooth.iterations = 45
    smooth.vertex_group = shoulder_root.name
    if bpy.ops.object.modifier_apply(modifier=smooth.name) != {"FINISHED"}:
        raise RuntimeError("WAL 灰模肩根过渡失败")
    applied_group = sculpt.vertex_groups.get("肩根过渡")
    if applied_group is not None:
        sculpt.vertex_groups.remove(applied_group)

    mesh = sculpt.data
    xyz = np.empty(len(mesh.vertices) * 3, dtype=np.float32)
    mesh.vertices.foreach_get("co", xyz)
    xyz = xyz.reshape((-1, 3))
    xyz[:, 2] = np.maximum(xyz[:, 2] - .002, 0.0)
    mesh.vertices.foreach_set("co", xyz.ravel())
    mesh.polygons.foreach_set("use_smooth", np.ones(len(mesh.polygons), dtype=np.bool_))
    mesh.update()
    bpy.context.view_layer.update()
    pts = [v.co.copy() for v in mesh.vertices]
    buckets = {name: [] for name in surfaces}
    for point in pts:
        name = min(surfaces, key=lambda name: surfaces[name].find_nearest(point)[3])
        buckets[name].append(point)
    zones = sculpt.vertex_groups.new(name="WAL_M2a_Hands_Below_Wrists")
    zones.add([v.index for v in mesh.vertices if is_hand(v.co)], 1.0, "REPLACE")
    sculpt["M1_中轴测量点_肩肘腕"] = json.dumps(paths)
    return sculpt, pts, buckets, paths


def is_hand(point):
    return point.z < WRIST_Z and abs(point.x) > .53


def measure(pts, buckets, paths):
    from mathutils import Vector

    ground = min(pts, key=lambda p: p.z)
    crown = max(pts, key=lambda p: p.z)
    head = buckets["head"]
    chin = min((p for p in head if p.y < -.17), key=lambda p: p.z)
    shoulders = [p for label in ("L", "R") for p in buckets[f"arm_{label}"] if p.z >= 1.228]
    belly = min((p for p in buckets["torso"] if p.y < -.16 and abs(p.x) < .25), key=lambda p: p.z)
    crotch = min((p for p in buckets["pelvis"] if abs(p.x) < .02), key=lambda p: p.z)

    def span(samples, axis):
        return [min(samples, key=lambda p: p[axis]), max(samples, key=lambda p: p[axis])]

    def extent(samples, axis):
        ends = span(samples, axis)
        return (ends[1][axis] - ends[0][axis], ends)

    readings = [
        (crown.z - ground.z, [Vector((0, 0, ground.z)), crown]),
        (crown.z - chin.z, [chin, crown]),
        extent(head, 0), extent(shoulders, 0), extent(buckets["torso"], 0),
        (belly.z - ground.z, [Vector((belly.x, belly.y, ground.z)), belly]),
        (crotch.z - ground.z, [Vector((crotch.x, crotch.y, ground.z)), crotch]),
    ]
    arms, hands, feet = {}, {}, {}
    foot_samples = {}
    for label in ("L", "R"):
        joints = [Vector(x) for x in paths[label]]
        for center in joints:
            center.z -= .002
        tip = min(buckets[f"hand_{label}"], key=lambda p: p.z)
        arm_path = [*joints, tip]
        arms[label] = (sum((b - a).length for a, b in zip(arm_path, arm_path[1:])), arm_path)
        hands[label] = ((tip - joints[-1]).length, [joints[-1], tip])
        foot_samples[label] = buckets[f"foot_{label}"]
        feet[label] = extent(foot_samples[label], 1)

    def worst(pair, target):
        return max(pair.values(), key=lambda reading: abs(reading[0] - target))

    paired = {"arm_length": arms, "hand_length": hands, "foot_length": feet}
    readings.extend(worst(paired[key], target) for key, _, target in TARGETS[7:])
    result = []
    for (key, label, target), (actual, coordinates) in zip(TARGETS, readings):
        error = abs(actual - target) / target * 100
        by_side = paired.get(key, {})
        sides = "".join(f" {side}={item[0]:.6f}m {side}_error={abs(item[0]-target)/target*100:.3f}%"
                        for side, item in by_side.items())
        output = (f"M1_MEASURE {key} actual={actual:.6f}m target={target:.6f}m "
                  f"error={error:.3f}%{sides}")
        print(output, flush=True)
        result.append(dict(key=key, label=label, target=target, actual=actual, error=error,
                           points=[tuple(p) for p in coordinates], console=output))

    if any(row["error"] >= 2 for row in result):
        raise RuntimeError("M1_MEASURE 尺寸未通过 < 2% 验收")
    return result, arms, hands, feet


def setup_stage(scene, collection):
    import bpy
    from mathutils import Vector

    def aim(obj, target):
        obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()

    def area(name, location, color, energy, size, target):
        data = bpy.data.lights.new(name, "AREA")
        data.color, data.energy, data.size = color, energy, size
        obj = bpy.data.objects.new(name, data)
        collection.objects.link(obj)
        obj.location = location
        aim(obj, target)

    camera = bpy.data.cameras.new("CAM_WAL_M1_Front_50mm")
    camera.lens = 50
    camera.sensor_fit = "VERTICAL"
    camera.sensor_height = 36.0
    cam = bpy.data.objects.new(camera.name, camera)
    collection.objects.link(cam)
    cam.location = (0, -4.0, 1.0)
    aim(cam, (0, 0, 1.0))
    scene.camera = cam
    area("LGT_Key_Warm_45", (-2.5, -2.5, 1.0 + math.hypot(2.5, 2.5)),
         (1.0, .68, .44), 1050, 2.35, (0, 0, 1))
    area("LGT_Fill_Cool", (2.65, -2.05, 2.45), (.49, .68, 1.0), 330, 2.55, (0, 0, .93))
    area("LGT_Back_Rim", (.55, 2.7, 3.75), (1.0, .94, .82), 860, 2.0, (0, 0, 1.12))
    world = bpy.data.worlds.new("WAL_M1_Studio_World")
    background = next(node for node in world.node_tree.nodes if node.type == "BACKGROUND")
    background.inputs["Color"].default_value = (.41, .41, .41, 1)
    background.inputs["Strength"].default_value = .19
    scene.world = world
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 32
    scene.cycles.adaptive_threshold = .035
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = WIDTH, HEIGHT
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.view_settings.view_transform = "AgX"

    clay = bpy.data.materials.new("WAL_M1_Clay_0.5")
    clay.diffuse_color = (.5, .5, .5, 1.0)
    shader = next(node for node in clay.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Base Color"].default_value = clay.diffuse_color
    shader.inputs["Roughness"].default_value = .6
    shader.inputs["Specular IOR Level"].default_value = .3
    return clay


def project_report(scene, rows, arms, hands, feet):
    from bpy_extras.object_utils import world_to_camera_view
    from mathutils import Vector

    def project(point):
        uv = world_to_camera_view(scene, scene.camera, Vector(point))
        return [uv.x * WIDTH, (1 - uv.y) * HEIGHT]

    for row in rows:
        row["pixels"] = [project(point) for point in row["points"]]

    def project_pair(data):
        return {side: [project(p) for p in pair[1]] for side, pair in data.items()}

    return dict(rows=rows, arms=project_pair(arms), hands=project_pair(hands), feet=project_pair(feet))


def render_hand_mask(scene, sculpt, path):
    import bpy
    import numpy as np

    # 使用同一机位和网格生成临时遮罩。分区用色只合成到 PNG。
    indices = np.zeros(len(sculpt.data.polygons), dtype=np.int32)
    for face in sculpt.data.polygons:
        indices[face.index] = is_hand(face.center)
    scene.render.engine = "BLENDER_WORKBENCH"
    shade = scene.display.shading
    shade.light = "FLAT"
    shade.color_type = "MATERIAL"
    shade.show_shadows = False
    shade.show_cavity = False
    shade.show_object_outline = False
    scene.view_settings.view_transform = "Standard"
    black = bpy.data.materials.new("WAL_Overlay_Mask_Body")
    black.diffuse_color = (0, 0, 0, 1)
    white = bpy.data.materials.new("WAL_Overlay_Mask_Hands")
    white.diffuse_color = (1, 1, 1, 1)
    sculpt.data.materials[0] = black
    sculpt.data.materials.append(white)
    sculpt.data.polygons.foreach_set("material_index", indices)
    sculpt.data.update()
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)


def build(output, overlay_python):
    import bpy

    if not bpy.app.background or bpy.data.filepath:
        raise RuntimeError("请从空后台 Blender 进程运行 WAL M1 脚本")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.name = "WAL_M1_Clay_Blockout"
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    sculpts = bpy.data.collections.new("WAL_M1_体块")
    studio = bpy.data.collections.new("WAL_M1_相机和灯光")
    scene.collection.children.link(sculpts)
    scene.collection.children.link(studio)

    render_dir = output / "renders" / "wal_m1"
    render_dir.mkdir(parents=True, exist_ok=True)
    front = render_dir / f"{STEM}_clay_front.png"
    clay = setup_stage(scene, studio)
    sculpt, points, buckets, paths = make_sculpt(sculpts)
    sculpt.data.materials.append(clay)
    rows, arms, hands, feet = measure(points, buckets, paths)
    report = project_report(scene, rows, arms, hands, feet)
    scene["M1_MEASURE"] = "\n".join(row["console"] for row in rows)
    sculpt.data.calc_loop_triangles()
    print(f"M1_GEOMETRY vertices={len(sculpt.data.vertices)} tris={len(sculpt.data.loop_triangles)}",
          flush=True)
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == "VIEW_3D":
                area.spaces.active.region_3d.view_perspective = "CAMERA"

    scene.render.filepath = "//renders/wal_m1/" + front.name
    with tempfile.TemporaryDirectory(prefix="wal_m1_") as workspace:
        temp = Path(workspace)
        checkpoint = temp / "WAL_M1_blockout_checkpoint.blend"
        bpy.ops.wm.save_as_mainfile(filepath=str(checkpoint), copy=True, relative_remap=False)
        scene.render.filepath = str(front)
        bpy.ops.render.render(write_still=True)
        scene.render.filepath = "//renders/wal_m1/" + front.name
        bpy.ops.wm.save_as_mainfile(filepath=str(output / "M1.blend"), relative_remap=False)

        mask = temp / "wrist_mask.png"
        render_hand_mask(scene, sculpt, mask)
        data = temp / "measurements.json"
        data.write_text(json.dumps(report, ensure_ascii=False), encoding="utf-8")
        subprocess.run([overlay_python, "-B", str(Path(__file__).resolve()), "--annotate",
                        str(front), str(mask), str(data)], check=True)


def annotate(front, mask_path, data):
    from PIL import Image, ImageChops, ImageDraw, ImageFont, ImageOps

    report = json.loads(data.read_text(encoding="utf-8"))
    rows = report["rows"]
    base = Image.open(front).convert("RGBA")
    mask = Image.open(mask_path).convert("RGBA")
    hands = ImageChops.multiply(mask.convert("L"), mask.getchannel("A"))
    if not (0 < hands.histogram()[255] < base.getchannel("A").histogram()[255]):
        raise RuntimeError("双手分区遮罩面积异常")

    font_dir = Path(os.environ.get("WINDIR", "C:/Windows")) / "Fonts"
    han_path = font_dir / "msyh.ttc"
    mono_path = font_dir / "consola.ttf"

    def font(size, mono=False):
        return ImageFont.truetype(str(mono_path if mono else han_path), size)

    ink, muted, grid, panel = "#eff5f7", "#a8b8c4", "#3a515c", "#1a2a34"
    guide, green, red = "#e5faff", "#91efac", "#ff8987"
    teal, amber = "#64d2cb", "#f2b168"

    def canvas(character):
        page = Image.new("RGBA", (WIDTH, HEIGHT), "#111c24")
        page.alpha_composite(character)
        return page, ImageDraw.Draw(page)

    def text_at(draw, xy, text, size=26, fill=ink, anchor="lt", mono=False):
        draw.text(xy, text, font=font(size, mono), fill=fill, anchor=anchor)

    def badge(draw, xy, number):
        x, y = xy
        draw.ellipse((x - 17, y - 17, x + 17, y + 17), fill="#233e4a", outline=guide, width=2)
        text_at(draw, (x, y + 1), f"{number:02}", 20, guide, "mm", True)

    def stroke(draw, points, fill=guide, width=3):
        draw.line(points, fill="#0b1920", width=width + 3, joint="curve")
        draw.line(points, fill=fill, width=width, joint="curve")

    def endpoint(draw, point, fill=guide):
        x, y = point
        draw.ellipse((x - 5, y - 5, x + 5, y + 5), fill=fill, outline="#192a33", width=1)

    def vertical(draw, row, x, number, lead=True):
        a, b = row["pixels"]
        stroke(draw, [(x, a[1]), (x, b[1])])
        for p in (a, b):
            if lead:
                stroke(draw, [(x, p[1]), tuple(p)], "#a5bdc8", 2)
                endpoint(draw, p)
            stroke(draw, [(x - 9, p[1]), (x + 9, p[1])])
        badge(draw, (x, (a[1] + b[1]) / 2), number)

    def horizontal(draw, row, offset, number):
        a, b = row["pixels"]
        y = min(a[1], b[1]) + offset
        stroke(draw, [(a[0], y), (b[0], y)])
        for p in (a, b):
            stroke(draw, [tuple(p), (p[0], y)], "#a5bdc8", 2)
            stroke(draw, [(p[0], y - 9), (p[0], y + 9)])
            endpoint(draw, p)
        badge(draw, ((a[0] + b[0]) / 2, y), number)

    page, draw = canvas(base)
    text_at(draw, (86, 65), "WAL / M1  体块尺寸校准", 52)
    text_at(draw, (89, 135), "正视 · 50 mm · 米制 / 双侧项目显示偏差较大的一侧", 27, muted)

    for column, left in enumerate((86, 817)):
        draw.rounded_rectangle((left, 190, left + 697, 386), 15, fill=panel, outline=grid, width=1)
        for label, x in (("测量项", 22), ("实测 m", 362), ("目标 m", 469), ("误差", 599)):
            text_at(draw, (left + x, 201), label, 21, muted)
        for i, row in enumerate(rows[column * 5:column * 5 + 5]):
            y = 241 + i * 29
            text_at(draw, (left + 20, y), f"{column * 5 + i + 1:02}", 21, muted, "lm", True)
            text_at(draw, (left + 60, y), row["label"], 22, ink, "lm")
            text_at(draw, (left + 358, y), f"{row['actual']:.4f}", 24, ink, "lm", True)
            text_at(draw, (left + 468, y), f"{row['target']:.3f}", 24, muted, "lm", True)
            text_at(draw, (left + 593, y), f"{row['error']:.2f}%", 24,
                    red if row["error"] > 5 else green, "lm", True)

    vertical(draw, rows[0], 126, 1)
    vertical(draw, rows[1], 1085, 2)
    horizontal(draw, rows[2], -51, 3)
    horizontal(draw, rows[3], -59, 4)
    horizontal(draw, rows[4], -31, 5)
    vertical(draw, rows[5], 1090, 6)
    vertical(draw, rows[6], 560, 7)
    for number, path, direction in ((8, report["arms"]["L"], 1), (9, report["hands"]["R"], -1)):
        curve = [tuple(p) for p in path]
        stroke(draw, curve)
        for point in curve:
            endpoint(draw, point)
        mid = tuple((a + b) / 2 for a, b in zip(curve[-1], curve[-2]))
        label = (mid[0] + direction * 66, mid[1])
        stroke(draw, [mid, label], width=2)
        badge(draw, label, number)

    feet = [tuple(p) for p in rows[9]["pixels"]]
    for point in feet:
        endpoint(draw, point)
    x, y = feet[0]
    target_x = 1285 if x > WIDTH / 2 else 315
    stroke(draw, [(x, y), (target_x, y), (target_x, 1795)], "#a5bdc8", 2)
    draw.rounded_rectangle((86, 1795, 1514, 1926), 14, fill=panel, outline=grid, width=1)
    badge(draw, (120, 1837), 10)
    text_at(draw, (154, 1824), "脚长 Y 向侧投影", 29)
    text_at(draw, (155, 1871), "前方 −Y / 后方 +Y · 正视透视下，同一地面高度随深度投影", 22, muted)
    for x, title in ((959, "脚尖"), (1260, "后跟")):
        stroke(draw, [(x, 1847), (x, 1875)])
        text_at(draw, (x, 1884), title, 21, muted, "mt")
    stroke(draw, [(959, 1861), (1260, 1861)])
    text_at(draw, (1109, 1833), f"{rows[9]['actual']:.4f} m", 24, guide, "mm", True)
    page.save(front.with_name(f"{STEM}_clay_front_annotated.png"))

    luminance = ImageOps.grayscale(base)
    body_tint = ImageOps.colorize(luminance, "#203739", teal, mid="#397d80")
    hand_tint = ImageOps.colorize(luminance, "#634231", "#ffe0a5", mid="#ba7b49")
    tint = Image.composite(hand_tint, body_tint, hands).convert("RGBA")
    tint.putalpha(base.getchannel("A"))
    zones, draw = canvas(tint)
    text_at(draw, (86, 65), "WAL / M1  体块分区", 52)
    text_at(draw, (89, 135), "M2a 手部重拓扑 / 自建雕刻区域", 27, muted)
    for left, color, heading, detail in (
        (86, amber, "腕以下双手", "M2a 借用 Blender Studio CC0 手部基底重拓扑"),
        (817, teal, "头 / 颈 / 桶身垂腹 / 肩臂 / 腿脚", "全部自建雕刻"),
    ):
        draw.rounded_rectangle((left, 203, left + 697, 343), 15, fill=panel, outline=grid, width=1)
        draw.rounded_rectangle((left + 23, 230, left + 51, 258), 6, fill=color)
        text_at(draw, (left + 70, 229), heading, 31)
        text_at(draw, (left + 71, 284), detail, 23, muted)

    for label, direction in (("R", -1), ("L", 1)):
        x, y = report["hands"][label][0]
        lx = x + direction * 186
        stroke(draw, [(x, y), (lx, y), (lx, y - 47)], amber)
        endpoint(draw, (x, y), amber)
        text_at(draw, (lx, y - 57), "腕部交界", 26, amber, "mb")
    zones.save(front.with_name(f"{STEM}_part_zones.png"))


if __name__ == "__main__":
    if len(sys.argv) > 1 and sys.argv[1] == "--annotate":
        annotate(*(Path(arg) for arg in sys.argv[2:]))
    else:
        args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
        parser = argparse.ArgumentParser(description=__doc__)
        parser.add_argument("--output-dir", type=Path, default=Path(__file__).resolve().parents[1])
        parser.add_argument("--overlay-python", default=shutil.which("python"))
        options = parser.parse_args(args)
        if not options.overlay_python:
            parser.error("请用 --overlay-python 指定已安装 Pillow 的 Python。")
        build(options.output_dir.resolve(), options.overlay_python)
