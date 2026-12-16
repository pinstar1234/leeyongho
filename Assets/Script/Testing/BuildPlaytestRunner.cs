// 실제 빌드(Windows 플레이어) 안에서 도는 자동 플레이 테스트 (사용자 요청 2026-11-24).
// Tools/run-build-test.ps1이 INFRATOWN_BUILD_TEST 정의를 넣어 테스트용으로 빌드하고,
// 실행 파일을 -infratownTest -infratownSeed <seed> -infratownTestOut <결과 파일> 인자로 여러 번 실행한다.
// 일반 빌드에는 들어가지 않는다 (에디터에서는 컴파일 확인용으로만 포함, 실행되지 않음).
#if UNITY_EDITOR || INFRATOWN_BUILD_TEST
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using InfraTown.Building;
using InfraTown.Core;
using InfraTown.Economy;
using InfraTown.EventSystem;
using InfraTown.Gas;
using InfraTown.Population;
using InfraTown.Power;
using InfraTown.Satisfaction;
using InfraTown.Save;
using InfraTown.Services;
using InfraTown.TimeSystem;

namespace InfraTown.Testing
{
    public class BuildPlaytestRunner : MonoBehaviour
    {
        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private int _seed;
        private string _outPath;
        private readonly List<string> _results = new List<string>();
        private readonly List<string> _consoleErrors = new List<string>();

        // 지금 돌고 있는 검사의 첫 실패 이유 (null = 통과)
        private string _failure;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Application.isEditor) return;
            var args = Environment.GetCommandLineArgs();
            if (!args.Contains("-infratownTest")) return;

            var go = new GameObject("BuildPlaytestRunner");
            DontDestroyOnLoad(go);
            var runner = go.AddComponent<BuildPlaytestRunner>();
            runner._seed = int.TryParse(Arg(args, "-infratownSeed"), out int s) ? s : 1;
            runner._outPath = Arg(args, "-infratownTestOut") ?? Path.Combine(Application.persistentDataPath, "build-test-result.txt");
            // 자동 저장(1주마다)이 플레이어의 실제 세이브 폴더를 덮어쓰지 않도록 테스트 폴더로
            SaveSystem.FolderOverrideForTests = Path.Combine(Application.temporaryCachePath, $"BuildTestSaves_{runner._seed}");
            InfraTown.EventSystem.TutorialDialogues.SkipForAutomatedTests = true; // 튜토리얼(시간 정지·건물 잠금, 2026-11-26)은 시나리오를 막으므로 건너뜀
            BuildingManager.SkipDurationsForAutomatedTests = true; // 공사·철거 기간(2026-12-03)은 Build_ConstructionDurations에서만 확인
        }

        private static string Arg(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        private void OnEnable() => Application.logMessageReceived += OnLog;
        private void OnDisable() => Application.logMessageReceived -= OnLog;

        private void OnLog(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                _consoleErrors.Add($"{type}: {message.Split('\n')[0]}");
        }

        // ───────────────────────── 실행 ─────────────────────────

        private IEnumerator Start()
        {
            UnityEngine.Random.InitState(_seed);
            float started = Time.realtimeSinceStartup;
            WriteLine($"RUN\t{_seed}\t{UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}\t{Application.version}");

            // 씬 Start·첫 Update(오프닝 시작)가 끝나도록 몇 프레임 기다림
            for (int i = 0; i < 5; i++) yield return null;

            // 해금 인구(2026-12-16: T2 150 / T3 400 / T4 1200)는 주택 30채(300명) 기준 시나리오에서 닿지 않으므로 예전 값(50/150/300)으로 메모리에서만 (빌드 플레이어라 에셋에 안 남음)
            if (BuildingManager.Instance != null)
                foreach (var d in BuildingManager.Instance.AllBuildingData)
                    if (d != null && d.unlockTier >= 2) d.requiredPopulation = d.unlockTier == 2 ? 50 : d.unlockTier == 3 ? 150 : 300;

            var tests =new (string name, Func<IEnumerator> body)[]
            {
                ("Boot_ManagersPresent", Boot_ManagersPresent),
                ("Boot_BuildingData13", Boot_BuildingData13),
                ("Boot_FirstMonthPowerGasBought", Boot_FirstMonthPowerGasBought),
                ("Boot_StartsWinterWeek1", Boot_StartsWinterWeek1),
                ("Story_OpeningRunsWithoutDialogueUI", Story_OpeningRunsWithoutDialogueUI),
                ("Time_WeekPassesInRealTime", Time_WeekPassesInRealTime),
                ("Time_SpeedSetsTimeScale", Time_SpeedSetsTimeScale),
                ("Time_PauseLockStopsTime", Time_PauseLockStopsTime),
                ("Time_MonthSkipFourWeeks", Time_MonthSkipFourWeeks),
                ("Time_SkipStopsOnEventPause", Time_SkipStopsOnEventPause),
                ("Build_LockedBuildingRejected", Build_LockedBuildingRejected),
                ("Build_RoadAccessRequired", Build_RoadAccessRequired),
                ("Build_HouseCostsMoney", Build_HouseCostsMoney),
                ("Build_OccupiedCellRejected", Build_OccupiedCellRejected),
                ("Build_NoMoneyRejected", Build_NoMoneyRejected),
                ("Build_RotateQE", Build_RotateQE),
                ("Build_DemolishFreesCells", Build_DemolishFreesCells),
                ("Build_DragPlacement", Build_DragPlacement),
                ("Build_RoadVariantR", Build_RoadVariantR),
                ("Build_ConstructionDurations", Build_ConstructionDurations),
                ("Build_BulkDemolition", Build_BulkDemolition),
                ("Pop_WeeklyInflow", Pop_WeeklyInflow),
                ("Pop_UnlocksAllTiersAt300", Pop_UnlocksAllTiersAt300),
                ("Satisfaction_MiddleVillage84", Satisfaction_MiddleVillage84),
                ("Satisfaction_EssentialsRaise", Satisfaction_EssentialsRaise),
                ("Power_BuildingPlusSeasonal", Power_BuildingPlusSeasonal),
                ("Power_PoleGridRadius", Power_PoleGridRadius),
                ("Economy_MonthlySettlement", Economy_MonthlySettlement),
                ("Power_TargetAppliesNextMonth", Power_TargetAppliesNextMonth),
                ("Gas_TargetAppliesNextMonth", Gas_TargetAppliesNextMonth),
                ("Season_YearCyclePowerGas", Season_YearCyclePowerGas),
                ("Power_BlackoutPenalty", Power_BlackoutPenalty),
                ("Gas_ShortagePenalty", Gas_ShortagePenalty),
                ("Settlement_WarningTwoWeeksBefore", Settlement_WarningTwoWeeksBefore),
                ("Settlement_PartialPurchasePowerFirst", Settlement_PartialPurchasePowerFirst),
                ("Power_PolesOffOuterFirst", Power_PolesOffOuterFirst),
                ("Build_RandomPlacementSeed", Build_RandomPlacementSeed),
                ("Save_FiveSlotsWrite", Save_FiveSlotsWrite),
                ("Save_ContinueChosenSlot", Save_ContinueChosenSlot),
                ("Save_PlayContinuesAfterLoad", Save_PlayContinuesAfterLoad),
                ("Save_AutoSaveWeekly", Save_AutoSaveWeekly),
                ("Outcome_DefeatAfter12BadWeeks", Outcome_DefeatAfter12BadWeeks),
                ("Outcome_VictoryAt480Weeks", Outcome_VictoryAt480Weeks),
                ("Console_NoErrors", Console_NoErrors),
            };

            int failed = 0;
            foreach (var test in tests)
            {
                _failure = null;
                float t0 = Time.realtimeSinceStartup;
                yield return RunSafely(test.body());
                float seconds = Time.realtimeSinceStartup - t0;
                if (_failure != null) failed++;
                WriteLine($"TEST\t{test.name}\t{(_failure == null ? "O" : "X")}\t{seconds:F1}\t{Clean(_failure)}");
                ClearDialogues();
            }

            WriteLine($"END\t{tests.Length - failed}\t{tests.Length}\t{Time.realtimeSinceStartup - started:F1}");
            Flush();
            Application.Quit(failed == 0 ? 0 : 2);
        }

        /// <summary>코루틴 안 예외를 잡아 그 검사만 실패로 처리 (중첩 IEnumerator도 펼쳐서 실행)</summary>
        private IEnumerator RunSafely(IEnumerator root)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var top = stack.Peek();
                object current;
                try
                {
                    if (!top.MoveNext()) { stack.Pop(); continue; }
                    current = top.Current;
                }
                catch (Exception e)
                {
                    Fail($"예외 {e.GetType().Name}: {e.Message}");
                    yield break;
                }
                if (current is IEnumerator nested) { stack.Push(nested); continue; }
                yield return current;
            }
        }

        private static string Clean(string s) => s == null ? "" : s.Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");

        private void WriteLine(string line)
        {
            _results.Add(line);
            Flush(); // 도중에 멈춰도 그때까지 결과가 남도록
        }

        private void Flush()
        {
            try
            {
                var dir = Path.GetDirectoryName(_outPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllLines(_outPath, _results, new UTF8Encoding(false));
            }
            catch (Exception e) { Debug.LogWarning($"[BuildPlaytest] 결과 파일 쓰기 실패: {e.Message}"); }
        }

        // ───────────────────────── 검사 도우미 ─────────────────────────

        private void Fail(string reason)
        {
            if (_failure == null) _failure = reason;
        }

        /// <summary>조건이 거짓이면 실패 이유를 남김 (첫 실패만 기록)</summary>
        private bool Expect(bool condition, string reason)
        {
            if (!condition) Fail(reason);
            return condition;
        }

        private static BuildingManager Buildings => BuildingManager.Instance;
        private static TimeManager TimeM => TimeManager.Instance;

        private static BuildingInstance[,] Grid =>
            (BuildingInstance[,])typeof(BuildingManager).GetField("_occupiedGrid", AnyInstance).GetValue(Buildings);

        private static BuildingData Data(string id) => Buildings.AllBuildingData.First(d => d != null && d.buildingID == id);

        private static int SizeOf(BuildingData d) => d.sizeType == BuildingSizeType.Small ? 1 : d.sizeType == BuildingSizeType.Medium ? 2 : 4;

        private static object Call(object target, string method, params object[] args) =>
            target.GetType().GetMethod(method, AnyInstance).Invoke(target, args);

        /// <summary>그 칸의 건물 (도로는 일반 칸, 나머지는 도로 위 전신주부터)</summary>
        private static BuildingInstance At(BuildingData data, int x, int y) =>
            data.IsRoad ? Grid[x, y] : Buildings.GetBuildingAt(new Vector2Int(x, y));

        /// <summary>실제 건설 경로(TryPlaceBuilding)로 설치. 실패하면 null</summary>
        private static BuildingInstance Place(string id, int x, int y, float rotationY = 0f)
        {
            var grid = Grid;
            if (x < 0 || y < 0 || x >= grid.GetLength(0) || y >= grid.GetLength(1)) { Buildings.SelectBuildingToBuild(Data(id)); Call(Buildings, "TryPlaceBuilding", new Vector2Int(x, y)); Buildings.CancelBuildingMode(); return null; } // 맵 밖: 실제 경로로 시도만 (예외가 나면 그 검사 실패)
            var data = Data(id);
            Buildings.SelectBuildingToBuild(data);
            float delta = Mathf.DeltaAngle(Buildings.CurrentRotationY, rotationY);
            if (Mathf.Abs(delta) > 0.1f) Buildings.RotatePreview(delta);
            var before = At(data, x, y);
            Call(Buildings, "TryPlaceBuilding", new Vector2Int(x, y));
            Buildings.CancelBuildingMode();
            var placed = At(data, x, y);
            return placed != null && placed != before && placed.Data == data ? placed : null;
        }

        /// <summary>
        /// 도로에 맞닿아 있지 않으면 바로 옆(아래 → 왼쪽 → 위 → 오른쪽) 빈 칸에 도로를 하나 깐 뒤 설치 (사용자 기획 2026-11-24: 도로 접근 조건).
        /// 설치에 실패하면 깔았던 도로는 다시 철거한다. 도로 규칙과 상관없는 검사에서 외딴 곳에 지을 때 사용
        /// </summary>
        private static BuildingInstance PlaceWithRoad(string id, int x, int y, float rotationY = 0f, List<BuildingInstance> laidRoads = null)
        {
            var data = Data(id);
            var pos = new Vector2Int(x, y);
            BuildingInstance road = null;
            if (!data.IsRoad && !Buildings.HasRoadAccess(data, pos))
            {
                var size = data.GridSize;
                var candidates = new[] { new Vector2Int(x, y - 1), new Vector2Int(x - 1, y), new Vector2Int(x, y + size.y), new Vector2Int(x + size.x, y) };
                foreach (var c in candidates)
                {
                    if (c.x < 0 || c.y < 0 || c.x >= 60 || c.y >= 40 || Grid[c.x, c.y] != null || Buildings.GetRoadPoleAt(c) != null) continue;
                    road = Place("road", c.x, c.y);
                    if (road != null) break;
                }
            }
            var placed = Place(id, x, y, rotationY);
            if (placed == null && road != null) Demolish(road);
            else if (road != null) laidRoads?.Add(road);
            return placed;
        }

        private static void Demolish(BuildingInstance b)
        {
            if (b != null) b.DestroyBuilding();
        }

        private static void AdvanceWeek()
        {
            Call(TimeM, "AdvanceOneWeek");
            ClearDialogues();
        }

        private static void AdvanceWeeks(int n)
        {
            for (int i = 0; i < n; i++) AdvanceWeek();
        }

        private static void AdvanceToNextMonth()
        {
            int month = TimeM.CurrentMonth;
            while (TimeM.CurrentMonth == month) AdvanceWeek();
        }

        /// <summary>대화창 UI가 붙어 있어도 테스트가 멈추지 않도록 대화·컷씬·이름 입력을 정리</summary>
        private static void ClearDialogues()
        {
            var triggers = FindObjectOfType<DialogueTriggers>();
            if (triggers != null && triggers.IsWaitingForPlayerName) triggers.SubmitPlayerName("민수");
            if (CutsceneManager.Instance != null && CutsceneManager.Instance.IsPlaying) CutsceneManager.Instance.ClearAll();
            if (DialogueEventManager.Instance != null && DialogueEventManager.Instance.IsBusy) DialogueEventManager.Instance.ClearAll();
        }

        /// <summary>전력·가스를 충분히 사서 공급 부족 감점을 없앰</summary>
        private static void EnsureSupply()
        {
            var power = PowerManager.Instance;
            if (power.TargetPurchasedPower < 1000) power.SetTargetPurchasedPower(1000);
            if (power.IsPowerShortage) power.ProcessMonthlyPowerPurchase();
            var gas = GasManager.Instance;
            if (gas.TargetPurchasedGas < 500) gas.SetTargetPurchasedGas(500);
            if (gas.IsGasShortage) gas.ProcessMonthlyGasPurchase();
        }

        private static int WeekIndex => ((TimeM.CurrentYear - 1) * TimeManager.MonthsPerYear + (TimeM.CurrentMonth - 1)) * TimeManager.WeeksPerMonth + TimeM.CurrentWeek;

        private static IEnumerator RealSeconds(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        private static float Satisfaction => SatisfactionManager.Instance.CurrentAverageSatisfaction;

        // 마을 배치 (에디터 자동 플레이 테스트와 같은 밸런스 기준 배치)
        /// <summary>
        /// 기준 마을 도로 (사용자 기획 2026-11-24: 건물은 도로에 맞닿아야 설치) — y=1 줄(주택 y=0·시설 y=2~3이 닿음), y=4 줄(시설·필수 시설 y=5가 닿음), x 0~29
        /// </summary>
        private static readonly (string id, int x, int y)[] TownRoads =
            Enumerable.Range(0, 30).Select(x => ("road", x, 1)).Concat(Enumerable.Range(0, 30).Select(x => ("road", x, 4))).ToArray();

        private static readonly (string id, int x, int y)[] MiddleLayout = TownRoads.Concat(new[]
        {
            ("village_hall", 2, 2), ("convenience_store", 9, 2), ("bus_stop", 16, 2), ("senior_center", 23, 2),
            // 사용자 결정 2026-11-24: 전봇대 범위 밖 건물은 전기가 꺼지므로 기준 마을 전체(주택·시설·필수 시설)를 덮는 전봇대 4개 (반경 4) — 도로 위에 세움
            ("power_pole", 4, 1), ("power_pole", 13, 1), ("power_pole", 22, 1), ("power_pole", 29, 1),
        }).ToArray();
        private static readonly (string id, int x, int y)[] EssentialLayout =
        {
            ("hospital", 2, 5), ("school", 9, 5), ("fire_station", 16, 5), ("police_station", 20, 5),
        };

        private static void PlaceLayout((string id, int x, int y)[] layout)
        {
            foreach (var (id, x, y) in layout) Place(id, x, y);
        }

        // ───────────────────────── 0. 시작 ─────────────────────────

        private IEnumerator Boot_ManagersPresent()
        {
            Expect(GameLoopManager.Instance != null, "GameLoopManager 없음");
            Expect(EconomyManager.Instance != null, "EconomyManager 없음");
            Expect(PopulationManager.Instance != null, "PopulationManager 없음");
            Expect(PowerManager.Instance != null, "PowerManager 없음");
            Expect(GasManager.Instance != null, "GasManager 없음 (GameLoopManager가 자동 추가해야 함)");
            Expect(SatisfactionManager.Instance != null, "SatisfactionManager 없음");
            Expect(ServiceAccessibilityManager.Instance != null, "ServiceAccessibilityManager 없음");
            Expect(TimeM != null, "TimeManager 없음");
            Expect(Buildings != null, "BuildingManager 없음");
            Expect(GameOutcomeManager.Instance != null, "GameOutcomeManager 없음");
            yield break;
        }

        private IEnumerator Boot_BuildingData13()
        {
            int count = Buildings.AllBuildingData.Count(d => d != null);
            Expect(count == 13, $"건물 데이터 {count}종 (13종이어야 함)");
            Expect(Buildings.AllBuildingData.All(d => d == null || d.buildingPrefab != null), "프리팹이 없는 건물이 있음");
            yield break;
        }

        private IEnumerator Boot_FirstMonthPowerGasBought()
        {
            var power = PowerManager.Instance;
            var gas = GasManager.Instance;
            var eco = EconomyManager.Instance;
            Expect(power.CurrentAvailablePower == power.TargetPurchasedPower, $"첫 달 전력 {power.CurrentAvailablePower}kW (구매량 {power.TargetPurchasedPower})");
            Expect(gas.CurrentAvailableGas == gas.TargetPurchasedGas, $"첫 달 가스 {gas.CurrentAvailableGas} (구매량 {gas.TargetPurchasedGas})");
            // 첫 달 전력·가스는 무료 (사용자 결정 2026-12-16) → 시작 자금 그대로
            int expected = eco.InitialMoney - (power.FirstMonthFree ? 0 : power.MonthlyPurchaseCost) - (gas.FirstMonthFree ? 0 : gas.MonthlyPurchaseCost);
            Expect(eco.CurrentMoney == expected, $"잔액 {eco.CurrentMoney:N0}원 (예상 {expected:N0}원)");
            yield break;
        }

        private IEnumerator Boot_StartsWinterWeek1()
        {
            Expect(TimeM.CurrentYear == 1 && TimeM.CurrentMonth == 1 && TimeM.CurrentWeek == 1,
                $"시작 날짜 {TimeM.CurrentYear}년 {TimeM.CurrentMonth}월 {TimeM.CurrentWeek}주차");
            Expect(TimeM.CurrentSeason == Season.Winter, $"시작 계절 {TimeM.CurrentSeason}");
            Expect(Mathf.Approximately(TimeM.SecondsPerWeek, 180f), $"1주 {TimeM.SecondsPerWeek}초 (180초여야 함)");
            yield break;
        }

        private IEnumerator Story_OpeningRunsWithoutDialogueUI()
        {
            var triggers = FindObjectOfType<DialogueTriggers>();
            if (!Expect(triggers != null, "DialogueTriggers 없음")) yield break;
            yield return Frames(3);
            ClearDialogues();
            yield return Frames(2);
            Expect(triggers.StoryStarted, "오프닝(이야기)이 시작되지 않음");
            Expect(!TimeM.IsEventPaused, $"오프닝 뒤에도 시간이 멈춰 있음 (잠금 {TimeM.PauseLockCount}개)");
        }

        // ───────────────────────── 1. 시간 ─────────────────────────

        private IEnumerator Time_WeekPassesInRealTime()
        {
            var field = typeof(TimeManager).GetField("secondsPerWeek", AnyInstance);
            float original = (float)field.GetValue(TimeM);
            field.SetValue(TimeM, 0.5f);
            TimeM.SetGameSpeed(GameSpeed.Normal);
            int before = WeekIndex;
            yield return RealSeconds(1.2f);
            int passed = WeekIndex - before;
            TimeM.SetGameSpeed(GameSpeed.Pause);
            field.SetValue(TimeM, original);
            ClearDialogues();
            Expect(passed >= 1 && passed <= 3, $"1주 0.5초로 1.2초 동안 {passed}주 지남 (1~3주여야 함)");
        }

        private IEnumerator Time_SpeedSetsTimeScale()
        {
            foreach (var speed in new[] { GameSpeed.Normal, GameSpeed.Fast, GameSpeed.SuperFast, GameSpeed.Pause })
            {
                TimeM.SetGameSpeed(speed);
                Expect(Mathf.Approximately(Time.timeScale, (float)speed), $"{speed} 배속에서 timeScale {Time.timeScale}");
            }
            yield break;
        }

        private IEnumerator Time_PauseLockStopsTime()
        {
            var field = typeof(TimeManager).GetField("secondsPerWeek", AnyInstance);
            float original = (float)field.GetValue(TimeM);
            field.SetValue(TimeM, 0.1f);
            TimeM.SetGameSpeed(GameSpeed.Normal);
            var source = new object();
            TimeM.RequestEventPause(source);
            int before = WeekIndex;
            yield return RealSeconds(0.5f);
            Expect(WeekIndex == before, $"잠금 중에 {WeekIndex - before}주가 지남");
            Expect(Mathf.Approximately(Time.timeScale, 0f), $"잠금 중 timeScale {Time.timeScale}");
            TimeM.ReleaseEventPause(source);
            Expect(Mathf.Approximately(Time.timeScale, 1f), $"잠금 해제 후 timeScale {Time.timeScale}");
            TimeM.SetGameSpeed(GameSpeed.Pause);
            field.SetValue(TimeM, original);
            ClearDialogues();
        }

        private IEnumerator Time_MonthSkipFourWeeks()
        {
            TimeM.SkipSecondsPerWeek = 0.05f;
            int before = WeekIndex;
            int progress = 0;
            Action<int, int> onProgress = (d, t) => progress++;
            TimeM.OnSkipProgress += onProgress;
            Expect(TimeM.StartMonthSkip(), "스킵을 시작하지 못함");
            float deadline = Time.realtimeSinceStartup + 5f;
            while (TimeM.IsSkipping && Time.realtimeSinceStartup < deadline) { ClearDialogues(); yield return null; }
            TimeM.OnSkipProgress -= onProgress;
            if (TimeM.IsSkipping) TimeM.CancelSkip();
            Expect(WeekIndex - before == 4, $"스킵으로 {WeekIndex - before}주 지남 (4주여야 함)");
            Expect(progress == 4, $"진행 알림 {progress}번 (4번이어야 함)");
        }

        private IEnumerator Time_SkipStopsOnEventPause()
        {
            TimeM.SkipSecondsPerWeek = 0.05f;
            var source = new object();
            int count = 0, before = WeekIndex;
            Action<int, int, int> onDate = (y, m, w) => { if (++count == 2) TimeM.RequestEventPause(source); };
            TimeM.OnDateChanged += onDate;
            TimeM.StartMonthSkip();
            float deadline = Time.realtimeSinceStartup + 5f;
            while (TimeM.IsSkipping && Time.realtimeSinceStartup < deadline) yield return null;
            TimeM.OnDateChanged -= onDate;
            if (TimeM.IsSkipping) TimeM.CancelSkip();
            Expect(WeekIndex - before == 2, $"이벤트 뒤에도 진행: {WeekIndex - before}주 (2주에서 멈춰야 함)");
            Expect(!TimeM.CanSkip, "멈춰 있는데 스킵 가능");
            TimeM.ReleaseEventPause(source);
            Expect(TimeM.CanSkip, "잠금을 풀었는데 스킵 불가");
        }

        // ───────────────────────── 2. 건설 ─────────────────────────

        private IEnumerator Build_LockedBuildingRejected()
        {
            Expect(PopulationManager.Instance.CurrentPopulation < Data("hospital").requiredPopulation,
                $"인구 {PopulationManager.Instance.CurrentPopulation}명이 이미 병원 해금 기준 이상");
            EconomyManager.Instance.AddMoney(1_000_000);
            int money = EconomyManager.Instance.CurrentMoney;
            Expect(Place("hospital", 40, 30) == null, "잠긴 병원이 지어짐");
            Expect(EconomyManager.Instance.CurrentMoney == money, "잠긴 건물인데 돈이 빠짐");
            yield break;
        }

        private IEnumerator Build_RoadAccessRequired()
        {
            var eco = EconomyManager.Instance;
            EconomyManager.Instance.AddMoney(100_000);
            int money = eco.CurrentMoney;
            Expect(Place("house", 40, 30) == null, "도로에 닿지 않은 주택이 지어짐");
            Expect(eco.CurrentMoney == money, "못 지었는데 돈이 빠짐");
            Expect(Buildings.LastPlacementError != null && Buildings.LastPlacementError.Contains("도로"), $"설치 불가 이유 '{Buildings.LastPlacementError}'");

            var road = Place("road", 40, 30);
            if (!Expect(road != null, "도로를 아무 곳에나 깔지 못함")) yield break;
            var temp = new List<BuildingInstance> { road };
            try
            {
                Expect(Place("house", 41, 31) == null, "대각선으로만 닿은 주택이 지어짐");
                var house = Place("house", 41, 30);
                Expect(house != null, "도로 오른쪽에 맞닿은 주택을 짓지 못함");
                if (house != null) temp.Add(house);

                Expect(Place("power_pole", 45, 35) == null, "도로 없는 맨땅에 전신주가 세워짐");
                var pole = Place("power_pole", 40, 30);
                Expect(pole != null && Grid[40, 30] == road && Buildings.GetRoadPoleAt(new Vector2Int(40, 30)) == pole, "도로 위에 전신주를 세우지 못함 (도로가 그대로 남아야 함)");
                if (pole != null) temp.Add(pole);
                Expect(pole == null || pole.GetComponent<UtilityPoleInstance>() != null, "도로 위 전신주에 UtilityPoleInstance 없음");
                Expect(Place("power_pole", 40, 30) == null, "같은 도로 칸에 전신주 두 개");
                var pole2 = Place("power_pole", 40, 31); // 도로 위쪽 맨땅
                Expect(pole2 != null, "도로에 맞닿은 맨땅에 전신주를 세우지 못함");
                if (pole2 != null) temp.Add(pole2);
            }
            finally
            {
                foreach (var b in temp) Demolish(b);
            }
            yield return Frames(1);
            Expect(Grid[40, 30] == null && Buildings.GetRoadPoleAt(new Vector2Int(40, 30)) == null && Grid[41, 30] == null && Grid[40, 31] == null, "철거 후 칸이 비지 않음");

            // 기준 마을 도로를 미리 깖 (이후 검사들이 주택 y=0, 시설 y=2, 필수 시설 y=5에 지음)
            int laid = 0;
            foreach (var (id, x, y) in TownRoads) if (Place(id, x, y) != null) laid++;
            Expect(laid == TownRoads.Length, $"마을 도로 {laid}/{TownRoads.Length}칸");
        }

        private IEnumerator Build_HouseCostsMoney()
        {
            int money = EconomyManager.Instance.CurrentMoney;
            var house = Place("house", 0, 0);
            if (!Expect(house != null, "주택을 짓지 못함")) yield break;
            Expect(EconomyManager.Instance.CurrentMoney == money - Data("house").constructionCost,
                $"잔액 {money:N0} → {EconomyManager.Instance.CurrentMoney:N0} (건설비 {Data("house").constructionCost:N0})");
            Expect(GameLoopManager.Instance.PlacedBuildings.Contains(house), "게임 루프 목록에 없음");
            Expect(PopulationManager.Instance.MaxPopulationCapacity == Data("house").housingCapacity,
                $"수용 인구 {PopulationManager.Instance.MaxPopulationCapacity}");
        }

        private IEnumerator Build_OccupiedCellRejected()
        {
            int money = EconomyManager.Instance.CurrentMoney;
            int count = GameLoopManager.Instance.PlacedBuildings.Count;
            Expect(Place("house", 0, 0) == null, "이미 지은 자리에 또 지어짐");
            Expect(EconomyManager.Instance.CurrentMoney == money && GameLoopManager.Instance.PlacedBuildings.Count == count, "겹친 자리 건설에 돈·건물 수가 바뀜");
            Expect(Place("house", -1, 0) == null && Place("house", 60, 0) == null, "맵 밖에 지어짐");
            yield break;
        }

        private IEnumerator Build_NoMoneyRejected()
        {
            var eco = EconomyManager.Instance;
            int saved = eco.CurrentMoney;
            eco.TrySpendMoney(saved);
            Expect(Place("house", 1, 0) == null, "돈이 0원인데 지어짐");
            eco.AddMoney(saved);
            Expect(eco.CurrentMoney == saved, "돈 되돌리기 실패");
            yield break;
        }

        private IEnumerator Build_RotateQE()
        {
            Buildings.SelectBuildingToBuild(Data("village_hall"));
            float start = Buildings.CurrentRotationY;
            Buildings.RotatePreview(90f);  // Q
            Expect(Mathf.Approximately(Mathf.DeltaAngle(start, Buildings.CurrentRotationY), 90f), $"Q 회전 {Buildings.CurrentRotationY}");
            Buildings.RotatePreview(-90f); // E
            Buildings.RotatePreview(-90f);
            Expect(Mathf.Approximately(Mathf.Repeat(Buildings.CurrentRotationY, 360f), 270f), $"E 두 번 뒤 {Buildings.CurrentRotationY}");
            Buildings.CancelBuildingMode();

            var store = PlaceWithRoad("village_hall", 40, 20, 90f); // Tier 1 중형 (인구 0에서도 지을 수 있음)
            if (!Expect(store != null, "회전한 마을회관을 짓지 못함")) yield break;
            Expect(Mathf.Approximately(store.RotationY, 90f), $"설치 회전 {store.RotationY}");
            var expected = Buildings.GetPlacementRotation(store.Data, 90f);
            Expect(Quaternion.Angle(expected, store.transform.rotation) < 0.5f, "설치 모습이 미리보기 회전과 다름");
            Expect(Grid[41, 21] == store, "2x2 점유 칸이 비어 있음");
            Demolish(store);
            yield return Frames(1);
        }

        private IEnumerator Build_DemolishFreesCells()
        {
            var house = Grid[0, 0];
            if (!Expect(house != null, "철거할 주택이 없음")) yield break;
            Demolish(house);
            yield return Frames(1);
            Expect(Grid[0, 0] == null, "철거 후 칸이 비지 않음");
            Expect(PopulationManager.Instance.MaxPopulationCapacity == 0, $"철거 후 수용 인구 {PopulationManager.Instance.MaxPopulationCapacity}");
            Expect(Place("house", 0, 0) != null, "철거한 자리에 다시 짓지 못함");
        }

        /// <summary>
        /// 드래그 건설 (사용자 기획 2026-11-25): 실제 그리드 드래그 경로(BeginDrag → UpdateDrag → EndDrag)로
        /// 도로 8칸 한 줄 → 그 위로 주택 2줄 사각형(도로에 닿는 아래 줄 8채만 지어짐, 위 줄은 건너뜀), 돈은 지은 만큼만
        /// </summary>
        private IEnumerator Build_DragPlacement()
        {
            var grid = InfraTown.Grid.LightweightGridManager.Instance;
            if (!Expect(grid != null, "LightweightGridManager 없음")) yield break;
            EconomyManager.Instance.AddMoney(100_000);
            var house = Data("house");
            int capacityBefore = PopulationManager.Instance.MaxPopulationCapacity;
            const int x0 = 31, x1 = 38, roadY = 34;
            try
            {
                // 도로: 가로로 끌면서 세로로 조금 움직여도 한 줄
                Buildings.SelectBuildingToBuild(Data("road"));
                grid.BeginDrag(new Vector2Int(x0, roadY));
                grid.UpdateDrag(new Vector2Int(x1, roadY + 1));
                Expect(Buildings.IsDragPlacing && Buildings.DragCells.Count == 8, $"도로 드래그 미리보기 {Buildings.DragCells.Count}칸 (8칸이어야 함)");
                grid.EndDrag();
                yield return Frames(1);
                int roads = Enumerable.Range(x0, 8).Count(x => Buildings.IsRoadCell(x, roadY));
                Expect(roads == 8 && !Buildings.IsRoadCell(x0, roadY + 1), $"도로 {roads}칸 (y={roadY} 한 줄 8칸이어야 함)");
                Expect(Buildings.IsPlacingBuilding, "드래그 건설 뒤 건설 모드가 끝남");

                // 주택: 2줄 사각형 → 도로에 닿는 아래 줄만
                Buildings.SelectBuildingToBuild(house);
                grid.BeginDrag(new Vector2Int(x0, roadY + 1));
                grid.UpdateDrag(new Vector2Int(x1, roadY + 2));
                Expect(Buildings.DragCells.Count == 16 && Buildings.DragValidCount == 8,
                    $"주택 드래그 미리보기 {Buildings.DragCells.Count}칸 중 {Buildings.DragValidCount}칸 가능 (16칸 중 8칸이어야 함)");
                int money = EconomyManager.Instance.CurrentMoney;
                grid.EndDrag();
                yield return Frames(1);
                int lower = Enumerable.Range(x0, 8).Count(x => At(house, x, roadY + 1) != null);
                int upper = Enumerable.Range(x0, 8).Count(x => At(house, x, roadY + 2) != null);
                Expect(lower == 8 && upper == 0, $"주택 아래 줄 {lower}채, 위 줄 {upper}채 (8채, 0채여야 함)");
                Expect(EconomyManager.Instance.CurrentMoney == money - 8 * house.constructionCost, $"돈 {money:N0} → {EconomyManager.Instance.CurrentMoney:N0} (주택 8채 값만 빠져야 함)");
                Expect(PopulationManager.Instance.MaxPopulationCapacity == capacityBefore + 8 * house.housingCapacity, "드래그로 지은 주택이 수용 인구에 반영되지 않음");
            }
            finally
            {
                Buildings.CancelBuildingMode();
            }

            // 다음 검사(주택 30채 = 수용 300명)에 영향이 없도록 정리
            foreach (var b in GameLoopManager.Instance.PlacedBuildings.Where(b => b != null && b.OriginGridPos.x >= x0 && b.OriginGridPos.x <= x1 && b.OriginGridPos.y >= roadY && b.OriginGridPos.y <= roadY + 2).ToList())
                Demolish(b);
            yield return Frames(1);
            Expect(PopulationManager.Instance.MaxPopulationCapacity == capacityBefore, "정리 뒤 수용 인구가 돌아오지 않음");
        }

        /// <summary>
        /// 공사·철거 기간 (사용자 기획 2026-12-03, 기획서 3장): 실제 건물 데이터(주택 공사 2주·철거 1주, 병원 공사 8주)로
        /// 공사 중에는 수용 인구에 안 들어가고 주가 지나면 완공, 철거를 시작하면 바로 빠지고 칸은 끝날 때까지 차지,
        /// 공사 중 철거는 즉시 취소, 필수 대형 공사 중 배드엔딩 유예
        /// </summary>
        private IEnumerator Build_ConstructionDurations()
        {
            BuildingManager.SkipDurationsForAutomatedTests = false;
            EconomyManager.Instance.AddMoney(1_000_000);
            var created = new List<BuildingInstance>();
            try
            {
                var house = Data("house");
                int capacityBefore = PopulationManager.Instance.MaxPopulationCapacity;
                var h = PlaceWithRoad("house", 52, 30, 0f, created);
                if (!Expect(h != null, $"주택 설치 실패: {Buildings.LastPlacementError}")) yield break;
                created.Add(h);
                Expect(h.IsUnderConstruction && h.WeeksRemaining == house.constructionWeeks && house.constructionWeeks > 0,
                    $"주택이 공사 중으로 시작하지 않음 ({h.Phase}, 남은 {h.WeeksRemaining}주, 데이터 {house.constructionWeeks}주)");
                Expect(PopulationManager.Instance.MaxPopulationCapacity == capacityBefore, "공사 중인 주택이 수용 인구에 들어감");

                AdvanceWeeks(house.constructionWeeks);
                yield return Frames(1);
                Expect(h.IsOperational, $"{house.constructionWeeks}주 뒤에도 완공 안 됨 ({h.Phase}, 남은 {h.WeeksRemaining}주)");
                Expect(PopulationManager.Instance.MaxPopulationCapacity == capacityBefore + house.housingCapacity, "완공된 주택이 수용 인구에 안 들어감");

                Expect(h.TryDemolish() && h.IsDemolishing, $"철거가 시작되지 않음 ({h.Phase})");
                Expect(PopulationManager.Instance.MaxPopulationCapacity == capacityBefore, "철거를 시작했는데 수용 인구에서 안 빠짐");
                Expect(Buildings.GetBuildingAt(new Vector2Int(52, 30)) == h, "철거 중인데 칸이 비었음");
                AdvanceWeeks(house.demolitionWeeks);
                yield return Frames(1);
                Expect(Buildings.GetBuildingAt(new Vector2Int(52, 30)) == null, $"철거 {house.demolitionWeeks}주 뒤에도 칸이 남음");

                // 병원은 인구 300에 해금 — 다른 검사(인구)에 영향이 없도록 테스트 중에만 해금 인구 0인 복사본으로
                var hospitalData = UnityEngine.Object.Instantiate(Data("hospital"));
                hospitalData.requiredPopulation = 0;
                var road = Place("road", 48, 33);
                if (road != null) created.Add(road);
                int money = EconomyManager.Instance.CurrentMoney;
                Buildings.SelectBuildingToBuild(hospitalData);
                Buildings.TryPlaceArea(new Vector2Int(48, 34), new Vector2Int(48, 34));
                Buildings.CancelBuildingMode();
                var hospital = Buildings.GetBuildingAt(new Vector2Int(48, 34));
                if (!Expect(hospital != null && hospital.Data == hospitalData, $"병원 설치 실패: {Buildings.LastPlacementError}")) yield break;
                created.Add(hospital);
                Expect(hospital.IsUnderConstruction && hospital.WeeksRemaining == hospitalData.constructionWeeks, $"병원 공사 기간 {hospital.WeeksRemaining}주 (데이터 {hospitalData.constructionWeeks}주)");
                Expect(GameOutcomeManager.Instance.IsDefeatGraceActive, "필수 대형 공사 중인데 배드엔딩 유예가 없음");
                int afterBuild = EconomyManager.Instance.CurrentMoney;
                Expect(hospital.TryDemolish() && Buildings.GetBuildingAt(new Vector2Int(48, 34)) == null, "공사 중 철거가 즉시 취소되지 않음");
                yield return Frames(1);
                Expect(EconomyManager.Instance.CurrentMoney == afterBuild && afterBuild < money, "공사 취소에 환불이 있음");
                Expect(!GameOutcomeManager.Instance.IsDefeatGraceActive, "공사를 취소했는데 유예가 남음");
            }
            finally
            {
                BuildingManager.SkipDurationsForAutomatedTests = true;
                foreach (var b in created) if (b != null) Demolish(b);
            }
            yield return Frames(1);
        }

        /// <summary>
        /// 일괄 철거 (사용자 기획 2026-12-03): 자동으로 붙은 매니저·임시 UI의 실제 버튼과 그리드 드래그로
        /// 운영 중 주택 2채 + 공사 중 주택 1채를 한 번에 고르고 확인 → 운영 중은 철거 기간(칸 유지, 바로 기능 정지), 공사 중은 즉시 취소
        /// </summary>
        private IEnumerator Build_BulkDemolition()
        {
            var bulk = BulkDemolitionManager.Instance;
            if (!Expect(bulk != null, "BulkDemolitionManager가 자동으로 추가되지 않음")) yield break;
            var overlay = bulk.GetComponent<BulkDemolitionOverlay>();
            if (!Expect(overlay != null && overlay.ModeButton != null, "일괄 철거 임시 버튼이 없음")) yield break;
            var grid = InfraTown.Grid.LightweightGridManager.Instance;
            if (!Expect(grid != null, "LightweightGridManager 없음")) yield break;

            BuildingManager.SkipDurationsForAutomatedTests = false;
            EconomyManager.Instance.AddMoney(100_000);
            var created = new List<BuildingInstance>();
            try
            {
                var house = Data("house");
                int capacityBefore = PopulationManager.Instance.MaxPopulationCapacity;
                var houses = new List<BuildingInstance>();
                for (int x = 52; x <= 54; x++)
                {
                    var h = PlaceWithRoad("house", x, 30, 0f, created);
                    if (!Expect(h != null, $"주택 ({x},30) 설치 실패: {Buildings.LastPlacementError}")) yield break;
                    created.Add(h);
                    houses.Add(h);
                }
                houses[0].SetOperating();
                houses[1].SetOperating();
                InfraTown.Core.GameLoopManager.Instance.RecalculateAll(); // SetOperating은 재계산하지 않음 (테스트용)
                Expect(houses[2].IsUnderConstruction, "세 번째 주택이 공사 중이 아님");
                int capacityRunning = PopulationManager.Instance.MaxPopulationCapacity;

                overlay.ModeButton.onClick.Invoke();
                yield return Frames(1);
                if (!Expect(bulk.IsActive, $"철거 버튼을 눌러도 철거 모드가 아님 ({bulk.LastError})")) yield break;
                grid.BeginDrag(new Vector2Int(52, 30));
                grid.UpdateDrag(new Vector2Int(54, 30));
                grid.EndDrag();
                yield return Frames(1);
                Expect(bulk.SelectedCount == 3 && bulk.SelectedUnderConstructionCount == 1, $"드래그로 고른 수 {bulk.SelectedCount} (공사 중 {bulk.SelectedUnderConstructionCount}) — 3 (1)이어야 함");

                int money = EconomyManager.Instance.CurrentMoney;
                overlay.BarConfirmButton.onClick.Invoke();
                yield return Frames(1);
                Expect(overlay.IsConfirmOpen, "[철거하기]를 눌러도 확인 창이 안 뜸");
                overlay.ConfirmDemolishButton.onClick.Invoke();
                yield return Frames(1);
                Expect(!bulk.IsActive && !overlay.IsConfirmOpen, "철거한 뒤에도 철거 모드·확인 창이 남음");
                Expect(houses[0] != null && houses[0].IsDemolishing && houses[1] != null && houses[1].IsDemolishing, "운영 중 주택이 철거 중이 아님");
                Expect(houses[2] == null && Buildings.GetBuildingAt(new Vector2Int(54, 30)) == null, "공사 중 주택이 즉시 취소되지 않음");
                Expect(EconomyManager.Instance.CurrentMoney == money, "공사 취소에 환불이 있음");
                Expect(PopulationManager.Instance.MaxPopulationCapacity == capacityRunning - 2 * house.housingCapacity, "철거를 시작했는데 수용 인구에서 안 빠짐");
                Expect(Buildings.GetBuildingAt(new Vector2Int(52, 30)) == houses[0], "철거 중인데 칸이 비었음");

                AdvanceWeeks(house.demolitionWeeks);
                yield return Frames(1);
                Expect(houses[0] == null && houses[1] == null, $"철거 {house.demolitionWeeks}주 뒤에도 주택이 남음");
                Expect(PopulationManager.Instance.MaxPopulationCapacity == capacityBefore, "정리 뒤 수용 인구가 돌아오지 않음");
            }
            finally
            {
                bulk.Exit();
                BuildingManager.SkipDurationsForAutomatedTests = true;
                foreach (var b in created) if (b != null) Demolish(b);
            }
            yield return Frames(1);
        }

        /// <summary>
        /// 도로 모양 R키 (사용자 기획 2026-11-26): 모양이 여러 개인 도로를 고르고 R(CycleVariant)로 바꾸면 미리보기·설치가 그 모양,
        /// 마지막 다음은 처음. 실제 도로 데이터에는 아직 모양 모델이 없어 테스트 중에만 복사본에 모양 3개(다른 건물 프리팹)를 넣어 확인
        /// </summary>
        private IEnumerator Build_RoadVariantR()
        {
            var baseRoad = Data("road");
            var road = UnityEngine.Object.Instantiate(baseRoad);
            road.name = "Road (variant test)";
            var shapes = new[] { ("직선", baseRoad.buildingPrefab), ("곡선", Data("power_pole").buildingPrefab), ("십자", Data("house").buildingPrefab) };
            foreach (var (n, p) in shapes) road.variants.Add(new BuildingVariant { variantName = n, prefab = p });
            var cell = new Vector2Int(45, 37);
            try
            {
                Buildings.SelectBuildingToBuild(road);
                Expect(Buildings.CurrentVariantIndex == 0 && Buildings.CurrentVariantName == "직선", $"처음 모양 {Buildings.CurrentVariantName}");
                Expect(Buildings.CycleVariant() && Buildings.CurrentVariantName == "곡선", $"R 한 번 → {Buildings.CurrentVariantName} (곡선이어야 함)");
                Buildings.CycleVariant();
                Buildings.CycleVariant();
                Expect(Buildings.CurrentVariantIndex == 0, $"마지막 다음은 처음 ({Buildings.CurrentVariantIndex})");
                Buildings.CycleVariant(); // 곡선
                yield return Frames(1);
                Buildings.TryPlaceArea(cell, cell);
                yield return Frames(1);
                var placed = Buildings.GetBuildingAt(cell);
                Expect(placed != null && placed.VariantIndex == 1 && placed.gameObject.name.StartsWith(shapes[1].Item2.name),
                    $"설치된 도로 모양 {placed?.VariantIndex} / {placed?.gameObject.name} (곡선 = {shapes[1].Item2.name}이어야 함)");
                Expect(Buildings.IsRoadCell(cell.x, cell.y), "다른 모양이어도 도로로 인정되지 않음");
                if (placed != null) Demolish(placed);
                yield return Frames(1);
            }
            finally
            {
                Buildings.CancelBuildingMode();
                UnityEngine.Object.Destroy(road);
            }
        }

        // ───────────────────────── 3. 인구·만족도 ─────────────────────────

        private IEnumerator Pop_WeeklyInflow()
        {
            int placed = 1;
            for (int x = 1; x < 30; x++) if (Place("house", x, 0) != null) placed++;
            Expect(placed == 30, $"주택 {placed}채");
            Expect(PopulationManager.Instance.MaxPopulationCapacity == 300, $"수용 인구 {PopulationManager.Instance.MaxPopulationCapacity}");
            int before = PopulationManager.Instance.CurrentPopulation;
            AdvanceWeek();
            // 전봇대가 아직 없어 전기 꺼진 주택은 −25(2026-12-16 밸런스) → 만족도 45로 유입이 없을 수 있음: 50 이상이면 유입, 미만이면 유입 없음
            bool grew = PopulationManager.Instance.CurrentPopulation > before;
            Expect(Satisfaction >= 50f ? grew : !grew,
                $"만족도 {Satisfaction:F1}인데 유입 {(grew ? "있음" : "없음")} ({before} → {PopulationManager.Instance.CurrentPopulation})");
            yield break;
        }

        private IEnumerator Pop_UnlocksAllTiersAt300()
        {
            PopulationManager.Instance.AddPopulation(300);
            Expect(PopulationManager.Instance.CurrentPopulation == 300, $"인구 {PopulationManager.Instance.CurrentPopulation}");
            var locked = Buildings.AllBuildingData.Where(d => d != null && !Buildings.IsBuildingUnlocked(d)).Select(d => d.buildingID).ToList();
            Expect(locked.Count == 0, $"아직 잠긴 건물: {string.Join(", ", locked)}");
            yield break;
        }

        private float _middle;

        private IEnumerator Satisfaction_MiddleVillage84()
        {
            PlaceLayout(MiddleLayout);
            PlaceWithRoad("livestock_farm", 50, 30);
            EnsureSupply();
            yield return Frames(1);
            _middle = Satisfaction;
            Expect(Mathf.Abs(_middle - 84f) <= 1.5f, $"중간 단계 평균 만족도 {_middle:F1}% (84±1.5)");
        }

        private IEnumerator Satisfaction_EssentialsRaise()
        {
            PlaceLayout(EssentialLayout);
            PlaceWithRoad("landfill", 54, 34);
            EnsureSupply();
            yield return Frames(1);
            var service = ServiceAccessibilityManager.Instance;
            foreach (var type in new[] { ServiceType.Hospital, ServiceType.School, ServiceType.FireStation, ServiceType.Police })
                Expect(service.HasService(type), $"{type} 미설치");
            Expect(Satisfaction > _middle, $"필수 시설을 지어도 만족도가 오르지 않음 ({_middle:F1} → {Satisfaction:F1})");
            Expect(GameOutcomeManager.Instance.IsInfrastructureNormalized(), "인프라 정상화 판정이 아님");
        }

        // ───────────────────────── 4. 전력·가스·정산·계절 ─────────────────────────

        private IEnumerator Power_BuildingPlusSeasonal()
        {
            var power = PowerManager.Instance;
            int buildingSum = GameLoopManager.Instance.PlacedBuildings.Where(b => b != null).Sum(b => b.Data.requiredPower);
            Expect(power.BuildingPowerUsage == buildingSum, $"건물 소비 {power.BuildingPowerUsage} (합계 {buildingSum})");
            Expect(power.SeasonalPowerUsage == power.GetSeasonalDemand(TimeM.CurrentSeason), $"계절 소비 {power.SeasonalPowerUsage}");
            Expect(power.CurrentUsedPower == power.BuildingPowerUsage + power.SeasonalPowerUsage, $"필요 전력 {power.CurrentUsedPower}");
            Expect(power.MaxSeasonalDemand == Mathf.RoundToInt(power.MinSeasonalDemand * 2.5f) || Mathf.Abs(power.MaxSeasonalDemand - power.MinSeasonalDemand * 2.5f) <= 1f,
                $"최고 {power.MaxSeasonalDemand} / 최저 {power.MinSeasonalDemand}");
            int expMin = SeasonUtil.GetSeasonalDemand(300, power.DemandPer100Population, Season.Winter, Season.Summer, 2.5f); // 2026-12-16 인구 100명당 15kW → 45
            Expect(power.MinSeasonalDemand == expMin, $"인구 300명 최저 소비 {power.MinSeasonalDemand} ({expMin}이어야 함)");
            yield break;
        }

        private IEnumerator Power_PoleGridRadius()
        {
            var power = PowerManager.Instance;
            // 기준 마을은 전봇대가 모두 덮고 있어야 함 (사용자 결정 2026-11-24: 범위 밖 건물은 전기 꺼짐). 멀리 둔 불쾌 시설은 제외
            var unpowered = GameLoopManager.Instance.PlacedBuildings.Where(b => b != null && b.Data.category != BuildingType.Nimbys && !b.Data.IsRoad && !power.IsBuildingPowered(b)).Select(b => $"{b.Data.buildingID}@{b.OriginGridPos.x},{b.OriginGridPos.y}").ToList();
            Expect(unpowered.Count == 0, $"기준 마을에 전기 없는 건물 {unpowered.Count}개: {string.Join(", ", unpowered.Take(5))}");

            var house = PlaceWithRoad("house", 45, 25); // 전봇대 없는 곳
            if (!Expect(house != null, "외딴 주택을 짓지 못함")) yield break;
            yield return Frames(1);
            Expect(!power.IsBuildingPowered(house), "전봇대 범위 밖 주택에 전기가 들어감");
            float before = house.GetComponent<HousingInstance>().CurrentSatisfaction;

            var pole = PlaceWithRoad("power_pole", 49, 25); // 4칸 = 반경 4 안
            if (!Expect(pole != null, "전신주를 짓지 못함")) { Demolish(house); yield break; }
            yield return Frames(1);
            Expect(pole.GetComponent<UtilityPoleInstance>() != null, "UtilityPoleInstance 자동 부착 안 됨");
            Expect(power.IsBuildingPowered(house), "반경 4 안 주택에 전기 없음");
            float after = house.GetComponent<HousingInstance>().CurrentSatisfaction;
            Expect(after > before, $"전기가 들어왔는데 만족도가 오르지 않음 ({before:F1} → {after:F1})");

            Demolish(pole);
            yield return Frames(1);
            Expect(!power.IsBuildingPowered(house), "전신주 철거 후에도 외딴 주택에 전기 있음");
            Demolish(house);
            yield return Frames(1);
        }

        private IEnumerator Economy_MonthlySettlement()
        {
            var eco = EconomyManager.Instance;
            var power = PowerManager.Instance;
            var gas = GasManager.Instance;
            // 정산 바로 전 주까지 진행
            while (TimeM.CurrentWeek != TimeManager.WeeksPerMonth) AdvanceWeek();
            int before = eco.CurrentMoney;
            int maintenance = GameLoopManager.Instance.GetTotalMaintenanceCost();
            int requested = eco.GetRequestedSubsidy();
            int powerCost = power.MonthlyPurchaseCost, gasCost = gas.MonthlyPurchaseCost;
            AdvanceWeek();
            Expect(eco.LastMonthlyIncome == requested, $"지원금 {eco.LastMonthlyIncome:N0} (신청 {requested:N0})");
            Expect(eco.LastMaintenancePaid == maintenance, $"유지비 {eco.LastMaintenancePaid:N0} (합계 {maintenance:N0})");
            int expected = before + requested - maintenance - powerCost - gasCost;
            Expect(eco.CurrentMoney == expected, $"잔액 {before:N0} → {eco.CurrentMoney:N0} (예상 {expected:N0})");
            Expect(power.CurrentAvailablePower == power.TargetPurchasedPower, $"정산 후 전력 {power.CurrentAvailablePower}");
            Expect(gas.CurrentAvailableGas == gas.TargetPurchasedGas, $"정산 후 가스 {gas.CurrentAvailableGas}");
            yield break;
        }

        private IEnumerator Power_TargetAppliesNextMonth()
        {
            var power = PowerManager.Instance;
            int now = power.CurrentAvailablePower;
            // 구매 최대치는 인구 비례(2026-12-16): 200 + 인구 × 1.5kW → 인구 300명이면 650
            power.SetTargetPurchasedPower(99999);
            int cap = 200 + Mathf.FloorToInt(PopulationManager.Instance.CurrentPopulation * 1.5f) / 10 * 10;
            Expect(power.MaxPurchasablePower == cap && power.TargetPurchasedPower == cap, $"최대치 {power.MaxPurchasablePower} (예상 {cap}), 구매량 {power.TargetPurchasedPower}");
            power.SetTargetPurchasedPower(637);
            Expect(power.TargetPurchasedPower == 640, $"10 단위 맞춤 {power.TargetPurchasedPower}");
            Expect(power.CurrentAvailablePower == now, "이번 달 보유 전력이 바로 바뀜");
            AdvanceToNextMonth();
            Expect(power.CurrentAvailablePower == 640, $"다음 달 보유 전력 {power.CurrentAvailablePower}");
            power.SetTargetPurchasedPower(1000);
            yield break;
        }

        private IEnumerator Gas_TargetAppliesNextMonth()
        {
            var gas = GasManager.Instance;
            int now = gas.CurrentAvailableGas;
            gas.SetTargetPurchasedGas(333);
            Expect(gas.TargetPurchasedGas == 330, $"10 단위 맞춤 {gas.TargetPurchasedGas}");
            Expect(gas.CurrentAvailableGas == now, "이번 달 보유 가스가 바로 바뀜");
            AdvanceToNextMonth();
            Expect(gas.CurrentAvailableGas == 330, $"다음 달 보유 가스 {gas.CurrentAvailableGas}");
            gas.SetTargetPurchasedGas(500);
            yield break;
        }

        private IEnumerator Season_YearCyclePowerGas()
        {
            var power = PowerManager.Instance;
            var gas = GasManager.Instance;
            int changes = 0;
            Action<Season> onSeason = s => changes++;
            TimeM.OnSeasonChanged += onSeason;
            var seen = new Dictionary<Season, (int power, int gas)>();
            for (int i = 0; i < TimeManager.MonthsPerYear; i++)
            {
                AdvanceToNextMonth();
                if (PopulationManager.Instance.CurrentPopulation != 300)
                    PopulationManager.Instance.ApplySaveState(new PopulationSaveState { currentPopulation = 300 });
                Expect(TimeM.CurrentSeason == SeasonUtil.FromMonth(TimeM.CurrentMonth), $"{TimeM.CurrentMonth}월 계절 {TimeM.CurrentSeason}");
                seen[TimeM.CurrentSeason] = (power.SeasonalPowerUsage, gas.CurrentUsedGas);
            }
            TimeM.OnSeasonChanged -= onSeason;
            yield return Frames(1);

            Expect(changes == 4, $"1년 동안 계절 변경 {changes}번");
            if (!Expect(seen.Count == 4, $"계절 {seen.Count}개만 지남")) yield break;
            float pp = PowerManager.Instance.DemandPer100Population; int pPop = PopulationManager.Instance.CurrentPopulation;
            int pMax = SeasonUtil.GetSeasonalDemand(pPop, pp, Season.Summer, Season.Summer, 2.5f), pMin = SeasonUtil.GetSeasonalDemand(pPop, pp, Season.Winter, Season.Summer, 2.5f), pMid = SeasonUtil.GetSeasonalDemand(pPop, pp, Season.Spring, Season.Summer, 2.5f);
            Expect(seen[Season.Summer].power == pMax && seen[Season.Winter].power == pMin && seen[Season.Spring].power == pMid && seen[Season.Autumn].power == pMid,
                $"전력 여름 {seen[Season.Summer].power}, 겨울 {seen[Season.Winter].power}, 봄 {seen[Season.Spring].power}, 가을 {seen[Season.Autumn].power} ({pMax}/{pMin}/{pMid}/{pMid})");
            Expect(seen[Season.Winter].gas == 75 && seen[Season.Summer].gas == 30 && seen[Season.Spring].gas == 52 && seen[Season.Autumn].gas == 52,
                $"가스 겨울 {seen[Season.Winter].gas}, 여름 {seen[Season.Summer].gas}, 봄 {seen[Season.Spring].gas}, 가을 {seen[Season.Autumn].gas} (75/30/52/52)");
        }

        private IEnumerator Power_BlackoutPenalty()
        {
            var power = PowerManager.Instance;
            float before = Satisfaction;
            power.SetTargetPurchasedPower(0);
            power.ProcessMonthlyPowerPurchase();
            yield return Frames(1);
            Expect(power.CurrentAvailablePower == 0, $"전력 {power.CurrentAvailablePower}");
            Expect(Mathf.Approximately(power.GetPowerBlackoutSatisfactionPenalty(), 30f), $"전면 정전 감점 {power.GetPowerBlackoutSatisfactionPenalty():F1}");
            Expect(Satisfaction < before - 20f, $"정전인데 만족도 {before:F1} → {Satisfaction:F1}");
            power.SetTargetPurchasedPower(1000);
            power.ProcessMonthlyPowerPurchase();
            yield return Frames(1);
            Expect(Mathf.Abs(Satisfaction - before) < 0.01f, $"전력 회복 후 만족도 {Satisfaction:F1} (원래 {before:F1})");
        }

        private IEnumerator Gas_ShortagePenalty()
        {
            var gas = GasManager.Instance;
            float before = Satisfaction;
            int need = gas.CurrentUsedGas;
            gas.SetTargetPurchasedGas((need / 2) / 10 * 10);
            gas.ProcessMonthlyGasPurchase();
            yield return Frames(1);
            float basePenalty = gas.CurrentShortageBasePenalty; // 가스 부족 기본 감점(인구 조건 포함, 임시값이라 실제 값을 읽음)
            float expectedPenalty = basePenalty + (80f - basePenalty) * (1f - (float)gas.CurrentAvailableGas / need);
            Expect(Mathf.Abs(gas.GetGasShortageSatisfactionPenalty() - expectedPenalty) < 0.01f,
                $"가스 부족 감점 {gas.GetGasShortageSatisfactionPenalty():F2} (예상 {expectedPenalty:F2}, {gas.CurrentAvailableGas}/{need})");
            Expect(Satisfaction < before, $"가스 부족인데 만족도 {before:F1} → {Satisfaction:F1}");
            gas.SetTargetPurchasedGas(500);
            gas.ProcessMonthlyGasPurchase();
            yield return Frames(1);
            Expect(Mathf.Abs(Satisfaction - before) < 0.01f, $"가스 회복 후 만족도 {Satisfaction:F1} (원래 {before:F1})");
        }

        // ───────────────────────── 4-1. 정산 예보·부분 구매·전봇대 정전 순서 (사용자 기획 2026-11-24) ─────────────────────────

        private IEnumerator Settlement_WarningTwoWeeksBefore()
        {
            var eco = EconomyManager.Instance;
            var power = PowerManager.Instance;
            var gas = GasManager.Instance;
            var forecast = SettlementForecaster.Instance;
            if (!Expect(forecast != null, "SettlementForecaster 없음 (GameLoopManager가 추가해야 함)")) yield break;
            int subsidy = eco.GetRequestedSubsidy(), powerTarget = power.TargetPurchasedPower, gasTarget = gas.TargetPurchasedGas;
            int warnings = 0;
            Action<bool> onWarning = on => { if (on) warnings++; };
            forecast.OnWarningChanged += onWarning;
            try
            {
                AdvanceToNextMonth(); // 1주차
                // 흑자 기준: 지원금 최대, 전력·가스 구매 0 → 나갈 돈 = 유지비
                eco.SetGovernmentSubsidyAmount(eco.GetMaxEligibleSubsidy());
                power.SetTargetPurchasedPower(0);
                gas.SetTargetPurchasedGas(0);
                if (!Expect(!forecast.IsDeficit, $"유지비 {forecast.ExpectedMaintenance:N0}원이 지원금 {forecast.ExpectedSubsidy:N0}원보다 많아 검사 불가")) yield break;
                // 다음 달로 넘어가는 동안(이전 달 3·4주차) 앞 검사들이 남긴 적자 설정으로 켜진 경고는 세지 않는다
                warnings = 0;

                // 플레이어가 구매량을 최대치로 잡아 적자 — 구매 최대치가 인구 비례(2026-12-16)라 지원금도 유지비만큼으로 낮춤
                eco.SetGovernmentSubsidyAmount(forecast.ExpectedMaintenance);
                power.SetTargetPurchasedPower(power.MaxPurchasablePower);
                gas.SetTargetPurchasedGas(gas.MaxPurchasableGas);
                Expect(forecast.IsDeficit, $"적자가 아님 (지원금 {forecast.ExpectedSubsidy:N0}, 나갈 돈 {forecast.ExpectedOutgoing:N0})");
                Expect(!forecast.IsWarning, $"{TimeM.CurrentWeek}주차(정산 {forecast.WeeksUntilSettlement}주 전)에 벌써 경고");
                AdvanceWeek(); // 2주차
                Expect(!forecast.IsWarning, $"{TimeM.CurrentWeek}주차(정산 {forecast.WeeksUntilSettlement}주 전)에 벌써 경고");
                AdvanceWeek(); // 3주차 = 정산 2주 전
                Expect(forecast.IsWarning && warnings == 1, $"{TimeM.CurrentWeek}주차(정산 {forecast.WeeksUntilSettlement}주 전) 경고 {forecast.IsWarning}, 알림 {warnings}번");
                power.SetTargetPurchasedPower(0); // 플레이어가 슬라이더로 고침
                gas.SetTargetPurchasedGas(0);
                Expect(!forecast.IsWarning, $"구매량을 줄였는데 경고 유지 (지원금 {forecast.ExpectedSubsidy:N0}, 나갈 돈 {forecast.ExpectedOutgoing:N0})");
            }
            finally
            {
                forecast.OnWarningChanged -= onWarning;
                eco.SetGovernmentSubsidyAmount(subsidy);
                power.SetTargetPurchasedPower(powerTarget);
                gas.SetTargetPurchasedGas(gasTarget);
            }
        }

        private IEnumerator Settlement_PartialPurchasePowerFirst()
        {
            var eco = EconomyManager.Instance;
            var power = PowerManager.Instance;
            var gas = GasManager.Instance;
            var forecast = SettlementForecaster.Instance;
            int money = eco.CurrentMoney, subsidy = eco.GetRequestedSubsidy();
            int powerTarget = power.TargetPurchasedPower, gasTarget = gas.TargetPurchasedGas;

            while (TimeM.CurrentWeek != TimeManager.WeeksPerMonth) AdvanceWeek();
            // 구매 최대치는 인구 비례(2026-12-16) — 인구 300명이면 전력 650·가스 350이라 그 안의 값으로
            power.SetTargetPurchasedPower(600); // 6,000원
            gas.SetTargetPurchasedGas(300);      // 3,000원
            Expect(power.TargetPurchasedPower == 600 && gas.TargetPurchasedGas == 300, $"구매량 {power.TargetPurchasedPower}/{gas.TargetPurchasedGas} (최대치 {power.MaxPurchasablePower}/{gas.MaxPurchasableGas})");
            int maintenance = GameLoopManager.Instance.GetTotalMaintenanceCost();
            // 지원금 0, 잔액 = 유지비 + 전력 6,000 + 가스 2,000 → 전력은 다 사고 가스는 200만
            eco.ApplySaveState(new EconomySaveState { money = maintenance + 8000, requestedSubsidy = 0 });
            Expect(forecast == null || (forecast.ExpectedPurchasedPower == 600 && forecast.ExpectedPurchasedGas == 200),
                $"예보 전력 {forecast?.ExpectedPurchasedPower}, 가스 {forecast?.ExpectedPurchasedGas} (600/200)");
            AdvanceWeek(); // 정산
            Expect(power.CurrentAvailablePower == 600, $"전력 {power.CurrentAvailablePower} (600 — 전력 먼저)");
            Expect(gas.CurrentAvailableGas == 200 && gas.LastPurchaseShortfall == 100, $"가스 {gas.CurrentAvailableGas}, 못 산 양 {gas.LastPurchaseShortfall} (200/100)");
            Expect(eco.CurrentMoney == 0, $"잔액 {eco.CurrentMoney:N0}");

            // 전력도 다 못 사는 경우: 잔액 = 유지비 + 4,005 → 전력 400, 가스 0
            while (TimeM.CurrentWeek != TimeManager.WeeksPerMonth) AdvanceWeek();
            maintenance = GameLoopManager.Instance.GetTotalMaintenanceCost();
            eco.ApplySaveState(new EconomySaveState { money = maintenance + 4005, requestedSubsidy = 0 });
            AdvanceWeek();
            Expect(power.CurrentAvailablePower == 400 && power.LastPurchaseShortfall == 200, $"전력 {power.CurrentAvailablePower}, 못 산 양 {power.LastPurchaseShortfall} (400/200)");
            Expect(gas.CurrentAvailableGas == 0, $"가스 {gas.CurrentAvailableGas} (0)");
            Expect(eco.CurrentMoney == 5, $"잔액 {eco.CurrentMoney:N0} (5)");

            // 원래대로
            eco.ApplySaveState(new EconomySaveState { money = money, requestedSubsidy = subsidy });
            power.SetTargetPurchasedPower(Math.Max(powerTarget, 600));
            gas.SetTargetPurchasedGas(Math.Max(gasTarget, 300));
            power.ProcessMonthlyPowerPurchase();
            gas.ProcessMonthlyGasPurchase();
            eco.ApplySaveState(new EconomySaveState { money = money, requestedSubsidy = subsidy });
            yield return Frames(1);
        }

        private IEnumerator Power_PolesOffOuterFirst()
        {
            var power = PowerManager.Instance;
            float perPoleBefore = power.ShortagePercentPerPole;
            var field = typeof(PowerManager).GetField("currentAvailablePower", AnyInstance);
            int availableBefore = power.CurrentAvailablePower;
            var xs = new[] { 40, 44, 48, 52, 56 };
            // 도로를 깔고 그 위에 전신주 (사용자 기획 2026-11-24: 전신주는 도로 위에도 설치)
            var roads = Enumerable.Range(40, 17).Select(x => Grid[x, 20] == null ? Place("road", x, 20) : null).Where(r => r != null).ToList();
            var poles = xs.Select(x => Place("power_pole", x, 20)).ToList();
            try
            {
                if (!Expect(poles.All(p => p != null), "전신주 5개를 짓지 못함")) yield break;
                yield return Frames(1);
                int used = power.CurrentUsedPower;
                if (!Expect(used >= 50, $"필요 전력 {used}kW가 너무 적음")) yield break;
                var all = GameLoopManager.Instance.PlacedBuildings.Where(b => b != null).Select(b => b.GetComponent<UtilityPoleInstance>()).Where(p => p != null).ToList();

                // 지금 꺼진 전봇대가 정전 순서의 앞쪽 N개이고, 전봇대 중심(평균 위치)에서 꺼진 것이 켜진 것보다 모두 멀거나 같은지
                string CheckOuterFirst(int expected)
                {
                    var order = power.GetBlackoutOrder();
                    var off = all.Where(p => !p.IsPowered).ToList();
                    if (power.BlackoutPoleCount != expected || off.Count != expected) return $"부족 {power.ShortagePercent:F2}%: 꺼진 전봇대 {off.Count}개 (계산 {power.BlackoutPoleCount}, 예상 {expected})";
                    if (!order.Take(expected).All(p => !p.IsPowered)) return "정전 순서 앞쪽이 아닌 전봇대가 꺼짐";
                    float cx = (float)all.Average(p => p.GridPos.x), cy = (float)all.Average(p => p.GridPos.y);
                    float D(UtilityPoleInstance p) => (p.GridPos.x - cx) * (p.GridPos.x - cx) + (p.GridPos.y - cy) * (p.GridPos.y - cy);
                    var on = all.Where(p => p.IsPowered).ToList();
                    if (on.Count > 0 && off.Count > 0 && off.Min(D) + 0.01f < on.Max(D)) return $"켜진 전봇대보다 중앙에 가까운 전봇대가 꺼짐 (꺼진 최소 {off.Min(D):F1}, 켜진 최대 {on.Max(D):F1})";
                    return null;
                }

                // 부족 5~7% → 처음 1개 + 5%에서 1개 = 2개
                field.SetValue(power, used - used * 7 / 100);
                power.ShortagePercentPerPole = 5f; // 다시 판정
                var msg = CheckOuterFirst(2);
                Expect(msg == null, msg);
                var firstOff = all.Where(p => !p.IsPowered).ToList();

                power.ShortagePercentPerPole = 5f; // 같은 상태로 다시 판정해도 같은 결과
                Expect(all.Where(p => !p.IsPowered).SequenceEqual(firstOff), "다시 판정했더니 다른 전봇대가 꺼짐");

                // 부족 15~17% → 1 + 3 = 4개
                field.SetValue(power, used - used * 17 / 100);
                power.ShortagePercentPerPole = 5f;
                msg = CheckOuterFirst(4);
                Expect(msg == null, msg);

                // 1개당 2%, 부족 5~7% → 1 + 2~3 = 3~4개
                field.SetValue(power, used - used * 7 / 100);
                power.ShortagePercentPerPole = 2f;
                int expected2 = 1 + Mathf.FloorToInt(power.ShortagePercent / 2f + 0.0001f);
                Expect(expected2 >= 3 && expected2 <= 4, $"부족 {power.ShortagePercent:F2}%");
                msg = CheckOuterFirst(expected2);
                Expect(msg == null, msg);
            }
            finally
            {
                field.SetValue(power, availableBefore);
                power.ShortagePercentPerPole = perPoleBefore;
                foreach (var p in poles) Demolish(p);
                foreach (var r in roads) Demolish(r);
            }
            yield return Frames(1);
            Expect(xs.All(x => Buildings.GetRoadPoleAt(new Vector2Int(x, 20)) == null), "전신주 철거 후에도 도로 위 전신주 칸이 차 있음");
            Expect(power.BlackoutPoleCount == 0 || power.IsPowerShortage, "전력을 되돌렸는데 전봇대가 꺼져 있음");
        }

        // ───────────────────────── 5. 무작위 배치 (seed) ─────────────────────────

        private IEnumerator Build_RandomPlacementSeed()
        {
            var rng = new System.Random(_seed);
            string[] ids = { "house", "road", "village_hall", "convenience_store", "bus_stop", "senior_center", "hospital", "school" };
            var placed = new List<BuildingInstance>();
            var autoRoads = new List<BuildingInstance>(); // 무작위 건물에 붙여 깐 도로 (끝나면 같이 철거)
            EconomyManager.Instance.AddMoney(5_000_000);
            int attempts = 0;
            while (placed.Count < 25 && attempts++ < 400)
            {
                string id = ids[rng.Next(ids.Length)];
                int x = rng.Next(30, 56), y = rng.Next(12, 28);
                float rot = rng.Next(4) * 90f;
                var b = PlaceWithRoad(id, x, y, rot, autoRoads);
                if (b == null) continue;
                placed.Add(b);
                int size = SizeOf(b.Data);
                if (!Expect(Mathf.Approximately(Mathf.Repeat(b.RotationY, 360f), rot), $"{id}@{x},{y} 회전 {b.RotationY} (요청 {rot})")) break;
                if (!Expect(Quaternion.Angle(Buildings.GetPlacementRotation(b.Data, rot), b.transform.rotation) < 0.5f, $"{id}@{x},{y} 모습 회전 불일치")) break;
                int occupied = 0;
                for (int i = 0; i < size; i++) for (int j = 0; j < size; j++) if (Grid[x + i, y + j] == b) occupied++;
                if (!Expect(occupied == size * size, $"{id}@{x},{y} 점유 칸 {occupied}/{size * size}")) break;
            }
            Expect(placed.Count >= 10, $"무작위 배치 {placed.Count}개만 성공 (시도 {attempts})");
            yield return Frames(1);

            var cells = new List<Vector2Int>();
            foreach (var b in placed)
            {
                int size = SizeOf(b.Data);
                for (int i = 0; i < size; i++) for (int j = 0; j < size; j++) cells.Add(b.OriginGridPos + new Vector2Int(i, j));
            }
            foreach (var b in placed) Demolish(b);
            foreach (var r in autoRoads) if (r != null) Demolish(r);
            yield return Frames(1);
            int left = cells.Count(c => Grid[c.x, c.y] != null);
            Expect(left == 0, $"철거 후 남은 점유 칸 {left}개");
        }

        // ───────────────────────── 6. 세이브 / 이어하기 ─────────────────────────

        private class Snapshot
        {
            public int year, month, week, totalWeeks, money, population, powerTarget, powerAvailable, gasTarget, gasAvailable, gasUsed, buildings, weeksElapsed;
            public float satisfaction;
            public string layout;

            public static Snapshot Take() => new Snapshot
            {
                year = TimeM.CurrentYear, month = TimeM.CurrentMonth, week = TimeM.CurrentWeek, totalWeeks = TimeM.TotalWeeksPassed,
                money = EconomyManager.Instance.CurrentMoney,
                population = PopulationManager.Instance.CurrentPopulation,
                powerTarget = PowerManager.Instance.TargetPurchasedPower, powerAvailable = PowerManager.Instance.CurrentAvailablePower,
                gasTarget = GasManager.Instance.TargetPurchasedGas, gasAvailable = GasManager.Instance.CurrentAvailableGas, gasUsed = GasManager.Instance.CurrentUsedGas,
                buildings = GameLoopManager.Instance.PlacedBuildings.Count(b => b != null),
                weeksElapsed = GameOutcomeManager.Instance.WeeksElapsed,
                satisfaction = SatisfactionManager.Instance.CurrentAverageSatisfaction,
                layout = string.Join(";", GameLoopManager.Instance.PlacedBuildings.Where(b => b != null)
                    .Select(b => $"{b.Data.buildingID}@{b.OriginGridPos.x},{b.OriginGridPos.y}/{Mathf.Repeat(b.RotationY, 360f)}").OrderBy(s => s)),
            };

            public string Diff(Snapshot o)
            {
                var d = new List<string>();
                if ((year, month, week, totalWeeks) != (o.year, o.month, o.week, o.totalWeeks)) d.Add($"날짜 {year}/{month}/{week}({totalWeeks}) → {o.year}/{o.month}/{o.week}({o.totalWeeks})");
                if (money != o.money) d.Add($"돈 {money} → {o.money}");
                if (population != o.population) d.Add($"인구 {population} → {o.population}");
                if ((powerTarget, powerAvailable) != (o.powerTarget, o.powerAvailable)) d.Add($"전력 {powerAvailable}({powerTarget}) → {o.powerAvailable}({o.powerTarget})");
                if ((gasTarget, gasAvailable, gasUsed) != (o.gasTarget, o.gasAvailable, o.gasUsed)) d.Add($"가스 {gasUsed}/{gasAvailable}({gasTarget}) → {o.gasUsed}/{o.gasAvailable}({o.gasTarget})");
                if (buildings != o.buildings || layout != o.layout) d.Add($"건물 {buildings} → {o.buildings}개 (배치 다름: {layout != o.layout})");
                if (weeksElapsed != o.weeksElapsed) d.Add($"엔딩 판정 {weeksElapsed} → {o.weeksElapsed}주");
                if (Mathf.Abs(satisfaction - o.satisfaction) > 0.01f) d.Add($"만족도 {satisfaction:F2} → {o.satisfaction:F2}");
                return string.Join(", ", d);
            }
        }

        private Snapshot _beforeSave;

        /// <summary>불러올 슬롯 (seed마다 2~4번 중 하나)</summary>
        private int LoadSlot => 2 + _seed % 3;

        private static void DeleteAllSlots()
        {
            for (int s = 1; s <= SaveSystem.SlotCount; s++) if (SaveSystem.HasSave(s)) SaveSystem.DeleteSave(s);
            if (SaveSystem.HasAutoSave()) SaveSystem.DeleteSave(SaveSystem.AutoSaveSlot);
        }

        private IEnumerator Save_FiveSlotsWrite()
        {
            SaveSystem.FolderOverrideForTests = Path.Combine(Application.temporaryCachePath, $"BuildTestSaves_{_seed}");
            DeleteAllSlots();
            Expect(!SaveSystem.HasAnySave() && SaveSystem.GetLatestSlot() == 0, "지운 뒤에도 저장이 남아 있음");
            PlaceWithRoad("convenience_store", 40, 20, 270f); // 회전한 건물도 저장
            EconomyManager.Instance.SetGovernmentSubsidyAmount(8100); // 인구 300명 최대 8,600 안 (2026-12-16 지원금 5,000 + 인구×12)
            yield return Frames(1);

            // 불러올 슬롯에 지금 상태를, 1번·5번 슬롯에는 돈이 다른 상태를 저장 (슬롯끼리 섞이지 않는지)
            var eco = EconomyManager.Instance;
            _beforeSave = Snapshot.Take();
            Expect(SaveSystem.SaveGame(LoadSlot), $"{LoadSlot}번 슬롯 저장 실패: {SaveSystem.LastError}");
            Expect(SaveSystem.CurrentSlot == LoadSlot, $"저장한 뒤 현재 슬롯 {SaveSystem.CurrentSlot} ({LoadSlot}이어야 함)");
            eco.AddMoney(1111);
            Expect(SaveSystem.SaveGame(1), $"1번 슬롯 저장 실패: {SaveSystem.LastError}");
            eco.AddMoney(1111);
            Expect(SaveSystem.SaveGame(5), $"5번 슬롯 저장 실패: {SaveSystem.LastError}");
            eco.TrySpendMoney(2222);
            Expect(!SaveSystem.SaveGame(6), "없는 6번 슬롯에 저장됨");

            var slots = SaveSystem.GetAllSlots();
            if (!Expect(slots.Length == 5, $"슬롯 {slots.Length}칸")) yield break;
            string filled = string.Join(",", slots.Where(s => !s.isEmpty).Select(s => s.slot));
            Expect(filled == string.Join(",", new[] { 1, LoadSlot, 5 }.OrderBy(x => x)), $"저장된 슬롯 {filled}");
            var chosen = slots[LoadSlot - 1].summary;
            Expect(chosen != null && chosen.slot == LoadSlot && chosen.money == _beforeSave.money && chosen.population == _beforeSave.population && chosen.buildingCount == _beforeSave.buildings,
                chosen == null ? $"{LoadSlot}번 요약 없음" : $"{LoadSlot}번 요약 돈 {chosen.money} 인구 {chosen.population} 건물 {chosen.buildingCount}");
            Expect(slots[0].summary != null && slots[0].summary.money == _beforeSave.money + 1111, $"1번 슬롯 돈 {slots[0].summary?.money}");
            Expect(slots[4].summary != null && slots[4].summary.money == _beforeSave.money + 2222, $"5번 슬롯 돈 {slots[4].summary?.money}");
            Expect(slots[4].isCurrent && SaveSystem.CurrentSlot == 5, $"마지막 저장 뒤 현재 슬롯 {SaveSystem.CurrentSlot}");
        }

        private IEnumerator Save_ContinueChosenSlot()
        {
            if (!Expect(_beforeSave != null, "저장 단계가 먼저 실패함")) yield break;
            var oldLoop = GameLoopManager.Instance;
            if (!Expect(SaveSystem.ContinueGame(LoadSlot), $"{LoadSlot}번 슬롯 불러오기 실패: {SaveSystem.LastError}")) yield break;
            float deadline = Time.realtimeSinceStartup + 30f;
            while ((SaveSystem.HasPendingLoad || GameLoopManager.Instance == null || GameLoopManager.Instance == oldLoop) && Time.realtimeSinceStartup < deadline)
                yield return null;
            yield return Frames(5);
            ClearDialogues();
            if (!Expect(!SaveSystem.HasPendingLoad && GameLoopManager.Instance != oldLoop, "새 씬에서 저장 데이터가 적용되지 않음")) yield break;
            var after = Snapshot.Take();
            string diff = _beforeSave.Diff(after);
            Expect(diff.Length == 0, $"{LoadSlot}번 슬롯을 불러온 뒤 달라짐: {diff}");
            Expect(SaveSystem.CurrentSlot == LoadSlot, $"불러온 뒤 현재 슬롯 {SaveSystem.CurrentSlot} ({LoadSlot}이어야 함)");
            Expect(EconomyManager.Instance.GetRequestedSubsidy() == 8100, $"신청 지원금 {EconomyManager.Instance.GetRequestedSubsidy()}");
            var triggers = FindObjectOfType<DialogueTriggers>();
            Expect(triggers != null && triggers.StoryStarted, "이어하기 후 이야기 상태가 처음으로 돌아감");
        }

        private IEnumerator Save_PlayContinuesAfterLoad()
        {
            TimeM.SetGameSpeed(GameSpeed.Pause);
            int week = WeekIndex, elapsed = GameOutcomeManager.Instance.WeeksElapsed;
            AdvanceWeeks(2);
            Expect(WeekIndex - week == 2 && GameOutcomeManager.Instance.WeeksElapsed - elapsed == 2,
                $"이어서 날짜 +{WeekIndex - week}, 판정 +{GameOutcomeManager.Instance.WeeksElapsed - elapsed}");
            Expect(Grid[40, 20] != null && Mathf.Approximately(Mathf.Repeat(Grid[40, 20].RotationY, 360f), 270f), "회전한 편의점이 복원되지 않음");
            Expect(Place("house", 40, 20) == null, "복원된 건물 자리에 겹쳐 지어짐");
            var house = PlaceWithRoad("house", 58, 38);
            Expect(house != null, "이어서 건물을 짓지 못함");
            Demolish(house);
            yield return Frames(1);
            Expect(SaveSystem.SaveGame(), "슬롯을 생략한 저장 실패");
            Expect(SaveSystem.GetLatestSlot() == LoadSlot, $"슬롯 생략 저장이 {SaveSystem.GetLatestSlot()}번에 됨 (불러온 {LoadSlot}번이어야 함)");
            DeleteAllSlots();
        }

        /// <summary>
        /// 자동 저장 (사용자 기획 2026-11-25): 1주가 지나면 그 프레임 끝에 자동 저장 전용 슬롯에만 이번 주 상태가 저장되고(1~5번은 그대로),
        /// 저장하기 화면에는 자동 저장 칸이 없으며 직접 저장도 안 됨. 새로 시작해도 같은 자동 저장 슬롯에
        /// </summary>
        private IEnumerator Save_AutoSaveWeekly()
        {
            if (!Expect(AutoSaveManager.Instance != null, "AutoSaveManager가 자동으로 추가되지 않음")) yield break;
            DeleteAllSlots();
            Expect(SaveSystem.SaveGame(3), "3번 직접 저장 실패");
            int week3 = SaveSystem.LoadData(3).time.totalWeeksPassed;
            AdvanceWeek();
            yield return Frames(1); // LateUpdate
            var data = SaveSystem.LoadData(SaveSystem.AutoSaveSlot);
            Expect(data != null && data.time.totalWeeksPassed == TimeM.TotalWeeksPassed && data.economy.money == EconomyManager.Instance.CurrentMoney,
                $"1주가 지났는데 자동 저장 슬롯에 이번 주가 저장되지 않음 (저장 {data?.time.totalWeeksPassed}주 / 지금 {TimeM.TotalWeeksPassed}주)");
            Expect(SaveSystem.LoadData(3).time.totalWeeksPassed == week3 && !SaveSystem.HasSave(1) && SaveSystem.CurrentSlot == 3, "자동 저장이 1~5번 슬롯을 건드림");
            Expect(SaveSystem.GetLatestSlot() == SaveSystem.AutoSaveSlot, "이어하기(가장 최근 저장)가 자동 저장이 아님");
            Expect(SaveSystem.GetAllSlots().Length == SaveSystem.SlotCount && SaveSystem.GetAllSlots().All(s => !s.isAutoSave), "저장하기 화면에 자동 저장 칸이 보임");
            Expect(SaveSystem.GetLoadSlots()[0].isAutoSave && !SaveSystem.GetLoadSlots()[0].isEmpty, "불러오기 화면 맨 앞에 자동 저장 칸이 없음");
            Expect(!SaveSystem.SaveGame(SaveSystem.AutoSaveSlot), "자동 저장 슬롯에 직접 저장됨");

            string playerName = PlayerProfile.PlayerName;
            SaveSystem.ResetForNewGame(); // 새로 시작: 이름·현재 슬롯 초기화, 저장 파일은 그대로
            Expect(!PlayerProfile.HasName && SaveSystem.HasSave(3) && SaveSystem.HasAutoSave(), "새로 시작이 이름을 지우지 않거나 저장 파일을 지움");
            AdvanceWeek();
            yield return Frames(1);
            Expect(SaveSystem.LoadData(SaveSystem.AutoSaveSlot)?.time.totalWeeksPassed == TimeM.TotalWeeksPassed && !SaveSystem.HasSave(1),
                "새로 시작한 뒤 자동 저장이 자동 저장 슬롯에 덮어써지지 않음");
            PlayerProfile.TrySetPlayerName(playerName, out _);
            DeleteAllSlots();
        }

        // ───────────────────────── 7. 엔딩 ─────────────────────────

        private IEnumerator Outcome_DefeatAfter12BadWeeks()
        {
            var outcome = GameOutcomeManager.Instance;
            GameResult ended = GameResult.None;
            int lastBad = 0;
            Action<GameResult> onEnd = r => ended = r;
            Action<int, int> onBad = (w, limit) => lastBad = w;
            outcome.OnGameEnded += onEnd;
            outcome.OnBadStreakChanged += onBad;

            // 앞 검사들에서 쌓인 나쁨 주를 비움 (2026-12-16: 패배 = 최근 24주 중 12주라 앞선 나쁨 주가 남으면 12주보다 일찍 끝남)
            { var st = outcome.GetSaveState(); st.badHistory = ""; st.badStreakWeeks = 0; outcome.ApplySaveState(st); }
            foreach (var b in GameLoopManager.Instance.PlacedBuildings.Where(b => b != null && b.Data.category != BuildingType.Housing).ToList()) Demolish(b);
            yield return Frames(1);
            PowerManager.Instance.SetTargetPurchasedPower(0);
            PowerManager.Instance.ProcessMonthlyPowerPurchase();
            foreach (int x in new[] { 0, 8, 16, 24 }) PlaceWithRoad("landfill", x, 2); // 시설과 함께 도로도 철거된 뒤라 도로부터
            yield return Frames(1);
            Expect(SatisfactionManager.Instance.CurrentState == SatisfactionState.Bad, $"마을 상태 {SatisfactionManager.Instance.CurrentState} ({Satisfaction:F1})");

            int weeks = 0;
            while (ended == GameResult.None && weeks < 20)
            {
                AdvanceWeek();
                weeks++;
                PowerManager.Instance.SetTargetPurchasedPower(0);
            }
            outcome.OnGameEnded -= onEnd;
            outcome.OnBadStreakChanged -= onBad;
            Expect(ended == GameResult.Defeat, $"결과 {ended} ({weeks}주 진행)");
            Expect(weeks == 12 && lastBad == 12, $"{weeks}주 만에 배드엔딩, 최근 24주 중 나쁨 {lastBad}주 (12주여야 함)");
            Expect(TimeM.IsEventPaused, "엔딩 후 시간이 멈추지 않음");

            // 배드엔딩 = 게임 오버: 건설·철거 불가 (사용자 기획 2026-11-24)
            Expect(outcome.IsGameOver && !outcome.CanModifyTown, "배드엔딩인데 게임 오버가 아님");
            Expect(PlaceWithRoad("house", 50, 36) == null && BuildingManager.Instance.LastPlacementError == BuildingManager.GameOverPlacementError,
                $"게임 오버 뒤 건설됨 (이유: {BuildingManager.Instance.LastPlacementError})");
            var house = GameLoopManager.Instance.PlacedBuildings.FirstOrDefault(b => b != null && b.Data.category == BuildingType.Housing);
            if (Expect(house != null, "철거를 확인할 주택이 없음"))
            {
                int count = GameLoopManager.Instance.PlacedBuildings.Count;
                house.DestroyBuilding();
                yield return Frames(1);
                Expect(house != null && GameLoopManager.Instance.PlacedBuildings.Count == count, "게임 오버 뒤 철거됨");
            }
        }

        private IEnumerator Outcome_VictoryAt480Weeks()
        {
            // 같은 판에서 엔딩 판정을 새로 시작
            var old = GameOutcomeManager.Instance;
            TimeM.ReleaseEventPause(old);
            Destroy(old);
            yield return Frames(1);
            GameLoopManager.Instance.gameObject.AddComponent<GameOutcomeManager>();
            yield return Frames(2);
            var outcome = GameOutcomeManager.Instance;
            if (!Expect(outcome != null && outcome != old && !outcome.IsGameOver, "새 엔딩 판정을 시작하지 못함")) yield break;
            // 승리 인구 기준(2026-12-16 밸런스 1,500명)은 주택 30채(300명) 시나리오에서 닿지 않으므로 이 판정만 0으로 (기준 자체는 단위 테스트 OutcomeBalanceTests)
            typeof(GameOutcomeManager).GetField("requiredPopulation", AnyInstance).SetValue(outcome, 0);

            foreach (var b in GameLoopManager.Instance.PlacedBuildings.Where(b => b != null && b.Data.buildingID == "landfill").ToList()) Demolish(b);
            yield return Frames(1);
            EconomyManager.Instance.AddMoney(10_000_000);
            PlaceLayout(MiddleLayout);
            PlaceLayout(EssentialLayout);
            EnsureSupply();
            yield return Frames(1);

            GameResult ended = GameResult.None;
            Action<GameResult> onEnd = r => ended = r;
            outcome.OnGameEnded += onEnd;
            int guard = 0;
            while (ended == GameResult.None && guard++ < outcome.VictoryWeeks + 60)
            {
                AdvanceWeek();
                if (PowerManager.Instance.IsPowerShortage || GasManager.Instance.IsGasShortage) EnsureSupply();
            }
            outcome.OnGameEnded -= onEnd;
            Expect(ended == GameResult.Victory, $"결과 {ended} ({outcome.WeeksElapsed}주, 좋음 {SatisfactionManager.Instance.GoodHousingRatio:P0})");
            Expect(outcome.WeeksElapsed == 480 && outcome.VictoryWeeks == 480, $"{outcome.WeeksElapsed}주째 판정 (480주여야 함)");

            // 해피엔딩 = 게임 오버 아님 → 끝내기/계속하기 선택 대기, 계속하기면 배드엔딩 조건 없이 이어서 (사용자 기획 2026-11-24)
            Expect(!outcome.IsGameOver && outcome.IsVictoryChoicePending && TimeM.IsEventPaused, "해피엔딩 뒤 선택 대기 상태가 아님");
            Expect(outcome.ContinueAfterVictory() && outcome.IsFreePlay && !TimeM.IsEventPaused, "계속하기를 골라도 시간이 흐르지 않음");
            int weeksBefore = outcome.WeeksElapsed;
            for (int i = 0; i < 15; i++) AdvanceWeek();
            Expect(outcome.Result == GameResult.Victory && outcome.BadStreakWeeks == 0 && outcome.WeeksElapsed == weeksBefore + 15 && !TimeM.IsEventPaused,
                $"계속하기 뒤 15주: 결과 {outcome.Result}, 나쁨 {outcome.BadStreakWeeks}주, 경과 {outcome.WeeksElapsed - weeksBefore}주, 정지 {TimeM.IsEventPaused}");
            var extra = PlaceWithRoad("house", 50, 36);
            Expect(extra != null, $"계속하기 뒤 건설 안 됨 ({BuildingManager.Instance.LastPlacementError})");
        }

        // ───────────────────────── 8. 콘솔 ─────────────────────────

        private IEnumerator Console_NoErrors()
        {
            Expect(_consoleErrors.Count == 0, $"콘솔 에러 {_consoleErrors.Count}개: {string.Join(" | ", _consoleErrors.Take(3))}");
            yield break;
        }
    }
}
#endif
