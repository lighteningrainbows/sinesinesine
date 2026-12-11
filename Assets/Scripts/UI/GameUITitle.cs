using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static GameUIElements;

public class GameUITitle : MonoBehaviour
{
    [SerializeField] private GameUITheme theme;
    [SerializeField] private Button[] buttons;
    [SerializeField] private Image[] labelCovers;
    private int selected;
    private float nextInput;
    private void Start()
    {
        Time.timeScale = 1f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        GameManager.Instance?.ChangeState(GameState.Title);
        buttons[1].interactable = GameUISave.HasSave;
        Highlight();
    }
#if UNITY_EDITOR
    public void BakeLayout()
    {
        if (Application.isPlaying) throw new System.InvalidOperationException("Bake title UI outside Play Mode.");
        while (transform.childCount > 0) DestroyImmediate(transform.GetChild(0).gameObject);
        Image(transform, "Background", null, 0, 0, 1920, 1080, Dark);
        Text(transform, "Title", "タイトル", theme, 730, 220, 700, 115, 64);
        Text(transform, "Subtitle", "α版", theme, 730, 335, 700, 55, 25).color = Cyan;
        string[] labels = { "はじめから", "つづきから", "ゲーム終了" };
        buttons = new Button[3];
        labelCovers = new Image[3];
        for (int i = 0; i < 3; i++)
        {
            int index = i;
            var b = Button(transform, "TitleAction" + i, theme.Get("Status1"), 650, 475 + i * 125, 620, 105, () => Activate(index));
            var cover = Image(b.transform, "TextCover", null, 125, 19, 355, 66, Dark);
            labelCovers[i] = cover;
            Text(b.transform, "Label", labels[i], theme, 170, 24, 390, 60, 34);
            b.gameObject.AddComponent<GameUIHover>().entered = () => { selected = index; Highlight(); };
            buttons[i] = b;
            GameUIButtonAction.Bake(b, null, this, GameUIButtonAction.ActionKind.TitleAction, i);
        }
        buttons[1].interactable = true;
        Text(transform, "TitleHelp", "↑↓ 選択   Enter / A 決定", theme, 730, 925, 700, 50, 25);
        Highlight();
    }
#endif
    private void Update()
    {
        if (buttons == null) return;
        var k = Keyboard.current; var g = Gamepad.current;
        if (k != null && k.enterKey.wasPressedThisFrame || g != null && g.buttonSouth.wasPressedThisFrame) Activate(selected);
        float input = g != null ? g.dpad.ReadValue().y + g.leftStick.ReadValue().y : 0;
        if (k != null) input += (k.upArrowKey.isPressed ? 1 : 0) - (k.downArrowKey.isPressed ? 1 : 0);
        if (Mathf.Abs(input) < .5f) { nextInput = 0; return; }
        if (Time.unscaledTime < nextInput) return;
        nextInput = Time.unscaledTime + .2f;
        do { selected = (selected + (input > 0 ? 2 : 1)) % 3; } while (!buttons[selected].interactable);
        Highlight();
    }
    private void Highlight()
    {
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i].image.sprite = theme.Get(i == selected ? "Status2" : "Status1");
            labelCovers[i].color = i == selected ? new Color32(0, 73, 95, 255) : Dark;
        }
    }
    public void Select(int index) { selected = index; Highlight(); }
    public void Activate(int index)
    {
        if (!buttons[index].interactable) return;
        if (index == 0) GameUISave.NewGame();
        else if (index == 1) GameUISave.Continue();
        else Application.Quit();
    }
}
