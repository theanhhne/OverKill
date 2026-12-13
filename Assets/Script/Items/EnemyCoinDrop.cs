using UnityEngine;

/// Gắn lên enemy/boss. Nối vào sự kiện OnDied: EnemyCoinDrop.DropCoins.
public class EnemyCoinDrop : MonoBehaviour
{
    [SerializeField]
    private GameObject _coinPrefab;

    [SerializeField, Range(0f, 1f)]
    private float _dropChance = 1f;

    [SerializeField]
    private int _minCoins = 1;

    [SerializeField]
    private int _maxCoins = 2;

    [Tooltip("Bán kính rải coin quanh chỗ enemy chết.")]
    [SerializeField]
    private float _scatterRadius = 0.5f;

    [Header("Spawn Safety")]
    [Tooltip("Bán kính trống cần có quanh mỗi coin (không dính tường/cây/đá).")]
    [SerializeField]
    private float _clearRadius = 0.25f;

    [SerializeField]
    private float _searchStep = 0.4f;

    [SerializeField]
    private float _maxSearchRadius = 3f;

    private bool _hasDropped;

    public void DropCoins()
    {
        if (_hasDropped || _coinPrefab == null) return;
        _hasDropped = true;

        if (Random.value > _dropChance) return;

        int count = Random.Range(_minCoins, Mathf.Max(_minCoins, _maxCoins) + 1);
        for (int i = 0; i < count; i++)
        {
            Vector2 offset = count == 1 ? Vector2.zero : Random.insideUnitCircle * _scatterRadius;
            Vector2 desired = (Vector2)transform.position + offset;

            if (!SpawnPointResolver.TryResolve(desired, _clearRadius, _searchStep, _maxSearchRadius, out Vector2 spawnPos))
            {
                continue;
            }

            Instantiate(_coinPrefab, spawnPos, Quaternion.identity);
        }
    }
}
