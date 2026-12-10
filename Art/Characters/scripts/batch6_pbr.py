"""Batch 2 的三色配色、皮毛遮罩和 PBR 细节。"""

import numpy as np

from texture_wal_ref_v2 import clamp, grain, smooth

PALETTES = {
    "HIP": ("#3B271E", "#E6DBC8", "#7A2328"),
    "GRY": ("#22272B", "#1F5E66", "#BFC6C9"),
    "RAV": ("#1F2024", "#6D737B", "#C9A456"),
    "STG": ("#5C1B24", "#E2D6C3", "#1E6B52"),
    "BDG": ("#2E322B", "#6E4326", "#DDD4C5"),
    "LNX": ("#1D2A40", "#C7B299", "#EDE5D8"),
}

FEATURES = (
    "Body", "Hands", "Nail", "Face", "Eye", "Ear", "Feather", "Beak",
    "Antler", "Cheek", "Tailored", "Lapel", "Scale", "Button", "Silk",
    "Gold", "Gem", "Pin", "Leather", "Stitch", "Pearl", "Sash",
)
TAGS = {name: i+1 for i,name in enumerate(FEATURES)}
IDS = dict(zip(TAGS.values(),TAGS))


def rgb(hex_color):
    return np.array([int(hex_color[i:i+2],16) for i in (1,3,5)],np.float32)


def tone(base, shade, t):
    return (np.asarray(base)*(1-t[:,None]) + np.asarray(shade)*t[:,None])


def uniform(rgb_values, count):
    return np.broadcast_to(np.asarray(rgb_values,dtype=np.float32),(count,3)).copy()


def bell(x, c, r):
    return np.exp(-((x-c)/r)**2)


def scales(p):
    x,y,z=p.T
    a=np.arctan2(x,-y+.027)
    v=z*105
    staggering=.72*np.sin(v)
    horizontal=np.sin(24*a+staggering+.18*np.cos(v*2))
    vertical=np.sin(v+.17*np.sin(7*a))
    edge=np.maximum(np.exp(-((horizontal)/.22)**2),np.exp(-((vertical)/.22)**2))
    return edge


def textile(p, kind, form):
    x,y,z=p.T
    species=form.species
    hi=grain(p,359)
    med=grain(p,158)
    diag=153*x+132*z-85*y
    warp=204*x-77*y+36*z
    if kind in ("Gold","Gem","Pin","Pearl","Eye"):
        return .00007*hi if kind!="Eye" else hi*0
    if kind in ("Scale",) or (species=="HIP" and kind=="Tailored"):
        return -.00056*scales(p)+.00031*hi+.00027*med
    if kind in ("Silk",):
        return .00042*np.sin(diag+.9*np.sin(z*65))+.00015*hi
    if kind=="Lapel" and species=="GRY":
        return .00026*np.sin(diag)+.00014*hi
    if kind in ("Leather","Sash"):
        return .00037*hi+.00054*med
    if kind=="Stitch":
        return .0003*np.sin(75*z+250*x)+.00010*hi
    if kind in ("Face","Ear","Cheek","Feather"):
        f=form.chin
        if species in ("HIP",):
            return .00026*hi+.00035*med
        if kind=="Feather" or species=="RAV":
            axis=246*x+58*z-.82*np.cos(z*60+y*34)
            return .00042*np.sin(axis)+.00021*np.sin(2.39*axis)+.00012*hi
        axis=234*x+64*z+36*y+.88*np.sin(z*62+y*42)+12*(z-f)*np.sign(x)
        return .00027*np.sin(axis)+.00016*np.sin(2.14*axis)+.00018*med
    if kind in ("Antler","Beak","Nail"):
        return .00055*med+.00028*np.sin(228*x-158*y+23*z)+.0001*hi
    if species=="BDG":
        return .00046*np.sin(warp+1.10*np.sin(262*z+27*y))+.00026*med
    if species in ("STG","LNX"):
        return .00031*med+.00029*hi+.00021*np.sin(292*z+37*x-100*y)
    if species=="RAV":
        return .00051*np.sin(193*x+117*y+21*z)*np.sin(219*z-17*y)+.00031*hi
    return .00035*np.sin(warp)*np.sin(diag)+.00032*med+.00019*hi


def face_color(p, part, form, palette):
    x,y,z=p.T
    h=form.head_height
    t=(z-form.chin)/h
    xh=abs(x)/h
    a,b,c=palette
    species=form.species
    warm=grain(p,19)
    fine=grain(p,86)
    forward=smooth((-y-.017)/.163)
    belly=smooth((.38-t)/.45)*forward
    rough=np.clip(.552+.043*warm+.015*fine,.48,.62)
    if species=="HIP":
        # 河马以可可灰褐皮肤、偏酒红的嘴鼻和冷灰眉骨分区。
        skin=np.array((114,101,96))
        color=uniform(skin,len(p))+warm[:,None]*np.array((19,17,15))+fine[:,None]*5
        red=clamp(bell(t,.51,.14)*bell(xh,.21,.33)*forward*.86+belly*.15)
        color+=red[:,None]*np.array((41,17,12))
        wet=forward*clamp(bell(t,.512,.055)*bell(xh,.22,.44)+
                          .77*bell(t,.318+.06*xh,.030))
        wet=smooth((wet-.19)/.64)
        rough=rough*(1-wet)+(.230+.041*clamp(fine))*wet
        spots=smooth((grain(p,133)-.36)/.58)*forward
        color-=spots[:,None]*np.array((15,13,11))
    elif species=="GRY":
        body_grey=.62*a+.38*c
        color=uniform(body_grey,len(p))+(10*warm+4*fine)[:,None]
        warm_brow=bell(t,.733,.092)*bell(xh,.36,.16)*forward
        bright=clamp(belly*.42+warm_brow*.50)
        color+=bright[:,None]*np.array((29,22,18))
        nose=bell(xh,.095,.181)*bell(t,.483,.088)*forward*smooth((-y-.265)/.13)
        color=tone(color,a*.72,clamp(nose*1.15))
        rough=rough*(1-nose)+.237*nose
    elif species=="RAV":
        face=np.array((57,60,65))
        feather=grain(p,47)*9 + fine*7
        color=uniform(face,len(p))+feather[:,None]
        color=tone(color,.81*a+.19*b,smooth((t-.70)/.24)*.54)
        color+=belly[:,None]*np.array((11,11,11))
        rough=.66+.085*warm
    elif species=="STG":
        warm_fawn=.36*a+.64*b
        color=uniform(warm_fawn,len(p))+(14*warm+9*fine)[:,None]
        bright=smooth((.40-t)/.33)*forward
        brow=bell(t,.695,.095)*bell(xh,.294,.179)
        color=tone(color,b,.55*bright+.21*brow)
        nose=bell(t,.494,.087)*bell(xh,.064,.164)*smooth((-y-.205)/.13)
        color=tone(color,.48*a+.52*np.array((53,42,40)),clamp(nose))
        rough=rough*(1-nose)+.242*nose
    elif species=="BDG":
        dark=a*np.array((.79,.85,.82))
        color=uniform(.33*a+.67*c,len(p))+(14*warm+8*fine)[:,None]
        # 从鼻侧越过双眼的深色纵纹，鼻梁和两颊保持暖骨白。
        stripe=.09+.25*t+.023*np.sin(t*7.1)
        breadth=.154 if part=="Face" else .10
        lane=bell(xh,stripe,breadth)
        lane=smooth((lane-.30)/.52)*smooth((t-.19)/.22)*forward
        color=tone(color,dark+(5*warm+4*fine)[:,None],lane*.98)
        low_mask=bell(t,.236,.139)*forward
        color=tone(color,.74*a+.26*c,low_mask*.55)
        nose=bell(xh,.073,.123)*bell(t,.521,.076)*smooth((-y-.158)/.10)
        color=tone(color,dark,clamp(nose*1.2))
        rough=rough*(1-nose)+.246*nose
    else:
        color=uniform(.83*b+.17*a,len(p))+(16*warm+7*fine)[:,None]
        pale=clamp(.39*belly+.40*bell(t,.447,.083)*bell(xh,.27,.23)*forward)
        color=tone(color,c,pale)
        brow=bell(t,.675,.081)*bell(xh,.368,.09)*forward
        ink=clamp(brow*.75+(.35 if part in ("Ear","Cheek") else .12)*smooth((fine-.20)*1.42))
        color=tone(color,.59*a+.41*b,ink)
        freckles=smooth((grain(p,145)-.47)/.46)*bell(t,.43,.20)*forward
        color=tone(color,.38*a+.62*b,freckles*.63)
        nose=bell(xh,.058,.14)*bell(t,.516,.065)*smooth((-y-.135)/.16)
        color=tone(color,.50*a+.50*b,nose*.87)
        rough=rough*(1-nose)+.24*nose
    if part=="Ear":
        color=tone(color,.64*a+.36*b,.28+.51*smooth((t-.55)/.5))
        rough=np.maximum(rough,.63)
    if part=="Cheek":
        color=tone(color,c,.19+.33*smooth((t-.30)/.23))
    return color,rough


def clothing_body(p, part, form, palette):
    a,b,c=palette
    x,y,z=p.T
    species=form.species
    n=grain(p,24)
    f=grain(p,103)
    cloth=np.full(len(p),.71,np.float32)
    shoe_color=a*.78
    if species=="HIP":
        pants=a*.9
        shirt=b*.94
        skin=np.array((113,97,90))
        top=form.leg+.102
    elif species=="GRY":
        pants=.95*a
        shirt=b
        skin=.55*a+.45*c
        top=form.leg+.080
    elif species=="RAV":
        pants=.51*a+.49*b
        shirt=.84*b+.16*a
        skin=np.array((57,59,64))
        top=form.leg+.066
    elif species=="STG":
        pants=.75*a+.20*np.array((24,24,23))
        shirt=b
        skin=.36*a+.64*b
        top=form.leg+.086
    elif species=="BDG":
        pants=a
        shirt=a
        skin=.62*a+.38*c
        top=form.leg+.071
    else:
        pants=a*.88
        shirt=.82*b+.06*c+.12*a
        skin=.72*b+.20*a+.08*c
        top=form.leg+.045
    cutoff=smooth((z-top)/.060)
    color=tone(pants,shirt,cutoff)
    sleeves=smooth((abs(x)-(.32 if species in ("HIP","BDG") else .19))/.18)
    if species in ("GRY","RAV","STG","BDG"):
        color=tone(color,a,sleeves*smooth((z-top)/.104))
    if species=="RAV":
        stripes=np.exp(-(np.sin(x*126+y*37)/.175)**2)
        color+=(stripes*.71)[:,None]*np.array((14,14,14))
    knee=(.18+.05*form.leg)
    shoe=1-smooth((z-knee*.33)/.046)
    color=tone(color,shoe_color,shoe)
    cloth=cloth*(1-shoe)+(.48+.13*n)*shoe
    limb=smooth((abs(x)-(.37 if species in ("HIP","BDG") else .240))/.12)
    cuff_at=form.wrist+.024
    if part in ("Hands","Nail"):
        limb=limb*0+1
    cuff_band=limb*bell(z,cuff_at,.018)
    exposed=(1-smooth((z-cuff_at)/.048))*limb*smooth((z-(form.wrist-form.hand-.064))/.056)
    if species=="LNX":
        # 礼服长手套由已有前臂和手面区承担，肩颈保留本色。
        skin=b*.94
        exposed=np.maximum(exposed,limb*smooth((form.wrist+.150-z)/.116)*
                           smooth((z-(form.wrist-form.hand-.045))/.070))
    if part in ("Hands","Nail"):
        exposed=exposed*0+1
    base=uniform(skin,len(p))+(12*n+5*f)[:,None]
    if species in ("HIP","STG","GRY"):
        base+=bell(z,form.wrist-form.hand*.63,.064)[:,None]*np.array((17,7,3))
    if species=="BDG":
        base=tone(base,.79*a,.31+.23*smooth((z-form.wrist+.07)/.12))
    color=tone(color,base,exposed)
    cloth=cloth*(1-exposed)+(.51+.073*n)*exposed
    if species=="LNX":
        cloth=cloth*(1-exposed)+(.40+.07*f)*exposed
    if species=="HIP":
        color=tone(color,c,cuff_band*.84)
    elif species in ("GRY","STG"):
        color=tone(color,b,cuff_band*.94)
    if part=="Nail" and species!="LNX":
        color=tone(color,.58*a+.32*skin,.58+.13*f)
        cloth=.37+.074*n
    if part=="Body" and species=="BDG":
        yarn=.5+.5*np.sin(127*x-51*y+.6*np.sin(310*z))
        color+=yarn[:,None]*3.6
    color+=(7*n+3*f)[:,None]
    return color,cloth


def shades(p, normal, ao, part, form):
    """将基础色、粗糙度、金属度和 AO 分开写入可移植的贴图。"""
    palette=tuple(rgb(c) for c in PALETTES[form.species])
    a,b,c=palette
    x,y,z=p.T
    species=form.species
    n=grain(p,23)
    f=grain(p,112)
    detail=textile(p,part,form)
    count=len(p)
    metal=np.zeros(count,np.float32)
    rough=np.full(count,.69,np.float32)
    ao=ao.copy()
    if part in ("Body","Hands","Nail"):
        color,rough=clothing_body(p,part,form,palette)
    elif part in ("Face","Ear","Cheek"):
        color,rough=face_color(p,part,form,palette)
    elif part=="Eye":
        h=form.head_height
        u=abs(x)-form.eye_x*h
        v=z-(form.chin+form.eye_t*h)-u*(.13 if species=="HIP" else .21)
        r=np.sqrt((u/(.050*h))**2+(v/(.046*h))**2)
        theta=np.arctan2(v,u)
        edge=smooth((np.sqrt((u/(.119*h))**2+(v/(.058*h))**2)-.53)/.52)
        white=uniform(.78*np.array((215,207,185))+.22*(b if species!="GRY" else c),count)
        white=tone(white,.61*a+.39*b,.64*edge)
        if species=="RAV":
            white=tone(white,.44*a+.56*b,.63+.12*edge)
        stripes=.53+.24*np.cos(13*theta+9*r)+.17*np.sin(29*theta-8*r)
        iris_tint=(.64*a+.36*b) if species in ("RAV","BDG") else (.63*np.array((72,58,42))+.37*b)
        iris=uniform(iris_tint,count)+stripes[:,None]*np.array((31,24,13))
        color=tone(white,iris,1-smooth((r-.63)/.38))
        color=tone(color,.62*a+.38*np.array((20,19,19)),1-smooth((r-.29)/.17))
        rough=.10+.07*edge
    elif part=="Beak":
        color=uniform(.76*a+.24*b,count)+(10*n+5*f)[:,None]
        tip=smooth((-y-.27)/.22)
        color=tone(color,a*.69+b*.17,tip*.63)
        rough=np.clip(.36+.065*n,.28,.44)
    elif part=="Antler":
        tip=smooth((z-form.height)/.17)
        color=tone(.44*a+.56*b,.88*b+.12*a,tip)
        color+=(17*n+6*f)[:,None]
        rough=.55+.11*n
    elif part=="Feather":
        color=uniform(.81*a+.19*b,count)+(11*n+9200*detail)[:,None]
        color+=smooth((z-form.shoulder+.025)/.075)[:,None]*np.array((16,17,19))
        rough=.62+.15*f
    elif part in ("Silk",):
        ridge=.5+.5*np.sin((157*x+139*z-79*y)+.85*np.sin(z*68))
        color=uniform(b,count)+(14*n+7*f+18*ridge)[:,None]*np.array((.58,.96,1.))
        rough=.265+.058*ridge+.026*n
    elif part=="Gold":
        oxide=smooth((.29-n)/1.15)
        color=tone(c,.72*c,oxide*.86)+(10*f)[:,None]
        metal=.90+smooth((n+.49)/1.48)*.06
        rough=.33+.085*oxide
    elif part=="Gem":
        tint=smooth((normal[:,2]+.22)/1.09)
        color=tone(.76*c,1.29*c,tint)+(6*f)[:,None]
        rough=.207+.042*n
    elif part=="Pearl":
        moon=smooth((normal[:,2]+.8)/1.6)
        color=tone(.81*c,c,moon)+(5*n+4*f)[:,None]
        rough=.235+.049*n
    elif part in ("Stitch", "Pin","Button"):
        target={"Stitch":c,"Pin":.42*a+.58*c,"Button":.28*a+.72*c}[part]
        color=uniform(target,count)+(8*n+3*f)[:,None]
        rough=.44+.10*n
    elif part=="Leather":
        worn=smooth((n+.32)/1.06)
        color=tone(.72*b,1.16*b,worn)+(6*f)[:,None]
        rough=.52+.13*smooth((-n+.22)/.95)
    elif part in ("Scale",) or (species=="HIP" and part=="Tailored"):
        channels=scales(p)
        raised=smooth((n+.76)/1.54)
        color=tone(.76*a,1.27*a,raised)+(9*f)[:,None]
        color=tone(color,.69*a,channels*.64)
        rough=.405+.132*channels+.048*n
        if part=="Tailored":
            # 敞襟两侧沿轮廓保留暗酒红窄滚边。
            v=smooth((z-(form.leg+.225))/(form.shoulder-form.leg-.23))
            opening=.052+.81*v**2.3
            a2=abs(np.arctan2(x,-y+.025))
            piping=bell(a2,opening,.075)*smooth((-y-.12)/.16)
            color=tone(color,c,piping*.74)
    elif part=="Sash":
        color=uniform(.74*a+.26*b,count)+(11*n+5*f)[:,None]
        rough=.398+.093*n
    elif part=="Lapel":
        target={"HIP":.24*a+.76*c,"GRY":.96*a+.04*c,
                "STG":1.13*a}.get(species,a)
        color=uniform(target,count)+(11*n+7*f)[:,None]
        if species=="GRY":
            edge=smooth((abs(normal[:,0])-.42)/.54)
            color=tone(color,.77*a+.23*c,edge*.49)
        rough=.39+.085*n
    else:
        color=uniform(a,count)
        if species=="GRY":
            color+=(11*n+6*f)[:,None]*np.array((.84,1,1.12))
            rough=.63+.091*n
        elif species=="RAV":
            line=np.exp(-(np.sin(x*133+y*34)/.19)**2)
            color+=(9*n+6*f+5.5*line)[:,None]
            rough=.80+.083*n
        elif species=="STG":
            pile=.5+.5*np.sin(41*z+27*x+.94*np.cos(y*43))
            color*=.91
            color+=(11*n+7*pile+4*f)[:,None]*np.array((1.41,.70,.60))
            rough=.58+.11*pile+.040*n
        elif species=="BDG":
            color+=(12*n+7*f)[:,None]*np.array((.86,1.03,.76))
            rough=.77+.084*n
        else:
            crease=.5+.5*np.sin(13*np.arctan2(x,-y)+3*z)
            color+=(12*n+9*crease+4*f)[:,None]*np.array((.68,.84,1.17))
            rough=.59+.13*crease+.055*n
    ao-=smooth((-detail+.0001)*250)*.071
    return color,np.clip(rough,.085,.93),metal,clamp(ao)
