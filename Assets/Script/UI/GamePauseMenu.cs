using System.Collections.Generic;
using InfraTown.EventSystem;
using InfraTown.Save;
using InfraTown.TimeSystem;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UIEventSystem = UnityEngine.EventSystems.EventSystem;

namespace InfraTown.UI
{
    [DefaultExecutionOrder(-50)]
    public class GamePauseMenu : MonoBehaviour
    {
        [SerializeField] private BuildingUIManager buildingUI;
        [SerializeField] private MenuSkin menuSkin;
        [SerializeField] private DialogueTriggers dialogueTriggers;

        [System.Serializable]
        internal sealed class MenuSkin
        {
            public Sprite panel;
            public Sprite header;
            public Sprite button;
            public Sprite selectedButton;
            public Sprite primaryButton;
            public Sprite sliderTrack;
            public Sprite sliderFill;
            public Sprite sliderHandle;

            public bool IsConfigured => panel != null && button != null;
        }

        private const string SensitivityKey = "InfraTown.MouseSensitivity";
        private const string VolumeKey = "InfraTown.MasterVolume";
        private const float DefaultSensitivity = 1f;
        private const float DefaultVolume = 1f;
        private static readonly Color PanelColor = new Color32(16, 27, 38, 255);
        private static readonly Color ButtonColor = new Color32(44, 67, 87, 255);
        private static readonly Color TextColor = new Color32(247, 240, 230, 255);
        private static readonly Color AccentColor = new Color32(92, 142, 112, 255);
        internal static readonly Color MenuInk = new Color32(48, 57, 41, 255);

        public static bool IsOpen { get; private set; }
        internal static bool IsTownModalOpen { get; private set; }
        public static float MouseSensitivity { get; private set; } = DefaultSensitivity;

        private TimeManager _timeManager;
        private GameObject _overlay;
        private RectTransform _menu;
        private RectTransform _menuFocusMarker;
        private RectTransform _settings;
        private Button _resumeButton;
        private Button _settingsButton;
        private Button _backButton;
        private GameObject _previousSelection;
        private RectTransform _saveSlots;
        private RectTransform _loadSlots;
        private bool _loading;
        private TextMeshProUGUI _returnToTitleStatus;
        private TownFeatureUI _townFeatures;
        private Button _goalsButton;
        private System.Action _refreshSettings;
        private UiColorTheme _colorTheme;

        private void Start()
        {
            ReadSettings();
            BuildMenu();
            _colorTheme = new UiColorTheme(gameObject.scene);
        }

        private void Update()
        {
            if (_loading || !Input.GetKeyDown(KeyCode.Escape)) return;
            if (!IsOpen && IsTownModalOpen) return;
            if (buildingUI != null && buildingUI.TryCancelDemolition()) return;
            if (ConstructionHelpWindow.TryCloseOpenWindow()) return;

            if (!IsOpen) Open();
            else if (_townFeatures?.GoalsVisible == true) ReturnFromGoals();
            else if (!_menu.gameObject.activeSelf) ShowMainMenu();
            else Resume();
        }

        private void LateUpdate()
        {
            if (_townFeatures != null) IsTownModalOpen = _townFeatures.Refresh();
            _colorTheme?.Refresh();
            if (_menuFocusMarker == null || !_menu.gameObject.activeInHierarchy) return;

            var selected = UIEventSystem.current?.currentSelectedGameObject;
            bool showMarker = selected != null && selected.transform.parent == _menu;
            _menuFocusMarker.gameObject.SetActive(showMarker);
            if (showMarker)
            {
                var buttonRect = (RectTransform)selected.transform;
                _menuFocusMarker.anchoredPosition = buttonRect.anchoredPosition
                    + Vector2.left * (buttonRect.rect.width * 0.5f + 15f);
            }
        }

        private void Open()
        {
            _timeManager = TimeManager.Instance;
            if (_timeManager == null) return;

            _previousSelection = UIEventSystem.current?.currentSelectedGameObject;
            buildingUI?.CancelConstruction();
            _timeManager.RequestEventPause(this);
            IsOpen = true;
            _overlay.SetActive(true);
            UIEventSystem.current?.SetSelectedGameObject(_resumeButton.gameObject);
        }

        private void Resume()
        {
            _overlay.SetActive(false);
            ReleasePause();
            UIEventSystem.current?.SetSelectedGameObject(
                _previousSelection != null && _previousSelection.activeInHierarchy ? _previousSelection : null);
            _previousSelection = null;
        }

        private void ReleasePause()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (_timeManager != null) _timeManager.ReleaseEventPause(this);
            _timeManager = null;
            PlayerPrefs.Save();
        }

        private void OnDestroy()
        {
            _colorTheme?.Dispose();
            if (_townFeatures != null)
            {
                _townFeatures.Dispose();
                IsTownModalOpen = false;
            }
            ReleasePause();
        }

        private void ShowSettings(bool show)
        {
            _menu.gameObject.SetActive(!show);
            _settings.gameObject.SetActive(show);
            if (show) _refreshSettings?.Invoke();
            UIEventSystem.current?.SetSelectedGameObject((show ? _backButton : _settingsButton).gameObject);
        }

        private void ShowMainMenu()
        {
            _townFeatures?.HideGoals();
            _saveSlots.gameObject.SetActive(false);
            _loadSlots.gameObject.SetActive(false);
            ShowSettings(false);
        }

        private void BuildMenu()
        {
            _overlay = new GameObject("Pause Menu Canvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            _overlay.SetActive(false);
            _overlay.transform.SetParent(transform, false);
            var canvas = _overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1100;
            var scaler = _overlay.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var backdrop = SetFill(CreateRect(_overlay.transform, "Backdrop"));
            AddImage(backdrop, new Color(0f, 0f, 0f, 0.64f), true);
            bool includeTownFeatures = dialogueTriggers != null;
            _menu = CreatePanel(backdrop, "일시정지", includeTownFeatures ? 478 : 420, menuSkin);
            float firstRow = includeTownFeatures ? 125 : 96;
            _resumeButton = CreateButton(_menu, "게임 재개", firstRow, Resume, skin: menuSkin);
            var saveButton = CreateButton(_menu, "저장", firstRow - 58, () => ShowSlots(_saveSlots, true), skin: menuSkin);
            var loadButton = CreateButton(_menu, "불러오기", firstRow - 116, () => ShowSlots(_loadSlots, false), skin: menuSkin);
            _settingsButton = CreateButton(_menu, "게임 설정", firstRow - 174, () => ShowSettings(true), skin: menuSkin);
            var menuButtons = new List<Selectable> { _resumeButton, saveButton, loadButton, _settingsButton };
            if (includeTownFeatures)
            {
                _townFeatures = new TownFeatureUI(transform, backdrop, dialogueTriggers, menuSkin, ReturnFromGoals);
                _goalsButton = CreateButton(_menu, "마을 목표", firstRow - 232, ShowGoals, skin: menuSkin);
                menuButtons.Add(_goalsButton);
            }
            float titleRow = firstRow - (includeTownFeatures ? 290 : 232);
            var titleButton = CreateButton(_menu, "타이틀 화면으로", titleRow, ReturnToTitle, skin: menuSkin);
            menuButtons.Add(titleButton);
            _returnToTitleStatus = CreateLabel(CreateRect(_menu, "Return to Title Status", 350, 26, 0, titleRow - 38), "", 16);
            if (menuSkin?.IsConfigured == true) _returnToTitleStatus.color = MenuInk;
            LinkNavigation(menuButtons.ToArray());
            if (menuSkin?.IsConfigured == true)
            {
                foreach (var button in menuButtons)
                {
                    var colors = button.colors;
                    colors.selectedColor = colors.normalColor;
                    button.colors = colors;
                }
                _menuFocusMarker = CreateRect(_menu, "Keyboard Focus", 9, 9);
                _menuFocusMarker.localRotation = Quaternion.Euler(0, 0, 45);
                AddImage(_menuFocusMarker, MenuInk);
            }
            UiAccessibility.Attach(_menu, fitWindow: true);

            _settings = CreateSettingsPanel(backdrop, () => ShowSettings(false), out _backButton, menuSkin,
                includeTownFeatures, out _refreshSettings);
            _settings.gameObject.SetActive(false);
            _saveSlots = CreatePanel(backdrop, "저장", 476, menuSkin);
            _loadSlots = CreatePanel(backdrop, "불러오기", 520, menuSkin);
            UiAccessibility.Attach(_saveSlots, fitWindow: true);
            UiAccessibility.Attach(_loadSlots, fitWindow: true);
            _saveSlots.gameObject.SetActive(false);
            _loadSlots.gameObject.SetActive(false);
        }

        private void ShowGoals()
        {
            _menu.gameObject.SetActive(false);
            _townFeatures.ShowGoals();
        }

        private void ReturnFromGoals()
        {
            ShowMainMenu();
            UIEventSystem.current?.SetSelectedGameObject(_goalsButton.gameObject);
        }

        internal static void ReadSettings()
        {
            MouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, DefaultSensitivity), 0.25f, 2f);
            AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, DefaultVolume));
            DisplayResolutionSettings.Restore();
        }

        internal static RectTransform CreateSettingsPanel(Transform parent, UnityEngine.Events.UnityAction back, out Button backButton,
            MenuSkin skin = null) => CreateSettingsPanel(parent, back, out backButton, skin, false, out _);

        private static RectTransform CreateSettingsPanel(Transform parent, UnityEngine.Events.UnityAction back, out Button backButton,
            MenuSkin skin, bool includeEasyText, out System.Action refreshAccessibility)
        {
            var panel = CreatePanel(parent, "게임 설정", 768, skin);
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 560);
            var sensitivity = CreateSlider(panel, "마우스 감도", 258, 0.25f, 2f, MouseSensitivity, value =>
            {
                MouseSensitivity = value;
                PlayerPrefs.SetFloat(SensitivityKey, value);
            }, skin);
            var volume = CreateSlider(panel, "전체 음량", 180, 0f, 1f, AudioListener.volume, value =>
            {
                AudioListener.volume = value;
                PlayerPrefs.SetFloat(VolumeKey, value);
            }, skin);
            var sizeNames = new[] { "기본", "크게", "아주 크게" };
            var sizeButtons = new Button[sizeNames.Length];
            var sizeCaption = CreateLabel(CreateRect(panel, "Text Size Caption", 400, 42, 0, 114), "", 26);
            var themeOptions = new[] { (Mode: UiColorMode.White, Label: "화이트"), (Mode: UiColorMode.Dark, Label: "다크") };
            var themeButtons = new Button[themeOptions.Length];
            var themeCaption = CreateLabel(CreateRect(panel, "UI Color Mode", 400, 30, 0, -48), "", 23);
            if (skin?.IsConfigured == true) sizeCaption.color = themeCaption.color = MenuInk;
            var contrastButton = CreateButton(panel, "높은 대비", -2,
                () => UiAccessibility.SetOptions(UiAccessibility.TextSize, !UiAccessibility.HighContrast), 54, skin);
            var contrastLabel = contrastButton.GetComponentInChildren<TextMeshProUGUI>();
            Button easyTextButton = null;
            TextMeshProUGUI easyTextLabel = null;
            if (includeEasyText)
            {
                SetButtonPosition(contrastButton, -113, 208);
                easyTextButton = CreateButton(panel, "쉬운 대화", -2, () =>
                {
                    var dialogue = DialogueEventManager.Instance;
                    if (dialogue != null) dialogue.UseEasyText = !dialogue.UseEasyText;
                    RefreshAccessibilityControls();
                }, 54, skin);
                SetButtonPosition(easyTextButton, 113, 208);
                easyTextLabel = easyTextButton.GetComponentInChildren<TextMeshProUGUI>();
            }
            for (int i = 0; i < sizeButtons.Length; i++)
            {
                int choice = i;
                var button = CreateButton(panel, sizeNames[i], 64, () =>
                {
                    UiAccessibility.SetOptions(choice, UiAccessibility.HighContrast);
                    RefreshAccessibilityControls();
                }, 52, skin);
                SetButtonPosition(button, (i - 1) * 153, 138);
                sizeButtons[i] = button;
            }
            for (int i = 0; i < themeButtons.Length; i++)
            {
                var choice = themeOptions[i];
                var button = CreateButton(panel, choice.Label, -91, () =>
                {
                    UiColorTheme.SetMode(choice.Mode);
                    RefreshAccessibilityControls();
                }, 48, skin);
                SetButtonPosition(button, i == 0 ? -113 : 113, 204);
                themeButtons[i] = button;
            }
            var resolutions = DisplayResolutionSettings.GetOptions();
            int selectedResolution = DisplayResolutionSettings.InitialIndex(resolutions);
            var resolutionHeading = CreateLabel(CreateRect(panel, "Resolution Heading", 310, 32, 0, -142), "화면 해상도", 23);
            var resolutionLabel = CreateLabel(CreateRect(panel, "Resolution Value", 280, 48, 0, -184), "", 28);
            if (skin?.IsConfigured == true)
                resolutionHeading.color = resolutionLabel.color = MenuInk;
            var lowerResolution = CreateButton(panel, "<", -184, () => ChangeResolutionChoice(-1), 48, skin);
            var higherResolution = CreateButton(panel, ">", -184, () => ChangeResolutionChoice(1), 48, skin);
            SetButtonPosition(lowerResolution, -186, 66);
            SetButtonPosition(higherResolution, 186, 66);
            var applyResolution = CreateButton(panel, "해상도 적용", -239, () =>
            {
                DisplayResolutionSettings.Apply(resolutions[selectedResolution]);
                resolutionHeading.text = "해상도 설정 저장됨";
            }, 48, skin, primary: true);

            var resetButton = CreateButton(panel, "기본값", -305, () =>
            {
                sensitivity.value = DefaultSensitivity;
                volume.value = DefaultVolume;
                UiAccessibility.SetOptions(0, false);
                UiColorTheme.SetMode(UiColorMode.White);
                if (includeEasyText && DialogueEventManager.Instance != null)
                    DialogueEventManager.Instance.UseEasyText = false;
                RefreshAccessibilityControls();
            }, skin: skin);
            backButton = CreateButton(panel, "뒤로", -305, back, 54, skin);
            SetButtonPosition(resetButton, -113, 204);
            SetButtonPosition(backButton, 113, 204);
            bool canChooseResolution = resolutions.Count > 1;
            lowerResolution.interactable = higherResolution.interactable = canChooseResolution;
            var settingsControls = new List<Selectable>
            {
                sensitivity, volume, sizeButtons[0], sizeButtons[1], sizeButtons[2], contrastButton
            };
            if (easyTextButton != null) settingsControls.Add(easyTextButton);
            settingsControls.AddRange(themeButtons);
            if (canChooseResolution)
            {
                settingsControls.Add(lowerResolution);
                settingsControls.Add(higherResolution);
            }
            settingsControls.Add(applyResolution);
            settingsControls.Add(resetButton);
            settingsControls.Add(backButton);
            LinkNavigation(settingsControls.ToArray());
            for (int i = 0; i < sizeButtons.Length; i++)
            {
                var navigation = sizeButtons[i].navigation;
                navigation.selectOnUp = volume;
                navigation.selectOnDown = contrastButton;
                navigation.selectOnLeft = sizeButtons[(i + 2) % sizeButtons.Length];
                navigation.selectOnRight = sizeButtons[(i + 1) % sizeButtons.Length];
                sizeButtons[i].navigation = navigation;
            }
            Selectable resolutionControl = canChooseResolution ? lowerResolution : applyResolution;
            if (easyTextButton != null) LinkHorizontalPair(contrastButton, easyTextButton, sizeButtons[1], themeButtons[0]);
            else
            {
                var navigation = contrastButton.navigation;
                navigation.selectOnUp = sizeButtons[1];
                navigation.selectOnDown = themeButtons[0];
                contrastButton.navigation = navigation;
            }
            LinkHorizontalPair(themeButtons[0], themeButtons[1], contrastButton, resolutionControl);
            if (canChooseResolution) LinkHorizontalPair(lowerResolution, higherResolution, themeButtons[0], applyResolution);
            else
            {
                var navigation = applyResolution.navigation;
                navigation.selectOnUp = themeButtons[0];
                applyResolution.navigation = navigation;
            }
            LinkHorizontalPair(resetButton, backButton, applyResolution, sensitivity);
            contrastButton.onClick.AddListener(RefreshAccessibilityControls);
            RefreshAccessibilityControls();
            refreshAccessibility = RefreshAccessibilityControls;
            RefreshResolutionLabel();
            UiAccessibility.Attach(panel, fitWindow: true);
            return panel;

            void ChangeResolutionChoice(int direction)
            {
                selectedResolution = (selectedResolution + direction + resolutions.Count) % resolutions.Count;
                resolutionHeading.text = "화면 해상도";
                RefreshResolutionLabel();
            }

            void RefreshResolutionLabel()
            {
                Vector2Int resolution = resolutions[selectedResolution];
                resolutionLabel.text = $"{resolution.x} x {resolution.y}";
            }

            void RefreshAccessibilityControls()
            {
                int current = UiAccessibility.TextSize;
                sizeCaption.text = $"글자 크기: {sizeNames[current]}";
                for (int i = 0; i < sizeButtons.Length; i++)
                    SetMenuSelection(sizeButtons[i], i == current, skin);
                UiColorMode theme = UiColorTheme.Mode;
                for (int i = 0; i < themeButtons.Length; i++)
                {
                    bool selected = themeOptions[i].Mode == theme;
                    if (selected) themeCaption.text = $"UI 색상: {themeOptions[i].Label}";
                    SetMenuSelection(themeButtons[i], selected, skin);
                }
                contrastLabel.text = UiAccessibility.HighContrast ? "높은 대비: 켜짐" : "높은 대비: 꺼짐";
                if (skin?.IsConfigured == true) SetMenuSelection(contrastButton, UiAccessibility.HighContrast, skin);
                if (easyTextButton != null)
                {
                    bool enabled = DialogueEventManager.Instance?.UseEasyText == true;
                    easyTextLabel.text = enabled ? "쉬운 대화: 켜짐" : "쉬운 대화: 꺼짐";
                    if (skin?.IsConfigured == true) SetMenuSelection(easyTextButton, enabled, skin);
                }
            }
        }

        private static void SetButtonPosition(Button button, float x, float width)
        {
            var rect = (RectTransform)button.transform;
            rect.anchoredPosition = new Vector2(x, rect.anchoredPosition.y);
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }

        private static void LinkHorizontalPair(Button left, Button right, Selectable up, Selectable down)
        {
            left.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnRight = right,
                selectOnUp = up,
                selectOnDown = down
            };
            right.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = left,
                selectOnUp = up,
                selectOnDown = down
            };
        }

        private void ShowSlots(RectTransform panel, bool saving, string message = "")
        {
            const string rowsName = "Slot Controls";
            var existing = panel.Find(rowsName);
            if (existing != null)
            {
                existing.gameObject.SetActive(false);
                Destroy(existing.gameObject);
            }

            _menu.gameObject.SetActive(false);
            panel.gameObject.SetActive(true);
            var rows = CreateRect(panel, rowsName);
            var status = CreateLabel(CreateRect(rows, "Status", 350, 52, 0, -102), message, 17);
            if (menuSkin?.IsConfigured == true) status.color = MenuInk;
            status.overflowMode = TextOverflowModes.Ellipsis;
            int selectedSlot = 0;
            Button selectedButton = null;
            var confirm = CreateButton(rows, saving ? "저장 확인" : "불러오기 확인", -155, () =>
            {
                if (selectedSlot == 0 || _loading) return;
                bool success = saving ? SaveSystem.SaveGame(selectedSlot) : SaveSystem.ContinueGame(selectedSlot);
                if (!success)
                {
                    status.text = SaveSystem.LastError ?? "작업을 완료하지 못했습니다.";
                    return;
                }

                if (saving)
                {
                    ShowSlots(panel, true, $"{selectedSlot}번 슬롯 저장 완료");
                }
                else
                {
                    _loading = true;
                    PlayerPrefs.Save();
                }
            }, skin: menuSkin);
            confirm.interactable = false;
            var navigation = new List<Selectable>();
            var slots = saving ? SaveSystem.GetAllSlots() : SaveSystem.GetLoadSlots();
            float firstRowY = saving ? 122 : 166;
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                Button button = null;
                button = CreateButton(rows, GetSlotButtonLabel(slot), firstRowY - i * 44, () =>
                {
                    selectedSlot = slot.slot;
                    if (menuSkin?.IsConfigured == true)
                    {
                        if (selectedButton != null) SetMenuSelection(selectedButton, false, menuSkin);
                        selectedButton = button;
                        SetMenuSelection(selectedButton, true, menuSkin);
                    }
                    status.text = saving
                        ? slot.isEmpty ? $"{selectedSlot}번 슬롯에 저장할까요?" : $"{selectedSlot}번 저장을 덮어쓸까요?"
                        : "현재 진행 상황을 저장하지 않고 불러올까요?";
                    confirm.interactable = true;
                    LinkNavigation(navigation.FindAll(control => control.interactable).ToArray());
                    UIEventSystem.current?.SetSelectedGameObject(confirm.gameObject);
                }, 38, menuSkin);
                button.interactable = saving || (!slot.isEmpty && !slot.isBroken);
                if (button.interactable) navigation.Add(button);
            }
            navigation.Add(confirm);
            navigation.Add(CreateButton(rows, "뒤로", -207, ShowMainMenu, skin: menuSkin));
            UiAccessibility.Attach(rows);
            var available = navigation.FindAll(control => control.interactable).ToArray();
            LinkNavigation(available);
            UIEventSystem.current?.SetSelectedGameObject(available[0].gameObject);
        }

        internal static string GetSlotButtonLabel(SaveSlotInfo slot)
        {
            var (name, summary) = GetSlotLabelParts(slot);
            return $"{name}   {summary}";
        }

        internal static (string Name, string Summary) GetSlotLabelParts(SaveSlotInfo slot)
        {
            string name = slot.isAutoSave ? "자동 저장" : $"{slot.slot}번";
            string summary = slot.isEmpty ? "빈 슬롯" : slot.isBroken ? "읽을 수 없음" :
                $"{slot.summary.year}년 {slot.summary.month}월 {slot.summary.week}주";
            return (name, summary);
        }

        internal static RectTransform CreatePanel(Transform parent, string title, float height = 380, MenuSkin skin = null)
        {
            var panel = CreateRect(parent, title, 400, height);
            var background = AddImage(panel, PanelColor);
            if (skin?.IsConfigured == true)
            {
                SetSlicedSprite(background, skin.panel);
                var header = CreateRect(panel, "Title Rail", 346, 52, 0, height / 2 - 44);
                header.anchorMin = new Vector2(0, 0.5f);
                header.anchorMax = new Vector2(1, 0.5f);
                header.sizeDelta = new Vector2(-54, 52);
                Sprite headerSprite = skin.header != null ? skin.header :
                    skin.selectedButton != null ? skin.selectedButton : skin.button;
                SetSlicedSprite(AddImage(header, Color.white), headerSprite);
                var label = CreateLabel(SetFill(CreateRect(header, "Title")), title, 30);
                label.color = skin.header != null ? TextColor : MenuInk;
            }
            else CreateLabel(CreateRect(panel, "Title", 320, 48, 0, height / 2 - 44), title, 32);
            return panel;
        }

        internal static Button CreateButton(Transform parent, string title, float y, UnityEngine.Events.UnityAction action,
            float height = 46, MenuSkin skin = null, bool primary = false)
        {
            var rect = CreateRect(parent, title, 310, height, 0, y);
            var image = AddImage(rect, ButtonColor, true);
            var label = CreateLabel(SetFill(CreateRect(rect, "Label")), title, 21);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.interactable = action != null;
            if (action != null) button.onClick.AddListener(action);
            if (skin?.IsConfigured == true)
            {
                bool usePrimary = primary && skin.primaryButton != null;
                SetSlicedSprite(image, usePrimary ? skin.primaryButton : skin.button);
                var colors = button.colors;
                colors.highlightedColor = new Color32(247, 255, 230, 255);
                colors.selectedColor = new Color32(210, 228, 175, 255);
                colors.pressedColor = new Color32(165, 186, 148, 255);
                colors.disabledColor = new Color32(191, 188, 179, 255);
                button.colors = colors;
                label.color = usePrimary ? TextColor : MenuInk;
                label.rectTransform.offsetMin = new Vector2(12, 4);
                label.rectTransform.offsetMax = new Vector2(-12, -2);
            }
            else if (action == null) label.color = new Color32(180, 193, 203, 255);
            return button;
        }

        internal static void SetMenuSelection(Button button, bool selected, MenuSkin skin)
        {
            if (skin?.IsConfigured == true)
                SetSlicedSprite(button.image, selected && skin.selectedButton != null ? skin.selectedButton : skin.button);
            else
                button.image.color = selected ? AccentColor : ButtonColor;
        }

        private static void SetSlicedSprite(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = Color.white;
        }

        private static Slider CreateSlider(Transform parent, string title, float y, float min, float max,
            float initial, System.Action<float> apply, MenuSkin skin = null)
        {
            bool styled = skin?.IsConfigured == true;
            var caption = CreateLabel(CreateRect(parent, title, 330, 32, 0, y + 28), title, 20);
            if (styled) caption.color = MenuInk;
            var track = CreateRect(parent, title + " Slider", 310, 30, 0, y - 8);
            var trackImage = AddImage(CreateRect(track, "Track", 310, styled ? 16 : 8), ButtonColor);
            var travel = SetFill(CreateRect(track, "Travel"));
            float endPadding = styled ? 15 : 12;
            travel.offsetMin = new Vector2(endPadding, 0);
            travel.offsetMax = new Vector2(-endPadding, 0);
            var fill = SetFill(CreateRect(travel, "Fill"));
            fill.offsetMin = new Vector2(0, styled ? 7 : 11);
            fill.offsetMax = new Vector2(0, styled ? -7 : -11);
            var fillImage = AddImage(fill, AccentColor);
            // Slider stretches the handle vertically to the travel rect.
            var handle = CreateRect(travel, "Handle", styled ? 30 : 24, styled ? -2 : 28);
            var handleImage = AddImage(handle, TextColor, true);
            if (styled && skin.sliderTrack != null) SetSlicedSprite(trackImage, skin.sliderTrack);
            if (styled && skin.sliderFill != null) SetSlicedSprite(fillImage, skin.sliderFill);
            if (styled && skin.sliderHandle != null)
            {
                handleImage.sprite = skin.sliderHandle;
                handleImage.preserveAspect = true;
                handleImage.color = Color.white;
            }
            AddImage(track, Color.clear, true);

            var slider = track.gameObject.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.minValue = min;
            slider.maxValue = max;
            slider.SetValueWithoutNotify(initial);
            caption.text = $"{title}  {initial:P0}";
            slider.onValueChanged.AddListener(value =>
            {
                caption.text = $"{title}  {value:P0}";
                apply(value);
            });
            return slider;
        }

        internal static void LinkNavigation(params Selectable[] controls)
        {
            for (int i = 0; i < controls.Length; i++)
            {
                controls[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = controls[(i + controls.Length - 1) % controls.Length],
                    selectOnDown = controls[(i + 1) % controls.Length]
                };
            }
        }

        internal static RectTransform CreateRect(Transform parent, string name, float width = 0,
            float height = 0, float x = 0, float y = 0)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
            return rect;
        }

        internal static RectTransform SetFill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        internal static Image AddImage(RectTransform rect, Color color, bool raycast = false)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        internal static TextMeshProUGUI CreateLabel(RectTransform rect, string text, float size)
        {
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = TMP_Settings.defaultFontAsset;
            label.text = text;
            label.fontSize = size;
            label.color = TextColor;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            return label;
        }

        private void OnApplicationQuit()
        {
            if (!_loading) SaveSystem.SaveResumeForQuit();
        }

        private void ReturnToTitle()
        {
            if (_loading) return;
            if (!SaveSystem.SaveResume())
            {
                _returnToTitleStatus.text = "이어하기 저장 실패";
                return;
            }

            _loading = true;
            ReleasePause();
            Time.timeScale = 1f;
            SceneManager.LoadScene(SaveSystem.DefaultTitleScene);
        }

        internal static void ExitApplication()
        {
            PlayerPrefs.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
