using System;
using UnityEngine;

namespace Workerborn
{
    public enum DyeMaskChannel { Red, Green, Blue, Alpha }

    [Serializable]
    public sealed class DyeSurface
    {
        [Tooltip("Albedo texture used by the original material (also matches remapped toon materials).")]
        public Texture2D source;
        [Tooltip("Optional exact material match. For an untextured solid-color part, set this and Color Property instead of Source.")]
        public Material material;
        [Tooltip("Shader color property for a solid-color material, e.g. _BaseColor or _Color.")]
        public string colorProperty;
        [Tooltip("Readable uncompressed albedo at the same UV layout. Can be the source if it is readable.")]
        public Texture2D readableAlbedo;
        [Tooltip("Optional Resources path for a large readable albedo, loaded only during dye composition.")]
        public string readableAlbedoResource;
        [Tooltip("Optional exact renderer name for meshes sharing an atlas. Empty matches within this equipment part.")]
        public string renderer;
        [Tooltip("Readable UV mask: white in the selected channel is dyed, black is untouched. Empty dyes the whole surface.")]
        public Texture2D mask;
        [Tooltip("Optional Resources path for a readable mask, loaded only during dye composition.")]
        public string maskResource;
        public DyeMaskChannel maskChannel;
        [Range(.03f, 1f), Tooltip("The source region's reference brightness, to retain texture detail and shading when recolored.")]
        public float referenceBrightness = .5f;
    }

    [Serializable]
    public sealed class ItemDyeRegion
    {
        public DyeRegion region;
        public DyeSurface[] surfaces;
    }
}
