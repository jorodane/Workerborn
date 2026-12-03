"""Read-only geometry checks against the actual P09 FBXs.

Run: python Tests/validate_p09_morph_geometry.py
Requires Blender (headless) and PyYAML in the host Python. The Unity-side
field evaluator is mirrored here from its authored library values; no FBX
is edited. Checks local invertibility at all slider extremes, bilateral
symmetry and coverage across the original body/armour/face meshes.
"""
from pathlib import Path
import sys
import json
import itertools

ROOT = Path(__file__).resolve().parents[1]

def run_blender(config):
    import bpy
    import numpy as np
    library = json.loads(Path(config).read_text())
    channels = library['morphs']
    def vec(v):
        return np.array([v[k] for k in 'xyz'],dtype=np.float64)
    def eval_region(p,region):
        c,r,t,s=[vec(region[k]) for k in ('center','radius','translation','stretch')]
        def one(points):
            q=points-c
            distance=np.linalg.norm(q/r,axis=-1)
            u=np.clip((distance-.25)/.75,0,1)
            w=1-u*u*(3-2*u)
            return (t+q*s)*w[...,None]
        if not region['mirrored']:
            return one(p)
        reflect=np.array([-1,1,1])
        return one(p)+one(p*reflect)*reflect
    def delta(points,channel):
        return sum((eval_region(points,r) for r in channel['regions']),np.zeros_like(points))
    def derivatives(points,channel):
        eps=.00015
        return np.stack([(delta(points+axis*eps,channel)-delta(points-axis*eps,channel))/(2*eps)
                         for axis in np.eye(3)],axis=-1)
    rng=np.random.default_rng(48)
    samples=rng.uniform([-.45,.25,-.2],[.45,1.55,.2],(4000,3))
    reflect=np.array([-1,1,1])
    for ch in channels:
        assert np.allclose(delta(samples*reflect,ch),delta(samples,ch)*reflect,atol=2e-7),ch['control']
    root=ROOT/'Assets/P09_Modular_Humanoid/Model_DATA/FBX'
    face_results,abdomen_results,minimum=[],[],(float('inf'),None)
    count=0
    for file in [root/'Body/P09_Body.fbx',*sorted((root/'Armor').glob('*.fbx'))]:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=str(file),use_anim=False)
        pieces=[]
        for obj in bpy.context.scene.objects:
            if obj.type!='MESH':
                continue
            name=obj.name
            face=('_Face_' in name or 'FacialHair_' in name)
            body=('_Body_' in name and '_Face_' not in name or '_Armor_' in name)
            if not face and not body:
                continue
            # Blender Z-up -> the Unity ModelImporter neutral frame.
            points=np.array([tuple(obj.matrix_world@v.co) for v in obj.data.vertices],dtype=np.float64)
            points=points[:,[0,2,1]]*np.array([-1,1,-1])
            applicable=[ch for ch in channels if bool(ch['face'])==face]
            ds=np.array([delta(points,ch) for ch in applicable])
            maximum=np.linalg.norm(ds,axis=-1).max(axis=1)
            if '_Face_' in name:
                assert np.all(maximum>.001), (name,maximum)
                face_results.append((name,[round(v*1000,2) for v in maximum]))
            if body and maximum[-1]>.002:
                abdomen_results.append((file.name,name,float(maximum[-1])))
            active=[i for i,v in enumerate(maximum) if v>.00001]
            if not active:
                continue
            # At every vertex evaluate the local Jacobian of the additive
            # fields for all extreme combinations. Positive determinant
            # excludes local inversion; it isn't a global cloth/IK test.
            gradients=np.array([derivatives(points,applicable[i]) for i in active])
            extremes=[(-.55,1) if applicable[i]['control']==23 else (-1,1) for i in active]
            for signs in itertools.product(*extremes):
                weights=np.array(signs)
                jac=np.eye(3)+np.tensordot(weights,gradients,axes=(0,0))
                det=np.linalg.det(jac)
                value=float(det.min())
                if value<minimum[0]:
                    minimum=(value,(file.name,name,[applicable[i]['control'] for i in active],signs))
            count+=1
            pieces.append(name)
        print('Checked',file.name,len(pieces),'affected pieces',flush=True)
    assert len(face_results)==6,face_results
    print('Face deltas in mm (eight independent channels):',face_results)
    print('Abdomen affects',len(abdomen_results),'body/armour pieces')
    print('Minimum local determinant:',minimum)
    assert len({f for f,_,_ in abdomen_results if 'Armor' in f})==24,'At least one abdomen-bearing piece per outfit'
    assert minimum[0]>.10,minimum
    print(f'Validated {count} affected original meshes, 6 face variants and 24 modular outfits.',flush=True)

def main():
    import subprocess
    import tempfile
    import yaml
    path=ROOT/'Assets/Workerborn/Resources/P09AppearanceLibrary.asset'
    text=path.read_text()
    data=yaml.safe_load(text[text.index('MonoBehaviour:'):])['MonoBehaviour']
    with tempfile.TemporaryDirectory(prefix='workerborn-shapes-') as directory:
        config=Path(directory)/'library.json'
        config.write_text(json.dumps(data,ensure_ascii=False))
        cmd=['blender','-b','--factory-startup','--python-exit-code','1','--python',str(Path(__file__).resolve()),'--',str(config)]
        subprocess.run(cmd,check=True)

if __name__=='__main__':
    if '--' in sys.argv:
        run_blender(sys.argv[sys.argv.index('--')+1])
    else:
        main()
