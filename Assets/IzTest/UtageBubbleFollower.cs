using System;
using System.Collections.Generic;
using UnityEngine;
using Utage;

public class UtageBubbleFollower : MonoBehaviour
{
    [Serializable]
    public class CharacterTarget
    {
        public string characterLabel;
        public Transform headPoint;
    }

    [Header("宴の吹き出し本体")]
    [SerializeField] private RectTransform bubbleRoot;

    [Header("3D世界を映しているカメラ")]
    [SerializeField] private Camera worldCamera;

    [Header("Canvas")]
    [SerializeField] private Canvas canvas;

    [Header("頭からのズレ")]
    [SerializeField] private Vector2 offset = new Vector2(0, 80);

    [Header("キャラクター")]
    [SerializeField]
    private List<CharacterTarget> characters = new();

    [Header("宴のメッセージウィンドウ")]
    [SerializeField]
    private AdvUguiMessageWindowTMP messageWindowTMP;

    private Transform currentHead;

    // 宴の On Post Change Text から呼ぶ

    // 本文テキスト


    public void OnPostChangeText(AdvMessageWindow window)
    {
        if (window == null) return;

        // 話者IDを取得
        string label = window.CharacterLabel;

        Debug.Log($"話者ID：{label}");

        // TextMeshProから名前とセリフを取得
        if (messageWindowTMP != null)
        {
            Debug.Log($"話者名：{messageWindowTMP.NameTextPro.TextMeshPro.text}");
            Debug.Log($"セリフ：{messageWindowTMP.TextPro.TextMeshPro.text}");
        }
        else
        {
            Debug.LogWarning("MessageWindowTMPが未設定です");
        }

        // 話者に対応するHeadPointを取得
        currentHead = null;

        foreach (CharacterTarget data in characters)
        {
            if (data.characterLabel == label)
            {
                currentHead = data.headPoint;
                break;
            }
        }

        if (currentHead == null)
        {
            Debug.LogWarning($"HeadPointが見つかりません：{label}");
        }
        else
        {
            Debug.Log($"追従先：{currentHead.name}");
        }
    }




    private void LateUpdate()
    {
        if (currentHead == null ||
            worldCamera == null ||
            canvas == null ||
            bubbleRoot == null)
            return;

        // 頭の位置をスクリーン座標に変換
        Vector3 screenPosition =
            worldCamera.WorldToScreenPoint(currentHead.position);

        // カメラの後ろにいる場合
        if (screenPosition.z <= 0)
            return;

        // BubbleRootの親を取得
        RectTransform parentRect =
            bubbleRoot.parent as RectTransform;

        if (parentRect == null)
            return;

        // Overlayの場合はカメラをnullにする
        Camera uiCamera =
            canvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null
            : canvas.worldCamera;

        // スクリーン座標を親Canvasのローカル座標に変換
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentRect,
            screenPosition,
            uiCamera,
            out Vector2 localPosition))
        {
            // Canvasのスケールを考慮して配置
            bubbleRoot.position =
                parentRect.TransformPoint(localPosition + offset);
        }
    }
}
