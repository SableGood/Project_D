# 도트 이펙트 만들기 (v203): python build.py [미리보기 폴더]
#  - Assets/Resources/Image/FX/Fx_*.png + .txt (PixelFx 형식) + .meta (점 필터·압축 없음)
#  - Fx_tech_atlas.png + .txt (이름 x y w h 피벗x 피벗y, y는 위에서부터)
import os, sys, hashlib, math
from PIL import Image
import numpy as np
from pix import *
import sheets, atlas

ROOT = os.environ.get('PD_ASSETS', os.path.join(os.path.dirname(__file__), '..', '..', 'Assets'))
OUT = os.path.join(ROOT, 'Resources', 'Image', 'FX')
PREV = sys.argv[1] if len(sys.argv) > 1 else None

TEX_META = '''fileFormatVersion: 2
guid: {guid}
TextureImporter:
  serializedVersion: 13
  mipmaps:
    enableMipMap: 0
    sRGBTexture: 1
  isReadable: 0
  textureSettings:
    serializedVersion: 2
    filterMode: 0
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  maxTextureSize: 4096
  alphaUsage: 1
  alphaIsTransparency: 1
  textureType: 0
  textureShape: 1
  platformSettings:
  - serializedVersion: 4
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 4096
    textureFormat: -1
    textureCompression: 0
    compressionQuality: 50
  userData: 
  assetBundleName: 
  assetBundleVariant: 
'''
TXT_META = '''fileFormatVersion: 2
guid: {guid}
TextScriptImporter:
  externalObjects: {{}}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
'''

def guid(name): return hashlib.md5(('ProjectD/FX/' + name).encode()).hexdigest()

def write(name, img, info):
    os.makedirs(OUT, exist_ok=True)
    img.save(os.path.join(OUT, name + '.png'))
    with open(os.path.join(OUT, name + '.txt'), 'w', newline='\n') as f: f.write(info)
    for ext, tpl in (('.png', TEX_META), ('.txt', TXT_META)):
        p = os.path.join(OUT, name + ext + '.meta')
        if not os.path.exists(p):
            with open(p, 'w', newline='\n') as f: f.write(tpl.format(guid=guid(name + ext)))

def sheet(spec):
    fr = spec['frames']; n = len(fr); cw, ch = fr[0].w, fr[0].h
    cols = min(n, 8); rows = (n + cols - 1) // cols
    big = np.zeros((rows * ch, cols * cw, 4), np.uint8)
    for i, c in enumerate(fr):
        x, y = (i % cols) * cw, (i // cols) * ch
        big[y:y + ch, x:x + cw] = c.a
    info = f"{n} {cols} {cw} {ch} {spec['fps']} {spec['pivot'][0]} {spec['pivot'][1]} {spec['loop']}\n"
    write(spec['name'], Image.fromarray(big, 'RGBA'), info)
    return big, cols, cw, ch

TINTS = {'Fx_puff': (1, 1, 1), 'Fx_ring': (0.55, 0.92, 1), 'Fx_splat': (0.55, 0.95, 0.4), 'Fx_starburst': (1, 0.5, 0.8),
         'Fx_dirt': (0.62, 0.5, 0.38), 'Fx_pop': (0.6, 0.9, 1), 'Fx_reticle': (1, 0.3, 0.25), 'Fx_beacon': (1, 0.85, 0.4)}

if __name__ == '__main__':
    previews = []
    for f in sheets.ALL:
        spec = f()
        sheet(spec)
        t = TINTS.get(spec['name'], (1, 1, 1))
        row = []
        for c in spec['frames']:
            a = c.a.astype(np.float32)
            a[:, :, :3] *= np.array(t, np.float32)
            row.append(a.astype(np.uint8))
        previews.append((spec['name'], row))
        print(spec['name'], len(spec['frames']), 'frames', spec['frames'][0].w, 'x', spec['frames'][0].h)
    at, rects = atlas.build_atlas()
    info = ''.join(f'{n} {x} {y} {w} {h} {px:g} {py:g}\n' for n, x, y, w, h, px, py in rects)
    write('Fx_tech_atlas', Image.fromarray(at.a, 'RGBA'), info)
    print('atlas', len(rects), 'sprites')
    if PREV:
        os.makedirs(PREV, exist_ok=True)
        BG = (64, 84, 56, 255)
        for name, row in previews:
            S = 3 if row[0].shape[1] <= 64 else 2
            h, w = row[0].shape[:2]
            img = Image.new('RGBA', ((w + 4) * len(row) * S, h * S), BG)
            for i, a in enumerate(row):
                im = Image.fromarray(a, 'RGBA').resize((w * S, h * S), Image.NEAREST)
                bg = Image.new('RGBA', im.size, BG); bg.alpha_composite(im)
                img.paste(bg, (i * (w + 4) * S, 0))
            img.save(os.path.join(PREV, name + '.png'))
        im = Image.fromarray(at.a, 'RGBA').resize((128 * 5, 128 * 5), Image.NEAREST)
        bg = Image.new('RGBA', im.size, BG); bg.alpha_composite(im); bg.save(os.path.join(PREV, 'atlas.png'))
