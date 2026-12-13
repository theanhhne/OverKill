using FMODUnity;
using UnityEngine;

public enum WeaponFireMode
{
    Projectile, // bắn đạn (Bullet prefab)
    Beam,       // tia hitscan (laser, railgun) - trúng ngay lập tức
    Rocket      // đạn rocket riêng (RocketProjectile): to, có khói, nổ lan theo explosionRadius
}

/// Dữ liệu 1 loại súng. Tạo bằng: Create > OverKill > Weapon Data
[CreateAssetMenu(menuName = "OverKill/Weapon Data", fileName = "NewWeapon")]
public class WeaponData : ScriptableObject
{
    /// Súng nhặt chỉ hưởng 50% nâng cấp dame / tốc độ bắn. Pistol hưởng 100%.
    public const float PickupUpgradeScale = 0.5f;

    public static float UpgradeScale(WeaponData weapon)
    {
        return weapon == null ? 1f : PickupUpgradeScale;
    }

    [Header("Info")]
    public string displayName = "Weapon";
    public Color color = Color.white;          // tint đạn / tia / icon nhặt
    public Sprite pickupIcon;                  // hình vật phẩm nằm trên sàn. Trống = chấm tròn màu súng
    public Sprite gunSprite;                   // để trống = giữ sprite súng mặc định
    public EventReference shootEvent;          // để trống = dùng tiếng súng mặc định
    public EventReference explosionEvent;      // tiếng nổ khi rocket chạm (chỉ dùng cho FireMode = Rocket). Trống = không phát

    [Header("Fire")]
    public WeaponFireMode fireMode = WeaponFireMode.Projectile;
    public float damage = 10f;                 // sát thương mỗi viên / mỗi tick tia (chưa tính DamageBonus)
    public float timeBetweenShots = 0.3f;
    [Tooltip("Đạn tốn mỗi lần bắn. 0 = không tốn đạn (nên đi kèm Duration)")]
    public int ammoPerShot = 1;
    [Tooltip("Số giây giữ súng. 0 = giữ tới khi nhặt súng khác")]
    public float duration = 0f;

    [Header("Projectile")]
    public GameObject bulletPrefab;            // để trống = dùng Bullet prefab của PlayerShoot
    [Tooltip("Hiệu ứng khi đạn trúng địch / tường. Trống = dùng HItSpark mặc định, tự nhuộm theo màu súng")]
    public GameObject hitEffectPrefab;
    public int pellets = 1;                    // số viên mỗi lần bắn (shotgun > 1)
    public float spreadAngle = 0f;             // góc giữa các viên (xòe quạt)
    public float jitterAngle = 0f;             // lệch ngẫu nhiên +- độ (SMG, lửa)
    public float bulletSpeed = 12f;
    [Tooltip("Đạn tự biến mất sau N giây. 0 = bay tới hết màn hình. Dùng cho tầm ngắn")]
    public float bulletLifetime = 0f;
    [Tooltip("Xuyên thêm N kẻ địch. 99 = xuyên hết")]
    public int pierceCount = 0;
    public float knockback = 3f;
    [Tooltip("> 0: nổ lan khi chạm (rocket)")]
    public float explosionRadius = 0f;
    [Tooltip("Kích thước quả rocket (1 = mặc định ~0.45 x 0.8 unit). Chỉ dùng cho FireMode = Rocket")]
    public float rocketSize = 1f;

    [Header("Beam")]
    public float beamRange = 12f;
    public float beamWidth = 0.12f;
    public float beamLinger = 0.06f;           // tia hiện bao lâu sau mỗi lần bắn
    [Tooltip("Tia nặng (railgun): lõi trắng, vòng sáng ở nòng, tia lửa dọc đường bắn")]
    public bool heavyBeam = false;

    [Header("Effects")]
    public float shakeDuration = 0f;           // rung camera mỗi lần bắn / nổ
    public float shakeMagnitude = 0f;
    public bool hitSparks = true;              // tia lửa khi trúng
    public bool trail = false;                 // đạn để lại vệt hạt (lửa, rocket, độc)

    [Header("Damage Over Time (độc / cháy)")]
    public float dotDamagePerSecond = 0f;      // 0 = không có
    public float dotDuration = 0f;
    public float dotTickInterval = 0.5f;
}