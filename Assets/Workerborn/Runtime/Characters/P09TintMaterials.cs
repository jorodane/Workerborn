using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Workerborn
{
    // One live material per base surface on this actor, irrespective of how
    // often the color wheel changes. The supplied lilToon material and shader
    // assets remain untouched; the shader's existing UV color layers provide
    // independent hair/eye/skin/eyebrow tints without rebaking textures.
    internal sealed class P09TintMaterials : IDisposable
    {
        internal Texture2D FaceDetail { get; set; }
        internal Color Complexion { get; set; } = Color.white;
        private enum Surface { Hair, Hair10, Eye, SkinFemale, SkinMale, FaceFemale, FaceMale }
        private static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        private readonly Dictionary<(Material Base, Surface Surface), Material> instances =
            new Dictionary<(Material, Surface), Material>();

        private static readonly int[] LegacyHairColors = { 0x45252F, 0x553B31, 0x5373A4, 0xCBB574, 0x598D66,
            0xD8D7C5, 0xC46F3B, 0xC887A7, 0x775D9F, 0x9A3942 };

        internal static int HairTint(CharacterLook look, bool accent)
        {
            int tint = accent ? look.EffectiveHairAccentTint : look.hairTint;
            return tint != 0 ? tint : LegacyHairColors[Mathf.Clamp(look.hairColor, 0, CharacterLook.HairColorCount)] + 1;
        }

        internal static Color TintColor(int packed)
        {
            var (r, g, b) = CharacterLook.UnpackTint(packed);
            return new Color32((byte)r, (byte)g, (byte)b, 255);
        }

        internal static int Pack(Color color)
        {
            Color32 rgb = color;
            return CharacterLook.PackTint(rgb.r, rgb.g, rgb.b);
        }

        private static Texture2D Layer(string name)
        {
            if (!textures.TryGetValue(name, out var texture) || texture == null)
            {
                texture = Resources.Load<Texture2D>("P09Tints/" + name);
                textures[name] = texture;
            }
            return texture;
        }

        internal Material Resolve(Material original, Material selected, string renderer, CharacterLook look)
        {
            if (original == null || selected == null)
                return selected;
            string name = original.name;
            Surface surface;
            string primary, brow = null;
            int tint;
            if (name.StartsWith("P09_Eye", StringComparison.Ordinal))
            {
                surface = Surface.Eye; primary = "Eye"; tint = look.eyeTint;
            }
            else if (renderer.StartsWith("Hair_", StringComparison.Ordinal) && name.StartsWith("P09_Hair", StringComparison.Ordinal))
            {
                bool special = renderer == "Hair_10";
                surface = special ? Surface.Hair10 : Surface.Hair; primary = special ? "Hair10" : "Hair"; tint = look.hairTint;
            }
            else if (name.StartsWith("P09_Female_Skin", StringComparison.Ordinal) || name.StartsWith("P09_Male_Skin", StringComparison.Ordinal))
            {
                bool male = name.StartsWith("P09_Male", StringComparison.Ordinal);
                bool face = renderer.StartsWith("Female_Face_", StringComparison.Ordinal) ||
                    renderer.StartsWith("Male_Face_", StringComparison.Ordinal);
                surface = male ? face ? Surface.FaceMale : Surface.SkinMale : face ? Surface.FaceFemale : Surface.SkinFemale;
                primary = male ? "SkinMale" : "SkinFemale";
                tint = look.skinTint;
                // The eyebrow UV islands are separate from the lash, pupil,
                // skin and mouth islands. Only the actual face uses this layer.
                if (face)
                    brow = male ? "BrowMale" : "BrowFemale";
            }
            else
                return selected;

            bool useBrow = brow != null && look.browTint != 0;
            bool hair = surface is Surface.Hair or Surface.Hair10;
            int accent = hair ? look.EffectiveHairAccentTint : 0;
            bool skin = surface is Surface.FaceMale or Surface.FaceFemale or Surface.SkinMale or Surface.SkinFemale;
            bool marked = brow != null && FaceDetail != null && tint == 0;
            if (tint == 0 && accent == 0 && !useBrow && !marked && !(skin && Complexion != Color.white) ||
                !selected.HasProperty("_UseMain2ndTex"))
                return selected;
            var key = (selected, surface);
            if (!instances.TryGetValue(key, out var material) || material == null)
            {
                material = new Material(selected) { name = selected.name + " (Workerborn colors)", hideFlags = HideFlags.DontSave };
                instances[key] = material;
            }
            // The authored residents use a base skin palette. Their second UV
            // layer holds pigment or a healed scar, leaving brows on layer three.
            if (skin && selected.HasProperty("_Color"))
                material.SetColor("_Color", selected.GetColor("_Color") * Complexion);
            if (marked)
            {
                SetLayer(material, 2, FaceDetail, CharacterLook.PackTint(255, 255, 255));
                // Only the 1/4 x 1/4 section occupied by the face is stored.
                material.SetTextureScale("_Main2ndTex", Vector2.one * 4f);
                material.SetTextureOffset("_Main2ndTex", new Vector2(-.4f, -2.6f));
            }
            else SetLayer(material, 2, tint == 0 ? null : Layer(primary), tint);
            if (hair)
            {
                SetLayer(material, 3, Layer(primary + "Gradient"), accent);
                ApplyHairLighting(material, selected, primary, accent);
            }
            else
                SetLayer(material, 3, useBrow ? Layer(brow) : null, look.browTint);
            return material;
        }

        private static void ApplyHairLighting(Material material, Material original, string primary, int accent)
        {
            // P09 also samples its old colored diffuse in the specular
            // channel (and in the Hair_10 rim channel). Changing the albedo
            // alone leaves the original red/blue band visible in reflections.
            // Keep the authored lighting/masks, but replace their color inputs
            // on the actor's private copy. The metal MatCap stays as authored.
            Color color = TintColor(accent);
            // Even pitch-black pigment reflects a little light. Keep that
            // minimum achromatic rather than resurrecting the vendor hue.
            float neutralLight = Mathf.Max(0f, .16f - color.maxColorComponent);
            Color light = new Color(color.r + neutralLight, color.g + neutralLight, color.b + neutralLight, 1f);
            bool special = primary == "Hair10";
            SetLightingTexture(material, "_ReflectionColorTex", Layer(special ? "Hair10Reflection" : primary));
            if (special)
                SetLightingTexture(material, "_RimColorTex", Layer(primary));
            SetLightingColor(material, original, "_ReflectionColor", light);
            SetLightingColor(material, original, "_RimColor", light);
            SetLightingColor(material, original, "_RimIndirColor", light);
            // Neutralize the old palette's multiplicative shadow colors; a
            // gray or black hairstyle should have no residual colored shade.
            SetLightingColor(material, original, "_ShadowColor", Color.white);
            SetLightingColor(material, original, "_Shadow2ndColor", Color.white);
            SetLightingColor(material, original, "_Shadow3rdColor", Color.white);
            SetLightingColor(material, original, "_RimShadeColor", Color.white);
            SetLightingColor(material, original, "_ShadowBorderColor", Color.white);
        }

        private static void SetLightingTexture(Material material, string property, Texture2D texture)
        {
            if (material.HasProperty(property) && texture != null)
                material.SetTexture(property, texture);
        }

        private static void SetLightingColor(Material material, Material original, string property, Color tint)
        {
            if (!material.HasProperty(property))
                return;
            var authored = original.GetColor(property);
            float strength = authored.grayscale;
            material.SetColor(property, new Color(tint.r * strength, tint.g * strength, tint.b * strength, authored.a));
        }

        private static void SetLayer(Material material, int index, Texture2D layer, int packed)
        {
            string suffix = index == 2 ? "2nd" : "3rd";
            bool enabled = layer != null && packed != 0;
            material.SetFloat("_UseMain" + suffix + "Tex", enabled ? 1f : 0f);
            if (!enabled)
                return;
            string texture = "_Main" + suffix + "Tex";
            material.SetTexture(texture, layer);
            material.SetTextureScale(texture, Vector2.one);
            material.SetTextureOffset(texture, Vector2.zero);
            material.SetTexture("_Main" + suffix + "BlendMask", Texture2D.whiteTexture);
            material.SetColor("_Color" + suffix, TintColor(packed));
            material.SetFloat(texture + "BlendMode", 0f);
            material.SetFloat(texture + "_UVMode", 0f);
            material.SetFloat("_Main" + suffix + "EnableLighting", 1f);
        }

        public void Dispose()
        {
            foreach (var material in instances.Values)
                if (material != null)
                {
                    if (Application.isPlaying) Object.Destroy(material);
                    else Object.DestroyImmediate(material);
                }
            instances.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => textures.Clear();
    }
}
