using System.Collections.Generic;
using InfraTown.Save;
using InfraTown.UI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UIEventSystem = UnityEngine.EventSystems.EventSystem;

public class MainMenuManager : MonoBehaviour
{
    public string nextSceneName = "GameScene";
    [SerializeField] private Button startButton;
    [SerializeField] private Button continueButton;
    [SerializeField] private Button loadButton;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button exitButton;
    [SerializeField] private TextMeshProUGUI continueLabel;
    [SerializeField] private Image menuShade;
    [SerializeField] private GamePauseMenu.MenuSkin dialogSkin;

    private Button[] _buttons;
    private RectTransform _overlay;
    private RectTransform _settings;
    private RectTransform _loadSlots;
    private Button _settingsBack;
    private Selectable _firstLoadControl;
    private Button _modalButton;
    private TextMeshProUGUI _status;
    private bool _openingGame;
    private UiColorTheme _colorTheme;

    private void Start()
    {
        GamePauseMenu.ReadSettings();
        if (startButton == null || continueButton == null || loadButton == null ||
            settingsButton == null || exitButton == null) return;

        _buttons = new[] { startButton, continueButton, loadButton, settingsButton, exitButton };
        foreach (var button in _buttons)
            UiAccessibility.Attach((RectTransform)button.transform);
        continueButton.interactable = SaveSystem.HasResume();
        if (continueLabel != null && !continueButton.interactable)
            continueLabel.color = new Color32(197, 204, 189, 255);
        continueButton.onClick.AddListener(ContinueGame);
        loadButton.onClick.AddListener(() => OpenPanel(_loadSlots, loadButton, _firstLoadControl));
        settingsButton.onClick.AddListener(() => OpenPanel(_settings, settingsButton, _settingsBack));
        GamePauseMenu.LinkNavigation(new List<Selectable>(_buttons).FindAll(button => button.interactable).ToArray());

        var canvas = startButton.GetComponentInParent<Canvas>();
        _overlay = GamePauseMenu.SetFill(GamePauseMenu.CreateRect(canvas.transform, "Title Dialogs"));
        GamePauseMenu.AddImage(_overlay, new Color(0.06f, 0.10f, 0.08f, 0.56f), true);
        _settings = GamePauseMenu.CreateSettingsPanel(_overlay, ClosePanel, out _settingsBack, dialogSkin);
        BuildLoadPanel();
        _overlay.gameObject.SetActive(false);

        var rect = GamePauseMenu.CreateRect(startButton.transform.parent, "Title Status", 380, 52);
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
        rect.anchoredPosition = new Vector2(-224, -266);
        _status = GamePauseMenu.CreateLabel(rect, "", 19);
        _colorTheme = new UiColorTheme(gameObject.scene);
    }

    private void Update()
    {
        if (!_openingGame && _overlay != null && _overlay.gameObject.activeSelf && Input.GetKeyDown(KeyCode.Escape))
            ClosePanel();
    }

    private void LateUpdate() => _colorTheme?.Refresh();

    private void OnDestroy() => _colorTheme?.Dispose();

    public void OnClickStart()
    {
        if (_openingGame) return;
        _openingGame = true;
        SaveSystem.ClearPendingLoad();
        SaveSystem.SetCurrentSlot(1);
        Time.timeScale = 1f;
        SceneManager.LoadScene(nextSceneName);
    }

    public void OnClickExit() => GamePauseMenu.ExitApplication();

    private void ContinueGame()
    {
        if (_openingGame) return;
        _openingGame = SaveSystem.ContinueResume();
        if (!_openingGame) _status.text = SaveSystem.LastError;
    }

    private void BuildLoadPanel()
    {
        _loadSlots = GamePauseMenu.CreatePanel(_overlay, "불러오기", 548, dialogSkin);
        _loadSlots.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 560);
        var status = GamePauseMenu.CreateLabel(
            GamePauseMenu.CreateRect(_loadSlots, "Load Status", 448, 52, 0, -143), "", 19);
        bool styled = dialogSkin?.IsConfigured == true;
        if (styled) status.color = GamePauseMenu.MenuInk;
        var navigation = new List<Selectable>();
        var slots = SaveSystem.GetLoadSlots();
        for (int i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            var (slotName, summary) = GamePauseMenu.GetSlotLabelParts(slot);
            var button = GamePauseMenu.CreateButton(_loadSlots, $"{slotName}   {summary}",
                165 - i * 51, () =>
                {
                    if (_openingGame) return;
                    _openingGame = SaveSystem.ContinueGame(slot.slot);
                    if (!_openingGame) status.text = SaveSystem.LastError;
                }, 45, dialogSkin);
            button.interactable = !slot.isEmpty && !slot.isBroken;
            var row = (RectTransform)button.transform;
            row.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 460);
            if (styled) StyleLoadRow(button, slotName, summary, slot.isAutoSave);
            if (button.interactable) navigation.Add(button);
        }
        if (navigation.Count == 0) status.text = "불러올 수 있는 저장이 없어요.";
        navigation.Add(GamePauseMenu.CreateButton(_loadSlots, "뒤로", -208, ClosePanel, 50, dialogSkin, primary: true));
        _firstLoadControl = navigation[0];
        GamePauseMenu.LinkNavigation(navigation.ToArray());
        UiAccessibility.Attach(_loadSlots, fitWindow: true);
    }

    private void StyleLoadRow(Button button, string slotName, string summary, bool isAutoSave)
    {
        if (isAutoSave && button.interactable)
            GamePauseMenu.SetMenuSelection(button, true, dialogSkin);
        Color ink = button.interactable ? GamePauseMenu.MenuInk : new Color32(77, 84, 69, 255);
        var name = button.GetComponentInChildren<TextMeshProUGUI>();
        name.text = slotName;
        name.color = ink;
        name.alignment = TextAlignmentOptions.MidlineLeft;
        name.rectTransform.anchorMax = new Vector2(.39f, 1f);
        name.rectTransform.offsetMin = new Vector2(24, 4);
        name.rectTransform.offsetMax = new Vector2(-8, -2);

        var summaryRect = GamePauseMenu.CreateRect(button.transform, "Slot Summary");
        summaryRect.anchorMin = new Vector2(.39f, 0f);
        summaryRect.anchorMax = Vector2.one;
        summaryRect.offsetMin = new Vector2(8, 4);
        summaryRect.offsetMax = new Vector2(-24, -2);
        var details = GamePauseMenu.CreateLabel(summaryRect, summary, 21);
        details.color = ink;
        details.alignment = TextAlignmentOptions.MidlineRight;
    }

    private void OpenPanel(RectTransform panel, Button opener, Selectable firstControl)
    {
        foreach (var button in _buttons) button.gameObject.SetActive(false);
        if (menuShade != null) menuShade.gameObject.SetActive(false);
        _status.text = "";
        _modalButton = opener;
        _settings.gameObject.SetActive(panel == _settings);
        _loadSlots.gameObject.SetActive(panel == _loadSlots);
        _overlay.gameObject.SetActive(true);
        UIEventSystem.current?.SetSelectedGameObject(firstControl.gameObject);
    }

    private void ClosePanel()
    {
        PlayerPrefs.Save();
        _overlay.gameObject.SetActive(false);
        foreach (var button in _buttons) button.gameObject.SetActive(true);
        if (menuShade != null) menuShade.gameObject.SetActive(true);
        UIEventSystem.current?.SetSelectedGameObject(_modalButton.gameObject);
    }
}
