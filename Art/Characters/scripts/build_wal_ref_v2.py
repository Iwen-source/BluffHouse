"""构建 BluffHouse 原创 WAL V2 灰模及四个标准审阅视角。"""

import argparse
from collections import Counter
from itertools import combinations
import math
from pathlib import Path
import sys

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import tessellate_polygon

sys.path.insert(0, str(Path(__file__).resolve().parent))
import m2a_wal_body_limbs as base
from m1_wal_blockout import interpolate

TAU = math.tau
FRONT = Vector((0, -1, 0))
NAMES = ("Body", "Head_Mustache_Tusks", "Acc_FurShoulder", "Acc_BeltAnchor", "Acc_Bracers")


def mesh_object(name, surface, collection, clay):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(surface.points, [], surface.faces)
    if mesh.validate():
        raise RuntimeError(f"{name} 网格发生自动修复")
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    mesh.materials.append(clay)
    for face in mesh.polygons:
        face.use_smooth = True
    obj.cycles.shadow_terminator_geometry_offset = .5
    return obj


def neck_cap(surface, rim, direction):
    center = Vector((0,.032,1.394))
    inner = surface.ring([center.lerp(surface.points[i], .66) + Vector((0,0,direction*.011))
                          for i in rim])
    surface.bridge(rim, inner)
    surface.cap(inner, lift=direction*.010)


def make_skin(old, body_col, head_col, clay):
    # 沿用批准的 M2a 网格与测量点，裁出占位头并沿同一颈环接合新头。
    source = old["CC0 source"]
    chars = Path(bpy.data.filepath).parent
    bundle = (chars / "_thirdparty/blender_human_base_meshes/human-base-meshes-bundle-v1.4.1"
              / "human_base_meshes_bundle.blend")
    raw, faces = base.load_hand(bundle)
    original = base.Surface()
    waist, slots, belly, chin, chest = base.make_torso(original)
    torso_end = len(original.points)
    crotch, feet = base.make_legs(original, waist)
    hands = base.add_hands(original, raw, faces)
    shoulders = base.make_arms(original, slots, hands)
    base.soften_shoulder_joins(original)
    if len(original.points) != len(old.data.vertices) or any(
        (p - v.co).length > 2e-6 for p, v in zip(original.points, old.data.vertices)
    ):
        raise RuntimeError("M2a 存档和生成器顶点顺序不一致")
    original.points = [v.co.copy() for v in old.data.vertices]
    bpy.context.scene.pop("M2A_MEASURE", None)

    head_zone = original.zones["head"]
    seam = head_zone[:base.RING]
    removed = set(range(seam[-1] + 1, head_zone[-1] + 1 + (base.RING//4 - 1)**2))
    body = base.Surface()
    mapping = {i: body.vertex(p) for i, p in enumerate(original.points) if i not in removed}
    kept = []
    for i, face in enumerate(original.faces):
        if not removed.intersection(face):
            body.faces.append(tuple(mapping[j] for j in face))
            kept.append(i)
    neck_cap(body, [mapping[i] for i in seam], 1)
    # 加强裸露前胸与腹中央的软组织层次，保留原有 X/Z 轮廓和手肢顶点。
    for i, j in mapping.items():
        if i >= torso_end:
            break
        p = body.points[j]
        if p.y > -.13 or abs(p.x) > .44 or p.z > 1.228:
            continue
        x = abs(p.x)
        mid = base.smoothstep((.44-x)/.13) * base.smoothstep((-.13-p.y)/.18)
        pectoral = .043 * base.bell(x, .212, .126) * base.bell(p.z, 1.087, .095)
        separation = .018 * base.bell(x, .177, .154) * base.bell(p.z, .986-.11*x, .034)
        navel = .015 * base.bell(x, 0, .037) * base.bell(p.z, .792, .027)
        apron = .013 * base.bell(x, .085, .148) * base.bell(p.z, .758, .044)
        p.y += mid * (separation + navel - pectoral - apron)
    skin = mesh_object("WAL_Body_Hands", body, body_col, clay)
    old_ids = old.data.attributes["wal_nail_id"].data
    nail_ids = skin.data.attributes.new(name="wal_nail_id", type="INT", domain="FACE")
    for dst, src in enumerate(kept):
        nail_ids.data[dst].value = old_ids[src].value
    for name in ("hand_+1", "hand_-1"):
        skin.vertex_groups.new(name=name).add([mapping[i] for i in original.zones[name]],
                                              1.0, "REPLACE")
    skin["CC0 source"] = source
    skin["Wrist construction"] = old["Wrist construction"]
    skin["Nails"] = old["Nails"]

    head = base.Surface()
    rim = head.ring([original.points[i] for i in seam])
    neck_cap(head, rim, 2.4)
    rows = list(interpolate(base.HEAD, 3))[1:]
    previous = rim
    for row in rows:
        current = head.ring([head_point(row, j) for j in range(96)])
        if len(previous) != len(current):
            for j, a in enumerate(previous):
                b = previous[(j+1) % 48]
                c, d, e = [current[(2*j+k) % 96] for k in range(3)]
                head.faces.extend(((a, b, e, d), (a, d, c)))
        else:
            head.bridge(previous, current)
        previous = current
    head.cap(previous, lift=.009)
    skull = mesh_object("WAL_Head_Sculpt", head, head_col, clay)
    skull["Neck seam"] = "Matching 48-vertex rim with separate recessed caps"
    original.zones["head"] = list(range(len(original.points), len(original.points) + len(head.points)))
    for i, j in mapping.items():
        original.points[i] = body.points[j]
    for i in removed:
        original.points[i] = Vector((0,0,1.5))
    original.points.extend(head.points)
    records, error = base.measure(original, shoulders, belly, crotch, chin, chest, hands, feet)
    records = [row.replace("M2A_MEASURE", "WAL_V2_MEASURE") for row in records]
    print("\n".join(records), flush=True)
    bpy.context.scene["WAL_V2_MEASURE"] = "\n".join(records)
    if error >= 2:
        raise RuntimeError("V2 比例超出 2%")
    bpy.data.objects.remove(old, do_unlink=True)
    return skin, skull


def head_point(row, j):
    z = row[0]
    x, y, actual_z = base.torso_point(row, j / 2)
    a = math.cos(TAU * j / 96)
    blend = base.smoothstep((z - 1.421) / .058) * max(0, a) ** .55
    x += (row[1] * math.sin(TAU * j / 96) - x) * blend * .87
    u = abs(x)
    g = base.bell
    space = u - .127
    eye_z = 1.651 + .13 * space
    socket = .105 * g(u, .127, .074) * g(actual_z, eye_z, .044)
    lid = .020 * g(u, .128, .067) * g(actual_z, eye_z + .022, .010)
    brow_z = 1.686 + .23 * (u - .12)
    brow = .080 * g(u, .126, .106) * g(actual_z, brow_z, .023)
    cheek = .052 * g(u, .202, .073) * g(actual_z, 1.525, .073)
    fold_z = 1.511 - .37 * (u - .096)
    fold = .017 * g(u, .167, .094) * g(actual_z, fold_z, .009)
    mouth_z = 1.429 + .26 * u - .69 * u*u
    mouth = (.032 * g(actual_z, mouth_z, .010)
             - .022 * g(actual_z, mouth_z - .022, .014)) * g(u, .096, .123)
    nose = .076 * g(u, .049, .062) * g(actual_z, 1.590, .029)
    nostril = .042 * g(u, .059, .020) * g(actual_z, 1.578 + .15*u, .010)
    bridge = .032 * g(u, 0, .049) * g(actual_z, 1.635, .072)
    crease = (.016 * g(actual_z, 1.720 + .22*u, .009)
              + .009 * g(actual_z, 1.754 + .13*u, .008)) * g(u, .078, .092)
    y += blend * (socket + nostril + mouth + fold + crease - lid - brow - cheek - nose - bridge)
    return x, y, actual_z


def trees(obj):
    mesh = obj.data
    mesh.calc_loop_triangles()
    points = [v.co.copy() for v in mesh.vertices]
    triangles = [tuple(t.vertices) for t in mesh.loop_triangles]
    return points, triangles, BVHTree.FromPolygons(points, triangles, all_triangles=True)


def head_details(skull, col, clay):
    tree = trees(skull)[2]

    def face_y(x, z):
        hit, *_ = tree.ray_cast(Vector((x, -1, z)), -FRONT)
        return hit.y if hit is not None else None

    def close_whisker(surface, rim, shift):
        center = sum((surface.points[i] for i in rim), Vector()) / len(rim)
        center.x += shift
        tip = surface.vertex(center)
        surface.faces.extend((a,b,tip) for a,b in zip(rim, rim[1:] + rim[:1]))

    for side, label in ((1, "L"), (-1, "R")):
        eye = base.Surface()
        for radius, depth in ((.12, .010), (.55, .009), (.86, .010), (1., .012),
                              (.98, .015), (.84, .025), (.60, .033), (.40, .039),
                              (.34, .043), (.21, .041), (.15, .047), (.07, .048)):
            points = []
            for j in range(24):
                a = TAU*j/24
                x = side * (.126 + .054*radius*math.cos(a))
                z = 1.649 + .13*(abs(x)-.127) + .025*radius*math.sin(a)
                points.append((x, face_y(x, z)-depth, z))
            ring = eye.ring(points)
            if radius == .12:
                eye.cap(ring)
            else:
                eye.bridge(previous, ring)
            previous = ring
        eye.cap(previous)
        mesh_object(f"WAL_Eye_{label}", eye, col, clay)

        # 每侧为整块封闭胡须雕塑，表面沟槽沿发束长轴从鼻下分开。
        whiskers = base.Surface()
        rows = ((.011, 1.537, .013, .017), (.035, 1.530, .032, .048),
                (.077, 1.520, .044, .072), (.125, 1.498, .050, .072),
                (.174, 1.473, .053, .066), (.210, 1.452, .040, .052),
                (.232, 1.430, .023, .033), (.249, 1.424, .013, .022),
                (.254, 1.421, .005, .012))
        for i, (u, cz, hz, depth) in enumerate(interpolate(rows, 2)):
            points = []
            for j in range(28):
                a = TAU*j/28
                s, c = math.sin(a), math.cos(a)
                drift = .004 * math.sin(9*u + 4*s) * math.sin(math.pi*(u-.011)/.263)
                z = cz + hz*s + drift
                x = side*u
                local_y = face_y(min(u,.190)*side, max(z,1.421))
                local_y -= .014 + .075 * base.smoothstep((u-.14)/.12)
                striation = .86 + .14 * math.cos(21*s + 2.5*u + 1.35*s*s)
                thickness = depth * (.45 + .45*c + max(0,c)**.64 * (.54*striation-.38))
                points.append((x, local_y - thickness, z))
            ring = whiskers.ring(points)
            if i:
                whiskers.bridge(previous, ring)
            else:
                close_whisker(whiskers, ring, -side*.003)
            previous = ring
        close_whisker(whiskers, previous, side*.003)
        mesh_object(f"WAL_Mustache_{label}", whiskers, col, clay)

        # 象牙根藏在须下的嘴角前沿。短锥沿纵向渐收，尖端微向内扣。
        tusk = base.Surface()
        profile = ((1.456, .151, -.481, .027, .023), (1.438, .152, -.496, .036, .029),
                   (1.413, .154, -.496, .037, .034), (1.367, .155, -.485, .033, .030),
                   (1.323, .151, -.471, .026, .024), (1.282, .143, -.450, .018, .016),
                   (1.249, .131, -.432, .009, .008), (1.236, .124, -.421, .003, .003))
        for i, (z, x, y, rx, ry) in enumerate(interpolate(profile[::-1], 2)):
            ring = tusk.ring([(side*(x+rx*math.sin(TAU*j/20)), y + ry*math.cos(TAU*j/20), z)
                              for j in range(20)])
            if i:
                tusk.bridge(previous, ring)
            else:
                tusk.cap(ring, lift=-.0015)
            previous = ring
        tusk.cap(previous, lift=.001)
        mesh_object(f"WAL_Tusk_{label}", tusk, col, clay)


def shell(sections, close_turn):
    """沿参数网格建立有厚度的闭合壳，首末圈或两端均由四边面封口。"""
    surface = base.Surface()
    rings = [surface.ring(row) for row in sections]
    if close_turn:
        for a, b in zip(rings, rings[1:] + rings[:1]):
            surface.bridge(a, b)
    else:
        for a, b in zip(rings, rings[1:]):
            surface.bridge(a, b)
        for rim in (rings[0], rings[-1]):
            m = len(rim)//2
            surface.faces.extend((rim[j], rim[j+1], rim[-j-2], rim[-j-1]) for j in range(m-1))
    return surface


def body_hit(tree, center, angle, limit):
    direction = Vector((math.sin(angle), -math.cos(angle), 0))
    hit, *_ = tree.ray_cast(Vector(center), direction, limit)
    if hit is None:
        raise RuntimeError(f"截面无交点 {center} {angle:.3f}")
    return hit, direction


def accessories(skin, fur_col, belt_col, wrist_col, clay):
    tree = trees(skin)[2]
    belt = []
    profile = ((-.049,.010), (-.051,.018), (-.047,.027), (-.036,.028), (-.030,.021),
               (-.022,.021), (.022,.021), (.030,.021), (.036,.028), (.047,.027),
               (.051,.018), (.049,.010), (.034,.009), (0,.009), (-.034,.009))
    for h, depth in profile:
        points = []
        for j in range(72):
            a = TAU*j/72
            side_fit = abs(math.sin(a))**12
            z = .632 - .019*math.cos(a) - .030*side_fit + (.86-.30*side_fit)*h
            p, direction = body_hit(tree, (0, .025, z), a, .55)
            points.append(p + (depth*(1-.60*side_fit) + .005)*direction)
        belt.append(points)
    belt_obj = mesh_object("WAL_Wide_Belt", shell(belt, True), belt_col, clay)
    belt_tree = trees(belt_obj)[2]
    def buckle_base(x, z):
        hit, *_ = belt_tree.ray_cast(Vector((x,-1,z)), -FRONT)
        return min(-.474, hit.y) if hit is not None else -.474

    # 扣牌和锚浮雕分别保留对象，便于后续独立 UV。
    plaque = base.Surface()
    for i, (scale, y) in enumerate(((.84,.008), (1.,.022), (1.,.031), (.89,.043),
                                     (.79,.044), (.72,.037), (.42,.035))):
        outline = [(.100*scale*base.signed_power(math.sin(TAU*j/32), .67),
                    .613+.057*scale*base.signed_power(math.cos(TAU*j/32), .73)) for j in range(32)]
        ring = plaque.ring([(x, buckle_base(x,z)-y, z) for x,z in outline])
        if i:
            plaque.bridge(previous, ring)
        else:
            plaque.cap(ring)
        previous = ring
    plaque.cap(previous)
    mesh_object("WAL_Buckle_Plate", plaque, belt_col, clay)
    anchor = base.Surface()
    outline = [(-.009,.039), (.009,.039), (.011,.023), (.036,.020), (.037,.009), (.011,.008),
               (.010,-.028), (.023,-.025), (.039,-.012), (.034,-.011), (.063,.002), (.060,-.023),
               (.054,-.020), (.040,-.035), (.023,-.044), (.000,-.051), (-.023,-.044),
               (-.040,-.035), (-.054,-.020), (-.060,-.023), (-.063,.002), (-.034,-.011),
               (-.039,-.012), (-.023,-.025), (-.010,-.028), (-.011,.008), (-.037,.009),
               (-.036,.020), (-.011,.022)]
    for i, (scale, y) in enumerate(((1.,.046), (1.,.057), (.95,.061))):
        ring = anchor.ring([(x*scale, buckle_base(x*scale,.617+z*scale)-y, .617+z*scale) for x,z in outline])
        if i:
            anchor.bridge(previous, ring)
        if i in (0, 2):
            cap = [Vector((anchor.points[j].x, anchor.points[j].z, 0)) for j in ring]
            for tri in tessellate_polygon([cap]):
                anchor.faces.append(tuple(ring[p] for p in tri))
        previous = ring
    emblem = mesh_object("WAL_Anchor_Relief", anchor, belt_col, clay)
    for face in emblem.data.polygons:
        if len(face.vertices) == 3:
            face.use_smooth = False

    for side, label in ((1,"L"), (-1,"R")):
        sections = []
        profile = ((-.047,.010), (-.049,.016), (-.045,.026), (-.035,.029), (-.026,.023),
                   (-.017,.020), (0,.020), (.017,.020), (.026,.023), (.035,.029),
                   (.045,.026), (.049,.017), (.047,.010), (.025,.008), (0,.008), (-.025,.008))
        for h, depth in profile:
            points = []
            for j in range(28):
                a = TAU*j/28
                z = .990 + h + .012*math.cos(a)
                cx = side * (.677 - .23*(z-.910))
                p, direction = body_hit(tree, (cx, .008+.21*(z-.910), z), a, .143)
                plate = .015*max(0.0, side*math.sin(a))**5 * max(0, 1-abs(h)/.047)
                points.append(p + (depth*.80+.004+plate*(depth > .015))*direction)
            sections.append(points)
        mesh_object(f"WAL_Bracer_{label}", shell(sections, True), wrist_col, clay)

    # 单侧跨肩，另一侧留出裸露铃形三角肌。几何沟槽沿错开排列的毛簇流动。
    mantle = []
    fur_outline = ((0.00, 1.297, 1.268), (.11, 1.346, 1.212), (.23, 1.382, 1.179),
                   (.42, 1.39, 1.167), (.58, 1.396, 1.169), (.75, 1.399, 1.180),
                   (.90, 1.379, 1.234), (1.0, 1.327, 1.250))
    shape = list(interpolate(fur_outline, 10))
    for t, high, low in shape:
        high = min(1.343, high)
        a = .40 + 3.57*t
        end = .27 + .73*math.sin(math.pi*t)**.46
        points = []
        for j in range(24):
            v = min(j, 23-j)/11
            lower_locks = (.5+.5*math.cos(TAU*(13*t+.19*v)))**1.7
            tuft = (.012 - .042*lower_locks) * end
            z = high + (low-high)*v + tuft * v**2
            p, direction = body_hit(tree, (0, .08, z), a, .84)
            flow = 12*t + .25*v + .12*math.sin(TAU*3*t)
            top = (.5 + .5*math.cos(TAU*flow))**1.9 * base.bell(v, .28, .20)
            middle = (.5 + .5*math.cos(TAU*(flow+.46)))**1.9 * base.bell(v, .59, .21)
            tips = lower_locks * base.bell(v, .89, .17)
            depth = .026 + end*.026
            if j < 12:
                depth += end * (.019 + math.sin(math.pi*v)**.56 *
                                (.017 + .062*top + .067*middle + .054*tips))
            points.append(p + (depth*(1-.60*side_fit) + .005)*direction)
        mantle.append(points)
    mesh_object("WAL_Fur_Asymmetric_Mantle", shell(mantle, False), fur_col, clay)

def audit(collections):
    records = []
    totals = Counter()
    for col in collections:
        stats = Counter()
        for obj in col.objects:
            points, tris, _ = trees(obj)
            edges = Counter(tuple(sorted(e)) for f in obj.data.polygons for e in f.edge_keys)
            sizes = Counter(len(f.vertices) for f in obj.data.polygons)
            nonmanifold = sum(edges.get(tuple(sorted(e.vertices)), 0) != 2 for e in obj.data.edges)
            # 测试三角面内部，排除相接边界（例如共边颈环）的浮点接触。
            inset = []
            for tri in tris:
                center = sum((points[i] for i in tri), Vector()) / 3
                inset.extend(points[i].lerp(center, .0004) for i in tri)
            surface = BVHTree.FromPolygons(inset, [(i, i+1, i+2) for i in range(0,len(inset),3)],
                                           all_triangles=True)
            self_pairs = [(a,b) for a,b in surface.overlap(surface) if a < b]
            for a, b in self_pairs[:3]:
                print("WAL_V2_SELF_SAMPLE", obj.name, a, b, tuple(round(v,4) for v in inset[3*a]))
            counts = Counter(tris=len(tris), faces=len(obj.data.polygons), quads=sizes[4],
                             nonmanifold=nonmanifold, self_pairs=len(self_pairs))
            stats.update(counts)
            records.append((obj.name, surface, inset))
            print(f"WAL_V2_PART {col.name}/{obj.name} " + " ".join(f"{k}={v}" for k,v in counts.items()))
        totals.update(stats)
        print(f"WAL_V2_COLLECTION {col.name} " + " ".join(f"{k}={v}" for k,v in stats.items()))

    cross = 0
    for (name_a, tree_a, points), (name_b, tree_b, _) in combinations(records, 2):
        pairs = tree_a.overlap(tree_b)
        if pairs:
            print(f"WAL_V2_CROSS {name_a}/{name_b} pairs={len(pairs)} "
                  f"samples={[tuple(round(v,4) for v in points[3*a]) for a,b in pairs[:4]]}")
            cross += len(pairs)
    nail_ids = bpy.data.objects["WAL_Body_Hands"].data.attributes["wal_nail_id"].data
    nails = len({i.value for i in nail_ids if i.value})
    print(f"WAL_V2_TOTAL tris={totals['tris']} faces={totals['faces']} quads={totals['quads']} "
          f"quad_pct={100*totals['quads']/totals['faces']:.2f}% nails={nails}")
    print(f"WAL_V2_AUDIT nonmanifold_edges={totals['nonmanifold']} "
          f"self_intersecting_triangle_pairs={totals['self_pairs']} "
          f"cross_object_triangle_pairs={cross}", flush=True)
    valid = 15000 <= totals["tris"] <= 35000 and totals["quads"] * 2 > totals["faces"]
    return valid and not (totals["nonmanifold"] or totals["self_pairs"] or cross) and nails == 10


def run(args):
    bpy.ops.wm.open_mainfile(filepath=str(args.characters / "M2a.blend"), load_ui=False)
    scene = bpy.context.scene
    scene.name = "CH01_WAL_Original_Port_Tavern_Clay"
    stage = bpy.data.collections.new("Studio")
    scene.collection.children.link(stage)
    front = scene.camera
    for obj in list(scene.objects):
        if obj.type == "LIGHT" or obj == front:
            for col in list(obj.users_collection):
                col.objects.unlink(obj)
            stage.objects.link(obj)
        elif obj.type == "CAMERA":
            bpy.data.objects.remove(obj, do_unlink=True)
    for col in list(scene.collection.children):
        if col != stage and not col.all_objects:
            bpy.data.collections.remove(col)
    cols = [bpy.data.collections.new(name) for name in NAMES]
    for col in cols:
        scene.collection.children.link(col)
    old = bpy.data.objects["WAL_M2a_Quad_Cage"]
    front.name = "CAM_WAL_V2_50mm"
    clay = old.data.materials[0]
    clay.name = "WAL_V2_Clay_0.5"
    skin, skull = make_skin(old, cols[0], cols[1], clay)
    head_details(skull, cols[1], clay)
    accessories(skin, *cols[2:], clay)
    if not audit(cols) and not args.preview:
        raise RuntimeError("V2 网格审计未通过，停止交付")
    folder = args.output_dir / "renders/wal_ref_v2"
    folder.mkdir(parents=True, exist_ok=True)
    scene.render.resolution_x, scene.render.resolution_y = 1600, 2000
    scene.render.resolution_percentage = 34 if args.preview else 100
    scene.cycles.samples = 12 if args.preview else 32
    model = [obj for col in cols for obj in col.objects]
    if not args.skip_render:
        for label, degrees in (("front",0), ("side",90), ("34",-35), ("back",180)):
            for obj in model:
                obj.rotation_euler.z = math.radians(degrees)
            scene.render.filepath = str(folder / f"CH01_WAL_v2_{label}.png")
            bpy.ops.render.render(write_still=True)
    for obj in model:
        obj.rotation_euler.z = 0
    for obj in bpy.context.selected_objects:
        obj.select_set(False)
    bpy.context.view_layer.objects.active = skin
    skin.select_set(True)
    scene.render.filepath = "//renders/wal_ref_v2/CH01_WAL_v2_front.png"
    bpy.context.preferences.filepaths.save_version = 0
    bpy.data.orphans_purge(do_recursive=True)
    if not args.preview:
        path = args.output_dir / "CH01_WAL_ref_v2.blend"
        bpy.ops.wm.save_as_mainfile(filepath=str(path), relative_remap=False)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--characters", type=Path, default=Path(__file__).resolve().parents[1])
    parser.add_argument("--output-dir", type=Path)
    parser.add_argument("--preview", action="store_true")
    parser.add_argument("--skip-render", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    args.characters = args.characters.resolve()
    args.output_dir = (args.output_dir or args.characters).resolve()
    run(args)
