using System.Collections;
using FMODUnity;
using UnityEngine;

/// Lưu / áp dụng âm lượng và mute cho các Bus của FMOD.
/// Đặt tên Bus trong FMOD Studio đúng như bên dưới (hoặc sửa hằng số cho khớp).
public static class GameVolume
{
    public const string MasterBus = "bus:/";
    public const string MusicBus  = "bus:/Music";
    public const string SfxBus    = "bus:/SFX";

    private const string PrefPrefix = "volume_";
    private const string MutePref   = "mute_all";
    private const float DefaultSlider = 0.8f;

    // ---------------- Âm lượng từng bus (slider) ----------------
    public static float Load(string busPath)
    {
        return PlayerPrefs.GetFloat(PrefPrefix + busPath, DefaultSlider);
    }

    /// slider01: 0..1 từ UI Slider.
    public static void Set(string busPath, float slider01, bool save = true)
    {
        slider01 = Mathf.Clamp01(slider01);

        if (save)
        {
            PlayerPrefs.SetFloat(PrefPrefix + busPath, slider01);
            PlayerPrefs.Save();
        }

        // Tai người nghe theo thang log, nên bình phương để thanh trượt "đều tay" hơn
        float gain = slider01 * slider01;

        try
        {
            RuntimeManager.GetBus(busPath).setVolume(gain);
        }
        catch (BusNotFoundException e)
        {
            Debug.LogWarning($"GameVolume: không tìm thấy bus '{busPath}' (đã build bank chưa?). {e.Message}");
        }
    }

    // ---------------- Tắt / bật tất cả âm thanh (nút Mute) ----------------
    public static bool IsMuted => PlayerPrefs.GetInt(MutePref, 0) == 1;

    /// Mute bus Master. Mute độc lập với volume nên bật lại là về đúng mức slider cũ.
    public static void SetMuted(bool muted, bool save = true)
    {
        if (save)
        {
            PlayerPrefs.SetInt(MutePref, muted ? 1 : 0);
            PlayerPrefs.Save();
        }

        try
        {
            var bus = RuntimeManager.GetBus(MasterBus);

            // Vừa mute vừa hạ volume Master về 0 cho chắc. Master không có slider riêng,
            // còn Music/SFX là bus con nên vẫn giữ nguyên mức slider khi bật lại tiếng.
            bus.setVolume(muted ? 0f : 1f);
            bus.setMute(muted);
        }
        catch (BusNotFoundException e)
        {
            Debug.LogWarning($"GameVolume: không mute được bus Master. {e.Message}");
        }
    }

    // ---------------- Tạm dừng âm thanh gameplay (Pause, màn chọn perk) ----------------
    /// Tạm dừng / chạy tiếp bus SFX. Bus UI và Music không bị ảnh hưởng, nên tiếng bấm nút và nhạc vẫn phát.
    /// Không làm gì nếu FMOD chưa chạy hoặc đã tắt (vd lúc thoát Play mode), nên gọi trong OnDestroy vẫn an toàn.
    public static void SetGameplaySfxPaused(bool paused)
    {
        if (!RuntimeManager.IsInitialized) return;

        if (RuntimeManager.StudioSystem.getBus(SfxBus, out FMOD.Studio.Bus bus) == FMOD.RESULT.OK)
            bus.setPaused(paused);
    }

    public static void ApplyAll()
    {
        Set(MusicBus, Load(MusicBus), false);
        Set(SfxBus,   Load(SfxBus),   false);
        SetMuted(IsMuted, false);
    }

    // ---- Tự áp dụng cài đặt đã lưu ngay khi game chạy (kể cả ở Main Menu chưa có slider) ----
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        var go = new GameObject("[GameVolumeBootstrap]");
        Object.DontDestroyOnLoad(go);
        go.AddComponent<Runner>();
    }

    private class Runner : MonoBehaviour
    {
        private IEnumerator Start()
        {
            // Chờ FMOD load xong bank Master
            while (!RuntimeManager.HasBankLoaded("Master"))
                yield return null;

            ApplyAll();
            Destroy(gameObject);
        }
    }
}