from pathlib import Path
import json, struct
from pmx import review
from portrait import portrait
import numpy as np,sys,os,io,contextlib
root=Path(sys.argv[1]).resolve()
with contextlib.redirect_stdout(io.StringIO()):verts,ids,weights,mats,bones,textures,blink=review(root/'静名·蕾姆·御折木.pmx')
v=np.array(verts);tri=np.array(ids).reshape(-1,3)

import shutil,os
from collections import defaultdict
rig=json.load(open(Path(__file__).with_name('rest.json')))['actor']['nodes']
def target(n):return np.array(rig['Bip001 '+n]['worldPos'])
sign=np.array([-1,1,-1])
orig=np.array([b[2] for b in bones])*sign
out=Path(sys.argv[2])
out.mkdir(exist_ok=True)
V=v[:,:3]*sign
N=v[:,3:6]*sign
uv=v[:,6:8].copy();uv[:,1]=1-uv[:,1]
# Feet on ground; align kneecaps, hips, waist, shoulders, eyes.
knots=[0.062,1.34,6.56,11.81,14.23,15.22,17.07,17.74,18.28,20.75]
Y=[0.006,.119,.5334,.919,1.080,1.153,1.28,1.3334,1.3764,1.563]
Z=[.008,.011,.014,.030,.021,.012,.008,.007,.0097,.0097]
P=V*.075
P[:,1]=np.interp(V[:,1],knots,Y)
P[:,2]+=np.interp(V[:,1],knots,Z)
# Stop fitting the neck before the chin. Start with an undistorted PMX face.
u=np.clip((V[:,1]-17.74)/.25,0.,1.)
u=u*u*(3-2*u)
P[:,1]+=u*(1.3764+(V[:,1]-18.28)*.075-P[:,1])
P[:,2]+=u*(V[:,2]*.075+.0097-P[:,2])
for s,t in [(-1,'L'),(1,'R')]:
  k=(V[:,0]*s>0)&(V[:,1]<12.4)
  P[k,0]-=s*np.interp(V[k,1],[0,6.56,11.81,12.4],[.009,.011,.008,0])
# Align each arm by rotating its longitudinal axis to the game's A-pose.
M={4:'Pelvis',15:'Spine1',16:'Spine2',17:'Neck',18:'Head',29:'Head',30:'Head',64:'L Clavicle',65:'R Clavicle',66:'Head',67:'Head',68:'Head',281:'Spine2'}
T={}
def axis(a,b):
 u=a/np.linalg.norm(a);w=b/np.linalg.norm(b);x,y,z=np.cross(u,w)
 K=np.array([[0,-z,y],[z,0,-x],[-y,x,0]])
 return np.eye(3)+K+(K@K)/(1+u@w)
for side,leg,arm,hand in [('L',6,19,32),('R',11,22,48)]:
 for i,b in enumerate(['Thigh','Calf','Foot','Toe0']):M[leg+i]=side+' '+b
 for i,b in enumerate(['Clavicle','UpperArm','Forearm']):M[arm+i]=side+' '+b
 M[hand]=side+' Hand'
 for j in range(15):M[hand+j+1]=side+' Finger'+str(j//3)+('' if not j%3 else str(j%3))
 for j,k in [(arm+1,arm+2),(arm+2,hand),(hand,hand+7)]:
  a=orig[k]-orig[j];b=target(M[k])-target(M[j]);rot=axis(a,b)
  T[j]=(orig[j],target(M[j]),rot,.071*rot+(np.linalg.norm(b)/np.linalg.norm(a)-.071)*np.outer(b/np.linalg.norm(b),a/np.linalg.norm(a)))
 for j in range(hand+1,hand+16):T[j]=T[hand]
extra={'HairA':('Head',[0,1.378,-.087]),'HairB':('HairA',[0,1.182,-.134]),'HairC':('HairB',[0,1.02,-.159]),'Ribbon':('Head',[-.077,1.407,-.099])}
def mix(a,b,u):
 u=max(0,min(1,u));return {a:1-u,b:u}
def skin(i,pt):
 x,y,z=pt
 if i==66:return mix('Head','Ribbon',(18.8-y)*.55)
 if i in M:
  if i in [4,15,16] and y<16.6:
   return mix('Pelvis','Spine',(y-11.8)/1.15) if y<=12.95 else mix('Spine','Spine1',(y-12.95)/1.0) if y<13.95 else mix('Spine1','Spine2',(y-13.95)/1.4)
  return {M[i]:1.}
 if 69<=i<=100:return mix('Pelvis','Spine',(y-11.8)/1.15) if y<=12.95 else mix('Spine','Spine1',(y-12.95)/1.0) if y<13.95 else mix('Spine1','Spine2',(y-13.95)/1.4)
 if 101<=i<=220:
  # A skirt panel follows its adjacent thigh while retaining hip influence at the waist.
  q=min(.96,max(0,(11.83-y)/3.4)); r=min(1,max(0,.5+x*.71))
  return {'Pelvis':1-q,'L Thigh':q*(1-r),'R Thigh':q*r}
 if 221<=i<=280:
  return mix('Head','HairA',(18.4-y)/1.8) if y>16.6 else mix('HairA','HairB',(16.6-y)/1.91) if y>14.69 else mix('HairB','HairC',(14.69-y)/1.96)
 raise Exception(i)
W=[];joints=[]
for j,ws in enumerate(weights):
 comb=defaultdict(float);d=P[j].copy();n=N[j].copy()
 for i,w in ws:
  if i in T:
   a,b,rot,S=T[i]
   d+=w*(b+S@(V[j]-a)-P[j]); n+=w*(rot@N[j]-N[j])
  for name,c in skin(i,V[j]).items():comb[name]+=c*w
 P[j]=d;N[j]=n
 entries=sorted(((k,h) for k,h in comb.items() if h>.00001),key=lambda a:-a[1])[:4]
 for k,h in entries:
  if k not in joints:joints.append(k)
 wsum=sum(h for _,h in entries);assert wsum>.95
 W.append([(joints.index(k),h/wsum) for k,h in entries]+[(0,0)]*(4-len(entries)))
N/=np.maximum(.0000001,np.linalg.norm(N,axis=1)[:,None])
assert np.isfinite(P).all() and len(joints)<128
# UV/material splits occasionally have differing weights; join only exact duplicates.
split=defaultdict(list)
for j,p in enumerate(V):split[tuple(p)].append(j)
for ix in split.values():
 if len(ix)>1 and np.ptp(P[ix],axis=0).max()>.00001:
  P[ix]=P[ix].mean(0)
  for j in ix[1:]:W[j]=W[ix[0]]
delta=np.zeros_like(P)
for j,off in blink:delta[j]=np.array(off)*sign*.075
groups={mat:np.array(ids[start:start+count]) for mat,ti,start,count in mats}
portrait(P,V,uv,delta,groups)
print('bind',len(joints),'bounds',P.min(0),P.max(0))
print('longest triangle edge',np.linalg.norm(P[tri[:,0]]-P[tri[:,1]],axis=1).max())
def pack(t,*v):f.write(struct.pack('<'+t,*v))
def string(s):
 b=s.encode();pack('B',len(b));f.write(b)
with (out/'Shizuna.mesh').open('wb') as f:
 f.write(b'SHZ1')
 pack('i',len(joints))
 for k in joints:
  string('Bip001 '+k if k not in extra else k)
  if k in extra:
   m=np.eye(4);m[:3,3]=extra[k][1]
  else:m=np.array(rig['Bip001 '+k]['world'])
  pack('16f',*np.linalg.inv(m).ravel())
 pack('i',len(V))
 for j,w in enumerate(W):pack('11f4B4f',*P[j],*N[j],*uv[j],*delta[j],*[i for i,_ in w],*[h for _,h in w])
 # Group submeshes by texture. eye2 is an alternate golden eye hidden inside the unmodified head.
 batches={}
 for mat,ti,off,num in mats:
  if mat=='eye2':continue
  key=Path(textures[ti].replace('\\','/')).name
  batches.setdefault(key,[]).extend(ids[off:off+num])
 pack('i',len(batches))
 for key,indices in batches.items():
  string(key);pack('i',len(indices));f.write(np.array(indices,dtype='<u2').tobytes())
  shutil.copyfile(root/'texture'/key,out/key)
print(joints)
