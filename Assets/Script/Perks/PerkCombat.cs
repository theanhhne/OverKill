using System.Collections.Generic;
using UnityEngine;

/// Hiệu ứng chiến đấu của các perk Rare / Epic:
///   Piercing, Multishot, Critical, Ricochet  -> hàm static, Bullet / PlayerShoot / RocketProjectile gọi khi bắn, khi trúng.
///   Lifesteal, Corpse Blast                  -> nghe sự kiện quái chết (EnemyWaveMember.AnyDied).
///   Second Wind                              -> chặn cái chết đầu tiên của người chơi (HealthController.TryPreventDeath).
/// PerkManager tự gắn component này lên chính nó, không cần đặt tay.
public class PerkCombat : MonoBehaviour
{
    [Header("Corpse Blast")]
    [SerializeField] private float _blastRadius = 1.6f;
    [SerializeField] private float _blastKnockback = 4f;
    [SerializeField] private Color _blastColor = new Color(1f, 0.55f, 0.15f, 1f);
    [Tooltip("Số tầng nổ dây chuyền tối đa (quái chết vì nổ lại nổ tiếp).")]
    [SerializeField, Min(1)] private int _maxBlastChain = 2;

    [Header("Ricochet")]
    [Tooltip("Đạn chỉ nảy sang quái trong bán kính này.")]
    [SerializeField] private float _ricochetRange = 6f;

    [Header("Second Wind")]
    [SerializeField] private float _reviveInvincibility = 2f;
    [SerializeField] private Color _reviveColor = new Color(0.4f, 1f, 0.6f, 1f);

    public static PerkCombat Instance { get; private set; }

    private HealthController _playerHealth;
    private System.Func<bool> _preventDeathHandler;
    private bool _secondWindUsed;
    private int _blastDepth;

    // ------------------------------------------------------------------ static: gọi từ code bắn / trúng

    /// Số quái đạn xuyên thêm (Piercing).
    public static int ExtraPierce => Mathf.RoundToInt(RunPerks.Total(PerkEffect.Pierce));

    /// Số viên thêm mỗi lần bắn (Multishot).
    public static int ExtraProjectiles => Mathf.RoundToInt(RunPerks.Total(PerkEffect.ExtraProjectile));

    /// Số lần đạn nảy sang quái khác (Ricochet).
    public static int Ricochets => Mathf.RoundToInt(RunPerks.Total(PerkEffect.Ricochet));

    public static float RicochetRange => Instance != null ? Instance._ricochetRange : 6f;

    /// Critical: có xác suất nhân đôi sát thương.
    public static float RollCrit(float damage)
    {
        float chance = RunPerks.Total(PerkEffect.CritChance) / 100f;
        if (chance > 0f && Random.value < chance) return damage * 2f;
        return damage;
    }

    /// Quái còn sống gần `from` nhất trong bán kính, bỏ qua những collider đã trúng.
    public static Collider2D FindRicochetTarget(Vector2 from, float range, ICollection<Collider2D> exclude)
    {
        Collider2D best = null;
        float bestDist = float.MaxValue;

        foreach (EnemyWaveMember e in EnemyWaveMember.Active)
        {
            if (e == null || !e.IsAlive) continue;

            Collider2D col = e.GetComponent<Collider2D>();
            if (col == null || (exclude != null && exclude.Contains(col))) continue;

            float d = ((Vector2)e.transform.position - from).sqrMagnitude;
            if (d < bestDist && d <= range * range)
            {
                bestDist = d;
                best = col;
            }
        }

        return best;
    }

    // ------------------------------------------------------------------ vòng đời

    private void Awake()
    {
        Instance = this;
        _secondWindUsed = false;
    }

    private void OnEnable()
    {
        EnemyWaveMember.AnyDied += OnEnemyDied;
    }

    private void OnDisable()
    {
        EnemyWaveMember.AnyDied -= OnEnemyDied;
        if (_playerHealth != null && _playerHealth.TryPreventDeath == _preventDeathHandler)
            _playerHealth.TryPreventDeath = null;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        PlayerMovement player = FindFirstObjectByType<PlayerMovement>();
        if (player == null) return;

        _playerHealth = player.GetComponent<HealthController>();
        _preventDeathHandler = TryPreventPlayerDeath;
        if (_playerHealth != null) _playerHealth.TryPreventDeath = _preventDeathHandler;
    }

    // ------------------------------------------------------------------ quái chết: Lifesteal + Corpse Blast

    private void OnEnemyDied(EnemyWaveMember enemy)
    {
        if (enemy == null || GameManager.IsGameOver) return;

        float heal = RunPerks.Total(PerkEffect.LifestealOnKill);
        if (heal > 0f && _playerHealth != null) _playerHealth.AddHealth(heal);

        float blastDamage = RunPerks.Total(PerkEffect.CorpseExplosion);
        if (blastDamage > 0f) CorpseBlast(enemy, blastDamage * PlayerStats.DamageMultiplier);
    }

    private void CorpseBlast(EnemyWaveMember source, float damage)
    {
        // Quái chết vì nổ sẽ gọi lại hàm này (đồng bộ, cùng frame) -> giới hạn số tầng dây chuyền.
        if (_blastDepth >= _maxBlastChain) return;

        _blastDepth++;
        try
        {
            Vector2 center = source.transform.position;
            Collider2D[] cols = Physics2D.OverlapCircleAll(center, _blastRadius);
            HashSet<HealthController> done = new HashSet<HealthController>();

            foreach (Collider2D c in cols)
            {
                EnemyMovement em = c.GetComponent<EnemyMovement>();
                HealthController hp = c.GetComponent<HealthController>();
                if (em == null || hp == null || hp.gameObject == source.gameObject) continue;
                if (hp.RemainingHealthPercentage <= 0f || !done.Add(hp)) continue;

                Vector2 away = (Vector2)c.transform.position - center;
                if (away.sqrMagnitude < 0.01f) away = Random.insideUnitCircle;
                em.ApplyKnockback(away.normalized, _blastKnockback);
                hp.TakeDamage(damage);
            }

            WeaponVFX.Ring(center, _blastColor, _blastRadius, 0.3f);
            WeaponVFX.Burst(center, _blastColor, 10, 5f, 0.35f, 0.16f);
            WeaponVFX.Shake(0.08f, 0.08f);
        }
        finally
        {
            _blastDepth--;
        }
    }

    // ------------------------------------------------------------------ Second Wind

    /// HealthController gọi khi máu người chơi về 0. Trả true = đã cứu, không chết.
    private bool TryPreventPlayerDeath()
    {
        if (_secondWindUsed || _playerHealth == null) return false;

        float percent = RunPerks.Total(PerkEffect.SecondWind);
        if (percent <= 0f) return false;

        _secondWindUsed = true;
        _playerHealth.ReviveTo(Mathf.Clamp01(percent / 100f));

        // Bất tử ngắn + nháy màu để người chơi kịp thoát vòng vây.
        InvincibilityController inv = _playerHealth.GetComponent<InvincibilityController>();
        if (inv != null) inv.StartInvincibility(_reviveInvincibility, _reviveColor, 8);

        Vector2 pos = _playerHealth.transform.position;
        WeaponVFX.Ring(pos, _reviveColor, 2.5f, 0.5f);
        WeaponVFX.Burst(pos, _reviveColor, 18, 6f, 0.5f, 0.18f);
        WeaponVFX.Shake(0.25f, 0.25f);

        Debug.Log("[Perks] SECOND WIND: hồi sinh với " + percent + "% máu.");
        return true;
    }
}
