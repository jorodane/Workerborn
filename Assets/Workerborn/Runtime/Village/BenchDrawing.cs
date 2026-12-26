using System;
using System.Collections.Generic;
using static System.MathF;

namespace Workerborn
{
    internal enum BenchProp { Anvil, Fire, Logs, Bellows, Hammer, Bath, Tongs, Ingot, Chisel, Furnace }

    // Orthographic authoring coordinates. X,Y point at the surface under the cursor,
    // H is height above the table. The renderer compensates for the 25 degree view.
    internal sealed class BenchDrawing
    {
        internal readonly struct V
        {
            public readonly float x,y,h;
            public V(float x, float y, float h) { this.x=x; this.y=y; this.h=h; }
            public V Add(float dx, float dy, float dh=0) => new(x+dx,y+dy,h+dh);
        }
        internal readonly struct Prop
        {
            public readonly BenchProp model;
            public readonly float x,y,h,size,yaw,tilt,squash;
            internal Prop(BenchProp model,float x,float y,float h,float size,float yaw=0,float tilt=0,float squash=1)
            { this.model=model; this.x=x; this.y=y; this.h=h; this.size=size; this.yaw=yaw; this.tilt=tilt; this.squash=squash; }
        }
        internal readonly List<V> Points = new(36000);
        internal readonly List<uint> Colours = new(12000);
        internal readonly List<Prop> Models = new(12);
        private const uint Umber=0x482a21, Gold=0xd99442, Black=0x231921, Brass=0xeeb269, Thread=0xffdf91;
        private const float Tau=PI*2;
        private int fixedFaces;

        private void Tri(V a,V b,V c,uint color)
        {
            Points.Add(a); Points.Add(b); Points.Add(c); Colours.Add(color);
        }

        private void Quad(V a,V b,V c,V d,uint color)
        {
            Tri(a,b,c,color); Tri(a,c,d,color);
        }

        private static uint Mix(uint a,uint b,float t)
        {
            t=Math.Clamp(t,0,1);
            uint Channel(int s) => (uint)(((a>>s)&255)*(1-t)+((b>>s)&255)*t);
            return Channel(16)<<16 | Channel(8)<<8 | Channel(0);
        }

        private static V Circle(V p,float rx,float ry,float a) => p.Add(rx*Cos(a),ry*Sin(a));
        private void Disk(V p,float rx,float ry,uint c,int sides=24)
        {
            for(int i=0;i<sides;i++)
                Tri(p,Circle(p,rx,ry,i*Tau/sides),Circle(p,rx,ry,(i+1)*Tau/sides),c);
        }

        private void Band(V from,float rx,float ry,V to,float tx,float ty,uint c,int sides=32)
        {
            for(int i=0;i<sides;i++)
            {
                float a=i*Tau/sides,b=(i+1)*Tau/sides;
                Quad(Circle(from,rx,ry,a),Circle(from,rx,ry,b),Circle(to,tx,ty,b),Circle(to,tx,ty,a),c);
            }
        }

        private void Cord(V a,V b,float radius,uint c,int sides=6)
        {
            float ang=Atan2(b.y-a.y,b.x-a.x);
            V Cross(V p,float t) => p.Add(-Sin(ang)*radius*Cos(t),Cos(ang)*radius*Cos(t)-radius*Sin(t)*.42f,radius*Sin(t));
            for(int i=0;i<sides;i++)
            {
                float u=i*Tau/sides,v=(i+1)*Tau/sides;
                Quad(Cross(a,u),Cross(b,u),Cross(b,v),Cross(a,v),c);
            }
        }

        private void Table()
        {
            for(int i=0;i<10;i++)
            {
                var y=i*81-32;
                uint c=Mix(0x542e25,0x8a5233,.52f+.33f*Sin(i*37));
                void Plank(int a,int b,uint tint) => Quad(new V(-20,y+a,0),new V(1300,y+a,0),new V(1300,y+b,0),new V(-20,y+b,0),tint);
                Plank(0,4,0x301e1e); Plank(4,7,Mix(c,Brass,.27f)); Plank(7,79,c); Plank(79,81,Umber);
                for(int j=0;j<36;j++)
                {
                    float x=1250*(.45f+.52f*Sin(i*39+j*57)),dy=y+12+60*(.5f+.5f*Cos(j*73));
                    Tri(new V(x,dy,.22f),new V(x+56,dy+1.7f,.22f),new V(x+110+63*Cos(i+j),dy-.8f,.22f),Mix(c,j%4==0?Brass:Black,.17f));
                }
                for(int j=0;j<2;j++)
                {
                    var pin=new V(52+j*1176,y+40,1);
                    Disk(pin,6,5,Umber,8); Disk(pin,4,3,0x75645c,8);
                }
            }
        }

        internal void Draw(Handwork t)
        {
            if (fixedFaces==0) { Table(); fixedFaces=Colours.Count; }
            Points.RemoveRange(fixedFaces*3,Points.Count-fixedFaces*3);
            Colours.RemoveRange(fixedFaces,Colours.Count-fixedFaces);
            Models.Clear();
            if (t.Weaving) { Weave(t); return; }
            if (t.Stitching) { Sew(t); return; }
            if (!t.Trim && !t.Honing) Hearth(t);
            if (t.Casting) Smelt(t);
            else Smith(t);
        }

        private void Hearth(Handwork t)
        {
            float x=t.Casting?308:178;
            float burn=(float)t.Fire/1350;
            Disk(new V(x+8,327,1),133,107,0x35201b);
            Models.Add(new Prop(BenchProp.Fire,x,308,89,266));
            Models.Add(new Prop(BenchProp.Logs,115,473,44,140,-37,0,t.Fuel>0?.8f:1));
            Models.Add(new Prop(BenchProp.Bellows,314,506,51,193,t.Casting?-158:-159,0,1-(float)t.Pump*.52f));
            var center=new V(x,271,180);
            Disk(center,65,60,Mix(0x48201e,0xffb13f,burn));
            for(int i=0;i<34;i++)
            {
                var p=Circle(center,58*Sqrt(i/34f),51*Sqrt(i/34f),i*2.4f);
                float size=12+5*Cos(i*2.8f);
                var top=p.Add(Sin(i)*3,-5,10+2*Cos(i*31));
                uint shade=Mix(0x271d26,0xff651e,burn*(.6f+.4f*Sin(i*30+(float)t.Elapsed*3)));
                Band(p,size,size*.89f,top,size*.69f,size*.5f,shade,5+i%3);
                Disk(top,size*.69f,size*.5f,Mix(shade,0x221c23,.32f+.3f*Sin(i)),5+i%3);
                if (i%4!=0 || burn<.15f) continue;
                float u=((float)t.Elapsed*1.3f+i*.461f)%1;
                var spark=p.Add(u*19,-u*88,100+u*46);
                Cord(spark,spark.Add(1,-7),1.6f*(1-u),Thread);
            }
        }

        private static uint Hot(uint cold,double heat) => Mix(Mix(cold,0xeb4a1b,((float)heat-390)/420),0xffdb72,((float)heat-790)/410);

        private void Bar(V p,float x,float y,uint c)
        {
            V a=p.Add(-x,-y),b=p.Add(x,-y),d=p.Add(-x,y),e=p.Add(x,y);
            Quad(d,e,e.Add(4,7,-16),d.Add(-4,7,-16),Mix(c,Black,.42f));
            Quad(a,d,d.Add(-4,7,-16),a.Add(-4,3,-16),Mix(c,Black,.22f));
            Quad(b,e,e.Add(4,7,-16),b.Add(4,3,-16),Mix(c,Black,.32f));
            Quad(a,b,e,d,c);
            Cord(a.Add(0,0,1),b.Add(0,0,1),1.6f,Mix(c,0xfff4df,.48f));
        }

        private void Smelt(Handwork t)
        {
            const uint copper=0xcb6b39,tin=0xa8b3bd;
            for(int i=t.Left/3;i<t.WantedCopper/3;i++) Bar(new V(554+i*5,206-i*18,20+i*19),48,12,copper);
            for(int i=t.Right;i<t.WantedTin;i++) Bar(new V(734+i*5,197-i*15,20+i*18),28,11,tin);
            float lift=(float)t.Lift,tilt=(float)t.Tilt;
            float x=601-293*lift+290*tilt,y=359-105*lift+35*tilt;
            float h=14+185*lift+90*tilt;
            var foot=new V(x-tilt*42,y+42,h);
            var lip=new V(x+tilt*33,y-19,h+106);
            float rim=76-tilt*24;
            Disk(foot,63,50,Umber);
            Band(foot,61,52,lip,89,rim,0x453442);
            Band(foot.Add(1,-8,12),66,56,foot.Add(3,-12,21),67,57,0x93715a);
            Band(lip.Add(-4,7,-13),90,rim,lip,92,rim,0x946949);
            Band(lip,92,rim,lip,80,rim-9,0xc99366);
            // Raised spout and curled handles are part of the vessel throughout the pour.
            Tri(lip.Add(73,-23),lip.Add(112,6,1),lip.Add(73,23),0xac7649);
            Cord(lip.Add(76,-20,2),lip.Add(110,4,2),3,Brass);
            Cord(lip.Add(76,20,2),lip.Add(110,4,2),3,Brass);
            for(int j=0;j<16;j++)
            {
                V Handle(int q) => lip.Add(-82-35*Sin(q*PI/16),24*Cos(q*PI/16),-6);
                Cord(Handle(j),Handle(j+1),6,0x82584a);
            }
            Band(lip,80,rim-9,foot,55,42,0x32202b);
            var bed=lip.Add(-3,6,-7);
            Disk(bed,76,rim-11,Black);
            var amount=(float)(t.Left*t.LiquidCopper+t.Right*t.LiquidTin)/(t.WantedCopper+t.WantedTin);
            var hue=t.WantedTin==0?copper:t.WantedCopper==0?tin:0xe39b43;
            uint liquid=Hot(hue,t.Temperature);
            float scale=Sqrt(amount*(1-(float)t.Poured))*.91f;
            if (scale>.01f)
            {
                var pool=bed.Add(75*tilt*(1-scale),-3,5);
                Disk(pool,76*scale,(rim-10)*scale,liquid);
                Disk(pool.Add(-14*scale,-20*scale,1),24*scale,4*scale,0xffeaab);
            }
            void Charge(int i,int count,bool isCopper)
            {
                float r=1-(float)(isCopper?t.LiquidCopper:t.LiquidTin);
                if (r<=.01f) return;
                var p=bed.Add(isCopper?-15:36,i*24-24,6+i*12);
                if (i==count-1 && t.Source==(isCopper?Handwork.Copper:Handwork.Tin))
                    p=p.Add(0,-(float)t.Arrival*192,(float)t.Arrival*100);
                Bar(p,r*(isCopper?31:14),r*9,Hot(isCopper?copper:tin,t.Temperature));
            }
            for(int i=0;i<t.Left/3;i++) Charge(i,t.Left/3,true);
            for(int i=0;i<t.Right;i++) Charge(i,t.Right,false);
            // Carved sand mould with runners. A pool visibly travels from the lip to the far end.
            var mold=new V(893,385,36);
            Bar(mold,176,65,0x95674b);
            Bar(mold.Add(0,0,15),168,57,0xcb976a);
            float fill=(float)t.Poured;
            var gate=mold.Add(-146,0,21);
            uint cast=Hot(hue,t.IngotTemperature);
            for(int i=0;i<32;i++)
            {
                float a=i/32f,b=(i+1)/32f;
                V Channel(float u,float side,float rise) => gate.Add(292*u,side*(t.Order.Id == Milestone.Bronze ?
                    15+13*Pow(Cos(u*PI),8)+10*Exp(-300*(u-.54f)*(u-.54f)):29),rise);
                void Strip(float width,float rise,uint tint) =>
                    Quad(Channel(a,-width,rise),Channel(b,-width,rise),Channel(b,width,rise),Channel(a,width,rise),tint);
                Strip(1.15f,0,Umber); Strip(1,1,0x2a1d21);
                if (fill>=b) Strip(.98f,2,cast);
            }
            for(int i=0;i<4;i++)
            {
                var p=gate.Add(292*(i+.5f)/4,0,24);
                var e=p.Add(0,(i%2==0?-1:1)*45);
                if (t.Order.Id == Milestone.Bronze) Cord(p,e,6,fill>(i+.5f)/4?cast:Umber);
            }
            if(tilt>.8f && fill<1 && t.Pressed(Handwork.Mould))
            {
                var from=lip.Add(74,3,6);
                var mouth=from.Add(20,0,2);
                var end=gate.Add(6,0,27);
                Cord(from.Add(-5,0),mouth,8,liquid);
                V Flow(float u) => mouth.Add((end.x-mouth.x)*u,(end.y-mouth.y)*u*u,(end.h-mouth.h)*u*u);
                for(int i=0;i<14;i++)
                {
                    float u=i/14f;
                    Cord(Flow(u),Flow(u+1/14f),7-u*3,Mix(liquid,Thread,.27f+.2f*Sin(u*14-(float)t.Elapsed*14)));
                }
                Disk(end,14,8,Thread);
                for(int i=0;i<5;i++)
                {
                    float u=((float)t.Elapsed*2+i*.38f)%1;
                    Disk(end.Add(u*Cos(i*2.4f)*24,u*Sin(i*2.4f)*12,4+14*Sin(u*PI)),3*(1-u),2*(1-u),Thread,8);
                }
            }
        }

        private void Smith(Handwork t)
        {
            Models.Add(new Prop(BenchProp.Anvil,687,413,167,624));
            if (!t.Trim && !t.Heating && !t.Honing)
            {
                float reach=Sin((float)t.Flip*PI/.45f);
                Models.Add(new Prop(BenchProp.Tongs,1081-205*reach,253+100*reach,33+405*reach,178,20-107*reach));
                Models.Add(new Prop(BenchProp.Bath,1082,478,67,215));
            }
            float lift=(float)t.Lift,steam=(float)t.Steam,turn=(float)t.Flip/.45f;
            float x=448-335*lift+565*steam,y=-90*lift+93*steam, length=350-218*lift-206*steam;
            float ht=353+84*Sin(PI*Max(turn,Max(lift,steam)))-145*lift-219*steam;
            float progress=t.Honing?1:(float)t.WorkProgress;
            uint material=t.Trim?0xce8b4c:Hot(0x626b82,t.Temperature);
            float rotate=turn*PI;
            V Blade(float u,float side,bool top)
            {
                float spread=0,depth=0;
                for(int i=0;i<t.Done && !t.Trim && !t.Honing && !t.Heating;i++)
                {
                    var hit=t.StrikePoint(i);
                    float distance=(448+u*350-hit.x)/46;
                    float influence=Exp(-distance*distance);
                    spread+=influence*5;
                    if ((i>=t.SideCount)==t.Back) depth+=influence*8;
                }
                float width=t.Trim?15+13*Pow(Cos(PI*u),8)+10*Exp(-300*(u-.54f)*(u-.54f)):t.Hinge?25:31+progress*(t.Axe?58*u*u:-29*Pow(u,3));
                if(t.Honing) width+=8;
                float v=(width+spread)*side*(length/350);
                float z=(top?14-depth-Abs(side)*progress*6:-13);
                float height=z*Cos(rotate)+v*Sin(rotate);
                float curve=(t.Edge(u)-358)*(t.Honing?1.0f:length/350);
                return new V(x+length*u,358+y+curve+v*Cos(rotate)-z*Sin(rotate)-height*.4226f,ht+height);
            }
            for(int j=0;j<52;j++)
            {
                float a=j/52f,b=(j+1)/52f;
                void Strip(float left,float right,uint color,bool top=true) =>
                    Quad(Blade(a,left,top),Blade(b,left,top),Blade(b,right,top),Blade(a,right,top),color);
                Strip(-1,1,material,false);
                Strip(-1,-.83f,Mix(material,Brass,.23f));
                float dent=0;
                if (!t.Trim && !t.Honing)
                    for(int k=0;k<t.Done;k++)
                    {
                        if ((k>=t.SideCount)!=t.Back) continue;
                        float u=(t.StrikePoint(k).x-448)/350;
                        dent+=Exp(-900*(u-a)*(u-a));
                    }
                Strip(-.83f,.67f,Mix(material,Black,dent*.38f));
                Strip(.67f,.95f,Mix(material,0xffedbc,t.Honing?.42f:.16f));
                Strip(.95f,1,Mix(material,0xffffff,t.Honing?.93f:.53f));
                foreach(float side in sides)
                    Quad(Blade(a,side,true),Blade(b,side,true),Blade(b,side,false),Blade(a,side,false),Mix(material,Black,.45f));
            }
            for(int i=0;i<2;i++)
                Quad(Blade(i,1,true),Blade(i,-1,true),Blade(i,-1,false),Blade(i,1,false),material);
            if (t.Trim)
                for(int j=t.Done;j<t.Order.Goal;j++)
                {
                    var target=t.StrikePoint(j);
                    Cord(new V(target.x,358,373),new V(target.x,target.y,373),9,material);
                }
            if (t.Honing)
            {
                float u=(float)t.Stone;
                Bar(new V(448+350*u,t.Edge(u)+19,406),31,49,0x98a29a);
                return;
            }
            if (steam>0)
                for(int i=0;i<23;i++)
                {
                    float u=((float)t.Elapsed+i*.315f)%1;
                    float xpos=1082+62*Sin(i*139+u*2),ypos=469-u*99;
                    Cord(new V(xpos,ypos,330),new V(xpos+6,ypos-14,342),3*(1-u),0xc7dcd7);
                }
            float age=(float)(t.Elapsed-t.LastBlow);
            if (age<.32f)
            {
                float r=age/.32f;
                Models.Add(new Prop(BenchProp.Hammer,t.BlowX+39,t.BlowY+51-r*60,505+r*120,185,-31));
                for(int i=0;i<14;i++)
                {
                    float a=i*2.41f;
                    Cord(Circle(new V(t.BlowX,t.BlowY,427),78*r,75*r,a),Circle(new V(t.BlowX,t.BlowY,427),95*r,89*r,a),2*(1-r),Thread);
                }
            }
            else if (!t.Heating) Models.Add(new Prop(BenchProp.Hammer,585,210,59,172,93));
        }

        private static readonly float[] sides={-1,1};
        private void Weave(Handwork t)
        {
            float half=t.LoomWidth/2;
            uint dye=t.Blue?0x308594u:0xa44640u;
            foreach(float side in sides)
            {
                float x=640+side*(half+194);
                Bar(new V(x,369,26),24,205,0x673524);
                foreach(float y in new[]{170f,559f})
                {
                    Bar(new V(x,y,52),31,26,Umber);
                    Disk(new V(x,y,54),11,11,Gold,8);
                }
            }
            foreach(float y in new[]{177f,550f})
            {
                Cord(new V(482-half,y,22),new V(798+half,y,22),22,0x9f5932,12);
                for(int j=0;j<11;j++) Cord(new V(631-half+j*3,y-18,41),new V(631-half+j*3,y+18,41),1,Brass);
            }
            int threads=(int)(half/5);
            float dx=2*half/threads;
            for(int j=0;j<=threads;j++)
            {
                float x=640-half+j*dx;
                float shed=(j+t.Done)%2==0?16:-16;
                var join=new V(x,t.WeftY,73+shed);
                uint c=j%6==0?Gold:Thread;
                Cord(new V(x,167,54),join,2.4f,c);
                Cord(join,new V(x,550,51),2.4f,c);
            }
            for(int row=0;row<t.Done;row++)
            {
                float y=469-row*30;
                for(int j=0;j<5;j++)
                {
                    var start=new V(640-half-2,y+j*6,72);
                    for(int k=0;k<threads;k++)
                    {
                        int sign=(k+row+j)%2==0?1:-1;
                        Cord(start.Add(k*dx,0,sign*4),start.Add((k+1)*dx,0,-sign*4),3.9f,
                            (row+j)%5==0?Brass:Mix(dye,Black,.12f*(1+sign)),4);
                    }
                }
            }
            float sy=t.WeftY;
            var q=new V(t.ShuttleX,sy,85);
            float edge=t.Done%2==0?-half:half;
            Cord(new V(640+edge,sy,74),q,2.6f,dye);
            for(int j=0;j<26;j++)
            {
                V Point(int k,int side)
                {
                    float u=k/26f;
                    return q.Add(136*u-68,22*side*Pow(Max(0,Sin(PI*u)),.7f),20+4*Sin(PI*u));
                }
                Quad(Point(j,1),Point(j+1,1),Point(j+1,-1),Point(j,-1),0xce8350);
                foreach(float side in sides) Cord(Point(j,(int)side),Point(j+1,(int)side),3,Umber,4);
            }
            Disk(q.Add(0,0,29),39,15,Umber);
            for(int k=0;k<19;k++)
                Cord(q.Add(-28+k*3,-11,33),q.Add(-26+k*3,11,33),2.4f,k%4==0?Gold:dye);
        }

        private static V Cloth(float x,float y)
        {
            float bulge=9*Sin(x*.043f+y*.014f)+4*Sin(y*.072f)+4*Cos(x*.092f);
            return new V(x,y,35+bulge);
        }

        private void Sew(Handwork t)
        {
            uint a=t.Blue?0x226677u:0x884035u,b=t.Blue?0x174455u:0x632c30u;
            for(int half=0;half<2;half++)
            {
                float side=half==0?-1:1;
                V Patch(float u,float v)
                {
                    float x=267+746*u+side*18*Sin(v*3.6f+u*4);
                    float slack=Math.Clamp((x-358-526*(float)t.WorkProgress)/85,0,1);
                    float y=Handwork.Seam(x)+side*(4+slack*12+v*(173+11*Sin(x*.018f)));
                    return Cloth(x,y);
                }
                for(int i=0;i<60;i++)
                {
                    float u=i/60f,next=(i+1)/60f;
                    for(int j=0;j<17;j++)
                    {
                        float v=j/17f,w=(j+1)/17f;
                        uint c=half==0?a:b;
                        if(j==0 || j==16)c=Mix(c,Black,.24f);
                        if(j==14)c=Mix(c,Gold,.24f);
                        Quad(Patch(u,v),Patch(next,v),Patch(next,w),Patch(u,w),c);
                    }
                    foreach(float edge in hems)
                    {
                        var l=Patch(u,edge).Add(0,0,4);
                        var r=Patch(next,edge).Add(0,0,4);
                        Cord(l,r,edge==0?3:1.5f,edge==0?Mix(b,Black,.5f):Brass);
                    }
                    Cord(Patch(u,.105f).Add(0,0,3),Patch(u+.009f,.105f).Add(0,0,3),1,0xc49765);
                    Cord(Patch(u,.835f+i%2*.06f).Add(0,0,5),Patch(next,.895f-i%2*.06f).Add(0,0,5),1.1f,Gold);
                }
            }
            for(int i=0;i<t.Order.Goal;i++)
            {
                var hole=t.Hole(i);
                var p=Cloth(hole.x,hole.y).Add(0,0,6);
                Disk(p,6,5,Brass,12); Disk(p.Add(0,0,1),4,3,Black,12);
                if (i>=t.Done) continue;
                if (i>0)
                {
                    var last=t.Hole(i-1);
                    float slack=i==t.Done-1?Max(0,1-(float)(t.Elapsed-t.SuccessAt)*3):0;
                    Stitch(new V(last.x,last.y,55),new V(p.x,p.y,55),slack);
                }
            }
            var anchor=t.Hole(Math.Max(0,t.Done-1));
            float reach=t.Pulling?t.ThreadX:anchor.x+66;
            float rise=t.Pulling?t.ThreadY:anchor.y-54;
            float pass=Max(0,1-(float)(t.Elapsed-t.SuccessAt)*3);
            var eye=new V(reach,rise-10,93);
            if (t.Done>0) Stitch(new V(anchor.x,anchor.y,55),eye,.88f);
            var tip=eye.Add(-31+pass*22,65-pass*44,-24);
            Cord(tip,eye,2.2f,0xcedade);
            Cord(tip,tip.Add(-6,11,-5),1,0xe7eeee);
            Band(eye,5,8,eye,3,5,0xf5ead1,12);
            var bobbin=new V(151,357,12);
            Band(bobbin,60,47,bobbin.Add(0,-12,22),60,47,Umber);
            for(int i=0;i<22;i++)
            {
                var p=bobbin.Add(0,-11-i*2.2f,23+i*5);
                Band(p,44,36,p.Add(0,-2,5),45,37,i%3==0?Gold:Thread);
            }
            var cap=bobbin.Add(0,-64,145);
            Band(cap.Add(0,7,-14),60,48,cap,60,48,Umber);
            Disk(cap,60,48,0xaa6744); Disk(cap.Add(0,0,1),17,14,Umber);
            for(int i=0;i<3;i++)
            {
                var button=new V(1112+i%2*66,277+i*83,4);
                Disk(button,29,26,Umber); Disk(button.Add(0,-3,6),27,24,Brass);
                Disk(button.Add(0,-3,7),21,18,Gold);
                foreach(float s in sides) foreach(float d in sides) Disk(button.Add(s*6,d*5-3,8),3,3,Umber,8);
            }
        }

        private static readonly float[] hems={0,.8f,.93f};
        private void Stitch(V a,V b,float slack)
        {
            V Point(float u) => new(a.x+(b.x-a.x)*u+slack*Sin(u*PI)*23,
                a.y+(b.y-a.y)*u-slack*Sin(u*PI)*26,60+Sin(u*PI)*(6+slack*26)+u*(b.h-55));
            for(int j=0;j<12;j++) Cord(Point(j/12f),Point((j+1)/12f),2.9f,Thread);
        }
    }
}
