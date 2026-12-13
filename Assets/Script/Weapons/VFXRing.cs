using UnityEngine;

/// Vòng sóng nở ra rồi mờ đi (nổ, nhặt súng, đổi súng).
public class VFXRing : MonoBehaviour
{
    private SpriteRenderer _sr;
    private Color _color;
    private float _maxDiameter, _duration, _age;

    public void Init(Color color, float radius, float duration)
    {
        _color = color;
        _maxDiameter = radius * 2f;
        _duration = Mathf.Max(0.05f, duration);

        _sr = gameObject.AddComponent<SpriteRenderer>();
        _sr.sprite = WeaponVFX.RingSprite;
        _sr.color = color;
        _sr.sortingLayerName = WeaponVFX.SortingLayer;
        _sr.sortingOrder = 19;
        transform.localScale = Vector3.one * 0.1f;
    }

    private void Update()
    {
        _age += Time.deltaTime;
        float t = _age / _duration;
        if (t >= 1f) { Destroy(gameObject); return; }

        float eased = 1f - (1f - t) * (1f - t); // nở nhanh rồi chậm dần
        transform.localScale = Vector3.one * Mathf.Lerp(0.1f, _maxDiameter, eased);
        _sr.color = new Color(_color.r, _color.g, _color.b, _color.a * (1f - t));
    }
}
