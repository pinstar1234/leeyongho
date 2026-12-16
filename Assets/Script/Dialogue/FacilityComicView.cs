using System.Collections.Generic;
using InfraTown.Services;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

namespace InfraTown.EventSystem
{
    [RequireComponent(typeof(CutsceneManager), typeof(DialogueTriggers))]
    public sealed class FacilityComicView : MonoBehaviour
    {
        [SerializeField] private Font font;
        [SerializeField] private bool showPreviewButton;
        [SerializeField] private Vector2 previewButtonPosition = new Vector2(-130, -118);
        private CutsceneManager player;
        private RectTransform screen, page, menu, launcher;
        private Text progress;
        private readonly List<Image> layers = new List<Image>();
        private int used, shownFrame;
        private float elapsed;
        private static readonly Color Ink = new Color32(26, 39, 45, 255);
        private static readonly Color Green = new Color32(34, 115, 96, 255);
        private static readonly Color Rust = new Color32(152, 78, 60, 255);

        private void Awake()
        {
            player = GetComponent<CutsceneManager>();
            var root = Box(transform, "Facility comics");
            var canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1050; // Below the pause menu
            var scaler = root.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            root.gameObject.AddComponent<GraphicRaycaster>();

            screen = Box(root, "Comic");
            // The page and its panels pass clicks through to this full-screen target.
            Clickable(screen, Color.black, Advance).transition = Selectable.Transition.None;
            var area = Box(screen, "Reading area");
            area.offsetMin = new Vector2(16, 60);
            area.offsetMax = new Vector2(-16, -14);
            page = Box(area, "Page");
            var paper = page.gameObject.AddComponent<Image>();
            paper.color = Color.white;
            paper.raycastTarget = false;
            page.gameObject.AddComponent<RectMask2D>();
            var fit = page.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 16f / 9f;
            var bottom = new Vector2(.5f, 0);
            progress = Label(At(screen, "Progress", bottom, 0, 30, 440, 56), "", 25);
            screen.gameObject.SetActive(false);
            if (showPreviewButton && Debug.isDebugBuild) BuildPreview(root);
        }

        private void BuildPreview(RectTransform root)
        {
            launcher = Key(root, Vector2.one, previewButtonPosition.x, previewButtonPosition.y, 212, "컷신 테스트", Green,
                () => menu.gameObject.SetActive(true)).GetComponent<RectTransform>();
            menu = Box(root, "Preview menu");
            Clickable(menu, new Color(0, 0, 0, .62f), () => menu.gameObject.SetActive(false));
            var center = new Vector2(.5f, .5f);
            var card = At(menu, "Facilities", center, 0, 0, 660, 540);
            card.gameObject.AddComponent<Image>().color = Ink;
            Label(At(card, "Title", center, 0, 211, 600, 60), "시설별 컷신 미리보기", 34);
            int row = 0;
            foreach (var facility in GetComponent<DialogueTriggers>().Facilities)
            {
                string name = facility.service switch
                {
                    ServiceType.Hospital => "병원",
                    ServiceType.School => "학교",
                    ServiceType.FireStation => "소방서",
                    ServiceType.Police => "경찰서",
                    _ => facility.service.ToString()
                };
                int y = 120 - 84 * row++;
                Label(At(card, name, center, -208, y, 180, 60), name, 28);
                Key(card, center, -10, y, 184, "미설치", Rust, () => Preview(facility.missingCutscene));
                Key(card, center, 194, y, 184, "설치", Green, () => Preview(facility.installedCutscene));
            }
            Key(card, center, 0, -209, 200, "닫기", Color.gray, () => menu.gameObject.SetActive(false));
            menu.gameObject.SetActive(false);
        }

        private bool CanPreview => !player.IsPlaying && !player.IsHeldByMenu &&
            TutorialDialogues.Instance?.IsActive != true &&
            !InfraTown.UI.ConstructionHelpWindow.IsOpen && !InfraTown.UI.GamePauseMenu.IsTownModalOpen &&
            (DialogueEventManager.Instance == null || !DialogueEventManager.Instance.IsBusy);

        private void Preview(CutsceneData comic)
        {
            // Repeatable comics bypass the dialogue and facility completion flags.
            if (CanPreview && comic != null && !comic.playOnce) player.Play(comic);
        }

        private void OnEnable()
        {
            player.OnShotShown += Show;
            player.OnCutsceneEnded += Hide;
        }

        private void OnDisable()
        {
            player.OnShotShown -= Show;
            player.OnCutsceneEnded -= Hide;
            Hide(null);
        }

        private void Hide(CutsceneData _)
        {
            screen.gameObject.SetActive(false);
            ClearPage();
        }

        private void ClearPage()
        {
            for (int i = 0; i < used; i++) layers[i].gameObject.SetActive(false);
            used = 0;
        }

        private void Show(CutsceneShot shot, int index, int total)
        {
            if (menu != null) menu.gameObject.SetActive(false);
            if (launcher != null) launcher.gameObject.SetActive(false);
            screen.gameObject.SetActive(true);
            shownFrame = Time.frameCount;
            progress.text = $"{player.CurrentPageIndex + 1} 페이지     ·     {index + 1} / {total} 컷";
            if (index == 0 || shot.newPage) ClearPage();
            if (used > 0) layers[used - 1].rectTransform.anchoredPosition = Vector2.zero;
            if (used == layers.Count)
            {
                var image = Box(page, "Panel").gameObject.AddComponent<Image>();
                image.raycastTarget = false;
                layers.Add(image);
            }
            var layer = layers[used++];
            layer.sprite = shot.image;
            layer.gameObject.SetActive(true);
            elapsed = 0;
            layer.rectTransform.anchoredPosition = Vector2.up * 2000;
        }

        private void Advance()
        {
            if (player.IsComic && !player.IsHeldByMenu && shownFrame != Time.frameCount)
                player.Next();
        }

        private void LateUpdate()
        {
            if (launcher != null)
            {
                bool available = CanPreview && showPreviewButton;
                if (!available) menu.gameObject.SetActive(false);
                launcher.gameObject.SetActive(available && !menu.gameObject.activeSelf);
            }
            if (used == 0 || player.IsHeldByMenu) return;
            if (elapsed < .36f)
            {
                elapsed += Time.unscaledDeltaTime;
                float offset = 1 - Mathf.SmoothStep(0, 1, elapsed / .36f);
                layers[used - 1].rectTransform.anchoredPosition = Vector2.up * (page.rect.height * offset);
            }
        }

        private static RectTransform Box(Transform parent, string title)
        {
            var rect = (RectTransform)new GameObject(title, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        private static RectTransform At(Transform parent, string title, Vector2 anchor,
            float x, float y, float width, float height)
        {
            var rect = Box(parent, title);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
            return rect;
        }

        private Text Label(RectTransform rect, string title, int size)
        {
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.text = title;
            return text;
        }

        private static Button Clickable(RectTransform rect, Color color, UnityAction action)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(action);
            return button;
        }

        private Button Key(Transform parent, Vector2 anchor, float x, float y, float width,
            string title, Color color, UnityAction action)
        {
            var rect = At(parent, title, anchor, x, y, width, 60);
            Label(Box(rect, "Label"), title, 26);
            return Clickable(rect, color, action);
        }
    }
}
