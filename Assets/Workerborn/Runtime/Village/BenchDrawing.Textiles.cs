using System;
using static System.MathF;

namespace Workerborn
{
    internal sealed partial class BenchDrawing
    {
        private static readonly float[] beams = { 177, 550 };

        private void Weave(Handwork t)
        {
            float half=t.LoomWidth/2;
            bool awning = t.Order.Id == Milestone.Canopy;
            uint dye=awning ? 0x287479u : t.Order.Id == Milestone.WeaveStrap ? 0x995432u : 0xd5bb91u;
            LoomFrame(half);
            int threads=(int)(half/5);
            float dx=2*half/threads;
            float fell=t.Fell+t.TakeUp-(t.Packed?30:0);
            // A linen apron winds around the cloth beam. The first pick is
            // sewn to this, so even a short sample is held under tension.
            for(int i=0;i<threads;i++)
            {
                V Apron(int k,float v) => new(640-half+k*dx,496+71*v,
                    69-42*v+9*Sin(PI*v)+1.2f*Sin(k*3.3f));
                for(int row=0;row<6;row++)
                {
                    float a=row/6f,b=(row+1)/6f;
                    uint shade=row==1 ? dye : row==2 ? 0xd9ab67u : 0xc39561u;
                    Quad(Apron(i,a),Apron(i+1,a),Apron(i+1,b),Apron(i,b),Mix(shade,Umber,.041f*(i%3)));
                }
                Cord(Apron(i,.07f).Add(0,0,2),Apron(i+1,.12f).Add(0,0,2),1,Thread,4);
            }
            for(int j=0;j<=threads;j++)
            {
                float x=640-half+j*dx;
                uint c=j%6==0?Gold:Thread;
                V Loop(float a) => new(x,177-21*Cos(a)-9*Sin(a),26+22*Sin(a));
                for(int i=0;i<6;i++) Cord(Loop(i*PI/6),Loop((i+1)*PI/6),2.4f,c,4);
                // Alternate lifted and lowered warp ends form the passage for the shuttle.
                var join=new V(x,t.WeftY,82+((j+t.Done)%2==0?33:-33)*t.Shed);
                var closed=new V(x,fell,70);
                Cord(Loop(PI),join,2.3f,c);
                Cord(join,closed,2.3f,c);
                if (t.Done>0) Cord(closed,new V(x,497,70),2.3f,c,4);
            }
            // Each pick turns around the last warp end. The two selvages
            // are continuous, even when the colour changes at a stripe.
            for(int row=Math.Max(0,t.Done-5)*5;row<t.Done*5;row++)
            {
                float y=493-row*6+30*Max(0,t.Done-4)-(t.Packed && t.Done>=5?30*t.Reed:0);
                if (y>496) continue;
                V Yarn(int k) => new(640-half+k*dx, y+1.2f*Sin(k*.41f+row*.07f),70+((row+k)%2==0?4:-4));
                for(int k=0;k<threads;k++)
                {
                    bool hem=k==0 || k==threads-1;
                    uint baseColour=hem ? Brass : awning && (k/9)%2==0 ? 0xffdda5u : dye;
                    Cord(Yarn(k),Yarn(k+1),3.8f,Mix(baseColour,Black,(row+k)%2==0?.08f:.19f),4);
                }
                int edge=row%2==0?threads:0;
                var end=Yarn(edge);
                var bend=end.Add(edge==0?-4:4,-3,2);
                Cord(end,bend,3,Brass,4);
                Cord(bend,end.Add(0,-6,0),3,Brass,4);
            }
            float sy=t.WeftY;
            var q=new V(t.ShuttleX,sy,82);
            float side=t.PickIndex%2==0?-1:1;
            var anchor=new V(640+(t.Packed?-side:side)*half,fell,75);
            var eye=q.Add(side*51*(t.Packed ? 2*t.Reed-1 : 1),0,18);
            MovingWeft(t,anchor,eye,Mix(dye,Thread,.38f));
            BoatShuttle(q,eye,dye);
            ReedAndPedals(t,half,threads);
            WoundCloth(t,half,dye);
        }

        private void LoomFrame(float half)
        {
            foreach(float side in sides)
            {
                float x=640+side*(half+194);
                Bar(new V(x,369,26),24,205,0x693725);
                foreach (float edge in sides)
                {
                    float rail=x+edge*19;
                    Cord(new V(rail,201,27),new V(rail,526,27),2.3f,0xa36039);
                    for (int i=0;i<9;i++)
                    {
                        float y=213+i*34;
                        var p=new V(rail-edge*8+3*Sin(i*39),y,27);
                        Tri(p,p.Add(1.4f,5),p.Add(1,44),0x54281e);
                    }
                }
                foreach(float y in beams)
                {
                    var post=new V(x,y,54);
                    Bar(post,31,27,0x4b241d);
                    Bar(Up(post,4),27,23,0x894a2e);
                    Bar(Up(post,6),12,20,0x403136);
                    Stud(Up(post,8),10,Brass);
                    foreach(float a in sides) Stud(post.Add(19*a,0,6),4,Gold);
                }
            }
            foreach(float y in beams)
            {
                V Roller(float u) => new(640+u,y,26);
                float end=half+168;
                Cord(Roller(-end),Roller(end),21,0x9a5230,16);
                foreach(float side in sides)
                {
                    for (int j=0;j<3;j++)
                    {
                        float u=side*(half+8+j*6);
                        Cord(Roller(u-2),Roller(u+2),22,j==1?Gold:Umber,12);
                    }
                    for(int j=0;j<2;j++)
                    {
                        float u=side*(end-25-j*11);
                        Cord(Roller(u-5),Roller(u+5),23,j==0?0x413238u:0xc18143u,12);
                    }
                }
            }
        }

        private void BoatShuttle(V center,V eye,uint dye)
        {
            // Carve the centre out of the shuttle. The pirn turns on a
            // spindle seated in the cheeks instead of resting on a flat oval.
            foreach (float side in sides)
            {
                V Hull(float u,float inset,float h)
                {
                    float width=23*Pow(Max(0,Sin(PI*u)),.66f);
                    return Up(center.Add(138*u-69,side*Max(0,width-inset)),h);
                }
                for (int i=0;i<28;i++)
                {
                    float a=i/28f,b=(i+1)/28f;
                    void Edge(float l,float h,float r,float z,uint tint) =>
                        Quad(Hull(a,l,h),Hull(b,l,h),Hull(b,r,z),Hull(a,r,z),tint);
                    Edge(3,-6,0,9,0x643123);
                    Edge(0,9,2,13,Brass);
                    Edge(2,13,9,13,0xc27741);
                    Edge(9,13,11,9,Umber);
                    Edge(11,9,11,-5,0x472129);
                }
            }
            Cord(center.Add(-54,0,2),center.Add(54,0,2),3,Brass,8);
            for (int i=0;i<23;i++)
            {
                float x=-34+i*3;
                float r=6+5*Sin(PI*(i+.5f)/23);
                Cord(center.Add(x-1.6f,0,3),center.Add(x+1.6f,0,3),r,i%6==0 ? Mix(dye,Thread,.35f) : dye,8);
            }
            Band(eye,5,4,eye,2,1.5f,Brass,12);
        }

        private static V Cloth(float x,float y)
        {
            float bulge=9*Sin(x*.043f+y*.014f)+4*Sin(y*.072f)+4*Cos(x*.092f);
            return new V(x,y,35+bulge);
        }

        private void Sew(Handwork t)
        {
            GarmentPieces(t);
            for(int i=0;i<t.Order.Goal;i++)
            {
                var hole=t.Hole(i);
                var p=Cloth(hole.x,hole.y).Add(0,0,6);
                Band(p,6,5,Up(p,1.6f),4,3,Brass,16);
                Disk(p,4,3,Black,16);
                if (i>=t.Done) continue;
                if (t.Order.Id==Milestone.Fasten) Fastener(p,t);
                else if (i>0 && Connected(t,i))
                {
                    var last=t.Hole(i-1);
                    Stitch(Cloth(last.x,last.y).Add(0,0,7),p.Add(0,0,1),0);
                }
            }
            if (t.Done<t.Order.Goal && t.Step is TextileStep.Thread or TextileStep.Threading or TextileStep.Knot or TextileStep.Tying)
                ThreadNeedle(t);
            else if (t.Done<t.Order.Goal) Needle(t);
            var bobbin=new V(151,357,12);
            Band(bobbin,60,47,bobbin.Add(0,-12,22),60,47,Umber);
            for(int i=0;i<22;i++)
            {
                var p=bobbin.Add(0,-11-i*2.2f,23+i*5);
                Band(p,44,36,p.Add(0,-2,5),45,37,i%3==0?Gold:Thread);
            }
            var cap=bobbin.Add(0,-64,145);
            Band(cap.Add(0,7,-14),60,48,cap,60,48,Umber);
            Band(cap,60,48,Up(cap,3),56,44,0xd09758,36);
            Band(Up(cap,3),56,44,Up(cap,3),19,16,0x9b5634,36);
            Band(Up(cap,3),19,16,cap,16,13,0x663727);
            Disk(cap,16,13,Umber);
            for(int i=0;i<4;i++)
            {
                float r=29+i*6;
                Band(Up(cap,3.2f),r,.79f*r,Up(cap,3.2f),r-1,.79f*r-1,0xb87948,32);
            }
            if (t.Order.Id!=Milestone.Fasten) return;
            for(int i=t.Done;i<3;i++)
            {
                var button=new V(1112+i%2*66,277+i*83,4);
                Fastener(Up(button,9),t);
            }
        }

        private static bool Connected(Handwork t,int i) =>
            t.Order.Id!=Milestone.Fasten && (t.Order.Id!=Milestone.Sew || i!=5);

        internal static V NeedleEye(Handwork t)
        {
            var anchor=t.Hole(Math.Min(t.Order.Goal-1,Connected(t,t.Done)?Math.Max(0,t.Done-1):t.Done));
            var next=t.Hole(Math.Min(t.Order.Goal-1,t.Done));
            float move=t.NeedleTravel;
            float dip=t.Slack;
            float reach=anchor.x+(next.x-anchor.x)*move+66-49*dip;
            float rise=anchor.y+(next.y-anchor.y)*move-64+35*dip;
            if (t.Pulling) { reach=t.ThreadX; rise=t.ThreadY; }
            return new V(reach,rise,120-47*dip);
        }

        private void Needle(Handwork t)
        {
            var anchor=t.Hole(Math.Min(t.Order.Goal-1,Connected(t,t.Done)?Math.Max(0,t.Done-1):t.Done));
            var next=t.Hole(Math.Min(t.Order.Goal-1,t.Done));
            float move=t.NeedleTravel;
            float dip=t.Slack;
            var eye=NeedleEye(t);
            if (t.Trails && t.Step is TextileStep.Piercing or TextileStep.Tightening)
            {
                for (int i=1;i<=3;i++)
                {
                    var shadow=eye.Add(-i*12*move, (anchor.y-next.y)*.18f*i*move, -2*i);
                    Cord(shadow,shadow.Add(-35,68,-23),2.1f,Mix(0xfbf0c5,0x956659,i*.21f),5,.15f);
                }
            }
            // The eye follows the needle axis. Both points of the loose thread
            // pass through its centre, never through the shaft.
            V Eye(float a) => eye.Add(4*Cos(a)-3.6f*Sin(a),1.9f*Cos(a)+7.6f*Sin(a));
            for(int i=0;i<20;i++)
                Cord(Eye(i*Tau/20),Eye((i+1)*Tau/20),1.4f,0xe4ecee);
            var neck=Eye(PI/2);
            var tip=eye.Add(-48+31*dip,64-35*dip,-43);
            Cord(neck,tip,2.5f,0xb7cbd4,8,.09f);
            Cord(neck.Add(-1,0,1),tip.Add(0,0,1),.85f,0xfff8df,4,.15f);
            if (t.Done>0 || move>0)
            {
                var origin=Cloth(anchor.x,anchor.y).Add(0,0,6);
                if (move==1)
                {
                    var puncture=Cloth(next.x,next.y).Add(0,0,7);
                    if (t.Done>0 && Connected(t,t.Done)) Stitch(origin,puncture,t.Slack);
                    origin=puncture;
                }
                Stitch(origin,eye,t.Slack*.85f+.11f);
            }
            else Stitch(eye.Add(-98,-20,-12),eye,.4f);
            Cord(eye,eye.Add(12,-7,6),1.7f,Thread);
            Cord(eye.Add(12,-7,6),eye.Add(27,-6,1),1.7f,Thread,6,.5f);
        }

        private void Stitch(V a,V b,float slack)
        {
            V Point(float u)
            {
                float bow=Sin(u*PI);
                float x=a.x+(b.x-a.x)*u+slack*bow*23;
                float y=a.y+(b.y-a.y)*u-slack*bow*26;
                float h=a.h+bow*(11+slack*24)+u*(b.h-a.h);
                // A taut stitch crosses the raised rolled hem before entering its eyelet.
                float clear=Cloth(x,y).h+6+Min(1,bow*4)*5;
                return new V(x,y,Max(h,clear));
            }
            for(int j=0;j<12;j++) Cord(Point(j/12f),Point((j+1)/12f),2.9f,Thread);
        }
    }
}
