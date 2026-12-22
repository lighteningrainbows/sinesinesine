using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Utage;

[DefaultExecutionOrder(1000)]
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

    [Header("宴の下部ウィンドウを隠す")]
    [SerializeField] private bool hideUtageMessageWindow = true;

    [Header("宴の下部ウィンドウのCanvasGroup")]
    [SerializeField] private CanvasGroup[] utageWindowGroups;

    [Header("一緒に隠すオブジェクト（名前背景など）")]
    [SerializeField] private GameObject[] utageHideObjects;

    private Transform currentHead;

    private void Awake()
    {
        HideBubble();

        ApplyUtageWindowVisibility();
    }

    // 吹き出しで表示するので、宴の下部ウィンドウは透明にする。
    // コンフィグ読み込みで上書きされる場合があるため毎フレーム適用する。
    private void ApplyUtageWindowVisibility()
    {
        if (hideUtageMessageWindow && utageWindowGroups != null)
        {
            foreach (CanvasGroup group in utageWindowGroups)
            {
                if (group != null)
                {
                    group.alpha = 0f;
                }
            }
        }

        if (hideUtageMessageWindow &&
            messageWindowTMP != null &&
            messageWindowTMP.Engine != null &&
            messageWindowTMP.Engine.Config != null &&
            messageWindowTMP.Engine.Config.MessageWindowTransparency < 1f)
        {
            messageWindowTMP.Engine.Config.MessageWindowTransparency = 1f;
        }

        // メニューを隠しているので、オート送りが残らないようにする
        if (messageWindowTMP != null &&
            messageWindowTMP.Engine != null &&
            messageWindowTMP.Engine.Config != null &&
            messageWindowTMP.Engine.Config.IsAutoBrPage)
        {
            messageWindowTMP.Engine.Config.IsAutoBrPage = false;
        }
    }

    // 吹き出しを隠す。イベント終了時にScenarioTriggerから呼ぶ。
    public void HideBubble()
    {
        currentHead = null;
        if (bubbleRoot != null)
        {
            bubbleRoot.gameObject.SetActive(false);
        }
    }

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
        ApplyUtageWindowVisibility();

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
