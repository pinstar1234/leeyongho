using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using InfraTown.Building;
using InfraTown.Core;
using InfraTown.Population;
using InfraTown.Satisfaction;
using InfraTown.TimeSystem;
using InfraTown.UI;
using Object = UnityEngine.Object;

namespace InfraTown.Tests.Playtest
{
    /// <summary>
    /// -Mode ui (자체 QA 2026-12-16 사용자 요청: QA 때 도움말 등 UI도 확인, 설명이 지금 규칙과 같은지도 확인해 다르면 고침):
    /// 창을 하나씩 열어 (HUD → 도움말 모든 항목 → ESC 메뉴·저장/불러오기 칸·설정·마을 목표 → 종합 현황 → 건설 분류별 목록 → 건물 정보창 → 일괄 철거 띠·확인 창)
    /// 그 창 안의 없는 글자·글자 넘침·화면 밖·겹친 버튼·다른 것에 가려 눌리지 않는 버튼을 모으고 촬영(u**),
    /// 도움말·마을 목표의 숫자와 규칙이 지금 게임 값과 같은지 확인한다 (다르면 실패).
    /// </summary>
    public static partial class PlaytestRunner
    {
        private static readonly Dictionary<string, List<string>> _uiIssues = new Dictionary<string, List<string>>();
        private static int _uiStates, _uiShot;

        private static IEnumerator UiScreensScenario()
        {
            _uiIssues.Clear(); _uiStates = 0; _uiShot = 0;
            Section("U1. 첫 화면 (HUD)");
            yield return Frames(2);
            UiState("HUD", null);

            Section("U2. 도움말 — 모든 항목 + 설명이 지금 규칙과 같은지");
            yield return HelpScreens();

            Section("U3. ESC 메뉴 — 메뉴·저장 칸·불러오기 칸·설정·마을 목표");
            yield return PauseMenuScreens();

            Section("U4. 종합 현황판");
            var overview = Object.FindObjectOfType<OverviewUI>(true);
            if (overview == null) Note("OverviewUI 없음 — 생략");
            else
            {
                overview.ShowOverview();
                yield return RealSeconds(0.6f);
                var panel = TestWorld.GetField<GameObject>(overview, "overviewPanel");
                Check("[UI] 종합 현황판 열림", panel != null && panel.activeInHierarchy);
                if (panel != null) UiState("종합 현황", panel.transform);
                overview.HideOverview();
                yield return RealSeconds(0.4f);
            }

            Section("U5. 건설 메뉴 — 분류별 목록");
            var ui = Object.FindObjectOfType<BuildingUIManager>(true);
            if (ui == null) Note("BuildingUIManager 없음 — 생략");
            else
            {
                var listPanel = TestWorld.GetField<GameObject>(ui, "buildingListPanel");
                var sub = TestWorld.GetField<GameObject>(ui, "buildSubMenuPanel");
                foreach (var (field, name) in new[] { ("btnHousing", "주택"), ("btnFacility", "편의 시설"), ("btnEssential", "필수 시설"), ("btnNimbys", "불쾌 시설"), ("btnInfrastructure", "인프라") })
                {
                    Button btn = null;
                    try { btn = TestWorld.GetField<Button>(ui, field); } catch (Exception) { }
                    if (btn == null) btn = name == "인프라" ? FindButtonByText("인프라") : null;
                    if (btn == null || !btn.gameObject.activeInHierarchy) { Note($"[건설] '{name}' 버튼 없음 — 생략"); continue; }
                    bool threw = false;
                    try { btn.onClick.Invoke(); } catch (Exception e) { threw = true; Check($"[UI] 건설 '{name}' 버튼", false, $"{e.GetType().Name}: {e.Message}"); }
                    yield return RealSeconds(0.5f);
                    if (threw) continue;
                    var shown = listPanel != null && listPanel.activeInHierarchy ? listPanel.transform : sub != null && sub.activeInHierarchy ? sub.transform : null;
                    Check($"[UI] 건설 '{name}' → 목록(또는 크기 메뉴) 열림", shown != null);
                    if (shown != null) UiState($"건설 목록 — {name}", shown);
                    try { ui.CloseBuildMenu(); } catch (Exception) { }
                    yield return RealSeconds(0.3f);
                }
            }

            Section("U6. 건물 정보창 · 일괄 철거");
            var house = PlaceWithRoad("house", 30, 20, "uiHouse");
            Check("[UI] 정보창 확인용 주택 설치", house != null);
            yield return Frames(2);
            if (ui != null && house != null && TryOpenBuildingInfo(ui, house, "UI 화면 검사"))
            {
                yield return RealSeconds(0.6f);
                var info = ui.actionPanel != null && ui.actionPanel.activeInHierarchy ? ui.actionPanel : ui.infoPanel;
                Check("[UI] 건물 클릭 → 정보창(또는 버튼 묶음) 열림", info != null && info.activeInHierarchy);
                if (info != null && info.activeInHierarchy) UiState("건물 정보창", info.transform);
                if (ui.btnInfo != null && ui.btnInfo.gameObject.activeInHierarchy)
                {
                    try { ui.btnInfo.onClick.Invoke(); } catch (Exception e) { Check("[UI] 정보 버튼", false, e.Message); }
                    yield return RealSeconds(0.6f);
                    if (ui.infoPanel != null && ui.infoPanel.activeInHierarchy) UiState("건물 정보 상세", ui.infoPanel.transform);
                }
                try { ui.CloseAllUI(); } catch (Exception) { }
                yield return RealSeconds(0.3f);
            }
            var bulk = BulkDemolitionManager.Instance;
            var overlay = Object.FindObjectOfType<BulkDemolitionOverlay>(true);
            if (bulk != null && house != null && bulk.Enter())
            {
                bulk.ToggleAt(house.OriginGridPos);
                yield return Frames(2);
                if (overlay != null && overlay.Bar != null && overlay.Bar.gameObject.activeInHierarchy) UiState("일괄 철거 — 선택 띠", overlay.Bar);
                if (overlay != null)
                {
                    overlay.OpenConfirm();
                    yield return Frames(2);
                    Check("[UI] 일괄 철거 확인 창 열림", overlay.IsConfirmOpen);
                    if (overlay.IsConfirmOpen) UiState("일괄 철거 — 확인 창", overlay.ConfirmWindow.transform);
                    overlay.CloseConfirm();
                }
                bulk.Exit();
                yield return Frames(2);
            }
            else Note("일괄 철거 매니저가 없거나 켤 수 없음 — 생략");

            Section("U7. 대화창 인물 그림");
            yield return PortraitScreens();

            Section("U8. 모은 UI 문제");
            Note($"화면 {_uiStates}개 검사, 스크린샷 u01~u{_uiShot:00}");
            int total = 0;
            foreach (var kv in _uiIssues.OrderBy(k => k.Key))
            {
                total += kv.Value.Count;
                Note($"⚠ {kv.Key} {kv.Value.Count}개");
                foreach (var item in kv.Value.Take(25)) Note("　" + item);
                if (kv.Value.Count > 25) Note($"　… 외 {kv.Value.Count - 25}개");
            }
            Note($"UI_ISSUES total={total} " + string.Join(" ", _uiIssues.Select(k => $"{k.Key.Replace(' ', '_')}={k.Value.Count}")));
        }

        /// <summary>인물마다 대사를 띄워 대화창 오른쪽에 그 인물 그림이 나오는지 확인하고 촬영 (사용자 요청 2026-12-16, 매 회차)</summary>
        private static IEnumerator PortraitScreens()
        {
            var dlg = InfraTown.EventSystem.DialogueEventManager.Instance;
            var win = Object.FindObjectOfType<InfraTown.EventSystem.DialogueWindow>(true);
            if (dlg == null || win == null) { Note("대화 매니저나 대화창(DialogueWindow)이 없음 — 생략"); yield break; }
            var portrait = TestWorld.GetField<Image>(win, "portrait");
            bool keepSkip = AutoSkipDialogues;
            AutoSkipDialogues = false;
            var lines = new[]
            {
                ("비서", "사무소 일정 정리해 두었습니다. 오늘은 마을 회관부터 들르시면 됩니다."),
                ("이장님", "서울 양반, 오늘도 나왔구먼. 마을 사람들 얘기 좀 들어 보게."),
                ("마을 꼬마", "아저씨! 학교는 언제 생겨요? 친구들이 다 기다려요!"),
                ("젊은 부부", "병원이 가까이 생기면 저희도 마음이 한결 놓일 것 같아요."),
                ("주인공", "다들 고마워요. 하나씩 차근차근 해 볼게요."),
            };
            foreach (var (speaker, text) in lines)
            {
                if (dlg.IsPlaying) dlg.Skip();
                yield return Frames(1);
                bool played = dlg.Play(speaker, text);
                yield return RealSeconds(0.2f);
                dlg.RevealCurrentLine();
                yield return Frames(2);
                var expected = dlg.GetCharacterPortrait(speaker);
                bool hero = speaker == "주인공";
                bool visible = portrait != null && portrait.gameObject.activeInHierarchy && portrait.sprite != null;
                bool ok = hero ? !visible : visible && portrait.sprite == expected;
                Check($"[대화창 그림] {speaker}" + (hero ? " — 그림 없음" : " — 자기 그림"), played && ok,
                    $"재생 {played}, 그림 {(visible ? portrait.sprite.name : "숨김")}, 기대 {(hero ? "없음" : expected != null ? expected.name : "null")}");
                if (visible && !hero) Check($"[대화창 그림] {speaker} 그림 비율 유지 (늘어나지 않음)", portrait.preserveAspect);
                UiState($"대화창 — {speaker}", win.GetComponentInParent<Canvas>() != null ? win.GetComponentInParent<Canvas>().transform : win.transform); // 대화창이 뒤 HUD를 가리는 건 정상이라 대화창 안만
                if (dlg.IsPlaying) dlg.Skip();
                yield return Frames(2);
            }
            AutoSkipDialogues = keepSkip;
        }

        private static Button FindButtonByText(string text) =>
            Object.FindObjectsOfType<Button>(false).FirstOrDefault(b => b.GetComponentInChildren<TMP_Text>(true)?.text?.Contains(text) == true);

        // ───────────── 도움말 ─────────────
        private static IEnumerator HelpScreens()
        {
            var window = Object.FindObjectOfType<ConstructionHelpWindow>(true);
            if (window == null) { Note("이 씬에는 도움말 창이 없음 — 생략"); yield break; }
            var launcher = TestWorld.GetField<Button>(window, "launcher");
            if (launcher == null || !launcher.gameObject.activeInHierarchy) { Check("[도움말] [?] 버튼 보임", false); yield break; }
            launcher.onClick.Invoke();
            yield return Frames(2);
            Check("[도움말] [?] → 창 열림", ConstructionHelpWindow.IsOpen);
            if (!ConstructionHelpWindow.IsOpen) yield break;

            var groups = TestWorld.GetField<Button[]>(window, "groupButtons");
            var topics = TestWorld.GetField<Button[][]>(window, "topicButtons");
            var title = TestWorld.GetField<TextMeshProUGUI>(window, "title");
            var close = TestWorld.GetField<Button>(window, "closeButton");
            var helpRoot = title.canvas != null ? title.canvas.transform : window.transform; // 창 컴포넌트는 HUD 쪽에 붙어 있어 도움말 캔버스를 따로 씀
            var texts = new Dictionary<string, string>(); // 항목 → 화면에 보인 글 전부
            for (int g = 0; g < groups.Length; g++)
            {
                groups[g].onClick.Invoke();
                yield return Frames(1);
                for (int t = 0; t < topics[g].Length; t++)
                {
                    topics[g][t].onClick.Invoke();
                    yield return Frames(2);
                    string name = title.text;
                    texts[name] = string.Join("\n", helpRoot.GetComponentsInChildren<TMP_Text>(false).Where(x => x.isActiveAndEnabled).Select(x => x.text));
                    UiState($"도움말 — {name}", helpRoot);
                }
            }
            Note($"[도움말] 항목 {texts.Count}개 읽음");
            HelpFacts(texts);
            close.onClick.Invoke();
            yield return Frames(2);
        }

        /// <summary>도움말에 적힌 숫자·규칙이 지금 게임 값과 같은지 (기획·밸런스가 바뀌면 여기서 걸림)</summary>
        private static void HelpFacts(Dictionary<string, string> texts)
        {
            string T(string topic) => texts.TryGetValue(topic, out var s) ? s : null;
            void Fact(string topic, string what, string must)
            {
                string body = T(topic);
                if (body == null) { Check($"[도움말 내용] '{topic}' 항목이 있음", false, "항목 없음"); return; }
                bool ok = Normalize(body).Contains(Normalize(must));
                Check($"[도움말 내용] {topic}: {what} — '{must}'", ok, ok ? null : $"화면 글: {Cut(body.Replace("\n", " "), 200)}");
            }
            var spec = SpecBuildings().Where(d => d.category != BuildingType.Infrastructure).ToList();
            var build = spec.Select(d => d.constructionWeeks).Where(w => w > 0).Distinct().OrderBy(w => w).ToList();
            var demo = spec.Select(d => d.demolitionWeeks).Where(w => w > 0).ToList();
            if (build.Count > 0) Fact("공사 기간", "건물 공사 기간", string.Join(", ", build.Take(build.Count - 1).Select(w => $"{w}주")) + (build.Count > 1 ? " 또는 " : "") + $"{build.Last()}주");
            if (demo.Count > 0) Fact("철거 기간", "철거 기간", $"{demo.Min()}~{demo.Max()}주");
            Fact("인구와 만족도", "주민이 들어오는 만족도", "50% 이상"); // PopulationManager 주간 유입 기준 (코드 상수)
            var time = TimeManager.Instance;
            if (time != null) Fact("시간과 계절", "1달 넘기기 주 수", $"최대 {time.SkipWeeks}주");
            Fact("시간과 계절", "가장 빠른 배속", "3배속");
            var o = GameOutcomeManager.Instance;
            if (o != null)
            {
                Fact("목표와 엔딩", "해피엔딩 운영 기간", $"{o.VictoryWeeks / TimeManager.WeeksPerYear}년");
                Fact("목표와 엔딩", "해피엔딩 '좋음' 주택 비율", $"{Mathf.RoundToInt(o.RequiredGoodRatio * 100)}% 이상");
                Fact("목표와 엔딩", "해피엔딩 유지 주", $"{o.RequiredGoodStreakWeeks}주 연속");
                if (o.RequiredPopulation > 0) Fact("목표와 엔딩", "해피엔딩 인구", $"{o.RequiredPopulation:N0}명");
                Fact("목표와 엔딩", "배드엔딩 만족도 기준", $"{o.DefeatSatisfactionThreshold:F0}% 이하");
                Fact("목표와 엔딩", "배드엔딩 판정 기간", $"최근 {o.DefeatWindowWeeks}주 가운데 {o.DefeatBadStreakWeeks}주");
            }
        }

        // 사용자 확인 2026-12-16: 자금 = 만 원, 전기 = kW, 가스 = kg. 숫자 뒤 '원'(만 원이 아닌 것)·KW/Kw/kw·KG/Kg를 잡음
        private static readonly Regex UnitWrong = new Regex(@"[0-9][0-9,]*\s*(?<!만\s?)원|[0-9][0-9,]*\s*(KW|Kw|kw)\b|[0-9][0-9,]*\s*(KG|Kg)\b");

        private static string Cut(string s, int n) { s = Normalize(s); return s.Length > n ? s.Substring(0, n) + "..." : s; }

        private static string Normalize(string s) => Regex.Replace(Regex.Replace(s ?? "", "<[^>]+>", ""), @"\s+", " ");

        private static List<BuildingData> SpecBuildings()
        {
            var list = new List<BuildingData>();
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:BuildingData", new[] { SpecFolder }))
            {
                var d = UnityEditor.AssetDatabase.LoadAssetAtPath<BuildingData>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (d != null && !UnityEditor.AssetDatabase.GetAssetPath(d).Contains("_2Park1")) list.Add(d);
            }
            return list;
        }

        // ───────────── ESC 메뉴 ─────────────
        private static IEnumerator PauseMenuScreens()
        {
            var menu = Object.FindObjectOfType<GamePauseMenu>(true);
            if (menu == null) { Note("GamePauseMenu 없음 — 생략"); yield break; }
            TestWorld.Invoke(menu, "Open");
            yield return Frames(2);
            Check("[UI] ESC 메뉴 열림", GamePauseMenu.IsOpen);
            if (!GamePauseMenu.IsOpen) yield break;
            var main = TestWorld.GetField<RectTransform>(menu, "_menu");
            UiState("ESC 메뉴", main);
            var save = TestWorld.GetField<RectTransform>(menu, "_saveSlots");
            var load = TestWorld.GetField<RectTransform>(menu, "_loadSlots");
            foreach (var (panel, saving, name) in new[] { (save, true, "저장 칸"), (load, false, "불러오기 칸") })
            {
                if (panel == null) continue;
                bool ok = true;
                try { TestWorld.Invoke(menu, "ShowSlots", panel, saving, ""); } catch (Exception e) { ok = false; Check($"[UI] ESC {name}", false, e.InnerException?.Message ?? e.Message); }
                yield return Frames(2);
                if (ok) { Check($"[UI] ESC {name} 열림", panel.gameObject.activeInHierarchy); UiState($"ESC — {name}", panel); }
                TestWorld.Invoke(menu, "ShowMainMenu");
                yield return Frames(1);
            }
            var settings = TestWorld.GetField<RectTransform>(menu, "_settings");
            if (settings != null)
            {
                TestWorld.Invoke(menu, "ShowSettings", true);
                yield return Frames(2);
                UiState("ESC — 게임 설정", settings);
                TestWorld.Invoke(menu, "ShowMainMenu");
                yield return Frames(1);
            }
            var town = TestWorld.GetField<object>(menu, "_townFeatures");
            if (town != null)
            {
                bool shown = true;
                try { TestWorld.Invoke(menu, "ShowGoals"); } catch (Exception e) { shown = false; Check("[UI] 마을 목표 창", false, e.InnerException?.Message ?? e.Message); }
                yield return Frames(2);
                if (shown)
                {
                    var goalText = TestWorld.GetField<TMP_Text>(town, "_goalText");
                    var goals = TestWorld.GetField<RectTransform>(town, "_goals");
                    if (goals != null) UiState("ESC — 마을 목표", goals);
                    var o = GameOutcomeManager.Instance;
                    if (goalText != null && o != null)
                    {
                        string g = Normalize(goalText.text);
                        Note($"[마을 목표] {g}");
                        Check("[마을 목표 내용] 운영 기간 목표 주 수", g.Contains($"{o.VictoryWeeks:N0}주"), g);
                        Check("[마을 목표 내용] '좋음' 비율 목표", g.Contains($"{o.RequiredGoodRatio:P0}"), g);
                        if (o.RequiredPopulation > 0) Check("[마을 목표 내용] 인구 목표", g.Contains($"{o.RequiredPopulation:N0}명"), g);
                        Check("[마을 목표 내용] 배드엔딩 규칙 (기준·최근 N주 중 M주)",
                            g.Contains($"{o.DefeatSatisfactionThreshold:F0}%") && g.Contains($"/ {o.DefeatBadStreakWeeks}주") && g.Contains($"최근 {o.DefeatWindowWeeks}주"), g);
                    }
                    TestWorld.Invoke(menu, "ShowMainMenu");
                    yield return Frames(1);
                }
            }
            TestWorld.Invoke(menu, "Resume");
            yield return Frames(2);
            Check("[UI] ESC 메뉴 닫힘", !GamePauseMenu.IsOpen);
        }

        // ───────────── 화면 하나 검사 ─────────────
        /// <summary>root 아래(없으면 화면 전체)의 켜진 글자·버튼을 검사해 _uiIssues에 모으고 촬영</summary>
        private static void UiState(string state, Transform root)
        {
            _uiStates++;
            Canvas.ForceUpdateCanvases();
            bool Under(Component c) => root == null || c.transform == root || c.transform.IsChildOf(root);
            void Add(string kind, string item)
            {
                if (!_uiIssues.TryGetValue(kind, out var list)) _uiIssues[kind] = list = new List<string>();
                string key = item;
                int i = list.FindIndex(x => x.StartsWith(key));
                if (i < 0) list.Add($"{key}  [{state}]");
            }

            foreach (var t in Object.FindObjectsOfType<TMP_Text>(false).Where(x => x.isActiveAndEnabled && Under(x)))
            {
                string text = t.text ?? "";
                if (text.Trim().Length == 0) continue;
                if (t.font == null) { Add("글꼴 없음", PathOf(t.transform)); continue; }
                if (!t.font.HasCharacters(StripTags(text), out uint[] missing, true, false) && missing != null && missing.Length > 0)
                    Add("없는 글자(빈칸으로 보임)", $"{PathOf(t.transform)} — {string.Join(" ", missing.Distinct().Select(u => $"'{char.ConvertFromUtf32((int)u)}'(U+{u:X4})"))}");
                foreach (Match m in UnitWrong.Matches(Normalize(text))) Add("단위 표기 (자금 만 원·전기 kW·가스 kg)", $"{PathOf(t.transform)} — \"{m.Value.Trim()}\"");
                t.ForceMeshUpdate();
                if (t.isTextOverflowing) Add("글자 넘침", $"{PathOf(t.transform)} — \"{Cut(text.Replace("\n", " "), 50)}\"");
            }

            var screen = new Rect(0, 0, Screen.width, Screen.height);
            var rects = new List<(Selectable s, Rect r)>();
            foreach (var s in Object.FindObjectsOfType<Selectable>(false).Where(x => x.isActiveAndEnabled && x.interactable && Under(x)))
            {
                var rt = s.transform as RectTransform;
                var canvas = s.GetComponentInParent<Canvas>();
                if (rt == null || canvas == null || !canvas.isActiveAndEnabled) continue;
                var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                var c = new Vector3[4];
                rt.GetWorldCorners(c);
                var a = RectTransformUtility.WorldToScreenPoint(cam, c[0]);
                var b = RectTransformUtility.WorldToScreenPoint(cam, c[2]);
                var r = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
                if (r.width < 1f || r.height < 1f) continue;
                if (!r.Overlaps(screen)) Add("화면 밖 버튼", $"{PathOf(s.transform)} — 완전히 밖");
                else if (r.xMin < -1 || r.yMin < -1 || r.xMax > screen.width + 1 || r.yMax > screen.height + 1) Add("화면 밖 버튼", $"{PathOf(s.transform)} — 일부 밖 (버튼 {r.xMin:F0},{r.yMin:F0}~{r.xMax:F0},{r.yMax:F0} / 화면 {screen.width:F0}x{screen.height:F0})");
                rects.Add((s, r));
                // 가운데를 눌렀을 때 맨 위에 맞는 것이 이 버튼(또는 그 자식)인지
                var es = UnityEngine.EventSystems.EventSystem.current;
                if (es != null && r.Overlaps(screen))
                {
                    var hits = new List<RaycastResult>();
                    es.RaycastAll(new PointerEventData(es) { position = r.center }, hits);
                    if (hits.Count > 0)
                    {
                        var top = hits[0].gameObject.transform;
                        if (top != s.transform && !top.IsChildOf(s.transform) && !s.transform.IsChildOf(top))
                            Add("가려서 눌리지 않는 버튼", $"{PathOf(s.transform)} ← 위에 '{PathOf(top)}'");
                    }
                }
            }
            for (int i = 0; i < rects.Count; i++)
                for (int j = i + 1; j < rects.Count; j++)
                {
                    var (s1, r1) = rects[i]; var (s2, r2) = rects[j];
                    if (s1.transform.IsChildOf(s2.transform) || s2.transform.IsChildOf(s1.transform)) continue;
                    if (s1 is Scrollbar || s2 is Scrollbar || s1 is Slider || s2 is Slider) continue;
                    var inter = Rect.MinMaxRect(Mathf.Max(r1.xMin, r2.xMin), Mathf.Max(r1.yMin, r2.yMin), Mathf.Min(r1.xMax, r2.xMax), Mathf.Min(r1.yMax, r2.yMax));
                    if (inter.width <= 0 || inter.height <= 0) continue;
                    float ratio = inter.width * inter.height / Mathf.Min(r1.width * r1.height, r2.width * r2.height);
                    if (ratio >= 0.3f) Add("겹친 버튼(30% 이상)", $"{PathOf(s1.transform)} ↔ {PathOf(s2.transform)} ({ratio:P0})");
                }
            _uiShot++;
            ShotScreen($"u{_uiShot:00}_{Regex.Replace(state, @"[^0-9A-Za-z가-힣]+", "_").Trim('_')}");
        }
    }
}
