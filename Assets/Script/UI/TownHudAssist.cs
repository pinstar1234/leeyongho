using System;
using InfraTown.Building;
using InfraTown.Economy;
using InfraTown.Gas;
using InfraTown.Grid;
using InfraTown.Power;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace InfraTown.UI
{
    public sealed class TownHudAssist : MonoBehaviour
    {
        [SerializeField] private BuildingManager buildingManager;
        [SerializeField] private RectTransform cancelPlacement;
        [SerializeField] private TMP_Text powerHeading;
        [SerializeField] private TMP_Text gasHeading;
        [SerializeField] private Slider powerSlider;
        [SerializeField] private Slider gasSlider;
        [SerializeField] private Slider subsidySlider;
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Sprite cardSprite;
        [SerializeField] private Sprite buttonSprite;
        [SerializeField] private Sprite checkIcon;
        [SerializeField] private Sprite warningIcon;
        [SerializeField] private Sprite minusIcon;
        [SerializeField] private Sprite plusIcon;

        private static readonly Color Ink = new Color32(54, 49, 40, 255);
        private static readonly Color Green = new Color32(46, 91, 61, 255);
        private static readonly Color Warning = new Color32(128, 55, 18, 255);
        private TMP_Text _placementTitle;
        private TMP_Text _placementDetail;
        private TMP_Text _impactText;
        private RectTransform _placementCard;
        private Image _placementIcon;
        private int _powerShortage = -1;
        private int _gasShortage = -1;
        private Color _powerHeadingColor;
        private Color _gasHeadingColor;
        private readonly Button[] _fundingStepButtons = new Button[6];

        private void Awake()
        {
            _powerHeadingColor = powerHeading.color;
            _gasHeadingColor = gasHeading.color;
            CreatePlacementCard();
            CreateStepButtons(powerSlider, 0, () => PowerManager.Instance?.PurchaseStep ?? 1);
            CreateStepButtons(gasSlider, 2, () => GasManager.Instance?.PurchaseStep ?? 1);
            CreateStepButtons(subsidySlider, 4, () => 100);
        }

        private void LateUpdate()
        {
            UpdatePlacementCard();
            var power = PowerManager.Instance;
            if (power != null)
                UpdateShortage(powerHeading, "전력", " kW", power.CurrentUsedPower - power.CurrentAvailablePower,
                    _powerHeadingColor, ref _powerShortage);
            var gas = GasManager.Instance;
            if (gas != null)
                UpdateShortage(gasHeading, "가스", "", gas.CurrentUsedGas - gas.CurrentAvailableGas,
                    _gasHeadingColor, ref _gasShortage);
        }

        private void CreatePlacementCard()
        {
            var card = CreateImage("Construction Guide", cancelPlacement, cardSprite, new Vector2(688, 108),
                new Vector2(0, 101), Color.white);
            card.type = Image.Type.Sliced;
            _placementCard = card.rectTransform;
            _placementTitle = CreateLabel("Building and cost", card.rectTransform, new Vector2(624, 36),
                new Vector2(0, 22), 28);
            _placementDetail = CreateLabel("Placement status", card.rectTransform, new Vector2(600, 42),
                new Vector2(17, -20), 24);
            _placementDetail.alignment = TextAlignmentOptions.MidlineLeft;
            _placementDetail.enableAutoSizing = true;
            _placementDetail.fontSizeMin = 19;
            _placementDetail.fontSizeMax = 24;
            _placementIcon = CreateImage("Status icon", card.rectTransform, checkIcon, new Vector2(25, 25),
                new Vector2(-302, -20), Green);
            _impactText = CreateLabel("Nearby homes", card.rectTransform, new Vector2(624, 34),
                new Vector2(0, -53), 23);
            _impactText.enableAutoSizing = true;
            _impactText.fontSizeMin = 17;
            _impactText.fontSizeMax = 23;
            _impactText.overflowMode = TextOverflowModes.Ellipsis;
            _impactText.gameObject.SetActive(false);
        }

        public void SetImpactPreview(string text)
        {
            bool hasImpact = !string.IsNullOrEmpty(text);
            _impactText.text = text;
            if (_impactText.gameObject.activeSelf == hasImpact) return;
            _impactText.gameObject.SetActive(hasImpact);
            _placementCard.sizeDelta = new Vector2(688, hasImpact ? 148 : 108);
            _placementCard.anchoredPosition = new Vector2(0, hasImpact ? 121 : 101);
            _placementTitle.rectTransform.anchoredPosition = new Vector2(0, hasImpact ? 42 : 22);
            _placementDetail.rectTransform.anchoredPosition = new Vector2(17, hasImpact ? 0 : -20);
            _placementIcon.rectTransform.anchoredPosition = new Vector2(-302, hasImpact ? 0 : -20);
        }

        private void UpdatePlacementCard()
        {
            if (!cancelPlacement.gameObject.activeInHierarchy) return;
            BuildingData data = buildingManager.SelectedBuildingData;
            if (data == null) return;

            string title;
            string detail;
            Sprite icon = null;
            Color statusColor = Ink;
            if (buildingManager.IsDragPlacing)
            {
                int count = buildingManager.DragValidCount;
                int blocked = buildingManager.DragCells.Count - count;
                title = $"{data.buildingName} · {count}개 · 총 {EconomyManager.FormatManWon(buildingManager.DragTotalCost)}";
                detail = blocked == 0 && count > 0 ? "마우스를 놓으면 건설해요." :
                    count == 0 ? "이 범위에는 지을 수 없어요." : $"{blocked}곳에는 지을 수 없어요.";
                icon = blocked == 0 && count > 0 ? checkIcon : warningIcon;
            }
            else
            {
                title = $"{data.buildingName} · {EconomyManager.FormatManWon(data.constructionCost)}";
                var cell = LightweightGridManager.Instance?.HoveredGridPos ?? new Vector2Int(-1, -1);
                if (cell.x < 0 || cell.y < 0) detail = "지을 곳에 마우스를 올려 보세요.";
                else
                {
                    bool canPlace = buildingManager.CanPlaceAt(data, cell, out string reason);
                    detail = canPlace ? "이곳에 지을 수 있어요." : reason;
                    icon = canPlace ? checkIcon : warningIcon;
                }
            }

            if (icon != null) statusColor = icon == checkIcon ? Green : Warning;
            if (_placementTitle.text != title) _placementTitle.text = title;
            if (_placementDetail.text != detail) _placementDetail.text = detail;
            _placementDetail.color = statusColor;
            _placementIcon.enabled = icon != null;
            _placementIcon.sprite = icon;
            _placementIcon.color = statusColor;
        }

        private static void UpdateShortage(TMP_Text heading, string resource, string unit, int shortage,
            Color normalColor, ref int previousShortage)
        {
            shortage = Mathf.Max(0, shortage);
            if (shortage == previousShortage) return;
            previousShortage = shortage;
            heading.text = shortage == 0 ? resource : $"{resource} · {shortage:N0}{unit} 부족";
            heading.color = shortage == 0 ? normalColor : Warning;
        }

        private void CreateStepButtons(Slider slider, int index, Func<int> step)
        {
            var rect = (RectTransform)slider.transform;
            rect.sizeDelta -= new Vector2(132, 0);
            _fundingStepButtons[index] = CreateStepButton(rect, minusIcon, "Decrease", -1, slider, step);
            _fundingStepButtons[index + 1] = CreateStepButton(rect, plusIcon, "Increase", 1, slider, step);
        }

        private Button CreateStepButton(RectTransform track, Sprite icon, string name, int direction,
            Slider slider, Func<int> step)
        {
            var background = CreateImage($"{slider.name} {name}", track.parent, buttonSprite, new Vector2(54, 48),
                track.anchoredPosition + new Vector2(direction * (track.sizeDelta.x * 0.5f + 37), 0), Color.white);
            background.raycastTarget = true;
            CreateImage("Symbol", background.rectTransform, icon, new Vector2(30, 30), Vector2.zero, Ink);
            var button = background.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.onClick.AddListener(() =>
            {
                if (slider.IsInteractable()) slider.value += direction * Mathf.Max(1, step());
            });
            return button;
        }

        private TMP_Text CreateLabel(string name, Transform parent, Vector2 size, Vector2 position, float fontSize)
        {
            RectTransform rect = CreateRect(name, parent, size, position);
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = fontSize;
            label.color = Ink;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.raycastTarget = false;
            return label;
        }

        private static Image CreateImage(string name, Transform parent, Sprite sprite,
            Vector2 size, Vector2 position, Color color)
        {
            var image = CreateRect(name, parent, size, position).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 size, Vector2 position)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.gameObject.layer = parent.gameObject.layer;
            rect.SetParent(parent, false);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            return rect;
        }
    }
}
