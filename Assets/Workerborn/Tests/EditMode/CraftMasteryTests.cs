using System;
using System.Linq;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class CraftMasteryTests
    {
        private static WorkOrder Order(Milestone id) => Enumerable.Range(1, 6)
            .SelectMany(SettlementStory.Chapter).Concat(SettlementStory.Jobs).Single(w => w.Id == id);

        private static void Advance(Handwork t, int ticks = 60)
        {
            for (int i = 0; i < ticks && !t.Complete; i++) t.Advance(1d/60);
        }

        private static void Tap(Handwork t, int action)
        {
            t.Press(action);
            t.Release();
        }

        [Test]
        public void OldProfilesCanLearnAndUpgradeTheNewSkillsWithoutRenumbering()
        {
            var save = new VillageState().Export();
            save.ap = 100;
            save.skillRanks = save.skillRanks.Where(row => (int)row.skill < 16).ToArray();
            var state = VillageState.Restore(save);
            foreach (SkillId id in new[] { SkillId.Sewing, SkillId.Weaving, SkillId.Smithing, SkillId.HandTools, SkillId.KnifeWork })
            {
                Assert.That(state.IsSkillLearned(id),Is.False);
                Assert.That(state.TryUpgradeSkill(id),Is.False);
                Assert.That(state.LearnSkill(id,1),Is.True);
                int ap = state.AP, cost = state.NextSkillGradeCostFor(id);
                Assert.That(state.TryUpgradeSkillToNextGrade(id),Is.True);
                Assert.That(state.AP,Is.EqualTo(ap-cost));
                state = VillageState.Restore(state.Export());
                Assert.That(state.RankOf(id),Is.EqualTo(11));
                Assert.That(SkillProgression.CanActivate(id),Is.False);
            }
        }

        [Test]
        public void AssistedSpinningReleasesAtFirstAndLaterContinuesAfterATap()
        {
            var t = new Handwork(Order(Milestone.Spin),rank:21);
            t.Press(0);
            Advance(t,120);
            Assert.That(t.SpinRunning,Is.True);
            Assert.That(t.Done,Is.GreaterThan(0));
            t.Release();
            Advance(t,450);
            Assert.That(t.SpinRunning,Is.False);
            Assert.That(t.Complete,Is.False);
            var skilled = new Handwork(t.Order,rank:51);
            Tap(skilled,0);
            Advance(skilled,360);
            Assert.That(skilled.Complete,Is.True);
        }

        [Test]
        public void FollowUpActionsUseTheRemainingHolesAndAlternateBothEnds()
        {
            var sow = new Handwork(Order(Milestone.Sow),rank:51);
            Tap(sow,2);
            Advance(sow,120);
            Assert.That(sow.Mask,Is.EqualTo((1 << sow.Order.Goal)-1));
            Assert.That(sow.Complete,Is.True);
            var wash = new Handwork(Order(Milestone.Wash),rank:36);
            Tap(wash,0);
            Tap(wash,0);
            Advance(wash);
            Assert.That(wash.Done,Is.Zero);
            Tap(wash,1);
            Advance(wash);
            Assert.That(wash.Done,Is.EqualTo(3));
            Assert.That(wash.Next,Is.Zero);
        }

        [Test]
        public void LoosePickOnlyCountsOnContactAndTheShedChangesAfterReturn()
        {
            var t = new Handwork(Order(Milestone.Weave));
            Tap(t, Handwork.ShuttleGoal);
            Assert.That(t.Shuttle, Is.Zero);
            Tap(t, Handwork.Treadle);
            Advance(t);
            t.Press(0);
            t.Slide(640);
            t.Release();
            Assert.That(t.Shuttle, Is.EqualTo(.5f).Within(.001f));
            t.Slide(1100);
            Assert.That(t.Step, Is.EqualTo(TextileStep.Throw));
            Tap(t, Handwork.ShuttleGoal);
            Advance(t);
            Assert.That(t.Shuttle, Is.EqualTo(1));
            Assert.That(t.Step, Is.EqualTo(TextileStep.Beat));
            Assert.That(t.Done, Is.Zero);
            float originalY = t.ReedY;
            Tap(t, Handwork.ReedIn);
            Advance(t, 6);
            Assert.That(t.ReedY, Is.GreaterThan(originalY));
            Assert.That(t.Done, Is.Zero);
            Advance(t);
            Assert.That(t.Done, Is.EqualTo(1));
            Assert.That(t.Step, Is.EqualTo(TextileStep.Return));
            Tap(t, Handwork.ReedIn);
            Tap(t, Handwork.ShuttleGoal);
            Assert.That(t.Done, Is.EqualTo(1));
            Tap(t, Handwork.ReedOut);
            Advance(t);
            Assert.That(t.PedalX, Is.GreaterThan(640));
            Assert.That(t.Shed, Is.Zero);
            Assert.That(t.DestinationX, Is.LessThan(640));
        }

        [Test]
        public void ReedFollowsTheHandAndOnlyAFullDragOrDeliberateTapCounts()
        {
            var t = new Handwork(Order(Milestone.Weave));
            Tap(t,Handwork.Treadle);
            Advance(t);
            Tap(t,Handwork.ShuttleGoal);
            Advance(t);
            var drawing = new BenchDrawing();
            drawing.Draw(t);
            float y = t.ReedY;
            t.GripReed(y);
            t.MoveReed(y + 40);
            Assert.That(t.ReedY,Is.EqualTo(y+40).Within(.01));
            Assert.That(drawing.Draw(t),Is.True);
            t.DropReed();
            Advance(t);
            Assert.That(t.ReedY,Is.EqualTo(y));
            Assert.That(t.Done,Is.Zero);
            t.GripReed(y);
            t.MoveReed(y+83);
            t.DropReed();
            Assert.That(t.Done,Is.EqualTo(1));
            Assert.That(t.Step,Is.EqualTo(TextileStep.Return));
            t.GripReed(t.ReedY);
            t.Release();
            Assert.That(t.Step,Is.EqualTo(TextileStep.Return));
            t.GripReed(t.ReedY);
            t.DropReed();
            Advance(t);
            Assert.That(t.Step,Is.EqualTo(TextileStep.Pedal));
        }

        [TestCase(1,32)]
        [TestCase(11,16)]
        [TestCase(21,8)]
        [TestCase(41,8)]
        [TestCase(61,1)]
        [TestCase(100,1)]
        public void OneVisibleActionPerManualPhase(int rank, int expected)
        {
            var town = Settlement.Start(3, null, 0);
            var board = new HandworkLayout();
            var task = new Handwork(Order(Milestone.Weave), town, rank:rank);
            int count = 0;
            for (int i = 0; i < 1000 && !task.Complete; i++)
            {
                board.Draw(task,town,-1);
                if (!task.Busy && !task.Settling)
                {
                    Assert.That(board.SingleAction, Is.GreaterThanOrEqualTo(0), task.Step.ToString());
                    Tap(task, board.SingleAction);
                    count++;
                }
                else Assert.That(board.SingleAction, Is.EqualTo(-1));
                task.Advance(.03);
            }
            Assert.That(task.Complete, Is.True);
            Assert.That(count, Is.EqualTo(expected));
            Assert.That(task.Value, Is.EqualTo(8));
        }

        [Test]
        public void ReleasingAutoLoomFinishesTheCurrentPickOnly()
        {
            var t = new Handwork(Order(Milestone.Weave),rank:45);
            t.Press(Handwork.ShuttleGoal);
            Advance(t, 90);
            Assert.That(t.Done, Is.InRange(1,4));
            t.Release();
            Advance(t,90);
            int stopped = t.Done;
            Assert.That(t.Step, Is.EqualTo(TextileStep.Throw));
            Advance(t,120);
            Assert.That(t.Done, Is.EqualTo(stopped));
            t.Press(Handwork.ShuttleGoal);
            Advance(t,600);
            Assert.That(t.Complete, Is.True);
        }

        [Test]
        public void NeedleAndThreadHaveSeparatePreparationsAndTension()
        {
            var t = new Handwork(Order(Milestone.Sew));
            Tap(t,0);
            Tap(t,Handwork.Tie);
            Assert.That(t.Step,Is.EqualTo(TextileStep.Thread));
            Tap(t,Handwork.Eye);
            Advance(t);
            Assert.That(t.Step,Is.EqualTo(TextileStep.Knot));
            Tap(t,Handwork.Tie);
            Advance(t);
            Tap(t,0);
            Assert.That(t.Done,Is.Zero);
            Advance(t,4);
            Assert.That(t.NeedleTravel, Is.InRange(.01f,.99f));
            var hole = t.Hole(0);
            t.MoveThread(float.NaN,hole.y);
            Assert.That(t.Pulling, Is.False);
            t.MoveThread(hole.x+5,hole.y);
            t.Release();
            Assert.That(t.Step,Is.EqualTo(TextileStep.Pull));
            t.MoveThread(hole.x+90,hole.y);
            Advance(t,8);
            Assert.That(t.Slack,Is.InRange(.01f,.99f));
            Advance(t);
            Assert.That(t.Done,Is.EqualTo(1));
            Assert.That(t.Step,Is.EqualTo(TextileStep.Pierce));
        }

        [TestCase(1,20)]
        [TestCase(11,18)]
        [TestCase(21,9)]
        [TestCase(31,5)]
        [TestCase(36,3)]
        [TestCase(41,3)]
        [TestCase(51,1)]
        [TestCase(100,1)]
        public void StorySeamStillConsumesOnlyOneOrder(int rank, int expected)
        {
            var town = Settlement.Start(3,null,0);
            var t = new Handwork(Order(Milestone.Sew),town,rank:rank);
            int count = 0;
            var layout = new HandworkLayout();
            for (int i = 0; i < 500 && !t.Complete; i++)
            {
                layout.Draw(t,town,-1);
                if (layout.SingleAction >= 0) { Tap(t,layout.SingleAction); count++; }
                t.Advance(.05);
            }
            Assert.That(t.Value, Is.EqualTo(9));
            Assert.That(t.Complete, Is.True);
            Assert.That(count, Is.EqualTo(expected));
        }

        [Test]
        public void TracingExtendsAShortRunOnlyAlongTheSeam()
        {
            var t = new Handwork(Order(Milestone.Sew), rank:41);
            t.Press(0);
            void Trace(int index)
            {
                var hole = t.Hole(index);
                t.MoveThread(hole.x, hole.y);
            }
            Trace(6);
            for (int i = 1; i <= 5; i++) Trace(i);
            t.Release();
            Trace(6);
            Advance(t,180);
            Assert.That(t.Done,Is.EqualTo(6));
            Assert.That(t.Step,Is.EqualTo(TextileStep.Pierce));
            Tap(t,6);
            Advance(t,180);
            Assert.That(t.Complete,Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MasterMotionCarriesTimeAcrossPhasesAtLowFrameRates(bool weaving)
        {
            var t = new Handwork(Order(weaving ? Milestone.Weave : Milestone.Sew),rank:100);
            Tap(t,t.Weaving ? Handwork.ShuttleGoal : 0);
            for (int i = 0; i < 15; i++) t.Advance(.1);
            Assert.That(t.Complete,Is.True);
            Assert.That(t.Value,Is.EqualTo(t.Order.Goal));
        }

        [Test]
        public void BusyTargetsStayVisibleButCannotBeActivated()
        {
            var town = Settlement.Start(1,null,0);
            var t = new Handwork(Order(Milestone.Pick),town,rank:51);
            var board = new HandworkLayout();
            Tap(t,t.Next);
            board.Draw(t,town,-1);
            Assert.That(t.Busy,Is.True);
            Assert.That(board.Art.Count(m => m.Kind == Ink.Picture && m.Content == t.Order.Icon),Is.GreaterThanOrEqualTo(5));
            Assert.That(board.Cycle(-1,1),Is.EqualTo(-1));
            Tap(t,t.Next);
            Assert.That(t.Done,Is.EqualTo(1));
            Advance(t,150);
            Assert.That(t.Complete,Is.True);
        }

        [Test]
        public void BatchCannotSkipAStoryStepSpendTwiceOrExceedStock()
        {
            var s = CampaignStoryTests.MarketTown();
            var work = s.WorkAt(WorkSite.Tailor);
            Assert.That(work.Id, Is.EqualTo(Milestone.Mending));
            var point = s.WorkPoint(work.Site);
            var command = s.WorkCommand(work);
            int old = s.Town.mended;
            Assert.That(s.TryCampAction(command, work.Goal*2, point), Is.False);
            Assert.That(s.TryCampAction(command, work.Goal, point), Is.True);
            Assert.That(s.RankOf(SkillId.Sewing),Is.EqualTo(1));
            s.LearnSkill(SkillId.Sewing,100);
            s = VillageState.Restore(s.Export(),s.Rules);
            work = s.WorkAt(WorkSite.Tailor);
            command = s.WorkCommand(work);
            var t = new Handwork(work,s.Town,rank:CraftMastery.RankFor(s,work));
            Assert.That(t.BatchSize, Is.EqualTo(6));
            Tap(t,0);
            Advance(t,90);
            Assert.That(s.Town.mended, Is.EqualTo(old+1));
            Advance(t,600);
            Assert.That(t.Complete, Is.True);
            Assert.That(t.Value, Is.EqualTo(work.Goal*6));
            Assert.That(s.TryCampAction(command,t.Value+work.Goal,point),Is.False);
            Assert.That(s.TryCampAction(command,t.Value,point),Is.True);
            Assert.That(s.TryCampAction(command,t.Value,point),Is.False);
            Assert.That(s.Town.mended,Is.EqualTo(old+7));
            var save = s.Export();
            save.campProjects.settlement.fabric = 11;
            s = VillageState.Restore(save,s.Rules);
            s.LearnSkill(SkillId.Weaving,100);
            work = s.WorkAt(WorkSite.Loom);
            command = s.WorkCommand(work);
            point = s.WorkPoint(work.Site);
            Assert.That(s.TryCampAction(command,work.Goal*2,point),Is.False);
            Assert.That(s.TryCampAction(command,work.Goal,point),Is.True);
            Assert.That(s.Town.fabric,Is.EqualTo(12));
            Assert.That(s.TryCampAction(s.WorkCommand(work),work.Goal,point),Is.False);
        }

        [Test]
        public void SkilledToolsRequireValidFirstActionAndStopAtEachStation()
        {
            var t = new Handwork(Order(Milestone.Cast),rank:100);
            Tap(t,0);
            Advance(t,120);
            Assert.That(t.Done,Is.Zero);
            t.Phase = Handwork.HammerTarget;
            Tap(t,0);
            Advance(t,120);
            Assert.That(t.Complete, Is.True);
            var blade = new Handwork(Order(Milestone.Forge),rank:100);
            blade.Phase = Handwork.HammerTarget;
            Tap(blade,0);
            Advance(blade,120);
            Assert.That(blade.Done,Is.EqualTo(blade.SideCount));
            Assert.That(blade.NeedFlip, Is.True);
            Assert.That(blade.Complete, Is.False);
            var water = new Handwork(Order(Milestone.Fill),rank:100);
            water.Press(0);
            Advance(water,60);
            Assert.That(water.Gauge, Is.EqualTo(.36).Within(.001));
            Assert.That(water.Complete, Is.False);
        }

        [Test]
        public void RepeatedWorkFinishesOneTargetAtATimeAndSuppressesTrailsOnRequest()
        {
            var town = Settlement.Start(4, null, 0);
            foreach(var id in new[]{Milestone.WeaveRoll,Milestone.HoneTools,Milestone.Mending,Milestone.Forage,Milestone.Chop})
            {
                town.food = town.wood = town.mended = town.fabric = town.sharpened = 0;
                var t = new Handwork(Order(id),town,rank:100,reducedMotion:true);
                Assert.That(t.Trails,Is.False);
                Assert.That(t.BatchSize,Is.GreaterThan(1));
                if (id==Milestone.Chop)
                    for(int i=0;i<100 && !t.StrikeReady;i++) t.Advance(.02);
                Tap(t,t.Weaving?Handwork.ShuttleGoal:t.Next>=0?t.Next:0);
                int last = 0;
                for(int i=0;i<1000 && !t.Complete;i++)
                {
                    t.Advance(.02);
                    Assert.That(t.BatchIndex-last,Is.InRange(0,1));
                    last=t.BatchIndex;
                }
                Assert.That(t.Complete,Is.True,id.ToString());
                Assert.That(t.Value,Is.EqualTo(t.Order.Goal*t.BatchSize));
            }
        }

        [Test]
        public void MaterialChoicesLockOnFirstCutAndSurviveAllFourAssemblyStages()
        {
            var town = Settlement.Start(3,null,0);
            var stock = new WorkshopProducts { version=1 };
            Assert.That(stock.Ready(Milestone.CutCloth),Is.False);
            foreach (var stage in new[]{Milestone.Spin, Milestone.Weave, Milestone.Dye, Milestone.Dry})
            {
                Assert.That(stock.Ready(stage),Is.True);
                stock.Finish(stage,0);
            }
            town.products=stock;
            for(int pattern=0;pattern<18;pattern++)
            {
                var cut = new Handwork(Order(Milestone.CutCloth),town);
                for(int i=1;i<=3;i++)
                    for(int k=0;k<Garment.Option(pattern,i);k++) Tap(cut,40+i);
                Assert.That(cut.Pattern,Is.EqualTo(pattern));
                Tap(cut,0);
                Tap(cut,41);
                for(int i=1;i<4;i++) Tap(cut,i);
                Advance(cut);
                Assert.That(cut.Complete,Is.True);
                Assert.That(cut.Value,Is.EqualTo(4+pattern));
                var products=town.products;
                products.Finish(Milestone.CutCloth,cut.Value);
                Assert.That(products.Ready(Milestone.CutCloth),Is.False);
                foreach(var stage in new[]{Milestone.Pattern,Milestone.Sew,Milestone.Fasten})
                {
                    Assert.That(products.Ready(stage),Is.True);
                    products.Finish(stage,0);
                }
                Assert.That(products.Has(Product.Coat),Is.True);
                Assert.That(products.Ready(Milestone.Deliver),Is.False);
                products.Finish(Milestone.Wash,0);
                products.Finish(Milestone.Rinse,0);
                products.Finish(Milestone.Hang,0);
                Assert.That(products.Ready(Milestone.Deliver),Is.True);
                products.Finish(Milestone.Deliver,0);
                Assert.That(products.pattern,Is.EqualTo(pattern));
                Assert.That(products.dye,Is.EqualTo(1));
                Assert.That(products.Has(Product.Coat),Is.False);
                Assert.That(products.Has(Product.Delivered),Is.True);
                Assert.That(Garment.Outfit(products).dyes.First().color,Is.EqualTo("indigo"));
            }
        }

        [Test]
        public void WorldProjectionUsesTheSameCoordinatesForDrawingPickingAndDragging()
        {
            var town=Settlement.Start(3,null,0);
            var layout=new HandworkLayout { InWorld=true };
            var t=new Handwork(Order(Milestone.CutCloth),town);
            layout.Draw(t,town,-1);
            for(int i=0;i<4;i++)
            {
                var p=Garment.Panel(i);
                float x=HandworkLayout.ScreenX(p.x), y=HandworkLayout.ScreenY(p.y);
                Assert.That(layout.At(x,y),Is.EqualTo(i));
                Assert.That(HandworkLayout.BenchX(x),Is.EqualTo(p.x).Within(.001));
                Assert.That(HandworkLayout.BenchY(y),Is.EqualTo(p.y).Within(.001));
            }
            var sewing=new Handwork(Order(Milestone.Sew),town,rank:21);
            for(int i=0;i<sewing.Order.Goal;i++)
            {
                layout.Draw(sewing,town,-1);
                var p=sewing.Hole(i);
                Assert.That(layout.At(HandworkLayout.ScreenX(p.x),HandworkLayout.ScreenY(p.y)),Is.EqualTo(i));
                Tap(sewing,i);
                Advance(sewing);
            }
        }

        [Test]
        public void RemoteSamplesAreBoundedAndCannotCommitOrMoveStocks()
        {
            var town=Settlement.Start(3,null,0);
            var cut=new Handwork(Order(Milestone.CutCloth),town);
            Tap(cut,41);
            Tap(cut,1);
            var sample=cut.Sample();
            var location=town.Point(cut.Order.Site,(0,0));
            Assert.That(sample.Near(town,(0,0),location),Is.True);
            Assert.That(sample.Near(town,(0,0),new FirePoint(100,100)),Is.False);
            var visible=new Handwork(cut.Order,town);
            visible.Present(sample);
            Assert.That(visible.Mask,Is.EqualTo(cut.Mask));
            Assert.That(visible.Pattern,Is.EqualTo(cut.Pattern));
            Assert.That(visible.Complete,Is.False);
            Assert.That(town.products.lots,Is.Zero);
            sample.threadX=float.NaN;
            Assert.That(sample.Near(town,(0,0),location),Is.False);
        }

        [TestCase(0,Milestone.Colour)]
        [TestCase(3,Milestone.Dye)]
        [TestCase(4,Milestone.Dry)]
        [TestCase(5,Milestone.Sort)]
        public void OlderTailorSaveResumesWithItsExistingWork(int previous,object expected)
        {
            var town=Settlement.Start(3,null,0);
            town.step=Array.FindIndex(SettlementStory.Chapter(3),o=>o.Id==Milestone.Colour)+previous;
            town.products=default;
            town.UpgradeProducts();
            int after=town.step;
            town.UpgradeProducts();
            Assert.That(town.step,Is.EqualTo(after));
            Assert.That(town.Current(false).Id,Is.EqualTo(expected));
            Assert.That(town.products.Ready(town.Current(false).Id),Is.True);
            if(previous==5)Assert.That(town.products.Has(Product.Coat),Is.True);
        }
    }
}
