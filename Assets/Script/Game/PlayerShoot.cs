using System;
using System.Collections.Generic;
using FMODUnity;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class PlayerShoot : MonoBehaviour
{
    [SerializeField]
    private GameObject _bulletPrefab;

    [SerializeField]
    private float _bulletSpeed = 12f;

    [SerializeField]
    private Transform _gunOffset;

    [SerializeField]
    private float _timeBetweenShots = 0.3f;

    private bool _fireContinuously;
    private bool _fireSingle;
    private float _lastFireTime;
    [SerializeField] private int _bulletCount = 1;
    [SerializeField] private int _maxBulletCount = 7;
    [SerializeField] private float _spreadAngle = 10f;

    [Header("Visual Effects")]
    [SerializeField] private MuzzleFlash _muzzleFlash;

    [Header("Ammo System")]
    [SerializeField] private int _maxAmmo = 80;
    [SerializeField] private int _startingAmmo = 80;
    [SerializeField] private int _ammoPerShot = 1;
    private int _currentAmmo;

    [Header("Pistol")]
    [Tooltip("Cầm pistol thì tự hồi 1 đạn sau mỗi N giây (khi không bắn)")]
    [SerializeField] private float _pistolRegenInterval = 1.2f;
    [Tooltip("Pistol chỉ tự hồi đạn tới mức này (0.25 = 25% kho đạn)")]
    [SerializeField] [Range(0f, 1f)] private float _pistolRegenCap = 0.25f;
    private float _regenTimer;

    [Header("Weapons")]
    [Tooltip("Tuỳ chọn: SpriteRenderer của khẩu súng, để đổi sprite khi nhặt súng")]
    [SerializeField] private SpriteRenderer _gunRenderer;
    [Tooltip("Tuỳ chọn: LineRenderer cho tia. Trống = tự tạo lúc chạy")]
    [SerializeField] private LineRenderer _beamLine;

    private WeaponData _weapon;           // null = súng mặc định (pistol)
    private float _weaponEndTime = float.PositiveInfinity;
    private float _beamHideTime;
    private LineRenderer _beamGlow;
    private Sprite _defaultGunSprite;
    private int _wallLayer;

    public int CurrentAmmo => _currentAmmo;
    public int MaxAmmo => _maxAmmo;
    public WeaponData CurrentWeapon => _weapon;
    public float WeaponTimeLeft =>
        _weapon != null && !float.IsPositiveInfinity(_weaponEndTime)
            ? Mathf.Max(0f, _weaponEndTime - Time.time) : 0f;

    private int AmmoCost => _weapon != null ? _weapon.ammoPerShot : _ammoPerShot;
    public bool HasAmmo => _currentAmmo >= AmmoCost;

    /// Hook cho bot playtest: true = giữ nút bắn.
    public bool BotFire { get; set; }

    // Fire rate nâng cấp áp dụng cho mọi loại súng
    private float CurrentInterval
    {
        get
        {
            float baseInterval = _weapon != null ? _weapon.timeBetweenShots : _timeBetweenShots;
            float shotsPerSecond = (1f / baseInterval + PlayerStats.FireRateBonus * WeaponData.UpgradeScale(_weapon))
                                   * PlayerStats.FireRateMultiplier;
            return 1f / shotsPerSecond;
        }
    }

    public event Action<int, int> OnAmmoChanged;
    public event Action<WeaponData> OnWeaponChanged;

    [Header("FMOD SFX")]
    [SerializeField] private EventReference shootEvent;   // event:/SFX/GunShot (pitch ngẫu nhiên cài trong FMOD)
    [SerializeField] private EventReference reloadEvent;  // event:/SFX/Reload

    private void Awake()
    {
        _maxAmmo += PlayerStats.AmmoBonus;
        _startingAmmo += PlayerStats.AmmoBonus;

        _currentAmmo = _startingAmmo;
        _wallLayer = LayerMask.NameToLayer("Wall");

        if (_gunRenderer != null) _defaultGunSprite = _gunRenderer.sprite;

        OnAmmoChanged?.Invoke(_currentAmmo, _maxAmmo);
    }

    private void Start()
    {
        // Đảm bảo các listener khởi tạo muộn vẫn nhận được giá trị đạn ban đầu
        OnAmmoChanged?.Invoke(_currentAmmo, _maxAmmo);
    }

    private void Update()
    {
        // Hết thời gian súng đặc biệt -> về súng mặc định
        if (_weapon != null && Time.time >= _weaponEndTime) EquipWeapon(null);

        UpdateBeamVisual();
        UpdatePistolRegen();

        if (_fireContinuously || _fireSingle || BotFire)
        {
            if (!HasAmmo)
            {
                // Reset _fireSingle để click khi hết đạn không bị bắn bù khi vừa nhặt được đạn
                _fireSingle = false;
                return;
            }

            float timeSinceLastFire = Time.time - _lastFireTime;

            if (timeSinceLastFire >= CurrentInterval)
            {
                if (AmmoCost > 0)
                {
                    _currentAmmo = Mathf.Max(0, _currentAmmo - AmmoCost);
                    OnAmmoChanged?.Invoke(_currentAmmo, _maxAmmo);
                }

                Fire();

                _lastFireTime = Time.time;
                _fireSingle = false;
            }
        }
    }

    // Pistol là súng chờ: không bao giờ kẹt hẳn, nhưng chỉ hồi tới ngưỡng thấp
    private void UpdatePistolRegen()
    {
        if (_weapon != null || _fireContinuously || BotFire || _pistolRegenInterval <= 0f) return;

        int cap = Mathf.RoundToInt(_maxAmmo * _pistolRegenCap);
        if (_currentAmmo >= cap) { _regenTimer = 0f; return; }

        _regenTimer += Time.deltaTime;
        if (_regenTimer >= _pistolRegenInterval)
        {
            _regenTimer = 0f;
            AddAmmo(1);
        }
    }

    // ---------- Weapon ----------

    /// Đổi súng. weapon = null => về súng mặc định.
    public void EquipWeapon(WeaponData weapon, int bonusAmmo = 0)
    {
        _weapon = weapon;
        _weaponEndTime = (weapon != null && weapon.duration > 0f)
            ? Time.time + weapon.duration
            : float.PositiveInfinity;

        if (_gunRenderer != null)
            _gunRenderer.sprite = (weapon != null && weapon.gunSprite != null)
                ? weapon.gunSprite : _defaultGunSprite;

        if (_beamLine != null) _beamLine.enabled = false;
        if (_beamGlow != null) _beamGlow.enabled = false;

        if (weapon != null)
            WeaponVFX.Ring(transform.position, weapon.color, 1.2f, 0.35f);

        if (bonusAmmo > 0) AddAmmo(bonusAmmo);

        OnWeaponChanged?.Invoke(_weapon);
    }

    // ---------- Ammo ----------

    public int AddAmmo(int amount)
    {
        if (amount <= 0) return 0;

        int previousAmmo = _currentAmmo;
        _currentAmmo = Mathf.Clamp(_currentAmmo + amount, 0, _maxAmmo);
        int added = _currentAmmo - previousAmmo;

        if (added > 0)
        {
            OnAmmoChanged?.Invoke(_currentAmmo, _maxAmmo);
        }

        return added;
    }

    /// Perk "Big Mag": tăng đạn tối đa, có thể nạp đầy luôn.
    public void AddMaxAmmo(int amount, bool refill)
    {
        if (amount <= 0) return;

        _maxAmmo += amount;
        if (refill) _currentAmmo = _maxAmmo;
        OnAmmoChanged?.Invoke(_currentAmmo, _maxAmmo);
    }

    public void PlayReloadSound()
    {
        if (!reloadEvent.IsNull)
            RuntimeManager.PlayOneShot(reloadEvent, transform.position);
    }

    public void AddBullets(int amount)
    {
        _bulletCount = Mathf.Min(_bulletCount + amount, _maxBulletCount);
    }

    public void IncreaseMaxBullets(int amount)
    {
        _maxBulletCount += amount;
    }

    // ---------- Firing ----------

    private void Fire()
    {
        // Tiếng súng (FMOD)
        EventReference sfx = (_weapon != null && !_weapon.shootEvent.IsNull) ? _weapon.shootEvent : shootEvent;
        if (!sfx.IsNull)
            RuntimeManager.PlayOneShot(sfx, transform.position);

        if (_muzzleFlash != null)
            _muzzleFlash.Play();

        bool isRocket = _weapon != null && _weapon.fireMode == WeaponFireMode.Rocket;

        if (_weapon != null)
        {
            WeaponVFX.Burst(_gunOffset.position, _weapon.color, 3, 4f, 0.15f, 0.1f, transform.up, 50f);

            // Rocket rung mạnh khi NỔ, lúc bắn chỉ rung nhẹ
            float shakeMul = isRocket ? 0.4f : 1f;
            WeaponVFX.Shake(_weapon.shakeDuration * shakeMul, _weapon.shakeMagnitude * shakeMul);
        }

        if (_weapon != null && _weapon.fireMode == WeaponFireMode.Beam)
            FireBeam();
        else if (isRocket)
            FireRocket();
        else
            FireProjectiles();

        // Báo tutorial khi nhân vật đã thực hiện bắn.
        TutorialManager.Instance?.NotifyShot();
    }

    private void FireProjectiles()
    {
        // Pickup multi-shot vẫn cộng thêm viên cho mọi loại súng
        // + perk Multishot. Nhiều viên mà súng không có độ toả thì toả tối thiểu 6 độ cho khỏi chồng lên nhau.
        int count = (_weapon != null ? _weapon.pellets + (_bulletCount - 1) : _bulletCount) + PerkCombat.ExtraProjectiles;
        float spread = _weapon != null ? _weapon.spreadAngle : _spreadAngle;
        if (count > 1 && spread < 6f) spread = 6f;
        float jitter = _weapon != null ? _weapon.jitterAngle : 0f;
        float speed = _weapon != null ? _weapon.bulletSpeed : _bulletSpeed;
        GameObject prefab = (_weapon != null && _weapon.bulletPrefab != null)
            ? _weapon.bulletPrefab : _bulletPrefab;

        for (int i = 0; i < count; i++)
        {
            float angleOffset = (i - (count - 1) / 2f) * spread;
            if (jitter > 0f) angleOffset += UnityEngine.Random.Range(-jitter, jitter);

            Quaternion rotation = transform.rotation * Quaternion.Euler(0f, 0f, angleOffset);

            GameObject bullet = PoolManager.Spawn(prefab, _gunOffset.position, rotation);

            Bullet bulletScript = bullet.GetComponent<Bullet>();
            if (bulletScript != null) bulletScript.Setup(_weapon);

            Rigidbody2D rb = bullet.GetComponent<Rigidbody2D>();
            rb.linearVelocity = speed * (rotation * Vector3.up);
        }
    }

    private void FireRocket()
    {
        // Pickup multi-shot vẫn cộng thêm quả cho rocket
        int count = _weapon.pellets + (_bulletCount - 1) + PerkCombat.ExtraProjectiles;
        float spread = Mathf.Max(_weapon.spreadAngle, count > 1 ? 8f : 0f);
        float jitter = _weapon.jitterAngle;
        Vector2 muzzle = _gunOffset.position;

        for (int i = 0; i < count; i++)
        {
            float angleOffset = (i - (count - 1) / 2f) * spread;
            if (jitter > 0f) angleOffset += UnityEngine.Random.Range(-jitter, jitter);

            Quaternion rotation = transform.rotation * Quaternion.Euler(0f, 0f, angleOffset);
            if (RocketProjectile.Spawn(_weapon, _weapon.bulletPrefab, muzzle, rotation) == null) return;
        }

        // Khói phụt ra ở nòng
        Vector2 back = -(Vector2)transform.up;
        WeaponVFX.Burst(muzzle, new Color(0.7f, 0.7f, 0.72f, 0.6f), 4, 1.5f, 0.6f, 0.4f, back, 70f);
        WeaponVFX.Burst(muzzle, new Color(1f, 0.7f, 0.2f), 5, 5f, 0.2f, 0.12f, transform.up, 35f);
    }

    private void FireBeam()
    {
        Vector2 origin = _gunOffset.position;
        Vector2 dir = transform.up;
        float endDistance = _weapon.beamRange;
        int pierceLeft = _weapon.pierceCount + PerkCombat.ExtraPierce;
        float damage = (_weapon.damage + PlayerStats.DamageBonus * WeaponData.UpgradeScale(_weapon)) * PlayerStats.DamageMultiplier;

        RaycastHit2D[] hits = Physics2D.RaycastAll(origin, dir, _weapon.beamRange);
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider == null) continue;

            // Thùng nổ: tia gây sát thương rồi dừng lại (xét trước nhánh tường vì thùng nằm layer Wall)
            ExplosiveBarrel barrel = hit.collider.GetComponentInParent<ExplosiveBarrel>();
            if (barrel != null)
            {
                barrel.TakeDamage(damage);
                endDistance = hit.distance;
                break;
            }

            // Tia bị tường chặn
            if (hit.collider.gameObject.layer == _wallLayer)
            {
                endDistance = hit.distance;
                break;
            }

            EnemyMovement em = hit.collider.GetComponent<EnemyMovement>();
            HealthController hp = hit.collider.GetComponent<HealthController>();
            if (em == null || hp == null) continue;

            em.ApplyKnockback(dir, _weapon.knockback);
            hp.TakeDamage(PerkCombat.RollCrit(damage));

            if (_weapon.hitSparks)
                WeaponVFX.Burst(hit.point, _weapon.color, 3, 3f, 0.2f, 0.1f, -dir, 90f);

            if (_weapon.dotDamagePerSecond > 0f)
                DamageOverTime.Apply(hit.collider.gameObject, _weapon.dotDamagePerSecond,
                    _weapon.dotDuration, _weapon.dotTickInterval, _weapon.color);

            if (pierceLeft-- <= 0)
            {
                endDistance = hit.distance;
                break;
            }
        }

        Vector2 end = origin + dir * endDistance;
        DrawBeam(origin, end);

        if (_weapon.heavyBeam)
        {
            // Vòng sáng + tia lửa ở nòng, tia lửa rải dọc đường bắn
            WeaponVFX.Ring(origin, _weapon.color, 0.9f, 0.25f);
            WeaponVFX.Burst(origin, Color.white, 6, 6f, 0.2f, 0.12f, dir, 40f);
            for (float d = 1f; d < endDistance; d += 1.5f)
                WeaponVFX.Burst(origin + dir * d, _weapon.color, 1, 2f, 0.35f, 0.1f);
        }

        // Tia lửa ở điểm tia dừng lại (tường hoặc kẻ địch cuối)
        if (_weapon.hitSparks && endDistance < _weapon.beamRange)
            WeaponVFX.Burst(end, _weapon.color, 4, 3.5f, 0.2f, 0.1f, -dir, 120f);
    }

    private void DrawBeam(Vector2 from, Vector2 to)
    {
        if (_beamLine == null) _beamLine = MakeLine("BeamLine", 15);
        if (_beamGlow == null) _beamGlow = MakeLine("BeamGlow", 14);

        // Lõi sáng trắng-ngả màu súng, bên ngoài là quầng sáng màu súng trong mờ
        Color core = Color.Lerp(_weapon.color, Color.white, _weapon.heavyBeam ? 0.85f : 0.6f);
        Color glow = new Color(_weapon.color.r, _weapon.color.g, _weapon.color.b, _weapon.heavyBeam ? 0.55f : 0.35f);

        SetLine(_beamLine, from, to, core, _weapon.beamWidth);
        SetLine(_beamGlow, from, to, glow, _weapon.beamWidth * 3.5f);

        _beamHideTime = Time.time + _weapon.beamLinger;
    }

    private static void SetLine(LineRenderer lr, Vector2 from, Vector2 to, Color color, float width)
    {
        lr.startWidth = lr.endWidth = width;
        lr.startColor = lr.endColor = color;
        lr.positionCount = 2;
        lr.SetPosition(0, from);
        lr.SetPosition(1, to);
        lr.enabled = true;
    }

    // Tia thu nhỏ dần rồi tắt trong khoảng beamLinger
    private void UpdateBeamVisual()
    {
        if (_beamLine == null || !_beamLine.enabled) return;

        float remaining = _beamHideTime - Time.time;
        if (remaining <= 0f)
        {
            _beamLine.enabled = false;
            if (_beamGlow != null) _beamGlow.enabled = false;
            return;
        }

        if (_weapon == null) return;
        float t = Mathf.Clamp01(remaining / Mathf.Max(0.01f, _weapon.beamLinger));
        _beamLine.startWidth = _beamLine.endWidth = _weapon.beamWidth * t;
        if (_beamGlow != null)
            _beamGlow.startWidth = _beamGlow.endWidth = _weapon.beamWidth * 3.5f * t;
    }

    private LineRenderer MakeLine(string name, int sortingOrder)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform, false);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.material = WeaponVFX.LineMaterial;
        // Phải trên layer Background (tilemap), nếu để Default thì tia bị map che mất
        lr.sortingLayerName = WeaponVFX.SortingLayer;
        lr.sortingOrder = sortingOrder;
        lr.numCapVertices = 4;
        lr.enabled = false;
        return lr;
    }

    // ---------- Input ----------

    private void OnAttack(InputValue inputValue)
    {
        if (inputValue.isPressed)
        {
            // Click trúng nút / thanh trượt (Pause, Restart, Home...) hoặc đang pause -> không bắn.
            // Chữ và hình trên HUD (WAVE, ENEMIES, điểm, đạn...) KHÔNG chặn bắn.
            if (Time.timeScale == 0f || IsPointerOverInteractableUI()) return;

            _fireContinuously = true;
            _fireSingle = true;
        }
        else
        {
            // Nhả chuột thì luôn dừng bắn liên tục
            _fireContinuously = false;
        }
    }

    private static readonly List<RaycastResult> UiHits = new List<RaycastResult>();

    /// true nếu con trỏ đang nằm trên một phần tử UI BẤM ĐƯỢC (Button, Slider, Toggle...).
    /// Không dùng EventSystem.IsPointerOverGameObject vì nó tính cả chữ / hình có bật Raycast Target
    /// (TextMeshPro bật sẵn), làm click vào chữ "WAVE 1" cũng không bắn được.
    private static bool IsPointerOverInteractableUI()
    {
        EventSystem es = EventSystem.current;
        if (es == null || Pointer.current == null) return false;

        PointerEventData data = new PointerEventData(es) { position = Pointer.current.position.ReadValue() };
        UiHits.Clear();
        es.RaycastAll(data, UiHits);

        foreach (RaycastResult hit in UiHits)
        {
            if (hit.gameObject != null && hit.gameObject.GetComponentInParent<Selectable>() != null)
                return true;
        }
        return false;
    }
}