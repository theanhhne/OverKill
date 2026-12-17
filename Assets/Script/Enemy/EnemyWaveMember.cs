
using System.Collections.Generic;
using UnityEngine;

public class EnemyWaveMember : MonoBehaviour
{
    /// Mọi quái đang bật trong scene. Minimap (và các hệ thống khác) đọc danh sách này
    /// thay vì quét cả scene bằng FindObjectsByType mỗi frame.
    public static readonly List<EnemyWaveMember> Active = new List<EnemyWaveMember>();

    /// true nếu là boss (prefab tên có chữ "Boss").
    public bool IsBoss { get; private set; }

    /// Còn sống (máu > 0). Quái vừa chết vẫn nằm lại vài giây để chạy animation chết.
    public bool IsAlive => healthController != null && healthController.RemainingHealthPercentage > 0f;

    private HealthController healthController;
    private WaveManager waveManager;
    private bool reportedDeath;

    private void Awake()
    {
        IsBoss = name.IndexOf("boss", System.StringComparison.OrdinalIgnoreCase) >= 0;
        healthController = GetComponent<HealthController>();

        if (healthController == null)
        {
            Debug.LogError("Enemy cần có HealthController!", gameObject);
            return;
        }

        healthController.OnDied.AddListener(HandleDied);
    }

    public void Initialize(WaveManager manager)
    {
        waveManager = manager;
    }

    private void HandleDied()
    {
        if (reportedDeath) return;

        reportedDeath = true;

        if (waveManager != null)
        {
            waveManager.OnEnemyDied(this);
        }
    }

    private void OnEnable()
    {
        Active.Add(this);
    }

    private void OnDisable()
    {
        Active.Remove(this);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Active.Clear();
    }

    private void OnDestroy()
    {
        if (healthController != null)
        {
            healthController.OnDied.RemoveListener(HandleDied);
        }
    }
}
