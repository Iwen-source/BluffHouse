"""定案色卡与以米为单位的部位细节场。"""

import numpy as np


CARD={
    "皮肤主色":("5A4A42","0.52–0.74","0.00"),
    "腹部浅色":("8E7766","0.68–0.78","0.00"),
    "皮肤斑点":("382A24","0.78","0.00"),
    "獠牙":("D9C7A3 / 8B6D4B","0.35–0.58","0.00"),
    "口腔与唇内缘":("4E2326","0.28–0.38","0.00"),
    "巩膜":("D8CCB8 / 8A564C","0.12","0.00"),
    "虹膜与瞳孔":("8C5A1E / 2B1B10 / 0B0908","虹膜 0.08，角膜 0.03","0.00"),
    "毛皮披肩":("3E291E / C4B39A / 6F5844","0.78–0.88","0.00"),
    "水手毛线帽":("4F1D22 / 6B3438","0.88–0.94","0.00"),
    "皮带与挂环":("331F16","0.45–0.68","0.00"),
    "黄铜扣与船锚":("B6863A / 4A3418","0.22–0.55","0.92 / 0.35"),
    "左右护腕":("A87B35 / D1A452","0.28–0.46","0.90 / 0.35"),
    "粗布裤":("2F2724 / 4B3E34","0.84–0.92","0.00"),
    "水手皮靴":("241813 / 4D3F33","0.40–0.88","0.00"),
    "木酒杯与铁箍":("4A2F1E / 3D3A38","木 0.68，铁 0.42","木 0.00，铁 0.85"),
}
ROLE={name:i for i,name in enumerate(CARD)}


def rgb(text):
    return np.array([int(text[i:i+2],16) for i in (0,2,4)],dtype=np.float32)


def bound(x):
    return np.clip(x,0,1)


def ramp(x):
    u=bound(x)
    return u*u*(3-2*u)


def peak(x,center,width):
    return np.exp(-((x-center)/width)**2)


def blend(low, high, weight):
    return low+(high-low)*weight


def color_blend(a,b,weight):
    low=rgb(a) if isinstance(a,str) else a
    high=rgb(b) if isinstance(b,str) else b
    return blend(low,high,weight[:,None])


def waves(x,y,z):
    return np.sin(35*x+28*y+31*z)*np.sin(18*x-24*y+17*z)+.35*np.sin(91*x+69*y+77*z)


def shade(kind,p,n,local):
    x,y,z=p.T
    absx=np.abs(x)
    m=np.zeros(len(p),np.float32)
    alpha=np.ones_like(m)
    ao=np.ones_like(m)
    sss=np.zeros_like(m)
    variation=bound(.5+.24*waves(x,y,z))
    def pure(hex_color,rough,role,metal=0):
        return np.broadcast_to(rgb(hex_color),(len(p),3)).copy(),np.full_like(m,rough),np.full_like(m,metal),\
            np.full(len(p),ROLE[role],np.int16)
    if kind=="skin":
        c,r,m,k=pure("5A4A42",.70,"皮肤主色")
        front=ramp((-y-.010)/.145)
        flesh=np.maximum.reduce((
            front*ramp((.41-absx)/.115)*ramp((1.36-z)/.135)*ramp((z-.66)/.09),
            front*peak(z,1.431,.056)*ramp((.27-absx)/.090),
            ramp((y-.057)/.050)*ramp((absx-.52)/.09)*peak(z,.751,.119)))
        brow=front*peak(z,1.649,.061)*peak(absx,.125,.084)
        r=blend(.70+.034*variation,.52,brow)
        sss[:]=1
        c=color_blend(c,"8E7766",flesh)
        r=blend(r,.68+.10*variation,flesh)
        k[flesh>=.5]=ROLE["腹部浅色"]
        area=np.maximum(front*peak(z,1.316,.078)*peak(absx,.20,.18),
                        ramp((y-.105)/.11)*ramp((z-.75)/.28))
        area=np.maximum(area,.72*peak(absx,.248,.031)*peak(z,1.630,.038))
        area=np.maximum(area,.64*peak(z,1.117,.095)*peak(absx,.61,.09))
        spots=ramp((variation-.69)/.135)*area
        c=color_blend(c,"382A24",spots)
        r=blend(r,.78,spots)
        k[spots>=.46]=ROLE["皮肤斑点"]
        mouth=front*peak(z,1.437+.075*absx,.012)*ramp((.132-absx)/.040)*ramp((-y-.226)/.065)
        c=color_blend(c,"4E2326",mouth)
        r=blend(r,.28+.10*variation,mouth)
        k[mouth>=.61]=ROLE["口腔与唇内缘"]
        ao=1-.12*spots-.10*mouth
    elif kind=="tusk":
        c,r,m,k=pure("D9C7A3",.35,"獠牙")
        t=ramp((z-1.325)/.110)
        c=color_blend(c,"8B6D4B",t)
        r=.35+.23*t
        ao=1-.08*t
    elif kind=="eye":
        c,r,m,k=pure("D8CCB8",.12,"巩膜")
        dx=absx-.126
        dz=z-1.649
        radius=np.hypot(dx,dz)
        front=ramp((-.120-y)/.031)
        edge=ramp((radius-.031)/.020)*front
        c=color_blend(c,"8A564C",edge)
        u=radius/.0197
        iris=ramp((1.0-u)/.095)*front
        rim=ramp((u-.79)/.15)
        angle=np.arctan2(dz,dx)
        fibers=(.5+.5*np.cos(46*angle+22*u))*(.5+.5*np.cos(23*angle-32*u))
        iris_ink=color_blend("8C5A1E","2B1B10",np.maximum(rim,.25*fibers))
        pupil=ramp((.39-u)/.060)
        c=color_blend(c,color_blend(iris_ink,"0B0908",pupil),iris)
        r=blend(r,.08,iris)
        k[iris>=.5]=ROLE["虹膜与瞳孔"]
    elif kind in {"mantle_base","mantle_tuft","mantle_card","mustache","mustache_card"}:
        c,r,m,k=pure("3E291E",.84,"毛皮披肩")
        if kind in {"mantle_tuft","mustache"}:
            height=local[:,1]
            c=color_blend("6F5844","C4B39A",ramp((height-.14)/.65))
            r=.81+.06*variation
        if kind.endswith("card"):
            u,v=local.T
            taper=.47*(1-.81*v**.88)
            fan=peak(v,.63,.34)*np.sin(47*u+11*v)
            edge_strength=ramp((taper-np.abs(u-.5-.046*np.sin(4*v)))/.070)
            strands=.55+.45*np.cos(88*u+15*v+3*fan)
            alpha=edge_strength*ramp((1.00-v)/.19)*blend(1.,strands,ramp((v-.28)/.53))
            c=color_blend("6F5844","C4B39A",ramp((v-.09)/.68))
            r=.80+.08*v
        if kind.startswith("mantle"):
            dust=ramp((y-.272)/.19)*ramp((1.285-z)/.142)
            if kind=="mantle_base":
                dust=np.maximum(dust,.57*ramp(-n[:,2]))
            c=color_blend(c,"6F5844",dust*.69)
            r=blend(r,.88,dust)
            ao=1-.29*dust
    elif kind in {"hat","hat_trim"}:
        c,r,m,k=pure("4F1D22",.88,"水手毛线帽")
        wear=(.78+.22*variation) if kind=="hat_trim" else peak(z,1.760,.014)*(.43+.25*variation)
        c=color_blend(c,"6B3438",wear)
        r=.88+.06*wear
        ao=1-.09*peak(z,1.754,.015)*ramp(-n[:,2])
    elif kind=="belt":
        c,r,m,k=pure("331F16",.55,"皮带与挂环")
        edge=np.maximum(peak(z,.584,.015),peak(z,.677,.015))
        crack=peak(z,.616,.042)*peak(x,0,.096)*ramp((-y-.305)/.085)
        c=color_blend(c,"4A3418",.52*crack*variation)
        r=blend(blend(.50,.45,edge),.68,crack)
        ao=1-.30*crack
    elif kind in {"buckle","bracer"}:
        is_buckle=kind=="buckle"
        c,r,m,k=pure("B6863A" if is_buckle else "A87B35",.31 if is_buckle else .32,
                     "黄铜扣与船锚" if is_buckle else "左右护腕",.92 if is_buckle else .90)
        if is_buckle:
            groove=ramp((y+.437)/.039)*ramp((.093-absx)/.044)
            c=color_blend(c,"4A3418",groove)
            r=blend(.22+.10*variation,.55,groove)
        else:
            rim=np.maximum(peak(z,.945,.013),peak(z,1.037,.016))
            groove=(1-rim)*ramp((.11-n[:,2])/.71)*(.61+.39*variation)
            c=color_blend(c,"D1A452",rim)
            r=blend(blend(.34,.28,rim),.46,groove)
        m=blend(m,.35,groove)
        ao=1-.24*groove
    elif kind in {"trousers","cuff"}:
        c,r,m,k=pure("2F2724",.84,"粗布裤")
        dust=ramp((.268-z)/.10)*(.78+.22*variation)
        wear=ramp((.20-z)/.04) if kind=="cuff" else .44*peak(z,.39,.064)*ramp(-n[:,1])
        mix=np.maximum(dust,wear)
        c=color_blend(c,"4B3E34",mix)
        r=blend(.84,.92,mix)
        ao=1-.13*dust
    elif kind in {"boot","sole"}:
        c,r,m,k=pure("241813",.40,"水手皮靴")
        dust=ramp((.060-z)/.060)*(.77+.23*variation)
        c=color_blend(c,"4D3F33",dust)
        r=blend(.40+.10*ramp((n[:,1]+.20)/.75),.88,dust)
        ao=1-.14*dust
    elif kind in {"tankard_wood","tankard_iron"}:
        iron=kind.endswith("iron")
        c,r,m,k=pure("3D3A38" if iron else "4A2F1E",.42 if iron else .68,
                     "木酒杯与铁箍",.85 if iron else 0)
        if iron:
            # 色卡的铁箍锚点固定；磨边清洁与内沟覆灰在独立遮罩中区分。
            near_edge=np.maximum.reduce([peak(z,h,.005) for h in (.458,.473,.628,.644)])
            oxide=(1-near_edge)*ramp((.27-n[:,2])/.72)*variation
            ao=1-.24*oxide
    else:
        raise RuntimeError(kind)
    return c,r,m,ao,sss,alpha,k


def stitches(s,cross,level):
    offset=cross-level
    t=np.mod(s/.006,1)
    raised=ramp((t-.09)/.11)*ramp((.89-t)/.11)
    ridge=peak(offset,0,.00072)
    hole=(peak(t,.095,.042)+peak(t,.89,.042))*peak(offset,0,.00070)
    return .00044*raised*ridge-.00019*peak(offset,0,.00145)-.00028*hole


def relief(kind,p,local):
    x,y,z=p.T
    absx=np.abs(x)
    if kind=="skin":
        front=ramp((-y-.050)/.15)
        neck=peak(z,1.330,.108)*ramp((.41-absx)/.16)
        eyes=peak(absx,.126,.082)*peak(z,1.647,.067)
        muzzle=peak(absx,.11,.12)*peak(z,1.509,.058)
        ear=peak(absx,.252,.042)*peak(z,1.631,.060)
        fingers=peak(z,.720,.135)*ramp((absx-.52)/.095)
        return (.0005*np.sin(235*z+42*x*x+14*y)*neck
                +.00025*(.72*np.cos(345*z+75*absx)+.28*np.cos(583*z-274*absx))*eyes*front
                -.00040*peak(np.cos(x*620)+np.cos(z*410),2,.29)*muzzle*front
                +.00016*np.cos(260*z+180*y)*ear
                +.00012*np.cos(145*absx+380*z)*fingers)
    if kind in {"hat","hat_trim"}:
        angle=np.arctan2(x,-y+.0127)
        knit=91*angle+1.16*np.sin(395*z+25*angle)
        return .00058*(.72*np.cos(knit)+.24*np.cos(455*z-92*angle))
    if kind=="belt":
        t=np.arctan2(x,-y+.030)
        yshift=.016*np.maximum(0,-np.cos(t))-.012*np.maximum(np.cos(t),0)
        s=t*.420
        d=z-yshift
        return sum(stitches(s,d,q) for q in (.585,.588,.674,.677))+.00013*np.sin(110*x+94*z)
    if kind in {"trousers","cuff"}:
        seam=ramp((absx-.30)/.10)
        thread=.00026*(.7*np.sin(720*z+530*y)+.3*np.sin(600*absx-410*z))
        return thread+seam*(stitches(z,y,.053)+stitches(z,y,.056))
    if kind in {"mantle_base","mantle_tuft","mantle_card","mustache","mustache_card"}:
        return .00058*np.sin(250*y-104*absx+195*z+1.21*np.sin(31*z+40*absx))
    if kind=="tusk":
        return .00037*np.sin(380*x+347*y+2.4*np.sin(15*z))+.00012*np.sin(430*x-247*y)
    if kind=="tankard_wood":
        theta=np.arctan2(x+.50,y-.398)
        return .00083*(.76*np.sin(106*theta+1.5*np.sin(24*z))+.24*np.sin(305*theta+31*z))
    if kind in {"buckle","bracer","tankard_iron"}:
        return .00024*np.sin(169*x+117*y)*np.cos(161*z-41*x)
    if kind in {"boot","sole"}:
        return .00036*np.sin(274*x+196*y)*np.cos(183*z+134*y)
    return np.zeros(len(p),dtype=np.float32)
