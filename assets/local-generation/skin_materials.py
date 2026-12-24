"""Recreate the original mod-authored material charts using native local texture inputs."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys
from PIL import Image
from extract_textures import file_hash,sha

HERE=Path(__file__).resolve().parent
SCRIPTS=HERE/'skin-material-authoring'


def generate(textures,actors,out):
    out=out.resolve();textures=textures.resolve();actors=actors.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty material output directory')
    index=json.loads((textures/'Textures.json').read_text('utf8'))
    def native(name):
        row=index[name];source=textures/row['path']
        if not source.resolve().is_relative_to(textures) or source.is_symlink() or file_hash(source)!=row['sha']:
            raise ValueError('Changed local source material')
        return source
    paper=native('PaperDoll_F.fbpng')
    for name in ('waesche_atlas.py','sporttop.py','stoffmuster.py'):
        subprocess.run([sys.executable,str(SCRIPTS/name),'--paperdoll',str(paper),'--out',str(out)],check=True,timeout=60)
    actor_index=json.loads((actors/'ActorSources.json').read_text('utf8'))
    entry=actor_index['Mackenzie'];source=actors/entry['path']
    if not source.resolve().is_relative_to(actors) or source.is_symlink() or file_hash(source)!=entry['sha256']:
        raise ValueError('Changed local body source')
    subprocess.run([sys.executable,str(SCRIPTS/'hand_atlas.py'),'--actor',str(source),'--texture',str(native('Mackenzie_NativeHands.fbpng')),
                    '--faces',str(SCRIPTS/'wrist-source-faces.json'),'--out',str(out)],check=True,timeout=60)
    for name in ('PaperDoll_M','PaperDoll_F','Astrid_Head','Astrid_Hands'):
        shutil.copyfile(native(name+'.fbpng'),out/(name+'.png'))
    shutil.copyfile(SCRIPTS/'Astrid_armhole_mask.png',out/'Astrid_armhole_mask.png')
    expected=json.loads((HERE/'skin-material-recipe.json').read_text('utf8'));output={}
    for name,row in expected.items():
        path=out/name
        with Image.open(path) as image:
            rgb=image.convert('RGBA')
            if list(rgb.size)!=row['size'] or sha(rgb.tobytes())!=row['pixelSha256']:
                raise ValueError('Local author material pixel identity mismatch: '+name)
        output[name]={'sha256':file_hash(path)}
    (out/'MaterialSources.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--textures',type=Path,required=True)
    parser.add_argument('--actors',type=Path,required=True)
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Local material charts:',len(generate(args.textures,args.actors,args.out)))


if __name__=='__main__':main()
