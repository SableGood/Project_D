# 포탑 강화 부품 키트: 텍스처(도트) + 기본 도형 메시 (프리팹 루트 좌표, 미터, y 위, z 앞)
import numpy as np, math, io, base64
from PIL import Image

# ---------- 도트 텍스처 (회색조는 재질 색으로 곱해 씀) ----------
def _g(v): return (v,v,v)
def tile_plate(rivets=True):
    a=np.full((32,32,3),0.80)
    a[0,:]=a[-1,:]=a[:,0]=a[:,-1]=0.32            # 테두리(진하게)
    a[1,1:-1]=0.97; a[1:-1,1]=0.93                  # 위·왼 밝은 모서리
    a[-2,1:-1]=0.62; a[1:-1,-2]=0.66                # 아래·오른 그늘
    if rivets:
        for y,x in [(4,4),(4,26),(26,4),(26,26)]:
            a[y:y+2,x:x+2]=0.5; a[y,x]=1.0
    return a
def tile_plain():
    a=np.full((16,16,3),0.82); a[0,:]=a[-1,:]=a[:,0]=a[:,-1]=0.38; a[1,1:-1]=0.95; a[-2,1:-1]=0.68
    return a
def tile_vent():
    a=tile_plate(False)
    for y in range(6,27,4): a[y,5:27]=0.28; a[y+1,5:27]=0.55
    return a
def tile_ribs():
    a=np.full((16,16,3),0.62)
    for x in range(0,16,4): a[:,x]=0.30; a[:,x+1]=0.85
    return a
def tile_hazard():
    a=np.zeros((32,32,3))
    o=np.array([232,137,43])/255.; k=np.array([42,36,32])/255.
    for y in range(32):
        for x in range(32): a[y,x]=o if ((x+y)//6)%2==0 else k
    a[0,:]=a[-1,:]=a[:,0]=a[:,-1]=0.12
    return a
def tile_white(): return np.ones((4,4,3))
def tile_grid():
    a=np.full((16,16,3),0.85); a[::4,:]=0.45; a[:,::4]=0.45; return a
def tile_mirror():
    a=np.zeros((16,16,3))
    for y in range(16):
        for x in range(16):
            v=0.92 if ((x//4)+(y//4))%2==0 else 0.62
            a[y,x]=v
    a[::4,:]=0.25; a[:,::4]=0.25
    a[1::8,1::8]=1.0
    return a

def _draw(rows, pal):
    h=len(rows); w=len(rows[0]); a=np.zeros((h,w,3))
    for y,r in enumerate(rows):
        for x,ch in enumerate(r): a[y,x]=np.array(pal[ch])/255.
    return a
SKULL=_draw([
"KKKKKKKKKKKKKKKK",
"KDDDDDDDDDDDDDDK",
"KDDDDWWWWWWDDDDK",
"KDDDWWWWWWWWDDDK",
"KDDWWWWWWWWWWDDK",
"KDDWWKKWWKKWWDDK",
"KDDWWKKWWKKWWDDK",
"KDDWWWWKKWWWWDDK",
"KDDDWWWWWWWWDDDK",
"KDDDDWKWKWKDDDDK",
"KDDDDWWWWWWDDDDK",
"KDDDDDDDDDDDDDDK",
"KDWDDDDDDDDDDWDK",
"KDDWWDDDDDDWWDDK",
"KDDDDDDDDDDDDDDK",
"KKKKKKKKKKKKKKKK"],{'K':(25,22,26),'D':(60,58,66),'W':(236,232,214)})
CROSS=_draw([
"KKKKKKKKKKKKKKKK",
"KWWWWWWWWWWWWWWK",
"KWWWWWWWWWWWWWWK",
"KWWWWWRRRRWWWWWK",
"KWWWWWRRRRWWWWWK",
"KWWWWWRRRRWWWWWK",
"KWWRRRRRRRRRRWWK",
"KWWRRRRRRRRRRWWK",
"KWWRRRRRRRRRRWWK",
"KWWRRRRRRRRRRWWK",
"KWWWWWRRRRWWWWWK",
"KWWWWWRRRRWWWWWK",
"KWWWWWRRRRWWWWWK",
"KWWWWWWWWWWWWWWK",
"KWWWWWWWWWWWWWWK",
"KKKKKKKKKKKKKKKK"],{'K':(40,30,30),'W':(238,236,230),'R':(214,52,52)})
CLOCK=_draw([
"................",
".....KKKKKK.....",
"...KKWWWWWWKK...",
"..KWWWWBWWWWWK..",
"..KWWWWBWWWWWK..",
".KWBWWWBWWWWBWK.",
".KWWWWWBWWWWWWK.",
".KWWWWWBWWWWWWK.",
".KWBWWWBBBBBBWK.",
".KWWWWWWWWWWWWK.",
".KWWWWWWWWWWWWK.",
"..KWWWWWWWWWWK..",
"..KWWWWBWWWWWK..",
"...KKWWWWWWKK...",
".....KKKKKK.....",
"................"],{'.':(70,60,40),'K':(40,34,24),'W':(250,236,190),'B':(40,34,24)})
VEND=_draw([
"KKKKKKKKKKKKKKKK",
"KRRRRRRRRRRRRRRK",
"KRWWWWWWWWWWRRRK",
"KRWBWYWGWBWWRYRK",
"KRWBWYWGWBWWRRRK",
"KRWWWWWWWWWWRGRK",
"KRWGWBWYWGWWRRRK",
"KRWGWBWYWGWWRBRK",
"KRWWWWWWWWWWRRRK",
"KRWYWGWBWYWWRKRK",
"KRWYWGWBWYWWRKRK",
"KRWWWWWWWWWWRRRK",
"KRRRRRRRRRRRRRRK",
"KRKKKKKKKKKKRRRK",
"KRRRRRRRRRRRRRRK",
"KKKKKKKKKKKKKKKK"],{'K':(30,24,28),'R':(205,48,58),'W':(196,226,236),'B':(60,110,220),'Y':(240,200,60),'G':(80,190,90)})
SPEAKER=_draw([
"KKKKKKKKKKKKKKKK",
"KDDDDDDDDDDDDDDK",
"KDDDDGGGGGGDDDDK",
"KDDDGGKGGKGGDDDK",
"KDDGGKGGKGGKGDDK",
"KDGGKGGKGGKGGGDK",
"KDGKGGKKKKGGKGDK",
"KDGGGKKWWKKGGGDK",
"KDGKGKKWWKKGKGDK",
"KDGGKGKKKKGKGGDK",
"KDGGGKGGKGGKGGDK",
"KDDGGGKGGKGGGDDK",
"KDDDGGGGGGGGDDDK",
"KDDDDGGGGGGDDDDK",
"KDDDDDDDDDDDDDDK",
"KKKKKKKKKKKKKKKK"],{'K':(24,24,28),'D':(70,70,80),'G':(40,40,46),'W':(150,150,160)})

TEX={'plate':tile_plate(),'plain':tile_plain(),'vent':tile_vent(),'ribs':tile_ribs(),'hazard':tile_hazard(),
     'white':tile_white(),'grid':tile_grid(),'mirror':tile_mirror(),
     'skull':SKULL,'cross':CROSS,'clock':CLOCK,'vend':VEND,'speaker':SPEAKER}
DECAL={'skull','cross','clock','vend','speaker'}     # 면 하나에 한 장 (반복 X)
def png_b64(key):
    a=(np.clip(TEX[key],0,1)*255).astype(np.uint8)
    b=io.BytesIO(); Image.fromarray(a).save(b,format='PNG'); return base64.b64encode(b.getvalue()).decode()

# ---------- 메시 ----------
# 재질 키: (tex, color(rgb 0..1), unlit, alpha) → 문자열 "tex|rrggbb|u|aa"
def M(tex='plate',col=(1,1,1),unlit=False,alpha=1.0):
    c=''.join('%02x'%int(round(max(0,min(1,v))*255)) for v in col)
    return '%s|%s|%d|%02x'%(tex,c,1 if unlit else 0,int(alpha*255))
def hexc(s): return tuple(int(s[i:i+2],16)/255. for i in (0,2,4))

class Mesh:
    def __init__(s): s.tris=[]   # (p0,p1,p2, uv0,uv1,uv2, mat)
    def add(s,o):
        s.tris+=o.tris; return s
    def tri(s,a,b,c,mat,uv=None,tile=0.4):
        a,b,c=np.array(a,float),np.array(b,float),np.array(c,float)
        n=np.cross(b-a,c-a); nn=np.linalg.norm(n)
        if nn<1e-12: return
        n/=nn
        if uv is None:
            uv=planar([a,b,c],n,tile)
        s.tris.append((a,b,c,np.array(uv[0]),np.array(uv[1]),np.array(uv[2]),mat))
    def quad(s,a,b,c,d,mat,fit=False,tile=0.4,uvq=None):
        # a,b,c,d: 반시계(바깥에서 볼 때 시계?) → 유니티 앞면: cross(b-a,c-a)가 바깥
        if fit or uvq is not None:
            q=uvq or [(0,0),(0,1),(1,1),(1,0)]
            s.tri(a,b,c,mat,[q[0],q[1],q[2]]); s.tri(a,c,d,mat,[q[0],q[2],q[3]])
        else:
            s.tri(a,b,c,mat,tile=tile); s.tri(a,c,d,mat,tile=tile)
    def xform(s,R=None,t=(0,0,0),sc=1.0):
        R=np.eye(3) if R is None else R; t=np.array(t,float)
        s.tris=[tuple([R@(p*sc)+t for p in tr[:3]])+tr[3:] for tr in s.tris]; return s

def planar(ps,n,tile):
    # 면 법선의 주축에 수직인 평면에 투영 → 미터/타일
    ax=np.argmax(np.abs(n))
    if ax==0: u,v=[2,1]
    elif ax==1: u,v=[0,2]
    else: u,v=[0,1]
    return [(p[u]/tile,p[v]/tile) for p in ps]

def rotm(axis,deg):
    axis=np.array(axis,float); axis/=np.linalg.norm(axis); a=math.radians(deg)
    x,y,z=axis; c,s_=math.cos(a),math.sin(a); C=1-c
    return np.array([[c+x*x*C,x*y*C-z*s_,x*z*C+y*s_],[y*x*C+z*s_,c+y*y*C,y*z*C-x*s_],[z*x*C-y*s_,z*y*C+x*s_,c+z*z*C]])
def look(fwd,up=(0,1,0)):
    # 로컬 +z → fwd 로 돌리는 행렬 (열: 오른·위·앞)
    f=np.array(fwd,float); f/=np.linalg.norm(f); u=np.array(up,float)
    if abs(f@u)>0.99: u=np.array([1.,0,0])
    r=np.cross(u,f); r/=np.linalg.norm(r); u2=np.cross(f,r)
    return np.c_[r,u2,f]

def box(c,size,mat,R=None,fit_front=None,tile=0.4,front_mat=None):
    """c 중심, size (x,y,z), R 회전. front_mat: +z 면만 다른 재질(데칼 fit)"""
    m=Mesh(); hx,hy,hz=np.array(size,float)/2
    P=lambda x,y,z:np.array([x*hx,y*hy,z*hz])
    faces=[ # 바깥에서 볼 때 유니티 앞면 순서 (cross(b-a,c-a)=바깥)
        ((1,-1,-1),(1,1,-1),(1,1,1),(1,-1,1),'+x'),
        ((-1,-1,1),(-1,1,1),(-1,1,-1),(-1,-1,-1),'-x'),
        ((-1,1,-1),(-1,1,1),(1,1,1),(1,1,-1),'+y'),
        ((-1,-1,1),(-1,-1,-1),(1,-1,-1),(1,-1,1),'-y'),
        ((1,-1,1),(1,1,1),(-1,1,1),(-1,-1,1),'+z'),
        ((-1,-1,-1),(-1,1,-1),(1,1,-1),(1,-1,-1),'-z')]
    for a,b,cc,d,nm in faces:
        if nm=='+z' and front_mat:
            m.quad(P(*a),P(*b),P(*cc),P(*d),front_mat,uvq=[(1,0),(1,1),(0,1),(0,0)])
        else:
            m.quad(P(*a),P(*b),P(*cc),P(*d),mat,tile=tile)
    # 월드 좌표 UV가 회전 전 기준이 되도록 먼저 UV 확정 후 이동
    return m.xform(R,c)

def cyl(p0,p1,r0,r1,seg,mat,cap0=True,cap1=True,capmat=None,tile=0.4,rot0=0.0):
    p0,p1=np.array(p0,float),np.array(p1,float); L=np.linalg.norm(p1-p0); R=look(p1-p0)
    m=Mesh(); capmat=capmat or mat
    ring=lambda r,z:[np.array([r*math.cos(2*math.pi*i/seg+rot0),r*math.sin(2*math.pi*i/seg+rot0),z]) for i in range(seg)]
    A=ring(r0,0); B=ring(r1,L)
    circ=2*math.pi*max(r0,r1)
    for i in range(seg):
        j=(i+1)%seg
        u0=i/seg*circ/tile; u1=(i+1)/seg*circ/tile; v1=L/tile
        # 바깥 = 반지름 방향. (A[i],B[i],B[j]) 순서가 cross → 바깥?  i→j 반시계(+z에서 볼 때)
        m.tri(A[j],B[j],B[i],mat,[(u1,0),(u1,v1),(u0,v1)]); m.tri(A[j],B[i],A[i],mat,[(u1,0),(u0,v1),(u0,0)])
    if cap0 and r0>1e-4:
        c=np.zeros(3)
        for i in range(seg):
            j=(i+1)%seg; m.tri(c,A[i],A[j],capmat,tile=tile)
    if cap1 and r1>1e-4:
        c=np.array([0,0,L])
        for i in range(seg):
            j=(i+1)%seg; m.tri(c,B[j],B[i],capmat,tile=tile)
    m.xform(R,p0); return m

def sphere(c,r,mat,lat=6,lon=10,tile=0.4,sy=1.0):
    m=Mesh()
    def P(i,j):
        th=math.pi*i/lat; ph=2*math.pi*j/lon
        return np.array([r*math.sin(th)*math.cos(ph), r*math.cos(th)*sy, r*math.sin(th)*math.sin(ph)])
    for i in range(lat):
        for j in range(lon):
            a,b,cc,d=P(i,j),P(i+1,j),P(i+1,j+1),P(i,j+1)
            uv=[(j/lon*4,i/lat*2),((j)/lon*4,(i+1)/lat*2),((j+1)/lon*4,(i+1)/lat*2),((j+1)/lon*4,i/lat*2)]
            if i>0: m.tri(a,d,cc,mat,[uv[0],uv[3],uv[2]])
            if i<lat-1: m.tri(a,cc,b,mat,[uv[0],uv[2],uv[1]])
    return m.xform(None,c)

def torus(c,axis,R,r,mat,seg=12,sseg=6,tile=0.4):
    m=Mesh(); Rm=look(axis)
    def P(i,j):
        a=2*math.pi*i/seg; b=2*math.pi*j/sseg
        return np.array([(R+r*math.cos(b))*math.cos(a),(R+r*math.cos(b))*math.sin(a),r*math.sin(b)])
    for i in range(seg):
        for j in range(sseg):
            a,b,cc,d=P(i,j),P(i+1,j),P(i+1,j+1),P(i,j+1)
            m.tri(a,b,cc,mat,tile=tile); m.tri(a,cc,d,mat,tile=tile)
    return m.xform(Rm,c)

def tube_path(pts,r,mat,seg=8,tile=0.4,cap=True):
    """점들을 따라가는 관 (바나나 등)"""
    m=Mesh(); pts=[np.array(p,float) for p in pts]; rings=[]
    for k,p in enumerate(pts):
        t=(pts[min(k+1,len(pts)-1)]-pts[max(k-1,0)]); t/=np.linalg.norm(t)
        R=look(t); rr=r[k] if hasattr(r,'__len__') else r
        rings.append([p+R@np.array([rr*math.cos(2*math.pi*i/seg),rr*math.sin(2*math.pi*i/seg),0]) for i in range(seg)])
    for k in range(len(pts)-1):
        A,B=rings[k],rings[k+1]
        for i in range(seg):
            j=(i+1)%seg
            m.tri(A[j],B[j],B[i],mat,tile=tile); m.tri(A[j],B[i],A[i],mat,tile=tile)
    if cap:
        for k,sgn in [(0,1),(len(pts)-1,-1)]:
            cc=pts[k]; A=rings[k]
            for i in range(seg):
                j=(i+1)%seg
                if sgn>0: m.tri(cc,A[i],A[j],mat,tile=tile)
                else: m.tri(cc,A[j],A[i],mat,tile=tile)
    return m
