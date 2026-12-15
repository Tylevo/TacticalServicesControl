"""Rasterize surface positions into the Blender UV atlas for the livery generator."""
import numpy as np
import sys
size=4096
a=np.load(sys.argv[1]);uv=a['uv'].copy()
uv[:,:,1]=1-uv[:,:,1];uv=uv*(size-16)+7.5
p=a['pos']; category=np.zeros(len(p),np.uint8)
# Isolate the wheel fairings and cowlings from wing paint, even along their shared edges.
x,y,z=p.mean(axis=1).T;x=abs(x)
category[(x>=1.45)&(y>-5)]=1
category[(x>=1.45)&(y<=-5)]=2
category[(abs(x-3.69)<1.04)&(y>0.7)&(y<8.65)&((z<-1.47)|(y>5.55))]=3
category[(abs(x-7.15)<.53)&(y>2.85)&(y<6.9)&(z<-1.49)]=4
category[(x>14.74)&(y>1.84)&(y<7.29)]=5
category[(y<-4)&(z>0.07)&(x<.48)]=6
category[(x<.058)&(z>.2)&(y>-6.7)&(y<6.5)]=7
category[a['uids']>0]=8
category[(category==1)&(np.cross(p[:,1]-p[:,0],p[:,2]-p[:,0])[:,2]<0)]=9
out=np.zeros((size,size,4),np.float32);out[:,:,3]=-1
for i,(v,pts) in enumerate(zip(uv,p)):
 x0,y0=np.ceil(v.min(0)).astype(int);x1,y1=np.floor(v.max(0)).astype(int)
 if x1<x0 or y1<y0:continue
 (ax,ay),(bx,by),(cx,cy)=v
 x=np.arange(x0,x1+1,dtype=np.float32)[None,:]-ax;y=np.arange(y0,y1+1,dtype=np.float32)[:,None]-ay
 den=(bx-ax)*(cy-ay)-(by-ay)*(cx-ax)
 if abs(den)<1e-6:continue
 b=((cy-ay)*x-(cx-ax)*y)/den;c=((bx-ax)*y-(by-ay)*x)/den
 k=(b>=-.00001)&(c>=-.00001)&((b+c)<=1.00001)
 part=out[y0:y1+1,x0:x1+1]
 part[k,:3]=pts[0]+(pts[1]-pts[0])*b[k,None]+(pts[2]-pts[0])*c[k,None]
 part[k,3]=category[i]
print(np.bincount((out[:,:,3].ravel()+1).astype(int)))
np.save(sys.argv[2],out)
