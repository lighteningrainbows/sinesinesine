using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Exercise authored bodies against actual physics, including removing their support.
public static class CharacterGravityValidation
{
    public static IEnumerator RunChecks()
    {
        foreach (string scenePath in GameUISetup.PlayerScenes)
        {
            EditorSceneManager.LoadSceneInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return .15f;
            foreach (var area in Object.FindObjectsByType<StageArea>()) area.enabled = false;
            foreach (var group in Object.FindObjectsByType<EnemySpawnGroup>()) group.gameObject.SetActive(false);
            foreach (var enemy in Object.FindObjectsByType<EnemyController>()) enemy.gameObject.SetActive(false);
            var manager = CompanionManager.Instance;
            manager.enabled = false;
            for (int i = 0; i < manager.GetCompanionCount(); i++) manager.GetCompanion(i).gameObject.SetActive(false);

            var controller = GameObject.FindGameObjectWithTag("Player").GetComponent<PlayerController>();
            controller.enabled = false;
            controller.GetComponent<PlayerCombat>().enabled = false;
            controller.GetComponent<PlayerDodge>().enabled = false;
            var player = controller.GetComponent<Rigidbody>();
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "GravityValidationFloor";
            floor.transform.position = new Vector3(200, -.5f, 200);
            floor.transform.localScale = new Vector3(80, 1, 80);
            Place(player, new Vector3(200, 5, 200));

            var bodies = new List<Rigidbody> { player };
            if (scenePath == GameUISetup.PlayerScenes[0])
            {
                var paths = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Enemy" })
                    .Select(AssetDatabase.GUIDToAssetPath).ToArray();
                int index = 0;
                foreach (string path in paths)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab.GetComponent<EnemyController>() == null) continue;
                    var enemy = Object.Instantiate(prefab, new Vector3(180 + index % 6 * 5, 6, 180 + index / 6 * 5), Quaternion.identity);
                    enemy.GetComponent<EnemyCombat>().enabled = false;
                    bodies.Add(enemy.GetComponent<Rigidbody>());
                    index++;
                }
                Check(index >= 16, "All fifteen robot variants and the boss participate in gravity checks");
            }
            foreach (var body in bodies)
                Check(body.useGravity && !body.isKinematic && (body.constraints & RigidbodyConstraints.FreezePositionY) == 0,
                    body.name + " has gravity and an unlocked vertical axis in " + scenePath);
            yield return .25f;
            foreach (var body in bodies)
                Check(body.linearVelocity.y < -1f, body.name + " accelerates downward while idle");
            yield return 1.1f;
            foreach (var body in bodies)
                Check(Mathf.Abs(body.GetComponent<Collider>().bounds.min.y) < .04f && Mathf.Abs(body.linearVelocity.y) < .2f,
                    body.name + " lands on the physical floor");

            float gap = CharacterGravitySetup.VisibleBottom(controller.gameObject) - player.GetComponent<Collider>().bounds.min.y;
            Check(Mathf.Abs(gap) < .04f, $"Player visible feet meet the floor in {scenePath} (gap={gap:F4}m)");
            float y = player.position.y;
            typeof(PlayerController).GetMethod("Jump", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(controller, null);
            yield return .2f;
            Check(player.position.y > y + .4f, "Player can still jump against gravity in " + scenePath);
            yield return 1f;
            Check(Mathf.Abs(player.position.y - y) < .04f, "Player lands after jumping in " + scenePath);

            // A hovering controller would counteract the fall or rise again after recovery.
            foreach (var body in bodies.Skip(1).Where(b => !b.GetComponent<EnemyHealth>().EnemyData.IsBoss))
                body.GetComponent<EnemyHealth>().TakeDamage(1, body.position - Vector3.forward * 3);
            yield return 1.8f;
            foreach (var body in bodies.Skip(1).Where(b => !b.GetComponent<EnemyHealth>().EnemyData.IsBoss))
                Check(body.useGravity && !body.GetComponent<EnemyController>().IsStaggered &&
                    Mathf.Abs(body.GetComponent<Collider>().bounds.min.y) < .04f,
                    body.name + " stays grounded with gravity after its knockback and recovery");

            floor.GetComponent<Collider>().enabled = false;
            foreach (var body in bodies) body.WakeUp();
            yield return .3f;
            foreach (var body in bodies)
                Check(body.linearVelocity.y < -1f && body.GetComponent<Collider>().bounds.min.y < -.25f,
                    body.name + " falls when its supporting floor disappears");
        }
        var old = SceneManager.GetActiveScene();
        SceneManager.SetActiveScene(SceneManager.CreateScene("CombatValidationAfterGravity"));
        var unload = SceneManager.UnloadSceneAsync(old);
        while (!unload.isDone) yield return .02f;
    }

    private static void Place(Rigidbody body, Vector3 position)
    {
        body.linearVelocity = Vector3.zero;
        body.position = position;
        body.transform.position = position;
        Physics.SyncTransforms();
        body.WakeUp();
    }
    private static void Check(bool passed, string description) => EnemyAlphaValidation.Check(passed, "Gravity: " + description);
}
