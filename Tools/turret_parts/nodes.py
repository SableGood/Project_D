# 노드별 강화 부품 (프리팹 루트 좌표: 머리 회전 0, 머리 원점 (0,0.95,0), +z 앞)
import numpy as np, math
from kit import *

def body(rgb): return tuple(min(1,v/255/0.8) for v in rgb)
BODY={'TR010':body((65,107,97)),'TR020':body((94,104,129)),'TR030':body((120,133,123)),'TR040':body((125,120,77)),'TR050':body((164,163,164))}
GUN=(0.30,0.32,0.36); STEEL=(0.58,0.61,0.66); BRASS=(0.88,0.66,0.28); RED=(0.85,0.22,0.2); DRED=(0.55,0.14,0.13)
ORANGE=(1.0,0.56,0.16); CYAN=(0.45,0.92,1.0); GREEN=(0.45,1.0,0.55); YELLOW=(1.0,0.86,0.2); PINK=(1.0,0.56,0.78)
BROWN=(0.56,0.36,0.2); WHITE=(0.95,0.95,0.92); BLUE=(0.3,0.5,1.0); PURPLE=(0.7,0.4,1.0); BLACK=(0.12,0.12,0.14)

def plate(c): return M('plate',c)
def plain(c): return M('plain',c)
def ribs(c=GUN): return M('ribs',c)
def vent(c): return M('vent',c)
def glow(c): return M('white',c,unlit=True)
HAZ=M('hazard')

# ---------- 공통 조각 ----------
def barrel(x,y,z0,z1,r,mat=None,seg=8):
    return cyl((x,y,z0),(x,y,z1),r,r,seg,mat or ribs(),capmat=plain(BLACK))
def muzzle_ring(x,y,z,r,l=0.06,mat=None):
    return cyl((x,y,z-l/2),(x,y,z+l/2),r,r,8,mat or plain(STEEL))
def rotary(cx,cy,z0,z1,R,r,n,ringz,mat=None,ringmat=None):
    """다연장 회전 포신 (축 = z)"""
    m=Mesh()
    for i in range(n):
        a=2*math.pi*i/n
        m.add(cyl((cx+R*math.cos(a),cy+R*math.sin(a),z0),(cx+R*math.cos(a),cy+R*math.sin(a),z1),r,r,6,mat or plain(GUN),capmat=plain(BLACK)))
    for z in ringz: m.add(cyl((cx,cy,z-0.03),(cx,cy,z+0.03),R+r*1.6,R+r*1.6,10,ringmat or plain(STEEL)))
    m.add(cyl((cx,cy,z0),(cx,cy,z1-0.05),R*0.45,R*0.45,6,plain(BLACK)))
    return m
def ammo_box(c,size,body,stripe=True):
    m=box(c,size,plate(body))
    if stripe: m.add(box((c[0],c[1]+size[1]/2+0.005,c[2]),(size[0]*0.9,0.02,size[2]*0.35),HAZ))
    return m
def scope(x,y,z0,z1,r,lens=CYAN):
    m=cyl((x,y,z0),(x,y,z1),r,r,8,plate(GUN))
    m.add(cyl((x,y,z1),(x,y,z1+0.03),r*1.15,r*1.15,8,plain(BLACK)))
    m.add(cyl((x,y,z1+0.02),(x,y,z1+0.035),r*0.8,r*0.8,8,glow(lens),cap0=False))
    for zz in (z0+0.06,z1-0.08): m.add(box((x,y-r-0.05,zz),(0.05,0.1,0.05),plain(GUN)))
    return m
def antenna(x,y,z,h,tip=RED):
    m=cyl((x,y,z),(x,y+h,z),0.025,0.018,6,plain(STEEL))
    m.add(sphere((x,y+h+0.03,z),0.05,glow(tip),lat=4,lon=6))
    return m
def dish(c,r,facing,mat=None):
    m=cyl(c,np.array(c)+np.array(facing)*r*0.35,r*0.25,r,10,mat or plate(STEEL),cap0=True,cap1=True,capmat=plain((0.85,0.87,0.9)))
    m.add(cyl(np.array(c)+np.array(facing)*r*0.3,np.array(c)+np.array(facing)*r*0.7,0.02,0.02,4,plain(GUN)))
    return m
def tank(p0,p1,r,col,band=None):
    m=cyl(p0,p1,r,r,10,plate(col),capmat=plate(col))
    p0,p1=np.array(p0),np.array(p1)
    for k in (0.2,0.8):
        q=p0+(p1-p0)*k; d=(p1-p0)/np.linalg.norm(p1-p0)*0.025
        m.add(cyl(q-d,q+d,r*1.06,r*1.06,10,plain(band or GUN)))
    return m
def coil(c,axis,R,r,n,col=CYAN,glowing=True,spacing=0.08):
    m=Mesh(); a=np.array(axis,float); a/=np.linalg.norm(a)
    for i in range(n):
        m.add(torus(np.array(c)+a*(i-(n-1)/2)*spacing,a,R,r,glow(col) if glowing else plain(col),seg=12,sseg=5))
    return m
def star(c,r,thick,col,facing=(0,0,-1)):
    """오각 별 (앞면이 facing)"""
    m=Mesh(); pts=[]
    for i in range(10):
        a=math.pi/2+i*math.pi/5; rr=r if i%2==0 else r*0.45
        pts.append(np.array([rr*math.cos(a),rr*math.sin(a),0]))
    F=np.array([0,0,-thick/2]); B=np.array([0,0,thick/2]); mat=plain(col)
    for i in range(10):
        j=(i+1)%10
        m.tri(F,pts[j]+F,pts[i]+F,mat); m.tri(B,pts[i]+B,pts[j]+B,mat)
        m.quad(pts[i]+F,pts[j]+F,pts[j]+B,pts[i]+B,mat)
    R=look(facing); R=R@np.diag([1,1,1]); return m.xform(R@np.diag([-1,1,1]) if False else R,c)
def hat(c,r,col=BROWN):
    """카우보이 모자: 챙(양옆이 살짝 올라감) + 움푹한 크라운 + 띠"""
    m=Mesh(); seg=16; mat=plate(col); band=plain(BLACK)
    rim=[]; inner=[]
    for i in range(seg):
        a=2*math.pi*i/seg; up=0.06*abs(math.cos(a))**2   # 좌우(±x)가 올라감
        rim.append(np.array([c[0]+r*1.55*math.cos(a),c[1]+up,c[2]+r*1.25*math.sin(a)]))
        inner.append(np.array([c[0]+r*0.75*math.cos(a),c[1],c[2]+r*0.62*math.sin(a)]))
    for i in range(seg):
        j=(i+1)%seg
        m.quad(inner[i],inner[j],rim[j],rim[i],mat,tile=0.3)                 # 윗면
        d=np.array([0,-0.03,0]); m.quad(rim[i],rim[j],inner[j]+d,inner[i]+d,mat,tile=0.3)   # 아랫면
    m.add(cyl((c[0],c[1]-0.02,c[2]),(c[0],c[1]+0.07,c[2]),r*0.78,r*0.78,seg,band,cap0=False,cap1=False))
    m.add(cyl((c[0],c[1]+0.07,c[2]),(c[0],c[1]+0.3,c[2]),r*0.78,r*0.62,seg,mat,cap0=False,capmat=plate(tuple(v*0.85 for v in col))))
    return m
def banana(p0,p1,bend,r,col=YELLOW):
    p0,p1=np.array(p0,float),np.array(p1,float); mid=(p0+p1)/2+np.array(bend)
    pts=[]; 
    for k in range(7):
        t=k/6; pts.append((1-t)**2*p0+2*(1-t)*t*mid+t*t*p1)
    rr=[r*0.35,r*0.8,r,r,r,r*0.8,r*0.4]
    m=tube_path(pts,rr,plain(col),seg=6)
    m.add(cyl(pts[-1],pts[-1]+(pts[-1]-pts[-2])*0.6,r*0.35,r*0.2,5,plain(BROWN)))
    return m

# ================= 노드 =================
N={}
def node(code,turret,**kw): kw['turret']=turret; N[code]=kw

# ---------- 소총 TR010 (포신 축 y 0.785, 앞 z 0.72~1.53) ----------
B10=BODY['TR010']; Y10=0.785
def smg():
    m=Mesh()
    for x in (-0.15,0.15):
        m.add(box((x,Y10,0.95),(0.2,0.24,0.46),plate(B10)))
        m.add(barrel(x,Y10+0.02,1.15,1.46,0.06))
        m.add(muzzle_ring(x,Y10+0.02,1.46,0.08,l=0.08))
        m.add(box((x,Y10-0.2,1.0),(0.11,0.22,0.14),plate(GUN)))            # 탄창
    m.add(box((0,Y10+0.15,0.9),(0.44,0.06,0.3),HAZ))
    return m
node('TR011','TR010',hide=['Gun_OutBarrel','Gun_InnerBarrel'],head=smg(),muzzle=[(0.15,Y10+0.02,1.5)])
def minigun(R,r,n,z1,rings):
    m=box((0,Y10,0.88),(0.42,0.34,0.36),plate(B10))
    m.add(box((0,Y10+0.18,0.88),(0.3,0.03,0.26),HAZ))
    return m, rotary(0,Y10,0.98,z1,R,r,n,rings)
mb,mr=minigun(0.09,0.035,6,1.55,[1.12,1.5])
mb.add(ammo_box((-0.78,0.86,0.15),(0.26,0.32,0.4),B10))
mb.add(tube_path([(-0.65,0.95,0.2),(-0.45,1.0,0.45),(-0.22,0.92,0.75)],0.05,plain(BRASS),seg=6))
node('TR0111','TR010',hide=['Gun_OutBarrel','Gun_InnerBarrel'],head=mb,spin=[dict(mesh=mr,pivot=(0,Y10,1.2),axis=(0,0,1),speed=720)],muzzle=[(0,Y10,1.58)])
mb,mr=minigun(0.13,0.045,8,1.78,[1.1,1.45,1.72])
mb.add(box((0,Y10,0.88),(0.5,0.4,0.42),plate(B10)))
for sx in (-1,1):
    mb.add(cyl((sx*0.78,0.9,0.05),(sx*0.78,0.9,0.45),0.24,0.24,12,plate(B10),capmat=plate(GUN)))   # 큰 탄약 드럼
    mb.add(torus((sx*0.78,0.9,0.25),(0,0,1),0.24,0.03,plain(ORANGE),seg=12,sseg=4))
mb.add(box((0.34,Y10+0.28,0.82),(0.12,0.22,0.16),plate(GUN),R=rotm((0,0,1),-25)))               # 탄피 배출구
mb.add(box((0,Y10+0.24,0.88),(0.4,0.03,0.3),HAZ))
node('TR0111X','TR010',hide=['Gun_OutBarrel','Gun_InnerBarrel'],head=mb,spin=[dict(mesh=mr,pivot=(0,Y10,1.4),axis=(0,0,1),speed=900)],muzzle=[(0,Y10,1.82)])
def shotgun(big):
    m=Mesh(); w=0.34 if big else 0.28
    m.add(box((0,Y10,0.95),(w,0.24,0.5),plate(B10)))
    m.add(cyl((0,Y10,1.18),(0,Y10,1.5 if big else 1.42),0.11,0.24 if big else 0.2,10,plate(GUN),cap1=False))
    m.add(cyl((0,Y10,1.2),(0,Y10,1.49 if big else 1.41),0.09,0.21 if big else 0.17,10,plain(BLACK),cap0=False,cap1=False))
    m.add(box((0.3 if big else 0.26,Y10+0.02,0.88),(0.08,0.2,0.4),plate(GUN)))
    for i in range(5):                                                       # 옆 탄띠 (빨간 산탄)
        m.add(cyl((0.35 if big else 0.31,Y10-0.07,0.73+i*0.075),(0.35 if big else 0.31,Y10+0.09,0.73+i*0.075),0.032,0.032,6,plain(RED),capmat=plain(BRASS)))
    return m
node('TR0112','TR010',hide=['Gun_InnerBarrel','Gun_OutBarrel'],head=shotgun(False),muzzle=[(0,Y10,1.4)])
m=shotgun(True)
for sx in (-1,1):                                                            # 방패
    m.add(box((sx*0.46,0.86,0.86),(0.52,0.5,0.06),plate(STEEL),R=rotm((0,1,0),sx*12),front_mat=HAZ))
m.add(box((0,1.12,0.84),(0.4,0.12,0.06),plate(STEEL),front_mat=HAZ))
node('TR0112X','TR010',hide=['Gun_InnerBarrel','Gun_OutBarrel'],head=m,muzzle=[(0,Y10,1.47)])
def precise(): 
    m=barrel(0,Y10,1.0,1.82,0.065)
    m.add(box((0,Y10,1.84),(0.2,0.11,0.14),plate(GUN)))
    for x in (-0.1,0.1): m.add(box((x,Y10,1.84),(0.015,0.07,0.09),plain(BLACK)))
    m.add(scope(0.2,1.25,-0.1,0.55,0.085))
    return m
node('TR012','TR010',hide=['Gun_InnerBarrel'],head=precise(),muzzle=[(0,Y10,1.9)])
def rail(glowing):
    m=Mesh()
    for x in (-0.085,0.085): m.add(box((x,Y10,1.35),(0.05,0.17,1.2),plate(GUN)))
    for z in (0.85,1.2,1.55,1.9): m.add(box((0,Y10-0.095,z),(0.22,0.03,0.06),plain(STEEL)))
    m.add(box((0,Y10,1.35),(0.03,0.05,1.12),glow(CYAN)))
    if glowing:
        for z in (1.0,1.35,1.7): m.add(torus((0,Y10,z),(0,0,1),0.16,0.035,glow(CYAN),seg=12,sseg=4))
        m.add(box((0,1.0,-0.62),(0.5,0.3,0.24),plate(B10),front_mat=None))
        for x in (-0.15,0,0.15): m.add(box((x,1.0,-0.745),(0.07,0.2,0.02),glow(CYAN)))
    return m
node('TR0121','TR010',hide=['Gun_InnerBarrel','Gun_OutBarrel'],head=rail(False),muzzle=[(0,Y10,1.95)])
m=rail(True); m.add(scope(0.2,1.22,0.0,0.45,0.06))
node('TR0121X','TR010',hide=['Gun_InnerBarrel','Gun_OutBarrel'],head=m,muzzle=[(0,Y10,1.95)])
def marker():
    m=precise()
    m.add(box((0,Y10-0.13,1.3),(0.09,0.08,0.22),plate(GUN)))
    m.add(cyl((0,Y10-0.13,1.41),(0,Y10-0.13,1.43),0.03,0.03,6,glow(RED),cap0=False))
    return m
node('TR0122','TR010',hide=['Gun_InnerBarrel'],head=marker(),muzzle=[(0,Y10,1.9)])
m=marker(); m.add(hat((0,1.14,-0.05),0.32)); m.add(star((0,0.9,0.735),0.09,0.02,YELLOW,facing=(0,0,1)))
node('TR0122X','TR010',hide=['Gun_InnerBarrel'],head=m,muzzle=[(0,Y10,1.9)])

# ---------- 중화기 TR020 (포신 x ±0.62, y 1.03, z 0.15~1.11) ----------
B20=BODY['TR020']; YB=1.03; XB=0.62
def shrouds():
    m=Mesh()
    for sx in (-1,1):
        m.add(cyl((sx*XB,YB,0.25),(sx*XB,YB,1.0),0.1,0.1,8,vent(GUN)))
        m.add(cyl((sx*XB,YB,1.0),(sx*XB,YB,1.08),0.075,0.075,8,plain(STEEL)))
        m.add(box((sx*0.78,1.06,-0.02),(0.24,0.06,0.3),HAZ))
        m.add(tube_path([(sx*0.78,1.0,0.0),(sx*0.7,1.12,0.05),(sx*0.64,1.12,-0.15)],0.035,plain(BRASS),seg=5))
    return m
node('TR021','TR020',head=shrouds())
def gatlings(extra):
    spins=[]
    for sx in (-1,1):
        spins.append(dict(mesh=rotary(sx*XB,YB,0.2,1.18,0.075,0.03,6,[0.4,0.95,1.13]),pivot=(sx*XB,YB,0.7),axis=(0,0,1),speed=900))
    m=Mesh()
    if extra:
        m.add(box((0,1.3,-0.05),(0.5,0.14,0.5),plate(B20)))
        for sx in (-1,1):
            spins.append(dict(mesh=rotary(sx*0.22,1.45,-0.1,0.95,0.06,0.025,6,[0.2,0.9]),pivot=(sx*0.22,1.45,0.4),axis=(0,0,1),speed=900))
            m.add(box((sx*0.22,1.45,-0.12),(0.2,0.2,0.3),plate(B20)))
        for sx in (-1,1): m.add(box((sx*0.98,0.9,0.1),(0.06,0.42,0.7),plate(STEEL),front_mat=None))
        m.add(box((0,1.38,0.12),(0.46,0.02,0.2),HAZ))
    return m,spins
m,sp=gatlings(False)
node('TR0211','TR020',hide=['Gun_Barrel_L','Gun_Barrel_R'],head=m,spin=sp,muzzle=[(-XB,YB,1.2),(XB,YB,1.2)])
m,sp=gatlings(True)
node('TR0211X','TR020',hide=['Gun_Barrel_L','Gun_Barrel_R'],head=m,spin=sp,muzzle=[(-XB,YB,1.2),(XB,YB,1.2)])
def fuel(big):
    m=shrouds() if not big else Mesh()
    xs=(-0.28,0.28) if not big else (-0.36,0,0.36)
    for x in xs: m.add(tank((x,1.05,-0.62),(x,1.05+0.0,-0.62+0.001) if False else (x,1.42,-0.62),0.13 if not big else 0.15,RED,band=GUN))
    for sx in (-1,1): m.add(tube_path([(sx*0.28,1.2,-0.5),(sx*0.5,1.2,-0.3),(sx*XB,1.12,-0.1)],0.03,plain(GUN),seg=5))
    return m
m=fuel(False)
for sx in (-1,1): m.add(sphere((sx*XB,YB,1.16),0.04,glow(ORANGE),lat=3,lon=6))
node('TR0212','TR020',head=m)
m=fuel(True)
for sx in (-1,1):
    m.add(cyl((sx*XB,YB,0.2),(sx*XB,YB,0.85),0.065,0.065,8,plate(GUN)))
    m.add(cyl((sx*XB,YB,0.85),(sx*XB,YB,1.08),0.07,0.13,8,plate(GUN),cap1=False))
    m.add(cyl((sx*XB,YB,0.87),(sx*XB,YB,1.07),0.05,0.11,8,plain(BLACK),cap0=False,cap1=False))
    m.add(sphere((sx*XB,YB-0.08,1.06),0.035,glow(ORANGE),lat=3,lon=6))
m.add(box((0,1.62,-0.62),(0.9,0.04,0.12),HAZ))
node('TR0212X','TR020',hide=['Gun_Barrel_L','Gun_Barrel_R'],head=m,muzzle=[(-XB,YB,1.1),(XB,YB,1.1)])
# 2B 유탄: TR022 발사기 몸체를 그대로 가져옴 (원래 텍스처) + 앞면 발사구
def launcher_front(extra=None):
    m=Mesh()
    for sx in (-1,1):
        for (dx,dy) in ((-0.09,0.1),(0.09,0.1),(-0.09,-0.12),(0.09,-0.12)):
            m.add(cyl((sx*0.7+dx,0.95+dy,0.5),(sx*0.7+dx,0.95+dy,0.56),0.065,0.065,8,plain(GUN),cap1=False))
            m.add(cyl((sx*0.7+dx,0.95+dy,0.51),(sx*0.7+dx,0.95+dy,0.565),0.045,0.045,8,plain(BLACK),cap0=False))
    return m
COPY22=[dict(src='TR022',part='Launcher_L',matFrom='Gun_Body_L'),dict(src='TR022',part='Launcher_R',matFrom='Gun_Body_L')]
HIDE20=['Gun_Barrel_L','Gun_Barrel_R','Gun_Body_L','Gun_Body_R','Gun_Ammo_L','Gun_Ammo_R']
node('TR022','TR020',hide=HIDE20,copy=COPY22,head=launcher_front(),muzzle=[(-0.7,0.95,0.6),(0.7,0.95,0.6)])
m=launcher_front()
for sx in (-1,1):
    m.add(cyl((sx*0.92,1.38,-0.2),(sx*0.48,1.38,-0.2),0.17,0.17,12,plate(B20),capmat=plate(GUN)))
    m.add(torus((sx*0.7,1.38,-0.2),(1,0,0),0.17,0.025,plain(ORANGE),seg=12,sseg=4))
node('TR0221','TR020',hide=HIDE20,copy=COPY22,head=m,muzzle=[(-0.7,0.95,0.6),(0.7,0.95,0.6)])
m=launcher_front()
cols=[RED,YELLOW,BLUE,GREEN,PURPLE,ORANGE]
for sx in (-1,1):
    for i in range(3):
        for j in range(2):
            x=sx*0.7+(i-1)*0.11; z=-0.25+j*0.14; c=cols[(i+j*3+(sx>0))%6]
            p0=np.array([x,1.25,z]); d=np.array([sx*0.15,1,0.25]); d/=np.linalg.norm(d)
            m.add(cyl(p0,p0+d*0.34,0.045,0.045,6,plain(c),capmat=plain(WHITE)))
            m.add(cyl(p0+d*0.34,p0+d*0.44,0.045,0.0,6,plain(WHITE)))
node('TR0221X','TR020',hide=HIDE20,copy=COPY22,head=m,muzzle=[(-0.7,0.95,0.6),(0.7,0.95,0.6)])
m=launcher_front()
for sx in (-1,1):
    for z in (-0.25,0.15): m.add(tank((sx*0.95,0.72,z),(sx*0.95,1.12,z),0.09,(0.35,0.85,0.35),band=GUN))
    for (dx,dy) in ((-0.09,0.1),(0.09,0.1),(-0.09,-0.12),(0.09,-0.12)): m.add(cyl((sx*0.7+dx,0.95+dy,0.565),(sx*0.7+dx,0.95+dy,0.57),0.04,0.04,8,glow(GREEN),cap0=False))
node('TR0222','TR020',hide=HIDE20,copy=COPY22,head=m,muzzle=[(-0.7,0.95,0.6),(0.7,0.95,0.6)])
m=launcher_front()
m.add(sphere((0,1.55,-0.15),0.36,plate(PINK),lat=6,lon=12))
m.add(sphere((0.18,1.72,0.05),0.12,plain(WHITE),lat=4,lon=6))
m.add(cyl((0,1.2,-0.15),(0,1.3,-0.15),0.12,0.14,10,plate(GUN)))
for sx in (-1,1):
    m.add(tube_path([(sx*0.2,1.45,0.1),(sx*0.45,1.4,0.3),(sx*0.7,1.25,0.45)],0.045,plain(PINK),seg=6))
    for (dx,dy) in ((-0.09,0.1),(0.09,0.1),(-0.09,-0.12),(0.09,-0.12)): m.add(cyl((sx*0.7+dx,0.95+dy,0.565),(sx*0.7+dx,0.95+dy,0.57),0.04,0.04,8,glow(PINK),cap0=False))
node('TR0222X','TR020',hide=HIDE20,copy=COPY22,head=m,muzzle=[(-0.7,0.95,0.6),(0.7,0.95,0.6)])

# ---------- 저격 TR030 (포신 Cube: y 0.91, z 0.63~1.83) ----------
B30=BODY['TR030']; Y30=0.91
def mortar_tube(x,base_z,L,r,col=None):
    d=np.array([0,0.78,0.62]); d/=np.linalg.norm(d); p0=np.array([x,1.0,base_z])
    m=cyl(p0,p0+d*L,r,r,10,plate(col or B30),capmat=plain(BLACK))
    m.add(cyl(p0+d*(L-0.02),p0+d*(L+0.04),r*1.18,r*1.18,10,plain(GUN)))
    m.add(cyl(p0+d*(L+0.035),p0+d*(L+0.04),r*0.8,r*0.8,10,plain(BLACK),cap0=False))
    m.add(box((x,1.0,base_z),(r*2.6,0.12,r*2.6),plate(GUN)))
    return m, p0+d*(L+0.04)
m,tip=mortar_tube(0,0.35,0.9,0.15)
m.add(box((0,0.95,0.72),(0.5,0.08,0.2),HAZ))
node('TR031','TR030',hide=['Cube'],head=m,muzzle=[tuple(tip)])
m=Mesh(); tips=[]
for x in (-0.3,0,0.3):
    t,tp=mortar_tube(x,0.32,0.72,0.11); m.add(t); tips.append(tp)
m.add(box((0,0.98,0.32),(0.86,0.1,0.32),plate(GUN)))
node('TR0311','TR030',hide=['Cube'],head=m,muzzle=[tuple(tips[1])])
m=Mesh()
for x in (-0.3,0,0.3):
    t,tp=mortar_tube(x,0.32,0.72,0.11); m.add(t)
m.add(box((0,0.98,0.32),(0.86,0.1,0.32),plate(GUN)))
spinD=dish((0,1.55,-0.45),0.34,(0,0.55,-0.83))
m.add(cyl((0,1.1,-0.45),(0,1.5,-0.45),0.05,0.05,6,plain(GUN)))
m.add(antenna(0.42,1.15,-0.55,0.55)); m.add(antenna(-0.42,1.15,-0.55,0.4,tip=YELLOW))
node('TR0311X','TR030',hide=['Cube'],head=m,spin=[dict(mesh=spinD,pivot=(0,1.55,-0.45),axis=(0,1,0),speed=60)],muzzle=[tuple(tips[1])])
m,tip=mortar_tube(0,0.35,0.9,0.15)
for sx in (-1,1):
    for i in range(3): m.add(tank((sx*0.72,0.72,-0.35+i*0.22),(sx*0.72,1.08,-0.35+i*0.22),0.07,(0.62,0.62,0.6),band=GUN))
node('TR0312','TR030',hide=['Cube'],head=m,muzzle=[tuple(tip)])
m,tip=mortar_tube(0,0.35,0.9,0.15,col=YELLOW)
for i,(x,z) in enumerate([(-0.25,-0.5),(0,-0.55),(0.25,-0.5)]):
    m.add(banana((x-0.05,1.25,z+0.1),(x+0.05,1.25,z-0.1)if False else (x,1.25,z-0.25),(0,0.18,0.08),0.075))
m.add(cyl((0,1.22,-0.62),(0,1.3,-0.62),0.05,0.05,5,plain(BROWN)))
m.add(box((0,1.17,-0.58),(0.7,0.06,0.38),plate(BROWN)))
node('TR0312X','TR030',hide=['Cube'],head=m,muzzle=[tuple(tip)])
def amr(extra=None):
    m=cyl((0,Y30,0.6),(0,Y30,1.78),0.085,0.085,8,ribs(),capmat=plain(BLACK))
    m.add(box((0,Y30,1.82),(0.26,0.13,0.18),plate(GUN)))
    for x in (-0.135,0.135): m.add(box((x,Y30,1.82),(0.02,0.08,0.12),plain(BLACK)))
    m.add(box((0,Y30-0.02,0.66),(0.28,0.3,0.18),plate(B30)))
    for sx in (-1,1): m.add(cyl((0,Y30-0.05,1.45),(sx*0.22,0.62,1.62),0.025,0.025,5,plain(GUN)))
    m.add(box((0.5,0.95,0.15),(0.18,0.26,0.36),plate(GUN)))
    m.add(box((0.5,1.085,0.15),(0.19,0.02,0.2),HAZ))
    return m
node('TR032','TR030',hide=['Cube'],head=amr(),muzzle=[(0,Y30,1.92)])
m=amr(); m.add(scope(0,1.3,-0.15,0.42,0.075,lens=RED))
node('TR0321','TR030',hide=['Cube'],head=m,muzzle=[(0,Y30,1.92)])
m=amr(); m.add(scope(0,1.3,-0.15,0.42,0.075,lens=RED))
for sx in (-1,1):
    m.add(box((sx*0.68,0.86,0.0),(0.36,0.36,0.04),plain(BLACK),R=rotm((0,1,0),sx*90),front_mat=M('skull')))
m.add(box((0,1.19,0.0),(0.9,0.02,0.1),plain(RED)))
node('TR0321X','TR030',hide=['Cube'],head=m,muzzle=[(0,Y30,1.92)])
m=amr(); m.add(cyl((0,Y30,1.9),(0,Y30,2.0),0.11,0.11,8,vent(GUN)))
node('TR0322','TR030',hide=['Cube'],head=m,muzzle=[(0,Y30,2.0)])
m=amr()
for k in range(3): m.add(cyl((0,Y30,1.9+k*0.07),(0,Y30,1.95+k*0.07),0.12-k*0.012,0.12-k*0.012,8,vent(GUN if k!=1 else STEEL)))
for i in range(3): m.add(cyl((0.5,0.75+i*0.0,-0.3+i*0.15),(0.5,1.05,-0.3+i*0.15),0.04,0.03,6,plain(BRASS),capmat=plain(BRASS)))
node('TR0322X','TR030',hide=['Cube'],head=m,muzzle=[(0,Y30,2.08)])

# ---------- 충격파 TR040 (머리 x±0.52 y0.6~1.13 z±0.64, 계속 회전) ----------
B40=BODY['TR040']
def coils(n=2,col=(0.85,0.5,0.25)):
    m=Mesh()
    for i in range(n): m.add(torus((0,0.78+i*0.2,0),(0,1,0),0.74,0.045,plain(col),seg=16,sseg=5))
    for a in range(4):
        x=0.74*math.cos(a*math.pi/2+math.pi/4); z=0.74*math.sin(a*math.pi/2+math.pi/4)
        m.add(box((x*0.86,0.88,z*0.86),(0.06,0.34,0.06),plain(GUN)))
    return m
node('TR041','TR040',head=coils())
def clockface(c,r,facing,glowing=False):
    m=cyl(c,np.array(c)+np.array(facing)*0.04,r,r,12,plate((0.55,0.4,0.2)),cap1=False)
    m.add(box(np.array(c)+np.array(facing)*0.045,(r*1.6,r*1.6,0.01),plain(WHITE),R=look(facing),front_mat=M('clock',(1,1,1),unlit=glowing)))
    return m
m=coils()
m.add(cyl((0,1.13,0),(0,1.2,0),0.42,0.42,12,plate((0.55,0.4,0.2))))
m.add(box((0,1.205,0),(0.62,0.01,0.62),plain(WHITE),R=look((0,1,0),(0,0,1)),front_mat=M('clock')))
node('TR0411','TR040',head=m)
m=coils(3,col=CYAN)
m.add(box((0,1.6,0),(0.46,0.9,0.46),plate(B40)))
for f in [(0,0,1),(0,0,-1),(1,0,0),(-1,0,0)]:
    m.add(clockface(np.array([0,1.75,0])+np.array(f)*0.235,0.19,f,glowing=True))
m.add(cyl((0,2.05,0),(0,2.4,0),0.36,0.0,4,plate((0.55,0.4,0.2)),rot0=math.pi/4))
m.add(sphere((0,2.43,0),0.05,glow(YELLOW),lat=3,lon=6))
node('TR0411X','TR040',root=m)   # 탑은 회전하지 않게 루트에
def rods(n=3,tall=0.5,col=CYAN):
    m=Mesh()
    for i in range(n):
        a=2*math.pi*i/n; x=0.28*math.cos(a); z=0.28*math.sin(a)
        m.add(cyl((x,1.1,z),(x,1.1+tall,z),0.035,0.02,6,plain(STEEL)))
        m.add(sphere((x,1.12+tall,z),0.06,glow(col),lat=3,lon=6))
    return m
m=coils(); m.add(rods())
node('TR0412','TR040',head=m)
m=coils(2,col=CYAN)
for i,(r,y) in enumerate([(0.32,1.15),(0.26,1.3),(0.2,1.45)]): m.add(cyl((0,y,0),(0,y+0.1,0),r,r,12,plate(GUN if i%2==0 else (0.85,0.5,0.25))))
m.add(cyl((0,1.55,0),(0,1.95,0),0.07,0.07,8,plain((0.85,0.5,0.25))))
m.add(torus((0,2.02,0),(0,1,0),0.26,0.09,glow(CYAN),seg=14,sseg=6))
m.add(sphere((0,2.02,0),0.1,glow((0.8,0.97,1.0)),lat=4,lon=6))
node('TR0412X','TR040',head=m)
def burners(col=ORANGE):
    m=Mesh()
    for a in range(4):
        ang=a*math.pi/2+math.pi/4; d=np.array([math.cos(ang),0,math.sin(ang)])
        p0=np.array([0,0.95,0])+d*0.5; p1=p0+d*0.28+np.array([0,-0.12,0])
        m.add(cyl(p0,p1+d*0.06,0.1,0.16,8,plate(GUN),cap1=False))
        m.add(cyl(p1,p1+d*0.05,0.13,0.13,8,glow(col),cap1=True,cap0=False))
    return m
node('TR042','TR040',head=burners())
m=burners()
m.add(cyl((0,1.13,0),(0,1.3,0),0.46,0.36,12,plate((0.35,0.33,0.32)),capmat=plate((0.35,0.33,0.32))))
m.add(torus((0,1.2,0),(0,1,0),0.43,0.03,glow(ORANGE),seg=16,sseg=4))
m.add(cyl((0,1.3,0),(0,1.4,0),0.1,0.1,8,plain(GUN)))
node('TR0421','TR040',head=m)
m=burners()
m.add(cyl((0,1.14,0),(0,1.2,0),0.62,0.62,14,plate((0.25,0.25,0.27))))
for x in np.linspace(-0.5,0.5,6): m.add(box((x,1.215,0),(0.03,0.02,1.05),plain(GUN)))
for i,(x,z) in enumerate([(-0.25,-0.2),(0.05,-0.18),(-0.1,0.18),(0.25,0.15)]):
    m.add(cyl((x-0.16,1.27,z),(x+0.16,1.27,z),0.055,0.055,6,plain((0.75,0.32,0.2)),capmat=plain((0.6,0.25,0.15))))
for i in range(3): m.add(sphere((-0.1+i*0.12,1.55+i*0.18,0.1-i*0.05),0.1+i*0.03,M('white',(0.75,0.75,0.75),unlit=True,alpha=0.55),lat=3,lon=6))
node('TR0421X','TR040',head=m)
def acid(big=False):
    m=burners(col=GREEN)
    for sx in ((-1,1) if not big else (-1,1)):
        m.add(tank((sx*0.3,1.12,0),(sx*0.3,1.12+0.4,0),0.15,(0.3,0.6,0.3),band=GUN))
        m.add(box((sx*0.3,1.32,0.15),(0.08,0.22,0.02),glow(GREEN)))
    return m
node('TR0422','TR040',head=acid())
m=burners(col=GREEN)
m.add(cyl((0,1.12,0),(0,1.42,0),0.38,0.5,14,plate((0.22,0.22,0.24)),cap1=False))
m.add(cyl((0,1.35,0),(0,1.37,0),0.47,0.47,14,glow(GREEN),cap0=False))
for (x,z,r) in [(-0.15,0.1,0.09),(0.18,-0.12,0.07),(0.05,0.22,0.06)]: m.add(sphere((x,1.42,z),r,glow((0.7,1.0,0.6)),lat=3,lon=6))
m.add(torus((0,1.42,0),(0,1,0),0.5,0.04,plain(GUN),seg=16,sseg=4))
node('TR0422X','TR040',head=m)

# ---------- 수리 TR050 (회전 머리) ----------
B50=BODY['TR050']
def dome(col,big=False):
    m=sphere((0,1.12,0),0.42 if not big else 0.5,plate(col),lat=6,lon=12,sy=0.7)
    m.add(torus((0,1.13,0),(0,1,0),0.43 if not big else 0.51,0.04,plain(GUN),seg=16,sseg=4))
    return m
m=dome((0.35,0.8,0.45))
node('TR051','TR050',head=m)
m=dome((0.35,0.8,0.45))
m.add(box((0,1.5,0),(0.5,0.32,0.34),plate(WHITE)))
for f in [(0,0,1),(0,0,-1),(1,0,0),(-1,0,0)]:
    sz=(0.5,0.32) if f[0]==0 else (0.34,0.32)
    m.add(box(np.array([0,1.5,0])+np.array(f)*((0.171) if f[0]==0 else 0.251),(0.24,0.24,0.01),plain(WHITE),R=look(f),front_mat=M('cross')))
m.add(box((0,1.68,0),(0.18,0.05,0.08),plain(GUN)))
node('TR0511','TR050',head=m)
m=dome((0.35,0.8,0.45))
m.add(cyl((0,1.4,0),(0,2.1,0),0.06,0.06,8,plain(STEEL)))
for y in (1.6,1.85): m.add(torus((0,y,0),(0,1,0),0.18,0.03,glow((1.0,0.95,0.6)),seg=12,sseg=4))
m.add(sphere((0,2.18,0),0.14,glow((1.0,0.97,0.7)),lat=4,lon=8))
m.add(cyl((0,2.2,0),(0,3.2,0),0.18,0.3,10,M('white',(1.0,0.95,0.65),unlit=True,alpha=0.2),cap0=False,cap1=False))
node('TR0511X','TR050',root=m)
def emitters(col=CYAN):
    m=Mesh()
    for a in range(3):
        ang=2*math.pi*a/3; d=np.array([math.cos(ang),0.6,math.sin(ang)]); d/=np.linalg.norm(d)
        base=np.array([0,1.05,0])+np.array([math.cos(ang),0,math.sin(ang)])*0.4
        m.add(cyl(base,base+d*0.18,0.04,0.04,6,plain(GUN)))
        m.add(dish(base+d*0.18,0.16,d,mat=plate(STEEL)))
        m.add(sphere(base+d*0.26,0.04,glow(col),lat=3,lon=6))
    return m
m=dome((0.35,0.8,0.45)); m.add(emitters())
node('TR0512','TR050',head=m)
m=emitters()
m.add(sphere((0,1.0,0),1.05,M('white',(0.55,0.85,1.0),unlit=True,alpha=0.22),lat=8,lon=16,sy=0.85))
node('TR0512X','TR050',head=m)
def cells(col=YELLOW,n=4):
    m=Mesh()
    for a in range(n):
        ang=2*math.pi*a/n+math.pi/4; x=0.5*math.cos(ang); z=0.5*math.sin(ang)
        m.add(cyl((x,0.75,z),(x,1.2,z),0.09,0.09,8,plate(GUN)))
        m.add(cyl((x,0.82,z),(x,1.12,z),0.095,0.095,8,glow(col),cap0=False,cap1=False))
    return m
node('TR052','TR050',head=cells())
def horns():
    m=Mesh()
    m.add(box((0,1.3,0),(0.5,0.34,0.34),plate(GUN)))
    for f in [(0,0,1),(0,0,-1)]: m.add(box(np.array([0,1.3,0])+np.array(f)*0.171,(0.3,0.3,0.01),plain(GUN),R=look(f),front_mat=M('speaker')))
    for sx in (-1,1): m.add(cyl((sx*0.25,1.42,0),(sx*0.6,1.55,0),0.07,0.2,8,plate(STEEL),cap1=False))
    return m
m=cells(); m.add(horns())
node('TR0521','TR050',head=m)
m=cells(col=PINK)
m.add(cyl((0,1.13,0),(0,1.55,0),0.05,0.05,6,plain(STEEL)))
ball=sphere((0,1.85,0),0.3,M('mirror'),lat=6,lon=12)
for sx,col in [(-1,RED),(1,BLUE)]:
    m.add(box((sx*0.42,1.25,0.2),(0.16,0.14,0.2),plate(GUN),R=rotm((1,0,0),-25)))
    m.add(cyl((sx*0.42,1.29,0.31),(sx*0.42,1.31,0.33),0.05,0.05,8,glow(col),cap0=False))
m.add(horns().xform(None,(0,-0.08,0)) if False else Mesh())
node('TR0521X','TR050',head=m,spin=[dict(mesh=ball,pivot=(0,1.85,0),axis=(0,1,0),speed=-160,to='root')])
def crates(n=2):
    m=Mesh()
    for (x,z) in [(-1.0,-1.0),(1.0,-1.0)][:n]:
        m.add(box((x,0.58,z),(0.5,0.36,0.4),plate((0.45,0.52,0.32)),front_mat=None))
        m.add(box((x,0.775,z),(0.52,0.03,0.12),HAZ))
        for i in range(4): m.add(cyl((x-0.15+i*0.1,0.8,z+0.1),(x-0.15+i*0.1,0.92,z+0.1),0.03,0.02,6,plain(BRASS),capmat=plain(BRASS)))
    return m
m=cells(col=YELLOW)
node('TR0522','TR050',head=m,root=crates())
m=crates()
m.add(box((0,1.25,0),(0.62,1.25,0.46),plate(RED),R=rotm((0,1,0),180),front_mat=M('vend')))
m.add(box((0,1.25,0.235),(0.62,1.25,0.01),plate(DRED)))
m.add(box((0,1.9,0),(0.66,0.06,0.5),plate(DRED)))
m.add(box((0,0.7,-0.24),(0.3,0.08,0.04),plain(BLACK)))
node('TR0522X','TR050',hide=['TR050_Top'],root=m)
# v204 색 통일 (계열 색 명암, 익살 포탑 제외)
import style
style.apply(N)
