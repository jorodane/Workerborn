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
        private enum Surface { Hair, Hair10, Eye, SkinFemale, SkinMale, FaceFemale, FaceMale }
        private static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        private readonly Dictionary<(Material Base, Surface Surface), Material> instances =
            new Dictionary<(Material, Surface), Material>();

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
            if (tint == 0 && !useBrow || !selected.HasProperty("_UseMain2ndTex"))
                return selected;
            var key = (selected, surface);
            if (!instances.TryGetValue(key, out var material) || material == null)
            {
                material = new Material(selected) { name = selected.name + " (Workerborn colors)", hideFlags = HideFlags.DontSave };
                instances[key] = material;
            }
            SetLayer(material, 2, tint == 0 ? null : Layer(primary), tint);
            SetLayer(material, 3, useBrow ? Layer(brow) : null, look.browTint);
            return material;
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
