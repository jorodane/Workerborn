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
EXTRAS = ('moss_beret','summer_hat','ember_cap','moss_cape','wayfarer_cape','ember_cape','travel_cloak')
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

    def draped_patch(self,color,rows,panels,flip=False,loop=False):
        """Unfold a strongly flared cut in narrower UV charts. All charts
        share the same geometry, skin weights and normals at their edges."""
        cloth=np.asarray(rows)
        h,w=cloth.shape[:2]
        cuts=np.linspace(0,w-1,panels+1).round().astype(int)
        edges=[]
        for a,b in zip(cuts,cuts[1:]):
            left=len(self.p)+np.arange(h)*(b-a+1)
            edges.append((left,left+b-a))
            self.patch(color,cloth[:,a:b+1],flip)
        for i in range(0 if loop else 1,len(edges)):
            self.seams.extend(zip(edges[i-1][1],edges[i][0]))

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
        if hasattr(self,'shoulder_weld'):
            ids,weld=self.shoulder_weld
            joined=np.zeros((weld.max()+1,3))
            np.add.at(joined,weld,self.normals[ids])
            self.normals[ids]=joined[weld]
        mag = np.linalg.norm(self.normals, axis=1)
        assert mag.min() > 0 and np.isfinite(mag).all()
        self.normals /= mag[:, None]
        if hasattr(self, 'quilt'):
            # The padded yoke IS the upper bodice. Split only UVs at
            # the curved seam, keeping the skin and the normals continuous.
            sewn = self.faces[self.quilt]
            # Open the grain at the button stand. The visible centre
            # back must have a single diamond rhythm across the spine.
            col=self.uv[sewn,0]*GRID-TEAL%GRID
            flat=col-.5
            flat+=np.where(flat.mean(axis=1)[:,None]<0,.844,0)
            planar=np.stack((flat+.078,(self.uv[sewn,1]-1)*GRID+TEAL//GRID),axis=-1)
            # Both UV ends of a ring now meet at the back.
            key=np.concatenate((self.p[sewn],planar),axis=-1).round(7)
            _,first,local=np.unique(key.reshape(-1,5),axis=0,return_index=True,return_inverse=True)
            shared=sewn.ravel()[first]
            self.faces[self.quilt]=local.reshape(-1,3)+len(self.p)
            self.p=np.vstack((self.p,self.p[shared]))
            self.normals=np.vstack((self.normals,self.normals[shared]))
            offset=np.array([NAVY%GRID,GRID-NAVY//GRID])
            self.uv=np.vstack((self.uv,(planar.reshape(-1,2)[first]+offset)/GRID))
            # Interior vertices of the yoke have no remaining unquilted faces.
            active, self.faces = np.unique(self.faces, return_inverse=True)
            self.faces = self.faces.reshape(-1,3)
            self.p, self.normals, self.uv = self.p[active], self.normals[active], self.uv[active]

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
        # Close the poles on a rivet or knot. Flatter end profiles leave
        # a tiny recess on brass rather than an open octagonal hole.
        n=12 if radius>=5 else 8
        start=len(self.p)
        metal=color in (GOLD,BRASS,IRON,SLATE)
        profile=[(-.96,.22),(-.62,.80),(-.18,1),(.22,1),(.71,.77),(.94,.39)] if metal else [
                 (-.97,.22),(-.56,.84),(0,1),(.56,.84),(.97,.22)]
        self.ring(color,[(z+radius*q,r*radius*width,y+r*radius,-y+r*radius)
                         for q,r in profile],x,n)
        for ring,upper in ((start,False),(len(self.p)-n-1,True)):
            for j in range(1,n-1):
                tri=(ring,ring+j,ring+j+1)
                self.faces.append(tri[::-1] if upper else tri)

    def chestpoint(self, z, a, offset):
        r, f, b = blend(self.chest,z)
        return [(r+offset)*sin(a), (f-b)/2+((f+b)/2+offset)*cos(a), z]

    def front_depth(self,start=0):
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

    def button(self, depth, x, z, radius):
        """A low domed button with a return into its actual button stand."""
        # Fit the round face to the local tangent. A spherical bead on a
        # fixed offset tends to hover over one side of a curved placket.
        y=depth(x,z)
        dx=(depth(x+4,z)-depth(x-4,z))/8
        dz=(depth(x,z+4)-depth(x,z-4))/8
        normal=np.array([-dx,1.,-dz])
        normal/=np.linalg.norm(normal)
        right=np.array([1.,dx,0.])
        right/=np.linalg.norm(right)
        up=np.cross(right,normal)
        pivot=np.array([x,y,z])
        rim=[right*sin(a)+up*cos(a) for a in np.linspace(-pi,pi,17)]
        rows=[[pivot+radius*(v*w+normal*h) for v in rim] for w,h in
              ((.36,-.26),(.52,.11),(.91,.14),(1,.29),(.96,.44),
               (.81,.49),(.68,.39),(.55,.44),(.08,.54))]
        self.patch(BRASS,rows[:5],loop=True)
        self.patch(GOLD,rows[4:7],loop=True)
        self.patch(BRASS,rows[6:],loop=True)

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
        self.cord(GOLD,[(x+i,y,z+j) for i,j in pts+pts[:1]],3.5)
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

    def neckline(self,kind):
        """Drape a continuous front, shoulder and back on the sewn bodice.

        Project each meridian onto the actual sleeve and yoke triangles.
        Offsets here are seam allowances in mm, including the turned lip.
        """
        inset=kind=='inset'
        a0=np.array([0.,-24.,1110. if inset else 1180.])
        fabric=np.asarray(self.p)[np.asarray(self.faces[:self.bodice_faces])]
        fabric=fabric[fabric[:,:,2].max(axis=1)>a0[2]-5]-a0
        scarf=kind=='scarf'
        lapel=kind=='lapel'
        shawl=kind=='shawl'
        sections=[]
        # Fold the ends of the collar down to the two sides of the placket.
        for a in np.linspace(-pi,pi,97):
            u,v=sin(a),cos(a)
            pos=max(v,0)
            across=np.array([u,v,0])
            if inset:
                # Continue the V over both shoulders. The short shirt has
                # a narrower opening than the vest over its cream lining.
                vest=self.style==0
                width=68 if vest else 52
                depth=(147 if self.female else 121) if v>0 else (54 if self.female else 64)
                low=1302-(161 if vest else 113)*np.exp(-abs(a)/(.38 if vest else .164))
            elif kind=='jacket':
                width=104
                depth=86
                low=1295-54*max(-v,0)**1.6-25*pos**2
            elif lapel:
                width=104 if self.style==2 else 93
                depth=124 if v>0 else 62
                corner=max(0,1-abs(abs(a)-.39)/.51)**1.4
                low=1282-45*pos**3-54*corner+11*max(-v,0)
            elif scarf:
                width=135 if self.style==3 else 148
                depth=131 if v>0 else 97
                low=1282-(89 if self.style==4 else 69)*max(0,cos(a+.13))**4-29*max(-v,0)**2
            else:
                width=150 if shawl else 143
                depth=(132 if shawl else 117) if v>0 else 83
                low=1286-(72 if shawl else 52)*pos**3-43*max(-v,0)**2
                if shawl:low-=13*u+9
                if kind=='petal':low+=5*cos(10*a)
            # Plane through the centre of the neck and this radial seam.
            normal=np.array([v,-u,0])
            d=fabric@normal
            group=fabric[(d.min(axis=1)<=1e-6)&(d.max(axis=1)>=-1e-6)]
            start=group[:,0]
            e1,e2=group[:,1]-start,group[:,2]-start
            n=np.cross(e1,e2)
            dot=np.sum(n*start,axis=1)
            cross1=np.cross(start,e2)
            cross2=np.cross(e1,start)
            column=[]
            radius=40 if self.female else 46
            if inset:radius=34 if self.female else 40
            for t in np.linspace(0,1,17):
                reach=radius+(width*u*u+depth*v*v-radius)*t
                h=1309+(low-1309)*t if inset else 1316+(low-1316)*t**1.5
                axis=across*reach+[0,0,h-a0[2]]
                axis/=np.linalg.norm(axis)
                denom=n@axis
                with np.errstate(divide='ignore',invalid='ignore'):
                    length=dot/denom
                    b=-(cross1@axis)/denom
                    c=-(cross2@axis)/denom
                ok=(b>=-1e-6)&(c>=-1e-6)&(b+c<=1.000001)&(length>0)
                dist=length[ok].max() if ok.any() else np.hypot(reach,h-a0[2])
                pad=4.4+2.7*sin(pi*t)
                if inset:pad=2.5+.8*sin(pi*t)
                if scarf:
                    # The outer roll crosses the shoulder strap and comes
                    # back to the shirt at the back of the neck.
                    pad+=4+2.6*sin(4.6*pi*t+sin(a))+4*pos**4
                    pad+=9*np.exp(-((a-1.36)/.53)**2)*t
                    if self.style==4:
                        # The edge returns under the outer fold above the
                        # staggered metal plates and their raised rivets.
                        pad+=(7+3*pos**4)*t*t
                p=a0+axis*(dist+pad)
                if scarf:p[2]+=(16+3*sin(2*a))*(1-t)**4
                column.append(p)
            sections.append(column)
        surface=np.array(sections[:-1])
        # Ease tiny variations at triangle boundaries across the grain.
        for _ in range(2):
            surface=.6*surface+.2*(np.roll(surface,1,axis=0)+np.roll(surface,-1,axis=0))
        rows=np.concatenate((surface,surface[:1]),axis=0).transpose(1,0,2)
        inner=rows[0]-.065*(rows[0]-a0)
        ray=rows[-1]-a0
        if scarf and self.style==4:
            # Return the binding along the red cloth at its sewn thickness.
            # A radial return here would go straight through the pauldrons.
            turn=rows[-1]+.48*(rows[-2]-rows[-1])-2.5*ray/np.linalg.norm(ray,axis=1)[:,None]
        else:
            turn=rows[-1]-(.096 if scarf else .052)*ray
        return [turn,*rows[::-1],inner]

    def kerchief(self, surface):
        """A folded bias strip. The two edges fan out over the clavicles,
        twist around one another in front and leave the knot at two angles."""
        from scipy.interpolate import CubicSpline
        f=self.female
        # Two rails from the tie to the nape. The top one hugs the neck,
        # the loose edge settles on the shoulder and opens out at the back.
        inner=np.array([(4,69,1270),(24,49,1287),(39,25,1305),(46,1,1317),
                        (47,-29,1324),(39,-59,1328),(21,-74,1327),(0,-78,1325)],float)
        outer=np.array([(4,79,1251),(29,71,1262),(56,52,1278),(71,19,1290),
                        (78,-24,1296),(71,-59,1292),(42,-89,1285),(0,-99,1280)],float)
        def rail(points):
            control=np.vstack((points,points[-2::-1]*[-1,1,1]))
            control[:,0]*=1-.092*f
            control[:,1]+=f*np.interp(control[:,1],[-99,-52,10,55,79],[9,6,-5,-3,-4])
            return CubicSpline(np.linspace(-1,1,len(control)),control)(np.linspace(-1,1,97))
        hi,lo=rail(inner),rail(outer)
        hi[:,0]*=.91
        hi[:,1]-=np.interp(hi[:,1],[-78,0,29,49,69],[-3,0,8,8,0])
        hi[:,2]-=np.interp(hi[:,1],[-78,-22,23,62],[0,2,6,0])
        along=(hi+lo)*.5
        out=np.cross(np.gradient(along,axis=0),lo-hi)
        out/=np.linalg.norm(out,axis=1,keepdims=True)
        a=np.linspace(-pi,pi,len(hi))[:,None]
        roll=[]
        for t in np.linspace(0,1,25):
            # One broad fold rolls over a narrower, shifting second fold.
            # The cloth flattens over the shoulder, then gathers again.
            v=t+.10*sin(pi*t)*np.sin(a*1.7+.4)
            grip=np.exp(-((np.pi-abs(a))/.53)**2)
            ripple=2.1*np.sin(4.6*pi*v+.7*np.sin(a*2))
            pleat=3.2*np.exp(-((v-.63)/.18)**2)-2.5*np.exp(-((v-.39)/.073)**2)
            thickness=2.2+sin(pi*t)*(5.6+ripple+pleat+1.5*np.cos(3*a+.6))
            face=hi*(1-t)+lo*t+out*thickness
            # A little slack on one shoulder. Pull the opposite edge into
            # the tie so neither edge is a level ring around the throat.
            face[:,2]+=(3.1*np.sin(a-.6)+2.2*np.sin(a*3+t*2)
                        +grip*(t-.5)*np.sign(a)*5).ravel()
            for p in face:
                if p[1]>20 and p[2]<1298:
                    p[1]=max(p[1],surface(p[0],p[2])+2.8)
            roll.append(face)
        # The turned edge comes back onto the neck. Fold the cut ends
        # into the roll, including the underside visible above the knot.
        tuck=hi.copy()
        tuck[:,:2]*=[.83,.78]
        tuck[:,2]-=7
        self.patch(BRICK,[tuck,hi-2.3*out,*roll,lo-4.2*out,
                          .53*lo+.47*tuck-5*out,tuck])
        self.cord(BRICK,roll[1],1.42)
        self.cord(BRICK,roll[-1],1.36)
        # Turn both tails out of the same bundle. The lower one turns
        # back on itself and has a longer free end.
        h=1259.
        depth=surface(0,h)+18
        for side in (-1,1):
            tail=[]
            for t in np.linspace(0,1,22):
                row=[]
                for u in np.linspace(-1,1,13):
                    half=6+8*sin(pi*t*.81)**.7-5.2*t**6
                    x=side*(3+32*t+4*sin(pi*t)+u*half+6*t**3*(side+1))
                    z=h-(76-9*side)*t+u*(5+7*t)-4*sin(3*t)
                    y=surface(x,z)+5+5*t**5+1.7*sin(6*t+2*u)+3*cos(3.8*u+2*t)
                    y+=(depth-7-surface(0,h))*(1-t)**4
                    row.append([x,y,z])
                tail.append(row)
            self.patch(BRICK,tail,side<0)
            for edge in ('left','right','top'):
                self.piping(BRICK,tail,1.13,edge)
        # The knot turns over the crossing cloth. Its lips go back under
        # the wrap at the sides, leaving a shallow groove between the turns.
        wrap=[]
        for u in np.linspace(-1,1,17):
            line=[]
            for a in np.linspace(-pi,pi,25):
                r=1-.13*u*u+.07*cos(5*u)-.076*sin(9*u+.6)
                line.append([14*u+3*sin(a),depth-3+13*r*cos(a)-3*u, h+13*r*sin(a)-4*u])
            wrap.append(line)
        self.patch(BRICK,wrap,False,True)
        for row in (wrap[0],wrap[-1]):
            self.cord(BRICK,row,1.57)

    def scarf(self,c):
        rows=self.neckline('scarf')
        self.patch(c,rows,True,True)
        for n,r in ((1,3.1),(7,2.1),(-2,2.7)):
            self.cord(c,rows[n],r)

    def blend_sleeve_caps(self):
        """Fair the set-in sleeve and yoke across the cut, in bind space.
        The UVs and materials stay separate. Both panels share the same
        rounded surface and subsequently sample the same skin weights.
        """
        vertices=np.asarray(self.p)
        triangles=np.asarray(self.faces)
        # Only the bodice and the first sleeve rings take part. Keep the
        # raised cuff, shoulder armour and the neck binding sharp.
        ids=np.concatenate(self.shoulder_panels)
        _,first,weld=np.unique(vertices[ids].round(5),axis=0,return_index=True,return_inverse=True)
        weld=weld.ravel()
        points=vertices[ids[first]].copy()
        remap=np.full(len(vertices),-1)
        remap[ids]=weld
        tris=remap[triangles]
        tris=tris[np.all(tris>=0,axis=1)]
        edges=np.vstack((tris[:,[0,1]],tris[:,[1,2]],tris[:,[2,0]]))
        edges=np.unique(np.sort(edges,axis=1),axis=0)
        i,j=np.vstack((edges,edges[:,::-1])).T
        x,y,z=points.T
        reach=np.clip((abs(x)-50)/49,0,1)*np.clip((217-abs(x))/58,0,1)
        reach*=np.clip((z-1145)/52,0,1)*np.clip((1303-z)/9,0,1)
        # Let the back sweep into the sleeve over the shoulder blade.
        points[:,1]+=reach*(8*np.tanh((y+17)/28)-2.4)
        # A broad back yoke bridges the hollow between the blade and
        # deltoid. Roll off at either edge before the underarm opens.
        back=np.interp(z,[1160,1190,1215,1240,1264,1284,1300],
                       [52,76,88,89,82,64,36])
        blade=np.clip((-y-31)/26,0,1)*np.clip((abs(x)-54)/37,0,1)
        blade*=np.clip((199-abs(x))/43,0,1)
        points[:,1]-=blade*np.logaddexp(0,(y+back)/3)*3
        # Round the sleeve head through the upper corners of the armhole.
        # The old rectangular cut was especially visible in the back view.
        for _ in range(13):
            distance=np.linalg.norm(points[i]-points[j],axis=1)
            w=1/np.maximum(distance,1.)
            mean=np.zeros_like(points)
            np.add.at(mean,i,points[j]*w[:,None])
            mean/=np.maximum(np.bincount(i,w,minlength=len(points)),1e-6)[:,None]
            points+=.49*reach[:,None]*(mean-points)
        # Give the blade room to slide into the back of the sleeve.
        # Let go of that ease across the armpit instead of pinching the
        # side of the torso up into a vertical hollow when the arm drops.
        under = np.exp(-((abs(x)-135)/40)**2-((z-1194)/32)**2)
        depth = np.tanh((y+19)/23)
        points[:,1] += under*(6.8*depth-2.)
        points[:,2] -= under*(6.-2.5*depth**2)
        points[:,0] += np.sign(x)*under*3.
        # Give each upper arm a rounded cross section instead of a
        # flat step where the sleeve turns over the shoulder blade.
        lateral=abs(x)
        mid=-22-(lateral-110)*.045
        angle=np.arctan2(z-1239,y-mid)
        radius=np.hypot(z-1239,y-mid)
        arc=np.interp(lateral,[75,106,132,155,184,215],[69,66,63,59,54,51])
        weight=reach*np.clip((lateral-67)/63,0,1)*np.clip((z-1194)/39,0,1)
        weight*=np.clip((203-lateral)/36,0,1)*.84
        offset=weight*(arc-radius)
        points[:,1]+=offset*np.cos(angle)
        points[:,2]+=offset*np.sin(angle)
        # A shallow crease opens towards the arm, getting lost in the
        # side seam. Keep the two sides of the sewn cut coincident.
        crease = z-1193-.42*(abs(x)-122)
        fold = 2.15*np.exp(-((crease-7)/7)**2)-1.8*np.exp(-(crease/5)**2)
        points[:,1] += depth*under*fold
        # Round both changes of direction on the cut itself. Laplacian
        # relaxation of the surface alone leaves the rectangular corners
        # of the underlying grid visible in a stitched seam.
        from scipy.spatial import cKDTree
        # The short green sleeve has a separate band after each cap.
        step = 2 if self.style == 0 else 1
        self.cap_panels = self.shoulder_panels[1::step]
        for panel in self.cap_panels:
            ring=remap[panel[:40]]
            original=points[ring]
            softened=original.copy()
            for _ in range(11):
                softened += .24*(np.roll(softened,1,axis=0)+np.roll(softened,-1,axis=0)-2*softened)
            # Carry the turn onto the adjoining cloth, easing to zero
            # within two courses. This keeps the cut from folding over.
            d,j=cKDTree(original).query(points,k=4)
            weights=np.exp(-(d/23)**2)/np.maximum(.05,d)**1.4
            weights/=weights.sum(axis=1,keepdims=True)+1e-12
            move=((softened-original)[j]*weights[:,:,None]).sum(axis=1)
            points+=move*np.exp(-(d[:,0]/25)**2)[:,None]
        vertices[ids]=points[weld]
        self.p=list(vertices)
        self.shoulder_weld=(ids,weld)

    def set_sleeves(self):
        """Turn the seam allowance into the sleeve. The crown is pressed
        almost flat, the underarm is gathered into a small bias fold."""
        color = BODICE[self.style]
        for side, ids in zip((-1,1), self.cap_panels):
            edge, sleeve = np.array(self.p)[ids[:82]].reshape(2,41,3)
            # The cut runs up the front, across the shoulder and down the
            # blade. Follow both the tangent and the changing surface normal.
            t = np.roll(edge[:-1],-1,axis=0)-np.roll(edge[:-1],1,axis=0)
            travel = sleeve-edge
            out = side*np.cross(t,travel[:-1])
            out /= np.maximum(1e-7,np.linalg.norm(out,axis=1)[:,None])
            out = np.vstack((out, out[:1]))
            distance = np.maximum(1,np.linalg.norm(travel,axis=1)[:,None])
            # The topstitched ridge sits on the sleeve side of the cut.
            direction = travel/distance
            fold = [edge+direction*d+out*h for d,h in
                    ((.16,-.34),(.85,.85),(2.,1.2),(3.6,.67),(4.2,-.32))]
            self.patch(color,fold,side<0,True)
            self.cord(color,edge,1.04,5)
            # Short lockstitches, pressed into the ridge at either end.
            # Leave the bottom of the sleeve clear for the underarm fold.
            seam=fold[2]
            for j in range(12,40):
                delta=seam[j+1]-seam[j]
                count=max(1,round(np.linalg.norm(delta)/7))
                for i in range(count):
                    ends=[seam[j]+delta*((i+t)/count) for t in (.12,.48,.86)]
                    ends[1]+=out[j]*.61
                    self.cord(color,ends,.51,4)

    def fitted_bodice(self):
        """Cut the armholes out of the front and back. The sleeve starts on
        these same points, so its edge shares the body weights even in a pose."""
        f, color = self.female, BODICE[self.style]
        # Lift the shoulder above the retained neck strip of the P09 body.
        self.chest[-2,1:]=[106,31,81 if f else 92]
        self.chest[-1,1:]=[50 if f else 55,19,76 if f else 86]
        self.chest[-3,2:]+=[6,4]
        hem=[935,958,946,930,948,940,901,944,944][self.style]
        heights=[hem,hem+6,971,990,1014,1026,1033,1040,1047,1055,1065,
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
                # Carry the back seam towards the neck in a shallow
                # raglan line, rather than cutting a notch at the sleeve.
                shoulder=np.interp(z,[1183,1197,1215,1235,1254,1268,1282,1292],
                                   [0,.9,2.1,3.12,3.9,4.2,4.3,0])
                a=np.sign(a)*np.interp(v,[0,8,13,27,34,40],
                    [0,8,20-7*spread,20+7*spread+shoulder,34+.48*shoulder,40])*pi/40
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
                if z>=1292:
                    # A continuous slope into the facing, slightly lower
                    # under the chin. Cover the base of the retained neck.
                    p[2]-=max(c,0)**4*(z-1292)*.64
                if self.style==7:
                    # Scoop the quilted yoke below the upper toggle. Lift
                    # its ends at the armholes, sweep a shallower arc behind.
                    ease=np.exp(-((z-1183)/42)**2)
                    p[2]+=ease*((-14+27*s*s) if c>=0 else (21-11*s*s))
                    if z>=1183:
                        lift=2.8*sin(pi*(z-1183)/119)
                        p[1]+=lift*c
                    if z>=1254:
                        # Scoop the front and carry the upper yoke out to
                        # meet the stand. No overhanging roll at the throat.
                        neck=((z-1254)/48)**1.35
                        # Distribute the scoop over the full yoke. Subtracting
                        # the ordinary throat dip again folds the last rows
                        # back onto themselves beside the fastening.
                        scoop=23.4*neck-max(0,z-1292)*.64
                        p[2]-=scoop*max(c,0)**4
                        p[1]+=(10*max(c,0)**4+4*c)*neck
                        p[0]+=5.5*s*neck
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
        if self.style==7:
            self.quilt=np.flatnonzero(np.min(self.faces,axis=1)>=start+lo*width)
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
        self.piping(FLAX if self.style in (2,3,6) else color,rows,2.6)
        self.shoulder_panels=[np.arange(len(used))]
        self.sleeves(True)
        self.blend_sleeve_caps()
        self.set_sleeves()
        # Read the actual sewn top seam after fairing.
        edge=np.asarray(self.p)[[index[start+(len(rows)-1)*width+j] for j in range(width)]]
        if self.style==7:
            self.neck_edge=edge
            # Binding and topstitch on the lower curve of the yoke. It ends
            # in each underarm seam instead of cutting through the sleeve.
            for columns in (range(27,54),[*range(67,80),*range(14)]):
                line=np.array([self.p[index[start+lo*width+j]] for j in columns])
                self.cord(TEAL,line,1.92)
                above=np.array([self.p[index[start+(lo+1)*width+j]] for j in columns])
                self.cord(NAVY,.73*line+.27*above,.91,5)
            self.bodice_faces=len(self.faces)
            return
        # Inner facing turns down inside the neck. The outer edge begins
        # exactly where the shoulder cloth ends.
        collar=[edge]
        neck=35 if f else 42
        for z,r in [(1306,neck+7),(1311,neck+4),(1316,neck+2),
                    (1319,neck+1),(1321,neck-1),(1319,neck-3),(1301,neck-2)]:
            collar.append(np.array([(r*sin(a),-32+(r+2)*cos(a),z-8*max(cos(a),0)**4)
                                     for a in angles]))
        if self.style in (0,1,5):
            # A narrow bound opening, visible through the scarf or V.
            for j in range(1,len(collar)):
                collar[j][:,2]=edge[:,2]+(collar[j][:,2]-edge[:,2])*.51
        self.patch(NAVY if self.style==4 else OAT,collar,True,True)
        if self.style not in (0,1,5):self.cord(FLAX,collar[3],1.45)
        self.bodice_faces=len(self.faces)
        if self.style==0:
            for sleeve in (self.shoulder_panels[1],self.shoulder_panels[3]):
                self.cord(THREAD,np.asarray(self.p)[sleeve[82:123]],1.5)

    def shirt(self):
        k,female=self.style,self.female
        self.fitted_bodice()
        self.sleeves(False, True)
        if k in (0,2,3,5,6):
            zs=[1025,1055,1100,1142,1175,1215,1254,1277,1294]
            center=[-.05,-.07,-.1,-.16,-.26,-.18,0,0,0] if k==3 else [0]*9
            gap=[.058,.052,.05,.06,.085,.19,.33,.47,.58]
            if k in (0,5):
                inset=self.neckline('inset')
                self.patch(OAT if k==0 else DARK,inset,True,True)
                self.cord(PINE if k==0 else OAT,inset[1],4.3 if k==0 else 3.55,8)
                self.cord(THREAD if k==0 else FLAX,inset[2],1.5)
                self.cord(OAT if k==0 else FLAX,inset[-2],2.25)
                if k==0:
                    # The lower bindings disappear under the V and meet
                    # the first cross tie. No loose edge above the bib.
                    foot=inset[1][48]
                    for side in (-1,1):
                        band=self.chestband(PINE,zs[:4],[side*g for g in gap[:4]],.055,4)
                        band.append([foot+[side*(5+j*2),0,1] for j in (range(5) if side==1 else reversed(range(5)))])
                        self.patch(PINE,band[-2:],True)
                        self.piping(THREAD,band,1.45,'left' if side<0 else 'right')
            elif k in (2,6):
                # Work from the actual cloth so the band runs under the
                # collar even where the two cuts have different depths.
                surface=self.front_depth()
                for side in (-1,1):
                    band=[]
                    for z in [1025,1055,1100,1142,1160,1175,1183,1197,1215,1223,1235,1244,1254]:
                        row=[]
                        for t in (-1,-.78,0,.78,1):
                            x=5.6*(side+t)
                            row.append((x,surface(x,z)+1.3+1.25*(1-t*t),z))
                        band.append(row)
                    self.patch(FLAX if k==2 else TAN,band,True)
                    self.piping(THREAD,band,1.15,'left' if side==-1 else 'right')
            else:
                self.patch(DARK,[[self.chestpoint(z,m+t*g,5) for t in np.linspace(-1,1,9)]
                    for z,m,g in zip(zs[3:],center[3:],gap[3:])],True)
                for side in (-1,1):
                    band=self.chestband(OAT,zs,[m+side*g for m,g in zip(center,gap)],.055,8)
                    self.piping(FLAX,band,1.5,'left')
            if k in (0,5):
                for j in range(3 if k==0 else 1):
                    z=1060+j*36 if k==0 else 1186
                    for side in (-1,1):
                        pts=[]
                        for t in [0,.5,1]:
                            h=z+t*32
                            mid=np.interp(h,zs,center)
                            pt=self.chestpoint(h,mid+side*(2*t-1)*.14,9)
                            pts.append(pt)
                            if t!=.5:self.dot(GOLD,pt,5)
                        self.cord(HIDE,pts,3.4)
                if k==0:
                    # Attach each grain to the stem on the green facing.
                    def sprig(z,branch=0):
                        return self.chestpoint(z,.62+(z-1212)*.004+branch,3.2)
                    self.cord(THREAD,[sprig(z) for z in range(1212,1255,3)],1.8)
                    for i in range(3):
                        for side in [-1,1]:
                            self.cord(THREAD,[sprig(1221+i*10+t*9,side*t*.092) for t in (0,.5,1)],2.5)
            if k in (2,6):
                for h in (1074,1126,1178):
                    mid=np.interp(h,zs,center)
                    self.cord(GOLD if k==2 else TAN,[self.chestpoint(h,mid+t,9) for t in (-.23,0,.23)],4)
                    for sign in (-1,1): self.dot(BRASS,self.chestpoint(h,mid+sign*.21,9),6)
                self.yoke((OAT if k==2 else NAVY) if female else (OAT if k==2 else TAN),k==2)
                if k==2:
                    y=self.front_depth()(0,1241)
                    self.dot(GOLD,(0,y+2,1241),11)
                    self.dot(JET,(0,y+9,1241),7)
            if k==3:
                # A continuous strap around the torso, with two shoulder ends.
                zs=[993,1025,1055,1100,1142,1175,1215,1254,1277,1294]
                mids=[-1.3,-1.0,-.78,-.38,-.10,.12,.39,.69,.88,1.28]
                ends=[]
                for back in (0,1):
                    strap=self.chestband(HIDE,zs,[pi-a if back else a for a in mids],.166,13)
                    for edge in ('left','right'):self.piping(TAN,strap,1.9,edge)
                    ends.append(strap[-1])
                # Carry the shoulder strap across the crown at the neck,
                # between the scarf and the first leather shoulder leaf.
                bridge=[ends[0]]
                for t in (.18,.4,.6,.82):
                    bridge.append([np.array(a)*(1-t)+np.array(b)*t+
                                   [6*sin(pi*t),0,12*sin(pi*t)]
                                   for a,b in zip(ends[0],ends[1][::-1])])
                bridge.append(ends[1][::-1])
                self.patch(HIDE,bridge,True)
                for edge in ('left','right'):self.piping(TAN,bridge,1.9,edge)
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
            fabric=self.front_depth()
            facing=[]
            for z in sorted(set(zs+[1074,1120,1162,1184,1198,1235])):
                angle=np.interp(z,zs,angles)
                row=[]
                for offset,lift in ((-.036,-.5),(-.025,1.1),(0,2.4),(.025,1.1),(.036,-.5)):
                    x=self.chestpoint(z,angle+offset,0)[0]
                    row.append((x,fabric(x,z)+lift,z))
                facing.append(row)
            self.patch(TAN,facing,True)
            for z,a in zip(zs[1:7],angles[1:7]):
                self.button(fabric,self.chestpoint(z,a-.108,0)[0],z,6.4)
            self.kerchief(fabric)
        elif k==4:
            # Lamellar scales. A rolled brass edge follows the low point
            # of each leaf. Stagger the lacing between successive courses.
            for back in (0,pi):
                for i,z in enumerate((1030,1084,1138,1192)):
                    count=7+i%2
                    pitch=2.93/count
                    for j in range(count):
                        angle=back+(j-(count-1)*.5)*pitch
                        def leaf(t,u):
                            tilt=(14 if female else 10)*abs(t)**1.55*(1-u)**2
                            h=z+tilt+u*65-6*(1-u)
                            # The convex face rolls back under the course
                            # above it, where the hidden end seats on cloth.
                            curve=(1-t*t)*5*(1-u*u)
                            return self.chestpoint(h,angle+t*pitch*(.454+.04*u),13-7*u-6*u**6+curve)
                        rows=[[leaf(t,u) for t in np.linspace(-1,1,9)]
                              for u in (0,.075,.18,.42,.72,.91,1)]
                        self.patch(BRASS,rows[:2],True)
                        self.patch(SLATE,rows[1:3],True)
                        self.patch(IRON if i==3 else SLATE,rows[2:],True)
                        for t in (-.49,.49):
                            self.dot(GOLD,leaf(t,.24),3.25)
            self.bodice_faces=len(self.faces)
            self.scarf(BRICK)

    def yoke(self,c,scallop):
        kind='lapel' if not self.female else 'shawl' if c==NAVY else 'petal' if scallop else 'round'
        rows=self.neckline(kind)
        self.patch(c,rows,True,True)
        self.cord(THREAD if scallop else FLAX,rows[1],2.65)
        self.cord(c,rows[-2],2.75)
        if kind=='shawl':
            self.cord(TAN,rows[3],1.65)
        elif kind=='lapel':
            for side in (-1,1):
                self.cord(THREAD,[row[48+side*2] for row in rows[1:-1]],1.45)

    def shoulder_guard(self, point, side):
        """Nest the shoulder leaves from the upper arm to the collar.
        The roll follows the crown, with a shorter return toward the armpit."""
        metal=self.style==4
        face,rim=(IRON,BRASS) if metal else (HIDE,TAN)
        layers=3 if metal and side>0 else 2
        for i in reversed(range(layers)):
            root=94+32*i
            radius=73-5*i-(2 if self.female else 0)
            # Along the grain: inset, crown, rolled lip, inner facing.
            profile=[(0,-21),(9,-10),(20,-3),(31,1),(42,1.5),(49,.6),
                     (51,1.3),(55,1.6),(57,.6),(58,-1.5),(57,-4),(52,-8),(47,-12)]
            rows=[]
            for u,d in profile:
                row=[]
                for t in np.linspace(-1,1,33):
                    a=pi/2+t*(1.68+.27*sin(pi*u/58))
                    # Taper both ends into the leather lining instead
                    # of leaving square corners cantilevered in air.
                    reach=12*cos(1.8*t)-10*t**6
                    angle=a-.09*t**5
                    r=radius+d+3*cos(2*t)-10*t**6
                    row.append(point(root+u+reach*(u/58),r,angle))
                rows.append(row)
            self.patch(face,rows[:7],side<0)
            self.patch(rim,rows[6:11],side<0)
            self.patch(face,rows[10:],side<0)
            self.cord(rim,rows[5],1.6)
            for end in (0,-1):
                self.cord(rim,[row[end] for row in rows[2:10]],1.8)
            for j in (5,-6):
                self.dot(GOLD,rows[4][j],4.1)

    def sleeves(self, upper, liner=False):
        k,fem=self.style,self.female
        end=([261,259,251,283,317,272,306] if fem else [319,342,342,315,333,338,340])[k]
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
                c=[OAT,LINEN,SILK,BLUE,NAVY,LINEN,OAT if fem else NAVY][k]
                puff=fem and k in (0,1,2,5,6)
                bell=fem and k==3
                # Fit the gathered sleeve to the armhole itself. The cuff
                # starts on its last row, and folds back under the cloth.
                edge=49 if bell else 39 if puff else 43
                # The working shirts turn back into a narrow rolled cuff.
                # The fine blouses gather into a low, rounded puff instead.
                roll=([51,54,55,48,44,49,52][k] if fem else [45,48,42,46,43,43,48][k])
                crown=([55,54,52,55,56,52,54][k] if fem else [59,57,57,58,60,55,59][k])
                angles=np.interp(np.arange(41),[0,14,20,34,40],
                                  [-pi+.79,-.79,.79,pi-.79,pi+.79])
                armhole=self.armholes[side]
                rows=[armhole]
                for x,r in ((145,crown),(166,crown),(182,crown-2),(196,crown-5),
                            (end-48,roll-2),
                            (end-37,roll+2),(end-30,roll),(end-20,roll+1),
                            (end-13,roll-1),(end-7,edge+2),(end,edge)):
                    row=[]
                    for j,a in enumerate(angles):
                        t=(x-145)/(end-145)
                        gather=np.exp(-((x-end+19)/24)**2)
                        grain=cos(7*a+.026*x)+.48*sin(12*a-.021*x+side*.57)
                        # More ease underneath the arm, less on the crown.
                        # The pleats radiate out from the cuff on the bias.
                        if puff:
                            volume=(3.5-2.8*sin(a))*sin(t*pi)
                        else:
                            volume=-3.5*sin(t*pi)
                        fold=(1.4+(2.35 if puff else .95)*gather)*grain
                        fold+=3.3*gather*sin(.265*x+2*cos(a)+side*.33)
                        bias=(4 if puff else 7)*sin(a-.55*side)*t
                        q=np.array(pt(x+bias+gather*4*cos(2*a+side),r+volume+fold-1.4*fem,a))
                        if x==145:
                            q=.45*armhole[j]+.55*q
                            q[2]+=3*max(0,sin(a))
                        if x==166:q[2]+=2*max(0,sin(a))
                        row.append(q)
                    rows.append(row)
                self.shoulder_panels.append(np.arange(len(self.p),len(self.p)+5*41))
                if k==0:
                    # Set the linen into the bound edge of the vest.
                    # The binding and its piping are added after fairing.
                    # Keep the duplicate edge in the same weld as the sleeve.
                    self.patch(SAGE,rows[:3],side<0,True)
                    self.patch(PINE,rows[2:4],side<0,True)
                    self.shoulder_panels.append(np.arange(len(self.p),len(self.p)+2*41))
                    rows=rows[3:]
                self.patch(c,rows,side<0,True)
                hem=[OAT,LINEN,ROSE,OAT,NAVY,LINEN,TAN][k]
                border=[rows[-1]]
                for t,delta in [(-4,4),(-2,6),(4,7),(14,6),(17,6),(20,5),(22,2),(20,-5),(11,-6)]:
                    border.append([pt(end+t+2*sin(a*2)+(4 if puff else 7)*sin(a-.55*side),
                                      edge+delta+.9*cos(6*a),a) for a in angles])
                self.patch(hem,border[:5],side<0,True)
                self.patch(GOLD if k in (2,4) else FLAX,border[4:6],side<0,True)
                self.patch(hem,border[5:],side<0,True)
                self.cord(hem,border[2],1.75)
                if k==3:
                    # A keeper folds over the turned cuff. Trace its edges
                    # along the pleats so it lies on the sleeve in profile.
                    tab=[]
                    for n in range(5,len(rows)):
                        t=(n-5)/(len(rows)-6)
                        line=[]
                        for j in (20,21,22,23,24):
                            v=np.array(rows[n][j])
                            a=angles[j]
                            bulge=2+1.5*cos((j-22)*.72)
                            line.append(v+[side*(1-t)**4*abs(j-22)*4,bulge*cos(a),bulge*sin(a)])
                        tab.append(line)
                    for n in (2,4):
                        tab.append([np.array(border[n][j])+[0,2*cos(angles[j]),2*sin(angles[j])]
                                    for j in range(20,25)])
                    self.patch(HIDE,tab,side==-1)
                    for seam in ('left','right'):self.piping(TAN,tab,1.22,seam)
                    self.dot(BRASS,tab[1][2],5)
                if k==4 or k==3 and side==1:
                    self.shoulder_guard(pt,side)
            elif liner:
                if k in (3,4) or (not fem and k in (2,6)):
                    tube(DARK if k==3 else BODICE[k],
                         [(end-29,33),(end-5,35),(end+10,44 if k==3 and fem else 37),(end+21,39),
                          (369,40),(383,39),(401,37),(411,34)],1.2)
            else:
                start=([379,395,421,360,346,460,369] if fem else [367,372,399,354,352,450,371])[k]
                end=504 if k!=5 else 499
                cloth=[CHESTNUT,WASH,RED,HIDE,NAVY,HIDE,CANVAS][k]
                r=[55,55,48,58,58,43,52][k]
                # A bound cuff closes around the wrist, with both trims
                # sewn into its shell. The forearm tapers below the elbow.
                bound=[TAN,PINE,GOLD,CHESTNUT,HIDE,TAN,DARK][k]
                cuff=[]
                for t,lift in ((.05,-6),(0,-4),(0,2),(.025,4),(.105,3),(.119,1),
                               (.25,0),(.43,1),(.63,-.75),(.84,.5),(.89,1),(.904,4),
                               (.974,4),(1,2),(1,-4),(.95,-6)):
                    row=[]
                    for a in np.linspace(-pi,pi,33):
                        slope=(2 if k==5 else 5)*cos(a+.43)*(.45+t)
                        radius=r+(40-r)*t+lift+.86*cos(7*a-3*t)
                        row.append(pt(start+(end-start)*t+slope,radius,a))
                    cuff.append(row)
                self.patch(bound,cuff[:6],side<0,True)
                self.patch(cloth,cuff[5:11],side<0,True)
                self.patch(bound,cuff[10:],side<0,True)
                # Recognisable folded overlap down the inner forearm.
                for j in (14,16):
                    self.cord(cloth,[row[j] for row in cuff[3:13]],1.26,5)
                if k in (1,3,5,6):
                    for t in ([.35,.65] if k!=5 else [.48]):
                        q=start+t*(end-start)
                        rad=r*(1-t)+41*t
                        tube([0,WASH,0,CHESTNUT,0,CHESTNUT,OAT][k],
                             [(q-8,rad-1),(q-7,rad+4),(q+5,rad+5),(q+6,rad-2)],
                             .6,12*side if k in (1,3) else 3)
                        if k==3:self.dot(BRASS,pt(q+11,rad+5,.1),5)
                if k in (0,2):
                    for a in (-.54,.54):
                        self.cord(TAN if k==0 else THREAD,
                                  [pt(start+(end-start)*t,r+(40-r)*t+2,a) for t in np.linspace(.10,.90,13)],1.45)
                    for i in range(3):
                        for sign in [-1,1]:
                            pts=[]
                            for t in (0,.5,1):
                                h=.17+.215*(i+t)
                                pts.append(pt(start+(end-start)*h,r+(41-r)*h+4,sign*(t-.5)*.64))
                            self.cord(TAN if k==0 else THREAD,pts,2.6)
                            self.dot(GOLD,pts[0],3.3)
                if k==4:
                    rows=[]
                    for t in (0,.05,.13,.33,.55,.76,.9,.96,1):
                        row=[]
                        for a in np.linspace(-1,1,21):
                            # Raised elbow lip curling into both leather rails.
                            h=start+(end-start)*t+(-18+29*a*a)*(1-t)**3-7*a*a*t**4
                            r=59-19*t+8*(1-a*a)+3*sin(pi*t)-6*a**6
                            row.append(pt(h,r,.41+1.29*a*(.87+.13*sin(pi*t))))
                        rows.append(row)
                    self.patch(IRON,rows,side<0)
                    for edge in ('bottom','top','left','right'):self.piping(BRASS,rows,2.6,edge)
                    self.cord(BRASS,[row[10] for row in rows],1.75)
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
        y=132-abs(x)*.23
        roundness=[.24,0,.4,.09,.15][self.style]
        # The base and flap wrap around the same curved gussets. Carry
        # the grain up over the lip with a leather return on the flap.
        rows=[]
        for q,depth in [(0,-35),(0,-9),(5,-2),(14,0),(h*.52,0),(h-6,0),(h,-6),(h,-35)]:
            r=1-roundness*(1-q/h)**5
            rows.append([(x+w*t*r,y+11*(1-t*t)+depth,z+q+5*t*t*(1-q/h)) for t in np.linspace(-1,1,15)])
        self.patch(CHESTNUT,rows,True)
        for side in (0,-1):
            line=[r[side] for r in rows]
            self.patch(HIDE,[[p,(p[0],y-35,p[2])] for p in line[1:-1]],side!=0)
            self.cord(TAN,line[1:-1],1.85)
        flap=[[(x+w*t*.99,y+11*(1-t*t)+depth,z+q+slope*abs(t)**(1+4*roundness)) for t in np.linspace(-1,1,15)]
              for q,depth,slope in [(h*.42,-1,h*.21),(h*.42,5,h*.21),(h*.51,7,h*.19),
                                    (h-7,6,0),(h+3,-2,0),(h+4,-27,0)]]
        self.patch(HIDE,flap,True)
        self.cord(TAN,flap[1],2)
        # Two keepers carry the weight on the belt above the flap.
        for side in (-1,1):
            loop=[]
            for dz,depth in [(-7,-17),(11,-18),(17,-23),(17,-34),(10,-39),(-9,-38)]:
                loop.append([(x+w*side*.52+q,y+depth,z+h+dz) for q in (-7,0,7)])
            self.patch(HIDE,loop,True)
            for edge in ('left','right'):
                self.piping(CHESTNUT,loop,1.4,edge)
        self.dot(BRASS,(x,y+19,z+.54*h),6)
        if self.style==3:
            self.patch(CHESTNUT,[[(x+t,y+14,z+q) for t in (-9,9)] for q in (6,h*.54)],True)
            self.buckle(x,y+16,z+.27*h,24,17)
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
        # The top folds back over the waistband. A woven sash twists
        # towards its knot instead of ending in a separate horizontal cuff.
        waist=[]
        for z,r,front,back in ((960,124,89,109),(960,135,97,116),(967,136,99,118),
                                (981,129,98,113),(993,126,94,107),(1002,124,94,102),
                                (1016,114,92,95),(1026,112,91,89),(1028,102,82,76)):
            row=[]
            for a in np.linspace(-pi,pi,49):
                twist=sin(a-.7)*9+sin(2*a+.1)*4 if k==6 else 0
                fold=2.8*sin(.175*z+2*sin(a)) if k==6 else 0
                row.append(((r+fold)*sin(a),(front-back)/2+((front+back)/2+fold)*cos(a),z+twist))
            waist.append(row)
        self.patch(belt,waist,True,True)
        if belt in (HIDE,CHESTNUT):
            # Tool a narrow crease into either edge. It turns with the
            # strap all the way around the back of the waist.
            for i in (2,6):
                self.cord(belt,waist[i],1.29)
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
                closed=a1-a0>2*pi-.001
                # Turn the facing behind the hem. Use the actual edge so
                # the inner and outer surfaces share its stride weights.
                facing=[[(x*r,(y+10)*r-10,z+h) for x,y,z in rows[0]]
                        for r,h in ((.979,8),(.977,1),(.989,-1))]
                self.patch(trim,facing+rows[:2],True,closed)
                self.patch(c,rows[1:],True,closed)
                if k in (0,1,2):
                    self.cord(THREAD,rows[2],1.4)
                if k!=3:
                    if a1-a0<2*pi-.001:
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
                        panel(SAGE,-.7,1.68,lambda t,a:681+96*t+36*t*t+23*(1-t)**12,5)
                panel(SAGE,1.83,4.51,lambda t,a:841-31*sin(t*pi),4,PINE)
            elif k==1:
                if female:
                    apron=panel(INK,-1.74,1.74,lambda t,a:606+137*(2*t-1)**4,3)
                else:
                    for side in (-1,1):
                        angles=(.024,1.62) if side==1 else (-1.62,-.024)
                        apron=panel(INK,*angles,lambda t,a:590+17*sin(a)**2,2,split=side)
                panel(INK,1.74,4.54,lambda t,a:666+36*cos(2*pi*t),3)
                # Stitch the pocket around the curve of the apron. Give
                # the mouth a little ease and turn it back inside.
                first,last=(31,45) if female else (2,14)
                pocket=[]
                start_pocket=len(self.p)
                for j,lift in ((3,1.8),(4,4),(5,7),(6,9),(7,10),(7,-3)):
                    row=[]
                    for t,(x,y,z) in zip(np.linspace(-1,1,last-first),apron[j][first:last]):
                        d=1+(1-.85*t*t)*lift
                        # Round the two bottom corners. The pocket bags
                        # out at its mouth and is bar-tacked at both ends.
                        d+=max(0,lift)*.21*cos(t*pi*2)
                        z+=(26 if j==3 else 9 if j==4 else 2)*abs(t)**3
                        z-=9*(1-t*t)*max(0,j-5)
                        row.append((x*(1+d/175),y+d,z))
                    pocket.append(row)
                self.patch(TEAL,pocket,True)
                self.cord(TAN,pocket[-2],3.3)
                self.cord(THREAD,[(x,y+1,z-9) for x,y,z in pocket[-2]],1.65)
                for a in (0,-1):
                    self.cord(TAN,[pocket[-3][a],pocket[-2][a]],2.45)
                # The divider folds down from the top edge so a tasting
                # spoon has its own narrow pocket.
                self.cord(THREAD,[row[-4] for row in pocket[:-1]],1.7)
                for edge in ('left','right','bottom'):self.piping(THREAD,pocket[:-1],1.35,edge)
                if not female:self.split_panels.append((1,slice(start_pocket,len(self.p))))
                # The towel starts behind the belt and folds over itself
                # at one side of the pocket, clear of the cook's hand.
                start_towel=len(self.p)
                towel=[]
                for t in (0,.048,.061,.082,.094,.16,.36,.58,.76,.88,.94,.978,1):
                    row=[]
                    for u in np.linspace(-1,1,21):
                        x=-81+13*t+u*(39-10*t)+6*sin(5*t)
                        z=685+312*t+u*(9+15*(1-t))+3*sin(u*5+t)
                        depth=np.interp(t,[0,.49,.82,.95,1],[121,122,116,108,88])
                        y=depth-25*(x/119)**2+7*sin(5.9*u+t)+3*sin(10*u-2*t)
                        row.append((x,y,z))
                    towel.append(row)
                for j in (0,1,2,3,4):
                    self.patch(BRICK if j in (1,3) else OAT,towel[j:j+2] if j<4 else towel[j:],True)
                self.cord(FLAX,towel[0],2)
                self.split_panels.append((-1,slice(start_towel,len(self.p))))
            elif k==2:
                # Cut the whole basque in one piece. Sweep the two front
                # corners up into the closure for a clear stride, and let
                # the longer back skim the seat. The pouch hangs at the hip.
                def hem(t,a):
                    front=max(0,cos(a))
                    return (696 if female else 759)+front**2*34+front**14*91+11*sin(a)**2
                skirt=panel(SILK,.03,2*pi-.03,hem,4,THREAD,4)
                for side in (-1,1):
                    def point(i,j):
                        x,y,z=skirt[i][j if side==1 else -1-j]
                        return (x+side*1.8,y+1.7,z)
                    # The lozenges turn with the seam, echoing the buttons.
                    self.cord(GOLD,[point(i,2) for i in range(2,12)],1.5)
                    for j in (5,10):
                        self.cord(THREAD,[point(i,j+d) for i,d in
                                  ((3,0),(4,2),(5,0),(4,-2),(3,0))],1.8)
                        self.dot(GOLD,point(4,j),3.6)
            elif k==3:
                # Share the exact side seam, from the upper hip to the hem.
                # Only the front and rear slits have independent corners.
                for side in [-1,1]:
                    for back in (False,True):
                        def hem(t,a):
                            inner=t if (side==1) != back else 1-t
                            if female:
                                return 681+side*38+98*inner**2+38*(1-inner)**6
                            # Ease the point into a swept hem. Both halves
                            # reach the shared outseam with a level tangent.
                            q=(inner-.31)/.69
                            return 632+116*(q*q*(2-q*q) if q>0 else 2.8*q*q)+side*16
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
            back=k==1
            x=0 if back else 97
            sign=-1 if back else 1
            y=-130 if back else 83
            sash=[]
            for z,r,d in [(952,138,108),(947,144,111),(953,147,116),(965,142,113),
                          (971,138,112),(984,136,110),(992,130,106),(992,116,96)]:
                row=[]
                for a in np.linspace(-pi,pi,49):
                    twist=8*sin(a-.9)+5*cos(2*a)
                    wr=3*sin(.173*z+3*cos(a))
                    # Ease the sash over the side of the apron or brass
                    # edging where the low twist crosses the waist seam.
                    if k in (1,4):
                        ease=4 if k==1 else 6
                        wr+=ease*sin(a)**2*min(1,(992-z)/8,(z-946)/9)
                    row.append(((r+wr)*sin(a),-9+(d+wr)*cos(a),z+twist))
                sash.append(row)
            self.patch(c,sash,True,True)
            self.cord(FLAX,sash[2],1.7)
            for j in (-1,1):
                tail=[]
                for t in np.linspace(0,1,22):
                    row=[]
                    for u in np.linspace(-1,1,11):
                        drape=5*sin(6*u+3*t+j)+4*cos(2*u+4*t)
                        dx=(1-t)*(j*(36+13*sin(pi*t))+9*sin(6*t))+5*j
                        dy=11*sin(t*pi)+min(1,4*(1-t))*(23 if j<0 else -3)
                        row.append((x+dx+u*(21-7*t),y+sign*(dy+drape-8*j*u),
                                    966-(1-t)*((198 if back else 264)+32*j+11*u*j+6*abs(u))))
                    tail.append(row)
                self.patch(c,tail,sign>0)
                for edge in ('left','bottom','right'):self.piping(FLAX,tail,1.45,edge)
            # The ends tuck through a rolled centre, leaving two small ears.
            for j in (-1,1):
                ear=[[(x+j*(6+40*sin(pi*t)),y+sign*(8+11*cos(pi*t)+4*sin(3*u)),
                       966+16*t+u*13+7*sin(pi*t)+6*j) for u in np.linspace(-1,1,9)]
                     for t in np.linspace(0,1,13)]
                self.patch(c,ear,j==sign)
                self.piping(FLAX,ear,1.35,'right')
            knot=[[(x+15*sin(a)+7*t,y+sign*(9+16*cos(a)),968+18*t)
                  for a in np.linspace(-pi,pi,25)] for t in (-1,-.76,0,.81,1)]
            self.patch(c,knot,sign>0,True)
        self.drape_panel=slice(start,len(self.p))
        if k!=6:
            self.ring(HIDE,[(978,133,101,115),(983,134,103,115),(1015,120,98,101),(1020,117,95,96)],n=40)
            self.buckle(1,104,1001,51,32)
            for side in [-1,1]:
                self.dot(BRASS,(side*55,91,998),5)
        if k in (0,2,3,4):
            if k!=3:
                loop=[[(x+t,y+t*.62,z) for t in (-10,0,10)] for x,y,z in
                      [(-100,85,950),(-96,94,976),(-81,87,1005),(-73,81,1020),(-70,64,1022)]]
                self.patch(HIDE,loop,True)
                self.dot(BRASS,loop[2][1],4)
            if k==0 and female:
                self.ring(CHESTNUT,[(852,7,95,-81),(865,42,130,-45),(909,48,128,-32),(938,31,116,-58),
                                     (956,22,107,-64),(972,38,116,-57)],-106,24,3)
                self.ring(TAN,[(939,32,117,-54),(952,33,119,-52)],-106)
            elif k==2:self.bag(-112,901,32,72)
            elif k==3:self.bag(-100,840,53,140)
            elif k==4:self.bag(-108,889,41,87)
            else:self.bag(-100,868,44,108)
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
            # Turn the rim back against the paper. The closed base and
            # inner wall follow the same slant and thigh as the scroll.
            self.ring(TAN,[(800,.7,108.7,-107.3),(800,17,125,-91),(802,21,129,-87),
                           (805,22,130,-86),(816,22,130,-86),(819,20,128,-88),
                           (819,16,124,-92),(811,16,124,-92)],96,24)
            for z in (830,916):
                self.ring(CHESTNUT,[(z,19,127,-89),(z+3,23,131,-85),
                                   (z+20,23,131,-85),(z+22,18,126,-90)],96,20)
            for i in range(start,len(self.p)):
                x,y,z=self.p[i]
                self.p[i]=(x+.12*(966-z),y+.032*(966-z),z)
            self.hangers.append((1,slice(start,len(self.p))))
        if k==5:
            tongue=[[(x+t*w,y-t*w*.53,z) for t in np.linspace(-1,1,7)] for x,y,z,w in
                     [(137,72,824,1),(137,72,835,12),(130,84,892,13),(111,89,950,13),
                      (90,83,985,13),(84,83,1004,13),(76,67,1016,12)]]
            self.patch(HIDE,tongue,True)
            for edge in ('left','right'):self.piping(TAN,tongue,1.3,edge)
            for t in (.2,.5,.8):
                self.dot(LINING,(137-7*t,74+12*t,835+57*t),2.7)
            self.cord(CHESTNUT,[(69,100,993),(88,91,991),(106,78,989)],4.5)

    def trousers(self,side,top,bag):
        k,f=self.style,self.female
        x=89*side
        cloth=TROUSER[k]
        rows=[]
        gather=439 if k in (6,4) or (k==2 and not f) else top+11
        if k==1:
            self.ring(DARK if not f else OAT,[(68,43,51,60),(93,42,41,55),(153,43,40,51),
                                  (175,50,47,60)],x,24,1.2)
        if gather-top>30:
            self.ring(OAT if k==6 else cloth,[(top-18,44,39,51),(top+12,44,42,53),
                      (top+36,41,38,52),(gather-47,45,42,53),(gather+9,43,40,51)],x,32,.8)
        # Fold surplus cloth into a turned boot or a fitted knee band. A
        # different cut changes ease, not the size of the foot or the seat.
        profile=[(gather-12,40),(gather,43),(gather+11,45),(gather+20,51),
                 (gather+31,55),(gather+42,51),(gather+50,48),(gather+61,51)]
        profile.extend((z,r) for z,r in ((248,48),(292,52),(350,55),(396,53),(438,48),
                         (456,47),(471,52),(483,49),(498,52),(512,55),(523,51),(535,54),
                         (548,52),(572,58),(605,65),(651,70)) if z>gather+68)
        for z,r in profile:
            row=[]
            shin=max(0,1-abs(z-337)/127)
            knee=max(0,1-abs(z-510)/61)
            ankle=max(0,1-abs(z-gather-41)/44)
            ease=np.interp(z,[gather,gather+26,gather+63,580,651],[0,1,.81,.91,.68])
            for a in np.linspace(0,2*pi,33):
                u,v=sin(a),cos(a)
                grain=sin(6*a+.022*z+.3*side)+.58*cos(9*a-.015*z)
                fold=sin(.154*z+2.14*u+side*.55+.76*v)
                # Cut a smooth envelope first. All gathering adds cloth
                # outside the leg, with a soft diagonal roll above the boot.
                base=np.interp(z-gather,[-12,0,14,34,57,76],[40,43,47,49,49,48])
                radius=max(base,r-3) if z<gather+76 else r
                crests=(.5+.5*fold)**1.7
                slack=(.86+.37*ease)*grain
                slack+=(5.3*ankle+(4.1-1.2*v)*knee)*crests
                slack+=ankle*(2.1+1.6*cos(.098*z+3*u))*(1-.36*v)
                depth=radius+bag*.75*ease+.77*slack
                radius+=bag*ease+slack
                row.append([side*(89-4*shin+radius*u),depth*v-9-8*shin+8*knee+6*sin(z*.012),
                            z+(9*knee+6*ankle)*sin(a+side*.45)+1.15*grain])
            rows.append(row)
        # Keep the saddle common to all seven interchangeable waist cuts.
        for z,r,fold in ((695,75+bag*.46,2),(750,79+bag*.22,1.5),(786,78,1)):
            row=[]
            for a in np.linspace(0,pi*2,33):
                radius=r+fold*(sin(a*8+z*.032)+.6*cos(a*5-z*.053))
                row.append([side*(89+radius*sin(a)),radius*1.02*cos(a)-9+6*sin(z*.012),
                            z+fold*(2*sin(a*2+z*.013)+.8*cos(a*3))])
            rows.append(row)
        return rows

    def boot_last(self,side,boot,shoe):
        """One continuous upper from the welt to the lining. Return a
        sampler so laces, guards and straps follow the instep and calf."""
        x=89*side
        profile=[(3,2,38,-34),(3,47,146,65),(6,52,151,68),(15,54,153,70),
                 (18,54,153,70),(19,55,154,71),(23,54,153,70),(25,52,150,68),
                 (29,52,150,68),(42,52,148,66),(55,51,141,64),(63,49,128,63),
                 (72,47,105,61),(78,47,88,60)]
        profile.extend(row for row in [(88,45,67,60),(98,43,57,60),(110,41,46,59),
                       (121,45,47,62),(130,42,38,59),(143,40,35,56),(157,43,37,57),
                       (172,41,35,55),(195,44,36,58),(240,48,41,63),(292,52,44,66),
                       (341,54,46,68)] if row[0]<boot-5)
        if boot<150:
            profile.append((boot,46,69 if boot<95 else 51,60))
        else:
            profile.append((boot,49 if boot<170 else 54,43 if boot<170 else 46,66))
        h,r,y,b=profile[-1]
        upper=np.array(profile)
        profile.extend([(h+4,r+2,y+2,b+2),(h+8,r-1,y-1,b-1),
                        (h+8,r-8,y-9,b-9),(h-17,r-9,y-9,b-10)])
        def point(z,r,front,back,a,lift=0):
            fold=max(0,1-abs(z-139)/64)
            depth=lift+fold*(1.72*sin(.18*z+2*sin(a))+1.18*cos(6*a+.02*z))
            u,v=sin(a),cos(a)
            arch=8*max(0,1-z/26)*max(0,1-abs(v+.19)/.47)
            return (x+side*(r+depth)*u,(front-back)/2+((front+back)/2+depth)*v,
                    z+5*fold*u+arch)
        last=[[point(*spec,a) for a in np.linspace(0,2*pi,33)] for spec in profile]
        self.patch(LINING,last[:5],side>0,True)
        self.patch(CHESTNUT,last[4:8],side>0,True)
        self.patch(shoe,last[7:],side>0,True)
        def leather(z,a,offset):
            return point(z,*blend(upper,z),a,offset)
        # The counter returns to the welt on both sides of the heel.
        for d in (-1,1):
            self.cord(shoe,[leather(26+(min(boot-6,88)-26)*t,pi+d*(1.05-.43*t),1.2)
                            for t in np.linspace(0,1,10)],1.24,5)
        # Raised seam over the rounded toe and along the counter.
        self.cord(CHESTNUT,[leather(47+20*cos(a),a,1.6) for a in np.linspace(-1.42,1.42,25)],1.65)
        self.cord(CHESTNUT,[leather(z,pi,1) for z in np.linspace(26,boot,15)],1.85)
        return leather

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
            bag=[10,15,0 if f else 11,7,6,2 if f else 9,15,5 if f else 8,0 if f else 5][k]
            rows=self.trousers(side,top,bag)
            # Run the front of each thigh into half the pelvis. Spread
            # the two inner arcs into a single inseam gradually, instead of
            # stretching one short ring sideways across the whole seat.
            saddle=[(side*158*sin(a),-11+94*cos(a),842-28*sin(a))
                    for a in np.linspace(0,pi,17)]
            saddle.extend([(0,-94*cos(a)-11,842-47*sin(a))
                           for a in np.linspace(0,pi,17)[1:]])
            for row in rows:
                for j,p in enumerate(row):
                    z=p[2]
                    if z<665:continue
                    a=j*pi/16
                    t=np.clip((z-665)/143,0,1)
                    t=t*t*(3-2*t)
                    # Preserve the side seam, let the inner leg round
                    # into the crotch, and keep the outer face convex.
                    q=sin(a)
                    depth=-11+cos(a)*94
                    hip_x=side*158*q if j<=16 else side*11*(1+q)
                    p[0]+=(hip_x-p[0])*t*.76
                    p[1]+=(depth-p[1])*t
                    p[2]+=t*(9-11*abs(q))
            # A closed loop shares its last vertex with the first.
            for row in rows:row[-1]=row[0]
            saddle[-1]=saddle[0]
            rows.append(saddle)
            ix=len(self.p)
            self.patch(cloth,rows,side==1,True)
            join=ix+(len(rows)-1)*33
            high=[saddle[:17]]
            for z,r,y,b in ((867,154,84,109),(896,147,84,111),(947,124,81,100),(986,111,77,89),(1015,99,77,80)):
                high.append([(side*r*sin(a),(y-b)/2+(y+b)/2*cos(a),z) for a in np.linspace(0,pi,17)])
            seam.append((join,len(self.p)))
            self.seams.extend((join+i,len(self.p)+i) for i in range(17))
            upper=len(self.p)
            self.patch(cloth,high,side==1)
            # The bolt runs continuously from the shin to the belt. Starting
            # a new UV chart at the saddle bakes a dark cuff around the hip.
            bottom=min(p[2] for p in rows[0])
            for idx in range(ix,len(self.p)):
                j=(idx-upper)%17 if idx>=upper else (idx-ix)%33
                u=.078+.844*j/32
                v=.092+.816*(self.p[idx][2]-bottom)/(1020-bottom)
                self.uv[idx]=((cloth%GRID+u)/GRID,1-(cloth//GRID+1-v)/GRID)
            self.cord(cloth,[row[8] for row in rows[2:]+high[1:]],1.8)
            if k>=len(SETS):
                self.shoes(side,x,top,shoe)
                continue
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
                self.patch(MOSS,patch,side>0)
                for edge in ('top','bottom','left','right'):self.piping(THREAD,patch,1.9,edge)
            boot=top if k!=1 else 84 if f else 105
            leather_point=self.boot_last(side,boot,shoe)
            if k in (1,2,5):
                strap=[[leather_point(z,a,h) for a in np.linspace(0,2*pi,33)]
                       for z,h in ((71,0),(73,3),(83,3),(85,0))]
                self.patch(CHESTNUT,strap,side>0,True)
            if k in (0,2,3,6):
                def turn(a):
                    if f:return 36*sin(a+.75) if k in (0,3) else 10*cos(3*a)
                    return 10*sin(a*2)+5*cos(a-.3)
                def rim(z,r,t):
                    for a in np.linspace(0,2*pi,33):
                        # Open the turned-over leather above the instep.
                        angle=a+(.12*t*(1-a/pi) if k==3 else 0)
                        roll=(1.3*sin(5*angle+.7*t)+1.6*cos(3*angle))*t
                        yield (x+side*(r+roll)*sin(angle),-10+(r+roll)*cos(angle),z+turn(angle)*t)
                cuff=[list(rim(z,r,t)) for z,r,t in
                      [(top-55,54,.93),(top-62,58,.98),(top-62,63,1),(top-58,65,.98),
                       (top-53,65,.94),(top-39,63,.75),(top-19,61,.52),(top,62,.22),
                       (top+6,60,.18),(top+9,56,.16),(top+8,48,.15),(top-6,47,.18)]]
                self.patch(shoe,cuff,side>0,k!=3)
                if k==3:
                    for edge in ('left','right'):self.piping(TAN,cuff,2,edge)
                self.cord(TAN,cuff[4],2)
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
                    for z in (79,99,119):
                        for t in (-1,1):
                            self.cord(HIDE,[leather_point(z+13*v,t*(.48-.96*v),
                                                         1+5*sin(pi*v)) for v in np.linspace(0,1,9)],2.35)
                else:
                    self.buckle(x,95,80,32 if not f else 24,15)
            if k==4:
                for z in (125,308,475):
                    surface=trouser_point if z>boot else leather_point
                    strap=[[surface(z+dz,a,5 if dz in (3,18) else 2) for a in np.linspace(0,2*pi,33)]
                           for dz in (0,3,18,21)]
                    self.patch(CHESTNUT,strap,side>0,True)
                for z,h in ((115,245),(438,99)):
                    rows=[]
                    for t in (0,.05,.14,.3,.5,.7,.86,.95,1):
                        row=[]
                        for a in np.linspace(-1,1,25):
                            level=z+t*h+a*a*(20 if h>150 else 17)*(1-t*2)
                            crown=(1-a*a)*(7+8*sin(pi*t))
                            surface=leather_point if h>150 else trouser_point
                            row.append(surface(level,a*(.97+.36*sin(pi*t)),5+crown-3*a**6))
                        rows.append(row)
                    self.patch(IRON if h>150 else SLATE,rows,side>0)
                    for edge in ('bottom','top','left','right'):self.piping(BRASS,rows,3,edge)
                    self.cord(GOLD,[row[12] for row in rows],2)
        (a,c),(b,d)=seam
        self.seams.extend((a+i,b+i) for i in range(16,33))
        self.seams.extend((c+j,d+j) for j in range(102) if j%17 in (0,16))

    def hat(self):
        k,f=self.style,self.female
        c=[FLEECE,STRAW,KNIT][k]
        # Fit the inside turn to the temples. The loose crown and the
        # sun brim can then keep their own width, tilt and asymmetry.
        z=1458 if f else 1461
        def brim(col,profile,ripple=0):
            rows=[]
            for h,r,offset in profile:
                row=[]
                for a in np.linspace(-pi,pi,65):
                    tilt=-.107*r*sin(a) if not k else .02*r*sin(a)
                    # Gather the knitted crown and pinch the felt above
                    # the band. Taper the creases before the top button.
                    crease=ripple*min(r/90,1)*min(1,abs(h)/29)
                    if k==1 and r<=105 and h<40:crease=0
                    pinch=crease*(.49*sin(7*a+.016*h)+.33*cos(5*a-.01*h))
                    # Bring the inside edge in under the band and tip the
                    # oval forward to follow the forehead.
                    facing=np.clip((98-r)/10,0,1) if abs(h)<17 else 0
                    height=z+h+tilt+r*.12*cos(a)+crease*(.62*cos(3*a+.4)+.38*sin(5*a+.28))
                    if k==1 and h>=45:
                        # The narrow brim keeps its forward pitch. Ease the
                        # crown back to level above the fitted hair volume.
                        height=max(height,1550-40*(min(r+pinch,91)/91)**6)
                    row.append(((r+pinch)*sin(a)+offset,(1.095*r+pinch)*cos(a)-16+3*facing,
                                height))

                rows.append(row)
            self.patch(col,rows,True,True)
            return rows
        if k==0:
            brim(HIDE,[(3,88,0),(0,93,0),(1,97,0),(5,99,0),(21,99,0)])
            brim(TAN,[(5,100,0),(8,100,0)])
            crown=brim(c,[(16,98,0),(19,110,6),(28,123,10),(39,132,14),
                         (58,127,19),(78,109,20),(90,83,17),(99,42,13),(102,1,9)],8+f*2)
            self.cord(c,crown[3],1.9)
            for i in (5,19,33,47):
                self.cord(c,[row[i] for row in crown[3:]],1.65)
            self.dot(c,(9,-16,z+102),6.2)
        elif k==1:
            # Keep the inside turn against the temples. Give the crown
            # rounded shoulders and a shallow dish above the ribbon.
            w=141 if f else 146
            straw=brim(c,[(-4,88,0),(-7,98,0),(-6,119,0),(-9,131,0),(-16,w-4,0),
                          (-15,w,0),(-12,w,0),(-10,w-4,0),(-4,131,0),(-1,119,0),
                          (0,99,0),(31,97,0),(57,95,0),(79,91,0),(93,76,0),
                          (98,54,0),(95,19,0),(94,1,0)],3.8)
            for j in (5,7,8,9,13):self.cord(c,straw[j],2.15 if j==5 else 1.5)
            brim(RIBBON,[(3,97,0),(4,101,0),(25,100,0),(27,96,0)])
            for h,r in ((4,101),(22,100)):
                brim(FLAX,[(h,r-1,0),(h+.6,r+1,0),(h+2.4,r+1,0),(h+3,r-1,0)])
        else:
            s=-1 if f else 1
            # Cross sections turn with the hanging tip, perpendicular to
            # its centre line, so the tip does not fold back through itself.
            brim(OAT,[(-5,88,0),(-8,95,0),(-6,101,0),(2,105,0),(17,106,0),(26,103,0),(28,98,0)])
            hood=[]
            for x,h,r,angle in [(0,8,99,0),(0,32,104,.06),(3,59,106,.17),
                           (16,82,101,.42),(42,95,78,.77),(73,97,58,1.24),
                           (103,90,42,1.87),(127,72,33,2.31),(142,50,26,2.68),
                           (154,23,18,2.92),(162,-31+f*29,8,3.12)]:
                row=[]
                for a in np.linspace(-pi,pi,57):
                    q=r*(1+.036*sin(9*a+.02*h)+.016*cos(12*a))
                    row.append((x*s+q*sin(a)*cos(angle),1.09*q*cos(a)-16,
                                z+h-s*q*sin(a)*sin(angle)+.12*q*cos(a)))
                hood.append(row)
            self.patch(c,hood,True,True)
            self.dot(FLAX,(s*162,-18,z-40+28*f),11)
            self.ring(OAT,[(z-91+28*f,18,1,35),(z-47+28*f,8,-11,23)],162*s,18,2)
        if f and k!=2:
            col=RIBBON if k else CHESTNUT
            # Knot on the band, not on the outer edge of the crown. The
            # straw bow rests on the brim, the felt bow trails over hair.
            y=-137 if k else -128
            h=z+4 if k else z
            for t in (-1,1):
                bow=[]
                for u in np.linspace(0,pi,17):
                    reach=46*sin(u)
                    bow.append([(t*reach,y-9*sin(2*u)+reach*.13,
                              h+reach*.09+edge*(6+6*sin(u))) for edge in (-1,1)])
                self.patch(col,bow,t<0)
                for edge in ('left','right'):self.piping(col,bow,1.7,edge)
                tail=[]
                for u in np.linspace(0,1,10):
                    fall=12*sin(u*pi/2)+6*u if k else 74*u
                    back=26*u if k else 43*sin(u*pi/2)
                    tail.append([(t*(5+26*u+edge*8),y-7-back,h-fall+edge*u*(1.8 if k else 4)) for edge in (-1,1)])
                self.patch(col,tail,t<0)
                for edge in ('left','right','top'):self.piping(col,tail,1.5,edge)
            self.dot(col,(0,y-4,h),12)

    def pass_mantle(self):
        """Waxed rain poncho. Every course is closed from centre back to
        centre back. Raising the sides leaves an exit for each forearm."""
        from scipy.interpolate import PchipInterpolator
        # The raised back rests against the folded hood. Leave room for
        # the strap across the chest and the upper edge of the pauldrons.
        profile=PchipInterpolator(np.arange(8),[
            # half span, front and rear depths from the axis, height
            (65,78,66,1329), (95,95,79,1319), (125,111,94,1310),
            (151,126,106,1299), (176,139,111,1280),
            (197,152,114,1248), (211,160,111,1200), (224,153,109,1140)])
        a=np.linspace(-pi,pi,145)
        s,c=np.sin(a),np.cos(a)
        front=np.maximum(c,0)
        # The opening crosses the top of the wrist, then falls behind
        # the hand. Neither edge projects out past the supporting sleeve.
        hem=PchipInterpolator([0,15,30,40,50,62,75,90,105,120,150,180],
            [635,639,666,746,819,849,835,804,707,600,502,472])(abs(np.degrees(a)))
        hem+=np.where(abs(s)>.85,3,8)*np.cos(10*a+.51)+4*np.sin(17*a-.82)+6*self.female
        rows=[]
        for k in np.r_[np.linspace(0,7,29),np.linspace(7,14,29)[1:]]:
            w,depth,rear,z=profile(min(k,7))
            t=min(1,k/7)
            hang=max(0,k/7-1)
            z=z+(hem-z)*hang-front**2*(33*(1-t)+30*sin(pi*t))
            z+=5*s**3*np.sin(2*a+.6)*sin(pi*t)
            w+=hang*(52-8*hang**6*s**6)
            depth+=18*self.female*t*t*(1-hang)**4
            rear+=hang*22
            # Let the folds collect between the trunk and the lower arm.
            # Keep only a little fullness over the wrist itself.
            v=a+.045*np.sin(3*a+1.3*hang)+.023*hang
            fullness=(.46*t*t+.54*hang)*(.3+.7*(1-front**6))*(1-.71*s**8)
            fold=fullness*(11*np.cos(12*v+.5)+6*np.sin(17*v-.55)+3*np.cos(23*v+.1))
            x=(w+fold)*s+7*s**5*t*t
            y=-22+(np.where(c>0,depth,rear)*(1+.26*t*s*s)+fold)*c
            y+=5*front**3*np.sin(pi*t)
            y-=8*np.minimum(c,0)**6*sin(pi*t)
            # Local ease over the map case and pouch. Below the belt
            # the cloth falls from their front edges towards the knees.
            bag=np.exp(-((abs(x)-92)/68)**4)
            over=np.interp(z,[600,770,850,975,1030,1140],[.23,.79,1,1,.70,0])
            centre=19*np.exp(-(x/48)**2-((z-721)/94)**2)
            y+=np.where(c>0,over*(3+22*bag)+centre,0)
            y-=np.where(c<0,14*hang**.68*np.exp(-(x/105)**4),0)
            # Drop the binding towards the cuff, allowing for the forward
            # swing as the relaxed arm bends at the elbow.
            y-=np.clip((abs(x)-153)/85,0,1)*hang*40*np.clip(c*2,0,1)
            rows.append(np.column_stack((x,y,z)))
        cape=np.asarray(rows)
        self.draped_patch(TEAL,cape,8,loop=True)
        # Turn a bias strip around the actual hem. The topstitch and
        # embroidered sprigs use the same draped coordinates as the cloth.
        edge=cape[-1]
        normal=np.column_stack((s,c,np.zeros_like(c)))
        binding=[edge,edge-2*normal+[0,0,-1],edge-4*normal+[0,0,1],
                 edge-5*normal+[0,0,10]]
        self.patch(OAT,binding,False,True)
        self.cord(OAT,edge,3.1,7)
        self.cord(FLAX,.54*edge+.46*cape[-2],1.23)
        for side in (-1,1):
            def point(i,j):
                return cape[-1-i,72+side*(20+j)]+[side*1.2,1.2,0]
            self.cord(FLAX,[point(i,0) for i in range(1,8)],1.38)
            for i,d in ((1,-1),(2,1),(4,-1),(5,1)):
                self.cord(FLAX,[point(i,0),point(i+1,d),point(i+2,d),
                                point(i+1,0)],1.3,5)
        depth_at=self.front_depth()
        self.rain_fastening(depth_at)
        # Leave a small opening for the top of the button stand.
        throat=np.roll(cape[0,:-1],-(len(s)//2),axis=0)
        self.hood(throat[-3:2:-1],depth_at)
        self.train=slice(0,len(self.p))

    def hood(self,neck,depth_at):
        """Lay back a two-piece hood. Trace the fabric from the nape to
        the crown, back over the front fold and down inside the opening."""
        from scipy.interpolate import PchipInterpolator
        u=np.linspace(-1,1,len(neck))
        # The 182 mm head needs ease on both sides. Allow 320 mm from
        # nape over crown to brow before the facing turns back inside.
        half=91+22
        def rail(points):
            # Along half the opening, from centre back to the throat.
            at=[0,.19,.36,.53,.68,.82,1]
            r=PchipInterpolator(at,points)(abs(u))
            r[:,0]*=np.sign(u)*half/113
            r[:,1]+=3.1*np.sin(3*pi*u)*(1-u*u)
            r[:,2]+=5.8*np.sin(2*pi*u)*(1-u*u)
            return r
        # Spread the gussets over the shoulders. The bias-cut crown
        # comes to rest between the blades, with its tip turned under.
        seat=rail([(0,-165,1222),(49,-155,1240),(88,-125,1279),
                   (111,-78,1309),(101,-12,1325),(62,43,1315),(10,63,1295)])
        crown=rail([(0,-188,1037),(68,-179,1094),(115,-151,1192),
                    (136,-86,1285),(121,-14,1318),(84,49,1308),(12,78,1292)])
        fold=rail([(0,-212,1061),(72,-202,1125),(121,-167,1211),
                   (139,-91,1293),(122,-10,1330),(84,54,1312),(13,80,1297)])
        rim=rail([(0,-226,1176),(77,-198,1226),(121,-150,1274),
                  (131,-81,1321),(114,5,1335),(79,61,1325),(13,81,1299)])
        lip=rail([(0,-220,1206),(75,-194,1256),(113,-146,1300),
                  (119,-78,1346),(100,4,1356),(71,55,1345),(9,72,1310)])
        inside=rail([(0,-209,1202),(70,-185,1251),(106,-143,1297),
                     (112,-78,1343),(92,3,1353),(65,50,1340),(9,67,1308)])
        hollow=rail([(0,-176,1130),(57,-169,1180),(95,-133,1251),
                     (113,-82,1318),(87,-4,1334),(59,43,1322),(9,64,1300)])
        # Set the collapsed hood down against the back, with a shallower
        # air gap near the crown than at the folded opening.
        for line in (seat,crown,fold,rim,lip,inside,hollow):
            line[:,1]+=np.interp(line[:,1],[-215,-180,-150,-99],[39,29,15,0])
            line[:,1]+=np.clip((1155-line[:,2])/100,0,1)*13
        # The hood slips a little to one side under its own weight.
        # Keep the casing the same width through the diagonal turn.
        for line in (rim,lip,inside):
            line[:,0]+=19*(1-u*u)**3
            line[:,2]-=31*np.sin(2*pi*u)*(1-u*u)**2
        for line in (crown,fold):
            line[:,0]-=14*(1-u*u)**3
            line[:,2]-=18*np.sin(2*pi*u)*(1-u*u)**2
        def span(points,steps):
            # Roll a single sheet round each turn without faceting the lip.
            at=np.r_[0,np.cumsum(steps)]
            return PchipInterpolator(at,points)(np.arange(at[-1]+1))
        shell=span([neck,seat,crown,fold,rim],[7,8,4,8])
        for t,row in zip(np.linspace(0,1,9),shell[-9:]):
            row[:,1]+=sin(pi*t)*(1-u*u)*(10*np.cos(5*pi*u+t)-13)
            row[:,2]+=sin(pi*t)*(1-u*u)*7*np.sin(4*pi*u+t)
        self.draped_patch(TEAL,shell,12)
        self.cord(TEAL,shell[:,len(u)//2],1.45)
        facing=span([rim,lip,inside],[5,3])
        self.patch(OAT,facing)
        self.cord(FLAX,facing[1],1.15)
        self.cord(OAT,facing[5],1.83)
        # The lining doubles back above the shoulder, so the hollow
        # cannot slice diagonally through the yoke or the collar beneath.
        hollow[:,1]-=14*(1-u*u)
        hollow[:,2]+=43*(1-u*u)**3
        facing_back=seat.copy()
        facing_back[:,1]-=14*(1-u*u)**2
        facing_back[:,2]+=16*(1-u*u)
        lining=span([inside,hollow,facing_back,neck+[0,0,2]],[5,6,7])
        self.draped_patch(TEAL,lining,12)
        self.cord(TEAL,lining[-3],1.71)
        for j in (0,-1):
            self.cord(TEAL,shell[:,j],1.53)
            self.cord(OAT,facing[:,j],1.75)

        for j,side in ((7,-1),(-8,1)):
            # Eyelet through the facing. A doubled drawcord slips through
            # a short wooden keeper before falling onto the chest.
            p=facing[2,j]+[0,1.8,0]
            self.cord(BRASS,[p+[5*cos(a),0,5*sin(a)] for a in np.linspace(0,2*pi,17)],1.9)
            self.dot(LINING,p,3.5)
            loop=[p]
            for dx,dz in ((2,10),(6,23),(14,39),(16,53),(12,60),(6,62),
                          (0,60),(-4,55),(-4,45),(-2,28),(-1,12)):
                x=p[0]+side*dx
                z=p[2]-dz
                y=max(p[1]+7,depth_at(x,min(1290,z))+7)
                loop.append([x,y,z])
            self.cord(OAT,loop+[p],2.03)
            self.dot(BRICK,loop[1],5.3,1.55)
            self.cord(FLAX,[np.asarray(loop[1])+[i,4.5,0] for i in (-5,5)],1.35)

    def rain_fastening(self,depth):
        """Cut both the short placket and the hand warmer against the
        sewn front. The bottom of the fly is secured above the pocket."""
        def at(x,z,h=0):
            return np.array([x,depth(x,z)+h,z])
        fly=[[at(u*12,z+6*u*u,2.7+1.15*abs(u)) for u in np.linspace(-1,1,9)]
             for z in np.linspace(1080,1289,35)]
        self.patch(TEAL,fly,True)
        self.cord(FLAX,fly[0],1.35)
        for k in (0,-1):
            self.cord(FLAX,[r[k] for r in fly],1.59)
        self.cord(DARK,[r[4] for r in fly],2.02)
        for z in (1120,1185,1246):
            for side in (-1,1):
                base=[[at(side*(25+u*11),z+t*(9-4*u*u),3)
                       for u in np.linspace(-1,1,7)] for t in (-1,-.5,0,.5,1)]
                self.patch(DARK,base,side>0)
                self.dot(BRASS,at(side*28,z,5),4.1)
            # Fold the short tabs through the two ends of the clasp.
            self.cord(BRASS,[at(x,z+h,8) for x,h in [
                (-24,0),(-18,4),(-7,4),(2,1),(11,5),(18,4),
                (23,0),(18,-4),(11,-5),(2,-1),(-7,-4),(-18,-4),(-24,0)]],2.12)
            self.dot(GOLD,at(2,z,9),4.6)
        bag=[]
        for t in np.linspace(0,1,19):
            w=126-56*max(0,t-.26)/.74
            bag.append([at(w*u,826+t*180+8*u*u+5*t*u*u,
                           3.8+6.5*sin(pi*t)*(1-u*u)+3*t*u*u)
                        for u in np.linspace(-1,1,31)])
        self.patch(TEAL,bag,True)
        for seam in (bag[0],bag[-1]):
            self.cord(TEAL,seam,2.26)
        for i,side in ((0,-1),(-1,1)):
            line=np.array([r[i] for r in bag])
            self.cord(TEAL,line[:6],1.95)
            flap=[[at(x+side*12*u,z+4*u,7.4+2*u) for u in (-.3,0,.6,1)]
                  for x,_,z in line[5:]]
            self.patch(TEAL,flap,side>0)
            self.cord(DARK,[r[0] for r in flap],1.91)
            self.cord(TEAL,[r[-1] for r in flap],1.83)
            for row in (flap[0],flap[-1]):
                self.cord(FLAX,row,1.28)

    def ember_train(self,yoke):
        """Sew the long bias cut into the lower edge of the short mantle.
        Follow the outside of the left sleeve, leaving the hand free."""
        from scipy.interpolate import PchipInterpolator
        # Match every stitch on the upper seam from the opposite blade
        # to the front of the covered arm. The low point is behind it.
        yoke=np.asarray(yoke)
        j=np.arange(len(yoke))
        hem=PchipInterpolator([0,4,8,12,16,19,23,26,29,32,35,39],[
            (-96,-136,1017),(-61,-158,918),(-6,-176,811),(74,-183,729),
            (156,-180,678),(216,-158,660),(270,-112,698),(291,-74,754),
            (293,-28,809),(273,19,851),(226,49,874),(170,62,907)])(j)
        rows=[]
        for t in np.linspace(0,1,33):
            r=(1-t)*yoke+t*hem
            # Release small gathers down the back. The forearm supports
            # the front corner, with the binding turning in by the wrist.
            back=np.clip((25-j)/7,0,1)
            r[:,1]-=back*(11*sin(pi*t)+t**.7*(10*np.cos(j*1.37+.8*t)+4*np.sin(j*2.25)))
            r[:,0]+=sin(pi*t)*(4*np.exp(-((j-27)/5)**2)+5*np.exp(-((j-39)/3)**2))
            r[:,1]+=sin(pi*t)*7*np.exp(-((j-36)/1.6)**2)
            r[:,2]-=t*6*np.sin(j*1.22)*back
            rows.append(r)
        return np.array(rows)

    def cape(self):
        k,f=self.style,self.female
        self.arm_drop=71
        if k==1:
            self.pass_mantle()
            return
        col=(FLEECE,TEAL,RUST,TEAL)[k]

        # The long panel takes the place of the turned hem between
        # these stitches. A third layer there would be a non-manifold seam.
        shoulder_seam=slice(31,71)
        def bind(rows,under=False,joined=False):
            # The facing turns under the cut. Skip the buried end of the
            # seam where the long panel tucks beneath the shoulder piece.
            for edge in ('left','right'):
                self.piping(FLAX,rows[3:] if under else rows,2.6,edge)
            edge=np.array(rows[-1])
            exposed=(edge[:shoulder_seam.start+1],edge[shoulder_seam.stop-1:]) if joined else (edge,)
            for e in exposed:
                self.patch(col,[e,e*(.988,.985,1)+(0,0,1),e*(.98,.976,1)+(0,0,8)],True)
            self.piping(FLAX,rows,3.3,'top')
            line=edge*.58+np.array(rows[-2])*.42
            self.cord(THREAD,line,1.25)

        if k==3:
            # A single breadth of cloth from the upper back to the hem.
            # Open the pleats from the shoulder blades, clearing the belt
            # and the back of each thigh.
            start=len(self.p)
            train=[]
            for t in np.linspace(0,1,39):
                row=[]
                for u in np.linspace(-1,1,65):
                    bottom=411+92*u**4+7*cos(4*pi*u)+17*f
                    z=1266+(bottom-1266)*t
                    width=np.interp(z,[400,668,846,1000,1120,1266],[258,219,192,173,166,124])
                    x=u*width
                    rear=np.interp(z,[400,670,790,899,1020,1150,1266],[196,185,178,163,132,123,110])
                    rear+=17*sin(pi*t)
                    roll=8*sin(12*u+1.5*t)+5*cos(19*u-2*t)+3*cos(29*u+.7*t)
                    y=-rear+(.42+.58*t)*roll+u*u*(24+21*u**4)
                    row.append((x,y,z))
                train.append(row)
            self.patch(col,train,True)
            bind(train,True)
            # Inside border and two woven corner motifs follow the
            # actual folds, even when the hem is in motion.
            self.cord(FLAX,train[-2],1.7)
            for side in (-1,1):
                def stitch(i,j):
                    return np.asarray(train[-i][32+side*(23+j)])+(0,-1,0)
                for d in (2,4):
                    self.cord(THREAD,[stitch(i,j) for i,j in
                        ((6-d,0),(6,d),(6+d,0),(6,-d),(6-d,0))],1.7)
            self.train=slice(start,len(self.p))

        # The opening at the base of the neck widens quickly across the
        # clavicles. Turn down over the deltoid before adding any fullness
        # to the hem. Front and back need different lengths and depths.
        high=f
        for outer in ([False,True] if k==0 else [True]):
            rows=[]
            for t in np.linspace(0,1,25):
                row=[]
                span=(0,.125,.25,.375,.5,.625,.75,.875,1)
                w=np.interp(t,span,[57,94,128,152,172,188,199,208,215])
                front=np.interp(t,span,[57,75,91,109,124,139,147,154,157])
                rear=np.interp(t,span,[57,68,81,91,101,108,115,120,124])
                shoulder=np.interp(t,span,[1314,1308,1300,1295 if high else 1281,
                                           1274 if high else 1261,1244,1212,1181,1150])
                for u in np.linspace(-1,1,89):
                    gap=.25+.15*t+.49*t**3
                    if k==3:gap=.28+.8*t**3
                    a=u*(pi-gap)
                    if k==2:
                        # The back comes round the right shoulder OVER
                        # the front. Cut a full turn plus an overlap on
                        # both edges, right down from the neck to the hem.
                        a=u*(pi+.29)+.80-.28*t
                    s,c=sin(a),cos(a)
                    face=max(0,-c)
                    end=(1160 if outer else 1070)+30*face-40*max(0,c)
                    if k==2:end=1148-82*s-17*c
                    if k==3:end=1180+28*face-40*max(0,c)
                    end+=10*cos(6*a+.54)+8*f
                    drop=(1150-end)*t**3.45
                    z=shoulder-(11+36*sin(pi*t))*face**2-drop
                    # A double mantle has a narrow stepped edge. Keep the
                    # upper layer clear of the lower one along the whole arc.
                    ease=0 if outer else -6
                    fold=t*t*(5*cos(10*a+1.2*t)+2*sin(15*a-2*t))
                    x=(w+ease+fold+drop*.29)*s
                    depth=front if c<0 else rear
                    y=-23-c*(depth+ease+fold+max(0,drop)*.12)
                    z+=ease*(1-t)
                    if k==2:
                        overlap=np.clip((-u-.69)/.13,0,1)
                        overlap*=overlap*(3-2*overlap)
                        x+=7*overlap*s
                        y+=face*(9*sin(pi*t)*face+9*overlap)
                        z+=overlap*(9-6*t)+4*face**2
                        # Clear the standing shirt collar at the nape and
                        # the high button line below the brooch.
                        neck=max(0,1-2.1*t)
                        x+=6*neck*s
                        y-=13*neck*max(c,0)
                        y+=11*f*face**4*t**2
                    # Make room locally for the raised leather pauldron
                    # and the high scarf on the expedition jacket.
                    if k==3 and not f:
                        padding=max(0,s)**3*sin(pi*t)**2
                        # The rear rim of this pad swings back with the
                        # arm. Leave ease over that quadrant of the blade.
                        blade=max(0,sin(2*a))**3*max(0,s)*sin(pi*t*.84)**2
                        z+=19*padding+7*blade
                        x+=9*padding+5*blade
                        y-=14*blade
                    row.append((x,y,z))
                rows.append(row)
            if k==2:
                self.draped_patch(col,rows,8,flip=True)
            else:
                self.patch(col,rows,True)
            bind(rows,joined=k==2)
        self.cord(FLAX,rows[0],3.2)
        if k==2:
            start=len(self.p)
            train=self.ember_train(rows[-1][shoulder_seam])
            self.draped_patch(col,train,6,flip=True)
            bind(train)
            self.train=slice(start,len(self.p))
        if k==3:
            # The train is caught into the nape under the short mantle.
            # Four gathers ease into each interval of the neck binding.
            nape=np.asarray(rows[0][36:53])
            head=np.column_stack([np.interp(np.linspace(0,16,65),np.arange(17),v)
                                  for v in nape.T])
            join=[head]
            for t in (.16,.28,.44,.68,.85,1):
                r=head*(1-t)+np.asarray(train[0])*t
                r[:,1]-=(10+2.8*np.cos(np.linspace(-4*pi,4*pi,65)))*sin(pi*t)
                join.append(r)
            self.patch(col,join,True)
            self.cord(col,join[1],2.2)
            self.cord(col,join[-1],1.71)

        if k==2:
            # Set the pin through the doubled cloth. Its rim follows
            # the shoulder slope instead of spanning an open strap.
            cloth=np.asarray(rows)
            self.cord(THREAD,cloth[:,1],1.35)
            pivot=cloth[10,3]
            across=cloth[10,2]-cloth[10,4]
            across/=np.linalg.norm(across)
            normal=np.cross(cloth[9,3]-cloth[11,3],across)
            normal/=np.linalg.norm(normal)
            up=np.cross(across,normal)
            def ring(r,h):
                return [pivot+normal*h+r*(cos(a)*across+sin(a)*up)
                        for a in np.linspace(0,2*pi,33)]
            self.patch(BRASS,[ring(12,-5),ring(17,1),ring(17,4),ring(13,6),ring(1,7)],True,True)
            self.cord(GOLD,ring(14,5),1.65)
            self.dot(GOLD,pivot+normal*7,5)
            return

        # Anchor the brooch to the two front seams. A bridge and low
        # embossed bosses stay against the cloth as the opening changes.
        ends=np.array([[r[0],r[-1]] for r in rows[7:12]])
        strap=[]
        for l,r in ends:
            strap.append([l+u*(r-l)+(0,4+4*sin(pi*u),0) for u in np.linspace(-.21,1.21,17)])
        self.patch(col,strap,False)
        for path in (strap[0],strap[-1]):self.cord(THREAD,path,1.9)
        delta=ends[2,1]-ends[2,0]
        along=delta/np.linalg.norm(delta)
        normal=np.cross((0,0,1),along)
        for u in (0,1):
            origin=ends[2,0]+u*delta+(0,5+4*sin(pi*u),0)
            radius=13
            def rim(r,h):
                return [origin+h*normal+r*radius*(cos(a)*along+(0,0,sin(a)))
                        for a in np.linspace(0,2*pi,25)]
            self.patch(BRASS,[rim(1,-4),rim(1,3),rim(.72,6),rim(.06,7)],True,True)
            self.cord(GOLD,rim(.87,4),2.15)
            self.dot(GOLD,origin+normal*7,4)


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
            if cloth.cut=='shirt':
                # Soften the jump between the arm and the shoulder twist bone.
                x,_,z=cloth.p.T
                mask=(abs(x)>.067)&(abs(x)<.218)&(z>1.143)
                d,idx=self.cloud.query(cloth.p[mask],k=96)
                kernel=np.exp(-.5*(d/.042)**2)
                smooth=np.einsum('ij,ijk->ik',kernel,self.weights[idx])
                ease=np.clip((z[mask]-1.143)/.056,0,1)*np.clip((abs(x[mask])-.067)/.042,0,1)
                ease*=np.clip((.218-abs(x[mask]))/.049,0,1)
                w[mask]=((1-ease[:,None])*w[mask]/w[mask].sum(axis=1,keepdims=True)
                         +ease[:,None]*smooth/smooth.sum(axis=1,keepdims=True))
                # The whole sleeve head rolls with the arm. A smooth
                # influence through the seam avoids a crease at rest.
                arm=np.clip((abs(x)-.079)/.119,0,1)
                arm=arm*arm*(3-2*arm)
                mix=np.clip((z-1.157)/.052,0,1)*np.clip((.242-abs(x))/.041,0,1)
                mix*=np.clip((abs(x)-.064)/.051,0,1)
                ids=np.where(mix>0)[0]
                a=arm[ids]
                t=mix[ids]*.86
                w[ids]*=((1-t)/w[ids].sum(axis=1))[:,None]
                for side,sign in (('L',1),('R',-1)):
                    wt=t*(x[ids]*sign>0)
                    w[ids,self.names.index('Arm_'+side)]+=wt*a
                    w[ids,self.names.index('shoulder_'+side)]+=wt*(1-a)
        else:
            w=np.zeros((len(cloth.p),len(self.names)))
        if cloth.drape_panel is not None:
            # Belt hardware follows the hips. Distance-only transfer can
            # pick up arm or bust bones in the rest pose.
            w[:,self.names.index('Hips')] = 1
            panel = cloth.drape_panel
            x,y,z = cloth.p[panel].T
            leg = np.interp(z,[.61,.7,.77,.815,.865,.897,.933,.954,.978],
                              [.95,.90,.84,.78,.66,.51,.26,.09,0.])
            long_skirt=cloth.style==8 and cloth.female
            if long_skirt:
                leg*=np.clip((.933-z)/.041,0,1)
                # The trailing calf can pass through a hem that only
                # follows the thigh. Let the rear folds ride up with the
                # bent knee, leaving the front overlap free to swing.
                rear=np.clip((.012-y)/.127,0,1)
                rear=rear*rear*(3-2*rear)
                low=np.clip((.625-z)/.217,0,1)
                follow=rear*low*low*(3-2*low)
                leg+=(1-leg)*follow
                left=np.clip(.5+x/(.23-.115*follow),0,1)
            elif cloth.style==SETS.index("hearth"):
                # The hem clears the knee. Keep the pocket, towel and
                # facing on the same thigh on either side of the centre.
                leg=np.interp(z,[.56,.73,.8,.875,.96],[1,1,.94,.55,0])
                left=np.clip(.5+x/.102,0,1)
            elif cloth.style == SETS.index("orchard"):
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
            if long_skirt:
                for side in ('L','R'):
                    upper=self.names.index('Upper_Leg_'+side)
                    lower=self.names.index('Lower_Leg_'+side)
                    w[panel,lower]=w[panel,upper]*.41*follow
                    w[panel,upper]-=w[panel,lower]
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
            poncho=cloth.style==1 and getattr(cloth,'arm_drop',0)>0
            scarlet=cloth.style==2 and getattr(cloth,'arm_drop',0)>0
            if getattr(cloth, 'arm_drop', 0):
                # Carry the side seam over the deltoid. Taper toward the
                # sternum and blades, leaving the long back hanging free.
                if cloth.style==0:chest=np.ones_like(z)
                side=np.clip((abs(x)-.105)/.114,0,1)
                side*=side*(3-2*side)
                band=np.clip((.183-abs(y+.022))/.077,0,1)
                upper=side*band*chest
                if poncho or scarlet:
                    # The covered edge travels with the forearm.
                    # The central pocket and the low skirt hang freely.
                    def ease(a,b,x):
                        t=np.clip((x-a)/(b-a),0,1)
                        return t*t*(3-2*t)
                    if scarlet:
                        # Only the long side covers the arm. Leave the
                        # trailing corner suspended from the shoulder.
                        outer=ease(.100,.190,x)*ease(-.159,-.086,y)
                        outer*=ease(.738,.860,z)
                        upper=np.where(x>0,outer,side*band*chest)
                    else:
                        low=ease(1.19,.89,z)
                        outer=abs(x)-.015*low
                        upper=ease(.108,.184,outer)*ease(.155,.110,abs(y-.007))
                        upper*=ease(.760,.853,z+.090*ease(-.018,.080,y))
                    chest+=(1-chest)*upper
                    elbow=ease(1.079,.966,z)
                elif cloth.train is not None:
                    upper[cloth.train]*=np.clip((z[cloth.train]-1.116)/.115,0,1)
            else:
                upper=np.clip((abs(x)-.185)/.6,0,.12)*chest
            w[:,self.names.index("Hips")]=1-chest
            w[:,self.names.index("Chest")]=chest-upper
            for axis,side in ((1,'L'),(-1,'R')):
                carry=upper*(axis*x>0)
                if poncho or scarlet:
                    w[:,self.names.index('forearm_'+side)]=carry*elbow
                    carry=carry*(1-elbow)
                w[:,self.names.index('Arm_'+side)]=carry
            if cloth.female and (poncho or scarlet):
                # The cloth spans the chest. Spread support from both
                # sides through the centre of the placket, tapering it
                # out before the shoulder, neckline and the pocket.
                cover=ease(.061,.126,y)*ease(1.038,1.133,z)*ease(1.285,1.198,z)
                support=cover*ease(.146,.078,abs(x))*w[:,self.names.index("Chest")]
                left=ease(-.072,.072,x)
                w[:,self.names.index("Chest")]-=support
                w[:,self.names.index("bust_01_L")]=support*left
                w[:,self.names.index("bust_01_R")]=support*(1-left)
            if cloth.train is not None:
                # Follow the trailing leg on each side without pinning the
                # centre of the cloak or the shoulder yoke to the stride.
                idx=cloth.train
                follow=np.interp(z[idx],[.52,.72,.815,.9,.98],[.86,.9,.75,.43,0])
                if poncho or scarlet:
                    follow*=1-upper[idx]
                if poncho:
                    # Keep the hem with the nearer knee in a long stride.
                    follow+=.095*ease(.79,.60,z[idx])*(1-upper[idx])
                left=np.clip(.5+x[idx]/(.19 if poncho else .23),0,1)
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
                    # The back slides over the moving leg. Fade across
                    # the box pleat, including both ends of the leather
                    # bridges, leaving the uncut sides free to drape.
                    back=y[panel]<0
                    blend=np.clip(.5+x[panel]/.19,0,1)
                    left=np.where(back,blend*blend*(3-2*blend),float(direction>0))
                    side=np.clip(abs(y[panel])/.148,0,1)
                    leg*=.1+np.where(back,.91,.68)*side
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
