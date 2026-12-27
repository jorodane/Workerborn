"""Swatches shared by the tailor, the physical drops and the inventory renderer.
These are procedural surface functions in panel space, not screenspace noise.
The region number on each swatch is a stable dye channel, or -1 for fixed details.
"""
import numpy as np

(OAT, FLAX, SAGE, PINE, BLUE, INK, ROSE, BRICK, CHESTNUT, HIDE, GOLD, BRASS,
 IRON, SLATE, LINING, RED, CANVAS, TWILL, SILK, SHALE, LINEN, NAVY, WOOD,
 STRAW, JET, TEAL, FLEECE, KNIT, PAPER, RUST, TAN, WASH, DARK, THREAD, RIBBON, MOSS) = range(36)
SWATCHES = (
    ('e5d2b3',1), ('c1a379',1), ('89925a',0), ('5c673a',1), ('44747a',0), ('454f67',0),
    ('9f5151',0), ('954236',1), ('835135',2), ('57392c',2), ('deaf63',3), ('aa7535',3),
    ('979a9d',3), ('606879',3), ('322329',-1), ('783541',0), ('946643',0), ('686373',0),
    ('a55757',0), ('4d4544',0), ('e6cfad',0), ('353648',0), ('a15e42',0), ('dba963',0),
    ('498483',-1), ('324e57',0), ('766d40',0), ('8c3d29',0), ('f2dbaf',-1), ('923d33',0),
    ('b38b62',2), ('706948',0), ('453c42',1), ('d9b677',-1), ('324e57',1), ('8a754e',1))
REGIONS = [('fabric',0), ('trim',0), ('leather',1), ('hardware',3)]
GRID=6


def pigment_groups(uv):
    """Only offer dyes actually used by this mesh."""
    index = np.floor((1-uv[:,1])*GRID).astype(int)*GRID+np.floor(uv[:,0]*GRID).astype(int)
    return {SWATCHES[i][1] for i in np.unique(index)} - {-1}


def maps(size=2048):
    """Paint, tear, weave, and bevel each panel at the UV seam of the corresponding mesh."""
    from scipy.ndimage import gaussian_filter
    weave=np.zeros((size,size,3),dtype='u1')
    normal=np.empty_like(weave)
    finish=np.zeros_like(weave)
    mask=np.zeros((size,size,4),dtype='u1')
    rng=np.random.default_rng(512)
    for idx,(color,group) in enumerate(SWATCHES):
        a,b=divmod(idx,GRID)
        x1,x2=[int(np.ceil(k*size/GRID)) for k in (b,b+1)]
        y1,y2=[int(np.ceil(k*size/GRID)) for k in (a,a+1)]
        area=np.s_[y1:y2,x1:x2]
        yy,xx=np.mgrid[y1:y2,x1:x2]/size*GRID
        x=(xx-b-.078)/.844
        y=(yy-a-.078)/.844
        edge=np.minimum.reduce([x,1-x,y,1-y])
        def grain(radius):
            noise=gaussian_filter(rng.normal(size=x.shape),radius)
            return noise/np.std(noise)
        def line(d,width):return np.exp(-(d/width)**2)
        dots,mid,mottle,cloud=[grain(v) for v in [.25,1,4,17]]
        def threads(a,b):return np.sin(a*365+.4*np.sin(25*b))*np.sin(b*498)
        raised=.05*mid
        light=.94+.033*dots+.029*cloud+.018*mottle
        light+=.066*np.cos(3.6*y-1.23)
        metallic=.0
        if group==3:
            metallic=.88 if idx in (IRON,GOLD) else .67
            raised=.026*mid+.064*mottle
            inc=x+.21*y+.012*mottle
            light=.88+.046*cloud+.03*dots+.026*mid+.22*line(inc-.42,.126)+.14*line(inc-.96,.036)
            light+=.077*np.sin(16*y+x*6)-.16*line(edge-.023,.014)+.27*line(edge-.009,.009)
            for _ in range(15):
                u,v=rng.random(2)
                light+=.27*line((x-u)+(y-v)*rng.uniform(.3,1.8),.003)*line(y-v,.058)
        elif group==2:
            raised=.111*mid+.107*mottle+.032*dots
            light+=.033*mid+.025*mottle+.106*line(edge-.03,.032)-.23*line(edge-.055,.011)
            light+=.036*np.cos(x*46+y*27+2*np.sin(8*y))
        elif idx==STRAW:
            ridge=np.sin(96*x+3*abs(np.sin(37*y)))
            raised+=.37*ridge
            light+=.18*ridge+.08*threads(x,y)
        else:
            warp=threads(x,y)
            raised+=.105*warp
            light+=.042*warp+.018*mid
            # Under the yoke and above the belt, broad fabric folds carry
            # the form down to mobile-sized projections.
            drape=(x+.015*np.sin(y*7+x*10)+.055*(y-.45)**2*np.sin(x*29))
            fold=np.sin(63*drape)+.38*np.cos(92*drape+1.8)
            weight=.032+.09*line(y-.92,.22)+.045*line(y-.06,.22)
            if idx in (CANVAS,TWILL,SHALE,LINEN,WOOD):
                weight*=.52
                # Short, oblique creases around the gathered calf and knee.
                fold+=.8*np.sin(74*y+10*np.cos(6*x))*line(y-.61,.13)
            raised+=fold*weight
            light+=weight*fold-.078*line(y-.025,.07)-.085*line(y-.982,.07)
            if idx==SILK:
                d=np.abs((x*14)%1-.5)+np.abs((y*6)%1-.5)
                stitch=line(d-.255,.021)
                light+=.48*stitch
                raised+=.21*stitch
            elif idx==NAVY:
                seams=np.minimum(abs(np.sin(np.pi*(14*x-6*y))),abs(np.sin(np.pi*(14*x+6*y))))
                light-=.25*line(seams,.21)
                raised-=.46*line(seams,.24)
            elif idx in (KNIT,FLEECE,WASH):
                braid=np.sin(x*260+np.abs(np.sin(44*y))*2)
                light+=.06*braid
                raised+=braid*.14
        stitch=line(edge-.034,.0045)*(np.sin(2*np.pi*28*(x+y))>-.44)
        light+=.32*stitch-.115*line(edge,.032)+.14*line(edge-.008,.008)
        raised+=.20*stitch-.64*line(edge,.015)
        rgb=np.array(list(bytes.fromhex(color)),dtype=float)
        weave[area]=np.clip(light[:,:,None]*rgb,0,255)
        dy,dx=np.gradient(raised)
        n=np.stack([-dx,dy,np.ones_like(x)],axis=2)
        normal[area]=127.5+127.5*n/np.linalg.norm(n,axis=2)[:,:,None]
        finish[area]=np.clip((metallic+(.045 if group==2 else .0))*light[:,:,None]*255,0,255)
        if group>=0:mask[y1:y2,x1:x2,group]=255
    yield 'VillageWeave',weave
    yield 'WeaveNormal',normal
    yield 'WeaveMetal',finish
    yield 'WeaveRegions',mask
