"""Render actual equipment meshes into cell-sized sprites. Run in Blender 4.3 background."""
from pathlib import Path
from math import radians
from mathutils import Vector, Euler, Matrix
import bpy, bmesh, struct, re, json, sys
ROOT = Path(__file__).resolve().parents[1] / "Assets"
A = ROOT / "Workerborn"
OUT = Path(sys.argv[sys.argv.index('--')+1])
OUT.mkdir(exist_ok=True,parents=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.engine = 'CYCLES'
scene.cycles.samples = 12
scene.cycles.use_denoising = False
scene.render.film_transparent = True
scene.render.image_settings.color_mode = 'RGBA'
scene.render.image_settings.file_format = 'PNG'
scene.view_settings.view_transform = 'Standard'
scene.world = bpy.data.worlds.new('Sky')
scene.world.use_nodes = True
scene.world.node_tree.nodes['Background'].inputs['Color'].default_value=(.67,.76,.9,1)
scene.world.node_tree.nodes['Background'].inputs['Strength'].default_value=1.12

def light(point, power, color):
    bpy.ops.object.light_add(type='SUN',location=point)
    obj=bpy.context.object
    obj.rotation_euler=(-obj.location).to_track_quat('-Z','Y').to_euler()
    obj.data.energy=power
    obj.data.color=color
light((-4,-5,7),2.65,(1,.9,.8))
light((1,4,3),3.8,(1,.87,.66))
light((2,-3,0),1.45,(.72,.82,1))

def material(src):
    mat=bpy.data.materials.new(str(src))
    mat.use_nodes=True
    ns=mat.node_tree
    shade=ns.nodes['Principled BSDF']
    shade.inputs['Roughness'].default_value=.74
    if isinstance(src,tuple):
        shade.inputs['Base Color'].default_value=(*src,1)
    else:
        tex=ns.nodes.new('ShaderNodeTexImage')
        tex.image=bpy.data.images.load(str(src),check_existing=True)
        ns.links.new(tex.outputs[0],shade.inputs['Base Color'])
    return mat

def garment(key, female=False):
    if tailoring or key=='travel_cloak':
        text=(A/'Models/Tailoring'/(key+('_F.asset' if female else '_M.asset'))).read_text()
        data=bytes.fromhex(re.search('_typelessdata: (\\w+)',text)[1])
        ids=bytes.fromhex(re.search('m_IndexBuffer: (\\w+)',text)[1])
        vertices=list(struct.iter_unpack('<16f',data))
        mesh=bpy.data.meshes.new(key)
        mesh.from_pydata([(-v[0],-v[2],v[1]) for v in vertices],[],list(struct.iter_unpack('<3H',ids)))
        uv=mesh.uv_layers.new()
        for i,loop in enumerate(mesh.loops):
            uv.data[i].uv=vertices[loop.vertex_index][6:8]
        for poly in mesh.polygons: poly.use_smooth=True
        inner=min(abs(p[0]) for p in vertices)
        if key.endswith('shirt'):
            # Pose the sleeve with its actual arm weights. A shear would
            # collapse the cuff into a sliver when viewed from the front.
            cut=(A/'Data/Characters/Parts/Tailoring'/(key+'.asset')).read_text()
            bones=re.findall(r'^  - (.+)$',cut.split('  cutBones:')[1],re.M)
            arms=[name.startswith(('Arm_','forearm_','forarm_','z_elbow_')) for name in bones]
        for v in mesh.vertices:
            side=1 if v.co.x>0 else -1
            if key.endswith('shirt'):
                src=vertices[v.index]
                weight=sum(src[8+j] for j in range(4) if arms[int(src[12+j])])
                pivot=Vector((side*.122,0,1.238))
                turn=Matrix.Rotation(radians(58*side),3,'Y')
                v.co=v.co.lerp(pivot+turn@(v.co-pivot),weight)
            elif key.endswith('cuffs'):
                v.co.x-=side*(inner-.009)
        obj=bpy.data.objects.new(key,mesh)
        scene.collection.objects.link(obj)
        mesh.materials.append(material(A/'Materials/Tailoring'/('MajungWeave.png' if majung else 'VillageWeave.png')))
        return [obj]
    # These are the exact drop meshes from the equipable armor. Undo the ground orientation.
    text=(A/'Models/EquipmentDrops'/(key+'.asset')).read_text()
    data=bytes.fromhex(re.search('_typelessdata: (\\w+)',text)[1])
    ids=bytes.fromhex(re.search('m_IndexBuffer: (\\w+)',text)[1])
    vertices=list(struct.iter_unpack('<12f',data))
    mesh=bpy.data.meshes.new(key)
    mesh.from_pydata([(-v[0],-v[1],-v[2]) for v in vertices],[],list(struct.iter_unpack('<3H',ids)))
    uv=mesh.uv_layers.new()
    for i,loop in enumerate(mesh.loops):
        uv.data[i].uv=vertices[loop.vertex_index][10:12]
    mesh.normals_split_custom_set_from_vertices([(-v[3],-v[4],-v[5]) for v in vertices])
    for poly in mesh.polygons: poly.use_smooth=True
    if key.endswith(('gloves','coat','boots','belt')):
        # Pose the real sleeves at the shoulder, and bring the two separate pieces of a pair together.
        for v in mesh.vertices:
            side=1 if v.co.x>0 else -1
            if key.endswith('belt'):
                v.co.z-=max(0,-v.co.z-.18)*.15
            elif key.endswith('gloves'):
                v.co.x-=side*.129
                v.co.z+=side*.031
            elif key.endswith('coat'):
                arm=max(0,abs(v.co.x)-.090)
                v.co.x-=side*arm*.28
                v.co.z-=arm*.67
        if key.endswith('boots'):
            bm=bmesh.new()
            bm.from_mesh(mesh)
            top=max(v.co.z for v in bm.verts)
            bmesh.ops.delete(bm,geom=[v for v in bm.verts if v.co.z > top-.051 and key=='field_boots'],context='VERTS')
            bm.to_mesh(mesh)
            bm.free()
    obj=bpy.data.objects.new(key,mesh)
    scene.collection.objects.link(obj)
    n=3 if key.startswith('traveler_') else 4
    path=ROOT/'P09_Modular_Humanoid/Model_DATA/Textures/Armors'/f'Male_Armor_{n:03}'
    mesh.materials.append(material(next(p for p in path.glob('*.png') if p.stem.endswith(('_Diff','_BaseMap')))))
    return [obj]

def load(key, file, textures):
    bpy.ops.object.select_all(action='DESELECT')
    bpy.ops.import_scene.fbx(filepath=str(file),use_anim=False)
    objs=[obj for obj in bpy.context.selected_objects if obj.type=='MESH']
    for o in objs:
        if not o.data.materials:
            o.data.materials.append(material(textures[0]))
        if key=='travel_pot':
            bm=bmesh.new()
            bm.from_mesh(o.data)
            bmesh.ops.delete(bm,geom=[f for f in bm.faces if f.material_index==1],context='FACES')
            bm.to_mesh(o.data)
            bm.free()
        if key=='travel_pot' and 'food' in o.name.lower():
            o.hide_render=True
        for idx,mt in enumerate(list(o.data.materials)):
            if key=='bag':
                ref=ROOT/'LowPolyMedievalBlacksmithAndCrafting/Prefabs/Materials'/(mt.name.split('.')[0]+'.mat')
                c=re.search(r'_BaseColor: \{r: (.*?), g: (.*?), b: (.*?),',ref.read_text())
                src=tuple(float(v)**2.2 for v in c.groups())
            else:
                src=(.07,.26,.125) if key=='pine_sapling' and idx==1 else textures[min(idx,len(textures)-1)]
            o.data.materials[idx]=material(src)
    return [o for o in objs if not o.hide_render]

village=ROOT/'Fantastic Village Pack/3d/props'
tool=ROOT/'CozyCabin/Upgradeable Tools Pack/Models'
nature=ROOT/'Synty/PolygonNature'
def village_part(name,*tex):
    return village/('SM_PROP_'+name+'.fbx'), [ROOT/'Fantastic Village Pack/2d/textures'/('T_'+n+'.png') for n in tex]
def cabin(name):
    return tool/(name+'.fbx'),[ROOT/'CozyCabin/Palette/Textures/Abledo.png']

wood=(.29,.137,.054)
sources={
    'hunting_dagger':village_part('knife_02','metal_02_BC','wood_07_BC'),
    'wooden_ladle':village_part('spoon_02','wood_05_BC'),
    'travel_pot':village_part('cookingpot_small','metal_01_BC','food'),
    'water_bucket':(ROOT/'Fantastic Interior Pack/3d/PROPS/SM_PROP_bucket_interior_02.fbx',
                    [ROOT/'Fantastic Interior Pack/2d/textures/T_PROP_wood_planks_interior_02_BC.png']),
    'bag':(ROOT/'LowPolyMedievalBlacksmithAndCrafting/Models/LeatherBag_1/LeatherBag_1.fbx',[]),
    'woodcutting_axe':(ROOT/'Synty/PolygonGeneric/Models/SM_Gen_Wep_Axe_01.fbx',[ROOT/'Synty/PolygonGeneric/Textures/Alts/Generic_01_A.png']),
    'legend_axe':cabin('Axe_Tier_3'),'fishing_rod':cabin('Fishing_Rod_Tier_1'),'hoe':cabin('Hoe_Tier_1')
}
for key,file in [('branch','Twig'),('timber','Log'),('firewood','Log'),('pine_sapling','Pine_Small')]:
    sources[key]=(next(ROOT.rglob('SM_Tree_'+file+'_01.fbx')),[wood])
angles={
    'woodcutting_axe':(2,-2,28),'legend_axe':(3,-3,51),'hunting_dagger':(87,-76,-2),
    'wooden_ladle':(90,-12,0),'hoe':(2,6,72),'fishing_rod':(3,-3,53),
    'field_gloves':(50,10,12),'traveler_gloves':(50,10,12),'field_cap':(36,0,13),'branch':(28,9,90),'timber':(4,2,89),'firewood':(8,4,88),'pine_sapling':(8,4,0),
    'travel_cloak':(8,0,158),'bag':(59,0,8),'water_bucket':(26,-5,27),'travel_pot':(26,3,15)
}
# First place all inventory slots. The orthographic camera has one projection for the entire sheet.
keys=['woodcutting_axe','legend_axe','hunting_dagger','wooden_ladle','hoe','fishing_rod','pine_sapling',
      'field_coat','traveler_coat','travel_cloak','field_boots','traveler_boots','field_gloves','traveler_gloves',
      'field_belt','traveler_belt','field_cap','travel_pot','water_bucket','bag','branch','timber','firewood']
small='--badges' in sys.argv
W,H=(6,4) if small else (10,9)
majung='--majungbul' in sys.argv
tailoring='--tailoring' in sys.argv or majung
female_sheet='--female' in sys.argv
if female_sheet and (not tailoring or majung):
    raise SystemExit('--female requires --tailoring. The hill shop uses a combined sheet.')
if majung:
    sys.path.insert(0,str(Path(__file__).resolve().parent))
    from majungbul import NAMES
    keys=list(NAMES)
    W,H=(10,2) if small else (12,8)
    for key in keys:
        angles[key]=(17,0,-14) if key.endswith('boots') else (19,0,-9) if key.endswith('waist') else (12,0,-8)
    angles.update(keeper_cap=(18,-19,-131),majung_cape=(11,0,-12))
elif tailoring:
    keys=[style+'_'+piece for style in ('orchard','hearth','village','ridge','watch','linen','wool')
          for piece in ('shirt','waist','cuffs','boots')]
    keys.extend(('moss_beret','summer_hat','ember_cap','moss_cape','wayfarer_cape','ember_cape','travel_cloak'))
    W,H=(7,5) if small else (12,13)
    for key in keys:
        angles[key]=(29,0,-21) if key in keys[28:31] else (17,0,-14) if key.endswith('boots') else (24,0,-9) if key.endswith('waist') else (14,0,-8)
    angles['travel_cloak']=(10,0,164)
cells=set()
rects={}
for index,k in enumerate(keys*2 if majung else keys):
    female=female_sheet or index>=len(keys)
    raw=(A/'Data/Items'/(k+'.asset')).read_text()
    w,h=[int(re.search('  '+name+r': (\d+)',raw)[1]) for name in ['width','height']]
    if small: w=h=1
    if tailoring:
        i=keys.index(k)
        if small:
            columns=W//2 if majung else W
            x,y=i%columns,i//columns
        elif majung and i>=8:
            x,y=4,2*(i-8)
        elif i<24:
            x,y=i//4*2,(0,2,4,5)[i%4]
        else:
            x,y=i%6*2,8 if i<30 else (11 if i==33 else 10)
        if majung and female:x+=W//2
        block={(x+a,y+b) for a in range(w) for b in range(h)}
        assert x+w<=W and y+h<=H and not (block & cells)
        cells.update(block)
    else:
        x,y,block=next((x,y,b) for y in range(H-h+1) for x in range(W-w+1)
                       if not (b:={(x+i,y+j) for i in range(w) for j in range(h)}) & cells)
        cells.update(block)
    rects[k+('_F' if female else '')]=[x*52+3,y*52+3,w*52-6,h*52-6]
    objs=load(k,*sources[k]) if k in sources else garment(k,female)
    deg=angles.get(k,(12,0,12) if not k.endswith('belt') else (0,0,10))
    if small and k in ('woodcutting_axe','legend_axe','hoe','fishing_rod','hunting_dagger','wooden_ladle'):
        deg=(deg[0],deg[1]+37,deg[2])
    orientation=Euler(tuple(map(radians,deg)),'XYZ').to_matrix()
    for o in objs:
        frame=orientation.to_4x4()@o.matrix_world
        o.parent=None
        o.matrix_world=frame
    bpy.context.view_layer.update()
    vs=[o.matrix_world@v.co for o in objs for v in o.data.vertices]
    lo=Vector(min(v[i] for v in vs) for i in range(3))
    hi=Vector(max(v[i] for v in vs) for i in range(3))
    scale=min((w*52-11)/(hi.x-lo.x),(h*52-11)/(hi.z-lo.z))
    if k=='hunting_dagger': scale*=.92
    center=Vector(((x+w/2)*52,0,-(y+h/2)*52))
    for o in objs:
        o.location=(o.location-(lo+hi)/2)*scale+center
        o.scale*=scale
    print('RENDER',k,*(round(q*scale) for q in (hi-lo)),flush=True)
bpy.ops.object.camera_add(location=(26*W,-1400,-26*H),rotation=(radians(90),0,0))
scene.camera=bpy.context.object
scene.camera.data.type='ORTHO'
scene.camera.data.ortho_scale=52*max(W,H)
scene.camera.data.clip_end=3000
density=3
scene.render.resolution_x=52*W*density
scene.render.resolution_y=52*H*density
scene.render.filepath=str(OUT/('Badges.png' if small else 'Inventory.png'))
scene.render.use_freestyle=True
# Contour weight is common to all tools, regardless of their cell count.
lines=bpy.context.view_layer.freestyle_settings.linesets
line=lines[0] if lines else lines.new('Ink')
line.select_crease=False
if tailoring:
    # Keep the silhouette at the usual weight without painting over the
    # millimetre-scale embroidered motifs and lantern rails on the inside.
    line.select_silhouette=False
    line.select_external_contour=True
    line.select_border=False
if line.linestyle is None: line.linestyle=bpy.data.linestyles.new("Contour")
line.linestyle.color=(.065,.031,.026)
line.linestyle.thickness=density*.92
(OUT/('badges.json' if small else 'rects.json')).write_text(json.dumps(rects))
bpy.ops.render.render(write_still=True)
