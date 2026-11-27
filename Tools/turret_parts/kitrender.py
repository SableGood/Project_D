import numpy as np, kit
def groups(mesh, X=np.eye(4)):
    by={}
    for t in mesh.tris: by.setdefault(t[6],[]).append(t)
    out=[]
    for mk,ts in by.items():
        tex,col,unlit,al=mk.split('|')
        P=np.array([[X[:3,:3]@p+X[:3,3] for p in t[:3]] for t in ts])
        UV=np.array([[t[3],t[4],t[5]] for t in ts])
        out.append(dict(P=P,UV=UV,tex=kit.TEX[tex],col=kit.hexc(col),unlit=unlit=='1',alpha=int(al,16)/255.))
    return out
