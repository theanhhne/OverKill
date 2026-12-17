using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

/// Object Pool dùng chung cho cả game (Singleton).
/// Thay vì Instantiate/Destroy liên tục (gây rác bộ nhớ và giật khung hình khi GC chạy),
/// object được tạo sẵn, tắt đi khi không dùng và bật lại khi cần.
///
/// Cách dùng:
///   GameObject go = PoolManager.Spawn(prefab, position, rotation);   // thay cho Instantiate
///   PoolManager.Despawn(go);                                         // thay cho Destroy
///   PoolManager.Despawn(go, 2f);                                     // thay cho Destroy(go, 2f)
///
/// Không cần đặt sẵn vào scene: lần Spawn đầu tiên sẽ tự tạo object "[PoolManager]".
/// Muốn tạo sẵn nhiều hơn khi vào game thì kéo PoolManager vào scene và điền danh sách Prewarm.
/// Mỗi prefab có một pool riêng. Script trên object cần reset trạng thái thì cài IPoolable.
public class PoolManager : MonoBehaviour
{
    [System.Serializable]
    private class PrewarmEntry
    {
        public GameObject prefab;
        [Min(0)] public int count = 20;
    }

    public static PoolManager Instance { get; private set; }

    [Tooltip("Prefab tạo sẵn ngay khi vào scene, để lúc bắn đầu tiên không bị khựng.")]
    [SerializeField] private List<PrewarmEntry> _prewarm = new List<PrewarmEntry>();

    [Tooltip("Số object tạo sẵn cho prefab chưa có trong danh sách Prewarm, ở lần Spawn đầu tiên.")]
    [SerializeField, Min(0)] private int _defaultPrewarm = 20;

    [Tooltip("Số object tối đa được giữ lại trong mỗi pool. Dư ra thì Destroy như bình thường.")]
    [SerializeField, Min(1)] private int _maxPerPool = 300;

    private readonly Dictionary<GameObject, ObjectPool<GameObject>> _pools =
        new Dictionary<GameObject, ObjectPool<GameObject>>();

    private static bool _quitting;

    // ---------- API tĩnh ----------

    public static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        if (prefab == null) return null;

        PoolManager manager = GetOrCreate();
        if (manager == null) return Object.Instantiate(prefab, position, rotation);

        return manager.SpawnInternal(prefab, position, rotation);
    }

    public static T Spawn<T>(T prefab, Vector3 position, Quaternion rotation) where T : Component
    {
        if (prefab == null) return null;
        GameObject go = Spawn(prefab.gameObject, position, rotation);
        return go != null ? go.GetComponent<T>() : null;
    }

    public static void Despawn(GameObject go)
    {
        if (go == null) return;

        PooledObject pooled = go.GetComponent<PooledObject>();
        if (pooled == null || Instance == null || pooled.SourcePrefab == null)
        {
            // Object không lấy từ pool (hoặc pool đã bị huỷ) => xoá như cũ.
            Object.Destroy(go);
            return;
        }

        Instance.ReleaseInternal(pooled);
    }

    public static void Despawn(GameObject go, float delay)
    {
        if (go == null) return;
        if (delay <= 0f) { Despawn(go); return; }

        PooledObject pooled = go.GetComponent<PooledObject>();
        if (pooled == null || Instance == null)
        {
            Object.Destroy(go, delay);
            return;
        }

        Instance.StartCoroutine(Instance.DespawnLater(pooled, pooled.SpawnId, delay));
    }

    /// Tạo sẵn thêm object cho một prefab (ví dụ khi người chơi nhặt súng mới).
    public static void Prewarm(GameObject prefab, int count)
    {
        if (prefab == null || count <= 0) return;
        PoolManager manager = GetOrCreate();
        if (manager != null) manager.PrewarmInternal(prefab, count);
    }

    // ---------- Vòng đời ----------

    private static PoolManager GetOrCreate()
    {
        if (Instance != null) return Instance;
        if (_quitting || !Application.isPlaying) return null;

        GameObject go = new GameObject("[PoolManager]");
        return go.AddComponent<PoolManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        // Object con được đặt theo toạ độ thế giới, nên PoolManager phải nằm ở gốc, không xoay, scale 1.
        transform.SetParent(null, false);
        transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        transform.localScale = Vector3.one;

        foreach (PrewarmEntry entry in _prewarm)
        {
            if (entry != null && entry.prefab != null)
                PrewarmInternal(entry.prefab, entry.count);
        }
    }

    private void OnDestroy()
    {
        // Pool gắn với scene: đổi scene / chơi lại thì toàn bộ object trong pool bị huỷ theo.
        if (Instance == this) Instance = null;
        _pools.Clear();
    }

    private void OnApplicationQuit()
    {
        _quitting = true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        // Hỗ trợ Enter Play Mode Options (tắt Domain Reload).
        Instance = null;
        _quitting = false;
    }

    // ---------- Xử lý pool ----------

    private ObjectPool<GameObject> GetPool(GameObject prefab, out bool created)
    {
        created = false;
        if (_pools.TryGetValue(prefab, out ObjectPool<GameObject> pool)) return pool;

        pool = new ObjectPool<GameObject>(
            createFunc: () => CreateInstance(prefab),
            actionOnGet: null,                 // bật object làm trong SpawnInternal (sau khi đặt vị trí)
            actionOnRelease: go => go.SetActive(false),
            actionOnDestroy: go => { if (go != null) Destroy(go); },
            collectionCheck: false,            // đã tự chặn trả trùng bằng cờ InUse
            defaultCapacity: Mathf.Max(_defaultPrewarm, 10),
            maxSize: _maxPerPool);

        _pools.Add(prefab, pool);
        created = true;
        return pool;
    }

    private GameObject CreateInstance(GameObject prefab)
    {
        // Tạo dưới PoolManager để Hierarchy gọn gàng.
        GameObject go = Instantiate(prefab, transform);
        go.name = prefab.name;

        PooledObject pooled = go.GetComponent<PooledObject>();
        if (pooled == null) pooled = go.AddComponent<PooledObject>();
        pooled.SourcePrefab = prefab;
        pooled.InUse = false;

        go.SetActive(false);
        return go;
    }

    private void PrewarmInternal(GameObject prefab, int count)
    {
        ObjectPool<GameObject> pool = GetPool(prefab, out _);
        int toCreate = Mathf.Min(count, _maxPerPool) - pool.CountInactive;

        List<GameObject> temp = new List<GameObject>(Mathf.Max(0, toCreate));
        for (int i = 0; i < toCreate; i++) temp.Add(CreateInstance(prefab));
        foreach (GameObject go in temp) pool.Release(go);
    }

    private GameObject SpawnInternal(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        ObjectPool<GameObject> pool = GetPool(prefab, out bool created);
        if (created) PrewarmInternal(prefab, _defaultPrewarm);

        GameObject go = pool.Get();

        // Object trong pool có thể đã bị huỷ từ bên ngoài (Destroy trực tiếp) => tạo mới.
        while (go == null)
        {
            go = pool.Get();
        }

        PooledObject pooled = go.GetComponent<PooledObject>();
        pooled.InUse = true;
        pooled.SpawnId++;

        Transform t = go.transform;
        t.SetParent(transform, false);
        t.SetPositionAndRotation(position, rotation);
        t.localScale = prefab.transform.localScale;

        go.SetActive(true);

        foreach (IPoolable p in pooled.Poolables) p.OnSpawn();

        return go;
    }

    private void ReleaseInternal(PooledObject pooled)
    {
        if (!pooled.InUse) return;   // đã trả rồi, bỏ qua (ví dụ 2 va chạm trong cùng 1 frame)
        pooled.InUse = false;

        foreach (IPoolable p in pooled.Poolables) p.OnDespawn();

        if (!_pools.TryGetValue(pooled.SourcePrefab, out ObjectPool<GameObject> pool))
        {
            Destroy(pooled.gameObject);
            return;
        }

        pool.Release(pooled.gameObject);
    }

    private IEnumerator DespawnLater(PooledObject pooled, int spawnId, float delay)
    {
        yield return new WaitForSeconds(delay);

        // Object đã được trả về và lấy ra dùng lại cho việc khác => bỏ qua lệnh cũ.
        if (pooled != null && pooled.InUse && pooled.SpawnId == spawnId)
            ReleaseInternal(pooled);
    }
}
