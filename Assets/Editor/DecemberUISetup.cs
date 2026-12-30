using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using static GameUIElements;
using Object = UnityEngine.Object;

public static class DecemberUISetup
{
    private const string Art = "Assets/UI/Provided/DecemberUI/";
    private static Sprite ArtSprite(string file)
    {
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Art + file);
        if (sprite == null) throw new InvalidOperationException("Missing UI sprite: " + file);
        return sprite;
    }

    [MenuItem("Tools/UI/Apply December UI")]
    public static void Apply()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        AssetDatabase.Refresh();
        foreach (var path in Directory.GetFiles(Art, "*", SearchOption.AllDirectories)
            .Where(p => p.EndsWith(".png") || p.EndsWith(".jpg")))
        {
            bool background = new[] { "TitleArtwork", "BackGround", "ClearBack", "GameOverBackGround" }.Contains(Path.GetFileNameWithoutExtension(path));
            GameUISetup.ImportSprite(path, background ? 2048 : 1024, background);
        }
        var theme = AssetDatabase.LoadAssetAtPath<GameUITheme>(GameUISetup.ThemePath);
        foreach (string path in GameUISetup.PlayerScenes)
        {
            var scene = EditorSceneManager.OpenScene(path);
            var ui = Object.FindAnyObjectByType<GameUIController>();
            ConfigureGameplay(ui, theme);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        var title = EditorSceneManager.OpenScene(GameUISetup.TitleScene);
        ConfigureTitle(Object.FindAnyObjectByType<GameUITitle>(), theme);
        EditorSceneManager.MarkSceneDirty(title);
        EditorSceneManager.SaveScene(title);
        AssetDatabase.SaveAssets();
    }

    public static void ApplyBatch()
    {
        try { Apply(); Debug.Log("DECEMBER_UI_APPLIED"); EditorApplication.Exit(0); }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    public static bool Available => AssetDatabase.LoadAssetAtPath<Sprite>(Art + "Status/Status.png") != null;

    private static void Bind(Button button, UnityAction<int> click, UnityAction<int> hover, int value)
    {
        UnityEventTools.AddIntPersistentListener(button.onClick, click, value);
        if (hover == null) return;
        var pointer = button.gameObject.AddComponent<GameUIHover>();
        UnityEventTools.AddIntPersistentListener(pointer.onEnter, hover, value);
    }

    private static GameUIMenuButton ArtworkButton(Transform parent, string name, Sprite normal, Sprite selected,
        float x, float y, float width, float height)
    {
        return new GameUIMenuButton
        {
            button = Button(parent, name, normal, x, y, width, height, null),
            normal = normal,
            selected = selected
        };
    }

    private static void Field(SerializedObject settings, string name, Object value) =>
        settings.FindProperty(name).objectReferenceValue = value;

    private static void ArrayField<T>(SerializedObject settings, string name, T[] values) where T : Object
    {
        var property = settings.FindProperty(name);
        property.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    private static void RowField(SerializedObject settings, string name, GameUIEquipmentPanel.ItemRow[] rows)
    {
        var property = settings.FindProperty(name);
        property.arraySize = rows.Length;
        for (int i = 0; i < rows.Length; i++)
        {
            var element = property.GetArrayElementAtIndex(i);
            var button = element.FindPropertyRelative("button");
            button.FindPropertyRelative("button").objectReferenceValue = rows[i].button.button;
            button.FindPropertyRelative("normal").objectReferenceValue = rows[i].button.normal;
            button.FindPropertyRelative("selected").objectReferenceValue = rows[i].button.selected;
            element.FindPropertyRelative("name").objectReferenceValue = rows[i].name;
            element.FindPropertyRelative("effect").objectReferenceValue = rows[i].effect;
            element.FindPropertyRelative("icon").objectReferenceValue = rows[i].icon;
            element.FindPropertyRelative("equipped").objectReferenceValue = rows[i].equipped;
        }
    }

    private static TMP_Text Right(Transform parent, string name, GameUITheme theme, float x, float y, float w, float h, float size)
    {
        var label = Text(parent, name, "", theme, x, y, w, h, size);
        label.alignment = TextAlignmentOptions.MidlineRight;
        return label;
    }

    public static void ConfigureTitle(GameUITitle title, GameUITheme theme)
    {
        if (title.HasLayout) return;
        foreach (Transform child in title.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
        var main = Rect(title.transform, "Main", 0, 0, 1920, 1080);
        Image(main, "TitleArtwork", ArtSprite("Title/TitleArtwork.jpg"), 0, 0, 1920, 1080);
        string[] names = { "Start", "Continue", "Options", "Quit" };
        var actions = new GameUIMenuButton[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            string key = names[i];
            actions[i] = ArtworkButton(main, "TitleAction" + i, ArtSprite("Title/" + key + "1.png"),
                ArtSprite("Title/" + key + "2.png"), 44, 550 + i * 126, 592, 100);
            Bind(actions[i].button, title.Activate, title.Select, i);
        }

        var options = Rect(title.transform, "Options", 0, 0, 1920, 1080);
        Image(options, "Background", ArtSprite("Title/BackGround.png"), 0, 0, 1920, 1080);
        Image(options, "Panel", theme.Get("Detalis_Back"), 310, 76, 1300, 930);
        Text(options, "Header", "オプション", theme, 460, 112, 900, 90, 68);
        var optionButtons = new GameUIMenuButton[3];
        var meters = new GameUIVolumeMeter[2];
        var filled = ArtSprite("Title/Gauge1.png");
        var empty = ArtSprite("Title/Gauge2.png");
        for (int row = 0; row < 2; row++)
        {
            Sprite normal = row == 0 ? ArtSprite("Title/BGM1.png") : theme.Get("SE1");
            Sprite focused = row == 0 ? ArtSprite("Title/BGM2.png") : theme.Get("SE2");
            // BGMのPNGだけ枠の上下に透明な余白がある。見える枠の高さと中央をSEに合わせる。
            var option = ArtworkButton(options, row == 0 ? "BGM" : "SE", normal, focused, 350, row == 0 ? 327 : 520, 1220, row == 0 ? 140 : 104);
            Bind(option.button, title.ActivateOption, title.SelectOption, row);
            optionButtons[row] = option;
            var meter = Rect(option.button.transform, "Meter", 701, row == 0 ? 39 : 31, 340, 41).gameObject.AddComponent<GameUIVolumeMeter>();
            var cells = new Image[9];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = Image(meter.transform, "Cell" + i, filled, i * 38, 0, 53, 41);
            meter.Configure(filled, empty, cells);
            meters[row] = meter;
            for (int side = 0; side < 2; side++)
            {
                var pointer = Button(option.button.transform, side == 0 ? "Decrease" : "Increase",
                    null, side == 0 ? 545 : 1100, 5, 90, 94, null);
                pointer.image.color = Color.clear;
                pointer.image.canvasRenderer.cullTransparentMesh = false;
                Bind(pointer, title.ChangeVolume, null, row * 2 + side);
            }
        }
        optionButtons[2] = ArtworkButton(options, "Back", ArtSprite("Title/Back1.png"), ArtSprite("Title/Back2.png"), 350, 800, 1220, 100);
        Bind(optionButtons[2].button, title.ActivateOption, title.SelectOption, 2);
        var audio = title.GetComponent<GameUIAudio>() ?? title.gameObject.AddComponent<GameUIAudio>();
        title.Configure(main, options, actions, optionButtons, meters, audio);
        options.gameObject.SetActive(false);
        EditorUtility.SetDirty(title);
    }

    public static void ConfigureGameplay(GameUIController ui, GameUITheme theme)
    {
        if (!Available) return;
        var settings = new SerializedObject(ui);
        if (ui.EquipmentPanel == null || ui.EquipmentPanel.transform.parent.name != "PauseMenu")
        {
            if (ui.EquipmentPanel != null) Object.DestroyImmediate(ui.EquipmentPanel.gameObject);
            Field(settings, "equipmentPanel", BuildStatus(ui, theme));
        }
        var gameOver = settings.FindProperty("gameOverRoot").objectReferenceValue as RectTransform;
        if (gameOver.GetComponent<GameUIEndingScreen>() == null)
        {
            foreach (Transform child in gameOver.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            Field(settings, "gameOverScreen", BuildEnding(gameOver, ui, false));
        }
        if (settings.FindProperty("clearScreen").objectReferenceValue == null)
        {
            var clear = Rect(ui.transform, "GameClear", 0, 0, 1920, 1080);
            Field(settings, "clearScreen", BuildEnding(clear, ui, true));
            var point = new GameObject("帰還地点").transform;
            point.position = ui.Player.transform.position;
            Field(settings, "clearInteractionPoint", point);
            var hud = (Transform)settings.FindProperty("hudRoot").objectReferenceValue;
            var prompt = Text(hud, "ClearInteractionPrompt", "", theme, 535, 920, 850, 65, 32);
            prompt.alignment = TextAlignmentOptions.Center;
            prompt.gameObject.SetActive(false);
            Field(settings, "clearPrompt", prompt);
        }
        settings.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(ui);
    }

    private static GameUIEndingScreen BuildEnding(RectTransform root, GameUIController controller, bool clear)
    {
        root.gameObject.SetActive(false);
        var screen = root.gameObject.AddComponent<GameUIEndingScreen>();
        string folder = clear ? "Clear/" : "GameOver/";
        Image(root, "BlackBackdrop", null, 0, 0, 1920, 1080, Color.black).raycastTarget = true;
        var background = Image(root, "Background", ArtSprite(folder + (clear ? "ClearBack.png" : "GameOverBackGround.png")), 0, 0, 1920, 1080);
        background.raycastTarget = true;
        var buttons = new GameUIMenuButton[clear ? 1 : 2];
        if (!clear)
        {
            buttons[0] = ArtworkButton(root, "Retry", ArtSprite(folder + "Continue1.png"), ArtSprite(folder + "Continue2.png"), 580, 587, 760, 125);
            Bind(buttons[0].button, screen.Activate, screen.Select, 0);
        }
        int back = clear ? 0 : 1;
        buttons[back] = ArtworkButton(root, "ReturnToTitle", ArtSprite(folder + "BackTitle1.png"), ArtSprite(folder + "BackTitle2.png"),
            clear ? 88 : 580, clear ? 651 : 773, 760, 125);
        Bind(buttons[back].button, screen.Activate, screen.Select, back);
        screen.Configure(controller, buttons, clear);
        return screen;
    }

    public static GameUIEquipmentPanel BuildStatus(GameUIController ui, GameUITheme theme)
    {
        var root = Rect(ui.transform.Find("PauseMenu"), "EquipmentPanel", 0, 0, 1920, 1080);
        root.gameObject.SetActive(false);
        Image(root, "Shade", null, 0, 0, 1920, 1080, new Color(.14f, .17f, .2f)).raycastTarget = true;
        Image(root, "StatusHeading", ArtSprite("Status/Status.png"), 22, 8, 598, 150);
        var panel = root.gameObject.AddComponent<GameUIEquipmentPanel>();
        var settings = new SerializedObject(panel);
        Field(settings, "controller", ui);
        Field(settings, "theme", theme);
        var left = Rect(root, "Character", 40, 146, 886, 804);
        Image(left, "CharacterFrame", ArtSprite("Status/CharaDetails.png"), 0, 0, 886, 804);
        Image(left, "PortraitBackdrop", null, 27, 127, 263, 255, Dark);
        var portrait = Image(left, "Portrait", null, 28, 127, 261, 254);
        portrait.preserveAspect = true;
        Field(settings, "portrait", portrait);
        Field(settings, "actorName", Text(left, "Name", "", theme, 310, 137, 475, 73, 57));
        Field(settings, "attribute", Image(left, "MainAttribute", null, 310, 212, 76, 76));
        Field(settings, "level", Right(left, "Level", theme, 560, 221, 307, 69, 49));
        Field(settings, "experience", Right(left, "Experience", theme, 560, 289, 307, 47, 33));
        Field(settings, "experienceFill", Fill(left, "ExperienceFill", ArtSprite("Status/Experience.png"), 307, 340, 556, 39));
        ArrayField(settings, "stats", Enumerable.Range(0, 6).Select(i =>
            Right(left, "Value" + i, theme, 322, 414 + i * 61, 470, 57, 43)).ToArray());

        var overview = Rect(root, "Overview", 962, 30, 925, 920);
        var inventory = Rect(root, "Inventory", 962, 30, 925, 920);
        Field(settings, "overview", overview.gameObject);
        Field(settings, "inventory", inventory.gameObject);
        Image(overview, "EquipmentFrame", ArtSprite("Status/EquipmentDetails.png"), 0, 0, 925, 920);
        Image(inventory, "InventoryFrame", ArtSprite("Status/EquipmentDetails2.png"), 0, 0, 925, 920);
        var slots = Rect(overview, "Slots", 0, 0, 925, 920);
        Field(settings, "slots", slots.gameObject);
        var none = Rect(overview, "NoEquipment", 0, 0, 925, 920);
        Image(none, "Frame", ArtSprite("Status/EquipmentDetails2.png"), 0, 0, 925, 920);
        Image(none, "HeadingCover", null, 205, 122, 228, 57, Dark);
        var noneLabel = Text(none, "Label", "なし", theme, 100, 365, 725, 115, 64);
        noneLabel.alignment = TextAlignmentOptions.Center;
        Field(settings, "noEquipment", none.gameObject);
        var typeNames = new[] { "Fly", "Water", "Shell", "Beast", "Worm" };
        var palette = Rect(root, "TypeIconReferences", 0, 0, 1, 1);
        var icons = typeNames.Select(n => Image(palette, n, ArtSprite("Status/" + n + ".png"), 0, 0, 1, 1)).ToArray();
        palette.gameObject.SetActive(false);
        ArrayField(settings, "typeIcons", icons);
        var overviewRows = new GameUIEquipmentPanel.ItemRow[2];
        var labels = new TMP_Text[2];
        var bonusIcons = new Image[2];
        for (int i = 0; i < 2; i++)
        {
            overviewRows[i] = GearRow(slots, "Slot" + i, theme, i == 0 ? "Attack" : "Defence", 34, 145 + 175 * i, 855, 138, false);
            Bind(overviewRows[i].button.button, panel.SelectSlot, panel.HoverSlot, i);
            bonusIcons[i] = Image(slots, "BonusIcon" + i, null, 35, 590 + i * 155, 108, 108);
            labels[i] = Text(slots, "Bonus" + i, "", theme, 163, 622 + i * 155, 690, 70, 36);
        }
        RowField(settings, "slotRows", overviewRows);
        ArrayField(settings, "increases", labels);
        ArrayField(settings, "increaseIcons", bonusIcons);

        Field(settings, "inventoryHeader", Text(inventory, "Heading", "", theme, 45, 126, 665, 52, 30));
        Field(settings, "inventoryCount", Right(inventory, "Count", theme, 704, 125, 165, 52, 30));
        var rows = new GameUIEquipmentPanel.ItemRow[4];
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i] = GearRow(inventory, "Item" + i, theme, "Attack", 32, 188 + i * 165, 833, 133, true);
            Bind(rows[i].button.button, panel.SelectItem, panel.HoverItem, i);
        }
        RowField(settings, "inventoryRows", rows);
        var track = Image(inventory, "ScrollTrack", null, 879, 186, 12, 654, new Color(.25f, .34f, .42f));
        track.raycastTarget = true;
        var handle = Image(track.transform, "Thumb", null, 0, 0, 12, 64, Color.white);
        handle.raycastTarget = true;
        handle.rectTransform.anchorMin = Vector2.zero;
        handle.rectTransform.anchorMax = Vector2.one;
        handle.rectTransform.offsetMin = handle.rectTransform.offsetMax = Vector2.zero;
        var scrollbar = track.gameObject.AddComponent<Scrollbar>();
        scrollbar.handleRect = handle.rectTransform;
        scrollbar.targetGraphic = handle;
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        UnityEventTools.AddPersistentListener(scrollbar.onValueChanged, panel.Scroll);
        Field(settings, "scrollbar", scrollbar);
        inventory.gameObject.SetActive(false);

        Image(root, "Footer", null, 0, 976, 1920, 104, Dark);
        Text(root, "Controls", "↑↓ 選択   Enter / A 決定   Esc / B 戻る", theme, 61, 1002, 890, 64, 31);
        Field(settings, "message", Text(root, "Notice", "", theme, 825, 1002, 690, 62, 26));
        var discardHelp = Image(root, "DiscardHelp", ArtSprite("Status/Annulment.png"), 1546, 991, 322, 73);
        discardHelp.gameObject.SetActive(false);
        Field(settings, "discardHelp", discardHelp.gameObject);
        var back = Button(root, "Back", ArtSprite("Title/Back1.png"), 632, 54, 270, 36, null);
        UnityEventTools.AddPersistentListener(back.onClick, panel.Back);
        settings.ApplyModifiedPropertiesWithoutUndo();
        return panel;
    }

    private static GameUIEquipmentPanel.ItemRow GearRow(Transform parent, string name, GameUITheme theme,
        string key, float x, float y, float width, float height, bool list)
    {
        Sprite normal = ArtSprite("Status/" + key + "Sub2.png");
        Sprite selected = ArtSprite("Status/" + key + "Sub1.png");
        var button = ArtworkButton(parent, name, normal, selected, x, y, width, height);
        var icon = Image(button.button.transform, "Attribute", null, 30, 52, 68, 67);
        var label = Text(button.button.transform, "Name", "", theme, 106, 57, 220, 58, 31);
        var effect = Text(button.button.transform, "Effect", "", theme, 323, 56, list ? 337 : 468, 63, 33);
        var equipped = Image(button.button.transform, "Equipped", ArtSprite("Status/equipped.png"), 661, 57, 141, 54);
        equipped.enabled = false;
        return new GameUIEquipmentPanel.ItemRow { button = button, name = label, effect = effect, icon = icon, equipped = equipped };
    }
}
