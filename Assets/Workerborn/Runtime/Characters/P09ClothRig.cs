using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
#if !UNITY_SERVER
using MagicaCloth2;
#endif

namespace Workerborn
{
    // P09's optional vendor setup archive is not part of the repository.
    // Build a small Magica Cloth 2 setup against the imported hair strands
    // and the dedicated loose garment meshes. Nothing is baked into the
    // vendor FBX/prefab, and no gameplay collider or Rigidbody is created.
    [DefaultExecutionOrder(150)]
    [DisallowMultipleComponent]
    public sealed class P09ClothRig : MonoBehaviour
    {
        internal static bool IsLooseGarment(string name) =>
            name.Contains("_Armor_", StringComparison.Ordinal) &&
            (name.EndsWith("_Chest_Cloak", StringComparison.Ordinal) ||
             name.EndsWith("_Chest_Cloth", StringComparison.Ordinal));

        internal static P09ClothRig Refresh(CharacterDeformation owner, P09ClothRig rig, bool wardrobe, bool shape)
        {
#if !UNITY_SERVER
            if (Application.isPlaying && owner != null)
            {
                if (rig == null)
                {
                    rig = owner.GetComponent<P09ClothRig>() ?? owner.gameObject.AddComponent<P09ClothRig>();
                    rig.owner = owner;
                    rig.dirty = true;
                }
                rig.dirty |= wardrobe;
                rig.reset |= shape;
            }
#endif
            return rig;
        }

#if !UNITY_SERVER
        private CharacterDeformation owner;
        private readonly Dictionary<SkinnedMeshRenderer, MagicaCloth> active = new Dictionary<SkinnedMeshRenderer, MagicaCloth>();
        private readonly List<ColliderComponent> colliders = new List<ColliderComponent>();
        private readonly List<ColliderComponent> forearms = new List<ColliderComponent>();
        private readonly List<ColliderComponent> skullColliders = new List<ColliderComponent>();
        private MagicaSphereCollider[] drapeColliders;
        private bool dirty = true, reset, inspectedAuthored, useAuthored;

        internal static bool IsHair(string name) =>
            name.Length == 7 && name.StartsWith("Hair_", StringComparison.Ordinal) &&
            int.TryParse(name.Substring(5), out int index) && index >= 1 && index <= CharacterLook.NativeHairCount;

        private static bool StrandGroup(string name) =>
            name.StartsWith("Hair_", StringComparison.OrdinalIgnoreCase) && name.EndsWith("_Root", StringComparison.OrdinalIgnoreCase);

        // P09's manual recommends parenting the entire hair group to the
        // humanoid head instead of driving its root with ParentConstraint
        // if the secondary motion becomes unstable. A direct hierarchy
        // follows the final animated/deformed pose in the same frame.
        internal static void StabilizeHairRoots(Transform visual, Transform head)
        {
            if (visual == null || head == null || visual.GetComponentsInChildren<MagicaCloth>(true).Length > 0)
                return;
            foreach (var constraint in visual.GetComponentsInChildren<ParentConstraint>(true))
            {
                var root = constraint.transform;
                if (root.name != "Constraint_Head" || root.IsChildOf(head) ||
                    constraint.sourceCount != 1 || constraint.GetSource(0).sourceTransform != head)
                    continue;
                bool hair = false;
                foreach (Transform child in root)
                    hair |= StrandGroup(child.name);
                if (!hair)
                    continue;
                Vector3 offset = constraint.GetTranslationOffset(0);
                Quaternion rotation = Quaternion.Euler(constraint.GetRotationOffset(0));
                constraint.constraintActive = false;
                constraint.enabled = false;
                root.SetParent(head, true);
                // Keep the authored constraint offset in head space.
                root.localPosition = offset;
                root.localRotation = rotation;
            }
        }

        // Each of the 13 imported styles has independent front/side/back
        // strand groups under Constraint_Head. Pin the first actual joint
        // of every strand, not the head or an entire humanoid skeleton.
        internal static Transform[] StrandRoots(SkinnedMeshRenderer renderer)
        {
            var roots = new HashSet<Transform>();
            foreach (var bone in renderer.bones)
                for (var joint = bone; joint != null && joint.parent != null; joint = joint.parent)
                    if (StrandGroup(joint.parent.name))
                    {
                        if (joint.childCount > 0)
                            roots.Add(joint);
                        break;
                    }
            var result = new Transform[roots.Count];
            roots.CopyTo(result);
            return result;
        }

        // Pin the collar/shoulder region in the same neutral anatomical
        // frame used by the morphology system. The long cape 012 begins
        // below the other collars. Use real imported vertex indices, so
        // UV seams and differently sized mesh variants need no paint-map
        // guesses. Any skin faces in a garment are always pinned.
        internal static VertexAttribute[] GarmentSelection(SkinnedMeshRenderer renderer, P09AppearanceLibrary library)
        {
            var mesh = renderer.sharedMesh;
            if (mesh == null || !mesh.isReadable || library == null || !library.TryMeshFrame(renderer, false, out var frame))
                return null;
            string name = renderer.name;
            float pinHeight = name.Contains("_012_", StringComparison.Ordinal) ? 1.19f :
                name.Contains("_009_", StringComparison.Ordinal) ? 1.24f :
                name.Contains("_010_", StringComparison.Ordinal) ? 1.26f : 1.25f;
            var vertices = mesh.vertices;
            var selection = new VertexAttribute[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
                selection[i] = frame.MultiplyPoint3x4(vertices[i]).y >= pinHeight
                    ? VertexAttribute.Fixed : VertexAttribute.Move;
            var materials = renderer.sharedMaterials;
            for (int sub = 0; sub < mesh.subMeshCount && sub < materials.Length; sub++)
                if (materials[sub] != null && (materials[sub].name.StartsWith("P09_Female_Skin", StringComparison.Ordinal) ||
                    materials[sub].name.StartsWith("P09_Male_Skin", StringComparison.Ordinal)))
                    foreach (int vertex in mesh.GetIndices(sub))
                        selection[vertex] = VertexAttribute.Fixed;
            bool fixedVertex = false, movingVertex = false;
            foreach (var attribute in selection)
            {
                fixedVertex |= attribute.Equals(VertexAttribute.Fixed);
                movingVertex |= attribute.Equals(VertexAttribute.Move);
            }
            return fixedVertex && movingVertex ? selection : null;
        }

        private void LateUpdate()
        {
            if (owner == null || !MagicaManager.IsPlaying())
                return;
            if (!inspectedAuthored)
            {
                inspectedAuthored = true;
                // If the optional official P09 setup is imported later,
                // leave its authored cloths in charge rather than run two
                // solvers on the same strand or renderer.
                useAuthored = GetComponentsInChildren<MagicaCloth>(true).Length > 0;
            }
            if (drapeColliders != null && (dirty || reset))
                UpdateDrapeColliders();
            if (dirty)
            {
                dirty = false;
                Reconcile();
            }
            if (reset)
            {
                reset = false;
                foreach (var cloth in active.Values)
                    if (cloth != null)
                        cloth.ResetCloth();
            }
        }

        private void Reconcile()
        {
            var wanted = new HashSet<SkinnedMeshRenderer>();
            foreach (var renderer in GetComponentsInChildren<SkinnedMeshRenderer>())
                if (renderer.enabled && (P09StylizedHair.Owns(renderer) ||
                    !useAuthored && (IsHair(renderer.name) || IsLooseGarment(renderer.name))))
                    wanted.Add(renderer);

            var removed = new List<SkinnedMeshRenderer>();
            foreach (var entry in active)
                if (!wanted.Contains(entry.Key))
                {
                    Retire(entry.Value);
                    removed.Add(entry.Key);
                }
            foreach (var renderer in removed)
                active.Remove(renderer);

            if (wanted.Count == 0)
                return;
            if (colliders.Count == 0)
                CreateBodyColliders();
            foreach (var renderer in wanted)
            {
                if (active.ContainsKey(renderer))
                    continue;
                var cloth = Build(renderer);
                if (cloth != null)
                    active.Add(renderer, cloth);
            }
        }

        internal static VertexAttribute[] StylizedHairSelection(Mesh mesh)
        {
            if (mesh == null || !mesh.isReadable)
                return null;
            var vertices = mesh.vertices;
            var gradient = mesh.uv2;
            var groups = new int[vertices.Length];
            // Split loop UVs share one physical lock. Its anchor must be
            // identical on both sides of a seam.
            var welded = new Dictionary<Vector3, int>(vertices.Length);
            var tops = new float[vertices.Length];
            for (int i = 0; i < groups.Length; i++)
            {
                if (!welded.TryGetValue(vertices[i], out int root))
                    welded.Add(vertices[i], root = i);
                groups[i] = root;
                tops[i] = float.NegativeInfinity;
            }
            var triangles = mesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int root = RootOf(triangles[i]);
                groups[RootOf(triangles[i + 1])] = root;
                groups[RootOf(triangles[i + 2])] = root;
            }
            for (int i = 0; i < vertices.Length; i++)
            {
                int group = RootOf(i);
                tops[group] = Mathf.Max(tops[group], vertices[i].y);
            }

            bool moving = false;
            var selection = new VertexAttribute[vertices.Length];
            for (int i = 0; i < selection.Length; i++)
            {
                // Pin the fitted cap and the attachment of every separate
                // braid, wisp or bun. Short crown details remain fully fixed.
                bool underlayer = gradient.Length == vertices.Length && gradient[i].x == 0f;
                Vector3 offset = vertices[i] - new Vector3(0f, 1.459f, -.012f);
                bool onSkull = offset.y > -.096f && offset.sqrMagnitude < .113f * .113f;
                bool movable = !underlayer && !onSkull && vertices[i].y < Mathf.Min(1.46f, tops[RootOf(i)] - .027f);
                selection[i] = movable ? VertexAttribute.Move : VertexAttribute.Fixed;
                moving |= movable;
            }
            return moving ? selection : null;

            int RootOf(int index)
            {
                while (groups[index] != index)
                {
                    groups[index] = groups[groups[index]];
                    index = groups[index];
                }
                return index;
            }
        }

        internal static float DrapeLength(Mesh mesh) =>
            Mathf.InverseLerp(1.36f, 1.02f, mesh.bounds.min.y);

        private MagicaCloth Build(SkinnedMeshRenderer renderer)
        {
            bool styledHair = P09StylizedHair.Owns(renderer);
            var guides = styledHair ? renderer.transform.parent.GetComponent<P09StylizedHair>().GuideRoots : null;
            bool boneHair = guides != null || IsHair(renderer.name);
            bool hair = boneHair || styledHair;
            var roots = boneHair ? guides ?? StrandRoots(renderer) : null;
            var selection = boneHair ? null : styledHair ? StylizedHairSelection(renderer.sharedMesh) :
                GarmentSelection(renderer, P09AppearanceLibrary.Shared);
            if (boneHair ? roots.Length == 0 : selection == null)
                return null;

            // Construct in the same normalized character space as the
            // skeleton, after the current animator/proportion pose. Only
            // visible equipped pieces allocate a simulation.
            var node = new GameObject("Cloth - " + renderer.name) { layer = gameObject.layer };
            node.transform.SetParent(transform, false);
            node.SetActive(false);
            var cloth = node.AddComponent<MagicaCloth>();
            var data = cloth.SerializeData;
            data.clothType = boneHair ? ClothProcess.ClothType.BoneCloth : ClothProcess.ClothType.MeshCloth;
            if (boneHair)
            {
                data.rootBones.AddRange(roots);
                data.connectionMode = RenderSetupData.BoneConnectionMode.Line;
                data.rootRotation = 0f;
            }
            else
            {
                data.sourceRenderers.Add(renderer);
                cloth.GetSerializeData2().vertexAttributeList.Add(selection);
                data.reductionSetting.simpleDistance = styledHair ? .006f : .012f;
                data.reductionSetting.shapeDistance = styledHair ? .010f : .018f;
                if (!styledHair)
                    cloth.OnRendererMeshChange += (_, changed, _) =>
                    {
                        if (owner != null && changed != null)
                            owner.ReapplyClothMorphs(changed);
                    };
            }
            data.angleLimitConstraint.useAngleLimit = true;
            data.motionConstraint.useMaxDistance = true;
            data.distanceConstraint.stiffness.SetValue(.9f);
            if (styledHair)
            {
                // The scalp is pinned by the selection. Allow progressively
                // more inertia down long locks without loosening the fringe.
                float length = DrapeLength(renderer.sharedMesh);
                // Follow the animated head/chest skinning as the reference
                // pose instead of restoring the pose sampled at build time.
                data.animationPoseRatio = boneHair ? 0f : 1f;
                data.stablizationTimeAfterReset = .22f;
                data.gravity = Mathf.Lerp(1.4f, 2.1f, length);
                data.damping.SetValue(Mathf.Lerp(.18f, .13f, length));
                data.radius.SetValue(P09HairDrape.ParticleRadius);
                data.angleRestorationConstraint.stiffness.SetValue(.65f, 1f, Mathf.Lerp(.35f, .21f, length));
                data.angleRestorationConstraint.velocityAttenuation = Mathf.Lerp(.78f, .60f, length);
                data.angleLimitConstraint.limitAngle.SetValue(Mathf.Lerp(22f, 38f, length), .52f, 1f);
                data.motionConstraint.maxDistance.SetValue(Mathf.Lerp(.045f, .12f, length), .09f, 1f);
                if (drapeColliders == null)
                    UpdateDrapeColliders();
                foreach (var sphere in drapeColliders)
                    if (sphere != null)
                        data.colliderCollisionConstraint.colliderList.Add(sphere);
            }
            else
            {
                data.gravity = hair ? 1.4f : 3.5f;
                data.damping.SetValue(hair ? .20f : .08f);
                data.radius.SetValue(hair ? .010f : .012f);
                data.angleRestorationConstraint.stiffness.SetValue(hair ? .62f : .24f, 1f, .35f);
                data.angleRestorationConstraint.velocityAttenuation = .8f;
                data.angleLimitConstraint.limitAngle.SetValue(hair ? 20f : 55f);
                data.motionConstraint.maxDistance.SetValue(hair ? .065f : .26f);
            }
            data.colliderCollisionConstraint.mode = boneHair ? ColliderCollisionConstraint.Mode.Edge : ColliderCollisionConstraint.Mode.Point;
            data.colliderCollisionConstraint.colliderList.AddRange(skullColliders);
            if (!styledHair)
                data.colliderCollisionConstraint.colliderList.AddRange(colliders);
            if (!hair)
                data.colliderCollisionConstraint.colliderList.AddRange(forearms);
            data.inertiaConstraint.particleSpeedLimit.SetValue(true, 3f);
            data.inertiaConstraint.teleportMode = InertiaConstraint.TeleportMode.Reset;
            data.inertiaConstraint.teleportDistance = 1.5f;
            data.cullingSettings.cameraCullingMode = CullingSettings.CameraCullingMode.Reset;
            data.cullingSettings.cameraCullingMethod = CullingSettings.CameraCullingMethod.ManualRenderer;
            data.cullingSettings.cameraCullingRenderers.Add(renderer);
            data.cullingSettings.distanceCullingLength.SetValue(true, 35f);

            // All parameters are ready before Awake/Start. Use Magica's
            // automatic build exactly once; it also generates the fixed-root
            // selection for BoneCloth without a supplied selection asset.
            // BuildAndRun would disable AutoBuild, but this version of
            // AutoBuild still raises OnBuildComplete(false) from Start when
            // skipped, incorrectly looking like a failed simulation.
            data.DataValidate();
            cloth.GetSerializeData2().DataValidate();
            cloth.OnBuildComplete += (built, success) => BuildCompleted(renderer, built, success);
            node.SetActive(true);
            return cloth;
        }

        private void BuildCompleted(SkinnedMeshRenderer renderer, MagicaCloth cloth, bool success)
        {
            // Ignore a retiring/replaced team's cancellation, not genuine
            // failures of a still-current simulation.
            if (success || cloth == null || renderer == null || !cloth.gameObject.activeSelf ||
                !active.TryGetValue(renderer, out var current) || current != cloth)
                return;

            var result = cloth.Process.Result;
            if (!result.IsCancel())
            {
                string information = result.GetResultInformation();
                Debug.LogWarning($"Workerborn: Magica Cloth could not build {renderer.name}: {result.GetResultString()}" +
                    (string.IsNullOrEmpty(information) ? "" : "\n" + information), renderer);
            }

            // No unusable simulation is kept around. A subsequent wardrobe
            // change may build a new one, without an every-frame retry loop.
            active.Remove(renderer);
            Retire(cloth);
        }

        private void CreateBodyColliders()
        {
            var animator = GetComponentInChildren<Animator>();
            var library = P09AppearanceLibrary.Shared;
            if (animator == null || !animator.isHuman || library == null)
                return;
            // Proxy volumes live entirely in Magica Cloth's simulation.
            // They follow the same deformed bones, never the gameplay
            // capsule or NavMeshAgent.
            // The imported skull is wider and taller than the old one-sphere
            // proxy. Overlap crown, skull and brow so a moving strand
            // cannot pass through the gap between individual nodes.
            Sphere(animator, library, HumanBodyBones.Head, new Vector3(0f, 1.455f, -.012f), .085f, skullColliders);
            Sphere(animator, library, HumanBodyBones.Head, new Vector3(0f, 1.49f, -.026f), .077f, skullColliders);
            Sphere(animator, library, HumanBodyBones.Head, new Vector3(0f, 1.465f, .028f), .067f, skullColliders);
            Sphere(animator, library, HumanBodyBones.Neck, new Vector3(0f, 1.30f, -.028f), .052f);
            Sphere(animator, library, HumanBodyBones.Chest, new Vector3(0f, 1.18f, -.015f), .105f);
            Sphere(animator, library, HumanBodyBones.Hips, new Vector3(0f, .94f, -.008f), .125f);
            Capsule(animator, library, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, .044f);
            Capsule(animator, library, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, .044f);
            // Imported loose garments use Magica's contact and release.
            // Cover the sweep from the elbow to the wrist without adding
            // grasping hands or extending the collision set for hair.
            Capsule(animator, library, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, .039f, forearms);
            Capsule(animator, library, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, .039f, forearms);
            Capsule(animator, library, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, .068f);
            Capsule(animator, library, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, .068f);
            Capsule(animator, library, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, .045f);
            Capsule(animator, library, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, .045f);
        }

        private void UpdateDrapeColliders()
        {
            var animator = GetComponentInChildren<Animator>();
            var library = P09AppearanceLibrary.Shared;
            var look = owner.Look;
            var volumes = P09HairDrape.ForBody(look.Male);
            drapeColliders ??= new MagicaSphereCollider[volumes.Length];
            if (animator == null || !animator.isHuman || library == null)
                return;

            // Retain the same live colliders when editing the body. Shoulders
            // follow the width-adjusted bones; the torso follows the sliders.
            for (int i = 0; i < volumes.Length; i++)
            {
                var volume = volumes[i];
                var bone = animator.GetBoneTransform(volume.Joint);
                if (volume.Joint == HumanBodyBones.UpperChest && bone == null)
                    bone = animator.GetBoneTransform(HumanBodyBones.Chest);
                if (bone == null || !library.TryRestBone(bone.name, out var rest))
                    continue;
                Vector3 local = rest.inverse.MultiplyPoint3x4(volume.Center);
                var sphere = drapeColliders[i];
                if (sphere == null)
                    sphere = drapeColliders[i] = ColliderNode(bone, local).AddComponent<MagicaSphereCollider>();
                else
                    sphere.transform.localPosition = local;
                sphere.SetSize(volume.RadiusFor(look.bodyShape));
                sphere.UpdateParameters();
            }
        }

        private void Sphere(Animator animator, P09AppearanceLibrary library, HumanBodyBones joint, Vector3 center, float radius,
            List<ColliderComponent> group = null)
        {
            var bone = animator.GetBoneTransform(joint);
            if (bone == null || !library.TryRestBone(bone.name, out var rest))
                return;
            var node = ColliderNode(bone, rest.inverse.MultiplyPoint3x4(center));
            var sphere = node.AddComponent<MagicaSphereCollider>();
            sphere.SetSize(radius);
            sphere.UpdateParameters();
            (group ?? colliders).Add(sphere);
        }

        private void Capsule(Animator animator, P09AppearanceLibrary library, HumanBodyBones first, HumanBodyBones last,
            float radius, List<ColliderComponent> group = null)
        {
            var bone = animator.GetBoneTransform(first);
            var end = animator.GetBoneTransform(last);
            if (bone == null || end == null || !library.TryRestBone(bone.name, out var rest) ||
                !library.TryRestBone(end.name, out var distal))
                return;
            var vector = rest.inverse.MultiplyPoint3x4(distal.MultiplyPoint3x4(Vector3.zero));
            if (vector.sqrMagnitude < .0001f)
                return;
            var node = ColliderNode(bone, vector * .5f);
            node.transform.localRotation = Quaternion.FromToRotation(Vector3.up, vector);
            var capsule = node.AddComponent<MagicaCapsuleCollider>();
            capsule.direction = MagicaCapsuleCollider.Direction.Y;
            capsule.SetSize(radius, radius, vector.magnitude + 2f * radius);
            capsule.UpdateParameters();
            (group ?? colliders).Add(capsule);
        }

        private GameObject ColliderNode(Transform parent, Vector3 local)
        {
            var node = new GameObject("Magica cloth body proxy") { layer = gameObject.layer };
            node.transform.SetParent(parent, false);
            node.transform.localPosition = local;
            return node;
        }

        internal void ReleaseHair(SkinnedMeshRenderer hair)
        {
            // Suspend the team before destroying its renderer or guide hierarchy.
            if (active.Remove(hair, out var team))
                Retire(team);
            dirty = true;
        }

        private static void Retire(MagicaCloth cloth)
        {
            if (cloth == null)
                return;
            cloth.gameObject.SetActive(false);
            Destroy(cloth.gameObject);
        }

        private void OnEnable()
        {
            dirty = true;
            foreach (var cloth in active.Values)
                if (cloth != null)
                    cloth.enabled = true;
        }

        private void OnDisable()
        {
            // Region/actor visibility changes are frequent. Let Magica
            // suspend the same teams; rebuild only when a garment changes.
            foreach (var cloth in active.Values)
                if (cloth != null)
                    cloth.enabled = false;
        }

        private void OnDestroy()
        {
            foreach (var cloth in active.Values)
                Retire(cloth);
            active.Clear();
            colliders.AddRange(skullColliders);
            colliders.AddRange(forearms);
            if (drapeColliders != null)
                colliders.AddRange(drapeColliders);
            foreach (var collider in colliders)
                if (collider != null)
                    Destroy(collider.gameObject);
            colliders.Clear();
        }
#endif
    }
}
