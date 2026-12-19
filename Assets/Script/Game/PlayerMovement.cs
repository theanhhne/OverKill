using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovement : MonoBehaviour
{
    [SerializeField]
    private float _speed = 4f;

    [SerializeField]
    private float _rotationSpeed;

    [SerializeField]
    [Tooltip("Khoảng cách giữ lại giữa người chơi và mép ArenaBounds (đơn vị world).")]
    private float _boundsPadding = 0.6f;

    [Header("Dash (phím Space)")]
    [SerializeField]
    private bool _dashEnabled = true;

    [SerializeField]
    [Tooltip("Quãng đường lướt (đơn vị world).")]
    private float _dashDistance = 3.5f;

    [SerializeField]
    [Tooltip("Thời gian lướt (giây). Tốc độ lướt = quãng đường / thời gian.")]
    private float _dashDuration = 0.15f;

    [SerializeField]
    [Tooltip("Hồi chiêu tính từ lúc bắt đầu lướt (giây).")]
    private float _dashCooldown = 1.5f;

    // Thời gian hồi dash thật: (gốc + nâng cấp DASH) x perk "Quick Dash".
    // Không bao giờ ngắn hơn thời gian lướt, để không dash liên tục được.
    private float DashCooldown =>
        Mathf.Max(_dashDuration, (_dashCooldown + PlayerStats.DashCooldownBonus) * PlayerStats.DashCooldownMultiplier);

    [SerializeField]
    [Tooltip("Thời gian bất tử kéo dài thêm sau khi lướt xong (giây).")]
    private float _dashExtraInvincibility = 0.05f;

    [SerializeField]
    [Tooltip("Khoảng cách giữa hai ảnh mờ để lại phía sau (giây).")]
    private float _afterimageInterval = 0.03f;

    private Rigidbody2D _rigidbody;
    private Vector2 _movementInput;
    private Vector2 _smoothedMovementInput;
    private Vector2 _movementInputSmoothVelocity;
    private Camera _camera;
    private Animator _animator;
    private float _speedMultiplier = 1f;
    private bool _warnedNoArena;

    private bool _isDashing;
    private float _dashEndTime;
    private float _nextDashTime;
    private float _nextAfterimageTime;
    private Vector2 _dashDirection;
    private SpriteRenderer _bodyRenderer;
    private InvincibilityController _invincibility;

    public bool IsDashing => _isDashing;

    // ---- Hook cho bot playtest (không ảnh hưởng gameplay khi BotControlled = false) ----
    public bool BotControlled { get; set; }
    public Vector2 BotMove { get; set; }
    public Vector2 BotAimPoint { get; set; }
    public void BotDash() { TryDash(); }

    /// 0 = vừa lướt xong, 1 = sẵn sàng lướt lại. Dùng cho thanh hồi chiêu trên HUD.
    public float DashReadyProgress
    {
        get
        {
            float cooldown = DashCooldown;
            if (cooldown <= 0f || Time.time >= _nextDashTime) return 1f;
            return Mathf.Clamp01(1f - (_nextDashTime - Time.time) / cooldown);
        }
    }

    public float SpeedMultiplier
    {
        get => _speedMultiplier;
        set
        {
            _speedMultiplier = Mathf.Max(0f, value);

            if (_animator != null)
            {
                _animator.speed = _speedMultiplier;
            }
        }
    }

    private void Awake()
    {
        _rigidbody = GetComponent<Rigidbody2D>();
        _camera = Camera.main;
        _animator = GetComponent<Animator>();
        _bodyRenderer = GetComponentInChildren<SpriteRenderer>();
        _invincibility = GetComponent<InvincibilityController>();
        _speed += PlayerStats.SpeedBonus;
    }

    private void FixedUpdate()
    {
        if (BotControlled)
        {
            _movementInput = BotMove;
        }

        SetPlayerVelocity();
        SetAnimation();
        RotateTowardsMouse();
    }
    private void SetAnimation()
    {
        bool isMoving = _movementInput != Vector2.zero;
        _animator.SetBool("IsMoving", isMoving);
    }

    private void SetPlayerVelocity()
    {
        _smoothedMovementInput = Vector2.SmoothDamp(
                    _smoothedMovementInput,
                    _movementInput,
                    ref _movementInputSmoothVelocity,
                    0.1f);

        if (_isDashing)
        {
            if (Time.time >= _dashEndTime)
            {
                EndDash();
            }
            else
            {
                _rigidbody.linearVelocity = _dashDirection * (_dashDistance / Mathf.Max(0.01f, _dashDuration));
                SpawnDashAfterimage();
                ConstrainToArena();
                return;
            }
        }

        Vector2 moveDirection = _smoothedMovementInput;

_rigidbody.linearVelocity = moveDirection * (_speed * _speedMultiplier * PlayerStats.MoveSpeedMultiplier);

        ConstrainToArena();
    }

    private void ConstrainToArena()
    {
        ArenaBounds arena = ArenaBounds.Instance;
        if (arena == null)
        {
            if (!_warnedNoArena)
            {
                _warnedNoArena = true;
                Debug.LogWarning("PlayerMovement: không tìm thấy ArenaBounds trong scene, người chơi sẽ không bị giới hạn.", this);
            }
            return;
        }

        Vector2 min = arena.Min + Vector2.one * _boundsPadding;
        Vector2 max = arena.Max - Vector2.one * _boundsPadding;

        Vector2 position = _rigidbody.position;
        Vector2 velocity = _rigidbody.linearVelocity;

        // Chạm biên thì chặn thành phần vận tốc đang đẩy ra ngoài (vẫn trượt dọc theo biên).
        if ((position.x <= min.x && velocity.x < 0f) || (position.x >= max.x && velocity.x > 0f))
        {
            velocity.x = 0f;
        }

        if ((position.y <= min.y && velocity.y < 0f) || (position.y >= max.y && velocity.y > 0f))
        {
            velocity.y = 0f;
        }

        _rigidbody.linearVelocity = velocity;

        // Phòng trường hợp bị đẩy lố (knockback, va chạm) ra ngoài biên.
        Vector2 clamped = new Vector2(
            Mathf.Clamp(position.x, min.x, max.x),
            Mathf.Clamp(position.y, min.y, max.y));

        if (clamped != position)
        {
            _rigidbody.position = clamped;
        }
    }

    // ---------------------------------------------------------------- Dash

    private void OnSprint(InputValue inputValue)
    {
        if (inputValue.isPressed)
        {
            TryDash();
        }
    }

    private void TryDash()
    {
        if (!_dashEnabled || _isDashing || Time.time < _nextDashTime || _rigidbody == null)
        {
            return;
        }

        // Game đang dừng (Pause, pop-up booster, chọn perk): Space dùng để đóng pop-up, không được lướt.
        if (Mathf.Approximately(Time.timeScale, 0f))
        {
            return;
        }

        Vector2 direction = BotControlled ? BotMove : _movementInput;

        // Đứng yên thì lướt về phía đang ngắm.
        if (direction.sqrMagnitude < 0.01f)
        {
            direction = GetAimDirection();
        }

        if (direction.sqrMagnitude < 0.0001f)
        {
            return;
        }

        _dashDirection = direction.normalized;
        _isDashing = true;
        _dashEndTime = Time.time + _dashDuration;
        _nextDashTime = Time.time + Mathf.Max(DashCooldown, _dashDuration);
        _nextAfterimageTime = 0f;

        // Bất tử trong lúc lướt (cộng thêm một chút).
        if (_invincibility != null)
        {
            _invincibility.StartInvincibility(
                _dashDuration + _dashExtraInvincibility,
                new Color(0.6f, 0.9f, 1f, 1f),
                2);
        }

        DashVFX.PlayStart(_rigidbody.position, _dashDirection);
    }

    private void EndDash()
    {
        _isDashing = false;

        // Tránh bị giật: tiếp tục từ hướng đang bấm thay vì giá trị cũ trước khi lướt.
        _smoothedMovementInput = _movementInput;
        _movementInputSmoothVelocity = Vector2.zero;

        DashVFX.PlayEnd(_rigidbody.position, _dashDirection);
    }

    private void SpawnDashAfterimage()
    {
        if (_bodyRenderer == null || Time.time < _nextAfterimageTime)
        {
            return;
        }

        _nextAfterimageTime = Time.time + Mathf.Max(0.01f, _afterimageInterval);
        DashVFX.SpawnAfterimage(_bodyRenderer);
    }

    private Vector2 GetAimDirection()
    {
        if (BotControlled)
        {
            Vector2 toAim = BotAimPoint - _rigidbody.position;
            return toAim.sqrMagnitude > 0.0001f ? toAim.normalized : (Vector2)transform.up;
        }

        if (Mouse.current != null && _camera != null)
        {
            Vector2 mouseScreen = Mouse.current.position.ReadValue();
            Vector3 mouseWorld = _camera.ScreenToWorldPoint(new Vector3(
                mouseScreen.x, mouseScreen.y, Mathf.Abs(_camera.transform.position.z)));

            Vector2 toMouse = (Vector2)mouseWorld - _rigidbody.position;
            if (toMouse.sqrMagnitude > 0.0001f)
            {
                return toMouse.normalized;
            }
        }

        return transform.up;
    }

    private void RotateInDirectionOfInput()
    {
        if (_movementInput != Vector2.zero)
        {
            Quaternion targetRotation = Quaternion.LookRotation(transform.forward, _smoothedMovementInput);
            Quaternion rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, _rotationSpeed * Time.deltaTime);

            _rigidbody.MoveRotation(rotation);
        }
    }
    private void RotateTowardsMouse()
{
    Vector2 direction;

    if (BotControlled)
    {
        direction = BotAimPoint - _rigidbody.position;
    }
    else
    {
        if (Mouse.current == null || _camera == null) return;

        Vector2 mouseScreen = Mouse.current.position.ReadValue();
        Vector3 mouseWorld = _camera.ScreenToWorldPoint(new Vector3(
            mouseScreen.x, mouseScreen.y, Mathf.Abs(_camera.transform.position.z)));

        direction = (Vector2)mouseWorld - _rigidbody.position;
    }

    if (direction.sqrMagnitude < 0.0001f) return;

    Quaternion target = Quaternion.LookRotation(Vector3.forward, direction);
    Quaternion rotation = Quaternion.RotateTowards(
        transform.rotation, target, _rotationSpeed * Time.fixedDeltaTime);

    _rigidbody.MoveRotation(rotation);
}

    private void OnMove(InputValue inputValue)
{
    _movementInput = inputValue.Get<Vector2>();

    if (_movementInput != Vector2.zero)
    {
        TutorialManager.Instance?.NotifyMovement();
    }
}
    private void OnDisable()
{
    _isDashing = false;
    _movementInput = Vector2.zero;
    _smoothedMovementInput = Vector2.zero;
    _movementInputSmoothVelocity = Vector2.zero;

    if (_rigidbody != null)
    {
        _rigidbody.linearVelocity = Vector2.zero;
    }

    if (_animator != null)
    {
        _animator.SetBool("IsMoving", false);
    }
}
}