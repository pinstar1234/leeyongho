using UnityEngine;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;

namespace InfraTown.UI
{
    public class ToastUIManager : MonoBehaviour
    {
        public static ToastUIManager Instance { get; private set; }

        [Header("Toast UI 요소")]
        [SerializeField] private RectTransform toastRect;      // 토스트 배경 패널의 RectTransform
        [SerializeField] private CanvasGroup toastCanvasGroup; // 투명도 제어용 CanvasGroup
        [SerializeField] private Image backgroundImage;        // 배경 색상 변경용 Image
        [SerializeField] private TextMeshProUGUI messageText;  // 알림 텍스트

        [Header("색상 및 연출 설정")]
        [SerializeField] private Color warningColor = new Color(0.85f, 0.2f, 0.2f, 0.95f); // 경고(빨강)
        [SerializeField] private Color infoColor = new Color(0.15f, 0.25f, 0.4f, 0.95f);   // 일반 안내(남색)
        [SerializeField] private float displayDuration = 1.6f; // 떠 있는 시간

        [SerializeField] private Sprite constructionCardSprite;
        [SerializeField] private Sprite constructionCheckIcon;

        private Vector2 _targetPos;
        private Vector2 _defaultSize;
        private Sequence _toastSequence;
        private RectTransform _constructionCard;
        private TextMeshProUGUI _constructionLabel;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            InfraTown.Core.TextFit.ShrinkToFit(messageText, 0.6f); // 긴 안내 문구가 칸을 넘치지 않게 (자체 QA 2026-12-16)

            if (toastRect != null)
            {
                _targetPos = toastRect.anchoredPosition;
                _defaultSize = toastRect.sizeDelta;
                if (constructionCardSprite != null && constructionCheckIcon != null && messageText != null)
                    CreateConstructionCard();
                toastRect.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// 화면 상단에 토스트 메시지를 띄웁니다. (isWarning = true면 빨간 배경 + 흔들림 효과)
        /// </summary>
        public void ShowToast(string message, bool isWarning = true) =>
            ShowToast(message, isWarning, isConstructionComplete: false);

        public void ShowConstructionComplete(string buildingName, int count = 1, string counter = "개")
        {
            string quantity = count > 1 ? $" {count}{counter}" : "";
            ShowToast($"{buildingName}{quantity} 건설 완료", false, isConstructionComplete: true);
        }

        private void ShowToast(string message, bool isWarning, bool isConstructionComplete)
        {
            if (toastRect == null || messageText == null) return;

            _toastSequence?.Kill();
            toastRect.gameObject.SetActive(true);

            bool useConstructionCard = isConstructionComplete && _constructionCard != null;
            if (_constructionCard != null)
            {
                _constructionCard.gameObject.SetActive(useConstructionCard);
                messageText.enabled = !useConstructionCard;
                toastRect.sizeDelta = useConstructionCard ? new Vector2(520, 76) : _defaultSize;
            }

            if (useConstructionCard) _constructionLabel.text = message;
            else messageText.text = message;
            if (backgroundImage != null)
            {
                if (_constructionCard != null) backgroundImage.enabled = !useConstructionCard;
                backgroundImage.color = isWarning ? warningColor : infoColor;
            }

            // 시작 위치: 목표 위치보다 80픽셀 위쪽에서 투명하게 시작
            Vector2 targetPos = _targetPos + (useConstructionCard ? new Vector2(0f, -42f) : Vector2.zero);
            toastRect.anchoredPosition = targetPos + new Vector2(0f, useConstructionCard ? 24f : 80f);
            toastRect.localScale = Vector3.one * 0.9f;
            if (toastCanvasGroup != null) toastCanvasGroup.alpha = 0f;

            _toastSequence = DOTween.Sequence();
            _toastSequence.SetUpdate(true); // 일시정지 상태에서도 정상 작동

            // 1. 스르륵 내려오며 선명해짐 (0.25초)
            Ease appear = useConstructionCard ? Ease.OutCubic : Ease.OutBack;
            _toastSequence.Append(toastRect.DOAnchorPos(targetPos, 0.25f).SetEase(appear));
            _toastSequence.Join(toastRect.DOScale(Vector3.one, 0.25f).SetEase(appear));
            if (toastCanvasGroup != null)
            {
                _toastSequence.Join(toastCanvasGroup.DOFade(1f, 0.2f));
            }

            // 경고 메시지일 경우 좌우로 가볍게 떨리는 피드백 추가
            if (isWarning)
            {
                _toastSequence.Append(toastRect.DOShakeAnchorPos(0.25f, new Vector2(15f, 0f), 25, 90f, false, true));
            }

            // 2. 지정된 시간만큼 대기
            _toastSequence.AppendInterval(useConstructionCard ? 2.4f : displayDuration);

            // 3. 다시 위로 올라가며 사라짐 (0.25초)
            _toastSequence.Append(toastRect.DOAnchorPos(targetPos + new Vector2(0f, useConstructionCard ? 22f : 60f), 0.25f).SetEase(Ease.InCubic));
            if (toastCanvasGroup != null)
            {
                _toastSequence.Join(toastCanvasGroup.DOFade(0f, 0.2f));
            }

            _toastSequence.OnComplete(() =>
            {
                toastRect.gameObject.SetActive(false);
            });
        }

        private void CreateConstructionCard()
        {
            _constructionCard = GamePauseMenu.SetFill(GamePauseMenu.CreateRect(toastRect, "Construction Complete"));
            var background = GamePauseMenu.AddImage(_constructionCard, Color.white);
            background.sprite = constructionCardSprite;
            background.type = Image.Type.Sliced;

            var iconRect = GamePauseMenu.CreateRect(_constructionCard, "Check", 38, 38);
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0, 0.5f);
            iconRect.anchoredPosition = new Vector2(44, 0);
            var icon = GamePauseMenu.AddImage(iconRect, new Color32(42, 95, 57, 255));
            icon.sprite = constructionCheckIcon;
            icon.preserveAspect = true;

            var labelRect = GamePauseMenu.SetFill(GamePauseMenu.CreateRect(_constructionCard, "Message"));
            labelRect.offsetMin = new Vector2(78, 9);
            labelRect.offsetMax = new Vector2(-22, -9);
            _constructionLabel = GamePauseMenu.CreateLabel(labelRect, "", 30);
            _constructionLabel.font = messageText.font;
            _constructionLabel.color = new Color32(54, 49, 40, 255);
            _constructionLabel.alignment = TextAlignmentOptions.MidlineLeft;
            _constructionLabel.enableWordWrapping = false;
            _constructionLabel.richText = false;
            UiAccessibility.Attach(_constructionCard);
            _constructionCard.gameObject.SetActive(false);
        }
    }
}
