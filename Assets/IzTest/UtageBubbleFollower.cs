using System;
using System.Collections.Generic;
using TMPro;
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

    [Header("吹き出し本体")]
    [SerializeField] private RectTransform bubbleRoot;

    [Header("吹き出しの本文テキスト")]
    [SerializeField] private TextMeshProUGUI bubbleText;

    [Header("吹き出しの話者名テキスト")]
    [SerializeField] private TextMeshProUGUI speakerText;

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
    public void OnPostChangeText(AdvMessageWindow window)
    {
        if (window == null) return;

        string label = window.CharacterLabel;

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

        // 話者がいない（ナレーション等）ときは吹き出しを隠す
        if (bubbleRoot != null)
        {
            bubbleRoot.gameObject.SetActive(currentHead != null);
        }

        if (currentHead == null)
        {
            Debug.LogWarning($"HeadPointが見つかりません：{label}");
            return;
        }

        SyncText();
    }

    // 宴の名前・本文を吹き出しへコピーする。文字送りの表示文字数も合わせる。
    private void SyncText()
    {
        if (messageWindowTMP == null) return;

        if (speakerText != null && messageWindowTMP.NameTextPro != null)
        {
            speakerText.text = messageWindowTMP.NameTextPro.TextMeshPro.text;
        }

        if (bubbleText != null && messageWindowTMP.TextPro != null)
        {
            TMP_Text source = messageWindowTMP.TextPro.TextMeshPro;
            if (bubbleText.text != source.text)
            {
                bubbleText.text = source.text;
            }
            bubbleText.maxVisibleCharacters = source.maxVisibleCharacters;
        }
    }

    private void LateUpdate()
    {
        if (currentHead == null ||
            worldCamera == null ||
            canvas == null ||
            bubbleRoot == null)
            return;

        // 文字送りを毎フレーム同期
        SyncText();

        Vector3 screenPosition =
            worldCamera.WorldToScreenPoint(currentHead.position);

        if (screenPosition.z <= 0)
            return;

        RectTransform parentRect =
            bubbleRoot.parent as RectTransform;

        if (parentRect == null)
            return;

        Camera uiCamera =
            canvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null
            : canvas.worldCamera;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentRect,
            screenPosition,
            uiCamera,
            out Vector2 localPosition))
        {
            bubbleRoot.position =
                parentRect.TransformPoint(localPosition + offset);
        }
    }
}
