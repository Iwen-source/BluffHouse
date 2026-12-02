# -*- coding: utf-8 -*-
"""生成 BluffHouse 架构图（PIL）。运行: python make_diagrams.py"""
import os, math
from PIL import Image, ImageDraw, ImageFont

FONT = r"C:\Windows\Fonts\msyh.ttc"
OUT = os.path.dirname(os.path.abspath(__file__))
INK = (31, 35, 40)
MUTED = (110, 118, 129)
BG = (250, 250, 248)
RED = (176, 58, 46)
BLUE = (44, 95, 138)
GREEN = (58, 110, 84)
LINE = (205, 210, 215)

def F(sz, bold=False):
    return ImageFont.truetype(FONT, sz, index=1 if bold else 0)

def tw(d, text, font):
    bb = d.textbbox((0, 0), text, font=font)
    return bb[2] - bb[0], bb[3] - bb[1]

def center(d, b, text, font, fill=INK):
    w, h = tw(d, text, font)
    d.text(((b[0] + b[2] - w) / 2, (b[1] + b[3] - h) / 2 - 2), text, font=font, fill=fill)

def pill(d, x, y, text, font, h=46, pad=17, fill=(255, 255, 255), outline=(165, 175, 185)):
    w, _ = tw(d, text, font)
    bw = w + pad * 2
    d.rounded_rectangle([(x, y), (x + bw, y + h)], radius=8, fill=fill, outline=outline, width=1)
    center(d, (x, y, x + bw, y + h), text, font)
    return x + bw

def arrow(d, p, q, color=INK, width=3, head=10):
    d.line([p, q], fill=color, width=width)
    ang = math.atan2(q[1] - p[1], q[0] - p[0])
    a1, a2 = ang + math.radians(150), ang - math.radians(150)
    d.polygon([q,
               (q[0] + head * math.cos(a1), q[1] + head * math.sin(a1)),
               (q[0] + head * math.cos(a2), q[1] + head * math.sin(a2))], fill=color)

def path_arrow(d, pts, color=INK, width=3, head=10):
    for i in range(len(pts) - 2):
        d.line([pts[i], pts[i + 1]], fill=color, width=width)
    arrow(d, pts[-2], pts[-1], color, width, head)

def title(d, W, text, sub=""):
    d.text((50, 30), text, font=F(38, True), fill=INK)
    if sub:
        d.text((52, 86), sub, font=F(19), fill=MUTED)
    d.line([(50, 120), (W - 50, 120)], fill=(222, 222, 216), width=2)

def label(d, x, y, text, font, fill=MUTED, anchor="mm"):
    w, h = tw(d, text, font)
    d.rectangle([(x - w / 2 - 6, y - h / 2 - 4), (x + w / 2 + 6, y + h / 2 + 4)], fill=BG)
    d.text((x, y), text, font=font, fill=fill, anchor=anchor)

# ---------- 1. 架构总览 ----------
def diagram_arch():
    W, H = 1600, 1030
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)
    title(d, W, "BluffHouse 架构总览", "单向依赖：表现层 → 网络层 → 规则内核；内核不引用 UnityEngine")

    layers = [
        ("View 表现层  ·  Unity 6 + URP", (223, 238, 250), BLUE,
         ["场景 / 相机 / 动画", "uGUI / 输入系统", "音频 AudioMixer", "本地化 CSV", "ClientStateMirror"]),
        ("Net 网络层  ·  FishNet 4 + Steam", (230, 241, 246), (70, 120, 150),
         ["INetworkSession", "MatchServer（权威裁判）", "消息协议 BinaryWriter", "TurnTimer / 断线托管", "Steam Lobby + SDR"]),
        ("Core 规则内核  ·  纯 C#（noEngineReferences）", (224, 241, 230), GREEN,
         ["MatchStateMachine", "Card / Deck / Hand", "DeterministicRng", "DomainEvent", "AI 三个大脑", "回放哈希"]),
    ]
    y = 150
    for name, fill, accent, items in layers:
        d.rounded_rectangle([(100, y), (1500, y + 200)], radius=14, fill=fill, outline=(170, 178, 186), width=2)
        d.rounded_rectangle([(100, y), (110, y + 200)], radius=6, fill=accent)
        d.text((132, y + 16), name, font=F(25, True), fill=INK)
        x, py = 132, y + 74
        for it in items:
            w, _ = tw(d, it, F(18))
            if x + w + 40 > 1470:
                x, py = 132, py + 58
            x = pill(d, x, py, it, F(18)) + 14
        if y < 600:
            arrow(d, (800, y + 202), (800, y + 278), color=BLUE, width=3, head=9)
            label(d, 852, y + 240, "调用（不反向）", F(16), BLUE)
        y += 230

    # Platform 旁挂
    py = 848
    d.rounded_rectangle([(100, py), (1500, py + 128)], radius=14, fill=(252, 240, 238), outline=RED, width=2)
    d.rounded_rectangle([(100, py), (110, py + 128)], radius=6, fill=RED)
    d.text((132, py + 14), "Platform 平台层（旁挂：只被网络层调用，不参与核心依赖）", font=F(22, True), fill=RED)
    x = 132
    for it in ["SteamService 回调泵", "SteamTransport（ITransport）", "语音 · 成就 · 举报"]:
        w, _ = tw(d, it, F(18))
        d.rounded_rectangle([(x, py + 66), (x + w + 36, py + 110)], radius=8, fill=(255, 255, 255), outline=(205, 165, 160), width=1)
        center(d, (x, py + 66, x + w + 36, py + 110), it, F(18))
        x += w + 66

    d.text((102, 992), "铁律：Core 不 using UnityEngine；View 不直接改 MatchState；所有合法性校验只在 MatchServer 一处。", font=F(17), fill=MUTED)
    img.save(os.path.join(OUT, "架构总览.png"))

# ---------- 2. 对局状态机 ----------
def diagram_fsm():
    W, H = 1600, 900
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)
    title(d, W, "吹牛牌局 · 对局状态机", "状态转移全部集中在 MatchStateMachine；客户端只能提交意图，不能推进状态")

    fs = F(21, True)
    fl = F(16)
    N = {
        "hall":  (110, 210, 320, 290, "大厅 Lobby", (234, 237, 241)),
        "deal":  (110, 340, 320, 420, "发牌 Dealing", (234, 237, 241)),
        "turn":  (400, 340, 640, 420, "出牌回合 Turn", (224, 241, 230)),
        "judge": (700, 210, 940, 290, "质疑判定 Judge", (252, 238, 236)),
        "wheel": (700, 340, 940, 420, "轮盘 Roulette", (252, 238, 236)),
        "round": (1000, 340, 1240, 420, "轮次结算 RoundEnd", (234, 237, 241)),
        "alive": (1000, 470, 1240, 550, "存活检查", (234, 237, 241)),
        "end":   (1300, 470, 1510, 550, "对局结束", (224, 241, 230)),
    }
    for k, (x0, y0, x1, y1, t, c) in N.items():
        d.rounded_rectangle([(x0, y0), (x1, y1)], radius=10, fill=c, outline=(160, 168, 176), width=2)
        center(d, (x0, y0, x1, y1), t, fs)

    def R(k): return (N[k][2], (N[k][1] + N[k][3]) / 2)
    def L(k): return (N[k][0], (N[k][1] + N[k][3]) / 2)
    def T(k): return ((N[k][0] + N[k][2]) / 2, N[k][1])
    def B(k): return ((N[k][0] + N[k][2]) / 2, N[k][3])

    arrow(d, B("hall"), T("deal"), BLUE, 3)
    label(d, 262, 321, "4 人进房", fl, BLUE)
    arrow(d, R("deal"), L("turn"), BLUE, 3)
    label(d, 360, 362, "各发 5 张", fl, BLUE)

    path_arrow(d, [R("turn"), (670, 380), (670, 250), L("judge")], RED, 3)
    label(d, 668, 315, "有人质疑", fl, RED)

    arrow(d, B("judge"), T("wheel"), RED, 3)
    label(d, 820, 315, "锁定出牌记录", fl, RED)

    arrow(d, R("wheel"), L("round"), BLUE, 3)
    label(d, 970, 362, "中弹/空枪", fl, BLUE)

    arrow(d, B("round"), T("alive"), BLUE, 3)
    label(d, 1120, 445, "结算完", fl, BLUE)

    # 出牌循环（Turn 自环：传给下一家）
    path_arrow(d, [(480, 420), (480, 492), (600, 492), (600, 421)], BLUE, 3)
    label(d, 540, 524, "出牌 / Pass → 下一家", fl, BLUE)

    # 存活检查 -> 下一轮（重新发牌）
    path_arrow(d, [(1120, 550), (1120, 648), (215, 648), (215, 421)], BLUE, 3)
    label(d, 700, 648, "仍在局中 → 下一轮（重发牌 + 重上膛）", fl, BLUE)

    path_arrow(d, [R("alive"), (1270, 510), L("end")], GREEN, 3)
    label(d, 1270, 486, "≤1 人", fl, GREEN)

    # 对局结束 -> 大厅（走左侧空档）
    path_arrow(d, [(1405, 550), (1405, 700), (78, 700), (78, 250), (110, 250)], MUTED, 2)
    label(d, 760, 700, "返回大厅 / 再来一局", fl, MUTED)

    notes = [
        "· 出牌只广播「谁出了几张」；牌面写进状态，永不下发",
        "· 质疑成立 → 出牌者进轮盘；不成立 → 质疑者进轮盘",
        "· 轮盘 6 膛 1 弹，中弹淘汰；下一轮重新上膛",
        "· 所有转移由 MatchServer 单点决策，同一 TurnSeq 幂等",
    ]
    for i, n in enumerate(notes):
        d.text((105, 742 + i * 26), n, font=F(16), fill=MUTED)
    img.save(os.path.join(OUT, "对局状态机.png"))

# ---------- 3. 网络时序 ----------
def diagram_seq():
    W, H = 1600, 1000
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)
    title(d, W, "一回合的网络时序", "客户端从不自算规则：提交意图 → 主机校验 → 广播事件 → 客户端重放")

    cols = [("主机 Host（权威）", 240), ("客户端 A（出牌者）", 700), ("客户端 B（旁观/质疑者）", 1180)]
    for name, x in cols:
        d.rounded_rectangle([(x - 180, 150), (x + 180, 198)], radius=10, fill=(232, 236, 240), outline=(160, 168, 176), width=2)
        center(d, (x - 180, 150, x + 180, 198), name, F(19, True))
        d.line([(x, 198), (x, 900)], fill=LINE, width=2)

    fs = F(16)
    steps = [
        (240, 260, 700, "① S2C DealPrivate：只给本人 5 张", BLUE),
        (700, 340, 240, "② C2S PlayCardsIntent{T1, [c3,c7], rank=Q}", RED),
        (240, 420, 700, "③ S2C PlayAccepted{T1, seatA, count=2, Q}", BLUE),
        (240, 500, 1180, "③ 同一帧广播给所有人（无牌面）", BLUE),
        (1180, 580, 240, "④ C2S ChallengeIntent{T1}", RED),
        (240, 660, 700, "⑤ S2C ChallengeResolved{lie=true}", BLUE),
        (240, 740, 1180, "⑤ 同步给 B：出牌者进轮盘", BLUE),
        (240, 820, 700, "⑥ S2C RouletteResult{survived=true, 膛=3}", BLUE),
    ]
    for x1, y, x2, text, color in steps:
        arrow(d, (x1, y), (x2, y), color, 2)
        cx = (x1 + x2) / 2
        w, h = tw(d, text, fs)
        d.rectangle([(cx - w / 2 - 8, y - h - 16), (cx + w / 2 + 8, y - 8)], fill=BG)
        d.text((cx, y - 10), text, font=fs, fill=color, anchor="mb")

    d.text((95, 928), "要点：同一回合内 TurnSeq 不变；重复提交按幂等返回；超时 30s 由主机代打（出真牌优先）。", font=F(16), fill=MUTED)
    d.text((95, 956), "红线：② 的牌面只存在于主机与出牌者本地；③ 的广播包里不得出现任何明牌字段。", font=F(16), fill=RED)
    img.save(os.path.join(OUT, "网络时序.png"))

os.makedirs(OUT, exist_ok=True)
diagram_arch()
diagram_fsm()
diagram_seq()
print("ok")