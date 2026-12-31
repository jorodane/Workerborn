using TMPro;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    [DefaultExecutionOrder(90)]
    public sealed class VillageMapView : MonoBehaviour
    {
        [SerializeField]
        private RawImage map;
        [SerializeField]
        private RectTransform player;
        private MapHeading heading;
        [SerializeField]
        private TMP_Text npcMarker;
        [SerializeField] private RectTransform jobMarker;
        [SerializeField] private GameObject jobPin;
        [SerializeField] private RectTransform jobArrow;
        [SerializeField] private TMP_Text areaName;
        [SerializeField] private Sprite npcIcon;
        [SerializeField] private Sprite plotIcon;
        [SerializeField] private bool showPlaceNames = true;
        [SerializeField] private Button zoomIn, zoomOut;
        private const float LocalSpanMetres = 56f;
        private int zoomLevel;
        private bool CanZoom => zoomIn != null && zoomOut != null;
        private Rect visibleUv = new Rect(0f, 0f, 1f, 1f);
        internal int ZoomLevel => zoomLevel;
        private VillagePrototype game;
        private readonly Dictionary<VillageInteractable, Marker> npcs = new Dictionary<VillageInteractable, Marker>();
        private readonly Dictionary<VillagePlot, Marker> plots = new Dictionary<VillagePlot, Marker>();
        private readonly List<QuestMapMarkerView> questMarkers = new List<QuestMapMarkerView>();
        private Marker farm;
        private Marker interiorExit;
        private Vector2 imageSize, imagePadding;
        private Rect area;
        private PartTimeScheduleRowView jobSource;
        private Transform jobLocation;

        private readonly struct Marker
        {
            internal readonly Image Icon;
            internal readonly TMP_Text Label;

            internal Marker(Image icon, TMP_Text label)
            {
                Icon = icon;
                Label = label;
            }
        }

        public void Bind(VillagePrototype owner)
        {
            if (game != null)
                return;
            game = owner;
            if (player.TryGetComponent<Graphic>(out var dot))
                dot.enabled = false;
            var marker = VillageUiElements.Rect("Heading", player, 0, 0, 180, 180);
            marker.anchorMin = marker.anchorMax = marker.pivot = new Vector2(.5f, .5f);
            marker.anchoredPosition = Vector2.zero;
            heading = VillageUiElements.AddGraphic<MapHeading>(marker);
            heading.raycastTarget = false;
            TrailArt.Frame(map.transform);
            var mapClick = GetComponent<VillageMapClick>();
            mapClick.Game = game;
            mapClick.Map = this;
            map.uvRect = new Rect(0f, 0f, 1f, 1f);
            var image = map.rectTransform;
            image.anchorMin = image.anchorMax = image.pivot = Vector2.one * .5f;
            image.anchoredPosition = Vector2.zero;
            foreach (var npc in game.Interactables)
                if (npc != null)
                    npcs.Add(npc, AddMarker(npc.DisplayName, npcIcon));
            var guide = game.RebirthArea?.Guide;
            if (guide != null)
                npcs.Add(guide, AddMarker(guide.DisplayName, npcIcon));
            foreach (var plot in game.BuildPlots)
                plots.Add(plot, AddMarker(plot.DisplayName, plotIcon));
            interiorExit = AddMarker("출구", npcIcon);
            if (showPlaceNames && game.FarmMapAnchor != null)
                farm = AddMarker("농장", null);
            if (CanZoom)
            {
                PlaceZoom(zoomOut, -31);
                PlaceZoom(zoomIn, -5);
                void PlaceZoom(Button zoom, float x)
                {
                    var rect = (RectTransform)zoom.transform;
                    rect.SetParent(transform, false);
                    rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0);
                    rect.sizeDelta = new Vector2(24, 24);
                    rect.anchoredPosition = new Vector2(x, 5);
                    var label = zoom.GetComponentInChildren<TMP_Text>(true);
                    TrailArt.Stretch(label.rectTransform);
                    label.alignment = TextAlignmentOptions.Center;
                }
                zoomOut.onClick.AddListener(() => ChangeZoom(-1));
                zoomIn.onClick.AddListener(() => ChangeZoom(1));
                zoomOut.gameObject.AddComponent<UiHoverHint>().Text = "미니맵 축소";
                zoomIn.gameObject.AddComponent<UiHoverHint>().Text = "미니맵 확대";
            }
            if (game.MapRegion != null)
                FitImage();
            jobMarker.SetAsLastSibling();
        }

        private void ChangeZoom(int direction)
        {
            if (!CanZoom || game == null)
                return;
            int next = Mathf.Clamp(zoomLevel + direction, -1, 1);
            if (next == zoomLevel)
                return;
            zoomLevel = next;
            LateUpdate();
        }

        // Zoom in world units so the same camp has the same scale on different maps.
        internal static Rect ViewportAt(int level, Vector2 playerPoint, Vector2 size, Vector2 available)
        {
            float span = level < 0 ? LocalSpanMetres * 2f : level > 0 ? LocalSpanMetres * .5f : LocalSpanMetres;
            float metresPerPixel = span / Mathf.Max(available.x, available.y);
            float w = Mathf.Min(1f, available.x * metresPerPixel / size.x);
            float h = Mathf.Min(1f, available.y * metresPerPixel / size.y);
            return new Rect(Mathf.Clamp(playerPoint.x - w * .5f, 0f, 1f - w),
                Mathf.Clamp(playerPoint.y - h * .5f, 0f, 1f - h), w, h);
        }

        private Marker AddMarker(string title, Sprite sprite)
        {
            var node = new GameObject("Map marker", typeof(RectTransform), typeof(Image));
            node.SetActive(false);
            var icon = node.GetComponent<Image>();
            icon.rectTransform.SetParent(transform, false);
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = Vector2.zero;
            icon.rectTransform.sizeDelta = Vector2.one * Mathf.Clamp(npcMarker.fontSize, 7f, 12f);
            icon.sprite = sprite;
            icon.enabled = sprite != null;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            if (!showPlaceNames)
                return new Marker(icon, null);
            var label = Instantiate(npcMarker, icon.transform);
            label.text = title;
            label.color = new Color(.20f, .16f, .10f);
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
            rect.pivot = new Vector2(.5f, 0f);
            rect.anchoredPosition = Vector2.zero;
            label.gameObject.SetActive(true);
            return new Marker(icon, label);
        }

        private void FitImage()
        {
            Vector2 available = ((RectTransform)transform).rect.size;
            area = game.MapBounds;
            Vector2 size = area.size;
            if (size.x <= 0f || size.y <= 0f || available.x <= 0f || available.y <= 0f)
                return;
            visibleUv = CanZoom
                ? ViewportAt(zoomLevel, VillageMapRegion.WorldToMap(area, game.Worker.StandingPosition), size, available)
                : new Rect(0f, 0f, 1f, 1f);
            var visible = Vector2.Scale(size, visibleUv.size);
            imageSize = visible * Mathf.Min(available.x / visible.x, available.y / visible.y);
            imagePadding = (available - imageSize) * .5f;
            if (CanZoom)
            {
                var corner = new Vector2(-imagePadding.x, imagePadding.y);
                ((RectTransform)zoomOut.transform).anchoredPosition = corner + new Vector2(-31, 5);
                ((RectTransform)zoomIn.transform).anchoredPosition = corner + new Vector2(-5, 5);
            }
            if (map.rectTransform.sizeDelta != imageSize)
                map.rectTransform.sizeDelta = imageSize;
            if (map.uvRect != visibleUv)
                map.uvRect = visibleUv;
        }

        internal bool TryGetMapPoint(Vector2 screenPoint, Camera eventCamera, out Vector2 point)
        {
            point = default;
            var image = map.rectTransform;
            if (game == null || area.width <= 0f || area.height <= 0f ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(image, screenPoint, eventCamera, out var local) ||
                !image.rect.Contains(local))
                return false;
            point = visibleUv.min + Vector2.Scale(Rect.PointToNormalized(image.rect, local), visibleUv.size);
            return true;
        }

        private void LateUpdate()
        {
            if (game == null)
                return;
            FitImage();
            if (area.width <= 0f || area.height <= 0f)
                return;
            var interior = game.CurrentInterior;
            areaName.text = game.CurrentArea.Name;
            map.texture = interior != null ? interior.MapImage() :
                game.InRebirthZone || game.MapRegion == null ? null : game.MapRegion.TerrainImage(game.GroundTerrain, game);
            map.enabled = map.texture != null;
            if (CanZoom)
            {
                zoomIn.interactable = map.enabled && zoomLevel < 1;
                zoomOut.interactable = map.enabled && zoomLevel > -1;
            }
            Place(player, game.Worker.transform.position);
            var camera = game.WorldCamera;
            Vector2 MapDirection(Vector3 v) => new(v.x * imageSize.x / (area.width * visibleUv.width),
                v.z * imageSize.y / (area.height * visibleUv.height));
            float halfAngle = Mathf.Atan(Mathf.Tan(.5f * camera.fieldOfView * Mathf.Deg2Rad) * camera.aspect);
            heading.Orient(MapDirection(game.Worker.transform.forward), MapDirection(camera.transform.forward),
                Mathf.Clamp(Mathf.Min(imageSize.x, imageSize.y) * .35f, 40, 86), halfAngle);
            int controls = CanZoom && player.parent == transform ? 2 : 0;
            if (player.GetSiblingIndex() != player.parent.childCount - 1 - controls ||
                CanZoom && zoomIn.transform.GetSiblingIndex() != transform.childCount - 1)
            {
                player.SetAsLastSibling();
                if (CanZoom)
                {
                    zoomOut.transform.SetAsLastSibling();
                    zoomIn.transform.SetAsLastSibling();
                }
            }
            if (interior != null)
                Place(interiorExit.Icon.rectTransform, interior.Exit.transform.position);
            else
                interiorExit.Icon.gameObject.SetActive(false);
            foreach (var pair in npcs)
                if (pair.Key != null && pair.Key.isActiveAndEnabled && game.SharesMap(pair.Key.transform.position))
                    Place(pair.Value.Icon.rectTransform, pair.Key.transform.position);
                else
                    pair.Value.Icon.gameObject.SetActive(false);
            foreach (var pair in plots)
            {
                var marker = pair.Value;
                var plot = pair.Key;
                if (plot == null || !plot.isActiveAndEnabled || !plot.IsRevealed && plot.InstalledFacility == null)
                {
                    marker.Icon.gameObject.SetActive(false);
                    continue;
                }
                var facility = plot.InstalledFacility;
                marker.Icon.enabled = facility == null;
                if (marker.Label != null)
                    marker.Label.text = facility != null ? facility.Title : plot.DisplayName;
                Place(marker.Icon.rectTransform, plot.transform.position);
            }
            if (farm.Icon != null)
            {
                var anchor = game.FarmMapAnchor;
                if (anchor != null && anchor.gameObject.activeInHierarchy)
                    Place(farm.Icon.rectTransform, anchor.position);
                else
                    farm.Icon.gameObject.SetActive(false);
            }
            PlaceTrackingMarker();
            PlaceQuestMarkers();
        }

        internal void ShowJobLocation(PartTimeScheduleRowView source, Transform location)
        {
            jobSource = source;
            jobLocation = location;
            PlaceTrackingMarker();
        }

        internal void ClearJobLocation(PartTimeScheduleRowView source)
        {
            if (jobSource != source)
                return;
            jobSource = null;
            jobLocation = null;
            PlaceTrackingMarker();
        }

        private void PlaceTrackingMarker()
        {
            var tracked = game?.Hud.TrackedJobTarget;
            Transform location = tracked != null ? tracked.transform : jobLocation;
            bool visible = location != null && game != null && !game.InRebirthZone &&
                game.MapRegion != null && game.SharesMap(location.position);
            jobMarker.gameObject.SetActive(visible);
            if (!visible)
                return;

            bool outside = PlaceMapCue(jobMarker, location.position, out float angle);
            jobPin.SetActive(!outside);
            jobArrow.gameObject.SetActive(outside);
            if (outside)
                jobArrow.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        private void PlaceQuestMarkers()
        {
            int index = 0;
            foreach (var entry in game.Hud.QuestMapCues)
            {
                if (entry.Key == null)
                    continue;
                if (index == questMarkers.Count)
                    questMarkers.Add(Instantiate(game.Hud.Library.QuestMapMarker, transform));
                var marker = questMarkers[index++];
                marker.gameObject.SetActive(true);
                marker.SetAppearance(entry.Key, entry.Value);
                bool outside = PlaceMapCue(marker.Rect, entry.Key.transform.position, out float angle);
                marker.PointOutside(outside, angle);
                if (entry.Value.Emphasized && marker.transform.GetSiblingIndex() != transform.childCount - 1)
                    marker.transform.SetAsLastSibling();
            }
            for (; index < questMarkers.Count; index++)
                questMarkers[index].gameObject.SetActive(false);
        }

        private bool PlaceMapCue(RectTransform marker, Vector3 position, out float angle)
        {
            Vector2 point = ViewPoint(position);
            Vector2 center = imageSize * .5f;
            Vector2 offset = Vector2.Scale(point, imageSize) - center;
            Vector2 halfMarker = marker.rect.size * (marker.localScale.x * .5f);
            Vector2 edge = Vector2.Max(Vector2.one, center - halfMarker - Vector2.one * 3f);
            float distance = Mathf.Max(Mathf.Abs(offset.x) / edge.x, Mathf.Abs(offset.y) / edge.y);
            bool outside = distance > 1f;
            marker.anchoredPosition = imagePadding + center + (outside ? offset / distance : offset);
            angle = Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg - 90f;
            return outside;
        }

        private Vector2 ViewPoint(Vector3 position)
        {
            Vector2 point = VillageMapRegion.WorldToMap(area, position) - visibleUv.min;
            return new Vector2(point.x / visibleUv.width, point.y / visibleUv.height);
        }

        private void Place(RectTransform marker, Vector3 position)
        {
            Vector2 point = ViewPoint(position);
            bool inside = point.x >= 0 && point.x <= 1 && point.y >= 0 && point.y <= 1;
            marker.gameObject.SetActive(inside);
            if (inside)
                marker.anchoredPosition = imagePadding + Vector2.Scale(point, imageSize);
        }
    }
}
