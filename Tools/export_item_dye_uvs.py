"""Blender-only geometry input for author_item_dyes.py. Never edits vendor models."""
from pathlib import Path
import json
import sys
import bpy

root = Path(__file__).resolve().parents[1]
out = Path(sys.argv[sys.argv.index('--') + 1])
armor = root / 'Assets/P09_Modular_Humanoid/Model_DATA/FBX/Armor'
files = [armor/'P09_Male_Armor_003.fbx', *armor.glob('*_004.fbx'), *armor.glob('*_012.fbx'),
         root / 'Assets/CozyCabin/Upgradeable Tools Pack/Models/Hoe_Tier_1.fbx',
         root / 'Assets/Synty/PolygonGeneric/Models/SM_Gen_Wep_Axe_01.fbx']
result = {}
for file in sorted(files):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(file), use_anim=False)
    meshes = {}
    print(file.name, flush=True)
    for obj in bpy.context.scene.objects:
        if obj.type != 'MESH':
            continue
        mesh = obj.data
        uv = [list(entry.uv) for entry in mesh.uv_layers.active.data]
        polygons = []
        for face in mesh.polygons:
            material = obj.material_slots[face.material_index].name if obj.material_slots else ''
            polygons.append(dict(mat=material, uv=[uv[i] for i in face.loop_indices],
                                 center=list(obj.matrix_world @ face.center)))
        triangles = []
        if file.stem.startswith('P09_Male'):
            mesh.calc_loop_triangles()
            mesh.calc_tangents()
            frame = obj.matrix_world
            normal_frame = frame.to_3x3().inverted().transposed()
            for triangle in mesh.loop_triangles:
                if 'Armor_' not in polygons[triangle.polygon_index]['mat']:
                    continue
                corners = []
                for index in triangle.loops:
                    loop = mesh.loops[index]
                    p = frame @ mesh.vertices[loop.vertex_index].co
                    n = (normal_frame @ loop.normal).normalized()
                    t = (frame.to_3x3() @ loop.tangent).normalized()
                    corners.append([*p, *n, *t, loop.bitangent_sign, *uv[index]])
                triangles.append([triangle.polygon_index, corners])
        meshes[obj.name] = dict(polygons=polygons, triangles=triangles)
    result[file.stem] = meshes
out.write_text(json.dumps(result))
