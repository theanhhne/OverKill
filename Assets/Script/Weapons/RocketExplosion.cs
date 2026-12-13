using UnityEngine;

/// Vụ nổ rocket. Gắn vào prefab "Rocket Explosion" (Assets/Prefaps).
/// Mọi sprite là asset trong prefab (Assets/Sprites/Rocket). Prefab được thiết kế với 1 unit = đường kính,
/// khi Init(radius) cả prefab được scale để vòng ngoài trùng ĐÚNG bán kính sát thương.
///  - Zone: đĩa màu súng = vùng sát thương
///  - Edge: viền vùng sát thương
///  - Fireball: cầu lửa chạy animation theo danh sách frame
///  - Flash: loé sáng ở tâm
///  - Shock: sóng xung kích nở từ tâm ra mép
public class RocketExplosion : MonoBehaviour
{
    [SerializeField] private SpriteRenderer _zone;
    [SerializeField] private SpriteRenderer _edge;
    [SerializeField] private SpriteRenderer _fireball;
    [SerializeField] private SpriteRenderer _flash;
    [SerializeField] private SpriteRenderer _shock;

    [Tooltip("Các frame cầu lửa, phát lần lượt từ đầu tới cuối")]
    [SerializeField] private Sprite[] _fireballFrames;

    [SerializeField] private float _totalDuration = 0.6f;
    [SerializeField] private float _fireballAnimTime = 0.45f;

    private Color _zoneColor, _edgeColor, _fireballColor, _flashColor, _shockColor;
    private float _age;

    private void Awake()
    {
        if (_zone != null) _zoneColor = _zone.color;
        if (_edge != null) _edgeColor = _edge.color;
        if (_fireball != null) _fireballColor = _fireball.color;
        if (_flash != null) _flashColor = _flash.color;
        if (_shock != null) _shockColor = _shock.color;
    }

    /// radius = bán kính sát thương (unit). tint = màu súng, nhuộm đĩa + viền vùng nổ.
    public void Init(Color tint, float radius)
    {
        transform.localScale = Vector3.one * (radius * 2f);

        _zoneColor = new Color(tint.r, tint.g, tint.b, _zoneColor.a);
        _edgeColor = new Color(tint.r, tint.g, tint.b, _edgeColor.a);

        Apply(); // vẽ frame đầu ngay, tránh nhấp nháy 1 frame
    }

    private void Update()
    {
        _age += Time.deltaTime;
        if (_age >= _totalDuration) { Destroy(gameObject); return; }
        Apply();
    }

    private void Apply()
    {
        //          renderer  màu       scale-time  total  từ     tới    bắt đầu mờ
        Animate(_zone,     _zoneColor,     0.12f, 0.55f, 0.55f, 1.00f, 0.30f);
        Animate(_edge,     _edgeColor,     0.01f, 0.55f, 1.00f, 1.00f, 0.20f);
        Animate(_fireball, _fireballColor, 0.28f, 0.60f, 0.30f, 0.95f, 0.60f);
        Animate(_flash,    _flashColor,    0.14f, 0.20f, 0.15f, 0.55f, 0.20f);
        Animate(_shock,    _shockColor,    0.30f, 0.30f, 0.20f, 1.00f, 0.10f);

        if (_fireball != null && _fireballFrames != null && _fireballFrames.Length > 0)
        {
            int i = Mathf.Min(_fireballFrames.Length - 1,
                (int)(_age / Mathf.Max(0.01f, _fireballAnimTime) * _fireballFrames.Length));
            _fireball.sprite = _fireballFrames[i];
        }
    }

    private void Animate(SpriteRenderer sr, Color baseColor, float scaleTime, float totalTime,
        float from, float to, float fadeStart)
    {
        if (sr == null) return;

        if (_age >= totalTime) { sr.enabled = false; return; }
        sr.enabled = true;

        float ts = Mathf.Clamp01(_age / Mathf.Max(0.01f, scaleTime));
        float eased = 1f - (1f - ts) * (1f - ts);   // nở nhanh rồi chậm dần
        sr.transform.localScale = Vector3.one * Mathf.Lerp(from, to, eased);

        float t = _age / totalTime;
        float fade = t <= fadeStart ? 1f : 1f - (t - fadeStart) / (1f - fadeStart);
        sr.color = new Color(baseColor.r, baseColor.g, baseColor.b, baseColor.a * Mathf.Clamp01(fade));
    }
}
