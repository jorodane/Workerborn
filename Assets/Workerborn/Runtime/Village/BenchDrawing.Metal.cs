using System;
using static System.MathF;

namespace Workerborn
{
    internal sealed partial class BenchDrawing
    {
        private void Smelt(Handwork t)
        {
            const uint copper=0xcb6b39,tin=0xa8b3bd;
            for(int i=t.Left/3;i<t.WantedCopper/3;i++) Bar(new V(554+i*5,206-i*18,20+i*19),48,12,copper);
            for(int i=t.Right;i<t.WantedTin;i++) Bar(new V(734+i*5,197-i*15,20+i*18),28,11,tin);
            float lift=(float)t.Lift,tilt=(float)t.Tilt;
            float x=601-293*lift+248*tilt,y=359-105*lift+35*tilt;
            float h=14+185*lift+90*tilt;
            var foot=new V(x-tilt*42,y+42,h);
            var lip=new V(x+tilt*33,y-19,h+106);
            float rim=76-tilt*24;
            Crucible(foot, lip, rim, (float)t.Temperature);
            var bed=lip.Add(-3,6,-7);
            var amount=(float)(t.Left*t.LiquidCopper+t.Right*t.LiquidTin)/(t.WantedCopper+t.WantedTin);
            var hue=t.WantedTin==0?copper:t.WantedCopper==0?tin:0xe39b43;
            uint liquid=Hot(hue,t.Temperature);
            float volume=amount*(1-(float)t.Poured);
            if (volume>0) Pool(lip,rim,tilt,volume,liquid,(float)t.Elapsed);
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
            float fill=(float)t.Poured;
            var gate = Mould(t.Order.Id == Milestone.Bronze, fill, Hot(hue,t.IngotTemperature));
            if(tilt>=.82f && t.CanPour && t.Pressed(Handwork.Mould))
            {
                var mouth=lip.Add(108,2,3);
                var end=gate.Add(6,0,8);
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

        // Cross-sections of the free surface. Lowering the right lip uncovers
        // the left wall first, then draws a thinning tongue into the spout.
        private void Pool(V lip, float rim, float tilt, float volume, uint colour, float time)
        {
            float level = Sqrt(volume);
            float pour = Math.Clamp(tilt / .82f, 0, 1);
            float left = -69 * level + 71 * pour * (1-level);
            float right = 69 * level * (1-pour) + 108 * pour;
            V Point(float u, float side)
            {
                float x = left + (right-left)*u;
                float section = Sqrt(Max(0, 4*u*(1-u)));
                float wall = Sqrt(Max(0, 1-x*x/(78*78)));
                float width = Min(wall, section * Sqrt(level)) * (rim-10);
                float stream = (6 + 4*level) * pour * Math.Clamp((x-19)/38,0,1);
                float rise = (-46*(1-level)-7)*(1-pour) + pour*(3 - (1-u)*27);
                return Up(lip, rise).Add(x, side*Max(width,stream) + 3*pour*u);
            }
            for (int i=0;i<40;i++)
            {
                float a=i/40f,b=(i+1)/40f;
                float glint=.85f+.04f*Sin(15*a-time*3);
                uint glow=Mix(colour,0xffefb5,.1f+.09f*Sin(18*a-time*2));
                Quad(Point(a,-1),Point(b,-1),Point(b,-glint),Point(a,-glint),Mix(glow,Thread,.54f));
                Quad(Point(a,-glint),Point(b,-glint),Point(b,.91f),Point(a,.91f),glow);
                Quad(Point(a,.91f),Point(b,.91f),Point(b,1),Point(a,1),Mix(colour,0xcf5619,.47f));
            }
        }

        // Refractory clay, a flared pouring lip and a separate iron lifting band.
        // The beak is part of the wall so there is no flat triangle over the bowl.
        private void Crucible(V foot, V lip, float rim, float temperature)
        {
            const int facets = 48;
            const uint iron = 0x363139, clay = 0x835040;
            float kiln = Math.Clamp((temperature-400)/980, 0, 1);
            var dark = Mix(0x372432, 0xac4530, kiln);
            V Ring(float t, float radius, float angle, float spout = 0)
            {
                float a = Cos(angle), b = Sin(angle);
                float tip = Pow(Max(0, a), 32) * spout;
                float wobble = 1 + .009f*Sin(3*angle) + .005f*Sin(7*angle);
                return foot.Add((lip.x-foot.x)*t + radius*wobble*a + tip*22,
                    (lip.y-foot.y)*t + radius*(rim/90)*wobble*b + tip*2,
                    (lip.h-foot.h)*t - tip*4);
            }
            void Wall(float lo, float r0, float hi, float r1, uint colour, float s0=0, float s1=0)
            {
                for (int i=0; i<facets; i++)
                {
                    float a=i*Tau/facets, b=(i+1)*Tau/facets;
                    uint face = Mix(colour, Black, .042f*(1+Sin(29*a+lo)));
                    Quad(Ring(lo,r0,a,s0),Ring(lo,r0,b,s0),Ring(hi,r1,b,s1),Ring(hi,r1,a,s1),face);
                }
            }
            Disk(foot,56,46,Umber);
            Wall(0,56,.085f,64,dark);
            Wall(.085f,64,.14f,64,clay);
            Wall(.14f,64,.24f,69,dark);
            Wall(.24f,69,.43f,78,Mix(dark,clay,.5f));
            Wall(.43f,78,.61f,83,Mix(dark,clay,.75f));
            Wall(.61f,83,.64f,87,0x6d5b53);
            Wall(.64f,87,.79f,88,iron);
            Wall(.79f,88,.815f,85,0x967965);
            Wall(.815f,85,.88f,87,clay,0,.78f);
            Wall(.88f,87,.94f,92,0x925841,.78f,1);
            Wall(.94f,92,.99f,91,0xb3754c,1,1);
            Wall(.99f,91,1,88,0xd69361,1,1);
            Wall(1,88,1,81,0xc17d53,1,1);
            Wall(1,81,.96f,78,0x976045,1,1);
            Wall(.96f,78,.81f,76,0x58323a,1,.72f);
            Wall(.81f,76,.19f,54,dark,.72f);
            Disk(Ring(.19f,0,0),54,43,0x241b25,40);
            for (int i=0; i<9; i++) Stud(Ring(.71f,88,.16f+i*.35f), 4, 0xb48255);
            for (int j=0; j<2; j++)
            {
                float side = j==0 ? -1 : 1;
                V Lug(float u) => Ring(.715f,86,PI+side*.39f).Add(-u*25,0,u*10);
                Cord(Lug(0),Lug(1),7,iron,10);
                Stud(Lug(.85f),5,Brass);
            }
            V Handle(float u) => Ring(.715f,86,PI+.39f*Cos(u)).Add(-23-29*Sin(u),0,10+13*Sin(u));
            for (int i=0;i<18;i++)
                Cord(Handle(i*PI/18),Handle((i+1)*PI/18),6,i>=4 && i<14 ? 0x8c5741u : iron,8);
        }

        internal void DrawMould(bool tap, float fill, uint color)
        {
            Points.Clear(); Colours.Clear();
            Mould(tap, fill, color);
        }

        internal void FinishedTap()
        {
            Points.Clear(); Colours.Clear();
            TapBlank(4);
        }

        private V Mould(bool tap, float fill, uint cast)
        {
            var box = new V(893,385,36);
            Bar(box,176,65,0x704439);
            Bar(Up(box,6),168,56,0xc69462);
            foreach (float side in sides)
            {
                var beam = Up(box,10).Add(0,side*59);
                Bar(beam,176,5,0x87553b);
                Bar(Up(box,10).Add(side*171,0),5,55,0x87553b);
                foreach (float other in sides)
                {
                    var brace = beam.Add(other*156,0,2);
                    Bar(brace,14,6,0x4c4241);
                    Stud(Up(brace,1),4,0xe1ac69);
                }
            }
            var gate = new V(747,385,45);
            V At(float u,float v,float rise) => Up(gate.Add(292*u, v*(tap ? Handwork.TapRadius(u) : 28)),rise);
            for(int i=0;i<64;i++)
            {
                float a=i/64f,b=(i+1)/64f;
                Quad(At(a,-1,0),At(b,-1,0),At(b,1,0),At(a,1,0),Black);
                foreach (float side in sides)
                    Quad(At(a,side,0),At(b,side,0),At(b,side*1.19f,2),At(a,side*1.19f,2),
                        side>0 ? 0x99603bu : 0x55312au);
                if (fill <= a) continue;
                b = Min(b,fill);
                Quad(At(a,-1,4),At(b,-1,4),At(b,1,4),At(a,1,4),cast);
            }
            if (tap)
            {
                for(int i=0;i<4;i++)
                {
                    float u=Handwork.NeckU(i), sign=i%2==0 ? -1 : 1;
                    V Neck(float d) => At(u,sign,.6f).Add(0,sign*d);
                    var end=Neck(26);
                    Cord(Neck(0),end,4,Umber,6,1.8f);
                    Disk(end,9,8,Black,12);
                    float f=Math.Clamp((fill-u)*9,0,1);
                    if (f>0) Cord(Up(Neck(0),4),Up(Neck(26*f),4),3.4f,cast,6,1+.8f*f);
                    if (f>=1) Disk(Up(end,5),8,7,cast,12);
                }
            }
            return gate;
        }

        private void AnvilFace()
        {
            // A polished face plate set back from the forged horn. The square
            // hardy hole, worn edges and shallow scars stay put as the work moves.
            var face = new V(594,340,352);
            Bar(face,202,78,0x635e61);
            Bar(Up(face,5),200,76,0x85858a);
            for (int i=0;i<96;i++)
            {
                var a = Up(face,6).Add(160*Sin(i*2.39f),70*Cos(i*3.2f));
                Tri(a,a.Add(8,1.2f),a.Add(18+16*Cos(i*.6f),Sin(i*9)*3),
                    i%3==0 ? 0x76747bu : 0x949297u);
            }
            var hole=Up(face,7).Add(-169,-47);
            Bar(hole,13,12,0x59565c);
            Bar(Up(hole,2),10,9,0x252531);
            Disk(hole.Add(0,31,1),7,6,0x38363e);
        }

        private void Whetstone(V p)
        {
            // A wet two-grit stone. Rounded, chipped shoulders leave a coarse
            // base visible underneath the finer working face.
            V Corner(int i,float inset,float height)
            {
                float a=(i%16)*Tau/16;
                float X(float v) => Sign(v)*Pow(Abs(v),.42f);
                return Up(p,height).Add(X(Cos(a))*(32-inset),X(Sin(a))*(49-inset));
            }
            for(int i=0;i<16;i++)
            {
                int j=i+1;
                void Layer(float a,float h,float b,float k,uint tint) =>
                    Quad(Corner(i,a,h),Corner(j,a,h),Corner(j,b,k),Corner(i,b,k),tint);
                Layer(2,-20,0,-15,0x48393b);
                Layer(0,-15,0,-8,0x733f32);
                Layer(0,-8,1,1,0x445969);
                Layer(1,1,4,4,0xafbcb7);
                Tri(Up(p,4),Corner(i,4,4),Corner(j,4,4),0x778d95);
            }
            for (int i=0;i<34;i++)
            {
                var grain=Up(p,4.5f).Add(21*Sin(i*58),39*Sin(i*21));
                Tri(grain,grain.Add(6,1),grain.Add(4,-.6f),i%3==0 ? 0x596e76u : 0x9aa5a3u);
            }
            foreach(float side in sides)
                Cord(Up(p,5).Add(-24,side*32),Up(p,5).Add(24,side*32),1,0x59656e,4);
        }

        private void TapBlank(int trimmed)
        {
            const uint bronze=0xba6935;
            var start=new V(465,358,376);
            V Body(float u,float angle)
            {
                float radius=Handwork.TapRadius(u)*1.15f;
                return Up(start.Add(345*u, radius*Cos(angle)),radius*.62f*Sin(angle));
            }
            for(int i=0;i<64;i++)
            {
                float a=i/64f,b=(i+1)/64f;
                for(int j=0;j<16;j++)
                {
                    float l=j*Tau/16,r=(j+1)*Tau/16;
                    uint tint=Mix(bronze,Brass,.32f*Max(0,Sin(l))+.04f*Cos(i*.7f));
                    Quad(Body(a,l),Body(a,r),Body(b,r),Body(b,l),tint);
                    if (i==0 || i==63)
                    {
                        float u=i==0?0:1;
                        Tri(start.Add(345*u,0),Body(u,l),Body(u,r),0x95502d);
                    }
                }
            }
            var boss=Up(start.Add(345*.54f,0),16);
            Band(boss,21,18,Up(boss,9),18,16,bronze,24);
            Band(Up(boss,9),18,16,Up(boss,10),13,11,Brass,24);
            Disk(Up(boss,9),13,11,0x562e25);
            Disk(Up(boss,10),9,8,0x392626);
            for (int i=0;i<4;i++)
            {
                var gate=Handwork.TapGate(i);
                var root=new V(gate.x,gate.root,start.h+3);
                if (i<trimmed)
                {
                    Cord(root,root.Add(0,i%2==0?-6:6),4,0xf6be7a,8,.82f);
                    continue;
                }
                var nub=new V(gate.x,gate.end,root.h);
                Cord(root,nub,4,bronze,10,2.25f);
                Band(nub,11,10,Up(nub,6),9,8,bronze,10);
                Disk(Up(nub,6),9,8,0xe9a459,10);
            }
        }
    }
}
