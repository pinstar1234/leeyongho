using System.Collections.Generic;
using InfraTown.Building;
using InfraTown.Core;
using UnityEngine;
using UnityEngine.UI;

namespace InfraTown.UI
{
    public sealed class BuildingPhaseProgressView : MonoBehaviour
    {
        [SerializeField] private Sprite ringSprite;

        private static readonly Color Construction = new Color32(93, 210, 243, 255);
        private static readonly Color Demolition = new Color32(255, 152, 126, 255);
        private readonly Dictionary<BuildingInstance, Marker> markers = new Dictionary<BuildingInstance, Marker>();
        private RectTransform layer;
        private Camera mapCamera;

        private void Awake()
        {
            layer = GamePauseMenu.SetFill(GamePauseMenu.CreateRect(transform, "Building phase progress"));
            layer.SetAsFirstSibling();
            layer.gameObject.AddComponent<Canvas>();
        }

        private void OnEnable()
        {
            BuildingInstance.OnPhaseChanged += Refresh;
            BuildingInstance.OnBuildingDestroyed += Remove;

            var game = GameLoopManager.Instance;
            if (game == null) return;
            foreach (var building in game.PlacedBuildings)
            {
                if (building != null) Refresh(building);
            }
        }

        private void OnDisable()
        {
            BuildingInstance.OnPhaseChanged -= Refresh;
            BuildingInstance.OnBuildingDestroyed -= Remove;

            foreach (var marker in markers.Values) Destroy(marker.Rect.gameObject);
            markers.Clear();
        }

        private void Refresh(BuildingInstance building)
        {
            if (building.IsOperational || building.WeeksRemaining <= 0)
            {
                Remove(building);
                return;
            }

            if (!markers.TryGetValue(building, out var marker))
            {
                marker = CreateMarker(building);
                markers.Add(building, marker);
            }

            Color phaseColor = building.IsDemolishing ? Demolition : Construction;
            marker.Fill.color = phaseColor;
            marker.Fill.fillAmount = building.PhaseProgress;
            phaseColor.a = 0.45f;
            marker.Track.color = phaseColor;
        }

        private void Remove(BuildingInstance building)
        {
            if (!markers.Remove(building, out var marker)) return;
            marker.Rect.gameObject.SetActive(false);
            Destroy(marker.Rect.gameObject);
        }

        private Marker CreateMarker(BuildingInstance building)
        {
            var rect = GamePauseMenu.CreateRect(layer, "Phase marker");
            var track = GamePauseMenu.AddImage(rect, Color.white);
            track.sprite = ringSprite;

            var fill = GamePauseMenu.AddImage(GamePauseMenu.SetFill(GamePauseMenu.CreateRect(rect, "Progress")), Color.white);
            fill.sprite = ringSprite;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Radial360;
            fill.fillOrigin = (int)Image.Origin360.Top;

            Bounds? bounds = null;
            foreach (var renderer in building.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled) continue;
                Bounds combined = bounds ?? renderer.bounds;
                combined.Encapsulate(renderer.bounds);
                bounds = combined;
            }
            Bounds modelBounds = bounds ?? new Bounds(building.transform.position, Vector3.zero);
            modelBounds.center -= building.transform.position;
            return new Marker(rect, fill, track, modelBounds);
        }

        private void LateUpdate()
        {
            if (markers.Count == 0) return;
            if (mapCamera == null) mapCamera = Camera.main;
            if (mapCamera == null) return;

            foreach (var pair in markers)
            {
                var building = pair.Key;
                var marker = pair.Value;
                Rect screen = default;
                bool visible = building.gameObject.activeInHierarchy &&
                    TryGetScreenBounds(building.transform.position, marker.ModelBounds, out screen) &&
                    mapCamera.pixelRect.Overlaps(screen);
                marker.Rect.gameObject.SetActive(visible);
                if (!visible) continue;

                RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen.min, null, out var min);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen.max, null, out var max);
                Vector2 size = max - min;
                marker.Rect.sizeDelta = Vector2.one * Mathf.Max(size.x, size.y);
                marker.Rect.anchoredPosition = (min + max) * 0.5f;
            }
        }

        private bool TryGetScreenBounds(Vector3 origin, Bounds bounds, out Rect screen)
        {
            Vector3 min = origin + bounds.min;
            Vector3 max = origin + bounds.max;
            Vector2 screenMin = Vector2.one * float.PositiveInfinity;
            Vector2 screenMax = Vector2.one * float.NegativeInfinity;
            screen = default;

            // Project all corners so the ring follows the map camera's angle and zoom.
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? min.x : max.x,
                    (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
                Vector3 point = mapCamera.WorldToScreenPoint(corner);
                if (point.z <= 0f) return false;
                screenMin = Vector2.Min(screenMin, point);
                screenMax = Vector2.Max(screenMax, point);
            }

            screen = Rect.MinMaxRect(screenMin.x, screenMin.y, screenMax.x, screenMax.y);
            return screen.width > 0f && screen.height > 0f;
        }

        private readonly struct Marker
        {
            public readonly RectTransform Rect;
            public readonly Image Fill;
            public readonly Image Track;
            public readonly Bounds ModelBounds;

            public Marker(RectTransform rect, Image fill, Image track, Bounds modelBounds)
            {
                Rect = rect;
                Fill = fill;
                Track = track;
                ModelBounds = modelBounds;
            }
        }
    }
}
