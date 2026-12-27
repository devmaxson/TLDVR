"""Read version-matched garment source meshes from the player's own game."""
import argparse
from collections import defaultdict
from pathlib import Path
import json
import re

import numpy as np
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler

from extract_textures import child, file_hash, sha

HERE = Path(__file__).resolve().parent


def identity(array):
    data = np.ascontiguousarray(array)
    return {'shape':list(data.shape), 'dtype':data.dtype.str, 'sha256':sha(data.tobytes())}


def generate(game,recipe,out):
    game=game.resolve();out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):
        raise ValueError('Use an empty output directory')
    if file_hash(game/'GameAssembly.dll')!=recipe['gameAssemblySha256']:
        raise ValueError('Unsupported local game build')
    by_bundle=defaultdict(list)
    for gear,row in recipe['gear'].items():
        if not re.fullmatch(r'(?:GEAR|FPH)_[A-Za-z0-9_]+',gear):
            raise ValueError('Invalid gear identifier')
        by_bundle[row['sourceBundle']].append((gear,row))
    paths=[]
    for name in sorted(recipe['bundleHashes']):
        bundle=child(game,name)
        if file_hash(bundle)!=recipe['bundleHashes'][name]:
            raise ValueError('Local bundle identity mismatch')
        paths.append(str(bundle))
    env=UnityPy.load(*paths)
    objects={(o.assets_file.name,o.path_id):o for o in env.objects if o.type.name=='Mesh'}
    renderers={(o.assets_file.name,o.path_id):o for o in env.objects if o.type.name=='SkinnedMeshRenderer'}
    output={}
    for name,rows in sorted(by_bundle.items()):
        for gear,row in rows:
            mesh=objects[(row['serializedFile'],row['pathId'])].read()
            handler=MeshHandler(mesh)
            handler.process()
            arrays={'v':handler.m_Vertices,'uv':handler.m_UV0}
            if handler.m_Normals is not None:
                arrays['normals']=handler.m_Normals
            arrays.update({f'f{i}':faces for i,faces in enumerate(handler.get_triangles())})
            if 'rendererPathId' in row:
                renderer=renderers[(row['rendererSerializedFile'],row['rendererPathId'])].read()
                if renderer.m_Mesh.read().m_Name!=mesh.m_Name:raise ValueError('Local sleeve renderer mesh changed')
                arrays.update(ids=handler.m_BoneIndices,weights=handler.m_BoneWeights,
                              names=[bone.read().m_GameObject.read().m_Name if bone.path_id else '' for bone in renderer.m_Bones],
                              bind=np.linalg.inv(np.array([[[getattr(m,f'e{i}{j}') for j in range(4)] for i in range(4)] for m in mesh.m_BindPose])))
            if set(arrays)!=set(row['arrays']):
                raise ValueError('Original mesh properties changed')
            for key,expected in row['arrays'].items():
                arrays[key]=np.asarray(arrays[key],dtype=expected['dtype'])
                if identity(arrays[key])!=expected:
                    raise ValueError(f'Local garment geometry mismatch: {gear} ({key})')
            path=out/(gear+'.npz')
            np.savez_compressed(path,**arrays)
            output[gear]={'path':path.name,'sha256':file_hash(path)}
    (out/'OriginalGear.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--game',type=Path,required=True)
    parser.add_argument('--recipe',type=Path,default=HERE/'gear-recipe.json')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally extracted original gear sources:',len(generate(args.game,json.loads(args.recipe.read_text('utf8')),args.out)))


if __name__=='__main__':
    main()
