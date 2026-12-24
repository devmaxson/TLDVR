"""Recreate the mod-authored wardrobe selection tables from their recipe."""
import argparse
import gzip
import hashlib
import json
from pathlib import Path
import re

HERE = Path(__file__).resolve().parent


def sha(data):
    return hashlib.sha256(data).hexdigest()


def validate(value):
    if set(value) == {'outfits'}:
        profiles = value['outfits']
        if len(profiles) != 32:
            raise ValueError('Invalid outfit count')
    elif set(value) == {'profiles'}:
        profiles = value['profiles'].values()
        if len(profiles) != 123:
            raise ValueError('Invalid wardrobe profile count')
    else:
        raise ValueError('Unexpected outfit catalog')
    for profile in profiles:
        if set(profile) not in ({'layers'}, {'worn', 'layers'}):
            raise ValueError('Invalid wardrobe profile structure')
        for gear in profile.get('worn', []):
            if not re.fullmatch(r'GEAR_[A-Za-z0-9_]+@[A-Za-z]+@[0-9]+', gear):
                raise ValueError('Invalid worn item identifier')
        for layer in profile['layers']:
            if set(layer) not in ({'mesh','texture','gear','triangles'}, {'mesh','texture','gear','triangles','hands'}):
                raise ValueError('Unexpected outfit layer')
            if not re.fullmatch(r'[a-z0-9]+\.(?:fbmesh|mesh)', layer['mesh']):
                raise ValueError('Invalid mesh identifier')
            if not re.fullmatch(r'[A-Za-z0-9_-]+\.(?:image|fbpng)', layer['texture']):
                raise ValueError('Invalid texture identifier')
            if layer['gear'] and not re.fullmatch(r'GEAR_[A-Za-z0-9_]+', layer['gear']):
                raise ValueError('Invalid gear identifier')
            for key in ('triangles', 'hands'):
                if key in layer and (type(layer[key]) is not int or layer[key] < 0):
                    raise ValueError('Invalid triangle count')


def generate(recipe,out):
    out = out.resolve()
    if not out.is_dir() or any(out.iterdir()):
        raise ValueError('Use an empty output directory')
    expected = json.loads((HERE/'required-assets.json').read_text('utf8'))
    output = {}
    data = out/'Data'
    data.mkdir()
    for name,row in recipe.items():
        if not re.fullmatch(r'(Astrid|Mackenzie)\.(combined|fleece|workboots|fb152)\.json',name):
            raise ValueError('Invalid outfit catalog identifier')
        validate(row['catalog'])
        compression = row['compression']
        if compression == 0:
            raw = (json.dumps(row['catalog'],indent=2,ensure_ascii=False)+'\n').replace('\n','\r\n').encode('utf8')
        elif compression in (6,9):
            raw = json.dumps(row['catalog'],separators=(',',':'),ensure_ascii=False).encode('utf8')
            raw = gzip.compress(raw,compresslevel=compression,mtime=0)
        else:
            raise ValueError('Unexpected catalog encoding')
        if sha(raw) != expected[name]['sha256']:
            raise ValueError('Catalog identity mismatch: '+name)
        (data/name).write_bytes(raw)
        output[name] = {'path':'Data/'+name,'sha':sha(raw)}
    (out/'Resources.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--recipe',type=Path,default=HERE/'outfit-recipe.json')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Local wardrobe selection catalogs:',len(generate(json.loads(args.recipe.read_text('utf8')),args.out)))


if __name__=='__main__':
    main()
