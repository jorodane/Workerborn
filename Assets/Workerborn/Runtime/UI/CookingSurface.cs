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
        internal Action Miss;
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
            bool success = motion.HasValue && CookingGesture.Completed(motion.Value, path);
            var samples = success ? path.ToArray() : null;
            ResetDrag();
            if (success) Finish?.Invoke(samples);
            else Miss?.Invoke();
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
            if (path.Count < CookingGesture.MaxPoints) path.Add(new CookingPoint(p.x, p.y));
            var direction = Vector3.ProjectOnPlane(world.transform.right * p.x + world.transform.up * p.y, Vector3.up);
            MoveTool?.Invoke(fire.Surface + Vector3.ClampMagnitude(direction, 1) * .11f * fire.transform.lossyScale.x);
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
            path.Clear();
        }

    }
}
