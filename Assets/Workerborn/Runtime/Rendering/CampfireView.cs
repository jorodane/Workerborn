using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    internal sealed class CampfireView : WorldInteractable
    {
        private VillagePrototype game;
        private HeatSource source;
        private IgnitionRecipe recipe;
        private Transform flame;
        private VesselFill contents;
        private GameObject jug;
        private VesselFill jugContents;
        private int displayedRevision = -1;
        private KitchenState displayed;
        private bool wasLit;
        private string cookingStatus;
        private readonly List<GameObject> pieces = new();
        private string solids;
        internal void Swirl(Vector3 point)
        {
            var center = Surface;
            for (int i = 0; i < pieces.Count; ++i)
            {
                float angle = Mathf.Atan2(point.z - center.z, point.x - center.x) + i * 2.4f;
                pieces[i].transform.position = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) *
                    (.055f + .019f * (i % 3)) * transform.lossyScale.x;
            }
        }

        private void ShowIngredients(KitchenState kitchen)
        {
            var inputs = kitchen.Ready ? kitchen.output.ingredients : System.Array.ConvertAll(kitchen.inputs, x => x.id);
            string key = string.Join("|", inputs ?? System.Array.Empty<string>());
            if (solids != key)
            {
                solids = key;
                foreach (var piece in pieces) Destroy(piece);
                pieces.Clear();
                if (inputs == null || contents == null) return;
                foreach (string id in inputs)
                {
                    if (pieces.Count == 6) break;
                    if (!ItemCatalog.Contains(id) || ItemCatalog.Get(id).IngredientMl <= 0 ||
                        game.Settings.FindItem(id)?.WorldPrefab is not { } prefab) continue;
                    var piece = Instantiate(prefab, transform, false);
                    foreach (var collider in piece.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                    if (piece.GetComponentInChildren<Renderer>() is { } part)
                    {
                        float size = part.bounds.size.magnitude;
                        if (size > .0001f) piece.transform.localScale *= .085f * transform.lossyScale.x / size;
                    }
                    pieces.Add(piece);
                }
            }
            Swirl(Surface + transform.forward);
        }
        internal Renderer[] Stand { get; private set; } = System.Array.Empty<Renderer>();
        private int previewFrame = -1;
        private int dryVolume;
        internal Vector3 Rim => contents != null ? contents.Rim : transform.TransformPoint(Vector3.up * .79f);
        internal Vector3 Surface => contents != null ? contents.Surface : Rim;
        internal void PreviewVolume(KitchenState pot, string material, int change)
        {
            previewFrame = Time.frameCount;
            displayedRevision = -1;
            int ml = pot.Volume + change;
            float snow = pot.Count(VesselContents.Snow) - (float)pot.meltedFraction;
            if (material == VesselContents.Snow) snow += change;
            if (snow > 0) contents?.ShowSnow(snow, ml - snow - dryVolume, pot.Capacity);
            else contents?.Show(pieces.Count == 0 ? material : null, ml > dryVolume ? ml : 0, pot.Capacity);
            Swirl(Surface + transform.forward);
        }

        internal void RefreshContents(KitchenState pot, bool lit)
        {
            if (pot == null || previewFrame == Time.frameCount) return;
            if (displayed == pot && wasLit == lit && displayedRevision == pot.revision) return;
            displayed = pot;
            wasLit = lit;
            bool changed = displayedRevision != pot.revision;
            displayedRevision = pot.revision;
            if (jug != null)
            {
                jug.SetActive(!pot.jugTaken);
                jugContents?.Show(VesselContents.Water, pot.waterMl, game.State.Rules.Kitchen.waterCapacityMl);
            }
            string material = pot.Ready ? pot.output.id : pot.inputs.Length == 1 ? pot.inputs[0].id :
                pot.DrawId(game.State.Rules.Kitchen) ?? pot.recipe;
            var rules = game.State.Rules.Kitchen;
            dryVolume = 0;
            foreach (var input in pot.inputs)
                if (!rules.CanPour(input.id)) dryVolume += input.ml;
            if (pot.Ready && !rules.Liquid(pot.output.id)) dryVolume = pot.Volume;
            // Solids sit on the bottom until liquid lifts them. Once submerged
            // their displacement contributes to the same level as the gauge.
            var dish = pot.Ready ? rules.Dish(pot.output.id) : rules.Match(pot,
                pot.supplied && game.State.Supper == CampSupper.Cooking ? game.State.Rules.Story?.supperDish : null);
            cookingStatus = pot.Volume > 0 ? pot.HeatStatus(rules, dish, lit) : "";
            int snow = pot.Count(VesselContents.Snow);
            if (snow > 0)
            {
                int water = pot.Count(VesselContents.Water);
                cookingStatus = $"눈 {snow:N0} · 물 {water:N0} mL · {cookingStatus}";
                float remaining = snow - (float)pot.meltedFraction;
                contents?.ShowSnow(remaining, pot.Volume - remaining - dryVolume, pot.Capacity);
            }
            else
                contents?.Show(material, pot.Volume > dryVolume ? pot.Volume : 0, pot.Capacity, dish?.id,
                    dish == null ? 0 : pot.simmerSeconds / dish.secondsAtHeat);
            contents?.Simmer(lit && pot.heat > -2 && snow == 0 ? (pot.Temperature - 20) / 80 : 0);
            if (changed) ShowIngredients(pot);
        }
        private void FloatIngredients()
        {
            if (pieces.Count == 0) return;
            float y = Surface.y;
            foreach (var piece in pieces)
            {
                var p = piece.transform.position;
                if (p.y != y) piece.transform.position = new Vector3(p.x, y, p.z);
            }
        }

        private Light glow;
        private float strength = -1;
        private bool interactive;
        internal string Fuel => recipe.Fuel;
        internal FirePoint Point => source.point;
        protected override float DefaultDistance => CanCook ? 1.05f : base.DefaultDistance;
        public override bool ShowNameByDefault => !string.IsNullOrEmpty(cookingStatus);
        public override string DisplayName => !source.cooking ? recipe?.title ?? "" :
            string.IsNullOrEmpty(cookingStatus) ? "간이 조리대" : "솥  ·  " + cookingStatus;
        public override Vector3 NamePosition => transform.position + Vector3.up * 1.22f;
        public override bool CanInteract => interactive && base.CanInteract;
        private bool CanSleep => game.State.CanRestAtHearth && source.kitchen?.supplied == true;
        private bool CanCook => game.State.Rules.Kitchen != null && string.IsNullOrEmpty(source.facility) &&
            (source.cooking || game.State.CanMountPot);
        private void OpenKitchen() => game.Hud.OpenKitchen(source.point);
        public override string InteractionVerb => CanSleep ? "불 옆에서 잠들기" : CanCook ? "조리하기" : "불 살펴보기";

        internal bool Represents(HeatSource fire) => source.yaw == fire.yaw && source.recipe == fire.recipe && source.facility == fire.facility &&
            source.point.x == fire.point.x && source.point.z == fire.point.z && source.cooking == fire.cooking && source.kitchen?.vessel == fire.kitchen?.vessel &&
            (source.kitchen?.Mounted == true) == (fire.kitchen?.Mounted == true);

        internal static CampfireView Place(VillagePrototype game, HeatSource fire, Vector3 position)
        {
            var recipe = game.State.Rules.Recipe(fire.recipe);
            var view = new GameObject(recipe.title).AddComponent<CampfireView>();
            view.game = game;
            view.recipe = recipe;
            view.transform.SetParent(game.GroundGuideRoot, false);
            view.transform.SetPositionAndRotation(position, Quaternion.Euler(0, fire.yaw, 0));
            view.transform.localScale = Vector3.one * recipe.scale;
            view.source = fire;
            bool outdoor = string.IsNullOrEmpty(fire.facility);
            if (outdoor && game.Settings.CampfirePrefab != null)
            {
                var wood = Instantiate(game.Settings.CampfirePrefab, view.transform, false);
                wood.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                view.flame = wood.transform.Find("P_FX_fire");
            }
            if (view.flame == null && game.Settings.FireEffect != null)
                view.flame = Instantiate(game.Settings.FireEffect, view.transform, false).transform;
            if (fire.cooking)
            {
                if (game.Settings.CookingStand != null)
                    view.Stand = Instantiate(game.Settings.CookingStand, view.transform, false)
                        .GetComponentsInChildren<Renderer>();
                if (fire.kitchen?.Mounted == true && game.Settings.CookingPot != null)
                {
                    var item = game.Settings.FindItem(fire.kitchen.vessel);
                    var model = Instantiate(item?.WorldPrefab ?? game.Settings.CookingPot, view.transform, false);
                    model.transform.localPosition = Vector3.up * .46f;
                    view.contents = VesselFill.Attach(model, item, game.Settings.VesselLiquid);
                }
                if (fire.kitchen?.supplied == true && game.Settings.FindItem(ItemIds.WaterJug) is { WorldPrefab: { } bucket } jug)
                {
                    view.jug = Instantiate(bucket, view.transform, false);
                    view.jug.transform.localPosition = new Vector3(.93f, 0, .28f);
                    view.jug.transform.localScale *= jug.HeldScale;
                    view.jugContents = VesselFill.Attach(view.jug, jug, game.Settings.VesselLiquid);
                }
                view.RefreshContents(fire.kitchen, game.State.IsLit(fire));
            }
            foreach (var collider in view.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            foreach (var light in view.GetComponentsInChildren<Light>(true))
                light.gameObject.SetActive(false);
            view.interactive = outdoor && fire.expiresAt > 0;
            if (view.interactive)
            {
                view.gameObject.layer = PointerTargeting.HoverAssistLayer;
                var hit = view.gameObject.AddComponent<SphereCollider>();
                hit.radius = .56f;
                hit.center = Vector3.up * .26f;
                hit.isTrigger = true;
            }
            view.glow = new GameObject("Firelight").AddComponent<Light>();
            view.glow.transform.SetParent(view.transform, false);
            view.glow.transform.localPosition = Vector3.up * .56f;
            view.glow.type = LightType.Point;
            view.glow.range = recipe.radius;
            view.glow.color = new Color(1f, .52f, .19f);
            view.Burn(0);
            return view;
        }

        internal void GroundAfterThaw()
        {
            if (string.IsNullOrEmpty(source.facility))
                transform.position = game.SurfacePosition(source.point.x, source.point.z);
        }

        internal void Burn(float amount)
        {
            if (strength == amount) return;
            strength = amount;
            if (flame != null)
            {
                flame.gameObject.SetActive(amount > 0);
                flame.localScale = Vector3.one * amount * (source.cooking ? .68f : 1f);
            }
            glow.enabled = amount > 0;
        }

        private void LateUpdate()
        {
            FloatIngredients();
            if (strength <= 0) return;
            float t = Time.unscaledTime;
            Vector3 p = transform.position;
            float flare = Mathf.PerlinNoise(p.x, t * 1.8f);
            float flutter = Mathf.PerlinNoise(p.z, t * 8f);
            glow.color = Color.Lerp(new Color(1f, .40f, .13f), new Color(1f, .65f, .26f), flare);
            glow.intensity = strength * (2.25f + .95f * flare + .30f * flutter);
        }

        private void Inspect()
        {
            foreach (var current in game.State.Fires)
                if (Represents(current))
                {
                    int minutes = game.State.RemainingMinutes(current);
                    game.Hud.ShowToast($"{DisplayName}  ·  {minutes / 60}시간 {minutes % 60}분 남음\n" +
                        $"{ItemCatalog.Get(Fuel).Name} 1개로 {recipe.fuelMinutes}분 연장  ·  최대 {recipe.maximumMinutes / 60f:0.#}시간");
                    return;
                }
        }

        protected override void Interact(HarvestWorker worker)
        {
            if (!CanSleep)
            {
                worker.CommandApproach(this, CanCook ? OpenKitchen : Inspect);
                return;
            }
            if (game.State.ExtendedCamp)
            {
                game.ApproachCampBed();
                return;
            }
            var side = Vector3.ProjectOnPlane(worker.StandingPosition - transform.position, Vector3.up);
            if (side.sqrMagnitude < .01f) side = Vector3.back;
            if (worker.TryRestBeside(transform.position, side.normalized * 1.8f, HarvestWorker.GroundSleepRadius, out var bed))
                worker.CommandApproachAt(this, bed, game.RestAtHearth);
            else
                game.Hud.ShowToast("불 옆에 누울 공간을 확보해야 한다.");
        }

        public override void AddContextActions(VillagePrototype village, List<WorldContextAction> actions)
        {
            base.AddContextActions(village, actions);
            if (CanSleep && CanCook)
                actions.Add(new WorldContextAction("조리하기", () => village.Worker.CommandApproach(this, OpenKitchen)));
            if (CanSleep || CanCook)
                actions.Add(new WorldContextAction("불 살펴보기", () => village.Worker.CommandApproach(this, Inspect)));
        }

        internal int Supply(int entry)
        {
            if (game.IsOnline)
            {
                // The server returns the updated stack in the command reply.
                VillageSession.Instance.Submit(CampaignAction.FuelFire, value: entry, ignition: new IgnitionCommand { target = source });
                return 0;
            }
            Vector3 actor = game.Worker.StandingPosition;
            return game.Perform(() => game.State.TryFeedFire(source, new FirePoint(actor.x, actor.z), entry)) ? 1 : 0;
        }
    }
}
