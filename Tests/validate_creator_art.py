"""Validate the offline P09 choice atlas and independent colour-layer coverage."""
from pathlib import Path
from PIL import Image
import numpy as np
from hashlib import sha256

assets=Path(__file__).resolve().parents[1]/'Assets/Workerborn/Resources'
def rgba(folder,name):
    return np.asarray(Image.open(assets/folder/(name+'.png')).convert('RGBA'))
def cell(atlas,x,y,size=144):
    return atlas[y*size:(y+1)*size,x*size:(x+1)*size]
def digest(tile):
    assert tile.shape==(144,144,4)
    assert .04 < np.mean(tile[:,:,3]>127) < .95, 'Blank or unframed preview'
    return sha256(tile.tobytes()).hexdigest()

hair=rgba('P09Previews','Hair')
faces=rgba('P09Previews','Faces')
assert hair.shape==(576,1008,4) and faces.shape==(864,1440,4)
for body in range(2):
    keys=[digest(cell(hair,i%7,i//7)) for i in range(body*13,body*13+13)]
    assert len(set(keys))==13
    for face in range(3):
        keys=[digest(cell(faces,e,body*3+face)) for e in range(10)]
        assert len(set(keys))==10, 'Expression choices must depict actual different expressions'
wheel=rgba('P09Previews','ColorWheel')
assert wheel.shape==(256,256,4) and wheel[0,0,3]==0 and wheel[128,128,3]==255
assert wheel[128,245,0]>240 and wheel[128,245,1]<50
for sex in ('Female','Male'):
    skin=rgba('P09Tints','Skin'+sex)
    brow=rgba('P09Tints','Brow'+sex)
    assert skin.shape==brow.shape==(2048,2048,4)
    def alpha(image,u,v):
        return image[int((1-v)*image.shape[0]),int(u*image.shape[1]),3]
    for v in (.0945,.1115):
        assert alpha(brow,.90,v)==255
        assert alpha(skin,.90,v)==0
    for v in (.05,.15):
        assert alpha(brow,.90,v)==0 # lash islands retain their original material
    assert alpha(brow,.20,.8)==0 and alpha(skin,.20,.8)>240
    assert not np.any((skin[:,:,3]>0)&(brow[:,:,3]>0)), 'Brow and skin masks must not overlap'
hair10=rgba('P09Tints','Hair10')
assert hair10[100,900,3]<20 and np.mean(hair10[:,:,3]>128)>.4, 'Hair-10 accessory areas are not recolored'
for name in ('Hair','Hair10'):
    base=rgba('P09Tints',name)
    gradient=rgba('P09Tints',name+'Gradient')
    assert base.shape==gradient.shape==(1024,1024,4)
    assert np.array_equal(base[:,:,:3],gradient[:,:,:3])
    assert np.all(np.ptp(gradient[:,:,:3],axis=2)==0), 'Hair gradient must not bake in a vendor hue.'
    coverage=base[:,:,3]
    blend=gradient[:,:,3]
    assert np.all(blend<=coverage), 'Both colors must exclude the non-hair atlas regions.'
    # Verify these are actual soft bands with visible regions for BOTH
    # chosen colors, rather than recoloring the entire head a second time.
    hair_pixels=blend[coverage==255]
    assert np.mean(hair_pixels<16)>.15
    assert np.mean(hair_pixels>239)>.08
    assert np.mean((hair_pixels>=16)&(hair_pixels<=239))>.3
reflection=rgba('P09Tints','Hair10Reflection')
assert np.all(reflection[:,:,3]<=hair10[:,:,3])
assert np.all(np.ptp(reflection[:,:,:3],axis=2)==0)
eye=rgba('P09Tints','Eye')
assert eye.shape==(512,512,4) and np.mean(eye[:,:,3]>128)>.05
print('Validated 26 hairstyle previews, 60 distinct face/expression previews, HSV wheel and independent UV tint/gradient layers.')
