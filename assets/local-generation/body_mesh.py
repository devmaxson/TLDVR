"""Rebuild the mod's authored body anatomy and its native hand/neck correspondences.

Native vertices, original skin weights and matched face topology come from the
locally extracted actor. The recipe contains authored anatomy, UV chart, fitted
adjustments, reduced rig mappings and the clothing-specific face selections.
"""
import argparse
from collections import defaultdict
import gzip
import json
from pathlib import Path
import re

import numpy as np
from extract_textures import file_hash,sha

HERE=Path(__file__).resolve().parent


def native_base(file,rig_names):
    names=list(file['names']);parents=list(file['parents']);lookup={name:i for i,name in enumerate(names)}
    rig={name:i for i,name in enumerate(rig_names)}
    bone_lookup=[]
    for name in names:
        visited=set()
        while name not in rig and name in lookup and name not in visited:
            visited.add(name);name=parents[lookup[name]]
        bone_lookup.append(rig.get(name,0))
    return {'v':np.asarray(file['v'],dtype='d'),'n':np.asarray(file['normals'],dtype='d')[:,:3],
            'ids':np.asarray(bone_lookup,dtype='i4')[file['ids']], 'w':np.asarray(file['weights'],dtype='d'),
            'f':np.vstack([file[k] for k in file.files if k.startswith('f')])}


def base_weights(native,index,ids):
    values=defaultdict(float)
    for bone,weight in zip(native['ids'][index],native['w'][index]):values[int(bone)]+=float(weight)
    return np.asarray([values.pop(int(bone),0.) for bone in ids],dtype='d')


def add_edit(base,delta,correction,integers,negative_zeros):
    result=np.asarray(base,dtype='d')+np.asarray(delta,dtype='d')
    for i,offset in correction:result[i]+=offset
    if not np.isfinite(result).all():raise ValueError('Invalid native body fit')
    values=result.tolist()
    for i in integers:
        if values[i]!=int(values[i]):raise ValueError('Invalid integral body coordinate')
        values[i]=int(values[i])
    for i in negative_zeros:
        if values[i]!=0:raise ValueError('Invalid body signed zero')
        values[i]=-0.0
    return values


def decode_vertex(row,native):
    if 'native' not in row:return row['v'],row['uv'],row['n'],row['ids'],row['w']
    i=row['native']
    if not 0<=i<len(native['v']):raise ValueError('Invalid local body source vertex')
    bases={'v':native['v'][i],'n':native['n'][i],'w':base_weights(native,i,row['ids'])}
    values={}
    for field in ('v','n','w'):
        delta,rem,ints,zeros=row[field]
        values[field]=add_edit(bases[field],delta,rem,ints,zeros)
    return values['v'],row['uv'],values['n'],row['ids'],values['w']


def build(model,definitions,native):
    selected=model['vertices']
    if not selected or min(selected)<0 or max(selected)>=len(definitions):raise ValueError('Invalid body vertex selection')
    data={name:[] for name in ('v','uv','normals','ids','weights')}
    for i in selected:
        for field,value in zip(data,definitions[i]):data[field].extend(value)
    inverse=defaultdict(list)
    for source,target in model['nativeCorrespondence']:
        if not 0<=source<len(native['v']) or not 0<=target<len(selected):raise ValueError('Invalid native body correspondence')
        inverse[source].append(target)
    tri=[]
    for item in model['faces']:
        if item[0]==-1:
            if len(item)!=4 or min(item[1:])<0 or max(item[1:])>=len(selected):raise ValueError('Invalid authored body face')
            tri.extend(item[1:]);continue
        face,one,two,three,a,b,c=item
        if not 0<=face<len(native['f']) or sorted((one,two,three))!=[0,1,2]:raise ValueError('Invalid native actor face reference')
        for corner,slot in ((one,a),(two,b),(three,c)):
            matches=inverse[native['f'][face,corner]]
            if not 0<=slot<len(matches):raise ValueError('Invalid native actor corner correspondence')
            tri.append(matches[slot])
    if len(model['source'])!=len(selected):raise ValueError('Invalid authored body source-index list')
    hand=[]
    for face in model['handFaces']:
        if not 0<=face<len(tri)//3:raise ValueError('Invalid body hand face selection')
        hand.extend(tri[face*3:face*3+3])
    data.update(tri=tri,source=model['source'],handTriangles=hand)
    level=model['compression']
    if level not in range(1,10):raise ValueError('Invalid body geometry encoding')
    return gzip.compress(json.dumps(data,separators=(',',':'),ensure_ascii=False).encode('utf8'),compresslevel=level,mtime=0)


def generate(sources,recipe,out):
    sources=sources.resolve();recipe=recipe.resolve();out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty output directory')
    expected=json.loads((HERE/'required-assets.json').read_text('utf8'))
    index=json.loads((sources/'ActorSources.json').read_text('utf8'))
    manifest=json.loads((recipe/'index.json').read_text('utf8'))
    output={};(out/'Data').mkdir()
    for actor,row in manifest.items():
        if actor not in ('Astrid','Mackenzie'):raise ValueError('Invalid body actor')
        source=sources/index[actor]['path']
        if not source.resolve().is_relative_to(sources) or source.is_symlink() or file_hash(source)!=index[actor]['sha256']:
            raise ValueError('Changed local actor source')
        with np.load(source) as file:native=native_base(file,row['rigNames'])
        vertices=json.loads((recipe/actor/'vertices.json').read_text('utf8'))
        definitions=[decode_vertex(vertex,native) for vertex in vertices]
        for key in row['models']:
            if not re.fullmatch(r'[a-f0-9]{24}\.mesh',key):raise ValueError('Invalid body model identifier')
            model=json.loads((recipe/actor/(key+'.json')).read_text('utf8'))
            raw=build(model,definitions,native)
            if sha(raw)!=expected[key]['sha256']:raise ValueError('Body model identity mismatch: '+key)
            (out/'Data'/key).write_bytes(raw)
            output[key]={'path':'Data/'+key,'sha':sha(raw)}
    (out/'Resources.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--sources',type=Path,required=True)
    parser.add_argument('--recipe',type=Path,default=HERE/'body-recipes')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally recreated authored body variants:',len(generate(args.sources,args.recipe,args.out)))


if __name__=='__main__':main()
