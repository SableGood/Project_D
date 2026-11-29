# 작은 낱장 그림 모음 (TechFx 아틀라스) v203. 한 장의 텍스처에 모아 같은 재질로 묶여 그려지게 (배칭)
#  피벗 기본 = 가운데. 흰색·회색 그림은 게임에서 색을 곱해 씀 (W/L/D/K = 밝음/중간/어두움/외곽)
from pix import *

K = (33, 20, 26)
GRAYS = {'W': (255, 255, 255), 'L': (214, 214, 214), 'D': (150, 150, 150), 'K': (62, 62, 62)}

def P(**extra):
    p = {'k': K}
    p.update(extra)
    return p

SPRITES = {}

def add(name, rows, pal, pivot=(0.5, 0.5), outline=None):
    c = from_rows(rows, pal)
    if outline is not None: c.outline(rgba(outline))
    SPRITES[name] = (c, pivot)

OL, OD, YB = (120, 132, 66), (82, 92, 46), (236, 196, 70)
add('grenade', [
    '.kkkkk.',
    'kYllldk',
    'kldddDk',
    'kbbbbbk',
    'kldddDk',
    'kdDDDDk',
    '.kkkkk.'], P(l=OL, d=OD, D=(60, 66, 34), Y=(170, 186, 104), b=YB))
add('shell', [
    '..kk..',
    '.kWWk.',
    '.kWlk.',
    'klllLk',
    'klllLk',
    'kbbbbk',
    'kllLLk',
    'kllLLk',
    '.kLLk.',
    'kkkkkk',
    'kDkkDk',
    'kk..kk'], P(W=(206, 212, 214), l=(150, 158, 160), L=(104, 110, 114), D=(76, 80, 84), b=(208, 176, 72)))
add('bomblet', [
    '..k..',
    '.kWk.',
    'kWddk',
    'kdddk',
    '.kkk.'], P(W=(150, 150, 160), d=(70, 70, 82)))
add('shadow', [
    '..ssssss..',
    '.ssssssss.',
    'ssssssssss',
    '.ssssssss.',
    '..ssssss..'], {'s': (24, 16, 22, 110)})
add('coin', [
    '.kkkkk.',
    'kYWYYOk',
    'kWYYYOk',
    'kYYOYOk',
    'kYYYYOk',
    'kOOOOOk',
    '.kkkkk.'], P(Y=(255, 214, 70), W=(255, 250, 200), O=(206, 140, 30)))
add('coin_edge', [
    '.kk.',
    'kYOk',
    'kYOk',
    'kYOk',
    'kYOk',
    'kYOk',
    '.kk.'], P(Y=(255, 214, 70), O=(206, 140, 30)))
add('skull', [
    '..kkkkk..',
    '.kWWWWWk.',
    'kWWWWWWLk',
    'kWkkWkkLk',
    'kWkkWkkLk',
    'kWWWkWWLk',
    '.kWWWWLk.',
    '.kWkWkLk.',
    '..kkkkk..'], P(W=(250, 246, 236), L=(200, 192, 180)))
add('plus', [
    '..kkk..',
    '..kWk..',
    'kkkGkkk',
    'kWGGGGk',
    'kkkGkkk',
    '..kGk..',
    '..kkk..'], P(G=(110, 226, 110), W=(210, 255, 200)))
add('arrow', [
    '...k...',
    '..kWk..',
    '.kWYYk.',
    'kWYYYYk',
    'kkkYkkk',
    '..kYk..',
    '..kOk..',
    '..kkk..'], P(Y=(255, 214, 70), W=(255, 250, 200), O=(214, 150, 40)))
add('note', [
    '...kkk',
    '...kWk',
    '...kWk',
    '...kWk',
    '...kWk',
    '.kkkWk',
    'kWWWWk',
    'kWWWLk',
    '.kkkk.'], P(W=(255, 255, 255), L=(196, 196, 196)))
add('peel', [
    '.....kk.....',
    '....kBBk....',
    '....kYYk....',
    '...kYLYYk...',
    '..kYLYYYYk..',
    '.kYYkYYkYYk.',
    'kYYk.kk.kYYk',
    'kYk..kk..kYk',
    'kBk..kk..kBk',
    '.k........k.'], P(Y=(255, 222, 64), L=(255, 246, 170), B=(124, 84, 34)))
add('can', [
    '.kkkk.',
    'kSWSSk',
    'kRrRRk',
    'kWWWWk',
    'kRrRRk',
    'kRrRRk',
    'kWWWWk',
    'kSSSSk',
    '.kkkk.'], P(S=(190, 196, 200), W=(250, 250, 250), R=(214, 48, 40), r=(255, 120, 100)))
add('drum', [
    '.......kk.',
    '......kWWk',
    '.....kWWk.',
    '..kkkkWk..',
    '.kBbbBkk..',
    'kBbBBBBk..',
    'kBBBBBDk..',
    'kDBBBDDk..',
    '.kkkkkk...'], P(W=(250, 246, 236), B=(178, 98, 44), b=(222, 140, 70), D=(120, 60, 28)))
add('ammo', [
    '.kkkkkkk.',
    'kOOOOOOOk',
    'kOYYYYYOk',
    'kOOOOOOOk',
    'kOOkOkOOk',
    'kooooooOk',
    '.kkkkkkk.'], P(O=(120, 132, 66), o=(82, 92, 46), Y=(236, 196, 70)))
add('conf_a', ['WW', 'WW', 'LL'], {'W': (255, 255, 255), 'L': (200, 200, 200)})
add('conf_b', ['WWL', 'WLL'], {'W': (255, 255, 255), 'L': (200, 200, 200)})
add('shard_a', ['.kk.', 'kWLk', 'kLDk', '.kk.'], P(W=(206, 214, 222), L=(140, 150, 160), D=(90, 96, 106)))
add('shard_b', ['kkk..', 'kWLkk', '.kLDk', '..kk.'], P(W=(206, 214, 222), L=(140, 150, 160), D=(90, 96, 106)))
add('shard_c', ['.k.', 'kWk', 'kLk', 'kDk', '.k.'], P(W=(206, 214, 222), L=(140, 150, 160), D=(90, 96, 106)))
add('drop', ['.kk.', 'kWLk', 'kLLk', 'kLDk', '.kk.'], {'k': (62, 62, 62), **GRAYS})
add('star', [
    '...k...',
    '..kYk..',
    'kkkYkkk',
    'kYYWYYk',
    '.kYYYk.',
    '.kYkYk.',
    '.kk.kk.'], P(Y=(255, 214, 70), W=(255, 250, 200)))
add('feather', [
    '..k..',
    '.kWk.',
    '.kWk.',
    'kWWWk',
    'kWLWk',
    'kWLWk',
    '.kLk.',
    '.kLk.',
    '..k..',
    '..k..'], P(W=(255, 252, 236), L=(214, 206, 180)))
add('px', ['WW', 'WW'], {'W': (255, 255, 255)})
add('ember', ['.W.', 'WWW', '.W.'], {'W': (255, 255, 255)})

def puddle():
    W, H = 48, 28
    import math
    lumps = [(24, 14, 17, 9), (12, 15, 8, 6), (36, 13, 9, 6), (20, 9, 8, 5), (30, 19, 9, 5)]
    def inside(x, y): return any(((x - a) / rx) ** 2 + ((y - b) / ry) ** 2 <= 1 for a, b, rx, ry in lumps)
    c = Cv(W, H)
    for y in range(H):
        for x in range(W):
            if not inside(x, y): continue
            if not inside(x, y + 1): col = gray(150)
            elif not inside(x, y - 1) or not inside(x - 1, y - 1): col = gray(232)
            else: col = gray(196)
            c.px(x, y, col)
    for hx, hy in ((15, 10), (16, 10), (29, 12), (30, 12), (31, 13), (22, 16)): c.px(hx, hy, gray(255))
    c.outline(gray(70))
    SPRITES['puddle'] = (c, (0.5, 0.5))

def spot():
    import math
    W, H = 24, 14
    c = Cv(W, H)
    for y in range(H):
        for x in range(W):
            d = ((x - 11.5) / 11.5) ** 2 + ((y - 6.5) / 6.5) ** 2
            if d > 1: continue
            lv = 1 if d < 0.35 else (0.6 if d < 0.7 else 0.3)
            if keep(x, y, lv): c.px(x, y, gray(255, 170))
    SPRITES['spot'] = (c, (0.5, 0.5))

def hexa():
    import math
    W, H = 17, 19
    c = Cv(W, H)
    cx, cy, R = 8, 9, 8.4
    pts = [(cx + R * math.cos(math.radians(90 + 60 * k)), cy + R * math.sin(math.radians(90 + 60 * k))) for k in range(6)]
    for p0, p1 in zip(pts, pts[1:] + pts[:1]): c.line(p0[0], p0[1], p1[0], p1[1], gray(255))
    inner = [(cx + (R - 2.5) * math.cos(math.radians(90 + 60 * k)), cy + (R - 2.5) * math.sin(math.radians(90 + 60 * k))) for k in range(6)]
    for k, (p0, p1) in enumerate(zip(inner, inner[1:] + inner[:1])):
        if k % 2 == 0: c.line(p0[0], p0[1], p1[0], p1[1], gray(190))
    SPRITES['hex'] = (c, (0.5, 0.5))

puddle(); spot(); hexa()

def build_atlas(size=128, pad=1):
    """선반 배치(높이순)로 한 장에 모음 → (텍스처, [(이름, x, y, w, h, px, py)])"""
    items = sorted(SPRITES.items(), key=lambda kv: -kv[1][0].h)
    atlas = Cv(size, size)
    x = y = pad; shelf = 0; rects = []
    for name, (c, pv) in items:
        if x + c.w + pad > size: x = pad; y += shelf + pad; shelf = 0
        if y + c.h + pad > size: raise RuntimeError('atlas full: ' + name)
        atlas.paste(c, x, y)
        rects.append((name, x, y, c.w, c.h, pv[0], pv[1]))
        x += c.w + pad; shelf = max(shelf, c.h)
    return atlas, rects
