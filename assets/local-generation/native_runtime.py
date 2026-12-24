"""Read the exact Windows OpenXR binaries from Unity's official package."""
import hashlib
from pathlib import Path
import tarfile
import zipfile


FILES = {
    'package/Runtime/windows/x64/UnityOpenXR.dll':
        'a1d3e2123e52410a2e966ce90857e0c7289dfa8dc60cfcc20dec3e93f4adce6d',
    'package/RuntimeLoaders/windows/x64/openxr_loader.dll':
        'fed37528996fd91960abe747ee7abb0b7d940827556acbb88c36696950e28528',
}


def prepare(package, output):
    with tarfile.open(package, 'r:gz') as upstream, zipfile.ZipFile(output, 'x') as archive:
        for name, expected in sorted(FILES.items()):
            member = upstream.getmember(name)
            if not member.isfile():
                raise ValueError('Invalid native OpenXR package')
            with upstream.extractfile(member) as stream:
                data = stream.read()
            if hashlib.sha256(data).hexdigest() != expected:
                raise ValueError('Unexpected native OpenXR library identity')
            archive.writestr(zipfile.ZipInfo('tld_Data/Plugins/x86_64/' + Path(name).name), data)
