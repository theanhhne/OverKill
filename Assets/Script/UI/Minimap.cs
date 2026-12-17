using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// Minimap góc màn hình: nền là ảnh map chụp sẵn (menu OverKill > Bake Minimap),
/// bên trên vẽ các biểu tượng theo vị trí thật trong đấu trường:
///   người chơi (mũi tên theo hướng nhìn), quái (chấm đỏ), boss (chấm to nhấp nháy),
///   hàng thả dù (chấm vàng), thùng nổ (chấm cam) và khung vùng camera đang nhìn.
///
/// Dựng sẵn UI bằng menu  Tools/UI/Build Minimap  (tự tạo khung và nối mọi field).
/// Không cần cập nhật gì khi thêm loại quái mới: mọi EnemyWaveMember đều được vẽ.
public class Minimap : MonoBehaviour
{
    [Header("Tham chiếu UI (Build Minimap tự nối)")]
    [Tooltip("Vùng hiển thị map. Các biểu tượng được đặt theo kích thước vùng này.")]
    [SerializeField] private RectTransform _mapArea;
    [Tooltip("Lớp chứa biểu tượng (con của Map Area, phủ kín Map Area).")]
    [SerializeField] private RectTransform _iconLayer;
    [SerializeField] private Image _playerIcon;
    [Tooltip("Khung chữ nhật thể hiện vùng camera đang nhìn. Để trống nếu không cần.")]
    [SerializeField] private RectTransform _viewFrame;
    [SerializeField] private CanvasGroup _group;

    [Header("Màu và kích thước biểu tượng (pixel UI)")]
    [SerializeField] private Color _enemyColor = new Color(1f, 0.25f, 0.2f, 1f);
    [SerializeField] private float _enemySize = 9f;
    [SerializeField] private Color _bossColor = new Color(1f, 0.1f, 0.6f, 1f);
    [SerializeField] private float _bossSize = 18f;
    [SerializeField] private Color _dropColor = new Color(1f, 0.85f, 0.1f, 1f);
    [SerializeField] private float _dropSize = 14f;
    [SerializeField] private Color _barrelColor = new Color(1f, 0.55f, 0.15f, 0.9f);
    [SerializeField] private float _barrelSize = 7f;

    [Header("Điều khiển")]
    [Tooltip("Phím bật/tắt minimap.")]
    [SerializeField] private Key _toggleKey = Key.M;

    private readonly List<Image> _enemyIcons = new List<Image>();
    private readonly List<Image> _barrelIcons = new List<Image>();
    private Image _dropIcon;

    private Transform _player;
    private Camera _camera;
    private AirdropManager _airdrop;
    private bool _airdropSearched;
    private bool _visible = true;

    private void Awake()
    {
        if (_iconLayer == null) _iconLayer = _mapArea;
        if (_group == null) _group = GetComponent<CanvasGroup>();

        // Mũi tên người chơi: dùng sprite có sẵn của hệ airdrop nếu prefab chưa gán sprite.
        if (_playerIcon != null && _playerIcon.sprite == null)
            _playerIcon.sprite = AirdropSprites.Arrow;
    }

    private void LateUpdate()
    {
        HandleToggle();

        if (_group != null)
            _group.alpha = (_visible && !GameManager.IsGameOver) ? 1f : 0f;

        if (!_visible || _mapArea == null || _iconLayer == null) return;

        GetBounds(out Vector2 min, out Vector2 max);

        UpdatePlayer(min, max);
        UpdateViewFrame(min, max);
        UpdateEnemies(min, max);
        UpdateBarrels(min, max);
        UpdateDrop(min, max);
    }

    // ---------- Từng loại biểu tượng ----------

    private void UpdatePlayer(Vector2 min, Vector2 max)
    {
        if (_playerIcon == null) return;

        if (_player == null)
        {
            PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
            if (pm != null) _player = pm.transform;
        }

        bool show = _player != null && _player.gameObject.activeInHierarchy;
        _playerIcon.enabled = show;
        if (!show) return;

        RectTransform rt = _playerIcon.rectTransform;
        rt.anchoredPosition = WorldToMap(_player.position, min, max);
        // Player nhìn theo transform.up, còn sprite mũi tên chỉ sang phải (+x) => cộng 90 độ.
        rt.localRotation = Quaternion.Euler(0f, 0f, _player.eulerAngles.z + 90f);
        rt.SetAsLastSibling(); // luôn nằm trên các chấm quái
    }

    private void UpdateViewFrame(Vector2 min, Vector2 max)
    {
        if (_viewFrame == null) return;
        if (_camera == null) _camera = Camera.main;
        if (_camera == null || !_camera.orthographic)
        {
            _viewFrame.gameObject.SetActive(false);
            return;
        }

        _viewFrame.gameObject.SetActive(true);

        float worldH = _camera.orthographicSize * 2f;
        float worldW = worldH * _camera.aspect;
        Vector2 mapSize = _iconLayer.rect.size;
        Vector2 arena = max - min;

        _viewFrame.anchoredPosition = WorldToMap(_camera.transform.position, min, max);
        _viewFrame.sizeDelta = new Vector2(worldW / arena.x * mapSize.x, worldH / arena.y * mapSize.y);
    }

    private void UpdateEnemies(Vector2 min, Vector2 max)
    {
        List<EnemyWaveMember> enemies = EnemyWaveMember.Active;
        int used = 0;
        float blink = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6f));

        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyWaveMember e = enemies[i];
            if (e == null || !e.IsAlive) continue;

            Image icon = GetIcon(_enemyIcons, used++, "Enemy");
            bool boss = e.IsBoss;
            Color c = boss ? _bossColor : _enemyColor;
            if (boss) c.a *= blink;
            icon.color = c;

            float s = boss ? _bossSize : _enemySize;
            RectTransform rt = icon.rectTransform;
            rt.sizeDelta = new Vector2(s, s);
            rt.anchoredPosition = WorldToMap(e.transform.position, min, max);
        }

        HideRest(_enemyIcons, used);
    }

    private void UpdateBarrels(Vector2 min, Vector2 max)
    {
        List<ExplosiveBarrel> barrels = ExplosiveBarrel.All;
        int used = 0;

        for (int i = 0; i < barrels.Count; i++)
        {
            ExplosiveBarrel b = barrels[i];
            if (b == null || b.IsExploded || !b.gameObject.activeInHierarchy) continue;

            Image icon = GetIcon(_barrelIcons, used++, "Barrel");
            icon.color = _barrelColor;
            icon.rectTransform.sizeDelta = new Vector2(_barrelSize, _barrelSize);
            icon.rectTransform.anchoredPosition = WorldToMap(b.transform.position, min, max);
        }

        HideRest(_barrelIcons, used);
    }

    private void UpdateDrop(Vector2 min, Vector2 max)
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

        _dropIcon.enabled = true;
        float pulse = 1f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f);
        _dropIcon.color = _dropColor;
        _dropIcon.rectTransform.sizeDelta = Vector2.one * (_dropSize * pulse);
        _dropIcon.rectTransform.anchoredPosition = WorldToMap(point, min, max);
    }

    // ---------- Tiện ích ----------

    private void HandleToggle()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && _toggleKey != Key.None && kb[_toggleKey].wasPressedThisFrame)
            _visible = !_visible;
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

    /// Đổi toạ độ world sang toạ độ trong lớp biểu tượng (gốc ở giữa map).
    private Vector2 WorldToMap(Vector3 world, Vector2 min, Vector2 max)
    {
        Vector2 size = max - min;
        float nx = Mathf.Clamp01((world.x - min.x) / size.x);
        float ny = Mathf.Clamp01((world.y - min.y) / size.y);

        Rect r = _iconLayer.rect;
        return new Vector2(r.xMin + nx * r.width, r.yMin + ny * r.height);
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
