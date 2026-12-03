using System;
using System.Collections.Generic;
using UnityEngine;
using InfraTown.Grid;

namespace InfraTown.Building
{
    /// <summary>
    /// 일괄 철거 (사용자 기획 2026-12-03): 철거 모드에 들어가 철거할 건물을 클릭(선택/해제)하거나 끌어서(사각형 안 전부) 고른 뒤
    /// 확인하면 한 번에 철거한다. 건물마다 BuildingInstance.TryDemolish()와 같다 — 도로·전신주는 즉시, 일반 건물은 철거 기간,
    /// 공사 중은 즉시 취소·환불 없음, 이미 철거 중인 건물은 고를 수 없음.
    /// UI(팀원 1)는 Enter/Exit/Toggle, ConfirmDemolition과 이벤트를 쓴다. 씬에 없으면 GameLoopManager.Start가 추가하고,
    /// createTemporaryUI가 켜져 있으면 코드로 그리는 임시 버튼·띠·확인 창(BulkDemolitionOverlay, 사용자 2회 확인)을 붙인다.
    /// 나가기: 취소 버튼·오른쪽 클릭(드래그 중 오른쪽 클릭은 드래그만 취소). 건설 모드에 들어가거나 게임 오버·튜토리얼이 막으면 자동으로 나감.
    /// </summary>
    public class BulkDemolitionManager : MonoBehaviour
    {
        public static BulkDemolitionManager Instance { get; private set; }

        /// <summary>지금 철거 모드인지 (매니저가 없으면 false)</summary>
        public static bool IsActiveNow => Instance != null && Instance.IsActive;

        public const string GameOverError = "게임이 끝나 건물을 철거할 수 없습니다.";
        public const string EmptySelectionError = "철거할 건물을 먼저 골라 주세요.";

        [Tooltip("코드로 그리는 임시 버튼·선택 띠·확인 창을 붙일지 (팀원 UI를 연결하면 끔)")]
        [SerializeField] private bool createTemporaryUI = true;
        [Tooltip("고른 건물 표시 색 (머티리얼 색에 곱함)")]
        [SerializeField] private Color selectionTint = new Color(1f, 0.62f, 0.2f, 1f);
        [Tooltip("드래그·마우스를 올린 범위 표시 색")]
        [SerializeField] private Color areaHighlightColor = new Color(1f, 0.55f, 0.1f, 0.45f);

        public bool CreateTemporaryUI => createTemporaryUI;
        public Color SelectionTint => selectionTint;

        /// <summary>철거 모드인지</summary>
        public bool IsActive { get; private set; }

        private readonly List<BuildingInstance> _selected = new List<BuildingInstance>();

        /// <summary>고른 건물 (고른 순서)</summary>
        public IReadOnlyList<BuildingInstance> Selected { get { Prune(); return _selected; } }

        public int SelectedCount { get { Prune(); return _selected.Count; } }

        /// <summary>고른 건물 중 공사 중인 것 (철거하면 즉시 취소·환불 없음)</summary>
        public int SelectedUnderConstructionCount
        {
            get { Prune(); int n = 0; foreach (var b in _selected) if (b.IsUnderConstruction) n++; return n; }
        }

        /// <summary>마지막으로 거절된 이유 (UI 안내용)</summary>
        public string LastError { get; private set; }

        /// <summary>철거 모드 켜짐/꺼짐</summary>
        public event Action<bool> OnModeChanged;
        /// <summary>고른 건물 수가 바뀜</summary>
        public event Action<int> OnSelectionChanged;
        /// <summary>확인해서 철거함 (철거한 수, 못 한 수)</summary>
        public event Action<int, int> OnBulkDemolished;

        private LightweightGridManager _grid;
        private BuildingManager _buildings;
        private GridHighlightController _highlight;

        private void Awake()
        {
            if (Instance != null && Instance != this) { InfraTown.Core.SingletonGuard.RemoveDuplicate(this, Instance); return; }
            Instance = this;
        }

        private void Start()
        {
            Hook();
            if (createTemporaryUI && Application.isPlaying && GetComponent<BulkDemolitionOverlay>() == null)
                gameObject.AddComponent<BulkDemolitionOverlay>();
        }

        private void OnEnable()
        {
            BuildingInstance.OnBuildingDestroyed += HandleBuildingDestroyed;
            BuildingInstance.OnPhaseChanged += HandlePhaseChanged;
            Hook();
        }

        private void OnDisable()
        {
            BuildingInstance.OnBuildingDestroyed -= HandleBuildingDestroyed;
            BuildingInstance.OnPhaseChanged -= HandlePhaseChanged;
            Unhook();
        }

        private void OnDestroy()
        {
            if (Instance == this) { ClearSelection(); Instance = null; }
        }

        /// <summary>그리드·건설 매니저 이벤트 구독 (매니저가 늦게 생기면 다음에 다시 시도)</summary>
        private void Hook()
        {
            if (_grid == null && LightweightGridManager.Instance != null)
            {
                _grid = LightweightGridManager.Instance;
                _grid.OnGridDragStarted += HandleDragStarted;
                _grid.OnGridDragUpdated += HandleDragUpdated;
                _grid.OnGridDragEnded += HandleDragEnded;
                _grid.OnGridDragCanceled += HideHighlight;
                _grid.OnGridHoverChanged += HandleHover;
            }
            if (_buildings == null && BuildingManager.Instance != null)
            {
                _buildings = BuildingManager.Instance;
                _buildings.OnPlacementModeChanged += HandlePlacementModeChanged;
            }
        }

        private void Unhook()
        {
            if (_grid != null)
            {
                _grid.OnGridDragStarted -= HandleDragStarted;
                _grid.OnGridDragUpdated -= HandleDragUpdated;
                _grid.OnGridDragEnded -= HandleDragEnded;
                _grid.OnGridDragCanceled -= HideHighlight;
                _grid.OnGridHoverChanged -= HandleHover;
                _grid = null;
            }
            if (_buildings != null)
            {
                _buildings.OnPlacementModeChanged -= HandlePlacementModeChanged;
                _buildings = null;
            }
        }

        private void Update()
        {
            if (_grid == null || _buildings == null) Hook();
            if (!IsActive) return;

            // 게임 오버·튜토리얼이 막으면 나감
            if (!BuildingInstance.CanDemolishNow || InfraTown.EventSystem.TutorialDialogues.BlocksBuildingClick) { Exit(); return; }

            // 오른쪽 클릭 → 나가기 (드래그 중이면 그리드가 드래그만 취소)
            bool dragging = _grid != null && _grid.IsDragging;
            if (!dragging && Input.GetMouseButtonDown(1) && !InfraTown.Core.PointerGuard.IsPointerOverUI()) Exit();
        }

        // ───────────────────────── 모드 ─────────────────────────

        /// <summary>철거 모드로 들어감. 게임 오버·튜토리얼 중이면 false (LastError, 토스트)</summary>
        public bool Enter()
        {
            if (IsActive) return true;
            Hook();
            if (!BuildingInstance.CanDemolishNow) return Reject(GameOverError);
            if (InfraTown.EventSystem.TutorialDialogues.BlocksBuildingClick)
                return Reject(InfraTown.EventSystem.TutorialDialogues.Instance?.CurrentHint() ?? "지금은 철거 모드를 쓸 수 없습니다.");

            if (_buildings != null && _buildings.IsBuildMode) _buildings.CancelBuildingMode();
            InfraTown.UI.BuildingUIManager.Instance?.HideBuildingDetailsImmediately();

            LastError = null;
            IsActive = true;
            OnModeChanged?.Invoke(true);
            InfraTown.UI.ToastUIManager.Instance?.ShowToast("철거 모드: 철거할 건물을 클릭하거나 끌어서 고르세요.", false);
            return true;
        }

        /// <summary>철거 모드에서 나감 (고른 것은 철거하지 않고 모두 해제)</summary>
        public void Exit()
        {
            if (!IsActive) return;
            ClearSelection();
            HideHighlight();
            IsActive = false;
            OnModeChanged?.Invoke(false);
        }

        /// <summary>버튼용: 켜져 있으면 나가고, 꺼져 있으면 들어감</summary>
        public void Toggle()
        {
            if (IsActive) Exit();
            else Enter();
        }

        private bool Reject(string reason)
        {
            LastError = reason;
            InfraTown.UI.ToastUIManager.Instance?.ShowToast(reason);
            return false;
        }

        // ───────────────────────── 선택 ─────────────────────────

        /// <summary>일괄 철거로 고를 수 있는 건물인지 (이미 철거 중이거나 게임 오버면 false)</summary>
        public static bool CanSelect(BuildingInstance building) =>
            building != null && building.Data != null && !building.IsDemolishing && BuildingInstance.CanDemolishNow;

        public bool IsSelected(BuildingInstance building) => building != null && _selected.Contains(building);

        /// <summary>고름 (철거 모드가 아니거나 고를 수 없으면 false)</summary>
        public bool Select(BuildingInstance building)
        {
            if (!IsActive || !CanSelect(building) || _selected.Contains(building)) return false;
            _selected.Add(building);
            building.SetDemolitionSelected(true, selectionTint);
            OnSelectionChanged?.Invoke(SelectedCount);
            return true;
        }

        /// <summary>고른 것을 해제</summary>
        public bool Deselect(BuildingInstance building)
        {
            if (building == null || !_selected.Remove(building)) return false;
            building.SetDemolitionSelected(false, selectionTint);
            OnSelectionChanged?.Invoke(SelectedCount);
            return true;
        }

        /// <summary>클릭: 골라져 있으면 해제, 아니면 고름. 바뀌었으면 true</summary>
        public bool ToggleSelection(BuildingInstance building) =>
            IsSelected(building) ? Deselect(building) : Select(building);

        /// <summary>
        /// 그 칸을 클릭한 것처럼 선택/해제 — 도로 위 전신주가 있으면 전신주 (전신주를 고른 뒤 같은 칸을 다시 누르면 해제, 아래 도로는 끌어서 고름)
        /// </summary>
        public bool ToggleAt(Vector2Int cell) => ToggleSelection(BuildingManager.Instance?.GetBuildingAt(cell));

        /// <summary>
        /// 사각형(두 칸을 꼭짓점으로, 끝 칸 포함) 안에 한 칸이라도 걸친 건물을 전부 고른다(도로와 그 위 전신주 모두).
        /// 안의 고를 수 있는 건물이 이미 전부 골라져 있으면 반대로 전부 해제한다. 바뀐 건물 수를 돌려줌
        /// </summary>
        public int SelectArea(Vector2Int a, Vector2Int b)
        {
            if (!IsActive) return 0;
            var inArea = GetBuildingsInArea(a, b);
            var selectable = inArea.FindAll(CanSelect);
            if (selectable.Count == 0) return 0;

            bool allSelected = selectable.TrueForAll(IsSelected);
            int changed = 0;
            foreach (var building in selectable)
            {
                if (allSelected) { if (_selected.Remove(building)) { building.SetDemolitionSelected(false, selectionTint); changed++; } }
                else if (!_selected.Contains(building)) { _selected.Add(building); building.SetDemolitionSelected(true, selectionTint); changed++; }
            }
            if (changed > 0) OnSelectionChanged?.Invoke(SelectedCount);
            return changed;
        }

        /// <summary>사각형 안에 한 칸이라도 걸친 건물 (중복 없이, 시작 칸에서 가까운 순)</summary>
        public static List<BuildingInstance> GetBuildingsInArea(Vector2Int a, Vector2Int b)
        {
            var result = new List<BuildingInstance>();
            var manager = BuildingManager.Instance;
            if (manager == null) return result;
            int xMin = Mathf.Max(0, Mathf.Min(a.x, b.x)), xMax = Mathf.Max(a.x, b.x);
            int yMin = Mathf.Max(0, Mathf.Min(a.y, b.y)), yMax = Mathf.Max(a.y, b.y);
            var seen = new HashSet<BuildingInstance>();
            var cells = new List<Vector2Int>();
            for (int x = xMin; x <= xMax; x++)
                for (int y = yMin; y <= yMax; y++)
                    cells.Add(new Vector2Int(x, y));
            cells.Sort((p, q) => (Mathf.Abs(p.x - a.x) + Mathf.Abs(p.y - a.y)).CompareTo(Mathf.Abs(q.x - a.x) + Mathf.Abs(q.y - a.y)));
            foreach (var cell in cells)
            {
                var pole = manager.GetRoadPoleAt(cell);
                if (pole != null && seen.Add(pole)) result.Add(pole);
                var occupant = manager.GetOccupantAt(cell);
                if (occupant != null && seen.Add(occupant)) result.Add(occupant);
            }
            return result;
        }

        /// <summary>고른 것을 모두 해제</summary>
        public void ClearSelection()
        {
            if (_selected.Count == 0) return;
            foreach (var building in _selected)
                if (building != null) building.SetDemolitionSelected(false, selectionTint);
            _selected.Clear();
            OnSelectionChanged?.Invoke(0);
        }

        // ───────────────────────── 철거 ─────────────────────────

        /// <summary>
        /// 확인: 고른 건물을 한 번에 철거하고(각각 TryDemolish) 철거 모드에서 나간다. 철거한 수를 돌려줌.
        /// 아무것도 안 골랐거나 게임 오버면 0 (LastError, 모드는 그대로)
        /// </summary>
        public int ConfirmDemolition()
        {
            if (!IsActive) return 0;
            Prune();
            if (!BuildingInstance.CanDemolishNow) { Reject(GameOverError); return 0; }
            if (_selected.Count == 0) { Reject(EmptySelectionError); return 0; }

            var targets = new List<BuildingInstance>(_selected);
            ClearSelection();
            int done = 0, failed = 0;
            foreach (var building in targets)
            {
                if (building != null && building.TryDemolish()) done++;
                else failed++;
            }
            LastError = null;
            Exit();
            OnBulkDemolished?.Invoke(done, failed);
            InfraTown.UI.ToastUIManager.Instance?.ShowToast(failed == 0
                ? $"건물 {done}개 철거를 시작했습니다."
                : $"건물 {done}개 철거를 시작했고, {failed}개는 철거하지 못했습니다.", failed > 0);
            Debug.Log($"[BulkDemolition] 일괄 철거: {done}개, 못 함 {failed}개");
            return done;
        }

        // ───────────────────────── 입력·표시 ─────────────────────────

        private void HandleDragStarted(Vector2Int cell)
        {
            if (!IsActive) return;
            ShowArea(cell, cell);
        }

        private void HandleDragUpdated(Vector2Int start, Vector2Int current)
        {
            if (!IsActive) return;
            ShowArea(start, current);
        }

        private void HandleDragEnded(Vector2Int start, Vector2Int end)
        {
            if (!IsActive) return;
            HideHighlight();
            if (start == end) ToggleAt(start);
            else SelectArea(start, end);
        }

        private void HandleHover(Vector2Int cell)
        {
            if (!IsActive || (_grid != null && _grid.IsDragging)) return;
            var building = BuildingManager.Instance?.GetBuildingAt(cell);
            if (building == null || building.Data == null) { HideHighlight(); return; }
            var size = building.Data.GridSize;
            ShowArea(building.OriginGridPos, building.OriginGridPos + size - Vector2Int.one);
        }

        private void ShowArea(Vector2Int a, Vector2Int b)
        {
            if (_highlight == null) _highlight = FindObjectOfType<GridHighlightController>();
            if (_highlight == null) return;
            int xMin = Mathf.Min(a.x, b.x), yMin = Mathf.Min(a.y, b.y);
            _highlight.ShowHighlightArea(xMin, yMin, Mathf.Abs(a.x - b.x) + 1, Mathf.Abs(a.y - b.y) + 1);
            _highlight.SetColor(areaHighlightColor); // 처음 보일 때 표시 오브젝트가 만들어지므로 그 뒤에 색
        }

        private void HideHighlight()
        {
            if (_highlight != null && IsActive) _highlight.HideHighlight();
        }

        private void HandlePlacementModeChanged(bool placing)
        {
            if (placing) Exit(); // 건설 모드로 바꾸면 철거 모드는 끝
        }

        private void HandleBuildingDestroyed(BuildingInstance building)
        {
            if (building != null && _selected.Remove(building)) OnSelectionChanged?.Invoke(SelectedCount);
        }

        private void HandlePhaseChanged(BuildingInstance building)
        {
            // 다른 경로(정보창 철거 등)로 철거가 시작된 건물은 선택에서 뺌
            if (building != null && building.IsDemolishing && _selected.Contains(building)) Deselect(building);
        }

        /// <summary>사라진 건물 참조를 뺌</summary>
        private void Prune()
        {
            _selected.RemoveAll(b => b == null);
        }
    }
}
