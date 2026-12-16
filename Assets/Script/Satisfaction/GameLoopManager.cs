using System.Collections.Generic;
using UnityEngine;
using InfraTown.Building;
using InfraTown.Satisfaction;
using InfraTown.Population;
using InfraTown.Economy;
using InfraTown.Power;
using InfraTown.Gas;
using InfraTown.Services;
using InfraTown.TimeSystem;

namespace InfraTown.Core
{
    public class GameLoopManager : MonoBehaviour
    {
        public static GameLoopManager Instance { get; private set; }

        private List<BuildingInstance> _placedBuildings = new List<BuildingInstance>();
        private GasManager _gas;

        /// <summary>현재 맵에 배치된 모든 건물 (읽기 전용)</summary>
        public IReadOnlyList<BuildingInstance> PlacedBuildings => _placedBuildings;

        private void Awake()
        {
            if (Instance != null && Instance != this) { InfraTown.Core.SingletonGuard.RemoveDuplicate(this, Instance); return; }
            Instance = this;

            // 엔딩 판정 매니저는 Awake에서 미리 추가 (2026-12-16 버그): 엔딩 화면 UI(팀원 1 TownFeatureUI)가 Start에서
            // GameOutcomeManager.Instance를 한 번만 붙잡는데, 아래 Start에서 추가하면 UI가 먼저 null을 잡아 2Park 1에서
            // 배드엔딩 창이 안 뜬 채 시간만 멈추고, 해피엔딩은 고를 창 없이 자동 '계속하기'가 됐음.
            // 씬에 놓인 판정 매니저는 아직 Awake 전일 수 있어 Instance 대신 씬에서 찾는다(켜진 것만 — 2Park 1은 꺼진 'Manager' 아래에
            // 판정 매니저가 있어 동작하지 않음). 에디터 단위 테스트(TestWorld)는 그대로.
            if (Application.isPlaying && FindObjectOfType<GameOutcomeManager>() == null)
            {
                gameObject.AddComponent<GameOutcomeManager>();
            }
        }

        private void Start()
        {
            // 엔딩 판정 매니저가 씬에 없으면 이 오브젝트에 추가 (씬 수정 없이 동작하도록)
            if (GameOutcomeManager.Instance == null)
            {
                gameObject.AddComponent<GameOutcomeManager>();
            }

            // 가스 매니저도 씬에 없으면 추가 (사용자 기획 2026-11-24)
            if (GasManager.Instance == null)
            {
                gameObject.AddComponent<GasManager>();
            }

            // 정산 2주 전 적자 경고도 씬에 없으면 추가 (사용자 기획 2026-11-24, 가스 매니저 뒤에 추가해야 가스 비용을 구독함)
            if (SettlementForecaster.Instance == null)
            {
                gameObject.AddComponent<SettlementForecaster>();
            }

            // 1주마다 자동 저장도 씬에 없으면 추가 (사용자 기획 2026-11-25)
            if (InfraTown.Save.AutoSaveManager.Instance == null)
            {
                gameObject.AddComponent<InfraTown.Save.AutoSaveManager>();
            }

            // 일괄 철거도 씬에 없으면 추가 (사용자 기획 2026-12-03, 임시 버튼·띠·확인 창은 그 매니저가 붙임)
            if (BulkDemolitionManager.Instance == null && Application.isPlaying)
            {
                gameObject.AddComponent<BulkDemolitionManager>();
            }

            // 대화 관리자는 있는데 오프닝·튜토리얼·불만 대사를 띄우는 DialogueTriggers가 없으면 대화 관리자 오브젝트에 추가
            // (사용자 결정 2026-11-26 — 2Park 1에 대화창만 있어 튜토리얼이 시작되지 않던 문제, 씬 수정 없이. 오프닝 대화 에셋은 씬에서 연결해야 나옴)
            var dialogue = InfraTown.EventSystem.DialogueEventManager.Instance;
            if (dialogue != null && Application.isPlaying && FindObjectOfType<InfraTown.EventSystem.DialogueTriggers>() == null)
            {
                dialogue.gameObject.AddComponent<InfraTown.EventSystem.DialogueTriggers>();
            }

            BuildingInstance.OnBuildingDestroyed += HandleBuildingDestroyed;

            // TimeManager 틱 이벤트 연동
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.OnWeeklyTick += HandleWeeklyTick;
                TimeManager.Instance.OnMonthlyTick += HandleMonthlyTick;
            }

            // 전력 보유량이 바뀌면(월 구매, 목표량 변경) 정전 상태가 달라지므로 만족도 재계산
            if (PowerManager.Instance != null)
            {
                PowerManager.Instance.OnPowerDataChanged += HandlePowerDataChanged;
            }

            // 가스 보유량·사용량이 바뀌면 가스 부족 감점이 달라지므로 만족도 재계산
            _gas = GasManager.Instance;
            if (_gas != null) _gas.OnGasDataChanged += HandleGasDataChanged;
        }

        private void OnDestroy()
        {
            BuildingInstance.OnBuildingDestroyed -= HandleBuildingDestroyed;

            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.OnWeeklyTick -= HandleWeeklyTick;
                TimeManager.Instance.OnMonthlyTick -= HandleMonthlyTick;
            }

            if (PowerManager.Instance != null)
            {
                PowerManager.Instance.OnPowerDataChanged -= HandlePowerDataChanged;
            }


            if (_gas != null) _gas.OnGasDataChanged -= HandleGasDataChanged;
        }

        public void RegisterBuilding(BuildingInstance building)
        {
            if (!_placedBuildings.Contains(building))
            {
                _placedBuildings.Add(building);
                RecalculateAll();
            }
        }

        private void HandleBuildingDestroyed(BuildingInstance building)
        {
            if (_placedBuildings.Contains(building))
            {
                _placedBuildings.Remove(building);
                RecalculateAll();
            }
        }

        /// <summary>
        /// 건물 구성이 바뀌었을 때 모든 시스템 재계산.
        /// 순서 중요: 수용 인구 → 전력(정전 판정) → 접근성 → 만족도(앞의 결과를 사용)
        /// </summary>
        public void RecalculateAll()
        {
            var operational = Operational();
            PopulationManager.Instance?.RecalculateCapacity(operational);
            PowerManager.Instance?.RecalculatePowerUsage(operational);
            ServiceAccessibilityManager.Instance?.RecalculateServiceMetrics(operational);
            TriggerSatisfactionUpdate();
        }

        public void TriggerSatisfactionUpdate()
        {
            if (SatisfactionManager.Instance != null)
            {
                SatisfactionManager.Instance.RecalculateSatisfaction(Operational());
            }
        }

        private void HandlePowerDataChanged(int used, int available)
        {
            // 전봇대가 켜지고 꺼지면 시설 운영 여부(접근성)도 바뀌므로 접근성 → 만족도 순서로 다시 계산 (사용자 결정 2026-11-24)
            ServiceAccessibilityManager.Instance?.RecalculateServiceMetrics(Operational());
            TriggerSatisfactionUpdate();
        }

        // ─── 공사·철거 기간 (사용자 기획 2026-12-03) ───

        /// <summary>
        /// 운영 중인 건물 (공사 중·철거 중 제외) — 수용 인구·전력·접근성·만족도·유지비는 이것으로 계산.
        /// 칸 점유·세이브는 공사·철거 중인 건물도 포함하는 PlacedBuildings
        /// </summary>
        public IReadOnlyList<BuildingInstance> OperationalBuildings => Operational();

        // 매번 새 목록 (재계산 중 이벤트로 다시 불려도 앞의 목록이 바뀌지 않게)
        private List<BuildingInstance> Operational()
        {
            var list = new List<BuildingInstance>(_placedBuildings.Count);
            foreach (var b in _placedBuildings)
                if (b != null && b.IsOperational) list.Add(b);
            return list;
        }

        /// <summary>공사·철거 중인 건물의 남은 주를 하나씩 줄임 (주간 틱 처음). 완공·철거 끝난 건물이 있으면 마을을 다시 계산</summary>
        public void AdvanceBuildingPhases()
        {
            bool changed = false;
            foreach (var b in new List<BuildingInstance>(_placedBuildings))
                if (b != null && !b.IsOperational && b.AdvanceWeek()) changed = true;
            if (changed) RecalculateAll(); // 철거 끝은 OnBuildingDestroyed에서도 다시 계산하지만, 완공은 여기서
        }

        private void HandleGasDataChanged(int used, int available)
        {
            TriggerSatisfactionUpdate();
        }

        /// <summary>
        /// 배치된 건물의 월 유지비 합계
        /// </summary>
        public int GetTotalMaintenanceCost()
        {
            int total = 0;
            foreach (var building in Operational()) // 공사·철거 중인 건물은 유지비 없음 (사용자 결정 2026-12-03)
            {
                if (building != null && building.Data != null)
                {
                    total += building.Data.maintenanceCost;
                }
            }
            return total;
        }

        /// <summary>
        /// 1주 틱: 인구 갱신 및 만족도 패널티 산출
        /// </summary>
        private void HandleWeeklyTick()
        {
            AdvanceBuildingPhases(); // 이번 주에 완공·철거가 끝난 건물부터 반영

            float currentSatisfaction = SatisfactionManager.Instance != null
                ? SatisfactionManager.Instance.CurrentAverageSatisfaction
                : 70f;

            PopulationManager.Instance?.ProcessWeeklyPopulationUpdate(currentSatisfaction);

            // 해금됐는데 없는 필수 시설 → 주마다 마을 만족도 감점 누적 (지으면 주마다 회복)
            SatisfactionManager.Instance?.ProcessWeeklyMissingFacilityPenalty();
            TriggerSatisfactionUpdate();
        }

        /// <summary>
        /// 1달(4주) 틱: 지원금 수령 → 유지비 지출 → 다음 달 전력 구매 → 가스 구매 순서로 정산
        /// (지원금이 먼저 들어와야 전력 구매 자금이 확보되므로 순서를 여기서 보장).
        /// 돈이 모자라면 전력을 정한 양까지 살 수 있는 만큼 먼저 사고, 남은 돈으로 가스를 산다 (사용자 기획 2026-11-24)
        /// </summary>
        private void HandleMonthlyTick()
        {
            int currentPopulation = PopulationManager.Instance != null
                ? PopulationManager.Instance.CurrentPopulation
                : 0;

            EconomyManager.Instance?.ProcessMonthlySettlement(currentPopulation, GetTotalMaintenanceCost());
            PowerManager.Instance?.ProcessMonthlyPowerPurchase();
            GasManager.Instance?.ProcessMonthlyGasPurchase();
        }
    }
}
