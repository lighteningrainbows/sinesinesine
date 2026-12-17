using UnityEngine;

/// <summary>トラの実移動速度に足運びを合わせる。移動自体はCompanionControllerが行う。</summary>
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(CompanionController), typeof(CompanionCombat))]
public class TigerAnimation : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField, Min(0f)] private float blendDuration = .08f;
    [SerializeField, Min(0f)] private float roarDuration = 1.65f;
    [Header("足運びと移動速度の対応")]
    // 現在のモデル寸法で、足が接地中に後ろへ動く速さを実クリップから測定した値。
    [SerializeField, Min(.01f)] private float walkReferenceSpeed = .32f;
    [SerializeField, Min(.01f)] private float runReferenceSpeed = 2.53f;
    [SerializeField, Min(.01f)] private float referenceVisualScale = 1.8376861f;
    [SerializeField, Min(1f)] private float maximumWalkPlayback = 2f;
    [SerializeField, Min(0f)] private float movementThreshold = .08f;
    private CompanionController companion;
    private CompanionCombat combat;
    private RobotRuntimeStats stats;
    private Rigidbody body;
    private Transform visual;
    private bool wasDeployed;
    private int lastAttackSequence;
    private float roarUntil;

    public string CurrentMotion { get; private set; }
    public bool IsHoldingPose { get; private set; }
    public Animator Animator => animator;
    // 装備や親の拡縮で歩幅が変わるので、再生速度にも実際のモデル倍率を反映する。
    public float LocomotionScale => visual != null ? Mathf.Max(.01f, Mathf.Abs(visual.lossyScale.z) / referenceVisualScale) : Mathf.Max(.01f, Mathf.Abs(transform.lossyScale.z));
    public float WalkReferenceSpeed => walkReferenceSpeed * LocomotionScale;
    public float RunReferenceSpeed => runReferenceSpeed * LocomotionScale;

    private void Awake()
    {
        companion = GetComponent<CompanionController>();
        combat = GetComponent<CompanionCombat>();
        stats = GetComponent<RobotRuntimeStats>();
        body = GetComponent<Rigidbody>();
        visual = transform.Find("TigerVisual");
        if (animator == null) animator = GetComponentInChildren<Animator>(true);
        if (animator != null)
        {
            // Root Motionとの二重移動や、ループ終端での位置戻りを起こさない。
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
    }

    private void OnEnable()
    {
        wasDeployed = false;
        lastAttackSequence = -1;
        roarUntil = 0f;
        CurrentMotion = null;
        IsHoldingPose = false;
        if (animator == null) return;
        animator.speed = 1f;
        animator.Rebind();
        animator.Update(0f);
    }

    private void Update()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        bool deployed = companion.IsDeployed;
        if (deployed && !wasDeployed) roarUntil = Time.time + roarDuration;
        wasDeployed = deployed;
        IsHoldingPose = companion.IsFrozenPrevious || companion.IsKnockedBack ||
            (stats != null && stats.CurrentHP <= 0);
        if (IsHoldingPose)
        {
            roarUntil = 0f;
            animator.speed = 0f;
            return;
        }
        // 攻撃・咆哮の速度は歩幅補正から切り離し、命中時刻を変えない。
        animator.speed = 1f;
        if (combat.IsAttacking && combat.CurrentAttackClip != null)
        {
            roarUntil = 0f;
            SetMotion(combat.CurrentAttackClip.name, combat.AttackSequence != lastAttackSequence);
            lastAttackSequence = combat.AttackSequence;
            return;
        }
        Vector3 velocity = body.linearVelocity;
        velocity.y = 0f;
        float speed = velocity.magnitude;
        if (deployed && speed > movementThreshold * LocomotionScale)
        {
            roarUntil = 0f;
            bool chasing = companion.GetCurrentState() == CompanionController.CompanionState.Chasing;
            // 距離やプレイヤーの走行ボタンではなく、トラ自身の実速度で歩き／走りを選ぶ。
            // 一度走り始めたら少し低い速度まで維持し、境界での切り替え連発を防ぐ。
            bool running = CurrentMotion == "Run" || CurrentMotion == "Run_Forward";
            float walkLimit = WalkReferenceSpeed * maximumWalkPlayback * (running ? .8f : 1f);
            string motion = speed <= walkLimit ? "Walk" : chasing ? "Run_Forward" : "Run";
            SetMotion(motion);
            // 歩行クリップは約0.32m/秒、走行は約2.53m/秒。従来の基礎移動速度4で割る計算を使わない。
            float reference = motion == "Walk" ? WalkReferenceSpeed : RunReferenceSpeed;
            animator.speed = Mathf.Max(.01f, speed / Mathf.Max(.01f, reference));
            return;
        }
        // 接触による微小な速度を歩行と誤判定せず、停止中はIdleか出撃時の咆哮を使う。
        SetMotion(deployed && Time.time < roarUntil ? "Roar" : "Idle");
    }

    private static bool IsLocomotion(string motion) => motion == "Walk" || motion == "Run" || motion == "Run_Forward";

    /// <summary>移動モーション同士は足運びの進行率を引き継ぎ、切り替えのたびに足を初期位置へ戻さない。</summary>
    private void SetMotion(string motion, bool restart = false)
    {
        if (!restart && CurrentMotion == motion) return;
        int state = UnityEngine.Animator.StringToHash("Base Layer." + motion);
        if (!animator.HasState(0, state)) return;
        float cycle = 0f;
        bool preserveCycle = !restart && IsLocomotion(CurrentMotion) && IsLocomotion(motion);
        if (preserveCycle)
        {
            AnimatorStateInfo previous = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            cycle = Mathf.Repeat(previous.normalizedTime, 1f);
        }
        if (CurrentMotion == null) animator.Play(state, 0, 0f);
        else
        {
            float duration = 0f;
            if (preserveCycle)
                foreach (var clip in animator.runtimeAnimatorController.animationClips)
                    if (clip.name == motion) { duration = clip.length; break; }
            // FixedTime版の開始位置は秒単位。正規化した進行率に切り替え先クリップ長を掛ける。
            animator.CrossFadeInFixedTime(state, blendDuration, 0, cycle * duration);
        }
        CurrentMotion = motion;
    }

    private void OnDisable()
    {
        if (animator != null) animator.speed = 0f;
        CurrentMotion = null;
        roarUntil = 0f;
        wasDeployed = false;
    }
}
