using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class GameUIEquipmentPanel : MonoBehaviour
{
    [Serializable]
    public class ItemRow
    {
        public GameUIMenuButton button;
        public TMP_Text name, effect;
        public Image icon, equipped;
    }

    [SerializeField] private GameUIController controller;
    [SerializeField] private GameUITheme theme;
    [SerializeField] private GameObject overview, inventory, noEquipment, slots, discardHelp;
    [SerializeField] private Image portrait, attribute, experienceFill;
    [SerializeField] private TMP_Text actorName, level, experience, message, inventoryHeader, inventoryCount;
    [SerializeField] private TMP_Text[] stats, increases;
    [SerializeField] private Image[] increaseIcons, typeIcons;
    [SerializeField] private ItemRow[] slotRows, inventoryRows;
    [SerializeField] private Scrollbar scrollbar;
    private static readonly string[] TypeOrder = { "Flying", "Aquatic", "Crustacean", "Beast", "Insect" };
    private GameObject character;
    private List<EquipmentStack> filtered = new List<EquipmentStack>();
    private int slot, selected, offset, revision = -1;
    private float nextNavigation, discardTime;
    private bool discarded;
    public RobotEquipment Actor { get; private set; }
    public bool InInventory => inventory != null && inventory.activeSelf;
    private EquipmentSystem System => EquipmentSystem.Instance;

    public void Show(GameObject target)
    {
        if (character == target && gameObject.activeSelf) return;
        character = target;
        Actor = target.GetComponent<RobotEquipment>();
        gameObject.SetActive(true);
        overview.SetActive(true);
        inventory.SetActive(false);
        discardHelp.SetActive(false);
        slot = 0;
        message.text = "";
        Refresh();
    }

    private void OnDisable() => character = null;
    private void Update()
    {
        if (character != null && System != null && revision != System.Revision) Refresh();
    }

    public void HoverSlot(int index)
    {
        if (Actor == null || InInventory) return;
        slot = index;
        Refresh();
    }

    public void SelectSlot(int index)
    {
        if (Actor == null || System == null) return;
        slot = index;
        offset = selected = 0;
        ResetDiscard();
        message.text = "";
        overview.SetActive(false);
        inventory.SetActive(true);
        discardHelp.SetActive(true);
        Refresh();
    }

    public void HoverItem(int row)
    {
        if (!InInventory || offset + row >= filtered.Count || selected == offset + row) return;
        selected = offset + row;
        ResetDiscard();
        Refresh();
    }

    public void SelectItem(int row)
    {
        if (!InInventory || offset + row >= filtered.Count || row < 0) return;
        selected = offset + row;
        string id = filtered[selected].item.Id;
        var loadout = Actor.Loadout;
        // 同じ装備をもう一度選んだら解除し、もう片方の装備はそのまま渡す。
        string next = id == Equipped(loadout, slot) ? null : id;
        message.text = System.TryEquip(Actor, slot == 0 ? next : loadout.attackItemId,
            slot == 1 ? next : loadout.defenseItemId, out string reason) ? "" : reason;
        Refresh();
    }

    private static string Equipped(EquipmentLoadout loadout, int index) => index == 0 ? loadout.attackItemId : loadout.defenseItemId;
    private void ResetDiscard() { discardTime = 0; discarded = false; }

    private void Move(int amount)
    {
        if (filtered.Count == 0) return;
        selected = Mathf.Clamp(selected + amount, 0, filtered.Count - 1);
        offset = Mathf.Clamp(offset, Mathf.Max(0, selected - inventoryRows.Length + 1), selected);
        ResetDiscard();
        Refresh();
    }

    public void Scroll(float value)
    {
        if (!InInventory) return;
        offset = Mathf.RoundToInt((1 - value) * Mathf.Max(0, filtered.Count - inventoryRows.Length));
        selected = Mathf.Clamp(selected, offset, offset + inventoryRows.Length - 1);
        ResetDiscard();
        Refresh();
    }

    public void TurnPage(int direction) => Move(direction * inventoryRows.Length);

    public void Back()
    {
        if (!InInventory) { controller.CloseCharacterDetails(); return; }
        inventory.SetActive(false);
        discardHelp.SetActive(false);
        overview.SetActive(true);
        ResetDiscard();
        message.text = "";
        Refresh();
    }

    public void HandleInput()
    {
        if (GameUIMenuButton.Cancelled) { Back(); return; }
        if (GameUIMenuButton.Confirmed)
        {
            if (InInventory) SelectItem(selected - offset);
            else SelectSlot(slot);
            return;
        }

        if (InInventory)
        {
            float wheel = Mouse.current?.scroll.ReadValue().y ?? 0;
            if (Mathf.Abs(wheel) > .01f) Move(wheel > 0 ? -1 : 1);
            bool holding = Keyboard.current?.xKey.isPressed == true || Gamepad.current?.buttonWest.isPressed == true;
            if (!holding) ResetDiscard();
            else if (!discarded && selected < filtered.Count)
            {
                discardTime += Time.unscaledDeltaTime;
                if (discardTime >= .8f)
                {
                    discarded = true;
                    message.text = System.TryDiscard(Actor, filtered[selected].item.Id, out string reason) ? "装備を破棄しました" : reason;
                    Refresh();
                }
            }
        }

        float vertical = GameUIMenuButton.Direction().y;
        if (Mathf.Abs(vertical) < .5f) { nextNavigation = 0; return; }
        if (Time.unscaledTime < nextNavigation) return;
        nextNavigation = Time.unscaledTime + .16f;
        if (InInventory) Move(vertical > 0 ? -1 : 1);
        else HoverSlot(vertical > 0 ? 0 : 1);
    }

    private void IconFor(Image image, string type)
    {
        int index = Array.IndexOf(TypeOrder, type);
        image.sprite = index >= 0 ? typeIcons[index].sprite : null;
        image.enabled = index >= 0;
    }

    private void Refresh()
    {
        if (character == null) return;
        RobotRuntimeStats robot = character.GetComponent<RobotRuntimeStats>();
        robot?.EnsureInitialized();
        var hp = character.GetComponent<IDamageable>();
        var player = character.GetComponent<PlayerHealth>();
        var xp = character.GetComponent<ExperienceComponent>();
        var loadout = Actor != null ? Actor.Loadout : null;
        EquipmentItem attack = loadout != null ? System?.Item(loadout.attackItemId) : null;
        EquipmentItem defense = loadout != null ? System?.Item(loadout.defenseItemId) : null;
        portrait.sprite = theme.Portrait(character);
        actorName.text = GameUIController.NameOf(character);
        IconFor(attribute, Actor != null && Actor.MainType != null ? Actor.MainType.name : null);

        int lv = xp?.Level ?? 1;
        level.text = "Lv." + lv;
        var threshold = xp?.LevelData?.GetLevelInfo(lv + 1);
        int floor = lv > 1 ? xp?.LevelData?.GetLevelInfo(lv)?.requiredExperience ?? 0 : 0;
        int current = Mathf.Max(0, (xp?.Experience ?? 0) - floor);
        int required = threshold != null ? Mathf.Max(1, threshold.requiredExperience - floor) : 1;
        experience.text = threshold != null ? $"{current}/{required}" : "MAX";
        experienceFill.fillAmount = threshold != null ? (float)current / required : 1;

        stats[0].text = $"{hp.CurrentHP} / {hp.MaxHP}";
        stats[1].text = (robot != null ? robot.Attack : player.PlayerData.Attack).ToString();
        stats[2].text = $"{(robot != null ? robot.MoveSpeed : player.PlayerData.MoveSpeed):0.0#} m/s";
        float interval = robot != null ? robot.AttackInterval : player.PlayerData.AttackInterval;
        stats[3].text = $"{interval:0.0#} 秒/回";
        stats[4].text = $"× {EquipmentMath.Multiplier(attack, defense, EquipmentStat.Size):0.0#}";
        stats[5].text = $"× {EquipmentMath.Multiplier(attack, defense, EquipmentStat.Experience):0.0#}";

        noEquipment.SetActive(Actor == null);
        slots.SetActive(Actor != null);
        if (Actor == null || System == null) return;
        if (InInventory) RefreshInventory(loadout);
        else
        {
            RefreshSlot(0, attack, null, attack);
            RefreshSlot(1, defense, attack, defense);
        }
        revision = System.Revision;
    }

    private void RefreshInventory(EquipmentLoadout loadout)
    {
        // OrderByは同一属性内の順序を維持する。所持品の格納順が入手順。
        filtered = System.Items.Where(s => (int)s.item.slot == slot)
            .OrderBy(s => Array.IndexOf(TypeOrder, s.item.typeId)).ToList();
        offset = Mathf.Clamp(offset, 0, Mathf.Max(0, filtered.Count - inventoryRows.Length));
        selected = Mathf.Clamp(selected, offset, Mathf.Max(offset, filtered.Count - 1));
        inventoryHeader.text = SlotName(slot);
        inventoryCount.text = filtered.Count == 0 ? "0 件" : $"{selected + 1} / {filtered.Count}";
        for (int i = 0; i < inventoryRows.Length; i++)
        {
            ItemRow row = inventoryRows[i];
            bool visible = offset + i < filtered.Count;
            row.button.button.gameObject.SetActive(visible);
            if (!visible) continue;
            var stack = filtered[offset + i];
            var item = stack.item;
            row.name.text = ItemName(item);
            row.button.normal = slotRows[slot].button.normal;
            row.button.selected = slotRows[slot].button.selected;
            bool equipped = item.Id == Equipped(loadout, slot);
            bool available = System.AvailableCount(item.Id, Actor.ActorId) > 0;
            row.effect.text = $"{Effect(item)}　{(available ? $"×{stack.count}" : "他の仲間が装備中")}";
            IconFor(row.icon, item.typeId);
            row.equipped.enabled = equipped;
            row.button.Highlight(offset + i == selected);
        }
        scrollbar.size = filtered.Count > 0 ? Mathf.Clamp01((float)inventoryRows.Length / filtered.Count) : 1;
        scrollbar.SetValueWithoutNotify(filtered.Count > inventoryRows.Length ? 1f - (float)offset / (filtered.Count - inventoryRows.Length) : 1);
    }

    private static string SlotName(int index) => index == 0 ? "攻撃サブ属性" : "防御サブ属性";
    private string ItemName(EquipmentItem item) => System.LootTable.TypeName(item.typeId) + (item.slot == EquipmentSlot.Attack ? " 攻撃" : " 防御");
    private static string Effect(EquipmentItem item) => $"{EquipmentItem.StatName(item.stat)} ×{item.multiplierTenths / 10f:0.0}";
    private void RefreshSlot(int index, EquipmentItem item, EquipmentItem first, EquipmentItem second)
    {
        var row = slotRows[index];
        row.button.Highlight(slot == index);
        row.name.text = item == null ? "なし" : ItemName(item);
        row.effect.text = item == null ? "" : Effect(item);
        IconFor(row.icon, item?.typeId);
        IconFor(increaseIcons[index], item?.typeId);
        if (item == null) { increases[index].text = ""; return; }

        RobotRuntimeStats robot = character.GetComponent<RobotRuntimeStats>();
        RobotData data = character.GetComponent<CompanionController>().RobotData;
        float before = EquipmentMath.Multiplier(first, null, item.stat);
        float after = EquipmentMath.Multiplier(first, second, item.stat);
        string bonus;
        switch (item.stat)
        {
            case EquipmentStat.HP:
            case EquipmentStat.Attack:
                int basis = item.stat == EquipmentStat.HP ? robot.BaseMaxHP : robot.BaseAttack;
                bonus = "+" + (EquipmentMath.ScaleInteger(first, second, item.stat, basis) - EquipmentMath.ScaleInteger(first, null, item.stat, basis));
                break;
            case EquipmentStat.MoveSpeed: bonus = $"+{data.MoveSpeed * (after - before):0.0#} m/s"; break;
            case EquipmentStat.AttackSpeed: bonus = $"間隔 −{data.AttackInterval / before - data.AttackInterval / after:0.0#} 秒"; break;
            default: bonus = $"+{after - before:0.0#} 倍"; break;
        }
        increases[index].text = $"{ItemName(item)}　{EquipmentItem.StatName(item.stat)} {bonus}";
    }
}
