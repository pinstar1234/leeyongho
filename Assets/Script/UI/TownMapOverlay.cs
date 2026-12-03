using System.Collections.Generic;
using InfraTown.Building;
using InfraTown.Core;
using InfraTown.Grid;
using InfraTown.Power;
using InfraTown.Satisfaction;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace InfraTown.UI
{
    public sealed class TownMapOverlay : MonoBehaviour
    {
        [SerializeField] private BuildingManager buildings;
        [SerializeField] private TownHudAssist constructionGuide;
        [SerializeField] private Image powerCard;
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Sprite paper;
        [SerializeField] private Sprite warningIcon;
        [SerializeField] private Shader overlayShader;

        private static readonly Color Ink = new Color32(54, 49, 40, 255);
        private static readonly Color Warning = new Color32(143, 65, 22, 255);
        private static readonly Color32 PowerFill = new Color32(21, 151, 215, 84);
        private static readonly Color32 PositiveFill = new Color32(105, 198, 74, 82);
        private static readonly Color32 NegativeFill = new Color32(246, 133, 45, 84);
        private static readonly Color32 UnpoweredFill = new Color32(146, 144, 108, 69);
        private readonly HashSet<Vector2Int> range = new HashSet<Vector2Int>();
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int> triangles = new List<int>();
        private readonly List<Color32> colors = new List<Color32>();
        private readonly List<Vector2Int> candidates = new List<Vector2Int>();
        private readonly List<Vector2Int> suppliedCandidates = new List<Vector2Int>();
        private readonly List<Marker> markers = new List<Marker>();
        private int markerCount;
        private bool powerOpen;
        private bool dirty = true;
        private BuildingData selectedPlan;
        private BuildingInstance selected;
        private TMP_Text toggleLabel;
        private TMP_Text mapSummary;
        private TMP_Text mapDetail;
        private RectTransform legend;
        private RectTransform markerRoot;
        private GameObject surface;
        private Mesh mesh;
        private Material material;
        private Camera mapCamera;
        private Canvas canvas;
        private LightweightGridManager grid;
        private PowerManager power;

        private sealed class Marker
        {
            public Button Button;
            public BuildingInstance Building;
            public Vector3 Position;
        }

        private void Awake()
        {
            canvas = GetComponent<Canvas>();
            markerRoot = GamePauseMenu.SetFill(GamePauseMenu.CreateRect(transform, "Power Warning Markers"));
            markerRoot.SetAsFirstSibling();

            var card = powerCard.rectTransform;
            var button = card.gameObject.AddComponent<Button>();
            button.targetGraphic = powerCard;
            powerCard.raycastTarget = true;
            button.onClick.AddListener(TogglePowerMap);
            var hint = GamePauseMenu.CreateRect(card, "Power Map Tab", 184, 34);
            hint.anchorMin = hint.anchorMax = new Vector2(0.5f, 0);
            hint.anchoredPosition = new Vector2(0, -15);
            var tab = GamePauseMenu.AddImage(hint, Color.white, true);
            tab.sprite = paper;
            tab.type = Image.Type.Sliced;
            toggleLabel = MakeLabel(hint, "전력 지도 열기", 20);

            legend = GamePauseMenu.CreateRect(card, "Power Map Legend", 450, 128);
            legend.anchorMin = legend.anchorMax = new Vector2(1, 0);
            legend.pivot = new Vector2(1, 1);
            legend.anchoredPosition = new Vector2(0, -42);
            var background = GamePauseMenu.AddImage(legend, Color.white);
            background.sprite = paper;
            background.type = Image.Type.Sliced;
            mapSummary = MakeLabel(GamePauseMenu.CreateRect(legend, "Legend", 414, 37, 0, 33), "", 23);
            mapDetail = MakeLabel(GamePauseMenu.CreateRect(legend, "Power Details", 414, 63, 0, -21), "", 22);
            mapDetail.enableWordWrapping = true;
            legend.gameObject.SetActive(false);

            surface = new GameObject("Town Map Tile Overlay", typeof(MeshFilter), typeof(MeshRenderer));
            mesh = new Mesh { name = "Town Map Tiles", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.MarkDynamic();
            material = new Material(overlayShader);
            surface.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void Start()
        {
            mapCamera = Camera.main;
            grid = LightweightGridManager.Instance;
            power = PowerManager.Instance;
            if (grid != null)
            {
                grid.OnGridHoverChanged += OnHoverChanged;
                grid.OnGridClicked += InspectTile;
            }
            if (power != null) power.OnPowerDataChanged += OnPowerChanged;
            buildings.OnDragCellsChanged += OnDragChanged;
            buildings.OnPlacementModeChanged += OnPlacementChanged;
        }

        private void OnDestroy()
        {
            if (grid != null)
            {
                grid.OnGridHoverChanged -= OnHoverChanged;
                grid.OnGridClicked -= InspectTile;
            }
            if (power != null) power.OnPowerDataChanged -= OnPowerChanged;
            if (buildings != null)
            {
                buildings.OnDragCellsChanged -= OnDragChanged;
                buildings.OnPlacementModeChanged -= OnPlacementChanged;
            }
            Destroy(surface);
            Destroy(mesh);
            Destroy(material);
        }

        private void OnHoverChanged(Vector2Int cell) => dirty |= buildings.IsPlacingBuilding;
        private void OnPowerChanged(int used, int available) => dirty = true;
        private void OnDragChanged(IReadOnlyList<Vector2Int> cells) => dirty = true;

        private void OnPlacementChanged(bool placing)
        {
            if (placing && powerOpen) TogglePowerMap();
            dirty = true;
        }

        private void TogglePowerMap()
        {
            if (powerOpen == false && (power == null || buildings.IsPlacingBuilding)) return;
            powerOpen = !powerOpen;
            selected = null;
            toggleLabel.text = powerOpen ? "전력 지도 닫기" : "전력 지도 열기";
            legend.gameObject.SetActive(powerOpen);
            dirty = true;
        }

        public bool TryInspect(BuildingInstance building)
        {
            if (!powerOpen || building == null || building.Data == null || building.Data.IsRoad) return false;
            selected = building;
            RefreshPowerDetail();
            return true;
        }

        private void InspectTile(Vector2Int cell)
        {
            if (!powerOpen) return;
            var building = buildings.GetBuildingAt(cell);
            if (building != null && (!building.TryGetComponent<Collider>(out var collider) || !collider.enabled))
                TryInspect(building);
        }

        private void OnEnable()
        {
            if (surface != null) surface.SetActive(true);
        }

        private void OnDisable()
        {
            if (surface != null) surface.SetActive(false);
        }

        private void LateUpdate()
        {
            if (grid == null) return;
            if (selectedPlan != buildings.SelectedBuildingData)
            {
                selectedPlan = buildings.SelectedBuildingData;
                dirty = true;
            }
            if (dirty)
            {
                dirty = false;
                RebuildMap();
            }

            if (!powerOpen || mapCamera == null) return;
            Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            for (int i = 0; i < markerCount; i++)
            {
                var marker = markers[i];
                Vector3 viewport = mapCamera.WorldToViewportPoint(marker.Position);
                bool visible = viewport.z > 0 && viewport.x >= 0 && viewport.x <= 1 && viewport.y >= 0 && viewport.y <= 1;
                marker.Button.gameObject.SetActive(visible);
                if (visible && RectTransformUtility.ScreenPointToLocalPointInRectangle(markerRoot,
                    mapCamera.WorldToScreenPoint(marker.Position), uiCamera, out Vector2 position))
                    ((RectTransform)marker.Button.transform).anchoredPosition = position;
            }
        }

        private void RebuildMap()
        {
            range.Clear();
            vertices.Clear();
            triangles.Clear();
            colors.Clear();
            markerCount = 0;
            if (powerOpen) DrawPowerMap();
            else DrawImpact();
            for (int i = markerCount; i < markers.Count; i++) markers[i].Button.gameObject.SetActive(false);

            mesh.Clear();
            if (vertices.Count == 0) return;
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
        }

        private void DrawPowerMap()
        {
            constructionGuide.SetImpactPreview("");
            foreach (var pole in power.UtilityPoles)
                if (pole != null && pole.IsPowered)
                    IncludeRange(pole.GridPos, pole.GridSize, pole.SupplyRadius);

            DrawTiles(PowerFill);
            var loop = GameLoopManager.Instance;
            if (loop != null)
            {
                bool selectionExists = false;
                foreach (var building in loop.PlacedBuildings)
                {
                    if (building == null || building.Data == null || building.Data.IsRoad) continue;
                    if (building == selected) selectionExists = true;
                    if (!power.IsBuildingPowered(building)) AddWarningMarker(building);
                }
                if (!selectionExists) selected = null;
            }
            mapSummary.text = $"파란 칸은 공급 범위 · 전기 끊김 {markerCount}곳";
            RefreshPowerDetail();
        }

        private void RefreshPowerDetail()
        {
            mapDetail.text = selected == null
                ? (markerCount > 0 ? "지도에서 경고 표시를 누르면 이유를 볼 수 있어요." : "전기가 끊긴 건물이 없어요.")
                : $"{selected.Data.buildingName}\n{GetPowerStatus(selected)}";
        }

        private string GetPowerStatus(BuildingInstance building)
        {
            if (power.IsBuildingPowered(building)) return "전기가 들어오고 있어요.";
            if (building.Data.isPowerPole) return "전력이 부족해 이 전신주가 꺼졌어요.";
            if (!power.HasPowerGrid) return "전신주를 지어야 전기가 들어와요.";
            foreach (var pole in power.BlackedOutPoles)
                if (PowerManager.IsInSupplyRange(pole, building))
                    return "이곳에 전기를 보내는 전신주가 모두 꺼졌어요.";
            return "전신주 공급 범위 밖이에요.";
        }

        private void AddWarningMarker(BuildingInstance building)
        {
            if (markerCount == markers.Count)
            {
                var rect = GamePauseMenu.CreateRect(markerRoot, "Unpowered Building", 42, 42);
                var image = GamePauseMenu.AddImage(rect, Warning, true);
                var icon = GamePauseMenu.AddImage(GamePauseMenu.CreateRect(rect, "Warning", 28, 28), Color.white);
                icon.sprite = warningIcon;
                icon.preserveAspect = true;
                var button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                var newMarker = new Marker { Button = button };
                button.onClick.AddListener(() => TryInspect(newMarker.Building));
                markers.Add(newMarker);
            }
            var marker = markers[markerCount++];
            marker.Building = building;
            Vector3 pos = building.transform.position;
            foreach (var renderer in building.GetComponentsInChildren<Renderer>())
                pos.y = Mathf.Max(pos.y, renderer.bounds.max.y);
            marker.Position = pos + Vector3.up * 0.5f;
        }

        private void DrawImpact()
        {
            var data = buildings.SelectedBuildingData;
            if (data == null || Mathf.Abs(data.satisfactionImpact) <= 0.01f)
            {
                constructionGuide.SetImpactPreview("");
                return;
            }

            candidates.Clear();
            suppliedCandidates.Clear();
            if (buildings.IsDragPlacing)
            {
                for (int i = 0; i < buildings.DragCells.Count; i++)
                    if (buildings.IsDragCellValid(i)) candidates.Add(buildings.DragCells[i]);
            }
            else
            {
                Vector2Int cell = grid.HoveredGridPos;
                if (cell.x >= 0 && cell.y >= 0 && buildings.CanPlaceAt(data, cell, out _)) candidates.Add(cell);
            }

            if (candidates.Count == 0)
            {
                constructionGuide.SetImpactPreview("");
                return;
            }

            bool positive = data.satisfactionImpact > 0;
            Color32 activeOutline = positive ? new Color32(59, 200, 94, 240) : new Color32(245, 103, 42, 240);
            foreach (var cell in candidates)
            {
                IncludeRange(cell, Vector2Int.one, data.satisfactionRadius);
                if (!positive || power == null || power.IsAreaPowered(cell, data.GridSize)) suppliedCandidates.Add(cell);
            }
            bool needsPower = suppliedCandidates.Count < candidates.Count;
            Color32 potentialFill = positive ? PositiveFill : NegativeFill;
            DrawTiles(needsPower ? UnpoweredFill : potentialFill);

            int affected = 0, potential = 0;
            var loop = GameLoopManager.Instance;
            if (loop != null)
            {
                foreach (var house in loop.PlacedBuildings)
                {
                    if (house == null || house.Data == null || house.Data.category != BuildingType.Housing ||
                        !InAnyImpactRange(house.OriginGridPos, candidates, data.satisfactionRadius)) continue;
                    bool active = InAnyImpactRange(house.OriginGridPos, suppliedCandidates, data.satisfactionRadius);
                    if (active) affected++;
                    else potential++;
                    AddHouseOutline(house, active ? activeOutline : new Color32(227, 202, 125, 240));
                }
            }

            string effect = positive ? "좋은 영향" : "나쁜 영향";
            string summary = $"주변 주택 {affected}채에 {effect} 예상";
            if (potential > 0)
                summary = affected == 0 ? $"전기가 연결되면 주택 {potential}채에 좋은 영향" :
                    $"{summary} · 전기 연결 시 {potential}채 추가";
            else if (needsPower && affected == 0)
                summary = "전기가 연결되어야 좋은 영향을 줄 수 있어요.";
            constructionGuide.SetImpactPreview(summary);
        }

        private static bool InAnyImpactRange(Vector2Int house, List<Vector2Int> facilities, int radius)
        {
            foreach (var facility in facilities)
                if (SatisfactionManager.IsWithinImpactRadius(house, facility, radius)) return true;
            return false;
        }

        private void IncludeRange(Vector2Int origin, Vector2Int size, int radius)
        {
            int xEnd = Mathf.Min(grid.Width, origin.x + size.x + radius);
            int yEnd = Mathf.Min(grid.Height, origin.y + size.y + radius);
            for (int y = Mathf.Max(0, origin.y - radius); y < yEnd; y++)
                for (int x = Mathf.Max(0, origin.x - radius); x < xEnd; x++)
                    range.Add(new Vector2Int(x, y));
        }

        private void DrawTiles(Color32 color)
        {
            float size = grid.TileSize;
            foreach (var cell in range)
                AddQuad(cell.x * size + 0.035f, cell.y * size + 0.035f,
                    (cell.x + 1) * size - 0.035f, (cell.y + 1) * size - 0.035f, 0.035f, color);
        }

        private void AddHouseOutline(BuildingInstance house, Color32 color)
        {
            var start = (Vector2)house.OriginGridPos * grid.TileSize;
            var end = start + (Vector2)house.Data.GridSize * grid.TileSize;
            const float edge = 0.15f;
            AddQuad(start.x, start.y, end.x, start.y + edge, 0.065f, color);
            AddQuad(start.x, end.y - edge, end.x, end.y, 0.065f, color);
            AddQuad(start.x, start.y + edge, start.x + edge, end.y - edge, 0.065f, color);
            AddQuad(end.x - edge, start.y + edge, end.x, end.y - edge, 0.065f, color);
        }

        private void AddQuad(float left, float bottom, float right, float top, float height, Color32 color)
        {
            int i = vertices.Count;
            vertices.Add(new Vector3(left, height, bottom));
            vertices.Add(new Vector3(left, height, top));
            vertices.Add(new Vector3(right, height, top));
            vertices.Add(new Vector3(right, height, bottom));
            for (int j = 0; j < 4; j++) colors.Add(color);
            triangles.Add(i);
            triangles.Add(i + 1);
            triangles.Add(i + 2);
            triangles.Add(i);
            triangles.Add(i + 2);
            triangles.Add(i + 3);
        }

        private TMP_Text MakeLabel(RectTransform parent, string value, float size)
        {
            var rect = GamePauseMenu.SetFill(GamePauseMenu.CreateRect(parent, "Label"));
            var label = GamePauseMenu.CreateLabel(rect, value, size);
            label.font = font;
            label.color = Ink;
            label.enableAutoSizing = true;
            label.fontSizeMin = 16;
            label.fontSizeMax = size;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }
    }
}
