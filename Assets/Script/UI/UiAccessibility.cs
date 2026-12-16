using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace InfraTown.UI
{
    public sealed class UiAccessibility : MonoBehaviour
    {
        private const string TextSizeKey = "InfraTown.TextSize";
        private const string ContrastKey = "InfraTown.HighContrast";

        [SerializeField] private RectTransform[] textRoots;
        [SerializeField] private RectTransform[] expandableWindows;
        [SerializeField] private TMP_Text[] scrollableLabels;
        [SerializeField] private TMP_Text dialogueBody;
        [SerializeField] private RectTransform dialoguePanel;

        private static event Action SettingsChanged;
        private readonly List<LabelStyle> labels = new List<LabelStyle>();
        private readonly List<ScrollRect> scrollViews = new List<ScrollRect>();
        private readonly Dictionary<Material, Material> contrastMaterials = new Dictionary<Material, Material>();
        private Vector2 dialogueTop;
        private bool initialized;

        internal static int TextSize => Mathf.Clamp(PlayerPrefs.GetInt(TextSizeKey), 0, 2);
        internal static bool HighContrast => PlayerPrefs.GetInt(ContrastKey) != 0;

        internal static void SetOptions(int size, bool contrast)
        {
            PlayerPrefs.SetInt(TextSizeKey, Mathf.Clamp(size, 0, 2));
            PlayerPrefs.SetInt(ContrastKey, contrast ? 1 : 0);
            PlayerPrefs.Save();
            SettingsChanged?.Invoke();
        }

        internal static void Attach(RectTransform root, bool fitWindow = false)
        {
            var group = root.gameObject.AddComponent<UiAccessibility>();
            group.textRoots = new[] { root };
            if (fitWindow) group.expandableWindows = new[] { root };
            group.Initialize();
        }

        private void Start() => Initialize();

        private void OnEnable()
        {
            if (initialized) SubscribeAndApply();
        }

        private void OnDisable() => SettingsChanged -= Apply;

        private void Initialize()
        {
            if (initialized) return;
            initialized = true;
            var scrolling = new HashSet<TMP_Text>();
            if (scrollableLabels != null)
            {
                foreach (var label in scrollableLabels)
                {
                    if (label == null) continue;
                    scrollViews.Add(MakeScrollable(label));
                    scrolling.Add(label);
                }
            }
            if (dialogueBody != null) scrolling.Add(dialogueBody);
            if (dialoguePanel != null) dialogueTop = dialoguePanel.anchorMax;

            var registered = new HashSet<TMP_Text>();
            if (textRoots != null)
                foreach (var root in textRoots)
                {
                    if (root == null) continue;
                    foreach (var label in root.GetComponentsInChildren<TMP_Text>(true))
                        if (registered.Add(label)) labels.Add(new LabelStyle(label, scrolling.Contains(label)));
                }

            if (isActiveAndEnabled) SubscribeAndApply();
        }

        private void SubscribeAndApply()
        {
            SettingsChanged += Apply;
            Apply();
        }

        private void OnDestroy()
        {
            SettingsChanged -= Apply;
            foreach (var label in labels) label.Dispose();
            foreach (var material in contrastMaterials.Values) Destroy(material);
        }

        private void OnRectTransformDimensionsChange()
        {
            if (initialized && isActiveAndEnabled) ResizeWindows(TextSize);
        }

        private void Apply()
        {
            if (this == null || !isActiveAndEnabled) return;
            int size = TextSize;
            float scale = size == 2 ? 1.30f : size == 1 ? 1.15f : 1f;
            bool contrast = HighContrast;
            ResizeWindows(size);
            foreach (var label in labels) label.Apply(scale, contrast, contrastMaterials);
            foreach (var scroll in scrollViews)
            {
                if (scroll == null || !scroll.isActiveAndEnabled || scroll.viewport == null) continue;
                LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.viewport);
                scroll.verticalNormalizedPosition = 1f;
            }
        }

        private void ResizeWindows(int size)
        {
            float expansion = size == 2 ? 1.20f : size == 1 ? 1.10f : 1f;
            if (expandableWindows != null)
            {
                foreach (var window in expandableWindows)
                {
                    if (window == null || !(window.parent is RectTransform parent) ||
                        parent.rect.width <= 0 || parent.rect.height <= 0 ||
                        window.rect.width <= 0 || window.rect.height <= 0) continue;
                    float fit = Mathf.Min((parent.rect.width - 32) / window.rect.width,
                        (parent.rect.height - 32) / window.rect.height);
                    window.localScale = Vector3.one * Mathf.Clamp(fit, 0.1f, expansion);
                }
            }
            if (dialoguePanel != null)
                dialoguePanel.anchorMax = dialogueTop + Vector2.up * (size * 0.045f);
        }

        private static ScrollRect MakeScrollable(TMP_Text label)
        {
            var content = label.rectTransform;
            var parent = content.parent;
            var region = GamePauseMenu.CreateRect(parent, label.name + " Scroll");
            region.SetSiblingIndex(content.GetSiblingIndex());
            region.anchorMin = content.anchorMin;
            region.anchorMax = content.anchorMax;
            region.pivot = content.pivot;
            region.anchoredPosition = content.anchoredPosition;
            region.sizeDelta = content.sizeDelta;
            var viewport = GamePauseMenu.SetFill(GamePauseMenu.CreateRect(region, "Viewport"));
            viewport.offsetMax = new Vector2(-24, 0);
            GamePauseMenu.AddImage(viewport, Color.clear, true);
            viewport.gameObject.AddComponent<RectMask2D>();

            content.SetParent(viewport, false);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
            label.alignment = TextAlignmentOptions.TopLeft;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var track = GamePauseMenu.CreateRect(region, "Scrollbar");
            track.anchorMin = new Vector2(1, 0);
            track.anchorMax = Vector2.one;
            track.offsetMin = new Vector2(-20, 1);
            track.offsetMax = new Vector2(-2, -1);
            GamePauseMenu.AddImage(track, new Color32(65, 72, 67, 255), true);
            var handle = GamePauseMenu.SetFill(GamePauseMenu.CreateRect(track, "Handle"));
            var handleImage = GamePauseMenu.AddImage(handle, new Color32(231, 234, 224, 255), true);
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.targetGraphic = handleImage;
            scrollbar.handleRect = handle;

            var scroll = region.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.inertia = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 35f;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return scroll;
        }

        internal static void ResetReadingPosition(TMP_Text label)
        {
            var scroll = label.GetComponentInParent<ScrollRect>();
            if (scroll == null || scroll.content != label.rectTransform) return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.viewport);
            scroll.verticalNormalizedPosition = 1f;
        }

        private sealed class LabelStyle
        {
            private readonly TMP_Text label;
            private readonly bool scrollable;
            private readonly float size;
            private readonly float minimum;
            private Material originalMaterial;
            private Material contrastMaterial;

            public LabelStyle(TMP_Text label, bool scrollable)
            {
                this.label = label;
                this.scrollable = scrollable;
                size = label.enableAutoSizing ? label.fontSizeMax : label.fontSize;
                minimum = label.enableAutoSizing ? label.fontSizeMin : size * 0.72f;
            }

            public void Apply(float scale, bool contrast, Dictionary<Material, Material> materials)
            {
                if (label == null) return;
                label.fontSize = size * scale;
                label.enableAutoSizing = !scrollable;
                if (scrollable)
                {
                    label.enableWordWrapping = true;
                    label.overflowMode = TextOverflowModes.Overflow;
                }
                else
                {
                    label.fontSizeMin = minimum;
                    label.fontSizeMax = size * scale;
                    label.overflowMode = TextOverflowModes.Ellipsis;
                }

                if (contrast && contrastMaterial == null)
                {
                    originalMaterial = label.fontSharedMaterial;
                    if (originalMaterial == null || !originalMaterial.HasProperty(ShaderUtilities.ID_OutlineWidth)) return;
                    if (!materials.TryGetValue(originalMaterial, out contrastMaterial))
                    {
                        contrastMaterial = new Material(originalMaterial);
                        contrastMaterial.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
                        contrastMaterial.SetColor(ShaderUtilities.ID_OutlineColor, Color.black);
                        contrastMaterial.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.25f);
                        contrastMaterial.EnableKeyword("OUTLINE_ON");
                        materials.Add(originalMaterial, contrastMaterial);
                    }
                    label.fontSharedMaterial = contrastMaterial;
                    label.OnPreRenderText += UseWhiteVertices;
                    label.UpdateMeshPadding();
                    label.SetVerticesDirty();
                }
                else if (!contrast) Dispose();
            }

            public void Dispose()
            {
                if (contrastMaterial == null) return;
                if (label != null)
                {
                    label.OnPreRenderText -= UseWhiteVertices;
                    label.fontSharedMaterial = originalMaterial;
                    label.UpdateMeshPadding();
                    label.SetVerticesDirty();
                }
                contrastMaterial = null;
            }

            private static void UseWhiteVertices(TMP_TextInfo text)
            {
                foreach (var mesh in text.meshInfo)
                {
                    if (mesh.colors32 == null) continue;
                    for (int i = 0; i < mesh.vertexCount; i++)
                        mesh.colors32[i] = new Color32(255, 255, 255, mesh.colors32[i].a);
                }
            }
        }
    }

    // Keep the saved value for Dark. The former Gray value falls back to White.
    internal enum UiColorMode { White = 0, Dark = 2 }

    internal sealed class UiColorTheme : IDisposable
    {
        private const string PreferenceKey = "InfraTown.UiColorMode";
        internal static event Action Changed;

        private readonly List<Graphic> graphics = new List<Graphic>();
        private readonly List<Graphic> destroyed = new List<Graphic>();
        private readonly Dictionary<Graphic, GraphicColor> colors = new Dictionary<Graphic, GraphicColor>();
        private readonly Scene scene;
        private float nextRefresh;

        internal static UiColorMode Mode => PlayerPrefs.GetInt(PreferenceKey) == (int)UiColorMode.Dark
            ? UiColorMode.Dark
            : UiColorMode.White;

        internal static Color ReadableInk(Color original) => Mode == UiColorMode.Dark ? LightenInk(original) : original;

        internal static void SetMode(UiColorMode mode)
        {
            PlayerPrefs.SetInt(PreferenceKey, (int)mode);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        internal UiColorTheme(Scene scene)
        {
            this.scene = scene;
            Changed += ScheduleRefresh;
            ScheduleRefresh();
        }

        public void Dispose()
        {
            Changed -= ScheduleRefresh;
            RestoreColors();
        }

        private void ScheduleRefresh() => nextRefresh = 0f;

        internal void Refresh()
        {
            if (Time.unscaledTime < nextRefresh) return;

            if (Mode == UiColorMode.White)
            {
                RestoreColors();
                nextRefresh = float.PositiveInfinity;
                return;
            }

            // Catalog items, save slots and other popups can be created after the scene loads.
            nextRefresh = Time.unscaledTime + .15f;
            foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas || canvas.gameObject.scene != scene) continue;
                canvas.GetComponentsInChildren(true, graphics);
                foreach (var graphic in graphics)
                    if (graphic != null) ApplyDarkColor(graphic);
            }
            foreach (var entry in colors)
                if (entry.Key == null) destroyed.Add(entry.Key);
            foreach (var graphic in destroyed) colors.Remove(graphic);
            destroyed.Clear();
        }

        private void ApplyDarkColor(Graphic graphic)
        {
            Color current = graphic.color;
            bool tracked = colors.TryGetValue(graphic, out var previous);
            Color original = tracked && current == previous.Applied ? previous.Original : current;
            Color themed = original;

            if (graphic is TextMeshProUGUI)
            {
                themed = LightenInk(original);
            }
            else if (graphic is Image image)
            {
                themed = DarkenImage(image, original);
            }

            if (current != themed) graphic.color = themed;
            if (themed != original) colors[graphic] = new GraphicColor(original, themed);
            else if (tracked) colors.Remove(graphic);
        }

        private void RestoreColors()
        {
            foreach (var entry in colors)
                if (entry.Key != null && entry.Key.color == entry.Value.Applied)
                    entry.Key.color = entry.Value.Original;
            colors.Clear();
        }

        private static Color DarkenImage(Image image, Color original)
        {
            string spriteName = image.sprite != null ? image.sprite.name : "";

            // Tint interface chrome while preserving the original sprite shape, outlines and alpha.
            if (image.TryGetComponent<TMP_InputField>(out _))
                return Tint(original, new Color32(53, 63, 73, 255));
            if (image.name == "Keyboard Focus") return LightenInk(original);

            switch (spriteName)
            {
                case "Panel":
                case "Card":
                    return Tint(original, new Color32(53, 63, 73, 255));
                case "ArrowDown":
                case "Button":
                case "Tab":
                case "Pause":
                case "Play":
                    return Tint(original, new Color32(95, 108, 124, 255));
                case "SelectedButton":
                case "SelectedTab":
                    return Tint(original, new Color32(105, 129, 151, 255));
                case "wallet":
                case "zap":
                case "flame":
                case "users":
                case "smile":
                case "calendar-days":
                    return LightenInk(original);
                default:
                    return original;
            }
        }

        private static Color LightenInk(Color original)
        {
            float luminance = 0.213f * original.r + 0.715f * original.g + 0.072f * original.b;
            if (luminance >= .68f) return original;
            Color readable = Color.Lerp(original, Color.white, .78f);
            readable.a = original.a;
            return readable;
        }

        private static Color Tint(Color source, Color multiplier) => source * multiplier;

        private readonly struct GraphicColor
        {
            public readonly Color Original;
            public readonly Color Applied;

            public GraphicColor(Color original, Color applied)
            {
                Original = original;
                Applied = applied;
            }
        }
    }
}
