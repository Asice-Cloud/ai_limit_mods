"""Set a relaxed standing drape for the c49 costume before exporting its rest mesh."""
import numpy as np


def _smooth(x):
    u = np.clip(x, 0., 1.)
    return u*u*(3.-2.*u)


def _skirt(p):
    # Work in scaled PMX coordinates. Keep each panel's original flare,
    # including the split at the back, and turn the excess train length
    # backwards as the hem approaches the floor.
    x,y,z=p.T
    rear=_smooth((.08-z)/.52)
    height=np.interp(y,[-.30,-.15,0.,.15,.30,.50,.70,.90],
                       [.042,.095,.152,.22,.34,.54,.756,.956])
    height-=.066*(1.-rear)*_smooth((.67-y)/.50)
    z=z-.142*rear*_smooth((.16-y)/.55)
    # Keep the upper side panels just inside the hands on Arrisa's rig.
    # Taper the very top of the back panel away from the ends of the hair.
    hands=_smooth((y-.54)/.26)*_smooth((.94-y)/.09)
    x=x*(1.-.145*hands*_smooth((.26-abs(z))/.18))
    z=z+.042*_smooth((-z-.14)/.15)*_smooth((y-.47)/.23)*_smooth((.92-y)/.13)
    return np.column_stack((x,height,z))


def _ribbons(p):
    x,y,z = p.T
    side = np.sign(x)
    # Work in a local frame along each ribbon and progressively bend its
    # centerline down. Integrate unit tangents to preserve length and trim.
    a = .62
    dx,dy = np.abs(x)-.106, 1.169-y
    t = np.cos(a)*dx+np.sin(a)*dy
    q = -np.sin(a)*dx+np.cos(a)*dy
    grid = np.linspace(0., .8, 501)
    def tilt(s):
        # Keep the shoulder attachment and swing the tips clear of the skirt.
        return a+.77*_smooth(s/.405)-.49*_smooth((s-.14)/.30)
    angle = tilt(grid)
    def integral(f):
        values = np.r_[0., np.cumsum((f[:-1]+f[1:])*.5*grid[1])]
        return np.interp(t,grid,values)
    xn = .106+integral(np.cos(angle))-q*np.sin(tilt(t))
    yn = 1.169-integral(np.sin(angle))-q*np.cos(tilt(t))
    zn = z-.118*_smooth((t-.29)/.39)
    return np.column_stack((np.where(t>0,side*xn,x),np.where(t>0,yn,y),zn))


def drape(P,V,N,rows,weights):
    """Move the layered skirt, trim and streamers together, leaving the rig intact."""
    skirt = np.array([any(302<=k<=535 for k,w in weights[j]) for j in rows])
    ribbons = np.array([any(159<=k<=163 or 172<=k<=176 for k,w in weights[j]) for j in rows])
    # The rest of the body follows the game rig. Fade into that fit at
    # the waist, below the shared seam, with no change to its vertices.
    hem=V[skirt]*.075
    amount=_smooth((.92-hem[:,1])/.05)[:,None]
    for mask, warp, p, mix in ((skirt,_skirt,hem,amount),(ribbons,_ribbons,P[ribbons],1.)):
        # The inverse transpose keeps lining normals opposed to the outside.
        h = 1e-5
        jt = np.stack([(warp(p+e)-warp(p-e))/(2*h) for e in np.eye(3)*h],axis=1)
        jt=np.eye(3)+np.asarray(mix)[...,None]*(jt-np.eye(3))
        normals = np.linalg.solve(jt,N[mask,:,None])[:,:,0]
        N[mask] = normals/np.linalg.norm(normals,axis=1)[:,None]
        P[mask] = P[mask]+mix*(warp(p)-P[mask])
    np.testing.assert_allclose(np.ptp(P[skirt,0]),np.ptp(hem[:,0]),atol=1e-6)
    assert .03 < P[skirt,1].min() < .055
