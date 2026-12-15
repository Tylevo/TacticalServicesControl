"""Export the four-person Fulton case from the packed canvas design and first frame of the in-game fitting take.

Run Blender 4.5 in background mode with the mixed kit open and pass the destination directory after --.
Writes the runtime JSON and the same three CaseAtlas textures used by TSC. The source blend is never saved.
"""
import json
import math
import struct
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector, Quaternion

root = Path(__file__).resolve().parents[2]
game = root / 'project/Tylevo.TacticalServicesControl.Fulton/CopyToOutput/assets/content/fulton'
work = Path(sys.argv[sys.argv.index('--') + 1]).resolve()
work.mkdir(exist_ok=True, parents=True)
sys.path.insert(0, str(root / 'extras/fulton-assets'))
from build_fulton_assets import pixels, write_image, downsample

s = bpy.context.scene
s.frame_set(1)


def rest_pose(f):
    """Read the packed pose from the same TSCFUL01 clip as HoistDeliveryClip."""
    def read(n=1, ch='i'):
        return struct.unpack('<%d%s' % (n, ch), f.read(4 * n))

    def txt():
        return f.read(read()[0]).decode('utf8')

    assert f.read(8) == b'TSCFUL01'
    frames, count = read(2)
    assert frames > 0
    skeleton = root / 'project/SamSWAT.FireSupport/Unity/Fulton/FultonSkeleton.cs'
    nb = skeleton.read_text(encoding='utf8').count('new("Base Human')
    for _ in range(nb):
        txt()
    meshes = []
    for _ in range(count):
        name, material = txt(), txt()
        read(3, 'f')  # tint
        nv, nidx, nk = read(3)
        vertices = np.frombuffer(f.read(32 * nv), '<f4').reshape((-1, 8))
        indices = np.frombuffer(f.read(4 * nidx), '<i4').reshape((-1, 3))
        f.seek(4 * read()[0], 1)
        deltas = np.frombuffer(f.read(12 * nv * nk), '<f4').reshape((nk, nv, 3))
        meshes.append((name, material, vertices, indices, deltas))

    read(13 + 4 * nb, 'f')  # player, camera, case angles and bone rotations
    # Invert the turn to the right-hand bay and the half-metre reach (FultonCaseMotion).
    angle = math.radians(72)
    si, co = math.sin(angle), math.cos(angle)
    to_bay = np.array([[co, 0, si], [0, 1, 0], [-si, 0, co]])
    for name, material, vertices, indices, deltas in meshes:
        trs = read(10, 'f')
        visible = read()[0]
        weights = read(len(deltas), 'f')
        if not visible:
            continue
        transform = np.array(Matrix.LocRotScale(
            Vector(trs[:3]), Quaternion((trs[6], *trs[3:6])), Vector(trs[7:10])))
        deformed = vertices[:, :3] + np.einsum('i,ijk->jk', np.array(weights), deltas)
        coords = deformed @ transform[:3, :3].T + transform[:3, 3]
        yield name, material, coords @ to_bay - [0, 0, .5], indices, vertices


# Quadrants preserve the chest and seat UVs at their authored resolution. The lower
# left uses the same operator textile as the Blender source. Small trims get their own swatches.
swatches = [
    ('tape', '423f31', .04, .27), ('binding', '59553f', 0, .26), ('rubber', '20211c', .02, .29),
    ('thread', '987f59', 0, .29), ('steel', '817b6c', .72, .58), ('black', '111311', .02, .23),
    ('ink', '21221e', 0, .17), ('card', 'b6aa89', 0, .22), ('red', '9f3b24', 0, .21),
    ('pad', '383a32', 0, .12), ('brass', '857353', .62, .49), ('trim', '605a45', .03, .38),
    ('strap', '534f3d', 0, .23), ('print', 'd2c5a9', 0, .24), ('olive', '454630', 0, .28), ('tag', 'c45732', 0, .29)]


def img(name):
    im = next(i for i in bpy.data.images if i.name.startswith(name))
    return pixels(im)


def albedo(name):
    # Blender exposes byte-backed sRGB pixels in encoded space. write_image
    # expects linear input and encodes it once when writing the finished atlas.
    a = img(name)[:, :, :3]
    return np.where(a <= .04045, a / 12.92, ((a + .055) / 1.055)**2.4)


def atlas():
    base = np.ones((2048, 2048, 4), np.float32)
    normal = np.ones_like(base)
    mask = np.zeros_like(base)
    for x, what in [(0, 'harness'), (1024, 'seat')]:
        name = 'hoist_' + what + '_v2_'
        base[1024:, x:x + 1024, :3] = albedo(name + 'albedo')
        normal[1024:, x:x + 1024, :3] = img(name + 'normal')[:, :, :3]
        mask[1024:, x:x + 1024] = img(name + 'mask').repeat(2, axis=0).repeat(2, axis=1)
    cloth = albedo('rig_mmac_d_')
    base[:1024, :1024, :3] = cloth[:, :, :3] * [.84, .87, .715]
    normal[:1024, :1024, :3] = img('rig_mmac_n_')[:, :, :3]
    mask[:1024, :1024, 3] = np.clip(.14 + .32 * img('rig_mmac_g_')[:, :, 0], .1, .43)
    # Coloured webbing, painted hardware and paper share the bag's microtexture.
    grain = downsample(cloth, 4)[:, :, :3].mean(axis=2)
    for i, (key, col, m, g) in enumerate(swatches):
        x = 1024 + 256 * (i % 4)
        y = 256 * (i // 4)
        box = np.s_[y:y + 256, x:x + 256]
        rgb = (np.array(list(bytes.fromhex(col))) / 255.)**2.2
        base[box][:, :, :3] = rgb * (.82 + np.clip(grain * 4.2, 0, .43))[:, :, None]
        mask[box][:, :, 0] = m
        mask[box][:, :, 3] = g
        normal[box][:, :, :3] = [.5, .5, 1.]
    base[:, :, 3] = normal[:, :, 3] = 1.
    write_image('HR04 diffuse', base, work / 'fulton_case_albedo.jpg', 'JPEG', True, quality=96)
    write_image('HR04 tangent', normal, work / 'fulton_case_normal.png', 'PNG', False, alpha=False)
    write_image('HR04 finish', downsample(mask, 2), work / 'fulton_case_mask.png', 'PNG', False)


def tile(name, ma):
    if name.startswith('Web pull'):
        return 15
    if 'Weathered' in ma or 'MMAC' in ma and 'canvas' in ma:
        return None
    if 'ink' in ma.lower():
        return 6
    if 'card' in ma.lower():
        return 7
    if 'Oxide' in ma:
        return 8
    if 'EFT trim' in ma:
        return 4 if 'phosphate' in ma else 2
    if 'Brushed' in ma or 'zinc' in ma:
        return 4
    if 'thread' in ma or 'stitch' in ma:
        return 3
    if 'Retainer' in ma:
        return 2
    if 'padding' in ma:
        return 9
    if 'cord' in ma:
        return 1
    if 'keeper' in name.lower():
        return 11
    if 'tape' in ma:
        return 0
    return 12


def mapp(i, uv):
    u, v = uv
    if i is None:
        return (.5 * u, .5 * v)
    if i < 0:
        return (.5 * u + (.5 if i == -2 else 0), .5 + .5 * v)
    return (.5 + .125 * (i % 4 + .08 + .84 * u), .125 * (i // 4 + .08 + .84 * v))


half = .314
pivot = (0., half, .28)
positions = {'Body': (0., 0., 0.), 'Lid': pivot, 'CatchLeft': (-.026, half, -.266),
             'CatchRight': (.026, half, -.266), 'Folded': (0., 0., 0.)}
batches = {key: [] for key in positions}


def tuck(x, z):
    # Round the two outer corners away from the launch tube's projecting clips.
    # Leave the divider, bay floor and hinge where they were authored.
    edge = min(1, max(0, (abs(x) - .385) / .19))
    front = min(1, max(0, (-z - .08) / .16))
    depth = .044 * edge * front
    # The loose seat loop brushes the rear liner on frames 136-139.
    # Give that padded wall 4 mm of relief, tapering out before the spine.
    relief = .004 * max(0, 1 - abs(z - .2) / .064)
    return math.copysign(abs(x) - depth, x), z + .56 * depth + relief


def collect(part, ob, i, ratio=1, transform=None):
    # Apply the studio modifiers once. Decimation works on a temporary mesh, preserving
    # material seams and loop UVs. Clip data is already posed in local metres.
    dg = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(dg)
    me = bpy.data.meshes.new_from_object(ev, depsgraph=dg)
    me.transform(transform if transform is not None else ob.matrix_world)
    if ratio < 1 and len(me.polygons) > 35:
        temp = bpy.data.objects.new('Decimate', me)
        s.collection.objects.link(temp)
        m = temp.modifiers.new('Game silhouette', 'DECIMATE')
        m.ratio = ratio
        m.use_collapse_triangulate = True
        deps = bpy.context.evaluated_depsgraph_get()
        me = bpy.data.meshes.new_from_object(temp.evaluated_get(deps), depsgraph=deps)
        bpy.data.objects.remove(temp, do_unlink=True)
    me.calc_loop_triangles()
    u = me.uv_layers.get('EFT trim') or me.uv_layers.active
    tex = u.data if u else None
    normals = me.corner_normals
    pts = me.vertices
    anchor = Vector(positions[part])
    for tr in me.loop_triangles:
        corners = []
        for li in tr.loops:
            pt = pts[me.loops[li].vertex_index].co
            no = normals[li].vector
            if i is not None and i < 0:
                q = pt.copy()
                n = no.copy()
            else:
                q = Vector((pt.x, pt.z * half / .264, pt.y + .28))
                n = Vector((no.x, no.z * .264 / half, no.y)).normalized()
            if part in ('Body', 'Lid'):
                # Transport normals through the local change of basis at the tuck.
                a, b = tuck(q.x, q.z)
                dx, dz = tuck(q.x + .0001, q.z)
                ex, ez = tuck(q.x, q.z + .0001)
                basis = Matrix((((dx - a) * 1e4, 0, (ex - a) * 1e4),
                               (0, 1, 0), ((dz - b) * 1e4, 0, (ez - b) * 1e4)))
                n = (basis.inverted().transposed() @ n).normalized()
                q.x, q.z = a, b
            q -= anchor
            if part in ('CatchLeft', 'CatchRight'):
                # Stand the web pulls up so they can be released by the recorded hands.
                q.x, q.y = -q.x, -q.y
                n.x, n.y = -n.x, -n.y
            uv = mapp(i, tex[li].uv if tex else (.5, .5))
            corners.append((q, n, uv))
        a, b, c = corners
        cross = (b[0] - a[0]).cross(c[0] - a[0])
        if cross.length_squared < 1e-17:
            continue
        if cross.dot(a[1] + b[1] + c[1]) < 0:
            b, c = c, b
        batches[part].append((a, b, c))


def shell():
    for co in list(s.collection.children):
        if not co.name[:2] in ['01', '02', '03', '04', '05', '06', '07', '08'] or co.name.startswith('04a'):
            continue
        for ob in list(co.objects):
            if ob.type not in ['MESH', 'CURVE']:
                continue
            name = ob.name
            # Real-time props retain cloth seams and the working slides. Omit hidden backing,
            # individual teeth and sub-mm thread geometry. The vest geometry comes from frame zero.
            if name.startswith(('Zipper teeth', 'Loom edge', 'Cross seam', 'Edge seam', 'Sleeve stitching', 'Box seam',
                                'Hemming', 'Hinge bartack', 'Inner sleeve seam', 'Trunnion', 'Hex socket', 'Anchor', 'Flush cap', 'Piping', 'Binding seam')):
                continue
            group = 'Lid' if co.name[:2] in ['02', '04', '07', '08'] else 'Body'
            if co.name[:2] == '03' and name.startswith(('Web pull', 'Slider', 'Pull eye')):
                group = 'CatchRight' if name.endswith('.001') else 'CatchLeft'
            mat = ob.active_material.name
            if ob.type == 'CURVE':
                ob.data.bevel_resolution = 0
            if name.startswith('Packed canvas'):
                ratio = .054
            elif name.startswith('Lid   /'):
                ratio = .067
            elif name.startswith('MMAC'):
                ratio = .042
            elif name.startswith('Carry strap'):
                ratio = .052
            elif name.startswith(('Ink', 'Card', 'Print')):
                ratio = .77
            elif name.startswith(('Lifting sling', 'Fabric hinge', 'Padded grip')):
                ratio = .54
            else:
                ratio = .38
            collect(group, ob, tile(name, mat), ratio)


def packed():
    # One rest mesh for all three unclaimed positions. The occupied bay is animated by the live take.
    with (game / 'fulton_dressing.bin').open('rb') as f:
        parts = list(rest_pose(f))
    for name, ma, xyz, idx, ar in parts:
        assert ma in ('HarnessAtlas', 'SeatAtlas')
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(xyz.tolist(), [], idx.tolist())
        mesh.update()
        uv = mesh.uv_layers.new()
        for li in mesh.loops:
            uv.data[li.index].uv = ar[li.vertex_index, 6:8]
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=.000014)
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        for p in mesh.polygons:
            p.use_smooth = True
        ob = bpy.data.objects.new(name, mesh)
        s.collection.objects.link(ob)
        ratio = .43 if 'Ring' in name or 'Link' in name else .295
        collect('Folded', ob, -1 if ma == 'HarnessAtlas' else -2, ratio, Matrix.Identity(4))


def payload():
    def pack(name, triangles):
        positions = []
        normals = []
        tex = []
        indices = []
        lut = {}
        def vec(data, i): return Vector(data[i * 3:i * 3 + 3])
        for tr in triangles:
            for point, n, uv in tr:
                p = tuple(round(t, 5) for t in point)
                nz = tuple(round(t, 3) for t in n)
                uv = tuple(round(t, 5) for t in uv)
                k = (p, nz, uv)
                if k not in lut:
                    lut[k] = len(lut)
                    positions.extend(p)
                    normals.extend(nz)
                    tex.extend(uv)
                indices.append(lut[k])
            # Check winding after quantizing positions. Thin piping may collapse at game precision.
            a, b, c = indices[-3:]
            A, B, C = [vec(positions, k) for k in (a, b, c)]
            cross = (B - A).cross(C - A)
            if cross.length_squared < 1e-18:
                del indices[-3:]
            elif cross.dot(vec(normals, a) + vec(normals, b) + vec(normals, c)) < 0:
                indices[-2:] = [c, b]
        print(name, len(lut), len(indices) // 3)
        return dict(vertexCount=len(lut), positions=positions, normals=normals, uv=tex, indices=indices,
                    submeshes=[dict(material='CaseAtlas', offset=0, count=len(indices))])

    def frame(v): return dict(position=v, rotation=[0, 0, 0, 1])
    baseline = work / 'fulton_props.json'
    if not baseline.exists():
        baseline = game / 'fulton_props.json'
    d = json.loads(baseline.read_bytes())
    # Move the two local pivots to match the width of the recorded grip.
    positions['CatchLeft'] = (-.161, half, -.272)
    positions['CatchRight'] = (.161, half, -.272)
    parts = [dict(name=name, mesh=pack(name, ts), **frame(positions[name])) for name, ts in batches.items()]
    anchors = {'Tray': frame([0, .41, 0]), 'Lift': frame([0, .628, 0])}
    for n, x, y in [('LowerLeft', -.27, 0), ('LowerRight', .27, 0),
                    ('UpperLeft', -.27, .628), ('UpperRight', .27, .628)]:
        anchors[n] = frame([x, y, 0])
        if y:
            anchors[n]['rotation'] = [0, 0, 1, 0]
    d['assets']['Case'] = dict(name='Case', parts=parts, anchors=anchors,
                               triangles=sum(len(p['mesh']['indices']) // 3 for p in parts))
    d['materials']['CaseAtlas'].update(smoothness=.3, metallic=.04)
    file = work / 'fulton_props.json'
    file.write_text(json.dumps(d, separators=(',', ':'), ensure_ascii=False), encoding='utf8')
    print('BYTES', file.stat().st_size)
    assert file.stat().st_size < 16 * 1024 * 1024


if __name__ == '__main__':
    shell()
    packed()
    payload()
    atlas()
