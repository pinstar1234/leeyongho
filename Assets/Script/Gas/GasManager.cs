using System;
using UnityEngine;
using InfraTown.Core;
using InfraTown.Economy;
using InfraTown.Population;
using InfraTown.Power;
using InfraTown.TimeSystem;

namespace InfraTown.Gas
{
    /// <summary>
    /// 가스 (사용자 기획 2026-11-24). 전력과 같은 방식으로 매달 구매량을 정해 사 오고,
    /// 사용량은 인구와 계절로 정해진다: 최저 = 인구 100명당 10, 겨울 최고(최저의 2.5배), 여름 최저, 봄·가을 중간.
    /// 전봇대 같은 공급망은 없고, 모자라면 마을 전체 만족도가 부족 비율만큼 떨어진다.
    /// 다음 달 구매량은 종합 현황 슬라이더(UI 팀원) → SetTargetPurchasedGas, 다음 월간 정산부터 적용.
    /// 씬에 없으면 GameLoopManager가 자기 오브젝트에 추가한다.
    /// </summary>
    public class GasManager : MonoBehaviour
    {
        public static GasManager Instance { get; private set; }

        [Header("가스 구매 설정 (1단위당 가격, 임시값)")]
        [SerializeField] private int pricePerGasUnit = 10;
        [Tooltip("매달 자동 구매할 가스량 (사용자 결정 2026-12-16: 시작 200)")]
        [SerializeField] private int targetPurchasedGas = 200;


        [Tooltip("월 구매량 최대치 = 이 값 + 인구 × purchasableGasPerPerson (사용자 기획 2026-12-16: 처음 200에서 인구 따라 늘어남)")]
        [SerializeField] private int basePurchasableGas = 200;

        [Tooltip("주민 1명당 늘어나는 월 구매량 최대치 (임시값 — 기획서에 없음)")]
        [SerializeField] private float purchasableGasPerPerson = 0.5f;

        [Tooltip("월 구매량 조절 단위")]
        [SerializeField] private int purchaseStep = 10;

        [Tooltip("게임 시작 시 첫 달 가스를 바로 구매 (끄면 첫 월간 정산 전까지 가스 0)")]
        [SerializeField] private bool purchaseOnStart = true;

        [Tooltip("첫 달 가스는 돈을 내지 않고 받음 (사용자 결정 2026-12-16: 시작 자금이 그대로 남게). 끄면 시작할 때 구매비를 냄")]
        [SerializeField] private bool firstMonthFree = true;

        [Header("계절 소비량 (사용자 기획 2026-11-24)")]
        [Tooltip("최저 소비량: 인구 100명당")]
        [SerializeField] private float demandPer100Population = 10f;

        [Tooltip("최고 소비량 = 최저 × 이 배율")]
        [SerializeField] private float peakMultiplier = 2.5f;

        [Tooltip("가장 많이 쓰는 계절 (정반대 계절이 최저)")]
        [SerializeField] private Season peakSeason = Season.Winter;

        [Header("가스 부족 만족도 감점 (임시값, 전력과 같은 방식)")]
        [Tooltip("가스가 전혀 없을 때 마을 전체 만족도 감점. 일부만 모자라면 부족 비율만큼")]
        [SerializeField] private float gasOutagePenalty = 80f; // 2026-12-16 밸런스 30 → 50 → 80(2차) (필드 이름을 바꿔 씬에 저장된 예전 30은 안 씀)
        [Tooltip("가스가 조금이라도 모자라면 받는 기본 감점 (2026-12-16 2차 밸런스, 임시값). 감점 = 이 값 + (gasOutagePenalty − 이 값) × 부족 비율")]
        [SerializeField] private float gasShortageBasePenalty = 25f; // 2026-12-16 자체 QA 10회차 20 시험은 효과 작아 25 유지, 7회차: 목표(첫 판 초보 30% 미만·숙련 70% 이상)에 맞춰 0 → 25 — 다음 달 계절에 맞춰 사지 않는 초보를 가름 (임시값)
        [Tooltip("기본 감점은 인구가 이 값 이상일 때만 (처음 마을은 배우는 기간 — 부족 비율만큼만). 2026-12-16 2차 밸런스, 임시값")]
        [SerializeField] private int gasBasePenaltyFromPopulation = 300;

        [Header("현재 가스 현황")]
        [SerializeField] private int currentAvailableGas = 0; // 이번 달 보유량
        [SerializeField] private int currentUsedGas = 0;      // 지금 필요량

        public int CurrentAvailableGas => currentAvailableGas;
        public int CurrentUsedGas => currentUsedGas;
        public int TargetPurchasedGas => targetPurchasedGas;
        public int PricePerGasUnit => pricePerGasUnit;
        /// <summary>월 구매량 최대치 (슬라이더 최대값) = 기본 200 + 인구 × 1명당 값, purchaseStep 단위로 내림 (사용자 기획 2026-12-16)</summary>
        public int MaxPurchasableGas => PurchaseCapUtil.Cap(basePurchasableGas, purchasableGasPerPerson, purchaseStep);
        public int PurchaseStep => purchaseStep;
        public float DemandPer100Population => demandPer100Population;
        public float PeakMultiplier => peakMultiplier;
        public Season PeakSeason => peakSeason;

        /// <summary>다음 월간 정산에 드는 가스 구매 비용 (목표량 × 단가)</summary>
        public int MonthlyPurchaseCost => targetPurchasedGas * pricePerGasUnit;

        /// <summary>지금 인구의 최저 소비량 (여름)</summary>
        public int MinDemand => GetDemand(SeasonUtil.Opposite(peakSeason));

        /// <summary>지금 인구의 최고 소비량 (겨울)</summary>
        public int MaxDemand => GetDemand(peakSeason);

        /// <summary>다음 달 계절 기준 예상 사용량</summary>
        public int NextMonthExpectedUsage => GetDemand(TimeManager.Instance != null ? TimeManager.Instance.NextMonthSeason : CurrentSeason);

        /// <summary>다음 달 목표량으로 다음 달 예상 사용량을 감당하지 못하는 양 (0이면 충분)</summary>
        public int NextMonthShortage => Mathf.Max(0, NextMonthExpectedUsage - targetPurchasedGas);

        /// <summary>필요량이 보유량보다 많은 상태</summary>
        public bool IsGasShortage => currentUsedGas > currentAvailableGas;

        public event Action<int, int> OnGasDataChanged;   // (사용량, 보유량)
        public event Action<int, int> OnTargetGasChanged; // (다음 달 구매량, 월 구매 비용)

        private bool _subscribedToMonthlyTick;
        private TimeManager _time;
        private PopulationManager _population;

        private static Season CurrentSeason => TimeManager.Instance != null ? TimeManager.Instance.CurrentSeason : Season.Spring;

        private bool _restoredFromSave; // ApplySaveState를 받았는지 (그 뒤 Start면 첫 달 구매를 건너뜀)

        private void Awake()
        {
            if (Instance != null && Instance != this) { SingletonGuard.RemoveDuplicate(this, Instance); return; }
            Instance = this;
        }

        private void Start()
        {
            _time = TimeManager.Instance;
            if (_time != null)
            {
                _time.OnSeasonChanged += HandleSeasonChanged;

                // GameLoopManager가 있으면 월 정산 순서(지원금 → 유지비 → 전력 → 가스)를 그쪽에서 관리
                if (GameLoopManager.Instance == null)
                {
                    _time.OnMonthlyTick += ProcessMonthlyGasPurchase;
                    _subscribedToMonthlyTick = true;
                }
            }

            _population = PopulationManager.Instance;
            if (_population != null) _population.OnPopulationChanged += HandlePopulationChanged;

            RecalculateGasUsage(false);
            if (!_restoredFromSave) RefreshPurchaseCap(); // 인구 비례 최대치 안으로

            // 이어하기로 저장 상태를 이미 되돌렸으면 첫 달 구매를 하지 않는다 — 씬에 없어 GameLoopManager가 붙인 경우
            // 이 Start가 세이브 적용(SaveGameApplier)보다 늦게 돌 수 있어, 불러온 직후 가스값이 한 번 더 빠지던 문제 (2026-11-25)
            if (purchaseOnStart && !_restoredFromSave)
            {
                if (firstMonthFree) GrantFirstMonthGas();
                else ProcessMonthlyGasPurchase();
            }
            else
            {
                NotifyChanged();
            }
        }

        /// <summary>첫 달 가스를 무료로 받음 (구매량만큼, 돈은 그대로). 둘째 달부터는 월간 정산에서 구매비를 냄</summary>
        public void GrantFirstMonthGas()
        {
            currentAvailableGas = targetPurchasedGas;
            LastPurchaseShortfall = 0;
            NotifyChanged();
        }

        public bool FirstMonthFree => firstMonthFree;

        private void OnDestroy()
        {
            if (_time != null)
            {
                _time.OnSeasonChanged -= HandleSeasonChanged;
                if (_subscribedToMonthlyTick) _time.OnMonthlyTick -= ProcessMonthlyGasPurchase;
            }
            if (_population != null) _population.OnPopulationChanged -= HandlePopulationChanged;
            if (Instance == this) Instance = null;
        }

        /// <summary>그 계절의 소비량 (지금 인구 기준)</summary>
        public int GetDemand(Season season)
        {
            int population = PopulationManager.Instance != null ? PopulationManager.Instance.CurrentPopulation : 0;
            return SeasonUtil.GetSeasonalDemand(population, demandPer100Population, season, peakSeason, peakMultiplier);
        }

        /// <summary>
        /// 다음 월간 정산부터 매달 구매할 가스량 설정 (종합 현황 슬라이더).
        /// 0 ~ MaxPurchasableGas(인구 비례), purchaseStep 단위로 맞춘다. 이번 달 보유량은 바뀌지 않는다.
        /// </summary>
        public void SetTargetPurchasedGas(int amount)
        {
            int cap = MaxPurchasableGas;
            _lastCap = cap;
            targetPurchasedGas = PurchaseCapUtil.Snap(amount, cap, purchaseStep);
            _desiredTarget = targetPurchasedGas;
            _followMax = targetPurchasedGas >= cap && cap > 0;

            OnTargetGasChanged?.Invoke(targetPurchasedGas, MonthlyPurchaseCost);
            NotifyChanged();
        }

        /// <summary>월 구매 때 돈이 모자라 사지 못한 가스 (0이면 다 삼)</summary>
        public int LastPurchaseShortfall { get; private set; }

        /// <summary>다음 달 구매량을 최대치 대비 비율 0~1로 (슬라이더를 비율로 쓸 때)</summary>
        public float TargetPurchaseRatio => MaxPurchasableGas > 0 ? (float)targetPurchasedGas / MaxPurchasableGas : 0f;

        /// <summary>다음 달 구매량을 최대치 대비 비율 0~1로 정함 (purchaseStep 단위로 맞춤)</summary>
        public void SetTargetPurchaseRatio(float ratio) =>
            SetTargetPurchasedGas(Mathf.RoundToInt(Mathf.Clamp01(ratio) * Mathf.Max(0, MaxPurchasableGas)));

        /// <summary>
        /// 이번 달 가스 구매 (목표량 × 단가). 자금이 모자라면 남은 돈으로 살 수 있는 만큼만 산다 (사용자 기획 2026-11-24, 예전엔 전부 아니면 0).
        /// 월 정산에서는 전력을 먼저 산 뒤 남은 돈으로 산다
        /// </summary>
        public void ProcessMonthlyGasPurchase()
        {
            if (EconomyManager.Instance != null)
            {
                currentAvailableGas = EconomyManager.Instance.BuyUnits(targetPurchasedGas, pricePerGasUnit);
                LastPurchaseShortfall = targetPurchasedGas - currentAvailableGas;
                if (LastPurchaseShortfall > 0)
                {
                    Debug.LogWarning($"[GasManager] 자금 부족으로 가스 {currentAvailableGas}/{targetPurchasedGas}만 구매했습니다.");
                }
            }

            RecalculateGasUsage(false);
            NotifyChanged();
        }

        /// <summary>
        /// 지금 인구·계절로 사용량을 다시 계산. 값이 바뀌었으면(또는 notifyAlways) OnGasDataChanged
        /// </summary>
        public void RecalculateGasUsage(bool notifyAlways = true)
        {
            int before = currentUsedGas;
            currentUsedGas = GetDemand(CurrentSeason);
            if (notifyAlways || before != currentUsedGas) NotifyChanged();
        }

        /// <summary>
        /// 가스 부족 시 마을 전체 만족도 감점: 가스 0이면 gasOutagePenalty, 일부 부족이면 gasShortageBasePenalty + 나머지 × 부족 비율
        /// </summary>
        /// <summary>지금 인구에 적용되는 가스 부족 기본 감점 (인구가 gasBasePenaltyFromPopulation 미만이면 0)</summary>
        public float CurrentShortageBasePenalty
        {
            get
            {
                int population = InfraTown.Population.PopulationManager.Instance != null ? InfraTown.Population.PopulationManager.Instance.CurrentPopulation : 0;
                return population >= gasBasePenaltyFromPopulation ? Mathf.Clamp(gasShortageBasePenalty, 0f, gasOutagePenalty) : 0f;
            }
        }

        public float GetGasShortageSatisfactionPenalty()
        {
            if (!IsGasShortage) return 0f;
            if (currentAvailableGas <= 0) return gasOutagePenalty;
            float shortageRatio = 1f - (float)currentAvailableGas / currentUsedGas;
            // 조금이라도 모자라면 기본 감점(난방이 끊긴 집이 생김) + 부족 비율만큼 최대치까지 (2026-12-16 2차 밸런스)
            int population = InfraTown.Population.PopulationManager.Instance != null ? InfraTown.Population.PopulationManager.Instance.CurrentPopulation : 0;
            float baseP = population >= gasBasePenaltyFromPopulation ? Mathf.Clamp(gasShortageBasePenalty, 0f, gasOutagePenalty) : 0f;
            return baseP + (gasOutagePenalty - baseP) * shortageRatio;
        }

        // ─── 세이브 ───

        public InfraTown.Save.GasSaveState GetSaveState() => new InfraTown.Save.GasSaveState
        {
            targetPurchasedGas = targetPurchasedGas,
            currentAvailableGas = currentAvailableGas,
            desiredPurchasedGas = Mathf.Max(0, _desiredTarget),
            hasDesiredGas = _desiredTarget >= 0,
            followMaxGas = _followMax,
        };

        /// <summary>저장된 이번 달 보유량·다음 달 구매량으로 되돌림 (사용량은 인구·계절로 다시 계산, 시작 시 구매는 덮어씀)</summary>
        public void ApplySaveState(InfraTown.Save.GasSaveState s)
        {
            if (s == null) return;
            _restoredFromSave = true;
            _lastCap = MaxPurchasableGas; // 인구를 먼저 되돌린 뒤라 저장 당시 최대치
            targetPurchasedGas = Mathf.Clamp(s.targetPurchasedGas, 0, Mathf.Max(0, _lastCap));
            _desiredTarget = s.hasDesiredGas ? Mathf.Max(0, s.desiredPurchasedGas) : -1; // 예전 저장 파일 → 구매량 그대로
            _followMax = s.followMaxGas;
            currentAvailableGas = Mathf.Max(0, s.currentAvailableGas);
            OnTargetGasChanged?.Invoke(targetPurchasedGas, MonthlyPurchaseCost);
            RecalculateGasUsage(true);
        }

        // ─── 내부 ───

        private void HandleSeasonChanged(Season season) => RecalculateGasUsage(false);

        private void HandlePopulationChanged(int current, int max)
        {
            bool capChanged = RefreshPurchaseCap();
            RecalculateGasUsage(capChanged); // 최대치가 바뀌면 슬라이더(종합 현황)가 다시 그리도록 알림
        }

        private int _desiredTarget = -1; // 플레이어가 정한 구매량 (-1 = 아직 안 정함)
        private bool _followMax;
        private int _lastCap = -1;

        /// <summary>플레이어가 마지막으로 정한 구매량 — 인구가 줄어 깎였다가 인구가 늘면 이 값까지 돌아옴</summary>
        public int DesiredPurchasedGas => _desiredTarget;

        /// <summary>슬라이더를 최대치에 둔 상태 — 인구가 늘어 최대치가 커지면 구매량도 따라감</summary>
        public bool IsTargetFollowingMax => _followMax;

        /// <summary>인구가 바뀌어 최대치가 바뀌면 구매량을 맞춤 (전력과 같음). 최대치가 바뀌었으면 true</summary>
        public bool RefreshPurchaseCap()
        {
            int cap = MaxPurchasableGas;
            if (cap == _lastCap) return false;
            _lastCap = cap;
            int desired = _followMax ? cap : (_desiredTarget >= 0 ? _desiredTarget : targetPurchasedGas);
            int next = Mathf.Min(desired, cap);
            if (next != targetPurchasedGas)
            {
                targetPurchasedGas = next;
                OnTargetGasChanged?.Invoke(targetPurchasedGas, MonthlyPurchaseCost);
            }
            return true;
        }

        private void NotifyChanged() => OnGasDataChanged?.Invoke(currentUsedGas, currentAvailableGas);
    }
}
