using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using InfraTown.Building;
using InfraTown.Core;
using InfraTown.Economy;
using InfraTown.Population;
using InfraTown.Save;
using InfraTown.TimeSystem;

namespace InfraTown.Tests
{
    /// <summary>
    /// 공사·철거 기간 (사용자 기획 2026-12-03, 기획서 3장): 건물 데이터의 constructionWeeks/demolitionWeeks만큼 주가 지나야 완공·철거.
    /// 공사·철거 중에는 운영 안 함(수용 인구·전기·시설·유지비), 칸은 차지. 공사 중 철거는 즉시 취소·환불 없음.
    /// 인프라·튜토리얼 중은 즉시. 필수 시설 중형·대형 공사 중에는 배드엔딩 타이머 유예.
    /// </summary>
    public class BuildDurationTests
    {
        private TestWorld _world;
        private TimeManager _time;
        private BuildingManager _manager;
        private GameLoopManager _loop;
        private PopulationManager _population;
        private EconomyManager _economy;
        private GameOutcomeManager _outcome;
        private GameObject _prefab;
        private BuildingData _house, _road, _hospital, _store;
        private readonly List<string> _completed = new List<string>();

        [SetUp]
        public void SetUp()
        {
            BuildingManager.SkipDurationsForAutomatedTests = false;
            _world = new TestWorld();
            _time = _world.CreateManager<TimeManager>();
            _population = _world.CreateManager<PopulationManager>();
            _economy = _world.CreateManager<EconomyManager>();
            _economy.ApplySaveState(new EconomySaveState { money = 1_000_000, requestedSubsidy = 15000 });
            _outcome = _world.CreateManager<GameOutcomeManager>();
            _manager = _world.CreateManager<BuildingManager>(callStart: true);
            _manager.RequireRoadAccess = false;
            _loop = _world.CreateManager<GameLoopManager>(callStart: true); // 주간 틱 구독
            _prefab = GameObject.CreatePrimitive(PrimitiveType.Cube);

            _house = Data(BuildingType.Housing, "house", BuildingSizeType.Small, build: 2, demolish: 1, capacity: 10, maintenance: 10);
            _road = Data(BuildingType.Infrastructure, "road", BuildingSizeType.Small, build: 0, demolish: 0);
            _hospital = Data(BuildingType.Essential, "hospital", BuildingSizeType.Large, build: 8, demolish: 3, maintenance: 100);
            _store = Data(BuildingType.Facility, "convenience_store", BuildingSizeType.Medium, build: 4, demolish: 2);

            _completed.Clear();
            BuildingInstance.OnConstructionCompleted += OnCompleted;
        }

        [TearDown]
        public void TearDown()
        {
            BuildingInstance.OnConstructionCompleted -= OnCompleted;
            _manager.CancelBuildingMode();
            foreach (var b in Object.FindObjectsOfType<BuildingInstance>()) Object.DestroyImmediate(b.gameObject);
            Object.DestroyImmediate(_prefab);
            _world.Dispose();
            BuildingManager.SkipDurationsForAutomatedTests = false;
        }

        private void OnCompleted(BuildingInstance b) => _completed.Add(b.Data.buildingID);

        private BuildingData Data(BuildingType category, string id, BuildingSizeType size, int build, int demolish, int capacity = 0, int maintenance = 0)
        {
            var d = _world.CreateData(category, id: id, name: id, size: size, capacity: capacity, maintenance: maintenance, construction: 100);
            d.buildingPrefab = _prefab;
            d.constructionWeeks = build;
            d.demolitionWeeks = demolish;
            return d;
        }

        private BuildingInstance Place(BuildingData data, int x, int y)
        {
            _manager.SelectBuildingToBuild(data);
            _manager.TryPlaceArea(new Vector2Int(x, y), new Vector2Int(x, y));
            _manager.CancelBuildingMode();
            return _manager.GetBuildingAt(new Vector2Int(x, y));
        }

        /// <summary>실제 시간처럼 한 주 (TimeManager → GameLoopManager 주간 틱)</summary>
        private void Week(int n = 1)
        {
            for (int i = 0; i < n; i++) TestWorld.Invoke(_time, "AdvanceOneWeek");
        }

        // ─── 공사 ───

        [Test]
        public void 공사_기간이_지나야_완공되고_그동안은_수용_인구에_들어가지_않는다()
        {
            var house = Place(_house, 2, 2);
            Assert.IsTrue(house.IsUnderConstruction);
            Assert.AreEqual(2, house.WeeksRemaining);
            Assert.AreEqual(0, _population.MaxPopulationCapacity, "공사 중에는 운영 안 함");
            Assert.IsEmpty(_completed);
            Assert.AreSame(house, _manager.GetBuildingAt(new Vector2Int(2, 2)), "칸은 차지");

            Week();
            Assert.AreEqual(1, house.WeeksRemaining);
            Assert.AreEqual(0.5f, house.PhaseProgress, 0.001f);
            Assert.AreEqual(0, _population.MaxPopulationCapacity);

            Week();
            Assert.IsTrue(house.IsOperational, "2주 뒤 완공");
            Assert.AreEqual(10, _population.MaxPopulationCapacity);
            CollectionAssert.AreEqual(new[] { "house" }, _completed, "완공 알림은 완공 때 한 번");
        }

        [Test]
        public void 인프라는_바로_완공된다()
        {
            var road = Place(_road, 3, 3);
            Assert.IsTrue(road.IsOperational);
            CollectionAssert.AreEqual(new[] { "road" }, _completed);
        }

        [Test]
        public void 크기별_공사_기간_데이터대로()
        {
            Assert.AreEqual(2, Place(_house, 2, 2).WeeksRemaining);
            Assert.AreEqual(4, Place(_store, 5, 5).WeeksRemaining);
            Assert.AreEqual(8, Place(_hospital, 10, 10).WeeksRemaining);
        }

        [Test]
        public void 공사_중과_철거_중에는_유지비가_없다()
        {
            var house = Place(_house, 2, 2);
            Assert.AreEqual(0, _loop.GetTotalMaintenanceCost(), "공사 중");
            Week(2);
            Assert.AreEqual(10, _loop.GetTotalMaintenanceCost(), "운영 중");
            Assert.IsTrue(house.TryDemolish());
            Assert.IsTrue(house.IsDemolishing);
            Assert.AreEqual(0, _loop.GetTotalMaintenanceCost(), "철거 중");
        }

        [Test]
        public void 공사_중_색_표시가_있고_완공되면_사라진다()
        {
            var house = Place(_house, 2, 2);
            Assert.IsTrue(house.IsShowingPhaseTint);
            Week(2);
            Assert.IsFalse(house.IsShowingPhaseTint);
        }

        // ─── 철거 ───

        [Test]
        public void 철거를_시작하면_바로_기능이_멈추고_칸은_끝날_때까지_차지한다()
        {
            var house = Place(_house, 2, 2);
            Week(2);
            Assert.AreEqual(10, _population.MaxPopulationCapacity);
            int demolishStarted = 0;
            _manager.OnDemolitionStarted += b => demolishStarted++;

            Assert.IsTrue(house.TryDemolish());
            Assert.IsTrue(house.IsDemolishing);
            Assert.AreEqual(1, house.WeeksRemaining);
            Assert.AreEqual(1, demolishStarted);
            Assert.AreEqual(0, _population.MaxPopulationCapacity, "철거를 시작하면 바로 수용 인구에서 빠짐");
            Assert.AreSame(house, _manager.GetBuildingAt(new Vector2Int(2, 2)), "칸은 아직 차지");
            Assert.IsTrue(house.IsShowingPhaseTint);

            Assert.IsTrue(house.TryDemolish(), "철거 중 다시 눌러도 그대로");
            Assert.AreEqual(1, house.WeeksRemaining);

            Week();
            Assert.IsNull(_manager.GetBuildingAt(new Vector2Int(2, 2)), "1주 뒤 철거 끝 → 칸 비움");
        }

        [Test]
        public void 공사_중에_철거하면_즉시_취소되고_환불은_없다()
        {
            int before = _economy.CurrentMoney;
            var hospital = Place(_hospital, 10, 10);
            int afterBuild = _economy.CurrentMoney;
            Assert.Less(afterBuild, before);

            Assert.IsTrue(hospital.TryDemolish());
            Assert.IsNull(_manager.GetBuildingAt(new Vector2Int(10, 10)), "철거 기간 없이 바로 사라짐");
            Assert.AreEqual(afterBuild, _economy.CurrentMoney, "환불 없음");
            Assert.IsEmpty(_completed);
        }

        [Test]
        public void 인프라는_바로_철거된다()
        {
            var road = Place(_road, 3, 3);
            Assert.IsTrue(road.TryDemolish());
            Assert.IsNull(_manager.GetBuildingAt(new Vector2Int(3, 3)));
        }

        // ─── 배드엔딩 유예 (기획서 3장 '개선 기대감') ───

        [Test]
        public void 필수_시설_중형_대형_공사_중에는_배드엔딩_타이머_유예()
        {
            var hospital = Place(_hospital, 10, 10);
            Assert.IsTrue(_outcome.IsDefeatGraceActive);
            Week(8);
            Assert.IsTrue(hospital.IsOperational);
            Assert.IsFalse(_outcome.IsDefeatGraceActive, "완공되면 유예 끝");
        }

        [Test]
        public void 필수_시설이_아니거나_소형이면_유예_없음()
        {
            Place(_store, 5, 5);
            Place(_house, 2, 2);
            Assert.IsFalse(_outcome.IsDefeatGraceActive);
        }

        [Test]
        public void 공사_중에_취소하면_유예도_끝난다()
        {
            var hospital = Place(_hospital, 10, 10);
            hospital.TryDemolish();
            Assert.IsFalse(_outcome.IsDefeatGraceActive);
        }

        // ─── 즉시인 경우 ───

        [Test]
        public void 기간을_끄거나_자동_테스트면_바로_완공()
        {
            _manager.UseBuildDurations = false;
            Assert.IsTrue(Place(_house, 2, 2).IsOperational);
            _manager.UseBuildDurations = true;
            BuildingManager.SkipDurationsForAutomatedTests = true;
            Assert.IsTrue(Place(_house, 4, 4).IsOperational);
        }

        [Test]
        public void 튜토리얼_중에는_공사와_철거가_바로_끝난다()
        {
            var tutorial = _world.CreateManager<InfraTown.EventSystem.TutorialDialogues>();
            tutorial.BeginTutorial();
            Assert.IsTrue(tutorial.IsActive);
            Assert.AreEqual(0, _manager.GetConstructionWeeks(_house));
            Assert.AreEqual(0, _manager.GetDemolitionWeeks(_house));
            tutorial.SkipTutorial();
            Assert.AreEqual(2, _manager.GetConstructionWeeks(_house), "튜토리얼이 끝나면 기간 적용");
            TestWorld.Invoke(tutorial, "OnDestroy");
        }

        // ─── 세이브 ───

        [Test]
        public void 공사_중_철거_중_상태와_남은_주가_저장되고_되살아난다()
        {
            TestWorld.SetField(_manager, "buildingDatabase", new List<BuildingData> { _house, _hospital, _road });
            var hospital = Place(_hospital, 10, 10);
            Week(3);
            var house = Place(_house, 2, 2);
            Week(2);
            house.TryDemolish(); // 철거 1주 남음
            var data = SaveSystem.CaptureCurrentGame();

            var h = data.buildings.Single(b => b.buildingID == "hospital");
            Assert.AreEqual((int)BuildingPhase.UnderConstruction, h.phase);
            Assert.AreEqual(3, h.weeksRemaining, "8주 중 5주 지남");
            Assert.AreEqual(8, h.phaseTotalWeeks);
            var d = data.buildings.Single(b => b.buildingID == "house");
            Assert.AreEqual((int)BuildingPhase.Demolishing, d.phase);
            Assert.AreEqual(1, d.weeksRemaining);

            // 다른 자리에 되살려 확인 (SaveSystem.RestoreBuildings와 같은 처리)
            Object.DestroyImmediate(hospital.gameObject);
            Object.DestroyImmediate(house.gameObject);
            var r1 = _manager.RestoreBuilding(_hospital, new Vector2Int(20, 20), 0f);
            r1.BeginConstruction(h.weeksRemaining, h.phaseTotalWeeks);
            Assert.IsTrue(r1.IsUnderConstruction);
            Assert.AreEqual(3, r1.WeeksRemaining);
            Assert.AreEqual(5f / 8f, r1.PhaseProgress, 0.001f);
            Assert.IsTrue(_outcome.IsDefeatGraceActive);
        }

        [Test]
        public void 불러오기는_저장된_공사_상태를_적용한다()
        {
            TestWorld.SetField(_manager, "buildingDatabase", new List<BuildingData> { _house, _hospital, _road });
            var data = SaveSystem.CaptureCurrentGame();
            data.buildings.Add(new BuildingSaveState { buildingID = "hospital", x = 30, y = 30, phase = (int)BuildingPhase.UnderConstruction, weeksRemaining = 2, phaseTotalWeeks = 8 });
            data.buildings.Add(new BuildingSaveState { buildingID = "house", x = 40, y = 30, phase = (int)BuildingPhase.Demolishing, weeksRemaining = 1, phaseTotalWeeks = 1 });
            data.buildings.Add(new BuildingSaveState { buildingID = "road", x = 41, y = 30 }); // 예전 파일처럼 phase 없음 = 운영

            Assert.IsTrue(SaveSystem.ApplySaveData(data), SaveSystem.LastError);
            var hospital = _manager.GetBuildingAt(new Vector2Int(30, 30));
            Assert.IsTrue(hospital.IsUnderConstruction);
            Assert.AreEqual(2, hospital.WeeksRemaining);
            Assert.IsTrue(_manager.GetBuildingAt(new Vector2Int(40, 30)).IsDemolishing);
            Assert.IsTrue(_manager.GetBuildingAt(new Vector2Int(41, 30)).IsOperational);
            Assert.AreEqual(0, _population.MaxPopulationCapacity, "철거 중인 집은 수용 인구 0");

            Week(2);
            Assert.IsTrue(hospital.IsOperational);
            Assert.IsNull(_manager.GetBuildingAt(new Vector2Int(40, 30)));
        }
    }
}
