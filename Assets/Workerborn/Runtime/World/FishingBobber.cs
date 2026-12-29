using UnityEngine;
using V3 = System.Numerics.Vector3;

namespace Workerborn
{
    // Sample the guides after the final arm pose and the bending of the blank.
    [DefaultExecutionOrder(210)]
    public sealed class FishingBobber : MonoBehaviour
    {
        private Vector3 waterPoint, previousTip;
        private float castStartedAt, previousPhase, previousTime, playbackRate;
        private FloatFlight flight;
        private bool released;
        private CharacterPartInstance rod;
        private WorkerAnimation motion;
        private Transform foldedLine, foldedFloat;
        private bool lineWasActive, floatWasActive;
        private LineRenderer line, outerRing, innerRing;
        private const int Segments = 16;
        // From the reel to the penultimate eye. The tip comes from the part.
        private static readonly Vector3[] Guides =
        {
            new(.133f, .272f, 0), new(.095f, .46f, 0), new(.080f, 1.20f, 0),
            new(.067f, 1.99f, 0), new(.054f, 2.69f, 0), new(.044f, 3.23f, 0)
        };
        internal static int TipIndex => Guides.Length;
        internal Vector3 Knot => transform.TransformPoint(Vector3.up * FishingTackle.KnotHeight);
        private float FlightTime => (Time.time - castStartedAt) * playbackRate;
        internal float WetSeconds => released ? FlightTime - flight.Duration : -1f;

        internal void Launch(Vector3 origin, Vector3 destination, CharacterPartInstance tool, WorkerAnimation animation)
        {
            ReleaseRod();
            waterPoint = destination;
            transform.localScale = Vector3.one;
            released = false;
            previousPhase = 0f;
            previousTime = Time.time;
            if (tool != null && tool.Definition.Grip == ToolGrip.Rod)
            {
                rod = tool;
                motion = animation;
                foldedLine = tool.transform.Find("Fishing_Rod_Tier_1_Rope");
                foldedFloat = tool.transform.Find("Fishing_Rod_Tier_1_Float");
                lineWasActive = foldedLine != null && foldedLine.gameObject.activeSelf;
                floatWasActive = foldedFloat != null && foldedFloat.gameObject.activeSelf;
                if (lineWasActive) foldedLine.gameObject.SetActive(false);
                if (floatWasActive) foldedFloat.gameObject.SetActive(false);
                if (line == null)
                {
                    line = MakeLine(gameObject, Guides.Length + Segments + 1, new Color(.79f, .73f, .56f));
                    outerRing = MakeRing();
                    innerRing = MakeRing();
                }
                line.enabled = true;
                previousTip = Tip;
                origin = HangingPoint(previousTip, 0);
            }
            transform.SetPositionAndRotation(origin, Quaternion.identity);
            gameObject.SetActive(true);
            if (rod != null) DrawLine(previousTip, .007f);
        }

        private Vector3 Tip => rod.Guide(rod.Definition.WorkingPoint);
        private Quaternion Facing => motion != null ? motion.transform.rotation : Quaternion.identity;
        private static Vector3 World(V3 p) => new(p.X, p.Y, p.Z);
        private static V3 Point(Vector3 p) => new(p.x, p.y, p.z);
        private Vector3 HangingPoint(Vector3 tip, float phase) =>
            rod != null ? tip + Facing * World(FishingTackle.Leader(phase)) : tip;

        private LineRenderer MakeLine(GameObject owner, int count, Color colour)
        {
            var paint = GetComponentInChildren<MeshRenderer>(true);
            var stroke = owner.AddComponent<LineRenderer>();
            stroke.useWorldSpace = true;
            stroke.widthMultiplier = .003f;
            stroke.generateLightingData = true;
            stroke.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            stroke.positionCount = count;
            if (paint != null) stroke.sharedMaterial = paint.sharedMaterial;
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", colour);
            properties.SetColor("_Color", colour);
            stroke.SetPropertyBlock(properties);
            return stroke;
        }

        private LineRenderer MakeRing()
        {
            var ripple = new GameObject("Landing ripple");
            ripple.transform.SetParent(transform, false);
            var ring = MakeLine(ripple, 48, new Color(.72f, .91f, .95f));
            ring.loop = true;
            ring.enabled = false;
            return ring;
        }

        private void Ripple(LineRenderer ring, float wet)
        {
            float t = wet / .66f;
            ring.enabled = t >= 0f && t < 1f;
            if (!ring.enabled) return;
            float radius = .028f + .393f * t * (2f - t);
            ring.widthMultiplier = .01f * (1f - t);
            for (int i = 0; i < ring.positionCount; i++)
            {
                float a = 2f * Mathf.PI * i / ring.positionCount;
                ring.SetPosition(i, waterPoint + new Vector3(radius * Mathf.Cos(a), .004f, radius * Mathf.Sin(a)));
            }
        }

        private void DrawLine(Vector3 tip, float slack)
        {
            for (int i = 0; i < Guides.Length; i++) line.SetPosition(i, rod.Guide(Guides[i]));
            Vector3 knot = Knot;
            for (int i = 0; i <= Segments; i++)
            {
                float t = i / (float)Segments;
                line.SetPosition(Guides.Length + i, Vector3.Lerp(tip, knot, t) + Vector3.down * (4f * slack * t * (1f - t)));
            }
        }

        private void LateUpdate()
        {
            Vector3 tip = rod != null ? Tip : transform.position;
            if (!released)
            {
                float phase = motion != null ? motion.CastPhase : 1f;
                if (phase < FishingTackle.Release)
                {
                    transform.SetPositionAndRotation(HangingPoint(tip, phase), Facing * Quaternion.Euler(FishingTackle.LeaderTilt(phase), 0, 0));
                    if (rod != null) DrawLine(tip, .007f);
                    previousTip = tip;
                    previousTime = Time.time;
                    previousPhase = phase;
                    return;
                }
                // A render frame can straddle release. Start from the tip at
                // that instant and advance flight for the remainder of the frame.
                float fraction = previousPhase > 0f ? Mathf.InverseLerp(previousPhase, phase, FishingTackle.Release) : 1f;
                var origin = HangingPoint(Vector3.Lerp(previousTip, tip, fraction), FishingTackle.Release);
                flight = new FloatFlight(Point(origin), Point(waterPoint));
                castStartedAt = Mathf.Lerp(previousTime, Time.time, fraction);
                playbackRate = motion != null ? flight.PlaybackRate(motion.TimeToReel) : 1f;
                if (motion != null && previousPhase == 0f)
                    castStartedAt = Time.time - motion.TimeSinceRelease;
                released = true;
            }

            float elapsed = FlightTime;
            float reel = motion != null ? motion.ReelIn : 0f;
            var current = Vector3.Lerp(World(flight.Position(elapsed)), HangingPoint(tip, 0), reel) +
                Vector3.up * (.35f * Mathf.Sin(reel * Mathf.PI));
            transform.SetPositionAndRotation(current, Facing * Quaternion.Euler(flight.Tilt(elapsed) * (1f - reel), 0, 0));
            if (rod == null) return;
            DrawLine(tip, Mathf.Min(.09f, Vector3.Distance(tip, Knot) * .025f) * (1f - reel));
            if (WetSeconds < .8f || outerRing.enabled || innerRing.enabled)
            {
                Ripple(outerRing, WetSeconds);
                Ripple(innerRing, WetSeconds - .095f);
            }
        }

        private void ReleaseRod()
        {
            if (line != null) line.enabled = outerRing.enabled = innerRing.enabled = false;
            if (rod != null) rod.Flex(0);
            if (foldedLine != null) foldedLine.gameObject.SetActive(lineWasActive);
            if (foldedFloat != null) foldedFloat.gameObject.SetActive(floatWasActive);
            foldedLine = foldedFloat = null;
            rod = null;
            motion = null;
        }

        private void OnDisable() => ReleaseRod();
    }
}
