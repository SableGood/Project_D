# v204 Esc '포탑 목록' 테크 트리 그림: 모든 노드를 96×96으로 찍어 한 장(11열 × 5행)으로
# PD_ASSETS=<Assets 폴더> python tree_icons.py <출력 폴더>  → TurretTreeIcons.png / .txt
import sys, os, numpy as np, compose, sheets
from PIL import Image
out = sys.argv[1] if len(sys.argv) > 1 else '.'
S = 96
lines = ['TR010', 'TR020', 'TR030', 'TR040', 'TR050']
A = Image.new('RGBA', (S * 11, S * 5), (0, 0, 0, 0)); idx = []
for r, ln in enumerate(lines):
    for c, code in enumerate(sheets.LINES[ln]):
        a = np.asarray(compose.shot(code, S, 30).convert('RGB')).copy()
        al = np.where((a == [24, 24, 23]).all(-1), 0, 255).astype(np.uint8)   # 배경색 → 투명
        A.paste(Image.fromarray(np.dstack([a, al]), 'RGBA'), (c * S, r * S)); idx.append(f'{code} {c} {r}')
A.save(os.path.join(out, 'TurretTreeIcons.png'), optimize=True)
open(os.path.join(out, 'TurretTreeIcons.txt'), 'w', newline='\n').write(f'# 포탑 테크 트리 그림 ({S}칸, 열 행). Tools/turret_parts/tree_icons.py가 만듦\n' + '\n'.join(idx) + '\n')
