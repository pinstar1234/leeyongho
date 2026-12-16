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
        [SerializeField] private GamePauseMenu.MenuSkin menuSkin;

        internal GamePauseMenu.MenuSkin MenuSkin => menuSkin;
        internal Sprite CardSprite => cardSprite;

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

            var panel = GamePauseMenu.CreatePanel(overlay, "철거 확인", 350, menuSkin);
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 680);
            if (menuSkin?.IsConfigured != true)
            {
                var paper = panel.GetComponent<Image>();
                paper.sprite = cardSprite;
                paper.type = Image.Type.Sliced;
                paper.color = new Color32(248, 242, 225, 255);
                panel.GetComponentInChildren<TMP_Text>().color = Ink;
            }
            heading = Label(GamePauseMenu.CreateRect(panel, "Building Name", 590, 86, 0, 45), "", 34);
            Label(GamePauseMenu.CreateRect(panel, "Consequence", 590, 46, 0, -26),
                "철거하면 이 건물이 사라져요.", 26);

            keepButton = GamePauseMenu.CreateButton(panel, "유지하기", -104, Close, 62, menuSkin);
            demolishButton = GamePauseMenu.CreateButton(panel, "철거하기", -104, Confirm, 62, menuSkin);
            PlaceButton(keepButton, -135);
            PlaceButton(demolishButton, 135);
            StyleDestructiveButton(demolishButton);
            GamePauseMenu.LinkNavigation(keepButton, demolishButton);
            LinkHorizontal(keepButton, demolishButton);
            LinkHorizontal(demolishButton, keepButton);
            UiAccessibility.Attach(panel, fitWindow: true);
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

        private static void PlaceButton(Button button, float x)
        {
            var rect = (RectTransform)button.transform;
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 248);
            rect.anchoredPosition = new Vector2(x, rect.anchoredPosition.y);
            button.GetComponentInChildren<TMP_Text>().fontSize = 28;
        }

        internal static void StyleDestructiveButton(Button button)
        {
            button.image.color = Color.white;
            var colors = button.colors;
            colors.normalColor = new Color32(153, 78, 65, 255);
            colors.highlightedColor = colors.selectedColor = new Color32(175, 92, 76, 255);
            colors.pressedColor = new Color32(123, 59, 50, 255);
            colors.disabledColor = new Color32(113, 99, 94, 255);
            button.colors = colors;
            button.GetComponentInChildren<TMP_Text>().color = new Color32(255, 248, 230, 255);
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
