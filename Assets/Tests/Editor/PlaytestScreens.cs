using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using InfraTown.Core;
using InfraTown.TimeSystem;
using InfraTown.UI;

namespace InfraTown.Tests.Playtest
{
    /// <summary>
    /// 화면에 실제로 어떻게 나오는지 확인 (사용자 요청 2026-12-16):
    /// 엔딩 화면(팀원 1 TownFeatureUI '마을 운영 결과')과 도움말 창(팀원 1 ConstructionHelpWindow)을 실제 버튼(onClick)으로 열고 넘기며 촬영.
    /// 팀원 UI 파일은 건드리지 않고 이름·필드로 찾는다. 해당 UI가 없는 씬이면 생략하고 보고서에 적는다.
    /// </summary>
    public static partial class PlaytestRunner
    {
        private const string EndingPanelName = "마을 운영 결과";
        private const string ContinueLabel = "마을 계속 운영하기";
        private const string TitleLabel = "타이틀 화면으로";

        private static Transform FindEndingPanel()
        {
            var canvas = Object.FindObjectsOfType<Canvas>(true).FirstOrDefault(c => c != null && c.name == "Town Feature Canvas");
            return canvas?.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == EndingPanelName);
        }

        private static Button FindChildButton(Transform root, string name) =>
            root?.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == name);

        /// <summary>
        /// 엔딩 화면이 뜨는지, 문구·버튼이 결과에 맞는지 확인하고 촬영. 해피엔딩이면 [마을 계속 운영하기]를 실제로 눌러 결과를 돌려준다
        /// (pressedContinue: 눌렀으면 true). 배드엔딩의 [타이틀 화면으로]는 누르면 씬이 바뀌어 테스트가 끝나므로 눌리는 상태인지만 본다.
        /// </summary>
        private static IEnumerator EndingUiCheck(GameResult expected, string shotName, System.Action<bool> pressedContinue = null)
        {
            var panel = FindEndingPanel();
            if (panel == null)
            {
                Note("[엔딩 화면] 이 씬에는 엔딩 화면(팀원 1 TownFeatureUI, ESC 메뉴와 함께 생김)이 없음 — 화면 확인 생략");
                pressedContinue?.Invoke(false);
                yield break;
            }

            // 엔딩 대사(DialogueTriggers)가 끝난 다음에 창이 뜬다 — 대사는 플레이어처럼 넘김(AutoSkipDialogues)
            double until = UnityEditor.EditorApplication.timeSinceStartup + 5;
            while (!panel.gameObject.activeInHierarchy && UnityEditor.EditorApplication.timeSinceStartup < until) yield return null;
            yield return Frames(2);

            string label = expected == GameResult.Victory ? "해피엔딩" : "배드엔딩";
            Check($"[엔딩 화면] {label} → '{EndingPanelName}' 창이 뜸", panel.gameObject.activeInHierarchy,
                panel.gameObject.activeInHierarchy ? null : EndingUiDiagnosis());
            if (!panel.gameObject.activeInHierarchy) { pressedContinue?.Invoke(false); yield break; }

            var outcome = GameOutcomeManager.Instance;
            string text = string.Join(" / ", panel.GetComponentsInChildren<TMP_Text>(true)
                .Where(t => t.gameObject.activeInHierarchy && t.GetComponentInParent<Button>() == null && !string.IsNullOrWhiteSpace(t.text))
                .Select(t => t.text.Replace("\n", " ")));
            Note($"[엔딩 화면] 문구: {text}");
            string expectedLine = expected == GameResult.Victory ? "마을 목표를 달성했어요" : "운영이 종료됐어요";
            Check($"[엔딩 화면] {label} 문구 ('{expectedLine}')", text.Contains(expectedLine), text);
            Check("[엔딩 화면] 운영 기간(주)이 엔딩 판정과 같음", outcome != null && text.Contains($"운영 기간 {outcome.WeeksElapsed:N0}주"),
                $"판정 {outcome?.WeeksElapsed}주");

            var cont = FindChildButton(panel, ContinueLabel);
            var title = FindChildButton(panel, TitleLabel);
            bool contShown = cont != null && cont.gameObject.activeInHierarchy && cont.interactable;
            bool titleShown = title != null && title.gameObject.activeInHierarchy && title.interactable;
            if (expected == GameResult.Victory)
                Check("[엔딩 화면] 해피엔딩: [마을 계속 운영하기]·[타이틀 화면으로] 둘 다 보이고 눌림", contShown && titleShown,
                    $"계속 {contShown}, 타이틀 {titleShown}");
            else
                Check("[엔딩 화면] 배드엔딩: [타이틀 화면으로]만 (계속하기 없음 = 게임 오버)", titleShown && !(cont != null && cont.gameObject.activeInHierarchy),
                    $"계속 {(cont != null && cont.gameObject.activeInHierarchy)}, 타이틀 {titleShown}");
            Check("[엔딩 화면] 엔딩 창이 떠 있는 동안 시간 정지", TimeManager.Instance.IsEventPaused);
            ShotScreen(shotName);

            if (expected == GameResult.Victory && contShown)
            {
                Note($"[엔딩 화면] [{ContinueLabel}] 누름");
                cont.onClick.Invoke();
                yield return Frames(3);
                Check("[엔딩 화면] [마을 계속 운영하기] → 창이 닫히고 계속 운영", !panel.gameObject.activeInHierarchy && outcome.IsFreePlay && !TimeManager.Instance.IsEventPaused,
                    $"창 {panel.gameObject.activeInHierarchy}, 계속 운영 {outcome.IsFreePlay}, 시간 정지 {TimeManager.Instance.IsEventPaused}");
                pressedContinue?.Invoke(true);
            }
            else pressedContinue?.Invoke(false);
            if (expected == GameResult.Defeat)
                Note("[엔딩 화면] [타이틀 화면으로]는 누르면 Title 씬으로 바뀌어 시나리오가 끝나므로 누르지 않음 (눌리는 상태만 확인)");
        }

        /// <summary>엔딩 창이 안 뜰 때 원인 (TownFeatureUI.Refresh가 창을 띄우는 조건들)</summary>
        private static string EndingUiDiagnosis()
        {
            var menu = Object.FindObjectOfType<GamePauseMenu>(true);
            object features = menu != null ? TestWorld.GetField<object>(menu, "_townFeatures") : null;
            var bound = features != null ? TestWorld.GetField<GameOutcomeManager>(features, "_outcome") : null;
            var dlg = InfraTown.EventSystem.DialogueEventManager.Instance;
            string boundState = features == null ? "엔딩 UI 없음" : ReferenceEquals(bound, null) ? "처음부터 null (UI Start 때 없었음)"
                : bound == null ? $"이미 지워진 매니저(#{bound.GetInstanceID()})" : bound == GameOutcomeManager.Instance ? "지금 것" : $"다른 것(#{bound.GetInstanceID()})";
            return $"엔딩 UI가 붙잡은 판정 매니저: {boundState}, 지금 매니저 #{GameOutcomeManager.Instance?.GetInstanceID()} '{GameOutcomeManager.Instance?.gameObject.name}', " +
                   $"대화 중 {dlg?.IsBusy}(컷씬 대기 {dlg?.IsWaitingForCutscene}), 컷씬 {InfraTown.EventSystem.CutsceneManager.Instance?.IsPlaying}, " +
                   $"ESC 메뉴 {GamePauseMenu.IsOpen}, 불러오기 대기 {InfraTown.Save.SaveSystem.HasPendingLoad}, 결과 {GameOutcomeManager.Instance?.Result}";
        }

        // ───────────────────────── 도움말 창 ─────────────────────────

        /// <summary>[?] 버튼 → 도움말 창의 모든 분류·항목을 차례로 눌러 제목·본문·시연을 확인하고 항목마다 촬영 → 닫기</summary>
        private static IEnumerator HelpWindowCheck()
        {
            var window = Object.FindObjectOfType<ConstructionHelpWindow>(true);
            if (window == null) { Note("[도움말] 이 씬에는 도움말 창(팀원 1 ConstructionHelpWindow — 지금은 2Park 1에만)이 없음 — 확인 생략"); yield break; }

            var launcher = TestWorld.GetField<Button>(window, "launcher");
            Check("[도움말] [?] 버튼이 1달 넘기기 버튼 위에 보이고 눌림", launcher != null && launcher.gameObject.activeInHierarchy && launcher.interactable,
                launcher == null ? "버튼 없음" : $"보임 {launcher.gameObject.activeInHierarchy}, 눌림 {launcher.interactable}");
            if (launcher == null) yield break;
            ShotScreen("h00_help_button");

            bool pausedBefore = TimeManager.Instance.IsEventPaused;
            launcher.onClick.Invoke();
            yield return Frames(2);
            Check("[도움말] [?] → 도움말 창 열림", ConstructionHelpWindow.IsOpen);
            Check("[도움말] 열려 있는 동안 시간 정지", TimeManager.Instance.IsEventPaused);
            if (!ConstructionHelpWindow.IsOpen) yield break;

            var groups = TestWorld.GetField<Button[]>(window, "groupButtons");
            var topics = TestWorld.GetField<Button[][]>(window, "topicButtons");
            var title = TestWorld.GetField<TextMeshProUGUI>(window, "title");
            var instructions = TestWorld.GetField<TextMeshProUGUI>(window, "instructions");
            var demoPage = TestWorld.GetField<RectTransform>(window, "demoPage");
            var sectionHeadings = TestWorld.GetField<TextMeshProUGUI[]>(window, "sectionHeadings");
            var sectionTexts = TestWorld.GetField<TextMeshProUGUI[]>(window, "sectionTexts");
            var playback = TestWorld.GetField<Button>(window, "playbackButton");
            var close = TestWorld.GetField<Button>(window, "closeButton");

            int topicCount = 0, wrongTitle = 0, empty = 0, demos = 0;
            var overflow = new List<string>();
            var contents = new List<string>();
            for (int g = 0; g < groups.Length; g++)
            {
                string groupName = groups[g].GetComponentInChildren<TMP_Text>(true)?.text;
                groups[g].onClick.Invoke();
                yield return Frames(1);
                for (int t = 0; t < topics[g].Length; t++)
                {
                    var button = topics[g][t];
                    string topicName = button.GetComponentInChildren<TMP_Text>(true)?.text;
                    bool visible = button.gameObject.activeInHierarchy;
                    button.onClick.Invoke();
                    yield return Frames(2);
                    topicCount++;
                    if (!visible || title.text != topicName) wrongTitle++;

                    bool hasDemo = demoPage.gameObject.activeInHierarchy;
                    var shown = hasDemo ? new[] { instructions } : sectionHeadings.Concat(sectionTexts).ToArray();
                    if (shown.Any(x => string.IsNullOrWhiteSpace(x.text))) empty++;
                    if (hasDemo) demos++;
                    foreach (var label in shown)
                    {
                        label.ForceMeshUpdate();
                        if (label.isTextOverflowing) overflow.Add($"{groupName}/{topicName}: \"{Short(label.text)}\"");
                    }
                    contents.Add($"{groupName} > {topicName} ({(hasDemo ? "시연" : "글 3칸")}): " +
                        (hasDemo ? Short(instructions.text, 60) : string.Join(" | ", sectionHeadings.Select(h => h.text))));
                    ShotScreen($"h{g + 1}{t + 1:00}_help");
                }
            }
            Note($"[도움말] 항목 {topicCount}개 (분류 {groups.Length}개, 움직이는 시연 {demos}개):");
            foreach (var c in contents) Note("　" + c);
            Check("[도움말] 분류를 누르면 그 항목들이 펼쳐지고, 항목을 누르면 제목이 그 항목으로 바뀜", wrongTitle == 0, $"{wrongTitle}개 다름");
            Check("[도움말] 모든 항목에 본문이 있음 (빈 칸 없음)", empty == 0, $"{empty}개 빈 칸");
            if (overflow.Count > 0) Note($"⚠ [도움말] 글자가 칸을 넘치는 곳 {overflow.Count}개: {string.Join(" / ", overflow.Take(6))}");
            else Check("[도움말] 글자가 칸을 넘치지 않음 (자동 크기 조절 안)", true);

            // 시연 일시정지/재생 버튼 (첫 항목 '건축 기본'은 시연)
            groups[0].onClick.Invoke();
            topics[0][0].onClick.Invoke();
            yield return Frames(1);
            if (playback != null && playback.gameObject.activeInHierarchy)
            {
                var playLabel = playback.GetComponentInChildren<TMP_Text>(true);
                playback.onClick.Invoke();
                string paused = playLabel.text;
                playback.onClick.Invoke();
                Check("[도움말] 시연 [일시정지] ↔ [재생] 버튼", paused == "재생" && playLabel.text == "일시정지", $"{paused} → {playLabel.text}");
            }

            close.onClick.Invoke();
            yield return Frames(2);
            Check("[도움말] [닫기] → 창 닫힘", !ConstructionHelpWindow.IsOpen);
            Check("[도움말] 닫으면 시간 정지가 원래대로", TimeManager.Instance.IsEventPaused == pausedBefore, $"열기 전 {pausedBefore} → {TimeManager.Instance.IsEventPaused}");
        }

        /// <summary>튜토리얼 중에는 [?] 버튼이 숨고, 끝나면 다시 보이는지 (ConstructionHelpWindow.RefreshLauncher)</summary>
        private static bool? HelpLauncherVisible()
        {
            var window = Object.FindObjectOfType<ConstructionHelpWindow>(true);
            var launcher = window != null ? TestWorld.GetField<Button>(window, "launcher") : null;
            return launcher == null ? (bool?)null : launcher.gameObject.activeInHierarchy;
        }

        private static string Short(string s, int n = 40)
        {
            s = (s ?? "").Replace("\n", " ");
            return s.Length <= n ? s : s.Substring(0, n) + "…";
        }
    }
}
