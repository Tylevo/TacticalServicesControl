"""Generate an original 4K rescue livery, panel recess normals and a Unity gloss/metal map from surface coordinates."""
import sys,cv2 as cv,numpy as np
from pathlib import Path
cv.setNumThreads(5)
P=np.load(sys.argv[1],mmap_mode='r')
out=Path(sys.argv[3]);out.mkdir(exist_ok=True)
S=P.shape[0]
logo=cv.imread(sys.argv[2],-1)[:,:,3]
def word(w):
 a=np.zeros((150,170*len(w)),np.uint8)
 cv.putText(a,w,(12,124),cv.FONT_HERSHEY_DUPLEX,4.8,255,9,cv.LINE_AA)
 x,y,W,H=cv.boundingRect(a);return a[y:y+H,x:x+W]
number=word('17');number[:,int(number.shape[1]*.72):int(number.shape[1]*.75)]=0
serial=word('P2V   017');rescue=word('RESCUE');lift=word('LIFT');sh=word('KEEP CLEAR')
rng=np.random.default_rng(41021)
def cloud(n):
 return cv.resize(rng.normal(0,1,(n,n)).astype('f'),(S,S),interpolation=cv.INTER_CUBIC)
N=cloud(42)*2.8+cloud(96)*1.8+cloud(197)*1.7+cloud(672)*1.6+cloud(1825)*1.5
def clip(x):return np.clip(x,0,1)
def line(x,w):return clip(.5+(w-abs(x))*148)
def rep(x,p):return abs(x-np.round(x/p)*p)
# Original paint codes in sRGB
mid=[72,82,87];lower=[99,106,108];black=[33,40,43];boot=[40,48,53];yellow=[214,148,50];ink=[200,208,201]
def bake(D,noise):
 X,Y,Z,T=D.T
 x=abs(X);y=Y;z=Z; side=np.sign(X)
 c=np.zeros((len(x),3),np.float32)+np.float32(mid)
 h=np.zeros_like(x)
 gl=np.full_like(x,106); metal=np.full_like(x,34)
 def coat(w,rgb):
  if w.dtype==bool:c[w]=rgb
  else:
   a=w[:,None];c[:]=c*(1-a)+np.float32(rgb)*a
 def stamp(g,mask,u,v,du,dv,col=ink):
  p=mask&(abs(u)<du*.5)&(abs(v)<dv*.5)
  if not np.any(p):return
  xi=np.int32((u[p]/du+.5)*(g.shape[1]-1));yi=np.int32((.5-v[p]/dv)*(g.shape[0]-1))
  a=g[yi,xi,None].astype('f')/255
  c[p]=c[p]*(1-a)+np.float32(col)*a
 def pane(a,b,mask,da,db):
  A=rep(a,da);B=rep(b,db)
  seam=mask*np.maximum(line(A,.0055),line(B,.005))
  riv=mask*np.maximum(line(A-.033,.010)*line(rep(b,.103),.009),line(B-.030,.009)*line(rep(a,.105),.009))
  pat=np.sin(np.floor(a/da)*993.13+np.floor(b/db)*557.32)
  c[:]+=((mask*pat*4)-(seam*32)-(riv*23)+mask*line(np.minimum(A,B)-.012,.006)*10)[:,None]
  h[:]+=-seam*.7+riv*.49
  gl[:]+=pat*mask*15
 def rim(t,mask,w=.012):
  l=line(t,w)*mask
  c[:]+=(-l*47+line(t-.023,.008)*mask*15)[:,None]
  h[:]-=l
 def panel(u,v,w,hgt,mask,r=.04):
  dx=abs(u)-w/2+r;dy=abs(v)-hgt/2+r
  t=np.sqrt(np.maximum(dx,0)**2+np.maximum(dy,0)**2)+np.minimum(np.maximum(dx,dy),0)-r
  rim(t,mask);c[:]+=(mask*(t<0)*6)[:,None]
  return mask&(t<0)
 body=T==0;wing=(T==1)|(T==9);stab=T==2;eng=T==3;pod=T==4;tip=T==5;fin=T==6;prop=T==8
 zc=-1.52+np.maximum(-y-4,0)*.135-np.maximum(y-10,0)*.094
 ang=np.arctan2(x,z-zc)
 coat(body&(z<zc-.54+.02*y),lower)
 coat(body&(y>8.66)&(z>-.89-.106*(y-10)),boot)
 coat(body&(y>12.91),black)
 tailcut=y+.35*(z+1)
 coat(body&(tailcut<-5.78)&(tailcut>-7.03),boot)
 coat(body&((abs(tailcut+6.44)<.275)|(abs(tailcut+6.85)<.042)),yellow)
 coat(body&(y<-10.0),boot)
 pane(y-.66,ang*1.14,body,1.17,.695)
 for f in [12.95,11.22,8.65,-8.12,5.93]:
  rim(y-f,body,.011)
 # Vehicle and service identifiers
 stamp(number,body,side*(y-9.64),z+1.55,1.035,.695)
 stamp(logo,body,side*(y+2.15),z+1.24,3.68,1.415)
 stamp(serial,body,side*(y-9.58),z+2.084,.75,.085)
 stamp(rescue,body,side*(y-10.92),z+1.26,.45,.088,yellow)
 coat(body&(abs(z+1.255)<.027)&(abs(y-10.59)<.11),yellow)
 coat(body&(abs(z+1.255)<(.09-abs(y-10.48))*.94)&(y<10.48),yellow)
 panel(y-8.095,z+1.61,.77,1.36,body,.107)
 panel(y+3.94,z+1.235,.85,1.55,body,.12)
 panel(y-11.37,z+2.08,.72,.49,body,.08)
 for cy,cz in [(8.1,-1.4),(-3.93,-1.3),(11.37,-1.96),(7.7,-1.43)]:
  coat(body&(abs(y-cy)<.072)&(abs(z-cz)<.017),black)
 # Pickup hatch floor and service plates
 hatch=panel(y-4.406,X,2.46,1.5,body&(z<-2.1),.12)
 coat(hatch,[63,70,72]);rim(X,hatch)
 coat(hatch&((abs(x-.673)<.024)|(abs(abs(y-4.406)-1.128)<.025)),yellow)
 stamp(sh,hatch,-X,y-4.86,1.10,.104)
 panel(y-9.99,X,2.34,.67,body&(z<-2.6))
 for cy,cz in [(-.95,-2.18),(-1.68,-2.18),(7.28,-1.91),(12.11,-2.04)]:
  vent=panel(y-cy,z-cz,.55,.25,body,.028)
  coat(vent&(abs(y-cy)<.22)&(abs(z-cz)<.09)&(rep(y+.16*z,.058)<.017),[21,29,32])
 coat(fin,boot);coat(fin&(z>3.94),yellow); coat(fin&(z>4.28),boot)
 stripe=z-.205*(y+8)
 coat(fin&((abs(stripe-1.25)<.21)|(abs(stripe-.9)<.045)),yellow)
 pane(y,z,fin,1.06,.74)
 rim(y+8.63-.16*z,fin)
 stamp(logo,fin,side*(y+7.83),z-2.88,1.68,.646)
 stamp(serial,fin,side*(y+7.83),z-2.14,1.02,.132)
 coat(T==7,black)
 # Wing panels and rubber leading edges
 lead=5.95-.092*x
 coat(wing&(y>lead-.44),boot);coat(wing&(x>13.7),boot)
 coat(wing&(abs(x-13.92)<.177),yellow)
 pane(x-.49,y-.4,wing|stab,1.02,.965)
 rim(y-2.95-.073*x,wing)
 for a in [5.76,10.95,12.22]:
  panel(x-a,y-4.02,.69,.72,wing,.09)
 coat(stab&(x>4.48),boot)
 stamp(logo,wing&(X>0),np.where(T==1,x-8.62,8.62-x),y-3.47,3.94,1.52,[159,171,174])
 stamp(number,wing&(X<0),np.where(T==1,11.95-x,x-11.95),y-3.62,1.64,1.15)
 coat(tip,boot);coat(tip&((abs(y-5.91)<.2)|(abs(y-5.6)<.048)),yellow)
 coat(tip&(y>6.58),black);pane(y,np.arctan2(x-15.29,z+.51),tip,.84,.78)
 # Engine casings, hot exhaust streaks, dark nacelle collars
 ea=np.arctan2(x-3.69,z+1.72)
 coat(eng&(z<-2.23),lower);coat(eng&(y>7.2),boot)
 coat(eng&((abs(y-7.80)<.113)|(abs(y-7.57)<.025)),yellow)
 coat(eng&(y>8.006),[88,93,93]);metal[eng&(y>8.006)]=172
 pane(y-.24,ea,eng,.84,.52)
 for cy in [7.21,6.93,6.22,8.01]:rim(y-cy,eng)
 coat(eng&(y<7.19)&(y>6.96)&(rep(ea,.155)<.024),black)
 exhaust=(eng|wing)*np.exp(-((x-3.69)**2)/.84)*clip((6.85-y)*3)*clip((y-1.85)/4)
 c[:]-=exhaust[:,None]*np.float32([42,50,55])
 coat(pod,boot);coat(pod&(y>6.60),[151,148,130]);coat(pod&(y<3.5),[42,40,37])
 pane(y,np.arctan2(x-7.15,z+2.48),pod,.85,.87)
 coat(pod&(abs(y-6.32)<.026),yellow)
 coat(prop,black)
 rr=np.hypot(x-3.69,z+1.72)
 coat(prop&((rr>2.126)|(abs(rr-2.02)<.023)),yellow)
 coat(prop&(rr<.355),[67,76,79]);coat(prop&(rr<.30)&(abs(y-8.81)<.03),[177,183,181])
 # Chipped paint, streaks and shallow relief. Gloss and metal travel in A and R.
 salt=rng.standard_normal(len(x),dtype=np.float32)
 wear=(noise+salt*3>9.6)&((abs(h)>.27)|(wing&(abs(y-lead)<.08))|(prop&(rr>.37)))
 metal[wear]=190;gl[wear]=157;c[wear]=[158,156,145]
 c[:]+=(noise+salt*2.9+1.5*np.sin(x*37+z*77)+.94*np.sin(z*292+x*19))[:,None]
 gl+=noise*2+salt*2
 return np.column_stack((c,h*52+128,metal,gl)).clip(0,255).astype('uint8')
A=np.zeros((S,S,6),np.uint8)
valid=P[:,:,3]>=0
for i in range(0,S,144):
 q=slice(i,i+144);k=valid[q]
 A[q][k]=bake(P[q][k],N[q][k])
# Pad every island using nearest texel. Card textures use clamp sampling.
dist,labels=cv.distanceTransformWithLabels(np.uint8(~valid),cv.DIST_L2,5,labelType=cv.DIST_LABEL_PIXEL)
A[~valid]=A[valid][labels[~valid]-1]
cv.imwrite(str(out/'fulton_neptune_albedo.jpg'),A[:,:,:3][:,:,::-1],[cv.IMWRITE_JPEG_QUALITY,95])
H=cv.resize(A[:,:,3].astype('f')/255,(S//2,S//2),interpolation=cv.INTER_AREA)
ny,nx=np.gradient(H);nor=np.stack([np.ones_like(nx),ny*1.97,-nx*1.97],axis=-1)
nor/=np.linalg.norm(nor,axis=2,keepdims=True)
b=np.uint8(nor*127.5+127.5);b[:,:,:]=b//2*2
cv.imwrite(str(out/'fulton_neptune_normal.png'),b,[cv.IMWRITE_PNG_COMPRESSION,6])
mask=np.zeros((S//2,S//2,4),np.uint8)
mask[:,:,2:]=cv.resize(A[:,:,4:6],(S//2,S//2),interpolation=cv.INTER_AREA)//4*4
cv.imwrite(str(out/'fulton_neptune_mask.png'),mask,[cv.IMWRITE_PNG_COMPRESSION,6])
print('Atlas generated',[(f.name,f.stat().st_size) for f in out.glob('fulton_neptune*')])
