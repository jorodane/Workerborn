using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Workerborn
{
    // Small resolution-independent icons, with no texture import or render
    // pipeline dependency. These populate an ordinary uGUI Canvas mesh.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class CalendarGlyph : MaskableGraphic, IPointerEnterHandler, IPointerExitHandler
    {
        internal enum Kind { Moon, Clock, Weather, Festival }
        private Kind kind;
        private float value;
        private bool dark, hovered;
        private string weather;
        private FestivalPhase festival;
        private static readonly Color Gold = new Color(.98f, .77f, .32f);
        private static readonly Color Purple = new Color(.68f, .43f, .96f);
        private static readonly Color Slate = new Color(.15f, .21f, .30f);

        internal void Configure(Kind icon)
        {
            kind = icon;
            SetVerticesDirty();
        }

        internal void Moon(VillageDate date)
        {
            dark = date.Fortnight == VillageFortnight.Dark;
            value = dark ? 1f - date.DayOfFortnight / 15f : date.DayOfFortnight / 15f;
            SetVerticesDirty();
        }
        internal void Clock(float fraction)
        {
            value = Mathf.Clamp01(fraction);
            SetVerticesDirty();
        }
        internal void Weather(string name)
        {
            if (weather == name)
                return;
            weather = name;
            SetVerticesDirty();
        }
        internal void Festival(FestivalPhase phase)
        {
            festival = phase;
            SetVerticesDirty();
        }
        public void OnPointerEnter(PointerEventData eventData) { hovered = true; SetVerticesDirty(); }
        public void OnPointerExit(PointerEventData eventData) { hovered = false; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r = GetPixelAdjustedRect();
            Vector2 center = r.center;
            float radius = Mathf.Min(r.width, r.height) * .43f;
            if (radius <= 0f)
                return;

            switch (kind)
            {
                case Kind.Moon:
                    Disk(center, radius, Slate);
                    for (int i = 0; i < 32; i++)
                    {
                        float y0 = -1f + 2f * i / 32, y1 = -1f + 2f * (i + 1) / 32;
                        float a = Mathf.Sqrt(Mathf.Max(0f, 1f - y0 * y0)), b = Mathf.Sqrt(Mathf.Max(0f, 1f - y1 * y1));
                        float f = 2f * value - 1f;
                        Quad(center + new Vector2(dark ? -a : -f * a, y0) * radius,
                            center + new Vector2(dark ? f * a : a, y0) * radius,
                            center + new Vector2(dark ? f * b : b, y1) * radius,
                            center + new Vector2(dark ? -b : -f * b, y1) * radius, new Color(.96f, .91f, .73f));
                    }
                    Ring(center, radius * 1.08f, radius * .12f, 0f, 1f,
                        hovered ? (dark ? Purple : Gold) : new Color(.57f, .58f, .66f, .75f));
                    break;
                case Kind.Clock:
                    Disk(center, radius, Slate);
                    Ring(center, radius, radius * .17f, 0f, 1f, new Color(.37f, .47f, .55f));
                    Ring(center, radius, radius * .17f, 0f, value, Gold);
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 direction = Direction(i / 4f);
                        Line(center + direction * radius * .65f, center + direction * radius * .82f, radius * .07f, Color.white);
                    }
                    Line(center, center + Direction(value) * radius * .62f, radius * .1f, Color.white);
                    Disk(center, radius * .1f, Color.white);
                    break;
                case Kind.Festival:
                    if (festival == FestivalPhase.Preparation)
                    {
                        // A stocked crate.
                        Quad(center + new Vector2(-.72f,-.58f)*radius, center + new Vector2(.72f,-.58f)*radius,
                            center + new Vector2(.72f,.56f)*radius, center + new Vector2(-.72f,.56f)*radius, Gold);
                        Line(center + Vector2.up * radius*.52f, center - Vector2.up * radius*.55f, radius*.12f, Slate);
                        Line(center - Vector2.right * radius*.7f, center + Vector2.right * radius*.7f, radius*.12f, Slate);
                    }
                    else if (festival == FestivalPhase.Cleanup)
                    {
                        Line(center + new Vector2(.57f,.82f)*radius, center + new Vector2(-.12f,-.27f)*radius, radius*.17f, Gold);
                        Quad(center + new Vector2(-.66f,-.8f)*radius, center + new Vector2(.25f,-.8f)*radius,
                            center + new Vector2(.12f,-.18f)*radius, center + new Vector2(-.22f,-.18f)*radius, Gold);
                    }
                    else
                    {
                        Disk(center, radius * .24f, Gold);
                        for (int i = 0; i < 8; i++)
                        {
                            Vector2 d = Direction(i / 8f);
                            Line(center + d * radius * .38f, center + d * radius * .94f, radius * .13f, Gold);
                        }
                    }
                    break;
                case Kind.Weather:
                    bool rain = weather != null && (weather.Contains("비") || weather.Contains("Rain"));
                    bool cloud = rain || weather != null && (weather.Contains("구름") || weather.Contains("흐림") || weather.Contains("Cloud"));
                    bool snow = weather != null && (weather.Contains("눈") || weather.Contains("Snow"));
                    if (snow)
                    {
                        for (int i = 0; i < 6; i++)
                        {
                            Vector2 d = Direction(i / 6f);
                            Line(center, center + d * radius, radius * .09f, Color.white);
                            Vector2 tip = center + d * radius * .72f;
                            Line(tip, tip - (d + new Vector2(-d.y,d.x)) * radius * .24f, radius*.07f, Color.white);
                            Line(tip, tip - (d - new Vector2(-d.y,d.x)) * radius * .24f, radius*.07f, Color.white);
                        }
                    }
                    else if (cloud)
                    {
                        Color white = new Color(.81f, .88f, .95f);
                        Vector2 c = center + Vector2.up * radius * .2f;
                        Disk(c + Vector2.left * radius * .46f, radius * .42f, white);
                        Disk(c + Vector2.up * radius * .26f, radius * .55f, white);
                        Disk(c + Vector2.right * radius * .46f, radius * .45f, white);
                        if (rain)
                            for (int i = -1; i <= 1; i++)
                            {
                                Vector2 start = center + new Vector2(i * .42f, -.43f) * radius;
                                Line(start, start + new Vector2(-.15f,-.43f)*radius, radius*.11f, new Color(.37f,.72f,1f));
                            }
                    }
                    else
                    {
                        Disk(center, radius * .49f, Gold);
                        for (int i = 0; i < 8; i++)
                        {
                            Vector2 d = Direction(i / 8f);
                            Line(center + d * radius * .66f, center + d * radius, radius * .09f, Gold);
                        }
                    }
                    break;
            }

            Vector2 Direction(float phase) => new Vector2(Mathf.Sin(phase * Mathf.PI * 2f), Mathf.Cos(phase * Mathf.PI * 2f));
            void Disk(Vector2 at, float size, Color tint)
            {
                int start = mesh.currentVertCount;
                mesh.AddVert(at, tint, Vector2.zero);
                for (int i = 0; i <= 32; i++)
                    mesh.AddVert(at + Direction(i / 32f) * size, tint, Vector2.zero);
                for (int i = 0; i < 32; i++)
                    mesh.AddTriangle(start, start + i + 1, start + i + 2);
            }
            void Ring(Vector2 at, float size, float thickness, float from, float to, Color tint)
            {
                int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(to - from) * 48f));
                for (int i = 0; i < steps; i++)
                {
                    Vector2 a = Direction(Mathf.Lerp(from,to,i/(float)steps)), b = Direction(Mathf.Lerp(from,to,(i+1)/(float)steps));
                    Quad(at+a*size, at+b*size, at+b*(size-thickness), at+a*(size-thickness), tint);
                }
            }
            void Line(Vector2 a, Vector2 b, float width, Color tint)
            {
                Vector2 delta = (b-a).normalized, n = new Vector2(-delta.y,delta.x)*width*.5f;
                Quad(a-n,b-n,b+n,a+n,tint);
            }
            void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
            {
                int vertex = mesh.currentVertCount;
                mesh.AddVert(a,tint,Vector2.zero);mesh.AddVert(b,tint,Vector2.zero);
                mesh.AddVert(c,tint,Vector2.zero);mesh.AddVert(d,tint,Vector2.zero);
                mesh.AddTriangle(vertex,vertex+1,vertex+2);mesh.AddTriangle(vertex,vertex+2,vertex+3);
            }
        }
    }
}
