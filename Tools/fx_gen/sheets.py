# 도트 이펙트 시트 (PixelFx 형식) v203 — 회색조 시트는 게임에서 색을 곱해서 씀
import math, random
from pix import *

OUT_DARK = gray(58)

def puff():
    W, H, N = 64, 64, 12
    lumps = [(0, 0, 10), (-9, 3, 7), (9, 4, 7), (-4, -7, 7), (5, -6, 6), (0, 7, 6), (-12, -2, 5), (12, -2, 5)]
    frames = []
    for i in range(N):
        t = i / (N - 1)
        g = 0.42 + 0.78 * ease_out(min(1, t * 1.5))
        spread = 0.8 + 0.5 * t
        cx, cy = 32, 34 - 6 * t
        L = [(cx + dx * spread, cy + dy * spread, r * g) for dx, dy, r in lumps]
        def inside(x, y): return any((x - a) ** 2 + (y - b) ** 2 <= r * r for a, b, r in L)
        def seam(x, y):   # 다른 덩어리 아래쪽 가장자리 (덩어리가 겹친 자국)
            for a, b, r in L:
                d = math.hypot(x - a, y - b)
                if r - 1.3 < d <= r and y > b + r * 0.25:
                    return True
            return False
        c = Cv(W, H)
        for y in range(H):
            for x in range(W):
                if not inside(x, y): continue
                if not inside(x + 1, y + 2): col = gray(120)
                elif not inside(x - 1, y - 2): col = gray(238)
                elif seam(x, y): col = gray(160)
                else: col = gray(190)
                c.px(x, y, col)
        if t < 0.55: c.outline(gray(74))
        if t > 0.4: c.fade(1 - (t - 0.4) / 0.6)
        frames.append(c)
    return dict(name='Fx_puff', frames=frames, fps=15, pivot=(32, 34), loop=0)

def flame():
    W, H, N = 32, 40, 8
    heights = [8, 14, 20, 22, 21, 18, 13, 9]
    widths = [4.5, 6, 7, 7.5, 7, 6, 4.5, 3]
    sway = [0, 1, 0, -1.2, 1, 0.5, -1, 0]
    frames = []
    for i in range(N):
        c = Cv(W, H)
        bx, by = 16, 37
        hgt, w, sw = heights[i], widths[i], sway[i]
        for y in range(H):
            for x in range(W):
                v = (by - y) / hgt
                if v < -0.12 or v > 1: continue
                xc = bx + sw * max(0, v) ** 2 * 3
                vv = max(v, 0)
                hw = w * (1 - vv) ** 0.85 * min(1, (vv + 0.12) / 0.32) ** 0.5
                if v < 0: hw = w * math.sqrt(max(0, 1 - (v / 0.12) ** 2)) * 0.9
                if abs(x - xc) > hw: continue
                heat = 1 - max(abs(x - xc) / max(hw, 0.01), vv)
                shift = max(0, i - 4) * 0.12
                heat -= shift
                if heat > 0.55: col = rgba(255, 250, 214)
                elif heat > 0.32: col = rgba(255, 214, 90)
                elif heat > 0.12: col = rgba(255, 140, 40)
                elif heat > -0.2: col = rgba(214, 62, 30)
                else: col = rgba(96, 84, 82)
                c.px(x, y, col)
        if 3 <= i <= 5:   # 떨어져 나가는 불꽃 끝
            tx, ty = bx + sw * 3 + (1 if i == 4 else 0), by - hgt - 3 - (i - 3) * 2
            c.rect(int(tx), int(ty), 2, 3, rgba(255, 150, 44))
            c.px(tx, ty, rgba(255, 220, 100))
        if 1 <= i <= 5: c.outline(rgba(110, 30, 24))
        if i >= 6: c.fade(1 - (i - 5) / 3.2)
        frames.append(c)
    return dict(name='Fx_flame', frames=frames, fps=20, pivot=(16, 37), loop=0)

def zap():
    W, H, N = 48, 48, 8
    rnd = random.Random(7)
    base_ang = [2 * math.pi * k / 5 + rnd.uniform(-0.35, 0.35) for k in range(5)]
    lens = [6, 12, 17, 19, 16, 0, 0, 0]
    ends = {}
    frames = []
    WHITE, CYAN, DARK = rgba(240, 255, 255), rgba(110, 225, 255), rgba(36, 66, 150)
    for i in range(N):
        c = Cv(W, H)
        core = Cv(W, H)
        r2 = random.Random(100 + i)
        cx, cy = 24, 24
        if lens[i] > 0:
            for k, a in enumerate(base_ang):
                L = lens[i] * (0.8 + 0.25 * ((k * 7 + i) % 3) / 2)
                px_, py_ = cx, cy
                segs = max(2, int(L // 4))
                pts = [(px_, py_)]
                for s in range(1, segs + 1):
                    d = L * s / segs
                    off = r2.uniform(-2.2, 2.2) if s < segs else r2.uniform(-1, 1)
                    nx = cx + math.cos(a) * d - math.sin(a) * off
                    ny = cy + math.sin(a) * d + math.cos(a) * off
                    pts.append((nx, ny))
                for p0, p1 in zip(pts, pts[1:]): core.line(p0[0], p0[1], p1[0], p1[1], WHITE)
                ends[k] = pts[-1]
                if 1 <= i <= 3:
                    mx, my = pts[len(pts) // 2]
                    ba = a + (0.7 if (k + i) % 2 else -0.7)
                    core.line(mx, my, mx + math.cos(ba) * 5, my + math.sin(ba) * 5, WHITE)
            if i <= 1:
                for y in range(H):
                    for x in range(W):
                        if (x - cx) ** 2 + (y - cy) ** 2 <= (4 - i * 1.5) ** 2: core.px(x, y, WHITE)
            # 청록 테두리 → 짙은 파랑 바깥선
            c.paste(core, 0, 0)
            c.outline(CYAN)
            if i <= 3: c.outline(DARK)
            c.paste(core, 0, 0)
        else:
            for k, (ex, ey) in ends.items():
                if (k + i) % 2 == 0 and i == 7: continue
                a = base_ang[k]
                d = (i - 4) * 2.5
                x, y = ex + math.cos(a) * d, ey + math.sin(a) * d
                col = WHITE if i == 5 else CYAN
                c.px(x, y, col); c.px(x + 1, y, CYAN)
                if i == 5: c.px(x, y + 1, CYAN)
            if i == 7: c.fade(0.6)
        frames.append(c)
    return dict(name='Fx_zap', frames=frames, fps=30, pivot=(24, 24), loop=0)

def ring():
    W = H = 128; N = 10
    frames = []
    for i in range(N):
        t = i / (N - 1)
        r = 6 + 55 * ease_out(t ** 0.8)
        th = max(1.2, 4.2 * (1 - t) + 0.6)
        c = Cv(W, H)
        for y in range(H):
            for x in range(W):
                d = math.hypot(x - 63.5, y - 63.5)
                if r - th < d <= r:
                    c.px(x, y, gray(255) if d > r - th * 0.5 else gray(196))
        if 1 <= i <= 6:
            for k in range(12):
                if (k + i) % 2: continue
                a = 2 * math.pi * k / 12 + i * 0.05
                x, y = 63.5 + math.cos(a) * (r + 3), 63.5 + math.sin(a) * (r + 3)
                c.rect(int(x), int(y), 2, 2, gray(255))
        if t > 0.45: c.fade(1 - (t - 0.45) / 0.55 * 0.95)
        frames.append(c)
    return dict(name='Fx_ring', frames=frames, fps=30, pivot=(64, 64), loop=0)

def shade_blob(c, inside, hi=255, base=205, lo=150):
    for y in range(c.h):
        for x in range(c.w):
            if not inside(x, y): continue
            if not inside(x, y + 1) or not inside(x + 1, y + 1): col = gray(lo)
            elif not inside(x - 1, y - 1): col = gray(hi)
            else: col = gray(base)
            c.px(x, y, col)

def splat():
    W, H, N = 64, 64, 9
    blob = [(6, 6, 0), (10, 7, 1), (13, 7, 2), (14, 6, 3), (14, 5, 4), (13, 5, 4), (12, 4, 5), (11, 4, 5), (10, 3, 5)]
    rnd = random.Random(3)
    drops = [(2 * math.pi * k / 9 + rnd.uniform(-0.25, 0.25), rnd.uniform(0.8, 1.25)) for k in range(9)]
    frames = []
    for i in range(N):
        rx, ry, oy = blob[i]
        cx, cy = 32, 30 + oy
        ds = []
        if 1 <= i <= 7:
            for a, s in drops:
                rr = 6 + s * i * 2.4
                x = cx + math.cos(a) * rr
                y = cy + math.sin(a) * rr * 0.75 + (0.3 * (i - 1) ** 2 if i >= 2 else 0)
                sz = 3 if i < 4 else 2
                ds.append((x, y, sz))
        def inside(x, y):
            if ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 <= 1: return True
            for dx, dy, sz in ds:
                if abs(x - dx) < sz * 0.6 + 0.4 and abs(y - dy) < sz * 0.6 + 0.4: return True
            return False
        c = Cv(W, H)
        shade_blob(c, inside)
        if i <= 6: c.outline(OUT_DARK)
        if i >= 6: c.fade(1 - (i - 5) / 4)
        frames.append(c)
    return dict(name='Fx_splat', frames=frames, fps=24, pivot=(32, 32), loop=0)

def starburst():
    W = H = 96; N = 14
    rnd = random.Random(11)
    n = 18
    sp = [(2 * math.pi * k / n + rnd.uniform(-0.12, 0.12), rnd.uniform(0.78, 1.0)) for k in range(n)]
    frames = []
    for i in range(N):
        c = Cv(W, H)
        cx = cy = 48
        if i == 0:
            for y in range(H):
                for x in range(W):
                    if (x - cx) ** 2 + (y - cy) ** 2 <= 16: c.px(x, y, gray(255))
            for d in range(5, 9):
                for dx, dy in ((d, 0), (-d, 0), (0, d), (0, -d)): c.px(cx + dx, cy + dy, gray(230))
        else:
            R = 38 * ease_out(min(1, i / 7))
            for k, (a, v) in enumerate(sp):
                drop = 0.32 * max(0, i - 6) ** 2
                hx, hy = cx + math.cos(a) * R * v, cy + math.sin(a) * R * v + drop
                tl = 7 if i <= 4 else (4 if i <= 8 else 2)
                tx, ty = hx - math.cos(a) * tl, hy - math.sin(a) * tl - (0 if i < 7 else -1)
                if i >= 8 and (k + i) % 3 == 0: continue
                c.line(tx, ty, hx, hy, gray(168))
                if i < 8: c.rect(int(round(hx)), int(round(hy)), 2, 2, gray(255))
                else: c.px(hx, hy, gray(255))
            if i == 1:
                for y in range(H):
                    for x in range(W):
                        if (x - cx) ** 2 + (y - cy) ** 2 <= 5: c.px(x, y, gray(255))
        if i >= 10: c.fade(1 - (i - 9) / 5)
        frames.append(c)
    return dict(name='Fx_starburst', frames=frames, fps=24, pivot=(48, 48), loop=0)

def dirt():
    W, H, N = 40, 40, 8
    rnd = random.Random(5)
    cl = []
    for k in range(12):
        th = math.radians(rnd.uniform(-55, 55))
        v = rnd.uniform(90, 190)
        cl.append((th, v, rnd.choice([1, 2, 2]), rnd.uniform(-2, 2)))
    frames = []
    bx, by = 20, 34
    for i in range(N):
        t = i * 0.042
        c = Cv(W, H)
        dust = Cv(W, H)
        rx, ry = 4 + 10 * ease_out(min(1, t / 0.3)), 1.5 + 2.5 * ease_out(min(1, t / 0.3))
        for y in range(H):
            for x in range(W):
                if ((x - bx) / rx) ** 2 + ((y - by) / ry) ** 2 <= 1: dust.px(x, y, gray(206))
        dust.fade(max(0, 0.85 - i * 0.12))
        c.paste(dust, 0, 0)
        for th, v, sz, ox in cl:
            x = bx + ox + math.sin(th) * v * t
            y = by - math.cos(th) * v * t + 0.5 * 900 * t * t
            if y >= by: y = by; sz = 1
            if sz == 2:
                c.px(x, y, gray(214)); c.px(x + 1, y, gray(170)); c.px(x, y + 1, gray(150)); c.px(x + 1, y + 1, gray(120))
            else: c.px(x, y, gray(160))
        if i <= 4: c.outline(gray(70))
        if i >= 5: c.fade(1 - (i - 4) / 4)
        frames.append(c)
    return dict(name='Fx_dirt', frames=frames, fps=24, pivot=(20, 34), loop=0)

def pop():
    W = H = 32; N = 7
    frames = []
    cx = cy = 15.5
    for i in range(N):
        c = Cv(W, H)
        if i <= 1:
            r = 5 + i * 2
            for y in range(H):
                for x in range(W):
                    d = math.hypot(x - cx, y - cy)
                    if r - 1 < d <= r: c.px(x, y, gray(232))
                    elif d <= r - 1 and keep(x, y, 0.22): c.px(x, y, gray(200))
            c.px(cx - r * 0.45, cy - r * 0.45, gray(255)); c.px(cx - r * 0.45 + 1, cy - r * 0.45, gray(255)); c.px(cx - r * 0.45, cy - r * 0.45 + 1, gray(255))
            c.outline(gray(90))
        elif i == 2:
            r = 8
            for y in range(H):
                for x in range(W):
                    d = math.hypot(x - cx, y - cy)
                    a = (math.degrees(math.atan2(y - cy, x - cx)) + 360) % 45
                    if r - 1 < d <= r and a < 24: c.px(x, y, gray(255))
        else:
            rr = [0, 0, 0, 10, 12, 13, 14][i]
            for k in range(8):
                if i >= 5 and k % 2: continue
                if i >= 6 and k % 4: continue
                a = 2 * math.pi * k / 8 + math.pi / 8
                x, y = cx + math.cos(a) * rr, cy + math.sin(a) * rr + (i - 3) * 0.6
                if i == 3: c.rect(int(x), int(y), 2, 2, gray(232))
                else:
                    c.px(x, y, gray(255)); c.px(x - math.cos(a), y - math.sin(a), gray(180))
        frames.append(c)
    return dict(name='Fx_pop', frames=frames, fps=24, pivot=(16, 16), loop=0)

def stun():
    W, H, N = 64, 32, 8
    Y, Wt, O = rgba(255, 214, 70), rgba(255, 250, 200), rgba(92, 58, 22)
    BIG = ['...Y...', '..YYY..', 'YYYWYYY', '.YYWYY.', '..YYY..', '.YY.YY.', 'YY...YY']
    SMALL = ['..y..', '.yYy.', 'yYYYy', '.yYy.', '..y..']
    frames = []
    for i in range(N):
        c = Cv(W, H)
        stars = []
        for k in range(3):
            a = 2 * math.pi * (i / N) + k * 2 * math.pi / 3
            x, y = 32 + 21 * math.cos(a), 16 + 7 * math.sin(a)
            stars.append((math.sin(a), x, y))
        stars.sort()
        for front, x, y in stars:
            if front > -0.25: s = from_rows(BIG, {'Y': tuple(Y), 'W': tuple(Wt)})
            else: s = from_rows(SMALL, {'y': (214, 170, 60), 'Y': tuple(Y)})
            s2 = Cv(s.w + 2, s.h + 2); s2.paste(s, 1, 1); s2.outline(O)
            c.paste(s2, int(round(x)) - s2.w // 2, int(round(y)) - s2.h // 2)
        frames.append(c)
    return dict(name='Fx_stun', frames=frames, fps=12, pivot=(32, 16), loop=1)

def reticle():
    W = H = 64; N = 8
    frames = []
    for i in range(N):
        c = Cv(W, H)
        d = 24 + round(1.6 * math.sin(2 * math.pi * i / N))
        cx = cy = 31
        for sx in (-1, 1):
            for sy in (-1, 1):
                x0, y0 = cx + sx * d, cy + sy * d
                for k in range(8):
                    c.rect(x0 - sx * k, y0, 2, 2, gray(255))
                    c.rect(x0, y0 - sy * k, 2, 2, gray(255))
        if i % 4 < 2: c.rect(cx, cy, 2, 2, gray(255))
        c.outline(gray(54))
        frames.append(c)
    return dict(name='Fx_reticle', frames=frames, fps=12, pivot=(32, 32), loop=1)

def beacon():
    W, H, N = 48, 128, 14
    rnd = random.Random(9)
    sparks = [(rnd.uniform(-1, 1), rnd.uniform(0.6, 1.3), rnd.randint(1, 6)) for _ in range(12)]
    heights = [40, 80, 118] + [118] * 11
    widths = [2, 3, 6, 10, 14, 16, 16, 15, 13, 10, 7, 4, 2, 1]
    frames = []
    bx, by = 24, 124
    for i in range(N):
        c = Cv(W, H)
        Hh, Ww = heights[i], widths[i]
        top = by - Hh
        for y in range(top, by + 1):
            for x in range(W):
                dx = abs(x - bx + 0.5)
                if dx > Ww / 2: continue
                if dx <= Ww / 6 + 0.5: col = gray(255)
                elif dx <= Ww / 3 + 0.5: col = gray(232)
                else: col = gray(196)
                lv = min(1, (y - top) / 40)
                if dx > Ww / 2 - 1 and Ww > 6: lv *= 0.55
                if keep(x, y, lv): c.px(x, y, col)
        g = Cv(W, H)
        rx = 6 + Ww * 1.1
        for y in range(H):
            for x in range(W):
                if ((x - bx) / rx) ** 2 + ((y - by) / 3) ** 2 <= 1: g.px(x, y, gray(236))
        g.fade(0.7)
        c.paste(g, 0, 0)
        for sx, v, st in sparks:
            if i < st: continue
            yy = by - 6 - v * (i - st) * 9
            if yy < 6: continue
            xx = bx + sx * (Ww / 2 + 5)
            if (i + st) % 3 == 0: continue
            c.px(xx, yy, gray(255))
            for d in (1, 2) if (i + st) % 2 else (1,):
                g_ = gray(230 if d == 1 else 180)
                c.px(xx - d, yy, g_); c.px(xx + d, yy, g_); c.px(xx, yy - d, g_); c.px(xx, yy + d, g_)
        if i >= 9: c.fade(1 - (i - 8) / 6)
        frames.append(c)
    return dict(name='Fx_beacon', frames=frames, fps=20, pivot=(24, 124), loop=0)

ALL = [puff, flame, zap, ring, splat, starburst, dirt, pop, stun, reticle, beacon]
