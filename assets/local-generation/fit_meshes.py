"""Apply authored wardrobe fits to locally extracted, matching native meshes."""
import argparse
from collections import defaultdict
from pathlib import Path
import gzip
import json
import re
import struct

import numpy as np
from extract_textures import file_hash, sha

HERE = Path(__file__).resolve().parent


def build(row,source):
    with np.load(source) as native:
        v=np.asarray(native['v'],dtype='d')
        n=np.asarray(native['normals'],dtype='d')[:,:3]
        uv=np.rint(native['uv']*65535).astype('i4')
        native_chart=np.asarray(native['uv'],dtype='d')
        f=np.vstack([native[k] for k in native.files if k.startswith('f')])
    vertex=np.asarray(row['nativeVertices'],dtype='i4')
    if vertex.ndim!=1 or vertex.min()<0 or vertex.max()>=len(v):
        raise ValueError('Invalid native vertex correspondence')
    nv=len(vertex)
    design=np.column_stack((v[vertex],np.ones(nv)))
    if 'alignments' in row:
        alignments=np.asarray(row['alignments'],dtype='d')
        groups=np.asarray(row['alignmentGroups'],dtype='i4')
        if alignments.ndim!=3 or alignments.shape[1:]!=(4,3) or not np.isfinite(alignments).all() or groups.shape!=(nv,) or groups.min()<0 or groups.max()>=len(alignments):
            raise ValueError('Invalid garment component alignment')
        aligned=np.empty((nv,3),'d');normal=np.empty((nv,3),'d')
        for i,alignment in enumerate(alignments):
            selected=groups==i
            aligned[selected]=design[selected]@alignment
            normal[selected]=n[vertex[selected]]@np.linalg.inv(alignment[:3]).T
    else:
        alignment=np.asarray(row['alignment'],dtype='d')
        if alignment.shape!=(4,3) or not np.isfinite(alignment).all():
            raise ValueError('Invalid garment alignment')
        aligned=design@alignment
        normal=n[vertex]@np.linalg.inv(alignment[:3]).T
    normal/=np.maximum(np.linalg.norm(normal,axis=1,keepdims=True),1.e-12)
    corner_mode=row.get('cornerCorrespondence','geometry')
    if corner_mode not in ('geometry','uv','vertex'):raise ValueError('Invalid native mesh correspondence mode')
    identifiers=list(range(len(v))) if corner_mode=='vertex' else [tuple(uv[i]) if corner_mode=='uv' else (tuple(v[i]),tuple(uv[i])) for i in range(len(v))]
    inverse=defaultdict(list)
    for index,source in enumerate(vertex):
        inverse[identifiers[source]].append(index)
    chart=uv[vertex].copy()
    for i,du,dv in row.get('uvAdjustments',[]):
        if not 0<=i<nv or abs(du)>66 or abs(dv)>66:
            raise ValueError('Invalid fitted UV adjustment')
        chart[i]+=(du,dv)
    triangles=[];edits=0
    for item in row['nativeFaces']:
        if item[0]==-1:
            if len(item)!=4 or min(item[1:])<0 or max(item[1:])>=nv:
                raise ValueError('Invalid authored topology edit')
            triangles.extend(item[1:]);edits+=1;continue
        face,one,two,three,a,b,c=item
        if not 0<=face<len(f) or sorted((one,two,three))!=[0,1,2]:
            raise ValueError('Invalid native face reference')
        for corner,slot in ((one,a),(two,b),(three,c)):
            matches=inverse[identifiers[f[face,corner]]]
            if not 0<=slot<len(matches):
                raise ValueError('Invalid native corner correspondence')
            triangles.append(matches[slot])
    if edits!=row.get('editedFaceCount',0) or edits>.1*len(row['nativeFaces']):
        raise ValueError('Unexpected authored topology change')
    compression=row['compression']
    if row.get('format')=='json':
        def finish(base,offsets,remainder,integers,negative_zeros):
            data=(base+np.asarray(offsets,dtype='d')).ravel()
            for index,correction in remainder:
                data[index]+=correction
            if not np.isfinite(data).all():
                raise ValueError('Invalid floating-point garment fit')
            result=data.tolist()
            for index in integers:
                if result[index]!=int(result[index]):
                    raise ValueError('Invalid integral value in fitted geometry')
                result[index]=int(result[index])
            for index in negative_zeros:
                if result[index]!=0:
                    raise ValueError('Invalid signed zero in fitted geometry')
                result[index]=-0.0
            return result
        int_fields=row['originalIntegers']
        signed_zeros=row.get('negativeZeros',{})
        delta_uv=np.zeros((nv,2),'d')
        for i,du,dv in row['uvOffsets']:
            bound=2.0 if row.get('authoredChartEdits',False) else .0011
            if not 0<=i<nv or abs(du)>bound or abs(dv)>bound:
                raise ValueError('Invalid floating-point UV adjustment')
            delta_uv[i]=(du,dv)
        payload={
            'v':finish(aligned,row['fitOffsets'],row['positionRemainders'],int_fields['v'],signed_zeros.get('v',[])),
            'uv':finish(native_chart[vertex],delta_uv,row['uvRemainders'],int_fields['uv'],signed_zeros.get('uv',[])),
            'normals':finish(normal,row['normalAdjustments'],row['normalRemainders'],int_fields['normals'],signed_zeros.get('normals',[])),
            'ids':np.asarray(row['bones'],dtype='i4').ravel().tolist(),
            'weights':row['originalWeights'],
            'tri':triangles,
        }
        if 'sourceIndices' in row:
            payload.update(source=row['sourceIndices'],handTriangles=[])
        raw=json.dumps(payload,separators=(',',':'),ensure_ascii=False).encode('utf8')
        if compression==0:return raw
        if compression not in range(1,10):raise ValueError('Invalid fitted mesh encoding')
        return gzip.compress(raw,compresslevel=compression,mtime=0)
    positions=np.rint(aligned*10500).astype('i4')+np.asarray(row['fitOffsets'],dtype='i4')
    normals=np.rint(normal*127).astype('i4')+np.asarray(row['normalAdjustments'],dtype='i4')
    bones=np.asarray(row['bones'],dtype='i4')
    weights=np.asarray(row['boneWeights'],dtype='i4')
    if positions.shape!=(nv,3) or positions.min()<-32768 or positions.max()>32767:
        raise ValueError('Invalid fitted positions')
    if normals.shape!=(nv,3) or normals.min()<-128 or normals.max()>127:
        raise ValueError('Invalid fitted normal vectors')
    if bones.shape!=(nv,4) or weights.shape!=(nv,4) or bones.min()<0 or bones.max()>255 or weights.min()<0 or weights.max()>255:
        raise ValueError('Invalid fitted skeleton binding')
    buffers=[positions.astype('<i2').tobytes(),normals.astype('i1').tobytes(),
             chart.astype('<i4').tobytes(),bones.astype('u1').tobytes(),weights.astype('u1').tobytes(),
             np.asarray(triangles,dtype='<u4').tobytes()]
    if compression not in (6,9):
        raise ValueError('Invalid fitted mesh encoding')
    return gzip.compress(struct.pack('<iii',15201,nv,len(triangles))+b''.join(buffers),compresslevel=compression,mtime=0)


def generate(gear,recipe,out):
    gear=gear.resolve();out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):
        raise ValueError('Use an empty output directory')
    expected=json.loads((HERE/'required-assets.json').read_text('utf8'))
    stock=json.loads((gear/'OriginalGear.json').read_text('utf8'))
    output={};(out/'Data').mkdir()
    for name,row in recipe.items():
        if not re.fullmatch(r'(?:[a-f0-9]{64}\.fbmesh|[a-f0-9]{24}\.mesh)',name):
            raise ValueError('Invalid fitted mesh identifier')
        ref=stock[row['gear']]
        source=gear/ref['path']
        if not source.resolve().is_relative_to(gear) or source.is_symlink() or file_hash(source)!=ref['sha256']:
            raise ValueError('Local native mesh identity changed')
        raw=build(row,source)
        if sha(raw)!=expected[name]['sha256']:
            raise ValueError('Fitted mesh identity mismatch: '+name)
        (out/'Data'/name).write_bytes(raw)
        output[name]={'path':'Data/'+name,'sha':sha(raw)}
    (out/'Resources.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--gear',type=Path,required=True)
    parser.add_argument('--recipe',type=Path,default=HERE/'fitted-mesh-recipe.json')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally reproduced fitted meshes:',len(generate(args.gear,json.loads(args.recipe.read_text('utf8')),args.out)))


if __name__=='__main__':
    main()
