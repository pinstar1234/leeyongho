using UnityEngine;
using TMPro;

namespace InfraTown.Economy
{
    public class EconomyUI : MonoBehaviour
    {
        [Header("UI Component")]
        [SerializeField] private TextMeshProUGUI moneyText;

        private void Start()
        {
            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.OnMoneyChanged += UpdateMoneyUI;
                UpdateMoneyUI(EconomyManager.Instance.CurrentMoney, 0);
            }
        }

        private void OnDestroy()
        {
            if (EconomyManager.Instance != null)
            {
                EconomyManager.Instance.OnMoneyChanged -= UpdateMoneyUI;
            }
        }

        private void UpdateMoneyUI(int currentBalance, int changeAmount)
        {
            if (moneyText != null)
            {
                moneyText.text = EconomyManager.FormatManWon(currentBalance);
            }
        }
    }
}
