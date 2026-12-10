import struct
import zlib
from dataclasses import dataclass

import bpy
import numpy as np


# 颜色为 sRGB，粗糙度和金属度为线性材质参数。
STYLES = {
    'skin': ('695751', .58, 0), 'skinWarm': ('795A51', .56, 0), 'faceSkin': ('71574C', .56, 0),
    'handSkin': ('795A51', .57, 0),
    'mouth': ('302225', .36, 0), 'lip': ('583B39', .25, 0), 'nail': ('615152', .50, 0),
    'ivory': ('C9B48C', .47, 0), 'hair': ('3C3430', .66, 0), 'hairSilver': ('564A42', .65, 0),
    'knit': ('CBBFA8', .79, 0), 'rib': ('CBBFA8', .75, 0), 'canvas': ('2B2E31', .81, 0),
    'binding': ('363739', .77, 0), 'brass': ('B58B42', .34, .91), 'brassEdge': ('B58B42', .28, .94), 'button': ('5C5143', .54, 0),
    'thread': ('72695F', .80, 0), 'leather': ('40332E', .58, 0), 'sole': ('292724', .78, 0),
    'sclera': ('EAE3D8', .13, 0), 'iris': ('967344', .062, 0), 'pupil': ('231C1A', .064, 0),
    'glint': ('EBE8DB', .055, 0),
}


@dataclass(frozen=True)
class Island:
    style: str
    x0: int
    y0: int
    x1: int
    y1: int
    resolution: int

    def map(self, u, v):
        pad = 10 if self.resolution >= 2048 else 5
        return ((self.x0+pad+u*(self.x1-self.x0-2*pad))/self.resolution,
                (self.y0+pad+v*(self.y1-self.y0-2*pad))/self.resolution)


class Atlas:
    def __init__(self, part, resolution, grid=16):
        self.part, self.resolution = part, resolution
        self.grid = grid
        self.used = np.zeros((grid,grid), dtype=bool)
        self.islands = []
        self.material = bpy.data.materials.new('MAT_CHR_WAL_' + part)
        self.material.use_nodes = True

    def add(self, style, size):
        for y in range(self.grid-size+1):
            for x in range(self.grid-size+1):
                region = self.used[y:y+size,x:x+size]
                if region.any():
                    continue
                region[:] = True
                coord = lambda n: n*self.resolution//self.grid
                island = Island(style,coord(x),coord(y),coord(x+size),coord(y+size),self.resolution)
                self.islands.append(island)
                return island
        raise RuntimeError(f'{self.part} UV 图集没有 {size}×{size} 的空余区域')

    def bake(self, directory):
        n = self.resolution
        base = np.full((n,n,3), 120, dtype=np.uint8)
        normal = np.empty((n,n,3), dtype=np.uint8)
        normal[:] = (128,128,255)
        mask = np.empty((n,n,4), dtype=np.uint8)
        mask[:] = (0,255,0,100)
        for island in self.islands:
            paint(island,base,normal,mask)
        textures = {}
        for name, pixels in (('BaseColor',base),('Normal',normal),('Mask',mask)):
            path = directory / f'T_CHR_WAL_{self.part}_{name}.png'
            write_png(path,pixels)
            image = bpy.data.images.load(str(path),check_existing=True)
            image.colorspace_settings.name = 'sRGB' if name=='BaseColor' else 'Non-Color'
            if name == 'Mask':
                image.alpha_mode = 'CHANNEL_PACKED'
            textures[name] = image
            print(f'WAL_TEXTURE {path.name} {n}x{n} {path.stat().st_size} bytes',flush=True)
        self.connect(textures)
        return textures

    def connect(self, textures):
        tree = self.material.node_tree
        shader = next(n for n in tree.nodes if n.type == 'BSDF_PRINCIPLED')
        for i,(name,texture) in enumerate(textures.items()):
            node = tree.nodes.new('ShaderNodeTexImage')
            node.label = name
            node.image = texture
            node.location = (-640,(1-i)*265)
            if name == 'BaseColor':
                tree.links.new(node.outputs['Color'],shader.inputs['Base Color'])
            elif name == 'Normal':
                normal = tree.nodes.new('ShaderNodeNormalMap')
                normal.location = (-365,0)
                tree.links.new(node.outputs['Color'],normal.inputs['Color'])
                tree.links.new(normal.outputs['Normal'],shader.inputs['Normal'])
            else:
                channels = tree.nodes.new('ShaderNodeSeparateColor')
                channels.location = (-380,-240)
                tree.links.new(node.outputs['Color'],channels.inputs[0])
                tree.links.new(channels.outputs['Red'],shader.inputs['Metallic'])
                inverse = tree.nodes.new('ShaderNodeMath')
                inverse.operation = 'SUBTRACT'
                inverse.inputs[0].default_value = 1
                inverse.location = (-175,-220)
                tree.links.new(node.outputs['Alpha'],inverse.inputs[1])
                tree.links.new(inverse.outputs[0],shader.inputs['Roughness'])


def paint(island, base, normal, mask):
    style = island.style
    color, roughness, metal = STYLES[style]
    srgb = np.array([int(color[i:i+2],16) for i in (0,2,4)],dtype=np.float32)
    w,h = island.x1-island.x0,island.y1-island.y0
    pad = 10 if island.resolution>=2048 else 5
    u = ((np.arange(w,dtype=np.float32)-pad+.5)/max(1,w-2*pad))[None,:]
    v = ((np.arange(h,dtype=np.float32)-pad+.5)/max(1,h-2*pad))[:,None]
    p = (island.x0+7*island.y0)/303
    wave = lambda x: np.sin(2*np.pi*x)
    broad = .49*wave(2.7*u+1.9*v+p) + .29*wave(6.3*u-3.7*v+p) + .16*wave(10.4*u+12.1*v)
    grain = wave(83.1*u+16.2*v+p)*wave(71.7*v-5.2*u) + .5*wave(103.9*u-85.7*v)
    height = .035*grain
    shade = broad*.065 + grain*.016
    bias = np.zeros((h,w,3), dtype=np.float32)
    gl, metal_t = roughness + broad*.025, metal + 0*broad
    if style in ('skin','skinWarm','faceSkin','handSkin'):
        pores = (wave(91*u+68*v+.41*wave(29.1*v)+p)*wave(84*v-63*u) +
                 .51*wave(103*u-99*v)*wave(47*v+111*u+p))
        fold = np.maximum(0,wave(9.3*v+4.4*u+.6*wave(8.7*u)))**12*wave(5.7*u+2.8*v)**4
        marbling = wave(4.2*u-.5*v+.3*wave(5.2*v+p))*wave(3.1*v+.26*wave(4.3*u))
        height = .033*pores - fold*.037
        shade = .021*pores-.039*fold+.072*marbling+.035*broad
        warmth = np.maximum(0,wave(.66*v+.33*u+p))
        bias += warmth[...,None]*np.array([11,3,1],dtype=np.float32)
        gl += .01*fold
        if style=='faceSkin':
            longitude = (u-.5)*2*np.pi
            x,z = .229*np.sin(longitude),1.307+(v-.055)*.512/.89
            front = np.clip((np.cos(longitude)-.45)*3,0,1)
            nose = np.exp(-(x/.074)**4-((z-1.550)/.023)**4)*front
            lip = np.exp(-(x/.093)**6-((z-1.448)/.012)**4)*front
            nostrils = np.exp(-((np.abs(x)-.037)/.012)**2-((z-1.544)/.0065)**2)*front
            cheek = np.exp(-((np.abs(x)-.13)/.059)**2-((z-1.512)/.045)**2)*front
            bias += nose[...,None]*np.array([-44,-33,-30],dtype=np.float32)
            bias += lip[...,None]*np.array([-12,-25,-21],dtype=np.float32)
            bias += nostrils[...,None]*np.array([-23,-15,-16],dtype=np.float32)
            bias += cheek[...,None]*np.array([9,2,-1],dtype=np.float32)
            gl = gl-.32*np.maximum(nose,lip)
        if style=='handSkin':
            keratin = np.zeros_like(shade)
            for i in range(4):
                outline = ((u-(.100+.246*i))/.026)**4+((v-.887)/.055)**4
                keratin = np.maximum(keratin,np.clip((1-outline)*3,0,1))
            bias += keratin[...,None]*np.array([11,9,9],dtype=np.float32)
            gl -= .122*keratin
    elif style in ('knit','rib','canvas','binding','thread'):
        count = 64 if style == 'knit' else (42 if style == 'rib' else 74)
        ru = wave(count*u + .31*wave(32*v))
        rv = wave(69*v + .22*wave(count*u))
        weave = .54*ru + .37*rv + .32*ru*rv
        brushed = np.maximum(0,wave(19*u-3*v+p))**9 * wave(8*v)
        height += weave*.24 + brushed*.12
        shade += .072*weave+.032*brushed
        gl += .045*weave
    elif style in ('ivory','hair','hairSilver'):
        grooves = wave(54*u+.55*wave(3*v+2*u)) + .43*wave(97*u-.96*v)
        height += grooves*(.065 if style=='ivory' else .21)
        shade += grooves*(.018 if style=='ivory' else .083)
        if style=='ivory':
            shade -= .13*np.maximum(0,1-v)**2
            bias += (1-np.clip(v,0,1))[...,None]*np.array([1,-3,-9],dtype=np.float32)
    elif style in ('brass','brassEdge'):
        pits = broad + .24*wave(13*u+15*v+p)*wave(17*v-7*u) + .11*grain
        pit = np.clip((pits+.10)*2.3,0,1)
        scratches = np.clip(wave(75*u+9*v+.42*wave(5*v)+p)-.92,0,.10)*9
        rubbed = np.clip((wave(4*u-.7*v)*.45+.19)-pit*.64,0,1)
        height += .25*pit+.095*scratches
        shade += .16*rubbed+.08*scratches-.39*pit
        bias += pit[...,None]*np.array([-24,-10,3],dtype=np.float32)
        gl = np.clip((.24 if style=='brassEdge' else .265)+.19*pit-.061*rubbed-.022*scratches,.22,.42)
        metal_t = .96-.11*pit
    elif style == 'iris':
        r = np.sqrt((u-.5)**2+(v-.5)**2)/.48
        a = np.arctan2(v-.5,u-.5)
        fiber = np.sin(29*a+4.2*r)+.48*np.sin(63*a-7.2*r)
        shade = .09*fiber + .28*np.maximum(0,1-abs(r-.49)*2.4) - .64*np.clip((r-.80)*4.8,0,1)
        height *= .08
    elif style in ('sclera','pupil','glint'):
        height *= .045
        shade *= .35
    elif style == 'leather':
        pebble = wave(46*u+.3*wave(33*v))*wave(53*v+.3*wave(25*u))
        height += .27*pebble
        shade += .08*pebble

    x = slice(island.x0,island.x1)
    y = slice(island.y0,island.y1)
    base[y,x] = np.clip(srgb*(1+shade[...,None])+bias,2,249).astype(np.uint8)
    dy,dx = np.gradient(height)
    strength = .34 if style in ('faceSkin','skin','skinWarm','handSkin') else .72
    nx,ny = -dx*strength,-dy*strength
    nz = 1/np.sqrt(1+nx*nx+ny*ny)
    normal[y,x] = np.rint(np.stack((nx*nz,ny*nz,nz),axis=2)*127+128).astype(np.uint8)
    ao = np.clip(1.0 + .15*(height-np.mean(height)) - .10*np.maximum(0,broad),.72,1.0)
    mask[y,x,0] = np.rint(np.clip(metal_t,0,1)*255).astype(np.uint8)
    mask[y,x,1] = np.rint(ao*255).astype(np.uint8)
    mask[y,x,3] = np.rint(np.clip(1-gl,0,1)*255).astype(np.uint8)


def write_png(path, pixels):
    """直接写 RGBA 数据图，避免色彩转换以及金属遮罩的 Alpha 预乘。"""
    height,width,channels = pixels.shape
    def chunk(tag, data):
        return struct.pack('>I',len(data))+tag+data+struct.pack('>I',zlib.crc32(tag+data))

    # 对有方向性的织纹先用 PNG Sub 滤波，降低磁盘体积。
    rows = np.empty((height,width*channels+1),dtype=np.uint8)
    rows[:,0] = 1
    rows[:,1:channels+1] = pixels[::-1,0,:]
    rows[:,channels+1:] = (pixels[::-1,1:,:]-pixels[::-1,:-1,:]).reshape(height,-1)
    header = struct.pack('>IIBBBBB',width,height,8,2 if channels==3 else 6,0,0,0)
    path.write_bytes(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',header)
                     +chunk(b'IDAT',zlib.compress(rows.tobytes(),5))+chunk(b'IEND',b''))
