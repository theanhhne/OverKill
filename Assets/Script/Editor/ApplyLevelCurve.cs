using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Menu: OverKill > Apply Level Curve
/// Điền bảng wave 1-15 (răng cưa theo chu kỳ boss) vào WaveManager trong scene đang mở:
/// quái thường, quái mạnh, và Override Counts của Charger / Exploder / Shooter.
/// Số thùng theo wave nằm trong BarrelSpawner (đã có sẵn bảng mặc định).
/// Chạy lại nhiều lần cũng được. Muốn chỉnh số: sửa mảng trong Inspector của WaveManager.
public static class ApplyLevelCurve
{
    // Wave 1..15. Boss ở wave 5, 10, 15 (số này chưa tính boss).
    private static readonly int[] Normal   = { 15, 18, 20, 24, 14, 18, 24, 28, 32, 18, 24, 30, 34, 38, 20 };
    private static readonly int[] Strong   = {  1,  1,  2,  2,  2,  2,  3,  3,  4,  3,  3,  4,  5,  5,  4 };
    // Override Counts của rule bắt đầu từ First Wave của rule đó.
    private static readonly int[] Charger  = { 1, 1, 1, 1, 2, 2, 3, 2, 2, 3, 3, 4, 3 };          // wave 3..15
    private static readonly int[] Exploder = { 2, 1, 2, 3, 3, 3, 2, 3, 4, 4, 4 };                // wave 5..15
    private static readonly int[] Shooter  = { 1, 1, 2, 2, 2, 2, 3, 3, 4, 3, 3, 4, 5, 5, 4 };    // wave 1..15

    [MenuItem("OverKill/Apply Level Curve")]
    public static void Apply()
    {
        WaveManager wm = Object.FindFirstObjectByType<WaveManager>();
        if (wm == null)
        {
            Debug.LogError("[LevelCurve] Không thấy WaveManager trong scene đang mở. Mở scene Game rồi chạy lại.");
            return;
        }

        SerializedObject so = new SerializedObject(wm);
        SetInts(so.FindProperty("normalCountOverrides"), Normal);
        SetInts(so.FindProperty("strongCountOverrides"), Strong);

        SerializedProperty rules = so.FindProperty("specialRules");
        int applied = 0;
        for (int i = 0; i < rules.arraySize; i++)
        {
            SerializedProperty rule = rules.GetArrayElementAtIndex(i);
            string label = rule.FindPropertyRelative("label").stringValue;

            int[] table = null;
            if (label == "Charger") table = Charger;
            else if (label == "Exploder") table = Exploder;
            else if (label == "Shooter") table = Shooter;
            if (table == null) continue;

            SetInts(rule.FindPropertyRelative("overrideCounts"), table);
            rule.FindPropertyRelative("repeatCycleAfterOverrides").boolValue = true;
            applied++;
        }

        so.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(wm.gameObject.scene);

        Debug.Log("[LevelCurve] Đã điền bảng wave 1-15 (quái thường, quái mạnh, " + applied +
                  "/3 mob đặc biệt). Nhớ lưu scene (Ctrl+S).");
        if (applied < 3)
            Debug.LogWarning("[LevelCurve] Không thấy đủ rule tên Charger / Exploder / Shooter trong Special Rules. " +
                             "Kiểm tra lại ô Label của từng rule.");
    }

    private static void SetInts(SerializedProperty prop, int[] values)
    {
        prop.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            prop.GetArrayElementAtIndex(i).intValue = values[i];
    }
}
