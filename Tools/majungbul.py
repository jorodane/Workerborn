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
        reach=1266 if f else 1273
        for t in np.linspace(.1,1,10):
            z=1344+(reach-1344)*t
            y=-169-(20 if f else -6)*t-4*sin(pi*t)
            width=55+(7 if f else 9)*sin(pi*t*.79)
            profile.append((width,y,z,y+9+45*(1-t)**2,z-4*(1-t)))
        def at(i,a):
            w,y,z,b,h=profile[i]
            u,c=sin(a),cos(a)
            v=(1+c)*.5
            bend=np.interp(i,[0,4,10,14,17,22,29],[0,3,31,64,89,114,134 if f else 128])
            fall=max(0,(i-17)/12)
            fold=min(1,i/8)*min(1,(29-i)/8)
            ripple=fold*(4.5*cos(a*7-i*.27)+2.6*cos(a*5+i*.26))
            crest=fold*10*max(0,c)**3*sin(3.7*a+.12*i)
            round_end=29*(1-abs(c)) if f else 18*max(0,abs(u)-.54)/.46
            return np.array([(w+ripple)*u-bend+6*fall*sin(pi*fall),
                b+(y-b)*v+ripple+crest+fall*(25+13*u)+(1-f)*14*sin(pi*fall)
                -6*max(0,c)**2*max(0,1-i/7),
                h+(z-h)*v+fold*3*sin(6*a+.35*i)+round_end*fall**3
                +(8+6*f)*u*max(0,1-i/7)+fall*8*u
                +max(0,1-i/7)*max(0,c)*(13*c-6)])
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
        def embroider(x,z,front=False):
            # The end doubles back above the shoulder. The gold thread
            # passes through both faces of the wool, visible from the path.
            heights=[p[4 if front else 2] for p in profile[:16:-1]]
            i=np.interp(reach+(81 if front else 39)+z,heights,np.arange(29,16,-1))
            a=np.arcsin((x-7)/60.)
            if front:a=pi-a
            j=min(28,int(i))
            return at(j,a)*(1-i+j)+at(j+1,a)*(i-j)+[0,2 if front else -1,0]
        self.knot(lambda x,z:embroider(x,z,True),19,GOLD)
        self.knot(embroider,22,GOLD)
        self.cord(GOLD,[embroider(x,z) for x,z in ((14,1),(22,9),(24,22))],1.5)
        self.blossom(embroider(24,24),9,GOLD)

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
        # Feed the top loop through the lantern eye rather than
        # suspending the bent wire above the roof.
        self.cord(GOLD,[(x+10*sin(a),y+5,z+25+10*cos(a)) for a in np.linspace(0,2*pi,21)],2.6)
        self.ring(LINING,[(z-18,14,y+13,-y+3),(z+15,14,y+13,-y+3)],x,16)
        for level,profile in [(-17,[(-6,14),(-5,19),(0,20),(3,14)]),
                              (15,[(-4,12),(-3,14),(-1,19),(2,20),(4,16),(11,10),(12,3)])]:
            self.ring(GOLD,[(z+level+dz,r,y+6+r*.59,-y-6+r*.59) for dz,r in profile],x,16)
        self.cord(THREAD,[(x+u,y+14,z+v) for u,v in
                          [(0,-10),(-5,-6),(-5,-2),(1,9),(1,4),(5,-2),(5,-7),(0,-10)]],2.4)
        self.dot(PAPER,(x,y+15,z-6),3)
        for i in range(start,len(self.p)):
            u,v,w=self.p[i]
            self.p[i]=(x+1.38*(u-x),v+2,z+1.36*(w-z))

    def cape(self):
        self.wraparound=True
        # Each half is a continuous sweep from the button stand to the
        # centre-back pleat. The front opens over a stride, the back trails.
        f=self.female
        shift=49 if f else 0
        hem=544 if f else 501
        levels=[490,690,830,980,1100,1170,1240,1280,1315]
        # Release the folds below the wrist. Give the train depth at
        # the hem so it still swings out in a profile view.
        span=([359,318,296,262,245,218,190,155,74] if f else
              [334,315,299,265,245,218,190,155,74])
        front=[188,172,161,151,130,137,108,73,51]
        rear=[232,204,186,166,149,138,127,104,85]
        def sweep(side,u,t):
            z=hem+t*(1308-hem)
            w,fore,behind=(np.interp(z,levels,m) for m in (span,front,rear))
            # Shift the opening towards the shoulder on the crossed cut.
            # The crossing starts directly underneath the pin. Ease the
            # parted fronts around a bent knee, then let the tips hang.
            drop=1-t
            inner=11+(50 if f else 57)*drop**1.23
            if f:
                inner+=122*drop**1.87+15*sin(pi*drop)**3
            # Turn each front corner in a smooth arc. The facing, braid
            # and embroidery all use the same curve as the outer cloth.
            inner+=(8 if f else 24)*max(0,1-t*8)**3
            theta=pi*u+(1-u)**2*np.arcsin((inner+shift*side*t**2.5)/w)
            c=cos(theta)
            s=sin(theta)
            # Radiating flutes fall from the shoulder. Keep the seam
            # phase continuous down the back and soften it over the hips.
            fold=theta+.032*sin(4*theta+side*.43)*(1-t)
            r=(8+10*(1-t))*sin(10*fold+.55+t*1.23)+4*cos(20*fold+.9*t)
            r+=4*sin(23*theta+1.6*t)
            r*=min(1,u*16)
            r*=1-.66*s**8
            if c<0:
                # Let the long folds flatten where they slide across the
                # back of a knee. Preserve the centre-back box pleat.
                r*=1-.53*abs(c)**4*(1-t)
            r+=5.5*sin(13*theta+sin(3*t))*min(1,u*10)*(.88-.64*t)
            # Run a single oval through both flanks. A little extra cloth
            # falls over the fingers, locally, in the relaxed pose.
            x=(w+r)*s+13*s**5*np.exp(-((z-766)/146)**2)
            y=((fore if c>=0 else behind)+r)*c
            y+=(14+24*np.exp(-((z-812)/137)**2))*np.exp(-((theta-1.04)/.386)**2)*(1-t**4)
            pleat=abs(x)/max(w,1)
            if c<0:y-=12*np.exp(-((pleat-.116)/.047)**2)-9*np.exp(-(pleat/.049)**2)
            end=(1-t)**4
            z+=end*((118 if f else 59)*(1-u)**12+9*sin(5*theta+.6)+14*s-17*(1-c)/2)
            return np.array([side*x,y,z])
        for d in (-1,1):
            start=len(self.p)
            rows=[[sweep(d,u,t) for u in np.linspace(0,1,65)] for t in np.linspace(0,1,38)]
            # Uncut from the front edge to the centre back. The arm
            # carries this entire panel, including its braid and lining.
            self.patch(RUST,rows,d>0)
            if f:
                facing=[rows[0]]
                for ring in rows[1:10]:
                    facing.append([[.982*x,.97*y,z] for x,y,z in ring])
                facing.append([[.996*x,.994*y,z] for x,y,z in rows[10]])
                self.patch(OAT,facing,d<0)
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
            else:self.cord(BRICK,border(2),5.6,7)
            for q in (0,1):
                self.cord(TAN,border(9+q*11 if f else 22+q*11),3.15)
            for back in (False,True):
                def motif(x,z):
                    u=1-(99+x)/954 if back else (.148 if f else .105)+x/863
                    return edge_point(u,((66 if f else 74)+z)/(1308-hem),4)
                self.knot(motif,36,TAN)
                if d==1 and back:
                    self.blossom(motif(18,40),10)
                    self.cord(THREAD,[motif(18,33),motif(15,16),motif(18,6)],1.8)
            if f:
                # Set the leather keeper on the fold below the elbow.
                def keeper(u,t):
                    return edge_point(.32+.108*u,.59+.039*t,5-2*t*t)
                strap=[[keeper(u,t) for u in np.linspace(0,1,14)] for t in (-.52,0,.52)]
                self.patch(HIDE,strap,d>0)
                for edge in ('top','bottom','left','right'):
                    self.piping(CHESTNUT,strap,2,edge)
                for u in (.14,.86):self.dot(BRASS,keeper(u,0),4)
            self.front_panels.append((d,slice(start,len(self.p))))
        # The leather bridges are sewn to the centre back. They must
        # receive exactly the same stride weights as the cloth beneath.
        start=len(self.p)
        for t in (.437,.698):
            def tab(x,t):
                return sweep(1 if x>=0 else -1,1-abs(x),t)+[0,-4,0]
            rows=[[tab(a,v) for a in np.linspace(-.05,.05,21)] for v in (t-.013,t+.013)]
            self.patch(HIDE,rows,True)
            self.piping(CHESTNUT,rows,1.3)
            for sign in (-1,1):self.dot(BRASS,tab(.035*sign,t)+[0,-2,0],4)
        self.front_panels.append((0,slice(start,len(self.p))))
        # One wool facing from the lining at the throat across the shoulder
        # to the outer lip. The gathers converge on the fastening.
        start=len(self.faces)
        def mantle(a,t):
            s,c=sin(a),cos(a)
            w=np.interp(t,[0,.14,.28,.39,.57,.76,1],[69,74,90,151,197,216,230])
            r=np.interp(t,[0,.14,.3,.52,.71,.86,1],[74,87,115,149,165,175,182])
            z=1346-198*t+53*s*s*sin(pi*t*.84)
            gather=np.exp(-((a-.25*f)/.37)**2)
            if f:
                # Vary both the radius and the height along each radial
                # fold. This produces one rolled shawl with a diagonal pull.
                phase=2*pi*(2.72*t+.23*sin(a-.16))
                fullness=np.sin(pi*t)**.76*(1-.74*gather)
                wave=(3+12*cos(phase))*fullness
                w+=wave+9*sin(pi*t)
                r+=1.27*wave+5*sin(pi*t)
                z-=8*sin(phase)*fullness+14*sin(a+.44)*sin(pi*t)
                # The loose end on the left hangs below the pinned side.
                z+=t**1.8*(37*s-53*max(0,-s)**2)*max(0,c+.35)
                z+=t*(4+16*cos(a)+45*gather)
                z-=17*max(0,c)**4*(1-t)**3
            else:
                z+=(55*t**2-16*(1-t)**4)*gather-9*t*t*abs(s)
                r+=4*sin(4*pi*t)*gather
            ripple=(3.2*sin(a*9+3*t)+2.2*sin(17*a-t))*(.18+t)
            return np.array([(w+ripple)*s, -17+(r+ripple)*c*(1+.27*s*s),z])

        for d in (-1,1):
            rows=[]
            for t in np.linspace(0,1,37):
                gap=0 if f else .058+.52*(1-t)**5+.034*t**2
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
            self.cord(fabric,rows[-1],7 if f else 9,8)
            if not f:
                self.piping(OAT,rows,7,'left')
        self.lantern(shift,1236 if f else 1223,self.front_depth(start))

    def outing_collar(self, lapels):
        """Continue both gold lapel edges around a turned, embroidered back."""
        surface=np.array(self.neckline('jacket'))
        # The lapel tips are the ends of this fold. Ease the first few
        # columns into the shoulder, then follow the actual back triangles.
        n=31
        rows=np.concatenate((surface[:,-n-1:-1],surface[:,:n+1]),axis=1)
        for side,edge in lapels.items():
            for j,row in enumerate(rows):
                t=np.clip((j-1)/16,0,1)*(len(edge)-1)
                k=min(int(t),len(edge)-2)
                tip=edge[k]+(edge[k+1]-edge[k])*(t-k)
                for q in range(10):
                    r=q if side>0 else -1-q
                    f=q/10
                    row[r]=tip*(1-f)+row[r]*f
                # The folded return must not collapse at the lapel tip.
                if j==0 or j==len(rows)-1:
                    row[0 if side>0 else -1,1]-=3
        self.patch(INK,rows,True)
        self.cord(THREAD,rows[1],2.35)
        self.cord(FLAX,rows[3],1.23)
        self.cord(THREAD,rows[-2],1.6)

        def stitch(x,z):
            # Embed the three-loop emblem and two sprigs in the new yoke.
            u,v=n-x/6.15,8.1+z/5.5
            i,j=int(u),int(v)
            a,b=u-i,v-j
            p=rows[j,i]*(1-max(a,b))+rows[j+1,i+1]*min(a,b)
            p+=rows[j,i+1]*max(a-b,0)+rows[j+1,i]*max(b-a,0)
            return p+[.013*x,-1.1,.7]
        self.knot(stitch,17)
        for side in (-1,1):
            def stem(t,lift=0):
                return stitch(side*(20+48*t),-4+10*t+lift)
            self.cord(THREAD,[stem(t) for t in np.linspace(0,1,17)],1.3)
            for i in range(5):
                t=.12+i*.16
                self.cord(THREAD,[stem(t+u*.17,(-1)**i*u*8) for u in (0,.4,.76,1)],1.85)
            self.dot(THREAD,stem(1),2.6)

    def winter_collar(self):
        """Turn the quilted neckline into a shaped stand, its facing and
        the two lips of the fastening. The stand starts on the body seam."""
        f=self.female
        seam=np.roll(self.neck_edge[:-1],-6*f,axis=0)
        root=np.vstack((seam,seam[:1]))
        collar=[root]
        for t in np.linspace(0,1,17)[1:]:
            row=[]
            for j,a in enumerate(np.linspace(-pi,pi,81)):
                # Stand the interfaced cloth on the neckline. The rear
                # seam rises to the nape, the front clears the jaw, and
                # the two biased ends close on the placket.
                v=a+f*(.47-.15*t)
                c,s=cos(v),sin(v)
                chin=max(0,cos(a))
                top=1351-11*c-18*chin**4-6*np.exp(-(a/.25)**2)
                top+=1.6*sin(3*v+.4)-4*f*s
                q=np.array([(55-5*f)*s,-26+(57-5*f+6*chin**4)*c,top])
                # One shallow bias crease fades out before reaching the
                # opening. Only the very top of the facing turns over.
                bias=t-.42-.22*sin(2*a+.4)
                ease=sin(pi*t)*(.65+1.12*sin(3*v+2*t)
                                -1.48*s*s*np.exp(-(bias/.15)**2))
                p=root[j]*(1-t)+q*t+np.array([s,c,0])*ease
                row.append(p)
            collar.append(np.array(row))
        self.patch(TEAL,collar,True,True)
        # The sheepskin folds over the edge and continues inside the neck.
        rim=collar[-1]
        normal=rim-[0,-26,0]
        normal[:,2]=0
        normal/=np.linalg.norm(normal,axis=1,keepdims=True)
        facing=[rim]
        for width,lift in [(.35,1.8),(-1,3.3),(-3.5,3.95),(-5.6,3.1),(-6.8,.9),(-7,-5)]:
            facing.append(rim+normal*width+[0,0,lift])
        facing.append(.86*root+[0,-4,1300*.14-2])
        self.patch(OAT,facing,True,True)
        self.cord(BRICK,collar[-2],1.55)
        self.cord(TEAL,collar[1],1.04,5)
        self.cord(TEAL,[row[0] for row in collar],1.16,5)
        for side in (-1,1):
            # Short darts take up spare width at the nape.
            dart=[]
            for i,r in enumerate(collar[:11]):
                k=27-.18*i
                j=40+side*int(k)
                dart.append(r[j]+(r[j+side]-r[j])*(k-int(k)))
            self.cord(TEAL,dart,.89,5)

        surface=self.front_depth()
        def center(z):
            amount=np.clip((z-1019)/201,0,1)
            x=(41 if f else 0)*amount**2*(3-2*amount)
            return x+(root[40,0]-x)*np.clip((z-1217)/(root[40,2]-1217),0,1)**1.8
        # One continuous strip. Follow both edges from the hem over the
        # shaped neck, then turn the top corners back under the fleece.
        stand=[]
        for z in (965,992,1014,1026,1041,1055,1077,1100,1121,1142,1160,1168,
                  1175,1183,1197,1215,1235,1246,1254,1262,1268,1271,1273,1275,1277,1278,*range(1279,int(root[40,2]))):
            half=5.65+1.51*np.clip((z-1200)/70,0,1)
            row=[]
            for t in (-1,-.82,-.19,0,.19,.82,1):
                x=center(z)+t*half
                row.append((x,surface(x,z)+1.5+1.55*(1-t*t)-.72*np.exp(-(t/.14)**2),z))
            stand.append(np.array(row))
        for i,line in enumerate(collar+facing[1:5]):
            v=min(1,i/16)
            axis=line[41]-line[39]
            axis/=np.linalg.norm(axis)
            out=np.array([-axis[1],axis[0],0])
            out/=np.linalg.norm(out)
            half=7.2+1.5*v+4.8*v**5
            stand.append(np.array([line[40]+axis*t*half+out*(1.6+1.42*(1-t*t))
                                   for t in (-1,-.82,-.19,0,.19,.82,1)]))
        # Follow the neck seam. At the inside of this turn the
        # yoke projects farther than the neck itself, especially on the
        # centre-front cut. Trace the outside of both, across the width.
        for row in stand[:-5]:
            for j,pt in enumerate(row):
                if pt[2]>1265:
                    pt[1]=max(pt[1],surface(pt[0],pt[2])+2.45+1.2*sin(pi*j/6))
        # Sink the end under the turned edge with one common anchor.
        stand[-1][3]=facing[4][40]
        self.patch(BRICK,stand,True)
        for j in (0,-1):
            self.cord(CHESTNUT,[row[j] for row in stand],1.35)
        self.cord(BRICK,[row[3] for row in stand[:-1]],.92,5)

        # The leather loop is pressed flat at the rivet, bows over the
        # folded placket and wraps around the stem of the brass horn.
        surface=self.front_depth()
        for z in ([1138,1200,1256] if f else [1109,1181,1253]):
            def at(offset,h=0):
                x=center(z)+offset
                return np.array([x,surface(x,z+h)+4.+2.6*np.exp(-(offset/17)**2),z+h])
            for d in (-1,1):
                base=[[at(d*(25+u*8),t*(9-3*u*u))-[0,2+u*u,0]
                       for u in (-1,-.7,0,.7,1)] for t in (-1,-.6,0,.6,1)]
                self.patch(CHESTNUT,base,d>0)
                self.cord(CHESTNUT,base[0],1.5)
                self.cord(CHESTNUT,base[-1],1.5)
            self.cord(CHESTNUT,[at(a,h) for a,h in
                [(-26,2),(-19,4),(-7,4),(2,4),(8,4),(20,5),(27,3),(27,-3),
                 (20,-5),(8,-4),(2,-4),(-7,-4),(-19,-4),(-26,-2)]],3.15,8)
            self.dot(BRASS,at(-26),6.1)
            grip=at(21)
            for j in (-1,1):
                self.cord(GOLD,[grip+[u,4,h*j] for u,h in
                          ((0,0),(3,9),(1,15),(-5,17))],4.35)
            self.dot(BRASS,grip+[0,4,0],6.7)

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
            self.winter_collar()
        else:
            # The lapels follow the turned edges of the jacket. The men's
            # ochre waistcoat ends in a V under the ivory shirt bib.
            def vest(z):
                return np.interp(z,[965,1025,1142,1215,1277,1294],
                                 [.08,.052,.038,.035,.24,.38] if f else [.45,.371,.274,.248,.45,.57])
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
            lapels={}
            for side in (-1,1):
                if f:
                    # Princess seam into the armhole and a rounded leaf collar.
                    self.cord(THREAD,[self.chestpoint(z,side*a,4) for z,a in
                              ((1015,.69),(1055,.66),(1100,.59),(1142,.59),(1175,.68),
                               (1215,.77),(1254,.96),(1277,1.15))],1.45)
                    rows=[]
                    for t in np.linspace(0,1,12):
                        row=[]
                        for a in np.linspace(.055+.50*t**1.65,pi,49):
                            # Ease the lower edge into two rounded leaves flanking
                            # the first button. Raise the back against the nape.
                            fall=(56+25*sin(2.35*a)-19*np.exp(-a*a/.019))*max(0,1-(a/1.55)**2)
                            z=1301+12*t-(1-t)*fall
                            p=self.chestpoint(z,side*a,10+3.8*sin(t*pi))
                            p[2]+=18*t*t+4*(1-t)*sin(a)**4
                            row.append(p)
                        rows.append(row)
                    lapels[side]=np.array([row[16] for row in rows])
                    self.patch(INK,rows,side>0)
                    self.piping(THREAD,rows,2.8)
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
                    for i in range(7):
                        u=2.1+1.17*i
                        v=3+.11*u
                        dv=1.9 if i%2==0 else -1.98
                        stem=[stitch(u+t*(.84+.85*sin(t*pi)),v+dv*t) for t in np.linspace(0,1,7)]
                        self.cord(THREAD,stem,1.75)
                        self.dot(THREAD,stem[3],2.7)
                else:
                    rows=[]
                    for z,b in [(1067,.02),(1142,.171),(1175,.305),(1215,.502),
                                (1232,.625),(1242,.245),(1258,.555),(1277,.421),(1293,.31),(1299,.28),(1302,.22)]:
                        rows.append([self.chestpoint(z,side*(vest(z)+t*b),7.3+2.6*sin(pi*t))
                                     for t in np.linspace(0,1,11)])
                    lapels[side]=np.array([row[-1] for row in rows[7:]])
                    self.patch(INK,rows,side>0)
                    self.piping(THREAD,rows,2.3,'right')
                    self.piping(BRASS,rows,1.95,'left')
                    self.cord(FLAX,[row[-3] for row in rows],1.28)
                    # Stop the running stitch at the foot of the lapel.
                    # Both ends pass back into its curved outside border.
                    path=np.array([row[-1] for row in rows[:3]])
                    for z in range(1074,1150,12):
                        seam=[]
                        for dz,b in ((0,-.6),(2,1.4),(5,1.4),(7,-.6)):
                            x,y=[np.interp(z+dz,path[:,2],v) for v in path.T[:2]]
                            seam.append((x-4*side,y+2+b,z+dz))
                        self.cord(FLAX,seam,1.24)
            self.outing_collar(lapels)
            facing=self.front_depth()
            for z in ([1054,1100,1145,1186,1222] if f else [1051,1101,1150]):
                self.button(facing,0,z,8.2 if f else 9.6)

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
                        extra=(4+13*k+13*wrist if full else 1.6)-2.1*f
                        fold=(1+2*edge+(2.6 if full else 1.25)*wrist)*grain
                        fold+=4.8*edge*sin(x*.26+2.6*cos(a)+.55*d)
                        length=x+elbow*(8*cos(a)+3*sin(2*a))+wrist*3.4*sin(3*a+d*.5)
                        if full:
                            fold+=3*max(0,1-abs(x-184)/75)*grain
                            fold+=1.6*wrist*sin(8*a+.034*x)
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
                self.shoulder_panels.append(np.arange(len(self.p),len(self.p)+5*41))
                self.patch(fabric,rows,d<0,True)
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
                self.cord(CHESTNUT,[row[20] for row in gauntlet[5:16]],2)
                for band in (gauntlet[6],gauntlet[13]):self.cord(CHESTNUT,band,2.4)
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
                if d==1 and not f:self.knot(p,16,GOLD)
                else:
                    self.cord(GOLD,[p(-8+5*sin(.084*z),z) for z in np.linspace(-40,39,22)],1.16)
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
            heights=[.023,.072,.144,.174,.12,.079,.162,.128,.101]
            flowers=[(.62,.47),(.755,1.04),(.89,.54),(1.18,.66),(2.51,1.)]
        elif f:
            cuts=[0,.44,.79,1.05,1.35,1.59,1.9,2.17,2.5,2.84,pi]
            cloth=[INK,INK,OAT,RIBBON,MOSS,JET,INK,RIBBON,JET,MOSS]
            heights=[.055,.062,.087,.146,.169,.116,.072,.098,.137,.119,.101]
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
        pitch=18 if f else 15
        def edge(u):
            return np.interp(u,cuts,heights)
        def point(u,v,relief=0):
            return panel(u,v,side,relief)
        def stitch(p,q):
            self.cord(THREAD,[p,q],2.1,5)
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
        self.cord(TAN,binding,5.2 if f else 3.75,7)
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
                self.dot(THREAD,point(a+.034*sin(angle),base+h+(.014 if f else .034)*cos(angle),3.7),5.7)
            self.dot(PAPER,point(a,base+h,4),3.8)
        if f and side<0:
            self.knot(lambda x,z:point(.172+x/241,.146+z/549,4),22)
        if not f and side>0:
            self.knot(lambda x,z:point(2.74+x/149,.25+z/165,3),17)

    def outing_wrap(self):
        f=self.female
        def panel(a,t,side,lift=0):
            if f:
                # A continuous turn from the diagonal fold to the rounded
                # leading corner. The underskirt runs underneath it.
                gap=-.55+.716*(1-t)**4.35 if side<0 else -.73
                base=385+(53 if side<0 else 0)*max(0,1-a/1.52)**2
            else:
                gap=.028+.296*(1-t)**1.28
                # Pointed split fronts with a cutaway over the pockets.
                base=752+104*sin(a)**1.52+20*(a/pi)**6
            angle=side*(a+(1-a/pi)*gap)
            s,c=sin(angle),cos(angle)
            hang=1-t
            z=base+(969-base)*t
            r=np.interp(z,[383,620,738,798,846,894,933,969],[262,215,185,175,166,157,145,129])
            fore=np.interp(z,[383,620,740,786,840,902,969],[133,115,102,100,96,95,93])
            rear=np.interp(z,[383,620,740,786,840,902,969],[169,135,120,116,122,124,113])
            # Fullness falls from the hip and gathers beside the knot. Keep
            # the middle of the wrap quiet, even where both layers overlap.
            crease=angle+.032*sin(z*.012+angle*3)+.07*t*sin(4*angle)
            folds=(.64*sin(10*crease)+.48*cos(15*crease+.46)
                    -.9*np.exp(-((abs(crease)-.79)/.105)**2))
            pleat=(5+16*hang**1.35 if f else 2.2+4*hang)*folds
            pleat*=.27+.73*min(1,abs(s)*1.9)
            if f:
                pleat+=14*max(0,c)**1.3*(1 if side<0 else -.28)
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
                        z=806+65*abs(v-.48)+(163-65*abs(v-.48))*t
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
            z=982+(t-.5)*(101-41*pinch)+(9 if f else 18)*sin(a-.25)
            z+=4*sin(3*a+1.5*t)+2*sin(4*a)*t
            if not f:z+=12*sin(a-.55)*cos(t*pi)**2
            radius=np.interp(z,[920,954,990,1014,1038],[158,145,130,118,111])
            depth=np.interp(z,[920,954,990,1014,1038],[106,104,97,94,92])
            rear=np.interp(z,[920,954,990,1014,1038],[134,127,114,98,85])
            relief=offset+(4 if f else 6)*sin(3*pi*t)**2+1.5*cos(7*a-2*t)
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
        for idx in (3,7,11,16):self.cord(TAN,rows[idx],2.35)
        # Both tails run out of the compressed section. Their cross-sections
        # follow the front of the garment; only the tips clear the cloth.
        start=len(self.p)
        for i in (0,1):
            length=([311,243] if f else [252,191])[i]
            def end(u,t):
                width=13+(21 if f else 25)*min(1,3*t)
                x=68+(50-60*i)*t+6*sin(1.55*pi*t)+width*u
                z=984-length*t+u*t*(5 if f else 14)
                a=np.arcsin(x/np.interp(z,[710,850,946,985],[187,169,155,143]))
                y=(100+3*i+4*sin(4*t))*cos(a)*(1+.32*sin(a)**2)
                y+=9*i+9+3*sin(4*u+3*t)+9*t**2
                if f:y+=17*(1-t)+5*t**2
                return np.array([x,y,z])
            rows=[[end(u,t) for u in np.linspace(-1,1,11)] for t in np.linspace(0,1,19)]
            self.patch(RIBBON if i else FLAX,rows,False)
            for edge in ('left','top','right'):self.piping(TAN,rows,2,edge)
            if f:
                for u in np.linspace(-.9,.9,9):
                    self.cord(FLAX,[end(u,1),end(u,1)+[1,1,-23-3*cos(6*u)]],2.25)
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
                        # The loops turn back towards the hip. Pinch both
                        # into the binding instead of spreading the knot.
                        x=68+side*(4+59*t+11*u*t)
                        y=113-30*side*t-20*t*t+16*sin(a)+4*cos(4*u)
                        y+=6*t*(1-u*u)
                        row.append([x,y,985+t*(8*side+32*u)+9*u])
                    rows.append(row)
                self.patch(FLAX,rows,side>0)
                for i in (2,10):self.cord(RIBBON,[row[i] for row in rows],2.8)
                for edge in ('left','right'):self.piping(RIBBON,rows,3.4,edge)
        knot=[]
        for v in np.linspace(-1,1,13):
            row=[]
            for a in np.linspace(-pi,pi,33):
                r=25+2*cos(2*pi*v)+2*sin(2*a+v)
                # Wrap the binding right through the band. Its inside
                # turn is buried in the sash even when viewed side-on.
                back=turn(.48+.16*v,.5,0)[1]-7
                front=(149 if f else 135)-11*v
                y=back+(front-back)*.5*(1+cos(a))
                row.append([68+21*v+7*sin(a),y,985+1.08*r*sin(a)-v*6])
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
            gap=(.053 if not f else -.104)+(.129 if not f else .379)*(1-t)**2.56
            theta=side*(a+(1-a/pi)*gap)
            h=(1-a/pi)**7*(1-t)**4
            z=682+303*t+(87 if f else 7)*h-17*t*(1-t)+11*cos(a)*(1-t)
            z-=15*(1-t)**3*(1-cos(a))
            z+=4*cos(7*a)*((1-t)**.5)
            r=np.interp(z,[390,675,825,885,945,980],[236,201,174,162,146,130])
            dep=np.interp(z,[390,675,820,885,945,980],[158,122,115,119,113,102])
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
            cloth=strip(INK,0,pi,0,1,0,count,24)
            col=BRICK
            self.piping(col,cloth,5)
            self.piping(col,cloth,4.5,'left')
            self.cord(CHESTNUT,[panel(a,.031,side,1.5) for a in np.linspace(.048,pi,56)],1.8)
            self.cord(CHESTNUT,[panel(.046,t,side,1.5) for t in np.linspace(.031,1,31)],1.8)
            def motif(x,z):
                t=(.268 if f else .216)+z/252
                return panel((.541 if f else .367)+x/177,t,side,4)
            if side==-1 or not f:self.knot(motif,22)
            else:
                self.blossom(motif(0,10),13)
                self.cord(THREAD,[motif(-7,-22),motif(0,-6),motif(0,7)],2)
                for d in (-1,1):
                    self.cord(THREAD,[motif(-3,-14),motif(9*d,-10),motif(13*d,-4)],2.6)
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
                slack=1.21*wrinkle+(5.4*ankle+5.2*knee)*(.5+.5*fold)**1.6
                slack+=ease*(2+3.3*ankle+1.5*knee)
                taper=(3 if not self.female else 8) if self.style==8 else 0
                core=max(r,48) if z>=top+14 else r
                width=core+ease*(bag*.69-taper)+slack
                front=(core+slack*.64)*1.01-taper*ease*.78+bag*.68*ease
                dx=side*(89-4*shin+width*s)
                y=front*c-9-7*shin+9*knee+6*sin(z*.012)
                h=z+(9*knee+7*ankle)*sin(a+.28*side)+1.3*wrinkle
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
                r=np.interp(t,[0,.05,.18,.41,.69,.72,.78,1],[47,56,54,51,58,64,65,64])+e
                r+=1.74*sin(7*a+5*t)+1.2*cos(5*a-11*t)
                return np.array([x+side*r*sin(a),-10+r*cos(a),
                                 182+173*t+8*t*sin(a-.4)+3*sin(a+10*t)])
            shell=[[leg(t,a) for a in np.linspace(-pi,pi,49)] for t in np.linspace(0,1,21)]
            self.patch(BRICK,shell,side>0,True)
            self.piping(CHESTNUT,shell,3.2)
            self.cord(CHESTNUT,shell[15],3.4)
            for d in (-1,1):
                strap=[[leg(.015+.716*t,d*(pi-2*pi*t)+u,4+d*1.7)
                        for u in (-.21,-.16,.16,.21)] for t in np.linspace(0,1,57)]
                self.patch(TAN,strap,side>0)
                for edge in ('left','right'):self.piping(FLAX,strap,1.3,edge)
                for row in (strap[0],strap[-1]):self.dot(CHESTNUT,row[1],5)
            # Fold the cuff back over the two ends of the straps.
            self.ring(OAT,[(330,61,50,72),(335,67,57,77),(341,71,61,81),
                           (359,71,62,83),(367,65,57,76),(369,47,38,56),
                           (346,44,34,54)],x,40,2.4)
        else:
            # Project all three loops down onto the actual convex strap.
            def ornament(dx,dz):
                v=i+1+dz/12.
                j=int(v)
                a=side*dx/46.
                return shoe(j,a,4.1)*(1-v+j)+shoe(j+1,a,4.1)*(v-j)
            self.knot(ornament,19,GOLD)
