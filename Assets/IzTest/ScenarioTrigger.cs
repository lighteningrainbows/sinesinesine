// 発生条件に応じて宴を再生し、イベント中のプレイヤー操作を停止・復帰する。
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using Utage;
using RpgEventSystem;

public class ScenarioTrigger : MonoBehaviour
{
    public enum TriggerCondition
    {
        SceneStart,
        PlayerEnter,
        Interact,
        Manual
    }

    [Header("宴")]
    [SerializeField] private AdvEngine advEngine;

    [Header("発生条件")]
    [SerializeField] private TriggerCondition condition;

    [Header("追加の発生条件（併用可）")]
    [SerializeField] private bool alsoOnPlayerEnter;
    [SerializeField] private bool alsoOnInteract;
    [SerializeField] private bool alsoOnSceneStart;

    private bool TriggerOnEnter => condition == TriggerCondition.PlayerEnter || alsoOnPlayerEnter;
    private bool TriggerOnInteract => condition == TriggerCondition.Interact || alsoOnInteract;
    private bool TriggerOnStart => condition == TriggerCondition.SceneStart || alsoOnSceneStart;

    [Header("再生するシナリオ")]
    [SerializeField] private string scenarioName;

    [Header("プレイヤー判定")]
    [SerializeField] private string playerTag = "Player";

    [Header("調べる操作")]
    [SerializeField] private InputActionReference interactAction;

    [Header("イベント中に停止するプレイヤー操作")]
    [SerializeField] private Behaviour[] playerControlScripts;

    [Header("イベント中に自動で停止する操作（クラス名）")]
    [SerializeField] private string[] autoLockTypeNames = { "CompanionManager", "LockonManager" };

    [Header("イベントカメラ（任意）")]
    [SerializeField] private CinematicCameraController eventCamera;

    [Header("吹き出し（任意）")]
    [SerializeField] private UtageBubbleFollower bubbleFollower;

    [Header("イベント設定")]
    [SerializeField] private bool playOnce = false;

    [Header("調べるプロンプト表示文")]
    [SerializeField] private string interactPromptText = "E：調べる";

    [Header("進行フラグ（任意）")]
    [SerializeField] private string requiredFlag;
    [SerializeField] private string setFlagOnComplete;

    private bool playerInRange;
    private GameObject promptRoot;
    private bool hasPlayed;
    private bool isScenarioPlaying;

    // イベント開始前のON/OFF状態を保存
    private bool[] previousControlStates;
    private System.Collections.Generic.List<Behaviour> autoLockedScripts;
    private System.Collections.Generic.List<bool> autoLockedStates;

    private void Awake()
    {
        if (advEngine == null)
        {
            advEngine = FindFirstObjectByType<AdvEngine>();
        }
        CreatePrompt();
    }

    private void Start()
    {
        if (TriggerOnStart)
        {
            PlayScenario();
        }
    }

    private void OnEnable()
    {
        if (interactAction != null)
        {
            interactAction.action.Enable();
        }
    }

    private void OnDisable()
    {
        if (interactAction != null)
        {
            interactAction.action.Disable();
        }
    }

    private void Update()
    {
        UpdatePrompt();

        if (!TriggerOnInteract)
            return;

        if (!playerInRange)
            return;

        if (isScenarioPlaying)
            return;

        if (interactAction == null)
            return;

        if (interactAction.action.WasPressedThisFrame())
        {
            PlayScenario();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag(playerTag))
            return;

        if (TriggerOnEnter)
        {
            PlayScenario();
        }

        if (TriggerOnInteract)
        {
            playerInRange = true;

            Debug.Log("調べることができます");
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag(playerTag))
            return;

        if (TriggerOnInteract)
        {
            playerInRange = false;
        }
    }

    public void PlayScenario()
    {
        if (isScenarioPlaying)
            return;

        if (playOnce && hasPlayed)
            return;

        if (!string.IsNullOrEmpty(requiredFlag) && !EventFlags.Get(requiredFlag))
            return;

        if (advEngine == null)
        {
            Debug.LogError("AdvEngineが設定されていません");
            return;
        }

        if (string.IsNullOrEmpty(scenarioName))
        {
            Debug.LogError("Scenario Nameが設定されていません");
            return;
        }

        StartCoroutine(PlayScenarioCoroutine());
    }

    private IEnumerator PlayScenarioCoroutine()
    {
        isScenarioPlaying = true;

        //プレイヤー操作停止
        LockPlayerControls();

        // 自動話者追従を使う場合は、最初のセリフより前にカメラを確保する。
        if (eventCamera != null && eventCamera.AutoSpeakerEnabled)
            eventCamera.BeginEvent();

        //宴シナリオ開始
        advEngine.JumpScenario(scenarioName);
        yield return null;

        //宴のシナリオが終わるまで待つ
        while (!advEngine.IsEndOrPauseScenario)
        {
            yield return null;
        }

        // カメラ演出が使用されていた場合だけ通常カメラへ戻す
        if (eventCamera != null && eventCamera.IsEventActive)
        {
            yield return eventCamera.ReturnToOriginal();
        }

        //吹き出しを消す
        if (bubbleFollower != null)
            bubbleFollower.HideBubble();

        //プレイヤー操作を元に戻す
        UnlockPlayerControls();

        hasPlayed = true;
        isScenarioPlaying = false;

        if (!string.IsNullOrEmpty(setFlagOnComplete))
        {
            EventFlags.Set(setFlagOnComplete, true);
        }
    }

    private void CreatePrompt()
    {
        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null || promptRoot != null) return;

        promptRoot = new GameObject("InteractPrompt", typeof(RectTransform), typeof(Image));
        promptRoot.transform.SetParent(canvas.transform, false);
        RectTransform rect = promptRoot.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.42f, 0.12f);
        rect.anchorMax = new Vector2(0.58f, 0.18f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        Image image = promptRoot.GetComponent<Image>();
        image.color = new Color(0f, 0f, 0f, 0.65f);
        image.raycastTarget = false;

        GameObject textObj = new GameObject("PromptText", typeof(RectTransform));
        textObj.transform.SetParent(promptRoot.transform, false);
        RectTransform textRect = textObj.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;
        TextMeshProUGUI text = textObj.AddComponent<TextMeshProUGUI>();
        text.text = interactPromptText;
        text.fontSize = 30f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
        if (bubbleFollower != null)
        {
            var bubbleText = bubbleFollower.GetComponentInChildren<TextMeshProUGUI>(true);
            if (bubbleText != null) text.font = bubbleText.font;
        }

        promptRoot.SetActive(false);
    }

    private void UpdatePrompt()
    {
        if (promptRoot == null) return;
        bool show = TriggerOnInteract
            && playerInRange
            && !isScenarioPlaying
            && !(playOnce && hasPlayed)
            && (string.IsNullOrEmpty(requiredFlag) || EventFlags.Get(requiredFlag));
        if (promptRoot.activeSelf != show)
        {
            promptRoot.SetActive(show);
        }
    }

    private void LockPlayerControls()
    {
        // 仲間ロボット切り替え等、入力を直接読む操作も止める（他チームのコードは編集しない）
        autoLockedScripts = new System.Collections.Generic.List<Behaviour>();
        autoLockedStates = new System.Collections.Generic.List<bool>();
        if (autoLockTypeNames != null)
        {
            foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (behaviour == null) continue;
                string typeName = behaviour.GetType().Name;
                bool match = false;
                foreach (string name in autoLockTypeNames)
                {
                    if (typeName == name) { match = true; break; }
                }
                if (!match) continue;
                autoLockedScripts.Add(behaviour);
                autoLockedStates.Add(behaviour.enabled);
                behaviour.enabled = false;
            }
        }

        previousControlStates =
            new bool[playerControlScripts == null ? 0 : playerControlScripts.Length];

        for (int i = 0; i < previousControlStates.Length; i++)
        {
            if (playerControlScripts[i] == null)
                continue;

            //元の状態を保存
            previousControlStates[i] =
                playerControlScripts[i].enabled;

            //操作停止
            playerControlScripts[i].enabled = false;
        }
    }

    private void UnlockPlayerControls()
    {
        if (autoLockedScripts != null)
        {
            for (int i = 0; i < autoLockedScripts.Count; i++)
            {
                if (autoLockedScripts[i] != null)
                    autoLockedScripts[i].enabled = autoLockedStates[i];
            }
            autoLockedScripts = null;
            autoLockedStates = null;
        }

        if (previousControlStates == null)
            return;

        for (int i = 0; i < previousControlStates.Length; i++)
        {
            if (playerControlScripts[i] == null)
                continue;

            //イベント前の状態に戻す
            playerControlScripts[i].enabled =
                previousControlStates[i];
        }
    }
}
/// <summary>イベント進行フラグ。PlayerPrefsに保存される。</summary>
public static class EventFlags
{
    public static bool Get(string flag)
    {
        return PlayerPrefs.GetInt("EventFlag_" + flag, 0) != 0;
    }

    public static void Set(string flag, bool value)
    {
        PlayerPrefs.SetInt("EventFlag_" + flag, value ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static void Clear(string flag)
    {
        PlayerPrefs.DeleteKey("EventFlag_" + flag);
        PlayerPrefs.Save();
    }
}
