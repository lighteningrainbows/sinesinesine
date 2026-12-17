using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>仲間の装備画面。シーンに配置済みの部品を使い、仮選択・能力プレビュー・確定を行う。</summary>
public class GameUIEquipmentPanel : MonoBehaviour
{
    [SerializeField] private GameUIController controller;
    [SerializeField] private TMP_Text header, description, pageLabel, message;
    [SerializeField] private Button[] slotButtons, itemButtons;
    [SerializeField] private TMP_Text[] slotLabels, itemLabels;
    [SerializeField] private Button previousPage, nextPage, commit, back;
    private RobotEquipment actor;
    private EquipmentSlot slot;
    // 仮選択中のID。確定ボタンを押すまではEquipmentSystemの装備を書き換えない。
    private string pendingAttack, pendingDefense;
    private int page, selected, revision = -1;
    private float nextNavigation;
    public RobotEquipment Actor => actor;
    public int SelectedRow => selected;
    public EquipmentSlot SelectedSlot => slot;
    public string PendingAttack => pendingAttack;
    public string PendingDefense => pendingDefense;
    private EquipmentSystem System => EquipmentSystem.Instance;
    // 先頭行は常に「装備を外す」。残り9行を所持品一覧として使い回す。
    private int PageSize => itemButtons.Length - 1; // Row zero always removes the selected slot.
    private List<EquipmentStack> Filtered() => System.Items.Where(s => s.item.slot == slot)
        .OrderBy(s => s.item.typeId).ThenBy(s => s.item.stat).ThenBy(s => s.item.multiplierTenths).ToList();

    /// <summary>仲間を選んだ時点の確定装備を仮選択へコピーして表示する。同じ画面の更新では選択を戻さない。</summary>
    public void Show(RobotEquipment robot)
    {
        if (gameObject.activeSelf && actor == robot) return;
        actor = robot;
        var loadout = actor.Loadout;
        pendingAttack = loadout.attackItemId; pendingDefense = loadout.defenseItemId;
        slot = EquipmentSlot.Attack; page = selected = 0; nextNavigation = 0;
        message.text = "装備を選んでから「装備を確定」を押してください";
        gameObject.SetActive(true);
        Refresh();
    }
    private void OnDisable() { actor = null; }
    private void Update() { if (actor != null && System != null && revision != System.Revision) Refresh(); }
    public void SelectSlot(int index)
    {
        slot = index == 0 ? EquipmentSlot.Attack : EquipmentSlot.Defense;
        page = selected = 0;
        Refresh();
    }
    public void HoverItem(int row) { selected = Mathf.Clamp(row, 0, itemButtons.Length - 1); Refresh(); }
    /// <summary>一覧の行を仮選択する。0行目は解除、その他はページ番号から所持品の位置を求める。</summary>
    public void SelectItem(int row)
    {
        if (actor == null || System == null) return;
        if (!System.CanChangeLoadout) { message.text = "戦闘中は装備を変更できません"; return; }
        string id = null;
        var filtered = Filtered();
        // 解除行の分だけ1を引く。所持数は他の仲間の使用分を除いて確認する。
        int index = page * PageSize + row - 1;
        if (row > 0)
        {
            if (index < 0 || index >= filtered.Count) return;
            id = filtered[index].item.Id;
            if (System.AvailableCount(id, actor.ActorId) <= 0) { message.text = "この装備は他の仲間が使用中です"; return; }
        }
        selected = row;
        if (slot == EquipmentSlot.Attack) pendingAttack = id; else pendingDefense = id;
        message.text = "仮選択中です。「装備を確定」で反映します";
        Refresh();
    }
    public void TurnPage(int delta)
    {
        int last = Mathf.Max(0, (Filtered().Count - 1) / PageSize);
        page = Mathf.Clamp(page + delta, 0, last);
        selected = 0;
        Refresh();
    }
    /// <summary>仮選択した両枠を管理側で再検証して確定する。戦闘中や残数不足なら理由を表示する。</summary>
    public bool Commit()
    {
        if (System == null || actor == null) return false;
        bool saved = System.TryEquip(actor, pendingAttack, pendingDefense, out string reason);
        message.text = saved ? "装備を確定しました" : reason;
        Refresh();
        return saved;
    }
    // 確定処理を呼ばず閉じるため、未確定の変更は次に開くときに破棄される。
    public void Back() => controller.CloseCharacterDetails();
    /// <summary>メニューから渡されるキーボード・ゲームパッド入力。Enter/Aは仮選択、F/Yは確定。</summary>
    public void HandleInput()
    {
        var k = Keyboard.current; var g = Gamepad.current;
        if (g != null && g.buttonEast.wasPressedThisFrame) { Back(); return; }
        if (k != null && k.fKey.wasPressedThisFrame || g != null && g.buttonNorth.wasPressedThisFrame) { Commit(); return; }
        if (k != null && k.enterKey.wasPressedThisFrame || g != null && g.buttonSouth.wasPressedThisFrame) SelectItem(selected);
        if (k != null && k.pageUpKey.wasPressedThisFrame || g != null && g.leftShoulder.wasPressedThisFrame) TurnPage(-1);
        if (k != null && k.pageDownKey.wasPressedThisFrame || g != null && g.rightShoulder.wasPressedThisFrame) TurnPage(1);
        Vector2 direction = g != null ? g.dpad.ReadValue() + g.leftStick.ReadValue() : Vector2.zero;
        if (k != null)
        {
            if (k.upArrowKey.isPressed || k.wKey.isPressed) direction.y++;
            if (k.downArrowKey.isPressed || k.sKey.isPressed) direction.y--;
            if (k.rightArrowKey.isPressed || k.dKey.isPressed) direction.x++;
            if (k.leftArrowKey.isPressed || k.aKey.isPressed) direction.x--;
        }
        if (direction.sqrMagnitude < .25f) { nextNavigation = 0; return; }
        // メニューでゲーム時間が止まっていても操作できるよう、停止の影響を受けない時間を使う。
        if (Time.unscaledTime < nextNavigation) return;
        nextNavigation = Time.unscaledTime + .18f;
        if (Mathf.Abs(direction.x) > .5f) SelectSlot(direction.x > 0 ? 1 : 0);
        else if (Mathf.Abs(direction.y) > .5f)
        {
            int count = Mathf.Min(PageSize, Mathf.Max(0, Filtered().Count - page * PageSize)) + 1;
            int step = direction.y > 0 ? -1 : 1;
            selected = (selected + step + count) % count;
            Refresh();
        }
    }
    private string ItemName(string id) => System.Item(id)?.DisplayName(System.LootTable) ?? "なし";
    private string Types(TypeData main, EquipmentItem sub)
    {
        string name = main != null ? main.TypeName : "なし";
        return sub == null || main != null && main.name == sub.typeId ? name : name + "＋" + System.LootTable.TypeName(sub.typeId);
    }
    /// <summary>確定前の能力と属性を表示し、既存の一覧行へ所持品・残数・選択状態を反映する。</summary>
    private void Refresh()
    {
        if (actor == null || System == null) return;
        var attack = System.Item(pendingAttack); var defense = System.Item(pendingDefense);
        var stats = actor.GetComponent<RobotRuntimeStats>(); stats.EnsureInitialized();
        var data = actor.GetComponent<CompanionController>().RobotData;
        // 現在の補正済み能力へ再度掛けず、レベル反映後・装備反映前の基礎値から計算する。
        int hp = EquipmentMath.ScaleInteger(attack, defense, EquipmentStat.HP, stats.BaseMaxHP);
        int damage = EquipmentMath.ScaleInteger(attack, defense, EquipmentStat.Attack, stats.BaseAttack);
        float speed = data.MoveSpeed * EquipmentMath.Multiplier(attack, defense, EquipmentStat.MoveSpeed);
        float interval = data.AttackInterval / EquipmentMath.Multiplier(attack, defense, EquipmentStat.AttackSpeed);
        float range = data.AttackRange * EquipmentMath.Multiplier(attack, defense, EquipmentStat.Size);
        string actorName = data.name == "Tiger" ? "とら" : data.name == "Bird" ? "こうもり" : data.name == "Crab" ? "かに" : data.RobotName;
        header.text = $"{actorName}   HP {Mathf.Min(stats.CurrentHP, hp)} / {hp}    攻撃力 {damage}\n移動 {speed:0.##}m/s   攻撃間隔 {interval:0.##}秒   攻撃範囲 {range:0.##}m\n攻撃属性 {Types(actor.MainType, attack)}    防御属性 {Types(actor.MainType, defense)}";
        slotLabels[0].text = "攻撃サブ属性\n" + ItemName(pendingAttack);
        slotLabels[1].text = "防御サブ属性\n" + ItemName(pendingDefense);
        for (int i = 0; i < 2; i++) slotButtons[i].image.color = i == (int)slot ? new Color32(0, 75, 102, 255) : GameUIElements.Dark;
        var filtered = Filtered();
        int last = Mathf.Max(0, (filtered.Count - 1) / PageSize);
        page = Mathf.Min(page, last);
        // 一覧は事前配置したボタンの文字と表示状態だけを切り替える。実行時にUIを生成しない。
        for (int row = 0; row < itemButtons.Length; row++)
        {
            int index = page * PageSize + row - 1;
            bool visible = row == 0 || index < filtered.Count;
            itemButtons[row].gameObject.SetActive(visible);
            if (!visible) continue;
            string id = row == 0 ? null : filtered[index].item.Id;
            string pending = slot == EquipmentSlot.Attack ? pendingAttack : pendingDefense;
            string mark = id == pending ? "● " : "   ";
            itemLabels[row].text = mark + (row == 0 ? "装備を外す" : filtered[index].item.DisplayName(System.LootTable) + $"    残り {System.AvailableCount(id, actor.ActorId)} / 所持 {filtered[index].count}");
            itemButtons[row].image.color = row == selected ? new Color32(0, 75, 102, 255) : GameUIElements.Dark;
            itemButtons[row].interactable = row == 0 || System.AvailableCount(id, actor.ActorId) > 0;
        }
        pageLabel.text = $"{page + 1} / {last + 1}";
        previousPage.interactable = page > 0; nextPage.interactable = page < last;
        commit.interactable = System.CanChangeLoadout;
        if (!System.CanChangeLoadout) message.text = "戦闘中は所持品の確認のみできます";
        description.text = "←→ 装備枠   ↑↓ 所持品   Enter / A 仮選択   F / Y 確定   Esc / B 戻る";
        revision = System.Revision;
    }
#if UNITY_EDITOR
    // Editorで作成した部品をInspector参照へ保存するための接続処理。
    public void Configure(GameUIController owner, TMP_Text heading, TMP_Text help, TMP_Text pages, TMP_Text notice,
        Button[] slots, TMP_Text[] slotTexts, Button[] rows, TMP_Text[] rowTexts, Button previous, Button next, Button apply, Button cancel)
    {
        controller = owner; header = heading; description = help; pageLabel = pages; message = notice;
        slotButtons = slots; slotLabels = slotTexts; itemButtons = rows; itemLabels = rowTexts;
        previousPage = previous; nextPage = next; commit = apply; back = cancel;
        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif
}
