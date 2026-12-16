using System.Collections.Generic;
using NUnit.Framework;
using InfraTown.Building;
using InfraTown.Economy;
using InfraTown.Gas;
using InfraTown.Population;
using InfraTown.Power;

namespace InfraTown.Tests
{
    /// <summary>
    /// 전력·가스 월 구매량 최대치가 지원금처럼 인구에 비례해 늘어나는지 (사용자 기획 2026-12-16):
    /// 최대치 = 200 + 인구 × 1명당 값(전력 1.5kW, 가스 0.5 — 임시값), 10 단위로 내림.
    /// </summary>
    public class PurchaseCapTests
    {
        private TestWorld _world;
        private PopulationManager _population;
        private PowerManager _power;
        private GasManager _gas;

        [SetUp]
        public void SetUp()
        {
            _world = new TestWorld();
            _world.CreateManager<EconomyManager>();
            _population = _world.CreateManager<PopulationManager>();
            _power = _world.CreateManager<PowerManager>();
            _gas = _world.CreateManager<GasManager>();
            // TestWorld가 기존 테스트용으로 올려 둔 기본값을 실제 기본값(200)으로
            TestWorld.SetField(_power, "basePurchasablePower", 200);
            TestWorld.SetField(_gas, "basePurchasableGas", 200);
            TestWorld.Invoke(_power, "Start");
            TestWorld.Invoke(_gas, "Start");
            _population.RecalculateCapacity(new List<BuildingInstance>
            {
                _world.CreateBuilding(_world.CreateData(BuildingType.Housing, capacity: 5000), 0, 0)
            });
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        [Test]
        public void 인구가_없으면_최대치는_200()
        {
            Assert.AreEqual(200, _power.MaxPurchasablePower);
            Assert.AreEqual(200, _gas.MaxPurchasableGas);
        }

        [Test]
        public void 인구가_늘면_최대치가_늘어난다()
        {
            _population.AddPopulation(50);
            Assert.AreEqual(270, _power.MaxPurchasablePower, "200 + 50 × 1.5 = 275 → 10 단위 내림 270");
            Assert.AreEqual(220, _gas.MaxPurchasableGas, "200 + 50 × 0.5 = 225 → 220");

            _population.AddPopulation(1150); // 1,200명
            Assert.AreEqual(2000, _power.MaxPurchasablePower);
            Assert.AreEqual(800, _gas.MaxPurchasableGas);
        }

        [Test]
        public void 최대치를_넘는_구매량은_최대치로_맞춘다()
        {
            _population.AddPopulation(100); // 전력 350, 가스 250
            _power.SetTargetPurchasedPower(99999);
            _gas.SetTargetPurchasedGas(99999);
            Assert.AreEqual(350, _power.TargetPurchasedPower);
            Assert.AreEqual(250, _gas.TargetPurchasedGas);
        }

        [Test]
        public void 인구가_줄면_구매량이_깎였다가_다시_늘면_정한_값으로_돌아온다()
        {
            _population.AddPopulation(400); // 전력 800
            _power.SetTargetPurchasedPower(600);
            _gas.SetTargetPurchasedGas(350); // 가스 400

            _population.AddPopulation(-300); // 100명: 전력 350, 가스 250
            Assert.AreEqual(350, _power.TargetPurchasedPower);
            Assert.AreEqual(250, _gas.TargetPurchasedGas);

            _population.AddPopulation(300);
            Assert.AreEqual(600, _power.TargetPurchasedPower);
            Assert.AreEqual(350, _gas.TargetPurchasedGas);
        }

        [Test]
        public void 최대치에_두면_인구가_늘때_따라간다()
        {
            _power.SetTargetPurchasedPower(_power.MaxPurchasablePower);
            _gas.SetTargetPurchasedGas(_gas.MaxPurchasableGas);
            Assert.IsTrue(_power.IsTargetFollowingMax);

            _population.AddPopulation(200); // 전력 500, 가스 300
            Assert.AreEqual(500, _power.TargetPurchasedPower);
            Assert.AreEqual(300, _gas.TargetPurchasedGas);
        }

        [Test]
        public void 최대치가_바뀌면_슬라이더가_다시_그리도록_알린다()
        {
            int powerEvents = 0, gasEvents = 0;
            _power.OnPowerDataChanged += (u, a) => powerEvents++;
            _gas.OnGasDataChanged += (u, a) => gasEvents++;
            _population.AddPopulation(20); // 최대치 230 / 210
            Assert.Greater(powerEvents, 0);
            Assert.Greater(gasEvents, 0);
        }

        [Test]
        public void 저장하고_불러오면_정한_값과_따라가기가_유지된다()
        {
            _population.AddPopulation(400);
            _power.SetTargetPurchasedPower(600);
            _gas.SetTargetPurchasedGas(_gas.MaxPurchasableGas);
            var p = _power.GetSaveState();
            var g = _gas.GetSaveState();

            _power.SetTargetPurchasedPower(100);
            _gas.SetTargetPurchasedGas(100);
            _power.ApplySaveState(p);
            _gas.ApplySaveState(g);
            Assert.AreEqual(600, _power.TargetPurchasedPower);
            Assert.AreEqual(600, _power.DesiredPurchasedPower);
            Assert.IsTrue(_gas.IsTargetFollowingMax);

            _population.AddPopulation(200);
            Assert.AreEqual(_gas.MaxPurchasableGas, _gas.TargetPurchasedGas);
        }
    }
}
