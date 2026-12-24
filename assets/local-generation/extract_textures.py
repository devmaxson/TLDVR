"""Recreate hash-matched wardrobe textures from the player's own compatible game files."""
import argparse
from collections import defaultdict
from pathlib import Path
import hashlib
import gzip
import json
import struct
import re

import UnityPy
from PIL import Image

UnityPy.config.FALLBACK_UNITY_VERSION='6000.0.60f1'


def sha(b):return hashlib.sha256(b).hexdigest()


def file_hash(path):
    with path.open('rb') as stream:
        h=hashlib.sha256()
        for chunk in iter(lambda:stream.read(2**20),b''):h.update(chunk)
    return h.hexdigest()


def child(root,name):
    path=root.joinpath(*name.split('/'))
    if not path.resolve().is_relative_to(root.resolve()) or path.is_symlink():
        raise ValueError('Unsafe asset path')
    return path


def generate(game,recipe,out):
    game=game.resolve();out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty output directory')
    if file_hash(game/'GameAssembly.dll')!=recipe['gameAssemblySha256']:
        raise ValueError('Unsupported local game build')
    by_bundle=defaultdict(list)
    for key,row in recipe['textures'].items():
        if not re.fullmatch(r'[A-Za-z0-9._-]+\.(?:image|fbpng)',key):raise ValueError('Invalid texture identifier')
        by_bundle[row['sourceBundle']].append((key,row))
    output={};data=out/'Data';data.mkdir()
    for name,rows in sorted(by_bundle.items()):
        bundle=child(game,name)
        if file_hash(bundle)!=recipe['bundleHashes'][name]:raise ValueError('Local bundle identity mismatch')
        env=UnityPy.load(str(bundle))
        objects={(o.assets_file.name,o.path_id):o for o in env.objects if o.type.name=='Texture2D'}
        for key,row in rows:
            obj=objects[(row['serializedFile'],row['pathId'])]
            image=obj.read().image.convert('RGBA')
            transform=row['transform']
            if transform in ('thumbnail-1024','thumbnail-1024-opaque'):
                # The original garment export uses Pillow's thumbnail operation.
                image.thumbnail((1024,1024))
            if transform in ('opaque','thumbnail-1024-opaque'):
                image=image.convert('RGB').convert('RGBA')
            elif transform not in ('rgba','thumbnail-1024'):
                raise ValueError('Unknown texture transform')
            if list(image.size)!=row['size'] or sha(image.tobytes())!=row['pixelSha256']:
                raise ValueError('Local texture pixel identity mismatch')
            path=data/key
            if key.endswith('.image'):
                raw=struct.pack('<ii',*image.size)+image.transpose(Image.Transpose.FLIP_TOP_BOTTOM).tobytes()
                path.write_bytes(gzip.compress(raw,compresslevel=6,mtime=0))
            else:
                image.save(path,format='PNG',compress_level=6)
            output[key]={'path':'Data/'+key,'sha':file_hash(path)}
    (out/'Textures.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--game',type=Path,required=True)
    parser.add_argument('--recipe',type=Path,default=Path(__file__).with_name('texture-recipe.json'))
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    recipe=json.loads(args.recipe.read_text('utf8'))
    print('Locally recreated textures:',len(generate(args.game,recipe,args.out)))


if __name__=='__main__':main()
