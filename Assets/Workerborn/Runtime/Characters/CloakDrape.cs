using UnityEngine;

namespace Workerborn
{
    // All tailored capes share the same contact rules. Only wraparound
    // panels need the extra arc that carries their leading edge past the hand.
    [DefaultExecutionOrder(600)]
    internal sealed class CloakDrape : MonoBehaviour
    {
        [SerializeField] private SkinnedMeshRenderer garment;
        [SerializeField] private Transform chest, leftHand, rightHand, leftElbow, rightElbow;
        [SerializeField] private Transform leftKnee, rightKnee;
        [SerializeField] private bool wrapped;
        private int releaseLeft, releaseRight;
        private Matrix4x4 rest;
        private Mesh observed;
        private Arm leftArm, rightArm;

        private static float Ease(float from, float to, float value) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, value));

        internal const float Gather = 24f;
        private const float OverHand = 41f, OverFingers = 53f;
        internal const float Parted = 58f, Shoulder = 85f;

        private enum Fold { Press, Trail, Turn, Sweep, Stride }
        private static string Channel(Fold fold, int side) => $"WB.{fold}.{(side < 0 ? "L" : "R")}";

        // Limit the pressure to the cloth around this elbow. The chest,
        // centre-back seam, opposite side and unsupported hem stay at rest.
        private static Vector3 Displace(Vector3 p, int side, Fold fold, bool wrapped, bool panel, float weight)
        {
            float x = side * p.x;
            if (fold == Fold.Stride)
            {
                // A thigh can push the back out, but the advancing knee
                // should not pull a free train between the legs. Cancel
                // most of that forward travel before skinning. Feather the
                // correction across the centre and clear the trailing boot.
                float free = Ease(-.064f, .125f, x);
                float hang = Ease(.90f, .55f, p.y) * Ease(-.052f, -.124f, p.z);
                float length = Mathf.Max(0, .89f - p.y);
                float hem = .034f * Ease(.625f, .422f, p.y);
                return p + new Vector3(0, .093f * length * free, -.39f * length * free - hem) * hang;
            }
            if (fold == Fold.Sweep && wrapped) return Sweep(p, side, weight, panel);
            if (fold == Fold.Turn && wrapped)
            {
                if (!panel) return p;
                float angle = Mathf.Atan2(x, p.z * 1.7f);
                // The bindings straddle the centre-back seam. Guard the
                // signed angle wrap at -pi on the other side of that seam.
                if (angle < -.8f) return p;
                float travel = Ease(1.242f, .953f, p.y) * Ease(2.78f, .26f, angle);
                float tip = Ease(1.02f, .605f, p.y);
                // Carry the edging around the wrist before tucking it
                // behind the forearm. A straight chord goes through it.
                if (weight < 100f)
                    return p + new Vector3(.016f * side, .023f, -.205f) * travel;
                float tuck = (.164f + .076f * tip) * (.53f + .47f * Ease(.023f, .655f, angle));
                return p + new Vector3(-side * tuck, .021f + .079f * tip,
                    -.254f - .099f * tip) * travel;
            }
            if (x <= .05f || p.y >= 1.245f) return p;

            float drop = Ease(1.21f, 1.10f, p.y);
            float edge = Ease(.05f, .194f, x);
            float rear = Ease(.036f, -.085f, p.z);
            float flank = Ease(.132f, .211f, x) * Ease(.159f, .048f, Mathf.Abs(p.z));
            // The open cuts are already skinned to the upper arm. Let the
            // lower rim yield, without moving the shoulder a second time.
            float ease = wrapped ? 1f : Ease(1.198f, 1.04f, p.y) * (.24f + .76f * Ease(1.105f, .936f, p.y));
            if (fold == Fold.Press)
            {
                float shoulder = wrapped ? Ease(1.245f, 1.126f, p.y) : drop;
                float push = flank * shoulder * ease * Ease(.50f, .86f, p.y);
                return p + new Vector3(side * .106f, .012f, 0) * push;
            }
            if (fold == Fold.Trail)
            {
                float press = rear * edge * drop * ease * Ease(.42f, .816f, p.y);
                return p + new Vector3(side * .056f, .007f, -.107f) * press;
            }

            // A turning forearm rolls the free fabric up and away. Raise
            // the hem less than the supported fold so the tips hang down.
            float lift = (.28f + .72f * Ease(.5f, .946f, p.y)) * drop;
            if (fold == Fold.Turn)
            {
                float roll = edge * rear * (.17f + .83f * Ease(1.129f, .922f, p.y));
                return p + new Vector3(-side * .011f, .072f, -.135f) * (roll * lift);
            }
            return p + new Vector3(side * .032f, .033f, -.019f) * (flank * lift);
        }

        private static Vector3 Sweep(Vector3 p, int side, float frame, bool panel)
        {
            float x = side * p.x;
            bool high = frame > Parted;
            // The short shoulder roll has a smaller arc than the main sweep.
            if (!panel)
            {
                if (p.y < 1.03f) return p;
                if (!high) return p;
                float lift = Ease(.109f, .218f, x) * Ease(1.359f, 1.188f, p.y);
                return p + new Vector3(side * .016f, frame > Shoulder ? .131f : .099f, 0) * lift;
            }

            const float aspect = 1.7f;
            float angle = Mathf.Atan2(x, p.z * aspect);
            if (p.y >= 1.235f || angle >= 2.78f || angle < -.8f) return p;
            float drop = Ease(1.235f, high ? 1.065f : 1.014f, p.y);
            float hem = Ease(1f, .52f, p.y);
            float flank = Ease(.21f, 1.28f, angle) * Ease(2.71f, 1.76f, angle);
            if (frame == Gather)
            {
                float press = Ease(1.212f, 1.115f, p.y);
                float slack = Ease(1.23f, 1.064f, p.y) * (.071f - .044f * hem);
                float fingers = .098f * Ease(1.055f, .89f, p.y) * Ease(.12f, .765f, angle);
                return p + new Vector3(side * slack, .013f, fingers) * flank
                    * press * Ease(.535f, .775f, p.y) * Ease(2.37f, 1.26f, angle);
            }
            // Sweep around the oval section rather than translating a flat
            // flap. Retain the weight of the hem below the elbow.
            if (frame == OverFingers)
            {
                float t = Mathf.InverseLerp(OverHand, Parted, frame);
                var a = Sweep(p, side, OverHand, true);
                var b = Sweep(p, side, Parted, true);
                float slack = Ease(.575f, .737f, p.y) * Ease(.983f, .839f, p.y) * Ease(1.85f, .52f, angle);
                return a + (b - a) * t + new Vector3(side * .084f, .008f, 0) * slack;
            }
            float free = Mathf.Clamp01(1f - angle / 2.78f);
            float pull = drop * free;
            bool over = frame == OverHand;
            // Ease the edge out past the knuckles before bringing it
            // behind the wrist. Leave the centre back free of this pull.
            float turn = (over ? .929f : high ? 1.63f : 1.52f - .65f * hem) * pull;
            float c = Mathf.Cos(turn), s = Mathf.Sin(turn);
            float sweep = x * c + aspect * p.z * s;
            float trail = p.z * c - x / aspect * s;
            float wing = (over ? .145f : high ? .179f : .067f) + .025f * hem;
            float rise = (high ? .19f : .026f) + (high ? .054f : .044f) * hem;
            float shoulder = high ? .071f * flank * Ease(1.32f, 1.19f, p.y) * Ease(.59f, 1.045f, p.y) : 0;
            float width = sweep + wing * pull;
            // Past the supporting arm the free edge turns down under
            // its own weight, without raising the clasp or the spine.
            float fall = high ? .134f * Ease(.265f, .453f, width) * Ease(.69f, 1.064f, p.y) : 0;
            // When the arm is level the sleeve supports the fabric
            // farther out along the forearm.
            float supportHeight = frame > Shoulder ? .125f * Ease(.129f, .375f, width)
                * Ease(.78f, 1.073f, p.y) * Ease(1.3f, 1.2f, p.y) : 0;
            return new Vector3(side * width, p.y + rise * pull + shoulder - fall + supportHeight,
                trail + (over ? .15f : .077f * hem - .106f) * pull);
        }

        internal static void AddShapes(Mesh mesh, Vector2Int ends)
        {
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var delta = new Vector3[vertices.Length];
            var normalDelta = new Vector3[vertices.Length];
            bool wrapped = ends.y > 0;
            bool train = !wrapped && System.Array.Exists(vertices, v => v.y < .70f && v.z < -.08f);
            void Frame(int side, Fold fold, float weight = 100f)
            {
                System.Array.Clear(delta, 0, delta.Length);
                System.Array.Clear(normalDelta, 0, normalDelta.Length);
                for (int i = 0; i < vertices.Length; i++)
                {
                    bool panel = i < ends.y;
                    if (panel && (i < ends.x) != (side > 0)) continue;
                    Vector3 Bend(Vector3 v) => Displace(v, side, fold, wrapped, panel, weight);
                    var p = vertices[i];
                    var q = Bend(p);
                    delta[i] = q - p;
                    if (delta[i].sqrMagnitude < 1e-12f) continue;
                    // Transform the smoothed normal along with the folds and braid.
                    const float step = .0001f;
                    var dx = Bend(p + Vector3.right * step) - q;
                    var dy = Bend(p + Vector3.up * step) - q;
                    var dz = Bend(p + Vector3.forward * step) - q;
                    var n = normals[i];
                    var bent = Vector3.Cross(dy, dz) * n.x + Vector3.Cross(dz, dx) * n.y
                        + Vector3.Cross(dx, dy) * n.z;
                    normalDelta[i] = (bent * (1f / (step * step))).normalized - n;
                }
                mesh.AddBlendShapeFrame(Channel(fold, side), weight, delta, normalDelta, null);
            }
            foreach (int side in new[] { 1, -1 })
            {
                Frame(side, Fold.Press);
                Frame(side, Fold.Trail);
                if (wrapped) Frame(side, Fold.Turn, 62f);
                Frame(side, Fold.Turn);
                if (wrapped)
                {
                    Frame(side, Fold.Sweep, Gather);
                    Frame(side, Fold.Sweep, OverHand);
                    Frame(side, Fold.Sweep, OverFingers);
                    Frame(side, Fold.Sweep, Parted);
                    Frame(side, Fold.Sweep, Shoulder);
                }
                Frame(side, Fold.Sweep);
                if (train) Frame(side, Fold.Stride);
            }
        }

        private struct Arm
        {
            private readonly int side, press, trail, turn, sweep;
            private CloakContact.Motion motion;

            internal Arm(Mesh mesh, int side)
            {
                this.side = side;
                press = mesh.GetBlendShapeIndex(Channel(Fold.Press, side));
                trail = mesh.GetBlendShapeIndex(Channel(Fold.Trail, side));
                turn = mesh.GetBlendShapeIndex(Channel(Fold.Turn, side));
                sweep = mesh.GetBlendShapeIndex(Channel(Fold.Sweep, side));
                motion = default;
            }

            internal void Apply(SkinnedMeshRenderer skin, Vector3 elbow, Vector3 wrist, bool wrapped, float dt)
            {
                var contact = motion.Step(CloakContact.ForArm(side, elbow, wrist, wrapped), dt);
                Set(press, contact.Side);
                Set(trail, contact.Back);
                Set(turn, contact.Turn);
                Set(sweep, contact.Sweep);

                void Set(int index, float amount)
                {
                    float weight = 100f * amount;
                    if (index >= 0 && Mathf.Abs(skin.GetBlendShapeWeight(index) - weight) > .01f)
                        skin.SetBlendShapeWeight(index, weight);
                }
            }
        }

        internal void Bind(SkinnedMeshRenderer skin, Transform spine, Transform left, Transform right,
            Transform elbowL, Transform elbowR, Transform kneeL, Transform kneeR, bool wrapped)
        {
            garment = skin;
            this.wrapped = wrapped;
            chest = spine;
            leftHand = left;
            rightHand = right;
            leftElbow = elbowL;
            rightElbow = elbowR;
            leftKnee = kneeL;
            rightKnee = kneeR;
            LateUpdate();
        }

        // Equip and preview changes start in the current pose, without
        // the previous wearer's falling folds.
        private void OnDisable() => observed = null;

        private void LateUpdate()
        {
            if (garment == null || !garment.enabled || chest == null || leftHand == null ||
                rightHand == null || leftElbow == null || rightElbow == null) return;
            var mesh = garment.sharedMesh;
            if (mesh == null) return;
            if (mesh != observed)
            {
                var library = P09AppearanceLibrary.Shared;
                if (library == null || !library.TryRestBone("Chest", out rest)) return;
                observed = mesh;
                leftArm = new Arm(mesh, -1);
                rightArm = new Arm(mesh, 1);
                releaseLeft = mesh.GetBlendShapeIndex(Channel(Fold.Stride, -1));
                releaseRight = mesh.GetBlendShapeIndex(Channel(Fold.Stride, 1));
            }
            var frame = rest * chest.worldToLocalMatrix;
            float dt = Application.isPlaying ? Time.deltaTime : 1f;
            leftArm.Apply(garment, frame.MultiplyPoint3x4(leftElbow.position),
                frame.MultiplyPoint3x4(leftHand.position), wrapped, dt);
            rightArm.Apply(garment, frame.MultiplyPoint3x4(rightElbow.position),
                frame.MultiplyPoint3x4(rightHand.position), wrapped, dt);
            if (releaseLeft < 0 || releaseRight < 0 || leftKnee == null || rightKnee == null) return;
            // Measure in hip space so turning, scale and walking in place
            // all give the same signed stride. Both folds relax at rest.
            var hips = garment.rootBone;
            if (hips == null) return;
            float step = hips.InverseTransformVector(leftKnee.position - rightKnee.position).z;
            SetStride(releaseLeft, step);
            SetStride(releaseRight, -step);

            void SetStride(int index, float distance)
            {
                float value = 100f * Mathf.Clamp01(distance / .28f);
                if (Mathf.Abs(garment.GetBlendShapeWeight(index) - value) > .01f)
                    garment.SetBlendShapeWeight(index, value);
            }
        }
    }
}
