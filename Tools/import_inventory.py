"""Import the two transparent sheets rendered by render_inventory.py. Do not resample art."""
from pathlib import Path
import json, re, shutil, sys, uuid, yaml
from unity_yaml import ROOT, BASE, guid, dump

art=Path(sys.argv[1])
items=ROOT/BASE/'Data/Items'
icons=ROOT/BASE/'UI/Icons'
tailoring='--tailoring' in sys.argv
majung='--majungbul' in sys.argv
female_sheet='--female' in sys.argv
if female_sheet and (not tailoring or majung):
    raise SystemExit('--female requires --tailoring. The hill shop uses a combined sheet.')
prefix='Majung' if majung else 'TailorFemale' if female_sheet else 'Tailor' if tailoring else ''
for sheet,rects,field,H in [('Inventory','rects','inventoryIcon',8 if majung else 13 if tailoring else 9),('Badges','badges','icon',2 if majung else 5 if tailoring else 4)]:
    source=art/(sheet+'.png')
    output=icons/(prefix+sheet+'.png')
    info=yaml.safe_load((ROOT/BASE/'Resources/Equipment.png.meta').read_text())
    ref=guid(output.relative_to(ROOT))
    info['guid']=ref
    imp=info['TextureImporter']
    imp['spritePixelsToUnits']=300
    imp['maxTextureSize']=2048
    imp['textureCompression']=0
    table=imp['internalIDToNameTable']=[]
    sprites=imp['spriteSheet']
    template=sprites['sprites'][0]
    sprites['sprites']=[]
    sprites['nameFileIdTable']={}
    for i,(key,(x,y,w,h)) in enumerate(json.loads((art/(rects+'.json')).read_text()).items()):
        female=(majung or tailoring) and key.endswith('_F')
        if tailoring and not majung and female!=female_sheet:
            raise ValueError(f'Wrong cut for {output.name}: {key}')
        target='female'+field[0].upper()+field[1:] if female else field
        asset=items/((key[:-2] if female else key)+'.asset')
        text=asset.read_text()
        name=re.search(r'^  id: (.+)',text,re.M)[1]+('_F' if female else '')
        ident=21300000+2*i
        table.append({'first':{213:ident},'second':name})
        sprites['nameFileIdTable'][name]=ident
        sprites['sprites'].append(dict(template,name=name,rect=dict(serializedVersion=2,x=x*3,y=(52*H-y-h)*3,width=w*3,height=h*3),
            spriteID=uuid.uuid5(uuid.NAMESPACE_URL,ref+name).hex,internalID=ident))
        # Keep the legacy sprite cell stable for existing references. The
        # equipment itself now uses the two sex-specific tailoring sheets.
        if not tailoring and key=='travel_cloak':
            continue
        line=f'  {target}: {{fileID: {ident}, guid: {ref}, type: 3}}'
        if '  '+target+':' in text:
            text=re.sub('^  '+target+': .*',line,text,flags=re.M)
        else:
            previous='inventoryIcon' if female else 'icon'
            text=re.sub('^  '+previous+': .*',lambda m:m[0]+'\n'+line,text,flags=re.M)
        asset.write_text(text)
    shutil.copyfile(source,output)
    Path(str(output)+'.meta').write_text(dump(info))
