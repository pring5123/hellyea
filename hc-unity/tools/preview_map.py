"""맵 전체를 실제 스프라이트로 그려 PNG로 저장한다 (Unity 없이 레벨 확인용).
실행: python3 tools/preview_map.py 출력경로.png"""
import os, sys
from PIL import Image
R = os.path.join(os.path.dirname(__file__), '..', 'Assets', 'HC', 'Resources', 'HC')
def load(p): return Image.open(os.path.join(R, p)).convert('RGBA')
def cut(im, w, i): return im.crop((i * w, 0, i * w + w, im.height))
rows = open(os.path.join(R, 'Data', 'p2_map.txt')).read().rstrip('\n').split('\n')
H, W = len(rows), max(len(r) for r in rows)
g = lambda x, y: rows[y][x] if 0 <= y < H and 0 <= x < len(rows[y]) else ('#' if x < 0 else '.')
solid = lambda x, y: g(x, y) in '#='
out = Image.new('RGBA', (W * 16, H * 16))
far, mid = load('Sprites/bg_far.png'), load('Sprites/bg_mid.png')
for x in range(0, W * 16, 320):
    out.paste(far.resize((320, H * 16)), (x, 0))
for x in range(0, W * 16, 320): out.alpha_composite(mid, (x, H * 16 - 140 - 20))
tiles = load('Sprites/tiles.png')
sp = lambda name: load('Sprites/%s.png' % name)
def put(im, px, py_bottom): out.alpha_composite(im, (int(px), int(py_bottom - im.height)))
for y in range(H):
    for x in range(W):
        c = rows[y][x] if x < len(rows[y]) else '.'
        bot = (y + 1) * 16
        if c == 'r': put(sp('rubble'), x * 16, bot)
        if c == 'i': put(sp('pillar'), x * 16, bot)
        if c == 'l': put(cut(sp('lamp'), 16, 1 if x % 3 == 0 else 0), x * 16, bot)
for y in range(H):
    for x in range(W):
        c = rows[y][x] if x < len(rows[y]) else '.'
        if c == '=': out.alpha_composite(cut(tiles, 16, 6), (x * 16, y * 16))
        elif c == '#':
            top, left, right = not solid(x, y - 1), not solid(x - 1, y) and x > 0, not solid(x + 1, y)
            i = 2 if top and left and not right else 3 if top and right and not left else 0 if top else 4 if left else 5 if right else (7 if (x * 7 + (H - 1 - y) * 13) % 11 == 0 else 1)
            out.alpha_composite(cut(tiles, 16, i), (x * 16, y * 16))
mot = load('MO-T1/MO-T1_idle_strip.png')
for y in range(H):
    for x in range(W):
        c = rows[y][x] if x < len(rows[y]) else '.'
        bot = (y + 1) * 16
        if c == 'P': out.alpha_composite(cut(mot, 64, 0), (x * 16 + 8 - 33, bot - 40))
        if c in 'TU': put(cut(sp('turret'), 16, 0), x * 16, bot)
        if c == 'H': put(cut(sp('healbox'), 16, 0), x * 16, bot)
        if c == 'C': put(cut(sp('checkpoint'), 16, 0), x * 16, bot)
        if c in '123456': put(sp('sign'), x * 16, bot)
        if c == 'G': put(cut(sp('tower'), 32, 0), x * 16 - 8, bot)
        if c == 'M':
            for k in range(6): put(sp('platform').point(lambda v: v), x * 16 + k * 16, bot - 8) if False else None
            put(sp('platform'), x * 16, bot - 8)
            pl = sp('platform'); ghost = pl.copy(); ghost.putalpha(ghost.getchannel('A').point(lambda a: a // 3)); put(ghost, x * 16 + 80, bot - 8)
        if c == 'V':
            put(sp('platform'), x * 16, bot - 8)
            ghost = sp('platform'); ghost.putalpha(ghost.getchannel('A').point(lambda a: a // 3)); put(ghost, x * 16, bot - 8 - 64)
        if c == 'E':
            for yy in range(H):
                if rows[yy][x] == 'E':
                    for px in range(0, 16, 2): out.putpixel((x * 16 + 7, yy * 16 + px), (255, 184, 74, 120))
drone = cut(sp('drone'), 40, 0)
ex = next(x for x in range(W) if any(len(r) > x and r[x] == 'E' for r in rows))
put(drone, ex * 16 + 128 - 20, 13 * 16 - 26 - 20 + 40 - 26)
out.save(sys.argv[1])
print(out.size)
