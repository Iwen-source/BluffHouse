"""海象阶段 1 网格装配、原 UV 采样与四权重绑定。"""

import math
from collections import Counter, defaultdict

import bmesh
import bpy
from mathutils import Vector
from mathutils.geometry import barycentric_transform
from mathutils.bvhtree import BVHTree


def clamp(value):
    return max(0.0, min(1.0, value))


def smooth(value):
    t = clamp(value)
    return t*t*(3-2*t)


def bell(value, center, width):
    return math.exp(-((value-center)/width)**2)


class Source:
    def __init__(self, obj, keep=lambda face: True):
        mesh = obj.data
        mesh.calc_loop_triangles()
        self.points = [v.co.copy() for v in mesh.vertices]
        self.parts = [t for t in mesh.loop_triangles if keep(mesh.polygons[t.polygon_index])]
        self.faces = [tuple(t.vertices) for t in self.parts]
        self.uv_layer = mesh.uv_layers.active.uv
        self.tree = BVHTree.FromPolygons(self.points, self.faces, all_triangles=True)
        self.uv_chart_roots = None
        self.uv_chart_trees = {}

    def uv(self, p, index=None):
        if index is None:
            p, _, index, _ = self.tree.find_nearest(p)
        tri = self.parts[index]
        return barycentric_transform(p, *(self.points[i] for i in tri.vertices),
                                     *(self.uv_layer[i].vector.to_3d() for i in tri.loops)).xy

    def _chart_index(self, guide):
        if self.uv_chart_roots is None:
            parent = list(range(len(self.faces)))
            def root(index):
                while index != parent[index]:
                    parent[index] = parent[parent[index]]
                    index = parent[index]
                return index
            edges = {}
            for index, tri in enumerate(self.parts):
                uv = [tuple(round(v,6) for v in self.uv_layer[i].vector) for i in tri.loops]
                ids = list(tri.vertices)
                keys = list(zip(ids,uv))
                for a,b in zip(keys,keys[1:]+keys[:1]):
                    other = edges.setdefault(tuple(sorted((a,b))),index)
                    parent[root(index)] = root(other)
            self.uv_chart_roots = [root(i) for i in range(len(parent))]
            by_chart = defaultdict(list)
            for i,chart in enumerate(self.uv_chart_roots):
                by_chart[chart].append(i)
            self.uv_charts = dict(by_chart)
        return self.tree.find_nearest(guide)[2]

    def uv_patch(self, point, guide):
        index = self._chart_index(guide)
        chart = self.uv_chart_roots[index]
        indices = self.uv_charts[chart]
        if chart not in self.uv_chart_trees:
            self.uv_chart_trees[chart] = BVHTree.FromPolygons(self.points,[self.faces[i] for i in indices],
                                                           all_triangles=True)
        hit, _, local, _ = self.uv_chart_trees[chart].find_nearest(point)
        return self.uv(hit,indices[local])

    def uv_polygon(self, points, projected=None):
        points = projected if projected is not None else points
        guide = sum(points,Vector())/len(points)
        mapping = [self.uv_patch(p,guide) for p in points]
        signed = sum(a.x*b.y-a.y*b.x for a,b in zip(mapping,mapping[1:]+mapping[:1]))
        if abs(signed)>1e-8:
            return mapping
        # 折返或端盖垂直于旧表面时，在选中的旧 UV 三角形内留出小岛，
        # 避免把退化的面带到 UV 切线，纹理仍从原图同一区域采样。
        index = self._chart_index(guide)
        tri = self.parts[index]
        a,b,c = (self.uv_layer[i].vector for i in tri.loops)
        if abs((b-a).cross(c-a))<1e-8:
            chart = self.uv_chart_roots[index]
            candidates = (tuple(self.uv_layer[loop].vector for loop in self.parts[i].loops)
                          for i in self.uv_charts[chart])
            a,b,c = max(candidates,key=lambda t: abs((t[1]-t[0]).cross(t[2]-t[0])))
        if abs((b-a).cross(c-a))<1e-8:
            a,b,c = max((tuple(self.uv_layer[loop].vector for loop in part.loops) for part in self.parts),
                        key=lambda t: abs((t[1]-t[0]).cross(t[2]-t[0])))
        return [a+(b-a)*(.30+.11*math.cos(theta))+(c-a)*(.30+.11*math.sin(theta))
                for theta in (math.tau*j/len(points) for j in range(len(points)))]

    def cast_out(self, center, direction, reach=1.2):
        origin = center + direction*reach
        p, n, face, _ = self.tree.ray_cast(origin, -direction, reach-.003)
        if p is None:
            raise RuntimeError(f"轮廓投影未命中：{tuple(center)} / {tuple(direction)}")
        return p, n, face


class Patch:
    def __init__(self, source):
        self.points, self.faces = [], []
        self.source = source

    def ring(self, points):
        ids = list(range(len(self.points), len(self.points)+len(points)))
        self.points.extend(points)
        return ids

    def join(self, first, second, loop=True):
        n = len(first)
        for i in range(n if loop else n-1):
            j = (i+1) % n
            self.faces.append((first[i], first[j], second[j], second[i]))

    def capped(self, rings):
        for prev, row in zip(rings, rings[1:]):
            self.join(prev, row)
        self.faces.extend((tuple(reversed(rings[0])), tuple(rings[-1])))

    def tufts(self, spine, side, radii, sections=5, twist=0):
        rows = []
        for i, (point, (width, depth)) in enumerate(zip(spine, radii)):
            tangent = (spine[min(i+1, len(spine)-1)]-spine[max(i-1, 0)]).normalized()
            right = tangent.cross(side).normalized()
            local_side = right.cross(tangent).normalized()
            points = [point + width*math.cos(a)*right + depth*math.sin(a)*local_side
                      for a in (math.tau*j/sections+twist*(1+i*.28) for j in range(sections))]
            rows.append(self.ring(points))
        self.capped(rows)


def mesh_from_patch(name, patch, materials):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(patch.points, [], patch.faces)
    bm = bmesh.new()
    try:
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        bm.to_mesh(mesh)
    finally:
        bm.free()
    for material in materials:
        mesh.materials.append(material)
    uv = mesh.uv_layers.new(name="UVMap").uv
    for polygon in mesh.polygons:
        polygon.use_smooth = True
        mapped = patch.source.uv_polygon([patch.points[i] for i in polygon.vertices])
        for point,loop in zip(mapped,polygon.loop_indices):
            uv[loop].vector = point
    mesh.update()
    return mesh


def bind(obj, rig, weights):
    assignments = {}
    for index, values in enumerate(weights):
        strongest = sorted(((k, w) for k, w in values.items() if w > 1e-6),
                           key=lambda x: -x[1])[:4]
        total = sum(w for _, w in strongest)
        for name, weight in strongest:
            if name not in assignments:
                assignments[name] = obj.vertex_groups.get(name) or obj.vertex_groups.new(name=name)
            assignments[name].add([index], weight/total, "REPLACE")
    mod = next((m for m in obj.modifiers if m.type == "ARMATURE"), None)
    if mod is None:
        mod = obj.modifiers.new("WAL_Humanoid_Skin", "ARMATURE")
    mod.object = rig


def replace_patch(obj, patch, rig, weights):
    old = obj.data
    obj.data = mesh_from_patch(obj.name, patch, list(old.materials))
    obj.vertex_groups.clear()
    bind(obj, rig, weights)
    if not old.users:
        bpy.data.meshes.remove(old)


def new_patch(name, patch, rig, material, collection, weights):
    obj = bpy.data.objects.new(name, mesh_from_patch(name, patch, [material]))
    collection.objects.link(obj)
    obj.parent = rig
    bind(obj, rig, weights)
    return obj


def boundary(faces):
    directed = [(a,b) for f in faces for a,b in zip(f, (*f[1:], f[0]))]
    count = Counter(tuple(sorted(e)) for e in directed)
    edges = [(a,b) for a,b in directed if count[tuple(sorted((a,b)))] == 1]
    walk = dict(edges)
    if len(walk) != len(edges):
        raise RuntimeError("眼窝边界在同一顶点分叉")
    first = edges[0][0]
    ring = [first]
    while walk[ring[-1]] != first and len(ring) <= len(edges):
        ring.append(walk[ring[-1]])
    if len(ring) != len(edges):
        raise RuntimeError("眼窝边界无法形成单一闭合环")
    return ring
