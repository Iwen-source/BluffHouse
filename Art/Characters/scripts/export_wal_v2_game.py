"""将签字的 WAL 彩模降面并绑定游戏骨骼，输出 FBX 与验收姿态。"""

import argparse
from collections import Counter
from itertools import combinations
import math
from pathlib import Path
import shutil
import sys

import bmesh
import bpy
from mathutils import Quaternion, Vector, Matrix
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0,str(Path(__file__).resolve().parent))
import texture_wal_ref_v2 as color
import m2a_wal_body_limbs as base
from wal_rig import SHAPE_KEYS, reset_pose, turn, move


STEM = "CH01_WAL_v2"
SKIN = "SM_CHR_WAL_RigSkin"
SIDE = ((1,"L"),(-1,"R"))
FINGERS = ("Thumb","Index","Middle","Ring","Little")
RATIOS = {"WAL_Fur_Asymmetric_Mantle":.46,"WAL_Wide_Belt":.43,
          "WAL_Sailor_Cap":.30,"WAL_Tankard_Staves":.29}
NAMES = ("apose","table_pose","slump52")


def activate(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def rig_skin():
    """拆除颈口封盖并焊接签字文件中坐标完全一致的颈环。"""
    body = bpy.data.objects["WAL_Body_Hands"]
    head = bpy.data.objects["WAL_Head_Sculpt"]
    parts = (body,head)
    materials = list(dict.fromkeys(m for obj in parts for m in obj.data.materials))
    points, faces, records = [], [], []
    tags = {}
    cut_count = base.RING+(base.RING//4)**2
    seam = [v.co for v in head.data.vertices[:base.RING]]
    body_points = {tuple(v.co):v.index for v in body.data.vertices}
    if any(tuple(p) not in body_points for p in seam):
        raise RuntimeError("签字资产的颈环无法逐点对齐")
    joint = {i:body_points[tuple(p)] for i,p in enumerate(seam)}
    ids = body.data.attributes["wal_nail_id"].data
    for obj,polygons,label in ((body,body.data.polygons[:-cut_count],"Torso"),
                               (head,head.data.polygons[cut_count:],"Skull")):
        # 保留沿缝的 UV 与材质槽，仅合并位置相同的颈环。
        mesh = obj.data
        remap = joint.copy() if obj==head else {}
        for poly in polygons:
            for i in poly.vertices:
                if i not in remap:
                    remap[i] = len(points)
                    points.append(mesh.vertices[i].co.copy())
            faces.append(tuple(remap[i] for i in poly.vertices))
            records.append((obj,poly))
        tags[label] = set(remap.values())
        if obj==body:
            joint = {i:remap[index] for i,index in joint.items()}
            for g in obj.vertex_groups:
                tags[g.name] = {remap[v.index] for v in mesh.vertices
                                if v.index in remap and any(w.group==g.index for w in v.groups)}
    mesh = bpy.data.meshes.new(SKIN)
    mesh.from_pydata(points,[],faces)
    mesh.update()
    assert not mesh.validate()
    new = bpy.data.objects.new(SKIN,mesh)
    bpy.data.collections["Body"].objects.link(new)
    for material in materials:
        mesh.materials.append(material)
    uv = mesh.uv_layers.new(name="UVMap").uv
    nails = mesh.attributes.new(name="wal_nail_id",type="INT",domain="FACE")
    for poly,(obj,src) in zip(mesh.polygons,records):
        poly.material_index = materials.index(obj.data.materials[src.material_index])
        poly.use_smooth = src.use_smooth
        source_uv = obj.data.uv_layers.active.uv
        nails.data[poly.index].value = ids[src.index].value if obj==body else 0
        for a,b in zip(poly.loop_indices,src.loop_indices):
            uv[a].vector = source_uv[b].vector
    for label,vertices in tags.items():
        new.vertex_groups.new(name=label).add(list(vertices),1,"REPLACE")
    for p in ("CC0 source","Wrist construction","Nails"):
        new[p] = body[p]
    for obj in parts:
        bpy.data.objects.remove(obj,do_unlink=True)
    return new


def nail_faces(mesh):
    attr = mesh.attributes["wal_nail_id"].data
    return {f.index:attr[f.index].value for f in mesh.polygons if attr[f.index].value}


def reduce(model):
    for obj in model:
        mesh = obj.data
        mesh.calc_loop_triangles()
        before = len(mesh.loop_triangles)
        modifier = obj.modifiers.new("WAL_Game_Reduction","DECIMATE")
        modifier.use_collapse_triangulate = True
        modifier.ratio = RATIOS.get(obj.name,.36 if "Iron" in obj.name or "Hanger" in obj.name else .50)
        if obj.name==SKIN:
            modifier.ratio = .592
            nail_labels = nail_faces(mesh)
            group = obj.vertex_groups.new(name="Protect_Fingers_And_Nails")
            hand = {g.index for g in obj.vertex_groups if g.name.startswith("hand_")}
            group.add([v.index for v in mesh.vertices if any(g.group in hand for g in v.groups)],.63,"REPLACE")
            group.add(list({i for f in nail_labels for i in mesh.polygons[f].vertices}),1,"REPLACE")
            modifier.vertex_group = group.name
            modifier.invert_vertex_group = True
            modifier.vertex_group_factor = 22
        activate(obj)
        assert bpy.ops.object.modifier_apply(modifier=modifier.name)=={"FINISHED"}
        if obj.vertex_groups.get("Protect_Fingers_And_Nails"):
            obj.vertex_groups.remove(obj.vertex_groups["Protect_Fingers_And_Nails"])
        obj.data.calc_loop_triangles()
        print(f"WAL_GAME_REDUCE {obj.name} input_tris={before} final_tris={len(obj.data.loop_triangles)}",flush=True)


def measure_refs(characters):
    source = (characters/"_thirdparty/blender_human_base_meshes/human-base-meshes-bundle-v1.4.1"
              /"human_base_meshes_bundle.blend")
    raw,faces = base.load_hand(source)
    original = base.Surface()
    waist,slots,belly,chin,chest = base.make_torso(original)
    crotch,feet = base.make_legs(original,waist)
    hands = base.add_hands(original,raw,faces)
    shoulders = base.make_arms(original,slots,hands)
    base.soften_shoulder_joins(original)
    p = original.points
    extreme = lambda ids, axis: [f(ids,key=lambda i:p[i][axis]) for f in (min,max)]
    result = {"head_top":[Vector((0,-.049,1.82))],"chin":[p[chin]],"belly":[p[belly]],"crotch":[p[crotch]],
              "shoulders":[p[i] for i in extreme(shoulders,0)],"chest":[p[i] for i in extreme(chest,0)],
              "head_width":[p[i] for i in extreme(original.zones["head"],0)]}
    for sign,side in SIDE:
        wrist,tip = hands[sign]
        result[f"wrist_{side}"] = [p[i] for i in wrist]
        result[f"tip_{side}"] = [p[tip]]
        result[f"foot_{side}"] = [p[i] for i in extreme(feet[sign],1)]
    return result


def measure(obj, refs):
    tree = color.clay.trees(obj)[2]
    q = {name:[tree.find_nearest(p)[0] for p in points] for name,points in refs.items()}
    ground = min(v.co.z for v in obj.data.vertices)
    crown = max(v.co.z for v in obj.data.vertices)
    width = lambda n: abs(q[n][1].x-q[n][0].x)
    paired = {}
    for sign,side in SIDE:
        wrist = sum(q[f"wrist_{side}"],Vector())/len(q[f"wrist_{side}"])
        hand = (q[f"tip_{side}"][0]-wrist).length
        elbow = Vector((sign*base.ELBOW.x,base.ELBOW.y,base.ELBOW.z))
        shoulder = Vector((sign*base.ACROMION.x,base.ACROMION.y,base.ACROMION.z))
        arm = (shoulder-elbow).length+(elbow-wrist).length+hand
        pa,pb = q[f"foot_{side}"]
        paired[side] = (arm,hand,abs(pb.y-pa.y))
    values = [crown-ground,crown-q["chin"][0].z,width("head_width"),width("shoulders"),width("chest"),
              q["belly"][0].z-ground,q["crotch"][0].z-ground]
    rows = []
    for i,(name,_,target) in enumerate(base.TARGETS):
        sides = [paired[s][i-7] for _,s in SIDE] if i>=7 else []
        actual = max(sides,key=lambda m:abs(m-target)) if sides else values[i]
        error = 100*abs(actual-target)/target
        row = f"WAL_GAME_MEASURE {name} actual={actual:.6f} target={target:.6f} error={error:.3f}%"
        if sides:
            row += f" L={sides[0]:.6f} R={sides[1]:.6f}"
        rows.append(row)
        print(row,flush=True)
        if error>=2:
            raise RuntimeError(f"M0 比例超出容差 {name}")
    if abs(ground)>2e-6:
        raise RuntimeError(f"脚底偏离原点 {ground}")
    bpy.context.scene["WAL_GAME_MEASURE"] = "\n".join(rows)
    return q


DIGITS = (
    ((.600,.017,.766),(.575,.029,.735),(.539,.047,.700),(.515,.068,.656)),
    ((.623,.011,.712),(.622,.024,.644),(.624,.048,.592),(.625,.095,.526)),
    ((.674,.018,.704),(.680,.030,.628),(.684,.056,.566),(.689,.106,.503)),
    ((.721,.012,.710),(.733,.027,.640),(.740,.062,.580),(.747,.108,.520)),
    ((.754,.009,.724),(.776,.019,.663),(.792,.047,.615),(.803,.092,.559)),
)


def armature(scene, measured):
    col = bpy.data.collections.new("Rig")
    scene.collection.children.link(col)
    data = bpy.data.armatures.new("RIG_CHR_WAL_v2")
    rig = bpy.data.objects.new(data.name,data)
    col.objects.link(rig)
    rig.show_in_front = True
    data.display_type = "OCTAHEDRAL"
    activate(rig)
    bpy.ops.object.mode_set(mode="EDIT")

    def add(name,head,tail,parent=None):
        bone = data.edit_bones.new("JNT_"+name)
        bone.head,bone.tail = head,tail
        if parent:
            bone.parent = data.edit_bones["JNT_"+parent]
            bone.use_connect = (bone.parent.tail-bone.head).length<1e-6
        return bone

    add("Root",(0,0,0),(0,-.17,0))
    add("Hips",(0,.075,.467),(0,.080,.715),"Root")
    add("Spine",(0,.080,.715),(0,.078,.871),"Hips")
    add("Spine_02",(0,.078,.871),(0,.071,1.045),"Spine")
    add("Chest",(0,.071,1.045),(0,.080,1.273),"Spine_02")
    add("Neck",(0,.080,1.273),(0,.031,1.403),"Chest")
    add("Head",(0,.031,1.403),(0,-.048,1.745),"Neck")
    add("Jaw",(0,-.065,1.476),(0,-.253,1.365),"Head")
    add("Hat",(0,-.024,1.771),(0,-.024,1.874),"Head")
    add("Tankard",(-.522,.372,.545),(-.522,.372,.674),"Hips")
    for sign,side in SIDE:
        def side_name(n):
            return f"{n}_{side}"

        def mirror(p):
            return (sign*p[0],p[1],p[2])

        shoulder = mirror(base.ACROMION)
        elbow = mirror(base.ELBOW)
        wrist = sum(measured[side_name("wrist")],Vector())/len(measured[side_name("wrist")])
        add(side_name("Eye"),mirror((.126,-.186,1.649)),mirror((.126,-.245,1.649)),"Head")
        add(side_name("Clavicle"),mirror((.068,.081,1.277)),shoulder,"Chest")
        add(side_name("UpperArm"),shoulder,elbow,side_name("Clavicle"))
        add(side_name("LowerArm"),elbow,wrist,side_name("UpperArm"))
        add(side_name("UpperArmTwist"),Vector(shoulder).lerp(Vector(elbow),.50),elbow,side_name("UpperArm"))
        add(side_name("ForearmTwist"),Vector(elbow).lerp(wrist,.59),wrist,side_name("LowerArm"))
        add(side_name("Hand"),wrist,mirror((.677,.013,.714)),side_name("LowerArm"))
        for label,points in zip(FINGERS,DIGITS):
            parent = side_name("Hand")
            for i,(start,end) in enumerate(zip(points,points[1:]),1):
                name = side_name(f"{label}_{i:02}")
                add(name,mirror(start),mirror(end),parent)
                parent = name
        hip = mirror((.246,-.028,.411))
        knee = mirror((.270,-.021,.241))
        ankle = mirror((.289,-.006,.111))
        toe = mirror((.298,-.162,.052))
        add(side_name("Thigh"),hip,knee,"Hips")
        add(side_name("Calf"),knee,ankle,side_name("Thigh"))
        add(side_name("Foot"),ankle,toe,side_name("Calf"))
        add(side_name("Toe"),toe,mirror((.299,-.242,.051)),side_name("Foot"))
    bpy.ops.object.mode_set(mode="OBJECT")
    assert len(rig.data.bones)==62
    return rig


def smooth(x):
    p = max(0.,min(1.,x))
    return p*p*(3-2*p)


def blend(a,b,t):
    result = {k:(1-t)*v for k,v in a.items()}
    for k,v in b.items():
        result[k] = result.get(k,0)+t*v
    return result


def single(name):
    return {name:1.0}


def torso_weights(z):
    bands = ((.703,"Hips"),(.867,"Spine"),(1.000,"Spine_02"),(1.185,"Chest"),
             (1.282,"Chest"),(1.378,"Head"))
    for (lo,a),(hi,b) in zip(bands,bands[1:]):
        if z<=hi:
            return blend(single(a),single(b),smooth((z-lo)/(hi-lo)))
    return single("Head")


def finger_weights(p,side,forced=None):
    x,y,z = p
    point = Vector((abs(x),y,z))
    choices = []
    for digit,points in zip(FINGERS,DIGITS):
        if forced and forced!=digit:
            continue
        coords = list(map(Vector,points))
        for i,(a,b) in enumerate(zip(coords,coords[1:])):
            axis = b-a
            u = (point-a).dot(axis)/axis.length_squared
            foot = a+axis*max(0,min(1,u))
            choices.append(((foot-point).length_squared,digit,i,u))
    _,digit,i,u = min(choices)
    label = f"{digit}_{i+1:02}_{side}"
    if forced:
        return single(f"{forced}_03_{side}")
    if i==0 and u<.46:
        return blend(single(f"Hand_{side}"),single(label),smooth((u+.10)/.56))
    if i>0 and u<.25:
        return blend(single(f"{digit}_{i:02}_{side}"),single(label),smooth((u+.25)/.50))
    if i<2 and u>.75:
        return blend(single(label),single(f"{digit}_{i+2:02}_{side}"),smooth((u-.75)/.50))
    return single(label)


def body_weights(p, flag, nail, eye):
    x,y,z = p
    side = "L" if x>=0 else "R"
    a = abs(x)
    if eye:
        return single("Eye_"+eye)
    if z>1.40:
        jaw = .32*smooth((1.485-z)/.116)*smooth((-y-.075)/.18)
        return blend(single("Head"),single("Jaw"),jaw)
    if (flag and z<.81) or nail:
        return finger_weights(p,side,nail)
    core = torso_weights(z)
    if z<.554:
        toe = smooth((-y-.143)/.080)*smooth((.159-z)/.12)
        leg = blend(single("Foot_"+side),single("Toe_"+side),toe)
        leg = blend(leg,single("Calf_"+side),max(0,min(1,(z-.068)/.115)))
        leg = blend(leg,single("Thigh_"+side),max(0,min(1,(z-.114)/.24)))
        hip_start = .279-.060*smooth((y-.036)/.170)
        return blend(leg,core,max(0,min(1,(z-hip_start)/(.554-hip_start))))
    if .802<z<1.355:
        # 腋窝在高处向胸侧过渡，躯干与前臂之间的空气层不混绑。
        edge = .523-.154*smooth((z-1.045)/.160)+.070*smooth((z-1.272)/.087)
        spread = .030+.098*smooth((z-1.041)/.150)
        arm = max(smooth((a-edge)/spread),float(flag))
        arm *= 1-.82*smooth((z-1.205)/.115)
        if arm:
            lower = smooth((1.175-z)/.126)
            wrist = smooth((.946-z)/.109)
            upper = blend(single("UpperArm_"+side),single("UpperArmTwist_"+side),
                      .25*smooth((1.256-z)/.101))
            forearm = blend(single("LowerArm_"+side),single("ForearmTwist_"+side),
                        .38*smooth((1.015-z)/.069))
            limb = blend(upper,forearm,lower)
            return blend(core,blend(limb,single("Hand_"+side),wrist),arm)
    return core


def collect_skin(skin):
    for side in ("L","R"):
        obj=bpy.data.objects["WAL_Eye_"+side]
        obj.vertex_groups.new(name="EyeSource_"+side).add(list(range(len(obj.data.vertices))),1,"REPLACE")
    activate(skin)
    for side in ("L","R"):
        bpy.data.objects["WAL_Eye_"+side].select_set(True)
    assert bpy.ops.object.join()=={"FINISHED"}
    return [o for o in bpy.context.scene.objects if o.type=="MESH"]


def morphs(skin):
    assert not skin.modifiers
    skin.shape_key_add(name="Basis",from_mix=False)
    for name in SHAPE_KEYS:
        key = skin.shape_key_add(name=name,from_mix=False)
        move_count = 0
        for v in skin.data.vertices:
            x,y,z = v.co
            side = "L" if x>=0 else "R"
            eye = skin.vertex_groups.get("EyeSource_"+side)
            is_eye = any(g.group==eye.index for g in v.groups)
            f = smooth((-y-.114)/.127)
            dz = dy = dx = 0.0
            if name.startswith("SK_Blink") and side==name[-1]:
                center = 1.649+.13*(abs(x)-.127)
                if is_eye:
                    dz = (center-z)*.890
                elif z>1.578:
                    lids = math.exp(-((abs(x)-.128)/.092)**4-((z-center)/.049)**2)*f
                    dz = (center-z)*lids*.65
            elif name.startswith("SK_BrowRaise") and side==name[-1] and not is_eye:
                g = math.exp(-((abs(x)-.129)/.089)**2-((z-1.692)/.026)**2)*f
                g *= smooth((1.717-z)/.030)
                dy,dz = -.002*g,.016*g
            elif name=="SK_Smile" and not is_eye:
                g = math.exp(-((abs(x)-.143)/.088)**2-((z-1.422)/.045)**2)*f
                dx,dy,dz = math.copysign(.009*g,x),-.005*g,.024*g
            elif name.startswith("SK_Viseme") and not is_eye:
                g = math.exp(-(x/.190)**4-((z-1.421)/.069)**2)*f
                amt,spread = {"AA":(.040,.10),"EE":(.014,.16),"OO":(.024,-.28)}[name[-2:]]
                dz = amt*g*(.12-.91*smooth((1.468-z)/.060))
                dy,dx = (-.013 if name.endswith("OO") else .003)*g,spread*x*g
            if abs(dx)+abs(dy)+abs(dz)>1e-6:
                key.data[v.index].co = (x+dx,y+dy,z+dz)
                move_count += 1
        print(f"WAL_GAME_KEY {name} moved_vertices={move_count}",flush=True)
        assert move_count>8


def bind(model,skin,rig):
    pins = {g.index for g in skin.vertex_groups if g.name.startswith("hand_")}
    eyes = {skin.vertex_groups[f"EyeSource_{s}"].index:s for _,s in SIDE}
    labels = {}
    for i,tag in nail_faces(skin.data).items():
        for index in skin.data.polygons[i].vertices:
            labels[index] = FINGERS[(tag-1)%5]
    body_groups = []
    for v in skin.data.vertices:
        eye = next((eyes[g.group] for g in v.groups if g.group in eyes),None)
        body_groups.append(body_weights(v.co,any(g.group in pins for g in v.groups),
                                        labels.get(v.index),eye))
    for obj in model:
        name = obj.name
        world = obj.matrix_world.copy()
        obj.parent = rig
        obj.matrix_parent_inverse = Matrix.Identity(4)
        obj.matrix_world = world
        groups = {}
        for k,v in enumerate(obj.data.vertices):
            p = world @ v.co
            if obj==skin:
                values = body_groups[k]
            elif "Fur_" in name:
                values=single("Chest")
            elif "Bracer" in name:
                values=single("LowerArm_"+name[-1])
            elif "Sailor" in name:
                values=single("Hat")
            elif "Tankard" in name and "Hanger" not in name:
                values=single("Tankard")
            elif "Mustache" in name or "Tusk" in name:
                values=single("Head")
            else:
                values=single("Hips")
            keep = [(g,w) for g,w in sorted(values.items(),key=lambda row:-row[1])[:4] if w>.0005]
            total = sum(w for _,w in keep)
            assert total>0
            for g,w in keep:
                if g not in groups:
                    groups[g] = obj.vertex_groups.new(name="JNT_"+g)
                groups[g].add([k],w/total,"REPLACE")
        mod = obj.modifiers.new("WAL_Humanoid_Skin","ARMATURE")
        mod.object = rig
        mod.use_deform_preserve_volume = False
        obj.scale = (1,1,1)
    root = bpy.data.objects.get("WAL_Tankard_Detachable")
    if root:
        bpy.data.objects.remove(root,do_unlink=True)
    # 挂点骨驱动独立物件，可用物件组整体显隐。
    for name in ("Acc_Hat","Prop_Tankard"):
        bpy.data.collections[name]["Unity visibility"] = "Toggle renderers in this module"


def pose(rig,skin,mode):
    reset_pose(rig)
    for key in SHAPE_KEYS:
        skin.data.shape_keys.key_blocks[key].value = 0
    if mode=="apose":
        bpy.context.view_layer.update()
        return
    move(rig,"Hips",(0,.025,-.143) if mode=="table_pose" else (0,.045,0))
    for sign,side in SIDE:
        turn(rig,"Thigh_"+side,-62 if mode=="table_pose" else -12)
        turn(rig,"Calf_"+side,48 if mode=="table_pose" else 12)
        turn(rig,"Foot_"+side,-1 if mode=="table_pose" else -25)
        if mode=="table_pose":
            turn(rig,"UpperArm_"+side,-10 if side=="R" else 0)
            turn(rig,"UpperArm_"+side,sign*10,(0,0,1))
            if side=="R":
                turn(rig,"UpperArm_R",1,(0,1,0))
                turn(rig,"Hand_R",-8)
            turn(rig,"LowerArm_"+side,-34 if side=="R" else -29)
            turn(rig,"Hand_"+side,sign*8,(0,0,1))
            for i,digit in enumerate(FINGERS):
                for j in range(1,4):
                    turn(rig,f"{digit}_{j:02}_{side}",(4 if i==0 else (8 if side=="R" else 5))+(j-1)*2)
        else:
            turn(rig,"UpperArm_"+side,0)
            turn(rig,"UpperArm_"+side,0,(0,1,0))
            turn(rig,"LowerArm_"+side,0)
    if mode=="table_pose":
        turn(rig,"Spine",5)
        turn(rig,"Head",-4,(0,0,1))
        skin.data.shape_keys.key_blocks["SK_BrowRaise_L"].value = .83
        skin.data.shape_keys.key_blocks["SK_Smile"].value = .72
    else:
        for name,value in (("Hips",25),("Spine",6),("Spine_02",10),("Chest",11)):
            turn(rig,name,value)
        for side in ("L","R"):
            skin.data.shape_keys.key_blocks["SK_Blink_"+side].value = 1
    bpy.context.view_layer.update()
    points,_ = evaluated(skin,bpy.context.evaluated_depsgraph_get())
    floor = min(points[v.index].z for v in skin.data.vertices if v.co.z<.093)
    delta = (0,.025,-.143-floor) if mode=="table_pose" else (0,.045,-floor)
    move(rig,"Hips",delta)
    bpy.context.view_layer.update()


def evaluated(obj,graph):
    view = obj.evaluated_get(graph)
    mesh = view.to_mesh()
    points = [view.matrix_world @ v.co for v in mesh.vertices]
    mesh.calc_loop_triangles()
    tris = [tuple(t.vertices) for t in mesh.loop_triangles]
    view.to_mesh_clear()
    return points,tris


def pose_audit(model,mode,strict=True):
    graph = bpy.context.evaluated_depsgraph_get()
    tables = []
    self_total = crosses = 0
    stretched = 0
    for obj in model:
        points,tris = evaluated(obj,graph)
        trim = []
        for tri in tris:
            p,q,r = (points[i] for i in tri)
            middle = (p+q+r)/3
            trim.extend(v.lerp(middle,.0005) for v in (p,q,r))
        tree = BVHTree.FromPolygons(trim,[(i,i+1,i+2) for i in range(0,len(trim),3)],
                                   all_triangles=True)
        overlaps = [(a,b) for a,b in tree.overlap(tree) if a<b]
        self_total += len(overlaps)
        if overlaps:
            for a,b in overlaps[:3]:
                print(f"WAL_GAME_POSE_SELF {mode} {obj.name} count={len(overlaps)} "
                      f"rest={tuple(round(f,3) for f in obj.data.vertices[tris[a][0]].co)} "
                      f"posed={tuple(round(f,3) for f in trim[3*a])}")
        strain = []
        # 闭眼键会主动压低眼球岛，仍参与穿插审计。拉伸阈值只量实际皮肤与佩戴件。
        lid_groups = {g.index for g in obj.vertex_groups if g.name.startswith("EyeSource_")}
        eyelids = {v.index for v in obj.data.vertices if any(g.group in lid_groups for g in v.groups)}
        for e in obj.data.edges:
            a,b = e.vertices
            length = (obj.data.vertices[a].co-obj.data.vertices[b].co).length
            if length>.007 and not (a in eyelids and b in eyelids):
                ratio = (points[a]-points[b]).length/length
                strain.append((ratio,tuple(round(f,3) for f in obj.data.vertices[a].co)))
        stretched += sum(r>1.90 or r<.31 for r,_ in strain)
        if strain and (max(strain)[0]>1.90 or min(strain)[0]<.31):
            print(f"WAL_GAME_POSE_STRAIN {mode} {obj.name} min={min(strain)} max={max(strain)}")
        tables.append((obj,tree,trim,tris))
    for (a,ta,points,triangles),(b,tb,_,_) in combinations(tables,2):
        hits = ta.overlap(tb)
        if hits:
            k=hits[0][0]
            print(f"WAL_GAME_POSE_CROSS {mode} {a.name}/{b.name} count={len(hits)} "
                  f"rest={tuple(round(f,3) for f in a.data.vertices[triangles[k][0]].co)} "
                  f"posed={tuple(round(f,3) for f in points[3*k])}")
            crosses += len(hits)
    print(f"WAL_GAME_POSE {mode} self_pairs={self_total} cross_pairs={crosses} "
          f"edges_outside_strain_range={stretched}",flush=True)
    if strict and (self_total or crosses or stretched):
        raise RuntimeError(f"姿态 {mode} 几何压力检查失败")
    return self_total,crosses,stretched


def build(characters):
    bpy.ops.wm.open_mainfile(filepath=str(characters/"CH01_WAL_v2_textured.blend"),load_ui=False)
    scene = bpy.context.scene
    scene.name = "WAL_V2_Game_Humanoid"
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.length_unit = "METERS"
    scene.unit_settings.scale_length = 1.0
    skin = rig_skin()
    model = [o for o in scene.objects if o.type=="MESH"]
    reduce(model)
    measures = measure(skin,measure_refs(characters))
    model = collect_skin(skin)
    color.geometry_audit(model)
    uv,*_,owners,basis = color.triangle_tables([(o,f.index,1) for o in model for f in o.data.polygons])
    color.check_uv(uv,"UV0_Game",owners)
    nails = Counter(nail_faces(skin.data).values())
    assert len(nails)==10 and all(n==40 for n in nails.values())
    print(f"WAL_GAME_NAILS ids={sorted(nails)} triangles_per_nail={[nails[i] for i in sorted(nails)]}")
    morphs(skin)
    rig = armature(scene,measures)
    bind(model,skin,rig)
    return scene,model,skin,rig


def check_rig(model,skin,rig):
    counts = Counter()
    for obj in model:
        names = {i:g.name for i,g in enumerate(obj.vertex_groups)}
        for v in obj.data.vertices:
            weights = [g.weight for g in v.groups if names[g.group] in rig.data.bones and g.weight>0]
            counts[len(weights)] += 1
            assert 1<=len(weights)<=4 and abs(sum(weights)-1)<1e-5,(obj.name,v.index)
        assert all(abs(k-1)<1e-6 for k in obj.scale)
    assert not any(a.animation_data and a.animation_data.drivers for a in
                   [rig,skin.data.shape_keys,*model])
    chest = rig.pose.bones["JNT_Chest"]
    reset_pose(rig)
    bpy.context.view_layer.update()
    initial = chest.matrix.to_quaternion()
    pose(rig,skin,"slump52")
    rotation = chest.matrix.to_quaternion() @ initial.inverted()
    assert abs(math.degrees(rotation.angle)-52)<.01
    print(f"WAL_GAME_RIG bones={len(rig.data.bones)} "
          f"weights_1_to_4={[counts[i] for i in range(1,5)]} drivers=0 "
          f"chest_slump_angle={math.degrees(rotation.angle):.4f}",flush=True)
    pose(rig,skin,"apose")


def store_review_frames(scene,rig,skin):
    scene.frame_start,scene.frame_end = 1,60
    for frame,name in zip((1,30,60),NAMES):
        scene.timeline_markers.new(name,frame=frame)
        scene.frame_set(frame)
        pose(rig,skin,name)
        for bone in rig.pose.bones:
            bone.keyframe_insert(data_path="rotation_quaternion",frame=frame,group=bone.name)
            bone.keyframe_insert(data_path="location",frame=frame,group=bone.name)
        for key in SHAPE_KEYS:
            skin.data.shape_keys.key_blocks[key].keyframe_insert(data_path="value",frame=frame)
    rig.animation_data.action.name = "WAL_Review_Poses"
    skin.data.shape_keys.animation_data.action.name = "WAL_Review_Expressions"
    scene.frame_set(1)


def table_props(scene,model):
    """坐姿审阅中的牌与坐凳临时入镜，不属于导出的角色。"""
    col = bpy.data.collections.new("Review_Only")
    scene.collection.children.link(col)
    graph = bpy.context.evaluated_depsgraph_get()
    points,faces = [],[]
    for obj in model:
        co,tri = evaluated(obj,graph)
        faces.extend(tuple(len(points)+i for i in f) for f in tri)
        points.extend(co)
    actor = BVHTree.FromPolygons(points,faces,all_triangles=True)

    def mat(name,c):
        m = bpy.data.materials.new(name)
        bsdf = next(n for n in m.node_tree.nodes if n.type=="BSDF_PRINCIPLED")
        bsdf.inputs["Base Color"].default_value = (*c,1)
        bsdf.inputs["Roughness"].default_value = .84
        return m

    def box(pos,extent,axes=None):
        origin = Vector(pos)
        axes = axes or (Vector((1,0,0)),Vector((0,1,0)),Vector((0,0,1)))
        d = [axis*(scale/2) for axis,scale in zip(axes,extent)]
        co = [origin+d[0]*x+d[1]*y+d[2]*z for x,y,z in
              ((-1,-1,-1),(1,-1,-1),(1,1,-1),(-1,1,-1),
               (-1,-1,1),(1,-1,1),(1,1,1),(-1,1,1))]
        polys = [(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)]
        return co,polys

    def display(name,data,material):
        vertices,polys = data
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(vertices,[],polys)
        obj = bpy.data.objects.new(name,mesh)
        col.objects.link(obj)
        mesh.materials.append(material)

    def cuts(data):
        return bool(actor.overlap(BVHTree.FromPolygons(*data)))

    wood = mat("Review_Stool",(.052,.042,.034))
    for top in (.270,.260,.249,.236):
        seat = box((0,.259,top-.017),(.475,.234,.034))
        posts = [box((x,y,(top-.034)/2),(.038,.038,top-.034))
                 for x,y in ((-.191,.178),(.191,.178),(-.191,.339),(.191,.339))]
        if not any(cuts(data) for data in [seat,*posts]):
            display("Review_Stool_Seat",seat,wood)
            for i,post in enumerate(posts):
                display(f"Review_Stool_Post_{i+1}",post,wood)
            break
    linen = mat("Review_Cards",(.69,.65,.53))
    back = mat("Review_Card_Back",(.074,.090,.108))
    a = Vector((.75,-.66,.03)).normalized()
    b = Vector((.20,.27,.94)).normalized()
    c = a.cross(b).normalized()
    b = c.cross(a).normalized()
    pivot = Vector((-.630,-.329,.755))
    for offset in (0,.006,.012,.018,.024,.030):
        cards = []
        for i in range(2):
            twist = Quaternion(c,math.radians(13*i))
            u,v = twist@a,twist@b
            center = pivot+u*.021+v*.034+i*(a*.010+c*.003)+Vector((0,-offset,0))
            cards.append((box(center,(.063,.088,.0018),(u,v,c)),center,u,v))
        if not any(cuts(card[0]) for card in cards):
            for i,(model_card,center,u,v) in enumerate(cards):
                display(f"Review_Card_{i+1}",model_card,linen)
                display(f"Review_Card_Back_{i+1}",
                        box(center-c*.001,(.054,.078,.0002),(u,v,c)),back)
            break
    return col


def render(scene,out,model):
    folder = out/"renders/wal_v2_rigged"
    folder.mkdir(parents=True,exist_ok=True)
    main = scene.camera
    properties = (main.location.copy(),main.rotation_euler.copy(),main.data.lens)
    views = {"table_pose":((-3.10,-3.00,1.16),(0,-.14,.85),52),
             "slump52":((3.46,-2.55,1.25),(0,-.32,.72),50)}
    for frame,name in zip((1,30,60),NAMES):
        scene.frame_set(frame)
        if name in views:
            position,target,lens = views[name]
            main.location = position
            main.rotation_euler = (Vector(target)-main.location).to_track_quat("-Z","Y").to_euler()
            main.data.lens = lens
        scene.render.filepath = str(folder/f"{STEM}_rig_{name}.png")
        props = table_props(scene,model) if name=="table_pose" else None
        bpy.ops.render.render(write_still=True)
        if props:
            for obj in list(props.objects):
                bpy.data.objects.remove(obj,do_unlink=True)
            bpy.data.collections.remove(props)
    main.location,main.rotation_euler,main.data.lens = properties
    scene.frame_set(1)


def stage_textures(characters,out):
    src = characters/"exports/wal_v2/textures"
    dst = out/"exports/wal_v2/textures"
    dst.mkdir(parents=True,exist_ok=True)
    for image in bpy.data.images:
        if image.source!="FILE":
            continue
        name = Path(image.filepath.replace(chr(92),"/")).name
        a,b = src/name,dst/name
        if a.resolve()!=b.resolve():
            shutil.copy2(a,b)
        image.filepath = "//exports/wal_v2/textures/"+name


def export_fbx(out,rig,model):
    folder = out/"exports/wal_v2"
    folder.mkdir(parents=True,exist_ok=True)
    path = folder/"SK_CHR_WAL_v2.fbx"
    activate(rig)
    for o in model:
        o.select_set(True)
    # FBX 的传统材质通道无法描述 URP 打包纹理。在 FBX 中把已存在的 Mask
    # 引用写到 ReflectionFactor，保留可回读路径；原生 Blend 保留完整通道节点。
    restore = []
    for m in bpy.data.materials:
        if not m.name.startswith("MAT_CHR_WAL_"):
            continue
        nodes = m.node_tree.nodes
        shader = next(n for n in nodes if n.type=="BSDF_PRINCIPLED")
        mask = next(n for n in nodes if n.type=="TEX_IMAGE" and n.label=="Mask")
        socket = shader.inputs["Metallic"]
        previous = socket.links[0].from_socket
        restore.append((m.node_tree,previous,socket))
        m.node_tree.links.new(mask.outputs["Color"],socket)
    try:
        result = bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,object_types={"MESH","ARMATURE"},
             axis_forward="-Z",axis_up="Y",apply_unit_scale=True,apply_scale_options="FBX_SCALE_ALL",
             bake_space_transform=False,use_mesh_modifiers=False,use_triangles=True,mesh_smooth_type="FACE",
             use_tspace=True,add_leaf_bones=False,use_armature_deform_only=False,embed_textures=False,
             path_mode="RELATIVE",bake_anim=False)
    finally:
        for tree,source,target in restore:
            tree.links.new(source,target)
    assert result=={"FINISHED"} and path.stat().st_size>0
    print(f"WAL_GAME_FBX {path} bytes={path.stat().st_size}",flush=True)
    return path


def read_fbx(path):
    from io_scene_fbx import parse_fbx
    scene,_ = parse_fbx.parse(str(path))
    objects = next(item for item in scene.elems if item.id==b"Objects")
    links = next(item for item in scene.elems if item.id==b"Connections")
    materials = {e.props[0] for e in objects.elems if e.id==b"Material"}
    textures = {}
    for item in objects.elems:
        if item.id==b"Texture":
            relative = next(e.props[0] for e in item.elems if e.id==b"RelativeFilename")
            textures[item.props[0]] = relative.decode().replace(chr(92),"/")
    linked = [(textures[c.props[1]],c.props[3].decode()) for c in links.elems
              if len(c.props)>3 and c.props[1] in textures and c.props[2] in materials]
    assert len(set(texture for texture,_ in linked))==6 and len(materials)==2,(textures,linked)
    for name,channel in sorted(set(linked)):
        assert (path.parent/name).is_file(),name
        print(f"WAL_GAME_FBX_TEXTURE channel={channel} path={name}")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    assert bpy.ops.import_scene.fbx(filepath=str(path),use_image_search=False,use_anim=False,
                                    ignore_leaf_bones=False)=={"FINISHED"}
    objs = list(bpy.context.scene.objects)
    meshes = [o for o in objs if o.type=="MESH"]
    rigs = [o for o in objs if o.type=="ARMATURE"]
    assert len(rigs)==1 and len(meshes)==17
    rig = rigs[0]
    assert len(rig.data.bones)==62 and all(abs(c-1)<1e-5 for o in objs for c in o.scale)
    assert all(m.data.materials and all(mat for mat in m.data.materials) for m in meshes)
    imported = {Path(i.filepath).name for i in bpy.data.images if i.source=="FILE" and Path(i.filepath).is_file()}
    assert imported=={Path(texture).name for texture,_ in linked}
    parents = {"Hips":"Root","Spine":"Hips","Spine_02":"Spine","Chest":"Spine_02","Neck":"Chest",
               "Head":"Neck","Jaw":"Head","Hat":"Head","Tankard":"Hips"}
    for _,side in SIDE:
        for name,parent in (("Clavicle","Chest"),("UpperArm",f"Clavicle_{side}"),
                            ("LowerArm",f"UpperArm_{side}"),("Hand",f"LowerArm_{side}"),
                            ("Thigh","Hips"),("Calf",f"Thigh_{side}"),
                            ("Foot",f"Calf_{side}"),("Toe",f"Foot_{side}"),("Eye","Head")):
            parents[f"{name}_{side}"] = parent
        for digit in FINGERS:
            parents[f"{digit}_01_{side}"] = f"Hand_{side}"
            for i in (2,3):
                parents[f"{digit}_{i:02}_{side}"] = f"{digit}_{i-1:02}_{side}"
    for child,parent in parents.items():
        assert rig.data.bones[f"JNT_{child}"].parent.name==f"JNT_{parent}"
    skin = next(o for o in meshes if o.data.shape_keys)
    keys = skin.data.shape_keys.key_blocks
    assert tuple(k.name for k in list(keys)[1:])==tuple(SHAPE_KEYS)
    for key in list(keys)[1:]:
        lengths = [(p.co-q.co).length for p,q in zip(key.data,keys[0].data)]
        nonzero = sum(x>1e-6 for x in lengths)
        assert nonzero>8
        print(f"WAL_GAME_FBX_KEY {key.name} changed={nonzero} delta_max={max(lengths):.6f}m")
    tris = 0
    for obj in meshes:
        obj.data.calc_loop_triangles()
        tris += len(obj.data.loop_triangles)
    assert 16000<=tris<=25000
    graph = bpy.context.evaluated_depsgraph_get()
    p,_ = evaluated(skin,graph)
    assert abs(min(v.z for v in p))<2e-5 and 1.79<max(v.z for v in p)<1.85
    color.geometry_audit(meshes)
    uv,*_,owners,basis = color.triangle_tables([(o,f.index,1) for o in meshes for f in o.data.polygons])
    color.check_uv(uv,"FBX_UV0",owners)
    print(f"WAL_GAME_FBX_REOPEN meshes={len(meshes)} tris={tris} bones={len(rig.data.bones)} "
          "shape_keys=8 nonunit_object_scales=0 texture_refs=6 missing_refs=0 material_slots_complete=1",
          flush=True)


def run(args):
    scene,model,skin,rig = build(args.characters)
    check_rig(model,skin,rig)
    for name in NAMES:
        pose(rig,skin,name)
        pose_audit(model,name)
    pose(rig,skin,"apose")
    stage_textures(args.characters,args.output_dir)
    scene.render.resolution_x,scene.render.resolution_y = 1600,2000
    scene.render.resolution_percentage = 40 if args.preview else 100
    scene.cycles.samples = 18 if args.preview else 40
    scene.view_settings.view_transform = "AgX"
    scene.render.filepath = "//renders/wal_v2_rigged/CH01_WAL_v2_rig_apose.png"
    store_review_frames(scene,rig,skin)
    activate(rig)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(args.output_dir/"CH01_WAL_v2_rigged.blend"),relative_remap=False)
    path = export_fbx(args.output_dir,rig,model)
    if not args.skip_render:
        render(scene,args.output_dir,model)
    read_fbx(path)


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--characters",type=Path,default=Path(__file__).resolve().parents[1])
    parser.add_argument("--output-dir",type=Path)
    parser.add_argument("--preview",action="store_true")
    parser.add_argument("--skip-render",action="store_true")
    parser.add_argument("--verify-fbx",type=Path)
    args=parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    args.characters=args.characters.resolve()
    args.output_dir=(args.output_dir or args.characters).resolve()
    if args.preview and args.output_dir==args.characters:
        parser.error("预览需要单独的输出目录")
    if args.verify_fbx:
        read_fbx(args.verify_fbx.resolve())
    else:
        run(args)
