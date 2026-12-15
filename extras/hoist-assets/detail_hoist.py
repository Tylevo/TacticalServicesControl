"""Blender source for TSC's shared hook and the v2 rescue harness and seat.
Reuses the original parts' reference frames, labels and anchor transforms verbatim.
Build into a staging folder with the command in README.md.
"""
from pathlib import Path
from math import cos, sin, radians, pi, tau
import sys
import json
import bpy
from mathutils import Vector as V, Matrix, Quaternion

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import build_hoist_assets_v2 as old
from hoist_trims import atlas, uv

H, B = old.H, old.B
X, Y, Z = V((1,0,0)), V((0,1,0)), V((0,0,1))
SOURCE = HERE.parents[1] / 'project/SamSWAT.FireSupport/CopyToOutput/assets/content/hoist'


def basis(direction, face):
    a = V(direction).normalized()
    n = V(face)
    n = (n-a*a.dot(n)).normalized()
    if n.length < .1:
        raise ValueError('Parallel path and face')
    return a.cross(n), a, n


class Piece:
    """One deformable or rigid part, in its authoring frame. Emit one draw per part."""

    def __init__(self):
        self.xyz, self.faces, self.smooth, self.uv = [], [], [], []

    def face(self, verts, tex, coords, smooth=False):
        self.faces.append(verts)
        self.smooth.append(smooth)
        self.uv.extend([uv(tex, u, v) for u,v in coords])

    def loft(self, rows, tex, cap=True, smooth=True, web=False, vs=None):
        start, count = len(self.xyz), len(rows[0])
        for ring in rows:
            self.xyz.extend(ring)
        for i in range(len(rows)-1):
            a = start + count*i
            v0,v1 = vs[i:i+2] if vs is not None else (i/(len(rows)-1), (i+1)/(len(rows)-1))
            for j in range(count):
                e, f = a+j, a+(j+1)%count
                mat = tex
                u0,u1 = j/count,(j+1)/count
                if web:
                    if j==0 or j==count//2:
                        u0,u1 = 0,1
                    else:
                        mat = 'binding' if tex in ('pad','duck','tag','olive') else tex
                        u0,u1 = .005,.045
                self.face([e,f,f+count,e+count],mat,[(u0,v0),(u1,v0),(u1,v1),(u0,v1)],smooth)
        if cap:
            for i in [0,len(rows)-1]:
                idx = list(range(count))
                if not i: idx.reverse()
                self.face([start+i*count+k for k in idx], 'binding' if web else tex,
                          [(.5+.47*cos(tau*k/count),.5+.47*sin(tau*k/count)) for k in idx])

    def strap(self, pts, width, thick, face, tex='web', repeat=1):
        points = list(map(V,pts))
        rows = []
        for k,p in enumerate(points):
            f = face(k,p) if callable(face) else face
            side,_,n = basis(points[min(k+1,len(points)-1)]-points[max(k-1,0)],f)
            half = (width(k) if callable(width) else width)*.5
            t = thick*.5
            r = min(thick*.29,.00175)
            rows.append([p+side*s+n*h for s,h in ((-half+r,t),(half-r,t),(half,t-r),(half,-t+r),
                                                   (half-r,-t),(-half+r,-t),(-half,-t+r),(-half,t-r))])
        # Split UVs at repeats. Only the two ends of a strip need caps.
        for k in range(repeat):
            i,j = (round((len(rows)-1)*r/repeat) for r in (k,k+1))
            start = len(self.xyz)
            self.loft(rows[i:j+1],tex,cap=False,web=True)
            for end,idx in [(i==0,range(7,-1,-1)),(j==len(rows)-1,range(8))]:
                if end:
                    off = start if idx.step<0 else start+(j-i)*8
                    self.face([off+k for k in idx],'binding',[(.5+.44*cos(k*pi/4),.5+.44*sin(k*pi/4)) for k in idx])

    def block(self, centre, along, normal, width, length, height, tex, cut=.002):
        s,a,n = basis(along,normal)
        c = V(centre)
        w,h,t = width/2,length/2,height/2
        cut = min(w*.55,h*.55,cut)
        b = min(t*.35,cut*.6)
        def rim(z, inset):
            x,y,r = w-inset,h-inset,cut-inset*.55
            return [c+s*u+a*v+n*z for u,v in ((-x+r,-y),(x-r,-y),(x,-y+r),(x,y-r),
                                                (x-r,y),(-x+r,y),(-x,y-r),(-x,-y+r))]
        self.loft([rim(-t,b),rim(-t+b,0),rim(t-b,0),rim(t,b)],tex,smooth=False)

    def revolve(self, centre, axis, profile, tex, sides=16, start=None):
        d = V(axis).normalized()
        ref = start if start is not None else (-Y if abs(d.z)>.9 else Z)
        x = (ref-d*ref.dot(d)).normalized()
        y = d.cross(x)
        rows = [[V(centre)+d*h+r*(x*cos(tau*j/sides)+y*sin(tau*j/sides)) for j in range(sides)]
                for h,r in profile]
        vs = None
        if tex=='barrel':
            low, high = profile[0][0],profile[-1][0]
            vs = [(z-low)/(high-low) for z,r in profile]
        self.loft(rows,tex,vs=vs)

    def round(self, centre, axis, radius, length, tex, sides=12):
        t = length*.5
        b = min(t*.35,radius*.18,.001)
        self.revolve(centre,axis,[(-t,radius-b),(-t+b,radius),(t-b,radius),(t,radius-b)],tex,sides)

    def tube(self, points, radius, normal, tex, sides=12, flatten=1, closed=False):
        rows=[]
        pts = list(map(V,points))
        for j,p in enumerate(pts):
            d = (pts[(j+1)%len(pts)]-pts[j-1] if closed else pts[min(j+1,len(pts)-1)]-pts[max(j-1,0)])
            s,_,n = basis(d,normal)
            r = radius[j] if isinstance(radius,list) else radius
            rows.append([p+s*(r*cos(tau*i/sides))-n*(r*flatten*sin(tau*i/sides)) for i in range(sides)])
        self.loft(rows+[rows[0]] if closed else rows,tex,cap=not closed)

    def emit(self, spec, col):
        name = spec['name']
        p, q = spec['position'], spec['rotation']
        rot = Quaternion((q[3],q[0],q[1],q[2])).normalized().to_matrix()
        swap = B.B2U.to_3x3()
        matrix = Matrix.Translation(swap@V(p)) @ (swap@rot@swap).to_4x4()
        me = bpy.data.meshes.new(name)
        inv = matrix.inverted()
        me.from_pydata([inv@p for p in self.xyz], [], self.faces)
        me.polygons.foreach_set('use_smooth',self.smooth)
        me.uv_layers.new(name='Trim').data.foreach_set('uv',[k for uv in self.uv for k in uv])
        if me.validate():raise ValueError(f'Invalid faces: {name}')
        me.update()
        o = bpy.data.objects.new(name if name=='Body' else 'PART_'+name,me)
        col.objects.link(o)
        o.matrix_world = matrix
        return o


def hook(parts):
    g = parts['Body']
    def turn(surface, profile, sides=32):
        g.revolve((0,0,0),Z,[(z*.001,r*.001) for z,r in profile],surface,sides)

    # Cable ferrule, swaged ribs, stepped rubber stop and its impact lip.
    turn('alloy',[(-34,9),(-30,9.6),(-12,9.6),(-9,8.8),(-2,8.2),(1,7.4),(1.5,6.5)],20)
    for h in (-24,-18,-12):
        turn('silver',[(h-1.1,9.5),(h-.5,10),(h+.55,10),(h+1,9.5)],20)
    turn('rubber',[(-87,34),(-86,37),(-84,38.5),(-79,38.5),(-77,38),(-75.5,36),(-74,36),
                   (-73,37),(-71,37),(-68,35.8),(-60,30),(-52,22),(-47,18.3),(-42,16),
                   (-35,14),(-32,14),(-30,13.6),(-29,11.9),(-29,9)],36)
    for h,r in [(-34,14.4),(-38,15.3),(-42,16.5)]:
        turn('rubber',[(h-1.5,r-.5),(h-.75,r+.5),(h+.5,r+.5),(h+1,r-.6)],28)
    turn('carbon',[(-91,31),(-90,34),(-89,35),(-87,35),(-86,33)],32)
    turn('barrel',[(-144,31),(-143,33.6),(-141.5,34.75),(-139,35),(-94,35),
                   (-92,34.8),(-90,33.5),(-89.5,32)],40)
    turn('amber',[(-149,19),(-148,26),(-146,31),(-144,32.5),(-143,32.5)],32)
    turn('carbon',[(-152,17),(-151,21),(-149,22),(-148,21)],28)
    turn('silver',[(-163,12),(-161,15),(-156,16.8),(-152,16.8),(-151.5,16)],24)
    turn('alloy',[(-167,11),(-166,13.6),(-159,13.6),(-158,12.5)],8)
    turn('carbon',[(-171,10),(-170,11.8),(-167,11.8),(-166,11)],20)
    # Forged bow. A continuous tangent crosses the original seat at z=-225 mm.
    curve = [(0,-167,9),(0,-173,9.5),(-2,-177,9.8),(-6,-180,10),(-13,-183,10),
             (-19,-187,10.3),(-24,-192,10.6),(-27,-199,10.7)]
    for deg in range(180,361,6):
        t = radians(deg)
        curve.append((28*cos(t),-209+28*sin(t),10+2*abs(sin(t))))
    curve += [(28,-203,9),(27.4,-197,8),(26.4,-192,6.4),(25,-188,5),(23,-185,3.2),(22,-184,2.1)]
    g.tube([(x*.001,0,z*.001) for x,z,r in curve],[r*.001 for x,z,r in curve],Y,'forging',16,.82)
    hinge = V((-.006,0,-.18))
    toe = V((.023,0,-.187))
    a = (toe-hinge).normalized()
    g.block((hinge+toe)*.5,a,Z,.012,.031,.0038,'alloy',.0012)
    for sign in (-1,1):
        g.block(hinge+Y*sign*.008+a*.004,a,Z,.0025,.019,.009,'silver',.001)
        g.round(hinge+Y*sign*.009,Y,.0044,.0029,'carbon')
        g.round(hinge+Y*sign*.0106,Y,.00265,.0013,'silver',8)
    g.round(hinge,Y,.0026,.022,'alloy')


def buckle(g, p, along, outward, size=1):
    """Two chamfered halves, two open return slots and contrasting release ears."""
    s,a,n = basis(along,outward)
    c = V(p)
    mm = size*.001
    def plate(x,y,h,w,l,t,finish,bevel=2):
        g.block(c+(s*x+a*y+n*h)*mm,a,n,w*mm,l*mm,t*mm,finish,bevel*mm)
    for sign in (-1,1):
        plate(0,sign*10,0,51,19,12,'carbon',4)
        plate(0,sign*31,0,51,5,9,'alloy',1.8)
        for side in (-1,1):
            plate(24*side,sign*23,0,5,18,10,'carbon')
        plate(sign*25,0,1,7,21,10,'brass')
        plate(sign*22,0,5,5,15,4,'carbon')
        plate(0,sign*14,6.2,30,3,1.5,'rubber',.65)
        for k in (-1,1):
            g.round(c+(s*sign*18+a*k*10+n*6.6)*mm,n,.0024*size,.002*size,'alloy',8)
    plate(0,0,6,19,15,3,'carbon',3)
    plate(0,0,7.7,10,4,1,'silver',.8)


def keeper(g,c,along,face,width=.044):
    _,a,n = basis(along,face)
    g.block(c,a,n,width+.007,.016,.013,'binding')
    g.block(c+n*.006,a,n,width,.011,.003,'rubber',.001)


def adjuster(g,c,along,face):
    s,a,n = basis(along,face)
    for sign in (-1,1):
        g.block(c+s*(sign*.024),a,n,.006,.039,.010,'carbon')
        g.block(c+a*(sign*.017),a,n,.05,.005,.009,'alloy',.0015)
    g.block(c+n*.003,a,n,.048,.008,.011,'carbon',.002)


def patch(g, c, d, face, width, length, tex='cross', thick=.002):
    a = V(d).normalized()*length/2
    g.strap([c-a,c,c+a],width,thick,face,tex)


def dring(g, bar, out, width, length, rod):
    d = V(out).normalized()
    side = X.cross(d)
    pts = [bar-X*width*.5, bar+X*width*.5]
    for k in range(1,20):
        theta = k*pi/20
        pts.append(bar + X*((width/2+rod)*cos(theta)) + d*(sin(theta)**.74*length))
    g.tube(pts,rod,side,'alloy',10,closed=True)


def belt_frame(curve, angle, lift):
    u = radians(angle)
    c = curve(u,lift)
    d = (curve(u+.006,0)-curve(u-.006,0)).normalized()
    face = (curve(u,.01)-curve(u,0)).normalized()
    return c,d,face


def band(g, curve, start, end, width, height, raise_by, tex, steps):
    angles = [start+(end-start)*k/steps for k in range(steps+1)]
    sections = [belt_frame(curve,a,raise_by) for a in angles]
    g.strap([v[0] for v in sections],width,height,lambda k,p:sections[k][2],tex,
            repeat=max(1,round(abs(end-start)/88)))


def lift_link(g):
    x,y,z = old.HARNESS_LINK_SEAT_V2
    # Match the inner height and rod thickness used in the v2 pose.
    r1,r2 = .01485,.027
    z1,z2 = z+.007-r1,z-.077+r2
    pts = []
    for radius, centre, phase in [(r1,z1,0),(r2,z2,pi)]:
        for k in range(17):
            t = phase+k*pi/16
            pts.append(V((x,y+radius*cos(t),centre+radius*sin(t))))
    g.tube(pts,.007,X,'alloy',12,closed=True)
    c1,c2 = V((x,y+r1,z1)),V((x,y+r2,z2))
    axis = (c2-c1).normalized()
    centre = c1.lerp(c2,.53)
    g.round(centre,axis,.0118,.026,'carbon',10)
    for a in (-.012,.012):
        g.round(centre+a*axis,axis,.0123,.0032,'silver',16)
    for a in (-.0075,-.0045,-.0015,.0015,.0045,.0075):
        g.round(centre+a*axis,axis,.012,.0014,'brass',12)


def shoulder(g, sign):
    controls = old.shoulder_path(sign)
    front = old.chest_belt_point(sign*radians(16),.004)
    rear = old.chest_belt_point(-sign*radians(150),.002)
    # Wrap the ends onto the belt itself, especially at the rear quarter where
    # a straight extension of the crossover used to end in mid-air.
    controls[0] = front
    controls[1] = V((sign*.081,.225,.012))
    controls[3] = V((sign*.106,.210,.11))
    controls[4] = V((sign*.126,.19,.158))
    controls[5] = V((sign*.144,.15,.189))
    controls[6] = V((sign*.151,.077,.224))
    controls[7] = V((sign*.149,-.029,.224))
    controls[8] = V((sign*.137,-.121,.190))
    controls[9] = V((sign*.092,-.184,.149))
    controls[-3] = V((-sign*.044,-.207,.045))
    controls[-2] = V((-sign*.087,-.185,.008))
    controls[-1] = rear
    pts = B.catmull(controls,4)
    # Two continuous padded sleeves carry the webbing over the existing shoulder line.
    normals = [old.strap_outward(pts,i,sign) for i in range(len(pts))]
    path = [p+n*(.003 if p.z>.15 else .001) for p,n in zip(pts,normals)]
    g.strap(path,.045,.006,lambda k,p:normals[k],repeat=3)
    for end,angle in [(front,sign*16),(rear,-sign*150)]:
        _,a,n = belt_frame(old.chest_belt_point,angle,.004)
        g.block(end+n*.001,a,n,.051,.048,.009,'binding',.004)
        patch(g,end+n*.006,Z,n,.039,.037,'cross',.0025)
    sel = [i for i,p in enumerate(pts) if p.z>.125 and p.y>-.188]
    sleeve = [path[i]-normals[i]*.010 for i in sel]
    g.strap(sleeve,lambda k:.073 if 0<k<len(sel)-1 else .063,.016,lambda k,p:normals[sel[k]],'pad')
    for k in [sel[2],sel[-3]]:
        d = (pts[k+1]-pts[k-1]).normalized()
        keeper(g,path[k]+normals[k]*.001,d,normals[k],.066)
    for k in [3,sel[0]-2,sel[-1]+2]:
        d = (pts[k+1]-pts[k-1]).normalized()
        n = normals[k]
        if k==3:
            patch(g,path[k]+n*.0035,d,n,.041,.034)
        else:
            adjuster(g,path[k]+n*.006,d,n)
    # Short sewn return folded out over the front bar.
    k = sel[0]-2
    n = normals[k]
    pts2 = [path[j]+normals[j]*(.012 if j>=k-1 else .009) for j in range(k-3,k+1)]
    g.strap(pts2,.04,.005,n)
    keeper(g,pts2[1],pts2[2]-pts2[0],n,.04)
    rx,ry,rz = old.STERNAL_RING
    patch(g,V((sign*rx,ry+.005,rz-.012)),Z,Y,.038,.045,'cross',.009)


def chest(parts):
    cp = old.chest_belt_point
    for name,lo,hi,steps in [('BeltFront',-50,50,26),('BeltBack',50,310,60)]:
        g = parts[name]
        band(g,cp,lo,hi,.046,.006,0,'web',steps)
    back,front = parts['BeltBack'], parts['BeltFront']
    for side in [-1,1]:
        band(back,cp,side*52,side*122,.079,.013,-.008,'pad',22)
        adjuster(back,*belt_frame(cp,side*100,.006))
        keeper(back,*belt_frame(cp,side*68,.003))
    buckle(front,*belt_frame(cp,-26,.011))
    keeper(front,*belt_frame(cp,-43,.004))
    keeper(front,*belt_frame(cp,39,.004))
    # Keeper under the front webbing, on the original non-pivoting Body.
    c,a,n = belt_frame(cp,28,.005)
    keeper(parts['Body'],c,a,n)
    # The back panel moves as one piece in HoistHarnessProp. Keep its trim and
    # ring on this same part so they cannot peel away as the straps conform.
    g = parts['BackPad']
    pad_c = V((0,-.229,.061))
    g.strap([pad_c+Z*z for z in (-.091,-.081,-.064,0,.068,.081,.092)],
            lambda k:[.123,.152,.162,.168,.16,.153,.127][k],.026,-Y,'duck')
    for side in (-1,1):
        c = V((side*.059,-.243,.076))
        patch(g,c,Z+X*side*.085,-Y,.028,.139,'pad',.006)
        patch(g,c+V((0,-.004,-.038)),Z,-Y,.025,.026)
    for h in (-.01,.014):
        patch(g,V((0,-.246,h)),X,-Y,.017,.14,'web',.005)
    g.block((0,-.246,.113),Z,-Y,.069,.055,.010,'carbon',.008)
    patch(g,V((0,-.253,.113)),Z,-Y,.041,.041,'cross',.008)
    patch(g,V((0,-.246,.052)),Z,-Y,.09,.045,'tag',.006)
    dring(g,V((0,-.257,.122)),(0,-.37,1),.048,.038,.0049)
    lift_link(parts['Link'])
    for sign, suffix in [(-1,'Left'),(1,'Right')]:
        shoulder(parts['Strap'+suffix],sign)
        ring = parts['RingLeft' if sign<0 else 'Ring']
        bar = V((sign*.088,.236,.032))
        dring(ring,bar,(0,.84,-.49),.037,.032,.0053)
        start = V((.025+.012*sign,.29,-.016))
        finish = V((sign*.088,.264,.020))
        strap = parts['Riser'+suffix]
        d = (finish-start).normalized()
        _,_,n = basis(d,(0,.3,1))
        strap.strap([start.lerp(finish,k/6) for k in range(7)],.032,.006,n,'red')
        patch(strap,start.lerp(finish,.5)+n*.0036,d,n,.029,.032,'redcross')
        for t in [.18,.82]:
            patch(strap,start.lerp(finish,t)+n*.0037,d,n,.032,.006,'binding',.002)


def seat(parts):
    curve = H.seat_belt_point
    g = parts['Belt']
    band(g,curve,0,360,.045,.006,0,'web',72)
    band(g,curve,51,309,.076,.014,-.008,'pad',48)
    buckle(g,*belt_frame(curve,-24,.010))
    for angle in [-45,35,90,-90,145,-145]:
        keeper(g,*belt_frame(curve,angle,.003))
    for angle in [74,114,-74,-114]:
        # Soft side loops are sewn to the belt at both ends.
        c,a,n = belt_frame(curve,angle,.004)
        path = [c+a*w+n*r-Z*z for w,r,z in [(-.03,0,.008),(-.029,.012,.023),(-.022,.014,.032),
                                             (0,.015,.035),(.022,.014,.032),(.029,.012,.023),(.03,0,.008)]]
        g.tube(path,.0035,n,'binding',6)
    ring = V((0,.2,.035))
    g = parts['Body']
    patch(g,V((0,.19,.067)),Z,Y,.054,.058,'cross',.013)
    patch(g,V((0,.202,.052)),Z,Y,.041,.038,'web',.009)
    keeper(g,V((0,.204,.064)),Z,Y,.039)
    dring(g,ring,(0,.42,-1),.046,.042,.0058)
    for sign, suffix in [(-1,'Left'),(1,'Right')]:
        def loop(t,lift):
            return H.leg_loop_point(sign,t,lift)
        g = parts['Loop'+suffix]
        band(g,loop,0,360,.044,.006,0,'web',48)
        band(g,loop,-150,110,.066,.012,-.008,'pad',32)
        buckle(g,*belt_frame(loop,60,.009),size=.84)
        for deg in (29,95,-28):
            keeper(g,*belt_frame(loop,deg,.002))
        start = ring+V((0,.42,-1)).normalized()*.042+V((sign*.010,.004,.004))
        end = loop(radians(-28),.004)
        g = parts['SpanLeg'+suffix]
        g.strap([start,start.lerp(end,.5),end],.030,.0055,Y)
        _,d,n = basis(end-start,Y)
        patch(g,start.lerp(end,.29)+n*.0033,d,n,.027,.027)
    g = parts['SpanRiser']
    start = V((0,.204,.062))
    end = V((.0271,.2173,.3688))
    _,d,n = basis(end-start,(0,1,.4))
    g.strap([start.lerp(end,k/8) for k in range(9)],.038,.006,n)
    for t in (.135,.87):
        patch(g,start.lerp(end,t)+n*.004,d,n,.036,.052,'cross',.003)
    for t in (.23,.78):
        patch(g,start.lerp(end,t)+n*.004,d,n,.038,.009,'binding',.003)
    patch(g,start.lerp(end,.685)+n*.004,d,n,.032,.017,'tag',.003)


def rebuild(payload, name, builder, output):
    B.reset_scene()
    col = B.collection('TSC '+name)
    obj = payload['assets'][name]
    pieces = {p['name']: Piece() for p in obj['parts']}
    builder(pieces)
    meshes = [pieces[p['name']].emit(p,col) for p in obj['parts']]
    for key,anchor in obj['anchors'].items():
        B.anchor(key, B.B2U.to_3x3()@V(anchor['position']),col)
    bpy.context.view_layer.update()
    if name=='Harness':
        old.eye_check(col)
    files = atlas(B,name,output)
    mat = payload['materials'][name+'Atlas']
    if any(mat[key] != path for key,path in files.items()):
        raise ValueError('Texture contract changed')
    B.apply_atlas_material(name,meshes,output,mat)
    for part,mesh in zip(obj['parts'],meshes):
        data = B.mesh_payload([mesh],mesh.matrix_world)
        if len(data['submeshes'])!=1 or data['submeshes'][0]['material']!=name+'Atlas':
            raise ValueError('Expected one atlas per part')
        if not (0 < data['vertexCount'] < 65536):
            raise ValueError('Unexpected mesh size')
        part['mesh'] = data
    obj['triangles'] = sum(len(p['mesh']['indices'])//3 for p in obj['parts'])
    print('REBUILT',name,obj['triangles'],'triangles',sum(p['mesh']['vertexCount'] for p in obj['parts']),'vertices')
    B.export_fbx(col,B.OUT/'fbx'/f'TSC_{name}.fbx')
    for img in bpy.data.images:
        if img.source=='FILE' and img.users:
            img.pack()
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(B.OUT/f'TSC_{name}.blend'),compress=True)


def main():
    if B.OUT==SOURCE or SOURCE in B.OUT.parents:
        raise ValueError('Build to a staging folder')
    (B.OUT/'fbx').mkdir(exist_ok=True,parents=True)
    output = B.OUT/'runtime'
    output.mkdir(exist_ok=True)
    for fname, group in [('hoist_props.json',[('Hook',hook)]),
                         ('hoist_props_v2.json',[('Harness',chest),('Seat',seat)])]:
        payload = json.loads((SOURCE/fname).read_text(encoding='utf-8-sig'))
        for name,builder in group:
            rebuild(payload,name,builder,output)
        payload['generator'] = 'Blender '+bpy.app.version_string+' (TSC hoist detail)'
        data=json.dumps(payload,allow_nan=False,separators=(',',':'))
        if len(data.encode())>=16*1024*1024:
            raise ValueError('Oversize payload')
        (output/fname).write_text(data,encoding='utf-8')
    print('HOIST DETAIL OK')


if __name__=='__main__':
    main()
