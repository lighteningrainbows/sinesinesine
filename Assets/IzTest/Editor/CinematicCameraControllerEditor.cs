// カメラ演出モードをInspectorの排他的なチェック欄で切り替える。
#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace RpgEventSystem
{
    [CustomEditor(typeof(CinematicCameraController))]
    public class CinematicCameraControllerEditor : Editor
    {
        private static readonly string[] Labels =
        {
            "Follow — キャラ追従",
            "MoveToShot — 指定地点へ移動",
            "Fixed Shot — 指定地点で固定",
            "Return — 通常カメラ復帰"
        };

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            SerializedProperty mode = serializedObject.FindProperty("inspectorMode");
            EditorGUILayout.LabelField("カメラ演出モード（手動テスト）", EditorStyles.boldLabel);
            bool changed = false;
            for (int i = 0; i < Labels.Length; i++)
            {
                bool selected = mode.enumValueIndex == i;
                bool next = EditorGUILayout.ToggleLeft(Labels[i], selected);
                // 選択中のチェックは外さず、他を選ぶと自動で切り替える。
                if (next && !selected)
                {
                    mode.enumValueIndex = i;
                    changed = true;
                }
            }
            serializedObject.ApplyModifiedProperties();
            var controller = (CinematicCameraController)target;
            if (changed && Application.isPlaying && controller.isActiveAndEnabled)
                controller.ApplyInspectorMode();

            DrawCharacterSelector(controller);

            EditorGUILayout.HelpBox(Application.isPlaying
                ? "チェックを変えると即実行。下のボタンで同じ演出を再実行できます。"
                : "編集時は選択のみ保存。Play後にチェック変更または実行ボタンでテストしてください。",
                MessageType.Info);
            using (new EditorGUI.DisabledScope(!Application.isPlaying || !controller.isActiveAndEnabled))
            {
                if (GUILayout.Button("選択したモードを実行"))
                    controller.ApplyInspectorMode();
            }
            if (Application.isPlaying)
            {
                EditorGUILayout.LabelField("イベントカメラ", controller.IsEventActive ? "使用中" : "通常カメラ");
                EditorGUILayout.LabelField("現在の追従ID", string.IsNullOrEmpty(controller.CurrentCharacterId) ? "—" : controller.CurrentCharacterId);
            }
            EditorGUILayout.Space();
            DrawDefaultInspector();
        }
        private void DrawCharacterSelector(CinematicCameraController controller)
        {
            serializedObject.Update();
            SerializedProperty targets = serializedObject.FindProperty("characterTargets");
            SerializedProperty selected = serializedObject.FindProperty("selectedCharacterId");
            var ids = new List<string> { "" };
            var labels = new List<string> { "従来の Test Follow Target" };
            bool duplicate = false;
            for (int i = 0; i < targets.arraySize; i++)
            {
                var entry = targets.GetArrayElementAtIndex(i);
                string id = entry.FindPropertyRelative("characterId").stringValue;
                if (string.IsNullOrWhiteSpace(id)) continue;
                if (ids.Contains(id)) { duplicate = true; continue; }
                ids.Add(id);
                labels.Add(id);
            }
            int current = ids.IndexOf(selected.stringValue);
            int index = EditorGUILayout.Popup("手動追従キャラ", Mathf.Max(0, current), labels.ToArray());
            if (current != index) selected.stringValue = ids[index];
            serializedObject.ApplyModifiedProperties();
            if (duplicate) EditorGUILayout.HelpBox("Character IDは重複しない名前にしてください。", MessageType.Warning);
            using (new EditorGUI.DisabledScope(!Application.isPlaying || !controller.isActiveAndEnabled))
            {
                for (int i = 1; i < ids.Count; i++)
                {
                    if (GUILayout.Button(ids[i] + " に切り替え"))
                    {
                        serializedObject.Update();
                        serializedObject.FindProperty("selectedCharacterId").stringValue = ids[i];
                        serializedObject.FindProperty("inspectorMode").enumValueIndex = 0;
                        serializedObject.ApplyModifiedProperties();
                        controller.TestRegisteredCharacter(ids[i]);
                    }
                }
            }
        }

    }
}
#endif
