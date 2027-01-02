using System;
using static System.MathF;

namespace Workerborn
{
    internal sealed partial class BenchDrawing
    {
        private static uint Fabric(Handwork t,int part)
        {
            uint body = t.Blue ? 0x28728bu : 0x9d483eu;
            return (part, Garment.Option(t.Pattern,part)) switch
            {
                (1,1) => 0xe5cc98, (1,2) => 0x784032,
                (2,0) => 0x733d29, (2,1) => Mix(body,Thread,.36f),
                (3,1) => 0xf3ac55, (3,2) => 0x69351d, (3,0) => 0xbd8048,
                _ => body
            };
        }

        private void Fastener(V p,Handwork t)
        {
            var tint=Fabric(t,3);
            if (Garment.Option(t.Pattern,3)==2)
            {
                Cord(p.Add(-30,0,4),p.Add(24,0,4),6,tint);
                Cord(p.Add(6,-13,7),p.Add(6,13,7),4,Gold);
                return;
            }
            Band(p,15,13,Up(p,6),14,12,Umber);
            Disk(Up(p,6),14,12,tint);
            Band(Up(p,7),14,12,Up(p,7),11,9,Brass);
            foreach (var d in sides) Disk(Up(p,7).Add(d*5,0),2.5f,2,Umber,10);
            Cord(Up(p,8).Add(-5,0),Up(p,8).Add(5,0),1.3f,Thread);
        }

        // Tessellate the exact workpiece under the needle, with folded edges following
        // the same uneven fabric height as the holes. Add a stitched hem along the cuff.
        private void Panel(V a,V b,V c,V d,uint color,bool hem=false)
        {
            V At(float u,float v)
            {
                static float L(float l,float r,float f) => l+(r-l)*f;
                float x=L(L(a.x,b.x,u),L(d.x,c.x,u),v);
                float y=L(L(a.y,b.y,u),L(d.y,c.y,u),v);
                return Cloth(x,y).Add(0,0,a.h);
            }
            for(int i=0;i<16;i++)
            for(int j=0;j<12;j++)
            {
                float x=i/16f,y=j/12f,u=(i+1)/16f,v=(j+1)/12f;
                uint shade=Mix(color,Black,(i*3+j)%5*.014f);
                Quad(At(x,y),At(u,y),At(u,v),At(x,v),j==11 && hem?Mix(color,Umber,.4f):shade);
                if (j==11 && hem) Cord(At(x,y).Add(0,0,2),At(x+.04f,y).Add(0,0,2),1.4f,Thread,4);
            }
            for(int i=0;i<16;i++)
            {
                float x=i/16f,u=(i+1)/16f;
                void Edge(V l,V r) => Cord(l,r,2,Mix(color,Black,.45f),4);
                Edge(At(x,0),At(u,0)); Edge(At(x,1),At(u,1));
                Edge(At(0,x),At(0,u)); Edge(At(1,x),At(1,u));
            }
        }

        private void CutPanels(Handwork t)
        {
            for(int i=0;i<4;i++)
            {
                var (x,y,w,h)=Garment.Panel(i);
                bool cut=(t.Mask & 1<<i)!=0;
                uint color=Fabric(t,i==0?0:i==3?2:1);
                float f = i==t.LastPart ? Math.Clamp((float)((t.Elapsed-t.SuccessAt)/t.StrokeTime),0,1) : 1;
                if (!cut || f<1) Bar(new V(x,y,12),w+13,h+5,Mix(color,Black,.4f));
                float top=i==0 ? .9f : .97f, bottom=i==0 ? 1 : .73f;
                V Corner(int j) => new(x+(j is 0 or 3 ? -w : w)*(j<2 ? top : bottom),
                    y+(j<2 ? -h : h),cut?4*f:0);
                Panel(Corner(0),Corner(1),Corner(2),Corner(3),color,cut);
                if (cut && f>=1) continue;
                for(int j=0;j<4;j++)
                {
                    V a=Corner(j),b=Corner((j+1)%4);
                    V At(float u) => new(a.x+(b.x-a.x)*u,a.y+(b.y-a.y)*u,65);
                    for(int k=0;k<13;k++) Cord(At(k/13f),At((k+.6f)/13f),2,Thread,4);
                    if (!cut || j!=(int)(4*f)) continue;
                    var tip=At(4*f-j);
                    foreach (var sign in sides)
                    {
                        var grip=tip.Add(58,sign*14,24);
                        Cord(grip,tip.Add(-35,-sign*(5+5*Cos(f*37))),5,0xd5dbdf,6,.13f);
                        Band(grip,14,12,grip,9,7,Brass,16);
                    }
                }
            }
        }

        private void GarmentPieces(Handwork t)
        {
            if (t.Order.Id==Milestone.MendStrap)
            {
                Panel(new V(260,312,0),new V(985,312,0),new V(985,430,0),new V(260,430,0),0x995432,true);
                Panel(new V(346,336,3),new V(926,336,3),new V(926,405,3),new V(346,405,3),0xe1b479,true);
                Band(new V(294,370,61),54,82,new V(294,370,61),42,70,Brass,12);
                return;
            }
            if (t.Order.Id==Milestone.Mending)
            {
                Panel(new V(306,211,0),new V(933,281,0),new V(933,467,0),new V(306,520,0),0x476b71,true);
                for(int i=t.Done;i<t.Order.Goal;i++)
                {
                    var h=t.Hole(i);
                    var p=Cloth(h.x,363+12*Sin(i*1.4f)).Add(0,0,4);
                    Cord(p.Add(-32,-5),p.Add(32,4),6,Black,6,.5f);
                }
                return;
            }
            uint body=Fabric(t,0);
            foreach (float sign in sides)
            {
                float gap=t.Order.Id==Milestone.Pattern ? 29 :
                    t.Order.Id==Milestone.Sew ? 29*(1-Math.Clamp((t.Done-(sign<0?0:5))/(sign<0?5f:4f),0,1)) : 0;
                V P(float x,float y,float h=0) => new(640+sign*x,y,h);
                Panel(P(0,216),P(152,237),P(146,553),P(0,553),body,true);
                Panel(P(152+gap,237),P(250+gap,286),P(318+gap,487),P(221+gap,502),Fabric(t,1),true);
                Panel(P(152+gap,237),P(221+gap,502),P(148+gap,411),P(150+gap,385),Fabric(t,1));
                Panel(P(0,214,3),P(152,233),P(151,287),P(0,282),Fabric(t,2),true);
                Panel(P(0,213,7),P(48,219),P(0,283),P(0,248),Black);
                Panel(P(46,211,10),P(78,224),P(49,291),P(1,283),Mix(body,Thread,.3f),true);
            }
            Panel(new V(622,291,3),new V(658,291,3),new V(658,549,3),new V(622,549,3),Mix(body,Black,.23f),true);
        }
    }
}
