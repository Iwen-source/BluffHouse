# CH01 海象 M2 Round 2 色卡实测

BaseColor 为通过 Alpha Clip 的 RGBA 图素或 RGB 图素的 sRGB 均值，保留根尖过渡、阴影、磨边和局部污渍。粗糙度由 Mask A 反算，金属度读取 Mask R。数值验收允许一个 8 位量化步长。皮肤色每通道最大量化差 1，精细法线保持独立。规范 Hex 是各层配色锚点，混合后的实测均值列在下表。角膜保持 Coat 1.0、IOR 1.38、Roughness 0.03。

| 部件 | 目标 Hex | R 规范 | M 规范 | BaseColor 均值 | R 均值 | M 均值 | 图素数 |
|---|---|---|---|---|---:|---:|---:|
| 皮肤主色 | 5A4A42 | 0.52–0.74 | 0.00 | #5A4A42 | 0.7152 | 0.0000 | 5,595,814 |
| 腹部浅色 | 8E7766 | 0.68–0.78 | 0.00 | #877161 | 0.7292 | 0.0000 | 1,164,515 |
| 皮肤斑点 | 382A24 | 0.78 | 0.00 | #3D2F29 | 0.7804 | 0.0000 | 750,277 |
| 獠牙 | D9C7A3 / 8B6D4B | 0.35–0.58 | 0.00 | #B49C79 | 0.4593 | 0.0000 | 129,906 |
| 口腔与唇内缘 | 4E2326 | 0.28–0.38 | 0.00 | #562D2E | 0.3572 | 0.0000 | 20,315 |
| 巩膜 | D8CCB8 / 8A564C | 0.12 | 0.00 | #CEBDAB | 0.1216 | 0.0000 | 470,225 |
| 虹膜与瞳孔 | 8C5A1E / 2B1B10 / 0B0908 | 虹膜 0.08，角膜 0.03 | 0.00 | #69451C | 0.0784 | 0.0000 | 16,723 |
| 毛皮披肩 | 3E291E / C4B39A / 6F5844 | 0.78–0.88 | 0.00 | #806C58 | 0.8410 | 0.0000 | 334,907 |
| 水手毛线帽 | 4F1D22 / 6B3438 | 0.88–0.94 | 0.00 | #542126 | 0.8885 | 0.0000 | 117,678 |
| 皮带与挂环 | 331F16 | 0.45–0.68 | 0.00 | #331F16 | 0.4895 | 0.0000 | 179,507 |
| 黄铜扣与船锚 | B6863A / 4A3418 | 0.22–0.55 | 0.92 / 0.35 | #946C2F | 0.3576 | 0.7423 | 18,501 |
| 左右护腕 | A87B35 / D1A452 | 0.28–0.46 | 0.90 / 0.35 | #B5883F | 0.3477 | 0.7836 | 90,012 |
| 粗布裤 | 2F2724 / 4B3E34 | 0.84–0.92 | 0.00 | #352C27 | 0.8568 | 0.0000 | 412,380 |
| 水手皮靴 | 241813 / 4D3F33 | 0.40–0.88 | 0.00 | #392C23 | 0.6633 | 0.0000 | 268,822 |
| 木酒杯与铁箍 | 4A2F1E / 3D3A38 | 木 0.68，铁 0.42 | 木 0.00，铁 0.85 | #473123 | 0.6257 | 0.1733 | 126,991 |

## 面积与毛簇分布

- **披肩外表面毛皮覆盖 97.29%**（0.3050 / 0.3135 m²）。外侧由闭合皮基相对身体外法向和贴体距离筛选。图素按所在三角面的 UV 至实际面积比例加权，颜色须比皮基色更接近根尖色段，且达到根尖色段长度的 13%。只统计皮基表层，毛簇与毛卡不重复计面积。
- **皮肤斑点面积 10.23%**（0.4614 / 4.5105 m²）。采用同样的面积加权。斑点混合权重达到 0.65 才计入，口腔、眼睛、獠牙和服饰不计入分母。
- 八字须左侧 8 束、右侧 6 束毛卡，目标根色 `#4A3B31`、梢色 `#9A8A76`。水手靴的着色与粗糙度配方沿用 R1，鞋面法线采用两级随机粒纹。

| 披肩分层 | 束数 | 前肩及前胸根部 | 肩顶根部 | 平均延展 |
|---|---:|---:|---:|---:|
| WAL_Mantle_Fur_Tier_1 | 16 | 5 | 5 | 7.5 cm |
| WAL_Mantle_Fur_Tier_2 | 21 | 7 | 5 | 6.6 cm |
| WAL_Mantle_Fur_Tier_3 | 28 | 9 | 10 | 5.8 cm |
| WAL_Mantle_FurCard | 50 | 15 | 15 | 4.6 cm |

## UV 与贴图

- 22,364 角色 tris，含可拆附件 24,378 tris。本轮 12 张外部 PNG 共 **9.671 MB**（9,671,326 字节），位于 `textures/CH01_WAL/r2`。R1 的贴图仍在上一层，可独立打开。
- Alpha Clip 阈值为 0.45，双面。Normal 为 OpenGL Y+。Mask R/G/B/A 分别为金属度、AO、皮肤/Detail、光滑度。

| UV 集 | UV 岛 | 覆盖率 | 部件线密度最大偏差 |
|---|---:|---:|---:|
| HeadHand | 588 | 48.19% | 0.000% |
| BodyOutfit | 891 | 34.37% | 0.000% |
| Eye | 12 | 46.44% | 0.000% |
| FurCard | 186 | 34.85% | 0.000% |

| 外部 PNG | 字节 |
|---|---:|
| `T_CHR_WAL_BodyOutfit_BaseColor.png` | 675,861 |
| `T_CHR_WAL_BodyOutfit_Mask.png` | 447,085 |
| `T_CHR_WAL_BodyOutfit_Normal.png` | 1,674,006 |
| `T_CHR_WAL_Eye_BaseColor.png` | 139,691 |
| `T_CHR_WAL_Eye_Mask.png` | 12,637 |
| `T_CHR_WAL_Eye_Normal.png` | 4,544 |
| `T_CHR_WAL_FurCard_BaseColor.png` | 561,713 |
| `T_CHR_WAL_FurCard_Mask.png` | 47,862 |
| `T_CHR_WAL_FurCard_Normal.png` | 139,462 |
| `T_CHR_WAL_HeadHand_BaseColor.png` | 3,200,636 |
| `T_CHR_WAL_HeadHand_Mask.png` | 1,571,394 |
| `T_CHR_WAL_HeadHand_Normal.png` | 1,196,435 |

## 验收记录

Blender 5.3.0 重新打开成品后运行项目体检、局部穿插和 5 档眨眼检查。固定 4 机位由 Cycles OPTIX 渲染。通用 QA 与 R1 对照保留同一组提示：酒杯挂环与杯把的分离候选，以及将多材质 UV 叠图检查产生的合并 UV 提示。四个材质集已各自执行 UV 检查。

项目通用肩披筛查按最近面法向给出 R1 的 141 个及 R2 的 154 个候选顶点。对闭合皮基、三层毛簇与毛卡逐件复测，人体与披肩之间的三角面交叠和双向体积包含均为 0。

膝部表面沿用原裤料分区。皮肤斑点面积以外露的皮肤材质为准。

~~~text
WAL_M2 geometry {'character_triangles': 22364, 'scene_triangles': 24378, 'bones': 62, 'shape_keys': 8, 'unweighted': 0, 'nonmanifold': 0, 'flipped_winding': 0, 'degenerate_faces': 0}
WAL_COLOR_UV HeadHand triangles=11307 area=0.4819 overlap=0 out_of_bounds=0 degenerate=0
WAL_COLOR_UV BodyOutfit triangles=11735 area=0.3437 overlap=0 out_of_bounds=0 degenerate=0
WAL_COLOR_UV Eye triangles=768 area=0.4644 overlap=0 out_of_bounds=0 degenerate=0
WAL_COLOR_UV FurCard triangles=568 area=0.3485 overlap=0 out_of_bounds=0 degenerate=0
WAL_M2_R2 acceptance spots=10.2293% mantle=97.2945% texture_bytes=9671326
WAL_M2_R2 intersections {'body_or_shell_overlap': 0, 'groom_intersections': 0, 'groom_self_intersections': 0, 'eyelid_eye_overlap': 0} blink_samples=5 baseline_pairs=18
~~~
