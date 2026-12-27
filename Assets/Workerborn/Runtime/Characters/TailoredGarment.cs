using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Workerborn
{
    // The dropped item and worn outfit share a cut. Load the rest frame from
    // the original P09 rig even when changing clothes mid-stride.
    internal static class TailoredGarment
    {
        private const string Prefix = "Tailored_";
        private static readonly Dictionary<Mesh, Mesh> bound = new();
        private static readonly Dictionary<Mesh, Mesh> uncovered = new();
        private static readonly Dictionary<Mesh, Mesh> tucked = new();
        private static readonly Dictionary<Mesh, Mesh> tuckedNape = new();
        private static readonly Dictionary<Mesh, Mesh> untucked = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearCache()
        {
            void Release(Dictionary<Mesh, Mesh> cache)
            {
                foreach (var mesh in cache.Values)
                    if (mesh != null)
                    {
                        if (Application.isPlaying) Object.Destroy(mesh);
                        else Object.DestroyImmediate(mesh);
                    }
                cache.Clear();
            }
            Release(bound);
            Release(uncovered);
            Release(tucked);
            Release(tuckedNape);
            untucked.Clear();
        }

        internal static (bool Shirt, bool Boots, CharacterPartDefinition Hat) Dress(Transform root, Transform[] parts, CharacterLook look,
            IReadOnlyDictionary<EquipmentSlot, string> gear, VillageSettings settings)
        {
            // Appearance refreshes can start at either the wrapper or the rig.
            // Always parent the modules to the rig so both paths see the same parts.
            if (root.name == "Appearance" && root.Find("Rig") is { } rig) root = rig;
            bool shirt = false, boots = false;
            CharacterPartDefinition hat = null;
            Dictionary<string, Transform> bones = null;
            HashSet<string> worn = null;
            if (gear != null && settings != null)
                foreach (var item in gear)
                {
                    var cut = settings.FindItem(item.Value)?.EquipmentPart;
                    if (cut == null || !cut.Tailored) continue;
                    string name = NameFor(cut, item.Key, look.Male);
                    var piece = Find(parts, name);
                    if (piece == null)
                    {
                        bones ??= RigBones(parts);
                        piece = Bind(root, name, cut, look.Male, bones);
                    }
                    if (piece == null) continue;
                    (worn ??= new HashSet<string>()).Add(name);
                    if (item.Key == EquipmentSlot.Head) hat = cut;
                    boots |= item.Key == EquipmentSlot.Feet;
                    shirt |= item.Key == EquipmentSlot.Body;
                }

            if (shirt)
            {
                // Preserve the original neck and elbows. Rendering the whole
                // underwear chest through a second shirt clips during breathing.
                string chest = look.Male ? "Male_Body_Chest" : "Female_Body_Chest";
                string name = Prefix + chest;
                if (Find(parts, name) == null && Find(parts, chest) is { } body)
                    KeepExposedSkin(root, name, body.GetComponent<SkinnedMeshRenderer>());
                worn.Add(name);
            }
            foreach (var child in parts)
            {
                if (child == null || !child.name.StartsWith(Prefix, System.StringComparison.Ordinal)) continue;
                bool visible = worn != null && worn.Contains(child.name);
                if (child.gameObject.activeSelf != visible) child.gameObject.SetActive(visible);
            }
            return (shirt, boots, hat);
        }

        // Pull the crown inside the band in the undeformed P09 frame. Keep the
        // fringe and long hair, and restore the exact original mesh on removal.
        internal static void FitHair(SkinnedMeshRenderer skin, CharacterPartDefinition hat)
        {
            if (skin == null || skin.sharedMesh == null) return;
            var mesh = skin.sharedMesh;
            if (untucked.TryGetValue(mesh, out var original)) mesh = original;
            if (hat == null)
            {
                if (skin.sharedMesh != mesh) skin.sharedMesh = mesh;
                return;
            }
            if (P09AppearanceLibrary.Shared == null ||
                !P09AppearanceLibrary.Shared.TryMeshFrame(skin, true, out var frame)) return;
            var fitted = UnderHat(mesh, frame, hat.TuckNape);
            if (skin.sharedMesh != fitted) skin.sharedMesh = fitted;
        }

        internal static Mesh UnderHat(Mesh source, Matrix4x4 frame, bool tuckNape)
        {
            var cache = tuckNape ? tuckedNape : tucked;
            if (cache.TryGetValue(source, out var result) && result != null) return result;
            if (!source.isReadable) return source;
            var vertices = source.vertices;
            var inverse = frame.inverse;
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = frame.MultiplyPoint3x4(vertices[i]);
                if (tuckNape && p.z < -.125f)
                {
                    float weight = Mathf.InverseLerp(1.16f, 1.245f, p.y) * Mathf.InverseLerp(1.47f, 1.398f, p.y);
                    p.z = Mathf.Lerp(p.z, -.125f, weight);
                    vertices[i] = inverse.MultiplyPoint3x4(p);
                }
                if (p.y < 1.404f) continue;
                float t = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.404f, 1.471f, p.y));
                float radius = new Vector2(p.x, (p.z + .016f) / 1.09f).magnitude;
                float scale = Mathf.Lerp(1f, Mathf.Min(1f, .096f / Mathf.Max(radius, .0001f)), t);
                p.x *= scale;
                p.z = (p.z + .016f) * scale - .016f;
                p.y = Mathf.Min(p.y, 1.544f);
                vertices[i] = inverse.MultiplyPoint3x4(p);
            }
            result = Object.Instantiate(source);
            result.name = source.name;
            result.hideFlags = HideFlags.DontSave;
            result.vertices = vertices;
            result.RecalculateBounds();
            cache[source] = result;
            untucked[result] = source;
            return result;
        }

        internal static IEnumerable<Renderer> RenderersFor(Transform root, CharacterPartDefinition cut,
            EquipmentSlot slot, bool male)
        {
            string target = NameFor(cut, slot, male);
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>())
                if (skin.name == target && skin.enabled)
                    yield return skin;
        }

        private static string NameFor(CharacterPartDefinition cut, EquipmentSlot slot, bool male) =>
            Prefix + cut.Pattern(male).name + (slot == EquipmentSlot.Feet ? "_Leg" : "");

        private static Transform Find(Transform[] parts, string name)
        {
            foreach (var part in parts) if (part != null && part.name == name) return part;
            return null;
        }

        private static Dictionary<string, Transform> RigBones(Transform[] parts)
        {
            var bones = new Dictionary<string, Transform>();
            var hips = Find(parts, "Hips");
            if (hips != null)
                foreach (var bone in hips.GetComponentsInChildren<Transform>(true))
                    bones.TryAdd(bone.name, bone);
            foreach (var part in parts) if (part != null) bones.TryAdd(part.name, part);
            return bones;
        }

        private static SkinnedMeshRenderer Create(Transform root, string name, Transform pivot,
            Transform[] bones, Mesh mesh, Material[] materials)
        {
            var obj = new GameObject(name) { layer = root.gameObject.layer };
            obj.transform.SetParent(root, false);
            var renderer = obj.AddComponent<SkinnedMeshRenderer>();
            renderer.bones = bones;
            renderer.rootBone = pivot;
            renderer.sharedMaterials = materials;
            renderer.sharedMesh = mesh;
            renderer.localBounds = new Bounds(Vector3.zero, Vector3.one * 2.6f);
            return renderer;
        }

        private static Transform Bind(Transform root, string name, CharacterPartDefinition cut, bool male,
            Dictionary<string, Transform> skeleton)
        {
            var source = cut.Pattern(male);
            var bones = new Transform[cut.CutBones.Length];
            var library = P09AppearanceLibrary.Shared;
            if (library == null || !skeleton.TryGetValue("Hips", out var hips)) return null;
            for (int j = 0; j < bones.Length; j++)
                if (!skeleton.TryGetValue(cut.CutBones[j], out bones[j]))
                {
                    Debug.LogError($"{cut.name} needs {cut.CutBones[j]} on the P09 rig.", root);
                    return null;
                }
            if (!bound.TryGetValue(source, out var mesh) || mesh == null)
            {
                var poses = new Matrix4x4[bones.Length];
                for (int j = 0; j < bones.Length; j++)
                {
                    if (!library.TryRestBone(bones[j].name, out var bone)) return null;
                    poses[j] = bone.inverse;
                }
                var weights = new List<Vector4>();
                var indices = new List<Vector4>();
                source.GetUVs(1, weights);
                source.GetUVs(2, indices);
                if (weights.Count != source.vertexCount || indices.Count != source.vertexCount) return null;
                var skin = new BoneWeight[weights.Count];
                for (int i = 0; i < skin.Length; i++)
                {
                    var w = weights[i];
                    var b = indices[i];
                    skin[i] = new BoneWeight
                    {
                        weight0 = w.x, weight1 = w.y, weight2 = w.z, weight3 = w.w,
                        boneIndex0 = (int)b.x, boneIndex1 = (int)b.y, boneIndex2 = (int)b.z, boneIndex3 = (int)b.w
                    };
                }
                mesh = Object.Instantiate(source);
                mesh.hideFlags = HideFlags.DontSave;
                mesh.SetUVs(1, System.Array.Empty<Vector4>());
                mesh.SetUVs(2, System.Array.Empty<Vector4>());
                mesh.bindposes = poses;
                mesh.boneWeights = skin;
                mesh.RecalculateTangents();
                if (cut.SideVents) CloakVents.AddShapes(mesh);
                bound[source] = mesh;
            }
            var garment = Create(root, name, hips, bones, mesh, cut.Materials);
            if (cut.SideVents && skeleton.TryGetValue("Chest", out var chest) &&
                skeleton.TryGetValue("hand_L", out var left) && skeleton.TryGetValue("hand_R", out var right))
                garment.gameObject.AddComponent<CloakVents>().Bind(garment, chest, left, right);
            return garment.transform;
        }

        private static void KeepExposedSkin(Transform root, string name, SkinnedMeshRenderer body)
        {
            if (body == null || body.sharedMesh == null) return;
            var source = body.sharedMesh;
            if (!uncovered.TryGetValue(source, out var mesh) || mesh == null)
            {
                if (!P09AppearanceLibrary.Shared.TryMeshFrame(body, false, out var frame)) return;
                var vertices = source.vertices;
                bool Exposed(int index)
                {
                    var p = frame.MultiplyPoint3x4(vertices[index]);
                    return p.y > 1.283f || Mathf.Abs(p.x) > .250f;
                }
                mesh = Object.Instantiate(source);
                mesh.hideFlags = HideFlags.DontSave;
                mesh.ClearBlendShapes(); // A live body may already have the generated shape channels.
                for (int sub = 0; sub < source.subMeshCount; sub++)
                {
                    var old = source.GetTriangles(sub);
                    var kept = new List<int>();
                    for (int i = 0; i < old.Length; i += 3)
                    {
                        if (!Exposed(old[i]) && !Exposed(old[i+1]) && !Exposed(old[i+2])) continue;
                        kept.Add(old[i]);
                        kept.Add(old[i+1]);
                        kept.Add(old[i+2]);
                    }
                    mesh.SetTriangles(kept, sub, false);
                }
                uncovered[source] = mesh;
            }
            var driver = body.GetComponentInParent<CharacterDeformation>();
            Create(root, name, body.rootBone, body.bones, mesh, driver?.OriginalMaterialsOf(body) ?? body.sharedMaterials);
        }
    }
}
