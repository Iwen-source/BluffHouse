"""R2 拓扑局部复核，继承双向穿入与眨眼测试。"""

import argparse
from collections import defaultdict
import json
from pathlib import Path
import sys

import bpy

sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from phase0_character_geometry import Surface
from verify_wal_geometry_r1 import verify


def shell_vertex_ids(obj):
    neighbors=defaultdict(set)
    for edge in obj.data.edges:
        a,b=edge.vertices
        neighbors[a].add(b)
        neighbors[b].add(a)
    remaining=set(neighbors)
    components=[]
    while remaining:
        start=min(remaining)
        remaining.remove(start)
        queue=[start]
        for i in queue:
            pending=neighbors[i]&remaining
            remaining.difference_update(pending)
            queue.extend(sorted(pending))
        components.append(queue)
    return set(max(components,key=len))


def self_intersections(surface,faces):
    trees=surface.tree(faces)
    return sum(i<j and not set(faces[i]).intersection(faces[j]) for i,j in trees.overlap(trees))


def inspect():
    data=verify()
    depsgraph=bpy.context.evaluated_depsgraph_get()
    skin=Surface.read(bpy.data.objects["SM_CHR_WAL_RigSkin"],depsgraph,1)
    shoulder_faces=[face for face in skin.triangles
                    if 1.29<sum(skin.points[i].z for i in face)/3<1.47
                    and .15<abs(sum(skin.points[i].x for i in face)/3)<.56]
    obj=bpy.data.objects["WAL_Fur_Asymmetric_Mantle"]
    mantle=Surface.read(obj,depsgraph,1)
    base_ids=shell_vertex_ids(obj)
    base_faces=[face for face in mantle.triangles if face[0] in base_ids]
    data["round2_local_topology"]={
        "neck_shoulder_self_intersecting_triangle_pairs":self_intersections(skin,shoulder_faces),
        "mantle_closed_base_self_intersecting_triangle_pairs":self_intersections(mantle,base_faces),
    }
    return data


if __name__=="__main__":
    args=argparse.ArgumentParser(description=__doc__)
    args.add_argument("--output",required=True,type=Path)
    output=args.parse_args(sys.argv[sys.argv.index("--")+1:]).output.resolve()
    data=inspect()
    output.write_text(json.dumps(data,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
    contact=any(any(metrics.values()) for metrics in data["garment_contact_at_saved_pose"].values())
    blink=any(v["intersecting_triangle_pairs"] or v["lid_vertices_inside_eye"] or
              v["socket_self_intersection_pairs"] for v in data["blink_samples"].values())
    if contact or blink or any(data["round2_local_topology"].values()):
        raise RuntimeError(f"R2 穿插未清零，详见 {output}")
    print(f"WAL_R2_VERIFY {output} | 腰带、披肩、眼睑、颈肩均为零穿插")
