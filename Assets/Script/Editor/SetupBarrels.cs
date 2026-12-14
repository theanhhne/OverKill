using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Menu: OverKill > Setup Barrels / Remove Barrels
/// - Lấy sprite thùng phi có sẵn trong tileset "Zombie Apocalypse Tileset Reference 1".
/// - Tạo prefab Assets/Prefaps/Explosive Barrel.prefab (nếu chưa có).
/// - Thêm object Barrels (BarrelSpawner) vào scene đang mở và gán prefab.
/// Chạy lại nhiều lần cũng được. Muốn đổi hình: đổi Sprite trong prefab Explosive Barrel.
public static class SetupBarrels
{
    private const string TilesetPath = "Assets/Sprites/Zombie Apocalypse Tileset Reference 1.png";
    // Thùng đỏ gỉ. Thùng xám trắng là "Zombie Apocalypse Tileset Reference_234".
    private const string SpriteName = "Zombie Apocalypse Tileset Reference_267";
    private const string PrefabPath = "Assets/Prefaps/Explosive Barrel.prefab";

    [MenuItem("OverKill/Setup Barrels")]
    public static void Apply()
    {
        Sprite sprite = FindSprite();
        ExplosiveBarrel prefab = EnsurePrefab(sprite);

        BarrelSpawner spawner = Object.FindFirstObjectByType<BarrelSpawner>();
        if (spawner == null)
        {
            GameObject go = new GameObject("Barrels", typeof(BarrelSpawner));
            Undo.RegisterCreatedObjectUndo(go, "Create Barrels");
            spawner = go.GetComponent<BarrelSpawner>();
        }

        SerializedObject so = new SerializedObject(spawner);
        so.FindProperty("_barrelPrefab").objectReferenceValue = prefab;
        so.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(spawner.gameObject.scene);
        Selection.activeGameObject = spawner.gameObject;

        Debug.Log("[Barrel] Xong: prefab '" + PrefabPath + "' đã gán vào Barrels. Nhớ lưu scene (Ctrl+S).");
    }

    private static Sprite FindSprite()
    {
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(TilesetPath))
        {
            if (o is Sprite s && s.name == SpriteName) return s;
        }

        Debug.LogWarning("[Barrel] Không thấy sprite '" + SpriteName + "' trong " + TilesetPath +
                         ". Thùng sẽ dùng hình tròn tạm, bạn kéo sprite vào prefab sau.");
        return null;
    }

    private static ExplosiveBarrel EnsurePrefab(Sprite sprite)
    {
        ExplosiveBarrel existing = AssetDatabase.LoadAssetAtPath<ExplosiveBarrel>(PrefabPath);
        if (existing != null)
        {
            // Prefab có từ lần chạy trước: chỉ thay sprite nếu đang trống hoặc là hình cũ tự vẽ.
            SerializedObject eso = new SerializedObject(existing);
            SerializedProperty sp = eso.FindProperty("_sprite");
            Object cur = sp.objectReferenceValue;
            bool oldDrawn = cur != null && AssetDatabase.GetAssetPath(cur) == "Assets/Sprites/Barrel.png";
            if (sprite != null && (cur == null || oldDrawn))
            {
                sp.objectReferenceValue = sprite;
                eso.ApplyModifiedProperties();
                EditorUtility.SetDirty(existing);
                AssetDatabase.SaveAssets();
            }
            return existing;
        }

        GameObject go = new GameObject("Explosive Barrel");
        int wall = LayerMask.NameToLayer("Wall");
        if (wall >= 0) go.layer = wall;

        go.AddComponent<SpriteRenderer>();
        Rigidbody2D rb = go.AddComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Static;
        go.AddComponent<CircleCollider2D>();
        ExplosiveBarrel barrel = go.AddComponent<ExplosiveBarrel>();

        SerializedObject so = new SerializedObject(barrel);
        so.FindProperty("_sprite").objectReferenceValue = sprite;
        so.ApplyModifiedProperties();

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
        Object.DestroyImmediate(go);
        return saved.GetComponent<ExplosiveBarrel>();
    }

    [MenuItem("OverKill/Remove Barrels")]
    public static void Remove()
    {
        int removed = 0;
        foreach (BarrelSpawner s in Object.FindObjectsByType<BarrelSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.DestroyObjectImmediate(s.gameObject);
            removed++;
        }

        if (removed > 0) EditorSceneManager.MarkAllScenesDirty();

        Debug.Log("[Barrel] Đã xoá " + removed + " Barrels. Prefab vẫn giữ lại. Nhớ lưu scene (Ctrl+S).");
    }
}
