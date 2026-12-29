using System;
using System.Linq;

namespace Workerborn
{
    // Shared progress. Commands replace the snapshot so prior saves and remote
    // players cannot see an unfinished inventory/quest transaction.
    [Serializable]
    public sealed class CampProjects
    {
        public const int Residents = 4, Furniture = 11, Wood = 3, Herd = 2;
        public const string Dagger = "hunting_dagger", Meat = "venison";
        public int revision, windbreaks, furnishings, courses, venison, mushrooms, lamps, meals;
        public double nextDinner, nextFuel;
        public float snowRemaining;
        public Settlement settlement;
        public bool missedSupper;
        public bool hunting, reported, barracks, kitchen, relocate, logging, installing;
        public int[] angles = Array.Empty<int>();
        public bool Built => furnishings == Furniture;
        public bool CookingDone => courses == 3 && !relocate;
        public bool ReadyForLight => Built && CookingDone;
        public string Course => courses switch { 0 => "mushroom_soup", 1 => "forest_stew", _ => "venison_broth" };
        public string CourseName => courses switch { 0 => "버섯 수프", 1 => "버섯 사슴고기 스튜", _ => "사슴고기 맑은탕" };
        public string Furnishing => furnishings switch
        {
            0 => "간이 막사 세우기",
            <= 4 => $"막사 바닥에 침낭 놓기 ({furnishings - 1}/4)",
            <= 8 => $"침낭 옆에 짐 놓기 ({furnishings - 5}/4)",
            9 => "탁자 위에 등잔 올리기",
            _ => "벽에 외투 걸기"
        };

        internal bool Valid => (settlement == null || settlement.Valid) && revision >= 0 && revision < int.MaxValue && windbreaks is >= 0 and <= 2 && furnishings is >= 0 and <= Furniture &&
            courses is >= 0 and <= 3 && meals is >= 0 and <= 3 && double.IsFinite(nextDinner) && double.IsFinite(nextFuel) && venison is >= 0 and <= 100 && mushrooms is >= 0 and <= 100 &&
            snowRemaining is >= 0f and <= 1f && lamps is >= 0 and <= 4 && (!installing || logging && lamps < 4) && (angles == null || angles.Length <= Furniture + 4) &&
            (!reported || hunting) && (!logging || ReadyForLight);
        internal CampProjects Copy() => (CampProjects)MemberwiseClone();
        internal CampProjects Next()
        {
            var copy = Copy();
            copy.revision++;
            return copy;
        }
        internal int Angle(int index) => angles != null && index >= 0 && index < angles.Length ? angles[index] : 0;
        internal void SetAngle(int index, int degrees)
        {
            var next = new int[Furniture + 4];
            if (angles != null) Array.Copy(angles, next, Math.Min(angles.Length, next.Length));
            next[index] = degrees;
            angles = next;
        }
    }

    public sealed partial class VillageState
    {
        public CampProjects Camp { get; private set; } = new();
        internal bool ExtendedCamp => Rules.Story?.firstRebirthYears > 0;
        internal bool CampMorning => ExtendedCamp && IsPrologue && Supper == CampSupper.Morning;
        internal bool MakingBeds => ExtendedCamp && Supper is CampSupper.Fed or CampSupper.Deferred && Camp.windbreaks < 2;
        internal bool CampWorkActive => CampMorning && CampStage == CampPhase.Survival;
        internal FirePoint CuttingTable => Rules.CampJoinPoint is { } camp
            ? new FirePoint(camp.X + 3, camp.Z - 3.7f) : default;
        internal string CampTitle => MakingBeds ? "눈보라를 피할 잠자리" :
            IsCampSearch ? "수원지를 찾아서" : !Camp.reported ? "언덕 너머의 사슴 무리" :
            Camp.ReadyForLight ? "녹지화 계획" : "겨울을 날 준비";
        internal bool BuildingCamp => CampMorning && Camp.reported && !Camp.ReadyForLight;
        internal string CampContact => !Camp.reported ? "campwoodcutter" : Rules.Story.campLeaderId;
        internal bool HasCourseBowl => Inventory.Entries.Any(e => !e.IsListed && e.ItemId == Rules.Kitchen.bowl &&
            e.Condition.contents.id == Camp.Course && e.Condition.contents.ml >= Rules.Kitchen.servingMl);

        internal string KitchenGoal()
        {
            if (Camp.CookingDone) return "완료";
            if (!Camp.kitchen) return "니브에게 조리장에 필요한 일 물어보기";
            if (Camp.relocate) return Camp.courses == 1 ? "식재 상자를 도마 옆으로 옮기기" : "식탁을 솥 가까이 옮기기";
            var pot = HearthIndex < 0 ? null : fires[HearthIndex].kitchen;
            string step;
            if (pot?.preparedCourse == Camp.courses + 1 && HasCourseBowl) step = "식탁에 한 그릇 차리기";
            else if (pot?.Ready == true) step = pot.output.id == Camp.Course ? "나무 그릇에 담기" : "이전 요리를 비우기";
            else if (pot?.preparedCourse == Camp.courses + 1 || pot?.Cuts.Length > 0) step = "솥에 썬 재료와 물 넣고 끓이기";
            else if (Inventory.AvailableCount(Camp.courses == 0 ? ItemIds.Mushroom : CampProjects.Meat) == 0)
                step = "식재 상자에서 재료 꺼내기";
            else step = "도마에서 재료 썰기";
            return $"{Camp.CourseName} ({Camp.courses + 1}/3)  ·  {step}";
        }

        internal void CampObjectives(System.Collections.Generic.List<QuestObjective> tasks)
        {
            var plan = Camp;
            void Goal(string text) => tasks.Add(new QuestObjective(text));
            if (MakingBeds) Goal($"모닥불 곁에 바람막이 잠자리 마련하기 ({plan.windbreaks}/2)");
            else if (IsCampSearch) Goal("처음 눈을 뜬 얼어붙은 물가 살펴보기");
            else if (!plan.hunting) Goal("키어런과 밤사이 있었던 일 이야기하기");
            else if (!plan.reported)
            {
                int count = Inventory.AvailableCount(CampProjects.Meat);
                Goal(count >= CampProjects.Herd * 2 ? "사슴 고기를 들고 키어런에게 돌아가기" : "언덕 너머 사슴 두 마리 사냥하기");
                tasks.Add(QuestObjective.Item(CampProjects.Meat, count, CampProjects.Herd * 2));
            }
            else if (plan.installing) Goal($"모이라와 함께 가로등에 불 밝히기 ({plan.lamps}/4)");
            else if (plan.ReadyForLight && !plan.logging) Goal("모이라에게 캠프의 다음 계획 듣기");
            else
            {
                int count = Inventory.AvailableCount(ItemIds.Timber);
                Goal(count >= CampProjects.Wood ? "모이라에게 목재 건네기" : "도끼로 나무를 베고 통나무를 패서 목재 얻기");
                tasks.Add(QuestObjective.Item(ItemIds.Timber, count, CampProjects.Wood));
            }
        }

        internal bool TryCampAction(string action, int value, FirePoint actor,
            string player = "single-player", string name = "일꾼", bool manage = false)
        {
            if (action?.StartsWith("site/", StringComparison.Ordinal) == true) return TryLeaveMaterials(action, value, actor);
            if (action?.StartsWith("counter/", StringComparison.Ordinal) == true) return TryCounter(action, value, actor, player);
            if (action?.StartsWith("service/", StringComparison.Ordinal) == true) return TryService(action, actor, player, name, manage);
            if (action?.StartsWith("talk/", StringComparison.Ordinal) == true) return TryNeighbourTalk(action, value, actor);
            if (action?.StartsWith("recommend/", StringComparison.Ordinal) == true) return TryRecommend(action, value, actor, player);
            if (action?.StartsWith("market/", StringComparison.Ordinal) == true) return TryMarket(action, value, actor, player);
            if (action?.StartsWith("town/", StringComparison.Ordinal) == true) return TryWork(action, value, actor, player, name);
            int index = HearthIndex;
            if (!ExtendedCamp || !IsPrologue || (CampStage != CampPhase.Survival && !IsCampSearch) || index < 0 ||
                !actor.Valid || !actor.Within(fires[index].point, 36) || (!CampMorning && !MakingBeds))
                return Result(false, "캠프로 돌아가자.");
            var plan = Camp.Next();
            string message;
            bool Place(int slot)
            {
                if (value < 0 || value / 360 != slot) return false;
                plan.SetAngle(slot, value % 360);
                return true;
            }
            switch (action)
            {
                case "bed" when MakingBeds && Place(plan.windbreaks):
                    plan.windbreaks++;
                    message = plan.windbreaks == 2 ? "이제 다 같이 눈을 붙일 수 있겠다." : "내가 누울 자리도 마련하자.";
                    break;
                case "hunt" when CampWorkActive && !plan.hunting:
                    if (!Inventory.TryAdd(CampProjects.Dagger, 1)) return Result(false, "단검을 받을 자리를 비우자.");
                    plan.hunting = true;
                    message = "이 단검을 써. 고갯길로 조금만 돌아가면 발자국이 보일 거야.";
                    break;
                case "report" when plan.hunting && !plan.reported:
                    if (!Inventory.TryRemove(CampProjects.Meat, CampProjects.Herd * 2)) return Result(false, "사슴 고기 네 덩이가 필요하다.");
                    plan.reported = true;
                    plan.venison = CampProjects.Herd * 2;
                    message = "이 정도면 넉넉하겠다! 난 불을 지킬 테니 모이라랑 니브도 좀 도와줘.";
                    break;
                case "barracks" when plan.reported && !plan.barracks:
                    plan.barracks = true;
                    message = "기둥부터 세우자. 눈이 들이치지 않도록 입구는 불 쪽으로 내면 돼.";
                    break;
                case "furnish" when plan.barracks && !plan.Built && Place(2 + plan.furnishings):
                    plan.furnishings++;
                    message = plan.Built ? "넷이 지낼 막사가 완성됐다." : plan.Furnishing;
                    break;
                case "kitchen" when plan.reported && !plan.kitchen:
                    plan.kitchen = true;
                    plan.mushrooms = 5;
                    LearnRecipe("mushroom_soup");
                    message = "식재 상자에 버섯이 있어. 도마에서 썰고 물 300 mL랑 끓여 보자.";
                    break;
                case "stock" when plan.kitchen && !plan.CookingDone && !plan.relocate:
                    if (plan.courses != value) return false;
                    var bag = Inventory.Copy();
                    if (value < 2 && (plan.mushrooms == 0 || !bag.TryAdd(ItemIds.Mushroom, 1)) ||
                        value > 0 && (plan.venison == 0 || !bag.TryAdd(CampProjects.Meat, 1)))
                        return Result(false, "상자에 든 재료와 가방의 빈자리를 확인하자.");
                    if (value < 2) plan.mushrooms--;
                    if (value > 0) plan.venison--;
                    Inventory.ReplaceWith(bag);
                    message = "도마 위에서 손질하자.";
                    break;
                case "supply" when plan.kitchen:
                    string food = value == 0 ? ItemIds.Mushroom : CampProjects.Meat;
                    if ((value == 0 ? plan.mushrooms : plan.venison) >= 100 || !Inventory.TryRemove(food, 1)) return false;
                    if (value == 0) plan.mushrooms++; else plan.venison++;
                    message = "식재 상자에 한 덩이를 넣었다.";
                    break;
                case "serve" when plan.kitchen && !plan.relocate && !plan.CookingDone && value == plan.courses:
                    var meal = Inventory.Entries.FirstOrDefault(e => !e.IsListed && e.ItemId == Rules.Kitchen.bowl &&
                        e.Condition.contents.id == plan.Course && e.Condition.contents.ml >= Rules.Kitchen.servingMl);
                    if (meal == null) return Result(false, $"{plan.CourseName} 한 그릇을 담아 오자.");
                    if (fires[index].kitchen?.preparedCourse != value + 1)
                        return Result(false, "이번에는 도마에서 재료를 직접 썰어 보자.");
                    var condition = meal.Condition;
                    condition.contents.Take(Rules.Kitchen.servingMl);
                    Inventory.SetCondition(meal, condition);
                    plan.courses++;
                    plan.relocate = plan.courses < 3;
                    if (plan.relocate) LearnRecipe(plan.Course);
                    message = plan.courses switch
                    {
                        1 => "니브  ·  재료를 가지러 너무 멀리 가네. 상자를 도마 옆에 두자.",
                        2 => "니브  ·  뜨거운 솥을 들고 빙 돌아야 하잖아. 식탁을 옮겨 보자.",
                        _ => "니브  ·  이제 훨씬 낫다! 남은 재료로 내가 끓여 둘게."
                    };
                    break;
                case "move" when plan.relocate && Place(2 + CampProjects.Furniture + plan.courses - 1):
                    plan.relocate = false;
                    message = $"이번엔 {plan.CourseName}을 만들어 보자.";
                    break;
                case "logging" when plan.ReadyForLight && !plan.logging:
                    if (!Inventory.TryAdd(ItemIds.Axe, 1)) return Result(false, "도끼를 받을 자리를 비우자.");
                    LearnSkill(SkillId.Woodcutting);
                    plan.logging = true;
                    message = "도끼로 나무를 베고 통나무를 패면 돼. 목재 세 개만 부탁할게.";
                    break;
                case "fuel" when plan.hunting && WorldMinute >= plan.nextFuel:
                    var recipe = Rules.Recipe(fires[index].recipe);
                    if (recipe == null) return false;
                    fires = (HeatSource[])fires.Clone();
                    fires[index].expiresAt = Math.Min(WorldMinute + recipe.maximumMinutes,
                        Math.Max(WorldMinute, fires[index].expiresAt) + recipe.fuelMinutes);
                    plan.nextFuel = WorldMinute + Math.Max(1, recipe.fuelMinutes * .75);
                    message = null;
                    break;
                case "cook" when plan.CookingDone && plan.meals < 3 && WorldMinute >= plan.nextDinner &&
                    plan.mushrooms > 0 && IsLit(fires[index]):
                    plan.mushrooms--;
                    plan.meals++;
                    plan.nextDinner = WorldMinute + 60;
                    message = "니브가 버섯 수프를 식탁에 올렸다.";
                    break;
                case "dinner" when plan.meals > 0:
                    var bowl = Inventory.Entries.FirstOrDefault(e => !e.IsListed && e.ItemId == Rules.Kitchen.bowl && e.Condition.contents.Empty);
                    if (bowl == null) return Result(false, "빈 나무 그릇을 챙겨 오자.");
                    var fill = bowl.Condition;
                    fill.contents = new VesselContents { id = Rules.Story.supperDish, ml = Rules.Kitchen.servingMl };
                    Inventory.SetCondition(bowl, fill);
                    plan.meals--;
                    message = "따뜻한 버섯 수프를 한 그릇 받았다.";
                    break;
                case "light" when plan.logging && !plan.installing && plan.lamps == 0:
                    if (!Inventory.TryRemove(ItemIds.Timber, CampProjects.Wood)) return Result(false, "목재가 아직 모자라다.");
                    plan.installing = true;
                    message = "기둥은 내가 세울게. 저쪽부터 불을 밝혀 보자.";
                    break;
                case "lamp" when plan.installing && value == plan.lamps:
                    plan.lamps++;
                    if (plan.lamps < 4)
                    {
                        message = null;
                        break;
                    }
                    plan.installing = false;
                    plan.snowRemaining = SnowOnGround ? 1f : 0f;
                    CampStage = CampPhase.Searching;
                    message = "눈이 녹으니 물을 구하기 어렵겠어. 네가 처음 쉬었던 물가를 살펴봐 줄래?";
                    break;
                default: return Result(false, "이미 끝났거나 아직 할 수 없는 일이다.");
            }
            Camp = plan;
            return Result(true, message);
        }
    }
}
