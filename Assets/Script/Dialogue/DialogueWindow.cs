using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace InfraTown.EventSystem
{
    public sealed class DialogueWindow : MonoBehaviour
    {
        [SerializeField] private DialogueEventManager manager;
        [SerializeField] private GameObject window;
        [SerializeField] private TMP_Text speakerLabel;
        [SerializeField] private Image portrait;
        [SerializeField] private ScrollRect bodyScroll;
        [SerializeField] private TMP_Text bodyText;
        [SerializeField] private Button skipButton;
        [SerializeField] private Button autoButton;
        [SerializeField] private TMP_Text autoLabel;
        [SerializeField] private Sprite autoOnSprite;

        private int lineShownFrame = -1;
        private Sprite autoOffSprite;

        private void Awake()
        {
            // 자체 QA 2026-12-16: Map_Build 씬은 Skip·Auto 버튼이 연결되지 않아 Awake·OnDisable에서 예외가 났음 — 없으면 그 버튼만 빼고 동작
            if (manager == null) manager = DialogueEventManager.Instance;
            if (autoButton != null && autoButton.image != null) autoOffSprite = autoButton.image.sprite;
            if (portrait != null) portrait.preserveAspect = true; // 인물 그림(세로로 긴 전신)이 칸에 맞춰 늘어나지 않게
            if (window != null) window.SetActive(false);
        }

        private void OnEnable()
        {
            if (manager == null) manager = DialogueEventManager.Instance;
            if (manager == null) return;
            manager.OnLineShown += HandleLineShown;
            manager.OnVisibleTextChanged += UpdateVisibleText;
            manager.OnAutoModeChanged += UpdateAutoButton;
            manager.OnDialogueEnded += HideWindow;
            if (skipButton != null) skipButton.onClick.AddListener(SkipDialogue);
            if (autoButton != null) autoButton.onClick.AddListener(ToggleAuto);
            UpdateAutoButton(manager.IsAutoMode);
        }

        private void OnDisable()
        {
            if (manager == null) return;
            manager.OnLineShown -= HandleLineShown;
            manager.OnVisibleTextChanged -= UpdateVisibleText;
            manager.OnAutoModeChanged -= UpdateAutoButton;
            manager.OnDialogueEnded -= HideWindow;
            if (skipButton != null) skipButton.onClick.RemoveListener(SkipDialogue);
            if (autoButton != null) autoButton.onClick.RemoveListener(ToggleAuto);
            if (window != null) window.SetActive(false);
        }

        private void Update()
        {
            if (!CanUseDialogueControls() || lineShownFrame == Time.frameCount) return;

            // Enter와 마우스 클릭은 기본 입력을 사용하는 매니저에서 처리한다.
            if (Input.GetKeyDown(KeyCode.Space) ||
                (!manager.HandleInput && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))))
                manager.Advance();
        }

        private void HandleLineShown(DialogueLine line, int index, int total)
        {
            if (!window.activeSelf)
            {
                UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
                window.SetActive(true);
            }

            lineShownFrame = Time.frameCount;
            string speaker = manager.GetCurrentSpeakerName();
            speakerLabel.text = string.IsNullOrWhiteSpace(speaker) ? "이야기" : speaker;

            portrait.sprite = manager.RightPortrait;
            portrait.color = manager.RightPortraitColor;
            portrait.gameObject.SetActive(portrait.sprite != null);

            bodyText.text = manager.GetCurrentText();
            bodyText.maxVisibleCharacters = int.MaxValue;
            bodyText.ForceMeshUpdate();
            UpdateVisibleText(manager.GetVisibleText());
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)bodyScroll.transform);
            bodyScroll.StopMovement();
            bodyScroll.verticalNormalizedPosition = 1f;
        }

        private void UpdateVisibleText(string visibleText)
        {
            // TMP skips markup and treats surrogate pairs as one character.
            var info = bodyText.textInfo;
            int count = 0;
            while (count < info.characterCount &&
                   info.characterInfo[count].index + info.characterInfo[count].stringLength <= visibleText.Length)
                count++;
            bodyText.maxVisibleCharacters = count;
        }

        private void UpdateAutoButton(bool enabled)
        {
            if (autoLabel != null) autoLabel.text = enabled ? "Auto ON" : "Auto";
            if (autoButton != null && autoButton.image != null) autoButton.image.sprite = enabled && autoOnSprite != null ? autoOnSprite : autoOffSprite;
        }

        private bool CanUseDialogueControls() => manager != null && window != null && window.activeSelf && !manager.IsHeldByMenu;

        private void SkipDialogue()
        {
            if (CanUseDialogueControls()) manager.Skip();
        }

        private void ToggleAuto()
        {
            if (CanUseDialogueControls()) manager.ToggleAutoMode();
        }

        private void HideWindow(DialogueData dialogue) => window.SetActive(false);
    }
}
