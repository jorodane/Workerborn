"""Original P09 tailoring patterns. Units are mm, ordered right, forward, up.
Run author_residents.py with the rest pose measurements from fit_residents.py.
The profiles define cut, ease, folds, seams and trim independently of the rig.
"""
from math import cos, sin, pi, sqrt
import numpy as np

from textiles import (OAT, FLAX, SAGE, PINE, BLUE, INK, ROSE, BRICK, CHESTNUT, HIDE,
    GOLD, BRASS, IRON, SLATE, LINING, RED, CANVAS, TWILL, SILK, SHALE, LINEN,
    NAVY, WOOD, STRAW, JET, TEAL, FLEECE, KNIT, PAPER, RUST, TAN, WASH, DARK,
    THREAD, RIBBON, MOSS, GRID)

SETS = ('orchard', 'hearth', 'village', 'ridge', 'watch', 'linen', 'wool')
SLOTS = ('shirt', 'waist', 'cuffs', 'boots')
EXTRAS = ('moss_beret','summer_hat','ember_cap','moss_cape','wayfarer_cape','ember_cape')
BODICE = [SAGE, LINEN, SILK, BLUE, NAVY, LINEN, NAVY]
TROUSER = [CANVAS, TWILL, SHALE, LINEN, SHALE, SHALE, WOOD]


def blend(table, x):
    return np.array([np.interp(x, *[table[:, i] for i in (0, j)]) for j in range(1, len(table[0]))])


class Pattern:
    def __init__(self, style, piece, female):
        self.p, self.uv, self.faces, self.seams = [], [], [], []
        self.style, self.female = style, female
        self.drape_panel = None
        self.front_panels = []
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
        elif piece == 'hat': self.hat()
        elif piece == 'cape': self.cape()
        self.finish()

    def patch(self, color, rows, flip=False, loop=False):
        """A panel has a continuous grain, including at its wrapped seam."""
        w, h = len(rows[0]), len(rows)
        start = len(self.p)
        for j, row in enumerate(rows):
            for i, point in enumerate(row):
                self.p.append(point)
                self.uv.append(((color % GRID + .078 + .844*i/(w-1))/GRID,
                                1-(color//GRID + .922 - .844*j/(h-1))/GRID))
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
        if self.cut in ("hat","cape"): return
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


    def cord(self, c, path, r=2.5, count=6):
        """Raised piping or a fastener following a 3D path."""
        p=np.array(path,dtype=float)
        axes=np.gradient(p,axis=0)
        axes/=np.maximum(1e-9,np.linalg.norm(axes,axis=1)[:,None])
        normal=np.eye(3)[np.argmin(abs(axes[0]))]
        rows=[]
        for q,axis in zip(p,axes):
            side=np.cross(axis,normal)
            side/=max(1e-9,np.linalg.norm(side))
            normal=np.cross(side,axis)
            rows.append([q+r*(normal*cos(a)+side*sin(a)) for a in np.linspace(-pi,pi,count+1)])
        self.patch(c,rows,False,True)

    def buckle(self,x,y,z,w=40,h=26):
        pts=[(-w/2+4,-h/2),(w/2-4,-h/2),(w/2,-h/2+4),(w/2,h/2-4),
             (w/2-4,h/2),(-w/2+4,h/2),(-w/2,h/2-4),(-w/2,-h/2+4)]
        self.cord(GOLD,[(x+i,y,z+j) for i,j in pts+pts[:2]],3.5)
        self.cord(BRASS,[(x-w/2-3,y+1,z),(x+4,y+2,z)],3)
        self.dot(LINING,(x+5,y-1,z),3)

    def piping(self,c,rows,r=2,edge='bottom'):
        line=rows[0] if edge=='bottom' else rows[-1] if edge=='top' else [row[0 if edge=='left' else -1] for row in rows]
        self.cord(c,line,r)

    def chestband(self,c,zs,angles,width,offset=6):
        rows=[[self.chestpoint(z,mid+t*width,offset+1.5*cos(1.57*t))
               for t in (-1,-.8,0,.8,1)] for z,mid in zip(zs,angles)]
        self.patch(c,rows,True)
        return rows

    def scarf(self,c):
        k=self.style
        for i in range(2):
            rows=[]
            for t in [0,.08,.31,.62,.9,1]:
                row=[]
                for a in np.linspace(-pi,pi,41):
                    low=(84 if k==4 else 67)*max(0,cos(a+.13))**3
                    rad=sin(t*pi)*7
                    z=1290+43*t+i*14-low*(1-.42*t)+9*sin(2*a+.75+i)
                    x=(119-34*t-10*i+rad)*sin(a)
                    f=-9+(116-40*t-i*11+rad)*cos(a)
                    row.append((x,f,z))
                rows.append(row)
            self.patch(c,rows,True,True)
            self.piping(c,rows,3)

    def shirt(self):
        k=self.style
        female=self.female
        cloth=BODICE[k]
        bottom=[935,958,946,930,948,940,895][k]+female*8
        # Gather into the waistband, with a soft overhang above the belt.
        rows=[]
        for z in [bottom,bottom+7,966,991,1013,1028,1035,1045,1060,1084,1110,1142,1175,1215,1254,1277,1294,1301]:
            row=[]
            for a in np.linspace(-pi,pi,49):
                gather=np.interp(z,[925,979,1011,1038,1090,1200,1299],[2,1,0,6,2,.9,.5])
                w=cos(a*11+z*.009)+.52*sin(a*17-z*.015)
                offset=(w*.6+(.9 if z>1022 else 0))*gather*(1.37 if k in (1,5) else .75)
                h=z+min(1,abs(z-1000)/38)*gather*sin(a*5+.6)*.68
                row.append(self.chestpoint(h,a,offset))
            rows.append(row)
        self.patch(cloth,rows,True,True)
        self.piping(FLAX if k in (2,3,6) else cloth,rows,3.5)
        self.sleeves(True)
        self.sleeves(False,True)
        # Neck and folded collar. The standing band lies behind a lapel or scarf.
        collar=OAT if k in (0,1,2,5,6) else cloth
        self.ring(collar,[(1284,84,46,86),(1299,65,41,83),(1319,62,39,80),(1324,64,41,81),(1322,51,26,66)])
        self.ring(FLAX,[(1318,64,41,82),(1322,65,42,83)])
        if k in (0,2,3,5,6):
            zs=[1025,1055,1100,1142,1175,1215,1254,1277,1294]
            center=[0]*9
            if female and k in (0,6):center=[.45,.49,.50,.39,.16,-.10,-.24,-.23,-.15]
            elif k in (2,3):center=[-.05,-.07,-.1,-.16,-.26,-.18,0,0,0] if not (female and k==2) else center
            gap=[.058,.052,.05,.06,.085,.19,.33,.47,.58]
            if k==5:gap=[.01,.01,.01,.01,.02,.08,.17,.29,.37]
            if k==2 and female:gap=[.03]*9
            if k in (0,3,5,6):
                self.patch(DARK if k in (3,5) else OAT,[[self.chestpoint(z,m+t*g,5) for t in np.linspace(-1,1,9)]
                    for z,m,g in zip(zs[3:],center[3:],gap[3:])],True)
            for side in (-1,1):
                start=4 if k==5 else 0
                band=self.chestband([PINE,OAT,FLAX,OAT,BRASS,OAT,TAN][k],zs[start:],
                         [m+side*g for m,g in zip(center[start:],gap[start:])],.055 if k!=5 else .03,8)
                self.piping(THREAD if k in (0,2,6) else FLAX,band,1.5,'left')
            if k in (0,5):
                for j in range(3 if k==0 else 1):
                    z=1060+j*36 if k==0 else 1186
                    for side in (-1,1):
                        pts=[]
                        for t in [0,.5,1]:
                            h=z+t*32
                            mid=np.interp(h,zs,center)
                            pt=self.chestpoint(h,mid+side*(2*t-1)*.14,16)
                            pts.append(pt)
                            if t!=.5:self.dot(GOLD,pt,5)
                        self.cord(HIDE,pts,3.4)
                if k==0:
                    self.chestband(PINE,[1220,1254,1276,1294],[0]*4,1.65,3)
                    # Wheat sprig near the shoulder
                    self.cord(THREAD,[self.chestpoint(z,.57+(z-1212)*.004,9) for z in (1212,1232,1253)],1.8)
                    for i in range(3):
                        for side in [-1,1]:
                            self.cord(THREAD,[self.chestpoint(1221+i*10+t*9,.6+i*.04+side*t*.074,10) for t in (0,.5,1)],3)
            if k in (2,6):
                for h in (1074,1126,1178):
                    mid=np.interp(h,zs,center)
                    self.cord(GOLD if k==2 else TAN,[self.chestpoint(h,mid+t,16) for t in (-.23,0,.23)],4)
                    for sign in (-1,1): self.dot(BRASS,self.chestpoint(h,mid+sign*.21,16),6)
                if not female:
                    for side in [-1,1]:
                        band=[[self.chestpoint(z,side*a,13) for a in np.linspace(l,r,8)]
                              for z,l,r in ((1168,0,.05),(1215,.15,.44),(1254,.30,.91),(1277,.24,1.1),(1293,.37,.92))]
                        self.patch(OAT if k==2 else TAN,band,side>0)
                        self.piping(THREAD,band,2.4,'right')
                else:
                    self.yoke(OAT if k==2 else NAVY, k==2)
                if k==2:
                    self.stud(0,1241,14,GOLD)
                    self.dot(JET,(0,blend(self.chest,1241)[1]+16,1241),9)
            if k==3:
                # A continuous strap around the torso, with two shoulder ends.
                zs=[993,1025,1055,1100,1142,1175,1215,1254,1277,1294]
                mids=[-1.3,-1.0,-.78,-.38,-.10,.12,.39,.69,.88,1.28]
                for back in (0,1):
                    strap=self.chestband(HIDE,zs,[pi-a if back else a for a in mids],.173,16)
                    for edge in ('left','right'):self.piping(TAN,strap,1.9,edge)
                self.buckle(16,blend(self.chest,1173)[1]+22,1174,36,29)
                self.scarf(OAT)
        elif k==1:
            zs=[1030,1064,1100,1142,1175,1215,1254,1277,1294]
            angles=[.33,.34,.36,.4,.46,.49,.46,.34,.20] if female else [.47]*9
            self.chestband(TAN,zs,angles,.018,7)
            for z,a in zip(zs[1:7],angles[1:7]):
                self.dot(BRASS,self.chestpoint(z,a-.092,8),6.7)
            if female:self.yoke(OAT,False)
            self.ring(BRICK,[(1275,85,58,98),(1289,97,61,99),(1306,75,45,90)])
            self.dot(BRICK,(0,101 if female else 74,1277),16)
            for i in (-1,1):
                self.patch(BRICK,[[self.chestpoint(z,i*(a+r*t),38 if female else 17) for t in (-1,0,1)]
                                for z,a,r in ((1215,.34,.006),(1235,.27,.12),(1255,.17,.09),(1278,0,.05))],i>0)
        elif k==4:
            for back in (0,pi):
                for i,z in enumerate((1030,1084,1138,1192)):
                    for j in range(-3,4):
                        angle=back+j*.42
                        rows=[[self.chestpoint(h+(abs(t)*abs(t)*21 if female else abs(t)*4)*(1-(h-z)/58),
                                  angle+t*.208,raise_) for t in np.linspace(-1,1,7)]
                              for h,raise_ in ((z,16),(z+6,17),(z+46,10),(z+58,8))]
                        self.patch(BRASS,rows[:2],True)
                        self.patch(IRON if i%2==1 else SLATE,rows[1:],True)
                        self.dot(GOLD,self.chestpoint(z+13,angle,18),3.8)
            self.scarf(BRICK)

    def yoke(self,c,scallop):
        rows=[]
        for j in range(6):
            t=j/5
            row=[]
            for a in np.linspace(-pi,pi,65):
                w=5*cos(a*10) if scallop else 0
                y=(68+57*t)*cos(a)-15
                x=(66+t*111)*sin(a)
                z=1317-t*(36+46*abs(cos(a))**3+w)
                row.append((x,y,z))
            rows.append(row)
        self.patch(c,rows[::-1],True,True)
        self.piping(THREAD if scallop else FLAX,rows,3,'top')


    def sleeves(self, upper, liner=False):
        k,fem=self.style,self.female
        for side in (-1,1):
            def pt(x,r,a):
                if not upper and not liner:r*=.89
                y=np.interp(x,[110,210,300,485,515,545],[-21,-24,-28,-28,-21,-9])
                return [side*x,y+r*cos(a),1237+r*.92*sin(a)]
            def tube(c,spec,fold=0,slope=0):
                rows=[[pt(x+slope*cos(a+.3),r+fold*cos(8*a+x*.043),a) for a in np.linspace(-pi,pi,25)]
                      for x,r in spec]
                self.patch(c,rows,side==-1,True)
            if upper:
                end=([261,259,251,283,317,272,306] if fem else [319,342,342,315,333,338,340])[k]
                c=[OAT,LINEN,SILK,BLUE,NAVY,LINEN,OAT if fem else NAVY][k]
                puff=fem and k in (0,1,2,5,6)
                bell=fem and k==3
                edge=77 if bell else 51 if puff else 58
                tube(c,[(70,30),(103,60),(131,74),(157,76),(176,75),(196,71),
                        (end-48,78 if puff else 65),(end-30,76 if puff else 65),
                        (end-21,70 if puff else 66),(end-9,edge+2),(end,edge)],4.2 if puff else 2.6)
                hem=[OAT,LINEN,ROSE,OAT,NAVY,LINEN,TAN][k]
                tube(hem,[(end-9,edge+2),(end-2,edge+8),(end+16,edge+8),(end+22,edge+4),(end+20,edge-5)],1)
                if k in (0,1,5):
                    tube(c,[(end-26,70),(end-20,73),(end-6,edge+7),(end-3,edge+5)],1,4)
                else:tube(GOLD if k in (2,4) else FLAX,[(end+11,edge+9),(end+16,edge+9)])
                if k==4 or k==3 and side==1:
                    for i in reversed(range((3 if side>0 else 2) if k==4 else 2)):
                        x=92+31*i
                        r=98-5*i
                        angles=np.linspace(-.48,pi+.45,24)
                        rows=[[pt(x+offset+7*sin(a),rad-5*cos(a*2),a) for a in angles]
                              for offset,rad in [(0,r-19),(24,r),(54,r+1),(60,r+3),(60,r-7)]]
                        self.patch([HIDE,IRON][k-3],rows[:3],side<0)
                        self.patch(BRASS if k==4 else TAN,rows[2:],side<0)
                        self.dot(GOLD,rows[2][4],4)
            elif liner:
                if k in (3,4) or (not fem and k in (2,6)):
                    tube(DARK if k==3 else BODICE[k],[(262,43),(308,48),(330,51),(344,56),(353,48),
                          (368,55),(381,46),(411,44)],1.5)
            else:
                start=([379,395,421,360,346,460,369] if fem else [367,372,399,354,352,450,371])[k]
                end=504 if k!=5 else 499
                cloth=[CHESTNUT,WASH,RED,HIDE,NAVY,HIDE,CANVAS][k]
                r=[55,55,48,58,58,43,52][k]
                tube(cloth,[(start,r-7),(start+2,r),(start+12,r+1),(end-12,40),(end,40),(end+1,33)],1)
                for h,rad in [(start,r),(end-10,41)]:
                    tube([TAN,PINE,GOLD,CHESTNUT,HIDE,TAN,DARK][k],
                         [(h-2,rad),(h,rad+4),(h+8,rad+4),(h+10,rad+1)],.5,3 if k==1 else 0)
                if k in (1,3,5,6):
                    for t in ([.35,.65] if k!=5 else [.48]):
                        q=start+t*(end-start)
                        rad=r*(1-t)+41*t
                        tube([0,WASH,0,CHESTNUT,0,CHESTNUT,OAT][k],[(q-8,rad+4),(q+6,rad+5)],
                             .6,12*side if k in (1,3) else 3)
                        if k==3:self.dot(BRASS,pt(q+11,rad+5,.1),5)
                if k in (0,2):
                    for i in range(3):
                        for sign in [-1,1]:
                            pts=[]
                            for t in (0,.5,1):
                                h=.17+.215*(i+t)
                                pts.append(pt(start+(end-start)*h,r+(41-r)*h+4,sign*(t-.5)*.64))
                            self.cord(TAN if k==0 else THREAD,pts,2.6)
                            self.dot(GOLD,pts[0],3.3)
                if k==4:
                    rows=[[pt(x+8*cos(a*2),rad,a) for a in np.linspace(-.86,1.69,15)] for x,rad in
                          ((start-17,64),(start,65),(end-14,48),(end,44))]
                    self.patch(IRON,rows,side<0)
                    for edge in ('bottom','top','left','right'):self.piping(BRASS,rows,2.6,edge)
                if k in (3,4,5):self.dot(GOLD,pt(end-6,46,0),4)

    def bag(self,x,z,w,h):
        # Gusset and folded point flap. The opening is tucked behind the lip.
        y=147-abs(x)*.26
        rows=[[(x+w*t,y+9*(1-t*t)+depth,z+q) for t in np.linspace(-1,1,11)]
              for q,depth in [(0,-56),(0,-5),(7,0),(h-6,0),(h,-9),(h,-41)]]
        self.patch(CHESTNUT,rows,True)
        for side in (0,-1):
            line=[r[side] for r in rows]
            self.patch(HIDE,[[p,(p[0],y-58,p[2])] for p in line[1:5]],side==0)
            self.cord(TAN,line[1:5],1.8)
        flap=[[(x+w*t*1.04,y+9*(1-t*t)+depth,z+q+slope*abs(t)) for t in np.linspace(-1,1,11)]
              for q,depth,slope in [(h*.42,7,h*.22),(h-7,5,0),(h+3,-3,0),(h+4,-38,0)]]
        self.patch(HIDE,flap,True)
        self.piping(TAN,flap,2.8)
        self.dot(BRASS,(x,y+19,z+.5*h),7)
        if self.style==3:
            self.patch(CHESTNUT,[[(x+t,y+14,z+q) for t in (-9,9)] for q in (6,h*.54)],True)
            self.buckle(x,y+19,z+.27*h,24,17)

    def waist(self):
        k,female=self.style,self.female
        belt=[HIDE,INK,CHESTNUT,HIDE,BRICK,HIDE,RUST][k]
        self.ring(belt,[(967,150,119,131),(976,149,114,130),(1016,131,106,115),(1029,124,104,109)],n=40)
        start=len(self.p)
        if k<5:
            def panel(c,a0,a1,hem,amount=0,trim=FLAX,extra=0):
                rows=[]
                for h in (0,.024,.045,.1,.22,.38,.56,.72,.85,1):
                    row=[]
                    for t in np.linspace(0,1,max(9,int((a1-a0)*17))):
                        a=a0+t*(a1-a0)
                        depth=amount*(1-h*.92)*cos(16*a)+extra+4*sin(10*a+2*h)*(1-h)
                        r=np.interp(h,[0,.44,.81,1],[216,202,182,146])+depth
                        d=np.interp(h,[0,.48,.81,1],[184,170,152,115])+depth
                        z=hem(t,a)*(1-h)+978*h
                        row.append((r*sin(a),d*cos(a)-10,z))
                    rows.append(row)
                self.patch(trim,rows[:2],True)
                self.patch(c,rows[1:],True)
                for edge in ('left','right'):self.piping(trim,rows,2.3,edge)
                return rows
            if k==0:
                if female:
                    for j in [-1,1]:
                        panel(SAGE,-1.4+j*.68,1.4+j*.68,lambda t,a:688+116*abs(t*2-1)**1.5,5,FLAX,6*j)
                else:
                    panel(SAGE,-.7,1.68,lambda t,a:687+107*t+25*t*t,5)
                panel(SAGE,1.83,4.51,lambda t,a:841-31*sin(t*pi),4,PINE)
            elif k==1:
                if female:
                    panel(INK,-1.74,1.74,lambda t,a:587+156*(2*t-1)**4,3)
                else:
                    for side in [-1,1]:
                        panel(INK,.024 if side==1 else -1.62,1.62 if side==1 else -.024,lambda t,a:590+17*sin(a)**2,2)
                panel(INK,1.74,4.54,lambda t,a:666+36*cos(2*pi*t),3)
                pocket=[[(q,192-q*.34-21*j,708+156*j) for q in np.linspace(4,124,10)] for j in (0,.5,1)]
                self.patch(TEAL,pocket,True)
                self.piping(TAN,pocket,4,'top')
                towel=[[(-98+i*17-29*t,118+13*i-1.25*i*i+9*sin(i*2)+42*(1-t),708+288*t+5*sin(i*2))
                        for i in range(6)] for t in (0,.06,.08,.105,.12,.2,.5,.74,.89,1)]
                for j in range(len(towel)-1):self.patch(BRICK if j in (1,3) else OAT,towel[j:j+2],True)
            elif k==2:
                panel(RED,-pi,pi,lambda t,a:717+68*cos(a),11,GOLD)
                for side in [-1,1]:
                    mid=pi+side*.29 if female else side*.41
                    panel(SILK,mid-.27,mid+.27,lambda t,a:593+53*abs(t*2-1),3,THREAD,34)
                if female:panel(SILK,-2.45,2.45,lambda t,a:704-26*sin(a)**2,16,THREAD,15)
            elif k==3:
                for back in (0,pi):
                    for side in [-1,1]:
                        mid=back+side*.79
                        panel(BLUE,mid-.76,mid+.76,
                              lambda t,a:633+111*abs(t*2-1+side*.39)+side*25 if not female else
                              702+side*43+88*(t if side==1 else 1-t)**2,3,OAT)
            else:
                for back in (0,pi):
                    for j in range(-2,3):
                        a=back+j*.613
                        row=panel(IRON if j%2 else SLATE,a-.296,a+.296,
                                  lambda t,a:685+(62 if female else 38)*abs(2*t-1)+abs(j)*23,0,BRASS)
                        self.dot(GOLD,row[3][len(row[3])//2],5)
        if k==6 or k==4 or k==1:
            c=RUST if k!=1 else FLAX
            self.ring(c,[(943,163,131,149),(954,164,134,149),(967,158,127,141),(975,160,129,144),(993,150,120,132)])
            x=113 if k!=1 or female else 0
            sign=1 if x else -1
            for j in [-1,1]:
                y=135 if sign==1 else -173
                rows=[[(x+j*(32*(1-t)+5)+a*24,y+sign*(75*(1-t)+5*cos(a*4)),637+305*t+23*j+5*a)
                       for a in np.linspace(-1,1,9)] for t in np.linspace(0,1,10)]
                self.patch(c,rows,sign>0)
                self.piping(FLAX,rows,2,'left')
            self.dot(c,(x,sign*148,965),25,1.13)
        self.drape_panel=slice(start,len(self.p))
        if k!=6:
            self.ring(HIDE,[(981,151,118,135),(985,150,122,137),(1014,135,114,122),(1019,133,108,118)],n=40)
            self.buckle(1,127,1001,53,34)
            for side in [-1,1]:
                self.dot(TAN,(side*61,109,998),6)
        if k in (0,1,2,3,4):
            if k==0 and female:
                self.ring(CHESTNUT,[(852,7,130,-113),(865,42,160,-69),(909,51,162,-58),(938,31,144,-90),
                                     (956,22,137,-92),(972,38,146,-87)],-121,24,3)
                self.ring(TAN,[(939,32,145,-86),(952,33,147,-84)],-121)
            else:self.bag(-113,840 if k==3 else 880,61 if k==3 else 46,140 if k==3 else 102)
        if k==3:
            self.ring(PAPER,[(801,20,156,-116),(1006,21,157,-115),(1009,15,151,-121)],107,16)
            for z in (828,920):self.ring(CHESTNUT,[(z,27,161,-109),(z+16,27,161,-109)],107,16)
        if k==5:
            self.patch(HIDE,[[(x+t,y,z) for t in (-11,11)] for x,y,z in
                             [(130,127,813),(115,113,928),(87,99,997)]],True)


    def boots(self):
        k,f=self.style,self.female
        cloth=TROUSER[k]
        shoe=[CHESTNUT,HIDE,HIDE,HIDE,HIDE,TAN,HIDE][k]
        top=[278,158,213,391,348,159,321][k]
        # Both leg seams meet along a single saddle under the pelvis. Continue
        # the outside arches into one waistband instead of overlapping cylinders.
        seam=[]
        for side in [-1,1]:
            x=89*side
            rows=[]
            bag=[12,18,0 if f else 15,10,8,2 if f else 9,17][k]
            gather=439 if k in (6,4) or (k==2 and not f) else top+11
            if k==1:
                self.ring(DARK if not f else OAT,[(68,43,51,60),(93,42,41,55),(153,43,40,51),
                                      (175,50,47,60)],x,24,1.2)
            if gather>top:
                self.ring(OAT if k==6 else cloth,[(top-18,44,39,51),(gather-5,48,41,52),(gather+9,51,45,54)],x,24,1.2)
            for z,r,fold in [(gather-8,48,1),(gather+8,52,2),(gather+19,56+bag*.58,4),
                             (gather+31,57+bag,5),(gather+44,55+bag*.7,4),(gather+53,52+bag*.7,3),
                             (522,56+bag*.6,2),(537,59+bag*.8,4),(554,54+bag*.83,3),(572,63+bag,4),
                             (604,65+bag*.91,3),(695,75+bag*.46,2),(750,82+bag*.22,1.5),(786,86,1)]:
                row=[]
                for a in np.linspace(0,pi*2,33):
                    fit=sin(a*8+z*.032)+.6*cos(a*5-z*.053)
                    radius=r+fold*fit
                    row.append([side*(89+radius*sin(a)),(radius*1.02)*cos(a)-9+6*sin(z*.012),
                                z+fold*(2*sin(a*2+z*.013)+.8*cos(a*3))])
                rows.append(row)
            saddle=[(side*171*sin(a),104*cos(a)-9,836-26*sin(a)) for a in np.linspace(0,pi,17)]
            saddle.extend([(0,-104*cos(a)-9,836-43*sin(a)) for a in np.linspace(0,pi,17)[1:]])
            rows.append(saddle)
            ix=len(self.p)
            self.patch(cloth,rows,side==1,True)
            join=ix+(len(rows)-1)*33
            high=[saddle[:17]]
            for z,r,y,b in ((867,169,106,124),(896,159,106,128),(953,136,95,118),(986,123,87,98),(1015,106,83,86)):
                high.append([(side*r*sin(a),(y-b)/2+(y+b)/2*cos(a),z) for a in np.linspace(0,pi,17)])
            seam.append((join,len(self.p)))
            self.seams.extend((join+i,len(self.p)+i) for i in range(17))
            self.patch(cloth,high,side==1)
            self.cord(cloth,[row[8] for row in rows[2:]+high[1:]],1.8)
            if k==0 and side<0:
                patch=[[(x+t,y-abs(t)*.22,z+t*.105) for t in (-46,-38,0,37,44)]
                       for z,y in [(492,53),(515,60),(544,62),(580,75)]]
                self.patch(MOSS,patch,True)
                for edge in ('top','bottom','left','right'):self.piping(THREAD,patch,1.9,edge)
            boot=top if k!=1 else 84 if f else 105
            self.ring(LINING,[(2,3,46,-40),(3,49,151,68),(10,54,156,71),(21,53,152,69)],x,24)
            self.ring(CHESTNUT,[(18,54,153,70),(26,54,152,70)],x)
            self.ring(shoe,[(24,53,150,68),(41,53,147,67),(55,51,139,65),(68,48,111,64),
                          (74,45,94,63),(83,44,69,61),(boot,48 if k==1 else 45,51,59)],x,24,1.6)
            if k!=1:
                self.ring(shoe,[(82,45,68,60),(102,46,43,63),(111,49,48,66),(125,45,39,63),
                              (135,48,43,66),(boot-12,57,52,70),(boot,58,52,70)],x,24,2)
            self.ring(CHESTNUT,[(75,47,92,62),(87,48,68,61)],x)
            if k in (0,2,3,6):
                def turn(a):
                    if f:return 42*sin(a+.75) if k in (0,3) else 11*cos(3*a)
                    return 7*sin(a*2)
                cuff=[[(x+side*r*sin(a),-10+r*cos(a),z+turn(a)*t) for a in np.linspace(0,2*pi,33)]
                      for z,r,t in [(top-63,62,1),(top-63,74,1),(top-54,73,.93),(top,68,.2),
                                  (top+9,62,.18),(top+9,51,.18)]]
                self.patch(shoe,cuff,side>0,True)
                self.cord(TAN,cuff[2],2)
            if k==3:
                for j in range(1+f):
                    rows=[[(x+side*58*sin(a),-10+63*cos(a),174+65*j+q+32*cos(a+.9)) for a in np.linspace(0,pi*2,29)]
                          for q in (0,17)]
                    self.patch(CHESTNUT,rows,side>0,True)
                    self.buckle(x,57,204+65*j,24,17)
            if k in (1,2,5):
                if k==5:
                    for z,y in [(77,93),(93,65),(114,53)]:
                        for t in (-1,1):
                            self.cord(HIDE,[(x+t*20,y,z),(x,y-3,z+6),(x-t*20,y-10,z+13)],2.4)
                else:
                    self.buckle(x,84,80,32 if not f else 24,15)
            if k==4:
                for z in (125,308,454):
                    self.ring(CHESTNUT,[(z,63,63,79),(z+21,64,63,79)],x)
                for z,h in ((115,245),(406,112)):
                    rows=[]
                    for t in [0,.08,.28,.62,.84,1]:
                        row=[]
                        for a in np.linspace(-1.32,1.32,13):
                            r=(60+10*t)*(1-.29*abs(2*t-1)) if h>150 else 67*(1-.13*abs(2*t-1))
                            row.append((x+r*sin(a),r*cos(a)+19+11*(1-abs(a)),z+t*h+abs(a)*(17 if h>150 else 8)*(1-t*2)))
                        rows.append(row)
                    self.patch(IRON if h>150 else SLATE,rows,True)
                    for edge in ('bottom','top','left','right'):self.piping(BRASS,rows,3,edge)
                    self.cord(GOLD,[a[6] for a in rows],2)
        (a,c),(b,d)=seam
        self.seams.extend((a+i,b+i) for i in range(16,33))
        self.seams.extend((c+j,d+j) for j in range(102) if j%17 in (0,16))

    def hat(self):
        k,f=self.style,self.female
        c=[FLEECE,STRAW,KNIT][k]
        z=1479 if f else 1482
        def brim(col,profile,ripple=0):
            rows=[]
            for h,r,offset in profile:
                row=[]
                for a in np.linspace(-pi,pi,57):
                    tilt=-.13*r*sin(a) if not k else .02*r*sin(a)
                    row.append((r*sin(a)+offset,1.095*r*cos(a)-16,
                           z+h+tilt+r*.12*cos(a)+ripple*cos(a*5+.4)))
                rows.append(row)
            self.patch(col,rows,True,True)
        if k==0:
            brim(c,[(12,113,0),(21,135,8),(34,149,15),(54,145,19),(78,120,23),(93,86,18),(108,33,11),(112,1,9)],4+f*2)
            brim(HIDE,[(0,112,0),(8,116,0),(22,117,0)])
            brim(TAN,[(5,116,0),(8,117,0)])
        elif k==1:
            brim(c,[(0,105,0),(1,151,0),(-7,190,0),(-28,232 if not f else 219,0),
                     (-33,229 if not f else 217,0)],7+f*6)
            brim(c,[(0,118,0),(38,115,0),(81,105,0),(109,85,0),(111,40,0),(112,1,0)])
            brim(RIBBON,[(4,120,0),(30,119,0)])
            for h in (4,26): brim(FLAX,[(h,121,0),(h+4,121,0)])
        else:
            s=-1 if f else 1
            brim(c,[(4,119,0),(32,126,0),(59,119,3*s),(92,101,15*s),(110,70,55*s),
                    (101,55,95*s),(61,37,151*s),(0,17,171*s),(-33+f*29,6,170*s)])
            brim(OAT,[(-9,114,0),(-6,122,0),(15,126,0),(26,122,0),(29,114,0)])
            self.dot(FLAX,(s*170,-18,z-40+28*f),11)
            self.ring(OAT,[(z-91+28*f,18,1,35),(z-47+28*f,8,-11,23)],170*s,18,2)
        if f and k!=2:
            col=RIBBON if k else CHESTNUT
            for t in (-1,1):
                self.cord(col,[(0,-159,z+21),(50*t,-184,z+30),(52*t,-189,z+8),(0,-159,z+13)],7)
                self.cord(col,[(0,-175,z+10),(t*19,-199,z-49),(t*29,-206,z-90)],8)
            self.dot(col,(0,-175,z+10),14)

    def cape(self):
        k,f=self.style,self.female
        col=[FLEECE,TEAL,RUST][k]
        self.ring(col,[(1270,144,106,130),(1326,88,53,105),(1350,69,39,90)],n=44,fold=3)
        self.ring(FLAX,[(1343,78,44,99),(1352,72,43,93)])
        for layer in [0,1]:
            rows=[]
            for t in np.linspace(0,1,18):
                row=[]
                for u in np.linspace(-1,1,85):
                    a=u*(pi-.24-.16*t)
                    if k==1 and not layer:a=u*(pi-.38-1.5*min(1,t*4.7))
                    if k==2:
                        a+=.66
                        if not layer:a=.43+1.57*u
                    end=[1053,504,1102][k]+(91 if layer else 0)
                    if k==1 and layer:end=1132-105*cos(a)
                    if k==2:end-=max(0,cos(a-1.1))**2*(128 if layer else 457)
                    end+=f*21+(13 if f else 6)*cos(12*a+.5)
                    z=1327+(end-1327)*t
                    w=np.interp(z,[440,975,1120,1200,1257,1302,1327],[330,304,281,254,234,182,84])
                    d=np.interp(z,[440,975,1120,1200,1257,1302,1327],[319,196,194,175,157,128,89])
                    # Below the shoulder line, sweep long tails behind the elbows.
                    if not layer and k>0:
                        # Allow the hem of an asymmetric skirt to swing
                        # behind either leg during a long stride.
                        if k==1:
                            d+=np.interp(z,[490,715,882,1020,1160,1280],[78,105,116,102,17,0])
                        else:
                            d+=max(0,115*(1-abs(z-1010)/370))
                        w-=52*min(1,max(0,(1210-z)/170))
                        if k==2:a-=.67*min(1,t*3.)
                    else:
                        w+=max(0,42*(1-abs(z-1170)/135))
                    fold=(2+15*t)*cos(13*a+.87*t)+7*sin(8*a-4*t)+layer*17
                    row.append(((w+fold)*sin(a),-(d+fold)*cos(a)-15,z))
                rows.append(row)
            self.patch(col,rows,True)
            for edge in ('left','right'):self.piping(FLAX,rows,6,edge)
            if k==1 and layer:
                # End the gold binding at each shoulder seam. The back of
                # this yoke disappears under the hanging hood.
                edge=rows[-1]
                self.cord(FLAX,edge[:29],6)
                self.cord(FLAX,edge[-29:],6)
            else:
                self.piping(FLAX,rows,6,'top')
        # Embossed catches sit outside both mantle layers, including the
        # overlapping front of the cross-body wrap.
        for x,y,r in ([(-89,136,31)] if k==2 else [(-35,126,21),(35,126,21)]):
            self.dot(BRASS,(x,y,1273),r)
            self.cord(GOLD,[(x+r*.83*sin(a),y+.61*r,1273+r*.83*cos(a))
                            for a in np.linspace(0,2*pi,21)],3)
            self.dot(GOLD,(x,y+r,1273),r*.42)
        if k!=2:
            self.cord(GOLD,[(-30,142,1270),(0,142,1260),(30,142,1270)],4)
        if k==1:
            # The folded hood lies on the back, following the depth of the
            # pleats. Turn both ends under the shoulder seams.
            for q in range(3):
                hood=[]
                for t in (0,.18,.45,.72,1):
                    row=[]
                    for a in np.linspace(-1.48,1.48,37):
                        c=cos(a)
                        x=sin(a)*(187-18*q-12*t)
                        z=1288+q*7+14*t-c*c*(191-53*q-59*t)
                        y=-78-c*(207-23*q+23*sin(t*pi)-16*t)
                        row.append((x,y,z))
                    hood.append(row)
                self.patch(TEAL,hood,True)
                self.piping(TEAL,hood,8)
            # Open front falls on either side of the belt. Leave the arms
            # and the forward reach unobstructed between front and back.
            for side in (-1,1):
                panels=[]
                for t in np.linspace(0,1,23):
                    z=1262-738*t
                    row=[]
                    for q in np.linspace(0,1,15):
                        a=.19+.15*t+q*(.56-.11*t)
                        radius=177+99*t+13*sin(12*q+2*t)+20*sin(t*pi)-59*max(0,1-t*8)
                        row.append((side*radius*sin(a),radius*cos(a)-9,z+14*sin(3*pi*q)*t+19*f*t))
                    panels.append(row)
                start=len(self.p)
                self.patch(TEAL,panels,side<0)
                for edge in ('left','top'):self.piping(FLAX,panels,6,edge)
                self.front_panels.append((side,slice(start,len(self.p))))
            self.buckle(0,195,1173,83,15)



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
        if cloth.cut == "hat":
            cloth.ids = np.zeros((len(cloth.p),4),dtype=int)
            cloth.weights = np.tile([1.,0.,0.,0.], (len(cloth.p),1))
            cloth.bones = ['Head']
            return cloth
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
        if cloth.cut == "cape":
            x,y,z=cloth.p.T
            chest=np.clip((z-.907)/.22,0,1)
            upper=np.clip((abs(x)-.19)/.1,0,.18)*chest
            w[:]=0
            w[:,self.names.index("Hips")]=1-chest
            w[:,self.names.index("Chest")]=chest-upper
            for axis,side in ((1,'L'),(-1,'R')):
                w[:,self.names.index('Arm_'+side)]=upper*(axis*x>0)
            for direction, panel in cloth.front_panels:
                # Rotate each loose front with its own thigh when walking.
                leg=np.interp(z[panel],[.52,.79,.93],[.83,.45,0.])
                w[panel]*=(1-leg[:,None])
                side='L' if direction>0 else 'R'
                w[panel,self.names.index('Upper_Leg_'+side)]=leg
        ids = np.argsort(-w)[:,:4]
        value = np.take_along_axis(w,ids,axis=1)
        value /= value.sum(axis=1)[:,None]
        ids[value==0] = np.broadcast_to(ids[:,:1],ids.shape)[value==0]
        keep,renumber = np.unique(ids,return_inverse=True)
        cloth.bones = [self.names[i] for i in keep]
        cloth.ids = renumber.reshape(-1,4)
        cloth.weights = value
        return cloth
