using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using InfraTown.Building;
using InfraTown.Core;
using InfraTown.Economy;
using InfraTown.Population;
using InfraTown.Power;
using InfraTown.Satisfaction;
using InfraTown.TimeSystem;
using Object = UnityEngine.Object;

namespace InfraTown.Tests.Playtest
{
    /// <summary>
    /// -Mode stress_K[sS] (자체 QA 2026-12-16 사용자 요청: 일반 플레이로는 안 나오는 버그를 찾으려고 '이상한 성향'을 회차마다 1~2개씩):
    /// 같은 동작을 비정상적으로 많이·이상한 순서로 반복하고, 매번 게임 상태가 서로 맞는지(칸 점유·건물 목록·돈·수용 인구·값 범위) 확인한다.
    /// K = 1 같은 자리 주택 짓기·철거 반복 / 2 도로·도로 위 전신주 반복 / 3 일괄 철거 선택 남발 / 4 돈 0에서 드래그 대량 건설
    ///     5 한 달 넘기기 연타 중 건설·철거 / 6 맵 끝·맵 밖 배치 / 7 공사·철거 중인 칸에 겹쳐 짓기 / 8 같은 칸 클릭 연타(설치·철거 같은 프레임)
    /// 마지막 줄 STRESS_RESULT (K, seed, 반복 수, 상태 불일치 수)
    /// </summary>
    public static partial class PlaytestRunner
    {
        public const int StressScenarioCount = 10;
        private static readonly string[] StressNames =
        {
            "", "같은 자리 주택 짓기·철거 반복", "도로·도로 위 전신주 반복", "일괄 철거 선택 남발", "돈 0에서 드래그 대량 건설",
            "한 달 넘기기 연타 중 건설·철거", "맵 끝·맵 밖 배치", "공사·철거 중인 칸에 겹쳐 짓기", "같은 칸 짓기·철거 같은 프레임 연타",
            "공사·철거 도중 저장 → 불러오기 반복", "건설·일괄 철거·한 달 넘기기 도중 엔딩",
        };
        private static int _stressMismatch, _stressOps;
        private static readonly List<string> _stressNotes = new List<string>();

        private static IEnumerator StressScenario(int kind, int seed)
        {
            kind = Mathf.Clamp(kind, 1, StressScenarioCount);
            var r = new System.Random(seed);
            _stressMismatch = 0; _stressOps = 0; _stressNotes.Clear();
            Section($"S. 이상한 성향 {kind}: {StressNames[kind]} (seed {seed})");
            BuildingManager.SkipDurationsForAutomatedTests = false; // 공사·철거 기간까지 실제처럼
            var bm = BuildingManager.Instance;
            bm.UseBuildDurations = true;
            EconomyManager.Instance.AddMoney(5_000_000);
            yield return Frames(2);
            StressCheck("시작");

            switch (kind)
            {
                case 1: yield return StressSameSpotHouse(r); break;
                case 2: yield return StressRoadPole(r); break;
                case 3: yield return StressBulk(r); break;
                case 4: yield return StressNoMoneyDrag(r); break;
                case 5: yield return StressSkipSpam(r); break;
                case 6: yield return StressEdges(r); break;
                case 7: yield return StressOverlapBusy(r); break;
                case 8: yield return StressSameFrame(r); break;
                case 9: yield return StressSaveLoadBusy(r); break;
                case 10: yield return StressEndingMidAction(r); break;
            }
            yield return WaitWeeks(4);
            StressCheck("끝 (4주 뒤)");
            foreach (var n in _stressNotes.Take(30)) Note("⚠ " + n);
            if (_stressNotes.Count > 30) Note($"… 외 {_stressNotes.Count - 30}개");
            Check($"[이상한 성향 {kind}] {StressNames[kind]} — 상태 불일치 없음 ({_stressOps}번 동작)", _stressMismatch == 0, $"{_stressMismatch}번 불일치");
            Note($"STRESS_RESULT kind={kind} seed={seed} ops={_stressOps} mismatch={_stressMismatch}");
            BuildingManager.SkipDurationsForAutomatedTests = true;
        }

        /// <summary>칸 점유 ↔ 건물 목록 ↔ 씬 오브젝트 ↔ 수용 인구 ↔ 값 범위가 서로 맞는지</summary>
        private static void StressCheck(string when)
        {
            var loop = GameLoopManager.Instance;
            var bm = BuildingManager.Instance;
            var grid = GetGrid();
            var placed = loop.PlacedBuildings.Where(b => b != null).ToList();
            var issues = new List<string>();
            int nulls = loop.PlacedBuildings.Count(b => b == null);
            if (nulls > 0) issues.Add($"건물 목록에 사라진 건물 {nulls}개");
            var inScene = Object.FindObjectsOfType<BuildingInstance>().Where(b => b.Data != null).ToList();
            var orphan = inScene.Where(b => !placed.Contains(b)).ToList();
            if (orphan.Count > 0) issues.Add($"목록에 없는 건물 오브젝트 {orphan.Count}개 ({orphan[0].Data.buildingID} {orphan[0].OriginGridPos})");
            // 칸 점유: 목록의 각 건물이 자기 칸을 차지하고, 칸의 건물은 목록에 있어야
            var gridSet = new HashSet<BuildingInstance>();
            for (int x = 0; x < grid.GetLength(0); x++)
                for (int y = 0; y < grid.GetLength(1); y++)
                    if (grid[x, y] != null) gridSet.Add(grid[x, y]);
            foreach (var g in gridSet) if (!placed.Contains(g)) { issues.Add($"칸에만 남은 건물 {(g != null ? g.Data?.buildingID : "삭제됨")}"); break; }
            foreach (var b in placed)
            {
                if (b.Data.isPowerPole && bm.IsRoadCell(b.OriginGridPos.x, b.OriginGridPos.y)) { if (bm.GetRoadPoleAt(b.OriginGridPos) != b) { issues.Add($"도로 위 전신주 {b.OriginGridPos} 등록 안 됨"); break; } continue; }
                var size = b.Data.GridSize; bool ok = true;
                for (int dx = 0; dx < size.x && ok; dx++)
                    for (int dy = 0; dy < size.y && ok; dy++)
                    {
                        var c = b.OriginGridPos + new Vector2Int(dx, dy);
                        if (c.x < 0 || c.y < 0 || c.x >= grid.GetLength(0) || c.y >= grid.GetLength(1) || grid[c.x, c.y] != b) ok = false;
                    }
                if (!ok) { issues.Add($"{b.Data.buildingID} {b.OriginGridPos} 칸 점유 어긋남"); break; }
            }
            // 수용 인구 = 운영 중 주택 수용 합
            int cap = loop.OperationalBuildings.Where(b => b != null && b.Data.category == BuildingType.Housing).Sum(b => b.Data.housingCapacity);
            var pop = PopulationManager.Instance;
            if (pop.MaxPopulationCapacity != cap) issues.Add($"수용 인구 {pop.MaxPopulationCapacity} ≠ 운영 중 주택 합 {cap}");
            if (EconomyManager.Instance.CurrentMoney < 0) issues.Add($"돈 {EconomyManager.Instance.CurrentMoney}");
            float sv = SatisfactionManager.Instance.CurrentAverageSatisfaction;
            if (float.IsNaN(sv) || sv < 0 || sv > 100) issues.Add($"만족도 {sv}");
            if (PowerManager.Instance.CurrentAvailablePower < 0) issues.Add("보유 전력 음수");
            int w = TimeManager.Instance.CurrentWeek;
            if (w < 1 || w > 4) issues.Add($"주차 {w}");
            if (issues.Count > 0) { _stressMismatch++; _stressNotes.Add($"{when}: {string.Join(", ", issues)}"); }
        }

        private static BuildingInstance StressPlace(string id, Vector2Int c)
        {
            _stressOps++;
            var bm = BuildingManager.Instance;
            int before = GameLoopManager.Instance.PlacedBuildings.Count(b => b != null);
            int money = EconomyManager.Instance.CurrentMoney;
            var data = Data(id);
            bool can = bm.CanPlaceAt(data, c, out _) && bm.IsBuildingUnlocked(data); // 해금은 CanPlaceAt이 따로 안 봄
            bm.SelectBuildingToBuild(data);
            TestWorld.Invoke(bm, "TryPlaceBuilding", c);
            bm.CancelBuildingMode();
            int after = GameLoopManager.Instance.PlacedBuildings.Count(b => b != null);
            int spent = money - EconomyManager.Instance.CurrentMoney;
            if (can && after != before + 1) { _stressMismatch++; _stressNotes.Add($"{id} {c}: 지을 수 있다는데 안 지어짐"); }
            if (!can && after != before) { _stressMismatch++; _stressNotes.Add($"{id} {c}: 못 짓는다는데 지어짐"); }
            if (after == before + 1 && spent != data.constructionCost) { _stressMismatch++; _stressNotes.Add($"{id} {c}: 건설비 {spent} ≠ {data.constructionCost}"); }
            if (after == before && spent != 0) { _stressMismatch++; _stressNotes.Add($"{id} {c}: 못 지었는데 돈 {spent} 빠짐"); }
            return after == before + 1 ? (data.isPowerPole ? bm.GetBuildingAt(c) : GetGrid()[c.x, c.y]) : null;
        }

        private static bool StressDemolish(BuildingInstance b)
        {
            if (b == null) return false;
            _stressOps++;
            return b.TryDemolish();
        }

        private static IEnumerator StressSameSpotHouse(System.Random r)
        {
            var spot = new Vector2Int(20, 20);
            StressPlace("road", spot + Vector2Int.down);
            int n = r.Next(150, 301);
            for (int i = 0; i < n; i++)
            {
                var h = StressPlace("house", spot);
                int mode = r.Next(3); // 0 공사 중 즉시 취소 / 1 완공 뒤 철거 / 2 철거 중 다시 철거 누르기
                if (mode == 1 || mode == 2) yield return WaitWeeks(Mathf.Max(1, h != null ? h.WeeksRemaining : 1));
                StressDemolish(h);
                if (mode == 2) { StressDemolish(h); StressDemolish(h); }
                if (mode != 0) yield return WaitWeeks(4);
                else yield return Frames(1);
                if (i % 10 == 0) StressCheck($"{i}번째");
            }
            StressCheck("반복 끝");
        }

        private static IEnumerator StressRoadPole(System.Random r)
        {
            int n = r.Next(100, 201);
            for (int i = 0; i < n; i++)
            {
                var c = new Vector2Int(10 + r.Next(5), 10 + r.Next(5));
                var road = StressPlace("road", c);
                var pole = StressPlace("power_pole", c);
                int order = r.Next(3);
                if (order == 0) { StressDemolish(pole); StressDemolish(road); }
                else if (order == 1) { StressDemolish(road); StressPlace("road", c); StressDemolish(pole); }
                else { StressDemolish(road); StressDemolish(pole); }
                yield return Frames(1);
                if (i % 10 == 0) StressCheck($"{i}번째");
            }
            foreach (var b in GameLoopManager.Instance.PlacedBuildings.Where(b => b != null).ToList()) StressDemolish(b);
            yield return Frames(2);
            StressCheck("모두 철거 뒤");
        }

        private static IEnumerator StressBulk(System.Random r)
        {
            for (int x = 5; x < 35; x++) StressPlace("road", new Vector2Int(x, 9));
            for (int x = 5; x < 35; x += 1) StressPlace("house", new Vector2Int(x, 10));
            yield return WaitWeeks(1); // 일부만 공사 진행
            var bulk = BulkDemolitionManager.Instance;
            if (bulk == null) { Note("일괄 철거 매니저 없음"); yield break; }
            int n = r.Next(150, 301);
            for (int i = 0; i < n; i++)
            {
                _stressOps++;
                if (!bulk.IsActive) bulk.Enter();
                var a = new Vector2Int(r.Next(0, 40), r.Next(5, 15)); var b = new Vector2Int(r.Next(0, 40), r.Next(5, 15));
                switch (r.Next(6))
                {
                    case 0: case 1: bulk.SelectArea(a, b); break;
                    case 2: bulk.ToggleAt(a); break;
                    case 3: bulk.Exit(); break;
                    case 4: if (r.NextDouble() < 0.2) bulk.ConfirmDemolition(); break;
                    case 5: BuildingManager.Instance.SelectBuildingToBuild(Data("house")); BuildingManager.Instance.CancelBuildingMode(); break; // 건설 모드가 철거 모드를 끄는지
                }
                if (bulk.SelectedCount != bulk.Selected.Count(x => x != null)) { _stressMismatch++; _stressNotes.Add($"{i}: 선택 수 {bulk.SelectedCount} ≠ 목록 {bulk.Selected.Count(x => x != null)}"); }
                if (!bulk.IsActive && bulk.SelectedCount > 0) { _stressMismatch++; _stressNotes.Add($"{i}: 철거 모드가 꺼졌는데 선택 {bulk.SelectedCount}개 남음"); }
                if (i % 15 == 0) { yield return WaitWeeks(1); StressCheck($"{i}번째"); } else yield return Frames(1);
            }
            bulk.Exit();
            int stillTinted = GameLoopManager.Instance.PlacedBuildings.Count(b => b != null && b.IsSelectedForDemolition);
            if (stillTinted > 0) { _stressMismatch++; _stressNotes.Add($"철거 모드를 끝냈는데 주황 표시가 남은 건물 {stillTinted}개"); }
            StressCheck("끝");
        }

        private static IEnumerator StressNoMoneyDrag(System.Random r)
        {
            var eco = EconomyManager.Instance;
            var bm = BuildingManager.Instance;
            for (int x = 0; x < 60; x++) StressPlace("road", new Vector2Int(x, 30));
            int n = r.Next(60, 121);
            for (int i = 0; i < n; i++)
            {
                // 돈을 0 근처로
                eco.AddMoney(-eco.CurrentMoney + r.Next(0, 3) * Data("house").constructionCost + r.Next(0, 5));
                int money = eco.CurrentMoney, before = GameLoopManager.Instance.PlacedBuildings.Count(b => b != null);
                var id = r.NextDouble() < 0.5 ? "house" : "road";
                bm.SelectBuildingToBuild(Data(id));
                var s = new Vector2Int(r.Next(0, 60), r.Next(20, 40)); var e = new Vector2Int(r.Next(0, 60), r.Next(20, 40));
                int placed = 0;
                try { placed = bm.TryPlaceArea(s, e); } catch (Exception ex) { _stressMismatch++; _stressNotes.Add($"TryPlaceArea 예외 {ex.GetType().Name}"); }
                bm.CancelBuildingMode();
                _stressOps++;
                int after = GameLoopManager.Instance.PlacedBuildings.Count(b => b != null);
                if (eco.CurrentMoney < 0) { _stressMismatch++; _stressNotes.Add($"{i}: 돈 음수 {eco.CurrentMoney}"); }
                if (after - before != placed) { _stressMismatch++; _stressNotes.Add($"{i}: 지었다는 수 {placed} ≠ 늘어난 건물 {after - before}"); }
                if (money - eco.CurrentMoney != placed * Data(id).constructionCost) { _stressMismatch++; _stressNotes.Add($"{i}: 돈 {money - eco.CurrentMoney} 빠짐 ≠ {placed}×{Data(id).constructionCost}"); }
                yield return Frames(1);
                if (i % 10 == 0) StressCheck($"{i}번째");
            }
            eco.AddMoney(1_000_000);
        }

        private static IEnumerator StressSkipSpam(System.Random r)
        {
            var t = TimeManager.Instance;
            for (int x = 0; x < 40; x++) StressPlace("road", new Vector2Int(x, 15));
            int n = r.Next(30, 61);
            var built = new List<BuildingInstance>();
            for (int i = 0; i < n; i++)
            {
                int weeksBefore = t.TotalWeeksPassed;
                bool started = t.StartMonthSkip();
                _stressOps++;
                // 스킵 도중 마구 누르기
                for (int k = 0; k < 6 && t.IsSkipping; k++)
                {
                    t.StartMonthSkip(); // 중복 시작은 무시돼야
                    t.SetGameSpeed((GameSpeed)r.Next(0, 4));
                    var c = new Vector2Int(r.Next(0, 40), 16);
                    if (r.NextDouble() < 0.6) { var b = StressPlace("house", c); if (b != null) built.Add(b); }
                    else if (built.Count > 0) StressDemolish(built[r.Next(built.Count)]);
                    yield return RealSeconds(0.1f);
                }
                int guard = 0;
                while (t.IsSkipping && guard++ < 200) yield return RealSeconds(0.05f);
                int moved = t.TotalWeeksPassed - weeksBefore;
                if (started && moved != t.SkipWeeks && !t.IsEventPaused) { _stressMismatch++; _stressNotes.Add($"{i}: 한 달 넘기기로 {moved}주 진행 (기대 {t.SkipWeeks})"); }
                built.RemoveAll(b => b == null);
                StressCheck($"{i}번째 넘기기 뒤");
            }
            t.SetGameSpeed(GameSpeed.Normal);
        }

        private static IEnumerator StressEdges(System.Random r)
        {
            var bm = BuildingManager.Instance;
            var ids = new[] { "house", "road", "power_pole", "village_hall", "hospital", "landfill", "fire_station" };
            int n = r.Next(200, 401);
            for (int i = 0; i < n; i++)
            {
                var id = ids[r.Next(ids.Length)];
                var c = new Vector2Int(r.Next(-3, 64), r.Next(-3, 44));
                if (r.NextDouble() < 0.5) c = new Vector2Int(r.NextDouble() < 0.5 ? r.Next(-2, 2) : r.Next(56, 62), r.Next(-2, 42));
                try
                {
                    var data = Data(id);
                    var size = data.GridSize;
                    bool inside = c.x >= 0 && c.y >= 0 && c.x + size.x <= 60 && c.y + size.y <= 40;
                    bool can = bm.CanPlaceAt(data, c, out _);
                    if (!inside && can) { _stressMismatch++; _stressNotes.Add($"{id} {c}: 맵 밖인데 지을 수 있다고 함"); }
                    if (inside && r.NextDouble() < 0.5 && !data.IsRoad) StressPlace("road", c + Vector2Int.down);
                    var b = StressPlace(id, c);
                    if (b != null && r.NextDouble() < 0.5) StressDemolish(b);
                }
                catch (Exception ex) { _stressMismatch++; _stressNotes.Add($"{id} {c}: 예외 {ex.GetType().Name} {ex.Message}"); }
                if (i % 20 == 0) { yield return Frames(1); StressCheck($"{i}번째"); }
            }
            yield return WaitWeeks(2);
        }

        private static IEnumerator StressOverlapBusy(System.Random r)
        {
            var bm = BuildingManager.Instance;
            for (int x = 0; x < 50; x++) StressPlace("road", new Vector2Int(x, 25));
            int n = r.Next(80, 161);
            var list = new List<BuildingInstance>();
            for (int i = 0; i < n; i++)
            {
                var id = r.NextDouble() < 0.6 ? "house" : r.NextDouble() < 0.5 ? "village_hall" : "convenience_store";
                var c = new Vector2Int(r.Next(0, 48), 26 + r.Next(0, 2));
                var b = StressPlace(id, c);
                if (b != null) list.Add(b);
                list.RemoveAll(x => x == null);
                if (list.Count > 0 && r.NextDouble() < 0.4) StressDemolish(list[r.Next(list.Count)]);
                // 공사·철거 중인 건물 칸에 다시 짓기 → 거절돼야
                var placedNow = GameLoopManager.Instance.PlacedBuildings;
                var busy = list.FirstOrDefault(x => x != null && !x.IsOperational && placedNow.Contains(x)); // 공사 중 철거는 즉시 취소 → 그 프레임엔 사라지는 중이라 목록에 없음
                if (busy != null)
                {
                    var data = Data("house");
                    if (bm.CanPlaceAt(data, busy.OriginGridPos, out _)) { _stressMismatch++; _stressNotes.Add($"{busy.Data.buildingID} {busy.OriginGridPos} ({busy.Phase}) 칸에 주택을 지을 수 있다고 함"); }
                }
                if (i % 4 == 0) yield return WaitWeeks(1); else yield return Frames(1);
                if (i % 10 == 0) StressCheck($"{i}번째");
            }
        }

        /// <summary>9: 공사·철거 중인 건물이 섞인 상태로 저장 → 실제 씬 다시 열기 → 건물마다 단계·남은 주·회전·모양·칸이 같은지</summary>
        private static IEnumerator StressSaveLoadBusy(System.Random r)
        {
            for (int x = 0; x < 40; x++) StressPlace("road", new Vector2Int(x, 12));
            int n = r.Next(6, 11);
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < r.Next(3, 8); k++)
                {
                    var c = new Vector2Int(r.Next(0, 39), 13);
                    var b = StressPlace(r.NextDouble() < 0.7 ? "house" : "village_hall", c);
                    if (b != null && r.NextDouble() < 0.3) { yield return WaitWeeks(b.WeeksRemaining); StressDemolish(b); }
                }
                yield return WaitWeeks(r.Next(0, 3));
                var before = GameLoopManager.Instance.PlacedBuildings.Where(b => b != null)
                    .Select(b => $"{b.Data.buildingID}@{b.OriginGridPos}:{b.Phase}:{b.WeeksRemaining}/{b.PhaseTotalWeeks}:{b.RotationY:F0}:{b.VariantIndex}")
                    .OrderBy(x => x).ToList();
                int money = EconomyManager.Instance.CurrentMoney, week = TimeManager.Instance.TotalWeeksPassed;
                _stressOps++;
                if (!InfraTown.Save.SaveSystem.SaveGame(4)) { _stressMismatch++; _stressNotes.Add($"{i}: 저장 실패 {InfraTown.Save.SaveSystem.LastError}"); continue; }
                var data = InfraTown.Save.SaveSystem.LoadData(4);
                yield return ReloadSlot(data);
                BuildingManager.Instance.UseBuildDurations = true;
                var after = GameLoopManager.Instance.PlacedBuildings.Where(b => b != null)
                    .Select(b => $"{b.Data.buildingID}@{b.OriginGridPos}:{b.Phase}:{b.WeeksRemaining}/{b.PhaseTotalWeeks}:{b.RotationY:F0}:{b.VariantIndex}")
                    .OrderBy(x => x).ToList();
                var missing = before.Except(after).ToList(); var extra = after.Except(before).ToList();
                if (missing.Count > 0 || extra.Count > 0) { _stressMismatch++; _stressNotes.Add($"{i}: 불러온 뒤 건물 다름 — 빠짐 [{string.Join(", ", missing.Take(3))}] 생김 [{string.Join(", ", extra.Take(3))}]"); }
                if (EconomyManager.Instance.CurrentMoney != money) { _stressMismatch++; _stressNotes.Add($"{i}: 돈 {money} → {EconomyManager.Instance.CurrentMoney}"); }
                if (TimeManager.Instance.TotalWeeksPassed != week) { _stressMismatch++; _stressNotes.Add($"{i}: 주 {week} → {TimeManager.Instance.TotalWeeksPassed}"); }
                StressCheck($"{i}번째 불러온 뒤");
                // 불러온 뒤 공사·철거가 이어서 끝나는지
                yield return WaitWeeks(9);
                int stuck = GameLoopManager.Instance.PlacedBuildings.Count(b => b != null && !b.IsOperational && b.WeeksRemaining <= 0);
                if (stuck > 0) { _stressMismatch++; _stressNotes.Add($"{i}: 불러온 뒤 남은 주 0인데 공사·철거가 안 끝난 건물 {stuck}개"); }
                StressCheck($"{i}번째 9주 뒤");
            }
        }

        /// <summary>10: 건설 모드·드래그·일괄 철거 선택·확인 창·한 달 넘기기 도중 배드엔딩 → 모두 정리되고 아무것도 못 바꾸는지, 해피엔딩 → 계속하기 뒤 다시 되는지</summary>
        private static IEnumerator StressEndingMidAction(System.Random r)
        {
            var bm = BuildingManager.Instance; var bulk = BulkDemolitionManager.Instance; var t = TimeManager.Instance;
            var outcome = InfraTown.Core.GameOutcomeManager.Instance;
            for (int x = 0; x < 30; x++) StressPlace("road", new Vector2Int(x, 20));
            var houses = new List<BuildingInstance>();
            for (int x = 0; x < 30; x += 1) { var h = StressPlace("house", new Vector2Int(x, 21)); if (h != null) houses.Add(h); }
            yield return WaitWeeks(1);
            // 하던 일 여러 개를 동시에 켜 둠
            int what = r.Next(4);
            if (what == 0) { bm.SelectBuildingToBuild(Data("house")); GameObject.FindObjectOfType<InfraTown.Grid.LightweightGridManager>()?.BeginDrag(new Vector2Int(0, 22)); }
            else if (what == 1 && bulk != null) { bulk.Enter(); bulk.SelectArea(new Vector2Int(0, 21), new Vector2Int(10, 21)); }
            else if (what == 2) t.StartMonthSkip();
            else { bm.SelectBuildingToBuild(Data("house")); if (bulk != null) { bulk.Enter(); bulk.ToggleAt(new Vector2Int(3, 21)); } t.StartMonthSkip(); }
            Note($"엔딩 직전에 켜 둔 것: {new[] { "건설 드래그", "일괄 철거 선택", "한 달 넘기기", "전부" }[what]}");
            yield return Frames(2);
            _stressOps++;
            TestWorld.Invoke(outcome, "EndGame", InfraTown.Core.GameResult.Defeat);
            yield return Frames(3);
            var issues = new List<string>();
            if (bm.IsPlacingBuilding) issues.Add("배드엔딩 뒤 건설 모드가 남음");
            if (bm.IsDragPlacing) issues.Add("배드엔딩 뒤 드래그 건설이 남음");
            if (bulk != null && bulk.IsActive) issues.Add("배드엔딩 뒤 일괄 철거 모드가 남음");
            if (t.IsSkipping) issues.Add("배드엔딩 뒤 한 달 넘기기가 계속됨");
            int cnt = GameLoopManager.Instance.PlacedBuildings.Count(b => b != null);
            var h0 = houses.FirstOrDefault(x => x != null);
            if (h0 != null && h0.TryDemolish()) issues.Add("배드엔딩 뒤 철거됨");
            if (bulk != null && bulk.Enter()) issues.Add("배드엔딩 뒤 일괄 철거 모드가 켜짐");
            bm.SelectBuildingToBuild(Data("house"));
            if (bm.IsPlacingBuilding) issues.Add("배드엔딩 뒤 건설 모드가 켜짐");
            if (bm.CanPlaceAt(Data("road"), new Vector2Int(40, 30), out _)) issues.Add("배드엔딩 뒤 지을 수 있다고 함");
            if (InfraTown.Save.SaveSystem.SaveGame(4)) issues.Add("배드엔딩 뒤 저장됨");
            int weeks = t.TotalWeeksPassed;
            yield return RealSeconds(0.5f);
            if (t.TotalWeeksPassed != weeks) issues.Add("배드엔딩 뒤 시간이 흐름");
            if (GameLoopManager.Instance.PlacedBuildings.Count(b => b != null) != cnt) issues.Add("배드엔딩 뒤 건물 수가 바뀜");
            foreach (var i in issues) { _stressMismatch++; _stressNotes.Add(i); }
            Check("[이상한 성향 10] 무언가 하던 중 배드엔딩 → 전부 멈추고 아무것도 못 바꿈", issues.Count == 0, string.Join(", ", issues));
            // 판정을 되돌리고 해피엔딩 → 계속하기
            outcome.ApplySaveState(new InfraTown.Save.OutcomeSaveState());
            yield return Frames(2);
            if (what >= 2) t.StartMonthSkip();
            if (bulk != null && r.NextDouble() < 0.5) bulk.Enter();
            TestWorld.Invoke(outcome, "EndGame", InfraTown.Core.GameResult.Victory);
            yield return Frames(3);
            if (outcome.IsVictoryChoicePending) outcome.ContinueAfterVictory();
            yield return Frames(2);
            var issues2 = new List<string>();
            if (!outcome.IsFreePlay) issues2.Add("해피엔딩 뒤 계속하기가 안 됨");
            if (t.IsEventPaused || t.CurrentSpeed == GameSpeed.Pause) issues2.Add("계속하기 뒤 시간이 멈춤");
            var road = StressPlace("road", new Vector2Int(45, 30));
            if (road == null) issues2.Add("계속하기 뒤 건설 안 됨");
            foreach (var i in issues2) { _stressMismatch++; _stressNotes.Add(i); }
            Check("[이상한 성향 10] 해피엔딩 → 계속하기 뒤 다시 짓고 시간이 흐름", issues2.Count == 0, string.Join(", ", issues2));
            StressCheck("엔딩 뒤");
        }

        private static IEnumerator StressSameFrame(System.Random r)
        {
            var spot = new Vector2Int(30, 30);
            StressPlace("road", spot + Vector2Int.down);
            int n = r.Next(200, 401);
            for (int i = 0; i < n; i++)
            {
                // 같은 프레임에 짓기 → 철거 → 짓기 → 철거 (클릭 연타)
                var a = StressPlace("house", spot);
                StressDemolish(a);
                var b = StressPlace("house", spot);
                if (r.NextDouble() < 0.5) { StressDemolish(b); Object.Destroy(b != null ? b.gameObject : null); }
                if (r.NextDouble() < 0.3) { var g = GetGrid()[spot.x, spot.y]; if (g != null) { _stressOps++; g.DestroyBuilding(); } }
                if (i % 5 == 0) yield return Frames(1);
                if (i % 20 == 0) StressCheck($"{i}번째");
            }
            yield return Frames(3);
            StressCheck("연타 끝");
        }
    }
}
