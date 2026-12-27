using UnityEngine;

namespace Workerborn
{
    // Keep the shoulders and hem closed. Each wrist can part the two edges
    // cut into its side of the cloak independently in the body rest frame.
    [DefaultExecutionOrder(600)]
    internal sealed class CloakVents : MonoBehaviour
    {
        private const string Left = "WB.Vent.L", Right = "WB.Vent.R";
        [SerializeField] private SkinnedMeshRenderer garment;
        [SerializeField] private Transform chest, leftHand, rightHand;
        private Matrix4x4 rest;
        private Mesh observed;
        private int leftIndex, rightIndex;

        private static float Ease(float from, float to, float value) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, value));

        internal static void AddShapes(Mesh mesh)
        {
            var vertices = mesh.vertices;
            var delta = new Vector3[vertices.Length];
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < delta.Length; i++)
                {
                    var p = vertices[i];
                    float nearArm = Ease(.115f, .207f, side * p.x) * Ease(.16f, 0, Mathf.Abs(p.z));
                    float opening = Ease(.705f, .873f, p.y) * Ease(1.25f, 1.102f, p.y) * nearArm;
                    // The upper arm lifts the shoulder facing out and up as
                    // the two edges of the slit part below it.
                    float shoulder = Ease(1.03f, 1.155f, p.y) * Ease(1.293f, 1.208f, p.y) * nearArm;
                    delta[i] = new Vector3(side * (.029f * shoulder - .027f * opening),
                        .01f * opening + .037f * shoulder, Mathf.Sign(p.z) * .077f * opening);
                }
                mesh.AddBlendShapeFrame(side < 0 ? Left : Right, 100, delta, null, null);
            }
        }

        internal void Bind(SkinnedMeshRenderer skin, Transform spine, Transform left, Transform right)
        {
            garment = skin;
            chest = spine;
            leftHand = left;
            rightHand = right;
            LateUpdate();
        }

        private void LateUpdate()
        {
            if (garment == null || !garment.enabled || chest == null || leftHand == null || rightHand == null) return;
            var mesh = garment.sharedMesh;
            if (mesh == null) return;
            if (mesh != observed)
            {
                var library = P09AppearanceLibrary.Shared;
                if (library == null || !library.TryRestBone("Chest", out rest)) return;
                observed = mesh;
                leftIndex = mesh.GetBlendShapeIndex(Left);
                rightIndex = mesh.GetBlendShapeIndex(Right);
            }
            var frame = rest * chest.worldToLocalMatrix;
            Open(leftIndex, frame.MultiplyPoint3x4(leftHand.position));
            Open(rightIndex, frame.MultiplyPoint3x4(rightHand.position));
        }

        private void Open(int index, Vector3 wrist)
        {
            if (index < 0) return;
            float weight = 100 * Mathf.Max(Ease(.255f, .311f, Mathf.Abs(wrist.x)),
                Ease(.098f, .192f, Mathf.Abs(wrist.z)));
            if (Mathf.Abs(garment.GetBlendShapeWeight(index) - weight) > .05f)
                garment.SetBlendShapeWeight(index, weight);
        }
    }
}
