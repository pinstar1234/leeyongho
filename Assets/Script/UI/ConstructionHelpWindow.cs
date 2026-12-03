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
        [SerializeField] private RectTransform monthSkipButton;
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
        private Button[][] topicButtons;
        private RectTransform[] sidebars;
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
        private int selectedTopic;

        private void Start()
        {
            var root = monthSkipButton.GetComponentInParent<Canvas>().rootCanvas.transform;
            overlay = Layer(root, "Construction Help Overlay", 80);
            Stretch(overlay, Vector2.zero, Vector2.one);
            GamePauseMenu.AddImage(overlay, new Color(0.09f, 0.12f, 0.06f, 0.53f), true);
            BuildPanel();
            overlay.gameObject.SetActive(false);

            var launcherLayer = Layer(monthSkipButton, "Construction Help Launcher", 81);
            launcherLayer.anchorMin = launcherLayer.anchorMax = new Vector2(0.5f, 1f);
            launcherLayer.pivot = new Vector2(0.5f, 0f);
            launcherLayer.anchoredPosition3D = new Vector3(2.5f, 16.5f, 0f);
            launcherLayer.sizeDelta = new Vector2(50f, 50f);
            var circle = launcherLayer.gameObject.AddComponent<HelpCircleGraphic>();
            launcher = launcherLayer.gameObject.AddComponent<Button>();
            launcher.targetGraphic = circle;
            launcher.onClick.AddListener(Toggle);
            Label(launcherLayer, "?", 40f, Cream, TextAlignmentOptions.Center);
        }

        private void LateUpdate()
        {
            launcher.interactable = openWindow == this || CanOpen();
        }

        private void OnDisable()
        {
            if (openWindow == this) Close();
            if (launcher != null) launcher.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (launcher != null) launcher.gameObject.SetActive(true);
        }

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

        private static bool CanOpen() =>
            !GamePauseMenu.IsOpen &&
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
            ShowTopic(selectedGroup, selectedTopic);
            UIEventSystem.current?.SetSelectedGameObject(topicButtons[selectedGroup][selectedTopic].gameObject);
        }

        private void Close()
        {
            openWindow = null;
            overlay.gameObject.SetActive(false);
            pausedTime?.ReleaseEventPause(this);
            pausedTime = null;
            UIEventSystem.current?.SetSelectedGameObject(launcher.gameObject);
        }

        private void BuildPanel()
        {
            var panel = Region(overlay, "Help Paper", 0.10f, 0.08f, 0.81f, 0.90f);
            var background = AddSprite(panel, paper, Color.white);
            background.type = Image.Type.Sliced;
            Label(Region(panel, "Heading", .045f, .88f, .72f, .97f), "도움말", 56f, Ink, TextAlignmentOptions.MidlineLeft);
            closeButton = MakeButton(panel, "닫기", .875f, .886f, .952f, .962f, unselected, Ink, 23f, Close);

            var divider = Region(panel, "Wood Divider", .026f, .765f, .974f, .808f);
            AddSprite(divider, wood, new Color32(220, 202, 175, 255));
            var line = Region(panel, "Sidebar Divider", .229f, .046f, .231f, .765f);
            GamePauseMenu.AddImage(line, new Color32(192, 166, 121, 255));
            BuildTopicNavigation(panel);
            title = Label(Region(panel, "Topic Title", .255f, .663f, .957f, .739f), "", 43f, Ink, TextAlignmentOptions.MidlineLeft);
            demoPage = Region(panel, "Demo Page", .254f, .054f, .958f, .651f);
            var frame = Region(demoPage, "Construction Demonstration", 0f, .295f, 1f, 1f);
            GamePauseMenu.AddImage(frame, new Color32(96, 77, 48, 255));
            demo = Region(frame, "Animated Yard", .003f, .009f, .997f, .991f).gameObject.AddComponent<ConstructionHelpDemo>();
            demo.raycastTarget = false;
            var caption = Region(demo.transform, "Demolition Step", .68f, .74f, .97f, .875f);
            demo.DemolitionCaption = Label(caption, "", 26f, Cream, TextAlignmentOptions.Center);
            playbackButton = MakeButton(frame, "일시정지", .02f, .04f, .19f, .20f, selected, Cream, 23f, TogglePlayback);
            playbackLabel = playbackButton.GetComponentInChildren<TextMeshProUGUI>();
            instructions = Label(Region(demoPage, "Instructions", 0f, 0f, 1f, .256f), "", 32f, Ink, TextAlignmentOptions.TopLeft);
            textPage = Region(panel, "Text Page", .254f, .056f, .958f, .651f);
            for (int i = 0; i < sectionHeadings.Length; i++)
            {
                float top = 1f - i / (float)sectionHeadings.Length;
                var card = Region(textPage, $"Section {i + 1}", 0f, top - .30f, 1f, top);
                var cardBackground = AddSprite(card, paper, Color.white);
                cardBackground.type = Image.Type.Sliced;
                sectionHeadings[i] = Label(Region(card, "Section Heading", .035f, .61f, .96f, .91f), "", 31f, Ink, TextAlignmentOptions.MidlineLeft);
                sectionTexts[i] = Label(Region(card, "Section Text", .035f, .11f, .96f, .59f), "", 29f, Ink, TextAlignmentOptions.TopLeft);
            }
        }

        private void BuildTopicNavigation(RectTransform panel)
        {
            var groups = ConstructionHelpTopics.Groups;
            groupButtons = new Button[groups.Length];
            topicButtons = new Button[groups.Length][];
            sidebars = new RectTransform[groups.Length];
            for (int i = 0; i < groups.Length; i++)
            {
                int groupIndex = i;
                var group = groups[i];
                float x = .046f + .195f * i;
                groupButtons[i] = MakeButton(panel, group.Title, x, .776f, x + .182f, .865f, unselected, Ink, 36f,
                    () => ShowTopic(groupIndex, selectedGroup == groupIndex ? selectedTopic : 0));

                sidebars[i] = Region(panel, $"{group.Title} Topics", .037f, .096f, .219f, .731f);
                topicButtons[i] = new Button[group.Topics.Length];
                for (int j = 0; j < group.Topics.Length; j++)
                {
                    int topicIndex = j;
                    float top = 1f - .164f * j;
                    topicButtons[i][j] = MakeButton(sidebars[i], group.Topics[j].Title, 0f, top - .146f, 1f, top,
                        unselected, Ink, 30f, () => ShowTopic(groupIndex, topicIndex));
                }
            }
        }

        private void ShowTopic(int groupIndex, int topicIndex)
        {
            selectedGroup = groupIndex;
            selectedTopic = topicIndex;
            var topic = ConstructionHelpTopics.Groups[groupIndex].Topics[topicIndex];
            title.text = topic.Title;
            for (int i = 0; i < groupButtons.Length; i++)
            {
                SetSelected(groupButtons[i], i == groupIndex);
                sidebars[i].gameObject.SetActive(i == groupIndex);
            }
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

            var navigation = new List<Selectable>(groupButtons);
            navigation.AddRange(visibleTopics);
            if (hasDemo) navigation.Add(playbackButton);
            navigation.Add(closeButton);
            GamePauseMenu.LinkNavigation(navigation.ToArray());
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
