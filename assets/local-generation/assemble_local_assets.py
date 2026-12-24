"""Assemble a complete locally produced wardrobe archive after checking the expected resource identities."""
import argparse
import gzip
import hashlib
import json
from pathlib import Path
import re
import struct
import zipfile
from PIL import Image

HERE=Path(__file__).resolve().parent


def sha(b):return hashlib.sha256(b).hexdigest()


def pixels(name,raw):
    if name.endswith('.image'):
        if raw[:2]==b'\x1f\x8b':raw=gzip.decompress(raw)
        size=struct.unpack('<ii',raw[:8])
        image=Image.frombytes('RGBA',size,raw[8:]).transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    else:
        import io
        with Image.open(io.BytesIO(raw)) as photo:image=photo.convert('RGBA')
    return list(image.size),sha(image.tobytes())


def assemble(generated,out):
    expected=json.loads((HERE/'required-assets.json').read_text('utf8'))
    textures=json.loads((HERE/'texture-recipe.json').read_text('utf8'))['textures']
    sock_atlases=json.loads((HERE/'sock-recipe.json').read_text('utf8'))['atlases']
    for name,row in sock_atlases.items():
        if name in textures:raise ValueError('Duplicate texture recipe')
        textures[name]={'size':[1024,896],'pixelSha256':row['pixelSha256']}
    for name,row in json.loads((HERE/'skin-output-recipe.json').read_text('utf8')).items():
        if name in textures:raise ValueError('Duplicate skin texture recipe')
        textures[name]=row
    available={}
    for folder in generated:
        folder=folder.resolve()
        for index_name in ('Resources.json','Textures.json'):
            index=folder/index_name
            if not index.is_file():continue
            for name,row in json.loads(index.read_text('utf8')).items():
                if name not in expected or not re.fullmatch(r'[A-Za-z0-9._-]+',name):raise ValueError('Unexpected asset identifier')
                path=folder/row['path']
                if not path.resolve().is_relative_to(folder) or path.is_symlink():raise ValueError('Unsafe asset path')
                if name in available:raise ValueError('Duplicate local asset identifier')
                raw=path.read_bytes()
                if sha(raw)!=row['sha']:raise ValueError('Local index hash mismatch')
                if name in textures:
                    if pixels(name,raw)!=(textures[name]['size'],textures[name]['pixelSha256']):raise ValueError('Texture pixels changed')
                elif sha(raw)!=expected[name]['sha256']:
                    raise ValueError('Local resource differs from the verified candidate')
                available[name]=(path,sha(raw))
    absent=sorted(set(expected)-set(available))
    if absent:raise ValueError(f'{len(absent)} required resources are still missing. No archive created.')
    index={}
    with zipfile.ZipFile(out,'x',zipfile.ZIP_DEFLATED,compresslevel=3) as archive:
        for name,(path,verified_hash) in sorted(available.items()):
            data=path.read_bytes()
            if sha(data)!=verified_hash:raise ValueError('Resource changed during archive assembly')
            index[name]={'path':'Data/'+name,'sha':sha(data)}
            archive.writestr(zipfile.ZipInfo('Mods/TLDVR.FullBody/Data/'+name),data,compress_type=zipfile.ZIP_DEFLATED,compresslevel=3)
        archive.writestr(zipfile.ZipInfo('Mods/TLDVR.FullBody/Resources.json'),json.dumps(index,indent=2,sort_keys=True)+'\n',compress_type=zipfile.ZIP_DEFLATED,compresslevel=3)
    print('Locally verified resources:',len(index))
    return index


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--generated',type=Path,action='append',required=True)
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    assemble(args.generated,args.out)


if __name__=='__main__':main()
