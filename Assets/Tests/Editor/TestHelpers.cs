using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using InfraTown.Building;
using InfraTown.Core;
using InfraTown.Economy;
using InfraTown.Population;
using InfraTown.Power;
using InfraTown.Satisfaction;
using InfraTown.Services;
using InfraTown.TimeSystem;

namespace InfraTown.Tests
{
    /// <summary>
    /// EditMode 테스트 공용 도우미.
    /// EditMode에서는 Awake/Start/OnDestroy가 자동 호출되지 않으므로 리플렉션으로 직접 호출하고,
    /// 테스트가 끝나면 생성한 오브젝트와 싱글톤 Instance를 정리한다.
    /// </summary>
    public class TestWorld : IDisposable
    {
        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly Type[] SingletonTypes =
        {
            typeof(GameLoopManager), typeof(EconomyManager), typeof(PopulationManager),
            typeof(PowerManager), typeof(SatisfactionManager), typeof(ServiceAccessibilityManager),
            typeof(TimeManager), typeof(BuildingManager), typeof(GameOutcomeManager), typeof(InfraTown.Gas.GasManager), typeof(SettlementForecaster),
            typeof(InfraTown.EventSystem.DialogueEventManager), typeof(InfraTown.EventSystem.CutsceneManager), typeof(InfraTown.EventSystem.TutorialDialogues),
            typeof(InfraTown.Building.BulkDemolitionManager), typeof(InfraTown.Grid.LightweightGridManager)
        };

        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<ScriptableObject> _assets = new List<ScriptableObject>();
        private readonly float _originalTimeScale;

        public TestWorld()
        {
            _originalTimeScale = Time.timeScale;
            ResetSingletons();
        }

        /// <summary>매니저 생성 + Awake 호출 (callStart=true면 Start도 호출)</summary>
        public T CreateManager<T>(bool callStart = false) where T : MonoBehaviour
        {
            var go = new GameObject(typeof(T).Name);
            _objects.Add(go);
            var comp = go.AddComponent<T>();
            // 전력·가스 구매 최대치는 2026-12-16부터 인구 비례(기본 200 + 인구 × 1명당)라 인구 없는 단위 테스트에선 200이 된다.
            // 구매·정산 계산을 보는 기존 테스트가 예전처럼 2,000까지 쓰도록 기본값만 올림 (인구 비례 자체는 PurchaseCapTests가 기본 200으로 확인)
            if (comp is PowerManager) { SetField(comp, "basePurchasablePower", 2000); SetField(comp, "powerPer100Population", 10f); } // 인구 전력 15(2차 밸런스)도 기존 계산 테스트는 예전 10
            if (comp is InfraTown.Gas.GasManager) { SetField(comp, "basePurchasableGas", 2000); SetField(comp, "gasOutagePenalty", 50f); SetField(comp, "gasShortageBasePenalty", 0f); } // 가스 부족 감점 80(2차)도 기존 테스트는 50
            // 승리 인구 기준(2026-12-16 밸런스 1,500명)은 엔딩 흐름을 보는 기존 테스트의 작은 마을에선 닿지 않으므로 0 (기준 자체는 OutcomeBalanceTests가 확인)
            if (comp is GameOutcomeManager) SetField(comp, "requiredVictoryPopulation", 0);
            // 필수 시설 미설치 감점(2026-12-16 2차 밸런스 주 3·최대 15)도 기존 테스트는 예전 값(주 2·최대 10)으로 (새 값은 OutcomeBalanceTests)
            if (comp is SatisfactionManager) { SetField(comp, "missingPenaltyPerWeek", 2f); SetField(comp, "maxMissingPenaltyPerFacility", 10f); SetField(comp, "missingPenaltyGraceWeeks", 0); }
            // 지원금 공식(2026-12-16 밸런스 5,000 + 인구 × 20)도 지원금 회복·정산 예보 등 기존 계산 테스트는 예전 공식(15,000 + 인구 × 50)으로 (새 값은 OutcomeBalanceTests)
            if (comp is EconomyManager) { SetField(comp, "baseSubsidy", 15000); SetField(comp, "subsidyPerPerson", 50); SetField(comp, "subsidyFollowsMaxAtStart", false); }
            Invoke(comp, "Awake");
            if (callStart) Invoke(comp, "Start");
            return comp;
        }

        public BuildingData CreateData(
            BuildingType category,
            string id = "test",
            string name = "테스트 건물",
            BuildingSizeType size = BuildingSizeType.Small,
            int power = 0,
            int maintenance = 0,
            int construction = 0,
            int capacity = 0,
            float impact = 0f,
            int radius = 3,
            int requiredPopulation = 0)
        {
            var data = ScriptableObject.CreateInstance<BuildingData>();
            _assets.Add(data);
            data.buildingID = id;
            data.buildingName = name;
            data.category = category;
            data.sizeType = size;
            data.requiredPower = power;
            data.maintenanceCost = maintenance;
            data.constructionCost = construction;
            data.housingCapacity = capacity;
            data.satisfactionImpact = impact;
            data.satisfactionRadius = radius;
            data.requiredPopulation = requiredPopulation;
            return data;
        }

        /// <summary>프리팹 없이 BuildingInstance만 가진 건물 생성 (withPole=true면 전봇대 컴포넌트 추가)</summary>
        public BuildingInstance CreateBuilding(BuildingData data, int x, int y, bool withPole = false)
        {
            var go = new GameObject(data.buildingName);
            _objects.Add(go);
            var instance = go.AddComponent<BuildingInstance>();
            instance.Init(data, new Vector2Int(x, y));
            if (withPole)
            {
                var pole = go.AddComponent<UtilityPoleInstance>();
                Invoke(pole, "Awake");
            }
            return instance;
        }

        public static object Invoke(object target, string methodName, params object[] args)
        {
            var method = target.GetType().GetMethod(methodName, AnyInstance, null, GetTypes(args), null)
                         ?? target.GetType().GetMethod(methodName, AnyInstance);
            if (method == null) throw new MissingMethodException(target.GetType().Name, methodName);
            return method.Invoke(target, args);
        }

        public static void SetField(object target, string fieldName, object value)
        {
            var field = target.GetType().GetField(fieldName, AnyInstance);
            if (field == null) throw new MissingFieldException(target.GetType().Name, fieldName);
            field.SetValue(target, value);
        }

        public static T GetField<T>(object target, string fieldName)
        {
            var field = target.GetType().GetField(fieldName, AnyInstance);
            if (field == null) throw new MissingFieldException(target.GetType().Name, fieldName);
            return (T)field.GetValue(target);
        }

        public void Dispose()
        {
            foreach (var go in _objects)
            {
                if (go == null) continue;
                foreach (var mb in go.GetComponents<MonoBehaviour>())
                {
                    var onDestroy = mb.GetType().GetMethod("OnDestroy", AnyInstance);
                    onDestroy?.Invoke(mb, null);
                }
                UnityEngine.Object.DestroyImmediate(go);
            }
            _objects.Clear();

            foreach (var asset in _assets)
            {
                if (asset != null) UnityEngine.Object.DestroyImmediate(asset);
            }
            _assets.Clear();

            ResetSingletons();
            Time.timeScale = _originalTimeScale;
        }

        private static void ResetSingletons()
        {
            foreach (var type in SingletonTypes)
            {
                var prop = type.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public);
                prop?.SetValue(null, null);
            }
            PlayerProfile.ClearPlayerName(); // 주인공 이름(정적)도 테스트마다 초기화
        }

        private static Type[] GetTypes(object[] args)
        {
            var types = new Type[args.Length];
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == null) return Type.EmptyTypes;
                types[i] = args[i].GetType();
            }
            return types;
        }
    }
}
