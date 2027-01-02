using System;
using static System.MathF;

namespace Workerborn
{
    internal sealed partial class BenchDrawing
    {
        private void ReedAndPedals(Handwork t, float half, int threads)
        {
            // Each warp end runs through a separate gap. The two wooden cheeks
            // swing with the comb, leaving the boat a clear passage underneath.
            float y = t.ReedY;
            foreach (float side in sides)
            {
                var pivot = new V(640+side*(half+164), 531, 94);
                var end = new V(640+side*(half+35), y, 156);
                Cord(pivot,end,7,Umber,8);
                Cord(Up(pivot,3),Up(end,3),4,0xba7542,8);
                Stud(pivot,11,Brass);
                Stud(end,9,Gold);
                float x = 640+side*490;
                float press = t.PedalX == x ? t.Shed : 0;
                var foot = new V(x,461+9*press,29-12*press);
                Cord(new V(x,255,4),foot,3,0x986137);
                Bar(foot,30,53,Umber);
                Bar(Up(foot,5),27,51,0xae5e2d);
                for (int i = -3; i <= 3; i++) Bar(Up(foot,7).Add(0,i*9),23,2,0xd59850);
                Stud(Up(foot,7).Add(0,-40),5,Brass);
            }
            for (int i = 0; i < threads; i++)
            {
                var tooth = new V(640-half+(i+.5f)*2*half/threads,y,144);
                Cord(tooth.Add(0,-15),tooth.Add(0,14),1.45f,i%5==0 ? Brass : 0xa7a08a,4);
            }
            foreach (float edge in sides)
            {
                var beam = new V(640,y+edge*15,150);
                Bar(beam,half+31,5,Umber);
                Bar(Up(beam,3),half+31,3,0xd88b47);
                foreach (float side in sides) Stud(Up(beam,5).Add(side*(half+20),0),4,Brass);
            }
            if (t.Mastery.Rank > 10 && t.Step == TextileStep.Returning && t.Travel < .5f)
            {
                for (int i = -3; i <= 3; i++)
                {
                    var p = new V(640+i*half*.28f, t.Fell-23+t.TakeUp, 135);
                    Cord(p,p.Add(i*2,8*(1-t.Travel*2)),1.4f,Thread,4,.1f);
                }
            }
        }

        private void MovingWeft(Handwork t, V start, V eye, uint dye)
        {
            // Once beaten in, the pick is part of the cloth. Only the short
            // tail at the far selvage still follows the shuttle.
            float beat = t.Packed ? 0 : t.Reed;
            float swing = Abs(eye.x-start.x);
            V At(float u)
            {
                float wave = Sin(PI*u);
                float y = start.y + (eye.y-start.y)*u;
                float taut = start.y - 25 + 2*wave;
                float sag = Min(34, swing*.065f) * wave * (1-beat);
                return new V(start.x+(eye.x-start.x)*u, y+(taut-y)*beat+sag,
                    82+wave*(9-8*beat)+5*Sin(16*PI*u)*beat);
            }
            for (int i=0;i<32;i++)
                Cord(At(i/32f),At((i+1)/32f),3.2f,dye);
            Cord(At(1),eye,2.6f,dye);
            if (!t.Trails || t.Step is not (TextileStep.Flying or TextileStep.Beating)) return;
            float dir = t.PickIndex%2==0 ? 1 : -1;
            for (int i=1;i<=3;i++)
            {
                float trail = dir*i*Min(52,swing*.19f)*(1-beat);
                uint shade = Mix(Gold,Umber,i*.21f);
                foreach (float side in sides)
                {
                    var p = eye.Add(-trail+51*dir,side*17,5);
                    Cord(p.Add(-48,0),p.Add(48,0),3,shade,5,.2f);
                    Cord(p.Add(48,0),p.Add(63,-17*side),2,shade);
                }
            }
        }

        private void WoundCloth(Handwork t,float half,uint dye)
        {
            if (t.Done < 5) return;
            float turns = t.Done - 4 - (t.Packed ? t.Reed : 0);
            float radius = 22 + turns*1.6f;
            var a = new V(640-half,550,55);
            Cord(a,a.Add(half*2,0),radius,dye,18);
            for (int i=0;i<20;i++)
            {
                float angle = i*Tau/20 + turns*.8f;
                if (Cos(angle)<0) continue;
                var p=a.Add(0,Sin(angle)*radius,Cos(angle)*radius);
                Cord(p,p.Add(half*2,0),1.6f,i%5==0 ? Gold : Mix(dye,Thread,.16f),4);
            }
        }

        private void ThreadNeedle(Handwork t)
        {
            var guide = new V(388,305,130);
            var spool = new V(184,307,155);
            bool threading = t.Step is TextileStep.Thread or TextileStep.Threading;
            float through = threading ? t.Travel : 1;
            float tighten = t.Step == TextileStep.Tying ? t.Travel : 0;
            var tail = guide.Add(-50+104*through,-7+14*through);
            V Loop(float a) => guide.Add(8*Cos(a),13*Sin(a));
            for (int i=0;i<18;i++) Cord(Loop(i*Tau/18),Loop((i+1)*Tau/18),2,0xeaf5f8);
            Cord(guide.Add(0,13),guide.Add(-31,123),3,0xc9dedf,8,.05f);
            for (int i=0;i<20;i++)
            {
                V Yarn(float u) => spool.Add((tail.x-spool.x)*u,(tail.y-spool.y)*u+
                    22*Sin(PI*u)*(1-through),-25*u);
                Cord(Yarn(i*.05f),Yarn((i+1)*.05f),2.6f,Thread);
            }
            if (threading) return;
            var knot = new V(280,326,159);
            float r = 19-15*tighten;
            Cord(knot,tail,2.2f,Gold);
            for(int i=0;i<20;i++)
                Cord(Circle(knot,r,r,i*Tau/20),Circle(knot,r,r,(i+1)*Tau/20),2.4f,Thread);
            Cord(knot.Add(r,0),knot.Add(r+21,16),2,Thread,5,.3f);
        }

        private void FinishedStack(Handwork t)
        {
            if (t.BatchSize < 2) return;
            for (int i=0;i<=t.BatchIndex;i++)
            {
                if (i==t.BatchIndex && !t.Changing) break;
                float blend = i==t.BatchIndex ? t.Exchange : 1;
                var p = new V(1132-325*(1-blend),241-i*14+109*(1-blend),165+i*11);
                if (t.Honing)
                {
                    Cord(p.Add(-68,0),p.Add(-15,0),7,Umber);
                    Bar(p.Add(19,0),39,6,0xa8afb3);
                    Bar(p.Add(19,3,1),39,1,Thread);
                }
                else
                {
                    uint shade = i%2==0 ? 0x963e30u : 0x205b65u;
                    Bar(p,60,21,Umber);
                    Bar(Up(p,3),58,18,shade);
                    Bar(Up(p,5).Add(-24,0),4,19,Gold);
                    Bar(Up(p,5).Add(24,0),4,19,Gold);
                }
            }
        }
    }
}
