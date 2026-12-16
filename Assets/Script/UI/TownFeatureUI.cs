using System.Collections.Generic;
using InfraTown.Core;
using InfraTown.EventSystem;
using InfraTown.Population;
using InfraTown.Satisfaction;
using InfraTown.Save;
using InfraTown.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static InfraTown.UI.GamePauseMenu;
using UIEventSystem = UnityEngine.EventSystems.EventSystem;

namespace InfraTown.UI
{
    internal sealed class TownFeatureUI
    {
        private readonly DialogueTriggers _triggers;
        private readonly RectTransform _goals;
        private readonly TMP_Text _goalText;
        private readonly Button _goalBack;
        private readonly RectTransform _modal;
        private readonly RectTransform _namePanel;
        private readonly TMP_InputField _nameInput;
        private readonly TMP_Text _nameError;
        private readonly RectTransform _endingPanel;
        private readonly TMP_Text _endingText;
        private readonly TMP_Text _endingError;
        private readonly Button _continueButton;
        private readonly Button _titleButton;
        private readonly RectTransform _saveNotice;
        private readonly TMP_Text _saveText;
        private GameOutcomeManager _outcome;
        private AutoSaveManager _autoSave;
        private GameResult _pendingEnding;
        private float _hideSaveNoticeAt;

        public bool GoalsVisible => _goals.gameObject.activeSelf;

        public TownFeatureUI(Transform owner, RectTransform pauseBackdrop, DialogueTriggers triggers,
            MenuSkin skin, UnityEngine.Events.UnityAction closeGoals)
        {
            _triggers = triggers;
            _triggers.OnPlayerNameRequested += ShowName;

            _goals = CreatePanel(pauseBackdrop, "마을 목표", 494, skin);
            _goals.sizeDelta = new Vector2(620, 494);
            _goalText = MakeText(_goals, skin, 548, 286, -2, 24);
            _goalText.alignment = TextAlignmentOptions.MidlineLeft;
            _goalBack = CreateButton(_goals, "뒤로", -189, closeGoals, 54, skin);
            UiAccessibility.Attach(_goals, fitWindow: true);
            HideGoals();

            var canvas = new GameObject("Town Feature Canvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.transform.SetParent(owner, false);
            var overlay = canvas.GetComponent<Canvas>();
            overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            overlay.sortingOrder = 1050;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            _modal = SetFill(CreateRect(canvas.transform, "Town Modal"));
            AddImage(_modal, new Color(0f, 0f, 0f, 0.64f), true);

            _namePanel = CreatePanel(_modal, "주인공 이름", 380, skin);
            _namePanel.sizeDelta = new Vector2(510, 380);
            MakeText(_namePanel, skin, 410, 46, 75, 22).text = "마을에서 사용할 이름을 입력해 주세요.";
            _nameInput = CreateNameInput(_namePanel);
            _nameError = MakeText(_namePanel, skin, 410, 42, -32, 19);
            var confirm = CreateButton(_namePanel, "이름 확인", -89, () => SubmitName(_nameInput.text), 50, skin);
            var useDefault = CreateButton(_namePanel, "기본 이름으로 시작", -147,
                () => SubmitName(PlayerProfile.DefaultName), 50, skin);
            _nameInput.onSubmit.AddListener(SubmitName);
            LinkNavigation(_nameInput, confirm, useDefault);
            UiAccessibility.Attach(_namePanel, fitWindow: true);
            _namePanel.gameObject.SetActive(false);

            _endingPanel = CreatePanel(_modal, "마을 운영 결과", 410, skin);
            _endingPanel.sizeDelta = new Vector2(570, 410);
            _endingText = MakeText(_endingPanel, skin, 500, 124, 38, 26);
            _continueButton = CreateButton(_endingPanel, "마을 계속 운영하기", -66, ContinuePlaying, 54, skin);
            _titleButton = CreateButton(_endingPanel, "타이틀 화면으로", -129, ReturnToTitle, 54, skin);
            _endingError = MakeText(_endingPanel, skin, 490, 35, -179, 19);
            UiAccessibility.Attach(_endingPanel, fitWindow: true);
            _endingPanel.gameObject.SetActive(false);
            _modal.gameObject.SetActive(false);

            _saveNotice = CreateRect(canvas.transform, "Auto Save Status", 350, 52);
            _saveNotice.anchorMin = _saveNotice.anchorMax = new Vector2(0.28f, 1f);
            _saveNotice.anchoredPosition = new Vector2(0, -140);
            var noticeBackground = AddImage(_saveNotice, new Color32(26, 43, 38, 240));
            if (skin?.IsConfigured == true)
            {
                noticeBackground.sprite = skin.button;
                noticeBackground.type = Image.Type.Sliced;
                noticeBackground.color = Color.white;
            }
            _saveText = MakeText(_saveNotice, skin, 328, 44, 0, 21);
            UiAccessibility.Attach(_saveNotice);
            _saveNotice.gameObject.SetActive(false);
            BindOutcome();
        }

        public bool Refresh()
        {
            BindOutcome();
            if (_autoSave == null && AutoSaveManager.Instance != null)
            {
                _autoSave = AutoSaveManager.Instance;
                _autoSave.OnAutoSaved += ShowSaveSuccess;
                _autoSave.OnAutoSaveFailed += ShowSaveFailure;
            }
            if (_saveNotice.gameObject.activeSelf && Time.unscaledTime >= _hideSaveNoticeAt)
                _saveNotice.gameObject.SetActive(false);

            if (_namePanel.gameObject.activeSelf && !_triggers.IsWaitingForPlayerName)
                _namePanel.gameObject.SetActive(false);

            // Loaded saves restore the result without raising OnGameEnded.
            GameResult result = _outcome != null && (_outcome.IsVictoryChoicePending || _outcome.IsGameOver)
                ? _outcome.Result : GameResult.None;
            if (result != _pendingEnding) QueueEnding(result);
            if (_pendingEnding != GameResult.None && !IsOpen && !SaveSystem.HasPendingLoad &&
                DialogueEventManager.Instance?.IsBusy != true && !_endingPanel.gameObject.activeSelf)
                ShowEnding(_pendingEnding);

            bool visible = _namePanel.gameObject.activeSelf || _endingPanel.gameObject.activeSelf;
            if (_modal.gameObject.activeSelf != visible) _modal.gameObject.SetActive(visible);
            return visible;
        }

        private void BindOutcome()
        {
            var current = GameOutcomeManager.Instance;
            if (_outcome == current) return;
            if (_outcome != null) _outcome.OnGameEnded -= QueueEnding;
            _outcome = current;
            if (_outcome != null) _outcome.OnGameEnded += QueueEnding;
        }

        public void Dispose()
        {
            if (_triggers != null) _triggers.OnPlayerNameRequested -= ShowName;
            if (_outcome != null) _outcome.OnGameEnded -= QueueEnding;
            if (_autoSave == null) return;
            _autoSave.OnAutoSaved -= ShowSaveSuccess;
            _autoSave.OnAutoSaveFailed -= ShowSaveFailure;
        }

        public void ShowGoals()
        {
            if (_outcome == null) _goalText.text = "마을 목표를 불러올 수 없어요.";
            else if (_outcome.IsFreePlay) _goalText.text = "마을 목표를 달성했어요. 자유롭게 운영할 수 있어요.";
            else
            {
                var missing = new List<string>();
                foreach (var service in _outcome.GetMissingRequiredServices())
                    missing.Add(ServiceName(service));
                float goodRatio = SatisfactionManager.Instance?.GoodHousingRatio ?? 0f;
                string facilities = missing.Count == 0 ? "모두 설치 완료" : "설치 필요: " + string.Join(", ", missing);
                int population = PopulationManager.Instance?.CurrentPopulation ?? 0;
                string populationGoal = _outcome.RequiredPopulation > 0
                    ? $"\n인구 {population:N0} / {_outcome.RequiredPopulation:N0}명" : "";
                _goalText.text = $"운영 기간 {_outcome.WeeksElapsed:N0} / {_outcome.VictoryWeeks:N0}주\n" +
                    $"만족도 ‘좋음’ 주택 {goodRatio:P0} / 목표 {_outcome.RequiredGoodRatio:P0}\n" +
                    $"목표 비율 유지 {_outcome.GoodStreakWeeks} / {_outcome.RequiredGoodStreakWeeks}주\n" +
                    $"필수 시설  {facilities}{populationGoal}\n\n" +
                    $"만족도 {_outcome.DefeatSatisfactionThreshold:F0}% 이하인 주 {_outcome.BadStreakWeeks} / {_outcome.DefeatBadStreakWeeks}주 (최근 {_outcome.DefeatWindowWeeks}주 중)"; // 자체 QA 2026-12-16: 패배 규칙이 '최근 24주 중 12주'로 바뀜 (예전 '12주 연속')
            }
            _goals.gameObject.SetActive(true);
            UIEventSystem.current?.SetSelectedGameObject(_goalBack.gameObject);
        }

        public void HideGoals() => _goals.gameObject.SetActive(false);

        private void ShowName()
        {
            _nameError.text = "";
            _nameInput.SetTextWithoutNotify("");
            _modal.gameObject.SetActive(true);
            _namePanel.gameObject.SetActive(true);
            if (IsOpen) return;
            UIEventSystem.current?.SetSelectedGameObject(_nameInput.gameObject);
            _nameInput.ActivateInputField();
        }

        private void SubmitName(string name)
        {
            if (!_triggers.IsWaitingForPlayerName || IsOpen ||
                !string.IsNullOrEmpty(Input.compositionString)) return;
            if (!_triggers.SubmitPlayerName(name, out string error))
            {
                _nameError.text = error;
                return;
            }
            _namePanel.gameObject.SetActive(false);
            _modal.gameObject.SetActive(false);
            UIEventSystem.current?.SetSelectedGameObject(null);
        }

        private void QueueEnding(GameResult result)
        {
            _pendingEnding = result;
            _endingPanel.gameObject.SetActive(false);
        }

        private void ShowEnding(GameResult result)
        {
            BuildingUIManager.Instance?.CancelConstruction();
            BuildingUIManager.Instance?.HideBuildingDetailsImmediately();
            bool victory = result == GameResult.Victory;
            string summary = victory ? "마을 목표를 달성했어요." : "마을 만족도가 오랫동안 낮아 운영이 종료됐어요.";
            _endingText.text = $"{summary}\n운영 기간 {_outcome.WeeksElapsed:N0}주";
            _endingError.text = "";
            _continueButton.gameObject.SetActive(victory);
            LinkNavigation(victory ? new Selectable[] { _continueButton, _titleButton } : new Selectable[] { _titleButton });
            _modal.gameObject.SetActive(true);
            _endingPanel.gameObject.SetActive(true);
            UIEventSystem.current?.SetSelectedGameObject((victory ? _continueButton : _titleButton).gameObject);
        }

        private void ContinuePlaying()
        {
            if (!_outcome.ContinueAfterVictory()) return;
            QueueEnding(GameResult.None);
            _modal.gameObject.SetActive(false);
            UIEventSystem.current?.SetSelectedGameObject(null);
        }

        private void ReturnToTitle()
        {
            if (!_outcome.ReturnToTitle()) _endingError.text = "타이틀 화면을 열 수 없어요.";
        }

        private void ShowSaveSuccess() => ShowSaveNotice("자동 저장 완료", 1.8f);
        private void ShowSaveFailure(string _) => ShowSaveNotice("자동 저장 실패. 직접 저장해 주세요.", 5f);

        private void ShowSaveNotice(string text, float duration)
        {
            _saveText.text = text;
            _hideSaveNoticeAt = Time.unscaledTime + duration;
            _saveNotice.gameObject.SetActive(true);
        }

        private static TMP_Text MakeText(Transform parent, MenuSkin skin, float width, float height, float y, float size)
        {
            var label = CreateLabel(CreateRect(parent, "Text", width, height, 0, y), "", size);
            if (skin?.IsConfigured == true) label.color = new Color32(48, 57, 41, 255);
            label.overflowMode = TextOverflowModes.Truncate;
            return label;
        }

        private static TMP_InputField CreateNameInput(RectTransform panel)
        {
            var rect = CreateRect(panel, "Name Input", 350, 54, 0, 18);
            var background = AddImage(rect, new Color32(250, 248, 235, 255), true);
            var viewport = SetFill(CreateRect(rect, "Viewport"));
            viewport.offsetMin = new Vector2(14, 2);
            viewport.offsetMax = new Vector2(-14, -2);
            viewport.gameObject.AddComponent<RectMask2D>();

            var text = CreateLabel(SetFill(CreateRect(viewport, "Input Text")), "", 26);
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.color = new Color32(41, 49, 34, 255);
            text.richText = false;
            var hint = CreateLabel(SetFill(CreateRect(viewport, "Placeholder")), "이름 입력 (최대 10글자)", 23);
            hint.alignment = text.alignment;
            hint.color = new Color32(80, 88, 75, 255);

            var input = rect.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = background;
            input.textViewport = viewport;
            input.textComponent = text;
            input.placeholder = hint;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.characterLimit = PlayerProfile.MaxNameLength;
            input.richText = false;
            return input;
        }

        internal static string ServiceName(ServiceType service)
        {
            switch (service)
            {
                case ServiceType.Hospital: return "병원";
                case ServiceType.School: return "학교";
                case ServiceType.FireStation: return "소방서";
                case ServiceType.Police: return "경찰서";
                case ServiceType.Convenience: return "편의점";
                default: return service.ToString();
            }
        }
    }
}
