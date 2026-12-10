# CH01 海象 M2 Round 3 色卡实测

只修订 HeadHand BaseColor 的皮肤色素混合。R3 用 6 mm、14 mm 两尺度高斯羽化，再用宽过渡 smoothstep 与解剖区域权重控制。底色、细部 AO 及色素的定案 Hex 沿用 R2。

- 皮肤斑点覆盖 **10.25%**（0.4625 / 4.5105 m²）。覆盖定义为达到本轮最高目标权重 0.58 的 65%（绝对权重 0.377），按 UV 到网格实际面积加权。R2 的绝对阈值为 0.65，本轮低对比权重的覆盖率用归一化阈值计量。
- 混合权重实测最高 **0.580**。腹中核心区的衰减乘数最高 **0.118**，实际混合权重最高 **0.000**，计入覆盖的斑点面积 **0 m²**。
- 面积内改色皮肤图素 2,886,275，连带更新 UV 扩边 438,248。八字须、獠牙与口腔实占图素沿用 R2。

BaseColor 为最终 PNG 的 sRGB 混合均值。粗糙度与金属度复用已审核的 R2 材质分区口径，其 Mask PNG 经 SHA-256 比对逐字节一致。BaseColor 斑点行按本轮可见覆盖区采样，其 R/M 栏沿用锁定的斑点材质分区。

| 部件 | 目标 Hex | R 规范 | M 规范 | R3 BaseColor 均值 | 锁定 R 均值 | 锁定 M 均值 | 色彩图素数 |
|---|---|---|---|---|---:|---:|---:|
| 皮肤主色 | 5A4A42 | 0.52–0.74 | 0.00 | #5A4A42 | 0.7152 | 0.0000 | 5,589,124 |
| 腹部浅色 | 8E7766 | 0.68–0.78 | 0.00 | #887262 | 0.7292 | 0.0000 | 1,196,583 |
| 皮肤斑点 | 382A24 | 0.78 | 0.00 | #493A33 | 0.7804 | 0.0000 | 724,899 |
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

## 资产锁定与贴图预算

R3 共 12 张外部 PNG，合计 **8,361,583 字节（8.362 MB）**。11 张 R2 贴图哈希相同，唯一变化为 `T_CHR_WAL_HeadHand_BaseColor.png`。
几何拓扑、坐标、UV、角点法线、权重、骨架、形态键及材质槽均通过重开前后指纹比对。

| 贴图 | 字节 | SHA-256 与 R2 一致 |
|---|---:|---|
| `T_CHR_WAL_BodyOutfit_BaseColor.png` | 675,861 | 是 |
| `T_CHR_WAL_BodyOutfit_Mask.png` | 447,085 | 是 |
| `T_CHR_WAL_BodyOutfit_Normal.png` | 1,674,006 | 是 |
| `T_CHR_WAL_Eye_BaseColor.png` | 139,691 | 是 |
| `T_CHR_WAL_Eye_Mask.png` | 12,637 | 是 |
| `T_CHR_WAL_Eye_Normal.png` | 4,544 | 是 |
| `T_CHR_WAL_FurCard_BaseColor.png` | 561,713 | 是 |
| `T_CHR_WAL_FurCard_Mask.png` | 47,862 | 是 |
| `T_CHR_WAL_FurCard_Normal.png` | 139,462 | 是 |
| `T_CHR_WAL_HeadHand_BaseColor.png` | 1,890,893 | 本轮改色 |
| `T_CHR_WAL_HeadHand_Mask.png` | 1,571,394 | 是 |
| `T_CHR_WAL_HeadHand_Normal.png` | 1,196,435 | 是 |

## 验收记录

在 Blender 5.3.0 重开成品，复测几何、外链、披肩与须卡穿插，并检查 5 档眨眼。按固定预设用 Cycles OPTIX 渲染了正面、侧面 90°、侧面 45° 和头部特写。通用 QA 的配件分离及多材质 UV 合并提示与 R2 一致。

~~~text
WAL_M2_R3 pigment coverage=10.2548% max_mix=0.5800 belly_attenuation=0.1180 belly_max_mix=0.0000 changed_skin=2886275
WAL_M2_R3 build external_png=12 identical_to_r2=11 bytes=8361583
WAL_M2 geometry {'character_triangles': 22364, 'scene_triangles': 24378, 'bones': 62, 'shape_keys': 8, 'unweighted': 0, 'nonmanifold': 0, 'flipped_winding': 0, 'degenerate_faces': 0}
WAL_M2_R3 reopen geometry_uv_normals_match=1 external_png=12 body_overlaps=0 groom_cross=0 groom_self=0 blink_overlap=0 blink_samples=5 baseline_pairs=18
~~~

