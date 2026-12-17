using UnityEngine;

public class EnemyHealth : MonoBehaviour, IDamageable
{
    [Header("敵データ")]
    [SerializeField] private EnemyData enemyData;

    public EnemyData EnemyData => enemyData;

    public int CurrentHP { get; private set; }

    public int MaxHP
    {
        get
        {
            if (enemyData == null)
                return 0;

            return enemyData.MaxHP;
        }
    }

    private bool isDefeated;

    private void Awake()
    {
        if (enemyData != null)
        {
            CurrentHP = enemyData.MaxHP;
        }

        isDefeated = false;
    }

    public void TakeDamage(int damage)
    {
        TakeDamage(damage, transform.position + transform.forward);
    }

    public void TakeDamage(int damage, Vector3 attackerPosition, CombatKnockback? knockback = null)
    {
        if (isDefeated)
            return;

        if (damage <= 0)
            return;

        CurrentHP -= damage;

        if (CurrentHP < 0)
        {
            CurrentHP = 0;
        }

        Debug.Log(
            $"Enemy HP : {CurrentHP} / {MaxHP}"
        );

        if (CurrentHP <= 0)
        {
            Die();
        }
        else
        {
            EnemyController controller = GetComponent<EnemyController>();
            if (controller != null) controller.ReceiveHit(attackerPosition, knockback);
            GetComponent<EnemyRobotAnimation>()?.ReplayDamage();
        }
    }

    private void Die()
    {
        if (isDefeated)
            return;

        isDefeated = true;

        Debug.Log(
            $"{gameObject.name} Defeated"
        );

        EnemyController controller =
            GetComponent<EnemyController>();

        if (controller != null)
        {
            controller.Defeat();
        }

        // 撃破済み判定を通過した初回だけ抽選する。同じ敵への追撃で装備を重複入手させない。
        EquipmentSystem.Instance?.RollEnemyDrop();

        // 敵撃破時にEXPを配る
        if (ExperienceManager.Instance != null)
        {
            ExperienceManager.Instance
                .GiveExperienceFromEnemy(
                    enemyData
                );
        }

        GetComponent<EnemyRobotAnimation>()?.PlayDeath();
        gameObject.SetActive(false);
    }
}
