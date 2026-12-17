using UnityEngine;
using UnityEngine.UI;

// Persistent button/hover bindings remain visible and editable in the Inspector.
public class GameUIButtonAction : MonoBehaviour
{
    public enum ActionKind { Tab, Character, Option, VolumeDown, VolumeUp, Retry, Title, TitleAction }
    [SerializeField] private GameUIController controller;
    [SerializeField] private GameUITitle title;
    [SerializeField] private ActionKind action;
    [SerializeField] private int index;
    public void Invoke()
    {
        if (action == ActionKind.TitleAction) { title.Activate(index); return; }
        switch (action)
        {
            case ActionKind.Tab: controller.SelectTabAction(index, true); break;
            case ActionKind.Character: controller.SelectCharacterAction(index, true); break;
            case ActionKind.Option: controller.SelectOptionAction(index, true); break;
            case ActionKind.VolumeDown: controller.StepVolume(index, -1); break;
            case ActionKind.VolumeUp: controller.StepVolume(index, 1); break;
            case ActionKind.Retry: controller.Retry(); break;
            case ActionKind.Title: controller.ReturnToTitle(); break;
        }
    }
    public void Hover()
    {
        switch (action)
        {
            case ActionKind.Tab: controller.SelectTabAction(index, false); break;
            case ActionKind.Character: controller.SelectCharacterAction(index, false); break;
            case ActionKind.Option: controller.SelectOptionAction(index, false); break;
            case ActionKind.VolumeDown:
            case ActionKind.VolumeUp: controller.SelectOptionAction(index, false); break;
            case ActionKind.TitleAction: title.Select(index); break;
        }
    }
#if UNITY_EDITOR
    public static void Bake(Button button, GameUIController owner, GameUITitle titleOwner, ActionKind kind, int value = 0)
    {
        var binding = button.GetComponent<GameUIButtonAction>() ?? button.gameObject.AddComponent<GameUIButtonAction>();
        binding.controller = owner; binding.title = titleOwner; binding.action = kind; binding.index = value;
        button.onClick.RemoveAllListeners();
        UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, binding.Invoke);
        var hover = button.GetComponent<GameUIHover>() ?? button.gameObject.AddComponent<GameUIHover>();
        hover.entered = null;
        UnityEditor.Events.UnityEventTools.AddPersistentListener(hover.onEnter, binding.Hover);
    }
#endif
}
