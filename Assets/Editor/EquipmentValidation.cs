using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Editor専用の動作検証。装備の抽選・補正・戦闘・画面操作・保存を実際のPlay Modeで確認する。</summary>
[InitializeOnLoad]
public static class EquipmentValidation
{
    private const string Pending = "EquipmentValidation.Pending";
    private static readonly List<string> results = new List<string>();
    private static readonly List<InputDevice> paused = new List<InputDevice>();
    private static IEnumerator checks;
    private static float next;
    private static double deadline;
    private static InputSettings originalSettings, testSettings;
    private static Keyboard keyboard;
    private static Gamepad pad;
    private static Mouse mouse;
    private static bool background;
    static EquipmentValidation() { EditorApplication.playModeStateChanged += OnPlay; }

    /// <summary>検証の入口。先にシーン保存状態を確認し、Play Modeへ移って一連の操作を実行する。</summary>
    [MenuItem("Tools/Equipment/Validate Equipment System")]
    public static void RunBatch()
    {
        try
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            results.Clear();
            foreach (string path in GameUISetup.PlayerScenes.Concat(new[] { GameUISetup.TitleScene }))
            {
                var scene = EditorSceneManager.OpenScene(path);
                Check(scene.GetRootGameObjects().Count(r => r.GetComponent<EquipmentSystem>() != null) == 1, "One authored equipment service in " + path);
                var ui = Object.FindAnyObjectByType<GameUIController>();
                if (ui == null) continue;
                Check(ui.EquipmentPanel != null && !ui.EquipmentPanel.gameObject.activeSelf, "Equipment UI is pre-authored and initially hidden in " + path);
                Check(ui.EquipmentPanel.GetComponentsInChildren<Button>(true).Length == 7 &&
                    ui.EquipmentPanel.GetComponentsInChildren<Button>(true).All(b => b.onClick.GetPersistentEventCount() == 1), "All seven equipment buttons have Inspector-persistent actions");
                var rect = ui.EquipmentPanel.GetComponent<RectTransform>();
                Vector2 position = rect.anchoredPosition;
                rect.anchoredPosition += new Vector2(11, 7);
                EquipmentSetup.ApplyToScene(scene);
                Check(rect.anchoredPosition == position + new Vector2(11, 7), "Applying equipment preserves Inspector layout edits");
                // Test-only scene changes are discarded before Play Mode.
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            SessionState.SetBool(Pending, true);
            EditorApplication.isPlaying = true;
        }
        catch (Exception error) { Finish(error); }
    }
    private static void OnPlay(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
        GameUIController.SuppressModalScreensForValidation = true;
        Time.timeScale = 1;
        StartInputs();
        checks = Run(); next = 0; deadline = EditorApplication.timeSinceStartup + 180;
        Application.logMessageReceived += OnLog;
        EditorApplication.update += Tick;
    }
    // フレームをまたいで確認を進め、物理や入力が反映される時間を確保する。時間切れも失敗とする。
    private static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Equipment validation timed out.");
            if (!EditorApplication.isPlaying || Time.unscaledTime < next) return;
            if (!checks.MoveNext()) { Finish(null); return; }
            next = Time.unscaledTime + (checks.Current is float delay ? delay : .02f);
        }
        catch (Exception error) { Finish(error); }
    }
    private static IEnumerator Run()
    {
        var table = AssetDatabase.LoadAssetAtPath<EquipmentLootTable>(EquipmentSetup.TablePath);
        Check(table != null && table.Rules.Length == 60 && Mathf.Abs(table.DropProbability - .3f) < .000001f, "Sixty absolute drop probabilities total thirty percent");
        // 乱数を固定間隔で走査し、確率合計と各倍率の等確率を再現可能な形で確認する。
        int[] maxima = { 13, 14, 15, 13, 13, 12 };
        double cumulative = 0;
        foreach (var rule in table.Rules)
        {
            double middle = cumulative + rule.probability / 2;
            var first = table.Roll(middle, 0);
            var last = table.Roll(middle, .9999999);
            Check(first != null && first.slot == rule.slot && first.typeId == rule.type.name && first.stat == rule.stat &&
                first.multiplierTenths == 11 && last.multiplierTenths == maxima[(int)rule.stat], "Drop category and inclusive strength range: " + rule.slot + "/" + rule.type.name + "/" + rule.stat);
            var counts = new Dictionary<int, int>();
            for (int i = 0; i < 120; i++)
            {
                int strength = table.Roll(middle, (i + .5) / 120).multiplierTenths;
                counts[strength] = counts.TryGetValue(strength, out int n) ? n + 1 : 1;
            }
            Check(counts.Count == rule.maxTenths - 10 && counts.Values.Max() == counts.Values.Min(), "Each allowed 0.1 strength step has equal probability: " + rule.slot + "/" + rule.type.name + "/" + rule.stat);
            cumulative += rule.probability;
        }
        Check(table.Roll(.31, .5) == null && table.Roll(.999, .5) == null, "No-drop probability remains seventy percent");
        Check(Enumerable.Range(0, 10000).Count(i => table.Roll((i + .5) / 10000, .5) != null) == 3000, "Deterministic probability sweep yields exactly thirty percent drops");

        EditorSceneManager.LoadSceneInPlayMode(GameUISetup.PlayerScenes[1], new LoadSceneParameters(LoadSceneMode.Single));
        yield return .15f;
        StopStage();
        yield return .15f;
        var ui = GameUIController.Instance;
        if (Application.isBatchMode) { ui.GetComponent<CanvasScaler>().matchWidthOrHeight = 0; Canvas.ForceUpdateCanvases(); }
        var system = EquipmentSystem.Instance;
        system.Restore(null);
        var manager = CompanionManager.Instance;
        var actors = Enumerable.Range(0, manager.GetCompanionCount()).Select(manager.GetCompanion).ToArray();
        var tiger = actors.Single(a => a.RobotData.name == "Tiger");
        var crab = actors.Single(a => a.RobotData.name == "Crab");
        var bird = actors.Single(a => a.RobotData.name == "Bird");
        foreach (var actor in actors) { actor.gameObject.SetActive(true); actor.Standby(); }
        var gear = tiger.GetComponent<RobotEquipment>();
        var stats = tiger.GetComponent<RobotRuntimeStats>(); stats.EnsureInitialized();
        int baseHP = stats.MaxHP;
        stats.TakeDamage(20);
        int damagedHP = stats.CurrentHP;
        var aHP = Item(EquipmentSlot.Attack, "Aquatic", EquipmentStat.HP, 12);
        var dHP = Item(EquipmentSlot.Defense, "Flying", EquipmentStat.HP, 13);
        system.Grant(aHP); system.Grant(dHP);
        Equip(system, gear, aHP.Id, dHP.Id);
        Check(stats.MaxHP == baseHP * 156 / 100 && stats.CurrentHP == damagedHP, "Both HP modifiers multiply and equipping never heals the character");
        Check(EquipmentMath.ScaleInteger(aHP, dHP, EquipmentStat.HP, 100) == 156, "Exact decimal multiplication floors only after both slots");
        var other = crab.GetComponent<RobotEquipment>();
        Check(!system.TryEquip(other, aHP.Id, null, out _) && other.AttackItem == null, "One copy cannot be assigned to two robots");
        system.Grant(aHP);
        Equip(system, other, aHP.Id, null);
        Check(system.OwnedCount(aHP.Id) == 2 && system.AvailableCount(aHP.Id) == 0, "Duplicate equipment stacks provide independent copies for two robots");
        Check(!system.TryEquip(bird.GetComponent<RobotEquipment>(), aHP.Id, null, out _), "A third robot cannot exceed the stack count");
        var before = gear.Loadout;
        Check(!system.TryEquip(gear, dHP.Id, aHP.Id, out _) && gear.Loadout.attackItemId == before.attackItemId &&
            gear.Loadout.defenseItemId == before.defenseItemId, "Invalid slot assignment leaves both existing slots unchanged");
        Equip(system, gear, null, null);
        Check(stats.MaxHP == baseHP && stats.CurrentHP == damagedHP && system.AvailableCount(dHP.Id) == 1, "Removing equipment returns stock and preserves damaged HP");

        system.Restore(null);
        var aDamage = Item(EquipmentSlot.Attack, "Aquatic", EquipmentStat.Attack, 13);
        var dDamage = Item(EquipmentSlot.Defense, "Flying", EquipmentStat.Attack, 13);
        system.Grant(aDamage); system.Grant(dDamage); Equip(system, gear, aDamage.Id, dDamage.Id);
        Check(stats.Attack == stats.BaseAttack * 169 / 100, "Attack power uses the two modifiers and floors the final integer");
        system.Restore(null); stats.EnsureInitialized();
        Vector3 originalScale = tiger.transform.localScale;
        var aSize = Item(EquipmentSlot.Attack, "Aquatic", EquipmentStat.Size, 12);
        var dSize = Item(EquipmentSlot.Defense, "Flying", EquipmentStat.Size, 13);
        system.Grant(aSize); system.Grant(dSize); Equip(system, gear, aSize.Id, dSize.Id);
        Check(Vector3.Distance(tiger.transform.localScale, originalScale * 1.56f) < .001f &&
            Mathf.Abs(stats.AttackRange - tiger.RobotData.AttackRange * 1.56f) < .001f, "Size scales the physical body and attack range together");
        tiger.gameObject.SetActive(false); tiger.gameObject.SetActive(true); gear.RefreshSize();
        Check(Vector3.Distance(tiger.transform.localScale, originalScale * 1.56f) < .001f, "Reactivating a companion does not apply its size multiplier twice");
        system.Restore(null); gear.RefreshSize();
        var aSpeed = Item(EquipmentSlot.Attack, "Aquatic", EquipmentStat.MoveSpeed, 13);
        var dSpeed = Item(EquipmentSlot.Defense, "Flying", EquipmentStat.AttackSpeed, 12);
        system.Grant(aSpeed); system.Grant(dSpeed); Equip(system, gear, aSpeed.Id, dSpeed.Id);
        Check(Mathf.Abs(stats.MoveSpeed - tiger.RobotData.MoveSpeed * 1.3f) < .001f &&
            Mathf.Abs(stats.AttackInterval - tiger.RobotData.AttackInterval / 1.2f) < .001f, "Movement speed multiplies while the attack interval divides by its modifier");
        var playerBody = ui.Player.GetComponent<Rigidbody>();
        playerBody.position = new Vector3(70, 1.02f, 0); playerBody.transform.position = playerBody.position;
        tiger.SetPlayer(ui.Player.transform); tiger.Deploy();
        var tigerBody = tiger.GetComponent<Rigidbody>();
        tigerBody.position = new Vector3(70, 1.02f, -7); tigerBody.transform.position = tigerBody.position;
        tiger.GetComponent<CompanionCombat>().enabled = false;
        yield return .12f;
        Check(Mathf.Abs(Vector3.ProjectOnPlane(tigerBody.linearVelocity, Vector3.up).magnitude - stats.MoveSpeed) < .1f, "The real following AI moves at the equipment-adjusted speed");
        tiger.Standby(); tiger.GetComponent<CompanionCombat>().enabled = true;

        system.Restore(null);
        var aXP = Item(EquipmentSlot.Attack, "Aquatic", EquipmentStat.Experience, 12);
        var dXP = Item(EquipmentSlot.Defense, "Flying", EquipmentStat.Experience, 13);
        system.Grant(aXP); system.Grant(dXP); Equip(system, gear, aXP.Id, dXP.Id);
        var xp = tiger.GetComponent<ExperienceComponent>(); xp.RestoreProgress(0); xp.AddExperience(19);
        var playerXP = ui.Player.GetComponent<ExperienceComponent>(); playerXP.RestoreProgress(0); playerXP.AddExperience(19);
        Check(xp.Experience == 29 && playerXP.Experience == 19, "Experience bonus applies to the receiving robot only and floors after both modifiers");

        var chart = Object.FindAnyObjectByType<TypeChart>();
        TypeData beast = table.Type("Beast"), insect = table.Type("Insect"), flying = table.Type("Flying"), aquatic = table.Type("Aquatic");
        Check(EquipmentAffinity.Resolve(chart, beast, null, beast, null) == TypeRelation.Normal &&
            EquipmentAffinity.Resolve(chart, null, null, insect, null) == TypeRelation.Normal, "Same-type and untyped attacks are neutral");
        Check(EquipmentAffinity.Resolve(chart, beast, null, insect, null) == TypeRelation.Advantage &&
            EquipmentAffinity.Resolve(chart, insect, null, beast, null) == TypeRelation.Disadvantage &&
            EquipmentAffinity.Resolve(chart, beast, null, aquatic, null) == TypeRelation.Unfavourable, "Advantage, reverse-arrow immunity, and ordinary weakness stay distinct");
        Check(EquipmentAffinity.Resolve(chart, beast, beast, insect, insect) == TypeRelation.Advantage, "Matching main/sub attributes are deduplicated on both sides");
        var multipliers = AssetDatabase.LoadAssetAtPath<DamageMultiplierSettings>(EquipmentSetup.MultipliersPath);
        Check(DamageCalculator.CalculateDamage(15, TypeRelation.Normal, DamageCalculator.AttackerSide.Ally, multipliers) == 15 &&
            DamageCalculator.CalculateDamage(20, TypeRelation.Advantage, DamageCalculator.AttackerSide.Enemy, multipliers) == 30,
            "Neutral player damage stays full and enemy affinities affect equipped defense");
        system.Restore(null);
        var enemy = SpawnEnemy("EnemyA.prefab", playerBody.position + Vector3.forward * 7);
        var health = enemy.GetComponent<EnemyHealth>();
        int previousHP = health.CurrentHP;
        BattleSystem.Instance.Attack(tiger.gameObject, enemy, 20, beast);
        Check(previousHP - health.CurrentHP == 5, "Real combat applies ordinary weakness before an attack sub attribute is equipped");
        yield return .2f;
        var atkInsect = Item(EquipmentSlot.Attack, "Insect", EquipmentStat.MoveSpeed, 11);
        var defInsect = Item(EquipmentSlot.Defense, "Insect", EquipmentStat.MoveSpeed, 11);
        system.Grant(atkInsect); system.Grant(defInsect);
        Equip(system, gear, atkInsect.Id, null);
        previousHP = health.CurrentHP;
        BattleSystem.Instance.Attack(tiger.gameObject, enemy, 20, beast);
        Check(previousHP - health.CurrentHP == 30, "Attack sub attribute changes the real hit's type calculation");
        yield return .2f;
        Equip(system, gear, null, defInsect.Id);
        previousHP = health.CurrentHP;
        BattleSystem.Instance.Attack(tiger.gameObject, enemy, 20, beast);
        Check(previousHP - health.CurrentHP == 5, "Defense sub attribute never leaks into outgoing attacks");
        Object.Destroy(enemy); yield return .2f;
        Equip(system, gear, null, null);
        var incoming = SpawnEnemy("EnemyD.prefab", playerBody.position + Vector3.forward * 7);
        var crabStats = crab.GetComponent<RobotRuntimeStats>(); crabStats.RestoreHealth(200);
        int crabHP = crabStats.CurrentHP;
        BattleSystem.Instance.Attack(incoming, crab.gameObject, 20, beast);
        Check(crabStats.CurrentHP == crabHP, "Crustacean main type blocks a beast attack before defense equipment");
        yield return .2f;
        Equip(system, other, null, defInsect.Id);
        BattleSystem.Instance.Attack(incoming, crab.gameObject, 20, beast);
        Check(crabStats.CurrentHP == crabHP - 20, "Defense sub attribute changes incoming combat independently");
        Object.Destroy(incoming); yield return .2f;

        system.Restore(null);
        var bad = new EquipmentSnapshot { items = new[] { new EquipmentStack { item = aHP, count = 1 } },
            loadouts = new[] { new EquipmentLoadout { actorId = "Tiger", attackItemId = aHP.Id }, new EquipmentLoadout { actorId = "Crab", attackItemId = aHP.Id } } };
        Check(!system.Restore(bad) && system.Items.Count == 0, "Oversubscribed save data is rejected without changing current inventory");
        var randomState = UnityEngine.Random.state;
        UnityEngine.Random.State originalRandom = UnityEngine.Random.state;
        UnityEngine.Random.state = randomState; float expected = UnityEngine.Random.value; UnityEngine.Random.state = randomState;
        system.RollEnemyDrop(); float actual = UnityEngine.Random.value; UnityEngine.Random.state = originalRandom;
        Check(expected == actual, "Equipment rolls do not consume gameplay's Unity random stream");
        system.Restore(null);
        typeof(EquipmentSystem).GetField("lootRandom", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(system, new System.Random(1));
        var victim = SpawnEnemy("EnemyD.prefab", playerBody.position + Vector3.forward * 9);
        victim.GetComponent<EnemyHealth>().TakeDamage(int.MaxValue);
        victim.GetComponent<EnemyHealth>().TakeDamage(int.MaxValue);
        Check(system.DropSerial == 1 && system.Items.Sum(s => s.count) == 1, "An actual enemy defeat rolls at most one item even if hit again");
        Object.Destroy(victim); yield return .2f;

        system.Restore(null);
        foreach (var rule in table.Rules)
            system.Grant(new EquipmentItem { slot = rule.slot, typeId = rule.type.name, stat = rule.stat, multiplierTenths = 11 });
        ui.OpenMenu(); ui.SelectTabAction(0, true); ui.SelectCharacterAction(1, true);
        yield return .12f;
        var panel = ui.EquipmentPanel;
        Check(panel.gameObject.activeInHierarchy && panel.Actor.ActorId == "Tiger", "Status detail opens the authored robot equipment panel");
        var uiObjects = AuthoredViews(ui);
        Capture(ui, ".utmp/equipment-overview.png");
        panel.SelectSlot(0);
        var apply = panel.transform.Find("Inventory/Item0").GetComponent<RectTransform>();
        Vector2 pointer = RectTransformUtility.WorldToScreenPoint(null, apply.TransformPoint(apply.rect.center));
        InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer }); yield return .06f;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer }.WithButton(MouseButton.Left)); yield return .06f;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer }); yield return .1f;
        Check(tiger.GetComponent<RobotEquipment>().AttackItem?.typeId == "Flying", "Mouse equips immediately and the list starts with Flying");
        string firstEquippedId = gear.Loadout.attackItemId;
        Check(panel.transform.Find("Inventory/Item0/Equipped").GetComponent<Image>().enabled, "Equipped badge appears on the selected row");
        panel.TurnPage(1); yield return .02f;
        Check(panel.transform.Find("Inventory/Count").GetComponent<TMPro.TMP_Text>().text.StartsWith("5 /"), "Scrolling reaches past the four visible rows");
        panel.TurnPage(-1);
        InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.South)); yield return .06f;
        InputSystem.QueueStateEvent(pad, new GamepadState()); yield return .04f;
        Check(string.IsNullOrEmpty(gear.Loadout.attackItemId), "Selecting the equipped row again immediately removes it");
        int oldCount = system.OwnedCount(firstEquippedId);
        InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.West)); yield return .35f;
        Check(system.OwnedCount(firstEquippedId) == oldCount, "A short X press does not discard equipment");
        yield return .56f;
        Check(system.OwnedCount(firstEquippedId) == oldCount - 1, "Holding X discards exactly one selected copy");
        InputSystem.QueueStateEvent(pad, new GamepadState()); yield return .06f;
        InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.East)); yield return .06f;
        InputSystem.QueueStateEvent(pad, new GamepadState()); yield return .06f;
        Check(panel.gameObject.activeInHierarchy && !panel.InInventory && ui.MenuOpen, "Gamepad B returns from inventory to the equipment overview");
        panel.SelectSlot(1);
        panel.SelectItem(1);
        Capture(ui, ".utmp/equipment-menu.png");
        Check(AuthoredViews(ui).SequenceEqual(uiObjects), "Equipment selection, confirmation and paging create no runtime UI objects");
        ui.CloseMenu(); yield return .06f;
        var locked = SpawnEnemy("EnemyD.prefab", playerBody.position + Vector3.forward * 8);
        locked.GetComponent<EnemyController>().enabled = true;
        locked.GetComponent<EnemyController>().DetectPlayer(); yield return .2f;
        var lockedLoadout = gear.Loadout;
        Check(!system.TryEquip(gear, null, null, out _) && gear.Loadout.attackItemId == lockedLoadout.attackItemId, "Combat blocks equipment changes even through the backend API");
        Object.Destroy(locked); yield return .2f;

        typeof(EquipmentSystem).GetField("lootRandom", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(system, new System.Random(1));
        var rewardEnemy = SpawnEnemy("EnemyD.prefab", playerBody.position + Vector3.forward * 9);
        int beforeDrops = system.DropSerial;
        BattleSystem.Instance.Attack(ui.Player.gameObject, rewardEnemy, 100000, null);
        yield return .2f;
        Check(system.DropSerial == beforeDrops + 1 && ui.ResultVisible &&
            ui.transform.Find("ExplorationHUD/BattleResult/Equipment").GetComponent<TMPro.TMP_Text>().text != "装備：なし", "A real kill lists its acquired equipment in the battle result");
        Capture(ui, ".utmp/equipment-result.png");

        // 利用者の進行セーブを上書きせず、検証専用ファイルだけで保存と再開を試す。
        GameUISave.TestPath = Path.GetFullPath(".utmp/equipment-validation-save.json");
        var saved = system.Capture();
        Check(ui.SaveProgress() && GameUISave.TryRead(out var progress) && progress.version == 2 && progress.equipment.items.Length == saved.items.Length,
            "Version-two progress saves inventory stacks and per-robot loadouts");
        system.Restore(null);
        Check(GameUISave.Continue(), "Equipment save can be continued");
        yield return .35f;
        StopStage();
        system = EquipmentSystem.Instance;
        Check(JsonUtility.ToJson(system.Capture()) == JsonUtility.ToJson(saved), "Scene reload restores exactly the saved inventory and separate robot slots");
        Check(Object.FindObjectsByType<EquipmentSystem>().Length == 1, "Scene transitions keep one equipment service without duplicating inventory");
        ui = GameUIController.Instance;
        Check(GameUISave.TryRead(out progress), "Saved progress remains valid after restore");
        progress.version = 1; progress.equipment = null;
        File.WriteAllText(GameUISave.TestPath, JsonUtility.ToJson(progress));
        Check(GameUISave.TryRead(out _) && GameUISave.Continue(), "Existing version-one saves remain loadable");
        yield return .3f; StopStage();
        Check(EquipmentSystem.Instance.Items.Count == 0, "A legacy save starts with empty equipment rather than retaining a previous run's items");
        EquipmentSystem.Instance.Grant(aHP);
        GameUISave.NewGame(); yield return .3f; StopStage();
        Check(EquipmentSystem.Instance.Items.Count == 0, "New Game clears inventory and loadouts");
    }
    private static EquipmentItem Item(EquipmentSlot slot, string type, EquipmentStat stat, int strength) => new EquipmentItem { slot = slot, typeId = type, stat = stat, multiplierTenths = strength };
    // TextMeshPro manages fallback-font rendering submeshes; these are not authored widgets.
    private static RectTransform[] AuthoredViews(GameUIController ui) => ui.GetComponentsInChildren<RectTransform>(true)
        .Where(r => r.GetComponent<TMPro.TMP_SubMeshUI>() == null).ToArray();
    private static void Equip(EquipmentSystem system, RobotEquipment actor, string attack, string defense)
    { Check(system.TryEquip(actor, attack, defense, out string reason), "Commit loadout for " + actor.ActorId + (reason == null ? "" : ": " + reason)); }
    private static GameObject SpawnEnemy(string prefab, Vector3 position)
    {
        var enemy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy/" + prefab), position, Quaternion.identity);
        enemy.GetComponent<EnemyController>().enabled = false;
        enemy.GetComponent<EnemyCombat>().enabled = false;
        return enemy;
    }
    private static void StopStage()
    {
        foreach (var area in Object.FindObjectsByType<StageArea>()) area.enabled = false;
        foreach (var group in Object.FindObjectsByType<EnemySpawnGroup>()) group.gameObject.SetActive(false);
        foreach (var enemy in Object.FindObjectsByType<EnemyController>()) enemy.gameObject.SetActive(false);
        var manager = CompanionManager.Instance; manager.enabled = false;
        for (int i = 0; i < manager.GetCompanionCount(); i++) manager.GetCompanion(i).Standby();
    }
    private static void Capture(GameUIController ui, string path)
    {
        var canvas = ui.GetComponent<Canvas>(); var camera = ui.Player.GetComponentInChildren<Camera>();
        var mode = canvas.renderMode; var oldCamera = canvas.worldCamera; var oldTarget = camera.targetTexture;
        var active = RenderTexture.active; float aspect = camera.aspect;
        var target = new RenderTexture(1920, 1080, 24);
        camera.targetTexture = target; camera.aspect = 1920f / 1080;
        canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = camera.nearClipPlane + 1f;
        Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
        var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); image.Apply();
        File.WriteAllBytes(path, image.EncodeToPNG());
        canvas.renderMode = mode; canvas.worldCamera = oldCamera; camera.targetTexture = oldTarget; camera.aspect = aspect;
        RenderTexture.active = active; target.Release(); Object.Destroy(target); Object.Destroy(image); Canvas.ForceUpdateCanvases();
    }
    /// <summary>実機入力を一時停止し、検証専用のキーボード・ゲームパッド・マウスで操作を再現する。</summary>
    private static void StartInputs()
    {
        background = Application.runInBackground; Application.runInBackground = true;
        originalSettings = InputSystem.settings;
        if (!EditorUtility.IsPersistent(originalSettings)) originalSettings.hideFlags = HideFlags.HideAndDontSave;
        testSettings = Object.Instantiate(originalSettings); testSettings.hideFlags = HideFlags.HideAndDontSave;
        testSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        testSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings = testSettings;
        foreach (var device in InputSystem.devices) if (device.enabled) paused.Add(device);
        foreach (var device in paused) InputSystem.DisableDevice(device);
        keyboard = InputSystem.AddDevice<Keyboard>(); pad = InputSystem.AddDevice<Gamepad>(); mouse = InputSystem.AddDevice<Mouse>();
    }
    private static void Check(bool passed, string message)
    { if (!passed) throw new InvalidOperationException(message); results.Add("PASS " + message); }
    private static void OnLog(string message, string trace, LogType type)
    {
        // Unity 6000.5's startup search index can fail in a freshly copied batch project.
        // This editor-only index is unrelated to scene/gameplay errors, which still fail validation.
        if (message.StartsWith("ArgumentOutOfRangeException") && trace.Contains("UnityEditor.Search.SearchDatabase")) return;
        if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) Finish(new Exception(message + "\n" + trace));
    }
    /// <summary>成否を書き出し、一時的な入力・時間設定を片付けて検証を終了する。</summary>
    private static void Finish(Exception error)
    {
        SessionState.SetBool(Pending, false); EditorApplication.update -= Tick; Application.logMessageReceived -= OnLog;
        if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
        if (pad != null && pad.added) InputSystem.RemoveDevice(pad);
        if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
        foreach (var device in paused) if (device.added) InputSystem.EnableDevice(device); paused.Clear();
        if (originalSettings != null) InputSystem.settings = originalSettings;
        if (testSettings != null) Object.Destroy(testSettings);
        Application.runInBackground = background; Time.timeScale = 1;
        GameUIController.SuppressModalScreensForValidation = false;
        if (error != null) results.Add("FAIL " + error);
        Directory.CreateDirectory(".utmp"); File.WriteAllLines(".utmp/equipment-validation.txt", results);
        if (error == null) Debug.Log("EQUIPMENT_VALIDATION_PASSED: " + results.Count + " checks"); else Debug.LogError("EQUIPMENT_VALIDATION_FAILED: " + error);
        if (Application.isBatchMode) EditorApplication.delayCall += () => EditorApplication.Exit(error == null ? 0 : 1);
        else EditorApplication.isPlaying = false;
    }
}

