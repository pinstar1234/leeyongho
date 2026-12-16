using UnityEngine;
using UnityEngine.UI;
using TMPro;
using InfraTown.Satisfaction;
using InfraTown.Population;
using InfraTown.Economy;
using InfraTown.Power;
using InfraTown.Gas;
using InfraTown.Services;
using InfraTown.TimeSystem;
using DG.Tweening; // ★ DOTween 네임스페이스 추가

namespace InfraTown.UI
{
    public class OverviewUI : MonoBehaviour
    {
        [Header("전체 UI 패널 제어")]
        [SerializeField] private GameObject overviewPanel; // 전체 UI 창 패널
        [SerializeField] private BuildingUIManager buildingUI;
        [SerializeField] private Button closeButton;       // 닫기 버튼
        [SerializeField] private RectTransform windowRect; // ★ 슬라이드될 실제 팝업창(Window)의 RectTransform
        [SerializeField] private CanvasGroup dimCanvasGroup;// ★ 뒷배경 어두운 DimBackDrop의 CanvasGroup

        [Header("애니메이션 설정")]
        [SerializeField] private float slideDuration = 0.4f; // 슬라이드 속도
        [SerializeField] private Ease slideInEase = Ease.OutCubic; // 들어올 때 감속 효과
        [SerializeField] private Ease slideOutEase = Ease.InCubic; // 나갈 때 가속 효과

        [Header("1. 전기 현황")]
        [SerializeField] private TextMeshProUGUI powerText;

        [Header("1-1. 다음 달 전력 구매량 조절 (Slider)")]
        [SerializeField] private TextMeshProUGUI powerPurchaseText;
        [SerializeField] private Slider powerSlider;
        [SerializeField] private TextMeshProUGUI gasPurchaseText;
        [SerializeField] private Slider gasSlider;

        [Header("2. 인구 현황")]
        [SerializeField] private TextMeshProUGUI populationText;

        [Header("3. 재정 및 지원금 조절 (Slider)")]
        [SerializeField] private TextMeshProUGUI subsidyText;
        [SerializeField] private Slider subsidySlider;
        [SerializeField] private string moneyUnit = "만 원"; // 자금 단위는 만 원 (사용자 확인 2026-12-16)

        [Header("4. 만족도 및 불만 사항")]
        [SerializeField] private TextMeshProUGUI satisfactionText;
        [SerializeField] private Image satisfactionFaceImage;
        [SerializeField] private TextMeshProUGUI complaintsText;

        [Header("5. 치안 및 필수/편의 시설 접근 시간")]
        [SerializeField] private TextMeshProUGUI patrolCountText;
        [SerializeField] private TextMeshProUGUI hospitalTimeText;
        [SerializeField] private TextMeshProUGUI fireStationTimeText;
        [SerializeField] private TextMeshProUGUI convenienceTimeText;

        [SerializeField] private bool separateMetricLabels;
        [SerializeField] private Color warningColor = new Color32(255, 102, 102, 255);

        [Header("전체 현황 탭")]
        [SerializeField] private Button[] overviewTabs;
        [SerializeField] private GameObject[] overviewPages;
        [SerializeField] private RectTransform selectedTabUnderline;
        [SerializeField] private Sprite selectedTabSprite;
        [SerializeField] private Color selectedTabColor = new Color32(62, 104, 83, 255);
        [SerializeField] private Color tabColor = new Color32(44, 67, 87, 255);

        private Vector2 _windowTargetPos; // 화면 중앙 원래 위치 (보통 Vector2.zero)
        private float _slideDistance = 1400f; // 오른쪽으로 빠져나갈 거리 (화면 너비 기준)
        private Tween _slideTween;
        private Tween _fadeTween;
        private GasManager _gas;

        private void Awake()
        {
            // Window의 원래 목표 위치 기억 (화면 중앙 정렬일 경우 (0,0))
            if (windowRect != null)
            {
                _windowTargetPos = windowRect.anchoredPosition;
            }
        }

        private void Start()
        {
            if (closeButton != null)
                closeButton.onClick.AddListener(HideOverview);

            if (subsidySlider != null)
                subsidySlider.onValueChanged.AddListener(OnSubsidySliderChanged);

            if (powerSlider != null)
                powerSlider.onValueChanged.AddListener(OnPowerSliderChanged);

            if (gasSlider != null) gasSlider.onValueChanged.AddListener(OnGasSliderChanged);
            TryBindGas();
            RegisterTabs(overviewTabs, overviewPages, 2);
            RegisterEvents();
            UiColorTheme.Changed += RefreshAllData;

            if (overviewPanel != null)
                overviewPanel.SetActive(false);
        }

        // 자체 QA 2026-12-16: 가스 매니저가 실행 중에 늦게 붙는 씬(2Park 1)에서는 Start에 없어 가스 슬라이더·문구가 동작하지 않았음 → 쓸 때마다 다시 찾음
        private void TryBindGas()
        {
            if (_gas != null || GasManager.Instance == null) return;
            _gas = GasManager.Instance;
            if (gasPurchaseText != null) _gas.OnGasDataChanged += UpdateGasUI;
        }

        private void RegisterTabs(Button[] buttons, GameObject[] pages, int selected)
        {
            if (buttons == null || pages == null || buttons.Length == 0 || buttons.Length != pages.Length) return;

            for (int i = 0; i < buttons.Length; i++)
            {
                int index = i;
                buttons[i].onClick.AddListener(() => SelectTab(buttons, pages, index));
            }
            SelectTab(buttons, pages, Mathf.Clamp(selected, 0, pages.Length - 1));
        }

        private void SelectTab(Button[] buttons, GameObject[] pages, int selected)
        {
            for (int i = 0; i < pages.Length; i++)
            {
                bool active = i == selected;
                pages[i].SetActive(active);
                if (buttons[i].targetGraphic != null)
                    buttons[i].targetGraphic.color = active ? selectedTabColor : tabColor;
                if (selectedTabSprite != null && buttons[i].image != null)
                    buttons[i].image.overrideSprite = active ? selectedTabSprite : null;
            }

            if (selectedTabUnderline != null)
                selectedTabUnderline.SetParent(buttons[selected].transform, false);
        }

        private void OnDestroy()
        {
            UiColorTheme.Changed -= RefreshAllData;
            UnregisterEvents();
            if (_gas != null) _gas.OnGasDataChanged -= UpdateGasUI;
            _slideTween?.Kill();
            _fadeTween?.Kill();
        }

        private void RegisterEvents()
        {
            if (SatisfactionManager.Instance != null)
                SatisfactionManager.Instance.OnSatisfactionChanged += UpdateSatisfactionUI;

            if (PopulationManager.Instance != null)
                PopulationManager.Instance.OnPopulationChanged += UpdatePopulationUI;

            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.OnSubsidyAmountChanged += UpdateSubsidyUI;
                EconomyManager.Instance.OnMoneyChanged += (balance, change) => RefreshAllData();
            }

            if (PowerManager.Instance != null)
            {
                PowerManager.Instance.OnPowerDataChanged += (used, available) => UpdatePowerUI();
            }

            if (ServiceAccessibilityManager.Instance != null)
            {
                ServiceAccessibilityManager.Instance.OnServiceMetricsUpdated += UpdateServiceMetricsUI;
            }
        }

        private void UnregisterEvents()
        {
            if (SatisfactionManager.Instance != null)
                SatisfactionManager.Instance.OnSatisfactionChanged -= UpdateSatisfactionUI;

            if (PopulationManager.Instance != null)
                PopulationManager.Instance.OnPopulationChanged -= UpdatePopulationUI;

            if (EconomyManager.Instance != null)
                EconomyManager.Instance.OnSubsidyAmountChanged -= UpdateSubsidyUI;

            if (ServiceAccessibilityManager.Instance != null)
                ServiceAccessibilityManager.Instance.OnServiceMetricsUpdated -= UpdateServiceMetricsUI;
        }

        // ==========================================
        // ★ 오른쪽에서 왼쪽으로 부드럽게 슬라이드 등장
        // ==========================================
        public void ShowOverview()
        {
            if (overviewPanel == null || windowRect == null) return;

            buildingUI?.HideBuildingDetailsImmediately();
            overviewPanel.SetActive(true);
            TimeManager.Instance?.RequestEventPause(this);
            RefreshAllData();

            // 이전 트윈 제거
            _slideTween?.Kill();
            _fadeTween?.Kill();

            // 1. Window 위치를 화면 오른쪽 바깥으로 즉시 이동
            Vector2 startPos = _windowTargetPos + new Vector2(_slideDistance, 0f);
            windowRect.anchoredPosition = startPos;

            // 2. 오른쪽 바깥에서 원래 중앙 위치로 스르륵 이동 (SetUpdate(true)로 일시정지 중에도 작동)
            _slideTween = windowRect.DOAnchorPos(_windowTargetPos, slideDuration)
                .SetEase(slideInEase)
                .SetUpdate(true); // ★ 시간 정지 상태에서도 애니메이션 정상 재생

            // 3. 뒷배경 어두운 DimBackDrop 페이드 인
            if (dimCanvasGroup != null)
            {
                dimCanvasGroup.alpha = 0f;
                _fadeTween = dimCanvasGroup.DOFade(1f, slideDuration * 0.8f).SetUpdate(true);
            }
        }

        // ==========================================
        // ★ 오른쪽으로 스르륵 빠져나가며 닫히기
        // ==========================================
        public void HideOverview()
        {
            if (overviewPanel == null || windowRect == null) return;

            _slideTween?.Kill();
            _fadeTween?.Kill();

            Vector2 exitPos = _windowTargetPos + new Vector2(_slideDistance, 0f);

            // 1. 오른쪽 화면 밖으로 이동
            _slideTween = windowRect.DOAnchorPos(exitPos, slideDuration * 0.8f)
                .SetEase(slideOutEase)
                .SetUpdate(true)
                .OnComplete(() =>
                {
                    overviewPanel.SetActive(false);
                    TimeManager.Instance?.ReleaseEventPause(this);
                });

            // 2. 뒷배경 페이드 아웃
            if (dimCanvasGroup != null)
            {
                _fadeTween = dimCanvasGroup.DOFade(0f, slideDuration * 0.6f).SetUpdate(true);
            }
        }

        public void RefreshAllData()
        {
            UpdatePowerUI();
            TryBindGas();
            if (_gas != null) UpdateGasUI(_gas.CurrentUsedGas, _gas.CurrentAvailableGas);

            if (PopulationManager.Instance != null)
                UpdatePopulationUI(PopulationManager.Instance.CurrentPopulation, PopulationManager.Instance.MaxPopulationCapacity);

            if (SatisfactionManager.Instance != null)
                UpdateSatisfactionUI(SatisfactionManager.Instance.CurrentAverageSatisfaction, SatisfactionManager.Instance.CurrentTier);

            if (EconomyManager.Instance != null)
                UpdateSubsidyUI(EconomyManager.Instance.GetRequestedSubsidy(), EconomyManager.Instance.GetMaxEligibleSubsidy());

            UpdateServiceMetricsUI();
        }

        private void UpdatePowerUI()
        {
            var power = PowerManager.Instance;
            if (power == null) return;

            if (powerText != null)
            {
                powerText.text = FormatMetric("전기 수급", $"{power.CurrentUsedPower} / {power.CurrentAvailablePower} kW");
            }

            if (powerSlider != null)
            {
                powerSlider.minValue = 0;
                powerSlider.maxValue = power.MaxPurchasablePower;
                powerSlider.wholeNumbers = true;
                powerSlider.SetValueWithoutNotify(power.TargetPurchasedPower);
            }

            if (powerPurchaseText != null)
            {
                string shortage = power.NextMonthShortage > 0
                    ? "\n" + FormatWarning($"다음 달 {power.NextMonthShortage} kW 부족")
                    : "";
                powerPurchaseText.text = FormatMetric("다음 달 전력 구매",
                    $"{power.TargetPurchasedPower} kW (월 {FormatMoney(power.MonthlyPurchaseCost)}){shortage}");
            }
        }

        private void OnPowerSliderChanged(float value)
        {
            // 다음 월간 정산부터 적용 (이번 달 보유 전력은 그대로)
            PowerManager.Instance?.SetTargetPurchasedPower(Mathf.RoundToInt(value));
        }

        private void UpdateGasUI(int used, int available)
        {
            if (gasSlider != null)
            {
                gasSlider.maxValue = _gas.MaxPurchasableGas;
                gasSlider.SetValueWithoutNotify(_gas.TargetPurchasedGas);
            }
            if (gasPurchaseText != null)
            {
                string shortage = _gas.NextMonthShortage > 0
                    ? "\n" + FormatWarning($"다음 달 {_gas.NextMonthShortage:N0} kg 부족") : "";
                gasPurchaseText.text = FormatMetric("다음 달 가스 구매",
                    $"{_gas.TargetPurchasedGas:N0} kg (월 {FormatMoney(_gas.MonthlyPurchaseCost)}){shortage}");
            }
        }

        private void OnGasSliderChanged(float value)
        {
            TryBindGas();
            if (_gas != null) _gas.SetTargetPurchasedGas(Mathf.RoundToInt(value));
        }

        private void UpdatePopulationUI(int current, int maxCapacity)
        {
            if (populationText != null)
            {
                string capacityLabel = separateMetricLabels ? "한계" : "한계:";
                populationText.text = FormatMetric("인구 현황", $"{current}명 / {capacityLabel} {maxCapacity}명");
            }
        }

        private void UpdateSubsidyUI(int requested, int maxEligible)
        {
            if (subsidySlider != null)
            {
                subsidySlider.minValue = 0;
                subsidySlider.maxValue = maxEligible;
                subsidySlider.wholeNumbers = true;
                subsidySlider.SetValueWithoutNotify(requested);
            }

            if (subsidyText != null)
            {
                string maximumLabel = separateMetricLabels ? "최대" : "최대:";
                subsidyText.text = FormatMetric("신청 지원금", $"{FormatMoney(requested)} / {maximumLabel} {FormatMoney(maxEligible)}");
            }
        }

        private void OnSubsidySliderChanged(float value)
        {
            int requestedAmount = Mathf.RoundToInt(value);
            EconomyManager.Instance?.SetGovernmentSubsidyAmount(requestedAmount);
        }

        private void UpdateSatisfactionUI(float score, SatisfactionTier tier)
        {
            if (satisfactionText != null)
            {
                satisfactionText.text = FormatMetric("현재 만족도", $"{Mathf.RoundToInt(score)}%");
            }

        }

        private void UpdateServiceMetricsUI()
        {
            if (ServiceAccessibilityManager.Instance == null) return;

            var mgr = ServiceAccessibilityManager.Instance;

            if (complaintsText != null) complaintsText.text = mgr.GetServiceComplaintSummary();

            if (patrolCountText != null)
            {
                patrolCountText.text = FormatMetric("경찰 하루 순찰", mgr.HasPoliceStation
                    ? $"{mgr.DailyPolicePatrolCount} 회"
                    : "0 회 (경찰서 없음)");
            }

            if (hospitalTimeText != null)
            {
                hospitalTimeText.text = FormatMetric("병원 접근 시간", mgr.HasHospital
                    ? $"{mgr.HospitalAccessTime:F1} 분"
                    : MissingServiceStatus());
            }

            if (fireStationTimeText != null)
            {
                fireStationTimeText.text = FormatMetric("소방서 접근 시간", mgr.HasFireStation
                    ? $"{mgr.FireStationAccessTime:F1} 분"
                    : MissingServiceStatus());
            }

            if (convenienceTimeText != null)
            {
                convenienceTimeText.text = FormatMetric("편의시설 접근 시간", mgr.HasConvenienceStore
                    ? $"{mgr.ConvenienceAccessTime:F1} 분"
                    : "미설치");
            }
        }

        private string FormatMoney(int amount) => $"{amount:N0} {moneyUnit}";

        private string FormatMetric(string label, string value) =>
            separateMetricLabels ? value : $"{label}: {value}";

        private string MissingServiceStatus() =>
            separateMetricLabels ? FormatWarning("미설치 (위험)") : "미설치 (위험)";

        private string FormatWarning(string message) =>
            $"<color=#{ColorUtility.ToHtmlStringRGB(UiColorTheme.ReadableInk(warningColor))}>{message}</color>";
    }
}
