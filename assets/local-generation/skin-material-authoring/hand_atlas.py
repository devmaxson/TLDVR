"""Reconstruct just the baked wrist band from adjacent skin on the native hands."""
from pathlib import Path
import json
import numpy as np
from PIL import Image
import argparse
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--actor',type=Path,required=True)
parser.add_argument('--texture',type=Path,required=True)
parser.add_argument('--faces',type=Path,required=True)
parser.add_argument('--out',type=Path,required=True)
args=parser.parse_args()
with np.load(args.actor) as actor:
    data={'body_v':actor['v'],'body_uv':actor['uv'],'body_f0':actor['f0'],'bind':actor['bind']}
    bones=actor['names'].tolist()
native=np.array(Image.open(args.texture).convert('RGBA'))
h,w=native.shape[:2]
handtris=data['body_f0'][json.loads(args.faces.read_text('utf8'))]
uv=data['body_uv']*np.array([w,-h])+np.array([-.5,h-.5])
xyz=data['body_v']
dist=np.full((h,w),np.nan,dtype='f')
angle=np.zeros_like(dist)
for face in handtris:
    tri=xyz[face]
    sign=1 if tri[0,0]>0 else -1
    side='Right' if sign==1 else 'Left'
    joint,elbow=[data['bind'][bones.index(side+s),:3,3] for s in ('Hand_jnt','Elbow_jnt')]
    axis=joint-elbow;axis/=np.linalg.norm(axis)
    if ((tri-joint)@axis).min()>.09:continue
    u=np.array([sign,0.,0.]);u-=axis*(u@axis);u/=np.linalg.norm(u)
    v=np.cross(u,axis)*sign
    a,b,c=uv[face]
    mat=np.column_stack([b-a,c-a])
    if abs(np.linalg.det(mat))<1e-7:continue
    lo=np.maximum(0,np.floor(np.minimum.reduce([a,b,c])).astype(int))
    hi=np.minimum([w-1,h-1],np.ceil(np.maximum.reduce([a,b,c])).astype(int))
    yy,xx=np.mgrid[lo[1]:hi[1]+1,lo[0]:hi[0]+1]
    t=(np.stack([xx,yy],axis=-1)-a)@np.linalg.inv(mat).T
    inside=(t>=-1e-6).all(axis=-1)&(t.sum(axis=-1)<=1.000001)
    pos=tri[0]+t[inside]@(tri[1:]-tri[0])-joint
    iy,ix=yy[inside],xx[inside]
    dist[iy,ix]=pos@axis
    angle[iy,ix]=np.arctan2(pos@v,pos@u)

def angular_skin(lo,hi):
    sel=(dist>lo)&(dist<hi)
    rgb=native[sel,:3].astype(float);theta=angle[sel]
    centers=np.arange(96)*2*np.pi/96-np.pi
    out=[]
    for t in centers:
        width=.16
        while not np.any(ok:=np.abs(np.angle(np.exp(1j*(theta-t))))<width):width*=1.6
        out.append(np.median(rgb[ok],axis=0))
    return np.array(out)

near=angular_skin(-.012,.005)
far=angular_skin(.046,.057)
def smooth(a,b,x):
    t=np.clip((x-a)/(b-a),0,1);return t*t*(3-2*t)
sel=(dist>-.001)&(dist<.054)
d=dist[sel,None];a=(angle[sel]+np.pi)*96/(2*np.pi)
i=np.floor(a).astype(int)%96;k=(a-np.floor(a))[:,None]
def sample(table):return table[i]*(1-k)+table[(i+1)%96]*k
blend=smooth(.002,.052,d)
color=sample(near)*(1-blend)+sample(far)*blend
mask=smooth(-.001,.011,d)*(1-smooth(.040,.054,d))
result=native.copy()
result[sel,:3]=np.round(native[sel,:3]*(1-mask)+color*mask).astype(np.uint8)
# Extend corrected edge colors into the atlas padding for bilinear and mip samples.
changed=(np.abs(result.astype(np.int16)-native).max(axis=-1)>0)
ys,xs=np.where(changed)
box=np.s_[ys.min()-9:ys.max()+10,xs.min()-9:xs.max()+10]
tile=result[box];known=changed[box].copy();exterior=~np.isfinite(dist[box])
for step in range(5):
    sums=np.zeros((*known.shape,3));counts=np.zeros(known.shape)
    for axis in (0,1):
        for shift in [-1,1]:
            k=np.roll(known,shift,axis=axis)
            sums+=np.roll(tile[:,:,:3],shift,axis=axis)*k[:,:,None];counts+=k
    fill=exterior&(~known)&(counts>0)
    tile[fill,:3]=np.rint(sums[fill]/counts[fill,None]).astype(np.uint8)
    known|=fill
Image.fromarray(result).save(args.out/'Mackenzie_Handgelenk.png')
print('actual texels + padding', int(np.any(result!=native,axis=2).sum()),'of',w*h)
print('proximal native RGB',np.median(near,axis=0),'distal range',far.min(axis=0),far.max(axis=0))
