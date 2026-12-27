"""Majungbul clothier's patterns in P09 millimetres. See author_residents.py."""
from math import sin, cos, pi, sqrt
import numpy as np

from resident_patterns import Pattern
from textiles import (OAT, FLAX, INK, BRICK, CHESTNUT, HIDE, GOLD, BRASS, LINING,
    PINE, NAVY, TEAL, TAN, RUST, THREAD, PAPER, DARK, MOSS, JET, RIBBON)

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
        # Each row is a closed section tilted from the forehead towards the
        # nape. Rotate the direction of the grain as it falls onto the cape.
        self.trailing=True
        f=self.female
        reach=1228 if f else 1258
        # width, centre x, outside (y,z), inside (y,z)
        profile=[
            (95,0,85,1463,-128,1425),(101,0,94,1465,-139,1427),
            (102,0,95,1474,-142,1435),(103,0,95,1481,-146,1439),
            (106,0,93,1509,-148,1445),(107,0,83,1539,-150,1455),
            (100,0,55,1561,-151,1464),(94,0,15,1575,-152,1468),
            (87,0,-26,1574,-153,1466),(81,0,-81,1563,-154,1452),
            (78,0,-121,1544,-122,1438),(74,0,-148,1518,-94,1425),
            (70,0,-160,1480,-75,1411),(64,4*f,-164,1448,-64,1397),
            (60,11*f,-168,1412,-60,1376),(57,17*f,-166,1373,-57,1354),
            (56,16*f,-158-14*f,1347,-65,1339)]
        for t in (.15,.32,.5,.65,.78,.9,.98,1):
            z=1339+(reach-1339)*t
            outside=-(158-8*sin(t*pi)+t*(30+40*f)+f*(14+32*sin(pi*t)))
            profile.append((53+(7 if f else 2)*t,f*(16-26*t),outside,z,outside+8+90*(1-t)**3,z))
        def at(i,a):
            w,x,y,z,b,h=profile[i]
            t=(1+cos(a))*.5
            fold=min(1,i/8)*min(1,(len(profile)-i)/6)
            u=sin(a)
            tip=max(0,(i-16)/8)**2
            raised=(31*(1-sqrt(max(0,1-u*u))) if f else 16*max(0,abs(u)-.65)/.35)
            # Sweep the loose tail over one shoulder and let its end
            # settle against the sloping shoulder cape.
            drift=np.interp(i,[0,5,10,15,21,24],[0,3,20,48,75,84])
            tilt=(6+4*f)*u*max(0,1-i/8)
            rolled=max(0,1-i/7)
            sag=max(0,(i-12)/12)
            return np.array((x+w*u+fold*3*sin(a*3+.67*i)-drift,
                b+(y-b)*t+fold*(4*cos(9*a+.28*i)+3*sin(4*a-.34*i))+.29*drift-14*sag**3,
                h+(z-h)*t+fold*3*sin(5*a+.42*i)+tip*raised+tilt+rolled*12-17*sag))
        angles=np.linspace(-pi,pi,49)
        rings=[[at(i,a) for a in angles] for i in range(len(profile))]
        self.patch(OAT,rings[:4],True,True)
        self.patch(RUST,rings[3:],True,True)
        self.piping(OAT,rings[1:],5)
        self.piping(TAN,rings[3:],1.3)
        self.cord(RUST,rings[-1],4)
        for offset in (0,1):
            q=1.34-.19*offset
            left=[at(i,-q) for i in range(12,23-offset)]
            right=[at(i,q) for i in range(12,23-offset)]
            rim=[at(23-offset,a)+[0,-2,2] for a in np.linspace(-q,q,24)]
            self.cord(TAN,left+rim+right[::-1],2.35)
        if not f:
            path=[at(i,0) for i in range(3,21)]
            for p,q in zip(path,path[1:]):
                for t in (0,.5):
                    self.cord(TAN,[p+t*(q-p),p+(t+.28)*(q-p)],1.35,4)
        else:
            for sign in (-1,1):
                p=at(4,1.04*sign)
                self.blossom(p,8,GOLD)
                self.cord(GOLD,[p,at(4,1.16*sign),at(4,1.31*sign)],1.6)
        def embroider(x,z):
            # The motif follows the slope of the hanging panel.
            i=np.interp(reach+30+z,[p[3] for p in profile[:15:-1]],np.arange(24,15,-1))
            a=np.arcsin((x-8)/57.)
            j=min(23,int(i))
            return at(j,a)*(1-i+j)+at(j+1,a)*(i-j)+[0,-2,0]
        self.knot(embroider,16,GOLD)
        self.cord(GOLD,[embroider(x,z) for x,z in ((14,1),(22,9),(24,22))],1.5)
        self.blossom(embroider(24,24),8,GOLD)

    def lantern(self,x,y,z):
        start=len(self.p)
        # A leather bridge under a ring, hood, two rails, glass and flame.
        self.patch(HIDE,[[(x+dx,y-abs(dx)*.21,z+dz) for dx in (-56,-43,0,43,56)]
                        for dz in (-10,10)],True)
        for sign in (-1,1):
            self.dot(GOLD,(x+sign*46,y-9,z),4)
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
            inner=12+34*(1-t)+77*f*(1-t)**2.4
            theta=pi*u+max(0,1-2*u)*np.arcsin((inner+shift*side*t**4)/w)
            c=cos(theta)
            s=sin(theta)
            r=(6+9*(1-t))*sin(8*theta+side*.4*(1-u)+t*3)+4*cos(15*theta+t*2)
            r+=4*sin(23*theta+1.6*t)
            r*=min(1,u*16)
            r*=1-.66*s**8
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
            z+=end*((22+95*f)*(1-u)**28+10*sin(5*theta+.6)+7*s)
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
        # A separately cut, standing collar continues around the opening
        # into the curved wool binding of the shoulder cape.
        def mantle(a,t):
            x,c=sin(a),cos(a)
            w=np.interp(t,[0,.14,.29,.43,.58,.78,1],[75,89,155,194,219,238,255])
            rise=44*x*x*sin(pi*t*.88)
            z=1342-(171 if f else 196)*t+rise+(14*x*c if f else 0)
            z-=(28 if f else 41)*max(0,1-t*2)**2*max(0,c)**8
            radius=np.interp(t,[0,.2,.38,.58,.77,1],[80,98,133,164,176,183])
            gather=3*sin(a*9+3*t)
            front=10*(1-t)*max(0,c)**6
            return np.array(((w+gather)*x+shift*(1-t)*max(0,c)**4,
                -17+(radius+gather)*c*(1+.25*x*x)+front,z))
        if f:
            for i in range(2):
                rows=[]
                for v in np.linspace(0,1,10):
                    row=[]
                    for a in np.linspace(-pi,pi,73):
                        t=(.02 if i else .205)+(.39 if i else .795)*v
                        t+=.089*sin(a+.1)*v+.068*sin(2*a)*v
                        p=mantle(a,t)
                        p+=np.array([sin(a),cos(a),0])*(8+9*i+13*sin(pi*v))
                        p[2]+=v*24*cos(a-.42)**4
                        row.append(p)
                    rows.append(row)
                self.patch(RUST,rows,False,True)
                self.piping(RUST,rows,6,'top')
                if i:self.piping(OAT,rows,4)
        else:
            for d in (-1,1):
                band=[]
                for t in np.linspace(0,1,12):
                    row=[]
                    for a in np.linspace(.113+.23*t,pi,36):
                        row.append([d*(75+6*t)*sin(a), -15+(121-26*t)*cos(a),
                                    1269+70*t-19*(1-t)*cos(a)])
                    band.append(row)
                self.patch(RUST,band,d>0)
                self.piping(OAT,band,8,'top')
                self.piping(OAT,band,7,'left')
                rows=[]
                for t in np.linspace(0,1,25):
                    gap=(.25*(1-t)**7+.075+.072*t**2)
                    row=[]
                    for a in np.linspace(gap,pi,46):
                        p=mantle(d*a,t)
                        p[2]+=37*(cos(a)**10)*t**2 if a<1.56 else 0
                        row.append(p)
                    rows.append(row)
                self.patch(RUST,rows,d<0)
                self.piping(OAT,rows,7,'left')
                self.piping(OAT,rows,8,'top')
        self.lantern(shift,188 if f else 170,1239 if f else 1222)

    def shirt(self):
        # Use the shared body block (same bodice shaping as the rest of the
        # wardrobe), with our full sleeve and a new collar and fastening.
        super().shirt()
        f=self.female
        levels=[965,990,1014,1026,1055,1100,1142,1175,1215,1254,1277,1294]
        def placket(center,width,cloth,offset):
            rows=[]
            for z in levels:
                row=[self.chestpoint(z,center(z)+v*width(z),offset) for v in np.linspace(-1,1,15)]
                rows.append(row)
            self.patch(cloth,rows,True)
            return rows
        if self.style==7:
            # Padded yoke, continuous from the spine over the shoulders.
            quilt=[]
            for t in np.linspace(0,1,8):
                row=[]
                for a in np.linspace(-pi,pi,65):
                    bottom=1202+29*cos(a)+22*abs(sin(a))
                    row.append(self.chestpoint(bottom*(1-t)+1298*t,a,3+2*sin(pi*t)))
                quilt.append(row)
            self.patch(NAVY,quilt,True,True)
            self.piping(TEAL,quilt,2.2)
            def cross(z):
                return .36*np.clip((z-998)/202,0,1)*min(1,(1310-z)/63) if f else 0
            mid=placket(cross,lambda z:.022,BRICK,7)
            self.piping(BRICK,mid,1.7,'right')
            self.piping(BRICK,mid,1.7,'left')
            # Soft overlapping inner shawl on the women's jacket.
            if f:
                rows=[]
                for t in np.linspace(0,1,8):
                    row=[]
                    for a in np.linspace(-pi,pi,49):
                        z=1290+50*t-41*cos(a)+16*sin(a)
                        row.append(self.chestpoint(z,a,7+sin(t*pi)*6))
                    rows.append(row)
                self.patch(OAT,rows,True,True)
                self.piping(BRICK,rows,2.5)
            for z in ([1157,1224] if f else [1098,1162,1224]):
                bar=[self.chestpoint(z+v,cross(z)+a,10) for a,v in
                     [(-.182,0),(-.14,0),(-.03,0),(.09,0),(.14,1),(.167,5)]]
                self.cord(CHESTNUT,bar,5.2)
                self.dot(GOLD,bar[1],4.2)
                x,y,h=bar[-2]
                self.cord(GOLD,[(x+i,y+2,h+j) for i,j in
                          ((-4,-4),(1,-6),(5,0),(-3,10),(-2,0),(-4,-4))],2.5)
        else:
            # The lapels are separate turned edges of the jacket. The men's
            # ochre waistcoat ends in a V under the ivory shirt bib.
            def vest(z):
                return np.interp(z,[965,1025,1142,1215,1277,1294],
                                 [.08,.052,.038,.035,.24,.38] if f else [.35,.31,.245,.235,.48,.62])
            bib=placket(lambda z:0,vest,INK if f else FLAX,6)
            if f:
                lining=[[self.chestpoint(z,a,10) for a in np.linspace(-g,g,13)]
                        for z,g in ((1224,.02),(1254,.19),(1277,.38),(1295,.55))]
                self.patch(OAT,lining,True)
            for edge in ('left','right'):self.piping(THREAD,bib,1.65,edge)
            if not f:
                rows=[[self.chestpoint(z,t*a,10) for t in np.linspace(-1,1,13)]
                      for z,a in [(1178,.016),(1215,.152),(1254,.28),(1277,.365),(1295,.52)]]
                self.patch(OAT,rows,True)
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
                            z=1296+14*t-(1-t)*(27+45*cos(a)**2+16*sin(3*a))*max(0,1-a/2)
                            row.append(self.chestpoint(z,side*a,14+7*sin(t*pi)))
                        rows.append(row)
                    self.patch(INK,rows,side>0)
                    self.piping(THREAD,rows,2.25)
                    self.piping(THREAD,rows,1.9,'left')
                    path=[self.chestpoint(z,a*side,23) for z,a in
                          [(1237,.16),(1236,.25),(1238,.35),(1244,.46),(1251,.54),(1260,.61)]]
                    self.cord(THREAD,path,1.35)
                    for p,dz in zip(path[1::2],(1,-1,1)):
                        self.cord(THREAD,[p,np.array(p)+[3*side,2,6*dz]],2.75)
                else:
                    rows=[]
                    for z,b in [(1095,.02),(1142,.145),(1175,.25),(1215,.415),
                                (1233,.51),(1242,.28),(1258,.51),(1277,.402),(1296,.272)]:
                        rows.append([self.chestpoint(z,side*(vest(z)+t*b),11+4*sin(pi*t))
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
        if liner:return
        f=self.female
        warm=self.style==7
        for d in (-1,1):
            def sleeve(x,a,r):
                y=np.interp(x,[110,210,300,380,485,515],[-21,-27,-30,-29,-28,-21])
                return (d*x,y+r*cos(a),1242+r*.93*sin(a))
            def tube(c,profile,fold=0):
                rows=[[sleeve(x,a,r+fold*sin(7*a+.027*x)) for a in np.linspace(-pi,pi,29)]
                      for x,r in profile]
                self.patch(c,rows,d==-1,True)
            if upper:
                loose=8 if not warm and f else 3 if not warm else 0
                cap=55 if f else 59
                fabric=TEAL if warm else OAT if f else INK
                end=388 if warm else 436
                shoulder=[(87,29),(107,46),(138,cap),(164,cap)]
                if f and not warm:
                    shoulder=[(84,27),(102,54),(116,61),(134,63),(147,61),(164,57)]
                tube(fabric,shoulder+[(205,cap-5),
                    (271,45+loose),(307,42+loose),(329,43),(344,41),(356,44+loose),
                    (end-15,39+loose),(end,34 if warm else 31)],2.6 if f else 1.8)
                tube(fabric,[(end-7,36),(end+5,38),(end+16,31),(end+18,28)],1.3)
                if warm:
                    tube(NAVY,[(105,45),(134,cap+3),(153,cap+4),(177,cap+1)],1)
                    tube(TEAL,[(174,cap+2),(181,cap+3),(183,cap-3)])
            elif warm:
                # Lined gaiters over the sleeve, tapered into the wrist.
                start=387 if f else 380
                tube(HIDE,[(start,41),(start+6,43),(start+25,40),(447,35),(482,29),(503,30)],.9)
                for z,r in ((start,44),(492,31)):
                    tube(OAT,[(z-6,r-5),(z-3,r+2),(z+4,r+2),(z+9,r-2)])
                for z,r in [(start+16,43),(477,31)]:
                    tube(CHESTNUT,[(z-2,r-1),(z,r+1),(z+7,r+1),(z+8,r)])
            else:
                start=439 if f else 430
                tube(INK,[(start-3,33),(start,37),(start+7,38),(477,32),(495,33),(501,30)])
                for x,r in [(start+4,39),(494,34)]:
                    tube(OAT,[(x-3,r-1),(x,r+1),(x+6,r),(x+9,r-2)])
                for x,r in [(start+14,38),(484,34)]:
                    tube(GOLD,[(x-2,r),(x+2,r)])
                def p(x,z):
                    return np.array(sleeve(470+d*x,z/36,37.6-x*d*.104))
                if d==1 and not f:self.knot(p,15,GOLD)
                else:
                    self.cord(GOLD,[p(-8+4*sin(.085*z),z) for z in np.linspace(-40,39,22)],1.16)
                    for z in (-26,0,25):
                        self.blossom(p(3,z),8.6,GOLD)
                        self.cord(GOLD,[p(-8,z-7),p(-2,z)],1.35)

    def outing_wrap(self):
        f=self.female
        # The long skirt closes from the wearer's left hip across the right
        # knee. The short coat tails have a clear centre vent and a vest point.
        def panel(a,t,side,lift=0):
            if f:
                gap=-.55+1.42*(1-t)**3.9 if side<0 else -1.19
                base=391+(67 if side<0 else 0)*max(0,1-a/2.3)**2
            else:
                gap=.21+.071*(1-t)
                base=773+48*(a/pi)**.8
            angle=side*(a+(1-a/pi)*gap)
            z=base+(976-base)*t+3*sin(7*angle)*((1-t)**.5)
            r=np.interp(z,[390,630,760,835,902,976],[237,216,189,173,157,130])
            dep=np.interp(z,[390,640,760,820,900,976],[148,143,129,120,120,102])
            s,c=sin(angle),cos(angle)
            folds=(7 if f else 3)*(.42+.58*(1-t))*cos(12*angle+.36*sin(8*t))
            extra=lift+folds+(13*max(0,c)**.72 if f and side<0 else 0)
            if f:extra-=15*np.clip((z-907)/56,0,1)
            return np.array([(r+extra)*s,(dep+extra)*c*(1+.27*s*s)-9,z])
        start=len(self.p)
        if not f:
            for side in (-1,1):
                mark=len(self.p)
                vest=[[panel(a,t,side,1) for a in np.linspace(0,.48,12)]
                      for t in np.linspace(0,1,9)]
                for j,row in enumerate(vest):
                    for k,p in enumerate(row):
                        p[0]*=.93
                        p[0]-=side*34
                        p[1]+=2
                        p[2]+=max(0,1-j/8)*(50+23*abs(1-k/5.))
                self.patch(FLAX,vest,side>0)
                self.piping(TAN,vest,2)
                self.split_panels.append((side,slice(mark,len(self.p))))
        for side in (-1,1):
            mark=len(self.p)
            def fabric(col,low,high,n):
                rows=[[panel(a,t,side) for a in np.linspace(0,pi,77)]
                      for t in np.linspace(low,high,n)]
                self.patch(col,rows,side>0)
                return rows
            if f:
                # This is a woven section of the same panels, with the
                # identical seam on each side of the colour change.
                band=fabric(PINE,0,.104,10)
                cloth=fabric(INK,.104,1,37)
                self.piping(TAN,band,3.3)
                self.piping(THREAD,band,1.55,'top')
                self.piping(TAN,band,3.4,'left')
                self.piping(TAN,cloth,3.4,'left')
                self.cord(THREAD,[panel(.028,t,side,1.5) for t in np.linspace(0,1,62)],1.35)
                # Irregular sprigs grow from the gold line. Never scatter
                # flowers over the body of the skirt or up the sleeves.
                for a in (.42,.58,1.43,1.58,2.22,2.81):
                    h=.044+.038*(1+sin(9*a))*.5
                    def vine(u,v):
                        return panel(a+u+.025*sin(v*4),.103+h*v,side,3)
                    self.cord(THREAD,[vine(0,v) for v in np.linspace(0,1,9)],1.32)
                    for u,v in ((-.046,.35),(.042,.63)):
                        self.cord(THREAD,[vine(0,v-.18),vine(u*.77,v),vine(u,v+.09)],2.34)
                    self.blossom(vine(0,1),9)
                if side<0:
                    self.knot(lambda x,z:panel(.162+x/270,.136+z/542,side,4),18)
            else:
                cloth=fabric(INK,0,1,15)
                self.piping(TAN,cloth,2.65)
                self.piping(TAN,cloth,2.3,'left')
                # Triangular inset follows the diagonal front cut, leaving
                # the back and the sleeves in uninterrupted indigo.
                if side<0:
                    rows=[]
                    for t in np.linspace(0,1,12):
                        rows.append([panel(a,.038+.57*t,side,3.1)
                                     for a in np.linspace(.036,.69-.62*t,19)])
                    self.patch(RIBBON,rows,False)
                    self.piping(THREAD,rows,1.14,'right')
                    for v in np.linspace(.03,.92,11):
                        self.cord(THREAD,[panel(.69-.62*v+i,.038+.57*v+i,side,4)
                                          for i in (-.022,.022)],1.14)
                else:
                    self.knot(lambda x,z:panel(.36+x/180,.24+z/199,side,4),16)
                self.split_panels.append((side,slice(mark,len(self.p))))
        # Both layers of the long wrap overlap across the centre line.
        # Bind them by position, including the scarf ends above them, so
        # the underlap never follows the opposite leg through the front.
        stop=len(self.p)
        self.sash()
        self.drape_panel=slice(start,len(self.p) if f else stop)

    def sash(self):
        # Separate curved turns of the sash cross below the knot. Free ends
        # are weighted to one thigh, the knot itself to the belt.
        f=self.female
        for i in range(3):
            rows=[]
            for t in np.linspace(0,1,9):
                row=[]
                for a in np.linspace(-pi,pi,77):
                    z=941+i*27+39*t+(6 if f else 13)*sin(a-.24)*cos(i*1.25)
                    radius=146-.33*(z-954)+3*sin(pi*t)+2*i-3*f
                    # Cinch the final turn at the natural waist. Allow
                    # for the raised placket underneath at centre front.
                    tight=np.clip((z-977)/54,0,1)
                    radius-=(12-3*f)*tight
                    y=-8+(radius*.83+5)*cos(a)+5*tight*max(0,cos(a))**10
                    row.append([radius*sin(a),y,z])
                rows.append(row)
            self.patch((RIBBON,PINE,RIBBON)[i] if f else (FLAX,RIBBON,FLAX)[i],rows,True,True)
            self.piping(TAN,rows,2.45)
            self.piping(TAN,rows,2.45,'top')
            if i==2:
                facing=[[(x*(1-u),y*(1-u),z+2*sin(5*pi*u)-18*u) for x,y,z in rows[-1]]
                        for u in (0,.04,.095,.16,.22)]
                self.patch(RIBBON if f else FLAX,facing,True,True)
        start=len(self.p)
        for i in (0,1):
            length=([250,194] if f else [190,141])[i]
            def end(u,t):
                x=73+(45-71*i)*t+13*sin(t*pi)
                z=986-length*t+u*(3 if f else 15)
                y=124+(1-i)*(-19*t)+25*i*t+17*sin(t*pi)
                return np.array([x+26*u,y-12*u+3*cos(3*u+5*t),z])
            rows=[[end(u,t) for u in np.linspace(-1,1,12)] for t in np.linspace(0,1,24)]
            self.patch(FLAX if i==0 else RIBBON,rows,False)
            for edge in ('left','top','right'): self.piping(TAN,rows,2,edge)
            if f:
                for u in np.linspace(-.9,.9,9):
                    self.cord(FLAX,[end(u,1),end(u,1)+[2,2,-16-4*cos(6*u)]],2.05)
                for t in np.linspace(.23,.88,6):
                    self.cord(THREAD,[end(u,t+v)+[0,2,0] for u,v in
                                     ((0,-.056),(.44,0),(0,.056),(-.44,0),(0,-.056))],1.4)
            elif i:
                self.cord(THREAD,[end(.13*sin(t*17),t)+[0,3,0] for t in np.linspace(.19,.91,26)],1.36)
                for t in (.33,.52,.73):self.blossom(end(.22*sin(t*14),t)+[0,4,0],10)
        if not f:self.hangers.append((1,slice(start,len(self.p))))
        if f:
            for side in (-1,1):
                rows=[]
                for a in np.linspace(0,2*pi,31):
                    t=(1-cos(a))*.5
                    rows.append([[74+side*(54*t+4*u),134+9*sin(a)-side*22*t+4*cos(4*u),
                                  985+t*(14+17*u)+7*u] for u in np.linspace(-1,1,13)])
                self.patch(FLAX,rows,side>0)
                for edge in ('left','right'):self.piping(RIBBON,rows,3.7,edge)
        self.dot(RIBBON,(70,128,989),24,1.07)
        for u in (-.61,.61):
            self.cord(TAN,[(70+u*16+7*sin(a),127+24*cos(a),989+24*sin(a))
                      for a in np.linspace(-pi,pi,22)],1.95)


    def waist(self):
        self.wrap_skirt=True
        f=self.female
        if self.style==8:
            self.outing_wrap()
            return
        def panel(a,t,side,extra=0):
            gap=(.065 if not f else -.07)+(.22 if not f else .44)*(1-t)**2
            theta=side*(a+(1-a/pi)*gap)
            h=(1-a/pi)**7*(1-t)**4
            z=704+276*t+(49 if f else 21)*h
            z+=4*cos(7*a)*((1-t)**.5)
            r=np.interp(z,[390,675,825,885,945,980],[231,185,173,166,146,130])
            dep=np.interp(z,[390,675,820,885,945,980],[158,112,113,119,113,102])
            crease=5*(1-t)*cos(13*theta+.8*t)
            ripple=crease+extra
            u=sin(theta)
            c=cos(theta)
            flatten=max(0,1-abs(u)**3)**.4
            y=(dep+ripple)*(t*c+(1-t)*np.sign(c)*flatten)-9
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
            cloth=strip(INK,0,pi,0,1,0,count,16)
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
        self.ring(HIDE,[(960,141,105,123),(967,139,105,124),(986,131,100,113),
                         (1015,118,93,99),(1028,113,91,93),(1028,99,80,84)],n=44)
        self.buckle(0,109,995,49 if f else 55,32)
        self.bag(-106,898,40 if f else 45,96)

    def finish_boot(self,side,x,boot):
        f=self.female
        if self.style==7:
            # Turned wool gaiter and two crossed rawhide bindings. They
            # sit on the same tapered calf section even after fitting.
            def wrap(z,r,a):
                return (x+side*r*sin(a),-11+r*cos(a),
                        z+7*sin(a-.4)*max(0,(z-154)/200))
            rows=[[wrap(z,r,a) for a in np.linspace(0,2*pi,33)] for z,r in
                  ((187,47),(191,57),(212,58),(251,61),(318,66),(349,67),(355,61))]
            self.patch(BRICK,rows,side>0,True)
            self.ring(OAT,[(333,64,53,75),(338,70,59,81),(358,72,61,83),(368,66,55,77),
                           (367,44,34,56)],x,32,2)
            for sign in (-1,1):
                path=[]
                for t in np.linspace(0,1,44):
                    a=sign*(t*4.5-2.25)
                    path.append(wrap(198+139*t,59+11*t,a))
                self.cord(TAN,path,5.5)
            self.ring(HIDE,[(101,46,41,65),(117,48,41,65),(138,43,37,59),
                    (159,50,39,61),(170,48,38,58),(191,53,41,63)],x,24,2)
            for height in (115,174):
                self.ring(CHESTNUT,[(height,49,42,64),(height+9,51,43,65)],x,24,1)
        else:
            self.ring(CHESTNUT,[(boot-15,46,41,62),(boot-6,49,42,64),(boot,47,41,62),
                                (boot+1,41,33,54)],x,24)
            height=87 if f else 122
            self.ring(HIDE,[(height-9,50,66 if f else 44,68),(height+10,50,65 if f else 44,68)],x)
            self.knot(lambda a,b:(x+a,87-b*.9 if f else 48,height+b),16,GOLD)
