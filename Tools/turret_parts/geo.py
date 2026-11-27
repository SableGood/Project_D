# 유니티 프리팹(YAML) → 계층·ProBuilder 메시·재질/텍스처 파싱 + 간단한 소프트웨어 렌더러
import re, struct, math, os, json
import numpy as np
from PIL import Image

import os as _os
# 프로젝트 Assets 폴더 (이 파일 기준 ../../Assets). 다른 곳이면 PD_ASSETS 환경변수
ROOT=_os.environ.get('PD_ASSETS') or _os.path.normpath(_os.path.join(_os.path.dirname(_os.path.abspath(__file__)),'..','..','Assets'))
def rd(p): return open(p,encoding='utf-8',errors='ignore').read().replace('\r\n','\n')

# guid → 경로 (meta 파일 스캔)
GUID={}
for dp,dn,fn in os.walk(ROOT):
    for f in fn:
        if f.endswith('.meta'):
            m=re.search(r'guid: ([0-9a-f]{32})',rd(os.path.join(dp,f)))
            if m: GUID[m.group(1)]=os.path.join(dp,f[:-5])

def mat_tex(guid):
    p=GUID.get(guid)
    if not p or not p.endswith('.mat') or not os.path.exists(p): return None,None
    t=rd(p)
    m=re.search(r'- _MainTex:\n\s+m_Texture: \{fileID: \d+, guid: ([0-9a-f]+)',t)
    c=re.search(r'- _Color: \{r: ([\d.]+), g: ([\d.]+), b: ([\d.]+), a: ([\d.]+)\}',t)
    col=tuple(float(x) for x in c.groups()) if c else (1,1,1,1)
    tp=GUID.get(m.group(1)) if m else None
    return tp,col

def V(b,key):
    m=re.search(key+r': \{x: ([-\de.]+), y: ([-\de.]+), z: ([-\de.]+)(?:, w: ([-\de.]+))?\}',b)
    return [float(v) for v in m.groups() if v is not None] if m else None

def floats(b,key,n):
    m=re.search(key+r':\n((?:  - \{[^\n]*\}\n)+)',b)
    if not m: return []
    return [[float(x) for x in re.findall(r'[xyzw]: ([-\de.]+)',line)][:n] for line in m.group(1).strip().split('\n')]

def qmat(q):
    x,y,z,w=q
    return np.array([[1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)],
                     [2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)],
                     [2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)]])
def trs(p,q,s):
    M=np.eye(4); M[:3,:3]=qmat(q)@np.diag(s); M[:3,3]=p; return M

class Prefab:
    def __init__(self,path):
        txt=rd(path)
        docs=re.split(r'\n--- !u!(\d+) &(-?\d+)[^\n]*\n','\n'+txt)
        self.objs={docs[i+1]:(docs[i],docs[i+2]) for i in range(1,len(docs),3)}
        self.go={}; self.tr={}; self.trOfGo={}
        for k,(c,b) in self.objs.items():
            if c=='1': self.go[k]=re.search(r'm_Name: (.*)',b).group(1).strip()
        for k,(c,b) in self.objs.items():
            if c=='4' and 'm_GameObject' in b:
                g=re.search(r'm_GameObject: \{fileID: (-?\d+)\}',b).group(1)
                par=re.search(r'm_Father: \{fileID: (-?\d+)\}',b).group(1)
                self.tr[k]=dict(go=g,par=par,name=self.go.get(g,'?'),M=trs(V(b,'m_LocalPosition'),V(b,'m_LocalRotation'),V(b,'m_LocalScale')))
                self.trOfGo[g]=k
        self.mr={}  # go -> material guids
        for k,(c,b) in self.objs.items():
            if c=='23':
                g=re.search(r'm_GameObject: \{fileID: (-?\d+)\}',b).group(1)
                self.mr[g]=re.findall(r'- \{fileID: 2100000, guid: ([0-9a-f]+)',b)
        self.meshes=[]
        for k,(c,b) in self.objs.items():
            if c!='114' or 'm_Positions' not in b: continue
            g=re.search(r'm_GameObject: \{fileID: (-?\d+)\}',b).group(1)
            pos=np.array(floats(b,'m_Positions',3)); uv=np.array(floats(b,'m_Textures0',2)) if 'm_Textures0' in b else None
            fb=b[b.index('m_Faces:'):b.index('m_SharedVertices:')]
            faces=[]
            for blk in re.split(r'\n  - m_Indexes: ',fb)[1:]:
                h=blk.split('\n')[0].strip()
                idx=[struct.unpack('<i',bytes.fromhex(h[i:i+8]))[0] for i in range(0,len(h),8)]
                sm=re.search(r'm_SubmeshIndex: (\d+)',blk); faces.append((idx,int(sm.group(1)) if sm else 0))
            self.meshes.append(dict(go=g,name=self.go.get(g,'?'),pos=pos,uv=uv,faces=faces,mats=self.mr.get(g,[])))
        # 루트 (부모 없음)
        self.root=[k for k,t in self.tr.items() if t['par']=='0'][0]
    def world(self,trk):
        M=np.eye(4)
        while trk in self.tr:
            M=self.tr[trk]['M']@M; trk=self.tr[trk]['par']
        return M
    def find(self,name):
        for k,t in self.tr.items():
            if t['name']==name: return k
    def path(self,trk):
        out=[]
        while trk in self.tr: out.append(self.tr[trk]['name']); trk=self.tr[trk]['par']
        return '/'.join(reversed(out))
    def under(self,trk,anc):
        while trk in self.tr:
            if trk==anc: return True
            trk=self.tr[trk]['par']
        return False

TEXCACHE={}
def tex(path):
    if path not in TEXCACHE:
        im=Image.open(path).convert('RGB'); TEXCACHE[path]=np.asarray(im).astype(np.float32)/255.
    return TEXCACHE[path]

# 렌더용 삼각형 묶음: (월드 좌표 tri[N,3,3], uv[N,3,2], 텍스처 or 색)
def tris_of_prefab(pf, xf=np.eye(4), skip=lambda trk:False):
    out=[]
    for m in pf.meshes:
        trk=pf.trOfGo[m['go']]
        if skip(trk): continue
        W=xf@pf.world(trk)
        P=(np.c_[m['pos'],np.ones(len(m['pos']))]@W.T)[:,:3]
        for idx,sm in m['faces']:
            mg=m['mats'][min(sm,len(m['mats'])-1)] if m['mats'] else None
            tp,col=mat_tex(mg) if mg else (None,(0.6,0.6,0.6,1))
            T=np.array(idx).reshape(-1,3)
            out.append(dict(P=P[T],UV=(m['uv'][T] if m['uv'] is not None and len(m['uv']) else None),tex=tp,col=col[:3]))
    return out

def render(groups, eye, target, size=(520,520), fov=None, scale=None, bg=(24,24,23), light=(0.4,0.8,-0.45)):
    W,H=size
    eye=np.array(eye,float); target=np.array(target,float)
    f=target-eye; f/=np.linalg.norm(f)
    r=np.cross([0,1,0],f); r/=np.linalg.norm(r); u=np.cross(f,r)
    img=np.zeros((H,W,3),np.float32); img[:]=np.array(bg)/255.
    zb=np.full((H,W),np.inf,np.float32)
    L=np.array(light,float); L/=np.linalg.norm(L)
    for g in groups:
        P=g['P']-eye
        X=P@r; Y=P@u; Z=P@f
        if scale: sx=X*scale+W/2; sy=H/2-Y*scale
        else:
            k=(H/2)/math.tan(math.radians(fov)/2)
            sx=X/Z*k+W/2; sy=H/2-Y/Z*k
        tx=(g['tex'] if isinstance(g['tex'],np.ndarray) else tex(g['tex'])) if g['tex'] is not None else None
        for i in range(len(P)):
            a=np.array([sx[i],sy[i]]).T; z=Z[i]
            n=np.cross(g['P'][i][1]-g['P'][i][0],g['P'][i][2]-g['P'][i][0]); nn=np.linalg.norm(n)
            if nn<1e-12: continue
            n/=nn
            # 유니티(왼손) 감김: 시계방향이 앞면. 화면 좌표(y 아래)에서 면적 부호로 앞뒤 판정
            area=(a[1,0]-a[0,0])*(a[2,1]-a[0,1])-(a[2,0]-a[0,0])*(a[1,1]-a[0,1])
            if area<=0: continue   # 뒷면 제거
            shade=1.0 if g.get('unlit') else 0.42+0.58*max(0.0,float(n@L))
            x0=max(int(np.floor(a[:,0].min())),0); x1=min(int(np.ceil(a[:,0].max())),W-1)
            y0=max(int(np.floor(a[:,1].min())),0); y1=min(int(np.ceil(a[:,1].max())),H-1)
            if x0>x1 or y0>y1: continue
            xs,ys=np.meshgrid(np.arange(x0,x1+1)+0.5,np.arange(y0,y1+1)+0.5)
            d=area
            w0=((a[1,0]-xs)*(a[2,1]-ys)-(a[2,0]-xs)*(a[1,1]-ys))/d
            w1=((a[2,0]-xs)*(a[0,1]-ys)-(a[0,0]-xs)*(a[2,1]-ys))/d
            w2=1-w0-w1
            msk=(w0>=-1e-6)&(w1>=-1e-6)&(w2>=-1e-6)
            if not msk.any(): continue
            zz=w0*z[0]+w1*z[1]+w2*z[2]
            sub=zb[y0:y1+1,x0:x1+1]; ok=msk&(zz<sub)
            if not ok.any(): continue
            if tx is not None and g['UV'] is not None:
                uv=g['UV'][i]
                U=(w0*uv[0,0]+w1*uv[1,0]+w2*uv[2,0])%1.0; Vv=(w0*uv[0,1]+w1*uv[1,1]+w2*uv[2,1])%1.0
                th,tw=tx.shape[:2]
                c=tx[np.clip(((1-Vv)*th).astype(int),0,th-1),np.clip((U*tw).astype(int),0,tw-1)]
                c=c*np.array(g['col'])
            else:
                c=np.ones(xs.shape+(3,))*np.array(g['col'])
            al=g.get('alpha',1.0)
            if al<0.999:
                reg=img[y0:y1+1,x0:x1+1]; reg[ok]=reg[ok]*(1-al)+(c*shade)[ok]*al; img[y0:y1+1,x0:x1+1]=reg
            else:
                sub[ok]=zz[ok]
                img[y0:y1+1,x0:x1+1][ok]=(c*shade)[ok]
    return Image.fromarray((np.clip(img,0,1)*255).astype(np.uint8))
