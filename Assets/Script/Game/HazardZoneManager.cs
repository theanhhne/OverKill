using System.Collections.Generic;
using UnityEngine;

/// Vùng nguy hiểm tạm thời: định kỳ xuất hiện các vòng tròn đỏ trên map.
/// Mỗi vùng có 3 pha: cảnh báo (chưa gây sát thương) -> hoạt động (gây sát thương) -> mờ dần.
/// Map luôn giữ nguyên kích thước (vẫn là endless), người chơi chỉ phải liên tục chạy chỗ khác.
/// Tạo bằng menu OverKill > Setup Hazard Zones.
public class HazardZoneManager : MonoBehaviour
{
    public static HazardZoneManager Instance { get; private set; }

    [Header("Khi nào xuất hiện")]
    [SerializeField] private bool _zonesEnabled = true;
    [SerializeField] private int _startWave = 3;
    [Tooltip("Wave boss thì không tạo vùng mới.")]
    [SerializeField] private bool _pauseOnBossWave = true;
    [Tooltip("PHẢI khớp với 'Boss Every Waves' của WaveManager.")]
    [SerializeField] private int _bossEveryWaves = 5;

    [Header("Thời gian mỗi vùng (giây)")]
    [SerializeField] private float _warningTime = 2.5f;
    [SerializeField] private float _activeTime = 4f;
    [SerializeField] private float _fadeTime = 0.5f;

    [Header("Sát thương")]
    [SerializeField] private float _damagePerSecond = 6f;
    [SerializeField] private float _tickInterval = 0.5f;

    [Header("Kích thước")]
    [SerializeField] private float _baseRadius = 2.5f;
    [SerializeField] private float _radiusPerWave = 0.1f;
    [SerializeField] private float _maxRadius = 3.5f;
    [Tooltip("Tổng diện tích vùng nguy hiểm tối đa so với diện tích arena (0.25 = 25%).")]
    [SerializeField, Range(0.05f, 0.6f)] private float _maxAreaFraction = 0.25f;

    [Header("Tần suất")]
    [SerializeField] private float _baseInterval = 12f;
    [SerializeField] private float _minInterval = 6f;
    [SerializeField] private float _intervalDropPerWave = 0.75f;
    [SerializeField] private int _maxZonesAtOnce = 3;
    [Tooltip("Cứ bấy nhiêu wave thì cho thêm một vùng cùng lúc.")]
    [SerializeField] private int _wavesPerExtraZone = 4;

    [Header("Vị trí")]
    [Tooltip("Tâm vùng cách người chơi trong khoảng này để ép di chuyển mà vẫn đủ thời gian tránh.")]
    [SerializeField] private float _minDistanceFromPlayer = 1.5f;
    [SerializeField] private float _maxDistanceFromPlayer = 6f;
    [SerializeField] private float _arenaMargin = 0.5f;
    [SerializeField] private int _maxPlacementAttempts = 30;

    [Header("Màu")]
    [SerializeField] private Color _zoneColor = new Color(1f, 0.2f, 0.15f, 1f);

    private readonly List<HazardZone> _zones = new List<HazardZone>();
    private WaveManager _waveManager;
    private Transform _player;
    private HealthController _playerHealth;
    private float _timer;

    public Color ZoneColor => _zoneColor;
    public float WarningTime => _warningTime;
    public float ActiveTime => _activeTime;
    public float FadeTime => _fadeTime;
    public float DamagePerSecond => _damagePerSecond;
    public float TickInterval => _tickInterval;
    public Transform Player => _player;
    public HealthController PlayerHealth => _playerHealth;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        _timer = _baseInterval * 0.5f;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// true nếu hình tròn (pos, radius) chạm vùng đang cảnh báo hoặc đang hoạt động.
    public static bool IsInHazard(Vector2 pos, float radius)
    {
        if (Instance == null)
        {
            return false;
        }

        for (int i = 0; i < Instance._zones.Count; i++)
        {
            HazardZone zone = Instance._zones[i];

            if (zone != null && zone.IsDangerous &&
                Vector2.Distance(pos, zone.Center) < zone.Radius + radius)
            {
                return true;
            }
        }

        return false;
    }

    private void Update()
    {
        if (!_zonesEnabled || GameManager.IsGameOver)
        {
            return;
        }

        _zones.RemoveAll(z => z == null);

        ResolveReferences();

        if (_player == null || _waveManager == null)
        {
            return;
        }

        int wave = _waveManager.CurrentWave;

        if (wave < _startWave)
        {
            return;
        }

        if (_pauseOnBossWave && _bossEveryWaves > 0 && wave % _bossEveryWaves == 0)
        {
            return;
        }

        _timer -= Time.deltaTime;

        if (_timer > 0f)
        {
            return;
        }

        if (_zones.Count >= MaxZones(wave) || !TrySpawnZone(wave))
        {
            _timer = 1f;
            return;
        }

        _timer = Interval(wave);
    }

    private void ResolveReferences()
    {
        if (_waveManager == null)
        {
            _waveManager = FindFirstObjectByType<WaveManager>();
        }

        if (_player == null)
        {
            PlayerMovement movement = FindFirstObjectByType<PlayerMovement>();

            if (movement != null)
            {
                _player = movement.transform;
                _playerHealth = movement.GetComponent<HealthController>();
            }
        }
    }

    private int MaxZones(int wave)
    {
        int extra = _wavesPerExtraZone > 0 ? (wave - 1) / _wavesPerExtraZone : 0;
        return Mathf.Clamp(1 + extra, 1, Mathf.Max(1, _maxZonesAtOnce));
    }

    private float Interval(int wave)
    {
        float steps = Mathf.Max(0, wave - _startWave);
        return Mathf.Max(_minInterval, _baseInterval - _intervalDropPerWave * steps);
    }

    private float RadiusFor(int wave)
    {
        float steps = Mathf.Max(0, wave - _startWave);
        return Mathf.Min(_maxRadius, _baseRadius + _radiusPerWave * steps);
    }

    private bool TrySpawnZone(int wave)
    {
        ArenaBounds arena = ArenaBounds.Instance;
        if (arena == null)
        {
            return false;
        }

        float radius = RadiusFor(wave);

        // Trần diện tích: tổng diện tích các vùng không vượt quá một phần của arena.
        Vector2 size = arena.Max - arena.Min;
        float areaLimit = size.x * size.y * _maxAreaFraction;
        float currentArea = 0f;

        foreach (HazardZone z in _zones)
        {
            currentArea += Mathf.PI * z.Radius * z.Radius;
        }

        if (currentArea + Mathf.PI * radius * radius > areaLimit)
        {
            return false;
        }

        Vector2 min = arena.Min + Vector2.one * (_arenaMargin + radius);
        Vector2 max = arena.Max - Vector2.one * (_arenaMargin + radius);
        Vector2 playerPos = _player.position;

        for (int attempt = 0; attempt < _maxPlacementAttempts; attempt++)
        {
            float angle = Random.value * Mathf.PI * 2f;
            float distance = Random.Range(_minDistanceFromPlayer, _maxDistanceFromPlayer);
            Vector2 candidate = playerPos + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;

            candidate.x = Mathf.Clamp(candidate.x, min.x, max.x);
            candidate.y = Mathf.Clamp(candidate.y, min.y, max.y);

            if (OverlapsExistingZone(candidate, radius))
            {
                continue;
            }

            CreateZone(candidate, radius);
            return true;
        }

        return false;
    }

    private bool OverlapsExistingZone(Vector2 center, float radius)
    {
        foreach (HazardZone z in _zones)
        {
            if (Vector2.Distance(center, z.Center) < (z.Radius + radius) * 0.8f)
            {
                return true;
            }
        }

        return false;
    }

    private void CreateZone(Vector2 center, float radius)
    {
        GameObject go = new GameObject("HazardZone");
        go.transform.position = center;

        HazardZone zone = go.AddComponent<HazardZone>();
        zone.Init(this, center, radius);
        _zones.Add(zone);

        TutorialManager.Instance?.NotifyHazardWarning();
    }
}

/// Một vùng nguy hiểm: cảnh báo -> hoạt động (gây sát thương) -> mờ dần -> tự huỷ.
public class HazardZone : MonoBehaviour
{
    private HazardZoneManager _manager;
    private SpriteRenderer _fill;
    private SpriteRenderer _ring;
    private float _age;
    private float _tickTimer;

    public Vector2 Center { get; private set; }
    public float Radius { get; private set; }

    /// Đang cảnh báo hoặc đang hoạt động (dùng để chặn spawn vật phẩm vào đây).
    public bool IsDangerous => _manager != null && _age < _manager.WarningTime + _manager.ActiveTime;

    private bool IsActive => _manager != null && _age >= _manager.WarningTime && IsDangerous;

    public void Init(HazardZoneManager manager, Vector2 center, float radius)
    {
        _manager = manager;
        Center = center;
        Radius = radius;

        float diameter = radius * 2f;

        _fill = NewSprite("Fill", WeaponVFX.DotSprite, diameter, -20);
        _ring = NewSprite("Ring", WeaponVFX.RingSprite, diameter, -19);

        ApplyVisuals();
    }

    private SpriteRenderer NewSprite(string name, Sprite sprite, float diameter, int order)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.localScale = Vector3.one * diameter;

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerName = WeaponVFX.SortingLayer;
        sr.sortingOrder = order;
        return sr;
    }

    private void Update()
    {
        if (_manager == null)
        {
            Destroy(gameObject);
            return;
        }

        _age += Time.deltaTime;

        if (_age >= _manager.WarningTime + _manager.ActiveTime + _manager.FadeTime)
        {
            Destroy(gameObject);
            return;
        }

        ApplyVisuals();

        if (IsActive)
        {
            DamagePlayer();
        }
    }

    private void DamagePlayer()
    {
        Transform player = _manager.Player;
        HealthController health = _manager.PlayerHealth;

        if (player == null || health == null)
        {
            return;
        }

        if (Vector2.Distance(player.position, Center) > Radius)
        {
            _tickTimer = 0f;
            return;
        }

        _tickTimer += Time.deltaTime;

        if (_tickTimer >= _manager.TickInterval)
        {
            _tickTimer -= _manager.TickInterval;
            health.TakeEnvironmentalDamage(_manager.DamagePerSecond * _manager.TickInterval);
        }
    }

    private void ApplyVisuals()
    {
        Color c = _manager.ZoneColor;
        float warning = _manager.WarningTime;
        float activeEnd = warning + _manager.ActiveTime;

        float fillAlpha;
        float ringAlpha;

        if (_age < warning)
        {
            // Cảnh báo: viền nhấp nháy, phần tô mờ.
            float pulse = 0.5f + 0.5f * Mathf.Sin(_age * 10f);
            fillAlpha = 0.08f + 0.06f * pulse;
            ringAlpha = 0.45f + 0.5f * pulse;
        }
        else if (_age < activeEnd)
        {
            fillAlpha = 0.35f;
            ringAlpha = 0.95f;
        }
        else
        {
            float t = Mathf.Clamp01((_age - activeEnd) / Mathf.Max(0.01f, _manager.FadeTime));
            fillAlpha = Mathf.Lerp(0.35f, 0f, t);
            ringAlpha = Mathf.Lerp(0.95f, 0f, t);
        }

        _fill.color = new Color(c.r, c.g, c.b, fillAlpha);
        _ring.color = new Color(c.r, c.g, c.b, ringAlpha);
    }
}
