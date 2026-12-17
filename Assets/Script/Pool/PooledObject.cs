using UnityEngine;

/// PoolManager tự gắn component này lên mỗi object nó tạo ra, để biết object thuộc pool nào.
/// Không cần gắn tay vào prefab.
[DisallowMultipleComponent]
public class PooledObject : MonoBehaviour
{
    /// Prefab gốc, dùng làm khoá tra pool.
    public GameObject SourcePrefab { get; internal set; }

    /// true khi object đang được dùng ngoài scene (chưa trả về pool).
    public bool InUse { get; internal set; }

    /// Tăng mỗi lần object được lấy ra. Lệnh Despawn có delay ghi nhớ số này,
    /// nên nếu object đã được trả về rồi lấy ra dùng lại thì lệnh cũ sẽ bị bỏ qua.
    public int SpawnId { get; internal set; }

    private IPoolable[] _poolables;

    internal IPoolable[] Poolables
    {
        get
        {
            if (_poolables == null) _poolables = GetComponentsInChildren<IPoolable>(true);
            return _poolables;
        }
    }
}
