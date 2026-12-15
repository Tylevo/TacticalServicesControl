"""Generate the two Fulton transport cases over the existing prop rig.
python recovery_cases.py <baseline folder> <staging folder>
Requires numpy, opencv-python and Pillow. Units in the drawing are mm.
"""
from pathlib import Path
import argparse, json, math
from math import sin, cos, pi, radians
import numpy as np
from recovery_finishes import tiles, bake

xyz = np.eye(3)
X, Y, Z = xyz
def frame(u, v):
    return np.stack((u, v, np.cross(u, v)), axis=1)
F = frame(X, Z)
R = frame(Y, Z)
def yaw(deg):
    a=radians(deg)
    return frame([cos(a),sin(a),0],[-sin(a),cos(a),0])

def rect(w,h,c):
    x,y=w/2,h/2
    c=min(c,x-.01,y-.01)
    if c<=0: return [(-x,-y),(x,-y),(x,y),(-x,y)]
    return [(-x+c,-y),(x-c,-y),(x,-y+c),(x,y-c),(x-c,y),(-x+c,y),(-x,y-c),(-x,-y+c)]

def ngon(n,rad,phase=0):
    return [(rad*cos(2*pi*i/n+phase),rad*sin(2*pi*i/n+phase)) for i in range(n)]

def uv(m,u,v):
    x,y,w,h=tiles[m][:4]
    return ((x*512+10+u*(w*512-20))/4096,1-(y*512+10+(1-v)*(h*512-20))/4096)

class Part:
    def __init__(self,asset,name):
        self.asset=asset
        self.raw=next(x for x in asset['parts'] if x['name']==name)
        self.name=name
        self.verts=[]; self.uvs=[]; self.norm=[]; self.idx=[]; self.cache={}
        # Plate normal +Z, front -Y. Kit faces along +X in game.
        self.M=np.array([[0,1,0],[0,0,1],[-1,0,0]]) if asset['name']=='Kit' else xyz[[0,2,1]]
        self.origin=np.array(self.raw['position'])*1000
        if asset['name']=='Kit' and name=='Lid':
            self.M=xyz[[0,2,1]]
            self.origin=np.array([0,630,234])
    def face(self,points,m,tc=None,norm=None):
        pts=np.array(points)
        if norm is None:
            n=np.cross(pts[1]-pts[0],pts[2]-pts[0])
            if n@n<1e-9: return
            norm=[n/np.linalg.norm(n)]*len(pts)
        if tc is None:
            a=pts[:,:2] if abs(norm[0][2])>.7 else pts[:,[0 if abs(norm[0][1])>.7 else 1,2]]
            tc=(a-a.min(0))/np.maximum(np.ptp(a,axis=0),.001)
        ix=[]
        for p,t,n in zip(pts,tc,norm):
            u,v=uv(m,*t)
            key=(*p,*n,u,v)
            if key not in self.cache:
                self.cache[key]=len(self.verts)
                self.verts.append(p)
                self.norm.append(n);self.uvs.append((u,v))
            ix.append(self.cache[key])
        for i in range(1,len(ix)-1):
            self.idx.extend((ix[0],ix[i+1],ix[i]))
    def finish(self):
        def pack(a,places=6):
            v=np.round(a,places)
            v[v==0]=0
            return v.ravel().tolist()
        self.raw['mesh']=dict(vertexCount=len(self.verts),positions=pack((self.verts@self.M.T-self.origin)/1000),
            normals=pack(self.norm@self.M.T,5),uv=pack(np.array(self.uvs)),indices=self.idx,
            submeshes=[dict(material=self.asset['name']+'Atlas',offset=0,count=len(self.idx))])
        print(self.asset['name'],self.name,len(self.verts),'vertices',len(self.idx)//3,'triangles')

quad=[(0,0),(1,0),(1,1),(0,1)]
def strip(bottom,top,mat,flip=False):
    for i in range(len(bottom)):
        k=(i+1)%len(bottom)
        faces=[bottom[i],bottom[k],top[k],top[i]]
        if flip: faces=faces[::-1]
        obj.face(faces,mat[i] if isinstance(mat,list) else mat,quad)

def loft(center,profiles,axis=xyz,cap=None,base=None):
    # Each level carries the finish of the section leading into it.
    for i,(xy,h,mat) in enumerate(profiles):
        verts=np.array([(x,y,h) for x,y in xy])@axis.T+center
        a=np.asarray(xy)
        tc=(a-a.min(0))/np.ptp(a,axis=0)
        if i:strip(prev,verts,mat)
        elif base:obj.face(verts[::-1],base,tc[::-1])
        prev=verts
    if cap:obj.face(verts,cap,tc)

def plate(c,d,m,cut=3,b=0,A=xyz,top=None,edge=None,base=None,wall=None):
    w,h,t=d
    b=min(b,t*.48,w*.24,h*.24)
    def r(i):return rect(w-2*i,h-2*i,max(.1,cut-.55*i) if cut else 0)
    levels=[(r(0),-t/2,m),(r(0),t/2-b,wall or m)]
    if b: levels.append((r(b),t/2,edge or 'rub'))
    loft(c,levels,A,top or m,base or m)

def band(c,d,iw,ih,cut,ic,m,A=xyz,edge=None,b=0):
    w,h,t=d
    a=rect(w,h,cut);e=rect(iw,ih,ic)
    p=[(a,-t/2,m),(a,t/2-b,m)]
    if b:p.append((rect(w-2*b,h-2*b,cut-b*.55),t/2,edge or 'rub'))
    loft(c,p+[(e,t/2,m),(e,-t/2,'pit'),(a,-t/2,m)],A)

def spin(c,levels,A=xyz,n=24,cap=None,base=None,angle=0):
    # Smooth sides with hard breaks between sections.
    a=np.array(ngon(n,1,angle))
    for i,(r,h,m) in enumerate(levels):
        verts=np.column_stack((a*r,np.full(n,h)))@A.T+c
        if i==0:
            if base:obj.face(verts[::-1],base,(a[::-1]+1)*.5)
        else:
            dr=r-lastR;dh=h-lastH
            normals=np.column_stack((a*dh,np.full(n,-dr)))@A.T/math.hypot(dr,dh)
            for j in range(n):
                k=(j+1)%n
                tc=[(j/n,0),((j+1)/n,0),((j+1)/n,1),(j/n,1)]
                obj.face([prev[j],prev[k],verts[k],verts[j]],m,tc,normals[[j,k,k,j]])
        prev=verts;lastR=r;lastH=h
    if cap:obj.face(verts,cap,(a+1)*.5)
def cyl(c,r,t,m,A=xyz,n=14,face=None):
    spin(c,[(r,-t/2,m),(r,t/2,m)],A,n,face or m,m)
def bolt(c,A=xyz,r=5,bright=False):
    m='alloy' if bright else 'steel'
    spin(c,[(r,0,m),(r,1.2,'dark'),(.82*r,1.9,m)],A,8,'socket' if not bright else 'torx',angle=pi/8)
def pipe(a,b,r,m,n=10):
    a,b=np.array(a),np.array(b)
    f=(b-a)/np.linalg.norm(b-a)
    u=np.cross(f,Z if abs(f[2])<.92 else Y);u/=np.linalg.norm(u)
    cyl((a+b)/2,r,np.linalg.norm(b-a),m,frame(u,np.cross(f,u)),n)
def point(A,u,v,e):return A@np.array([u,v,e])
def hinge(y,z,x,h,lid):
    # Interleaved knuckles on a shared pin.
    if lid:
        cyl((x,y,z),8,h-30,'steel',R,16)
        plate((x,y-11,z+6),(h-32,33,8),'steel',3,1,edge='alloy')
    else:
        for side in (-1,1):
            cyl((x+side*(h/2-7),y,z),8.7,13,'dark',R,12)
            plate((x+side*(h/2-7),y-16,z-12),(13,41,27),'dark',2,1,edge='steel')
        cyl((x,y,z),4.4,h+4,'alloy',R,10)
def foot_shell(w,h,cut,kit):
    # Extruded base with undercut, replaceable wear pads and a shadow line.
    a=rect(w,h,cut)
    loft((0,0,0),[(rect(w-14,h-14,cut-4),4,'rubber'),(a,10,'dark'),(a,34,'rubber'),
         (rect(w-5,h-5,cut-1.5),38,'steel'),(rect(w-7,h-7,cut-2),47,'dark'),
         (a,48,'rub'),(a,63,'olive'),(rect(w-9,h-9,cut-3),69,'rub')],cap='pit',base='rubber')
    for s in [-1,1]:
        plate((s*(w*.28),0,4),(62,h-(cut*1.25+20),8),'rubber',10,2,base='tread')
        for A in (yaw(90*s)@F,yaw(90-90*s)@F):
            dep=(w if A[0,2]**2>.8 else h)*.5
            plate(point(A,0,22,dep),(115 if kit else 180,17,2),'pit',3,.5,A,'tread','steel')
def grip(A,off,z,l,depth):
    # Handle in a pressed pocket, with its own end pivots.
    plate(point(A,0,z,off),(l+51,97,5),'dark',13,2,A,'pit','steel')
    band(point(A,0,z,off+3),(l+53,99,6),l+37,82,14,9,'olive',A,'rub',1.6)
    for a in [-1,1]:
        x=a*l/2
        plate(point(A,x,z+8,off+7),(19,49,14),'dark',4,3,A,'steel','rub')
        bolt(point(A,x,z+25,off+14),A,4)
        plate(point(A,x,z-4,off+depth*.53),(12,26,depth-3),'steel',4,2,A,'dark','alloy')
        bolt(point(A,x,z-4,off+depth-.8),A,5,True)
    cyl(point(A,0,z-5,off+depth-8),7,l,'steel',frame(A[:,1],A[:,2]),12)
    plate(point(A,0,z-5,off+depth-8),(l-21,23,19),'rubber',5,3,A,'handle','dark')
def guard(A,x,bot,top,w,d,dep,m='olive',skin=None):
    plate(point(A,x,(bot+top)/2,dep+d/2),(w,top-bot,d),m,min(8,w*.25),min(5,d*.44),A,skin,'rub' if m=='olive' else 'steel')

def lid_top(kit):
    # Reinforced pressings around a sunken cargo ring. No writing under the ring.
    z=669 if kit else 514
    w,h,cut=(418,426,122) if kit else (513,406,26)
    a=rect(w,h,cut)
    inset=lambda t:rect(w-2*t,h-2*t,cut-.586*t)
    floor=630 if kit else 476
    loft((0,0,0),[(inset(4),floor,'dark'),(a,floor+4,'steel'),(a,floor+13,'dark'),
        (inset(2),floor+16,'rub'),(inset(2),z-7,'olive'),(inset(9),z,'rub')],cap='skin',base='dark')
    band((0,0,z+3),(w-28,h-28,10),w-51,h-51,cut-9,cut-15,'olive',b=3,edge='rub')
    # Flat central seat and a segmented gasket, relieved over each clip lead.
    if kit:
        band((0,0,629),(408,408,3),362,362,120,106,'rubber',b=.7,edge='dark')
        for i in range(8):
            A=yaw(i*45)
            for side in [-1,1]:
                width=63 if i%2==0 else 52
                x=side*(width*.5+(24 if i%2 else 15))
                plate(A@np.array([x,-196,624]),(width,12,9),'rubber',2,1,A,'dark','steel')
            if i%2==0:
                plate(A@np.array([0,-196,624]),(31,12,9),'rubber',1,1,A,'dark','steel')
    else:
        band((0,0,473),(493,396,7),469,374,20,12,'rubber',b=1,edge='steel')
    # Stamped ribs, folded outer returns and unworn bottoms in the channels.
    for side in [-1,1]:
        for k in [0,1]:
            x=side*((122 if kit else 164)+k*38)
            l=(253-k*74) if kit else 322
            plate((x,0,z+6),(30,l,17),'olive',9,5,top='rib',edge='rub')
            if k==0:
                plate((x,0,z+14.2),(16,l-23,1.6),'dark',4,.6,top='tape',edge='olive')
            else:
                for sign in (-1,1):bolt((x,sign*(l*.5-15),z+14.5),xyz,4.8)
        plate((side*(92 if kit else 136),0,z+.4),(6,269 if kit else 305,2.5),'pit',2,.6,edge='dark')
        if not kit:
            plate((side*239,0,z+6),(25,352,22),'dark',6,4,top='rubber',edge='steel')
            for y in [-160,-135,135,160]:bolt((side*239,y,z+17),xyz,4)
    # ID field and a recessed folding lift eye.
    bw=169 if kit else 237
    plate((0,-95,z+1),(bw,120,3),'olive',6,1,top='lidprint',edge='olive')
    plate((0,34,z+2),(152,112,7),'steel',14,2,top='pit',edge='rub')
    band((0,34,z+5),(152,112,6),132,94,14,9,'steel',b=2,edge='alloy')
    for x in (-65,65):
        for y in [-10,79]:bolt((x,y,z+8),xyz,3.7)
    for x in (-38,38):
        plate((x,5,z+11),(17,40,15),'dark',4,3,top='steel',edge='rub')
        bolt((x,-7,z+18.5),xyz,4,True)
    cyl((0,11,z+16),6,111,'alloy',R,12)
    # Small angle at the top of the hoop for a direct bridle connection.
    for s in [-1,1]:
        pipe((s*28,11,z+16),(s*29,48,z+19),5.4,'alloy')
        pipe((s*29,48,z+19),(s*19,59,z+20),5.4,'alloy')
        cyl((s*26,11,z+16),9,12,'steel',R,12)
    cyl((0,59,z+20),5.6,42,'alloy',R,12)
    # Centre shackle meets the drop bridle at 700/545 mm.
    for x in [-7,7]:
        plate((x,4,z+16),(4,23,17),'steel',2,1,top='alloy')
    cyl((0,0,z+25),6,21,'alloy',R,12)
    plate((0,129,z+1),(bw,53,3),'olive',5,1,top='warning',edge='olive')
    if kit:
        # Local X hinge at body Y=234. The lid clears all four clip leads.
        plate((0,-216,640),(149,23,27),'dark',4,2,F,'steel','rub')
        plate((0,-224,622),(143,34,10),'steel',4,2,F,'dark','rub')
        plate((0,-230,621),(116,16,4),'dark',2,1,F,'hazard','steel')
        for sign in [-1,1]:
            bolt((sign*64,-229,621),F,3,True)
        for y in (-141,141):
            for x in (-68,68):bolt((x,y,floor),frame(X,-Y),4.3)
        spin((0,0,630),[(142,0,'dark'),(143,3,'steel'),(129,4,'rub'),(128,0,'rubber')],frame(X,-Y),32)
        for x in (-50,50):hinge(234,630,x,60,True)
    else:
        for x in (-161,161):
            hinge(210,476,x,71,True)
            plate((x,-203,493),(63,14,24),'dark',4,1,F,'steel')
        A=frame(X,-Y)
        plate((0,0,470),(445,356,14),'dark',19,4,A,'pad','rubber')
        band((0,0,463),(427,335,6),403,311,18,13,'nylon',A,'olive',1)
        for x in (-159,159):
            plate((x,0,460),(29,309,5),'rubber',3,1,A,'weave','nylon')
            for y in [-130,130]:
                plate((x,y,457),(39,12,6),'steel',1,1,A,'dark','rub')
        plate((0,0,460),(244,142,6),'rubber',8,2,A,'don','nylon')

def envelope():
    foot_shell(412,412,120,True)
    octo=lambda d:rect(400+d,400+d,116+.293*d)
    loft((0,0,0),[(octo(-3),43,'pit'),(octo(0),78,'dark'),(octo(0),416,'skin'),
        (octo(6),422,'rub'),(octo(6),436,'dark'),(octo(-2),441,'steel'),(octo(-2),585,'olive'),
        (octo(7),593,'rub'),(octo(7),609,'olive'),(octo(4),611,'steel'),(octo(4),618,'rubber'),
        (octo(-4),620,'steel'),(octo(-22),620,'rub'),(octo(-27),617,'dark'),(octo(-27),517,'pit')],base='dark')
    # Four protected pillars, wide shoulders at the base and open clip channels.
    for k in range(4):
        A=yaw(k*90)@F
        D=yaw(k*90+45)@F
        guard(D,0,58,431,139,10,199,'olive','rib')
        guard(D,0,423,603,111,3.5,197,'dark','pit')
        for s in (-1,1):
            plate(point(D,53*s,245,212),(20,374,18),'dark',6,4,D,'rubber','steel')
            guard(D,s*53,64,122,22,15,207,'dark','rubber')
            guard(D,s*57,412,576,18,12,200,'olive')
            for z in [139,396,555]:bolt(point(D,s*(57 if z==555 else 53),z,212 if z==555 else 221),D,4)
        plate(point(D,0,240,210),(73,295,6),'olive',12,2,D,'skin','rub')
        plate(point(D,0,240,213),(41,245,4),'dark',7,1,D,'olive','steel')
        plate(point(D,0,575,200),(77,38,5),'dark',7,2,D,'tread','steel')
        # Chafe block at the rim.
        plate(point(D,0,608,201),(38,21,8),'rubber',4,1,D,'dark','steel')
        for x in [-70,70]:
            guard(A,x,65,421,21,13,199)
            guard(A,x,69,116,21,6,208,'dark')
        plate(point(A,0,435,202),(153,12,5),'dark',2,1,A,'steel','rub')
        if k==0:
            plate((0,-203,307),(118,182,9),'olive',9,2,F,'front','rub')
            plate((0,-205,165),(112,54,9),'dark',4,2,F,'plate','steel')
            for x in [-48,48]:
                for z in [145,185]:bolt((x,-209.5,z),F,2.7,True)
            plate((0,-202,104),(86,23,6),'dark',2,1,F,'hazard','steel')
        else:
            plate(point(A,0,193,202),(113,174,7),'olive',6,2,A,'side','rub')
            if k!=2:grip(A,201,346,101,30)
            else:guard(A,0,303,396,97,5,198,'dark','tread')
            plate(point(A,0,511,199),(109,112,5),'olive',7,2,A,'warning2','rub')
    # Closed rear leaf guards around the roller.
    for x in [-18,18]:
        plate((x,166,545),(14,54,39),'steel',4,2)
    # Front control box and analog dial. The moving handle has its own stem.
    plate((0,-207,521),(172,132,23),'dark',11,4,F,'pit','steel')
    plate((0,-219,530),(141,94,12),'steel',6,2,F,'panel','rub')
    for a in [-1,1]:
        guard(F,81*a,460,583,14,43,198,'dark')
        for z in [477,564]:bolt((a*81,-241,z),F,4,True)
        hinge(234,630,a*50,60,False)
    spin((-34,-225,535),[(29,0,'steel'),(29,10,'dark'),(26,13,'rub'),(23,13,'brass'),(22,11,'steel')],F,32,'dial')
    cyl((-34,-237,535),2.2,2,'steel',F,10)
    cyl((36,-229,535),16,10,'dark',F,16,'steel')
    cyl((36,-234,535),9,3,'brass',F,12)
    plate((0,-221,469),(128,13,8),'dark',2,1,F,'pull','steel')
    # Deep stamped deck, coiled line and a recessed spindle under the balloon.
    plate((0,0,501),(380,380,49),'dark',112,5,top='deck',edge='steel')
    for k in range(4):
        M=yaw(k*90)
        for s in [-1,1]:
            c=M@np.array([s*60,-165,531])
            plate(c,(30,41,14),'olive',4,2,M,'steel','rub')
            bolt(c+Z*7,M,5,True)
        plate(M@np.array([0,-170,529]),(67,24,9),'dark',4,2,M,'hazard','steel')
    spin((0,0,525),[(147,0,'dark'),(147,7,'steel'),(142,12,'rub'),(130,12,'steel'),(128,6,'pit'),(128,2,'pit')],n=48,cap='pit')
    for k in range(16):
        a=pi*k/8
        bolt((137*cos(a),137*sin(a),537),xyz,4)
    for i in range(9):
        r=64+i*7
        spin((0,0,530),[(r+3.5,-2,'rope'),(r+2,2,'nylon'),(r-.7,3.5,'rope'),(r-3,2,'rope'),(r-3.5,-2,'nylon')],n=44)
    spin((0,0,526),[(64,0,'pit'),(64,14,'dark'),(60,18,'alloy'),(53,18,'steel'),(47,24,'dark'),
         (47,63,'steel'),(50,65,'alloy'),(50,74,'dark'),(48,77,'rub'),(42,77,'alloy'),(38,73,'steel'),
         (38,65,'brass'),(34,60,'pit'),(34,5,'pit')],n=36,cap='pit')
    for deg in range(0,360,60):
        M=yaw(deg)
        plate(M@np.array([0,-46,569]),(12,8,37),'dark',2,1,M,'rub','steel')
    # The line comes out at the game's rear LineOrigin, not the centre of the lid.
    for x in (-19,19):
        plate((x,168,561),(9,54,79),'steel',5,2,F,'dark','rub')
        plate((x,184,605),(9,29,32),'steel',3,2,F,'steel','alloy')
    for z,y in [(555,144),(608,182)]:
        cyl((0,y,z),11,29,'brass',R,20)
        cyl((0,y,z),5,54,'alloy',R,12)
    pipe((0,87,534),(0,149,544),3.5,'rope')
    pipe((0,149,544),(0,191,598),3.5,'rope')
    pipe((0,191,598),(0,189,626),3.5,'rope')
    for s in [-1,1]:
        plate((s*101,0,542),(48,201,10),'nylon',4,1,top='weave',edge='dark')
        for y in [-91,91]:
            plate((s*101,y,544),(51,15,10),'steel',3,2,top='dark',edge='rub')

def release():
    cyl((36,-252,535),5.6,35,'alloy',F)
    cyl((36,-271,535),10,70,'red',R,18)
    for s in (-1,1):
        cyl((36+s*33,-271,535),13,8,'red',R,16)
        cyl((36+s*38,-271,535),8,3,'steel',R,12)
        for i in [10,16,22]:
            cyl((36+s*i,-271,535),10.7,2,'oxblood',R,14)
    plate((36,-277,499),(25,62,4),'oxblood',3,1,F,'tab','red')
    bolt((36,-279,525),F,3,True)

def harness_box():
    foot_shell(516,407,28,False)
    loft((0,0,0),[(rect(486,390,18),46,'dark'),(rect(488,392,16),73,'rub'),
         (rect(488,392,16),441,'skin'),(rect(503,404,19),448,'rub'),
         (rect(503,404,19),460,'olive'),(rect(501,402,19),465,'steel'),(rect(495,398,18),471,'rubber'),
         (rect(473,376,15),471,'rub'),(rect(467,372,14),464,'dark'),(rect(467,372,14),52,'pad')],cap='pad',base='dark')
    for s in [-1,1]:
        A=yaw(90*s)@F
        grip(A,244,341,133,31)
        plate(point(A,0,178,245),(164,161,7),'olive',9,3,A,'side','rub')
        for i in [-1,1]:
            guard(A,113*i,61,441,34,16,243)
            guard(A,153*i,65,438,16,11,243)
            plate((s*228,i*180,255),(57,56,417),'dark',14,4,top='steel',edge='rub')
            for z in [86,416]:
                plate((s*228,i*180,z),(67,67,71),'dark',17,4,top='steel',edge='rub')
                bolt((s*261.5,i*177,z),A,5)
                bolt((s*225,i*213.5,z),F if i<0 else yaw(180)@F,5.5)
            guard(A,181*i,134,369,19,8,253,'steel','rubber')
        hinge(210,476,s*161,71,False)
        for a in [-1,1]:
            B=F if a==-1 else yaw(180)@F
            for x in [111,183]:
                guard(B,x*s,59,331 if a==-1 else 444,23,15,194)
            guard(B,149*s,72,274 if a==-1 else 403,17,9,195)
            plate(point(B,s*225,236,209),(29,207,6),'steel',5,1,B,'hazardUp','dark')
        plate((s*161,-200,400),(66,117,10),'steel',7,2,F,'pit','rub')
        for k in (-1,1):
            x=s*161+k*29
            plate((x,-211,405),(9,65,22),'steel',4,2,F,'dark','rub')
            bolt((x,-222,383),F,3)
        cyl((s*161,-217,405),5,75,'alloy',R)
    grip(F,196,339,144,37)
    plate((0,-197,176),(191,167,8),'olive',10,2,F,'front','rub')
    plate((0,-203,92),(143,35,7),'dark',3,1,F,'plate','steel')
    for a in [-1,1]:bolt((a*65,-206.5,92),F,3,True)
    plate((0,-202,424),(193,31,12),'dark',5,2,F,'hazard','steel')
    for a in [-1,1]:bolt((a*87,-208,424),F,4.5)
    plate((0,197,266),(191,225,9),'olive',12,3,yaw(180)@F,'front','rub')
    # Removable tray with webbing pull loops surrounds the folded vest.
    plate((0,0,88),(461,365,69),'rubber',14,6,top='pad',edge='nylon')
    for a in [-1,1]:
        A=yaw(90*a)@F
        for i in [-1,1]:
            plate(point(A,106*i,278,-232),(41,311,6),'nylon',3,2,A,'weave','dark')
            plate(point(A,106*i,421,-229),(56,21,7),'steel',4,2,A,'dark','alloy')
        plate(point(A,0,356,-232),(132,129,6),'rubber',9,2,A,'pad','nylon')

def catch(s):
    x=161*s
    cyl((x,-217,405),9,48,'dark',R,12)
    plate((x,-214,432),(47,63,15),'steel',5,3,F,'dark','rub')
    plate((x,-224,439),(39,54,12),'oxblood',6,3,F,'latch','red')
    B=yaw(180)@F
    plate((x,-205.6,437),(33,46,4),'dark',6,1,B,'pit','alloy')
    plate((x,-203,436),(19,39,4),'steel',4,1.5,B,'tread','rub')
    for i in (-1,1):
        a=x+i*18
        pipe((a,-214,453),(a,-215,489),3.4,'alloy')
        pipe((a,-215,489),(a-i*6,-215,495),3.4,'alloy')
        bolt((x+i*12,-230,422),F,3.5,True)
    cyl((x,-215,495),3.5,26,'alloy',R,10)
    cyl((x,-217,453),4,49,'alloy',R,12)

def build(src, out, geometry_only=False):
    global obj
    if src.resolve() == out.resolve():
        raise ValueError("Choose a staging directory separate from the input.")
    data=json.loads((src/'fulton_props.json').read_bytes())
    out.mkdir(parents=True,exist_ok=True)
    for n,items in [('Kit',{'Body':envelope,'LaunchHandle':release,'Lid':lambda:lid_top(True)}),
                    ('Case',{'Body':harness_box,'CatchLeft':lambda:catch(-1),'CatchRight':lambda:catch(1),'Lid':lambda:lid_top(False)})]:
        asset=data['assets'][n]
        for name,fn in items.items():
            obj=Part(asset,name)
            fn()
            obj.finish()
        # Existing carabiners must exactly match the removable clip on the worn harness.
        # Remap their UVs together into the lower right atlas quadrant once.
        for part in asset['parts']:
            if part['name'].startswith('Clip'):
                mesh=part['mesh']
                if min(mesh['uv'][::2])<.5:
                    mesh['uv']=[round(x*.5+(.5 if i%2==0 else 0),7) for i,x in enumerate(mesh['uv'])]
        asset['triangles']=sum(len(p['mesh']['indices'])//3 for p in asset['parts'])
        print(n,asset['triangles'])
    raw=json.dumps(data,separators=(',',':'),allow_nan=False)
    print('Prop size',len(raw),flush=True)
    assert len(raw)<=16*1024**2
    (out/'fulton_props.json').write_text(raw,encoding='utf-8')
    if not geometry_only:
        bake(src,out,True)
        bake(src,out,False)

if __name__=='__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path, help="Fulton runtime assets including the four clip meshes and their textures")
    parser.add_argument("stage", type=Path, help="Separate output folder")
    parser.add_argument("--geometry", action="store_true", help="Write only the prop payload")
    args = parser.parse_args()
    build(args.baseline, args.stage, args.geometry)
