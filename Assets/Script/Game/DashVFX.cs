using UnityEngine;

/// Hiệu ứng (animation) cho dash, tạo hoàn toàn bằng code nên không cần sprite hay Animator mới:
///  - lúc bắt đầu: vòng sóng + bụi bắn ra phía sau + rung camera nhẹ
///  - trong lúc lướt: ảnh mờ (afterimage) của người chơi để lại phía sau
///  - lúc kết thúc: vòng sóng nhỏ
public static class DashVFX
{
    private static readonly Color Cyan = new Color(0.55f, 0.9f, 1f, 1f);

    public static void PlayStart(Vector2 position, Vector2 direction)
    {
        WeaponVFX.Ring(position, new Color(Cyan.r, Cyan.g, Cyan.b, 0.8f), 1.1f, 0.25f);
        WeaponVFX.Burst(position, new Color(0.85f, 0.95f, 1f, 1f), 8, 4f, 0.3f, 0.12f, -direction, 70f);
        WeaponVFX.Shake(0.08f, 0.06f);
    }

    public static void PlayEnd(Vector2 position, Vector2 direction)
    {
        WeaponVFX.Ring(position, new Color(Cyan.r, Cyan.g, Cyan.b, 0.5f), 0.6f, 0.18f);
    }

    /// Sao chép sprite hiện tại của người chơi thành một ảnh mờ rồi tan dần.
    public static void SpawnAfterimage(SpriteRenderer source)
    {
        if (source == null || source.sprite == null)
        {
            return;
        }

        GameObject go = new GameObject("DashAfterimage");
        go.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
        go.transform.localScale = source.transform.lossyScale;

        go.AddComponent<DashAfterimage>().Init(source, Cyan);
    }
}

/// Một ảnh mờ: giữ nguyên hình dáng, đổi màu xanh nhạt và mờ dần rồi tự huỷ.
public class DashAfterimage : MonoBehaviour
{
    private SpriteRenderer _renderer;
    private Color _startColor;
    private float _duration = 0.25f;
    private float _age;

    public void Init(SpriteRenderer source, Color tint)
    {
        _renderer = gameObject.AddComponent<SpriteRenderer>();
        _renderer.sprite = source.sprite;
        _renderer.flipX = source.flipX;
        _renderer.flipY = source.flipY;
        _renderer.sortingLayerID = source.sortingLayerID;
        _renderer.sortingOrder = source.sortingOrder - 1;

        _startColor = new Color(tint.r, tint.g, tint.b, 0.55f);
        _renderer.color = _startColor;
    }

    private void Update()
    {
        _age += Time.deltaTime;
        float t = _age / _duration;

        if (t >= 1f)
        {
            Destroy(gameObject);
            return;
        }

        _renderer.color = new Color(_startColor.r, _startColor.g, _startColor.b, _startColor.a * (1f - t));
    }
}
