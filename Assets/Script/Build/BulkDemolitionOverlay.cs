using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UIEventSystem = UnityEngine.EventSystems.EventSystem;
using StandaloneInputModule = UnityEngine.EventSystems.StandaloneInputModule;
using InfraTown.UI;

namespace InfraTown.Building
{
    /// <summary>
    /// 일괄 철거 임시 UI (사용자 기획 2026-12-03, 사용자 2회 확인 — 씬·프리팹·팀원 파일 변경 없이 코드로 그림).
    /// ① '철거' 버튼: 씬에 'BulkDemolishButton'이라는 버튼이 있으면 그것을 쓰고, 없으면 건설 UI의 '인프라시설' 버튼을 복제해 그 오른쪽에 둠
    ///    (건설 UI가 없는 씬이면 화면 오른쪽 아래에 그림). 누르면 철거 모드 켜기/끄기.
    /// ② 철거 모드 동안 화면 아래 띠: '철거할 건물 N개' + [철거하기] [취소].
    /// ③ [철거하기] → 일시정지 메뉴와 같은 모양의 확인 창 'N개를 철거할까요?' [철거하기] [유지하기] (떠 있는 동안 시간 정지).
    /// 팀원 UI가 붙으면 BulkDemolitionManager의 createTemporaryUI를 끄면 그리지 않는다.
    /// </summary>
    public class BulkDemolitionOverlay : MonoBehaviour
    {
        public const string ModeButtonName = "BulkDemolishButton";
        public const string ModeButtonLabel = "철거";
        public const string ConfirmTitle = "일괄 철거";

        private static readonly Color BarColor = new Color32(34, 40, 46, 235);
        private static readonly Color DangerColor = new Color32(134, 50, 43, 255);
        private static readonly Color ActiveButtonTint = new Color32(255, 179, 163, 255);

        /// <summary>철거 모드 켜기/끄기 버튼 (복제했거나 씬에 있던 것)</summary>
        public Button ModeButton { get; private set; }
        /// <summary>복제·직접 그린 버튼인지 (씬에 있던 버튼이면 false)</summary>
        public bool ModeButtonCreated { get; private set; }

        /// <summary>철거 모드 동안 보이는 아래 띠</summary>
        public RectTransform Bar { get; private set; }
        public TextMeshProUGUI SelectionText { get; private set; }
        public Button BarConfirmButton { get; private set; }
        public Button BarCancelButton { get; private set; }

        /// <summary>확인 창 (떠 있을 때만 켜짐)</summary>
        public GameObject ConfirmWindow { get; private set; }
        public TextMeshProUGUI ConfirmMessage { get; private set; }
        public Button ConfirmDemolishButton { get; private set; }
        public Button ConfirmKeepButton { get; private set; }
        public bool IsConfirmOpen => ConfirmWindow != null && ConfirmWindow.activeSelf;

        private BulkDemolitionManager _manager;
        private GameObject _canvas;
        private Color _modeButtonColor = Color.white;
        private bool _pausedTime;
        private float _searchUntil;

        private void Start()
        {
            _manager = GetComponent<BulkDemolitionManager>();
            if (_manager == null) _manager = BulkDemolitionManager.Instance;
            if (_manager == null) { enabled = false; return; }
            BuildCanvas();
            _manager.OnModeChanged += HandleModeChanged;
            _manager.OnSelectionChanged += HandleSelectionChanged;
            _searchUntil = Time.unscaledTime + 2f; // 건설 UI가 Start에서 인프라 버튼을 만들 때까지 잠깐 기다림
            TryCreateModeButton(false);
            Refresh();
        }

        private void OnDestroy()
        {
            if (_manager != null)
            {
                _manager.OnModeChanged -= HandleModeChanged;
                _manager.OnSelectionChanged -= HandleSelectionChanged;
            }
            ReleasePause();
            if (ModeButtonCreated && ModeButton != null) Destroy(ModeButton.gameObject);
        }

        private void Update()
        {
            if (ModeButton == null && _manager != null) TryCreateModeButton(Time.unscaledTime >= _searchUntil);
            if (Time.unscaledTime <= _overlapCheckUntil && Time.unscaledTime >= _nextOverlapCheck) { _nextOverlapCheck = Time.unscaledTime + 0.25f; AvoidOverlapNow(); }
            // 다른 이유로 모드가 꺼졌는데 확인 창이 남아 있으면 닫음
            if (IsConfirmOpen && (_manager == null || !_manager.IsActive)) CloseConfirm();
        }


        // ───────────────────────── 다른 버튼과 겹침 피하기 (자체 QA 7회차) ─────────────────────────
        // 2Park 1: 복제한 '철거' 버튼의 오른쪽이 팀원 UI의 도움말 [?] 버튼(시간 UI 쪽, 실행 중에 생김)에 가려졌음 →
        // 만든 버튼이 다른 버튼과 겹치면 왼쪽 끝은 그대로 두고 겹치지 않을 만큼 너비를 줄인다 (원래 너비의 50% 아래로는 안 줄임).
        // 다른 UI가 나중에 생길 수 있어 처음 몇 초 동안 0.25초마다 다시 확인한다.
        private float _overlapCheckUntil = -1f, _nextOverlapCheck;
        private const float OverlapGap = 6f;

        /// <summary>테스트용: 지금 바로 겹침을 확인해 고침. 줄였으면 true</summary>
        public bool AvoidOverlapNow()
        {
            if (!ModeButtonCreated || ModeButton == null || !ModeButton.gameObject.activeInHierarchy) return false;
            Canvas.ForceUpdateCanvases();
            var rt = (RectTransform)ModeButton.transform;
            Rect mine = WorldRect(rt);
            float bestRight = mine.xMax;
            foreach (var other in FindObjectsOfType<Selectable>())
            {
                if (other == ModeButton || !other.isActiveAndEnabled || other.transform.IsChildOf(rt) || rt.IsChildOf(other.transform)) continue;
                if (!(other.transform is RectTransform ort)) continue;
                Rect r = WorldRect(ort);
                if (r.width <= 0f || r.height <= 0f || !r.Overlaps(mine)) continue;
                // 오른쪽에서 걸친 것만 (왼쪽 끝을 지키며 줄일 수 있는 경우)
                if (r.xMin > mine.xMin) bestRight = Mathf.Min(bestRight, r.xMin - OverlapGap * Mathf.Abs(rt.lossyScale.x));
            }
            if (bestRight >= mine.xMax - 0.01f) return false;
            float scale = Mathf.Abs(rt.lossyScale.x) < 1e-5f ? 1f : Mathf.Abs(rt.lossyScale.x);
            float oldW = rt.rect.width, newW = (bestRight - mine.xMin) / scale;
            if (newW < oldW * 0.5f) return false;
            rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, newW);
            rt.anchoredPosition -= new Vector2((oldW - newW) * rt.pivot.x, 0f); // 왼쪽 끝 유지
            return true;
        }

        private static Rect WorldRect(RectTransform t)
        {
            var c = new Vector3[4];
            t.GetWorldCorners(c);
            return Rect.MinMaxRect(Mathf.Min(c[0].x, c[2].x), Mathf.Min(c[0].y, c[2].y), Mathf.Max(c[0].x, c[2].x), Mathf.Max(c[0].y, c[2].y));
        }
        // ───────────────────────── 버튼 ─────────────────────────

        private void TryCreateModeButton(bool allowFallback)
        {
            // 팀원이 씬에 만든 버튼이 있으면 그것을 씀
            var existing = GameObject.Find(ModeButtonName);
            if (existing != null && existing.TryGetComponent(out Button sceneButton))
            {
                Use(sceneButton, false);
                return;
            }

            var infra = BuildingUIManager.Instance != null ? BuildingUIManager.Instance.InfrastructureButton : null;
            if (infra != null)
            {
                Use(CloneNextTo(infra), true);
                return;
            }

            if (allowFallback) Use(CreateFallbackButton(), true);
        }

        private void Use(Button button, bool created)
        {
            ModeButton = button;
            ModeButtonCreated = created;
            if (button == null) return;
            if (button.targetGraphic != null) _modeButtonColor = button.targetGraphic.color;
            if (created) _overlapCheckUntil = Time.unscaledTime + 5f;
            button.onClick.AddListener(() => _manager?.Toggle());
            Refresh();
        }

        /// <summary>인프라 버튼을 복제해 같은 줄 오른쪽(버튼 간격만큼)에 둔다. 글자는 '철거', 다른 자식(아이콘)은 숨김</summary>
        private static Button CloneNextTo(Button template)
        {
            var templateRect = (RectTransform)template.transform;
            var clone = Instantiate(template, template.transform.parent);
            clone.name = ModeButtonName + " (auto)";
            clone.onClick = new Button.ButtonClickedEvent(); // 복제된 인스펙터 연결(인프라 목록 열기 등)을 버림
            clone.interactable = true;

            // 간격: 같은 줄에서 바로 왼쪽 버튼과의 거리 (없으면 버튼 너비 + 16)
            float spacing = templateRect.rect.width + 16f;
            float nearestLeft = float.NegativeInfinity;
            foreach (Transform sibling in templateRect.parent)
            {
                if (sibling == templateRect || sibling == clone.transform || !(sibling is RectTransform rt) || sibling.GetComponent<Button>() == null) continue;
                if (Mathf.Abs(rt.anchoredPosition.y - templateRect.anchoredPosition.y) > 1f) continue;
                if (rt.anchoredPosition.x < templateRect.anchoredPosition.x - 1f && rt.anchoredPosition.x > nearestLeft) nearestLeft = rt.anchoredPosition.x;
            }
            if (!float.IsNegativeInfinity(nearestLeft)) spacing = templateRect.anchoredPosition.x - nearestLeft;
            var cloneRect = (RectTransform)clone.transform;
            cloneRect.anchoredPosition = templateRect.anchoredPosition + new Vector2(spacing, 0f);
            clone.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);

            var label = clone.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = ModeButtonLabel;
            foreach (Transform child in clone.transform)
                if (label == null || (child != label.transform && !label.transform.IsChildOf(child))) child.gameObject.SetActive(false);
            return clone;
        }

        /// <summary>건설 UI가 없는 씬: 화면 오른쪽 아래에 직접 그림</summary>
        private Button CreateFallbackButton()
        {
            if (_canvas == null) return null;
            var rect = GamePauseMenu.CreateRect(_canvas.transform, ModeButtonName + " (auto)", 120, 48);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(-24f, 24f);
            return CreateSmallButton(rect, ModeButtonLabel, DangerColor, Color.white, null);
        }

        // ───────────────────────── 띠·확인 창 ─────────────────────────

        private void BuildCanvas()
        {
            var confirmationStyle = BuildingUIManager.Instance?.DemolitionConfirmationUI;
            var skin = confirmationStyle?.MenuSkin;
            bool styled = skin?.IsConfigured == true;

            if (UIEventSystem.current == null)
                new GameObject("EventSystem", typeof(UIEventSystem), typeof(StandaloneInputModule)).transform.SetParent(transform, false);

            _canvas = new GameObject("Bulk Demolition Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvas.transform.SetParent(transform, false);
            var canvas = _canvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900; // 게임 UI 위, 일시정지 메뉴(1100) 아래
            var scaler = _canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            // 아래 띠
            Bar = GamePauseMenu.CreateRect(_canvas.transform, "Bulk Demolition Bar", 680, 76);
            Bar.anchorMin = Bar.anchorMax = Bar.pivot = new Vector2(0.5f, 0f);
            Bar.anchoredPosition = new Vector2(0f, 150f);
            var barBackground = GamePauseMenu.AddImage(Bar, styled ? Color.white : BarColor, true);
            if (styled)
            {
                barBackground.sprite = confirmationStyle.CardSprite;
                barBackground.type = Image.Type.Sliced;
            }
            SelectionText = GamePauseMenu.CreateLabel(GamePauseMenu.CreateRect(Bar, "Selection", 360, 56, -130, 0), "", 20);
            SelectionText.alignment = TextAlignmentOptions.MidlineLeft;
            if (styled) SelectionText.color = GamePauseMenu.MenuInk;
            SelectionText.enableWordWrapping = true;
            BarConfirmButton = CreateActionButton(Bar, "철거하기", 140, 138, 0, OpenConfirm, skin);
            DemolitionConfirmation.StyleDestructiveButton(BarConfirmButton);
            BarCancelButton = CreateActionButton(Bar, "취소", 102, 267, 0, () => _manager?.Exit(), skin);
            UiAccessibility.Attach(Bar);
            Bar.gameObject.SetActive(false);

            // 확인 창
            var backdrop = GamePauseMenu.SetFill(GamePauseMenu.CreateRect(_canvas.transform, "Bulk Demolition Confirm"));
            GamePauseMenu.AddImage(backdrop, new Color(.10f, .12f, .09f, .62f), true);
            var panel = GamePauseMenu.CreatePanel(backdrop, ConfirmTitle, 314, skin);
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 550);
            ConfirmMessage = GamePauseMenu.CreateLabel(GamePauseMenu.CreateRect(panel, "Message", 468, 110, 0, 16), "", 23);
            if (styled) ConfirmMessage.color = GamePauseMenu.MenuInk;
            ConfirmMessage.enableWordWrapping = true;
            ConfirmKeepButton = CreateActionButton(panel, "유지하기", 188, -106, -99, CloseConfirm, skin);
            ConfirmDemolishButton = CreateActionButton(panel, "철거하기", 188, 106, -99, ConfirmDemolition, skin);
            DemolitionConfirmation.StyleDestructiveButton(ConfirmDemolishButton);
            GamePauseMenu.LinkNavigation(ConfirmKeepButton, ConfirmDemolishButton);
            var keepNavigation = ConfirmKeepButton.navigation;
            keepNavigation.selectOnRight = ConfirmDemolishButton;
            ConfirmKeepButton.navigation = keepNavigation;
            var demolishNavigation = ConfirmDemolishButton.navigation;
            demolishNavigation.selectOnLeft = ConfirmKeepButton;
            ConfirmDemolishButton.navigation = demolishNavigation;
            UiAccessibility.Attach(panel, fitWindow: true);
            ConfirmWindow = backdrop.gameObject;
            ConfirmWindow.SetActive(false);
        }

        private static Button CreateActionButton(Transform parent, string title, float width, float x, float y,
            UnityEngine.Events.UnityAction action, GamePauseMenu.MenuSkin skin)
        {
            var button = GamePauseMenu.CreateButton(parent, title, y, action, 48, skin);
            var rect = (RectTransform)button.transform;
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            rect.anchoredPosition = new Vector2(x, y);
            return button;
        }

        private static Button CreateSmallButton(RectTransform rect, string title, Color background, Color text, UnityEngine.Events.UnityAction action)
        {
            var image = GamePauseMenu.AddImage(rect, background, true);
            var label = GamePauseMenu.CreateLabel(GamePauseMenu.SetFill(GamePauseMenu.CreateRect(rect, "Label")), title, 19);
            label.color = text;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            if (action != null) button.onClick.AddListener(action);
            return button;
        }

        /// <summary>띠의 [철거하기]: 고른 게 있으면 확인 창을 띄움 (없으면 안내 토스트)</summary>
        public void OpenConfirm()
        {
            if (_manager == null || !_manager.IsActive) return;
            int count = _manager.SelectedCount;
            if (count == 0)
            {
                ToastUIManager.Instance?.ShowToast(BulkDemolitionManager.EmptySelectionError);
                return;
            }
            int building = _manager.SelectedUnderConstructionCount;
            ConfirmMessage.text = building > 0
                ? $"건물 {count}개를 철거할까요?\n공사 중인 {building}개는 바로 취소되고 건설비는 돌려받지 못해요."
                : $"건물 {count}개를 철거할까요?\n철거를 시작하면 바로 쓸 수 없게 돼요.";
            ConfirmWindow.SetActive(true);
            if (!_pausedTime && InfraTown.TimeSystem.TimeManager.Instance != null)
            {
                InfraTown.TimeSystem.TimeManager.Instance.RequestEventPause(this);
                _pausedTime = true;
            }
            UIEventSystem.current?.SetSelectedGameObject(ConfirmKeepButton.gameObject);
        }

        /// <summary>확인 창 [유지하기]: 창만 닫음 (고른 것과 철거 모드는 그대로)</summary>
        public void CloseConfirm()
        {
            if (ConfirmWindow != null) ConfirmWindow.SetActive(false);
            ReleasePause();
            UIEventSystem.current?.SetSelectedGameObject(null);
        }

        /// <summary>확인 창 [철거하기]: 한 번에 철거</summary>
        public void ConfirmDemolition()
        {
            CloseConfirm();
            _manager?.ConfirmDemolition();
        }

        private void ReleasePause()
        {
            if (!_pausedTime) return;
            _pausedTime = false;
            InfraTown.TimeSystem.TimeManager.Instance?.ReleaseEventPause(this);
        }

        // ───────────────────────── 갱신 ─────────────────────────

        private void HandleModeChanged(bool active)
        {
            if (!active) CloseConfirm();
            Refresh();
        }

        private void HandleSelectionChanged(int count) => Refresh();

        private void Refresh()
        {
            bool active = _manager != null && _manager.IsActive;
            if (Bar != null) Bar.gameObject.SetActive(active);
            if (SelectionText != null && _manager != null)
            {
                int count = _manager.SelectedCount;
                int building = _manager.SelectedUnderConstructionCount;
                SelectionText.text = count == 0
                    ? "철거할 건물을 클릭하거나 끌어서 고르세요\n(오른쪽 클릭: 나가기)"
                    : building > 0 ? $"철거할 건물 {count}개 (공사 중 {building}개)" : $"철거할 건물 {count}개";
            }
            if (BarConfirmButton != null) BarConfirmButton.interactable = active && _manager.SelectedCount > 0;
            if (ModeButton != null && ModeButton.targetGraphic != null)
                ModeButton.targetGraphic.color = active ? ActiveButtonTint : _modeButtonColor;
        }
    }
}
