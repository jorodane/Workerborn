using System;

namespace Workerborn
{
    internal sealed partial class HandworkLayout
    {
        private void WorkshopStatus(Handwork t)
        {
            if (!CraftMastery.Skill(t.Order).HasValue) return;
            float x = 984;
            Card(x, 603, 270, 92);
            Text(t.RankCaption, x+8, 612, 254, 27, 17, Gold);
            Bar(x+22, 644, 226, 1, Brass);
            string mode = t.BatchSize > 1 ? t.BatchCaption :
                t.Weaving ? t.Mastery.Rank > 60 ? "한 번에 끝까지" : t.CanHoldLoom ? "누르는 동안 연속 직조" :
                    t.Mastery.Rank > 20 ? "자동 바디질" : "한 줄씩 다지기" :
                t.Stitching && t.Tracing ? "솔기를 따라 긋기" :
                t.Spinning ? t.SpinAssist ? "속도 유지" : "직접 속도 조절" :
                t.Mastery.Run == int.MaxValue ? "끝까지 연속 작업" :
                t.Mastery.Run > 1 ? $"한 번에 {t.Mastery.Run}회" : "한 동작씩";
            Text(mode, x+10, 651, 250, 31, 17, t.Changing ? Gold : Sea);
        }

        private void TextileActions(Handwork t)
        {
            void Label(int id, string label, float x, float y)
            {
                Button(id, label, x-61, y-18, 122, 36);
                Action(id, x-61, y-18, 122, 36);
            }
            void Aim(int id, float x, float y)
            {
                float r = 21 + 4 * (float)Math.Cos(t.Elapsed * 5);
                Shape(Ink.Rim, x-r-2, y-r-2, r*2+4, r*2+4, Navy);
                Shape(Ink.Rim, x-r, y-r, r*2, r*2, hover == id ? Sea : Gold);
                Action(id, x-24, y-24, 48, 48);
            }

            switch (t.Step)
            {
                case TextileStep.Pedal:
                    Label(Handwork.Treadle, "발판 밟기", t.PedalX, 541);
                    Action(Handwork.Treadle, t.PedalX-54, 408, 108, 116);
                    break;
                case TextileStep.Throw:
                    float goal = t.DestinationX, y = t.WeftY;
                    bool hot = hover == Handwork.ShuttleGoal;
                    Shape(Ink.Disc, goal-27, y-27, 54, 54, hot ? Slate : Navy);
                    Shape(Ink.Rim, goal-27, y-27, 54, 54, hot ? Sea : Gold);
                    Text(t.Done % 2 == 0 ? "›" : "‹", goal-20, y-22, 40, 40, 30, Gold);
                    Action(Handwork.ShuttleGoal, goal-32, y-32, 64, 64);
                    taps.Add((0, t.ShuttleX-80, y-37, 160, 74));
                    break;
                case TextileStep.Beat:
                case TextileStep.Return:
                    int reed = t.Packed ? Handwork.ReedOut : Handwork.ReedIn;
                    float side = t.PickIndex % 2 == 0 ? -1 : 1;
                    Label(reed, t.Packed ? "바디 밀기" : "바디 당기기",
                        640 + side * (t.LoomWidth / 2 + 110), t.ReedY - 26);
                    Action(reed, 610-t.LoomWidth/2, t.ReedY-21, t.LoomWidth+60, 42);
                    break;
                case TextileStep.Thread:
                    Aim(Handwork.Eye, 388, 305);
                    Label(Handwork.Eye, "실 꿰기", 387, 247);
                    break;
                case TextileStep.Knot:
                    Aim(Handwork.Tie, 280, 326);
                    Label(Handwork.Tie, "매듭짓기", 280, 268);
                    break;
                case TextileStep.Pierce:
                    var hole = t.Hole(t.Done);
                    Aim(t.Done, hole.x, hole.y);
                    break;
                case TextileStep.Pull:
                    var target = t.PullTarget;
                    Aim(Handwork.DrawThread, target.x, target.y);
                    Label(Handwork.DrawThread, "실 당기기", target.x, target.y-49);
                    var point = t.Hole(t.Done);
                    taps.Add((Handwork.DrawThread,point.x-22,point.y-22,44,44));
                    break;
            }
        }
    }
}
