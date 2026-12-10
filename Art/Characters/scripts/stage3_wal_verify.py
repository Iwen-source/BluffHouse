import argparse
import json
from math import degrees
from pathlib import Path
import sys

import bpy
from mathutils.bvhtree import BVHTree

SCRIPT = Path(__file__).resolve()
sys.dont_write_bytecode = True
sys.path.insert(0,str(SCRIPT.parent))

from stage3_wal_build import topology
from wal_render import aim
from wal_rig import BREATH, ELIMINATION, SHAPE_KEYS, seated, reset_pose, table_pose


def assert_skin(obj):
    vertices = obj.data.vertices
    influence = max(len(v.groups) for v in vertices)
    error = max(abs(sum(g.weight for g in v.groups)-1.0) for v in vertices)
    assert influence<=4 and error<.00001, (obj.name,influence,error)
    return influence,error


def check_meshes(objects):
    for obj in objects:
        mesh = obj.data
        influence,error = assert_skin(obj)
        assert len(obj.modifiers)==1 and obj.modifiers[0].type=='ARMATURE'
        assert len(mesh.uv_layers)==1 and len(mesh.materials)==1
        assert all(0<=c<=1 for uv in mesh.uv_layers[0].uv for c in uv.vector)
        assert all(len(p.vertices)<=4 and p.area>1e-10 for p in mesh.polygons)
        assert all(p.use_smooth for p in mesh.polygons) and 'sharp_edge' not in mesh.attributes
        material = mesh.materials[0]
        images = {n.label:n.image for n in material.node_tree.nodes if n.type=='TEX_IMAGE'}
        size = {'HeadHand':4096,'BodyOutfit':2048,'Eyes':1024}[obj.name.split('_')[-1]]
        assert set(images)=={'BaseColor','Normal','Mask'}
        for kind,image in images.items():
            assert tuple(image.size)==(size,size), (obj.name,image.name,tuple(image.size))
            assert image.colorspace_settings.name==('sRGB' if kind=='BaseColor' else 'Non-Color')
        print(f'WAL_QA_MESH {obj.name} slots={len(mesh.materials)} maps=3 size={size} '
              f'max_influences={influence} max_weight_error={error:.8f}',flush=True)
        labels = {'HeadHand':('Face','Forearm_L','Forearm_R'),'BodyOutfit':('KnitShell',)}.get(obj.name.split('_')[-1],())
        names = json.loads(obj['wal_surface_names'])
        for label in labels:
            surface = names.index(label)
            values = mesh.attributes['wal_surface'].data
            links = {}
            for face in mesh.polygons:
                if values[face.index].value!=surface:
                    continue
                for a,b in face.edge_keys:
                    links.setdefault(a,set()).add(b)
                    links.setdefault(b,set()).add(a)
            todo,visited = [next(iter(links))],set()
            while todo:
                i = todo.pop()
                if i not in visited:
                    visited.add(i)
                    todo.extend(links[i]-visited)
            assert len(visited)==len(links),(label,len(visited),len(links))
            print(f'WAL_QA_CONTINUITY {label} connected_components=1 connected_vertices={len(visited)} sharp_edges=0',flush=True)


def check_keys(head):
    datablock = head.data.shape_keys
    assert datablock and not (datablock.animation_data and datablock.animation_data.drivers)
    keys = datablock.key_blocks
    assert tuple(keys.keys())==('Basis',*SHAPE_KEYS)
    for key in list(keys)[1:]:
        deltas = [(v.co-b.co).length for v,b in zip(key.data,keys[0].data)]
        assert key.value==0 and max(deltas)>.005
        print(f'WAL_QA_SHAPE {key.name} vertices={sum(t>1e-6 for t in deltas)} max_delta_mm={1000*max(deltas):.2f}',flush=True)


def mesh_snapshot(objects):
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    out = {}
    for obj in objects:
        evaluated = obj.evaluated_get(graph)
        mesh = evaluated.to_mesh(preserve_all_data_layers=True,depsgraph=graph)
        points = [evaluated.matrix_world @ v.co for v in mesh.vertices]
        mesh.calc_loop_triangles()
        labels = json.loads(obj['wal_surface_names'])
        attr = mesh.attributes['wal_surface'].data
        out[obj.name] = (points,[(tuple(t.vertices),labels[attr[t.polygon_index].value]) for t in mesh.loop_triangles])
        evaluated.to_mesh_clear()
    return out


def check_contacts(data, pose):
    head = data['SM_CHR_WAL_HeadHand']
    outfit = data['SM_CHR_WAL_BodyOutfit']
    def bvh(snapshot, names):
        points,triangles = snapshot
        indices = [tri for tri,name in triangles if name.startswith(names)]
        assert indices,names
        return BVHTree.FromPolygons(points,indices,all_triangles=True)

    contacts = {}
    for name,a,b in (
        ('tusks/apron',bvh(head,('Tusk',)),bvh(outfit,('Apron','Watch','BibFastener'))),
        ('face/placket',bvh(head,('Face','MouthInterior')),bvh(outfit,('HenleyPlacket',))),
        ('face/knit',bvh(head,('Face',)),bvh(outfit,('KnitShell',))),
        ('face/neck-strap',bvh(head,('Face',)),bvh(outfit,('ApronNeckStrap',))),
        ('tusks/knit',bvh(head,('Tusk',)),bvh(outfit,('KnitShell',))),
        ('forearms/bib',bvh(head,('Forearm_',)),bvh(outfit,('Apron','Watch','BibFastener'))),
        ('forearms/knit',bvh(head,('Forearm_',)),bvh(outfit,('KnitShell',))),
    ):
        hits = len(a.overlap(b))
        contacts[name] = hits
        print(f'WAL_QA_CONTACT pose={pose} pair={name} triangle_pairs={hits}',flush=True)
    return contacts


def check_table(data):
    points,triangles = data['SM_CHR_WAL_BodyOutfit']
    indices = {i for vertices,name in triangles if name.startswith(('Watch','BibFastener','FastenerRivet')) for i in vertices}
    table = bpy.data.objects['WAL_TableTop']
    surface_z = table.location.z + table.scale.z
    minimum = min(points[i].z for i in indices)
    assert minimum>surface_z, (minimum,surface_z)
    print(f'WAL_QA_TABLE brass_vertices={len(indices)} min_z={minimum:.4f} m tabletop_z={surface_z:.4f} m',flush=True)
    hand_points,hand_faces = data['SM_CHR_WAL_HeadHand']
    for side in ('R','L'):
        indices = {i for face,label in hand_faces if label=='Forearm_'+side for i in face}
        over_table = [p.z-surface_z for p in (hand_points[i] for i in indices) if
                      ((p.x-table.location.x)/table.scale.x)**2+((p.y-table.location.y)/table.scale.y)**2<1]
        if over_table:
            print(f'WAL_QA_TABLE_HAND side={side} min_clearance_mm={min(over_table)*1000:.2f}',flush=True)
    tabletop = bpy.data.objects['WAL_TableTop'].evaluated_get(bpy.context.evaluated_depsgraph_get())
    table_mesh = tabletop.data
    table_mesh.calc_loop_triangles()
    table_bvh = BVHTree.FromPolygons([tabletop.matrix_world@v.co for v in table_mesh.vertices],
                                    [tuple(t.vertices) for t in table_mesh.loop_triangles],all_triangles=True)
    for part in ('SM_CHR_WAL_HeadHand','SM_CHR_WAL_BodyOutfit'):
        coordinates,faces = data[part]
        prop_hits = BVHTree.FromPolygons(coordinates,[f for f,_ in faces],all_triangles=True).overlap(table_bvh)
        print(f'WAL_QA_TABLE_COLLISION {part} triangle_pairs={len(prop_hits)}',flush=True)
        assert not prop_hits, (part,prop_hits[:8])


def clip_checks(rig):
    scene = bpy.context.scene
    rig.animation_data.action = bpy.data.actions[BREATH]
    def read(frame):
        scene.frame_set(frame)
        return [(p.location.copy(),p.rotation_quaternion.copy()) for p in rig.pose.bones]

    start,peak,end = map(read,(1,64,127))
    assert all((a-c).length<1e-6 and b.rotation_difference(d).angle<1e-6 for (a,b),(c,d) in zip(start,end))
    rotations = [degrees(a.rotation_difference(b).angle) for (_,a),(_,b) in zip(start,peak)]
    displacement = max((a-b).length for (a,_),(b,_) in zip(start,peak))
    assert 0<max(rotations)<1.5 and 0<displacement<=.004
    print(f'WAL_QA_BREATH duration=4.200 s max_rotation={max(rotations):.3f} deg '
          f'max_translation={displacement*1000:.2f} mm loop_endpoints=identical',flush=True)
    rig.animation_data.action = bpy.data.actions[ELIMINATION]
    scene.frame_set(16)
    angle = degrees(rig.pose.bones['JNT_Spine_01'].rotation_quaternion.angle)
    assert abs(angle-52)<.001
    rig.animation_data.action = None
    scene.frame_set(1)
    reset_pose(rig)
    print(f'WAL_QA_FALL curve_peak={angle:.3f} deg',flush=True)


def measurements(data):
    return [{'name':name,'xyz':[round(c,6) for v in coordinates for c in v]}
            for name,(coordinates,_) in data.items()]


def verify_blend(evidence):
    collection = bpy.data.collections['COL_CHR_WAL']
    rig = collection.objects['RIG_CHR_WAL']
    objects = [o for o in collection.objects if o.type=='MESH']
    check_meshes(objects)
    head = collection.objects['SM_CHR_WAL_HeadHand']
    check_keys(head)
    assert len(rig.data.bones)==62 and not rig.animation_data.drivers
    clip_checks(rig)
    reset_pose(rig)
    standing = mesh_snapshot(objects)
    z = [p.z for points,_ in standing.values() for p in points]
    print(f'WAL_QA_SCALE min_z={min(z):.6f} m max_z={max(z):.6f} m bones={len(rig.data.bones)}',flush=True)
    assert abs(min(z))<.002 and abs(max(z)-1.82)<.002
    check_contacts(standing,'stand')
    seated(rig)
    sitting = mesh_snapshot(objects)
    sit_contacts = check_contacts(sitting,'sit')
    table_pose(rig)
    at_table = mesh_snapshot(objects)
    table_contacts = check_contacts(at_table,'table')
    check_table(at_table)
    seated(rig,52)
    forward = mesh_snapshot(objects)
    fall_contacts = check_contacts(forward,'fall52')
    if evidence:
        (evidence/'wal-reference.json').write_text(json.dumps({'stand':measurements(standing),
            'fall':measurements(forward),'sit_contacts':sit_contacts,'fall_contacts':fall_contacts}),encoding='utf-8')
        scene = bpy.context.scene
        scene.camera.location = (2.75,-1.54,1.25)
        scene.camera.data.lens = 66
        aim(scene.camera,(0,-.15,.83))
        scene.render.resolution_x,scene.render.resolution_y = (1100,900)
        scene.render.filepath = str(evidence/'wal-blender-fall52.png')
        assert bpy.ops.render.render(write_still=True)=={'FINISHED'}
    assert not any(sit_contacts.values()) and not any(table_contacts.values()) and not any(fall_contacts.values()), \
        (sit_contacts,table_contacts,fall_contacts)


def verify_fbx(path):
    assert bpy.ops.wm.read_factory_settings(use_empty=True)=={'FINISHED'}
    assert bpy.ops.wm.fbx_import(filepath=str(path))=={'FINISHED'}
    armature, = [o for o in bpy.context.scene.objects if o.type=='ARMATURE']
    objects = [o for o in bpy.context.scene.objects if o.type=='MESH']
    assert len(armature.data.bones)==62 and len(objects)==3
    for obj in objects:
        assert_skin(obj)
    head, = [o for o in objects if o.name=='SM_CHR_WAL_HeadHand']
    assert tuple(head.data.shape_keys.key_blocks.keys())[1:]==SHAPE_KEYS
    actions = [a.name for a in bpy.data.actions]
    assert any(BREATH in name for name in actions) and any(ELIMINATION in name for name in actions), actions
    print(f'WAL_QA_FBX bones={len(armature.data.bones)} meshes={len(objects)} blends=8 '
          f'scale={tuple(round(k,5) for k in armature.scale)} clips={actions}',flush=True)


if __name__=='__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--evidence',type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    collection = bpy.data.collections['COL_CHR_WAL']
    topology([o for o in collection.objects if o.type=='MESH'])
    verify_blend(args.evidence)
    verify_fbx(SCRIPT.parents[1]/'exports'/'SK_CHR_WAL.fbx')
