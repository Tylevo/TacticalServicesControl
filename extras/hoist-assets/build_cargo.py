"""Build the TSC cargo cradle and alternate shell with Blender 4.5.
Run with --background --python build_cargo.py -- <preview-dir>.
The runtime binds the green case directly from a loaded level. Only original
parts use this UV atlas. --proof skips the bake and writes previews only.
"""
import bpy, bmesh, json, math, sys, shutil
from pathlib import Path
from mathutils import Vector, Quaternion
from collections import defaultdict

bpy.ops.wm.read_factory_settings(use_empty=True)
scene=bpy.context.scene
here=Path(__file__).resolve().parent
output=here.parents[1]/"project/SamSWAT.FireSupport/CopyToOutput/assets/content/hoist"
preview=Path(sys.argv[sys.argv.index("--")+1])
preview.mkdir(parents=True,exist_ok=True)
proof="--proof" in sys.argv
sys.path.insert(0,str(here.parent/"fulton-assets"))
import build_fulton_assets as B
B.OUT=preview/"work"/"cargo"
B.ATLAS['Cargo']=(2816,.135,1.)
B.AO_WEIGHT['Cargo']=.77
scene.world=bpy.data.worlds.new("Bake")
palette={
    'Shell':('paint','414c35',.64), 'Moss':('paint','535c41',.63),
    'Rail':('paint','495038',.60),'Interior':('rubber','343927',.76),
    'Web':('webbing','524d35',.88),'Seam':('plainfabric','887d5c',.8),
    'Seal':('rubber','141711',.83), 'Bumper':('rubber','232521',.68),
    'Grip':('rubber','282a22',.60), 'Foam':('plainfabric','292b24',.95),
    'Manganese':('paint','373936',.46), 'Rivet':('metal','9d9b88',.51),
    'Oxide':('metal','645f50',.56), 'Undercut':('paint','30372a',.73),
    'Pull':('paint','ae6127',.61), 'Primer':('paint','756c50',.7)
}
def inventory_mask():
    # Rasterize the inventory stencil into a node mask before the atlas bake.
    # The stencil bridges keep the centres connected on a cut sheet.
    import numpy as np
    chars=bpy.data.curves.new("Stencil",'FONT')
    chars.body='07'
    chars.align_x='CENTER'
    bold=Path("C:/Windows/Fonts/arialbd.ttf")
    if bold.is_file():chars.font=bpy.data.fonts.load(str(bold))
    ref=bpy.data.objects.new("Stencil",chars)
    scene.collection.objects.link(ref)
    dg=bpy.context.evaluated_depsgraph_get()
    evaluated=ref.evaluated_get(dg)
    mesh=evaluated.to_mesh()
    points=np.array([v.co[:2] for v in mesh.vertices])
    points=(points-points.min(0))/np.ptp(points,axis=0)*[496,368]+[8,8]
    stencil=np.zeros((384,512,4),np.float32)
    for tri in mesh.loop_triangles:
        a,b,c=points[list(tri.vertices)]
        lo=np.floor(np.minimum(np.minimum(a,b),c)).astype(int)
        hi=np.ceil(np.maximum(np.maximum(a,b),c)).astype(int)+1
        x,y=np.meshgrid(np.arange(lo[0],hi[0]),np.arange(lo[1],hi[1]))
        def side(q,r):return (x-r[0])*(q[1]-r[1])-(y-r[1])*(q[0]-r[0])
        s1,s2,s3=side(a,b),side(b,c),side(c,a)
        yes=((s1>=0)&(s2>=0)&(s3>=0))|((s1<=0)&(s2<=0)&(s3<=0))
        stencil[y[yes],x[yes],:3]=1
    stencil[:,116:129,:3]=0
    stencil[175:185,275:,:3]=0
    stencil[:,:,3]=1
    evaluated.to_mesh_clear()
    bpy.data.objects.remove(ref,do_unlink=True)
    img=bpy.data.images.new('Fleet number',width=512,height=384)
    img.pixels.foreach_set(stencil.ravel())
    img.pack()
    return img
stencil=inventory_mask()
mats={}
for name,(kind,c,r) in palette.items():
    tint=B.srgb(*bytes.fromhex(c))
    B.SURFACES[name]=(kind,tint,r)
    m=B.material(name)
    m.diffuse_color=tint
    mats[name]=m
    if kind not in ('paint','rubber','metal'):continue
    # A patchy dust veil is strongest at the base and around contact edges.
    g=B.Graph(m); bs=g.nodes['Principled BSDF']
    # Box faces have four convex corners and therefore read as entirely
    # worn to a vertex-curvature shader. Use each real chamfer as a mask.
    edge=g.new('ShaderNodeAttribute')
    edge.attribute_name='Rim'
    pnt=g.math('ADD',.50,g.math('MULTIPLY',edge.outputs['Fac'],.156))
    for node in list(g.nodes):
        if node.type=='NEW_GEOMETRY':
            for link in list(node.outputs['Pointiness'].links):
                g.link(pnt,link.to_socket)
    old=bs.inputs['Base Color'].links[0].from_socket
    p=g.new('ShaderNodeTexCoord').outputs['Object']
    xyz=g.new('ShaderNodeSeparateXYZ');g.link(g.new('ShaderNodeNewGeometry').outputs['Position'],xyz.inputs['Vector'])
    streak=g.new('ShaderNodeMapping');streak.inputs['Scale'].default_value=(1,1,.18)
    g.link(p,streak.inputs['Vector'])
    run=g.ramp(g.noise(streak.outputs['Vector'],49.,5.),.42,.65)
    haze=g.ramp(g.noise(p,8.,6.,.63),.25,.72)
    edge=edge.outputs['Fac']
    scuff=g.math('MULTIPLY',edge,g.ramp(g.noise(p,80.,3.),.38,.67))
    v=g.mix(g.math('MULTIPLY',run,.36),old,B.scale_colour(tint,.43))
    sand=g.math('MULTIPLY',haze,g.ramp(xyz.outputs['Z'],.43,.01))
    v=g.mix(g.math('MULTIPLY',sand,.36),v,B.srgb(128,108,82))
    v=g.mix(g.math('MULTIPLY',scuff,.50),v,B.srgb(139,133,107))
    # Sparse abrasion on broad surfaces, extending along the drag direction.
    if kind=='paint':
        drag=g.new('ShaderNodeMapping')
        drag.inputs['Scale'].default_value=(.049,1,.64)
        g.link(p,drag.inputs['Vector'])
        incisions=g.ramp(g.noise(drag.outputs['Vector'],126.,2.,.58),.639,.732)
        abrasion=g.math('MULTIPLY',incisions,g.ramp(g.noise(p,9.,3.),.44,.64))
        v=g.mix(g.math('MULTIPLY',abrasion,.52),v,B.srgb(169,165,135))
        drag.inputs['Rotation'].default_value=(.14,.061,-.068)
        oxide=g.ramp(g.noise(p,34.,5.,.71),.28,.59)
        v=g.mix(g.math('MULTIPLY',oxide,.24),v,B.scale_colour(tint,.24))
        # Wear follows the pressed edges and patchy rubs through the finish.
        stipple=g.noise(p,208.,3.,.62)
        exposure=g.math('ADD',g.math('MULTIPLY',g.noise(p,24.,4.),.48),g.math('MULTIPLY',stipple,.52))
        pinholes=g.ramp(exposure,.648,.696)
        flakes=g.math('MULTIPLY',pinholes,g.ramp(g.noise(p,7.,3.),.48,.63))
        grind=g.math('MAXIMUM',flakes,g.math('MULTIPLY',abrasion,1.4,clamp=True))
        rub=g.mix(g.ramp(exposure,.43,.58),B.srgb(55,43,29),B.srgb(164,152,120))
        v=g.mix(grind,v,rub)
        g.link(g.bump(g.math('SUBTRACT',1.,grind),.45,.0024,bs.inputs['Normal'].links[0].from_socket),bs.inputs['Normal'])
        if name=='Shell':
            # Project through the front wall only, leaving the inside clean.
            local=g.new('ShaderNodeSeparateXYZ');g.link(p,local.inputs[0])
            xy=g.new('ShaderNodeCombineXYZ')
            for axis,origin,width,index in [('X',-.299,.124,0),('Z',.405,.108,1)]:
                g.link(g.math('DIVIDE',g.math('SUBTRACT',local.outputs[axis],origin),width),xy.inputs[index])
            spray=g.new('ShaderNodeTexImage')
            spray.image=stencil
            spray.extension='CLIP'
            g.link(xy.outputs[0],spray.inputs[0])
            ink=g.math('MULTIPLY',spray.outputs[0],g.ramp(local.outputs['Y'],-.388,-.389))
            ink=g.math('MULTIPLY',ink,g.ramp(exposure,.592,.448))
            v=g.mix(g.math('MULTIPLY',ink,.71),v,B.srgb(199,196,164))
        # Mud breaks off along a changing height at the foot of the case.
        h=g.math('ADD',xyz.outputs['Z'],g.math('MULTIPLY',g.noise(p,6.,5.,.73),.44))
        splatter=g.math('MULTIPLY',g.ramp(h,.49,.26),g.ramp(exposure,.49,.58))
        v=g.mix(g.math('MULTIPLY',splatter,.78),v,B.srgb(94,74,52))
    g.link(v,bs.inputs['Base Color'])
    # Break up long highlights with rubbed areas, dry edges and minute surface noise.
    gloss=g.math('ADD',r-.13,g.math('MULTIPLY',haze,.24))
    g.link(g.math('SUBTRACT',gloss,g.math('MULTIPLY',scuff,.16),clamp=True),bs.inputs['Roughness'])
pivots={'Body':(0,0,0),'Lid':(0,.399,.718),'Carrier':(0,0,0),'Cap':(0,.399,.718),
        'CatchLeft':(-.364,-.43,.549),'CatchRight':(.364,-.43,.549)}
objects={}
part='Body'
def element(b,mat,w,at=(0,0,0),rot=None,seg=2):
    layer=b.faces.layers.float.new('Rim')
    if w:
        chamfer=bmesh.ops.bevel(b,geom=list(b.edges),offset=min(w*.67,.0019),segments=1,affect='EDGES',clamp_overlap=True)
        for face in chamfer['faces']:face[layer]=1.
    bmesh.ops.recalc_face_normals(b,faces=list(b.faces))
    mesh=bpy.data.meshes.new(mat)
    b.to_mesh(mesh);b.free()
    for poly in mesh.polygons:poly.use_smooth=False
    o=bpy.data.objects.new(mat,mesh);scene.collection.objects.link(o)
    o.location=at
    if rot:o.rotation_mode='QUATERNION';o.rotation_quaternion=rot
    o.data.materials.append(mats[mat])
    objects.setdefault(part,[]).append(o)
    return o
def box(at,size,mat,w=.002,angle=0,axis='Z',seg=2):
    b=bmesh.new();bmesh.ops.create_cube(b,size=1)
    for v in b.verts:v.co=Vector(tuple(x*y for x,y in zip(v.co,size)))
    r=Quaternion(Vector(tuple(1 if a==axis else 0 for a in 'XYZ')),math.radians(angle))
    return element(b,mat,w,at,r,seg)
def tube(a,z,r,mat,n=12,w=.0008):
    a,z=Vector(a),Vector(z);b=bmesh.new()
    bmesh.ops.create_cone(b,cap_ends=True,cap_tris=False,segments=n,radius1=r,radius2=r,depth=(z-a).length)
    return element(b,mat,w,(z+a)*.5,(z-a).to_track_quat('Z','Y'),1)
def outline(x,y,c):
    return [(-x+c,-y),(x-c,-y),(x,-y+c),(x,y-c),(x-c,y),(-x+c,y),(-x,y-c),(-x,-y+c)]
def profile(rows,mat,w=.003,solid=False):
    b=bmesh.new()
    rings=[[b.verts.new((x,y,z)) for x,y in outline(a,h,c)] for z,a,h,c in rows]
    if solid:
        b.faces.new(rings[0][::-1]);b.faces.new(rings[-1])
    else:rings.append(rings[0])
    for l,r in zip(rings,rings[1:]):
        for i in range(8):
            k=(i+1)%8;b.faces.new((l[i],l[k],r[k],r[i]))
    return element(b,mat,w)
def rim(z1,z2,a,d,c,t,mat,w=.002):
    profile([(z1,a,d,c),(z2,a,d,c),(z2,a-t,d-t,c*.82),(z1,a-t,d-t,c*.82)],mat,w)
def pad(at,width,depth,height,cut,mat,w=.002):
    b=bmesh.new()
    vs=[[b.verts.new((x,y,z)) for x,y in outline(width/2,depth/2,cut)] for z in [-height*.5,height*.5]]
    b.faces.new(vs[0][::-1]);b.faces.new(vs[1])
    for i in range(8):j=(i+1)%8;b.faces.new((vs[0][i],vs[0][j],vs[1][j],vs[1][i]))
    return element(b,mat,w,at)

def pin(at,axis='Y',rad=.008):
    a=Vector(at);d=Vector((1 if axis=='X' else 0,1 if axis=='Y' else 0,0))
    tube(a-d*.002,a+d*.002,rad*1.25,'Oxide',12,.0006)
    tube(a-d*.004,a+d*.004,rad,'Rivet',6,.0005)
    tube(a-d*.0043,a+d*.0043,rad*.46,'Manganese',6,0)
def strut(a,b,size,mat):
    a,b=Vector(a),Vector(b)
    o=box((a+b)*.5,(*size,(a-b).length),mat,.001)
    o.rotation_mode='QUATERNION'
    o.rotation_quaternion=(b-a).to_track_quat('Z','Y')
def press(at,width,height,depth,axis,side,mat='Shell',cut=.012):
    # Sloped dies leave a flange, shoulder and broad flat crown.
    b=bmesh.new()
    prev=None
    for t,z in [(0,-.002),(0,0),(.003,.001),(.011,depth-.0015),(.014,depth)]:
        ring=[]
        for x,y in outline(width*.5-t,height*.5-t,max(.003,cut-t*.55)):
            co={'X':(side*z,x,y),'Y':(x,side*z,y),'Z':(x,y,z)}[axis]
            ring.append(b.verts.new(co))
        if prev:
            for i in range(8):
                j=(i+1)%8
                b.faces.new((prev[i],prev[j],ring[j],ring[i]))
        else:b.faces.new(ring[::-1])
        prev=ring
    b.faces.new(ring)
    return element(b,mat,0,at)
def cheek(s,j):
    global part
    # Fold the flat guard around the three faces of each clipped corner.
    b=bmesh.new()
    path=[(.494,.393),(.531,.393),(.555,.369),(.555,.331)]
    rows=[]
    for k,(x,y) in enumerate(path):
        end=k==0 or k==3
        rows.append([b.verts.new((x*s,y*j,z)) for z in (.163 if end else .127,.607 if end else .655)])
    for a,c in zip(rows,rows[1:]):b.faces.new((a[0],a[1],c[1],c[0]))
    bmesh.ops.solidify(b,geom=list(b.faces),thickness=.004)
    element(b,'Rail',.001)
    for z in [.189,.59]:
        pin((s*.512,j*.396,z),rad=.006)
        pin((s*.556,j*.351,z),'X',rad=.006)
    # Replaceable black corner shoes, with a lip at the base and lid seam.
    for top,z,h in [(False,.104,.107),(True,.769,.078)]:
        part='Lid' if top else 'Body'
        pad((s*.497,j*.36,z),.124,.084,h,.014,'Bumper',.002)
        pad((s*.516,j*.322,z),.086,.102,h,.012,'Bumper',.002)
        for e in [-1,1]:
            z1=z+e*h*.315
            box((s*.494,j*.401,z1),(.096,.007,.008),'Grip',.001)
            box((s*.56,j*.321,z1),(.006,.089,.008),'Grip',.001)
        pin((s*.475,j*.402,z),rad=.005)
    part='Body'
def bracket(x):
    # The two tension links wrap a transverse pin on the top strap.
    global part
    part='Carrier'
    box((x,-.401,.298),(.062,.017,.543),'Undercut')
    box((x,-.411,.28),(.048,.006,.372),'Web')
    for sign in [-1,1]:
        box((x+sign*.018,-.414,.28),(.002,.001,.354),'Seam',0)
        for z in [.108,.392]:
            strut((x-.018*sign,-.414,z),(x+.018*sign,-.414,z+.055),(.001,.002),'Seam')
    box((x,-.415,.548),(.09,.009,.142),'Manganese')
    for i in [-1,1]:
        box((x+i*.036,-.421,.55),(.011,.028,.079),'Manganese')
        pin((x+i*.027,-.42,.49))
        pin((x+i*.028,-.42,.598))
    tube((x-.052,-.43,.549),(x+.052,-.43,.549),.009,'Oxide')
    part='CatchLeft' if x<0 else 'CatchRight'
    box((x,-.435,.608),(.057,.012,.121),'Manganese')
    for i in [-1,1]:
        box((x+i*.025,-.44,.612),(.006,.012,.108),'Oxide')
        tube((x+i*.025,-.438,.638),(x+i*.025,-.435,.755),.0045,'Rivet',10)
    tube((x-.029,-.435,.755),(x+.029,-.435,.755),.0045,'Rivet',10)
    box((x,-.445,.618),(.03,.006,.057),'Bumper')
    box((x,-.446,.571),(.056,.009,.017),'Oxide')
    tube((x-.034,-.445,.657),(x+.034,-.445,.657),.005,'Rivet',10)
    part='Cap'
    box((x,-.417,.778),(.071,.013,.115),'Manganese')
    box((x,-.428,.765),(.066,.017,.012),'Oxide')
    for j in [-1,1]: pin((x+.021*j,-.424,.803),rad=.005)
# Straight, press-formed walls. This insert is only used if the level has no green case.
part='Body'
profile([(.041,.543,.382,.017),(.099,.552,.39,.019),(.655,.552,.39,.019),
         (.70,.555,.397,.021),(.709,.555,.397,.021),(.709,.519,.357,.017),
         (.089,.513,.353,.015),(.041,.513,.353,.015)],'Shell')
pad((0,0,.064),1.069,.75,.045,.022,'Interior')
pad((0,0,.091),1.028,.706,.016,.014,'Foam')
rim(.684,.71,.555,.397,.018,.04,'Rail')
rim(.710,.718,.552,.394,.017,.032,'Seal')
rim(.121,.138,.554,.395,.017,.019,'Undercut')
for s in [-1,1]:
    # Press-formed returns, with space left around the bail.
    for z in [.202,.281,.611]:
        press((0,s*.39,z),.601,.058,.01,'Y',s,'Shell',.021)
    for j in [-1,1]:
        press((j*.438,s*.39,.39),.068,.431,.012,'Y',s,'Shell',.023)
    box((0,s*.393,.437),(.301,.011,.146),'Undercut')
    box((0,s*.400,.437),(.258,.007,.118),'Bumper')
    for j in [-1,1]:
        x=.107*j
        box((x,s*.405,.47),(.034,.011,.072),'Manganese')
        pin((x,s*.413,.493),rad=.006)
        tube((x-.021,s*.42,.467),(x+.021,s*.42,.467),.009,'Oxide')
        tube((x,s*.421,.467),(.082*j,s*.438,.399),.0065,'Oxide')
    tube((-.087,s*.438,.399),(.087,s*.438,.399),.007,'Oxide')
    tube((-.073,s*.438,.399),(.073,s*.438,.399),.013,'Grip',12)
    # A pair of inset stiffening channels on the short ends.
    for z in [.214,.298,.572]:
        press((s*.552,0,z),.387,.063,.012,'X',s,'Shell',.023)
    box((s*.555,0,.443),(.008,.251,.121),'Undercut')
    box((s*.558,0,.443),(.009,.207,.078),'Seal')
    for y in [-.1,.1]:
        box((s*.568,y,.461),(.027,.022,.102),'Manganese',.001)
        pin((s*.581,y,.481),'X')
    tube((s*.576,-.098,.435),(s*.576,.098,.435),.011,'Grip')
    # External sheet corner angles. Keep narrow folds and a flat face.
    for j in [-1,1]:
        cheek(s,j)
    for j in [-1,1]:
        tube((.071*j,s*.438,.399),(.078*j,s*.438,.399),.014,'Manganese',12,.0005)
    for i in range(-5,6):
        x=i*.011
        tube((x,s*.438,.399),(x+.003,s*.438,.399),.014,'Grip',10,0)
# A pressure equalising valve and a deeply inset slotted cap.
for r,y,mat in [(.042,-.396,'Undercut'),(.036,-.403,'Manganese'),(.029,-.412,'Oxide'),(.024,-.418,'Grip')]:
    tube((.232,y+.009,.453),(.232,y,.453),r,mat,20,.001)
box((.232,-.419,.453),(.039,.004,.007),'Seal',.001,-21,'Y')
for x in [.177,.287]:pin((x,-.391,.455),rad=.006)
# One level lid with a gasket, stamped shallow flutes and folded edge seams.
part='Lid'
pad((0,0,.773),1.101,.787,.101,.017,'Shell')
rim(.718,.743,.554,.397,.02,.035,'Rail')
for y in [-.277,-.139,0,.139,.277]:
    press((0,y,.8235),.604,.082,.012,'Z',1,'Shell',.03)
for j in [-1,1]:
    press((j*.465,0,.8235),.08,.71,.014,'Z',1,'Shell',.023)
    for y in [-.181,.181]:
        pad((j*.465,y,.839),.053,.182,.009,.008,'Undercut',.001)
    for x in [-.246,.246]:
        press((x,.393*j,.784),.14,.052,.007,'Y',j,'Shell',.016)
pad((0,0,.723),1.02,.701,.016,.018,'Interior')
for y in [-.26,-.086,.086,.26]:
    box((0,y,.713),(.955,.022,.008),'Undercut')
# A common folded-steel carrier under both the map insert and TSC insert.
# Two channels continue into each side strap and terminate at a through-pin.
for s in [-1,1]:
    part='Carrier'
    y=.263*s
    box((0,y,.021),(1.142,.078,.036),'Manganese')
    box((0,y,.004),(1.117,.06,.008),'Bumper')
    for j in [-1,1]:
        box((.559*j,y,.116),(.016,.078,.20),'Manganese')
        box((.558*j,y,.365),(.012,.076,.48),'Web')
        for i in [-1,1]:
            box((j*.565,y+.03*i,.364),(.001,.0019,.447),'Seam',0)
        for sign in [-1,1]:
            strut((j*.564,y-.029*sign,.408),(j*.564,y+.029*sign,.475),(.001,.002),'Seam')
        box((j*.566,y,.14),(.011,.088,.082),'Manganese')
        for i in [-1,1]:
            pin((j*.573,y+.026*i,.142),'X')
            pin((j*.571,y+.025*i,.52),'X')
        box((j*.566,y,.531),(.011,.09,.073),'Manganese')
        for yy in (y-.037,y+.037):
            strut((j*.565,yy,.543),(j*.579,yy,.605),(.012,.011),'Oxide')
        tube((.579*j,y-.048,.604),(.579*j,y+.048,.604),.008,'Rivet')
        tube((.571*j,y-.054,.55),(.571*j,y+.054,.55),.008,'Oxide')
    # Two stack runners, an unpainted lower edge, and folded shoe ends.
    x=.364*s
    box((x,0,.026),(.075,.833,.024),'Manganese')
    box((x,.405,.368),(.061,.014,.707),'Undercut')
    for j in [-1,1]:
        box((x,j*.405,.055),(.087,.028,.093),'Manganese')
        pin((x-.026,j*.421,.064))
        pin((x+.026,j*.421,.064))
    box((x,.416,.675),(.113,.015,.07),'Manganese')
    tube((x-.075,.413,.719),(x+.075,.413,.719),.008,'Rivet')
    part='Cap'
    box((x,0,.828),(.067,.821,.011),'Bumper')
    box((x,0,.837),(.069,.833,.013),'Manganese')
    box((x,.404,.782),(.066,.016,.108),'Manganese')
    tube((x-.044,.413,.719),(x+.044,.413,.719),.013,'Oxide')
    for j in [-1,1]:
        box((x+j*.03,0,.844),(.006,.818,.012),'Oxide')
        box((x,.266*j,.844),(.048,.119,.009),'Bumper')
        for k in [-1,1]:
            tube((x,j*.266+k*.043,.847),(x,j*.266+k*.043,.851),.006,'Oxide',6,0)
        # Small doubled safety stripe, rubbed away at the edges.
        if s>0:
            box((x,j*.349,.844),(.052,.021,.0016),'Pull',0)
            box((x,j*.369,.844),(.052,.007,.0016),'Pull',0)
    bracket(x)
# A single fabric pull loop tucked behind the right-hand latch.
part='CatchRight'
strut((.354,-.451,.571),(.341,-.462,.491),(.004,.014),'Pull')
strut((.341,-.462,.491),(.377,-.459,.565),(.004,.014),'Pull')
# Lift beam on its own pivot. The two upper spans tuck into the hook bow.
part='Spreader'
pivots[part]=(0,0,1.60)
box((0,0,1.60),(1.27,.046,.047),'Manganese',.006)
box((0,0,1.623),(1.226,.052,.011),'Oxide',.003)
for side in [-1,1]:
    x=side*.62
    box((x,0,1.6),(.071,.107,.072),'Bumper',.007)
    box((side*.515,0,1.6),(.025,.05,.051),'Pull',.003)
    for y in [-.05,.05]:
        tube((x,y,1.606),(x,y,1.554),.008,'Oxide')
    tube((x,-.058,1.554),(x,.058,1.554),.008,'Rivet')
    tube((x,-.059,1.6),(x,.059,1.6),.011,'Rivet')
    for j in [-1,1]:
        tube((x,j*.05,1.602),(x,j*.061,1.602),.006,'Manganese',6)
    tube((x*.959,0,1.62),(side*.015,0,1.861),.008,'Oxide')
    tube((x*.958,0,1.62),(x*.868,0,1.644),.012,'Manganese')
    tube((side*.02,0,1.856),(side*.09,0,1.828),.011,'Manganese')
tube((-.024,0,1.861),(.024,0,1.861),.009,'Rivet')
# The editable web is straight and one metre long. The game bends it through
# the suspension points without changing its thickness or rotating to camera.
part='Webbing'
pivots[part]=(1.2,0,0)
def tape(lo,hi,x,r,w,mat):
    b=bmesh.new()
    prev=None
    for i in range(25):
        t=lo+(hi-lo)*i/24
        ring=[b.verts.new((1.2+x+a,y,t)) for a,y in [(-r,-w),(r,-w),(r,w),(-r,w)]]
        if prev:
            for k in range(4):
                j=(k+1)%4
                b.faces.new((prev[k],prev[j],ring[j],ring[k]))
        else:b.faces.new(ring[::-1])
        prev=ring
    b.faces.new(ring)
    element(b,mat,0)
tape(0,1,0,.0026,.019,'Web')
for s in [-1,1]:
    for y in [-.014,.014]:
        seam=box((1.2+s*.00265,y,.5),(.0005,.0019,.997),'Seam',0)
        # Subdivide the seam along its length to follow the same bend.
        bm=bmesh.new();bm.from_mesh(seam.data)
        bmesh.ops.subdivide_edges(bm,edges=[e for e in bm.edges if e.calc_length()>.9],cuts=23,use_grid_fill=True)
        bm.to_mesh(seam.data);bm.free()
    for z in [.064,.936]:
        tape(z-.064,z+.064,s*.004,.0015,.019,'Web')
        for i in [-1,1]:
            strut((1.2+s*.0055,i*.014,z-.033),(1.2+s*.0055,-i*.014,z+.033),(.001,.002),'Seam')
            box((1.2+s*.0055,0,z+i*.035),(.001,.035,.004),'Seam',0)
        for end in [-1,1]:
            box((1.2+s*.0056,0,z+end*.055),(.001,.038,.015),'Undercut',0)
# Join the static pieces by moving assembly. Use flat steel faces and a single chamfer.
groups={}
for name,pieces in objects.items():
    bpy.ops.object.select_all(action='DESELECT')
    for o in pieces:o.select_set(True)
    bpy.context.view_layer.objects.active=pieces[0]
    bpy.ops.object.join()
    o=pieces[0];o.name=name;o.data.name=name
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    scene.cursor.location=pivots[name];bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    groups[name]=o
    if name=='Webbing':o['tsc_texel']=1.8
def unity(v):return [round(v[0],6),round(v[2],6),round(v[1],6)]
if not proof:
    for k in ['Lid','Cap']:
        groups[k].rotation_mode='XYZ'
        groups[k].rotation_euler.x=math.radians(-112)
    bpy.context.view_layer.update()
    print("BAKING CARGO",flush=True)
    assert all(name in groups for name in pivots), "Missing cargo articulation"
    device="CPU"
    try:
        prefs=bpy.context.preferences.addons['cycles'].preferences
        prefs.compute_device_type='OPTIX';prefs.refresh_devices()
        for d in prefs.devices:d.use=d.type=='OPTIX'
        if any(d.use for d in prefs.devices) and "--cpu" not in sys.argv:device="GPU"
    except Exception:pass
    # Keep the bleed under the atlas gap, including between moving parts.
    files=B.bake_atlas("Cargo",scene.collection,margin_pixels=B.ATLAS_GAP_PIXELS,device=device)
    for k in ['Lid','Cap']:groups[k].rotation_euler.x=0
    bpy.context.view_layer.update()
    tex=B.OUT/"textures"
    for field in ['texture','normal','metallicGloss']:
        source=tex/files[field]
        files[field]=source.name.replace('fulton_','hoist_',1)
        dest=output/files[field]
        if source.stat().st_size>8*1024**2:raise RuntimeError('cargo texture too large')
        shutil.copyfile(source,dest)
        for image in bpy.data.images:
            if Path(image.filepath).name==source.name:
                image.filepath=str(dest)
                image.pack()
    # One UV atlas for the entire original assembly, including the alternate insert.
    parts=[]
    for name,o in groups.items():
        geo=B.mesh_payload([o],o.matrix_world)
        for sm in geo['submeshes']:sm['material']='CargoAtlas'
        parts.append(dict(name=name,position=unity((0,0,0) if name=='Webbing' else pivots[name]),rotation=[0,0,0,1],mesh=geo))
    count=sum(len(p['mesh']['indices'])//3 for p in parts)
    anchors={f'Eye{i}':dict(position=[-.579 if i%2==0 else .579,.604,-.263 if i<2 else .263],rotation=[0,0,0,1]) for i in range(4)}
    payload=dict(root='TSC_HOIST_PROPS',schema=1,generator="build_cargo.py",
        materials={'CargoAtlas':dict(tint=[1,1,1,1],**files)},
        assets={'Cargo':dict(name='Cargo',parts=parts,anchors=anchors,triangles=count)})
    print('TSC cargo triangles',count,'vertices',sum(p['mesh']['vertexCount'] for p in parts))
    (output/'hoist_cargo.json').write_text(json.dumps(payload,separators=(',',':'))+'\n')
# Two poses of the same hardware. The exported object pivots drive both previews.
for name,obj in groups.items():
    for frame,degrees in [(1,0),(27,0 if name in ('Lid','Cap') else -151),(46,117 if name in ('Lid','Cap') else -151),(57,112 if name in ('Lid','Cap') else -151)]:
        if name in ['Body','Carrier','Spreader','Webbing']:break
        obj.rotation_mode='XYZ'
        obj.rotation_euler.x=-math.radians(degrees)
        obj.keyframe_insert('rotation_euler',frame=frame)
scene.frame_end=57
scene.frame_set(1)
scene.render.engine='CYCLES'
scene.cycles.samples=10 if proof else 32;scene.cycles.use_denoising=True
try:
    prefs=bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type='OPTIX';prefs.refresh_devices()
    for d in prefs.devices:d.use=d.type=='OPTIX'
    if any(d.use for d in prefs.devices):scene.cycles.device='GPU'
except Exception:pass
scene.render.resolution_x=1536;scene.render.resolution_y=1080;scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG'
scene.world=bpy.data.worlds.new("Soft daylight");scene.world.use_nodes=True
scene.world.node_tree.nodes.get("Background").inputs[0].default_value=(.28,.36,.46,1.)
scene.world.node_tree.nodes.get("Background").inputs[1].default_value=.49
scene.view_settings.look="AgX - Medium High Contrast"
bpy.ops.mesh.primitive_plane_add(size=450,location=(0,0,-.001))
floor=bpy.data.materials.new("Concrete");floor.use_nodes=True
g=B.Graph(floor)
fc=g.new('ShaderNodeTexCoord').outputs['Object']
pavement=g.noise(fc,2.3,9.,.67)
sand=g.noise(fc,176.,3.,.64)
colour=g.mix(g.ramp(pavement,.3,.69),B.srgb(52,54,54),B.srgb(102,100,94))
colour=g.mix(g.math('MULTIPLY',sand,.52),colour,B.srgb(34,32,29))
grit=g.noise(fc,58.,7.,.73)
dust=g.ramp(grit,.558,.639)
colour=g.mix(g.math('MULTIPLY',dust,.63),colour,B.srgb(124,115,99))
tiles=g.new('ShaderNodeTexBrick',Scale=1.)
tiles.inputs['Mortar Size'].default_value=.003
tiles.inputs['Brick Width'].default_value=1.73
tiles.inputs['Row Height'].default_value=1.42
tiles.offset=0.
coords=g.new('ShaderNodeMapping')
coords.inputs['Location'].default_value=(.53,.28,0)
coords.inputs['Rotation'].default_value=(0,0,-.26)
g.link(fc,coords.inputs[0]);g.link(coords.outputs[0],tiles.inputs[0])
joint=tiles.outputs['Fac']
colour=g.mix(joint,colour,B.srgb(23,22,21))
g.link(colour,g.nodes['Principled BSDF'].inputs['Base Color'])
g.link(g.bump(g.math('SUBTRACT',1.,joint),.8,.012,g.bump(pavement,.48,.04,g.bump(grit,.7,.018,g.bump(sand,.59,.008)))),g.nodes['Principled BSDF'].inputs['Normal'])
g.nodes['Principled BSDF'].inputs['Roughness'].default_value=.9
studio=bpy.context.object;studio.data.materials.append(floor)
def light(pos,power,color,size):
    bpy.ops.object.light_add(type='AREA',location=pos)
    o=bpy.context.object;o.data.energy=power;o.data.shape='DISK';o.data.size=size;o.data.color=color
    o.rotation_euler=(Vector((0,0,.43))-o.location).to_track_quat('-Z','Y').to_euler()
light((-2.4,-2.6,3.1),285,(1,.90,.77),1.12)
light((1.8,1.65,2.75),385,(.75,.85,1),1.53)
light((2.5,-1.7,1.25),48,(.95,.98,1),1.3)
bpy.ops.object.camera_add(location=(1.94,-3.03,1.7))
cam=bpy.context.object;scene.camera=cam
cam.data.lens=72
cam.rotation_euler=(Vector((0,0,.396))-cam.location).to_track_quat('-Z','Y').to_euler()
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        area.spaces.active.region_3d.view_perspective='CAMERA'
if proof:
    scene.render.resolution_percentage=55
    preview=preview/"work"/"cargo"
    preview.mkdir(exist_ok=True,parents=True)
scene.render.filepath=str(preview/'TSC-cargo-closed.png')
bpy.context.preferences.filepaths.save_version=0
groups['Spreader'].hide_render=True
groups['Webbing'].hide_render=True
bpy.ops.render.render(write_still=True)
if proof:sys.exit(0)
scene.frame_set(57)
cam.location=(1.82,-3.08,2.72)
cam.data.lens=55
cam.rotation_euler=(Vector((0,.045,.73))-cam.location).to_track_quat('-Z','Y').to_euler()
scene.render.filepath=str(preview/'TSC-cargo-open.png')
bpy.ops.render.render(write_still=True)

# Full rig in a third view with webbing and the current hoist hook.
scene.frame_set(1)
groups['Spreader'].hide_render=False
for i in range(4):
    side=1 if i%2 else -1
    y=-.263 if i<2 else .263
    a=Vector((side*.579,y,.604));b=Vector((side*.62,.023 if y>0 else -.023,1.554))
    strap=groups['Webbing'] if i==0 else groups['Webbing'].copy()
    if i:scene.collection.objects.link(strap)
    strap.hide_render=False;strap.location=a
    strap.rotation_mode='QUATERNION'
    strap.rotation_quaternion=(b-a).to_track_quat('Z','Y')
    strap.scale.z=(b-a).length
g=json.loads((output/'hoist_props.json').read_text())
hook=g['assets']['Hook']['parts'][0]
m=hook['mesh'];v=m['positions'];i=m['indices'];uv=m['uv']
mesh=bpy.data.meshes.new("Swivel")
mesh.from_pydata([(v[j],v[j+2],v[j+1]) for j in range(0,len(v),3)],[],[(i[j],i[j+2],i[j+1]) for j in range(0,len(i),3)])
mesh.update();layer=mesh.uv_layers.new()
for loop in mesh.loops:
    q=loop.vertex_index*2;layer.data[loop.index].uv=(uv[q],uv[q+1])
o=bpy.data.objects.new("Hook",mesh);scene.collection.objects.link(o);o.location=(0,0,2.095)
hm=bpy.data.materials.new("Swivel");hm.use_nodes=True
tex=hm.node_tree.nodes.new("ShaderNodeTexImage");tex.image=bpy.data.images.load(str(output/'hoist_hook_albedo.jpg'))
hm.node_tree.links.new(tex.outputs['Color'],hm.node_tree.nodes.get('Principled BSDF').inputs['Base Color'])
o.data.materials.append(hm)
tube((0,0,2.095),(0,0,4),.005,'Rivet')
studio.location.z=-.31
cam.location=(2.5,-5.8,3.35)
cam.data.lens=76
cam.rotation_euler=(Vector((0,0,.972))-cam.location).to_track_quat('-Z','Y').to_euler()
scene.render.resolution_x=1040;scene.render.resolution_y=1360
scene.render.filepath=str(preview/'TSC-cargo-rig.png')
bpy.ops.render.render(write_still=True)

# Keep the editable scene independent of the installed plugin.
tex.image.pack()
bpy.ops.object.select_all(action='DESELECT')
for name in ['Lid','CatchLeft','CatchRight']:groups[name].select_set(True)
bpy.context.view_layer.objects.active=groups['Lid']
scene.timeline_markers.new('Closed', frame=1)
scene.timeline_markers.new('Released', frame=27)
scene.timeline_markers.new('Open', frame=57)
bpy.ops.wm.save_as_mainfile(filepath=str(preview/'TSC-cargo.blend'))
