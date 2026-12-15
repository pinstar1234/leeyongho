using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using InfraTown.Building;
using InfraTown.Core;
using InfraTown.Economy;
using InfraTown.Population;
using InfraTown.Power;
using InfraTown.Satisfaction;
using InfraTown.Save;
using InfraTown.TimeSystem;

namespace InfraTown.Tests.Playtest
{
    /// <summary>
    /// 성향별 밸런스 측정 (-Mode balance_p1 ~ balance_p5, 사용자 요청 2026-12-16).
    /// 한 번 실행에 같은 성향으로 seed 10개를 씬을 새로 열어가며 엔딩(또는 12년 6개월)까지 돌리고, 실행마다 BALANCE_RESULT 한 줄을 남긴다.
    /// 성향은 '사람이 실제로 읽었는지'를 흉내 낸 규칙 묶음이다 (튜토리얼 화면 자체를 돌리지는 않음):
    ///  1 초보·설명 안 봄  2 초보·설명 읽음  3 숙련·설명 안 봄  4 숙련·설명 읽음  5 숙련·설명 읽음·세이브/로드로 최적화.
    /// 건설 위치·순서·지연·실수·슬라이더 값은 seed마다 무작위.
    /// </summary>
    public static partial class PlaytestRunner
    {
        private const int PersonaRuns = 10;
        private const int PersonaMaxWeeks = 600;

        private class PersonaRule
        {
            public int id;
            public string name;
            public float roadKnow, roadLearn;      // 도로에 닿아야 지어진다는 걸 아는 정도 (실패할 때마다 배움)
            public int poleLearnWeek;              // 전신주가 있어야 전기가 들어온다는 걸 알게 되는 주
            public int sliderWeek;                 // 종합 현황(지원금·전력·가스 슬라이더)을 쓰기 시작하는 주 (int.MaxValue = 끝까지 안 씀)
            public bool subsidyMax;
            public int adjustEvery;                // 슬라이더를 몇 주마다 보는지
            public float marginMin, marginMax;     // 사용량 대비 구매량 배율
            public bool nextMonthAware;            // 다음 달 계절 사용량으로 맞추는지 (아니면 지금 사용량)
            public int essentialDelayMin, essentialDelayMax; // 필수 시설 해금 뒤 짓기까지
            public int amenityDelayMin, amenityDelayMax;
            public float nimbyProb; public bool nimbyFar;
            public float mistakeDemolish;          // 주마다 실수로 아무 건물이나 철거할 확률
            public bool demolishNimbyWhenLow;
            public int houseThreshold, houseBatchMin, houseBatchMax;
            public float randomHouseProb;          // 주마다 이유 없이 주택을 지을 확률 (초보)
            public bool bestSpot;                  // 후보 자리 중 만족도에 가장 좋은 곳
            public bool saveLoad;
            public bool moneyReserve;              // 정산 때 쓸 돈(전력·가스 구매비)을 남겨 두고 짓는지 (돈 때문에 지고 나서 배움, 다회차)
            public float complaintReact;           // 필수 시설 주민 불만 대화(해금 뒤 4~12주, 시간을 멈추고 뜸)를 보고 2~6주 안에 짓는 확률 (설명을 안 읽는 성향, 2026-12-16 추가)
        }

        private class PersonaMetrics
        {
            public int blackoutWeeks, gasShortWeeks, unpoweredHouseWeeks, badWeeks, poorWeeks, fails, demolished, built, maxBadStreak;
            public int saves, loads;
            public float satSum, minSat = 100f; public int satCount;
            public int minSatWeek = -1; public string minSatCause = "";
            // 패배 기준을 바꿨다면 졌을지 (최근 24주 중 기준 이하 주 수의 최대값, 처음 12주에 닿은 주) — 기준 40·45·50
            public Queue<float> recentSat = new Queue<float>();
            public int[] maxWin = new int[3]; public int[] loseWeek = { -1, -1, -1 };
            public int minMoney = int.MaxValue, maxMoney;
            public int t2 = -1, t3 = -1, t4 = -1;
            public int fire = -1, police = -1, school = -1, hospital = -1;
            public int sliderStart = -1, poleLearned = -1, roadLearned = -1;
            public List<string> events = new List<string>();
            public PersonaMetrics Clone() { var c = (PersonaMetrics)MemberwiseClone(); c.events = new List<string>(events); c.recentSat = new Queue<float>(recentSat); c.maxWin = (int[])maxWin.Clone(); c.loseWeek = (int[])loseWeek.Clone(); return c; }
        }

        private static PersonaRule MakePersona(int id, System.Random r)
        {
            int R(int a, int b) => r.Next(a, b + 1);
            float F(float a, float b) => a + (float)r.NextDouble() * (b - a);
            switch (id)
            {
                case 1: return new PersonaRule { id = 1, name = "초보·설명 안 봄", roadKnow = F(0.2f, 0.45f), roadLearn = F(0.04f, 0.1f), poleLearnWeek = R(8, 48),
                    sliderWeek = r.NextDouble() < 0.25 ? int.MaxValue : R(12, 72), subsidyMax = r.NextDouble() < 0.5, adjustEvery = R(8, 16), marginMin = 0.8f, marginMax = 1.5f, nextMonthAware = false,
                    essentialDelayMin = 12, essentialDelayMax = 48, amenityDelayMin = 0, amenityDelayMax = 12, nimbyProb = F(0.3f, 0.7f), nimbyFar = false, mistakeDemolish = F(0.005f, 0.02f),
                    houseThreshold = 5, houseBatchMin = 1, houseBatchMax = 3, randomHouseProb = F(0.1f, 0.35f), complaintReact = 0.5f };
                case 2: return new PersonaRule { id = 2, name = "초보·설명 읽음", roadKnow = F(0.8f, 0.95f), roadLearn = 0.05f, poleLearnWeek = 0,
                    sliderWeek = R(0, 4), subsidyMax = r.NextDouble() < 0.8, adjustEvery = R(4, 8), marginMin = 1.0f, marginMax = 1.2f, nextMonthAware = false,
                    essentialDelayMin = 3, essentialDelayMax = 12, amenityDelayMin = 2, amenityDelayMax = 10, nimbyProb = F(0.05f, 0.25f), nimbyFar = true, mistakeDemolish = F(0f, 0.005f),
                    houseThreshold = 10, houseBatchMin = 1, houseBatchMax = 2, randomHouseProb = 0.03f };
                case 3: return new PersonaRule { id = 3, name = "숙련·설명 안 봄", roadKnow = F(0.5f, 0.7f), roadLearn = F(0.12f, 0.2f), poleLearnWeek = R(2, 8),
                    sliderWeek = R(2, 10), subsidyMax = true, adjustEvery = 4, marginMin = 1.0f, marginMax = 1.3f, nextMonthAware = r.NextDouble() < 0.6,
                    essentialDelayMin = 6, essentialDelayMax = 24, amenityDelayMin = 0, amenityDelayMax = 4, nimbyProb = F(0.15f, 0.4f), nimbyFar = false, mistakeDemolish = F(0f, 0.004f),
                    demolishNimbyWhenLow = true, houseThreshold = 30, houseBatchMin = 3, houseBatchMax = 6, randomHouseProb = 0.05f, complaintReact = 0.5f };
                case 4: return new PersonaRule { id = 4, name = "숙련·설명 읽음", roadKnow = 1f, poleLearnWeek = 0, sliderWeek = 0, subsidyMax = true, adjustEvery = R(2, 4),
                    marginMin = 1.05f, marginMax = 1.2f, nextMonthAware = true, essentialDelayMin = 0, essentialDelayMax = 3, amenityDelayMin = 0, amenityDelayMax = 2,
                    nimbyProb = 0f, nimbyFar = true, houseThreshold = R(10, 15), houseBatchMin = 2, houseBatchMax = 4 };
                default: return new PersonaRule { id = 5, name = "숙련·설명 읽음·세이브/로드 최적화", roadKnow = 1f, poleLearnWeek = 0, sliderWeek = 0, subsidyMax = true, adjustEvery = 2,
                    marginMin = 1.05f, marginMax = 1.15f, nextMonthAware = true, essentialDelayMin = 0, essentialDelayMax = 0, amenityDelayMin = 0, amenityDelayMax = 0,
                    nimbyProb = 0f, nimbyFar = true, demolishNimbyWhenLow = true, houseThreshold = R(12, 18), houseBatchMin = 3, houseBatchMax = 4, bestSpot = true, saveLoad = true };
            }
        }

        private static IEnumerator PersonaBatch(int personaId, int seedOffset = 0)
        {
            Section($"P{personaId}. 성향별 밸런스 측정 — seed {PersonaRuns}개 (seed {personaId * 1000 + seedOffset + 1}~)");
            BuildingManager.SkipDurationsForAutomatedTests = false; // 실제 공사 기간
            bool first = true;
            for (int s = 1; s <= PersonaRuns; s++)
            {
                int seed = personaId * 1000 + seedOffset + s;
                // 다회차 (사용자 요청 2026-12-16): 배드엔딩이면 팁을 읽고 배운 것을 반영해 같은 seed로 다시, 해피엔딩이 나오면 그 seed는 끝 (최대 PersonaMaxAttempts회차)
                var carry = new PersonaCarry();
                for (int attempt = 1; attempt <= PersonaMaxAttempts; attempt++)
                {
                    if (!first) yield return OpenFreshScene();
                    first = false;
                    yield return PersonaRun(personaId, seed, carry, attempt);
                    if (carry.result == "해피엔딩") break;
                    string learned = LearnFromRun(carry.rule, carry.cause, attempt);
                    Report.Add($"- {attempt}회차 뒤 배운 것: {learned}");
                }
            }
            Check($"성향 {personaId} — seed {PersonaRuns}개 × 최대 {PersonaMaxAttempts}회차 측정 완료", true);
        }

        private const int PersonaMaxAttempts = 6;

        /// <summary>
        /// 한 판을 끝낸 플레이어가 다음 판에 바꾸는 것: 경험(도로·전신주 규칙, 실수 줄이기) + 배드엔딩 팁이 가리킨 원인 고치기.
        /// 사람이 실제로 할 만한 만큼만 (완벽해지지는 않음). 바꾼 내용을 한 줄로
        /// </summary>
        private static string LearnFromRun(PersonaRule p, DefeatCause cause, int attempt)
        {
            var notes = new List<string>();
            // 경험: 한 판 해 봤으니 기본 규칙은 조금씩 익힘
            p.roadKnow = Mathf.Min(1f, p.roadKnow + 0.25f);
            p.poleLearnWeek /= 2;
            p.mistakeDemolish *= 0.6f;
            p.randomHouseProb *= 0.7f;
            if (p.sliderWeek == int.MaxValue && attempt >= 2) { p.sliderWeek = 40; notes.Add("두 판째 지고 종합 현황을 찾아봄"); }
            notes.Add("도로·전신주 규칙에 익숙해짐");

            switch (cause)
            {
                case DefeatCause.MissingFacilities:
                    p.essentialDelayMax = Mathf.Max(p.essentialDelayMin, p.essentialDelayMax / 2);
                    p.essentialDelayMin /= 2;
                    p.complaintReact = 1f;
                    notes.Add($"필수 시설을 더 빨리 지음 (해금 뒤 {p.essentialDelayMin}~{p.essentialDelayMax}주)");
                    break;
                case DefeatCause.GasShortage:
                case DefeatCause.PowerShortage:
                    p.sliderWeek = Mathf.Min(p.sliderWeek, 4);
                    p.marginMin = Mathf.Max(1f, p.marginMin) + 0.05f;
                    p.marginMax = Mathf.Max(p.marginMin, p.marginMax + 0.1f);
                    p.adjustEvery = Mathf.Max(2, p.adjustEvery - 2);
                    if (p.nextMonthAware) { } else if (attempt >= 2 || p.id >= 3) { p.nextMonthAware = true; notes.Add("다음 달 계절 사용량에 맞춰 삼"); }
                    if (cause == DefeatCause.PowerShortage) p.poleLearnWeek = 0;
                    notes.Add($"{(cause == DefeatCause.GasShortage ? "가스" : "전력")} 구매량을 넉넉히, {p.adjustEvery}주마다 확인");
                    break;
                case DefeatCause.Money:
                    p.sliderWeek = Mathf.Min(p.sliderWeek, 4);
                    p.subsidyMax = true;
                    p.moneyReserve = true;
                    p.randomHouseProb = 0f; // 유지비가 지원금을 넘은 걸 알고 필요할 때만 집을 지음
                    notes.Add("정산 때 쓸 돈을 남기고, 집은 필요할 때만 지음");
                    break;
                case DefeatCause.Nimby:
                    p.nimbyFar = true;
                    p.nimbyProb *= 0.5f;
                    p.demolishNimbyWhenLow = true;
                    notes.Add("불쾌 시설을 집에서 멀리");
                    break;
                case DefeatCause.OverCapacity:
                    p.houseThreshold += 10;
                    notes.Add("주택을 미리 지음");
                    break;
            }
            return string.Join(", ", notes);
        }

        private static IEnumerator OpenFreshScene()
        {
            var old = GameLoopManager.Instance;
            SaveSystem.ClearPendingLoad();
            Placed.Clear();
            EditorSceneManager.LoadSceneInPlayMode(SessionState.GetString(SceneKey, DefaultScene), new LoadSceneParameters(LoadSceneMode.Single));
            int guard = 0;
            while ((GameLoopManager.Instance == null || GameLoopManager.Instance == old) && guard++ < 600) yield return null;
            yield return Frames(5); // Start·첫 Update(시작 인구·첫 달 전력·가스)
            BuildingManager.SkipDurationsForAutomatedTests = false;
        }

        private static IEnumerator ReloadSlot(SaveData data)
        {
            var old = GameLoopManager.Instance;
            SaveSystem.PrepareLoad(data);
            EditorSceneManager.LoadSceneInPlayMode(SessionState.GetString(SceneKey, DefaultScene), new LoadSceneParameters(LoadSceneMode.Single));
            int guard = 0;
            while ((SaveSystem.HasPendingLoad || GameLoopManager.Instance == null || GameLoopManager.Instance == old) && guard++ < 600) yield return null;
            yield return Frames(3);
            BuildingManager.SkipDurationsForAutomatedTests = false;
        }

        private static int Week => TimeManager.Instance != null ? TimeManager.Instance.TotalWeeksPassed : 0;

        /// <summary>다회차 측정용: 같은 seed의 회차 사이에 성향 규칙(배운 것)과 지난 결과를 넘김</summary>
        private class PersonaCarry { public PersonaRule rule; public string result; public DefeatCause cause; public string tip; }

        private static IEnumerator PersonaRun(int personaId, int seed, PersonaCarry carry = null, int attempt = 1)
        {
            // 1회차는 예전 측정과 같은 난수 흐름 (seed로 성향을 만들고 이어서 씀), 2회차부터는 회차마다 다른 난수 + 지난 회차까지 배운 규칙
            var rng = new System.Random(attempt == 1 ? seed : seed * 7919 + attempt);
            UnityEngine.Random.InitState(attempt == 1 ? seed : seed * 7919 + attempt);
            var p = carry != null && carry.rule != null ? carry.rule : MakePersona(personaId, rng);
            if (carry != null) carry.rule = p;
            var m = new PersonaMetrics();
            var unlockWeek = new Dictionary<string, int>();
            var plannedDelay = new Dictionary<string, int>();
            int nextAdjust = 0;
            PersonaMetrics checkpointMetrics = null; SaveData checkpoint = null; float checkpointSat = 0f; int checkpointRetries = 0;
            int checkpointWeek = -1;
            var bm0 = BuildingManager.Instance;
            bm0.RequireRoadAccess = true;
            void Ev(string text) { if (m.events.Count < 40) m.events.Add($"{Week}주: {text}"); }
            Ev($"시작 (인구 {PopulationManager.Instance.CurrentPopulation}, 자금 {EconomyManager.Instance.CurrentMoney:N0})");

            string result = "미달성";
            DefeatCause defeatCause = DefeatCause.None; string defeatTip = "";
            while (Week < PersonaMaxWeeks)
            {
                var outcome = GameOutcomeManager.Instance;
                if (outcome != null && outcome.HasEnded)
                {
                    result = outcome.Result == GameResult.Victory ? "해피엔딩" : "배드엔딩";
                    Ev($"엔딩: {result}");
                    if (outcome.Result == GameResult.Defeat) { defeatCause = outcome.DefeatCause; defeatTip = outcome.DefeatTip; Ev(defeatTip); }
                    break;
                }

                var bm = BuildingManager.Instance; var eco = EconomyManager.Instance; var pop = PopulationManager.Instance;
                var power = PowerManager.Instance; var gas = InfraTown.Gas.GasManager.Instance; var sat = SatisfactionManager.Instance; var loop = GameLoopManager.Instance;
                bm.RequireRoadAccess = true;
                int w = Week;

                // 해금 기록
                foreach (var d in bm.AllBuildingData.Where(d => d != null && d.requiredPopulation > 0 && bm.IsBuildingUnlocked(d)))
                {
                    if (unlockWeek.ContainsKey(d.buildingID)) continue;
                    unlockWeek[d.buildingID] = w;
                    if (d.unlockTier == 2 && m.t2 < 0) { m.t2 = w; Ev($"T2 해금 (인구 {pop.CurrentPopulation})"); }
                    if (d.unlockTier == 3 && m.t3 < 0) { m.t3 = w; Ev($"T3 해금 (인구 {pop.CurrentPopulation})"); }
                    if (d.unlockTier == 4 && m.t4 < 0) { m.t4 = w; Ev($"T4 해금 (인구 {pop.CurrentPopulation})"); }
                    bool essential = d.category == BuildingType.Essential;
                    plannedDelay[d.buildingID] = essential ? rng.Next(p.essentialDelayMin, p.essentialDelayMax + 1) : rng.Next(p.amenityDelayMin, p.amenityDelayMax + 1);
                    if (essential && p.complaintReact > 0f && rng.NextDouble() < p.complaintReact)
                    {
                        int reactAt = rng.Next(4, 13) + rng.Next(2, 7); // 불만 대화 4~12주 + 반응 2~6주
                        if (reactAt < plannedDelay[d.buildingID]) plannedDelay[d.buildingID] = reactAt;
                    }
                }

                // 종합 현황 슬라이더
                if (w >= p.sliderWeek && w >= nextAdjust)
                {
                    if (m.sliderStart < 0) { m.sliderStart = w; Ev("종합 현황 슬라이더를 쓰기 시작"); }
                    nextAdjust = w + p.adjustEvery;
                    if (p.subsidyMax) eco.SetGovernmentSubsidyAmount(eco.GetMaxEligibleSubsidy());
                    else eco.SetGovernmentSubsidyAmount(eco.GetRequestedSubsidy() + (eco.GetMaxEligibleSubsidy() - eco.GetRequestedSubsidy()) / 2);
                    float margin = p.marginMin + (float)rng.NextDouble() * (p.marginMax - p.marginMin);
                    int pNeed = p.nextMonthAware ? power.NextMonthExpectedUsage : power.CurrentUsedPower;
                    int gNeed = p.nextMonthAware ? gas.NextMonthExpectedUsage : gas.CurrentUsedGas;
                    power.SetTargetPurchasedPower(Mathf.CeilToInt(pNeed * margin / 10f) * 10);
                    gas.SetTargetPurchasedGas(Mathf.CeilToInt(gNeed * margin / 10f) * 10);
                }

                bool knowsPoles = w >= p.poleLearnWeek;
                if (knowsPoles && m.poleLearned < 0) { m.poleLearned = w; if (p.poleLearnWeek > 0) Ev("전신주가 있어야 전기가 들어온다는 걸 알게 됨"); }
                if (knowsPoles && w % 4 == 0)
                    foreach (var b in loop.OperationalBuildings.Where(b => b != null && b.Data.category != BuildingType.Infrastructure && !power.IsBuildingPowered(b)).Take(5).ToList())
                        if (EnsurePoleCount(b)) m.built++;

                // 시설 (필수 → 편의 → 불쾌, 해금 뒤 계획한 지연이 지나면)
                // 남겨 두는 돈: 기본 500원, 돈 때문에 진 뒤로는 다음 정산 구매비(전력+가스)만큼 (다회차 학습, 2026-12-16)
                int Spend() => eco.CurrentMoney - Math.Max(500, p.moneyReserve ? (PowerManager.Instance?.MonthlyPurchaseCost ?? 0) + (InfraTown.Gas.GasManager.Instance?.MonthlyPurchaseCost ?? 0) : 0);
                bool Has(string id) => loop.PlacedBuildings.Any(b => b != null && b.Data.buildingID == id);
                var candidates = bm.AllBuildingData.Where(d => d != null && d.requiredPopulation > 0 && unlockWeek.ContainsKey(d.buildingID) && !Has(d.buildingID)
                                                               && w - unlockWeek[d.buildingID] >= plannedDelay[d.buildingID])
                    .OrderBy(d => d.category == BuildingType.Essential ? 0 : d.category == BuildingType.Facility ? 1 : 2).ToList();
                // 마을회관(T1, 해금 0)은 처음부터 — 없으면 편의 시설처럼
                var hall = bm.FindBuildingData("village_hall");
                if (hall != null && !Has("village_hall") && !Has("starter_meeting_hall") && w >= p.amenityDelayMax) candidates.Add(hall);
                foreach (var d in candidates)
                {
                    if (d.category == BuildingType.Nimbys)
                    {
                        if (!plannedDelay.ContainsKey(d.buildingID + "_decided")) plannedDelay[d.buildingID + "_decided"] = rng.NextDouble() < p.nimbyProb ? 1 : 0;
                        if (plannedDelay[d.buildingID + "_decided"] == 0) continue;
                    }
                    if (Spend() < d.constructionCost) break;
                    var b = PersonaPlace(d, p, rng, m, knowsPoles, Ev);
                    if (b != null)
                    {
                        Ev($"{d.buildingName} 착공 ({(d.category == BuildingType.Essential ? "필수" : d.category == BuildingType.Nimbys ? "불쾌" : "편의")})");
                        if (d.buildingID == "fire_station") m.fire = w; if (d.buildingID == "police_station") m.police = w;
                        if (d.buildingID == "school") m.school = w; if (d.buildingID == "hospital") m.hospital = w;
                    }
                    break; // 한 주에 시설 하나
                }

                // 주택
                var house = bm.FindBuildingData("house");
                bool houseBuilding = loop.PlacedBuildings.Any(b => b != null && b.Data.category == BuildingType.Housing && !b.IsOperational);
                int room = pop.MaxPopulationCapacity - pop.CurrentPopulation;
                int batch = 0;
                if (!houseBuilding && room <= p.houseThreshold) batch = rng.Next(p.houseBatchMin, p.houseBatchMax + 1);
                if (rng.NextDouble() < p.randomHouseProb) batch = Math.Max(batch, rng.Next(1, 3));
                for (int i = 0; i < batch && house != null && Spend() >= house.constructionCost; i++)
                    if (PersonaPlace(house, p, rng, m, knowsPoles, Ev) == null) break;

                // 철거: 실수 / 만족도가 낮으면 불쾌 시설
                if (rng.NextDouble() < p.mistakeDemolish)
                {
                    var all = loop.PlacedBuildings.Where(b => b != null && b.IsOperational).ToList();
                    if (all.Count > 0) { var b = all[rng.Next(all.Count)]; string n = b.Data.buildingName; if (b.TryDemolish()) { m.demolished++; Ev($"실수로 {n} 철거"); } }
                }
                if (p.demolishNimbyWhenLow && sat.CurrentAverageSatisfaction < 60f)
                {
                    var nimby = loop.PlacedBuildings.FirstOrDefault(b => b != null && b.IsOperational && b.Data.category == BuildingType.Nimbys);
                    if (nimby != null && nimby.TryDemolish()) { m.demolished++; Ev($"만족도가 낮아 {nimby.Data.buildingName} 철거"); }
                }

                // 세이브/로드 (성향 5): 24주마다 저장, 다음 24주가 나빴으면 불러와 다른 선택으로 다시 (체크포인트마다 2번까지)
                if (p.saveLoad && w > 0 && w % 24 == 0 && w != checkpointWeek)
                {
                    bool bad = checkpoint != null && (sat.CurrentAverageSatisfaction < checkpointSat - 2f || m.blackoutWeeks > checkpointMetrics.blackoutWeeks
                                                      || m.gasShortWeeks > checkpointMetrics.gasShortWeeks || m.badWeeks > checkpointMetrics.badWeeks);
                    if (bad && checkpointRetries < 2)
                    {
                        checkpointRetries++;
                        int loads = m.loads + 1, saves = m.saves;
                        var keep = m.events.ToList();
                        m = checkpointMetrics.Clone(); m.loads = loads; m.saves = saves; m.events = keep;
                        Ev($"결과가 나빠 {checkpointWeek}주 저장을 불러옴 ({checkpointRetries}번째)");
                        yield return ReloadSlot(checkpoint);
                        unlockWeek.Clear(); plannedDelay.Clear(); nextAdjust = 0;
                        foreach (var d in BuildingManager.Instance.AllBuildingData.Where(d => d != null && d.requiredPopulation > 0 && BuildingManager.Instance.IsBuildingUnlocked(d)))
                        { unlockWeek[d.buildingID] = Week; plannedDelay[d.buildingID] = 0; }
                        continue;
                    }
                    if (SaveSystem.SaveGame(3))
                    {
                        m.saves++; checkpoint = SaveSystem.LoadData(3); checkpointMetrics = m.Clone(); checkpointSat = sat.CurrentAverageSatisfaction;
                        checkpointRetries = 0; checkpointWeek = w;
                    }
                }

                // 한 주 진행 + 기록
                yield return WaitWeeks(1);
                eco = EconomyManager.Instance; power = PowerManager.Instance; gas = InfraTown.Gas.GasManager.Instance; sat = SatisfactionManager.Instance; loop = GameLoopManager.Instance; pop = PopulationManager.Instance;
                m.minMoney = Math.Min(m.minMoney, eco.CurrentMoney); m.maxMoney = Math.Max(m.maxMoney, eco.CurrentMoney);
                if (power.CurrentUsedPower > power.CurrentAvailablePower) { if (m.blackoutWeeks == 0) Ev($"처음 전력 부족 ({power.CurrentUsedPower}/{power.CurrentAvailablePower}kW)"); m.blackoutWeeks++; }
                if (gas.IsGasShortage) { if (m.gasShortWeeks == 0) Ev($"처음 가스 부족 ({gas.CurrentUsedGas}/{gas.CurrentAvailableGas})"); m.gasShortWeeks++; }
                if (loop.OperationalBuildings.Any(b => b != null && b.Data.category == BuildingType.Housing && !power.IsHousingPowered(b))) m.unpoweredHouseWeeks++;
                float s2 = sat.CurrentAverageSatisfaction;
                m.satSum += s2; m.satCount++;
                m.recentSat.Enqueue(s2); while (m.recentSat.Count > 24) m.recentSat.Dequeue();
                float[] th = { 40f, 45f, 50f };
                for (int k = 0; k < 3; k++)
                {
                    int cnt = m.recentSat.Count(v => v <= th[k]);
                    m.maxWin[k] = Math.Max(m.maxWin[k], cnt);
                    if (cnt >= 12 && m.loseWeek[k] < 0) m.loseWeek[k] = Week;
                }
                if (s2 < m.minSat)
                {
                    m.minSat = s2; m.minSatWeek = Week;
                    int offHouses = loop.OperationalBuildings.Count(b => b != null && b.Data.category == BuildingType.Housing && !power.IsHousingPowered(b));
                    int allHouses = loop.OperationalBuildings.Count(b => b != null && b.Data.category == BuildingType.Housing);
                    m.minSatCause = $"missing{sat.TotalMissingFacilityPenalty:F0}/off{offHouses}of{allHouses}/gas{gas.GetGasShortageSatisfactionPenalty():F0}/over{pop.CurrentPopulation - pop.MaxPopulationCapacity}";
                }
                if (s2 <= 30f) m.badWeeks++;
                if (s2 < 50f) m.poorWeeks++;
                if (GameOutcomeManager.Instance != null) m.maxBadStreak = Math.Max(m.maxBadStreak, GameOutcomeManager.Instance.BadStreakWeeks);
            }

            var fpop = PopulationManager.Instance; var fsat = SatisfactionManager.Instance; var floop = GameLoopManager.Instance;
            int houses = floop.PlacedBuildings.Count(b => b != null && b.Data.category == BuildingType.Housing);
            int nimbys = floop.PlacedBuildings.Count(b => b != null && b.Data.category == BuildingType.Nimbys);
            if (carry != null) { carry.result = result; carry.cause = defeatCause; carry.tip = defeatTip; }
            Report.Add($"\n### 성향 {p.id} ({p.name}) seed {seed} {attempt}회차 — {result}, {Week}주\n");
            if (!string.IsNullOrEmpty(defeatTip)) Report.Add($"- **배드엔딩 팁**: {defeatTip}");
            foreach (var e in m.events) Report.Add($"- {e}");
            string line = string.Join("\t", new[]
            {
                "BALANCE_RESULT", $"persona={p.id}", $"seed={seed}", $"attempt={attempt}", $"result={result}", $"cause={defeatCause}", $"weeks={Week}", $"pop={fpop.CurrentPopulation}", $"cap={fpop.MaxPopulationCapacity}",
                $"money={EconomyManager.Instance.CurrentMoney}", $"minMoney={m.minMoney}", $"avgSat={(m.satCount > 0 ? m.satSum / m.satCount : 0f):F1}", $"minSat={m.minSat:F1}",
                $"finalSat={fsat.CurrentAverageSatisfaction:F1}", $"minSatWeek={m.minSatWeek}", $"win40={m.maxWin[0]}", $"win45={m.maxWin[1]}", $"win50={m.maxWin[2]}", $"lose45={m.loseWeek[1]}", $"lose50={m.loseWeek[2]}", $"minSatCause={m.minSatCause}", $"good={fsat.GoodHousingRatio:F2}", $"t2={m.t2}", $"t3={m.t3}", $"t4={m.t4}",
                $"fire={m.fire}", $"police={m.police}", $"school={m.school}", $"hospital={m.hospital}", $"blackout={m.blackoutWeeks}", $"gasShort={m.gasShortWeeks}",
                $"unpoweredHouse={m.unpoweredHouseWeeks}", $"bad={m.badWeeks}", $"poor={m.poorWeeks}", $"maxBadStreak={m.maxBadStreak}", $"fails={m.fails}",
                $"demolished={m.demolished}", $"houses={houses}", $"nimby={nimbys}", $"sliderStart={m.sliderStart}", $"poleLearned={m.poleLearned}",
                $"roadLearned={m.roadLearned}", $"saves={m.saves}", $"loads={m.loads}", $"buildings={floop.PlacedBuildings.Count(b => b != null)}"
            });
            Report.Add("");
            Report.Add("`" + line + "`");
            Debug.Log(line);
        }

        /// <summary>성향에 맞게 한 채 설치: 도로 규칙을 모르면 아무 데나 시도(실패하며 배움), 불쾌 시설은 멀리/가까이, 최적화는 후보 중 가장 좋은 자리</summary>
        private static BuildingInstance PersonaPlace(BuildingData data, PersonaRule p, System.Random rng, PersonaMetrics m, bool knowsPoles, Action<string> ev, int depth = 0)
        {
            var bm = BuildingManager.Instance;
            var center = VillageCenter();
            if (rng.NextDouble() > p.roadKnow)
            {
                // 도로를 신경 쓰지 않고 마을 근처 아무 데나 클릭
                var c = new Vector2Int(Mathf.Clamp(center.x + rng.Next(-14, 15), 0, 59), Mathf.Clamp(center.y + rng.Next(-10, 11), 0, 39));
                var b0 = bm.CanPlaceAt(data, c, out _) ? Place(data.buildingID, c.x, c.y, null) : null;
                if (b0 == null)
                {
                    m.fails++;
                    p.roadKnow = Mathf.Min(1f, p.roadKnow + p.roadLearn);
                    if (p.roadKnow >= 0.95f && m.roadLearned < 0) { m.roadLearned = Week; ev("건물은 도로 옆에만 지어진다는 걸 익힘"); }
                    return null;
                }
                if (knowsPoles) EnsurePoleCount(b0);
                return b0;
            }

            var valid = new List<Vector2Int>();
            for (int x = 0; x < 60; x++) for (int y = 0; y < 40; y++) { var c = new Vector2Int(x, y); if (bm.CanPlaceAt(data, c, out _)) valid.Add(c); }
            if (valid.Count == 0)
            {
                // 자리가 없으면 도로를 새로 깐다 (아무 도로 끝에서 한 줄)
                if (depth < 3 && ExtendRoad(rng) > 0) { m.built++; return PersonaPlace(data, p, rng, m, knowsPoles, ev, depth + 1); }
                m.fails++; return null;
            }

            Vector2Int pick;
            var houses = GameLoopManager.Instance.PlacedBuildings.Where(b => b != null && b.Data.category == BuildingType.Housing).Select(b => b.OriginGridPos).ToList();
            int Dist(Vector2Int a, Vector2Int b) => Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
            if (data.category == BuildingType.Nimbys)
            {
                pick = p.nimbyFar
                    ? valid.OrderByDescending(c => houses.Count == 0 ? 0 : houses.Min(h => Dist(c, h))).First()
                    : valid.OrderBy(c => Dist(c, center) + rng.Next(0, 4)).First();
            }
            else if (p.bestSpot && data.category != BuildingType.Housing)
            {
                // 반경 안 주택이 가장 많은 곳 (후보 가까운 120칸 중)
                int r = Mathf.Max(1, data.satisfactionRadius);
                pick = valid.OrderBy(c => Dist(c, center)).Take(120).OrderByDescending(c => houses.Count(h => Dist(c, h) <= r)).ThenBy(c => rng.Next()).First();
            }
            else if (p.bestSpot)
            {
                // 주택: 좋은 시설 영향 합이 크고 불쾌 시설 영향이 없는 곳
                var affectors = GameLoopManager.Instance.PlacedBuildings.Where(b => b != null && b.Data.category != BuildingType.Housing && Mathf.Abs(b.Data.satisfactionImpact) > 0).ToList();
                pick = valid.OrderBy(c => Dist(c, center)).Take(150)
                    .OrderByDescending(c => affectors.Where(a => Dist(c, a.OriginGridPos) <= a.Data.satisfactionRadius).Sum(a => a.Data.satisfactionImpact)).ThenBy(c => rng.Next()).First();
            }
            else
            {
                // 가운데 근처에서 조금씩 무작위
                pick = valid.OrderBy(c => Dist(c, center) + rng.Next(0, 6)).First();
            }
            var b = Place(data.buildingID, pick.x, pick.y, null);
            if (b == null) { m.fails++; return null; }
            m.built++;
            if (knowsPoles) EnsurePoleCount(b);
            return b;
        }

        private static bool EnsurePoleCount(BuildingInstance b)
        {
            if (b == null || PowerManager.Instance.IsBuildingPowered(b)) return false;
            EnsurePole(b);
            return true;
        }

        /// <summary>아무 도로 칸에서 무작위 방향으로 빈 칸이 이어지는 만큼(최대 12칸) 도로를 깐다. 깐 칸 수</summary>
        private static int ExtendRoad(System.Random rng)
        {
            var bm = BuildingManager.Instance;
            var road = bm.FindBuildingData("road");
            if (road == null) return 0;
            var roads = GameLoopManager.Instance.PlacedBuildings.Where(b => b != null && b.Data.IsRoad).Select(b => b.OriginGridPos).ToList();
            var dirs = new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
            for (int attempt = 0; attempt < 30 && roads.Count > 0; attempt++)
            {
                var start = roads[rng.Next(roads.Count)];
                var dir = dirs[rng.Next(4)];
                int laid = 0;
                var c = start + dir;
                while (laid < 12 && c.x >= 0 && c.y >= 0 && c.x < 60 && c.y < 40 && bm.CanPlaceAt(road, c, out _))
                {
                    if (Place("road", c.x, c.y, null) == null) break;
                    laid++; c += dir;
                }
                if (laid >= 3) return laid;
            }
            return 0;
        }
    }
}
