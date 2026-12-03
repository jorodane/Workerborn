"""Author the deformation fields and palette from the installed P09 pack.

Coordinates are P09's neutral FBX rig, not world/prefab/animation positions.
All vendor assets are read-only. The single generated asset belongs to Workerborn.
"""
from pathlib import Path
import math
import re
import yaml
from unity_yaml import ROOT, BASE, mono, vec, ref, assetref, write, Flow

vendor = ROOT / 'Assets/P09_Modular_Humanoid'
demo = vendor / 'Scenes/DemoScene_Data'
source = yaml.safe_load((vendor/'Model_DATA/FBX/Body/P09_Body.fbx.meta').read_text())
skeleton = source['ModelImporter']['humanDescription']['skeleton']

def multiply(a, b):
    return [[sum(a[i][k]*b[k][j] for k in range(4)) for j in range(4)] for i in range(4)]

def transform(b):
    x,y,z,w = [b['rotation'][key] for key in 'xyzw']
    norm = math.sqrt(x*x+y*y+z*z+w*w)
    x,y,z,w = [v/norm for v in (x,y,z,w)]
    rotation = [[1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)],
                [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)],
                [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]]
    axes = 'xyz'
    return [[rotation[i][j] * b['scale'][axes[j]] for j in range(3)] + [b['position'][axes[i]]] for i in range(3)] + [[0,0,0,1]]

def vector(values):
    return vec(*(round(v, 8) for v in values))

matrices = {}
for bone in skeleton:
    m = transform(bone)
    if bone['parentName']:
        m = multiply(matrices[bone['parentName']], m)
    matrices[bone['name']] = m
rest = [dict(name=name, position=vector(m[i][3] for i in range(3)),
             x=vector(m[i][0] for i in range(3)), y=vector(m[i][1] for i in range(3)),
             z=vector(m[i][2] for i in range(3))) for name,m in matrices.items()
        if 'Mesh' not in name and '_Face_' not in name and '_Body_' not in name and
        not name.startswith(('SkinHead_', 'Male_FacialHair_', 'Body_', 'Female_Body', 'Male_Body', 'Nakid_'))]

# Compact, smooth ellipsoidal fields. Landmarks and ranges are measured
# against P09_Body.fbx in Blender; the same field deforms every piece so
# modular seams do not receive unrelated, bounds-normalized changes.
def region(center, radius, translation=(0,0,0), stretch=(0,0,0), mirror=False):
    return dict(center=vec(*center), radius=vec(*radius), translation=vec(*translation),
                stretch=vec(*stretch), mirrored=int(mirror))
def channel(control, face, *regions):
    # Deliberately reserve deformation headroom for simultaneous facial
    # sliders. The complete extreme combinations are checked on all six
    # neutral face meshes, not just each slider in isolation.
    if face:
        for field in regions:
            for key in ('translation','stretch'):
                field[key]=vec(*(round(field[key][axis]*.76,6) for axis in 'xyz'))
    return dict(control=control, face=int(face), regions=list(regions))
# Values match the serialized AppearanceControl enum.
eye=(.0303,1.412,.051)
eye_radius=(.033,.030,.034)
morphs=[
    channel(8, True, region(eye,eye_radius,stretch=(.27,.30,.06),mirror=True)),
    channel(9, True, region(eye,eye_radius,translation=(.0075,0,0),mirror=True)),
    channel(10,True, region(eye,eye_radius,translation=(0,.007,0),mirror=True)),
    channel(11,True, region((0,1.385,.076),(.023,.027,.028),translation=(0,0,.012))),
    channel(12,True, region((0,1.383,.075),(.026,.023,.030),stretch=(.42,0,0))),
    channel(13,True, region((0,1.357,.062),(.038,.021,.033),stretch=(.36,.24,.04))),
    channel(14,True, region((0,1.355,.036),(.095,.042,.083),stretch=(.25,0,0))),
    channel(15,True, region((0,1.337,.042),(.058,.030,.043),translation=(0,-.010,0))),
    channel(20,False,
        region((0,1.105,0),(.235,.265,.210),stretch=(.20,0,.18)),
        region((.278,1.242,-.029),(.245,.106,.117),stretch=(0,.19,.19),mirror=True),
        region((.088,.625,-.005),(.105,.325,.130),stretch=(.23,0,.23),mirror=True)),
    channel(21,False,region((0,1.035,0),(.205,.128,.175),stretch=(.29,0,.09))),
    channel(22,False,region((0,.912,-.005),(.235,.155,.185),stretch=(.23,0,.18))),
    channel(23,False,region((0,1.035,.065),(.200,.178,.157),
                            translation=(0,0,.054),stretch=(.10,0,.03)))
]

def material(stem):
    matches = list((vendor/'Model_DATA/Materials').rglob(stem+'.mat'))
    assert len(matches)==1, (stem,matches)
    return assetref(matches[0].relative_to(ROOT))

hair=['Brown','Blue','Gold','Green','Ivory','Orange','Pink','Purple','Red']
eye_colors=['Yellow','Bright','Purple','Cyan','Red']
skin=['','_Bright','_Dark']

# P09's facial animation clips are constant expression presets. Copy only
# their blendshape channel values, not animation controllers or shaders.
expression_order=[
    ('기본','Neutoral'), ('미소','Smile'), ('즐거움','Fun'), ('또렷함','Sharp'),
    ('새침함','Jito'), ('슬픔','Sad'), ('놀람','Surprised'), ('화남','Fierce'),
    ('아픔','Damage'), ('난처함','Failed')
]
expressions=[]
for label, name in expression_order:
    clip=(demo/'Animation/Facial_Emotion'/('P09_Facial_'+name+'.anim')).read_text()
    clip=clip[clip.index('  m_FloatCurves:'):].split('\n  m_PPtrCurves:',1)[0]
    values={}
    for part in re.split(r'(?m)^  - serializedVersion:|^  - curve:',clip)[1:]:
        shape=re.search(r'(?m)^    attribute: blendShape\.([^\n]+)$',part)
        if not shape:
            continue
        track=[float(n) for n in re.findall(r'(?m)^        value: ([-\d.eE+]+)',part)]
        path=re.search(r'(?m)^    path: ([^\n]+)$',part)
        if track and path:
            # P09 supplies individual values for each face and beard.
            values[(path[1].rsplit('/',1)[-1],shape[1])]=track[0]
    expressions.append(dict(label=label,weights=[dict(renderer=k[0],shape=k[1],weight=v)
                                                for k,v in sorted(values.items()) if abs(v)>1e-5]))

definition=mono('Characters/P09AppearanceLibrary.cs',name='P09AppearanceLibrary',
    restBones=rest,morphs=morphs,expressions=expressions)
write(BASE/'Resources/P09AppearanceLibrary.asset',[(114,11400000,'MonoBehaviour',definition,False)])
# A lazy resource per color avoids loading all color textures at scene startup.
def choice(group,index,normal,alternate=None):
    name=f'{group}{index:02}'
    data=mono('Characters/P09ColorChoice.cs',name=name, standard=material(normal),
              alternate=material(alternate) if alternate else ref())
    write(BASE/'Resources/P09Colors'/(name+'.asset'),[(114,11400000,'MonoBehaviour',data,False)])
for i,n in enumerate(hair,1):
    choice('Hair',i,'P09_Hair_'+n,'P09_Hair_10_'+n)
for i,n in enumerate(eye_colors,1):
    choice('Eye',i,'P09_Eye_'+n)
for i,n in enumerate(skin,1):
    choice('Skin',i,'P09_Female_Skin'+n,'P09_Male_Skin'+n)
print(f'Authored {len(rest)} neutral frames, {len(morphs)} mesh-deformation channels, {len(expressions)} expression presets and 17 lazy color choices.')
