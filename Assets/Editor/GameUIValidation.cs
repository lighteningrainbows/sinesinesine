using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class GameUIValidation
{
    private const string RunKey = "GameUIValidation.Pending";
    private static IEnumerator checks;
    private static Func<bool> waiting;
    private static float next, waitDeadline;
    private static double deadline;
    private static readonly List<string> results = new List<string>();
    private static readonly List<InputDevice> paused = new List<InputDevice>();
    private static InputSettings original, temporary;
    private static Keyboard keyboard;
    private static Gamepad pad;
    private static Mouse mouse;
    private static bool wasBackground, musicExisted, effectsExisted;
    private static float musicBefore, effectsBefore;
    private class Until { public Func<bool> predicate; public Until(Func<bool> p) { predicate = p; } }
    static GameUIValidation() { EditorApplication.playModeStateChanged += OnPlay; }
    public static void CompilePlayerBatch()
    {
        try
        {
            var settings = new UnityEditor.Build.Player.ScriptCompilationSettings
            {
                group = BuildTargetGroup.Standalone,
                target = BuildTarget.StandaloneWindows64,
                options = UnityEditor.Build.Player.ScriptCompilationOptions.None
            };
            var compiled = UnityEditor.Build.Player.PlayerBuildInterface.CompilePlayerScripts(settings, ".utmp/ui-player-assemblies");
            if (compiled.assemblies == null || compiled.assemblies.Count == 0) throw new InvalidOperationException("Player script compilation produced no assemblies.");
            File.WriteAllText(".utmp/ui-player-compilation.txt", "PASS Player scripts compile with editor-only UI construction excluded.");
            Debug.Log("GAME_UI_PLAYER_COMPILATION_PASSED");
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
    [MenuItem("Tools/UI/Validate Supplied UI")]
    public static void RunBatch()
    {
        try
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var theme = AssetDatabase.LoadAssetAtPath<GameUITheme>(GameUISetup.ThemePath);
            if (theme == null) throw new InvalidOperationException("Apply Supplied UI To Game first.");
            foreach (string name in new[] { "PlayerHPBar1", "PlayerHPBar2", "RobotHPBar", "RobotHPBar2", "RobotHPBar3", "MiniMap", "Here", "RockOn", "Result_Back", "Status1", "Status2", "Purpose1", "Map1", "Option1", "MapPlayer", "Portrait_Player", "Portrait_Tiger", "Portrait_Crab", "Portrait_Bird" })
                if (theme.Get(name) == null) throw new InvalidOperationException("Missing supplied sprite: " + name);
            foreach (string path in GameUISetup.PlayerScenes)
            {
                var scene = EditorSceneManager.OpenScene(path);
                if (Object.FindObjectsByType<GameUIController>().Length != 1) throw new InvalidOperationException("Missing UI in " + path);
                var controller = Object.FindFirstObjectByType<GameUIController>();
                var refs = new SerializedObject(controller);
                foreach (string name in new[] { "hudRoot", "menuRoot", "resultRoot", "gameOverRoot", "mapCamera", "mapTexture", "audioSettings", "markers", "saveFeedback" })
                    if (refs.FindProperty(name).objectReferenceValue == null) throw new InvalidOperationException("Missing authored Inspector reference: " + name);
                if (controller.GetComponentsInChildren<Button>(true).Any(b => b.onClick.GetPersistentEventCount() == 0))
                    throw new InvalidOperationException("A UI button is missing its Inspector-persistent action");
                if (Object.FindFirstObjectByType<EventSystem>() == null) throw new InvalidOperationException("Missing event system");
            }
            if (!EditorBuildSettings.scenes.Any(s => s.path == GameUISetup.TitleScene && s.enabled)) throw new InvalidOperationException("Title is not in build settings");
            SessionState.SetBool(RunKey, true);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            EditorApplication.isPlaying = true;
        }
        catch (Exception e) { Finish(e); }
    }
    private static void OnPlay(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(RunKey, false))
        {
            results.Clear();
            GameUIController.SuppressModalScreensForValidation = false;
            Time.timeScale = 1;
            checks = Run(); waiting = null; next = 0;
            deadline = EditorApplication.timeSinceStartup + 180;
            Application.logMessageReceived += Log;
            EditorApplication.update += Tick;
        }
    }
    private static void Log(string message, string trace, LogType type)
    {
        // Unity 6000.5 startup indexing can fail in a copied batch project.
        if (message.StartsWith("ArgumentOutOfRangeException") && trace.Contains("UnityEditor.Search.SearchDatabase")) return;
        if (type == LogType.Error && message.EndsWith(" is not valid") && trace.Contains("Utage.ExtensionPackageAutoImporter")) return;
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) Finish(new Exception(message + "\n" + trace));
    }
    private static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying || Time.unscaledTime < next) return;
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("UI validation timed out");
            if (waiting != null)
            {
                if (!waiting()) { if (Time.unscaledTime > waitDeadline) throw new TimeoutException("UI condition timed out"); return; }
                waiting = null;
            }
            if (!checks.MoveNext()) { Finish(null); return; }
            if (checks.Current is float seconds) next = Time.unscaledTime + seconds;
            if (checks.Current is Until until) { waiting = until.predicate; waitDeadline = Time.unscaledTime + 12f; }
        }
        catch (Exception e) { Finish(e); }
    }
    private static IEnumerator Run()
    {
        StartInputs();
        Directory.CreateDirectory(".utmp");
        GameUISave.TestPath = Path.GetFullPath(".utmp/ui-validation-save.json");
        if (File.Exists(GameUISave.Path)) File.Delete(GameUISave.Path);
        EditorSceneManager.LoadSceneInPlayMode(GameUISetup.PlayerScenes[1], new LoadSceneParameters(LoadSceneMode.Single));
        yield return .5f;
        ClearWorld();
        var ui = GameUIController.Instance;
        // Batch-mode GameView is 640x480 even with -screen-width/-screen-height.
        // Fit the 1920-wide authored canvas for physical pointer tests; this is
        // a runtime-only test setting and does not change the saved scene layout.
        if (Application.isBatchMode && Screen.width < 960)
        {
            var inputScaler = ui.GetComponent<CanvasScaler>();
            inputScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            inputScaler.matchWidthOrHeight = 0;
            Canvas.ForceUpdateCanvases();
        }
        var player = ui.Player;
        var body = player.GetComponent<Rigidbody>();
        body.position = new Vector3(70, 1.02f, 0); body.linearVelocity = Vector3.zero;
        player.transform.position = body.position; Physics.SyncTransforms();
        yield return .3f;
        Check(ui.VisibleCompanionCount == 3 && !ui.InBattle && !ui.MenuOpen, "Three owned companions and exploration HUD appear without changing the roster");
        Check(GameUISave.TryRead(out var entrySave) && entrySave.scene == GameUISetup.PlayerScenes[1],
            "Entering gameplay creates the scene checkpoint");
        RectTransform[] authoredViews = ViewObjects(ui);
        Check(ui.transform.Find("PauseMenu/SaveFeedback") != null && ui.transform.Find("WorldMarkers/EnemyHPPool") != null &&
            ui.transform.Find("WorldMarkers/DamagePopupPool") != null, "Feedback and combat display pools are already authored in the scene");
        Check(ui.MapTexture != null && ui.MapTexture.IsCreated() && ui.MapTexture.width >= 256, "Minimap uses a live stage render texture");
        var randomBeforeMap = UnityEngine.Random.state;
        ui.GetComponentInChildren<Camera>().Render();
        Check(UnityEngine.Random.state.Equals(randomBeforeMap), "Rendering the minimap preserves the gameplay random stream");
        Check(ui.transform.Find("ExplorationHUD/Companion0/Name").GetComponent<TMP_Text>().text.Contains("虎") ||
            ui.transform.Find("ExplorationHUD/Companion0/Name").GetComponent<TMP_Text>().text.Contains("とら"), "Tiger is displayed first in the UI");
        Check(ui.GetComponentsInChildren<Image>().Where(i => i.name == "Portrait").All(i => i.sprite != null), "Visible model portraits replace the placeholder face labels");
        player.TakeDamage(10);
        yield return .12f;
        Check(Mathf.Abs(ui.PlayerHPFraction - (float)player.CurrentHP / player.MaxHP) < .001f, "Player HP number and fill follow real damage");
        player.Heal(player.MaxHP);
        yield return .12f;
        ui.SetObjective("強敵エリアを調べる", "強敵ロボットのエリアを探索する。", "探索エリア");
        Capture(".utmp/ui-exploration.png");
        yield return .2f;

        KeyState(new KeyboardState(Key.Escape)); yield return .12f; KeyState(new KeyboardState());
        Check(ui.MenuOpen && Time.timeScale == 0 && GameUIController.BlocksGameplayInput, "Escape opens the menu and pauses gameplay");
        var manager = CompanionManager.Instance;
        int active = manager.GetActiveCompanionIndex();
        Vector3 position = body.position;
        KeyState(new KeyboardState(Key.W, Key.J, Key.E, Key.RightArrow)); yield return .2f; KeyState(new KeyboardState());
        Check(body.position == position && !player.GetComponent<PlayerCombat>().IsAttacking && manager.GetActiveCompanionIndex() == active,
            "Menu input cannot move, attack, switch companions, or run physics");
        ui.SelectTab(0);
        Capture(".utmp/ui-menu-status.png"); yield return .15f;
        CaptureGaugeSamples(ui, "status");
        ui.SelectCharacterAction(0, true);
        yield return .1f;
        Check(ui.EquipmentPanel.transform.Find("Overview/NoEquipment").gameObject.activeInHierarchy &&
            ui.EquipmentPanel.transform.Find("Character/Portrait").GetComponent<Image>().sprite != null,
            "The player's detail shows the portrait and the large no-equipment message");
        Capture(".utmp/ui-character-detail.png");
        ui.CloseCharacterDetails();
        yield return .1f;
        // Real mouse hover switches tabs without clicking.
        var tab = ui.transform.Find("PauseMenu/TabPurpose").GetComponent<RectTransform>();
        Vector2 pointer = RectTransformUtility.WorldToScreenPoint(null, tab.TransformPoint(tab.rect.center));
        InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer }); yield return .15f;
        Check(ui.SelectedTab == 1 && ui.transform.Find("PauseMenu/ObjectivePage").gameObject.activeSelf, "Mouse hover opens the objective tab");
        ui.SelectTab(2); yield return .1f;
        Check(ui.transform.Find("PauseMenu/MapPage/LiveAreaMap").GetComponent<RawImage>().texture == ui.MapTexture,
            "Map menu displays the same live map with a wider view");

        var music = new GameObject("TestBGM").AddComponent<AudioSource>(); music.loop = true; music.volume = .6f;
        var effects = new GameObject("TestSE").AddComponent<AudioSource>(); effects.volume = .5f;
        var audio = ui.GetComponent<GameUIAudio>();
        audio.SetVolume(true, .25f); audio.SetVolume(false, .75f);
        Check(Mathf.Abs(music.volume - .15f) < .001f && Mathf.Abs(effects.volume - .375f) < .001f,
            "BGM and sound effect volumes adjust their actual audio channels independently");
        ui.SelectTab(3);
        KeyState(new KeyboardState(Key.Enter)); yield return .06f; KeyState(new KeyboardState()); yield return .04f;
        KeyState(new KeyboardState(Key.RightArrow)); yield return .06f; KeyState(new KeyboardState()); yield return .06f;
        Check(GameUIAudio.Music > .25f && GameUIAudio.Effects == .75f, "Keyboard adjusts the selected music volume while paused");
        var meters = ui.GetComponentsInChildren<GameUIVolumeMeter>(true).OrderBy(m => m.name).ToArray();
        Check(meters.Length == 2 && meters.All(m => m.SegmentCount == 9 && m.GetComponentsInChildren<Image>(true).Length == 9 &&
            m.GetComponentsInChildren<Image>(true).All(image => image.sprite != null && (image.sprite.name == "Gauge1" || image.sprite.name == "Gauge2"))),
            "BGM and SE each use nine pre-authored cells with the two supplied gauge images");
        Check(ui.transform.Find("PauseMenu/OptionsPage/Volume0") == null && ui.transform.Find("PauseMenu/OptionsPage/Volume1") == null,
            "The percentage labels are replaced by the supplied image meters");
        Check(meters[0].FilledSegments == 3 && meters[1].FilledSegments == 7,
            "Keyboard right advances the BGM meter by exactly one cell without changing SE");
        var up = ui.transform.Find("PauseMenu/OptionsPage/VolumeUp1").GetComponent<RectTransform>();
        pointer = RectTransformUtility.WorldToScreenPoint(null, up.TransformPoint(up.rect.center));
        InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer }); yield return .12f;
        Capture(".utmp/ui-volume-hover.png");
        var volumeHits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = pointer }, volumeHits);
        Check(ui.SelectedDetail == 1 && ui.transform.Find("PauseMenu/OptionsPage/OptionSE").GetComponent<Image>().sprite.name == "SE2",
            $"Hovering an SE arrow highlights the SE row (detail={ui.SelectedDetail}, pointer={pointer}, screen={Screen.width}x{Screen.height}, hits={string.Join(",", volumeHits.Select(h => h.gameObject.name))})");
        float musicUnchanged = GameUIAudio.Music;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer }.WithButton(MouseButton.Left)); yield return .06f;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer }); yield return .08f;
        Check(meters[1].FilledSegments == 8 && Mathf.Approximately(GameUIAudio.Effects, 8f / 9) && GameUIAudio.Music == musicUnchanged,
            "Clicking SE right advances one cell and changes only the effects channel");
        var down = ui.transform.Find("PauseMenu/OptionsPage/VolumeDown1").GetComponent<RectTransform>();
        pointer = RectTransformUtility.WorldToScreenPoint(null, down.TransformPoint(down.rect.center));
        InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer }); yield return .06f;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer }.WithButton(MouseButton.Left)); yield return .06f;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = pointer }); yield return .08f;
        Check(meters[1].FilledSegments == 7 && Mathf.Approximately(GameUIAudio.Effects, 7f / 9), "Clicking SE left removes exactly one filled image cell");
        audio.SetVolume(false, 0); ui.StepVolume(1, -1); yield return .06f;
        bool emptyAtZero = GameUIAudio.Effects == 0 && meters[1].FilledSegments == 0;
        audio.SetVolume(false, 1); ui.StepVolume(1, 1); yield return .06f;
        Check(emptyAtZero && GameUIAudio.Effects == 1 && meters[1].FilledSegments == 9, "Image meters stop correctly at mute and maximum volume");
        audio.SetVolume(false, .75f); yield return .06f;
        Capture(".utmp/ui-menu-options.png"); yield return .15f;
        // Back once returns to the left tabs; back again closes the menu.
        InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.East)); yield return .06f;
        InputSystem.QueueStateEvent(pad, new GamepadState()); yield return .06f;
        InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.East)); yield return .1f;
        InputSystem.QueueStateEvent(pad, new GamepadState()); yield return .08f;
        Check(!ui.MenuOpen && Time.timeScale == 1 && !player.GetComponent<PlayerDodge>().IsDodging, "Gamepad B closes the menu without triggering gameplay dodge");
        InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.Start)); yield return .08f;
        InputSystem.QueueStateEvent(pad, new GamepadState()); yield return .06f;
        Check(ui.MenuOpen, "Gamepad Start opens the menu");
        ui.CloseMenu(); yield return .08f;

        var old = manager.ActiveCompanion;
        old.GetComponent<RobotRuntimeStats>().TakeDamage(int.MaxValue);
        manager.enabled = true;
        yield return .15f;
        Check(manager.ActiveCompanion != old && manager.ActiveCompanion.GetComponent<RobotRuntimeStats>().CurrentHP > 0,
            "A defeated active companion automatically switches to a living robot");
        manager.SwitchTo(Array.IndexOf(Enumerable.Range(0, manager.GetCompanionCount()).Select(manager.GetCompanion).ToArray(), old));
        Check(manager.ActiveCompanion != old, "A defeated companion cannot be deployed directly");
        Check(ui.GetComponentsInChildren<Image>().Any(i => i.name == "Frame" && i.sprite != null && i.sprite.name == "RobotHPBar3"),
            "Defeated companion uses the supplied red No Signal frame");
        var defeatedFrame = ui.GetComponentsInChildren<Image>().First(i => i.name == "Frame" && i.sprite != null && i.sprite.name == "RobotHPBar3");
        Check(!defeatedFrame.transform.parent.Find("FaceLabelCover").gameObject.activeSelf &&
            !defeatedFrame.transform.parent.Find("Portrait").gameObject.activeSelf,
            "Defeated companion leaves the native No Signal artwork uncovered");
        Capture(".utmp/ui-companion-defeated.png");
        old.GetComponent<RobotRuntimeStats>().RestoreHealth(old.GetComponent<RobotRuntimeStats>().MaxHP);
        manager.enabled = false;

        var xp = player.GetComponent<ExperienceComponent>(); xp.RestoreProgress(0);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy/EnemyD.prefab");
        Vector3 forward = Vector3.ProjectOnPlane(player.GetComponentInChildren<Camera>().transform.forward, Vector3.up).normalized;
        var enemy = Object.Instantiate(prefab, body.position + forward * 5, Quaternion.identity);
        enemy.GetComponent<EnemyCombat>().enabled = false;
        var health = enemy.GetComponent<EnemyHealth>();
        var data = Object.Instantiate(health.EnemyData);
        var settings = new SerializedObject(data);
        int reward = xp.LevelData.GetLevelInfo(2).requiredExperience + 25;
        settings.FindProperty("experience").intValue = reward; settings.ApplyModifiedPropertiesWithoutUndo();
        var hs = new SerializedObject(health); hs.FindProperty("enemyData").objectReferenceValue = data; hs.ApplyModifiedPropertiesWithoutUndo();
        enemy.GetComponent<EnemyController>().DetectPlayer();
        yield return .3f;
        Check(ui.InBattle && ui.transform.Find("ExplorationHUD/ExplorationOrBattle").GetComponent<Image>().sprite.name == "BattleUI",
            "Enemy detection switches the HUD from exploration to battle");
        Check(ui.transform.Find("ExplorationHUD/NextObjectiveFrame").GetComponent<Image>().sprite.name == "Elimination",
            "Battle temporarily replaces the exploration objective");
        Check(ui.GetComponentsInChildren<RectTransform>().Any(r => r.name.StartsWith("EnemyHP_")), "Enemy HP and attribute UI appears above the live enemy");
        CaptureGaugeSamples(ui, "battle");
        var randomBeforePopup = UnityEngine.Random.state;
        BattleSystem.Instance.Attack(enemy, player.gameObject, 1, null);
        Check(UnityEngine.Random.state.Equals(randomBeforePopup), "Damage graphics do not change the gameplay random stream");
        yield return .05f;
        Check(ui.GetComponent<GameUIWorldMarkers>().DamagePopupCount > 0, "Real attacks create damage popups");
        Check(GameUIWorldMarkers.DamageColor(true, TypeRelation.Advantage) == (Color)new Color32(108, 0, 0, 255) &&
            GameUIWorldMarkers.DamageColor(false, TypeRelation.Advantage) == (Color)new Color32(219, 214, 0, 255) &&
            GameUIWorldMarkers.DamageColor(false, TypeRelation.Unfavourable) == (Color)new Color32(0, 176, 240, 255) &&
            GameUIWorldMarkers.DamageColor(false, TypeRelation.Disadvantage) == (Color)new Color32(166, 166, 166, 255) &&
            GameUIWorldMarkers.DamageColor(false, TypeRelation.Normal) == (Color)new Color32(166, 166, 166, 255), "Damage popup colors match all four specified cases");
        // Exercise the existing lock-on input, then inspect the supplied centre cursor.
        KeyState(new KeyboardState(Key.RightArrow)); yield return .1f; KeyState(new KeyboardState());
        Check(LockonManager.Instance.CurrentTarget != null, "Existing lock-on input still acquires the enemy");
        Check(ui.transform.Find("WorldMarkers/LockOn").gameObject.activeSelf, "Supplied lock-on cursor is visible at the enemy centre");
        BattleSystem.Instance.Attack(player.gameObject, enemy, int.MaxValue / 8, null);
        yield return new Until(() => ui.ResultVisible);
        float resultStarted = Time.unscaledTime;
        Check(!ui.InBattle && xp.Experience == reward && xp.Level >= 2, "Defeating all participants ends battle and retains real EXP and level gains");
        yield return 1.3f;
        var level = ui.transform.Find("ExplorationHUD/BattleResult/Reward0/Level").GetComponent<TMP_Text>();
        Check(level.color == GameUIElements.Cyan && level.text == "Lv." + xp.Level, "Result highlights level-ups in cyan after the EXP animation");
        var tiger = Enumerable.Range(0, manager.GetCompanionCount()).Select(manager.GetCompanion).First(c => c.name.Contains("Tiger"));
        var tigerStats = tiger.GetComponent<RobotRuntimeStats>();
        Check(!tiger.gameObject.activeInHierarchy && tigerStats.MaxHP > tiger.RobotData.MaxHP && tigerStats.CurrentHP == tigerStats.MaxHP,
            "Standby companion HP and maximum HP update immediately after its level-up");
        Check(ui.transform.Find("ExplorationHUD/BattleResult/Reward0/GainedExperience").GetComponent<TMP_Text>().text == "EXP+" + reward,
            "Result reports exactly the EXP awarded by this battle");
        Check(ui.transform.Find("ExplorationHUD/NextObjective").GetComponent<TMP_Text>().text == ui.ObjectiveTitle, "Original exploration objective returns after battle");
        Capture(".utmp/ui-result.png"); yield return .15f;
        CaptureGaugeSamples(ui, "result");
        yield return new Until(() => !ui.ResultVisible);
        Check(Time.unscaledTime - resultStarted >= 6.8f, "Result automatically disappears after seven seconds");
        Check(authoredViews.SequenceEqual(ViewObjects(ui)), "Menu, damage displays and battle results reuse the original UI objects");
        Object.Destroy(enemy); Object.Destroy(data);
        player.Heal(player.MaxHP);
        ui.SetObjective("保存した目的", "セーブした目的の詳細", "探索エリア");
        int savedXP = xp.Experience;
        Vector3 savedPosition = player.transform.position;
        ui.OpenMenu();
        Check(ui.SaveProgress() && File.Exists(GameUISave.Path) && GameUISave.TryRead(out var saved) && saved.player.experience == savedXP,
            "Save overwrites a real progress file containing the player's EXP");
        ui.SetObjective("上書きした目的", "上書きの詳細", "探索エリア");
        Check(ui.SaveProgress() && GameUISave.TryRead(out var overwritten) && overwritten.objective == "上書きした目的", "Second save replaces the existing save slot");
        RestoreAudioPreferences(ui.GetComponent<GameUIAudio>());
        ui.ReturnToTitle(); yield return .6f;
        Check(SceneManager.GetActiveScene().path == GameUISetup.TitleScene && Object.FindFirstObjectByType<GameUITitle>() != null && Time.timeScale == 1,
            "Return to title loads the authored title scene and releases the pause");
        Capture(".utmp/ui-title.png"); yield return .15f;
        var title = Object.FindFirstObjectByType<GameUITitle>();
        title.Activate(2);
        title.ChangeVolume(0);
        title.ChangeVolume(2);
        Check(title.transform.Find("Options/BGM/Meter").GetComponent<GameUIVolumeMeter>().Value == GameUIAudio.Music &&
            title.transform.Find("Options/SE/Meter").GetComponent<GameUIVolumeMeter>().Value == GameUIAudio.Effects,
            "Title options share the actual BGM and SE settings with the in-game menu");
        Capture(".utmp/ui-title-options.png"); yield return .12f;
        title.ActivateOption(2);
        Check(title.transform.Find("Main").gameObject.activeSelf, "Title options return to the four main actions");
        Check(GameUISave.Continue(), "Continue accepts the saved progress");
        yield return new Until(() => GameUIController.Instance != null && GameUISave.PendingLoad == null);
        yield return .15f;
        ClearWorld(); ui = GameUIController.Instance;
        Check(ui != null && ui.Player.GetComponent<ExperienceComponent>().Experience == savedXP && ui.ObjectiveTitle == "上書きした目的" &&
            Vector3.ProjectOnPlane(ui.Player.transform.position - savedPosition, Vector3.up).magnitude < .2f,
            "Continue restores the saved scene, position, EXP, and objective");
        File.WriteAllText(GameUISave.Path, "invalid save");
        Check(!GameUISave.TryRead(out _), "An invalid save is rejected without crashing or modifying it");
        ui.Player.TakeDamage(int.MaxValue);
        yield return .12f;
        Check(Time.timeScale == 0 && GameUIController.BlocksGameplayInput && ui.transform.Find("GameOver").gameObject.activeSelf,
            "Zero player HP immediately displays game over and blocks gameplay");
        Capture(".utmp/ui-gameover.png"); yield return .15f;
        // Emulate Inspector edits before Awake on an inactive copy; the user's scene file is untouched.
        ui.gameObject.SetActive(false);
        var probe = Object.Instantiate(ui.gameObject);
        probe.name = "AuthoredLayoutProbe";
        var frame = probe.transform.Find("ExplorationHUD/PlayerFrame").GetComponent<RectTransform>();
        Vector2 customPosition = frame.anchoredPosition + new Vector2(17, -9);
        Vector2 customSize = new Vector2(497, 129);
        frame.anchoredPosition = customPosition; frame.sizeDelta = customSize;
        frame.name = "CustomInspectorFrame";
        var frameImage = frame.GetComponent<Image>();
        Color customColor = new Color(.63f, .8f, .84f, 1);
        frameImage.color = customColor;
        var probeController = probe.GetComponent<GameUIController>();
        RectTransform[] probeViews = ViewObjects(probeController);
        probe.SetActive(true);
        yield return .15f;
        Check(frame != null && frame.anchoredPosition == customPosition && frame.sizeDelta == customSize &&
            frameImage.color == customColor && frame.name == "CustomInspectorFrame", "Inspector position, size, color and object name survive Awake and Start");
        Check(probeViews.SequenceEqual(ViewObjects(probeController)), "Awake and Start do not regenerate any authored UI objects");
        InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.East));
        yield return new Until(() => SceneManager.GetActiveScene().path == GameUISetup.TitleScene);
        InputSystem.QueueStateEvent(pad, new GamepadState());
        Check(Time.timeScale == 1, "Gamepad B returns from game over to title and releases pause");

        title = Object.FindFirstObjectByType<GameUITitle>();
        Check(!title.transform.Find("Main/TitleAction1").GetComponent<Button>().interactable, "Continue is disabled when the save is invalid");
        title.Activate(0);
        yield return new Until(() => GameUIController.Instance != null && SceneManager.GetActiveScene().path == GameUISetup.PlayerScenes[1]);
        yield return .25f;
        ClearWorld(); ui = GameUIController.Instance;
        Check(GameUISave.TryRead(out var newGame) && newGame.player.experience == 0, "New Game overwrites the old slot with initial progress");
        player = ui.Player;
        player.TakeDamage(player.MaxHP / 5);
        var standby = CompanionManager.Instance.GetCompanion(1).GetComponent<RobotRuntimeStats>();
        standby.RestoreHealth(0);
        int beforeRecovery = player.CurrentHP;
        float recoveryDeadline = (float)typeof(GameUIController).GetField("nextRecovery",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(ui);
        yield return new Until(() => Time.time >= recoveryDeadline - .3f);
        Check(player.CurrentHP == beforeRecovery && standby.CurrentHP == 0, "Neither player nor standby companion heals before the ten-second delay");
        yield return new Until(() => player.CurrentHP > beforeRecovery);
        Check(player.CurrentHP == beforeRecovery + player.MaxHP / 20 && standby.CurrentHP == standby.MaxHP / 20,
            "At ten seconds player and fallen standby companion recover five percent of maximum HP");
        yield return new Until(() => player.CurrentHP >= beforeRecovery + 2 * (player.MaxHP / 20));
        Check(Mathf.Abs(standby.CurrentHP - 2 * (standby.MaxHP / 20)) <= 1, "Recovery repeats after a one-second interval");

        var fight = Object.Instantiate(prefab, player.transform.position + Vector3.forward * 6, Quaternion.identity);
        fight.GetComponent<EnemyCombat>().enabled = false;
        fight.GetComponent<EnemyController>().DetectPlayer();
        yield return new Until(() => ui.InBattle);
        int checkpointHP = player.CurrentHP;
        Check(GameUISave.TryRead(out var checkpoint) && checkpoint.player.hp == checkpointHP, "Battle start saves the pre-hit player HP");
        yield return 1.2f;
        Check(player.CurrentHP == checkpointHP, "Recovery stops during battle");
        player.TakeDamage(int.MaxValue);
        yield return new Until(() => ui.transform.Find("GameOver").gameObject.activeSelf);
        Check(ui.transform.Find("GameOver/Retry").GetComponent<Button>().interactable, "Game Over offers Retry when a checkpoint exists");
        ui.transform.Find("GameOver/Retry").GetComponent<Button>().onClick.Invoke();
        yield return new Until(() => GameUIController.Instance != null && GameUIController.Instance != ui && GameUISave.PendingLoad == null);
        yield return .1f;
        ClearWorld(); ui = GameUIController.Instance;
        Check(ui.Player.CurrentHP == checkpointHP && Time.timeScale == 1, "Retry reloads the saved battle checkpoint and releases pause");

        foreach (var boss in Object.FindObjectsByType<BossEncounter>()) boss.RestoreCleared();
        var authoredReturn = new SerializedObject(ui).FindProperty("clearInteractionPoint").objectReferenceValue as Transform;
        var playerBody = ui.Player.GetComponent<Rigidbody>();
        playerBody.position = ui.Player.transform.position = authoredReturn.position;
        Physics.SyncTransforms();
        KeyState(new KeyboardState(Key.F)); yield return .1f;
        KeyState(new KeyboardState());
        Check(ui.GameCleared && ui.transform.Find("GameClear").gameObject.activeSelf && Time.timeScale == 0,
            "After the boss, inspecting the authored return point opens Game Clear");
        Check(GameUISave.TryRead(out var clearSave) && clearSave.gameCleared, "Completing the final event autosaves clear progress");
        Capture(".utmp/ui-gameclear.png"); yield return .1f;
        ui.transform.Find("GameClear/ReturnToTitle").GetComponent<Button>().onClick.Invoke();
        yield return new Until(() => SceneManager.GetActiveScene().path == GameUISetup.TitleScene);
    }
    private static void ClearWorld()
    {
        foreach (var area in Object.FindObjectsByType<StageArea>()) area.enabled = false;
        foreach (var area in Object.FindObjectsByType<BossEncounter>()) area.enabled = false;
        foreach (var group in Object.FindObjectsByType<EnemySpawnGroup>()) group.gameObject.SetActive(false);
        foreach (var enemy in Object.FindObjectsByType<EnemyController>()) enemy.gameObject.SetActive(false);
        var manager = CompanionManager.Instance;
        manager.enabled = false;
        for (int i = 0; i < manager.GetCompanionCount(); i++)
        {
            manager.GetCompanion(i).enabled = false;
            manager.GetCompanion(i).GetComponent<CompanionCombat>().enabled = false;
        }
    }
    private static void KeyState(KeyboardState state) => InputSystem.QueueStateEvent(keyboard, state);
    private static RectTransform[] ViewObjects(GameUIController ui) => ui.GetComponentsInChildren<RectTransform>(true)
        .Where(r => r.GetComponent<TMP_SubMeshUI>() == null).ToArray();
    private static void CaptureGaugeSamples(GameUIController ui, string screen)
    {
        var bars = ui.GetComponentsInChildren<GameUIBarAlignment>(true);
        Check(bars.Length >= 80 && bars.All(b => b.Fill.transform.parent == b.Frame.transform),
            "HP and EXP fills remain attached to their own frame: " + screen);
        var amounts = bars.Select(b => b.Fill.fillAmount).ToArray();
        var sprites = bars.Select(b => b.Frame.sprite).ToArray();
        try
        {
            foreach (float fraction in new[] { 0f, .5f, 1f })
            {
                foreach (var bar in bars)
                {
                    // Also exercise the different padding in selected/deployed artwork.
                    bar.Frame.sprite = fraction == 1f && bar.Layouts.Length > 1 ? bar.Layouts[1].frameSprite : bar.Layouts[0].frameSprite;
                    bar.Refresh(); bar.Fill.fillAmount = fraction;
                }
                Capture($".utmp/ui-gauge-{screen}-{Mathf.RoundToInt(fraction * 100)}.png");
            }
        }
        finally
        {
            for (int i = 0; i < bars.Length; i++)
            { bars[i].Frame.sprite = sprites[i]; bars[i].Refresh(); bars[i].Fill.fillAmount = amounts[i]; }
        }
    }
    private static void Capture(string path)
    {
        var owner = GameUIController.Instance != null ? GameUIController.Instance.GetComponent<Canvas>() : Object.FindFirstObjectByType<GameUITitle>().GetComponent<Canvas>();
        var camera = GameUIController.Instance != null ? GameUIController.Instance.Player.GetComponentInChildren<Camera>() : Camera.main;
        var mode = owner.renderMode;
        var previousCamera = owner.worldCamera;
        var previousTarget = camera.targetTexture;
        var previousActive = RenderTexture.active;
        float previousAspect = camera.aspect;
        var target = new RenderTexture(1920, 1080, 24);
        camera.targetTexture = target;
        camera.aspect = 1920f / 1080;
        owner.renderMode = RenderMode.ScreenSpaceCamera;
        owner.worldCamera = camera;
        owner.planeDistance = camera.nearClipPlane + 1f;
        Canvas.ForceUpdateCanvases();
        camera.Render();
        RenderTexture.active = target;
        var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); image.Apply();
        File.WriteAllBytes(path, image.EncodeToPNG());
        owner.renderMode = mode; owner.worldCamera = previousCamera;
        camera.targetTexture = previousTarget; camera.aspect = previousAspect;
        RenderTexture.active = previousActive;
        target.Release(); Object.Destroy(target); Object.Destroy(image);
        Canvas.ForceUpdateCanvases();
    }
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        results.Add("PASS " + message);
    }
    private static void StartInputs()
    {
        wasBackground = Application.runInBackground; Application.runInBackground = true;
        original = InputSystem.settings;
        if (!EditorUtility.IsPersistent(original)) original.hideFlags = HideFlags.HideAndDontSave;
        temporary = Object.Instantiate(original); temporary.hideFlags = HideFlags.HideAndDontSave;
        temporary.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        temporary.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings = temporary;
        foreach (var device in InputSystem.devices) if (device.enabled) paused.Add(device);
        foreach (var device in paused) InputSystem.DisableDevice(device);
        keyboard = InputSystem.AddDevice<Keyboard>(); pad = InputSystem.AddDevice<Gamepad>(); mouse = InputSystem.AddDevice<Mouse>();
        musicExisted = PlayerPrefs.HasKey("GameUI.Music"); effectsExisted = PlayerPrefs.HasKey("GameUI.Effects");
        musicBefore = PlayerPrefs.GetFloat("GameUI.Music", 1); effectsBefore = PlayerPrefs.GetFloat("GameUI.Effects", 1);
    }
    private static void RestoreAudioPreferences(GameUIAudio audio)
    {
        audio.SetVolume(true, musicBefore); audio.SetVolume(false, effectsBefore);
        if (!musicExisted) PlayerPrefs.DeleteKey("GameUI.Music");
        if (!effectsExisted) PlayerPrefs.DeleteKey("GameUI.Effects");
        PlayerPrefs.Save();
    }
    private static void Finish(Exception error)
    {
        EditorApplication.update -= Tick; Application.logMessageReceived -= Log;
        SessionState.SetBool(RunKey, false);
        Time.timeScale = 1;
        if (original != null) InputSystem.settings = original;
        if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
        if (pad != null && pad.added) InputSystem.RemoveDevice(pad);
        if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
        foreach (var device in paused) if (device.added) InputSystem.EnableDevice(device);
        paused.Clear(); Application.runInBackground = wasBackground;
        if (temporary != null) Object.Destroy(temporary);
        if (GameUIController.Instance != null) RestoreAudioPreferences(GameUIController.Instance.GetComponent<GameUIAudio>());
        GameUISave.TestPath = null;
        Directory.CreateDirectory(".utmp");
        if (error != null) results.Add("FAIL " + error);
        File.WriteAllLines(".utmp/ui-validation.txt", results);
        if (error == null) Debug.Log("GAME_UI_VALIDATION_PASSED: " + results.Count + " checks");
        else Debug.LogError("GAME_UI_VALIDATION_FAILED: " + error);
        if (Application.isBatchMode) EditorApplication.delayCall += () => EditorApplication.Exit(error == null ? 0 : 1);
        else EditorApplication.isPlaying = false;
    }
}
