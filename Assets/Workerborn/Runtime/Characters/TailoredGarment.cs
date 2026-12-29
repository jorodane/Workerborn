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
        private const string UnderMantle = "WB.UnderMantle";
        private static readonly Dictionary<Mesh, Mesh> bound = new();
        private static readonly Dictionary<Mesh, Mesh> uncovered = new();
        private static readonly Dictionary<Mesh, Mesh> tucked = new();
        private static readonly Dictionary<Mesh, Mesh> tuckedNape = new();
        private static readonly Dictionary<Mesh, Mesh> tuckedFringe = new();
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
            Release(tuckedFringe);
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
            SkinnedMeshRenderer top = null;
            bool mantle = false;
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
                    if (item.Key == EquipmentSlot.Body) top = piece.GetComponent<SkinnedMeshRenderer>();
                    if (item.Key == EquipmentSlot.Outerwear) mantle = cut.ArmDrop > 0;
                    boots |= item.Key == EquipmentSlot.Feet;
                    shirt |= item.Key == EquipmentSlot.Body;
                }

            if (shirt)
            {
                if (top != null && top.sharedMesh != null)
                {
                    int index = top.sharedMesh.GetBlendShapeIndex(UnderMantle);
                    if (index >= 0) top.SetBlendShapeWeight(index, mantle ? 100f : 0f);
                }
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

        // A soft shoulder seam compresses under the weight of the mantle.
        // Work in the shirt's T-pose, before the sleeve follows the arm.
        private static void AddShoulderFold(Mesh mesh, bool male)
        {
            static float Ease(float a, float b, float v) =>
                Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, v));
            var points = mesh.vertices;
            var delta = new Vector3[points.Length];
            // The straight men's sleeve needs less give than the higher
            // gathered shoulder on the women's pattern.
            float depth = male ? .5f : 1f;
            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i];
                float x = Mathf.Abs(p.x);
                if (p.y <= 1.244f || x <= .035f || x >= .22f) continue;
                float fold = Ease(.035f, .094f, x) * Ease(.22f, .139f, x) * Ease(1.244f, 1.29f, p.y);
                delta[i] = new Vector3(-Mathf.Sign(p.x) * .006f, -.012f, -.13f * (p.z + .022f)) * (fold * depth);
            }
            mesh.AddBlendShapeFrame(UnderMantle, 100, delta, null, null);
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
            var fitted = UnderHat(mesh, frame, hat);
            if (skin.sharedMesh != fitted) skin.sharedMesh = fitted;
        }

        internal static Mesh UnderHat(Mesh source, Matrix4x4 frame, CharacterPartDefinition hat)
        {
            bool brow = !hat.Tailored;
            var cache = brow ? tuckedFringe : hat.TuckNape ? tuckedNape : tucked;
            if (cache.TryGetValue(source, out var result) && result != null) return result;
            if (!source.isReadable) return source;
            var vertices = source.vertices;
            var inverse = frame.inverse;
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = frame.MultiplyPoint3x4(vertices[i]);
                if (brow)
                {
                    // The open leather guard ends at the temples. Ease only the fringe
                    // inside its curved inner edge, preserving the crown and ponytail.
                    if (p.z <= 0 || p.y < 1.382f || p.y > 1.524f) continue;
                    float pressure = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.382f, 1.416f, p.y))
                        * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.524f, 1.482f, p.y))
                        * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .044f, p.z));
                    float depth = Mathf.Sqrt(Mathf.Max(0, .104f * .104f - p.x * p.x)) - .009f;
                    p.z = Mathf.Lerp(p.z, Mathf.Min(p.z, Mathf.Max(.021f, depth)), pressure);
                    vertices[i] = inverse.MultiplyPoint3x4(p);
                    continue;
                }
                if (hat.TuckNape && p.z < -.125f)
                {
                    float weight = Mathf.InverseLerp(1.16f, 1.245f, p.y) * Mathf.InverseLerp(1.47f, 1.398f, p.y);
                    p.z = Mathf.Lerp(p.z, -.125f, weight);
                    vertices[i] = inverse.MultiplyPoint3x4(p);
                }
                if (p.y < 1.404f) continue;
                // The short hats sit lower at the nape. Gather the ponytail
                // there before it crosses the band, leaving the fringe loose.
                float band = hat.TuckNape ? 1.471f : 1.437f + .025f * Mathf.Clamp01((p.z + .016f) / .1f);
                float t = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.404f, band, p.y));
                float radius = new Vector2(p.x, (p.z + .016f) / 1.09f).magnitude;
                float limit = hat.TuckNape ? .096f : .091f;
                float scale = Mathf.Lerp(1f, Mathf.Min(1f, limit / Mathf.Max(radius, .0001f)), t);
                p.x *= scale;
                p.z = (p.z + .016f) * scale - .016f;
                float turn = hat.TuckNape ? 0f : Mathf.Pow(Mathf.Clamp01(radius / limit), 6);
                p.y = Mathf.Min(p.y, 1.544f - .041f * turn);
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
            var panels = cut.PanelEnds(male);
            bool cloak = cut.Slot == CharacterPartSlot.Outerwear;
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
                    // Bind a draped mantle in the pose it was cut in. Keep
                    // each shoulder pivot fixed, even if equipped mid-stride.
                    string boneName = bones[j].name;
                    if (cut.ArmDrop > 0 && (boneName is "Arm_L" or "Arm_R" or "forearm_L" or "forearm_R"))
                    {
                        // Both links of a poncho sleeve are cut with the arm
                        // down. Rotate the elbow around the shoulder as well.
                        bool isLeftArm = boneName is "Arm_L" or "forearm_L";
                        if (!library.TryRestBone(isLeftArm ? "Arm_L" : "Arm_R", out var shoulder)) return null;
                        Vector3 pivot = shoulder.GetColumn(3);
                        float angle = isLeftArm ? cut.ArmDrop : -cut.ArmDrop;
                        var turn = Matrix4x4.Rotate(Quaternion.AngleAxis(angle, Vector3.forward));
                        bone = Matrix4x4.Translate(pivot) * turn * Matrix4x4.Translate(-pivot) * bone;
                    }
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
                if (cut.Slot == CharacterPartSlot.Top) AddShoulderFold(mesh, male);
                if (cloak) CloakDrape.AddShapes(mesh, panels);
                bound[source] = mesh;
            }
            var garment = Create(root, name, hips, bones, mesh, cut.Materials);
            if (cloak && skeleton.TryGetValue("Chest", out var chest) &&
                skeleton.TryGetValue("hand_L", out var left) && skeleton.TryGetValue("hand_R", out var right) &&
                skeleton.TryGetValue("forearm_L", out var elbowL) && skeleton.TryGetValue("forearm_R", out var elbowR))
            {
                skeleton.TryGetValue("Lower_Leg_L", out var kneeL);
                skeleton.TryGetValue("Lower_Leg_R", out var kneeR);
                garment.gameObject.AddComponent<CloakDrape>().Bind(garment, chest, left, right,
                    elbowL, elbowR, kneeL, kneeR, panels.y > 0);
            }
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
