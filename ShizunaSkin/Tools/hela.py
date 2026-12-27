"""Fit 海拉3.0.pmx to the local SHZ1 rig. Run with the PMX directory and output directory."""
from collections import defaultdict
from pathlib import Path
import json
import shutil
import struct
import sys
import numpy as np
from pmx import review

src, out = map(Path, sys.argv[1:3])
vertices, ids, weights, mats, bones, textures, blink = review(src/'海拉3.0.pmx')
if (len(bones) != 842 or bones[117][0] != 'hf_0_0' or bones[376][0] != 'qz_0_0'
        or bones[556][0] != 'wq_0_0' or len(mats) != 24 or mats[10][0] != '表情'
        or mats[22][0] != '发长带' or len(blink) != 834):
    raise ValueError('Expected the original 海拉3.0.pmx')

# Only the character mesh. The alternate expression card is hidden inside the face.
maps = {'脸.png':'Face.png', '眼睛.png':'Iris.png', '眼睛2.png':'IrisLight.png',
        '头发.png':'Hair.png', '身体.png':'Body.png', '衣服.png':'Outfit.png'}
batches = defaultdict(list)
for slot,(tag, tex, offset, count) in enumerate(mats):
    if slot == 10:
        continue
    faces = np.asarray(ids[offset:offset+count]).reshape(-1,3)
    if slot == 22:
        # Two disconnected pieces share this material. Follow the long tails
        # from their low ends to the knot, preserving both short pale tabs.
        height = np.asarray(vertices)[:,1]
        tails = height[faces].min(axis=1) < 10.
        while True:
            linked = np.isin(faces, faces[tails]).any(axis=1)
            if np.array_equal(linked, tails):
                break
            tails = linked
        assert tails.sum() == 72 and np.unique(faces[tails]).size == 72
        faces = faces[~tails]
        assert len(faces) == 58 and np.unique(faces).size == 52
    batches[maps[textures[tex]]].extend(faces.ravel())
rows, index = np.unique(np.concatenate(list(batches.values())), return_inverse=True)
assert len(rows) == 17345 and index.size == 22513*3 and len(batches) == 6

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
scale = .093
P = V*scale
# Keep the feet flat on the floor. Distribute the difference in leg length
# over the shins instead of stretching the toes up to Arrisa's ankle pivot.
heights = [.112, 1., 5.156, 9.318, 10.84, 12., 13.421, 14., 17.3]
P[:,1] = np.interp(y, heights, [.004, .090, .5334, .919, 1.0586, 1.153, 1.2798, 1.334, 1.641])
P[:,2] += np.interp(y, heights, [.001,.001,-.010,0.,-.009,-.011,-.004,-.004,-.004])
legs = np.array([any(68 <= k <= 75 for k,_ in ws) for ws in weights])
shift = np.interp(y, [0,1.5,5.156,9.318,10.2], [.031,.031,.0217,.009,0.])
P[legs,0] -= (shift*np.clip(x/.68,-1.,1.))[legs]
# Keep the upper thigh under the fitted waistband. Taper only the hidden
# section of each leg and leave the lower edge and stockings intact.
inside = legs & (y>7.85) & (y<9.8)
ease = smooth((y[inside]-7.85)/.82)*smooth((9.8-y[inside])/.55)
P[inside,0] += ease*.15*(np.sign(x[inside])*.065-P[inside,0])
P[inside,2] += ease*.26*(.039-P[inside,2])

# A single similarity transform covers face, ears, bangs and headpiece.
# Align from the shoulders so the jaw retains the original gap above the choker.
head_offset = np.array([0.,1.2798-centers[19,1]*scale,-.004])
head_rest = V*scale+head_offset
head_parts = np.array([all(k==15 or k in (52,54) or 117<=k<294 for k,_ in ws) for ws in weights])
P[head_parts] = head_rest[head_parts]

mapping = {14:'Neck',15:'Head',52:'Head',54:'Head'}
# Keep the 1.5.0 joint table for in-game skin switching. Its loader resolves
# HelaTies by name, even though the new mesh has no vertices attached to it.
helpers = {'HelaHair':np.array([0.,14.65,-1.14])*scale+head_offset,
           'HelaBow':np.array([0.,1.054,-.052]),
           'HelaTies':np.array([0.,9.5,-4.])*scale+head_offset}
transforms = {}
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

for side, leg, arm, finger in [('L',72,37,77), ('R',68,19,97)]:
    for j,key in enumerate(('Thigh','Calf','Foot','Toe0')):
        mapping[leg+j] = side+' '+key
    mapping[arm-2] = side+' Clavicle'
    for j in range(5):
        mapping[arm+j] = side+' UpperArm'
        mapping[arm+5+j] = side+' Forearm'
    wrist = arm+12
    mapping[wrist] = side+' Hand'
    for j in range(15):
        mapping[finger+j//3*4+j%3] = side+' Finger'+str(j//3)+('','1','2')[j%3]
    fit_segment(arm,arm+5,.089,range(arm,arm+5))
    fit_segment(arm+5,wrist,.088,range(arm+5,arm+10))
    fit_segment(wrist,finger+8,.098,[wrist,*range(finger,finger+20)])
    for part in ('Front','Back','Hem','Drape','Edge','Yoke'):
        helpers[part+side] = pivot(side+' Thigh')

def trunk(h):
    if h < 10.07: return between('Pelvis','Spine',(h-9.318)/.752)
    if h < 10.84: return between('Spine','Spine1',(h-10.07)/.77)
    return between('Spine1','Spine2',(h-10.84)/1.16)

def skirt(xx,yy,zz):
    # Both layers follow the same continuous field, including their split UV seams.
    if yy >= 10.54: return trunk(yy)
    free = float(smooth((10.54-yy)/2.19))
    right = float(smooth(.5+xx*.58))
    front = float(smooth(.5+(zz-.37)*.75))
    if yy < 6.9 and zz > 1.05:
        tip = float(smooth((6.90-yy)/2.8))
        return {'FrontL':(1-right)*(1-tip),'FrontR':right*(1-tip),
                'DrapeL':(1-right)*tip,'DrapeR':right*tip}
    hem = float(smooth((7.80-yy)/2.15))
    # Outer blue folds can touch the floor during a roll. Keep their
    # correction local, so it cannot drive the lining through the hips.
    edge = float(smooth((abs(xx)-1.16)/1.10))*float(smooth((yy-5.50)/2.00))
    # Near the waistband keep the same rotation and taper off the floor offset.
    yoke = float(smooth((yy-7.49)/1.03)) * float(smooth((2.50-abs(xx))/.93))
    return {**{k:w*(1-free) for k,w in trunk(yy).items()}, 'FrontL':free*front*(1-right),'FrontR':free*front*right,
            'BackL':free*(1-front)*(1-right)*(1-hem)*(1-yoke)*(1-edge),'BackR':free*(1-front)*right*(1-hem)*(1-yoke)*(1-edge),
            'YokeL':free*(1-front)*(1-right)*(1-hem)*yoke,'YokeR':free*(1-front)*right*(1-hem)*yoke,
            'EdgeL':free*(1-front)*(1-right)*(1-hem)*(1-yoke)*edge,'EdgeR':free*(1-front)*right*(1-hem)*(1-yoke)*edge,
            'HemL':free*(1-front)*(1-right)*hem,'HemR':free*(1-front)*right*hem}

def influences(k, xx, yy, zz):
    if k in (68,72):
        return between(mapping[k],'Pelvis',smooth((yy-8.12)/1.48)*.58)
    if k in mapping:
        return {mapping[k]:1.}
    if k in (11,12,13) or 294 <= k < 376:
        return trunk(yy)
    if 821 <= k <= 840:
        return between('Spine1','HelaBow',smooth((11.60-yy)/2.15))
    if 237 <= k < 254:
        return {'Head':1.}
    if 117 <= k < 237 or 254 <= k < 294:
        if yy >= 10.0:
            return between('Head','HelaHair',smooth((15.12-yy)/1.85))
        return between('HelaHair','HelaTies',smooth((10.-yy)/4.) if k>=254 else 0.)
    if 376 <= k <= 820:
        return skirt(xx,yy,zz)
    raise ValueError((k,bones[k]))

W = []
joints = []
# Use the same weighting across the waist seam, where the original rig
# mixes skirt and pelvis joints. Keep the separate calf ornament on the leg.
panels = set()
for slot in (14,16):
    _,_,a,n = mats[slot]
    panels.update(i for i in ids[a:a+n] if y[i]<10.54 and not legs[i])
for i, ws in enumerate(weights):
    acc = defaultdict(float)
    p,n = P[i].copy(), N[i].copy()
    for k,w in ws:
        if k in transforms:
            a,dst,S,R = transforms[k]
            p += w*(dst+S@(V[i]-a)-P[i])
            n += w*(R@N[i]-N[i])
        for name, strength in (skirt(*V[i]) if i in panels else influences(k,*V[i])).items():
            acc[name] += strength*w
    P[i], N[i] = p,n
    pairs = sorted(((k,w) for k,w in acc.items() if w>1e-6),key=lambda kw:-kw[1])[:4]
    total = sum(w for k,w in pairs)
    if total < .86: raise ValueError((i,acc))
    for k,_ in pairs:
        if k not in joints: joints.append(k)
    W.append([(joints.index(k),w/total) for k,w in pairs]+[(0,0.)]*(4-len(pairs)))
N /= np.linalg.norm(N,axis=1)[:,None]

# Weld only positions and weights. Preserve split UVs and the hard-edged ornaments.
seams = defaultdict(list)
for i in rows: seams[tuple(V[i])].append(i)
for group in seams.values():
    if len(group) < 2: continue
    P[group] = P[group].mean(0)
    for i in group[1:]: W[i] = W[group[0]]
delta = np.zeros_like(P)
for i,change in blink: delta[i] = np.array(change)*sign*scale
face = np.unique(batches['Face.png']+batches['Iris.png']+batches['IrisLight.png'])
np.testing.assert_allclose(P[face],head_rest[face],atol=1.e-7,rtol=0.)
assert all(joints[W[i][0][0]] == 'Head' and W[i][0][1] == 1. for i in face)
assert not any(joints[k] == 'HelaTies' and w > 0 for i in rows for k,w in W[i])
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
with (out/'Hela.mesh').open('wb') as f:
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
print('Hela',len(rows),'vertices',len(joints),'joints',len(batches),'materials',len(blink),'blink vertices')
print('Bounds',P[rows].min(0),P[rows].max(0))
print(joints)
