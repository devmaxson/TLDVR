"""Recreate collar cuts and the fitted W001 surfaces from local predecessor garments."""
import argparse
from collections import defaultdict
import gzip
import json
from pathlib import Path
import re
import numpy as np
from derived_garment import load_local
from extract_textures import sha
from mixed_garment import apply,weight_base

HERE=Path(__file__).resolve().parent


def build(row,source):
    vertices=np.asarray(row['sourceVertices'],dtype='i4')
    if not len(vertices) or vertices.min()<0 or vertices.max()>=len(source['v']):raise ValueError('Invalid fitted source correspondence')
    nv=len(vertices);bones=np.asarray(row['bones'],dtype='i4').reshape(-1,4)
    pos=apply(source['v'][vertices],row['fitOffsets'])
    uv=apply(source['uv'][vertices],row['chartAdjustments'])
    normals=apply(source['n'][vertices],row['normalAdjustments'])
    weights=apply(weight_base(source['ids'][vertices],source['w'][vertices],bones),row['weightAdjustments'])
    if row['topology']=='expanded':
        if nv%3:raise ValueError('Invalid authored expanded geometry')
        tri=list(range(nv))
    elif row['topology']=='cut':
        inverse=defaultdict(list)
        for i,base in enumerate(vertices):inverse[int(base)].append(i)
        for base,target in row.get('faceAliases',[]):
            if target not in inverse[base]:inverse[base].append(target)
        for values in inverse.values():values.sort()
        tri=[]
        for item in row['faces']:
            if item[0]==-1:
                if len(item)!=4 or min(item[1:])<0 or max(item[1:])>=nv:raise ValueError('Invalid authored collar triangle')
                tri.extend(item[1:]);continue
            face,a,b,c,x,y,z=item
            if not 0<=face<len(source['f']) or sorted((a,b,c))!=[0,1,2]:raise ValueError('Invalid local collar source face')
            for corner,slot in ((a,x),(b,y),(c,z)):
                matches=inverse[int(source['f'][face,corner])]
                if not 0<=slot<len(matches):raise ValueError('Invalid local collar corner mapping')
                tri.append(matches[slot])
    else:raise ValueError('Invalid local fitted surface type')
    values={'v':pos,'uv':uv,'normals':normals,'ids':bones.ravel().tolist(),'weights':weights,'tri':tri}
    if 'sourceIndices' in row:values.update(source=row['sourceIndices'],handTriangles=[])
    data={name:values[name] for name in row['fieldOrder']}
    compression=row['compression']
    if compression not in range(1,10):raise ValueError('Invalid fitted mesh encoding')
    return gzip.compress(json.dumps(data,separators=(',',':'),ensure_ascii=False).encode('utf8'),compresslevel=compression,mtime=0)


def generate(folders,recipe,out):
    out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty output directory')
    expected=json.loads((HERE/'required-assets.json').read_text('utf8'))
    manifest=json.loads((recipe/'index.json').read_text('utf8'))
    available={}
    for folder in folders:
        for key in json.loads((folder/'Resources.json').read_text('utf8')):available[key]=folder
    output={};cache={};(out/'Data').mkdir()
    for key in manifest:
        if not re.fullmatch(r'(?:[a-f0-9]{24}|(?:Astrid|Mackenzie)-W001-(?:Westenform|Jackenkragen))\.mesh',key):raise ValueError('Invalid special garment identity')
        row=json.loads((recipe/(key+'.json')).read_text('utf8'));source=row['source']
        if source not in cache:cache[source]=load_local(available[source],source)
        raw=build(row,cache[source])
        if sha(raw)!=expected[key]['sha256']:raise ValueError('Special fitted mesh identity mismatch: '+key)
        (out/'Data'/key).write_bytes(raw);output[key]={'path':'Data/'+key,'sha':sha(raw)}
    (out/'Resources.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--fitted',type=Path,action='append',required=True)
    parser.add_argument('--recipe',type=Path,default=HERE/'special-garment-recipes')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally recreated special fitted garments:',len(generate(args.fitted,args.recipe,args.out)))


if __name__=='__main__':main()
