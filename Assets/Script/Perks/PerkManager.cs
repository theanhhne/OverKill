using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// Điều khiển việc chọn perk giữa các wave (đặt MỘT object trong scene Game, menu Tools/Perks/Setup Perk Manager).
///
/// Luồng: WaveManager hết wave -> yield return PerkManager.Instance.OfferAfterWave(...)
///   -> bốc thẻ từ PerkDatabase -> dừng game -> PerkChoiceUI hiện 3 thẻ
///   -> người chơi chọn (hoặc reroll bằng coin) -> áp hiệu ứng -> chạy tiếp game -> WaveManager sang wave mới.
///
/// Khi bot playtest đang chạy: tự chọn ngẫu nhiên, không dừng game, không hiện UI.
public class PerkManager : MonoBehaviour
{
    public static PerkManager Instance { get; private set; }

    /// true trong lúc người chơi đang chọn thẻ (game đang dừng). PauseMenu dựa vào đây để không mở chồng lên.
    public static bool IsChoosing => Instance != null && Instance._choosing;

    [SerializeField] private PerkDatabase _database;
    [SerializeField] private PerkChoiceUI _ui;

    [Header("Khi nào được chọn")]
    [Tooltip("Tắt để chơi không có perk (vd để so sánh độ khó).")]
    [SerializeField] private bool _enabled = true;
    [Tooltip("Lần chọn perk ĐẦU TIÊN xuất hiện sau khi hết wave này (1 = ngay sau wave 1). Trước wave này không có perk, kể cả wave boss.")]
    [SerializeField, Min(1)] private int _firstOfferWave = 1;
    [Tooltip("Từ lần đầu, cứ mỗi bấy nhiêu wave thì được chọn 1 lần (1 = sau mọi wave). Đặt số rất lớn (vd 999) = không chọn theo chu kỳ.")]
    [SerializeField, Min(1)] private int _offerEveryWaves = 1;
    [Tooltip("Bật: hết wave boss (từ First Offer Wave trở đi) LUÔN được chọn perk, có ít nhất 1 thẻ Rare+.\nTắt: wave boss chỉ được chọn nếu trùng lịch Offer Every Waves, và không bảo đảm thẻ Rare.")]
    [SerializeField] private bool _offerOnBossWaves = true;
    [Tooltip("Chờ bấy nhiêu giây (thời gian thật) sau khi hết wave rồi mới hiện thẻ, cho người chơi kịp thấy quái cuối chết.")]
    [SerializeField, Min(0f)] private float _delayBeforeOffer = 0.6f;

    [Header("Debug (chỉ chạy trong Editor / bản Development Build)")]
    [Tooltip("F2 = mở màn chọn thẻ ngay. Shift+F2 = như wave boss (chắc chắn có thẻ Rare+). F3 = chỉ thẻ Rare / Epic.")]
    [SerializeField] private bool _debugKeys = true;
    [Tooltip("Kéo một thẻ vào đây rồi chuột phải tên component > Debug: Give Perk (khi đang Play).")]
    [SerializeField] private PerkDefinition _debugPerk;

    private bool _choosing;
    private PerkDefinition _picked;
    private List<PerkDefinition> _current = new List<PerkDefinition>();
    private int _rerollsUsed;
    private bool _bossWave;
    private readonly System.Random _rng = new System.Random();
    private Func<PerkDefinition, bool> _extraFilter;   // debug F3: chỉ Rare / Epic

    // ------------------------------------------------------------------ vòng đời

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        RunPerks.Reset();   // mỗi lần vào scene Game là một lượt chơi mới

        // Hiệu ứng chiến đấu của perk Rare / Epic (xuyên, chí mạng, hút máu, xác nổ, hồi sinh...).
        if (GetComponent<PerkCombat>() == null) gameObject.AddComponent<PerkCombat>();

        if (_ui == null) _ui = FindFirstObjectByType<PerkChoiceUI>(FindObjectsInactive.Include);
        if (_database == null) Debug.LogWarning("[Perks] PerkManager chưa gán PerkDatabase, sẽ không có perk.", this);
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        if (_choosing) Resume();
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    // ------------------------------------------------------------------ API cho WaveManager

    /// Gọi sau khi hết wave. Trả về khi người chơi đã chọn xong (hoặc ngay lập tức nếu không có gì để chọn).
    public IEnumerator OfferAfterWave(int wave, bool bossWave)
    {
        if (!_enabled || _database == null) yield break;
        if (wave < _firstOfferWave) yield break;

        bool bossOffer = bossWave && _offerOnBossWaves;
        bool scheduled = (wave - _firstOfferWave) % _offerEveryWaves == 0;
        if (!bossOffer && !scheduled) yield break;
        if (GameManager.IsGameOver) yield break;

        // Cho quái cuối chết hẳn / coin rơi xong.
        float wait = 0f;
        while (wait < _delayBeforeOffer)
        {
            wait += Time.unscaledDeltaTime;
            yield return null;
        }

        string subtitle = bossWave ? "BOSS DEFEATED!  WAVE " + wave + " CLEARED" : "WAVE " + wave + " CLEARED";
        yield return OfferNow(bossOffer, subtitle, null);   // bossOffer = true -> bảo đảm thẻ Rare+
    }

    /// Bốc thẻ và cho chọn ngay (không kiểm tra wave, không chờ). Dùng chung cho hết wave và phím debug.
    private IEnumerator OfferNow(bool bossWave, string subtitle, Func<PerkDefinition, bool> extraFilter)
    {
        if (_choosing || _database == null) yield break;

        // Đang có pop-up booster thì chờ nó đóng trước (cả 2 đều dừng game).
        while (BoosterPopupUI.IsOpen) yield return null;
        if (GameManager.IsGameOver) yield break;

        _extraFilter = extraFilter;
        _bossWave = bossWave;
        _rerollsUsed = 0;
        _current = Draw();
        if (_current.Count == 0) yield break;   // mọi thẻ đã max hoặc chưa có thẻ nào dùng được

        // Bot playtest: chọn ngẫu nhiên, không dừng game (PlaytestRunner ép timeScale mỗi frame).
        if (BotIsPlaying() || _ui == null)
        {
            Apply(_current[_rng.Next(_current.Count)]);
            yield break;
        }

        _picked = null;
        _choosing = true;
        Pause();

        _ui.Open(_current, RunPerks.LevelOf, subtitle, CurrentRerollCost, OnPicked, OnReroll);

        while (_choosing) yield return null;
    }

    /// Huỷ màn chọn đang mở (vd nhảy wave bằng tool debug). Không áp perk nào.
    public void CancelChoice()
    {
        if (!_choosing) return;
        if (_ui != null) _ui.Close();
        Resume();
    }

    // ------------------------------------------------------------------ chọn / reroll

    private void OnPicked(PerkDefinition perk)
    {
        if (!_choosing || perk == null) return;

        Apply(perk);
        if (_ui != null) _ui.Close();
        Resume();
    }

    private void OnReroll()
    {
        if (!_choosing) return;

        int cost = CurrentRerollCost();
        if (cost < 0 || !PlayerProfile.TrySpend(cost)) return;

        _rerollsUsed++;
        List<PerkDefinition> next = Draw();
        if (next.Count == 0) return;

        _current = next;
        _ui.ShowChoices(_current, RunPerks.LevelOf);
    }

    /// Giá reroll hiện tại; -1 = không cho reroll (kho không đủ thẻ để đổi).
    private int CurrentRerollCost()
    {
        if (_database == null) return -1;
        return _database.RerollCost(_rerollsUsed);
    }

    private List<PerkDefinition> Draw()
    {
        return _database.Draw(RunPerks.LevelOf, _bossWave,
            p => PerkEffects.IsImplemented(p) && (_extraFilter == null || _extraFilter(p)), _rng);
    }

    private void Apply(PerkDefinition perk)
    {
        int level = RunPerks.Add(perk);
        PerkEffects.ApplyOnPick(perk);
        Debug.Log($"[Perks] Chọn {perk.displayName} (cấp {level}/{perk.maxLevel})");
    }

    // ------------------------------------------------------------------ debug

    private static bool DebugAllowed => Application.isEditor || Debug.isDebugBuild;

    private void Update()
    {
        if (!_debugKeys || !DebugAllowed || _choosing || GameManager.IsGameOver) return;

        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        bool shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;

        if (kb.f2Key.wasPressedThisFrame)
        {
            StartCoroutine(OfferNow(shift, shift ? "DEBUG  (BOSS)" : "DEBUG", null));
        }
        else if (kb.f3Key.wasPressedThisFrame)
        {
            StartCoroutine(OfferNow(false, "DEBUG  (RARE / EPIC ONLY)", p => p.rarity != PerkRarity.Common));
        }
    }

    [ContextMenu("Debug: Give Perk")]
    private void DebugGivePerk()
    {
        if (!Application.isPlaying) { Debug.LogWarning("[Perks] Hãy bấm Play trước.", this); return; }
        if (_debugPerk == null) { Debug.LogWarning("[Perks] Chưa kéo thẻ nào vào ô Debug Perk.", this); return; }
        Apply(_debugPerk);
    }

    [ContextMenu("Debug: Give All Perks (+1 cấp mỗi thẻ)")]
    private void DebugGiveAll()
    {
        if (!Application.isPlaying) { Debug.LogWarning("[Perks] Hãy bấm Play trước.", this); return; }
        if (_database == null) return;
        foreach (PerkDefinition p in _database.perks)
            if (p != null && !p.IsMaxed(RunPerks.LevelOf(p))) Apply(p);
    }

    [ContextMenu("Debug: Log Current Perks")]
    private void DebugLogPerks()
    {
        if (RunPerks.Taken.Count == 0) { Debug.Log("[Perks] Chưa có perk nào."); return; }
        foreach (PerkDefinition p in RunPerks.Taken)
            Debug.Log($"[Perks] {p.displayName}: cấp {RunPerks.LevelOf(p)}/{p.maxLevel}");
    }

    // ------------------------------------------------------------------ dừng / chạy game

    private void Pause()
    {
        Time.timeScale = 0f;
        GameVolume.SetGameplaySfxPaused(true);
    }

    private void Resume()
    {
        _choosing = false;
        // Luôn về tốc độ thường. Không khôi phục giá trị cũ vì lúc mở có thể đang dính hit-stop (0.05),
        // khôi phục lại sẽ làm game chậm mãi.
        Time.timeScale = 1f;
        GameVolume.SetGameplaySfxPaused(false);
    }

    private static bool BotIsPlaying()
    {
        return FindFirstObjectByType<PlaytestBot>() != null;
    }
}
