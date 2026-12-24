"""Recreate the original body atlases from native game geometry and authored material recipes."""
import argparse
from collections import defaultdict
import json
from pathlib import Path
import struct
import subprocess
import sys
import numpy as np
from PIL import Image
from extract_textures import file_hash,sha

HERE=Path(__file__).resolve().parent


def correction(base,recipe):
    data=np.asarray(base,dtype='d')+np.asarray(recipe['offsets'],dtype='d')
    flat=data.ravel()
    for i,offset in recipe['remainders']:flat[i]+=offset
    if not np.isfinite(data).all():raise ValueError('Invalid local atlas fit')
    return data.tolist()


def reconstruct(row,native,textures,texture_index):
    world=np.asarray(row['worldMatrix'],dtype='d')
    native_world=native['v'][:,[0,2,1]]*[-1,-1,1]
    local=(np.column_stack((native_world,np.ones(len(native_world))))@np.linalg.inv(world).T)[:,:3]
    indices=np.asarray(row['sourceVertices'],dtype='i4');mapped=indices>=0
    if indices[mapped].max(initial=-1)>=len(local):raise ValueError('Invalid native bake vertex reference')
    points=np.zeros((len(indices),3),'d');points[mapped]=local[indices[mapped]]
    vertices=correction(points,row['vertexEdits'])
    native_faces=np.vstack([native[k] for k in native if k.startswith('f')]);inverse=defaultdict(list)
    for source,target in row['nativeCorrespondence']:
        if not 0<=source<len(local) or not 0<=target<len(vertices):raise ValueError('Invalid native bake correspondence')
        inverse[source].append(target)
    faces=[]
    for face in row['faces']:
        if face[0]==-1:
            if min(face[1:])<0 or max(face[1:])>=len(vertices):raise ValueError('Invalid authored bake polygon')
            faces.append(face[1:]);continue
        index,a,b,c,x,y,z=face
        if not 0<=index<len(native_faces) or sorted((a,b,c))!=[0,1,2]:raise ValueError('Invalid native bake polygon')
        faces.append([inverse[int(native_faces[index,corner])][slot] for corner,slot in ((a,x),(b,y),(c,z))])
    source_uv=np.asarray(row['nativeUvSources'],dtype='i4');base_uv=np.zeros((len(source_uv),2),'d');mapped_uv=source_uv>=0
    if source_uv[mapped_uv].max(initial=-1)>=len(native['uv']):raise ValueError('Invalid native material chart reference')
    base_uv[mapped_uv]=native['uv'][source_uv[mapped_uv]]
    uvs={**row['authoredUvLayers'],row['originalUv']:correction(base_uv,row['originalUvEdits'])}
    attr=row['attributes']
    if row['colorSamples']:
        images={}
        for name,x,y in row['colorSamples']:
            if name in images:continue
            ref=texture_index[name];path=textures/ref['path']
            if not path.resolve().is_relative_to(textures.resolve()) or path.is_symlink() or file_hash(path)!=ref['sha']:
                raise ValueError('Changed local native color source')
            with Image.open(path) as image:images[name]=np.asarray(image.convert('RGBA')).copy()
        colors=[images[name][y,x].astype('d')/255. for name,x,y in row['colorSamples']]
        attr={name:({**value,'values':correction(colors,value['sourceCorrections'])} if 'sourceCorrections' in value else value) for name,value in attr.items()}
    return {'actor':row['actor'],'vertices':vertices,'faces':faces,'materialIndices':row['materialIndices'],'smooth':row['smooth'],
            'worldMatrix':row['worldMatrix'],'originalUv':row['originalUv'],'bakeUv':row['bakeUv'],'uvOrder':row['uvOrder'],'uvs':uvs,
            'attributes':attr,'materials':row['materials'],'sceneSettings':row['sceneSettings']}


def generate(sources,textures,materials,recipe,blender,work,out):
    out=out.resolve();work=work.resolve()
    if not out.is_dir() or any(out.iterdir()) or not work.is_dir() or any(work.iterdir()):raise ValueError('Use empty local bake directories')
    actor_index=json.loads((sources/'ActorSources.json').read_text('utf8'))
    texture_index=json.loads((textures/'Textures.json').read_text('utf8'))
    material_index=json.loads((materials/'MaterialSources.json').read_text('utf8'))
    for name,item in material_index.items():
        path=materials/name
        if not path.resolve().is_relative_to(materials.resolve()) or path.is_symlink() or file_hash(path)!=item['sha256']:
            raise ValueError('Changed local material chart')
    expected=json.loads((HERE/'skin-output-recipe.json').read_text('utf8'))
    names={'Astrid':'2af6daa4edfbf41b26d22f3c.image','Mackenzie':'8833ae2bd97969e6893a5daa.image'}
    output={};(out/'Data').mkdir()
    for actor,key in names.items():
        row=json.loads((recipe/(actor+'.json')).read_text('utf8'));ref=actor_index[actor];source=sources/ref['path']
        if not source.resolve().is_relative_to(sources.resolve()) or source.is_symlink() or file_hash(source)!=ref['sha256']:
            raise ValueError('Changed local actor source')
        with np.load(source) as arrays:native={k:arrays[k] for k in arrays.files}
        local=reconstruct(row,native,textures,texture_index);scene=work/(actor+'-local-bake.json')
        scene.write_text(json.dumps(local,separators=(',',':'),ensure_ascii=False),'utf8')
        photo=work/(actor+'.png');log=work/(actor+'-Blender.log')
        command=[str(blender.resolve()),'--background','--threads','4','--factory-startup','--disable-autoexec','--python-exit-code','1',
                 '--python',str(HERE/'skin_bake_blender.py'),'--',str(scene),str(materials.resolve()),str(photo)]
        with log.open('wb') as stream:subprocess.run(command,stdout=stream,stderr=subprocess.STDOUT,check=True,timeout=180,
                                                     creationflags=0x08000000 if sys.platform=='win32' else 0)
        with Image.open(photo) as image:rgb=image.convert('RGBA')
        if list(rgb.size)!=expected[key]['size'] or sha(rgb.tobytes())!=expected[key]['pixelSha256']:
            raise ValueError('Local body atlas pixel identity mismatch: '+actor)
        data=struct.pack('<ii',*rgb.size)+rgb.transpose(Image.Transpose.FLIP_TOP_BOTTOM).tobytes()
        (out/'Data'/key).write_bytes(data);output[key]={'path':'Data/'+key,'sha':sha(data)}
        print(actor,'exact local body atlas',flush=True)
    (out/'Textures.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--actors',type=Path,required=True)
    parser.add_argument('--textures',type=Path,required=True)
    parser.add_argument('--materials',type=Path,required=True)
    parser.add_argument('--recipe',type=Path,default=HERE/'skin-bake-recipes')
    parser.add_argument('--blender',type=Path,required=True)
    parser.add_argument('--work',type=Path,required=True)
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally recreated base skin atlases:',len(generate(args.actors,args.textures,args.materials,args.recipe,args.blender,args.work,args.out)))


if __name__=='__main__':main()
