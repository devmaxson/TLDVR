"""Recreate newly generated garment coverage panels from locally built body surfaces."""
import argparse
from collections import defaultdict
import gzip
import json
from pathlib import Path
import re
import struct
import numpy as np
from body_mesh import native_base
from extract_textures import file_hash,sha

HERE=Path(__file__).resolve().parent


def topology(row):
    chart=row['topology']
    if chart['mode']=='triangles':
        uv=np.asarray(chart['chart'],dtype='i4')
        if len(uv)%3:raise ValueError('Invalid generated coverage panel chart')
        tri=np.arange(len(uv),dtype='i4').reshape(-1,3)[:,[0,2,1]]
    elif chart['mode']=='authored':
        faces=np.asarray(chart['faces'],dtype='i4')
        corners=np.asarray(chart['cornerChart'],dtype='i4')
        if len(corners)!=faces.size:raise ValueError('Invalid authored panel chart')
        keys,indices=np.unique(np.column_stack((faces.ravel(),corners)),axis=0,return_inverse=True)
        uv=keys[:,1:];tri=indices.reshape(-1,3)
    else:raise ValueError('Invalid new panel topology mode')
    return uv,tri


def read_body(folder,key):
    index=json.loads((folder/'Resources.json').read_text('utf8'))
    if not re.fullmatch(r'[a-f0-9]{24}\.mesh',key):raise ValueError('Invalid body source identifier')
    data=(folder/'Data'/key).read_bytes()
    if sha(data)!=index[key]['sha']:raise ValueError('Changed local fitted body mesh')
    if data[:2]==b'\x1f\x8b':data=gzip.decompress(data)
    obj=json.loads(data)
    return {'v':np.asarray(obj['v'],dtype='d').reshape(-1,3),'n':np.asarray(obj['normals'],dtype='d').reshape(-1,3),
            'ids':np.asarray(obj['ids'],dtype='i4').reshape(-1,4),'w':np.asarray(obj['weights'],dtype='d').reshape(-1,4)}


def weight_base(body,indices,bones):
    result=[]
    for i,ids in zip(indices,bones):
        values=defaultdict(float)
        for bone,weight in zip(body['ids'][i],body['w'][i]):values[int(bone)]+=float(weight)
        result.append([values.pop(int(bone),0.) for bone in ids])
    return np.rint(np.asarray(result)*255).astype('i4')


def build(row,body):
    uv,tri=topology(row);nv=len(uv)
    indices=np.asarray(row['bodyVertices'],dtype='i4')
    if len(indices)!=nv or indices.min()<0 or indices.max()>=len(body['v']):raise ValueError('Invalid fitted body correspondence')
    positions=np.rint(body['v'][indices]*10500).astype('i4')+np.asarray(row['surfaceOffsets'],dtype='i4')
    normals=np.rint(body['n'][indices]*127).astype('i4')+np.asarray(row['normalAdjustments'],dtype='i4')
    bones=np.asarray(row['bones'],dtype='i4')
    weights=weight_base(body,indices,bones)+np.asarray(row['weightAdjustments'],dtype='i4')
    if positions.shape!=(nv,3) or positions.min()<-32768 or positions.max()>32767 or normals.shape!=(nv,3) or normals.min()<-128 or normals.max()>127:
        raise ValueError('Invalid authored fabric geometry')
    if bones.shape!=(nv,4) or weights.shape!=(nv,4) or bones.min()<0 or bones.max()>255 or weights.min()<0 or weights.max()>255:
        raise ValueError('Invalid fabric skin binding')
    buffers=[positions.astype('<i2').tobytes(),normals.astype('i1').tobytes(),uv.astype('<i4').tobytes(),
             bones.astype('u1').tobytes(),weights.astype('u1').tobytes(),tri.astype('<u4').tobytes()]
    level=row['compression']
    if level not in (6,9):raise ValueError('Invalid generated panel encoding')
    return gzip.compress(struct.pack('<iii',15201,nv,tri.size)+b''.join(buffers),compresslevel=level,mtime=0)


def generate(body,sources,recipe,out):
    body=body.resolve();sources=sources.resolve();recipe=recipe.resolve();out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty output directory')
    expected=json.loads((HERE/'required-assets.json').read_text('utf8'))
    manifest=json.loads((recipe/'index.json').read_text('utf8'))
    actor_index=json.loads((sources/'ActorSources.json').read_text('utf8'))
    output={};cache={};(out/'Data').mkdir()
    for actor,items in manifest.items():
        if actor not in ('Astrid','Mackenzie'):raise ValueError('Invalid fabric actor')
        for name in items['panels']:
            if not re.fullmatch(r'[a-f0-9]{64}\.fbmesh',name):raise ValueError('Invalid fabric panel identifier')
            row=json.loads((recipe/actor/(name+'.json')).read_text('utf8'))
            source=row['source']
            if source not in cache:
                if source==actor:
                    ref=actor_index[actor];path=sources/ref['path']
                    if not path.resolve().is_relative_to(sources) or path.is_symlink() or file_hash(path)!=ref['sha256']:
                        raise ValueError('Changed local actor source')
                    with np.load(path) as file:cache[source]=native_base(file,items['rigNames'])
                else:cache[source]=read_body(body,source)
            data=build(row,cache[source])
            if sha(data)!=expected[name]['sha256']:raise ValueError('Fabric panel identity mismatch: '+name)
            (out/'Data'/name).write_bytes(data)
            output[name]={'path':'Data/'+name,'sha':sha(data)}
    (out/'Resources.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--body',type=Path,required=True)
    parser.add_argument('--sources',type=Path,required=True)
    parser.add_argument('--recipe',type=Path,default=HERE/'panel-recipes')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally recreated authored fabric panels:',len(generate(args.body,args.sources,args.recipe,args.out)))


if __name__=='__main__':main()
