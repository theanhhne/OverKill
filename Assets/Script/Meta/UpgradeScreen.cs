using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Điều khiển màn Upgrade: tạo các dòng nâng cấp, xử lý mua, hiển thị coin, chuyển scene.
public class UpgradeScreen : MonoBehaviour
{
    [Header("Dữ liệu nâng cấp")]
    [Tooltip("Bonus Per Level ở đây phải khớp số tương ứng trong PlayerStats.cs (số game thật sự cộng).")]
    [SerializeField] private List<UpgradeDefinition> _upgrades = new List<UpgradeDefinition>();

    [Header("Chuyển scene")]
    [SerializeField] private SceneController _sceneController;
    [SerializeField] private string _backScene = "Main Menu";
    [SerializeField] private string _playScene = "Game";

    [Header("UI")]
    [SerializeField] private RectTransform _listContent;
    [SerializeField] private UpgradeRow _rowTemplate;
    [SerializeField] private TMP_Text _coinText;
    [SerializeField] private RectTransform _coinBox;
    [SerializeField] private TMP_Text _toastText;
    [SerializeField] private Button _backButton;
    [SerializeField] private Button _playButton;

    [Header("Skin nút mua")]
    [SerializeField] private ButtonSkin _skinAvailable;
    [SerializeField] private ButtonSkin _skinUnaffordable;
    [SerializeField] private ButtonSkin _skinMaxed;

    [Header("Debug (tắt khi nộp bản cuối)")]
    [SerializeField] private GameObject _debugRoot;
    [SerializeField] private Button _debugAddCoinsButton;
    [SerializeField] private Button _debugResetButton;
    [SerializeField] private bool _showDebug = true;
    [SerializeField] private int _debugCoinAmount = 100;

    private readonly List<UpgradeRow> _rows = new List<UpgradeRow>();
    private Coroutine _toastRoutine;
    private Coroutine _coinPunchRoutine;

    public ButtonSkin SkinAvailable => _skinAvailable;
    public ButtonSkin SkinUnaffordable => _skinUnaffordable;
    public ButtonSkin SkinMaxed => _skinMaxed;

    private void Awake()
    {
        BuildRows();

        if (_backButton != null) _backButton.onClick.AddListener(Back);
        if (_playButton != null) _playButton.onClick.AddListener(Play);
        if (_debugAddCoinsButton != null)
            _debugAddCoinsButton.onClick.AddListener(() => PlayerProfile.AddCoins(_debugCoinAmount));
        if (_debugResetButton != null)
            _debugResetButton.onClick.AddListener(ResetProgress);
        if (_debugRoot != null) _debugRoot.SetActive(_showDebug);

        if (_toastText != null) _toastText.text = string.Empty;
    }

    private void OnEnable()
    {
        PlayerProfile.OnChanged += RefreshAll;
        RefreshAll();
    }

    private void OnDisable()
    {
        PlayerProfile.OnChanged -= RefreshAll;
        _toastRoutine = null;
        _coinPunchRoutine = null;
    }

    private void BuildRows()
    {
        if (_rowTemplate == null || _listContent == null) return;

        _rowTemplate.gameObject.SetActive(false);

        foreach (UpgradeDefinition definition in _upgrades)
        {
            UpgradeRow row = Instantiate(_rowTemplate, _listContent);
            row.name = "Row_" + definition.id;
            row.gameObject.SetActive(true);
            row.Bind(definition, this);
            _rows.Add(row);
        }
    }

    private void RefreshAll()
    {
        int coins = PlayerProfile.Coins;
        if (_coinText != null) _coinText.text = coins.ToString();
        foreach (UpgradeRow row in _rows) row.Refresh(coins);
    }

    public void TryBuy(UpgradeDefinition definition, UpgradeRow row)
    {
        int level = PlayerProfile.GetLevel(definition.id);
        if (level >= definition.maxLevel) return;

        int cost = definition.GetCost(level);
        if (!PlayerProfile.TrySpend(cost))
        {
            ShowToast("NOT ENOUGH COINS");
            PunchCoinBox();
            return;
        }

        PlayerProfile.SetLevel(definition.id, level + 1);
        ShowToast(definition.displayName + " LV " + (level + 1));
        if (row != null) row.Punch();
    }

    private void ResetProgress()
    {
        string[] ids = new string[_upgrades.Count];
        for (int i = 0; i < ids.Length; i++) ids[i] = _upgrades[i].id;
        PlayerProfile.ResetAll(ids);
        ShowToast("PROGRESS RESET");
    }

    public void Back()
    {
        if (_sceneController != null) _sceneController.LoadScene(_backScene);
    }

    public void Play()
    {
        if (_sceneController != null) _sceneController.LoadScene(_playScene);
    }

    private void ShowToast(string message)
    {
        if (_toastText == null) return;
        if (_toastRoutine != null) StopCoroutine(_toastRoutine);
        _toastRoutine = StartCoroutine(ToastRoutine(message));
    }

    private IEnumerator ToastRoutine(string message)
    {
        _toastText.text = message;
        Color c = _toastText.color;
        c.a = 1f;
        _toastText.color = c;

        float wait = 1.4f;
        while (wait > 0f)
        {
            wait -= Time.unscaledDeltaTime;
            yield return null;
        }

        float fade = 0.3f;
        float t = 0f;
        while (t < fade)
        {
            t += Time.unscaledDeltaTime;
            c.a = 1f - Mathf.Clamp01(t / fade);
            _toastText.color = c;
            yield return null;
        }

        _toastText.text = string.Empty;
        _toastRoutine = null;
    }

    private void PunchCoinBox()
    {
        if (_coinBox == null || !isActiveAndEnabled) return;
        if (_coinPunchRoutine != null) StopCoroutine(_coinPunchRoutine);
        _coinPunchRoutine = StartCoroutine(CoinPunchRoutine());
    }

    private IEnumerator CoinPunchRoutine()
    {
        const float duration = 0.25f;
        float t = 0f;
        Vector2 start = _coinBox.anchoredPosition;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float k = 1f - Mathf.Clamp01(t / duration);
            _coinBox.anchoredPosition = start + new Vector2(Mathf.Sin(t * 70f) * 10f * k, 0f);
            yield return null;
        }
        _coinBox.anchoredPosition = start;
        _coinPunchRoutine = null;
    }
}
