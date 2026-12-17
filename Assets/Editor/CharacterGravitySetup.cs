using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class CharacterGravitySetup
{
    public static void EnableGravity(Rigidbody body)
    {
        body.isKinematic = false;
        body.useGravity = true;
        body.constraints &= ~RigidbodyConstraints.FreezePositionY;
    }

    public static void AlignPlayerFeet(PlayerController player)
    {
        var visual = player.transform.Find("PlayerVisual");
        var animator = visual != null ? visual.GetComponentInChildren<Animator>() : null;
        if (animator == null) return;
        animator.Rebind();
        animator.Update(0f);
        Physics.SyncTransforms();
        float bottom = VisibleBottom(player.gameObject);
        if (float.IsInfinity(bottom)) throw new InvalidOperationException("No visible player mesh to align.");
        float offset = player.GetComponent<Collider>().bounds.min.y - bottom;
        visual.localPosition += player.transform.InverseTransformVector(Vector3.up * offset);
    }

    [MenuItem("Tools/Physics/Apply Character Gravity And Ground Player Model")]
    public static void Apply()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        // Update existing assets in place. UI, model references and stage layout are retained.
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Enemy" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (root.GetComponent<EnemyController>() == null) continue;
                EnableGravity(root.GetComponent<Rigidbody>());
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        foreach (string path in GameUISetup.PlayerScenes)
        {
            var scene = EditorSceneManager.OpenScene(path);
            foreach (var player in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PlayerController>(true)))
            {
                EnableGravity(player.GetComponent<Rigidbody>());
                AlignPlayerFeet(player);
            }
            foreach (var enemy in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<EnemyController>(true)))
                EnableGravity(enemy.GetComponent<Rigidbody>());
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("CHARACTER_GRAVITY_APPLIED");
    }

    public static void ApplyBatch()
    {
        try { Apply(); EditorApplication.Exit(0); }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    public static float VisibleBottom(GameObject actor)
    {
        float bottom = float.PositiveInfinity;
        foreach (var renderer in actor.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!renderer.enabled || renderer.sharedMesh == null) continue;
            var mesh = new Mesh();
            renderer.BakeMesh(mesh);
            foreach (Vector3 vertex in mesh.vertices)
                bottom = Mathf.Min(bottom, renderer.transform.TransformPoint(vertex).y);
            Object.DestroyImmediate(mesh);
        }
        foreach (var filter in actor.GetComponentsInChildren<MeshFilter>())
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || !renderer.enabled || filter.sharedMesh == null) continue;
            foreach (Vector3 vertex in filter.sharedMesh.vertices)
                bottom = Mathf.Min(bottom, filter.transform.TransformPoint(vertex).y);
        }
        return bottom;
    }

    public static void InspectBatch()
    {
        try
        {
            string report = "";
            foreach (string path in GameUISetup.PlayerScenes)
            {
                var scene = EditorSceneManager.OpenScene(path);
                var player = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PlayerController>(true)).Single();
                var animator = player.GetComponentInChildren<Animator>();
                animator.Rebind();
                animator.Update(0f);
                var collider = player.GetComponent<Collider>();
                Physics.SyncTransforms();
                report += $"{path}: root={player.transform.position}, scale={player.transform.lossyScale}, bodyBottom={collider.bounds.min.y:F4}, visibleBottom={VisibleBottom(player.gameObject):F4}, gravity={player.GetComponent<Rigidbody>().useGravity}\n";
            }
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Enemy" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var actor = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                try
                {
                    var animator = actor.GetComponentInChildren<Animator>();
                    if (animator != null) { animator.Rebind(); animator.Update(0f); }
                    Physics.SyncTransforms();
                    report += $"{path}: bodyBottom={actor.GetComponent<Collider>().bounds.min.y:F4}, visibleBottom={VisibleBottom(actor):F4}, gravity={actor.GetComponent<Rigidbody>().useGravity}\n";
                }
                finally { Object.DestroyImmediate(actor); }
            }
            Directory.CreateDirectory(".utmp");
            File.WriteAllText(".utmp/character-gravity-inspection.txt", report);
            Debug.Log(report);
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
}
