using UnityEngine;

/// Tìm vị trí spawn hợp lệ cho vật phẩm: không đè lên tường/cây/đá (layer "Wall")
/// và nằm trong biên đấu trường (ArenaBounds).
/// Dùng chung cho CollectableSpawner, EnemyCoinDrop và AirdropManager.
public static class SpawnPointResolver
{
    public const string WallLayerName = "Wall";

    /// true nếu hình tròn bán kính radius tại pos chạm tường hoặc vượt biên arena.
    public static bool IsBlocked(Vector2 pos, float radius)
    {
        int wallMask = LayerMask.GetMask(WallLayerName);

        if (wallMask != 0 && Physics2D.OverlapCircle(pos, radius, wallMask) != null)
        {
            return true;
        }

        ArenaBounds bounds = ArenaBounds.Instance;
        if (bounds != null)
        {
            if (pos.x < bounds.Min.x + radius || pos.x > bounds.Max.x - radius ||
                pos.y < bounds.Min.y + radius || pos.y > bounds.Max.y - radius)
            {
                return true;
            }
        }

        return false;
    }

    /// Trả về chính desired nếu còn trống. Nếu bị chặn thì thử các vòng tròn bán kính
    /// tăng dần (step, 2*step, ... tới maxSearch) quanh desired và lấy điểm trống đầu tiên
    /// (gần nhất). false nếu không tìm được.
    public static bool TryResolve(Vector2 desired, float radius, float step, float maxSearch, out Vector2 result)
    {
        if (!IsBlocked(desired, radius))
        {
            result = desired;
            return true;
        }

        step = Mathf.Max(0.1f, step);

        for (float r = step; r <= maxSearch + 0.0001f; r += step)
        {
            int samples = Mathf.Max(8, Mathf.CeilToInt(2f * Mathf.PI * r / step));
            float startAngle = Random.value * Mathf.PI * 2f;

            for (int i = 0; i < samples; i++)
            {
                float a = startAngle + (Mathf.PI * 2f * i / samples);
                Vector2 candidate = desired + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;

                if (!IsBlocked(candidate, radius))
                {
                    result = candidate;
                    return true;
                }
            }
        }

        result = desired;
        return false;
    }
}
