"""v204 Fort map generator: Fort_Field.png, Fort_Height.bytes (depth + raise), Fort_Layout.txt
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
OUTCROPS = [(-20.0, 13.5, 2.6), (21.0, 13.0, 2.4), (-34.5, -5.0, 1.5), (18.5, -9.5, 2.0),
            (-10.5, 21.0, 1.6), (10.0, 22.0, 1.8), (-36.0, 15.5, 1.4), (-17.0, -22.0, 1.8),
            (16.0, -22.0, 1.8), (-12.0, 4.0, 1.2), (12.0, -3.5, 1.2)]
SPAWNS = [(-37.0, 18.0), (-17.0, 24.5), (0.0, 24.5), (17.0, 24.5), (37.0, 18.0)]   # 위쪽 10시~2시
PLAYER = (0.0, 0.0)
# 거점 칸 범위 (이름, i0, j0, i1, j1) — 벽 포함 바깥 둘레. 입구 = 벽 줄의 1칸 (거점, i, j, 각도)
BASES = [('A', -14, 0, -9, 4), ('B', -14, -9, -10, -4), ('D', 9, -9, 14, -6), ('E', 10, 0, 14, 4)]
GATES = [('A', -12, 4, 0), ('A', -9, 2, 90), ('B', -12, -4, 0), ('B', -10, -6, 90), ('D', 11, -6, 0), ('E', 10, 2, 90)]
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
    gap = (np.abs(X - gx) < T / 2) & (Z > BASE_C[1])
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
sc = (TW / crop.shape[1])
crop = np.asarray(I.fromarray(crop).resize((TW, int(crop.shape[0] * sc)), I.LANCZOS)).astype(float)
ch = crop.shape[0]
grass = np.zeros((TH, TW, 3))
grass[:ch] = crop
flip = crop[::-1, ::-1]
start = TH - ch
ov = ch - start
grass_low = np.zeros_like(grass); grass_low[start:] = flip
w = np.zeros((TH, 1, 1)); w[start:ch, 0, 0] = np.linspace(0, 1, ov); w[ch:] = 1
grass = grass * (1 - w) + grass_low * w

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
img = img * (1 - 0.28 * np.clip(sh * (1 - rm[..., 0]), 0, 1))[..., None]

img = np.clip(img, 0, 255).astype(np.uint8)
I.fromarray(img).save('Fort_Field.png', optimize=True)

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
