using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using InfraTown.Building;
using InfraTown.Core;
using InfraTown.Economy;
using InfraTown.Grid;
using InfraTown.Population;
using InfraTown.Save;
using InfraTown.TimeSystem;

namespace InfraTown.Tests
{
    /// <summary>
    /// 일괄 철거 (사용자 기획 2026-12-03): 철거 모드 → 클릭(선택/해제)·드래그(사각형 안 전부) → 확인하면 한 번에 철거.
    /// 건물마다 TryDemolish와 같음 — 도로·전신주 즉시, 일반 건물 철거 기간, 공사 중 즉시 취소·환불 없음, 철거 중인 건물은 못 고름.
    /// 실제 그리드 입력(BeginDrag/UpdateDrag/EndDrag)으로 확인한다.
    /// </summary>
    public class BulkDemolitionTests
    {
        private TestWorld _world;
        private TimeManager _time;
        private BuildingManager _manager;
        private GameLoopManager _loop;
        private EconomyManager _economy;
        private GameOutcomeManager _outcome;
        private LightweightGridManager _grid;
        private BulkDemolitionManager _bulk;
        private GameObject _prefab;
        private BuildingData _house, _road, _pole, _store;
        private readonly List<string> _events = new List<string>();

        [SetUp]
        public void SetUp()
        {
            BuildingManager.SkipDurationsForAutomatedTests = false;
            _world = new TestWorld();
            _time = _world.CreateManager<TimeManager>();
            _world.CreateManager<PopulationManager>();
            _economy = _world.CreateManager<EconomyManager>();
            _economy.ApplySaveState(new EconomySaveState { money = 1_000_000, requestedSubsidy = 15000 });
            _outcome = _world.CreateManager<GameOutcomeManager>();
            _grid = _world.CreateManager<LightweightGridManager>();
            _manager = _world.CreateManager<BuildingManager>(callStart: true);
            _manager.RequireRoadAccess = false;
            _loop = _world.CreateManager<GameLoopManager>(callStart: true);
            _bulk = _world.CreateManager<BulkDemolitionManager>(callStart: true);
            TestWorld.Invoke(_bulk, "OnEnable"); // 에디트 모드라 자동으로 안 불림 (건물 사라짐·단계 바뀜 구독)
            _prefab = GameObject.CreatePrimitive(PrimitiveType.Cube);

            _house = Data(BuildingType.Housing, "house", BuildingSizeType.Small, build: 2, demolish: 1, capacity: 10);
            _road = Data(BuildingType.Infrastructure, "road", BuildingSizeType.Small, build: 0, demolish: 0);
            _pole = Data(BuildingType.Infrastructure, "power_pole", BuildingSizeType.Small, build: 0, demolish: 0);
            _pole.isPowerPole = true;
            _pole.powerSupplyRadius = 3;
            _store = Data(BuildingType.Facility, "convenience_store", BuildingSizeType.Medium, build: 4, demolish: 2);

            _events.Clear();
            _bulk.OnModeChanged += on => _events.Add(on ? "on" : "off");
            _bulk.OnBulkDemolished += (done, failed) => _events.Add($"demolished {done}/{failed}");
        }

        [TearDown]
        public void TearDown()
        {
            TestWorld.Invoke(_bulk, "OnDisable");
            _manager.CancelBuildingMode();
            foreach (var b in Object.FindObjectsOfType<BuildingInstance>()) Object.DestroyImmediate(b.gameObject);
            Object.DestroyImmediate(_prefab);
            TestWorld.Invoke(_bulk, "OnDestroy");
            _world.Dispose();
            BuildingManager.SkipDurationsForAutomatedTests = false;
        }

        private BuildingData Data(BuildingType category, string id, BuildingSizeType size, int build, int demolish, int capacity = 0)
        {
            var d = _world.CreateData(category, id: id, name: id, size: size, capacity: capacity, construction: 100);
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
            return data.isPowerPole ? _manager.GetRoadPoleAt(new Vector2Int(x, y)) ?? _manager.GetBuildingAt(new Vector2Int(x, y))
                                    : _manager.GetOccupantAt(new Vector2Int(x, y));
        }

        /// <summary>완공된 건물 (공사 기간을 건너뜀)</summary>
        private BuildingInstance Built(BuildingData data, int x, int y)
        {
            var b = Place(data, x, y);
            b.SetOperating();
            return b;
        }

        private void Week(int n = 1)
        {
            for (int i = 0; i < n; i++) TestWorld.Invoke(_time, "AdvanceOneWeek");
        }

        /// <summary>실제 마우스처럼: 그 칸에서 누르고 → 끝 칸까지 끌고 → 뗌</summary>
        private void Drag(int x0, int y0, int x1, int y1)
        {
            _grid.BeginDrag(new Vector2Int(x0, y0));
            _grid.UpdateDrag(new Vector2Int(x1, y1));
            _grid.EndDrag();
        }

        private void Click(int x, int y) => Drag(x, y, x, y);

        // ─── 모드 ───

        [Test]
        public void 철거_모드에_들어가고_나간다()
        {
            Assert.IsFalse(BulkDemolitionManager.IsActiveNow);
            Assert.IsTrue(_bulk.Enter());
            Assert.IsTrue(_bulk.IsActive);
            Assert.IsTrue(BulkDemolitionManager.IsActiveNow);
            Assert.IsTrue(_bulk.Enter(), "이미 켜져 있으면 그대로 true");
            _bulk.Exit();
            Assert.IsFalse(_bulk.IsActive);
            _bulk.Toggle();
            Assert.IsTrue(_bulk.IsActive, "버튼: 꺼져 있으면 켬");
            _bulk.Toggle();
            Assert.IsFalse(_bulk.IsActive, "버튼: 켜져 있으면 끔");
            CollectionAssert.AreEqual(new[] { "on", "off", "on", "off" }, _events);
        }

        [Test]
        public void 철거_모드에_들어가면_건설_모드가_꺼지고_건설_모드로_바꾸면_철거_모드가_꺼진다()
        {
            _manager.SelectBuildingToBuild(_house);
            Assert.IsTrue(_manager.IsBuildMode);
            Assert.IsTrue(_bulk.Enter());
            Assert.IsFalse(_manager.IsBuildMode, "철거 모드 → 건설 모드 끝");

            var house = Built(_house, 2, 2);
            Assert.IsTrue(_bulk.Enter());
            Click(2, 2);
            Assert.AreEqual(1, _bulk.SelectedCount);
            _manager.SelectBuildingToBuild(_road);
            Assert.IsFalse(_bulk.IsActive, "건설 모드 → 철거 모드 끝");
            Assert.AreEqual(0, _bulk.SelectedCount, "고른 것도 해제");
            Assert.IsFalse(house.IsSelectedForDemolition);
        }

        [Test]
        public void 철거_모드가_아니면_클릭해도_고르지_않는다()
        {
            Built(_house, 2, 2);
            Click(2, 2);
            Assert.AreEqual(0, _bulk.SelectedCount);
        }

        // ─── 선택 ───

        [Test]
        public void 클릭하면_고르고_다시_클릭하면_해제된다()
        {
            var house = Built(_house, 2, 2);
            var store = Built(_store, 6, 6); // 2x2 — 아무 칸이나 눌러도 같은 건물
            _bulk.Enter();

            Click(2, 2);
            Click(7, 7);
            Assert.AreEqual(2, _bulk.SelectedCount);
            CollectionAssert.AreEqual(new[] { house, store }, _bulk.Selected.ToArray());
            Assert.IsTrue(house.IsSelectedForDemolition);
            Assert.IsTrue(house.IsShowingPhaseTint, "고른 건물은 색으로 표시");

            Click(6, 7);
            Assert.AreEqual(1, _bulk.SelectedCount, "같은 건물 다른 칸을 눌러도 해제");
            Assert.IsFalse(store.IsSelectedForDemolition);
            Assert.IsFalse(store.IsShowingPhaseTint, "해제하면 색도 원래대로");

            Click(20, 20);
            Assert.AreEqual(1, _bulk.SelectedCount, "빈 칸은 아무 일 없음");
        }

        [Test]
        public void 끌면_사각형_안의_건물을_전부_고르고_전부_골라져_있으면_해제한다()
        {
            var a = Built(_house, 2, 2);
            var b = Built(_house, 3, 2);
            var store = Built(_store, 4, 3); // (4..5, 3..4) — 사각형에 한 칸만 걸쳐도 고름
            var outside = Built(_house, 8, 8);
            _bulk.Enter();

            Drag(2, 2, 4, 3);
            Assert.AreEqual(3, _bulk.SelectedCount);
            CollectionAssert.AreEquivalent(new[] { a, b, store }, _bulk.Selected.ToArray());
            Assert.IsFalse(outside.IsSelectedForDemolition);

            Drag(4, 3, 2, 2);
            Assert.AreEqual(0, _bulk.SelectedCount, "같은 범위를 다시 끌면 전부 해제");

            Click(2, 2);
            Drag(2, 2, 3, 2);
            CollectionAssert.AreEquivalent(new[] { a, b }, _bulk.Selected.ToArray(), "일부만 골라져 있으면 나머지를 더 고름");
        }

        [Test]
        public void 끌면_도로와_그_위_전신주를_모두_고른다()
        {
            var road1 = Built(_road, 2, 5);
            var road2 = Built(_road, 3, 5);
            var pole = Place(_pole, 2, 5);
            Assert.AreSame(pole, _manager.GetRoadPoleAt(new Vector2Int(2, 5)), "도로 위 전신주");
            _bulk.Enter();

            Click(2, 5);
            CollectionAssert.AreEqual(new[] { pole }, _bulk.Selected.ToArray(), "클릭은 위에 선 전신주");
            Click(2, 5);

            Drag(2, 5, 3, 5);
            CollectionAssert.AreEquivalent(new[] { pole, road1, road2 }, _bulk.Selected.ToArray());
        }

        [Test]
        public void 이미_철거_중인_건물은_고를_수_없다()
        {
            var house = Built(_house, 2, 2);
            Assert.IsTrue(house.TryDemolish());
            Assert.IsTrue(house.IsDemolishing);
            _bulk.Enter();
            Click(2, 2);
            Drag(1, 1, 3, 3);
            Assert.AreEqual(0, _bulk.SelectedCount);
        }

        [Test]
        public void 고른_건물이_다른_경로로_사라지거나_철거되면_선택에서_빠진다()
        {
            var a = Built(_house, 2, 2);
            var b = Built(_house, 4, 2);
            _bulk.Enter();
            Click(2, 2);
            Click(4, 2);
            a.DestroyBuilding();
            Assert.AreEqual(1, _bulk.SelectedCount, "사라진 건물");
            Assert.IsTrue(b.TryDemolish());
            Assert.AreEqual(0, _bulk.SelectedCount, "정보창 등으로 철거가 시작된 건물");
        }

        // ─── 철거 ───

        [Test]
        public void 확인하면_고른_건물이_한_번에_철거된다()
        {
            var house = Built(_house, 2, 2);         // 철거 1주
            var store = Built(_store, 6, 6);         // 철거 2주
            var road = Built(_road, 2, 4);           // 즉시
            var building = Place(_house, 10, 10);    // 공사 중 → 즉시 취소·환불 없음
            Assert.IsTrue(building.IsUnderConstruction);
            int money = _economy.CurrentMoney;
            _bulk.Enter();
            Drag(2, 2, 2, 4);
            Click(6, 6);
            Click(10, 10);
            Assert.AreEqual(4, _bulk.SelectedCount);
            Assert.AreEqual(1, _bulk.SelectedUnderConstructionCount);

            Assert.AreEqual(4, _bulk.ConfirmDemolition());
            Assert.IsTrue(house.IsDemolishing);
            Assert.IsTrue(store.IsDemolishing);
            Assert.IsTrue(road == null, "도로는 즉시");
            Assert.IsTrue(building == null, "공사 중은 즉시 취소");
            Assert.AreEqual(money, _economy.CurrentMoney, "환불 없음");
            Assert.IsFalse(house.IsSelectedForDemolition, "선택 표시는 지우고 철거 색으로");
            Assert.IsTrue(house.IsShowingPhaseTint);
            Assert.IsFalse(_bulk.IsActive, "철거하면 모드 끝");
            Assert.AreEqual(0, _bulk.SelectedCount);
            Assert.Contains("demolished 4/0", _events);
            Assert.IsFalse(_loop.OperationalBuildings.Contains(house), "철거 시작 즉시 기능 정지");

            Week();
            Assert.IsTrue(house == null, "1주 뒤 주택 철거 끝");
            Assert.IsFalse(store == null);
            Week();
            Assert.IsTrue(store == null, "2주 뒤 편의점 철거 끝");
            Assert.IsNull(_manager.GetBuildingAt(new Vector2Int(6, 6)));
        }

        [Test]
        public void 아무것도_안_골랐으면_철거하지_않고_모드는_그대로()
        {
            _bulk.Enter();
            Assert.AreEqual(0, _bulk.ConfirmDemolition());
            Assert.IsTrue(_bulk.IsActive);
            Assert.AreEqual(BulkDemolitionManager.EmptySelectionError, _bulk.LastError);
        }

        [Test]
        public void 나가면_고른_것은_철거하지_않는다()
        {
            var house = Built(_house, 2, 2);
            _bulk.Enter();
            Click(2, 2);
            _bulk.Exit();
            Assert.IsTrue(house.IsOperational);
            Assert.IsFalse(house.IsSelectedForDemolition);
            Assert.IsFalse(house.IsShowingPhaseTint);
        }

        [Test]
        public void 게임_오버면_들어갈_수_없고_철거도_안_된다()
        {
            var house = Built(_house, 2, 2);
            _bulk.Enter();
            Click(2, 2);
            _outcome.ApplySaveState(new OutcomeSaveState { result = (int)GameResult.Defeat });
            Assert.AreEqual(0, _bulk.ConfirmDemolition());
            Assert.IsTrue(house.IsOperational);
            Assert.AreEqual(BulkDemolitionManager.GameOverError, _bulk.LastError);

            TestWorld.Invoke(_bulk, "Update");
            Assert.IsFalse(_bulk.IsActive, "게임 오버가 되면 모드에서 나감");
            Assert.IsFalse(_bulk.Enter());
            Assert.AreEqual(BulkDemolitionManager.GameOverError, _bulk.LastError);
        }
    }
}
