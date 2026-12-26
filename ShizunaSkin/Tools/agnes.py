"""Convert the supplied Agnes PMX to the local SHZ1 mesh format."""
import json, shutil, struct, sys
from collections import defaultdict
from pathlib import Path
import numpy as np
from pmx import review
from portrait import lipshape
from drape import drape

root,out=map(Path,sys.argv[1:3])
out.mkdir(exist_ok=True)
verts,indices,weights,mats,bones,textures,blink=review(root/'agnes.pmx')
assert len(bones)==814 and bones[87][0]=='Halo' and bones[510][0]=='スカート_8_0'
rig=json.loads(Path(__file__).with_name('rest.json').read_text())['actor']['nodes']
def bind(k):return np.asarray(rig['Bip001 '+k]['world'])
def pivot(k):return bind(k)[:3,3]
# Weld tiny differences in normals but preserve UV splits, material borders and hard edges.
v=np.array(verts)
key=np.c_[v[:,:3],v[:,6:8],v[:,3:6].round(2)]
_,rows,remap=np.unique(key,axis=0,return_index=True,return_inverse=True)
remap=remap.reshape(-1)
assert len(rows)<64000
src=v[rows,:3]
sign=np.array([-1,1,-1])
V=src*sign
N=np.zeros_like(V)
np.add.at(N,remap,v[:,3:6]*sign)
N/=np.linalg.norm(N,axis=1)[:,None]
uv=v[rows,6:8].copy();uv[:,1]=1-uv[:,1]
P=V*.075
X,Y,Z=V.T
heights=[.03,1.29,6.35,11.43,12.6,13.45,14.74,16.54,17.05,17.80,21.32]
P[:,1]=np.interp(Y,heights,[.006,.134,.5334,.919,.997,1.055,1.153,1.28,1.3334,1.3764,1.6404])
P[:,2]+=np.interp(Y,heights,[.012,.012,.007,.015,-.003,-.005,-.007,.001,0,-.007,-.007])
# Keep the entire face rigidly scaled from the PMX head anchor. End the
# transition on the neck, below the lowest point of the jaw (17.5075).
neck=(Y>17.05)&(Y<17.8)
u=np.clip((Y[neck]-17.05)/.43,0.,1.)
u=u*u*(3-2*u)
P[neck,1]+=u*(1.3764+(Y[neck]-17.8)*.075-P[neck,1])
P[neck,2]+=u*(Z[neck]*.075-.007-P[neck,2])
# Raise the thickness of the narrow ring above the subpixel range without
# changing the orbit of the centerline or the spread of its four ornaments.
halo=Y>21.
plane=V[halo][:,[0,2]]-[0,.184]
radius=np.linalg.norm(plane,axis=1)
plane*=1.0+np.clip((radius-3.793)*.85,-.032,.032)[:,None]/radius[:,None]
P[np.ix_(halo,[0,2])]=(plane+[0,.184])*.075+[0,-.007]
P[halo,1]+=(Y[halo]-21.2977)*.173+.014
centers=np.array([b[2] for b in bones])
W=[];joints=[]
# Shared virtual rig with a separate front and train to avoid dragging the skirt through the legs.
helpers={'HairA':[0,1.397,-.102],'HairB':[0,1.207,-.192],'HairC':[0,.986,-.295],
         'FrontL':pivot('L Thigh'),'FrontR':pivot('R Thigh'),'Train':pivot('Pelvis')}
M={5:'Pelvis',6:'Pelvis',7:'Pelvis',42:'Spine1',43:'Spine2',44:'Neck',45:'Head',
   12:'L Toe0',17:'R Toe0',184:'Spine2',190:'Spine2',87:'Head'}
T={}
def align(a,b):
    u=a/np.linalg.norm(a);w=b/np.linalg.norm(b);x,y,z=np.cross(u,w)
    K=np.array([[0,-z,y],[z,0,-x],[-y,x,0]])
    return np.eye(3)+K+K@K/(1+u@w)
for side,leg,arm in [('L',242,91),('R',238,125)]:
    for j,name in enumerate(['Thigh','Calf','Foot']):M[leg+j]=side+' '+name
    M[arm-2]=side+' Clavicle'
    for j in range(5):M[arm+j]=side+' UpperArm';M[arm+5+j]=side+' Forearm'
    M[arm+10]=side+' Hand'
    for j in range(3):M[arm+28+j]=M[arm]
    fingers=[arm+k for k in (12,13,14,*range(16,28))]
    for j,k in enumerate(fingers):M[k]=side+' Finger'+str(j//3)+('' if not j%3 else str(j%3))
    for j,k in [(arm,arm+5),(arm+5,arm+10),(arm+10,arm+19)]:
        a=(centers[k]-centers[j])*sign;b=pivot(M[k])-pivot(M[j])
        R=align(a,b)
        S=.071*R+(np.linalg.norm(b)/np.linalg.norm(a)-.071)*np.outer(b/np.linalg.norm(b),a/np.linalg.norm(a))
        T[j]=(centers[j]*sign,pivot(M[j]),R,S)
    for j in range(1,5):T[arm+j]=T[arm];T[arm+5+j]=T[arm+5]
    for j in fingers:T[j]=T[arm+10]
    for j in range(3):T[arm+28+j]=T[arm]
def sat(t):return min(1.,max(0.,t))
def smooth(t):
    t=sat(t)
    return t*t*(3-2*t)
def blend(a,b,w):w=sat(w);return {a:1-w,b:w}
def body(y):
    if y<12.45:return blend('Pelvis','Spine',(y-11.43)/1.02)
    if y<13.52:return blend('Spine','Spine1',(y-12.45)/1.07)
    return blend('Spine1','Spine2',(y-13.52)/1.29)
def skin(k,x,y,z):
    if k in (5,42,43):return body(y)
    if k in M:return {M[k]:1}
    if 46<=k<=56 or 197<=k<=237:return {'Head':1}
    if 57<=k<=86:
        if y>16.8:return blend('Head','HairA',(18.75-y)/1.95)
        if y>14.3:return blend('HairA','HairB',(16.8-y)/2.5)
        return blend('HairB','HairC',(14.3-y)/2.7)
    if 156<=k<=158:return {'Spine2':1}
    if 159<=k<=176:
        return blend('Spine1','Spine2',(y-10)/5)
    if 302<=k<=535:
        q=sat((12.6-y)/3.9);front=sat(.58+z*.24);right=sat(.5+x*.17)
        return {'Pelvis':1-q,'Train':q*(1-front),'FrontL':q*front*(1-right),'FrontR':q*front*right}
    raise ValueError((k,bones[k]))
# Bake bone-driven eyelid motion, including inherited eyelash transforms, as a blend shape.
blinkMap={k:(np.array(t),q) for k,t,q in blink}
delta=np.zeros_like(P)
for j,srcindex in enumerate(rows):
    ws=weights[srcindex];x,y,z=V[j];d=P[j].copy();normal=N[j].copy();comb=defaultdict(float)
    if y<12.2 and any(k in (12,17,238,239,240,242,243,244) for k,w in ws):
        d[0]-=np.sign(x)*np.interp(y,[0,6.35,11.43,12.2],[.016,.012,.006,0])
    for k,w in ws:
        if k in T:
            a,b,R,S=T[k]
            d+=w*(b+S@(V[j]-a)-P[j]);normal+=w*(R@N[j]-N[j])
        for name,c in skin(k,x,y,z).items():comb[name]+=w*c
        f=k
        while f in blinkMap:
            t,(qx,qy,qz,qw)=blinkMap[f];q=np.array([qx,qy,qz]);r=src[j]-centers[f]
            delta[j]+=w*(t+2*np.cross(q,np.cross(q,r)+qw*r))*sign*.075
            f=bones[f][3]
    P[j]=d;N[j]=normal
    group=sorted(((name,w) for name,w in comb.items() if w>1e-6),key=lambda t:-t[1])[:4]
    total=sum(w for name,w in group)
    assert total>.88
    for name,_ in group:
        if name not in joints:joints.append(name)
    W.append([(joints.index(name),w/total)for name,w in group]+[(0,0)]*(4-len(group)))
# Keep the original joint table and adjust only the back skirt weights.
# The full train has a longer lever arm. Limit lift at the upper panel
# while keeping more travel at the heel and hem.
panels={joints.index(k) for k in ('Train','FrontL','FrontR')}
hip=joints.index('Pelvis')
for j in np.flatnonzero((Z<-.8)&(Y<11.3)):
    if not any(k in panels and w>0 for k,w in W[j]):continue
    rear=smooth((-.8-Z[j])/1.8)*smooth((11.3-Y[j])/2.6)
    hold=rear*(.27+.15*smooth((Y[j]-1.)/6.))
    coeff={k:w for k,w in W[j] if w>0}
    for k in sorted(panels.intersection(coeff)):
        share=coeff[k]*hold
        coeff[k]-=share
        coeff[hip]=coeff.get(hip,0)+share
    assert len(coeff)<=4
    W[j]=sorted(coeff.items(),key=lambda item:-item[1])+[(0,0)]*(4-len(coeff))
drape(P,V,N,rows,weights)
N/=np.linalg.norm(N,axis=1)[:,None]
assert np.isfinite(np.c_[P,N,delta]).all() and set(helpers)<=set(joints) and len(joints)<=128
assert np.max(abs(delta))>.004
# Preserve Agnes's PMX rest expression and full blink. Only the mouth gets
# the local seam fix. Limit it to the facial surface, including UV splits.
groups={mat:remap[indices[start:start+count]] for mat,ti,start,count in mats}
face=np.union1d(groups['face'],groups['face_rip'])
eyes=np.union1d(groups['eyes'],groups['eyes_add'])
reference=V*.075+[0,1.3764-17.8*.075,-.007]
np.testing.assert_allclose(P[face],reference[face],rtol=0,atol=1e-7)
mouth=face[(abs(X[face])<.372)&(abs(Y[face]-17.86274)<.19)&(Z[face]>1.03)]
mp,mu=P[mouth],uv[mouth]
lipshape(mp,V[mouth],mu,agnes=True)
P[mouth],uv[mouth]=mp,mu
# Check final positions at the same float precision as the file on disk.
fixed=np.union1d(np.setdiff1d(face,mouth),eyes)
np.testing.assert_allclose(P[fixed].astype('<f4'),reference[fixed],rtol=0,atol=1e-7)
# Only diffuse maps. Keep the original clothing lining, with a separate backface per side.
batches=defaultdict(list)
for mat,ti,start,count in mats:
    name=Path(textures[ti].replace(chr(92),'/')).name
    ix=remap[indices[start:start+count]].reshape(-1,3)
    if mat=='M_Light':
        ring=halo[ix].all(axis=1)
        assert ring.sum()==1056
        batches['Halo.png'].extend(ix[ring].ravel())
        ix=ix[~ring]
    batches[name].extend(ix.ravel())
    shutil.copyfile(root/'textures'/name,out/name)
def pack(t,*args):f.write(struct.pack('<'+t,*args))
def string(s):b=s.encode();pack('B',len(b));f.write(b)
with (out/'Agnes.mesh').open('wb') as f:
    f.write(b'SHZ1');pack('i',len(joints))
    for name in joints:
        string(name if name in helpers else 'Bip001 '+name)
        if name in helpers:
            m=np.eye(4);m[:3,3]=helpers[name]
        else:m=bind(name)
        pack('16f',*np.linalg.inv(m).ravel())
    pack('i',len(P))
    for j,w in enumerate(W):pack('11f4B4f',*P[j],*N[j],*uv[j],*delta[j],*[k for k,h in w],*[h for k,h in w])
    pack('i',len(batches))
    for name,ix in batches.items():
        string(name);pack('i',len(ix));f.write(np.array(ix,dtype='<u2').tobytes())
print('Agnes',len(P),len(joints),len(batches),P.min(0),P.max(0),joints)
