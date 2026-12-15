#if !UNITY_SERVER
using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    // A camera-local layer over the ordinary winter forecast. It never
    // changes COZY, the saved weather or another player's view.
    [DefaultExecutionOrder(220)]
    internal sealed class ArrivalSnowstorm : MonoBehaviour
    {
        private VillagePrototype world;
        private Material storm;
        private Mesh screen;
        private Vector2 clearing;
        private float strength = 1f;

        internal static void Begin(VillagePrototype game)
        {
            if (game.State.Rules.CampJoinPoint is not { } end)
                return;
            var shader = Resources.Load<Shader>("ArrivalSnowstorm");
            if (shader == null || !shader.isSupported)
                return;
            var layer = new GameObject("Snow on the pass");
            layer.transform.SetParent(game.WorldCamera.transform, false);
            var effect = layer.AddComponent<ArrivalSnowstorm>();
            effect.world = game;
            effect.clearing = new Vector2(end.X, end.Z);
            effect.screen = new Mesh
            {
                name = "Wind and mist",
                vertices = new[] { new Vector3(-1, -1, 1), new Vector3(3, -1, 1), new Vector3(-1, 3, 1) },
                triangles = new[] { 0, 1, 2 }
            };
            layer.AddComponent<MeshFilter>().sharedMesh = effect.screen;
            var renderer = layer.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.allowOcclusionWhenDynamic = false;
            effect.storm = new Material(shader) { hideFlags = HideFlags.DontSave };
            renderer.sharedMaterial = effect.storm;
        }

        private void LateUpdate()
        {
            float target = 0f;
            if (world != null && world.InOpeningStorm && world.Worker != null)
            {
                var p = world.Worker.StandingPosition;
                float distance = Vector2.Distance(clearing, new Vector2(p.x, p.z));
                target = Mathf.SmoothStep(.12f, 1f, Mathf.InverseLerp(1.6f, 9f, distance));
            }
            strength = Mathf.MoveTowards(strength, target, Time.unscaledDeltaTime * .72f);
            if (strength <= 0f)
            {
                Destroy(gameObject);
                return;
            }
            float focus = world != null && world.Worker != null
                ? world.WorldCamera.WorldToViewportPoint(world.Worker.StandingPosition + Vector3.up).z : 7.5f;
            storm.SetVector("_Storm", new Vector4(strength, focus, TitleSettingsView.ReducedMotion ? .18f : 1f, 0f));
        }

        private void OnDestroy()
        {
            if (storm != null)
                Destroy(storm);
            if (screen != null)
                Destroy(screen);
        }
    }
}
#endif
