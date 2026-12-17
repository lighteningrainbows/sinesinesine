using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static GameUIElements;
using Object = UnityEngine.Object;

/// <summary>Editor専用。装備抽選表、仲間の装備部品、常設の管理オブジェクトと画面を設定する。</summary>
public static class EquipmentSetup
{
    public const string TablePath = "Assets/ScriptableObjects/Equipment/EquipmentDropTable.asset";
    public const string MultipliersPath = "Assets/ScriptableObjects/Battle/DamageMultiplierSettings.asset";
    private static readonly string[] TypeNames = { "Flying", "Aquatic", "Crustacean", "Beast", "Insect" };

    /// <summary>装備機能の初期設定をプレハブと各シーンへ保存するメニュー。</summary>
    [MenuItem("Tools/Equipment/Apply Equipment System")]
    public static void Apply()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        AssetDatabase.Refresh();
        BuildTable();
        var multipliers = new SerializedObject(AssetDatabase.LoadAssetAtPath<DamageMultiplierSettings>(MultipliersPath));
        foreach (string field in new[] { "allyNormal", "enemyNormal" }) multipliers.FindProperty(field).floatValue = 1f;
        foreach (string field in new[] { "allyAdvantage", "enemyAdvantage" }) multipliers.FindProperty(field).floatValue = 1.5f;
        foreach (string field in new[] { "allyDisadvantage", "enemyDisadvantage" }) multipliers.FindProperty(field).floatValue = 0f;
        foreach (string field in new[] { "allyUnfavourable", "enemyUnfavourable" }) multipliers.FindProperty(field).floatValue = .25f;
        multipliers.ApplyModifiedPropertiesWithoutUndo();
        // Fixed prototype secondary attributes become the two equipment slots.
        foreach (var pair in new[] { ("Crab", "Crustacean"), ("Mole", "Insect") })
        {
            var data = AssetDatabase.LoadAssetAtPath<RobotData>("Assets/ScriptableObjects/Robots/" + pair.Item1 + ".asset");
            var settings = new SerializedObject(data);
            settings.FindProperty("type1").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TypeData>("Assets/ScriptableObjects/Types/" + pair.Item2 + ".asset");
            settings.FindProperty("type2").objectReferenceValue = null;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Player" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (root.GetComponent<CompanionController>() == null) continue;
                if (root.GetComponent<RobotEquipment>() == null) root.AddComponent<RobotEquipment>();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        foreach (string path in GameUISetup.PlayerScenes.Concat(new[] { GameUISetup.TitleScene }))
        {
            var scene = EditorSceneManager.OpenScene(path);
            ApplyToScene(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("EQUIPMENT_SYSTEM_APPLIED");
    }
    public static void ApplyBatch()
    {
        try { Apply(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    /// <summary>抽選表がない場合だけ仕様の60分類を作成する。作成後のInspector編集は上書きしない。</summary>
    public static EquipmentLootTable BuildTable()
    {
        var existing = AssetDatabase.LoadAssetAtPath<EquipmentLootTable>(TablePath);
        if (existing != null) return existing;
        if (!AssetDatabase.IsValidFolder("Assets/ScriptableObjects/Equipment")) AssetDatabase.CreateFolder("Assets/ScriptableObjects", "Equipment");
        var table = ScriptableObject.CreateInstance<EquipmentLootTable>();
        AssetDatabase.CreateAsset(table, TablePath);
        var types = TypeNames.Select(n => AssetDatabase.LoadAssetAtPath<TypeData>("Assets/ScriptableObjects/Types/" + n + ".asset")).ToArray();
        if (types.Any(t => t == null)) throw new InvalidOperationException("Missing equipment attribute data.");
        // 配列はEquipmentStatの順。各能力の確率を10通りの枠・属性へ割り当て、合計30％にする。
        float[] chance = { .004f, .005f, .006f, .005f, .005f, .005f };
        int[] maximum = { 13, 14, 15, 13, 13, 12 };
        var rules = new List<EquipmentLootTable.Rule>();
        for (int slot = 0; slot < 2; slot++) foreach (var type in types) for (int stat = 0; stat < 6; stat++)
            rules.Add(new EquipmentLootTable.Rule { slot = (EquipmentSlot)slot, type = type, stat = (EquipmentStat)stat,
                probability = chance[stat], minTenths = 11, maxTenths = maximum[stat] });
        table.Configure(types, rules.ToArray());
        return table;
    }

    // Add only the equipment subtree. Existing authored UI positions/references are retained.
    /// <summary>不足する装備用の部品だけを追加し、既存の画面レイアウトやInspector参照を残す。</summary>
    public static void ApplyToScene(Scene scene)
    {
        var table = AssetDatabase.LoadAssetAtPath<EquipmentLootTable>(TablePath);
        if (table == null) return;
        var roots = scene.GetRootGameObjects();
        var system = roots.SelectMany(r => r.GetComponentsInChildren<EquipmentSystem>(true)).FirstOrDefault();
        if (system == null) system = new GameObject("EquipmentSystem").AddComponent<EquipmentSystem>();
        system.Configure(table);
        foreach (var actor in roots.SelectMany(r => r.GetComponentsInChildren<CompanionController>(true)))
            if (actor.GetComponent<RobotEquipment>() == null) actor.gameObject.AddComponent<RobotEquipment>();
        foreach (var battle in roots.SelectMany(r => r.GetComponentsInChildren<BattleSystem>(true)))
        {
            var b = new SerializedObject(battle);
            if (b.FindProperty("damageMultiplierSettings").objectReferenceValue == null)
            { b.FindProperty("damageMultiplierSettings").objectReferenceValue = AssetDatabase.LoadAssetAtPath<DamageMultiplierSettings>(MultipliersPath); b.ApplyModifiedPropertiesWithoutUndo(); }
        }
        var ui = roots.SelectMany(r => r.GetComponentsInChildren<GameUIController>(true)).FirstOrDefault();
        if (ui == null) return;
        var settings = new SerializedObject(ui);
        var panel = settings.FindProperty("equipmentPanel").objectReferenceValue as GameUIEquipmentPanel;
        if (panel == null)
        {
            var theme = settings.FindProperty("theme").objectReferenceValue as GameUITheme;
            panel = BuildPanel(ui, theme);
            settings.FindProperty("equipmentPanel").objectReferenceValue = panel;
        }
        if (settings.FindProperty("equipmentResult").objectReferenceValue == null)
        {
            var result = ui.transform.Find("ExplorationHUD/BattleResult/Equipment").GetComponent<TMP_Text>();
            result.rectTransform.sizeDelta = new Vector2(result.rectTransform.sizeDelta.x, 100);
            result.fontSize = 17;
            result.textWrappingMode = TextWrappingModes.Normal;
            result.text = "装備：なし";
            settings.FindProperty("equipmentResult").objectReferenceValue = result;
        }
        settings.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(ui);
    }
    /// <summary>装備画面と16個のボタンを編集時に作成し、参照とイベントをシーンへ保存する。</summary>
    private static GameUIEquipmentPanel BuildPanel(GameUIController ui, GameUITheme theme)
    {
        var root = Rect(ui.transform.Find("PauseMenu/StatusPage"), "EquipmentPanel", 0, 0, 1040, 770);
        Image(root, "Background", null, 0, 0, 1040, 770, Dark);
        var panel = root.gameObject.AddComponent<GameUIEquipmentPanel>();
        var header = Text(root, "CharacterAndPreview", "", theme, 10, 0, 1020, 116, 23);
        header.textWrappingMode = TextWrappingModes.Normal;
        var slots = new Button[2]; var slotTexts = new TMP_Text[2];
        for (int i = 0; i < 2; i++)
        {
            slots[i] = Control(root, "Slot" + i, i * 530, 124, 510, 82);
            slotTexts[i] = Text(slots[i].transform, "Label", "", theme, 12, 5, 486, 72, 21);
            slotTexts[i].textWrappingMode = TextWrappingModes.Normal;
            EquipmentUIButton.Bake(slots[i], panel, EquipmentUIButton.ActionKind.Slot, i);
        }
        Text(root, "InventoryHeading", "所持装備（同じものは個数で表示）", theme, 10, 215, 1020, 32, 23);
        // 解除1行＋所持品9行を先に配置する。ページ切り替えではこれらの部品を使い回す。
        var rows = new Button[10]; var labels = new TMP_Text[10];
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i] = Control(root, "Item" + i, 0, 251 + i * 39, 1040, 36);
            labels[i] = Text(rows[i].transform, "Label", "", theme, 12, 3, 1016, 30, 22);
            EquipmentUIButton.Bake(rows[i], panel, EquipmentUIButton.ActionKind.Item, i);
        }
        var message = Text(root, "Notice", "", theme, 10, 647, 1020, 30, 21);
        message.color = Cyan;
        var help = Text(root, "Controls", "", theme, 10, 680, 1020, 25, 17);
        var previous = Control(root, "PreviousPage", 0, 716, 120, 45);
        var pages = Text(root, "PageNumber", "1 / 1", theme, 133, 723, 130, 32, 22);
        var next = Control(root, "NextPage", 270, 716, 120, 45);
        var apply = Control(root, "ConfirmEquipment", 500, 716, 260, 45);
        var cancel = Control(root, "CancelEquipment", 780, 716, 260, 45);
        Text(previous.transform, "Label", "前へ", theme, 20, 6, 95, 32, 22);
        Text(next.transform, "Label", "次へ", theme, 20, 6, 95, 32, 22);
        Text(apply.transform, "Label", "装備を確定", theme, 58, 6, 190, 32, 22);
        Text(cancel.transform, "Label", "戻る", theme, 100, 6, 150, 32, 22);
        EquipmentUIButton.Bake(previous, panel, EquipmentUIButton.ActionKind.Page, -1);
        EquipmentUIButton.Bake(next, panel, EquipmentUIButton.ActionKind.Page, 1);
        EquipmentUIButton.Bake(apply, panel, EquipmentUIButton.ActionKind.Commit);
        EquipmentUIButton.Bake(cancel, panel, EquipmentUIButton.ActionKind.Back);
        panel.Configure(ui, header, help, pages, message, slots, slotTexts, rows, labels, previous, next, apply, cancel);
        root.gameObject.SetActive(false);
        return panel;
    }
    private static Button Control(Transform parent, string name, float x, float y, float w, float h)
    {
        var button = Button(parent, name, null, x, y, w, h, null);
        button.image.color = Dark;
        var outline = button.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color32(0, 176, 240, 160); outline.effectDistance = new Vector2(1, -1);
        return button;
    }
}
