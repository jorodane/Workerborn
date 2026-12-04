"""Explicitly author the creator's UI-only scene; no render texture or preview rig."""
from pathlib import Path
import re
from author_ui_prefabs import UIBuilder, UI
from unity_yaml import ROOT, BASE, Flow, ref, vec, color, assetref, dump, HEADER, common
from unity_asset_geometry import documents
from resolve_owned_prefabs import body

path = ROOT / BASE / 'Scenes/CharacterCreation.unity'
source = path.read_text()
old = documents(path)
b = UIBuilder()
b.n = 4500000
paper = (1, .98, .92, 1)
ink = (.09, .17, .22, 1)
accent = (.83, .93, .96, 1)
bubble_sprite = assetref(BASE / 'UI/Icons/ReplyBubble.png', 21300000)

def data(identifier):
    return next(v for c, i, k, v, st in b.docs if i == identifier)

def inline_refs(value):
    if isinstance(value, dict):
        mapped = {k: inline_refs(v) for k, v in value.items()}
        return Flow(mapped) if 'fileID' in mapped else mapped
    if isinstance(value, list):
        return [inline_refs(v) for v in value]
    return value

def copy_component(node, row):
    fields = {k: inline_refs(v) for k, v in body(row).items()
              if k not in common() and k != 'm_GameObject'}
    return b.component(node, row['_class'], next(k for k in row if not k.startswith('_')), fields)

def centered(name, parent, size, pos=(0, 0), bg=None, anchor=(.5, .5)):
    return b.ui(name, parent, size, pos, anchor, (.5, .5), bg)

def full(name, parent, bg=None, active=1):
    n = centered(name, parent, (0, 0), bg=bg)
    n['g']['m_IsActive'] = active
    n['tr'].update(m_AnchorMin=vec(0, 0), m_AnchorMax=vec(1, 1), m_SizeDelta=vec(0, 0))
    return n

def text(name, parent, content, size, pos, font=20, tint=ink, anchor=(.5, .5), bold=False):
    n, identifier = b.text(name, parent, content, size, pos, font, tint, 4, anchor, (.5, .5))
    if bold:
        data(identifier)['m_fontStyle'] = 1
    return identifier

def set_text_color(identifier, tint, font=None):
    fields = data(identifier)
    fields['m_Color'] = color(*tint)
    fields['m_fontColor'] = color(*tint)
    fields['m_fontColor32'] = dict(serializedVersion=2, rgba=sum(round(v * 255) << (8 * i) for i, v in enumerate(tint)))
    if font:
        fields['m_fontSize'] = fields['m_fontSizeBase'] = font
    fields['m_fontStyle'] = 1

def bubble_image(node, tint, raycast=True):
    data(b.image_component(node)).update(m_Sprite=bubble_sprite, m_Type=1,
        m_Color=color(*tint), m_PixelsPerUnitMultiplier=2, m_RaycastTarget=int(raycast))

def button(name, parent, title, size, pos, tint=paper, font=18, node=False):
    n, identifier, label = b.button(name, parent, size, pos, title)
    n['tr'].update(m_AnchorMin=vec(.5, .5), m_AnchorMax=vec(.5, .5), m_Pivot=vec(.5, .5),
                   m_AnchoredPosition=vec(*pos))
    bubble_image(n, tint)
    set_text_color(label, ink, font)
    label_node = next(v for c, i, k, v, st in b.docs if k == 'RectTransform' and
                      v.get('m_GameObject', {}).get('fileID') == data(label)['m_GameObject']['fileID'])
    label_node.update(m_AnchorMin=vec(0, 0), m_AnchorMax=vec(1, 1),
                      m_Pivot=vec(.5, .5), m_AnchoredPosition=vec(0, 0), m_SizeDelta=vec(-8, -4))
    return (n, identifier, label) if node else (identifier, label)

root = centered('Character creation Canvas', None, (0, 0))
root['tr'].update(m_AnchorMin=vec(0, 0), m_AnchorMax=vec(0, 0))
for row in old:
    v = body(row)
    if row['_id'] in (4500003, 4500004, 4500005):
        copy_component(root, row)
transition = b.component(root, 225, 'CanvasGroup', dict(m_Enabled=1, m_Alpha=0,
    m_Interactable=1, m_BlocksRaycasts=0, m_IgnoreParentGroups=0))

# The menu only establishes the name/portable ID. No 3D portrait is needed.
profile = full('Profile editor', root, (.08, .13, .16, 1))
card = centered('Name card', profile, (520, 326), bg=paper)
bubble_image(card, paper)
profile_heading = text('Profile heading', card, '새 캐릭터 만들기', (470, 44), (0, 116), 27, bold=True)
text('Name hint', card, '외형은 구름 위에서 운명의 인도자와 함께 정합니다.', (460, 54), (0, 66), 18)
name_node = centered('Character name', card, (414, 52), (0, 3), bg=(.14, .24, .29, 1))
name_text = text('Name text', name_node, '일꾼', (390, 48), (0, 0), 22, (1, 1, 1, 1))
events = {event: dict(m_PersistentCalls=dict(m_Calls=[])) for event in
          ('m_OnEndEdit','m_OnSubmit','m_OnSelect','m_OnDeselect','m_OnTextSelection','m_OnEndTextSelection',
           'm_OnValueChanged','m_OnTouchScreenKeyboardStatusChanged')}
name_input = b.selectable(name_node, 'TMP_InputField', b.image_component(name_node),
    m_TextViewport=ref(name_node['t']), m_TextComponent=ref(name_text), m_Text='일꾼', m_GlobalPointSize=22,
    m_GlobalFontAsset=assetref(BASE/'Fonts/WorkerbornKorean-SDF.asset'), m_CharacterLimit=32,
    m_ContentType=0, m_LineType=0, m_KeyboardType=0, m_CharacterValidation=0, m_CaretBlinkRate=.85, m_CaretWidth=2,
    m_SelectionColor=color(.36,.63,.69,.72), m_OnFocusSelectAll=1, m_ResetOnDeActivation=1,
    m_RestoreOriginalTextOnEscape=1, m_RichText=0, **events)
profile_status = text('Profile status', card, '', (460, 25), (0, -44), 15)
profile_cancel, _ = button('Cancel name', card, '돌아가기', (188, 48), (-106, -104))
profile_confirm, profile_confirm_label = button('Save name', card, '생성하기', (188, 48), (106, -104), accent)

# Fixed side panels. The centre remains the real character and camera.
cloud = full('Cloud editor', root, active=0)
heading = text('Cloud heading', cloud, '첫 생의 모습', (600, 44), (0, -25), 28, anchor=(.5, 1), bold=True)
continuity = text('Continuity', cloud, '실제 모습을 보며 원하는 외형을 선택하세요.', (790, 30), (0, -64), 17, anchor=(.5, 1))
tabs_root = centered('Appearance tabs', cloud, (590, 42), (0, -108), anchor=(.5, 1))
text('Controls hint', cloud, '좌클릭 · 우클릭 드래그로 회전   |   휠로 확대 / 축소',
     (720, 28), (0, 90), 16, anchor=(.5, 0))
choices, sliders, pages = [], [], []
face_left = [('EyeSize','눈 크기',8), ('EyeSpacing','눈 간격',9), ('EyeHeight','눈 높이',10), ('NoseHeight','코 높이',11)]
face_right = [('NoseWidth','코 너비',12), ('MouthSize','입 크기',13), ('JawWidth','턱 너비',14), ('ChinLength','턱 길이',15)]
body_left = [('Height','키',16), ('Shoulders','어깨 너비',17), ('Arms','팔 비율',18)]
body_right = [('Waist','허리 너비',21), ('Hips','골반 너비',22), ('Abdomen','배 볼륨',23), ('Bust','가슴 크기',24)]
art = BASE/'Resources/P09Previews'

def raw(name,parent,size,pos,texture,raycast=False):
    n,i=b.raw(name,parent,size,pos)
    n['tr'].update(m_AnchorMin=vec(.5,.5),m_AnchorMax=vec(.5,.5),m_Pivot=vec(.5,.5),m_AnchoredPosition=vec(*pos))
    data(i).update(m_Texture=assetref(art/(texture+'.png'),2800000),m_RaycastTarget=int(raycast))
    return n,i

def choice(parent,part,index,value,label,size,pos,texture=None):
    n,btn,caption=button(f'{part} {value}',parent,label,size,pos,font=13 if texture else 18,node=True)
    preview=0
    if texture:
        side=min(size[0]-8,size[1]-17)
        _,preview=raw('Preview',n,(side,side),(0,7),texture)
        label_node=next(v for c,i,k,v,st in b.docs if k=='RectTransform' and
                    v.get('m_GameObject',{}).get('fileID')==data(caption)['m_GameObject']['fileID'])
        label_node.update(m_AnchorMin=vec(.5,0),m_AnchorMax=vec(.5,0),m_Pivot=vec(.5,0),
                          m_AnchoredPosition=vec(0,1),m_SizeDelta=vec(size[0]-4,17))
    component=b.script(n,'UI/AppearanceChoiceCell.cs',part=index,value=value,button=ref(btn),preview=ref(preview))
    choices.append(ref(component))

def numeric_input(parent,part):
    n=centered(part+' number',parent,(56,25),(122,19),bg=accent)
    bubble_image(n,accent)
    number_text=text('Number',n,'0',(52,23),(0,0),16,bold=True)
    events={name:dict(m_PersistentCalls=dict(m_Calls=[])) for name in
            ('m_OnEndEdit','m_OnSubmit','m_OnSelect','m_OnDeselect','m_OnTextSelection','m_OnEndTextSelection','m_OnValueChanged','m_OnTouchScreenKeyboardStatusChanged')}
    i=b.selectable(n,'TMP_InputField',b.image_component(n),m_TextViewport=ref(n['t']),m_TextComponent=ref(number_text),
       m_Text='0',m_GlobalPointSize=16,m_GlobalFontAsset=assetref(BASE/'Fonts/WorkerbornKorean-SDF.asset'),
       m_CharacterLimit=4,m_ContentType=2,m_LineType=0,m_KeyboardType=4,m_CharacterValidation=2,
       m_CaretBlinkRate=.85,m_CaretWidth=2,m_SelectionColor=color(.36,.63,.69,.72),
       m_OnFocusSelectAll=1,m_ResetOnDeActivation=1,m_RestoreOriginalTextOnEscape=1,m_RichText=0,**events)
    data(i)['m_Navigation']['m_Mode']=0
    return i

def slider_row(parent,part,label,index,pos,lo=-100,hi=100):
    group=centered(part+' bubble',parent,(316,76),pos,bg=paper)
    bubble_image(group,paper)
    text(part+' title',group,label,(154,24),(-72,19),17,bold=True)
    reset_value,_=button('Reset '+part+' value',group,'기본',(52,25),(62,19),paper,14)
    number=numeric_input(group,part)
    decrease_node,decrease,_=button('Decrease '+part,group,'‹',(36,30),(-136,-16),accent,22,node=True)
    increase_node,increase,_=button('Increase '+part,group,'›',(36,30),(136,-16),accent,22,node=True)
    for n in (decrease_node,increase_node):
        b.script(n,'UI/AppearanceStepButton.cs')
    slider=centered(part+' slider',group,(226,28),(0,-16),bg=(.22,.31,.34,.32))
    track=centered('Track',slider,(213,7),(0,0),bg=(.24,.34,.38,1))
    data(b.image_component(track))['m_RaycastTarget']=0
    fill=centered('Fill',track,(0,0),bg=(.37,.68,.72,1),anchor=(0,.5))
    fill['tr'].update(m_AnchorMin=vec(0,0),m_AnchorMax=vec(.5 if lo<0 else 1,1),m_Pivot=vec(0,.5),m_SizeDelta=vec(0,0))
    data(b.image_component(fill))['m_RaycastTarget']=0
    area=centered('Handle area',slider,(208,24))
    handle=centered('Handle',area,(20,24),bg=paper)
    bubble_image(handle,paper)
    identifier=b.selectable(slider,'Slider',b.image_component(handle),m_FillRect=ref(fill['t']),m_HandleRect=ref(handle['t']),
        m_Direction=0,m_MinValue=lo,m_MaxValue=hi,m_WholeNumbers=1,m_Value=0 if lo<0 else hi,
        m_OnValueChanged=dict(m_PersistentCalls=dict(m_Calls=[])))
    data(identifier)['m_Navigation']['m_Mode']=0
    control=b.script(group,'UI/AppearanceSliderView.cs',slider=ref(identifier),number=ref(number),
                     decrease=ref(decrease),increase=ref(increase),reset=ref(reset_value))
    if index is not None:sliders.append(dict(part=index,control=ref(control)))
    return control

for category,title,idx in [('Basic','기본',0),('Face','얼굴',1),('Body','신체',2),('Color','색상',3)]:
    tab,_=button(category+' tab',tabs_root,title,(138,38),((idx-1.5)*148,0),accent if idx==0 else paper)
    page=full(category+' page',cloud,active=int(idx==0))
    left=centered(category+' left',page,(320,460),(174,-17),anchor=(0,.5))
    width=380 if category=='Color' else 320
    right=centered(category+' right',page,(width,460),(-width/2-14,-17),anchor=(1,.5))
    tab_reset,_=button('Reset '+category,right,'이 탭 초기화',(138,32),(width/2-71,211),paper,15)
    pages.append(dict(category=idx,page=ref(page['go']),button=ref(tab),reset=ref(tab_reset),left=ref(left['t']),right=ref(right['t'])))
    if category=='Basic':
        text('Body type title',left,'체형',(200,24),(0,204),18,bold=True)
        choice(left,'Body',0,0,'타입 1',(146,34),(-77,169))
        choice(left,'Body',0,1,'타입 2',(146,34),(77,169))
        text('Hair title',left,'머리',(250,24),(0,130),18,bold=True)
        for i in range(13):
            choice(left,'Hair',1,i+1,f'{i+1:02}',(74,76),((i%4-1.5)*78,88-(i//4)*78),'Hair')
        beard=centered('Beard bubble',left,(316,43),(0,-206),bg=paper)
        bubble_image(beard,paper)
        text('Beard title',beard,'수염',(90,22),(-63,0),16,bold=True)
        beard_value=text('Beard value',beard,'해당 없음',(118,23),(20,0),16)
        prev_beard,_=button('Previous Beard',beard,'‹',(36,32),(-136,0),accent,22)
        next_beard,_=button('Next Beard',beard,'›',(36,32),(136,0),accent,22)
        text('Face title',right,'얼굴',(240,26),(0,164),18,bold=True)
        for i in range(3):
            choice(right,'Face',2,i+1,f'{i+1:02}',(94,104),((i-1)*100,102),'Faces')
        text('Expression title',right,'평소 표정',(270,26),(0,32),18,bold=True)
        expression_labels=['기본','미소','즐거움','또렷함','새침함','슬픔','놀람','화남','아픔','난처함']
        for i,label in enumerate(expression_labels):
            choice(right,'Expression',6,i,label,(60,72),((i%5-2)*64,-21-(i//5)*78),'Faces')
    elif category in ('Face','Body'):
        groups=(face_left,face_right) if category=='Face' else (body_left,body_right)
        for parent,entries in zip((left,right),groups):
            for i,(part,label,index) in enumerate(entries):
                slider_row(parent,part,label,index,(0,142-i*90))
    else:
        # Keep the entire color workflow on the right: part buttons, hue
        # wheel and preset chips are within reach of one another.
        text('Color parts title',right,'색상 부위',(172,25),(-100,211),18,bold=True)
        channels=[]
        for part,label,index,size,pos in [
            ('Hair','머리 1',3,(176,36),(-92,168)),
            ('HairAccent','머리 2',27,(176,36),(92,168)),
            ('Brow','눈썹',26,(118,36),(-124,126)),
            ('Eye','눈동자',4,(118,36),(0,126)),
            ('Skin','피부',5,(118,36),(124,126))]:
            n,btn,caption=button('Color '+part,right,label,size,pos,paper,16,node=True)
            label_node=next(v for c,i,k,v,st in b.docs if k=='RectTransform' and
                v.get('m_GameObject',{}).get('fileID')==data(caption)['m_GameObject']['fileID'])
            label_node.update(m_AnchoredPosition=vec(-13,0),m_SizeDelta=vec(-37,-4))
            swatch=centered('Swatch',n,(24,24),(size[0]/2-17,0),bg=accent)
            bubble_image(swatch,accent,False)
            channels.append(dict(part=index,button=ref(btn),swatch=ref(b.image_component(swatch))))
        text('Presets title',right,'색상 프리셋',(160,26),(104,86),17,bold=True)
        presets=[]
        for i in range(12):
            n,btn,_=button(f'Color preset {i+1:02}',right,'',(40,40),(104+(i%3-1)*46,51-(i//3)*43),paper,node=True)
            swatch=centered('Swatch',n,(32,32),bg=accent)
            bubble_image(swatch,accent,False)
            presets.append(dict(button=ref(btn),swatch=ref(b.image_component(swatch))))
        default_color,_=button('Default color',right,'기본 색상',(138,30),(104,-126),paper,15)
        channel_title=text('Color channel title',right,'머리 1 · 기본색',(198,26),(-84,86),16,bold=True)
        wheel_node,wheel_raw=raw('Color wheel',right,(190,190),(-84,-21),'ColorWheel',True)
        marker_node,_=raw('Wheel marker',wheel_node,(17,17),(0,0),'WheelMarker')
        wheel=b.script(wheel_node,'UI/AppearanceHueWheel.cs',wheel=ref(wheel_raw),marker=ref(marker_node['t']))
        brightness=slider_row(right,'Brightness','밝기',None,(0,-183),0,100)
        sample=centered('Current color',right,(24,24),(-160,-132),bg=accent)
        bubble_image(sample,accent,False)
        color_value=text('Color value',right,'기본 색상',(148,24),(-69,-132),15,bold=True)
        color_picker=b.script(page,'UI/AppearanceColorPickerView.cs',channels=channels,presets=presets,wheel=ref(wheel),
            brightness=ref(brightness),currentColor=ref(b.image_component(sample)),colorValue=ref(color_value),
            defaultColor=ref(default_color),channelTitle=ref(channel_title))

actions = centered('Action buttons', cloud, (558, 56), (0, 42), anchor=(.5, 0))
reset, _ = button('Reset look', actions, '전체 초기화', (126, 46), (-206, 0))
cancel, _ = button('Cancel', actions, '취소', (166, 50), (-48, 0))
confirm, _ = button('Confirm', actions, '외형 확정', (188, 50), (142, 0), accent, 20)
arrival = centered('Arrival confirmation', cloud, (468, 112), (0, 60), bg=paper, anchor=(.5, 0))
arrival['g']['m_IsActive'] = 0
bubble_image(arrival, paper)
question = text('Arrival question', arrival, '이 모습으로 환생할까요?', (440, 38), (0, 29), 20, bold=True)
keep, _ = button('Keep editing', arrival, '계속 편집', (188, 44), (-106, -27))
arrive, _ = button('Confirm arrival', arrival, '예, 진행', (188, 44), (106, -27), accent)

# Reuse the native, inactive standalone input/camera from the previous
# scene; additive calls keep the village/menu's own EventSystem and camera.
standalone_ids = set(range(4511101, 4511108))
b.script(root, 'UI/CharacterCreationView.cs',
    profilePanel=ref(profile['go']), profileHeading=ref(profile_heading), characterName=ref(name_input),
    profileConfirmLabel=ref(profile_confirm_label), profileStatus=ref(profile_status),
    profileConfirm=ref(profile_confirm), profileCancel=ref(profile_cancel),
    cloudPanel=ref(cloud['t']), heading=ref(heading), continuity=ref(continuity), choices=choices,
    beardValue=ref(beard_value), previousBeard=ref(prev_beard), nextBeard=ref(next_beard), colorPicker=ref(color_picker),
    morphSelectors=sliders, pages=pages, tabBar=ref(tabs_root['go']),
    actionButtons=ref(actions['go']), confirm=ref(confirm), cancel=ref(cancel), reset=ref(reset),
    arrivalConfirmation=ref(arrival['go']), arrivalQuestion=ref(question), confirmArrival=ref(arrive),
    keepEditing=ref(keep), transition=ref(transition), standaloneInput=ref(4511101), standaloneCamera=ref(4511105))
standalone = ''
for chunk in re.split(r'(?=^--- !u!\d+ &)', source, flags=re.M):
    match = re.match(r'^--- !u!\d+ &(\d+)', chunk)
    if match and int(match[1]) in standalone_ids:
        standalone += chunk
assert standalone.count('\n--- !u!') + 1 == len(standalone_ids)
output = HEADER + ''.join(f'--- !u!{c} &{i}\n' + dump({kind: values}) for c,i,kind,values,strip in b.docs)
output += standalone
output += '--- !u!1660057539 &9223372036854775807\n' + dump({'SceneRoots': {
    'm_ObjectHideFlags': 0, 'm_Roots': [ref(root['t']), ref(4511102), ref(4511106)]}})
path.write_text(output)
print(f'Authored UI-only creator with {len(b.docs)} layout records, menu identity and cloud appearance pages.')
