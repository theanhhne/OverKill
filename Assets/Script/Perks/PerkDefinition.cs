using UnityEngine;

/// Độ hiếm của thẻ perk. Quyết định tỉ lệ xuất hiện (xem PerkDatabase) và màu hiển thị.
public enum PerkRarity
{
    Common,
    Rare,
    Epic
}

/// Thẻ làm gì. Mỗi giá trị ứng với một kiểu hiệu ứng; số cụ thể nằm ở PerkDefinition.valuePerLevel.
public enum PerkEffect
{
    // ----- Common: cộng chỉ số -----
    DamagePercent,        // +% sát thương
    FireRatePercent,      // +% tốc độ bắn
    MoveSpeedPercent,     // +% tốc chạy
    MaxHealth,            // +máu tối đa và hồi đúng chừng đó máu
    MaxAmmo,              // +đạn tối đa và nạp đầy
    DashCooldownPercent,  // -% thời gian hồi dash
    MagnetRadius,         // +bán kính hút coin (đơn vị world)

    // ----- Rare -----
    Pierce,               // đạn xuyên thêm N quái
    ExtraProjectile,      // +N viên mỗi lần bắn
    CritChance,           // +% cơ hội chí mạng (x2 sát thương)
    LifestealOnKill,      // giết quái hồi N máu

    // ----- Epic -----
    CorpseExplosion,      // quái chết nổ, gây N sát thương xung quanh
    Ricochet,             // đạn trúng quái nảy sang N con gần nhất
    SecondWind            // chết lần đầu thì sống lại với N% máu
}

/// Dữ liệu của một thẻ perk (chọn 1 trong 3 sau mỗi wave).
/// Tạo mới: chuột phải trong Project > Create > OverKill > Perk, hoặc menu Tools/Perks/Create Default Perks.
/// Thêm thẻ mới chỉ cần tạo file và kéo vào PerkDatabase, không phải sửa code
/// (trừ khi cần một PerkEffect mới).
[CreateAssetMenu(menuName = "OverKill/Perk", fileName = "Perk_New")]
public class PerkDefinition : ScriptableObject
{
    [Header("Hiển thị")]
    [Tooltip("Mã duy nhất, dùng để lưu / ghi log (vd: damage_up).")]
    public string id = "new_perk";

    [Tooltip("Tên trên thẻ. Font pixel không có dấu tiếng Việt nên dùng tiếng Anh, viết HOA.")]
    public string displayName = "NEW PERK";

    [Tooltip("Mô tả trên thẻ. {value} = giá trị của cấp tiếp theo, {total} = tổng sau khi chọn.")]
    [TextArea(2, 4)]
    public string description = "+{value}%";

    public Sprite icon;

    [Header("Xuất hiện")]
    public PerkRarity rarity = PerkRarity.Common;

    [Tooltip("Số lần chọn tối đa trong một lượt chơi. Đạt tối đa thì thẻ không xuất hiện nữa.")]
    [Min(1)] public int maxLevel = 1;

    [Tooltip("Tỉ lệ ra so với các thẻ CÙNG độ hiếm (1 = bình thường, 2 = gấp đôi, 0 = không bao giờ ra).")]
    [Min(0f)] public float weight = 1f;

    [Header("Hiệu ứng")]
    public PerkEffect effect;

    [Tooltip("Giá trị cộng thêm MỖI cấp. Đơn vị tuỳ hiệu ứng: % , máu, đạn, số viên, đơn vị world...")]
    public float valuePerLevel = 10f;

    /// Tổng giá trị khi đạt cấp `level`.
    public float TotalAt(int level) => valuePerLevel * Mathf.Max(0, level);

    /// Mô tả cho thẻ khi người chơi đang ở cấp `currentLevel` (sắp lên currentLevel + 1).
    public string DescriptionFor(int currentLevel)
    {
        string text = description ?? string.Empty;
        return text
            .Replace("{value}", Format(valuePerLevel))
            .Replace("{total}", Format(TotalAt(currentLevel + 1)));
    }

    /// Dòng cấp trên thẻ, vd "NEW", "LV 1 > 2", "MAX".
    public string LevelLabelFor(int currentLevel)
    {
        if (maxLevel <= 1) return currentLevel <= 0 ? "NEW" : "MAX";
        if (currentLevel <= 0) return "NEW  (MAX " + maxLevel + ")";
        return "LV " + currentLevel + " > " + (currentLevel + 1);
    }

    public bool IsMaxed(int currentLevel) => currentLevel >= maxLevel;

    public static string RarityLabel(PerkRarity r) => r switch
    {
        PerkRarity.Rare => "RARE",
        PerkRarity.Epic => "EPIC",
        _ => "COMMON"
    };

    /// Màu chữ / viền theo độ hiếm (khớp với BuildPerkChoicePrefab).
    public static Color RarityColor(PerkRarity r) => r switch
    {
        PerkRarity.Rare => new Color32(0x4F, 0xA3, 0xFF, 255),
        PerkRarity.Epic => new Color32(0xB9, 0x6B, 0xFF, 255),
        _ => new Color32(0xFF, 0xF4, 0xE6, 255)
    };

    private static string Format(float v)
    {
        return Mathf.Approximately(v, Mathf.Round(v)) ? Mathf.RoundToInt(v).ToString() : v.ToString("0.#");
    }

    private void OnValidate()
    {
        if (string.IsNullOrWhiteSpace(id)) id = name;
    }
}
