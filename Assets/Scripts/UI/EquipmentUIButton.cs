using UnityEngine;
using UnityEngine.UI;

/// <summary>装備画面のボタンと操作を結び付ける。On Clickの接続先をInspectorへ保存するための部品。</summary>
public class EquipmentUIButton : MonoBehaviour
{
    public enum ActionKind { Slot, Item, Page, Commit, Back }
    [SerializeField] private GameUIEquipmentPanel panel;
    [SerializeField] private ActionKind action;
    [SerializeField] private int index;
    /// <summary>保存された操作の種類と番号を、装備画面の対応する処理へ渡す。</summary>
    public void Invoke()
    {
        switch (action)
        {
            case ActionKind.Slot: panel.SelectSlot(index); break;
            case ActionKind.Item: panel.SelectItem(index); break;
            case ActionKind.Page: panel.TurnPage(index); break;
            case ActionKind.Commit: break; // 旧画面との互換用。新画面では選択した時点で確定する。
            case ActionKind.Back: panel.Back(); break;
        }
    }
    public void Hover() { if (action == ActionKind.Item) panel.HoverItem(index); }
#if UNITY_EDITOR
    /// <summary>Editor専用の接続処理。再適用時のイベント重複を避けてクリックとホバーを登録する。</summary>
    public static void Bake(Button button, GameUIEquipmentPanel owner, ActionKind kind, int value = 0)
    {
        var binding = button.GetComponent<EquipmentUIButton>() ?? button.gameObject.AddComponent<EquipmentUIButton>();
        binding.panel = owner; binding.action = kind; binding.index = value;
        while (button.onClick.GetPersistentEventCount() > 0) UnityEditor.Events.UnityEventTools.RemovePersistentListener(button.onClick, 0);
        button.onClick.RemoveAllListeners();
        UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, binding.Invoke);
        var hover = button.GetComponent<GameUIHover>() ?? button.gameObject.AddComponent<GameUIHover>();
        while (hover.onEnter.GetPersistentEventCount() > 0) UnityEditor.Events.UnityEventTools.RemovePersistentListener(hover.onEnter, 0);
        UnityEditor.Events.UnityEventTools.AddPersistentListener(hover.onEnter, binding.Hover);
    }
#endif
}
