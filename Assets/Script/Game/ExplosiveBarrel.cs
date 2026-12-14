using System.Collections.Generic;
using UnityEngine;

/// Thùng phi nổ. Là vật cản cứng (layer Wall: chặn người chơi, quái tự né như né tường).
/// Trúng đạn / rocket / tia đủ máu thì nháy đỏ vài phần giây rồi nổ:
/// gây sát thương người chơi + quái trong bán kính, đẩy lùi quái, nổ lan sang thùng gần đó.
/// Sprite: kéo vào ô Barrel Sprite (hoặc để BarrelSpawner gán). Trống = hình tròn đỏ sẫm tạm.
public class ExplosiveBarrel : MonoBehaviour
{
    public static readonly List<ExplosiveBarrel> All = new List<ExplosiveBarrel>();

    /// Bắn ra khi thùng nổ (BarrelSpawner dùng để biết slot nào trống).
    public event System.Action<ExplosiveBarrel> Exploded;

    [Header("Máu và ngòi")]
    [SerializeField] private float _maxHealth = 20f;
    [SerializeField] private float _fuseTime = 0.2f;

    [Header("Vụ nổ")]
    [SerializeField] private float _explosionRadius = 2.5f;
    [Tooltip("Sát thương lên người chơi (bằng Exploder). Dash bất tử thì không dính.")]
    [SerializeField] private float _playerDamage = 30f;
    [SerializeField] private float _enemyDamage = 60f;
    [SerializeField] private float _enemyKnockback = 8f;
    [SerializeField] private Color _explosionColor = new Color(1f, 0.55f, 0.15f, 1f);
    [SerializeField] private float _shakeDuration = 0.3f;
    [SerializeField] private float _shakeMagnitude = 0.25f;

    [Header("Hình dạng")]
    [SerializeField] private Sprite _sprite;
    [Tooltip("Đường kính thùng (đơn vị world). Cũng là kích thước collider.")]
    [SerializeField] private float _size = 1.1f;
    [SerializeField] private Color _bodyColor = new Color(0.45f, 0.1f, 0.08f, 1f);
    [SerializeField] private Color _fuseColor = new Color(1f, 0.2f, 0.15f, 1f);

    private SpriteRenderer _sr;
    private float _health;
    private bool _fusing;
    private bool _exploded;
    private float _fuseTimer;
    private float _hitFlashTimer;

    public bool IsExploded => _exploded;

    public void SetSprite(Sprite sprite)
    {
        _sprite = sprite;
        if (_sr != null) ApplySprite();
    }

    private void Awake()
    {
        int wall = LayerMask.NameToLayer("Wall");
        if (wall >= 0) gameObject.layer = wall;

        _health = _maxHealth;

        Rigidbody2D rb = GetComponent<Rigidbody2D>();
        if (rb == null) rb = gameObject.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Static;

        if (GetComponent<Collider2D>() == null)
        {
            CircleCollider2D col = gameObject.AddComponent<CircleCollider2D>();
            col.radius = 0.5f; // scale của object = _size
        }

        _sr = GetComponentInChildren<SpriteRenderer>();
        if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();
        _sr.sortingLayerName = WeaponVFX.SortingLayer;
        _sr.sortingOrder = 3;
        ApplySprite();
    }

    private void OnEnable()  { if (!All.Contains(this)) All.Add(this); }
    private void OnDisable() { All.Remove(this); }

    private void ApplySprite()
    {
        if (_sprite != null)
        {
            _sr.sprite = _sprite;
            _sr.color = Color.white;
            // Chuẩn hoá để sprite bất kỳ cũng có đường kính ~ _size
            float longest = Mathf.Max(_sprite.bounds.size.x, _sprite.bounds.size.y);
            float s = longest > 0.0001f ? _size / longest : 1f;
            transform.localScale = new Vector3(s, s, 1f);
            CircleCollider2D col = GetComponent<CircleCollider2D>();
            if (col != null) col.radius = (_sprite.bounds.size.x * 0.5f) * 0.85f;
        }
        else
        {
            _sr.sprite = WeaponVFX.DotSprite; // 1 đơn vị = đường kính
            _sr.color = _bodyColor;
            transform.localScale = new Vector3(_size, _size, 1f);
            CircleCollider2D col = GetComponent<CircleCollider2D>();
            if (col != null) col.radius = 0.5f;
        }
    }

    private Color BaseColor => _sprite != null ? Color.white : _bodyColor;

    /// Đạn, rocket, tia gọi hàm này.
    public void TakeDamage(float amount)
    {
        if (_exploded || amount <= 0f) return;

        _health -= amount;
        _hitFlashTimer = 0.06f;

        if (_health <= 0f && !_fusing)
        {
            _fusing = true;
            _fuseTimer = 0f;
        }
    }

    private void Update()
    {
        if (_exploded) return;

        if (_fusing)
        {
            _fuseTimer += Time.deltaTime;
            float blink = Mathf.PingPong(_fuseTimer * 30f, 1f); // nháy nhanh trong 0.2s
            _sr.color = Color.Lerp(BaseColor, _fuseColor, blink);

            if (_fuseTimer >= _fuseTime) Explode();
            return;
        }

        if (_hitFlashTimer > 0f)
        {
            _hitFlashTimer -= Time.deltaTime;
            _sr.color = Color.Lerp(BaseColor, Color.white, 0.7f);
        }
        else
        {
            _sr.color = BaseColor;
        }
    }

    private void Explode()
    {
        if (_exploded) return;
        _exploded = true;

        Vector2 center = transform.position;

        Collider2D[] cols = Physics2D.OverlapCircleAll(center, _explosionRadius);
        HashSet<HealthController> done = new HashSet<HealthController>();

        foreach (Collider2D c in cols)
        {
            // Nổ lan sang thùng khác (phản ứng dây chuyền, mỗi thùng vẫn có ngòi 0.2s)
            ExplosiveBarrel other = c.GetComponentInParent<ExplosiveBarrel>();
            if (other != null)
            {
                if (other != this) other.TakeDamage(float.MaxValue);
                continue;
            }

            HealthController health = c.GetComponent<HealthController>();
            if (health == null || !done.Add(health)) continue;

            if (c.GetComponent<PlayerMovement>() != null)
            {
                // TakeDamage đã tôn trọng IsInvincible (dash)
                health.TakeDamage(_playerDamage);
                continue;
            }

            EnemyMovement em = c.GetComponent<EnemyMovement>();
            if (em != null)
            {
                Vector2 away = (Vector2)c.transform.position - center;
                if (away.sqrMagnitude < 0.01f) away = Random.insideUnitCircle.normalized;
                em.ApplyKnockback(away, _enemyKnockback);
                health.TakeDamage(_enemyDamage);
            }
        }

        WeaponVFX.Ring(center, _explosionColor, _explosionRadius, 0.35f);
        WeaponVFX.Burst(center, _explosionColor, 22, _explosionRadius * 4f, 0.5f, 0.16f);
        WeaponVFX.Burst(center, new Color(0.35f, 0.35f, 0.38f, 0.6f), 10, 1.5f, 0.8f, 0.4f); // bụi
        WeaponVFX.Shake(_shakeDuration, _shakeMagnitude);

        Exploded?.Invoke(this);
        Destroy(gameObject);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, _explosionRadius);
    }
}
