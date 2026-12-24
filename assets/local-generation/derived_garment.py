"""Apply outfit-specific edits to an already locally recreated fitted garment."""
import argparse
from collections import defaultdict
import gzip
import json
from pathlib import Path
import re
import struct
import numpy as np
from extract_textures import sha
from fabric_panels import weight_base

HERE=Path(__file__).resolve().parent


def load_local(folder,key):
    index=json.loads((folder/'Resources.json').read_text('utf8'))
    if not re.fullmatch(r'[A-Za-z0-9._-]+\.mesh',key):raise ValueError('Invalid fitted garment source')
    raw=(folder/'Data'/key).read_bytes()
    if sha(raw)!=index[key]['sha']:raise ValueError('Changed locally fitted garment')
    if raw[:2]==b'\x1f\x8b':raw=gzip.decompress(raw)
    data=json.loads(raw)
    return {'v':np.asarray(data['v'],dtype='d').reshape(-1,3),'n':np.asarray(data['normals'],dtype='d').reshape(-1,3),
            'uv':np.asarray(data['uv'],dtype='d').reshape(-1,2),'ids':np.asarray(data['ids'],dtype='i4').reshape(-1,4),
            'w':np.asarray(data['weights'],dtype='d').reshape(-1,4),'f':np.asarray(data['tri'],dtype='i4').reshape(-1,3)}


def build(row,source):
    vertices=np.asarray(row['sourceVertices'],dtype='i4')
    if not len(vertices) or vertices.min()<0 or vertices.max()>=len(source['v']):raise ValueError('Invalid local garment correspondence')
    nv=len(vertices)
    base=source['v'][vertices]
    pos=np.rint(base*10500).astype('i4')+np.asarray(row['fitOffsets'],dtype='i4')
    norm=np.rint(source['n'][vertices]*127).astype('i4')+np.asarray(row['normalAdjustments'],dtype='i4')
    uv=np.rint(source['uv'][vertices]*65535).astype('i4')+np.asarray(row['chartAdjustments'],dtype='i4')
    ids=np.asarray(row['bones'],dtype='i4')
    weights=weight_base(source,vertices,ids)+np.asarray(row['weightAdjustments'],dtype='i4')
    if pos.shape!=(nv,3) or pos.min()<-32768 or pos.max()>32767 or norm.shape!=(nv,3) or norm.min()<-128 or norm.max()>127:
        raise ValueError('Invalid outfit fit')
    if ids.shape!=(nv,4) or weights.shape!=(nv,4) or ids.min()<0 or ids.max()>255 or weights.min()<0 or weights.max()>255:
        raise ValueError('Invalid outfit skin binding')
    inverse=defaultdict(list)
    for i,base in enumerate(vertices):inverse[int(base)].append(i)
    for base,target in row.get('faceAliases',[]):
        if not 0<=base<len(source['v']) or not 0<=target<nv:raise ValueError('Invalid fitted face alias')
        if target not in inverse[base]:inverse[base].append(target)
    for targets in inverse.values():targets.sort()
    triangles=[]
    for face in row['faces']:
        if face[0]==-1:
            if len(face)!=4 or min(face[1:])<0 or max(face[1:])>=nv:raise ValueError('Invalid authored fitted surface')
            triangles.extend(face[1:]);continue
        index,a,b,c,x,y,z=face
        if not 0<=index<len(source['f']) or sorted((a,b,c))!=[0,1,2]:raise ValueError('Invalid local source face reference')
        for corner,slot in ((a,x),(b,y),(c,z)):
            values=inverse[int(source['f'][index,corner])]
            if not 0<=slot<len(values):raise ValueError('Invalid source garment corner correspondence')
            triangles.append(values[slot])
    if len(triangles)%3:raise ValueError('Invalid fitted triangle list')
    buffers=[pos.astype('<i2').tobytes(),norm.astype('i1').tobytes(),uv.astype('<i4').tobytes(),ids.astype('u1').tobytes(),
             weights.astype('u1').tobytes(),np.asarray(triangles,dtype='<u4').tobytes()]
    compression=row['compression']
    if compression not in (6,9):raise ValueError('Invalid fitted garment encoding')
    return gzip.compress(struct.pack('<iii',15201,nv,len(triangles))+b''.join(buffers),compresslevel=compression,mtime=0)


def generate(folders,recipe,out):
    out=out.resolve();recipe=recipe.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty output directory')
    expected=json.loads((HERE/'required-assets.json').read_text('utf8'))
    available={}
    for folder in folders:
        for key in json.loads((folder/'Resources.json').read_text('utf8')):available[key]=folder
    manifest=json.loads((recipe/'index.json').read_text('utf8'))
    output={};cache={};(out/'Data').mkdir()
    for actor,items in manifest.items():
        if actor not in ('Astrid','Mackenzie'):raise ValueError('Invalid garment actor')
        for key in items:
            if not re.fullmatch(r'[a-f0-9]{64}\.fbmesh',key):raise ValueError('Invalid outfit mesh identifier')
            row=json.loads((recipe/actor/(key+'.json')).read_text('utf8'));source=row['source']
            if source not in cache:cache[source]=load_local(available[source],source)
            data=build(row,cache[source])
            if sha(data)!=expected[key]['sha256']:raise ValueError('Outfit mesh identity mismatch: '+key)
            (out/'Data'/key).write_bytes(data);output[key]={'path':'Data/'+key,'sha':sha(data)}
    (out/'Resources.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--fitted',type=Path,action='append',required=True)
    parser.add_argument('--recipe',type=Path,default=HERE/'derived-garment-recipes')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally recreated outfit-specific garment fits:',len(generate(args.fitted,args.recipe,args.out)))


if __name__=='__main__':main()
