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

def button(name, parent, title, size, pos, tint=paper, font=18):
    n, identifier, label = b.button(name, parent, size, pos, title)
    n['tr'].update(m_AnchorMin=vec(.5, .5), m_AnchorMax=vec(.5, .5), m_Pivot=vec(.5, .5),
                   m_AnchoredPosition=vec(*pos))
    bubble_image(n, tint)
    set_text_color(label, ink, font)
    label_node = next(v for c, i, k, v, st in b.docs if k == 'RectTransform' and
                      v.get('m_GameObject', {}).get('fileID') == data(label)['m_GameObject']['fileID'])
    label_node.update(m_AnchorMin=vec(0, 0), m_AnchorMax=vec(1, 1),
                      m_Pivot=vec(.5, .5), m_AnchoredPosition=vec(0, 0), m_SizeDelta=vec(-8, -4))
    return identifier, label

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

# Cloud layout is transparent, with actual world camera visible everywhere.
cloud = full('Cloud editor', root, active=0)
heading = text('Cloud heading', cloud, '첫 생의 모습', (600, 44), (0, -30), 28, anchor=(.5, 1), bold=True)
continuity = text('Continuity', cloud, '실제 모습을 보며 원하는 외형을 선택하세요.', (720, 30), (0, -72), 17, anchor=(.5, 1))
text('Controls hint', cloud, 'WASD · 바닥 클릭으로 이동   |   우클릭 드래그 · 휠로 시점 조정',
     (900, 28), (0, 90), 16, anchor=(.5, 0))
rows = []
for part, label, initial, index, offset in [
    ('Body', '체형', '1 / 2', 0, (-235, -60)),
    ('Hair', '머리', '01 / 13', 1, (-235, 95)),
    ('Face', '얼굴', '01 / 03', 2, (235, 95))]:
    group = centered(part + ' bubble', cloud, (188, 68), offset, bg=paper)
    bubble_image(group, paper)
    text(part + ' title', group, label, (100, 28), (0, 14), 17, bold=True)
    value = text(part + ' value', group, initial, (100, 23), (0, -10), 16)
    previous, _ = button('Previous ' + part, group, '‹', (42, 46), (-66, 0), accent, 22)
    next_button, _ = button('Next ' + part, group, '›', (42, 46), (66, 0), accent, 22)
    rows.append(dict(part=index, bubble=ref(group['t']), value=ref(value),
                     previous=ref(previous), next=ref(next_button)))

actions = centered('Action buttons', cloud, (558, 56), (0, 42), anchor=(.5, 0))
reset, _ = button('Reset look', actions, '초기 모습', (126, 46), (-206, 0))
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
    cloudPanel=ref(cloud['t']), heading=ref(heading), continuity=ref(continuity), selectors=rows,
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
print(f'Authored UI-only creator with {len(b.docs)} layout records, menu identity and 3 cloud selectors.')
