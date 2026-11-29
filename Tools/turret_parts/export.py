# 포탑 강화 부품 → Assets/Resources/TurretParts/TurretParts.json (게임이 읽음)
#  사용: python export.py  (필요: numpy, pillow). 미리보기: python sheets.py 2 TR010 → TR010_v2.png
import json, os, numpy as np, kit, nodes, compose, geo
from base_render import load
HEAD=compose.HEAD
def r3(a): return [round(float(x),4) for x in a]
def mesh_json(tris, X, uv3=True):
    """tris: [(p0,p1,p2,uv0,uv1,uv2,mat)], X: 4x4 (작성 좌표 → 붙일 곳의 로컬)"""
    R=X[:3,:3]; Ninv=np.linalg.inv(R).T
    V=[];Nn=[];UV=[];subs={}
    for t in tris:
        P=[R@p+X[:3,3] for p in t[:3]]
        n=np.cross(P[1]-P[0],P[2]-P[0]); nl=np.linalg.norm(n)
        if nl<1e-12: continue
        n=n/nl
        base=len(V)
        for k in range(3):
            V.append(P[k]); Nn.append(n); UV.append(t[3+k])
        subs.setdefault(t[6],[]).extend([base,base+1,base+2])
    # 같은 정점(위치·법선·UV) 합치기
    idx={}; V2=[];N2=[];U2=[]; remap=[]
    for p,n,u in zip(V,Nn,UV):
        k=(round(p[0],3),round(p[1],3),round(p[2],3),round(n[0],2),round(n[1],2),round(n[2],2),round(u[0],3),round(u[1],3))
        if k not in idx: idx[k]=len(V2); V2.append(p); N2.append(n); U2.append(u)
        remap.append(idx[k])
    subs2=[dict(mat=k,tri=[remap[i] for i in v]) for k,v in subs.items()]
    q=lambda a,d: [round(float(x),d) for x in np.array(a).ravel()]
    return dict(v=q(V2,3),n=q(N2,2),uv=q(U2,3),subs=subs2)
def copy_json(src,part,X,matFrom):
    P=load(src); trk=P.find(part); m=[mm for mm in P.meshes if P.trOfGo[mm['go']]==trk][0]
    W=P.world(trk); M=X@W
    tris=[]
    for idx,sm in m['faces']:
        T=np.array(idx).reshape(-1,3)
        for t in T:
            pts=[np.array(m['pos'][i]) for i in t]; uvs=[tuple(m['uv'][i]) for i in t]
            tris.append((pts[0],pts[1],pts[2],uvs[0],uvs[1],uvs[2],'self:'+matFrom))
    return mesh_json(tris,M)
out=dict(version=1,headScale={t:r3(np.linalg.norm(load(t).world(load(t).find(HEAD[t]))[:3,:3],axis=0)) for t in HEAD},tex={k:kit.png_b64(k) for k in kit.TEX},decal=sorted(kit.DECAL),nodes={})
for code,spec in nodes.N.items():
    P=load(spec['turret']); hk=P.find(HEAD[spec['turret']]); Wh=P.world(hk).copy(); Wh[:3,:3]=Wh[:3,:3]/np.linalg.norm(Wh[:3,:3],axis=0); Hinv=np.linalg.inv(Wh)
    Rw=P.world(P.root); Rinv=np.linalg.inv(Rw)
    nd=dict(turret=spec['turret'],hide=spec.get('hide',[]),parts=[],copy=[])
    if 'muzzle' in spec: nd['muzzle']=[r3((Hinv@np.array([*p,1]))[:3]) for p in spec['muzzle']]
    if 'head' in spec and spec['head'].tris: nd['parts'].append(dict(to='head',mesh=mesh_json(spec['head'].tris,Hinv)))
    if 'root' in spec and spec['root'].tris: nd['parts'].append(dict(to='root',mesh=mesh_json(spec['root'].tris,Rinv)))
    for sp in spec.get('spin',[]):
        to=sp.get('to','head'); X=Hinv if to=='head' else Rinv
        piv=(X@np.array([*sp['pivot'],1]))[:3]
        T=np.eye(4); T[:3,3]=-piv
        ax=X[:3,:3]@np.array(sp['axis'],float); ax/=np.linalg.norm(ax)
        nd['parts'].append(dict(to=to,pivot=r3(piv),axis=r3(ax),speed=sp['speed'],mesh=mesh_json(sp['mesh'].tris,T@X)))
    for cp in spec.get('copy',[]):
        nd['copy'].append(dict(mesh=copy_json(cp['src'],cp['part'],Hinv,cp['matFrom'])))
    out['nodes'][code]=nd
s=json.dumps(out,separators=(',',':'),ensure_ascii=False)
# 유니티 JsonUtility용 (사전 없이 배열)
U=dict(version=1,
  tex=[dict(key=k,png=v,decal=k in kit.DECAL) for k,v in out['tex'].items()],
  nodes=[])
for code,nd in out['nodes'].items():
    u=dict(code=code,turret=nd['turret'],hide=nd['hide'],muzzle=[x for p in nd.get('muzzle',[]) for x in p],parts=[],copy=[])
    for p in nd['parts']:
        u['parts'].append(dict(to=p['to'],spin='pivot' in p,pivot=p.get('pivot',[0,0,0]),axis=p.get('axis',[0,1,0]),speed=p.get('speed',0),mesh=p['mesh']))
    for c in nd['copy']: u['copy'].append(dict(mesh=c['mesh']))
    U['nodes'].append(u)
su=json.dumps(U,separators=(',',':'),ensure_ascii=False)
OUT=os.environ.get('PD_PARTS_OUT') or os.path.join(geo.ROOT,'Resources','TurretParts','TurretParts.json')   # v204 다른 곳에 쓸 때
os.makedirs(os.path.dirname(OUT),exist_ok=True)
open(OUT,'w',encoding='utf-8').write(su); print('unity json',len(su)/1e6,'MB →',OUT)
print(len(s)/1e6,'MB')
# 검사: 머리·루트 변환이 단위 크기인지
for t in ['TR010','TR020','TR030','TR040','TR050','TR022']:
    P=load(t); 
    for k,v in P.tr.items():
        sc=np.linalg.norm(v['M'][:3,:3],axis=0)
        if np.abs(sc-1).max()>1e-3: print('scale',t,P.path(k),sc.round(3))
