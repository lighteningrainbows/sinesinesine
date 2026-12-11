using UnityEngine;

[DefaultExecutionOrder(100)]
public class PlayerCharacterAnimation : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private AnimationClip[] attacks;
    private Rigidbody body;
    private PlayerCombat combat;
    private PlayerDodge dodge;
    private PlayerController controller;
    private PlayerHealth health;
    private int lastAttackSequence = -1;
    private bool wasDodging;
    private float dodgeStarted;
    private Quaternion restRotation;
    public string CurrentMotion { get; private set; }
    public Animator Animator => animator;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        combat = GetComponent<PlayerCombat>();
        dodge = GetComponent<PlayerDodge>();
        controller = GetComponent<PlayerController>();
        health = GetComponent<PlayerHealth>();
        restRotation = visualRoot.localRotation;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
    }

    private void OnEnable()
    {
        CurrentMotion = null;
        lastAttackSequence = -1;
        wasDodging = false;
        if (animator != null) { animator.speed = 1f; animator.Rebind(); animator.Update(0f); }
    }

    private void Update()
    {
        if (animator == null) return;
        if (health != null && health.CurrentHP <= 0) { animator.speed = 0f; return; }
        animator.speed = 1f;
        if (combat.IsSwinging && combat.ComboStep >= 1 && combat.ComboStep <= 3)
        {
            SetMotion("Attack" + combat.ComboStep, combat.AttackSequence != lastAttackSequence);
            lastAttackSequence = combat.AttackSequence;
            animator.speed = attacks[combat.ComboStep - 1].length / Mathf.Max(.01f, combat.CurrentSwingDuration);
            return;
        }
        if (combat.IsAttacking) { animator.speed = 0f; return; }
        if (dodge.IsDodging) { SetMotion("Idle"); return; }
        Vector3 velocity = body.linearVelocity;
        velocity.y = 0f;
        SetMotion(velocity.sqrMagnitude > .01f ? controller.IsRunning ? "Run" : "Walk" : "Idle");
    }

    private void LateUpdate()
    {
        // No dodge FBX was supplied. Retain the existing visual lean on the child model.
        if (dodge.IsDodging && !wasDodging) dodgeStarted = Time.time;
        wasDodging = dodge.IsDodging;
        float side = Mathf.Sign(Vector3.Dot(body.linearVelocity, transform.right));
        float tilt = dodge.IsMoving ? Mathf.Sin(Mathf.Clamp01((Time.time - dodgeStarted) / dodge.MotionDuration) * Mathf.PI) * -side * 12f : 0f;
        visualRoot.localRotation = restRotation * Quaternion.Euler(0f, 0f, tilt);
    }

    private void SetMotion(string name, bool restart = false)
    {
        if (!restart && CurrentMotion == name) return;
        int hash = UnityEngine.Animator.StringToHash("Base Layer." + name);
        if (CurrentMotion == null) animator.Play(hash, 0, 0f);
        else animator.CrossFadeInFixedTime(hash, .045f, 0, 0f);
        CurrentMotion = name;
    }

    private void OnDisable()
    {
        if (animator != null) animator.speed = 0f;
        if (visualRoot != null) visualRoot.localRotation = restRotation;
        CurrentMotion = null;
    }
}
