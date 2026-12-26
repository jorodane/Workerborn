using System;

namespace Workerborn
{
    // The workshop stores are shared, including the two buckets on the carrying pole.
    // No mutable collections: published world snapshots must survive the next command.
    [Serializable]
    public sealed class Settlement
    {
        public int era, step, tools, colour, food, wood, water, carried, grain, mended;
        public bool mineSide, hunter, firstAxe, indoor, fedCook;
        public double nextMeal, harvestAt, feastUntil;
        public int plot;
        public bool pickingBerries, bakedForField, strapWoven, paddedStrap;
        internal string FavourName => era switch { 1 => "밭으로 보낼 빵", 2 => "한 사람 몫의 연장", _ => "한쪽 어깨의 짐" };
        internal string FavourReward => era switch
        {
            1 => "공동 식탁에 빵 열두 인분을 보탠다.",
            2 => firstAxe ? "에다가 더 많은 곡식을 거둔다." : "키어런이 더 많은 장작을 팬다.",
            _ => "브란이 한 번에 물을 300 mL 더 나른다."
        };
        internal bool FavourAvailable => era switch
        {
            1 => Past(Milestone.Harvest),
            2 => Past(Milestone.Hinge),
            3 => Past(Milestone.Sew),
            _ => false
        };
        internal bool FavourComplete => era switch { 1 => bakedForField, 2 => tools == (Axe | Sickle), _ => paddedStrap };
        internal WorkOrder Favour => !FavourAvailable || FavourComplete ? null : era switch
        {
            1 => Array.Find(SettlementStory.Jobs, o => o.Id == Milestone.Bake),
            2 => Array.Find(SettlementStory.Jobs, o => o.Id == Milestone.ExtraTool),
            _ => strapWoven ? SettlementStory.MendStrap : SettlementStory.WeaveStrap
        };
        public const int Sickle = 1, Axe = 2;
        internal int Count => SettlementStory.Chapter(era).Length;
        internal bool Finished => step == Count;
        internal bool Working => food > 0;
        internal bool Valid => era is >= 1 and <= 3 && step >= 0 && step <= Count && tools is >= 0 and <= 3 &&
            colour is >= 0 and <= 2 && food is >= 0 and <= 60 && wood is >= 0 and <= 60 &&
            water is >= 0 and <= 30000 && carried is >= 0 and <= 10000 && grain is >= 0 and <= 60 &&
            mended is >= 0 and <= 9999 && plot is >= 0 and <= 3 && double.IsFinite(harvestAt) && harvestAt >= 0 &&
            double.IsFinite(nextMeal) && nextMeal >= 0 && double.IsFinite(feastUntil) && feastUntil >= 0;

        internal static Settlement Start(int era, Settlement old, double now) => new()
        {
            // Site choice and personal memories survive. Supplies and tools belong to this era only.
            era = era, mineSide = old?.mineSide == true, fedCook = old?.fedCook == true,
            food = era == 2 ? 24 : 0, wood = era == 2 ? 16 : 0, grain = era == 2 ? 14 : 0,
            water = era == 2 ? 16000 : 0, nextMeal = now + 720
        };

        internal bool Past(Milestone id)
        {
            var chapter = SettlementStory.Chapter(era);
            for (int i = 0; i < step; i++)
                if (chapter[i].Id == id) return true;
            return false;
        }

        internal Settlement Copy() => (Settlement)MemberwiseClone();
        internal bool Has(int tool) => (tools & tool) != 0;
        internal WorkOrder Current(bool missed)
        {
            if (Finished) return null;
            var o = SettlementStory.Chapter(era)[step];
            switch (o.Id)
            {
                case Milestone.Deliver when paddedStrap:
                    return new(o.Id,o.Site,o.Game,o.Icon,o.Title,"브란",
                        "두 손을 놓고 걸어왔어. 물 한 방울도 안 흘리고. 이젠 저기서 뛰어오는 애도 안아 줄 수 있겠다.",o.Verb);
                case Milestone.Equip when firstAxe:
                    return new(o.Id, WorkSite.Wood, o.Game, "blade", o.Title, "키어런",
                        "한 번에 쪼개졌어. 세 번을 내려쳐도 안 되던 게! 아껴 둔 시간으로 건조대부터 짜야겠다.", "도끼 건네기");
                case Milestone.Salvage when pickingBerries:
                    return new(o.Id, WorkSite.Berry, Craft.Gather, "berries", "물길 위의 붉은 점", "로언",
                        "아랫가지는 물에 잠겼어. 이쪽 높은 가지를 내가 당기면 끝에 달린 산딸기부터 따 줘.", "산딸기 따기", 5);
                case Milestone.Cook when hunter:
                    return new(o.Id, o.Site, o.Game, o.Icon, o.Title, "로언",
                        "덫에 토끼가 걸렸어. 잘게 찢어 넣었으니 국물이 우러날 때까지 불 좀 봐 줘.", o.Verb, o.Goal);
                case Milestone.Dry when indoor:
                    return new(o.Id, o.Site, o.Game, o.Icon, "남은 온기", "세라",
                        "난롯가에 널어 둔 담요 좀 만져 봐. 아직 따뜻하지? 옷도 이걸로 감싸 물기를 빼자.", o.Verb, Math.Max(2, o.Goal - 2));
                case Milestone.Dinner when missed:
                    return new(o.Id, o.Site, o.Game, o.Icon, o.Title, "니브",
                        "이제는 아무도 빈속으로 잠들지 않아도 돼. 자, 뜨거울 때 먹어.", o.Verb);
                case Milestone.Dinner when !fedCook:
                    return new(o.Id, o.Site, o.Game, o.Icon, o.Title, "브란",
                        "그날 날 먼저 먹여 준 사람도 물지게를 저렇게 내려놓았는데. 오늘은 내가 한 그릇 떠 줄게.", o.Verb);
                default: return o;
            }
        }

        internal WorkOrder Job(WorkSite site)
        {
            if (era == 1 && !Past(Milestone.Serve) || era == 3 && !Past(Milestone.Rouse)) return null;
            if (Favour is { } favour && favour.Site == site) return favour;
            foreach (var job in SettlementStory.Jobs)
            {
                if (job.Site != site) continue;
                switch (job.Id)
                {
                    case Milestone.Plant when plot != 0 || era == 1 && !Past(Milestone.Harvest) || era == 3 && !Past(Milestone.Sort): continue;
                    case Milestone.Irrigate when plot != 1: continue;
                    case Milestone.Reap when plot < 2: continue;
                    case Milestone.RestoreMeal when !Finished: continue;
                    case Milestone.ExtraTool when era != 2 || !Past(Milestone.Equip) || tools == 3: continue;
                    case Milestone.DyeAgain when !Past(Milestone.Deliver): continue;
                    case Milestone.Mending when !Past(Milestone.Sew): continue;
                    case Milestone.TopUp when era == 1 && !Past(Milestone.Reserve) || era == 3 && !Past(Milestone.Flush): continue;
                }
                return job;
            }
            return null;
        }

        internal string Blocked(WorkOrder order, bool cannotEat = false) => order.Id switch
        {
            Milestone.Irrigate when water < 1200 => "공동 물독에 물을 먼저 채우자.",
            Milestone.Reap when plot != 3 => "아직 덜 여물었다. 물을 준 뒤 반나절은 지나야 한다.",
            Milestone.Reap when grain >= 60 => "곡식 선반이 가득 찼다. 공동 솥에서 빵을 굽자.",
            Milestone.RestoreMeal when food == 0 => "식량이 없다. 덤불에서 산딸기를 모으자.",
            Milestone.RestoreMeal when cannotEat => "지금은 더 먹을 수 없다.",
            Milestone.Bake when grain < 2 || water < 1000 || wood < 1 => "곡식 두 줌, 물 1 L와 장작 한 개가 필요하다.",
            Milestone.Forage or Milestone.Bake when food >= 60 => "식량 선반이 가득 찼다.",
            Milestone.Chop when wood >= 60 => "장작 놓을 자리가 없다.",
            Milestone.TopUp when water >= 30000 => "물독이 가득 찼다.",
            _ => null
        };

        internal string Complete(WorkOrder order, int choice, double now)
        {
            switch (order.Id)
            {
                case Milestone.WeaveStrap:
                    strapWoven = true;
                    return "띠를 다 짰다. 세라의 의류점에서 물지게 멜빵에 덧대자.";
                case Milestone.MendStrap:
                    paddedStrap = true;
                    return "브란이 양쪽 멜빵을 고쳐 멨다. 물을 한 번에 300 mL 더 나른다.";
                case Milestone.Plant: plot = 1; return "씨앗을 심었다. 물을 주자.";
                case Milestone.Irrigate: plot = 2; water -= 1200; harvestAt = now + 720; return "물을 줬다. 반나절 뒤에 거두자.";
                case Milestone.Reap:
                    plot = 0; harvestAt = 0;
                    grain = Math.Min(60, grain + (Has(Sickle) ? 10 : 6));
                    return $"수확을 마쳤다. 창고에 곡식이 {grain}줌 남았다.";
                case Milestone.RestoreMeal: food--; break;
                case Milestone.Rescue: pickingBerries = choice == 1; break;
                case Milestone.Share: hunter = choice == 1; return hunter ? "로언이 덫을 살피러 나섰다." : "에다가 아랫밭으로 향했다.";
                case Milestone.Draw: carried = 10000; break;
                case Milestone.Fill: carried -= 1800; break;
                case Milestone.Spark: wood = 5; break;
                case Milestone.Serve:
                case Milestone.Rouse:
                    if (order.Id == Milestone.Serve) fedCook = choice == 0;
                    food = 12;
                    nextMeal = now + 720;
                    if (order.Id == Milestone.Rouse) return "다시 일어설 힘이 생겼다. 물 빠질 길부터 내자.";
                    return fedCook ? "니브가 먼저 일어나 남은 음식을 나눴다." : "모두 숨을 돌렸다. 니브가 솥으로 돌아갔다.";
                case Milestone.Water: carried -= 1200; break;
                case Milestone.Reserve: water = Math.Min(30000, water + carried); carried = 0; break;
                case Milestone.Harvest: grain = Math.Min(60, grain + 8); break;
                case Milestone.Survey: mineSide = choice == 0; return "말뚝을 박았다. 모이라에게 터를 보여 주자.";
                case Milestone.Install: water = Math.Min(30000, water + 5000); break;
                case Milestone.Tool: firstAxe = choice == 1; break;
                case Milestone.Equip: tools = firstAxe ? Axe : Sickle; return firstAxe ? "키어런의 장작 생산량이 늘었다." : "에다의 수확량이 늘었다.";
                case Milestone.ExtraTool: tools = 3; return "낫과 도끼를 모두 갖췄다.";
                case Milestone.Flush: water = 12000; break;
                case Milestone.Raise: wood = 10; break;
                case Milestone.Hang: indoor = choice == 1; break;
                case Milestone.Dye:
                case Milestone.DyeAgain: colour = choice + 1; break;
                case Milestone.Sort: grain = 12; break;
                case Milestone.Deliver: return colour == 1 ? "브란   “해 뜨기 직전의 그 파랑이야. 기억해 줬구나.”" : "브란   “지는 해를 입었네. 멀리서도 날 찾겠어.”";
                case Milestone.Dinner:
                    feastUntil = now + 30;
                    food = Math.Min(60, food + 12);
                    return "네 번째 세대  ·  함께 차린 저녁     이제 마을에서 자유롭게 지낼 수 있다.";
                case Milestone.Forage:
                    if (!Working) nextMeal = now + 720;
                    grain = Math.Min(60, grain + 2);
                    food = Math.Min(60, food + 6);
                    return "여섯 몫을 나눴다. 다시 일할 힘이 생겼다.";
                case Milestone.Chop: wood = Math.Min(60, wood + (Has(Axe) ? 8 : 4)); break;
                case Milestone.TopUp: water = Math.Min(30000, water + 5000); break;
                case Milestone.Bake:
                    if (era == 1 && FavourAvailable) bakedForField = true;
                    if (!Working) nextMeal = now + 720;
                    food = Math.Min(60, food + 12);
                    grain -= 2; water -= 1000; wood--; break;
                case Milestone.Mending: mended = Math.Min(9999, mended + 1); return $"수선을 마쳤다. 지금까지 {mended}벌.";
            }
            return order.Title + "  ·  완료";
        }

        // Each half-day consumes six portions. Even a good shift makes only five.
        internal bool ShiftDue(double now) => Working && now >= nextMeal || plot == 2 && now >= harvestAt;

        internal void WorkUntil(double now)
        {
            if (plot == 2 && now >= harvestAt) plot = 3;
            while (Working && now >= nextMeal)
            {
                nextMeal += 720;
                food = Math.Max(0, food - 6);
                if (!Working) break;
                grain = Math.Min(60, grain + (Has(Sickle) ? 3 : 1));
                wood = Math.Min(60, wood + (Has(Axe) ? 2 : 1));
                water = Math.Min(30000, water + (paddedStrap ? 1500 : 1200));
                if (grain < 2 || water < 1800 || wood < 2) continue;
                grain -= 2; water -= 1800; wood -= 2;
                food += 5;
            }
        }

        internal FirePoint Point(WorkSite site, (float x, float z) origin)
        {
            if (site == WorkSite.Spring) return new FirePoint(263, -250);
            (float x, float z) p = site switch
            {
                WorkSite.Hearth => (1.8f, -1.4f), WorkSite.Berry => (12, -6),
                WorkSite.Cistern => (-3, -2), WorkSite.Field => (8, -3),
                WorkSite.Wood => (-10, 1), WorkSite.Copper => (20, -8),
                WorkSite.Tin => (27, -10), WorkSite.Bank => (14, -3),
                WorkSite.Kiln => (5, -8), WorkSite.Forge => mineSide ? (11, -8) : (-1, -6),
                WorkSite.Drain => (9, -6), WorkSite.Wash => (-5, 1), WorkSite.Line => (-8, 4),
                WorkSite.Mill => (-9, -2), WorkSite.Loom => (-8, -4), WorkSite.Tailor => (-6, -2),
                WorkSite.Table => (1, 2.7f), WorkSite.Store => (4, 1), _ => (3, -4)
            };
            return new FirePoint(origin.x + p.x, origin.z + p.z);
        }

        internal static string Name(WorkSite site) => site switch
        {
            WorkSite.Hearth => "공동 솥", WorkSite.Berry => "산딸기 덤불", WorkSite.Spring => "언 물가",
            WorkSite.Cistern => "공동 물독", WorkSite.Field => "계단밭", WorkSite.Wood => "장작더미",
            WorkSite.Copper => "구리 노두", WorkSite.Tin => "주석 광맥", WorkSite.Bank => "흙 둑",
            WorkSite.Kiln => "숯가마", WorkSite.Forge => "대장간", WorkSite.Drain => "배수로",
            WorkSite.Wash => "빨래터", WorkSite.Line => "건조대", WorkSite.Mill => "물레",
            WorkSite.Loom => "베틀", WorkSite.Tailor => "세라의 의류점", WorkSite.Table => "공동 식탁",
            WorkSite.Store => "식재 창고", _ => "모이라의 설계대"
        };
    }

    public sealed partial class VillageState
    {
        internal Settlement Town => Camp.settlement?.era == Era && EraGoal?.workshop == true ? Camp.settlement : null;
        internal bool TownActive => Camp.settlement != null && !AwaitingIncarnation && HasEraQuest && Town != null;
        internal bool DinnerComplete => Town is { era: 3, Finished: true };
        internal WorkOrder NextWork => Town?.Current(Camp.missedSupper);
        internal FirePoint WorkPoint(WorkSite site) => Town.Point(site, Rules.CampJoinPoint ?? (155f, -216f));

        private void SetTown(Settlement town)
        {
            var next = Camp.Next();
            next.settlement = town;
            Camp = next;
        }

        private void EnsureTown()
        {
            if (EraGoal?.workshop != true) return;
            if (Town == null && (HasEraQuest || Camp.settlement != null))
                SetTown(Settlement.Start(Era, Camp.settlement, WorldMinute));
            else if (Town is { era: 3 } flood && (flood.tools != 0 || flood.firstAxe))
            {
                // Older flood saves inherited the smith's tools. Keep this era's work and provisions.
                var corrected = flood.Copy();
                corrected.tools = 0;
                corrected.firstAxe = false;
                SetTown(corrected);
            }
        }

        private void RunShifts()
        {
            var current = Camp.settlement;
            if (current == null || current.era != Era || !current.ShiftDue(WorldMinute)) return;
            var town = current.Copy();
            town.WorkUntil(WorldMinute);
            SetTown(town);
            Version++;
            if (current.Working && !town.Working) Result(true, "식량이 떨어져 일손이 멈췄다. 덤불에서 산딸기를 따자.");
        }

        internal WorkOrder WorkAt(WorkSite site)
        {
            if (!TownActive) return null;
            var current = NextWork;
            return current?.Site == site ? current : Town.Job(site);
        }

        internal bool CannotEatAtTable => NeedsRest || Fullness >= FullnessLimit;

        internal string WorkCommand(WorkOrder order) => $"town/{Era}/{Camp.revision}/{(int)order.Site}/{(int)order.Id}";

        private bool TryWork(string command, int value, FirePoint actor)
        {
            var parts = command.Split('/');
            if (!TownActive || parts.Length != 5 || !int.TryParse(parts[3], out int index) || index < 0 || index > (int)WorkSite.Survey ||
                WorkAt((WorkSite)index) is not WorkOrder order || WorkCommand(order) != command || !actor.Valid || !actor.Within(WorkPoint(order.Site), 5))
                return Result(false, "작업 위치와 지금 할 일을 다시 확인하자.");
            if (Town.Blocked(order, order.Id == Milestone.RestoreMeal && CannotEatAtTable) is string reason) return Result(false, reason);
            if (order.Game == Craft.Decide ? value != 0 && !(value == 1 && order.Alternative != null) : value != order.Goal)
                return Result(false, "아직 작업이 끝나지 않았다.");
            var town = Town.Copy();
            string result = town.Complete(order, value, WorldMinute);
            bool main = NextWork?.Id == order.Id;
            if (main)
            {
                town.step++;
                AddExperience(Math.Max(1, Rules.HarvestExperience) * (order.Game == Craft.Decide ? 1 : 2));
            }
            else if (order.Id is Milestone.MendStrap or Milestone.ExtraTool or Milestone.Reap or Milestone.Bake or Milestone.Mending)
            {
                AddExperience(Math.Max(1, Rules.HarvestExperience));
            }
            if (order.Id is Milestone.Dinner or Milestone.RestoreMeal)
            {
                SyncNutrition();
                var meal = Serving(ItemCatalog.Get(ItemIds.Bread));
                fullness = Math.Min(FullnessLimit, fullness + meal.Fullness);
                nourishment = Math.Min(FedNourishment, nourishment + meal.Nourishment);
                lastMealAt = WorldMinute;
                RefreshUsableStaminaLimit();
            }
            SetTown(town);
            return Result(true, result);
        }
    }
}
