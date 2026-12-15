"""Repack the legacy Neptune paint surfaces for a unique bake. Run in background Blender, supply fulton_props.json and output NPZ."""
import bpy, numpy as np, sys,json
from pathlib import Path
infile,out=sys.argv[sys.argv.index('--')+1:]
a=json.loads(Path(infile).read_bytes())['assets']['Neptune']
bpy.ops.wm.read_factory_settings(use_empty=True)
s=bpy.context.scene
shapes=[];uids=[];faces=[];positions=[];centres=[]
for k,part in enumerate(a['parts']):
 m=part['mesh']; v=np.array(m['positions']).reshape(-1,3)[:,[0,2,1]]+np.array(part['position'])[[0,2,1]]
 I=np.array(m['indices'][:m['submeshes'][0]['count']]).reshape(-1,3)[:,[0,2,1]]
 positions.extend(v[I]);uids.extend([k]*len(I))
v=np.array(positions)
unique,inv=np.unique(np.round(v.reshape(-1,3),6),axis=0,return_inverse=True)
q=inv.reshape(-1,3)
mesh=bpy.data.meshes.new('Neptune');mesh.from_pydata(unique.tolist(),[],q.tolist());mesh.uv_layers.new()
obj=bpy.data.objects.new('Body',mesh);s.collection.objects.link(obj);obj.select_set(True);bpy.context.view_layer.objects.active=obj
bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=1.09,island_margin=0.0014,margin_method='ADD',scale_to_bounds=True)
bpy.ops.object.mode_set(mode='OBJECT')
UV=np.empty((len(mesh.loops),2),np.float32)
mesh.uv_layers.active.data.foreach_get('uv',UV.ravel())
assert len(mesh.polygons)==len(q)
print('bounds',UV.min(0),UV.max(0))
np.savez(out,uv=UV.reshape(-1,3,2),pos=v,uids=uids)
