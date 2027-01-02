using System;
using System.Linq;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class CookingTests
    {
        private static readonly FirePoint Point = new(10, 9);
        private static readonly CookingPoint[] Slice = { new(0, .8f), new(0, -.8f) };
        private static readonly CookingPoint[] Stir = Enumerable.Range(0, 17).Select(i =>
            new CookingPoint(.65f * MathF.Cos(i * MathF.PI / 8), .65f * MathF.Sin(i * MathF.PI / 8))).ToArray();

        internal static void Configure(VillageRules rules)
        {
            rules.Story.supperIngredient = ItemIds.Mushroom;
            rules.Story.supperQuantity = 3;
            rules.Story.supperDish = "mushroom_soup";
            rules.Story.supperServings = 3;
            rules.Kitchen = new KitchenRules
            {
                pot = ItemIds.Pot, bowl = ItemIds.Bowl, secondsToBoil = 4,
                recipes = new[]
                {
                    new DishRecipe
                    {
                        id = "mushroom_soup", title = "Soup", minimumMl = 400, flavor = FoodFlavor.Earthy,
                        ratios = new[] { new IngredientRatio { id = ItemIds.Mushroom },
                            new IngredientRatio { id = VesselContents.Water, substitute = "stock", parts = 3 } },
                        steps = new[] { new CookingStep { motion = CookingMotion.Slice }, new CookingStep { motion = CookingMotion.Stir } }
                    },
                    new DishRecipe
                    {
                        id = "stock", title = "Stock", minimumMl = 600,
                        ratios = new[] { new IngredientRatio { id = VesselContents.Water, parts = 5 },
                            new IngredientRatio { id = ItemIds.Mushroom } },
                        steps = new[] { new CookingStep { motion = CookingMotion.Stir } }
                    }
                },
                mixedDish = new DishRecipe { id = "mixed", title = "Mixed", steps = new[] { new CookingStep { motion = CookingMotion.Stir } } }
            };
            // Short, deterministic recipes for the inventory and authority tests.
            foreach (var dish in rules.Kitchen.recipes) dish.secondsAtHeat = 6;
            rules.Kitchen.mixedDish.secondsAtHeat = 6;
            Assert.That(rules.Kitchen.Valid, Is.True);
        }

        [Test]
        public void MediumHeatNeedsBothWarmupAndCookingEvenAcrossAWorldRestore()
        {
            var s = Start();
            s.Rules.Kitchen.secondsToBoil = 24;
            var soup = s.Rules.Kitchen.recipes[0];
            soup.secondsAtHeat = 36;
            Do(s, CookingAction.Add, 1);
            Do(s, CookingAction.PourWater, 300);
            s.AdvanceKitchens(12);
            Assert.That(s.KitchenAt(Point).Temperature, Is.EqualTo(60).Within(.01));
            Assert.That(s.KitchenAt(Point).simmerSeconds, Is.Zero);
            s.AdvanceKitchens(30);
            Assert.That(s.KitchenAt(Point).simmerSeconds, Is.EqualTo(18).Within(.01));
            s = VillageState.Restore(s.Export(), s.Rules);
            for (int i = 0; i < 89; i++) s.AdvanceKitchens(.2f);
            Assert.That(s.KitchenAt(Point).Ready, Is.False);
            s.AdvanceKitchens(.2f);
            Assert.That(s.KitchenAt(Point).output.id, Is.EqualTo(soup.id));
        }

        [Test]
        public void JournalAndKitchenPickerShareAmountsAndStepOrder()
        {
            var kitchen = Start().Rules.Kitchen;
            var dish = kitchen.recipes[0];
            string first = dish.IngredientLabel(kitchen, dish.ratios[0]);
            string second = dish.IngredientLabel(kitchen, dish.ratios[1]);
            Assert.That(first, Does.EndWith(" 1개"));
            Assert.That(second, Is.EqualTo("물 300 mL"));
            Assert.That(dish.NumberedSteps(), Is.EqualTo("1. 재료를 손질합니다.\n2. 재료를 넣고 천천히 저어 줍니다."));
            dish.instructions = new[] { "물을 붓습니다.", "천천히 저어 줍니다." };
            Assert.That(dish.Directions(kitchen), Is.EqualTo(first + "  ·  " + second + "\n\n1. 물을 붓습니다.\n2. 천천히 저어 줍니다."));
        }

        [Test]
        public void KnifeWorkHasBoundedRunsAndAnAtomicMasterCut()
        {
            Assert.That(new CraftMastery(1).CutCount(0,5), Is.EqualTo(1));
            Assert.That(new CraftMastery(11).CutCount(0,10), Is.EqualTo(2));
            Assert.That(new CraftMastery(100).CutCount(0,5), Is.EqualTo(19));
            Assert.That(new CraftMastery(100).CutCount(90,6), Is.Zero);
            var s = Start();
            s.Camp.kitchen = true;
            Assert.That(s.Inventory.TryAdd(CampProjects.Meat, 1), Is.True);
            int before = s.Inventory.AvailableCount(ItemIds.Mushroom);
            var cmd = Command(s,CookingAction.Slice,entry:s.Inventory.Entries.First(e=>e.ItemId==ItemIds.Mushroom).Id);
            int other = s.Inventory.Entries.First(e=>e.ItemId==CampProjects.Meat).Id;
            cmd.secondCutEntry = other;
            cmd.percentages = new[] {25,25,25,25};
            Assert.That(s.TryCook(cmd,s.CuttingTable), Is.False);
            s.LearnSkill(SkillId.KnifeWork,100);
            cmd.secondCutEntry = cmd.entry;
            Assert.That(s.TryCook(cmd,s.CuttingTable), Is.False);
            Assert.That(s.Inventory.AvailableCount(ItemIds.Mushroom), Is.EqualTo(before));
            cmd.secondCutEntry = other;
            Assert.That(s.TryCook(cmd,s.CuttingTable), Is.True,s.LastMessage);
            Assert.That(s.KitchenAt(Point).Cuts.Length,Is.EqualTo(2));
            Assert.That(s.Inventory.AvailableCount(CampProjects.Meat),Is.Zero);
            Assert.That(s.Inventory.AvailableCount(ItemIds.Mushroom),Is.EqualTo(before-1));
            Assert.That(s.TryCook(cmd,s.CuttingTable),Is.False);
        }

        private static VillageState Start()
        {
            var rules = CampaignStoryTests.FireRules();
            Configure(rules);
            var state = CampaignStoryTests.PrepareFire(rules, Point);
            Assert.That(state.TryReportCampFire(state.Rules.Story.campLeaderId), Is.True);
            Assert.That(state.TrySetCookingPot(), Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.Mushroom, 6), Is.True);
            return state;
        }

        private static KitchenCommand Command(VillageState state, CookingAction action, int amount = 0, int entry = 0,
            CookingPoint[] path = null)
        {
            var fire = state.Fires.Single();
            if (action == CookingAction.Season && entry == 0)
                entry = state.Inventory.Entries.FirstOrDefault(e => e.ItemId == ItemIds.Salt)?.Id ?? 0;
            if (action == CookingAction.Add && entry == 0)
                entry = state.Inventory.Entries.First(e => e.ItemId == ItemIds.Mushroom).Id;
            return new KitchenCommand { point = fire.point, revision = fire.kitchen?.revision ?? 0, action = action,
                amount = amount, entry = entry, path = path };
        }

        private static void Do(VillageState state, CookingAction action, int amount = 0, int entry = 0, CookingPoint[] path = null)
        {
            var cmd = Command(state, action, amount, entry, path);
            Assert.That(state.TryCook(cmd, cmd.point), Is.True, action + " " + state.LastMessage);
        }

        private static int EmptyBowl(VillageState state)
        {
            InventoryEntry Find() => state.Inventory.Entries.FirstOrDefault(e =>
                e.ItemId == ItemIds.Bowl && !e.IsListed && e.Condition.contents.Empty);
            var bowl = Find();
            if (bowl != null) return bowl.Id;
            Do(state, CookingAction.TakeBowl);
            return Find().Id;
        }

        private static void Scoop(VillageState state, int ml = 300) =>
            Do(state, CookingAction.Portion, ml, EmptyBowl(state));

        internal static void MakeSoup(VillageState state)
        {
            Do(state, CookingAction.Add, 3);
            Do(state, CookingAction.PourWater, 900);
            state.AdvanceKitchens(10);
            for (int i = 0; i < 4; i++) Scoop(state);
            Assert.That(state.SupperBowls, Is.EqualTo(4));
        }

        [Test]
        public void BedrollsHuntCookingAndLampsLeadBackToTheFrozenShore()
        {
            var s = Start();
            s.Rules.Story.firstRebirthYears = 3;
            s.Rules.OutdoorGround = (_, _) => true;
            DishRecipe Dinner(string name, bool mushrooms)
            {
                var ratios = new System.Collections.Generic.List<IngredientRatio>
                {
                    new IngredientRatio { id = CampProjects.Meat },
                    new IngredientRatio { id = VesselContents.Water, parts = 3 }
                };
                if (mushrooms) ratios.Add(new IngredientRatio { id = ItemIds.Mushroom });
                return new DishRecipe { id = name, secondsAtHeat = 6, title = name, minimumMl = mushrooms ? 500 : 400,
                    ratios = ratios.ToArray(), steps = new[] { new CookingStep { motion = CookingMotion.Stir } } };
            }
            s.Rules.Kitchen.recipes = s.Rules.Kitchen.recipes.Concat(new[]
                { Dinner("forest_stew", true), Dinner("venison_broth", false) }).ToArray();
            void Act(string action, int arg = 0) =>
                Assert.That(s.TryCampAction(action,arg,Point), Is.True, action + " " + s.LastMessage);
            MakeSoup(s);
            Assert.That(s.TryServeSupper("leader"), Is.True);
            Assert.That(s.TryWakeAtHearth(Point), Is.False);
            Assert.That(s.TryCampAction("bed",360,Point), Is.False);
            Act("bed",180);
            Assert.That(s.CanRestAtHearth, Is.False);
            Act("bed",360);
            Assert.That(s.TryWakeAtHearth(Point), Is.True);
            Assert.That(s.CanObserveCampShortage || s.CanMakeWish, Is.False);
            Act("hunt");
            Assert.That(s.TryCampAction("hunt",0,Point), Is.False);
            Assert.That(s.Inventory.AvailableCount(CampProjects.Dagger), Is.EqualTo(1));
            Assert.That(s.TryCampAction("report",0,Point), Is.False);
            Assert.That(s.Inventory.TryAdd(CampProjects.Meat,4), Is.True);
            Act("report");
            var jobs = new System.Collections.Generic.List<QuestProgress>();
            QuestProgress.Read(s,"player","leader","well",jobs);
            Assert.That(jobs.Any(q=>q.Page==VillageQuestPage.CampShelter && q.Status==QuestProgressStatus.Active), Is.True);
            Assert.That(jobs.Any(q=>q.Page==VillageQuestPage.CampKitchen && q.Status==QuestProgressStatus.Active), Is.True);
            Act("fuel");
            Act("kitchen");
            Act("barracks");
            for (int i=0; i<CampProjects.Furniture; i++) Act("furnish", (i+2)*360 + 45);
            Assert.That(s.TryCampAction("logging",0,Point), Is.False);
            for (int i=0; i<3; i++)
            {
                Act("stock",i);
                string food = i == 0 ? ItemIds.Mushroom : CampProjects.Meat;
                var blade = Command(s, CookingAction.Slice, entry:s.Inventory.Entries.First(e=>e.ItemId==food).Id);
                blade.percentages = new[] { 4,96 };
                Assert.That(s.TryCook(blade,s.CuttingTable), Is.False);
                blade.percentages = new[] { 10,5,20,25,10,30 };
                Assert.That(s.TryCook(blade,default), Is.False);
                Assert.That(s.TryCook(blade,s.CuttingTable), Is.True, s.LastMessage);
                int total = 0;
                for (int j=0; j<blade.percentages.Length; j++)
                {
                    var piece = Command(s,CookingAction.AddSlice,j);
                    piece.recipeId = food;
                    Assert.That(s.TryCook(piece,Point), Is.True, s.LastMessage);
                    Assert.That(s.TryCook(piece,Point), Is.False);
                    total += blade.percentages[j];
                    s = VillageState.Restore(s.Export(),s.Rules);
                    Assert.That(s.KitchenAt(Point).Count(food), Is.EqualTo(total));
                }
                Assert.That(s.KitchenAt(Point).Cuts, Is.Empty);
                if (i==1) Do(s,CookingAction.Add,1);
                Do(s,CookingAction.PourWater,300);
                s.AdvanceKitchens(20);
                Assert.That(s.KitchenAt(Point).output.id, Is.EqualTo(s.Camp.Course));
                Scoop(s);
                Act("serve",i);
                Do(s,CookingAction.Discard);
                if (i<2) Act("move",(13+i)*360);
            }
            Act("cook");
            Assert.That(s.Camp.meals, Is.EqualTo(1));
            Act("dinner");
            Act("logging");
            Assert.That(s.IsSkillLearned(SkillId.Woodcutting), Is.True);
            Assert.That(s.TryCampAction("light",0,Point), Is.False);
            Assert.That(s.Inventory.TryAdd(ItemIds.Timber,3), Is.True);
            Act("light");
            Assert.That(s.CanMakeWish, Is.False);
            for (int i=0; i<4; i++)
            {
                Act("lamp",i);
                Assert.That(s.TryCampAction("lamp",i,Point), Is.False);
                s = VillageState.Restore(s.Export(),s.Rules);
            }
            Assert.That(s.Camp.Angle(2), Is.EqualTo(45));
            Assert.That(s.InWarmCamp(new FirePoint(20,10)), Is.True);
            Assert.That(s.SnowAt(new FirePoint(20,10)), Is.EqualTo(s.SnowOnGround));
            s.AdvanceSnow(30f);
            Assert.That(s.SnowAt(new FirePoint(20,10)), Is.False);
            Assert.That(s.CanMakeWish, Is.True);
            int day = s.Day;
            Assert.That(s.TryMakeWish("relic"), Is.True);
            Assert.That(s.Day, Is.GreaterThanOrEqualTo(day+3*s.Rules.Calendar.DaysPerYear));
            Assert.That(s.TryReceiveEraGoal(), Is.True);
            Assert.That(s.IsSkillLearned(SkillId.SoulGrowth), Is.True);
        }

        [Test]
        public void AtMostTwentySlicesOfAtLeastFivePercent()
        {
            var cut = new CutIngredient { id = ItemIds.Mushroom, percentages = Enumerable.Repeat(5,20).ToArray() };
            Assert.That(cut.Valid, Is.True);
            cut.percentages = Enumerable.Repeat(5,19).Concat(new[] { 2,3 }).ToArray();
            Assert.That(cut.Valid, Is.False);
        }

        [Test]
        public void MisplacedCampfireCanOnlyBeReclaimedOnceAndNeverMovesTheHearth()
        {
            var rules = CampaignStoryTests.FireRules();
            var s = CampaignStoryTests.PrepareFire(rules, new FirePoint(16, 9));
            Assert.That(s.HasCampFuel, Is.False);
            Assert.That(s.CanReclaimFire, Is.True);
            var progress = new System.Collections.Generic.List<QuestProgress>();
            QuestProgress.Read(s, "player", "leader", "well", progress, campLeader: "모이라");
            var tasks = progress.Single(q => q.Page == VillageQuestPage.CampWork).Objectives;
            Assert.That(tasks.Any(t => t.Text.Contains("회수")), Is.True);
            Assert.That(tasks.Any(t => t.Text.Contains("점화")), Is.False);
            Assert.That(s.TryReclaimFire("other"), Is.False);
            var old = s.ExportWorld();
            Assert.That(s.TryReclaimFire("leader"), Is.True);
            Assert.That(old.fires.Length, Is.EqualTo(1));
            Assert.That(s.Fires, Is.Empty);
            Assert.That(s.TryReclaimFire("leader"), Is.False);
            Assert.That(s.Inventory.Count(ItemIds.Branch), Is.EqualTo(5));
            Assert.That(s.HasCampFuel, Is.True);
            Assert.That(s.TryStartIgnition(new HeatSource { point = Point, recipe = "campfire" }, Point, out var trial), Is.True);
            for (int i = 0; i < 80 && trial.Result == IgnitionResult.Fanning; ++i) trial.Fan(.18 * i);
            Assert.That(s.TryLightFire(trial), Is.True);
            Assert.That(s.TryReclaimFire("leader"), Is.False);
            Assert.That(s.CampFireLit, Is.True);
        }

        [TestCase(1500)]
        [TestCase(1800)]
        public void WateryCampSoupKeepsItsIdentityInBowlsAndCountsForSupper(int water)
        {
            var s = Start();
            var soup = s.Rules.Kitchen.recipes[0];
            soup.allowDilution = soup.knownByDefault = true;
            Do(s, CookingAction.Add, 3);
            Do(s, CookingAction.PourWater, water);
            s.AdvanceKitchens(10);
            var output = s.KitchenAt(Point).output;
            Assert.That(output.id, Is.EqualTo("mushroom_soup"));
            Assert.That(s.Rules.Kitchen.Name(output), Is.EqualTo("묽은 Soup"));
            for (int i = 0; i < 3; i++) Scoop(s);
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.Inventory.Entries.Count(e => e.Condition.contents.diluted), Is.EqualTo(3));
            Assert.That(s.CanServeSupper, Is.True);
            Assert.That(s.TryServeSupper("leader"), Is.True);
            Assert.That(s.KitchenAt(Point).Volume, Is.EqualTo(water - 600));
        }

        [Test]
        public void AFinishedSoupToppedUpWithWaterCanBeServedAfterReheating()
        {
            var s = Start();
            s.Rules.Kitchen.recipes[0].allowDilution = true;
            Do(s, CookingAction.Add, 2);
            Do(s, CookingAction.PourWater, 600);
            s.AdvanceKitchens(10);
            Assert.That(s.KitchenAt(Point).output.diluted, Is.False);
            Do(s, CookingAction.TakeJug);
            int jug = s.Inventory.Entries.Single(e => e.ItemId == ItemIds.WaterJug).Id;
            Do(s, CookingAction.Pour, 100, jug);
            Assert.That(s.KitchenAt(Point).Ready, Is.False);
            Assert.That(s.KitchenAt(Point).Temperature, Is.EqualTo(20 + 80 * 800f / 900).Within(.01));
            s.AdvanceKitchens(6);
            Assert.That(s.KitchenAt(Point).Ready, Is.False);
            s.AdvanceKitchens(.45f);
            Assert.That(s.KitchenAt(Point).output.diluted, Is.True);
            for (int i = 0; i < 3; i++) Scoop(s);
            Assert.That(s.CanServeSupper, Is.True);
        }

        [Test]
        public void HeatAndGuidePersistThroughSaveAndOnlyAFinishedBatchChangesTheRevision()
        {
            var s = Start();
            var soup = s.Rules.Kitchen.recipes[0];
            var guide = Command(s, CookingAction.SelectRecipe);
            guide.recipeId = soup.id;
            Assert.That(s.TryCook(guide, Point), Is.False);
            s.LearnRecipe(soup.id);
            Assert.That(s.TryCook(guide, Point), Is.True);
            Do(s, CookingAction.Add, 1);
            Do(s, CookingAction.PourWater, 300);
            Assert.That(s.TryCook(Command(s, CookingAction.Heat, 2), Point), Is.False);
            Do(s, CookingAction.Heat, -1);
            var original = s.KitchenAt(Point);
            s.AdvanceKitchens(4);
            Assert.That(original.Temperature, Is.EqualTo(20));
            Assert.That(s.KitchenAt(Point).Temperature, Is.EqualTo(60));
            Assert.That(s.KitchenAt(Point).revision, Is.EqualTo(original.revision));
            Do(s, CookingAction.Heat, 1);
            s.AdvanceKitchens(3);
            var saved = s.Export();
            s = VillageState.Restore(saved, s.Rules);
            Assert.That(s.KitchenAt(Point).simmerSeconds, Is.EqualTo(1.75f).Within(.001));
            Assert.That(s.KitchenAt(Point).selectedRecipe, Is.EqualTo(soup.id));
            Do(s, CookingAction.Heat, -2);
            s.AdvanceKitchens(10);
            Assert.That(s.KitchenAt(Point).Temperature, Is.EqualTo(20));
            Assert.That(s.KitchenAt(Point).Ready, Is.False);
            Do(s, CookingAction.Heat, 0);
            var stale = Command(s, CookingAction.Discard);
            s.AdvanceKitchens(8.25f);
            Assert.That(s.KitchenAt(Point).Ready, Is.True);
            Assert.That(s.TryCook(stale, Point), Is.False);
            Assert.That(saved.fires.Single().kitchen.Ready, Is.False);
            Do(s, CookingAction.Discard);
            Assert.That(s.KitchenAt(Point).selectedRecipe, Is.EqualTo(soup.id));
            Assert.That(s.KitchenAt(Point).simmerSeconds, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RecipeCanRequireAnIngredientBeforeOrAtBoiling(bool hot)
        {
            var s = Start();
            var soup = s.Rules.Kitchen.recipes[0];
            soup.ratios[0].timing = IngredientTiming.AtBoil;
            Do(s, CookingAction.PourWater, 300);
            if (hot) s.AdvanceKitchens(4);
            Do(s, CookingAction.Add, 1);
            Assert.That(soup.Matches(s.KitchenAt(Point)), Is.EqualTo(hot));
            soup.ratios[0].timing = IngredientTiming.BeforeBoil;
            Assert.That(soup.Matches(s.KitchenAt(Point)), Is.EqualTo(!hot));
        }

        [Test]
        public void OnlyAnExhaustedCampWithNoUsableBatchCanPostponeSupper()
        {
            var s = Start();
            s.CampMushroomsExhausted = true;
            Assert.That(s.CanDeferSupper, Is.False);
            Assert.That(s.Inventory.TryRemove(ItemIds.Mushroom, 5), Is.True);
            Do(s, CookingAction.Add, 1);
            Assert.That(s.CanDeferSupper, Is.False);
            Do(s, CookingAction.Discard);
            s.CampMushroomsExhausted = false;
            Assert.That(s.CanDeferSupper, Is.False);
            s.CampMushroomsExhausted = true;
            Assert.That(s.TryDeferSupper("other"), Is.False);
            Assert.That(s.TryDeferSupper("leader"), Is.True);
            Assert.That(s.TryDeferSupper("leader"), Is.False);
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.Supper, Is.EqualTo(CampSupper.Deferred));
            var progress = new System.Collections.Generic.List<QuestProgress>();
            QuestProgress.Read(s, "player", "leader", "well", progress);
            var camp = progress.Single(q => q.Page == VillageQuestPage.CampWork);
            Assert.That(camp.Objectives.Single().Text, Does.Contain("잠들기"));
            Assert.That(s.CanRestAtHearth, Is.True);
            Assert.That(s.TryWakeAtHearth(Point), Is.True);
            Assert.That(s.Supper, Is.EqualTo(CampSupper.Morning));
        }

        [Test]
        public void SuppliesBecomeAnInventoryVesselOnlyOnceAndLiquidIsConserved()
        {
            var state = Start();
            Do(state, CookingAction.TakeJug);
            var jug = state.Inventory.Entries.Single(e => e.ItemId == ItemIds.WaterJug);
            Assert.That(jug.Condition.contents.ml, Is.EqualTo(1800));
            Assert.That(state.TryCook(Command(state, CookingAction.RefillWater), Point), Is.False);
            Assert.That(state.TryCook(Command(state, CookingAction.TakeJug), Point), Is.False);
            Assert.That(state.TryCook(Command(state, CookingAction.PourWater, 50), Point), Is.False);
            Do(state, CookingAction.Pour, 375, jug.Id);
            Do(state, CookingAction.TakeLadle);
            int ladle = state.Inventory.Entries.Single(e => e.ItemId == ItemIds.Ladle).Id;
            Do(state, CookingAction.Draw, 70, ladle);
            var saved = VillageState.Restore(state.Export(), state.Rules);
            Assert.That(saved.KitchenAt(Point).Volume, Is.EqualTo(305));
            Assert.That(saved.Inventory.Find(ladle).Condition.contents.ml, Is.EqualTo(70));
            Assert.That(saved.Inventory.Find(jug.Id).Condition.contents.ml, Is.EqualTo(1425));
            Assert.That(saved.TryCook(Command(saved, CookingAction.TakeJug), Point), Is.False);
            Assert.That(saved.TryEatFood(ladle), Is.True);
            Assert.That(saved.Inventory.Find(ladle).Condition.contents.Empty, Is.True);
            Assert.That(saved.Inventory.Count(ItemIds.Ladle), Is.EqualTo(1));
        }

        [Test]
        public void WaterFullnessUsesLitersIndependentlyOfRecipeServingSize()
        {
            var s = Start();
            s.Rules.Kitchen.servingMl = 250;
            var liter = new VesselContents { id = VesselContents.Water, ml = 1000 };
            Assert.That(s.Serving(liter).Fullness, Is.EqualTo(20));
            Assert.That(s.Serving(liter).Nourishment, Is.Zero);

            var stock = new VesselContents { id = "stock", ml = 250 };
            var mixed = VesselContents.Mix(new[] { stock, liter.Take(250) });
            Assert.That(s.Serving(mixed).Fullness, Is.EqualTo(s.Serving(stock).Fullness + 5));
            Assert.That(s.Serving(mixed).Nourishment, Is.EqualTo(s.Serving(stock).Nourishment));
        }

        [Test]
        public void MeasuredDrinksRespectTheHeldSnapshotAndFullnessLimit()
        {
            var s = Start();
            s.Rules.Nutrition.fullnessCapacity = 6;
            Do(s, CookingAction.TakeJug);
            var jug = s.Inventory.Entries.Single(e => e.ItemId == ItemIds.WaterJug);
            Assert.That(s.DrinkLimit(jug), Is.EqualTo(300));
            Assert.That(s.TryEatFood(jug.Id), Is.False);
            var cmd = Command(s, CookingAction.Drink, 150, jug.Id);
            cmd.expected = jug.Condition.contents;
            Assert.That(s.TryCook(cmd, Point), Is.True);
            Assert.That(s.Fullness, Is.EqualTo(3));
            Assert.That(s.Inventory.Find(jug.Id).Condition.contents.ml, Is.EqualTo(1650));
            Assert.That(s.TryCook(cmd, Point), Is.False, "Replaying a partial sip");
            cmd.expected = s.Inventory.Find(jug.Id).Condition.contents;
            foreach (int invalid in new[] { -1, 0, 151, 1800 })
            {
                cmd.amount = invalid;
                Assert.That(s.TryCook(cmd, Point), Is.False);
            }
            cmd.amount = 150;
            Assert.That(s.TryCook(cmd, Point), Is.True);
            Assert.That(s.Fullness, Is.EqualTo(6));
            Assert.That(s.DrinkLimit(s.Inventory.Find(jug.Id)), Is.Zero);
            Assert.That(s.Inventory.Find(jug.Id).Condition.contents.ml, Is.EqualTo(1500));
            Assert.That(s.KitchenAt(Point).Volume, Is.Zero);
        }

        [Test]
        public void PartialSoupDrinkAndInventoryEatingConsumeTheSameServing()
        {
            var s = Start();
            MakeSoup(s);
            var bowl = s.Inventory.Entries.First(e => e.ItemId == ItemIds.Bowl);
            var drink = Command(s, CookingAction.Drink, 120, bowl.Id);
            drink.expected = bowl.Condition.contents;
            Assert.That(s.TryCook(drink, Point), Is.True);
            Assert.That(s.Fullness, Is.EqualTo(8));
            var saved = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(saved.Inventory.Find(bowl.Id).Condition.contents.ml, Is.EqualTo(180));
            Assert.That(saved.TryEatFood(bowl.Id), Is.True);
            Assert.That(saved.Fullness, Is.EqualTo(20));
            Assert.That(saved.Inventory.Find(bowl.Id).Condition.contents.Empty, Is.True);
            Assert.That(saved.Inventory.Count(ItemIds.Bowl), Is.EqualTo(4));
        }

        [Test]
        public void SwappingDirectionLeavesWholeIngredientsAndPreservesSeasoning()
        {
            var s = Start();
            Do(s, CookingAction.TakeBowl);
            int bowl = s.Inventory.Entries.Single(e => e.ItemId == ItemIds.Bowl).Id;
            Assert.That(s.KitchenAt(Point).bowls, Is.EqualTo(3));
            Do(s, CookingAction.Add, 1);
            Do(s, CookingAction.PourWater, 300);
            Assert.That(s.Inventory.TryAdd(ItemIds.Salt, 1), Is.True);
            Do(s, CookingAction.Season, 1);
            Do(s, CookingAction.Draw, 130, bowl);
            var pot = s.KitchenAt(Point);
            var held = s.Inventory.Find(bowl);
            Assert.That(pot.Count(ItemIds.Mushroom), Is.EqualTo(100));
            Assert.That(pot.PlanTransfer(s.Rules.Kitchen, held, false, out var draw, out var material), Is.Null);
            Assert.That(material, Is.EqualTo(VesselContents.Water));
            Assert.That(draw.Limit, Is.EqualTo(170));
            Assert.That(pot.PlanTransfer(s.Rules.Kitchen, held, true, out var pour, out _), Is.Null);
            Assert.That(pour.Limit, Is.EqualTo(130));
            Assert.That(s.TryCook(Command(s, CookingAction.Draw, 171, bowl), Point), Is.False);
            Do(s, CookingAction.Pour, 130, bowl);
            Assert.That(s.KitchenAt(Point).Salt, Is.EqualTo(1000));
            s.AdvanceKitchens(10);
            var before = s.KitchenAt(Point).output;
            Do(s, CookingAction.Portion, 102, bowl);
            Do(s, CookingAction.Pour, 102, bowl);
            Assert.That(s.KitchenAt(Point).output, Is.EqualTo(before));
            Assert.That(s.Inventory.Find(bowl).Condition.contents.Empty, Is.True);
            Do(s, CookingAction.TakeJug);
            int jug = s.Inventory.Entries.Single(e => e.ItemId == ItemIds.WaterJug).Id;
            Do(s, CookingAction.Pour, 100, jug);
            var blend = s.KitchenAt(Point);
            Assert.That(blend.Count(VesselContents.Water), Is.EqualTo(100));
            Assert.That(blend.Count(before.id), Is.EqualTo(400));
            Assert.That(blend.Salt, Is.EqualTo(1000));
            Do(s, CookingAction.Draw, 250, bowl);
            var half = s.Inventory.Find(bowl).Condition.contents;
            Assert.That(half.AmountOf(before.id), Is.EqualTo(200));
            Assert.That(half.AmountOf(VesselContents.Water), Is.EqualTo(50));
            Assert.That(half.saltMg, Is.EqualTo(500));
            Assert.That(s.KitchenAt(Point).Salt, Is.EqualTo(500));
        }

        [Test]
        public void SoupSavedAfterTheOldSliceStepResumesOnHeat()
        {
            var s = Start();
            Do(s, CookingAction.Add, 1);
            Do(s, CookingAction.PourWater, 300);
            var old = s.Export();
            old.fires.Single().kitchen.recipe = "mushroom_soup";
            old.fires.Single().kitchen.step = 1;
            s.Rules.Kitchen.recipes[0].steps = new[] { new CookingStep { motion = CookingMotion.Stir } };
            var resumed = VillageState.Restore(old, s.Rules);
            Assert.That(old.fires.Single().kitchen.step, Is.EqualTo(1));
            Assert.That(resumed.KitchenAt(Point).step, Is.Zero);
            resumed.AdvanceKitchens(10);
            Assert.That(resumed.KitchenAt(Point).output.ml, Is.EqualTo(400));
        }

        [Test]
        public void CookingAndTastingUseTheRecipesOwnDonenessAndActualVesselVolume()
        {
            var state = Start();
            var rules = state.Rules.Kitchen;
            var dish = rules.recipes[0];
            var mushroom = dish.ratios[0];
            dish.heatPerPass = 48;
            dish.undercookedNote = "버섯이 조금 우러난 것 같다.";
            mushroom.checkDoneness = true;
            mushroom.minCooked = 90;
            Assert.That(state.KnowsRecipe(dish), Is.False);
            Assert.That(dish.Directions(rules), Does.Contain("물 300 mL"));
            Assert.That(dish.Ingredients(rules), Does.Contain("숲버섯 1개"));
            Do(state, CookingAction.Add, 3);
            Do(state, CookingAction.PourWater, 900);
            Assert.That(dish.Matches(state.KitchenAt(Point)), Is.True);
            state.AdvanceKitchens(10);
            var pot = state.KitchenAt(Point);
            Assert.That(new Tasting(dish, pot.output).Result, Is.EqualTo(CookingResult.Raw));
            Do(state, CookingAction.TakeLadle);
            int ladle = state.Inventory.Entries.Single(e => e.ItemId == ItemIds.Ladle).Id;
            Do(state, CookingAction.Portion, 150, ladle);
            int start = state.Fullness;
            Assert.That(state.TryEatFood(ladle), Is.True);
            Assert.That(state.LastMessage, Does.Contain("조금 우러난").And.Contain("싱거운"));
            Assert.That(state.Fullness, Is.EqualTo(start + 10));
            Assert.That(state.Inventory.Find(ladle).Condition.contents.Empty, Is.True);
            state.AdvanceKitchens(6);
            var restored = VillageState.Restore(state.Export(), state.Rules);
            Assert.That(restored.KnowsRecipe(dish), Is.True);
            Assert.That(restored.KnowsRecipe(rules.recipes[1]), Is.False);
            var portion = restored.KitchenAt(Point).output;
            Assert.That(new Tasting(dish, portion).Result, Is.EqualTo(CookingResult.Ideal));
            mushroom.minCooked = 0;
            mushroom.maxCooked = 10;
            Assert.That(new Tasting(dish, portion).Result, Is.EqualTo(CookingResult.Overdone));
            dish.category = CookingCategory.Cold;
            var fresh = dish.Finish(new KitchenState { inputs = new[] { new VesselContents { id = ItemIds.Mushroom, ml = 100 } } });
            Assert.That(new Tasting(dish, fresh).Result, Is.EqualTo(CookingResult.Ideal));
            rules.categories = new[] { CookingCategory.Boil };
            Assert.That(rules.Supports(dish), Is.False);
            var pan = new ItemSpec("pan", "Pan", "", 1, 1, 1, 1, capacityMl: 200,
                cookware: true, cookingCategories: new[] { CookingCategory.Fry });
            Assert.That(pan.SupportsCooking(CookingCategory.Fry, rules.categories), Is.True);
            Assert.That(pan.SupportsCooking(CookingCategory.Boil, rules.categories), Is.False);
        }

        [Test]
        public void DecantingKeepsTheDonenessOfEachIngredientThroughTheNextRecipe()
        {
            var pot = new KitchenState
            {
                inputs = new[]
                {
                    new VesselContents { id = "stock", ml = 100, preparation = new[] { new IngredientState { id = "mushroom", cooked = 40 } } },
                    new VesselContents { id = "stock", ml = 200, preparation = new[] { new IngredientState { id = "mushroom", cooked = 100 } } }
                }
            };
            var mixture = pot.Mixture("stock");
            Assert.That(mixture.preparation.Single().cooked, Is.EqualTo(80));
            var ladle = default(VesselContents);
            Assert.That(VesselTransfer.Move(ref mixture, ref ladle, 150, 100), Is.True);
            pot.inputs = new[] { ladle, new VesselContents { id = "potato", ml = 150 } };
            var stew = new DishRecipe { id = "stew", secondsAtHeat = 6, heatPerPass = 15, minimumMl = 250,
                ratios = new[] { new IngredientRatio { id = "stock", parts = 2 }, new IngredientRatio { id = ItemIds.Potato, parts = 3 } } };
            var rules = new KitchenRules { pot = ItemIds.Pot, recipes = new[] { stew } };
            pot.AdvanceHeat(rules, true, rules.secondsToBoil + stew.secondsAtHeat);
            var result = pot.output;
            Assert.That(result.preparation.Single(s => s.id == "mushroom").cooked, Is.EqualTo(95));
            Assert.That(result.preparation.Single(s => s.id == "potato").cooked, Is.EqualTo(15));
            Assert.That(mixture.preparation.Single().cooked, Is.EqualTo(80));
        }

        [Test]
        public void GuestCanFinishSavedBatchWithoutMutatingPriorSnapshotOrDuplicatingPortions()
        {
            var state = Start();
            Do(state, CookingAction.PourWater, 300);
            var previous = state.ExportWorld();
            Do(state, CookingAction.Add, 3);
            Do(state, CookingAction.PourWater, 600);
            state.AdvanceKitchens(5);
            Assert.That(state.TryCook(Command(state, CookingAction.Gesture, path: Stir), Point), Is.False);
            Assert.That(state.KitchenAt(Point).simmerSeconds, Is.EqualTo(1));
            var guest = VillageState.CreatePlayer(state.Rules, default);
            guest.ApplyWorld(state.ExportWorld());
            guest = VillageState.Restore(guest.Export(), state.Rules);
            Assert.That(previous.fires.Single().kitchen.Volume, Is.EqualTo(300));
            guest.AdvanceKitchens(5);
            Assert.That(guest.KitchenAt(Point).output.ml, Is.EqualTo(1200));
            int bowl = EmptyBowl(guest);
            var cmd = Command(guest, CookingAction.Portion, 300, bowl);
            Assert.That(guest.TryCook(cmd, Point), Is.True);
            Assert.That(guest.TryCook(cmd, Point), Is.False);
            Assert.That(guest.SupperBowls, Is.EqualTo(1));
            for (int i = 0; i < 3; i++) Scoop(guest);
            Assert.That(guest.TryServeSupper("leader"), Is.True);
            guest = VillageState.Restore(guest.Export(), state.Rules);
            var meal = guest.Inventory.Entries.Single(e => !e.Condition.contents.Empty);
            int fullness = guest.Fullness;
            Assert.That(guest.TryEatFood(meal.Id), Is.True);
            Assert.That(guest.Fullness, Is.EqualTo(fullness + 20));
            Assert.That(guest.Inventory.Count(ItemIds.Bowl), Is.EqualTo(4));
            Assert.That(guest.TryEatFood(meal.Id), Is.False);
        }

        [Test]
        public void DividedStockPreservesSeasoningAndFlavorAcrossPourSaveAndSecondRecipe()
        {
            var s = Start();
            Do(s, CookingAction.FillWater, 300, EmptyBowl(s));
            var water = s.Inventory.Entries.Single(e => e.ItemId == ItemIds.Bowl);
            Do(s, CookingAction.Pour, 300, water.Id);
            Do(s, CookingAction.PourWater, 200);
            Do(s, CookingAction.Add, 1);
            Assert.That(s.TryCook(Command(s, CookingAction.Season, 1), Point), Is.False);
            Assert.That(s.Inventory.TryAdd(ItemIds.Salt, 4), Is.True);
            for (int i = 0; i < 3; ++i) Do(s, CookingAction.Season, 1);
            s.AdvanceKitchens(10);
            Scoop(s);
            Scoop(s);
            var bowls = s.Inventory.Entries.Where(e => e.ItemId == ItemIds.Bowl).ToArray();
            Assert.That(bowls.Length, Is.EqualTo(2));
            Assert.That(bowls[0].Condition.contents.id, Is.EqualTo("stock"));
            Do(s, CookingAction.Pour, 101, bowls[0].Id);
            s = VillageState.Restore(s.Export(), s.Rules);
            Assert.That(s.Inventory.Find(bowls[0].Id).Condition.contents.ml, Is.EqualTo(199));
            Do(s, CookingAction.Pour, 199, bowls[0].Id);
            Do(s, CookingAction.Pour, 300, bowls[1].Id);
            Do(s, CookingAction.Add, 2);
            Do(s, CookingAction.Season, 1);
            s.AdvanceKitchens(10);
            var soup = s.KitchenAt(Point).output;
            Assert.That(soup.id, Is.EqualTo("mushroom_soup"));
            Assert.That(soup.ml, Is.EqualTo(800));
            Assert.That(soup.saltMg, Is.EqualTo(4000));
            Assert.That(soup.Seasoning, Is.EqualTo(Seasoning.Balanced));
            var taste = new FoodPreference { favorites = new[] { "stock" }, flavor = FoodFlavor.Earthy, seasoning = Seasoning.Balanced };
            Assert.That(taste.Score(ItemIds.Bowl, s.Rules.Kitchen.Dish(soup.id), soup), Is.EqualTo(6));
            Scoop(s);
            Scoop(s);
            Scoop(s, 200);
            var portions = s.Inventory.Entries.Select(e => e.Condition.contents).Where(c => !c.Empty).ToArray();
            Assert.That(portions.Select(c => c.ml), Is.EquivalentTo(new[] { 300, 300, 200 }));
            Assert.That(portions.Sum(c => c.saltMg), Is.EqualTo(4000));
        }

        [Test]
        public void RemoteStaleOversizedAndWrongInputsNeverChargeInventory()
        {
            var state = Start();
            var cmd = Command(state, CookingAction.Add, 3);
            Assert.That(state.TryCook(cmd, default), Is.False);
            Assert.That(state.TryCook(cmd, Point), Is.True);
            Assert.That(state.TryCook(cmd, Point), Is.False);
            Assert.That(state.TryCook(Command(state, (CookingAction)5), Point), Is.False);
            Do(state, CookingAction.Discard);
            Assert.That(state.Inventory.AvailableCount(ItemIds.Mushroom), Is.EqualTo(3));
            Do(state, CookingAction.PourWater, 1800);
            Assert.That(state.TryCook(Command(state, CookingAction.RefillWater), Point), Is.False);
            Assert.That(state.Inventory.TryAdd(ItemIds.WaterJug, 1, new EquipmentCondition
                { contents = new VesselContents { id = VesselContents.Water, ml = 600 } }), Is.True);
            Do(state, CookingAction.Pour, 600, state.Inventory.Entries.Single(i => i.ItemId == ItemIds.WaterJug).Id);
            Assert.That(state.TryCook(Command(state, CookingAction.Add, 1), Point), Is.False);
            Assert.That(state.TryCook(Command(state, CookingAction.Begin), Point), Is.False);
            Assert.That(state.Inventory.AvailableCount(ItemIds.Mushroom), Is.EqualTo(3));
            Assert.That(state.KitchenAt(Point).Volume, Is.EqualTo(2400));
        }

        [Test]
        public void CookingTraceUsesTheSameCriteriaAsSubmission()
        {
            Assert.That(CookingGesture.Evaluate(CookingMotion.Stir, Stir), Is.EqualTo(StrokeResult.Complete));
            Assert.That(CookingGesture.Evaluate(CookingMotion.Stir, Stir.Take(9).ToArray()), Is.EqualTo(StrokeResult.MoreTurn));
            Assert.That(CookingGesture.Evaluate(CookingMotion.Stir, Stir.Append(new CookingPoint(0, 0)).ToArray()), Is.EqualTo(StrokeResult.Centre));
            Assert.That(CookingGesture.Evaluate(CookingMotion.Flip, Slice), Is.EqualTo(StrokeResult.FlipUp));
            Assert.That(CookingGesture.Evaluate(CookingMotion.Slice, Slice.Reverse().ToArray()), Is.EqualTo(StrokeResult.SliceDown));
            Assert.That(CookingGesture.Evaluate(CookingMotion.Slice, Slice.Append(new CookingPoint(2, 0)).ToArray()), Is.EqualTo(StrokeResult.Outside));
            Assert.That(CookingGesture.Completed(CookingMotion.Stir, Enumerable.Repeat(Stir, 10).SelectMany(a => a).ToArray()), Is.False);
        }

        [Test]
        public void MinimaFallbackGestureAndColdHearth()
        {
            var s = Start();
            Do(s, CookingAction.Add, 1);
            Do(s, CookingAction.PourWater, 100);
            Assert.That(s.TryCook(Command(s, CookingAction.Begin), Point), Is.False);
            Do(s, CookingAction.PourWater, 100);
            Assert.That(s.Rules.Kitchen.Match(s.KitchenAt(Point)).id, Is.EqualTo("mixed"));
            Assert.That(CookingGesture.Completed(CookingMotion.Flip, Slice.Reverse().ToArray()), Is.True);
            Assert.That(CookingGesture.Completed(CookingMotion.Stir, Slice), Is.False);
            Assert.That(CookingGesture.Completed(CookingMotion.Stir, Stir.Concat(Stir.Reverse()).ToArray()), Is.False);
            s.AdvanceTime(1500);
            Assert.That(s.TryCook(Command(s, CookingAction.Begin), Point), Is.False);
            Assert.That(s.KitchenAt(Point).Volume, Is.EqualTo(300));
        }

        [Test]
        public void EmptyWaterReturnsABowlAndCannotEraseCookedFood()
        {
            var s = Start();
            Do(s, CookingAction.FillWater, 300, EmptyBowl(s));
            var id = s.Inventory.Entries.Single(e => e.ItemId == ItemIds.Bowl).Id;
            Assert.That(s.IsMeal(s.Inventory.Find(id)), Is.False);
            s.Rules.OutdoorGround = (_, _) => true;
            var empty = new VesselCommand { hand = id, held = s.Inventory.Find(id).Condition.contents,
                amount = 300, ground = Point };
            Assert.That(s.TryTransfer(empty, Point), Is.True);
            MakeSoup(s);
            Assert.That(s.TryTransfer(empty, Point), Is.False);
            Assert.That(s.Inventory.Find(id).Condition.contents.ml, Is.EqualTo(300));
        }

        [Test]
        public void PreferredSeasoningDistinguishesIdenticalContainersInAShop()
        {
            var s = Start();
            var buyer = VillageState.CreatePlayer(s.Rules, default);
            Assert.That(buyer.Inventory.TryAdd(ItemIds.Gold, 1000), Is.True);
            var dish = s.Rules.Kitchen.Dish("mushroom_soup");
            var preference = new FoodPreference { seasoning = Seasoning.Balanced };
            foreach (int mg in new[] { 0, 2700, 1600 })
            {
                var meal = new VesselContents { id = dish.id, ml = 300, saltMg = mg };
                Assert.That(s.Inventory.TryAdd(ItemIds.Bowl, 1, new EquipmentCondition { contents = meal }, listed: true), Is.True);
            }
            float Cost(InventoryEntry e) => -preference.Score(e.ItemId, s.Meal(e), e.Condition.contents);
            var offer = s.FindPersonalShopOffer(buyer, Cost);
            Assert.That(offer.Condition.contents.saltMg, Is.EqualTo(1600));
            preference.seasoning = Seasoning.Mild;
            Assert.That(s.FindPersonalShopOffer(buyer, Cost).Condition.contents.saltMg, Is.Zero);
        }

        [Test]
        public void PortablePotCanBeTakenDownAndRemountedAtAnOrdinaryFireWithoutCreatingSupplies()
        {
            var rules = CampaignStoryTests.FireRules();
            Configure(rules);
            var outside = new FirePoint(15, 11);
            var s = CampaignStoryTests.PrepareFire(rules, outside);
            Assert.That(s.Inventory.TryAdd(ItemIds.Pot, 1), Is.True);
            Do(s, CookingAction.Mount, entry: s.Inventory.Entries.Single().Id);
            Assert.That(s.KitchenAt(outside).supplied, Is.False);
            Assert.That(s.KitchenAt(outside).bowls, Is.Zero);
            Assert.That(s.TryCook(Command(s, CookingAction.RefillWater), outside), Is.False);
            Do(s, CookingAction.Pack);
            s = VillageState.Restore(s.Export(), rules);
            Do(s, CookingAction.Mount, entry: s.Inventory.Entries.Single().Id);
            Assert.That(s.KitchenAt(outside).Mounted, Is.True);
        }

        [Test]
        public void SharedCampChecksTheAuthorityHarvestLedgerBeforePostponingSupper()
        {
            var s = Start();
            Assert.That(s.Inventory.TryRemove(ItemIds.Mushroom, 6), Is.True);
            var sites = new System.Collections.Generic.Dictionary<string, string>();
            bool Postpone(int remaining)
            {
                var game = new VillageCampaign(s.Rules, sites, Point.x, Point.z);
                Assert.That(game.Connect("owner", "Cook", out _), Is.True);
                game.StoreSolo("owner", s.ExportWorld(), s.Export());
                for (int i = 1; i <= 8; i++) game.SeedHarvestSite($"camp-mushrooms-{i}", 1, i == 8 ? remaining : 0);
                return game.Perform("owner", CampaignAction.DeferSupper, "leader", 1, false, out _);
            }
            Assert.That(Postpone(1), Is.False);
            Assert.That(Postpone(0), Is.True);
        }

        [Test]
        public void SharedHearthRejectsRacingCommandsAndRestoresTheSimmerTime()
        {
            var s = Start();
            var sites = new System.Collections.Generic.Dictionary<string, string>();
            var game = new VillageCampaign(s.Rules, sites, Point.x, Point.z);
            Assert.That(game.Connect("owner", "Cook", out var owner), Is.True);
            var snapshot = s.Export();
            snapshot.playerX = Point.x;
            snapshot.playerZ = Point.z;
            game.StoreSolo("owner", s.ExportWorld(), snapshot);
            Assert.That(game.Connect("helper", "Guest", out var guest), Is.True);
            guest.character.playerX = Point.x;
            guest.character.playerZ = Point.z;
            bool Submit(string who, KitchenCommand c) =>
                game.Perform(who, CampaignAction.Cook, null, 1, false, out _, kitchen: c);
            var add = Command(s, CookingAction.Add, 3);
            var pour = Command(s, CookingAction.PourWater, 900);
            Assert.That(Submit("owner", add), Is.True);
            Assert.That(Submit("helper", pour), Is.False);
            pour.revision++;
            Assert.That(Submit("helper", pour), Is.True);
            game.Tick(5);
            game = new VillageCampaign(s.Rules, sites, Point.x, Point.z, game.Export());
            Assert.That(game.Connect("helper", "Guest", out guest), Is.True);
            var state = VillageState.Restore(guest.character, s.Rules);
            Assert.That(state.KitchenAt(Point).simmerSeconds, Is.EqualTo(1));
            game.Tick(5);
            Assert.That(game.World.fires.Single().kitchen.output.ml, Is.EqualTo(1200));
        }

        [Test]
        public void FilledVesselsTransferWithContentsAndListedFoodCannotBeUsed()
        {
            var s = Start();
            var other = VillageState.CreatePlayer(s.Rules, default);
            MakeSoup(s);
            var bowl = s.Inventory.Entries.First(e => e.ItemId == ItemIds.Bowl);
            Assert.That(s.TryListPersonalShopItem(bowl.Id), Is.True);
            Assert.That(s.TryEatFood(bowl.Id), Is.False);
            Assert.That(s.TryCook(Command(s, CookingAction.Pour, 100, bowl.Id), Point), Is.False);
            Assert.That(s.TryCancelPersonalShopListing(bowl.Id), Is.True);
            Assert.That(ItemTransfer.Give(s, other, s.Inventory.Find(bowl.Id)), Is.EqualTo(1));
            Assert.That(other.Inventory.Entries.Single(e => e.ItemId == ItemIds.Bowl).Condition.contents,
                Is.EqualTo(bowl.Condition.contents));
            Assert.That(other.SupperBowls, Is.EqualTo(1));
            Assert.That(s.SupperBowls, Is.EqualTo(3));
        }

        [Test]
        public void ServingUsesOnlyTheSelectedBowlAndRejectsRetiredBatchCommands()
        {
            var s = Start();
            Do(s, CookingAction.Add, 3);
            Do(s, CookingAction.PourWater, 900);
            s.AdvanceKitchens(10);
            int first = EmptyBowl(s);
            Do(s, CookingAction.TakeBowl);
            int second = s.Inventory.Entries.Single(e => e.ItemId == ItemIds.Bowl && e.Id != first).Id;
            int revision = s.KitchenAt(Point).revision;
            Assert.That(s.TryCook(Command(s, (CookingAction)9), Point), Is.False);
            Assert.That(s.TryCook(Command(s, (CookingAction)9, 2), Point), Is.False);
            Assert.That(s.TryCook(Command(s, CookingAction.Portion, 300), Point), Is.False);
            Assert.That(s.TryCook(Command(s, CookingAction.Portion, 600, second), Point), Is.False);
            Assert.That(s.KitchenAt(Point).revision, Is.EqualTo(revision));
            Assert.That(s.KitchenAt(Point).Volume, Is.EqualTo(1200));

            Do(s, CookingAction.Portion, 125, second);
            Assert.That(s.SupperBowls, Is.Zero);
            Assert.That(s.Inventory.Find(second).Condition.contents.ml, Is.EqualTo(125));
            Do(s, CookingAction.Portion, 175, second);
            Assert.That(s.SupperBowls, Is.EqualTo(1));
            Assert.That(s.KitchenAt(Point).Volume, Is.EqualTo(900));
            Assert.That(s.Inventory.Find(first).Condition.contents.Empty, Is.True);
            Assert.That(s.Inventory.Count(ItemIds.Bowl), Is.EqualTo(2));
            Assert.That(s.KitchenAt(Point).bowls, Is.EqualTo(2));
        }

        [Test]
        public void RemountedPotCannotDispenseIntoUnselectedBowls()
        {
            var s = Start();
            Do(s, CookingAction.Pack);
            var pot = s.Inventory.Entries.Single(e => e.Spec.Cookware);
            Do(s, CookingAction.Mount, entry: pot.Id);
            Assert.That(s.Inventory.Count(ItemIds.Pot), Is.Zero);
            Do(s, CookingAction.Add, 6);
            Do(s, CookingAction.PourWater, 1800);
            s.AdvanceKitchens(10);
            Assert.That(s.TryCook(Command(s, CookingAction.Portion, 300), Point), Is.False);
            Assert.That(s.KitchenAt(Point).bowls, Is.EqualTo(4));
            Assert.That(s.Inventory.Count(ItemIds.Bowl), Is.Zero);
            Scoop(s);
            Assert.That(s.KitchenAt(Point).Volume, Is.EqualTo(2100));
        }

        [Test]
        public void SweepCrossesOnlyCompletePiecesAndNeverCountsTheReturnStroke()
        {
            var tray = new CutIngredient { id=CampProjects.Meat, percentages=new[]{10,35,5,50} };
            var gesture = new SliceSweep(tray);
            gesture.Push(float.NaN);
            gesture.Push(-53);
            gesture.Push(9);
            Assert.That(gesture.Through, Is.Zero);
            gesture.Push(10);
            Assert.That(gesture.Through, Is.EqualTo(1));
            gesture.Push(44);
            gesture.Push(27);
            gesture.Push(44);
            gesture.End();
            Assert.That(gesture.Through, Is.EqualTo(1));
            tray.next=1;
            var resume = new SliceSweep(tray);
            resume.Push(40);
            Assert.That(resume.Through,Is.EqualTo(3));
            resume.Push(500);
            Assert.That(resume.Through,Is.EqualTo(4));
            Assert.That(tray.next,Is.EqualTo(1));
            var tap = new SliceSweep(tray);
            tap.End();
            Assert.That(tap.Through,Is.EqualTo(2));
        }

        [Test]
        public void StrainThenCutAndReuseMeatPreservesHeatAndVolumeAcrossSave()
        {
            var s=Start();
            s.Camp.kitchen=true;
            Assert.That(s.Inventory.TryAdd(CampProjects.Meat,1),Is.True);
            var meat=s.Inventory.Entries.First(e=>e.ItemId==CampProjects.Meat);
            Do(s,CookingAction.Add,1,meat.Id);
            Do(s,CookingAction.PourWater,400);
            Assert.That(s.TryCook(Command(s,CookingAction.Strain),Point),Is.False);
            s.AdvanceKitchens(13);
            Assert.That(s.KitchenAt(Point).CanStrain,Is.True);
            var strain=Command(s,CookingAction.Strain);
            Assert.That(s.TryCook(strain,Point),Is.True,s.LastMessage);
            Assert.That(s.TryCook(strain,Point),Is.False);
            var pot=s.KitchenAt(Point);
            Assert.That(pot.Volume,Is.EqualTo(400));
            Assert.That(s.Rules.Kitchen.Name(pot.inputs.Single()),Is.EqualTo("사슴 육수"));
            int heat=pot.boiledHeat;
            Assert.That(heat,Is.Positive);
            var blade=Command(s,CookingAction.Slice,entry:-1);
            blade.percentages=new[]{23,57,20};
            Assert.That(s.TryCook(blade,s.CuttingTable),Is.True,s.LastMessage);
            s=VillageState.Restore(s.Export(),s.Rules);
            Assert.That(s.KitchenAt(Point).boiledUnits,Is.Zero);
            Assert.That(s.KitchenAt(Point).Cuts.Single().cooked,Is.EqualTo(heat));
            Do(s,CookingAction.Discard);
            for(int i=0;i<3;i++)
            {
                var piece=Command(s,CookingAction.AddSlice,i);
                piece.recipeId=CampProjects.Meat;
                Assert.That(s.TryCook(piece,Point),Is.True,s.LastMessage);
                Assert.That(s.TryCook(piece,Point),Is.False);
            }
            pot=s.KitchenAt(Point);
            Assert.That(pot.Volume,Is.EqualTo(100));
            Assert.That(pot.inputs.All(x=>x.preparation.Single().cooked==heat),Is.True);
            Assert.That(pot.Cuts,Is.Empty);
            Assert.That(s.Inventory.AvailableCount(CampProjects.Meat),Is.Zero);
        }
    }
}
