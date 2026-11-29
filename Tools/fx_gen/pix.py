# 도트 이펙트 생성 도우미 (v203). numpy RGBA 캔버스 + 디더링 + 외곽선
import numpy as np, math

B4 = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]])

def keep(x, y, level):
    """디더링: level(0~1) 만큼만 남김"""
    if level >= 1: return True
    if level <= 0: return False
    return B4[y % 4][x % 4] < level * 16

def rgba(*v):
    if len(v) == 1 and isinstance(v[0], (tuple, list)): v = tuple(v[0])
    if len(v) == 3: v = v + (255,)
    return np.array(v, np.uint8)

def gray(g, a=255): return rgba(g, g, g, a)

class Cv:
    def __init__(s, w, h):
        s.w, s.h = w, h
        s.a = np.zeros((h, w, 4), np.uint8)
    def inb(s, x, y): return 0 <= x < s.w and 0 <= y < s.h
    def px(s, x, y, c):
        x, y = int(round(x)), int(round(y))
        if s.inb(x, y): s.a[y, x] = c
    def get(s, x, y):
        x, y = int(x), int(y)
        return s.a[y, x] if s.inb(x, y) else None
    def alpha(s, x, y):
        return int(s.a[y, x, 3]) if s.inb(x, y) else 0
    def rect(s, x, y, w, h, c):
        for yy in range(y, y + h):
            for xx in range(x, x + w): s.px(xx, yy, c)
    def line(s, x0, y0, x1, y1, c):
        x0, y0, x1, y1 = int(round(x0)), int(round(y0)), int(round(x1)), int(round(y1))
        dx, dy = abs(x1 - x0), -abs(y1 - y0)
        sx, sy = (1 if x0 < x1 else -1), (1 if y0 < y1 else -1)
        err = dx + dy
        while True:
            s.px(x0, y0, c)
            if x0 == x1 and y0 == y1: break
            e2 = 2 * err
            if e2 >= dy: err += dy; x0 += sx
            if e2 <= dx: err += dx; y0 += sy
    def outline(s, c, diag=False, only_below=False):
        """빈 칸 중 그림과 맞닿은 칸에 외곽선"""
        m = s.a[:, :, 3] > 0
        out = []
        for y in range(s.h):
            for x in range(s.w):
                if m[y, x]: continue
                nb = [(1, 0), (-1, 0), (0, 1), (0, -1)]
                if diag: nb += [(1, 1), (1, -1), (-1, 1), (-1, -1)]
                for dx, dy in nb:
                    xx, yy = x + dx, y + dy
                    if 0 <= xx < s.w and 0 <= yy < s.h and m[yy, xx]:
                        if only_below and dy > 0: continue
                        out.append((x, y)); break
        for x, y in out: s.a[y, x] = c
    def paste(s, o, ox, oy):
        for y in range(o.h):
            for x in range(o.w):
                if o.a[y, x, 3] > 0: s.px(ox + x, oy + y, o.a[y, x])
    def fade(s, level):
        """디더링으로 전체를 옅게"""
        for y in range(s.h):
            for x in range(s.w):
                if s.a[y, x, 3] > 0 and not keep(x, y, level): s.a[y, x] = 0

def from_rows(rows, pal):
    h, w = len(rows), max(len(r) for r in rows)
    c = Cv(w, h)
    for y, r in enumerate(rows):
        for x, ch in enumerate(r):
            if ch in pal: c.px(x, y, rgba(pal[ch]))
    return c

def ease_out(t): return 1 - (1 - t) ** 2
def ease_in(t): return t * t
