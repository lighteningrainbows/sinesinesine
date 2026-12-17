using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Editor専用。提供画像を測定した配置を、シーンの既存HP・経験値バーへ保存する。</summary>
public static class GameUIBarLayoutSetup
{
    // Interior rectangles measured in the original supplied PNGs, including
    // their sloped ends. Selected/deployed art has different canvas padding.
    // 値は元PNGの左上原点のピクセル座標。輪郭線を塗りつぶさないよう枠の内側を指定する。
    private static readonly (string frame, Rect pixels)[] Slots =
    {
        ("PlayerHPBar1", new Rect(344, 203, 1248, 78)),
        ("RobotHPBar", new Rect(390, 126, 388, 26)),
        ("RobotHPBar2", new Rect(390, 133, 388, 26)),
        ("RobotHPBar3", new Rect(402, 127, 388, 25)),
        ("CharaStatus1", new Rect(1129, 222, 1385, 130)),
        ("CharaStatus2", new Rect(1146, 214, 1385, 129)),
        ("Result_Experience", new Rect(443, 54, 558, 38)),
        ("EnemyHPBar1", new Rect(76, 133, 834, 66)),
    };
    /// <summary>画像サイズでピクセル座標を0～1へ変換し、枠ごとの設定を塗り画像へ登録する。</summary>
    public static bool Configure(Image frame, Image fill, GameUITheme theme, bool realign = false)
    {
        if (frame == null || fill == null || frame.sprite == null) return false;
        var alignment = fill.GetComponent<GameUIBarAlignment>();
        // Ordinary UI setup must retain subsequent Inspector adjustments.
        if (alignment != null && !realign) { alignment.Refresh(); return true; }
        string name = frame.sprite.name;
        // 実行中に画像が切り替わる枠は、切り替え先を含めてまとめて登録する。
        string[] names = name.StartsWith("RobotHPBar") ? new[] { "RobotHPBar", "RobotHPBar2", "RobotHPBar3" } :
            name.StartsWith("CharaStatus") ? new[] { "CharaStatus1", "CharaStatus2" } : new[] { name };
        var layouts = Slots.Where(s => names.Contains(s.frame)).Select(s =>
        {
            Sprite sprite = theme.Get(s.frame);
            if (sprite == null) throw new InvalidOperationException("Missing gauge frame: " + s.frame);
            Vector2 size = sprite.rect.size;
            return new GameUIBarAlignment.Layout { frameSprite = sprite,
                bounds = new Rect(s.pixels.x / size.x, s.pixels.y / size.y, s.pixels.width / size.x, s.pixels.height / size.y) };
        }).ToArray();
        if (layouts.Length == 0) return false;
        if (alignment == null) alignment = fill.gameObject.AddComponent<GameUIBarAlignment>();
        alignment.Configure(frame, fill, layouts);
        return true;
    }
    /// <summary>既存の塗り画像と参照を保ったまま配置する。realign指定時だけInspectorの微調整も初期化する。</summary>
    public static int ApplyToScene(Scene scene, bool realign = false)
    {
        var ui = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GameUIController>(true)).FirstOrDefault();
        if (ui == null) return 0;
        var theme = new SerializedObject(ui).FindProperty("theme").objectReferenceValue as GameUITheme;
        int count = 0;
        // Take a snapshot before reparenting the fills; preserve every existing object/reference.
        foreach (var fill in ui.GetComponentsInChildren<Image>(true).Where(i => i.name == "PlayerHPFill" || i.name == "HPFill" || i.name == "ExperienceFill").ToArray())
        {
            var alignment = fill.GetComponent<GameUIBarAlignment>();
            Image frame = alignment != null ? alignment.Frame : fill.name == "PlayerHPFill" ?
                ui.transform.Find("ExplorationHUD/PlayerFrame").GetComponent<Image>() : fill.transform.parent.Find("Frame")?.GetComponent<Image>();
            if (Configure(frame, fill, theme, realign)) count++;
        }
        return count;
    }
    /// <summary>手動の再配置メニュー。通常のUI設定と違い、測定した配置へ明示的に戻す。</summary>
    [MenuItem("Tools/UI/Align HP And Experience Bars")]
    public static void Apply()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        foreach (string path in GameUISetup.PlayerScenes)
        {
            var scene = EditorSceneManager.OpenScene(path);
            int count = ApplyToScene(scene, true);
            ValidateScene(scene);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Debug.Log("GAUGES_ALIGNED " + path + ": " + count);
        }
        AssetDatabase.SaveAssets();
    }
    /// <summary>画像切り替え、枠の拡縮、ゲージ値とInspector調整の保持を検証し、検証中の変更は戻す。</summary>
    private static void ValidateScene(Scene scene)
    {
        int count = 0;
        var bars = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GameUIBarAlignment>(true)).ToArray();
        if (bars.Length < 80) throw new InvalidOperationException("Missing authored HP/EXP bars.");
        foreach (var bar in bars)
        {
            if (bar.Fill.transform.parent != bar.Frame.transform) throw new InvalidOperationException("Gauge is detached: " + bar.name);
            Sprite original = bar.Frame.sprite;
            float amount = bar.Fill.fillAmount;
            var rect = bar.Frame.rectTransform;
            Vector2 size = rect.sizeDelta;
            try
            {
                foreach (var variant in bar.Layouts)
                {
                    bar.Frame.sprite = variant.frameSprite; bar.Fill.fillAmount = .37f; bar.Refresh();
                    Rect bounds = variant.bounds;
                    if (bounds.xMin <= 0 || bounds.yMin <= 0 || bounds.xMax >= 1 || bounds.yMax >= 1 ||
                        bar.Fill.fillAmount != .37f || bar.Fill.type != Image.Type.Filled || bar.Fill.fillOrigin != 0)
                        throw new InvalidOperationException("Invalid gauge state: " + bar.name);
                    rect.sizeDelta = new Vector2(size.x * 1.3f, size.y * .8f);
                    Vector2 expected = Vector2.Scale(rect.rect.size, bounds.size);
                    if (Vector2.Distance(bar.Fill.rectTransform.rect.size, expected) > .01f)
                        throw new InvalidOperationException("Gauge no longer follows its resized frame: " + bar.name);
                    rect.sizeDelta = size;
                    count++;
                }
            }
            finally { rect.sizeDelta = size; bar.Frame.sprite = original; bar.Fill.fillAmount = amount; bar.Refresh(); }
        }
        var probe = bars[0];
        var originalLayout = probe.Layouts[0];
        var editedLayout = originalLayout; editedLayout.bounds.x += .001f;
        try
        {
            probe.Layouts[0] = editedLayout;
            ApplyToScene(scene);
            if (probe.Layouts[0].bounds != editedLayout.bounds)
                throw new InvalidOperationException("Ordinary UI setup overwrote the Inspector gauge adjustment.");
        }
        finally { probe.Layouts[0] = originalLayout; probe.Refresh(); }
        Debug.Log("GAUGE_LAYOUT_VALIDATED " + scene.path + ": " + count + " frame variants, resize, fill and Inspector adjustment preservation");
    }
    /// <summary>確認用プロジェクトで自動実行する入口。成否を終了コードとして返す。</summary>
    public static void ApplyBatch()
    {
        try { Apply(); EditorApplication.Exit(0); }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
}
