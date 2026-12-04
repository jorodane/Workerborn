"""Author static appearance-choice atlases and tint layers from the supplied P09 meshes/textures.

Run with Python + Pillow, numpy, PyYAML, Blender on PATH. All vendor assets are read-only.
The portraits are *actual* mesh/expression renders, not a runtime RenderTexture or a second character.
"""
from pathlib import Path
import math, os, subprocess, sys, tempfile, uuid
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
import yaml

ROOT=Path(__file__).resolve().parents[1]
VENDOR=ROOT/'Assets/P09_Modular_Humanoid/Model_DATA'
OUT=ROOT/'Assets/Workerborn/Resources'
PREV=OUT/'P09Previews'
TINT=OUT/'P09Tints'
for folder in (PREV,TINT):folder.mkdir(parents=True,exist_ok=True)

def save_texture(file, image, maxsize=2048, mips=False):
    image.save(file, optimize=True)
    meta=Path(str(file)+'.meta')
    guid=next((line.split(': ')[1] for line in meta.read_text().splitlines() if line.startswith('guid: ')),None) if meta.exists() else uuid.uuid5(uuid.NAMESPACE_URL,'workerborn:'+str(file.relative_to(ROOT))).hex
    meta.write_text(f'''fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: {int(mips)}
    sRGBTexture: 1
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  isReadable: 0
  streamingMipmaps: 0
  textureFormat: 1
  maxTextureSize: {maxsize}
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  compressionQuality: 80
  alphaUsage: 1
  alphaIsTransparency: {int(not mips)}
  textureType: 0
  textureShape: 1
  platformSettings:
  - serializedVersion: 4
    buildTarget: DefaultTexturePlatform
    maxTextureSize: {maxsize}
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: {int(mips)}
    compressionQuality: 80
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    physicsShape: []
  userData:
  assetBundleName:
  assetBundleVariant:
''')

TEX=VENDOR/'Textures'
def pixels(p, size):
    return np.asarray(Image.open(p).convert('RGBA').resize((size,size),Image.Resampling.LANCZOS),dtype=np.float32)/255
def region_mask(reference, a, b):
    difference=np.maximum(np.max(np.abs(a[:,:,:3]-reference[:,:,:3]),axis=2),np.max(np.abs(b[:,:,:3]-reference[:,:,:3]),axis=2))
    return np.clip((difference-.012)/.035,0,1)
def layer(name,rgb,alpha):
    rgba=np.concatenate((np.clip(rgb,0,1),np.clip(alpha,0,1)[:,:,None]),axis=2)
    save_texture(TINT/(name+'.png'),Image.fromarray(np.rint(rgba*255).astype(np.uint8),'RGBA'),2048,True)

# Skin colourable regions are derived from how the vendor's supplied
# bright/dark palettes actually differ. Grayscale eye whites, the teeth,
# tongue, lashes and eyebrow UV islands are deliberately excluded.
for sex in ('Female','Male'):
    prefix=TEX/f'{sex}_Body'/f'P09_{sex}_Body'
    read=lambda suffix:pixels(Path(str(prefix)+suffix+'_Diff.png'),2048)
    base,bright,dark=read(''),read('_Bright'),read('_Dark')
    mask=region_mask(base,bright,dark)
    chroma=np.max(base[:,:,:3],axis=2)-np.min(base[:,:,:3],axis=2)
    mask*=np.clip((chroma-.025)/.04,0,1)
    y,x=np.mgrid[0:2048,0:2048].astype(np.float32)
    u=(x+.5)/2048;v=1-(y+.5)/2048
    # The dark bottom-right atlas region contains separate brow/lash islands.
    # Brow polygons were verified against Brows_* shape-key vertices in all six FBX faces.
    mask[(u>.75)&(v<.22)]=0
    neutral=np.clip(bright[:,:,:3]/np.array([.98,.91,.90],dtype=np.float32),0,1)
    layer('Skin'+sex,neutral,mask)
    brow=np.zeros_like(mask)
    for low,high in ((.0904,.0992),(.1067,.1160)):
        brow[(u>.821)&(u<.993)&(v>low)&(v<high)]=1
    # Use the true brow pixels as a subtle tonal pattern on the new chosen colour.
    val=np.max(base[:,:,:3],axis=2)
    shade=np.clip(.83+(val-.16)*.8,.65,1)
    layer('Brow'+sex,np.repeat(shade[:,:,None],3,axis=2),brow)

for group,stem,suffix in [('Hair','P09_Hair_',''),('Hair10','P09_Hair_10_','_Diff')]:
    folder=TEX/'Common'/('Hair_10' if group=='Hair10' else 'Hair')
    read=lambda c:pixels(folder/(stem+c+suffix+'.png'),1024)
    neutral,red,blue=read('Ivory'),read('Red'),read('Blue')
    mask=region_mask(neutral,red,blue)
    value=np.mean(neutral[:,:,:3],axis=2)
    grey=np.clip(value/.92,0,1)
    layer(group,np.repeat(grey[:,:,None],3,axis=2),mask)
    # The vendor's lighter painted bands form the second color's gradient.
    # The original diffuse palette is covered by the first layer, then the
    # second layer blends in on those actual strand highlights. Both layers
    # exclude the same non-hair UV islands, including Hair_10's accessories.
    # Isolate the broad bands from the fine strand/braid grain. In
    # particular Hair_10 would otherwise look like scattered dyed dots,
    # rather than a gradual color transition down the individual locks.
    radius=20 if group=='Hair10' else 6
    def blurred(data):
        image=Image.fromarray(np.rint(data*255).astype(np.uint8),'L')
        return np.asarray(image.filter(ImageFilter.GaussianBlur(radius)),dtype=np.float32)/255
    bands=blurred(value*mask)/np.maximum(blurred(mask),.005)
    low,high=np.percentile(bands[mask>.99],[20,90])
    gradient=np.clip((bands-low)/max(high-low,.01),0,1)
    gradient=gradient*gradient*(3-2*gradient)
    layer(group+'Gradient',np.repeat(grey[:,:,None],3,axis=2),mask*gradient)
    if group=='Hair10':
        # Its metal/accessory atlas uses a separate specular pattern. Reuse
        # the original shape of that map with a hair-only reflection alpha.
        reflection=pixels(folder/'P09_Hair_10_Ref.png',1024)
        layer('Hair10Reflection',reflection[:,:,:3],mask*reflection[:,:,3])
folder=TEX/'Common'/'Eye'
read=lambda c:pixels(folder/f'P09_Eye_Pupile_{c}.png',512)
neutral,red,cyan=read('Bright'),read('Red'),read('Cyan')
mask=region_mask(neutral,red,cyan)*neutral[:,:,3]
grey=np.clip(np.mean(neutral[:,:,:3],axis=2)/.86,0,1)
layer('Eye',np.repeat(grey[:,:,None],3,axis=2),mask)

if '--tints-only' in sys.argv:
    print('Authored P09 tint and hair-gradient layers.')
    sys.exit(0)

# A hue/saturation wheel with a transparent outside, authored once.
size=256
yy,xx=np.mgrid[0:size,0:size]
dx=(xx+.5-size/2)/(size/2);dy=-(yy+.5-size/2)/(size/2)
hue=(np.arctan2(dy,dx)/(2*np.pi))%1
radius=np.sqrt(dx*dx+dy*dy)
h=hue*6;i=np.floor(h).astype(int)%6;f=h%1;s=np.minimum(radius,1)
p=1-s;q=1-f*s;t=1-(1-f)*s
rgb=np.stack([np.choose(i,[1,q,p,p,t,1]),np.choose(i,[t,1,1,q,p,p]),np.choose(i,[p,p,t,1,1,q])],axis=2)
alpha=np.clip((1-radius)*size/2,0,1)
save_texture(PREV/'ColorWheel.png',Image.fromarray(np.rint(np.dstack([rgb,alpha])*255).astype(np.uint8),'RGBA'),256)

marker=Image.new('RGBA',(64,64))
drawing=ImageDraw.Draw(marker)
drawing.ellipse((3,3,60,60),outline='#132129',width=8)
drawing.ellipse((8,8,55,55),outline='white',width=5)
save_texture(PREV/'WheelMarker.png',marker.resize((32,32),Image.Resampling.LANCZOS),32)

# Geometry comes from Blender. Rasterise orthographically at 2x resolution
# using the authored UVs, skin/hair textures and actual FBX blend-shape deltas.
CELL=144
S=CELL*2
def unit(x):
    return x/np.maximum(np.linalg.norm(x,axis=-1,keepdims=True),1e-9)
textures={}
def surface(name):
    if name.startswith('P09_Female_Skin'):p=TEX/'Female_Body/P09_Female_Body_Diff.png'
    elif name.startswith('P09_Male_Skin'):p=TEX/'Male_Body/P09_Male_Body_Diff.png'
    elif name.startswith('P09_Eye'):p=TEX/'Common/Eye/P09_Eye_Pupile_Bright.png'
    elif 'Hair_10' in name:p=TEX/'Common/Hair_10/P09_Hair_10_Brown_Diff.png'
    else:p=TEX/'Common/Hair/P09_Hair_Brown.png'
    if p not in textures:
        im=Image.open(p).convert('RGBA');im.thumbnail((2048,2048),Image.Resampling.LANCZOS)
        textures[p]=np.asarray(im,dtype=np.float32)/255
    return textures[p]

def sample(tex, uv):
    h,w=tex.shape[:2]
    x=np.clip(uv[:,0]*(w-1),0,w-1);y=np.clip((1-uv[:,1])*(h-1),0,h-1)
    ix=x.astype(int);iy=y.astype(int);fx=(x-ix)[:,None];fy=(y-iy)[:,None]
    jx=np.minimum(ix+1,w-1);jy=np.minimum(iy+1,h-1)
    return (tex[iy,ix]*(1-fx)+tex[iy,jx]*fx)*(1-fy)+(tex[jy,ix]*(1-fx)+tex[jy,jx]*fx)*fy

def render(meshes,yaw=0):
    front=np.array([math.sin(yaw),-math.cos(yaw),.012],np.float32);front=unit(front)
    right=unit(np.cross(np.array([0,0,1],np.float32),front));up=unit(np.cross(front,right))
    view=np.stack([right,up,front],axis=1)
    coords=[v@view for _,v in meshes]
    lo=np.min(np.concatenate(coords),axis=0);hi=np.max(np.concatenate(coords),axis=0)
    center=(hi+lo)*.5
    extent=max(hi[0]-lo[0],hi[1]-lo[1]) * 1.12
    # Crop to the head/hair geometry with consistent framing.
    canvas=np.zeros((S,S,4),np.float32)
    depth=np.full((S,S),-np.inf,np.float32)
    light=unit(np.array([-.45,-.8,.65],np.float32))
    for (data,v),vp in zip(meshes,coords):
        tri=data['tris'];uvs=data['uv'];slots=data['slots'];mats=data['materials']
        p=(vp[:,:2]-center[:2])*(S/extent)+S/2
        p[:,1]=S-p[:,1]
        # Smooth vertex normals from the evaluated mesh (including expressions).
        a,b,c=v[tri[:,0]],v[tri[:,1]],v[tri[:,2]]
        ns=np.cross(b-a,c-a);normals=np.zeros_like(v)
        for k in range(3):np.add.at(normals,tri[:,k],ns)
        normals=unit(normals)
        for idx,ids in enumerate(tri):
            xy=p[ids];z=vp[ids,2]
            x0,y0=np.maximum(np.floor(xy.min(axis=0)).astype(int),0)
            x1,y1=np.minimum(np.ceil(xy.max(axis=0)).astype(int),S-1)
            if x0>x1 or y0>y1:continue
            ax,ay=xy[0];bx,by=xy[1];cx,cy=xy[2]
            den=(by-cy)*(ax-cx)+(cx-bx)*(ay-cy)
            if abs(den)<1e-5:continue
            gy,gx=np.mgrid[y0:y1+1,x0:x1+1];px=gx+.5;py=gy+.5
            w0=((by-cy)*(px-cx)+(cx-bx)*(py-cy))/den
            w1=((cy-ay)*(px-cx)+(ax-cx)*(py-cy))/den
            w2=1-w0-w1
            zz=w0*z[0]+w1*z[1]+w2*z[2]
            inside=(w0>=-1e-5)&(w1>=-1e-5)&(w2>=-1e-5)&(zz>depth[gy,gx])
            if not np.any(inside):continue
            rows=gy[inside];cols=gx[inside]
            weights=np.stack([w0[inside],w1[inside],w2[inside]],axis=1).astype(np.float32)
            tex=surface(str(mats[slots[idx]]))
            rgba=sample(tex,weights@uvs[idx])
            valid=rgba[:,3]>.3
            if not valid.any():continue
            normals_here=unit(weights@normals[ids])
            lighting=.70+.30*np.clip(normals_here@light,0,1)
            rgb=np.clip(rgba[:,:3]*lighting[:,None],0,1)
            rows,cols=rows[valid],cols[valid]
            canvas[rows,cols,:3]=rgb[valid];canvas[rows,cols,3]=1
            depth[rows,cols]=zz[inside][valid]
    return Image.fromarray(np.rint(canvas*255).astype(np.uint8),'RGBA').resize((CELL,CELL),Image.Resampling.LANCZOS)

library_text=(OUT/'P09AppearanceLibrary.asset').read_text().split('--- !u!114 &11400000\n',1)[1]
expressions=yaml.safe_load(library_text)['MonoBehaviour']['expressions']
with tempfile.TemporaryDirectory(prefix='wb-creator-meshes-') as tmp:
    env=os.environ.copy();env['BLENDER_USER_CONFIG']=str(Path(tmp)/'config');env['BLENDER_USER_DATAFILES']=str(Path(tmp)/'data')
    subprocess.run(['blender','-b','-t','4','--python',str(ROOT/'Tools/export_p09_preview_geometry.py'),'--',str(VENDOR/'FBX'),tmp],env=env,check=True)
    geo={f.stem:dict(np.load(f)) for f in Path(tmp).glob('*.npz')}
    def piece(name,expression=None):
        data=geo[name];v=data['verts'].copy()
        if expression is not None:
            for weight in expressions[expression]['weights']:
                key='shape_'+weight['shape']
                if weight['renderer']==name and key in data:v+=data[key]*(weight['weight']/100)
        return data,v
    hair=Image.new('RGBA',(7*CELL,4*CELL))
    faces=Image.new('RGBA',(10*CELL,6*CELL))
    for body,sex in enumerate(('Female','Male')):
        head=piece('SkinHead_'+sex)
        for i in range(1,14):
            idx=body*13+i-1
            thumb=render([head,piece(f'{sex}_Face_01',0),piece(f'Hair_{i:02}')],.29)
            hair.paste(thumb,((idx%7)*CELL,(idx//7)*CELL))
        for face in range(1,4):
            for expression in range(10):
                thumb=render([head,piece(f'{sex}_Face_{face:02}',expression)],0)
                faces.paste(thumb,(expression*CELL,(body*3+face-1)*CELL))
        print('Rendered body type',body+1,flush=True)
    save_texture(PREV/'Hair.png',hair,2048)
    save_texture(PREV/'Faces.png',faces,2048)
print('Authored 26 hairstyle and 60 face/expression previews, tint layers and HSV wheel.')
