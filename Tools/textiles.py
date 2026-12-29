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


# Each swatch includes a repeat plus overscan. A tile boundary may pass
# through a triangle. Give that face a single copy of the whole tile,
# including its neighbouring texels, without cutting the skinned mesh.
REPEAT = 192 / 2048
BOLT_MM = 160.
PRINTS = {IRON, SLATE, GOLD, BRASS, PAPER, THREAD, JET, LINING}
MAJUNG_TRIM = {PINE, FLAX, RIBBON, MOSS}


def unfold(points, faces, guide):
    """Fit millimetre coordinates to a sewn panel, keeping its warp direction.

    Find the least-squares development of the triangles, then relax the
    direction of the grain to follow the cut around the shoulders. UV seams
    stay free, even where skinning has welded positions together.
    """
    from scipy.sparse import coo_matrix
    from scipy.sparse.linalg import splu
    xyz = 1000 * points[faces]
    ab, ac = xyz[:, 1] - xyz[:, 0], xyz[:, 2] - xyz[:, 0]
    ua, ub, uc = guide[faces].transpose(1, 0, 2)
    du, dv = (ub-ua).T
    eu, ev = (uc-ua).T
    sign = np.where(du*ev-dv*eu < 0, -1., 1.)[:, None]
    def unit(v):
        return v / np.maximum(1e-12, np.linalg.norm(v, axis=1, keepdims=True))
    across = unit((ev[:, None]*ab - dv[:, None]*ac)*sign)
    normal = unit(np.cross(ab, ac))*sign
    along = np.cross(normal, across)
    edges = np.roll(xyz, -1, axis=1) - xyz
    target = edges @ np.stack((across, along), axis=2)
    a, b = faces.ravel(), np.roll(faces, -1, axis=1).ravel()
    m = len(a)
    incidence = coo_matrix((np.tile([-1., 1.], m),
                           (np.repeat(np.arange(m), 2), np.column_stack((a, b)).ravel())),
                          shape=(m, len(points))).tocsc()
    # A small diagonal fixes the translation of each disconnected piece.
    system = incidence.T @ incidence
    system.setdiag(system.diagonal()+1e-7)
    solve = splu(system.tocsc()).solve
    vectors = target
    for _ in range(6):
        flat = solve(incidence.T @ vectors.reshape(-1, 2))
        fit = (flat[b]-flat[a]).reshape(-1, 3, 2)
        dot = (target*fit).sum(axis=(1, 2))
        cross = (target[:, :, 0]*fit[:, :, 1]-target[:, :, 1]*fit[:, :, 0]).sum(axis=1)
        length = np.maximum(np.hypot(dot, cross), 1e-10)
        c, s = dot/length, cross/length
        vectors = target @ np.stack((c, s, -s, c), axis=1).reshape(-1, 2, 2)
    return flat


def lay_grain(piece, hill):
    """Target 12 texels/cm on the 2048 atlas, with the same motif scale at 1024."""
    uv = piece.uv
    tiles = np.column_stack((uv[:, 0], 1-uv[:, 1]))
    col, row = np.floor(tiles*GRID).astype(int).T
    # The pieced festival hem and the brass rims have their own end motifs.
    fixed = PRINTS | (MAJUNG_TRIM if hill else set())
    cloth = ~np.isin(row*GRID+col, list(fixed))
    selected = cloth[piece.faces].all(axis=1)
    if not selected.any():
        return
    faces = piece.faces[selected]
    used, local = np.unique(faces, return_inverse=True)
    plane = np.zeros_like(uv)
    plane[used] = unfold(piece.p[used], local.reshape(-1, 3), uv[used])/BOLT_MM
    corners = plane[faces]
    lo, hi = corners.min(axis=1), corners.max(axis=1)
    # Anchor repeats at the centre of a swatch. Limit scaling to oversized
    # triangles (e.g. a long straight strap represented by a single quad).
    offset = np.rint((lo+hi)*.5)
    radius = np.maximum(hi-offset, offset-lo)
    scale = np.minimum(1., .798/np.maximum(radius, .001))
    root = np.column_stack((col+.5, GRID-row-.5))/GRID
    chart = root[faces] + REPEAT*(corners-offset[:, None])*scale[:, None]
    coords = uv[piece.faces].copy()
    coords[selected] = chart
    # Preserve source vertex order, including the two panel intervals used
    # by CloakDrape. All copies share exactly the same normal and weights.
    key = np.column_stack((piece.faces.ravel(), coords.reshape(-1, 2)))
    packed, ids = np.unique(key, axis=0, return_inverse=True)
    src = packed[:, 0].astype(int)
    for name in ('p', 'normals', 'weights', 'ids'):
        setattr(piece, name, getattr(piece, name)[src])
    piece.uv = packed[:, 1:]
    piece.faces = ids.reshape(-1, 3)
    piece.front_panels = [(side, slice(*np.searchsorted(src, [cut.start, cut.stop])))
                          for side, cut in piece.front_panels]


def woven_tile(idx, size, majungbul):
    """Repeat the fibres, never a painted panel border or a fold shadow."""
    from scipy.ndimage import gaussian_filter
    n = round(size*REPEAT)
    v, u = np.mgrid[:n, :n]/n
    rng = np.random.default_rng(1270+idx)
    def grain(sigma):
        a = gaussian_filter(rng.normal(size=(n, n)), sigma*n/192, mode='wrap')
        return a/a.std()
    def wave(t):
        return np.sin(2*np.pi*t)
    def line(d, w):
        return np.exp(-(d/w)**2)
    fuzz, nap, mottling = grain(.45), grain(1.55), grain(6)
    warp = wave(66*u+.052*wave(4*v))
    weft = wave(60*v+.044*wave(3*u))
    twill = wave(33*u+32*v+.16*wave(6*u))
    light = .99 + .025*fuzz + .019*nap + .013*mottling + .041*warp*weft + .018*twill
    relief = .044*fuzz + .032*nap + .081*warp*weft + .036*twill
    if idx in (HIDE, CHESTNUT, TAN):
        light = .97+.044*nap+.026*fuzz+.026*mottling+.013*wave(12*u+7*v+wave(3*v))
        relief = .075*nap+.068*mottling+.044*fuzz
    elif idx == STRAW:
        ridge = wave(29*v+.1*wave(17*u))
        light += .11*ridge+.052*wave(48*u+2*ridge)
        relief += .30*ridge
    elif idx in (FLEECE, KNIT, WASH):
        braid = wave(29*u+.35*abs(wave(12*v)))
        light += .055*braid
        relief += .12*braid
    elif idx == NAVY:
        # Diamond quilting is on the same scale in albedo and normal.
        crease = np.minimum(abs(wave(2*u+1.5*v)), abs(wave(2*u-1.5*v)))
        groove = line(crease,.17)
        light += .072*crease-.245*groove+.05*line(crease-.247,.084)
        relief += .29*crease-.32*groove
    elif idx == SILK:
        d = abs((u*7)%1-.5)+abs((v*6)%1-.5)
        light += .19*line(d-.27,.039)
        relief += .12*line(d-.27,.039)
    elif idx in (INK, SAGE, BLUE):
        light += .035*wave(u*24+abs((v*20)%2-1))
    if majungbul and idx in (RUST, BRICK, TEAL, INK):
        a, b = (u*8+.5*np.floor(v*8))%1-.5, (v*8)%1-.5
        d = np.hypot(a, b)-.21-.093*np.cos(3*np.arctan2(a,b))
        strength = .065 if idx==TEAL else .11
        light += strength*(line(d,.047)-.66*line(d-.068,.047))
    if idx==TEAL and not majungbul:
        a, b = (u*9+.5*np.floor(v*10))%1-.5, (v*10)%1-.5
        d = np.hypot((abs(a)-.135+.29*b)*1.95,b)
        light += .089*line(d-.195,.048)-.044*line(d-.24,.045)
    return light, relief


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
        elif idx in PRINTS or (majungbul and idx in MAJUNG_TRIM):
            warp=threads(x,y)
            raised+=.105*warp
            light+=.042*warp+.018*mid
            # The borders of printed trim use the full length of the panel.
            drape=(x+.015*np.sin(y*7+x*10)+.055*(y-.45)**2*np.sin(x*29))
            fold=np.sin(63*drape)+.38*np.cos(92*drape+1.8)
            weight=.032+.09*line(y-.92,.22)+.045*line(y-.06,.22)
            raised+=fold*weight
            light+=weight*fold-.078*line(y-.025,.07)-.085*line(y-.982,.07)
        stitch=line(edge-.034,.0045)*(np.sin(2*np.pi*28*(x+y))>-.44)
        light+=.32*stitch-.115*line(edge,.032)+.14*line(edge-.008,.008)
        raised+=.20*stitch-.64*line(edge,.015)
        # The metal and normal maps are shared with the hill shop.
        finish_light=light.copy()
        if not majungbul and idx in (IRON,SLATE):
            light+=.13*line(y-.93,.025)-.19*line(y-.085,.07)
        if majungbul:
            # The hill shop uses the same UV/dye layout, with its own bolts
            # of cloth. Keep relief in the shading, even after a dye bath.
            color={RUST:'71251d',TEAL:'73786b',NAVY:'797e71',INK:'2d2b39',
                   BRICK:'813e28',RIBBON:'74353a',TAN:'d18a35',FLAX:'b67225',
                   JET:'636d67',THREAD:'ffbe48',TWILL:'39323a',CHESTNUT:'743e2b',
                   OAT:'e9c997',PINE:'593745',MOSS:'c08c48',HIDE:'503229'}.get(idx,color)
            if idx in (JET,RIBBON,MOSS):
                light+=.09*np.cos(2*np.pi*(21*x+10*y))**6
                light+=.036*np.sin(2*np.pi*(10*x-6*y))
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
        if idx not in PRINTS:
            tile, height = woven_tile(idx, size, majungbul)
            indices = np.ix_(np.arange(y2-y1)%len(tile), np.arange(x2-x1)%len(tile))
            if not (majungbul and idx in MAJUNG_TRIM):
                light = tile[indices]
            # The receiver uses a shared normal map for both shops.
            raised = height[indices]
            finish_light = tile[indices]
        rgb=np.array(list(bytes.fromhex(color)),dtype=float)
        if not (majungbul and idx==PINE):
            weave[area]=np.clip(light[:,:,None]*rgb,0,255)
        dy,dx=np.gradient(raised)
        n=np.stack([-dx,dy,np.ones_like(x)],axis=2)
        normal[area]=127.5+127.5*n/np.linalg.norm(n,axis=2)[:,:,None]
        finish[area]=np.clip((metallic+(.045 if group==2 else .0))*finish_light[:,:,None]*255,0,255)
        if group>=0:mask[y1:y2,x1:x2,group]=255
    yield 'VillageWeave',weave
    yield 'WeaveNormal',normal
    yield 'WeaveMetal',finish
    yield 'WeaveRegions',mask
