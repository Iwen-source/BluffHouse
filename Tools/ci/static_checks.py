#!/usr/bin/env python3
"""无 Unity 许可证可跑的静态门禁：分层、文件行数、本地化表一致性。
Unity 编译与 EditMode/PlayMode 测试仍需本机 Unity，不在此冒充。"""
import glob
import json
import re
import sys

failures = []

# Core 纯 C#：禁止 UnityEngine
for f in glob.glob("Assets/_Project/Scripts/Core/**/*.cs", recursive=True):
    if "UnityEngine" in open(f, encoding="utf-8", errors="ignore").read():
        failures.append(f"Core 层引用 UnityEngine: {f}")

# asmdef 分层：Core 不引用任何程序集且 noEngineReferences
core_asmdef = json.load(open("Assets/_Project/Scripts/Core/BluffHouse.Core.asmdef", encoding="utf-8"))
if core_asmdef.get("references"):
    failures.append("BluffHouse.Core.asmdef 不应引用其他程序集")
if not core_asmdef.get("noEngineReferences"):
    failures.append("BluffHouse.Core.asmdef 必须 noEngineReferences=true")

# 单文件不超过 400 行（AGENTS.md 硬性规则）
for f in glob.glob("Assets/_Project/**/*.cs", recursive=True):
    n = len(open(f, encoding="utf-8", errors="ignore").readlines())
    if n > 400:
        failures.append(f"单文件超 400 行 ({n}): {f}")

# 本地化表：无重复 key、双语 key 集合一致、占位符一致
def load_csv(path):
    table, dup = {}, []
    for line in open(path, encoding="utf-8-sig"):
        line = line.strip()
        if not line or line.startswith("#") or "," not in line:
            continue
        key, value = line.split(",", 1)
        key = key.strip()
        if key in table:
            dup.append(key)
        table[key] = value.strip()
    return table, dup

zh, zh_dup = load_csv("Assets/_Project/Settings/Localization/Loc_zh-Hans.csv")
en, en_dup = load_csv("Assets/_Project/Settings/Localization/Loc_en.csv")
for dup in zh_dup + en_dup:
    failures.append(f"本地化重复 key: {dup}")
if set(zh) != set(en):
    failures.append(f"本地化 key 不一致 zh-only={sorted(set(zh)-set(en))} en-only={sorted(set(en)-set(zh))}")
for key in sorted(set(zh) & set(en)):
    if sorted(re.findall(r"\{\d+", zh[key])) != sorted(re.findall(r"\{\d+", en[key])):
        failures.append(f"本地化占位符不一致: {key}")

# 代码中引用的 ui./bot./char. key 必须存在（拼接型 key 以点结尾，跳过）
used = set()
for f in glob.glob("Assets/_Project/Scripts/**/*.cs", recursive=True):
    used |= set(re.findall(r'"((?:ui|bot|char)\.[a-z0-9_.]+)"', open(f, encoding="utf-8", errors="ignore").read()))
missing = sorted(k for k in used if not k.endswith(".") and k not in zh)
if missing:
    failures.append(f"代码引用但本地化表缺失的 key: {missing}")

if failures:
    print("STATIC CHECKS FAILED")
    for item in failures:
        print("-", item)
    sys.exit(1)
print(f"STATIC CHECKS OK (loc keys={len(zh)})")
