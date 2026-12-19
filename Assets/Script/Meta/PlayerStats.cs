using UnityEngine;

/// Phần chỉ số được cộng thêm từ các nâng cấp đã mua (đọc từ PlayerProfile)
/// và từ các perk chọn trong lượt chơi (RunPerks).
/// Giá trị gốc nằm ở prefab; số "perLevel" ở đây PHẢI khớp "Bonus Per Level"
/// của từng dòng trong UpgradeScreen (scene Upgrade), nếu không số hiển thị sẽ khác số thật.
///
/// Cách cộng dồn: nâng cấp cộng thẳng vào số gốc trước, perk % nhân sau:
///   sát thương = (gốc + DamageBonus) x DamageMultiplier
///   tốc bắn    = (gốc + FireRateBonus) x FireRateMultiplier   (tính theo số phát / giây)
///   tốc chạy   = (gốc + SpeedBonus) x MoveSpeedMultiplier
public static class PlayerStats
{
    private const int MaxLevel = 5;

    private static float Bonus(string id, float perLevel)
    {
        int level = Mathf.Clamp(PlayerProfile.GetLevel(id), 0, MaxLevel);
        return level * perLevel;
    }

    public static float HealthBonus   => Bonus("max_health", 10f);
    public static int   AmmoBonus     => Mathf.RoundToInt(Bonus("max_ammo", 10f));
    public static float SpeedBonus    => Bonus("move_speed", 0.2f);
    public static float DamageBonus   => Bonus("damage", 2f);
    public static float FireRateBonus => Bonus("fire_rate", 0.2f);   // khớp scene Upgrade (trước đây code cộng 0.3)
    public static float MagnetBonus   => Bonus("magnet", 1f)         // khớp scene Upgrade (trước đây code cộng 0.5)
                                         + RunPerks.Total(PerkEffect.MagnetRadius);

    /// Số giây cộng vào thời gian hồi dash (ÂM = hồi nhanh hơn). Nâng cấp "DASH" -0.15 giây mỗi cấp
    /// (dòng dash_cooldown trong scene Upgrade: Bonus Per Level = -0.15).
    public static float DashCooldownBonus => Bonus("dash_cooldown", -0.15f);

    // ---------- Perk trong lượt chơi (nhân %) ----------
    public static float DamageMultiplier    => 1f + RunPerks.Total(PerkEffect.DamagePercent) / 100f;
    public static float FireRateMultiplier  => 1f + RunPerks.Total(PerkEffect.FireRatePercent) / 100f;
    public static float MoveSpeedMultiplier => 1f + RunPerks.Total(PerkEffect.MoveSpeedPercent) / 100f;

    /// Nhân vào thời gian hồi dash (giảm tối đa 80% để dash không bao giờ liên tục).
    public static float DashCooldownMultiplier =>
        Mathf.Max(0.2f, 1f - RunPerks.Total(PerkEffect.DashCooldownPercent) / 100f);
}