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
        private Light glow;
        private float strength = -1;
        private bool interactive;
        internal string Fuel => recipe.Fuel;
        internal FirePoint Point => source.point;
        public override string DisplayName => source.cooking ? "간이 조리대" : recipe?.title ?? "";
        public override Vector3 NamePosition => transform.position + Vector3.up * 1.22f;
        public override bool CanInteract => interactive && base.CanInteract;
        private bool CanSleep => game.State.Supper == CampSupper.Fed && source.kitchen?.supplied == true;
        private bool CanCook => game.State.Rules.Kitchen != null && string.IsNullOrEmpty(source.facility) &&
            (source.cooking || game.State.CanMountPot);
        private void OpenKitchen() => game.Hud.OpenKitchen(source.point);
        public override string InteractionVerb => CanSleep ? "불 옆에서 잠들기" : CanCook ? "조리하기" : "불 살펴보기";

        internal bool Represents(HeatSource fire) => source.recipe == fire.recipe && source.facility == fire.facility &&
            source.point.x == fire.point.x && source.point.z == fire.point.z && source.cooking == fire.cooking &&
            (source.kitchen?.Mounted == true) == (fire.kitchen?.Mounted == true);

        internal static CampfireView Place(VillagePrototype game, HeatSource fire, Vector3 position)
        {
            var recipe = game.State.Rules.Recipe(fire.recipe);
            var view = new GameObject(recipe.title).AddComponent<CampfireView>();
            view.game = game;
            view.recipe = recipe;
            view.transform.SetParent(game.GroundGuideRoot, false);
            view.transform.position = position;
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
                    Instantiate(game.Settings.CookingStand, view.transform, false);
                if (fire.kitchen?.Mounted == true && game.Settings.CookingPot != null)
                    Instantiate(game.Settings.CookingPot, view.transform, false).transform.localPosition = Vector3.up * .46f;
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
            if (strength > 0)
                glow.intensity = strength * (2.6f + .55f * Mathf.PerlinNoise(transform.position.x, Time.unscaledTime * 9));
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
            var side = Vector3.ProjectOnPlane(worker.StandingPosition - transform.position, Vector3.up);
            if (side.sqrMagnitude < .01f) side = Vector3.back;
            if (worker.TryRestBeside(transform.position, side.normalized * 1.8f, HarvestWorker.GroundSleepRadius, out var bed))
                worker.CommandApproachAt(this, bed, game.RestAtHearth);
            else
                game.Hud.ShowToast("불 옆에 누울 공간을 확보해 주세요.");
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
