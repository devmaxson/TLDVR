"""Recreate the fitted sock texture atlases from locally extracted material pixels.

The recipe stores the mod's own two-dimensional cloth sampling planes and
projection coordinates, not game texture pixels or renderable mesh files.
"""
import argparse
import gzip
import hashlib
import json
from pathlib import Path
import struct

import cv2
import numpy as np
from PIL import Image

HERE=Path(__file__).resolve().parent


def sha(b):return hashlib.sha256(b).hexdigest()


def original_pixels(path):
    raw=path.read_bytes()
    if raw[:2]==b'\x1f\x8b':raw=gzip.decompress(raw)
    size=struct.unpack('<ii',raw[:8])
    image=Image.frombytes('RGBA',size,raw[8:]).transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    return image, np.ascontiguousarray(np.asarray(image.convert('RGB'))[:,:,::-1])


def chart(image,rect,u,v):
    x0,x1,y0,y1=rect
    def reflect(values):return 1-abs(values%2-1)
    x=(x0+(x1-x0)*reflect(u/(x1-x0)))*(image.shape[1]-1)
    y=(y0+(y1-y0)*reflect(v/(y1-y0)))*(image.shape[0]-1)
    return cv2.remap(image,x.astype('f'),y.astype('f'),cv2.INTER_LINEAR)


def atlas(row,original):
    gear=row['gear'];fabric,pad,period=row['swatches']
    axes=np.asarray(row['projectionAxes'],dtype=row['projectionDtype'])
    angle=np.linspace(0,96,1024,dtype='f')
    level=np.linspace(0,len(axes)-1,640,dtype='f')
    x,y=np.meshgrid(angle,level)
    coords=[]
    for plane in row['samplingPlanes']:
        coords.append(cv2.remap(np.asarray(plane,dtype='f'),np.clip(x if len(coords)==0 else 96-x,0,48),y,cv2.INTER_LINEAR))
    cloth=np.where((x<=48)[:,:,None],coords[0],coords[1])
    u,v=cloth.transpose(2,0,1)/period
    p=cv2.remap(np.concatenate((axes,axes[:,:1]),1),x,y,cv2.INTER_LINEAR)
    depth=(p[:,:,0]-axes[:,:,0].min())/np.ptp(axes[:,:,0])
    height=(p[:,:,1]-axes[:,:,1].min())/np.ptp(axes[:,:,1])
    def smooth(lo,hi,a):
        t=np.clip((a-lo)/(hi-lo),0,1)
        return t*t*(3-2*t)
    base=chart(original,fabric,u,-v)
    patch=chart(original,pad,u,-v)
    reinforced=np.maximum(1-smooth(.105,.17,depth),smooth(.83,.91,depth))*(1-smooth(.18,.32,height))
    base=base*(1-reinforced[:,:,None])+patch*reinforced[:,:,None]
    cuff_color=original[int(.94*original.shape[0]),int(.35*original.shape[1])] if gear.startswith('Sock') else {
        'CottonSocks':[224,228,230],'ClimbingSocks':[175,174,166],'WoolSocks':[96,99,101]}[gear]
    cuff=smooth(.926,.939,height)
    base=base*(1-cuff[:,:,None])+np.array(cuff_color)*cuff[:,:,None]
    if gear=='CottonSocks':
        line=((height>.936)&(height<.947))|((height>.976)&(height<.987))
        base[line]=[45,41,133]
    a,b=np.meshgrid(np.linspace(0,.11,1024),np.linspace(0,.30,256))
    sole=chart(original,pad,a/period,b/period)
    canvas=np.concatenate((sole,base.astype('uint8')),axis=0)
    return Image.fromarray(np.ascontiguousarray(canvas[::-1,:,::-1]),'RGB')


def generate(direct,out,recipe):
    direct=direct.resolve();out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty output directory')
    source_index=json.loads((direct/'Textures.json').read_text('utf8'))
    output={};(out/'Data').mkdir()
    for key,row in recipe['atlases'].items():
        src=direct/source_index[row['source']]['path']
        if not src.resolve().is_relative_to(direct) or sha(src.read_bytes())!=source_index[row['source']]['sha']:
            raise ValueError('Invalid locally regenerated source texture')
        image,original=original_pixels(src)
        if sha(image.tobytes())!=row['sourcePixelSha256']:raise ValueError('Source pixel mismatch')
        result=atlas(row,original)
        if sha(result.convert('RGBA').tobytes())!=row['pixelSha256']:
            raise ValueError('Generated sock atlas pixel mismatch: '+key)
        path=out/'Data'/key;result.save(path,format='PNG',compress_level=6)
        output[key]={'path':'Data/'+key,'sha':sha(path.read_bytes())}
    (out/'Textures.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--direct',type=Path,required=True)
    parser.add_argument('--out',type=Path,required=True)
    parser.add_argument('--recipe',type=Path,default=HERE/'sock-recipe.json')
    args=parser.parse_args()
    print('Local sock atlases:',len(generate(args.direct,args.out,json.loads(args.recipe.read_text('utf8')))))


if __name__=='__main__':main()
