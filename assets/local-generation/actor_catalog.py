"""Recreate the wardrobe rig metadata from local native bind poses and mod calibration."""
import argparse
import gzip
import json
from pathlib import Path

import numpy as np
from extract_textures import file_hash,sha

HERE=Path(__file__).resolve().parent


def generate(sources,recipe,out):
    sources=sources.resolve();out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty output directory')
    expected=json.loads((HERE/'required-assets.json').read_text('utf8'))
    index=json.loads((sources/'ActorSources.json').read_text('utf8'))
    output={};(out/'Data').mkdir()
    for actor,row in recipe.items():
        if actor not in ('Astrid','Mackenzie'):raise ValueError('Invalid wardrobe actor')
        ref=index[actor];source=sources/ref['path']
        if not source.resolve().is_relative_to(sources) or source.is_symlink() or file_hash(source)!=ref['sha256']:
            raise ValueError('Changed local actor source')
        with np.load(source) as native:
            source_names=list(native['names']);bind=native['bind'][:,:3,3].astype('f')
        catalog=row['calibration']
        if len(catalog['names'])!=66 or len(catalog['parents'])!=66 or catalog['names'][0]!='Root':raise ValueError('Invalid mod rig definition')
        bones=[0,0,0]+[v for name in catalog['names'][1:] for v in bind[source_names.index(name)].tolist()]
        eye=[0,*bind[source_names.index('l_eye_pivot_jnt')][1:].tolist()]
        for i in row.get('boneNegativeZeros',[]):
            if bones[i]!=0:raise ValueError('Invalid native signed-zero bone coordinate')
            bones[i]=-0.0
        data={}
        for field in row['fieldOrder']:
            data[field]=bones if field=='bones' else eye if field=='eye' else catalog[field]
        raw=json.dumps(data,ensure_ascii=False,separators=(',',':')).encode('utf8')
        level=row['compression']
        if level not in range(1,10):raise ValueError('Invalid actor catalog encoding')
        encoded=gzip.compress(raw,compresslevel=level,mtime=0)
        key=actor+'.json'
        if sha(encoded)!=expected[key]['sha256']:raise ValueError('Actor catalog identity mismatch: '+actor)
        (out/'Data'/key).write_bytes(encoded)
        output[key]={'path':'Data/'+key,'sha':sha(encoded)}
    (out/'Resources.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--sources',type=Path,required=True)
    parser.add_argument('--recipe',type=Path,default=HERE/'actor-catalog-recipe.json')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally recreated rig metadata:',len(generate(args.sources,json.loads(args.recipe.read_text('utf8')),args.out)))


if __name__=='__main__':main()
