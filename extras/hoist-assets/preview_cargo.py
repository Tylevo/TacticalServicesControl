"""Play the cargo touchdown and retrieval close up. Run after build_cargo.py.
blender -b TSC-cargo.blend -P preview_cargo.py -- <preview-dir> [--check]
"""
import bpy, math, sys
from mathutils import Vector
from pathlib import Path

out=Path(sys.argv[sys.argv.index('--')+1])
s=bpy.context.scene
cam=s.camera
s.render.engine='CYCLES'
s.cycles.samples=12
s.cycles.use_denoising=True
s.cycles.use_adaptive_sampling=True
s.render.use_persistent_data=True
s.render.resolution_x=1184
s.render.resolution_y=808
s.render.resolution_percentage=100
s.render.image_settings.file_format='PNG'
s.render.image_settings.color_mode='RGB'
s.render.image_settings.compression=15
s.render.fps=24
s.frame_start=1
s.frame_end=128
try:
    prefs=bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type='OPTIX'
    prefs.refresh_devices()
    for d in prefs.devices:d.use=d.type=='OPTIX'
    if any(d.use for d in prefs.devices):
        s.cycles.device='GPU'
        s.cycles.denoiser='OPTIX'
    else:s.cycles.device='CPU'
except Exception:s.cycles.device='CPU'
print('Camera render device',s.cycles.device,flush=True)

parts=s.objects
floor=next(o for o in parts if o.type=='MESH' and o.active_material and o.active_material.name=='Concrete')
floor.location.z=-.001
s.frame_set(1)
for name in ('Lid','Cap','CatchLeft','CatchRight'):parts[name].animation_data_clear()
load=bpy.data.objects.new('Suspended load',None)
s.collection.objects.link(load)
for o in parts:
    if o.type=='MESH' and o!=floor:o.parent=load
beam=parts['Spreader']
hook=parts['Hook']
cable=next(o for o in parts if o.type=='MESH' and o!=floor and o.location.z>2.5)
top=[(o,o.location.z) for o in [beam,hook,cable]]
slings=[o for o in parts if o.type=='MESH' and o.name.startswith('Webbing')]
assert len(slings)==4
for obj in slings:
    side=1 if obj.location.x>0 else -1
    front=1 if obj.location.y>0 else -1
    obj.data=obj.data.copy()
    obj.rotation_quaternion=(1,0,0,0)
    obj.scale=(1,1,1)
    obj.shape_key_add(name='Basis')
    for key,drop,curve in [('Taut',0,0),('Slack',.07,1),('Bend',0,1)]:
        shape=obj.shape_key_add(name=key)
        span=Vector((.041*side,-.24*front,.95-drop))
        sag=Vector((.151*side,.04*front,-.036))*curve
        for v in obj.data.vertices:
            x,y,t=v.co
            up=(span+4*(1-2*t)*sag).normalized()
            width=up.cross(Vector((1,0,0))).normalized()
            shape.data[v.index].co=span*t+4*t*(1-t)*sag+width*y+width.cross(up)*x
    keys=obj.data.shape_keys.key_blocks
    keys['Slack'].relative_key=keys['Taut']
    keys['Bend'].relative_key=keys['Taut']
    keys['Taut'].value=1

def ramp(t,l,r):
    a=max(0,min(1,(t-l)/(r-l)))
    return a*a*(3-2*a)

s.timeline_markers.clear()
for label,frame in [('Touchdown',24),('Open',56),('Closing',73),('Liftoff',106)]:
    s.timeline_markers.new(label,frame=frame)
for f in range(1,s.frame_end+1):
    t=(f-1)/24
    approach=max(0,(23-(f-1))/23)
    departure=max(0,(f-106)/22)
    opened=max(0,min(1,(f-24)/32.4,(106-f)/32.4))
    slack=ramp(opened,0,.25)
    load.location=(.057*approach*math.sin(t*4)-.033*departure,.03*approach,.56*approach**1.6+.58*departure**1.7)
    load.rotation_euler=(.025*approach,-.051*approach*math.sin(t*4),-.052*approach+.04*departure)
    load.keyframe_insert('location',frame=f)
    load.keyframe_insert('rotation_euler',frame=f)
    for o,z in top:
        o.location.z=z-.07*slack
        o.keyframe_insert('location',frame=f)
    for o in slings:
        keys=o.data.shape_keys.key_blocks
        for k,value in [('Slack',slack),('Bend',math.sqrt(slack)-slack)]:
            keys[k].value=value
            keys[k].keyframe_insert('value',frame=f)
    lid=117*ramp(opened,.32,.81)-8*ramp(opened,.81,.91)+3*ramp(opened,.91,1.)
    for name,angle in [('Lid',-lid),('Cap',-lid),('CatchLeft',151*ramp(opened,.08,.23)),('CatchRight',151*ramp(opened,.13,.28))]:
        obj=parts[name]
        obj.rotation_euler.x=math.radians(angle)
        obj.keyframe_insert('rotation_euler',frame=f)
    pull=ramp(f,18,50)*(1-ramp(f,82,113))
    theta=.26+.67*ramp(f,-20,160)
    radius=3.49+1.44*pull
    cam.location=(radius*math.sin(theta),-radius*math.cos(theta),1.58+1.14*pull+.28*departure)
    target=Vector((0,.036*pull,.38+.394*pull+.48*approach**1.6+.49*departure**1.7))
    cam.rotation_euler=(target-cam.location).to_track_quat('-Z','Y').to_euler()
    cam.keyframe_insert('location',frame=f)
    cam.keyframe_insert('rotation_euler',frame=f)
cam.data.lens=61
s.frame_set(26)
print('Packed textures:', [(i.name,bool(i.packed_file)) for i in bpy.data.images if i.source=='FILE'],flush=True)
s.render.filepath=str(out/'frames'/'cargo-')
if '--check' in sys.argv:
    for f in [17,31,46,65,109]:
        s.frame_set(f)
        s.render.filepath=str(out/f'proof-{f}.png')
        bpy.ops.render.render(write_still=True)
else:
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(out/'TSC-cargo-motion.blend'))
    bpy.ops.render.render(animation=True)
