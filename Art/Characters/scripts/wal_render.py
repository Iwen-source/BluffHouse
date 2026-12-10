from math import radians

import bpy
from mathutils import Vector

from wal_rig import reset_pose, table_pose


SHOTS = (
    ('wal_01_front_full.png',(0,-4.6,1.08),(0,-.035,.92),78,(1200,1500)),
    ('wal_02_side_full.png',(4.25,-.60,1.00),(0,0,.91),75,(1200,1500)),
    ('wal_03_head_3q_closeup.png',(.84,-2.07,1.68),(0,-.18,1.495),87,(1500,1250)),
    ('wal_04_hand_closeup.png',(.91,-1.38,1.125),(.663,-.116,.838),97,(1400,1250)),
    ('wal_05_table_view.png',(.21,-2.12,1.26),(0,-.51,1.046),34,(1600,1000)),
)


def color_lighting(scene):
    world = bpy.data.worlds.new('WAL_StudioWorld')
    world.use_nodes = True
    background = next(node for node in world.node_tree.nodes if node.type=='BACKGROUND')
    background.inputs['Color'].default_value = (.105,.142,.192,1)
    background.inputs['Strength'].default_value = .28
    scene.world = world
    scene.render.engine = 'BLENDER_EEVEE'
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Medium High Contrast'
    scene.view_settings.exposure = -.34
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGB'


def aim(obj, target):
    obj.rotation_euler = (Vector(target)-obj.location).to_track_quat('-Z','Y').to_euler()


def area(collection, name, location, target, power, rgb, size):
    light = bpy.data.lights.new(name,'AREA')
    light.energy,light.color,light.shape,light.size = power,rgb,'DISK',size
    obj = bpy.data.objects.new(name,light)
    collection.objects.link(obj)
    obj.location = location
    aim(obj,target)
    return obj


def material(name, color, roughness):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color,1)
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
    bsdf.inputs['Base Color'].default_value = (*color,1)
    bsdf.inputs['Roughness'].default_value = roughness
    return mat


def prop(collection,name,mat,location,scale,cylinder=False,rotate=0):
    if cylinder:
        bpy.ops.mesh.primitive_cylinder_add(vertices=80,location=location)
    else:
        bpy.ops.mesh.primitive_cube_add(location=location)
    obj = bpy.context.object
    obj.name = obj.data.name = name
    for group in list(obj.users_collection):
        group.objects.unlink(obj)
    collection.objects.link(obj)
    obj.scale = scale
    obj.rotation_euler.z = rotate
    obj.data.materials.append(mat)
    edge = obj.modifiers.new('Rounded_Edges','BEVEL')
    edge.width,edge.segments = .027,3
    obj.modifiers.new('Face_Normals','WEIGHTED_NORMAL')
    return obj


def setup(scene):
    stage = bpy.data.collections.new('WAL_Studio')
    table = bpy.data.collections.new('WAL_TableView')
    scene.collection.children.link(stage)
    scene.collection.children.link(table)
    color_lighting(scene)
    floor = material('WAL_StudioSlate',(.045,.054,.066),.85)
    prop(stage,'WAL_Backdrop',floor,(0,0,-.065),(22,22,.050))
    prop(stage,'WAL_Cyclorama',floor,(0,4.75,3.25),(12,.09,3.25))
    area(stage,'WAL_WarmKey',(-2.45,-3.15,3.80),(0,-.02,1.19),352,(1.0,.58,.31),2.46)
    area(stage,'WAL_CyanFill',(2.70,-2.15,2.45),(0,-.06,1.25),212,(.42,.76,1.0),2.52)
    area(stage,'WAL_Rim',(1.53,1.66,3.03),(0,.11,1.20),505,(1.0,.72,.42),1.58)
    area(stage,'WAL_EyeBounce',(-.62,-2.11,2.04),(0,-.23,1.60),25,(1.0,.83,.61),1.22)
    camera = bpy.data.objects.new('WAL_ReviewCamera',bpy.data.cameras.new('WAL_ReviewCamera'))
    stage.objects.link(camera)
    scene.camera = camera

    wood = material('WAL_TableWalnut',(.142,.058,.027),.58)
    felt = material('WAL_TableFelt',(.041,.069,.060),.86)
    trim = material('WAL_TableRim',(.086,.031,.014),.51)
    background = material('WAL_BarPlaster',(.031,.019,.016),.89)
    dark_wood = material('WAL_BackBarOak',(.032,.014,.007),.67)
    seat = material('WAL_ChairLeather',(.108,.035,.028),.58)
    card = material('WAL_CardStock',(.44,.34,.24),.72)
    card_ink = material('WAL_CardInk',(.073,.093,.082),.69)
    prop(table,'WAL_TableRail',trim,(0,-1.147,.696),(.665,.659,.042),True)
    prop(table,'WAL_TableTop',wood,(0,-1.147,.738),(.669,.665,.021),True)
    prop(table,'WAL_TableInsert',felt,(0,-1.147,.758),(.574,.567,.004),True)
    prop(table,'WAL_ChairBack',seat,(0,.394,.89),(.395,.067,.262))
    prop(table,'WAL_ChairSeat',seat,(0,.163,.481),(.37,.333,.038))
    prop(table,'WAL_BackWall',background,(0,1.65,1.90),(4.9,.08,1.95))
    for i in range(3):
        prop(table,'WAL_BackRail'+str(i),dark_wood,(0,1.525,.50+i*.38),(4.5,.040,.023))
    for i in range(6):
        prop(table,'WAL_BackStile'+str(i),dark_wood,(-2.35+.94*i,1.53,.77),(.025,.039,.74))
    prop(table,'WAL_Deck',card,(.20,-1.16,.773),(.035,.051,.009),rotate=radians(11))
    prop(table,'WAL_DeckBack',card_ink,(.20,-1.16,.784),(.031,.047,.002),rotate=radians(11))
    for i in range(3):
        x,y = -.23+.042*i,-1.61+.016*i
        angle = radians(-16+16*i)
        prop(table,'WAL_Card'+str(i),card,(x,y,.765+.003*i),(.032,.045,.002),rotate=angle)
        prop(table,'WAL_CardBack'+str(i),card_ink,(x,y,.768+.003*i),(.027,.040,.001),rotate=angle)
    area(table,'WAL_BackbarWash',(-.88,.70,1.75),(.15,1.48,1.09),54,(1,.55,.29),1.70)
    area(table,'WAL_TableAmber',(-1.20,-1.55,2.34),(-.12,-.16,1.09),124,(1,.49,.22),1.15)
    area(table,'WAL_TableTeal',(1.47,-1.00,1.82),(.27,-.16,1.00),53,(.26,.78,1),1.02)
    table.hide_render = True
    return table


def camera_shot(scene, index):
    name,location,target,lens,resolution = SHOTS[index]
    camera = scene.camera
    camera.location = location
    camera.data.lens = lens
    camera.data.clip_start = .05
    camera.data.clip_end = 300
    camera.data.sensor_width = 36
    scene.render.resolution_x,scene.render.resolution_y = resolution
    aim(camera,target)
    return name


def render(scene, rig, table, directory, preview=False):
    directory.mkdir(parents=True,exist_ok=True)
    scene.render.resolution_percentage = 46 if preview else 100
    for index in range(len(SHOTS)):
        path = directory/camera_shot(scene,index)
        scene.render.filepath = str(path)
        table.hide_render = index != 4
        bpy.data.lights['WAL_WarmKey'].energy = 265 if index==4 else 352
        bpy.data.lights['WAL_CyanFill'].energy = 132 if index==4 else 212
        if index == 4:
            table_pose(rig)
        else:
            reset_pose(rig)
        bpy.context.view_layer.update()
        result = bpy.ops.render.render(write_still=True)
        assert result == {'FINISHED'} and path.stat().st_size > 0, path
        print(f'WAL_RENDER {path.name} {path.stat().st_size} bytes',flush=True)
    table.hide_render = True
    bpy.data.lights['WAL_WarmKey'].energy = 352
    bpy.data.lights['WAL_CyanFill'].energy = 212
    reset_pose(rig)
    camera_shot(scene,0)
    scene.render.resolution_percentage = 100
