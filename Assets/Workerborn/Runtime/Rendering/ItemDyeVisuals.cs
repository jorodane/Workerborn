using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Workerborn
{
    // A private albedo/material per affected surface, never a modification of the
    // shared model, imported textures, shader, or project rendering settings.
    // Build all region layers together before assigning anything, including when
    // two equipped items share a renderer (the native P09 trousers/boots).
    internal sealed class ItemDyeVisuals : IDisposable
    {
        private readonly struct Layer
        {
            internal readonly DyeSurface Surface;
            internal readonly DyeMethod Method;
            internal readonly DyeColor Color;

            internal Layer(DyeSurface surface, DyeMethod method, DyeColor color)
            {
                Surface = surface; Method = method; Color = color;
            }
        }

        private readonly Dictionary<(Renderer Renderer, int Index), List<Layer>> pending =
            new Dictionary<(Renderer, int), List<Layer>>();
        // Identical finishes can share an immutable generated material even
        // across characters and ground drops. Reference count the active
        // assignments; never grow an unbounded library of edited colors.
        private sealed class Variant
        {
            internal Material Material;
            internal Texture2D Texture;
            internal int Uses;
        }

        private static readonly Dictionary<string, Variant> variants = new Dictionary<string, Variant>();
        private readonly List<(Renderer Renderer, int Index, Material Original, string Key, Variant Dye)> assigned =
            new List<(Renderer, int, Material, string, Variant)>();

        internal void Add(IEnumerable<Renderer> renderers, ItemDefinition item, EquipmentCondition condition)
        {
            if (item == null || condition.dyes == null || condition.dyes.Length == 0)
                return;
            foreach (var renderer in renderers)
            {
                if (renderer == null || !renderer.enabled)
                    continue;
                var materials = renderer.sharedMaterials;
                for (int index = 0; index < materials.Length; index++)
                {
                    var original = materials[index];
                    if (original == null)
                        continue;
                    foreach (var definition in item.DyeRegions)
                    {
                        if (definition?.region == null || definition.surfaces == null ||
                            condition.DyeFor(definition.region.id) is not ItemDyeChoice choice ||
                            !ItemDyeCatalog.TryResolve(definition.region.material, choice.method, choice.color, out var method, out var color))
                            continue;
                        foreach (var surface in definition.surfaces)
                        {
                            if (surface == null ||
                                !string.IsNullOrEmpty(surface.renderer) && renderer.name != surface.renderer ||
                                surface.material != null && original != surface.material ||
                                (surface.source != null ? !UsesTexture(original, surface.source) :
                                    surface.material == null || string.IsNullOrEmpty(surface.colorProperty) || !original.HasColor(surface.colorProperty)))
                                continue;
                            var key = (renderer, index);
                            if (!pending.TryGetValue(key, out var layers))
                                pending.Add(key, layers = new List<Layer>());
                            layers.Add(new Layer(surface, method, color));
                            // Only one binding for this region on this material.
                            break;
                        }
                    }
                }
            }
        }

        private static bool UsesTexture(Material material, Texture source)
        {
            foreach (string property in material.GetTexturePropertyNames())
                if (material.GetTexture(property) == source)
                    return true;
            return false;
        }

        internal void Apply()
        {
            foreach (var entry in pending)
            {
                var (renderer, index) = entry.Key;
                if (renderer == null)
                    continue;
                var materials = renderer.sharedMaterials;
                if (index >= materials.Length || materials[index] == null)
                    continue;
                var original = materials[index];
                string key = VariantKey(original, entry.Value);
                if (!variants.TryGetValue(key, out var variant))
                {
                    variant = Build(original, entry.Value);
                    if (variant == null)
                        continue;
                    variants.Add(key, variant);
                }
                variant.Uses++;
                assigned.Add((renderer, index, original, key, variant));
                materials[index] = variant.Material;
                renderer.sharedMaterials = materials;
            }
            pending.Clear();
        }

        private static string VariantKey(Material original, List<Layer> layers)
        {
            string key = original.GetInstanceID().ToString();
            foreach (var layer in layers)
            {
                var surface = layer.Surface;
                key += $"|{surface.source?.GetInstanceID() ?? 0}:{surface.colorProperty}:{surface.readableAlbedo?.GetInstanceID() ?? 0}:" +
                    $"{surface.readableAlbedoResource}:{surface.mask?.GetInstanceID() ?? 0}:{surface.maskResource}:" +
                    $"{(int)surface.maskChannel}:{surface.referenceBrightness:R}:" +
                    $"{layer.Method.Id}:{layer.Color.RGB}";
            }
            return key;
        }

        // Large authored CPU inputs are loaded only while composing a new
        // variant, then released. An undyed village pays no texture-memory
        // cost for all of the possible dye masks and copies.
        private sealed class DyeInputs : IDisposable
        {
            private readonly Dictionary<string, Texture2D> resources = new Dictionary<string, Texture2D>();

            internal Texture2D Resolve(Texture2D texture, string resource)
            {
                if (texture != null || string.IsNullOrEmpty(resource))
                    return texture;
                if (!resources.TryGetValue(resource, out var loaded))
                    resources[resource] = loaded = Resources.Load<Texture2D>(resource);
                return loaded;
            }

            public void Dispose()
            {
                foreach (var texture in resources.Values)
                    if (texture != null)
                        Resources.UnloadAsset(texture);
            }
        }

        private static Variant Build(Material original, List<Layer> layers)
        {
            using var inputs = new DyeInputs();
            var surface = layers[0].Surface;
            if (surface.source == null)
            {
                var solid = new Material(original) { name = original.name + " (item dye)", hideFlags = HideFlags.DontSave };
                foreach (var layer in layers)
                    if (layer.Surface.source == null && original.HasColor(layer.Surface.colorProperty))
                    {
                        var sourceColor = original.GetColor(layer.Surface.colorProperty);
                        int rgb = layer.Color.RGB;
                        Color target = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                        target.a = sourceColor.a;
                        solid.SetColor(layer.Surface.colorProperty, Color.Lerp(sourceColor, target, layer.Method.Coverage));
                    }
                return new Variant { Material = solid };
            }
            var albedo = inputs.Resolve(surface.readableAlbedo, surface.readableAlbedoResource);
            if (albedo == null && string.IsNullOrEmpty(surface.readableAlbedoResource))
                albedo = surface.source;
            if (albedo == null || !albedo.isReadable)
                return null;
            var basis = albedo.GetPixels32();
            var pixels = (Color32[])basis.Clone();
            var masks = new Dictionary<Texture2D, Color32[]>();
            bool applied = false;
            foreach (var layer in layers)
            {
                if (layer.Surface.source != surface.source)
                    continue;
                var mask = inputs.Resolve(layer.Surface.mask, layer.Surface.maskResource);
                if (mask == null && !string.IsNullOrEmpty(layer.Surface.maskResource) ||
                    mask != null && (!mask.isReadable || mask.width != albedo.width || mask.height != albedo.height))
                    continue;
                Color32[] coverage = null;
                if (mask != null && !masks.TryGetValue(mask, out coverage))
                    masks[mask] = coverage = mask.GetPixels32();
                int rgb = layer.Color.RGB;
                var pigment = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                float reference = Mathf.Clamp(layer.Surface.referenceBrightness, .03f, 1f);
                for (int i = 0; i < pixels.Length; i++)
                {
                    float weight = layer.Method.Coverage * (coverage != null ? Channel(coverage[i], layer.Surface.maskChannel) / 255f : 1f);
                    if (weight > 0f)
                        pixels[i] = Recolor(basis[i], pixels[i], pigment, reference, weight);
                }
                applied = true;
            }
            if (!applied)
                return null;
            var texture = new Texture2D(albedo.width, albedo.height, TextureFormat.RGBA32, true)
            {
                name = surface.source.name + " (item dye)",
                wrapMode = surface.source.wrapMode, filterMode = surface.source.filterMode,
                anisoLevel = surface.source.anisoLevel, hideFlags = HideFlags.DontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            var material = new Material(original) { name = original.name + " (item dye)", hideFlags = HideFlags.DontSave };
            // Shader Graph, URP, and lilToon retain their own lighting and
            // texture transforms. Replace only the bound albedo input.
            foreach (string property in original.GetTexturePropertyNames())
                if (original.GetTexture(property) == surface.source)
                    material.SetTexture(property, texture);
            return new Variant { Material = material, Texture = texture };
        }

        private static byte Channel(Color32 color, DyeMaskChannel channel) => channel switch
        {
            DyeMaskChannel.Green => color.g, DyeMaskChannel.Blue => color.b,
            DyeMaskChannel.Alpha => color.a, _ => color.r
        };

        internal static Color32 Recolor(Color32 source, Color32 current, Color32 pigment, float reference, float amount)
        {
            float luminance = (.2126f * source.r + .7152f * source.g + .0722f * source.b) / 255f;
            float shade = luminance / reference;
            return new Color32(RecolorChannel(current.r, pigment.r, shade, amount), RecolorChannel(current.g, pigment.g, shade, amount),
                RecolorChannel(current.b, pigment.b, shade, amount), source.a);
        }

        private static byte RecolorChannel(byte oldColor, byte newColor, float shade, float amount)
        {
            float value = shade <= 1f ? newColor * shade : Mathf.Lerp(newColor, 255f, Mathf.Clamp01((shade - 1f) * .5f));
            return (byte)Mathf.RoundToInt(Mathf.Lerp(oldColor, value, amount));
        }

        internal void Clear()
        {
            pending.Clear();
            foreach (var assignment in assigned)
                if (assignment.Renderer != null)
                {
                    var materials = assignment.Renderer.sharedMaterials;
                    if (assignment.Index < materials.Length && materials[assignment.Index] == assignment.Dye.Material)
                    {
                        materials[assignment.Index] = assignment.Original;
                        assignment.Renderer.sharedMaterials = materials;
                    }
                }
            foreach (var assignment in assigned)
                if (--assignment.Dye.Uses == 0)
                {
                    variants.Remove(assignment.Key);
                    DestroyOwned(assignment.Dye.Material);
                    DestroyOwned(assignment.Dye.Texture);
                }
            assigned.Clear();
        }

        private static void DestroyOwned(Object value)
        {
            if (value == null)
                return;
            if (Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }

        public void Dispose() => Clear();
    }
}
