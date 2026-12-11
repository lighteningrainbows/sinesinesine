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
using Object = UnityEngine.Object;

public static class PlayerCharacterValidation
{
    private static readonly List<InputDevice> paused = new List<InputDevice>();
    private static Keyboard keyboard;
    private static Gamepad gamepad;
    private static InputSettings originalSettings, testSettings;
    private static bool originalBackground;

    public static void ValidateAssets()
    {
        Check(Directory.GetFiles(PlayerCharacterSetup.ModelFolder, "*.fbx").Length == 6 &&
            !File.Exists(PlayerCharacterSetup.ModelFolder + "/Double Leg Takedown - Attacker.fbx"),
            "Player: imports only the six requested FBXs and excludes the takedown");
        for (int i = 0; i < PlayerCharacterSetup.Files.Length; i++)
        {
            string path = PlayerCharacterSetup.ModelFolder + "/" + PlayerCharacterSetup.Files[i] + ".fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            var avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().First();
            Check(avatar.isHuman && avatar.isValid && importer.clipAnimations[0].loopTime == (i < 3) &&
                importer.clipAnimations[0].lockRootPositionXZ == (i == 0), "Player: valid in-place humanoid clip " + PlayerCharacterSetup.States[i]);
        }
        foreach (string path in new[] { "Assets/Scenes/System/Boot.unity", BossEncounterSetup.ScenePath })
        {
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            Check(player.GetComponent<PlayerCharacterAnimation>() != null && player.transform.Find("PlayerVisual") != null &&
                !player.GetComponent<MeshRenderer>().enabled, "Player: authored character replaces capsule in " + path);
            Check(player.GetComponentsInChildren<Collider>(true).Length == 1 && player.GetComponent<CapsuleCollider>() != null &&
                player.GetComponent<Rigidbody>() != null, "Player: stable original body and collider in " + path);
            Check(player.GetComponentInChildren<PlayerCameraBoom>(true) != null,
                "Player: third-person camera authored in " + path);
            var renderers = player.transform.Find("PlayerVisual").GetComponentsInChildren<Renderer>();
            Bounds bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            Check(Mathf.Abs(bounds.size.y - PlayerCharacterSetup.CharacterHeight) < .02f,
                "Player: larger 2.15m character authored in " + path);
        }
    }

    public static IEnumerator RunChecks()
    {
        StartInputs();
        EditorSceneManager.LoadSceneInPlayMode(BossEncounterSetup.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
        yield return .15f;
        foreach (StageArea area in Object.FindObjectsByType<StageArea>()) area.enabled = false;
        foreach (EnemySpawnGroup group in Object.FindObjectsByType<EnemySpawnGroup>()) group.gameObject.SetActive(false);
        foreach (EnemyController enemy in Object.FindObjectsByType<EnemyController>()) enemy.gameObject.SetActive(false);
        CompanionManager manager = CompanionManager.Instance;
        manager.enabled = false;
        for (int i = 0; i < manager.GetCompanionCount(); i++) manager.GetCompanion(i).gameObject.SetActive(false);
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        Rigidbody body = player.GetComponent<Rigidbody>();
        PlayerCombat combat = player.GetComponent<PlayerCombat>();
        PlayerDodge dodge = player.GetComponent<PlayerDodge>();
        PlayerCharacterAnimation animation = player.GetComponent<PlayerCharacterAnimation>();
        Animator animator = animation.Animator;
        PlayerCameraBoom boom = player.GetComponentInChildren<PlayerCameraBoom>();
        Vector3 origin = new Vector3(70, 1.02f, 0);
        Place(body, origin);
        yield return .12f;
        Check(animation.CurrentMotion == "Idle" && animator.isHuman && !animator.applyRootMotion,
            "Player: textured humanoid begins in Idle without root motion");
        Check(animator.GetComponentsInChildren<Renderer>().All(r => r.sharedMaterials.All(m => m != null && m.shader.isSupported && m.mainTexture != null)),
            "Player: every character material has a supported shader and texture");
        Check(boom.CurrentDistance > 3f && Vector3.Dot(boom.ViewCamera.transform.position - boom.transform.position, boom.transform.forward) < -3f,
            "Player: third-person camera follows behind the character");
        Vector3 cameraForward = Vector3.ProjectOnPlane(boom.transform.forward, Vector3.up).normalized;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
        yield return new EnemyAlphaValidation.Until(() => animation.CurrentMotion == "Walk", "Player: movement input selects Walk");
        Vector3 start = body.position;
        yield return .16f;
        Check(Vector3.Dot(body.position - start, cameraForward) > .4f, "Player: walking uses existing physical movement relative to the view");
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
        yield return new EnemyAlphaValidation.Until(() => animation.CurrentMotion == "Run", "Player: forward plus Shift selects Run");
        yield return .06f;
        Check(Vector3.Dot(body.linearVelocity, cameraForward) > 5.5f, "Player: running retains existing speed");
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return new EnemyAlphaValidation.Until(() => animation.CurrentMotion == "Idle", "Player: releasing movement returns to Idle");
        var directions = new[] { new KeyboardState(Key.W), new KeyboardState(Key.D), new KeyboardState(Key.S), new KeyboardState(Key.A),
            new KeyboardState(Key.W, Key.D), new KeyboardState(Key.S, Key.D), new KeyboardState(Key.S, Key.A), new KeyboardState(Key.W, Key.A) };
        var expected = new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left,
            new Vector3(1, 0, 1).normalized, new Vector3(1, 0, -1).normalized,
            new Vector3(-1, 0, -1).normalized, new Vector3(-1, 0, 1).normalized };
        for (int i = 0; i < directions.Length; i++)
        {
            Vector3 worldDirection = Quaternion.LookRotation(cameraForward) * expected[i];
            Place(body, origin);
            InputSystem.QueueStateEvent(keyboard, directions[i]);
            yield return .34f;
            Check(Vector3.Dot(player.transform.forward, worldDirection) > .995f && animation.CurrentMotion == "Walk",
                "Player: walking faces movement direction " + i);
            Vector3 movingFrom = body.position;
            yield return .12f;
            Vector3 moved = Vector3.ProjectOnPlane(body.position - movingFrom, Vector3.up);
            Check(Vector3.Dot(moved.normalized, worldDirection) > .995f && moved.magnitude > .3f &&
                Vector3.Dot(Vector3.ProjectOnPlane(boom.transform.forward, Vector3.up).normalized, cameraForward) > .999f,
                "Player: movement stays straight and camera heading stays steady in direction " + i);
        }
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return .08f;
        Quaternion stoppedRotation = body.rotation;
        yield return .12f;
        Check(Quaternion.Angle(body.rotation, stoppedRotation) < .1f,
            "Player: stopping retains the last walking direction");
        Place(body, origin);
        Check(combat.RequestAttack() && combat.RequestAttack(), "Player: three-stage attack begins with buffered input");
        yield return new EnemyAlphaValidation.Until(() => animation.CurrentMotion == "Attack1", "Player: first combo stage plays supplied Attack1");
        AnimationClip firstClip = Clip(3);
        Check(Mathf.Abs(animator.speed * combat.CurrentSwingDuration - firstClip.length) < .001f,
            "Player: supplied attack is synchronized to existing gameplay timing");
        yield return new EnemyAlphaValidation.Until(() => animation.CurrentMotion == "Attack2", "Player: buffered second stage plays supplied Attack2");
        Check(combat.RequestAttack(), "Player: third stage can be buffered");
        yield return new EnemyAlphaValidation.Until(() => animation.CurrentMotion == "Attack3", "Player: finisher plays supplied Attack3");
        Vector3 finishStart = body.position;
        yield return .06f;
        Capture(boom.ViewCamera, ".utmp/player-character-combo.png");
        yield return new EnemyAlphaValidation.Until(() => !combat.IsAttacking, "Player: animated finisher completes");
        Check(Vector3.ProjectOnPlane(body.position - finishStart, Vector3.up).magnitude < .03f,
            "Player: animation does not move the stationary finisher or its collider");
        combat.CancelCombo();
        Place(body, origin);
        combat.RequestAttack();
        yield return .06f;
        Check(dodge.RequestDodge(1f), "Player: dodge cancels the supplied attack");
        yield return .15f;
        Check(!combat.IsAttacking && animation.CurrentMotion == "Idle" &&
            Quaternion.Angle(player.transform.Find("PlayerVisual").localRotation, Quaternion.identity) > 2f,
            "Player: dodge interrupts attack animation and leans only the visible model");
        Check(player.GetComponentsInChildren<Collider>().Length == 1 && body.rotation == Quaternion.identity,
            "Player: visible dodge lean never tilts the collider");
        yield return new EnemyAlphaValidation.Until(() => !dodge.IsDodging, "Player: dodge returns to normal controls");
        Check(Quaternion.Angle(player.transform.Find("PlayerVisual").localRotation, Quaternion.identity) < .1f,
            "Player: dodge restores model orientation");

        Place(body, origin);
        Transform pitch = boom.transform;
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.SetPositionAndRotation(pitch.position - pitch.forward * 1.2f, pitch.rotation);
        wall.transform.localScale = new Vector3(3, 3, .1f);
        Physics.SyncTransforms();
        yield return .06f;
        Check(boom.CurrentDistance < 1.2f, "Player: camera retracts before hitting a wall");
        wall.transform.position = pitch.position - pitch.forward * .45f;
        Physics.SyncTransforms();
        yield return .06f;
        Check(animator.GetComponentsInChildren<Renderer>().All(r => r.forceRenderingOff),
            "Player: very close camera hides the body to avoid viewing inside the head");
        Object.Destroy(wall);
        yield return .06f;
        Check(boom.CurrentDistance > 3f && animator.GetComponentsInChildren<Renderer>().All(r => !r.forceRenderingOff),
            "Player: camera and visible body recover after leaving the wall");

        InputSystem.QueueStateEvent(gamepad, new GamepadState { rightStick = Vector2.right });
        yield return .25f;
        InputSystem.QueueStateEvent(gamepad, new GamepadState());
        yield return .06f;
        Vector3 orbitForward = Vector3.ProjectOnPlane(boom.transform.forward, Vector3.up).normalized;
        Check(Vector3.Angle(orbitForward, cameraForward) > 10f && Quaternion.Angle(body.rotation, Quaternion.identity) < .1f,
            "Player: right stick orbits the camera without turning the idle body");
        InputSystem.QueueStateEvent(gamepad, new GamepadState { leftStick = new Vector2(.6f, .8f) });
        yield return .34f;
        Vector3 stickDirection = Quaternion.LookRotation(orbitForward) * new Vector3(.6f, 0, .8f);
        Check(Vector3.Dot(player.transform.forward, stickDirection) > .995f &&
            Vector3.Dot(Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).normalized, stickDirection) > .995f,
            "Player: left stick moves and faces relative to the orbited camera");
        InputSystem.QueueStateEvent(gamepad, new GamepadState());
        yield return .08f;
        Vector3 dodgeStart = body.position;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D, Key.LeftShift));
        yield return new EnemyAlphaValidation.Until(() => dodge.IsMoving, "Player: side input still starts a dodge after turning");
        yield return .12f;
        Vector3 dodgeTravel = Vector3.ProjectOnPlane(body.position - dodgeStart, Vector3.up).normalized;
        Check(Vector3.Dot(dodgeTravel, Quaternion.LookRotation(orbitForward) * Vector3.right) > .99f,
            "Player: dodge remains sideways relative to the view after walking turns the character");
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return new EnemyAlphaValidation.Until(() => !dodge.IsDodging, "Player: turned dodge completes");

        player.GetComponent<PlayerController>().enabled = false;
        combat.enabled = false;
        dodge.enabled = false;
        animation.enabled = false;
        body.isKinematic = true;
        var bones = new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftUpperLeg,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.Spine, HumanBodyBones.Head }.Select(animator.GetBoneTransform).ToArray();
        for (int i = 0; i < PlayerCharacterSetup.States.Length; i++)
        {
            animator.speed = 1f;
            animator.Play("Base Layer." + PlayerCharacterSetup.States[i], 0, .1f);
            animator.Update(0f);
            var poses = bones.Select(b => b.localRotation).ToArray();
            animator.Update(Clip(i).length * .3f);
            Check(bones.Where((b, n) => Quaternion.Angle(b.localRotation, poses[n]) > .01f).Any(),
                "Player: " + PlayerCharacterSetup.States[i] + " animates the actual character bones");
        }
        // Check the visible hips, not just the Rigidbody: a baked travelling pose can
        // move away from a perfectly stable collider and snap back at the loop boundary.
        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        foreach (int i in new[] { 1, 2 })
        {
            animator.Play("Base Layer." + PlayerCharacterSetup.States[i], 0, 0f);
            animator.Update(0f);
            Vector3 first = player.transform.InverseTransformPoint(hips.position);
            Vector3 previous = first;
            float excursion = 0f, biggestStep = 0f, seamStep = 0f;
            for (int frame = 1; frame <= 240; frame++)
            {
                animator.Update(Clip(i).length / 120f);
                Vector3 current = player.transform.InverseTransformPoint(hips.position);
                float step = Vector3.ProjectOnPlane(current - previous, Vector3.up).magnitude;
                excursion = Mathf.Max(excursion, Vector3.ProjectOnPlane(current - first, Vector3.up).magnitude);
                biggestStep = Mathf.Max(biggestStep, step);
                if (frame >= 119 && frame <= 122) seamStep = Mathf.Max(seamStep, step);
                previous = current;
            }
            Debug.Log($"Player {PlayerCharacterSetup.States[i]} visible hips: travel={excursion:F4}m, step={biggestStep:F4}m, loop seam={seamStep:F4}m");
            Check(excursion < .25f, "Player: " + PlayerCharacterSetup.States[i] + " stays over the collider across two cycles");
            Check(biggestStep < .06f && seamStep < .06f,
                "Player: " + PlayerCharacterSetup.States[i] + " has no visible backwards snap at the loop seam");
        }
        animator.Play("Base Layer.Idle", 0, 0f);
        animator.Update(0f);
        animator.speed = 0f;
        var preview = new GameObject("PlayerCharacterPreview").AddComponent<Camera>();
        preview.transform.position = player.transform.position + new Vector3(2.4f, 1f, 3.2f);
        preview.transform.LookAt(player.transform.position + Vector3.down * .1f);
        var light = new GameObject("PlayerCharacterLight").AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 2f;
        light.transform.rotation = Quaternion.Euler(40, -30, 0);
        yield return .2f;
        Capture(preview, ".utmp/player-character.png");
        RestoreInputs();
    }

    private static AnimationClip Clip(int index) => AssetDatabase.LoadAllAssetsAtPath(PlayerCharacterSetup.ModelFolder + "/" + PlayerCharacterSetup.Files[index] + ".fbx")
        .OfType<AnimationClip>().Single(c => c.name == PlayerCharacterSetup.States[index]);
    private static void Place(Rigidbody body, Vector3 position)
    {
        if (!body.isKinematic) body.linearVelocity = Vector3.zero;
        body.position = position;
        body.rotation = Quaternion.identity;
        body.transform.SetPositionAndRotation(position, Quaternion.identity);
        Physics.SyncTransforms();
    }
    private static void Capture(Camera camera, string path)
    {
        var target = new RenderTexture(1024, 768, 24);
        var previous = camera.targetTexture;
        camera.targetTexture = target;
        camera.Render();
        RenderTexture.active = target;
        var pixels = new Texture2D(1024, 768, TextureFormat.RGB24, false);
        pixels.ReadPixels(new Rect(0, 0, 1024, 768), 0, 0);
        pixels.Apply();
        File.WriteAllBytes(path, pixels.EncodeToPNG());
        RenderTexture.active = null;
        camera.targetTexture = previous;
        target.Release();
        Object.Destroy(target);
        Object.Destroy(pixels);
    }
    private static void StartInputs()
    {
        originalBackground = Application.runInBackground;
        Application.runInBackground = true;
        originalSettings = InputSystem.settings;
        if (originalSettings == null) originalSettings = ScriptableObject.CreateInstance<InputSettings>();
        // Scene loading can unload a settings object held only by the input manager.
        if (!EditorUtility.IsPersistent(originalSettings)) originalSettings.hideFlags = HideFlags.HideAndDontSave;
        testSettings = Object.Instantiate(originalSettings);
        testSettings.hideFlags = HideFlags.HideAndDontSave;
        testSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        testSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings = testSettings;
        foreach (var device in InputSystem.devices) if (device.enabled) paused.Add(device);
        foreach (var device in paused) InputSystem.DisableDevice(device);
        keyboard = InputSystem.AddDevice<Keyboard>();
        gamepad = InputSystem.AddDevice<Gamepad>();
        EditorApplication.playModeStateChanged += OnPlayMode;
    }
    private static void OnPlayMode(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode) RestoreInputs();
    }
    private static void RestoreInputs()
    {
        EditorApplication.playModeStateChanged -= OnPlayMode;
        if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
        keyboard = null;
        if (gamepad != null && gamepad.added) InputSystem.RemoveDevice(gamepad);
        gamepad = null;
        foreach (var device in paused) if (device.added) InputSystem.EnableDevice(device);
        paused.Clear();
        if (originalSettings != null) InputSystem.settings = originalSettings;
        originalSettings = null;
        if (testSettings != null) Object.Destroy(testSettings);
        testSettings = null;
        Application.runInBackground = originalBackground;
    }
    private static void Check(bool condition, string description) => EnemyAlphaValidation.Check(condition, description);
}
