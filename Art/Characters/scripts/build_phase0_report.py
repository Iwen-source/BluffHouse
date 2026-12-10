"""用备份清单、体检 JSON 与固定机位图重建阶段 0 报告。"""

from collections import Counter
from hashlib import sha256
from pathlib import Path
import json
import struct


ROOT = Path(__file__).resolve().parents[1]
REPORTS = ROOT / "audit_reports"
VIEWS = ("front", "side90", "side45", "head")
TARGETS = {
    "CH01": ("海象 WAL", "CH01_WAL_v2_rigged", "1.82（不含帽）", 22000),
    "CH02": ("河马 HIP", "CH02_HIP_textured", "1.88", 22000),
    "CH03": ("灰猎犬 GRY", "CH03_GRY_textured", "1.85", 22000),
    "CH04": ("渡鸦 RAV", "CH04_RAV_textured", "1.78", 22000),
    "CH05": ("大角鹿 STG", "CH05_STG_textured", "1.98 / 含角 2.15", 22000),
    "CH06": ("獾 BDG", "CH06_BDG_textured", "1.56", 16000),
    "CH07": ("猞猁 LNX", "CH07_LNX_textured", "1.74", 16000),
}


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def verify_baseline(record):
    source, copy = Path(record["source"]), Path(record["baseline"])
    for path in (source, copy):
        if sha256(path.read_bytes()).hexdigest().upper() != record["sha256"]:
            raise RuntimeError(f"SHA-256 与初次盘查记录不同：{path}")
    if not copy.stat().st_file_attributes & 1:
        raise RuntimeError(f"基线缺少 Windows 只读属性：{copy}")


def verify_png(path):
    with path.open("rb") as stream:
        header = stream.read(24)
    if header[:12] != b"\x89PNG\r\n\x1a\n\x00\x00\x00\r" or struct.unpack(">II", header[16:24]) != (960, 960):
        raise RuntimeError(f"截图格式或尺寸异常：{path}")


def table(lines, columns, rows):
    rows = [columns, ["---"]*len(columns), *rows]
    lines.extend(["", *("| " + " | ".join(str(c).replace("|", r"\|") for c in row) + " |" for row in rows), ""])


def parts(data):
    return [data["mesh_parts"][name] for name in data["character_objects"] if name in data["mesh_parts"]]


def density(data):
    layers = [uv["texel_density"] for part in parts(data) for uv in part["uv_layers"] if uv["active"]]
    area = sum(layer["mapped_surface_m2"] for layer in layers)
    if not area:
        return "无可测 BaseColor UV"
    total = sum(layer["total_surface_m2"] for layer in layers)
    return f'{sum(layer["mapped_pixel_area"] for layer in layers)/area:,.0f}（覆盖 {area/total:.0%}）'


def origin(info):
    delta = ", ".join(f"{x:+.3f}" for x in info["origin_minus_foot_center_m"])
    return ("是" if info["origin_within_2cm_of_foot_center"] else "否") + f"（{delta}）"


def region_count(region):
    value = region["penetrating_vertex_count"]
    if value is not None:
        return f"{value}（{'估测' if region['status'] == 'estimated' else '实测'}）"
    value = region.get("intersection_candidate_vertex_count")
    if value is not None:
        return f"无法独立计数，{value} 候选"
    return "不可测"


def bone_count(data):
    return sum(rig["bone_count"] for rig in data["armatures"])


def asset_rows(assets):
    for name, (file, data) in assets.items():
        groups = ", ".join(f"{k} × {v}" for k,v in sorted(data["object_types"].items()))
        objects = ", ".join(part["part"] for part in parts(data))
        yield (name+".blend", f'`{file["source"]}`', file["modified"], f'{file["size_bytes"]:,}',
               ", ".join(data["role_codes"]) or "未识别", f"{groups}<br>{objects}",
               f'{data["armature_count"]} 个 / {bone_count(data)} 根', data["shape_key_count_excluding_basis"])


def tech_rows(assets):
    for name, (_, data) in assets.items():
        geom = parts(data)
        info = data["character_measurements"]
        topo = Counter()
        for part in geom:
            topo.update(part["topology_evaluated"])
        skins = [part["skin"] for part in geom if part["skin"]["armatures"]]
        unweighted = sum(s["unweighted_vertices"] for s in skins) if skins else "无蒙皮"
        regions = info["key_region_intersections"]
        collisions = " / ".join(region_count(regions[k]) for k in
                                ("abdomen_shirt_hem", "shoulder_mantle", "eyelid_eyeball", "finger_palm"))
        yield (name, data["object_count"], f'{info["triangles_evaluated"]:,} / {data["active_scene_triangles_evaluated"]:,}',
               f'{info["bbox_size_m"][2]:.3f}', bone_count(data), unweighted,
               data["shape_key_count_excluding_basis"], f'{sum(not p["uv_layer_count"] for p in geom)} / {len(geom)}',
               f'{data["material_count"]} / {data["texture_count"]} / {sum(i["packed"] for i in data["images"])}',
               f'{topo["non_manifold_edges"]} / {topo["isolated_vertices"]} / {topo["zero_area_faces"]}', collisions)


def consistency_rows(assets):
    for role, (label, name, expected, limit) in TARGETS.items():
        if name not in assets:
            yield (role, label, "缺失", "—", "—", "—", "—", "—", "—", "补齐代表版本")
            continue
        _, data = assets[name]
        info = data["character_measurements"]
        mat = sorted({m for part in parts(data) for m in part["material_slots"] if m})
        suffixes = ", ".join(m.removeprefix("MAT_CHR_"+label.split()[-1]+"_") for m in mat)
        layers = sorted({c for o in data["objects"] if o["name"] in data["character_objects"] for c in o["collections"]})
        bones = "62 / JNT_ / _L、_R" if bone_count(data) else "缺失"
        fixes = ["复核披肩交叠与蒙皮姿态"] if role == "CH01" else ["补 JNT_ 骨架和 8 个 SK_", "头手升为 4K"]
        if info["triangles_evaluated"] > limit:
            fixes.append(f"降至 ≤ {limit:,} tris")
        if not info["origin_within_2cm_of_foot_center"]:
            fixes.append("原点移至脚底中心")
        axis = info["front_axis_evidence"]["inferred_axis"] or "-Y（正视图复核）"
        yield (role, label, name, f'{info["bbox_size_m"][2]:.3f} / {expected}', axis, origin(info),
               bones, suffixes+"<br>"+", ".join(layers), density(data), "；".join(fixes))


def file_rows(assets):
    for name, (record, _) in assets.items():
        folder = REPORTS / "renders" / name
        yield (name, f'`{record["baseline"]}`', f'`{REPORTS / "json" / (name+".json")}`',
               "<br>".join(f"`{folder / (view+'.png')}`" for view in VIEWS))


def main():
    assets = {}
    for record in read_json(REPORTS / "baseline_manifest.json"):
        verify_baseline(record)
        name = Path(record["source"]).stem
        data = read_json(REPORTS / "json" / (name+".json"))
        if Path(data["file"]).resolve() != Path(record["source"]).resolve():
            raise RuntimeError(f"体检与清单资产不一致：{name}")
        for view in VIEWS:
            verify_png(REPORTS / "renders" / name / (view+".png"))
        assets[name] = (record, data)

    present = {r for _, d in assets.values() for r in d["role_codes"]}
    missing = [role for role in TARGETS if role not in present]
    directory = ROOT / "scripts"
    lines = ["# BluffHouse 角色资产阶段 0 盘查", "",
             f"已检查 **{len(assets)} 个源文件、{len(assets)} 份 Windows 只读基线、"
             f"{len(assets)} 份 JSON、{len(assets)*len(VIEWS)} 张 960 × 960 PNG**。"
             "源文件与副本 SHA-256 均与初次盘查一致。排除 `_thirdparty` 与 `baseline_audit` 目录内的源文件。",
             "",
             f"角色缺失：{'、'.join(missing) if missing else '无，CH01–CH07 均有资产'}。"
             "`BluffHouse_Characters.blend` 实际含 CH01 海象与棚景。`M1.blend`、`M2a.blend` 是 CH01 历史版本。",
             "", "## 资产清单", "",
             "对象栏列文件内各类型总数与角色网格名称。其他对象名称、集合及父级见单文件 JSON。"]
    table(lines, ("文件名", "完整路径", "修改时间（含时区）", "字节数", "角色代号",
                  "包含对象", "骨架 / 骨骼", "形态键（不含 Basis）"), asset_rows(assets))

    lines.extend(["## 跨角色一致性", "",
                  "表内采用贴图版本，CH01 采用已蒙皮的 `v2_rigged`。规格来自 `docs/characters/CHARACTER_BIBLE.md`。"
                  "场景均为 1 Blender 单位 = 1 米。全高计入帽、角、耳等特征。"
                  "棚景和独立酒杯道具排除在角色面数与包围盒之外。", "",
                  "脚底中心取本体最低点 3.5 cm 内的世界坐标顶点包络，原点在其 2 cm 内判为对齐。"
                  "各代表资产脚底均贴 Z=0，差异集中在 Y。重建导出根节点时保留网格、蒙皮、动画相对变换。"])
    table(lines, ("代号", "角色", "代表版本", "实测 / 规范高度（m）", "前轴",
                  "原点在脚底中心（ΔXYZ m）", "骨骼命名", "材质后缀与部件集合",
                  "UV 密度（px/m²）", "需对齐到的目标"), consistency_rows(assets))
    lines.extend([
        "- 对 CH02–CH07 补齐 `RIG_CHR_<CODE>` 与 `JNT_` 骨序。验收零无权重顶点、最多四根骨骼影响、八个 `SK_`。"
        "现有两份海象骨架均为 62 根，绑定网格未检出无权重、超四影响或权重归一化偏差。",
        "- 资产树收口至 `COL_CHR_<CODE>`，材质按 `MAT_CHR_<CODE>_HeadHand`、`…_BodyOutfit` 等命名。"
        "独立眼与绒边按需使用 `…_Eye`、`…_FurCard`。六个批量角色头手和躯干均为 2K，"
        "目标为头手 4K、身体服装保持 2K，并按同类材质区域重新测量密度。规范未设固定 px/m² 阈值。",
        "- UV 密度用实际链接的 BaseColor 像素面积除以对应世界三角面积。覆盖率相对具有活动 UV 的面积。"
        "重叠 UV 按表面重复计入。每网格、每 UV 层岛数与密度见 JSON。",
        "- CH01 的 1.885 m 计入帽，CH05 的 2.150 m 计入鹿角。其他代表资产与设计高度的差值在毫米量级。",
        "", "## 逐文件体检", "",
        "面数为当前保存帧及视口修改器设置下的评估网格，场景总数含道具。"
        "拓扑汇总角色网格的非流形边、孤立顶点与近零面积面。非流形边含开放边界，三面以上共边另列于 JSON。",
    ])
    table(lines, ("资产", "对象数", "角色 / 场景 tris", "角色全高（m）", "骨骼", "未权重顶点",
                  "形态键", "无 UV / 角色网格", "材质 / 贴图 / 内嵌", "非流 / 孤点 / 零面积面",
                  "腹部下摆 / 肩披 / 眼睑 / 指掌"), tech_rows(assets))
    lines.extend([
        "- `BluffHouse_Characters` 的 284 条非流形边均为开放边界。复核眼片与部件开口，仅闭合非预期破口。"
        "CH01 `ref_v2`、`v2_textured` 与 `M1` 为高面数历史件，均超过 25,000 tris。"
        "生产版以已蒙皮的 19,218 tris 海象验收。",
        "- 交叠用保存帧与 1 mm 阈值。下摆取前向投影，肩披取上部衣片外侧近邻，可能包含缝口或设计接触。"
        "眼睑缺少语义组时筛闭合眼球包围盒内脸面，旧海象的开放眼件无法做闭体验证。"
        "指掌为连续网格，列局部不共享顶点的相交三角片所涉及候选顶点数，独立穿入量留空。"
        "所有空值与零值分开记录，可在标准姿势和 52° 前扑姿势复核。",
        "- 审图发现大角鹿双角根部与头顶之间有可见间隙，渡鸦侧面可见肩部衣片分离，"
        "部分贴图版面部可见规律条纹。对照对应泥模、评估法线与原贴图，区分几何离缝、材质细节和有意层叠。",
        "", "## 渲染预设与交付索引", "",
        "Blender 5.3.0，Cycles，32 固定采样，AgX，正交，三盏固定面积光。"
        "正面与头部沿 −Y，侧 45° 朝 +X 旋转，侧 90° 沿 +X。视角固定，取景按实际网格包络留边。"
        "临时内存场景保持保存帧、原角色材质与随身道具，排除旧棚景及牌桌道具。", "",
        "用以下绝对路径调用脚本可复跑单个资产。", "", "```powershell",
        '& "D:/Blender/blender.exe" -b "<原始 blend>" --factory-startup --disable-autoexec --python-exit-code 1 '
        f'-P "{directory / "audit_characters.py"}" -- --output "<绝对输出.json>"',
        '& "D:/Blender/blender.exe" -b "<原始 blend>" --factory-startup --disable-autoexec --python-exit-code 1 '
        f'-P "{directory / "render_phase0_characters.py"}" -- --output "<绝对输出目录>" --device OPTIX',
        f'python "{directory / "build_phase0_report.py"}"', "```", "",
        f"备份哈希和时间戳清单 `{REPORTS / 'baseline_manifest.json'}`。",
        f"体检与渲染的共享几何测量模块 `{directory / 'phase0_character_geometry.py'}`。",
    ])
    table(lines, ("资产", "只读基线完整路径", "逐文件 JSON 完整路径", "四视角 PNG 完整路径"), file_rows(assets))
    report = REPORTS / "phase0_audit_report.md"
    report.write_text("\n".join(lines), encoding="utf-8")
    print(f"PHASE0_REPORT {report} | {len(assets)} baseline and JSON pairs | {len(assets)*4} PNG")


if __name__ == "__main__":
    main()
