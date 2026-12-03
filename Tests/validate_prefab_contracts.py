"""Static prefab field/type contracts, kept separate from Unity import/PlayMode tests."""
from pathlib import Path
from functools import cache
import json
import re
import sys
ROOT=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'Tools'))
from unity_asset_geometry import documents,GUIDS
from resolve_owned_prefabs import body, expand
from unity_yaml import dump, color
CONTENT=ROOT/'Assets/Workerborn'
# Unity's native TagManager writes an empty string with a space after the
# list marker. A generic YAML parser still accepts a bare dash as null, but
# the Unity serializer can fail later on m_SortingLayers (not the bad slot).
tag_manager=(ROOT/'ProjectSettings/TagManager.asset').read_text()
layers=tag_manager.split('  layers:\n',1)[1].split('  m_SortingLayers:',1)[0].splitlines()
assert len(layers)==32 and all(line.startswith('  - ') for line in layers), 'TagManager: invalid native layer entry'
assert layers[8:14]==['  - VillageObstacle','  - PlayerAppearance','  - NpcPortrait',
                     '  - PointerGeometry','  - Weather Sky','  - Hover Assist']
assert '\n  -\n' not in tag_manager, 'TagManager: bare list marker is not an empty Unity string'
iris_material=documents(CONTENT/'Resources/AppearanceIris.mat')[0]['Material']
assert GUIDS[iris_material['m_Shader']['guid']]==CONTENT/'Shaders/AppearanceIris.shader'
iris_shader=(CONTENT/'Shaders/AppearanceIris.shader').read_text()
assert 'length((input.uv - .5) * _IrisGeometry.xy)' in iris_shader and 'inside * (1.0 - alpha)' in iris_shader
UI_GUIDS=json.loads((ROOT/'Tools/unity_ui_guids.json').read_text())
CLASSES={}
for path in (CONTENT/'Runtime').rglob('*.cs'):
    text=path.read_text();name=path.stem
    parent=re.search(r'\bclass\s+'+name+r'(?:\s*:\s*([\w.]+))?',text)
    if parent is None:continue
    fields=dict(re.findall(r'\[SerializeField[^\]]*\]\s*(?:\[[^\]]*\]\s*)*(?:private|protected|public)\s+([\w.<>\[\],]+)\s+(\w+)',text))
    # Convert the type/name regex to a name/type mapping.
    fields={field:type for type,field in re.findall(r'\[SerializeField[^\]]*\]\s*(?:\[[^\]]*\]\s*)*(?:private|protected|public)\s+([\w.<>\[\],]+)\s+(\w+)',text)}
    CLASSES[name]=(parent.group(1),fields,path)

def fields_for(name):
    if name not in CLASSES:return {}
    parent,fields,_=CLASSES[name];return {**fields_for(parent),**fields}
def subclass(name,parent):
    while name in CLASSES:
        if name==parent:return True
        name=CLASSES[name][0]
    return name==parent

def kind(doc):return next(k for k in doc if not k.startswith('_'))


@cache
def check_nested_file_ids(path):
    # expand() uses namespaced IDs, so it cannot detect collisions during Unity import.
    rows = documents(path)
    used = {row['_id'] for row in rows}
    assert len(used) == len(rows), f'{path.name}: duplicate serialized fileID'
    for row in rows:
        if 'PrefabInstance' not in row:
            continue
        guid = row['PrefabInstance']['m_SourcePrefab']['guid']
        source = GUIDS.get(guid)
        if source is None or not source.is_relative_to(CONTENT / 'Prefabs'):
            continue

        instance = row['_id']
        aliases = {value['m_CorrespondingSourceObject']['fileID'] for value in map(body, rows)
                   if value.get('m_PrefabInstance', {}).get('fileID') == instance
                   and value.get('m_CorrespondingSourceObject', {}).get('guid') == guid}
        for source_id in check_nested_file_ids(source):
            combined = (instance ^ source_id) & ((1 << 63) - 1)
            assert combined != 0, f'{path.name}: instance {instance} conflicts with a fileID in {source.name}'
            if source_id in aliases:
                continue  # A stripped object already has a local fileID in this asset.
            assert combined not in used, f'{path.name}: duplicate nested fileID {combined} from {source.name}'
            used.add(combined)
    return used


def validate(path):
    docs=expand(path) if path.suffix=='.prefab' else documents(path)
    objects={d['_id']:d for d in docs};checked=0
    for doc in docs:
        mono=doc.get('MonoBehaviour');script=GUIDS.get(mono.get('m_Script',{}).get('guid')) if mono else None
        if script is None or not script.is_relative_to(CONTENT/'Runtime'):continue
        name=script.stem;fields=fields_for(name)
        for field,value in mono.items():
            if field.startswith('m_'):continue
            assert field in fields,f'{path.name}: {name}.{field} is not serialized by its script'
        for field,type in fields.items():
            value=mono.get(field)
            # All UI view object references must be authored; runtime only binds data/listeners.
            optional_chrome=(name=='WorldContextView' and field in {'closeButton','dragHandle','minimizeButton','windowBody'}
                             or name=='InventoryWindowView' and field=='minimizeButton'
                             or name in {'ConversationWindowView','ShopWindowView'} and field in {'closeButton','dragHandle','minimizeButton'}
                             or name=='ItemTooltipView' and mono.get('windowId')=='tooltip' and field in {'closeButton','dragHandle','minimizeButton'}
                             or name=='PartTimeScheduleView' and mono.get('upcomingRows',0)>0 and field in {'dateLabel','previousDay','nextDay'})
            if (name.endswith('View') or name=='FrontEndMenu') and not optional_chrome and type in {'TMP_Text','TMP_InputField','Image','Button','Slider','RawImage','RectTransform','CanvasGroup','ScrollRect','GameObject','WindowDragHandle','GridLayoutGroup','UiListRow','UiItemView','VillageMapView','ShopSellTarget','UiActionView'}:
                assert value and value.get('fileID'),f'{path.name}: missing {name}.{field}'
            if not isinstance(value,dict) or not value.get('fileID'):continue
            target=None
            if value.get('guid'):
                asset=GUIDS.get(value['guid'])
                if asset and asset.suffix in ('.prefab','.asset'):
                    target=next((d for d in documents(asset)if d['_id']==value['fileID']),None)
            else:target=objects.get(value['fileID'])
            if target is None:continue # vendor import subobjects are validated by Unity/asset pointer checks
            expected={'RectTransform':'RectTransform','Transform':('Transform','RectTransform'),'GameObject':'GameObject','Camera':'Camera','Light':'Light','BoxCollider':'BoxCollider','Terrain':'Terrain','CanvasGroup':'CanvasGroup'}.get(type)
            if expected:assert kind(target)in ((expected,)if isinstance(expected,str)else expected),f'{path.name}: {name}.{field} expects {type}, got {kind(target)}'
            if type=='TMP_Text':
                assert target.get('MonoBehaviour',{}).get('m_Script',{}).get('guid')=='f4688fdb7df04437aeb418b961361dc5',f'{path.name}: {name}.{field} expects TMP_Text'
            if type in UI_GUIDS:
                assert target.get('MonoBehaviour',{}).get('m_Script',{}).get('guid')==UI_GUIDS[type],f'{path.name}: {name}.{field} expects {type}'
            if type in CLASSES:
                target_script=GUIDS.get(target.get('MonoBehaviour',{}).get('m_Script',{}).get('guid'))
                assert target_script and subclass(target_script.stem,type),f'{path.name}: {name}.{field} expects {type}'
        checked+=1
    return checked

ui = CONTENT / 'Prefabs/UI'
hud = ui / 'VillageHUD.prefab'
hud_ids = check_nested_file_ids(hud)
for prefab in sorted((CONTENT / 'Prefabs').rglob('*.prefab')):
    check_nested_file_ids(prefab)
check_nested_file_ids(CONTENT / 'Scenes/RefugeeCamp.unity')
creation_scene = CONTENT / 'Scenes/CharacterCreation.unity'
check_nested_file_ids(creation_scene)
# A generic YAML parser accepts property aliases that aren't native Unity
# object references. Reject them before treating the parsed dictionaries as
# valid scene bindings.
assert not re.search(r':\s*[&*][A-Za-z][\w]*', creation_scene.read_text()), 'CharacterCreation: non-native YAML property alias'
shared_color = color(.2, .3, .4, 1)
assert not re.search(r':\s*[&*][A-Za-z][\w]*', dump({'m_Color': shared_color, 'm_fontColor': shared_color}))

hud_guid = next(guid for guid, path in GUIDS.items() if path == hud)
scene = CONTENT / 'Scenes/VillagePrototype.unity'
hud_instances = [row['PrefabInstance'] for row in documents(scene)
                 if row.get('PrefabInstance', {}).get('m_SourcePrefab', {}).get('guid') == hud_guid]
assert hud_instances, f'{scene.name}: missing VillageHUD prefab instance'
for instance in hud_instances:
    for modification in instance['m_Modification']['m_Modifications']:
        target = modification['target']
        if target.get('guid') == hud_guid:
            assert target['fileID'] in hud_ids, f'{scene.name}: HUD override targets missing fileID {target["fileID"]}'

count=0
for path in [*(CONTENT/'Prefabs').rglob('*.prefab'),*(CONTENT/'Data').rglob('*.asset')]:count+=validate(path)
count+=validate(creation_scene)
count+=validate(CONTENT/'Scenes/MainMenu.unity')
creator_rows={row['_id']:row for row in documents(creation_scene)}
creator_doc=next(row for row in creator_rows.values()
                 if GUIDS.get(body(row).get('m_Script',{}).get('guid'))==CONTENT/'Runtime/UI/CharacterCreationView.cs')
creator=body(creator_doc)
for selector in creator['selectors']:
    assert kind(creator_rows[selector['bubble']['fileID']]) == 'RectTransform'
    assert body(creator_rows[selector['value']['fileID']])['m_Script']['guid']==UI_GUIDS['TMP_Text']
    bubble = body(creator_rows[body(creator_rows[selector['bubble']['fileID']])['m_GameObject']['fileID']])
    image = next(body(creator_rows[ref['component']['fileID']]) for ref in bubble['m_Component']
                 if body(creator_rows[ref['component']['fileID']]).get('m_Script', {}).get('guid') == UI_GUIDS['Image'])
    assert GUIDS[image['m_Sprite']['guid']] == CONTENT/'UI/Icons/ReplyBubble.png'
    for direction in ('previous','next'):
        assert body(creator_rows[selector[direction]['fileID']])['m_Script']['guid']==UI_GUIDS['Button']
assert sorted(row['part'] for row in creator['selectors'])==list(range(8))
assert sorted(row['part'] for row in creator['morphSelectors'])==list(range(8,26))
for selector in creator['morphSelectors']:
    assert kind(creator_rows[selector['bubble']['fileID']])=='RectTransform'
    assert body(creator_rows[selector['value']['fileID']])['m_Script']['guid']==UI_GUIDS['TMP_Text']
    slider=body(creator_rows[selector['slider']['fileID']])
    assert slider['m_Script']['guid']==UI_GUIDS['Slider']
    assert slider['m_WholeNumbers']==1 and slider['m_MaxValue']==100
    assert slider['m_MinValue']==(0 if selector['part']==25 else -100)
    for field in ('m_HandleRect','m_FillRect'):
        assert kind(creator_rows[slider[field]['fileID']])=='RectTransform'
    assert isinstance(slider['m_OnValueChanged']['m_PersistentCalls']['m_Calls'],list)
    assert slider['m_TargetGraphic']['fileID'] in creator_rows
assert sorted(page['category'] for page in creator['pages'])==[0,1,2]
for page in creator['pages']:
    assert body(creator_rows[page['page']['fileID']])['m_IsActive']==int(page['category']==0)
    assert body(creator_rows[page['button']['fileID']])['m_Script']['guid']==UI_GUIDS['Button']
    assert all(kind(creator_rows[page[side]['fileID']])=='RectTransform' for side in ('left','right'))
libpath=CONTENT/'Resources/P09AppearanceLibrary.asset'
library=body(documents(libpath)[0])
assert GUIDS[library['m_Script']['guid']]==CONTENT/'Runtime/Characters/P09AppearanceLibrary.cs'
assert {m['control'] for m in library['morphs'] if m['face']}==set(range(8,16))
assert {m['control'] for m in library['morphs'] if not m['face']}=={20,21,22,23}
assert len(library['expressions'])==10
for group,length,alternate in [('Hair',9,True),('Eye',5,False),('Skin',3,True)]:
    for index in range(1,length+1):
        choice=body(documents(CONTENT/f'Resources/P09Colors/{group}{index:02}.asset')[0])
        assert GUIDS[choice['m_Script']['guid']]==CONTENT/'Runtime/Characters/P09ColorChoice.cs'
        assert GUIDS[choice['standard']['guid']].suffix=='.mat'
        if alternate:
            assert GUIDS[choice['alternate']['guid']].suffix=='.mat'
        else:
            assert choice['alternate']['fileID']==0
assert {bone['name'] for bone in library['restBones']} >= {'Head','Hips','Spine','Chest','shoulder_L','shoulder_R','bust_01_L','bust_01_R'}
for field in ('standaloneInput','standaloneCamera'):
    assert body(creator_rows[creator[field]['fileID']])['m_IsActive']==0, 'Additive editing must reuse the existing input and camera.'
assert body(creator_rows[creator['profilePanel']['fileID']])['m_IsActive'] == 1
cloud = body(creator_rows[creator['cloudPanel']['fileID']])
cloud_owner = body(creator_rows[cloud['m_GameObject']['fileID']])
assert cloud_owner['m_IsActive'] == 0
assert all(body(creator_rows[ref['component']['fileID']]).get('m_Script', {}).get('guid')
           not in (UI_GUIDS['Image'], UI_GUIDS['RawImage']) for ref in cloud_owner['m_Component'])
for path in (creation_scene, CONTENT/'Scenes/MainMenu.unity'):
    for row in documents(path):
        if kind(row) == 'Camera':
            assert body(row)['m_TargetTexture']['fileID'] == 0, 'No offscreen appearance camera.'
assert not (CONTENT/'UI/CharacterCreationPortrait.rendertexture').exists()
assert body(creator_rows[creator['arrivalConfirmation']['fileID']])['m_IsActive'] == 0
transition = body(creator_rows[creator['transition']['fileID']])
assert transition['m_Alpha'] == 0 and transition['m_BlocksRaycasts'] == 0
actions = body(creator_rows[creator['actionButtons']['fileID']])
action_rect = next(body(creator_rows[ref['component']['fileID']]) for ref in actions['m_Component']
                   if kind(creator_rows[ref['component']['fileID']]) == 'RectTransform')
assert action_rect['m_AnchorMin'] == action_rect['m_AnchorMax'] == {'x': .5, 'y': 0}
assert {'component': {'fileID': creator_doc['_id']}} in body(creator_rows[creator['m_GameObject']['fileID']])['m_Component']
for row in creator_rows.values():
    value=body(row)
    if kind(row)=='GameObject':
        for component in value['m_Component']:
            assert body(creator_rows[component['component']['fileID']])['m_GameObject']['fileID']==row['_id']
    elif kind(row) in ('Transform','RectTransform'):
        for child in value['m_Children']:
            assert body(creator_rows[child['fileID']])['m_Father']['fileID']==row['_id']
    elif kind(row)=='MonoBehaviour':
        keys = list(value)
        assert keys.index('m_Enabled') < keys.index('m_EditorHideFlags') < keys.index('m_Script'), (
            f'CharacterCreation: non-native MonoBehaviour header {row["_id"]}')
        if value['m_Script']['guid']==UI_GUIDS['Button']:
            assert isinstance(value['m_OnClick']['m_PersistentCalls']['m_Calls'], list), (
                f'CharacterCreation: missing Button event {row["_id"]}')
            graphic=body(creator_rows[value['m_TargetGraphic']['fileID']])
            assert graphic['m_GameObject']==value['m_GameObject'], (
                f'CharacterCreation: incorrect Button graphic {row["_id"]}')
assert 'Assets/Workerborn/Scenes/CharacterCreation.unity' in (ROOT/'ProjectSettings/EditorBuildSettings.asset').read_text()

def local_refs(value):
    if isinstance(value,dict):
        if value.get('fileID') and not value.get('guid'):
            yield value['fileID']
        for child in value.values():
            yield from local_refs(child)
    elif isinstance(value,list):
        for child in value:
            yield from local_refs(child)

for asset in (creation_scene, ui/'MainMenu.prefab'):
    rows=documents(asset)
    ids={row['_id'] for row in rows}
    for row in rows:
        assert set(local_refs(body(row))).issubset(ids), f'{asset.name}: missing local reference in {row["_id"]}'
for child in ['VillageInteractable','HarvestableCrop','GroundPickup','MonsterInteractable','AnimalNpc','LoggingTree','VillagePlotSign','TimberPiece']:assert subclass(child,'WorldInteractable')
assert subclass('FishingWater','HarvestableCrop')
for name in ['Mira','Noah','Lena','Player']:assert (CONTENT/'Prefabs/Characters'/(name+'.prefab')).is_file()
for name in ['Board','Shrine','Monster','ForestRabbit']:assert (CONTENT/'Prefabs/Interaction'/(name+'.prefab')).is_file()
assert (CONTENT/'Prefabs/Crops/Potato.prefab').is_file()
wardrobe={'field_cap','field_coat','field_trousers','field_boots','field_gloves'}
primers={'woodcutting_primer','carving_primer','unarmed_combat_primer','egg_gathering_primer','fishing_primer',
         'harvest_acquisition_primer','lucky_bonus_primer','soul_growth_primer','critical_hit_primer','lifting_primer','throwing_primer',
         'rest_master_primer'}
assert {p.stem for p in (CONTENT/'Prefabs/Items').glob('*.prefab')}=={'GroundPickup','potato','bread','health_potion','hoe','bag','gold','egg','timber','woodcutting_axe','legend_axe','rabbit_meat','branch','fishing_rod','pond_fish','scrap_wood','pine_cone','pine_sapling','firewood','camp_rabbit_stew'} | wardrobe | primers
manifest=json.loads((ROOT/'Tools/ui-prefab-manifest.json').read_text())
for name in ['InventoryWindow','SkillsWindow','QuestWindow','QuestScrollWindow','CharacterWindow','MapWindow','PartTimeScheduleRow','ShopWindow','QuantityWindow','ConversationWindow','ConversationThought','ConversationPreview','ItemDetailWindow','MainMenu','EraWindow','SystemWindow','SettingsWindow','ServerAdminWindow','ServerAdminRosterRow','VillageChat','PlayerOverhead','PlotWindow']:
    assert name in manifest and (ROOT/manifest[name]['path']).is_file()
print(f'Validated {count} component/content contracts, typed UI bindings, complete window prefabs and shared interaction subclasses.')
