using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    // Continue the dark rim, gold keyline and cream fill of the sliced panel.
    internal sealed class SpeechTail : MaskableGraphic
    {
        private float lean;

        internal void PointAt(float dx, float width)
        {
            var inset = Mathf.Max(0f, width * .5f - 30f);
            var center = Mathf.Clamp(dx, -inset, inset);
            rectTransform.anchoredPosition = new Vector2(center, 6f);
            float next = Mathf.Clamp(dx - center, -12f, 12f);
            if (Mathf.Approximately(lean, next)) return;
            lean = next;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Wedge(12f, 18f, new Color32(23, 48, 51, 255));
            Wedge(10f, 15f, new Color32(255, 245, 225, 255));
            Wedge(9f, 13f, new Color32(239, 194, 132, 255));
            Wedge(8f, 11.5f, new Color32(255, 241, 219, 255));

            void Wedge(float half, float length, Color32 tint)
            {
                int start = mesh.currentVertCount;
                mesh.AddVert(new Vector2(-half, 0), tint, Vector2.zero);
                mesh.AddVert(new Vector2(half, 0), tint, Vector2.zero);
                mesh.AddVert(new Vector2(lean * (length / 18f), -length), tint, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2);
            }
        }
    }
}
