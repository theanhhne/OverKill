using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// Minimap vuông ở góc màn hình. Nền là ảnh map chụp sẵn (menu OverKill > Bake Minimap).
///
/// Có 3 chế độ, phím M để chuyển lần lượt:
///   Follow - người chơi luôn ở giữa khung, map trượt theo (chỉ thấy một vùng quanh người chơi).
///   Full   - thấy toàn bộ đấu trường, kèm khung vùng camera đang nhìn.
///   Hidden - ẩn minimap.
///
/// Biểu tượng: người chơi (mũi tên theo hướng nhìn), quái (chấm đỏ), boss (chấm to nhấp nháy),
/// hàng thả dù (chấm vàng), thùng nổ (chấm cam). Ở chế độ Follow, quái/thùng ngoài tầm thì ẩn,
/// còn boss và hàng thả dù ngoài tầm được ghim ở mép khung để chỉ hướng.
///
/// Dựng sẵn UI bằng menu  Tools/UI/Build Minimap  (tự tạo khung và nối mọi field).
public class Minimap : MonoBehaviour
{
    public enum Mode { Follow, Full, Hidden }

    [Header("Tham chiếu UI (Build Minimap tự nối)")]
    [Tooltip("Khung vuông hiển thị map (có RectMask2D để cắt phần tràn).")]
    [SerializeField] private RectTransform _mapArea;
    [Tooltip("Ảnh map, con của Map Area. Script tự đặt kích thước và vị trí theo chế độ.")]
    [SerializeField] private RectTransform _mapImage;
    [Tooltip("Lớp chứa biểu tượng (con của Map Area, phủ kín Map Area).")]
    [SerializeField] private RectTransform _iconLayer;
    [SerializeField] private Image _playerIcon;
    [Tooltip("Khung chữ nhật thể hiện vùng camera đang nhìn (chỉ hiện ở chế độ Full).")]
    [SerializeField] private RectTransform _viewFrame;
    [SerializeField] private CanvasGroup _group;

    [Header("Chế độ")]
    [SerializeField] private Mode _startMode = Mode.Follow;
    [Tooltip("Chế độ Follow: số đơn vị world nhìn thấy theo cạnh khung (đấu trường khoảng 27 x 36).")]
    [SerializeField, Min(2f)] private float _followViewSize = 14f;
    [Tooltip("Phím chuyển chế độ Follow -> Full -> Hidden.")]
    [SerializeField] private Key _toggleKey = Key.M;

    [Header("Màu và kích thước biểu tượng (pixel UI)")]
    [SerializeField] private Color _enemyColor = new Color(1f, 0.25f, 0.2f, 1f);
    [SerializeField] private float _enemySize = 9f;
    [SerializeField] private Color _bossColor = new Color(1f, 0.1f, 0.6f, 1f);
    [SerializeField] private float _bossSize = 18f;
    [SerializeField] private Color _dropColor = new Color(1f, 0.85f, 0.1f, 1f);
    [SerializeField] private float _dropSize = 14f;
    [SerializeField] private Color _barrelColor = new Color(1f, 0.55f, 0.15f, 0.9f);
    [SerializeField] private float _barrelSize = 7f;
    [Tooltip("Khoảng cách từ mép khung tới biểu tượng được ghim (boss, hàng thả dù ngoài tầm).")]
    [SerializeField] private float _edgePadding = 8f;

    private readonly List<Image> _enemyIcons = new List<Image>();
    private readonly List<Image> _barrelIcons = new List<Image>();
    private Image _dropIcon;

    private Transform _player;
    private Camera _camera;
    private AirdropManager _airdrop;
    private bool _airdropSearched;
    private Mode _mode;

    // Phép đổi toạ độ của frame hiện tại: mapPos = (world - _centre) * _scale
    private Vector2 _centre;
    private float _scale;
    private Vector2 _half;   // nửa kích thước khung (pixel), dùng để ẩn / ghim biểu tượng ngoài tầm

    public Mode CurrentMode => _mode;

    private void Awake()
    {
        if (_iconLayer == null) _iconLayer = _mapArea;
        if (_group == null) _group = GetComponent<CanvasGroup>();
        _mode = _startMode;

        // Mũi tên người chơi: dùng sprite có sẵn của hệ airdrop nếu chưa gán sprite.
        if (_playerIcon != null && _playerIcon.sprite == null)
            _playerIcon.sprite = AirdropSprites.Arrow;
    }

    /// Đổi chế độ từ code (ví dụ nút trong menu Settings).
    public void SetMode(Mode mode)
    {
        _mode = mode;
    }

    private void LateUpdate()
    {
        HandleToggle();

        bool visible = _mode != Mode.Hidden && !GameManager.IsGameOver;
        if (_group != null) _group.alpha = visible ? 1f : 0f;
        if (!visible || _mapArea == null || _iconLayer == null) return;

        FindPlayer();
        GetBounds(out Vector2 min, out Vector2 max);
        SetupTransform(min, max);

        UpdateMapImage(min, max);
        UpdatePlayer();
        UpdateViewFrame();
        UpdateEnemies();
        UpdateBarrels();
        UpdateDrop();
    }

    // ---------- Đổi toạ độ ----------

    private void SetupTransform(Vector2 min, Vector2 max)
    {
        Vector2 area = _mapArea.rect.size;
        Vector2 arena = max - min;
        _half = area * 0.5f;

        if (_mode == Mode.Follow)
        {
            _scale = Mathf.Min(area.x, area.y) / _followViewSize;
            _centre = _player != null ? (Vector2)_player.position : (min + max) * 0.5f;
        }
        else
        {
            // Full: thu cả đấu trường vừa khung (giữ đúng tỉ lệ, chừa viền tối hai bên).
            _scale = Mathf.Min(area.x / arena.x, area.y / arena.y);
            _centre = (min + max) * 0.5f;
        }
    }

    private Vector2 ToMap(Vector2 world)
    {
        return (world - _centre) * _scale;
    }

    private bool InsideView(Vector2 mapPos, float margin)
    {
        return Mathf.Abs(mapPos.x) <= _half.x + margin && Mathf.Abs(mapPos.y) <= _half.y + margin;
    }

    /// Ghim điểm ngoài khung vào mép khung, giữ nguyên hướng từ tâm.
    private Vector2 PinToEdge(Vector2 mapPos)
    {
        float hx = Mathf.Max(1f, _half.x - _edgePadding);
        float hy = Mathf.Max(1f, _half.y - _edgePadding);
        float k = Mathf.Max(Mathf.Abs(mapPos.x) / hx, Mathf.Abs(mapPos.y) / hy);
        return k > 1f ? mapPos / k : mapPos;
    }

    // ---------- Từng thành phần ----------

    private void UpdateMapImage(Vector2 min, Vector2 max)
    {
        if (_mapImage == null) return;
        _mapImage.sizeDelta = (max - min) * _scale;
        _mapImage.anchoredPosition = ToMap((min + max) * 0.5f);
    }

    private void FindPlayer()
    {
        if (_player != null) return;
        PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
        if (pm != null) _player = pm.transform;
    }

    private void UpdatePlayer()
    {
        if (_playerIcon == null) return;

        bool show = _player != null && _player.gameObject.activeInHierarchy;
        _playerIcon.enabled = show;
        if (!show) return;

        RectTransform rt = _playerIcon.rectTransform;
        rt.anchoredPosition = ToMap(_player.position);
        // Player nhìn theo transform.up, còn sprite mũi tên chỉ sang phải (+x) => cộng 90 độ.
        rt.localRotation = Quaternion.Euler(0f, 0f, _player.eulerAngles.z + 90f);
        rt.SetAsLastSibling(); // luôn nằm trên các chấm khác
    }

    private void UpdateViewFrame()
    {
        if (_viewFrame == null) return;

        if (_camera == null) _camera = Camera.main;
        bool show = _mode == Mode.Full && _camera != null && _camera.orthographic;
        _viewFrame.gameObject.SetActive(show);
        if (!show) return;

        float worldH = _camera.orthographicSize * 2f;
        float worldW = worldH * _camera.aspect;
        _viewFrame.anchoredPosition = ToMap(_camera.transform.position);
        _viewFrame.sizeDelta = new Vector2(worldW, worldH) * _scale;
    }

    private void UpdateEnemies()
    {
        List<EnemyWaveMember> enemies = EnemyWaveMember.Active;
        int used = 0;
        float blink = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6f));

        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyWaveMember e = enemies[i];
            if (e == null || !e.IsAlive) continue;

            bool boss = e.IsBoss;
            Vector2 pos = ToMap(e.transform.position);

            if (!InsideView(pos, 0f))
            {
                if (!boss) continue;      // quái thường ngoài tầm: không vẽ cho đỡ rối
                pos = PinToEdge(pos);     // boss ngoài tầm: ghim ở mép để chỉ hướng
            }

            Image icon = GetIcon(_enemyIcons, used++, "Enemy");
            Color c = boss ? _bossColor : _enemyColor;
            if (boss) c.a *= blink;
            icon.color = c;

            float s = boss ? _bossSize : _enemySize;
            icon.rectTransform.sizeDelta = new Vector2(s, s);
            icon.rectTransform.anchoredPosition = pos;
        }

        HideRest(_enemyIcons, used);
    }

    private void UpdateBarrels()
    {
        List<ExplosiveBarrel> barrels = ExplosiveBarrel.All;
        int used = 0;

        for (int i = 0; i < barrels.Count; i++)
        {
            ExplosiveBarrel b = barrels[i];
            if (b == null || b.IsExploded || !b.gameObject.activeInHierarchy) continue;

            Vector2 pos = ToMap(b.transform.position);
            if (!InsideView(pos, _barrelSize)) continue;

            Image icon = GetIcon(_barrelIcons, used++, "Barrel");
            icon.color = _barrelColor;
            icon.rectTransform.sizeDelta = new Vector2(_barrelSize, _barrelSize);
            icon.rectTransform.anchoredPosition = pos;
        }

        HideRest(_barrelIcons, used);
    }

    private void UpdateDrop()
    {
        if (!_airdropSearched)
        {
            _airdrop = FindFirstObjectByType<AirdropManager>();
            _airdropSearched = true;
        }

        Vector2 point = default;
        bool show = _airdrop != null && _airdrop.TryGetActiveDrop(out point);
        if (!show)
        {
            if (_dropIcon != null) _dropIcon.enabled = false;
            return;
        }

        if (_dropIcon == null) _dropIcon = CreateIcon("Airdrop");

        Vector2 pos = ToMap(point);
        if (!InsideView(pos, 0f)) pos = PinToEdge(pos);

        _dropIcon.enabled = true;
        float pulse = 1f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f);
        _dropIcon.color = _dropColor;
        _dropIcon.rectTransform.sizeDelta = Vector2.one * (_dropSize * pulse);
        _dropIcon.rectTransform.anchoredPosition = pos;
    }

    // ---------- Tiện ích ----------

    private void HandleToggle()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || _toggleKey == Key.None || !kb[_toggleKey].wasPressedThisFrame) return;

        _mode = _mode switch
        {
            Mode.Follow => Mode.Full,
            Mode.Full => Mode.Hidden,
            _ => Mode.Follow
        };
    }

    private static void GetBounds(out Vector2 min, out Vector2 max)
    {
        ArenaBounds arena = ArenaBounds.Instance;
        if (arena != null)
        {
            min = arena.Min;
            max = arena.Max;
        }
        else
        {
            // Giá trị mặc định của ArenaBounds.
            min = new Vector2(-10.8f, -16.2f);
            max = new Vector2(10.8f, 16.2f);
        }
    }

    private Image GetIcon(List<Image> list, int index, string label)
    {
        while (list.Count <= index) list.Add(CreateIcon(label));

        Image icon = list[index];
        icon.enabled = true;
        return icon;
    }

    private static void HideRest(List<Image> list, int used)
    {
        for (int i = used; i < list.Count; i++)
            list[i].enabled = false;
    }

    private Image CreateIcon(string label)
    {
        GameObject go = new GameObject(label, typeof(RectTransform), typeof(Image));
        go.layer = gameObject.layer;
        go.transform.SetParent(_iconLayer, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);

        Image img = go.GetComponent<Image>();
        img.sprite = WeaponVFX.DotSprite;
        img.raycastTarget = false;

        // Biểu tượng mới tạo luôn nằm dưới mũi tên người chơi.
        if (_playerIcon != null) _playerIcon.rectTransform.SetAsLastSibling();
        return img;
    }
}
