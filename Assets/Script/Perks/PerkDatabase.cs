using System;
using System.Collections.Generic;
using UnityEngine;

/// Kho thẻ perk + luật bốc thẻ. Chỉ có MỘT file (Assets/Perks/PerkDatabase.asset).
/// PerkManager đọc kho này mỗi khi hết wave để bốc 3 thẻ cho người chơi chọn.
[CreateAssetMenu(menuName = "OverKill/Perk Database", fileName = "PerkDatabase")]
public class PerkDatabase : ScriptableObject
{
    [Tooltip("Mọi thẻ có thể xuất hiện. Thẻ không nằm trong danh sách này sẽ không bao giờ ra.")]
    public List<PerkDefinition> perks = new List<PerkDefinition>();

    [Header("Tỉ lệ độ hiếm (không cần cộng đủ 100, tính theo tỉ lệ)")]
    [Min(0f)] public float commonWeight = 70f;
    [Min(0f)] public float rareWeight = 25f;
    [Min(0f)] public float epicWeight = 5f;

    [Header("Luật bốc")]
    [Tooltip("Số thẻ đưa ra mỗi lần chọn.")]
    [Min(1)] public int choiceCount = 3;

    [Tooltip("Hết wave boss thì chắc chắn có ít nhất 1 thẻ từ độ hiếm này trở lên.")]
    public PerkRarity bossGuaranteedRarity = PerkRarity.Rare;

    [Header("Reroll (đổi bộ thẻ bằng coin)")]
    [Min(0)] public int rerollBaseCost = 20;
    [Tooltip("Mỗi lần reroll trong cùng một lượt chơi, giá tăng thêm bấy nhiêu.")]
    [Min(0)] public int rerollCostStep = 10;

    public int RerollCost(int rerollsUsed) => rerollBaseCost + rerollCostStep * Mathf.Max(0, rerollsUsed);

    public float RarityWeight(PerkRarity r) => r switch
    {
        PerkRarity.Rare => rareWeight,
        PerkRarity.Epic => epicWeight,
        _ => commonWeight
    };

    /// Bốc tối đa `choiceCount` thẻ KHÔNG trùng nhau, bỏ qua thẻ đã đạt cấp tối đa.
    /// levelOf: cấp hiện tại của thẻ trong lượt chơi (0 = chưa có).
    /// guaranteeRare: true ở wave boss -> ít nhất 1 thẻ đạt bossGuaranteedRarity trở lên (nếu còn thẻ như vậy).
    /// filter: chỉ bốc thẻ thoả điều kiện (vd hiệu ứng đã được lập trình). null = mọi thẻ.
    public List<PerkDefinition> Draw(Func<PerkDefinition, int> levelOf, bool guaranteeRare,
                                     Func<PerkDefinition, bool> filter = null, System.Random rng = null)
    {
        rng ??= new System.Random();

        List<PerkDefinition> pool = new List<PerkDefinition>();
        foreach (PerkDefinition p in perks)
        {
            if (p == null || p.weight <= 0f) continue;
            if (filter != null && !filter(p)) continue;
            if (p.IsMaxed(levelOf != null ? levelOf(p) : 0)) continue;
            if (!pool.Contains(p)) pool.Add(p);
        }

        List<PerkDefinition> result = new List<PerkDefinition>();

        if (guaranteeRare)
        {
            PerkDefinition rare = Pick(pool, rng, minRarity: bossGuaranteedRarity);
            if (rare != null)
            {
                result.Add(rare);
                pool.Remove(rare);
            }
        }

        while (result.Count < choiceCount && pool.Count > 0)
        {
            PerkDefinition p = Pick(pool, rng, minRarity: PerkRarity.Common);
            if (p == null) break;
            result.Add(p);
            pool.Remove(p);
        }

        // Xáo thứ tự để thẻ được bảo đảm (wave boss) không luôn nằm ở vị trí đầu.
        for (int i = result.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (result[i], result[j]) = (result[j], result[i]);
        }

        return result;
    }

    /// Chọn 1 thẻ: trọng số = tỉ lệ độ hiếm (chia đều cho các thẻ cùng độ hiếm còn trong pool) x weight của thẻ.
    /// Nhờ chia đều, tỉ lệ 70/25/5 là tỉ lệ ra ĐỘ HIẾM, không phụ thuộc mỗi độ hiếm có bao nhiêu thẻ.
    private PerkDefinition Pick(List<PerkDefinition> pool, System.Random rng, PerkRarity minRarity)
    {
        Dictionary<PerkRarity, float> rarityTotal = new Dictionary<PerkRarity, float>();
        foreach (PerkDefinition p in pool)
        {
            if (p.rarity < minRarity) continue;
            rarityTotal.TryGetValue(p.rarity, out float t);
            rarityTotal[p.rarity] = t + p.weight;
        }

        float sum = 0f;
        foreach (PerkDefinition p in pool)
        {
            if (p.rarity < minRarity) continue;
            sum += Score(p, rarityTotal);
        }
        if (sum <= 0f) return null;

        double roll = rng.NextDouble() * sum;
        foreach (PerkDefinition p in pool)
        {
            if (p.rarity < minRarity) continue;
            roll -= Score(p, rarityTotal);
            if (roll <= 0d) return p;
        }

        // Sai số làm tròn: trả thẻ hợp lệ cuối cùng.
        for (int i = pool.Count - 1; i >= 0; i--)
            if (pool[i].rarity >= minRarity) return pool[i];
        return null;
    }

    private float Score(PerkDefinition p, Dictionary<PerkRarity, float> rarityTotal)
    {
        float total = rarityTotal.TryGetValue(p.rarity, out float t) ? t : 0f;
        if (total <= 0f) return 0f;
        return RarityWeight(p.rarity) * (p.weight / total);
    }
}
