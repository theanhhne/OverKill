using System.Collections.Generic;
using FMODUnity;
using UnityEngine;

/// Đạn rocket. Gắn vào prefab "Rocket Projectile" (Assets/Prefaps) - hình, collider, lửa phụt
/// đều là asset trong prefab, chỉnh trực tiếp trong Unity. Kéo prefab này vào
/// WeaponData (Rocket) > Bullet Prefab, và set Fire Mode = Rocket.
/// Nổ lan: sát thương giảm dần từ tâm ra mép, spawn prefab "Rocket Explosion".
[RequireComponent(typeof(Rigidbody2D))]
public class RocketProjectile : MonoBehaviour, IPoolable
{
    [Header("Prefab refs")]
    [Tooltip("Prefab vụ nổ (Rocket Explosion)")]
    [SerializeField] private GameObject _explosionPrefab;
    [Tooltip("Object ngọn lửa phụt ở đuôi (nhấp nháy khi bay)")]
    [SerializeField] private Transform _flame;
    [SerializeField] private SpriteRenderer _flameSr;

    [Header("Tuning")]
    [Tooltip("Khoảng cách từ tâm tới đuôi rocket (nơi nhả khói)")]
    [SerializeField] private float _tailOffset = 0.45f;
    [Tooltip("Vừa bắn ra bay bằng bấy nhiêu % tốc độ, rồi tăng dần lên 100%")]
    [SerializeField] [Range(0.1f, 1f)] private float _startSpeedRatio = 0.5f;
    [SerializeField] private float _accelTime = 0.35f;
    [SerializeField] private float _maxLifetime = 4f;
    [Tooltip("Sát thương ở mép vùng nổ so với ở tâm (0.5 = 50%)")]
    [SerializeField] [Range(0f, 1f)] private float _edgeDamageRatio = 0.5f;

    private WeaponData _weapon;
    private Rigidbody2D _rb;
    private Camera _camera;
    private Vector2 _dir;
    private Vector3 _flameBaseScale = Vector3.one;
    private float _age, _smokeTimer;
    private int _wallLayer;
    private bool _exploded;
    private float _lifeLeft;   // thay cho Destroy hẹn giờ, vì rocket được dùng lại từ pool

    /// Bắn 1 quả rocket từ prefab. prefab = WeaponData.bulletPrefab (phải có RocketProjectile).
    public static RocketProjectile Spawn(WeaponData weapon, GameObject prefab, Vector2 position, Quaternion rotation)
    {
        if (prefab == null)
        {
            Debug.LogError("[Rocket] WeaponData '" + weapon.displayName + "' chưa gán Bullet Prefab (kéo 'Rocket Projectile' vào).");
            return null;
        }

        GameObject go = PoolManager.Spawn(prefab, new Vector3(position.x, position.y, 0f), rotation);
        RocketProjectile rocket = go.GetComponent<RocketProjectile>();
        if (rocket == null)
        {
            Debug.LogError("[Rocket] Bullet Prefab của '" + weapon.displayName + "' thiếu component RocketProjectile.");
            PoolManager.Despawn(go);
            return null;
        }

        rocket.Setup(weapon);
        return rocket;
    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _camera = Camera.main;
        _wallLayer = LayerMask.NameToLayer("Wall");
        if (_flame != null) _flameBaseScale = _flame.localScale;
    }

    private void Setup(WeaponData weapon)
    {
        _weapon = weapon;
        _dir = transform.up;

        // rocketSize phóng to cả quả rocket lẫn collider.
        // (PoolManager đã đặt lại scale gốc của prefab trước khi gọi tới đây, nên không bị to dần.)
        transform.localScale *= Mathf.Max(0.3f, weapon.rocketSize);

        _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        _rb.linearVelocity = _dir * (weapon.bulletSpeed * _startSpeedRatio);

        _lifeLeft = _maxLifetime;
    }

    // ---------- Object Pool ----------

    public void OnSpawn()
    {
        _weapon = null;
        _exploded = false;
        _age = 0f;
        _smokeTimer = 0f;
        _lifeLeft = 0f;
        if (_flame != null) _flame.localScale = _flameBaseScale;
    }

    public void OnDespawn()
    {
        if (_rb != null)
        {
            _rb.linearVelocity = Vector2.zero;
            _rb.angularVelocity = 0f;
        }
    }

    private void Despawn()
    {
        PoolManager.Despawn(gameObject);
    }

    private void FixedUpdate()
    {
        if (_weapon == null || _exploded) return;

        // Tăng tốc dần: vừa bắn ra chậm, sau đó lao nhanh
        float t = Mathf.Clamp01(_age / Mathf.Max(0.01f, _accelTime));
        _rb.linearVelocity = _dir * (_weapon.bulletSpeed * Mathf.Lerp(_startSpeedRatio, 1f, t));
    }

    private void Update()
    {
        if (_exploded) return;

        if (_lifeLeft > 0f)
        {
            _lifeLeft -= Time.deltaTime;
            if (_lifeLeft <= 0f) { Despawn(); return; }
        }

        if (_weapon == null) return;

        _age += Time.deltaTime;

        // Lửa phụt nhấp nháy
        if (_flame != null)
        {
            float flicker = 1f + 0.25f * Mathf.Sin(Time.time * 55f) + Random.Range(-0.1f, 0.1f);
            _flame.localScale = new Vector3(_flameBaseScale.x, _flameBaseScale.y * flicker, _flameBaseScale.z);
        }
        if (_flameSr != null)
            _flameSr.color = new Color(1f, Mathf.Lerp(0.8f, 1f, Random.value), Mathf.Lerp(0.7f, 1f, Random.value), 1f);

        // Khói + tia lửa để lại sau đuôi
        _smokeTimer += Time.deltaTime;
        if (_smokeTimer >= 0.035f)
        {
            _smokeTimer = 0f;
            Vector2 tail = (Vector2)transform.position - _dir * (_tailOffset * transform.localScale.y);

            WeaponVFX.Burst(tail, new Color(1f, 0.6f, 0.15f), 1, 1.2f, 0.25f, 0.16f, -_dir, 40f);
            WeaponVFX.Burst(tail, new Color(0.65f, 0.65f, 0.68f, 0.55f), 1, 0.4f, 0.7f, 0.34f, -_dir, 60f);
        }

        DestroyWhenOffScreen();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (_weapon == null || _exploded) return;

        if (other.gameObject.layer == _wallLayer || other.GetComponent<EnemyMovement>() != null ||
            other.GetComponentInParent<ExplosiveBarrel>() != null)
            Explode();
    }

    private void Explode()
    {
        _exploded = true;

        Vector2 center = transform.position;
        float radius = _weapon.explosionRadius;
        float baseDamage = (_weapon.damage + PlayerStats.DamageBonus * WeaponData.UpgradeScale(_weapon)) * PlayerStats.DamageMultiplier;

        Collider2D[] cols = Physics2D.OverlapCircleAll(center, radius);
        HashSet<EnemyMovement> done = new HashSet<EnemyMovement>();

        HashSet<ExplosiveBarrel> barrelsDone = new HashSet<ExplosiveBarrel>();

        foreach (Collider2D c in cols)
        {
            ExplosiveBarrel barrel = c.GetComponentInParent<ExplosiveBarrel>();
            if (barrel != null)
            {
                if (barrelsDone.Add(barrel))
                {
                    float bd = Vector2.Distance(center, c.ClosestPoint(center));
                    barrel.TakeDamage(baseDamage * Mathf.Lerp(1f, _edgeDamageRatio, Mathf.Clamp01(bd / radius)));
                }
                continue;
            }

            EnemyMovement em = c.GetComponent<EnemyMovement>();
            if (em == null || !done.Add(em)) continue;

            // Càng gần tâm nổ càng đau: 100% ở tâm -> _edgeDamageRatio ở mép
            float dist = Vector2.Distance(center, c.ClosestPoint(center));
            float falloff = Mathf.Lerp(1f, _edgeDamageRatio, Mathf.Clamp01(dist / radius));

            Vector2 away = (Vector2)c.transform.position - center;
            if (away.sqrMagnitude < 0.01f) away = _dir;

            em.ApplyKnockback(away, _weapon.knockback * falloff);

            HealthController health = c.GetComponent<HealthController>();
            if (health != null) health.TakeDamage(PerkCombat.RollCrit(baseDamage * falloff));

            if (_weapon.hitSparks)
                WeaponVFX.Burst(c.transform.position, _weapon.color, 4, 4f, 0.25f, 0.12f, away.normalized, 120f);

            if (_weapon.dotDamagePerSecond > 0f)
                DamageOverTime.Apply(c.gameObject, _weapon.dotDamagePerSecond,
                    _weapon.dotDuration, _weapon.dotTickInterval, _weapon.color);
        }

        // Vụ nổ: prefab asset (đĩa vùng nổ + viền + cầu lửa animation + loé sáng + sóng xung kích)
        if (_explosionPrefab != null)
        {
            GameObject fx = Instantiate(_explosionPrefab, center, Quaternion.identity);
            RocketExplosion explosion = fx.GetComponent<RocketExplosion>();
            if (explosion != null) explosion.Init(_weapon.color, radius);
        }

        // Tia lửa + khói bay ra (hệ VFX chung của súng)
        WeaponVFX.Burst(center, new Color(1f, 0.75f, 0.25f), Mathf.Clamp(Mathf.RoundToInt(radius * 9f), 10, 28),
            radius * 4.5f, 0.55f, 0.16f);
        WeaponVFX.Shake(_weapon.shakeDuration, _weapon.shakeMagnitude);

        // Tiếng nổ (FMOD)
        if (!_weapon.explosionEvent.IsNull)
            RuntimeManager.PlayOneShot(_weapon.explosionEvent, center);

        Despawn();
    }

    private void DestroyWhenOffScreen()
    {
        if (_camera == null) return;

        Vector2 sp = _camera.WorldToScreenPoint(transform.position);
        float margin = 40f;
        if (sp.x < -margin || sp.x > _camera.pixelWidth + margin ||
            sp.y < -margin || sp.y > _camera.pixelHeight + margin)
        {
            Despawn();
        }
    }
}