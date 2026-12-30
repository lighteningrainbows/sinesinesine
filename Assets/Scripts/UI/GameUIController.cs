using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.UI;
using static GameUIElements;

[DefaultExecutionOrder(400)]
public class GameUIController : MonoBehaviour
{
    public static GameUIController Instance { get; private set; }
    public static bool SuppressModalScreensForValidation;
    private static int blockedThroughFrame;
    public static bool BlocksGameplayInput => (Instance != null && (Instance.MenuOpen || Instance.gameOver || Instance.GameCleared)) || Time.frameCount <= blockedThroughFrame;
    [SerializeField] private GameUITheme theme;
    [SerializeField] private PlayerHealth player;
    [SerializeField] private string objectiveTitle = "強敵エリアを調べる";
    [SerializeField, TextArea] private string objectiveDetail = "周辺を探索し、強敵ロボットのいるエリアへ向かう。";
    [SerializeField] private string location = "探索エリア";
    public PlayerHealth Player => player;
    public string ObjectiveTitle => objectiveTitle;
    public string ObjectiveDetail => objectiveDetail;
    public string Location => location;
    public bool InBattle { get; private set; }
    public bool MenuOpen { get; private set; }
    public bool GameCleared { get; private set; }
    public bool ResultVisible => resultRoot != null && resultRoot.gameObject.activeSelf;
    public int SelectedTab => tab;
    public int SelectedDetail => detail;
    public RenderTexture MapTexture => mapTexture;
    public float PlayerHPFraction => hpFill.fillAmount;
    public int VisibleCompanionCount => owned.Count;
    private bool gameOver, detailsFocus, showCharacter;
    private float previousScale = 1f, resultUntil, resultStarted, nextScan, nextNavigation;
    private BossEncounter[] areas;
    private CursorLockMode previousLock;
    private bool previousCursor;
    private int tab, detail;
    [Header("Scene UI references")]
    [SerializeField] private RectTransform hudRoot, menuRoot, resultRoot, gameOverRoot, statusRoot, purposeRoot, mapRoot, optionsRoot;
    [SerializeField] private Image hpFill, stateImage, purposeImage, menuMapArrow, miniArrow;
    [SerializeField] private TMP_Text hpNumber, locationText, purposeText, purposeDetail, hint, menuHeading, statusDetail;
    [SerializeField] private RawImage miniMap, menuMap;
    [SerializeField] private Camera mapCamera;
    [SerializeField] private RenderTexture mapTexture;
    private UnityEngine.Random.State mapRandomState;
    [SerializeField] private GameUIAudio audioSettings;
    [SerializeField] private GameUIWorldMarkers markers;
    [SerializeField] private TMP_Text saveFeedback;
    private Coroutine feedbackRoutine;
    private readonly List<CompanionController> owned = new List<CompanionController>();
    [SerializeField] private List<Row> companionRows = new List<Row>(), statusRows = new List<Row>(), resultRows = new List<Row>();
    [SerializeField] private List<Button> tabs = new List<Button>(), options = new List<Button>();
    private readonly HashSet<EnemyHealth> participants = new HashSet<EnemyHealth>();
    private readonly List<Reward> rewards = new List<Reward>();
    [SerializeField, HideInInspector] private List<TMP_Text> volumeLabels = new List<TMP_Text>();
    [SerializeField] private List<GameUIVolumeMeter> volumeMeters = new List<GameUIVolumeMeter>();
    [SerializeField] private GameUIEquipmentPanel equipmentPanel;
    [SerializeField] private TMP_Text equipmentResult;
    [SerializeField] private GameUIEndingScreen gameOverScreen, clearScreen;
    [SerializeField] private Transform clearInteractionPoint;
    [SerializeField] private TMP_Text clearPrompt;
    private float nextRecovery;
    private int equipmentBattleStart;
    public GameUIEquipmentPanel EquipmentPanel => equipmentPanel;
    [Serializable]
    private class Row { public GameObject actor; public RectTransform root; public Image frame, fill, portrait, badge; public TMP_Text number, name, level, gain; public GameObject portraitBacking, faceLabelCover; }
    private class Reward { public GameObject actor; public int before, level; }

    private void Awake()
    {
        Instance = this;
        areas = FindObjectsByType<BossEncounter>();
        blockedThroughFrame = -1;
        // All controls, pools, camera and texture references are authored in the scene.
        markers.Initialize();
        if (!mapTexture.IsCreated()) mapTexture.Create();
        BattleSystem.DamageApplying += OnDamage;
        RenderPipelineManager.beginCameraRendering += BeginMapRendering;
        RenderPipelineManager.endCameraRendering += EndMapRendering;
    }
    private void Start()
    {
        RefreshOwned();
        bool loading = GameUISave.PendingLoad != null;
        GameUISave.Restore(this);
        nextRecovery = Time.time + 10;
        if (!loading) GameUISave.Autosave(this);
        RefreshHUD();
    }
    private Sprite S(string name) => theme.Get(name);
    #if UNITY_EDITOR
    private TMP_Text Label(Transform p, string n, string text, float x, float y, float w, float h, float size = 24) => Text(p, n, text, theme, x, y, w, h, size);
    public void BakeLayout()
    {
        if (Application.isPlaying) throw new InvalidOperationException("UI layout can only be baked outside Play Mode.");
        while (transform.childCount > 0) DestroyImmediate(transform.GetChild(0).gameObject);
        companionRows.Clear(); statusRows.Clear(); resultRows.Clear(); tabs.Clear(); options.Clear(); volumeLabels.Clear();
        audioSettings = GetComponent<GameUIAudio>() ?? gameObject.AddComponent<GameUIAudio>();
        markers = GetComponent<GameUIWorldMarkers>() ?? gameObject.AddComponent<GameUIWorldMarkers>();
        hudRoot = Rect(transform, "ExplorationHUD", 0, 0, 1920, 1080);
        Image(hudRoot, "PlayerFrame", S("PlayerHPBar1"), 28, 22, 520, 126);
        Portrait(hudRoot, player.gameObject, 64, 53, 64);
        hpFill = Fill(hudRoot, "PlayerHPFill", S("PlayerHPBar2"), 154, 95, 367, 24);
        hpNumber = Label(hudRoot, "PlayerHPNumber", "", 280, 48, 230, 42, 28);
        hpNumber.alignment = TextAlignmentOptions.Right;
        stateImage = Image(hudRoot, "ExplorationOrBattle", S("SearchingUI"), 548, 75, 148, 56);
        Image(hudRoot, "LocationFrame", S("Here"), 1492, 24, 394, 55);
        locationText = Label(hudRoot, "Location", location, 1540, 32, 315, 35, 24);
        Image(hudRoot, "MiniMapFrame", S("MiniMap"), 1494, 82, 392, 292);
        miniMap = Rect(hudRoot, "LiveMiniMap", 1500, 88, 380, 280).gameObject.AddComponent<RawImage>();
        miniMap.raycastTarget = false;
        miniArrow = Image(hudRoot, "PlayerMapMarker", S("MapPlayer"), 1677, 211, 25, 36);
        miniArrow.rectTransform.pivot = new Vector2(.5f, .5f);
        purposeImage = Image(hudRoot, "NextObjectiveFrame", S("NextPurpose"), 1485, 388, 410, 90);
        purposeText = Label(hudRoot, "NextObjective", objectiveTitle, 1533, 432, 345, 34, 22);
        Label(hudRoot, "MenuHint", "Esc / Tab / START  メニュー", 1480, 1028, 420, 32, 19);
        Image(hudRoot, "CompanionLine", S("LeftBar"), 43, 173, 6, 345);
        resultRoot = Rect(hudRoot, "BattleResult", 1483, 490, 410, 520);
        Image(resultRoot, "ResultFrame", S("Result_Back"), 0, 0, 410, 520);
        Label(resultRoot, "Equipment", "なし", 30, 410, 340, 44, 24);
        resultRoot.gameObject.SetActive(false);

        menuRoot = Rect(transform, "PauseMenu", 0, 0, 1920, 1080);
        Image(menuRoot, "Shade", null, 0, 0, 1920, 1080, new Color(0, 0, 0, .78f)).raycastTarget = true;
        Image(menuRoot, "MenuHeaderFrame", S("Here"), 40, 40, 565, 100);
        Label(menuRoot, "MenuTitle", "メニュー", 110, 57, 440, 65, 44);
        Image(menuRoot, "DetailsFrame", S("Detalis_Back"), 690, 35, 1180, 940);
        menuHeading = Label(menuRoot, "DetailsHeading", "ステータス", 770, 72, 950, 70, 42);
        string[] keys = { "Status", "Purpose", "Map", "Option" };
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            Button b = Button(menuRoot, "Tab" + keys[i], S(keys[i] + "1"), 65, 235 + i * 126, 520, 93, () => { SelectTab(index); Confirm(); });
            b.gameObject.AddComponent<GameUIHover>().entered = () => SelectTab(index);
            tabs.Add(b);
        }
        statusRoot = Rect(menuRoot, "StatusPage", 750, 170, 1060, 770);
        statusDetail = Label(statusRoot, "CharacterDetails", "", 65, 50, 935, 620, 32);
        statusDetail.textWrappingMode = TextWrappingModes.Normal;
        statusDetail.gameObject.SetActive(false);
        purposeRoot = Rect(menuRoot, "ObjectivePage", 765, 185, 1040, 730);
        Label(purposeRoot, "ObjectiveHeading", "現在の目的", 10, 0, 990, 60, 34).color = new Color32(221, 184, 69, 255);
        purposeDetail = Label(purposeRoot, "ObjectiveDescription", "", 10, 80, 970, 270, 30);
        purposeDetail.textWrappingMode = TextWrappingModes.Normal;
        // No story illustration was supplied; show the live destination map instead of the sample's placeholder word.
        var objectiveMap = Rect(purposeRoot, "DestinationMap", 10, 385, 970, 320).gameObject.AddComponent<RawImage>();
        objectiveMap.raycastTarget = false;
        mapRoot = Rect(menuRoot, "MapPage", 770, 174, 1040, 745);
        Image(mapRoot, "MapFrame", S("MapImage"), 0, 0, 1040, 745);
        menuMap = Rect(mapRoot, "LiveAreaMap", 10, 10, 1020, 725).gameObject.AddComponent<RawImage>();
        menuMap.raycastTarget = false;
        menuMapArrow = Image(mapRoot, "PlayerMapMarker", S("MapPlayer"), 510, 360, 36, 54);
        menuMapArrow.rectTransform.pivot = new Vector2(.5f, .5f);
        optionsRoot = Rect(menuRoot, "OptionsPage", 765, 210, 1040, 650);
        string[] optionKeys = { "bgm", "SE", "Save", "Title" };
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            var b = Button(optionsRoot, "Option" + optionKeys[i], S(optionKeys[i] + "1"), 0, i * 140, 1040, 86, () => { detail = index; detailsFocus = true; Confirm(); });
            b.gameObject.AddComponent<GameUIHover>().entered = () => { detail = index; detailsFocus = true; Highlight(); };
            options.Add(b);
            if (i < 2)
            {
                Button(optionsRoot, "VolumeDown" + i, null, 465, i * 140, 90, 86, () => AdjustVolume(index, -.05f)).image.color = Color.clear;
                Button(optionsRoot, "VolumeUp" + i, null, 905, i * 140, 105, 86, () => AdjustVolume(index, .05f)).image.color = Color.clear;
            }
        }
        Image(menuRoot, "Footer", null, 0, 990, 1920, 90, Dark);
        hint = Label(menuRoot, "MenuDescription", "", 58, 1005, 1810, 60, 25);
        menuRoot.gameObject.SetActive(false);

        gameOverRoot = Rect(transform, "GameOver", 0, 0, 1920, 1080);
        Image(gameOverRoot, "GameOverShade", null, 0, 0, 1920, 1080, new Color(0, 0, 0, .88f)).raycastTarget = true;
        Label(gameOverRoot, "GameOverTitle", "GAME OVER", 650, 290, 650, 100, 70);
        var retry = Button(gameOverRoot, "Retry", S("Status1"), 650, 480, 620, 100, Retry);
        Image(retry.transform, "Cover", null, 115, 13, 360, 70, Dark);
        Label(retry.transform, "RetryLabel", "やり直す", 165, 25, 370, 60, 32);
        var title = Button(gameOverRoot, "ReturnToTitle", S("Title1"), 650, 620, 620, 70, ReturnToTitle);
        gameOverRoot.gameObject.SetActive(false);

        mapTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<RenderTexture>("Assets/UI/LiveStageMap.renderTexture");
        if (mapTexture == null)
        {
            mapTexture = new RenderTexture(768, 576, 16) { name = "LiveStageMap" };
            UnityEditor.AssetDatabase.CreateAsset(mapTexture, "Assets/UI/LiveStageMap.renderTexture");
        }
        var cameraObject = new GameObject("LiveMapCamera");
        cameraObject.transform.SetParent(transform, false);
        mapCamera = cameraObject.AddComponent<Camera>();
        mapCamera.orthographic = true;
        mapCamera.orthographicSize = 28f;
        mapCamera.nearClipPlane = .1f;
        mapCamera.farClipPlane = 250f;
        mapCamera.clearFlags = CameraClearFlags.SolidColor;
        mapCamera.backgroundColor = Dark;
        mapCamera.cullingMask = ~(1 << LayerMask.NameToLayer("UI"));
        mapCamera.targetTexture = mapTexture;
        miniMap.texture = menuMap.texture = objectiveMap.texture = mapTexture;
        saveFeedback = Label(menuRoot, "SaveFeedback", "", 755, 900, 1020, 60, 26);
        saveFeedback.gameObject.SetActive(false);
        BakeRows();
        for (int i = 0; i < tabs.Count; i++) GameUIButtonAction.Bake(tabs[i], this, null, GameUIButtonAction.ActionKind.Tab, i);
        for (int i = 0; i < options.Count; i++)
        {
            GameUIButtonAction.Bake(options[i], this, null, GameUIButtonAction.ActionKind.Option, i);
            if (i < 2)
            {
                GameUIButtonAction.Bake(optionsRoot.Find("VolumeDown" + i).GetComponent<Button>(), this, null, GameUIButtonAction.ActionKind.VolumeDown, i);
                GameUIButtonAction.Bake(optionsRoot.Find("VolumeUp" + i).GetComponent<Button>(), this, null, GameUIButtonAction.ActionKind.VolumeUp, i);
            }
        }
        GameUIButtonAction.Bake(retry, this, null, GameUIButtonAction.ActionKind.Retry);
        GameUIButtonAction.Bake(title, this, null, GameUIButtonAction.ActionKind.Title);
        BakeVolumeMeters();
        markers.BakeLayout(theme, player, GetComponent<Canvas>());
        statusRoot.gameObject.SetActive(true);
        purposeRoot.gameObject.SetActive(false);
        mapRoot.gameObject.SetActive(false);
        optionsRoot.gameObject.SetActive(false);
        mapCamera.transform.SetPositionAndRotation(player.transform.position + Vector3.up * 100, Quaternion.Euler(90, 0, 0));
        hint.text = "キャラクターの情報を確認できます     ↑↓ 選択   Enter / A 決定   Esc / B 戻る";
        UnityEditor.EditorUtility.SetDirty(this);
    }
    private void Portrait(Transform parent, GameObject actor, float x, float y, float size)
    {
        Image(parent, "PortraitBacking", null, x - 2, y - 2, size + 4, size + 4, Dark);
        Image(parent, "Portrait", theme.Portrait(actor), x, y, size, size).preserveAspect = true;
    }
    public void BakeVolumeMeters()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Author volume images outside Play Mode.");
        foreach (var label in volumeLabels) if (label != null) DestroyImmediate(label.gameObject);
        volumeLabels.Clear();
        const string folder = "Assets/UI/Provided/オプションUI/オプション/";
        var filled = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(folder + "Gauge1.png");
        var empty = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(folder + "Gauge2.png");
        if (filled == null || empty == null) throw new InvalidOperationException("Import both supplied gauge images as sprites first.");
        var authored = new List<GameUIVolumeMeter>();
        for (int i = 0; i < 2; i++)
        {
            var meter = i < volumeMeters.Count ? volumeMeters[i] : null;
            if (meter == null)
            {
                var root = Rect(optionsRoot, "VolumeMeter" + i, 605, i * 140 + 25, 284, 34);
                meter = root.gameObject.AddComponent<GameUIVolumeMeter>();
                var cells = new Image[9];
                for (int cell = 0; cell < cells.Length; cell++)
                    cells[cell] = Image(root, "Cell" + cell, filled, cell * 30, 0, 44, 34);
                meter.Configure(filled, empty, cells);
            }
            authored.Add(meter);
            foreach (string prefix in new[] { "VolumeDown", "VolumeUp" })
            {
                var hitArea = optionsRoot.Find(prefix + i).GetComponent<Image>();
                hitArea.raycastTarget = true;
                hitArea.canvasRenderer.cullTransparentMesh = false;
            }
        }
        volumeMeters = authored;
        UnityEditor.EditorUtility.SetDirty(this);
    }
    private Row MakeRow(Transform parent, string key, float y, float w, float h, GameObject actor, bool result = false)
    {
        var row = new Row { root = Rect(parent, key, 0, y, w, h) };
        row.frame = Image(row.root, "Frame", S(result ? "Result_Experience" : key.StartsWith("Companion") ? "RobotHPBar" : "CharaStatus1"), 0, 0, w, h);
        bool small = key.StartsWith("Companion");
        if (small)
        {
            Image(row.root, "FaceLabelCover", null, 27, 5, 109, 64, Dark);
            Portrait(row.root, actor, 28, 10, 52);
            row.number = Label(row.root, "HPNumber", "", 187, 19, 108, 25, 19);
            row.name = Label(row.root, "Name", NameOf(actor), 86, 24, 54, 27, 17);
            row.fill = Fill(row.root, "HPFill", S("RobotHPBar4"), 133, 48, 153, 11);
            row.badge = Image(row.root, "Deployed", S("Going"), 306, 22, 92, 39);
        }
        else if (result)
        {
            Image(row.root, "FaceLabelCover", null, 5, 3, 61, 35, Dark);
            Portrait(row.root, actor, 15, 4, 32);
            row.level = Label(row.root, "Level", "", 65, 5, 87, 27, 21);
            row.gain = Label(row.root, "GainedExperience", "", 173, 1, 120, 22, 16);
            row.number = Label(row.root, "Experience", "", 290, 1, 100, 20, 14);
            row.number.alignment = TextAlignmentOptions.Right;
            row.fill = Fill(row.root, "ExperienceFill", S("Result_Experience2"), 174, 24, 214, 15);
        }
        else
        {
            Image(row.root, "PortraitCover", null, 64, 14, 270, h - 28, Dark);
            Portrait(row.root, actor, 88, 17, 85);
            row.name = Label(row.root, "CharacterName", NameOf(actor), 188, 43, 148, 52, 27);
            row.level = Label(row.root, "Level", "", 410, 17, 220, 40, 32);
            row.number = Label(row.root, "Experience", "", 735, 25, 275, 35, 24);
            row.fill = Fill(row.root, "ExperienceFill", S("ExperienceBar"), 406, 76, 585, 36);
            var button = row.root.gameObject.AddComponent<Button>();
            button.targetGraphic = row.frame;
            row.frame.raycastTarget = true;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            int index = statusRows.Count;
            button.onClick.AddListener(() => { detail = index; detailsFocus = true; Confirm(); });
            row.root.gameObject.AddComponent<GameUIHover>().entered = () => { detail = index; detailsFocus = true; Highlight(); };
        }
        row.actor = actor;
        row.portrait = row.root.Find("Portrait").GetComponent<Image>();
        row.portraitBacking = row.root.Find("PortraitBacking").gameObject;
        row.faceLabelCover = row.root.Find("FaceLabelCover")?.gameObject;
        return row;
    }
    private void BakeRows()
    {
        var manager = FindAnyObjectByType<CompanionManager>();
        var roster = Enumerable.Range(0, manager.GetCompanionCount()).Select(manager.GetCompanion).Where(c => c != null).OrderBy(RosterOrder).ToArray();
        for (int i = 0; i < 5; i++)
        {
            GameObject actor = i < roster.Length ? roster[i].gameObject : player.gameObject;
            var row = MakeRow(hudRoot, "Companion" + i, 178 + i * 86, 310, 74, actor);
            row.root.anchoredPosition += Vector2.right * 55;
            row.root.gameObject.SetActive(i < roster.Length);
            companionRows.Add(row);
        }
        var actors = new[] { player.gameObject }.Concat(roster.Select(c => c.gameObject)).ToArray();
        for (int i = 0; i < 6; i++)
        {
            GameObject actor = i < actors.Length ? actors[i] : player.gameObject;
            var row = MakeRow(statusRoot, "Character" + i, i * 140, 1040, 125, actor);
            row.root.gameObject.SetActive(i < actors.Length);
            GameUIButtonAction.Bake(row.root.GetComponent<Button>(), this, null, GameUIButtonAction.ActionKind.Character, i);
            statusRows.Add(row);
            row = MakeRow(resultRoot, "Reward" + i, 57 + i * 58, 398, 42, actor, true);
            row.root.gameObject.SetActive(i < actors.Length);
            resultRows.Add(row);
        }
        resultRoot.SetAsLastSibling();
        // Show authored HP/EXP text in Edit Mode, too.
        foreach (var row in companionRows.Take(roster.Length))
        {
            var actor = row.actor.GetComponent<CompanionController>();
            row.number.text = $"{actor.RobotData.MaxHP}/{actor.RobotData.MaxHP}";
            row.fill.fillAmount = 1f;
        }
        hpNumber.text = $"{player.MaxHP}/{player.MaxHP}";
        foreach (var row in statusRows) { row.level.text = "Lv.1"; UpdateExperience(row, row.actor.GetComponent<ExperienceComponent>()); }
    }
    #endif
    public static string NameOf(GameObject actor)
    {
        if (actor.GetComponent<PlayerHealth>() != null) return "主人公";
        var c = actor.GetComponent<CompanionController>();
        string name = c != null && c.RobotData != null ? c.RobotData.RobotName : actor.name.Replace("(Clone)", "");
        return name == "Tiger" ? "とら" : name == "Bird" ? "とり" : name == "Crab" ? "かに" : name == "Mole" ? "もぐら" : name;
    }
    private void RefreshOwned()
    {
        var manager = CompanionManager.Instance;
        if (manager == null) return;
        var roster = Enumerable.Range(0, manager.GetCompanionCount()).Select(manager.GetCompanion)
            .Where(c => c != null).OrderBy(RosterOrder).Take(companionRows.Count).ToArray();
        bool unchanged = owned.SequenceEqual(roster);
        if (unchanged) return;
        owned.Clear(); owned.AddRange(roster);
        for (int i = 0; i < companionRows.Count; i++)
        {
            companionRows[i].root.gameObject.SetActive(i < owned.Count);
            if (i < owned.Count)
            {
                owned[i].GetComponent<RobotRuntimeStats>()?.EnsureInitialized();
                BindActor(companionRows[i], owned[i].gameObject);
            }
        }
        var actors = Actors().ToArray();
        for (int i = 0; i < statusRows.Count; i++)
        {
            statusRows[i].root.gameObject.SetActive(i < actors.Length);
            resultRows[i].root.gameObject.SetActive(i < actors.Length);
            if (i >= actors.Length) continue;
            BindActor(statusRows[i], actors[i]); BindActor(resultRows[i], actors[i]);
        }
    }
    private void BindActor(Row row, GameObject actor)
    {
        if (row.actor == actor) return;
        row.actor = actor;
        row.portrait.sprite = theme.Portrait(actor);
        if (row.name != null) row.name.text = NameOf(actor);
    }
    private int RosterOrder(CompanionController c)
    {
        string n = c.name.ToLowerInvariant();
        return n.Contains("tiger") ? 0 : n.Contains("bird") || n.Contains("bat") ? 1 : n.Contains("crab") ? 2 : n.Contains("platypus") ? 3 : 4;
    }
    private void Update()
    {
        if (player == null) return;
        if (!SuppressModalScreensForValidation && player.CurrentHP <= 0 && !gameOver && !GameCleared) OpenGameOver();
        HandleInput();
        if (gameOver || GameCleared) return;
        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + .1f;
            RefreshOwned();
            RefreshBattle();
        }
        RecoverOutsideBattle();
        RefreshHUD();
        UpdateClearInteraction();
        if (ResultVisible && Time.time >= resultUntil) resultRoot.gameObject.SetActive(false);
        if (ResultVisible) AnimateResult();
        if (MenuOpen) RefreshMenu();
    }

    private void RecoverOutsideBattle()
    {
        if (InBattle || MenuOpen || player.CurrentHP <= 0 || Time.time < nextRecovery) return;
        nextRecovery = Time.time + 1;
        if (player.CurrentHP < player.MaxHP) player.Heal(Mathf.Max(1, player.MaxHP / 20));
        var roster = CompanionManager.Instance;
        if (roster == null) return;
        for (int i = 0; i < roster.GetCompanionCount(); i++)
        {
            var robot = roster.GetCompanion(i)?.GetComponent<RobotRuntimeStats>();
            if (robot == null) continue;
            robot.EnsureInitialized();
            if (robot.CurrentHP < robot.MaxHP)
                robot.RestoreHealth(Mathf.Min(robot.MaxHP, robot.CurrentHP + Mathf.Max(1, robot.MaxHP / 20)));
        }
    }

    private static void UpdateHPFill(Image fill, int current, int maximum)
    {
        float fraction = maximum > 0 ? (float)current / maximum : 0;
        if (fraction <= fill.fillAmount) fill.fillAmount = fraction;
        else fill.fillAmount = Mathf.MoveTowards(fill.fillAmount, fraction, Time.deltaTime * .27f);
    }
    private void LateUpdate()
    {
        if (mapCamera == null || player == null) return;
        mapCamera.transform.SetPositionAndRotation(player.transform.position + Vector3.up * 100f, Quaternion.Euler(90, 0, 0));
        mapCamera.orthographicSize = MenuOpen && (tab == 1 || tab == 2) ? 65f : 28f;
        Quaternion arrow = Quaternion.Euler(0, 0, -player.transform.eulerAngles.y);
        miniArrow.rectTransform.localRotation = menuMapArrow.rectTransform.localRotation = arrow;
    }
    private void BeginMapRendering(ScriptableRenderContext context, Camera camera)
    {
        // URP SSAO samples Unity's global random stream. An extra UI camera must
        // not change enemy attack or spawn rolls just by rendering a minimap.
        if (camera == mapCamera) mapRandomState = UnityEngine.Random.state;
    }
    private void EndMapRendering(ScriptableRenderContext context, Camera camera)
    {
        if (camera == mapCamera) UnityEngine.Random.state = mapRandomState;
    }
    private void RefreshHUD()
    {
        hpNumber.text = $"{player.CurrentHP}/{player.MaxHP}";
        UpdateHPFill(hpFill, player.CurrentHP, player.MaxHP);
        stateImage.sprite = S(InBattle ? "BattleUI" : "SearchingUI");
        purposeImage.sprite = S(InBattle ? "Elimination" : "NextPurpose");
        purposeText.text = InBattle ? "" : objectiveTitle;
        var boss = areas.FirstOrDefault(b => b != null && b.IsInsideArea(player.transform.position));
        if (objectiveTitle == "強敵エリアを調べる" && areas.Any(b => b != null && b.IsCleared))
            SetObjective("帰還地点へ戻る", "強敵ロボットを排除した。出発地点へ戻って、帰還地点を調べよう。");
        locationText.text = boss != null ? "強敵ロボットエリア" : location;
        for (int i = 0; i < owned.Count; i++)
        {
            var stats = owned[i].GetComponent<RobotRuntimeStats>();
            stats?.EnsureInitialized();
            var r = companionRows[i];
            bool dead = stats != null && stats.CurrentHP <= 0;
            bool active = !dead && CompanionManager.Instance.ActiveCompanion == owned[i];
            r.frame.sprite = S(dead ? "RobotHPBar3" : active ? "RobotHPBar2" : "RobotHPBar");
            r.number.text = stats != null ? $"{stats.CurrentHP}/{stats.MaxHP}" : "";
            UpdateHPFill(r.fill, stats?.CurrentHP ?? 0, stats?.MaxHP ?? 0);
            r.badge.gameObject.SetActive(active);
            r.portrait.gameObject.SetActive(!dead);
            r.portraitBacking.SetActive(!dead);
            r.faceLabelCover.SetActive(!dead);
            r.name.gameObject.SetActive(!dead);
        }
    }
    private IEnumerable<GameObject> Actors() => new[] { player.gameObject }.Concat(owned.Where(c => c != null).Select(c => c.gameObject));
    private void BeginBattle()
    {
        if (InBattle || gameOver || GameCleared) return;
        GameUISave.Autosave(this);
        RefreshOwned();
        rewards.Clear(); participants.Clear();
        foreach (var actor in Actors())
        {
            var xp = actor.GetComponent<ExperienceComponent>();
            rewards.Add(new Reward { actor = actor, before = xp != null ? xp.Experience : 0, level = xp != null ? xp.Level : 1 });
        }
        InBattle = true;
        // 戦闘開始時の入手番号を覚え、この戦闘中に手に入れた装備だけを結果へ出す。
        equipmentBattleStart = EquipmentSystem.Instance != null ? EquipmentSystem.Instance.DropSerial : 0;
        resultRoot.gameObject.SetActive(false);
        GameManager.Instance?.ChangeState(GameState.Battle);
    }
    private void OnDamage(GameObject attacker, GameObject target, int amount, TypeRelation relation)
    {
        if (amount <= 0) return;
        var health = target.GetComponent<EnemyHealth>();
        bool incoming = attacker.GetComponentInParent<EnemyController>() != null;
        if (health == null && !incoming) return;
        BeginBattle();
        if (health != null) participants.Add(health);
        var enemy = attacker.GetComponentInParent<EnemyHealth>();
        if (enemy != null) participants.Add(enemy);
    }
    private void RefreshBattle()
    {
        if (gameOver) return;
        var alerted = FindObjectsByType<EnemyController>().Where(e => e.enabled && e.HasDetectedPlayer).ToArray();
        if (alerted.Length > 0) BeginBattle();
        foreach (var enemy in alerted)
        {
            var h = enemy.GetComponent<EnemyHealth>();
            if (h != null) participants.Add(h);
        }
        if (!InBattle) return;
        bool defeated = participants.Count > 0 && participants.All(h => h == null || h.CurrentHP <= 0);
        if (defeated)
        {
            InBattle = false;
            ShowResult();
            nextRecovery = Time.time + 10;
            GameUISave.Autosave(this);
            GameManager.Instance?.ChangeState(MenuOpen ? GameState.Pause : GameState.Exploration);
        }
        else if (alerted.Length == 0 && !participants.Any(h => h != null && h.gameObject.activeInHierarchy && h.GetComponent<EnemyController>()?.HasDetectedPlayer == true))
        {
            InBattle = false;
            rewards.Clear(); participants.Clear();
            nextRecovery = Time.time + 10;
            GameUISave.Autosave(this);
            GameManager.Instance?.ChangeState(MenuOpen ? GameState.Pause : GameState.Exploration);
        }
    }
    private void ShowResult()
    {
        resultUntil = Time.time + 7f;
        resultStarted = Time.time;
        resultRoot.gameObject.SetActive(true);
        if (equipmentResult != null)
        {
            var system = EquipmentSystem.Instance;
            // 同じ装備は件数をまとめ、表示しきれない分も所持品にはすべて残す。
            var acquired = system != null ? system.DropsAfter(equipmentBattleStart).ToArray() : Array.Empty<EquipmentSystem.Drop>();
            var groups = acquired.GroupBy(d => d.item.Id).ToArray();
            equipmentResult.text = groups.Length == 0 ? "装備：なし" : string.Join("\n", groups.Take(3)
                .Select(g => g.First().item.DisplayName(system.LootTable) + (g.Count() > 1 ? " ×" + g.Count() : ""))) +
                (groups.Length > 3 ? $"\nほか {groups.Skip(3).Sum(g => g.Count())}個（所持品で確認）" : "");
        }
        var actors = Actors().ToArray();
        for (int i = 0; i < actors.Length && i < resultRows.Count; i++)
        {
            var xp = actors[i].GetComponent<ExperienceComponent>();
            Reward reward = rewards.FirstOrDefault(r => r.actor == actors[i]);
            Row row = resultRows[i];
            int gain = Mathf.Max(0, (xp != null ? xp.Experience : 0) - (reward != null ? reward.before : 0));
            row.gain.text = "EXP+" + gain;
            row.level.text = "Lv." + (xp != null ? xp.Level : 1);
            row.level.color = xp != null && reward != null && xp.Level > reward.level ? Cyan : Color.white;
            UpdateExperience(row, xp);
        }
    }
    private void AnimateResult()
    {
        float progress = Mathf.SmoothStep(0, 1, Mathf.Clamp01((Time.time - resultStarted) / 1.1f));
        var actors = Actors().ToArray();
        for (int i = 0; i < actors.Length && i < resultRows.Count; i++)
        {
            var xp = actors[i].GetComponent<ExperienceComponent>();
            var reward = rewards.FirstOrDefault(r => r.actor == actors[i]);
            int current = xp != null ? xp.Experience : 0;
            int animated = Mathf.RoundToInt(Mathf.Lerp(reward != null ? reward.before : current, current, progress));
            UpdateExperience(resultRows[i], xp, animated);
        }
    }
    private static void UpdateExperience(Row row, ExperienceComponent xp, int? displayed = null)
    {
        int current = displayed ?? (xp != null ? xp.Experience : 0);
        int level = displayed.HasValue && xp != null && xp.LevelData != null ?
            xp.LevelData.Levels.Where(l => l != null && l.requiredExperience <= current).Select(l => l.level).DefaultIfEmpty(1).Max() : xp != null ? xp.Level : 1;
        if (displayed.HasValue) row.level.text = "Lv." + level;
        var previous = xp != null && xp.LevelData != null ? xp.LevelData.GetLevelInfo(level) : null;
        var next = xp != null && xp.LevelData != null ? xp.LevelData.GetLevelInfo(level + 1) : null;
        int floor = previous != null && level > 1 ? previous.requiredExperience : 0;
        row.number.text = next == null ? (xp != null && xp.LevelData != null ? "MAX" : current.ToString()) : $"{Mathf.Max(0, current - floor)}/{Mathf.Max(1, next.requiredExperience - floor)}";
        if (row.root.name.StartsWith("Character")) row.number.text = "EXP " + row.number.text;
        row.fill.fillAmount = next == null ? (xp != null && xp.LevelData != null ? 1 : 0) : Mathf.Clamp01((float)(current - floor) / Mathf.Max(1, next.requiredExperience - floor));
    }
    public void SetObjective(string title, string description, string region = null)
    {
        if (!string.IsNullOrWhiteSpace(title)) objectiveTitle = title;
        if (description != null) objectiveDetail = description;
        if (!string.IsNullOrWhiteSpace(region)) location = region;
    }
    public void OpenMenu()
    {
        if (gameOver || GameCleared || MenuOpen) return;
        MenuOpen = true;
        player.GetComponent<PlayerController>().SuspendInput();
        Pause();
        menuRoot.gameObject.SetActive(true);
        SelectTab(0);
        GameManager.Instance?.ChangeState(GameState.Pause);
    }
    public void CloseMenu()
    {
        if (!MenuOpen) return;
        MenuOpen = false;
        menuRoot.gameObject.SetActive(false);
        Resume();
        blockedThroughFrame = Time.frameCount + 1;
        GameManager.Instance?.ChangeState(InBattle ? GameState.Battle : GameState.Exploration);
    }
    private void Pause()
    {
        previousScale = Time.timeScale;
        previousCursor = Cursor.visible;
        previousLock = Cursor.lockState;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
    private void Resume()
    {
        Time.timeScale = previousScale;
        Cursor.lockState = previousLock;
        Cursor.visible = previousCursor;
    }
    public void SelectTab(int index)
    {
        tab = Mathf.Clamp(index, 0, 3); detail = 0; detailsFocus = showCharacter = false;
        statusRoot.gameObject.SetActive(tab == 0);
        purposeRoot.gameObject.SetActive(tab == 1);
        mapRoot.gameObject.SetActive(tab == 2);
        optionsRoot.gameObject.SetActive(tab == 3);
        string[] names = { "ステータス", "目的", "マップ", "オプション" };
        menuHeading.text = names[tab];
        Highlight(); RefreshMenu();
    }
    private void Highlight()
    {
        string[] keys = { "Status", "Purpose", "Map", "Option" };
        for (int i = 0; i < tabs.Count; i++) tabs[i].image.sprite = S(keys[i] + (i == tab ? "2" : "1"));
        string[] optionKeys = { "bgm", "SE", "Save", "Title" };
        for (int i = 0; i < options.Count; i++) options[i].image.sprite = S(optionKeys[i] + (detailsFocus && i == detail ? "2" : "1"));
        for (int i = 0; i < statusRows.Count; i++) statusRows[i].frame.sprite = S(detailsFocus && detail == i ? "CharaStatus2" : "CharaStatus1");
    }
    private void RefreshMenu()
    {
        string[] hints = { "キャラクターの情報を確認できます", "現在の目的を確認できます", "周囲のマップを確認できます", "音量・セーブ・タイトルへの移動" };
        hint.text = hints[tab] + "     ↑↓ 選択   Enter / A 決定   Esc / B 戻る";
        purposeDetail.text = objectiveTitle + "\n\n" + objectiveDetail;
        var actors = Actors().ToArray();
        for (int i = 0; i < statusRows.Count && i < actors.Length; i++)
        {
            var row = statusRows[i];
            row.root.gameObject.SetActive(!showCharacter);
            var xp = actors[i].GetComponent<ExperienceComponent>();
            row.level.text = "Lv." + (xp != null ? xp.Level : 1);
            UpdateExperience(row, xp);
        }
        statusDetail.gameObject.SetActive(false);
        if (equipmentPanel != null)
        {
            if (tab == 0 && showCharacter && detail < actors.Length) equipmentPanel.Show(actors[detail]);
            else equipmentPanel.gameObject.SetActive(false);
        }
        volumeMeters[0].SetValue(GameUIAudio.Music);
        volumeMeters[1].SetValue(GameUIAudio.Effects);
    }
    private void Confirm()
    {
        if (!detailsFocus)
        {
            if (tab == 0 || tab == 3) { detailsFocus = true; detail = 0; }
        }
        else if (tab == 0) showCharacter = true;
        else if (tab == 3 && detail == 2) SaveProgress();
        else if (tab == 3 && detail == 3) ReturnToTitle();
        Highlight();
    }
    public bool SaveProgress()
    {
        try { GameUISave.Save(this); ShowFeedback("セーブしました"); return true; }
        catch (Exception) { ShowFeedback("セーブできませんでした。保存先の空き容量をご確認ください。"); return false; }
    }
    public void SelectTabAction(int index, bool confirm) { SelectTab(index); if (confirm) Confirm(); }
    public void SelectCharacterAction(int index, bool confirm)
    {
        detail = index; detailsFocus = true;
        if (confirm) Confirm(); else Highlight();
    }
    public void CloseCharacterDetails()
    {
        showCharacter = false;
        if (equipmentPanel != null) equipmentPanel.gameObject.SetActive(false);
        Highlight();
    }
    public void SelectOptionAction(int index, bool confirm)
    {
        detail = index; detailsFocus = true;
        if (confirm) Confirm(); else Highlight();
    }
    private void ShowFeedback(string message)
    {
        if (feedbackRoutine != null) StopCoroutine(feedbackRoutine);
        feedbackRoutine = StartCoroutine(Feedback(message));
    }
    private IEnumerator Feedback(string message)
    {
        saveFeedback.text = message; saveFeedback.gameObject.SetActive(true);
        yield return new WaitForSecondsRealtime(2.5f);
        saveFeedback.gameObject.SetActive(false); feedbackRoutine = null;
    }
    public void AdjustVolume(int index, float delta)
    {
        detail = index; detailsFocus = true;
        audioSettings.SetVolume(index == 0, (index == 0 ? GameUIAudio.Music : GameUIAudio.Effects) + delta);
        Highlight();
    }
    public void StepVolume(int index, int direction)
    {
        int steps = volumeMeters[index].SegmentCount;
        float current = index == 0 ? GameUIAudio.Music : GameUIAudio.Effects;
        int selected = Mathf.Clamp(Mathf.RoundToInt(current * steps) + direction, 0, steps);
        detail = index; detailsFocus = true;
        audioSettings.SetVolume(index == 0, (float)selected / steps);
        Highlight();
    }
    private void HandleInput()
    {
        var k = Keyboard.current; var g = Gamepad.current;
        bool toggle = (k != null && (k.escapeKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame)) || (g != null && g.startButton.wasPressedThisFrame);
        if (gameOver || GameCleared)
        {
            (GameCleared ? clearScreen : gameOverScreen)?.HandleInput();
            return;
        }
        if (MenuOpen && equipmentPanel != null && equipmentPanel.gameObject.activeInHierarchy)
        {
            if (k?.tabKey.wasPressedThisFrame == true || g?.startButton.wasPressedThisFrame == true) equipmentPanel.Back();
            else equipmentPanel.HandleInput();
            return;
        }
        if (toggle)
        {
            if (!MenuOpen) OpenMenu();
            else if (showCharacter) { showCharacter = false; }
            else if (detailsFocus) { detailsFocus = false; Highlight(); }
            else CloseMenu();
            return;
        }
        if (!MenuOpen) return;
        if (g != null && g.buttonEast.wasPressedThisFrame)
        {
            if (showCharacter) showCharacter = false;
            else if (detailsFocus) { detailsFocus = false; Highlight(); }
            else CloseMenu();
            return;
        }
        if (k != null && k.enterKey.wasPressedThisFrame || g != null && g.buttonSouth.wasPressedThisFrame) Confirm();
        Vector2 direction = g != null ? g.dpad.ReadValue() + g.leftStick.ReadValue() : Vector2.zero;
        if (k != null)
        {
            if (k.upArrowKey.isPressed || k.wKey.isPressed) direction.y++;
            if (k.downArrowKey.isPressed || k.sKey.isPressed) direction.y--;
            if (k.rightArrowKey.isPressed || k.dKey.isPressed) direction.x++;
            if (k.leftArrowKey.isPressed || k.aKey.isPressed) direction.x--;
        }
        if (direction.sqrMagnitude < .25f) { nextNavigation = 0; return; }
        if (Time.unscaledTime < nextNavigation || showCharacter) return;
        nextNavigation = Time.unscaledTime + .18f;
        if (Mathf.Abs(direction.y) > .5f)
        {
            int step = direction.y > 0 ? -1 : 1;
            if (detailsFocus) detail = (detail + step + (tab == 0 ? owned.Count + 1 : 4)) % (tab == 0 ? owned.Count + 1 : 4);
            else SelectTab((tab + step + 4) % 4);
        }
        else if (Mathf.Abs(direction.x) > .5f && detailsFocus && tab == 3 && detail < 2) StepVolume(detail, direction.x > 0 ? 1 : -1);
        Highlight();
    }
    private void OpenGameOver()
    {
        if (MenuOpen) CloseMenu();
        gameOver = true;
        Pause();
        resultRoot.gameObject.SetActive(false);
        gameOverRoot.gameObject.SetActive(true);
        GameManager.Instance?.ChangeState(GameState.GameOver);
    }
    public void Retry()
    {
        GameUISave.Continue();
    }

    private void UpdateClearInteraction()
    {
        if (clearPrompt == null || clearInteractionPoint == null) return;
        bool available = !SuppressModalScreensForValidation && !InBattle && !MenuOpen && player.CurrentHP > 0 &&
            areas.Length > 0 && areas.All(area => area == null || area.IsCleared);
        float distance = Vector3.Distance(player.transform.position, clearInteractionPoint.position);
        clearPrompt.gameObject.SetActive(available);
        if (!available) return;
        clearPrompt.text = distance <= 4f ? "F / A　帰還地点を調べる" : $"帰還地点まで {distance:0} m";
        if (distance <= 4f && (Keyboard.current?.fKey.wasPressedThisFrame == true || Gamepad.current?.buttonSouth.wasPressedThisFrame == true))
        {
            SaveEventBoundary();
            OpenGameClear();
        }
    }

    // 会話などのシーンイベントでは、開始直前と終了時にこの保存口を呼ぶ。
    public void SaveEventBoundary() => GameUISave.Autosave(this);

    public void OpenGameClear() => OpenGameClear(true);
    public void OpenGameClear(bool save)
    {
        if (GameCleared || gameOver || clearScreen == null) return;
        if (MenuOpen) CloseMenu();
        GameCleared = true;
        player.GetComponent<PlayerController>().SuspendInput();
        resultRoot.gameObject.SetActive(false);
        clearScreen.gameObject.SetActive(true);
        Pause();
        if (save) SaveEventBoundary();
    }
    public void ReturnToTitle()
    {
        if (!gameOver && !GameCleared && !InBattle) GameUISave.Autosave(this);
        Time.timeScale = 1f;
        SceneManager.LoadScene("Assets/Scenes/System/Title.unity");
    }
    private void OnDestroy()
    {
        BattleSystem.DamageApplying -= OnDamage;
        RenderPipelineManager.beginCameraRendering -= BeginMapRendering;
        RenderPipelineManager.endCameraRendering -= EndMapRendering;
        if (MenuOpen || gameOver || GameCleared) { previousScale = 1f; Resume(); }
        // The render texture is an Inspector-assigned asset shared by the authored scenes.
        if (Instance == this) Instance = null;
        blockedThroughFrame = -1;
    }
}
