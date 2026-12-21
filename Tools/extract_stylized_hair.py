"""Blender extraction step for build_stylized_hair.py. Vendor sources are read only."""
from pathlib import Path
import re
import sys

import bmesh
import bpy
import numpy as np

# Imports with hundreds of tightly coiled locks use the bone guides. Keep
# their original authoring budget separate from the mesh-cloth hairstyles.
DENSE = {10, 13, 19, 20, 26}


def split_locks(mesh):
    """Walk open end rings along complete quad tubes before any welding.

    Even where two tips coincide, the OBJ vertex indices still identify
    their respective locks. Leave caps, ornaments and open sheets in Blender.
    """
    vertices = np.array([v.co[:] for v in mesh.vertices])
    uv = np.array([loop.uv[:] for loop in mesh.uv_layers.active.data])
    edges = {}
    for face in mesh.polygons:
        if face.loop_total != 4:
            continue
        a, b, c, d = face.vertices
        for j in range(4):
            edges[a, b] = (d, c, face.index, face.loop_start, j)
            a, b, c, d = b, c, d, a
    boundary = {a: b for a, b in edges if (b, a) not in edges}
    locks, used = {}, set()
    while boundary:
        first = next(iter(boundary))
        ring = [first]
        while (other := boundary.pop(ring[-1], None)) != first and other in boundary:
            ring.append(other)
        if other != first or not 3 <= len(ring) <= 12:
            continue
        rows, quads, visited = [ring], [], set()
        while True:
            strip = [edges.get((a, b)) for a, b in zip(ring, ring[1:] + ring[:1])]
            if None in strip:
                break
            following = [edge[0] for edge in strip]
            if following[1:] + following[:1] != [edge[1] for edge in strip]:
                break
            faces = {edge[2] for edge in strip}
            if faces & visited or faces & used:
                break
            visited.update(faces)
            quads.append(strip)
            ring = following
            rows.append(ring)
        if len(rows) < 3 or len(set(ring)) != len(ring) or not all(i in boundary for i in ring):
            continue
        for i in ring:
            del boundary[i]
        used.update(visited)
        strip = np.array(quads)
        corners = strip[:, :, 3:4] + (strip[:, :, 4:5] + np.arange(4)) % 4
        i = len(locks) // 2
        locks[f'lock{i}'] = vertices[rows]
        locks[f'uv{i}'] = uv[corners]
    return locks, used


out = Path(sys.argv[sys.argv.index('--') + 1])
bpy.ops.wm.read_factory_settings(use_empty=True)
for path in sorted(Path('Assets/AlmaHairStylized/Obj').glob('*.obj')):
    style = int(re.search(r'(\d+)$', path.stem)[1])
    # Leave the OBJ's y-up centimetres intact until the fit step.
    bpy.ops.wm.obj_import(filepath=str(path), forward_axis='Y', up_axis='Z')
    objects = [o for o in bpy.context.selected_objects if o.type == 'MESH']
    bpy.context.view_layer.objects.active = objects[0]
    if len(objects) > 1:
        bpy.ops.object.join()
    obj = bpy.context.object
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    mesh = obj.data
    locks, used = split_locks(mesh)
    budget = 54000 if style in DENSE else 16500
    # Only spend collapse operations on the non-strand geometry. The five
    # dense styles already replace their vendor mannequin with the P09 cap.
    remaining = round(budget * (1 - len(used) / len(mesh.polygons)))
    # Allow ten four-sided intervals per strand, leaving at least half the
    # budget available to accessories on hairstyles with ornate buns.
    remaining = min(remaining, max(budget // 2, budget - 80 * (len(locks) // 2)))
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.index in used or style in DENSE], context='FACES')
    # Join only coincident geometric vertices. UV seams are stored per loop.
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.006)
    bmesh.ops.dissolve_degenerate(bm, edges=list(bm.edges), dist=.003)
    bmesh.ops.triangulate(bm, faces=list(bm.faces))
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    if not mesh.polygons:
        np.savez(out / f'{style}.npz', budget=budget, **locks)
        print(style, len(locks) // 2, len(used), 'no trim', flush=True)
        bpy.data.objects.remove(obj, do_unlink=True)
        bpy.data.meshes.remove(mesh)
        continue
    layer = mesh.uv_layers.active
    for loop in layer.data:
        if not all(0 <= c <= 1 for c in loop.uv):
            loop.uv = (0., 0.)
    source = np.array([vert.co[:] for vert in mesh.vertices])
    if len(mesh.polygons) > remaining:
        mod = obj.modifiers.new('Trim', 'DECIMATE')
        mod.ratio = remaining / len(mesh.polygons)
        mod.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=mod.name)
    mesh = obj.data
    mesh.calc_loop_triangles()
    v = np.array([vert.co[:] for vert in mesh.vertices])
    t = np.array([tri.vertices[:] for tri in mesh.loop_triangles])
    uv = np.array([loop.uv[:] for loop in mesh.uv_layers.active.data])
    corners = np.array([tri.loops[:] for tri in mesh.loop_triangles])
    np.savez(out / f'{style}.npz', v=v, t=t, uv=uv[corners], source=source, budget=budget, **locks)
    print(style, len(locks) // 2, len(used), len(t), flush=True)
    bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.meshes.remove(mesh)

bpy.ops.import_scene.fbx(filepath='Assets/P09_Modular_Humanoid/Model_DATA/FBX/Body/P09_Body.fbx', use_anim=False)
for obj in bpy.context.scene.objects:
    if obj.name in ('SkinHead_Female', 'SkinHead_Male', 'Female_Face_01', 'Male_Face_01'):
        obj.data.calc_loop_triangles()
        p = np.array([obj.matrix_world @ vert.co for vert in obj.data.vertices])
        t = np.array([tri.vertices[:] for tri in obj.data.loop_triangles])
        # Blender to the P09 appearance library's bind space.
        np.savez(out / (obj.name + '.npz'), v=p[:, [0, 2, 1]] * [-1, 1, -1], t=t[:, ::-1])
