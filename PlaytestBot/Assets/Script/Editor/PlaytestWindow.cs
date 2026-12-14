using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Menu: OverKill > Playtest Bots. Cấu hình rồi bấm Bắt đầu: mở scene Game và vào Play mode,
/// PlaytestRunner tự chạy các lượt bot và xuất CSV vào <Project>/PlaytestLogs/.
public class PlaytestWindow : EditorWindow
{
    private const string GameScenePath = "Assets/Scenes/Game.unity";

    private int _runs = 5;
    private float _speed = 5f;
    private int _maxWave = 25;
    private float _waveTimeCap = 240f;
    private float _runTimeCap = 1800f;
    private bool[] _personas = { true, true, true, true };

    private static readonly string[] PersonaLabels =
    {
        "Aggressive (lao vào, bắn nhiều)",
        "Kiter (giữ khoảng cách, dash)",
        "Camper (đứng giữa map)",
        "Noob (phản xạ chậm, ngắm lệch)"
    };

    [MenuItem("OverKill/Playtest Bots")]
    private static void Open()
    {
        GetWindow<PlaytestWindow>("Playtest Bots").minSize = new Vector2(420, 380);
    }

    private void OnEnable()
    {
        _runs = PlayerPrefs.GetInt(PlaytestRunner.KeyRuns, 5);
        _speed = PlayerPrefs.GetFloat(PlaytestRunner.KeySpeed, 5f);
        _maxWave = PlayerPrefs.GetInt(PlaytestRunner.KeyMaxWave, 25);
        _waveTimeCap = PlayerPrefs.GetFloat(PlaytestRunner.KeyWaveTimeCap, 240f);
        _runTimeCap = PlayerPrefs.GetFloat(PlaytestRunner.KeyRunTimeCap, 1800f);

        int mask = PlayerPrefs.GetInt(PlaytestRunner.KeyPersonaMask, 15);
        for (int i = 0; i < 4; i++) _personas[i] = (mask & (1 << i)) != 0;
    }

    private void OnGUI()
    {
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Chạy bot playtest", EditorStyles.boldLabel);
        EditorGUILayout.Space(4);

        _runs = Mathf.Max(1, EditorGUILayout.IntField("Số lượt / kiểu chơi", _runs));
        _speed = EditorGUILayout.Slider("Tốc độ game (x)", _speed, 1f, 10f);
        _maxWave = Mathf.Max(1, EditorGUILayout.IntField("Dừng lượt khi qua wave", _maxWave));
        _waveTimeCap = Mathf.Max(30f, EditorGUILayout.FloatField("Kẹt nếu 1 wave quá (giây game)", _waveTimeCap));
        _runTimeCap = Mathf.Max(60f, EditorGUILayout.FloatField("Tối đa 1 lượt (giây game)", _runTimeCap));

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Kiểu chơi", EditorStyles.boldLabel);
        for (int i = 0; i < 4; i++)
        {
            _personas[i] = EditorGUILayout.ToggleLeft(PersonaLabels[i], _personas[i]);
        }

        EditorGUILayout.Space(8);
        EditorGUILayout.HelpBox(
            "Bot bỏ qua coin, nhưng game vẫn có thể ghi best score / coin vào PlayerProfile. " +
            "Chỉ số nâng cấp (Upgrade) đang lưu trong profile sẽ áp dụng cho bot. " +
            "Nên tắt âm thanh Game view (nút Mute Audio) và đừng bấm chuột/phím khi bot chạy.",
            MessageType.Warning);

        EditorGUILayout.Space(6);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
        {
            if (GUILayout.Button("Bắt đầu (mở scene Game và Play)", GUILayout.Height(32)))
            {
                StartRun();
            }
        }

        if (GUILayout.Button("Mở thư mục log"))
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "PlaytestLogs"));
            Directory.CreateDirectory(dir);
            EditorUtility.RevealInFinder(dir);
        }
    }

    private void StartRun()
    {
        int mask = 0;
        for (int i = 0; i < 4; i++) if (_personas[i]) mask |= 1 << i;

        if (mask == 0)
        {
            EditorUtility.DisplayDialog("Playtest Bots", "Chọn ít nhất một kiểu chơi.", "OK");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        PlayerPrefs.SetInt(PlaytestRunner.KeyRuns, _runs);
        PlayerPrefs.SetFloat(PlaytestRunner.KeySpeed, _speed);
        PlayerPrefs.SetInt(PlaytestRunner.KeyMaxWave, _maxWave);
        PlayerPrefs.SetFloat(PlaytestRunner.KeyWaveTimeCap, _waveTimeCap);
        PlayerPrefs.SetFloat(PlaytestRunner.KeyRunTimeCap, _runTimeCap);
        PlayerPrefs.SetInt(PlaytestRunner.KeyPersonaMask, mask);
        PlayerPrefs.SetInt(PlaytestRunner.KeyEnabled, 1);
        PlayerPrefs.Save();

        EditorSceneManager.OpenScene(GameScenePath);
        EditorApplication.EnterPlaymode();
    }
}

/// Tắt cờ Enabled khi thoát Play mode để lần Play bình thường sau đó không bị bot chiếm.
[InitializeOnLoad]
public static class PlaytestFlagReset
{
    static PlaytestFlagReset()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                PlayerPrefs.SetInt(PlaytestRunner.KeyEnabled, 0);
                PlayerPrefs.Save();
            }
        };
    }
}
