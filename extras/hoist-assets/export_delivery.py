"""Blender 4.5 -b <delivery.blend> -P export_delivery.py -- <PlanExport --sounds dir> <hoist_delivery.bin>
For the separate case take use -- --fulton <hoist asset directory> <fulton_dressing.bin>.

Only the animated rescue components, control motion, camera and three synthesized
sound cues ship. No scenery, operator mesh, clothing or aircraft from the preview.
"""
import bpy
import numpy as np
from mathutils import Matrix, Vector, Quaternion
from mathutils.kdtree import KDTree
from pathlib import Path
import io
import json
import math
import struct
import sys
import wave

args = sys.argv[sys.argv.index("--") + 1:]
fulton = args[0] == "--fulton"
inputs, output = map(Path, args[1:] if fulton else args)
scene = bpy.data.scenes["01   First person"]
arm = scene.objects["EFT Skeleton"]
bones = list(arm["fulton_bones"])
camera = scene.objects["FirstPerson"]
hook = None if fulton else scene.objects["02   Hook  /  throat"]
webbing = next(c for c in scene.collection.children if c.name.startswith("04   /   Waist" if fulton else "09   /"))
collections = ("02  /  Skyhook", "04   /   Waist") if fulton else ("02   /", "03   /", "09   /")
objects = sorted((o for c in scene.collection.children if c.name.startswith(collections)
                  for o in c.objects if o.type == 'MESH' and o.name != 'Winch line'), key=lambda o: o.name)
assert (scene.frame_end,scene.render.fps,len(bones)) == ((870,50,59) if fulton else (738,60,59))
assert len({o.name for o in objects}) == len(objects)
# Fulton still samples the original lower meshes from the shared file.
for obj in objects:
    if obj.name.startswith(('Seat • Loop', 'Seat • SpanLeg')):
        obj.hide_viewport = obj.hide_render = False
swap = Matrix(((1,0,0,0),(0,0,1,0),(0,1,0,0),(0,0,0,1)))
# A Blender camera looks down local -Z with +Y up. Unity looks down +Z with +Y up.
camera_axes = Matrix.Diagonal((1,1,-1,1))
data = io.BytesIO()

def ints(*v):
    data.write(struct.pack('<%di' % len(v), *v))

def floats(*v):
    assert all(math.isfinite(x) for x in v)
    data.write(struct.pack('<%df' % len(v), *v))

def text(s):
    raw = s.encode('utf-8')
    ints(len(raw))
    data.write(raw)

def vec(v):
    floats(v.x, v.z, v.y)

def quat(m):
    q = m.to_quaternion().normalized()
    floats(q.x,q.y,q.z,q.w)

def pose(m, cam=False):
    vec(m.translation)
    quat(swap @ m @ (camera_axes if cam else swap))

asset_root = inputs if fulton else output.parent
assets = json.loads((asset_root/'hoist_props_v2.json').read_text(encoding='utf-8-sig'))['assets']

def fit_indices(obj, vertices):
    # Blender splits corners at UV/normal seams. Resolve them once at export, in the
    # shoulder pivot frame, so the client can follow the reshaped meshes on the rider.
    asset, _, name = obj.name.removeprefix("Harness_").partition(' • ')
    if asset not in ('Harness', 'Seat'):
        return []
    part = next(p for p in assets[asset]['parts'] if p['name'] == name)
    pivot = Vector((0,-.228,0)) if asset == 'Harness' else Vector((-.0021,-.6168,.0727))
    pos = Vector(part['position']) + pivot
    x,y,z,w = part['rotation']
    rot = Quaternion((w,x,y,z))
    points = part['mesh']['positions']
    tree = KDTree(part['mesh']['vertexCount'])
    for j in range(0, len(points), 3):
        tree.insert(rot @ Vector(points[j:j+3]) + pos, j//3)
    tree.balance()
    result = []
    for i, _, _ in vertices:
        v = obj.data.vertices[i].co
        _, index, distance = tree.find(Vector((v.x,v.z,v.y)))
        assert distance < .00005, (obj.name, i, distance)
        result.append(index)
    return result

# The leg tapes are sculpted as a series of poses in Blender. Fit a small
# basis to the evaluated motion instead of evaluating hundreds of mostly
# zero morph channels on every vertex in Unity.
def compressed_shapes(obj, keys):
    weights = np.zeros((scene.frame_end, len(keys)), dtype=np.float64)
    a = obj.data.shape_keys.animation_data
    curves = a.action.layers[0].strips[0].channelbag(a.action_slot).fcurves
    for i, key in enumerate(keys):
        curve = curves.find(key.path_from_id('value'))
        if curve is None:
            weights[:, i] = key.value
        else:
            weights[:, i] = [curve.evaluate(f) for f in range(1, scene.frame_end + 1)]
    active = np.flatnonzero(np.any(weights, axis=0))
    offsets = np.empty((len(active), len(obj.data.vertices)*3), dtype='f')
    base = np.empty(offsets.shape[1], dtype='f')
    obj.data.vertices.foreach_get('co', base)
    for j, i in enumerate(active):
        keys[i].data.foreach_get('co', offsets[j])
    motion = weights[:, active] @ (offsets - base)
    # Keep the largest point error below half a millimetre, including the pulls.
    assert np.isfinite(motion).all(), obj.name
    residual = motion.copy()
    basis, channels = [], []
    # Add the worst remaining pose to the basis. Each projection removes
    # that direction from every sample, including the original rest pose.
    for _ in range(64):
        pivot = np.argmax(np.sum(residual*residual, axis=1))
        size = np.linalg.norm(residual[pivot])
        if size < 1e-9:
            return None, None
        axis = residual[pivot] / size
        w = residual @ axis
        peak = np.max(np.abs(w))
        if peak < 1e-9:
            break
        basis.append((axis*peak).reshape(-1,3))
        channels.append(w/peak)
        residual -= w[:,None]*axis
        error = np.linalg.norm(residual.reshape(-1,3), axis=1).max()
        if error < .00045:
            break
    assert error < .00045, (obj.name, error)
    print('Fitted', obj.name, len(basis), 'channels, max mm', round(error*1000,3))
    return np.array(basis), np.column_stack(channels)

data.write(b'TSCFUL01' if fulton else b'TSCDON03')
ints(scene.frame_end)
ints(len(objects))
for n in bones:
    text(n)
scene.frame_set(1)
shapes = []
for obj in objects:
    m = obj.data
    keys = list(m.shape_keys.key_blocks)[1:] if m.shape_keys else []
    deltas, curves = compressed_shapes(obj, keys) if len(keys) > 10 else (None, None)
    shapes.append((keys, curves))
    mat = m.materials[0]
    text(('Fitting • ' if obj.name in webbing.objects else '') + obj.name.removeprefix('Harness_'))
    atlas = mat.name.split('.')[0]
    atlas = {'Rescue Harness':'HarnessAtlas', 'Rescue Seat':'SeatAtlas'}.get(atlas, atlas)
    text(atlas if atlas in ('SeatAtlas','HarnessAtlas','HookAtlas') else 'solid')
    floats(*mat.diffuse_color[:3])
    m.calc_loop_triangles()
    vertices, indices = {}, []
    uv = m.uv_layers.active
    normals = m.corner_normals
    for t in m.loop_triangles:
        # Reflection swaps winding, as in the hoist payload exporter.
        for l in reversed(t.loops):
            v = (m.loops[l].vertex_index, tuple(normals[l].vector), tuple(uv.data[l].uv) if uv else (0.,0.))
            indices.append(vertices.setdefault(v, len(vertices)))
    ints(len(vertices),len(indices),len(keys) if deltas is None else len(deltas))
    for i, normal, texcoord in vertices:
        vec(m.vertices[i].co)
        vec(Vector(normal))
        floats(*texcoord)
    ints(*indices)
    fitted = fit_indices(obj, vertices)
    ints(len(fitted), *fitted)
    if deltas is not None:
        data.write(deltas[:,[v[0] for v in vertices],:][:,:,[0,2,1]].astype('<f4').tobytes())
    else:
        for key in keys:
            for i, _, _ in vertices:
                vec(key.data[i].co - m.vertices[i].co)
    print(obj.name,mat.name,len(vertices),len(keys))

for frame in range(1,scene.frame_end+1):
    scene.frame_set(frame)
    dependency = bpy.context.evaluated_depsgraph_get()
    a = arm.evaluated_get(dependency)
    worlds = [a.matrix_world @ a.pose.bones[n].matrix for n in bones]
    vec(worlds[0].translation)
    for i, world in enumerate(worlds):
        parent = arm.data.bones[bones[i]].parent
        local = worlds[bones.index(parent.name)].inverted() @ world if parent else world
        quat(swap @ local @ swap)
    pose(camera.matrix_world, True)
    if fulton:
        # Local X rotations in Unity radians for the existing live case.
        floats(*(-scene.objects["Case_"+n].matrix_local.to_euler().x
                 for n in ("CatchLeft","CatchRight","Lid")))
    else:
        vec(hook.matrix_world @ Vector((0,0,.225)))
    for o, (keys, curves) in zip(objects,shapes):
        pose(o.matrix_world)
        vec(o.matrix_world.to_scale())
        ints(0 if o.hide_render else 1)
        values = curves[frame-1] if curves is not None else [k.value for k in keys]
        assert all(-1.00001 <= x <= 1.00001 for x in values), (frame, o.name, values)
        floats(*(max(-1.,min(1.,x)) for x in values))

for cue in ([] if fulton else ['rustle','buckle','cinch']):
    with wave.open(str(inputs/('fulton_'+cue+'.wav'))) as w:
        assert (w.getnchannels(),w.getframerate(),w.getsampwidth()) == (1,48000,2)
        ints(w.getnframes())
        data.write(w.readframes(w.getnframes()))
output.write_bytes(data.getvalue())
print(output, len(data.getvalue()), 'bytes')
