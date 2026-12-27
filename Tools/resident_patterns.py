"""Original P09 tailoring patterns. Units are mm, ordered right, forward, up.
Run author_residents.py with the rest pose measurements from fit_residents.py.
The profiles define cut, ease, folds, seams and trim independently of the rig.
"""
from math import cos, sin, pi, sqrt
import numpy as np

# Swatches in the shared linen / leather / metal sheet.
OAT, FLAX, SAGE, PINE, BLUE, INK, ROSE, BRICK, CHESTNUT, HIDE, GOLD, BRASS, IRON, SLATE, LINING, RED = range(16)
BODICE = [SAGE, OAT, ROSE, BLUE, INK]
ACCENT = [PINE, BRICK, RED, INK, BRICK]
SLEEVE = [FLAX, OAT, ROSE, BLUE, SLATE]
TROUSER = [CHESTNUT, BLUE, INK, PINE, SLATE]
TAPE = [FLAX, SAGE, OAT, FLAX, BRASS]
SETS = ('orchard', 'hearth', 'village', 'ridge', 'watch')
SLOTS = ('shirt', 'waist', 'cuffs', 'boots')


def blend(table, x):
    return np.array([np.interp(x, *[table[:, i] for i in (0, j)]) for j in range(1, len(table[0]))])


class Pattern:
    def __init__(self, style, piece, female):
        self.p, self.uv, self.faces, self.seams = [], [], [], []
        self.style, self.female = style, female
        self.drape_panel = None
        self.cut = piece
        self.chest = np.array([
            (933, 151, 106, 127), (965, 136, 103, 119), (1003, 118, 93, 107),
            (1025, 111, 92, 94), (1055, 106, 94, 83), (1100, 113, 108, 87),
            (1142, 119, 127 if female else 104, 97), (1175, 126, 129 if female else 105, 105),
            (1215, 137, 106 if female else 94, 110), (1254, 148, 71, 111),
            (1277, 137, 49, 98), (1294, 69, 30, 74), (1301, 46, 20, 69)])
        if piece == 'shirt': self.shirt()
        elif piece == 'waist': self.waist()
        elif piece == 'cuffs': self.sleeves(False)
        elif piece == 'boots': self.boots()
        self.finish()

    def patch(self, color, rows, flip=False, loop=False):
        """A panel has a continuous grain, including at its wrapped seam."""
        w, h = len(rows[0]), len(rows)
        start = len(self.p)
        for j, row in enumerate(rows):
            for i, point in enumerate(row):
                self.p.append(point)
                self.uv.append(((color % 4 + .078 + .844*i/(w-1))/4,
                                1-(color//4 + .922 - .844*j/(h-1))/4))
                if i == 0 or j == 0:
                    continue
                a = start+j*w+i
                for tri in ((a-w-1, a-w, a), (a-w-1, a, a-1)):
                    self.faces.append(tri[::-1] if flip else tri)
            if loop: self.seams.append((start+j*w, start+j*w+w-1))

    def fit(self):
        # Both bodice and belt use the same waist curve. The forearm and
        # ankle ease is measured about each limb, not about the spine.
        p = self.p
        x, f, z = p.T
        side = np.sign(x)
        if self.cut == "cuffs":
            along = np.clip((abs(x)-.35)/.18,0,1)
            mid = np.interp(abs(x),[.35,.485,.515,.545],[-.028,-.028,-.021,-.009])
            ease = 1.03-.12*along if self.female else 1.08-.04*along
            f[:] = mid+(f-mid)*ease
            z[:] = 1.242+(z-1.237)*ease
            # Bracelets should follow the narrowing of the lower arm.
            if self.style==2:
                f[:] = mid+(f-mid)*.82
                z[:] = 1.242+(z-1.242)*.82
            if self.female: x[:] += side*.009*(1-along)
            return
        height = [.48,.68,.82,.90,.96,1.01,1.055,1.12,1.19,1.24,1.30]
        sx = np.interp(z,height, [1.,1.,1.025,1.06,1.025,.95,.90,.94,.98,.97,1.] if self.female
                       else [1.,1.,1.,.99,1.01,1.05,1.08,1.04,1.05,1.06,1.])
        sy = np.interp(z,height,[1.,1.,1.02,1.03,1.,.99,.97,1.01,1.04,1.,1.] if self.female
                       else [1.,1.,1.,1.,1.,1.025,1.05,1.02,1.01,1.,1.])
        if self.cut == "boots":
            fraction = np.clip((z-.7)/.14,0,1)
            mid = .089*side
            ease = np.interp(z,[0,.095,.28,.46,.585,.74],
                              [.94,.93,.89,.91,.98,1.06] if self.female else [1.03,1.04,1.06,1.12,1.11,1.02])
            x[:] = (mid+(x-mid)*ease)*(1-fraction)+fraction*x*sx
            f[:] *= (1-fraction)*(.94 if self.female else 1.045)+fraction*sy
            if self.female:
                z[:] += .034*np.maximum(0,1-np.abs(z-.315)/.235)
            return
        sleeve = (self.cut=='shirt') & (abs(x)>.154) & (z>1.14)
        x[~sleeve] *= sx[~sleeve]
        f[~sleeve] *= sy[~sleeve]
        if self.female and self.cut=='waist':
            z[:] += .017*np.clip(1-(1.025-z)*3,0,1)

    def finish(self):
        self.p = np.asarray(self.p) / 1000
        self.fit()
        self.faces = np.asarray(self.faces)
        self.uv = np.asarray(self.uv)
        pts = self.p[self.faces]
        n = np.cross(pts[:, 1]-pts[:, 0], pts[:, 2]-pts[:, 0])
        n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
        self.normals = np.zeros_like(self.p)
        for j in range(3): np.add.at(self.normals, self.faces[:, j], n)
        for a, b in self.seams:
            self.normals[a] = self.normals[b] = self.normals[a]+self.normals[b]
        mag = np.linalg.norm(self.normals, axis=1)
        assert mag.min() > 0 and np.isfinite(mag).all()
        self.normals /= mag[:, None]

    def ring(self, color, levels, x=0, n=24, fold=0):
        # (height, radius, front, back) in the cross section.
        rows = []
        for z, r, front, back in levels:
            row = []
            for a in np.linspace(-pi, pi, n+1):
                f = fold*(cos(8*a+z*.007)+.45*cos(13*a-z*.014))
                row.append((x+(r+f)*sin(a), (front-back)/2 + ((front+back)/2+f)*cos(a), z))
            rows.append(row)
        self.patch(color, rows, True, True)

    def dot(self, color, point, radius, width=1):
        x, y, z = point
        self.ring(color, [(z+radius*q, max(.13, r*radius*width), y+r*radius, -y+r*radius)
                          for q,r in [(-1,.14),(-.56,.84),(0,1),(.56,.84),(1,.14)]], x, 8)

    def chestpoint(self, z, a, offset):
        r, f, b = blend(self.chest,z)
        return [(r+offset)*sin(a), (f-b)/2+((f+b)/2+offset)*cos(a), z]

    def stripe(self, color, path, width, height=3):
        rows = []
        for x, z in path:
            row = []
            for delta in (-width/2, width/2):
                r, front, back = blend(self.chest,z)
                row.append((x+delta, (front-back)/2 + ((front+back)/2+height) *
                            sqrt(max(0, 1-((x+delta)/(r+height))**2)),z))
            rows.append(row)
        self.patch(color, rows, True)

    def stud(self, x, z, radius=4, color=GOLD):
        r,f,b = blend(self.chest,z)
        self.dot(color, (x,(f-b)/2+((f+b)/2+5)*sqrt(max(0,1-(x/r)**2)),z),radius)

    def shirt(self):
        k = self.style
        bottom = ([961,976,938,933,957] if self.female else [972,983,950,941,966])[k]
        profile = [[bottom,*blend(self.chest,bottom)], *self.chest[self.chest[:,0]>bottom]]
        self.ring(BODICE[k], profile, n=32, fold=1.9 if k<3 else .7)
        self.ring(ACCENT[k], [(z,* (blend(self.chest,z)+3)) for z in (bottom-2,bottom+3,bottom+10)], n=32)
        # Collar rolls towards the throat. A row of buttons or cross lacing
        # follows the fabric in front rather than the flat plane of the chest.
        height = [1307,1316,1300,1320,1315][k]
        collar = OAT if k==2 else ACCENT[k]
        self.ring(collar, [(1280,80,33,75),(1284,96,50,90),(1297,65,43,84),(height,56,33,78)], fold=1.2)
        self.ring(TAPE[k], [(height-5,61,38,82),(height,60,37,81),(height+2,45,21,69)])
        self.sleeves(True)
        if k in [0,2]:
            # Curved open vest, with a linen gusset and frog closures.
            zrow = [1022,1070,1112,1142,1175,1215,1254,1277,1294]
            widths = [22,16,14,14,15,27,43,61,40] if k==0 else [6,6,6,8,9,10,35,64,28]
            self.patch(FLAX if k==0 else RED,
                       [[self.chestpoint(z, i*w/115,4) for i in np.linspace(-1,1,9)]
                        for w,z in zip(widths,zrow)], True)
            for side in (-1,1):
                self.patch(CHESTNUT if k==0 else OAT,
                           [[self.chestpoint(z, side*(w/115+d),7) for d in (-.024,.035 if k==0 else .105)]
                            for w,z in zip(widths,zrow)], side==1)
                for i in range(4):
                    z = 1108+24*i
                    if k==0:
                        self.stripe(HIDE,[(side*-18,z), (0,z+8), (side*18,z+16)],6,9)
                        self.stud(side*18,z,3)
                    elif side==1:
                        self.stud(0,z,5,BRASS)
            if k==2:
                self.dot(BRASS,(0,91,1240),10)
                self.dot(BLUE,(0,99,1240),6)
        if k==1:
            for side in (-1,1):
                self.stripe(FLAX,[(side*42,z) for z in (1026,1100,1142,1175,1215,1254,1277,1284)],10,5)
                for z in [1092,1132,1172,1212,1252]: self.stud(side*42,z,5,CHESTNUT)
            self.stripe(BRICK,[(0,z) for z in (1200,1215,1254,1277,1294)],12,5)
        if k==3:
            for side in (-1,1):
                self.stripe(INK,[(side*x,z) for x,z in [(67,1055),(78,1100),(83,1142),(88,1175),(91,1215),(90,1254)]],17,6)
                for z in (1112,1152,1192): self.stud(side*79,z,4)
            path=[((z-1154)*.71,z) for z in (1024,1055,1100,1142,1175,1215,1254,1277)]
            self.stripe(HIDE,path,32,8)
            self.stripe(CHESTNUT,path,23,11)
            self.stripe(GOLD,[(12,1171),(21,1184)],36,15)
            self.stripe(HIDE,[(13,1173),(20,1182)],21,18)
        if k==4:
            # Individually curved courses, scalloped on their lower edges.
            for i,z in enumerate((1046,1094,1142,1190)):
                for j in range(-3,4):
                    angle=j*.39
                    rows=[[self.chestpoint(h,angle+a,raise_) for a in np.linspace(-.184,.184,5)]
                          for h,raise_ in ((z,15),(z+6,16),(z+32,7),(z+45,6))]
                    for h in (0,1):
                        for t,v in enumerate(rows[h]):v[2]+=abs(t-2)*2.3
                    self.patch(BRASS,rows[:2],True)
                    self.patch(IRON if i%2==1 else SLATE,rows[1:],True)
                self.stud(0,z+19,5)
            self.stripe(BRICK,[(0,z) for z in (1232,1254,1277,1294)],21,7)
        for side in (-1,1):
            # Yoke reinforcements curve up over each shoulder.
            if k!=3: continue
            yoke = [[self.chestpoint(z, side*a,7) for a in np.linspace(.71,2.3,13)]
                    for z in [1200,1215,1254,1277,1294]]
            self.patch(HIDE, yoke,side==1)

    def sleeves(self, upper):
        k = self.style
        for side in (-1,1):
            def tube(c, spec, wrinkles=0):
                rows=[]
                for x,r in spec:
                    if not upper:
                        r *= .89
                    fwd=np.interp(x,[110,210,300,485,515,545],[-21,-24,-28,-28,-21,-9])
                    rows.append([(side*x, fwd+(r+wrinkles*cos(7*a+x*.04))*cos(a),
                                  1237+(r+wrinkles*cos(7*a+x*.04))*.92*sin(a)) for a in np.linspace(-pi,pi,21)])
                self.patch(c,rows,side==-1,True)
            if upper:
                end=([259,294,258,290,300] if self.female else [303,330,291,324,330])[k]
                cap = [(91,61),(119,73),(151,76),(186,72),(216,62)] if self.female else [(91,61),(137,73),(157,75),(189,70),(218,65)]
                tube(SLEEVE[k],[(76,35)]+cap+[(end-28,59),(end,50)],2.1)
                tube(ACCENT[k],[(end-25,61),(end-17,63),(end,54),(end+4,48),(end+3,39)])
                tube(TAPE[k],[(end-16,64),(end-10,62)])
                if k>=3:
                    tube(CHESTNUT if k==3 else IRON,[(102,70),(134,84),(159,82),(184,76),(194,78)])
                    tube(BRASS,[(187,79),(195,81),(199,75)])
            else:
                start,finish = [(368,502),(407,489),(454,507),(354,508),(344,511)][k]
                tube([CHESTNUT,SAGE,ROSE,HIDE,SLATE][k],[(start+5,35),(start,55),(start+15,56),
                        (finish-20,42),(finish,39),(finish-4,17)])
                for frac in ([0,.45,.9] if k>2 else [0,.82]):
                    x=start+(finish-start)*frac
                    rad=57-15*frac
                    tube([HIDE,FLAX,RED,CHESTNUT,IRON][k],[(x-3,rad),(x,rad+3),(x+8,rad+1),(x+10,rad-1)])
                    if k!=1: self.dot(GOLD,(side*(x+3),rad*.91+np.interp(x,[350,485,515,545],[-28,-28,-21,-9]),1238),4)
                if k==4:
                    tube(BRASS,[(start-4,59),(start+1,60)])


    def waist(self):
        k = self.style
        belt = [CHESTNUT, BLUE, RED, HIDE, BRICK][k]
        self.ring(belt,[(970,141,112,126),(980,139,111,124),(1014,123,104,111),(1027,117,101,106)],n=32)
        self.ring(TAPE[k],[(1009,128,107,116),(1014,126,106,115)],n=32)
        if k==1:
            self.ring(INK,[(973,144,116,127),(985,139,114,126)])
        if k==2:
            self.ring(ROSE,[(965,157,128,134),(991,141,118,128),(1006,132,110,118)],fold=2)
        # Wrap aprons and split tabards follow the hips rather than lying flat.
        if k in (0,1,2,4):
            panel_start = len(self.p)
            columns = 7 if k == 4 else 41 if k == 2 and self.female else 21
            end = ([717,586,633,740,705] if self.female else [751,625,754,740,742])[k]
            for j in (range(-2,3) if k==4 else [0]):
                rows=[]
                for h in np.linspace(0,1,10):
                    row=[]
                    for t in np.linspace(-1,1,columns):
                        a=t*[.75,1.41,3.12 if self.female else 1.10,0,.263][k]+(j*.56 if k==4 else .23 if k==0 else 0)
                        spread = 12*sin(6*a+.8)*(1-h)
                        r = np.interp(h,[0,.45,.8,1],[206,193,178,135])+spread
                        d = np.interp(h,[0,.45,.83,1],[167,161,146,106])+spread
                        d += 17*np.sin(a)**2
                        high=(32*t if k==0 else 52*abs(t) if k==2 else 18*t*t)
                        row.append((r*sin(a),d*cos(a)-(9 if abs(a)>1.5 else 0),end+(987-end)*h+high*(1-h)))
                    rows.append(row)
                self.patch(TAPE[k] if k!=4 else BRASS,rows[:2],True)
                self.patch([SAGE,BLUE,RED,PINE,SLATE][k],rows[1:],True)
                if k==1:
                    def edge(r,t):
                        x,y,z=rows[r][t]
                        return x*1.03,y*1.04,z
                    self.patch(INK,[[edge(i,t) for t in range(7,14)] for i in (5,6,7)],True)
                    self.patch(OAT,[[edge(7,t) for t in range(7,14)],
                               [(x,y,z+6) for x,y,z in [edge(7,t) for t in range(7,14)]]],True)
            self.drape_panel = slice(panel_start, len(self.p))
            if k==2:
                self.dot(BRASS,(64,107,991),17)
                self.dot(BLUE,(64,121,991),8)
        if k!=2:
            self.dot(BRASS,(0,114,996),12,1.4)
            self.dot(HIDE,(0,124,996),6,1.6)
        if k in (0,3,4):
            # Bellows pouch with a turned flap and button.
            x = [-121,0,0,119,-130][k]
            width = [43,0,0,57,36][k]
            body = 871 if k==3 else 900
            self.ring(HIDE,[(body,xr*width,124, -94) for xr in (.81,1)]+
                      [(body+12,width*1.05,139,-77),(968,width,136,-61),(983,width*.91,119,-58)],x,12)
            self.ring(CHESTNUT,[(940,width*.89,139,-90),(950,width,145,-73),
                                 (983,width,137,-67),(992,width*.9,99,-66)],x,12)
            self.dot(BRASS,(x,146,951),7)
            if k==3:
                self.ring(FLAX,[(882,17,130,-94),(1004,18,131,-93),(1006,15,128,-96)],53,12)
                self.ring(CHESTNUT,[(935,20,133,-91),(954,20,133,-91)],53,12)
            if k==0:
                self.ring(CHESTNUT,[(844,21,121,-73),(970,25,126,-79)],109,10)
                self.ring(GOLD,[(945,26,127,-78),(956,26,127,-78)],109,10)

    def boots(self):
        k=self.style
        # A yoke closes the crotch, transitioning to separate leg chains.
        pants=TROUSER[k]
        self.ring(pants,[(804,136,69,88),(835,156,91,104),(854,161,96,112),(895,162,101,127),
                         (942,144,94,120),(984,121,85,105),(1025,102,86,85)],fold=1.5)
        self.ring(HIDE,[(991,120,89,106),(1024,107,88,87)])
        for side in (-1,1):
            rise=[265,155,194,352,437][k]
            r=[60,49,54,63,62][k]
            x=side*89
            boot=[CHESTNUT, HIDE, CHESTNUT, HIDE, SLATE][k]
            loose=[6,10,2,4,0][k]
            self.ring(pants,[(rise-12,r-8,r-18,r),(rise+9,r,r-14,r+9),
                             (rise+25,r+loose,r-7+loose,r+10+loose),
                             (rise+48,r-1,r-19,r+12),(482,55,50,58),(495,59,58,65),(522,57,57,59),
                             (555,63+loose,64,63),(576,60+loose,60,61),(615,66+loose,71,71),(686,75+loose,81,92),
                             (751,84,91,101),(813,86,89,100),(867,74,80,94),(891,64,67,79)],
                      x,20,2.7)
            # Rounded toe spring and separate welt.
            self.ring(LINING,[(3,1,36,-34),(3,48,148,66),(11,52,153,70),(21,51,149,68)],x,20)
            self.ring(CHESTNUT,[(19,52,151,69),(25,52,150,69)],x,20)
            self.ring(boot,[(23,52,147,67),(47,52,140,66),(64,47,127,64),
                           (83,44,68,62),(101,42,45,62),(124,41,32,62),
                           (rise-16,r,r-12,r+17),(rise,r+2,r-10,r+18)],x,20,1.5)
            self.ring(IRON if k==4 else HIDE,[(rise-29,r+4,r-9,r+21),
                           (rise-12,r+6,r-4,r+25),(rise+8,r+8,r-1,r+28),
                           (rise+11,r-4,r-13,r+17)],x,20)
            self.ring(BRASS if k==4 else CHESTNUT,[(rise-14,r+7,r-2,r+26),(rise-6,r+9,r,r+28)],x,20)
            for z in ([114,155,200] if k==3 else [105]):
                rad=44+max(0,z-115)*.05
                self.ring(CHESTNUT,[(z-8,rad,rad+9,rad+20),(z+8,rad,rad+8,rad+20)],x,20)
                self.dot(BRASS,(x+side*20,rad+3,z),6)
            if k==4:
                self.ring(IRON,[(138,44,43,67),(162,51,57,72),(327,69,72,87),(357,65,62,88)],x,16)
                self.ring(BRASS,[(334,70,73,89),(344,69,72,89)],x,16)
                self.ring(SLATE,[(413,57,58,68),(471,69,73,77),(509,64,80,67),(541,50,56,59)],x,14)


class Tailor:
    """Sample influences on the original neutral rig, never from the current animation."""
    def __init__(self, data, female):
        from scipy.spatial import cKDTree
        stem = ('Female' if female else 'Male')+'_Body_'
        sources = [data[stem+part] for part in ('Chest','Arm','Leg')]
        points = np.concatenate([s['p'] for s in sources])*[1,-1,1]
        self.cloud = cKDTree(points)
        weights = sum([s['w'] for s in sources],[])
        self.names = sorted({n for v in weights for n,w in v})
        self.weights = np.zeros((len(weights),len(self.names)))
        for i,v in enumerate(weights):
            for name,w in v: self.weights[i,self.names.index(name)] = w

    def drape(self, cloth):
        d,idx = self.cloud.query(cloth.p,k=9)
        fac = 1/(d**2+.00004)**2
        w = np.einsum('ij,ijk->ik',fac,self.weights[idx])
        if cloth.drape_panel is not None:
            # A skirt bridges the two thighs. Nearest-body transfer pins its
            # centre to the crotch and collapses the pocket when taking a seat.
            panel = cloth.drape_panel
            x,_,z = cloth.p[panel].T
            leg = np.interp(z,[.61,.7,.77,.815,.865,.897,.933,.954,.978],
                              [.95,.90,.84,.78,.66,.51,.26,.09,0.])
            left = np.clip(.5+x/.23,0,1)
            left = left*left*(3-2*left)
            w[panel] = 0.
            w[panel,self.names.index('Upper_Leg_L')] = leg*left
            w[panel,self.names.index('Upper_Leg_R')] = leg*(1-left)
            w[panel,self.names.index('Hips')] = 1-leg
        ids = np.argsort(-w)[:,:4]
        value = np.take_along_axis(w,ids,axis=1)
        value /= value.sum(axis=1)[:,None]
        keep,renumber = np.unique(ids,return_inverse=True)
        cloth.bones = [self.names[i] for i in keep]
        cloth.ids = renumber.reshape(-1,4)
        cloth.weights = value
        return cloth
