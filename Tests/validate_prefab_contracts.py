"""Static prefab field/type contracts, kept separate from Unity import/PlayMode tests."""
from pathlib import Path
from functools import cache
import json
import re
import sys
import yaml
ROOT=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'Tools'))
from unity_asset_geometry import documents,GUIDS
from resolve_owned_prefabs import body, expand
from unity_yaml import dump, color
CONTENT=ROOT/'Assets/Workerborn'
# The two retired character families must not be required to assemble a
# player, resident, or an existing equipment item.
assert not (ROOT/'Assets/stylizedLittleHero').exists()
assert not (ROOT/'Assets/Rukha93').exists()
assert not (CONTENT/'Data/Characters/Parts/ModularAnime2').exists()
for name in ('Player_Default','Player_P09_Trial'):
    appearance=body(documents(CONTENT/f'Data/Characters/{name}.asset')[0])
    assert appearance['useP09']==appearance['equipmentOnlyClothing']==1 and appearance['p09Look']['outfit']==0
for name in ('FieldBoots','FieldCap','FieldCoat','FieldGloves','FieldBelt'):
    part=body(documents(CONTENT/f'Data/Characters/Parts/P09/{name}.asset')[0])
    assert part['p09ArmorSet']==4 and part['prefab']['fileID']==part['femalePrefab']['fileID']==0
    if name=='FieldCap':
        assert part['hideHair']==0, 'The open brow guard must preserve the scalp and hair.'
# Every physical item, including both outfit collections, has its own
# pickup. Contracts have no physical drop. Feet owns the complete P09 leg.
catalog={p.stem for p in (CONTENT/'Data/Items').glob('*.asset')}
assert {'field_cap','field_coat','field_boots','field_gloves','field_belt','travel_cloak'} <= catalog
assert 'field_trousers' not in catalog
primers={'woodcutting_primer','carving_primer','unarmed_combat_primer','egg_gathering_primer','fishing_primer',
         'harvest_acquisition_primer','lucky_bonus_primer','soul_growth_primer','critical_hit_primer','lifting_primer','throwing_primer',
         'rest_master_primer'}
base_items={'potato','bread','health_potion','hoe','bag','gold','egg','timber','woodcutting_axe','legend_axe','rabbit_meat','branch','fishing_rod','pond_fish','scrap_wood','pine_cone','pine_sapling','firewood','camp_rabbit_stew'} | primers
assert base_items <= catalog, base_items - catalog
expected=(catalog-{'timber_contract','farm_contract'})|{'GroundPickup'}
prefabs={p.stem for p in (CONTENT/'Prefabs/Items').glob('*.prefab')}
assert prefabs==expected, prefabs ^ expected
assert 'MagicaClothV2' in json.loads((CONTENT/'Runtime/Workerborn.Runtime.asmdef').read_text())['references']
assert json.loads((ROOT/'Assets/MagicaCloth2/MagicaCloth2.asmdef').read_text())['name']=='MagicaClothV2'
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
    # Unity serializes internal fields and each name in a grouped declaration.
    declarations=re.findall(r'\[SerializeField[^\]]*\]\s*(?:\[[^\]]*\]\s*)*(?:private|protected|public|internal)\s+([\w.<>\[\],]+)\s+(\w+(?:\s*,\s*\w+)*)',text)
    fields={field.strip():kind for kind,names in declarations for field in names.split(',')}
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
                             or name=='VillageMapView' and path==ui/'MapWindow.prefab' and field in {'zoomIn','zoomOut'}
                             or name=='InventoryWindowView' and field=='minimizeButton'
                             or name in {'ConversationWindowView','ShopWindowView'} and field in {'closeButton','dragHandle','minimizeButton'}
                             or name=='ItemTooltipView' and mono.get('windowId')=='tooltip' and field in {'closeButton','dragHandle','minimizeButton'}
                             or name=='PartTimeScheduleView' and mono.get('upcomingRows',0)>0 and field in {'dateLabel','previousDay','nextDay'}
                             or name=='PartTimeScheduleView' and mono.get('upcomingRows',0)==0 and field in {'compactHeading','compactPanel'})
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
for scene_name in ('MainMenu', 'RefugeeCamp', 'VillagePrototype'):
    check_nested_file_ids(CONTENT / 'Scenes' / (scene_name + '.unity'))
creation_scene = CONTENT / 'Scenes/CharacterCreation.unity'
check_nested_file_ids(creation_scene)
# A generic YAML parser accepts property aliases that aren't native Unity
# object references. Reject them before treating the parsed dictionaries as
# valid scene bindings.
assert not re.search(r':\s*[&*][A-Za-z][\w]*', creation_scene.read_text()), 'CharacterCreation: non-native YAML property alias'
shared_color = color(.2, .3, .4, 1)
assert not re.search(r':\s*[&*][A-Za-z][\w]*', dump({'m_Color': shared_color, 'm_fontColor': shared_color}))

hud_guid = next(guid for guid, path in GUIDS.items() if path == hud)
for scene in (CONTENT/'Scenes/VillagePrototype.unity',CONTENT/'Scenes/RefugeeCamp.unity'):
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
count+=validate(CONTENT/'Resources/ClientAudio.prefab')
count+=validate(creation_scene)
count+=validate(CONTENT/'Scenes/MainMenu.unity')
menu_rows={row['_id']:row for row in documents(ui/'MainMenu.prefab')}
def menu_ref(ref):
    return body(menu_rows[ref['fileID']])
def menu_views(script):
    return [body(row) for row in menu_rows.values() if GUIDS.get(body(row).get('m_Script',{}).get('guid')) ==
            CONTENT/f'Runtime/UI/{script}.cs']
menu,=menu_views('FrontEndMenu')
assert menu_ref(menu['startPanel'])['m_IsActive']==1
skin = CONTENT / 'UI/Solbaram'
def menu_plate(graphic, sprite):
    assert GUIDS[graphic['m_Sprite']['guid']] == skin / (sprite + '.png')
    assert graphic['m_Type'] == 1 and graphic['m_PixelsPerUnitMultiplier'] == 1
for key in ('singlePlayer', 'multiplayer', 'options', 'quit', 'host', 'join'):
    action = menu_ref(menu[key])
    menu_plate(menu_ref(action['m_TargetGraphic']), 'Button')
    assert action['m_Transition'] == 2
    states = action['m_SpriteState']
    assert states['m_HighlightedSprite'] == states['m_SelectedSprite']
    assert GUIDS[states['m_SelectedSprite']['guid']] == skin / 'Brass.png'
    assert GUIDS[states['m_PressedSprite']['guid']] == skin / 'Choice.png'
assert all(menu_ref(menu[key])['m_IsActive']==0 for key in ('multiplayerPanel','roomsPanel','serverPanel','quitPanel'))
assert '게임을 종료' in menu_ref(menu['quitQuestion'])['m_text']
for key in ('confirmQuit', 'cancelQuit'):
    assert 'm_OnClick' in menu_ref(menu[key])
# Journal and confirmation art is loaded by sprite name. Each function has a distinct cell.
illustrations=set()
for resource,width,height,columns,names in [
    ('JournalScenes',1536,1024,2,['Training','Supplies','Trail','Moon','Kitchen','Village','Camp','Tools']),
    ('MultiplayerScenes',1536,1024,1,['Council','Dawn']),
    ('MenuScenes',1536,1024,2,['Gameplay','Accessibility','Language','Milestone','LoadGame','QuitGame','OpenRoom','ReturnToTitle']),
    ('AdministrationScenes',1774,887,2,['Ban','Unban','GrantOperator','RevokeOperator','DeleteCharacter','StopServer']),
]:
    atlas=CONTENT/'Resources'/(resource+'.png')
    sheet=yaml.safe_load(Path(str(atlas)+'.meta').read_text())['TextureImporter']
    assert atlas.read_bytes()[16:24] == width.to_bytes(4,'big') + height.to_bytes(4,'big')
    assert sheet['spriteMode']==2 and sheet['nPOTScale']==0
    sprites=sheet['spriteSheet']['sprites']
    assert [sprite['name'] for sprite in sprites] == names
    assert illustrations.isdisjoint(names)
    illustrations.update(names)
    assert len({sprite['internalID'] for sprite in sprites}) == len(names)
    rows=len(names)//columns
    w,h=width//columns,height//rows
    for i,sprite in enumerate(sprites):
        assert sheet['spriteSheet']['nameFileIdTable'][sprite['name']] == sprite['internalID']
        assert [sprite['rect'][key] for key in ('x','y','width','height')] == [4+i%columns*w,4+(rows-1-i//columns)*h,w-8,h-8]
prefs_path = ui/'Preferences.prefab'
assert GUIDS[menu['preferences']['guid']] == prefs_path
preferences = {row['_id']:body(row) for row in documents(prefs_path)}
panel = preferences[menu['preferences']['fileID']]
assert len(panel['categories'])==6
assert GUIDS[panel['activeChoice']['guid']] == skin / 'Brass.png'
for category in panel['categories']:
    button = preferences[category['fileID']]
    menu_plate(preferences[button['m_TargetGraphic']['fileID']], 'Button')
assert GUIDS[panel['actions']['guid']]==CONTENT/'Input/Workerborn.inputactions'
assert all(preferences[panel['template']['fileID']][name]['fileID'] for name in ('first','second','decrease','increase','value'))
for window,width in [('SystemWindow',216),('SettingsWindow',686),('ServerAdminWindow',940),('EraWindow',940)]:
    parts={row['_id']:body(row) for row in documents(ui/(window+'.prefab'))}
    root,=[part for part in parts.values() if part.get('m_Father',{}).get('fileID')==0]
    assert root['m_SizeDelta']=={'x':width,'y':574}
    view,=[part for part in parts.values() if 'windowId' in part]
    if window == 'SystemWindow':
        for key in ('save','load','quit','title','confirmLoad','cancelLoad'):
            assert 'm_OnClick' in parts[view[key]['fileID']]
        assert not parts[view['loadConfirmation']['fileID']]['m_IsActive']
        assert '불러오시겠습니까' in parts[view['loadQuestion']['fileID']]['m_text']
    elif window == 'ServerAdminWindow':
        assert 'confirmation' not in view  # uses the shared journal modal
        assert GUIDS[view['rosterRow']['guid']] == ui/'ServerAdminRosterRow.prefab'
        for key in ('save','stop','era','applyLimit','delete'):
            assert 'm_OnClick' in parts[view[key]['fileID']]
    elif window == 'EraWindow':
        for key in ('vote','participate','announce','cancel','applyCharacterLimit'):
            assert 'm_OnClick' in parts[view[key]['fileID']]
    else:
        assert view['preferences']==menu['preferences']
        holder=parts[view['holder']['fileID']]
        assert holder['m_SizeDelta']=={'x':668,'y':460}
setup,=menu_views('LaunchSetupView')
assert setup['activeChoice'] == panel['activeChoice']
for key in ('worldPanel', 'characterPanel', 'hostOptions', 'destinationPanel'):
    panel_images = [menu_ref(c['component']) for c in menu_ref(setup[key])['m_Component']]
    menu_plate(next(c for c in panel_images if 'm_Sprite' in c), 'Highlands')
assert all(setup[name]['fileID'] for name in ('deleteWorld','deleteCharacter','cancelRemoval','confirmRemoval'))
assert not menu_ref(setup['removalPanel'])['m_IsActive']
assert any(menu_ref(graphic['m_GameObject'])['m_Name']=='Portrait' and graphic['m_Texture']['fileID']
           for row in menu_rows.values() if 'm_Texture' in (graphic := body(row)))
assert len(menu_views('TitleListView'))==3
for view in menu_views('TitleListView'):
    assert menu_ref(menu_ref(view['template'])['m_GameObject'])['m_IsActive']==0
for row in menu_rows.values():
    graphic=body(row)
    if 'm_RaycastTarget' in graphic:
        owner=menu_ref(graphic['m_GameObject'])
        assert any('CanvasRenderer' in menu_rows[c['component']['fileID']] for c in owner['m_Component']),owner['m_Name']
forest,=[body(row) for row in documents(CONTENT/'Scenes/MainMenu.unity')
         if GUIDS.get(body(row).get('m_Script',{}).get('guid'))==CONTENT/'Runtime/UI/TitleForest.cs']
assert all(forest[key]['fileID'] for key in fields_for('TitleForest'))
assert len({forest[key]['fileID'] for key in ('hearth','workshop','camp')})==3
hud_rows={row['_id']:body(row) for row in expand(hud)}
# A title takes the flexible column. Every action belongs to the same row, including zoom.
header_path=ui/'HudPanelHeader.prefab'
headers=[row['PrefabInstance'] for row in documents(hud) if 'PrefabInstance' in row
         and GUIDS[row['PrefabInstance']['m_SourcePrefab']['guid']]==header_path]
expected_rows={
    'Character status':['Character name','Skills button','Character button'],
    'Mini map':['Village name','Minimap zoom out','Minimap zoom in','Map button'],
    'Quest progress':['Quest progress title','Quest button'],
    'Clock and date':['Clock'],
    'Upcoming jobs':['Schedule heading'],
}
def hud_ref(link):return hud_rows[link['fileID']]
for instance in headers:
    parent=hud_ref(instance['m_Modification']['m_TransformParent'])
    owner=hud_ref(parent['m_GameObject'])
    name=owner['m_Name']
    header=hud_ref(parent['m_Children'][0])
    assert hud_ref(header['m_GameObject'])['m_Name']=='Header'
    assert [hud_ref(hud_ref(child)['m_GameObject'])['m_Name'] for child in header['m_Children']]==expected_rows.pop(name),name
    panel,=[hud_ref(c['component']) for c in owner['m_Component'] if 'm_Sprite' in hud_ref(c['component'])]
    assert panel['m_Color']['a']>=.9 and panel['m_RaycastTarget']==(name not in ('Upcoming jobs','Quest progress')),name
    assert panel['m_Type']==1 and GUIDS[panel['m_Sprite']['guid']]==CONTENT/'UI/Solbaram/Highlands.png',name
assert not expected_rows,expected_rows
# Hiding the empty schedule must not hide its controller.
compact,=[row for row in hud_rows.values() if row.get('upcomingRows',0)>0]
assert compact['compactPanel']['fileID']==801040009
assert hud_ref(compact['compactHeading'])['m_Name']=='Header'
assert compact['compactHeading']!=compact['m_GameObject']
for owner in ('Health icon','Stamina icon','Fullness icon','Gold icon','Bag'):
    image,=[row for row in hud_rows.values() if 'm_Sprite' in row and
            hud_rows[row['m_GameObject']['fileID']]['m_Name']==owner]
    assert image['m_PreserveAspect'] and GUIDS[image['m_Sprite']['guid']].stem in ('Equipment','Provisions')
job_rows={row['_id']:body(row) for row in documents(ui/'PartTimeScheduleRow.prefab')}
job_view=next(row for row in job_rows.values() if GUIDS.get(row.get('m_Script',{}).get('guid'))==
              CONTENT/'Runtime/UI/PartTimeScheduleRowView.cs')
pop=job_rows[job_view['entrance']['fileID']]
assert pop['scaleOnly']==1 and pop['opacity']['fileID']==0 and pop['popScaleEasing']['m_Curve'][1]['value']>1
creator_rows={row['_id']:row for row in documents(creation_scene)}
creator_doc=next(row for row in creator_rows.values()
                 if GUIDS.get(body(row).get('m_Script',{}).get('guid'))==CONTENT/'Runtime/UI/CharacterCreationView.cs')
creator=body(creator_doc)
def creator_ref(pointer):
    return body(creator_rows[pointer['fileID']])
def creator_script(value,path):
    assert GUIDS[value['m_Script']['guid']]==CONTENT/'Runtime'/path
cells=[creator_ref(ref) for ref in creator['choices']]
assert len(cells)==28
for part,values in [(0,range(2)),(1,range(1,14)),(2,range(1,4)),(6,range(10))]:
    assert sorted(c['value'] for c in cells if c['part']==part)==list(values)
for cell in cells:
    creator_script(cell,'UI/AppearanceChoiceCell.cs')
    assert creator_ref(cell['button'])['m_Script']['guid']==UI_GUIDS['Button']
    if cell['part']==0:
        assert cell['preview']['fileID']==0
    else:
        preview=creator_ref(cell['preview'])
        assert preview['m_Script']['guid']==UI_GUIDS['RawImage'] and preview['m_RaycastTarget']==0
        expected='Hair' if cell['part']==1 else 'Faces'
        assert GUIDS[preview['m_Texture']['guid']]==CONTENT/f'Resources/P09Previews/{expected}.png'
assert sorted(row['part'] for row in creator['morphSelectors'])==list(range(8,19))+[21,22,23,24]
def check_integer_slider(pointer,minimum):
    control=creator_ref(pointer)
    creator_script(control,'UI/AppearanceSliderView.cs')
    slider=creator_ref(control['slider'])
    assert slider['m_Script']['guid']==UI_GUIDS['Slider']
    assert slider['m_WholeNumbers']==1 and slider['m_MaxValue']==100 and slider['m_MinValue']==minimum
    for field in ('m_HandleRect','m_FillRect'):
        assert kind(creator_rows[slider[field]['fileID']])=='RectTransform'
    assert isinstance(slider['m_OnValueChanged']['m_PersistentCalls']['m_Calls'],list)
    assert slider['m_TargetGraphic']['fileID'] in creator_rows
    number=creator_ref(control['number'])
    assert number['m_Script']['guid']==UI_GUIDS['TMP_InputField'] and number['m_ContentType']==2
    assert number['m_CharacterLimit']==4 and number['m_TextComponent']['fileID'] in creator_rows
    assert isinstance(number['m_OnEndEdit']['m_PersistentCalls']['m_Calls'],list)
    assert creator_ref(control['reset'])['m_Script']['guid']==UI_GUIDS['Button']
    for field in ('decrease','increase'):
        arrow=creator_ref(control[field])
        assert arrow['m_Script']['guid']==UI_GUIDS['Button']
        owner=creator_ref(arrow['m_GameObject'])
        assert any(GUIDS.get(creator_ref(c['component']).get('m_Script',{}).get('guid'))==
                   CONTENT/'Runtime/UI/AppearanceStepButton.cs' for c in owner['m_Component'])
for selector in creator['morphSelectors']:
    check_integer_slider(selector['control'],-100)
picker=creator_ref(creator['colorPicker'])
creator_script(picker,'UI/AppearanceColorPickerView.cs')
assert sorted(c['part'] for c in picker['channels'])==[3,4,5,26,27] and len(picker['presets'])==12
for entry in picker['channels']+picker['presets']:
    assert creator_ref(entry['button'])['m_Script']['guid']==UI_GUIDS['Button']
    assert creator_ref(entry['swatch'])['m_Script']['guid']==UI_GUIDS['Image']
wheel=creator_ref(picker['wheel'])
creator_script(wheel,'UI/AppearanceHueWheel.cs')
assert GUIDS[creator_ref(wheel['wheel'])['m_Texture']['guid']]==CONTENT/'Resources/P09Previews/ColorWheel.png'
check_integer_slider(picker['brightness'],0)
assert sorted(page['category'] for page in creator['pages'])==[0,1,2,3]
for page in creator['pages']:
    assert creator_ref(page['page'])['m_IsActive']==int(page['category']==0)
    for key in ('button','reset'):
        assert creator_ref(page[key])['m_Script']['guid']==UI_GUIDS['Button']
    for side,x in [('left',0),('right',1)]:
        panel=creator_ref(page[side])
        assert panel['m_AnchorMin']==panel['m_AnchorMax']=={'x':x,'y':.5}, 'Side panels must be screen-anchored'
color_page=next(page for page in creator['pages'] if page['category']==3)
assert not creator_ref(color_page['left'])['m_Children'], 'The color tab should leave the left side empty.'
def in_color_panel(component):
    owner=creator_ref(creator_ref(component)['m_GameObject'])
    transform=next(ref['component'] for ref in owner['m_Component']
                   if kind(creator_rows[ref['component']['fileID']])=='RectTransform')
    while transform['fileID']:
        if transform==color_page['right']:
            return True
        transform=creator_ref(transform)['m_Father']
    return False
for entry in picker['channels']+picker['presets']:
    assert in_color_panel(entry['button']) and in_color_panel(entry['swatch'])
for field in ('wheel','brightness','currentColor','colorValue','defaultColor','channelTitle'):
    assert in_color_panel(picker[field]), f'{field} belongs in the consolidated right-hand color panel.'
# Preview and tint images are independently authored, not renderer assets
# mutated by a colour edit or an offscreen camera.
for name in ('Hair','Hair10','HairGradient','Hair10Gradient','Hair10Reflection','Eye','SkinFemale','SkinMale','BrowFemale','BrowMale'):
    assert (CONTENT/f'Resources/P09Tints/{name}.png').is_file()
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
    assert body(creator_rows[creator[field]['fileID']])['m_IsActive']==0, 'Cloud editing starts with the existing input and camera.'
profile_stage = creator_ref(creator['profileStage'])
assert profile_stage['m_IsActive'] == 0, 'The profile actor must stay inactive during cloud editing.'
stage_components = {GUIDS.get(component.get('m_Script', {}).get('guid')): component
                    for component in (creator_ref(ref['component']) for ref in profile_stage['m_Component'])}
actor = stage_components[CONTENT / 'Runtime/Characters/CharacterActor.cs']
assert actor['appearance']['fileID'] == actor['playerSettings']['fileID'] == 0
startup = body(documents(CONTENT / 'Resources/VillageStartup.asset')[0])
player_settings = body(documents(GUIDS[startup['playerSettings']['guid']])[0])
player_definition = GUIDS[player_settings['player']['guid']]
assert player_definition == CONTENT / 'Data/Characters/Player_Default.asset'
player_look = body(documents(player_definition)[0])
assert GUIDS[player_look['m_Script']['guid']] == CONTENT / 'Runtime/Characters/CharacterDefinition.cs'
assert player_look['basePrefab']['fileID'] and player_look['idle']['fileID']
assert actor['visualRoot']['fileID'] == 0, 'The profile stage assembles its rig from the player appearance.'
assert CONTENT / 'Runtime/WorkerAnimation.cs' in stage_components
assert CONTENT / 'Runtime/HarvestWorker.cs' not in stage_components
assert all(GUIDS.get(value.get('m_Script', {}).get('guid')) != CONTENT / 'Runtime/Village/VillagePrototype.cs'
           for value in map(body, creator_rows.values())), 'Character creation must not initialize a village scene.'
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
    elif kind(row) in ('Transform','RectTransform') and 'm_Children' in value:
        for child in value['m_Children']:
            child_transform = creator_ref(child)
            if 'm_Father' in child_transform:
                assert child_transform['m_Father']['fileID'] == row['_id']
            else:
                instance = creator_ref(child_transform['m_PrefabInstance'])
                assert instance['m_Modification']['m_TransformParent']['fileID'] == row['_id']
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
manifest=json.loads((ROOT/'Tools/ui-prefab-manifest.json').read_text())
for name in ['InventoryWindow','SkillsWindow','QuestWindow','QuestScrollWindow','CharacterWindow','MapWindow','PartTimeScheduleRow','ShopWindow','QuantityWindow','ConversationWindow','ConversationThought','ConversationPreview','ItemDetailWindow','MainMenu','EraWindow','SystemWindow','SettingsWindow','ServerAdminWindow','ServerAdminRosterRow','VillageChat','PlayerOverhead','PlotWindow']:
    assert name in manifest and (ROOT/manifest[name]['path']).is_file()
print(f'Validated {count} component/content contracts, typed UI bindings, complete window prefabs and shared interaction subclasses.')
