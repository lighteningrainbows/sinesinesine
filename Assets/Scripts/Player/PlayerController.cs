
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody), typeof(PlayerDodge))]
public class PlayerController : MonoBehaviour
{
    [Header("プレイヤーデータ")]
    [SerializeField] private PlayerData playerData;

    [Header("カメラ")]
    [SerializeField] private Transform cameraTransform;

    [Header("ジャンプ")]
    [SerializeField] private float jumpForce = 5.0f;

    [Header("カメラ感度")]
    [SerializeField] private float cameraSensitivity = 120f;

    [Header("カメラ上下制限")]
    [SerializeField] private float minCameraAngle = -80f;
    [SerializeField] private float maxCameraAngle = 80f;

    private Rigidbody rb;
    private PlayerHealth health;
    private PlayerCombat combat;
    private PlayerDodge dodge;

    private Vector2 moveInput;
    private Vector2 lookInput;

    private bool runInput;
    private bool jumpInput;

    // プレイヤーが走りながら移動しているか
    public bool IsRunning
    {
        get
        {
            return runInput &&
                   moveInput.sqrMagnitude > 0.0001f;
        }
    }

    [SerializeField, Min(0f)] private float turnSpeed = 720f;
    private float cameraPitch;
    private float cameraYaw;
    private Quaternion ViewRotation => Quaternion.Euler(0f, cameraYaw, 0f);

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        // All characters fall normally outside their temporary combat motions.
        rb.isKinematic = false;
        rb.useGravity = true;
        rb.constraints &= ~RigidbodyConstraints.FreezePositionY;
        health = GetComponent<PlayerHealth>();
        combat = GetComponent<PlayerCombat>();
        dodge = GetComponent<PlayerDodge>();
        if (dodge == null) dodge = gameObject.AddComponent<PlayerDodge>();

        cameraYaw = transform.eulerAngles.y;
        if (cameraTransform != null)
        {
            cameraYaw = cameraTransform.eulerAngles.y;
            cameraPitch = cameraTransform.localEulerAngles.x;

            if (cameraPitch > 180f)
                cameraPitch -= 360f;
        }
    }

    private void Update()
    {
        if (GameUIController.BlocksGameplayInput) return;
        ReadInput();
        ReadDodgeInput();
        RotateCamera();
    }

    private void FixedUpdate()
    {
        if (health != null && health.CurrentHP <= 0)
        {
            Vector3 stopped = rb.linearVelocity;
            stopped.x = stopped.z = 0f;
            rb.linearVelocity = stopped;
            jumpInput = false;
            return;
        }
        if ((dodge != null && dodge.ControlsMovement) ||
            (combat != null && combat.ControlsMovement))
        {
            jumpInput = false;
            return;
        }
        Move();

        if (jumpInput)
        {
            Jump();
            jumpInput = false;
        }
    }

    public void SuspendInput()
    {
        moveInput = lookInput = Vector2.zero;
        jumpInput = runInput = false;
        if (!combat.ControlsMovement && !dodge.ControlsMovement)
        {
            Vector3 velocity = rb.linearVelocity;
            velocity.x = velocity.z = 0f;
            rb.linearVelocity = velocity;
        }
    }

    private void ReadInput()
    {
        moveInput = Vector2.zero;
        lookInput = Vector2.zero;
        runInput = false;

        Gamepad pad = Gamepad.current;

        if (pad != null)
        {
            // 左スティック：移動
            moveInput = pad.leftStick.ReadValue();

            // 右スティック：カメラ
            lookInput = pad.rightStick.ReadValue();

            // B：ダッシュ
            runInput = pad.buttonEast.isPressed;

            // A：ジャンプ（押した瞬間）
            if (pad.buttonSouth.wasPressedThisFrame)
                jumpInput = true;
        }


        // キーボード移動（WASD / 矢印キー）
        if (Keyboard.current != null)
        {
            float horizontal = 0f;
            float vertical = 0f;

            if (Keyboard.current.aKey.isPressed)
                horizontal -= 1f;

            if (Keyboard.current.dKey.isPressed)
                horizontal += 1f;

            if (Keyboard.current.sKey.isPressed)
                vertical -= 1f;

            if (Keyboard.current.wKey.isPressed)
                vertical += 1f;

            Vector2 keyboardMove =
                new Vector2(horizontal, vertical);

            if (keyboardMove.sqrMagnitude > 0f)
                moveInput = Vector2.ClampMagnitude(keyboardMove, 1f);
        }

        // マウス視点操作
        if (Mouse.current != null)
        {
            Vector2 mouseDelta = Mouse.current.delta.ReadValue();
            lookInput += mouseDelta * 0.02f;
        }

        // 左Shift：ダッシュ
        if (Keyboard.current != null &&
            Keyboard.current.leftShiftKey.isPressed)
        {
            runInput = true;
        }

        // Space：ジャンプ
        if (Keyboard.current != null &&
            Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            jumpInput = true;
        }
    }

    private void ReadDodgeInput()
    {
        if (dodge == null)
            return;

        // Bボタンまたは左Shiftを押した瞬間
        bool pressed =
            (Gamepad.current != null &&
             Gamepad.current.buttonEast.wasPressedThisFrame) ||
            (Keyboard.current != null &&
             Keyboard.current.leftShiftKey.wasPressedThisFrame);

        // 左右どちらに入力しているか
        int side =
            Mathf.Abs(moveInput.x) >= dodge.LateralThreshold
                ? (moveInput.x > 0 ? 1 : -1)
                : 0;

        // 左右入力中にBボタンを押した場合だけ回避
        if (side != 0 && pressed)
        {
            if (dodge.RequestDodge(side, ViewRotation))
            {
                jumpInput = false;
            }
        }
    }

    private void Move()
    {
        if (playerData == null)
            return;

        float speed = playerData.MoveSpeed;

        if (runInput)
            speed *= 1.5f;

        // Movement uses the camera heading, independently of the character's turn.
        Vector3 direction = ViewRotation * new Vector3(moveInput.x, 0f, moveInput.y);
        direction = Vector3.ClampMagnitude(direction, 1f);
        if (direction.sqrMagnitude > .0001f)
            rb.rotation = Quaternion.RotateTowards(rb.rotation, Quaternion.LookRotation(direction),
                turnSpeed * Time.fixedDeltaTime);

        Vector3 velocity = rb.linearVelocity;

        velocity.x = direction.x * speed;
        velocity.z = direction.z * speed;

        rb.linearVelocity = velocity;
    }

    private void Jump()
    {
        if (!IsGrounded())
            return;

        Vector3 velocity = rb.linearVelocity;
        velocity.y = 0f;
        rb.linearVelocity = velocity;

        rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
    }

    private bool IsGrounded()
    {
        return Physics.Raycast(
            transform.position,
            Vector3.down,
            1.1f
        );
    }

    private void RotateCamera()
    {
        if (cameraTransform == null)
            return;

        float mouseOrStickX = lookInput.x;
        float mouseOrStickY = lookInput.y;

        if ((dodge == null || !dodge.ControlsMovement) &&
            (combat == null || !combat.ControlsMovement))
            cameraYaw += mouseOrStickX * cameraSensitivity * Time.deltaTime;

        cameraPitch -=
            mouseOrStickY * cameraSensitivity * Time.deltaTime;

        cameraPitch = Mathf.Clamp(
            cameraPitch,
            minCameraAngle,
            maxCameraAngle
        );

    }

    private void LateUpdate()
    {
        // CameraPitch is a child of the body: keep its world heading while the body turns.
        if (cameraTransform != null)
            cameraTransform.rotation = Quaternion.Euler(cameraPitch, cameraYaw, 0f);
    }
}