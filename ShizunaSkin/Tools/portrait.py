"""Close the neutral mouth seam on the two local PMX models."""
import numpy as np

def lipshape(P,V,uv,agnes=False):
    # V is the original PMX with [-1,1,-1] axes. P is the converted position.
    # Both models use the same lip topology and a slightly offset face atlas.
    x,y,z=V.T
    ym,zm,half=(17.86274,1.23176,.16146) if agnes else (18.35959,1.02160,.15743)
    def smooth(u):
        u=np.clip(u,0,1)
        return u*u*(3-2*u)
    # Gently relax the default downturned corners. Fade into the cheeks,
    # leaving the nose, jaw and chin at their original positions.
    q=abs(x)/half
    fall=(1-smooth((q-1.08)/1.22))*(1-smooth((abs(y-ym)-.04)/.143))*smooth((z-zm+.20)/.10)
    P[:,1]+=fall*(-.00030+.00163*smooth((q-.04)/1.07))
    near=(abs(x)<half)&(abs(y-ym)<.015)&(abs(z-zm)<.076)
    atlas=1.0-(uv[:,1]%1.0)
    lip=near&(abs(atlas-.665)<.002)&(abs(uv[:,0]-.36776)<.057)
    shift=-.00016 if agnes else 0.
    # Match by source position so UV duplicates on the inner side follow.
    seams=[]
    for line in (.663802,.666004):
        unique=np.unique(V[lip&(abs(atlas-(line+shift))<.00005)],axis=0)
        assert len(unique)==9,(line,len(unique))
        seams.append(unique[np.argsort(unique[:,0])])
    ids=np.flatnonzero(near)
    for top,bottom in zip(*seams):
        a=ids[np.all(V[ids]==top,axis=1)]
        b=ids[np.all(V[ids]==bottom,axis=1)]
        P[np.r_[a,b]]=(P[a[0]]+P[b[0]])*.5
    # Let both edges meet near the middle of the painted crease so its
    # original warm color stays visible when the dark opening is closed.
    uv[lip,1]=np.floor(uv[lip,1])+1.-680.3/1024


def portrait(P, V, uv, delta, groups, agnes=False):
    """Make small expression changes in model space, without changing texture files."""
    lipshape(P, V, uv, agnes)
    # Deform every surface of the face, including its UV splits, in the same field.
    selected = ['face','face_rip','eyes','eyes_add'] if agnes else [
        'face','mouth','tooth','shiroi','eye','eyeline','eyebrow']
    idx=np.unique(np.concatenate([groups[k] for k in selected]))
    iris=np.unique(np.concatenate([groups[k] for k in (['eyes','eyes_add'] if agnes else ['eye'])]))
    def smooth(t):
        q=np.clip(t,0,1)
        return q*q*(3-2*q)
    chin=P[groups['face'],1].min()
    eye_y=P[iris,1].mean()
    def fit(p):
        x,y,z=p.T
        # Round the sharp tip locally. Keep the ear and throat contours fixed.
        low=smooth(1-(y-chin)/.042)*smooth((z-.032)/.031)
        roundness=np.exp(-(x/.016)**2)
        # Slightly relax the eye sockets, with a smooth falloff towards the temples.
        socket=(1-smooth((abs(y-eye_y)-.013)/.022))*smooth((z-.044)/.02)
        socket*=smooth(abs(x)/.016)*(1-smooth((abs(x)-.044)/.020))
        return np.column_stack([x+x*low*.049-np.sign(x)*socket*.0013,
                                y+low*(.00065+.00175*roundness),
                                z-low*.00045])
    opened=fit(P[idx])
    closed=fit(P[idx]+delta[idx])
    # Keep the same fully closed pose while relaxing the upper lids at rest.
    rest=.105 if agnes else .08
    P[idx]=opened+rest*(closed-opened)
    delta[idx]=closed-P[idx]
    # Preserve the iris curvature and the placement of the original catchlights.
    for sign in (-1,1):
        eye=iris[P[iris,0]*sign>0]
        x=P[eye,0]
        center=(x.min()+x.max())*.5
        P[eye,0]+=.048*(x-center)-sign*.00038
        P[eye,1]+=.035*(P[eye,1]-eye_y)+.00025
        # The eyeball curves away from the nose. Keep the iris above the sclera.
        P[eye,2]+=.00028-sign*.31*(P[eye,0]-x)
    assert np.isfinite(P[idx]).all() and np.isfinite(delta[idx]).all()
