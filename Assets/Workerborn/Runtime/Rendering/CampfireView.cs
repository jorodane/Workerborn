using UnityEngine;

namespace Workerborn
{
    internal sealed class CampfireView : MonoBehaviour
    {
        private HeatSource source;
        private Transform flame;
        private Light glow;
        private Camera viewer;
        private float strength;

        internal bool Represents(HeatSource fire) => source.recipe == fire.recipe && source.facility == fire.facility &&
            source.point.x == fire.point.x && source.point.z == fire.point.z;

        internal static CampfireView Place(VillagePrototype game, HeatSource fire, Vector3 position)
        {
            var recipe = game.State.Rules.Recipe(fire.recipe);
            var view = new GameObject(recipe.title).AddComponent<CampfireView>();
            view.transform.SetParent(game.GroundGuideRoot, false);
            view.transform.position = position;
            view.transform.localScale = Vector3.one * recipe.scale;
            view.source = fire;
            view.viewer = game.WorldCamera;
            if (string.IsNullOrEmpty(fire.facility) && game.Settings.CampfirePrefab != null)
            {
                var wood = Instantiate(game.Settings.CampfirePrefab, view.transform, false);
                wood.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                // The supplied prop includes its own always-burning FX child.
                foreach (Transform fx in wood.transform)
                    fx.gameObject.SetActive(false);
                foreach (var collider in wood.GetComponents<Collider>())
                    collider.enabled = false;
            }

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Embers";
            var hit = quad.GetComponent<Collider>();
            hit.enabled = false;
            Destroy(hit);
            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = game.Settings.EmberMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            view.flame = quad.transform;
            view.flame.SetParent(view.transform, false);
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
            strength = amount;
            flame.gameObject.SetActive(amount > 0);
            glow.enabled = amount > 0;
            flame.localScale = new Vector3(1.18f, 2.2f, 1) * amount;
            float baseHeight = string.IsNullOrEmpty(source.facility) ? .16f : 0f;
            flame.localPosition = Vector3.up * (baseHeight + 1.1f * amount);
        }

        private void LateUpdate()
        {
            if (strength <= 0 || viewer == null)
                return;
            flame.rotation = Quaternion.Euler(0, viewer.transform.eulerAngles.y, 0);
            glow.intensity = strength * (2.6f + .55f * Mathf.PerlinNoise(transform.position.x, Time.unscaledTime * 9));
        }
    }
}
