"""Blender extraction step for build_stylized_hair.py. Vendor sources are read only."""
from pathlib import Path
import re
import sys

import bmesh
import bpy
import numpy as np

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
    bm = bmesh.new()
    bm.from_mesh(mesh)
    # Join only coincident geometric vertices. UV seams are stored per loop.
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.006)
    bmesh.ops.dissolve_degenerate(bm, edges=list(bm.edges), dist=.003)
    bmesh.ops.triangulate(bm, faces=list(bm.faces))
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    layer = mesh.uv_layers.active
    for loop in layer.data:
        if not all(0 <= c <= 1 for c in loop.uv):
            loop.uv = (0., 0.)
    source = np.array([vert.co[:] for vert in mesh.vertices])
    if len(mesh.polygons) > 12500:
        mod = obj.modifiers.new('Preserve lock silhouettes', 'DECIMATE')
        mod.ratio = 12500 / len(mesh.polygons)
        mod.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=mod.name)
    mesh = obj.data
    mesh.calc_loop_triangles()
    v = np.array([vert.co[:] for vert in mesh.vertices])
    t = np.array([tri.vertices[:] for tri in mesh.loop_triangles])
    uv = np.array([loop.uv[:] for loop in mesh.uv_layers.active.data])
    corners = np.array([tri.loops[:] for tri in mesh.loop_triangles])
    np.savez(out / f'{style}.npz', v=v, t=t, uv=uv[corners], source=source)
    print(style, len(v), len(t), flush=True)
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
