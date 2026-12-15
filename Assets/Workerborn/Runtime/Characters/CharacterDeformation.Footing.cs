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
            leftSole = BindSole(leftFoot, HumanBone(HumanBodyBones.LeftToes));
            rightSole = BindSole(rightFoot, HumanBone(HumanBodyBones.RightToes));
        }

        private Sole BindSole(Transform foot, Transform toes)
        {
            if (library == null || foot == null || !library.TryRestBone(foot.name, out var ankle))
                return default;
            if (toes == null || !library.TryRestBone(toes.name, out var toe))
            {
                toes = foot;
                toe = ankle;
            }

            // The bare P09 feet share these sole heights and lengths in
            // their measured bind pose. Retain separate heel and toe
            // samples so a sloping ground plane and a rolling foot agree.
            Vector3 ankleOrigin = ankle.MultiplyPoint3x4(Vector3.zero);
            return new Sole
            {
                Foot = foot,
                Toes = toes,
                HeelOffset = ankle.inverse.MultiplyPoint3x4(new Vector3(ankleOrigin.x, .015f, ankleOrigin.z - .019f)),
                ToeOffset = toe.inverse.MultiplyPoint3x4(new Vector3(ankleOrigin.x, .015f, ankleOrigin.z + .117f))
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
            Vector3 adjustment = Vector3.up * (offset - sink);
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
            CheckSole(village, leftSole, ref leftContact, true);
            CheckSole(village, rightSole, ref rightContact, false);
        }

        private void CheckSole(VillagePrototype village, Sole foot, ref FootContact contact, bool left)
        {
            Vector3 heel = foot.Heel, toe = foot.Toe;
            if (!village.TryTerrainFooting(heel, out float rear) || !village.TryTerrainFooting(toe, out float front))
            {
                contact = default;
                return;
            }
            float now = Time.time;
            // Measure pressure from the compressed surface. Otherwise an
            // ankle inside powder would never clear the release threshold.
            if (!contact.Land(heel.y - rear + sink, toe.y - front + sink, now))
                return;
            Vector3 center = (heel + toe) * .5f;
            village.LeaveFootprint(center, toe - heel, HeightFactor, left, village.FootingAt(center),
                GetInstanceID(), trailSeconds);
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
