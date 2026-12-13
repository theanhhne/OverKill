using UnityEngine;

/// Hạt nhỏ tự bay, mờ dần rồi tự huỷ. Không cần asset, tạo hoàn toàn bằng code.
public class VFXParticle : MonoBehaviour
{
    private SpriteRenderer _sr;
    private Vector2 _velocity;
    private Color _color;
    private float _life, _age, _drag, _startScale;

    public void Init(Vector2 velocity, float life, Color color, float size, float drag)
    {
        _velocity = velocity;
        _life = Mathf.Max(0.05f, life);
        _color = color;
        _drag = drag;
        _startScale = size;

        _sr = gameObject.AddComponent<SpriteRenderer>();
        _sr.sprite = WeaponVFX.DotSprite;
        _sr.color = color;
        _sr.sortingLayerName = WeaponVFX.SortingLayer;
        _sr.sortingOrder = 20;
        transform.localScale = Vector3.one * size;
    }

    private void Update()
    {
        _age += Time.deltaTime;
        float t = _age / _life;
        if (t >= 1f) { Destroy(gameObject); return; }

        transform.position += (Vector3)(_velocity * Time.deltaTime);
        _velocity /= 1f + _drag * Time.deltaTime;

        _sr.color = new Color(_color.r, _color.g, _color.b, _color.a * (1f - t));
        transform.localScale = Vector3.one * (_startScale * (1f - 0.6f * t));
    }
}
