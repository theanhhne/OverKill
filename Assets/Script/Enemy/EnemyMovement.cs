using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class EnemyMovement : MonoBehaviour
{
    [SerializeField]
    private float _speed;

    [SerializeField, Range(0f, 0.5f)]
    private float _speedVariance = 0.25f;

    [SerializeField]
    private float _rotationSpeed;

    [SerializeField]
    private float _knockbackDuration = 0.12f;

    [SerializeField, Range(0f, 1f)]
    private float _knockbackResistance = 0f;

    [SerializeField]
    private float _maxKnockbackSpeed = 6f;

    [Header("Né vật cản")]
    [Tooltip("Layer vật cản (Wall). Để Nothing thì tắt tính năng né.")]
    [SerializeField]
    private LayerMask _obstacleMask;

    [Tooltip("Quãng nhìn trước (đơn vị) để phát hiện vật cản.")]
    [SerializeField]
    private float _avoidDistance = 1.2f;

    [Tooltip("Bán kính quét. 0 = tự lấy theo collider của enemy.")]
    [SerializeField]
    private float _avoidRadius = 0f;

    [Tooltip("Hết bị chặn vẫn giữ hướng né thêm chừng này giây, để không quay lại húc vật cản.")]
    [SerializeField]
    private float _avoidHold = 0.35f;

    [Tooltip("Nhân tốc độ quay khi đang né vật cản.")]
    [SerializeField]
    private float _avoidTurnMultiplier = 3f;

    [Tooltip("Tốc độ tối thiểu (tỉ lệ) khi mũi chưa quay đúng hướng. 0.1 = vẫn nhích chậm.")]
    [SerializeField, Range(0f, 1f)]
    private float _minTurnSpeedFactor = 0.1f;

    private Rigidbody2D _rigidbody;
    private PlayerAwareness _playerAwarenessController;
    private Vector2 _targetDirection;
    private float _changeDirectionCooldown;
    private Vector2 _knockbackVelocity;
    private float _actualSpeed;
    private Collider2D _collider;
    private Vector2 _moveDirection;
    private Vector2 _avoidDir;
    private float _avoidTimer;
    private int _avoidSign;

    private void Awake()
    {
        _rigidbody = GetComponent<Rigidbody2D>();
        _playerAwarenessController = GetComponent<PlayerAwareness>();
        _collider = GetComponent<Collider2D>();
        _targetDirection = transform.up;
        _moveDirection = _targetDirection;

        float varianceMultiplier = 1f + Random.Range(-_speedVariance, _speedVariance);
        _actualSpeed = _speed * varianceMultiplier;
    }

    private void FixedUpdate()
    {
        UpdateTargetDirection();
        _moveDirection = AvoidObstacles(_targetDirection);
        RotateTowardsTarget();
        _knockbackVelocity = Vector2.MoveTowards(_knockbackVelocity, Vector2.zero, (_maxKnockbackSpeed / _knockbackDuration) * Time.fixedDeltaTime);
        SetVelocity();
    }

    private void UpdateTargetDirection()
    {
        HandleRandomDirectionChange();
        HandlePlayerTargeting();
        HandleEnemyOutOfBounds();
    }

    private void HandleRandomDirectionChange()
    {
        _changeDirectionCooldown -= Time.deltaTime;

        if (_changeDirectionCooldown <= 0)
        {
            float angleChange = Random.Range(-90f, 90f);
            Quaternion rotation = Quaternion.AngleAxis(angleChange, transform.forward);
            _targetDirection = rotation * _targetDirection;

            _changeDirectionCooldown = Random.Range(1f, 5f);
        }
    }

    private void HandlePlayerTargeting()
    {
        if (_playerAwarenessController.AwareOfPlayer)
        {
            _targetDirection = _playerAwarenessController.DirectionToPlayer;
        }
    }

    // Quay đầu SỚM khi đi lang thang tới gần mép ArenaBounds (trước khi chạm biên),
    // để quái không dồn cục / trượt dọc mép. Việc chặn cứng không cho ra ngoài do StayInArena lo.
    private const float TurnBackMargin = 1.5f;
    private StayInArena _stayInArena;

    private void HandleEnemyOutOfBounds()
    {
        ArenaBounds arena = ArenaBounds.Instance;
        if (arena == null) return;

        if (_stayInArena == null) _stayInArena = GetComponent<StayInArena>();   // gắn sau Awake nên lấy lười
        float inset = (_stayInArena != null ? _stayInArena.Padding : 0f) + TurnBackMargin;
        Vector2 min = arena.Min + Vector2.one * inset;
        Vector2 max = arena.Max - Vector2.one * inset;

        Vector2 position = transform.position;

        if ((position.x < min.x && _targetDirection.x < 0f) ||
            (position.x > max.x && _targetDirection.x > 0f))
        {
            _targetDirection = new Vector2(-_targetDirection.x, _targetDirection.y);
        }

        if ((position.y < min.y && _targetDirection.y < 0f) ||
            (position.y > max.y && _targetDirection.y > 0f))
        {
            _targetDirection = new Vector2(_targetDirection.x, -_targetDirection.y);
        }
    }

    private void RotateTowardsTarget()
    {
        Quaternion targetRotation = Quaternion.LookRotation(transform.forward, _moveDirection);
        // Đang né vật cản thì quay nhanh hơn để mũi kịp hướng theo hướng né.
        float turnSpeed = _rotationSpeed * (_avoidTimer > 0f ? _avoidTurnMultiplier : 1f);
        Quaternion rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, turnSpeed * Time.fixedDeltaTime);

        _rigidbody.SetRotation(rotation);
    }

    // Quét về phía trước; nếu có vật cản thì bẻ hướng chạy trượt dọc theo vật cản.
    // Chọn một bên rồi giữ bên đó cho tới khi thoát, nên không bị rung lắc hay đi vòng mãi.
    private Vector2 AvoidObstacles(Vector2 desired)
    {
        if (_obstacleMask.value == 0 || desired.sqrMagnitude < 0.0001f)
        {
            _avoidTimer = 0f;
            _avoidSign = 0;
            return desired;
        }

        desired.Normalize();

        float radius = _avoidRadius;
        if (radius <= 0f)
        {
            radius = _collider != null
                ? Mathf.Min(_collider.bounds.extents.x, _collider.bounds.extents.y) * 0.9f
                : 0.4f;
        }

        bool holding = _avoidTimer > 0f;
        Vector2 probe = holding ? _avoidDir : desired;

        RaycastHit2D hit = Physics2D.CircleCast(_rigidbody.position, radius, probe, _avoidDistance, _obstacleMask);

        if (hit.collider == null)
        {
            if (!holding)
            {
                _avoidSign = 0;
                return desired;
            }

            _avoidTimer -= Time.fixedDeltaTime;
            return _avoidDir;
        }

        Vector2 normal = hit.normal;
        if (normal.sqrMagnitude < 0.01f) normal = -probe;

        Vector2 tangent = Vector2.Perpendicular(normal);
        if (_avoidSign == 0)
        {
            float dot = Vector2.Dot(tangent, desired);
            _avoidSign = Mathf.Abs(dot) > 0.1f ? (dot > 0f ? 1 : -1) : (Random.value < 0.5f ? 1 : -1);
        }

        _avoidDir = (tangent * _avoidSign + normal * 0.35f).normalized;
        _avoidTimer = _avoidHold;
        return _avoidDir;
    }

    public void ApplyKnockback(Vector2 direction, float strength)
    {
        if (direction.sqrMagnitude < 0.0001f)
        {
            return;
        }

        Vector2 knockback = direction.normalized * strength * (1f - _knockbackResistance);
        _knockbackVelocity = Vector2.ClampMagnitude(_knockbackVelocity + knockback, _maxKnockbackSpeed);
    }

    private void SetVelocity()
    {
        // Giảm tốc khi mũi chưa quay đúng hướng muốn đi, tránh lao thẳng vào vật cản trong lúc đang quay.
        float alignment = Vector2.Dot((Vector2)transform.up, _moveDirection.normalized);
        float speedFactor = Mathf.Clamp(alignment, _minTurnSpeedFactor, 1f);

        _rigidbody.linearVelocity = (Vector2)transform.up * (_actualSpeed * speedFactor) + _knockbackVelocity;
    }
}