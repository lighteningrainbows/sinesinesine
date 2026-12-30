using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>全仲間の所持品・装備・入手履歴を管理する。シーン常設の1個をシーン移動後も維持する。</summary>
[DefaultExecutionOrder(-500)]
public class EquipmentSystem : MonoBehaviour
{
    public static EquipmentSystem Instance { get; private set; }
    [SerializeField] private EquipmentLootTable lootTable;
    [SerializeField] private List<EquipmentStack> items = new List<EquipmentStack>();
    [SerializeField] private List<EquipmentLoadout> loadouts = new List<EquipmentLoadout>();
    private readonly List<Drop> drops = new List<Drop>();
    // Loot must not change the AI/spawn rolls that use UnityEngine.Random.
    private System.Random lootRandom;
    public EquipmentLootTable LootTable => lootTable;
    public IReadOnlyList<EquipmentStack> Items => items;
    // 所持品や装備が変わるたびに増える番号。能力と画面はこの変更を見て再計算する。
    public int Revision { get; private set; }
    // 入手履歴の通し番号。戦闘開始時の番号より後の入手分だけをリザルトへ表示する。
    public int DropSerial { get; private set; }
    public event Action Changed;
    public sealed class Drop { public int serial; public EquipmentItem item; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;
    private void Awake()
    {
        // 移動先シーンにも管理オブジェクトがあるため、所持品を持つ既存の1個を残す。
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        lootRandom = new System.Random();
        DontDestroyOnLoad(gameObject);
    }
    private void OnDestroy() { if (Instance == this) Instance = null; }
    private void Notify() { Revision++; Changed?.Invoke(); }
    public EquipmentItem Item(string id) => string.IsNullOrEmpty(id) ? null : items.FirstOrDefault(s => s.item.Id == id)?.item;
    /// <summary>確定済み装備のコピーを返す。画面の仮選択が元データを書き換えないようにする。</summary>
    public EquipmentLoadout Loadout(string actorId) => loadouts.FirstOrDefault(l => l.actorId == actorId)?.Copy() ?? new EquipmentLoadout { actorId = actorId };
    public int OwnedCount(string id) => items.FirstOrDefault(s => s.item.Id == id)?.count ?? 0;
    /// <summary>他の仲間が使っていない個数。exceptActorを指定すると、その仲間の装備分は差し引かない。</summary>
    public int AvailableCount(string id, string exceptActor = null) => OwnedCount(id) - loadouts.Where(l => l.actorId != exceptActor)
        .Sum(l => (l.attackItemId == id ? 1 : 0) + (l.defenseItemId == id ? 1 : 0));
    public IEnumerable<Drop> DropsAfter(int serial) => drops.Where(d => d.serial > serial);
    // UIの戦闘表示と敵の発見状態を確認し、画面以外からの装備変更も止める。
    public bool CanChangeLoadout => !(GameUIController.Instance != null && GameUIController.Instance.InBattle) &&
        !UnityEngine.Object.FindObjectsByType<EnemyController>().Any(e => e.HasDetectedPlayer);

    /// <summary>有効な装備を所持品へ1個追加する。同じIDは新しい行を作らず個数を増やす。</summary>
    public void Grant(EquipmentItem item)
    {
        if (lootTable == null || !lootTable.IsValid(item)) throw new ArgumentException("Invalid equipment item.");
        var stack = items.FirstOrDefault(s => s.item.Id == item.Id);
        if (stack == null) items.Add(new EquipmentStack { item = item.Copy(), count = 1 });
        else if (stack.count < int.MaxValue) stack.count++;
        Notify();
    }
    /// <summary>EnemyHealthの撃破処理から1回呼ぶ。最大1個を抽選し、所持品と入手履歴へ追加する。</summary>
    public EquipmentItem RollEnemyDrop()
    {
        if (lootTable == null) return null;
        var item = lootTable.Roll(lootRandom.NextDouble(), lootRandom.NextDouble());
        if (item == null) return null;
        Grant(item);
        drops.Add(new Drop { serial = ++DropSerial, item = item.Copy() });
        return item;
    }
    /// <summary>攻撃・防御の両枠を検証してからまとめて確定する。失敗時は既存装備を変更しない。</summary>
    public bool TryEquip(RobotEquipment actor, string attackId, string defenseId, out string reason)
    {
        reason = null;
        if (actor == null || string.IsNullOrEmpty(actor.ActorId)) { reason = "仲間を選択してください"; return false; }
        if (!CanChangeLoadout) { reason = "戦闘中は装備を変更できません"; return false; }
        if (!CheckSlot(attackId, EquipmentSlot.Attack, actor.ActorId) || !CheckSlot(defenseId, EquipmentSlot.Defense, actor.ActorId))
        { reason = "装備の種類または残りの個数を確認してください"; return false; }
        // 両枠の種類と残数が確認できた後にだけ保存する。片方だけ変更される状態を防ぐ。
        var existing = loadouts.FirstOrDefault(l => l.actorId == actor.ActorId);
        if (existing == null) { existing = new EquipmentLoadout { actorId = actor.ActorId }; loadouts.Add(existing); }
        existing.attackItemId = string.IsNullOrEmpty(attackId) ? null : attackId;
        existing.defenseItemId = string.IsNullOrEmpty(defenseId) ? null : defenseId;
        Notify();
        // 確定直後に大きさと能力を更新し、次のフレームを待たず表示・戦闘へ反映する。
        actor.RefreshSize();
        actor.GetComponent<RobotRuntimeStats>()?.EnsureInitialized();
        return true;
    }
    private bool CheckSlot(string id, EquipmentSlot slot, string actorId) => string.IsNullOrEmpty(id) ||
        Item(id) != null && Item(id).slot == slot && AvailableCount(id, actorId) > 0;

    /// <summary>選択した装備を1個破棄する。他の仲間に割り当てた分は保護する。</summary>
    public bool TryDiscard(RobotEquipment actor, string id, out string reason)
    {
        reason = null;
        if (actor == null || !CanChangeLoadout)
        {
            reason = "戦闘中は装備を破棄できません";
            return false;
        }
        var stack = items.FirstOrDefault(s => s.item.Id == id);
        if (stack == null || AvailableCount(id, actor.ActorId) <= 0)
        {
            reason = "他の仲間が装備している分は破棄できません";
            return false;
        }
        // 空きがあれば先にその1個を破棄する。本人の装備しか残っていなければ外す。
        if (AvailableCount(id) == 0)
        {
            var loadout = loadouts.Find(l => l.actorId == actor.ActorId);
            if (stack.item.slot == EquipmentSlot.Attack) loadout.attackItemId = null;
            else loadout.defenseItemId = null;
        }
        if (--stack.count == 0) items.Remove(stack);
        Notify();
        actor.RefreshSize();
        actor.GetComponent<RobotRuntimeStats>()?.EnsureInitialized();
        return true;
    }
    /// <summary>現在の状態を複製してセーブへ渡す。保存後の装備変更とデータを共有しない。</summary>
    public EquipmentSnapshot Capture() => new EquipmentSnapshot
    {
        items = items.Select(s => new EquipmentStack { item = s.item.Copy(), count = s.count }).ToArray(),
        loadouts = loadouts.Select(l => l.Copy()).ToArray()
    };
    /// <summary>ロード前の整合性確認。ID重複・不正な倍率・枠違い・所持数を超える割り当てを拒否する。</summary>
    public bool Validate(EquipmentSnapshot snapshot)
    {
        // 装備データのない旧セーブは有効とし、復元時に空の所持品として扱う。
        if (snapshot == null) return true;
        if (snapshot.items == null || snapshot.loadouts == null || lootTable == null) return false;
        var stock = new Dictionary<string, EquipmentStack>();
        foreach (var stack in snapshot.items)
            if (stack == null || stack.count <= 0 || !lootTable.IsValid(stack.item) || !stock.TryAdd(stack.item.Id, stack)) return false;
        var actors = new HashSet<string>();
        var used = new Dictionary<string, int>();
        foreach (var loadout in snapshot.loadouts)
        {
            if (loadout == null || string.IsNullOrEmpty(loadout.actorId) || !actors.Add(loadout.actorId)) return false;
            foreach (var pair in new[] { (loadout.attackItemId, EquipmentSlot.Attack), (loadout.defenseItemId, EquipmentSlot.Defense) })
            {
                if (string.IsNullOrEmpty(pair.Item1)) continue;
                if (!stock.TryGetValue(pair.Item1, out var stack) || stack.item.slot != pair.Item2) return false;
                int count = used.TryGetValue(pair.Item1, out var n) ? n + 1 : 1;
                if (count > stack.count) return false;
                used[pair.Item1] = count;
            }
        }
        return true;
    }
    /// <summary>検証に通ったデータだけを復元する。不正データなら現在の所持品をそのまま残す。</summary>
    public bool Restore(EquipmentSnapshot snapshot)
    {
        if (!Validate(snapshot)) return false;
        items = snapshot?.items.Select(s => new EquipmentStack { item = s.item.Copy(), count = s.count }).ToList() ?? new List<EquipmentStack>();
        loadouts = snapshot?.loadouts.Select(l => l.Copy()).ToList() ?? new List<EquipmentLoadout>();
        // 入手履歴は戦闘リザルト用の一時情報。ロード前の戦闘結果を引き継がない。
        drops.Clear(); DropSerial = 0;
        Notify();
        return true;
    }
    public static void NewGame() { if (Instance != null) Instance.Restore(null); }
#if UNITY_EDITOR
    public void Configure(EquipmentLootTable table) { lootTable = table; UnityEditor.EditorUtility.SetDirty(this); }
#endif
}
