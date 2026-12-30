using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class GameUISetup
{
    private static bool rebuildLayouts;
    public const string ThemePath = "Assets/UI/GameUITheme.asset";
    public const string TitleScene = "Assets/Scenes/System/Title.unity";
    public static readonly string[] PlayerScenes = { "Assets/Scenes/System/Boot.unity", "Assets/Scenes/Game/ExplorationArea.unity" };

    [MenuItem("Tools/UI/Apply Supplied UI To Game")]
    public static void Apply()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        AssetDatabase.Refresh();
        foreach (string path in Directory.GetFiles("Assets/UI/Provided", "*.png", SearchOption.AllDirectories)
            .Where(path => !path.Replace('\\', '/').Contains("/DecemberUI/"))) ImportSprite(path);
        var theme = AssetDatabase.LoadAssetAtPath<GameUITheme>(ThemePath);
        if (theme == null) { theme = ScriptableObject.CreateInstance<GameUITheme>(); AssetDatabase.CreateAsset(theme, ThemePath); }
        theme.hideFlags = HideFlags.DontUnloadUnusedAsset;
        if (theme.font == null) theme.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/UI/Fonts/SmartFontUI SDF.asset");
        if (theme.font == null)
        {
            Font source = AssetDatabase.LoadAssetAtPath<Font>("Assets/UI/Fonts/SmartFontUI.otf");
            if (source == null) throw new InvalidOperationException("The supplied SmartFontUI font could not be imported.");
            var font = TMP_FontAsset.CreateFontAsset(source);
            font.name = "SmartFontUI SDF";
            font.isMultiAtlasTexturesEnabled = true;
            AssetDatabase.CreateAsset(font, "Assets/UI/Fonts/SmartFontUI SDF.asset");
            AssetDatabase.AddObjectToAsset(font.material, font);
            foreach (var texture in font.atlasTextures) AssetDatabase.AddObjectToAsset(texture, font);
            string characters = string.Concat(Directory.GetFiles("Assets/Scripts/UI", "*.cs").Select(File.ReadAllText));
            font.TryAddCharacters(new string(characters.Distinct().ToArray()), out _);
            theme.font = font;
        }
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();
        foreach (string scenePath in PlayerScenes)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var player = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PlayerHealth>(true)).Single();
            var old = GameObject.Find("GameUI");
            var existing = old != null ? old.GetComponent<GameUIController>() : null;
            bool hasLayout = existing != null && new SerializedObject(existing).FindProperty("hudRoot").objectReferenceValue != null;
            if (old != null && (rebuildLayouts || !hasLayout)) { UnityEngine.Object.DestroyImmediate(old); old = null; }
            foreach (var legacy in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MonoBehaviour>(true)))
            {
                if (legacy is BossEncounterHUD)
                {
                    legacy.enabled = true;
                    var bossCanvas = legacy.GetComponentInParent<Canvas>();
                    if (bossCanvas != null) bossCanvas.enabled = true;
                    continue;
                }
                if (!(legacy is PlayerHUD || legacy is CompanionHUD || legacy is LockOnCursorUI)) continue;
                legacy.enabled = false;
                var canvas = legacy.GetComponentInParent<Canvas>();
                if (canvas != null) canvas.enabled = false;
            }
            var root = old != null ? old : Canvas("GameUI");
            var controller = root.GetComponent<GameUIController>() ?? root.AddComponent<GameUIController>();
            var settings = new SerializedObject(controller);
            if (settings.FindProperty("theme").objectReferenceValue == null) settings.FindProperty("theme").objectReferenceValue = theme;
            if (settings.FindProperty("player").objectReferenceValue == null) settings.FindProperty("player").objectReferenceValue = player;
            settings.ApplyModifiedPropertiesWithoutUndo();
            if (old == null) controller.BakeLayout();
            EventSystem();
            if (scenePath == PlayerScenes[1])
            {
                Directory.CreateDirectory("Assets/UI/Portraits");
                CapturePortrait(player.transform.Find("PlayerVisual").gameObject, "Player", true);
                var manager = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<CompanionManager>(true)).Single();
                var roster = new SerializedObject(manager).FindProperty("companions");
                for (int i = 0; i < roster.arraySize; i++)
                {
                    var actor = (CompanionController)roster.GetArrayElementAtIndex(i).objectReferenceValue;
                    string key = actor.name.ToLowerInvariant().Contains("tiger") ? "Tiger" : actor.name.ToLowerInvariant().Contains("crab") ? "Crab" : "Bird";
                    CapturePortrait(actor.gameObject, key, false);
                }
            }
            EquipmentSetup.ApplyToScene(scene);
            GameUIBarLayoutSetup.ApplyToScene(scene);
            DecemberUISetup.ConfigureGameplay(controller, theme);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        theme.sprites = Directory.GetFiles("Assets/UI/Provided", "*.png", SearchOption.AllDirectories)
            .Where(path => !path.Replace('\\', '/').Contains("/DecemberUI/"))
            .Concat(Directory.GetFiles("Assets/UI/Portraits", "*.png"))
            .Select(p => AssetDatabase.LoadAssetAtPath<Sprite>(p.Replace('\\', '/'))).Where(s => s != null).ToArray();
        theme.hideFlags = HideFlags.None;
        EditorUtility.SetDirty(theme);
        bool titleExists = File.Exists(TitleScene);
        var titleScene = titleExists ? EditorSceneManager.OpenScene(TitleScene, OpenSceneMode.Single) : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var script = UnityEngine.Object.FindFirstObjectByType<GameUITitle>();
        if (script == null) script = Canvas("TitleUI").AddComponent<GameUITitle>();
        DecemberUISetup.ConfigureTitle(script, theme);
        if (!titleExists)
        {
            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = GameUIElements.Dark;
            camera.gameObject.AddComponent<AudioListener>();
        }
        EventSystem();
        EquipmentSetup.ApplyToScene(titleScene);
        EditorSceneManager.SaveScene(titleScene, TitleScene);
        string[] required = new[] { TitleScene }.Concat(PlayerScenes).ToArray();
        EditorBuildSettings.scenes = required.Select(p => new EditorBuildSettingsScene(p, true))
            .Concat(EditorBuildSettings.scenes.Where(s => !required.Contains(s.path))).ToArray();
        AssetDatabase.SaveAssets();
        EditorSceneManager.OpenScene(PlayerScenes[1]);
        Debug.Log("Supplied UI applied: HUD, live maps, menu, result, save and title.");
    }
    public static void ApplyBatch()
    {
        try { Apply(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    public static void ApplyVolumeImagesBatch()
    {
        try
        {
            AssetDatabase.Refresh();
            foreach (string name in new[] { "Gauge1", "Gauge2" }) ImportSprite("Assets/UI/Provided/オプションUI/オプション/" + name + ".png");
            foreach (string path in PlayerScenes)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                UnityEngine.Object.FindFirstObjectByType<GameUIController>().BakeVolumeMeters();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("SUPPLIED_VOLUME_IMAGES_APPLIED");
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
    // Explicit reset only. Normal Apply preserves existing Inspector layout edits.
    public static void RebuildLayoutBatch()
    {
        try { rebuildLayouts = true; Apply(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        finally { rebuildLayouts = false; }
    }
    public static void ApplyAndValidateCombatBatch()
    {
        try { Apply(); EnemyAlphaValidation.RunPlayerCharacterBatch(); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    private static GameObject Canvas(string name)
    {
        var root = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.layer = LayerMask.NameToLayer("UI");
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = .5f;
        return root;
    }
    private static void EventSystem()
    {
        var events = UnityEngine.Object.FindFirstObjectByType<EventSystem>();
        if (events == null) events = new GameObject("EventSystem").AddComponent<EventSystem>();
        foreach (var module in events.GetComponents<BaseInputModule>()) module.enabled = false;
        var input = events.GetComponent<InputSystemUIInputModule>() ?? events.gameObject.AddComponent<InputSystemUIInputModule>();
        input.enabled = true;
        input.AssignDefaultActions();
        // Pointer events are native; keyboard/gamepad navigation is owned by the menu to avoid double submissions.
        input.move = input.submit = input.cancel = null;
    }
    internal static void ImportSprite(string path, int maxSize = 4096, bool compress = false)
    {
        path = path.Replace('\\', '/');
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.maxTextureSize = maxSize;
        importer.textureCompression = compress ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
    }
    private static void CapturePortrait(GameObject source, string key, bool human)
    {
        string path = "Assets/UI/Portraits/Portrait_" + key + ".png";
        var preview = EditorSceneManager.NewPreviewScene();
        var clone = UnityEngine.Object.Instantiate(source);
        SceneManager.MoveGameObjectToScene(clone, preview);
        clone.SetActive(true);
        clone.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        foreach (Transform child in clone.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 31;
        foreach (var canvas in clone.GetComponentsInChildren<Canvas>(true)) canvas.enabled = false;
        var renderers = clone.GetComponentsInChildren<Renderer>().Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
        Bounds bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        Vector3 target = bounds.center + Vector3.up * bounds.size.y * (human ? .32f : .1f);
        float half = Mathf.Max(.1f, bounds.size.y * (human ? .22f : .55f), human ? 0 : bounds.size.x * .55f);
        var cameraObject = new GameObject("PortraitCamera");
        SceneManager.MoveGameObjectToScene(cameraObject, preview);
        var camera = cameraObject.AddComponent<Camera>();
        camera.scene = preview;
        camera.cameraType = CameraType.Preview;
        camera.orthographic = true;
        camera.orthographicSize = half;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.047f, .094f, .153f, 1);
        camera.cullingMask = 1 << 31;
        camera.transform.position = target + new Vector3(bounds.size.y * .25f, bounds.size.y * .1f, bounds.size.y * 2 + 2);
        camera.transform.LookAt(target);
        var lightObject = new GameObject("PortraitLight");
        SceneManager.MoveGameObjectToScene(lightObject, preview);
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 2f; light.cullingMask = 1 << 31;
        light.transform.rotation = Quaternion.Euler(20, -155, 0);
        var texture = new RenderTexture(256, 256, 24);
        var previous = RenderTexture.active;
        camera.targetTexture = texture;
        camera.Render();
        RenderTexture.active = texture;
        var pixels = new Texture2D(256, 256, TextureFormat.RGBA32, false);
        pixels.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); pixels.Apply();
        File.WriteAllBytes(path, pixels.EncodeToPNG());
        RenderTexture.active = previous;
        camera.targetTexture = null;
        texture.Release(); UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(pixels);
        EditorSceneManager.ClosePreviewScene(preview);
        ImportSprite(path);
    }
}
