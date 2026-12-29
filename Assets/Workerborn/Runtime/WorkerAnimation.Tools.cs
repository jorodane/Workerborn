using UnityEngine;
using Joint = UnityEngine.HumanBodyBones;
using V3 = System.Numerics.Vector3;

namespace Workerborn
{
    public sealed partial class WorkerAnimation
    {
        private ToolGrip workGrip;
        private float strikePhase, contactPhase;
        private Vector3? woodContact;
        private bool verticalCut;
        private ToolHands hands;

        internal bool PoseHandTool(CharacterPartInstance tool)
        {
            if (!humanoid || rig == null || !graph.IsValid()) return true;
            if (carrying || riding || vesselProp != null || RestPose != WorkerRestPose.None ||
                target >= (int)WorkerMotion.GroundSit || sitInput >= 0 || showingConversationGesture ||
                Gesture is WorkerGesture.Eat or WorkerGesture.TimberToss or WorkerGesture.GatherSuccess or WorkerGesture.GatherFailure ||
                footingWorker != null && (footingWorker.Passenger != null || footingWorker.ChangingCarry))
                return false;
            var part = tool.Definition;
            bool atWork = target == Work;
            if (atWork && part.Grip != workGrip) return false;
            hands ??= new ToolHands(rig, deformation);
            if (!hands.Valid) return true;
            hands.Restore();
            hands.Capture();
            var right = hands.Right;
            var hand = right.Hand;
            float weight = Mathf.Clamp01(weights[Work] + weights[WorkBegin] + weights[WorkFinish]);
            bool matching = part.Grip == workGrip && workGrip is ToolGrip.Axe or ToolGrip.Knife or ToolGrip.Rod;
            if (matching && weight > 0 && hands.HasBody)
            {
                float scale = Mathf.Abs(hand.lossyScale.y);
                ToolPose pose;
                if (workGrip == ToolGrip.Axe)
                {
                    // Measure the authored socket once per sample, before moving either arm.
                    Vector3 edge = Quaternion.Inverse(hand.rotation) *
                        (tool.transform.TransformPoint(part.WorkingPoint) - hand.position) / scale - Palm(part);
                    Vector3 targetPoint = woodContact.HasValue
                        ? Quaternion.Inverse(transform.rotation) * (woodContact.Value - transform.position) / scale
                        : verticalCut ? new Vector3(0, .4f, ToolMotion.SplitDistance) :
                            new Vector3(.0893f, ToolMotion.FellHeight, ToolMotion.FellDistance + .02223f);
                    pose = ToolMotion.Axe(strikePhase, contactPhase, verticalCut, Local(targetPoint), Local(edge));
                }
                else if (workGrip == ToolGrip.Rod)
                    pose = ToolMotion.Cast(CastPhase, ReelIn, Mathf.Max(0, sampledWorkTime - beginDuration));
                else
                    pose = ToolMotion.Thrust(strikePhase, contactPhase);
                hands.Solve(this, tool, pose, scale, weight);
            }
            else if (!atWork && Gesture == WorkerGesture.None)
            {
                // Keep the blade beside the leg as the free arm swings.
                float side = Vector3.Dot(hand.position - transform.position, transform.right);
                float clearance = .21f * hand.lossyScale.y - side;
                if (clearance > 0f)
                {
                    var rotation = hand.rotation;
                    right.Reach(hand.position + transform.right * Mathf.Min(.12f, clearance),
                        transform.right - transform.forward, 1f);
                    hand.rotation = rotation;
                }
                float pitch = part.Grip == ToolGrip.Rod ? .48f : -.22f;
                var carry = Quaternion.LookRotation(transform.forward + transform.right * .34f + Vector3.up * pitch, Vector3.down);
                right.Carry(Quaternion.RotateTowards(hand.rotation, carry, 72f * (1f - weight)));
            }
            if (!atWork && part.Grip == ToolGrip.Rod) tool.Flex(0);
            hands.Close(false, part.HandleRadius, 1f);
            return true;
        }

        private static V3 Local(Vector3 v) => new(v.x, v.y, v.z);
        private static Vector3 Unity(V3 v) => new(v.X, v.Y, v.Z);
        private static Vector3 Palm(CharacterPartDefinition part) => new(.024f + part.HandleRadius, .0571f, .002f);

        // Solve in the final proportioned rig, after the base animation. Nothing
        // from the previous sample (including the moving grip) feeds the next.
        private sealed class ToolHands
        {
            internal readonly ArmChain Right;
            private readonly ArmChain left;
            private readonly Transform[] bones = new Transform[(int)Joint.LastBone];
            private readonly Quaternion[] before = new Quaternion[(int)Joint.LastBone];
            private readonly Quaternion[] rest = new Quaternion[(int)Joint.LastBone];
            private Vector3 oldHips, oldSocket;
            private Quaternion oldToolRotation;
            private Transform slidingTool;
            private bool applied;
            internal bool Valid => Right.Valid && left.Valid;
            internal bool HasBody { get; }
            private Transform Bone(Joint id) => bones[(int)id];

            internal ToolHands(Animator animator, CharacterDeformation body)
            {
                Right = new ArmChain(animator, false);
                left = new ArmChain(animator, true);
                var library = body != null && body.UsesMeshShapes ? P09AppearanceLibrary.Shared : null;
                for (int i = 0; i < bones.Length; i++)
                {
                    var id = (Joint)i;
                    if (id is Joint.LeftEye or Joint.RightEye or Joint.Jaw) continue;
                    var bone = animator.GetBoneTransform(id);
                    if (bone == null && body != null)
                    {
                        if (id == Joint.UpperChest) bone = body.Bone("UpperChest");
                        if (id == Joint.LeftToes) bone = body.Bone("Toes_L");
                        if (id == Joint.RightToes) bone = body.Bone("Toes_R");
                    }
                    bones[i] = bone;
                    if (bone != null && library != null && library.TryRestBone(bone.name, out var neutral))
                        rest[i] = neutral.rotation;
                    else
                        rest[i] = Quaternion.identity;
                }
                HasBody = library != null && Bone(Joint.Hips) != null && Bone(Joint.LeftFoot) != null &&
                    Bone(Joint.RightFoot) != null;
            }

            internal void Restore()
            {
                if (!applied) return;
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] != null) bones[i].localRotation = before[i];
                if (HasBody) Bone(Joint.Hips).localPosition = oldHips;
                if (slidingTool != null)
                    slidingTool.SetLocalPositionAndRotation(oldSocket, oldToolRotation);
                slidingTool = null;
                applied = false;
            }

            internal void Capture()
            {
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] != null) before[i] = bones[i].localRotation;
                if (HasBody) oldHips = Bone(Joint.Hips).localPosition;
                applied = true;
            }

            private void Turn(Joint id, Quaternion rotation)
            {
                var bone = Bone(id);
                if (bone != null) bone.rotation = rotation * rest[(int)id];
            }

            internal void Solve(WorkerAnimation worker, CharacterPartInstance tool, ToolPose pose, float scale, float weight)
            {
                var root = worker.transform;
                var frame = root.rotation;
                var torso = frame * Quaternion.Euler(Unity(pose.Torso));
                var head = frame * Quaternion.Euler(Unity(pose.Gaze));
                var pelvis = Bone(Joint.Hips);
                pelvis.position = root.position + frame * (Unity(pose.Pelvis) + Vector3.up * worker.deformation.LegLift) * scale;
                Turn(Joint.Hips, frame * Quaternion.Euler(Unity(pose.Hips)));
                Turn(Joint.Spine, torso);
                Turn(Joint.Chest, torso);
                Turn(Joint.UpperChest, torso);
                Turn(Joint.LeftShoulder, torso);
                Turn(Joint.RightShoulder, torso);
                // Start both IK chains from the same anatomical frame. The
                // source clip may twist an elbow for a different kind of swing.
                Turn(Joint.RightUpperArm, torso);
                Turn(Joint.RightLowerArm, torso);
                Turn(Joint.LeftUpperArm, torso);
                Turn(Joint.LeftLowerArm, torso);
                Turn(Joint.Neck, Quaternion.Slerp(torso, head, .55f));
                Turn(Joint.Head, head);
                Plant(worker, true, Unity(pose.LeftFoot), pose.LeadHeel, 0f, pose.LeftKnee, scale);
                Plant(worker, false, Unity(pose.RightFoot), pose.Heel, pose.Pivot, pose.RightKnee, scale);

                var q = pose.Rotation;
                var orientation = frame * new Quaternion(q.X, q.Y, q.Z, q.W);
                var pole = frame * Unity(ToolMotion.ArmPole(pose, true, worker.workGrip == ToolGrip.Axe && worker.verticalCut));
                // Measure the authored socket before posing the wrists. The
                // tool remains a child of the hand for visibility and cleanup.
                slidingTool = tool.transform;
                oldSocket = slidingTool.localPosition;
                oldToolRotation = slidingTool.localRotation;
                var palm = Palm(tool.Definition) * scale;
                var inv = Quaternion.Inverse(Right.Hand.rotation);
                var offset = inv * (slidingTool.position - Right.Hand.position) - palm;
                var toolFrame = inv * slidingTool.rotation;
                var grip = root.position + frame * Unity(pose.Grip) * scale;
                if (worker.workGrip == ToolGrip.Axe)
                {
                    var correction = Swing(tool, pose, scale, root, orientation, pole, worker.verticalCut);
                    slidingTool.SetPositionAndRotation(grip + correction + orientation * offset, orientation * toolFrame);
                }
                else
                {
                    var hold = Right.SingleGrip(grip, orientation * Vector3.forward, pole, palm, root);
                    Right.Reach(grip - hold * palm, pole, 1);
                    Right.Hold(hold);
                    slidingTool.SetPositionAndRotation(Right.Hand.position + hold * palm + orientation * offset, orientation * toolFrame);
                    if (worker.workGrip == ToolGrip.Knife)
                    {
                        left.Reach(root.position + frame * Unity(pose.OffHand) * scale,
                            frame * new Vector3(-.52f, -.95f, -.85f), 1);
                        var forearm = left.Hand.position - Bone(Joint.LeftLowerArm).position;
                        left.Hand.rotation = Quaternion.LookRotation(Vector3.Cross(-root.right, forearm), forearm);
                        Close(true, .02f, .89f);
                    }
                    else
                    {
                        tool.Flex(pose.Bend * weight);
                        SupportRod(tool, root, pose, scale);
                    }
                }

                if (weight >= 1f) return;
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] != null) bones[i].localRotation = Quaternion.Slerp(before[i], bones[i].localRotation, weight);
                pelvis.localPosition = Vector3.Lerp(oldHips, pelvis.localPosition, weight);
                if (slidingTool != null)
                    slidingTool.SetLocalPositionAndRotation(Vector3.Lerp(oldSocket, slidingTool.localPosition, weight),
                        Quaternion.Slerp(oldToolRotation, slidingTool.localRotation, weight));
            }

            private void Plant(WorkerAnimation worker, bool isLeft, Vector3 stance,
                float roll, float pivot, float knee, float scale)
            {
                var footId = isLeft ? Joint.LeftFoot : Joint.RightFoot;
                var toeId = isLeft ? Joint.LeftToes : Joint.RightToes;
                var thigh = isLeft ? Joint.LeftUpperLeg : Joint.RightUpperLeg;
                var shin = isLeft ? Joint.LeftLowerLeg : Joint.RightLowerLeg;
                var foot = Bone(footId);
                var frame = worker.transform.rotation;
                Turn(thigh, frame);
                Turn(shin, frame);
                var yaw = frame * Quaternion.Euler(0, isLeft ? -9 : 18, 0);
                var rise = Quaternion.Euler(roll, 0, 0);
                // Sample ground at the horizontal footprint, then add the
                // authored clearance. Snapping the whole target loses the step.
                float clearance = stance.y * scale;
                stance.y = 0;
                var pad = worker.transform.position + frame * stance * scale;
                Turn(footId, yaw);
                Turn(toeId, yaw);
                float height = .092f * scale;
                var toeBone = Bone(toeId);
                var joint = toeBone != null ? Quaternion.Inverse(yaw) * (toeBone.position - foot.position)
                    : new Vector3(0, -.0689f, .0738f) * scale;
#if !UNITY_SERVER
                if (worker.deformation.TrySampleSole(isLeft, out var rear, out var toe))
                    height = foot.position.y - Mathf.Min(rear.y, toe.y);
                var village = worker.footingWorker != null ? worker.footingWorker.Village : null;
                if (village != null && village.TrySoleContact(pad + yaw * Vector3.forward * joint.z, out var surface, out _)
                    && Mathf.Abs(surface - pad.y) < .13f) pad.y = surface;
#endif
                var turned = yaw * Quaternion.Euler(0, pivot, 0);
                var goal = pad + Vector3.up * clearance + yaw * Unity(ToolMotion.Ankle(height, Local(joint), roll, pivot));
                ReachLimb(Bone(thigh), Bone(shin), foot, goal, frame * Quaternion.Euler(0, knee, 0) * Vector3.forward);
                Turn(footId, turned * rise);
                Turn(toeId, turned);
            }

            private Vector3 Swing(CharacterPartInstance tool, ToolPose pose, float scale, Transform root,
                Quaternion rotation, Vector3 pole, bool split)
            {
                var palm = Palm(tool.Definition) * scale;
                var shaft = rotation * Vector3.forward;
                Vector3 WorldPoint(V3 p) => root.position + root.rotation * Unity(p) * scale;
                var front = WorldPoint(pose.Hand(true));
                var rear = WorldPoint(pose.Hand(false));
                var rearPole = root.rotation * Unity(ToolMotion.ArmPole(pose, false, split));
                var socket = new Vector3(-palm.x, palm.y, palm.z);
                var push = Right.GripRotation(front, shaft, pole, palm);
                var pull = left.GripRotation(rear, shaft, rearPole, socket);
                var a = front - push * palm;
                var b = rear - pull * socket;
                // Extreme body proportions or an obstructed approach can put
                // the cut out of reach. Bring the rigid tool and both hands in together.
                Vector3 correction = Vector3.zero;
                for (int i = 0; i < 2; i++)
                {
                    var u = a + correction - Right.Upper.position;
                    correction += Vector3.ClampMagnitude(u, Right.Length) - u;
                    var v = b + correction - left.Upper.position;
                    correction += Vector3.ClampMagnitude(v, left.Length) - v;
                }
                Right.Reach(a + correction, pole, 1f);
                Right.Hold(push);
                left.Reach(b + correction, rearPole, 1f);
                left.Hold(pull);
                Close(true, tool.Definition.HandleRadius, 1f);
                return correction;
            }

            private void SupportRod(CharacterPartInstance tool, Transform root, ToolPose pose, float scale)
            {
                var part = tool.Definition;
                var centre = tool.transform.TransformPoint(part.SupportPoint);
                var pole = root.rotation * new Vector3(-1, -.8f, -.5f);
                var socket = new Vector3(-(.024f + part.HandleRadius), .0571f, .002f) * scale;
                var hold = left.SingleGrip(centre, tool.transform.up, pole, socket, root);
                float join = pose.Support;
                var ready = Unity(pose.OffHand);
                var goal = centre - hold * socket;
                var guard = Quaternion.LookRotation(new Vector3(0, 1, .5f), new Vector3(-1, 0, -.7f));
                left.Reach(Vector3.Lerp(root.position + root.rotation * ready * scale, goal, join), pole, 1);
                left.Hold(Quaternion.Slerp(root.rotation * guard, hold, join));
                Close(true, part.HandleRadius, .58f + .42f * join);
            }

            internal void Close(bool isLeft, float radius, float weight)
            {
                float side = isLeft ? -1f : 1f;
                int start = (int)(isLeft ? Joint.LeftThumbProximal : Joint.RightThumbProximal);
                float narrow = Mathf.InverseLerp(.021f, .012f, radius);
                void Set(int i, Quaternion turn)
                {
                    var bone = bones[start + i];
                    if (bone != null) bone.localRotation = Quaternion.Slerp(bone.localRotation, turn, weight);
                }

                // P09 finger bases run along local Y with the thumb on +Z.
                // The thumb opposes the fingers instead of folding into the palm.
                var thumb = new Quaternion(.38938f, -.14799f * side, -.21669f * side, .88291f);
                Vector3 first = new Vector3(.84f * side, .33f, .43f).normalized;
                thumb = Quaternion.FromToRotation(thumb * Vector3.up, first) * thumb;
                Set(0, thumb);
                var second = Quaternion.FromToRotation(first, new Vector3(.8f * side, .41f, -.44f)) * thumb;
                Set(1, Quaternion.Inverse(thumb) * second);
                Set(2, Quaternion.Inverse(second) * Quaternion.FromToRotation(second * Vector3.up,
                    new Vector3(.39f * side, .64f, -.66f)) * second);
                for (int finger = 1; finger <= 4; finger++)
                {
                    float curl = (finger == 4 ? 53f : finger == 3 ? 58f : 60f) + 12f * narrow;
                    Set(3 * finger, Quaternion.AngleAxis(-side * curl, Vector3.forward) *
                        Quaternion.AngleAxis(-side * 90f, Vector3.up));
                    Set(3 * finger + 1, Quaternion.AngleAxis(-62f - 12f * narrow, Vector3.right));
                    Set(3 * finger + 2, Quaternion.AngleAxis(-48f - 12f * narrow, Vector3.right));
                }
            }
        }
    }
}
