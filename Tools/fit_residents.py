"""Export P09 rest positions and skinning influences for the pattern cutter.

blender -b --python-exit-code 1 -P Tools/fit_residents.py -- /tmp/fit.json
"""
import json
import sys
from pathlib import Path

import bpy

root = Path(__file__).resolve().parents[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(root/'Assets/P09_Modular_Humanoid/Model_DATA/FBX/Body/P09_Body.fbx'))
data = {}
for obj in bpy.context.selected_objects:
    if obj.type != 'MESH' or '_Nakid' in obj.name or not ('_Body_' in obj.name or '_Face_' in obj.name):
        continue
    mesh = obj.data
    mesh.calc_loop_triangles()
    data[obj.name] = dict(
        p=[(obj.matrix_world @ v.co)[:] for v in mesh.vertices],
        w=[[(obj.vertex_groups[g.group].name, g.weight) for g in v.groups if g.weight > 1e-5] for v in mesh.vertices],
        f=[[t.material_index, *t.vertices[:]] for t in mesh.loop_triangles],
        uv=[[mesh.uv_layers[0].data[i].uv[:] for i in t.loops] for t in mesh.loop_triangles],
        m=[m.name for m in mesh.materials])
Path(sys.argv[-1]).write_text(json.dumps(data, separators=(',', ':')))
