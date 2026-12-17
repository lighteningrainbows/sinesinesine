using UnityEngine;

public class ExperienceComponent : MonoBehaviour
{
    [Header("初期レベル")]
    [SerializeField] private int level = 1;

    [Header("現在の経験値")]
    [SerializeField] private int experience = 0;

    [Header("レベルデータ")]
    [SerializeField] private LevelData levelData;

    public int Level => level;

    public int Experience => experience;

    public LevelData LevelData => levelData;

    public void RestoreProgress(int amount)
    {
        experience = Mathf.Max(0, amount);
        level = 1;
        CheckLevelUp();
    }

    public void AddExperience(int amount)
    {
        if (amount <= 0)
            return;

        // 倒された敵ではなく、経験値を受け取る本人の装備を参照する。両枠の倍率を掛けた後に切り捨てる。
        var equipment = GetComponent<RobotEquipment>();
        if (equipment != null) amount = equipment.ScaleInteger(EquipmentStat.Experience, amount);
        experience = (int)System.Math.Min(int.MaxValue, (long)experience + amount);

        Debug.Log(
            $"{gameObject.name} : " +
            $"+{amount} EXP / " +
            $"Total EXP = {experience}"
        );

        CheckLevelUp();
    }

    private void CheckLevelUp()
    {
        if (levelData == null)
        {
            Debug.LogWarning(
                $"{gameObject.name} : " +
                "LevelDataが設定されていません。"
            );

            return;
        }

        while (true)
        {
            LevelData.LevelInfo nextLevel =
                levelData.GetLevelInfo(level + 1);

            if (nextLevel == null)
                break;

            if (experience < nextLevel.requiredExperience)
                break;

            LevelUp();
        }
    }

    private void LevelUp()
    {
        level++;

        Debug.Log(
            $"{gameObject.name} : " +
            $"LEVEL UP! → Lv.{level}"
        );
    }
}