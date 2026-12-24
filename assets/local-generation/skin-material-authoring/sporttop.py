from pathlib import Path
from PIL import Image
import numpy as np
import argparse
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--paperdoll',type=Path,required=True)
parser.add_argument('--out',type=Path,required=True)
args=parser.parse_args()
w=args.out
img=np.array(Image.open(args.paperdoll).convert('RGBA'));teal=(img[:,:,1].astype(float)-img[:,:,0]>7)&(img[:,:,0]<125)&(img[:,:,3]>160)
nx,ny=900,640
x=np.linspace(-.25,.25,nx)[None,:];ax=abs(x);y=np.linspace(1.58,1.195,ny)[:,None]
def sm(a,b,k):
 t=np.clip((k-a)/(b-a),0,1);return t*t*(3-2*t)
def blend(a,b,t):return a*(1-t[...,None])+b*t[...,None]
bounds=[0,.028,.046,.060,.073,.084,.096,.108,.119,.132,.144,.154,.165,.18,.205,.25]
front=[1.354,1.358,1.370,1.397,1.438,1.494,1.55,1.55,1.511,1.429,1.372,1.349,1.327,1.304,1.283,1.26]
back=[1.413,1.412,1.418,1.439,1.471,1.51,1.55,1.55,1.524,1.456,1.400,1.368,1.342,1.318,1.294,1.26]
def panel(top,frontside):
 hi=np.interp(ax,bounds,top);lo=1.238-.012*sm(.07,.17,ax)
 yfrac=np.clip((hi-y)/(hi-lo),0,1)
 px=np.clip(np.rint(256-x[0]*558).astype(int),163,349)
 first=[];last=[]
 for i in px:
  yy=np.where(teal[191:361,i])[0]+191
  first.append(yy.min() if len(yy) else 310);last.append(yy.max() if len(yy) else 348)
 a=np.array(first);b=np.array(last)
 # Map only the source artwork inside the garment, so the 2D silhouette never leaks into the side panel.
 py=np.rint(a+2+yfrac*np.maximum(0,b-a-4)).astype(int);rgb=img[py,px,:3].astype(float)
 base=np.array([81.,97.,99.])+np.zeros_like(rgb)
 if frontside:
  ok=teal[py,px]*sm(.175,.130,ax)*sm(1.481,1.439,y)
  base=blend(base,rgb,ok*.9)
 base=blend(base,np.array([47.,61.,63.]),1-sm(.003,.013,y-lo))
 base=blend(base,np.array([54.,69.,71.]),1-sm(.002,.006,hi-y))
 alpha=sm(-.0006,.0006,y-lo)*(1-sm(-.0006,.0006,y-hi))*255
 return np.concatenate([base,alpha[:,:,None]],axis=2).round().clip(0,255).astype('uint8')
for label,curve,f in [('Vorne',front,True),('Hinten',back,False)]:
 Image.fromarray(panel(curve,f)).save(w/('Sporttop_'+label+'.png'))
