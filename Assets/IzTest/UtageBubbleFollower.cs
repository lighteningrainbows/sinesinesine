using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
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

    [Header("吹き出し画像（後から素材をはめる）")]
    [SerializeField] private Image bubbleImage;

    [Header("下部テキストボックス画像（後から素材をはめる）")]
    [SerializeField] private Sprite narrationBoxSprite;

    [Header("下部テキストボックスの色")]
    [SerializeField] private Color narrationBoxColor = new Color(0f, 0f, 0f, 0.7f);

    [Header("吹き出し自動サイズ")]
    [SerializeField] private bool autoSizeBubble = true;
    [SerializeField] private Vector2 bubblePadding = new Vector2(48f, 72f);
    [SerializeField] private Vector2 bubbleMinSize = new Vector2(220f, 110f);
    [SerializeField] private Vector2 bubbleMaxSize = new Vector2(640f, 320f);

    [Header("吹き出しのしっぽ画像（後から素材をはめる）")]
    [SerializeField] private Sprite bubbleTailSprite;
    [SerializeField] private Vector2 bubbleTailSize = new Vector2(36f, 28f);

    private Transform currentHead;
    private bool isNarration;
    private GameObject narrationRoot;
    private TextMeshProUGUI narrationText;
    private TextMeshProUGUI narrationSpeakerText;
    private RectTransform tailRect;
    private string lastSizedText;

    private void Awake()
    {
        CreateNarrationBox();
        CreateBubbleTail();
        LayoutBubbleTexts();
        HideBubble();

        ApplyUtageWindowVisibility();
    }

    // 地の文・画面外セリフ用の下部テキストボックス。
    // 画像はインスペクターの narrationBoxSprite に後からはめられる。
    private void CreateNarrationBox()
    {
        if (canvas == null || narrationRoot != null) return;

        narrationRoot = new GameObject("NarrationBox", typeof(RectTransform), typeof(Image));
        narrationRoot.transform.SetParent(canvas.transform, false);

        RectTransform rect = narrationRoot.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.1f, 0.03f);
        rect.anchorMax = new Vector2(0.9f, 0.23f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Image image = narrationRoot.GetComponent<Image>();
        image.sprite = narrationBoxSprite;
        image.color = narrationBoxColor;
        image.raycastTarget = false;

        narrationSpeakerText = CreateNarrationText("NarrationSpeakerText", 28f,
            new Vector2(0.03f, 0.72f), new Vector2(0.97f, 0.97f));
        narrationText = CreateNarrationText("NarrationText", 32f,
            new Vector2(0.03f, 0.05f), new Vector2(0.97f, 0.72f));

        narrationRoot.SetActive(false);
    }

    private TextMeshProUGUI CreateNarrationText(string name, float fontSize, Vector2 min, Vector2 max)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(narrationRoot.transform, false);

        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        TextMeshProUGUI text = obj.AddComponent<TextMeshProUGUI>();
        text.fontSize = fontSize;
        text.color = Color.white;
        text.raycastTarget = false;
        if (bubbleText != null) text.font = bubbleText.font;
        return text;
    }

    // 話者の頭を指すしっぽ。画像はインスペクターで後からはめられる。
    private void CreateBubbleTail()
    {
        if (bubbleRoot == null || tailRect != null) return;

        GameObject obj = new GameObject("BubbleTail", typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(bubbleRoot, false);
        obj.transform.SetAsFirstSibling();

        tailRect = obj.GetComponent<RectTransform>();
        tailRect.sizeDelta = bubbleTailSize;
        tailRect.pivot = new Vector2(0.5f, 0.5f);

        Image image = obj.GetComponent<Image>();
        image.sprite = bubbleTailSprite;
        image.color = bubbleImage != null ? bubbleImage.color : Color.white;
        image.raycastTarget = false;
    }

    // 本文と話者名を吹き出しの内側に収まる配置にする
    private void LayoutBubbleTexts()
    {
        if (speakerText != null)
        {
            RectTransform rect = speakerText.rectTransform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(16f, -44f);
            rect.offsetMax = new Vector2(-16f, -8f);
            speakerText.enableWordWrapping = false;
            speakerText.overflowMode = TextOverflowModes.Ellipsis;
        }

        if (bubbleText != null)
        {
            RectTransform rect = bubbleText.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(16f, 12f);
            rect.offsetMax = new Vector2(-16f, -48f);
            bubbleText.enableWordWrapping = true;
            bubbleText.overflowMode = TextOverflowModes.Overflow;
        }
    }

    private void UpdateBubbleSizeAndTail(Vector2 headLocal)
    {
        if (bubbleRoot == null || bubbleText == null) return;

        if (autoSizeBubble && bubbleText.text != lastSizedText)
        {
            lastSizedText = bubbleText.text;
            Vector2 preferred = bubbleText.GetPreferredValues(
                bubbleText.text, bubbleMaxSize.x - bubblePadding.x, 0f);
            float speakerHeight = speakerText != null ? 36f : 0f;
            bubbleRoot.sizeDelta = new Vector2(
                Mathf.Clamp(preferred.x + bubblePadding.x, bubbleMinSize.x, bubbleMaxSize.x),
                Mathf.Clamp(preferred.y + bubblePadding.y + speakerHeight, bubbleMinSize.y, bubbleMaxSize.y));
        }

        if (tailRect == null) return;

        // しっぽを吹き出しの縁に置き、頭の方向へ向ける
        Vector2 toHead = headLocal - (Vector2)bubbleRoot.localPosition;
        Vector2 half = bubbleRoot.sizeDelta * 0.5f;
        Vector2 dir = toHead.normalized;
        float edge = Mathf.Min(
            Mathf.Abs(dir.x) > 0.001f ? half.x / Mathf.Abs(dir.x) : float.MaxValue,
            Mathf.Abs(dir.y) > 0.001f ? half.y / Mathf.Abs(dir.y) : float.MaxValue);
        tailRect.anchoredPosition = dir * edge;
        tailRect.localRotation = Quaternion.Euler(0f, 0f,
            Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
    }

    private void SyncNarrationText()
    {
        if (messageWindowTMP == null) return;

        if (narrationSpeakerText != null && messageWindowTMP.NameTextPro != null)
        {
            narrationSpeakerText.text = messageWindowTMP.NameTextPro.TextMeshPro.text;
        }

        if (narrationText != null && messageWindowTMP.TextPro != null)
        {
            TMP_Text source = messageWindowTMP.TextPro.TextMeshPro;
            if (narrationText.text != source.text)
            {
                narrationText.text = source.text;
            }
            narrationText.maxVisibleCharacters = source.maxVisibleCharacters;
        }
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
    // ExcelのBubbleDirコマンドから呼ばれる。吹き出しの向き（6方向）
    public void SetDirection(string direction)
    {
        switch (direction)
        {
            case "右上": offset = new Vector2(160, 80); break;
            case "右下": offset = new Vector2(160, -80); break;
            case "左上": offset = new Vector2(-160, 80); break;
            case "左下": offset = new Vector2(-160, -80); break;
            case "中上": offset = new Vector2(0, 80); break;
            case "中下": offset = new Vector2(0, -80); break;
            default:
                Debug.LogWarning($"[Bubble] 不明な向きです: {direction}");
                break;
        }
    }

    public void HideBubble()
    {
        currentHead = null;
        isNarration = false;
        if (bubbleRoot != null)
        {
            bubbleRoot.gameObject.SetActive(false);
        }
        if (narrationRoot != null)
        {
            narrationRoot.SetActive(false);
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

        // 話者がいない（地の文・画面外等）ときは下部テキストボックスに出す
        isNarration = currentHead == null;
        if (bubbleRoot != null)
        {
            bubbleRoot.gameObject.SetActive(!isNarration);
        }
        if (narrationRoot != null)
        {
            narrationRoot.SetActive(isNarration);
        }

        if (isNarration)
        {
            SyncNarrationText();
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

        if (isNarration)
        {
            SyncNarrationText();
            return;
        }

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
            UpdateBubbleSizeAndTail(localPosition);
        }
    }
}
