using System;
using System.Linq;
using UnityEngine;

/// <summary>装備のドロップ設定。EquipmentDropTable.assetのInspectorから確率と倍率範囲を編集する。</summary>
[CreateAssetMenu(menuName = "Game/Equipment/Drop Table")]
public class EquipmentLootTable : ScriptableObject
{
    /// <summary>枠・属性・能力の組み合わせ1件の設定。probabilityは全撃破に対する絶対確率。</summary>
    [Serializable] public class Rule
    {
        public EquipmentSlot slot;
        public TypeData type;
        public EquipmentStat stat;
        [Range(0f, 1f)] public float probability;
        // 11～13なら1.1・1.2・1.3倍を候補にする。両端を含む。
        public int minTenths = 11, maxTenths = 13;
    }
    [SerializeField] private TypeData[] types;
    [SerializeField] private Rule[] rules;
    public Rule[] Rules => rules;
    public float DropProbability => rules == null ? 0 : rules.Sum(r => r.probability);
    public TypeData Type(string id) => types?.FirstOrDefault(t => t != null && t.name == id);
    public string TypeName(string id) => Type(id) != null ? Type(id).TypeName : id;
    /// <summary>取得・装備・ロードするデータが、現在のドロップ設定で許される範囲かを調べる。</summary>
    public bool IsValid(EquipmentItem item) => item != null && rules != null && rules.Any(r =>
        r.type != null && r.type.name == item.typeId && r.slot == item.slot && r.stat == item.stat &&
        item.multiplierTenths >= r.minTenths && item.multiplierTenths <= r.maxTenths);

    // The 60 absolute cell probabilities sum to 0.30; the remaining 0.70 is no drop.
    /// <summary>種類用と倍率用の0以上1未満の乱数から抽選する。装備なしならnullを返す。</summary>
    public EquipmentItem Roll(double itemRoll, double strengthRoll)
    {
        if (rules == null || itemRoll < 0 || itemRoll >= 1 || double.IsNaN(itemRoll)) return null;
        // 各行の絶対確率を積み上げる。合計0.30を超えた残り0.70は「何も落ちない」。
        double cumulative = 0;
        foreach (var rule in rules)
        {
            cumulative += rule.probability;
            if (itemRoll >= cumulative) continue;
            if (rule.type == null || rule.minTenths < 10 || rule.maxTenths < rule.minTenths) return null;
            // 当選した行の倍率候補数で区間を等分し、0.1刻みの各倍率を等確率で選ぶ。
            int variants = rule.maxTenths - rule.minTenths + 1;
            int strength = rule.minTenths + Mathf.Clamp((int)(Math.Max(0, Math.Min(.999999999, strengthRoll)) * variants), 0, variants - 1);
            return new EquipmentItem { slot = rule.slot, typeId = rule.type.name, stat = rule.stat, multiplierTenths = strength };
        }
        return null;
    }
#if UNITY_EDITOR
    // Editorの初期設定専用。実行中に抽選表を作り直す処理ではない。
    public void Configure(TypeData[] elements, Rule[] entries) { types = elements; rules = entries; UnityEditor.EditorUtility.SetDirty(this); }
#endif
}
