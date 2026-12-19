using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static UIBuildKit;

/// Menu: Tools/Perks/Create Default Perks
/// Tạo 14 thẻ perk mặc định trong Assets/Perks/ và kho Assets/Perks/PerkDatabase.asset.
/// Thẻ nào đã có file thì GIỮ NGUYÊN (không ghi đè chỉnh sửa tay), chỉ tạo những thẻ còn thiếu.
/// Sau đó kho được cập nhật để chứa mọi PerkDefinition trong thư mục Assets/Perks.
public static class CreateDefaultPerks
{
    private const string Folder = "Assets/Perks";
    private const string DatabasePath = Folder + "/PerkDatabase.asset";

    private struct Spec
    {
        public string file, id, name, desc, icon;
        public PerkRarity rarity;
        public int maxLevel;
        public PerkEffect effect;
        public float value;

        public Spec(string file, string id, string name, string desc, string icon,
                    PerkRarity rarity, int maxLevel, PerkEffect effect, float value)
        {
            this.file = file; this.id = id; this.name = name; this.desc = desc; this.icon = icon;
            this.rarity = rarity; this.maxLevel = maxLevel; this.effect = effect; this.value = value;
        }
    }

    // {value} = giá trị mỗi cấp, {total} = tổng sau khi chọn (xem PerkDefinition.DescriptionFor).
    private static readonly Spec[] Specs =
    {
        // ----- Common -----
        new Spec("Perk_DamageUp",   "damage_up",   "DAMAGE UP",    "+{value}% damage\n(total +{total}%)",
                 "icon_up_damage",    PerkRarity.Common, 5, PerkEffect.DamagePercent,       15f),
        new Spec("Perk_FireRate",   "fire_rate",   "RAPID FIRE",   "+{value}% fire rate\n(total +{total}%)",
                 "icon_up_firerate",  PerkRarity.Common, 5, PerkEffect.FireRatePercent,     12f),
        new Spec("Perk_Swift",      "swift",       "SWIFT",        "+{value}% move speed\n(total +{total}%)",
                 "icon_up_speed",     PerkRarity.Common, 3, PerkEffect.MoveSpeedPercent,    10f),
        new Spec("Perk_Vitality",   "vitality",    "VITALITY",     "+{value} max HP\nand heal {value} HP",
                 "icon_up_health",    PerkRarity.Common, 5, PerkEffect.MaxHealth,           20f),
        new Spec("Perk_BigMag",     "big_mag",     "BIG MAG",      "+{value} max ammo\nand full reload",
                 "icon_up_ammo",      PerkRarity.Common, 3, PerkEffect.MaxAmmo,             20f),
        new Spec("Perk_QuickDash",  "quick_dash",  "QUICK DASH",   "-{value}% dash cooldown\n(total -{total}%)",
                 "icon_up_speed",     PerkRarity.Common, 3, PerkEffect.DashCooldownPercent, 20f),
        new Spec("Perk_Magnet",     "magnet",      "MAGNET",       "+{value} coin pickup range",
                 "icon_up_magnet",    PerkRarity.Common, 3, PerkEffect.MagnetRadius,        1.5f),

        // ----- Rare -----
        new Spec("Perk_Piercing",   "piercing",    "PIERCING",     "Bullets pass through\n+{value} more enemy",
                 "bullet",            PerkRarity.Rare,   3, PerkEffect.Pierce,              1f),
        new Spec("Perk_Multishot",  "multishot",   "MULTISHOT",    "+{value} bullet per shot",
                 "icon_up_multishot", PerkRarity.Rare,   2, PerkEffect.ExtraProjectile,     1f),
        new Spec("Perk_Critical",   "critical",    "CRITICAL",     "+{value}% chance to deal\nx2 damage",
                 "icon_star",         PerkRarity.Rare,   3, PerkEffect.CritChance,          10f),
        new Spec("Perk_Lifesteal",  "lifesteal",   "LIFESTEAL",    "Heal {value} HP\nper kill",
                 "heart",             PerkRarity.Rare,   3, PerkEffect.LifestealOnKill,     1f),

        // ----- Epic -----
        new Spec("Perk_CorpseBlast","corpse_blast","CORPSE BLAST", "Enemies explode on death\nfor {value} damage",
                 "icon_skull",        PerkRarity.Epic,   1, PerkEffect.CorpseExplosion,     25f),
        new Spec("Perk_Ricochet",   "ricochet",    "RICOCHET",     "Bullets bounce to\n{value} nearby enemy",
                 "crosshair",         PerkRarity.Epic,   1, PerkEffect.Ricochet,            1f),
        new Spec("Perk_SecondWind", "second_wind", "SECOND WIND",  "Revive once\nwith {value}% HP",
                 "icon_up_shield",    PerkRarity.Epic,   1, PerkEffect.SecondWind,          50f),
    };

    [MenuItem("Tools/Perks/Create Default Perks")]
    public static void Create()
    {
        if (!Directory.Exists(Folder)) Directory.CreateDirectory(Folder);
        AssetDatabase.Refresh();

        int created = 0, kept = 0;
        List<string> missing = new List<string>();

        foreach (Spec s in Specs)
        {
            string path = Folder + "/" + s.file + ".asset";
            if (AssetDatabase.LoadAssetAtPath<PerkDefinition>(path) != null)
            {
                kept++;
                continue;
            }

            string iconPath = X4 + s.icon + ".png";
            FixImport(iconPath);

            PerkDefinition p = ScriptableObject.CreateInstance<PerkDefinition>();
            p.id = s.id;
            p.displayName = s.name;
            p.description = s.desc;
            p.icon = Load(iconPath, missing);
            p.rarity = s.rarity;
            p.maxLevel = s.maxLevel;
            p.weight = 1f;
            p.effect = s.effect;
            p.valuePerLevel = s.value;

            AssetDatabase.CreateAsset(p, path);
            created++;
        }

        // Kho thẻ: gom mọi PerkDefinition trong thư mục (cả thẻ bạn tự tạo thêm).
        PerkDatabase db = AssetDatabase.LoadAssetAtPath<PerkDatabase>(DatabasePath);
        if (db == null)
        {
            db = ScriptableObject.CreateInstance<PerkDatabase>();
            AssetDatabase.CreateAsset(db, DatabasePath);
        }

        List<PerkDefinition> all = new List<PerkDefinition>();
        foreach (string guid in AssetDatabase.FindAssets("t:PerkDefinition", new[] { Folder }))
        {
            PerkDefinition p = AssetDatabase.LoadAssetAtPath<PerkDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (p != null) all.Add(p);
        }
        all.Sort((a, b) => a.rarity != b.rarity ? a.rarity.CompareTo(b.rarity) : string.CompareOrdinal(a.name, b.name));

        db.perks = all;
        EditorUtility.SetDirty(db);
        AssetDatabase.SaveAssets();

        Selection.activeObject = db;
        EditorGUIUtility.PingObject(db);

        if (missing.Count > 0)
            Debug.LogWarning("[Perks] Thiếu icon: " + string.Join(", ", missing) + ". Hãy gán icon bằng tay cho các thẻ đó.");

        Debug.Log($"[Perks] Tạo mới {created} thẻ, giữ nguyên {kept} thẻ đã có. PerkDatabase hiện có {all.Count} thẻ ({DatabasePath}).");
    }

    // ------------------------------------------------------------------ đặt vào scene

    /// Menu: Tools/Perks/Setup Perk Manager
    /// Trong scene đang mở (scene Game): tạo object "PerkManager", gán PerkDatabase, nối với màn chọn PerkChoice.
    /// Nếu scene chưa có PerkChoice thì tự kéo PerkChoice.prefab vào Canvas HUD (cuối danh sách, để tắt).
    [MenuItem("Tools/Perks/Setup Perk Manager")]
    public static void SetupScene()
    {
        PerkDatabase db = AssetDatabase.LoadAssetAtPath<PerkDatabase>(DatabasePath);
        if (db == null)
        {
            Create();
            db = AssetDatabase.LoadAssetAtPath<PerkDatabase>(DatabasePath);
        }

        // 1) Prefab màn chọn phải có PerkChoiceUI (prefab dựng từ bản tool cũ thì chưa có).
        GameObject choicePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BuildPerkChoicePrefab.ChoicePath);
        if (choicePrefab == null)
        {
            BuildPerkChoicePrefab.Build();
            choicePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BuildPerkChoicePrefab.ChoicePath);
        }
        if (choicePrefab != null && choicePrefab.GetComponent<PerkChoiceUI>() == null)
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(BuildPerkChoicePrefab.ChoicePath);
            contents.AddComponent<PerkChoiceUI>();
            PrefabUtility.SaveAsPrefabAsset(contents, BuildPerkChoicePrefab.ChoicePath);
            PrefabUtility.UnloadPrefabContents(contents);
            Debug.Log("[Perks] Đã thêm PerkChoiceUI vào " + BuildPerkChoicePrefab.ChoicePath);
        }

        // 2) Màn chọn trong scene
        PerkChoiceUI ui = Object.FindFirstObjectByType<PerkChoiceUI>(FindObjectsInactive.Include);
        if (ui == null && choicePrefab != null)
        {
            Canvas canvas = FindHudCanvas();
            if (canvas == null)
            {
                Debug.LogError("[Perks] Không thấy Canvas HUD trong scene. Hãy mở scene Game rồi chạy lại.");
                return;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(choicePrefab, canvas.transform);
            Undo.RegisterCreatedObjectUndo(instance, "Add PerkChoice");
            instance.transform.SetAsLastSibling();
            ui = instance.GetComponent<PerkChoiceUI>();
            Debug.Log("[Perks] Đã thêm PerkChoice vào " + canvas.name + " (cuối danh sách).");
        }
        if (ui != null) ui.gameObject.SetActive(false);   // để tắt; PerkManager tự bật khi hết wave

        // 3) PerkManager
        PerkManager manager = Object.FindFirstObjectByType<PerkManager>(FindObjectsInactive.Include);
        if (manager == null)
        {
            GameObject go = new GameObject("PerkManager");
            Undo.RegisterCreatedObjectUndo(go, "Add PerkManager");
            manager = go.AddComponent<PerkManager>();
        }

        SerializedObject so = new SerializedObject(manager);
        so.FindProperty("_database").objectReferenceValue = db;
        so.FindProperty("_ui").objectReferenceValue = ui;
        so.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
        Selection.activeGameObject = manager.gameObject;
        Debug.Log("[Perks] Đã đặt PerkManager vào scene. Nhớ lưu scene (Ctrl+S).");
    }

    /// Canvas HUD chính (chứa điểm số / đạn), không phải canvas phụ như canvas fade chuyển cảnh.
    private static Canvas FindHudCanvas()
    {
        Component hud = Object.FindFirstObjectByType<ScoreUI>();
        if (hud == null) hud = Object.FindFirstObjectByType<AmmoUI>();
        if (hud != null)
        {
            Canvas c = hud.GetComponentInParent<Canvas>(true);
            if (c != null) return c.rootCanvas;
        }

        GameObject named = GameObject.Find("Canvas");
        return named != null ? named.GetComponent<Canvas>() : null;
    }
}
