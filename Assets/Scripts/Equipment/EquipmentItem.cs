using System;
using UnityEngine;

/// <summary>装備できる枠。攻撃枠用と防御枠用の装備は交換できない。</summary>
public enum EquipmentSlot { Attack, Defense }
/// <summary>装備で補正する能力。属性の相性とは別に、両枠の能力倍率を適用する。</summary>
public enum EquipmentStat { Attack, HP, Experience, Size, MoveSpeed, AttackSpeed }

/// <summary>装備の種類を表すデータ。同じ枠・属性・能力・倍率なら同じ所持品としてまとめる。</summary>
[Serializable]
public class EquipmentItem
{
    public EquipmentSlot slot;
    public string typeId;
    public EquipmentStat stat;
    // 倍率は10分の1単位で保存する。11なら1.1倍。小数計算の丸め誤差を避ける。
    public int multiplierTenths = 11;
    // 表示名ではなく構成要素で識別するため、日本語名を変えても保存データに影響しない。
    public string Id => $"{(int)slot}:{typeId}:{(int)stat}:{multiplierTenths}";
    public EquipmentItem Copy() => new EquipmentItem { slot = slot, typeId = typeId, stat = stat, multiplierTenths = multiplierTenths };
    public static string StatName(EquipmentStat stat)
    {
        switch (stat)
        {
            case EquipmentStat.Attack: return "攻撃力";
            case EquipmentStat.HP: return "HP";
            case EquipmentStat.Experience: return "獲得経験値";
            case EquipmentStat.Size: return "大きさ";
            case EquipmentStat.MoveSpeed: return "移動速度";
            default: return "攻撃速度";
        }
    }
    /// <summary>所持品一覧とリザルトに表示する装備名を組み立てる。</summary>
    public string DisplayName(EquipmentLootTable table) =>
        $"{table.TypeName(typeId)}・{(slot == EquipmentSlot.Attack ? "攻撃" : "防御")}  {StatName(stat)} ×{multiplierTenths / 10f:0.0}";
}

/// <summary>同じ装備の所持数。装備中の個数も含み、使用可能数はEquipmentSystemが別途計算する。</summary>
[Serializable] public class EquipmentStack { public EquipmentItem item; public int count; }
/// <summary>仲間1体の確定済み装備。actorIdで仲間を識別し、各枠には装備IDを保存する。</summary>
[Serializable] public class EquipmentLoadout
{
    public string actorId, attackItemId, defenseItemId;
    public EquipmentLoadout Copy() => new EquipmentLoadout { actorId = actorId, attackItemId = attackItemId, defenseItemId = defenseItemId };
}
/// <summary>所持品と全仲間の装備をまとめたセーブ用データ。</summary>
[Serializable] public class EquipmentSnapshot
{
    public EquipmentStack[] items = Array.Empty<EquipmentStack>();
    public EquipmentLoadout[] loadouts = Array.Empty<EquipmentLoadout>();
}

/// <summary>画面のプレビューと実際の能力計算で共通利用する倍率計算。</summary>
public static class EquipmentMath
{
    // 装備なし、または別の能力を補正する装備なら1.0倍として扱う。
    private static int Tenths(EquipmentItem item, EquipmentStat stat) => item != null && item.stat == stat ? item.multiplierTenths : 10;
    public static float Multiplier(EquipmentItem attack, EquipmentItem defense, EquipmentStat stat) => Tenths(attack, stat) * Tenths(defense, stat) / 100f;
    // 攻撃枠→防御枠の順に掛け、最後にだけ切り捨てる。100×1.2×1.3を正確に156にする。
    // 中間値はlongで計算し、結果がintの上限を超えた場合は上限に収める。
    public static int ScaleInteger(EquipmentItem attack, EquipmentItem defense, EquipmentStat stat, int amount) =>
        (int)Math.Min(int.MaxValue, (long)Mathf.Max(0, amount) * Tenths(attack, stat) * Tenths(defense, stat) / 100);
}
