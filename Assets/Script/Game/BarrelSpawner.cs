using System.Collections.Generic;
using UnityEngine;

/// Giữ số thùng phi nổ trên map theo từng wave (bảng Barrel Count By Wave), vị trí NGẪU NHIÊN.
/// Wave mới: bù thùng đã nổ, thùng thừa (wave boss ít thùng hơn) bị gỡ bớt.
/// Vị trí tránh tường, vùng nguy hiểm, người chơi, và không đặt sát thùng khác.
/// Tạo bằng menu OverKill > Setup Barrels.
public class BarrelSpawner : MonoBehaviour
{
    [Header("Số lượng")]
    [Tooltip("Số thùng của wave 1, 2, 3... Hết bảng thì lặp lại theo chu kỳ Cycle Length. Trống = dùng Default Count.")]
    [SerializeField] private int[] _barrelCountByWave = { 6, 6, 6, 6, 4, 6, 6, 5, 5, 4, 6, 6, 5, 5, 4 };
    [SerializeField] private int _cycleLength = 5; // khớp "Boss Every Waves"
    [SerializeField] private int _defaultCount = 6;

    [Header("Thùng")]
    [Tooltip("Tuỳ chọn: prefab có ExplosiveBarrel. Trống = tự tạo thùng bằng code.")]
    [SerializeField] private ExplosiveBarrel _barrelPrefab;
    [Tooltip("Tuỳ chọn: sprite thùng (nếu prefab chưa có sprite).")]
    [SerializeField] private Sprite _barrelSprite;

    [Header("Vị trí ngẫu nhiên")]
    [SerializeField] private float _minDistanceFromPlayer = 4f;
    [Tooltip("Khoảng cách tối thiểu giữa 2 thùng (để không nổ dây chuyền ngay từ đầu).")]
    [SerializeField] private float _minDistanceBetweenBarrels = 3f;
    [Tooltip("Bán kính kiểm tra tường/vùng nguy hiểm.")]
    [SerializeField] private float _clearRadius = 0.55f;
    [Tooltip("Cách mép arena ít nhất bấy nhiêu.")]
    [SerializeField] private float _arenaMargin = 1.5f;
    [SerializeField] private int _maxAttempts = 40;

    private readonly List<ExplosiveBarrel> _barrels = new List<ExplosiveBarrel>();
    private WaveManager _waveManager;
    private Transform _player;
    private int _lastWave = -1;
    private float _retryTimer;

    private void Start()
    {
        _waveManager = FindFirstObjectByType<WaveManager>();
        _player = EnemyBehaviourUtil.FindPlayer();
    }

    private int CurrentWave => _waveManager != null ? Mathf.Max(1, _waveManager.CurrentWave) : 1;

    private int TargetCount(int wave)
    {
        if (_barrelCountByWave == null || _barrelCountByWave.Length == 0) return Mathf.Max(0, _defaultCount);

        int i = wave - 1;
        int cycle = Mathf.Max(1, _cycleLength);
        if (_barrelCountByWave.Length >= cycle)
            while (i >= _barrelCountByWave.Length) i -= cycle;
        else
            i = Mathf.Min(i, _barrelCountByWave.Length - 1);

        return Mathf.Max(0, _barrelCountByWave[i]);
    }

    private void Update()
    {
        // WaveManager.Start() chạy StartNextWave nên wave đã là 1 ngay frame đầu.
        int wave = CurrentWave;
        if (wave != _lastWave)
        {
            _lastWave = wave;
            _retryTimer = 0f;
            Refresh(wave, true);
            return;
        }

        // Giữa wave: nếu còn thiếu mà lúc nãy chưa tìm được chỗ hợp lệ thì thử lại mỗi giây
        _retryTimer += Time.deltaTime;
        if (_retryTimer >= 1f)
        {
            _retryTimer = 0f;
            Refresh(wave, false);
        }
    }

    private void Refresh(int wave, bool trimSurplus)
    {
        _barrels.RemoveAll(b => b == null); // thùng đã nổ (Unity coi object bị huỷ là null)

        int target = TargetCount(wave);

        // Wave có ít thùng hơn (vd wave boss): gỡ bớt thùng xa người chơi nhất
        if (trimSurplus)
        {
            while (_barrels.Count > target)
            {
                int far = 0;
                float farDist = -1f;
                for (int i = 0; i < _barrels.Count; i++)
                {
                    float d = _player != null
                        ? Vector2.Distance(_player.position, _barrels[i].transform.position) : i;
                    if (d > farDist) { farDist = d; far = i; }
                }
                Destroy(_barrels[far].gameObject);
                _barrels.RemoveAt(far);
            }
        }

        while (_barrels.Count < target)
        {
            Vector2 pos;
            if (!TryFindPosition(out pos)) break; // thử lại sau 1 giây
            _barrels.Add(Spawn(pos));
        }
    }

    private bool TryFindPosition(out Vector2 result)
    {
        Vector2 min = new Vector2(-10.8f, -16.2f);
        Vector2 max = new Vector2(10.8f, 16.2f);
        ArenaBounds bounds = ArenaBounds.Instance;
        if (bounds != null) { min = bounds.Min; max = bounds.Max; }
        min += Vector2.one * _arenaMargin;
        max -= Vector2.one * _arenaMargin;

        for (int attempt = 0; attempt < _maxAttempts; attempt++)
        {
            Vector2 p = new Vector2(Random.Range(min.x, max.x), Random.Range(min.y, max.y));

            if (SpawnPointResolver.IsBlocked(p, _clearRadius)) continue;
            if (_player != null && Vector2.Distance(_player.position, p) < _minDistanceFromPlayer) continue;
            if (TooCloseToOtherBarrel(p)) continue;

            result = p;
            return true;
        }

        result = Vector2.zero;
        return false;
    }

    private bool TooCloseToOtherBarrel(Vector2 p)
    {
        foreach (ExplosiveBarrel b in _barrels)
        {
            if (b != null && Vector2.Distance(b.transform.position, p) < _minDistanceBetweenBarrels)
                return true;
        }
        return false;
    }

    private ExplosiveBarrel Spawn(Vector2 pos)
    {
        ExplosiveBarrel barrel;

        if (_barrelPrefab != null)
        {
            barrel = Instantiate(_barrelPrefab, pos, Quaternion.identity, transform);
        }
        else
        {
            GameObject go = new GameObject("ExplosiveBarrel");
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            barrel = go.AddComponent<ExplosiveBarrel>();
        }

        if (_barrelSprite != null) barrel.SetSprite(_barrelSprite);
        return barrel;
    }
}
