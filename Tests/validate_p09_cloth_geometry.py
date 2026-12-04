"""Check the actual imported hair chains and loose-cloth geometry, read-only.

Run with Python and Blender on PATH; the Blender subprocess does not modify
the FBXs. Unity's EditMode/PlayMode tests separately check the actual Magica
components and mesh selection passed to the solver.
"""
from pathlib import Path
import os
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
VENDOR = ROOT / 'Assets/P09_Modular_Humanoid/Model_DATA/FBX'

try:
    import bpy
except ImportError:
    with tempfile.TemporaryDirectory(prefix='workerborn-p09-cloth-') as folder:
        env = dict(os.environ, BLENDER_USER_CONFIG=folder + '/config',
                   BLENDER_USER_DATAFILES=folder + '/data')
        subprocess.run(['blender', '-b', '-t', '4', '--python-exit-code', '1',
                        '--python', str(Path(__file__).resolve())], env=env, check=True)
    raise SystemExit(0)


def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path), use_anim=False)
    return list(bpy.context.scene.objects)


def strand_group(name):
    return name.lower().startswith('hair_') and name.lower().endswith('_root')


for index in range(1, 14):
    name = f'Hair_{index:02}'
    objects = load(VENDOR / 'Body/Hair' / f'P09_{name}.fbx')
    mesh = next(o for o in objects if o.type == 'MESH' and o.name == name)
    armature = next(o for o in objects if o.type == 'ARMATURE')
    bones = armature.data.bones
    weighted = {mesh.vertex_groups[g.group].name for v in mesh.data.vertices
                for g in v.groups if g.weight > .001}
    roots = set()
    for name in weighted:
        joint = bones.get(name)
        while joint is not None and joint.parent is not None:
            if strand_group(joint.parent.name):
                if joint.children:
                    roots.add(joint.name)
                break
            joint = joint.parent
    assert roots, f'Hair {index}: no strand with a movable descendant'
    assert all(bones[root].parent.parent.name == 'Constraint_Head' for root in roots)

cloth_count = 0
for sex in ('Fem', 'Male'):
    for index in (5, 7, 9, 10, 11, 12):
        objects = load(VENDOR / 'Armor' / f'P09_{sex}_Armor_{index:03}.fbx')
        cloth = [o for o in objects if o.type == 'MESH' and o.name.endswith(('_Chest_Cloak', '_Chest_Cloth'))]
        assert len(cloth) == 1
        mesh = cloth[0]
        pin = {9: 1.24, 10: 1.26, 12: 1.19}.get(index, 1.25)
        # Blender's imported coordinates are Z-up; the Unity neutral
        # anatomical frame uses the equivalent Y height.
        fixed = {(v.index) for v in mesh.data.vertices if (mesh.matrix_world @ v.co).z >= pin}
        for polygon in mesh.data.polygons:
            material = mesh.material_slots[polygon.material_index].name
            if material.startswith(('P09_Female_Skin', 'P09_Male_Skin')):
                fixed.update(polygon.vertices)
        assert 0 < len(fixed) < len(mesh.data.vertices), mesh.name
        cloth_count += 1

objects = load(VENDOR / 'Body/P09_Body.fbx')
meshes = {o.name: o for o in objects if o.type == 'MESH'}
for sex in ('Male', 'Female'):
    for piece in ('Chest', 'Arm', 'Leg'):
        assert f'{sex}_Body_{piece}' in meshes
    assert any(slot.name == f'P09_{sex}_UnderWear' for slot in meshes[f'{sex}_Body_Leg'].material_slots)
print(f'Validated 13 P09 hair rigs, {cloth_count} loose cloth meshes with fixed/movable anchors and both underwear bodies.')
