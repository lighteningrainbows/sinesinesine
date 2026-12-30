using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>進行セーブの保存・読み込み。HP・経験値・装備・出撃中の仲間をシーン読み込み後に復元する。</summary>
public static class GameUISave
{
    [Serializable] public class Character
    {
        public string id;
        public int hp, experience;
    }
    [Serializable] public class Data
    {
        // version 2で装備を追加。装備を持たないversion 1のセーブも読み込み可能。
        public int version = 2;
        public string scene;
        public Vector3 position;
        public Quaternion rotation;
        public Character player;
        public Character[] companions;
        public int active;
        public string[] clearedBosses;
        public string objective, objectiveDetail, location;
        public EquipmentSnapshot equipment;
        public bool gameCleared;
    }
    #if UNITY_EDITOR
    public static string TestPath;
    #endif
    public static string Path
    {
        get
        {
            #if UNITY_EDITOR
            if (!string.IsNullOrEmpty(TestPath)) return TestPath;
            #endif
            return System.IO.Path.Combine(Application.persistentDataPath, "progress.json");
        }
    }
    public static Data PendingLoad { get; private set; }
    public static bool HasSave => TryRead(out _);

    /// <summary>プレイ中の境目で、コンティニューと同じスロットへ保存する。</summary>
    public static void Autosave(GameUIController ui)
    {
        if (ui.Player.CurrentHP <= 0) return;
#if UNITY_EDITOR
        if (GameUIController.SuppressModalScreensForValidation && string.IsNullOrEmpty(TestPath)) return;
#endif
        try { Save(ui); }
        catch (Exception error) { Debug.LogWarning("オートセーブに失敗しました。 " + error.Message); }
    }
    /// <summary>読み込み可能なセーブか確認する。不正な位置や装備の個数を検出したらfalseを返す。</summary>
    public static bool TryRead(out Data data)
    {
        data = null;
        try
        {
            if (!File.Exists(Path)) return false;
            data = JsonUtility.FromJson<Data>(File.ReadAllText(Path));
            return data != null && (data.version == 1 || data.version == 2) && data.player != null && data.player.hp > 0 &&
                (data.scene == "Assets/Scenes/Game/ExplorationArea.unity" || data.scene == "Assets/Scenes/System/Boot.unity") &&
                !float.IsNaN(data.position.x) && !float.IsNaN(data.position.z) &&
                !float.IsInfinity(data.position.x) && !float.IsInfinity(data.position.z) &&
                (EquipmentSystem.Instance == null || EquipmentSystem.Instance.Validate(data.equipment));
        }
        catch (Exception) { return false; }
    }
    private static Character Read(GameObject actor, string id) => new Character
    {
        id = id,
        hp = actor.GetComponent<IDamageable>()?.CurrentHP ?? 0,
        experience = actor.GetComponent<ExperienceComponent>()?.Experience ?? 0
    };
    public static void Save(GameUIController ui)
    {
        if (ui.Player.CurrentHP <= 0) throw new InvalidOperationException("プレイヤーが戦闘不能です");
        var manager = CompanionManager.Instance;
        var data = new Data
        {
            scene = SceneManager.GetActiveScene().path,
            position = ui.Player.transform.position,
            rotation = ui.Player.transform.rotation,
            player = Read(ui.Player.gameObject, "player"),
            companions = Enumerable.Range(0, manager.GetCompanionCount()).Select(i =>
                Read(manager.GetCompanion(i).gameObject, manager.GetCompanion(i).RobotData.name)).ToArray(),
            active = manager.GetActiveCompanionIndex(),
            clearedBosses = UnityEngine.Object.FindObjectsByType<BossEncounter>()
                .Where(b => b.IsCleared).Select(b => b.name).ToArray(),
            objective = ui.ObjectiveTitle, objectiveDetail = ui.ObjectiveDetail, location = ui.Location,
            equipment = EquipmentSystem.Instance != null ? EquipmentSystem.Instance.Capture() : new EquipmentSnapshot(),
            gameCleared = ui.GameCleared
        };
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
        // 書き込み途中のファイルを本番として扱わないよう、一時ファイルを完成させてから置き換える。
        string temporary = Path + ".tmp";
        File.WriteAllText(temporary, JsonUtility.ToJson(data, true));
        if (File.Exists(Path)) File.Replace(temporary, Path, Path + ".bak"); else File.Move(temporary, Path);
    }
    /// <summary>読み込んだデータを一時保持してシーンを開く。実際の復元はシーン側のStartから行う。</summary>
    public static bool Continue()
    {
        if (!TryRead(out var data)) return false;
        PendingLoad = data;
        Time.timeScale = 1f;
        SceneManager.LoadScene(data.scene);
        return true;
    }
    public static void NewGame()
    {
        EquipmentSystem.NewGame();
        PendingLoad = null;
        Time.timeScale = 1f;
        SceneManager.LoadScene("Assets/Scenes/Game/ExplorationArea.unity");
    }
    public static void Restore(GameUIController ui)
    {
        Data data = PendingLoad;
        PendingLoad = null;
        if (data == null || SceneManager.GetActiveScene().path != data.scene) return;
        // 最大HPが装備で変わるため、装備を先に戻してから経験値・現在HPを復元する。
        if (EquipmentSystem.Instance != null && !EquipmentSystem.Instance.Restore(data.equipment))
            throw new InvalidDataException("装備のセーブデータが不正です");
        ui.Player.GetComponent<ExperienceComponent>()?.RestoreProgress(data.player.experience);
        ui.Player.Heal(ui.Player.MaxHP);
        ui.Player.TakeDamage(Mathf.Max(0, ui.Player.CurrentHP - data.player.hp));
        var body = ui.Player.GetComponent<Rigidbody>();
        body.position = data.position;
        body.rotation = data.rotation;
        body.linearVelocity = Vector3.zero;
        ui.Player.transform.SetPositionAndRotation(data.position, data.rotation);
        var manager = CompanionManager.Instance;
        for (int i = 0; i < manager.GetCompanionCount(); i++)
        {
            var actor = manager.GetCompanion(i);
            Character saved = data.companions?.FirstOrDefault(c => c.id == actor.RobotData.name);
            if (saved == null) continue;
            actor.GetComponent<ExperienceComponent>()?.RestoreProgress(saved.experience);
            actor.GetComponent<RobotRuntimeStats>()?.RestoreHealth(saved.hp);
            actor.transform.position = data.position + Vector3.back * (2f + i);
        }
        manager.SwitchTo(data.active);
        foreach (var boss in UnityEngine.Object.FindObjectsByType<BossEncounter>())
            if (data.clearedBosses != null && data.clearedBosses.Contains(boss.name)) boss.RestoreCleared();
        ui.SetObjective(data.objective, data.objectiveDetail, data.location);
        Physics.SyncTransforms();
        if (data.gameCleared) ui.OpenGameClear(false);
    }
}
