using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using InfraTown.Building;
using InfraTown.Grid;
using InfraTown.Satisfaction;
using InfraTown.Services;
using DG.Tweening;
using InfraTown.UI;

namespace InfraTown.UI
{
    public class BuildingUIManager : MonoBehaviour
    {
        public static BuildingUIManager Instance { get; private set; } //[cite: 18]

        [Header("Action UI (정보/철거 버튼 패널)")]
        public GameObject actionPanel; //[cite: 18]
        public Button btnInfo; //[cite: 18]
        public Button btnDemolish; //[cite: 18]
        [SerializeField] private DemolitionConfirmation demolitionConfirmation;
        [SerializeField] private TownMapOverlay townMapOverlay;

        [Header("1단계: 크기 선택 서브 메뉴 패널")]
        [SerializeField] private GameObject buildSubMenuPanel; //[cite: 18]
        [SerializeField] private CanvasGroup subMenuCanvasGroup; //[cite: 18]

        [Header("2단계: 건물 목록 선택 패널 (신규 연결)")]
        [SerializeField] private GameObject buildingListPanel;      // 건물 슬롯들이 들어갈 배경 패널
        [SerializeField] private Transform buildingSlotContainer;   // HorizontalLayoutGroup이 붙은 부모 Transform
        [SerializeField] private BuildingSlotUI buildingSlotPrefab; // BuildingSlotUI가 붙은 슬롯 프리팹
        [SerializeField] private bool showCatalogOnCategoryClick;
        [SerializeField] private Sprite selectedCategorySprite;
        [SerializeField] private Color selectedCategoryTint = new Color(0.86f, 0.83f, 0.68f);

        [Header("Info UI (상세 정보 팝업 패널)")]
        public GameObject infoPanel; //[cite: 18]
        public CanvasGroup infoPanelCanvasGroup; //[cite: 18]

        [Header("Category Main Buttons (메인 시설 카테고리 버튼)")]
        [SerializeField] private Button btnFacility;   // 편의시설[cite: 18]
        [SerializeField] private Button btnEssential;  // 필수시설[cite: 18]
        [SerializeField] private Button btnNimbys;     // 혐오시설[cite: 18]
        [SerializeField] private Button btnHousing;    // 주택시설[cite: 18]

        [Tooltip("인프라(도로·전신주) 버튼. 비워 두면 게임 시작 때 주택 버튼을 복제해 줄 끝에 자동으로 만든다 (2026-11-25, 도로 접근 규칙 때문에 필요)")]
        [SerializeField] private Button btnInfrastructure;
        [SerializeField] private string infrastructureLabel = "인프라시설";

        /// <summary>인프라(도로·전신주) 카테고리 버튼 (씬에 없으면 자동으로 만든 복제 버튼)</summary>
        public Button InfrastructureButton => btnInfrastructure;
        internal DemolitionConfirmation DemolitionConfirmationUI => demolitionConfirmation;

        [Header("Sub Buttons (크기 선택 버튼)")]
        [SerializeField] private Button smallButton;   // Small (1x1)[cite: 18]
        [SerializeField] private Button mediumButton;  // Medium (2x2)[cite: 18]
        [SerializeField] private Button largeButton;   // Large (3x3)[cite: 18]
        [SerializeField] private Button cancelButton;  // Cancel (취소)[cite: 18]

        [Header("Building Info Elements")]
        public TextMeshProUGUI txtBuildingName; //[cite: 18]
        public Image imgBuildingIcon; //[cite: 18]
        public TextMeshProUGUI txtCategory; //[cite: 18]
        public TextMeshProUGUI txtPower; //[cite: 18]
        public TextMeshProUGUI txtCost; //[cite: 18]
        [SerializeField] private TextMeshProUGUI txtMonthlyCost;
        public TextMeshProUGUI txtDescription; //[cite: 18]
        [SerializeField] private bool showHousingDetails;
        public Button btnCloseInfo; //[cite: 18]

        private BuildingInstance _selectedBuilding; //[cite: 18]
        private LightweightGridManager _grid;
        private int _buildingSelectionFrame = -1;
        private Camera _mainCamera; //[cite: 18]

        private BuildingType _currentSelectedCategory = BuildingType.Facility; //[cite: 18]
        private Button _lastClickedCategoryButton; //[cite: 18]
        private Image _highlightedCategory;
        private Color _categoryColor;
        private ScrollRect _catalogScroll;
        private float _catalogMaxWidth;
        private List<RectTransform> _subButtonRects = new List<RectTransform>(); //[cite: 18]
        private List<Vector2> _subButtonOriginPositions = new List<Vector2>(); //[cite: 18]
        private Sequence _buildMenuSequence; //[cite: 18]
        private bool _isBuildMenuOpen = false; //[cite: 18]

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; } //[cite: 18]
            Instance = this; //[cite: 18]
            _mainCamera = Camera.main; //[cite: 18]

            Button[] subBtns = { smallButton, mediumButton, largeButton, cancelButton }; //[cite: 18]
            foreach (var btn in subBtns)
            {
                if (btn != null)
                {
                    RectTransform rt = btn.GetComponent<RectTransform>();
                    _subButtonRects.Add(rt);
                    _subButtonOriginPositions.Add(rt.anchoredPosition);
                }
            }

            if (buildSubMenuPanel != null && subMenuCanvasGroup == null) //[cite: 18]
            {
                subMenuCanvasGroup = buildSubMenuPanel.GetComponent<CanvasGroup>();
                if (subMenuCanvasGroup == null)
                    subMenuCanvasGroup = buildSubMenuPanel.AddComponent<CanvasGroup>();
            }

            if (buildSubMenuPanel != null) buildSubMenuPanel.SetActive(false); //[cite: 18]
            if (buildingListPanel != null) buildingListPanel.SetActive(false);
            if (showCatalogOnCategoryClick && buildingSlotContainer is RectTransform content && buildingListPanel != null)
                ConfigureCatalogScroll(content);

            // 메인 카테고리 버튼 이벤트
            if (btnFacility != null) btnFacility.onClick.AddListener(() => OnClickCategoryMainButton(btnFacility, BuildingType.Facility)); //[cite: 18]
            if (btnEssential != null) btnEssential.onClick.AddListener(() => OnClickCategoryMainButton(btnEssential, BuildingType.Essential)); //[cite: 18]
            if (btnNimbys != null) btnNimbys.onClick.AddListener(() => OnClickCategoryMainButton(btnNimbys, BuildingType.Nimbys)); //[cite: 18]
            if (btnHousing != null) btnHousing.onClick.AddListener(() => OnClickCategoryMainButton(btnHousing, BuildingType.Housing)); //[cite: 18]

            // 인프라(도로·전신주): 건물은 도로에 맞닿아야 지어지므로 도로를 고를 버튼이 꼭 있어야 한다
            if (btnInfrastructure == null) btnInfrastructure = CreateInfrastructureButton();
            if (btnInfrastructure != null) btnInfrastructure.onClick.AddListener(() => OnClickCategoryMainButton(btnInfrastructure, BuildingType.Infrastructure));

            // 크기 서브 버튼 이벤트
            if (cancelButton != null) cancelButton.onClick.AddListener(CloseBuildMenu); //[cite: 18]
            if (smallButton != null) smallButton.onClick.AddListener(() => OnSelectBuildingSize(BuildingSizeType.Small)); //[cite: 18]
            if (mediumButton != null) mediumButton.onClick.AddListener(() => OnSelectBuildingSize(BuildingSizeType.Medium)); //[cite: 18]
            if (largeButton != null) largeButton.onClick.AddListener(() => OnSelectBuildingSize(BuildingSizeType.Large)); //[cite: 18]
        }

        /// <summary>
        /// 씬에 인프라 버튼이 없을 때 기존 카테고리 버튼(주택 → 불쾌 → 필수 → 편의 순으로 있는 것)을 복제해
        /// 같은 줄 오른쪽 끝(버튼 간격만큼 옆)에 만든다. 글자는 infrastructureLabel, 글자 말고 붙은 표시 아이콘은 숨긴다.
        /// 씬 파일은 바꾸지 않는다 (플레이 중에만 생김)
        /// </summary>
        private Button CreateInfrastructureButton()
        {
            var categoryButtons = new List<Button>();
            foreach (var b in new[] { btnFacility, btnEssential, btnNimbys, btnHousing }) if (b != null) categoryButtons.Add(b);
            if (categoryButtons.Count == 0) return null;

            Button template = btnHousing != null ? btnHousing : categoryButtons[categoryButtons.Count - 1];
            var templateRect = template.GetComponent<RectTransform>();
            Button clone = Instantiate(template, template.transform.parent);
            clone.name = "InfrastructureButton (auto)";
            clone.onClick.RemoveAllListeners();
            clone.interactable = true;

            // 위치: 같은 부모·같은 줄에 있는 카테고리 버튼 중 가장 오른쪽 + 버튼 간격
            var cloneRect = clone.GetComponent<RectTransform>();
            if (cloneRect != null && templateRect != null)
            {
                var xs = new List<float>();
                foreach (var b in categoryButtons)
                {
                    var rt = b.GetComponent<RectTransform>();
                    if (rt != null && rt.parent == templateRect.parent && Mathf.Abs(rt.anchoredPosition.y - templateRect.anchoredPosition.y) < 1f)
                        xs.Add(rt.anchoredPosition.x);
                }
                xs.Sort();
                float spacing = templateRect.rect.width + 16f;
                for (int i = 1; i < xs.Count; i++)
                {
                    float gap = xs[i] - xs[i - 1];
                    if (gap > 1f && gap < spacing) spacing = gap;
                }
                float rightmost = xs.Count > 0 ? xs[xs.Count - 1] : templateRect.anchoredPosition.x;
                cloneRect.anchoredPosition = new Vector2(rightmost + spacing, templateRect.anchoredPosition.y);
                clone.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
            }

            // 글자는 '인프라시설'로, 주택 표시 아이콘 같은 다른 자식은 숨김
            var label = clone.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = infrastructureLabel;
            foreach (Transform child in clone.transform)
            {
                if (label == null || (child != label.transform && !label.transform.IsChildOf(child))) child.gameObject.SetActive(false);
            }
            return clone;
        }

        private void ConfigureCatalogScroll(RectTransform content)
        {
            var viewport = (RectTransform)buildingListPanel.transform;
            _catalogMaxWidth = viewport.rect.width;
            var mask = buildingListPanel.AddComponent<RectMask2D>();
            if (content.TryGetComponent(out HorizontalLayoutGroup layout))
                mask.padding = new Vector4(layout.padding.left, 0f, layout.padding.right, 0f);

            _catalogScroll = buildingListPanel.AddComponent<ScrollRect>();
            _catalogScroll.viewport = viewport;
            _catalogScroll.content = content;
            _catalogScroll.vertical = false;
            _catalogScroll.movementType = ScrollRect.MovementType.Clamped;
            _catalogScroll.scrollSensitivity = 45f;
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(0f, 0.5f);
            content.anchoredPosition = Vector2.zero;
        }

        private void Start()
        {
            if (btnInfo != null) btnInfo.onClick.AddListener(ShowInfoPanel); //[cite: 18]
            if (btnDemolish != null) btnDemolish.onClick.AddListener(DemolishSelectedBuilding); //[cite: 18]
            if (btnCloseInfo != null) btnCloseInfo.onClick.AddListener(CloseAllUI); //[cite: 18]

            _grid = LightweightGridManager.Instance;
            if (_grid != null) _grid.OnGridClicked += DismissActionsOnEmptyTile;
            CloseAllUI(); //[cite: 18]
        }

        private void OnDestroy()
        {
            if (_grid != null) _grid.OnGridClicked -= DismissActionsOnEmptyTile;
        }

        public void CancelConstruction()
        {
            CloseBuildMenu();
            BuildingManager.Instance?.CancelBuildingMode();
        }

        // ==========================================
        // 1단계: 카테고리 버튼 클릭 (편의/필수/혐오/주택)
        // ==========================================
        private void OnClickCategoryMainButton(Button clickedBtn, BuildingType category)
        {
            clickedBtn.transform.DOKill(); //[cite: 18]
            clickedBtn.transform.localScale = Vector3.one; //[cite: 18]
            clickedBtn.transform.DOPunchScale(Vector3.one * 0.2f, 0.25f, 10, 1f); //[cite: 18]

            if (showCatalogOnCategoryClick)
            {
                ToggleCategoryCatalog(clickedBtn, category);
                return;
            }

            CloseBuildingListPanel();

            if (_isBuildMenuOpen && _lastClickedCategoryButton == clickedBtn) //[cite: 18]
            {
                CloseBuildMenu(); //[cite: 18]
                _lastClickedCategoryButton = null; //[cite: 18]
                return;
            }

            _currentSelectedCategory = category; //[cite: 18]
            _lastClickedCategoryButton = clickedBtn; //[cite: 18]

            // 해당 카테고리에 존재하는 크기 버튼만 활성화
            UpdateSizeButtonAvailability(category);

            OpenBuildMenu(); //[cite: 18]
        }

        private void ToggleCategoryCatalog(Button clickedButton, BuildingType category)
        {
            if (buildingListPanel == null || BuildingManager.Instance == null) return;

            BuildingManager.Instance.CancelBuildingMode();
            if (buildingListPanel.activeSelf && _lastClickedCategoryButton == clickedButton)
            {
                CloseBuildMenu();
                return;
            }

            _lastClickedCategoryButton = clickedButton;
            var buildings = BuildingManager.Instance.GetBuildingsByCategory(category);
            if (buildings.Count == 0)
            {
                CloseBuildMenu();
                ToastUIManager.Instance?.ShowToast("이 분류에는 등록된 시설이 없습니다.");
                return;
            }

            ShowBuildingListPanel(buildings);
            if (buildingListPanel.activeSelf) HighlightCategory(clickedButton.image);
        }

        private void HighlightCategory(Image categoryImage)
        {
            if (_highlightedCategory != null)
            {
                _highlightedCategory.overrideSprite = null;
                _highlightedCategory.color = _categoryColor;
            }

            _highlightedCategory = selectedCategorySprite != null ? categoryImage : null;
            if (_highlightedCategory != null)
            {
                _categoryColor = _highlightedCategory.color;
                _highlightedCategory.color = selectedCategoryTint;
                _highlightedCategory.overrideSprite = selectedCategorySprite;
            }
        }

        private void UpdateSizeButtonAvailability(BuildingType category)
        {
            if (BuildingManager.Instance == null) return;

            if (smallButton != null)
                smallButton.interactable = BuildingManager.Instance.GetBuildingsByCategoryAndSize(category, BuildingSizeType.Small).Count > 0;

            if (mediumButton != null)
                mediumButton.interactable = BuildingManager.Instance.GetBuildingsByCategoryAndSize(category, BuildingSizeType.Medium).Count > 0;

            if (largeButton != null)
                largeButton.interactable = BuildingManager.Instance.GetBuildingsByCategoryAndSize(category, BuildingSizeType.Large).Count > 0;
        }

        public void OpenBuildMenu()
        {
            _isBuildMenuOpen = true; //[cite: 18]
            _buildMenuSequence?.Kill(); //[cite: 18]
            _buildMenuSequence = DOTween.Sequence().SetUpdate(true); // 시간 정지 중에도 (자체 QA 2026-12-16)

            buildSubMenuPanel.SetActive(true); //[cite: 18]

            if (subMenuCanvasGroup != null) //[cite: 18]
            {
                subMenuCanvasGroup.alpha = 0f;
                _buildMenuSequence.Join(subMenuCanvasGroup.DOFade(1f, 0.2f));
            }

            for (int i = 0; i < _subButtonRects.Count; i++) //[cite: 18]
            {
                RectTransform rt = _subButtonRects[i];
                Vector2 targetPos = _subButtonOriginPositions[i];
                Vector2 startPos = targetPos - new Vector2(0, 45f);

                rt.DOKill();
                rt.anchoredPosition = startPos;
                rt.localScale = Vector3.zero;

                float delay = i * 0.05f;
                _buildMenuSequence.Insert(delay, rt.DOScale(Vector3.one, 0.35f).SetEase(Ease.OutBack, 2.5f));
                _buildMenuSequence.Insert(delay, rt.DOAnchorPos(targetPos, 0.35f).SetEase(Ease.OutCubic));
            }
        }

        public void CloseBuildMenu()
        {
            CloseBuildingListPanel();
            HighlightCategory(null);
            _lastClickedCategoryButton = null;

            if (!_isBuildMenuOpen) return; //[cite: 18]
            _isBuildMenuOpen = false; //[cite: 18]

            _buildMenuSequence?.Kill(); //[cite: 18]
            _buildMenuSequence = DOTween.Sequence().SetUpdate(true); // 시간 정지 중에도 (자체 QA 2026-12-16)

            for (int i = 0; i < _subButtonRects.Count; i++) //[cite: 18]
            {
                RectTransform rt = _subButtonRects[i];
                _buildMenuSequence.Join(rt.DOScale(Vector3.zero, 0.15f).SetEase(Ease.InBack));
            }

            if (subMenuCanvasGroup != null) //[cite: 18]
                _buildMenuSequence.Join(subMenuCanvasGroup.DOFade(0f, 0.15f));

            _buildMenuSequence.OnComplete(() =>
            {
                buildSubMenuPanel.SetActive(false);
                for (int i = 0; i < _subButtonRects.Count; i++)
                    _subButtonRects[i].anchoredPosition = _subButtonOriginPositions[i];
            });
        }

        // ==========================================
        // 2단계: 크기 클릭 -> 필터링된 건물 슬롯 UI 생성
        // ==========================================
        private void OnSelectBuildingSize(BuildingSizeType sizeType)
        {
            if (BuildingManager.Instance == null) return;

            List<BuildingData> filteredBuildings = BuildingManager.Instance.GetBuildingsByCategoryAndSize(_currentSelectedCategory, sizeType);

            if (filteredBuildings.Count == 0)
            {
                Debug.LogWarning($"[BuildingUIManager] 조건에 맞는 건물 DB가 없습니다. ({_currentSelectedCategory} / {sizeType})");
                return;
            }

            ShowBuildingListPanel(filteredBuildings);
        }

        private void ShowBuildingListPanel(List<BuildingData> buildings)
        {
            if (buildingListPanel == null || buildingSlotContainer == null || buildingSlotPrefab == null) return;

            // 이전 슬롯 삭제
            foreach (Transform child in buildingSlotContainer)
            {
                child.DOKill();
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }

            buildingListPanel.SetActive(true);

            // 작성하신 BuildingSlotUI.SetupSlot() 호출하여 슬롯 세팅
            for (int i = 0; i < buildings.Count; i++)
            {
                BuildingSlotUI slot = Instantiate(buildingSlotPrefab, buildingSlotContainer);
                slot.SetupSlot(buildings[i]); //
                UiAccessibility.Attach((RectTransform)slot.transform);

                // DOTween 순차적 팝업 연출
                slot.transform.localScale = Vector3.zero;
                slot.transform.DOScale(Vector3.one, 0.3f)
                    .SetUpdate(true)
                    .SetDelay(i * 0.05f)
                    .SetEase(Ease.OutBack);
            }

            if (_catalogScroll != null)
            {
                RectTransform content = _catalogScroll.content;
                LayoutRebuilder.ForceRebuildLayoutImmediate(content);
                _catalogScroll.viewport.SetSizeWithCurrentAnchors(
                    RectTransform.Axis.Horizontal, Mathf.Min(_catalogMaxWidth, content.rect.width));
                _catalogScroll.StopMovement();
                _catalogScroll.horizontalNormalizedPosition = 0f;
            }
        }

        private void CloseBuildingListPanel()
        {
            if (buildingListPanel != null && buildingListPanel.activeSelf)
            {
                buildingListPanel.SetActive(false);
            }
        }

        // ==========================================
        // 기존 건물 클릭, 정보창, 철거 제어 유지
        // ==========================================
        public void OnBuildingClicked(BuildingInstance building)
        {
            if (townMapOverlay != null && townMapOverlay.TryInspect(building))
            {
                if (actionPanel != null) actionPanel.SetActive(false);
                return;
            }
            _selectedBuilding = building; //[cite: 18]
            _buildingSelectionFrame = Time.frameCount;
            if (infoPanel != null) infoPanel.SetActive(false); //[cite: 18]

            if (actionPanel != null) //[cite: 18]
            {
                actionPanel.transform.DOKill();
                actionPanel.SetActive(true);
                actionPanel.transform.position = _mainCamera.WorldToScreenPoint(building.transform.position);
                actionPanel.transform.localScale = Vector3.zero;
                // SetUpdate(true): 시간이 멈춰 있어도(튜토리얼·일시정지) 열림 — 없으면 크기 0인 채 안 보였음 (2026-11-26, 사용자 2회 확인)
                actionPanel.transform.DOScale(Vector3.one, 0.3f).SetEase(Ease.OutBack).SetUpdate(true);
            }
        }

        private void DismissActionsOnEmptyTile(Vector2Int cell)
        {
            if (!isActiveAndEnabled || actionPanel == null || !actionPanel.activeInHierarchy) return;

            // 높이가 있는 건물을 누르면 같은 입력의 그리드 광선은 뒤쪽 빈 칸에 닿을 수 있다.
            if (_buildingSelectionFrame == Time.frameCount) return;

            var buildings = BuildingManager.Instance;
            if (buildings == null || buildings.GetBuildingAt(cell) != null) return;

            _selectedBuilding = null;
            HidePanel(actionPanel);
        }

        private void ShowInfoPanel()
        {
            if (_selectedBuilding == null || _selectedBuilding.Data == null) return; //[cite: 18]

            if (actionPanel != null) actionPanel.SetActive(false); //[cite: 18]
            if (infoPanel != null) infoPanel.SetActive(true); //[cite: 18]

            BuildingData data = _selectedBuilding.Data; //[cite: 18]

            if (txtBuildingName != null) txtBuildingName.text = data.buildingName; //[cite: 18]

            if (imgBuildingIcon != null) //[cite: 18]
            {
                if (data.buildingIcon != null)
                {
                    imgBuildingIcon.sprite = data.buildingIcon;
                    imgBuildingIcon.gameObject.SetActive(true);
                }
                else
                {
                    imgBuildingIcon.gameObject.SetActive(false);
                }
            }

            if (txtMonthlyCost != null)
            {
                if (txtCategory != null) txtCategory.text = GetCategoryName(data.category);
                if (txtPower != null) txtPower.text = $"{data.requiredPower} kW";
                if (txtCost != null) txtCost.text = BuildingManager.FormatBuildingCost(data.constructionCost);
                txtMonthlyCost.text = BuildingManager.FormatBuildingCost(data.maintenanceCost);
            }
            else
            {
                if (txtCategory != null) txtCategory.text = $"<b>분류:</b> {GetCategoryName(data.category)}";
                if (txtPower != null) txtPower.text = $"<b>전력 소비:</b> {data.requiredPower} kW";
                if (txtCost != null) txtCost.text = $"<b>유지비:</b> {BuildingManager.FormatBuildingCost(data.maintenanceCost)}/월\n<b>건설비:</b> {BuildingManager.FormatBuildingCost(data.constructionCost)}";
            }
            if (txtDescription != null)
            {
                txtDescription.text = showHousingDetails && data.category == BuildingType.Housing
                    ? GetHousingDescription(_selectedBuilding, data.description)
                    : data.description;
                UiAccessibility.ResetReadingPosition(txtDescription);
            }

            if (infoPanelCanvasGroup != null) //[cite: 18]
            {
                infoPanelCanvasGroup.alpha = 0f;
                infoPanelCanvasGroup.DOFade(1f, 0.25f).SetUpdate(true);
            }

            if (infoPanel != null) //[cite: 18]
            {
                infoPanel.transform.localScale = Vector3.one * 0.8f;
                infoPanel.transform.DOScale(Vector3.one, 0.4f).SetEase(Ease.OutBack).SetUpdate(true); // 자체 QA 2026-12-16: 시간이 멈춘·느린 동안에도 다 열리게 (작업 창과 같음)
            }
        }

        private static readonly ServiceType[] HousingServices =
        {
            ServiceType.Hospital, ServiceType.School, ServiceType.FireStation,
            ServiceType.Police, ServiceType.Convenience
        };

        private static string GetHousingDescription(BuildingInstance building, string description)
        {
            var text = new StringBuilder();
            text.AppendLine("주택 생활 정보");
            if (building.TryGetComponent<HousingInstance>(out var housing))
            {
                float score = housing.CurrentSatisfaction;
                var state = SatisfactionManager.Instance?.GetState(score);
                string stateLabel = state == SatisfactionState.Good ? " / 좋음" :
                    state == SatisfactionState.Bad ? " / 나쁨" : state.HasValue ? " / 보통" : "";
                text.AppendLine($"주민 만족도  {score:0.#}%{stateLabel}");
            }

            var services = ServiceAccessibilityManager.Instance;
            if (services != null)
            {
                foreach (var service in HousingServices)
                {
                    string access = !services.HasService(service) ? "미설치" :
                        !services.HasPoweredService(service) ? "전력 부족으로 이용 불가" :
                        $"{services.GetAccessTime(building, service):0.#}분";
                    text.AppendLine($"{TownFeatureUI.ServiceName(service)}  {access}");
                }
            }
            if (!string.IsNullOrWhiteSpace(description)) text.AppendLine().Append(description);
            return text.ToString().TrimEnd();
        }

        private void DemolishSelectedBuilding()
        {
            var building = _selectedBuilding;
            if (building == null || !BuildingInstance.CanDemolishNow) return;

            if (demolitionConfirmation != null)
                demolitionConfirmation.Show(building, () => Demolish(building));
            else
                Demolish(building);
        }

        private void Demolish(BuildingInstance building)
        {
            // 기능 코드의 철거: 철거 기간(1~3주)·공사 중 즉시 취소·게임 오버 뒤 철거 금지
            if (building != null && building.TryDemolish() && _selectedBuilding == building)
                _selectedBuilding = null;
            CloseAllUI();
        }

        public bool TryCancelDemolition() =>
            demolitionConfirmation != null && demolitionConfirmation.CancelIfOpen();

        public void HideBuildingDetailsImmediately()
        {
            TryCancelDemolition();
            _selectedBuilding = null;
            var eventSystem = UnityEngine.EventSystems.EventSystem.current;
            var selected = eventSystem != null ? eventSystem.currentSelectedGameObject : null;
            if (selected != null &&
                ((actionPanel != null && selected.transform.IsChildOf(actionPanel.transform)) ||
                 (infoPanel != null && selected.transform.IsChildOf(infoPanel.transform))))
                eventSystem.SetSelectedGameObject(null);

            infoPanelCanvasGroup?.DOKill();
            HidePanel(actionPanel);
            HidePanel(infoPanel);
        }

        private static void HidePanel(GameObject panel)
        {
            if (panel == null) return;
            panel.transform.DOKill();
            panel.SetActive(false);
        }

        public void CloseAllUI()
        {
            TryCancelDemolition();
            if (actionPanel != null && actionPanel.activeSelf) //[cite: 18]
            {
                actionPanel.transform.DOKill();
                actionPanel.transform.DOScale(Vector3.zero, 0.2f).SetEase(Ease.InBack).SetUpdate(true)
                    .OnComplete(() => actionPanel.SetActive(false));
            }

            if (infoPanel != null && infoPanel.activeSelf) //[cite: 18]
            {
                infoPanel.transform.DOKill();
                if (infoPanelCanvasGroup != null)
                {
                    infoPanelCanvasGroup.DOKill();
                    infoPanelCanvasGroup.DOFade(0f, 0.2f).SetUpdate(true);
                }
                infoPanel.transform.DOScale(Vector3.zero, 0.25f).SetEase(Ease.InBack).SetUpdate(true)
                    .OnComplete(() => infoPanel.SetActive(false));
            }

            CloseBuildMenu(); //[cite: 18]
        }

        private string GetCategoryName(BuildingType type)
        {
            return type switch //[cite: 18]
            {
                BuildingType.Essential => "필수 시설",
                BuildingType.Facility => "편의 시설",
                BuildingType.Nimbys => "불쾌 시설",
                BuildingType.Housing => "주택",
                BuildingType.Infrastructure => "인프라",
                _ => "미분류"
            };
        }
    }
}
