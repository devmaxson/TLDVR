"""Bake the existing mod's high-frequency skin detail from the player's native hand textures."""
import argparse
import gzip
import json
from pathlib import Path
import struct
import numpy as np
from PIL import Image
from extract_textures import sha,file_hash
from mixed_garment import load_gear
from skin_detail import atlas

HERE=Path(__file__).resolve().parent


def indexed(folder,index,name):
    row=index[name];path=folder/row['path']
    if not path.resolve().is_relative_to(folder.resolve()) or path.is_symlink() or file_hash(path)!=row['sha']:
        raise ValueError('Changed local skin prerequisite')
    return path


def generate(body,base,gear,textures,recipe,out):
    out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty output directory')
    body_index=json.loads((body/'Resources.json').read_text('utf8'))
    base_index=json.loads((base/'Textures.json').read_text('utf8'))
    gear_index=json.loads((gear/'OriginalGear.json').read_text('utf8'))
    texture_index=json.loads((textures/'Textures.json').read_text('utf8'))
    expected=json.loads((HERE/'skin-output-recipe.json').read_text('utf8'))
    output={};(out/'Data').mkdir()
    for actor,row in recipe.items():
        if actor not in ('Astrid','Mackenzie'):raise ValueError('Invalid native skin actor')
        mesh=indexed(body,body_index,row['body']).read_bytes()
        if mesh[:2]==b'\x1f\x8b':mesh=gzip.decompress(mesh)
        skin=json.loads(mesh);v=np.asarray(skin['v']).reshape(-1,3);uv=np.asarray(skin['uv']).reshape(-1,2);tri=np.asarray(skin['tri']).reshape(-1,3)
        raw=indexed(base,base_index,row['baseTexture']).read_bytes()
        if raw[:2]==b'\x1f\x8b':raw=gzip.decompress(raw)
        if struct.unpack_from('<ii',raw)!=(1024,1024):raise ValueError('Invalid local base skin atlas')
        old=np.frombuffer(raw,np.uint8,offset=8).reshape(1024,1024,4)
        native=load_gear(gear,row['nativeHand'],gear_index)
        with Image.open(indexed(textures,texture_index,row['nativeTexture'])) as image:
            donor=np.asarray(image.convert('RGBA'))[::-1].copy()
        points=np.asarray(row['rimVertices'],dtype='i4');xy=np.asarray(row['donorPixels'],dtype='i4')
        if len(points)!=len(xy) or points.min()<0 or points.max()>=len(v) or xy.min()<0 or xy.max()>=2048:
            raise ValueError('Invalid native hand sampling addresses')
        result,stats=atlas(old,v,uv,tri,donor,native['uv'],np.vstack([native[k] for k in native if k.startswith('f')]),
                           v[points],donor[xy[:,1],xy[:,0],:3].astype(float))
        photo=Image.fromarray(result[::-1]);key=actor+'-Haut.fbpng'
        if list(photo.size)!=expected[key]['size'] or sha(photo.tobytes())!=expected[key]['pixelSha256']:
            raise ValueError('Enhanced skin pixel identity mismatch: '+actor)
        path=out/'Data'/key;photo.save(path,format='PNG',compress_level=6)
        output[key]={'path':'Data/'+key,'sha':file_hash(path)}
        print(actor,stats['pixelsWithNewDetail'],'locally transferred detail pixels',flush=True)
    (out/'Textures.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--body',type=Path,required=True)
    parser.add_argument('--base',type=Path,required=True)
    parser.add_argument('--gear',type=Path,required=True)
    parser.add_argument('--textures',type=Path,required=True)
    parser.add_argument('--recipe',type=Path,default=HERE/'skin-detail-recipe.json')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally recreated enhanced skin atlases:',len(generate(args.body,args.base,args.gear,args.textures,json.loads(args.recipe.read_text('utf8')),args.out)))


if __name__=='__main__':main()
