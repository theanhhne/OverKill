using UnityEngine;

/// Sát thương theo thời gian (cháy/độc). Tự gắn vào kẻ địch khi bị trúng đạn có DoT.
/// Trúng lại khi đang cháy => làm mới thời gian, lấy DPS cao hơn (không cộng dồn vô hạn).
public class DamageOverTime : MonoBehaviour
{
    private HealthController _health;
    private float _dps;
    private float _tickInterval = 0.5f;
    private float _remaining;
    private float _tickTimer;
    private float _fxTimer;
    private Color _color = Color.white;

    public static void Apply(GameObject target, float dps, float duration, float tickInterval, Color color)
    {
        if (target == null || dps <= 0f || duration <= 0f) return;

        DamageOverTime dot = target.GetComponent<DamageOverTime>();
        if (dot == null) dot = target.AddComponent<DamageOverTime>();

        dot._health = target.GetComponent<HealthController>();
        dot._dps = Mathf.Max(dot._dps, dps);
        dot._tickInterval = Mathf.Max(0.1f, tickInterval);
        dot._remaining = Mathf.Max(dot._remaining, duration);
        dot._color = color;
    }

    private void Update()
    {
        if (_health == null) { Destroy(this); return; }

        _remaining -= Time.deltaTime;
        _tickTimer += Time.deltaTime;

        // Hạt bốc lên từ kẻ địch đang cháy / nhiễm độc
        _fxTimer += Time.deltaTime;
        if (_fxTimer >= 0.15f)
        {
            _fxTimer = 0f;
            Vector2 p = (Vector2)transform.position + Random.insideUnitCircle * 0.25f;
            WeaponVFX.Burst(p, _color, 1, 1f, 0.5f, 0.12f, Vector2.up, 40f);
        }

        if (_tickTimer >= _tickInterval)
        {
            _tickTimer -= _tickInterval;
            _health.TakeDamage(_dps * _tickInterval);
        }

        if (_remaining <= 0f) Destroy(this);
    }
}
