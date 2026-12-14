using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Menu: OverKill > Level Curve Designer
/// Bảng + biểu đồ để thiết kế đường cong độ khó theo wave.
/// - Load: đọc số hiện có từ WaveManager / BarrelSpawner / HazardZoneManager trong scene đang mở.
/// - Sửa số trực tiếp trong bảng, biểu đồ cột chồng cập nhật ngay.
/// - Apply: ghi ngược vào WaveManager (quái thường, mạnh, Charger, Exploder, Shooter) và BarrelSpawner (số thùng).
/// Hết bảng thì game tự lặp lại bảng theo chu kỳ boss (+% mỗi chu kỳ, ô Cycle Growth Percent của WaveManager).
public class LevelCurveWindow : EditorWindow
{
    [System.Serializable]
    private class Row
    {
        public int normal, strong, charger, exploder, shooter, barrels;
        public int Enemies => normal + strong + charger + exploder + shooter;
    }

    private static readonly string[] Names = { "Thường", "Mạnh", "Charger", "Exploder", "Shooter" };
    private static readonly Color[] Colors =
    {
        new Color(0.55f, 0.68f, 0.85f), // thường
        new Color(0.95f, 0.60f, 0.20f), // mạnh
        new Color(0.80f, 0.35f, 0.40f), // charger
        new Color(0.95f, 0.85f, 0.30f), // exploder
        new Color(0.45f, 0.78f, 0.45f), // shooter
    };

    private List<Row> _rows = new List<Row>();
    // Wave bị ẩn khi giảm số wave, giữ lại để hiện lại nguyên số khi tăng số wave lên.
    private List<Row> _stash = new List<Row>();
    private int _waveCount = 15;
    private int _boss = 5;
    private float _growth = 10f;
    // Thông số vùng nguy hiểm đọc từ HazardZoneManager (chỉ để xem), tính cho mọi wave.
    private bool _hasHazard;
    private bool _hzEnabled;
    private int _hzStart, _hzBossEvery, _hzMax = 1, _hzPerExtra;
    private bool _hzPause;
    private Vector2 _scroll;
    private string _status = "";
    private MessageType _statusType = MessageType.None;

    [MenuItem("OverKill/Level Curve Designer")]
    public static void Open()
    {
        LevelCurveWindow w = GetWindow<LevelCurveWindow>("Level Curve");
        w.minSize = new Vector2(520, 480);
    }

    private void OnEnable()
    {
        LoadFromScene();
    }

    // ---------------- Load ----------------

    private void LoadFromScene()
    {
        SetStatus("", MessageType.None);
        _rows.Clear();
        _stash.Clear();
        for (int i = 0; i < _waveCount; i++) _rows.Add(new Row());
        _hasHazard = false;

        WaveManager wm = Object.FindFirstObjectByType<WaveManager>();
        if (wm == null)
        {
            SetStatus("Không thấy WaveManager trong scene đang mở. Mở scene Game rồi bấm Load.", MessageType.Warning);
            return;
        }

        SerializedObject so = new SerializedObject(wm);
        _boss = Mathf.Max(1, so.FindProperty("bossEveryWaves").intValue);
        _growth = so.FindProperty("cycleGrowthPercent").floatValue;

        int[] normalOv = ReadInts(so.FindProperty("normalCountOverrides"));
        int[] strongOv = ReadInts(so.FindProperty("strongCountOverrides"));

        for (int w = 1; w <= _waveCount; w++)
        {
            Row r = _rows[w - 1];
            r.normal = normalOv.Length > 0 ? Pick(normalOv, w - 1) : NormalFormula(so, w);
            r.strong = strongOv.Length > 0
                ? Pick(strongOv, w - 1)
                : so.FindProperty("strongMobStartCount").intValue
                  + (w - 1) / Mathf.Max(1, so.FindProperty("strongMobEveryWaves").intValue);
        }

        SerializedProperty rules = so.FindProperty("specialRules");
        for (int i = 0; i < rules.arraySize; i++)
        {
            SerializedProperty rule = rules.GetArrayElementAtIndex(i);
            string label = rule.FindPropertyRelative("label").stringValue;
            for (int w = 1; w <= _waveCount; w++)
            {
                int c = RuleCount(rule, w);
                Row r = _rows[w - 1];
                if (label == "Charger") r.charger = c;
                else if (label == "Exploder") r.exploder = c;
                else if (label == "Shooter") r.shooter = c;
            }
        }

        BarrelSpawner bs = Object.FindFirstObjectByType<BarrelSpawner>();
        if (bs != null)
        {
            SerializedObject bso = new SerializedObject(bs);
            int[] list = ReadInts(bso.FindProperty("_barrelCountByWave"));
            int cycle = Mathf.Max(1, bso.FindProperty("_cycleLength").intValue);
            int def = bso.FindProperty("_defaultCount").intValue;
            for (int w = 1; w <= _waveCount; w++)
            {
                int i = w - 1;
                if (list.Length == 0) _rows[i].barrels = def;
                else
                {
                    if (list.Length >= cycle) while (i >= list.Length) i -= cycle;
                    else i = Mathf.Min(i, list.Length - 1);
                    _rows[w - 1].barrels = list[i];
                }
            }
        }

        HazardZoneManager hz = Object.FindFirstObjectByType<HazardZoneManager>();
        if (hz != null)
        {
            SerializedObject hso = new SerializedObject(hz);
            _hzEnabled = hso.FindProperty("_zonesEnabled").boolValue;
            _hzStart = hso.FindProperty("_startWave").intValue;
            _hzPause = hso.FindProperty("_pauseOnBossWave").boolValue;
            _hzBossEvery = hso.FindProperty("_bossEveryWaves").intValue;
            _hzMax = Mathf.Max(1, hso.FindProperty("_maxZonesAtOnce").intValue);
            _hzPerExtra = hso.FindProperty("_wavesPerExtraZone").intValue;
            _hasHazard = true;
        }

        SetStatus("Đã đọc từ scene.", MessageType.Info);
    }

    private int ZonesFor(int wave)
    {
        if (!_hzEnabled || wave < _hzStart) return 0;
        if (_hzPause && _hzBossEvery > 0 && wave % _hzBossEvery == 0) return 0;
        int extra = _hzPerExtra > 0 ? (wave - 1) / _hzPerExtra : 0;
        return Mathf.Clamp(1 + extra, 1, _hzMax);
    }

    private int Pick(int[] list, int index)
    {
        if (index < list.Length) return Mathf.Max(0, list[index]);
        return WaveManager.CycleCount(list, index, _boss, _growth);
    }

    private static int NormalFormula(SerializedObject so, int wave)
    {
        if (wave == 1) return so.FindProperty("wave1EnemyCount").intValue;
        if (wave == 2) return so.FindProperty("wave2EnemyCount").intValue;
        if (wave == 3) return so.FindProperty("wave3EnemyCount").intValue;

        float growth = 1f + so.FindProperty("normalEnemyGrowthPercent").floatValue / 100f;
        float count = so.FindProperty("wave3EnemyCount").intValue;
        for (int i = 4; i <= wave; i++) count = Mathf.Ceil(count * growth);
        return Mathf.CeilToInt(count);
    }

    private int RuleCount(SerializedProperty rule, int wave)
    {
        int first = rule.FindPropertyRelative("firstWave").intValue;
        if (wave < first) return 0;

        int idx = wave - first;
        int[] ov = ReadInts(rule.FindPropertyRelative("overrideCounts"));
        int max = rule.FindPropertyRelative("maxCount").intValue;

        if (idx < ov.Length) return Mathf.Max(0, ov[idx]);

        if (rule.FindPropertyRelative("repeatCycleAfterOverrides").boolValue && ov.Length > 0)
            return Mathf.Clamp(WaveManager.CycleCount(ov, idx, _boss, _growth), 0, max);

        int start = rule.FindPropertyRelative("startCount").intValue;
        int add = rule.FindPropertyRelative("addPerStep").intValue;
        int every = Mathf.Max(1, rule.FindPropertyRelative("everyWaves").intValue);
        return Mathf.Clamp(start + (idx / every) * add, 0, max);
    }

    private static int[] ReadInts(SerializedProperty prop)
    {
        if (prop == null || !prop.isArray) return new int[0];
        int[] a = new int[prop.arraySize];
        for (int i = 0; i < a.Length; i++) a[i] = prop.GetArrayElementAtIndex(i).intValue;
        return a;
    }

    private static void WriteInts(SerializedProperty prop, int[] values)
    {
        prop.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            prop.GetArrayElementAtIndex(i).intValue = values[i];
    }

    // ---------------- Apply ----------------

    private void ApplyToScene()
    {
        WaveManager wm = Object.FindFirstObjectByType<WaveManager>();
        if (wm == null)
        {
            SetStatus("Không thấy WaveManager trong scene đang mở.", MessageType.Error);
            return;
        }

        SerializedObject so = new SerializedObject(wm);
        WriteInts(so.FindProperty("normalCountOverrides"), Column(r => r.normal));
        WriteInts(so.FindProperty("strongCountOverrides"), Column(r => r.strong));

        int applied = 0;
        SerializedProperty rules = so.FindProperty("specialRules");
        for (int i = 0; i < rules.arraySize; i++)
        {
            SerializedProperty rule = rules.GetArrayElementAtIndex(i);
            string label = rule.FindPropertyRelative("label").stringValue;

            int[] full;
            if (label == "Charger") full = Column(r => r.charger);
            else if (label == "Exploder") full = Column(r => r.exploder);
            else if (label == "Shooter") full = Column(r => r.shooter);
            else continue;

            // Wave đầu tiên có số > 0 chính là First Wave của loại này.
            int firstIdx = 0;
            while (firstIdx < full.Length - 1 && full[firstIdx] <= 0) firstIdx++;

            int[] ov = new int[full.Length - firstIdx];
            for (int k = 0; k < ov.Length; k++) ov[k] = full[firstIdx + k];

            rule.FindPropertyRelative("firstWave").intValue = firstIdx + 1;
            WriteInts(rule.FindPropertyRelative("overrideCounts"), ov);
            rule.FindPropertyRelative("repeatCycleAfterOverrides").boolValue = true;
            applied++;
        }

        so.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(wm.gameObject.scene);

        string msg = "Đã ghi vào WaveManager (" + applied + "/3 mob đặc biệt)";

        BarrelSpawner bs = Object.FindFirstObjectByType<BarrelSpawner>();
        if (bs != null)
        {
            SerializedObject bso = new SerializedObject(bs);
            WriteInts(bso.FindProperty("_barrelCountByWave"), Column(r => r.barrels));
            bso.FindProperty("_cycleLength").intValue = _boss;
            bso.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(bs.gameObject.scene);
            msg += " và BarrelSpawner";
        }
        else
        {
            msg += ". Không thấy BarrelSpawner (chạy OverKill > Setup Barrels nếu muốn dùng thùng)";
        }

        SetStatus(msg + ". Nhớ lưu scene (Ctrl+S).", applied < 3 ? MessageType.Warning : MessageType.Info);
    }

    private int[] Column(System.Func<Row, int> get)
    {
        int[] a = new int[_rows.Count];
        for (int i = 0; i < a.Length; i++) a[i] = Mathf.Max(0, get(_rows[i]));
        return a;
    }

    private void SetStatus(string msg, MessageType type)
    {
        _status = msg;
        _statusType = type;
    }

    // ---------------- Resize ----------------

    private void Resize(int count)
    {
        count = Mathf.Clamp(count, 5, 40);

        // Giảm: cất các wave thừa vào stash (không mất số), tăng lại thì lấy ra đúng số cũ.
        if (_rows.Count > count)
        {
            List<Row> removed = _rows.GetRange(count, _rows.Count - count);
            _rows.RemoveRange(count, _rows.Count - count);
            _stash.InsertRange(0, removed);
        }

        while (_rows.Count < count)
        {
            if (_stash.Count > 0)
            {
                _rows.Add(_stash[0]);
                _stash.RemoveAt(0);
                continue;
            }

            // Wave mới hoàn toàn: copy wave cách đó 1 chu kỳ boss, cộng growth%.
            int i = _rows.Count;
            Row r = new Row();
            if (i >= _boss)
            {
                Row src = _rows[i - _boss];
                float g = 1f + _growth / 100f;
                r.normal = Mathf.CeilToInt(src.normal * g);
                r.strong = Mathf.CeilToInt(src.strong * g);
                r.charger = Mathf.CeilToInt(src.charger * g);
                r.exploder = Mathf.CeilToInt(src.exploder * g);
                r.shooter = Mathf.CeilToInt(src.shooter * g);
                r.barrels = src.barrels;
            }
            _rows.Add(r);
        }

        _waveCount = count;
    }

    // ---------------- GUI ----------------

    private void OnGUI()
    {
        DrawToolbar();

        if (!string.IsNullOrEmpty(_status))
            EditorGUILayout.HelpBox(_status, _statusType);

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        DrawChart();
        GUILayout.Space(8);
        DrawTable();
        EditorGUILayout.EndScrollView();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        if (GUILayout.Button("Load từ scene", EditorStyles.toolbarButton, GUILayout.Width(110)))
            LoadFromScene();

        GUI.backgroundColor = new Color(0.6f, 1f, 0.6f);
        if (GUILayout.Button("Apply vào scene", EditorStyles.toolbarButton, GUILayout.Width(120)))
            ApplyToScene();
        GUI.backgroundColor = Color.white;

        GUILayout.FlexibleSpace();
        GUILayout.Label("Số wave", EditorStyles.miniLabel);
        int newCount = EditorGUILayout.DelayedIntField(_waveCount, GUILayout.Width(36)); // chỉ áp dụng khi nhấn Enter / bấm ra ngoài
        if (newCount != _waveCount) Resize(newCount);
        GUILayout.Label("Boss mỗi " + _boss + " wave", EditorStyles.miniLabel);
        EditorGUILayout.EndHorizontal();
    }

    private void DrawChart()
    {
        GUILayout.Label("Số quái mỗi wave (cột chồng)", EditorStyles.boldLabel);

        // Chú thích màu
        EditorGUILayout.BeginHorizontal();
        for (int i = 0; i < Names.Length; i++)
        {
            Rect sw = GUILayoutUtility.GetRect(12, 12, GUILayout.Width(12));
            sw.y += 2;
            EditorGUI.DrawRect(sw, Colors[i]);
            GUILayout.Label(Names[i], EditorStyles.miniLabel, GUILayout.Width(58));
        }
        GUILayout.Label("Boss = viền đỏ", EditorStyles.miniLabel);
        EditorGUILayout.EndHorizontal();

        Rect area = GUILayoutUtility.GetRect(100, 190, GUILayout.ExpandWidth(true));
        if (Event.current.type != EventType.Repaint) return;

        EditorGUI.DrawRect(area, new Color(0f, 0f, 0f, 0.18f));

        int maxTotal = 1;
        foreach (Row r in _rows) maxTotal = Mathf.Max(maxTotal, r.Enemies);

        float left = 6f, right = 6f, top = 18f, bottom = 18f;
        float plotW = area.width - left - right;
        float plotH = area.height - top - bottom;
        float slot = plotW / Mathf.Max(1, _rows.Count);
        float barW = Mathf.Max(3f, slot * 0.7f);

        GUIStyle small = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter };

        for (int i = 0; i < _rows.Count; i++)
        {
            Row r = _rows[i];
            int wave = i + 1;
            bool isBoss = wave % _boss == 0;

            float x = area.x + left + i * slot + (slot - barW) * 0.5f;
            float yBottom = area.y + area.height - bottom;
            float y = yBottom;

            int[] parts = { r.normal, r.strong, r.charger, r.exploder, r.shooter };
            for (int p = 0; p < parts.Length; p++)
            {
                float h = plotH * parts[p] / maxTotal;
                if (h <= 0f) continue;
                y -= h;
                EditorGUI.DrawRect(new Rect(x, y, barW, h), Colors[p]);
            }

            if (isBoss)
            {
                // viền đỏ quanh cột + dấu B
                float hTotal = yBottom - y;
                Color red = new Color(1f, 0.25f, 0.2f);
                EditorGUI.DrawRect(new Rect(x - 1, y - 1, barW + 2, 2), red);
                EditorGUI.DrawRect(new Rect(x - 1, y - 1, 2, hTotal + 2), red);
                EditorGUI.DrawRect(new Rect(x + barW - 1, y - 1, 2, hTotal + 2), red);
            }

            if (barW >= 14f)
                GUI.Label(new Rect(x - 6, y - 15, barW + 12, 14), r.Enemies.ToString(), small);

            GUI.Label(new Rect(area.x + left + i * slot, yBottom + 1, slot, 14),
                isBoss ? "B" + wave : wave.ToString(), small);
        }
    }

    private void DrawTable()
    {
        GUILayout.Label("Bảng wave (sửa trực tiếp)", EditorStyles.boldLabel);

        const float cw = 56f;
        GUIStyle head = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter };
        GUIStyle cell = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, richText = true };

        EditorGUILayout.BeginHorizontal();
        GUILayout.Label("Wave", head, GUILayout.Width(52));
        for (int i = 0; i < Names.Length; i++) GUILayout.Label(Names[i], head, GUILayout.Width(cw));
        GUILayout.Label("Thùng", head, GUILayout.Width(cw));
        GUILayout.Label("Tổng", head, GUILayout.Width(cw));
        GUILayout.Label("So wave trước", head, GUILayout.Width(86));
        GUILayout.Label("Vùng NH", head, GUILayout.Width(52));
        EditorGUILayout.EndHorizontal();

        for (int i = 0; i < _rows.Count; i++)
        {
            Row r = _rows[i];
            int wave = i + 1;
            bool isBoss = wave % _boss == 0;

            Rect line = EditorGUILayout.BeginHorizontal();
            if (isBoss && Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(line, new Color(1f, 0.25f, 0.2f, 0.15f));

            GUILayout.Label(isBoss ? "W" + wave + " BOSS" : "W" + wave, cell, GUILayout.Width(52));
            r.normal   = Mathf.Max(0, EditorGUILayout.IntField(r.normal,   GUILayout.Width(cw)));
            r.strong   = Mathf.Max(0, EditorGUILayout.IntField(r.strong,   GUILayout.Width(cw)));
            r.charger  = Mathf.Max(0, EditorGUILayout.IntField(r.charger,  GUILayout.Width(cw)));
            r.exploder = Mathf.Max(0, EditorGUILayout.IntField(r.exploder, GUILayout.Width(cw)));
            r.shooter  = Mathf.Max(0, EditorGUILayout.IntField(r.shooter,  GUILayout.Width(cw)));
            r.barrels  = Mathf.Max(0, EditorGUILayout.IntField(r.barrels,  GUILayout.Width(cw)));

            GUILayout.Label("<b>" + r.Enemies + "</b>" + (isBoss ? " +boss" : ""), cell, GUILayout.Width(cw));

            string delta = "-";
            if (i > 0)
            {
                int d = r.Enemies - _rows[i - 1].Enemies;
                delta = d > 0 ? "<color=#ff8a70>+" + d + "</color>"
                      : d < 0 ? "<color=#70d0ff>" + d + " (dễ thở)</color>"
                      : "0";
            }
            GUILayout.Label(delta, cell, GUILayout.Width(86));

            string zone = !_hasHazard ? "?" : ZonesFor(wave).ToString();
            GUILayout.Label(zone, cell, GUILayout.Width(52));
            EditorGUILayout.EndHorizontal();
        }

        GUILayout.Space(6);
        EditorGUILayout.HelpBox(
            "Charger / Exploder / Shooter: ô nào là 0 ở các wave đầu thì loại đó chưa xuất hiện; " +
            "wave đầu tiên có số > 0 sẽ thành First Wave khi Apply.\n" +
            "Cột Vùng NH (vùng nguy hiểm) chỉ để xem, lấy từ HazardZoneManager, không sửa ở đây.\n" +
            "Hết bảng thì game lặp lại bảng theo chu kỳ boss, mỗi chu kỳ +" + _growth + "%.",
            MessageType.None);
    }
}
