"""阶段 0 的角色识别、世界坐标测量与局部交叠检查。"""

from collections import Counter
from dataclasses import dataclass

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree


ROLE_CODES = dict(zip(("WAL", "HIP", "GRY", "RAV", "STG", "BDG", "LNX"),
                      (f"CH{i:02}" for i in range(1, 8))))
DEPTH = 0.001


def role_of(name):
    return next((role for code, role in ROLE_CODES.items()
                 if code in name.upper().split("_")), None)


def character_objects(objects):
    excluded = {"WAL_Studio", "WAL_TableView"}
    return [obj for obj in objects if obj.type in {"MESH", "ARMATURE"}
            and not any(c.name in excluded for c in obj.users_collection)]


def is_detachable(obj):
    return "_Tankard_" in obj.name and "_Hanger" not in obj.name


def evaluated(obj, depsgraph):
    return obj.evaluated_get(depsgraph)


def measure_points(obj, depsgraph, scale=1.0):
    result = evaluated(obj, depsgraph)
    mesh = result.to_mesh()
    try:
        return [(result.matrix_world @ vertex.co) * scale for vertex in mesh.vertices]
    finally:
        result.to_mesh_clear()


def bounds(points):
    return tuple(Vector(fn(p[i] for p in points) for i in range(3)) for fn in (min, max))


def explicit_head(objects):
    return [o for o in objects if o.type == "MESH" and any(
        part in o.name.lower() for part in ("head_sculpt", "beak", "tusk", "mustache"))]


def head_points(objects, depsgraph, all_points, low, high):
    named = explicit_head(objects)
    if named:
        return [point for obj in named for point in measure_points(obj, depsgraph)]
    height = high.z - low.z
    width = high.x - low.x
    return [point for point in all_points
            if point.z >= high.z - height * 0.25 and abs(point.x - (low.x + high.x)*0.5) < width*0.28]


@dataclass
class Surface:
    """体检用的世界坐标三角网格及可用的顶点语义。"""

    points: list
    triangles: list
    groups: dict

    @classmethod
    def read(cls, obj, depsgraph, scale):
        result = evaluated(obj, depsgraph)
        mesh = result.to_mesh(preserve_all_data_layers=True, depsgraph=depsgraph)
        try:
            mesh.calc_loop_triangles()
            groups = {}
            for group in obj.vertex_groups:
                name = group.name.lower()
                if any(key in name for key in ("hand", "palm", "finger", "eyesource", "lid")):
                    groups[group.index] = (name, set())
            for vertex in mesh.vertices:
                for weight in vertex.groups:
                    if weight.group in groups and weight.weight > 1e-6:
                        groups[weight.group][1].add(vertex.index)
            return cls([(result.matrix_world @ vertex.co)*scale for vertex in mesh.vertices],
                       [tuple(tri.vertices) for tri in mesh.loop_triangles], dict(groups.values()))
        finally:
            result.to_mesh_clear()

    def tree(self, triangles=None):
        faces = self.triangles if triangles is None else triangles
        return BVHTree.FromPolygons(self.points, faces, all_triangles=True)


def closed(faces):
    edges = Counter(tuple(sorted((f[i], f[(i+1)%3]))) for f in faces for i in range(3))
    return bool(edges) and all(n == 2 for n in edges.values())


def point_inside(tree, point):
    # Parity rays in three non-axis-aligned directions reduce edge/tangent ambiguity.
    votes = 0
    for axis in ((0.41, 0.73, 0.55), (-0.65, 0.51, 0.42), (0.27, -0.45, 0.81)):
        axis = Vector(axis).normalized()
        origin, count = point, 0
        for _ in range(128):
            hit, _, _, _ = tree.ray_cast(origin, axis)
            if hit is None:
                break
            count += 1
            origin = hit + axis * 1e-6
        votes += count % 2
    return votes >= 2


def unavailable(reason):
    return {"status": "not_applicable", "penetrating_vertex_count": None, "reason": reason}


def overlay_check(sources, targets, surfaces, mode):
    if not sources or not targets:
        return unavailable("未识别到独立的候选表面")
    found, screened, pairs = set(), set(), []
    for target in targets:
        surface = surfaces[target]
        low, high = bounds(surface.points)
        if mode == "hem":
            # 衣片投影只覆盖下摆前侧，避免把背后皮肤和有意包覆误判为穿出。
            high.z = low.z + (high.z-low.z)*0.20
        else:
            high.z += 0.015
            low.z = high.z - (high.z-low.z)*0.70
        tree = surface.tree()
        count = 0
        for source in sources:
            for index, point in enumerate(surfaces[source].points):
                if not (low.x <= point.x <= high.x and low.z <= point.z <= high.z
                        and low.y-0.06 <= point.y <= high.y+0.035):
                    continue
                screened.add((source, index))
                if mode == "hem":
                    # 从角色前方沿 +Y 首次命中可见衣片，比较同一 X/Z 的皮肤深度。
                    origin = Vector((point.x, low.y-0.08, point.z))
                    hit, normal, _, _ = tree.ray_cast(origin, Vector((0, 1, 0)))
                    crosses = hit is not None and normal.y < -0.15 and DEPTH < hit.y-point.y < 0.06
                else:
                    hit, normal, _, distance = tree.find_nearest(point, 0.035)
                    crosses = hit is not None and (point-hit).dot(normal) > DEPTH
                if crosses:
                    found.add((source, index))
                    count += 1
            pairs.append({"source": source.name, "target": target.name, "count": count})
    return {"status": "estimated" if screened else "no_candidates",
            "penetrating_vertex_count": len(found) if screened else None,
            "candidate_vertex_count": len(screened), "by_pair": pairs,
            "method": "front_projection_lower_20_percent" if mode == "hem" else "nearest_outward_upper_70_percent"}


def eye_check(heads, eyes, surfaces):
    targets = [(obj, surfaces[obj].triangles) for obj in eyes]
    for obj in heads:
        surface = surfaces[obj]
        for name, indices in surface.groups.items():
            if name.startswith("eyesource"):
                targets.append((obj, [tri for tri in surface.triangles if all(i in indices for i in tri)]))
    found, screened, unresolved, pairs = set(), set(), [], []
    for target, faces in targets:
        if not closed(faces):
            unresolved.append(target.name)
            continue
        surface = surfaces[target]
        ids = {i for tri in faces for i in tri}
        low, high = bounds([surface.points[i] for i in ids])
        tree = surface.tree(faces)
        for source in heads:
            count = 0
            src = surfaces[source]
            lids = set().union(*(v for k, v in src.groups.items() if "lid" in k))
            candidates = lids or range(len(src.points))
            for index in candidates:
                if (source == target and index in ids) or not all(
                        low[d] < src.points[index][d] < high[d] for d in range(3)):
                    continue
                screened.add((source, index))
                point = src.points[index]
                _, _, _, distance = tree.find_nearest(point)
                if distance > DEPTH and point_inside(tree, point):
                    found.add((source, index))
                    count += 1
            pairs.append({"source": source.name, "target": target.name,
                          "explicit_lid_group": bool(lids), "count": count})
    if not pairs:
        return {**unavailable("无可用的闭合眼球与脸面组合"), "open_eye_targets": unresolved}
    return {"status": "measured" if all(p["explicit_lid_group"] for p in pairs) and not unresolved else "estimated",
            "penetrating_vertex_count": len(found), "candidate_vertex_count": len(screened),
            "open_eye_targets": unresolved, "by_pair": pairs,
            "method": "closed_eye_ray_parity; eye_aabb limits fallback facial vertices"}


def hand_check(bodies, surfaces, low, high):
    found, pairs, tested = set(), 0, 0
    for obj in bodies:
        surface = surfaces[obj]
        groups = [ids for name, ids in surface.groups.items() if "hand" in name or "palm" in name]
        for sign in (-1, 1):
            center = (low.x+high.x)*0.5
            x_limit = max(sign*(p.x-center) for p in surface.points)
            selection = set().union(*groups) if groups else {
                i for i, p in enumerate(surface.points) if sign*(p.x-center) > .79*x_limit
                and low.z+.23*(high.z-low.z) < p.z < low.z+.78*(high.z-low.z)}
            selection = {i for i in selection if sign*(surface.points[i].x-center)>0}
            faces = [tri for tri in surface.triangles if all(i in selection for i in tri)]
            if not faces:
                continue
            tested += len(selection)
            tree = surface.tree(faces)
            for first, second in tree.overlap(tree):
                if first < second and not set(faces[first]).intersection(faces[second]):
                    pairs += 1
                    found.update((obj, index) for index in (*faces[first], *faces[second]))
    return {"status": "self_intersection_screen" if tested else "no_candidates",
            "penetrating_vertex_count": None,
            "intersection_candidate_vertex_count": len(found) if tested else None,
            "intersecting_nonadjacent_triangle_pairs": pairs if tested else None,
            "candidate_vertex_count": tested,
            "reason": "手指和手掌共用连续拓扑，无法定义两个独立体积；列交叠三角形关联顶点，供复核"}


def checks(objects, depsgraph, scale, low, high):
    surfaces = {obj: Surface.read(obj, depsgraph, scale) for obj in objects}
    by_name = {o: o.name.lower() for o in objects}

    def matches(*terms):
        return [o for o, name in by_name.items() if any(term in name for term in terms)]

    bodies = matches("continuous_body", "body_hands", "rigskin", "bodyoutfit", "quad_cage", "m1_sculpt")
    # 旧版合件将外衣与身体放在同一网格，无法把该对象当成裸身体测量。
    bare = [o for o in bodies if "bodyoutfit" not in by_name[o]]
    hems = matches("shirt", "waistcoat", "tailcoat", "bodice", "swallowtail_coat")
    mantles = matches("mantle", "cloak", "shawl", "cape")
    eyes = matches("_eye_l", "_eye_r", "_eyes")
    heads = matches("head_sculpt", "headhand", "rigskin", "quad_cage", "m1_sculpt")
    return {"threshold_m": DEPTH,
            "abdomen_shirt_hem": overlay_check(bare, hems, surfaces, "hem"),
            "shoulder_mantle": overlay_check(bare, mantles, surfaces, "shoulder"),
            "eyelid_eyeball": eye_check(heads, eyes, surfaces),
            "finger_palm": hand_check(bodies, surfaces, low, high)}
