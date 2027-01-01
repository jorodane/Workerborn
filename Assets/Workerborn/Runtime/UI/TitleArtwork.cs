using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    // Draw the title's fine rules and symbols at canvas resolution, independent
    // of font coverage. The veil keeps the clearing visible through the menu.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TitleArtwork : MaskableGraphic
    {
        private enum Motif { Veil, Crest, Traveler, Company, Gear, Door, QuickStart, Divider }
        [SerializeField] private Motif motif;

        internal void ShowQuickStart()
        {
            motif = Motif.QuickStart;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = GetPixelAdjustedRect();
            if (motif == Motif.Veil)
            {
                Edge(0, .97f);
                Edge(.24f, .87f);
                Edge(.42f, .62f);
                Edge(.59f, .16f);
                Edge(.71f, 0f);
                return;
            }

            Vector2 origin = rect.center;
            float scale = rect.height / (motif == Motif.Crest ? 80f : 32f);
            switch (motif)
            {
                case Motif.Divider:
                    float end = rect.width / (2 * scale);
                    Line(-end, 0, -4, 0, 1);
                    Diamond(0, 0, 4, 4);
                    Line(4, 0, end, 0, 1);
                    break;
                case Motif.QuickStart:
                    for (int i = -10; i <= 0; i += 10)
                    {
                        Line(i, 10, i + 10, 0, 2.4f);
                        Line(i + 10, 0, i, -10, 2.4f);
                    }
                    break;
                case Motif.Crest:
                    Ring(0, 0, 28, 1.45f);
                    Diamond(0, 0, 37, 37);
                    Line(0, -23, 0, 19);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            float h = 18 - 7 * i;
                            Line(0, h, side * (6 + i * 3), h - 8 - i);
                        }
                        Line(36 * side, 0, 159 * side, 0, 1);
                        Line(50 * side, -5, 103 * side, -5, .8f);
                        Diamond(165 * side, 0, 4, 4);
                        for (int i = 0; i < 3; i++)
                        {
                            float x = (51 + i * 14) * side;
                            Line(x, 0, x + 8 * side, 7);
                            Line(x + 8 * side, 7, x + 4 * side, 1, 1f);
                        }
                    }
                    break;
                case Motif.Traveler:
                    Person(0f, 1f);
                    break;
                case Motif.Company:
                    Person(-6f, .81f);
                    Person(7f, .81f);
                    break;
                case Motif.Gear:
                    Ring(0, 0, 4, 2);
                    Ring(0, 0, 10, 2);
                    for (int i = 0; i < 8; i++)
                    {
                        float x = Mathf.Cos(i * Mathf.PI / 4);
                        float y = Mathf.Sin(i * Mathf.PI / 4);
                        Line(x * 10, y * 10, x * 14, y * 14, 3);
                    }
                    break;
                case Motif.Door:
                    Line(-10, -12, -10, 12);
                    Line(-10, 12, 4, 12);
                    Line(-10, -12, 4, -12);
                    Line(-2, 0, 13, 0);
                    Line(13, 0, 7, 6);
                    Line(13, 0, 7, -6);
                    break;
            }

            void Person(float x, float size)
            {
                Ring(x, 6 * size, 5 * size, 2);
                Line(x - 8 * size, -11 * size, x - 6 * size, -5 * size);
                Line(x - 6 * size, -5 * size, x, -2 * size);
                Line(x, -2 * size, x + 6 * size, -5 * size);
                Line(x + 6 * size, -5 * size, x + 8 * size, -11 * size);
                Line(x - 8 * size, -11 * size, x + 8 * size, -11 * size);
            }

            void Edge(float t, float opacity)
            {
                float x = Mathf.Lerp(rect.xMin, rect.xMax, t);
                Color shade = color;
                shade.a *= opacity;
                mesh.AddVert(new Vector2(x, rect.yMin), shade, Vector2.zero);
                mesh.AddVert(new Vector2(x, rect.yMax), shade, Vector2.zero);
                if (t > 0f)
                    Quad();
            }

            void Diamond(float x, float y, float w, float h)
            {
                Line(x - w, y, x, y + h);
                Line(x, y + h, x + w, y);
                Line(x + w, y, x, y - h);
                Line(x, y - h, x - w, y);
            }

            void Ring(float x, float y, float r, float width)
            {
                for (int i = 0; i < 48; i++)
                {
                    float a = i * Mathf.PI / 24, b = (i + 1) * Mathf.PI / 24;
                    Line(x + Mathf.Cos(a) * r, y + Mathf.Sin(a) * r, x + Mathf.Cos(b) * r, y + Mathf.Sin(b) * r, width);
                }
            }

            void Line(float x, float y, float u, float v, float width = 1.8f)
            {
                var a = origin + new Vector2(x, y) * scale;
                var b = origin + new Vector2(u, v) * scale;
                var normal = new Vector2(y - v, u - x).normalized * (width * scale * .5f);
                mesh.AddVert(a - normal, color, Vector2.zero);
                mesh.AddVert(a + normal, color, Vector2.zero);
                mesh.AddVert(b - normal, color, Vector2.zero);
                mesh.AddVert(b + normal, color, Vector2.zero);
                Quad();
            }

            void Quad()
            {
                int i = mesh.currentVertCount - 4;
                mesh.AddTriangle(i, i + 1, i + 2);
                mesh.AddTriangle(i + 2, i + 1, i + 3);
            }
        }
    }
}
