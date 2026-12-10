"""灰模服装剪裁、标志配件和独立实体收口。"""

import math
from mathutils import Vector
from mathutils.bvhtree import BVHTree

from batch6_forms import Surface, TAU, lerp, fore, ellipsoid, tube
from m1_wal_blockout import interpolate
from build_wal_ref_v2 import mesh_object, trees, shell
import m2a_wal_body_limbs as wal


def towards(trees_,x,z,fallback=-.20):
    hits=[fore(tree,x,z,2.) for tree in trees_]
    return min(hits) if min(hits)<1.5 else fallback


def fit(tree,a,z,center=(0,.025),outside=False):
    direction=Vector((math.sin(a),-math.cos(a),0))
    start=Vector((*center,z))
    q,*_=(tree.ray_cast(start+direction*.97,-direction,.97) if outside else
          tree.ray_cast(start,direction,.90))
    return q,direction


def tailored(form,tree,col,mat):
    """立体开襟样板，后片余长与褶势按身份定制。"""
    kind=form.species
    title={"HIP":"Double_Breasted_Waistcoat","GRY":"Swallowtail_Coat","RAV":"High_Collar_Cloak",
           "STG":"Evening_Tailcoat","BDG":"Work_Shirt","LNX":"High_Waist_Bodice"}[kind]
    base=form.leg+{"HIP":.182,"GRY":.080,"RAV":.061,"STG":.084,"BDG":.085,"LNX":.225}[kind]
    tails={"HIP":.0,"GRY":.260,"RAV":.360,"STG":.225,"BDG":.0,"LNX":.0}[kind]
    rows=9
    sections=[]
    for j in range(37):
        f=j/36
        p=[]
        for inner in (False,True):
            seq=range(rows) if not inner else range(rows-1,-1,-1)
            for k in seq:
                v=k/(rows-1)
                aperture={"HIP":.64,"GRY":.62,"RAV":.77,"STG":.54,"BDG":.47,"LNX":.31}[kind]
                opening=.060+aperture*v**2.7
                a=opening+(TAU-2*opening)*f
                c=math.cos(a)
                rear=max(0,-c)
                split=wal.bell(a,math.pi,.135) if kind in ("GRY","STG") else 0.
                low=base-tails*rear**(.70 if kind=="RAV" else 1.8)*(1-.53*split)
                if kind=="RAV":
                    low+=.020*rear*(math.cos(11*a)**2)
                high=form.shoulder-.038-.095*max(0,c)**2
                if kind=="RAV":
                    high+=.092*rear**.7
                if kind=="LNX":
                    high=form.shoulder-.072-.088*max(0,c)**2
                if kind=="BDG":
                    high=form.shoulder-.016-.063*max(0,c)**2
                slot=abs(math.sin(a))**5
                high-=slot*(.203 if kind!="LNX" else .135)
                z=lerp(low,high,v)
                anchor=max(form.leg+.057,z)
                q,direction=fit(tree,a,anchor)
                while q is None and anchor>form.leg+.075:
                    anchor-=.014
                    q,direction=fit(tree,a,anchor)
                if q is None:
                    raise RuntimeError(f"{kind} 服装腰线缺失 z={anchor:.3f}")
                q.z=z
                fall=wal.clamp((form.leg+.064-z)/max(.12,tails))
                folds=max(0.,math.cos(13*a+2*v))**3
                edge=wal.bell(f,.0,.047)+wal.bell(f,1,.047)
                pad=.035+.120*fall+(.009+.017*folds)*fall
                if not inner:
                    pad+=(.024 if kind in ("HIP","RAV") else .018)+.003*math.sin(math.pi*v)+.010*edge
                    pad+=.007*folds*math.sin(math.pi*v)**1.4
                    if kind=="RAV":
                        group=(.5+.5*math.cos(18*a+9*v))**2
                        pad+=.019*group*wal.bell(v,.83,.16)
                p.append(q+pad*direction)
        sections.append(p)
    return mesh_object(kind+"_"+title,shell(sections,False),col,mat)


def waistband(form,tree,col,mat):
    kind=form.species
    center=form.leg+(.114 if kind=="HIP" else .181)
    half=.054 if kind=="HIP" else .025
    boundary=((-.96,.010),(-1,.019),(-.91,.029),(-.70,.033),(-.53,.027),
              (-.30,.031),(0,.031),(.30,.031),(.53,.027),(.70,.033),(.91,.029),
              (1,.019),(.96,.010),(.60,.009),(0,.009),(-.60,.009))
    if kind=="LNX":
        boundary=boundary[::2]
    sections=[]
    for k,offset in boundary:
        points=[]
        for j in range(88 if kind=="HIP" else 32):
            a=TAU*j/(88 if kind=="HIP" else 32)
            # 腰封表面的鳄鱼皮压纹直接压入灰模网格，鳞块在不同排错开。
            z=center+half*k-.008*math.cos(a)
            q,direction=fit(tree,a,z)
            if q is None:
                q,direction=fit(tree,a,z,outside=True)
            texture=0
            if kind=="HIP" and offset>.022 and abs(k)<.69:
                sector=math.cos(18*a+math.pi*k/.31)
                texture=.023*wal.smoothstep((sector+.78)/1.56)
                texture*=.69+.31*abs(math.cos(k*7.2))
            points.append(q+(offset+texture+.009)*direction)
        sections.append(points)
    label="HIP_Embossed_Crocodile_Waist_Corset" if kind=="HIP" else "LNX_High_Waist_Sash"
    return mesh_object(label,shell(sections,True),col,mat)


def ribbon(name,spine,half_width,refs,col,mat,offset=.014):
    # 服装翻领和背带均是实体闭合片，前后贴合过渡可独立分 UV。
    s=Surface()
    rim=[]
    for i,(x,z) in enumerate(spine):
        u=i/(len(spine)-1)
        w=half_width(u) if callable(half_width) else half_width
        shape=[]
        for j in range(16):
            a=TAU*j/16
            v=math.sin(a)
            px=x+w*v
            pz=z
            y=fore(refs[0],px,pz,-.12)
            depth=offset+.007*(1+math.cos(a))+.003*abs(v)
            shape.append((px,y-depth,pz))
        rim.append(s.ring(shape))
    for a,b in zip(rim,rim[1:]):
        s.bridge(a,b)
    s.cap(rim[0])
    s.cap(rim[-1])
    return mesh_object(name,s,col,mat)


def lapels(form,refs,col,mat):
    h=form.shoulder
    for side in (1,-1):
        label="L" if side>0 else "R"
        if form.species=="HIP":
            xy=((.226,h-.029),(.196,h-.090),(.157,h-.135),(.113,h-.189),
                (.066,h-.259))
        elif form.species=="GRY":
            xy=((.124,h-.006),(.145,h-.073),(.121,h-.108),
                (.138,h-.140),(.095,h-.174),(.056,h-.246),(.024,h-.304))
        else:
            xy=((.123,h+.002),(.157,h-.069),(.141,h-.105),(.150,h-.132),
                (.102,h-.171),(.065,h-.221),(.042,h-.264))
        rows=[(side*x,z) for _,x,z in interpolate([(i,*p) for i,p in enumerate(xy)],2)]
        taper=lambda u:.003+.028*math.sin(math.pi*u)**.75
        ribbon(form.species+"_Folded_Lapel_"+label,rows,taper,refs,col,mat,offset=.086)


def buttons(form,refs,col,mat):
    low=form.leg+.210
    for side in (1,-1):
        for j in range(3):
            x=side*(.125-j*.008)
            z=low+j*.092
            y=towards(refs,x,z)-.018
            ellipsoid(f"HIP_Vest_Button_{side}_{j+1}",(x,y,z),(.018,.009,.018),col,mat,segments=12,rows=6)


def bow(form,refs,col,mat):
    z=form.shoulder+.058
    y=towards(refs,0,z)-.046
    ellipsoid("GRY_Bowtie_Knot",(0,y-.011,z),(.023,.024,.029),col,mat,segments=16,rows=7,shape=.74)
    for side in (1,-1):
        label="L" if side>0 else "R"
        # 外翼上缘抬起，下缘略放，结心处两道褶峰收窄。
        rows=((side*.026,y-.009,z,.016,.012),(side*.043,y-.005,z-.003,.022,.016),
              (side*.069,y+.002,z,.036,.020),(side*.095,y+.010,z+.003,.051,.016),
              (side*.125,y+.015,z+.007,.049,.013),(side*.132,y+.020,z+.009,.028,.005))
        tube("GRY_Bowtie_Pleat_"+label,rows,col,mat,segments=16,sub=2,groove=.004)


def torus(name,center,normal,r,t,col,mat,major=18,minor=8):
    surf=Surface()
    u=Vector(normal).normalized()
    ax=u.cross(Vector((0,0,1)) if abs(u.z)<.75 else Vector((0,1,0))).normalized()
    ay=u.cross(ax)
    c=Vector(center)
    rows=[]
    for i in range(major):
        a=TAU*i/major
        d=ax*math.cos(a)+ay*math.sin(a)
        rows.append(surf.ring([c+d*(r+t*math.cos(TAU*j/minor))+u*t*math.sin(TAU*j/minor)
                               for j in range(minor)]))
    for a,b in zip(rows,rows[1:]+rows[:1]):
        surf.bridge(a,b)
    return mesh_object(name,surf,col,mat)


def monocle(form,face,col,mat):
    h=form.head_height
    z=form.chin+h*form.eye_t
    x=form.eye_x*h
    r=.056
    y=min(fore(face,x,z,-.24),fore(face,x-.028,z-.018,-.24))-.070
    torus("RAV_Left_Monocle_Frame",(x,y,z),(0,-1,0),r,.007,col,mat,major=32)
    # 链节围绕同一轴线交替转向，预留贯穿孔隙。
    axis=Vector((.029,.038,-.156)).normalized()
    u=axis.cross(Vector((1,0,0))).normalized()
    v=axis.cross(u)
    anchor=Vector((x+.063,y+.005,z-.045))
    for j in range(13):
        location=anchor+axis*(j*.0100)
        normal=u if j%2==0 else v
        torus(f"RAV_Monocle_Chain_{j+1:02}",location,normal,.0071,.0011,col,mat,major=10,minor=4)


def dress_pin(form,refs,col,mat):
    z=form.shoulder-.225
    x=.105
    y=towards(refs,x,z)-.063
    ellipsoid("STG_Brooch_Bezel",(x,y,z),(.038,.014,.044),col,mat,segments=16,rows=6,shape=.69)
    s=Surface()
    loops=[]
    for radius,yy in ((.94,y-.016),(1.,y-.024),(.61,y-.048),(.33,y-.052)):
        ring=s.ring([(x+radius*.027*math.cos(TAU*j/8),yy,z+radius*.032*math.sin(TAU*j/8))
                     for j in range(8)])
        loops.append(ring)
    for a,b in zip(loops,loops[1:]):
        s.bridge(a,b)
    s.cap(loops[0])
    s.cap(loops[-1])
    gem=mesh_object("STG_Faceted_Brooch",s,col,mat)
    for p in gem.data.polygons:
        p.use_smooth=False


def wrists(form,body,cuff,col,mat):
    for side,center in cuff.items():
        locations=[]
        for h,d in ((-.035,.007),(-.039,.012),(-.035,.022),(-.027,.026),(-.018,.022),
                    (.018,.022),(.027,.026),(.035,.022),(.039,.012),(.035,.007),(0,.005)):
            row=[]
            for j in range(28):
                a=TAU*j/28
                z=center.z+.048+.75*h+.005*math.cos(a)
                cx=center.x-.16*(z-center.z)*side
                cy=center.y+.095*(z-center.z)
                p,direction=fit(body,a,z,(cx,cy))
                if p is None:
                    raise RuntimeError("护腕截面未包围前臂")
                row.append(p+(d+.012)*direction)
            locations.append(row)
        label="L" if side>0 else "R"
        mesh_object("BDG_Heavy_Bracer_"+label,shell(locations,True),col,mat)


def harness(form,refs,col,mat):
    z0=form.leg+.109
    for side in (1,-1):
        label="L" if side>0 else "R"
        control=((.226,form.shoulder+.010),(.248,form.shoulder-.065),
                 (.260,form.shoulder-.141),(.228,form.shoulder-.218),
                 (.186,form.shoulder-.305),(.154,z0))
        rows=[(side*x,z) for _,x,z in interpolate([(i,*r) for i,r in enumerate(control)],3)]
        strap=ribbon("BDG_Harness_"+label,rows,.037,refs,col,mat,offset=.086)
        skin=trees(strap)[2]
        for j in range(6):
            z=lerp(z0+.041,form.shoulder-.047,j/5)
            xx=min(rows,key=lambda r:abs(r[1]-z))[0]
            for k in (-1,1):
                x=xx+k*.022
                hit=fore(skin,x,z,5.)
                if hit>1:
                    continue
                ellipsoid(f"BDG_Stitch_{label}_{j}_{k}",(x,hit-.009,z),
                          (.0030,.0019,.006),col,mat,segments=8,rows=3)
        x=side*.312
        y=towards(refs,x,z0+.053)-.104
        # 空皮套以折口体块表现，前后两件的外缘保留独立线。
        ellipsoid("BDG_Empty_Holster_"+label,(x,y,z0+.040),(.056,.031,.073),col,mat,
                  segments=16,rows=8,shape=.70)
        ellipsoid("BDG_Holster_Flap_"+label,(x,y-.050,z0+.085),(.058,.012,.025),col,mat,
                  segments=16,rows=6,shape=.69)


def skirt(form,col,mat):
    sections=[]
    for inner in (False,True):
        progression=range(10) if not inner else range(9,-1,-1)
        for j in progression:
            v=j/9
            ring=[]
            for k in range(36):
                a=TAU*k/36
                low=.242+.045*math.cos(a)+.013*math.cos(6*a+.85)
                upper=form.leg+.143
                z=lerp(low,upper,v)
                s,c=math.sin(a),math.cos(a)
                sx=lerp(.435,.332,v**1.97)
                sy=lerp(.372,.306,v**1.45)
                base=1/(abs(s/sx)**2.9+abs(c/sy)**2.9)**(1/2.9)
                pleats=(.020*math.cos(12*a+2*v)+.008*math.cos(19*a-4*v))*(1-v)**1.20
                direction=Vector((s,-c,0))
                radius=base+pleats
                width=.014 if not inner else 0
                ring.append(Vector((0,.046,z))+direction*(radius+width))
            sections.append(ring)
    return mesh_object("LNX_Draped_Gown_Skirt",shell(sections,True),col,mat)


def pearls(form,refs,col,mat):
    for row in (0,1):
        count=11 if row==0 else 13
        span=.110 if row==0 else .153
        center=form.shoulder+.012 if row==0 else form.shoulder-.044
        rise=.104 if row==0 else .115
        for i in range(count):
            angle=lerp(-1.38,1.38,i/(count-1))
            x=span*math.sin(angle)
            z=center+rise*(1-math.cos(angle))
            y=towards(refs,x,z,-.10)-.023
            radius=(.0099 if row==0 else .0101)+.0011*math.cos(2.7*i+row)
            ellipsoid(f"LNX_Baroque_Pearl_{row+1}_{i+1:02}",(x,y,z),
                       (radius*.86,radius*.84,radius*1.09),col,mat,segments=8,rows=4)
    z=form.chin+form.head_height*.620
    x=.226
    y=.001
    torus("LNX_Left_Eardrop_Loop",(x,y,z),(0,-1,0),.016,.0027,col,mat,major=18)
    ellipsoid("LNX_Left_Eardrop_Pearl",(x,y,z-.043),(.013,.013,.019),col,mat,segments=16,rows=7)


def feather_collar(form,body,coat,col,mat):
    # 两侧披肩上沿的几何羽束错开，向下外展，不遮挡喙与单片眼镜。
    for k,a in enumerate((.34,.67,.94,2.35,3.08,3.83,5.35,5.74)):
        points=[]
        for j,(height,offset,w,d) in enumerate(((1.307,.022,.010,.006),(1.274,.053,.032,.012),
                                                  (1.223,.075,.031,.014),(1.180,.084,.009,.005))):
            z=height+(form.shoulder-1.255)
            angle=a+(j*.067 if a<math.pi else -j*.067)
            hit,direction=fit(body,angle,z,outside=True)
            garment,_=fit(coat,angle,z,outside=True)
            if hit is None:
                continue
            if garment is not None and garment.length>hit.length:
                hit=garment
            point=hit+(offset+.008+(.055 if k==3 else .035 if math.cos(a)<0 else 0))*direction
            points.append((*tuple(point),w,d))
        if len(points)==4:
            tube(f"RAV_Throat_Feather_{k+1:02}",points,col,mat,segments=12,sub=2,fixed=True)


def dress(form,skin,head,cuff,outfit,acc,mat):
    body_tree=trees(skin)[2]
    face=trees(head)[2]
    fit_faces=skin.data.attributes["tailor_torso"].data
    torso=BVHTree.FromPolygons([v.co for v in skin.data.vertices],
                               [f.vertices for f in skin.data.polygons if fit_faces[f.index].value])
    jacket=tailored(form,torso,outfit,mat)
    jtree=trees(jacket)[2]
    refs=(body_tree,jtree)
    species=form.species
    if species in ("HIP","GRY","STG"):
        lapels(form,refs,outfit,mat)
    if species=="HIP":
        waistband(form,body_tree,acc,mat)
        buttons(form,refs,outfit,mat)
    elif species=="GRY":
        bow(form,refs,acc,mat)
    elif species=="RAV":
        feather_collar(form,body_tree,jtree,outfit,mat)
        monocle(form,face,acc,mat)
    elif species=="STG":
        dress_pin(form,refs,acc,mat)
    elif species=="BDG":
        harness(form,refs,acc,mat)
        wrists(form,body_tree,cuff,acc,mat)
    elif species=="LNX":
        waistband(form,body_tree,outfit,mat)
        skirt(form,outfit,mat)
        pearls(form,refs,acc,mat)
