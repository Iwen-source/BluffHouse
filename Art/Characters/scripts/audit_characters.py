"""Blender 后台审计入口。原文件只读，输出一份可复核 JSON。"""

import argparse
import bmesh
from collections import Counter, defaultdict
from math import sqrt
from pathlib import Path
import json
import sys

import bpy

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from phase0_character_geometry import (
    bounds, character_objects, checks, evaluated, explicit_head, is_detachable,
    measure_points, role_of,
)


def vec(vector):
    return [round(float(x), 7) for x in vector]


def topology(mesh, scale):
    book = bmesh.new()
    try:
        book.from_mesh(mesh)
        return {
            "non_manifold_edges": sum(not e.is_manifold for e in book.edges),
            "boundary_edges": sum(e.is_boundary for e in book.edges),
            "wire_edges": sum(e.is_wire for e in book.edges),
            "edges_with_more_than_two_faces": sum(len(e.link_faces)>2 for e in book.edges),
            "isolated_vertices": sum(not v.link_edges for v in book.verts),
            "zero_area_faces": sum(f.calc_area()*scale**2 <= 1e-12 for f in book.faces),
        }
    finally:
        book.free()


def node_entries(tree, path=(), ancestors=()):
    if not tree or tree in ancestors:
        return
    for node in tree.nodes:
        address = (*path, node.name)
        yield node, address
        if node.type == "GROUP":
            yield from node_entries(node.node_tree, address, (*ancestors, tree))


def base_color_image(material):
    if not material or not material.node_tree:
        return None
    for node in material.node_tree.nodes:
        if node.type == "BSDF_PRINCIPLED":
            socket = node.inputs.get("Base Color")
            if socket and socket.is_linked:
                source = socket.links[0].from_node
                if source.type == "TEX_IMAGE":
                    return source
    return None


def uv_islands(mesh, layer):
    parent = list(range(len(mesh.polygons)))

    def root(index):
        while index != parent[index]:
            parent[index] = parent[parent[index]]
            index = parent[index]
        return index

    edges = {}
    for face in mesh.polygons:
        loops = list(face.loop_indices)
        for start, end in zip(loops, loops[1:]+loops[:1]):
            a, b = layer.uv[start].vector, layer.uv[end].vector
            if mesh.loops[start].vertex_index > mesh.loops[end].vertex_index:
                a, b = b, a
            key = (mesh.loops[start].edge_index, *[round(v, 6) for uv in (a, b) for v in uv])
            previous = edges.setdefault(key, face.index)
            parent[root(face.index)] = root(previous)
    return len({root(index) for index in range(len(parent))})


def uv_density(obj, mesh, world, scale, layer):
    # 仅统计实际链接的单图 BaseColor，坐标直连或未接时使用的活动 UV。
    pixels, mapped_area, total_area, degenerate = 0.0, 0.0, 0.0, 0
    images = {}
    for i, slot in enumerate(obj.material_slots):
        node = base_color_image(slot.material)
        if not node or not node.image or node.image.source != "FILE":
            continue
        inputs = node.inputs["Vector"]
        source = inputs.links[0].from_node if inputs.is_linked else None
        if source:
            if source.type != "UVMAP" or (source.uv_map or mesh.uv_layers.active.name) != layer.name:
                continue
        elif mesh.uv_layers.active.name != layer.name:
            continue
        w, h = node.image.size
        if w and h:
            images[i] = w*h
    for tri in mesh.loop_triangles:
        p, q, r = (world @ mesh.vertices[i].co for i in tri.vertices)
        area = (q-p).cross(r-p).length*.5*scale**2
        total_area += area
        u, v, w = (layer.uv[i].vector for i in tri.loops)
        uv_area = abs((v-u).cross(w-u))*.5
        if uv_area <= 1e-12:
            degenerate += 1
        if tri.material_index in images and area > 1e-12:
            mapped_area += area
            pixels += uv_area*images[tri.material_index]
    return {"mapped_pixel_area": round(pixels, 4), "mapped_surface_m2": round(mapped_area, 7),
            "total_surface_m2": round(total_area, 7),
            "px_per_m2": round(pixels/mapped_area, 2) if mapped_area else None,
            "linear_px_per_m": round(sqrt(pixels/mapped_area), 2) if mapped_area else None,
            "zero_uv_area_triangles": degenerate}


def skin(obj):
    rigs = [m.object for m in obj.modifiers if m.type == "ARMATURE" and m.object]
    deform = {b.name for rig in rigs for b in rig.data.bones if b.use_deform}
    deform_groups = {g.index for g in obj.vertex_groups if g.name in deform}
    envelopes = any(m.use_bone_envelopes for m in obj.modifiers if m.type == "ARMATURE")
    sums, influences = [], []
    for v in obj.data.vertices if rigs else ():
        weights = [g.weight for g in v.groups if g.group in deform_groups and g.weight > 1e-6]
        sums.append(sum(weights))
        influences.append(len(weights))
    valid = len(obj.data.vertices)-influences.count(0) if rigs else 0
    return {"armatures": sorted({rig.name for rig in rigs}),
            "armature_modifiers": [{"name": m.name, "target": m.object.name if m.object else None,
                                    "use_vertex_groups": m.use_vertex_groups, "use_bone_envelopes": m.use_bone_envelopes,
                                    "show_render": m.show_render}
                                   for m in obj.modifiers if m.type == "ARMATURE"],
            "bone_parent": obj.parent.name if obj.parent and obj.parent_type == "BONE" else None,
            "parent_bone": obj.parent_bone or None,
            "weighted_vertices": valid, "unweighted_vertices": influences.count(0) if rigs else None,
            "envelope_influence_not_quantified": envelopes,
            "over_four_influences": sum(n>4 for n in influences),
            "non_normalized_vertices": sum(abs(s-1)>1e-3 for s in sums if s>1e-6)}


def mesh_record(obj, depsgraph, scale):
    obj.data.calc_loop_triangles()
    result = evaluated(obj, depsgraph)
    mesh = result.to_mesh(preserve_all_data_layers=True, depsgraph=depsgraph)
    keys = obj.data.shape_keys
    try:
        mesh.calc_loop_triangles()
        raw_points = [(obj.matrix_world @ v.co)*scale for v in obj.data.vertices]
        points = [(result.matrix_world @ v.co)*scale for v in mesh.vertices]
        low, high = bounds(points) if points else (obj.matrix_world.translation*scale,)*2
        layers = [{"name": layer.name, "active": layer == mesh.uv_layers.active,
                   "active_render": layer.active_render, "island_count": uv_islands(mesh, layer),
                   "texel_density": uv_density(obj, mesh, result.matrix_world, scale, layer)}
                  for layer in mesh.uv_layers]
        return {"part": obj.name, "mesh_data": obj.data.name,
                "vertices_base": len(raw_points), "vertices_evaluated": len(points),
                "triangles_base": len(obj.data.loop_triangles),
                "triangles_evaluated": len(mesh.loop_triangles),
                "topology_base": topology(obj.data, scale), "topology_evaluated": topology(mesh, scale),
                "uv_layer_count": len(layers), "uv_layers": layers,
                "shape_key_names": [k.name for k in keys.key_blocks] if keys else [],
                "shape_key_count_excluding_basis": max(0, len(keys.key_blocks)-1) if keys else 0,
                "material_slots": [slot.material.name if slot.material else None for slot in obj.material_slots],
                "used_material_slots": sorted({p.material_index for p in mesh.polygons}),
                "modifiers": [{"name": m.name, "type": m.type, "viewport": m.show_viewport,
                               "render": m.show_render} for m in obj.modifiers],
                "skin": skin(obj), "bbox_min_m": vec(low), "bbox_max_m": vec(high),
                "bbox_size_m": vec(high-low)}
    finally:
        result.to_mesh_clear()


def images_and_materials(objects):
    used = defaultdict(set)
    for obj in objects:
        for slot in obj.material_slots:
            if slot.material:
                used[slot.material.name].add(obj.name)
    materials, referenced = [], defaultdict(set)
    for material in sorted(bpy.data.materials, key=lambda m: m.name):
        nodes = list(node_entries(material.node_tree))
        for node, _ in nodes:
            if node.type in {"TEX_IMAGE", "TEX_ENVIRONMENT"} and node.image:
                referenced[node.image.name].add(material.name)
        materials.append({"name": material.name, "on_objects": sorted(used[material.name]),
                          "shared_between_parts": len(used[material.name]) > 1,
                          "node_types": dict(Counter(n.type for n, _ in nodes)),
                          "node_paths": ["/".join(path) for _, path in nodes]})
    images = []
    for image in sorted(bpy.data.images, key=lambda item: item.name):
        packed = bool(image.packed_file or len(image.packed_files))
        path = Path(bpy.path.abspath(image.filepath, library=image.library)) if image.filepath else None
        placeholder = not referenced[image.name] and image.source in {"VIEWER", "GENERATED"} and not packed
        images.append({"name": image.name, "source": image.source, "size_px": list(image.size),
                       "packed": packed, "packed_files": len(image.packed_files),
                       "colorspace": image.colorspace_settings.name,
                       "path": str(path) if path else None,
                       "external_exists": path.is_file() if path and image.source == "FILE" else None,
                       "referenced_by": sorted(referenced[image.name]), "placeholder": placeholder})
    return materials, images


def character_metrics(objects, meshes, depsgraph, scale):
    geometry = [o for o in objects if o.type == "MESH" and not is_detachable(o)]
    primary = [o for o in geometry if any(s in o.name.lower() for s in
               ("body_hands", "continuous_body", "rigskin", "bodyoutfit", "quad_cage", "m1_sculpt"))]
    points = [p for obj in geometry for p in measure_points(obj, depsgraph, scale)]
    low, high = bounds(points)
    body = [p for obj in primary for p in measure_points(obj, depsgraph, scale)] or points
    body_low, _ = bounds(body)
    soles = [p for p in body if p.z <= body_low.z+.035]
    foot_low, foot_high = bounds(soles)
    foot = (foot_low+foot_high)*.5
    foot.z = body_low.z
    rig = next((o for o in objects if o.type == "ARMATURE"), None)
    root = rig or (primary or geometry)[0]
    origin = root.matrix_world.translation*scale
    eye_objects = [o for o in geometry if o.name.lower().endswith(("_eye_l", "_eye_r", "_eyes"))]
    heads = explicit_head(geometry)
    evidence = {}
    if eye_objects and heads:
        eye_low, eye_high = bounds([p for o in eye_objects for p in measure_points(o, depsgraph, scale)])
        skull = [o for o in heads if "head_sculpt" in o.name.lower()] or heads
        head_low, head_high = bounds([p for o in skull for p in measure_points(o, depsgraph, scale)])
        evidence["eye_minus_skull_center_y_m"] = round(((eye_low+eye_high-head_low-head_high)*.5).y, 6)
    front_offset = evidence.get("eye_minus_skull_center_y_m", 0)
    evidence["inferred_axis"] = "-Y" if front_offset < -0.01 else "+Y" if front_offset > 0.01 else None
    return {"bbox_min_m": vec(low), "bbox_max_m": vec(high), "bbox_size_m": vec(high-low),
            "root_or_body_origin_object": root.name, "root_or_body_origin_m": vec(origin),
            "foot_center_m": vec(foot), "origin_minus_foot_center_m": vec(origin-foot),
            "origin_within_2cm_of_foot_center": (origin-foot).length <= .02,
            "ground_within_2cm_of_zero": abs(body_low.z) <= .02,
            "expected_front_axis": "-Y",
            "front_axis_evidence": evidence,
            "root_local_axes_world": [vec(root.matrix_world.to_3x3().col[i].normalized()) for i in range(3)],
            "triangles_evaluated": sum(meshes[o.name]["triangles_evaluated"] for o in geometry),
            "key_region_intersections": checks(geometry, depsgraph, scale, low, high)}


def audit():
    scene = bpy.context.scene
    bpy.context.view_layer.update()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    scale = scene.unit_settings.scale_length if scene.unit_settings.system != "NONE" else 1.0
    path = Path(bpy.data.filepath)
    objects = sorted(bpy.data.objects, key=lambda o: o.name)
    scene_objects = set(scene.objects)
    characters = character_objects(scene.objects)
    meshes = {obj.name: mesh_record(obj, depsgraph, scale) for obj in scene.objects if obj.type == "MESH"}
    scene_low = [min(m["bbox_min_m"][i] for m in meshes.values()) for i in range(3)]
    scene_high = [max(m["bbox_max_m"][i] for m in meshes.values()) for i in range(3)]
    materials, images = images_and_materials(objects)
    armatures = [{"name": obj.name, "bones": [{"name": b.name, "parent": b.parent.name if b.parent else None,
                  "deform": b.use_deform} for b in obj.data.bones], "bone_count": len(obj.data.bones),
                  "deforming_bones": sum(b.use_deform for b in obj.data.bones),
                  "in_scene": obj in scene_objects} for obj in objects if obj.type == "ARMATURE"]
    return {
        "schema_version": 1, "blender": bpy.app.version_string, "file": str(path),
        "role_codes": sorted({role for label in [path.stem, *[o.name for o in characters]]
                              if (role := role_of(label))}),
        "scene": scene.name, "frame": scene.frame_current,
        "scenes": {s.name: len(s.objects) for s in bpy.data.scenes},
        "units": {"system": scene.unit_settings.system, "length": scene.unit_settings.length_unit,
                  "meters_per_unit": scale},
        "object_count": len(objects), "object_types": dict(Counter(o.type for o in objects)),
        "objects": [{"name": o.name, "type": o.type, "in_active_scene": o in scene_objects,
                     "collections": [c.name for c in o.users_collection],
                     "parent": o.parent.name if o.parent else None, "origin_m": vec(o.matrix_world.translation*scale),
                     "rotation_euler_world_degrees": vec([a*180/3.141592653589793
                                                           for a in o.matrix_world.to_euler()]),
                     "scale_world": vec(o.matrix_world.to_scale()), "hide_render": o.hide_render}
                    for o in objects],
        "mesh_parts": meshes,
        "active_scene_triangles_base": sum(m["triangles_base"] for m in meshes.values()),
        "active_scene_triangles_evaluated": sum(m["triangles_evaluated"] for m in meshes.values()),
        "active_scene_mesh_bbox_m": {"min": vec(scene_low), "max": vec(scene_high),
                                    "size": vec([b-a for a, b in zip(scene_low, scene_high)])},
        "character_objects": [o.name for o in characters],
        "armature_count": len(armatures), "armatures": armatures,
        "shape_key_count_excluding_basis": sum(m["shape_key_count_excluding_basis"] for m in meshes.values()),
        "material_count": len(materials), "materials": materials,
        "texture_count": sum(not img["placeholder"] for img in images), "images": images,
        "character_measurements": character_metrics(characters, meshes, depsgraph, scale),
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:])
    output = args.output.resolve()
    output.parent.mkdir(parents=True, exist_ok=True)
    result = audit()
    with output.open("w", encoding="utf-8", newline="\n") as handle:
        json.dump(result, handle, ensure_ascii=False, indent=2, allow_nan=False)
        handle.write("\n")
    print(f"PHASE0_AUDIT {output}: {result['object_count']} objects")
