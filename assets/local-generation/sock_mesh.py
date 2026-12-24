"""Build the mod's custom 38-by-96 stocking surfaces and UV charts.

Each stocking was remeshed by the mod's wardrobe fitting pipeline. The shape
recipe holds the new fitted grid, own skeletal weights and planar sole chart.
The original inventory mesh's vertices, triangle indices and UV chart are absent.
"""
import argparse
import gzip
import json
from pathlib import Path
import re
import struct

import numpy as np
from extract_textures import sha

HERE=Path(__file__).resolve().parent
ROWS=38
WIDTH=96


def topology_chart():
    faces=[];charts=[]
    for side in (1,-1):
        start=0 if side==1 else ROWS*WIDTH+1
        cap=start+ROWS*WIDTH
        for j in range(WIDTH):
            k=(j+1)%WIDTH
            faces.append((cap,start+k,start+j) if side==1 else (cap,start+j,start+k))
            charts.append([(0,0)]*3)
        for i in range(ROWS-1):
            for j in range(WIDTH):
                k=(j+1)%WIDTH;base=start+i*WIDTH
                quad=(base+j,base+k,base+WIDTH+k,base+WIDTH+j)
                colors=((j/WIDTH,.111+.888*i/(ROWS-1)),((j+1)/WIDTH,.111+.888*i/(ROWS-1)),
                        ((j+1)/WIDTH,.111+.888*(i+1)/(ROWS-1)),(j/WIDTH,.111+.888*(i+1)/(ROWS-1)))
                for face in ((0,1,2),(0,2,3)) if side==1 else ((0,2,1),(0,3,2)):
                    faces.append([quad[x] for x in face]);charts.append([colors[x] for x in face])
    triangles=np.asarray(faces,dtype='i4')[:,[0,2,1]]
    uv=np.asarray(charts,dtype='f')[:,[0,2,1]].copy()
    uv[:,:,1]=(256.5+(uv[:,:,1]-.111)/.888*638.0)/896.
    uv=np.rint(uv*65535).astype('i4')
    return triangles,uv


def build(row):
    faces,uv=topology_chart()
    cap=np.r_[np.arange(WIDTH),np.arange(len(faces)//2,len(faces)//2+WIDTH)]
    uv[cap]=np.asarray(row['soleUv'],dtype='i4')
    keys,indices=np.unique(np.column_stack((faces.ravel(),uv.reshape(-1,2))),axis=0,return_inverse=True)
    members=keys[:,0]
    grid=np.asarray(row['fittedGrid'],dtype='i4')
    if grid.shape!=(2*(ROWS*WIDTH+1),14):raise ValueError('Invalid fitted stocking grid')
    pos=grid[:,:3];norm=grid[:,3:6];bones=grid[:,6:10];weights=grid[:,10:14]
    if pos.min()<-32768 or pos.max()>32767 or norm.min()<-128 or norm.max()>127 or bones.min()<0 or bones.max()>255 or weights.min()<0 or weights.max()>255:
        raise ValueError('Invalid fitted stocking values')
    buffers=[pos[members].astype('<i2').tobytes(),norm[members].astype('i1').tobytes(),keys[:,1:].astype('<i4').tobytes(),
             bones[members].astype('u1').tobytes(),weights[members].astype('u1').tobytes(),indices.astype('<u4').tobytes()]
    if row['compression'] not in (6,9):raise ValueError('Invalid stocking encoding')
    return gzip.compress(struct.pack('<iii',15201,len(keys),len(indices))+b''.join(buffers),compresslevel=row['compression'],mtime=0)


def generate(recipe,out):
    out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty output directory')
    expected=json.loads((HERE/'required-assets.json').read_text('utf8'))
    output={};(out/'Data').mkdir()
    for key,row in recipe.items():
        if not re.fullmatch(r'[a-f0-9]{64}\.fbmesh',key):raise ValueError('Invalid fitted mesh identifier')
        data=build(row)
        if sha(data)!=expected[key]['sha256']:raise ValueError('Stocking mesh identity mismatch: '+key)
        (out/'Data'/key).write_bytes(data)
        output[key]={'path':'Data/'+key,'sha':sha(data)}
    (out/'Resources.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--recipe',type=Path,default=HERE/'sock-mesh-recipe.json')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally built authored stocking meshes:',len(generate(json.loads(args.recipe.read_text('utf8')),args.out)))


if __name__=='__main__':main()
