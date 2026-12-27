"""Generate the DeskPlanner mesh from the official, uncoloured Repka Pi 5 STL.

Python 3 + NumPy. Run from anywhere with the downloaded STL as argument.
Reference drawing, renders and source https://repka-pi.ru/docs/136
https://download.repka-pi.ru/repka-drawing/Repka-5-RK3588.stl
The source-specific colour map must be reviewed if the mechanical model changes.
"""
from pathlib import Path
import hashlib
import sys
import struct
import numpy as np


def shells(tri):
    # Find disconnected shells of the original CAD export at micron precision.
    q=np.rint(tri.reshape(-1,3)*1000).astype(np.int64)
    keys=(q[:,0]<<40)+(q[:,1]<<20)+q[:,2]
    _,ix,inv=np.unique(keys,return_index=True,return_inverse=True)
    vv=tri.reshape(-1,3)[ix]
    ids=inv.astype(np.int32).reshape(-1,3)
    g=np.arange(len(vv),dtype=np.int32)
    for _ in range(35):
        a=g[ids]
        if np.all(a==a[:,:1]):break
        for i in [0,1,2]: np.minimum.at(g,a[:,i],a.min(1))
        g=g[g[g]]
    _,group,count=np.unique(g[ids[:,0]],return_inverse=True,return_counts=True)
    group=group.ravel()
    lo=np.full((len(count),3),np.inf)
    hi=-lo
    np.minimum.at(lo,group,tri.min(1))
    np.maximum.at(hi,group,tri.max(1))
    assert len(count) == 3873
    return vv, ids, group, lo, hi


def simplify(vv,ids,group,lo,hi):
    # Keep microelectronics distinct. A finer grid is used for large parts and
    # their thin silhouettes, e.g. the edges of the HDMI socket and the fins.
    major = np.max(hi-lo,axis=1) > 3
    step = np.where(major[group],.145,.355)
    cell = np.empty(len(vv))
    cell[ids] = step[:,None]
    grid=np.rint(vv/cell[:,None]).astype(np.int64)
    owner=np.empty(len(vv),dtype=np.int64)
    owner[ids]=group[:,None]
    keys=(owner<<40)+(grid[:,0]<<26)+(grid[:,1]<<13)+grid[:,2]
    _,q,n=np.unique(keys,return_inverse=True,return_counts=True)
    q=q.ravel()
    remap=q[ids]
    valid=np.all(remap!=remap[:,[1,2,0]],axis=1)
    centers=np.stack([np.bincount(q,weights=v)/n for v in vv.T],axis=1)
    mapped=centers[remap[valid]]
    norm=np.cross(mapped[:,1]-mapped[:,0],mapped[:,2]-mapped[:,0])
    area=np.linalg.norm(norm,axis=1)
    keep=area>1e-6
    return mapped[keep], (norm[keep]/area[keep,None]), group[valid][keep]


def colour(t,g,lo,hi):
    # IDs are connected shells sorted by their leftmost original vertex.
    solder,metal,gold,ink,ivory=0x9ca8a7,0xc3cdd1,0xe3b956,0x15191e,0xe5e4d8
    w,d,h=(hi-lo).T
    c=np.full(len(lo),solder)
    c[(w>.41)&(d>.41)] = 0xb18a51
    c[(w>.8)&(d>.8)] = 0x383c43
    c[(w>1.3)&(d>1.3)] = 0x252731
    c[(h>10)&(w<1)] = gold
    c[[0,3,7,108,119,138,340,3473,682,683,2548]]=ink
    c[[1,8,133,844,3645,3768,3779]]=metal
    c[[528,1714,3537]]=ivory
    c[[39,3499,3783]]=gold
    c[[1549,3224,987,234,401,878]]=0x31343b
    c[2]=0x1b242c
    c[179]=0xb9b181
    c[3781]=0x1470b6
    c[[209,981]]=0x232933
    c[3865:3871]=0x879498
    c[3871]=0x54dc84
    c[3872]=0xf4d742
    rgb=c[g]
    x,y,z=t.mean(1).T
    # Plastic inserts inside the metal jack housings.
    rgb[(g==3645)&(x>34)&(z<19.9)&(z>7)&(abs(y+18.48)<7.3)]=ink
    rgb[(g==3768)&(x>33)&(abs(y-18.37)<5.9)&
        ((abs(z-19.96)<1.02)|(abs(z-11.48)<1.02))]=0xf28532
    rgb[(g==133)&(z>6.9)&(z<9.3)&(abs(x+30)<3.7)]=ink
    rgb[(g==844)&(z>6.9)&(z<11.15)&(abs(x+9.5)<6.5)]=ink
    rgb[(g==2548)&(z>11.26)&(y<-25.6)]=0xc4b887
    # Anodised heat sink ribs should remain distinguishable at phone scale.
    rib=(g==981)|(g==209)
    rgb[rib&(z>18.35)]=0x4d565f
    rgb[rib&(z<11)]=0x13181e
    return rgb


def silkscreen(t,n,c):
    # The untextured STL omits the plated annuli and printed legends. These
    # planar overlays follow the drawing, leaving the underlying CAD intact.
    faces, paint = [], []
    def quad(a,b,d,e,rgb):
        faces.extend([[a,b,d],[a,d,e]])
        paint.extend([rgb,rgb])

    for x in (-38.,20.):
        for y in (-25.,24.):
            for a,b in zip(np.arange(32),np.arange(1,33)):
                def ring(i,r):
                    u=i*np.pi/16
                    return (x+r*np.cos(u),y+r*np.sin(u),6.535)
                quad(ring(a,1.77),ring(a,3.18),ring(b,3.18),ring(b,1.77),0xe5bd54)

    def stripe(x,y,w,h,ink=0xe6e9e6):
        z=6.548
        quad((x,y,z),(x+w,y,z),(x+w,y+h,z),(x,y+h,z),ink)

    # Seven scan lines per glyph are enough for the 2 mm ink on the PCB.
    glyph={
        'R':[30,17,17,30,20,18,17], 'e':[0,0,14,17,31,16,15],
        'p':[0,30,17,17,30,16,16], 'k':[16,16,18,20,24,20,18],
        'a':[0,0,14,1,15,17,15], 'P':[30,17,17,30,16,16,16],
        'i':[4,0,12,4,4,4,14], '5':[31,16,30,1,1,17,14],
        'H':[17,17,17,31,17,17,17], 'D':[30,17,17,17,17,17,30],
        'M':[17,27,21,21,17,17,17], 'I':[31,4,4,4,4,4,31],
    }
    def label(x,y,s,txt):
        for ch in txt:
            if ch==' ':
                x+=s*3
                continue
            for row,mask in enumerate(glyph[ch]):
                for col in range(5):
                    if mask & (16>>col):
                        stripe(x+col*s,y+(6-row)*s,s,s)
            x+=6*s
    label(16.48,7.88,.234,'Repka Pi 5')
    label(-15.9,-17.35,.17,'HDMI')
    for y in (-5.85,7.2):
        stripe(-29.15,y,16.9,.13)
    for x in (-29.15,-12.38):
        stripe(x,-5.85,.13,13.05)

    return (np.concatenate((t,np.array(faces))),
            np.concatenate((n,np.tile([0.,0.,1.],(len(faces),1)))),
            np.concatenate((c,np.asarray(paint))))


def save(path,t,n,c):
    # STL is right-handed and Z-up. Switching Y and Z also reverses winding.
    # Convert once to Unity metres, one interleaved buffer and one index buffer.
    lo,hi=t.min((0,1)),t.max((0,1))
    print("Bounds (mm)",lo,hi)
    assert np.allclose(hi-lo,[88.78,58,20.625],atol=.06)
    center=(lo+hi)*.5
    center[2]=lo[2]
    t=((t-center)*.001)[:,:,(0,2,1)]
    n=n[:,(0,2,1)]
    v=np.empty(t.shape[:2],dtype=[('p','<3f4'),('n','4i1'),('c','<u4')])
    v['p']=t
    v['n'][:,:,:3]=np.rint(n[:,None,:]*127)
    v['n'][:,:,3]=0
    v['c']=(0xff000000|((c&255)<<16)|(c&0xff00)|(c>>16))[:,None]
    _,ix,index=np.unique(v.view('V20').ravel(),return_index=True,return_inverse=True)
    # Keep triangles in STL order, with vertices in first-use order.
    order=np.argsort(ix)
    vertices=v.ravel()[ix[order]]
    indices=np.argsort(order)[index.ravel().reshape(-1,3)[:,(0,2,1)]].astype('<u4')
    assert vertices.dtype.itemsize==20 and indices.max()<len(vertices)
    assert (np.cross(t[:,2]-t[:,0],t[:,1]-t[:,0])*n).sum(1).min()>0
    with path.open('wb') as f:
        f.write(struct.pack('<4sII',b'RP5A',len(vertices),indices.size))
        vertices.tofile(f)
        indices.tofile(f)
    print("Vertices",len(vertices),"triangles",len(indices),"bytes",path.stat().st_size)


if __name__ == '__main__':
    source = Path(sys.argv[1])
    target = Path(__file__).resolve().parents[1]/'Assets/DeskPlanner/Resources/RepkaPi5.bytes'
    expected='2de140b3a2d61459f21f6250b632d556d2f2747fceeaf8390f6b43c96afc0c3d'
    if hashlib.sha256(source.read_bytes()).hexdigest()!=expected:
        raise ValueError('Different STL revision, please check part IDs and port positions')
    stl=np.memmap(source,mode='r',dtype=[('n','<3f4'),('v','<f4',(3,3)),('attr','<u2')],offset=84)
    vv,ids,group,lo,hi=shells(stl['v'])
    t,n,g=simplify(vv,ids,group,lo,hi)
    save(target,*silkscreen(t,n,colour(t,g,lo,hi)))
