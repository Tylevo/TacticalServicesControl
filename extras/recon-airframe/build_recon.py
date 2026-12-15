"""Blender 4.5, no external art. Use blender -b -P build_recon.py [-- output.blend]."""
import struct
import sys
from math import sin, cos, tau, pi
from pathlib import Path

import bpy
import bmesh
from mathutils import Vector, Matrix

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
model = bpy.data.collections.new("TSC Recon")
scene.collection.children.link(model)
colors = [
    ("Cloud grey", (0.35,0.41,0.44), .43, .32),
    ("Dark slate", (.053,.073,.087), .40, .38),
    ("Graphite", (.009,.014,.019), .34, .14),
    ("Yellow ochre", (.98,.425,.027), .36, .28),
    ("Blue glass", (.009,.09,.155), .095, .62),
    ("Titanium", (.29,.30,.31), .24, .85),
    ("Mist", (.67,.69,.65), .55, .14),
]
mats=[]
for name,col,rough,metal in colors:
    m=bpy.data.materials.new(name)
    m.use_nodes=True
    bs=m.node_tree.nodes['Principled BSDF']
    bs.inputs['Base Color'].default_value=(*col,1)
    bs.inputs['Roughness'].default_value=rough
    bs.inputs['Metallic'].default_value=metal
    mats.append(m)
prop=bpy.data.objects.new('Pusher',None)
model.objects.link(prop)
prop.location=(0,2.02,.08)

def attach(obj,mat,smooth=True,parent=None):
    obj.data.materials.append(mats[mat])
    if parent:obj.parent=parent
    for f in obj.data.polygons:f.use_smooth=smooth
    return obj

def loft(name,rings,mat,smooth=True,parent=None):
    n=len(rings[0])
    t=n*(len(rings)-1)
    faces=[(j+i,j+(i+1)%n,j+(i+1)%n+n,j+i+n) for j in range(0,t,n) for i in range(n)]
    faces.extend([tuple(reversed(range(n))),tuple(t+i for i in range(n))])
    me=bpy.data.meshes.new(name)
    me.from_pydata(sum(rings,[]),[],faces)
    b=bmesh.new()
    b.from_mesh(me)
    bmesh.ops.recalc_face_normals(b,faces=list(b.faces))
    b.to_mesh(me)
    b.free()
    me.update()
    obj=bpy.data.objects.new(name,me)
    model.objects.link(obj)
    return attach(obj,mat,smooth,parent)

def shell(name,rings,mat,x=0,n=24):
    return loft(name,[[(x+u*cos(tau*i/n),y,z+v*sin(tau*i/n)) for i in range(n)]
        for y,z,u,v in rings],mat)

def ell(name,center,radii,mat):
    x,y,z=center
    a,b,c=radii
    return shell(name,[(y+b*sin(t),z,a*cos(t),c*cos(t)) for t in
        [-1.55+3.10*i/14 for i in range(15)]],mat,x)

def foil(name,stations,mat,vertical=False):
    def ring(x,y,z,chord,thickness):
        result=[]
        for i in range(18):
            u=tau*i/18
            d=.5*(1-cos(u))
            h=thickness*.5*sin(u)*(1.22-.69*d)
            result.append((x+h,y+chord*d,z) if vertical else (x,y+chord*d,z+h))
        return result
    return loft(name,[ring(*p) for p in stations],mat)

# Smooth pod with a dark chin and segmented back.
shell('Fuselage', [(-4.5,-.09,.029,.045),(-4.47,-.09,.192,.22),(-4.35,-.04,.40,.43),
    (-4.08,0,.57,.60),(-3.65,.058,.674,.70),(-3.2,.042,.72,.72),(-2.55,0,.696,.674),
    (-1.67,-.033,.647,.61),(-.4,-.043,.6,.544),(.69,-.02,.557,.50),
    (1.11,.011,.494,.43),(1.47,.07,.383,.34),(1.76,.08,.268,.255)],0,n=36)
shell('Belly', [(-4.14,-.20,.31,.25),(-3.8,-.3,.55,.373),(-3.12,-.37,.604,.38),
    (-1.5,-.36,.52,.30),(.33,-.33,.39,.176),(1.14,-.16,.324,.198)],1)
shell('Radome', [(-2.55,.50,.242,.07),(-2.34,.55,.39,.16),(-2,.59,.413,.203),
    (-1.64,.59,.39,.17),(-.84,.47,.34,.120),(.32,.40,.20,.062)],0)
ell('Camera gimbal',(0,-3.57,-.726),(.44,.41,.435),1)
shell('Lens ring',[(-4,-.84,.235,.222),(-3.81,-.827,.284,.259)],5)
ell('Optic',(0,-3.98,-.842),(.196,.074,.175),4)
shell('Motor',[(1.61,.08,.31,.30),(1.79,.08,.295,.277),(1.93,.08,.189,.181)],2)
shell('Pusher cone',[(1.87,.08,.126,.126),(2.05,.08,.173,.173),(2.33,.08,.065,.065)],5)
for j in range(3):
    rot=Matrix.Rotation(j*tau/3,3,'Y')
    def blade(r,w,skew):
        return [rot@Vector((skew+w*cos(a),w*.30*cos(a)+.022*sin(a),r)) for a in [tau*i/10 for i in range(10)]]
    loft('Carbon blade',[blade(.092,.058,0),blade(.46,.104,.052),blade(1.14,.061,-.015)],2,parent=prop)
    loft('Propeller tip',[blade(1.14,.061,-.015),blade(1.215,.048,-.037)],3,parent=prop)

for s in [-1,1]:
    def panel(tag,a,b,col):
        foil(tag,[(s*x,y,z,c,h) for x,y,z,c,h in [a,b]],col)
    def wing(x):
        return (x,-1.15+.157*x,.075+.046*x,2.22-.176*x,.301-.023*x)
    for i,j,c in [(.22,2,0),(2,2.021,1),(2.021,6.68,0),(6.68,6.77,1),(6.77,6.94,0),
                  (6.94,7.32,3),(7.32,7.37,0),(7.37,8.81,1)]:
        panel('Wing',wing(i),wing(j),c)
    panel('Winglet',wing(8.81),(9.25,.72,1.076,.34,.043),1)
    panel('Winglet cap',(9.25,.72,1.076,.34,.043),(9.30,.786,1.153,.303,.041),3)
    panel('Flap',(2.28,1.016,.17,.16,.058),(6.53,.936,.36,.128,.043),1)
    x=2.03*s
    shell('Boom',[(-1.34,.073,.027,.037),(-1.15,.082,.147,.173),(-.654,.077,.225,.239),
        (.85,.08,.23,.224),(1.55,.075,.18,.17),(4.88,.258,.112,.123),(5.68,.30,.062,.068)],1,x,16)
    shell('Cuff',[(-.91,.08,.209,.216),(-.69,.078,.229,.236)],3,x,16)
    foil('Twin fin',[(x,3.68,.23,1.95,.20),(x+s*.12,4.18,.86,1.42,.135),(x+s*.26,4.72,1.675,.94,.082)],1,True)
    foil('Fin stripe',[(x+s*.26,4.72,1.675,.94,.082),(x+s*.293,4.81,1.863,.86,.070)],3,True)
    foil('Cap',[(x+s*.293,4.81,1.863,.86,.07),(x+s*.32,4.898,1.978,.772,.063)],1,True)
    panel('Stabiliser',(0,4.59,.39,1.06,.142),(2.21,4.71,.411,.94,.153),0)
    ell('Air inlet',(s*.52,.48,.072),(.127,.619,.161),1)
    for j in range(6):
        ell('Grille',(s*(.633-.009*j),.52+.102*j,.071),(.019,.025,.108),2)
    ell('Serial plate',(s*.681,-2.58,-.15),(.014,.471,.13),1)
    for j in range(3):
        ell('Rank',(s*.696,-2.82+.118*j,-.15),(.014,.041,.103),3)
    ell('Camera pivot',(s*.415,-3.57,-.74),(.045,.142,.14),5)
bpy.context.view_layer.update()

# Blender points down -Y. Unity expects +Z forward and +Y up.
# Reflect X and reverse winding to preserve the outside of the shell.
def convert(v):
    return (-v.x,v.z,-v.y)
def pack_part(out,rotating):
    vertices={}
    indices=[[] for _ in colors]
    for obj in model.objects:
        if obj.type!='MESH' or (obj.parent==prop)!=rotating:continue
        me=obj.data
        me.calc_loop_triangles()
        group=indices[mats.index(me.materials[0])]
        for tri in me.loop_triangles:
            for li in reversed(tri.loops):
                co=me.vertices[me.loops[li].vertex_index].co
                norm=me.corner_normals[li].vector
                record=struct.pack('<6f',*convert(co),*convert(norm))
                group.append(vertices.setdefault(record,len(vertices)))
    assert 0<len(vertices)<65535
    out.write(struct.pack('<i',len(vertices)))
    out.writelines(vertices)
    for group in indices:
        out.write(struct.pack('<i',len(group)))
        out.write(struct.pack('<%dH'%len(group),*group))
    print('Recon model',len(vertices),'vertices',sum(map(len,indices))//3,'triangles')

target=Path(__file__).resolve().parents[2]/'art-inputs/Recon'
target.mkdir(parents=True,exist_ok=True)
with (target/'recon.bin').open('wb') as out:
    out.write(b'RSC1')
    out.write(struct.pack('<i3f',len(colors),*convert(prop.location)))
    for _,col,rough,metal in colors:
        out.write(struct.pack('<5f',*col,rough,metal))
    pack_part(out,False)
    pack_part(out,True)
if '--' in sys.argv:
    bpy.ops.wm.save_as_mainfile(filepath=str(Path(sys.argv[sys.argv.index('--')+1]).resolve()),compress=True)
