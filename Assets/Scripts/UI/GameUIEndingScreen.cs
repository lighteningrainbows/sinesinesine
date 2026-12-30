using UnityEngine;

public class GameUIEndingScreen : MonoBehaviour
{
    [SerializeField] private GameUIController owner;
    [SerializeField] private GameUIMenuButton[] buttons;
    [SerializeField] private bool clear;
    private int selected;
    private float nextInput;

    private void OnEnable()
    {
        if (buttons == null || buttons.Length == 0) return;
        if (!clear) buttons[0].button.interactable = GameUISave.HasSave;
        Select(!buttons[0].button.interactable ? 1 : 0);
        nextInput = Time.unscaledTime + .15f;
    }

    public void Select(int index)
    {
        if (!buttons[index].button.interactable) return;
        selected = index;
        for (int i = 0; i < buttons.Length; i++) buttons[i].Highlight(i == selected);
    }

    public void Activate(int index)
    {
        if (!buttons[index].button.interactable) return;
        if (!clear && index == 0) owner.Retry();
        else owner.ReturnToTitle();
    }

    public void HandleInput()
    {
        if (GameUIMenuButton.Cancelled) { owner.ReturnToTitle(); return; }
        if (Time.unscaledTime < nextInput) return;
        if (GameUIMenuButton.Confirmed) { Activate(selected); return; }
        float direction = GameUIMenuButton.Direction().y;
        if (Mathf.Abs(direction) <= .5f) return;
        Select(GameUIMenuButton.Next(buttons, selected, direction > 0 ? -1 : 1));
        nextInput = Time.unscaledTime + .18f;
    }

#if UNITY_EDITOR
    public void Configure(GameUIController controller, GameUIMenuButton[] view, bool isClear)
    {
        owner = controller; buttons = view; clear = isClear;
    }
#endif
}
