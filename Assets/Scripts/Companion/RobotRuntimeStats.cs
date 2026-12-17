using UnityEngine;

public class RobotRuntimeStats : MonoBehaviour, IDamageable
{
    [Header("参照")]
    [SerializeField] private CompanionController companionController;
    [SerializeField] private ExperienceComponent experienceComponent;

    private int currentHP;
    private int cachedLevel = -1;
    private int maxHP;
    private int attack;
    private int baseMaxHP, baseAttack;
    private RobotEquipment equipment;
    private int cachedEquipmentRevision = int.MinValue;
    public int BaseMaxHP => baseMaxHP;
    public int BaseAttack => baseAttack;
    public float MoveSpeed => RobotData != null ? RobotData.MoveSpeed * (equipment != null ? equipment.Multiplier(EquipmentStat.MoveSpeed) : 1f) : 0f;

    public int CurrentHP => currentHP;
    public int MaxHP => maxHP;
    public int Attack => attack;

    // ========================================
    // RobotDataから取得する戦闘ステータス
    // ========================================

    public float AttackRange
    {
        get
        {
            if (RobotData == null)
                return 0.0f;

            return RobotData.AttackRange * (equipment != null ? equipment.Multiplier(EquipmentStat.Size) : 1f);
        }
    }

    public float AttackInterval
    {
        get
        {
            if (RobotData == null)
                return 0.0f;

            return RobotData.AttackInterval / (equipment != null ? equipment.Multiplier(EquipmentStat.AttackSpeed) : 1f);
        }
    }

    public TypeData Type1
    {
        get
        {
            if (RobotData == null)
                return null;

            return RobotData.Type1;
        }
    }

    public TypeData Type2
    {
        get
        {
            if (RobotData == null)
                return null;

            return RobotData.Type2;
        }
    }

    private RobotData RobotData
    {
        get
        {
            if (companionController == null)
                return null;

            return companionController.RobotData;
        }
    }

    private void Awake() => EnsureInitialized();

    // 待機中の仲間でも、画面表示や装備確定から呼んだ時点でレベル・装備の変更を能力へ反映する。
    public void EnsureInitialized()
    {
        if (equipment == null) equipment = GetComponent<RobotEquipment>();
        if (cachedLevel >= 0)
        {
            if (experienceComponent != null && experienceComponent.Level != cachedLevel || cachedEquipmentRevision != (equipment != null ? equipment.Revision : -1)) UpdateStats(false);
            return;
        }
        if (companionController == null)
            companionController =
                GetComponent<CompanionController>();

        if (experienceComponent == null)
            experienceComponent =
                GetComponent<ExperienceComponent>();

        if (RobotData == null)
        {
            Debug.LogError(
                $"{name} : RobotDataが未設定です。"
            );

            enabled = false;
            return;
        }

        UpdateStats(true);

        currentHP = maxHP;
    }

    public void RestoreHealth(int amount)
    {
        EnsureInitialized();
        UpdateStats(false);
        currentHP = Mathf.Clamp(amount, 0, maxHP);
    }

    private void Update()
    {
        if (experienceComponent == null)
            return;

        if (experienceComponent.Level != cachedLevel || cachedEquipmentRevision != (equipment != null ? equipment.Revision : -1))
        {
            UpdateStats(false);
        }
    }

    private void UpdateStats(bool isFirstSetup)
    {
        int oldMaxHP = maxHP;
        int previousLevel = cachedLevel;

        // ----------------------------------------
        // 基本ステータス
        // ----------------------------------------

        maxHP = RobotData.MaxHP;
        attack = RobotData.Attack;

        // ----------------------------------------
        // レベルによるステータス上昇
        // ----------------------------------------

        LevelData levelData =
            experienceComponent != null
                ? experienceComponent.LevelData
                : null;

        int currentLevel =
            experienceComponent != null
                ? experienceComponent.Level
                : 1;

        if (levelData != null &&
            levelData.Levels != null)
        {
            foreach (LevelData.LevelInfo info
                in levelData.Levels)
            {
                if (info == null)
                    continue;

                // Lv1は初期ステータス
                // Lv2以降の強化値を加算
                if (info.level <= 1 ||
                    info.level > currentLevel)
                {
                    continue;
                }

                maxHP += info.hpBonus;
                attack += info.attackBonus;
            }
        }

        // レベル分を反映した基礎値を残す。装備画面の仮選択はこの値から計算し、補正の二重掛けを防ぐ。
        baseMaxHP = maxHP; baseAttack = attack;
        if (equipment != null)
        {
            maxHP = equipment.ScaleInteger(EquipmentStat.HP, maxHP);
            attack = equipment.ScaleInteger(EquipmentStat.Attack, attack);
        }
        cachedEquipmentRevision = equipment != null ? equipment.Revision : -1;
        cachedLevel = currentLevel;

        // ----------------------------------------
        // レベルアップ時のHP処理
        // ----------------------------------------

        if (!isFirstSetup)
        {
            int hpIncrease =
                maxHP - oldMaxHP;

            // 装備で最大HPが増えただけでは回復しない。既存のレベルアップ時の回復だけを許可する。
            if (hpIncrease > 0 && currentLevel > previousLevel)
            {
                currentHP += hpIncrease;
            }

            currentHP =
                Mathf.Clamp(
                    currentHP,
                    0,
                    maxHP
                );
        }

        Debug.Log(
            $"{name} ステータス更新 | " +
            $"Lv.{cachedLevel} | " +
            $"HP:{currentHP}/{maxHP} | " +
            $"攻撃力:{attack}"
        );
    }

    // ========================================
    // ダメージ
    // ========================================

    public void TakeDamage(int damage)
    {
        if (damage <= 0)
            return;

        if (currentHP <= 0)
            return;

        currentHP =
            Mathf.Max(
                0,
                currentHP - damage
            );

        Debug.Log(
            $"{name} HP : " +
            $"{currentHP} / {maxHP}"
        );

        // HP0になった場合
        if (currentHP <= 0)
        {
            Debug.Log(
                $"{name} : 戦闘不能"
            );
        }
    }

    // ========================================
    // 回復
    // ========================================

    public void Heal(int amount)
    {
        if (amount <= 0)
            return;

        if (currentHP <= 0)
            return;

        currentHP =
            Mathf.Min(
                maxHP,
                currentHP + amount
            );
    }
}