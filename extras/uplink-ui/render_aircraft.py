# From the TSC root run Blender headless with TSC-Thunderbolt.blend and this script.
# Uses the same KOG_THORNS model as tsc_flight.bytes. See tsc_flight.txt.
import bpy, math
from pathlib import Path
from mathutils import Vector
import numpy as np
s=bpy.context.scene
s.use_nodes=False
cam=s.camera
cam.animation_data_clear()
cam.data.type='ORTHO'
cam.data.dof.use_dof=False
cam.data.sensor_fit='HORIZONTAL'
s.render.resolution_x=1792
s.render.resolution_y=560
s.render.resolution_percentage=100
s.render.film_transparent=True
s.render.image_settings.file_format='PNG'
s.render.image_settings.color_mode='RGBA'
s.render.image_settings.color_depth='8'
s.cycles.samples=36
s.cycles.use_denoising=True
s.cycles.max_bounces=4
s.render.use_motion_blur=False
s.view_settings.exposure=-.19
s.view_settings.look="AgX - Medium High Contrast"
def area(name,loc,power,size,tint):
    l=bpy.data.lights.new(name,'AREA')
    l.energy=power; l.shape='DISK';l.size=size;l.color=tint
    o=bpy.data.objects.new(name,l)
    s.collection.objects.link(o)
    o.location=loc
    o.rotation_euler=(-o.location).to_track_quat('-Z','Y').to_euler()
area('Softbox',(-12,7,7),2100,12,(.91,.955,1))
area('Edge',(2,-7,9),3400,7,(.83,.9,1))
area('Bounce',(-6,5,-5),470,8,(.8,.88,1))
cam.location=Vector((-32,17,6.0))
cam.rotation_euler=(-cam.location).to_track_quat('-Z','Y').to_euler()
bpy.context.view_layer.update()
pts=[]
for o in s.objects:
    if o.type!='MESH' or o.hide_render:continue
    v=np.empty(len(o.data.vertices)*3,dtype=np.float32)
    o.data.vertices.foreach_get("co",v)
    m=np.array(cam.matrix_world.inverted()@o.matrix_world)
    pts.append(v.reshape(-1,3)@m[:3,:3].T+m[:3,3])
p=np.vstack(pts)
lo=p.min(axis=0);hi=p.max(axis=0);mid=(hi+lo)*.5
cam.location+=cam.matrix_world.to_3x3()@Vector((mid[0],mid[1],0))
cam.data.ortho_scale=max((hi[0]-lo[0])/.935,(hi[1]-lo[1])/.89*s.render.resolution_x/s.render.resolution_y)
print("Bounds",lo,hi,cam.data.ortho_scale)
output = Path.cwd() / 'art-inputs/UplinkUI/flight.png'
output.parent.mkdir(parents=True, exist_ok=True)
s.render.filepath = str(output)
bpy.ops.render.render(write_still=True)
