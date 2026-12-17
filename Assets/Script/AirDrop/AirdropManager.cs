using System.Collections;
using System.Collections.Generic;
using FMODUnity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Tiếp tế đường không.
///  1. Hiện điểm đến (vòng đỏ cam) trên mặt đất.
///  2. Máy bay bay ngang qua điểm đó và thả hộp tiếp tế có dù.
///  3. Hộp chạm đất -> hiện thông báo "SUPPLY DROP LANDED!" kèm tên súng.
///  4. Hộp vỡ ra, để lại 1 khẩu súng (prefab "Weapon_* Collectable") cho người chơi nhặt.
/// Khi điểm đến nằm ngoài màn hình sẽ có mũi tên ở mép màn hình chỉ hướng tới đó.
///
/// Hình máy bay / hộp / dù / mũi tên được vẽ bằng code (pixel art), không cần thêm sprite.
/// Cách dùng: menu  OverKill > Setup Airdrop  (tự tạo object + gán sẵn 7 prefab súng).
[DisallowMultipleComponent]
public class AirdropManager : MonoBehaviour
{
    private enum IndicatorState { None, Inbound, WaitingPickup }

    [Header("Súng trong hộp (prefab 'Weapon_* Collectable')")]
    [SerializeField] private List<GameObject> _weaponPrefabs = new List<GameObject>();
    [Tooltip("Trọng số cùng thứ tự với danh sách prefab. Càng nhỏ càng hiếm. Thiếu thì tính là 1")]
    [SerializeField] private List<float> _weights = new List<float>();
    [Tooltip("Súng không ai nhặt sẽ biến mất sau N giây (nhấp nháy 5 giây cuối). 0 = không biến mất")]
    [SerializeField] private float _weaponLifetime = 45f;

    [Header("Nhịp thả")]
    [Tooltip("Chờ bao lâu sau khi vào game mới thả lần đầu (cho tutorial xong)")]
    [SerializeField] private float _firstDelay = 30f;
    [Tooltip("Khoảng nghỉ giữa 2 lần thả, tính từ lúc hộp chạm đất và súng hiện ra")]
    [SerializeField] private float _minInterval = 40f;
    [SerializeField] private float _maxInterval = 60f;

    [Header("Chọn điểm đến")]
    [SerializeField] private float _minDistanceFromPlayer = 5f;
    [SerializeField] private float _maxDistanceFromPlayer = 11f;
    [Tooltip("Cách mép arena tối thiểu bấy nhiêu unit")]
    [SerializeField] private float _arenaMargin = 2f;
    [Tooltip("Bán kính trống cần có (không dính tường/bụi) quanh điểm đến")]
    [SerializeField] private float _clearRadius = 0.8f;

    [Header("Máy bay")]
    [SerializeField] private float _planeSpeed = 13f;
    [SerializeField] private float _planeScale = 1f;
    [Tooltip("Máy bay 'bay cao' bao nhiêu unit so với bóng của nó trên mặt đất")]
    [SerializeField] private float _planeAltitude = 4f;
    [Tooltip("Máy bay bắt đầu / kết thúc cách mép màn hình thêm bấy nhiêu unit")]
    [SerializeField] private float _flightMargin = 6f;
    [SerializeField] private Color _planeTint = Color.white;

    [Header("Hộp tiếp tế")]
    [SerializeField] private float _fallDuration = 2.4f;
    [SerializeField] private float _crateScale = 1f;
    [SerializeField] private float _swayAmount = 0.35f;
    [Tooltip("Hộp nằm im bao lâu (rung nhẹ) trước khi vỡ ra")]
    [SerializeField] private float _openDelay = 0.8f;

    [Header("Điểm đến + mũi tên")]
    [SerializeField] private Color _markerColor = new Color(1f, 0.65f, 0.1f, 1f);
    [SerializeField] private float _markerRadius = 1.1f;
    [Tooltip("Mũi tên chỉ hướng còn hiện bao lâu sau khi súng xuất hiện (giây)")]
    [SerializeField] private float _indicatorAfterLanding = 25f;
    [Tooltip("Mũi tên cách mép màn hình bao nhiêu pixel")]
    [SerializeField] private float _arrowEdgeMargin = 90f;

    [Header("Thông báo")]
    [Tooltip("Kéo 'PressStart2P-Regular SDF' vào để cùng font với game. Trống = font mặc định của TMP")]
    [SerializeField] private TMP_FontAsset _font;
    [SerializeField] private float _bannerHold = 2.6f;
    [Tooltip("Hiện thêm thông báo khi máy bay xuất hiện")]
    [SerializeField] private bool _announceIncoming = false;
    [SerializeField] private string _incomingTitle = "AIRDROP INCOMING!";
    [SerializeField] private string _incomingSubtitle = "Get to the marker";
    [SerializeField] private string _landedTitle = "SUPPLY DROP LANDED!";

    [Header("Sorting layer")]
    [Tooltip("Bóng + điểm đến (nằm dưới người chơi)")]
    [SerializeField] private string _groundSortingLayer = "Collectable";
    [Tooltip("Máy bay + hộp đang rơi (nằm trên mọi thứ)")]
    [SerializeField] private string _airSortingLayer = "Enemy";

    [Header("FMOD SFX (để trống = không phát)")]
    [SerializeField] private EventReference _planeEvent;   // event:/SFX/AirdropPlane (máy bay bay ngang)
    [SerializeField] private EventReference _landEvent;    // event:/SFX/AirdropLand  (hộp chạm đất)
    [SerializeField] private EventReference _noticeEvent;  // event:/SFX/AirdropNotice (ting thông báo)

    // ---- runtime ----
    private Transform _player;
    private Transform _markerRoot;

    private Canvas _canvas;
    private RectTransform _bannerRt;
    private CanvasGroup _bannerGroup;
    private TMP_Text _titleText;
    private TMP_Text _subText;
    private Image _accentImage;
    private RectTransform _arrowRt;
    private Image _arrowImage;
    private Coroutine _bannerCo;

    private IndicatorState _indicator = IndicatorState.None;
    private Vector2 _indicatorTarget;
    private float _indicatorHideAt;
    private GameObject _trackedWeapon;

    /// Cho Minimap: vị trí hàng thả dù đang chờ người chơi (máy bay đang tới điểm thả,
    /// hoặc súng đã rơi xuống mà chưa ai nhặt). false nếu không có đợt thả nào.
    public bool TryGetActiveDrop(out Vector2 point)
    {
        if (_trackedWeapon != null)
        {
            point = _trackedWeapon.transform.position;
            return true;
        }

        point = _indicatorTarget;
        return _indicator == IndicatorState.Inbound;
    }

    // ------------------------------------------------------------------ lifecycle

    private void Awake()
    {
        BuildUI();
    }

    private void Start()
    {
        StartCoroutine(MainLoop());
    }

    private void Update()
    {
        if (_markerRoot != null)
        {
            float pulse = 1f + 0.08f * Mathf.Sin(Time.time * 6f);
            _markerRoot.localScale = Vector3.one * pulse;
            _markerRoot.rotation = Quaternion.Euler(0f, 0f, Time.time * 45f);
        }

        UpdateIndicator();
    }

    // ------------------------------------------------------------------ main flow

    private IEnumerator MainLoop()
    {
        yield return new WaitForSeconds(_firstDelay);

        while (!GameManager.IsGameOver)
        {
            GameObject prefab = PickWeaponPrefab();
            Vector2 target;

            if (prefab != null && TryPickTarget(out target))
            {
                yield return StartCoroutine(RunAirdrop(target, prefab));
                yield return new WaitForSeconds(Random.Range(_minInterval, Mathf.Max(_minInterval, _maxInterval)));
            }
            else
            {
                // Chưa chọn được chỗ (chưa có player / toàn tường) -> thử lại sớm
                yield return new WaitForSeconds(5f);
            }
        }
    }

    private IEnumerator RunAirdrop(Vector2 target, GameObject weaponPrefab)
    {
        WeaponData weapon = null;
        WeaponCollectableBehaviour wcb = weaponPrefab.GetComponent<WeaponCollectableBehaviour>();
        if (wcb != null) weapon = wcb.Weapon;

        // 1) Điểm đến
        BuildMarker(target);
        _indicatorTarget = target;
        _indicator = IndicatorState.Inbound;

        if (_announceIncoming) ShowBanner(_incomingTitle, _incomingSubtitle, _markerColor);
        Play(_planeEvent, target);

        // 2) Máy bay bay ngang qua điểm đến theo hướng ngẫu nhiên
        Vector2 dir = Random.insideUnitCircle;
        if (dir.sqrMagnitude < 0.01f) dir = Vector2.right;
        dir.Normalize();

        float half = CameraHalfDiagonal() + _flightMargin;
        Vector2 start = target - dir * half;
        Vector2 end = target + dir * half;
        float duration = Mathf.Max(0.5f, 2f * half / Mathf.Max(1f, _planeSpeed));
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

        SpriteRenderer plane = MakeSprite("AirdropPlane", null, AirdropSprites.Plane, _airSortingLayer, 60, _planeTint);
        plane.transform.rotation = Quaternion.Euler(0f, 0f, angle);
        plane.transform.localScale = Vector3.one * _planeScale;

        SpriteRenderer planeShadow = MakeSprite("AirdropPlaneShadow", null, AirdropSprites.Plane, _groundSortingLayer, 1,
            new Color(0f, 0f, 0f, 0.3f));
        planeShadow.transform.rotation = Quaternion.Euler(0f, 0f, angle);
        planeShadow.transform.localScale = Vector3.one * (_planeScale * 0.85f);

        Coroutine crate = null;
        float t = 0f;

        while (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.deltaTime / duration);
            Vector2 linePos = Vector2.Lerp(start, end, t);

            plane.transform.position = linePos + Vector2.up * _planeAltitude;
            planeShadow.transform.position = linePos;

            // Bay qua điểm đến -> thả hộp
            if (crate == null && t >= 0.5f)
                crate = StartCoroutine(CrateRoutine(target, weaponPrefab, weapon));

            yield return null;
        }

        Destroy(plane.gameObject);
        Destroy(planeShadow.gameObject);

        if (crate != null) yield return crate;
    }

    private IEnumerator CrateRoutine(Vector2 target, GameObject weaponPrefab, WeaponData weapon)
    {
        Color weaponColor = weapon != null ? weapon.color : Color.white;
        string weaponName = weapon != null ? weapon.displayName.ToUpperInvariant() : "WEAPON";

        SpriteRenderer shadow = MakeSprite("AirdropCrateShadow", null, WeaponVFX.DotSprite, _groundSortingLayer, 2,
            new Color(0f, 0f, 0f, 0.15f));
        shadow.transform.position = target;

        SpriteRenderer crate = MakeSprite("AirdropCrate", null, AirdropSprites.Crate, _airSortingLayer, 40, Color.white);
        SpriteRenderer chute = MakeSprite("AirdropChute", crate.transform, AirdropSprites.Parachute, _airSortingLayer, 41, Color.white);
        chute.transform.localPosition = new Vector3(0f, 0.55f, 0f);
        Transform ct = crate.transform;

        // 3) Rơi: hộp từ độ cao _planeAltitude xuống đất, chậm dần nhờ dù
        float fall = Mathf.Max(0.3f, _fallDuration);
        float elapsed = 0f;
        while (elapsed < fall)
        {
            elapsed += Time.deltaTime;
            float k = Mathf.Clamp01(elapsed / fall);
            float eased = 1f - (1f - k) * (1f - k);
            float altitude = Mathf.Lerp(_planeAltitude, 0f, eased);
            float sway = Mathf.Sin(elapsed * 3f) * _swayAmount * (1f - k);

            ct.position = new Vector3(target.x + sway, target.y + altitude, 0f);
            ct.rotation = Quaternion.Euler(0f, 0f, -sway * 12f);
            ct.localScale = Vector3.one * (_crateScale * Mathf.Lerp(1.35f, 1f, eased));

            shadow.transform.localScale = new Vector3(1.1f, 0.7f, 1f) * (_crateScale * Mathf.Lerp(0.5f, 1f, eased));
            shadow.color = new Color(0f, 0f, 0f, Mathf.Lerp(0.15f, 0.4f, eased));
            yield return null;
        }

        // Chạm đất
        ct.position = new Vector3(target.x, target.y, 0f);
        ct.rotation = Quaternion.identity;
        chute.transform.SetParent(null, true);
        StartCoroutine(CollapseChute(chute));

        WeaponVFX.Ring(target, new Color(1f, 0.85f, 0.5f, 0.6f), 1.4f, 0.4f);
        WeaponVFX.Burst(target, new Color(0.82f, 0.7f, 0.5f, 0.9f), 12, 3.5f, 0.5f, 0.14f);
        WeaponVFX.Shake(0.15f, 0.12f);
        Play(_landEvent, target);

        // Nảy bẹp một chút
        float squash = 0.14f;
        for (float s = 0f; s < squash; s += Time.deltaTime)
        {
            float k = s / squash;
            ct.localScale = new Vector3(Mathf.Lerp(1.25f, 1f, k), Mathf.Lerp(0.8f, 1f, k), 1f) * _crateScale;
            yield return null;
        }
        ct.localScale = Vector3.one * _crateScale;

        // 4) Thông báo
        if (!GameManager.IsGameOver)
        {
            ShowBanner(_landedTitle, weaponName, weaponColor);
            Play(_noticeEvent, target);
        }

        // Hộp rung nhẹ rồi vỡ
        for (float w = 0f; w < _openDelay; w += Time.deltaTime)
        {
            ct.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(w * 40f) * 3f * (w / Mathf.Max(0.01f, _openDelay)));
            yield return null;
        }

        WeaponVFX.Burst(target, new Color(0.65f, 0.43f, 0.2f), 10, 4.5f, 0.6f, 0.16f);
        WeaponVFX.Burst(target, new Color(0.36f, 0.22f, 0.1f), 6, 3f, 0.6f, 0.12f);
        WeaponVFX.Ring(target, new Color(weaponColor.r, weaponColor.g, weaponColor.b, 0.7f), 1.2f, 0.4f);

        Destroy(crate.gameObject);
        Destroy(shadow.gameObject);
        DestroyMarker();

        // Súng hiện ra tại chỗ hộp
        Vector2 weaponPos = target;
        SpawnPointResolver.TryResolve(target, _clearRadius, 0.4f, 2.5f, out weaponPos);
        GameObject weaponGo = Instantiate(weaponPrefab, new Vector3(weaponPos.x, weaponPos.y, 0f), Quaternion.identity);
        _trackedWeapon = weaponGo;
        TutorialManager.Instance?.NotifyAirdropLanded();
        _indicator = IndicatorState.WaitingPickup;
        _indicatorHideAt = Time.time + _indicatorAfterLanding;
        StartCoroutine(WeaponLifetime(weaponGo));
    }

    private IEnumerator CollapseChute(SpriteRenderer chute)
    {
        if (chute == null) yield break;

        Transform ct = chute.transform;
        Vector3 startPos = ct.position;
        Vector3 drift = new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(-0.2f, 0.2f), 0f);
        float duration = 0.45f;

        for (float e = 0f; e < duration; e += Time.deltaTime)
        {
            if (chute == null) yield break;
            float k = e / duration;
            ct.position = startPos + drift * k;
            ct.localScale = new Vector3(Mathf.Lerp(1f, 1.3f, k), Mathf.Lerp(1f, 0.15f, k), 1f);
            chute.color = new Color(1f, 1f, 1f, 1f - k);
            yield return null;
        }

        if (chute != null) Destroy(chute.gameObject);
    }

    private IEnumerator WeaponLifetime(GameObject weaponGo)
    {
        if (_weaponLifetime <= 0f) yield break;

        float t = 0f;
        SpriteRenderer[] renderers = null;

        while (weaponGo != null && t < _weaponLifetime)
        {
            t += Time.deltaTime;

            if (_weaponLifetime - t < 5f)
            {
                if (renderers == null) renderers = weaponGo.GetComponentsInChildren<SpriteRenderer>();
                bool visible = ((int)(t * 8f)) % 2 == 0;
                for (int i = 0; i < renderers.Length; i++)
                    if (renderers[i] != null) renderers[i].enabled = visible;
            }

            yield return null;
        }

        if (weaponGo != null)
        {
            WeaponVFX.Burst(weaponGo.transform.position, new Color(0.7f, 0.7f, 0.7f), 6, 2f, 0.3f, 0.1f);
            Destroy(weaponGo);
        }
    }

    // ------------------------------------------------------------------ chọn điểm / súng

    private bool TryPickTarget(out Vector2 target)
    {
        target = Vector2.zero;

        Transform player = FindPlayer();
        if (player == null) return false;

        for (int i = 0; i < 30; i++)
        {
            Vector2 d = Random.insideUnitCircle;
            if (d.sqrMagnitude < 0.01f) continue;
            d.Normalize();

            float dist = Random.Range(_minDistanceFromPlayer, Mathf.Max(_minDistanceFromPlayer, _maxDistanceFromPlayer));
            Vector2 pos = (Vector2)player.position + d * dist;

            if (ArenaBounds.Instance != null)
            {
                Vector2 min = ArenaBounds.Instance.Min + Vector2.one * _arenaMargin;
                Vector2 max = ArenaBounds.Instance.Max - Vector2.one * _arenaMargin;
                pos.x = Mathf.Clamp(pos.x, min.x, max.x);
                pos.y = Mathf.Clamp(pos.y, min.y, max.y);
            }

            // Bị ép sát người chơi quá thì bỏ
            if (Vector2.Distance(pos, player.position) < _minDistanceFromPlayer * 0.6f) continue;

            if (SpawnPointResolver.IsBlocked(pos, _clearRadius)) continue;

            target = pos;
            return true;
        }

        return false;
    }

    private GameObject PickWeaponPrefab()
    {
        float total = 0f;
        for (int i = 0; i < _weaponPrefabs.Count; i++)
            if (_weaponPrefabs[i] != null) total += GetWeight(i);

        if (total <= 0f) return null;

        float roll = Random.Range(0f, total);
        GameObject last = null;

        for (int i = 0; i < _weaponPrefabs.Count; i++)
        {
            if (_weaponPrefabs[i] == null) continue;
            last = _weaponPrefabs[i];

            float w = GetWeight(i);
            if (roll < w) return last;
            roll -= w;
        }

        return last;
    }

    private float GetWeight(int index)
    {
        if (_weights != null && index < _weights.Count) return Mathf.Max(0f, _weights[index]);
        return 1f;
    }

    private Transform FindPlayer()
    {
        if (_player == null)
        {
            GameObject go = GameObject.FindGameObjectWithTag("Player");
            if (go != null) _player = go.transform;
        }
        return _player;
    }

    private static float CameraHalfDiagonal()
    {
        Camera cam = Camera.main;
        if (cam == null || !cam.orthographic) return 8f;

        float h = cam.orthographicSize;
        float w = h * cam.aspect;
        return Mathf.Sqrt(w * w + h * h);
    }

    // ------------------------------------------------------------------ điểm đến (marker)

    private void BuildMarker(Vector2 pos)
    {
        DestroyMarker();

        GameObject root = new GameObject("AirdropMarker");
        root.transform.position = pos;
        _markerRoot = root.transform;

        Color c = _markerColor;
        Color faint = new Color(c.r, c.g, c.b, 0.14f);

        SpriteRenderer disc = MakeSprite("Disc", _markerRoot, WeaponVFX.DotSprite, _groundSortingLayer, 2, faint);
        disc.transform.localScale = Vector3.one * (_markerRadius * 2f);

        SpriteRenderer ring = MakeSprite("Ring", _markerRoot, WeaponVFX.RingSprite, _groundSortingLayer, 3, new Color(c.r, c.g, c.b, 0.95f));
        ring.transform.localScale = Vector3.one * (_markerRadius * 2f);

        SpriteRenderer dot = MakeSprite("Dot", _markerRoot, WeaponVFX.DotSprite, _groundSortingLayer, 4, c);
        dot.transform.localScale = Vector3.one * 0.25f;

        // 4 vạch ngắm ở 4 hướng
        for (int i = 0; i < 4; i++)
        {
            float a = i * 90f;
            SpriteRenderer tick = MakeSprite("Tick" + i, _markerRoot, AirdropSprites.Pixel, _groundSortingLayer, 4, c);
            tick.transform.localRotation = Quaternion.Euler(0f, 0f, a);
            tick.transform.localPosition = Quaternion.Euler(0f, 0f, a) * new Vector3(_markerRadius * 0.95f, 0f, 0f);
            tick.transform.localScale = new Vector3(0.4f, 0.09f, 1f);
        }
    }

    private void DestroyMarker()
    {
        if (_markerRoot != null) Destroy(_markerRoot.gameObject);
        _markerRoot = null;
    }

    // ------------------------------------------------------------------ mũi tên chỉ hướng

    private void UpdateIndicator()
    {
        if (_arrowRt == null) return;

        if (GameManager.IsGameOver || _indicator == IndicatorState.None)
        {
            SetArrow(false);
            return;
        }

        if (_indicator == IndicatorState.WaitingPickup && (_trackedWeapon == null || Time.time > _indicatorHideAt))
        {
            _indicator = IndicatorState.None;
            SetArrow(false);
            return;
        }

        Camera cam = Camera.main;
        if (cam == null)
        {
            SetArrow(false);
            return;
        }

        Vector3 sp = cam.WorldToScreenPoint(new Vector3(_indicatorTarget.x, _indicatorTarget.y, 0f));
        float m = _arrowEdgeMargin;
        bool onScreen = sp.z > 0f && sp.x > m && sp.x < Screen.width - m && sp.y > m && sp.y < Screen.height - m;

        if (onScreen)
        {
            SetArrow(false);
            return;
        }

        Vector2 center = new Vector2(Screen.width, Screen.height) * 0.5f;
        Vector2 d = new Vector2(sp.x, sp.y) - center;
        if (sp.z < 0f) d = -d;
        if (d.sqrMagnitude < 0.01f) d = Vector2.up;

        float sx = (center.x - m) / Mathf.Max(0.01f, Mathf.Abs(d.x));
        float sy = (center.y - m) / Mathf.Max(0.01f, Mathf.Abs(d.y));
        Vector2 pos = center + d * Mathf.Min(sx, sy);

        Rect safe = Screen.safeArea;
        pos.x = Mathf.Clamp(pos.x, safe.xMin + m, safe.xMax - m);
        pos.y = Mathf.Clamp(pos.y, safe.yMin + m, safe.yMax - m);

        _arrowRt.anchoredPosition = pos / Mathf.Max(0.01f, _canvas.scaleFactor);
        _arrowRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);

        float pulse = 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 8f);
        _arrowRt.localScale = Vector3.one * pulse;

        SetArrow(true);
    }

    private void SetArrow(bool visible)
    {
        if (_arrowRt != null && _arrowRt.gameObject.activeSelf != visible)
            _arrowRt.gameObject.SetActive(visible);
    }

    // ------------------------------------------------------------------ thông báo

    private void BuildUI()
    {
        GameObject canvasGo = new GameObject("AirdropCanvas");
        canvasGo.transform.SetParent(transform, false);

        _canvas = canvasGo.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 90;

        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // Banner thông báo (trượt từ trên xuống)
        GameObject banner = new GameObject("Banner", typeof(RectTransform));
        _bannerRt = banner.GetComponent<RectTransform>();
        _bannerRt.SetParent(canvasGo.transform, false);
        _bannerRt.anchorMin = new Vector2(0.5f, 1f);
        _bannerRt.anchorMax = new Vector2(0.5f, 1f);
        _bannerRt.pivot = new Vector2(0.5f, 1f);
        _bannerRt.sizeDelta = new Vector2(860f, 180f);

        Image bg = banner.AddComponent<Image>();
        bg.color = new Color(0.07f, 0.05f, 0.04f, 0.88f);
        bg.raycastTarget = false;

        _bannerGroup = banner.AddComponent<CanvasGroup>();
        _bannerGroup.alpha = 0f;
        _bannerGroup.blocksRaycasts = false;
        _bannerGroup.interactable = false;

        GameObject accent = new GameObject("Accent", typeof(RectTransform));
        RectTransform accentRt = accent.GetComponent<RectTransform>();
        accentRt.SetParent(_bannerRt, false);
        accentRt.anchorMin = new Vector2(0f, 0f);
        accentRt.anchorMax = new Vector2(1f, 0f);
        accentRt.pivot = new Vector2(0.5f, 0f);
        accentRt.sizeDelta = new Vector2(0f, 8f);
        _accentImage = accent.AddComponent<Image>();
        _accentImage.raycastTarget = false;

        _titleText = MakeText("Title", _bannerRt, new Vector2(0f, 0.5f), new Vector2(1f, 1f), 46f);
        _subText = MakeText("Subtitle", _bannerRt, new Vector2(0f, 0f), new Vector2(1f, 0.5f), 36f);

        banner.SetActive(false);

        // Mũi tên chỉ hướng
        GameObject arrow = new GameObject("Arrow", typeof(RectTransform));
        _arrowRt = arrow.GetComponent<RectTransform>();
        _arrowRt.SetParent(canvasGo.transform, false);
        _arrowRt.anchorMin = Vector2.zero;
        _arrowRt.anchorMax = Vector2.zero;
        _arrowRt.pivot = new Vector2(0.5f, 0.5f);
        _arrowRt.sizeDelta = new Vector2(72f, 72f);

        _arrowImage = arrow.AddComponent<Image>();
        _arrowImage.sprite = AirdropSprites.Arrow;
        _arrowImage.color = _markerColor;
        _arrowImage.raycastTarget = false;

        arrow.SetActive(false);
    }

    private TMP_Text MakeText(string name, RectTransform parent, Vector2 anchorMin, Vector2 anchorMax, float maxSize)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = new Vector2(24f, 8f);
        rt.offsetMax = new Vector2(-24f, -8f);

        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
        if (_font != null) text.font = _font;
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = 18f;
        text.fontSizeMax = maxSize;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private void ShowBanner(string title, string subtitle, Color accent)
    {
        if (_bannerRt == null || GameManager.IsGameOver) return;

        if (_bannerCo != null) StopCoroutine(_bannerCo);
        _bannerCo = StartCoroutine(BannerRoutine(title, subtitle, accent));
    }

    // Dùng unscaledDeltaTime để thông báo vẫn mượt khi game đang hit-stop
    private IEnumerator BannerRoutine(string title, string subtitle, Color accent)
    {
        _titleText.text = title;
        _subText.text = subtitle;
        _subText.color = accent;
        _accentImage.color = accent;
        _bannerRt.gameObject.SetActive(true);

        Rect safe = Screen.safeArea;
        float inset = (Screen.height - safe.yMax) / Mathf.Max(0.01f, _canvas.scaleFactor);
        float shownY = -(inset + 40f);
        float hiddenY = _bannerRt.sizeDelta.y + 40f;
        const float slide = 0.3f;

        for (float e = 0f; e < slide; e += Time.unscaledDeltaTime)
        {
            float k = e / slide;
            float eased = 1f - Mathf.Pow(1f - k, 3f);
            _bannerRt.anchoredPosition = new Vector2(0f, Mathf.Lerp(hiddenY, shownY, eased));
            _bannerGroup.alpha = eased;
            yield return null;
        }

        _bannerRt.anchoredPosition = new Vector2(0f, shownY);
        _bannerGroup.alpha = 1f;

        for (float e = 0f; e < _bannerHold; e += Time.unscaledDeltaTime)
            yield return null;

        for (float e = 0f; e < slide; e += Time.unscaledDeltaTime)
        {
            float k = e / slide;
            _bannerRt.anchoredPosition = new Vector2(0f, Mathf.Lerp(shownY, hiddenY, k * k));
            _bannerGroup.alpha = 1f - k;
            yield return null;
        }

        _bannerGroup.alpha = 0f;
        _bannerRt.gameObject.SetActive(false);
        _bannerCo = null;
    }

    // ------------------------------------------------------------------ tiện ích

    private static SpriteRenderer MakeSprite(string name, Transform parent, Sprite sprite, string sortingLayer, int order, Color color)
    {
        GameObject go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerName = sortingLayer;
        sr.sortingOrder = order;
        sr.color = color;
        return sr;
    }

    private static void Play(EventReference reference, Vector2 position)
    {
        if (reference.IsNull) return;
        RuntimeManager.PlayOneShot(reference, new Vector3(position.x, position.y, 0f));
    }
}

/// Sprite pixel art vẽ bằng code cho hệ tiếp tế (máy bay, hộp, dù, mũi tên).
internal static class AirdropSprites
{
    private static Sprite _plane, _crate, _chute, _arrow, _pixel;

    public static Sprite Plane { get { if (_plane == null) _plane = MakePlane(); return _plane; } }
    public static Sprite Crate { get { if (_crate == null) _crate = MakeCrate(); return _crate; } }
    public static Sprite Parachute { get { if (_chute == null) _chute = MakeParachute(); return _chute; } }
    public static Sprite Arrow { get { if (_arrow == null) _arrow = MakeArrow(); return _arrow; } }
    public static Sprite Pixel { get { if (_pixel == null) _pixel = MakePixel(); return _pixel; } }

    private static Color32 C(int r, int g, int b) { return new Color32((byte)r, (byte)g, (byte)b, 255); }

    // Máy bay nhìn từ trên xuống, mũi hướng +X
    private static Sprite MakePlane()
    {
        const int w = 46, h = 38;
        Color32[] px = new Color32[w * h];

        for (int y = 0; y < h; y++)
        {
            float dy = Mathf.Abs(y - 18.5f);
            for (int x = 0; x < w; x++)
            {
                bool fuselage = x >= 4 && x <= 41 && dy <= 2.6f && (x <= 36 || dy <= (42f - x) * 0.45f);
                bool wing = dy <= 16f && x >= 21f - 0.75f * dy && x <= 30f - 0.75f * dy;
                bool tail = dy <= 7f && x >= 6f - 0.5f * dy && x <= 11f - 0.5f * dy;
                bool cockpit = x >= 31 && x <= 35 && dy <= 1.4f;
                bool engine = wing && x >= 18 && x <= 20 && dy >= 6f && dy <= 8f;

                if (cockpit) px[y * w + x] = C(70, 150, 230);
                else if (engine) px[y * w + x] = C(255, 150, 40);
                else if (fuselage) px[y * w + x] = C(200, 205, 210);
                else if (wing) px[y * w + x] = C(155, 162, 170);
                else if (tail) px[y * w + x] = C(205, 70, 55);
            }
        }

        return Build(px, w, h, 14f, new Vector2(0.5f, 0.5f), C(38, 40, 52), true);
    }

    // Hộp gỗ 16x16 (+ viền)
    private static Sprite MakeCrate()
    {
        const int w = 20, h = 20;
        Color32[] px = new Color32[w * h];

        for (int y = 2; y <= 17; y++)
        {
            for (int x = 2; x <= 17; x++)
            {
                bool border = x == 2 || x == 17 || y == 2 || y == 17;
                bool diagonal = x == y || x + y == 19;

                if (border) px[y * w + x] = C(115, 72, 31);
                else if (diagonal) px[y * w + x] = C(140, 92, 40);
                else px[y * w + x] = (y % 4 < 2) ? C(172, 120, 60) : C(160, 108, 52);
            }
        }

        return Build(px, w, h, 16f, new Vector2(0.5f, 0.5f), C(50, 30, 12), true);
    }

    // Dù: chóp đỏ trắng + 2 dây gặp nhau ở đáy (pivot = đáy giữa, gắn lên đỉnh hộp)
    private static Sprite MakeParachute()
    {
        const int w = 31, h = 36;
        Color32[] px = new Color32[w * h];

        const float cx = 15f, cy = 22f, r = 13f;
        for (int y = 22; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float dx = x - cx, dyy = y - cy;
                if (dx * dx + dyy * dyy > r * r) continue;
                px[y * w + x] = ((x / 5) % 2 == 0) ? C(214, 52, 52) : C(240, 240, 240);
            }
        }

        DrawLine(px, w, 2, 22, 15, 1, C(225, 225, 225));
        DrawLine(px, w, 28, 22, 15, 1, C(225, 225, 225));

        return Build(px, w, h, 16f, new Vector2(0.5f, 0f), default(Color32), false);
    }

    // Mũi tên tam giác chỉ +X (tô màu bằng Image.color)
    private static Sprite MakeArrow()
    {
        const int w = 32, h = 32;
        Color32[] px = new Color32[w * h];

        Vector2 a = new Vector2(4f, 4f), b = new Vector2(4f, 28f), c = new Vector2(28f, 16f);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (InTriangle(new Vector2(x + 0.5f, y + 0.5f), a, b, c))
                    px[y * w + x] = C(255, 255, 255);

        return Build(px, w, h, 32f, new Vector2(0.5f, 0.5f), C(30, 20, 10), true);
    }

    private static Sprite MakePixel()
    {
        const int w = 4, h = 4;
        Color32[] px = new Color32[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = C(255, 255, 255);
        return Build(px, w, h, 4f, new Vector2(0.5f, 0.5f), default(Color32), false);
    }

    private static Sprite Build(Color32[] px, int w, int h, float ppu, Vector2 pivot, Color32 outline, bool addOutline)
    {
        if (addOutline) ApplyOutline(px, w, h, outline);

        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.SetPixels32(px);
        tex.Apply();

        return Sprite.Create(tex, new Rect(0, 0, w, h), pivot, ppu);
    }

    private static void ApplyOutline(Color32[] px, int w, int h, Color32 color)
    {
        Color32[] src = (Color32[])px.Clone();
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (src[y * w + x].a != 0) continue;

                bool near = (x > 0 && src[y * w + x - 1].a != 0)
                         || (x < w - 1 && src[y * w + x + 1].a != 0)
                         || (y > 0 && src[(y - 1) * w + x].a != 0)
                         || (y < h - 1 && src[(y + 1) * w + x].a != 0);

                if (near) px[y * w + x] = color;
            }
        }
    }

    private static void DrawLine(Color32[] px, int w, int x0, int y0, int x1, int y1, Color32 color)
    {
        int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
        for (int i = 0; i <= steps; i++)
        {
            float k = steps == 0 ? 0f : (float)i / steps;
            int x = Mathf.RoundToInt(Mathf.Lerp(x0, x1, k));
            int y = Mathf.RoundToInt(Mathf.Lerp(y0, y1, k));
            px[y * w + x] = color;
        }
    }

    private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = Sign(p, a, b), d2 = Sign(p, b, c), d3 = Sign(p, c, a);
        bool neg = d1 < 0f || d2 < 0f || d3 < 0f;
        bool pos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(neg && pos);
    }

    private static float Sign(Vector2 p1, Vector2 p2, Vector2 p3)
    {
        return (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
    }
}
