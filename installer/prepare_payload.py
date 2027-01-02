"""Build the player payload from locally compiled TLDVR and Unity project outputs."""
import argparse
import hashlib
import os
from pathlib import Path
import re
import subprocess
import tempfile
import zipfile

REPO = Path(__file__).resolve().parents[1]
MANAGED = ('Unity.InputSystem.dll', 'Unity.XR.CoreUtils.dll', 'Unity.XR.Management.dll',
           'Unity.XR.OpenXR.dll', 'UnityEngine.SpatialTracking.dll', 'UnityEngine.XR.LegacyInputHelpers.dll')


def release_logger(archive, target):
    # CSC changes the PE timestamp and MVID on every build. Retain the RC19
    # binary only while both inputs still match the approved source files.
    for name, digest in (
        ('TLDVR.SessionLog/SessionLog.cs', 'cbaae62be305456d3c835cd3ed44615396eaf29e92c3ef255bb7738af8c020ad'),
        ('TLDVR.Core/SupportBuffer.cs', '9ffaaa2f121eec90d045755c5342ba659cb520d7788c07ac379a74e4cb411a4c'),
    ):
        if hashlib.sha256((REPO/'src'/name).read_bytes()).hexdigest() != digest:
            raise ValueError('SessionLog source changed. Review the installer upgrade path before packaging.')
    if archive is None or hashlib.sha256(archive.read_bytes()).hexdigest() != 'aa32af4250fe0ec8a442d0d87918b39659dc98347839b037ab533f4c5ebcf6a8':
        raise ValueError('Supply the verified 0.9.2 payload with --prior-payload')
    with zipfile.ZipFile(archive) as previous:
        data = previous.read('TLDVR/SessionLog.exe')
    if hashlib.sha256(data).hexdigest() != 'cfe68d753fcbc21439e8f1d58cfcb32edff5e617f89293e14af688e171aa1ac1':
        raise ValueError('Unexpected SessionLog identity')
    target.write_bytes(data)


def build_payload(core, diagnostics, runtime_data, version, out, prior_payload=None):
    if not re.fullmatch(r'\d+\.\d+\.\d+(?:\.\d+)?', version):
        raise ValueError('Invalid mod version')
    if out.exists():
        raise FileExistsError(out)
    out.parent.mkdir(parents=True, exist_ok=True)
    csc = Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    with tempfile.TemporaryDirectory(prefix='TLDVR-Payload-') as folder:
        observer = Path(folder) / 'SessionLog.exe'
        if version in ('0.9.3', '0.9.4', '0.9.3.1', '0.9.3.2', '0.9.5', '0.9.5.1'):
            release_logger(prior_payload, observer)
        else:
            subprocess.run([str(csc), '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/debug-',
                            '/r:System.Web.Extensions.dll', '/out:'+str(observer),
                            str(REPO/'src/TLDVR.SessionLog/SessionLog.cs'),
                            str(REPO/'src/TLDVR.Core/SupportBuffer.cs')], check=True)
        files = {'UserLibs/'+name: runtime_data/'Managed'/name for name in MANAGED}
        files.update({'Mods/TLDVR.Core.dll': core, 'Mods/TLDVR.Diagnostics.dll': diagnostics,
                      'TLDVR/SessionLog.exe': observer, 'TLDVR/LICENSE': REPO/'LICENSE',
                      'TLDVR/THIRD_PARTY_NOTICES.md': REPO/'THIRD_PARTY_NOTICES.md',
                      'tld_Data/UnitySubsystems/UnityOpenXR/UnitySubsystemsManifest.json':
                          runtime_data/'UnitySubsystems/UnityOpenXR/UnitySubsystemsManifest.json'})
        source_hash = hashlib.sha256(b''.join(p.read_bytes() for p in sorted((REPO/'src').rglob('*.cs'))
                                              if 'obj' not in p.parts and 'bin' not in p.parts)).hexdigest()
        with zipfile.ZipFile(out, 'x', zipfile.ZIP_DEFLATED) as archive:
            for name, path in sorted(files.items()):
                archive.writestr(zipfile.ZipInfo(name), path.read_bytes(), compress_type=zipfile.ZIP_DEFLATED)
            archive.writestr(zipfile.ZipInfo('TLDVR/build.txt'), (version+' / SHA256 '+source_hash+'\n').encode('ascii'))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--core', type=Path, required=True)
    parser.add_argument('--diagnostics', type=Path, required=True)
    parser.add_argument('--runtime-data', type=Path, required=True)
    parser.add_argument('--version', required=True)
    parser.add_argument('--out', type=Path, required=True)
    parser.add_argument('--prior-payload', type=Path)
    args = parser.parse_args()
    build_payload(args.core, args.diagnostics, args.runtime_data, args.version, args.out, args.prior_payload)
