using System.Collections.Generic;
using NUnit.Framework;
using InfraTown.Building;
using InfraTown.Core;
using InfraTown.Economy;
using InfraTown.Gas;
using InfraTown.Population;
using InfraTown.Power;
using InfraTown.Satisfaction;

namespace InfraTown.Tests
{
    /// <summary>
    /// 2026-12-16 밸런스 조정 (성향별 50회 측정 뒤 사용자 결정): 지원금 5,000 + 인구 × 12(2차), 신청액 최대치 따라가기, 꺼진 주택 감점 25, 가스 부족 감점 50,
    /// 패배 위험 = 마을 평균 40 이하, 승리 인구 1,500명. TestWorld는 기존 테스트용으로 예전 값을 넣으므로 여기서 실제 기본값으로 되돌려 확인한다.
    /// </summary>
    public class OutcomeBalanceTests
    {
        private TestWorld _world;

        [SetUp]
        public void SetUp() => _world = new TestWorld();

        [TearDown]
        public void TearDown() => _world.Dispose();

        [Test]
        public void 지원금은_5000원_더하기_인구당_12원()
        {
            var eco = _world.CreateManager<EconomyManager>();
            TestWorld.SetField(eco, "baseSubsidy", 5000);
            TestWorld.SetField(eco, "subsidyPerPerson", 12);
            Assert.AreEqual(5000, eco.GetMaxEligibleSubsidy(0));
            Assert.AreEqual(5600, eco.GetMaxEligibleSubsidy(50));
            Assert.AreEqual(23000, eco.GetMaxEligibleSubsidy(1500));
        }

        [Test]
        public void 새_게임의_신청_지원금은_기본값()
        {
            var go = new UnityEngine.GameObject("eco");
            var eco = go.AddComponent<EconomyManager>(); // TestWorld를 거치지 않아 실제 기본값
            try
            {
                TestWorld.Invoke(eco, "Awake");
                Assert.AreEqual(5000, eco.GetRequestedSubsidy(), "시작 신청액 = 기본값");
                Assert.AreEqual(5000, eco.BaseSubsidy);
                Assert.AreEqual(12, eco.SubsidyPerPerson);
                Assert.IsTrue(eco.IsSubsidyFollowingMax, "새 게임은 신청 지원금이 최대치를 따라감");
                eco.UpdateGovernmentSubsidyLimit(100);
                Assert.AreEqual(6200, eco.GetRequestedSubsidy(), "인구가 늘면 신청액도 최대치로");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void 전기가_안_들어오는_주택은_25점_가스가_없으면_80점_감점_전력은_100명당_15kW()
        {
            _world.CreateManager<EconomyManager>();
            var power = _world.CreateManager<PowerManager>();
            var house = _world.CreateBuilding(_world.CreateData(BuildingType.Housing, capacity: 10), 0, 0);
            power.RecalculatePowerUsage(new List<BuildingInstance> { house });
            Assert.AreEqual(25f, power.GetHousingPowerPenalty(house));

            var pgo = new UnityEngine.GameObject("power-default");
            try { Assert.AreEqual(15f, (float)typeof(PowerManager).GetField("powerPer100Population", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(pgo.AddComponent<PowerManager>())); }
            finally { UnityEngine.Object.DestroyImmediate(pgo); }
            var gas = _world.CreateManager<GasManager>(callStart: true);
            TestWorld.SetField(gas, "gasOutagePenalty", 80f); // TestWorld가 기존 테스트용 50을 넣으므로 실제 기본값으로
            TestWorld.SetField(gas, "currentUsedGas", 100);
            TestWorld.SetField(gas, "currentAvailableGas", 0);
            Assert.AreEqual(80f, gas.GetGasShortageSatisfactionPenalty(), 0.001f);
            TestWorld.SetField(gas, "gasShortageBasePenalty", 20f);
            TestWorld.SetField(gas, "gasBasePenaltyFromPopulation", 0); // 인구 조건 없이 기본 감점 계산만 확인
            TestWorld.SetField(gas, "currentAvailableGas", 90); // 10% 부족 → 20 + 60 × 0.1 = 26
            Assert.AreEqual(26f, gas.GetGasShortageSatisfactionPenalty(), 0.001f);
        }

        [Test]
        public void 승리_인구_기준은_1500명이고_패배_위험은_평균_40_이하()
        {
            var go = new UnityEngine.GameObject("outcome");
            var outcome = go.AddComponent<GameOutcomeManager>(); // 실제 기본값
            try
            {
                Assert.AreEqual(1500, outcome.RequiredPopulation);
                Assert.AreEqual(40f, outcome.DefeatSatisfactionThreshold);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void 평균_만족도_40이면_나쁨_연속_주로_센다()
        {
            var satisfaction = _world.CreateManager<SatisfactionManager>();
            var outcome = _world.CreateManager<GameOutcomeManager>();
            TestWorld.Invoke(satisfaction, "set_CurrentAverageSatisfaction", 40f);
            outcome.ProcessWeek();
            Assert.AreEqual(1, outcome.BadStreakWeeks);
            Assert.IsTrue(outcome.IsInDefeatDanger);

            TestWorld.Invoke(satisfaction, "set_CurrentAverageSatisfaction", 41f);
            outcome.ProcessWeek();
            Assert.AreEqual(1, outcome.BadStreakWeeks, "41은 나쁨이 아니라 늘지 않음 (최근 24주 기준이라 0으로 돌아가지 않음)");
        }

        private static void Week(SatisfactionManager s, GameOutcomeManager o, float sat)
        {
            TestWorld.Invoke(s, "set_CurrentAverageSatisfaction", sat);
            o.ProcessWeek();
        }

        [Test]
        public void 연속이_아니어도_최근_24주_중_나쁨_12주면_패배()
        {
            var satisfaction = _world.CreateManager<SatisfactionManager>();
            var outcome = _world.CreateManager<GameOutcomeManager>();
            Assert.AreEqual(24, outcome.DefeatWindowWeeks);
            Assert.AreEqual(12, outcome.DefeatBadStreakWeeks);
            // 나쁨 3주 · 회복 1주를 반복 — 예전 '12주 연속'이면 지지 않던 흐름
            for (int i = 0; i < 15 && !outcome.HasEnded; i++) Week(satisfaction, outcome, i % 4 == 3 ? 60f : 35f);
            Assert.AreEqual(GameResult.Defeat, outcome.Result, $"나쁨 {outcome.BadStreakWeeks}주");
            Assert.AreEqual(12, outcome.BadStreakWeeks);
        }

        [Test]
        public void 이십사주가_지난_나쁨_주는_빠진다()
        {
            var satisfaction = _world.CreateManager<SatisfactionManager>();
            var outcome = _world.CreateManager<GameOutcomeManager>();
            for (int i = 0; i < 11; i++) Week(satisfaction, outcome, 35f);
            Assert.AreEqual(11, outcome.BadStreakWeeks);
            for (int i = 0; i < 13; i++) Week(satisfaction, outcome, 70f); // 24주 채움
            Assert.AreEqual(11, outcome.BadStreakWeeks, "아직 24주 안");
            Week(satisfaction, outcome, 70f);
            Assert.AreEqual(10, outcome.BadStreakWeeks, "가장 오래된 나쁨 주가 빠짐");
            Week(satisfaction, outcome, 35f);
            Assert.AreEqual(10, outcome.BadStreakWeeks, "새 나쁨 주가 들어오며 또 가장 오래된 나쁨 주가 빠짐");
            Assert.IsFalse(outcome.HasEnded);
        }

        [Test]
        public void 유예_중인_주는_나쁨으로_세지_않는다()
        {
            var satisfaction = _world.CreateManager<SatisfactionManager>();
            var outcome = _world.CreateManager<GameOutcomeManager>();
            for (int i = 0; i < 5; i++) Week(satisfaction, outcome, 35f);
            var source = new object();
            outcome.RequestDefeatGrace(source);
            for (int i = 0; i < 20; i++) Week(satisfaction, outcome, 35f);
            Assert.AreEqual(5, outcome.BadStreakWeeks);
            outcome.ReleaseDefeatGrace(source);
            Week(satisfaction, outcome, 35f);
            Assert.AreEqual(6, outcome.BadStreakWeeks);
        }

        [Test]
        public void 나쁨_기록이_저장되고_불러와진다()
        {
            var satisfaction = _world.CreateManager<SatisfactionManager>();
            var outcome = _world.CreateManager<GameOutcomeManager>();
            Week(satisfaction, outcome, 35f); Week(satisfaction, outcome, 70f); Week(satisfaction, outcome, 35f);
            var saved = outcome.GetSaveState();
            Assert.AreEqual("101", saved.badHistory);
            Assert.AreEqual(2, saved.badStreakWeeks);

            outcome.ApplySaveState(new InfraTown.Save.OutcomeSaveState());
            Assert.AreEqual(0, outcome.BadStreakWeeks);
            outcome.ApplySaveState(saved);
            Assert.AreEqual(2, outcome.BadStreakWeeks);

            // 기록이 없는 예전 저장 파일(12주 연속 방식): 연속 주 수만큼 최근 주를 나쁨으로
            outcome.ApplySaveState(new InfraTown.Save.OutcomeSaveState { badStreakWeeks = 7 });
            Assert.AreEqual(7, outcome.BadStreakWeeks);
            Assert.AreEqual("1111111", outcome.GetSaveState().badHistory);
        }

        [Test]
        public void 배드엔딩이면_가장_많이_깎은_원인으로_한_줄_팁을_만든다()
        {
            var satisfaction = _world.CreateManager<SatisfactionManager>();
            var outcome = _world.CreateManager<GameOutcomeManager>();
            TestWorld.Invoke(satisfaction, "set_LastPenaltyBreakdown", new PenaltyBreakdown { gas = 30f, missingFacilities = 10f });
            for (int i = 0; i < 12 && !outcome.HasEnded; i++) Week(satisfaction, outcome, 35f);
            Assert.AreEqual(GameResult.Defeat, outcome.Result);
            Assert.AreEqual(DefeatCause.GasShortage, outcome.DefeatCause);
            StringAssert.EndsWith("니다.", outcome.DefeatTip, "비서 말투");
            StringAssert.Contains("가스", outcome.DefeatTip);
            Assert.IsFalse(outcome.DefeatTip.Contains("\n"), "한 줄");

            var saved = outcome.GetSaveState();
            outcome.ApplySaveState(new InfraTown.Save.OutcomeSaveState());
            Assert.AreEqual("", outcome.DefeatTip);
            outcome.ApplySaveState(saved);
            Assert.AreEqual(DefeatCause.GasShortage, outcome.DefeatCause);
            StringAssert.Contains("가스", outcome.DefeatTip);
        }

        [Test]
        public void 팁_원인_고르기()
        {
            Assert.AreEqual(DefeatCause.MissingFacilities, DefeatTips.Pick(new PenaltyBreakdown { missingFacilities = 40f, gas = 10f }, false));
            Assert.AreEqual(DefeatCause.Nimby, DefeatTips.Pick(new PenaltyBreakdown { nimby = 15f, power = 5f }, true));
            Assert.AreEqual(DefeatCause.Money, DefeatTips.Pick(new PenaltyBreakdown { power = 25f }, true), "전력이 원인인데 돈이 모자랐으면 돈");
            Assert.AreEqual(DefeatCause.PowerShortage, DefeatTips.Pick(new PenaltyBreakdown { power = 25f }, false));
            Assert.AreEqual(DefeatCause.OverCapacity, DefeatTips.Pick(new PenaltyBreakdown { overCapacity = 20f }, false));
            StringAssert.Contains("소방서, 경찰서가 없어", DefeatTips.GetTip(DefeatCause.MissingFacilities, new[] { InfraTown.Services.ServiceType.FireStation, InfraTown.Services.ServiceType.Police }));
            foreach (DefeatCause c in System.Enum.GetValues(typeof(DefeatCause)))
                StringAssert.EndsWith("니다.", DefeatTips.GetTip(c));
        }

        [Test]
        public void 돈_부족_팁은_무엇이_돈을_먹었는지에_맞춘다()
        {
            // 자체 QA 2026-12-16: 유지비가 지원금보다 큰 마을, 쓰는 양의 2배씩 사는 마을에도 '건설에 다 쓰지 말라'만 나왔음
            Assert.AreEqual(MoneyShortReason.Upkeep, DefeatTips.PickMoneyReason(13000, 12800, 300, 300, 100, 100), "유지비 ≥ 지원금");
            Assert.AreEqual(MoneyShortReason.Overbuying, DefeatTips.PickMoneyReason(5000, 12800, 600, 300, 100, 100), "전력을 2배 삼");
            Assert.AreEqual(MoneyShortReason.Overbuying, DefeatTips.PickMoneyReason(5000, 12800, 300, 300, 200, 100), "가스를 2배 삼");
            Assert.AreEqual(MoneyShortReason.General, DefeatTips.PickMoneyReason(5000, 12800, 330, 300, 110, 100), "넉넉한 정도는 그대로");
            StringAssert.Contains("철거", DefeatTips.GetMoneyTip(MoneyShortReason.Upkeep));
            StringAssert.Contains("구매량", DefeatTips.GetMoneyTip(MoneyShortReason.Overbuying));
            Assert.AreEqual(DefeatTips.GetTip(DefeatCause.Money), DefeatTips.GetMoneyTip(MoneyShortReason.General));
            foreach (MoneyShortReason r in System.Enum.GetValues(typeof(MoneyShortReason)))
                StringAssert.EndsWith("니다.", DefeatTips.GetMoneyTip(r));
        }

        [Test]
        public void 필수_시설_미설치_감점은_주마다_3점_시설당_최대_16점()
        {
            var go = new UnityEngine.GameObject("sat");
            var sat = go.AddComponent<SatisfactionManager>(); // 실제 기본값
            try
            {
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                Assert.AreEqual(3f, (float)typeof(SatisfactionManager).GetField("missingPenaltyPerWeek", flags).GetValue(sat));
                Assert.AreEqual(16f, (float)typeof(SatisfactionManager).GetField("maxMissingPenaltyPerFacility", flags).GetValue(sat));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
    }
}
