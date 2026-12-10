import argparse
from collections import Counter
from pathlib import Path
import sys

import bpy

SCRIPT = Path(__file__).resolve()
sys.dont_write_bytecode = True
sys.path.insert(0,str(SCRIPT.parent))

from wal_geometry import ZONES, Surface, build_head, build_hands, build_outfit
from wal_materials import Atlas
from wal_render import render, setup
from wal_rig import animations, bind, expressions, skeleton


def topology(objects):
    counts = Counter()
    for obj in objects:
        mesh = obj.data
        mesh.calc_loop_triangles()
        areas = mesh.attributes['wal_zone'].data
        for tri in mesh.loop_triangles:
            counts[ZONES[areas[tri.polygon_index].value]] += 1
        print(f'WAL_MESH {obj.name} vertices={len(mesh.vertices)} tris={len(mesh.loop_triangles)} '
              f'quads={sum(len(p.vertices)==4 for p in mesh.polygons)}',flush=True)
    total = counts.total()
    print(f'WAL_TOPOLOGY tris={total} ' + ' '.join(f'{zone}={counts[zone]}({counts[zone]/total:.3%})'
          for zone in ZONES) + f' UpperTotal={(counts["Head"]+counts["Hands"]+counts["Upper"])/total:.3%}',flush=True)
    return total,counts


def export(path, rig, meshes):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in (rig,*meshes):
        obj.select_set(True)
    bpy.context.view_layer.objects.active = rig
    tracks = rig.animation_data.nla_tracks
    for track in tracks:
        track.mute = False
    result = bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,object_types={'MESH','ARMATURE'},
        axis_forward='-Z',axis_up='Y',apply_unit_scale=True,apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=False,use_mesh_modifiers=False,use_triangles=True,mesh_smooth_type='FACE',
        add_leaf_bones=False,embed_textures=False,path_mode='RELATIVE',bake_anim=True,bake_anim_step=1,
        bake_anim_simplify_factor=0,bake_anim_use_nla_strips=True,bake_anim_use_all_actions=False)
    for track in tracks:
        track.mute = True
    assert result == {'FINISHED'} and path.stat().st_size > 0
    print(f'WAL_FBX {path} {path.stat().st_size} bytes',flush=True)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--preview-directory',type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    root = args.preview_directory or SCRIPT.parents[1]
    textures = root/'exports'/'textures'
    textures.mkdir(parents=True,exist_ok=True)
    assert bpy.app.version == (5,3,0)
    assert bpy.ops.wm.read_factory_settings(use_empty=True) == {'FINISHED'}
    bpy.context.preferences.filepaths.save_version = 0
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.length_unit = 'METERS'
    scene.unit_settings.scale_length = 1.0
    collection = bpy.data.collections.new('COL_CHR_WAL')
    scene.collection.children.link(collection)
    atlases = (Atlas('HeadHand',4096),Atlas('BodyOutfit',2048),Atlas('Eye',1024,6))
    head,body,eyes = [Surface(atlas.part,atlas) for atlas in atlases]
    build_head(head,eyes)
    build_hands(head)
    build_outfit(body)
    meshes = tuple(surface.object(collection,atlas.material) for surface,atlas in zip((head,body,eyes),atlases))
    total,counts = topology(meshes)
    if not args.preview_directory:
        assert 16200 <= total <= 22000
        for name,(lo,hi) in zip(ZONES,((.30,.34),(.18,.20),(.16,.18),(.22,.26),(.06,.08))):
            assert lo <= counts[name]/total <= hi, (name,counts[name],total)
        assert .65 <= (counts['Head']+counts['Hands']+counts['Upper'])/total <= .70
    rig = skeleton(collection)
    expressions(meshes[0],head)
    for obj,surface in zip(meshes,(head,body,eyes)):
        bind(obj,surface,rig)
    clips = animations(rig)
    print(f'WAL_RIG bones={len(rig.data.bones)} '
          f'keys={list(meshes[0].data.shape_keys.key_blocks.keys())[1:]} actions={[c.name for c in clips]}',flush=True)
    baked = [atlas.bake(textures) for atlas in atlases]
    table = setup(scene)
    blend_file = root/'BluffHouse_Characters.blend'
    render(scene,rig,table,root/'renders'/'wal',preview=bool(args.preview_directory))
    for images in baked:
        for img in images.values():
            img.filepath = '//exports/textures/'+Path(img.filepath).name
    assert bpy.ops.wm.save_as_mainfile(filepath=str(blend_file),relative_remap=False) == {'FINISHED'}
    if not args.preview_directory:
        export(root/'exports'/'SK_CHR_WAL.fbx',rig,meshes)


if __name__ == '__main__':
    main()
