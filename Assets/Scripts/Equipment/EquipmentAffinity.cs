/// <summary>攻撃側のメイン＋攻撃サブと、防御側のメイン＋防御サブから相性を求める。</summary>
public static class EquipmentAffinity
{
    // Combine the attack attributes against each defense attribute, then combine
    // those defense results using the workbook's existing two-type rules.
    /// <summary>同属性の重複を除き、防御属性ごとに攻撃側の相性を合成してから、防御側の結果をまとめる。</summary>
    public static TypeRelation Resolve(TypeChart chart, TypeData attackMain, TypeData attackSub, TypeData defenseMain, TypeData defenseSub)
    {
        // プレイヤーなど属性のない相手は等倍。メインと同じサブ属性も相性上は1回だけ評価する。
        if (chart == null || attackMain == null || defenseMain == null) return TypeRelation.Normal;
        if (attackSub == attackMain) attackSub = null;
        if (defenseSub == defenseMain) defenseSub = null;
        // 2対2の合成順序は仕様に明記がないため、この順序を実装上の判断として採用している。
        TypeRelation main = Against(chart, attackMain, attackSub, defenseMain);
        return defenseSub == null ? main : chart.CombineRelations(main, Against(chart, attackMain, attackSub, defenseSub));
    }
    /// <summary>防御属性1つに対し、攻撃メインと攻撃サブの判定をTypeChartの合成規則でまとめる。</summary>
    private static TypeRelation Against(TypeChart chart, TypeData main, TypeData sub, TypeData defense)
    {
        var first = chart.GetRelation(main, defense);
        return sub == null ? first : chart.CombineRelations(first, chart.GetRelation(sub, defense));
    }
}
