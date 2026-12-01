"""v206 Fort map generator (Fort_Shore.png 추가): Fort_Field.png, Fort_Height.bytes (depth + raise), Fort_Layout.txt
World: origin = map centre, +x east, +z north. Units metres.
"""
import numpy as np, struct
from PIL import Image
from scipy import ndimage as ndi

Image.MAX_IMAGE_PIXELS = None
rng = np.random.default_rng(7)

W, H = 84.0, 60.0              # v159 56x40 -> 84x60 (바깥을 돌아다닐 수 있게 1.5배)
CELL = 0.25
GW, GH = int(W / CELL) + 1, int(H / CELL) + 1
PPM = 48                       # texture pixels per metre (v159 56 -> 48: 텍스처 4096 이하)
TW, TH = int(W * PPM), int(H * PPM)
MAXDEPTH = 0.8
CLIFF = 1.3                    # cliff height (m) (v159 2.6 -> 1.3)

# ---- layout ----
# v204 칸 2.5m (BuildGrid.Tile): 칸 가운데 = 2.5의 배수, 칸 경계 = 2.5k ± 1.25. 포탑 1칸, 벽 1칸, 지형 입구 1칸
#  - 거점 벽(절벽)은 1칸 두께로 칸에 딱 맞게 (네모), 해안·해자 바깥쪽·바위는 자연스러운 곡선 (칸에 안 맞춤)
#  - 거점 고르기 없음 → 플레이어는 맵 가운데에서 시작
T = 2.5
def tc(i): return i * T                      # 칸 가운데
BASE_C = np.array([0.0, -18.75])             # C 요새 안쪽: 칸 x -2..2, z -9..-6 (5×4칸)
IN_HX, IN_HZ = 2.5 * T, 2.0 * T
OUTCROPS = [(-17.0, 20.5, 2.0), (21.0, 19.5, 2.2), (11.5, 3.0, 1.2), (-9.0, -6.0, 1.2),
            (0.0, 13.0, 1.3), (-37.5, 20.0, 1.3), (37.5, 20.0, 1.3), (-12.0, -25.0, 1.4), (28.0, -5.0, 1.3)]
SPAWNS = [(-14.0, 24.0), (-7.0, 24.5), (0.0, 24.5), (7.0, 24.5), (14.0, 24.0)]   # v206 북쪽 11시~1시만
PLAYER = (0.0, 0.0)
# 거점 칸 범위 (이름, i0, j0, i1, j1) — 벽 포함 바깥 둘레. 입구 = 벽 줄의 1칸 (거점, i, j, 각도)
# v206 A·B·D·E 약 1.5배 (C는 그대로)
BASES = [('A', -14, 0, -6, 6), ('B', -14, -9, -7, -3), ('D', 6, -9, 14, -4), ('E', 8, 0, 14, 6)]
GATES = [('A', -10, 6, 0), ('A', -6, 3, 90), ('B', -11, -3, 0), ('B', -7, -6, 90), ('D', 10, -4, 0), ('E', 8, 3, 90)]
C_GATE = ('C', 0, -5, 0)
def coords(nx, nz):
    x = (np.arange(nx) / (nx - 1) - 0.5) * W
    z = (np.arange(nz) / (nz - 1) - 0.5) * H
    return np.meshgrid(x, z)          # rows = z ascending


def smooth_noise(shape, sigma, seed):
    r = np.random.default_rng(seed).standard_normal(shape)
    n = ndi.gaussian_filter(r, sigma, mode='wrap')
    return n / (n.std() + 1e-9)


def rrect_sd(X, Z, cx, cz, hx, hz, r):
    """signed distance to rounded rect (negative inside)"""
    qx = np.abs(X - cx) - (hx - r)
    qz = np.abs(Z - cz) - (hz - r)
    out = np.hypot(np.maximum(qx, 0), np.maximum(qz, 0))
    ins = np.minimum(np.maximum(qx, qz), 0)
    return out + ins - r


def fields(nx, nz, noise_scale):
    X, Z = coords(nx, nz)
    # 땅: 가장자리 3m 안쪽 둥근 네모 + 흔들림 (해안선 곡선)
    wob = smooth_noise((nz, nx), 6 * noise_scale, 1) * 0.45 + smooth_noise((nz, nx), 2 * noise_scale, 2) * 0.12
    land_sd = rrect_sd(X, Z, 0, 0, W / 2 - 3.0, H / 2 - 3.0, 4.0) + wob
    cwob = smooth_noise((nz, nx), 3 * noise_scale, 3) * 0.18
    # C 해자: 안쪽 가장자리는 칸 경계에 딱 (네모), 바깥쪽은 둥글고 흔들림. 남쪽은 바다와 이어짐. 입구 1칸은 땅 다리
    ring_out = rrect_sd(X, Z, BASE_C[0], BASE_C[1] - 3.0, IN_HX + T + 0.5, IN_HZ + T + 3.5, 2.5) + cwob * 1.5
    ring_in = rrect_sd(X, Z, BASE_C[0], BASE_C[1], IN_HX, IN_HZ, 0.0)
    moat_sd = np.maximum(ring_out, -ring_in)
    gx = tc(C_GATE[1])
    gap = (np.abs(X - gx) < T / 2 + 0.3) & (Z > BASE_C[1])   # v206 다리를 칸보다 조금 넓게 (칸 가장자리가 물에 닿아 벽을 못 짓던 문제)
    moat_sd = np.where(gap, np.maximum(moat_sd, 0.5), moat_sd)
    # 바위: 둥근 덩어리 (칸에 안 맞춤)
    rock_sd = np.full_like(X, 9.0)
    for i, (cx, cz, r) in enumerate(OUTCROPS):
        ang = np.arctan2(Z - cz, X - cx)
        rr = r * (1 + 0.14 * np.sin(3 * ang + i) + 0.07 * np.sin(5 * ang + 2 * i))
        rock_sd = np.minimum(rock_sd, np.hypot(X - cx, Z - cz) - rr + cwob * 0.6)
    # 거점 벽: 칸 경계에 딱 맞는 1칸 두께 네모, 입구 칸만 비움
    wall = np.zeros(X.shape, bool)
    for (_, i0, j0, i1, j1) in BASES:
        outer = rrect_sd(X, Z, tc((i0 + i1) / 2), tc((j0 + j1) / 2), (i1 - i0 + 1) * T / 2, (j1 - j0 + 1) * T / 2, 0.0)
        inner = rrect_sd(X, Z, tc((i0 + i1) / 2), tc((j0 + j1) / 2), (i1 - i0 - 1) * T / 2, (j1 - j0 - 1) * T / 2, 0.0)
        wall |= (outer < -1e-4) & (inner > 1e-4)
    for (_, gi, gj, _) in GATES:
        gate = (np.abs(X - tc(gi)) < T / 2 + 1e-4) & (np.abs(Z - tc(gj)) < T / 2 + 1e-4)
        wall &= ~gate
    return X, Z, land_sd, rock_sd, wall, moat_sd


def seg_sd(X, Z, x1, z1, x2, z2, t):
    px, pz, dx, dz = X - x1, Z - z1, x2 - x1, z2 - z1
    h = np.clip((px * dx + pz * dz) / (dx * dx + dz * dz), 0, 1)
    return np.hypot(px - dx * h, pz - dz * h) - t


# ================= grid =================
X, Z, land_sd, rock_sd, wall, moat_sd = fields(GW, GH, 1.0 / (W / CELL / 224))
depth = np.clip(land_sd / 1.2, 0, 1) * MAXDEPTH          # 바깥 바다 (곡선)
depth = np.maximum(depth, np.clip(-moat_sd / 0.7, 0, 1) * MAXDEPTH)   # 해자
# 바위: 가장자리 0.45m에 걸쳐 올라가고 위는 살짝 둥근 지붕 / 벽: 칸 안쪽 전부 같은 높이
rock_h = np.clip(-rock_sd / 0.45, 0, 1) * (0.8 + 0.2 * np.clip(-rock_sd / 1.4, 0, 1))
top = CLIFF + smooth_noise(X.shape, 4, 9) * 0.06
raise_h = np.maximum(rock_h, wall.astype(float)) * top
raise_h[depth > 0.01] = 0
raise_ = (raise_h > 0).astype(float)
print('wall pts', int(wall.sum()), 'rock pts', int((rock_h > 0).sum()))
MAXRAISE = float(raise_h.max())
d8 = np.clip(np.round(depth / MAXDEPTH * 255), 0, 255).astype(np.uint8)
r8 = np.clip(np.round(raise_h / MAXRAISE * 255), 0, 255).astype(np.uint8)
with open('Fort_Height.bytes', 'wb') as f:
    f.write(struct.pack('<iifff', GW, GH, W, H, MAXDEPTH))
    f.write(d8.tobytes())
    f.write(struct.pack('<f', MAXRAISE))
    f.write(r8.tobytes())
print('grid', GW, GH, 'maxraise', MAXRAISE)

# sanity: entrance reachable? base interior land connected to outside only via gap
land = (d8 <= 3) & (r8 == 0)
lab, n = ndi.label(land)
def lab_at(x, z): return lab[int(round((z + H / 2) / CELL)), int(round((x + W / 2) / CELL))]
print('outside', lab_at(0, 16), 'C', lab_at(BASE_C[0], BASE_C[1]), ' '.join(f"{b[0]} {lab_at(tc((b[1]+b[3])/2), tc((b[2]+b[4])/2))}" for b in BASES), 'components', n)

# ================= texture =================

# NOTE: noise fields at texture resolution differ from grid noise -> recompute masks from upsampled grid instead
from PIL import Image as I
def up(a):
    return np.asarray(I.fromarray(a.astype(np.float32)).resize((TW, TH), I.BILINEAR))
depth_t = up(depth)[::-1]          # image rows top = north
cliffm = up(np.clip(raise_h / CLIFF, 0, 1))[::-1]
# grass from island
import os
isl = np.asarray(I.open(os.environ.get('ISLAND_FIELD', 'Island_Field.png')).convert('RGB'))
ih, iw = isl.shape[:2]
crop = isl[int(ih * 0.09):int(ih * 0.91), int(iw * 0.045):int(iw * 0.955)]
# v206 풀: 원래 풀 그림(점 2px)을 1/2로 줄여 점을 1px(=2cm)로 → 캐릭터 도트 크기에 가깝게.
#   한 칸(1m = 48px) 짜리 엣지 왕 타일 16장을 잘라 무작위 가장자리 색으로 깔아 반복 무늬가 안 보이게
src = crop[::2, ::2].astype(float)
WC, WE = PPM, 10                     # 왕 타일 크기(px) · 가장자리 띠 두께(px)
def wang_atlas(src, cell, e, seed=5):
    g = src.mean(-1)
    mean = ndi.uniform_filter(g, cell)
    var = ndi.uniform_filter(g * g, cell) - mean ** 2
    h, w = g.shape
    ys, xs = np.mgrid[0:h - 2 * cell:cell // 3, 0:w - 2 * cell:cell // 3]
    m = mean[ys + cell // 2, xs + cell // 2].ravel(); v = var[ys + cell // 2, xs + cell // 2].ravel()
    ys = ys.ravel(); xs = xs.ravel()
    med = np.median(m)
    # 밋밋함 = 무늬가 적고(분산) 바탕 풀색에 가까움(평균) — 짙은 풀숲 덩어리도 분산은 낮아서 색으로 걸러냄
    score = v + 6.0 * (m - med) ** 2
    order = np.argsort(score)
    n = len(order); r = np.random.default_rng(seed)
    plain_idx = order[:max(8, n // 12)]
    mid_ok = order[:max(16, n // 6)]   # 타일은 밋밋한 바탕만 (무늬는 반복돼 보여서 아래에서 따로 흩뿌림)
    def plain():
        k = plain_idx[r.integers(len(plain_idx))]; return ys[k], xs[k]
    def middle():                                                                     # 가운데: 바탕색 근처 + 작은 풀 무늬
        k = mid_ok[r.integers(len(mid_ok))]; return ys[k], xs[k]
    P = lambda yx, hh, ww: src[yx[0]:yx[0] + hh, yx[1]:yx[1] + ww]
    Hs = [P(plain(), 2 * e, cell) for _ in range(2)]
    Vs = [P(plain(), cell, 2 * e) for _ in range(2)]
    C = P(plain(), 2 * e, 2 * e)
    bayer = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16.0
    yy, xx = np.mgrid[0:cell, 0:cell]
    dit = bayer[yy % 4, xx % 4]
    tiles = []
    for i in range(16):
        top, right, bottom, left = i & 1, (i >> 1) & 1, (i >> 2) & 1, (i >> 3) & 1
        t = P(middle(), cell, cell).copy()
        ed = np.full((cell, cell), 1e9); src_t = np.zeros_like(t)
        # 각 가장자리 띠 (안쪽 4px은 바둑 무늬 디더로 가운데와 섞음)
        layers = []
        lt = np.zeros_like(t); lt[:e] = Hs[top][e:]; layers.append((yy, lt))
        lb = np.zeros_like(t); lb[-e:] = Hs[bottom][:e]; layers.append((cell - 1 - yy, lb))
        ll = np.zeros_like(t); ll[:, :e] = Vs[left][:, e:]; layers.append((xx, ll))
        lr = np.zeros_like(t); lr[:, -e:] = Vs[right][:, :e]; layers.append((cell - 1 - xx, lr))
        for d, L in layers:
            use = (d < e - 4) | ((d < e) & (dit < (e - d) / 5.0))
            better = use & (d < ed)
            src_t[better] = L[better]; ed = np.where(better, d, ed)
        t = np.where((ed < 1e8)[..., None], src_t, t)
        cc = np.zeros_like(t)
        cc[:e, :e] = C[e:, e:]; cc[:e, -e:] = C[e:, :e]; cc[-e:, :e] = C[:e, e:]; cc[-e:, -e:] = C[:e, :e]
        corner = ((yy < e) | (yy >= cell - e)) & ((xx < e) | (xx >= cell - e))
        t[corner] = cc[corner]
        tiles.append(t)
    return tiles
tiles = wang_atlas(src, WC, WE)
atl = np.zeros((4 * WC, 4 * WC, 3))
for i, t in enumerate(tiles): atl[(i // 4) * WC:(i // 4 + 1) * WC, (i % 4) * WC:(i % 4 + 1) * WC] = t
I.fromarray(np.clip(atl, 0, 255).astype(np.uint8)).save('Wang_Grass_Atlas.png')   # 확인용 (게임엔 안 씀)
rows, cols = TH // WC, TW // WC
wr = np.random.default_rng(1206)
h_edges = wr.integers(0, 2, (rows + 1, cols)); v_edges = wr.integers(0, 2, (rows, cols + 1))
grass = np.zeros((TH, TW, 3))
for rr in range(rows):
    for cc_ in range(cols):
        i = h_edges[rr, cc_] + 2 * v_edges[rr, cc_ + 1] + 4 * h_edges[rr + 1, cc_] + 8 * v_edges[rr, cc_]
        grass[rr * WC:(rr + 1) * WC, cc_ * WC:(cc_ + 1) * WC] = tiles[i]
# 디버그 확인: 이웃 칸끼리 가장자리 색이 같은지
for rr in range(rows):
    for cc_ in range(cols - 1):
        a = h_edges[rr, cc_] + 2 * v_edges[rr, cc_ + 1] + 4 * h_edges[rr + 1, cc_] + 8 * v_edges[rr, cc_]
        b = h_edges[rr, cc_ + 1] + 2 * v_edges[rr, cc_ + 2] + 4 * h_edges[rr + 1, cc_ + 1] + 8 * v_edges[rr, cc_ + 1]
        assert ((a >> 1) & 1) == ((b >> 3) & 1)
# 넓은 밝기 얼룩 (반복 없음, 아주 약하게) — 점 단위로 양자화해서 도트 유지
# 풀 무늬(작은 풀포기)는 타일에 넣지 않고 원래 그림에서 떼어 무작위 자리에 따로 찍음 → 반복 없음
def scatter_tufts(img, src, count, seed=8, k=12):
    g = src.mean(-1); med = np.median(g)
    mean = ndi.uniform_filter(g, k); var = ndi.uniform_filter(g * g, k) - mean ** 2
    h, w = g.shape
    ys, xs = np.mgrid[k:h - 2 * k:k // 2, k:w - 2 * k:k // 2]
    mm = mean[ys, xs].ravel(); vv = var[ys, xs].ravel(); ys = ys.ravel(); xs = xs.ravel()
    ok = np.nonzero((np.abs(mm - med) < 10) & (vv > np.percentile(vv, 70)) & (vv < np.percentile(vv, 92)))[0]
    r = np.random.default_rng(seed)
    base = np.median(src.reshape(-1, 3), axis=0)
    for _ in range(count):
        q = ok[r.integers(len(ok))]
        p = src[ys[q] - k // 2:ys[q] + k // 2, xs[q] - k // 2:xs[q] + k // 2]
        if (p[..., 2] >= p[..., 1] - 12).any() or (p[..., 0] > p[..., 1] + 4).any(): continue   # 물·흙이 섞인 조각은 버림
        mask = np.abs(p - base).sum(-1) > 40
        if r.random() < 0.5: p = p[:, ::-1]; mask = mask[:, ::-1]
        y = r.integers(0, TH - k); x = r.integers(0, TW - k)
        reg = img[y:y + k, x:x + k]
        reg[mask] = p[mask]
# v206b 바탕 평탄화: 원본 그림의 부드러운 큰 그라데이션(흐릿해 보임)을 걷어내고 바탕색 + 1px 점 무늬만 남김
_low = np.stack([ndi.gaussian_filter(grass[..., k], 6, mode='wrap') for k in range(3)], -1)
grass = np.median(src.reshape(-1, 3), axis=0) + (grass - _low)
scatter_tufts(grass, src, int(W * H * 2.5))
_yy, _xx = np.mgrid[0:TH, 0:TW]
_bay = (np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16.0)[_yy % 4, _xx % 4]
_mott = smooth_noise((TH, TW), 36, 41); _mott = _mott / max(1e-6, _mott.std())
# v206b 넓은 밝기 얼룩 = 3단계 평평한 색 면 (경계에만 1~2px 디더) — 전체 디더는 화면에서 흐릿한 그라데이션처럼 보였음
_lv = np.clip(np.floor(_mott * 0.9 + (_bay - 0.5) * 0.35 + 0.5), -1, 1)
grass = grass * (1 + 0.06 * _lv)[..., None]
img = grass.copy()
# water colours (LUT from island)
lut_d = np.array([0.0, 0.06, 0.2, 0.5, 0.8, 1.0])
lut_c = np.array([[150, 132, 96], [118, 112, 92], [96, 140, 152], [92, 136, 147], [83, 123, 138], [74, 100, 119]], float)
dn = np.clip(depth_t / MAXDEPTH, 0, 1)
wc = np.stack([np.interp(dn, lut_d, lut_c[:, k]) for k in range(3)], -1)
wn = smooth_noise((TH, TW), 6, 11)[..., None] * 4 + smooth_noise((TH, TW), 1.2, 12)[..., None] * 3
wc = wc + wn
wm = np.clip(dn / 0.04, 0, 1)[..., None]
img = img * (1 - wm) + wc * wm

# packed-dirt floor inside base + trodden path at the entrance
Xt, Zt = coords(TW, TH); Zt = Zt[::-1]
inside = rrect_sd(Xt, Zt, BASE_C[0], BASE_C[1], IN_HX + 0.3, IN_HZ + 0.3, 1.5)
pathm = np.clip(1 - np.hypot((Xt - BASE_C[0]) / 2.2, np.maximum(0, (Zt - (BASE_C[1] + IN_HZ)) / 6.0)), 0, 1)
pathm = pathm * (Zt > BASE_C[1] + IN_HZ - 1)
dirt_m = np.clip(-inside / 2.0, 0, 1) * 0.35 + pathm * 0.45
for (_, i0, j0, i1, j1) in BASES:   # v204 다른 거점 안쪽도 옅은 흙 바닥
    ins = rrect_sd(Xt, Zt, tc((i0 + i1) / 2), tc((j0 + j1) / 2), (i1 - i0 - 1) * T / 2, (j1 - j0 - 1) * T / 2, 0.8)
    dirt_m = np.maximum(dirt_m, np.clip(-ins / 2.0, 0, 1) * 0.25)
dirt_m = np.clip(dirt_m + smooth_noise((TH, TW), 5, 21) * 0.08 * (dirt_m > 0.02), 0, 0.7)[..., None]
dirt = np.array([142, 124, 92]) + smooth_noise((TH, TW), 2, 22)[..., None] * 8
img = img * (1 - dirt_m) + dirt * dirt_m

# rock
n1 = smooth_noise((TH, TW), 14, 31); n2 = smooth_noise((TH, TW), 4, 32); n3 = smooth_noise((TH, TW), 1.0, 33)
rock = np.array([128, 118, 104]) + (n1 * 10 + n2 * 9 + n3 * 6)[..., None]
cracks = np.abs(smooth_noise((TH, TW), 6, 34)) < 0.06
rock[cracks] *= 0.72
# lighting: top-left highlight / bottom-right shade from cliff mask gradient
cm_s = ndi.gaussian_filter(cliffm, 10)
gy, gx = np.gradient(cm_s)
shade = (-gx * 1.0 + gy * 1.0) * 220     # light from north-west (image up-left)
rock = rock + np.clip(shade, -35, 35)[..., None]
# dark edge strip (side faces map here)
dist_in = ndi.distance_transform_edt(cliffm > 0.5)
edge = np.clip(1 - dist_in / (PPM * 0.28), 0, 1)
rock = rock * (1 - 0.45 * edge[..., None])
rm = np.clip((cliffm - 0.35) / 0.3, 0, 1)[..., None]
img = img * (1 - rm) + rock * rm
# soft contact shadow around cliffs on the ground (south-east)
sh = ndi.shift(ndi.gaussian_filter(cliffm, 18), (PPM * 0.6, PPM * 0.4), order=1)
_shq = np.clip(np.floor(np.clip(sh * (1 - rm[..., 0]), 0, 1) * 3 + _bay), 0, 3) / 3   # v206b 그림자도 3단 디더 (부드러운 번짐 대신)
img = img * (1 - 0.28 * _shq)[..., None]

img = np.clip(img, 0, 255).astype(np.uint8)
# v207 풀 연두·물 파랑 채도 -30% (오래 보면 눈이 피로). 흙·바위(주황·갈색 계열)는 그대로
SAT_MUL = 0.7
_hsv = np.asarray(I.fromarray(img).convert('HSV')).copy()
_hh = _hsv[..., 0].astype(int)            # 0~255 = 0~360도
_gb = (_hh >= 35) & (_hh <= 185)           # 약 50~260도: 연두~초록~파랑
_hsv[..., 1] = np.where(_gb, np.round(_hsv[..., 1] * SAT_MUL), _hsv[..., 1]).astype(np.uint8)
img = np.asarray(I.fromarray(_hsv, 'HSV').convert('RGB'))
I.fromarray(img).save('Fort_Field.png', optimize=True)

# v206 해안 거리 지도 (물 셰이더용): 물 면(0.22m) 위로 드러난 땅까지의 거리, 흔들림 ±0.12m, 0~SHORE_MAX m → 0~255
SPPM, SHORE_MAX, WATER_Y = 12, 2.4, 0.22
SW, SH = int(W * SPPM), int(H * SPPM)
dep_s = np.asarray(I.fromarray(depth.astype(np.float32)).resize((SW, SH), I.BILINEAR))[::-1]
land_s = dep_s < WATER_Y
dist = ndi.distance_transform_edt(~land_s) / SPPM
wob = ndi.gaussian_filter(np.random.default_rng(77).standard_normal((SH, SW)), 8 * SPPM / 48)
wob = wob / max(1e-6, wob.std()) * (2.0 / 48)
dist = np.where(land_s, 0.0, np.maximum(0.0, dist + wob))
shore = np.clip(dist / SHORE_MAX * 255, 0, 255).astype(np.uint8)
I.fromarray(shore, 'L').save('Fort_Shore.png', optimize=True)

# layout
with open('Fort_Layout.txt', 'w', encoding='utf-8', newline='\n') as f:
    f.write('# 요새 맵 배치 (맵 가운데 기준 m, +x 동쪽, +z 북쪽). fort_map_gen.py가 만듦. v204 칸 2.5m\n')
    f.write(f'player {PLAYER[0]:.2f} {PLAYER[1]:.2f}\n')
    f.write(f'base {BASE_C[0]:.2f} {BASE_C[1]:.2f} {IN_HX:.2f} {IN_HZ:.2f}\n')
    f.write(f'wall {tc(C_GATE[1]):.2f} {tc(C_GATE[2]):.2f} {C_GATE[3]} {T:.2f}\n')
    for s_ in SPAWNS:
        f.write(f'spawn {s_[0]:.2f} {s_[1]:.2f}\n')
    f.write('# 거점 범위(zone 이름 x z 반가로 반세로, 벽 포함)·입구 자리(slot 거점 x z 각도 길이). 벽은 플레이어가 X로 지음\n')
    for (nm, i0, j0, i1, j1) in BASES[:2]:
        f.write(f'zone {nm} {tc((i0+i1)/2):.2f} {tc((j0+j1)/2):.2f} {(i1-i0+1)*T/2:.2f} {(j1-j0+1)*T/2:.2f}\n')
    f.write(f'zone C {BASE_C[0]:.2f} {BASE_C[1]:.2f} {IN_HX:.2f} {IN_HZ:.2f}\n')
    for (nm, i0, j0, i1, j1) in BASES[2:]:
        f.write(f'zone {nm} {tc((i0+i1)/2):.2f} {tc((j0+j1)/2):.2f} {(i1-i0+1)*T/2:.2f} {(j1-j0+1)*T/2:.2f}\n')
    for (nm, gi, gj, yaw) in GATES + [C_GATE]:
        f.write(f'slot {nm} {tc(gi):.2f} {tc(gj):.2f} {yaw} {T:.2f}\n')
print('done', TW, TH)
