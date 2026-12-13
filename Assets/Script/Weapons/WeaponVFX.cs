using UnityEngine;

/// Hiệu ứng chung cho hệ thống súng: tia lửa, vòng sóng, rung camera.
/// (Đạn rocket + vụ nổ rocket dùng prefab riêng: Rocket Projectile / Rocket Explosion.)
public static class WeaponVFX
{
    /// Sorting layer của mọi VFX súng. PHẢI nằm trên layer "Background" (tilemap),
    /// nếu để "Default" thì tia/hạt bị map vẽ đè lên và không thấy gì.
    public const string SortingLayer = "Enemy";

    private static Sprite _dot;
    private static Sprite _ring;
    private static Material _lineMaterial;

    public static Sprite DotSprite
    {
        get { if (_dot == null) _dot = MakeSprite(16, 0f); return _dot; }
    }

    public static Sprite RingSprite
    {
        get { if (_ring == null) _ring = MakeSprite(64, 0.85f); return _ring; }
    }

    /// Material dùng chung cho LineRenderer (tia), có fallback nếu Shader.Find thất bại.
    public static Material LineMaterial
    {
        get
        {
            if (_lineMaterial == null)
            {
                Shader s = Shader.Find("Sprites/Default");
                if (s == null) s = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (s == null) s = Shader.Find("Hidden/Internal-Colored");
                _lineMaterial = new Material(s);
            }
            return _lineMaterial;
        }
    }

    /// Chùm tia lửa. dir = zero => toả đều mọi hướng, ngược lại phun theo dir trong góc cone.
    public static void Burst(Vector2 position, Color color, int count, float speed = 3f,
        float life = 0.3f, float size = 0.12f, Vector2 dir = default, float cone = 360f)
    {
        float baseAngle = dir == Vector2.zero ? 0f : Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        float spread = dir == Vector2.zero ? 360f : cone;

        for (int i = 0; i < count; i++)
        {
            float angle = (baseAngle + Random.Range(-spread / 2f, spread / 2f)) * Mathf.Deg2Rad;
            float s = speed * Random.Range(0.5f, 1f);
            Vector2 vel = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * s;

            GameObject go = new GameObject("VFXParticle");
            go.transform.position = position;
            go.AddComponent<VFXParticle>().Init(vel, life * Random.Range(0.7f, 1.2f), color, size, 3f);
        }
    }

    public static void Ring(Vector2 position, Color color, float radius, float duration = 0.3f)
    {
        GameObject go = new GameObject("VFXRing");
        go.transform.position = position;
        go.AddComponent<VFXRing>().Init(color, radius, duration);
    }

    public static void Shake(float duration, float magnitude)
    {
        if (duration <= 0f || magnitude <= 0f) return;
        if (GameFeelManager.Instance != null) GameFeelManager.Instance.Shake(duration, magnitude);
    }

    // innerRatio = 0 => chấm đặc, > 0 => vòng rỗng
    private static Sprite MakeSprite(int size, float innerRatio)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        float r = size / 2f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r)) / r;
                float a = Mathf.Clamp01((1f - d) * r);
                if (innerRatio > 0f) a *= Mathf.Clamp01((d - innerRatio) * r);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }

        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size); // 1 unit = đường kính
    }

}
