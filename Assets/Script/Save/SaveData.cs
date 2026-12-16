using System;
using System.Collections.Generic;

namespace InfraTown.Save
{
    /// <summary>
    /// 저장 파일 한 개의 내용 (JSON). 카메라 위치·줌을 뺀 게임 상태 전부 (사용자 기획 2026-11-24).
    /// 각 매니저가 자기 상태를 GetSaveState()로 내보내고 ApplySaveState()로 되돌린다.
    /// </summary>
    [Serializable]
    public class SaveData
    {
        public const int CurrentVersion = 2; // 2: 일 단위 → 주 단위 시간, 가스 추가 (2026-11-24)

        public int version = CurrentVersion;

        /// <summary>저장한 씬 이름 (이어하기 때 이 씬을 연다)</summary>
        public string sceneName;

        /// <summary>저장한 시각 (현지 시각, "yyyy-MM-dd HH:mm")</summary>
        public string savedAt;

        public string playerName;
        public int resumeSlot;

        public TimeSaveState time = new TimeSaveState();
        public EconomySaveState economy = new EconomySaveState();
        public PopulationSaveState population = new PopulationSaveState();
        public PowerSaveState power = new PowerSaveState();
        public GasSaveState gas = new GasSaveState();
        public SatisfactionSaveState satisfaction = new SatisfactionSaveState();
        public OutcomeSaveState outcome = new OutcomeSaveState();
        public List<BuildingSaveState> buildings = new List<BuildingSaveState>();
        public DialogueSaveState dialogue = new DialogueSaveState();
        public DialogueTriggerSaveState dialogueTriggers = new DialogueTriggerSaveState();
        public TutorialSaveState tutorial = new TutorialSaveState();
    }

    [Serializable]
    public class TimeSaveState
    {
        public int year = 1, month = 1, week = 1; // week = 이번 달 몇 주차 (1~4)
        public int totalWeeksPassed;
        public float weekTimer;
        public int speed = 1; // GameSpeed
    }

    [Serializable]
    public class EconomySaveState
    {
        public int money;
        public int requestedSubsidy;
        public int desiredSubsidy;        // 플레이어가 슬라이더로 정한 금액 (인구가 줄어 깎여도 기억, 사용자 기획 2026-11-24)
        public bool followMaxSubsidy;     // 최대치로 정해 둬서 인구가 늘면 최대치를 따라가는지
        public int lastMonthlyIncome;
        public int lastMaintenancePaid;
        public int lastUnpaidMaintenance;
    }

    [Serializable]
    public class PopulationSaveState
    {
        public int currentPopulation;
    }

    [Serializable]
    public class PowerSaveState
    {
        public int targetPurchasedPower;
        public int currentAvailablePower;
        // 인구 비례 최대치 (2026-12-16): 플레이어가 정한 값·최대치 따라가기 (없던 파일은 false → 구매량 그대로)
        public int desiredPurchasedPower;
        public bool hasDesiredPower;
        public bool followMaxPower;
    }

    [Serializable]
    public class GasSaveState
    {
        public int targetPurchasedGas;
        public int currentAvailableGas;
        public int desiredPurchasedGas;
        public bool hasDesiredGas;
        public bool followMaxGas;
    }

    [Serializable]
    public class SatisfactionSaveState
    {
        /// <summary>필수 시설 미설치 누적 감점 (ServiceType 정수값과 감점을 같은 순서로)</summary>
        public List<int> missingPenaltyServices = new List<int>();
        public List<float> missingPenaltyValues = new List<float>();
        /// <summary>해금된 채 없었던 주 수 (미설치 감점 유예, 2026-12-16). 없던 파일은 0 = 유예부터</summary>
        public List<int> missingWeekServices = new List<int>();
        public List<int> missingWeekValues = new List<int>();
    }

    [Serializable]
    public class OutcomeSaveState
    {
        public int weeksElapsed;
        public int goodStreakWeeks;
        public int badStreakWeeks; // 최근 24주 중 나쁨 주 수 (2026-12-16부터, 예전 파일은 연속 주 수)
        public int defeatCause;   // 배드엔딩 원인 DefeatCause (2026-12-16)
        public string defeatTip;  // 배드엔딩 한 줄 팁
        public string badHistory; // 최근 판정한 주의 나쁨 여부 '0'/'1' (오래된 것부터, 2026-12-16 — 없던 파일은 badStreakWeeks만큼 최근 주를 나쁨으로)
        public int result; // GameResult
        public bool freePlay; // 해피엔딩 뒤 '계속하기'를 골라 배드엔딩 조건 없이 이어서 하는 중 (사용자 기획 2026-11-24)
    }

    [Serializable]
    public class BuildingSaveState
    {
        public string buildingID;
        public string buildingName; // ID가 없거나 바뀌었을 때 대신 찾는 용도
        public int x, y;
        public float rotationY;
        public int variant; // 모양 번호 (BuildingData.variants, 도로 모양 등 — 2026-11-26, 없던 저장 파일은 0 = 첫 모양)
        public int phase;           // BuildingPhase (0 운영, 1 공사 중, 2 철거 중 — 2026-12-03, 없던 저장 파일은 0)
        public int weeksRemaining;  // 공사·철거가 끝날 때까지 남은 주
        public int phaseTotalWeeks; // 이번 공사·철거의 전체 주
    }

    [Serializable]
    public class DialogueSaveState
    {
        public List<string> playedDialogueIds = new List<string>();
        public List<string> playedCutsceneIds = new List<string>();
        public bool useEasyText;
        public bool autoMode;
    }

    [Serializable]
    public class EssentialFacilitySaveState
    {
        public int service; // ServiceType
        public int missingWeeks;
        public int threshold;
        public bool firstInstallPlayed;
    }

    [Serializable]
    public class DialogueTriggerSaveState
    {
        public bool storyStarted;
        public List<string> knownUnlockedBuildingIds = new List<string>();
        public List<EssentialFacilitySaveState> essentials = new List<EssentialFacilitySaveState>();
    }

    [Serializable]
    public class TutorialSaveState
    {
        public bool active;
        public bool completed;
        public int currentWeek;
        public List<string> triggeredStepIds = new List<string>();
        public int currentStep = -1; // 진행 중인 단계 번호 (2026-11-26 단계식 튜토리얼, 없던 파일은 -1 → 마친 단계 다음부터)
    }

    /// <summary>타이틀 '이어하기' 버튼 옆에 보여줄 저장 요약</summary>
    [Serializable]
    public class SaveSummary
    {
        public int slot; // 1~5, 자동 저장은 SaveSystem.AutoSaveSlot(-1)
        public string savedAt;
        public string sceneName;
        public string playerName;
        public int year, month, week;
        public int money;
        public int population;
        public int buildingCount;
    }

    /// <summary>
    /// 저장·불러오기 화면의 슬롯 한 칸 (사용자 기획 2026-11-24: 슬롯 5개).
    /// isEmpty면 빈 슬롯, isBroken이면 파일은 있지만 읽을 수 없음(error에 이유), 아니면 summary에 내용.
    /// </summary>
    [Serializable]
    public class SaveSlotInfo
    {
        public int slot;          // 1~5, 자동 저장 칸은 SaveSystem.AutoSaveSlot(-1)
        public bool isAutoSave;   // 자동 저장 전용 칸 (불러오기 화면에만, 직접 저장 불가 — 사용자 기획 2026-11-25)
        public bool isEmpty;
        public bool isBroken;
        public string error;
        public SaveSummary summary;
        public bool isCurrent;    // 지금 진행 중인 게임의 슬롯 (마지막으로 저장했거나 불러온 슬롯)
        public bool isLatest;     // 가장 최근에 저장한 슬롯
    }
}
