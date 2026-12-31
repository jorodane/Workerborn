"""Bake the village wardrobe using the measurements from fit_residents.py.
Run from the project root with Blender, NumPy, SciPy, Pillow and PyYAML installed:
    blender -b --python-exit-code 1 -P Tools/fit_residents.py -- /tmp/fit.json
    python Tools/author_residents.py /tmp/fit.json
    blender -b --python-exit-code 1 -P Tools/render_inventory.py -- /tmp/wardrobe --tailoring
    blender -b --python-exit-code 1 -P Tools/render_inventory.py -- /tmp/wardrobe --tailoring --badges
    python Tools/import_inventory.py /tmp/wardrobe --tailoring
Repeat the last three commands with --tailoring --female and a different output
directory for the other cut. Each sheet fits under the Unity 2048px limit.
Repeat the last three commands with --majungbul in place of --tailoring
for the hill shop's sheets. Their sprite indices are independent.

For a fitting pass, use --mesh --only followed by item IDs to rebuild both
cuts and their drop placements. Use --majung-weave for a change to the hill
shop's cloth. After regenerating the affected sheets, run
    python Tools/test_resident_patterns.py

The mesh's first UV channel is the textile sheet. The second and third
store four influences and their bone ordinals for runtime skin binding.
"""
import json
import math
import re
import struct
import sys
import uuid
import zlib
from pathlib import Path

import numpy as np
import yaml
from resident_patterns import Pattern, Tailor, SETS, SLOTS, EXTRAS
import majungbul
from textiles import maps, REGIONS, pigment_groups, lay_grain

A = Path(__file__).resolve().parents[1]/'Assets/Workerborn'
M = A/'Models/Tailoring'
T = A/'Materials/Tailoring'
P = A/'Data/Characters/Parts/Tailoring'
F = A/'Materials/Features'
body = json.loads(Path(sys.argv[1]).read_text())


def meta(p):
    return Path(str(p)+'.meta')


def guid(p):
    if meta(p).exists():
        return re.search('^guid: (.+)',meta(p).read_text(),re.M)[1]
    return uuid.uuid5(uuid.NAMESPACE_URL,'workerborn/'+p.relative_to(A).as_posix()).hex


def header(p):
    return f'fileFormatVersion: 2\nguid: {guid(p)}\n'


def native(p, text, file_id=11400000):
    # A stopped bake must leave the previous Unity mesh readable.
    pending = p.with_name(f'.{p.name}.{uuid.uuid4().hex}.tmp')
    try:
        pending.write_text(re.sub(r'[ \t]+$', '', text, flags=re.M))
        pending.replace(p)
    finally:
        pending.unlink(missing_ok=True)
    meta(p).write_text(header(p)+f'NativeFormatImporter:\n  externalObjects: {{}}\n  mainObjectFileID: {file_id}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n')


def ref(p, file_id=11400000, kind=2):
    return f'{{fileID: {file_id}, guid: {guid(p)}, type: {kind}}}'


for folder in [M,T,P,F]:
    folder.mkdir(exist_ok=True)
    meta(folder).write_text(header(folder)+'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n')


def texture(path, pixels, feature=False):
    h,w,c = pixels.shape
    def chunk(key,payload):
        return struct.pack('>I',len(payload))+key+payload+struct.pack('>I',zlib.crc32(key+payload))
    scan = b''.join(b'\0'+r.tobytes() for r in np.clip(pixels,0,255).astype('u1'))
    path.write_bytes(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',w,h,8,6 if c==4 else 2,0,0,0))+
                     chunk(b'IDAT',zlib.compress(scan,9))+chunk(b'IEND',b''))
    settings = meta(A/'Resources/P09Tints/BrowMale.png').read_text()
    if feature:
        settings = settings.replace('textureCompression: 1','textureCompression: 0').replace('alphaIsTransparency: 0','alphaIsTransparency: 1')
    meta(path).write_text(header(path)+settings[settings.index('TextureImporter:'):])


def swatches(majung=False):
    cloth='MajungWeave' if majung else 'VillageWeave'
    for size in (2048,1024):
        for name,pixels in maps(size,majung):
            if majung and name!='VillageWeave':
                continue
            readable=size==1024
            if readable and name not in ('VillageWeave','WeaveRegions') or not readable and name=='WeaveRegions':
                continue
            filename=cloth if name=='VillageWeave' else name
            path=(A/'Resources/ItemDyes' if readable else T)/(filename+'.png')
            texture(path,pixels)
            settings=meta(path).read_text()
            if name!='VillageWeave':
                settings=settings.replace('sRGBTexture: 1','sRGBTexture: 0')
            if name=='WeaveNormal':
                settings=settings.replace('textureType: 0','textureType: 1')
            if readable:
                settings=settings.replace('isReadable: 0','isReadable: 1').replace('textureCompression: 1','textureCompression: 0')
                settings=settings.replace('enableMipMap: 1','enableMipMap: 0')
            meta(path).write_text(settings)
    mat=(A.parent/'P09_Modular_Humanoid/Model_DATA/Materials/Armor/P09_Male_Armor_010.mat').read_text()
    mat=mat.replace('P09_Male_Armor_010',cloth)
    def assign(match):
        prop=match[2]
        if prop=='MatCapTex':return match[0]
        atlas={'BaseMap':cloth,'MainTex':cloth,'BaseColorMap':cloth,
               'BumpMap':'WeaveNormal','MetallicGlossMap':'WeaveMetal','MatCapBlendMask':'WeaveMetal',
               'ReflectionColorTex':'WeaveMetal','RimColorTex':'WeaveMetal'}.get(prop)
        return match[1]+(ref(T/(atlas+'.png'),2800000,3) if atlas else '{fileID: 0}')
    mat=re.sub(r'(- _(\w+):\n        m_Texture: )\{fileID: [^}]+\}',assign,mat)
    mat=mat.replace('_Cull: 2','_Cull: 0')
    for key,value in (('BumpScale',.62),('Metallic',.69),('MatCapBlend',.44),('Smoothness',.39)):
        mat=re.sub('(- _'+key+': ).*',lambda m:m[1]+str(value),mat)
    native(T/(cloth+'.mat'),mat,2100000)


def save_mesh(p,cloth,bones):
    # Blender right / forward / up to the canonical left-handed P09 bind frame.
    pos=cloth.p[:,[0,2,1]]*[-1,1,1]
    norm=cloth.normals[:,[0,2,1]]*[-1,1,1]
    indices=np.array([bones.index(b) for b in cloth.bones])[cloth.ids]
    data=np.column_stack([pos,norm,cloth.uv,cloth.weights,indices]).astype('<f4')
    assert data.shape == (len(pos), 16) and np.isfinite(data).all(), p
    assert np.allclose(data[:, 8:12].sum(axis=1), 1.) and np.min(data[:, 8:12]) >= 0, p
    assert (0 <= cloth.faces.min() <= cloth.faces.max() < len(pos) <= 65535), p
    template=(A/'Models/EquipmentDrops/field_coat.asset').read_text()
    lo,hi=pos.min(axis=0),pos.max(axis=0)
    def xyz(v):
        return '{x: %.8f, y: %.8f, z: %.8f}'%tuple(v)
    for key,value in [('m_Name',p.stem),('indexCount',cloth.faces.size),('vertexCount',len(pos)),
                      ('m_VertexCount',len(pos)),('m_DataSize',data.nbytes),('m_Center',xyz((lo+hi)/2)),
                      ('m_Extent',xyz((hi-lo)/2)),('m_IndexBuffer',cloth.faces[:,::-1].astype('<u2').tobytes().hex()),
                      ('_typelessdata',data.tobytes().hex())]:
        template=re.sub(r'(\b'+key+r': ).*',lambda m:m[1]+str(value),template)
    template=template[:template.index('    m_Channels:')]+ '    m_Channels:\n'+''.join(
        f'    - stream: 0\n      offset: {o}\n      format: 0\n      dimension: {d}\n'
        for o,d in [(0,3),(12,3),(0,0),(0,0),(24,2),(32,4),(48,4)]+[(0,0)]*7)+template[template.index('    m_DataSize:'):]
    native(p,template,4300000)


def place_drop(template,mesh):
    """Lay the mesh on its back. Only adjust the visual node, keeping the
    pickup root and any authored components unchanged on a partial bake."""
    text=mesh.read_text()
    center,extent=[yaml.safe_load(re.search('m_'+key+': (.*)',text)[1]) for key in ('Center','Extent')]
    scale=.49/(2*max(extent.values()))
    head,visual=template.split('--- !u!4 &100004')
    pose=dict(Rotation='{x: -0.70710678, y: 0, z: 0, w: 0.70710678}',
              Position='{x: %.6f, y: %.6f, z: %.6f}'%(-center['x']*scale,.012+(extent['z']-center['z'])*scale,center['y']*scale),
              Scale='{x: %.6f, y: %.6f, z: %.6f}'%(scale,scale,scale))
    for key,value in pose.items():
        visual=re.sub('m_Local'+key+': .*','m_Local'+key+': '+value,visual,count=1)
    return head+'--- !u!4 &100004'+visual


channels={}


def cut():
    library = (A/'Resources/P09AppearanceLibrary.asset').read_text()
    rest = library[library.index('  restBones:'):library.index('  morphs:')]
    known = set(re.findall('^  - name: (.+)', rest, re.M))
    tailors = [Tailor(body,s) for s in (0,1)]
    items = [(i,slot,no,style+'_'+slot) for i,style in enumerate(SETS)
             for slot,no in zip(SLOTS,[8,12,11,10])]
    items.extend((j if j<3 else j-3,'hat' if j<3 else 'cape',5 if j<3 else 13,name) for j,name in enumerate(EXTRAS))
    items.extend((7+j//4,SLOTS[j%4],(8,12,11,10)[j%4],name) for j,name in enumerate(majungbul.NAMES[:8]))
    items.extend(((7,'hat',5,'keeper_cap'),(7,'cape',13,'majung_cape')))
    for k,slot,which,name in items:
        if '--only' in sys.argv and name not in sys.argv[sys.argv.index('--only')+1:]:
            continue
        pattern = majungbul.MajungPattern if name in majungbul.NAMES else Pattern
        pieces = [tailors[s].drape(pattern(k,slot,s)) for s in (0,1)]
        for piece in pieces:
            lay_grain(piece, name in majungbul.NAMES)
        pigments=[pigment_groups(piece.uv) for piece in pieces]
        assert pigments[0]==pigments[1] and len(pigments[0])>=2, (name,pigments)
        channels[name]=sorted(pigments[0])
        if name in majungbul.NAMES:
            assert channels[name]==[i for i,v in enumerate(majungbul.LABELS[name]) if v], (name,channels[name])
        bones = sorted(set(pieces[0].bones+pieces[1].bones))
        assert set(bones) <= known, (name, set(bones)-known)
        assert not np.array_equal(pieces[0].p, pieces[1].p), name
        meshes=[M/(name+'_'+sex+'.asset') for sex in ('M','F')]
        for mesh,piece in zip(meshes,pieces):
            save_mesh(mesh,piece,bones)
        drop=A/'Prefabs/Items'/(name+'.prefab')
        if '--mesh' in sys.argv and drop.exists():
            drop.write_text(place_drop(drop.read_text(),meshes[0]))
        text=(P.parent/'P09/FieldCoat.asset').read_text().split('  materials:')[0]
        text=text.replace('m_Name: FieldCoat','m_Name: '+name).replace('  slot: 8',f'  slot: {which}')
        material='MajungWeave.mat' if name in majungbul.NAMES else 'VillageWeave.mat'
        text+='  materials:\n  - '+ref(T/material,2100000)+'\n  tint: {r: 1, g: 1, b: 1, a: 1}\n'
        if slot=='hat' and getattr(pieces[0],'trailing',False):
            text+='  tuckNape: 1\n'
        if getattr(pieces[0],'arm_drop',0):
            text+=f'  armDrop: {pieces[0].arm_drop}\n'
        if getattr(pieces[0],'wraparound',False):
            # A crossed front can pass the centre line. Keep its trim
            # attached to the correct panel even there.
            for cut,piece in zip(('male','female'),pieces):
                right,left,back=piece.front_panels
                assert right[0]==-1 and left[0]==1 and back[0]==0
                assert right[1].start==0 and right[1].stop==left[1].start
                text+=f'  {cut}PanelEnds: {{x: {right[1].stop}, y: {left[1].stop}}}\n'
        text+='  maleCut: '+ref(meshes[0],4300000)+'\n  femaleCut: '+ref(meshes[1],4300000)+'\n  cutBones:\n'
        text+=''.join('  - '+bone+'\n' for bone in bones)
        native(P/(name+'.asset'),text)


if '--majung-weave' in sys.argv or '--village-weave' in sys.argv:
    swatches('--majung-weave' in sys.argv)
    sys.exit(0)
if '--only' in sys.argv and '--mesh' not in sys.argv:
    sys.exit('--only requires --mesh')
if '--mesh' not in sys.argv:
    swatches()
    swatches(True)
cut()
if '--mesh' in sys.argv or '--sample' in sys.argv: sys.exit(0)


# Strokes are in millimetres on the front of the head. Project each stroke
# into the selected face's UV triangles, including asymmetric cheek marks.
tones = dict(Moira='ffeada', Kieran='ffdcb9', Nieve='fff0ed', Eda='fdd9b4', Rowan='ffe0bc',
             Bran='edc5ad', Doran='efc69c', Sera='fff1ee', Raon='ffdbbc', Rie='ffe2dd',
             Finn='f9d5bd', Haram='fbdaba', Isol='d9c2b8', Yeoul='fff4e6')


def pigment(name, x, z):
    out=np.zeros((len(x),4))

    def paint(dist, color, opacity=1):
        alpha = np.clip(.5-dist*1.8,0,1)*opacity
        use=alpha>0
        a=alpha[use,None]
        out[use,:3]=np.array(list(bytes.fromhex(color)))*a+out[use,:3]*(1-a)
        out[use,3]=alpha[use]+out[use,3]*(1-alpha[use])

    def spot(u,v,r=1.55,color='513439',opacity=.92):
        paint(np.hypot(x-u,z-v)-r,color,opacity)

    def line(u,v,a,b,w,c,opacity=1):
        t=np.clip(((x-u)*(a-u)+(z-v)*(b-v))/((a-u)**2+(b-v)**2),0,1)
        paint(np.hypot(x-u-t*(a-u),z-v-t*(b-v))-w*(.3+np.sin(t*math.pi)*.7),c,opacity)

    def scar(a,b,u,v):
        line(a,b,u,v,2.25,'904744',.64)
        line(a+.88,b,u+.88,v,1.05,'f5c1a1',.84)

    def freckles(seed,amount):
        rng=np.random.default_rng(seed)
        for _ in range(amount):
            spot(rng.uniform(14,46)*rng.choice([-1,1]),rng.normal(1385,3.9),
                 rng.uniform(.48,1.5),'894932',rng.uniform(.42,.84))

    if name=='Moira':
        # The unoccupied mark in Moira's head count.
        paint(abs(x+39)*1.32+abs(z-1383)-6.9,'714164')
        paint(abs(x+39)*1.32+abs(z-1383)-3.5,'efbb56')
        spot(-47,1388,1.7,'b26c31')
        spot(-32,1378,1.65,'b26c31')
    elif name=='Kieran':
        freckles(12,20)
        scar(-48,1413,-33,1377)
    elif name=='Nieve':
        # Two short notes and one long note from the kitchen window.
        for j,h in enumerate((5,5,11)):
            u=29+j*6
            line(u,1389+j*.9,u+3,1389-h+j*.9,2.2,'954146')
        spot(-27,1388)
    elif name=='Eda': freckles(90,47)
    elif name=='Rowan': scar(46,1427,31,1372)
    elif name=='Bran': spot(21,1380,2.1)
    elif name=='Doran':
        scar(-46,1397,-24,1370)
        line(-38,1381,-32,1387,1,'8e5646')
    elif name=='Sera': spot(-29,1389)
    elif name=='Raon': freckles(667,13)
    elif name=='Rie': spot(19,1362,1.45)
    elif name=='Finn':
        spot(-38,1383,1.4)
        spot(-33,1380,1.15)
    elif name=='Haram': scar(-14,1388,12,1395)
    elif name=='Isol':
        for v in [1379,1385]: line(29,v,48,v+6,1.9,'315765')
    elif name=='Yeoul':
        for i,(u,v) in enumerate([(-48,1387),(-41,1388),(-34,1385),(-27,1386),(-25,1380),(-32,1376),(-41,1379)]):
            spot(u,v,1.95 if i in (1,4) else 1.45,'364665' if i!=1 else 'ba7628')
    out[:,:3]/=np.maximum(out[:,3,None],.000001)
    return out*[[1,1,1,255]]


def face_maps():
    size=512
    charts={}
    for name,tint in tones.items():
        p=A/'Data/Characters'/(name+'.asset')
        text=p.read_text()
        look=yaml.safe_load(text.split('\n',3)[3])['MonoBehaviour']['p09Look']
        key=('Male' if look['body'] else 'Female')+'_Face_%02d'%look['face']
        if key not in charts:
            data=body[key]
            points=np.asarray(data['p'])*1000
            chart=np.zeros((size,size,2))
            for (material,*tri),uv in zip(data['f'],data['uv']):
                pts=points[tri]
                if 'Skin' not in data['m'][material] or pts[:,1].min()>-22 or pts[:,2].min()>1435 or pts[:,2].max()<1352:continue
                uv=np.array(uv)
                if uv[:,0].min()>.5 or uv[:,1].max()<.65: continue
                uv=4*uv-[.4,2.6]
                uv[:,1]=1-uv[:,1]
                uv*=size
                lo=np.floor(uv.min(axis=0)).astype(int).clip(0,size)
                high=np.ceil(uv.max(axis=0)).astype(int).clip(0,size)
                v,u=np.mgrid[lo[1]:high[1],lo[0]:high[0]]
                matrix=np.vstack((uv.T,[1,1,1]))
                if abs(np.linalg.det(matrix))<1e-7: continue
                b=np.stack([u+.5,v+.5,np.ones_like(u)],axis=-1)@np.linalg.inv(matrix).T
                inside=b.min(axis=2)>=-.00001
                chart[v[inside],u[inside]]=b[inside]@pts[:,[0,2]]
            charts[key]=chart
        chart=charts[key]
        use=chart[:,:,1]>0
        rgba=np.zeros((size,size,4))
        rgba[use]=pigment(name,*chart[use].T)
        assert np.count_nonzero(rgba[:,:,3])>12,name
        path=F/(name+'.png')
        texture(path,rgba,True)
        r,g,b=bytes.fromhex(tint)
        text=re.sub(r'^  faceDetail: .*\n','',text,flags=re.M)
        text=text[:text.index('  skinTint:')]+('  skinTint: {r: %.5f, g: %.5f, b: %.5f, a: 1}\n'%(r/255,g/255,b/255))+'  faceDetail: '+ref(path,2800000,3)+'\n'+text[text.index('  clothingTint:'):]
        p.write_text(text)


face_maps()


# Each design has its own item id. Both silhouettes, drop, thumbnail and
# full-size bag art point back to the same pattern.
garments = [
    ('밭일 끈 조끼','등판을 넉넉하게 재단하고 가슴에 가죽 끈을 엮었다.',2300),
    ('씨주머니 허리띠','비탈진 밭에서도 손이 닿도록 짧은 앞자락에 주머니를 달았다.',1400),
    ('밭일 토시','흙이 묻어도 털어 내기 쉬운 가죽 토시.',1100),
    ('밭일 바지와 장화','무릎에 여유를 둔 갈색 바지에 흙길용 장화를 맞췄다.',2200),
    ('화덕 단추 셔츠','옆으로 단추를 달고 목수건을 맨 미색 조리복.',2400),
    ('쪽빛 주방 앞치마','넓은 주머니 옆에 줄무늬 행주를 끼웠다.',1500),
    ('주방 손목싸개','그릇을 씻을 때 소매가 내려오지 않게 잡아 준다.',900),
    ('조리 바지와 단화','통이 넉넉한 바지와 오래 서 있기 편한 단화.',1800),
    ('산딸기 깃옷','흰 테를 두른 깃에 작은 푸른 단추를 달았다.',2600),
    ('겹주름 허리치마','앞단을 둥글게 올리고 금빛 마름모를 수놓은 장밋빛 겉치마.',1700),
    ('자수 손목띠','가느다란 실로 테두리를 두 번 수놓았다.',900),
    ('마실 바지와 가죽신','마을을 거닐 때 입는 먹빛 바지와 부드러운 가죽신.',2100),
    ('고갯길 덧상의','어깨에 가죽을 덧대고 가슴을 비스듬히 가로질러 띠를 둘렀다.',3200),
    ('길잡이 지도집','접은 지도와 말아 둔 종이를 따로 넣는 허리 주머니.',1800),
    ('산길 가죽 팔토시','가시덤불에 긁히는 팔뚝을 넓게 감싼다.',1400),
    ('오솔길 바지와 등산화','덧가죽을 접어 내린 등산화와 모래색 바지.',2800),
    ('경비대 찰갑','짙은 누비옷에 굽힌 쇳조각을 여러 단으로 이어 달았다.',5100),
    ('경비대 드림','움직임을 따라 벌어지는 다섯 폭의 허리 갑주.',2700),
    ('경비대 완갑','금속 띠를 두른 팔 보호구.',2500),
    ('경비대 경갑과 군화','무릎과 정강이에 보호판을 댄 바지와 두꺼운 군화.',4000),
    ('아마 끈 셔츠','목에 짧은 끈을 맨 엷은 아마포 셔츠.',1600),
    ('민가죽 허리띠','남는 끈을 고리에 끼워 늘어뜨렸다.',800),
    ('두 줄 가죽 팔찌','손목을 두 번 감고 징으로 고정한다.',600),
    ('통바지와 끈 구두','짙은 잿빛 통바지와 발목까지 묶는 구두.',1700),
    ('나무단추 모직 저고리','잔잔한 누빔 위에 고리단추를 건 겉옷.',2600),
    ('꼭두서니 허리끈','옆구리에 매듭을 지어 묶는 넓은 띠.',1050),
    ('줄무늬 손목 덮개','두 줄의 배색이 들어간 두툼한 손목 덮개.',850),
    ('무릎바지와 접은 장화','무릎 아래로 긴 양말을 받쳐 신고 장화의 윗단을 접었다.',2400),
    ('이끼빛 베레모','옆으로 살짝 기운 모직 모자에 가죽 띠를 둘렀다.',1300),
    ('보리짚 챙모자','햇볕을 가릴 만큼 넓게 짠 챙에 띠를 둘렀다.',950),
    ('술 달린 겨울모자','가느다란 술이 옆으로 늘어지는 털모자.',1450),
    ('두 겹 어깨망토','가장자리를 두 줄로 두른 짧은 어깨망토.',1950),
    ('고갯길 긴 망토','밀랍을 먹인 아마포로 지은 비옷. 넓은 후드를 등으로 넘기고 앞주머니에 두 손을 넣는다.',3600),
    ('다홍 한쪽 망토','한쪽 어깨로 길게 늘어뜨려 금속 장식으로 여민다.',2250),
    ('여행용 망토','두 어깨를 감싸고 등에서 한 폭으로 길게 흐르는 여행용 망토.',3000)]
# A label describes the cloth the player can actually point to. The
# column order follows WeaveRegions (RGBA), irrespective of worn cut.
labels = {
    'orchard_shirt': ('조끼', '소매와 깃', '여밈끈', '끈 고리'),
    'orchard_waist': ('앞자락', '가장자리', '허리띠와 주머니', '버클과 징'),
    'orchard_cuffs': (None, None, '가죽 토시', '끈 고리'),
    'orchard_boots': ('바지', '무릎 덧댐', '장화', None),
    'hearth_shirt': ('셔츠', '목수건과 깃', '단추 여밈선', '단추'),
    'hearth_waist': ('앞치마와 주머니', '행주와 끈', '허리띠', '버클과 징'),
    'hearth_cuffs': ('손목싸개', '끝단', None, None),
    'hearth_boots': ('바지', '양말', '단화', '신발 장식'),
    'village_shirt': ('깃옷', '목깃과 테두리', None, '여밈 장식'),
    'village_waist': ('겹치마', None, '허리띠와 주머니', '버클과 테두리'),
    'village_cuffs': ('손목띠', None, None, '금속 테두리'),
    'village_boots': ('바지', None, '가죽신', '신발 장식'),
    'ridge_shirt': ('덧상의', '목도리와 깃', '어깨 덧댐과 띠', '버클과 징'),
    'ridge_waist': ('옷자락', '가장자리', '지도집과 띠', '버클과 징'),
    'ridge_cuffs': (None, None, '가죽 토시', '고정 징'),
    'ridge_boots': ('바지', None, '등산화와 끈', '버클'),
    'watch_shirt': ('누비옷', '목도리와 깃', None, '찰갑과 어깨판'),
    'watch_waist': ('늘어뜨린 끈', '안쪽 띠와 테', '허리띠와 주머니', '갑주와 버클'),
    'watch_cuffs': ('안감', None, '팔목 가죽', '보호판'),
    'watch_boots': ('바지', None, '군화와 고정끈', '무릎과 정강이판'),
    'linen_shirt': ('셔츠', '깃과 안단', '여밈끈', '끈 고리'),
    'linen_waist': (None, None, '가죽 띠', '버클과 징'),
    'linen_cuffs': (None, None, '두 줄 팔찌', '고정 징'),
    'linen_boots': ('통바지', None, '구두와 끈', None),
    'wool_shirt': ('누빈 몸판', '배색과 안단', '여밈 고리', '고정 징'),
    'wool_waist': ('허리끈', '가장자리', None, None),
    'wool_cuffs': ('손목 덮개', '줄무늬', None, None),
    'wool_boots': ('무릎바지', '긴 양말', '장화', None),
    'moss_beret': ('모직 모자', None, '가죽 띠', None),
    'summer_hat': ('챙과 몸판', '모자 띠', None, None),
    'ember_cap': ('털모자', '접은 단과 술', None, None),
    'moss_cape': ('두 겹 망토', '두 줄 테두리', None, '여밈쇠'),
    'wayfarer_cape': ('망토와 후드', '가장자리', None, '여밈쇠와 끈고리'),
    'ember_cape': ('어깨 자락', '가장자리', None, '어깨 장식'),
    'travel_cloak': ('겉감', '테두리', None, '여밈쇠'),
}
original=len(garments)
garments.extend(majungbul.ITEMS)
labels.update(majungbul.LABELS)
assert len(garments) == len(labels) < 64  # Saved in a signed 64-bit stock mask.
inventory = A/'UI/Icons'
paths = []
default_specs=[]
for j,(title,description,price) in enumerate(garments):
    i,s = divmod(j,4)
    weave='MajungWeave' if j>=original else 'VillageWeave'
    if j>=original:
        n=j-original
        name=majungbul.NAMES[n]
        slot=(2,10,3,4,2,10,3,4,1,11)[n]
        height=(2,2,1,3,2,2,1,3,2,3)[n]
    elif i<len(SETS):
        name = SETS[i]+'_'+SLOTS[s]
        slot = (2,10,3,4)[s]
        height = (2,2,1,3)[s]
    else:
        name=EXTRAS[j-len(SETS)*4]
        slot=11 if name.endswith(('cape','cloak')) else 1
        height=3 if name in ('wayfarer_cape','travel_cloak') else 2
    if name == 'village_waist':
        slot = 8
    equipment={8:'Legs',1:'Head',2:'Body',3:'Hands',4:'Feet',10:'Waist',11:'Outerwear'}[slot]
    dye='  dyeRegions:\n'
    threads=majungbul.THREADS.get(name,())
    for channel in channels[name]:
        code,m=REGIONS[channel]
        if channel in threads:
            code,m=('binding' if channel==2 else 'embroidery'),0
        label=labels[name][channel]
        dye+=f"""  - region:
      id: {code}
      label: {label}
      material: {m}
    surfaces:
    - source: {ref(T/(weave+'.png'),2800000,3)}
      readableAlbedoResource: ItemDyes/{weave}
      maskResource: ItemDyes/WeaveRegions
      maskChannel: {channel}
      referenceBrightness: {(.48,.61,.35,.61)[channel]}
"""
    assert channels[name]==[i for i,v in enumerate(labels[name]) if v], name
    parts_label=', '.join(f'"{v}"' if v else 'null' for v in labels[name])
    if 2 in threads: parts_label+=', binding: true'
    if 3 in threads: parts_label+=', embroidery: true'
    # The travel cloak already belongs to the starter catalogue. Adding
    # a town stock entry here would shift the saved Majungbul bits.
    if name!='travel_cloak':
        default_specs.append(f'            new("{name}", "{title}", "{description}", 2, {height}, 1, {price}, EquipmentSlot.{equipment}, dyeRegions: Regions({parts_label})),\n')
    part = P/(name+'.asset')
    item = A/'Data/Items'/(name+'.asset')
    drop = A/'Prefabs/Items'/(name+'.prefab')
    paths.append(item)
    def sprite(sheet,female=False):
        if j>=original:
            index=j-original+(len(majungbul.NAMES) if female else 0)
            return ref(inventory/(sheet.replace('Tailor','Majung')+'.png'),21300000+2*index,3)
        if female:
            sheet=sheet.replace('Tailor','TailorFemale')
        return ref(inventory/(sheet+'.png'),21300000+2*j,3)
    alternate=f"  femaleIcon: {sprite('TailorBadges',True)}\n  femaleInventoryIcon: {sprite('TailorInventory',True)}\n"
    template = (item.parent/'field_coat.asset').read_text().split('  m_Name:')[0]
    # Preserve the designer's tier when re-baking a garment.
    rarity = re.search(r'^  rarity: .+$', item.read_text(), re.M) if item.exists() else None
    tier = rarity[0]+'\n' if rarity else ""
    native(item,template+f"""  m_Name: {name}
  m_EditorClassIdentifier: ''
  id: {name}
{tier}  displayName: {title}
  description: {description}
  icon: {sprite('TailorBadges')}
  inventoryIcon: {sprite('TailorInventory')}
{alternate}  worldPrefab: {ref(drop,100001,3)}
  width: 2
  height: {height}
  maxStack: 1
  price: {price}
  equipmentSlot: {slot}
  maxDurability: 100
  equipmentPart: {ref(part)}
  groundPrefab: {ref(drop,100008,3)}
"""+dye)
    template=(drop.parent/'field_coat.prefab').read_text().replace('숲길 작업복',title)
    mesh=M/(name+'_M.asset')
    template=re.sub('m_Mesh: .*','m_Mesh: '+ref(mesh,4300000),template)
    template=re.sub(r'- \{fileID: 2100000, .*','- '+ref(T/(weave+'.mat'),2100000),template)
    template=re.sub('  item: .*','  item: '+ref(item),template)
    drop.write_text(place_drop(template,mesh))
    meta(drop).write_text(header(drop)+'PrefabImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n')
# Keep the headless catalogue in the same order as the save bitset.
catalog=A/'Runtime/Village/TownWardrobe.cs'
text=catalog.read_text()
left=text.index('            new("orchard_shirt"')
right=text.index('        };',left)
catalog.write_text(text[:left]+''.join(default_specs)+text[right:])
for settings in ('VillageSettings' ,'RefugeeCampSettings'):
    p=A/'Data'/(settings+'.asset')
    text=p.read_text()
    missing=''.join('  - '+ref(item)+'\n' for item in paths if guid(item) not in text)
    p.write_text(re.sub(r'(^  items:\n(?:  - .*\n)+)',r'\g<1>'+missing,text,count=1,flags=re.M))
