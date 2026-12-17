using UnityEngine;

/// <summary>各仲間に付ける装備の窓口。EquipmentSystemの保存情報を能力計算と戦闘から参照する。</summary>
[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent, RequireComponent(typeof(CompanionController))]
public class RobotEquipment : MonoBehaviour
{
    private CompanionController companion;
    private Vector3 baseScale;
    private int sizeRevision = -1;
    // シーン上のオブジェクト名ではなくRobotData名で識別し、再生成後も同じ仲間へ復元する。
    public string ActorId => Controller.RobotData != null ? Controller.RobotData.name : "";
    private CompanionController Controller => companion != null ? companion : companion = GetComponent<CompanionController>();
    public TypeData MainType => Controller.RobotData?.Type1;
    public EquipmentLoadout Loadout => EquipmentSystem.Instance != null ? EquipmentSystem.Instance.Loadout(ActorId) : new EquipmentLoadout { actorId = ActorId };
    public EquipmentItem AttackItem => EquipmentSystem.Instance?.Item(Loadout.attackItemId);
    public EquipmentItem DefenseItem => EquipmentSystem.Instance?.Item(Loadout.defenseItemId);
    // 攻撃側は攻撃枠、防御側は防御枠だけを読む。片方の属性をもう片方へ混ぜない。
    public TypeData AttackSubType => EquipmentSystem.Instance?.LootTable?.Type(AttackItem?.typeId);
    public TypeData DefenseSubType => EquipmentSystem.Instance?.LootTable?.Type(DefenseItem?.typeId);
    public int Revision => EquipmentSystem.Instance != null ? EquipmentSystem.Instance.Revision : -1;
    private void Awake() { companion = GetComponent<CompanionController>(); if (baseScale == Vector3.zero) baseScale = transform.localScale; }
    private void OnEnable() { sizeRevision = -1; RefreshSize(); }
    private void Update() { if (sizeRevision != Revision) RefreshSize(); }
    /// <summary>元の大きさから補正をかけ直す。出撃し直しても倍率が重複して掛からないようにする。</summary>
    public void RefreshSize()
    {
        // 非アクティブの仲間へAwake前に装備する場合もあるため、元サイズは最初の1回だけ保存する。
        if (baseScale == Vector3.zero) baseScale = transform.localScale;
        transform.localScale = baseScale * Multiplier(EquipmentStat.Size);
        sizeRevision = Revision;
    }
    /// <summary>指定能力に対する攻撃枠と防御枠の合成倍率。補正対象外なら1倍。</summary>
    public float Multiplier(EquipmentStat stat) => EquipmentMath.Multiplier(AttackItem, DefenseItem, stat);
    // Integer arithmetic avoids e.g. 100*1.2*1.3 accidentally flooring to 155.
    /// <summary>HP・攻撃力・獲得経験値のような整数値へ、両枠の補正を適用する。</summary>
    public int ScaleInteger(EquipmentStat stat, int amount)
    {
        return EquipmentMath.ScaleInteger(AttackItem, DefenseItem, stat, amount);
    }
}
