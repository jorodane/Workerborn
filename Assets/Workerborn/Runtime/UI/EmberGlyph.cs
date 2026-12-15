using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    internal sealed class EmberGlyph : MaskableGraphic
    {
        // Single, colourable silhouette for both the cold and live threshold.
        private static readonly Vector2[] Edge = {
            new(.5f, .03f), new(.26f, .08f), new(.13f, .28f), new(.18f, .58f),
            new(.31f, .43f), new(.45f, .73f), new(.42f, .98f), new(.68f, .74f),
            new(.73f, .48f), new(.84f, .64f), new(.9f, .32f), new(.78f, .11f)
        };

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            Draw(1, color);
            Draw(.52f, Color.Lerp(color, Color.white, .65f));

            void Draw(float scale, Color tint)
            {
                int start = mesh.currentVertCount;
                Add(.5f, .28f);
                foreach (var v in Edge)
                    Add(.5f + (v.x - .5f) * scale, v.y * scale);
                for (int i = 0; i < Edge.Length; ++i)
                    mesh.AddTriangle(start, start + i + 1, start + (i + 1) % Edge.Length + 1);

                void Add(float x, float y) =>
                    mesh.AddVert(new Vector3(rect.x + x * rect.width, rect.y + y * rect.height), tint, Vector2.zero);
            }
        }
    }
}
