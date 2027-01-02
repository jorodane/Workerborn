using System;
using System.Collections.Generic;
using static System.MathF;

namespace Workerborn
{
    internal enum BenchProp { Anvil, Fire, Logs, Bellows, Hammer, Bath, Tongs, Ingot, Chisel, Furnace }

    // Orthographic authoring coordinates. X,Y point at the surface under the cursor,
    // H is height above the table. The renderer compensates for the 25 degree view.
    internal sealed partial class BenchDrawing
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
        internal int WoodVertices => 3*fixedFaces;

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

        private void Cord(V a,V b,float radius,uint c,int sides=6,float taper=1)
        {
            float ang=Atan2(b.y-a.y,b.x-a.x);
            V Cross(V p,float t,float r) => p.Add(-Sin(ang)*r*Cos(t),Cos(ang)*r*Cos(t)-r*Sin(t)*.42f,r*Sin(t));
            for(int i=0;i<sides;i++)
            {
                float u=i*Tau/sides,v=(i+1)*Tau/sides;
                Quad(Cross(a,u,radius),Cross(b,u,radius*taper),Cross(b,v,radius*taper),Cross(a,v,radius),c);
            }
        }

        // h is measured above the workbench. Project height offsets along the
        // 25 degree camera so stacked surfaces keep a common physical footprint.
        private static V Up(V p, float h) => p.Add(0, -.42261826f * h, h);

        private void Stud(V p, float radius, uint metal)
        {
            var top = Up(p, radius * .55f);
            Band(p, radius, radius * .88f, top, radius * .75f, radius * .66f, Mix(metal, Black, .45f), 10);
            Disk(top, radius * .75f, radius * .66f, metal, 10);
            var edge = Up(top, .4f);
            Cord(edge.Add(-radius * .4f, -radius * .22f), edge.Add(radius * .12f, -radius * .35f),
                radius * .08f, Mix(metal, 0xffedcc, .55f), 4);
        }

        private void Table()
        {
            for(int i=2;i<8;i++)
            {
                var y=i*81-32;
                uint c=Mix(0x542e25,0x8a5233,.52f+.33f*Sin(i*37));
                void Plank(int a,int b,uint tint) => Quad(new V(-20,y+a,0),new V(1300,y+a,0),new V(1300,y+b,0),new V(-20,y+b,0),tint);
                Plank(0,4,0x301e1e); Plank(4,7,Mix(c,Brass,.27f)); Plank(7,79,c); Plank(79,81,Umber);
                for(int j=0;j<36;j++)
                {
                    float x=1090*(.51f+.49f*Sin(i*39+j*57)),dy=y+12+60*(.5f+.5f*Cos(j*73));
                    Tri(new V(x,dy,.22f),new V(x+56,dy+1.7f,.22f),new V(x+110+63*Cos(i+j),dy-.8f,.22f),Mix(c,j%4==0?Brass:Black,.17f));
                }
                for(int j=0;j<2;j++)
                {
                    var pin=new V(52+j*1176,y+40,1);
                    Disk(pin,6,5,Umber,8); Disk(pin,4,3,0x75645c,8);
                }
            }
        }

        // Timing rings live on the HUD. A stationary workpiece does not need a
        // mesh rebuild just because the pointer, keyboard focus or ring moved.
        private (Handwork task, int done, float x, float y, float animation, TextileStep step, float motion, int batch, float exchange) previous;

        internal bool Draw(Handwork t)
        {
            if (t.Weaving || t.Stitching || t.Honing || t.Trim)
            {
                float x=t.Weaving?t.ShuttleX:t.Honing?(float)t.Stone:t.Trim?t.BlowX:t.Pulling?t.ThreadX:-1;
                float y=t.Weaving?t.WeftY:t.Trim?t.BlowY:t.Pulling?t.ThreadY:-1;
                float animation=t.Trim?Min(.32f,(float)(t.Elapsed-t.LastBlow)/t.Mastery.Pace):
                    t.Weaving?t.Reed:t.NeedleTravel;
                var pose=(t,t.Done,x,y,animation,t.Step,t.Travel,t.BatchIndex,t.Exchange);
                if (pose==previous) return false;
                previous=pose;
            }
            else previous=default;
            if (fixedFaces==0) { Table(); fixedFaces=Colours.Count; }
            Points.RemoveRange(fixedFaces*3,Points.Count-fixedFaces*3);
            Colours.RemoveRange(fixedFaces,Colours.Count-fixedFaces);
            Models.Clear();
            FinishedStack(t);
            if (t.Weaving) Weave(t);
            else if (t.Cutting) CutPanels(t);
            else if (t.Stitching) Sew(t);
            else
            {
                if (!t.AnvilOnly && !t.Trim && !t.Honing) Hearth(t);
                if (t.Casting) Smelt(t);
                else Smith(t);
            }
            return true;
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

        private void Smith(Handwork t)
        {
            Models.Add(new Prop(BenchProp.Anvil,687,413,167,624));
            if (!t.AnvilOnly && !t.Trim && !t.Heating && !t.Honing)
            {
                float reach=Sin((float)t.Flip*PI/.45f);
                Models.Add(new Prop(BenchProp.Tongs,1081-205*reach,253+100*reach,33+405*reach,178,20-107*reach));
                Models.Add(new Prop(BenchProp.Bath,1082,478,67,215));
            }
            AnvilFace();
            if (t.Trim)
            {
                TapBlank(t.Done);
                HammerBlow(t);
                return;
            }
            BladeSurface(t);
            float steam=(float)t.Steam;
            if (t.Honing)
            {
                float u=(float)t.Stone;
                Whetstone(new V(448+350*u,t.Edge(u)+19,406));
                if (t.Trails && u>0 && u<1)
                    for (int i=1;i<4;i++)
                    {
                        float ghostX=448+350*u+(t.Next==0?-1:1)*i*20;
                        Bar(new V(ghostX,t.Edge(u)+23,413),3,37,Mix(0xb5e3e8,0x64546a,i*.23f));
                    }
                return;
            }
            if (steam>0)
                for(int i=0;i<23;i++)
                {
                    float u=((float)t.Elapsed+i*.315f)%1;
                    float xpos=1082+62*Sin(i*139+u*2),ypos=469-u*99;
                    Cord(new V(xpos,ypos,330),new V(xpos+6,ypos-14,342),3*(1-u),0xc7dcd7);
                }
            HammerBlow(t);
        }

        internal void LooseBlade(Handwork t)
        {
            Points.Clear();
            Colours.Clear();
            Models.Clear();
            BladeSurface(t);
        }

        private void BladeSurface(Handwork t)
        {
            float lift=(float)t.Lift,steam=(float)t.Steam,turn=(float)t.Flip/.45f;
            float x=448-335*lift+565*steam,y=-90*lift+93*steam, length=350-218*lift-206*steam;
            float ht=371+84*Sin(PI*Max(turn,Max(lift,steam)))-163*lift-237*steam;
            float progress=t.Honing?1:(float)t.WorkProgress;
            uint material=Hot(0x626b82,t.Temperature);
            float rotate=turn*PI;
            V Blade(float u,float side,bool top)
            {
                float spread=0,depth=0;
                for(int i=0;i<t.Done && !t.Honing && !t.Heating;i++)
                {
                    var hit=t.StrikePoint(i);
                    float distance=(448+u*350-hit.x)/46;
                    float influence=Exp(-distance*distance);
                    spread+=influence*5;
                    if ((i>=t.SideCount)==t.Back) depth+=influence*8;
                }
                float width=t.Hinge?25:31+progress*(t.Axe?58*u*u:-29*Pow(u,3));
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
                if (!t.Honing)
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
            if (!t.Hinge) return;
            // Pin barrel, screw eyes and two leaves distinguish a hinge from a blade.
            var axle = new V(x+length*.5f,358+y,ht+17);
            Cord(axle.Add(0,-34),axle.Add(0,34),10,Mix(material,Brass,.28f),12);
            foreach (var sign in sides)
            {
                var eye = axle.Add(sign*length*.35f,0,2);
                Disk(eye,9,8,Black,16);
                Band(eye,11,10,eye,8,7,Mix(material,Brass,.42f),16);
                Cord(axle.Add(0,sign*17),axle.Add(0,sign*19),11,Black,10);
            }
        }

        private void HammerBlow(Handwork t)
        {
            float age=(float)(t.Elapsed-t.LastBlow)/t.Mastery.Pace;
            if (age<.32f)
            {
                float r=age/.32f;
                Models.Add(new Prop(BenchProp.Hammer,t.BlowX+39,t.BlowY+51-r*60,505+r*120,185,-31));
                if (t.Trails)
                    for(int i=1;i<=3;i++)
                    {
                        var p = new V(t.BlowX+18+i*7,t.BlowY-45*r-15*i,480);
                        Cord(p,p.Add(43,52),3,0xae7645);
                        Cord(p.Add(-19,10),p.Add(18,-11),9,Mix(0xd1d7cb,0x5a6174,i*.2f));
                    }
                for(int i=0;i<14;i++)
                {
                    float a=i*2.41f;
                    Cord(Circle(new V(t.BlowX,t.BlowY,427),78*r,75*r,a),Circle(new V(t.BlowX,t.BlowY,427),95*r,89*r,a),2*(1-r),Thread);
                }
            }
            else if (!t.Heating && !t.OnStand)
            {
                var mark=t.StrikePoint(Math.Min(t.Done,t.StrikeLimit-1));
                Models.Add(new Prop(BenchProp.Hammer,mark.x+51,mark.y-8,601,185,-31));
            }
        }

        private static readonly float[] sides={-1,1};
    }
}
