using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Utage;
using RpgEventSystem;

/// <summary>
/// Excel（宴シナリオ）から呼べるイベント用カスタムコマンド。
/// AdvEngine の子オブジェクトに付けること。
///
/// 使い方（シナリオシートの Command 列に書く）:
///   CamShot   Arg1=カメラポイント名（例 CameraPoint1）
///   CamFollow Arg1=キャラ名（例 BOB1）
///   CamShake  Arg1=秒数 Arg2=強さ
///   CharMove  Arg1=キャラ名 Arg2=移動先名（例 Point1） Arg3=秒数
///   CharShow  Arg1=キャラ名
///   CharHide  Arg1=キャラ名
///   BubbleDir Arg1=右上/右下/左上/左下/中上/中下
///   BubbleHide
///   FlagSet   Arg1=フラグ名
///   FlagClear Arg1=フラグ名
///   TextSpeed Arg1=0〜1（1が最速）
///   CharAnim  Arg1=キャラ名 Arg2=モーション名（Animatorのトリガー/ステート） Arg3=待ち秒数（任意）
///   CharFace  Arg1=キャラ名 Arg2=向き先の名前（キャラ/移動先）またはX座標 Arg3=Z座標（座標指定時） Arg4=秒数（任意）
/// 同時実行: CharMove/CharAnim/CamShot/CharFace の最後の引数に「同時」と書くと、
/// 終わるのを待たずに次の行へ進む。歩きながら喋る・複数人が同時に移動する等に使う。
///   例: CharMove BOB1 Point1 3 同時 → 次のセリフが移動中に表示される
///   例: CharMove BOB1 Point1 3 同時 / CharMove BOB2 Point2 3 同時 → 2人同時に移動
/// 暗転・待ち・画面揺れ（全体）は宴標準の FadeOut/FadeIn/Wait/Shake を使う。
/// </summary>
public class EventCommandManager : AdvCustomCommandManager
{
    [Serializable]
    public class NamedTransform
    {
        public string name;
        public Transform target;
    }

    [Serializable]
    public class NamedCameraPoint
    {
        public string name;
        public EventCameraPoint point;
    }

    [Header("イベントカメラ")]
    [SerializeField] private CinematicCameraController eventCamera;

    [Header("吹き出し")]
    [SerializeField] private UtageBubbleFollower bubbleFollower;

    [Header("キャラ名 → Transform")]
    [SerializeField] private List<NamedTransform> characters = new List<NamedTransform>();

    [Header("移動先名 → Transform")]
    [SerializeField] private List<NamedTransform> moveTargets = new List<NamedTransform>();

    [Header("カメラポイント名 → EventCameraPoint")]
    [SerializeField] private List<NamedCameraPoint> cameraPoints = new List<NamedCameraPoint>();

    private static EventCommandManager instance;
    private bool isRunning;

    public override void OnBootInit()
    {
        instance = this;
        AdvCommandParser.OnCreateCustomCommandFromID -= CreateCommand;
        AdvCommandParser.OnCreateCustomCommandFromID += CreateCommand;
    }

    private void CreateCommand(string id, StringGridRow row, AdvSettingDataManager dataManager, ref AdvCommand command)
    {
        switch (id)
        {
            case "CamShot":
            case "CamFollow":
            case "CamShake":
            case "CharMove":
            case "CharShow":
            case "CharHide":
            case "BubbleDir":
            case "BubbleHide":
            case "CharAnim":
            case "CharFace":
            case "TextSpeed":
            case "FlagSet":
            case "FlagClear":
                command = new EventCommand(row, id);
                break;
        }
    }

    private Transform FindCharacter(string name)
    {
        foreach (var c in characters)
        {
            if (c.name == name) return c.target;
        }
        return null;
    }

    private Transform FindMoveTarget(string name)
    {
        foreach (var t in moveTargets)
        {
            if (t.name == name) return t.target;
        }
        return null;
    }

    private EventCameraPoint FindCameraPoint(string name)
    {
        foreach (var p in cameraPoints)
        {
            if (p.name == name) return p.point;
        }
        return null;
    }

    private class EventCommand : AdvCommand
    {
        private readonly string commandId;
        public bool finished;
        public bool parallel;

        public EventCommand(StringGridRow row, string id) : base(row)
        {
            commandId = id;
        }

        public override void DoCommand(AdvEngine engine)
        {
            if (instance == null)
            {
                Debug.LogError("[EventCommand] EventCommandManager が見つかりません");
                return;
            }
            parallel = Arg(2) == "同時" || Arg(3) == "同時" || Arg(4) == "同時" || Arg(5) == "同時";
            instance.StartCoroutine(instance.Run(commandId, this, engine));
        }

        public override bool Wait(AdvEngine engine)
        {
            return !parallel && !finished;
        }

        public string Arg(int index)
        {
            return ParseCellOptional<string>("Arg" + index, "");
        }

        public float ArgFloat(int index, float defaultValue)
        {
            return ParseCellOptional<float>("Arg" + index, defaultValue);
        }
    }

    private static void FaceTowards(Transform character, Vector3 target)
    {
        Vector3 dir = target - character.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.0001f)
        {
            character.rotation = Quaternion.LookRotation(dir.normalized);
        }
    }

    private IEnumerator Run(string id, EventCommand command, AdvEngine engine)
    {
        isRunning = true;
        switch (id)
        {
            case "CamShot":
            {
                var point = FindCameraPoint(command.Arg(1));
                if (point != null && eventCamera != null)
                {
                    yield return eventCamera.MoveToShot(point);
                }
                else
                {
                    Debug.LogWarning($"[EventCommand] CamShot: ポイントが見つかりません {command.Arg(1)}");
                }
                break;
            }
            case "CamFollow":
            {
                if (eventCamera != null)
                {
                    eventCamera.FollowCharacter(command.Arg(1));
                }
                break;
            }
            case "CamShake":
            {
                if (eventCamera != null)
                {
                    yield return eventCamera.Shake(command.ArgFloat(1, 0.5f), command.ArgFloat(2, 0.1f));
                }
                break;
            }
            case "CharMove":
            {
                var character = FindCharacter(command.Arg(1));
                var target = FindMoveTarget(command.Arg(2));
                float seconds = Mathf.Max(0.01f, command.ArgFloat(3, 1f));
                if (character != null && target != null)
                {
                    Vector3 start = character.position;
                    Vector3 end = new Vector3(target.position.x, start.y, target.position.z);
                    FaceTowards(character, end);
                    float elapsed = 0f;
                    while (elapsed < seconds)
                    {
                        elapsed += Time.deltaTime;
                        character.position = Vector3.Lerp(start, end, Mathf.Clamp01(elapsed / seconds));
                        yield return null;
                    }
                    character.position = end;
                }
                else
                {
                    Debug.LogWarning($"[EventCommand] CharMove: キャラか移動先が見つかりません {command.Arg(1)} -> {command.Arg(2)}");
                }
                break;
            }
            case "CharFace":
            {
                var character = FindCharacter(command.Arg(1));
                if (character == null)
                {
                    Debug.LogWarning($"[EventCommand] CharFace: キャラが見つかりません {command.Arg(1)}");
                    break;
                }
                Vector3 lookTarget;
                var named = FindCharacter(command.Arg(2)) ?? FindMoveTarget(command.Arg(2));
                if (named != null)
                {
                    lookTarget = named.position;
                }
                else if (float.TryParse(command.Arg(2), out float x) &&
                         float.TryParse(command.Arg(3), out float z))
                {
                    lookTarget = new Vector3(x, character.position.y, z);
                }
                else
                {
                    Debug.LogWarning($"[EventCommand] CharFace: 向き先が見つかりません {command.Arg(2)}");
                    break;
                }
                float seconds = command.ArgFloat(4, 0f);
                if (seconds > 0f)
                {
                    Quaternion from = character.rotation;
                    Vector3 dir = lookTarget - character.position;
                    dir.y = 0f;
                    if (dir.sqrMagnitude > 0.0001f)
                    {
                        Quaternion to = Quaternion.LookRotation(dir.normalized);
                        float elapsed = 0f;
                        while (elapsed < seconds)
                        {
                            elapsed += Time.deltaTime;
                            character.rotation = Quaternion.Slerp(from, to, Mathf.Clamp01(elapsed / seconds));
                            yield return null;
                        }
                        character.rotation = to;
                    }
                }
                else
                {
                    FaceTowards(character, lookTarget);
                }
                break;
            }
            case "CharShow":
            {
                var character = FindCharacter(command.Arg(1));
                if (character != null) character.gameObject.SetActive(true);
                break;
            }
            case "CharHide":
            {
                var character = FindCharacter(command.Arg(1));
                if (character != null) character.gameObject.SetActive(false);
                break;
            }
            case "BubbleDir":
            {
                if (bubbleFollower != null) bubbleFollower.SetDirection(command.Arg(1));
                break;
            }
            case "BubbleHide":
            {
                if (bubbleFollower != null) bubbleFollower.HideBubble();
                break;
            }
            case "TextSpeed":
            {
                if (engine != null && engine.Config != null)
                {
                    engine.Config.MessageSpeed = Mathf.Clamp01(command.ArgFloat(1, 0.5f));
                }
                break;
            }
            case "FlagSet":
            {
                EventFlags.Set(command.Arg(1), true);
                break;
            }
            case "FlagClear":
            {
                EventFlags.Clear(command.Arg(1));
                break;
            }
            case "CharAnim":
            {
                var character = FindCharacter(command.Arg(1));
                string motion = command.Arg(2);
                float waitSeconds = command.ArgFloat(3, 0f);
                Animator animator = character != null
                    ? character.GetComponentInChildren<Animator>(true)
                    : null;
                if (animator != null && !string.IsNullOrEmpty(motion))
                {
                    bool hasTrigger = false;
                    foreach (var parameter in animator.parameters)
                    {
                        if (parameter.name == motion &&
                            parameter.type == AnimatorControllerParameterType.Trigger)
                        {
                            hasTrigger = true;
                            break;
                        }
                    }
                    if (hasTrigger)
                    {
                        animator.SetTrigger(motion);
                    }
                    else
                    {
                        animator.Play(motion);
                    }
                }
                else
                {
                    Debug.LogWarning($"[EventCommand] CharAnim: Animatorかモーション名が見つかりません {command.Arg(1)} / {motion}");
                }
                if (waitSeconds > 0f)
                {
                    yield return new WaitForSeconds(waitSeconds);
                }
                break;
            }
        }
        command.finished = true;
        isRunning = false;
    }
}
