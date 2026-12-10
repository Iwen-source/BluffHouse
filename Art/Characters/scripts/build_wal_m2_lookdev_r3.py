"""从 M2 R2 另存 R3，仅在 HeadHand BaseColor 羽化皮肤色素。"""

import argparse
from collections import defaultdict
from hashlib import sha256
from itertools import combinations
import json
from pathlib import Path
import shutil
import sys

import bpy
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_wal_m2_lookdev_r2 as r2
from phase0_character_geometry import Surface
from texture_wal_ref_v2 import pads, raster_ids, triangle_tables
from verify_wal_geometry_r1 import eye_measurement, garment_metrics, protected_assets
from wal_m2_atlas import ID
from wal_m2_bake import write_png
from wal_m2_palette import ROLE, peak, ramp

NAME = "CH01_WAL_M2_lookdev_r3"
MAP_DIR = Path("textures/CH01_WAL/r3")
HEAD = "T_CHR_WAL_HeadHand_BaseColor.png"
CAP = .58
COVERAGE = CAP*.65
WIDTH = .24
STEP = .008


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def pixels(path):
    image = bpy.data.images.load(str(path), check_existing=False)
    try:
        w, h = image.size
        data = np.empty(w*h*4, np.float32)
        image.pixels.foreach_get(data)
        return np.rint(data.reshape(h,w,4)*255).astype(np.uint8)
    finally:
        bpy.data.images.remove(image)


def gaussian(field, sigma):
    radius = int(np.ceil(3*sigma))
    steps = np.arange(-radius,radius+1)
    weights = np.exp(-.5*(steps/sigma)**2)
    weights = (weights / weights.sum()).astype(np.float32)
    for axis in range(3):
        padding = [(0,0)]*3
        padding[axis] = (radius,radius)
        padded = np.pad(field,padding,mode="edge")
        n = field.shape[axis]
        filtered = np.zeros_like(field)
        slices = [slice(None)]*3
        for offset, weight in enumerate(weights):
            slices[axis] = slice(offset,offset+n)
            filtered += weight*padded[tuple(slices)]
        field = filtered
    return field


class PigmentField:
    def __init__(self, position):
        all_points = position.reshape(-1,3)
        self.origin = all_points.min(0)-.035
        extent = all_points.max(0)-self.origin+.035
        shape = np.ceil(extent/STEP).astype(int)+2
        field = np.empty(tuple(shape),np.float32)
        y,z = np.meshgrid(np.arange(shape[1]),np.arange(shape[2]),indexing="ij")
        x = np.zeros_like(y)
        for i in range(len(field)):
            x.fill(i)
            xyz = np.stack((x,y,z),axis=-1).reshape(-1,3).astype(np.float32)*STEP+self.origin
            detail = .67*r2.noise(xyz,35)+.23*r2.noise(xyz+.173,56)+.10*r2.noise(xyz-.081,24)
            field[i] = detail.reshape(y.shape)
        # 两种实际半径在空间域卷积，羽化跨 UV 岛连续。
        self.field = .70*gaussian(field,.006/STEP)+.30*gaussian(field,.014/STEP)

    def sample(self, p):
        xyz = (p-self.origin)/STEP
        ijk = np.floor(xyz).astype(np.int32)
        f = (xyz-ijk).astype(np.float32)
        x,y,z = ijk.T
        u,v,w = f.T
        g = self.field
        lower = (1-u)*((1-v)*g[x,y,z]+v*g[x,y+1,z])+u*((1-v)*g[x+1,y,z]+v*g[x+1,y+1,z])
        upper = (1-u)*((1-v)*g[x,y,z+1]+v*g[x,y+1,z+1])+u*((1-v)*g[x+1,y,z+1]+v*g[x+1,y+1,z+1])
        noise = (1-w)*lower+w*upper

        px,py,pz = p.T
        ax = abs(px)
        shoulders = peak(pz,1.337,.165)*peak(ax,.38,.35)*ramp((py+.20)/.23)
        temples = peak(pz,1.658,.10)*peak(ax,.235,.105)*ramp((py+.37)/.17)
        outer_arms = peak(pz,1.175,.21)*peak(ax,.642,.149)*ramp((ax-.48)/.155)
        flanks = peak(pz,.949,.275)*peak(ax,.405,.131)*ramp((ax-.19)/.175)
        zone = np.maximum.reduce((shoulders,temples,outer_arms,flanks))
        belly = (ramp((.365-ax)/.135)*ramp((pz-.671)/.072)
                 *ramp((1.365-pz)/.104)*ramp((-py-.102)/.084))
        attenuation = 1-.98*belly
        return .72*noise+.42*zone, ramp((zone-.09)/.57)*attenuation, attenuation, belly>=.90

    def calibrate(self, pos):
        bary = []
        for i in range(6):
            for j in range(6-i):
                u,v = (i+1/3)/6,(j+1/3)/6
                bary.append((1-u-v,u,v))
                if i+j<5:
                    u,v = (i+2/3)/6,(j+2/3)/6
                    bary.append((1-u-v,u,v))
        grid = np.einsum("ij,tjk->tik",np.asarray(bary,np.float32),pos).reshape(-1,3)
        values, influence, _, _ = self.sample(grid)
        area = np.repeat(r2.world_areas(pos)/len(bary),len(bary))
        lo,hi = .18,.80
        for _ in range(19):
            cutoff = (lo+hi)/2
            weight = CAP*influence*ramp((values-cutoff)/WIDTH)
            if area[weight>=COVERAGE].sum()/area.sum() > .102:
                lo = cutoff
            else:
                hi = cutoff
        return (lo+hi)/2


def head_uv():
    objects = [o for o in bpy.context.scene.objects if o.type=="MESH"]
    groups = r2.face_groups(objects)
    return triangle_tables(groups["HeadHand"])


def geometry_fingerprint():
    geometry = sorted((o for o in bpy.context.scene.objects if o.type=="MESH"),key=lambda o:o.name)
    rig = next(o for o in bpy.context.scene.objects if o.type=="ARMATURE")
    checksum = sha256(repr(r2.asset_signature(rig,geometry,set())).encode())
    for obj in geometry:
        mesh = obj.data
        state = (tuple(tuple(row) for row in obj.matrix_world),
                 tuple((p.material_index,p.use_smooth) for p in mesh.polygons),
                 tuple(m.name for m in mesh.materials),
                 tuple(tuple(n.vector) for n in mesh.corner_normals))
        checksum.update(repr(state).encode())
        for layer in mesh.uv_layers:
            uv = np.empty(2*len(layer.uv),np.float32)
            layer.uv.foreach_get("vector",uv)
            checksum.update(layer.name.encode())
            checksum.update(uv.tobytes())
    return checksum.hexdigest()


def edit_basecolor(path, destination):
    source = pixels(path)[:,:,:3].copy()
    result = source.copy()
    uv,pos,parts,_,_,_ = head_uv()
    size = len(source)
    ids = raster_ids(uv,size)
    xy = (uv*size).astype(np.float32)
    e,f = xy[:,1]-xy[:,0],xy[:,2]-xy[:,0]
    det = e[:,0]*f[:,1]-e[:,1]*f[:,0]
    pixel_area = r2.world_areas(pos)/(.5*abs(det))
    skin_faces = parts==ID["skin"]
    field = PigmentField(pos[skin_faces])
    cutoff = field.calibrate(pos[skin_faces])
    old_cutoff = r2.calibrate_spots(pos[skin_faces])
    areas = defaultdict(float)
    basecolor_measure = {}
    maxima = defaultdict(float)
    for lo in range(0,size,128):
        rows, cols = np.nonzero(ids[lo:lo+128]>=0)
        rows += lo
        t = ids[rows,cols]
        use = skin_faces[t]
        t, rows, cols = t[use],rows[use],cols[use]
        dx,dy = cols+.5-xy[t,0,0],rows+.5-xy[t,0,1]
        u = ((dx*f[t,1]-dy*f[t,0])/det[t]).astype(np.float32)
        v = ((e[t,0]*dy-e[t,1]*dx)/det[t]).astype(np.float32)
        # 运算顺序与 R2 一致，保留原底色、口腔内缘及凹槽 AO。
        p = np.einsum("ij,ijk->ik",np.stack((1-u-v,u,v),axis=1),pos[t])
        placeholder = np.zeros_like(p)
        bare,*_,roles = r2.look("skin",p,placeholder,placeholder[:,:2],float("inf"))
        pigment,*_ = r2.look("skin",p,placeholder,placeholder[:,:2],-float("inf"))
        value, influence, attenuation, belly = field.sample(p)
        weight = CAP*influence*ramp((value-cutoff)/WIDTH)
        mouth = roles==ROLE["口腔与唇内缘"]
        weight[mouth] = 0.
        weight_ratio = weight/(.86+.14*r2.noise(p,223))
        c = bare+weight_ratio[:,None]*(pigment-bare)
        result[rows,cols] = (2*np.rint(c/2)).astype(np.uint8)
        result[rows[mouth],cols[mouth]] = source[rows[mouth],cols[mouth]]
        covered = (weight>=COVERAGE)&~mouth
        roles[covered] = ROLE["皮肤斑点"]
        for role in np.unique(roles):
            same = roles==role
            row = basecolor_measure.setdefault(int(role),[np.zeros(3,dtype=np.uint64),0])
            row[0] += result[rows[same],cols[same]].sum(axis=0,dtype=np.uint64)
            row[1] += int(same.sum())
        area = pixel_area[t]
        areas["skin"] += float(area[~mouth].sum())
        areas["covered"] += float(area[covered].sum())
        areas["belly"] += float(area[belly].sum())
        areas["belly_covered"] += float(area[belly&covered].sum())
        maxima["mix_weight"] = max(maxima["mix_weight"],float(weight.max(initial=0)))
        maxima["belly_attenuation"] = max(maxima["belly_attenuation"],float(attenuation[belly].max(initial=0)))
        maxima["belly_mix_weight"] = max(maxima["belly_mix_weight"],float(weight[belly].max(initial=0)))

    filled = ids>=0
    changed = np.any(source!=result,axis=2)
    occupied_change_count = int(changed.sum())
    # 只更新改色皮肤图素对应的 UV 扩边，让獠牙、八字须和口腔保留原像素。
    gutter, nearest = pads(filled,6)
    touches_skin = changed.ravel()[nearest]
    outside = np.flatnonzero(gutter)[touches_skin]
    result.reshape(-1,3)[outside] = result.reshape(-1,3)[nearest[touches_skin]]
    write_png(destination,result)
    if not np.array_equal(pixels(destination)[:,:,:3],result):
        raise RuntimeError("PNG 写入和重读像素不一致")
    ratio = areas["covered"]/areas["skin"]
    if not (.08<=ratio<=.12 and areas["belly"]>0 and areas["belly_covered"]==0
            and maxima["belly_attenuation"]<=.15 and .45<=maxima["mix_weight"]<=.65):
        raise RuntimeError(f"斑点面积或混合超界 {areas} {maxima}")
    print(f"WAL_M2_R3 pigment coverage={ratio:.4%} max_mix={maxima['mix_weight']:.4f} "
          f"belly_attenuation={maxima['belly_attenuation']:.4f} "
          f"belly_max_mix={maxima['belly_mix_weight']:.4f} changed_skin={occupied_change_count}",flush=True)
    rgb = {role:{"texel_samples":n,"mean_srgb":(total/n).round(2).tolist(),
                 "mean_hex":"#"+"".join(f"{v:02X}" for v in np.rint(total/n).astype(int))}
           for role,(total,n) in basecolor_measure.items()}
    return {"coverage":ratio,"coverage_threshold":COVERAGE,"areas_m2":dict(areas),
            "maxima":dict(maxima),"changed_skin_texels":occupied_change_count,
            "updated_padding_texels":int(len(outside))},rgb


def write_report(path, report):
    m = report["pigment"]
    areas = m["areas_m2"]
    maxima = m["maxima"]
    lines = [
        "# CH01 海象 M2 Round 3 色卡实测","",
        "只修订 HeadHand BaseColor 的皮肤色素混合。R3 用 6 mm、14 mm 两尺度高斯羽化，"
        "再用宽过渡 smoothstep 与解剖区域权重控制。底色、细部 AO 及色素的定案 Hex 沿用 R2。","",
        f'- 皮肤斑点覆盖 **{m["coverage"]:.2%}**（{areas["covered"]:.4f} / {areas["skin"]:.4f} m²）。'
        f'覆盖定义为达到本轮最高目标权重 {CAP:.2f} 的 65%（绝对权重 {COVERAGE:.3f}），'
        "按 UV 到网格实际面积加权。R2 的绝对阈值为 0.65，本轮低对比权重的覆盖率用归一化阈值计量。",
        f'- 混合权重实测最高 **{maxima["mix_weight"]:.3f}**。'
        f'腹中核心区的衰减乘数最高 **{maxima["belly_attenuation"]:.3f}**，'
        f'实际混合权重最高 **{maxima["belly_mix_weight"]:.3f}**，计入覆盖的斑点面积 **0 m²**。',
        f'- 面积内改色皮肤图素 {m["changed_skin_texels"]:,}，连带更新 UV 扩边 {m["updated_padding_texels"]:,}。'
        "八字须、獠牙与口腔实占图素沿用 R2。",
        "",
        "BaseColor 为最终 PNG 的 sRGB 混合均值。粗糙度与金属度复用已审核的 R2 材质分区口径，"
        "其 Mask PNG 经 SHA-256 比对逐字节一致。BaseColor 斑点行按本轮可见覆盖区采样，"
        "其 R/M 栏沿用锁定的斑点材质分区。",
        "",
        "| 部件 | 目标 Hex | R 规范 | M 规范 | R3 BaseColor 均值 | 锁定 R 均值 | 锁定 M 均值 | 色彩图素数 |",
        "|---|---|---|---|---|---:|---:|---:|",
    ]
    for name,row in report["color_samples"].items():
        lines.append(f'| {name} | {row["target_hex"]} | {row["target_roughness"]} | {row["target_metallic"]} | '
                     f'{row["mean_hex"]} | {row["roughness_mean"]:.4f} | {row["metallic_mean"]:.4f} | {row["texel_samples"]:,} |')
    lines.extend(["","## 资产锁定与贴图预算","",
                  f'R3 共 12 张外部 PNG，合计 **{report["bytes_total"]:,} 字节'
                  f'（{report["bytes_total"]/1_000_000:.3f} MB）**。'
                  f'{report["identical_png_count"]} 张 R2 贴图哈希相同，唯一变化为 `{HEAD}`。',
                  "几何拓扑、坐标、UV、角点法线、权重、骨架、形态键及材质槽均通过重开前后指纹比对。",
                  "",
                  "| 贴图 | 字节 | SHA-256 与 R2 一致 |","|---|---:|---|"])
    for name,info in report["textures"].items():
        lines.append(f'| `{name}` | {info["bytes"]:,} | {"是" if info["matches_r2"] else "本轮改色"} |')
    path.write_text("\n".join(lines)+"\n",encoding="utf-8")


def build(source, output):
    r2_blend = source/"work"/(r2.NAME_R2+".blend")
    if Path(bpy.data.filepath).resolve()!=r2_blend:
        raise RuntimeError(f"请先以后台模式打开 {r2_blend}")
    original_sha = digest(r2_blend)
    before = geometry_fingerprint()
    prior = json.loads(bpy.context.scene["wal_m2_round2_report"])
    source_maps = source/r2.FUR_SUBDIR
    maps = output/MAP_DIR
    for folder in (maps,output/"work",output/"audit_reports"):
        folder.mkdir(parents=True,exist_ok=True)
    original = {p.name:p for p in sorted(source_maps.glob("*.png"))}
    if len(original)!=12 or HEAD not in original:
        raise RuntimeError("R2 外部贴图清单异常")
    checksums = {name:digest(path) for name,path in original.items()}
    pigment, colors = edit_basecolor(original[HEAD],maps/HEAD)
    files = {}
    for name,path in original.items():
        target = maps/name
        if name!=HEAD:
            shutil.copyfile(path,target)
        checksum = digest(target)
        same = checksum==checksums[name]
        if same!=(name!=HEAD):
            raise RuntimeError(f"文件改动范围错误：{name}")
        files[name] = {"bytes":target.stat().st_size,"sha256":checksum,"r2_sha256":checksums[name],"matches_r2":same}
    for image in bpy.data.images:
        if image.source!="FILE":
            continue
        name = Path(image.filepath).name
        if name not in files or image.packed_file:
            raise RuntimeError(f"贴图引用异常：{image.name}")
        image.filepath = "//../"+(MAP_DIR/name).as_posix()
    total = sum(row["bytes"] for row in files.values())
    if total>10_000_000 or digest(r2_blend)!=original_sha or geometry_fingerprint()!=before:
        raise RuntimeError("贴图预算或 R2 锁定检查失败")
    if any(digest(path)!=checksums[name] for name,path in original.items()):
        raise RuntimeError("R2 贴图哈希变化")
    color_samples = prior["samples"]
    for label in ("皮肤主色","腹部浅色","皮肤斑点"):
        color_samples[label].update(colors[ROLE[label]])
    r2.validate_colors(color_samples)
    report = {"source_r2_sha256":original_sha,"geometry_fingerprint":before,
              "geometry":prior["geometry"],"uv_density":prior["uv_density"],
              "affected_map":HEAD,"textures":files,"bytes_total":total,"identical_png_count":11,
              "pigment":pigment,"color_samples":color_samples}
    write_report(output/"audit_reports"/(NAME+"_color_check.md"),report)
    bpy.context.scene["wal_m2_round3_report"] = json.dumps(report,ensure_ascii=False)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(output/"work"/(NAME+".blend")),
                              relative_remap=False,copy=True,compress=True)
    print(f"WAL_M2_R3 build external_png={len(files)} identical_to_r2=11 bytes={total}",flush=True)


def verify(source, output):
    report = json.loads(bpy.context.scene["wal_m2_round3_report"])
    if geometry_fingerprint()!=report["geometry_fingerprint"]:
        raise RuntimeError("重开后几何指纹不匹配")
    if digest(source/"work"/(r2.NAME_R2+".blend"))!=report["source_r2_sha256"]:
        raise RuntimeError("R2 模型哈希变化")
    images = [im for im in bpy.data.images if im.source=="FILE"]
    if len(images)!=12:
        raise RuntimeError("外部贴图数目异常")
    for image in images:
        path = Path(bpy.path.abspath(image.filepath)).resolve()
        if image.packed_file or path.parent!=(output/MAP_DIR) or path.name not in report["textures"]:
            raise RuntimeError(f"贴图不是预期外部文件：{path}")
        row = report["textures"][path.name]
        if digest(path)!=row["sha256"] or digest(source/r2.FUR_SUBDIR/path.name)!=row["r2_sha256"]:
            raise RuntimeError(f"贴图哈希验证失败：{path.name}")

    skin = bpy.data.objects["SM_CHR_WAL_RigSkin"]
    objects = [o for o in bpy.context.scene.objects if o.type=="MESH"]
    geometry = r2.geometry_gate(skin.parent,skin,objects)
    if geometry!=report["geometry"]:
        raise RuntimeError("R2 几何计数变化")
    dg = bpy.context.evaluated_depsgraph_get()
    body = Surface.read(skin,dg,1)
    layers = r2.soft_accessories()
    cores = [bpy.data.objects[name] for name in (r2.MANTLE,"WAL_Mustache_L","WAL_Mustache_R")]
    surfaces = {o:Surface.read(o,dg,1) for o in layers+cores}
    trees = {o:s.tree() for o,s in surfaces.items()}
    body_hits = {o.name:garment_metrics(body,surfaces[o]) for o in layers+cores[:1]}
    cross = sum(len(trees[a].overlap(trees[b])) for a,b in combinations(trees,2) if a in layers or b in layers)
    inside = sum(r2.self_overlap(trees[o],surfaces[o].triangles) for o in layers)
    blink = {}
    for value in (0.,.25,.50,.75,1.):
        for side in ("L","R"):
            skin.data.shape_keys.key_blocks["SK_Blink_"+side].value = value
        bpy.context.view_layer.update()
        blink[str(value)] = eye_measurement(skin,dg,value)
    eye = sum(row[k] for row in blink.values() for k in ("intersecting_triangle_pairs",
                                                       "lid_vertices_inside_eye","socket_self_intersection_pairs"))
    body_total = sum(sum(check.values()) for check in body_hits.values())
    if any((cross,inside,eye,body_total)):
        raise RuntimeError(f"穿插复测失败：{body_total}, {cross}, {inside}, {eye}")
    baseline_count = protected_assets(source)
    report.update({"body_overlap_checks":body_hits,"groom_cross_pairs":cross,"groom_self_pairs":inside,
                   "blink_checks":blink,"protected_baseline_pairs":baseline_count})
    audit_path = output/"audit_reports/json"/(NAME+".json")
    audit = json.loads(audit_path.read_text(encoding="utf-8"))
    audit["round3"] = report
    audit_path.write_text(json.dumps(audit,ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
    print(f"WAL_M2_R3 reopen geometry_uv_normals_match=1 external_png={len(images)} "
          f"body_overlaps={body_total} groom_cross={cross} groom_self={inside} blink_overlap={eye} "
          f"blink_samples={len(blink)} baseline_pairs={baseline_count}",flush=True)


if __name__=="__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source-root",type=Path,default=Path(__file__).resolve().parents[1])
    parser.add_argument("--output-root",type=Path)
    parser.add_argument("--verify",action="store_true")
    argv = sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
    args = parser.parse_args(argv)
    source = args.source_root.resolve()
    output = args.output_root.resolve() if args.output_root else source
    (verify if args.verify else build)(source,output)
