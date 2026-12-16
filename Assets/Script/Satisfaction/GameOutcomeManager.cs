using System;
using System.Collections.Generic;
using UnityEngine;
using InfraTown.Building;
using InfraTown.Population;
using InfraTown.Satisfaction;
using InfraTown.Services;
using InfraTown.TimeSystem;

namespace InfraTown.Core
{
    public enum GameResult
    {
        None,    // 진행 중
        Victory, // 해피엔딩
        Defeat   // 배드엔딩
    }

    /// <summary>
    /// 기획서 6장 엔딩 판정.
    /// 승리: 10년(480주) 경과 + 필수 시설 설치 + '좋음' 주택 70% 이상을 4주(1달) 이상 유지 + 인구 기준 이상.
    ///      10년 시점에 미달이면 계속 플레이하고, 조건을 채우는 주에 승리.
    /// 패배: 마을 평균 만족도 '나쁨'이 12주(3달) 연속 (사용자 결정 2026-11-24, 예전 30일) (공사 중 유예 요청이 있으면 그동안 카운트 정지).
    /// 씬에 없으면 GameLoopManager가 같은 오브젝트에 자동으로 추가한다.
    /// </summary>
    public class GameOutcomeManager : MonoBehaviour
    {
        public static GameOutcomeManager Instance { get; private set; }

        public const int WeeksPerYear = TimeManager.WeeksPerYear; // 4주 × 12달 = 48주 (2026-11-24 주 단위로 변경)

        [Header("승리 조건")]
        [Tooltip("최소 경과 연수")]
        [SerializeField] private int victoryYears = 10;

        [Tooltip("'좋음' 주택 비율 기준 (0~1)")]
        [Range(0f, 1f)]
        [SerializeField] private float requiredGoodRatio = 0.7f;

        [Tooltip("'좋음' 비율 기준을 연속으로 유지해야 하는 주 수 (4주 = 1달)")]
        [SerializeField] private int requiredGoodStreakWeeks = TimeManager.WeeksPerMonth;

        [Tooltip("필요 인구 수 (사용자 결정 2026-12-16 밸런스: 1,500명, 임시값 — 기획서에 수치 없음)")]
        [SerializeField] private int requiredVictoryPopulation = 1500; // 2026-12-16 자체 QA 9회차: 1,200 시험은 효과 없어 1,500 유지, 필드 이름을 바꿔 2Park 1 씬에 저장된 0을 무시

        [Tooltip("인프라 정상화에 필요한 필수 시설")]
        [SerializeField] private List<ServiceType> requiredServices = new List<ServiceType>
        {
            ServiceType.Hospital, ServiceType.School, ServiceType.FireStation, ServiceType.Police
        };

        [Header("패배 조건")]
        [Tooltip("최근 defeatWindowWeeks 주 중 마을 만족도 '나쁨'(평균 ≤ 기준)인 주가 이만큼 쌓이면 패배 (12주 = 3달). 2026-12-16 사용자 결정: 예전 '12주 연속' → '최근 24주 중 12주'")]
        [SerializeField] private int defeatBadStreakWeeks = 3 * TimeManager.WeeksPerMonth;

        [Tooltip("나쁨 주를 세는 최근 기간 (24주 = 6달, 사용자 결정 2026-12-16). 이 기간을 지난 나쁨 주는 빠진다")]
        [SerializeField] private int defeatWindowWeeks = 6 * TimeManager.WeeksPerMonth;

        public int DefeatWindowWeeks => defeatWindowWeeks;

        // 최근 판정한 주의 나쁨 여부 (오래된 것부터, 최대 defeatWindowWeeks개). 유예 중인 주는 넣지 않는다
        private readonly List<bool> _badHistory = new List<bool>();
        // _badHistory와 같은 주마다: 그 주 원인별 감점(나쁨 주만, 아니면 0)과 돈이 모자라 다 못 샀는지 — 배드엔딩 팁용
        private readonly List<PenaltyBreakdown> _badCauses = new List<PenaltyBreakdown>();
        private readonly List<bool> _moneyShort = new List<bool>();

        /// <summary>배드엔딩 원인 (엔딩 전 None). 엔딩 화면 UI는 DefeatTip을 한 줄로 보여 주면 된다 (2026-12-16)</summary>
        public DefeatCause DefeatCause { get; private set; }
        /// <summary>배드엔딩 이유 한 줄 팁 (엔딩 전 빈 문자열)</summary>
        public string DefeatTip { get; private set; } = "";

        [Tooltip("마을 평균 만족도가 이 값 이하인 주를 패배 위험(나쁨 연속)으로 센다 (사용자 결정 2026-12-16 밸런스: 30 → 40). 주택별 좋음/나쁨 표시는 SatisfactionManager 기준 그대로")]
        [SerializeField] private float defeatSatisfactionThreshold = 40f;

        public float DefeatSatisfactionThreshold => defeatSatisfactionThreshold;

        /// <summary>지금 마을이 패배 위험 상태인지 (평균 만족도 ≤ 기준)</summary>
        public bool IsInDefeatDanger => SatisfactionManager.Instance != null && SatisfactionManager.Instance.CurrentAverageSatisfaction <= defeatSatisfactionThreshold;

        [Header("엔딩 화면 UI가 없을 때")]
        [Tooltip("해피엔딩에서 끝내기/계속하기를 고를 UI(OnGameEnded 구독자, 대화 트리거 제외)가 없으면 자동으로 '계속하기' — " +
                 "시간이 멈춘 채 진행이 막히지 않도록 (2026-11-26). 엔딩 UI를 연결하면 원래대로 선택을 기다린다")]
        [SerializeField] private bool autoContinueWithoutEndingUI = true;

        /// <summary>엔딩 화면 UI가 OnGameEnded를 구독하고 있는지 (대화 트리거 같은 기능 코드 구독은 제외)</summary>
        public bool HasEndingUI
        {
            get
            {
                if (OnGameEnded == null) return false;
                foreach (var d in OnGameEnded.GetInvocationList())
                    if (!(d.Target is InfraTown.EventSystem.DialogueTriggers)) return true;
                return false;
            }
        }

        public int WeeksElapsed { get; private set; }
        public int GoodStreakWeeks { get; private set; }
        /// <summary>최근 DefeatWindowWeeks 주 중 나쁨 주 수 (이름은 예전 '연속 주 수' 그대로 — UI 호환). DefeatBadStreakWeeks에 닿으면 패배</summary>
        public int BadStreakWeeks { get; private set; }
        public GameResult Result { get; private set; } = GameResult.None;

        /// <summary>
        /// 게임 오버인지 — 배드엔딩만 게임 오버 (사용자 기획 2026-11-24). 게임 오버면 건설·철거가 막히고 시간이 멈춘다.
        /// 타이틀로 돌아가는 화면은 UI(팀원 1)가 OnGameEnded(Defeat)를 받아 띄우고 ReturnToTitle()을 부른다
        /// </summary>
        public bool IsGameOver => Result == GameResult.Defeat;

        /// <summary>엔딩(승리·패배)이 한 번이라도 났는지</summary>
        public bool HasEnded => Result != GameResult.None;

        /// <summary>
        /// 해피엔딩이 나서 플레이어의 선택을 기다리는 중 (시간 정지). UI는 '끝내기'(ReturnToTitle) / '계속하기'(ContinueAfterVictory)를 보여준다
        /// </summary>
        public bool IsVictoryChoicePending => Result == GameResult.Victory && !IsFreePlay;

        /// <summary>해피엔딩 뒤 '계속하기'를 골라 이어서 하는 중 — 배드엔딩 조건이 사라지고 엔딩 판정을 더 하지 않는다</summary>
        public bool IsFreePlay { get; private set; }

        /// <summary>건설·철거를 할 수 있는지 (게임 오버가 아니면 true). UI가 건설·철거 버튼을 끄는 데 쓴다</summary>
        public bool CanModifyTown => !IsGameOver;

        /// <summary>인스턴스가 없으면(엔딩 판정이 없는 씬) true</summary>
        public static bool CanModifyTownNow => Instance == null || Instance.CanModifyTown;

        public int VictoryWeeks => victoryYears * WeeksPerYear;
        public int RequiredGoodStreakWeeks => requiredGoodStreakWeeks;
        public float RequiredGoodRatio => requiredGoodRatio;
        public int RequiredPopulation => requiredVictoryPopulation;
        public int DefeatBadStreakWeeks => defeatBadStreakWeeks;
        public IReadOnlyList<ServiceType> RequiredServices => requiredServices;

        /// <summary>패배 타이머 유예 중인지 (공사 중 '개선 기대감' 등)</summary>
        public bool IsDefeatGraceActive => _graceSources.Count > 0;

        /// <summary>엔딩이 났을 때 (Defeat = 게임 오버 화면, Victory = 끝내기/계속하기 선택 화면)</summary>
        public event Action<GameResult> OnGameEnded;

        /// <summary>해피엔딩 뒤 '계속하기'를 골라 게임이 다시 흘러가기 시작함</summary>
        public event Action OnFreePlayStarted;

        /// <summary>(연속 '나쁨' 주 수, 패배 기준 주 수) — 경고 연출용</summary>
        public event Action<int, int> OnBadStreakChanged;

        /// <summary>한 주 판정이 끝날 때마다 발생 — 진행 상황 UI용</summary>
        public event Action OnWeekEvaluated;

        private readonly HashSet<object> _graceSources = new HashSet<object>();
        private (int year, int month, int day) _lastDate = (-1, -1, -1);
        private bool _subscribed;

        private void Awake()
        {
            if (Instance != null && Instance != this) { InfraTown.Core.SingletonGuard.RemoveDuplicate(this, Instance); return; }
            Instance = this;
        }

        private void Start()
        {
            if (TimeManager.Instance != null)
            {
                _lastDate = (TimeManager.Instance.CurrentYear, TimeManager.Instance.CurrentMonth, TimeManager.Instance.CurrentWeek);
                TimeManager.Instance.OnDateChanged += HandleDateChanged;
                _subscribed = true;
            }
        }

        private void OnDestroy()
        {
            if (_subscribed && TimeManager.Instance != null)
            {
                TimeManager.Instance.OnDateChanged -= HandleDateChanged;
            }
        }

        private void HandleDateChanged(int year, int month, int day)
        {
            // TimeManager.Start의 첫 알림처럼 날짜가 그대로면 한 주로 세지 않음
            if (_lastDate == (year, month, day)) return;
            _lastDate = (year, month, day);
            ProcessWeek();
        }

        /// <summary>
        /// 한 주 경과 판정 (TimeManager가 한 주를 넘길 때 호출됨)
        /// </summary>
        public void ProcessWeek()
        {
            if (IsGameOver || IsVictoryChoicePending) return;

            WeeksElapsed++;

            // 해피엔딩 뒤 계속하기: 배드엔딩 조건이 사라지고 엔딩 판정도 더 하지 않는다 (경과 주 수만 셈)
            if (IsFreePlay)
            {
                OnWeekEvaluated?.Invoke();
                return;
            }

            // 유예를 요청한 공사 등이 해제 없이 사라졌으면 유예도 끝낸다 (패배 판정이 영원히 멈추지 않도록)
            InfraTown.Core.LockSourceUtil.RemoveDestroyed(_graceSources);

            var satisfaction = SatisfactionManager.Instance;

            // 패배: 최근 defeatWindowWeeks 주 중 '나쁨' 주 수 (유예 중인 주는 세지 않고 기록도 그대로)
            int previousBad = BadStreakWeeks;
            bool isBad = satisfaction != null && satisfaction.CurrentAverageSatisfaction <= defeatSatisfactionThreshold;
            if (!IsDefeatGraceActive)
            {
                _badHistory.Add(isBad);
                _badCauses.Add(isBad && satisfaction != null ? satisfaction.LastPenaltyBreakdown : default);
                _moneyShort.Add(isBad && IsMoneyShortNow());
                int window = Mathf.Max(1, defeatWindowWeeks);
                while (_badHistory.Count > window) { _badHistory.RemoveAt(0); if (_badCauses.Count > 0) _badCauses.RemoveAt(0); if (_moneyShort.Count > 0) _moneyShort.RemoveAt(0); }
            }
            BadStreakWeeks = CountBad();

            if (BadStreakWeeks != previousBad)
            {
                OnBadStreakChanged?.Invoke(BadStreakWeeks, defeatBadStreakWeeks);
            }

            // 승리: '좋음' 비율 연속 유지 주 수
            bool goodEnough = satisfaction != null && satisfaction.HousingCount > 0
                              && satisfaction.GoodHousingRatio >= requiredGoodRatio;
            GoodStreakWeeks = goodEnough ? GoodStreakWeeks + 1 : 0;

            OnWeekEvaluated?.Invoke();

            if (BadStreakWeeks >= defeatBadStreakWeeks)
            {
                EndGame(GameResult.Defeat);
            }
            else if (IsVictoryConditionMet())
            {
                EndGame(GameResult.Victory);
            }
        }

        /// <summary>
        /// 현재 모든 승리 조건을 만족하는지
        /// </summary>
        public bool IsVictoryConditionMet()
        {
            return WeeksElapsed >= VictoryWeeks
                   && GoodStreakWeeks >= requiredGoodStreakWeeks
                   && IsInfrastructureNormalized()
                   && CurrentPopulation >= requiredVictoryPopulation;
        }

        /// <summary>
        /// 인프라 정상화: 필수 시설이 모두 1개 이상 설치됨
        /// </summary>
        public bool IsInfrastructureNormalized() => GetMissingRequiredServices().Count == 0;

        /// <summary>
        /// 아직 설치되지 않은 필수 시설 목록
        /// </summary>
        public List<ServiceType> GetMissingRequiredServices()
        {
            var missing = new List<ServiceType>();
            var service = ServiceAccessibilityManager.Instance;
            foreach (var type in requiredServices)
            {
                if (service == null || !service.HasService(type)) missing.Add(type);
            }
            return missing;
        }

        /// <summary>
        /// 패배 타이머 유예 요청 (예: 필수 대형/중형 시설 공사 시작 시)
        /// </summary>
        public void RequestDefeatGrace(object source)
        {
            if (source != null) _graceSources.Add(source); // null은 해제할 방법이 없으므로 받지 않음
        }

        /// <summary>
        /// 패배 타이머 유예 해제 (예: 공사 완료 시)
        /// </summary>
        public void ReleaseDefeatGrace(object source)
        {
            if (source != null) _graceSources.Remove(source);
        }

        private int CountBad()
        {
            int n = 0;
            foreach (bool b in _badHistory) if (b) n++;
            return n;
        }

        /// <summary>최근 나쁨 기록을 '0'/'1' 문자열로 (오래된 것부터)</summary>
        private string EncodeHistory()
        {
            var chars = new char[_badHistory.Count];
            for (int i = 0; i < chars.Length; i++) chars[i] = _badHistory[i] ? '1' : '0';
            return new string(chars);
        }

        /// <summary>저장된 기록을 되살림. 기록이 없는 예전 저장 파일(12주 연속 방식)은 연속 주 수만큼 최근 주를 나쁨으로</summary>
        private void RestoreHistory(string encoded, int legacyStreak)
        {
            _badHistory.Clear(); _badCauses.Clear(); _moneyShort.Clear();
            int window = Mathf.Max(1, defeatWindowWeeks);
            if (!string.IsNullOrEmpty(encoded))
            {
                foreach (char c in encoded) _badHistory.Add(c == '1');
            }
            else
            {
                for (int i = 0; i < legacyStreak; i++) _badHistory.Add(true);
            }
            while (_badHistory.Count > window) _badHistory.RemoveAt(0);
            for (int i = 0; i < _badHistory.Count; i++) { _badCauses.Add(default); _moneyShort.Add(false); } // 원인 기록은 저장하지 않음 (팁은 그 뒤 나쁨 주로)
        }

        /// <summary>지난 정산에서 돈이 모자라 유지비를 다 못 냈거나 전력·가스를 정한 만큼 못 샀는지</summary>
        /// <summary>돈 때문에 졌을 때 무엇이 돈을 먹었는지 (유지비 / 전력·가스 과다 구매 / 그 밖) — 엔딩 UI나 테스트용</summary>
        public MoneyShortReason DefeatMoneyReason { get; private set; }

        private static MoneyShortReason PickMoneyReasonNow()
        {
            var eco = InfraTown.Economy.EconomyManager.Instance;
            var power = InfraTown.Power.PowerManager.Instance;
            var gas = InfraTown.Gas.GasManager.Instance;
            int maintenance = GameLoopManager.Instance != null ? GameLoopManager.Instance.GetTotalMaintenanceCost() : 0;
            int subsidy = eco != null ? eco.GetMaxEligibleSubsidy() : 0;
            return DefeatTips.PickMoneyReason(maintenance, subsidy,
                power != null ? power.TargetPurchasedPower : 0, power != null ? power.NextMonthExpectedUsage : 0,
                gas != null ? gas.TargetPurchasedGas : 0, gas != null ? gas.NextMonthExpectedUsage : 0);
        }

        private static bool IsMoneyShortNow()
        {
            var eco = InfraTown.Economy.EconomyManager.Instance;
            var power = InfraTown.Power.PowerManager.Instance;
            var gas = InfraTown.Gas.GasManager.Instance;
            return (eco != null && eco.LastUnpaidMaintenance > 0)
                   || (power != null && power.LastPurchaseShortfall > 0)
                   || (gas != null && gas.LastPurchaseShortfall > 0);
        }

        /// <summary>최근 나쁨 주들 동안 가장 많이 깎은 원인으로 배드엔딩 팁을 만든다 (사용자 기획 2026-12-16)</summary>
        private void BuildDefeatTip()
        {
            var sum = new PenaltyBreakdown();
            int moneyShortWeeks = 0, badWeeks = 0;
            for (int i = 0; i < _badHistory.Count; i++)
            {
                if (!_badHistory[i]) continue;
                badWeeks++;
                if (i < _badCauses.Count) sum.Add(_badCauses[i]);
                if (i < _moneyShort.Count && _moneyShort[i]) moneyShortWeeks++;
            }
            // 기록이 없으면(불러온 직후 등) 지금 상태로
            if (badWeeks == 0 || (sum.missingFacilities + sum.gas + sum.power + sum.nimby + sum.overCapacity) <= 0.01f)
            {
                if (SatisfactionManager.Instance != null) sum = SatisfactionManager.Instance.LastPenaltyBreakdown;
                moneyShortWeeks = IsMoneyShortNow() ? 1 : 0; badWeeks = 1;
            }
            DefeatCause = DefeatTips.Pick(sum, moneyShortWeeks * 2 >= badWeeks && moneyShortWeeks > 0);

            var missing = new List<ServiceType>();
            var service = ServiceAccessibilityManager.Instance;
            if (service != null) foreach (var t in requiredServices) if (service.IsServiceMissing(t)) missing.Add(t);
            DefeatTip = DefeatTips.GetTip(DefeatCause, missing);
            if (DefeatCause == DefeatCause.Money)
            {
                // 무엇이 돈을 먹었는지에 맞춰 팁을 고름 (자체 QA 2026-12-16)
                DefeatMoneyReason = PickMoneyReasonNow();
                DefeatTip = DefeatTips.GetMoneyTip(DefeatMoneyReason);
            }
            else DefeatMoneyReason = MoneyShortReason.General;
            Debug.Log($"[GameOutcomeManager] 배드엔딩 원인 {DefeatCause} — {DefeatTip}");
        }

        // ─── 세이브 ───

        public InfraTown.Save.OutcomeSaveState GetSaveState() => new InfraTown.Save.OutcomeSaveState
        {
            weeksElapsed = WeeksElapsed, goodStreakWeeks = GoodStreakWeeks, badStreakWeeks = BadStreakWeeks, result = (int)Result,
            badHistory = EncodeHistory(), defeatCause = (int)DefeatCause, defeatTip = DefeatTip,
            freePlay = IsFreePlay,
        };

        /// <summary>경과 주 수·연속 주 수·엔딩 결과를 되돌림. 이번 주는 이미 센 것으로 둔다 (불러온 직후 한 주로 세지 않음)</summary>
        public void ApplySaveState(InfraTown.Save.OutcomeSaveState s)
        {
            if (s == null) return;
            WeeksElapsed = Mathf.Max(0, s.weeksElapsed);
            GoodStreakWeeks = Mathf.Max(0, s.goodStreakWeeks);
            RestoreHistory(s.badHistory, Mathf.Max(0, s.badStreakWeeks));
            BadStreakWeeks = CountBad();
            Result = Enum.IsDefined(typeof(GameResult), s.result) ? (GameResult)s.result : GameResult.None;
            IsFreePlay = s.freePlay && Result == GameResult.Victory;
            if (IsFreePlay) { _badHistory.Clear(); _badCauses.Clear(); _moneyShort.Clear(); BadStreakWeeks = 0; }
            DefeatCause = Result == GameResult.Defeat && Enum.IsDefined(typeof(DefeatCause), s.defeatCause) ? (DefeatCause)s.defeatCause : DefeatCause.None;
            DefeatTip = Result == GameResult.Defeat ? (s.defeatTip ?? "") : "";
            if (TimeManager.Instance != null)
                _lastDate = (TimeManager.Instance.CurrentYear, TimeManager.Instance.CurrentMonth, TimeManager.Instance.CurrentWeek);
            // 게임 오버거나 해피엔딩 선택 전이면 계속 멈춤, 그 밖(진행 중·계속하기)은 멈춤 해제
            if (IsGameOver || IsVictoryChoicePending) TimeManager.Instance?.RequestEventPause(this);
            else TimeManager.Instance?.ReleaseEventPause(this);
            if (IsGameOver) BuildingManager.Instance?.CancelBuildingMode();
            OnBadStreakChanged?.Invoke(BadStreakWeeks, defeatBadStreakWeeks);
            OnWeekEvaluated?.Invoke();
            AutoContinueIfNoEndingUI(); // 선택 대기로 저장된 게임도 UI가 없으면 멈춘 채 열리지 않게
        }

        /// <summary>해피엔딩 선택 대기인데 고를 UI가 없으면 자동으로 계속하기 (autoContinueWithoutEndingUI)</summary>
        private void AutoContinueIfNoEndingUI()
        {
            if (!autoContinueWithoutEndingUI || !IsVictoryChoicePending || HasEndingUI) return;
            Debug.LogWarning("[GameOutcomeManager] 해피엔딩 — 끝내기/계속하기를 고를 엔딩 화면 UI가 없어 자동으로 '계속하기'합니다.");
            ContinueAfterVictory();
        }

        private static int CurrentPopulation =>
            PopulationManager.Instance != null ? PopulationManager.Instance.CurrentPopulation : 0;

        /// <summary>
        /// 해피엔딩 선택 '계속하기': 시간 정지를 풀고 배드엔딩 조건 없이 원하는 만큼 이어서 한다 (사용자 기획 2026-11-24).
        /// 해피엔딩 선택을 기다리는 중이 아니면 아무것도 하지 않고 false
        /// </summary>
        public bool ContinueAfterVictory()
        {
            if (!IsVictoryChoicePending) return false;
            IsFreePlay = true;
            _badHistory.Clear(); _badCauses.Clear(); _moneyShort.Clear();
            if (BadStreakWeeks != 0)
            {
                BadStreakWeeks = 0;
                OnBadStreakChanged?.Invoke(0, defeatBadStreakWeeks);
            }
            TimeManager.Instance?.ReleaseEventPause(this);
            Debug.Log($"[GameOutcomeManager] 해피엔딩 뒤 계속하기 ({WeeksElapsed}주째) — 배드엔딩 조건 없음");
            OnFreePlayStarted?.Invoke();
            return true;
        }

        /// <summary>
        /// 타이틀로 돌아가기 (배드엔딩 게임 오버 화면, 해피엔딩 '끝내기'). 저장하지 않는다.
        /// 타이틀 씬이 Build Settings에 없으면 false
        /// </summary>
        public bool ReturnToTitle(string titleScene = InfraTown.Save.SaveSystem.DefaultTitleScene)
        {
            if (string.IsNullOrEmpty(titleScene) || !Application.CanStreamedLevelBeLoaded(titleScene))
            {
                Debug.LogWarning($"[GameOutcomeManager] 타이틀 씬 '{titleScene}'이 Build Settings에 없어 돌아갈 수 없습니다.");
                return false;
            }
            InfraTown.Save.SaveSystem.ClearPendingLoad();
            Time.timeScale = 1f; // 엔딩으로 멈춘 상태가 타이틀까지 이어지지 않도록
            UnityEngine.SceneManagement.SceneManager.LoadScene(titleScene);
            return true;
        }

        private void EndGame(GameResult result)
        {
            Result = result;
            if (result == GameResult.Defeat) BuildDefeatTip();
            IsFreePlay = false;
            TimeManager.Instance?.RequestEventPause(this);
            // 게임 오버면 건설 모드도 끝냄 (미리보기가 남아 클릭으로 설치되지 않도록)
            if (result == GameResult.Defeat) BuildingManager.Instance?.CancelBuildingMode();
            Debug.Log($"[GameOutcomeManager] {(result == GameResult.Victory ? "해피엔딩 — 끝내기/계속하기 선택 대기" : "배드엔딩 — 게임 오버")} ({WeeksElapsed}주째)");
            OnGameEnded?.Invoke(result);
            AutoContinueIfNoEndingUI();
        }
    }
}
