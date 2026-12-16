"""HC P2 임시 도트 리소스 생성기.
MO-T1 스프라이트 팔레트(보라 계열 + 파랑/빨강 응원봉)에 맞춰 타일·소품·적·배경을 찍는다.
실행: python3 tools/gen_sprites.py  (hc-unity 폴더에서)
"""
import os, random
from PIL import Image

OUT = os.path.join(os.path.dirname(__file__), '..', 'Assets', 'HC', 'Resources', 'HC', 'Sprites')
os.makedirs(OUT, exist_ok=True)

def hx(s):
    s = s.lstrip('#'); return tuple(int(s[i:i + 2], 16) for i in (0, 2, 4)) + (255,)

P = {k: hx(v) for k, v in dict(
    OUT='1b1029', D1='1e163a', D2='261b45', M1='3a2a5e', M2='4a3e68', M3='56437f', L1='7660a8', L2='9d86cf',
    L3='bdb0d6', W='ece6f5', W2='f6eeff',
    B='4884ff', B2='2648c8', B3='c4dcff', R='ec3e56', R2='9e1e3a', R3='ffced4',
    V1='583050', V2='7a4868', V3='9c6082',
    A='ffb84a', A2='c46a2a', A3='ffe3a3',
    S0='0d0816', S1='150c24', S2='1e1132', S3='2c1741', S4='3e1c4c',
    G1='2f3346', G2='454a63', G3='6b7290', G4='9aa1bd').items()}
T = (0, 0, 0, 0)

def img(w, h): return Image.new('RGBA', (w, h), T)
def px(im, x, y, c):
    if 0 <= x < im.width and 0 <= y < im.height: im.putpixel((x, y), P[c] if isinstance(c, str) else c)
def rect(im, x, y, w, h, c):
    for j in range(y, y + h):
        for i in range(x, x + w): px(im, i, j, c)
def hline(im, x0, x1, y, c):
    for i in range(x0, x1 + 1): px(im, i, y, c)
def vline(im, x, y0, y1, c):
    for j in range(y0, y1 + 1): px(im, x, j, c)
def disc(im, cx, cy, r, c):
    for j in range(-r, r + 1):
        for i in range(-r, r + 1):
            if i * i + j * j <= r * r + r * 0.6: px(im, cx + i, cy + j, c)
def save(im, name): im.save(os.path.join(OUT, name + '.png'))
def strip(frames):
    w, h = frames[0].size; s = img(w * len(frames), h)
    for i, f in enumerate(frames): s.paste(f, (i * w, 0))
    return s

rnd = random.Random(42)

# ---------------- 타일 (16x16) ----------------
def tile_fill(variant=0):
    t = img(16, 16); rect(t, 0, 0, 16, 16, 'D1')
    # 콘크리트 블록 줄눈
    for y in (5, 11): hline(t, 0, 15, y, 'OUT')
    for (x, y0, y1) in ((4, 0, 4), (12, 6, 10), (7, 12, 15)): vline(t, x, y0, y1, 'OUT')
    for (x, y) in ((1, 1), (9, 2), (14, 7), (2, 8), (10, 13), (5, 14)): px(t, x, y, 'D2')
    for (x, y) in ((6, 2), (13, 3), (1, 7), (9, 8), (3, 13), (14, 13)): px(t, x, y, 'M1')
    if variant == 1:  # 튀어나온 철근
        for i in range(5): px(t, 3 + i, 9 - i // 2, 'V1')
        px(t, 8, 7, 'V2')
    return t

def tile_top(left=False, right=False):
    t = tile_fill()
    rect(t, 0, 0, 16, 4, 'M1'); hline(t, 0, 15, 0, 'L1'); hline(t, 0, 15, 1, 'M3'); hline(t, 0, 15, 4, 'OUT')
    for x in (3, 4, 10, 11, 12): px(t, x, 1, 'M2')
    for x in (6, 14): px(t, x, 0, 'L2')
    for x in (2, 9, 13): px(t, x, 3, 'M2')
    px(t, 7, 2, 'OUT'); px(t, 8, 3, 'OUT')  # 균열
    if left:
        vline(t, 0, 0, 15, 'M2'); vline(t, 1, 1, 15, 'M1'); px(t, 0, 0, 'OUT')
    if right:
        vline(t, 15, 0, 15, 'OUT'); vline(t, 14, 1, 15, 'M1'); px(t, 15, 0, 'OUT')
    return t

def tile_side(left):
    t = tile_fill()
    if left: vline(t, 0, 0, 15, 'M2'); vline(t, 1, 0, 15, 'M1')
    else: vline(t, 15, 0, 15, 'OUT'); vline(t, 14, 0, 15, 'M1')
    return t

def tile_girder():
    t = img(16, 16)
    rect(t, 0, 0, 16, 5, 'G1'); hline(t, 0, 15, 0, 'G4'); hline(t, 0, 15, 1, 'G3'); hline(t, 0, 15, 4, 'OUT')
    for x in (2, 13): px(t, x, 2, 'G4')
    # 트러스
    for i in range(10):
        px(t, 1 + i // 2 + i % 2, 5 + i, 'G2'); px(t, 14 - i // 2 - i % 2, 5 + i, 'G2')
    hline(t, 0, 15, 15, 'G1')
    for y in range(5, 16): px(t, 0, y, 'G1'); px(t, 15, y, 'G1')
    return t

tiles = [tile_top(), tile_fill(), tile_top(left=True), tile_top(right=True), tile_side(True), tile_side(False),
         tile_girder(), tile_fill(1)]
save(strip(tiles), 'tiles')

# ---------------- 이동 발판 48x8 ----------------
pl = img(48, 8)
rect(pl, 0, 0, 48, 6, 'G2'); hline(pl, 0, 47, 0, 'G4'); hline(pl, 0, 47, 5, 'OUT')
for x in range(3, 46, 6): px(pl, x, 2, 'OUT'); px(pl, x + 1, 3, 'G1')
for x in (4, 23, 24, 43): px(pl, x, 6, 'A'); px(pl, x, 7, 'A2')  # 박자에 맞춰 깜빡일 하단 램프
save(pl, 'platform')

# ---------------- 박자 터렛 16x16, 2프레임 (대기/발사) ----------------
def turret(fire):
    t = img(16, 16)
    rect(t, 3, 11, 10, 5, 'G1'); hline(t, 3, 12, 11, 'G3'); hline(t, 3, 12, 15, 'OUT')
    rect(t, 4, 4, 9, 8, 'G2'); hline(t, 4, 12, 4, 'G4'); vline(t, 12, 4, 11, 'OUT'); vline(t, 4, 5, 11, 'G3')
    rect(t, 0, 6, 5, 3, 'G1'); hline(t, 0, 4, 6, 'G3'); px(t, 0, 7, 'OUT')  # 포신 (왼쪽 향함)
    rect(t, 7, 6, 4, 3, 'OUT'); px(t, 8, 7, 'B' if not fire else 'B3'); px(t, 9, 7, 'B2' if not fire else 'B')
    if fire:
        px(t, 0, 7, 'B3'); px(t, 1, 7, 'W'); px(t, 0, 6, 'B'); px(t, 0, 8, 'B')
    return t
save(strip([turret(False), turret(True)]), 'turret')

# ---------------- 플랫포머 탄 8x8 (파랑 = Z로 막는다) ----------------
b = img(8, 8); disc(b, 3, 3, 3, 'B2'); disc(b, 3, 3, 2, 'B'); px(b, 3, 3, 'W'); px(b, 2, 3, 'B3'); px(b, 3, 2, 'B3')
save(b, 'bullet')

# ---------------- 전투 노트 ----------------
nb = img(12, 12); disc(nb, 5, 5, 5, 'B2'); disc(nb, 5, 5, 4, 'B'); disc(nb, 5, 5, 1, 'W'); px(nb, 3, 3, 'B3'); px(nb, 4, 3, 'B3')
save(nb, 'note_blue')
nr = img(12, 12)
for j in range(12):
    for i in range(12):
        d = abs(i - 5.5) + abs(j - 5.5)
        if d <= 6: px(nr, i, j, 'R2')
        if d <= 4.6: px(nr, i, j, 'R')
        if d <= 1.2: px(nr, i, j, 'W')
px(nr, 4, 3, 'R3'); px(nr, 3, 4, 'R3')
save(nr, 'note_red')
w1 = img(1, 1); px(w1, 0, 0, 'W2'); save(w1, 'pixel')

# ---------------- 회복 상자 16x16 (닫힘/열림) ----------------
def healbox(open_):
    t = img(16, 16)
    rect(t, 1, 6, 14, 10, 'M2'); hline(t, 1, 14, 15, 'OUT'); vline(t, 1, 6, 15, 'M3'); vline(t, 14, 6, 15, 'OUT')
    rect(t, 6, 9, 4, 4, 'V1'); hline(t, 6, 9, 10, 'R3'); vline(t, 7, 9, 12, 'R3'); vline(t, 8, 9, 12, 'R3'); hline(t, 6, 9, 11, 'R3')
    if not open_:
        rect(t, 0, 3, 16, 4, 'M3'); hline(t, 0, 15, 3, 'L2'); hline(t, 0, 15, 6, 'OUT'); px(t, 7, 6, 'A'); px(t, 8, 6, 'A')
    else:
        rect(t, 0, 0, 3, 7, 'M3'); vline(t, 0, 0, 6, 'L2'); rect(t, 3, 6, 10, 1, 'OUT')
        for (x, y) in ((6, 3), (9, 2), (7, 1), (11, 4)): px(t, x, y, 'A3')
    return t
save(strip([healbox(False), healbox(True)]), 'healbox')

# ---------------- 체크포인트 16x32 (꺼짐/켜짐): 작은 중계 안테나 ----------------
def checkpoint(on):
    t = img(16, 32)
    rect(t, 3, 26, 10, 6, 'G1'); hline(t, 3, 12, 26, 'G3'); hline(t, 3, 12, 31, 'OUT')
    vline(t, 7, 6, 25, 'G2'); vline(t, 8, 6, 25, 'G1')
    for y in (10, 15, 20): hline(t, 5, 10, y, 'G2')
    c, c2 = ('A', 'A3') if on else ('M1', 'M2')
    disc(t, 7, 4, 3, c); px(t, 6, 3, c2); px(t, 7, 3, c2)
    rect(t, 5, 27, 6, 3, 'OUT'); hline(t, 6, 6 + (4 if on else 0), 28, 'A' if on else 'M1')
    return t
save(strip([checkpoint(False), checkpoint(True)]), 'checkpoint')

# ---------------- 안내 단말기 16x16 ----------------
sg = img(16, 16)
rect(sg, 7, 10, 2, 6, 'G1'); rect(sg, 1, 1, 14, 10, 'G2'); hline(sg, 1, 14, 1, 'G4'); hline(sg, 1, 14, 10, 'OUT')
rect(sg, 3, 3, 10, 6, 'OUT')
for (x, y) in ((4, 4), (5, 4), (6, 4), (8, 4), (9, 4), (4, 6), (5, 6), (7, 6), (8, 6), (9, 6), (10, 6), (4, 7), (5, 7)): px(sg, x, y, 'A')
save(sg, 'sign')

# ---------------- 잔해·가로등·기둥 장식 ----------------
rb = img(16, 16)
for (x, y, w, h, c) in ((1, 11, 7, 5, 'M1'), (6, 8, 6, 8, 'D2'), (10, 12, 5, 4, 'M2'), (3, 13, 3, 3, 'M2')): rect(rb, x, y, w, h, c)
hline(rb, 6, 11, 8, 'M3'); hline(rb, 1, 7, 11, 'M3'); px(rb, 12, 7, 'V2'); px(rb, 13, 6, 'V2'); px(rb, 14, 5, 'V1')
save(rb, 'rubble')

def lamp(on):
    t = img(16, 48)
    vline(t, 7, 8, 47, 'G1'); vline(t, 8, 8, 47, 'G2'); rect(t, 5, 44, 6, 4, 'G1')
    hline(t, 2, 8, 7, 'G2'); rect(t, 1, 7, 4, 3, 'G1')
    if on:
        hline(t, 1, 4, 10, 'A3'); hline(t, 0, 5, 11, 'A');
        for (x, y) in ((1, 12), (3, 13), (2, 14)): px(t, x, y, 'A2')
    else: hline(t, 1, 4, 10, 'M1')
    return t
save(strip([lamp(True), lamp(False)]), 'lamp')

pil = img(16, 48)
rect(pil, 3, 6, 10, 42, 'D2'); vline(pil, 3, 6, 47, 'M1'); vline(pil, 12, 6, 47, 'OUT')
for (x, y) in ((3, 6), (4, 4), (5, 5), (6, 3), (8, 5), (9, 4), (11, 6)): rect(pil, x, y, 2, 3, 'D2')
for y in range(12, 48, 9): hline(pil, 4, 11, y, 'OUT')
px(pil, 6, 20, 'V1'); px(pil, 7, 21, 'V2')
save(pil, 'pillar')

# ---------------- 경비 드론 40x40: 대기1, 대기2, 발사, 과부하, 잔해 ----------------
def drone(kind):
    t = img(40, 40)
    if kind == 'wreck':
        rect(t, 6, 31, 28, 9, 'G1'); hline(t, 6, 33, 31, 'G3'); rect(t, 10, 34, 8, 3, 'OUT'); px(t, 12, 35, 'R2')
        for (x, y) in ((24, 28), (27, 26), (30, 29)): px(t, x, y, 'G2')
        return t
    bob = 1 if kind == 'idle2' else 0
    y0 = 6 + bob
    # 프로펠러 암
    hline(t, 4, 35, y0 + 2, 'G2'); hline(t, 2, 9, y0, 'G4' if kind != 'idle2' else 'G3'); hline(t, 30, 37, y0, 'G3' if kind != 'idle2' else 'G4')
    vline(t, 6, y0, y0 + 2, 'G1'); vline(t, 33, y0, y0 + 2, 'G1')
    # 육각 몸체
    for j in range(22):
        inset = max(0, 6 - j) if j < 6 else max(0, j - 15)
        hline(t, 8 + inset, 31 - inset, y0 + 4 + j, 'G2')
        px(t, 8 + inset, y0 + 4 + j, 'G3'); px(t, 31 - inset, y0 + 4 + j, 'OUT')
    hline(t, 14, 25, y0 + 4, 'G4')
    # 바이저
    rect(t, 11, y0 + 11, 18, 7, 'OUT')
    eye = {'idle1': 'R', 'idle2': 'R', 'fire': 'R3', 'overload': 'A'}[kind]
    rect(t, 13, y0 + 13, 7 if kind != 'fire' else 9, 3, eye)
    px(t, 14, y0 + 13, 'W' if kind in ('fire', 'overload') else 'R3')
    # 포신 (왼쪽)
    rect(t, 0, y0 + 20, 10, 4, 'G1'); hline(t, 0, 9, y0 + 20, 'G3'); px(t, 0, y0 + 21, 'R' if kind == 'fire' else 'OUT')
    if kind == 'fire':
        for (x, y) in ((0, y0 + 19), (0, y0 + 24)): px(t, x, y, 'R3')
    # 하단 안테나
    vline(t, 26, y0 + 26, y0 + 30, 'G2'); px(t, 26, y0 + 31, 'R' if kind != 'overload' else 'A')
    if kind == 'overload':
        for (x, y) in ((6, y0 + 6), (33, y0 + 10), (30, y0 + 24), (9, y0 + 27), (20, y0 + 1)): px(t, x, y, 'A3'); px(t, x + 1, y, 'A')
    return t
save(strip([drone(k) for k in ('idle1', 'idle2', 'fire', 'overload', 'wreck')]), 'drone')

# ---------------- 신호탑 (목표) 32x96, 2프레임 ----------------
def tower(on):
    t = img(32, 96)
    for j in range(20, 96):
        half = 3 + (j - 20) * 10 // 76
        px(t, 15 - half, j, 'G2'); px(t, 16 + half, j, 'G1')
    for j in range(24, 96, 8):
        half = 3 + (j - 20) * 10 // 76
        hline(t, 15 - half, 16 + half, j, 'G2')
        for i in range(half * 2):
            px(t, 15 - half + i, j + (i * 7) // max(1, half * 2), 'G1')
    vline(t, 15, 4, 20, 'G3'); vline(t, 16, 4, 20, 'G2')
    rect(t, 4, 88, 24, 8, 'G1'); hline(t, 4, 27, 88, 'G3')
    c = ('A', 'A3') if on else ('A2', 'A')
    disc(t, 15, 4, 3, c[0]); px(t, 14, 3, c[1]); px(t, 15, 3, c[1])
    for (x, y) in ((11, 40), (20, 58), (12, 74)): px(t, x, y, 'R' if on else 'R2')
    return t
save(strip([tower(True), tower(False)]), 'tower')

# ---------------- 불꽃 이펙트 16x16, 4프레임 ----------------
def spark(i, col):
    t = img(16, 16); c1, c2 = {'blue': ('B3', 'B'), 'red': ('R3', 'R'), 'amber': ('A3', 'A')}[col]
    r = 2 + i * 2
    for k in range(8):
        dx, dy = [(1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1)][k]
        for s in range(max(0, r - 2), r):
            px(t, 7 + dx * s, 7 + dy * s, c1 if s == r - 1 else c2)
    if i == 0: disc(t, 7, 7, 2, 'W')
    return t
for col in ('blue', 'red', 'amber'): save(strip([spark(i, col) for i in range(4)]), 'spark_' + col)

# ---------------- 배경: 먼 하늘 + 먼 스카이라인 (320x180, 가로 반복) ----------------
W, H = 320, 180
far = img(W, H)
stops = [(0, 'S0'), (70, 'S1'), (110, 'S2'), (140, 'S3'), (170, 'S4')]
for y in range(H):
    for k in range(len(stops) - 1):
        if stops[k][0] <= y < stops[k + 1][0]:
            a, b = stops[k], stops[k + 1]; f = (y - a[0]) / (b[0] - a[0]); break
    else:
        a = b = stops[-1]; f = 0
    for x in range(W):
        # 4x4 베이어 디더로 단계 사이를 섞는다
        bayer = [[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]][y % 4][x % 4] / 16
        px(far, x, y, b[1] if f > bayer else a[1])
for _ in range(60):
    x, y = rnd.randrange(W), rnd.randrange(80); px(far, x, y, 'M2' if rnd.random() < 0.7 else 'L1')
# 먼 신호탑 실루엣 (이 도시가 주인공을 부르는 신호)
tx = 236
for j in range(40, 150):
    half = 1 + (j - 40) // 18
    hline(far, tx - half, tx + half, j, 'S1')
vline(far, tx, 28, 40, 'S1'); disc(far, tx, 27, 2, 'A'); px(far, tx, 26, 'A3')
x = 0
while x < W:
    w = rnd.randint(14, 34); h = rnd.randint(30, 75)
    for i in range(w):
        top = 150 - h + (rnd.randint(0, 3) if rnd.random() < 0.3 else 0)
        vline(far, (x + i) % W, top, H - 1, 'S1')
    for _ in range(rnd.randint(0, 4)):
        px(far, (x + rnd.randrange(2, max(3, w - 2))) % W, 150 - h + rnd.randrange(5, h), 'A2')
    x += w + rnd.randint(-2, 4)
save(far, 'bg_far')

# ---------------- 배경: 가까운 폐허 (320x140, 투명, 가로 반복) ----------------
mid = img(W, 140)
x = 0
while x < W:
    w = rnd.randint(24, 52); h = rnd.randint(50, 120); top = 140 - h
    cut = rnd.randint(0, 2)
    for i in range(w):
        broken = 0
        if cut == 1: broken = max(0, (i - w // 2)) * rnd.randint(1, 2)
        if cut == 2: broken = rnd.randint(0, 6) if i % 7 < 3 else 0
        vline(mid, (x + i) % W, min(139, top + broken), 139, 'S3' if i < w - 2 else 'S2')
    hline(mid, x % W, (x + w - 3) % W if (x + w - 3) % W > x % W else W - 1, top, 'S4')
    for wy in range(top + 6, 136, 9):
        for wx in range(x + 4, x + w - 4, 7):
            if rnd.random() < 0.5:
                c = 'A2' if rnd.random() < 0.12 else ('V1' if rnd.random() < 0.15 else 'S1')
                rect(mid, wx % W, wy, 3, 4, c)
    if rnd.random() < 0.25:  # 깨진 네온 간판
        sx = (x + 4) % W; sy = top + 10
        rect(mid, sx, sy, 10, 5, 'OUT'); hline(mid, sx + 1, sx + 8, sy + 2, 'V3'); px(mid, sx + 4, sy + 2, 'OUT')
    x += w + rnd.randint(0, 6)
save(mid, 'bg_mid')
print('sprites ->', os.path.abspath(OUT))
