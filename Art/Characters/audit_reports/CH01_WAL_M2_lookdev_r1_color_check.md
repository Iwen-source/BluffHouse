# CH01 M2 R1 色卡参数实测

以 15 项定案色卡为准。色值为实际写入 PNG 的可见区域像素均值，混合边、磨边、根尖过渡和污渍纳入均值。Roughness 从 Mask A 反算，Metallic 读取 Mask R。两者以 8 位 PNG 储存。角膜由独立 Eye 材质设置 Coat 1.0、IOR 1.38、Coat Roughness 0.03。

护腕和铁箍的数值按色卡验收。铁箍磨边和氧化轮廓由法线和 Mask G 表达，Roughness 与 Metallic 沿用色卡单值。

| 部件 | 目标 Hex | 目标 Roughness | 目标 Metallic | BaseColor 均值 | R 均值（范围） | M 均值（范围） | 样本数 |
|---|---|---|---|---|---|---|---:|
| 皮肤主色 | 5A4A42 | 0.52–0.74 | 0.00 | #5B4B43 | 0.7133（0.5412–0.7412） | 0.0000（0.0000–0.0000） | 6,254,315 |
| 腹部浅色 | 8E7766 | 0.68–0.78 | 0.00 | #887262 | 0.7283（0.6784–0.7608） | 0.0000（0.0000–0.0000） | 1,199,758 |
| 皮肤斑点 | 382A24 | 0.78 | 0.00 | #42332D | 0.7804（0.7804–0.7804） | 0.0000（0.0000–0.0000） | 56,533 |
| 獠牙 | D9C7A3 / 8B6D4B | 0.35–0.58 | 0.00 | #B49C79 | 0.4593（0.3490–0.5804） | 0.0000（0.0000–0.0000） | 129,906 |
| 口腔与唇内缘 | 4E2326 | 0.28–0.38 | 0.00 | #562E2E | 0.3571（0.3098–0.3804） | 0.0000（0.0000–0.0000） | 20,315 |
| 巩膜 | D8CCB8 / 8A564C | 0.12 | 0.00 | #CEBDAB | 0.1216（0.1216–0.1216） | 0.0000（0.0000–0.0000） | 470,225 |
| 虹膜与瞳孔 | 8C5A1E / 2B1B10 / 0B0908 | 虹膜 0.08，角膜 0.03 | 0.00 | #69451C | 0.0784（0.0784–0.0784） | 0.0000（0.0000–0.0000） | 16,723 |
| 毛皮披肩 | 3E291E / C4B39A / 6F5844 | 0.78–0.88 | 0.00 | #604B3B | 0.8428（0.8000–0.8706） | 0.0000（0.0000–0.0000） | 286,380 |
| 水手毛线帽 | 4F1D22 / 6B3438 | 0.88–0.94 | 0.00 | #542126 | 0.8886（0.8784–0.9412） | 0.0000（0.0000–0.0000） | 116,773 |
| 皮带与挂环 | 331F16 | 0.45–0.68 | 0.00 | #331F16 | 0.4892（0.4510–0.6784） | 0.0000（0.0000–0.0000） | 177,886 |
| 黄铜扣与船锚 | B6863A / 4A3418 | 0.22–0.55 | 0.92 / 0.35 | #956D30 | 0.3550（0.2392–0.5490） | 0.7476（0.3490–0.9216） | 18,340 |
| 左右护腕 | A87B35 / D1A452 | 0.28–0.46 | 0.90 / 0.35 | #B5883E | 0.3476（0.2784–0.4510） | 0.7840（0.3882–0.9020） | 89,308 |
| 粗布裤 | 2F2724 / 4B3E34 | 0.84–0.92 | 0.00 | #352C28 | 0.8568（0.8392–0.9216） | 0.0000（0.0000–0.0000） | 408,610 |
| 水手皮靴 | 241813 / 4D3F33 | 0.40–0.88 | 0.00 | #392C23 | 0.6635（0.4000–0.8588） | 0.0000（0.0000–0.0000） | 266,664 |
| 木酒杯与铁箍 | 4A2F1E / 3D3A38 | 木 0.68，铁 0.42 | 木 0.00，铁 0.85 | #473123 | 0.6257（0.4196–0.6784） | 0.1735（0.0000–0.8510） | 126,104 |

## 外部贴图

总大小 **5,562,970 字节（5.563 MB）**。Mask R = Metallic，G = AO，B = 皮肤/Detail，A = Smoothness。Normal 为 OpenGL Y+。FurCard BaseColor 为 RGBA，Alpha Clip Threshold 0.45，URP Render Face = Both。

| 贴图 | 分辨率 | 字节 |
|---|---|---:|
| `D:\Gemini\Antigravity\workspace\BluffHouse\Art\Characters\textures\CH01_WAL\T_CHR_WAL_HeadHand_BaseColor.png` | 4096 × 4096 | 1,139,113 |
| `D:\Gemini\Antigravity\workspace\BluffHouse\Art\Characters\textures\CH01_WAL\T_CHR_WAL_HeadHand_Normal.png` | 4096 × 4096 | 606,321 |
| `D:\Gemini\Antigravity\workspace\BluffHouse\Art\Characters\textures\CH01_WAL\T_CHR_WAL_HeadHand_Mask.png` | 4096 × 4096 | 695,025 |
| `D:\Gemini\Antigravity\workspace\BluffHouse\Art\Characters\textures\CH01_WAL\T_CHR_WAL_BodyOutfit_BaseColor.png` | 2048 × 2048 | 539,273 |
| `D:\Gemini\Antigravity\workspace\BluffHouse\Art\Characters\textures\CH01_WAL\T_CHR_WAL_BodyOutfit_Normal.png` | 2048 × 2048 | 1,553,168 |
| `D:\Gemini\Antigravity\workspace\BluffHouse\Art\Characters\textures\CH01_WAL\T_CHR_WAL_BodyOutfit_Mask.png` | 2048 × 2048 | 419,752 |
| `D:\Gemini\Antigravity\workspace\BluffHouse\Art\Characters\textures\CH01_WAL\T_CHR_WAL_Eye_BaseColor.png` | 1024 × 1024 | 139,691 |
| `D:\Gemini\Antigravity\workspace\BluffHouse\Art\Characters\textures\CH01_WAL\T_CHR_WAL_Eye_Normal.png` | 1024 × 1024 | 4,544 |
| `D:\Gemini\Antigravity\workspace\BluffHouse\Art\Characters\textures\CH01_WAL\T_CHR_WAL_Eye_Mask.png` | 1024 × 1024 | 12,637 |
| `D:\Gemini\Antigravity\workspace\BluffHouse\Art\Characters\textures\CH01_WAL\T_CHR_WAL_FurCard_BaseColor.png` | 1024 × 1024 | 260,732 |
| `D:\Gemini\Antigravity\workspace\BluffHouse\Art\Characters\textures\CH01_WAL\T_CHR_WAL_FurCard_Normal.png` | 1024 × 1024 | 148,391 |
| `D:\Gemini\Antigravity\workspace\BluffHouse\Art\Characters\textures\CH01_WAL\T_CHR_WAL_FurCard_Mask.png` | 1024 × 1024 | 44,323 |

## UV 与资产预算

角色 21,838 tris，场景含配件 23,852 tris。各组以共同面积比对齐 UV 岛，再由 Blender 无重叠装箱。

| UV 集 | UV 岛 | 覆盖率 | 每部件线性密度最大偏差 |
|---|---:|---:|---:|
| HeadHand | 588 | 48.19% | 0.000% |
| BodyOutfit | 919 | 34.11% | 0.000% |
| Eye | 12 | 46.44% | 0.000% |
| FurCard | 155 | 34.76% | 0.000% |
