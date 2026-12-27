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


def maps(size=2048, majungbul=False):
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
        if majungbul:
            # The hill shop uses the same UV/dye layout, with its own bolts
            # of cloth. Keep relief in the shading, even after a dye bath.
            color={RUST:'893529',TEAL:'8b978e',NAVY:'89958b',INK:'353347',
                   BRICK:'7b402e',RIBBON:'783f48',TAN:'c9873e',FLAX:'b57731',
                   JET:'636d67',THREAD:'ecad46',TWILL:'433a3b',CHESTNUT:'743e2b',
                   OAT:'efd1a3',PINE:'593745',MOSS:'c08c48',HIDE:'503229'}.get(idx,color)
            if idx in (INK,TWILL,OAT,RUST):
                # New milled wool has a fine nap, not broad stains or
                # high-contrast stripes across every pattern piece.
                light=.98+.54*(light-.98)+.018*threads(x+y*.33,y)
            if idx in (RUST,BRICK,INK,TEAL):
                # Staggered trefoils in a self-coloured damask.
                u=(x*14+.5*np.floor(y*18))%1-.5
                v=(y*18)%1-.5
                radius=np.hypot(u,v)
                petal=.205+.115*np.cos(3*np.arctan2(u,v))
                # Small interlocking petals, with the grain kept visible
                # underneath. Also survives recolouring by luminosity.
                intensity=.78 if idx==TEAL else 1
                light+=intensity*(.125*line(radius-petal,.044)
                    -.089*line(radius-petal-.067,.046)+.054*line(radius-.425,.042))
                light+=.043*mid+.028*mottle
            if idx in (JET,RIBBON,MOSS):
                light+=.09*np.cos(2*np.pi*(21*x+10*y))**6
                light+=.036*np.sin(2*np.pi*(10*x-6*y))
            if idx==TEAL:
                light-=.12*line(edge,.058)
            if idx==TWILL:
                light+=.05*mottle+.029*np.sin(2*np.pi*(52*x+24*y))
            if idx==NAVY:
                # Padded diamonds with a darker stitched seam.
                light+=.11*np.abs(np.sin(np.pi*(14*x-6*y))*np.sin(np.pi*(14*x+6*y)))
                light-=.14*line(seams,.16)
            if idx in (FLAX,RIBBON):
                lozenge=abs((x*19)%1-.5)+abs(y-.5)
                light+=.26*line(lozenge-.34,.046)-.16*line(lozenge-.45,.05)
            if idx==PINE:
                # One continuous jacquard band. Alternate muted leaf colours
                # inside the gold lattice with no raised edges between motifs.
                phase=x*10
                u=(phase%1)-.5
                v=y-.5
                wave=.76*np.cos(2*np.pi*phase)
                d=abs(u)+abs(v)*1.09
                ground=np.array([53.,47.,65.])
                leaf=np.where((np.floor(phase)%2==0)[...,None],
                              [117.,61.,65.],[74.,87.,80.])
                rgb=ground+(leaf-ground)*np.clip((.54-d)*12,0,1)[...,None]
                stitch=np.maximum(line(d-.40,.025),line(abs(v)-.435,.019))
                stitch+=line(np.hypot(u,v)-.11-.038*np.cos(4*np.arctan2(v,u)),.032)
                stitch+=.75*line(v-.32*wave,.023)
                rgb+=(np.array([215.,151.,68.])-rgb)*np.minimum(1,stitch)[...,None]
                weave[area]=np.clip(rgb*(.6+.4*light[:,:,None]),0,255)
        rgb=np.array(list(bytes.fromhex(color)),dtype=float)
        if not (majungbul and idx==PINE):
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
