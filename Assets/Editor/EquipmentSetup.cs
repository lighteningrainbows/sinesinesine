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
        DecemberUISetup.ConfigureGameplay(ui, new SerializedObject(ui).FindProperty("theme").objectReferenceValue as GameUITheme);
    }
}
