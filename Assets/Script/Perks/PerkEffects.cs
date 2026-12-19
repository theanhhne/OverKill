using UnityEngine;

/// Áp hiệu ứng perk vào người chơi.
///
/// Có 4 kiểu:
///  - Đọc liên tục qua PlayerStats: sát thương, tốc bắn, tốc chạy, hồi dash, nam châm.
///    Bullet, PlayerShoot, PlayerMovement, CoinMagnet tự đọc mỗi lần dùng, nên chỉ cần RunPerks.Add.
///  - Đọc lúc bắn / trúng qua PerkCombat: xuyên, đa đạn, chí mạng, đạn nảy.
///  - Nghe sự kiện qua PerkCombat: hút máu, xác nổ (quái chết), hồi sinh (người chơi sắp chết).
///  - Áp một lần lúc chọn (ApplyOnPick): máu tối đa, đạn tối đa.
public static class PerkEffects
{
    /// Thẻ đã được lập trình hiệu ứng chưa. Thẻ chưa có hiệu ứng sẽ không được bốc ra.
    /// Hiện cả 14 loại đều đã có; thêm PerkEffect mới thì nhớ thêm vào đây khi đã lập trình xong.
    public static bool IsImplemented(PerkDefinition perk)
    {
        return perk != null && System.Enum.IsDefined(typeof(PerkEffect), perk.effect);
    }

    /// Gọi ngay sau RunPerks.Add(perk).
    public static void ApplyOnPick(PerkDefinition perk)
    {
        if (perk == null) return;

        PlayerMovement player = Object.FindFirstObjectByType<PlayerMovement>();
        if (player == null) return;

        switch (perk.effect)
        {
            case PerkEffect.MaxHealth:
            {
                HealthController health = player.GetComponent<HealthController>();
                if (health != null) health.AddMaxHealth(perk.valuePerLevel, heal: true);
                break;
            }
            case PerkEffect.MaxAmmo:
            {
                PlayerShoot shoot = player.GetComponent<PlayerShoot>();
                if (shoot != null) shoot.AddMaxAmmo(Mathf.RoundToInt(perk.valuePerLevel), refill: true);
                break;
            }
            // Các perk còn lại được đọc liên tục qua PlayerStats, không cần làm gì thêm.
        }
    }
}
