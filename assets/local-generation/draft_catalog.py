"""Recreate the mod's wardrobe masks and per-outfit fitting edits.

Fitted normal data is regenerated as a correction to the corresponding locally
reconstructed garment; the recipe contains no standalone stock normal buffers.
"""
import argparse
import gzip
import json
from pathlib import Path
import re

import numpy as np
from extract_textures import sha

HERE=Path(__file__).resolve().parent


def load_mesh(folder,name):
    if not re.fullmatch(r'[a-f0-9]{24}\.mesh',name):raise ValueError('Invalid prerequisite mesh name')
    path=folder/'Data'/name
    index=json.loads((folder/'Resources.json').read_text('utf8'))
    raw=path.read_bytes()
    if sha(raw)!=index[name]['sha']:raise ValueError('Changed local fitted mesh')
    if raw[:2]==b'\x1f\x8b':raw=gzip.decompress(raw)
    return json.loads(raw)


def apply_normal_patch(inset,folder,cache):
    name=inset['mesh']
    if name not in cache:cache[name]=np.asarray(load_mesh(folder,name)['normals'],dtype='d').reshape(-1,3)
    native=cache[name][np.asarray(inset['vertices'],dtype='i4')].ravel()
    edit=inset['normalPatch']
    normals=native+np.asarray(edit['delta'],dtype='d')
    for i,correction in edit['remainder']:normals[i]+=correction
    if not np.isfinite(normals).all():raise ValueError('Invalid fitted normal correction')
    result=normals.tolist()
    for i in edit['negativeZeros']:
        if result[i]!=0:raise ValueError('Invalid normal signed zero')
        result[i]=-0.0
    return {('fittedNormals' if key=='normalPatch' else key):(result if key=='normalPatch' else value) for key,value in inset.items()}


def validate_piece(piece,assets):
    fields={'gear','region','group','slots','bodyBit','variant','workBootsOnly','surfaces','cutFaces','insets','supportsCrampons','openNeck','openSleeves'}
    if set(piece)-fields or not re.fullmatch(r'GEAR_[A-Za-z0-9_]+',piece['gear']):raise ValueError('Unexpected wardrobe entry')
    for surface in piece['surfaces']:
        if set(surface)!={'mesh','texture','gear','triangles','hands'} or any(surface[key] not in assets for key in ('mesh','texture')):
            raise ValueError('Unexpected wardrobe surface')
    for field in ('cutFaces','openNeck','openSleeves'):
        for mask in piece.get(field,[]):
            if set(mask)!={'body','faces'} or mask['body'] not in assets or any(type(i) is not int or i<0 for i in mask['faces']):
                raise ValueError('Invalid authored clothing mask')
    for inset in piece['insets']:
        if set(inset) not in ({'mesh','vertices','delta'},{'mesh','vertices','delta','normalPatch'}) or inset['mesh'] not in assets or len(inset['delta'])!=3*len(inset['vertices']):
            raise ValueError('Invalid fitted wardrobe adjustment')


def generate(recipe,mesh,out):
    out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty output directory')
    expected=json.loads((HERE/'required-assets.json').read_text('utf8'))
    manifest=json.loads((recipe/'index.json').read_text('utf8'))
    output={};cache={};(out/'Data').mkdir()
    for actor,row in manifest.items():
        if actor not in ('Astrid','Mackenzie') or len(row['pieces'])!=99:raise ValueError('Invalid wardrobe actor')
        items=[]
        for name in row['pieces']:
            if not re.fullmatch(r'GEAR_[A-Za-z0-9_]+\.json',name):raise ValueError('Invalid wardrobe recipe path')
            path=recipe/actor/name
            if not path.resolve().is_relative_to(recipe.resolve()) or path.is_symlink():raise ValueError('Unsafe wardrobe recipe path')
            piece=json.loads(path.read_text('utf8'))
            validate_piece(piece,expected)
            piece['insets']=[apply_normal_patch(inset,mesh,cache) if 'normalPatch' in inset else inset for inset in piece['insets']]
            items.append(piece)
        raw=json.dumps({'actor':actor,'pieces':items},separators=(',',':'),ensure_ascii=False).encode('utf8')
        level=row['compression']
        if level not in range(1,10):raise ValueError('Invalid wardrobe catalog encoding')
        encoded=gzip.compress(raw,compresslevel=level,mtime=0)
        key=actor+'.draft.json'
        if sha(encoded)!=expected[key]['sha256']:raise ValueError('Wardrobe catalog identity mismatch: '+actor)
        (out/'Data'/key).write_bytes(encoded)
        output[key]={'path':'Data/'+key,'sha':sha(encoded)}
    (out/'Resources.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--recipe',type=Path,default=HERE/'draft-recipes')
    parser.add_argument('--mesh',type=Path,required=True,help='Locally regenerated legacy mesh folder')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally recreated authored wardrobe catalogs:',len(generate(args.recipe,args.mesh,args.out)))


if __name__=='__main__':main()
