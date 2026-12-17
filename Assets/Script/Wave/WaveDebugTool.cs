using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// Tool debug: nhảy thẳng tới 1 wave bất kỳ ngay trong lúc chơi (Editor và cả bản build).
///
/// - TỰ ĐỘNG xuất hiện ở scene nào có WaveManager (Game). KHÔNG cần kéo vào scene / gán gì cả.
/// - Nút "DBG" nhỏ ở góc dưới-trái màn hình -> bấm để mở bảng chọn wave. (Phím tắt: ` hoặc F1 trên PC.)
/// - Bảng có -10 -5 -1 +1 +5 +10, bấm GO để nhảy. Game tạm dừng trong lúc bảng mở.
///
/// TRƯỚC KHI PHÁT HÀNH: đặt EnabledInBuild = false để bản build thật không còn nút DBG.
/// (Trong Editor tool luôn bật.)
public class WaveDebugTool : MonoBehaviour
{
    // ===== BẬT / TẮT TOOL TRONG BẢN BUILD =====
    private static readonly bool EnabledInBuild = true;

    private const int MaxWave = 999;

    private WaveManager _waveManager;
    private GameObject _panel;
    private TMP_Text _valueText;
    private TMP_Text _currentText;
    private int _target = 1;
    private float _savedTimeScale = 1f;
    private bool _open;

    // ---------- Khởi tạo tự động ----------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        TrySpawn();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TrySpawn();

    private static void TrySpawn()
    {
        if (!EnabledInBuild && !Application.isEditor) return;
        if (FindFirstObjectByType<WaveManager>() == null) return;
        if (FindFirstObjectByType<WaveDebugTool>() != null) return;

        new GameObject("WaveDebugTool").AddComponent<WaveDebugTool>();
    }

    private void Awake()
    {
        _waveManager = FindFirstObjectByType<WaveManager>();
        EnsureEventSystem();
        BuildUI();
    }

    private void OnDestroy()
    {
        // Đang mở bảng mà đổi scene thì trả lại timeScale.
        if (_open) Time.timeScale = _savedTimeScale;
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.backquoteKey.wasPressedThisFrame || kb.f1Key.wasPressedThisFrame)
            SetOpen(!_open);
    }

    // ---------- Logic ----------

    private void SetOpen(bool open)
    {
        if (open == _open) return;
        _open = open;
        _panel.SetActive(open);

        if (open)
        {
            _savedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            _target = _waveManager != null ? Mathf.Max(1, _waveManager.CurrentWave) : 1;
            Refresh();
        }
        else
        {
            Time.timeScale = Mathf.Approximately(_savedTimeScale, 0f) ? 1f : _savedTimeScale;
        }
    }

    private void Add(int delta)
    {
        _target = Mathf.Clamp(_target + delta, 1, MaxWave);
        Refresh();
    }

    private void Go()
    {
        if (_waveManager == null)
        {
            Debug.LogWarning("WaveDebugTool: không tìm thấy WaveManager.");
            return;
        }

        if (GameManager.IsGameOver)
        {
            Debug.LogWarning("WaveDebugTool: người chơi đã chết, không nhảy wave được.");
            return;
        }

        SetOpen(false);
        _waveManager.JumpToWave(_target);
    }

    private void Refresh()
    {
        _valueText.text = _target.ToString();
        int cur = _waveManager != null ? _waveManager.CurrentWave : 0;
        _currentText.text = $"CURRENT: WAVE {cur}";
    }

    // ---------- Dựng UI bằng code ----------

    private static void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null) return;

        GameObject es = new GameObject("EventSystem");
        es.AddComponent<EventSystem>();
        es.AddComponent<StandaloneInputModule>();
    }

    private void BuildUI()
    {
        // Canvas
        GameObject canvasGO = new GameObject("DebugCanvas");
        canvasGO.transform.SetParent(transform, false);

        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGO.AddComponent<GraphicRaycaster>();

        // Vùng an toàn (tai thỏ)
        RectTransform safe = NewRect("SafeArea", canvasGO.transform);
        Stretch(safe);
        safe.gameObject.AddComponent<SafeAreaFitter>();

        // Nút DBG (góc dưới-trái)
        Button toggle = NewButton("DbgButton", safe, "DBG", new Color(0.12f, 0.1f, 0.09f, 0.75f), 26);
        RectTransform tr = (RectTransform)toggle.transform;
        tr.anchorMin = tr.anchorMax = tr.pivot = new Vector2(0f, 0f);
        tr.anchoredPosition = new Vector2(16f, 16f);
        tr.sizeDelta = new Vector2(120f, 56f);
        toggle.onClick.AddListener(() => SetOpen(!_open));

        // Bảng chọn wave
        _panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        _panel.transform.SetParent(safe, false);
        Stretch((RectTransform)_panel.transform);
        _panel.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);   // nền mờ chặn click xuyên xuống game

        RectTransform box = NewRect("Box", _panel.transform);
        box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0.5f);
        box.sizeDelta = new Vector2(820f, 560f);
        Image boxImg = box.gameObject.AddComponent<Image>();
        boxImg.color = new Color(0.13f, 0.1f, 0.09f, 0.97f);

        NewLabel("Title", box, "JUMP TO WAVE", 40, new Vector2(0f, 230f), new Vector2(760f, 60f));
        _currentText = NewLabel("Current", box, "", 24, new Vector2(0f, 180f), new Vector2(760f, 40f));
        _valueText = NewLabel("Value", box, "1", 110, new Vector2(0f, 90f), new Vector2(760f, 140f));

        // Hàng nút tăng/giảm
        int[] steps = { -10, -5, -1, 1, 5, 10 };
        float w = 110f, gap = 16f;
        float startX = -((steps.Length * w + (steps.Length - 1) * gap) * 0.5f) + w * 0.5f;

        for (int i = 0; i < steps.Length; i++)
        {
            int delta = steps[i];
            string label = delta > 0 ? "+" + delta : delta.ToString();
            Button b = NewButton("Step" + label, box, label, new Color(0.45f, 0.28f, 0.15f, 1f), 32);
            RectTransform r = (RectTransform)b.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = new Vector2(startX + i * (w + gap), -40f);
            r.sizeDelta = new Vector2(w, 80f);
            b.onClick.AddListener(() => Add(delta));
        }

        // GO / CLOSE
        Button go = NewButton("Go", box, "GO", new Color(0.75f, 0.2f, 0.15f, 1f), 48);
        RectTransform gr = (RectTransform)go.transform;
        gr.anchorMin = gr.anchorMax = gr.pivot = new Vector2(0.5f, 0.5f);
        gr.anchoredPosition = new Vector2(-150f, -190f);
        gr.sizeDelta = new Vector2(280f, 100f);
        go.onClick.AddListener(Go);

        Button close = NewButton("Close", box, "CLOSE", new Color(0.3f, 0.3f, 0.3f, 1f), 32);
        RectTransform cr = (RectTransform)close.transform;
        cr.anchorMin = cr.anchorMax = cr.pivot = new Vector2(0.5f, 0.5f);
        cr.anchoredPosition = new Vector2(150f, -190f);
        cr.sizeDelta = new Vector2(280f, 100f);
        close.onClick.AddListener(() => SetOpen(false));

        _panel.SetActive(false);
    }

    // ---------- Helper dựng UI ----------

    private static RectTransform NewRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
    }

    private static TMP_Text NewLabel(string name, Transform parent, string text, float size, Vector2 pos, Vector2 dim)
    {
        RectTransform r = NewRect(name, parent);
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = pos;
        r.sizeDelta = dim;

        TextMeshProUGUI t = r.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.alignment = TextAlignmentOptions.Center;
        t.color = Color.white;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }

    private static Button NewButton(string name, Transform parent, string label, Color color, float fontSize)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);

        Image img = go.GetComponent<Image>();
        img.color = color;

        Button btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        btn.navigation = new Navigation { mode = Navigation.Mode.None };

        ColorBlock cb = btn.colors;
        cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
        cb.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
        btn.colors = cb;

        RectTransform tr = NewRect("Text", go.transform);
        Stretch(tr);
        TextMeshProUGUI t = tr.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = label;
        t.fontSize = fontSize;
        t.alignment = TextAlignmentOptions.Center;
        t.color = Color.white;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;

        return btn;
    }
}
