using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    // One instance per visual character (NPC, local player, remote player or
    // temporary authoring preview). Persistent shape and transient fullness
    // are evaluated here, after the normal humanoid animation.
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class CharacterDeformation : MonoBehaviour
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

            internal void ApplyMaterials(P09AppearanceLibrary library, CharacterLook look)
            {
                var next = Renderer.sharedMaterials;
                if (next.Length != OriginalMaterials.Length)
                    return;
                bool changed = false;
                for (int i = 0; i < next.Length; i++)
                {
                    var selected = library.ColorMaterial(OriginalMaterials[i], Renderer.name, look);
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

            internal void ApplyExpression()
            {
                if (Renderer == null || (!Renderer.enabled || !Renderer.gameObject.activeInHierarchy) || expression.Count == 0)
                    return;
                RestoreExpression();
                foreach (var value in expression)
                {
                    float animated = Renderer.GetBlendShapeWeight(value.Index);
                    float combined = Mathf.Clamp(animated + value.Baseline, 0f, 100f);
                    Renderer.SetBlendShapeWeight(value.Index, combined);
                    applied.Add((value.Index, animated, combined));
                }
            }
        }

        private struct PoseChange
        {
            internal Transform Bone;
            internal Vector3 Position, Scale, AppliedPosition, AppliedScale;
        }

        private readonly Dictionary<SkinnedMeshRenderer, RenderBinding> known = new Dictionary<SkinnedMeshRenderer, RenderBinding>();
        private readonly List<RenderBinding> visible = new List<RenderBinding>();
        private readonly List<PoseChange> poseChanges = new List<PoseChange>();
        private readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
        private Animator animator;
        private P09AppearanceLibrary library;
        private CharacterLook look;
        private Vector3 baseVisualScale;
        private Transform hips, waist, chest, leftFoot, rightFoot;
        private bool configured, keepFeetGrounded = true;
        private float liveFullness, displayedFullness;
        private float? previewFullness;
        private float appliedAbdomen = float.NaN;

        internal CharacterLook Look => look;
        internal float DisplayedFullness => displayedFullness;
        internal float EffectiveAbdomen => look.bodyShape.AbdomenWithFullness(displayedFullness);
        internal bool UsesMeshShapes => library != null;
        internal float HeightFactor => 1f + look.bodyShape.height * .001f;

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
            leftFoot = HumanBone(HumanBodyBones.LeftFoot);
            rightFoot = HumanBone(HumanBodyBones.RightFoot);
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
        }

        private Transform HumanBone(HumanBodyBones bone) => animator != null && animator.isHuman && animator.avatar != null && animator.avatar.isValid
            ? animator.GetBoneTransform(bone) : null;

        private Transform Bone(string name) => bones.TryGetValue(name, out var bone) ? bone : null;

        internal void ApplyLook(CharacterLook next, bool refreshWardrobe = false)
        {
            var validated = next.Validated();
            bool recolor = !configured || refreshWardrobe || look.hairColor != validated.hairColor ||
                look.skinColor != validated.skinColor || look.eyeColor != validated.eyeColor;
            bool expressionChanged = look.expression != validated.expression;
            bool visibilityChanged = look.body != validated.body || look.hair != validated.hair ||
                look.face != validated.face || look.beard != validated.beard || look.outfit != validated.outfit;
            RestorePose();
            look = validated;
            transform.localScale = baseVisualScale * HeightFactor;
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
                    if (binding.Face && needFace || binding.Body && needBody)
                        binding.BindShapes(library);
                    if (recolor || visibilityChanged)
                        binding.ApplyMaterials(library, look);
                    if (expressionChanged || refreshWardrobe || visibilityChanged || !hadShapes && binding.Shapes != null)
                        binding.SetExpression(library.Expression(look.expression));
                    if (binding.Shapes == null)
                        continue;
                    foreach (var control in binding.Face ? FaceChannels : BodyChannels)
                        binding.Shapes.Set(binding.Renderer, control, control == AppearanceControl.Abdomen
                            ? EffectiveAbdomen : look.ValueOf(control) / 100f);
                }
                appliedAbdomen = EffectiveAbdomen;
            }
            // In the creator and inspector a change is immediately visible.
            // Gameplay also reapplies the pose after each animation evaluation.
            ApplyPose();
            if (!Application.isPlaying)
                foreach (var binding in visible)
                    binding.ApplyExpression();
        }

        internal void RefreshWardrobe()
        {
            if (configured)
                ApplyLook(look, true);
        }

        private void CollectVisible()
        {
            foreach (var binding in visible)
                binding.RestoreExpression();
            visible.Clear();
            foreach (var renderer in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!renderer.enabled)
                    continue;
                if (!known.TryGetValue(renderer, out var binding))
                {
                    binding = new RenderBinding(renderer);
                    known.Add(renderer, binding);
                }
                visible.Add(binding);
            }
        }

        internal void SetFullness(float value) => liveFullness = CharacterLook.UnitInterval(value);

        internal void SetPreviewFullness(float? value)
        {
            previewFullness = value.HasValue ? CharacterLook.UnitInterval(value.Value) : (float?)null;
            if (!value.HasValue)
            {
                // Finish/cancel never retains a test value, even briefly in
                // a subsequent life or save.
                displayedFullness = liveFullness;
                UpdateAbdomen();
            }
        }

        internal void SetMotionContext(bool grounded) => keepFeetGrounded = grounded;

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
            displayedFullness = Mathf.MoveTowards(displayedFullness, previewFullness ?? liveFullness,
                Mathf.Max(0f, elapsed) * 2.5f);
            UpdateAbdomen();
            ApplyPose();
            foreach (var binding in visible)
                binding.ApplyExpression();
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
            }
            poseChanges.Clear();
        }

        private void Change(Transform bone, Vector3 positionOffset, Vector3 scaleFactor)
        {
            if (bone == null || positionOffset.sqrMagnitude < .0000000001f && scaleFactor == Vector3.one)
                return;
            var change = new PoseChange { Bone = bone, Position = bone.localPosition, Scale = bone.localScale };
            change.AppliedPosition = change.Position + positionOffset;
            change.AppliedScale = Vector3.Scale(change.Scale, scaleFactor);
            bone.localPosition = change.AppliedPosition;
            bone.localScale = change.AppliedScale;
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
            float shoulder = body.shoulders * .00020f; // +/- 2 cm per shoulder
            ShiftShoulder("shoulder_L", -shoulder);
            ShiftShoulder("shoulder_R", shoulder);
            float arm = 1f + body.arms * .0008f;
            // Uniform chain scaling prevents shear in bent limbs, and the
            // end joint counter-scales so tools and hands keep their size.
            ScaleChain("Arm_L", "hand_L", arm);
            ScaleChain("Arm_R", "hand_R", arm);
            float leg = 1f + body.legs * .0008f;
            bool anchorFeet = keepFeetGrounded && hips != null && leftFoot != null && rightFoot != null && body.legs != 0;
            float footHeight = anchorFeet ? Mathf.Min(leftFoot.position.y, rightFoot.position.y) : 0f;
            ScaleChain("Upper_Leg_L", "Foot_L", leg);
            ScaleChain("Upper_Leg_R", "Foot_R", leg);
            if (anchorFeet && hips.parent != null)
            {
                float lift = footHeight - Mathf.Min(leftFoot.position.y, rightFoot.position.y);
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
            RestorePose();
            foreach (var binding in visible)
                binding.RestoreExpression();
        }
    }
}
