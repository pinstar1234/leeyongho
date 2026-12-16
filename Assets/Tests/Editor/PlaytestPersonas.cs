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
    ///  (자체 QA 2026-12-16 추가) 6 과소비형(돈을 아끼지 않고 마구 지음)  7 방치형(가끔만 들어와 손봄)  8 불쾌 시설 남발형
    ///  9 필수 시설 미루기형(숙련인데 주민 불만을 무시)  10 저장·불러오기 반복형(8주마다 저장 → 불러와 상태 비교, 버그 확인용).
    ///  11~20 무작위 성향: 실력·설명·돈·접속 간격·필수 시설·불쾌 시설·계절·세이브/로드 8가지 특성을 한 번 무작위로 뽑아 고정 (RandomPersonaTraits).
    /// 모든 판에서 버그(돈·만족도·인구·전력·가스 범위)와 스토리 흐름(필수 시설 불만·첫 완공 대화)도 함께 확인해 BALANCE_RESULT에 남긴다.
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
            public int actEvery = 1;               // 몇 주마다 들어와서 손보는지 (방치형 7)
            public bool saveLoadCheck;             // 8주마다 저장 → 불러오기 → 상태 비교 (성향 10, 버그 확인)
            public bool trimWhenShort;             // 돈 때문에 진(또는 돈이 0에 갇힌) 뒤 배움: 정산 예보가 적자면 남는 주택·불쾌 시설을 철거해 유지비를 줄임 (자체 QA 2회차)
            public int roadLen = 12;               // 도로를 한 번에 몇 칸까지 늘리는지 (도로 습관, 무작위 21~ — 자체 QA 7회차)
            public int rebuildEvery;               // 이 주마다 멀쩡한 주택을 1~rebuildCount채 철거하고 다시 짓는 재배치 습관 (0 = 안 함)
            public int rebuildCount;
            public int extraPolesEvery;            // 이 주마다 도로 위에 전신주를 하나 더 세움 (전신주 욕심, 0 = 안 함)
            public bool bulkUse;                   // 철거를 일괄 철거(드래그 선택 → 확인)로 함 — 남는 주택을 16주마다 2채 (기능 검사도 겸함)
            public bool nimbyMany;                 // 불쾌 시설을 종류마다 최대 4개까지 8주마다 더 지음 (불쾌 시설 남발형, 자체 QA 3회차)
        }

        private class PersonaMetrics
        {
            public int blackoutWeeks, gasShortWeeks, unpoweredHouseWeeks, badWeeks, poorWeeks, fails, demolished, built, maxBadStreak;
            public int saves, loads;
            public int loadChecks, loadMismatch, invariantFails, dlgComplaint, dlgInstalled, storyBugs; // 자체 QA: 저장 비교·값 범위·스토리 흐름
            public string lastFail = ""; public int failNoSpot, failPlace, failRandom; // 건설 실패 이유 (자체 QA 6회차 진단)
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

        // 무작위 성향 11~20 (자체 QA 2026-12-16, 사용자 요청 '성향 랜덤으로 10가지 더'): 특성 8가지를 무작위로 한 번 뽑아 고정한 표
        //  실력 0 초보 / 1 중수 / 2 숙련, 설명 0 안 읽음 / 1 읽음, 돈 0 절약 / 1 보통 / 2 과소비, 접속 0 매주 / 1 2~4주마다 / 2 6~12주마다,
        //  필수 시설 0 바로 / 1 보통 / 2 미룸, 불쾌 시설 0 안 지음 / 1 멀리 / 2 주택 옆, 계절 0 안 맞춤 / 1 다음 달 계절에 맞춤, 세이브/로드 0 안 함 / 1 함
        //  (21~ 추가 특성, 자체 QA 7회차 사용자 요청) 도로 0 짧게(4칸) / 1 길게(12칸), 편의 시설 0 안 지음 / 1 보통 / 2 먼저,
        //  재배치 0 안 함 / 1 가끔 / 2 자주, 전신주 0 늦게 앎 / 1 보통 / 2 많이 세움, 일괄 철거 0 안 씀 / 1 씀, 확장 욕심 0 보통 / 1 조금 / 2 크게
        private static readonly int[,] RandomPersonaTraits =
        {
            //  실력 설명 돈 접속 필수 불쾌 계절 세이브 | 도로 편의 재배치 전신주 일괄 확장
            { 1, 1, 1, 0, 2, 0, 1, 0, 1, 1, 0, 1, 0, 0 }, // 11
            { 1, 1, 0, 2, 1, 1, 0, 0, 1, 1, 0, 1, 0, 0 }, // 12
            { 1, 1, 2, 0, 1, 2, 0, 0, 1, 1, 0, 1, 0, 0 }, // 13
            { 0, 0, 0, 1, 1, 2, 0, 1, 1, 1, 0, 1, 0, 0 }, // 14
            { 2, 1, 1, 0, 0, 1, 1, 0, 1, 1, 0, 1, 0, 0 }, // 15
            { 0, 1, 1, 1, 0, 2, 1, 0, 1, 1, 0, 1, 0, 0 }, // 16
            { 2, 0, 1, 2, 2, 1, 0, 1, 1, 1, 0, 1, 0, 0 }, // 17
            { 0, 1, 0, 1, 2, 2, 1, 0, 1, 1, 0, 1, 0, 0 }, // 18
            { 0, 1, 1, 0, 2, 1, 0, 0, 1, 1, 0, 1, 0, 0 }, // 19
            { 0, 0, 1, 1, 1, 0, 0, 0, 1, 1, 0, 1, 0, 0 }, // 20
            { 1, 1, 0, 2, 2, 1, 0, 0, 0, 2, 0, 1, 1, 2 }, // 21 (21~37: 자체 QA 7회차 무작위, 개수도 10~20 중 무작위로 17)
            { 1, 1, 1, 1, 1, 1, 1, 0, 1, 1, 0, 0, 1, 1 }, // 22
            { 0, 1, 1, 1, 0, 0, 0, 1, 0, 0, 2, 2, 1, 1 }, // 23
            { 1, 0, 0, 2, 1, 1, 1, 0, 0, 2, 2, 1, 1, 1 }, // 24
            { 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 1, 1, 1 }, // 25
            { 1, 1, 2, 0, 1, 2, 1, 0, 1, 2, 2, 1, 0, 0 }, // 26
            { 0, 0, 1, 1, 0, 2, 0, 0, 0, 2, 0, 1, 0, 1 }, // 27
            { 1, 0, 0, 2, 1, 0, 1, 0, 0, 0, 2, 0, 1, 2 }, // 28
            { 2, 0, 1, 2, 1, 1, 1, 0, 0, 2, 2, 0, 0, 2 }, // 29
            { 2, 1, 1, 1, 0, 2, 1, 0, 0, 0, 2, 2, 0, 2 }, // 30
            { 2, 0, 1, 1, 1, 1, 1, 0, 1, 2, 2, 1, 1, 2 }, // 31
            { 0, 0, 2, 0, 1, 0, 0, 0, 1, 1, 2, 1, 0, 2 }, // 32
            { 2, 0, 0, 2, 1, 0, 1, 1, 1, 1, 2, 0, 1, 1 }, // 33
            { 2, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 1, 1 }, // 34
            { 2, 0, 1, 2, 2, 0, 1, 0, 1, 0, 2, 0, 1, 2 }, // 35
            { 1, 0, 0, 2, 2, 2, 0, 0, 1, 0, 1, 0, 1, 1 }, // 36
            { 0, 0, 1, 1, 2, 0, 0, 0, 0, 1, 1, 2, 1, 0 }, // 37
        };
        private const int RandomPersonaLast = 37; // 세대 0(고정 표)의 마지막 성향

        // ── 성향 세대 (자체 QA 사용자 요청 2026-12-16: 10회차마다 기본 성향 1~10을 뺀 성향을 30~40개로 새로 무작위 생성,
        //    5~10개씩 묶음을 만들고 묶음마다 '바꿔 보는 조건'(특성 5~10가지)을 무작위로 골라 나머지 특성은 묶음 공통값으로 고정) ──
        /// <summary>지금 쓰는 성향 세대 (0 = 위 고정 표, 1~ = 세대 번호로 생성). 모드 balance_pNsKgG의 G.</summary>
        public static int PersonaGeneration = 0;
        private static int _genCached = -1;
        private static int[,] _genTraits;
        private static string[] _genGroupLabel;
        private static readonly int[] TraitMax = { 2, 1, 2, 2, 2, 2, 1, 1, 1, 2, 2, 2, 1, 2 }; // 특성별 최댓값 (위 표의 열 순서)
        private static readonly string[] TraitTitle = { "실력", "설명", "돈", "접속", "필수 시설", "불쾌 시설", "계절", "세이브", "도로", "편의 시설", "재배치", "전신주", "일괄 철거", "확장" };

        private static int[,] Traits => PersonaGeneration <= 0 ? RandomPersonaTraits : GenTraits();
        /// <summary>지금 세대의 마지막 성향 번호 (11부터)</summary>
        public static int RandomPersonaLastId => PersonaGeneration <= 0 ? RandomPersonaLast : 10 + GenTraits().GetLength(0);

        /// <summary>세대 gen의 무작위 성향 이름 목록 (11번부터, 보고서·테스트용). 지금 세대 설정은 되돌린다.</summary>
        public static List<string> DescribeGeneration(int gen)
        {
            int keep = PersonaGeneration;
            PersonaGeneration = gen;
            var list = new List<string>();
            for (int id = 11; id <= RandomPersonaLastId; id++) list.Add(RandomPersonaName(id));
            PersonaGeneration = keep;
            return list;
        }

        /// <summary>세대 gen의 특성 표 (행 = 성향 11번부터, 열 = 특성 14가지)</summary>
        public static int[,] GenerationTraits(int gen)
        {
            int keep = PersonaGeneration;
            PersonaGeneration = gen;
            var t = (int[,])Traits.Clone();
            PersonaGeneration = keep;
            return t;
        }

        private static int[,] GenTraits()
        {
            if (_genCached == PersonaGeneration && _genTraits != null) return _genTraits;
            var r = new System.Random(90001 + PersonaGeneration * 7919);
            int count = r.Next(30, 41);
            var t = new int[count, TraitMax.Length];
            _genGroupLabel = new string[count];
            int i = 0, group = 0;
            while (i < count)
            {
                group++;
                int left = count - i;
                int size = left <= 10 ? left : Mathf.Min(r.Next(5, 11), left - 5); // 남은 수가 5 미만으로 남지 않게
                // 이 묶음에서 바꿔 보는 조건 5~10가지
                var axes = new List<int>(); for (int a = 0; a < TraitMax.Length; a++) axes.Add(a);
                for (int a = axes.Count - 1; a > 0; a--) { int b = r.Next(a + 1); (axes[a], axes[b]) = (axes[b], axes[a]); }
                int vary = r.Next(5, 11);
                var varied = new HashSet<int>(axes.GetRange(0, vary));
                var fixedVal = new int[TraitMax.Length];
                for (int a = 0; a < TraitMax.Length; a++) fixedVal[a] = r.Next(TraitMax[a] + 1);
                var names = new List<string>(); foreach (int a in axes.GetRange(0, vary)) names.Add(TraitTitle[a]);
                string label = $"묶음{group}(바꿈: {string.Join("·", names)})";
                for (int k = 0; k < size; k++, i++)
                {
                    for (int a = 0; a < TraitMax.Length; a++) t[i, a] = varied.Contains(a) ? r.Next(TraitMax[a] + 1) : fixedVal[a];
                    _genGroupLabel[i] = label;
                }
            }
            _genTraits = t; _genCached = PersonaGeneration;
            return t;
        }

        private static string RandomPersonaName(int id)
        {
            int i = id - 11;
            string[] skill = { "초보", "중수", "숙련" }, guide = { "설명 안 봄", "설명 읽음" }, money = { "절약", "보통 지출", "과소비" },
                visit = { "매주 접속", "2~4주마다", "6~12주마다" }, fac = { "필수 시설 바로", "필수 시설 보통", "필수 시설 미룸" },
                nimby = { "불쾌 시설 안 지음", "불쾌 시설 멀리", "불쾌 시설 주택 옆" }, season = { "계절 안 맞춤", "계절 맞춤" };
            var t = Traits;
            string name = (PersonaGeneration > 0 ? $"{PersonaGeneration}세대 {_genGroupLabel[i]} " : "") + $"무작위: {skill[t[i, 0]]}·{guide[t[i, 1]]}·{money[t[i, 2]]}·{visit[t[i, 3]]}·{fac[t[i, 4]]}·{nimby[t[i, 5]]}·{season[t[i, 6]]}" + (t[i, 7] == 1 ? "·세이브/로드" : "");
            if (id <= 20 && PersonaGeneration <= 0) return name;
            string[] road = { "도로 짧게", "도로 길게" }, amen = { "편의 시설 안 지음", "편의 시설 보통", "편의 시설 먼저" }, rebuild = { "", "·가끔 재배치", "·자주 재배치" },
                pole = { "전신주 늦게 앎", "전신주 보통", "전신주 많이" }, grow = { "", "·확장 조금", "·확장 크게" };
            return name + $"·{road[t[i, 8]]}·{amen[t[i, 9]]}{rebuild[t[i, 10]]}·{pole[t[i, 11]]}" + (t[i, 12] == 1 ? "·일괄 철거" : "") + grow[t[i, 13]];
        }

        private static PersonaRule MakeRandomPersona(int id, System.Random r)
        {
            int R(int a, int b) => r.Next(a, b + 1);
            float F(float a, float b) => a + (float)r.NextDouble() * (b - a);
            int i = id - 11; var t = Traits;
            int skill = t[i, 0], guide = t[i, 1], money = t[i, 2], visit = t[i, 3], fac = t[i, 4], nimby = t[i, 5], season = t[i, 6], save = t[i, 7];
            var p = new PersonaRule { id = id, name = RandomPersonaName(id) };
            // 실력: 규칙 익히는 속도·실수·슬라이더 보는 간격
            p.roadKnow = guide == 1 ? F(0.8f, 1f) : skill == 2 ? F(0.5f, 0.7f) : skill == 1 ? F(0.35f, 0.6f) : F(0.2f, 0.45f);
            p.roadLearn = skill == 2 ? 0.18f : skill == 1 ? 0.1f : 0.06f;
            p.poleLearnWeek = guide == 1 ? 0 : skill == 2 ? R(2, 8) : skill == 1 ? R(4, 24) : R(8, 48);
            p.mistakeDemolish = skill == 2 ? 0f : skill == 1 ? F(0f, 0.005f) : F(0.005f, 0.02f);
            p.adjustEvery = skill == 2 ? R(2, 4) : skill == 1 ? R(4, 8) : R(8, 16);
            p.sliderWeek = guide == 1 ? R(0, 4) : skill == 0 ? (r.NextDouble() < 0.25 ? int.MaxValue : R(12, 72)) : R(2, 12);
            p.subsidyMax = guide == 1 || skill == 2 || r.NextDouble() < 0.5;
            p.demolishNimbyWhenLow = skill == 2;
            p.bestSpot = skill == 2 && guide == 1;
            // 돈
            if (money == 0) { p.marginMin = 0.95f; p.marginMax = 1.1f; p.houseThreshold = R(5, 10); p.houseBatchMin = 1; p.houseBatchMax = 2; p.randomHouseProb = 0f; p.moneyReserve = true; }
            else if (money == 1) { p.marginMin = 1.0f; p.marginMax = 1.3f; p.houseThreshold = R(10, 20); p.houseBatchMin = 2; p.houseBatchMax = 4; p.randomHouseProb = skill == 0 ? 0.15f : 0.04f; }
            else { p.marginMin = 1.5f; p.marginMax = 2.2f; p.houseThreshold = 40; p.houseBatchMin = 3; p.houseBatchMax = 6; p.randomHouseProb = F(0.4f, 0.7f); }
            // 접속 간격
            p.actEvery = visit == 0 ? 1 : visit == 1 ? R(2, 4) : R(6, 12);
            // 필수 시설 (설명을 안 읽으면 불만 대화를 보고 반응)
            if (fac == 0) { p.essentialDelayMin = 0; p.essentialDelayMax = 3; }
            else if (fac == 1) { p.essentialDelayMin = 6; p.essentialDelayMax = 24; }
            else { p.essentialDelayMin = 60; p.essentialDelayMax = 160; }
            p.complaintReact = fac == 2 ? 0f : guide == 0 ? 0.5f : 0f;
            p.amenityDelayMin = 0; p.amenityDelayMax = skill == 0 ? 12 : 4;
            // 불쾌 시설
            p.nimbyProb = nimby == 0 ? 0f : nimby == 1 ? F(0.2f, 0.5f) : F(0.6f, 1f);
            p.nimbyFar = nimby != 2; p.nimbyMany = nimby == 2;
            // 계절·세이브
            p.nextMonthAware = season == 1;
            p.saveLoad = save == 1;
            // 추가 특성 (21~)
            int road = t[i, 8], amen = t[i, 9], rebuild = t[i, 10], pole = t[i, 11], bulk = t[i, 12], grow = t[i, 13];
            p.roadLen = road == 0 ? 4 : 12;
            if (amen == 0) { p.amenityDelayMin = 9999; p.amenityDelayMax = 9999; }
            else if (amen == 2) { p.amenityDelayMin = 0; p.amenityDelayMax = 0; }
            if (rebuild > 0) { p.rebuildEvery = rebuild == 1 ? 24 : 8; p.rebuildCount = rebuild == 1 ? 1 : 3; }
            if (pole == 0) p.poleLearnWeek += R(12, 36);
            else if (pole == 2) p.extraPolesEvery = 8;
            p.bulkUse = bulk == 1;
            p.houseBatchMin += grow == 2 ? 2 : grow; p.houseBatchMax += grow == 2 ? 4 : grow; p.houseThreshold += grow == 2 ? 15 : grow * 5;
            return p;
        }

        private static PersonaRule MakePersona(int id, System.Random r)
        {
            if (id >= 11 && id <= RandomPersonaLastId) return MakeRandomPersona(id, r); // 무작위 성향 (자체 QA 2026-12-16)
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
                case 6: return new PersonaRule { id = 6, name = "과소비형(돈을 아끼지 않음)", roadKnow = F(0.7f, 0.9f), roadLearn = 0.1f, poleLearnWeek = R(0, 12),
                    sliderWeek = R(4, 24), subsidyMax = false, adjustEvery = R(4, 8), marginMin = 1.5f, marginMax = 2.2f, nextMonthAware = false,
                    essentialDelayMin = 0, essentialDelayMax = 8, amenityDelayMin = 0, amenityDelayMax = 0, nimbyProb = F(0.3f, 0.6f), nimbyFar = false, mistakeDemolish = F(0f, 0.01f),
                    houseThreshold = 40, houseBatchMin = 3, houseBatchMax = 6, randomHouseProb = F(0.4f, 0.7f), complaintReact = 0.5f };
                case 7: return new PersonaRule { id = 7, name = "방치형(가끔만 들어옴)", roadKnow = F(0.6f, 0.9f), roadLearn = 0.1f, poleLearnWeek = R(0, 24),
                    sliderWeek = r.NextDouble() < 0.5 ? int.MaxValue : R(24, 96), subsidyMax = true, adjustEvery = R(8, 16), marginMin = 1.0f, marginMax = 1.6f, nextMonthAware = false,
                    essentialDelayMin = 0, essentialDelayMax = 24, amenityDelayMin = 0, amenityDelayMax = 24, nimbyProb = F(0.1f, 0.4f), nimbyFar = r.NextDouble() < 0.5,
                    houseThreshold = 20, houseBatchMin = 3, houseBatchMax = 6, randomHouseProb = 0.05f, complaintReact = 0.3f, actEvery = R(6, 12) };
                case 8: return new PersonaRule { id = 8, name = "불쾌 시설 남발형", roadKnow = F(0.6f, 0.8f), roadLearn = 0.15f, poleLearnWeek = R(2, 8),
                    sliderWeek = R(2, 10), subsidyMax = true, adjustEvery = 4, marginMin = 1.0f, marginMax = 1.3f, nextMonthAware = r.NextDouble() < 0.5,
                    essentialDelayMin = 4, essentialDelayMax = 16, amenityDelayMin = 0, amenityDelayMax = 4, nimbyProb = 1f, nimbyFar = false, mistakeDemolish = 0f,
                    houseThreshold = 20, houseBatchMin = 2, houseBatchMax = 4, randomHouseProb = 0.05f, complaintReact = 0.5f, nimbyMany = true };
                case 9: return new PersonaRule { id = 9, name = "필수 시설 미루기형(숙련·불만 무시)", roadKnow = 1f, poleLearnWeek = 0, sliderWeek = 0, subsidyMax = true, adjustEvery = R(2, 4),
                    marginMin = 1.05f, marginMax = 1.2f, nextMonthAware = true, essentialDelayMin = 60, essentialDelayMax = 160, amenityDelayMin = 0, amenityDelayMax = 2,
                    nimbyProb = 0f, nimbyFar = true, houseThreshold = R(10, 15), houseBatchMin = 2, houseBatchMax = 4 };
                case 10: return new PersonaRule { id = 10, name = "저장·불러오기 반복형(버그 확인)", roadKnow = 1f, poleLearnWeek = 0, sliderWeek = R(0, 8), subsidyMax = true, adjustEvery = R(2, 6),
                    marginMin = 1.0f, marginMax = 1.3f, nextMonthAware = r.NextDouble() < 0.5, essentialDelayMin = 0, essentialDelayMax = 12, amenityDelayMin = 0, amenityDelayMax = 6,
                    nimbyProb = F(0f, 0.3f), nimbyFar = true, mistakeDemolish = F(0f, 0.01f), houseThreshold = R(10, 20), houseBatchMin = 2, houseBatchMax = 4, saveLoadCheck = true };
                default: return new PersonaRule { id = 5, name = "숙련·설명 읽음·세이브/로드 최적화", roadKnow = 1f, poleLearnWeek = 0, sliderWeek = 0, subsidyMax = true, adjustEvery = 2,
                    marginMin = 1.05f, marginMax = 1.15f, nextMonthAware = true, essentialDelayMin = 0, essentialDelayMax = 0, amenityDelayMin = 0, amenityDelayMax = 0,
                    nimbyProb = 0f, nimbyFar = true, demolishNimbyWhenLow = true, houseThreshold = R(12, 18), houseBatchMin = 3, houseBatchMax = 4, bestSpot = true, saveLoad = true };
            }
        }

        private static IEnumerator PersonaBatch(int personaId, int seedOffset = 0, int runs = PersonaRuns)
        {
            Section($"P{personaId}. 성향별 밸런스 측정 — seed {runs}개 (seed {personaId * 1000 + seedOffset + 1}~)");
            BuildingManager.SkipDurationsForAutomatedTests = false; // 실제 공사 기간
            bool first = true;
            for (int s = 1; s <= runs; s++)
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
                    // 엔딩 없이 끝났는데 돈이 바닥이면(유지비에 갇힘) 돈 때문에 진 것처럼 배움 (자체 QA 2회차)
                    var learnCause = carry.result == "미달성" && carry.cause == DefeatCause.None && carry.finalMoney < 1000 ? DefeatCause.Money : carry.cause;
                    string learnTip = carry.result == "미달성" && learnCause == DefeatCause.None ? UnmetGoalTip : carry.tip;
                    string learned = LearnFromRun(carry.rule, learnCause, attempt, learnTip);
                    Report.Add($"- {attempt}회차 뒤 배운 것: {learned}");
                }
            }
            Check($"성향 {personaId} — seed {runs}개 × 최대 {PersonaMaxAttempts}회차 측정 완료", true);
        }

        private const int PersonaMaxAttempts = 6;
        private const string UnmetGoalTip = "(엔딩 없이 10년이 넘음)";

        /// <summary>
        /// 한 판을 끝낸 플레이어가 다음 판에 바꾸는 것: 경험(도로·전신주 규칙, 실수 줄이기) + 배드엔딩 팁이 가리킨 원인 고치기.
        /// 사람이 실제로 할 만한 만큼만 (완벽해지지는 않음). 바꾼 내용을 한 줄로
        /// </summary>
        private static string LearnFromRun(PersonaRule p, DefeatCause cause, int attempt, string tip = null)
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
                    // 팁을 읽고 그대로 따라 함 (돈 원인별 팁, 자체 QA 2026-12-16): 유지비 → 남는 건물 철거, 과다 구매 → 구매량을 쓰는 만큼으로
                    bool upkeepTip = tip != null && tip.Contains("유지비");
                    bool overbuyTip = tip != null && tip.Contains("구매량");
                    if (!p.trimWhenShort && (upkeepTip || attempt >= 2)) { p.trimWhenShort = true; notes.Add("적자가 나면 남는 주택·불쾌 시설·편의 시설을 철거해 유지비를 줄임"); }
                    if (overbuyTip && p.marginMax > 1.2f) { p.marginMin = 1.0f; p.marginMax = 1.2f; notes.Add("전력·가스를 쓰는 만큼만 삼"); }
                    notes.Add("정산 때 쓸 돈을 남기고, 집은 필요할 때만 지음");
                    break;
                case DefeatCause.Nimby:
                    p.nimbyFar = true;
                    p.nimbyProb *= 0.5f;
                    p.demolishNimbyWhenLow = true;
                    notes.Add("불쾌 시설을 집에서 멀리");
                    break;
                case DefeatCause.None when tip == UnmetGoalTip:
                    // 엔딩 없이 10년이 넘음 → ESC '마을 목표'를 보고 인구·필수 시설이 모자란 걸 앎 (자체 QA 3회차 — 그 전에는 아무것도 배우지 않아 같은 판을 되풀이)
                    p.houseThreshold += 10;
                    p.houseBatchMax += 1;
                    p.randomHouseProb = Mathf.Max(p.randomHouseProb, 0.05f);
                    p.moneyReserve = false;
                    p.actEvery = Mathf.Max(1, p.actEvery / 2);
                    if (p.essentialDelayMax > 24) { p.essentialDelayMin = 4; p.essentialDelayMax = 24; }
                    notes.Add("마을 목표를 보고 주택을 더 짓고 자주 들어옴, 필수 시설도 덜 미룸");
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
        private class PersonaCarry { public PersonaRule rule; public string result; public DefeatCause cause; public string tip; public int finalMoney; }

        private static IEnumerator PersonaRun(int personaId, int seed, PersonaCarry carry = null, int attempt = 1)
        {
            // 1회차는 예전 측정과 같은 난수 흐름 (seed로 성향을 만들고 이어서 씀), 2회차부터는 회차마다 다른 난수 + 지난 회차까지 배운 규칙
            var rng = new System.Random(attempt == 1 ? seed : seed * 7919 + attempt);
            UnityEngine.Random.InitState(attempt == 1 ? seed : seed * 7919 + attempt);
            var p = carry != null && carry.rule != null ? carry.rule : MakePersona(personaId, rng);
            _roadLen = Mathf.Max(1, p.roadLen);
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

            // 스토리 흐름 확인 (자체 QA 2026-12-16): 필수 시설 불만은 해금됐고 없을 때만, 첫 완공 대화는 지었을 때 시설마다 한 번
            var installedSeen = new HashSet<InfraTown.Services.ServiceType>();
            var pendingInstalled = new List<InfraTown.Services.ServiceType>();
            var trimmedIds = new HashSet<string>(); // 적자 때문에 철거한 편의·불쾌 시설은 다시 짓지 않음
            InfraTown.EventSystem.DialogueTriggers trig = null;
            void Bug(string text) { m.storyBugs++; Ev("⚠ 스토리 버그: " + text); }
            void OnComplaint(InfraTown.Services.ServiceType s)
            {
                m.dlgComplaint++;
                var svc = InfraTown.Services.ServiceAccessibilityManager.Instance;
                if (svc != null && svc.HasService(s)) Bug($"이미 있는 {s}에 대한 주민 불만");
                if (!InfraTown.Services.ServiceAccessibilityManager.IsServiceUnlocked(s)) Bug($"해금 전 {s} 불만");
                if (SatisfactionManager.IsServiceUnderConstruction(s)) Bug($"공사 중인 {s}에 대한 주민 불만");
                if (m.dlgComplaint <= 6) Ev($"주민 불만 대화: {s}");
            }
            void OnInstalled(InfraTown.Services.ServiceType s)
            {
                m.dlgInstalled++;
                var svc = InfraTown.Services.ServiceAccessibilityManager.Instance;
                pendingInstalled.Add(s); // 완공 이벤트 순간에는 접근성 재계산 전이라 HasService가 아직 false일 수 있음 → 다음 주에 확인
                if (!installedSeen.Add(s) && !p.saveLoad) Bug($"{s} 첫 완공 대화가 두 번");
                Ev($"첫 완공 대화: {s}");
            }
            void HookStory()
            {
                var t = UnityEngine.Object.FindObjectOfType<InfraTown.EventSystem.DialogueTriggers>();
                if (t == trig) return;
                if (!ReferenceEquals(trig, null)) { trig.OnFacilityComplaint -= OnComplaint; trig.OnFacilityFirstInstalled -= OnInstalled; } // 사라진 트리거도 해제
                trig = t;
                if (trig != null) { trig.OnFacilityComplaint += OnComplaint; trig.OnFacilityFirstInstalled += OnInstalled; }
            }
            HookStory();
            int lastLoadCheck = -1;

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
                HookStory();

                // 방치형: actEvery주마다만 들어와 손봄 (그 밖의 주는 그냥 흘려보냄)
                if (p.actEvery > 1 && w % p.actEvery != 0) goto AdvanceWeek;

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
                int CountOf(string id) => loop.PlacedBuildings.Count(b => b != null && b.Data.buildingID == id);
                var candidates = bm.AllBuildingData.Where(d => d != null && d.requiredPopulation > 0 && unlockWeek.ContainsKey(d.buildingID)
                                                               && !trimmedIds.Contains(d.buildingID) && (!Has(d.buildingID) || (p.nimbyMany && d.category == BuildingType.Nimbys && w % 8 == 0 && CountOf(d.buildingID) < 4))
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

                // 재배치 습관 (21~): 멀쩡한 주택을 철거 — 빈자리는 위 주택 규칙이 다시 채움
                if (p.rebuildEvery > 0 && w > 0 && w % p.rebuildEvery == 0)
                {
                    var hs = loop.PlacedBuildings.Where(b => b != null && b.IsOperational && b.Data.category == BuildingType.Housing).OrderBy(_ => rng.Next()).Take(p.rebuildCount).ToList();
                    int n0 = 0; foreach (var h in hs) if (h.TryDemolish()) { n0++; m.demolished++; }
                    if (n0 > 0) Ev($"주택 {n0}채를 철거하고 다시 지음 (재배치)");
                }
                // 전신주 욕심 (21~): 도로 위에 전신주 하나 더
                if (p.extraPolesEvery > 0 && w % p.extraPolesEvery == 0 && knowsPoles)
                {
                    var poleData = bm.AllBuildingData.FirstOrDefault(d => d != null && d.isPowerPole);
                    var roadCells = loop.PlacedBuildings.Where(b => b != null && b.Data.IsRoad && bm.GetRoadPoleAt(b.OriginGridPos) == null).Select(b => b.OriginGridPos).OrderBy(_ => rng.Next()).Take(20).ToList();
                    if (poleData != null && Spend() >= poleData.constructionCost)
                        foreach (var c in roadCells) if (bm.CanPlaceAt(poleData, c, out _) && Place(poleData.buildingID, c.x, c.y, null) != null) { m.built++; break; }
                }
                // 일괄 철거 (21~): 남는 주택 2채를 드래그 선택 → 확인 (기능 검사 겸함)
                if (p.bulkUse && w > 0 && w % 16 == 0 && pop.MaxPopulationCapacity - pop.CurrentPopulation >= 30)
                {
                    var bulk = InfraTown.Building.BulkDemolitionManager.Instance;
                    var spare = loop.PlacedBuildings.Where(b => b != null && b.IsOperational && b.Data.category == BuildingType.Housing).Reverse().Take(2).ToList();
                    if (bulk != null && spare.Count == 2)
                    {
                        if (!bulk.Enter()) Bug($"일괄 철거 모드를 못 켬: {bulk.LastError}");
                        else
                        {
                            foreach (var h in spare) if (!bulk.Select(h)) Bug($"일괄 철거에서 운영 중인 주택을 못 고름");
                            int selected = bulk.SelectedCount;
                            int done = bulk.ConfirmDemolition();
                            if (selected != 2 || done != 2) Bug($"일괄 철거: 고름 {selected} / 철거 {done} (2채 기대)");
                            if (bulk.IsActive) Bug("일괄 철거 확인 뒤에도 모드가 켜져 있음");
                            if (spare.Any(h => h != null && h.Phase != BuildingPhase.Demolishing && h.IsOperational)) Bug("일괄 철거 확인 뒤에도 운영 중인 주택이 있음");
                            m.demolished += done; Ev($"일괄 철거로 남는 주택 {done}채 철거");
                        }
                    }
                }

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

                // 적자 줄이기 (배운 뒤): 정산 예보가 적자고 돈이 바닥이면 남는 주택(빈 자리 10명 이상) → 불쾌 시설 순으로 하나 철거
                if (p.trimWhenShort && w % 4 == 0)
                {
                    var fc = InfraTown.Economy.SettlementForecaster.Instance;
                    if (fc != null && fc.ExpectedMonthlyBalance < 0 && eco.CurrentMoney < 2000)
                    {
                        BuildingInstance cut = null;
                        if (pop.MaxPopulationCapacity - pop.CurrentPopulation >= 10)
                            cut = loop.PlacedBuildings.LastOrDefault(b => b != null && b.IsOperational && b.Data.category == BuildingType.Housing);
                        if (cut == null) cut = loop.PlacedBuildings.FirstOrDefault(b => b != null && b.IsOperational && b.Data.category == BuildingType.Nimbys);
                        if (cut == null) cut = loop.PlacedBuildings.LastOrDefault(b => b != null && b.IsOperational && b.Data.category == BuildingType.Facility && b.Data.maintenanceCost > 0);
                        if (cut != null) { string n = cut.Data.buildingName; if (cut.Data.category != BuildingType.Housing) trimmedIds.Add(cut.Data.buildingID); if (cut.TryDemolish()) { m.demolished++; Ev($"적자({fc.ExpectedMonthlyBalance:N0}원)라 {n} 철거"); } }
                    }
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

                // 저장·불러오기 반복 (성향 10, 버그 확인): 8주마다 4번 슬롯에 저장 → 그 파일을 실제로 불러와 씬을 다시 열고 → 저장 직전과 비교
                if (p.saveLoadCheck && w > 0 && w % 8 == 0 && w != lastLoadCheck)
                {
                    lastLoadCheck = w;
                    var o0 = GameOutcomeManager.Instance;
                    var before = (money: eco.CurrentMoney, pop: pop.CurrentPopulation, week: Week, count: loop.PlacedBuildings.Count(b => b != null),
                        sat: sat.CurrentAverageSatisfaction, pTarget: power.TargetPurchasedPower, gTarget: gas.TargetPurchasedGas, subsidy: eco.GetRequestedSubsidy(),
                        bad: o0 != null ? o0.BadStreakWeeks : 0, missing: sat.TotalMissingFacilityPenalty, building: loop.PlacedBuildings.Count(b => b != null && !b.IsOperational),
                        pAvail: power.CurrentAvailablePower, gAvail: gas.CurrentAvailableGas);
                    if (SaveSystem.SaveGame(4))
                    {
                        var data = SaveSystem.LoadData(4);
                        yield return ReloadSlot(data);
                        HookStory();
                        m.loadChecks++; m.saves++; m.loads++;
                        eco = EconomyManager.Instance; pop = PopulationManager.Instance; power = PowerManager.Instance; gas = InfraTown.Gas.GasManager.Instance;
                        sat = SatisfactionManager.Instance; loop = GameLoopManager.Instance; var o1 = GameOutcomeManager.Instance;
                        var diffs = new List<string>();
                        if (eco.CurrentMoney != before.money) diffs.Add($"돈 {before.money}→{eco.CurrentMoney}");
                        if (pop.CurrentPopulation != before.pop) diffs.Add($"인구 {before.pop}→{pop.CurrentPopulation}");
                        if (Week != before.week) diffs.Add($"주 {before.week}→{Week}");
                        int count = loop.PlacedBuildings.Count(b => b != null);
                        if (count != before.count) diffs.Add($"건물 {before.count}→{count}");
                        int building = loop.PlacedBuildings.Count(b => b != null && !b.IsOperational);
                        if (building != before.building) diffs.Add($"공사·철거 중 {before.building}→{building}");
                        if (Mathf.Abs(sat.CurrentAverageSatisfaction - before.sat) > 0.5f) diffs.Add($"만족도 {before.sat:F1}→{sat.CurrentAverageSatisfaction:F1}");
                        if (power.TargetPurchasedPower != before.pTarget) diffs.Add($"전력 구매량 {before.pTarget}→{power.TargetPurchasedPower}");
                        if (gas.TargetPurchasedGas != before.gTarget) diffs.Add($"가스 구매량 {before.gTarget}→{gas.TargetPurchasedGas}");
                        if (power.CurrentAvailablePower != before.pAvail) diffs.Add($"보유 전력 {before.pAvail}→{power.CurrentAvailablePower}");
                        if (gas.CurrentAvailableGas != before.gAvail) diffs.Add($"보유 가스 {before.gAvail}→{gas.CurrentAvailableGas}");
                        if (eco.GetRequestedSubsidy() != before.subsidy) diffs.Add($"신청 지원금 {before.subsidy}→{eco.GetRequestedSubsidy()}");
                        if (o1 != null && o1.BadStreakWeeks != before.bad) diffs.Add($"나쁨 주 {before.bad}→{o1.BadStreakWeeks}");
                        if (Mathf.Abs(sat.TotalMissingFacilityPenalty - before.missing) > 0.01f) diffs.Add($"미설치 감점 {before.missing:F0}→{sat.TotalMissingFacilityPenalty:F0}");
                        if (diffs.Count > 0) { m.loadMismatch++; Ev("⚠ 저장 뒤 불러오기 차이: " + string.Join(", ", diffs)); }
                    }
                    else { m.loadMismatch++; Ev("⚠ 저장 실패: " + SaveSystem.LastError); }
                }

                // 한 주 진행 + 기록
                AdvanceWeek:
                yield return WaitWeeks(1);
                eco = EconomyManager.Instance; power = PowerManager.Instance; gas = InfraTown.Gas.GasManager.Instance; sat = SatisfactionManager.Instance; loop = GameLoopManager.Instance; pop = PopulationManager.Instance;
                m.minMoney = Math.Min(m.minMoney, eco.CurrentMoney); m.maxMoney = Math.Max(m.maxMoney, eco.CurrentMoney);
                // 스토리: 지난주 첫 완공 대화가 나온 시설이 정말 있는지 (한 주 뒤 확인)
                foreach (var s in pendingInstalled) { var svcW = InfraTown.Services.ServiceAccessibilityManager.Instance; if (svcW != null && !svcW.HasService(s)) Bug($"{s}가 없는데 첫 완공 대화"); }
                pendingInstalled.Clear();
                // 값 범위 (자체 QA): 돈·인구·보유 전력/가스는 0 이상, 만족도 0~100, 주차 1~4
                {
                    var bad = new List<string>();
                    if (eco.CurrentMoney < 0) bad.Add($"돈 {eco.CurrentMoney}");
                    if (pop.CurrentPopulation < 0) bad.Add($"인구 {pop.CurrentPopulation}");
                    if (power.CurrentAvailablePower < 0) bad.Add($"보유 전력 {power.CurrentAvailablePower}");
                    if (gas.CurrentAvailableGas < 0) bad.Add($"보유 가스 {gas.CurrentAvailableGas}");
                    float sv = sat.CurrentAverageSatisfaction;
                    if (float.IsNaN(sv) || sv < 0f || sv > 100f) bad.Add($"만족도 {sv}");
                    int cw = TimeManager.Instance.CurrentWeek;
                    if (cw < 1 || cw > 4) bad.Add($"주차 {cw}");
                    if (bad.Count > 0) { m.invariantFails++; if (m.invariantFails <= 3) Ev("⚠ 값 범위 벗어남: " + string.Join(", ", bad)); }
                }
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

            // 스토리: 이 판에서 직접 지어 완공된 필수 시설인데 첫 완공 대화가 없으면 버그
            {
                var svcEnd = InfraTown.Services.ServiceAccessibilityManager.Instance;
                var built = new (InfraTown.Services.ServiceType s, int week, string id)[]
                {
                    (InfraTown.Services.ServiceType.FireStation, m.fire, "fire_station"), (InfraTown.Services.ServiceType.Police, m.police, "police_station"),
                    (InfraTown.Services.ServiceType.School, m.school, "school"), (InfraTown.Services.ServiceType.Hospital, m.hospital, "hospital")
                };
                foreach (var (s, week, id) in built)
                {
                    if (week < 0 || p.saveLoad) continue;
                    bool done = GameLoopManager.Instance.OperationalBuildings.Any(b => b != null && b.Data.buildingID == id);
                    if (done && !installedSeen.Contains(s) && trig != null) Bug($"{s}를 지어 완공됐는데 첫 완공 대화가 없음");
                }
                if (!ReferenceEquals(trig, null)) { trig.OnFacilityComplaint -= OnComplaint; trig.OnFacilityFirstInstalled -= OnInstalled; } // 사라진 트리거도 해제
            }

            var fpop = PopulationManager.Instance; var fsat = SatisfactionManager.Instance; var floop = GameLoopManager.Instance;
            int houses = floop.PlacedBuildings.Count(b => b != null && b.Data.category == BuildingType.Housing);
            int nimbys = floop.PlacedBuildings.Count(b => b != null && b.Data.category == BuildingType.Nimbys);
            if (carry != null) { carry.result = result; carry.cause = defeatCause; carry.tip = defeatTip; carry.finalMoney = EconomyManager.Instance.CurrentMoney; }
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
                $"roadLearned={m.roadLearned}", $"saves={m.saves}", $"loads={m.loads}", $"buildings={floop.PlacedBuildings.Count(b => b != null)}",
                $"loadChecks={m.loadChecks}", $"loadMismatch={m.loadMismatch}", $"invariant={m.invariantFails}", $"complaints={m.dlgComplaint}", $"installed={m.dlgInstalled}", $"storyBugs={m.storyBugs}", $"failNoSpot={m.failNoSpot}", $"failPlace={m.failPlace}", $"failRandom={m.failRandom}", $"underWork={floop.PlacedBuildings.Count(b => b != null && !b.IsOperational)}", $"lastFail={m.lastFail}"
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
                    m.fails++; m.failRandom++;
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
                m.failNoSpot++; m.lastFail = $"{data.buildingID}: 자리 없음";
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
            if (b == null) { m.fails++; m.failPlace++; m.lastFail = $"{data.buildingID}: {bm.LastPlacementError}"; return null; }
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
        private static int _roadLen = 12; // 지금 판 성향의 도로 습관
        private static int ExtendRoad(System.Random rng)
        {
            var bm = BuildingManager.Instance;
            var road = bm.FindBuildingData("road");
            if (road == null) return 0;
            var roads = GameLoopManager.Instance.PlacedBuildings.Where(b => b != null && b.Data.IsRoad).Select(b => b.OriginGridPos).ToList();
            if (roads.Count == 0)
            {
                // 빈 맵(2Park 1 등, 시작 마을 없음): 사람처럼 맵 가운데에 첫 도로를 십자로 깐다 (자체 QA 6회차 — 예전엔 도로가 없으면 아무것도 못 지었음)
                int laid0 = 0;
                for (int x = 18; x <= 41; x++) if (bm.CanPlaceAt(road, new Vector2Int(x, 20), out _) && Place("road", x, 20, null) != null) laid0++;
                for (int y = 12; y <= 28; y++) if (y != 20 && bm.CanPlaceAt(road, new Vector2Int(30, y), out _) && Place("road", 30, y, null) != null) laid0++;
                return laid0;
            }
            var dirs = new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
            // 모든 도로 칸 × 4방향을 섞어서 차례로 시도 (자체 QA 6회차 — 예전엔 무작위 30번만 해서 빈 맵처럼 도로 끝이 적으면 거의 못 늘렸음)
            var tries = roads.SelectMany(r => dirs.Select(d => (r, d))).OrderBy(_ => rng.Next()).ToList();
            foreach (var (start, dir) in tries)
            {
                int laid = 0;
                var c = start + dir;
                while (laid < _roadLen && c.x >= 0 && c.y >= 0 && c.x < 60 && c.y < 40 && bm.CanPlaceAt(road, c, out _))
                {
                    if (Place("road", c.x, c.y, null) == null) break;
                    laid++; c += dir;
                }
                if (laid >= 3) return laid;
            }
            // 늘릴 곳이 없으면(도로 끝까지 집이 막음) 빈 곳에 새 도로를 한 줄 깐다 — 도로는 이어지지 않아도 됨 (자체 QA 6회차, 빈 맵 2Park 1에서 인구 670명에 멈췄음)
            var mid = new Vector2Int(30, 20);
            var lines = new List<(int y, int x0)>();
            for (int y = 1; y < 39; y++)
                for (int x0 = 0; x0 + 10 <= 60; x0++)
                {
                    bool ok = true;
                    for (int x = x0; x < x0 + 10 && ok; x++)
                        for (int dy = -1; dy <= 1 && ok; dy++)
                            if (!bm.IsAreaFree(road, new Vector2Int(x, y + dy), out _)) ok = false;
                    if (ok) lines.Add((y, x0));
                }
            foreach (var (y, x0) in lines.OrderBy(l => Mathf.Abs(l.y - mid.y) + Mathf.Abs(l.x0 + 5 - mid.x)).Take(1))
            {
                int laid1 = 0;
                for (int x = x0; x < x0 + 10; x++) if (bm.CanPlaceAt(road, new Vector2Int(x, y), out _) && Place("road", x, y, null) != null) laid1++;
                return laid1;
            }
            return 0;
        }
    }
}
