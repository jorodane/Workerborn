using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private Transform campWorks, lakeside;
        private CampWorkSpot workTarget, pantry, chopping, dinner;
        private CampProjects rendered;
        private readonly List<GameObject> canopies = new();
        private readonly List<(Transform Item, Vector3 Offset)> campFootings = new();
        private CampSupper seenSupper;
        private bool seenTown, calledByMoira;
        private Transform placementMarker;
        private readonly List<MonsterInteractable> herd = new();
        private readonly Dictionary<Color, Material> campPaint = new();
        private static readonly Color Timber = new(.34f, .19f, .095f), CanvasCloth = new(.74f, .56f, .32f),
            BedCloth = new(.33f, .48f, .46f), Leather = new(.46f, .20f, .10f);
        private Vector3 CampPoint(float x, float z)
        {
            var origin = State.Rules.CampJoinPoint ?? (155f, -216f);
            return SurfacePosition(origin.Item1 + x, origin.Item2 + z);
        }
        private static Transform Node(Transform parent, string title, Vector3 point)
        {
            var node = new GameObject(title).transform;
            node.SetParent(parent, false);
            node.position = point;
            return node;
        }

        private Transform Piece(Transform root, Vector3 center, Vector3 size, Color tint, float pitch = 0,
            PrimitiveType shape = PrimitiveType.Cube)
        {
            var block = GameObject.CreatePrimitive(shape);
            block.GetComponent<Collider>().enabled = false;
            Destroy(block.GetComponent<Collider>());
            var t = block.transform;
            t.SetParent(root, false);
            t.localPosition = center;
            t.localScale = size;
            t.localRotation = Quaternion.Euler(pitch, 0, 0);
            var renderer = block.GetComponent<Renderer>();
            renderer.sharedMaterial = Paint(tint);
            return t;
        }

        private Material Paint(Color tint)
        {
            if (campPaint.TryGetValue(tint, out var paint)) return paint;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { color = tint };
            campPaint.Add(tint, material);
            return material;
        }

        private Transform Prop(GameObject model, Transform parent, Vector3 position, float height)
        {
            if (model == null) return null;
            var instance = Instantiate(model, parent, false);
            var t = instance.transform;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            foreach (var col in instance.GetComponentsInChildren<Collider>()) col.enabled = false;
            var renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return t;
            Bounds b = renderers[0].bounds;
            foreach (var renderer in renderers) b.Encapsulate(renderer.bounds);
            float ratio = height / Mathf.Max(.02f, b.size.y);
            t.localPosition = position - parent.InverseTransformPoint(new Vector3(b.center.x, b.min.y, b.center.z)) * ratio;
            t.localScale *= ratio;
            return t;
        }

        private void CreateHerd()
        {
            if (settings.hillDeer == null || settings.deerModel == null) return;
            var points = new[] { new Vector2(173, -226), new Vector2(179, -233), new Vector2(184, -239), new Vector2(187, -248) };
            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i];
                var root = Node(mapRoot.transform, "Hill deer " + i, SurfacePosition(p.x, p.y));
                root.gameObject.SetActive(false);
                var model = Instantiate(settings.deerModel, root, false);
                model.transform.localPosition = Vector3.zero;
                var body = root.gameObject.AddComponent<CapsuleCollider>();
                body.center = Vector3.up * .74f;
                body.height = 1.48f;
                body.radius = .44f;
                var agent = root.gameObject.AddComponent<NavMeshAgent>();
                agent.radius = .4f;
                agent.speed = 1.75f;
                agent.height = 1.55f;
                root.gameObject.AddComponent<AnimalWander>();
                var target = root.gameObject.AddComponent<MonsterInteractable>();
                target.SetupHunt("고갯길 사슴", "hill-deer-" + i, settings.hillDeer);
                herd.Add(target);
            }
        }

        private void RefreshProjects()
        {
            if (lighting?.UpdateThaw(State) == true)
            {
#if !UNITY_SERVER
                surfaces?.RefitGround();
#endif
                foreach (var view in activeFires)
                    if (view != null)
                        view.GroundAfterThaw();
                foreach (var resident in villageCharacters.Values)
                    if (resident != null && resident.IsCollapsed && !resident.RidingPerson &&
                        resident.TryGetComponent<NpcRoutine>(out var routine))
                        routine.GroundRestMat();
                foreach (var (item, offset) in campFootings)
                {
                    if (item == null) continue;
                    var foot = item.position - offset;
                    item.position = SurfacePosition(foot.x, foot.z) + offset;
                    if (item.TryGetComponent<CampWorkSpot>(out var spot) && spot.Footing.HasValue)
                        spot.Footing = item.position;
                }
            }
            if (!State.ExtendedCamp) return;
            if (lakeside == null) BuildShore();
            var plan = State.Camp;
            bool town = State.CampStage == CampPhase.Journey;
            if (!calledByMoira && State.CampMorning && plan.ReadyForLight && !plan.logging &&
                !hud.CookingOpen && !hud.IsDialogueOpen && QuestResident("campcook") is { } moira &&
                worker.InReach(moira.StandingPosition, 12))
            {
                calledByMoira = true;
                hud.SayNearbyCharacter(moira, "잠깐 이리 와 볼래? 캠프에 불을 밝힐 방법이 생각났어.");
            }
            if (placementMarker != null && !PlacementInput) Destroy(placementMarker.gameObject);
            foreach (var deer in herd)
                if (deer != null && !deer.IsDefeated && deer.gameObject.activeSelf != (plan.hunting || town))
                    deer.gameObject.SetActive(plan.hunting || town);
            foreach (var roof in canopies)
                if (roof != null) roof.SetActive(plan.Built && !worker.InReach(Socket(2), 6));
            bool layoutUnchanged = rendered != null && rendered.windbreaks == plan.windbreaks &&
                rendered.furnishings == plan.furnishings && rendered.barracks == plan.barracks &&
                rendered.kitchen == plan.kitchen && rendered.relocate == plan.relocate && rendered.courses == plan.courses &&
                rendered.lamps == plan.lamps && rendered.meals == plan.meals && rendered.venison == plan.venison &&
                rendered.mushrooms == plan.mushrooms;
            if (layoutUnchanged && seenSupper == State.Supper && seenTown == town) return;
            if (rendered != null && !town && (hud.CookingOpen || PlacementInput)) return;
            rendered = plan;
            canopies.Clear();
            campFootings.Clear();
            seenTown = town;
            seenSupper = State.Supper;
            if (campWorks != null)
            {
                campWorks.gameObject.SetActive(false);
                Destroy(campWorks.gameObject);
            }
            workTarget = pantry = chopping = dinner = null;
            campWorks = Node(GroundGuideRoot, "Refugee works", Vector3.zero);
            if (town)
            {
                // Keep the overhangs clear of the loom, lamp posts and gathering table.
                House(CampPoint(-4, 10), 0);
                House(CampPoint(7, 10), -45);
                House(CampPoint(-7, -11), 155);
            }
            else
            {
                for (int i = 0; i < plan.windbreaks; i++)
                {
                    var bed = Installed(i);
                    if (i == 1 && State.CanRestAtHearth)
                    {
                        workTarget = Spot(bed, "내 잠자리", "잠들기", RestAtHearth);
                        workTarget.Footing = bed.position;
                    }
                }
                if (State.MakingBeds)
                    Materials(CampPoint(-1.8f, -2.3f), "바람막이 천", "잠자리 만들기", plan.windbreaks, "bed");
                for (int i = 0; i < plan.furnishings; i++) Installed(i + 2);
                if (plan.barracks && !plan.Built)
                    Materials(CampPoint(-2.5f, 3.4f), "막사 자재", plan.Furnishing, plan.furnishings + 2, "furnish");
                if (State.CampMorning)
                {
                    var pile = Node(campWorks, plan.Built ? "캠프 설계도" : "막사 천과 장대", CampPoint(-3, 2));
                    Piece(pile, Vector3.up * .12f, new Vector3(1, .19f, 1.1f), CanvasCloth);
                    if (plan.Built)
                    {
                        Piece(pile, Vector3.up * .23f, new Vector3(.82f, .02f, .75f), new Color(.9f, .82f, .65f));
                        for (int i = 0; i < 4; i++)
                            Piece(pile, new Vector3(i % 2 * .5f - .25f, .25f, i / 2 * .33f - .17f), new Vector3(.09f, .03f, .09f), Timber);
                    }
                    else
                        for (int i = 0; i < 3; i++)
                            Piece(pile, new Vector3(i * .13f, .28f, 0), new Vector3(.1f, 1.38f, .1f), Timber, 90, PrimitiveType.Cylinder);
                }
                if (plan.kitchen) OutdoorKitchen(plan);
            }
            for (int i = 0; i < plan.lamps; i++) Lamp(i);
            foreach (Transform item in campWorks)
            {
                // Furnishings stand on the common barracks floor, including
                // the lamp on the table. Keep their authored vertical offsets.
                var p = item.position;
                var floor = furnishingRoots.Contains(item) ? Socket(2) : SurfacePosition(p.x, p.z);
                campFootings.Add((item, p - floor));
            }
            furnishingRoots.Clear();
        }

        private CampWorkSpot Spot(Transform parent, string title, string verb, Action use)
        {
            var box = parent.gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(1.28f, .95f, .95f);
            box.center = Vector3.up * .45f;
            var spot = parent.gameObject.AddComponent<CampWorkSpot>();
            spot.Title = title;
            spot.Verb = verb;
            spot.Use = use;
            return spot;
        }

        private void Materials(Vector3 p, string title, string verb, int slot, string key)
        {
            var supply = Node(campWorks, title, p);
            Prop(settings.campCrate, supply, Vector3.zero, .7f);
            Piece(supply, new Vector3(0, .77f, 0), new Vector3(.8f, .15f, .56f), BedCloth);
            workTarget = Spot(supply, title, verb, () => PlaceCampPiece(slot, key));
        }

        private void PlaceCampPiece(int slot, string command)
        {
            if (WorldToolInput || AwaitingWorldCommand || IsWorldTransitioning) return;
            var point = Socket(slot);
            var preview = Node(campWorks, "Staged camp item", point);
            Shape(preview, slot);
            float facing = slot == 0 ? 180 : slot >= 3 && slot <= 12 ? State.Camp.Angle(2) : 0;
            if (placementMarker != null) Destroy(placementMarker.gameObject);
            placementMarker = Node(GroundGuideRoot, "표시된 자리", point + Vector3.up * .04f);
            float span = slot == 2 ? 3.3f : slot >= 7 && slot <= 12 ? .33f : .9f;
            placementMarker.rotation = Quaternion.Euler(0, facing, 0);
            var surfaceNormal = placementMarker.forward;
            if (slot == 12) placementMarker.Rotate(90, 0, 0);
            for (int i = 0; i < 4; i++)
            {
                var corner = Node(placementMarker, "모서리", placementMarker.position);
                corner.localRotation = Quaternion.Euler(0, 90 * i, 0);
                var gold = new Color(1, .79f, .25f);
                Piece(corner, new Vector3(span * .75f, 0, span), new Vector3(span * .5f, .045f, .052f), gold);
                Piece(corner, new Vector3(span, 0, span * .75f), new Vector3(.052f, .045f, span * .5f), gold);
            }
            hud.ShowToast($"금색 모서리에 맞춰 좌클릭으로 놓자.  ·  {GameplayBindings.RotationGuide} 회전");
            BeginPlacement(preview.gameObject, 1, (ground, _, angle) =>
            {
                // Measure the pointer against the actual surface, even when
                // the ordinary placement ray only reports the ground behind it.
                if ((slot == 11 || slot == 12) && WorkerbornInput.TryGetPointerPosition(out var cursor))
                {
                    var normal = slot == 11 ? Vector3.up : surfaceNormal;
                    var ray = WorldCamera.ScreenPointToRay(cursor);
                    if (new Plane(normal, point).Raycast(ray, out float hit)) ground = ray.GetPoint(hit);
                }
                float gap = slot == 11 || slot == 12 ? (ground - point).magnitude :
                    Vector3.ProjectOnPlane(ground - point, Vector3.up).magnitude;
                bool ready = gap <= (slot == 2 ? 4f : slot == 11 || slot == 12 ? .85f : 1.25f);
                return new PlacementPose(ready ? point : ground, facing + angle, ready ? null : "표시된 자리에 맞추자.");
            }, pose => PerformWorld(CampaignAction.HelpCamp, command, slot * 360 +
                (Mathf.RoundToInt(pose.Yaw) % 360 + 360) % 360), null, null, initialPoint: point);
            preview.gameObject.SetActive(false);
            Destroy(preview.gameObject);
            ShowClick(point);
        }

        private Vector3 Socket(int slot)
        {
            if (slot == 0) return CampPoint(0, 2.8f);
            if (slot == 1) return CampPoint(0, -3.4f);
            if (slot == 13) return CampPoint(4.8f, -2.2f);
            if (slot == 14) return CampPoint(-3.2f, -2.6f);
            var p = CampPoint(-3, 7);
            if (slot == 2) return p;
            int seat = (slot - 3) % 4;
            Vector3 local = slot == 11 ? new Vector3(1.85f, .91f, -1.55f) :
                slot == 12 ? new Vector3(0, 1.35f, 2.32f) :
                slot <= 6 ? new Vector3((seat - 1.5f) * 1.62f, .13f, .70f) :
                new Vector3((seat - 1.5f) * 1.62f, .14f, -.83f);
            return p + Quaternion.Euler(0, State.Camp.Angle(2), 0) * local;
        }

        private readonly HashSet<Transform> furnishingRoots = new();

        private Transform Installed(int slot)
        {
            var t = Node(campWorks, "Camp placement " + slot, Socket(slot));
            if (slot is >= 3 and <= 12) furnishingRoots.Add(t);
            t.rotation = Quaternion.Euler(0, State.Camp.Angle(slot), 0);
            Shape(t, slot);
            return t;
        }

        private void Shape(Transform t, int slot)
        {
            if (slot < 2)
            {
                for (int i = -1; i <= 1; i += 2)
                {
                    Piece(t, new Vector3(i * .93f, .66f, -.93f), new Vector3(.08f, 1.38f, .08f), Timber);
                    Piece(t, new Vector3(i * .92f, .32f, 0), new Vector3(.04f, .65f, 1.9f), CanvasCloth);
                }
                Piece(t, new Vector3(0, .64f, -.96f), new Vector3(1.92f, 1.28f, .06f), CanvasCloth, -7);
                Piece(t, new Vector3(0, 1.18f, -.7f), new Vector3(2, .06f, .72f), Leather, 24);
            }
            if (slot == 2)
            {
                Frame(t, false);
                Prop(settings.campTable, t, new Vector3(1.85f, .12f, -1.55f), .79f);
            }
            else if (slot <= 6)
            {
                Piece(t, new Vector3(0, .04f, 0), new Vector3(1.08f, .08f, 2.13f), BedCloth);
                Piece(t, new Vector3(0, .13f, -.78f), new Vector3(.89f, .14f, .36f), CanvasCloth);
                Piece(t, new Vector3(0, .10f, .45f), new Vector3(1.08f, .065f, 1.16f), Leather);
            }
            else if (slot < 11) Prop(settings.campBag, t, Vector3.zero, .48f);
            else if (slot == 11) Prop(settings.campLamp, t, Vector3.zero, .44f);
            else if (slot == 12)
            {
                Piece(t, Vector3.zero, new Vector3(.47f, .9f, .09f), BedCloth);
                Piece(t, Vector3.up * .38f, new Vector3(.78f, .24f, .11f), Leather);
                Piece(t, Vector3.up * .56f, new Vector3(.07f, .16f, .22f), Timber);
            }
            else Prop(slot == 13 ? settings.campCrate : settings.campTable, t, Vector3.zero, slot == 13 ? .61f : .78f);
        }

        private void Frame(Transform t, bool house)
        {
            var wall = house ? Timber : CanvasCloth;
            Piece(t, Vector3.zero, new Vector3(7.2f, .24f, 5), Timber);
            for (int i = -1; i <= 1; i += 2)
            {
                for (int j = -1; j <= 1; j += 2)
                    Piece(t, new Vector3(i * 3.5f, 1.18f, j * 2.4f), new Vector3(.18f, 2.36f, .18f), Timber);
                Piece(t, new Vector3(i * 3.52f, 1.12f, 0), new Vector3(.09f, 2.18f, 4.8f), wall);
                if (house)
                {
                    Piece(t, new Vector3(i * 2.18f, 1.1f, -2.4f), new Vector3(2.7f, 2.1f, .17f), wall);
                    Piece(t, new Vector3(i * 2.18f, 1.45f, -2.51f), new Vector3(1, .8f, .06f), new Color(1, .74f, .34f));
                }
                var roof = Piece(t, new Vector3(0, 2.82f, i * 1.34f), new Vector3(7.86f, .12f, 3.25f), house ? Leather : BedCloth, i * 25);
                roof.name = "Canopy";
                if (!house && t.name.StartsWith("Camp placement")) canopies.Add(roof.gameObject);
            }
            Piece(t, new Vector3(0, 1.1f, 2.4f), new Vector3(7, 2.2f, .12f), wall);
            Piece(t, new Vector3(0, 3.48f, 0), new Vector3(7.9f, .22f, .22f), Timber);
            if (house)
                for (int i = 0; i < 8; i++)
                    Piece(t, new Vector3(0, .25f + i * .27f, 2.5f), new Vector3(7.2f, .065f, .1f), Leather);
        }

        private void House(Vector3 point, float yaw)
        {
            var home = Node(campWorks, "Timber cottage", point);
            home.rotation = Quaternion.Euler(0, yaw, 0);
            Frame(home, true);
            Prop(settings.campLamp, home, new Vector3(.8f, 1.6f, -2.65f), .5f);
        }

        private Vector3 LampFoot(int i) => CampPoint(i == 0 || i == 3 ? -7 : 7, i < 2 ? -4.5f : 3.5f);
        private void Lamp(int i)
        {
            var pole = Node(campWorks, "Warm streetlight", LampFoot(i));
            Piece(pole, Vector3.up * 1.48f, new Vector3(.14f, 3.1f, .14f), Timber);
            Piece(pole, new Vector3(.25f, 2.93f, 0), new Vector3(.8f, .12f, .12f), Timber);
            Prop(settings.campLamp, pole, new Vector3(.54f, 2.17f, 0), .71f);
            var light = Node(pole, "Lantern glow", pole.TransformPoint(.54f, 2.28f, 0)).gameObject.AddComponent<Light>();
            light.color = new Color(1, .68f, .32f);
            light.intensity = 5;
            light.range = 10;
        }

        internal void ApproachCampBed()
        {
            if (workTarget != null) workTarget.RequestInteraction(worker);
        }

        private void OpenBoard()
        {
            if (State.HearthIndex >= 0 && chopping != null)
                hud.OpenBoard(State.Fires[State.HearthIndex].point, chopping.transform);
        }

        private void CollectDinner()
        {
            if (State.Camp.meals == 0) hud.ShowToast("아직 식탁에 나온 음식이 없다.");
            else PerformWorld(CampaignAction.HelpCamp, "dinner");
        }

        internal Transform ServingBoard()
        {
            var tray = new GameObject("손질한 재료").transform;
            Piece(tray, Vector3.down * .022f, new Vector3(.78f, .044f, .49f), Timber);
            Piece(tray, new Vector3(-.47f,-.022f,0), new Vector3(.19f,.04f,.12f), Leather);
            foreach (float z in new[] { -.226f, .226f })
                Piece(tray, new Vector3(0,.002f,z), new Vector3(.78f,.015f,.012f), Leather);
            return tray;
        }

        private Transform spareKnife;
        internal void ShowBoardKnife(bool active)
        {
            if (spareKnife != null) spareKnife.gameObject.SetActive(active);
        }

        internal Transform BoardKnife(Transform parent)
        {
            var grip = Node(parent, "Knife edge", parent.position);
            Prop(settings.campKnife, grip, Vector3.zero, .13f);
            Piece(grip, new Vector3(0, .018f, 0), new Vector3(.006f, .07f, .45f), Color.white);
            return grip;
        }

        internal BoardSlices BoardIngredient(Transform parent, string id, bool boiled = false)
        {
            var root = Node(parent, "Ingredient", parent.TransformPoint(0, .875f, 0));
            bool meat = id == CampProjects.Meat;
            var sample = root.gameObject.AddComponent<BoardSlices>();
            sample.Begin(meat, Paint(boiled ? new Color(.52f,.3f,.16f) : meat ? new Color(.57f, .13f, .10f) : Leather),
                Paint(boiled ? new Color(.78f,.58f,.44f) : meat ? new Color(.98f, .54f, .42f) : new Color(.97f, .86f, .66f)));
            return sample;
        }

        private void OutdoorKitchen(CampProjects plan)
        {
            bool crateMoved = plan.courses > 1 || plan.courses == 1 && !plan.relocate;
            var stock = crateMoved ? Installed(13) : Node(campWorks, "Food supply", CampPoint(-6, -3));
            if (!crateMoved) Shape(stock, 13);
            bool move = plan.relocate && plan.courses == 1;
            pantry = Spot(stock, $"식재 상자  ·  버섯 {plan.mushrooms}  고기 {plan.venison}", move ? "상자 옮기기" : plan.CookingDone ? "식재료 살펴보기" : "재료 꺼내기",
                () =>
                {
                    if (move) PlaceCampPiece(13, "move");
                    else if (plan.CookingDone) hud.ShowToast("니브가 쓸 재료를 남겨 두자.");
                    else PerformWorld(CampaignAction.HelpCamp, "stock", plan.courses);
                });
            pantry.Stock = true;
            var prep = Node(campWorks, "Cutting table", CampPoint(3, -3.7f));
            Prop(settings.campTable, prep, Vector3.zero, .8f);
            Piece(prep, Vector3.up * .83f, new Vector3(.84f, .08f, .54f), CanvasCloth);
            spareKnife = Prop(settings.campKnife, prep, new Vector3(.25f, .89f, .1f), .12f);
            chopping = Spot(prep, "도마", "재료 썰기", OpenBoard);
            bool moved = plan.courses >= 3 || plan.courses == 2 && !plan.relocate;
            var table = moved ? Installed(14) : Node(campWorks, "Dinner table", CampPoint(6, 1));
            if (!moved) Shape(table, 14);
            bool shift = plan.relocate && plan.courses == 2;
            for (int i = 0; i < plan.meals; i++)
                Prop(settings.FindItem(ItemIds.Bowl).WorldPrefab, table, new Vector3((i - 1) * .33f, .79f, 0), .16f);
            dinner = Spot(table, plan.meals > 0 ? $"식탁  ·  수프 {plan.meals}그릇" : "식탁", shift ? "식탁 옮기기" : plan.CookingDone ? "식사 확인" : "음식 차리기",
                () =>
                {
                    if (shift) PlaceCampPiece(14, "move");
                    else if (!plan.CookingDone) PerformWorld(CampaignAction.HelpCamp, "serve", plan.courses);
                    else CollectDinner();
                });
        }

        private WorldInteractable KitchenTarget()
        {
            var plan = State.Camp;
            if (!plan.kitchen) return npcs.FirstOrDefault(n => SubjectId(n) == "camphunter");
            if (plan.relocate) return plan.courses == 1 ? pantry : dinner;
            if (State.HearthIndex >= 0)
            {
                var fire = State.Fires[State.HearthIndex];
                var pot = fire.kitchen;
                if (pot?.preparedCourse == plan.courses + 1 && State.HasCourseBowl) return dinner;
                if (pot?.Ready == true || pot?.preparedCourse == plan.courses + 1 || pot?.Cuts.Length > 0) return FireView(fire.point);
            }
            return State.Inventory.AvailableCount(plan.courses == 0 ? ItemIds.Mushroom : CampProjects.Meat) > 0 ? chopping : pantry;
        }

        private WorldInteractable ProjectTarget()
        {
            var plan = State.Camp;
            if (State.MakingBeds || State.CanRestAtHearth) return workTarget;
            if (plan.hunting && !plan.reported && State.Inventory.AvailableCount(CampProjects.Meat) < 2 * CampProjects.Herd)
                return HarvestTrackingTarget(CampProjects.Meat);
            if (plan.logging && !plan.installing && State.Inventory.AvailableCount(ItemIds.Timber) < CampProjects.Wood)
                return HarvestTrackingTarget(ItemIds.Timber) ?? HarvestTrackingTarget(ItemIds.Branch);
            return npcs.FirstOrDefault(n => SubjectId(n) == State.CampContact);
        }
    }
}
