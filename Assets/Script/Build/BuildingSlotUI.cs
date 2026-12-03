using UnityEngine;
using UnityEngine.UI;
using TMPro;
using InfraTown.Building;
using InfraTown.Economy;
using InfraTown.Population;

namespace InfraTown.UI
{
    public class BuildingSlotUI : MonoBehaviour
    {
        [Header("UI Data")]
        [SerializeField] private BuildingData buildingData;

        [Header("UI Components")]
        [SerializeField] private Button button;
        [SerializeField] private Image iconImage;
        [SerializeField] private TextMeshProUGUI nameText;
        [SerializeField] private TextMeshProUGUI footprintText;
        [SerializeField] private TextMeshProUGUI lockInfoText; // 예: "잠김 (필요 인구: 50명)"
        [SerializeField] private GameObject lockOverlay;      // 자물쇠 어두운 패널

        private void Start()
        {
            if (button != null)
            {
                button.onClick.AddListener(OnClickSlot);
            }

            if (PopulationManager.Instance != null)
            {
                PopulationManager.Instance.OnPopulationChanged += HandlePopulationChanged;
            }

            InitUI();
        }

        private void OnDestroy()
        {
            if (PopulationManager.Instance != null)
            {
                PopulationManager.Instance.OnPopulationChanged -= HandlePopulationChanged;
            }
        }

        public void SetupSlot(BuildingData data)
        {
            buildingData = data;
            InitUI();
        }

        private void InitUI()
        {
            if (buildingData == null) return;

            if (nameText != null) nameText.text = buildingData.buildingName;
            bool hasIcon = buildingData.buildingIcon != null;
            if (iconImage != null)
            {
                iconImage.sprite = buildingData.buildingIcon;
                iconImage.gameObject.SetActive(hasIcon);
            }
            if (footprintText != null)
            {
                Vector2Int size = buildingData.GridSize;
                footprintText.text = $"{size.x} x {size.y}";
                footprintText.gameObject.SetActive(!hasIcon);
            }

            int currentPop = PopulationManager.Instance != null ? PopulationManager.Instance.CurrentPopulation : 0;
            UpdateLockState(currentPop);
        }

        private void HandlePopulationChanged(int currentPop, int maxCapacity)
        {
            UpdateLockState(currentPop);
        }

        /// <summary>
        /// 현재 인구수에 따른 잠금/해금 비주얼 갱신
        /// </summary>
        private void UpdateLockState(int currentPop)
        {
            if (buildingData == null) return;

            bool isUnlocked = currentPop >= buildingData.requiredPopulation;

            if (button != null) button.interactable = isUnlocked;
            if (lockOverlay != null) lockOverlay.SetActive(!isUnlocked);

            if (lockInfoText != null)
            {
                if (isUnlocked)
                {
                    lockInfoText.text = EconomyManager.FormatManWon(buildingData.constructionCost);
                }
                else
                {
                    lockInfoText.text = $"필요 인구 {buildingData.requiredPopulation}명";
                }
            }
        }

        private void OnClickSlot()
        {
            if (buildingData != null)
            {
                BuildingManager.Instance?.SelectBuildingToBuild(buildingData); //
                BuildingUIManager.Instance?.CloseBuildMenu(); // ★ 건설 시작 시 메뉴 닫기 추가
            }
        }
    }
}
