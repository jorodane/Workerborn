using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Workerborn
{
    // Input and illustration share the same coordinate system. A drag is
    // sampled by distance, so changing the canvas scale or FPS is harmless.
    internal sealed class CookingSurface : MaskableGraphic, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        internal Action<CookingPoint[]> Finish;
        internal Action Miss;
        private readonly List<CookingPoint> path = new(CookingGesture.MaxPoints);
        private CookingMotion? motion;
        private float fill, rotation;
        private int? pointer;
        private bool water, mounted;
        private Sprite[] ingredients = Array.Empty<Sprite>();
        private readonly List<Image> pieces = new();
        private float Radius => rectTransform.rect.height * .45f;

        internal void Display(VesselContents mixture, int capacity, CookingMotion? step, bool accept, Sprite[] sprites)
        {
            if (!accept || step != motion) ResetDrag();
            motion = step;
            raycastTarget = accept;
            mounted = capacity > 0;
            fill = mounted ? (float)mixture.ml / capacity : 0;
            water = mixture.ingredients == null || mixture.ingredients.Length == 0;
            ingredients = sprites;
            Arrange();
            SetVerticesDirty();
        }

        private void Arrange()
        {
            int count = ingredients.Length == 0 ? 0 : Mathf.Clamp(ingredients.Length * 3, 4, 8);
            while (pieces.Count < count)
            {
                var piece = VillageUiElements.Panel("Ingredient", transform, 0, 0, 34, 34, Color.white, false);
                piece.preserveAspect = true;
                piece.rectTransform.pivot = piece.rectTransform.anchorMin = piece.rectTransform.anchorMax = Vector2.one * .5f;
                pieces.Add(piece);
            }
            for (int i = 0; i < pieces.Count; i++)
            {
                var piece = pieces[i];
                piece.enabled = i < count;
                if (!piece.enabled) continue;
                piece.sprite = ingredients[i % ingredients.Length];
                float angle = i * 2.4f + rotation;
                var offset = Unit(angle) * (Radius * (.25f + (i % 3) * .11f));
                if (motion == CookingMotion.Slice)
                    offset.x = Mathf.Sign(offset.x) * (Mathf.Abs(offset.x) + 20);
                if (motion == CookingMotion.Flip && path.Count > 0)
                    offset.y += 32 * Mathf.Clamp(path[path.Count - 1].y, -1, 1);
                piece.rectTransform.anchoredPosition = offset;
                piece.rectTransform.localRotation = Quaternion.Euler(0, 0, angle * Mathf.Rad2Deg);
            }
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || !motion.HasValue || !raycastTarget || pointer.HasValue) return;
            pointer = data.pointerId;
            Record(data);
        }

        public void OnDrag(PointerEventData data)
        {
            if (pointer == data.pointerId) Record(data);
        }

        public void OnPointerUp(PointerEventData data)
        {
            if (pointer != data.pointerId) return;
            Record(data);
            bool success = motion.HasValue && CookingGesture.Completed(motion.Value, path);
            var samples = success ? path.ToArray() : null;
            ResetDrag();
            Arrange();
            SetVerticesDirty();
            if (success) Finish?.Invoke(samples);
            else Miss?.Invoke();
        }

        private void Record(PointerEventData data)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, data.position, data.pressEventCamera, out var local)) return;
            var p = (local - rectTransform.rect.center) / Radius;
            if (path.Count > 0)
            {
                var prev = path[path.Count - 1];
                var a = new Vector2(prev.x, prev.y);
                if ((a - p).sqrMagnitude < .0025f) return;
                if (motion == CookingMotion.Stir) rotation += Vector2.SignedAngle(a, p) * Mathf.Deg2Rad;
            }
            if (path.Count < CookingGesture.MaxPoints)
                path.Add(new CookingPoint(p.x, p.y));
            Arrange();
            SetVerticesDirty();
        }

        private void ResetDrag()
        {
            pointer = null;
            path.Clear();
        }

        protected override void OnDisable()
        {
            ResetDrag();
            base.OnDisable();
        }

        private static Vector2 Unit(float angle) => new(Mathf.Cos(angle), Mathf.Sin(angle));
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!mounted) return;
            var center = rectTransform.rect.center;
            float r = Radius;
            var iron = new Color32(50, 59, 64, 255);
            var rim = new Color32(135, 149, 151, 255);
            var cream = new Color32(255, 250, 217, 255);
            var zero = Vector2.zero;
            Disc(new Vector2(0, -6), r + 4, new Color(0, 0, 0, .13f));
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 handle = Vector2.right * (side * r);
                Stroke(handle, handle * 1.24f, 33, iron);
                Disc(handle * 1.24f, 16.5f, iron);
                Stroke(handle * 1.07f, handle * 1.22f, 6, rim);
            }
            Disc(zero, r, iron);
            Disc(zero, r - 4, rim);
            Disc(zero, r - 10, iron);
            if (fill > 0)
            {
                float level = r * (.78f + fill * .12f);
                Disc(zero, level, water ? new Color32(94, 165, 178, 255) : new Color32(180, 97, 48, 255));
                Disc(zero, level - 6, water ? new Color32(128, 192, 195, 255) : new Color32(224, 150, 72, 255));
                for (int i = 0; i < 11; ++i)
                    Disc(Unit(rotation + 1.7f * i) * level * (.53f + i % 3 * .14f), 2 + i % 3, new Color(1, .96f, .75f, .5f));
            }
            if (!motion.HasValue) return;
            if (motion == CookingMotion.Stir)
            {
                for (int i = 0; i < 36; ++i)
                    Disc(Unit(i * Mathf.PI / 18) * (.68f * r), 3, cream);
            }
            else
            {
                var d = Vector2.up * (motion == CookingMotion.Slice ? -1 : 1);
                for (int i = -6; i < 6; ++i) Disc(d * (r * i / 10), 3.5f, cream);
                var tip = d * (.66f * r);
                Stroke(tip, tip - d * 18 + Vector2.right * 13, 6, cream);
                Stroke(tip, tip - d * 18 - Vector2.right * 13, 6, cream);
            }
            for (int i = 1; i < path.Count; ++i)
                Stroke(At(i - 1), At(i), 7, new Color32(38, 97, 88, 255));
            if (path.Count > 0)
            {
                Vector2 pos = At(path.Count - 1);
                var handle = pos + new Vector2(34, 44);
                Stroke(pos, handle, 11, new Color32(111, 62, 36, 255));
                Disc(pos, 12, cream);
                Disc(pos, 8, new Color32(184, 130, 80, 255));
            }

            Vector2 At(int index) => new Vector2(path[index].x, path[index].y) * r;

            void Disc(Vector2 c, float size, Color tint)
            {
                int n = mesh.currentVertCount;
                int steps = size > 60 ? 72 : 16;
                mesh.AddVert(center + c, tint, Vector2.zero);
                for (int j = 0; j <= steps; j++)
                {
                    mesh.AddVert(center + c + Unit(j * 2 * Mathf.PI / steps) * size, tint, Vector2.zero);
                    if (j > 0) mesh.AddTriangle(n, n + j + 1, n + j);
                }
            }

            void Stroke(Vector2 a, Vector2 b, float width, Color tint)
            {
                var normal = Vector2.Perpendicular((b - a).normalized) * (width * .5f);
                int n = mesh.currentVertCount;
                mesh.AddVert(center + a - normal, tint, Vector2.zero);
                mesh.AddVert(center + a + normal, tint, Vector2.zero);
                mesh.AddVert(center + b + normal, tint, Vector2.zero);
                mesh.AddVert(center + b - normal, tint, Vector2.zero);
                mesh.AddTriangle(n, n + 1, n + 2);
                mesh.AddTriangle(n, n + 2, n + 3);
            }
        }
    }
}
