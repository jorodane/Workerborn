"""Blender-only exporter used by author_p09_creator_art.py (no vendor writes)."""
import bpy
import numpy as np
from pathlib import Path
import sys

root, target = map(Path, sys.argv[sys.argv.index('--') + 1:])
target.mkdir(parents=True, exist_ok=True)

def export(mesh_object):
    mesh = mesh_object.data
    mesh.calc_loop_triangles()
    transform = np.array(mesh_object.matrix_world, dtype=np.float32)
    def positions(vertices):
        p = np.array([v.co[:] for v in vertices], dtype=np.float32)
        return p @ transform[:3,:3].T + transform[:3,3]
    data = dict(verts=positions(mesh.vertices),
                tris=np.array([t.vertices[:] for t in mesh.loop_triangles], dtype=np.int32),
                uv=np.array([[mesh.uv_layers.active.data[l].uv[:] for l in t.loops] for t in mesh.loop_triangles], dtype=np.float32),
                slots=np.array([t.material_index for t in mesh.loop_triangles], dtype=np.int32),
                materials=np.array([s.name for s in mesh_object.material_slots]))
    if mesh.shape_keys:
        for shape in mesh.shape_keys.key_blocks:
            if shape != mesh.shape_keys.key_blocks[0]:
                data['shape_' + shape.name] = positions(shape.data) - data['verts']
    np.savez_compressed(target/(mesh_object.name+'.npz'), **data)

def import_fbx(path, names):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path), use_anim=False)
    for obj in bpy.context.scene.objects:
        if obj.type == 'MESH' and obj.name in names:
            export(obj)

body=root/'Body'
import_fbx(body/'P09_Body.fbx', {f'{sex}_Face_{i:02}' for sex in ('Female','Male') for i in range(1,4)} |
           {'SkinHead_Female','SkinHead_Male'})
for i in range(1,14):
    import_fbx(body/'Hair'/f'P09_Hair_{i:02}.fbx', {f'Hair_{i:02}'})
