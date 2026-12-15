"""Assemble a replacement Neptune mesh in runtime coordinates, preserving every pickup pivot."""
from pathlib import Path
from collections import Counter,defaultdict
import sys,json,numpy as np
base,chart,folder=map(Path,sys.argv[1:4])
j=json.loads(base.read_bytes())
if 'Strut' in j['materials'] or len(j['assets']['Neptune']['parts'][0]['mesh']['submeshes'])!=3:
    raise ValueError('Use the original build_neptune output as input. Detail geometry may already be present.')
if Path(sys.argv[1]).resolve()==(folder/'fulton_props.json').resolve():
    raise ValueError('Use a separate output folder.')
folder.mkdir(exist_ok=True,parents=True)
nep=j['assets']['Neptune'];atlas=np.load(chart)
m=nep['parts'][0]['mesh']
def mat(k,c,s,metal):
 j['materials'][k]=dict(texture=None,normal=None,metallicGloss=None,tint=list(c)+[1.],smoothness=s,metallic=metal)
mat('NeptuneGlass',(.009,.022,.032),.874,.39)
mat('NeptuneEngine',(.068,.067,.065),.42,.67)
mat('Seal',(.009,.012,.014),.28,.06)
mat('Strut',(.082,.105,.115),.45,.52)
mat('Polished',(.29,.31,.30),.63,.77)
newP=[];newN=[];extra=defaultdict(list)
p0=np.array(m['positions']).reshape(-1,3)[:,[0,2,1]]
n0=np.array(m['normals']).reshape(-1,3)[:,[0,2,1]]
I0=np.array(m['indices']).reshape(-1,3)[:,[0,2,1]]
# All detail geometry stays in Body so the two spinning meshes are independent.
def unit(a):
 return a/np.maximum(np.linalg.norm(a,axis=-1,keepdims=True),1e-10)
def face(vtx,nor,tris,material):
 off=len(newP);newP.extend(vtx);newN.extend(nor)
 extra[material].extend(np.array(tris)+off)
def tube(a,b,r,material='Strut',sides=8,rt=None,ends=True):
 a=np.array(a);b=np.array(b);axis=unit(b-a);u=unit(np.cross(axis,np.eye(3)[np.argmin(abs(axis))]));w=np.cross(axis,u)
 t=np.arange(sides)[:,None]*np.pi*2/sides
 radial=np.cos(t)*u+np.sin(t)*w
 if rt is None:rt=r
 start=a+r*radial;end=b+rt*radial
 ns=unit(radial+axis*(r-rt)/np.linalg.norm(b-a))
 fs=[]
 for i in range(sides):
  n=(i+1)%sides;fs.extend([(i,n,n+sides),(i,n+sides,i+sides)])
 face(np.vstack((start,end)),np.vstack((ns,ns)),fs,material)
 if ends:
  for sgn,vs in ((-1,start),(1,end)):
   face(vs,np.tile(axis*sgn,(sides,1)),[(0,i,i+1)[::sgn] for i in range(1,sides-1)],material)
def pin(a,b,r,mat='Polished',sides=6):tube(a,b,r,mat,sides,ends=True)
def track(points,r,mat,n=6,closed=False):
 points=np.array(points)
 if closed:points=np.vstack([points,points[0]])
 for a,b in zip(points,points[1:]):
  if np.linalg.norm(b-a)<.001:continue
  d=unit(b-a)*r*.29
  tube(a-d,b+d,r,mat,n,ends=False)
# Project fittings against the actual outside of the airframe.
Q=p0[I0[:m['submeshes'][0]['count']//3]]
def surface(axes,x,y,sgn=1):
 a,b=axes;c=3-a-b
 A=Q[:,0];B=Q[:,1]-A;C=Q[:,2]-A
 det=B[:,a]*C[:,b]-C[:,a]*B[:,b]
 det[abs(det)<1e-10]=1e-10
 k=((x-A[:,a])*C[:,b]-(y-A[:,b])*C[:,a])/det
 l=(B[:,a]*(y-A[:,b])-B[:,b]*(x-A[:,a]))/det
 t=(k>=-.000001)&(l>=-.000001)&(k+l<=1.000001)
 z=A[t,c]+B[t,c]*k[t]+C[t,c]*l[t]
 return (z*sgn).max()*sgn
def below(x,y,dep=.007):return [x,y,surface((0,1),x,y,-1)-dep]
def cheek(sign,y,z,dep=.009):return [sign*(surface((1,2),y,z,sign)*sign+dep),y,z]
# Close the real gap between the brace and the skin with flanged lugs and pivot ends.
for sign in (1,-1):
 x=.36*sign
 a=np.array([x,12.98,-2.704]);b=np.array([x*.92,12.737,-2.414])
 tube(a,b,.048,'Polished',12)
 tube(a+.34*(b-a),b,.072,'Strut',12,.099)
 tube([x,12.815,-2.649],[x*.92,12.66,-2.405],.092,'Seal',12,.158)
 pin(a+[-.079,0,0],a+[.079,0,0],.052,'Strut',10)
 pin(a+[-.088,0,0],a+[.088,0,0],.025,'Polished')
 # Double arms sit on the outer windshield.
 def windshield(t,u):
  # interpolate side-to-centre and bottom-to-top
  return np.array([sign*(.114+t*.64),10.799-.145*t*t-.684*u,-.633-.105*t*t+.419*u-.075*t*u])
 aa=windshield(.93,.06);ab=windshield(.38,.27)
 pin(aa-[0,.061,.02],aa+[0,.021,.011],.032,'Strut',10)
 tube(aa,ab,.015,'Seal',6)
 tube(ab,windshield(.23,.145),.012,'Strut',6)
 tube(windshield(.037,.10),windshield(.68,.42),.016,'Seal',6)
 # Door hardware and handholds.
 for y,z in [(8.095,-1.4),(-3.94,-1.3)]:
  pin(cheek(sign,y-.072,z,.014),cheek(sign,y+.072,z,.014),.017,'Polished')
  for d in [-.074,.074]:
   pin(cheek(sign,y+d,z,-.012),cheek(sign,y+d,z,.02),.021,'Strut')
 for dy in [-.36,.36]:
  a=cheek(sign,8.449,-1.56+dy-.067);b=cheek(sign,8.449,-1.56+dy+.067)
  tube(a,b,.019,'Strut',8)
 # Drop hatch. Both leaves follow the curvature of the original belly.
 for x,ys,mat,r in [(sign*.755,[3.27,5.53],'Seal',.017),(sign*.022,[3.18,5.62],'Strut',.015)]:
  track([below(x,yy) for yy in np.linspace(*ys,12)],r,mat)
 for cy in [3.42,4.,4.81,5.38]:
  x=sign*.758
  pin(below(x,cy-.099,.015),below(x,cy+.099,.015),.028,'Strut',8)
  pin(below(x,cy-.023,.016),below(x,cy+.023,.016),.031,'Polished',8)
 for cy in [3.17,5.64]:
  track([below(x,cy) for x in np.linspace(0,.7*sign,8)],.017,'Seal')
 for y in [9.09,10.14,10.85]:
  pin(below(.356*sign,y-.09),below(.356*sign,y+.09),.019,'Strut')
 # Cowling trim and face hardware.
 cx=3.69*sign
 def ring(y,r,w,mat):
  track([(cx+r*np.cos(a),y,-1.72+r*np.sin(a)) for a in np.linspace(0,2*np.pi,57)[:-1]],w,mat,6,True)
 ring(8.275,.605,.027,'Polished')
 ring(8.265,.640,.013,'Seal')
 tube([cx,7.94,-1.72],[cx,8.411,-1.72],.367,'Strut',28,.215)
 tube([cx,8.326,-1.72],[cx,8.377,-1.72],.259,'Polished',28,.247)
 for a in np.arange(18)*np.pi/9:
  x0,z0=np.cos(a),np.sin(a)
  pin([cx+x0*.28,8.16,-1.72+z0*.28],[cx+x0*.5,8.088,-1.72+z0*.5],.032,'Polished',6)
# Exterior glazing edges, traced from the outer window surfaces. Ignore inside faces.
from collections import defaultdict
outer=[]
for q in I0[m['submeshes'][2]['offset']//3:]:
 x,y,z=p0[q].mean(0);nx,ny,nz=n0[q].mean(0)
 if abs(y-10.094)<.025 and abs(ny)>.94:continue
 if y>13:continue
 if nx*np.sign(x)+nz*.8+ny*.6>.24:outer.append(q)
K=[tuple(x) for x in np.round(p0,5)]
boundary=defaultdict(list)
for t in outer:
 for a,b in zip(t,np.roll(t,-1)):
  boundary[tuple(sorted((K[a],K[b])))].append((a,b))
for sides in boundary.values():
 if len(sides)!=1:continue
 a,b=sides[0]
 pa,pb=p0[a],p0[b]
 if np.linalg.norm(pb-pa)<.005:continue
 r=.027 if pa[1]>8.5 else .019
 d=unit(pb-pa)*.006
 tube(pa-d,pb+d,r,'Seal',6,ends=False)
 tube(pa-d+n0[a]*r*.77,pb+d+n0[b]*r*.77,r*.64,'Strut',6,ends=False)
# Nose glazing hoop.
for radius,z,rad in [(.598,-1.934,.022)]:
 track([(radius*np.cos(a),13.028,z+.662*np.sin(a)) for a in np.linspace(0,2*np.pi,49)[:-1]],rad,'Strut',6,True)

for k,part in enumerate(nep['parts']):
 M=part['mesh'];V=np.array(M['positions']).reshape(-1,3);N=np.array(M['normals']).reshape(-1,3)
 I=np.array(M['indices']);sub=M['submeshes'];n=sub[0]['count']
 UV=atlas['uv'][atlas['uids']==k][:,[0,2,1]].reshape(-1,2)
 assert n==len(UV)
 u=np.full((len(I),2),.5)
 u[:n]=UV*(4080/4096)+8/4096
 unique,newidx=np.unique(np.column_stack([I,u.round(7)]),axis=0,return_inverse=True)
 vi=unique[:,0].astype(int)
 V,N,U,I=V[vi],N[vi],unique[:,1:],newidx.ravel().tolist()
 if k==0 and newP:
  for matname,tri in extra.items():
   sub.append(dict(offset=len(I),count=len(tri)*3,material=matname))
   I.extend((np.array(tri)[:,[0,2,1]]+len(V)).ravel().tolist())
  V=np.concatenate((V,np.array(newP)[:,[0,2,1]]))
  N=np.concatenate((N,np.array(newN)[:,[0,2,1]]))
  U=np.concatenate((U,np.full((len(newP),2),.5)))
 # Preserve silhouette and winding. Split the legacy simplified engine's folded
 # normal islands at triangles where the normal points behind the face.
 faces=np.asarray(I).reshape(-1,3)
 pts=V[faces]
 area=np.cross(pts[:,1]-pts[:,0],pts[:,2]-pts[:,0])
 split=(area*N[faces].sum(1)).sum(1)<0
 if np.any(split):
  dup=faces[split].ravel()
  faces[split]=np.arange(len(dup)).reshape(-1,3)+len(V)
  V=np.concatenate((V,V[dup]))
  N=np.concatenate((N,np.repeat(unit(area[split]),3,axis=0)))
  U=np.concatenate((U,U[dup]))
  I=faces.ravel().tolist()
 M.update(vertexCount=len(V),positions=V.round(6).ravel().tolist(),normals=N.round(6).ravel().tolist(),uv=U.round(7).ravel().tolist(),indices=I)
 print(k,len(V),len(I)//3,len(sub))
out=folder/'fulton_props.json'
out.write_text(json.dumps(j,separators=(',',':'),ensure_ascii=False),encoding='utf-8')
assert out.stat().st_size <16*1024**2
print(len(newP),'new verts',out.stat().st_size)
