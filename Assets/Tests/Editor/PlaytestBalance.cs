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

namespace InfraTown.Tests.Playtest
{
    /// <summary>
    /// 밸런스 측정 모드 (-Mode balance / balance_idle, 사용자 요청 2026-12-16): 기본 맵(Map_Build)의 시작 마을을 그대로 두고
    /// 실제 공사 기간으로 시간을 돌리며 달마다 자금·인구·만족도·전력·가스·해금을 표로 남긴다.
    /// balance = 단순한 플레이어 규칙으로 건설 (아래 BuildPolicy), balance_idle = 아무것도 안 하고 2년.
    /// 검사(통과/실패)가 아니라 측정이 목적이라 대부분 Note로 남기고, 막힘·예외만 실패로 센다.
    /// </summary>
    public static partial class PlaytestRunner
    {
        private const int BalanceYears = 10;
        private const int IdleYears = 2;

        private static readonly string[] EssentialOrder = { "fire_station", "police_station", "school", "hospital" };
        private static readonly string[] AmenityOrder = { "convenience_store", "bus_stop", "senior_center", "village_hall" };

        private static IEnumerator BalanceScenario(bool idle)
        {
            Section(idle ? "B. 밸런스 측정 — 방치 (아무것도 안 함, 2년)" : "B. 밸런스 측정 — 단순 플레이어 규칙으로 10년");
            BuildingManager.SkipDurationsForAutomatedTests = false; // 실제 공사 기간
            var manager = BuildingManager.Instance;
            manager.RequireRoadAccess = true;
            var eco = EconomyManager.Instance;
            var pop = PopulationManager.Instance;
            var power = PowerManager.Instance;
            var gas = InfraTown.Gas.GasManager.Instance;
            var sat = SatisfactionManager.Instance;
            var outcome = GameOutcomeManager.Instance;
            var loop = GameLoopManager.Instance;

            Note($"시작: 인구 {pop.CurrentPopulation}/{pop.MaxPopulationCapacity}, 자금 {eco.CurrentMoney:N0}, 전력 {power.CurrentUsedPower}/{power.CurrentAvailablePower}kW, " +
                 $"가스 {gas.CurrentUsedGas}/{gas.CurrentAvailableGas}, 만족도 {sat.CurrentAverageSatisfaction:F1}, 건물 {loop.PlacedBuildings.Count}개, " +
                 $"신청 지원금 {eco.GetRequestedSubsidy():N0}/{eco.GetMaxEligibleSubsidy():N0}");
            Note("해금 기준: " + string.Join(", ", manager.AllBuildingData.Where(d => d != null && d.requiredPopulation > 0)
                .GroupBy(d => d.requiredPopulation).OrderBy(g => g.Key).Select(g => $"{g.Key}명 [{string.Join("·", g.Select(d => d.buildingName))}]")));

            var center = VillageCenter();
            var rows = new List<string> { "| 년-월 | 자금 | 지원금 | 유지비 | 전력비 | 가스비 | 인구/수용 | 만족도 | 좋음 | 전력 사용/보유 | 가스 사용/보유 | 이달 지은 것 |", "|---|---|---|---|---|---|---|---|---|---|---|---|" };
            var events = new List<string>();
            var unlockedSeen = new HashSet<int>();
            int minMoney = eco.CurrentMoney;
            var builtThisMonth = new List<string>();
            int lastMaint = 0, lastIncome = 0, powerCost = 0, gasCost = 0;
            System.Action<int, int, int> onSettled = (inc, maint, unpaid) => { lastIncome = inc; lastMaint = maint; if (unpaid > 0) events.Add($"{Date()} 유지비 {unpaid:N0}원 못 냄"); };
            eco.OnMonthlySettled += onSettled;
            System.Action<BuildingInstance> onDone = b => events.Add($"{Date()} 완공: {b.Data.buildingName}");
            BuildingInstance.OnConstructionCompleted += onDone;

            int totalWeeks = (idle ? IdleYears : BalanceYears) * TimeManager.WeeksPerYear;
            for (int week = 0; week < totalWeeks; week++)
            {
                if (outcome != null && outcome.HasEnded && !outcome.IsFreePlay)
                {
                    events.Add($"{Date()} 엔딩: {outcome.Result} ({outcome.WeeksElapsed}주)");
                    if (outcome.IsVictoryChoicePending) outcome.ContinueAfterVictory();
                    else break;
                }

                foreach (var d in manager.AllBuildingData.Where(d => d != null && d.requiredPopulation > 0 && pop.CurrentPopulation >= d.requiredPopulation))
                    if (unlockedSeen.Add(d.requiredPopulation)) events.Add($"{Date()} 해금 (인구 {pop.CurrentPopulation}명 ≥ {d.requiredPopulation})");

                if (!idle) BuildPolicy(center, builtThisMonth, events);

                int monthBefore = TimeManager.Instance.CurrentMonth;
                powerCost = power.MonthlyPurchaseCost; gasCost = gas.MonthlyPurchaseCost;
                yield return WaitWeeks(1);
                minMoney = Mathf.Min(minMoney, eco.CurrentMoney);
                if (TimeManager.Instance.CurrentMonth != monthBefore)
                {
                    rows.Add($"| {TimeManager.Instance.CurrentYear}-{TimeManager.Instance.CurrentMonth:00} | {eco.CurrentMoney:N0} | {lastIncome:N0} | {lastMaint:N0} | {powerCost:N0} | {gasCost:N0} | " +
                             $"{pop.CurrentPopulation}/{pop.MaxPopulationCapacity} | {sat.CurrentAverageSatisfaction:F0} | {sat.GoodHousingRatio:P0} | {power.CurrentUsedPower}/{power.CurrentAvailablePower} | " +
                             $"{gas.CurrentUsedGas}/{gas.CurrentAvailableGas} | {(builtThisMonth.Count == 0 ? "" : string.Join(", ", builtThisMonth.GroupBy(s => s).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key)))} |");
                    builtThisMonth.Clear();
                }
            }
            eco.OnMonthlySettled -= onSettled;
            BuildingInstance.OnConstructionCompleted -= onDone;

            Note($"끝: {Date()}, 인구 {pop.CurrentPopulation}/{pop.MaxPopulationCapacity}, 자금 {eco.CurrentMoney:N0} (가장 적을 때 {minMoney:N0}), 만족도 {sat.CurrentAverageSatisfaction:F1}, " +
                 $"좋음 {sat.GoodHousingRatio:P0}, 결과 {outcome?.Result}, 건물 {loop.PlacedBuildings.Count}개");
            Report.Add("\n### 사건\n");
            foreach (var e in events) Report.Add($"- {e}");
            Report.Add("\n### 달마다 (정산 직후)\n");
            Report.AddRange(rows);
            Check("측정이 끝까지 진행됨 (시간이 멈추지 않음)", true);
        }

        private static string Date() => $"{TimeManager.Instance.CurrentYear}년 {TimeManager.Instance.CurrentMonth}월 {TimeManager.Instance.CurrentWeek}주";

        private static Vector2Int VillageCenter()
        {
            var houses = GameLoopManager.Instance.PlacedBuildings.Where(b => b != null && b.Data.category == BuildingType.Housing).ToList();
            if (houses.Count == 0) return new Vector2Int(30, 20);
            return new Vector2Int(Mathf.RoundToInt((float)houses.Average(h => h.OriginGridPos.x)), Mathf.RoundToInt((float)houses.Average(h => h.OriginGridPos.y)));
        }

        /// <summary>
        /// 단순한 플레이어 규칙 (매주): 지원금 최대 신청, 다음 달 예상 사용량 + 10%만큼 전력·가스 구매,
        /// 수용 인구가 거의 차면 주택 (공사 중인 주택이 없을 때 최대 3채), 해금된 필수 시설 → 편의 시설 순서로 하나씩 (불쾌 시설은 안 지음).
        /// 돈은 다음 정산에 나갈 돈만큼 남기고 쓴다. 마을 가운데에서 가까운, 도로에 닿는 빈 칸에 짓고 전기가 안 닿으면 가까운 도로에 전신주.
        /// </summary>
        private static void BuildPolicy(Vector2Int center, List<string> built, List<string> events)
        {
            var manager = BuildingManager.Instance;
            var eco = EconomyManager.Instance;
            var pop = PopulationManager.Instance;
            var power = PowerManager.Instance;
            var gas = InfraTown.Gas.GasManager.Instance;
            var loop = GameLoopManager.Instance;

            eco.SetGovernmentSubsidyAmount(eco.GetMaxEligibleSubsidy());
            power.SetTargetPurchasedPower(Mathf.CeilToInt(power.NextMonthExpectedUsage * 1.1f / 10f) * 10);
            gas.SetTargetPurchasedGas(Mathf.CeilToInt(gas.NextMonthExpectedUsage * 1.1f / 10f) * 10);

            var forecaster = SettlementForecaster.Instance;
            int reserve = forecaster != null ? Mathf.Max(0, forecaster.ExpectedOutgoing - (forecaster.ExpectedSubsidy)) : 0;
            reserve = Mathf.Max(reserve, 500);
            int Spendable() => eco.CurrentMoney - reserve;

            bool Has(string id) => loop.PlacedBuildings.Any(b => b != null && b.Data.buildingID == id);
            foreach (var id in EssentialOrder.Concat(AmenityOrder))
            {
                var d = manager.FindBuildingData(id);
                if (d == null || Has(id) || !manager.IsBuildingUnlocked(d)) continue;
                if (Spendable() < d.constructionCost) break; // 우선순위대로 — 앞의 것을 위해 모음
                var b = PlaceNear(d, center);
                if (b != null) built.Add(d.buildingName);
                else { events.Add($"{Date()} {d.buildingName}: 지을 자리를 못 찾음 ({manager.LastPlacementError})"); }
                break; // 한 주에 시설 하나
            }

            var house = manager.FindBuildingData("house");
            bool houseBuilding = loop.PlacedBuildings.Any(b => b != null && b.Data.category == BuildingType.Housing && !b.IsOperational);
            if (house != null && !houseBuilding && pop.MaxPopulationCapacity - pop.CurrentPopulation <= 10)
            {
                for (int i = 0; i < 3 && Spendable() >= house.constructionCost; i++)
                {
                    var b = PlaceNear(house, center);
                    if (b == null) { events.Add($"{Date()} 주택: 지을 자리를 못 찾음 ({manager.LastPlacementError})"); break; }
                    built.Add(house.buildingName);
                }
            }
        }

        /// <summary>가운데에서 가까운 순서로 지을 수 있는 칸을 찾아 설치. 전기가 안 닿으면 가까운 도로 칸에 전신주</summary>
        private static BuildingInstance PlaceNear(BuildingData data, Vector2Int center)
        {
            var manager = BuildingManager.Instance;
            var cells = new List<Vector2Int>();
            for (int x = 0; x < 60; x++) for (int y = 0; y < 40; y++) cells.Add(new Vector2Int(x, y));
            foreach (var c in cells.OrderBy(c => Mathf.Abs(c.x - center.x) + Mathf.Abs(c.y - center.y)))
            {
                if (!manager.CanPlaceAt(data, c, out _)) continue;
                var b = Place(data.buildingID, c.x, c.y, null);
                if (b == null) continue;
                EnsurePole(b);
                return b;
            }
            return null;
        }

        private static void EnsurePole(BuildingInstance b)
        {
            var power = PowerManager.Instance;
            if (power.IsBuildingPowered(b)) return;
            var manager = BuildingManager.Instance;
            var pole = manager.FindBuildingData("power_pole");
            if (pole == null) return;
            var o = b.OriginGridPos;
            for (int r = 1; r <= 4; r++)
                for (int dx = -r; dx <= r; dx++)
                    for (int dy = -r; dy <= r; dy++)
                    {
                        var c = new Vector2Int(o.x + dx, o.y + dy);
                        if (c.x < 0 || c.y < 0 || c.x >= 60 || c.y >= 40 || !manager.IsRoadCell(c.x, c.y) || manager.GetRoadPoleAt(c) != null) continue;
                        if (!manager.CanPlaceAt(pole, c, out _)) continue;
                        if (Place("power_pole", c.x, c.y, null) != null && power.IsBuildingPowered(b)) return;
                    }
        }
    }
}
