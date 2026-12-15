#if !UNITY_SERVER
using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    // A single local camera layer. The same authored range is used by
    // nameplates and targeting, independent of camera zoom and quests.
    [DefaultExecutionOrder(220)]
    internal sealed class WeatherFog : MonoBehaviour
    {
        private VillagePrototype world;
        private Material storm;
        private Mesh screen;
        private MeshRenderer layer;
        private float strength, range;
        private bool snow;

        internal static void Bind(VillagePrototype game)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return;
            var shader = Resources.Load<Shader>("WeatherFog");
            if (shader == null || !shader.isSupported)
                return;
            var layer = new GameObject("Weather fog") { layer = VillageWeather.SkyLayer };
            layer.transform.SetParent(game.WorldCamera.transform, false);
            var effect = layer.AddComponent<WeatherFog>();
            effect.world = game;
            effect.screen = new Mesh
            {
                name = "Wind and mist",
                vertices = new[] { new Vector3(-1, -1, 1), new Vector3(3, -1, 1), new Vector3(-1, 3, 1) },
                triangles = new[] { 0, 1, 2 }
            };
            layer.AddComponent<MeshFilter>().sharedMesh = effect.screen;
            var renderer = effect.layer = layer.AddComponent<MeshRenderer>();
            renderer.enabled = false;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.allowOcclusionWhenDynamic = false;
            effect.storm = new Material(shader) { hideFlags = HideFlags.DontSave };
            renderer.sharedMaterial = effect.storm;
        }

        private void LateUpdate()
        {
            if (world == null || world.Worker == null || world.CurrentInterior != null ||
                world.InRebirthZone || world.IsAppearanceEditing)
            {
                layer.enabled = false;
                strength = 0f;
                return;
            }

            var visibility = world.WeatherVisibility;
            bool foggy = visibility.Range > 0f;
            if (foggy)
            {
                range = visibility.Range;
                snow = visibility.Snow;
            }
            strength = Mathf.MoveTowards(strength, foggy ? 1f : 0f, Time.unscaledDeltaTime * .72f);
            layer.enabled = strength > 0f;
            if (!layer.enabled)
                return;
            var p = world.Worker.StandingPosition;
            storm.SetVector("_Storm", new Vector4(strength, range, TitleSettingsView.ReducedMotion ? .18f : 1f, snow ? 1f : 0f));
            storm.SetVector("_Observer", new Vector4(p.x, p.z, RenderSettings.ambientSkyColor.maxColorComponent, 0f));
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
