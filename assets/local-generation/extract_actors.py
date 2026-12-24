"""Read the exact source actors from the player's installed WINTERMUTE content."""
import argparse
import json
from pathlib import Path
import numpy as np
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler
from extract_gear import identity
from extract_textures import child,file_hash

HERE=Path(__file__).resolve().parent


def generate(game,recipe,out):
    game=game.resolve();out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty output directory')
    if file_hash(game/'GameAssembly.dll')!=recipe['gameAssemblySha256']:raise ValueError('Unsupported local game build')
    bundles={}
    for name,digest in recipe['bundleHashes'].items():
        path=child(game,name)
        if not path.is_file():raise ValueError('The compatible WINTERMUTE actor source content is required')
        if file_hash(path)!=digest:raise ValueError('Local actor bundle identity mismatch')
        env=UnityPy.load(str(path))
        bundles[name]={(o.assets_file.name,o.path_id):o for o in env.objects if o.type.name=='SkinnedMeshRenderer'}
    output={}
    for actor,row in recipe['actors'].items():
        if actor not in ('Astrid','Mackenzie'):raise ValueError('Invalid actor identity')
        obj=bundles[row['sourceBundle']][(row['rendererSerializedFile'],row['rendererPathId'])]
        renderer=obj.read();mesh=renderer.m_Mesh.read()
        if renderer.m_GameObject.read().m_Name!=row['rendererNode'] or mesh.m_Name!=row['meshName']:
            raise ValueError('Local actor renderer identity changed')
        handler=MeshHandler(mesh);handler.process()
        names=[b.read().m_GameObject.read().m_Name if b.path_id else '' for b in renderer.m_Bones]
        parents=[b.read().m_Father.read().m_GameObject.read().m_Name if b.path_id and b.read().m_Father.path_id else '' for b in renderer.m_Bones]
        bind=np.linalg.inv(np.array([[[getattr(b,f'e{i}{j}') for j in range(4)] for i in range(4)] for b in mesh.m_BindPose]))
        arrays={'v':handler.m_Vertices,'uv':handler.m_UV0,'normals':handler.m_Normals,'bind':bind,'names':names,'parents':parents,
                'ids':handler.m_BoneIndices,'weights':handler.m_BoneWeights}
        arrays.update({f'f{i}':faces for i,faces in enumerate(handler.get_triangles())})
        if set(arrays)!=set(row['arrays']):raise ValueError('Original actor properties changed')
        for key,expected in row['arrays'].items():
            arrays[key]=np.asarray(arrays[key],dtype=expected['dtype'])
            if identity(arrays[key])!=expected:raise ValueError('Local actor source array changed: '+key)
        path=out/(actor+'.npz');np.savez_compressed(path,**arrays)
        output[actor]={'path':path.name,'sha256':file_hash(path)}
    (out/'ActorSources.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--game',type=Path,required=True)
    parser.add_argument('--recipe',type=Path,default=HERE/'actor-source-recipe.json')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally extracted actor sources:',len(generate(args.game,json.loads(args.recipe.read_text('utf8')),args.out)))


if __name__=='__main__':main()
