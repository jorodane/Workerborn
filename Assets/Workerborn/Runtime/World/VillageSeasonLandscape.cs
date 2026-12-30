using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Workerborn
{
    [Serializable]
    internal struct LandscapeSeasonColor
    {
        public Color color;
        [Range(0f, 1f)] public float vegetation;
        [Range(0f, 1f)] public float bareGround;
        [Range(0f, 1f)] public float brightnessFloor;

        internal LandscapeSeasonColor(Color color, float vegetation, float bareGround, float brightnessFloor)
        {
            this.color = color;
            this.vegetation = vegetation;
            this.bareGround = bareGround;
            this.brightnessFloor = brightnessFloor;
        }
    }

    // Keep the authored terrain and collider data available to navigation and era changes.
    // Temporary copies change the rendering layers without editing the landscape assets.
    internal sealed partial class VillageSeasonLandscape : IDisposable
    {
        private enum Surface { Ground, GrassyGround, Grass, Leaves, Needles }
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTex = Shader.PropertyToID("_MainTex");
        private static readonly int ForestMainTexture = Shader.PropertyToID("_Main_Texture");
        private static readonly int Palette = Shader.PropertyToID("_Palette");
        private static readonly int Blend = Shader.PropertyToID("_Blend");
        private static readonly int BrightnessFloor = Shader.PropertyToID("_BrightnessFloor");
        private static readonly int SnowGround = Shader.PropertyToID("_SnowGround");
        private static readonly int GreenOnly = Shader.PropertyToID("_GreenOnly");
        private static readonly int[] GrassColors = { Shader.PropertyToID("_Color"), Shader.PropertyToID("_Color01"), Shader.PropertyToID("_Color02") };

        private readonly Terrain terrain;
        private readonly TerrainCollider collider;
        private readonly Material blit;
        private readonly Dictionary<(Texture2D Source, Surface Surface), Texture2D> textures = new Dictionary<(Texture2D, Surface), Texture2D>();
        private readonly Dictionary<Material, Material> grassMaterials = new Dictionary<Material, Material>();
        private readonly Dictionary<(Material Original, Surface Surface), Material> treeMaterials = new Dictionary<(Material, Surface), Material>();
        private readonly List<(Renderer Renderer, Material[] Original)> trees = new List<(Renderer, Material[])>();
        private TerrainData source, display;
        private TerrainLayer[] layers;
        private DetailPrototype[] detail;
        private Transform detailRoot;
        private VillageSeason? applied;

        private readonly SnowSlopes slopes;
        internal VillageSeasonLandscape(Terrain terrain, Shader shader, IReadOnlyList<HarvestableCrop> crops, SnowSlopes slopes)
        {
            this.slopes = slopes;
            this.terrain = terrain;
            collider = terrain.GetComponent<TerrainCollider>();
            blit = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            foreach (var crop in crops)
                if (crop is LoggingTree tree && tree.FoliageVisual != null)
                    foreach (var renderer in tree.FoliageVisual.GetComponentsInChildren<MeshRenderer>(true))
                        BindTreeMaterials(renderer, tree.Deciduous ? Surface.Leaves : Surface.Needles);
        }

        internal void Apply(VillageSeason season, LandscapeSeasonColor palette)
        {
            if (terrain == null || terrain.terrainData == null)
                return;
            if (terrain.terrainData != display)
            {
                ClearTerrain();
                PrepareTerrain(terrain.terrainData);
            }
            if (applied == season)
                return;
            bool winter = season == VillageSeason.Samhain;
            bool changeSnow = winter || applied == VillageSeason.Samhain;
            if (changeSnow)
            {
                heated.Clear();
                wanted.Clear();
                SetSnowpack(winter ? SnowCover.FullDepth : 0f);
            }
            applied = season;

            var originalLayers = source.terrainLayers;
            var originalDetail = source.detailPrototypes;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i] == null)
                    continue;
                bool vegetation = originalLayers[i].name.Contains("grass", StringComparison.OrdinalIgnoreCase);
                float strength = vegetation ? palette.vegetation : palette.bareGround;
                var texture = originalLayers[i].diffuseTexture;
                layers[i].diffuseTexture = strength > 0f ? Variant(texture, vegetation ? Surface.GrassyGround : Surface.Ground) : texture;
            }
            for (int i = 0; i < detail.Length; i++)
            {
                detail[i].prototypeTexture = Variant(originalDetail[i].prototypeTexture, Surface.Grass);
                detail[i].healthyColor = Color.Lerp(originalDetail[i].healthyColor, Color.white, palette.vegetation);
                detail[i].dryColor = Color.Lerp(originalDetail[i].dryColor, Color.white, palette.vegetation);
            }
            foreach (var entry in grassMaterials)
            {
                TryChangeTexture(entry.Key, entry.Value, Surface.Grass);
                foreach (int color in GrassColors)
                    if (entry.Key.HasProperty(color))
                    {
                        Color original = entry.Key.GetColor(color);
                        Color neutral = new Color(1f, 1f, 1f, original.a);
                        entry.Value.SetColor(color, Color.Lerp(original, neutral, palette.vegetation));
                    }
            }
            foreach (var entry in textures)
            {
                float strength = entry.Key.Surface switch
                {
                    Surface.Ground => palette.bareGround,
                    Surface.Needles => season == VillageSeason.Samhain ? palette.vegetation * .94f : 0f,
                    _ => palette.vegetation
                };
                bool includesBark = entry.Key.Surface is Surface.Leaves or Surface.Needles &&
                    !IsLeafTexture(entry.Key.Source);
                Paint(entry.Key.Source, entry.Value, strength, palette, includesBark,
                    season == VillageSeason.Samhain && entry.Key.Surface is Surface.Ground or Surface.GrassyGround);
            }
            // Winter needs both surfaces from the first frame. Steep faces
            // keep the original layers even before the first fire is lit.
            display.terrainLayers = winter ? Pair(layers, source.terrainLayers) : layers;
            display.detailPrototypes = winter ? Pair(detail, source.detailPrototypes) : detail;
            display.RefreshPrototypes();
            if (changeSnow) PaintSeason(winter);
            terrain.Flush();
        }

        private void PrepareTerrain(TerrainData data)
        {
            source = data;
            slopes.Use(data);
            display = Object.Instantiate(source);
            display.hideFlags = HideFlags.DontSave;
            applied = null;
            layers = source.terrainLayers;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i] == null)
                    continue;
                string name = layers[i].name;
                layers[i] = Object.Instantiate(layers[i]);
                layers[i].name = name;
                layers[i].hideFlags = HideFlags.DontSave;
            }

            detail = Array.ConvertAll(source.detailPrototypes, prototype => new DetailPrototype(prototype));
            var root = new GameObject("Seasonal terrain detail prototypes") { hideFlags = HideFlags.HideAndDontSave };
            detailRoot = root.transform;
            detailRoot.SetParent(terrain.transform, false);
            root.SetActive(false);
            var copies = new Dictionary<GameObject, GameObject>();
            foreach (var prototype in detail)
            {
                if (!prototype.usePrototypeMesh || prototype.prototype == null)
                    continue;
                if (!copies.TryGetValue(prototype.prototype, out var copy))
                {
                    copy = Object.Instantiate(prototype.prototype, detailRoot);
                    copies.Add(prototype.prototype, copy);
                    foreach (var mesh in copy.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var materials = mesh.sharedMaterials;
                        for (int i = 0; i < materials.Length; i++)
                        {
                            var original = materials[i];
                            if (original == null)
                                continue;
                            if (!grassMaterials.TryGetValue(original, out var material))
                                grassMaterials.Add(original, material = new Material(original) { hideFlags = HideFlags.DontSave });
                            materials[i] = material;
                        }
                        mesh.sharedMaterials = materials;
                    }
                }
                prototype.prototype = copy;
            }
            terrain.terrainData = display;
            if (collider != null && collider.terrainData == source)
                collider.terrainData = display;
        }

        private void BindTreeMaterials(Renderer renderer, Surface surface)
        {
            var originals = renderer.sharedMaterials;
            var replacements = (Material[])originals.Clone();
            bool changed = false;
            for (int i = 0; i < originals.Length; i++)
            {
                var original = originals[i];
                if (original == null || !TryMainTexture(original, out int property, out var texture) ||
                    property == ForestMainTexture && !IsLeafTexture(texture))
                    continue;
                if (!treeMaterials.TryGetValue((original, surface), out var material))
                {
                    material = new Material(original) { hideFlags = HideFlags.DontSave };
                    material.SetTexture(property, Variant(texture, surface));
                    treeMaterials.Add((original, surface), material);
                }
                replacements[i] = material;
                changed = true;
            }
            if (!changed)
                return;
            trees.Add((renderer, originals));
            renderer.sharedMaterials = replacements;
        }

        private void TryChangeTexture(Material original, Material result, Surface surface)
        {
            if (TryMainTexture(original, out int property, out var texture))
                result.SetTexture(property, Variant(texture, surface));
        }

        private static bool IsLeafTexture(Texture2D texture) =>
            texture.name.StartsWith("Leaves_", StringComparison.OrdinalIgnoreCase);

        private static bool TryMainTexture(Material material, out int property, out Texture2D texture)
        {
            property = material.HasProperty(ForestMainTexture) ? ForestMainTexture :
                material.HasProperty(BaseMap) ? BaseMap : MainTex;
            texture = material.HasProperty(property) ? material.GetTexture(property) as Texture2D : null;
            return texture != null;
        }

        private Texture2D Variant(Texture2D original, Surface surface)
        {
            if (original == null)
                return null;
            var key = (original, surface);
            if (!textures.TryGetValue(key, out var texture))
            {
                int width = Mathf.Min(original.width, 1024);
                int height = Mathf.Min(original.height, 1024);
                texture = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: true, linear: false)
                {
                    name = original.name + " (Season)", hideFlags = HideFlags.DontSave,
                    wrapMode = original.wrapMode, filterMode = original.filterMode, anisoLevel = original.anisoLevel
                };
                textures.Add(key, texture);
            }
            return texture;
        }

        private void Paint(Texture2D original, Texture2D target, float strength, LandscapeSeasonColor palette, bool greenOnly, bool snowGround)
        {
            var previous = RenderTexture.active;
            bool previousSRgb = GL.sRGBWrite;
            var scratch = RenderTexture.GetTemporary(target.width, target.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            try
            {
                blit.SetColor(Palette, palette.color);
                blit.SetFloat(Blend, strength);
                blit.SetFloat(BrightnessFloor, palette.brightnessFloor);
                blit.SetFloat(GreenOnly, greenOnly ? 1f : 0f);
                blit.SetFloat(SnowGround, snowGround ? 1f : 0f);
                GL.sRGBWrite = scratch.sRGB && QualitySettings.activeColorSpace == ColorSpace.Linear;
                Graphics.Blit(original, scratch, blit);
                RenderTexture.active = scratch;
                target.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
                target.Apply(updateMipmaps: true);
            }
            finally
            {
                GL.sRGBWrite = previousSRgb;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(scratch);
            }
        }

        private void ClearTerrain()
        {
            if (display == null)
                return;
            if (terrain != null && terrain.terrainData == display)
                terrain.terrainData = source;
            if (collider != null && collider.terrainData == display)
                collider.terrainData = source;
            restoredHeights |= applied == VillageSeason.Samhain;
            nextHeatCheck = 0f;
            heated.Clear();
            Object.Destroy(display);
            foreach (var layer in layers)
                if (layer != null) Object.Destroy(layer);
            foreach (var material in grassMaterials.Values)
                Object.Destroy(material);
            if (detailRoot != null)
                Object.Destroy(detailRoot.gameObject);
            grassMaterials.Clear();
            display = null;
        }

        public void Dispose()
        {
            ClearTerrain();
            foreach (var tree in trees)
                if (tree.Renderer != null)
                    tree.Renderer.sharedMaterials = tree.Original;
            foreach (var material in treeMaterials.Values)
                Object.Destroy(material);
            foreach (var texture in textures.Values)
                Object.Destroy(texture);
            Object.Destroy(blit);
        }
    }
}
