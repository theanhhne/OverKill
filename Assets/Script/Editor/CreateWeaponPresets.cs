using System;
using UnityEditor;
using UnityEngine;

/// Menu: OverKill > Create Weapon Presets
/// Tạo sẵn các WeaponData (Assets/Weapons/Data) và prefab collectable tương ứng
/// (Assets/Prefaps/Weapon_<Tên> Collectable.prefab) dựa trên Collectable.prefab.
/// Chỉ cấu hình asset MỚI tạo, chạy lại sẽ không ghi đè số bạn đã chỉnh.
public static class CreateWeaponPresets
{
    private const string DataDir = "Assets/Weapons/Data";
    private const string PrefabDir = "Assets/Prefaps";
    private const string IconDir = "Assets/2D_sci-fi_weapon/Sprites";
    private const string OwnIconDir = "Assets/Sprites/Weapons";
    private const string BasePrefab = "Assets/Prefaps/Collectable.prefab";

    [MenuItem("OverKill/Create Weapon Presets")]
    public static void Run()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Weapons")) AssetDatabase.CreateFolder("Assets", "Weapons");
        if (!AssetDatabase.IsValidFolder(DataDir)) AssetDatabase.CreateFolder("Assets/Weapons", "Data");

        ImportSprites();

        Make("Laser", 20, "blue/laser_blue.png", w => {
            w.fireMode = WeaponFireMode.Beam; w.color = new Color(0.2f, 0.9f, 1f);
            w.damage = 4f; w.timeBetweenShots = 0.1f; w.ammoPerShot = 0; w.duration = 10f;
            w.beamRange = 12f; w.beamWidth = 0.12f; w.pierceCount = 99; w.knockback = 0.5f;
        });
        Make("Shotgun", 12, "orange/gun_orange.png", w => {
            w.color = new Color(1f, 0.8f, 0.2f);
            w.damage = 6f; w.timeBetweenShots = 0.7f; w.ammoPerShot = 3; w.duration = 20f;
            w.pellets = 6; w.spreadAngle = 10f; w.jitterAngle = 3f;
            w.bulletSpeed = 14f; w.bulletLifetime = 0.35f; w.knockback = 5f;
            w.shakeDuration = 0.08f; w.shakeMagnitude = 0.12f;
        });
        Make("SMG", 30, "green/machine_gun_green.png", w => {
            w.color = new Color(1f, 1f, 0.5f);
            w.damage = 5f; w.timeBetweenShots = 0.09f; w.ammoPerShot = 1; w.duration = 15f;
            w.jitterAngle = 5f; w.bulletSpeed = 15f; w.knockback = 1f;
        });
        Make("Flamethrower", 0, "orange/flamethrower_orange.png", w => {
            w.color = new Color(1f, 0.45f, 0.1f);
            w.damage = 2f; w.timeBetweenShots = 0.07f; w.ammoPerShot = 0; w.duration = 8f;
            w.jitterAngle = 12f; w.bulletSpeed = 7f; w.bulletLifetime = 0.45f; w.pierceCount = 99; w.knockback = 0.3f;
            w.hitSparks = false; w.trail = true;
            w.dotDamagePerSecond = 6f; w.dotDuration = 3f; w.dotTickInterval = 0.5f;
            w.hitEffectPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefaps/Hit_Fire.prefab");
        });
        Make("Rocket", 15, "red/rocket _launcher_red.png", w => {
            w.fireMode = WeaponFireMode.Rocket; w.color = new Color(1f, 0.3f, 0.3f);
            w.bulletPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefaps/Rocket Projectile.prefab");
            w.damage = 25f; w.timeBetweenShots = 1.0f; w.ammoPerShot = 5; w.duration = 20f;
            w.bulletSpeed = 9f; w.explosionRadius = 2f; w.rocketSize = 1f; w.knockback = 6f;
            w.shakeDuration = 0.2f; w.shakeMagnitude = 0.25f;
        });
        Make("Railgun", 12, "purple/laser_purple.png", w => {
            w.fireMode = WeaponFireMode.Beam; w.color = new Color(0.8f, 0.5f, 1f);
            w.damage = 40f; w.timeBetweenShots = 1.1f; w.ammoPerShot = 4; w.duration = 20f;
            w.beamRange = 20f; w.beamWidth = 0.16f; w.beamLinger = 0.3f; w.heavyBeam = true; w.pierceCount = 99; w.knockback = 6f;
            w.shakeDuration = 0.15f; w.shakeMagnitude = 0.2f;
        });
        Make("Toxic", 20, "green/blaster_green.png", w => {
            w.color = new Color(0.4f, 1f, 0.3f);
            w.damage = 6f; w.timeBetweenShots = 0.4f; w.ammoPerShot = 2; w.duration = 20f;
            w.bulletSpeed = 9f; w.knockback = 1f; w.trail = true;
            w.dotDamagePerSecond = 8f; w.dotDuration = 4f; w.dotTickInterval = 0.5f;
            w.hitEffectPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefaps/Hit_Toxic.prefab");
        });

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[OverKill] Đã tạo weapon presets. Kéo các prefab 'Weapon_* Collectable' vào CollectableSpawner._collectablePrefabs + _weights.");
    }

    private static void Make(string name, int bonusAmmo, string icon, Action<WeaponData> configure)
    {
        string assetPath = $"{DataDir}/{name}.asset";
        WeaponData data = AssetDatabase.LoadAssetAtPath<WeaponData>(assetPath);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<WeaponData>();
            data.displayName = name;
            configure(data);
            AssetDatabase.CreateAsset(data, assetPath);
        }

        // Ưu tiên sprite riêng (Assets/Weapons/Sprites/<Tên>.png), không có thì dùng sprite sci-fi
        Sprite own = AssetDatabase.LoadAssetAtPath<Sprite>($"{OwnIconDir}/{name}.png");
        Sprite wanted = own != null ? own : AssetDatabase.LoadAssetAtPath<Sprite>($"{IconDir}/{icon}");
        if (wanted != null && data.pickupIcon != wanted)
        {
            data.pickupIcon = wanted;
            EditorUtility.SetDirty(data);
        }

        string prefabPath = $"{PrefabDir}/Weapon_{name} Collectable.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
        {
            EnsureIcon(prefabPath, data);
            return;
        }

        GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefab);
        if (src == null) { Debug.LogError("Không thấy " + BasePrefab); return; }

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
        WeaponCollectableBehaviour b = inst.AddComponent<WeaponCollectableBehaviour>();
        SerializedObject so = new SerializedObject(b);
        so.FindProperty("_weapon").objectReferenceValue = data;
        so.FindProperty("_bonusAmmo").intValue = bonusAmmo;
        so.ApplyModifiedPropertiesWithoutUndo();

        SpriteRenderer sr = inst.GetComponentInChildren<SpriteRenderer>();
        if (sr != null) sr.color = data.color;

        PrefabUtility.SaveAsPrefabAsset(inst, prefabPath);
        UnityEngine.Object.DestroyImmediate(inst);

        EnsureIcon(prefabPath, data);
    }

    // Pixel art: Sprite, Point filter, không nén, 32 pixel = 1 unit
    private static void ImportSprites()
    {
        if (!AssetDatabase.IsValidFolder(OwnIconDir)) return;

        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { OwnIconDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) continue;

            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = 32;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.SaveAndReimport();
        }
    }

    // Gán icon vào SpriteRenderer có sẵn của prefab (object "Graphic") để thấy ngay trong Scene view.
    // Chỉ tạo object "Icon" mới nếu prefab không có SpriteRenderer nào. Không đè hình riêng của bạn.
    private static void EnsureIcon(string prefabPath, WeaponData data)
    {
        if (data.pickupIcon == null) return;

        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            SpriteRenderer sr = root.GetComponentInChildren<SpriteRenderer>();

            if (sr == null)
            {
                GameObject icon = new GameObject("Icon");
                icon.transform.SetParent(root.transform, false);
                sr = icon.AddComponent<SpriteRenderer>();
                sr.sortingOrder = 5;
            }
            else if (sr.sprite != null && sr.gameObject.name != "Icon" && !IsOurIcon(sr.sprite))
            {
                return; // đã có hình khác do bạn tự gán
            }

            sr.sprite = data.pickupIcon;
            sr.color = Color.white;

            Vector2 size = sr.sprite.bounds.size;
            float longest = Mathf.Max(size.x, size.y);
            if (longest > 0f) sr.transform.localScale = Vector3.one * (1f / longest);

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static bool IsOurIcon(Sprite sprite)
    {
        string path = AssetDatabase.GetAssetPath(sprite);
        return path.StartsWith(OwnIconDir) || path.StartsWith(IconDir);
    }
}