// 通常カメラを一時停止し、イベント用の追従・指定地点移動・画面揺れ・復帰を行う。
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RpgEventSystem
{
    [DefaultExecutionOrder(50)]
    public class CinematicCameraController : MonoBehaviour
    {
        public enum ShotSide { Left, Center, Right }
        public enum InspectorCameraMode { Follow, MoveToShot, FixedShot, Return }
        public enum FollowSwitch { Smooth, Cut, Duration }
        public enum SpeakerMode { Manual, AutoSpeaker }

        [Serializable]
        public class CharacterTarget
        {
            public string characterId;
            public Transform target;
            public ShotSide side = ShotSide.Center;
        }

        [Header("複数キャラクター登録")]
        [SerializeField] private List<CharacterTarget> characterTargets = new();
        [SerializeField] private SpeakerMode speakerMode = SpeakerMode.Manual;
        [SerializeField] private FollowSwitch followSwitch = FollowSwitch.Smooth;
        [Min(0f)] [SerializeField] private float switchSeconds = 1.5f;
        [SerializeField, HideInInspector] private string selectedCharacterId = "";

        public bool AutoSpeakerEnabled => speakerMode == SpeakerMode.AutoSpeaker;
        public string CurrentCharacterId { get; private set; } = "";
        private bool returning;
        private bool durationFollow;
        private float switchElapsed, switchDuration, switchStartFov;
        private Vector3 switchStartPosition;
        private Quaternion switchStartRotation;

        [SerializeField, HideInInspector]
        private InspectorCameraMode inspectorMode = InspectorCameraMode.Return;

        [Header("本番の3Dカメラ")]
        [SerializeField] private Camera cam;
        [Tooltip("通常時にカメラを動かすスクリプトのみ登録。Camera本体は登録しない")]
        [SerializeField] private Behaviour[] normalCameraScripts;

        [Header("キャラ追従（指定Transformを基準にしたワールド座標オフセット）")]
        [SerializeField] private Vector3 followOffset = new Vector3(0f, 2.5f, -6f);
        [SerializeField] private Vector3 lookOffset = Vector3.zero;
        [SerializeField] private float sideOffset = 1.5f;
        [Min(0.01f)] [SerializeField] private float followSmoothTime = 0.35f;
        [Min(0.01f)] [SerializeField] private float followRotationRate = 8f;
        [Range(1f, 179f)] [SerializeField] private float followFov = 43f;
        [Min(0.01f)] [SerializeField] private float fovRate = 5f;

        [Header("通常カメラへ復帰")]
        [Min(0f)] [SerializeField] private float returnSeconds = 1f;

        [Header("単体テスト用")]
        [SerializeField] private EventCameraPoint testPoint;
        [SerializeField] private Transform testFollowTarget;
        [SerializeField] private ShotSide testSide = ShotSide.Left;
        [Min(0f)] [SerializeField] private float testShakeSeconds = 0.5f;
        [Min(0f)] [SerializeField] private float testShakeStrength = 0.08f;

        public bool IsEventActive { get; private set; }
        private Transform followTarget;
        private ShotSide followSide;
        private Vector3 savedPosition, stablePosition, velocity;
        private Quaternion savedRotation, stableRotation;
        private float savedFov, stableFov;
        private Behaviour[] savedScripts;
        private bool[] savedEnabled;
        private int shotVersion, shakeVersion;
        private float shakeUntil, shakeStrength;

        // イベント開始前の通常カメラと制御スクリプトの状態を保存する。
        public bool BeginEvent()
        {
            if (IsEventActive) return cam != null;
            if (cam == null) cam = GetComponent<Camera>();
            if (cam == null) { Debug.LogError("3D Cameraを登録してください。", this); return false; }
            savedPosition = stablePosition = cam.transform.position;
            savedRotation = stableRotation = cam.transform.rotation;
            savedFov = stableFov = cam.fieldOfView;
            savedScripts = normalCameraScripts == null ? new Behaviour[0] : (Behaviour[])normalCameraScripts.Clone();
            savedEnabled = new bool[savedScripts.Length];
            for (int i = 0; i < savedScripts.Length; i++)
                if (savedScripts[i] != null) savedEnabled[i] = savedScripts[i].enabled;
            for (int i = 0; i < savedScripts.Length; i++)
            {
                Behaviour script = savedScripts[i];
                if (script != null && script != this && !(script is Camera) && !(script is AudioListener))
                    script.enabled = false;
            }
            followTarget = null;
            velocity = Vector3.zero;
            returning = false;
            durationFollow = false;
            CurrentCharacterId = "";
            IsEventActive = true;
            return true;
        }

        // キャラ本体またはHeadPointを追従し、指定方式で構図を切り替える。
        public void Follow(Transform target, ShotSide side = ShotSide.Center)
        {
            if (target == null || !BeginEvent()) return;
            shotVersion++;
            returning = false;
            CurrentCharacterId = "";
            followTarget = target;
            followSide = side;
            velocity = Vector3.zero;
            durationFollow = followSwitch == FollowSwitch.Duration && switchSeconds > 0f;
            switchElapsed = 0f;
            switchDuration = Mathf.Max(0f, switchSeconds);
            switchStartPosition = stablePosition;
            switchStartRotation = stableRotation;
            switchStartFov = stableFov;
            if (followSwitch == FollowSwitch.Cut ||
                (followSwitch == FollowSwitch.Duration && switchDuration <= 0f))
            {
                GetFollowPose(out stablePosition, out stableRotation);
                stableFov = followFov;
            }
        }

        public void Follow(Transform target, string side)
        {
            Follow(target, side == "Left" ? ShotSide.Left : side == "Right" ? ShotSide.Right : ShotSide.Center);
        }

        // 登録したIDからキャラクターを選ぶ（宴の独自命令からも利用可能）。
        public void FollowCharacter(string characterId)
        {
            CharacterTarget item = FindCharacter(characterId);
            if (item == null || item.target == null)
            {
                Debug.LogWarning($"カメラ追従対象が未登録です: {characterId}", this);
                return;
            }
            Follow(item.target, item.side);
            if (IsEventActive) CurrentCharacterId = item.characterId;
        }

        // 自動話者追従はイベント中だけ有効。未登録・地の文では現在の構図を維持する。
        public void OnSpeakerChanged(string characterId)
        {
            if (!AutoSpeakerEnabled || !IsEventActive || returning) return;
            CharacterTarget item = FindCharacter(characterId);
            if (item == null || item.target == null) return;
            if (followTarget == item.target && followSide == item.side) return;
            FollowCharacter(characterId);
        }

        private CharacterTarget FindCharacter(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || characterTargets == null) return null;
            return characterTargets.Find(x => x != null && x.characterId == id);
        }

        private void GetFollowPose(out Vector3 position, out Quaternion rotation)
        {
            float side = followSide == ShotSide.Left ? -sideOffset : followSide == ShotSide.Right ? sideOffset : 0f;
            position = followTarget.position + followOffset + Vector3.right * side;
            Vector3 direction = followTarget.position + lookOffset - position;
            rotation = direction.sqrMagnitude > .0001f ? Quaternion.LookRotation(direction) : stableRotation;
        }

        // Inspectorで選択した登録済みキャラをすぐ追従する。
        public void TestRegisteredCharacter(string id)
        {
            if (Application.isPlaying && isActiveAndEnabled) FollowCharacter(id);
        }

        // CameraPointの位置と回転へ、Inspectorで指定した時間または速度で移動する。
        public IEnumerator MoveToShot(EventCameraPoint point)
        {
            if (point == null) { Debug.LogWarning("CameraPointが未設定です。", this); yield break; }
            if (!BeginEvent()) yield break;
            returning = false;
            float endFov = point.changeFov ? point.fieldOfView : stableFov;
            bool bySpeed = point.mode == EventCameraPoint.TravelMode.Speed;
            float posTime = bySpeed ? Vector3.Distance(stablePosition, point.transform.position) / Mathf.Max(.01f, point.moveSpeed) : Mathf.Max(0f, point.seconds);
            float rotTime = bySpeed ? Quaternion.Angle(stableRotation, point.transform.rotation) / Mathf.Max(.01f, point.rotationSpeed) : posTime;
            yield return Travel(point.transform.position, point.transform.rotation, endFov, posTime, rotTime, !bySpeed && point.smoothDuration);
        }

        // CameraPointの構図へ瞬時に切り替え、その位置・角度で固定する。
        public void FixedShot(EventCameraPoint point)
        {
            if (point == null) { Debug.LogWarning("CameraPointが未設定です。", this); return; }
            if (!BeginEvent()) return;
            shotVersion++;
            returning = false;
            durationFollow = false;
            CurrentCharacterId = "";
            followTarget = null;
            velocity = Vector3.zero;
            stablePosition = point.transform.position;
            stableRotation = point.transform.rotation;
            if (point.changeFov) stableFov = point.fieldOfView;
        }

        // Inspectorのチェック欄で選んだ演出をPlay中に実行する。
        public void ApplyInspectorMode()
        {
            if (!Application.isPlaying || !isActiveAndEnabled) return;
            switch (inspectorMode)
            {
                case InspectorCameraMode.Follow:
                    if (!string.IsNullOrEmpty(selectedCharacterId))
                    {
                        FollowCharacter(selectedCharacterId);
                        break;
                    }
                    if (testFollowTarget == null)
                    {
                        Debug.LogWarning("Test Follow Targetを登録してください。", this);
                        return;
                    }
                    Follow(testFollowTarget, testSide);
                    break;
                case InspectorCameraMode.MoveToShot:
                    StartCoroutine(MoveToShot(testPoint));
                    break;
                case InspectorCameraMode.FixedShot:
                    FixedShot(testPoint);
                    break;
                case InspectorCameraMode.Return:
                    StartCoroutine(ReturnToOriginal());
                    break;
            }
        }

        // 既存のデモと同様に、Transformと秒数だけでも移動できる。
        public IEnumerator MoveTo(Transform point, float seconds)
        {
            if (point == null || !BeginEvent()) yield break;
            returning = false;
            yield return Travel(point.position, point.rotation, followFov, seconds, seconds, true);
        }

        // イベント開始前のカメラ位置・角度・画角を戻し、通常の制御を再開する。
        public IEnumerator ReturnToOriginal()
        {
            if (!IsEventActive) yield break;
            returning = true;
            shakeVersion++;
            shakeUntil = 0f;
            int expected = shotVersion + 1;
            yield return Travel(savedPosition, savedRotation, savedFov, returnSeconds, returnSeconds, true);
            if (shotVersion == expected && IsEventActive) RestoreImmediately();
        }

        // 移動と回転を別々に補間し、次の演出命令が来たら古い移動を終了する。
        private IEnumerator Travel(Vector3 destination, Quaternion rotation, float fov, float posTime, float rotTime, bool smooth)
        {
            int version = ++shotVersion;
            durationFollow = false;
            CurrentCharacterId = "";
            followTarget = null;
            velocity = Vector3.zero;
            Vector3 startPosition = stablePosition;
            Quaternion startRotation = stableRotation;
            float startFov = stableFov;
            posTime = Mathf.Max(0f, posTime);
            rotTime = Mathf.Max(0f, rotTime);
            float total = Mathf.Max(posTime, rotTime);
            float elapsed = 0f;
            while (elapsed < total)
            {
                if (!IsEventActive || version != shotVersion) yield break;
                elapsed += Time.deltaTime;
                float a = Progress(elapsed, posTime, smooth);
                float b = Progress(elapsed, rotTime, smooth);
                stablePosition = Vector3.Lerp(startPosition, destination, a);
                stableRotation = Quaternion.Slerp(startRotation, rotation, b);
                stableFov = Mathf.Lerp(startFov, fov, Progress(elapsed, total, smooth));
                yield return null;
            }
            if (!IsEventActive || version != shotVersion) yield break;
            stablePosition = destination;
            stableRotation = rotation;
            stableFov = fov;
        }

        private static float Progress(float elapsed, float duration, bool smooth)
        {
            float p = duration <= 0f ? 1f : Mathf.Clamp01(elapsed / duration);
            return smooth ? Mathf.SmoothStep(0f, 1f, p) : p;
        }

        // カメラの基準位置を壊さず、移動・追従と同時に画面を揺らす。
        public IEnumerator Shake(float seconds, float strength)
        {
            if (!BeginEvent()) yield break;
            int version = ++shakeVersion;
            shakeStrength = Mathf.Max(0f, strength);
            shakeUntil = Time.time + Mathf.Max(0f, seconds);
            while (IsEventActive && version == shakeVersion && Time.time < shakeUntil) yield return null;
            if (version == shakeVersion) shakeUntil = 0f;
        }

        // キャラ移動後にカメラを更新し、その後の吹き出し追従に正しい座標を渡す。
        private void LateUpdate()
        {
            if (!IsEventActive || cam == null) return;
            if (followTarget != null)
            {
                GetFollowPose(out Vector3 desired, out Quaternion desiredRotation);
                if (durationFollow)
                {
                    switchElapsed += Time.deltaTime;
                    float p = Progress(switchElapsed, switchDuration, true);
                    stablePosition = Vector3.Lerp(switchStartPosition, desired, p);
                    stableRotation = Quaternion.Slerp(switchStartRotation, desiredRotation, p);
                    stableFov = Mathf.Lerp(switchStartFov, followFov, p);
                    if (switchElapsed >= switchDuration) durationFollow = false;
                }
                else
                {
                    stablePosition = Vector3.SmoothDamp(stablePosition, desired, ref velocity, Mathf.Max(.01f, followSmoothTime));
                    Vector3 direction = followTarget.position + lookOffset - stablePosition;
                    if (direction.sqrMagnitude > .0001f)
                        stableRotation = Quaternion.Slerp(stableRotation, Quaternion.LookRotation(direction), 1f - Mathf.Exp(-followRotationRate * Time.deltaTime));
                    stableFov = Mathf.Lerp(stableFov, followFov, 1f - Mathf.Exp(-fovRate * Time.deltaTime));
                }
            }
            Vector3 offset = Time.time < shakeUntil ? UnityEngine.Random.insideUnitSphere * shakeStrength : Vector3.zero;
            cam.transform.SetPositionAndRotation(stablePosition + offset, stableRotation);
            cam.fieldOfView = stableFov;
        }

        // 強制終了時にもカメラの操作権を通常スクリプトへ返す。
        public void RestoreImmediately()
        {
            if (!IsEventActive) return;
            IsEventActive = false;
            returning = false;
            durationFollow = false;
            CurrentCharacterId = "";
            shotVersion++;
            shakeVersion++;
            shakeUntil = 0f;
            followTarget = null;
            if (cam != null)
            {
                cam.transform.SetPositionAndRotation(savedPosition, savedRotation);
                cam.fieldOfView = savedFov;
            }
            for (int i = 0; i < savedScripts.Length; i++)
                if (savedScripts[i] != null && savedScripts[i] != this && !(savedScripts[i] is Camera) && !(savedScripts[i] is AudioListener))
                    savedScripts[i].enabled = savedEnabled[i];
        }

        private void OnDisable() { RestoreImmediately(); }
        [ContextMenu("Test/Move To Camera Point")]
        private void TestMove() { if (Application.isPlaying) StartCoroutine(MoveToShot(testPoint)); }
        [ContextMenu("Test/Follow Target")]
        private void TestFollow() { if (Application.isPlaying) Follow(testFollowTarget, testSide); }
        [ContextMenu("Test/Fixed Shot")]
        private void TestFixed() { if (Application.isPlaying) FixedShot(testPoint); }
        [ContextMenu("Test/Return To Normal")]
        private void TestReturn() { if (Application.isPlaying) StartCoroutine(ReturnToOriginal()); }
        [ContextMenu("Test/Shake")]
        private void TestShake() { if (Application.isPlaying) StartCoroutine(Shake(testShakeSeconds, testShakeStrength)); }
    }
}
