using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;

namespace Workerborn
{
    // One instance per visual character (NPC, local player, remote player or
    // temporary authoring preview). Persistent shape and transient fullness
    // are evaluated here, after the normal humanoid animation.
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed partial class CharacterDeformation : MonoBehaviour
    {
        private static readonly AppearanceControl[] FaceChannels =
        {
            AppearanceControl.EyeSize, AppearanceControl.EyeSpacing, AppearanceControl.EyeHeight,
            AppearanceControl.NoseHeight, AppearanceControl.NoseWidth, AppearanceControl.MouthSize,
            AppearanceControl.JawWidth, AppearanceControl.ChinLength
        };
        private static readonly AppearanceControl[] BodyChannels =
        {
            AppearanceControl.Build, AppearanceControl.Waist, AppearanceControl.Hips, AppearanceControl.Abdomen
        };

        private sealed class RenderBinding
        {
            internal readonly SkinnedMeshRenderer Renderer;
            internal readonly Material[] OriginalMaterials;
            internal readonly bool Face, Body;
            internal P09MorphMesh Shapes;
            // Resting expressions are a separate additive presentation layer
            // over the native animated face, including mouth shapes on beards.
            private readonly List<(int Index, float Baseline)> expression = new List<(int, float)>();
            private readonly List<(int Index, float Original, float Applied)> applied = new List<(int, float, float)>();

            internal RenderBinding(SkinnedMeshRenderer renderer)
            {
                Renderer = renderer;
                OriginalMaterials = renderer.sharedMaterials;
                Face = P09MorphMesh.IsFace(renderer.name);
                Body = P09MorphMesh.IsBody(renderer.name);
            }

            internal void BindShapes(P09AppearanceLibrary library)
            {
                if (Shapes != null || !Face && !Body)
                    return;
                RestoreExpression();
                Shapes = P09MorphMesh.For(Renderer, library, Face);
                if (Shapes != null && Renderer.sharedMesh != Shapes.Mesh)
                {
                    Renderer.sharedMesh = Shapes.Mesh;
                    var bounds = Renderer.localBounds;
                    bounds.Expand(.16f);
                    Renderer.localBounds = bounds;
                }
            }

            internal void ApplyMaterials(P09AppearanceLibrary library, P09TintMaterials tints, CharacterLook look)
            {
                var next = Renderer.sharedMaterials;
                if (next.Length != OriginalMaterials.Length)
                    return;
                bool changed = false;
                for (int i = 0; i < next.Length; i++)
                {
                    var original = OriginalMaterials[i];
                    var selected = tints.Resolve(original, library.ColorMaterial(original, Renderer.name, look), Renderer.name, look);
                    if (selected != next[i])
                    {
                        next[i] = selected;
                        changed = true;
                    }
                }
                if (changed)
                    Renderer.sharedMaterials = next;
            }

            internal void SetExpression(P09AppearanceLibrary.ExpressionPreset preset)
            {
                RestoreExpression();
                expression.Clear();
                if (!Face || preset == null || Renderer.sharedMesh == null)
                    return;
                foreach (var value in preset.weights)
                    if (value.renderer == Renderer.name)
                    {
                        int index = Renderer.sharedMesh.GetBlendShapeIndex(value.shape);
                        if (index >= 0)
                            expression.Add((index, value.weight));
                    }
            }

            internal void RestoreExpression()
            {
                if (Renderer != null)
                    foreach (var item in applied)
                        if (Mathf.Approximately(Renderer.GetBlendShapeWeight(item.Index), item.Applied))
                            Renderer.SetBlendShapeWeight(item.Index, item.Original);
                applied.Clear();
            }

            internal void ApplyExpression(float eyelids = 0f)
            {
                if (Renderer == null || (!Renderer.enabled || !Renderer.gameObject.activeInHierarchy) || !Face)
                    return;
                RestoreExpression();
                int blink = eyelids > 0 && Renderer.sharedMesh != null ? Renderer.sharedMesh.GetBlendShapeIndex("Eye_Blink") : -1;
                foreach (var value in expression)
                {
                    if (value.Index == blink) continue;
                    float animated = Renderer.GetBlendShapeWeight(value.Index);
                    float combined = Mathf.Clamp(animated + value.Baseline, 0f, 100f);
                    Renderer.SetBlendShapeWeight(value.Index, combined);
                    applied.Add((value.Index, animated, combined));
                }
                if (blink >= 0)
                {
                    float before = Renderer.GetBlendShapeWeight(blink);
                    float closed = Mathf.Lerp(before, 100, eyelids);
                    Renderer.SetBlendShapeWeight(blink, closed);
                    applied.Add((blink, before, closed));
                }
            }
        }

        private struct PoseChange
        {
            internal Transform Bone;
            internal Vector3 Position, Scale, AppliedPosition, AppliedScale;
            internal Quaternion Rotation, AppliedRotation;
        }

        private readonly Dictionary<SkinnedMeshRenderer, RenderBinding> known = new Dictionary<SkinnedMeshRenderer, RenderBinding>();
        private readonly List<RenderBinding> visible = new List<RenderBinding>();
        private readonly List<PoseChange> poseChanges = new List<PoseChange>();
        private readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
        private readonly List<ParentConstraint> headAttachments = new List<ParentConstraint>();
        private readonly P09TintMaterials tints = new P09TintMaterials();
        private Animator animator;
        private P09AppearanceLibrary library;
        private CharacterLook look;
        private Vector3 baseVisualScale;
        private float restLegSpan;
        private float eyeHeight;
        internal float StandingEyeHeight => eyeHeight * Mathf.Abs(transform.lossyScale.y);
        private Transform hips, waist, chest, head, leftFoot, rightFoot;
        private float eyelids;
#if !UNITY_SERVER
        private bool closeEyes;
#endif
        private bool configured, keepFeetGrounded = true;
        private float liveFullness, displayedFullness;
        private float appliedAbdomen = float.NaN;
        private CharacterProportions proportions;
        private P09ClothRig clothRig;

        internal CharacterLook Look => look;
        internal CharacterEquipmentVisuals Equipment { get; set; }
        internal float DisplayedFullness => displayedFullness;
        internal float EffectiveAbdomen => look.bodyShape.AbdomenWithFullness(displayedFullness);
        internal float LegLift => (proportions.Legs - 1f) * restLegSpan;
        internal bool UsesMeshShapes => library != null;
        internal float HeightFactor => CharacterProportions.HeightScale(look.bodyShape.height);

        public static CharacterDeformation Attach(Transform visual, CharacterDefinition definition, CharacterLook look)
        {
            if (visual == null)
                return null;
            var component = visual.GetComponent<CharacterDeformation>();
            if (component == null)
                component = visual.gameObject.AddComponent<CharacterDeformation>();
            component.Configure(definition, look);
            return component;
        }

        internal static CharacterDeformation ForAnimator(Animator animator)
        {
            if (animator == null)
                return null;
            var actor = animator.GetComponentInParent<CharacterActor>();
            if (actor != null)
            {
                var owned = actor.EnsureDeformation();
                if (owned != null)
                {
                    owned.BindAnimator(animator);
                    return owned;
                }
            }
            var existing = animator.GetComponentInParent<CharacterDeformation>();
            var result = existing != null ? existing : Attach(animator.transform, null, default);
            result.BindAnimator(animator);
            return result;
        }

        private void Configure(CharacterDefinition appearance, CharacterLook initial)
        {
            if (!configured)
            {
                configured = true;
                baseVisualScale = transform.localScale;
                BindAnimator(GetComponentInChildren<Animator>() ?? GetComponentInChildren<Animator>(true));
            }
            library = appearance?.UsesP09 == true ? P09AppearanceLibrary.Shared : null;
            tints.FaceDetail = appearance?.FaceDetail;
            tints.Complexion = appearance != null ? appearance.SkinTint : Color.white;
            ApplyLook(initial, true);
        }

        private void BindAnimator(Animator next)
        {
            if (animator == next && bones.Count > 0)
                return;
            RestorePose();
            animator = next;
            hips = HumanBone(HumanBodyBones.Hips);
            waist = HumanBone(HumanBodyBones.Spine);
            chest = HumanBone(HumanBodyBones.Chest);
            head = HumanBone(HumanBodyBones.Head);
#if !UNITY_SERVER
            if (Application.isPlaying)
                P09ClothRig.StabilizeHairRoots(transform, head);
#endif
            leftFoot = HumanBone(HumanBodyBones.LeftFoot);
            rightFoot = HumanBone(HumanBodyBones.RightFoot);
#if !UNITY_SERVER
            BindSoles();
#endif
            bones.Clear();
            // A modular rig may contain inactive/imported bone copies.
            // Start from the animator's actual humanoid skeleton, then
            // fill auxiliary sockets only when that name isn't present.
            if (hips != null)
                foreach (Transform bone in hips.GetComponentsInChildren<Transform>(true))
                    if (!bones.ContainsKey(bone.name))
                        bones.Add(bone.name, bone);
            foreach (Transform bone in GetComponentsInChildren<Transform>(true))
                if (!bones.ContainsKey(bone.name))
                    bones.Add(bone.name, bone);
            headAttachments.Clear();
            if (head != null)
                foreach (var attachment in GetComponentsInChildren<ParentConstraint>(true))
                    if (attachment.sourceCount == 1 && attachment.GetSource(0).sourceTransform == head &&
                        !attachment.transform.IsChildOf(head))
                        headAttachments.Add(attachment);
        }

        private Transform HumanBone(HumanBodyBones bone) => animator != null && animator.isHuman && animator.avatar != null && animator.avatar.isValid
            ? animator.GetBoneTransform(bone) : null;

        internal Transform Bone(string name) => bones.TryGetValue(name, out var bone) ? bone : null;

        internal void ApplyLook(CharacterLook next, bool refreshWardrobe = false)
        {
            var validated = next.Validated();
            bool recolor = !configured || refreshWardrobe || !look.SameColors(validated);
            bool expressionChanged = look.expression != validated.expression;
            bool shapeChanged = !look.bodyShape.Equals(validated.bodyShape);
            bool visibilityChanged = look.body != validated.body || look.hair != validated.hair ||
                look.face != validated.face || look.beard != validated.beard || look.outfit != validated.outfit;
            RestorePose();
            look = validated;
            proportions = MeasureProportions(look.bodyShape);
            transform.localScale = baseVisualScale * proportions.Height;
            if (library != null)
            {
                if (refreshWardrobe || visibilityChanged || visible.Count == 0)
                    CollectVisible();
                bool needFace = false, needBody = Mathf.Abs(EffectiveAbdomen) > .0001f;
                foreach (var control in FaceChannels) needFace |= look.ValueOf(control) != 0;
                foreach (var control in BodyChannels) needBody |= look.ValueOf(control) != 0;
                foreach (var binding in visible)
                {
                    bool hadShapes = binding.Shapes != null;
                    // MeshCloth uses the source mesh at initialization.
                    // Prepare loose garment morphs even at the neutral
                    // look so a later fullness edit cannot swap out the
                    // mesh underneath a live solver.
                    if (binding.Face && needFace || binding.Body &&
                        (needBody || P09ClothRig.IsLooseGarment(binding.Renderer.name)))
                        binding.BindShapes(library);
                    if (recolor || visibilityChanged)
                        binding.ApplyMaterials(library, tints, look);
                    if (expressionChanged || refreshWardrobe || visibilityChanged || !hadShapes && binding.Shapes != null)
                        binding.SetExpression(library.Expression(look.expression));
                    if (binding.Shapes == null)
                        continue;
                    foreach (var control in binding.Face ? FaceChannels : BodyChannels)
                        binding.Shapes.Set(binding.Renderer, control, control == AppearanceControl.Abdomen
                            ? EffectiveAbdomen : look.ValueOf(control) / 100f);
                }
                appliedAbdomen = EffectiveAbdomen;
#if !UNITY_SERVER
                if (recolor || visibilityChanged)
                    GetComponentInChildren<P09StylizedHair>(true)?.ApplyColor(look);
#endif
            }
            // In the creator and inspector a change is immediately visible.
            // Gameplay also reapplies the pose after each animation evaluation.
            ApplyPose();
            if (library != null)
            {
                FollowDeformedHead();
                clothRig = P09ClothRig.Refresh(this, clothRig, refreshWardrobe || visibilityChanged, shapeChanged);
            }
            if (!Application.isPlaying)
                foreach (var binding in visible)
                    binding.ApplyExpression();
        }

        internal void RefreshWardrobe()
        {
            if (configured)
                ApplyLook(look, true);
        }

        internal void ReapplyClothMorphs(Renderer renderer)
        {
            // Magica Cloth's renderer mesh is an instance of our prepared
            // source with the same BlendShape indices. Restore the active
            // weights after it swaps render meshes, without replacing them.
            if (renderer is not SkinnedMeshRenderer skin || !known.TryGetValue(skin, out var binding) ||
                binding.Shapes == null || !binding.Body)
                return;
            foreach (var control in BodyChannels)
                binding.Shapes.Set(skin, control, control == AppearanceControl.Abdomen
                    ? EffectiveAbdomen : look.ValueOf(control) / 100f);
        }

        // A hidden native renderer can still have a previous dye applied.
        // New hair and uncovered skin both need the original materials.
        internal Material[] OriginalMaterialsOf(SkinnedMeshRenderer renderer) =>
            known.TryGetValue(renderer, out var binding) ? binding.OriginalMaterials : renderer.sharedMaterials;

        private void CollectVisible()
        {
            foreach (var binding in visible)
                binding.RestoreExpression();
            visible.Clear();
            foreach (var renderer in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!renderer.enabled)
                    continue;
#if !UNITY_SERVER
                if (P09StylizedHair.Owns(renderer))
                    continue;
#endif
                if (!known.TryGetValue(renderer, out var binding))
                {
                    binding = new RenderBinding(renderer);
                    known.Add(renderer, binding);
                }
                visible.Add(binding);
            }
#if !UNITY_SERVER
            BindSoles();
#endif
        }

        internal void SetFullness(float value) => liveFullness = CharacterLook.UnitInterval(value);

        internal void SetMotionContext(bool grounded, WorkerMotion motion, HarvestWorker worker, WorkerRestPose rest, float trailDuration)
        {
            keepFeetGrounded = grounded;
#if !UNITY_SERVER
            trailSeconds = trailDuration;
            footingMotion = motion;
            footingWorker = worker;
            closeEyes = worker != null && worker.CarriedUnconscious ||
                rest is WorkerRestPose.Collapse or WorkerRestPose.LieDown;
#endif
        }

        private void Update()
        {
            RestorePose();
            foreach (var binding in visible)
                binding.RestoreExpression();
        }

        private void LateUpdate() => Advance(Time.unscaledDeltaTime);

        internal void Advance(float elapsed)
        {
            if (!configured)
                return;
            displayedFullness = Mathf.MoveTowards(displayedFullness, liveFullness,
                Mathf.Max(0f, elapsed) * 2.5f);
            UpdateAbdomen();
            ApplyPose();
            // Hand targets use the character's final shoulder span and arm length.
            Equipment?.PoseHands();
            if (library != null) FollowDeformedHead();
#if !UNITY_SERVER
            SampleSoles();
            eyelids = Mathf.MoveTowards(eyelids, closeEyes ? 1 : 0, elapsed * 4);
#endif
            foreach (var binding in visible)
                binding.ApplyExpression(eyelids);
        }

        private void UpdateAbdomen()
        {
            if (library == null || Mathf.Approximately(appliedAbdomen, EffectiveAbdomen))
                return;
            foreach (var binding in visible)
                if (binding.Body && binding.Renderer != null)
                {
                    if (Mathf.Abs(EffectiveAbdomen) > .0001f)
                        binding.BindShapes(library);
                    binding.Shapes?.Set(binding.Renderer, AppearanceControl.Abdomen, EffectiveAbdomen);
                }
            appliedAbdomen = EffectiveAbdomen;
        }

        // Pose edits use the evaluated animation as their baseline. Restore
        // only values we own before the next graph evaluation, so no scale
        // accumulates, and a fresh anim/seat/mount pose isn't overwritten.
        private void RestorePose()
        {
            for (int i = poseChanges.Count - 1; i >= 0; i--)
            {
                var change = poseChanges[i];
                if (change.Bone == null)
                    continue;
                if (change.Bone.localPosition == change.AppliedPosition)
                    change.Bone.localPosition = change.Position;
                if (change.Bone.localScale == change.AppliedScale)
                    change.Bone.localScale = change.Scale;
                if (change.Bone.localRotation == change.AppliedRotation)
                    change.Bone.localRotation = change.Rotation;
            }
            poseChanges.Clear();
        }

        private void Change(Transform bone, Vector3 positionOffset, Vector3 scaleFactor, Quaternion? rotation = null)
        {
            if (bone == null || positionOffset.sqrMagnitude < .0000000001f && scaleFactor == Vector3.one && !rotation.HasValue)
                return;
            var change = new PoseChange { Bone = bone, Position = bone.localPosition, Scale = bone.localScale, Rotation = bone.localRotation };
            change.AppliedPosition = change.Position + positionOffset;
            change.AppliedScale = Vector3.Scale(change.Scale, scaleFactor);
            change.AppliedRotation = rotation ?? change.Rotation;
            bone.localPosition = change.AppliedPosition;
            bone.localScale = change.AppliedScale;
            if (rotation.HasValue)
                bone.localRotation = change.AppliedRotation;
            poseChanges.Add(change);
        }

        private void Scale(Transform bone, Vector3 multiplier) => Change(bone, Vector3.zero, multiplier);

        private void ApplyPose()
        {
            RestorePose();
            if (animator == null)
                return;

            if (library == null)
            {
                // Non-P09 rigs retain the existing compatible spine effect,
                // driven by the SAME baseline + fullness channel.
                float amount = EffectiveAbdomen / .45f;
                if (waist != null && chest != null && chest.parent == waist && Mathf.Abs(amount) > .0001f)
                {
                    Vector3 shape = new Vector3(1f + .18f * amount, 1f, 1f + .30f * amount);
                    shape.x = Mathf.Max(.6f, shape.x); shape.z = Mathf.Max(.6f, shape.z);
                    Scale(waist, shape);
                    Scale(chest, new Vector3(1f / shape.x, 1f, 1f / shape.z));
                }
                return;
            }

            CorrectEyePivot("eye_L");
            CorrectEyePivot("eye_R");
            var body = look.bodyShape;
            // Taller characters allocate slightly more of their stature
            // to the legs. Counter-scale the independent head and shoulder
            // chains so their sizes follow only uniform height (and arms).
            float torso = proportions.Torso;
            if (waist != null && waist.parent == hips && head != null && head.IsChildOf(waist) &&
                !Mathf.Approximately(torso, 1f))
            {
                Change(waist, waist.localPosition * (torso - 1f), Vector3.one * torso);
                Scale(head, Vector3.one / torso);
                Scale(Bone("shoulder_L"), Vector3.one / torso);
                Scale(Bone("shoulder_R"), Vector3.one / torso);
            }
            float shoulder = body.shoulders * .00020f; // +/- 2 cm per shoulder
            ShiftShoulder("shoulder_L", -shoulder / torso);
            ShiftShoulder("shoulder_R", shoulder / torso);
            float arm = proportions.Arms;
            // Uniform chain scaling prevents shear in bent limbs, and the
            // end joint counter-scales so tools and hands keep their size.
            ScaleChain("Arm_L", "hand_L", arm);
            ScaleChain("Arm_R", "hand_R", arm);
            float leg = proportions.Legs;
            bool anchorFeet = keepFeetGrounded && hips != null && leftFoot != null && rightFoot != null && !Mathf.Approximately(leg, 1f);
            ScaleChain("Upper_Leg_L", "Foot_L", leg);
            ScaleChain("Upper_Leg_R", "Foot_R", leg);
            if (anchorFeet && hips.parent != null)
            {
                // Leg length is a property of the rest rig. A bent knee
                // during a step must not change the pelvis correction.
                float lift = LegLift * Mathf.Abs(transform.lossyScale.y);
                Change(hips, hips.parent.InverseTransformVector(Vector3.up * lift), Vector3.one);
            }
            if (!look.Male && body.bust != 0)
            {
                float amount = body.bust / 100f;
                // The original P09 demo's S / M / L bone presets.
                var scale = amount < 0f
                    ? Vector3.Lerp(Vector3.one, new Vector3(.85f, .8f, .85f), -amount)
                    : Vector3.Lerp(Vector3.one, Vector3.one * 1.2f, amount);
                Scale(Bone("bust_01_L"), scale);
                Scale(Bone("bust_01_R"), scale);
            }
        }

        private CharacterProportions MeasureProportions(CharacterBodyShape shape)
        {
            float leg = 0f, torso = 0f;
            if (library != null &&
                library.TryRestBone("Upper_Leg_L", out var upper) && library.TryRestBone("Foot_L", out var foot) &&
                library.TryRestBone("Hips", out var pelvis) && library.TryRestBone("Head", out var skull))
            {
                leg = upper.MultiplyPoint3x4(Vector3.zero).y - foot.MultiplyPoint3x4(Vector3.zero).y;
                torso = skull.MultiplyPoint3x4(Vector3.zero).y - pelvis.MultiplyPoint3x4(Vector3.zero).y;
            }
            restLegSpan = leg;
            var sizes = new CharacterProportions(shape, leg, torso);
            // Use the same sole plane as BindSole. Renderer bounds include
            // hair and culling padding, and the live head bobs during idle.
            eyeHeight = library != null && library.TryRestBone("eye_L", out var eye)
                ? eye.MultiplyPoint3x4(Vector3.zero).y - .015f +
                    leg * (sizes.Legs - 1f) + torso * (sizes.Torso - 1f)
                : 0f;
            return sizes;
        }

        private void FollowDeformedHead()
        {
            if (head == null)
                return;
            // P09's thirteen separate hair rigs use single-source
            // ParentConstraints evaluated before our LateUpdate pose edit.
            // Carry those attachments to the FINAL head pose, preserving
            // their authored offsets and all secondary hair-bone animation.
            foreach (var attachment in headAttachments)
            {
                if (attachment == null || !attachment.isActiveAndEnabled || !attachment.constraintActive ||
                    attachment.weight < .999f || attachment.GetSource(0).weight < .999f)
                    continue;
                var bone = attachment.transform;
                var parent = bone.parent;
                if (parent == null)
                    continue;
                Vector3 local = parent.InverseTransformPoint(head.position + head.rotation * attachment.GetTranslationOffset(0));
                Quaternion rotation = Quaternion.Inverse(parent.rotation) * head.rotation * Quaternion.Euler(attachment.GetRotationOffset(0));
                if ((local - bone.localPosition).sqrMagnitude > .0000000001f || Quaternion.Angle(rotation, bone.localRotation) > .001f)
                    Change(bone, local - bone.localPosition, Vector3.one, rotation);
            }
        }

        private void CorrectEyePivot(string name)
        {
            if (look.faceShape.eyeSpacing == 0 && look.faceShape.eyeHeight == 0)
                return;
            var eye = Bone(name);
            if (eye == null || eye.parent == null ||
                !library.TryRestBone(name, out var restEye) || !library.TryRestBone(eye.parent.name, out var restParent))
                return;
            Vector3 centre = restEye.MultiplyPoint3x4(Vector3.zero) + new Vector3(0f, -.003f, .025f);
            Vector3 shift = Vector3.zero;
            foreach (var channel in library.Morphs)
                if (channel.control is AppearanceControl.EyeSpacing or AppearanceControl.EyeHeight)
                    shift += channel.Delta(centre) * (look.ValueOf(channel.control) / 100f);
            // Shape deltas already move the geometry at rest. Correct only
            // the rotation about the old pivot: d - R*d in parent space.
            Vector3 parentShift = restParent.inverse.MultiplyVector(shift);
            Vector3 boneShift = restEye.inverse.MultiplyVector(shift);
            Change(eye, parentShift - eye.localRotation * Vector3.Scale(eye.localScale, boneShift), Vector3.one);
        }

        private void ShiftShoulder(string name, float offset)
        {
            var bone = Bone(name);
            if (bone == null || bone.parent == null || Mathf.Abs(offset) < .00001f ||
                !library.TryRestBone(bone.parent.name, out var frame))
                return;
            Change(bone, frame.inverse.MultiplyVector(Vector3.right * offset), Vector3.one);
        }

        private void ScaleChain(string start, string end, float factor)
        {
            if (Mathf.Approximately(factor, 1f))
                return;
            var first = Bone(start);
            var last = Bone(end);
            if (first == null || last == null || !last.IsChildOf(first))
                return;
            Scale(first, Vector3.one * factor);
            Scale(last, Vector3.one / factor);
        }

        private void OnDisable()
        {
#if !UNITY_SERVER
            ResetFooting();
#endif
            RestorePose();
            foreach (var binding in visible)
                binding.RestoreExpression();
        }

        private void OnDestroy()
        {
            foreach (var binding in known.Values)
                if (binding.Renderer != null)
                    binding.Renderer.sharedMaterials = binding.OriginalMaterials;
            tints.Dispose();
        }
    }
}
