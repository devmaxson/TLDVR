"""Rebuild the fitted head-shadow surface using the player's native actor mesh."""
import argparse
from collections import defaultdict
import gzip
import json
from pathlib import Path
import numpy as np
from extract_textures import file_hash,sha

HERE=Path(__file__).resolve().parent


def build(row,source):
    with np.load(source) as file:
        v=np.asarray(file['v'],dtype='d');faces=np.vstack([file[k] for k in file.files if k.startswith('f')])
    native=np.asarray(row['nativeVertices'],dtype='i4')
    if native.ndim!=1 or native.min()<0 or native.max()>=len(v):raise ValueError('Invalid native head vertex correspondence')
    pos=(v[native]+np.asarray(row['headFitOffsets'],dtype='d')).ravel()
    for i,correction in row['positionRemainders']:pos[i]+=correction
    if not np.isfinite(pos).all():raise ValueError('Invalid head shadow fit')
    points=pos.tolist()
    for i in row['negativeZeros']:
        if points[i]!=0:raise ValueError('Invalid fitted coordinate signed zero')
        points[i]=-0.0
    identity=[tuple(point) for point in v];inverse=defaultdict(list)
    for index,source in enumerate(native):inverse[identity[source]].append(index)
    tri=[];edits=0
    for item in row['nativeFaces']:
        if item[0]==-1:
            if len(item)!=4 or min(item[1:])<0 or max(item[1:])>=len(native):raise ValueError('Invalid fitted head face')
            tri.extend(item[1:]);edits+=1;continue
        face,one,two,three,a,b,c=item
        if not 0<=face<len(faces) or sorted((one,two,three))!=[0,1,2]:raise ValueError('Invalid native head face reference')
        for index,slot in ((one,a),(two,b),(three,c)):
            matches=inverse[identity[faces[face,index]]]
            if not 0<=slot<len(matches):raise ValueError('Invalid native head corner correspondence')
            tri.append(matches[slot])
    if edits!=row['editedFaceCount'] or edits>.1*len(row['nativeFaces']):raise ValueError('Unexpected head topology edits')
    raw=json.dumps({'v':points,'tri':tri},separators=(',',':'),ensure_ascii=False).encode('utf8')
    level=row['compression']
    if level not in range(1,10):raise ValueError('Invalid head geometry encoding')
    return gzip.compress(raw,compresslevel=level,mtime=0)


def generate(sources,recipe,out):
    sources=sources.resolve();out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty output directory')
    expected=json.loads((HERE/'required-assets.json').read_text('utf8'))
    index=json.loads((sources/'ActorSources.json').read_text('utf8'))
    output={};(out/'Data').mkdir()
    for actor,row in recipe.items():
        if actor not in ('Astrid','Mackenzie'):raise ValueError('Invalid actor identity')
        source=sources/index[actor]['path']
        if not source.resolve().is_relative_to(sources) or source.is_symlink() or file_hash(source)!=index[actor]['sha256']:
            raise ValueError('Changed local actor source')
        data=build(row,source);key=actor+'.head-shadow.json'
        if sha(data)!=expected[key]['sha256']:raise ValueError('Head shadow identity mismatch: '+actor)
        (out/'Data'/key).write_bytes(data)
        output[key]={'path':'Data/'+key,'sha':sha(data)}
    (out/'Resources.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--sources',type=Path,required=True)
    parser.add_argument('--recipe',type=Path,default=HERE/'head-shadow-recipe.json')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally recreated head shadow meshes:',len(generate(args.sources,json.loads(args.recipe.read_text('utf8')),args.out)))


if __name__=='__main__':main()
