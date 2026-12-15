#if !UNITY_SERVER
using UnityEngine;

namespace Workerborn
{
    public sealed partial class CharacterDeformation
    {
        private struct Sole
        {
            internal Transform Foot, Toes;
            internal Vector3 HeelOffset, ToeOffset;
            internal Vector3 PreviousHeel, PreviousToe;
            internal float HalfLength;
            internal Vector3 Heel => Foot.TransformPoint(HeelOffset);
            internal Vector3 Toe => Toes.TransformPoint(ToeOffset);
        }

        private Sole leftSole, rightSole;
        private HarvestWorker footingWorker;
        private CharacterActor footingActor;
        private WorkerMotion footingMotion;
        private FootSupport support;
        private Vector3 previousFootingOrigin;
        private bool hasFootingOrigin;
        private FootContact leftContact, rightContact;
        private float sink, trailSeconds;
        private bool snowCover;
        private FootingSurface surface;
        private Vector3 surfaceSample;

        private void BindSoles()
        {
            // The kit combines boots and trousers in the visible leg mesh.
            bool boots = visible.Exists(b => b.Renderer != null && b.Renderer.name.EndsWith("_Armor_004_Leg",
                System.StringComparison.Ordinal));
            leftSole = BindSole(leftFoot, HumanBone(HumanBodyBones.LeftToes), boots);
            rightSole = BindSole(rightFoot, HumanBone(HumanBodyBones.RightToes), boots);
            ResetContacts();
        }

        private Sole BindSole(Transform foot, Transform toes, bool boots)
        {
            if (library == null || foot == null || !library.TryRestBone(foot.name, out var ankle))
                return default;
            if (toes == null || !library.TryRestBone(toes.name, out var toe))
            {
                toes = foot;
                toe = ankle;
            }

            // Sample the heel and forefoot pads of the measured P09 soles
            // in their respective bone spaces. The field boots sit lower.
            Vector3 ankleOrigin = ankle.MultiplyPoint3x4(Vector3.zero);
            float heelZ = ankleOrigin.z - (boots ? .028f : .019f);
            float toeZ = ankleOrigin.z + (boots ? .129f : .117f);
            float soleY = boots ? .001f : .015f;
            return new Sole
            {
                Foot = foot,
                Toes = toes,
                HalfLength = (toeZ - heelZ) * .5f,
                HeelOffset = ankle.inverse.MultiplyPoint3x4(new Vector3(ankleOrigin.x, soleY, heelZ)),
                ToeOffset = toe.inverse.MultiplyPoint3x4(new Vector3(ankleOrigin.x, soleY, toeZ))
            };
        }

        private void ApplyFooting(float elapsed)
        {
            var village = footingWorker != null ? footingWorker.Village : null;
            bool onStudioFloor = village == null && footingActor != null && footingActor.RenderLayer == 9;
            if (!keepFeetGrounded || animator == null || footingMotion == WorkerMotion.Work ||
                footingWorker != null && !footingWorker.HasGroundedTravel)
            {
                ResetFooting();
                return;
            }

            Vector3 origin = village != null ? footingWorker.StandingPosition :
                onStudioFloor ? footingActor.transform.position : transform.position;
            float ground = origin.y;
            if (!onStudioFloor && (village == null || !village.TryTerrainFooting(origin, out ground) ||
                Mathf.Abs(origin.y - ground) > .65f))
            {
                ResetFooting();
                return;
            }

            Vector3 moved = origin - previousFootingOrigin;
            moved.y = 0f;
            bool continuous = hasFootingOrigin && moved.sqrMagnitude < 1.8f;
            bool running = footingMotion == WorkerMotion.Run;
            bool traveling = running || footingMotion == WorkerMotion.Walk;
            bool measured = leftSole.Foot != null && rightSole.Foot != null;
            float left = measured ? Mathf.Min(leftSole.Heel.y, leftSole.Toe.y) - origin.y : 0f;
            float right = measured ? Mathf.Min(rightSole.Heel.y, rightSole.Toe.y) - origin.y : 0f;

            // Terrain follows the root immediately, independently of the gait.
            // A lifted foot must never drag the entire skeleton down with it.
            float lift = support.Advance(-Mathf.Min(left, right), traveling, continuous, elapsed);
            float offset = ground - origin.y + lift;
            if (Mathf.Abs(offset) > .8f)
            {
                ResetFooting();
                return;
            }
            if (!onStudioFloor && (!continuous || (surfaceSample - origin).sqrMagnitude > .16f ||
                snowCover != village.HasSnowCover))
            {
                snowCover = village.HasSnowCover;
                surfaceSample = origin;
                surface = village.FootingAt(origin);
            }
            // Lower only the animated body. The nav agent and its footing
            // reference stay on the original terrain, even while stationary.
            float depth = onStudioFloor ? 0f : FootContact.Depth(surface);
            sink = continuous ? Mathf.MoveTowards(sink, depth, .32f * elapsed) : depth;
            // Settle the contact pad one millimetre into the ground so a
            // flat stance has a crossing despite animation sampling noise.
            Vector3 adjustment = Vector3.up * (offset - sink - (traveling ? .001f : 0f));
            var parent = animator.transform.parent;
            Change(animator.transform, parent != null ? parent.InverseTransformVector(adjustment) : adjustment, Vector3.one);
            previousFootingOrigin = origin;
            hasFootingOrigin = true;

            if (!continuous || !traveling || onStudioFloor || !measured)
            {
                ResetContacts();
                return;
            }
            // The animator transform already includes this frame's lift.
            // Sample each real sole at both ends against the local slope.
            CheckSole(village, ref leftSole, ref leftContact, true);
            CheckSole(village, ref rightSole, ref rightContact, false);
        }

        private void CheckSole(VillagePrototype village, ref Sole foot, ref FootContact contact, bool left)
        {
            Vector3 heel = foot.Heel, toe = foot.Toe;
            if (!village.TryTerrainFooting(heel, out float rear) || !village.TryTerrainFooting(toe, out float front))
            {
                contact = default;
                return;
            }
            if (contact.Land(heel.y - rear, toe.y - front, Time.time))
            {
                // Interpolate back to the instant of contact. Anchor the
                // whole sole on the pad that touched, even with a raised toe.
                var heelAtHit = Vector3.Lerp(foot.PreviousHeel, heel, contact.Fraction);
                var toeAtHit = Vector3.Lerp(foot.PreviousToe, toe, contact.Fraction);
                Vector3 forward = Vector3.ProjectOnPlane(toeAtHit - heelAtHit, Vector3.up).normalized;
                Vector3 hit = contact.HeelFirst ? heelAtHit : toeAtHit;
                float sign = contact.HeelFirst ? 1f : -1f;
                Vector3 center = hit + forward * (sign * foot.HalfLength * HeightFactor);
                village.LeaveFootprint(center, forward, HeightFactor, left, village.FootingAt(hit),
                    GetInstanceID(), trailSeconds);
            }
            foot.PreviousHeel = heel;
            foot.PreviousToe = toe;
        }

        private void ResetContacts()
        {
            leftContact = rightContact = default;
        }

        internal struct FootSupport
        {
            private float soleLift, stanceLift, lowestContactLift, stanceTime;

            internal float Advance(float sample, bool traveling, bool continuous, float elapsed)
            {
                if (!continuous || !traveling)
                {
                    stanceTime = 0f;
                    lowestContactLift = float.NegativeInfinity;
                    if (!continuous)
                        soleLift = traveling ? Mathf.Clamp(sample, -.035f, .035f) : sample;
                    else
                        soleLift = Mathf.Lerp(soleLift, sample, 1f - Mathf.Exp(-elapsed * 6f));
                    stanceLift = soleLift;
                }
                if (traveling)
                {
                    // Calibrate from the lowest contact over a stride, never
                    // from an individual airborne pose or from the previous offset.
                    lowestContactLift = Mathf.Max(lowestContactLift, sample);
                    stanceTime += elapsed;
                    if (stanceTime >= .55f)
                    {
                        stanceLift = lowestContactLift;
                        stanceTime = 0f;
                        lowestContactLift = float.NegativeInfinity;
                    }
                    soleLift = Mathf.MoveTowards(soleLift, stanceLift, .055f * elapsed);
                }
                return soleLift;
            }
        }

        private void ResetFooting()
        {
            hasFootingOrigin = false;
            sink = 0f;
            ResetContacts();
        }
    }
}
#endif
