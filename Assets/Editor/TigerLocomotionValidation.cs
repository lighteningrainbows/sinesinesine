using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>トラの実移動と接地中の足のずれを比較し、装備補正・戦闘・停止時も確認する。</summary>
[InitializeOnLoad]
public static class TigerLocomotionValidation
{
    private const string Pending = "TigerLocomotionValidation.Pending";
    private static readonly List<string> results = new List<string>();
    private static IEnumerator checks;
    private static double deadline;
    private static float next, baselineSlip, correctedSlip;
    static TigerLocomotionValidation() { EditorApplication.playModeStateChanged += OnPlay; }
    [MenuItem("Tools/Companions/Validate Tiger Locomotion")]
    public static void RunBatch()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        results.Clear();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        SessionState.SetBool(Pending, true); EditorApplication.isPlaying = true;
    }
    private static void OnPlay(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
        GameUIController.SuppressModalScreensForValidation = true;
        checks = Run(); deadline = EditorApplication.timeSinceStartup + 120; next = 0;
        Application.logMessageReceived += OnLog; EditorApplication.update += Tick;
    }
    private static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Tiger locomotion validation timed out.");
            if (!EditorApplication.isPlaying || Time.unscaledTime < next) return;
            if (!checks.MoveNext()) { Finish(null); return; }
            next = Time.unscaledTime + (checks.Current is float pause ? pause : .02f);
        }
        catch (Exception error) { Finish(error); }
    }
    private static IEnumerator Run()
    {
        Time.timeScale = 1;
        EditorSceneManager.LoadSceneInPlayMode(GameUISetup.PlayerScenes[1], new LoadSceneParameters(LoadSceneMode.Single));
        yield return .15f;
        foreach (var stage in Object.FindObjectsByType<StageArea>()) stage.enabled = false;
        foreach (var group in Object.FindObjectsByType<EnemySpawnGroup>()) group.gameObject.SetActive(false);
        foreach (var enemy in Object.FindObjectsByType<EnemyController>()) enemy.gameObject.SetActive(false);
        var ui = GameUIController.Instance; ui.enabled = false;
        var player = ui.Player;
        player.GetComponent<PlayerController>().enabled = false;
        player.GetComponent<PlayerCombat>().enabled = false;
        player.GetComponent<PlayerDodge>().enabled = false;
        var playerBody = player.GetComponent<Rigidbody>(); playerBody.isKinematic = true;
        var manager = CompanionManager.Instance; manager.enabled = false;
        var actors = Enumerable.Range(0, manager.GetCompanionCount()).Select(manager.GetCompanion).ToArray();
        foreach (var actor in actors) actor.gameObject.SetActive(false);
        var tiger = actors.Single(a => a.GetComponent<TigerAnimation>() != null); tiger.gameObject.SetActive(true);
        var body = tiger.GetComponent<Rigidbody>(); var animation = tiger.GetComponent<TigerAnimation>();
        var combat = tiger.GetComponent<CompanionCombat>(); var animator = animation.Animator;
        var stats = tiger.GetComponent<RobotRuntimeStats>(); var equipment = tiger.GetComponent<RobotEquipment>();
        var system = EquipmentSystem.Instance; system.Restore(null);
        var origin = new Vector3(70, .51f, 0);
        Place(playerBody, origin + Vector3.forward * 12); tiger.SetPlayer(player.transform); tiger.Deploy(); Place(body, origin);
        combat.enabled = false;
        yield return .15f;

        // 旧動作（歩行1倍速のまま4m/秒）を再現して、実際の足の世界座標のずれを記録する。
        animation.enabled = false; animator.Play("Base Layer.Walk", 0, 0); animator.speed = 1;
        yield return .15f;
        var sample = SampleSlip(tiger, .85f, value => baselineSlip = value);
        while (sample.MoveNext()) yield return sample.Current;
        Check(baselineSlip > 2.5f, "The former walk-at-four-metres behavior reproduces visible foot sliding: " + baselineSlip.ToString("F3") + " m/s");
        Place(body, origin); Place(playerBody, origin + Vector3.forward * 12);
        animation.enabled = true; yield return .2f;
        Check(animation.CurrentMotion == "Run" && Mathf.Abs(body.linearVelocity.z - 4) < .1f, "Normal four-metre following uses Run without changing movement speed");
        Check(Mathf.Abs(animator.speed * animation.RunReferenceSpeed - 4) < .05f, "Run playback matches the measured stance speed");
        sample = SampleSlip(tiger, .85f, value => correctedSlip = value);
        while (sample.MoveNext()) yield return sample.Current;
        Check(correctedSlip < .9f && correctedSlip < baselineSlip * .3f, "Measured planted-foot sliding is reduced: " + correctedSlip.ToString("F3") + " m/s");
        Check(!animator.applyRootMotion, "Root motion remains disabled to avoid duplicate movement");

        var originalData = tiger.RobotData;
        var slowData = Object.Instantiate(originalData);
        var slowSettings = new SerializedObject(slowData); slowSettings.FindProperty("moveSpeed").floatValue = .4f; slowSettings.ApplyModifiedPropertiesWithoutUndo();
        var actorSettings = new SerializedObject(tiger); actorSettings.FindProperty("robotData").objectReferenceValue = slowData; actorSettings.ApplyModifiedPropertiesWithoutUndo();
        Place(body, origin); Place(playerBody, origin + Vector3.forward * 8); yield return .2f;
        Check(animation.CurrentMotion == "Walk" && Mathf.Abs(animator.speed * animation.WalkReferenceSpeed - .4f) < .02f, "Slow real movement retains Walk with a matching playback rate");
        actorSettings.Update(); actorSettings.FindProperty("robotData").objectReferenceValue = originalData; actorSettings.ApplyModifiedPropertiesWithoutUndo(); Object.Destroy(slowData);

        foreach (var slot in new[] { EquipmentSlot.Attack, EquipmentSlot.Defense })
            system.Grant(new EquipmentItem { slot = slot, typeId = "Beast", stat = EquipmentStat.MoveSpeed, multiplierTenths = 13 });
        var moveItems = system.Items.Select(s => s.item).ToArray();
        Check(system.TryEquip(equipment, moveItems.Single(i => i.slot == EquipmentSlot.Attack).Id, moveItems.Single(i => i.slot == EquipmentSlot.Defense).Id, out _), "Movement-speed equipment can be assigned");
        Place(body, origin); Place(playerBody, origin + Vector3.forward * 12); yield return .15f;
        Check(body.linearVelocity.z > 6.6f && animator.speed > 2.6f && Mathf.Abs(animator.speed * animation.RunReferenceSpeed - stats.MoveSpeed) < .05f,
            "Both speed bonuses accelerate the footsteps beyond the former two-times cap");
        system.Restore(null);
        foreach (var slot in new[] { EquipmentSlot.Attack, EquipmentSlot.Defense })
            system.Grant(new EquipmentItem { slot = slot, typeId = "Beast", stat = EquipmentStat.Size, multiplierTenths = 13 });
        var sizeItems = system.Items.Select(s => s.item).ToArray();
        Check(system.TryEquip(equipment, sizeItems.Single(i => i.slot == EquipmentSlot.Attack).Id, sizeItems.Single(i => i.slot == EquipmentSlot.Defense).Id, out _), "Size equipment can be assigned");
        Place(body, new Vector3(70, .855f, 0)); Place(playerBody, origin + Vector3.forward * 12); yield return .15f;
        Check(Mathf.Abs(animation.LocomotionScale - 1.69f) < .01f && animator.speed < 1 && Mathf.Abs(animator.speed * animation.RunReferenceSpeed - 4) < .05f,
            "A larger tiger uses a longer stride and slower playback at the same world speed");
        system.Restore(null); equipment.RefreshSize(); stats.EnsureInitialized(); Place(body, origin);
        Place(playerBody, origin + Vector3.forward * 2); yield return .2f;
        Check(animation.CurrentMotion == "Idle" && Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude < .02f, "Stopping ends locomotion rather than leaving the tiger skating in Idle");
        tiger.enabled = false; body.linearVelocity = new Vector3(.01f, 0, 0); yield return .06f;
        Check(animation.CurrentMotion == "Idle", "Tiny contact velocities do not restart walking"); tiger.enabled = true;

        Place(body, origin); Place(playerBody, origin + Vector3.forward * 12); yield return .15f;
        animator.Play("Base Layer.Run", 0, .45f); animator.Update(0);
        var enemyObject = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy/EnemyD.prefab"), origin + Vector3.forward * 8, Quaternion.identity);
        enemyObject.GetComponent<EnemyController>().enabled = false; enemyObject.GetComponent<EnemyCombat>().enabled = false;
        tiger.SetLockedTarget(enemyObject.transform); yield return .02f;
        var state = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
        Check(animation.CurrentMotion == "Run_Forward" && Mathf.Repeat(state.normalizedTime, 1) > .3f, "Pursuit changes to Run_Forward without restarting the foot cycle at zero");
        var animatedRoot = tiger.GetComponentsInChildren<Transform>().Single(t => t.name == "Root");
        yield return .15f;
        Check(Mathf.Abs(animatedRoot.localPosition.x) < .001f && Mathf.Abs(animatedRoot.localPosition.z) < .001f, "Forward run stays in place within the collider");
        Time.timeScale = 0; float pausedCycle = animator.GetCurrentAnimatorStateInfo(0).normalizedTime; Vector3 pausedPosition = body.position;
        yield return .15f;
        Check(body.position == pausedPosition && Mathf.Abs(animator.GetCurrentAnimatorStateInfo(0).normalizedTime - pausedCycle) < .001f, "Pause stops both physical travel and the gait cycle"); Time.timeScale = 1;

        Place(enemyObject.GetComponent<Rigidbody>(), body.position + Vector3.forward * .8f); combat.enabled = true;
        float attackDeadline = Time.time + 3;
        while (!combat.IsAttacking && Time.time < attackDeadline) yield return .02f;
        Check(combat.IsAttacking && (animation.CurrentMotion == "Bite" || animation.CurrentMotion == "ClawSwipe") && Mathf.Abs(animator.speed - 1) < .001f,
            "Attacks keep their original playback and impact timing");
        var health = enemyObject.GetComponent<EnemyHealth>(); int hp = health.CurrentHP;
        float hitDeadline = Time.time + 2;
        while (health.CurrentHP == hp && Time.time < hitDeadline) yield return .02f;
        Check(health.CurrentHP < hp && health.CurrentHP > 0, "The actual animated attack still deals damage");
        tiger.FreezeAsPreviousCompanion(); yield return .1f;
        int frozenHP = health.CurrentHP;
        Check(animation.IsHoldingPose && animator.speed == 0 && !combat.IsAttacking, "Switching away freezes the current pose and cancels pending attacks");
        yield return .15f; Check(health.CurrentHP == frozenHP, "A frozen tiger delivers no delayed hit");
        Object.Destroy(enemyObject);
    }
    // 接地付近で足が体に対して後退している区間だけを測る。物理移動とAnimatorの合成後の世界座標を使う。
    private static IEnumerator SampleSlip(CompanionController tiger, float seconds, Action<float> result)
    {
        var feet = tiger.GetComponentsInChildren<Transform>().Where(t => t.name.Contains("Toe.")).ToArray();
        var previous = feet.Select(f => f.position).ToArray();
        var body = tiger.GetComponent<Rigidbody>(); Vector3 bodyBefore = body.position;
        float previousTime = Time.time, until = Time.time + seconds, totalTime = 0, travel = 0; int samples = 0;
        while (Time.time < until)
        {
            yield return .015f;
            float dt = Time.time - previousTime;
            if (dt <= 0) continue;
            float groundLimit = body.position.y - .5f * tiger.transform.lossyScale.y + .065f * tiger.transform.lossyScale.y;
            for (int i = 0; i < feet.Length; i++)
            {
                Vector3 position = feet[i].position;
                float delta = position.z - previous[i].z;
                float relative = delta - (body.position.z - bodyBefore.z);
                if (position.y < groundLimit && previous[i].y < groundLimit && relative < 0)
                { travel += delta; totalTime += dt; samples++; }
                previous[i] = position;
            }
            previousTime = Time.time; bodyBefore = body.position;
        }
        Check(samples >= 12, "Enough real planted-foot samples were collected: " + samples);
        result(Mathf.Abs(travel / Mathf.Max(.001f, totalTime)));
    }
    private static void Place(Rigidbody body, Vector3 position)
    { body.position = position; body.transform.position = position; if (!body.isKinematic) body.linearVelocity = Vector3.zero; Physics.SyncTransforms(); }
    private static void Check(bool passed, string message)
    { if (!passed) throw new InvalidOperationException(message); results.Add("PASS " + message); }
    private static void OnLog(string message, string trace, LogType type)
    {
        if (message.StartsWith("ArgumentOutOfRangeException") && trace.Contains("UnityEditor.Search.SearchDatabase")) return;
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) Finish(new Exception(message + "\n" + trace));
    }
    private static void Finish(Exception error)
    {
        SessionState.SetBool(Pending, false); EditorApplication.update -= Tick; Application.logMessageReceived -= OnLog;
        Time.timeScale = 1; GameUIController.SuppressModalScreensForValidation = false;
        if (error != null) results.Add("FAIL " + error);
        Directory.CreateDirectory(".utmp"); File.WriteAllLines(".utmp/tiger-locomotion-validation.txt", results);
        if (error == null) Debug.Log("TIGER_LOCOMOTION_VALIDATION_PASSED " + results.Count); else Debug.LogError("TIGER_LOCOMOTION_VALIDATION_FAILED " + error);
        if (Application.isBatchMode) EditorApplication.delayCall += () => EditorApplication.Exit(error == null ? 0 : 1);
        else EditorApplication.isPlaying = false;
    }
}
