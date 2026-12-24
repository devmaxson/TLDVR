"""Create the complete TLDVR resource archive exclusively from a local game installation."""
import argparse
import json
import os
from pathlib import Path
import sys

# Match the arithmetic used for the verified recipes across supported CPUs.
# Set these before NumPy or SciPy loads OpenBLAS. Only the generator and its
# children inherit this profile.
os.environ['OPENBLAS_CORETYPE'] = 'Nehalem'
os.environ['OPENBLAS_NUM_THREADS'] = '1'
os.environ['NPY_DISABLE_CPU_FEATURES'] = (
    'AVX512F,AVX512CD,AVX512_SKX,AVX512_CLX,AVX512_CNL,AVX512_ICL,'
    'AVX2,FMA3,F16C,AVX'
)

from extract_textures import generate as textures,file_hash
from extract_gear import generate as gear_sources
from extract_actors import generate as actor_sources
from fit_meshes import generate as fitted_meshes
from sock_atlas import generate as sock_textures
from sock_mesh import generate as socks
from outfit_catalog import generate as outfits
from actor_catalog import generate as rigs
from body_mesh import generate as bodies
from head_shadow import generate as heads
from draft_catalog import generate as drafts
from fabric_panels import generate as panels
from mixed_garment import generate as mixed
from subdivided_vest import generate as carriers
from derived_legacy import generate as legacy
from derived_garment import generate as derived
from skin_materials import generate as materials
from skin_base import generate as skin_base
from skin_enhancement import generate as skin_detail
from assemble_local_assets import assemble
from native_runtime import prepare as native_runtime

HERE=Path(__file__).resolve().parent


def read(name):return json.loads((HERE/name).read_text('utf8'))


def generate(game,blender,work,out):
    work=work.resolve();out=out.resolve();game=game.resolve()
    if not work.is_dir() or any(work.iterdir()) or out.exists():raise ValueError('Use a new empty asset generation workspace')
    if sys.version_info[:3]!=(3,10,11):raise ValueError('The verified asset generator requires Python 3.10.11')
    def folder(name):
        path=work/name;path.mkdir();return path
    result=[]
    def stage(label,name,action):
        print('TLDVR-ASSETS '+label,flush=True)
        dst=folder(name);count=len(action(dst));result.append(dst)
        print('TLDVR-ASSETS '+str(count)+' resources verified',flush=True)
        return dst
    direct=stage('Reading wardrobe textiles','textures',lambda dst:textures(game,read('texture-recipe.json'),dst))
    stage('Preparing sock material charts','sock-textures',lambda dst:sock_textures(direct,dst,read('sock-recipe.json')))
    gear=folder('native-gear');print('TLDVR-ASSETS Reading local wardrobe sources',flush=True);gear_sources(game,read('gear-recipe.json'),gear)
    actors=folder('native-actors');print('TLDVR-ASSETS Reading local actor sources',flush=True);actor_sources(game,read('actor-source-recipe.json'),actors)
    skin_sources=folder('native-skin');textures(game,read('skin-texture-source-recipe.json'),skin_sources)
    fitted={}
    for name in ('fitted-mesh-recipe.json','fitted-json-mesh-recipe.json','fitted-direct-mesh-recipe.json','fitted-author-chart-mesh-recipe.json'):
        data=read(name)
        if set(fitted)&set(data):raise ValueError('Duplicate fitted wardrobe recipe')
        fitted.update(data)
    original=stage('Fitting native wardrobe models','fitted',lambda dst:fitted_meshes(gear,fitted,dst))
    stage('Building authored sock models','sock-mesh',lambda dst:socks(read('sock-mesh-recipe.json'),dst))
    stage('Preparing outfit selection','outfits',lambda dst:outfits(read('outfit-recipe.json'),dst))
    rig=stage('Preparing the actor rigs','actor-catalog',lambda dst:rigs(actors,read('actor-catalog-recipe.json'),dst))
    body=stage('Recreating body and hand variants','body',lambda dst:bodies(actors,HERE/'body-recipes',dst))
    stage('Preparing head shadows','head',lambda dst:heads(actors,read('head-shadow-recipe.json'),dst))
    stage('Preparing wardrobe fitting masks','draft',lambda dst:drafts(HERE/'draft-recipes',original,dst))
    stage('Fitting garment coverage surfaces','panels',lambda dst:panels(body,actors,HERE/'panel-recipes',dst))
    stage('Preparing fitted headwear','headwear',lambda dst:panels(body,actors,HERE/'headwear-recipes',dst))
    sleeves=stage('Fitting the native articulated sleeves','mixed',lambda dst:mixed(gear,rig,HERE/'mixed-garment-recipes',dst))
    vest=stage('Rebuilding the ballistic carriers','vest',lambda dst:carriers(gear,read('vest-recipe.json'),dst))
    special=stage('Fitting the special collars and vest layers','special',lambda dst:legacy([original,sleeves,vest],HERE/'special-garment-recipes',dst))
    stage('Fitting all outfit variants','derived',lambda dst:derived([original,sleeves,vest,special],HERE/'derived-garment-recipes',dst))
    charts=folder('skin-materials');print('TLDVR-ASSETS Preparing skin material charts',flush=True);materials(skin_sources,actors,charts)
    bake_work=folder('skin-bake-work')
    base=stage('Baking local body skin atlases','skin-base',lambda dst:skin_base(actors,skin_sources,charts,HERE/'skin-bake-recipes',blender,bake_work,dst))
    stage('Applying native hand skin detail','skin-detail',lambda dst:skin_detail(body,base,gear,skin_sources,read('skin-detail-recipe.json'),dst))
    print('TLDVR-ASSETS Verifying the complete generated resource archive',flush=True)
    index=assemble(result,out)
    proof={'schema':1,'version':'0.9.1','resources':len(index),'archiveSha256':file_hash(out),'nativeGameSha256':file_hash(game/'GameAssembly.dll')}
    (work/'generation-proof.json').write_text(json.dumps(proof,indent=2)+'\n','utf8')
    print('TLDVR-ASSETS Complete '+proof['archiveSha256'],flush=True)
    return proof


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--game',type=Path,required=True)
    parser.add_argument('--blender',type=Path,required=True)
    parser.add_argument('--work',type=Path,required=True)
    parser.add_argument('--out',type=Path,required=True)
    parser.add_argument('--openxr-package',type=Path)
    parser.add_argument('--native-out',type=Path)
    args=parser.parse_args()
    if bool(args.openxr_package)!=bool(args.native_out):parser.error('Provide both native OpenXR package and output')
    if args.openxr_package:native_runtime(args.openxr_package,args.native_out)
    generate(args.game,args.blender,args.work,args.out)


if __name__=='__main__':main()
