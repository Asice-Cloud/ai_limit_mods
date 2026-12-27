"""Fit the character PMX to Arrisa's bind pose. Only five body maps are exported."""
from collections import defaultdict
from pathlib import Path
import json
import shutil
import struct
import sys
import numpy as np
from pmx import review

src, out = map(Path, sys.argv[1:3])
vertices, ids, weights, mats, bones, textures, blink = review(src/'前鬼坊天狗1.0.pmx')
if (len(bones) != 550 or bones[134][0] != 'ycb__1' or bones[330][0] != 'qz_0_0'
        or len(mats) != 26 or mats[25][0] != '表情' or len(blink) != 879):
    raise ValueError('Expected the original 前鬼坊天狗1.0.pmx')

# Explicit allowlist. The last, alternate expression card lives inside the skull.
maps = {'裙饰.png':'Wings.png', '头发.png':'Hair.png', '衣服.png':'Outfit.png',
        '脸.png':'Face.png', '眼睛.png':'Iris.png'}
batches = defaultdict(list)
for tag, tex, offset, count in mats[:25]:
    batches[maps[textures[tex]]].extend(ids[offset:offset+count])
rows, index = np.unique(np.concatenate(list(batches.values())), return_inverse=True)
assert len(rows) < 64000 and index.size == 36960*3 and len(batches) == 5

rig = json.loads(Path(__file__).with_name('rest.json').read_text())['actor']['nodes']
def bind(name):
    return np.array(rig['Bip001 '+name]['world'])
def pivot(name):
    return bind(name)[:3,3]
def unit(v):
    return v / np.linalg.norm(v)
def between(a, b, t):
    t = min(1., max(0., t))
    return {a:1.-t, b:t}
def smooth(t):
    t = np.clip(t, 0., 1.)
    return t*t*(3.-2.*t)

sign = np.array([-1., 1., -1.])
v = np.array(vertices)
centers = np.array([b[2] for b in bones])*sign
V, N = v[:,:3]*sign, v[:,3:6]*sign
uv = v[:,6:8].copy()
uv[:,1] = 1.-uv[:,1]
x,y,z = V.T
scale = .090
# Match knees and hips without stretching the boots or compressing the face.
P = V*scale
heights = [.023, 1.50, 5.575, 9.912, 11.43, 13.782, 14.369, 15.052, 17.644]
P[:,1] = np.interp(y, heights, [.005, .145, .5334, .919, 1.059, 1.2798, 1.3334, 1.3764, 1.6097])
P[:,2] += np.interp(y, heights, [.022,.022,.0086,.0105,-.001,-.0145,-.010,-.0117,-.0117])
# Fit the leg axes smoothly near the centreline. Don't shear the coat or skirt.
legs = np.array([any(68 <= k <= 75 for k,_ in ws) for ws in weights])
shift = np.interp(y, [0,1.50,5.575,9.912,10.8], [.0236,.0236,.0164,.0072,0.])
P[legs,0] -= (shift*np.clip(x/.65,-1.,1.))[legs]
head_offset = np.array([0.,1.3764,-0.0117]) - [0.,centers[15,1]*scale,0.]
head_rest = V*scale+head_offset
# The same transform covers low-hanging hair, clips, goggles' upper straps and
# the whole jaw. The strip where fitting changes lies below the chin.
is_hair = np.zeros(len(V),dtype=bool)
is_hair[batches['Hair.png']] = True
alpha = smooth((y-14.34)/.25)
alpha[is_hair] = 1.
P += alpha[:,None]*(head_rest-P)

mapping = {14:'Neck',15:'Head',52:'Head',54:'Head',107:'Spine2',
           108:'Spine2',109:'Spine2',110:'Spine2',126:'Spine2',127:'Spine2'}
helpers = {}
transforms = {}
# Keep the original per-feather controls. The root bone on each side remains
# at the existing pelvis pivot, while the five outer sections use their fitted
# PMX pivots so they can open into a fan during high-speed movement.
wing_bones = {
    113:'WingR', 114:'WingR_01', 115:'WingR_02', 116:'WingR_04',
    117:'WingR_03', 118:'WingR_05',
    120:'WingL_01', 121:'WingL_02', 122:'WingL_03', 123:'WingL_04',
    124:'WingL_05', 125:'WingL',
}
def fit_point(point):
    p = point*scale
    p[1] = np.interp(point[1], heights, [.005, .145, .5334, .919, 1.059, 1.2798, 1.3334, 1.3764, 1.6097])
    p[2] += np.interp(point[1], heights, [.022,.022,.0086,.0105,-.001,-.0145,-.010,-.0117,-.0117])
    return p
helpers['WingR'] = fit_point(centers[113])
helpers['WingL'] = fit_point(centers[125])
for bone_index,name in wing_bones.items():
    if name not in ('WingL','WingR'):
        helpers[name] = fit_point(centers[bone_index])
def fit_segment(a, b, width, aliases):
    u = centers[b]-centers[a]
    dst = pivot(mapping[a])
    target = pivot(mapping[b])-dst
    d, t = unit(u), unit(target)
    i,j,k = np.cross(d,t)
    K = np.array([[0,-k,j],[k,0,-i],[-j,i,0]])
    R = np.eye(3)+K+K@K/(1.+d@t)
    S = width*R+(np.linalg.norm(target)/np.linalg.norm(u)-width)*np.outer(t,d)
    for bone in aliases:
        transforms[bone] = centers[a], dst, S, R

for side, leg, arm, finger, tail in [('L',72,37,77,134), ('R',68,19,92,162)]:
    for j,key in enumerate(('Thigh','Calf','Foot','Toe0')):
        mapping[leg+j] = side+' '+key
    mapping[arm-2] = side+' Clavicle'
    for j in range(5):
        mapping[arm+j] = side+' UpperArm'
        mapping[arm+5+j] = side+' Forearm'
    wrist = arm+12
    mapping[wrist] = side+' Hand'
    for j in range(15):
        mapping[finger+j] = side+' Finger'+str(j//3)+('','1','2')[j%3]
    fit_segment(arm,arm+5,.085,range(arm,arm+5))
    fit_segment(arm+5,wrist,.084,range(arm+5,arm+10))
    fit_segment(wrist,finger+6,.102,[wrist,*range(finger,finger+15)])
    # Keep the original root, mid and tip arc on each side.
    for joint, offset in zip('ABC',(1,5,9)):
        helpers['Tail'+side+joint] = centers[tail+offset]*scale+head_offset
    for part in ('Front','Back'):
        helpers[part+side] = pivot(side+' Thigh')

def trunk(h):
    if h < 10.66: return between('Pelvis','Spine',(h-9.94)/.72)
    if h < 11.43: return between('Spine','Spine1',(h-10.66)/.77)
    return between('Spine1','Spine2',(h-11.43)/1.01)

def influences(k, xx, yy, zz):
    if k in wing_bones:
        return {wing_bones[k]:1.}
    if k in mapping:
        return {mapping[k]:1.}
    if k in (11,12,13) or 208 <= k < 330:
        return trunk(yy)
    if 113 <= k <= 125:
        return {'WingR' if k<119 else 'WingL':1.}
    if 134 <= k < 208:
        if 134 <= k <= 148 or 162 <= k <= 176:
            side, j = ('L',k-134) if k<162 else ('R',k-162)
            root = 'Tail'+side
            if j <= 2: return between('Head',root+'A',j*.5)
            if j <= 6: return between(root+'A',root+'B',(j-2)*.25)
            return between(root+'B',root+'C',(j-6)*.2)
        return {'Head':1.}
    if 330 <= k < 550:
        # Keep the waistband on the hip, lifting the four sections independently.
        free = float(smooth((10.42-yy)/1.36))
        right = float(smooth(.5+xx*.50))
        front = float(smooth(.5+(zz-.27)*.73))
        return {'Pelvis':1.-free, 'FrontL':free*front*(1-right), 'FrontR':free*front*right,
                'BackL':free*(1-front)*(1-right), 'BackR':free*(1-front)*right}
    raise ValueError((k,bones[k]))

W = []
joints = []
for i, ws in enumerate(weights):
    acc = defaultdict(float)
    p,n = P[i].copy(), N[i].copy()
    for k,w in ws:
        if k in transforms:
            a,dst,S,R = transforms[k]
            p += w*(dst+S@(V[i]-a)-P[i])
            n += w*(R@N[i]-N[i])
        for name, strength in influences(k,*V[i]).items():
            acc[name] += strength*w
    P[i], N[i] = p,n
    pairs = sorted(((k,w) for k,w in acc.items() if w>1e-6),key=lambda kw:-kw[1])[:4]
    total = sum(w for k,w in pairs)
    if total < .86: raise ValueError((i,acc))
    for k,_ in pairs:
        if k not in joints: joints.append(k)
    W.append([(joints.index(k),w/total) for k,w in pairs]+[(0,0.)]*(4-len(pairs)))
N /= np.linalg.norm(N,axis=1)[:,None]

# Keep split UV seams together under animation, retaining the original normals.
seams = defaultdict(list)
for i in rows: seams[tuple(V[i])].append(i)
for group in seams.values():
    if len(group) < 2: continue
    P[group] = P[group].mean(0)
    for i in group[1:]: W[i] = W[group[0]]
delta = np.zeros_like(P)
for i,change in blink: delta[i] = np.array(change)*sign*scale
face = np.unique(batches['Face.png']+batches['Iris.png'])
np.testing.assert_allclose(P[face],head_rest[face],atol=1.e-7,rtol=0.)
assert np.isfinite(np.c_[P,N,delta]).all() and set(helpers)<=set(joints) and len(joints)<=128
assert np.max(abs(delta)) > .005 and np.min(P[rows,1]) >= 0.
out.mkdir(exist_ok=True)
def pack(fmt,*args):
    f.write(struct.pack('<'+fmt,*args))
def string(s):
    data = s.encode()
    assert len(data)<128
    pack('B',len(data))
    f.write(data)
with (out/'Tengu.mesh').open('wb') as f:
    f.write(b'SHZ1')
    pack('i',len(joints))
    for name in joints:
        if name in helpers:
            string(name)
            m = np.eye(4)
            m[:3,3] = helpers[name]
        else:
            string('Bip001 '+name)
            m = bind(name)
        pack('16f',*np.linalg.inv(m).ravel())
    pack('i',len(rows))
    for i in rows:
        pack('11f4B4f',*P[i],*N[i],*uv[i],*delta[i],*[k for k,_ in W[i]],*[w for _,w in W[i]])
    pack('i',len(batches))
    start = 0
    for name,group in batches.items():
        string(name)
        pack('i',len(group))
        f.write(index[start:start+len(group)].astype('<u2').tobytes())
        start += len(group)
for source, target in maps.items():
    shutil.copyfile(src/source,out/target)
print('Tengu',len(rows),'vertices',len(joints),'joints',len(batches),'materials',len(blink),'blink vertices')
print('Bounds',P[rows].min(0),P[rows].max(0))
print(joints)
