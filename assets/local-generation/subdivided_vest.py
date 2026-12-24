"""Recreate the fitted carrier by subdividing the player's original vest mesh."""
import argparse
import gzip
import json
from pathlib import Path
import numpy as np
from extract_textures import sha
from mixed_garment import apply,load_gear,recompute_normals

HERE=Path(__file__).resolve().parent


def subdivision(v,uv,norm,faces,rounds):
    for selected in rounds:
        split_edges=np.asarray(selected,dtype='i4')
        edges=np.sort(np.stack((faces,np.roll(faces,-1,axis=1)),axis=-1),axis=-1)
        unique,inv=np.unique(edges.reshape(-1,2),axis=0,return_inverse=True)
        lookup={tuple(edge):i for i,edge in enumerate(unique)}
        chosen=np.array([lookup[tuple(edge)] for edge in split_edges],dtype='i4')
        if not np.array_equal(unique[chosen],split_edges):raise ValueError('Invalid native vest subdivision')
        mid=np.full(len(unique),-1,dtype='i4');mid[chosen]=len(v)+np.arange(len(chosen));middles=mid[inv].reshape(-1,3)
        new=[]
        for tri,values in zip(faces,middles):
            active=np.flatnonzero(values>=0);count=len(active)
            if count==0:new.append(tri);continue
            if count==3:
                a,b,c=tri;l,m,r=values;new.extend(((a,l,r),(l,b,m),(r,m,c),(l,m,r)));continue
            k=int(active[0] if count==1 else (np.flatnonzero(values<0)[0]+1)%3)
            a,b,c=np.roll(tri,-k);l,m,r=np.roll(values,-k)
            if count==1:new.extend(((a,l,c),(l,b,c)))
            else:new.extend(((l,b,m),(a,l,m),(a,m,c)))
        faces=np.asarray(new,dtype='i4')
        v=np.vstack((v,v[split_edges].mean(1)));uv=np.vstack((uv,uv[split_edges].mean(1)));norm=np.vstack((norm,norm[split_edges].mean(1)))
    return v,uv,norm,faces


def build(row,source):
    v,uv,norm,faces=subdivision(source['v'].astype('d'),source['uv'].astype('d'),source['normals'][:,:3].astype('d'),
                                np.vstack([source[k] for k in source if k.startswith('f')]),row['subdivisionEdges'])
    aligned=np.column_stack((v,np.ones(len(v))))@np.asarray(row['alignment'],dtype='d')
    pos=apply(aligned,row['fitOffsets'])
    coords=apply(uv,row['chartAdjustments'])
    tri=[]
    for index,a,b,c in row['faces']:
        if not 0<=index<len(faces) or sorted((a,b,c))!=[0,1,2]:raise ValueError('Invalid vest surface reference')
        tri.extend(faces[index,[a,b,c]].tolist())
    normal=apply(recompute_normals(np.asarray(pos).reshape(-1,3),tri,norm),row['normalAdjustments'])
    data={'v':pos,'uv':coords,'normals':normal,'ids':row['bones'],'weights':row['weights'],'tri':tri}
    level=row['compression']
    if level not in range(1,10):raise ValueError('Invalid vest encoding')
    return gzip.compress(json.dumps(data,separators=(',',':'),ensure_ascii=False).encode('utf8'),compresslevel=level,mtime=0)


def generate(gear,recipe,out):
    out=out.resolve()
    if not out.is_dir() or any(out.iterdir()):raise ValueError('Use an empty output directory')
    expected=json.loads((HERE/'required-assets.json').read_text('utf8'))
    index=json.loads((gear/'OriginalGear.json').read_text('utf8'));native=load_gear(gear,'GEAR_BallisticVest',index)
    output={};(out/'Data').mkdir()
    for key,row in recipe.items():
        if key not in ('7060bc16f386cd4af27cc6f5.mesh','de2ef7fac61d1db3f8c74ac7.mesh'):raise ValueError('Invalid fitted carrier identity')
        raw=build(row,native)
        if sha(raw)!=expected[key]['sha256']:raise ValueError('Fitted carrier identity mismatch')
        (out/'Data'/key).write_bytes(raw);output[key]={'path':'Data/'+key,'sha':sha(raw)}
    (out/'Resources.json').write_text(json.dumps(output,indent=2,sort_keys=True)+'\n','utf8')
    return output


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--gear',type=Path,required=True)
    parser.add_argument('--recipe',type=Path,default=HERE/'vest-recipe.json')
    parser.add_argument('--out',type=Path,required=True)
    args=parser.parse_args()
    print('Locally recreated original carrier subdivisions:',len(generate(args.gear,json.loads(args.recipe.read_text('utf8')),args.out)))


if __name__=='__main__':main()
