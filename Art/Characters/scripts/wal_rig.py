from math import atan2, cos, exp, radians, sin, sqrt

import bpy
from mathutils import Quaternion, Vector

from wal_geometry import EYE_CENTER, EYE_SEAT, EYE_SIZE, FINGERS, arm, finger, leg, smoothstep


SHAPE_KEYS = ('SK_Blink_L','SK_Blink_R','SK_BrowRaise_L','SK_BrowRaise_R',
              'SK_Smile','SK_Viseme_AA','SK_Viseme_EE','SK_Viseme_OO')
BREATH = 'ANIM_CHR_WAL_IdleBreath'
ELIMINATION = 'ANIM_CHR_WAL_Elimination52'
EAR_TWITCH = 'ANIM_CHR_WAL_EarTwitch'


def skeleton(collection):
    data = bpy.data.armatures.new('RIG_CHR_WAL')
    rig = bpy.data.objects.new(data.name,data)
    collection.objects.link(rig)
    rig.show_in_front = True
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    assert bpy.ops.object.mode_set(mode='EDIT') == {'FINISHED'}

    def add(name, head, tail, parent=None):
        bone = data.edit_bones.new('JNT_'+name)
        bone.head, bone.tail = head,tail
        if parent:
            bone.parent = data.edit_bones['JNT_'+parent]

    add('Root',(0,0,0),(0,-.18,0))
    add('Pelvis',(0,.065,.746),(0,.048,.830),'Root')
    add('Spine_01',(0,.048,.830),(0,.055,1.007),'Pelvis')
    add('Spine_02',(0,.055,1.007),(0,.056,1.171),'Spine_01')
    add('Chest',(0,.056,1.171),(0,.042,1.339),'Spine_02')
    add('Neck',(0,.042,1.339),(0,.027,1.427),'Chest')
    add('Head',(0,.027,1.427),(0,.053,1.795),'Neck')
    add('Jaw',(0,-.066,1.469),(0,-.216,1.383),'Head')
    for sign,side in ((1,'L'),(-1,'R')):
        def named(name):
            return name+'_'+side

        shoulder,elbow,wrist,palm = arm(sign)
        add(named('Clavicle'),(.057*sign,.047,1.318),shoulder,'Chest')
        add(named('UpperArm'),shoulder,elbow,named('Clavicle'))
        add(named('LowerArm'),elbow,wrist,named('UpperArm'))
        add(named('WristTwist'),Vector(elbow).lerp(Vector(wrist),.62),wrist,named('LowerArm'))
        add(named('Hand'),wrist,palm,named('LowerArm'))
        for digit in FINGERS:
            points = finger(sign,digit)
            parent = named('Hand')
            for i in range(3):
                name = named(f'{digit}_{i+1:02}')
                add(name,points[i],points[i+1],parent)
                parent = name
        hip,knee,ankle,toe = leg(sign)
        add(named('Thigh'),hip,knee,'Pelvis')
        add(named('Calf'),knee,ankle,named('Thigh'))
        add(named('Foot'),ankle,toe,named('Calf'))
        add(named('Toe'),toe,(sign*.265,-.230,.057),named('Foot'))
        x,y,z = EYE_CENTER
        y += EYE_SEAT
        add(named('Eye'),(sign*x,y,z),(sign*x,y-.055,z),'Head')
        add(named('Ear_01'),(sign*.213,.026,1.577),(sign*.245,.016,1.592),'Head')
        add(named('Ear_02'),(sign*.245,.016,1.592),(sign*.270,.009,1.603),named('Ear_01'))
    assert bpy.ops.object.mode_set(mode='OBJECT') == {'FINISHED'}
    assert len(data.bones) == 62
    return rig


def bind(obj, surface, rig):
    groups = {}
    for i, (co, label, weights) in enumerate(zip(surface.vertices,surface.labels_by_vertex,surface.weights)):
        weights = weights.copy()
        for side in ('L','R'):
            bone = 'JNT_LowerArm_'+side
            if label == 'Forearm_'+side and bone in weights:
                # 腕侧可供单独旋转，过渡区随前臂保持形体。
                twist = max(0,min(.62,(1.03-co[2])/.18)) * weights[bone]
                weights[bone] -= twist
                weights['JNT_WristTwist_'+side] = twist
        kept = [(name,value) for name,value in sorted(weights.items(),key=lambda pair:-pair[1])[:4] if value>.0001]
        total = sum(value for name,value in kept)
        assert total > 0, (obj.name,i)
        for name,value in kept:
            assert name in rig.data.bones, name
            if name not in groups:
                groups[name] = obj.vertex_groups.new(name=name)
            groups[name].add([i],value/total,'REPLACE')
    obj.parent = rig
    obj.modifiers.new('WAL_Skin','ARMATURE').object = rig


def expressions(obj, surface):
    assert all(mod.type=='ARMATURE' for mod in obj.modifiers)
    obj.shape_key_add(name='Basis',from_mix=False)
    for name in SHAPE_KEYS:
        key = obj.shape_key_add(name=name,from_mix=False)
        key.value = 0.0
        for i, (co,label) in enumerate(zip(surface.vertices,surface.labels_by_vertex)):
            x,y,z = co
            dx,dy,dz = 0,0,0
            if name.startswith('SK_Blink_') and i in surface.lids and surface.lids[i][0]==name[-1]:
                _,strength,target = surface.lids[i]
                ex,ey,ez = EYE_CENTER
                ex *= 1 if name[-1]=='L' else -1
                aw,depth,ah = EYE_SIZE
                dz = (target-z)*strength
                radius = ((x-ex)/aw)**2+((z+dz-ez)/ah)**2
                if radius<1:
                    dy = min(0,ey-depth*sqrt(1-radius)-.005-y)*strength
            elif name.startswith('SK_BrowRaise_'):
                sign = 1 if name[-1]=='L' else -1
                if label=='Brow_'+name[-1]:
                    dz = .008+.023*sin(min(1,max(0,(abs(x)-.036)/.16))*3.14159)
                    dy = -.003
                elif label=='Face' and sign*x>0:
                    fade = exp(-((x-.109*sign)/.063)**2-((z-1.681)/.028)**2)*smoothstep((-y-.094)/.105)
                    dz = .022*fade
            elif name=='SK_Smile':
                if label.startswith(('Moustache_','WhiskerLock')):
                    t = max(0,min(1,(abs(x)-.035)/.14))
                    dz = .025*t*t
                    dx = .011*t*(1 if x>=0 else -1)
                elif label=='Face':
                    t = exp(-((abs(x)-.094)/.058)**2-((z-1.451)/.049)**2)*smoothstep((-y-.135)/.127)
                    dz = .026*t
                    dx = .011*t*(1 if x>=0 else -1)
            elif name.startswith('SK_Viseme_'):
                if label=='Face':
                    t = exp(-(x/.160)**4-((z-1.426)/.075)**2)*smoothstep((-y-.103)/.155)
                    opening,spread = {'AA':(.062,.08),'EE':(.015,.18),'OO':(.031,-.41)}[name[-2:]]
                    lower = smoothstep((1.455-z)/.028)
                    dz = opening*t*(.10-(.94*lower))
                    dx = x*spread*t
                    dy = (-.012 if name.endswith('OO') else .004)*t
                elif label=='MouthInterior':
                    opening,spread = {'AA':(.052,.10),'EE':(.012,.22),'OO':(.028,-.48)}[name[-2:]]
                    dz = -opening*.46 + (z-1.441)*opening*12
                    dx = x*spread
                    dy = -.008 if name.endswith('OO') else 0
            if dx or dy or dz:
                key.data[i].co = (x+dx,y+dy,z+dz)


def reset_pose(rig):
    for bone in rig.pose.bones:
        bone.rotation_mode = 'QUATERNION'
        bone.rotation_quaternion = (1,0,0,0)
        bone.location = (0,0,0)


def turn(rig, name, degrees, axis=(1,0,0)):
    bone = rig.pose.bones['JNT_'+name]
    local = bone.bone.matrix_local.to_3x3().transposed() @ Vector(axis)
    bone.rotation_quaternion @= Quaternion(local,radians(degrees))


def move(rig, name, delta):
    bone = rig.pose.bones['JNT_'+name]
    bone.location = bone.bone.matrix_local.to_3x3().transposed() @ Vector(delta)


def seated(rig, lean=0):
    reset_pose(rig)
    move(rig,'Pelvis',(0,.048,-.222))
    turn(rig,'Spine_01',lean)
    for side,sign in (('L',1),('R',-1)):
        turn(rig,'Thigh_'+side,-74)
        turn(rig,'Calf_'+side,72)
        turn(rig,'UpperArm_'+side,-5*sign,(0,1,0))
        turn(rig,'LowerArm_'+side,-36+lean*.20 if side=='L' else -39+lean*.20)
        turn(rig,'Hand_'+side,4 if side=='L' else 9)
        for digit in FINGERS:
            for n,angle in ((1,7),(2,12),(3,11)):
                turn(rig,f'{digit}_{n:02}_{side}',-angle)


def table_pose(rig):
    """以腕部目标定位双手，审阅用的坐姿保持纯 FK。"""
    seated(rig,8)
    move(rig,'Pelvis',(0,.056,-.222))
    turn(rig,'Head',-4)
    turn(rig,'Head',-5,(0,0,1))
    def aim(bone, direction, twist=0):
        direction = direction.normalized()
        rotation = (bone.tail-bone.head).normalized().rotation_difference(direction)
        matrix = (Quaternion(direction,radians(twist)) @ rotation @ bone.matrix.to_quaternion()).to_matrix().to_4x4()
        matrix.translation = bone.head
        bone.matrix = matrix
        bpy.context.view_layer.update()

    for side,sign in (('L',1),('R',-1)):
        upper,lower,hand = [rig.pose.bones['JNT_'+n+'_'+side] for n in ('UpperArm','LowerArm','Hand')]
        bpy.context.view_layer.update()
        resting = side=='R'
        target = Vector((.369*sign,-.411,.832) if resting else (.476,-.409,.847))
        shoulder = upper.head.copy()
        axis = target-shoulder
        d = min(axis.length,(upper.length+lower.length)*.997)
        axis.normalize()
        target = shoulder+axis*d
        a = (upper.length**2+d*d-lower.length**2)/(2*d)
        h = sqrt(max(0,upper.length**2-a*a))
        outward = Vector((sign*.97,.03,-.28))
        outward = (outward-axis*outward.dot(axis)).normalized()
        elbow = shoulder+axis*a+outward*h
        aim(upper,elbow-shoulder)
        aim(lower,target-elbow)
        direction = Vector((.46,-1,-.05) if resting else (-.48,-1,-.10)).normalized()
        aim(hand,direction,0 if resting else 81*sign)
        if resting:
            dorsal = hand.matrix.to_3x3() @ hand.bone.matrix_local.to_3x3().transposed() @ Vector((0,1,0))
            dorsal = (dorsal-direction*dorsal.dot(direction)).normalized()
            up = (Vector((0,0,1))-direction*direction.z).normalized()
            angle = atan2(dorsal.cross(up).dot(direction),dorsal.dot(up))
            matrix = (Quaternion(direction,angle) @ hand.matrix.to_quaternion()).to_matrix().to_4x4()
            matrix.translation = hand.head
            hand.matrix = matrix
            bpy.context.view_layer.update()
        for digit in FINGERS:
            for n,angle in ((1,7),(2,14),(3,11)):
                turn(rig,f'{digit}_{n:02}_{side}',angle*(1 if resting else -1.4))


def make_action(rig, name, frames, pose, active):
    anim = rig.animation_data_create()
    anim.action = None
    reset_pose(rig)
    for frame in frames:
        pose(frame)
        for name_part in active:
            bone = rig.pose.bones['JNT_'+name_part]
            bone.keyframe_insert('rotation_quaternion',frame=frame,group=bone.name)
            bone.keyframe_insert('location',frame=frame,group=bone.name)
    action = anim.action
    action.name = name
    action.use_fake_user = True
    anim.action = None
    reset_pose(rig)
    return action


def animations(rig):
    bpy.context.scene.render.fps = 30
    def breath(frame):
        phase = (frame-1)/126
        swell = .5-.5*cos(phase*6.28318530718)
        reset_pose(rig)
        turn(rig,'Spine_02',.40*swell)
        turn(rig,'Chest',.79*swell)
        move(rig,'Clavicle_L',(0,0,.0031*swell))
        move(rig,'Clavicle_R',(0,0,.0031*swell))

    idle = make_action(rig,BREATH,(1,17,33,49,64,80,96,112,127),breath,
                       ('Spine_02','Chest','Clavicle_L','Clavicle_R'))
    full = [bone.name.removeprefix('JNT_') for bone in rig.pose.bones]
    def fall(frame):
        angle = {1:0,8:13,16:52,25:52}[frame]
        seated(rig,angle)

    elimination = make_action(rig,ELIMINATION,(1,8,16,25),fall,full)

    def twitch(frame):
        reset_pose(rig)
        for side,sign in (('L',1),('R',-1)):
            turn(rig,'Ear_01_'+side,sign*8*sin((frame-1)/9*6.28318530718),(0,0,1))
            turn(rig,'Ear_02_'+side,-sign*5*sin((frame-1)/9*6.28318530718),(0,0,1))

    ears = make_action(rig,EAR_TWITCH,(1,3,5,7,10),twitch,
                       ('Ear_01_L','Ear_02_L','Ear_01_R','Ear_02_R'))
    # 使用 NLA 的三个同名片段导出，主文件以中性姿态打开。
    for action in (idle,elimination,ears):
        track = rig.animation_data.nla_tracks.new()
        track.name = action.name
        strip = track.strips.new(action.name,1,action)
        strip.name = action.name
        track.mute = True
    return (idle,elimination,ears)
