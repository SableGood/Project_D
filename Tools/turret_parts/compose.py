import numpy as np, geo, kit, kitrender, nodes, math
from base_render import load
from PIL import Image, ImageDraw, ImageFont
HEAD={'TR010':'TR010_Top','TR020':'TR020_Top','TR030':'TR030_Top','TR040':'TR040_Top','TR050':'TR050_Top'}
STAGE_SCALE={1:1.0,2:1.06,3:1.12,4:1.2}
TINT_K={1:0.0,2:0.0,3:0.0,4:0.0}   # v204 갈래 색 없음 (계열 색으로 통일)
def stage_of(code):
    if code.endswith('X'): return 4
    d=code[2:]
    return 1 if len(d)==3 and d.endswith('0') else (2 if len(d)==3 else 3)
TINT={}   # 노드 색 (갈래별)
def tint_of(code):
    if code in TINT: return TINT[code]
    return (1,1,1)
_cache={}
def pf(n):
    if n not in _cache: _cache[n]=load(n)
    return _cache[n]
def compose(code, base_scale=1.2):
    turret=nodes.N[code]['turret'] if code in nodes.N else code
    P=pf(turret); spec=nodes.N.get(code,{})
    st=stage_of(code); S=STAGE_SCALE[st]
    hk=P.find(HEAD[turret]); Wh=P.world(hk)
    Sx=Wh@np.diag([S,S,S,1])@np.linalg.inv(Wh)
    hide=set(spec.get('hide',[]))
    groups=[]
    tint=np.array(tint_of(code)); k=TINT_K[st]
    for m in P.meshes:
        trk=P.trOfGo[m['go']]; nm=P.tr[trk]['name']
        if nm in hide: continue
        under=P.under(trk,hk)
        X=Sx if under else np.eye(4)
        if trk==P.root: X=np.diag([base_scale,1,base_scale,1])
        gs=geo.tris_of_prefab(P,xf=np.eye(4),skip=lambda t,trk=trk:t!=trk)
        for g in gs:
            g['P']=np.einsum('ij,nkj->nki',X[:3,:3],g['P'])+X[:3,3]
            if under and k>0: g['col']=tuple(np.array(g['col'])*(1-k)+np.array(g['col'])*tint*k)
        groups+=gs
    for cp in spec.get('copy',[]):
        Q=pf(cp['src']); trk=Q.find(cp['part'])
        gs=geo.tris_of_prefab(Q,skip=lambda t,trk=trk:t!=trk)
        for g in gs:
            g['P']=np.einsum('ij,nkj->nki',Sx[:3,:3],g['P'])+Sx[:3,3]
            if k>0: g['col']=tuple(np.array(g['col'])*(1-k)+np.array(g['col'])*tint*k)
        groups+=gs
    if 'head' in spec: groups+=kitrender.groups(spec['head'],Sx)
    for sp in spec.get('spin',[]): groups+=kitrender.groups(sp['mesh'],np.eye(4) if sp.get('to')=='root' else Sx)
    if 'root' in spec: groups+=kitrender.groups(spec['root'])
    return groups
def shot(code,size=300,scale=62,view=0):
    G=compose(code)
    eye=[(4.2,4.6,-4.6),(-4.4,3.6,4.0),(0.0,9.0,-6.3)][view]
    return geo.render(G,eye=eye,target=(0,0.95,0.3),size=(size,size),scale=scale)
