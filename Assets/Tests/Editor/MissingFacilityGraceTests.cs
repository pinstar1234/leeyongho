using System.Collections.Generic;
using NUnit.Framework;
using InfraTown.Building;
using InfraTown.Core;
using InfraTown.Satisfaction;
using InfraTown.Services;

namespace InfraTown.Tests
{
    /// <summary>필수 시설 미설치 감점 유예 (자체 QA 2026-12-16): 해금 뒤 N주는 없어도 감점을 쌓지 않고, 그 뒤부터 쌓임. 저장·불러오기로 주 수 유지</summary>
    public class MissingFacilityGraceTests
    {
        private TestWorld _world;
        private ServiceAccessibilityManager _service;
        private SatisfactionManager _sat;
        private readonly List<BuildingInstance> _buildings = new List<BuildingInstance>();

        [SetUp]
        public void SetUp()
        {
            _world = new TestWorld();
            var manager = _world.CreateManager<BuildingManager>();
            _service = _world.CreateManager<ServiceAccessibilityManager>();
            _sat = _world.CreateManager<SatisfactionManager>();
            TestWorld.SetField(_sat, "missingPenaltyGraceWeeks", 4);
            var school = _world.CreateData(BuildingType.Essential, id: "school", name: "학교");
            TestWorld.SetField(manager, "buildingDatabase", new List<BuildingData> { school });
            _buildings.Clear();
            _buildings.Add(_world.CreateBuilding(_world.CreateData(BuildingType.Housing, capacity: 10), 0, 0));
            Refresh();
        }

        [TearDown] public void TearDown() => _world.Dispose();

        private void Refresh()
        {
            _service.RecalculateServiceMetrics(_buildings);
            _sat.RecalculateSatisfaction(_buildings);
        }

        private void Weeks(int n)
        {
            for (int i = 0; i < n; i++) { _sat.ProcessWeeklyMissingFacilityPenalty(); Refresh(); }
        }

        [Test]
        public void 해금_뒤_유예_주에는_감점이_없고_그_다음_주부터_쌓인다()
        {
            Weeks(4);
            Assert.AreEqual(0f, _sat.GetMissingFacilityPenalty(ServiceType.School), "유예 4주");
            Assert.AreEqual(4, _sat.GetMissingWeeks(ServiceType.School));
            Weeks(1);
            Assert.Greater(_sat.GetMissingFacilityPenalty(ServiceType.School), 0f, "5주째부터 감점");
        }

        [Test]
        public void 유예_중인_주_수도_저장되고_불러와진다()
        {
            Weeks(3);
            var state = _sat.GetSaveState();
            _sat.ApplySaveState(new InfraTown.Save.SatisfactionSaveState());
            Assert.AreEqual(0, _sat.GetMissingWeeks(ServiceType.School));
            _sat.ApplySaveState(state);
            Assert.AreEqual(3, _sat.GetMissingWeeks(ServiceType.School));
            Weeks(1);
            Assert.AreEqual(0f, _sat.GetMissingFacilityPenalty(ServiceType.School), "4주째까지 유예");
            Weeks(1);
            Assert.Greater(_sat.GetMissingFacilityPenalty(ServiceType.School), 0f);
        }
    }
}
