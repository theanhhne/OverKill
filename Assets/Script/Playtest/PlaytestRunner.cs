using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Chạy nhiều lượt bot liên tiếp trong scene Game: tăng tốc game, tự restart khi chết,
/// ghi CSV theo từng wave vào <Project>/PlaytestLogs/.
/// Bật bằng menu OverKill > Playtest Bots (PlaytestWindow). Không làm gì nếu cờ Enabled tắt.
public class PlaytestRunner : MonoBehaviour
{
    public const string KeyEnabled = "OverKill.Playtest.Enabled";
    public const string KeyRuns = "OverKill.Playtest.RunsPerPersona";
    public const string KeySpeed = "OverKill.Playtest.Speed";
    public const string KeyMaxWave = "OverKill.Playtest.MaxWave";
    public const string KeyPersonaMask = "OverKill.Playtest.PersonaMask";
    public const string KeyWaveTimeCap = "OverKill.Playtest.WaveTimeCap";
    public const string KeyRunTimeCap = "OverKill.Playtest.RunTimeCap";

    private struct Job
    {
        public BotPersona persona;
        public int runNo;
    }

    private readonly List<Job> _jobs = new List<Job>();
    private int _jobIndex;

    private float _speed = 5f;
    private int _maxWave = 25;
    private float _waveTimeCap = 240f;
    private float _runTimeCap = 1800f;

    private string _wavesPath;
    private string _runsPath;
    private string _sceneName;

    private PlaytestBot _bot;
    private PlayerShoot _shoot;
    private HealthController _hp;
    private WaveManager _wm;

    private float _runStart;
    private int _wave;
    private float _waveStart;
    private float _hpStart;
    private float _lastHp;
    private float _dmgTaken;
    private int _ammoStart;
    private int _ammoMin;
    private int _totalEnemies;
    private int _peakAlive;
    private float _nextCount;
    private bool _finished;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoStart()
    {
        if (PlayerPrefs.GetInt(KeyEnabled, 0) != 1) return;
        if (FindFirstObjectByType<PlaytestRunner>() != null) return;

        GameObject go = new GameObject("PlaytestRunner");
        DontDestroyOnLoad(go);
        go.AddComponent<PlaytestRunner>();
    }

    private void Awake()
    {
        int runs = Mathf.Max(1, PlayerPrefs.GetInt(KeyRuns, 5));
        _speed = Mathf.Clamp(PlayerPrefs.GetFloat(KeySpeed, 5f), 1f, 20f);
        _maxWave = Mathf.Max(1, PlayerPrefs.GetInt(KeyMaxWave, 25));
        _waveTimeCap = Mathf.Max(30f, PlayerPrefs.GetFloat(KeyWaveTimeCap, 240f));
        _runTimeCap = Mathf.Max(60f, PlayerPrefs.GetFloat(KeyRunTimeCap, 1800f));
        int mask = PlayerPrefs.GetInt(KeyPersonaMask, 15);

        // Xen kẽ persona để dừng giữa chừng vẫn có đủ dữ liệu mọi kiểu chơi.
        for (int r = 1; r <= runs; r++)
        {
            for (int p = 0; p < 4; p++)
            {
                if ((mask & (1 << p)) == 0) continue;
                Job j;
                j.persona = (BotPersona)p;
                j.runNo = r;
                _jobs.Add(j);
            }
        }

        if (_jobs.Count == 0)
        {
            Debug.LogWarning("[Playtest] Không có persona nào được chọn.");
            Finish();
            return;
        }

        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "PlaytestLogs"));
        Directory.CreateDirectory(dir);
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        _wavesPath = Path.Combine(dir, "waves_" + stamp + ".csv");
        _runsPath = Path.Combine(dir, "runs_" + stamp + ".csv");

        File.WriteAllText(_wavesPath,
            "job,persona,run_no,wave,is_boss,clear_time_s,hp_start,hp_end,dmg_taken," +
            "ammo_start,ammo_end,ammo_min,enemies_total,peak_alive,died\n");
        File.WriteAllText(_runsPath, "job,persona,run_no,result,last_wave,run_time_s\n");

        _sceneName = SceneManager.GetActiveScene().name;
        Debug.Log("[Playtest] Bắt đầu: " + _jobs.Count + " lượt, tốc độ x" + _speed +
                  ", dừng ở wave " + _maxWave + ". Log: " + dir);
    }

    private void Update()
    {
        if (_finished) return;

        // Hit-stop của GameFeelManager đặt timeScale về 1 -> ép lại mỗi frame.
        Time.timeScale = _speed;

        if (_bot == null)
        {
            TryAttach();
            return;
        }

        int w = _wm.CurrentWave;
        float hpAbs = _hp.RemainingHealthPercentage * _hp.MaximumHealth;

        if (w != _wave)
        {
            if (_wave > 0) CloseWave(false);

            if (w > _maxWave)
            {
                EndRun("survived");
                return;
            }

            if (w > 0) BeginWave(w, hpAbs);
            _wave = w;
        }

        Sample(hpAbs);

        if (GameManager.IsGameOver)
        {
            CloseWave(true);
            EndRun("died");
            return;
        }

        if (_wave > 0 && Time.time - _waveStart > _waveTimeCap)
        {
            CloseWave(false);
            EndRun("stuck");
            return;
        }

        if (Time.time - _runStart > _runTimeCap)
        {
            CloseWave(false);
            EndRun("timeout");
        }
    }

    // ------------------------------------------------------------ Gắn bot

    private void TryAttach()
    {
        PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
        WaveManager wm = FindFirstObjectByType<WaveManager>();
        if (pm == null || wm == null) return;

        PlayerShoot shoot = pm.GetComponent<PlayerShoot>();
        HealthController hp = pm.GetComponent<HealthController>();
        if (shoot == null || hp == null) return;

        Job job = _jobs[_jobIndex];

        _wm = wm;
        _shoot = shoot;
        _hp = hp;
        _bot = pm.gameObject.AddComponent<PlaytestBot>();
        _bot.Init(job.persona, pm, shoot, hp);

        _wave = 0;
        _runStart = Time.time;

        Debug.Log("[Playtest] Lượt " + (_jobIndex + 1) + "/" + _jobs.Count + ": " +
                  job.persona + " #" + job.runNo);
    }

    // ------------------------------------------------------------ Ghi số liệu

    private void BeginWave(int w, float hpAbs)
    {
        _waveStart = Time.time;
        _hpStart = hpAbs;
        _lastHp = hpAbs;
        _dmgTaken = 0f;
        _ammoStart = _shoot.CurrentAmmo;
        _ammoMin = _ammoStart;
        _totalEnemies = 0;
        _peakAlive = 0;
        _nextCount = 0f;
    }

    private void Sample(float hpAbs)
    {
        if (_wave <= 0) return;

        if (hpAbs < _lastHp) _dmgTaken += _lastHp - hpAbs;
        _lastHp = hpAbs;

        if (_shoot.CurrentAmmo < _ammoMin) _ammoMin = _shoot.CurrentAmmo;

        int remaining = _wm.RemainingEnemies;
        if (remaining > _totalEnemies) _totalEnemies = remaining;

        if (Time.time >= _nextCount)
        {
            _nextCount = Time.time + 0.5f;
            int alive = FindObjectsByType<EnemyWaveMember>(FindObjectsSortMode.None).Length;
            if (alive > _peakAlive) _peakAlive = alive;
        }
    }

    private void CloseWave(bool died)
    {
        if (_wave <= 0) return;

        Job job = _jobs[_jobIndex];
        float hpEnd = _hp != null ? _hp.RemainingHealthPercentage * _hp.MaximumHealth : 0f;
        int ammoEnd = _shoot != null ? _shoot.CurrentAmmo : 0;
        bool isBoss = _wave % 5 == 0;   // khớp Boss Every Waves = 5 của WaveManager

        string row = string.Join(",", new string[]
        {
            (_jobIndex + 1).ToString(CultureInfo.InvariantCulture),
            job.persona.ToString(),
            job.runNo.ToString(CultureInfo.InvariantCulture),
            _wave.ToString(CultureInfo.InvariantCulture),
            isBoss ? "1" : "0",
            F(Time.time - _waveStart),
            F(_hpStart),
            F(hpEnd),
            F(_dmgTaken),
            _ammoStart.ToString(CultureInfo.InvariantCulture),
            ammoEnd.ToString(CultureInfo.InvariantCulture),
            _ammoMin.ToString(CultureInfo.InvariantCulture),
            _totalEnemies.ToString(CultureInfo.InvariantCulture),
            _peakAlive.ToString(CultureInfo.InvariantCulture),
            died ? "1" : "0"
        });

        File.AppendAllText(_wavesPath, row + "\n");
        _wave = 0;
    }

    private void EndRun(string result)
    {
        Job job = _jobs[_jobIndex];
        int lastWave = _wm != null ? _wm.CurrentWave : 0;
        if (result == "survived") lastWave = _maxWave;

        string row = string.Join(",", new string[]
        {
            (_jobIndex + 1).ToString(CultureInfo.InvariantCulture),
            job.persona.ToString(),
            job.runNo.ToString(CultureInfo.InvariantCulture),
            result,
            lastWave.ToString(CultureInfo.InvariantCulture),
            F(Time.time - _runStart)
        });
        File.AppendAllText(_runsPath, row + "\n");

        Debug.Log("[Playtest] Kết thúc lượt " + (_jobIndex + 1) + ": " + job.persona +
                  " -> " + result + " (wave " + lastWave + ")");

        _jobIndex++;
        _bot = null;
        _wave = 0;

        if (_jobIndex >= _jobs.Count)
        {
            Finish();
            return;
        }

        SceneManager.LoadScene(_sceneName);
    }

    private void Finish()
    {
        _finished = true;
        Time.timeScale = 1f;
        PlayerPrefs.SetInt(KeyEnabled, 0);
        Debug.Log("[Playtest] Xong. CSV: " + _wavesPath);

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    private static string F(float v)
    {
        return v.ToString("F1", CultureInfo.InvariantCulture);
    }
}
