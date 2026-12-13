using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Menu: OverKill > Setup Airdrop
/// Tạo object AirdropManager trong scene đang mở (nếu chưa có) và gán sẵn 7 prefab
/// "Weapon_* Collectable" cùng trọng số. Chạy lại bao nhiêu lần cũng được.
public static class SetupAirdrop
{
    private const string PrefabDir = "Assets/Prefaps";
    private const string FontPath = "Assets/Fonts/PressStart2P-Regular SDF.asset";

    // tên súng + trọng số cùng thứ tự (nhỏ = hiếm)
    private static readonly string[] WeaponNames = { "SMG", "Shotgun", "Laser", "Flamethrower", "Toxic", "Rocket", "Railgun" };
    private static readonly float[] WeaponWeights = { 1f, 1f, 1f, 1f, 1f, 0.6f, 0.5f };

    [MenuItem("OverKill/Setup Airdrop")]
    public static void Setup()
    {
        AirdropManager manager = Object.FindFirstObjectByType<AirdropManager>();
        if (manager == null)
        {
            GameObject go = new GameObject("AirdropManager");
            Undo.RegisterCreatedObjectUndo(go, "Create AirdropManager");
            manager = go.AddComponent<AirdropManager>();
        }

        SerializedObject so = new SerializedObject(manager);
        SerializedProperty prefabs = so.FindProperty("_weaponPrefabs");
        SerializedProperty weights = so.FindProperty("_weights");

        prefabs.ClearArray();
        weights.ClearArray();

        int added = 0;
        for (int i = 0; i < WeaponNames.Length; i++)
        {
            string name = WeaponNames[i];
            string path = $"{PrefabDir}/Weapon_{name} Collectable.prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning("[Airdrop] Không thấy prefab: " + path + " (chạy OverKill > Create Weapon Presets trước)");
                continue;
            }

            prefabs.InsertArrayElementAtIndex(added);
            prefabs.GetArrayElementAtIndex(added).objectReferenceValue = prefab;
            weights.InsertArrayElementAtIndex(added);
            weights.GetArrayElementAtIndex(added).floatValue = WeaponWeights[i];
            added++;
        }

        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font != null) so.FindProperty("_font").objectReferenceValue = font;

        so.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
        Selection.activeGameObject = manager.gameObject;

        Debug.Log("[Airdrop] Đã gán " + added + " súng vào AirdropManager. Nhớ lưu scene (Ctrl+S).");
    }
}
