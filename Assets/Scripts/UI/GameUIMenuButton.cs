using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[System.Serializable]
public class GameUIMenuButton
{
    public Button button;
    public Sprite normal, selected;

    public void Highlight(bool active)
    {
        button.image.sprite = active ? selected : normal;
        button.image.color = button.interactable ? Color.white : new Color(.48f, .48f, .48f);
    }

    public static bool Confirmed => Keyboard.current?.enterKey.wasPressedThisFrame == true ||
        Gamepad.current?.buttonSouth.wasPressedThisFrame == true;
    public static bool Cancelled => Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
        Gamepad.current?.buttonEast.wasPressedThisFrame == true;

    public static Vector2 Direction()
    {
        var pad = Gamepad.current;
        var key = Keyboard.current;
        Vector2 direction = pad != null ? pad.dpad.ReadValue() + pad.leftStick.ReadValue() : Vector2.zero;
        if (key == null) return direction;
        if (key.upArrowKey.isPressed || key.wKey.isPressed) direction.y++;
        if (key.downArrowKey.isPressed || key.sKey.isPressed) direction.y--;
        if (key.leftArrowKey.isPressed || key.aKey.isPressed) direction.x--;
        if (key.rightArrowKey.isPressed || key.dKey.isPressed) direction.x++;
        return direction;
    }

    public static int Next(GameUIMenuButton[] buttons, int index, int step)
    {
        for (int i = 0; i < buttons.Length; i++)
        {
            index = (index + step + buttons.Length) % buttons.Length;
            if (buttons[index].button.interactable) return index;
        }
        return index;
    }
}
