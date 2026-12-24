"""Rebuild legacy clothing that combines inventory meshes with native FPH sleeves."""
import argparse
from collections import defaultdict
import gzip
import json
from pathlib import Path
import re

import numpy as np
from scipy.spatial.transform import Rotation
from extract_textures import file_hash,sha

HERE=Path(__file__).resolve().parent


def load_gear(folder,key,index):
    row=index[key];path=folder/row['path']
    if not path.resolve().is_relative_to(folder.resolve()) or path.is_symlink() or file_hash(path)!=row['sha256']:
        raise ValueError('Changed local original clothing source')
    with np.load(path) as file:return {k:file[k] for k in file.files}


def sleeve_binding(fp,rig):
    # This is the original wardrobe's upper/lower arm retarget: positions and
    # skin influences come from the locally extracted native FPH rig.
    names=rig['names'];bones=np.asarray(rig['bones']).reshape(-1,3)
    original_names=list(fp['names']);ids=fp['ids'].astype('i4');weights=fp['weights'];v=fp['v']
    result=np.zeros_like(v);remapped=np.zeros_like(ids)
    for side in ('Left','Right'):
        arm,elbow,wrist=[names.index(side+n+'_jnt') for n in ('UpArm','Elbow','Hand')]
        source=[original_names.index(side+n) for n in ('ShoulderJoint','ElbowJoint','WristJoint')]
        src=fp['bind'][source,:3,3];dst=bones[[arm,elbow,wrist]]
        for i,name in enumerate(original_names):
            w=(weights*(ids==i)).sum(1)
            if not np.any(w>0) or not name.startswith(side):continue
            upper='Shoulder' in name or 'UpperArm' in name;start=0 if upper else 1
            a=src[start+1]-src[start];b=dst[start+1]-dst[start]
            ratio=np.linalg.norm(b)/np.linalg.norm(a)
            rot,_=Rotation.align_vectors([b/np.linalg.norm(b)],[a/np.linalg.norm(a)])
            result+=w[:,None]*(dst[start]+rot.apply(v-src[start])*ratio)
            remapped[ids==i]=arm if upper else wrist if 'Palm' in name else elbow
    out_ids=np.zeros_like(ids);out_weights=np.zeros_like(weights)
    for i in range(len(v)):
        joints=np.unique(remapped[i][weights[i]>0])
        values=np.asarray([weights[i][remapped[i]==joint].sum() for joint in joints])
        order=np.argsort(-values)
        out_ids[i,:len(joints)]=joints[order];out_weights[i,:len(joints)]=values[order]/values.sum()
    if not np.isfinite(result).all() or not np.isfinite(out_weights).all():raise ValueError('Invalid native sleeve retarget')
    return result,out_ids,out_weights


def sources(body,fp,rig,row):
    torso=np.asarray(body['v'],dtype='d');design=np.column_stack((torso,np.ones(len(torso))))
    matrices=np.asarray(row['torsoAlignments'],dtype='d');groups=np.asarray(row['torsoGroups'],dtype='i4')
    if matrices.ndim!=3 or matrices.shape[1:]!=(4,3) or groups.shape!=(len(torso),) or groups.min()<0 or groups.max()>=len(matrices):raise ValueError('Invalid torso fit alignment')
    torso_pos=np.empty_like(torso);torso_norm=np.empty_like(torso)
    for i,matrix in enumerate(matrices):
        selected=groups==i
        torso_pos[selected]=design[selected]@matrix
        torso_norm[selected]=body['normals'][selected,:3]@np.linalg.inv(matrix[:3]).T
    torso_norm/=np.maximum(np.linalg.norm(torso_norm,axis=1,keepdims=True),1.e-12)
    sleeve,sleeve_ids,sleeve_weights=sleeve_binding(fp,rig)
    faces=np.vstack([body[k] for k in body if k.startswith('f')]+[fp[k]+len(torso) for k in fp if k.startswith('f')])
    return (np.vstack((torso_pos,sleeve)),np.vstack((torso_norm,fp['normals'][:,:3])),np.vstack((body['uv'],fp['uv'])),
            sleeve_ids,sleeve_weights,faces)


def apply(base,recipe):
    delta,rem,ints,zeros=recipe
    result=np.asarray(base,dtype='d').ravel()+np.asarray(delta,dtype='d').ravel()
    for i,correction in rem:result[i]+=correction
    if not np.isfinite(result).all():raise ValueError('Invalid authored clothing correction')
    values=result.tolist()
    for i in ints:
        if values[i]!=int(values[i]):raise ValueError('Invalid integral clothing value')
        values[i]=int(values[i])
    for i in zeros:
        if values[i]!=0:raise ValueError('Invalid signed-zero clothing value')
        values[i]=-0.0
    return values


def weight_base(ids,weights,target):
    result=[]
    for original,w,bones in zip(ids,weights,target):
        values=defaultdict(float)
        for i,value in zip(original,w):values[int(i)]+=float(value)
        result.append([values.pop(int(bone),0.) for bone in bones])
    return np.asarray(result,dtype='d')


def recompute_normals(v,tri,fallback):
    normals=np.zeros_like(v)
    f=np.asarray(tri,dtype='i4').reshape(-1,3)
    face=np.cross(v[f[:,1]]-v[f[:,0]],v[f[:,2]]-v[f[:,0]])
    for corner in range(3):np.add.at(normals,f[:,corner],face)
    length=np.linalg.norm(normals,axis=1,keepdims=True)
    return np.where(length>1.e-12,normals/np.maximum(length,1.e-12),fallback)


def build(row,body,fp,rig):
    base,normals,uv,sleeve_ids,sleeve_weights,source_faces=sources(body,fp,rig,row)
    native_count=len(base);torso_count=len(body['v'])
    fitted_pos=apply(base,row['nativePositions']);native_pos=np.asarray(fitted_pos).reshape(-1,3)
    extra_source=np.asarray(row['extraVertices'],dtype='i4')
    if len(extra_source) and (extra_source.min()<0 or extra_source.max()>=native_count):raise ValueError('Invalid authored cuff correspondence')
    extra_pos=apply(native_pos[extra_source],row['extraPositions']) if len(extra_source) else []
    pos=fitted_pos+extra_pos;nv=len(pos)//3
    chart=apply(uv,row['nativeUv'])+row['extraUv']
    ids=np.asarray(row['ids'],dtype='i4').reshape(-1,4)
    if len(ids)!=nv:raise ValueError('Invalid reduced garment rig')
    sleeve_base=weight_base(sleeve_ids,sleeve_weights,ids[torso_count:native_count])
    weight=row['torsoWeights']+apply(sleeve_base,row['sleeveWeights'])+row['extraWeights']
    triangles=[]
    for item in row['faces']:
        if item[0]==-1:
            if len(item)!=4 or min(item[1:])<0 or max(item[1:])>=nv:raise ValueError('Invalid authored garment seam')
            triangles.extend(item[1:]);continue
        face,a,b,c=item
        if not 0<=face<len(source_faces) or sorted((a,b,c))!=[0,1,2]:raise ValueError('Invalid original clothing face')
        triangles.extend(source_faces[face,[a,b,c]].tolist())
    fallback=np.vstack((normals,normals[extra_source]))
    normal_base=recompute_normals(np.asarray(pos).reshape(-1,3),triangles,fallback)
    normal=apply(normal_base,row['normalAdjustments'])
    data={'v':pos,'uv':chart,'normals':normal,'ids':ids.ravel().tolist(),'weights':weight,'tri':triangles}
    if 'sourceIndices' in row:data.update(source=row['sourceIndices'],handTriangles=[])
    if len(chart)!=2*nv or len(weight)!=4*nv:raise ValueError('Invalid garment binding size')
    compression=row['compression']
    if compression not in range(1,10):raise ValueError('Invalid clothing mesh encoding')
    return gzip.compress(json.dumps(data,separators=(',',':'),ensure_ascii=False).encode('utf8'),compresslevel=compression,mtime=0)


def generate(gear,actor_catalog,recipe,out):
    gear=gear.resolve();actor_catalog=actor_catalog.resolve();recipe=recipe.resolve();out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty output directory')
    expected=json.loads((HERE/'required-assets.json').read_text('utf8'))
    sources_index=json.loads((gear/'OriginalGear.json').read_text('utf8'))
    actor_index=json.loads((actor_catalog/'Resources.json').read_text('utf8'))
    manifest=json.loads((recipe/'index.json').read_text('utf8'))
    cache={};output={};(out/'Data').mkdir()
    for actor,items in manifest.items():
        if actor not in ('Astrid','Mackenzie'):raise ValueError('Invalid wardrobe actor')
        key=actor+'.json';data=(actor_catalog/'Data'/key).read_bytes()
        if sha(data)!=actor_index[key]['sha']:raise ValueError('Changed local rig metadata')
        rig=json.loads(gzip.decompress(data))
        for name in items:
            if not re.fullmatch(r'[a-f0-9]{24}\.mesh',name):raise ValueError('Invalid mixed garment identifier')
            row=json.loads((recipe/actor/(name+'.json')).read_text('utf8'))
            for source in (row['torso'],row['sleeve']):
                if source not in cache:cache[source]=load_gear(gear,source,sources_index)
            raw=build(row,cache[row['torso']],cache[row['sleeve']],rig)
            if sha(raw)!=expected[name]['sha256']:raise ValueError('Mixed garment identity mismatch: '+name)
            (out/'Data'/name).write_bytes(raw);output[name]={'path':'Data/'+name,'sha':sha(raw)}
    (out/'Resources.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--gear',type=Path,required=True)
    parser.add_argument('--actor-catalog',type=Path,required=True)
    parser.add_argument('--recipe',type=Path,default=HERE/'mixed-garment-recipes')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally recreated mixed native garment fits:',len(generate(args.gear,args.actor_catalog,args.recipe,args.out)))


if __name__=='__main__':main()
