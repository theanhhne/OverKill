using System;
using System.Collections.Generic;
using UnityEngine;

/// Các perk người chơi đã chọn trong LƯỢT CHƠI hiện tại (mất khi chết / chơi lại).
/// Static để mọi script đọc được (PlayerStats, Bullet, PlayerShoot...). PerkManager xoá sạch khi vào scene Game.
public static class RunPerks
{
    private static readonly Dictionary<PerkDefinition, int> Levels = new Dictionary<PerkDefinition, int>();
    private static readonly List<PerkDefinition> Order = new List<PerkDefinition>();   // thứ tự lấy, để hiển thị

    /// Bắn ra khi người chơi lấy thêm một perk (perk, cấp mới).
    public static event Action<PerkDefinition, int> OnPerkAdded;

    /// Các perk đã lấy, theo thứ tự lấy lần đầu.
    public static IReadOnlyList<PerkDefinition> Taken => Order;

    public static int LevelOf(PerkDefinition perk)
    {
        return perk != null && Levels.TryGetValue(perk, out int lv) ? lv : 0;
    }

    /// Tăng cấp perk thêm 1 (không vượt cấp tối đa). Trả về cấp mới.
    public static int Add(PerkDefinition perk)
    {
        if (perk == null) return 0;

        int level = Mathf.Min(LevelOf(perk) + 1, Mathf.Max(1, perk.maxLevel));
        if (!Levels.ContainsKey(perk)) Order.Add(perk);
        Levels[perk] = level;

        OnPerkAdded?.Invoke(perk, level);
        return level;
    }

    /// Tổng giá trị của mọi perk cùng loại hiệu ứng (vd tổng % sát thương).
    public static float Total(PerkEffect effect)
    {
        float sum = 0f;
        foreach (KeyValuePair<PerkDefinition, int> kv in Levels)
        {
            if (kv.Key != null && kv.Key.effect == effect)
                sum += kv.Key.TotalAt(kv.Value);
        }
        return sum;
    }

    public static bool Has(PerkEffect effect) => Total(effect) > 0f;

    /// Xoá toàn bộ perk (bắt đầu lượt chơi mới).
    public static void Reset()
    {
        Levels.Clear();
        Order.Clear();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Reset();
        OnPerkAdded = null;
    }
}
