# v204 포탑 색 통일: 강화 부품 색을 '계열 색'(1단계 포탑 텍스처 색)의 명암으로 바꿈
#  - 갈래마다 다른 포인트 색(파란 에너지·주황 경고 줄무늬·초록 돔 등)을 없애고, 밝기만 남겨 계열 색으로 칠함
#  - 유쾌한 기믹 포탑(시트 '결정 / 메모' 칸이 '익살')은 원래 색 그대로
#  - 빛나는 조각은 계열 색의 옅은 빛으로, 경고 줄무늬·문양(해골·십자·시계·스피커)은 흑백으로 바꿔 계열 색을 곱함
import numpy as np, kit

PLAYFUL = {'TR0111X', 'TR0112X', 'TR0122X', 'TR0221X', 'TR0222X', 'TR0312X', 'TR0421X', 'TR0512X', 'TR0521X', 'TR0522X'}
LINE = {'TR010': (65, 107, 97), 'TR020': (94, 104, 129), 'TR030': (120, 133, 123), 'TR040': (125, 120, 77), 'TR050': (164, 163, 164)}


def lum(c):
    return 0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2]


def tone(line, T, sat=1.0):
    """계열 색 line(0..1)을 밝기 T로 (넘치면 흰색 쪽으로). sat < 1이면 회색 쪽으로 조금"""
    c = np.array(line, float)
    g = lum(c)
    c = g + (c - g) * sat
    v = c * (T / max(1e-4, lum(c)))
    if v.max() > 1.0:
        v = np.clip(v, 0, 1)
        lv = lum(v)
        if lv < T:
            k = (T - lv) / max(1e-4, 1 - lv)
            v = v + (1 - v) * k
    return tuple(np.clip(v, 0, 1))


def _gray(a, lo=0.0, hi=1.0):
    g = a[..., 0] * 0.299 + a[..., 1] * 0.587 + a[..., 2] * 0.114
    g = (g - g.min()) / max(1e-4, g.max() - g.min())
    g = lo + (hi - lo) * g
    return np.repeat(g[..., None], 3, axis=2)


def _stripe():
    a = np.zeros((32, 32, 3))
    for y in range(32):
        for x in range(32):
            a[y, x] = 0.9 if ((x + y) // 6) % 2 == 0 else 0.55
    a[0, :] = a[-1, :] = a[:, 0] = a[:, -1] = 0.3
    return a


# 새 텍스처: 계열 색을 곱해 쓰는 흑백판
kit.TEX['stripe'] = _stripe()
for k in ('skull', 'cross', 'clock', 'speaker'):
    kit.TEX[k + '_g'] = _gray(kit.TEX[k], 0.18, 1.0)
    kit.DECAL.add(k + '_g')

_cache = {}


def restyle(mat, line):
    key = (mat, line)
    if key in _cache: return _cache[key]
    if mat.startswith('self:'):
        _cache[key] = mat
        return mat
    tex, col, unlit, al = mat.split('|')
    c = kit.hexc(col)
    lc = tuple(v / 255. for v in LINE[line])
    L = lum(c)
    grayish = (max(c) - min(c)) < 0.12
    out_tex = tex
    if tex == 'hazard':                       # 주황·검정 경고 줄무늬 → 계열 색 두 톤 줄무늬
        out_tex, T = 'stripe', 0.62
    elif tex in ('skull', 'cross', 'clock', 'speaker'):
        out_tex, T = tex + '_g', 0.92
    elif unlit == '1':                        # 빛나는 조각 → 계열 색의 옅은 빛
        T = max(0.78, L)
    else:
        T = 0.07 + 0.93 * L
    if unlit == '1' or tex in ('hazard',):
        nc = tone(lc, T, 0.85)
    else:
        nc = tone(lc, T, 0.6 if grayish else 0.95)
    out = kit.M(out_tex, nc, unlit == '1', int(al, 16) / 255.)
    _cache[key] = out
    return out


def _mesh(m, line):
    m.tris = [t[:6] + (restyle(t[6], line),) for t in m.tris]


def apply(N):
    done = set()
    for code, spec in N.items():
        if code in PLAYFUL: continue
        line = spec['turret']
        if line not in LINE: continue
        ms = [spec[k] for k in ('head', 'root') if spec.get(k) is not None] + [sp['mesh'] for sp in spec.get('spin', [])]
        for m in ms:
            if id(m) in done: continue
            done.add(id(m)); _mesh(m, line)
