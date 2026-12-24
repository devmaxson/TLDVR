"""Transfer the high-frequency painted skin from the native hand at physical scale."""
import cv2
import numpy as np
from scipy.ndimage import distance_transform_edt
from scipy.spatial import cKDTree

def atlas(original,v,uv,faces,native,donor_uv,donor_faces,rim,rim_rgb):
    size=4096
    # Find a continuous interior patch from the native hand's UV occupancy.
    # Limit it to the blond/neutral skin colours to exclude seams and nail edges.
    w=native.shape[1]
    coverage=np.zeros(native.shape[:2],np.uint8)
    for tri in np.rint(donor_uv[donor_faces]*(w-1)).astype(np.int32):
        cv2.fillConvexPoly(coverage,tri,1)
    rgb=native[:,:,:3].astype(np.int16)
    safe=(coverage!=0)&(rgb.min(2)>68)&(rgb.max(2)-rgb.min(2)<60)
    distance=cv2.distanceTransform(safe.astype(np.uint8),cv2.DIST_L2,5)
    cy,cx=np.unravel_index(distance.argmax(),distance.shape)
    radius=min(116,int(distance[cy,cx]/1.5))
    assert radius>=32,(radius,cy,cx)
    patch=rgb[cy-radius:cy+radius,cx-radius:cx+radius].astype(np.float32)
    fine = patch - cv2.GaussianBlur(patch, (0, 0), 5)
    paint = cv2.GaussianBlur(patch, (0, 0), 2) - cv2.GaussianBlur(patch, (0, 0), 14)
    fine -= fine.mean((0, 1))
    paint -= paint.mean((0, 1))
    # Physical coordinates baked into the existing atlas give adjacent UV
    # islands the same colour on their shared three-dimensional edge.
    n=original.shape[0]
    xy=uv[faces]*(n-1)
    positions=np.zeros((n,n,3),np.float32);covered=np.zeros((n,n),bool)
    for q,p in zip(xy,v[faces]):
        lo=np.maximum(0,np.floor(q.min(0)).astype(int));hi=np.minimum(n-1,np.ceil(q.max(0)).astype(int))
        if np.any(hi<lo):continue
        mat=(q[1:]-q[0]).T
        if abs(np.linalg.det(mat))<1e-7:continue
        yy,xx=np.mgrid[lo[1]:hi[1]+1,lo[0]:hi[0]+1]
        b=(np.stack((xx,yy),axis=-1)-q[0])@np.linalg.inv(mat).T
        mask=(b.min(-1)>=-.001)&(b.sum(-1)<=1.001)
        x=xx[mask];y=yy[mask]
        positions[y,x]=p[0]+b[mask]@(p[1:]-p[0]);covered[y,x]=True
    nearest=distance_transform_edt(~covered,return_distances=False,return_indices=True)
    positions=positions[tuple(nearest)]
    dist,ix=cKDTree(rim).query(positions.reshape(-1,3),k=4)
    wt=1/np.maximum(.0005,dist)**2
    colour=(rim_rgb[ix]*wt[:,:,None]).sum(1)/wt.sum(1)[:,None]
    # Export the photographed hand's colour into the neighbouring skin over
    # a real forearm-length gradient. Leave skin further up the body intact.
    blend=np.clip(1-dist[:,0]/.148,0,1)
    blend=blend*blend*(3-2*blend)
    edge=np.concatenate((colour,blend[:,None]),axis=1).reshape(n,n,4).astype(np.float32)
    out=cv2.resize(original,(size,size),interpolation=cv2.INTER_CUBIC)
    # Underwear in the game's artwork is dark green-grey. Restrict the transfer
    # to light, neutral skin. Preserve the original low-frequency paint.
    rate=2650.0
    changed=0;energy=0.
    for row in range(0,size,64):
        yy,xx=np.mgrid[row:row+64,0:size].astype(np.float32)
        pos=cv2.remap(positions,(xx+.5)*n/size-.5,(yy+.5)*n/size-.5,cv2.INTER_LINEAR,borderMode=cv2.BORDER_REPLICATE)
        x,y,z=pos.transpose(2,0,1)
        u=(.83*x+.32*z+.47*y)*rate
        vv=(.81*y-.48*z+.25*x)*rate
        fine_detail = cv2.remap(fine, u, vv, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REFLECT_101)
        paint_detail = cv2.remap(paint, u, vv, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REFLECT_101)
        col=out[row:row+64,:,:3].astype(np.float32)
        mask=np.clip((col.min(2)-115)/38,0,1)*np.clip((col[:,:,0]-col[:,:,1]+5)/6,0,1)
        seam=cv2.remap(edge,(xx+.5)*n/size-.5,(yy+.5)*n/size-.5,cv2.INTER_LINEAR,borderMode=cv2.BORDER_REPLICATE)
        col+=(seam[:,:,:3]-col)*seam[:,:,3,None]*mask[:,:,None]
        # Extend the stronger hand paint only along the visible forearm.
        # The rest of the skin keeps the quieter high-frequency detail.
        near_wrist = seam[:, :, 3, None] ** .5
        delta = (fine_detail * .90 + paint_detail * (.90 * near_wrist)) * mask[:, :, None]
        out[row:row+64,:,:3]=np.clip(np.rint(col+delta),0,255).astype(np.uint8)
        changed+=int(np.count_nonzero(np.max(abs(delta),2)>.55))
        energy+=float((delta*delta).sum())
    return out,dict(width=size,donorPatch=[int(cx),int(cy),radius],donorTexelsPerCm=rate/100,
                    pixelsWithNewDetail=changed,detailEnergy=round(energy), skinBlendCm=14.8)
