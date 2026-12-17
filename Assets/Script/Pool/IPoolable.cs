/// Script nào nằm trên object được lấy từ PoolManager và có trạng thái riêng
/// (máu, cờ đã nổ, bộ đếm thời gian...) thì cài interface này để tự đưa mình về như mới.
public interface IPoolable
{
    /// Gọi ngay sau khi object được lấy ra khỏi pool và đã bật (SetActive(true)).
    void OnSpawn();

    /// Gọi ngay trước khi object bị tắt và trả về pool.
    void OnDespawn();
}
