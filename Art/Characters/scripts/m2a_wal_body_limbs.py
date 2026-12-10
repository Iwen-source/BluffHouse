"""用连续四边面构建 WAL M2a 灰模，保留 M1 的标准化灯位与机位。"""

import argparse
from collections import Counter
import math
from pathlib import Path
import sys

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
from m1_wal_blockout import TARGETS, interpolate


SOURCE = "Hand - Stylized "
STEM = "CH01_WAL"
RING = 48
WRIST = Vector((.677, .008, .910))
ELBOW = Vector((.631, .064, 1.105))
ACROMION = Vector((.546, .053, 1.278))


def bell(value, center, width):
    return math.exp(-((value - center) / width) ** 2)


def clamp(value):
    return min(1, max(0, value))


def smoothstep(value):
    value = clamp(value)
    return value * value * (3 - 2 * value)


def signed_power(value, power):
    return math.copysign(abs(value) ** power, value)


class Surface:
    def __init__(self):
        self.points = []
        self.faces = []
        self.nails = []
        self.zones = {}

    def vertex(self, point):
        self.points.append(Vector(point))
        return len(self.points) - 1

    def ring(self, points):
        return [self.vertex(p) for p in points]

    def bridge(self, a, b):
        if len(a) != len(b):
            raise ValueError(f"接环顶点数不匹配 {len(a)} / {len(b)}")
        for j in range(len(a)):
            k = (j + 1) % len(a)
            self.faces.append((a[j], a[k], b[k], b[j]))

    def cap(self, rim, lift=0, ground=False):
        """用与边环共点的四边格封顶，边界按四等份沿方格展开。"""
        n, extra = divmod(len(rim), 4)
        if extra:
            raise ValueError("四边格封顶要求环长能被四等分")
        grid = {}
        for i in range(n + 1):
            grid[i, 0] = rim[i]
            grid[n, i] = rim[n + i]
            grid[n - i, n] = rim[2 * n + i]
            grid[0, n - i] = rim[(3 * n + i) % len(rim)]
        p = self.points
        for j in range(1, n):
            v = j / n
            for i in range(1, n):
                u = i / n
                across = p[grid[i, 0]].lerp(p[grid[i, n]], v)
                along = p[grid[0, j]].lerp(p[grid[n, j]], u)
                corners = p[grid[0, 0]].lerp(p[grid[n, 0]], u).lerp(
                    p[grid[0, n]].lerp(p[grid[n, n]], u), v)
                point = across + along - corners
                point.z += lift * math.sin(math.pi * u) * math.sin(math.pi * v)
                if ground:
                    point.z = max(0, point.z)
                grid[i, j] = self.vertex(point)
        for j in range(n):
            for i in range(n):
                self.faces.append(tuple(grid[k] for k in ((i, j), (i+1, j), (i+1, j+1), (i, j+1))))


# Z、半宽、Y 轴心、前深、背深与截面方圆。肩区六道环单独定位肩袖开口。
LOWER = (
    (.472, .377, .039, .213, .200, 2.30), (.493, .409, .030, .240, .226, 2.34),
    (.519, .445, .018, .307, .244, 2.46), (.553, .466, -.007, .374, .259, 2.58),
    (.608, .481, -.027, .406, .277, 2.65), (.693, .480, -.038, .418, .300, 2.68),
    (.785, .496, -.031, .412, .326, 2.6), (.893, .5185, -.014, .386, .347, 2.56),
    (.984, .513, .008, .350, .346, 2.50), (1.073, .487, .038, .312, .339, 2.45),
)
SHOULDER = (
    (1.073, .487, .038, .312, .339, 2.45), (1.125, .482, .052, .303, .330, 2.42),
    (1.178, .474, .062, .288, .317, 2.40), (1.231, .459, .077, .269, .295, 2.36),
    (1.282, .444, .089, .248, .269, 2.30), (1.326, .391, .092, .226, .251, 2.24),
)
NECK = (
    (1.326, .391, .092, .226, .251, 2.24), (1.364, .324, .095, .240, .210, 2.23),
    (1.391, .265, .069, .252, .195, 2.30), (1.413, .247, .032, .287, .199, 2.45),
)
HEAD = (
    (1.413, .247, .032, .287, .199, 2.45), (1.450, .268, -.019, .350, .189, 3.0),
    (1.481, .282, -.065, .350, .220, 3.42), (1.520, .290, -.077, .339, .235, 3.72),
    (1.562, .284, -.074, .329, .232, 3.58), (1.626, .262, -.061, .255, .222, 2.75),
    (1.691, .231, -.045, .190, .183, 2.55), (1.751, .171, -.047, .143, .145, 2.35),
    (1.793, .099, -.049, .087, .092, 2.15), (1.811, .046, -.049, .046, .046, 2.0),
)


def torso_point(row, j):
    z, rx, cy, front, back, shape = row
    level = z
    back_distance = j - RING / 2
    if abs(back_distance) < 6:
        back_distance = 6 * signed_power(back_distance / 6, 1.55)
    angle = math.pi + math.tau * back_distance / RING
    sin, cos = math.sin(angle), math.cos(angle)
    x = rx * signed_power(sin, 2 / shape)
    y = cy - (front if cos >= 0 else back) * signed_power(cos, 2 / shape)
    ax = abs(x)
    if cos > 0:
        # 胸肌起伏、前腹悬垂与腹底接骨盆的折面。
        y -= .077 * bell(ax, .220, .114) * bell(z, 1.114, .094) * cos
        chin = bell(z, 1.418, .041) * cos ** 4
        z -= .086 * chin
    else:
        # 两侧肩胛向后隆起，中央保留纵向脊柱沟。
        spine = .054 * bell(ax, 0, .065) * bell(z, 1.067, .279)
        scapula = .087 * bell(ax, .230 + .31 * (z - 1.19), .102) * bell(z, 1.214, .132)
        erectors = .023 * bell(ax, .103, .055) * bell(z, .917, .182)
        trapezius = .041 * bell(ax, .143 + .88 * (1.405-z), .140) * bell(z, 1.339, .082)
        y += (scapula + erectors + trapezius - spine) * (-cos) ** .60
    z += .051 * bell(z, .523, .098) * abs(sin) ** 1.25
    # 褶皱沿颈侧上斜并在接近背中线前渐隐，后颈保留连续的斜方肌曲面。
    side_angle = math.acos(cos)
    neck_side = bell(side_angle, 1.38, .48)
    z += .18 * (side_angle-1.38) * neck_side * bell(level, 1.368, .045)
    upper_fold = .030 * bell(level, 1.376, .013) - .025 * bell(level, 1.393, .013)
    lower_fold = .031 * bell(level, 1.344, .015) - .028 * bell(level, 1.360, .012)
    neck_folds = (upper_fold + lower_fold) * neck_side
    # 每侧两处厚皮隆起，沿颈侧和后斜方肌错开。
    offset = .005 * sin
    nodules = (.036 * bell(side_angle, 1.15, .187) * bell(level, 1.414+offset, .018)
               + .052 * bell(side_angle, 2.09, .208) * bell(level, 1.347-offset, .026))
    # 腋前缘的两道厚皮沟沿胸侧向下斜，起止收进周围软组织。
    underarm = bell(side_angle, .96, .30)
    z += .155 * (side_angle-.96) * underarm * bell(level, 1.151, .079)
    crease_a = bell(level, 1.124, .031)
    crease_b = bell(level, 1.186, .034)
    lip = bell(level, 1.151, .026)
    axillary_folds = underarm * (.024 * lip - .035 * crease_a - .022 * crease_b)
    displace = neck_folds + nodules + axillary_folds
    return x + sin * displace, y - cos * displace, z


def make_torso(surface):
    controls = LOWER + SHOULDER[1:] + NECK[1:] + HEAD[1:]
    fine = list(interpolate(controls, 6))
    shoulder_in = (len(LOWER) - 1) * 6
    neck_in = shoulder_in + (len(SHOULDER) - 1) * 6
    head_in = neck_in + (len(NECK) - 1) * 6
    lower = fine[:shoulder_in+1:2]
    shoulder_start = len(lower) - 1
    rows = lower + fine[shoulder_in+6:neck_in+1:6] + fine[neck_in+1:head_in+1] + fine[head_in+3::3]
    # 肩穴区使用规则长方形网格的边界，行列方向直接接续三角肌走线。
    shoulder_end = shoulder_start + len(SHOULDER) - 1
    centers = (RING // 4, 3 * RING // 4)
    slot_half_width = 3
    loops = []
    for i, row in enumerate(rows):
        active = shoulder_start < i < shoulder_end
        loops.append([
            None if active and any(abs(j - center) < slot_half_width for center in centers)
            else surface.vertex(torso_point(row, j)) for j in range(RING)
        ])

    for i, (bottom, top) in enumerate(zip(loops, loops[1:])):
        for j in range(RING):
            if shoulder_start <= i < shoulder_end and any(
                center - slot_half_width <= j < center + slot_half_width for center in centers
            ):
                continue
            k = (j + 1) % RING
            surface.faces.append((bottom[j], bottom[k], top[k], top[j]))
    surface.cap(loops[-1], lift=.009)

    slots = {}
    for side, c in zip((1, -1), centers):
        lo, hi = c - slot_half_width, c + slot_half_width
        a, b = shoulder_start, shoulder_end
        indices = [(a, j) for j in range(lo, hi)] + [(i, hi) for i in range(a, b)]
        indices += [(b, j) for j in range(hi, lo, -1)] + [(i, lo) for i in range(b, a, -1)]
        angles = [math.atan2(side * (j - c) / slot_half_width, (i - (a + b)/2) / ((b-a)/2))
                  for i, j in indices]
        slots[side] = ([loops[i][j] for i, j in indices], angles)

    belly = loops[next(i for i, row in enumerate(rows) if row[0] == .519)][0]
    chin = loops[next(i for i, row in enumerate(rows) if row[0] == 1.413)][0]
    head_start = next(i for i, row in enumerate(rows) if row[0] == 1.413)
    head = [v for ring in loops[head_start:] for v in ring]
    chest = [v for row, ring in zip(rows, loops) if .58 <= row[0] <= 1.07 for v in ring]
    surface.zones["head"] = head
    return loops[0], slots, belly, chin, chest


LEG = (
    (.422, .236, .028, .181, .167, 2.20), (.390, .247, .020, .177, .168, 2.20),
    (.347, .255, .004, .167, .163, 2.16), (.315, .264, -.011, .158, .152, 2.18),
    (.286, .269, -.018, .151, .144, 2.20), (.257, .275, -.012, .148, .144, 2.20),
    (.226, .280, -.001, .145, .143, 2.20), (.192, .281, .002, .134, .133, 2.21),
    (.155, .284, -.003, .119, .115, 2.22), (.125, .289, -.012, .111, .110, 2.22),
    (.099, .292, -.039, .138, .136, 2.46), (.077, .293, -.053, .159, .166, 2.60),
    (.053, .295, -.066, .171, .191, 2.80), (.028, .295, -.066, .168, .187, 2.82),
    (.006, .295, -.066, .157, .175, 2.75),
)


def make_legs(surface, waist):
    start, end = surface.points[waist[0]], surface.points[waist[RING // 2]]
    bridge = [waist[0]]
    for k in range(1, 8):
        t = k / 8
        v = start.lerp(end, t)
        v.z = .472 - .035 * math.sin(math.pi * t)
        bridge.append(surface.vertex(v))
    bridge.append(waist[RING // 2])
    rings = {
        1: waist[:RING//2] + list(reversed(bridge[1:])),
        -1: [waist[0], *reversed(waist[RING//2+1:]), *reversed(bridge[1:])],
    }
    feet = {}
    for side, start_ring in rings.items():
        prior = start_ring
        deltas = [surface.points[i] - Vector((side * .211, .031, 0)) for i in prior]
        angles = [math.atan2(side * delta.x / .192, -delta.y / .181) for delta in deltas]
        angles = [angle % math.tau for angle in angles]
        # 将胯环点与脚掌轴向对齐，并令足底在跟部与前掌同时接地。
        front_i = min(range(len(angles)), key=lambda i: abs(math.remainder(angles[i], math.tau)))
        prior = prior[front_i:] + prior[:front_i]
        angles = angles[front_i:] + angles[:front_i]
        phase = angles[0]
        angles = [((angle - phase) % math.tau) * .39 + (math.tau * i / len(angles)) * .61
                  for i, angle in enumerate(angles)]
        section = []
        for z, cx, cy, rx, ry, shape in reversed(list(interpolate(tuple(reversed(LEG)), 2))):
            points = []
            for a in angles:
                sin, cos = math.sin(a), math.cos(a)
                heel_taper = 1 - (.27 * max(0, -cos) if z <= .097 else 0)
                x = side * (cx + rx * heel_taper * signed_power(sin, 2 / shape))
                knee = .021 * bell(z, .294, .047) * max(0, cos) ** 5
                y = cy - ry * signed_power(cos, 2/shape) - knee
                arch = .029 * max(0, -sin) ** 4 * bell(cos, -.15, .47) * bell(z, .006, .053)
                level = z + arch
                if z <= .00601:
                    level = arch
                    if arch < .0002:
                        level = 0
                points.append((x, y, level))
            ring = surface.ring(points)
            surface.bridge(prior, ring)
            prior = ring
            if z <= .095:
                section.extend(ring)
        surface.cap(prior, ground=True)
        feet[side] = section
    return bridge[4], feet


def load_hand(path):
    with bpy.data.libraries.load(str(path), link=False) as (catalog, selected):
        if SOURCE not in catalog.objects:
            raise ValueError(f"CC0 资产中未找到 {SOURCE!r}")
        selected.objects = [SOURCE]
    source, = selected.objects
    mesh = source.data
    source.vertex_groups.clear()
    source.modifiers.clear()
    source.animation_data_clear()
    mesh.animation_data_clear()
    points = [v.co.copy() for v in mesh.vertices]
    faces = [tuple(f.vertices) for f in mesh.polygons if len(f.vertices) == 4]
    triangles = len(mesh.polygons) - len(faces)
    print(f"M2A_SOURCE object={source.name!r} faces={len(mesh.polygons)} quads={len(faces)} "
          f"wrist_cap_triangles={triangles} license=CC0-1.0", flush=True)
    if (len(faces), triangles) != (858, 22):
        raise ValueError("手部拓扑与批准的 Stylized 资产不符")
    bpy.data.objects.remove(source)
    bpy.data.meshes.remove(mesh)
    return points, faces


def perimeter(faces):
    counts = Counter(tuple(sorted((a, b))) for face in faces for a, b in zip(face, (*face[1:], face[0])))
    return [edge for edge, count in counts.items() if count == 1]


def ordered_perimeter(faces):
    adjacent = {}
    for a, b in perimeter(faces):
        adjacent.setdefault(a, []).append(b)
        adjacent.setdefault(b, []).append(a)
    if any(len(neighbours) != 2 for neighbours in adjacent.values()):
        raise ValueError("边界不是单一闭合环")
    first = min(adjacent)
    rim = [first, adjacent[first][0]]
    while True:
        following = next(i for i in adjacent[rim[-1]] if i != rim[-2])
        if following == first:
            break
        if following in rim:
            raise ValueError("边界有重复顶点")
        rim.append(following)
    if len(rim) != len(adjacent):
        raise ValueError("边界包含多个环")
    return rim


NAIL_TARGETS = (
    ("thumb", .076, -.140), ("index", .040, -.211), ("middle", .012, -.222),
    ("ring", -.016, -.215), ("little", -.041, -.188),
)


def nail_regions(points, faces):
    incidence = {i: [] for i in range(len(points))}
    normals = []
    for j, face in enumerate(faces):
        a, b, c, _ = (points[i] for i in face)
        normals.append((b-a).cross(c-a).normalized())
        for i in face:
            incidence[i].append(j)
    regions = []
    for name, x, z in NAIL_TARGETS:
        matches = [i for i, zone in incidence.items() if len(zone) == 4
                   and all(normals[j].y < -.38 for j in zone)]
        center = min(matches, key=lambda i: ((points[i].x - x) * 1.5) ** 2 + (points[i].z - z) ** 2)
        group = incidence[center]
        if any(j in old_face for _, old_face in regions for j in group):
            raise ValueError("指甲区重叠")
        regions.append((name, group))
    return regions


def wrist_section(z, angle, side=1):
    dz = z - WRIST.z
    rx = .068 + .14 * dz + 3.5 * dz * dz
    ry = .056 + .23 * dz + 2.7 * dz * dz
    return Vector((side * (WRIST.x - .046 * dz + rx * math.cos(angle)),
                   WRIST.y + .142 * dz + ry * math.sin(angle), z))


def hand_points(raw, rim, faces):
    center = sum((raw[i] for i in rim), Vector()) / len(rim)
    points = []
    distal = min((i for i, p in enumerate(raw) if abs(p.x-.012) < .013), key=lambda i: raw[i].z)
    for p in raw:
        t = clamp((center.z - p.z) / (center.z - raw[distal].z))
        dx = p.x - center.x
        palm = bell(t, .34, .20)
        # 大小鱼际朝掌侧增厚，掌骨脊朝手背隆起，指腹保留源网格的分叉。
        thenar = .041 * bell(p.x, .034, .022) * bell(t, .326, .146)
        hypothenar = .035 * bell(p.x, -.031, .018) * bell(t, .393, .17)
        fade = 1 - .61 * smoothstep((t - .445) / .176)
        dorsal = .022 * bell(t, .433, .24) * fade * sum(bell(p.x, x, .0088) for x in (-.033, -.014, .009, .032))
        tip_curl = .076 * clamp((t-.54)/.46) ** 2
        mid_curl = .031 * smoothstep((t-.64)/.34) * (1 - clamp((t-.88)/.12))
        bend = tip_curl + mid_curl + .018 * t
        x = -dx * (2.16 + .33 * palm + .22 * (1 - t)) + .055 * t
        y = (p.y - center.y) * (2.72 + .21 * palm) + bend
        y += (thenar + hypothenar) * smoothstep((p.y - .001)/.024)
        y -= dorsal * smoothstep((.008 - p.y)/.022)
        # 轻微旋前，正面与四分之三角度都能观察到指甲与五指。
        theta = math.radians(13)
        xx = x * math.cos(theta) - y * math.sin(theta)
        yy = x * math.sin(theta) + y * math.cos(theta)
        forward = t + .195 * t * (1 - t)
        points.append(Vector((xx, yy, -forward)))
    avg = sum((points[i] for i in rim), Vector()) / len(rim)
    for p in points:
        p.x -= avg.x
        p.y -= avg.y
    middle = points[distal]
    reach = math.sqrt(.418 ** 2 - middle.x ** 2 - middle.y ** 2) / abs(middle.z - avg.z)
    for p in points:
        p.z = (p.z - avg.z) * reach
        p += WRIST

    # 腕口与邻近掌根都趋近同一个椭圆面，抹平 CC0 基底原有的袖口扩边。
    rim_ids = set(rim)
    for i, point in enumerate(points):
        depth = WRIST.z - point.z
        if i not in rim_ids and depth >= .087:
            continue
        z = WRIST.z if i in rim_ids else point.z
        dz = z - WRIST.z
        angle = math.atan2((point.y-WRIST.y-.142*dz)/.056,
                           (point.x-WRIST.x+.046*dz)/.068)
        guide = wrist_section(z, angle)
        points[i] = guide.lerp(point, smoothstep((depth-.018)/.069))

    # 仅缓和手背四指根部的 Y 向起伏，保留分叉、关节轮廓与指甲区域。
    adjacency = [set() for _ in points]
    for face in faces:
        for a, b in zip(face, (*face[1:], face[0])):
            adjacency[a].add(b)
            adjacency[b].add(a)
    for _ in range(3):
        relaxed = {}
        for i, (p, source) in enumerate(zip(points, raw)):
            if source.y < -.007 and -.159 < source.z < -.105 and -.048 < source.x < .046:
                weight = .48 * bell(source.z, -.132, .021) * smoothstep((-.007-source.y)/.010)
                mean = sum(points[j].y for j in adjacency[i]) / len(adjacency[i])
                relaxed[i] = p.y + weight * (mean-p.y)
        for i, y in relaxed.items():
            points[i].y = y
    return points, distal


def add_hands(surface, raw, source_faces):
    # 越过原件从封盖伸出的扁平唇边，取第一道完整侧壁环作为腕口。
    cuff_cut = -.006
    original_quads = len(source_faces)
    source_faces = [face for face in source_faces if max(raw[i].z for i in face) < cuff_cut]
    rim = ordered_perimeter(source_faces)
    if len(rim) != 22:
        raise ValueError("腕口应由 22 个顶点组成")
    print(f"M2A_WRIST removed_source_cuff_quads={original_quads-len(source_faces)} "
          f"cuff_vertices={len(rim)} bridge_rings_per_side=3", flush=True)
    points, distal = hand_points(raw, rim, source_faces)
    regions = nail_regions(raw, source_faces)
    instanced = {}
    removed = {j for _, ids in regions for j in ids}
    used = {i for face in source_faces for i in face}
    for side in (1, -1):
        mapping = {i: surface.vertex((side * points[i].x, points[i].y, points[i].z)) for i in sorted(used)}
        for j, face in enumerate(source_faces):
            if j not in removed:
                surface.faces.append(tuple(mapping[i] for i in face))

        for name, region in regions:
            patch = [tuple(mapping[i] for i in source_faces[j]) for j in region]
            edge = ordered_perimeter(patch)
            all_ids = sorted({i for face in patch for i in face})
            center = sum((surface.points[i] for i in edge), Vector()) / len(edge)
            depth = .0083 if name == "thumb" else .0074
            outward = Vector((side * -.16, -1, -.06)).normalized()
            if name == "thumb":
                outward = Vector((side * -.55, -.83, -.10)).normalized()
            # 实体甲缘由原表面边环连续长出，斜边、盖面与皮肤共享顶点。
            skirt = surface.ring(center.lerp(surface.points[i], .94) + outward * (depth * .30) for i in edge)
            tip = {}
            for i in all_ids:
                point = center.lerp(surface.points[i], .79) + outward * (depth if i in edge else depth * 1.39)
                if i in edge:
                    tip[i] = surface.vertex(point)
                else:
                    surface.points[i] = point
                    tip[i] = i
            first_face = len(surface.faces)
            surface.bridge(edge, skirt)
            surface.bridge(skirt, [tip[i] for i in edge])
            surface.faces.extend(tuple(tip[i] for i in face) for face in patch)
            surface.nails.append((side, name, depth, first_face, len(surface.faces)))
        instanced[side] = ([mapping[i] for i in rim], mapping[distal])
        surface.zones[f"hand_{side:+d}"] = list(mapping.values())
    return instanced


ARM = (
    # 中心 X、Y、Z，横向半径、前后半径、截面绕 Y 转角。
    (.515, .062, 1.204, .133, .148, 48), (.548, .065, 1.180, .140, .151, 56),
    (.573, .065, 1.174, .1125, .145, 65), (.608, .064, 1.140, .110, .132, 78),
    (.623, .064, 1.121, .115, .125, 86), (.631, .064, 1.105, .111, .121, 90),
    (.638, .061, 1.087, .111, .119, 90), (.649, .050, 1.061, .115, .119, 90),
    (.658, .039, 1.031, .117, .112, 90), (.667, .026, 1.001, .111, .100, 90),
    (.675, .016, .977, .095, .086, 90), (.677, .011, .949, .081, .071, 90),
)


def make_arms(surface, slots, hands):
    shoulders = []
    for side in (1, -1):
        prior, angles = slots[side]
        rim, _ = hands[side]
        ring_angles = {i: math.atan2((surface.points[i].y-WRIST.y)/.056,
                                    (side*surface.points[i].x-WRIST.x)/.068) for i in rim}
        fit = min((seq[j:] + seq[:j] for seq in (rim, list(reversed(rim))) for j in range(len(rim))),
                  key=lambda order: sum(math.remainder(a - ring_angles[i], math.tau) ** 2
                                        for a, i in zip(angles, order)))
        for k, (cx, cy, cz, rx, ry, tilt) in enumerate(ARM):
            tilt = math.radians(tilt)
            release = smoothstep((k-5)/6)
            points = []
            for a, i in zip(angles, fit):
                alpha = a + release * math.remainder(ring_angles[i] - a, math.tau)
                c, s = math.cos(alpha), math.sin(alpha)
                radial = rx * c
                # 腋下斜沟沿三角肌内缘收尾。
                axilla = .021 * bell(c, -.61, .37) * bell(s, -.75, .46) * bell(k, 1.63, 1.46)
                elbow = .013 * bell(k, 5.1, 1.3) * max(0, s) ** 5
                radial_x = radial * math.sin(tilt)
                if k < 4 and c < 0:
                    medial = (.491, .501, .512, .522)[k]
                    radial_x = (cx - medial) * c
                point = Vector((side * (cx + radial_x), cy + ry * s + elbow + axilla,
                                cz + radial * math.cos(tilt)))
                align = smoothstep((k - 8) / 3)
                points.append(point.lerp(wrist_section(cz, alpha, side), align))
            ring = surface.ring(points)
            surface.bridge(prior, ring)
            prior = ring
            if k <= 2:
                shoulders.extend(i for i in ring if surface.points[i].z >= 1.22)
        # 腕口和前臂末圈使用同一角序与半径曲线，中间均匀排布三道桥接环。
        for t in (.25, .50, .75):
            z = (1-t) * ARM[-1][2] + t * WRIST.z
            ring = surface.ring(wrist_section(z, ring_angles[i], side) for i in fit)
            surface.bridge(prior, ring)
            prior = ring
        surface.bridge(prior, fit)
    return shoulders


def soften_shoulder_joins(surface):
    links = [set() for _ in surface.points]
    for face in surface.faces:
        for a, b in zip(face, (*face[1:], face[0])):
            links[a].add(b)
            links[b].add(a)
    weights = {}
    for i, p in enumerate(surface.points):
        ax = abs(p.x)
        if .355 < ax < .72 and 1.08 < p.z < 1.38:
            front_fold = bell(p.z, 1.152, .070) * bell(p.y, -.141, .112)
            join = .49 * bell(ax, .495, .103) * bell(p.z, 1.243, .111) * (1 - .70 * front_fold)
            cap = .37 * bell(ax, .629, .076) * bell(p.z, 1.258, .071)
            weights[i] = max(join, cap)
    for _ in range(3):
        updated = {}
        for i, weight in weights.items():
            center = sum((surface.points[j] for j in links[i]), Vector()) / len(links[i])
            updated[i] = surface.points[i].lerp(center, weight)
        for i, point in updated.items():
            surface.points[i] = point


def measure(surface, shoulders, belly, crotch, chin, chest, hands, feet):
    p = surface.points
    ground, crown = min(v.z for v in p), max(v.z for v in p)

    def span(indices, axis):
        coords = [p[i][axis] for i in indices]
        return max(coords) - min(coords)

    paired = {}
    for side, (rim, distal) in hands.items():
        wrist = sum((p[i] for i in rim), Vector()) / len(rim)
        midtip = p[distal]
        elbow = Vector((side * ELBOW.x, ELBOW.y, ELBOW.z))
        shoulder = Vector((side * ACROMION.x, ACROMION.y, ACROMION.z))
        hand = (midtip - wrist).length
        arm = (shoulder - elbow).length + (elbow - wrist).length + hand
        paired[side] = (arm, hand, span(feet[side], 1))
    values = [crown-ground, crown-p[chin].z, span(surface.zones["head"], 0), span(shoulders, 0),
              span(chest, 0), p[belly].z-ground, p[crotch].z-ground]
    rows = []
    max_error = 0
    for i, (key, _, target) in enumerate(TARGETS):
        both = tuple(paired[side][i-7] for side in (1, -1)) if i >= 7 else ()
        actual = max(both, key=lambda x: abs(x-target)) if both else values[i]
        error = abs(actual-target) / target * 100
        max_error = max(error, max_error)
        bilateral = "".join(f" {side}={m:.6f}m {side}_error={abs(m-target)/target*100:.3f}%"
                            for side, m in zip(("L", "R"), both))
        rows.append(f"M2A_MEASURE {key} actual={actual:.6f}m target={target:.6f}m "
                    f"error={error:.3f}%{bilateral}")
    print("\n".join(rows), flush=True)
    return rows, max_error


def build_object(surface, scene, material):
    mesh = bpy.data.meshes.new("WAL_M2a_Quad_Cage")
    mesh.from_pydata(surface.points, [], surface.faces)
    if mesh.validate():
        raise RuntimeError("四边面笼需要网格修复")
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    obj = bpy.data.objects.new("WAL_M2a_Quad_Cage", mesh)
    scene.collection.objects.link(obj)
    # 抑制工作笼在轮廓光下的低模明暗交界伪影，保持网格面数与灯位。
    obj.cycles.shadow_terminator_offset = .23
    obj.cycles.shadow_terminator_geometry_offset = .65
    mesh.materials.append(material)
    for polygon in mesh.polygons:
        polygon.use_smooth = True
    for name, indices in surface.zones.items():
        obj.vertex_groups.new(name=name).add(indices, 1.0, "REPLACE")
    nail_id = mesh.attributes.new(name="wal_nail_id", type="INT", domain="FACE")
    for j, (_, _, _, start, stop) in enumerate(surface.nails, start=1):
        for i in range(start, stop):
            nail_id.data[i].value = j
    obj["CC0 source"] = "Blender Studio Human Base Meshes Bundle v1.4.1 / " + SOURCE
    obj["Wrist construction"] = "22 vertices per cuff, shared section and three quad bridge rings per side"
    obj["Nails"] = "10 curved raised solid plates, watertight rim, face attribute wal_nail_id"
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    return obj


def audit(obj, surface):
    mesh = obj.data
    last = Counter(len(f.vertices) for f in mesh.polygons)
    mesh.calc_loop_triangles()
    tris = [tuple(t.vertices) for t in mesh.loop_triangles]
    edges = Counter(edge for f in mesh.polygons for edge in (tuple(sorted(e)) for e in f.edge_keys))
    nonmanifold = sum(n != 2 for n in edges.values())
    tree = BVHTree.FromPolygons([v.co for v in mesh.vertices], tris, all_triangles=True)
    tri_sets = [set(t) for t in tris]
    overlaps = [(a, b) for a, b in tree.overlap(tree) if a < b and not tri_sets[a].intersection(tri_sets[b])]
    volume = len(mesh.vertices) - len(edges) + len(mesh.polygons)
    print(f"M2A_TOPOLOGY vertices={len(mesh.vertices)} faces={len(mesh.polygons)} tris={len(tris)} "
          f"quads={last[4]} quad_pct={last[4]/len(mesh.polygons)*100:.2f}%", flush=True)
    print(f"M2A_AUDIT nonmanifold_edges={nonmanifold} self_intersecting_triangle_pairs={len(overlaps)} "
          f"nails={len(surface.nails)} euler={volume}", flush=True)
    if overlaps:
        for a, b in overlaps[:24]:
            center = sum((mesh.vertices[i].co for i in (*tris[a], *tris[b])), Vector()) / 6
            print(f"M2A_INTERSECTION tris={a},{b} at={tuple(round(x,5) for x in center)}", flush=True)
    ok = 12000 <= len(tris) <= 16000 and len(last) == 1 and nonmanifold == 0 and not overlaps
    return ok


def render_views(scene, obj, folder):
    folder.mkdir(parents=True, exist_ok=True)
    sculpt_camera = scene.camera
    for label, degrees in (("front", 0), ("side", 90), ("34", 35), ("back", 180)):
        obj.rotation_euler.z = math.radians(degrees)
        scene.render.filepath = str(folder / f"{STEM}_clay_{label}.png")
        bpy.ops.render.render(write_still=True)
    obj.rotation_euler.z = 0
    close = bpy.data.objects.new("CAM_WAL_M2a_Hand_85mm", bpy.data.cameras.new("CAM_WAL_M2a_Hand_85mm"))
    scene.collection.objects.link(close)
    close.data.lens = 85
    close.data.sensor_fit = "VERTICAL"
    close.data.sensor_height = 36
    close.location = (1.14, -1.31, .87)
    target = Vector((.680, .050, .714))
    close.rotation_euler = (target - close.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = close
    scene.render.resolution_x = scene.render.resolution_y = 2048
    scene.render.filepath = str(folder / f"{STEM}_clay_hand_closeup.png")
    bpy.ops.render.render(write_still=True)
    scene.camera = sculpt_camera
    scene.render.resolution_x, scene.render.resolution_y = 1600, 2000


def run(args):
    if not bpy.app.background:
        raise RuntimeError("请用 Blender 后台模式执行 M2a")
    m1 = args.characters / "M1.blend"
    m2a = args.output / "M2a.blend"
    if m1.resolve() == m2a.resolve():
        raise RuntimeError("禁止覆盖 M1")
    bpy.ops.wm.open_mainfile(filepath=str(m1), load_ui=False)
    scene = bpy.context.scene
    scene.name = "WAL_M2a_Clay_Body_Limbs"
    previous = bpy.data.objects["WAL_M1_Sculpt"]
    material = previous.data.materials[0]
    material.name = "WAL_M2a_Clay_0.5"
    high_mesh = previous.data
    bpy.data.objects.remove(previous, do_unlink=True)
    bpy.data.meshes.remove(high_mesh)
    scene.pop("M1_MEASURE", None)
    source = (args.characters / "_thirdparty" / "blender_human_base_meshes" /
              "human-base-meshes-bundle-v1.4.1" / "human_base_meshes_bundle.blend")
    points, source_faces = load_hand(source)
    surface = Surface()
    waist, shoulder_ports, belly, chin, chest = make_torso(surface)
    crotch, feet = make_legs(surface, waist)
    hands = add_hands(surface, points, source_faces)
    shoulders = make_arms(surface, shoulder_ports, hands)
    soften_shoulder_joins(surface)
    obj = build_object(surface, scene, material)
    report, error = measure(surface, shoulders, belly, crotch, chin, chest, hands, feet)
    scene["M2A_MEASURE"] = "\n".join(report)
    ok = audit(obj, surface)
    if not ok or error >= 2:
        raise RuntimeError("M2a 比例或网格审计未通过")

    # 只保存阶段文件，M1 始终作为只读输入。
    args.output.mkdir(parents=True, exist_ok=True)
    scene.render.filepath = f"//renders/wal_m2a/{STEM}_clay_front.png"
    render_views(scene, obj, args.output / "renders" / "wal_m2a")
    scene.render.filepath = f"//renders/wal_m2a/{STEM}_clay_front.png"
    bpy.ops.wm.save_as_mainfile(filepath=str(m2a), relative_remap=False)


if __name__ == "__main__":
    tokens = sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--characters", type=Path, default=Path(__file__).resolve().parents[1])
    parser.add_argument("--output-dir", type=Path, dest="output")
    config = parser.parse_args(tokens)
    config.characters = config.characters.resolve()
    config.output = (config.output or config.characters).resolve()
    run(config)
