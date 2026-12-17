using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class PlayerCharacterSetup
{
    public const string ModelFolder = "Assets/Models/PlayerCharacter";
    public const string AnimationFolder = "Assets/Animations/PlayerCharacter";
    public const float CharacterHeight = 2.15f;
    public static readonly string[] Files = { "Anim_Idle", "Anim_walking", "Anim_standardrun", "Anim_1attack", "Anim_2attack", "Anim_3attack" };
    public static readonly string[] States = { "Idle", "Walk", "Run", "Attack1", "Attack2", "Attack3" };

    [MenuItem("Tools/Player/Apply Character And Six Animations")]
    public static void Apply()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        PrepareImports();
        EnsureFolder(AnimationFolder);
        AnimationClip[] clips = Files.Select((f, i) => AssetDatabase.LoadAllAssetsAtPath(ModelFolder + "/" + f + ".fbx")
            .OfType<AnimationClip>().Single(c => c.name == States[i])).ToArray();
        string controllerPath = AnimationFolder + "/Player.controller";
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) ?? AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        var machine = controller.layers[0].stateMachine;
        for (int i = 0; i < States.Length; i++)
        {
            var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == States[i]) ?? machine.AddState(States[i]);
            state.motion = clips[i];
            state.speed = 1f;
            if (i == 0) machine.defaultState = state;
        }
        EditorUtility.SetDirty(controller);
        var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + "/Anim_Idle.fbx");
        foreach (string path in new[] { "Assets/Scenes/System/Boot.unity", BossEncounterSetup.ScenePath })
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var player = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PlayerController>(true)).Single();
            var old = player.transform.Find("PlayerVisual");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var pivot = new GameObject("PlayerVisual").transform;
            pivot.SetParent(player.transform, false);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, scene);
            model.transform.SetParent(pivot, false);
            Bounds bounds = model.GetComponentsInChildren<Renderer>()[0].bounds;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(renderer.bounds);
            float scale = CharacterHeight / bounds.size.y;
            pivot.localScale = Vector3.one * scale;
            // Renderer bounds are world-space; normalize relative to the existing player root.
            Vector3 localCenter = player.transform.InverseTransformPoint(bounds.center);
            float localBottom = bounds.min.y - player.transform.position.y;
            pivot.localPosition = new Vector3(-localCenter.x * scale, -1f - localBottom * scale, -localCenter.z * scale);
            foreach (Transform child in pivot.GetComponentsInChildren<Transform>()) child.gameObject.layer = player.gameObject.layer;
            var animator = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            CharacterGravitySetup.AlignPlayerFeet(player);
            var animation = player.GetComponent<PlayerCharacterAnimation>() ?? player.gameObject.AddComponent<PlayerCharacterAnimation>();
            var settings = new SerializedObject(animation);
            settings.FindProperty("animator").objectReferenceValue = animator;
            settings.FindProperty("visualRoot").objectReferenceValue = pivot;
            var attacks = settings.FindProperty("attacks");
            attacks.arraySize = 3;
            for (int i = 0; i < 3; i++) attacks.GetArrayElementAtIndex(i).objectReferenceValue = clips[i + 3];
            settings.ApplyModifiedPropertiesWithoutUndo();
            var originalRenderer = player.GetComponent<MeshRenderer>();
            if (originalRenderer != null) originalRenderer.enabled = false;
            Camera camera = player.GetComponentInChildren<Camera>(true);
            Transform pitch = player.transform.Find("CameraPitch");
            if (pitch == null)
            {
                pitch = new GameObject("CameraPitch").transform;
                pitch.SetParent(player.transform, false);
            }
            pitch.localPosition = new Vector3(0, .75f, 0);
            pitch.localRotation = Quaternion.Euler(12, 0, 0);
            camera.transform.SetParent(pitch, false);
            camera.transform.localPosition = Vector3.back * 3.2f;
            camera.transform.localRotation = Quaternion.identity;
            camera.nearClipPlane = .05f;
            var playerSettings = new SerializedObject(player);
            playerSettings.FindProperty("cameraTransform").objectReferenceValue = pitch;
            playerSettings.ApplyModifiedPropertiesWithoutUndo();
            var boom = pitch.GetComponent<PlayerCameraBoom>() ?? pitch.gameObject.AddComponent<PlayerCameraBoom>();
            var boomSettings = new SerializedObject(boom);
            boomSettings.FindProperty("viewCamera").objectReferenceValue = camera;
            boomSettings.FindProperty("player").objectReferenceValue = player.transform;
            boomSettings.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Player character, six animations and third-person camera applied to both player scenes.");
    }

    public static void InspectBatch()
    {
        try
        {
            PrepareImports();
            string report = "";
            foreach (string file in Files)
            {
                string path = ModelFolder + "/" + file + ".fbx";
                var assets = AssetDatabase.LoadAllAssetsAtPath(path);
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var avatar = assets.OfType<Avatar>().FirstOrDefault();
                report += file + ": avatar=" + (avatar != null ? $"{avatar.isValid}/{avatar.isHuman}" : "none") +
                    ", renderers=" + model.GetComponentsInChildren<Renderer>().Length + ", clips=" +
                    string.Join(",", assets.OfType<AnimationClip>().Select(c => c.name + ":" + c.length)) + "\n";
                foreach (Material material in assets.OfType<Material>())
                    report += "material=" + material.name + ", shader=" + material.shader.name + ", texture=" + material.mainTexture?.name + "\n";
            }
            Directory.CreateDirectory(".utmp");
            File.WriteAllText(".utmp/player-character-import.txt", report);
            Debug.Log(report);
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    public static void PrepareImports()
    {
        EnsureFolder(ModelFolder + "/Textures");
        for (int i = 0; i < Files.Length; i++)
        {
            string path = ModelFolder + "/" + Files[i] + ".fbx";
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = true;
            var clips = importer.defaultClipAnimations;
            if (clips.Length == 0) throw new InvalidOperationException("No animation in " + path);
            clips[0].name = States[i];
            clips[0].loopTime = i < 3;
            clips[0].loopPose = i < 3;
            clips[0].lockRootRotation = true;
            clips[0].lockRootHeightY = true;
            // Extract authored travel from the pose. applyRootMotion=false then discards it;
            // baking it into the pose makes the body travel forward and snap back each loop.
            clips[0].lockRootPositionXZ = i == 0;
            clips[0].keepOriginalOrientation = true;
            clips[0].keepOriginalPositionY = true;
            clips[0].keepOriginalPositionXZ = true;
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
            if (i == 0 && importer.ExtractTextures(ModelFolder + "/Textures")) importer.SaveAndReimport();
        }
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
