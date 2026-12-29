using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Workerborn
{
    // Transparent pointer receiver projected onto the actual vessel. No second
    // pot illustration or simulated inventory lives on this canvas.
    internal sealed class CookingSurface : MaskableGraphic, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        internal Action<CookingPoint[]> Finish;
        internal Action<StrokeResult> Miss;
        internal Action<Vector3> MoveTool;
        internal Action StopTool;
        private readonly List<CookingPoint> path = new(CookingGesture.MaxPoints);
        private CookingMotion? motion;
        private int? pointer;
        private Camera world;
        private CampfireView fire;

        internal void Project(Camera camera, CampfireView target, RectTransform parent)
        {
            world = camera;
            fire = target;
            if (fire == null) return;
            var center = world.WorldToScreenPoint(fire.Rim);
            var edge = world.WorldToScreenPoint(fire.Rim + world.transform.right * (.19f * fire.transform.lossyScale.x));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, center, null, out var point);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, edge, null, out var side);
            rectTransform.localPosition = point;
            rectTransform.sizeDelta = Vector2.one * Mathf.Max(120, Vector2.Distance(side, point) * 2.6f);
        }

        internal void Display(CookingMotion? step, bool accept)
        {
            if (step != motion || !accept) ResetDrag();
            if (step != motion || raycastTarget != (accept && step.HasValue)) SetVerticesDirty();
            motion = step;
            raycastTarget = accept && step.HasValue;
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || !raycastTarget || pointer.HasValue) return;
            if (!motion.HasValue) return;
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
            var outcome = CookingGesture.Evaluate(motion.Value, path);
            var samples = outcome == StrokeResult.Complete ? path.ToArray() : null;
            ResetDrag();
            if (samples != null) Finish?.Invoke(samples);
            else Miss?.Invoke(outcome);
        }

        private void Record(PointerEventData data)
        {
            if (fire == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform,
                data.position, data.pressEventCamera, out var local)) return;
            var p = (local - rectTransform.rect.center) / (rectTransform.rect.height * .45f);
            if (path.Count > 0)
            {
                var prev = path[path.Count - 1];
                if ((new Vector2(prev.x, prev.y) - p).sqrMagnitude < .0025f) return;
            }
            if (path.Count == CookingGesture.MaxPoints)
            {
                // Bound the network sample count, but never silently drop the release point.
                ResetDrag();
                Miss?.Invoke(StrokeResult.BrokenArc);
                return;
            }
            path.Add(new CookingPoint(p.x, p.y));
            SetVerticesDirty();
            var direction = Vector3.ProjectOnPlane(world.transform.right * p.x + world.transform.up * p.y, Vector3.up);
            MoveTool?.Invoke(fire.Surface + Vector3.ClampMagnitude(direction, 1) * .11f * fire.transform.lossyScale.x);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!raycastTarget || !motion.HasValue) return;
            var center = rectTransform.rect.center;
            float unit = rectTransform.rect.height * .45f;
            var guide = new Color32(255, 230, 165, 190);
            if (motion == CookingMotion.Stir)
            {
                Vector2 At(float angle) => center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (.68f * unit);
                for (int i = 0; i < 24; i++)
                    Stroke(At(i * Mathf.PI / 12), At((i + .56f) * Mathf.PI / 12), 2.5f, guide);
            }
            else
            {
                float sign = motion == CookingMotion.Slice ? -1 : 1;
                Vector2 At(float t) => center + Vector2.up * (sign * unit * t);
                for (int i = -5; i < 5; i++) Stroke(At(.15f * i), At(.15f * i + .09f), 3, guide);
                Stroke(At(.75f), At(.55f) + Vector2.right * (.16f * unit), 3, guide);
                Stroke(At(.75f), At(.55f) - Vector2.right * (.16f * unit), 3, guide);
            }
            bool ready = CookingGesture.Completed(motion.Value, path);
            Color32 ink = ready ? new Color32(102, 248, 212, 255) : new Color32(255, 251, 231, 245);
            Vector2 Point(int i) => center + Vector2.ClampMagnitude(new Vector2(path[i].x, path[i].y), 1.3f) * unit;
            for (int i = 1; i < path.Count; i++) Stroke(Point(i - 1), Point(i), ready ? 6 : 3, ink);

            void Stroke(Vector2 a, Vector2 b, float width, Color32 tint)
            {
                var normal = Vector2.Perpendicular(b - a).normalized * (width * .5f);
                int first = mesh.currentVertCount;
                mesh.AddVert(a - normal, tint, Vector2.zero);
                mesh.AddVert(a + normal, tint, Vector2.zero);
                mesh.AddVert(b + normal, tint, Vector2.zero);
                mesh.AddVert(b - normal, tint, Vector2.zero);
                mesh.AddTriangle(first, first + 1, first + 2);
                mesh.AddTriangle(first, first + 2, first + 3);
            }
        }

        private void OnApplicationFocus(bool active)
        {
            if (!active) ResetDrag();
        }

        protected override void OnDisable()
        {
            ResetDrag();
            base.OnDisable();
        }

        private void ResetDrag()
        {
            if (pointer.HasValue) StopTool?.Invoke();
            pointer = null;
            if (path.Count > 0) SetVerticesDirty();
            path.Clear();
        }

    }
}
