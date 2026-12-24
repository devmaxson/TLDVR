"""Rest-space pattern of the female sport top. The underarm edge descends into the side band."""
from pathlib import Path
import numpy as np
from PIL import Image
import argparse
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--paperdoll',type=Path,required=True)
parser.add_argument('--out',type=Path,required=True)
args=parser.parse_args()
W=args.out
source=np.asarray(Image.open(args.paperdoll))
X=np.linspace(-.26,.26,1024)[None,:];A=abs(X);Z=np.linspace(1.59,1.17,900)[:,None]
def sm(a,b,v):
 t=np.clip((v-a)/(b-a),0,1);return t*t*(3-2*t)
def curve(x,y):
 # Smooth piecewise Hermite interpolation with bounded local slopes.
 x=np.array(x);y=np.array(y);s=np.diff(y)/np.diff(x);g=np.r_[s[0],(s[:-1]+s[1:])*.5,s[-1]]
 for i in range(1,len(x)-1):
  if s[i-1]*s[i]<=0:g[i]=0
 k=np.clip(np.searchsorted(x,A)-1,0,len(x)-2);d=x[k+1]-x[k];t=np.clip((A-x[k])/d,0,1)
 return (2*t**3-3*t*t+1)*y[k]+(t**3-2*t*t+t)*d*g[k]+(-2*t**3+3*t*t)*y[k+1]+(t**3-t*t)*d*g[k+1]
for back in (False,True):
 a=[0,.026,.046,.062,.075,.087,.098,.112,.121,.129,.135,.141,.148,.155,.163,.177,.205,.26]
 front=[1.353,1.357,1.374,1.407,1.452,1.505,1.565,1.573,1.545,1.503,1.451,1.401,1.365,1.333,1.311,1.302,1.298,1.298]
 rear=[1.41,1.414,1.427,1.449,1.481,1.526,1.565,1.573,1.547,1.508,1.462,1.417,1.372,1.337,1.312,1.302,1.298,1.298]
 hi=curve(a,rear if back else front);lo=1.237-.008*sm(.08,.17,A)
 alpha=sm(-.00045,.00045,Z-lo)*sm(-.00045,.00045,hi-Z)
 rgb=np.zeros((Z.size,X.size,3))+[78.,94.,96.]
 if not back:
  px=np.rint(256-X*550).astype(int).clip(0,511);py=np.rint(348-(Z-1.237)*540).astype(int).clip(0,1023)
  c=source[py,px,:3].astype(float);valid=(c[:,:,1]-c[:,:,0]>7)&(c[:,:,0]<125)
  strength=.32*valid*sm(.130,.096,A)*sm(1.385,1.36,Z)
  rgb+=(c-[78.,94.,96.])*strength[:,:,None]
 # The two bound edges follow the same cut; distances are corrected at steep parts of the strap.
 slope=np.gradient(hi,X[0],axis=1);bound=(hi-Z)/np.sqrt(1+slope*slope)
 trim=np.maximum(1-sm(.007,.009,Z-lo),1-sm(.002,.0038,bound))
 rgb=rgb*(1-trim[:,:,None])+np.array([46.,60.,62.])*trim[:,:,None]
 Image.fromarray(np.dstack([np.clip(rgb,0,255),255*alpha]).astype('uint8')).save(W/('Sporttop_'+('Ruecken' if back else 'Brust')+'.png'))
