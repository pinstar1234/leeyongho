using System;
using InfraTown.Building;
using InfraTown.TimeSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UIEventSystem = UnityEngine.EventSystems.EventSystem;

namespace InfraTown.UI
{
    public sealed class DemolitionConfirmation : MonoBehaviour
    {
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Sprite cardSprite;

        public static bool IsOpen { get; private set; }

        private RectTransform overlay;
        private TMP_Text heading;
        private Button keepButton;
        private Button demolishButton;
        private GameObject previousSelection;
        private Action confirm;
        private TimeManager pausedTime;

        private static readonly Color Ink = new Color32(54, 49, 40, 255);

        private void Awake()
        {
            overlay = GamePauseMenu.SetFill(GamePauseMenu.CreateRect(transform, "Demolition Confirmation"));
            var canvas = overlay.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 90;
            overlay.gameObject.AddComponent<GraphicRaycaster>();
            GamePauseMenu.AddImage(overlay, new Color(0.10f, 0.12f, 0.09f, 0.62f), true);

            var panel = GamePauseMenu.CreateRect(overlay, "Confirmation Card", 680, 300);
            var paper = GamePauseMenu.AddImage(panel, Color.white);
            paper.sprite = cardSprite;
            paper.type = Image.Type.Sliced;
            heading = Label(GamePauseMenu.CreateRect(panel, "Building Name", 600, 96, 0, 74), "", 36);
            Label(GamePauseMenu.CreateRect(panel, "Consequence", 600, 50, 0, 3),
                "철거하면 이 건물이 사라져요.", 26);

            keepButton = CreateButton(panel, "유지하기", -148, new Color32(216, 232, 205, 255), Ink, Close);
            demolishButton = CreateButton(panel, "철거하기", 148, new Color32(134, 50, 43, 255), Color.white, Confirm);
            GamePauseMenu.LinkNavigation(keepButton, demolishButton);
            LinkHorizontal(keepButton, demolishButton);
            LinkHorizontal(demolishButton, keepButton);
            overlay.gameObject.SetActive(false);
        }

        public void Show(BuildingInstance building, Action onConfirmed)
        {
            if (IsOpen || building == null) return;
            string name = building.Data != null ? building.Data.buildingName : "선택한 건물";
            heading.text = $"‘{name}’을(를) 철거할까요?";
            confirm = onConfirmed;
            previousSelection = UIEventSystem.current?.currentSelectedGameObject;
            pausedTime = TimeManager.Instance;
            pausedTime?.RequestEventPause(this);
            IsOpen = true;
            overlay.gameObject.SetActive(true);
            UIEventSystem.current?.SetSelectedGameObject(keepButton.gameObject);
        }

        public bool CancelIfOpen()
        {
            if (overlay == null || !overlay.gameObject.activeSelf) return false;
            Close();
            return true;
        }

        private void OnDisable() => CancelIfOpen();

        private void Confirm()
        {
            var action = confirm;
            Close();
            action?.Invoke();
        }

        private void Close()
        {
            IsOpen = false;
            confirm = null;
            overlay.gameObject.SetActive(false);
            pausedTime?.ReleaseEventPause(this);
            pausedTime = null;
            UIEventSystem.current?.SetSelectedGameObject(
                previousSelection != null && previousSelection.activeInHierarchy ? previousSelection : null);
            previousSelection = null;
        }

        private Button CreateButton(Transform parent, string title, float x, Color background, Color text,
            UnityEngine.Events.UnityAction action)
        {
            var rect = GamePauseMenu.CreateRect(parent, title, 248, 72, x, -81);
            var image = GamePauseMenu.AddImage(rect, background, true);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color32(225, 225, 225, 255);
            colors.selectedColor = new Color32(192, 213, 191, 255);
            button.colors = colors;
            button.onClick.AddListener(action);
            Label(GamePauseMenu.SetFill(GamePauseMenu.CreateRect(rect, "Label")), title, 30).color = text;
            return button;
        }

        private TMP_Text Label(RectTransform rect, string text, float size)
        {
            var label = GamePauseMenu.CreateLabel(rect, text, size);
            label.font = font;
            label.color = Ink;
            label.richText = false;
            label.enableAutoSizing = true;
            label.fontSizeMin = 24;
            label.fontSizeMax = size;
            return label;
        }

        private static void LinkHorizontal(Button button, Button other)
        {
            var navigation = button.navigation;
            navigation.selectOnLeft = navigation.selectOnRight = other;
            button.navigation = navigation;
        }
    }
}
