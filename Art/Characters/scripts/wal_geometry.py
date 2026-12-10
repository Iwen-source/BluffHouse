import json
from math import atan2, cos, exp, pi, sin, sqrt

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree


TAU = 2 * pi
ZONES = ('Head', 'Hands', 'Upper', 'Lower', 'Shoes')
EYE_CENTER = (.106,-.177,1.629)
EYE_SIZE = (.060,.044,.043)
EYE_SEAT = .0048


def path(points, steps):
    """以等参数 Catmull–Rom 样条保留轮廓控制点。"""
    last = len(points) - 1
    for i in range(steps + 1):
        u = i * last / steps
        j = min(int(u), last - 1)
        t = u - j
        a, b, c, d = (points[min(last, max(0, k))] for k in (j - 1, j, j + 1, j + 2))
        yield tuple(0.5 * (2*y + (-x+z)*t + (2*x-5*y+4*z-w)*t*t + (-x+3*y-3*z+w)*t*t*t)
                    for x, y, z, w in zip(a, b, c, d))


class Surface:
    def __init__(self, part, atlas):
        self.part, self.atlas = part, atlas
        self.vertices, self.faces, self.uv = [], [], []
        self.labels, self.zones, self.ranges = [], [], {}
        self.weights, self.labels_by_vertex = [], []
        self.lids = {}

    def add(self, label, zone, style, coords, faces, uv, weighting, tile=1):
        offset = len(self.vertices)
        island = self.atlas.add(style, tile)
        self.vertices.extend(coords)
        self.weights.extend(weighting if isinstance(weighting,list) else
                            (weighting(co) if callable(weighting) else weighting for co in coords))
        self.labels_by_vertex.extend([label] * len(coords))
        self.faces.extend(tuple(offset + i for i in face) for face in faces)
        self.uv.extend(tuple(island.map(u, v) for u, v in face) for face in uv)
        self.labels.extend([len(self.ranges)] * len(faces))
        zones = zone if isinstance(zone,list) else [zone(sum(coords[i][2] for i in face)/len(face))
                 if callable(zone) else zone for face in faces]
        self.zones.extend(ZONES.index(name) for name in zones)
        self.ranges[label] = (offset, len(coords))

    def object(self, collection, material):
        name = 'SM_CHR_WAL_' + ('Eyes' if self.part=='Eye' else self.part)
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.vertices, [], self.faces)
        obj = bpy.data.objects.new(name, mesh)
        collection.objects.link(obj)
        mesh.materials.append(material)
        layer = mesh.uv_layers.new(name='UVMap')
        for polygon, face_uv in zip(mesh.polygons, self.uv):
            polygon.use_smooth = True
            for index, co in zip(polygon.loop_indices, face_uv):
                layer.uv[index].vector = co
        for name, data in (('wal_zone', self.zones), ('wal_surface', self.labels)):
            attr = mesh.attributes.new(name, 'INT', 'FACE')
            attr.data.foreach_set('value', data)
        for name in ('sharp_face','sharp_edge'):
            if name in mesh.attributes:
                mesh.attributes.remove(mesh.attributes[name])
        obj['wal_surface_names'] = json.dumps(list(self.ranges))
        mesh.update()
        return obj


def tube(surface, label, zone, style, nodes, sides, steps, weight, tile=1, ref=(1, 0, 0),
         ripple=0.0, cap=True, flatten=None, loop=False, ceiling=None):
    """沿中心线排布变形环，ripple 控制截面褶皱。"""
    samples = nodes[:-1] if loop else list(path(nodes, steps))
    steps = len(samples) if loop else steps
    centers = [Vector(p[:3]) for p in samples]
    coords, faces, uv = [], [], []
    for j, (center, p) in enumerate(zip(centers, samples)):
        previous, following = ((j-1)%steps,(j+1)%steps) if loop else (max(j-1,0),min(j+1,steps))
        axis = (centers[following] - centers[previous]).normalized()
        side = Vector(ref) - Vector(ref).dot(axis) * axis
        if side.length < 0.015:
            side = Vector((0, 0, 1)) - axis.z * axis
        side.normalize()
        up = axis.cross(side)
        for i in range(sides):
            a = TAU * i / sides
            bulge = 1 + ripple * (0.65*sin(5*a + j*.71) + 0.35*cos(9*a - j*.7))
            co = center + bulge * (side * (max(.0007, p[3]) * cos(a)) +
                                   up * (max(.0007, p[4]) * sin(a)))
            if flatten is not None:
                co.z = max(flatten, co.z)
            if ceiling is not None:
                co.z = min(ceiling, co.z)
            coords.append(tuple(co))
    for j in range(steps):
        v, w = .0773 + .8461*j/steps, .0773 + .8461*(j+1)/steps
        for i in range(sides):
            k = (i + 1) % sides
            u, t = i/sides, (i+1)/sides
            following = (j+1)%steps if loop else j+1
            faces.append((j*sides+i, j*sides+k, following*sides+k, following*sides+i))
            uv.append(((u,v),(t,v),(t,w),(u,w)))
    if cap:
        caps = ((0, centers[0], True), (steps*sides, centers[-1], False))
        for base, center, reverse in (caps[:1] if cap=='start' else caps):
            end = len(coords)
            coords.append(tuple(center))
            x, y = (.26 if reverse else .74), (.037 if reverse else .963)
            for i in range(sides):
                k = (i+1)%sides
                ids = (k,i) if reverse else (i,k)
                faces.append((base+ids[0], base+ids[1], end))
                uv.append(tuple((x+.031*cos(TAU*n/sides),y+.031*sin(TAU*n/sides)) for n in ids)+((x,y),))
    surface.add(label, zone, style, coords, faces, uv, weight, tile)


def oval(s, label, zone, style, center, radii, n, m, weight, tile=1, warp=None):
    x, y, z = center
    rx, ry, rz = radii
    coords = [(x,y,z-rz)]
    for j in range(1,m):
        a = pi*j/m
        for i in range(n):
            b = TAU*i/n
            p = (x+rx*sin(a)*cos(b), y+ry*sin(a)*sin(b), z-rz*cos(a))
            coords.append(warp(p) if warp else p)
    coords.append((x,y,z+rz))
    faces, uv = [], []
    for i in range(n):
        k = (i+1)%n
        u, v = i/n, (i+1)/n
        faces.append((0, 1+k, 1+i))
        uv.append((((u+v)/2,0),(v,1/m),(u,1/m)))
        for j in range(m-2):
            a, b = 1+j*n, 1+(j+1)*n
            faces.append((a+i,a+k,b+k,b+i))
            uv.append(((u,(j+1)/m),(v,(j+1)/m),(v,(j+2)/m),(u,(j+2)/m)))
        a = 1+(m-2)*n
        faces.append((a+i,a+k,len(coords)-1))
        uv.append(((u,1-1/m),(v,1-1/m),((u+v)/2,1)))
    s.add(label, zone, style, coords, faces, uv, weight, tile)


def panel(s, label, zone, style, nx, ny, point, depth, weight, tile=1):
    front = [point(i/nx, j/ny) for j in range(ny+1) for i in range(nx+1)]
    coords = front + [(x,y+depth,z) for x,y,z in front]
    faces, uv = [], []
    stride, size = nx+1, len(front)
    for j in range(ny):
        for i in range(nx):
            a = j*stride+i
            face = (a,a+1,a+stride+1,a+stride)
            faces.extend((face,tuple(k+size for k in reversed(face))))
            top = tuple((.04+.92*q,.04+.42*r) for q,r in ((i/nx,j/ny),((i+1)/nx,j/ny),((i+1)/nx,(j+1)/ny),(i/nx,(j+1)/ny)))
            uv.extend((top,tuple((u,v+.50) for u,v in reversed(top))))
    edges = (list(range(nx+1)), [i*stride+nx for i in range(ny+1)],
             [ny*stride+i for i in range(nx,-1,-1)], [i*stride for i in range(ny,-1,-1)])
    for side, edge in enumerate(edges):
        for i, (a,b) in enumerate(zip(edge,edge[1:])):
            p,q = (.04+.92*j/(len(edge)-1) for j in (i,i+1))
            lo = .475 + .012*side
            faces.append((b,a,a+size,b+size))
            uv.append(((q,lo),(p,lo),(p,lo+.009),(q,lo+.009)))
    s.add(label, zone, style, coords, faces, uv, weight, tile)


def fixed(name):
    return {'JNT_'+name: 1.0}


def blend(z, points):
    if z <= points[0][0]:
        return fixed(points[0][1])
    for (lo, a), (hi, b) in zip(points,points[1:]):
        if z <= hi:
            t = (z-lo)/(hi-lo)
            t = t*t*(3-2*t)
            return {'JNT_'+a:1-t,'JNT_'+b:t}
    return fixed(points[-1][1])


def limb_weight(co, centers, names, widths):
    p = Vector(co)
    segments = [(Vector(a),Vector(b)-Vector(a)) for a,b in zip(centers,centers[1:])]
    along = [max(0,min(1,(p-a).dot(d)/d.length_squared)) for a,d in segments]
    index = min(range(len(along)), key=lambda i: (p-segments[i][0]-along[i]*segments[i][1]).length_squared)
    length = 0.0
    points = []
    for (a,d), name, frac in zip(segments,names,widths):
        points.append((length+frac*d.length,name))
        length += d.length
    z = sum(d.length for a,d in segments[:index]) + along[index]*segments[index][1].length
    return blend(z,points)


def arm(side):
    return [(side*.425,.045,1.328),(side*.571,.037,1.104),(side*.658,-.075,.897),
            (side*.665,-.132,.811)]


def sleeve_anchor(side):
    return Vector((side*.579,.008,1.130))


def leg(side):
    return [(side*.225,.062,.817),(side*.259,.091,.451),(side*.253,.088,.144),
            (side*.265,-.099,.091)]


FINGERS = ('Thumb','Index','Middle','Ring','Pinky')


def finger(side, digit):
    if digit == 'Thumb':
        values = [(.621,-.146,.842),(.590,-.174,.811),(.579,-.197,.777),(.582,-.214,.763)]
    else:
        i = FINGERS.index(digit)-1
        x = .616+.0295*i
        y = -.164+.009*i
        z = .788+.010*max(0,i-1)
        length = (.115,.123,.106,.080)[i]
        curl = (1.02,1.05,1.18,1.30)[i]
        values = [(x,y,z),(x+.004,y-.008*curl,z-length*.34),(x+.002,y-.031*curl,z-length*.65),
                  (x-.004,y-.054*curl,z-length*.79)]
    return [(x*side,y,z) for x,y,z in values]


def profile_at(profile, height):
    """按高度插值横截面，保留造型师设置的斜率。"""
    j = next((i for i in range(len(profile)-1) if height<=profile[i+1][0]),len(profile)-2)
    a,b = profile[j:j+2]
    lo,hi = profile[max(0,j-1)],profile[min(len(profile)-1,j+2)]
    length = b[0]-a[0]
    t = max(0,min(1,(height-a[0])/length))
    return tuple((2*t**3-3*t*t+1)*p + (t**3-2*t*t+t)*length*(q-r)/(b[0]-lo[0])
                 + (-2*t**3+3*t*t)*q + (t**3-t*t)*length*(s-p)/(hi[0]-a[0])
                 for p,q,r,s in zip(a[1:],b[1:],lo[1:],hi[1:]))


def rect_loop(a,b,c,d):
    """矩形洞口的边界沿顺序返回，每个角只出现一次。"""
    return ([(x,c) for x in range(a,b)] + [(b,z) for z in range(c,d)] +
            [(x,d) for x in range(b,a,-1)] + [(a,z) for z in range(d,c,-1)])


def smoothstep(t):
    t = max(0,min(1,t))
    return t*t*(3-2*t)


def face_relief(x,z):
    def mass(cx,cz,wx,wz,amplitude):
        return amplitude*exp(-((x-cx)/wx)**2-((z-cz)/wz)**2)
    offset = mass(0,1.382,.117,.045,.074) + mass(0,1.548,.079,.038,.116)
    offset += mass(0,1.575,.065,.050,.038) + mass(0,1.442,.138,.042,.057)
    for sign in (1,-1):
        offset += mass(sign*.100,1.504,.087,.054,.109)
        offset += mass(sign*.164,1.552,.061,.055,.026)
        offset += mass(sign*.111,1.582,.054,.025,.037)
        offset += mass(sign*.107,1.677,.069,.029,.044)
        offset -= mass(sign*.106,1.629,.062,.033,.014)
        offset -= mass(sign*.038,1.544,.013,.007,.019)
    return offset


def build_face(s):
    """头骨、吻部、眉弓、眼睑和嘴周采用一个连续的四边笼。"""
    profile = [(1.307,.088,.099,-.025),(1.342,.155,.140,-.023),(1.401,.199,.165,-.006),
               (1.471,.225,.193,.002),(1.543,.241,.206,.015),(1.623,.229,.195,.027),
               (1.697,.212,.190,.035),(1.758,.163,.155,.045),(1.795,.111,.108,.047),
               (1.813,.052,.056,.047),(1.82,.006,.007,.047)]
    heights = (1.307,1.324,1.343,1.364,1.387,1.411,1.424,1.436,1.450,1.465,1.486,1.511,1.535,
               1.558,1.580,1.601,1.616,1.632,1.647,1.665,1.685,1.710,1.737,1.759,1.780,1.797,1.812,1.819)
    sides = 44
    ex,ey,ez = EYE_CENTER
    eye_w,eye_d,eye_h = EYE_SIZE
    regions = [(23,29,14,20,'L'),(15,21,14,20,'R'),(17,27,5,9,'Mouth')]
    coordinates,tex,faces,uv = [],[],[],[]
    indices = {}
    lids = {}

    def insert(point,st):
        i = len(coordinates)
        coordinates.append(point)
        tex.append(st)
        return i

    def face(ids,st=None):
        faces.append(tuple(ids))
        uv.append(tuple(tex[i] for i in ids) if st is None else tuple(st))

    def v_of(z):
        return (z-heights[0])/(heights[-1]-heights[0])*.89+.055

    for row,z in enumerate(heights):
        rx,ry,cy = profile_at(profile,z)
        for col in range(sides):
            if any(a<col<b and c<row<d for a,b,c,d,_ in regions):
                continue
            theta = TAU*(col/sides-.5)
            x = rx*sin(theta)
            y = cy-ry*cos(theta) - max(0,cos(theta))**1.15*face_relief(x,z)
            eye_radius = ((abs(x)-ex)/eye_w)**2+((z-ez)/eye_h)**2
            if cos(theta)>.4 and eye_radius<1:
                y = min(y,ey-eye_d*sqrt(1-eye_radius)-.006)
            indices[col,row] = insert((x,y,z),(col/sides,v_of(z)))
    for row in range(len(heights)-1):
        for col in range(sides):
            if any(a<=col<b and c<=row<d for a,b,c,d,_ in regions):
                continue
            following = (col+1)%sides
            ids = [indices[i,j] for i,j in ((col,row),(following,row),(following,row+1),(col,row+1))]
            face(ids,((col/sides,v_of(heights[row])),((col+1)/sides,v_of(heights[row])),
                      ((col+1)/sides,v_of(heights[row+1])),(col/sides,v_of(heights[row+1]))))
    for row,reverse in ((0,True),(len(heights)-1,False)):
        z = heights[row] if reverse else 1.820
        center = insert((0,-.025 if reverse else .047,z),(.5,0))
        u0,v0 = (.25,.025) if reverse else (.75,.975)
        for i in range(sides):
            j = (i+1)%sides
            a,b = (j,i) if reverse else (i,j)
            face((indices[a,row],indices[b,row],center),
                 tuple((u0+.017*cos(TAU*k/sides),v0+.017*sin(TAU*k/sides)) for k in (a,b))+((u0,v0),))

    for xmin,xmax,zmin,zmax,kind in regions:
        mouth = kind=='Mouth'
        cx = 0 if mouth else ex*(1 if kind=='L' else -1)
        cz = 1.445 if mouth else ez
        outer = [indices[col,row] for col,row in rect_loop(xmin,xmax,zmin,zmax)]
        inner = []
        for outer_vertex in outer:
            x,y,z = coordinates[outer_vertex]
            angle = atan2((z-cz)/(.028 if mouth else .044),(x-cx)/(.105 if mouth else .065))
            sx,sz = cos(angle),sin(angle)
            if mouth:
                ox,oz = .097*sx,cz+.009*sz+.009*sx*sx
                oy = -.278+.015*sx*sx
            else:
                ox,oz = cx+.053*sx,cz+(.019 if sz>=0 else .013)*sz+.004*sx
                oy = ey-eye_d*sqrt(max(.05,1-((ox-cx)/eye_w)**2-((oz-ez)/eye_h)**2))-.0052
            u,v = tex[outer_vertex]
            anchor = (22/sides if mouth else (25.2 if kind=='L' else 18.8)/sides,v_of(cz))
            inner.append((ox,oy,oz,u,v,anchor,sx))
        outermost = outer
        for band,t in enumerate((.28,.52,.75,1.0,1.08,1.16)):
            vertices = []
            for edge, (ox,oy,oz,u,v,anchor,sx) in zip(outer,inner):
                x,y,z = coordinates[edge]
                pull = min(t,1)
                px,pz = x+(ox-x)*pull,z+(oz-z)*pull
                py = y+(oy-y)*smoothstep(pull)
                if not mouth:
                    radius = ((px-cx)/eye_w)**2+((pz-ez)/eye_h)**2
                    if radius<1:
                        py = min(py,ey-eye_d*sqrt(1-radius)-.0048)
                if t>1:
                    inset = (t-1)/.16
                    py += inset*(.014 if mouth else .009)
                    px += (cx-px)*inset*.009
                    pz += (cz-pz)*inset*.017
                closeness = .54 if mouth else .58
                chart = 1-t*closeness
                i = insert((px,py,pz),(anchor[0]+(u-anchor[0])*chart,anchor[1]+(v-anchor[1])*chart))
                vertices.append(i)
                if not mouth:
                    lids[i] = (kind,min(1,smoothstep((t-.20)/.75)),cz+.004*sx)
            for i in range(len(outer)):
                k = (i+1)%len(outer)
                face((outermost[i],outermost[k],vertices[k],vertices[i]))
            outermost = vertices

    start = len(s.vertices)
    def jaw_blend(co):
        x,y,z = co
        amount = .89*smoothstep((1.459-z)/.090)*smoothstep((-y-.067)/.133)*smoothstep((.207-abs(x))/.112)
        return {'JNT_Head':1-amount,'JNT_Jaw':amount}

    coordinates = [(x,y,z+.059*(1-smoothstep((z-1.320)/.130))*smoothstep((.180-y)/.180))
                   for x,y,z in coordinates]
    s.add('Face','Head','faceSkin',coordinates,faces,uv,jaw_blend,tile=6)
    s.lids.update({start+i:row for i,row in lids.items()})
    return BVHTree.FromPolygons(coordinates,faces)


def build_head(s, eye):
    head = fixed('Head')
    tube(s,'Neck','Upper','skin',[(0,.019,1.276,.164,.155),(0,.010,1.361,.178,.169),
         (0,-.002,1.421,.171,.150)],28,5,fixed('Chest'),tile=2,cap=False)
    face_surface = build_face(s)
    oval(s,'MouthInterior','Head','mouth',(0,-.254,1.450),(.099,.024,.013),12,6,head)
    for sign, suffix in ((1,'L'),(-1,'R')):
        def side(p):
            return (sign*p[0],p[1],p[2])

        def curve(points):
            return [side(node[:3])+tuple(node[3:]) for node in points]

        tube(s,'Tusk_'+suffix,'Head','ivory',curve([(.119,-.244,1.492,.025,.027),
             (.148,-.309,1.445,.042,.039),(.173,-.359,1.369,.034,.030),(.182,-.399,1.287,.025,.022),
             (.174,-.411,1.217,.013,.014),(.154,-.405,1.178,.003,.003),(.151,-.401,1.173,.0015,.0015)]),
             14,12,head,tile=2,ripple=.019)
        tube(s,'Moustache_'+suffix,'Head','hair',curve([(.028,-.330,1.519,.030,.030),
             (.072,-.354,1.512,.056,.029),(.120,-.349,1.498,.048,.033),(.176,-.320,1.471,.037,.025),
             (.219,-.275,1.460,.020,.019),(.236,-.240,1.475,.003,.004)]),10,10,head,tile=2,ref=(0,0,1),ripple=.085)
        for i in range(6):
            d = (i-2.5)*.011
            style = 'hairSilver' if i in (1,4) else 'hair'
            lock = curve([(.023,-.357,1.516+d*.53,.001,.001),
                 (.075,-.391+.013*abs(i-2.5),1.511+d,.005,.003),(.136,-.383+.012*abs(i-2.5),1.496+d*.92,.006,.003),
                 (.185,-.347+.014*abs(i-2.5),1.477+d*.76,.004,.004),(.245+i*.002,-.247,1.473+d*.72,.0008,.001)])
            if i in (2,3):
                lock = [(x,y-.005,z,rx,ry) for x,y,z,rx,ry in lock]
            tube(s,f'WhiskerLock{i}_{suffix}','Head',style,lock,6,4,head,ref=(0,0,1))
        eye_bone = fixed('Eye_'+suffix)
        ex, ey, ez = side(EYE_CENTER)
        ey += EYE_SEAT
        aw, depth, ah = EYE_SIZE
        oval(eye,'Sclera_'+suffix,'Head','sclera',(ex,ey,ez),(aw,depth,ah),16,10,eye_bone,tile=2)
        for name, style, radius, extension in (('Iris','iris',.029,.0016),('Pupil','pupil',.0124,.0042)):
            coords = [(ex+sign*.004,ey-depth-extension,ez+.001)]
            faces, uv = [], []
            n,k = 18, (3 if name=='Iris' else 2)
            for j in range(1,k+1):
                for i in range(n):
                    a = TAU*i/n
                    dx,dz = radius*j/k*cos(a), radius*j/k*sin(a)
                    x,z = ex+sign*.004+dx,ez+.001+dz
                    y = ey-depth*sqrt(max(.02,1-((x-ex)/aw)**2-((z-ez)/ah)**2))-extension
                    coords.append((x,y,z))
            def st(i,j):
                a = TAU*i/n
                return (.5+.48*j/k*cos(a),.5+.48*j/k*sin(a))
            for i in range(n):
                h=(i+1)%n
                faces.append((0,1+i,1+h))
                uv.append(((.5,.5),st(i,1),st(h,1)))
                for j in range(1,k):
                    a,b=1+(j-1)*n,1+j*n
                    faces.append((a+i,b+i,b+h,a+h))
                    uv.append((st(i,j),st(i,j+1),st(h,j+1),st(h,j)))
            eye.add(name+'_'+suffix,'Head',style,coords,faces,uv,eye_bone,tile=2 if name=='Iris' else 1)
        oval(eye,'Catchlight_'+suffix,'Head','glint',(ex-.009,ey-depth-.0045,ez+.012),
             (.006,.0028,.0045),8,5,eye_bone)
        brow = []
        for x,z,rx,ry in ((.039,1.668,.005,.005),(.072,1.678,.014,.010),(.108,1.683,.012,.009),
                          (.145,1.676,.009,.008),(.177,1.666,.002,.002)):
            x *= sign
            point,_,_,_ = face_surface.ray_cast((x,-.46,z),(0,1,0))
            assert point is not None
            brow.append((x,point.y-.33*ry,z,rx,ry))
        tube(s,'Brow_'+suffix,'Head','hairSilver',brow,8,8,head,tile=2,ref=(0,0,1),ripple=.055)
        oval(s,'Ear_'+suffix,'Head','skin',side((.225,.022,1.586)),(.047,.035,.060),12,7,fixed('Ear_01_'+suffix))
        oval(s,'EarConcha_'+suffix,'Head','skinWarm',side((.248,-.001,1.586)),(.026,.015,.034),10,6,fixed('Ear_02_'+suffix))


def palm_and_fingers(s, sign, suffix, arm_weights):
    """圆截面前臂接掌及大鱼际，五指根部共用边环。"""
    widths = [.589,.600,.629,.631,.659,.661,.688,.691,.719,.730]
    ratios = [(x-.66)/.071 for x in widths]
    ring = [(j,edge) for edge,indices in ((-1,range(10)),(1,range(9,-1,-1))) for j in indices]
    coords, faces, uv, weights = [], [], [], []
    def vertex(co,weight):
        x,y,z = co
        p = (x*sign,y,z)
        weights.append(weight(p))
        coords.append(p)
        return len(coords)-1

    def face(ids,tex):
        faces.append(tuple(ids if sign==1 else reversed(ids)))
        uv.append(tuple(tex if sign==1 else reversed(tex)))

    rings = list(path([(.579,.008,1.130,.090,.104),(.606,-.018,1.054,.105,.105),
        (.630,-.045,1.003,.090,.086),(.654,-.076,.921,.060,.057),(.662,-.110,.869,.073,.054),
        (.660,-.147,.824,.077,.047),(.660,-.166,.794,.071,.032)],17))
    spans = len(rings)-1
    for index,(x,y,z,rx,ry) in enumerate(rings):
        t = index/(len(rings)-1)
        center = Vector((x,y,z))
        axis = (Vector(rings[min(index+1,spans)][:3])-Vector(rings[max(index-1,0)][:3])).normalized()
        across = (Vector((1,0,0))-axis*axis.x).normalized()
        back = across.cross(axis)
        palm = smoothstep((t-.70)/.30)
        for index_around,(j,edge) in enumerate(ring):
            ratio = ratios[j]
            arch = max(.23,sqrt(max(0,1-ratio*ratio)))
            angle = pi+TAU*(index_around+.5)/20
            round_section = center+across*(rx*cos(angle))+back*(ry*sin(angle))
            thenar = .018*exp(-((t-.84)/.115)**2-((ratio+.68)/.35)**2) if edge==-1 else 0
            y_shift = .012*(ratio+.22)*t*t
            z_shift = (.010*ratio+.007*(1-arch)+.003*cos((j-4)*pi/10))*t**6
            palm_section = Vector((x+rx*ratio,y+y_shift+edge*ry*arch-thenar,z+z_shift))
            co = round_section.lerp(palm_section,palm)
            co.y -= thenar*(1-palm)
            def arm_ring(p):
                own = arm_weights(p)
                origin = arm_weights(sleeve_anchor(sign))
                t = smoothstep(index/5)
                return {n:own.get(n,0)*t+origin.get(n,0)*(1-t) for n in own.keys()|origin.keys()}
            vertex(co,arm_ring)
    thumb_joint_row = 13
    for j in range(len(rings)-1):
        for i in range(20):
            if i==19 and thumb_joint_row<=j<thumb_joint_row+2:
                continue
            k = (i+1)%20
            face((20*j+k,20*j+i,20*(j+1)+i,20*(j+1)+k),
                 (((i+1)/20,.045+.42*j/spans),(i/20,.045+.42*j/spans),
                  (i/20,.045+.42*(j+1)/spans),((i+1)/20,.045+.42*(j+1)/spans)))
    cap = vertex((.579,.008,1.130),arm_weights)
    for i in range(20):
        face((i,(i+1)%20,cap),((.22+.015*cos(TAU*i/20),.021+.014*sin(TAU*i/20)),
             (.22+.015*cos(TAU*(i+1)/20),.021+.014*sin(TAU*(i+1)/20)),(.22,.021)))
    base = (len(rings)-1)*20
    for j in range(9):
        root = (base+j,base+19-j,base+18-j,base+j+1)
        if j%2==0:
            x = .07+.098*j
            face(root,((x,.480),(x,.524),(x+.05,.524),(x+.05,.480)))
            continue
        index = j//2
        digit = FINGERS[index+1]
        centers = finger(sign,digit)
        names = [f'{digit}_{n:02}_{suffix}' for n in (1,2,3)]
        def w(p):
            return limb_weight(p,centers,names,[.40,.5,.66])

        for v in root:
            weights[v] = {name: value*.58 for name,value in weights[v].items()}
            weights[v]['JNT_'+names[0]] = .42
        r = (.026,.027,.024,.020)[index]
        samples = [(abs(x),y,z) for x,y,z in centers]
        start = samples[0]
        nodes = [((start[0],start[1],start[2]-.004),(r*.62,r*.74)),(samples[1],(r*.83,r*.83)),
                 (samples[2],(r*.73,r*.76)),(samples[3],(r*.48,r*.51)),
                 ((samples[3][0],samples[3][1]-.003,samples[3][2]-.005),(r*.22,r*.20))]
        digit_rings = []
        samples = list(path([a+b for a,b in nodes],12))
        for row,(x,y,z,rx,ry) in enumerate(samples):
            section = []
            axis = (Vector(samples[min(row+1,12)][:3])-Vector(samples[max(0,row-1)][:3])).normalized()
            side = (Vector((1,0,0))-axis*axis.x).normalized()
            back = side.cross(axis)
            for i in range(8):
                angle = pi*(-.75-.25*i)
                dorsal = .0012*max(0,sin(angle))**4*exp(-((row-10)/1.55)**2)
                co = Vector((x,y,z))+side*(rx*cos(angle))+back*(ry*sin(angle)+dorsal)
                section.append(vertex(co,w))
            digit_rings.append(section)
        transition = []
        for i,tip in enumerate(digit_rings[0]):
            a,b = root[i//2],root[(i//2+1)%4]
            start = Vector(coords[a]).lerp(Vector(coords[b]),.5 if i%2 else 0)
            co = start.lerp(Vector(coords[tip]),.57)
            co.z -= .0017
            transition.append(vertex((abs(co.x),co.y,co.z),w))
        digit_rings.insert(0,transition)
        def st(n,t):
            return (.025+index*.246+.20*n/8,.548+.408*t/14)

        first = digit_rings[0]
        for i in range(4):
            a = i*2
            face((root[i],root[(i+1)%4],first[(a+2)%8],first[(a+1)%8]),
                 (st(a,0),st(a+2,0),st(a+2,1),st(a+1,1)))
            face((root[i],first[(a+1)%8],first[a]),(st(a,0),st(a+1,1),st(a,1)))
        for t,(a,b) in enumerate(zip(digit_rings,digit_rings[1:]),1):
            for i in range(8):
                k = (i+1)%8
                face((a[i],a[k],b[k],b[i]),(st(i,t),st(i+1,t),st(i+1,t+1),st(i,t+1)))
        end = vertex((nodes[-1][0][0],nodes[-1][0][1],nodes[-1][0][2]-.001),w)
        for i in range(8):
            a,b = st(i,0)[0], st(i+1,0)[0]
            face((digit_rings[-1][i],digit_rings[-1][(i+1)%8],end),((a,.965),(b,.965),((a+b)/2,.984)))
    j = thumb_joint_row
    root = [20*j,20*j+19,20*(j+1)+19,20*(j+2)+19,20*(j+2),20*(j+1)]
    bones = finger(sign,'Thumb')
    def thumb_weight(p):
        return limb_weight(p,bones,[f'Thumb_{k:02}_{suffix}' for k in (1,2,3)],[.43,.49,.67])

    origin = sum((Vector((abs(coords[i][0]),*coords[i][1:])) for i in root),Vector())/len(root)
    sections = [tuple(origin)+(.028,.025),(.592,-.158,.825,.026,.024),(.577,-.177,.804,.024,.022),
                (.573,-.200,.780,.021,.019),(.580,-.220,.768,.014,.013),(.584,-.226,.766,.006,.006)]
    samples = list(path(sections,10))
    axis = (Vector(samples[2][:3])-origin).normalized()
    plan_u = (Vector((0,-1,0))+axis*axis.y).normalized()
    plan_v = axis.cross(plan_u)
    contour = [Vector((abs(coords[i][0]),*coords[i][1:]))-origin for i in root]
    start = atan2(contour[0].dot(plan_v),contour[0].dot(plan_u))
    orientation = 1 if sum(a.cross(b).dot(axis) for a,b in zip(contour,contour[1:]+contour[:1]))>0 else -1
    previous = root
    for i in root:
        weights[i] = {name:value*.62 for name,value in weights[i].items()}
        weights[i]['JNT_Thumb_01_'+suffix] = .38
    for j,(x,y,z,rx,ry) in enumerate(samples[1:]):
        center = Vector((x,y,z))
        axis = (Vector(samples[min(j+2,10)][:3])-Vector(samples[j][:3])).normalized()
        u = (Vector((0,-1,0))+axis*axis.y).normalized()
        v = axis.cross(u)
        new = []
        for i in range(6):
            angle = start+orientation*TAU*i/6
            p = center+rx*cos(angle)*u+ry*sin(angle)*v
            new.append(vertex(p,thumb_weight))
        for i in range(6):
            k = (i+1)%6
            a,b_ = .006+.45*i/6,.006+.45*(i+1)/6
            lo,hi = .526+.018*j/10,.526+.018*(j+1)/10
            face((previous[i],previous[k],new[k],new[i]),((a,lo),(b_,lo),(b_,hi),(a,hi)))
        previous = new
    end = vertex((.587,-.229,.765),thumb_weight)
    for i in range(6):
        k = (i+1)%6
        face((previous[i],previous[k],end),((.475+.004*cos(TAU*i/6),.533+.007*sin(TAU*i/6)),
             (.475+.004*cos(TAU*k/6),.533+.007*sin(TAU*k/6)),(.475,.533)))
    s.add('Forearm_'+suffix,'Hands','handSkin',coords,faces,uv,weights,tile=4)
    return BVHTree.FromPolygons(coords,faces)


def build_wristband(s, skin, sign, suffix, weighting):
    center = Vector((sign*.650,-.075,.932))
    axis = Vector((sign*.32,-.35,-.88)).normalized()
    x = (Vector((1,0,0))-axis*axis.x).normalized()
    y = axis.cross(x)
    coordinates,faces,uv = [],[],[]
    sides = 18
    for along,depth in ((-.013,-.0016),(-.013,.0065),(.013,.0065),(.013,-.0016)):
        base = center+axis*along
        for i in range(sides):
            a = TAU*i/sides
            outward = x*cos(a)+y*sin(a)
            point,_,_,_ = skin.ray_cast(base+outward*.17,-outward)
            assert point is not None,(suffix,i)
            coordinates.append(tuple(point+outward*depth))
    for ring in range(4):
        following = (ring+1)%4
        for i in range(sides):
            k = (i+1)%sides
            faces.append((ring*sides+i,ring*sides+k,following*sides+k,following*sides+i))
            uv.append(((i/sides,.245*ring),((i+1)/sides,.245*ring),
                       ((i+1)/sides,.245*(ring+1)),(i/sides,.245*(ring+1))))
    s.add('CuffMetal_'+suffix,'Hands','brassEdge',coordinates,faces,uv,weighting)


def build_hands(h):
    for sign,suffix in ((1,'L'),(-1,'R')):
        shoulder,elbow,wrist,hand = arm(sign)
        arm_names = [x+'_'+suffix for x in ('UpperArm','LowerArm','Hand')]
        aw = lambda co:limb_weight(co,[shoulder,elbow,wrist,hand],arm_names,[.52,.52,.68])
        skin = palm_and_fingers(h,sign,suffix,aw)
        build_wristband(h,skin,sign,suffix,aw)


def build_knit(b, torso):
    """领圈、躯干、袖根和翻卷袖口均由同一套连续四边面组成。"""
    sides = 32
    heights = (.676,.735,.790,.855,.916,.969,1.023,1.081,1.137,1.183,1.222,1.267,1.304,
               1.331,1.347,1.360,1.369,1.376,1.372,1.366)
    profile = [(.676,.350,.285,.027),(.745,.431,.365,.008),(.920,.496,.399,.006),
               (1.091,.473,.363,.022),(1.245,.452,.305,.046),(1.300,.425,.273,.052),
               (1.33,.348,.230,.039),(1.358,.244,.182,.030),(1.376,.192,.162,.035)]
    openings = [(21,27,9,13,1,'L'),(5,11,9,13,-1,'R')]
    points,weights,faces,uv,zones = [],[],[],[],[]
    grid = {}
    def vertex(co,w):
        points.append(tuple(co))
        weights.append(w)
        return len(points)-1

    def polygon(ids,coords,zone):
        faces.append(ids)
        uv.append(coords)
        zones.append(zone)

    def shell_weight(co):
        x,y,z = co
        w = torso(co)
        shoulder = .54*smoothstep((abs(x)-.278)/.175)*smoothstep((z-1.148)/.124)
        suffix = 'L' if x>=0 else 'R'
        if shoulder:
            w = {n:q*(1-shoulder) for n,q in w.items()}
            w['JNT_UpperArm_'+suffix] = shoulder*.75
            w['JNT_Clavicle_'+suffix] = shoulder*.25
        return w

    for j,z in enumerate(heights):
        rx,ry,cy = profile_at(profile,min(z,1.376))
        if j>=17:
            rx,ry,cy = (.194,.169,.035) if j==17 else (.186,.161,.035)
        for i in range(sides):
            if any(a<i<b and c<j<d for a,b,c,d,_,_ in openings):
                continue
            angle = TAU*(i/sides-.5)
            pinch = 1+.016*sin(8*angle+z*23)+.008*sin(13*angle-z*38)
            dip = .039*max(0,cos(angle))**3*smoothstep((z-1.308)/.068)
            underarm = .063*abs(sin(angle))**2*exp(-((z-1.120)/.132)**2)
            co = ((rx-underarm)*sin(angle)*pinch,cy-ry*cos(angle)*pinch,z-dip)
            grid[i,j] = vertex(co,shell_weight(co))
    for j in range(len(heights)-1):
        v,w = .033+.555*j/(len(heights)-1),.033+.555*(j+1)/(len(heights)-1)
        for i in range(sides):
            if any(a<=i<b and c<=j<d for a,b,c,d,_,_ in openings):
                continue
            k = (i+1)%sides
            zone = 'Lower' if (heights[j]+heights[j+1])*.5<1.03 else 'Upper'
            polygon((grid[i,j],grid[k,j],grid[k,j+1],grid[i,j+1]),
                    ((i/sides,v),((i+1)/sides,v),((i+1)/sides,w),(i/sides,w)),zone)
    cap = vertex((0,.027,heights[0]),torso((0,.027,heights[0])))
    for i in range(sides):
        k = (i+1)%sides
        polygon((grid[k,0],grid[i,0],cap),
                tuple((.75+.012*cos(TAU*q/sides),.016+.012*sin(TAU*q/sides)) for q in (k,i))+((.75,.016),),'Lower')

    shoulder_edges = set()
    for a,b_,c,d,sign,suffix in openings:
        root = [grid[i,j] for i,j in rect_loop(a,b_,c,d)]
        shoulder_edges.update(root)
        count = len(root)
        center = sum((Vector(points[i]) for i in root),Vector())/count
        axis = Vector((sign*.31,-.28,-.90)).normalized()
        front = Vector((0,-1,0))-axis*(-axis.y)
        front.normalize()
        top = axis.cross(front).normalized()
        shoulder,elbow,wrist,palm = arm(sign)
        names = [name+'_'+suffix for name in ('UpperArm','LowerArm','Hand')]
        series = ((.16,.124,.139),(.35,.137,.146),(.55,.143,.148),(.71,.137,.147),
                  (.82,.137,.148),(.94,.141,.151),(1.0,.137,.148),(.98,.129,.140),(.89,.125,.135))
        anchor = sleeve_anchor(sign)
        end = anchor+axis*.018
        offsets = [Vector(points[i])-center for i in root]
        initial = atan2(offsets[0].dot(top)/.12,offsets[0].dot(front)/.19)
        orientation = 1 if sum(p.cross(q).dot(axis) for p,q in zip(offsets,offsets[1:]+offsets[:1]))>0 else -1
        anchor_weights = limb_weight(anchor,[shoulder,elbow,wrist,palm],names,[.52,.52,.68])
        u0 = .012 if sign==1 else .512
        previous = root
        for j,(t,thickness,width) in enumerate(series):
            ring = []
            ring_center = center.lerp(end,t).lerp(end-axis*.157*(1-t),smoothstep((t-.35)/.38))
            for k,i in enumerate(root):
                origin = Vector(points[i])
                angle = initial+orientation*TAU*k/count
                circular = ring_center + front*(width*cos(angle))+top*(thickness*sin(angle))
                straight = origin+axis*(.17*t)
                co = straight.lerp(circular,smoothstep((j+1)/3))
                local = anchor_weights if j>=3 else limb_weight(ring_center,[shoulder,elbow,wrist,palm],names,[.52,.52,.68])
                mix = smoothstep((j+1)/4)
                w = {n:weights[i].get(n,0)*(1-mix)+local.get(n,0)*mix for n in weights[i].keys()|local.keys()}
                ring.append(vertex(co,w))
            for i in range(count):
                k = (i+1)%count
                v,w = .623+.36*j/len(series),.623+.36*(j+1)/len(series)
                x,y = u0+.477*i/count,u0+.477*(i+1)/count
                polygon((previous[i],previous[k],ring[k],ring[i]),((x,v),(y,v),(y,w),(x,w)),
                        'Hands' if j>=4 else 'Upper')
            previous = ring
    # 放松接袖口周围三道环线。翻卷袖口和领圈保留各自的截面。
    neighbors = [set() for _ in points]
    for face in faces:
        for first,second in zip(face,face[1:]+face[:1]):
            neighbors[first].add(second)
            neighbors[second].add(first)
    frontier = shoulder_edges
    relaxation = {}
    for amount in (.66,.49,.25,.10):
        relaxation.update({i:amount for i in frontier})
        frontier = {j for i in frontier for j in neighbors[i]}-relaxation.keys()
    coordinates = [Vector(p) for p in points]
    for _ in range(5):
        relaxed = {i:coordinates[i].lerp(sum((coordinates[j] for j in neighbors[i]),Vector())/len(neighbors[i]),amount)
                   for i,amount in relaxation.items()}
        for i,co in relaxed.items():
            coordinates[i] = co
    points = [tuple(p) for p in coordinates]
    b.add('KnitShell',zones,'knit',points,faces,uv,weights,tile=6)
    return BVHTree.FromPolygons(points,faces)


def build_apron_strap(b, knit, apron, torso):
    """沿针织衫表面连续采样宽带，胸前两端落在围裙搭扣。"""
    corners = [apron(.060,.986),(-.204,-.206,1.362),(-.184,-.092,1.432),(-.173,.065,1.450),
               (-.141,.151,1.407),(0,.185,1.384),(.141,.151,1.407),(.173,.065,1.450),
               (.184,-.092,1.432),(.204,-.206,1.362),apron(.940,.986)]
    samples = list(path(corners,32))
    fitted,normals = [],[]
    for i,seed in enumerate(samples):
        seed = Vector(seed)
        nearest,norm,_,_ = knit.find_nearest(seed)
        factor = smoothstep(min(i,32-i)/4)
        if factor<1:
            seed.y -= .004
        fitted.append(seed.lerp(nearest,factor))
        normals.append(Vector((0,-1,0)).lerp(norm,factor).normalized())

    points,faces,uv = [],[],[]
    for i,(center,normal) in enumerate(zip(fitted,normals)):
        axis = (fitted[min(i+1,32)]-fitted[max(0,i-1)]).normalized()
        across = axis.cross(normal).normalized()
        half_width = .020 + .002*cos(pi*i/16)
        fit = smoothstep(min(i,32-i)/4)
        for lateral,thickness in ((-1,.0018),(-1,.007),(1,.007),(1,.0018)):
            thickness += .0025*fit
            p = center+across*(lateral*half_width)
            thickness += .0034*exp(-((p.y-.146)/.035)**2-((abs(p.x)-.143)/.060)**2)
            nearest,surface_normal,_,_ = knit.find_nearest(p)
            p = (p+normal*thickness).lerp(nearest+surface_normal*thickness,fit)
            points.append(tuple(p))
    for j in range(32):
        for i in range(4):
            k = (i+1)%4
            faces.append((j*4+i,j*4+k,(j+1)*4+k,(j+1)*4+i))
            a,b_=.07+.85*j/32,.07+.85*(j+1)/32
            uv.append(((i/4,a),((i+1)/4,a),((i+1)/4,b_),(i/4,b_)))
    b.add('ApronNeckStrap','Upper','binding',points,faces,uv,torso,tile=3)


def build_outfit(b):
    torso = lambda p: blend(p[2],[(.66,'Pelvis'),(.83,'Spine_01'),(1.07,'Spine_02'),(1.24,'Chest')])
    knit = build_knit(b,torso)
    chest = fixed('Chest')
    panel(b,'HenleyPlacket','Upper','rib',3,4,lambda u,v:((.5-u)*.045,-.236-.097*v,1.309-.145*v),
          .005,chest,tile=2)
    for i in range(2):
        oval(b,f'HenleyButton{i}','Upper','button',(0,-.266-.028*i,1.271-i*.049),
             (.010,.004,.010),8,4,chest)

    apron_depth = [p[0] for p in path([(-.329,),(-.4,),(-.461,),(-.445,),(-.415,),(-.371,),(-.309,)],32)]

    def apron(u,v):
        x = (2*u-1)*(.389-.167*v**1.75)
        z = .553+.743*v+.03*(2*u-1)**2*(1-v)
        j = min(31,int(v*32))
        y = apron_depth[j] + (apron_depth[j+1]-apron_depth[j])*(v*32-j) + (x/.43)**2*.11
        y += (.022*(1-v)**2+.004)*cos(5*pi*(u-.04)+.6*v)+.003*sin(32*v+10*u)
        return x,y,z

    panel(b,'Apron',lambda z:'Lower' if z<1.087 else 'Upper','canvas',15,20,apron,.008,torso,tile=4)
    build_apron_strap(b,knit,apron,torso)

    def pocket(u,v):
        x,y,z = apron(.23+.54*u,.18+.30*v)
        return (x,y-.015-.016*sin(pi*u)*sin(pi*v),z+.015*cos(pi*u)*v)
    panel(b,'UtilityPocket','Lower','binding',14,8,pocket,.005,torso,tile=3)
    def stitching(label,zone,guide,n,weight):
        for i in range(n):
            nodes = [guide((i+k)/n) for k in (.12,.46,.81)]
            tube(b,label+str(i),zone,'thread',[tuple(p)+(.00115,.00115) for p in nodes],4,2,weight)
    stitching('PocketTopStitch','Lower',lambda t:(lambda p:(p[0],p[1]-.004,p[2]-.007))(pocket(t,1)),20,torso)
    for sign,suffix in ((1,'L'),(-1,'R')):
        x,y,z = apron(.955 if sign==1 else .045,.985)
        oval(b,'BibFastener_'+suffix,'Upper','brass',(x,y-.011,z-.012),(.029,.010,.029),12,5,chest,tile=1)
        oval(b,'FastenerRivet_'+suffix,'Upper','brass',(x,y-.021,z-.012),(.012,.004,.012),8,3,chest)
    spine = []
    for index in range(97):
        t = index/96
        x,y,z = apron(.055+.85*t,.967-.186*t-.077*sin(pi*t))
        spine.append(Vector((x,y-.020,z)))
    distances = [0.0]
    for a,p in zip(spine,spine[1:]):
        distances.append(distances[-1]+(p-a).length)
    spacing = distances[-1]/18
    for i in range(19):
        length = spacing*i
        j = min(95,next((k for k in range(96) if distances[k+1]>=length),95))
        center = spine[j].lerp(spine[j+1],(length-distances[j])/(distances[j+1]-distances[j]))
        tangent = (spine[min(j+4,96)]-spine[max(j-3,0)]).normalized()
        face_normal = Vector((0,-1,0))
        up = face_normal.cross(tangent).normalized()
        out = tangent.cross(up).normalized()
        minor_axis = (up + out*.21).normalized() if i%2==0 else (out-up*.22).normalized()
        positions = []
        for j in range(7):
            theta = TAU*j/6
            p = center + tangent*(.54*spacing*cos(theta)) + minor_axis*(.24*spacing*sin(theta))
            positions.append(tuple(p)+(.00235,.00235))
        tube(b,'WatchLink'+str(i),'Upper','brass',positions,4,6,torso,cap=False,ref=(0,1,0),loop=True)
    x,y,z=apron(.905,.780)
    x,y,z = x+.005,y-.026,z-.027
    oval(b,'WatchCase','Upper','brass',(x,y,z),(.034,.012,.038),14,6,torso,tile=2)
    rim = [(x+.030*cos(TAU*i/18),y-.011,z+.034*sin(TAU*i/18),.0033,.0032) for i in range(19)]
    tube(b,'WatchBezel','Upper','brassEdge',rim,5,18,torso,cap=False,loop=True,ref=(0,1,0))
    tube(b,'WatchCrown','Upper','brassEdge',[(x,y,z+.030,.005,.007),(x,y,z+.043,.010,.008),
                 (x,y,z+.052,.009,.007)],10,3,torso,ripple=.13)
    tube(b,'TrouserYoke','Lower','canvas',[(0,.074,.576,.310,.188),(0,.079,.620,.362,.228),
         (0,.071,.687,.413,.257),(0,.055,.761,.418,.287),(0,.032,.852,.365,.269)],
         28,12,torso,tile=3,ripple=.036)
    for sign,suffix in ((1,'L'),(-1,'R')):
        centers = leg(sign)
        leg_names = [x+'_'+suffix for x in ('Thigh','Calf','Foot')]
        lw = lambda co:limb_weight(co,centers,leg_names,[.66,.5,.62])
        tube(b,'Trouser_'+suffix,'Lower','canvas',[(sign*.253,.088,.132,.108,.111),
             (sign*.253,.086,.180,.123,.122),(sign*.255,.079,.276,.146,.143),
             (sign*.259,.091,.443,.157,.155),(sign*.246,.066,.557,.178,.182),
             (sign*.217,.056,.685,.209,.229),(sign*.206,.048,.790,.199,.243)],
             26,15,lw,tile=3,ripple=.087)
        tube(b,'TrouserHem_'+suffix,'Lower','binding',[(sign*.253,.089,.136,.112,.114),
             (sign*.253,.088,.143,.118,.121),(sign*.253,.088,.159,.119,.121)],
             18,4,lw,tile=2,ripple=.046)
        foot = fixed('Foot_'+suffix)
        tube(b,'Boot_'+suffix,'Shoes','leather',[(sign*.265,-.239,.070,.010,.018),
             (sign*.263,-.222,.079,.088,.045),(sign*.26,-.168,.080,.122,.058),
             (sign*.254,-.059,.091,.118,.071),(sign*.252,.056,.106,.109,.104),
             (sign*.253,.138,.092,.101,.085),(sign*.256,.182,.081,.047,.054)],
             22,10,foot,tile=2,ref=(1,0,0),ripple=.019,flatten=.023)
        tube(b,'Sole_'+suffix,'Shoes','sole',[(sign*.265,-.251,.016,.014,.012),
             (sign*.263,-.234,.020,.091,.021),(sign*.26,-.170,.020,.127,.021),
             (sign*.254,-.059,.020,.124,.021),(sign*.252,.056,.020,.115,.021),
             (sign*.253,.143,.020,.107,.021),(sign*.256,.185,.021,.048,.019)],
             18,6,foot,tile=2,ref=(1,0,0),flatten=0.0)
