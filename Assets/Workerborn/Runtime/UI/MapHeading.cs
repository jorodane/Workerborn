using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    internal sealed class MapHeading : MaskableGraphic
    {
        private Vector2 facing = Vector2.up, view = Vector2.up;
        private float radius, halfAngle;
        internal void Orient(Vector2 character, Vector2 camera, float size, float angle)
        {
            character.Normalize();
            camera.Normalize();
            if (camera == Vector2.zero) camera = view;
            if (character == facing && camera == view && Mathf.Approximately(size, radius) &&
                Mathf.Approximately(halfAngle, angle)) return;
            facing = character;
            view = camera;
            radius = size;
            halfAngle = angle;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Vector2 center = rectTransform.rect.center;
            const int segments = 32;
            var side = new Vector2(view.y, -view.x);
            mesh.AddVert(center, new Color(.76f, .96f, 1f, .72f), Vector2.zero);
            for (int i = 0; i <= segments; i++)
            {
                float a = Mathf.Lerp(-halfAngle, halfAngle, i / (float)segments);
                mesh.AddVert(center + (view * Mathf.Cos(a) + side * Mathf.Sin(a)) * radius,
                    new Color(.55f, .88f, 1f, 0), Vector2.zero);
                if (i > 0) mesh.AddTriangle(0, i, i + 1);
            }
            DrawMarker(1.18f, new Color(.08f, .19f, .3f));
            DrawMarker(1f, Color.white);
            DrawMarker(.78f, new Color(.12f, .54f, .94f));

            void DrawMarker(float scale, Color tint)
            {
                int start = mesh.currentVertCount;
                mesh.AddVert(center, tint, Vector2.zero);
                var lateral = new Vector2(facing.y, -facing.x);
                for (int i = 0; i < segments; i++)
                {
                    float a = 2f * Mathf.PI * i / segments;
                    float z = Mathf.Cos(a);
                    float tip = Mathf.Pow(Mathf.Max(0, z), 8f);
                    Vector2 offset = lateral * (6.5f * Mathf.Sin(a) * (1 - .52f * z)) + facing * (7f * z + 6f * tip);
                    mesh.AddVert(center + offset * scale, tint, Vector2.zero);
                    mesh.AddTriangle(start, start + i + 1, start + (i + 1) % segments + 1);
                }
            }
        }
    }
}
