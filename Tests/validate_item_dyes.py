"""Check authored equipment bindings, mask coverage and dropped mesh geometry.

Pass the geometry JSON exported by Tools/export_item_dye_uvs.py to also check
the actual FBX UVs. The default run needs no Unity or Blender.
"""
from pathlib import Path
import sys
import json
import struct
import re
import numpy as np
from PIL import Image
ROOT=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'Tools'))
from unity_asset_geometry import documents,GUIDS
from author_item_dyes import leg_groups, native_slots

owned=ROOT/'Assets/Workerborn'
def read(p):return documents(p)[0]['MonoBehaviour']
def resolve(ptr):
    assert ptr['fileID'], ptr
    return GUIDS[ptr['guid']]
def texture(path):
    image=Image.open(path).convert('RGBA')
    meta=Path(str(path)+'.meta').read_text()
    assert 'isReadable: 1' in meta and 'textureCompression: 0' in meta, path
    return np.asarray(image)
expected={'field_cap':1,'field_coat':2,'field_gloves':3,'field_boots':4,'field_belt':10}
assert not (owned/'Data/Items/field_trousers.asset').exists()
ids=set(expected)|{'travel_cloak','hoe','woodcutting_axe','legend_axe'}
catalogs=[{p['guid'] for p in read(owned/'Data'/f'{name}.asset')['items']} for name in ('VillageSettings','RefugeeCampSettings')]
specs={}
masks={}
def input_file(surface,field):
    path=surface.get(field+'Resource')
    return owned/'Resources'/f'{path}.png' if path else resolve(surface[field])
for name in ids:
    path=owned/'Data/Items'/f'{name}.asset'
    spec=read(path);specs[name]=spec
    g=re.search(r'^guid: (.*)',Path(str(path)+'.meta').read_text(),re.M)[1]
    assert all(g in c for c in catalogs),name
    assert spec['maxStack']==1 and spec['equipmentSlot']>0
    regions=spec['dyeRegions'];assert regions and len({r['region']['id'] for r in regions})==len(regions)
    if name=='travel_cloak':
        part=read(resolve(spec['equipmentPart']))
        assert spec['equipmentSlot']==11 and part['slot']==13
        assert part['armDrop']==71
        for key,sex in (('maleCut','M'),('femaleCut','F')):
            assert resolve(part[key])==owned/f'Models/Tailoring/travel_cloak_{sex}.asset'
        assert [r['region']['id'] for r in regions]==['fabric','trim','hardware']
        drop=documents(resolve(spec['groundPrefab']))
        assert next(d['MeshFilter']['m_Mesh'] for d in drop if 'MeshFilter' in d)==part['maleCut']
        assert next(d['MeshRenderer']['m_Materials'] for d in drop if 'MeshRenderer' in d)==part['materials']
    if name in expected:
        assert spec['equipmentSlot']==expected[name]
        part=read(resolve(spec['equipmentPart']))
        assert part['p09ArmorSet']==4
        assert part['prefab']['fileID']==0
        renderer=next(r['MeshRenderer'] for r in documents(resolve(spec['groundPrefab'])) if 'MeshRenderer' in r)
        mat=documents(resolve(renderer['m_Materials'][0]))[0]['Material']
        tex=next(e['_MainTex']['m_Texture'] for e in mat['m_SavedProperties']['m_TexEnvs'] if '_MainTex' in e)
        assert any(surface['source']==tex for region in regions for surface in region['surfaces']),name
        # Native serialized mesh: no skin vertices, single material, full UVs and bounded pickup size.
        mesh=documents(owned/'Models/EquipmentDrops'/f'{name}.asset')[0]['Mesh']
        data=mesh['m_VertexData'];raw=bytes.fromhex(data['_typelessdata'])
        assert len(raw)==data['m_DataSize']==48*data['m_VertexCount']
        verts=np.frombuffer(raw,dtype='<f4').reshape(-1,12)
        assert np.all(np.isfinite(verts))
        assert np.max(np.ptp(verts[:,:3],axis=0))<=.561 and np.min(verts[:,1])>=.024
        assert np.all(np.linalg.norm(verts[:,3:6],axis=1)>.95)
        indices=np.frombuffer(bytes.fromhex(mesh['m_IndexBuffer']),dtype='<u2')
        assert len(indices)%3==0 and np.max(indices)<len(verts)
        assert len(mesh['m_SubMeshes'])==1 and mesh['m_BindPose']==[]
    for region in regions:
        assert region['region']['material'] in (0,1,2,3)
        assert len(region['surfaces'])==(2 if name in expected else 1)
        for surface in region['surfaces']:
            source=resolve(surface['source'])
            base=input_file(surface,'readableAlbedo')
            path=input_file(surface,'mask')
            assert source.is_file() and base.is_file() and path.is_file()
            if path not in masks:masks[path]=texture(path)
            mask=masks[path][...,surface['maskChannel']]
            assert 'sRGBTexture: 0' in Path(str(path)+'.meta').read_text()
            assert tuple(Image.open(base).size)==(mask.shape[1],mask.shape[0])
            assert 'isReadable: 1' in Path(str(base)+'.meta').read_text()
            assert np.count_nonzero(mask)>5 and .03<=surface['referenceBrightness']<=1
            assert surface['maskChannel'] in range(4)
    print(name, len(regions), 'regions')

# The real inventory prefab must expose both new slots, each with an icon parent.
rows=documents(owned/'Prefabs/UI/InventoryWindow.prefab')
docs={r['_id']:r for r in rows}
assert len(docs)==len(rows)
view=next(r['MonoBehaviour'] for r in rows if 'equipmentIcons' in r.get('MonoBehaviour',{}))
ptrs=[docs[p['fileID']]['MonoBehaviour'] for p in view['equipment']]
assert {p['slot'] for p in ptrs}==set(range(1,12))
assert len(view['equipmentIcons'])==len(ptrs)==11
rects=[]
for p, icon in zip(ptrs,view['equipmentIcons']):
    go=docs[p['m_GameObject']['fileID']]['GameObject']
    # All equipment buttons share the same sliced frame, regardless of slot size.
    images = [docs[c['component']['fileID']].get('MonoBehaviour', {}) for c in go['m_Component']]
    assert [i['m_PixelsPerUnitMultiplier'] for i in images if 'm_PixelsPerUnitMultiplier' in i] == [1], go['m_Name']
    rect_id=go['m_Component'][0]['component']['fileID']
    rect=docs[rect_id]['RectTransform']
    assert docs[icon['fileID']]['RectTransform']['m_Father']['fileID']==rect_id
    assert {'fileID':rect_id} in docs[rect['m_Father']['fileID']]['RectTransform']['m_Children']
    pos=rect['m_AnchoredPosition'];size=rect['m_SizeDelta']
    box=(pos['x'],pos['y']-size['y'],pos['x']+size['x'],pos['y'])
    for b in rects:assert box[2]<=b[0] or b[2]<=box[0] or box[3]<=b[1] or b[3]<=box[1],p
    rects.append(box)
    if p['slot'] in (10,11):
        assert size=={'x':66,'y':66 if p['slot']==10 else 100}
print('11 non-overlapping equipment slots and icon bindings')

# For pants and shoes sharing the vendor atlas, selected channels must not
# overlap. Tool shaft and steel masks must also be distinct.
for path,array in masks.items():
    if 'LegRegions' in path.stem:
        assert not np.any(np.maximum(array[...,0],array[...,1])*1.0*np.maximum(array[...,2],array[...,3]))
    if path.stem.startswith(('hoe_','woodcutting_axe_')):
        assert not np.any(np.minimum(array[...,0],array[...,1]))

if len(sys.argv)>1:
    geometry=json.loads(Path(sys.argv[1]).read_text())
    for name in ids:
        if name in expected:
            piece=native_slots[name]
            for sex in ('Fem','Male'):
                tag=f'{sex}_Armor_004'
                mesh=geometry['P09_'+tag][tag+'_'+piece]
                polys=mesh['polygons']
                indices={i for i,p in enumerate(polys) if 'Armor_' in p['mat']}
                if piece=='Leg':
                    # The complete leg is worn in Feet. The leather and hardware
                    # regions advertised on this item belong to the boots.
                    _,indices=leg_groups(polys)
                for region in specs[name]['dyeRegions']:
                    surface=next(s for s in region['surfaces'] if tag in s['maskResource'])
                    mask=masks[input_file(surface,'mask')][...,surface['maskChannel']]
                    uv=np.array([np.mean(polys[i]['uv'],axis=0) for i in indices])
                    values=mask[np.clip(((1-uv[:,1])*mask.shape[0]).astype(int),0,mask.shape[0]-1),
                                np.clip((uv[:,0]*mask.shape[1]).astype(int),0,mask.shape[1]-1)]
                    # Small hardware only needs a few real faces; no advertised
                    # region may be an empty placeholder on either body type.
                    assert np.any(values>40),(name,sex,region['region']['id'])
    print('Every authored native dye region intersects the actual male/female FBX UVs.')
print('Item dye content and geometry contracts passed.')
