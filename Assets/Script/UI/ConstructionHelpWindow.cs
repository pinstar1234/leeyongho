using System.Collections.Generic;
using InfraTown.EventSystem;
using InfraTown.Grid;
using InfraTown.TimeSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UIEventSystem = UnityEngine.EventSystems.EventSystem;

namespace InfraTown.UI
{
    public sealed class ConstructionHelpWindow : MonoBehaviour
    {
        [SerializeField] private RectTransform buildDock;
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Sprite paper;
        [SerializeField] private Sprite wood;
        [SerializeField] private Sprite selected;
        [SerializeField] private Sprite unselected;

        private static readonly Color Ink = new Color32(56, 46, 33, 255);
        private static readonly Color Cream = new Color32(255, 244, 214, 255);
        private static ConstructionHelpWindow openWindow;
        public static bool IsOpen => openWindow != null;

        private RectTransform overlay;
        private Button launcher;
        private Button closeButton;
        private Button[] groupButtons;
        private TextMeshProUGUI[] groupIndicators;
        private Button[][] topicButtons;
        private RectTransform[] topicLists;
        private float navigationRowHeight;
        private Button playbackButton;
        private TextMeshProUGUI title;
        private TextMeshProUGUI instructions;
        private TextMeshProUGUI playbackLabel;
        private RectTransform demoPage;
        private RectTransform textPage;
        private readonly TextMeshProUGUI[] sectionHeadings = new TextMeshProUGUI[3];
        private readonly TextMeshProUGUI[] sectionTexts = new TextMeshProUGUI[3];
        private ConstructionHelpDemo demo;
        private TimeManager pausedTime;
        private int selectedGroup;
        private int[] selectedTopics;

        private void Start()
        {
            var root = GetComponentInParent<Canvas>().rootCanvas.transform;
            overlay = Layer(root, "Construction Help Overlay", 80);
            Stretch(overlay, Vector2.zero, Vector2.one);
            GamePauseMenu.AddImage(overlay, new Color(0.09f, 0.12f, 0.06f, 0.53f), true);
            BuildPanel();
            overlay.gameObject.SetActive(false);

            var launcherLayer = Layer(buildDock, "Construction Help Launcher", 81);
            launcherLayer.anchorMin = launcherLayer.anchorMax = new Vector2(1f, 0f);
            launcherLayer.pivot = new Vector2(1f, 0.5f);
            launcherLayer.anchoredPosition = new Vector2(-32f, 108f);
            launcherLayer.sizeDelta = new Vector2(50f, 50f);
            var circle = launcherLayer.gameObject.AddComponent<HelpCircleGraphic>();
            launcher = launcherLayer.gameObject.AddComponent<Button>();
            launcher.targetGraphic = circle;
            launcher.onClick.AddListener(Toggle);
            Label(launcherLayer, "?", 40f, Cream, TextAlignmentOptions.Center);
            RefreshLauncher();
        }

        private void LateUpdate() => RefreshLauncher();

        private void RefreshLauncher()
        {
            if (launcher == null) return;

            bool visible = !IsTutorialActive;
            if (launcher.gameObject.activeSelf != visible)
                launcher.gameObject.SetActive(visible);
            if (!visible && openWindow == this)
                Close();

            launcher.interactable = openWindow == this || CanOpen();
        }

        private void OnDisable()
        {
            if (launcher != null) launcher.gameObject.SetActive(false);
            if (openWindow == this) Close();
        }

        private void OnEnable() => RefreshLauncher();

        private void OnDestroy()
        {
            if (overlay != null) Destroy(overlay.gameObject);
            if (launcher != null) Destroy(launcher.gameObject);
        }

        public static bool TryCloseOpenWindow()
        {
            if (!IsOpen) return false;
            openWindow.Close();
            return true;
        }

        private static bool IsTutorialActive => TutorialDialogues.Instance?.IsActive == true;

        private static bool CanOpen() =>
            !IsTutorialActive &&
            !GamePauseMenu.IsOpen &&
            !GamePauseMenu.IsTownModalOpen &&
            !DemolitionConfirmation.IsOpen &&
            TimeManager.Instance?.IsSkipping != true &&
            DialogueEventManager.Instance?.BlocksWorldInput != true &&
            CutsceneManager.Instance?.IsPlaying != true;

        private void Toggle()
        {
            if (openWindow == this)
            {
                Close();
                return;
            }
            if (IsOpen || !CanOpen()) return;
            LightweightGridManager.Instance?.CancelDrag();
            openWindow = this;
            pausedTime = TimeManager.Instance;
            pausedTime?.RequestEventPause(this);
            overlay.gameObject.SetActive(true);
            int topic = selectedTopics[selectedGroup];
            ShowTopic(selectedGroup, topic);
            UIEventSystem.current?.SetSelectedGameObject(topicButtons[selectedGroup][topic].gameObject);
        }

        private void Close()
        {
            openWindow = null;
            overlay.gameObject.SetActive(false);
            pausedTime?.ReleaseEventPause(this);
            pausedTime = null;
            UIEventSystem.current?.SetSelectedGameObject(launcher.gameObject.activeInHierarchy ? launcher.gameObject : null);
        }

        private void BuildPanel()
        {
            var panel = Region(overlay, "Help Paper", .055f, .07f, .945f, .93f);
            var background = AddSprite(panel, paper, Color.white);
            background.type = Image.Type.Sliced;
            Label(Region(panel, "Heading", .037f, .885f, .72f, .971f), "도움말", 48f, Ink, TextAlignmentOptions.MidlineLeft);
            closeButton = MakeButton(panel, "닫기", .872f, .895f, .958f, .961f, unselected, Ink, 26f, Close);

            var divider = Region(panel, "Wood Divider", .032f, .857f, .964f, .869f);
            AddSprite(divider, wood, new Color32(220, 202, 175, 255));
            var sidebar = Region(panel, "Category Rail", .032f, .053f, .272f, .838f);
            var sidebarBackground = AddSprite(sidebar, paper, new Color32(219, 225, 203, 255));
            sidebarBackground.type = Image.Type.Sliced;
            BuildTopicNavigation(Region(sidebar, "Category List", .063f, .033f, .937f, .967f));

            var content = Region(panel, "Topic Paper", .286f, .053f, .962f, .838f);
            var contentBackground = AddSprite(content, paper, new Color32(255, 253, 242, 255));
            contentBackground.type = Image.Type.Sliced;
            var titleBar = Region(content, "Topic Title", .037f, .866f, .963f, .963f);
            GamePauseMenu.AddImage(titleBar, new Color32(60, 77, 55, 255));
            title = Label(titleBar, "", 40f, Cream, TextAlignmentOptions.Center);
            demoPage = Region(content, "Demo Page", .044f, .055f, .956f, .846f);
            var frame = Region(demoPage, "Construction Demonstration", 0f, 0f, 1f, .69f);
            GamePauseMenu.AddImage(frame, new Color32(96, 77, 48, 255));
            demo = Region(frame, "Animated Yard", .003f, .009f, .997f, .991f).gameObject.AddComponent<ConstructionHelpDemo>();
            demo.raycastTarget = false;
            var caption = Region(demo.transform, "Demolition Step", .68f, .74f, .97f, .875f);
            demo.DemolitionCaption = Label(caption, "", 26f, Cream, TextAlignmentOptions.Center);
            demo.StepTitle = Label(Region(demo.transform, "Step Title", .035f, .84f, .965f, .98f),
                "", 30f, Cream, TextAlignmentOptions.Center);
            demo.StepDetail = Label(Region(demo.transform, "Step Detail", .035f, .19f, .965f, .32f),
                "", 26f, Cream, TextAlignmentOptions.Center);
            playbackButton = MakeButton(frame, "일시정지", .02f, .04f, .19f, .20f, selected, Cream, 23f, TogglePlayback);
            playbackLabel = playbackButton.GetComponentInChildren<TextMeshProUGUI>();
            instructions = Label(Region(demoPage, "Instructions", .017f, .73f, .983f, .985f), "", 32f, Ink, TextAlignmentOptions.MidlineLeft);
            textPage = Region(content, "Text Page", .043f, .05f, .957f, .824f);
            for (int i = 0; i < sectionHeadings.Length; i++)
            {
                float top = 1f - i / (float)sectionHeadings.Length;
                var card = Region(textPage, $"Section {i + 1}", 0f, top - .30f, 1f, top);
                var cardBackground = AddSprite(card, paper, Color.white);
                cardBackground.type = Image.Type.Sliced;
                sectionHeadings[i] = Label(Region(card, "Section Heading", .035f, .64f, .96f, .94f), "", 31f, Ink, TextAlignmentOptions.MidlineLeft);
                sectionTexts[i] = Label(Region(card, "Section Text", .035f, .08f, .96f, .61f), "", 29f, Ink, TextAlignmentOptions.TopLeft);
            }
        }

        private void BuildTopicNavigation(RectTransform list)
        {
            var groups = ConstructionHelpTopics.Groups;
            groupButtons = new Button[groups.Length];
            groupIndicators = new TextMeshProUGUI[groups.Length];
            topicButtons = new Button[groups.Length][];
            topicLists = new RectTransform[groups.Length];
            selectedTopics = new int[groups.Length];
            int maxTopics = 0;
            foreach (var group in groups)
                maxTopics = Mathf.Max(maxTopics, group.Topics.Length);
            navigationRowHeight = 1f / (groups.Length + maxTopics);

            for (int i = 0; i < groups.Length; i++)
            {
                int groupIndex = i;
                var group = groups[i];
                var category = groupButtons[i] = MakeButton(list, group.Title, 0f, 0f, 1f, 1f, unselected, Ink, 33f,
                    () => ShowTopic(groupIndex, selectedTopics[groupIndex]));
                AlignNavigationLabel(category);
                groupIndicators[i] = Label(Region(category.transform, "Disclosure", .84f, 0f, .955f, 1f),
                    "", 28f, Ink, TextAlignmentOptions.Center);

                topicLists[i] = Region(list, $"{group.Title} Topics", .10f, 0f, 1f, 1f);
                topicButtons[i] = new Button[group.Topics.Length];
                for (int j = 0; j < group.Topics.Length; j++)
                {
                    int topicIndex = j;
                    float top = 1f - j / (float)group.Topics.Length;
                    float bottom = top - .86f / group.Topics.Length;
                    topicButtons[i][j] = MakeButton(topicLists[i], group.Topics[j].Title, 0f, bottom, 1f, top,
                        unselected, Ink, 28f, () => ShowTopic(groupIndex, topicIndex));
                    AlignNavigationLabel(topicButtons[i][j]);
                }
            }
        }

        private void LayoutTopicNavigation()
        {
            int row = 0;
            for (int i = 0; i < groupButtons.Length; i++)
            {
                float top = 1f - row * navigationRowHeight;
                Stretch((RectTransform)groupButtons[i].transform, new Vector2(0f, top - .86f * navigationRowHeight),
                    new Vector2(1f, top));
                row++;

                bool expanded = i == selectedGroup;
                SetSelected(groupButtons[i], expanded);
                groupIndicators[i].text = expanded ? "v" : ">";
                groupIndicators[i].color = expanded ? Cream : Ink;
                topicLists[i].gameObject.SetActive(expanded);
                if (!expanded) continue;

                top = 1f - row * navigationRowHeight;
                row += topicButtons[i].Length;
                Stretch(topicLists[i], new Vector2(.10f, 1f - row * navigationRowHeight), new Vector2(1f, top));
            }
        }

        private void ShowTopic(int groupIndex, int topicIndex)
        {
            selectedGroup = groupIndex;
            selectedTopics[groupIndex] = topicIndex;
            var topic = ConstructionHelpTopics.Groups[groupIndex].Topics[topicIndex];
            title.text = topic.Title;
            LayoutTopicNavigation();
            var visibleTopics = topicButtons[groupIndex];
            for (int i = 0; i < visibleTopics.Length; i++)
                SetSelected(visibleTopics[i], i == topicIndex);

            bool hasDemo = topic.Demo != HelpDemo.None;
            demoPage.gameObject.SetActive(hasDemo);
            textPage.gameObject.SetActive(!hasDemo);
            if (hasDemo)
            {
                instructions.text = topic.Instructions;
                demo.Restart(topic.Demo);
                playbackLabel.text = "일시정지";
            }
            else
            {
                for (int i = 0; i < topic.Sections.Length; i++)
                {
                    sectionHeadings[i].text = topic.Sections[i].Heading;
                    sectionTexts[i].text = topic.Sections[i].Text;
                }
            }

            UpdateNavigation(visibleTopics, hasDemo);
        }

        private void UpdateNavigation(Button[] visibleTopics, bool hasDemo)
        {
            var navigation = new List<Selectable>();
            for (int i = 0; i < groupButtons.Length; i++)
            {
                navigation.Add(groupButtons[i]);
                if (i == selectedGroup) navigation.AddRange(visibleTopics);
            }
            if (hasDemo) navigation.Add(playbackButton);
            navigation.Add(closeButton);
            GamePauseMenu.LinkNavigation(navigation.ToArray());

            var detailControl = hasDemo ? playbackButton : closeButton;
            foreach (var item in groupButtons)
                SetRightNavigation(item, detailControl);
            foreach (var item in visibleTopics)
                SetRightNavigation(item, detailControl);
            var backToTopic = visibleTopics[selectedTopics[selectedGroup]];
            var closeNavigation = closeButton.navigation;
            closeNavigation.selectOnLeft = backToTopic;
            closeButton.navigation = closeNavigation;
            if (hasDemo)
            {
                var playbackNavigation = playbackButton.navigation;
                playbackNavigation.selectOnLeft = backToTopic;
                playbackButton.navigation = playbackNavigation;
            }
        }

        private static void SetRightNavigation(Selectable control, Selectable target)
        {
            var navigation = control.navigation;
            navigation.selectOnRight = target;
            control.navigation = navigation;
        }

        private void TogglePlayback()
        {
            demo.Playing = !demo.Playing;
            playbackLabel.text = demo.Playing ? "일시정지" : "재생";
        }

        private void SetSelected(Button button, bool active)
        {
            button.image.sprite = active ? selected : unselected;
            button.GetComponentInChildren<TextMeshProUGUI>().color = active ? Cream : Ink;
        }

        private static void AlignNavigationLabel(Button button)
        {
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            label.alignment = TextAlignmentOptions.MidlineLeft;
            Stretch(label.rectTransform, new Vector2(.075f, 0f), new Vector2(.82f, 1f));
        }

        private TextMeshProUGUI Label(RectTransform parent, string text, float size, Color color, TextAlignmentOptions alignment)
        {
            var label = GamePauseMenu.CreateLabel(GamePauseMenu.SetFill(GamePauseMenu.CreateRect(parent, "Label")), text, size);
            label.font = font;
            label.color = color;
            label.alignment = alignment;
            label.enableAutoSizing = true;
            label.fontSizeMin = size * .48f;
            label.fontSizeMax = size;
            return label;
        }

        private Button MakeButton(RectTransform parent, string label, float x0, float y0, float x1, float y1, Sprite sprite, Color textColor, float size, UnityEngine.Events.UnityAction action)
        {
            var rect = Region(parent, label, x0, y0, x1, y1);
            var image = AddSprite(rect, sprite, Color.white, true);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            Label(rect, label, size, textColor, TextAlignmentOptions.Center);
            return button;
        }

        private static Image AddSprite(RectTransform rect, Sprite sprite, Color color, bool raycast = false)
        {
            var image = GamePauseMenu.AddImage(rect, color, raycast);
            image.sprite = sprite;
            return image;
        }

        private static RectTransform Layer(Transform parent, string name, int order)
        {
            var rect = GamePauseMenu.CreateRect(parent, name);
            var canvas = rect.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = order;
            rect.gameObject.AddComponent<GraphicRaycaster>();
            return rect;
        }

        private static RectTransform Region(Transform parent, string name, float x0, float y0, float x1, float y1)
        {
            var rect = GamePauseMenu.CreateRect(parent, name);
            Stretch(rect, new Vector2(x0, y0), new Vector2(x1, y1));
            return rect;
        }

        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
