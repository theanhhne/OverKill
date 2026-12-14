using UnityEngine;

/// Tìm vị trí spawn hợp lệ cho vật phẩm: không đè lên tường/cây/đá (layer "Wall")
/// và nằm trong biên đấu trường (ArenaBounds).
/// Dùng chung cho CollectableSpawner, EnemyCoinDrop và AirdropManager.
public static class SpawnPointResolver
{
    public const string WallLayerName = "Wall";

    /// true nếu hình tròn bán kính radius tại pos chạm tường, vượt biên arena hoặc nằm trong vùng nguy hiểm.
    public static bool IsBlocked(Vector2 pos, float radius)
    {
        return HitsTerrain(pos, radius) || HazardZoneManager.IsInHazard(pos, radius);
    }

    // Chỉ xét tường và biên arena (không xét vùng nguy hiểm).
    private static bool HitsTerrain(Vector2 pos, float radius)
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
        // Ưu tiên chỗ không dính tường và không nằm trong vùng nguy hiểm.
        if (TryResolveInternal(desired, radius, step, maxSearch, true, out result))
        {
            return true;
        }

        // Không còn chỗ nào thì chấp nhận đặt trong vùng nguy hiểm (nhưng vẫn không dính tường),
        // để vật phẩm/coin không bị mất.
        return TryResolveInternal(desired, radius, step, maxSearch, false, out result);
    }

    private static bool Blocked(Vector2 pos, float radius, bool avoidHazards)
    {
        return avoidHazards ? IsBlocked(pos, radius) : HitsTerrain(pos, radius);
    }

    private static bool TryResolveInternal(Vector2 desired, float radius, float step, float maxSearch,
        bool avoidHazards, out Vector2 result)
    {
        if (!Blocked(desired, radius, avoidHazards))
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

                if (!Blocked(candidate, radius, avoidHazards))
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
