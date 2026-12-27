"""Original P09 tailoring patterns. Units are mm, ordered right, forward, up.
Run author_residents.py with the rest pose measurements from fit_residents.py.
The profiles define cut, ease, folds, seams and trim independently of the rig.
"""
from math import copysign, cos, sin, pi, sqrt
import numpy as np

from textiles import (OAT, FLAX, SAGE, PINE, BLUE, INK, ROSE, BRICK, CHESTNUT, HIDE,
    GOLD, BRASS, IRON, SLATE, LINING, RED, CANVAS, TWILL, SILK, SHALE, LINEN,
    NAVY, WOOD, STRAW, JET, TEAL, FLEECE, KNIT, PAPER, RUST, TAN, WASH, DARK,
    THREAD, RIBBON, MOSS, GRID)

SETS = ('orchard', 'hearth', 'village', 'ridge', 'watch', 'linen', 'wool')
SLOTS = ('shirt', 'waist', 'cuffs', 'boots')
EXTRAS = ('moss_beret','summer_hat','ember_cap','moss_cape','wayfarer_cape','ember_cape')
BODICE = [SAGE, LINEN, SILK, BLUE, NAVY, LINEN, NAVY, TEAL, INK]
TROUSER = [CANVAS, TWILL, SHALE, LINEN, SHALE, SHALE, WOOD, SHALE, TWILL]


def blend(table, x):
    return np.array([np.interp(x, *[table[:, i] for i in (0, j)]) for j in range(1, len(table[0]))])


class Pattern:
    def __init__(self, style, piece, female):
        self.p, self.uv, self.faces, self.seams = [], [], [], []
        self.style, self.female = style, female
        self.drape_panel = None
        self.split_panels = []
        self.hangers = []
        self.front_panels = []
        self.train = None
        self.cut = piece
        # P09 replaces the trunk under a shirt. Follow the actual waist,
        # rib cage and shoulder slope rather than expanding the whole mesh.
        # Left/right radius, forward and rear extent in the neutral rig.
        self.chest = np.array([
            (905, 153, 95, 121), (935, 142, 93, 118), (965, 129, 89, 109),
            (986, 118, 85, 98), (1014, 103, 82, 82), (1026, 98, 83, 76),
            (1055, 95, 88, 67), (1100, 98, 96, 67), (1142, 105, 120, 81),
            (1175, 111, 121, 90), (1215, 124, 91, 96), (1254, 143, 56, 96),
            (1277, 137, 38, 91), (1294, 76, 29, 77), (1301, 48, 21, 71)
        ] if female else [
            (905, 146, 94, 115), (935, 136, 92, 113), (965, 125, 88, 106),
            (986, 117, 84, 98), (1014, 105, 82, 83), (1026, 103, 84, 79),
            (1055, 102, 89, 75), (1100, 106, 95, 78), (1142, 116, 98, 89),
            (1175, 123, 97, 101), (1215, 136, 82, 108), (1254, 149, 62, 108),
            (1277, 144, 41, 99), (1294, 78, 32, 76), (1301, 48, 21, 71)])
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
        if self.cut == 'waist' and self.female:
            # Higher natural waist and a steeper transition over the hips.
            x, y, z = self.p.T
            x *= np.interp(z, [.8,.87,.933,.99,1.03], [1,1.02,1.025,.992,.932])
            y *= np.interp(z, [.8,.9,.975,1.03], [1,1.035,1,.974])
            z += .008*np.clip((z-.87)/.13,0,1)
        if self.cut != 'boots':
            return
        # Follow the leg about its own axis. The boot stays on the ground.
        x, f, z = self.p.T
        height = [0,.095,.155,.28,.38,.46,.52,.565,.69,.78,.81]
        width = np.interp(z, height,
            [.94,.92,.83,.86,.91,.88,.84,.87,.94,.94,1] if self.female else
            [1,.98,.89,.91,.96,.93,.88,.89,.93,.92,1])
        mid = .089*np.sign(x)
        leg = np.clip((.81-z)/.045,0,1)
        x[:] = (x-mid)*width + mid - np.sign(x)*.006*leg
        depth = np.interp(z, height,
            [.95,.96,.88,.91,.96,.95,.95,.93,.99,1,1] if self.female else
            [1,1,.9,.95,1,1,1,.99,1.01,1,1])
        f[:] = f*depth - np.interp(z,[0,.105,.23,.35,.45,.53,.66],[0,0,.008,.013,.009,0,0])
        if self.female:
            z[:] += .034*np.maximum(0,1-np.abs(z-.315)/.235)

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
        # The lower edge rests against the shirt, with a bias fold across
        # the front. Wrap back in to the neck before turning the lip under.
        rows=[]
        for t,roll in [(0,1),(.04,5),(.16,6),(.31,0),(.37,5),(.54,9),
                       (.66,3),(.73,6),(.92,7),(1,5),(1,-6)]:
            row=[]
            for a in np.linspace(-pi,pi,49):
                front=max(0,cos(a+.08))
                low=1289-(92 if self.style==4 else 75)*front**4
                h=low+(1337-low)*t+6*sin(2*a+4*t)+6*cos(a)*sin(pi*t)
                base=self.chestpoint(low,a,8)
                rx=62 if self.female else 67
                x=base[0]*(1-t)+(rx*sin(a))*t+roll*sin(a)
                y=base[1]*(1-t)+(-26+rx*cos(a))*t+roll*cos(a)
                row.append((x,y,h))
            rows.append(row)
        self.patch(c,rows,True,True)
        self.piping(c,rows,2)
        self.cord(c,rows[4],2.1)

    def shirt(self):
        k=self.style
        female=self.female
        cloth=BODICE[k]
        bottom=[935,958,946,930,948,940,901,940,946][k]+female*6
        # Folds radiate from the two side seams and stop at the belt.
        # Keep the placket flat so closures and embroidery stay in contact.
        rows=[]
        for z in [bottom,bottom+7,974,990,1013,1026,1032,1040,1047,1054,1063,1075,
                  1090,1110,1142,1175,1215,1254,1277,1294,1301]:
            row=[]
            for a in np.linspace(-pi,pi,49):
                slack=np.interp(z,[936,983,1026,1036,1054,1090,1142,1200,1301],
                                  [2,1,0,4,2,1.4,.8,.4,0])
                side=sin(a)
                t=z-1041-14*sin(2*a+.45)-7*sin(3*a+.3)
                # A compressed ridge, a hollow and a weaker second fold.
                crease=np.interp(t,[-13,-6,1,10,17,26,42],[0,-1,6,-2,0,3,0],left=0,right=0)
                grain=cos(a*9+.9*side+.011*z)+.51*sin(a*13-.018*z)
                w=(.78*slack*(grain+1)+crease)*(.13+.87*side**2)
                offset=w*(1.35 if k in (1,5) else 1)
                h=z+slack*sin(a*5+.6)*.54
                row.append(self.chestpoint(h,a,offset))
            rows.append(row)
        self.patch(cloth,rows,True,True)
        self.piping(FLAX if k in (2,3,6) else cloth,rows,3.5)
        self.sleeves(True)
        self.sleeves(False,True)
        # Neck and folded collar. The standing band lies behind a lapel or scarf.
        collar=OAT if k in (0,1,2,5,6,7,8) else cloth
        self.ring(collar,[(1284,84,46,86),(1299,65,41,83),(1319,62,39,80),(1324,64,41,81),(1322,51,26,66)])
        # Shoulder seam between the sleeve cap and the neck. Cover the
        # exposed edge of the original shoulder when the arm is lowered.
        for side in (-1,1):
            rows=[]
            cap=[(47,1303,53),(78,1305,60),(107,1302,61),(137,1298,59),(163,1290,51)]
            if k==8 and female:
                cap=[(47,1303,53),(78,1305,60),(91,1304,59),(111,1295,49)]
            for x,z,d in cap:
                rows.append([(side*x,-24+d*sin(a),z-57*(1-cos(a))) for a in np.linspace(-1.59,1.59,14)])
            self.patch(cloth,rows,side<0)

        self.ring(FLAX,[(1318,64,41,82),(1322,65,42,83)])
        if k >= len(SETS):
            return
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
                    strap=self.chestband(HIDE,zs,[pi-a if back else a for a in mids],.166,13)
                    for edge in ('left','right'):self.piping(TAN,strap,1.9,edge)
                # Follow the slope of the shoulder strap with its keeper.
                x,y,z=self.chestpoint(1175,.119,16)
                begin=len(self.p)
                self.buckle(x,y,z,34,26)
                for j in range(begin,len(self.p)):
                    u,v,h=self.p[j]
                    tx=x+.72*(u-x)-.69*(h-z)
                    tz=z+.69*(u-x)+.72*(h-z)
                    r,front,back=blend(self.chest,tz)
                    ty=(front-back)/2+((front+back)/2+16)*sqrt(max(0,1-(tx/(r+16))**2))
                    self.p[j]=(tx,ty+v-y,tz)
                # Side seams terminate in the shoulder. Narrow stitches
                # across the dart keep the unarmoured side legible.
                for side in (-1,1):
                    seam=[self.chestpoint(h,side*a,3) for h,a in
                          [(1015,.7),(1062,.73),(1100,.74),(1142,.78),(1175,.78),
                           (1215,.81),(1254,.83),(1277,.85),(1294,.97)]]
                    self.cord(TEAL,seam,2.4)
                    self.cord(FLAX,[(x+side*2,y,z) for x,y,z in seam],1.1)
                for h in (1174,1206,1238,1264):
                    self.cord(FLAX,[self.chestpoint(h+t*4,-.813+t*.055,6) for t in (-1,0,1)],2.1)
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
                z=1319-t*(21+56*abs(cos(a))**3+w)+6*sin(pi*t)
                row.append((x,y,z))
            rows.append(row)
        self.patch(c,rows[::-1],True,True)
        self.piping(THREAD if scallop else FLAX,rows,3,'top')


    def sleeves(self, upper, liner=False):
        k,fem=self.style,self.female
        for side in (-1,1):
            def pt(x,r,a):
                # The body arm is still visible below a short sleeve. Size
                # the cuff around the actual taper of the forearm and wrist.
                y=np.interp(x,[110,210,300,380,485,515,545],[-21,-27,-30,-29,-28,-21,-9])
                z=np.interp(x,[110,210,333,411,485],[1238,1240,1242,1244,1243])
                if not upper and not liner:
                    r*=np.interp(x,[345,407,455,485,504],[.79,.79,.70,.67,.71])*(.96 if fem else 1)
                return [side*x,y+r*cos(a),z+r*.93*sin(a)]
            def tube(c,spec,fold=0,slope=0):
                rows=[[pt(x+slope*cos(a+.3),r+fold*cos(8*a+x*.043),a) for a in np.linspace(-pi,pi,25)]
                      for x,r in spec]
                self.patch(c,rows,side==-1,True)
            if upper:
                end=([261,259,251,283,317,272,306] if fem else [319,342,342,315,333,338,340])[k]
                c=[OAT,LINEN,SILK,BLUE,NAVY,LINEN,OAT if fem else NAVY][k]
                puff=fem and k in (0,1,2,5,6)
                bell=fem and k==3
                edge=53 if bell else 40 if puff else 47
                cap=56 if fem else 60
                roll=61 if puff else edge+4
                tube(c,[(82,24),(105,49),(133,cap),(153,cap+1),(174,cap-2),(196,cap-4),
                        (end-48,roll),(end-30,roll+1),(end-21,roll-1),(end-9,edge+2),(end,edge)],
                        3.4 if puff else 1.9)
                if k==0:
                    # Finish the armhole at the boundary of vest and linen.
                    tube(SAGE,[(105,46),(141,65),(155,66),(161,55)],1,5)
                    tube(PINE,[(150,67),(158,67),(161,58)],1,5)
                hem=[OAT,LINEN,ROSE,OAT,NAVY,LINEN,TAN][k]
                tube(hem,[(end-9,edge+2),(end-2,edge+5),(end+16,edge+5),(end+22,edge+2),(end+20,edge-5)],1)
                if k in (0,1,5):
                    tube(c,[(end-26,roll-1),(end-20,roll+3),(end-6,edge+6),(end-3,edge+4)],1,4)
                else:tube(GOLD if k in (2,4) else FLAX,[(end+11,edge+6),(end+16,edge+6)])
                if k==3:
                    # Narrow leather tab holding back the short sleeve.
                    mid=end-62
                    edge=57 if fem else 53
                    tab=[[pt(mid+q,edge+d+1.9*cos(8*a+(mid+q)*.043),a) for a in np.linspace(.65,1.85,12)]
                         for q,d in [(-9,-2),(-7,3),(7,3),(9,-2)]]
                    self.patch(HIDE,tab,side==-1)
                    self.dot(BRASS,tab[1][3],5)
                if k==4 or k==3 and side==1:
                    for i in reversed(range((3 if side>0 else 2) if k==4 else 2)):
                        x=91+34*i
                        r=76-6*i
                        angles=np.linspace(-.31,pi+.34,24)
                        rows=[[pt(x+offset+7*sin(a),rad-4*cos(a*2),a) for a in angles]
                              for offset,rad in [(0,r-19),(24,r),(54,r+1),(60,r+3),(60,r-7)]]
                        self.patch([HIDE,IRON][k-3],rows[:3],side<0)
                        self.patch(BRASS if k==4 else TAN,rows[2:],side<0)
                        self.dot(GOLD,rows[2][4],4)
                        self.piping(BRASS if k==4 else TAN,rows[:3],2.4,'top')
                        if k==3:
                            self.piping(TAN,rows,2,'left')
                            self.piping(TAN,rows,2,'right')
                            self.dot(GOLD,rows[2][18],4.5)
            elif liner:
                if k in (3,4) or (not fem and k in (2,6)):
                    tube(DARK if k==3 else BODICE[k],[(244,38),(280,41),(314,40),(330,44),(344,41),
                          (355,44),(368,41),(383,39),(401,37),(411,34)],1.5)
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
                if k==3:
                    for a in (.41,1.9):
                        self.cord(TAN,[pt(start+(end-start)*t,r+(40-r)*t+2,a) for t in np.linspace(0,1,10)],1.6)
                    for t in (.36,.7):
                        x=start+t*(end-start)
                        self.dot(BRASS,pt(x+10,r+(41-r)*t+6,.18),4.2)

    def bag(self,x,z,w,h):
        # Gusset and folded point flap. The opening is tucked behind the lip.
        # A side pouch is hung close against the hip, canted to the belt.
        start=len(self.p)
        y=128-abs(x)*.23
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
            for dx in (-1,1):
                self.cord(TAN,[(x+dx*9,y+17,z+h*.76+7),(x-dx*9,y+17,z+h*.76-7)],1.4)
            for sign in (-1,1):
                self.dot(BRASS,(x+sign*.82*w,y+8,z+.72*h),3)
        for i in range(start,len(self.p)):
            u,v,q=self.p[i]
            # Rotate the outer corner back towards the hip.
            self.p[i]=(x+.89*(u-x)-.455*(v-y),y+.455*(u-x)+.89*(v-y),q+.1*(u-x))
        self.hangers.append((-1,slice(start,len(self.p))))

    def waist(self):
        k,female=self.style,self.female
        belt=[HIDE,INK,CHESTNUT,HIDE,BRICK,HIDE,RUST][k]
        self.ring(belt,[(962,137,97,116),(969,135,99,118),(985,127,96,109),
                        (1016,114,92,95),(1028,112,91,89),(1028,102,82,76)],n=40)
        start=len(self.p)
        if k<5:
            def panel(c,a0,a1,hem,amount=0,trim=FLAX,extra=0,split=0):
                # At the seat wrap the pelvis. Below it the long grain
                # falls vertically. Sample at physical heights so a short
                # panel meets the long one at the same side seam.
                start=len(self.p)
                rows=[]
                for h in (0,.026,.055,.12,.24,.4,.55,.68,.78,.86,.94,1):
                    row=[]
                    for t in np.linspace(0,1,max(9,int((a1-a0)*17))):
                        a=a0+t*(a1-a0)
                        z=hem(t,a)*(1-h)+975*h
                        loose=np.clip((879-z)/115,0,1)
                        gather=np.clip((975-z)/76,0,1)
                        wide=(12 if k==2 else 9 if k==0 else 4 if k==4 else 0)*loose
                        ripple=(amount*cos(16*a+1.1*h)+extra+3*sin(9*a+2*h))*gather
                        r=np.interp(z,[570,685,750,805,833,875,940,975],
                                      [153,164,169,171,170,165,147,128])+wide+ripple
                        d=np.interp(z,[570,720,790,835,886,940,975],
                                      [97,101,106,111,117,111,101])+wide+ripple
                        # Flatten over each thigh and curl the two free
                        # edges back in towards the opening.
                        s=sin(a)
                        if split:
                            gap=(.14 if female else .11)*np.clip((916-z)/261,0,1)
                            bias=.082*min(1,(975-z)/166) if female and k==3 else 0
                            s+=(split*gap+bias)*(1-abs(s))**4
                        outer=sqrt(max(0,1-s*s))
                        curve=(1-loose)*outer + loose*max(0,1-abs(s)**3)**.41
                        dip=loose*(1-abs(s))**5*(19 if split else 6)
                        y=copysign(d*curve-dip,cos(a))-10
                        if k==0:
                            # Turn over the apron edge across the crown of
                            # the thigh without lifting the side hems.
                            y+=9*max(0,cos(a))**2*loose*(1-h)
                        if k==3 and abs(cos(a))<1e-6:
                            y=-10
                        row.append((r*s,y,z))
                    rows.append(row)
                self.patch(trim,rows[:2],True)
                self.patch(c,rows[1:],True)
                if k!=3:
                    for edge in ('left','right'):self.piping(trim,rows,2.3,edge)
                else:
                    # Bind the free edge in the same cloth as the hem. The
                    # return is folded underneath rather than a bare plane.
                    edge=0 if abs(sin(a0))<.5 else -1
                    bias=[]
                    for line in rows:
                        a,b=np.array(line[edge]),np.array(line[1 if edge==0 else -2])
                        n=np.array([a[0],a[1],0.])
                        n/=max(1,np.linalg.norm(n))
                        bias.append((a-3*n,a+1.6*n,b+1.8*n))
                    self.patch(OAT,bias,edge==0)
                    self.cord(FLAX,rows[1],1.5)
                if split:
                    self.split_panels.append((split,slice(start,len(self.p))))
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
                    for side in (-1,1):
                        angles=(.024,1.62) if side==1 else (-1.62,-.024)
                        panel(INK,*angles,lambda t,a:590+17*sin(a)**2,2,split=side)
                panel(INK,1.74,4.54,lambda t,a:666+36*cos(2*pi*t),3)
                pocket=[[(q,109-(q/124)**3*23,708+156*j) for q in np.linspace(4,124,10)] for j in (0,.5,1)]
                self.patch(TEAL,pocket,True)
                self.piping(TAN,pocket,4,'top')
                towel=[[(-98+i*17-29*t,78+9*i-i*i+7*sin(i*2)+16*(1-t),708+288*t+5*sin(i*2))
                        for i in range(6)] for t in (0,.06,.08,.105,.12,.2,.5,.74,.89,1)]
                for j in range(len(towel)-1):self.patch(BRICK if j in (1,3) else OAT,towel[j:j+2],True)
            elif k==2:
                panel(RED,-pi,pi,lambda t,a:717+68*cos(a),11,GOLD)
                for side in [-1,1]:
                    mid=pi+side*.29 if female else side*.41
                    panel(SILK,mid-.27,mid+.27,lambda t,a:593+53*abs(t*2-1),6,THREAD,22)
                if female:panel(SILK,-2.45,2.45,lambda t,a:704-26*sin(a)**2,12,THREAD,11)
            elif k==3:
                # Share the exact side seam, from the upper hip to the hem.
                # Only the front and rear slits have independent corners.
                for side in [-1,1]:
                    for back in (False,True):
                        def hem(t,a):
                            inner=t if (side==1) != back else 1-t
                            if female:
                                return 681+side*38+98*inner**2+38*(1-inner)**6
                            return 633+abs(inner-.31)*169+side*20
                        ends=(pi/2,pi-.024) if back else (.024,pi/2)
                        a0,a1=sorted(side*v for v in ends)
                        panel(BLUE,a0,a1,hem,2,OAT,split=side)
            else:
                for back in (0,pi):
                    for j in range(-2,3):
                        a=back+j*.613
                        row=panel(IRON if j%2 else SLATE,a-.296,a+.296,
                                  lambda t,a:685+(62 if female else 38)*abs(2*t-1)+abs(j)*23,0,BRASS)
                        self.dot(GOLD,row[3][len(row[3])//2],5)
        if k==6 or k==4 or k==1:
            c=RUST if k!=1 else FLAX
            self.ring(c,[(943,145,104,121),(954,146,105,121),(967,140,103,119),
                         (975,138,102,118),(993,126,96,110)])
            x=98 if k!=1 or female else 0
            sign=1 if x else -1
            for j in [-1,1]:
                y=84 if sign==1 else -115
                rows=[[(x+j*(32*(1-t)+5)+a*24,y+sign*(20*(1-t)+5*cos(a*4)),637+305*t+23*j+5*a)
                       for a in np.linspace(-1,1,9)] for t in np.linspace(0,1,10)]
                self.patch(c,rows,sign>0)
                self.piping(FLAX,rows,2,'left')
            self.dot(c,(x,100 if sign==1 else -118,965),21,1.13)
        self.drape_panel=slice(start,len(self.p))
        if k!=6:
            self.ring(HIDE,[(978,133,101,115),(983,134,103,115),(1015,120,98,101),(1020,117,95,96)],n=40)
            self.buckle(1,104,1001,51,32)
            for side in [-1,1]:
                self.dot(BRASS,(side*55,91,998),5)
        if k in (0,1,2,3,4):
            if k==0 and female:
                self.ring(CHESTNUT,[(852,7,95,-81),(865,42,130,-45),(909,48,128,-32),(938,31,116,-58),
                                     (956,22,107,-64),(972,38,116,-57)],-106,24,3)
                self.ring(TAN,[(939,32,117,-54),(952,33,119,-52)],-106)
            else:self.bag(-100,840 if k==3 else 880,53 if k==3 else 46,140 if k==3 else 102)
        if k==3:
            # A map roll rests in a leather carrier hung from the belt.
            # A second, slanted strap joins the two belt loops.
            rows=[]
            for q in (-13,-11,8,11):
                row=[]
                for a in np.linspace(-1.15,1.08,25):
                    z=952+q+22*sin(a)
                    row.append(((151-18*sin(a))*sin(a),(117-12*sin(a))*cos(a)-7,z))
                rows.append(row)
            self.patch(HIDE,rows,True)
            self.piping(TAN,rows,1.7)
            self.dot(GOLD,rows[2][15],4)
            for side in (-1,1):
                start=len(self.p)
                rows=[[(side*(x+t),y-t*.74,z) for t in (-12,-10,0,10,12)]
                      for x,y,z in [(94,84,880),(91,86,946),(82,89,982),(79,83,1022),(76,62,1023)]]
                self.patch(HIDE,rows,side>0)
                self.dot(BRASS,(side*80,88,1001),5)
                self.hangers.append((side,slice(start,len(self.p))))
            start=len(self.p)
            self.ring(PAPER,[(810,17,125,-91),(969,18,126,-90),(973,12,120,-96)],96,16)
            self.ring(TAN,[(800,5,113,-103),(800,22,130,-86),(818,22,130,-86)],96,20)
            for z in (830,916):
                self.ring(CHESTNUT,[(z,19,127,-89),(z+3,23,131,-85),
                                   (z+20,23,131,-85),(z+22,18,126,-90)],96,20)
            for i in range(start,len(self.p)):
                x,y,z=self.p[i]
                self.p[i]=(x+.12*(966-z),y+.08*(966-z),z)
            self.hangers.append((1,slice(start,len(self.p))))
        if k==5:
            self.patch(HIDE,[[(x+t,y,z) for t in (-11,11)] for x,y,z in
                             [(129,71,813),(112,64,928),(84,71,997)]],True)


    def boots(self):
        k,f=self.style,self.female
        cloth=TROUSER[k]
        shoe=[CHESTNUT,HIDE,HIDE,HIDE,HIDE,TAN,HIDE,HIDE,CHESTNUT][k]
        top=[278,158,213,391,348,159,321,359,110 if f else 161][k]
        # Both leg seams meet along a single saddle under the pelvis. Continue
        # the outside arches into one waistband instead of overlapping cylinders.
        seam=[]
        for side in [-1,1]:
            x=89*side
            rows=[]
            bag=[10,15,0 if f else 11,7,6,2 if f else 9,15,5 if f else 8,0 if f else 5][k]
            gather=439 if k in (6,4) or (k==2 and not f) else top+11
            if k==1:
                self.ring(DARK if not f else OAT,[(68,43,51,60),(93,42,41,55),(153,43,40,51),
                                      (175,50,47,60)],x,24,1.2)
            if gather>top:
                self.ring(OAT if k==6 else cloth,[(top-18,44,39,51),(gather-5,48,41,52),(gather+9,51,45,54)],x,24,1.2)
            for z,r,fold in [(gather-8,48,1),(gather+8,52,2),(gather+19,56+bag*.58,4),
                             (gather+31,57+bag,5),(gather+44,55+bag*.7,4),(gather+53,52+bag*.7,3),
                             (516,54+bag*.6,2),(534,58+bag*.8,4),(549,53+bag*.83,3),(572,61+bag,4),
                             (604,65+bag*.91,3),(695,75+bag*.46,2),(750,79+bag*.22,1.5),(786,78,1)]:
                row=[]
                for a in np.linspace(0,pi*2,33):
                    fit=sin(a*8+z*.032)+.6*cos(a*5-z*.053)
                    radius=r+fold*fit
                    row.append([side*(89+radius*sin(a)),(radius*1.02)*cos(a)-9+6*sin(z*.012),
                                z+fold*(2*sin(a*2+z*.013)+.8*cos(a*3))])
                rows.append(row)
            saddle=[(side*157*sin(a),92*cos(a)-9,836-26*sin(a)) for a in np.linspace(0,pi,17)]
            saddle.extend([(0,-92*cos(a)-9,836-43*sin(a)) for a in np.linspace(0,pi,17)[1:]])
            rows.append(saddle)
            ix=len(self.p)
            self.patch(cloth,rows,side==1,True)
            join=ix+(len(rows)-1)*33
            high=[saddle[:17]]
            for z,r,y,b in ((867,153,81,110),(896,147,83,114),(953,126,85,109),(986,112,78,93),(1015,99,77,80)):
                high.append([(side*r*sin(a),(y-b)/2+(y+b)/2*cos(a),z) for a in np.linspace(0,pi,17)])
            seam.append((join,len(self.p)))
            self.seams.extend((join+i,len(self.p)+i) for i in range(17))
            self.patch(cloth,high,side==1)
            self.cord(cloth,[row[8] for row in rows[2:]+high[1:]],1.8)
            run=np.array(rows[:-1])
            def trouser_point(z,a,offset):
                # Interpolate along the stitched panel so patches, straps
                # and the trouser leg share the same creases and taper.
                index=(a%(2*pi))*32/(2*pi)
                i=min(31,int(index))
                section=run[:,i,:]*(1-index+i)+run[:,i+1,:]*(index-i)
                u=np.interp(z,section[:,2],section[:,0])
                y=np.interp(z,section[:,2],section[:,1])
                return (u+side*offset*sin(a),y+offset*cos(a),z)
            if k==0 and side<0:
                patch=[[trouser_point(z+a*6,a,4) for a in np.linspace(-.74,.74,11)]
                       for z in (493,515,534,549,570,581)]
                self.patch(MOSS,patch,True)
                for edge in ('top','bottom','left','right'):self.piping(THREAD,patch,1.9,edge)
            boot=top if k!=1 else 84 if f else 105
            self.ring(LINING,[(2,3,46,-40),(3,49,151,68),(10,54,156,71),(21,53,152,69)],x,24)
            self.ring(CHESTNUT,[(18,54,153,70),(26,54,152,70)],x)
            sole=[(24,53,150,68),(41,53,147,67),(55,51,139,65),(68,48,111,64),
                  (74,45,94,63),(83,44,69,61)]
            if k==1:
                sole.append((boot,48,51,59))
            self.ring(shoe,sole,x,24,1.6)
            if k!=1:
                # A single ankle, creased over the instep, gradually
                # follows the swell of the calf into the turned-over top.
                shaft=[(82,45,68,60),(99,43,47,62),(105,46,51,65),
                       (115,42,36,61),(126,45,41,62),(144,39,31,57)]
                if boot>214:
                    shaft.extend([(163,42,31,56),(boot*.45+95,45,35,60),
                                  (boot*.73+25,54,45,69)])
                if k==8:
                    shaft=[q for q in shaft if q[0]<boot-9]
                    shaft.extend([(boot-9,45,39,60),(boot,44,38,59)])
                else:
                    shaft.extend([(boot-9,56,46,71),(boot,56,46,71)])
                self.ring(shoe,shaft,x,24,1.35)
                profile=np.array(shaft)
                def leather_point(z,a,offset):
                    r,front,back=blend(profile,z)
                    return (x+side*(r+offset)*sin(a),(front-back)/2+((front+back)/2+offset)*cos(a),z)
            self.ring(CHESTNUT,[(75,47,92,62),(87,48,68,61)],x)
            if k >= len(SETS):
                self.finish_boot(side,x,boot)
            if k in (0,2,3,6):
                def turn(a):
                    if f:return 42*sin(a+.75) if k in (0,3) else 11*cos(3*a)
                    return 7*sin(a*2)
                def rim(z,r,t):
                    for a in np.linspace(0,2*pi,33):
                        # Open the turned-over leather above the instep.
                        angle=a+(.12*t*(1-a/pi) if k==3 else 0)
                        yield (x+side*r*sin(angle),-10+r*cos(angle),z+turn(angle)*t)
                cuff=[list(rim(z,r,t)) for z,r,t in
                      [(top-63,58,1),(top-63,67,1),(top-54,66,.93),(top,62,.2),
                       (top+9,60,.18),(top+9,48,.18)]]
                self.patch(shoe,cuff,side>0,k!=3)
                if k==3:
                    for edge in ('left','right'):self.piping(TAN,cuff,2,edge)
                self.cord(TAN,cuff[2],2)
            if k==3:
                for j in range(1+f):
                    rows=[]
                    for q in (0,2,18,20):
                        row=[]
                        for a in np.linspace(0,pi*2,29):
                            z=181+74*j+q+41*sin(a+.5)
                            row.append(leather_point(z,a,4 if q in (2,18) else 2))
                        rows.append(row)
                    self.patch(CHESTNUT,rows,side>0,True)
                    self.piping(TAN,rows,1.6)
                    self.buckle(*leather_point(210+74*j,0,7),26,18)
            if k in (1,2,5):
                if k==5:
                    for z,y in [(77,93),(93,65),(114,53)]:
                        for t in (-1,1):
                            self.cord(HIDE,[(x+t*20,y,z),(x,y-3,z+6),(x-t*20,y-10,z+13)],2.4)
                else:
                    self.buckle(x,84,80,32 if not f else 24,15)
            if k==4:
                for z in (125,308,475):
                    surface=trouser_point if z>boot else leather_point
                    strap=[[surface(z+dz,a,5 if dz in (3,18) else 2) for a in np.linspace(0,2*pi,33)]
                           for dz in (0,3,18,21)]
                    self.patch(CHESTNUT,strap,side>0,True)
                for z,h in ((115,245),(438,99)):
                    rows=[]
                    for t in [0,.08,.28,.62,.84,1]:
                        row=[]
                        for a in np.linspace(-1.32,1.32,13):
                            level=z+t*h+abs(a)*(17 if h>150 else 8)*(1-t*2)
                            crown=13*(1-abs(a)/1.32)
                            surface=leather_point if h>150 else trouser_point
                            row.append(surface(level,a*(.8+.2*sin(pi*t)),7+crown))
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
            start=len(self.p)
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
                    w=np.interp(z,[500,975,1110,1200,1257,1302,1327],[244,242,238,221,210,160,78])
                    d=np.interp(z,[500,975,1110,1200,1257,1302,1327],[138,134,133,142,135,106,77])
                    train=not layer and k>0
                    if k==2 and train:a-=.67*min(1,t*3.)
                    fold=(2+11*t)*cos(13*a+.87*t)+5*sin(8*a-4*t)+layer*12
                    # Below the blades, let the back fall flat. Sweep the
                    # outer edge in behind the sleeve, clear of the elbow.
                    free=np.clip((1238-z)/155,0,1) if train else 0
                    # Only the sides of the short mantle must clear the
                    # upper arms. Keep the back close between the shoulders.
                    ease=np.interp(z,[1040,1130,1210,1270],[76,55,22,0])
                    span=sin(a)**4*(1-free)
                    if k==0:
                        ease+=np.interp(z,[1050,1120,1200],[16,9,0])
                    width=w-28*free+ease*span
                    rear=np.interp(z,[500,700,790,887,1050],[189,187,185,172,143])
                    y=(1-free)*(-d*cos(a)-15)-free*(rear-28*sin(a)**2)
                    y-=span*ease*.51*cos(a)
                    row.append(((width+fold)*sin(a),y-fold*cos(a),z))
                rows.append(row)
            self.patch(col,rows,True)
            # The long panel begins under the capelet. Bind only its
            # visible edges so the cord does not poke through the yoke.
            border=rows
            if not layer and k:
                border=rows[4:] if k==1 else rows[11:]
            for edge in ('left','right'):self.piping(FLAX,border,5,edge)
            if k==1 and layer:
                # End the gold binding at each shoulder seam. The back of
                # this yoke disappears under the hanging hood.
                edge=rows[-1]
                self.cord(FLAX,edge[:29],6)
                self.cord(FLAX,edge[-29:],6)
            else:
                self.piping(FLAX,rows,6,'top')
            if not layer and k>0:
                self.train=slice(start,len(self.p))
        # Embossed catches sit outside both mantle layers, including the
        # overlapping front of the cross-body wrap.
        for x,y,r in ([(-83,110,29)] if k==2 else [(-35,110,21),(35,110,21)]):
            self.dot(BRASS,(x,y,1273),r)
            self.cord(GOLD,[(x+r*.83*sin(a),y+.61*r,1273+r*.83*cos(a))
                            for a in np.linspace(0,2*pi,21)],3)
            self.dot(GOLD,(x,y+r,1273),r*.42)
        if k!=2:
            self.cord(GOLD,[(-30,125,1270),(0,127,1260),(30,125,1270)],4)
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
                        y=-62-c*(122-19*q+16*sin(t*pi)-14*t)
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
                        x=31+18*t+q*(82+29*t)
                        fall=np.interp(z,[524,690,845,965,1060,1175,1262],[161,160,164,161,132,146,98])
                        y=fall-(28-9*t)*q*q+9*sin(12*q+2*t)
                        row.append((side*x,y,z+14*sin(3*pi*q)*t+19*f*t))
                    panels.append(row)
                start=len(self.p)
                self.patch(TEAL,panels,side<0)
                for edge in ('left','top'):self.piping(FLAX,panels,6,edge)
                self.front_panels.append((side,slice(start,len(self.p))))
            self.cord(BRASS,[(-61,149,1173),(0,148,1173),(61,149,1173)],6)
            self.buckle(0,151,1173,83,15)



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
            if getattr(cloth, 'trailing', False):
                # Follow the head at the crown, then the body where the free
                # end rests against the shoulder. Turning must not sweep it
                # through the face or levitate the embroidery.
                t=np.clip((1.439-cloth.p[:,2])/.128,0,1)
                t=t*t*(3-2*t)
                cloth.bones=['Head','Chest']
                cloth.ids=np.tile([0,1,0,0], (len(t),1))
                cloth.weights=np.column_stack((1-t,t,np.zeros((len(t),2))))
                return cloth
            cloth.ids = np.zeros((len(cloth.p),4),dtype=int)
            cloth.weights = np.tile([1.,0.,0.,0.], (len(cloth.p),1))
            cloth.bones = ['Head']
            return cloth
        if cloth.drape_panel is None and cloth.cut != "cape":
            d,idx = self.cloud.query(cloth.p,k=9)
            fac = 1/(d**2+.00004)**2
            w = np.einsum('ij,ijk->ik',fac,self.weights[idx])
        else:
            w=np.zeros((len(cloth.p),len(self.names)))
        if cloth.drape_panel is not None:
            # Belt hardware follows the hips. Distance-only transfer can
            # pick up arm or bust bones in the rest pose.
            w[:,self.names.index('Hips')] = 1
            panel = cloth.drape_panel
            x,_,z = cloth.p[panel].T
            leg = np.interp(z,[.61,.7,.77,.815,.865,.897,.933,.954,.978],
                              [.95,.90,.84,.78,.66,.51,.26,.09,0.])
            if cloth.style==8 and cloth.female:
                leg*=np.clip((.933-z)/.041,0,1)
            if cloth.style == SETS.index("orchard"):
                # The diagonal work apron ends on top of the moving thigh.
                # Follow the nearest thigh earlier along this short edge.
                leg=np.interp(z,[.68,.81,.87,.933,.97],[1,.98,.72,.25,0])
                left=np.clip(.5+x/.139,0,1)
            else:
                left=np.clip(.5+x/.23,0,1)
            left = left*left*(3-2*left)
            w[panel] = 0.
            w[panel,self.names.index('Upper_Leg_L')] = leg*left
            w[panel,self.names.index('Upper_Leg_R')] = leg*(1-left)
            w[panel,self.names.index('Hips')] = 1-leg
            # Each free corner belongs to one leg, including at the slit.
            # A centre blend there pins it between the thighs in mid-stride.
            for direction, part in cloth.split_panels:
                strength = np.interp(cloth.p[part,2], [.60,.74,.8,.875,.96], [1,.99,.94,.55,0])
                if getattr(cloth,'wrap_skirt',False):
                    # Only the front is cut open. Keep the centre back sewn
                    # and ease the side seams into each moving front leaf.
                    x,y,z=cloth.p[part].T
                    ease=np.clip((y+.07)/.16,0,1)
                    ease=ease*ease*(3-2*ease)
                    w[part]*=(1-ease[:,None])
                    w[part,self.names.index('Upper_Leg_L' if direction>0 else 'Upper_Leg_R')]+=ease*strength
                    w[part,self.names.index('Hips')]+=ease*(1-strength)
                    continue
                w[part] = 0
                w[part,self.names.index('Upper_Leg_L' if direction>0 else 'Upper_Leg_R')] = strength
                w[part,self.names.index('Hips')] = 1-strength
            for direction, part in cloth.hangers:
                # Let the pouch swing with the adjacent thigh, while its
                # attachment stays on the belt with the metalwork.
                leg=np.clip((.966-cloth.p[part,2])/.18,0,1)*.76
                if getattr(cloth,'wrap_skirt',False) and cloth.style==8:
                    leg=np.interp(cloth.p[part,2],[.60,.74,.8,.875,.96],[1,.99,.94,.55,0])
                w[part,self.names.index('Upper_Leg_L' if direction>0 else 'Upper_Leg_R')] = leg
                w[part,self.names.index('Hips')] = 1-leg
        if cloth.cut == "cape":
            x,y,z=cloth.p.T
            chest=np.clip((z-.907)/.22,0,1)
            upper=np.clip((abs(x)-.185)/.6,0,.12)*chest
            w[:,self.names.index("Hips")]=1-chest
            w[:,self.names.index("Chest")]=chest-upper
            for axis,side in ((1,'L'),(-1,'R')):
                w[:,self.names.index('Arm_'+side)]=upper*(axis*x>0)
            if cloth.train is not None:
                # Follow the trailing leg on each side without pinning the
                # centre of the cloak or the shoulder yoke to the stride.
                idx=cloth.train
                follow=np.interp(z[idx],[.52,.72,.815,.9,.98],[.86,.9,.75,.43,0])
                left=np.clip(.5+x[idx]/.23,0,1)
                left=left**2*(3-2*left)
                w[idx]*=1-follow[:,None]
                w[idx,self.names.index('Upper_Leg_L')]=follow*left
                w[idx,self.names.index('Upper_Leg_R')]=follow*(1-left)
            for direction, panel in cloth.front_panels:
                # Rotate each loose front with its own thigh when walking.
                leg=np.interp(z[panel],[.52,.73,.86,.97],[.97,.92,.66,0.])
                if getattr(cloth, 'wraparound', False):
                    # Blend across the common back seam. Retain separate
                    # thigh weights right up to the two open front edges.
                    left=np.where(y[panel]>0, float(direction>0),
                                  np.clip(.5+x[panel]/.29,0,1))
                    # Keep the side slit by the wrist when the leg swings.
                    leg*=(.1+.68*np.clip(abs(y[panel])/.148,0,1))
                    w[panel]*=(1-leg[:,None])
                    w[panel,self.names.index('Upper_Leg_L')]=leg*left
                    w[panel,self.names.index('Upper_Leg_R')]=leg*(1-left)
                    continue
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
