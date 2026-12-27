#if !UNITY_SERVER
using UnityEngine;

namespace Workerborn
{
    [DefaultExecutionOrder(125)]
    internal sealed class P09StylizedHair : MonoBehaviour
    {
        private static readonly int MainColor = Shader.PropertyToID("_Color");
        private static readonly int AccentColor = Shader.PropertyToID("_Color3rd");
        private SkinnedMeshRenderer hair;
        private Mesh sourceMesh;
        private P09CurlGuides guides;
        internal Transform[] GuideRoots => guides?.Roots;
        private void LateUpdate() => guides?.FollowPose();
        private MaterialPropertyBlock colors;
        private readonly P09TintMaterials dyes = new P09TintMaterials();
        private Material nativeHair, surface;

        internal static bool Owns(SkinnedMeshRenderer renderer) =>
            renderer.transform.parent != null && renderer.transform.parent.TryGetComponent<P09StylizedHair>(out var style) &&
            style.hair == renderer;

        private static bool Hide(P09StylizedHair attached)
        {
            if (attached != null && attached.gameObject.activeSelf)
            {
                if (attached.hair != null)
                    attached.GetComponentInParent<P09ClothRig>()?.ReleaseHair(attached.hair);
                attached.gameObject.SetActive(false);
            }
            return false;
        }

        internal static bool Show(Transform root, CharacterLook look, bool visible, CharacterPartDefinition hat = null)
        {
            var attached = root.GetComponentInChildren<P09StylizedHair>(true);
            if (!visible || look.hair <= CharacterLook.NativeHairCount)
                return Hide(attached);

            var animator = root.GetComponentInChildren<Animator>(true);
            var library = P09StylizedHairLibrary.Shared;
            if (animator == null || !animator.isHuman || animator.avatar == null || !animator.avatar.isValid ||
                library == null || library.Material == null)
                return Hide(attached);
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            var chest = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
            if (head == null || chest == null || library.RiggedMesh(look.hair, look.Male, head, chest) is not { } mesh)
                return Hide(attached);

            if (hat != null) mesh = TailoredGarment.UnderHat(mesh, Matrix4x4.identity, hat.TuckNape);
            if (attached == null)
            {
                var node = new GameObject("Stylized hair", typeof(P09StylizedHair));
                node.transform.SetParent(animator.transform, false);
                node.layer = animator.gameObject.layer;
                attached = node.GetComponent<P09StylizedHair>();
            }
            if (attached.nativeHair == null)
                attached.nativeHair = FindNativeHair(root);
            if (attached.sourceMesh != mesh || attached.hair == null)
            {
                // Magica retains a reference to its renderer and replaces
                // sharedMesh while simulating. Retire the renderer along
                // with its team when changing style.
                if (attached.hair != null)
                {
                    attached.GetComponentInParent<P09ClothRig>()?.ReleaseHair(attached.hair);
                    attached.hair.gameObject.SetActive(false);
                    if (Application.isPlaying)
                        Destroy(attached.hair.gameObject);
                    else
                        DestroyImmediate(attached.hair.gameObject);
                }
                var node = new GameObject(mesh.name, typeof(SkinnedMeshRenderer)) { layer = animator.gameObject.layer };
                node.transform.SetParent(attached.transform, false);
                var skin = attached.hair = node.GetComponent<SkinnedMeshRenderer>();
                attached.sourceMesh = mesh;
                skin.sharedMesh = mesh;
                skin.sharedMaterial = library.Material;
                skin.rootBone = animator.transform;
                attached.guides = P09CurlGuides.Needed(mesh) ? new P09CurlGuides(skin, head, chest) : null;
                if (attached.guides == null)
                    skin.bones = new[] { head, chest };
                Bounds bounds = mesh.bounds;
                bounds.Expand(new Vector3(.38f, .18f, .38f));
                skin.localBounds = bounds;
            }
            attached.gameObject.SetActive(true);
            attached.ApplyColor(look);
            return true;
        }

        private static Material FindNativeHair(Transform root)
        {
            var deformation = root.GetComponentInParent<CharacterDeformation>();
            foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!P09ClothRig.IsHair(renderer.name) || renderer.name == "Hair_10")
                    continue;
                var materials = deformation != null ? deformation.OriginalMaterialsOf(renderer) : renderer.sharedMaterials;
                foreach (var material in materials)
                    if (material != null && material.name.StartsWith("P09_Hair", System.StringComparison.Ordinal))
                        return material;
            }
            return null;
        }

        internal void ApplyColor(CharacterLook look)
        {
            if (hair == null)
                return;
            if (nativeHair != null)
            {
                // Use the P09 palette, tint masks, reflection and shadow setup
                // together. Keep opaque depth and shadow passes on the solid locks.
                var selected = P09AppearanceLibrary.Shared.ColorMaterial(nativeHair, "Hair_01", look);
                var dyed = dyes.Resolve(nativeHair, selected, "Hair_01", look);
                if (surface == null)
                    surface = new Material(dyed) { hideFlags = HideFlags.DontSave };
                else
                {
                    if (surface.shader != dyed.shader)
                        surface.shader = dyed.shader;
                    surface.CopyPropertiesFromMaterial(dyed);
                }
                if (surface.HasProperty("_Cull")) surface.SetFloat("_Cull", 0f);
                if (surface.HasProperty("_FlipNormal")) surface.SetFloat("_FlipNormal", 1f);
                if (surface.HasProperty("_OutlineWidth")) surface.SetFloat("_OutlineWidth", 0f);
                // The many narrow ridges cross the toon shadow boundary in a
                // few pixels. Soften that transition on the instance only.
                if (surface.HasProperty("_ShadowBlur"))
                    surface.SetFloat("_ShadowBlur", Mathf.Max(.16f, surface.GetFloat("_ShadowBlur")));
                hair.sharedMaterial = surface;
                return;
            }
            // Stripped rigs without the native hair set retain the fallback.
            colors ??= new MaterialPropertyBlock();
            Color main = P09TintMaterials.TintColor(P09TintMaterials.HairTint(look, accent: false));
            Color accent = P09TintMaterials.TintColor(P09TintMaterials.HairTint(look, accent: true));
            colors.SetColor(MainColor, main);
            colors.SetColor(AccentColor, accent);
            hair.SetPropertyBlock(colors);
        }

        private void OnDestroy()
        {
            dyes.Dispose();
            if (surface == null)
                return;
            if (Application.isPlaying) Destroy(surface);
            else DestroyImmediate(surface);
        }
    }
}
#endif
