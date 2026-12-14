using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Menu: OverKill > Setup Hazard Zones / Remove Hazard Zones
/// Thêm object HazardZones (HazardZoneManager) vào scene đang mở. Chạy lại nhiều lần cũng được.
public static class SetupHazardZones
{
    [MenuItem("OverKill/Setup Hazard Zones")]
    public static void Apply()
    {
        HazardZoneManager existing = Object.FindFirstObjectByType<HazardZoneManager>();
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            Debug.Log("[Hazard] HazardZones đã có sẵn trong scene, không tạo lại.");
            return;
        }

        GameObject go = new GameObject("HazardZones", typeof(HazardZoneManager));
        Undo.RegisterCreatedObjectUndo(go, "Create HazardZones");
        EditorSceneManager.MarkSceneDirty(go.scene);
        Selection.activeGameObject = go;

        Debug.Log("[Hazard] Đã tạo HazardZones. Chỉnh thông số trên Inspector. Nhớ lưu scene (Ctrl+S).");
    }

    [MenuItem("OverKill/Remove Hazard Zones")]
    public static void Remove()
    {
        int removed = 0;
        foreach (HazardZoneManager m in Object.FindObjectsByType<HazardZoneManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.DestroyObjectImmediate(m.gameObject);
            removed++;
        }

        if (removed > 0)
        {
            EditorSceneManager.MarkAllScenesDirty();
        }

        Debug.Log("[Hazard] Đã xoá " + removed + " HazardZones. Nhớ lưu scene (Ctrl+S).");
    }
}
