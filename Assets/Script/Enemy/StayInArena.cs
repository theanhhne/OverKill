using UnityEngine;

/// Giữ một Rigidbody2D luôn nằm trong ArenaBounds (cách mép một khoảng padding).
/// Chạy SAU mọi script di chuyển khác (DefaultExecutionOrder cao) nên chặn được cả:
///   - EnemyMovement đi lang thang ra mép,
///   - lực đẩy lùi (trúng đạn, nổ rocket, Corpse Blast),
///   - cú lao của Charger (lúc đó EnemyMovement đang tắt).
/// Chạm mép thì bỏ phần vận tốc đang hướng ra ngoài (vẫn trượt dọc mép được); lỡ ra ngoài thì kéo về.
///
/// Mọi quái (có EnemyWaveMember) tự được gắn component này lúc Awake, không cần sửa prefab.
[DefaultExecutionOrder(1000)]
[RequireComponent(typeof(Rigidbody2D))]
public class StayInArena : MonoBehaviour
{
    [Tooltip("Khoảng cách tối thiểu từ tâm quái tới mép đấu trường. Âm = tự tính theo nửa kích thước collider.")]
    [SerializeField] private float _padding = -1f;

    private Rigidbody2D _rb;
    private float _resolvedPadding;

    /// Padding đang dùng (EnemyMovement dùng để quay đầu sớm trước khi chạm mép).
    public float Padding => _resolvedPadding;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();

        _resolvedPadding = _padding;
        if (_resolvedPadding < 0f)
        {
            Collider2D col = GetComponent<Collider2D>();
            _resolvedPadding = col != null
                ? Mathf.Max(col.bounds.extents.x, col.bounds.extents.y)
                : 0.5f;
            _resolvedPadding = Mathf.Clamp(_resolvedPadding, 0.3f, 2f);
        }
    }

    private void FixedUpdate()
    {
        ArenaBounds arena = ArenaBounds.Instance;
        if (arena == null || _rb == null) return;

        Vector2 min = arena.Min + Vector2.one * _resolvedPadding;
        Vector2 max = arena.Max - Vector2.one * _resolvedPadding;
        if (min.x > max.x || min.y > max.y) return;   // đấu trường nhỏ hơn quái, bỏ qua

        Vector2 pos = _rb.position;
        Vector2 vel = _rb.linearVelocity;

        if ((pos.x <= min.x && vel.x < 0f) || (pos.x >= max.x && vel.x > 0f)) vel.x = 0f;
        if ((pos.y <= min.y && vel.y < 0f) || (pos.y >= max.y && vel.y > 0f)) vel.y = 0f;
        _rb.linearVelocity = vel;

        Vector2 clamped = new Vector2(Mathf.Clamp(pos.x, min.x, max.x), Mathf.Clamp(pos.y, min.y, max.y));
        if (clamped != pos) _rb.position = clamped;
    }
}
