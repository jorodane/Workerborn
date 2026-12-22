using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class TimberWorkTests
    {
        private static TimberSite Pine() => new TimberSite("pine", new TimberPoint(0f, 0f), ItemIds.Axe,
            4, 2.2f, .6f, 0f, .44f, 6.44f, .19f, new[]
            {
                new TreeProduct("branch", 70, 1),
                new TreeProduct(ItemIds.PineCone, 24, 1),
                new TreeProduct(ItemIds.PineSapling, 6, 1)
            });

        private static VillageState Worker()
        {
            var state = new VillageState();
            state.Inventory.TryAdd(ItemIds.Axe, 1);
            state.TryEquip(state.Inventory.Entries.Single().Id);
            return state;
        }

        private static TimberPose RestPose(TimberSite site, float yaw, float pitch)
        {
            float center = site.Section(TimberPart.Trunk).Center;
            return TimberPose.AtTilt(site.RestPoint(center, yaw, pitch), site.RestHeight(center, pitch), yaw, pitch);
        }

        private static TimberResult CompleteCut(System.Func<TimberResult> swing)
        {
            for (int i = 0; i < 100; i++)
            {
                var result = swing();
                if (result != TimberResult.InProgress)
                    return result;
            }
            Assert.Fail("The cut never finished.");
            return TimberResult.Rejected;
        }

        [Test]
        public void FullyDismantledTreesStayRemovedAcrossDaysAndReloads()
        {
            var saved = new WoodlandSave
            {
                trees = new[] { new TimberTreeSave { id = "pine", felledDay = 1, parts = 0 } }
            };
            var work = new TimberWork(new[] { Pine() }, () => 0f, saved);
            work.StartDay(100);
            Assert.That(work.Capture().trees.Single().felledDay, Is.EqualTo(1));
            work = new TimberWork(new[] { Pine() }, () => 0f, work.Capture());
            work.StartDay(101);
            Assert.That(work.Capture().trees.Single().parts, Is.Zero);
            var order = new TimberOrder { action = TimberAction.Fell, target = "pine" };
            Assert.That(work.Perform(order, Worker(), "worker", new TimberPoint(0f, -1f), 0f, 101,
                _ => false, _ => true, _ => true, out _), Is.EqualTo(TimberResult.Rejected));
        }

        [Test]
        public void CampaignEraAdvanceAndWorldReloadRetainTheSameWoodland()
        {
            var rules = new VillageRules { MapId = "forest", MinutesPerSecond = 1f, ExpansionTitle = "Expand", DonationItemId = ItemIds.Branch };
            var sites = new Dictionary<string, string>();
            var record = new VillageCampaign(rules, sites, 0, -1).Export();
            record.woodland = new WoodlandSave
            {
                trees = new[] { new TimberTreeSave { id = "pine", felledDay = 1, parts = 0 } },
                logs = new[] { new TimberLogSave { id = "saved-log", sourceTree = "pine", sourcePart = TimberPart.Lower, point = new TimberPoint(2, 3) } }
            };
            var campaign = new VillageCampaign(rules, sites, 0, -1, record);
            campaign.ConfigureTimber(new[] { Pine() }, _ => true, _ => 0, () => 0);
            Assert.That(campaign.Connect("a", "Worker", out _), Is.True);
            campaign.World.expansionReady = true;
            Assert.That(campaign.Announce(CampaignAction.AnnounceEra, 1, out _), Is.True);
            Assert.That(campaign.Tick(1440), Is.True);
            Assert.That(campaign.World.era, Is.EqualTo(2));
            Assert.That(campaign.Woodland.trees.Single().felledDay, Is.EqualTo(1));
            Assert.That(campaign.Woodland.logs.Single().id, Is.EqualTo("saved-log"));
            campaign = new VillageCampaign(rules, sites, 0, -1, campaign.Export());
            campaign.ConfigureTimber(new[] { Pine() }, _ => true, _ => 0, () => 0);
            Assert.That(campaign.World.era, Is.EqualTo(2));
            Assert.That(campaign.Woodland.trees.Single().parts, Is.Zero);
            Assert.That(campaign.Woodland.logs.Single().sourceTree, Is.EqualTo("pine"));
        }

        [Test]
        public void DevelopmentCanClearAStandingTreeWithoutDeletingItsSavedTimber()
        {
            bool available = true;
            var site = Pine();
            var saved = new WoodlandSave
            {
                trees = new[] { new TimberTreeSave { id = site.Id, felledDay = 1, parts = 1 << (int)TimberPart.Stump } },
                logs = new[] { new TimberLogSave { id = "old-log", sourceTree = site.Id, sourcePart = TimberPart.Lower, point = new TimberPoint(2, 3) } }
            };
            var secondSite = new TimberSite("future", new TimberPoint(0, 1), ItemIds.Axe, 4, 2.2f, .6f, 0f, .44f, 6.44f, .19f, site.Products);
            var work = new TimberWork(new[] { site, secondSite }, () => 0f, saved, standingAvailable: _ => available);
            available = false;
            var worker = Worker();
            var strike = new TimberOrder { action = TimberAction.Strike, target = "future" };
            Assert.That(work.Perform(strike, worker, "worker", new TimberPoint(0, 0), 0, 2, _ => false, _ => true, _ => true, out _),
                Is.EqualTo(TimberResult.Rejected));
            Assert.That(work.Capture().trees.Single().Has(TimberPart.Stump), Is.True);
            Assert.That(work.Capture().logs.Single().id, Is.EqualTo("old-log"));
            Assert.That(work.Capture().logs.Single().sourceTree, Is.EqualTo(site.Id));
            // Development changes standing availability, not a previously harvested log or stump.
            worker.LearnSkill(SkillId.Woodcutting, SkillProgression.MaxRank);
            var split = new TimberOrder { action = TimberAction.Split, target = site.Id, part = TimberPart.Stump };
            Assert.That(CompleteCut(() => work.Perform(split, worker, "worker", new TimberPoint(0, -1), 0, 2,
                _ => false, _ => true, _ => true, out _)), Is.EqualTo(TimberResult.Succeeded));
            Assert.That(work.Capture().trees.Single().Has(TimberPart.Stump), Is.False);
        }

        [Test]
        public void ResumingACutRequiresOnlyTheUnfinishedPartAndChargesEachSwingOnce()
        {
            var worker = Worker();
            const int cost = 9;
            worker.SpendWorkStamina(worker.Stamina - cost);
            worker.SpendWorkStamina(TimberWork.CutStamina(cost, 0, 3500));
            Assert.That(worker.CanAffordWork(cost), Is.False);
            Assert.That(worker.CanAffordWork(TimberWork.CutStamina(cost, 3500)), Is.True);
            worker.SpendWorkStamina(TimberWork.CutStamina(cost, 3500, 7000));
            worker.SpendWorkStamina(TimberWork.CutStamina(cost, 7000, TimberWork.FullCut));
            Assert.That(worker.Stamina, Is.Zero);
        }

        [TestCase(0, 500, 20)]
        [TestCase(1, 600, 17)]
        public void FellingUsesEachImpactAndKeepsItsProgressAcrossSaves(int rank, int perHit, int hits)
        {
            var sites = new[] { Pine() };
            var worker = Worker();
            worker.LearnSkill(SkillId.Woodcutting, rank);
            int crownRolls = 0;
            var work = new TimberWork(sites, Roll);
            var order = new TimberOrder { action = TimberAction.Fell, target = "pine" };
            for (int i = 1; i < hits; i++)
            {
                Assert.That(Hit(), Is.EqualTo(TimberResult.InProgress));
                Assert.That(work.CutProgress(order), Is.EqualTo(i * perHit));
                Assert.That(work.Capture().CutProgress(order.action, order.target, order.part), Is.EqualTo(i * perHit));
                Assert.That(work.Capture().trees.Single().falling, Is.False);
                Assert.That(crownRolls, Is.Zero);
                if (i == 7)
                {
                    work = new TimberWork(sites, Roll, work.Capture());
                    work.StartDay(2);
                }
            }
            Assert.That(Hit(), Is.EqualTo(TimberResult.Succeeded));
            Assert.That(work.Capture().trees.Single().falling, Is.True);
            Assert.That(crownRolls, Is.GreaterThan(0));

            TimberResult Hit() => work.Perform(order, worker, "worker", new TimberPoint(0, -1), 0f, 2,
                _ => false, _ => true, _ => throw new System.InvalidOperationException("Crown products are pending until landing."), out _);
            float Roll()
            {
                crownRolls++;
                return 0f;
            }
        }

        [Test]
        public void FailedStrikeAndFailedDeliveryLeaveTheProductionSlotAvailable()
        {
            float roll = .8f;
            var work = new TimberWork(new[] { Pine() }, () => roll);
            var worker = Worker();
            var order = new TimberOrder { action = TimberAction.Strike, target = "pine" };
            bool delivered = false;
            worker.SpendWorkProgress(2, 0d, 1d);
            Assert.That(Perform(order, Receive), Is.EqualTo(TimberResult.Failed));
            Assert.That(work.Capture().trees, Is.Empty);
            Assert.That(delivered, Is.False);
            Assert.That(worker.Energy, Is.EqualTo(98));

            roll = .4f;
            Assert.That(Perform(order, _ => false), Is.EqualTo(TimberResult.Rejected));
            Assert.That(work.Capture().trees, Is.Empty);
            Assert.That(Perform(order, Receive), Is.EqualTo(TimberResult.Succeeded));
            Assert.That(delivered, Is.True);
            Assert.That(worker.Energy, Is.EqualTo(98));
            Assert.That(work.Capture().trees.Single().usedSlots, Is.EqualTo(1));

            TimberResult Perform(TimberOrder order, System.Func<List<TimberYield>, bool> deliver) =>
                work.Perform(order, worker, "worker", new TimberPoint(0, -1), 0, 1, _ => false, _ => true, deliver, out _);
            bool Receive(List<TimberYield> list)
            {
                delivered = true;
                Assert.That(list.Single().itemId, Is.EqualTo(ItemIds.Branch));
                return true;
            }
        }

        [Test]
        public void ATrunkSavedBeforeContactLoadsAtRestAndReleasesOnlyItsPendingProducts()
        {
            var site = Pine();
            var worker = Worker();
            worker.LearnSkill(SkillId.Woodcutting, SkillProgression.MaxRank);
            var work = new TimberWork(new[] { site }, () => 0f);
            var fell = new TimberOrder { action = TimberAction.Fell, target = site.Id };
            Assert.That(work.Perform(fell, worker, "worker", new TimberPoint(0, -1), 0f, 1, _ => false, _ => true, _ => false, out _),
                Is.EqualTo(TimberResult.Succeeded));
            Assert.That(work.Capture().trees.Single().landingPose.IsValid, Is.False);

            work = new TimberWork(new[] { site }, () => .99f, work.Capture(), _ => true, _ => 2f);
            var tree = work.Capture().trees.Single();
            Assert.That(tree.falling, Is.False);
            Assert.That(tree.restingPose.IsValid, Is.True);
            Assert.That(tree.restingPose.height, Is.EqualTo(2f + site.BarkRadius).Within(.001f));
            Assert.That(work.ReleaseCrownProducts((_, _, items) => items.Count > 0 && items.All(item => item.settled)), Is.True);

            work = new TimberWork(new[] { site }, () => .99f, work.Capture());
            Assert.That(work.Capture().trees.Single().restingPose, Is.EqualTo(tree.restingPose));
            Assert.That(work.ReleaseCrownProducts((_, _, _) => throw new System.InvalidOperationException("Products were already delivered.")), Is.False);
        }

        [Test]
        public void FellingRollsRemainingProductsAtTheCrownAndSittingProtectsTheStump()
        {
            var site = Pine();
            var work = new TimberWork(new[] { site }, () => 0f);
            var worker = Worker();
            worker.LearnSkill(SkillId.Woodcutting, 11);
            List<TimberYield> rewards = null;
            bool occupied = true;
            Assert.That(Perform(TimberAction.Strike), Is.EqualTo(TimberResult.Succeeded));
            Assert.That(rewards.Count, Is.EqualTo(1));
            rewards = null;
            Assert.That(Perform(TimberAction.Fell), Is.EqualTo(TimberResult.Succeeded));
            var tree = work.Capture().trees.Single();
            Assert.That(tree.Has(TimberPart.Stump), Is.True);
            Assert.That(tree.Has(TimberPart.Trunk), Is.True);
            Assert.That(tree.Has(TimberPart.Upper), Is.False);
            Assert.That(tree.falling, Is.True);
            Assert.That(tree.fallYaw, Is.EqualTo(0f));
            Assert.That(rewards, Is.Null);
            Assert.That(Perform(TimberAction.Split), Is.EqualTo(TimberResult.Rejected));
            Assert.That(work.ReleaseCrownProducts((_, _, _) => throw new System.InvalidOperationException("Trunk is still falling.")), Is.False);
            TimberPose impact = TimberPose.AtTilt(new TimberPoint(1.2f, 2.1f), 1.35f, -38f, 64f);
            Assert.That(work.RecordTrunkLanding(site.Id, impact), Is.True);
            Assert.That(work.RecordTrunkLanding(site.Id, impact), Is.False);
            Assert.That(work.Capture().trees.Single().falling, Is.True);
            Assert.That(work.ReleaseCrownProducts((_, _, _) => false), Is.False);
            TimberPose restingPose = TimberPose.AtTilt(new TimberPoint(1.5f, 2.7f), .35f, -41f, 86f);
            Assert.That(work.SettlePiece(site.Id, TimberPart.Trunk, restingPose), Is.True);
            work = new TimberWork(new[] { site }, () => 0f, work.Capture());
            Assert.That(work.Capture().trees.Single().falling, Is.False);
            Assert.That(work.ReleaseCrownProducts((owner, stump, items) =>
            {
                Assert.That(owner, Is.EqualTo("worker"));
                Assert.That(stump, Is.EqualTo(site.Point));
                rewards = items;
                return true;
            }), Is.True);
            var crown = impact.ShiftAlongTrunk(site.Section(TimberPart.Trunk).Length * .25f);
            Assert.That(rewards.Count, Is.EqualTo(5));
            Assert.That(rewards.All(reward => reward.fromCrown && reward.settled && reward.point.DistanceSquared(crown.point) < .0001f &&
                System.Math.Abs(reward.crownHeight - crown.height) < .001f), Is.True);
            Assert.That(work.ReleaseCrownProducts((_, _, _) => throw new System.InvalidOperationException("Already delivered.")), Is.False);
            Assert.That(Perform(TimberAction.Split), Is.EqualTo(TimberResult.Rejected));
            Assert.That(work.Capture().trees.Single().Has(TimberPart.Stump), Is.True);

            occupied = false;
            Assert.That(Perform(TimberAction.Split, acceptYield: false), Is.EqualTo(TimberResult.Rejected));
            Assert.That(work.Capture().trees.Single().Has(TimberPart.Stump), Is.True);
            Assert.That(Perform(TimberAction.Split), Is.EqualTo(TimberResult.Succeeded));
            Assert.That(rewards.Single().itemId, Is.EqualTo(ItemIds.Timber));
            Assert.That(rewards.Single().quantity, Is.EqualTo(worker.TreeYield(2, 0f)));
            Assert.That(rewards.Single().point, Is.EqualTo(site.Point));
            Assert.That(work.Capture().logs, Is.Empty);
            var loaded = new TimberWork(new[] { site }, () => 0f, work.Capture());
            Assert.That(loaded.Capture().trees.Single().Has(TimberPart.Stump), Is.False);
            Assert.That(loaded.Capture().trees.Single().Has(TimberPart.Trunk), Is.True);
            Assert.That(loaded.Capture().trees.Single().restingPose, Is.EqualTo(restingPose));

            TimberResult Perform(TimberAction action, bool acceptYield = true) => CompleteCut(() => work.Perform(new TimberOrder { action = action, target = "pine" },
                worker, "worker", new TimberPoint(0, -1), 0, 1, _ => occupied, _ => true,
                yields => { rewards = yields; return acceptYield; }, out _));
        }

        [Test]
        public void SplittingPersistsTheRestingPosesOfBothHalvesAndTheirLogs()
        {
            float roll = 0f;
            var site = Pine();
            var worker = Worker();
            var work = new TimberWork(new[] { site }, () => roll);
            Assert.That(Perform(TimberAction.Fell, TimberPart.Trunk, new TimberPoint(-1f, 0f)), Is.EqualTo(TimberResult.Succeeded));
            var restingPose = new TimberPose(new TimberPoint(6f, 4f), .23f, Quaternion.CreateFromYawPitchRoll(.97f, 1.54f, .73f));
            TimberPoint middle = restingPose.point;
            Assert.That(Perform(TimberAction.Split, TimberPart.Trunk, middle), Is.EqualTo(TimberResult.Rejected));
            Assert.That(work.Capture().trees.Single().falling, Is.True);
            Assert.That(work.SettlePiece(site.Id, TimberPart.Trunk, default), Is.False);
            Assert.That(work.SettlePiece(site.Id, TimberPart.Trunk, restingPose), Is.True);
            Assert.That(work.SettlePiece(site.Id, TimberPart.Trunk, RestPose(site, 90f, 90f)), Is.False);
            var pinnedCenter = site.RestPoint(site.Section(TimberPart.Trunk).Center, 90f, 90f);
            Assert.That(Perform(TimberAction.Split, TimberPart.Trunk, pinnedCenter), Is.EqualTo(TimberResult.Rejected));

            roll = .98f;
            var cut = new TimberOrder { action = TimberAction.Split, target = site.Id, part = TimberPart.Trunk };
            Assert.That(work.Perform(cut, worker, "worker", middle, 0f, 1, _ => false, _ => true, _ => true, out _),
                Is.EqualTo(TimberResult.InProgress));
            Assert.That(work.Capture().trees.Single().Has(TimberPart.Trunk), Is.True);
            work = new TimberWork(new[] { site }, () => roll, work.Capture());
            Assert.That(work.CutProgress(cut), Is.EqualTo(1000));
            Assert.That(Perform(TimberAction.Split, TimberPart.Trunk, middle), Is.EqualTo(TimberResult.Succeeded));
            Assert.That(work.Capture().logs, Is.Empty);
            roll = 0f;
            work = new TimberWork(new[] { site }, () => roll, work.Capture());

            foreach (var part in new[] { TimberPart.Lower, TimberPart.Upper })
            {
                var section = site.Section(part);
                var beforePush = SectionPoint(section.Center);
                var settled = beforePush.ShiftAlongTrunk(part == TimberPart.Lower ? -.12f : .12f);
                var tree = work.Capture().trees.Single();
                Assert.That(tree.IsSeparating(part), Is.True);
                Assert.That(site.PoseOf(tree, part), Is.EqualTo(beforePush));
                Assert.That(Perform(TimberAction.Split, part, beforePush.point), Is.EqualTo(TimberResult.Rejected));
                Assert.That(work.SettlePiece(site.Id, part, settled), Is.True);
                Assert.That(work.SettlePiece(site.Id, part, beforePush), Is.False);
                Assert.That(site.PoseOf(work.Capture().trees.Single(), part), Is.EqualTo(settled));
                Assert.That(Perform(TimberAction.Split, part, settled.point), Is.EqualTo(TimberResult.Succeeded));
                work = new TimberWork(new[] { site }, () => roll, work.Capture());
                var logs = work.Capture().logs.Where(log => log.sourcePart == part).OrderBy(log => log.half).ToArray();
                Assert.That(logs.Length, Is.EqualTo(2));
                Assert.That(logs.All(log => log.sourceTree == site.Id && !log.moved && log.separating), Is.True);
                for (int i = 0; i < logs.Length; i++)
                {
                    var expected = settled.ShiftAlongTrunk(section.Half(i).Center - section.Center);
                    Assert.That(logs[i].point, Is.EqualTo(expected.point));
                    Assert.That(logs[i].cutPose, Is.EqualTo(expected));
                    var separated = expected.ShiftAlongTrunk(i == 0 ? -.1f : .1f);
                    Assert.That(work.SettlePiece(logs[i].id, TimberPart.Log, separated), Is.True);
                    var landed = work.Capture().logs.Single(log => log.id == logs[i].id);
                    Assert.That(landed.separating, Is.False);
                    Assert.That(landed.point, Is.EqualTo(separated.point));
                    Assert.That(landed.cutPose, Is.EqualTo(separated));
                }
            }

            var restored = new TimberWork(new[] { site }, () => roll, work.Capture());
            Assert.That(restored.Capture().trees.Single().restingPose, Is.EqualTo(restingPose));
            Assert.That(restored.Capture().logs.Select(log => log.cutPose), Is.EqualTo(work.Capture().logs.Select(log => log.cutPose)));

            TimberPose SectionPoint(float height)
            {
                var offset = Vector3.Transform(Vector3.UnitY, restingPose.Rotation) * (height - site.Section(TimberPart.Trunk).Center);
                return new TimberPose(new TimberPoint(middle.x + offset.X, middle.z + offset.Z), restingPose.height + offset.Y, restingPose.Rotation);
            }

            TimberResult Perform(TimberAction action, TimberPart part, TimberPoint point) => CompleteCut(() => work.Perform(
                new TimberOrder { action = action, target = site.Id, part = part }, worker, "worker", point,
                0f, 1, _ => false, _ => true, _ => true, out _));
        }

        [Test]
        public void LogLiftOwnershipRangeAndFailureOutputsAreEnforced()
        {
            float roll = 0f;
            var site = Pine();
            var work = new TimberWork(new[] { site }, () => roll);
            var worker = Worker();
            worker.LearnSkill(SkillId.Lifting);
            worker.LearnSkill(SkillId.Throwing);
            List<TimberYield> yields = null;
            var origin = new TimberPoint(0, -1);
            Assert.That(Perform(TimberAction.Fell, "pine", TimberPart.Stump, origin), Is.EqualTo(TimberResult.Succeeded));
            Assert.That(work.SettlePiece(site.Id, TimberPart.Trunk, RestPose(site, 0f, 90f)), Is.True);
            roll = .97f;
            Assert.That(Perform(TimberAction.Split, "pine", TimberPart.Stump, origin), Is.EqualTo(TimberResult.Failed));
            Assert.That(yields.Single().quantity, Is.EqualTo(5));
            Assert.That(yields.Single().itemId, Is.EqualTo(ItemIds.ScrapWood));
            Assert.That(work.Capture().logs, Is.Empty);

            roll = 0f;
            var middle = site.RestPoint(site.Section(TimberPart.Trunk).Center, 0f, 90f);
            Assert.That(Perform(TimberAction.Split, "pine", TimberPart.Trunk, middle), Is.EqualTo(TimberResult.Succeeded));
            Assert.That(work.SettlePiece(site.Id, TimberPart.Lower, site.PoseOf(work.Capture().trees.Single(), TimberPart.Lower)), Is.True);
            var lower = site.RestPoint(site.Section(TimberPart.Lower).Center, 0f, 90f);
            Assert.That(Perform(TimberAction.Split, "pine", TimberPart.Lower, lower), Is.EqualTo(TimberResult.Succeeded));
            var logs = work.Capture().logs;
            Assert.That(logs.Length, Is.EqualTo(2));
            Assert.That(Perform(TimberAction.Lift, logs[0].id, TimberPart.Log, lower), Is.EqualTo(TimberResult.Rejected));
            foreach (var log in logs)
                Assert.That(work.SettlePiece(log.id, TimberPart.Log, log.cutPose), Is.True);
            Assert.That(Perform(TimberAction.Lift, logs[0].id, TimberPart.Log, lower), Is.EqualTo(TimberResult.Succeeded));
            Assert.That(Perform(TimberAction.Lift, logs[1].id, TimberPart.Log, lower), Is.EqualTo(TimberResult.Rejected));
            Assert.That(Perform(TimberAction.Split, logs[0].id, TimberPart.Log, lower, "other"), Is.EqualTo(TimberResult.Rejected));
            Assert.That(Perform(TimberAction.Throw, null, TimberPart.Log, lower, aim: lower.Offset(0, 4f)), Is.EqualTo(TimberResult.Rejected));
            Assert.That(work.CountCarried("worker"), Is.EqualTo(1));

            worker.LearnSkill(SkillId.Throwing, 11);
            Assert.That(Perform(TimberAction.Throw, null, TimberPart.Log, lower, aim: lower.Offset(0, 4f)), Is.EqualTo(TimberResult.Succeeded));
            var airborne = work.Capture().logs.Single(row => row.id == logs[0].id);
            Assert.That(airborne.thrown, Is.True);
            Assert.That(airborne.carrier, Is.Null);
            Assert.That(airborne.point.z, Is.EqualTo(lower.z + 4f).Within(.001f));
            Assert.That(Perform(TimberAction.Lift, airborne.id, TimberPart.Log, airborne.point), Is.EqualTo(TimberResult.Rejected));
            work = new TimberWork(new[] { site }, () => roll, work.Capture());
            Assert.That(work.Capture().logs.Single(row => row.id == airborne.id).thrown, Is.True);
            var actualRest = TimberPose.AtTilt(lower.Offset(0, 2.1f), .23f, 27f, 75f);
            Assert.That(work.SettlePiece(airborne.id, TimberPart.Log, actualRest), Is.True);
            work = new TimberWork(new[] { site }, () => roll, work.Capture());
            var landed = work.Capture().logs.Single(row => row.id == airborne.id);
            Assert.That(landed.thrown, Is.False);
            Assert.That(landed.point, Is.EqualTo(actualRest.point));
            Assert.That(landed.throwRest, Is.EqualTo(actualRest));

            roll = .97f;
            Assert.That(Perform(TimberAction.Split, landed.id, TimberPart.Log, landed.point), Is.EqualTo(TimberResult.Failed));
            Assert.That(yields.Single().quantity, Is.EqualTo(5));
            Assert.That(yields.Single().itemId, Is.EqualTo(ItemIds.ScrapWood));
            Assert.That(work.Capture().logs.Length, Is.EqualTo(1));

            TimberResult Perform(TimberAction action, string target, TimberPart part, TimberPoint at, string who = "worker", TimberPoint aim = default) =>
                CompleteCut(() => work.Perform(new TimberOrder { action = action, target = target, part = part, destination = aim },
                    worker, who, at, 0f, 1, _ => false, _ => true, rewards => { yields = rewards; return true; }, out _));
        }

        [Test]
        public void TheServerSharesTheFelledTreeAndSavesHeldLogsAtTheCarrier()
        {
            var rules = new VillageRules { GuidedIncarnation = true };
            var campaign = new VillageCampaign(rules, new Dictionary<string, string>(), 0f, -1f);
            var site = Pine();
            campaign.ConfigureTimber(new[] { site }, _ => true, _ => 0f, () => 0f);
            foreach (string id in new[] { "first", "second" })
            {
                Assert.That(campaign.Connect(id, id, out var profile), Is.True);
                Assert.That(campaign.Perform(id, CampaignAction.DepartIncarnation, null, (int)IncarnationDeparture.KeepAppearance, false, out _), Is.True);
                Assert.That(campaign.Perform(id, CampaignAction.Incarnate, null, 0, false, out _), Is.True);
                var worker = Worker();
                worker.LearnSkill(SkillId.Lifting);
                var save = profile.character;
                save.inventory = worker.Inventory.Export();
                save.equipment = worker.Export().equipment;
                save.skillRanks = worker.Export().skillRanks;
            }

            var fell = new TimberOrder { action = TimberAction.Fell, target = site.Id };
            Assert.That(Hit("first", fell, out int firstCut), Is.EqualTo(TimberResult.InProgress));
            Assert.That(firstCut, Is.EqualTo(500));
            Assert.That(Hit("second", fell, out int sharedCut), Is.EqualTo(TimberResult.InProgress));
            Assert.That(sharedCut, Is.EqualTo(1000));
            Assert.That(Perform("first", fell), Is.True);
            Assert.That(Perform("second", fell), Is.False);
            Assert.That(campaign.SettleTimberMotion(site.Id, TimberPart.Trunk, RestPose(site, 0f, 84f), 1000, out _), Is.True);
            var split = new TimberOrder { action = TimberAction.Split, target = site.Id, part = TimberPart.Stump };
            campaign.Move("second", new SessionAvatar { x = .32f, z = 0, hasSeat = true, seatY = .415f, motion = (int)WorkerMotion.SeatSit });
            Assert.That(Perform("first", split), Is.False);
            campaign.Move("second", new SessionAvatar { x = .32f, z = 0, hasSeat = true, seatY = .415f, motion = (int)WorkerMotion.Idle });
            Assert.That(Perform("first", split), Is.False);
            campaign.Move("second", new SessionAvatar { x = .32f, z = 0, motion = (int)WorkerMotion.Idle });
            Assert.That(Perform("first", split), Is.True);
            Assert.That(campaign.Woodland.logs, Is.Empty);
            Assert.That(campaign.SharedGroundDrops.Single(drop => drop.itemId == ItemIds.Timber).quantity, Is.EqualTo(2));
            var tree = campaign.Woodland.trees.Single();
            SetPlayerPosition("first", tree.restingPose.point);
            Assert.That(Perform("first", new TimberOrder { action = TimberAction.Split, target = site.Id, part = TimberPart.Trunk }), Is.True);
            var lower = site.PoseOf(campaign.Woodland.trees.Single(), TimberPart.Lower);
            Assert.That(campaign.SettleTimberMotion(site.Id, TimberPart.Lower, lower, 1000, out _), Is.True);
            SetPlayerPosition("first", lower.point);
            Assert.That(Perform("first", new TimberOrder { action = TimberAction.Split, target = site.Id, part = TimberPart.Lower }), Is.True);
            var log = campaign.Woodland.logs.First();
            Assert.That(campaign.SettleTimberMotion(log.id, TimberPart.Log, log.cutPose, 1000, out _), Is.True);
            SetPlayerPosition("first", log.cutPose.point);
            SetPlayerPosition("second", log.cutPose.point);
            string logId = log.id;
            var lift = new TimberOrder { action = TimberAction.Lift, target = logId, part = TimberPart.Log };
            Assert.That(Perform("first", lift), Is.True);
            Assert.That(Perform("second", lift), Is.False);
            campaign.Move("first", new SessionAvatar { x = 12f, z = 4f, yaw = 90f });

            var saved = campaign.Export();
            Assert.That(campaign.Woodland.logs.Single(row => row.id == logId).carrier, Is.Not.Null);
            Assert.That(saved.woodland.logs.Single(row => row.id == logId).carrier, Is.Null);
            Assert.That(saved.woodland.logs.Single(row => row.id == logId).point.x, Is.EqualTo(13.25f).Within(.01f));
            campaign = new VillageCampaign(rules, new Dictionary<string, string>(), 0f, -1f, saved);
            campaign.ConfigureTimber(new[] { site }, _ => true, _ => 0f, () => 0f);
            Assert.That(campaign.Woodland.logs.Single(row => row.id == logId).point.x, Is.EqualTo(13.25f).Within(.01f));
            Assert.That(campaign.Woodland.trees.Single().Has(TimberPart.Stump), Is.False);

            bool Perform(string id, TimberOrder order) =>
                CompleteCut(() => Hit(id, order, out _)) != TimberResult.Rejected;
            TimberResult Hit(string id, TimberOrder order, out int cut) =>
                campaign.PerformTimber(id, campaign.Profile(id).character, order, 1000, null, out _, out _, out _, out cut);
            void SetPlayerPosition(string id, TimberPoint point)
            {
                var character = campaign.Profile(id).character;
                character.playerX = point.x;
                character.playerZ = point.z;
            }
        }
    }
}
