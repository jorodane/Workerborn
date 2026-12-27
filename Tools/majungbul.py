"""Majungbul clothier's patterns in P09 millimetres. See author_residents.py."""
from math import sin, cos, pi
import numpy as np

from resident_patterns import Pattern
from textiles import (OAT, FLAX, INK, BRICK, CHESTNUT, HIDE, GOLD, BRASS, LINING,
    PINE, NAVY, TEAL, TAN, RUST, THREAD, PAPER, TWILL, MOSS, JET, RIBBON)

# Catalogue order is a save format. These ten cuts follow the original 34.
NAMES = ('frost_shirt','frost_waist','frost_cuffs','frost_boots',
         'outing_shirt','outing_waist','outing_cuffs','outing_boots',
         'keeper_cap','majung_cape')
ITEMS = [
    ('첫서리 덧옷','새벽마다 등잔을 손보러 가는 이들의 누비옷. 바람이 새는 어깨를 한 겹 더 누볐다.',3100),
    ('심지 주머니 허리띠','마른 심지를 챙길 작은 가죽 주머니가 달렸다. 걸음을 내디디면 앞자락이 벌어진다.',1750),
    ('첫서리 손목싸개','안쪽의 양털을 바깥으로 조금 접어 손목에 가죽이 닿지 않는다.',1250),
    ('눈길 바지와 장화','눈이 들어오지 않도록 장화 위에 모직을 감싸고 끈을 엇갈려 맸다.',3050),
    ('긴 겨울의 나들이옷','쪽빛 몸판에 금빛 선을 두르고 소매 끝에 노란 꽃을 놓았다.',3900),
    ('나들이 매듭띠','장날 아침 두 빛깔의 띠를 한쪽에 매면 걸음마다 꽃이 흔들린다.',2400),
    ('나들이 손목띠','가느다란 잎과 마중불 매듭을 한 쌍으로 수놓은 쪽빛 손목띠.',1100),
    ('나들이 바지와 가죽신','고운 바지와 붉은 가죽신 한 켤레. 발등에는 작은 매듭 장식이 있다.',2450),
    ('불씨지기 두건','이마에 양털을 두르고 자락을 등 뒤로 흘린다. 멀리서 부르는 소리도 놓치지 않도록.',1650),
    ('마중망토','눈 위에 깔던 담요의 무늬를 물려받았다. 고개 너머 마중 나가는 날에는 등잔을 가슴에 단다.',4300),
]
LABELS = {
    'frost_shirt': ('몸판과 어깨 누빔','목깃과 가장자리','여밈끈','불꽃 고리'),
    'frost_waist': ('앞자락','가장자리','허리띠와 심지 주머니','잠금 장식'),
    'frost_cuffs': (None,'양털 안단','가죽 덮개',None),
    'frost_boots': ('바지','각반과 양털','장화와 끈',None),
    'outing_shirt': ('쪽빛 웃옷','깃과 안감',None,'단추'),
    'outing_waist': ('옷자락','허리띠','띠 테두리',None),
    'outing_cuffs': ('손목띠','안쪽 단',None,'매듭 자수'),
    'outing_boots': ('바지',None,'가죽신','발등 장식'),
    'keeper_cap': ('두건','양털 안단','금실 테두리','꽃과 매듭 자수'),
    'majung_cape': ('망토','안단','테두리와 가죽 띠','등잔 여밈쇠'),
}
# The same UV mask channel may carry thread on one item and leather on another.
THREADS = {'keeper_cap':(2,3), 'outing_cuffs':(3,), 'outing_waist':(2,)}


class MajungPattern(Pattern):
    def knot(self, point, radius, color=THREAD):
        """Three embroidered loops. point maps a local design to the cloth."""
        for angle in (0,2*pi/3,-2*pi/3):
            path=[]
            for a in np.linspace(-.32,2*pi+.32,21):
                x=.33*sin(a)
                z=.51-.5*cos(a)
                path.append(point(radius*(x*cos(angle)+z*sin(angle)),
                                  radius*(z*cos(angle)-x*sin(angle))))
            self.cord(color,path,max(.98,radius*.105),5)

    def blossom(self,p,r,col=THREAD):
        x,y,z=p
        for a in np.arange(5)*2*pi/5:
            self.dot(col,(x+.6*r*sin(a),y,z+.62*r*cos(a)),.39*r)
        self.dot(PAPER,p,.31*r)

    def hat(self):
        self.trailing=True
        f=self.female
        # One bent cut, from the turned-under forehead edge, over the crown,
        # round the nape and down the shoulder. The inner curve rolls past
        # the rim before reaching the head, never reversing through the band.
        # half-width, front/rear y and z on each cross section
        profile=[
            (92,80,1483,-117,1401),(95,87,1478,-128,1397),
            (102,99,1480,-136,1401),(105,99,1489,-141,1404),
            (107,96,1502,-145,1408),(110,88,1525,-148,1414),
            (113,69,1553,-149,1420),(114,43,1574,-150,1425),
            (113,15,1584,-151,1429),(111,-20,1587,-151,1431),
            (109,-58,1582,-150,1432),(104,-96,1569,-148,1432),
            (97,-131,1551,-146,1431),(91,-158,1526,-143,1428),
            (82,-174,1497,-139,1422),(73,-182,1468,-133,1410),
            (62,-183,1435,-128,1398),(57,-178,1400,-119,1379),
            (53,-170,1370,-111,1360),(55,-171,1344,-117,1340)]
        reach=1217 if f else 1244
        for t in np.linspace(.1,1,10):
            z=1344+(reach-1344)*t
            y=-169-(44 if f else 10)*t-6*sin(pi*t)
            width=55+(7 if f else 9)*sin(pi*t*.79)
            profile.append((width,y,z,y+9+45*(1-t)**2,z-4*(1-t)))
        def at(i,a):
            w,y,z,b,h=profile[i]
            u,c=sin(a),cos(a)
            v=(1+c)*.5
            bend=np.interp(i,[0,4,10,14,17,22,29],[0,1,15,35,51,67,75])
            fall=max(0,(i-17)/12)
            fold=min(1,i/8)*min(1,(29-i)/8)
            ripple=fold*(4.5*cos(a*7-i*.27)+2.6*cos(a*5+i*.26))
            crest=fold*10*max(0,c)**3*sin(3.7*a+.12*i)
            round_end=39*(1-abs(c)) if f else 23*max(0,abs(u)-.54)/.46
            return np.array([(w+ripple)*u-bend+6*fall*sin(pi*fall),
                b+(y-b)*v+ripple+crest+fall*(21+17*u)+(1-f)*16*sin(pi*fall),
                h+(z-h)*v+fold*3*sin(6*a+.35*i)+round_end*fall**3
                +(5+6*f)*u*max(0,1-i/7)+fall*8*u])
        rings=[[at(i,a) for a in np.linspace(-pi,pi,65)] for i in range(len(profile))]
        self.patch(OAT,rings[:4],True,True)
        self.patch(RUST,rings[3:],True,True)
        end=len(self.p)-65
        # Close the end with the existing vertices. The two sides meet
        # exactly at the left and right turns of the hem.
        for k in range(16,48):
            a,b=end+k,end+k+1
            c,d=end+(31-k)%64,end+(32-k)%64
            if c!=b:self.faces.append((c,b,a))
            if a!=d:self.faces.append((d,c,a))
        self.cord(OAT,rings[2],5.2)
        self.cord(TAN,rings[3],1.45)
        # A continuous warm facing can be seen through the opening.
        inside=[[p*[.953,.95,1]-[0,0,4] for p in row] for row in rings[2:10]]
        inner=inside[-1]
        center=np.array([-16,-69,1464])
        inner_color=OAT if f else RUST
        self.patch(inner_color,[rings[0]]+inside+
                   [[center+(p-center)*k for p in inner] for k in (.8,.47,.07,.005)],False,True)
        for offset in (0,1):
            q=1.33-.22*offset
            last=29-offset
            left=[at(i,-q) for i in range(15,last)]
            right=[at(i,q) for i in range(15,last)]
            bottom=[at(last,a)+[0,-1,2] for a in np.linspace(-q,q,33)]
            self.cord(TAN,left+bottom+right[::-1],2.4)
        if not f:
            path=[at(i,0) for i in range(3,23)]
            for p,q in zip(path,path[1:]):
                for t in (0,.5):
                    self.cord(TAN,[p+t*(q-p),p+(t+.28)*(q-p)],1.45,4)
        else:
            for sign in (-1,1):
                p=at(5,sign*1.04)
                for a in np.arange(5)*2*pi/5:
                    v=.26*cos(a)
                    k=1 if v>=0 else -1
                    u=sign*1.04+.07*sin(a)
                    self.dot(GOLD,at(5,u)*(1-abs(v))+at(5+k,u)*abs(v),5.1)
                self.dot(THREAD,p,4.4)
                self.cord(GOLD,[p,at(5,1.19*sign),at(4,1.37*sign)],1.85)
                self.cord(GOLD,[at(5,1.19*sign),at(6,1.33*sign)],2.5)
        def embroider(x,z):
            i=np.interp(reach+39+z,[p[2] for p in profile[:18:-1]],np.arange(29,18,-1))
            a=np.arcsin((x-7)/60.)
            j=min(28,int(i))
            return at(j,a)*(1-i+j)+at(j+1,a)*(i-j)+[0,-1,0]
        self.knot(embroider,18,GOLD)
        self.cord(GOLD,[embroider(x,z) for x,z in ((14,1),(22,9),(24,22))],1.5)
        self.blossom(embroider(24,24),9,GOLD)

    def front_depth(self,start):
        """Depth of the sewn triangles at a fastener, in the P09 bind pose."""
        triangle=np.array(self.p)[self.faces[start:]]
        a=triangle[:,0]
        b,c=(triangle[:,i]-a for i in (1,2))
        det=b[:,0]*c[:,2]-c[:,0]*b[:,2]
        def sample(x,z):
            dx,dz=x-a[:,0],z-a[:,2]
            with np.errstate(divide='ignore',invalid='ignore'):
                u=(dx*c[:,2]-dz*c[:,0])/det
                v=(b[:,0]*dz-b[:,2]*dx)/det
                good=(u>=0)&(v>=0)&(u+v<=1)
                return np.max((a[:,1]+u*b[:,1]+v*c[:,1])[good])
        return sample

    def lantern(self,x,z,depth):
        # Carry the leather tab over the overlap and stitch it back into
        # the measured shoulder cloth on each side of the rigid lantern.
        y=max(depth(x+dx,z) for dx in (-33,33))+7
        bridge=[]
        for t in (-1,-.74,0,.74,1):
            row=[]
            for dx in np.linspace(-59,59,25):
                h=z+t*(13-6*(abs(dx)/59)**9)
                contact=np.clip((abs(dx)-21)/21,0,1)
                seat=depth(x+dx,h)+2 if contact else y
                row.append([x+dx,y+contact*(seat-y)+1-t*t,h])
            bridge.append(row)
        self.patch(HIDE,bridge,True)
        for edge in ('left','right','top','bottom'):
            self.piping(CHESTNUT,bridge,1.85,edge)
        for p in (bridge[2][2],bridge[2][-3]):
            self.dot(GOLD,p,5.9)
        start=len(self.p)
        for sign in (-1,1):
            self.cord(GOLD,[(x+sign*14,y+7,z-16),(x+sign*17,y+6,z+2),(x+sign*13,y+7,z+16)],2.9)
        self.cord(GOLD,[(x+10*sin(a),y+3,z+26+10*cos(a)) for a in np.linspace(0,2*pi,21)],2.6)
        self.ring(LINING,[(z-18,14,y+13,-y+3),(z+15,14,y+13,-y+3)],x,16)
        for level,profile in [(-17,[(-6,14),(-5,19),(0,20),(3,14)]),
                              (15,[(-1,19),(2,20),(4,16),(11,10),(12,3)])]:
            self.ring(GOLD,[(z+level+dz,r,y+6+r*.59,-y-6+r*.59) for dz,r in profile],x,16)
        self.cord(THREAD,[(x+u,y+14,z+v) for u,v in
                          [(0,-10),(-5,-6),(-5,-2),(1,9),(1,4),(5,-2),(5,-7),(0,-10)]],2.4)
        self.dot(PAPER,(x,y+15,z-6),3)
        for i in range(start,len(self.p)):
            u,v,w=self.p[i]
            self.p[i]=(x+1.17*(u-x),v,z+1.23*(w-z))

    def cape(self):
        self.wraparound=True
        # Each half is a continuous sweep from the button stand to the
        # centre-back pleat. The front opens over a stride, the back trails.
        f=self.female
        shift=49 if f else 0
        hem=544 if f else 501
        levels=[490,690,830,980,1100,1170,1240,1280,1315]
        span=[348,323,304,279,253,220,190,155,74]
        front=[149,151,153,148,123,137,108,73,51]
        rear=[180,176,177,160,142,138,127,104,85]
        def sweep(side,u,t):
            z=hem+t*(1308-hem)
            w,fore,behind=(np.interp(z,levels,m) for m in (span,front,rear))
            # Shift the opening towards the shoulder on the crossed cut.
            inner=9+32*(1-t)+112*f*(1-t)**2.4
            theta=pi*u+max(0,1-2*u)*np.arcsin((inner+shift*side*t**4)/w)
            c=cos(theta)
            s=sin(theta)
            r=(6+9*(1-t))*sin(8*theta+side*.4*(1-u)+t*3)+4*cos(15*theta+t*2)
            r+=4*sin(23*theta+1.6*t)
            r*=min(1,u*16)
            r*=1-.66*s**8
            r+=5.5*sin(13*theta+sin(3*t))*min(1,u*10)*(.88-.64*t)
            # Elliptic across shoulders, flatter at the flanks and over hips.
            fullness=(1-min(1,t**6))
            x=(w+r)*s*(1+.165*c*c*fullness)
            # Leave room for the fingertips at rest without widening the
            # shoulders or inflating the entire panel.
            x+=67*s**4*c*c*np.exp(-((z-762)/110)**2)
            y=((fore if c>=0 else behind)+r)*c*(1+.43*s*s*fullness)
            pleat=abs(x)/max(w,1)
            if c<0:y-=12*np.exp(-((pleat-.116)/.047)**2)-9*np.exp(-(pleat/.049)**2)
            end=(1-t)**4
            z+=end*((23+111*f)*(1-u)**17+9*sin(5*theta+.6)+11*s-14*(1-c)/2)
            return np.array([side*x,y,z])
        for d in (-1,1):
            start=len(self.p)
            rows=[[sweep(d,u,t) for u in np.linspace(0,1,65)] for t in np.linspace(0,1,38)]
            # Front and back meet at a functional arm vent. Its two lips
            # coincide at rest, with opposite signs for the arm blend shape.
            for step in (1,-1):
                half=[]
                for row in rows:
                    edge=row[32]+[0,step*.008,0]
                    half.append(row[:32]+[edge] if step==1 else [edge]+row[33:])
                self.patch(RUST,half,d>0)
            # Turn the lining around the entire edge, then set two finer
            # rows of embroidery parallel to it on the face of the wool.
            def edge_point(u,t,b=0):
                return sweep(d,u,t)+np.array((d*sin(pi*u)*b,cos(pi*u)*b,0))
            def border(mm):
                t=mm/(1308-hem)
                def inset(t):return mm/(490+87*(1-t))
                front=[edge_point(inset(v),v,2) for v in np.linspace(.856,t,36)]
                return front+[edge_point(u,t,2) for u in np.linspace(inset(t),1,77)[1:]]
            if not f:
                self.cord(OAT,border(3),10,9)
                self.cord(OAT,border(8),8.6,7)
            else:self.cord(RUST,border(2),4,7)
            for q in (0,1):
                self.cord(TAN,border(10+q*9 if f else 21+q*9),2.6)
            for back in (False,True):
                def motif(x,z):
                    u=1-(99+x)/954 if back else (.099 if f else .076)+x/885
                    return edge_point(u,(64+z)/(1308-hem),3)
                self.knot(motif,27,TAN)
                if d==1 and back:
                    self.blossom(motif(19,35),10)
                    self.cord(THREAD,[motif(18,26),motif(15,16),motif(18,6)],1.8)
            self.front_panels.append((d,slice(start,len(self.p))))
        for t in (.365,.729):
            def tab(x,t):
                return sweep(1 if x>=0 else -1,1-abs(x),t)+[0,-4,0]
            rows=[[tab(a,v) for a in np.linspace(-.05,.05,21)] for v in (t-.013,t+.013)]
            self.patch(HIDE,rows,True)
            self.piping(CHESTNUT,rows,1.3)
            for sign in (-1,1):self.dot(BRASS,tab(.035*sign,t)+[0,-2,0],4)
        # One wool facing from the lining at the throat across the shoulder
        # to the outer lip. The gathers converge on the fastening.
        start=len(self.faces)
        def mantle(a,t):
            s,c=sin(a),cos(a)
            w=np.interp(t,[0,.14,.28,.39,.57,.76,1],[71,76,94,162,204,225,242])
            r=np.interp(t,[0,.14,.3,.52,.71,.86,1],[74,87,115,149,165,175,182])
            z=1346-198*t+53*s*s*sin(pi*t*.84)
            gather=np.exp(-((a-.25*f)/.37)**2)
            if f:
                # Vary both the radius and the height along each radial
                # fold. This produces one rolled shawl with a diagonal pull.
                phase=2*pi*(2.56*t+.18*sin(a-.16))
                fullness=np.sin(pi*t)**.76*(1-.74*gather)
                wave=(5+8*cos(phase))*fullness
                w+=wave+9*sin(pi*t)
                r+=1.44*wave+9*sin(pi*t)
                z-=7*sin(phase)*fullness+22*sin(a+.44)*sin(pi*t)
                z+=t*(9+18*cos(a)+29*gather)
                z-=17*max(0,c)**4*(1-t)**3
            else:
                z+=(40*t**2-27*(1-t)**4)*gather
                r+=4*sin(4*pi*t)*gather
            ripple=(3.2*sin(a*9+3*t)+2.2*sin(17*a-t))*(.18+t)
            return np.array([(w+ripple)*s, -17+(r+ripple)*c*(1+.27*s*s),z])

        for d in (-1,1):
            rows=[]
            for t in np.linspace(0,1,37):
                gap=0 if f else .063+.16*(1-t)**7+.03*t**2
                row=[mantle(d*a,t) for a in np.linspace(gap,pi,57)]
                rows.append(row)
            self.patch(RUST,rows,d<0)
            fabric=RUST if f else OAT
            # Continue underneath the outward roll and close the lining
            # against the neck. Share the entire outside edge with the coat.
            face=[np.array(rows[0])]
            for shrink,h in ((.97,3),(.91,2),(.86,-3),(.83,-19),(.8,-42)):
                face.append(face[0]*[shrink,shrink,1]+[0,0,h])
            self.patch(OAT,face,d>0)
            self.piping(fabric,face,5.6)
            self.cord(fabric,rows[-1],6 if f else 8,8)
            if not f:
                self.piping(OAT,rows,7,'left')
        self.lantern(shift,1236 if f else 1223,self.front_depth(start))

    def fitted_bodice(self):
        """Cut the armholes out of the front and back. The sleeve starts on
        these same points, so its edge shares the body weights even in a pose."""
        warm, f = self.style==7, self.female
        color=TEAL if warm else INK
        # Lift the shoulder above the retained neck strip of the P09 body.
        self.chest[-2,1:]=[106,31,80]
        self.chest[-3,2:]+=[6,4]
        heights=[944,950,971,990,1014,1026,1033,1040,1047,1055,1065,
                 1077,1090,1101,1121,1142,1160,1183,1197,1215,1235,1254,
                 1268,1282,1292,1299,1302]
        angles=np.linspace(-pi,pi,81)
        lo,hi=heights.index(1183),heights.index(1282)
        rows=[]
        for z in heights:
            row=[]
            for a in angles:
                # Rounded underarm: the opening narrows at each end.
                spread=np.interp(z,[1160,1183,1197,1235,1268,1282,1292],
                                 [1,.29,.68,.91,.86,.65,1])
                v=abs(a)*40/pi
                a=np.sign(a)*np.interp(v,[0,8,13,27,32,40],
                    [0,8,20-7*spread,20+7*spread,32,40])*pi/40
                s,c=sin(a),cos(a)
                # The cloth compresses just above the sash. Fade to a flat
                # button stand and shoulder before cutting the armhole.
                t=z-1043-10*sin(2*a)-12*sin(a-.4)
                ease=(.45+2.9*np.exp(-((z-1058)/48)**2))
                w=(4.4*np.exp(-(t/6)**2)-2*np.exp(-((t-9)/7)**2)
                   +ease*(cos(8*a+z*.012)+.56*sin(13*a-z*.016)))
                shift=(.3+.7*s*s)*(1-max(0,c)**10)
                y=z+shift*(2*sin(3*a+.6)+np.exp(-((z-1183)/24)**2)*12*(1-s*s))
                if z>=1292:y=z
                p=self.chestpoint(y,a,shift*(1.6+w))
                if z>=1254:
                    lift=np.interp(z,[1254,1282,1292,1299,1302],[0,17,9,1,0])
                    p[2]+=lift*s**4
                row.append(p)
            rows.append(row)
        start=len(self.p)
        self.patch(color,rows,True,True)
        width=len(angles)
        armpits=[(13,27),(53,67)]
        def keep(tri):
            row,col=divmod(min(tri)-start,width)
            return not (lo<=row<hi and any(left<=col<right for left,right in armpits))
        self.faces=[face for face in self.faces if keep(face)]
        self.armholes={}
        for side in (-1,1):
            def at(k,j):return rows[k][40+side*j]
            seam=([at(lo,j) for j in range(27,13,-1)]+
                  [at(k,13) for k in range(lo,hi)]+
                  [at(hi,j) for j in range(13,27)]+
                  [at(k,27) for k in range(hi,lo,-1)])
            self.armholes[side]=np.array(seam+[seam[0]])
        # Drop the vertices cut out above, before skin sampling. Remap the
        # two sides of the UV seam along the spine as well.
        used=sorted(set(i for tri in self.faces for i in tri))
        index={old:i for i,old in enumerate(used)}
        self.p=[self.p[i] for i in used]
        self.uv=[self.uv[i] for i in used]
        self.faces=[tuple(index[i] for i in tri) for tri in self.faces]
        self.seams=[(index[i],index[j]) for i,j in self.seams]
        self.piping(color,rows,2.6)
        self.sleeves(True)
        # Inner facing turns down inside the neck. The outer edge begins
        # exactly where the shoulder cloth ends.
        collar=[rows[-1]]
        # The P09 neck narrows just above the clavicle. Turn the edge in
        # against it, with the front a little lower under the chin.
        neck=36 if f else 43
        for z,r in [(1306,neck+4),(1312,neck+2),(1319,neck+1),
                    (1322,neck+1),(1324,neck-1),(1322,neck-3),(1301,neck-2)]:
            collar.append([(r*sin(a),-29+(r+2)*cos(a),z-8*max(cos(a),0)**5)
                           for a in angles])
        self.patch(OAT,collar,True,True)
        self.cord(FLAX,collar[3],1.65)

    def shirt(self):
        self.fitted_bodice()
        f=self.female
        levels=[965,990,1014,1026,1055,1100,1142,1175,1215,1254,1277,1294,1299,1302]
        def placket(center,width,cloth,offset):
            rows=[]
            for z in levels:
                row=[self.chestpoint(z,center(z)+v*width(z),offset) for v in np.linspace(-1,1,15)]
                rows.append(row)
            self.patch(cloth,rows,True)
            return rows
        if self.style==7:
            # The yoke stops on the armhole and sweeps up to the stand.
            # Its narrow red facing continues into the off-centre closure.
            def cross(z):
                return (.37 if f else .04)*np.clip((z-1000)/190,0,1)
            for d in (-1,1):
                quilt=[]
                for t in np.linspace(0,1,10):
                    row=[]
                    for a in np.linspace(0,1,21):
                        bottom=1200+35*(1-a)**1.3+30*a
                        z=bottom*(1-t)+1299*t
                        angle=cross(z)*(1-a)+d*.975*a
                        row.append(self.chestpoint(z,angle,3.2+2*sin(pi*t)))
                    quilt.append(row)
                self.patch(NAVY,quilt,d>0)
                self.piping(TEAL,quilt,2.6)
            # The facing crosses the raised quilting at the chest. Trace its
            # relief up to the collar, including where the toggle presses it.
            throat=1246 if f else 1269
            levels=sorted({z for z in levels+[1235,1241,1254,1265,throat] if z<=throat})
            mid=placket(cross,lambda z:.036,BRICK,8.25)
            for edge in ('right','left'):self.piping(CHESTNUT,mid,1.5,edge)
            collar=[]
            for t in np.linspace(0,1,15):
                row=[]
                for a in np.linspace(-pi,pi,61):
                    u=a+cross(1294)
                    v=u-.23*f*t
                    x=sin(v)
                    rr=6*sin(pi*t)
                    bottom=1283-(1283-throat)*max(0,cos(a))**5
                    p=self.chestpoint(bottom,u,8.25)
                    p[0]*=.81+.19*max(0,cos(a))**6
                    q=((64-5*f)*x,-19+(60-4*f)*cos(v),1333-15*cos(a)**3-13*f*sin(a))
                    amount=t**.68
                    point=np.array(p)*(1-amount)+np.array(q)*amount
                    point+=np.array([x,cos(v),0])*(rr+4*t)
                    row.append(point)
                collar.append(row)
            self.patch(OAT,collar,True,True)
            self.piping(OAT,collar,5.25,'top')
            # Turn the lower edge over the yoke. The centre of this edge
            # shares the final point of the button stand on both cuts.
            lip=[p*.93+np.array([0,-1,.07*p[2]-1.5]) for p in collar[0]]
            self.patch(OAT,[lip,collar[0]],True,True)
            self.piping(OAT,collar,2.5)
            self.cord(OAT,collar[8],1.9)
            self.cord(BRICK,[mid[-2][7]]+[row[30] for row in collar],3.75)
            for z in ([1100,1179,1247] if f else [1098,1172,1248]):
                def at(a,h=0):
                    depth=13 if abs(a)<.11 else 10
                    return np.array(self.chestpoint(z+h,cross(z)+a,depth))
                self.cord(CHESTNUT,[at(a,h) for a,h in
                    [(-.205,-1),(-.165,-3),(-.04,-1),(.10,1),(.17,0),(.21,2)]],5.4)
                self.cord(FLAX,[at(a,2)+[0,3,0] for a in (-.14,-.02,.12)],2.1)
                self.dot(GOLD,at(-.18),6)
                p=at(.17)
                self.cord(BRASS,[p+[x,2,h] for x,h in
                          ((-6,-7),(2,-9),(7,0),(-2,11),(-3,1),(-6,-7))],3.4)
        else:
            # The lapels follow the turned edges of the jacket. The men's
            # ochre waistcoat ends in a V under the ivory shirt bib.
            def vest(z):
                return np.interp(z,[965,1025,1142,1215,1277,1294],
                                 [.08,.052,.038,.035,.24,.38] if f else [.35,.31,.245,.235,.48,.62])
            bib=placket(lambda z:0,vest,INK if f else FLAX,6)
            if f:
                lining=[[self.chestpoint(z,a,10) for a in np.linspace(-g,g,13)]
                        for z,g in ((1224,.02),(1254,.14),(1277,.24),(1294,.32),(1299,.36),(1302,.37))]
                self.patch(OAT,lining,True)
            for edge in ('left','right'):self.piping(THREAD,bib,1.65,edge)
            if not f:
                rows=[[self.chestpoint(z,t*a,10) for t in np.linspace(-1,1,13)]
                      for z,a in [(1178,.016),(1215,.152),(1254,.28),(1277,.365),(1294,.49),(1299,.5),(1302,.52)]]
                self.patch(OAT,rows,True)
                self.cord(FLAX,[self.chestpoint(z,0,11) for z in (1179,1215,1254,1277,1294,1301)],1.32)
                self.dot(BRASS,self.chestpoint(1242,0,14),4.8)
                self.dot(BRASS,self.chestpoint(1270,0,14),4.3)
            for side in (-1,1):
                if f:
                    # Princess seam into the armhole and a rounded leaf collar.
                    self.cord(THREAD,[self.chestpoint(z,side*a,4) for z,a in
                              ((1015,.69),(1055,.66),(1100,.59),(1142,.59),(1175,.68),
                               (1215,.77),(1254,.96),(1277,1.15))],1.45)
                    rows=[]
                    for t in np.linspace(0,1,12):
                        row=[]
                        for a in np.linspace(.014+.51*t**2,pi,49):
                            z=1300+9*t-(1-t)*(24+47*cos(a)**2+13*sin(3*a))*max(0,1-a/1.83)
                            p=self.chestpoint(z,side*a,10+3.8*sin(t*pi))
                            p[2]+=8*(1-t)*sin(a)**4
                            row.append(p)
                        rows.append(row)
                    self.patch(INK,rows,side>0)
                    self.piping(THREAD,rows,2.25)
                    self.piping(THREAD,rows,1.9,'left')
                    # Sew a sprig into the turned leaf itself. Its two banks
                    # of stitches follow the same triangles as the collar.
                    leaf=np.array(rows)
                    def stitch(u,v):
                        i,j=int(u),int(v)
                        a,b=u-i,v-j
                        p=leaf[j,i]*(1-max(a,b))+leaf[j+1,i+1]*min(a,b)
                        p+=leaf[j,i+1]*max(a-b,0)+leaf[j+1,i]*max(b-a,0)
                        return p+np.array([.38*side,.96,.9])
                    self.cord(THREAD,[stitch(u,3+.11*u) for u in np.linspace(1.6,10,28)],1.45)
                    for i in range(6):
                        u=2.1+1.16*i
                        v=3+.11*u
                        dv=1.9 if i%2==0 else -1.98
                        stem=[stitch(u+t*(.84+.85*sin(t*pi)),v+dv*t) for t in np.linspace(0,1,7)]
                        self.cord(THREAD,stem,1.75)
                        self.dot(THREAD,stem[3],2.7)
                else:
                    rows=[]
                    for z,b in [(1095,.02),(1142,.145),(1175,.25),(1215,.415),
                                (1233,.51),(1242,.28),(1258,.51),(1277,.402),(1293,.31),(1299,.28),(1302,.22)]:
                        rows.append([self.chestpoint(z,side*(vest(z)+t*b),7.3+2.6*sin(pi*t))
                                     for t in np.linspace(0,1,11)])
                    self.patch(INK,rows,side>0)
                    self.piping(THREAD,rows,2.3,'right')
                    self.piping(BRASS,rows,1.95,'left')
                    self.cord(FLAX,[row[-3] for row in rows],1.28)
                    for z in range(1039,1120,13):
                        self.cord(FLAX,[self.chestpoint(z+h,side*(vest(z)+.085),6)
                                        for h in (0,6)],1.32)
            for z in ([1054,1100,1145,1186,1222] if f else [1051,1101,1150]):
                self.dot(BRASS,self.chestpoint(z,0,9),8.5)
                self.dot(GOLD,self.chestpoint(z+1,0,13),6.85)

    def sleeves(self,upper,liner=False):
        f=self.female
        warm=self.style==7
        for d in (-1,1):
            # Match the bottom, front, crown and back arcs of the armhole.
            angles=np.interp(np.arange(41),[0,14,20,34,40],
                [-pi+.79,-.79,.79,pi-.79,pi+.79])
            def sleeve(x,a,r):
                y=np.interp(x,[110,210,300,380,485,515],[-21,-27,-30,-29,-28,-24])
                return np.array((d*x,y+r*cos(a),1242+r*.97*sin(a)))
            def cuff(profile):
                # Fold both ends inside. All boundaries between leather,
                # facing and the narrow stitched edges use shared sections.
                rows=[[sleeve(x,a,r) for a in angles] for x,r,_ in profile]
                start=0
                for j,(_,_,color) in enumerate(profile[1:],1):
                    if j==len(profile)-1 or profile[j+1][2]!=color:
                        self.patch(color,rows[start:j+1],d<0,True)
                        start=j
                return rows
            if upper:
                full=f and not warm
                fabric=TEAL if warm else OAT if full else INK
                crown=61 if full else 57 if f else 62
                end=394 if warm else 447 if f else 440
                cap=self.armholes[d]
                rows=[cap]
                for x,r in [(145,crown),(166,crown-1),(193,crown-4),(220,47),
                            (245,45),(270,43),(285,43),(298,42),(306,41),
                            (313,42),(322,40),(330,39),(338,40),(344,38),(353,41),
                            (367,41),(378,40),(387,38),(396,37),(406,36),
                            (415,34),(423,34),(430,33),(437,32),(443,31)]:
                    if x>=end-6:break
                    row=[]
                    for j,a in enumerate(angles):
                        # Gathering is strongest under the elbow and against
                        # the cuff. Keep the outside of the elbow smooth.
                        k=(x-150)/290
                        elbow=max(0,1-abs(x-329)/54)
                        wrist=max(0,1-abs(x-end+24)/45)
                        edge=elbow*(1+sin(a))*.5
                        grain=sin(7*a+.022*x)+.59*sin(11*a-.013*x+.25*d)
                        extra=(5+11*k+8*wrist if full else 1.7)-2.1*f
                        fold=(1+2*edge+(2.6 if full else 1.25)*wrist)*grain
                        fold+=4.8*edge*sin(x*.26+2.6*cos(a)+.55*d)
                        length=x+elbow*(8*cos(a)+3*sin(2*a))+wrist*3.4*sin(3*a+d*.5)
                        if full and x<220:fold+=3.3*grain
                        q=sleeve(length,a,r+extra+fold)
                        if x==145:
                            q=.53*cap[j]+.47*q
                            q[2]+=5*max(0,sin(a))
                        if x==166:q[2]+=4*max(0,sin(a))
                        q[2]-=max(0,extra)*.28
                        row.append(q)
                    rows.append(row)
                for x,r in [(end-6,36),(end,33),(end+3,32),(end+5,28)]:
                    rows.append([sleeve(x,a,r) for a in angles])
                self.patch(fabric,rows,d<0,True)
                self.cord(fabric,rows[0],2.1)
                # A folded seam closes each sleeve even without the gauntlet.
                self.cord(fabric,rows[-3],2.15)
            elif warm:
                start=387 if f else 380
                gauntlet=cuff([(start+12,33,OAT),(start-7,36,OAT),(start-8,43,OAT),
                       (start-2,46,OAT),(start+6,45,OAT),(start+10,42,OAT),
                       (start+12,43,CHESTNUT),(start+19,43,CHESTNUT),(start+21,41,CHESTNUT),
                       (start+38,38,HIDE),(447,35,HIDE),(471,32,HIDE),
                       (474,34,CHESTNUT),(481,34,CHESTNUT),(484,31,CHESTNUT),
                       (489,31,HIDE),(491,34,OAT),(497,35,OAT),(502,33,OAT),
                       (504,27,OAT),(488,25,OAT),(start+12,33,HIDE)])
                self.cord(CHESTNUT,[row[20] for row in gauntlet[5:16]],1.8)
            else:
                start=439 if f else 430
                cuff([(start+8,30,OAT),(start-2,32,OAT),(start-2,38,OAT),
                      (start+3,40,OAT),(start+8,40,OAT),(start+10,38,OAT),
                      (start+12,38,INK),(start+15,38,GOLD),(450+6*f,37,INK),
                      (477,33,INK),(482,33,INK),(486,34,GOLD),(489,34,INK),
                      (491,36,OAT),(496,36,OAT),(501,32,OAT),(501,25,OAT),
                      (494,24,OAT),(start+8,30,INK)])
                def p(x,z):
                    u=467+f*4+d*x
                    return sleeve(u,z/36,np.interp(u,[450+6*f,477,489],[37,33,34])+1.25)
                if d==1 and not f:self.knot(p,15,GOLD)
                else:
                    self.cord(GOLD,[p(-8+4*sin(.085*z),z) for z in np.linspace(-40,39,22)],1.16)
                    for z in (-26,0,25):
                        self.blossom(p(3,z),8.6,GOLD)
                        self.cord(GOLD,[p(-8,z-7),p(-2,z)],1.35)

    def piecework(self, panel, side):
        """Tailor the offcuts into the panel itself. Every edge on a colour
        change has identical positions on either side of its UV split."""
        f=self.female
        if f and side<0:
            cuts=[0,.37,.81,1.25,1.62,1.99,2.4,2.77,pi]
            cloth=[MOSS,JET,RIBBON,MOSS,INK,JET,RIBBON,MOSS]
            heights=[.019,.084,.124,.133,.07,.074,.13,.097,.08]
            flowers=[(.55,.56),(.82,1.15),(.97,.56),(2.51,1.)]
        elif f:
            cuts=[0,.44,.79,1.05,1.35,1.59,1.9,2.17,2.5,2.84,pi]
            cloth=[INK,INK,OAT,RIBBON,MOSS,JET,INK,RIBBON,JET,MOSS]
            heights=[.06,.06,.073,.089,.126,.094,.061,.075,.114,.094,.08]
            flowers=[(.92,.72),(1.26,.65),(1.38,1.08),(2.41,.87),(2.65,.5)]
        else:
            cuts=[0,.34,.77,1.35,1.84,2.37,2.84,pi]
            if side<0:
                cloth=[RIBBON,RIBBON,INK,INK,INK,RIBBON,RIBBON]
                heights=[.61,.38,.026,.054,.08,.029,.28,.47]
                flowers=[(2.45,.6),(2.61,.87)]
            else:
                cloth=[JET,JET,INK,INK,INK,INK,INK]
                heights=[.55,.33,.031,.086,.065,.08,.15,.47]
                flowers=[(.35,.84),(.54,.71)]
        pitch=16 if f else 14
        def edge(u):
            return np.interp(u,cuts,heights)
        def point(u,v,relief=0):
            return panel(u,v,side,relief)
        def stitch(p,q):
            self.cord(THREAD,[p,q],1.78,4)
        low=[]
        rim=[]
        ends=[]
        for i,color in enumerate(cloth):
            u0,u1=cuts[i:i+2]
            us=np.linspace(u0,u1,1+max(6,round((u1-u0)*34)))
            ends.extend(us[:-1])
            bottom=[[point(u,t*edge(u)) for u in us] for t in np.linspace(0,1,9)]
            low.extend(bottom[0][:-1])
            rim.extend(bottom[-1][:-1])
            self.patch(color,bottom,side>0)
            if color==INK:continue
            # Saddle stitches go across the join, rather than along a
            # separate floating ribbon. No seam between matching swatches.
            line=bottom[-1]
            length=np.linalg.norm(np.diff(line,axis=0),axis=1).sum()
            count=max(1,round(length/pitch))
            for k in range(count):
                u=u0+(u1-u0)*(k+.5)/count
                dv=.01 if f else .031
                tilt=.005+.006*cos(17*u)
                stitch(point(u-tilt,edge(u)-dv,1.6),point(u+tilt,edge(u)+dv,1.6))
            for j in (i,i+1):
                if j==0 or j==len(cloth) or cloth[j-1]==cloth[j]:continue
                if j==i and cloth[j-1]!=INK:continue
                u=cuts[j]
                count=round(np.linalg.norm(point(u,0)-point(u,edge(u)))/pitch)
                for n in range(count):
                    t=edge(u)*(n+.5)/count
                    stitch(point(u-.029,t-.002,1.6),point(u+.029,t+.002,1.6))
        ends.append(pi)
        rim.append(point(pi,edge(pi)))
        low.append(point(pi,0))
        # The cloth above the inserts starts on the same set of samples,
        # including the vertical darts and both ends of the centre seam.
        upper=[rim]+[[point(u,edge(u)+(1-edge(u))*t) for u in ends]
                     for t in np.linspace(0,1,40 if f else 19)[1:]]
        self.patch(INK,upper,side>0)
        front=[point(0,v) for v in np.linspace(0,edge(0),9)[:-1]]+[row[0] for row in upper]
        # The return underneath the edge meets the lining of the opening.
        binding=front[::-1]+low[1:]
        self.cord(TAN,binding,4.2 if f else 3.0,7)
        self.cord(THREAD,[point(.029,t,1.3) for t in np.linspace(.015,1,55)],1.28)
        self.cord(TAN,[point(u,.015,1.3) for u in ends],1.35)
        for a,length in flowers:
            base=edge(a)
            h=(.119 if f else .31)*length
            def stem(u,v):return point(a+u+.022*sin(v*3),base+h*v,2.3)
            self.cord(THREAD,[stem(0,v) for v in np.linspace(-.17,1,9)],1.42)
            for j,sign in enumerate((1,-1)):
                v=.27+.32*j
                self.cord(THREAD,[stem(0,v-.13),stem(sign*.031,v),stem(sign*.053,v+.12)],2.55)
            # Petals turn with the garment normal even on the back.
            for angle in np.arange(5)*2*pi/5:
                self.dot(THREAD,point(a+.034*sin(angle),base+h+(.012 if f else .034)*cos(angle),3),4.7)
            self.dot(PAPER,point(a,base+h,4),3.8)
        if f and side<0:
            self.knot(lambda x,z:point(.18+x/210,.136+z/549,3),18)
        if not f and side>0:
            self.knot(lambda x,z:point(2.74+x/149,.25+z/165,3),17)

    def outing_wrap(self):
        f=self.female
        def panel(a,t,side,lift=0):
            if f:
                gap=-.535+.64*(1-t)**3.9 if side<0 else -.74
                base=385+(76 if side<0 else 0)*max(0,1-a/1.19)**2
            else:
                gap=.104+.155*(1-t)**1.4
                base=761+35*(a/pi)**.8+7*sin(2*a)+10*(a/pi)**13
            angle=side*(a+(1-a/pi)*gap)
            s,c=sin(angle),cos(angle)
            hang=1-t
            z=base+(969-base)*t
            r=np.interp(z,[383,620,738,798,846,894,933,969],[225,199,179,171,165,157,145,129])
            fore=np.interp(z,[383,620,740,786,840,902,969],[94,94,98,100,96,95,93])
            rear=np.interp(z,[383,620,740,786,840,902,969],[133,128,119,116,122,124,113])
            # Fullness falls from the hip and gathers beside the knot. Keep
            # the middle of the wrap quiet, even where both layers overlap.
            crease=angle+.032*sin(z*.012+angle*3)+.07*t*sin(4*angle)
            folds=(.64*sin(10*crease)+.48*cos(15*crease+.46)
                    -.9*np.exp(-((abs(crease)-.79)/.105)**2))
            pleat=(4+15*hang**1.5 if f else 2.2+4*hang)*folds
            pleat*=.27+.73*min(1,abs(s)*1.9)
            if f:
                pleat+=10*max(0,c)**1.3*(1 if side<0 else -.28)
                pleat*=min(1,(970-z)/46)
            extra=lift+pleat
            z+=hang**3*(5*sin(angle*6)+4*cos(4*angle)-4*c)
            y=((fore if c>=0 else rear)+extra)*c*(1+.34*s*s)
            return np.array([(r+extra)*s,y,z])
        start=len(self.p)
        if not f:
            for side in (-1,1):
                mark=len(self.p)
                vest=[]
                for t in np.linspace(0,1,10):
                    row=[]
                    for v in np.linspace(0,1,12):
                        z=820+48*abs(v-.44)+(149-48*abs(v-.44))*t
                        x=side*(1+62*v)
                        row.append((x,90-9*v*v+2.3*sin(4*v),z))
                    vest.append(row)
                self.patch(FLAX,vest,side>0)
                self.piping(TAN,vest,2)
                self.split_panels.append((side,slice(mark,len(self.p))))
        for side in (-1,1):
            mark=len(self.p)
            self.piecework(panel,side)
            if not f:self.split_panels.append((side,slice(mark,len(self.p))))
        # Both layers and the scarf ends must follow the same thigh under
        # the folded overlap. The knot stays on the belt.
        stop=len(self.p)
        self.sash()
        self.drape_panel=slice(start,len(self.p) if f else stop)

    def sash(self):
        """A biased strip wraps back on itself and compresses into one knot.
        All three colours share the same two fold lines."""
        f=self.female
        def turn(a,t,offset):
            s,c=sin(a),cos(a)
            pinch=np.exp(-((a-.52)/.49)**2)
            z=982+(t-.5)*(95-40*pinch)+(5 if f else 12)*sin(a-.25)
            z+=4*sin(3*a+1.5*t)+2*sin(4*a)*t
            radius=np.interp(z,[920,954,990,1014,1038],[158,145,130,118,111])
            depth=np.interp(z,[920,954,990,1014,1038],[106,104,97,94,92])
            rear=np.interp(z,[920,954,990,1014,1038],[134,127,114,98,85])
            relief=offset+3.3*sin(3*pi*t)**2+1.5*cos(7*a-2*t)
            return np.array([(radius+relief)*s,((depth if c>0 else rear)+relief)*c*(1+.08*s*s),z])
        angles=np.linspace(-pi,pi,105)
        # Rounded returns close the inside of the strip, including when
        # viewed from above as a loose inventory item.
        profile=[(0,-11),(0,-4),(.025,0),(.072,2),(.133,2),(.21,0),(.246,-1),
                 (.261,1),(.33,1),(.5,1),(.64,1),(.722,1),(.746,-1),(.78,0),
                 (.88,2),(.95,2),(.985,1),(1,-3),(.992,-12),(.93,-15)]
        rows=[[turn(a,t,w) for a in angles] for t,w in profile]
        for color,a,b in [(RIBBON if f else FLAX,0,6),(PINE if f else RIBBON,6,12),
                          (RIBBON if f else FLAX,12,len(rows)-1)]:
            self.patch(color,rows[a:b+1],True,True)
        self.patch(RIBBON,[rows[-1],rows[0]],True,True)
        for idx in (3,7,11,16):self.cord(TAN,rows[idx],1.8)
        # Both tails run out of the compressed section. Their cross-sections
        # follow the front of the garment; only the tips clear the cloth.
        start=len(self.p)
        for i in (0,1):
            length=([267,214] if f else [211,163])[i]
            def end(u,t):
                width=13+15*min(1,3*t)
                x=68+(39-57*i)*t+6*sin(1.55*pi*t)+width*u
                z=984-length*t+u*t*(5 if f else 14)
                a=np.arcsin(x/np.interp(z,[710,850,946,985],[187,169,155,143]))
                y=(100+3*i+4*sin(4*t))*cos(a)*(1+.32*sin(a)**2)
                y+=7*i+3+3*sin(4*u+3*t)+4*t**2
                return np.array([x,y,z])
            rows=[[end(u,t) for u in np.linspace(-1,1,11)] for t in np.linspace(0,1,19)]
            self.patch(RIBBON if i else FLAX,rows,False)
            for edge in ('left','top','right'):self.piping(TAN,rows,2,edge)
            if f:
                for u in np.linspace(-.9,.9,9):
                    self.cord(FLAX,[end(u,1),end(u,1)+[1,1,-15-3*cos(6*u)]],1.85)
                for t in np.linspace(.23,.88,6):
                    self.cord(THREAD,[end(u,t+v)+[0,1,0] for u,v in
                                     ((0,-.056),(.44,0),(0,.056),(-.44,0),(0,-.056))],1.45)
            elif i:
                self.cord(THREAD,[end(.13*sin(t*17),t)+[0,2,0] for t in np.linspace(.19,.91,26)],1.36)
                for t in (.33,.52,.73):self.blossom(end(.22*sin(t*14),t)+[0,3,0],10)
        if not f:self.hangers.append((1,slice(start,len(self.p))))
        # Loops taper into a wrapped, slightly twisted knot. The far loop
        # curves away around the hip with the rest of the band.
        if f:
            for side in (-1,1):
                rows=[]
                for a in np.linspace(0,2*pi,35):
                    t=(1-cos(a))*.5
                    row=[]
                    for u in np.linspace(-1,1,13):
                        x=68+side*(5+55*t+8*u*t)
                        y=105-31*side*t-11*t*t+13*sin(a)+4*cos(4*u)
                        row.append([x,y,983+t*(19*side+(15+2*side)*u)+9*u])
                    rows.append(row)
                self.patch(FLAX,rows,side>0)
                for edge in ('left','right'):self.piping(RIBBON,rows,3.4,edge)
        knot=[]
        for v in np.linspace(-1,1,13):
            row=[]
            for a in np.linspace(-pi,pi,33):
                r=22+2*cos(2*pi*v)+2*sin(2*a+v)
                row.append([68+18*v+5*sin(a),100-.48*18*v+r*cos(a),985+1.08*r*sin(a)-v*6])
            knot.append(row)
        self.patch(RIBBON,knot,False,True)
        for row in (knot[2],knot[-3]):self.cord(TAN,row,1.8)
        for j in (0,-1):
            # Fold the end of the binding under the knot and into the tails.
            lip=np.array(knot[j])
            center=np.mean(lip,axis=0)
            cap=[center+(lip-center)*k for k in (1,.84,.2,.015)]
            self.patch(RIBBON,cap,j==0,True)

    def waist(self):
        self.wrap_skirt=True
        f=self.female
        if self.style==8:
            self.outing_wrap()
            return
        def panel(a,t,side,extra=0):
            gap=(.045 if not f else -.14)+(.117 if not f else .35)*(1-t)**2.6
            theta=side*(a+(1-a/pi)*gap)
            h=(1-a/pi)**7*(1-t)**4
            z=697+288*t+(69 if f else 8)*h-18*t*(1-t)+13*cos(a)*(1-t)
            z+=4*cos(7*a)*((1-t)**.5)
            r=np.interp(z,[390,675,825,885,945,980],[231,185,173,166,146,130])
            dep=np.interp(z,[390,675,820,885,945,980],[158,112,113,119,113,102])
            crease=(3+5*(1-t))*cos(11*theta+.8*t)+3*sin(5*theta-2*t)
            ripple=crease+extra
            u=sin(theta)
            c=cos(theta)
            flatten=max(0,1-abs(u)**3)**.4
            y=(dep+ripple)*(t*c+(1-t)*np.sign(c)*flatten)-11
            if f and side<0:y+=6*max(0,c)**4
            return np.array([(r+ripple)*u,y,z])
        start=len(self.p)
        for side in (-1,1):
            mark=len(self.p)
            count=55
            def strip(col,a0,a1,t0,t1,d=0,n=6,m=5):
                rows=[[panel(a,t,side,d) for a in np.linspace(a0,a1,n)]
                      for t in np.linspace(t0,t1,m)]
                self.patch(col,rows,side>0)
                return rows
            cloth=strip(TWILL if f else INK,0,pi,0,1,0,count,24)
            col=BRICK
            self.piping(col,cloth,4)
            self.piping(col,cloth,3,'left')
            def motif(x,z):
                t=.235+z/272
                return panel(.354+x/160,t,side,4)
            if side==-1:self.knot(motif,16)
            else:
                self.blossom(motif(0,10),10)
                self.cord(THREAD,[motif(-7,-18),motif(0,-6),motif(0,7)],1.7)
            self.split_panels.append((side,slice(mark,len(self.p))))
        self.drape_panel=slice(start,len(self.p))
        # The outer waistband folds down over the cut edge of the coat.
        # A narrow leather belt passes through the two loops of the pouch.
        def belt(a,t,depth=0):
            z=990+46*t+6*sin(a-.4)
            r=136-16*t+depth
            y=(113 if cos(a)>0 else 122)-17*t+depth
            return np.array([r*sin(a),y*cos(a),z])
        angles=np.linspace(-pi,pi,85)
        strap=[[belt(a,t,b) for a in angles] for t,b in
               [(-.51,-15),(-.55,-4),(-.5,0),(-.39,1),(.4,1),(.5,0),
                (.53,-4),(.5,-16),(-.51,-15)]]
        self.patch(HIDE,strap,True,True)
        for j in (3,4):self.cord(CHESTNUT,strap[j],1.75)
        for mid in (-2.43,-1.61,-1.27,-.76,-.22,.42,1.38,2.28):
            loop=[[belt(a,t,b) for a in np.linspace(mid-.058,mid+.058,7)]
                  for t,b in [(-.59,-7),(-.54,4),(-.4,7),(.4,7),(.57,4),(.57,-9)]]
            self.patch(CHESTNUT,loop,True)
            for edge in ('left','right'):self.piping(HIDE,loop,1.5,edge)
        # The curved buckle bears on the two edges of the strap. Sweep a
        # closed, rounded frame so there is no second bar at the join.
        half=24.5 if f else 27.5
        def frame(x,z,d):
            t=z/46
            a=np.arcsin((6+x)/(136-16*t))
            return belt(a,t)+[0,d,0]
        rim=[]
        for depth,relief in [(1,0),(2,2.9),(5,3.7),(8,2.4),(9,0),(8,-2.4),(5,-3.7),(2,-2.9),(1,0)]:
            row=[]
            for i,(sx,sz) in enumerate(((-1,-1),(1,-1),(1,1),(-1,1))):
                for a in np.linspace(pi+i*pi/2,pi+(i+1)*pi/2,5):
                    row.append(frame(sx*(half-6)+(6+relief)*cos(a),
                                     sz*10+(6+relief)*sin(a),depth))
            rim.append(row+row[:1])
        self.patch(GOLD,rim,False,True)
        self.cord(BRASS,[frame(x,0,7) for x in (-half-2,-11,6)],3)
        self.dot(LINING,frame(6,0,3),3)
        for a in (.55,.66,.77,.88):
            self.dot(LINING,belt(a,0,1),3.1)
        start=len(self.p)
        # Closed rounded gussets, bowed along the same belt arc as the loops.
        def pocket(u,v,depth):
            a=-1.01+(.36 if f else .4)*u
            r=155-.21*v+depth
            return np.array([r*sin(a),(.83*r+depth*.15)*cos(a),
                             966+v+(12 if f else 7)*u*u-5*u])
        rows=[]
        for v,w,b in [(-101,.2,-2),(-98,.6,9),(-91,.89,15),(-82,1,19),
                      (-59,1,19),(-32,1,18),(-15,1,13),(0,.95,5),(6,.88,-7),
                      (3,.84,-23),(-26,.9,-27),(-72,.91,-23),(-92,.61,-18),(-101,.2,-2)]:
            rows.append([pocket(t*w,v,b+2*cos(t*pi)) for t in np.linspace(-1,1,18)])
        self.patch(CHESTNUT,rows,True)
        for i in (0,-1):
            side=[row[i] for row in rows]
            center=np.mean(side,axis=0)
            self.patch(HIDE,[side,[center+.01*(p-center) for p in side]],i==0)
        lip=[row[0] for row in rows[6::-1]]+rows[0][1:]+[row[-1] for row in rows[1:7]]
        self.cord(HIDE,lip,2.85)
        flap=[]
        for v,b in [(-55,24),(-50,26),(-25,24),(-6,18),(6,9),(8,-6),(5,-19)]:
            flap.append([pocket(t,v+max(0,-v)*.19*t*t,b+4*cos(t*pi*.58))
                         for t in np.linspace(-1,1,25)])
        self.patch(HIDE,flap,True)
        self.piping(CHESTNUT,flap,2.55)
        for p,q in zip(flap[1][::2],flap[1][1::2]):self.cord(FLAX,[p,q],.94,4)
        self.dot(BRASS,flap[1][12],8.1)
        self.hangers.append((-1,slice(start,len(self.p))))

    def trousers(self,side,top,bag):
        """Bend the grain at the knee and gather the slack inside the boot."""
        rows=[]
        gathers=[(-10,40),(0,43),(12,46),(21,53),(32,57+bag*.5),
                 (46,53),(54,48),(63,53),(79,52)]
        profile=[(top+z,r) for z,r in gathers]
        if self.style==8:
            profile.extend([(261,51),(309,55),(356,56),(393,52),(424,49)])
        profile.extend([(451,48),(466,52),(478,54),(489,52),(503,54),
                        (511,57),(523,54),(535,57),(546,53),(568,59),
                        (609,65),(671,72),(738,78),(767,79),(786,78)])
        for z,r in profile:
            row=[]
            for a in np.linspace(0,2*pi,33):
                s,c=sin(a),cos(a)
                ankle=max(0,1-abs(z-top-46)/46)
                knee=max(0,1-abs(z-512)/65)
                shin=max(0,1-abs(z-326)/120)
                ease=np.interp(z,[top,top+26,459,510,570,660,760],[0,1,.27,.55,.74,.93,0])
                wrinkle=sin(5*a+side*.5+.02*z)+.56*cos(7*a-.017*z)
                fold=sin(z*.162+2.4*s+.52*side+.72*c)
                slack=1.38*wrinkle+(3.45*ankle+3.8*knee)*fold
                taper=(3 if not self.female else 8) if self.style==8 else 0
                width=r+ease*(bag*.69-taper)+slack
                front=(r+slack*.64)*1.01-taper*ease*.78+bag*.68*ease
                dx=side*(89-4*shin+width*s)
                y=front*c-9-7*shin+9*knee+6*sin(z*.012)
                h=z+(16*knee+11*ankle)*sin(a+.28*side)+2*wrinkle
                row.append([dx,y,h])
            rows.append(row)
        return rows

    def shoes(self,side,x,boot,leather):
        # The vamp, heel, welt and lining share a continuous last. Return the
        # collar inside the trousers instead of stacking rings on the ankle.
        winter=self.style==7
        f=self.female
        profile=[(3,2,39,-35),(3,46,143,65),(6,52,151,68),(15,54,153,70),
                 (18,54,153,70),(19,55,154,71),(23,54,153,70),(25,52,150,68),
                 (29,52,150,68),(42,52,148,66),(55,51,141,64),(63,49,128,63),
                 (72,47,105,61),(78,47,88,60),(88,45,67,60),(98,43,57,60)]
        if winter or not f:
            profile.extend([(113,42,47,58),(124,46,47,62),(131,43,39,59),
                            (140,43,39,59),(150,46,41,61)])
        if winter:profile.extend([(165,46,41,61),(194,47,42,61)])
        elif f:profile.extend([(104,43,54,58),(110,46,52,60)])
        else:profile.append((161,47,41,61))
        h,r,y,b=profile[-1]
        profile.extend([(h+4,r+2,y+2,b+2),(h+8,r-1,y-1,b-1),
                        (h+8,r-8,y-9,b-9),(h-28,r-9,y-9,b-10)])
        last=np.array(profile)
        def shoe(i,a,lift=0):
            h,r,front,rear=last[i]
            s,c=sin(a),cos(a)
            mid=(front-rear)/2
            # Slightly wider ball, indented instep, swept upward at the toes.
            taper=1+.127*c*max(0,1-h/91)
            sole=max(0,1-h/57)
            arch=sole*10*(np.exp(-((c+.52)/.26)**2)+max(0,c)**9)
            return np.array((x+side*s*(taper*r+lift),
                             mid+((front+rear)/2+lift)*c,h+arch))
        rounds=[[shoe(i,a) for a in np.linspace(-pi,pi,49)] for i in range(len(profile))]
        for col,i,j in [(LINING,0,4),(CHESTNUT,4,7),(leather,7,-4),(HIDE,-4,-1)]:
            self.patch(col,rounds[i:j+1] if j!=-1 else rounds[i:],side>0,True)
        self.cord(CHESTNUT,rounds[5],1.65)
        self.cord(HIDE,rounds[-4],2.9)
        for sign in (-1,1):
            seam=[shoe(i,sign*(1.31-.6*min(1,(i-8)/6)),.8) for i in range(8,len(last)-4)]
            self.cord(CHESTNUT,seam,1.55)
        # Run the facing along the leather, including the bend of the instep.
        i=16 if winter or not f else 12
        band=[[shoe(j,a,2.6) for a in np.linspace(-pi,pi,41)] for j in range(i,i+3)]
        self.patch(CHESTNUT,band,side>0,True)
        for edge in ('bottom','top'):self.piping(HIDE,band,1.65,edge)
        if winter:
            # The crossed bindings meet round the calf and turn underneath
            # the fleece. The foot of the gaiter closes onto the leather last.
            def leg(t,a,e=0):
                r=np.interp(t,[0,.05,.2,.8,1],[48,56,56,62,62])+e
                return np.array([x+side*r*sin(a),-10+r*cos(a),
                                 182+173*t+6*t*sin(a-.4)])
            shell=[[leg(t,a) for a in np.linspace(-pi,pi,49)] for t in np.linspace(0,1,21)]
            self.patch(BRICK,shell,side>0,True)
            self.piping(CHESTNUT,shell,3.2)
            for d in (-1,1):
                strap=[[leg(.08+.84*t,d*(pi-2*pi*t)+u,3+d*1.58)
                        for u in (-.19,-.14,.14,.19)] for t in np.linspace(0,1,57)]
                self.patch(TAN,strap,side>0)
                for edge in ('left','right'):self.piping(FLAX,strap,1.3,edge)
                for row in (strap[0],strap[-1]):self.dot(CHESTNUT,row[1],5)
            self.ring(OAT,[(330,61,50,72),(335,68,59,78),(341,72,62,82),
                           (359,71,62,83),(367,65,57,76),(369,47,38,56),
                           (346,44,34,54)],x,40,2.4)
        else:
            # Project all three loops down onto the actual convex strap.
            def ornament(dx,dz):
                v=i+1+dz/12.
                j=int(v)
                a=side*dx/46.
                return shoe(j,a,4.1)*(1-v+j)+shoe(j+1,a,4.1)*(v-j)
            self.knot(ornament,14,GOLD)
