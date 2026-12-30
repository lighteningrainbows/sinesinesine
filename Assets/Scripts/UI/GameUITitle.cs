using UnityEngine;
using UnityEngine.UI;

public class GameUITitle : MonoBehaviour
{
    [SerializeField] private RectTransform main, options;
    [SerializeField] private GameUIMenuButton[] mainButtons, optionsButtons;
    [SerializeField] private GameUIVolumeMeter[] meters;
    [SerializeField] private GameUIAudio audioSettings;
    private int selected;
    private float nextInput;
    private bool InOptions => options.gameObject.activeSelf;

    private void Start()
    {
        Time.timeScale = 1;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        GameManager.Instance?.ChangeState(GameState.Title);
        ShowOptions(false);
    }

    private void Update()
    {
        if (InOptions && GameUIMenuButton.Cancelled) { ShowOptions(false); return; }
        if (GameUIMenuButton.Confirmed)
        {
            if (InOptions) ActivateOption(selected); else Activate(selected);
            return;
        }
        Vector2 input = GameUIMenuButton.Direction();
        if (input.sqrMagnitude < .25f) { nextInput = 0; return; }
        if (Time.unscaledTime < nextInput) return;
        nextInput = Time.unscaledTime + .18f;
        var buttons = InOptions ? optionsButtons : mainButtons;
        if (Mathf.Abs(input.y) > .5f)
            SelectCurrent(GameUIMenuButton.Next(buttons, selected, input.y > 0 ? -1 : 1));
        else if (InOptions && selected < 2 && Mathf.Abs(input.x) > .5f)
            ChangeVolume(selected * 2 + (input.x > 0 ? 1 : 0));
    }

    private void ShowOptions(bool show)
    {
        main.gameObject.SetActive(!show);
        options.gameObject.SetActive(show);
        mainButtons[1].button.interactable = GameUISave.HasSave;
        selected = 0;
        nextInput = 0;
        Refresh();
    }

    private void Refresh()
    {
        var buttons = InOptions ? optionsButtons : mainButtons;
        for (int i = 0; i < buttons.Length; i++) buttons[i].Highlight(i == selected);
        meters[0].SetValue(GameUIAudio.Music);
        meters[1].SetValue(GameUIAudio.Effects);
    }

    private void SelectCurrent(int index) { selected = index; Refresh(); }
    public void Select(int index) { if (!InOptions && mainButtons[index].button.interactable) SelectCurrent(index); }
    public void SelectOption(int index) { if (InOptions) SelectCurrent(index); }
    public void Activate(int index)
    {
        if (InOptions || !mainButtons[index].button.interactable) return;
        switch (index)
        {
            case 0: GameUISave.NewGame(); break;
            case 1: GameUISave.Continue(); break;
            case 2: ShowOptions(true); break;
            case 3: Application.Quit(); break;
        }
    }
    public void ActivateOption(int index)
    {
        if (!InOptions) return;
        if (index == 2) ShowOptions(false);
        else SelectOption(index);
    }
    public void ChangeVolume(int action)
    {
        if (!InOptions) return;
        int row = action / 2;
        int steps = meters[row].SegmentCount;
        float current = row == 0 ? GameUIAudio.Music : GameUIAudio.Effects;
        int value = Mathf.Clamp(Mathf.RoundToInt(current * steps) + (action % 2 == 0 ? -1 : 1), 0, steps);
        audioSettings.SetVolume(row == 0, (float)value / steps);
        SelectCurrent(row);
    }

#if UNITY_EDITOR
    public bool HasLayout => main != null && options != null;
    public void Configure(RectTransform mainRoot, RectTransform optionsRoot, GameUIMenuButton[] title,
        GameUIMenuButton[] settings, GameUIVolumeMeter[] volume, GameUIAudio audio)
    {
        main = mainRoot; options = optionsRoot;
        mainButtons = title; optionsButtons = settings;
        meters = volume; audioSettings = audio;
    }
#endif
}
