using System;
using System.Collections;
using FMODUnity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Hiển thị MỘT thẻ perk (gắn trên PerkCard.prefab) và đổi giao diện theo độ hiếm:
///   Common - không viền sáng, chữ kem.
///   Rare   - viền xanh nhấp nháy nhẹ, nhãn + tên màu xanh, tiếng "ting" khi hiện.
///   Epic   - viền tím nhấp nháy mạnh, vệt sáng quét chéo qua thẻ, hiện sau cùng và nảy to hơn.
/// Mọi hiệu ứng chạy theo thời gian thực (unscaled) nên vẫn chạy khi game đang dừng lúc chọn thẻ.
///
/// Dùng:  view.Show(perk, levelHienTai, viTri);   view.Clicked += v => ...;   view.Hide();
/// Các ô tham chiếu để trống sẽ tự tìm theo tên object con (Glow, Frame, RarityBadge/Label,
/// IconSlot/Icon, Name, Level, Desc, KeyHint) nên gắn thẳng vào prefab cũ cũng chạy.
[DisallowMultipleComponent]
public class PerkCardView : MonoBehaviour
{
    [Header("Tham chiếu (để trống = tự tìm theo tên object con)")]
    [SerializeField] private Image _glow;
    [SerializeField] private Image _frame;
    [SerializeField] private TMP_Text _rarityLabel;
    [SerializeField] private Image _icon;
    [SerializeField] private TMP_Text _name;
    [SerializeField] private TMP_Text _level;
    [SerializeField] private TMP_Text _desc;
    [SerializeField] private TMP_Text _keyHint;
    [Tooltip("Vùng chứa vệt sáng (có RectMask2D). Để trống = tự tạo khi cần.")]
    [SerializeField] private RectTransform _shineArea;

    [Header("Âm thanh khi thẻ hiện ra (để trống = im)")]
    [SerializeField] private EventReference _rareRevealEvent;
    [SerializeField] private EventReference _epicRevealEvent;

    [Header("Viền sáng nhấp nháy")]
    [SerializeField] private Vector2 _rareGlowAlpha = new Vector2(0.45f, 0.85f);
    [SerializeField] private float _rareGlowSpeed = 2f;
    [SerializeField] private Vector2 _epicGlowAlpha = new Vector2(0.6f, 1f);
    [SerializeField] private float _epicGlowSpeed = 3.5f;

    [Header("Vệt sáng (chỉ Epic)")]
    [SerializeField] private float _shineInterval = 2.4f;
    [SerializeField] private float _shineDuration = 0.6f;
    [SerializeField, Range(0f, 1f)] private float _shineAlpha = 0.35f;

    [Header("Hiện thẻ")]
    [Tooltip("Mỗi thẻ hiện sau thẻ trước bấy nhiêu giây.")]
    [SerializeField] private float _revealStagger = 0.1f;
    [SerializeField] private float _revealDuration = 0.25f;
    [Tooltip("Thẻ Epic hiện trễ thêm bấy nhiêu giây (để hiện sau cùng).")]
    [SerializeField] private float _epicExtraDelay = 0.15f;

    [Header("Xem thử (chuột phải tên component > Preview, khi đang Play)")]
    [Tooltip("Kéo một file Perk_... vào đây rồi chuột phải component > Preview để xem giao diện.")]
    [SerializeField] private PerkDefinition _previewPerk;

    public event Action<PerkCardView> Clicked;

    public PerkDefinition Perk { get; private set; }
    public int Index { get; private set; }
    public bool IsRevealed { get; private set; }

    private Button _button;
    private CanvasGroup _group;
    private MenuButtonHover _hover;
    private RectTransform _shine;
    private Color _glowBase = Color.white;
    private float _shineTimer;
    private Coroutine _revealCo;
    private bool _resolved;

    // ------------------------------------------------------------------ API

    /// Đổ dữ liệu thẻ vào và chạy hiệu ứng hiện ra.
    /// currentLevel: cấp hiện có của thẻ trong lượt chơi (0 = chưa có). index: vị trí 0, 1, 2 (dùng cho [1] [2] [3]).
    public void Show(PerkDefinition perk, int currentLevel, int index, bool animate = true)
    {
        Resolve();

        Perk = perk;
        Index = index;
        gameObject.SetActive(true);

        if (perk == null)
        {
            Hide();
            return;
        }

        PerkRarity rarity = perk.rarity;
        Color rarityColor = PerkDefinition.RarityColor(rarity);

        if (_icon != null)
        {
            _icon.sprite = perk.icon;
            _icon.enabled = perk.icon != null;
        }
        if (_name != null)
        {
            _name.text = perk.displayName;
            _name.color = rarityColor;
        }
        if (_rarityLabel != null)
        {
            _rarityLabel.text = PerkDefinition.RarityLabel(rarity);
            _rarityLabel.color = rarityColor;
        }
        if (_level != null) _level.text = perk.LevelLabelFor(currentLevel);
        if (_desc != null) _desc.text = perk.DescriptionFor(currentLevel);
        if (_keyHint != null) _keyHint.text = "[" + (index + 1) + "]";

        bool glow = rarity != PerkRarity.Common;
        if (_glow != null)
        {
            _glow.gameObject.SetActive(glow);
            _glowBase = rarityColor;
            _glow.color = rarityColor;
        }

        bool shine = rarity == PerkRarity.Epic;
        if (shine) EnsureShine();
        if (_shineArea != null) _shineArea.gameObject.SetActive(shine);
        _shineTimer = _shineInterval * 0.5f;   // vệt đầu tiên quét sớm hơn

        if (_revealCo != null) StopCoroutine(_revealCo);
        if (animate && isActiveAndEnabled)
            _revealCo = StartCoroutine(RevealRoutine(rarity, index));
        else
            FinishReveal();
    }

    public void Hide()
    {
        if (_revealCo != null)
        {
            StopCoroutine(_revealCo);
            _revealCo = null;
        }
        IsRevealed = false;
        Perk = null;
        gameObject.SetActive(false);
    }

    /// Cho script khác (phím 1/2/3) bấm thẻ giống như click chuột.
    public void Press()
    {
        if (!IsRevealed || Perk == null) return;
        if (_button != null && !_button.interactable) return;
        Clicked?.Invoke(this);
    }

    [ContextMenu("Preview")]
    private void Preview()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[PerkCardView] Hãy bấm Play rồi mới Preview (hiệu ứng chạy theo thời gian thực).", this);
            return;
        }
        if (_previewPerk == null)
        {
            Debug.LogWarning("[PerkCardView] Chưa kéo thẻ nào vào ô Preview Perk.", this);
            return;
        }
        Show(_previewPerk, 0, transform.GetSiblingIndex());
    }

    // ------------------------------------------------------------------ vòng đời

    private void Awake()
    {
        Resolve();
        if (_button != null) _button.onClick.AddListener(Press);
    }

    private void OnDestroy()
    {
        if (_button != null) _button.onClick.RemoveListener(Press);
    }

    private void Update()
    {
        if (Perk == null) return;

        AnimateGlow();
        AnimateShine();
    }

    // ------------------------------------------------------------------ hiệu ứng

    private IEnumerator RevealRoutine(PerkRarity rarity, int index)
    {
        IsRevealed = false;

        // Tạm tắt hover (nó cũng điều khiển scale) cho tới khi hiện xong.
        if (_hover != null) _hover.enabled = false;
        if (_button != null) _button.interactable = false;

        bool epic = rarity == PerkRarity.Epic;
        float delay = index * _revealStagger + (epic ? _epicExtraDelay : 0f);
        float overshoot = epic ? 1.15f : 1.06f;

        transform.localScale = Vector3.one * 0.6f;
        if (_group != null) _group.alpha = 0f;

        float wait = 0f;
        while (wait < delay)
        {
            wait += Time.unscaledDeltaTime;
            yield return null;
        }

        PlayRevealSound(rarity);

        float dur = Mathf.Max(0.01f, _revealDuration * (epic ? 1.4f : 1f));
        float t = 0f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / dur);

            // 0 -> 70%: phóng từ 0.6 lên overshoot; 70% -> 100%: thu về 1
            float scale = k < 0.7f
                ? Mathf.Lerp(0.6f, overshoot, EaseOut(k / 0.7f))
                : Mathf.Lerp(overshoot, 1f, EaseOut((k - 0.7f) / 0.3f));

            transform.localScale = Vector3.one * scale;
            if (_group != null) _group.alpha = Mathf.Clamp01(k / 0.4f);
            yield return null;
        }

        _revealCo = null;
        FinishReveal();
    }

    private void FinishReveal()
    {
        transform.localScale = Vector3.one;
        if (_group != null) _group.alpha = 1f;
        if (_button != null) _button.interactable = true;
        if (_hover != null) _hover.enabled = true;
        IsRevealed = true;
    }

    private void AnimateGlow()
    {
        if (_glow == null || !_glow.gameObject.activeSelf || Perk == null) return;

        bool epic = Perk.rarity == PerkRarity.Epic;
        Vector2 range = epic ? _epicGlowAlpha : _rareGlowAlpha;
        float speed = epic ? _epicGlowSpeed : _rareGlowSpeed;

        float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * speed * Mathf.PI);
        Color c = _glowBase;
        c.a = Mathf.Lerp(range.x, range.y, wave);
        _glow.color = c;
    }

    private void AnimateShine()
    {
        if (_shine == null || _shineArea == null || !_shineArea.gameObject.activeSelf) return;

        _shineTimer += Time.unscaledDeltaTime;
        float cycle = Mathf.Max(_shineInterval, _shineDuration + 0.05f);
        if (_shineTimer >= cycle) _shineTimer -= cycle;

        Image img = _shine.GetComponent<Image>();
        float width = _shineArea.rect.width;

        if (_shineTimer > _shineDuration)
        {
            if (img != null) img.enabled = false;
            return;
        }

        float k = _shineTimer / _shineDuration;
        if (img != null)
        {
            img.enabled = true;
            Color c = Color.white;
            c.a = _shineAlpha * Mathf.Sin(k * Mathf.PI);   // mờ ở 2 đầu, sáng nhất ở giữa
            img.color = c;
        }

        float x = Mathf.Lerp(-width * 0.75f, width * 0.75f, k);
        _shine.anchoredPosition = new Vector2(x, 0f);
    }

    private void PlayRevealSound(PerkRarity rarity)
    {
        EventReference ev = rarity == PerkRarity.Epic ? _epicRevealEvent
                          : rarity == PerkRarity.Rare ? _rareRevealEvent
                          : default;
        if (!ev.IsNull) RuntimeManager.PlayOneShot(ev);
    }

    private static float EaseOut(float x)
    {
        x = Mathf.Clamp01(x);
        return 1f - (1f - x) * (1f - x);
    }

    // ------------------------------------------------------------------ tìm tham chiếu

    private void Resolve()
    {
        if (_resolved) return;
        _resolved = true;

        _button = GetComponent<Button>();
        _hover = GetComponent<MenuButtonHover>();
        _group = GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();

        if (_glow == null) _glow = Find<Image>("Glow");
        if (_frame == null) _frame = Find<Image>("Frame");
        if (_rarityLabel == null) _rarityLabel = Find<TMP_Text>("RarityBadge/Label");
        if (_icon == null) _icon = Find<Image>("IconSlot/Icon");
        if (_name == null) _name = Find<TMP_Text>("Name");
        if (_level == null) _level = Find<TMP_Text>("Level");
        if (_desc == null) _desc = Find<TMP_Text>("Desc");
        if (_keyHint == null) _keyHint = Find<TMP_Text>("KeyHint");
        if (_shineArea == null)
        {
            Transform t = transform.Find("ShineArea");
            if (t != null) _shineArea = (RectTransform)t;
        }
        if (_shineArea != null && _shineArea.childCount > 0)
            _shine = (RectTransform)_shineArea.GetChild(0);
    }

    private T Find<T>(string path) where T : Component
    {
        Transform t = transform.Find(path);
        return t != null ? t.GetComponent<T>() : null;
    }

    /// Tạo vùng vệt sáng nếu prefab chưa có: nằm ngay trên Frame, cắt theo khung thẻ.
    private void EnsureShine()
    {
        if (_shineArea != null && _shine != null) return;

        if (_shineArea == null)
        {
            GameObject area = new GameObject("ShineArea", typeof(RectTransform), typeof(RectMask2D));
            area.layer = gameObject.layer;
            area.transform.SetParent(transform, false);
            _shineArea = (RectTransform)area.transform;
            _shineArea.anchorMin = Vector2.zero;
            _shineArea.anchorMax = Vector2.one;
            _shineArea.offsetMin = new Vector2(6f, 6f);
            _shineArea.offsetMax = new Vector2(-6f, -6f);

            // Ngay trên Frame để chữ / icon vẫn nằm trên vệt sáng.
            if (_frame != null) area.transform.SetSiblingIndex(_frame.transform.GetSiblingIndex() + 1);
        }

        if (_shine == null)
        {
            GameObject bar = new GameObject("Shine", typeof(RectTransform), typeof(Image));
            bar.layer = gameObject.layer;
            bar.transform.SetParent(_shineArea, false);
            _shine = (RectTransform)bar.transform;
            _shine.anchorMin = _shine.anchorMax = new Vector2(0.5f, 0.5f);
            _shine.pivot = new Vector2(0.5f, 0.5f);
            _shine.sizeDelta = new Vector2(56f, 900f);
            _shine.localRotation = Quaternion.Euler(0f, 0f, -20f);

            Image img = bar.GetComponent<Image>();
            img.raycastTarget = false;
            img.color = new Color(1f, 1f, 1f, 0f);
        }
    }
}
