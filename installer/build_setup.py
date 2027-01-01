"""Build the setup from a separately prepared player payload and local asset recipe identity."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import zipfile

HERE = Path(__file__).resolve().parent
REPO = HERE.parent


def sha(path):
    with path.open('rb') as stream:
        return hashlib.sha256(stream.read()).hexdigest()


def hexsha(text):
    if not re.fullmatch('[a-f0-9]{64}', text):
        raise ValueError('Expected lower-case SHA-256')
    return text


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--payload', type=Path, required=True)
    parser.add_argument('--asset-hash', required=True)
    parser.add_argument('--out', type=Path, required=True)
    parser.add_argument('--version', required=True)
    parser.add_argument('--game-hash', required=True)
    parser.add_argument('--history', type=Path)
    parser.add_argument('--loader-archive', type=Path)
    parser.add_argument('--private-qa', action='store_true')
    args = parser.parse_args()
    if not re.fullmatch(r'\d+\.\d+\.\d+(?:\.\d+)?', args.version):
        raise ValueError('Invalid version')
    args.out.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(args.payload) as archive:
        names = archive.namelist()
        if len(set(n.lower() for n in names)) != len(names):
            raise ValueError('Duplicate payload path')
        if any(n.startswith('Mods/TLDVR.FullBody/') or 'Il2CppAssemblies/' in n or n.endswith('.pdb') for n in names):
            raise ValueError('Payload contains local game assets, generated game references or debug symbols')
        digest = lambda name: hashlib.sha256(archive.read(name)).hexdigest()
        tags = {'@VERSION@': args.version, '@PAYLOAD@': sha(args.payload), '@ASSETS@': hexsha(args.asset_hash),
                '@NATIVE@': hexsha(args.game_hash), '@BUILD580@': digest('TLDVR/build.txt'),
                '@CORE580@': digest('Mods/TLDVR.Core.dll'), '@DIAG580@': digest('Mods/TLDVR.Diagnostics.dll'),
                '@PREVCORE@': 'legacy-unsupported', '@PREVDIAG@': 'legacy-unsupported'}
        if args.private_qa:
            tags.update({'#MLHASH#': digest('MelonLoader/net6/MelonLoader.dll'), '@PROXY@': digest('winhttp.dll')})
        elif any(n.startswith('MelonLoader/') or n in ('winhttp.dll', 'version.dll','tld_Data/Plugins/x86_64/UnityOpenXR.dll','tld_Data/Plugins/x86_64/openxr_loader.dll') for n in names):
            raise ValueError('Public setup retrieves MelonLoader and native OpenXR dependencies directly from official upstream packages')
    artwork = HERE / 'Artwork'
    icon = artwork / 'TLDVR.ico'
    common = ['/resource:'+str(icon.resolve())+',TLDVR.Icon',
              '/resource:'+str((HERE/'Locales.json').resolve())+',TLDVR.Locales']
    resources = ['/resource:'+str((artwork/'WinterForest.jpg').resolve())+',TLDVR.Banner',
                 '/resource:'+str((artwork/'TLDVR.png').resolve())+',TLDVR.Emblem']
    if not args.private_qa:
        dependency_file = HERE / 'dependency-downloads.json'
        dependency = json.loads(dependency_file.read_text('utf8'))['melonLoader']
        if not args.loader_archive or sha(args.loader_archive) != dependency['sha256']:
            raise ValueError('Provide the hash-matched official MelonLoader archive')
        with zipfile.ZipFile(args.loader_archive) as loader:
            tags.update({'#MLHASH#': hashlib.sha256(loader.read('MelonLoader/net6/MelonLoader.dll')).hexdigest(),
                         '@PROXY@': hashlib.sha256(loader.read('version.dll')).hexdigest()})
        generator = args.out / 'generator.zip'
        source = REPO / 'assets/local-generation'
        with zipfile.ZipFile(generator, 'w', compression=zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
            for path in sorted(source.rglob('*')):
                if not path.is_file() or '__pycache__' in path.parts:
                    continue
                name = path.relative_to(source).as_posix()
                if path.suffix not in ('.py', '.json') and name != 'skin-material-authoring/Astrid_armhole_mask.png':
                    raise ValueError('Unexpected generator file: '+name)
                archive.writestr(zipfile.ZipInfo(name), path.read_bytes(), compress_type=zipfile.ZIP_DEFLATED, compresslevel=6)
        tags.update({'@GENERATORHASH@': sha(generator), '@DEPENDENCIESHASH@': sha(dependency_file)})
        resources.extend(['/resource:'+str(generator.resolve())+',TLDVR.Generator',
                          '/resource:'+str(dependency_file.resolve())+',TLDVR.Dependencies'])
    rows = json.loads(args.history.read_text('utf8')) if args.history else []
    for row in rows:
        if len(row) != 5 or not re.fullmatch(r'\d+\.\d+\.\d+(?:\.\d+)?', row[1]):
            raise ValueError('Invalid previous version record')
        for value in (row[0], row[2], row[3], row[4]):
            hexsha(value)
    tags['@HISTORY@'] = ','.join('new string[]{'+','.join(map(json.dumps, row))+'}' for row in rows)

    generated = args.out / 'generated'
    generated.mkdir(exist_ok=True)
    file_version = args.version + ('.0' if args.version.count('.') == 2 else '')
    sources = []
    for name in ('Setup.cs','SetupPage.cs','SetupFrame.cs','Marke.cs','WindowsIntegration.cs','LocalState.cs','LocalGenerator.cs','Localization.cs'):
        text = (HERE / name).read_text('utf-8-sig')
        text = text.replace('@VERSION@.0', file_version)
        for field, value in tags.items():
            text = text.replace(field, value)
        path = generated / name
        path.write_text(text, 'utf8')
        sources.append(str(path.resolve()))
    manifest_path=generated/'App.manifest'
    manifest_path.write_text((HERE/'App.manifest').read_text('utf8').replace('version="0.9.0.0"',f'version="{file_version}"'),'utf8')
    csc = Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    command = [str(csc), '/nologo', '/target:winexe', '/platform:x64', '/codepage:65001', '/optimize+', '/debug-',
               '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll', '/r:System.Drawing.dll',
               '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll', '/win32icon:'+str(icon.resolve()),
               '/win32manifest:'+str(manifest_path.resolve())]
    if args.private_qa:
        command.append('/define:PRIVATE_QA')
    remover = generated / 'TLDVR-Uninstall.exe'
    filename = ('TLDVR-PRIVATE-QA-' if args.private_qa else 'TLDVR-') + args.version + '-Setup.exe'
    setup = args.out / filename
    subprocess.run(command+['/out:'+str(remover.resolve())]+common+sources, check=True)
    subprocess.run(command+['/out:'+str(setup.resolve()), '/resource:'+str(args.payload.resolve())+',TLDVR.Payload',
                   '/resource:'+str(remover.resolve())+',TLDVR.Uninstaller']+resources+common+sources, check=True)
    manifest = {'version': args.version, 'setup': filename, 'sha256': sha(setup), 'payload': tags['@PAYLOAD@'],
                'localAssetArchive': tags['@ASSETS@'], 'privateQA': args.private_qa,
                'uninstaller': sha(remover), 'sources': {Path(p).name: sha(Path(p)) for p in sources}}
    if not args.private_qa:
        manifest.update({'generator':tags['@GENERATORHASH@'],'dependencies':tags['@DEPENDENCIESHASH@']})
    (args.out/'setup-manifest.json').write_text(json.dumps(manifest, indent=2)+'\n','utf8')
    print(filename, manifest['sha256'])


if __name__ == '__main__':
    main()
