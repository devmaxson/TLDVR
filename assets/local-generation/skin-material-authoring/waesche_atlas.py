"""Wrap the original female front artwork and continue its cut around the back."""
from PIL import Image
import numpy as np
from pathlib import Path
import argparse
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--paperdoll',type=Path,required=True)
parser.add_argument('--out',type=Path,required=True)
args=parser.parse_args()
W=args.out
im=np.array(Image.open(args.paperdoll).convert('RGBA'))
H,Wd=1024,1536
ang=(np.arange(Wd)+.5)/Wd*2*np.pi-np.pi
y=np.linspace(1.542,.755,H)[:,None];sn=np.sin(ang)[None,:];co=np.cos(ang)[None,:]
height=[.755,.812,.85,.888,.916,.954,.985,1.015,1.043,1.085,1.128,1.167,1.202,1.226,1.242,1.262,1.293,1.325,1.355,1.383,1.408,1.435,1.455,1.475,1.49,1.515]
pixel=[619,577,558,545,533,515,496,479,461,439,416,393,373,359,349,338,319,301,283,266,249,233,221,208,200,187]
def smooth(a,b,x):
 t=np.clip((x-a)/(b-a),0,1);return t*t*(3-2*t)
def blend(a,b,t):return a*(1-t[...,None])+b*t[...,None]
u=np.interp(y,height,pixel)
span=np.interp(y,[.75,.89,.96,1.04,1.17,1.24,1.355,1.435,1.49,1.542],[105,103,104,94,77,78,86,88,73,53])
x=np.clip((256-sn*span).round().astype(int),0,511)
orig=im[np.clip(np.rint(u).astype(int),0,1023),x,:3]
real_skin=(orig[:,:,1].astype(float)-orig[:,:,0]<6)&(orig.mean(axis=2)>101)
body=blend(np.full_like(orig,164,dtype=float)*[1.018,1,.987],orig,smooth(-.05,.60,co)*real_skin*.8)
teal=(im[:,:,1].astype(float)-im[:,:,0]>7)&(im[:,:,0]<125)&(im[:,:,3]>160)
def edges(x,y0,y1):
 out=[]
 for i in x:
  iy=np.where(teal[y0:y1+1,i])[0]+y0
  out.append((iy.min(),iy.max()) if len(iy) else (y1-2,y1))
 return np.array(out).T
def source_color(px,hi,lo,f):
 yy=np.clip(hi+np.clip(f,0,1)*(lo-hi),0,1023)
 return im[np.rint(yy).astype(int),px,:3].astype(float)
# Anatomical waist and leg openings get the original front panel stretched between their measured edges.
px=np.rint(256-103*sn[0]).astype(int);hi,lo=edges(px,465,573)
top=1.005+.022*abs(sn)**1.65
bottom=.818+.084*abs(sn)**1.4+.013*(1-co)/2
f=(top-y)/(top-bottom)
front=source_color(px,hi,lo,f)
base=blend(np.full_like(front,81.)*[1,1.19,1.20],np.full_like(front,48.)*[1,1.25,1.29],1-smooth(.035,.09,f))
base=blend(base,np.full_like(front,58.)*[1,1.21,1.24],smooth(.955,.99,f))
cloth=blend(base,front,smooth(.02,.68,co))
coverage=smooth(-.0016,.0016,y-bottom)*(1-smooth(-.0016,.0016,y-top))
body=blend(body,cloth,coverage)
# The front neckline, straps and armholes are sampled from the sport top in the Paper Doll.
px=np.rint(256-94*sn[0]).astype(int);hi,lo=edges(px,191,361)
fy=np.interp(hi,pixel[::-1],height[::-1])[None,:]
lwr=1.232-.010*abs(sn)**1.6
# Scoop back with straps over the shoulders and a low, narrow opening under each arm.
ax=abs(sn);back=1.402+.109*smooth(.30,.68,ax)-.165*smooth(.80,.995,ax)
upper=back*(1-smooth(-.18,.28,co))+fy*smooth(-.18,.28,co)
f=(upper-y)/np.maximum(upper-lwr,.001);front=source_color(px,hi,lo,f)
base=blend(np.full_like(front,81.)*[1,1.18,1.21],np.full_like(front,48.)*[1,1.25,1.28],smooth(.90,.975,f))
base=blend(base,np.full_like(front,59.)*[1,1.2,1.23],1-smooth(.025,.065,f))
cloth=blend(base,front,smooth(.025,.60,co))
coverage=smooth(-.001,.001,y-lwr)*(1-smooth(-.001,.001,y-upper))
body=blend(body,cloth,coverage)
Image.fromarray(np.clip(np.rint(body),0,255).astype('uint8')).save(W/'Astrid_Sportwaesche.png')
