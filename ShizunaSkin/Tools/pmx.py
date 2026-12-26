from pathlib import Path
from collections import Counter,defaultdict
import struct,math,json
from PIL import Image
def review(path):
    b=path.read_bytes();i=0
    def take(n):
        nonlocal i
        v=b[i:i+n];i+=n
        assert len(v)==n
        return v
    def vals(fmt): return struct.unpack('<'+fmt,take(struct.calcsize('<'+fmt)))
    def val(fmt='i'):return vals(fmt)[0]
    def text():return take(val()).decode(codec)
    def names():return (text(),text())
    assert take(4)==b'PMX '
    version,n=vals('fB');enc,uv,vs,ts,ms,bs,mos,rs=take(n)
    codec='utf-16-le' if not enc else 'utf-8'
    def idx(n):return val({1:'b',2:'h',4:'i'}[n])
    def vert():return val({1:'B',2:'H',4:'I'}[vs])
    print(path.name,version,names(),names())
    nv=val()
    verts=[];xyz=[];weights=[];flags=Counter();nbad=0;wbad=0;influences=Counter();totals=Counter()
    for _ in range(nv):
        v=vals('8f');verts.append(v);xyz.append(v[:3]);nbad+=not all(map(math.isfinite,v));take(uv*16)
        k=val('B');flags[k]+=1
        if k==0:a=[idx(bs)];w=[1]
        elif k in (1,3):
            a=[idx(bs),idx(bs)];p=val('f');w=[p,1-p]
            if k==3:take(36)
        elif k in (2,4):
            a=[idx(bs) for j in range(4)];w=vals('4f')
        else:raise ValueError(k)
        if abs(sum(w)-1)>0.001 or min(w)<-1e-6 or max(w)>1.00001 or not all(map(math.isfinite,w)):wbad+=1
        z=[(t,h) for t,h in zip(a,w) if h>0.000001];weights.append(z);influences[len(z)]+=1
        for t,h in z:totals[t]+=h
        take(4)
    ni=val();ids=[vert() for _ in range(ni)]
    print('Vertices',nv,'tris',ni//3,'vertex range',min(ids),max(ids),'bad geom',nbad,'weights',flags,'influences',influences,'bad weight sums',wbad,'bounds',[(round(min(c),3),round(max(c),3)) for c in zip(*xyz)])
    textures=[text() for _ in range(val())]; print('textures',textures)
    mats=[];used=set();offset=0
    for _ in range(val()):
        m=names();dif=vals('4f');take(28);flag=val('B');take(20)
        tex=idx(ts);sph=idx(ts);mode,shared=vals('BB');toon=val('B') if shared else idx(ts);memo=text();num=val()
        for x in [tex,sph,-1 if shared else toon]:
            if x>=0:used.add(x)
        print('Mat',m[0],'tris',num//3,'tex',tex,'sph',sph,mode,'toon',shared,toon,'double',bool(flag&1),'alpha',round(dif[3],2),'memo',memo[:65])
        mats.append((m[0],tex,offset,num));offset+=num
    assert offset==ni and max(ids)<nv and ni%3==0
    for j in used:
        fn=path.parent/textures[j].replace('\\','/')
        if not fn.resolve().is_relative_to(path.parent) or not fn.is_file():print('MISSING',fn);continue
        with Image.open(fn) as p: p.verify()
        with Image.open(fn) as p: print('Texture',j,p.size,p.mode,'alpha',p.getextrema()[-1] if p.mode=='RGBA' else '-')
    bones=[];ik=0
    for j in range(val()):
        m=names();pos=vals('3f');parent=idx(bs);layer,flag=vals('iH')
        take(bs if flag&1 else 12)
        if flag&0x300:take(bs+4)
        if flag&0x400:take(12)
        if flag&0x800:take(24)
        if flag&0x2000:take(4)
        if flag&0x20:
            ik+=1;take(bs+8)
            for _ in range(val()):
                take(bs)
                if val('B'):take(24)
        bones.append((m[0],m[1],pos,parent,round(totals[j],2)))
    print('bones',len(bones),'ik',ik,'weighted',len(totals),'out of range',[k for k in totals if k<0 or k>=len(bones)])
    print('parent invalid',sum(q<-1 or q>=len(bones) for _,_,_,q,_ in bones))
    print('names',','.join(t[0] for t in bones[:86]))
    blink=[];morph=[];kinds=Counter()
    for _ in range(val()):
        m=names();panel,t,num=vals('BBi');morph.append(m[0]);kinds[t]+=1
        if m[0]=='まばたき' and t==2:
            blink=[(idx(bs),vals('3f'),vals('4f')) for _ in range(num)];continue
        if m[0]=='まばたき' and t==1:
            blink=[(vert(),vals('3f')) for z in range(num)];continue
        take(num*{0:mos+4,1:vs+12,2:bs+28,3:vs+16,4:vs+16,5:vs+16,6:vs+16,7:vs+16,8:ms+113,9:mos+4,10:rs+25}[t])
    print('morphs',len(morph),kinds,morph[:36])
    for _ in range(val()):
        names();take(1)
        for q in range(val()):take(mos if val('B') else bs)
    rigid=[];links=[]
    for _ in range(val()):
        m=names();take(bs+1+2+1+36+20);rigid.append((m[0],val('B')))
    for _ in range(val()):
        m=names();take(1+rs*2+96);links.append(m[0])
    print('physics',len(rigid),len(links),rigid[:6],'bytes left',len(b)-i)
    return verts,ids,weights,mats,bones,textures,blink
