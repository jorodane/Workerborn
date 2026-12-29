using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Workerborn
{
    public sealed partial class WorkerAnimation
    {
        private AnimationScriptPlayable bedRestPlayable;
        private VillageBed restBed;
        internal VillageBed CurrentBed => RestPose is WorkerRestPose.LieDown or WorkerRestPose.Wake ? restBed : null;
        private bool hadBedContacts;

        private Playable BindBedRest(Playable source)
        {
            restBed = null;
            hadBedContacts = false;
            bedRestPlayable = default;
            if (!humanoid || rig.GetBoneTransform(HumanBodyBones.Hips) is not Transform hips)
                return source;
            var job = new BedContacts
            {
                Floor = rig.BindSceneTransform(transform),
                Hips = rig.BindStreamTransform(hips),
                Scale = rig.humanScale
            };
            bedRestPlayable = AnimationScriptPlayable.Create(graph, job, 1);
            graph.Connect(source, 0, bedRestPlayable, 0);
            bedRestPlayable.SetInputWeight(0, 1f);
            return bedRestPlayable;
        }

        internal void SetBedRest(VillageBed bed, WorkerRestPose pose, AnimationClip clip, float progress = 0f)
        {
            restBed = clip != null && clip.isHumanMotion ? bed : null;
            SetRestPose(pose, clip, progress);
            UpdateBedRest();
        }

        private void UpdateBedRest()
        {
            bool active = restBed != null && RestPose is WorkerRestPose.LieDown or WorkerRestPose.Wake;
            if (!bedRestPlayable.IsValid() || !active && !hadBedContacts)
                return;
            hadBedContacts = active;
            var job = bedRestPlayable.GetJobData<BedContacts>();
            job.Phase = 0f;
            if (active)
            {
                job.Seat = restBed.SeatEdge.position;
                job.Mattress = restBed.Pose.position;
                job.MattressRotation = restBed.Pose.rotation;
                job.Phase = RestPose == WorkerRestPose.Wake ? 1f - RestProgress : RestProgress;
            }
            bedRestPlayable.SetJobData(job);
        }

        private struct BedContacts : IAnimationJob
        {
            public TransformSceneHandle Floor;
            public TransformStreamHandle Hips;
            public Vector3 Seat, Mattress;
            public Quaternion MattressRotation;
            public float Phase, Scale;

            public void ProcessRootMotion(AnimationStream stream) { }

            public void ProcessAnimation(AnimationStream stream)
            {
                if (Phase <= 0f || !stream.isHumanStream || !Floor.IsValid(stream) || !Hips.IsValid(stream))
                    return;
                var human = stream.AsHuman();
                Vector3 floor = Floor.GetPosition(stream);
                Quaternion facing = Floor.GetRotation(stream);
                Quaternion local = Quaternion.Inverse(facing);
                Quaternion bedTurn = MattressRotation * local;
                var left = AvatarIKGoal.LeftFoot;
                var right = AvatarIKGoal.RightFoot;
                Vector3 leftFoot = human.GetGoalPositionFromPose(left);
                Vector3 rightFoot = human.GetGoalPositionFromPose(right);
                Quaternion leftRotation = human.GetGoalRotationFromPose(left);
                Quaternion rightRotation = human.GetGoalRotationFromPose(right);

                // Sit on the edge before turning and swinging the legs onto the mattress.
                float sit = PhaseWeight(.13f, .53f);
                float turn = PhaseWeight(.48f, .90f);
                Quaternion rotation = Quaternion.Slerp(Quaternion.identity, bedTurn, turn);
                Vector3 hips = Hips.GetPosition(stream);
                Vector3 edgeHips = Vector3.Lerp(hips, Seat + Vector3.up * (.14f * Scale), sit);
                Vector3 lyingHips = Mattress + bedTurn * (hips - floor);
                Vector3 alignedHips = Vector3.Lerp(edgeHips, lyingHips, turn);
                human.bodyPosition = alignedHips + rotation * (human.bodyPosition - hips);
                human.bodyRotation = rotation * human.bodyRotation;

                bool rightFirst = Vector3.Dot(facing * Vector3.right, MattressRotation * Vector3.forward) > 0f;
                PlaceFoot(human, left, leftFoot, leftRotation, floor, facing, local, bedTurn, !rightFirst);
                PlaceFoot(human, right, rightFoot, rightRotation, floor, facing, local, bedTurn, rightFirst);
                human.SolveIK();
            }

            private void PlaceFoot(AnimationHumanStream human, AvatarIKGoal goal, Vector3 original, Quaternion rotation,
                Vector3 floor, Quaternion facing, Quaternion local, Quaternion bedTurn, bool first)
            {
                Vector3 floorFoot = local * (original - floor);
                // Use the ground clip's step timing to plant the feet closer to the sitting edge.
                float step = Mathf.InverseLerp(.08f * Scale, .37f * Scale, floorFoot.z);
                floorFoot.z = Mathf.Lerp(Mathf.Clamp(floorFoot.z, -.09f * Scale, .06f * Scale), -.12f * Scale, step);
                float lift = first ? PhaseWeight(.49f, .90f) : PhaseWeight(.56f, .97f);
                Vector3 ground = floor + facing * floorFoot;
                Vector3 onBed = Mattress + bedTurn * (original - floor);
                Vector3 point = Vector3.Lerp(ground, onBed, lift) + Vector3.up * (Mathf.Sin(lift * Mathf.PI) * .42f * Scale);
                human.SetGoalPosition(goal, point);
                human.SetGoalRotation(goal, Quaternion.Slerp(rotation, bedTurn * rotation, lift));
                human.SetGoalWeightPosition(goal, 1f);
                human.SetGoalWeightRotation(goal, 1f);
            }

            private float PhaseWeight(float from, float to) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, Phase));
        }
    }
}
