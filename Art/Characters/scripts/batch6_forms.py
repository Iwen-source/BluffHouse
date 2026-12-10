"""六款角色的体块比例、四边面基础与物种头部。"""

from dataclasses import dataclass
import math
from mathutils import Vector

import m2a_wal_body_limbs as wal
from m1_wal_blockout import interpolate
from build_wal_ref_v2 import mesh_object, trees

TAU=math.tau
FRONT=Vector((0,-1,0))
Surface=wal.Surface


@dataclass(frozen=True)
class Form:
    code: str
    species: str
    height: float
    heads: float
    leg: float
    shoulder: float
    wrist: float
    hand: float
    ribs: float
    waist: float
    pelvis: float
    forearm: float
    depth: float
    neck: float
    eye_x: float
    eye_t: float

    @property
    def crown(self):
        return 1.718 if self.species=="LNX" else self.height

    @property
    def head_height(self):
        return self.height/self.heads

    @property
    def chin(self):
        return self.crown-self.head_height


FORMS=(
    Form("CH02_HIP","HIP",1.88,3.70,.475,1.300,.950,.302,1.04,1.10,.99,.98,1.04,1.05,.425,.643),
    Form("CH03_GRY","GRY",1.85,4.40,.692,1.247,.916,.252,.58,.49,.58,.60,.58,.59,.267,.662),
    Form("CH04_RAV","RAV",1.78,4.30,.643,1.255,.860,.244,.61,.52,.59,.57,.61,.69,.282,.676),
    Form("CH05_STG","STG",1.98,4.50,.764,1.418,1.012,.247,.70,.57,.65,.61,.64,.66,.298,.667),
    Form("CH06_BDG","BDG",1.56,3.50,.420,1.003,.752,.280,.88,.77,.77,.95,.78,.80,.323,.638),
    Form("CH07_LNX","LNX",1.74,4.10,.616,1.174,.841,.229,.64,.49,.71,.59,.58,.62,.334,.628),
)

# 高度比例、横向半径、Y 轴心、前深、后深、方圆指数；首尾与颈环、颅顶接合。
HEADS={
 "HIP":((.055,.43,-.02,.45,.36,2.35),(.136,.57,-.11,.53,.43,2.78),
        (.238,.672,-.20,.58,.47,3.61),(.356,.703,-.23,.64,.50,3.78),
        (.482,.671,-.21,.65,.50,3.62),(.601,.60,-.12,.55,.55,2.87),
        (.714,.55,-.036,.41,.56,2.52),(.816,.49,.032,.31,.49,2.38),
        (.912,.346,.059,.26,.344,2.20),(.984,.085,.066,.090,.087,2.04)),
 "GRY":((.052,.275,.007,.34,.29,2.20),(.134,.335,-.019,.42,.35,2.25),
        (.244,.405,-.10,.59,.39,2.40),(.355,.422,-.15,.87,.41,2.57),
        (.466,.408,-.18,.92,.43,2.65),(.564,.390,-.13,.73,.47,2.48),
        (.665,.417,-.040,.53,.51,2.33),(.758,.401,.032,.41,.45,2.25),
        (.869,.318,.078,.32,.33,2.16),(.984,.077,.085,.09,.09,2.0)),
 "RAV":((.051,.28,.028,.31,.31,2.22),(.161,.319,-.006,.35,.38,2.24),
        (.291,.374,-.05,.39,.44,2.25),(.403,.391,-.08,.43,.44,2.28),
        (.542,.402,-.07,.45,.46,2.32),(.664,.421,-.039,.44,.48,2.32),
        (.775,.401,.013,.402,.44,2.19),(.871,.29,.055,.295,.37,2.14),
        (.984,.076,.067,.079,.078,2.0)),
 "STG":((.052,.280,.010,.31,.31,2.22),(.160,.314,-.032,.38,.33,2.41),
        (.266,.373,-.11,.58,.39,2.54),(.365,.400,-.146,.72,.424,2.62),
        (.460,.420,-.174,.76,.455,2.59),(.570,.433,-.129,.63,.486,2.45),
        (.688,.460,-.044,.47,.50,2.29),(.798,.431,.029,.385,.446,2.19),
        (.900,.310,.049,.300,.338,2.16),(.984,.078,.056,.08,.085,2.0)),
 "BDG":((.055,.405,-.021,.43,.39,2.42),(.150,.462,-.06,.479,.46,2.70),
        (.270,.507,-.11,.57,.50,2.91),(.376,.509,-.13,.64,.50,3.03),
        (.485,.485,-.11,.65,.52,2.84),(.590,.50,-.06,.524,.52,2.63),
        (.700,.473,.011,.444,.503,2.55),(.810,.414,.047,.36,.454,2.32),
        (.918,.278,.07,.258,.289,2.15),(.984,.075,.071,.077,.077,2.0)),
 "LNX":((.053,.285,-.005,.31,.30,2.22),(.147,.35,-.04,.39,.366,2.43),
        (.252,.469,-.092,.473,.419,2.58),(.366,.524,-.101,.56,.463,2.52),
        (.493,.501,-.083,.555,.465,2.43),(.607,.472,-.061,.463,.47,2.32),
        (.710,.456,-.007,.41,.467,2.29),(.808,.394,.034,.357,.429,2.16),
        (.915,.26,.054,.257,.292,2.10),(.984,.074,.066,.08,.087,2.00)),
}


def limit(x):
    return min(1.,max(0.,x))


def lerp(a,b,t):
    return a+(b-a)*t


def linear(rows,z):
    for (lo,a),(hi,b) in zip(rows,rows[1:]):
        if z<=hi:
            return lerp(a,b,limit((z-lo)/(hi-lo)))
    return rows[-1][1]


def trunk(s):
    """保留宽肩袖孔拓扑，降低光滑躯干截面的冗余环数。"""
    fine=list(interpolate(wal.LOWER+wal.SHOULDER[1:]+wal.NECK[1:],6))
    shoulder_in=(len(wal.LOWER)-1)*6
    neck_in=shoulder_in+(len(wal.SHOULDER)-1)*6
    lower=fine[:shoulder_in+1:3]
    start=len(lower)-1
    end=start+len(wal.SHOULDER)-1
    rows=lower+fine[shoulder_in+6:neck_in+1:6]+fine[neck_in+2::2]
    centers=(12,36)
    loops=[]
    neck={}
    for i,row in enumerate(rows):
        rim=[]
        for j in range(48):
            if start<i<end and any(abs(j-c)<3 for c in centers):
                rim.append(None)
                continue
            x,y,z=wal.torso_point(row,j)
            if i>=end:
                z=row[0]
            idx=s.vertex((x,y,z))
            rim.append(idx)
            if i>=end:
                neck[idx]=(row[0],j)
        loops.append(rim)
    for i,(a,b) in enumerate(zip(loops,loops[1:])):
        for j in range(48):
            if start<=i<end and any(c-3<=j<c+3 for c in centers):
                continue
            k=(j+1)%48
            s.faces.append((a[j],a[k],b[k],b[j]))
    slots={}
    for side,c in zip((1,-1),centers):
        a,b=start,end
        lo,hi=c-3,c+3
        ids=[(a,j) for j in range(lo,hi)]+[(i,hi) for i in range(a,b)]
        ids += [(b,j) for j in range(hi,lo,-1)]+[(i,lo) for i in range(b,a,-1)]
        angles=[math.atan2(side*(j-c)/3,(i-(a+b)/2)/((b-a)/2)) for i,j in ids]
        slots[side]=([loops[i][j] for i,j in ids],angles)
    return loops[0],slots,loops[-1],neck


def archetype(source, limb_start, neck, form):
    """使用共享关节布线重定各款骨量，保留 CC0 指缝、甲缘和腕桥。"""
    zmap=((0,0),(.105,form.leg*.232),(.280,form.leg*.610),(.437,form.leg),
          (.518,lerp(form.leg,form.shoulder,.115)),(.91,lerp(form.leg,form.shoulder,.57)),
          (1.282,form.shoulder),(1.391,form.chin-.038),(1.43,form.chin))
    seam_y=.030
    scale_knots=((0,form.pelvis*.86),(.30,form.pelvis),(.50,form.pelvis),
                 (.72,form.waist),(.93,form.ribs),(1.29,form.ribs),
                 (1.43,form.neck))
    result=[]
    for i,p in enumerate(source.points):
        x,y,z=p
        limb=i>=limb_start
        chest=linear(scale_knots,z)
        # 胸腰曲线在肩袖之间连续过渡，四肢保留各自厚度。
        ax=abs(x)
        width_bound=.392
        tx=ax*chest if ax<=width_bound else width_bound*chest+(ax-width_bound)*form.forearm
        tz=linear(zmap,z)
        if limb and z<1.115:
            rz=linear(((.486,form.wrist-form.hand-.012),(.910,form.wrist),
                       (1.115,linear(zmap,1.115))),z)
            blend=1-wal.smoothstep((z-1.013)/.102)
            tz=lerp(tz,rz,blend)
        depth=lerp(form.depth,form.forearm,wal.smoothstep((ax-.36)/.24))
        ty=y*depth
        if not limb and y<0:
            flatten={"HIP":.0,"GRY":.37,"RAV":.32,"STG":.34,"BDG":.13,"LNX":.24}[form.species]
            ty*=1-flatten*wal.bell(z,.691,.173)*wal.smoothstep((.486-ax)/.130)
        # 深部腹、胸和骨盆保持实际厚度，表面风格通过低频体块塑形。
        if -y>.11 and .48<z<1.25 and ax<.43:
            chest_fold=wal.bell(ax,.21,.12)*wal.bell(z,1.11,.10)
            ty-=.018*chest_fold if form.species in ("HIP","BDG") else .010*chest_fold
            if form.species=="LNX":
                ty-=.028*wal.bell(ax,.151,.095)*wal.bell(z,1.124,.075)
        if limb:
            swing={"HIP":.071,"GRY":.055,"RAV":.070,"STG":.064,"BDG":.078,"LNX":.141}
            tx+=swing[form.species]*wal.smoothstep((1.223-z)/.267)
        if i in neck:
            level,j=neck[i]
            angle=j*TAU/48
            t=limit((level-1.326)/(1.413-1.326))
            u=wal.smoothstep(t)
            neck_scale=form.neck
            neck_x=(.101 if form.species in ("GRY","RAV","LNX") else .138)*neck_scale/.72
            xx=neck_x*math.sin(angle)
            ny=seam_y-.155*neck_scale*math.cos(angle)
            tx=lerp(tx,abs(xx),u)
            ty=lerp(ty,ny,u)
            tz=lerp(linear(zmap,1.326),form.chin,t)
        result.append(Vector((math.copysign(tx,x),ty,tz)))
    return result


def body(form,raw,faces,col,material):
    source=Surface()
    waist,slots,seam,neck=trunk(source)
    wal.make_legs(source,waist)
    limb_start=len(source.points)
    hands=wal.add_hands(source,raw,faces)
    wal.make_arms(source,slots,hands)
    wal.soften_shoulder_joins(source)
    points=archetype(source,limb_start,neck,form)
    skin=Surface()
    skin.points=points
    nail_map={f:(j+1) for j,(_,_,_,start,stop) in enumerate(source.nails) for f in range(start,stop)}
    nail_ids=[]
    for i,face in enumerate(source.faces):
        skin.faces.append(face)
        nail_ids.append(nail_map.get(i,0))
    rim=seam
    skin.cap(rim,lift=-.004)
    obj=mesh_object(form.species+"_Continuous_Body",skin,col,material)
    obj["Hands"]="Blender Studio Human Base Meshes v1.4.1 / Hand - Stylized / CC0"
    fit=obj.data.attributes.new("tailor_torso","BOOLEAN","FACE")
    for f in obj.data.polygons:
        fit.data[f.index].value=all(i<limb_start for i in f.vertices)
    attr=obj.data.attributes.new("nail_id","INT","FACE")
    for i,value in enumerate(nail_ids):
        attr.data[i].value=value
    for side in (1,-1):
        group=obj.vertex_groups.new(name="CC0_Hand_"+("L" if side>0 else "R"))
        group.add(source.zones[f"hand_{side:+d}"],1,"REPLACE")
    cuff={side:sum((points[i] for i in data[0]),Vector())/len(data[0])
          for side,data in hands.items()}
    return obj,[skin.points[i] for i in rim],cuff


def ellipsoid(name,center,dimensions,col,mat,segments=20,rows=8,orientation=None,shape=1.0):
    s=Surface()
    center=Vector(center)
    last=None
    for j in range(rows):
        phi=lerp(-1.437,1.437,j/(rows-1))
        points=[]
        for k in range(segments):
            a=TAU*k/segments
            p=Vector((dimensions[0]*math.cos(phi)*wal.signed_power(math.sin(a),shape),
                      dimensions[1]*math.cos(phi)*wal.signed_power(math.cos(a),shape),
                      dimensions[2]*math.sin(phi)))
            points.append(center+(orientation@p if orientation is not None else p))
        rim=s.ring(points)
        if last is None:
            s.cap(rim)
        else:
            s.bridge(last,rim)
        last=rim
    s.cap(last)
    return mesh_object(name,s,col,mat)


def face_depth(form,t,x,a):
    g=wal.bell
    h=form.head_height
    u=abs(x)/h
    f=max(0,math.cos(a))**.58
    eye=form.eye_t+.075*(u-form.eye_x)
    muzzle={"HIP":.118,"GRY":.085,"RAV":.034,"STG":.084,"BDG":.106,"LNX":.127}[form.species]
    eye_width=.140 if form.species=="HIP" else .114
    socket=.189*g(u,form.eye_x,eye_width)*g(t,eye,.077)
    brow=.154*g(u,form.eye_x+.013,eye_width+.044)*g(t,eye+.084,.055)
    cheek=.104*g(u,.40,.119)*g(t,.39,.142)
    muzzle_bulge=muzzle*g(u,.144 if form.species!="HIP" else .29,.159)*g(t,.454,.101)
    count=.22 if form.species=="HIP" else .167
    nose_tip=.098*g(u,count if form.species=="HIP" else .023,.135)*g(t,.515,.053)
    nostril=(.111 if form.species=="HIP" else .087)*g(u,.253 if form.species=="HIP" else .094,.042)*g(t,.514+.024*u,.021)
    lip_z=.294+.145*u-.17*u*u
    lip=.060*g(u,.18,.228)*g(t,lip_z,.017)
    chin=.043*g(u,.122,.17)*g(t,lip_z-.043,.043)
    lid=.035*g(u,form.eye_x,.136)*g(t,eye-.070,.019)
    if form.species=="BDG":
        brow*=1.28
        cheek*=.77
    if form.species=="RAV":
        muzzle_bulge*=.43
        nose_tip=nostril=lip=0
    return h*f*(socket+nostril+lip-brow-cheek-muzzle_bulge-nose_tip-chin-lid)


def skull(form,rim,col,mat):
    h=form.head_height
    s=Surface()
    # 分件保持可独立拆 UV；颈环共边，两个内部封盖向相反方向收进。
    last=s.ring(rim)
    s.cap(last,lift=.005)
    join_form=(0,.28,.050,.40,.33,2.12)
    profiles=[*interpolate((join_form,*HEADS[form.species]),2 if form.species=="LNX" else 3)][1:]
    for row in profiles:
        t,rx,cy,front,back,power=row
        z=form.chin+t*h
        points=[]
        for j in range(48):
            a=TAU*j/48
            sine,cosine=math.sin(a),math.cos(a)
            ex=rx*wal.signed_power(sine,2/power)*h
            # 眼窝横向均匀取样，在吻部两侧保留颊部硬转折。
            if cosine>0:
                ex=lerp(ex,rx*h*sine,.56*cosine)
                if form.species in ("GRY","STG","BDG"):
                    ex*=1-.21*wal.bell(t,.410,.104)*cosine**2
            ey=h*(cy-(front if cosine>=0 else back)*wal.signed_power(cosine,2/power))
            ey+=face_depth(form,t,ex,a)
            pose=Vector((ex,ey,z))
            influence=wal.smoothstep(t/.165)
            last_point=Vector((rim[j].x,rim[j].y,z))
            points.append(last_point.lerp(pose,influence))
        ring=s.ring(points)
        s.bridge(last,ring)
        last=ring
    s.cap(last,lift=form.crown-z)
    return mesh_object(form.species+"_Head_Sculpt",s,col,mat)


def fore(tree,x,z,fallback=None):
    hit,*_=tree.ray_cast(Vector((x,-2,z)),-FRONT,3.0)
    if hit is None and fallback is None:
        raise RuntimeError(f"前投影无采样 {x:.4f} {z:.4f}")
    return hit.y if hit is not None else fallback


def eye(form,side,tree,col,mat):
    # 瞳区以极浅浮雕接在眼球内，按眼窝曲面控制眼内体积。
    s=Surface()
    h=form.head_height
    px=form.eye_x*h
    z=form.chin+form.eye_t*h
    sx=.116*h if form.species=="HIP" else .119*h
    sz=(.051 if form.species in ("BDG","LNX","GRY") else .062)*h
    previous=None
    eye_rows=((.17,.005),(.70,.006),(.91,.006),(1,.008),
              (.94,.015),(.74,.024),(.46,.028),(.31,.033),(.23,.029),(.14,.021),(.07,.019))
    for r,d in eye_rows:
        points=[]
        for j in range(24):
            a=TAU*j/24
            ux=px+math.cos(a)*sx*r
            height=z+math.sin(a)*sz*r+(ux-px)*(.21 if form.species!="HIP" else .13)
            y=fore(tree,side*ux,height)
            points.append((side*ux,y-d-(.002 if form.species=="LNX" else 0),height))
        ring=s.ring(points)
        if previous is None:
            s.cap(ring)
        else:
            s.bridge(previous,ring)
        previous=ring
    s.cap(previous)
    label="L" if side>0 else "R"
    return mesh_object(form.species+"_Eye_"+label,s,col,mat)


def tube(name,controls,col,mat,segments=16,sub=3,groove=0,fixed=False):
    """按变截面截面放样，分离的折面内侧保持闭合。"""
    source=Surface()
    rows=list(interpolate([(i,*r) for i,r in enumerate(controls)],sub))
    loops=[]
    for i,(_,x,y,z,w,d) in enumerate(rows):
        pos=Vector((x,y,z))
        a=Vector(rows[max(0,i-1)][1:4])
        b=Vector(rows[min(len(rows)-1,i+1)][1:4])
        tangent=(Vector(rows[-1][1:4])-Vector(rows[0][1:4])).normalized() if fixed else (b-a).normalized()
        across=tangent.cross(Vector((0,1,0))).normalized()
        forward=across.cross(tangent)
        coords=[]
        for k in range(segments):
            pv=TAU*k/segments
            u,v=math.sin(pv),math.cos(pv)
            folds=min(groove,.41*d)*v**2 if v<0 else 0
            coords.append(pos+across*w*u+forward*(d*v+folds*max(0.,1-.23*math.cos(i*.44))))
        loops.append(source.ring(coords))
    for a,b in zip(loops,loops[1:]):
        source.bridge(a,b)
    source.cap(loops[0])
    source.cap(loops[-1])
    return mesh_object(name,source,col,mat)


def side_surface(tree,side,y,z):
    p,*_=tree.ray_cast(Vector((side*1.5,y,z)),Vector((-side,0,0)),1.5)
    return abs(p.x) if p is not None else None


def ears(form,tree,col,mat):
    h=form.head_height
    shape=form.species
    if shape=="RAV":
        return
    for side in (1,-1):
        label="L" if side==1 else "R"
        t={"HIP":.822,"GRY":.766,"STG":.751,"BDG":.789,"LNX":.692}[shape]
        rz=form.chin+h*t
        ry={"HIP":.094,"GRY":.088,"STG":.093,"BDG":.069,"LNX":.051}[shape]
        bx=side_surface(tree,side,ry,rz)+.008
        if shape in ("HIP","BDG"):
            head=form.crown
            size=.043 if shape=="HIP" else .046
            rows=((bx,ry,rz,.006,.006),
                  (bx+size*.20,ry+.001,lerp(rz,head,.34),size*.52,.012),
                  (bx+size*.39,ry+.007,lerp(rz,head,.57),size*.63,.017),
                  (bx+size*.40,ry+.010,lerp(rz,head,.80),size*.40,.011),
                  (bx+size*.36,ry+.013,head-.006,.005,.005))
        elif shape=="GRY":
            rows=((bx,ry,rz,.007,.007),(bx+.021,ry+.027,rz+.018,.032,.013),
                  (bx+.040,ry+.051,rz+.009,.038,.014),
                  (bx+.057,ry+.074,rz-.046,.032,.012),
                  (bx+.062,ry+.104,rz-.109,.023,.010),
                  (bx+.069,ry+.123,rz-.142,.005,.004))
        elif shape=="STG":
            rows=((bx,ry,rz,.006,.006),(bx+.035,ry+.024,rz+.016,.030,.014),
                  (bx+.084,ry+.043,rz+.025,.038,.011),
                  (bx+.135,ry+.062,rz+.035,.025,.008),
                  (bx+.174,ry+.079,rz+.041,.003,.003))
        else:
            rows=((bx,ry,rz,.007,.008),(bx+.023,ry+.015,rz+.024,.044,.017),
                  (bx+.047,ry+.025,rz+.068,.045,.013),
                  (bx+.060,ry+.036,rz+.107,.029,.010),
                  (bx+.072,ry+.045,form.height-.035,.010,.006),
                  (bx+.085,ry+.044,form.height-.002,.002,.002))
        r=[(side*x,y,z,w,d) for x,y,z,w,d in rows]
        tube(shape+"_Ear_"+label,r,col,mat,segments=16 if shape=="LNX" else 20,sub=2 if shape=="LNX" else 3,groove=.0035 if shape!="HIP" else .0046,fixed=True)
        if shape=="LNX":
            for j in range(3):
                z=form.chin+h*.445-j*.037
                x=.143-j*.008
                y=fore(tree,side*x,z,-.160)-.014
                inward=(side*x,y,z,.008,.005)
                mid=(side*(x+.047),y+.004,z-.020,.017,.012)
                dip=(side*(x+.096),y+.023,z-.043-j*.004,.010,.007)
                end=(side*(x+.133-j*.009),y+.036,z-.051-j*.005,.002,.002)
                tube(f"LNX_Cheek_Ruff_{label}_{j+1}",(inward,mid,dip,end),col,mat,segments=12,sub=2)


def beak(form,tree,col,mat):
    h=form.head_height
    z=form.chin+h*.485
    root=fore(tree,0,z)-.028
    # 两瓣喙保持折线分隔，上缘宽后窄，钩尖越过下缘。
    top=((0,root+.004,z+.030,.066,.043),
         (0,root-.030,z+.038,.064,.042),(0,root-.076,z+.036,.055,.036),
         (0,root-.126,z+.028,.044,.029),(0,root-.181,z+.013,.028,.021),
         (0,root-.221,z-.011,.015,.016),(0,root-.234,z-.028,.005,.008))
    lower=((0,root-.010,z-.039,.060,.019),(0,root-.043,z-.040,.052,.018),
           (0,root-.092,z-.039,.041,.014),(0,root-.144,z-.035,.030,.009),
           (0,root-.193,z-.032,.012,.004))
    # 钳口轮廓以水平环放样，横截面厚度沿嘴尖递减。
    for name,profile in (("Upper",top),("Lower",lower)):
        surf=Surface()
        last=None
        for _,x,y,z,w,d in interpolate([(i,*r) for i,r in enumerate(profile)],3):
            coords=[]
            for i in range(24):
                a=TAU*i/24
                cos=math.cos(a)
                verts=(x+w*math.sin(a),y,z+d*(cos if cos>0 else .61*cos))
                coords.append(verts)
            rim=surf.ring(coords)
            if last is None:
                surf.cap(rim)
            else:
                surf.bridge(last,rim)
            last=rim
        surf.cap(last)
        mesh_object("RAV_Beak_"+name,surf,col,mat)


def antlers(form,tree,col,mat):
    for side in (1,-1):
        label="L" if side>0 else "R"
        cx,cy=.100,.050
        hit,*_=tree.ray_cast(Vector((side*cx,cy,3)),Vector((0,0,-1)),1.5)
        # 主梁与两条叉各有独立的连续走线，交叉位置用共边缝合。
        controls=((cx,cy,hit.z+.019,.015),
                  (.148,.061,1.998,.024),(.211,.083,2.025,.024),
                  (.275,.106,2.050,.019),(.347,.117,2.078,.015),
                  (.425,.102,2.102,.010),(.488,.066,2.132,.002))
        data=list(interpolate([(i,*p) for i,p in enumerate(controls)],4))
        surf=Surface()
        rings=[]
        n=20
        holes=((6,10,4,8), (11,15,4,8))
        for r,(_,x,y,z,d) in enumerate(data):
            u=Vector(data[min(r+1,len(data)-1)][1:4])-Vector(data[max(r-1,0)][1:4])
            u.x*=side
            axis=u.normalized()
            a=axis.cross(Vector((0,1,0))).normalized()
            if a.z<0:
                a=-a
            b=a.cross(axis)
            coords=[Vector((side*x,y,z))+d*(a*math.sin(i*TAU/n)+b*math.cos(i*TAU/n))
                    for i in range(n)]
            rings.append([None if any(lo<r<hi and start<j<end for lo,hi,start,end in holes)
                          else surf.vertex(p) for j,p in enumerate(coords)])
        for i,(a,b) in enumerate(zip(rings,rings[1:])):
            for j in range(n):
                if any(lo<=i<hi and start<=j<end for lo,hi,start,end in holes):
                    continue
                k=(j+1)%n
                surf.faces.append((a[j],a[k],b[k],b[j]))
        surf.cap(rings[0])
        surf.cap(rings[-1])
        for branch,(lo,hi,start,end) in enumerate(holes):
            loop=[rings[lo][j] for j in range(start,end)]+[rings[i][end] for i in range(lo,hi)]
            loop+=[rings[hi][j] for j in range(end,start,-1)]+[rings[i][start] for i in range(hi,lo,-1)]
            center=sum((surf.points[j] for j in loop),Vector())/len(loop)
            dx=side*(.004 if branch==0 else .013)
            dest=Vector((center.x+dx,center.y-.062 if branch==0 else center.y+.032,2.1478 if branch==0 else 2.134))
            normal=(dest-center).normalized()
            for i,t in enumerate((.18,.39,.65,.85,1)):
                blend=1-t*.933
                mid=center.lerp(dest,t)
                if i>0:
                    mid.x+=side*.007*math.sin(math.pi*t)
                points=[]
                for j in loop if i==0 else root:
                    q=surf.points[j]-center
                    q-=normal*q.dot(normal)*t
                    points.append(mid+q*blend)
                if i==0:
                    root=loop
                ring=surf.ring(points)
                surf.bridge(loop,ring)
                loop=ring
            surf.cap(loop)
        # 鹿角最高点用于身高审计，精确限高只调整角尖几毫米。
        maximum=max(p.z for p in surf.points)
        for p in surf.points:
            if p.z>2.126:
                p.z=2.126+(p.z-2.126)*((2.150-2.126)/(maximum-2.126))
        mesh_object("STG_Antler_"+label,surf,col,mat)
