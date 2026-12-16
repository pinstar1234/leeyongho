using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using InfraTown.Building;
using InfraTown.Core;
using InfraTown.Population;
using InfraTown.Satisfaction;
using InfraTown.Services;
using InfraTown.TimeSystem;

namespace InfraTown.EventSystem
{
    /// <summary>
    /// 필수 시설 1종에 대한 대화 설정. 에셋을 비워 두면 기본 문장을 쓴다
    /// </summary>
    [Serializable]
    public class EssentialFacilityDialogue
    {
        public ServiceType service;

        [Tooltip("해금 후 오랫동안 설치하지 않았을 때 (비우면 기본 문장)")]
        public DialogueData missingDialogue;

        [Tooltip("처음 설치했을 때 (비우면 기본 문장)")]
        public DialogueData installedDialogue;

        [Tooltip("미설치 불만 대화 전에 보여줄 카툰 컷씬 (비우면 대화 에셋의 cutsceneBefore, 그것도 없으면 바로 대화)")]
        public CutsceneData missingCutscene;

        [Tooltip("설치 대화 전에 보여줄 카툰 컷씬 (비우면 대화 에셋의 cutsceneBefore, 그것도 없으면 바로 대화)")]
        public CutsceneData installedCutscene;

        public EssentialFacilityDialogue() { }
        public EssentialFacilityDialogue(ServiceType service) { this.service = service; }
    }

    /// <summary>
    /// 게임 상황에 맞춰 DialogueEventManager로 대화를 띄우는 트리거 모음. DialogueEventManager와 같은 오브젝트에 붙인다.
    ///  1) 게임 시작 스토리: introDialogue + 처음부터 해금된 건물의 해금 메시지
    ///  2) 필수 시설 미설치 불만: 필수 시설이 해금된 뒤 설치하지 않은 주가 4~12주(1~3달, 무작위)가 되면 주민이 불만을 말함
    ///  3) 필수 시설 설치: 종류별로 처음 설치했을 때 대사
    ///  그 밖에 인구 증가로 새 건물 해금 스토리(기획서 4장), '나쁨' 지속 경고, 엔딩 대화
    /// </summary>
    [RequireComponent(typeof(DialogueEventManager))]
    public class DialogueTriggers : MonoBehaviour
    {
        [Tooltip("시설 이벤트만 사용하고 오프닝, 튜토리얼, 해금 및 엔딩 대화는 시작하지 않습니다.")]
        [SerializeField] private bool facilitiesOnly;
        /// <summary>시설 대사만 쓰는 씬인지 (오프닝·튜토리얼·해금·엔딩·배드엔딩 팁 대화 없음 — Map_Build)</summary>
        public bool FacilitiesOnly => facilitiesOnly;
        public IReadOnlyList<EssentialFacilityDialogue> Facilities => essentialDialogues;

        [Header("0. 주인공 이름")]
        [Tooltip("게임 시작 때 이름을 아직 정하지 않았으면 이름 입력을 요청하고, 정할 때까지 오프닝을 기다림 " +
                 "(OnPlayerNameRequested를 구독한 입력창이 없으면 기본 이름으로 바로 진행)")]
        [SerializeField] private bool askPlayerNameAtStart = true;

        [Header("1. 게임 시작 (오프닝 컷씬 → 마을 도착 후 주민 대화 → 튜토리얼)")]
        [Tooltip("처음에 보여줄 오프닝 컷씬 — 시네머신(Cinemachine) 방식 권장, 팀원이 만든 시퀀스가 마을 도착까지 보여줌 (비워도 됨)")]
        [SerializeField] private CutsceneData openingCutscene;

        [Tooltip("오프닝 컷씬이 끝나고 마을에 도착해서 나누는 주민 대화 (비워도 됨)")]
        [SerializeField] private DialogueData introDialogue;

        [Tooltip("시작할 때부터 해금된 건물(Tier 1)의 해금 메시지도 시작 직후 보여줌")]
        [SerializeField] private bool showInitialUnlockStories = true;

        [Header("2·3. 필수 시설 (미설치 불만 / 설치)")]
        [SerializeField] private List<EssentialFacilityDialogue> essentialDialogues = new List<EssentialFacilityDialogue>
        {
            new EssentialFacilityDialogue(ServiceType.Hospital),
            new EssentialFacilityDialogue(ServiceType.School),
            new EssentialFacilityDialogue(ServiceType.FireStation),
            new EssentialFacilityDialogue(ServiceType.Police),
        };

        [Tooltip("불만이 나오기까지 최소 주 수 (1달 = 4주)")]
        [SerializeField] private int complaintMinWeeks = 4;

        [Tooltip("불만이 나오기까지 최대 주 수 (3달 = 12주). 시설마다 이 범위에서 무작위로 정해짐")]
        [SerializeField] private int complaintMaxWeeks = 12;

        [Tooltip("불만이 나온 뒤에도 계속 안 지으면 새 무작위 기간 뒤에 다시 불만")]
        [SerializeField] private bool repeatComplaint = true;

        [Tooltip("마을 만족도가 '좋음'이 아닌 주만 센다 (끄면 설치 안 된 주를 모두 셈)")]
        [SerializeField] private bool countOnlyWhenNotGood = false;

        [Tooltip("무작위 기간의 시드 (0 = 매번 다르게)")]
        [SerializeField] private int randomSeed = 0;

        [SerializeField] private string residentSpeaker = "주민";
        [SerializeField] private Sprite residentPortrait;

        [Header("필수 시설 첫 설치 대사")]
        [SerializeField] private string unlockSpeaker = "이장님";
        [SerializeField] private Sprite unlockSpeakerPortrait;

        [Header("건물 해금 안내 (처음 해금 + 인구가 늘어 새로 해금)")]
        [Tooltip("해금 안내를 말하는 인물 (사용자 결정 2026-11-26: 비서 — 예전에는 이장님이라 오프닝에 이어 이장님이 계속 말하는 것처럼 보였음)")]
        [SerializeField] private string unlockMessageSpeaker = "비서";
        [SerializeField] private Sprite unlockMessagePortrait;

        /// <summary>해금 안내를 말하는 인물</summary>
        public string UnlockMessageSpeaker => unlockMessageSpeaker;

        [Header("'나쁨' 지속 경고")]
        [Tooltip("나쁨 경고·배드엔딩 팁을 말하는 인물 (2026-12-16 안내원 → 비서, 필드 이름을 바꿔 씬에 저장된 예전 '안내원'은 안 씀)")]
        [SerializeField] private string warningSpeakerName = "비서";
        [SerializeField] private Sprite warningSpeakerPortrait;

        [Tooltip("'나쁨'이 이 주째가 되면 경고 (패배 기준은 GameOutcomeManager, 기본 12주)")]
        [SerializeField] private List<int> badStreakWarningWeeks = new List<int> { 4, 8, 10 };

        [Header("엔딩")]
        [SerializeField] private DialogueData victoryDialogue;
        [SerializeField] private DialogueData defeatDialogue;

        /// <summary>
        /// 이름 입력창을 띄울 때 (게임 시작 첫 프레임). 입력창은 SubmitPlayerName(이름)을 부르고, true면 닫는다.
        /// 기다리는 동안 게임 시간은 멈춘다.
        /// </summary>
        public event Action OnPlayerNameRequested;

        /// <summary>이름 입력을 기다리는 중 (오프닝 전)</summary>
        public bool IsWaitingForPlayerName { get; private set; }

        /// <summary>오프닝·튜토리얼이 시작됐는지 (이름 입력 대기 중이면 false)</summary>
        public bool StoryStarted { get; private set; }

        /// <summary>필수 시설 미설치 불만이 나왔을 때 (시설 종류)</summary>
        public event Action<ServiceType> OnFacilityComplaint;

        /// <summary>필수 시설을 처음 설치해 대사가 나왔을 때 (시설 종류)</summary>
        public event Action<ServiceType> OnFacilityFirstInstalled;

        private class EssentialState
        {
            public int missingWeeks;
            public int threshold = -1; // -1 = 아직 정하지 않음
            public bool firstInstallPlayed;
        }

        private readonly Dictionary<ServiceType, EssentialState> _essential = new Dictionary<ServiceType, EssentialState>();
        private readonly HashSet<BuildingData> _knownUnlocked = new HashSet<BuildingData>();
        private bool _initialized;
        private bool _firstUpdateDone;
        private List<BuildingData> _initialUnlocked = new List<BuildingData>();
        private GameOutcomeManager _outcome;
        private PopulationManager _population;
        private TimeManager _time;
        private BuildingManager _buildings;
        private (int y, int m, int d) _lastDate = (-1, -1, -1);
        private System.Random _rng;

        private DialogueEventManager Dialogue => DialogueEventManager.Instance;

        public int ComplaintMinWeeks => complaintMinWeeks;
        public int ComplaintMaxWeeks => complaintMaxWeeks;

        /// <summary>해당 필수 시설이 해금된 뒤 설치 안 된 채 지난 주 수 (설치돼 있거나 잠겨 있으면 0)</summary>
        public int GetMissingWeeks(ServiceType type) => _essential.TryGetValue(type, out var s) ? s.missingWeeks : 0;

        /// <summary>이번에 불만이 나올 주 수 (아직 세기 시작 전이면 -1)</summary>
        public int GetComplaintThreshold(ServiceType type) => _essential.TryGetValue(type, out var s) ? s.threshold : -1;

        private void Awake()
        {
            foreach (var e in essentialDialogues) _essential[e.service] = new EssentialState();
        }

        private void Start()
        {
            // 컷씬 매니저가 씬에 없으면 이 오브젝트에 추가 (씬 수정 없이 동작하도록)
            if (CutsceneManager.Instance == null && Application.isPlaying)
            {
                gameObject.AddComponent<CutsceneManager>();
            }
            // 튜토리얼도 없으면 추가
            if (!facilitiesOnly && TutorialDialogues.Instance == null && Application.isPlaying)
            {
                gameObject.AddComponent<TutorialDialogues>();
            }
            TrySubscribe();
        }

        private void Update()
        {
            // 이야기 시작(이름 요청·오프닝)은 첫 Update에서 — 모든 UI가 Start에서 이벤트를 구독한 뒤라 이름 입력창이 요청을 받을 수 있음
            _firstUpdateDone = true;
            // GameOutcomeManager 등은 다른 매니저의 Start에서 늦게 붙을 수 있어서 나타날 때까지 구독 시도
            if (!_initialized || _time == null || _buildings == null ||
                (!facilitiesOnly && (_outcome == null || _population == null))) TrySubscribe();
        }

        /// <summary>
        /// 이름 입력창에서 부름. 이름이 올바르면 저장하고 오프닝을 시작한 뒤 true,
        /// 비었거나 너무 길면 false와 오류 문구(입력창에 보여주면 됨)
        /// </summary>
        public bool SubmitPlayerName(string name, out string error)
        {
            if (!PlayerProfile.TrySetPlayerName(name, out error)) return false;
            if (IsWaitingForPlayerName)
            {
                IsWaitingForPlayerName = false;
                TimeManager.Instance?.ReleaseEventPause(this);
                StartStory();
            }
            return true;
        }

        public bool SubmitPlayerName(string name) => SubmitPlayerName(name, out _);

        private void OnDestroy()
        {
            if (IsWaitingForPlayerName) TimeManager.Instance?.ReleaseEventPause(this);
            if (_population != null) _population.OnPopulationChanged -= HandlePopulationChanged;
            if (_outcome != null)
            {
                _outcome.OnBadStreakChanged -= HandleBadStreakChanged;
                _outcome.OnGameEnded -= HandleGameEnded;
            }
            if (_time != null) _time.OnDateChanged -= HandleDateChanged;
            // 정적 이벤트는 매니저가 먼저 사라져도(_buildings가 Unity null) 반드시 해제 — 안 하면 씬을 다시 열거나 불러온 뒤에도
            // 사라진 트리거가 예전 상태로 첫 완공 대화를 다시 띄웠음 (자체 QA 2026-12-16, 성향 10 저장·불러오기 반복에서 발견)
            if (_subscribedConstruction) { BuildingInstance.OnConstructionCompleted -= HandleBuildingPlaced; _subscribedConstruction = false; }
        }

        private void TrySubscribe()
        {
            // 이어하기로 열린 씬이면 저장 데이터가 적용될 때까지 오프닝·이름 입력을 시작하지 않음
            if (!_initialized && _firstUpdateDone && BuildingManager.Instance != null && !InfraTown.Save.SaveSystem.HasPendingLoad)
            {
                _initialized = true;
                _initialUnlocked = BuildingManager.Instance.GetUnlockedBuildings();
                foreach (var d in _initialUnlocked) _knownUnlocked.Add(d);

                if (facilitiesOnly) StoryStarted = true;
                else if (askPlayerNameAtStart && !PlayerProfile.HasName && OnPlayerNameRequested != null)
                {
                    // 이름을 정할 때까지 시간 정지 후 대기 → SubmitPlayerName에서 StartStory
                    IsWaitingForPlayerName = true;
                    TimeManager.Instance?.RequestEventPause(this);
                    OnPlayerNameRequested.Invoke();
                }
                else
                {
                    StartStory();
                }
            }

            if (_buildings == null && BuildingManager.Instance != null)
            {
                _buildings = BuildingManager.Instance;
                // 필수 시설 첫 설치 대사는 공사가 끝났을 때 (2026-12-03 공사 기간 — 기간 0이면 설치하자마자)
                BuildingInstance.OnConstructionCompleted += HandleBuildingPlaced;
                _subscribedConstruction = true;
            }

            if (!facilitiesOnly && _population == null && PopulationManager.Instance != null)
            {
                _population = PopulationManager.Instance;
                _population.OnPopulationChanged += HandlePopulationChanged;
            }

            if (_time == null && TimeManager.Instance != null)
            {
                _time = TimeManager.Instance;
                _lastDate = (_time.CurrentYear, _time.CurrentMonth, _time.CurrentWeek);
                _time.OnDateChanged += HandleDateChanged;
            }

            if (!facilitiesOnly && _outcome == null && GameOutcomeManager.Instance != null)
            {
                _outcome = GameOutcomeManager.Instance;
                _outcome.OnBadStreakChanged += HandleBadStreakChanged;
                _outcome.OnGameEnded += HandleGameEnded;
            }
        }

        // ───────────────── 1) 오프닝 ─────────────────

        /// <summary>오프닝 컷씬 → 마을 도착 대화 → 처음 해금 메시지 → 튜토리얼 1일차 (대화 대기열 순서대로)</summary>
        private void StartStory()
        {
            if (StoryStarted) return;
            StoryStarted = true;

            PlayOpening();
            if (showInitialUnlockStories) PlayUnlockStories(_initialUnlocked, "unlock_initial");

            var tutorial = TutorialDialogues.Instance != null ? TutorialDialogues.Instance : GetComponent<TutorialDialogues>();
            if (tutorial != null) tutorial.BeginTutorial();
        }

        /// <summary>오프닝 컷씬 → 마을 도착 대화. 대화가 없으면 컷씬만</summary>
        private void PlayOpening()
        {
            if (introDialogue != null && Dialogue != null)
            {
                Dialogue.Play(introDialogue, openingCutscene);
            }
            else if (openingCutscene != null)
            {
                CutsceneManager.Instance?.Play(openingCutscene);
            }
        }

        // ───────────────── 2) 필수 시설 미설치 불만 ─────────────────

        private void HandleDateChanged(int year, int month, int day)
        {
            if (_lastDate == (year, month, day)) return; // TimeManager.Start의 첫 알림 등 같은 날짜는 세지 않음 (한 주 단위)
            _lastDate = (year, month, day);
            ProcessWeek();
        }

        /// <summary>
        /// 한 주 경과 처리: 해금됐는데 설치 안 된 필수 시설의 주 수를 세고, 무작위로 정한 기간(4~12주)에 닿으면 불만 대사
        /// </summary>
        public void ProcessWeek()
        {
            var service = ServiceAccessibilityManager.Instance;
            bool townIsGood = SatisfactionManager.Instance != null && SatisfactionManager.Instance.CurrentState == SatisfactionState.Good;

            foreach (var entry in essentialDialogues)
            {
                var state = GetState(entry.service);
                bool installed = service != null && service.HasService(entry.service);

                if (installed || !IsServiceUnlocked(entry.service))
                {
                    // 지어졌거나 아직 지을 수 없으면 처음부터 다시 셈
                    state.missingWeeks = 0;
                    state.threshold = -1;
                    continue;
                }

                // 공사 중이면 세지도 되돌리지도 않음 — 짓고 있는데 "없다"는 불만이 나오지 않게 (자체 QA 6회차, 감점의 '개선 기대감'과 같은 기준)
                if (SatisfactionManager.IsServiceUnderConstruction(entry.service)) continue;

                if (countOnlyWhenNotGood && townIsGood) continue;

                if (state.threshold < 0) state.threshold = RollComplaintWeeks();
                state.missingWeeks++;

                if (state.missingWeeks >= state.threshold)
                {
                    PlayComplaint(entry);
                    state.missingWeeks = 0;
                    state.threshold = repeatComplaint ? RollComplaintWeeks() : int.MaxValue;
                }
            }
        }

        /// <summary>complaintMinWeeks ~ complaintMaxWeeks 사이 무작위 주 수</summary>
        public int RollComplaintWeeks()
        {
            if (_rng == null) _rng = randomSeed == 0 ? new System.Random() : new System.Random(randomSeed);
            int min = Mathf.Max(1, Mathf.Min(complaintMinWeeks, complaintMaxWeeks));
            int max = Mathf.Max(min, complaintMaxWeeks);
            return _rng.Next(min, max + 1);
        }

        private static bool IsServiceUnlocked(ServiceType type) => ServiceAccessibilityManager.IsServiceUnlocked(type);

        private void PlayComplaint(EssentialFacilityDialogue entry)
        {
            OnFacilityComplaint?.Invoke(entry.service);
            if (Dialogue == null) return;

            if (HasLines(entry.missingDialogue)) // 줄이 없는 빈 에셋이면 기본 대사 (2026-12-16 — 빈 에셋이 연결돼 아무 대사도 안 나왔음)
            {
                Dialogue.Play(entry.missingDialogue, entry.missingCutscene);
                return;
            }

            Dialogue.Play(DialogueData.Create($"missing_{entry.service}_{_lastDate.y}_{_lastDate.m}_{_lastDate.d}", true, false,
                DefaultComplaint(entry.service)), entry.missingCutscene);
        }

        // ───────────────── 3) 필수 시설 설치 ─────────────────

        private bool _subscribedConstruction;

        private void HandleBuildingPlaced(BuildingInstance building)
        {
            if (this == null) return; // 사라진 트리거 (씬 전환 중)
            if (building == null || building.Data == null) return;
            var type = ServiceAccessibilityManager.GetServiceType(building.Data);
            if (!type.HasValue) return;

            var entry = essentialDialogues.FirstOrDefault(e => e.service == type.Value);
            if (entry == null) return;

            var state = GetState(entry.service);
            state.missingWeeks = 0;
            state.threshold = -1;
            if (state.firstInstallPlayed) return; // 같은 종류 두 번째 설치부터는 대사 없음
            state.firstInstallPlayed = true;

            OnFacilityFirstInstalled?.Invoke(entry.service);
            if (Dialogue == null) return;

            if (HasLines(entry.installedDialogue))
            {
                Dialogue.Play(entry.installedDialogue, entry.installedCutscene);
                return;
            }

            int installedCount = _essential.Values.Count(s => s.firstInstallPlayed);
            Dialogue.Play(DialogueData.Create($"installed_{entry.service}", true, true,
                DefaultInstalled(entry.service, installedCount)), entry.installedCutscene);
        }

        // ───────────────── 세이브 ─────────────────

        public InfraTown.Save.DialogueTriggerSaveState GetSaveState()
        {
            var s = new InfraTown.Save.DialogueTriggerSaveState { storyStarted = StoryStarted };
            foreach (var d in _knownUnlocked) if (d != null) s.knownUnlockedBuildingIds.Add(d.buildingID);
            foreach (var pair in _essential)
            {
                s.essentials.Add(new InfraTown.Save.EssentialFacilitySaveState
                {
                    service = (int)pair.Key,
                    missingWeeks = pair.Value.missingWeeks,
                    threshold = pair.Value.threshold,
                    firstInstallPlayed = pair.Value.firstInstallPlayed,
                });
            }
            return s;
        }

        /// <summary>
        /// 이어하기: 이미 본 오프닝은 다시 시작하지 않고, 해금 안내·필수 시설 불만/설치 대사 진행을 저장 시점으로 되돌림.
        /// 저장할 때 아직 이야기가 시작되기 전(이름 입력 대기 등)이었으면 처음처럼 시작한다
        /// </summary>
        public void ApplySaveState(InfraTown.Save.DialogueTriggerSaveState s)
        {
            if (s == null) return;

            // 불러온 게임은 이미 하던 게임 — 저장 파일에 '이야기 시작'이 꺼져 있어도(대화 트리거가 없는 씬에서 저장 등) 오프닝·처음 해금 안내를
            // 다시 틀지 않는다 (2026-11-26 버그: 불러오기를 하면 처음 시작 대화가 다시 나옴)
            if (IsWaitingForPlayerName)
            {
                IsWaitingForPlayerName = false;
                TimeManager.Instance?.ReleaseEventPause(this);
            }
            _initialized = true;
            StoryStarted = true;

            _knownUnlocked.Clear();
            if (BuildingManager.Instance != null)
            {
                foreach (var id in s.knownUnlockedBuildingIds)
                {
                    var d = BuildingManager.Instance.FindBuildingData(id);
                    if (d != null) _knownUnlocked.Add(d);
                }
                // 해금 안내 기록이 없는 저장이면 지금 해금된 건물은 이미 안내한 것으로 (불러오자마자 해금 안내가 쏟아지지 않게)
                if (!s.storyStarted || s.knownUnlockedBuildingIds.Count == 0)
                    foreach (var d in BuildingManager.Instance.GetUnlockedBuildings()) _knownUnlocked.Add(d);
            }

            foreach (var e in s.essentials)
            {
                var state = GetState((ServiceType)e.service);
                state.missingWeeks = e.missingWeeks;
                state.threshold = e.threshold;
                state.firstInstallPlayed = e.firstInstallPlayed;
            }

            // 이번 주는 이미 센 것으로 (불러온 직후 날짜 알림을 한 주로 세지 않음)
            if (TimeManager.Instance != null)
                _lastDate = (TimeManager.Instance.CurrentYear, TimeManager.Instance.CurrentMonth, TimeManager.Instance.CurrentWeek);
        }

        private EssentialState GetState(ServiceType type)
        {
            if (!_essential.TryGetValue(type, out var state)) _essential[type] = state = new EssentialState();
            return state;
        }

        // ───────────────── 기본 대사 (대화 에셋이 없거나 비었을 때) ─────────────────
        // 인물 말투 (사용자 지정 2026-12-16):
        //  주인공 — 서울에서 내려온 공무원. 사무적이지만 누구에게나 친절, 평범한 말투
        //  비서 — 이 지역 토박이. 늘 '~습니다/~입니까', 상황을 담백하게 전함
        //  이장님 — 주인공을 '서울 양반'이라 부름. 외지인이 달갑지 않지만 배척하진 않고, 애쓰는 주인공을 보며 점점 너그러워짐
        //  마을 꼬마 — 9~11살 개구쟁이. 존댓말이지만 '~요'를 주로, 말이 서툴 뿐 나쁜 뜻은 없음
        //  젊은 부부 — 도시에서 내려온 신혼부부. 시골살이가 아직 낯설지만 티 내지 않고, 쏘아붙이지 않음

        public const string KidSpeaker = "마을 꼬마";
        public const string CoupleSpeaker = "젊은 부부";

        private static bool HasLines(DialogueData d) => d != null && d.lines != null && d.lines.Count > 0;

        private DialogueLine Sec(string text, string easy = null) => new DialogueLine(unlockMessageSpeaker, text, easy, unlockMessagePortrait);
        private DialogueLine Chief(string text, string easy = null) => new DialogueLine(unlockSpeaker, text, easy, unlockSpeakerPortrait);
        private static DialogueLine Kid(string text, string easy = null) => new DialogueLine(KidSpeaker, text, easy);
        private static DialogueLine Couple(string text, string easy = null) => new DialogueLine(CoupleSpeaker, text, easy);
        private static DialogueLine Me(string text, string easy = null) => new DialogueLine("{player}", text, easy);

        /// <summary>필수 시설이 오래 없을 때 주민 불만 (시설마다 다른 인물)</summary>
        public DialogueLine[] DefaultComplaint(ServiceType type) => type switch
        {
            ServiceType.Hospital => new[]
            {
                Sec("젊은 부부가 드릴 말씀이 있다고 찾아왔습니다."),
                Couple("안녕하세요. 바쁘실 텐데 시간 내 주셔서 감사해요.", "안녕하세요. 잠깐 시간 괜찮으세요?"),
                Couple("얼마 전에 남편이 밤새 열이 났는데, 근처에 병원이 없어서 읍내까지 한 시간을 운전해서 갔어요.",
                       "남편이 아팠는데 병원이 너무 멀어서 한 시간이나 걸렸어요."),
                Couple("여기 분들은 원래 그렇게 다니신다고 하더라고요. 저희가 아직 익숙하지 않아서 그런가 봐요.",
                       "여기선 원래 그렇다고 하시네요."),
                Me("많이 놀라셨겠어요. 마을에 병원을 지을 수 있는지 바로 알아볼게요.", "병원을 지을 수 있는지 알아볼게요."),
            },
            ServiceType.School => new[]
            {
                Sec("마을 꼬마가 할 말이 있다고 합니다."),
                Kid("아저씨! 학교는 언제 생겨요?", "아저씨! 학교 언제 생겨요?"),
                Kid("학교 가려면 버스를 두 번이나 갈아타야 돼요. 그래서 맨날 지각해서 혼나요.", "학교가 너무 멀어서 맨날 지각해요."),
                Kid("...진짜로 늦잠 자서 늦은 건 한 번밖에 없어요!", "늦잠은 한 번밖에 안 잤어요!"),
                Me("그랬구나. 가까운 곳에 학교를 지을 수 있게 해 볼게.", "가까운 곳에 학교를 지어 볼게."),
            },
            ServiceType.FireStation => new[]
            {
                Sec("이장님께서 하실 말씀이 있다고 하십니다."),
                Chief("서울 양반, 어젯밤 아랫집 창고에 불난 건 들었는가.", "서울 양반, 어젯밤 불난 거 들었는가."),
                Chief("소방차가 읍내에서 오느라 창고가 다 타고 나서야 왔네. 다친 사람이 없었으니 망정이지.",
                      "소방차가 너무 늦게 왔네."),
                Chief("책상에서 서류만 보지 말고, 이런 것부터 챙기게.", "이런 것부터 챙기게."),
                Me("죄송합니다, 이장님. 소방서부터 서둘러 짓겠습니다.", "소방서부터 서둘러 짓겠습니다."),
            },
            ServiceType.Police => new[]
            {
                Sec("젊은 부부가 찾아왔습니다. 요즘 밤에 잠을 잘 못 잔다고 합니다."),
                Couple("저... 요즘 밤마다 창고 쪽에서 누가 드나드는 소리가 나서요.", "밤마다 창고에 누가 드나들어요."),
                Couple("이웃분들은 농산물 좀 가져가는 거라고 대수롭지 않게 말씀하시는데, 저희는 아직 그게 잘 안 되네요.",
                       "이웃분들은 괜찮다고 하시는데 저희는 무서워요."),
                Couple("경찰서가 가까이 있으면 마음이 좀 놓일 것 같아요.", "경찰서가 가까이 있으면 좋겠어요."),
                Me("걱정 많으셨겠어요. 경찰서를 지을 수 있는지 확인해 볼게요.", "경찰서를 지을 수 있는지 볼게요."),
            },
            _ => new[] { Sec($"{type} 시설이 없어 주민들이 불편을 겪고 있습니다.") }
        };

        /// <summary>필수 시설 첫 완공: 비서가 담백하게 알리고, 이장님이 반응 (지은 필수 시설이 늘수록 이장님 말투가 너그러워짐)</summary>
        public DialogueLine[] DefaultInstalled(ServiceType type, int installedCount)
        {
            var report = type switch
            {
                ServiceType.Hospital => Sec("병원이 문을 열었습니다. 이제 읍내까지 가지 않아도 마을에서 진료를 받을 수 있습니다.", "병원이 생겼습니다. 이제 마을에서 진료를 받을 수 있습니다."),
                ServiceType.School => Sec("학교가 완공되었습니다. 아이들이 이제 버스를 갈아타지 않고 걸어서 등교할 수 있습니다.", "학교가 생겼습니다. 아이들이 걸어서 학교에 갑니다."),
                ServiceType.FireStation => Sec("소방서가 건설되었습니다. 이제 불이 나더라도 금방 소방관이 출동할 겁니다.", "소방서가 생겼습니다. 불이 나도 소방관이 금방 옵니다."),
                ServiceType.Police => Sec("경찰서가 건설되었습니다. 오늘 밤부터 순찰차가 마을을 돌 겁니다.", "경찰서가 생겼습니다. 이제 순찰차가 마을을 돕니다."),
                _ => Sec($"{type} 시설이 완공되었습니다."),
            };
            var witness = type switch
            {
                ServiceType.Hospital => Couple("병원이 생겨서 정말 다행이에요. 이제 여기서도 조금은 마음 놓고 살 수 있을 것 같아요.", "병원이 생겨서 마음이 놓여요."),
                ServiceType.School => Kid("아저씨가 학교 지어 준 거 맞죠? 이제 지각 안 해요! ...아마도요.", "학교 생겨서 좋아요! 이제 지각 안 해요!"),
                ServiceType.FireStation => Kid("소방차 진짜 멋있어요! 저 소방관 아저씨한테 사이렌 눌러 봐도 되냐고 물어봤는데 안 된대요.", "소방차 멋있어요!"),
                ServiceType.Police => Couple("어젯밤엔 오랜만에 푹 잤어요. 신경 써 주셔서 감사해요.", "이제 밤에 푹 잘 수 있어요. 감사해요."),
                _ => null,
            };
            DialogueLine chief, reply;
            switch (Mathf.Clamp(installedCount, 1, 4))
            {
                case 1:
                    chief = Chief("흠... 서울 양반이 말만 앞세우는 사람은 아니었구먼. 어디, 계속 두고 보겠네.", "말만 하는 사람은 아니었구먼. 두고 보겠네.");
                    reply = Me("네, 실망시켜 드리지 않도록 하겠습니다.", "열심히 하겠습니다.");
                    break;
                case 2:
                    chief = Chief("벌써 두 번째구먼. 금방 서울로 올라갈 사람인 줄 알았는데, 내가 사람을 잘못 봤나 보이.", "벌써 두 번째구먼. 내가 잘못 봤나 보이.");
                    reply = Me("아직 할 일이 많습니다. 앞으로도 잘 부탁드립니다.", "앞으로도 잘 부탁드립니다.");
                    break;
                case 3:
                    chief = Chief("요즘 마을 사람들이 서울 양반 얘기를 좋게들 하더군. 고생 많네. 밥은 제때 챙겨 먹고 다니게.", "다들 서울 양반 칭찬이더군. 밥은 챙겨 먹게.");
                    reply = Me("걱정해 주셔서 감사합니다, 이장님.", "감사합니다, 이장님.");
                    break;
                default:
                    chief = Chief("이제 우리 마을에도 있을 건 다 있구먼. {player} 자네 덕일세. 고맙네.", "있을 건 다 있구먼. {player} 자네 덕일세.");
                    reply = Me("제가 한 건 별로 없습니다. 주민분들이 많이 도와주셨어요.", "주민분들이 많이 도와주셨어요.");
                    break;
            }
            var lines = new List<DialogueLine> { report };
            if (witness != null) lines.Add(witness);
            lines.Add(chief);
            lines.Add(reply);
            return lines.ToArray();
        }

        // ───────────────── 해금 스토리 / 경고 / 엔딩 ─────────────────

        /// <summary>인구 변화로 새로 해금된 건물이 있으면 해금 스토리 재생</summary>
        private void HandlePopulationChanged(int current, int max)
        {
            if (!_initialized || BuildingManager.Instance == null) return;

            var newlyUnlocked = BuildingManager.Instance.GetUnlockedBuildings()
                .Where(d => !_knownUnlocked.Contains(d)).ToList();
            if (newlyUnlocked.Count == 0) return;

            foreach (var d in newlyUnlocked) _knownUnlocked.Add(d);
            int tier = newlyUnlocked.Max(d => d.unlockTier);
            PlayUnlockStories(newlyUnlocked, $"unlock_tier{tier}_{string.Join("_", newlyUnlocked.Select(d => d.buildingID))}");
        }

        /// <summary>해금된 건물들의 메시지를 한 대화로 묶어 재생 + 마지막에 해금 안내</summary>
        private void PlayUnlockStories(List<BuildingData> buildings, string dialogueId)
        {
            if (Dialogue == null || buildings.Count == 0) return;

            var lines = new List<DialogueLine>();
            // 해금 문구(기획서 4장)는 주민들이 하는 말이라, 비서가 '이런 이야기가 들린다'고 전한다 (2026-12-16 말투 정리).
            // '집 (주민 늘어남)'처럼 괄호로 끝나는 설명형 문구는 대사로 읽지 않음
            var quotes = new List<string>();
            foreach (var d in buildings.Where(b => !string.IsNullOrEmpty(b.unlockMessage)))
            {
                string q = d.unlockMessage.Replace("\r", "").Replace("\n", " ").Trim();
                while (q.Contains("  ")) q = q.Replace("  ", " ");
                if (q.EndsWith(")") || quotes.Contains(q)) continue;
                quotes.Add(q);
            }
            for (int i = 0; i < quotes.Count; i++)
            {
                string lead = i == 0 ? "요즘 마을에서 이런 이야기가 들립니다." : "이런 말씀도 있었습니다.";
                lines.Add(new DialogueLine(unlockMessageSpeaker, $"{lead} \"{quotes[i]}\"", $"\"{quotes[i]}\"", unlockMessagePortrait));
            }

            string names = string.Join(", ", buildings.Select(b => b.buildingName));
            string last = buildings.Count > 0 ? buildings[buildings.Count - 1].buildingName : "";
            lines.Add(new DialogueLine(unlockMessageSpeaker,
                $"이제 {names}{ObjectParticle(last)} 지을 수 있습니다.",
                $"새로 지을 수 있습니다: {names}",
                unlockMessagePortrait));

            Dialogue.Play(DialogueData.Create(dialogueId, true, true, lines.ToArray()));
        }

        /// <summary>받침이 있으면 '을', 없으면 '를' (한글이 아니면 '을(를)')</summary>
        public static string ObjectParticle(string word)
        {
            if (string.IsNullOrEmpty(word)) return "을(를)";
            char c = word[word.Length - 1];
            if (c < 0xAC00 || c > 0xD7A3) return "을(를)";
            return (c - 0xAC00) % 28 == 0 ? "를" : "을";
        }

        private int _lastBadWeeks; // 나쁨 주 수는 최근 24주 기준이라 줄었다 다시 늘 수 있음 — 늘어날 때만 경고

        private void HandleBadStreakChanged(int weeks, int limit)
        {
            bool rising = weeks > _lastBadWeeks;
            _lastBadWeeks = weeks;
            if (Dialogue == null || !rising || !badStreakWarningWeeks.Contains(weeks)) return;

            int left = Mathf.Max(0, limit - weeks);
            var line = new DialogueLine(warningSpeakerName,
                $"최근 여섯 달 가운데 주민 불만이 컸던 주가 {weeks}주입니다. {left}주 더 쌓이면 마을을 지켜 내기 어렵습니다.",
                $"주민들이 화난 주가 {weeks}주입니다. {left}주 더 쌓이면 마을이 무너집니다.",
                warningSpeakerPortrait);
            Dialogue.Play(DialogueData.Create($"warning_bad_{weeks}_{Time.frameCount}", true, false, line));
        }

        private void HandleGameEnded(GameResult result)
        {
            var dialogue = result == GameResult.Victory ? victoryDialogue : defeatDialogue;
            if (dialogue != null) Dialogue?.Play(dialogue);
            // 배드엔딩이면 왜 졌는지 한 줄 팁을 안내원이 말함 (사용자 기획 2026-12-16, 문구는 GameOutcomeManager.DefeatTip)
            if (result == GameResult.Defeat && _outcome != null && !string.IsNullOrEmpty(_outcome.DefeatTip) && Dialogue != null)
            {
                var tip = new DialogueLine(warningSpeakerName, _outcome.DefeatTip, _outcome.DefeatTip, warningSpeakerPortrait);
                Dialogue.Play(DialogueData.Create($"defeat_tip_{Time.frameCount}", true, false, tip));
            }
        }
    }
}
