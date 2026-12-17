using System.Collections.Generic;
using UnityEngine;

public class Bullet : MonoBehaviour, IPoolable
{
    [SerializeField]
    private float _knockbackStrength = 3f;

    [SerializeField]
    private GameObject _hitEffectPrefab;

    private Camera _camera;
    private int _wallLayer;

    // Cấu hình từ WeaponData. Không gọi Setup() => hành vi cũ (10 dame).
    private WeaponData _weapon;
    private int _pierceLeft;
    private float _trailTimer;
    private readonly HashSet<Collider2D> _alreadyHit = new HashSet<Collider2D>();

    // Thời gian sống còn lại (<= 0 nghĩa là không giới hạn). Dùng bộ đếm thay cho Destroy hẹn giờ,
    // vì object được dùng lại từ pool nên lệnh Destroy hẹn giờ không còn phù hợp.
    private float _lifeLeft;

    private SpriteRenderer _spriteRenderer;
    private Color _defaultColor = Color.white;
    private Rigidbody2D _rb;
    private bool _despawned;   // đã trả về pool: bỏ qua các va chạm còn lại trong cùng bước vật lý

    private float BaseDamage => _weapon != null ? _weapon.damage : 10f;
    private float BarrelDamage => BaseDamage + PlayerStats.DamageBonus * WeaponData.UpgradeScale(_weapon);
    private float Knockback => _weapon != null ? _weapon.knockback : _knockbackStrength;

    public void Setup(WeaponData weapon)
    {
        _weapon = weapon;
        if (weapon == null) return;

        _pierceLeft = weapon.pierceCount;

        if (_spriteRenderer != null) _spriteRenderer.color = weapon.color;

        _lifeLeft = weapon.bulletLifetime > 0f ? weapon.bulletLifetime : 0f;
    }

    // ---------- Object Pool ----------

    public void OnSpawn()
    {
        // Đưa viên đạn về như mới trước khi PlayerShoot gọi Setup().
        _weapon = null;
        _pierceLeft = 0;
        _trailTimer = 0f;
        _lifeLeft = 0f;
        _alreadyHit.Clear();
        _despawned = false;
        if (_spriteRenderer != null) _spriteRenderer.color = _defaultColor;
    }

    public void OnDespawn()
    {
        if (_rb != null)
        {
            _rb.linearVelocity = Vector2.zero;
            _rb.angularVelocity = 0f;
        }
        _alreadyHit.Clear();
    }

    private void Despawn()
    {
        if (_despawned) return;
        _despawned = true;
        PoolManager.Despawn(gameObject);
    }

    private void Awake()
    {
        _camera = Camera.main;
        _wallLayer = LayerMask.NameToLayer("Wall");

        // Đạn nhanh không bị lọt qua collider mỏng giữa 2 bước vật lý.
        _rb = GetComponent<Rigidbody2D>();
        if (_rb != null) _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

        _spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        if (_spriteRenderer != null) _defaultColor = _spriteRenderer.color;
    }

    private void Update()
    {
        if (_lifeLeft > 0f)
        {
            _lifeLeft -= Time.deltaTime;
            if (_lifeLeft <= 0f) { Despawn(); return; }
        }

        if (DestroyWhenOffScreen()) return;

        if (_weapon != null && _weapon.trail)
        {
            _trailTimer += Time.deltaTime;
            if (_trailTimer >= 0.04f)
            {
                _trailTimer = 0f;
                WeaponVFX.Burst(transform.position, _weapon.color, 1, 0.5f, 0.3f, 0.14f);
            }
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (_despawned) return;

        // Thùng nổ nằm trên layer Wall nên phải xét TRƯỚC nhánh tường bên dưới.
        ExplosiveBarrel barrel = collision.GetComponentInParent<ExplosiveBarrel>();
        if (barrel != null)
        {
            if (_weapon != null && _weapon.explosionRadius > 0f) Explode(); // Explode() tự gây sát thương thùng
            else
            {
                barrel.TakeDamage(BarrelDamage);
                SpawnHitEffect();
                Despawn();
            }
            return;
        }

        // Đạn chạm tường/bụi (layer Wall) thì biến mất.
        if (collision.gameObject.layer == _wallLayer)
        {
            if (_weapon != null && _weapon.explosionRadius > 0f) Explode();
            else { SpawnHitEffect(); Despawn(); }
            return;
        }

        EnemyMovement enemyMovement = collision.GetComponent<EnemyMovement>();
        if (enemyMovement == null) return;
        if (!_alreadyHit.Add(collision)) return; // đạn xuyên không đánh 1 kẻ địch 2 lần

        if (_weapon != null && _weapon.explosionRadius > 0f)
        {
            Explode();
            return;
        }

        Hit(collision, enemyMovement, transform.up);
        SpawnHitEffect();

        if (_pierceLeft-- <= 0) Despawn();
    }

    private void Explode()
    {
        Collider2D[] cols = Physics2D.OverlapCircleAll(transform.position, _weapon.explosionRadius);
        foreach (Collider2D c in cols)
        {
            ExplosiveBarrel barrel = c.GetComponentInParent<ExplosiveBarrel>();
            if (barrel != null) { barrel.TakeDamage(BarrelDamage); continue; }

            EnemyMovement em = c.GetComponent<EnemyMovement>();
            if (em == null) continue;
            Vector2 dir = ((Vector2)c.transform.position - (Vector2)transform.position).normalized;
            Hit(c, em, dir);
        }

        WeaponVFX.Ring(transform.position, _weapon.color, _weapon.explosionRadius, 0.35f);
        WeaponVFX.Burst(transform.position, _weapon.color, 14, 6f, 0.4f, 0.18f);
        WeaponVFX.Shake(_weapon.shakeDuration, _weapon.shakeMagnitude);

        SpawnHitEffect();
        Despawn();
    }

    private void Hit(Collider2D target, EnemyMovement enemyMovement, Vector2 knockDir)
    {
        enemyMovement.ApplyKnockback(knockDir, Knockback);

        HealthController health = target.GetComponent<HealthController>();
        if (health != null)
            health.TakeDamage(BaseDamage + PlayerStats.DamageBonus * WeaponData.UpgradeScale(_weapon));

        if (_weapon != null && _weapon.hitSparks && _weapon.explosionRadius <= 0f)
            WeaponVFX.Burst(transform.position, _weapon.color, 3, 3f, 0.2f, 0.1f, -knockDir, 90f);

        if (_weapon != null && _weapon.dotDamagePerSecond > 0f)
        {
            DamageOverTime.Apply(target.gameObject, _weapon.dotDamagePerSecond,
                _weapon.dotDuration, _weapon.dotTickInterval, _weapon.color);
        }
    }

    private void SpawnHitEffect()
    {
        // Súng có hiệu ứng riêng (độc = xanh, lửa = đỏ cam...) thì dùng nó.
        bool custom = _weapon != null && _weapon.hitEffectPrefab != null;
        GameObject prefab = custom ? _weapon.hitEffectPrefab : _hitEffectPrefab;
        if (prefab == null) return;

        GameObject fx = Instantiate(prefab, transform.position, Quaternion.identity);

        // Hiệu ứng mặc định (HItSpark màu cam): nhuộm theo màu súng để không bị cam hết
        if (!custom && _weapon != null)
        {
            foreach (ParticleSystem ps in fx.GetComponentsInChildren<ParticleSystem>())
            {
                ParticleSystem.MainModule main = ps.main;
                main.startColor = _weapon.color;
            }
        }

        Destroy(fx, 2f); // chắc chắn dọn dẹp, không để rác tích tụ trong scene
    }

    /// Trả về true nếu viên đạn đã ra khỏi màn hình và bị trả về pool.
    private bool DestroyWhenOffScreen()
    {
        if (_camera == null) _camera = Camera.main;
        if (_camera == null) return false;

        Vector2 screenPosition = _camera.WorldToScreenPoint(transform.position);

        if (screenPosition.x < 0 ||
            screenPosition.x > _camera.pixelWidth ||
            screenPosition.y < 0 ||
            screenPosition.y > _camera.pixelHeight)
        {
            Despawn();
            return true;
        }

        return false;
    }
}