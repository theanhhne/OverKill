using UnityEngine;
using UnityEngine.UI;

/// Thanh hồi chiêu dash trên HUD. Đầy = sẵn sàng lướt. Được tạo bằng menu OverKill > Setup Dash Cooldown UI.
public class DashCooldownUI : MonoBehaviour
{
    [SerializeField] private RectTransform _fill;
    [SerializeField] private Image _fillImage;
    [SerializeField] private CanvasGroup _group;

    [SerializeField] private Color _cooldownColor = new Color(0.45f, 0.55f, 0.65f, 1f);
    [SerializeField] private Color _readyColor = new Color(0.55f, 0.9f, 1f, 1f);
    [SerializeField] [Range(0f, 1f)] private float _cooldownAlpha = 0.6f;
    [SerializeField] [Range(0f, 1f)] private float _readyAlpha = 0.35f;

    private PlayerMovement _player;

    private void Start()
    {
        FindPlayer();
    }

    private void FindPlayer()
    {
        _player = FindFirstObjectByType<PlayerMovement>();
    }

    private void Update()
    {
        if (_player == null)
        {
            FindPlayer();
            return;
        }

        float progress = _player.DashReadyProgress;
        bool ready = progress >= 1f;

        if (_fill != null)
        {
            _fill.anchorMax = new Vector2(progress, 1f);
        }

        if (_fillImage != null)
        {
            _fillImage.color = ready ? _readyColor : _cooldownColor;
        }

        // Sẵn sàng thì mờ đi cho đỡ vướng mắt, đang hồi chiêu thì rõ hơn.
        if (_group != null)
        {
            _group.alpha = ready ? _readyAlpha : _cooldownAlpha + (1f - _cooldownAlpha) * 0.4f;
        }
    }
}
