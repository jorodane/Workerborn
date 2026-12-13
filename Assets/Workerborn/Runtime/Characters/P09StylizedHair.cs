#if !UNITY_SERVER
using UnityEngine;

namespace Workerborn
{
    internal sealed class P09StylizedHair : MonoBehaviour
    {
        private static readonly int MainColor = Shader.PropertyToID("_Color");
        private static readonly int AccentColor = Shader.PropertyToID("_Color3rd");
        private SkinnedMeshRenderer hair;
        private Mesh sourceMesh;
        private MaterialPropertyBlock colors;

        internal static bool Owns(SkinnedMeshRenderer renderer) =>
            renderer.transform.parent != null && renderer.transform.parent.TryGetComponent<P09StylizedHair>(out var style) &&
            style.hair == renderer;

        internal static bool Show(Transform root, CharacterLook look, bool visible)
        {
            var attached = root.GetComponentInChildren<P09StylizedHair>(true);
            if (!visible || look.hair <= CharacterLook.NativeHairCount)
            {
                if (attached != null)
                    attached.gameObject.SetActive(false);
                return false;
            }

            var animator = root.GetComponentInChildren<Animator>(true);
            var library = P09StylizedHairLibrary.Shared;
            if (animator == null || !animator.isHuman || animator.avatar == null || !animator.avatar.isValid ||
                library == null || library.Material == null)
            {
                if (attached != null)
                    attached.gameObject.SetActive(false);
                return false;
            }
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            var chest = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
            if (head == null || chest == null || library.RiggedMesh(look.hair, head, chest) is not { } mesh)
            {
                if (attached != null)
                    attached.gameObject.SetActive(false);
                return false;
            }

            if (attached == null)
            {
                var node = new GameObject("Stylized hair", typeof(P09StylizedHair));
                node.transform.SetParent(animator.transform, false);
                node.layer = animator.gameObject.layer;
                attached = node.GetComponent<P09StylizedHair>();
            }
            if (attached.sourceMesh != mesh || attached.hair == null)
            {
                // Magica retains a reference to its renderer and replaces
                // sharedMesh while simulating. Retire the renderer along
                // with its team when changing style.
                if (attached.hair != null)
                {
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
                skin.bones = new[] { head, chest };
                Bounds bounds = mesh.bounds;
                bounds.Expand(.18f);
                skin.localBounds = bounds;
            }
            attached.gameObject.SetActive(true);
            attached.ApplyColor(look);
            return true;
        }

        internal void ApplyColor(CharacterLook look)
        {
            if (hair == null)
                return;
            colors ??= new MaterialPropertyBlock();
            Color main = P09TintMaterials.TintColor(P09TintMaterials.HairTint(look, accent: false));
            Color accent = P09TintMaterials.TintColor(P09TintMaterials.HairTint(look, accent: true));
            colors.SetColor(MainColor, main);
            colors.SetColor(AccentColor, accent);
            hair.SetPropertyBlock(colors);
        }
    }
}
#endif
