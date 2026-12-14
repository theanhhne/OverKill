using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// Menu: OverKill > Setup Dash Cooldown UI / Remove Dash Cooldown UI
/// Tạo thanh hồi chiêu dash dưới đáy màn hình trong scene đang mở. Chạy lại nhiều lần cũng được.
public static class SetupDashCooldownUI
{
    private const string ObjectName = "DashCooldown";

    [MenuItem("OverKill/Setup Dash Cooldown UI")]
    public static void Apply()
    {
        Canvas canvas = Object.FindFirstObjectByType<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("[Dash] Không thấy Canvas trong scene đang mở. Hãy mở scene Game rồi chạy lại.");
            return;
        }

        // Dùng Canvas gốc (không phải Canvas con) để thanh nằm cùng cấp với HUD.
        canvas = canvas.rootCanvas;

        Transform existing = canvas.transform.Find(ObjectName);
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            Debug.Log("[Dash] Thanh hồi chiêu đã có sẵn, không tạo lại.");
            return;
        }

        GameObject root = new GameObject(ObjectName, typeof(RectTransform), typeof(CanvasGroup), typeof(DashCooldownUI));
        Undo.RegisterCreatedObjectUndo(root, "Create Dash Cooldown UI");
        root.layer = canvas.gameObject.layer;
        root.transform.SetParent(canvas.transform, false);

        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = new Vector2(0.5f, 0f);
        rootRect.anchorMax = new Vector2(0.5f, 0f);
        rootRect.pivot = new Vector2(0.5f, 0f);
        rootRect.anchoredPosition = new Vector2(0f, 48f);
        rootRect.sizeDelta = new Vector2(240f, 16f);

        // Nền tối
        RectTransform bg = NewChild("Background", rootRect);
        Stretch(bg);
        Image bgImage = bg.gameObject.AddComponent<Image>();
        bgImage.color = new Color(0f, 0f, 0f, 0.55f);
        bgImage.raycastTarget = false;

        // Phần lấp đầy: đổi anchorMax.x theo tiến độ hồi chiêu
        RectTransform fill = NewChild("Fill", rootRect);
        fill.anchorMin = new Vector2(0f, 0f);
        fill.anchorMax = new Vector2(1f, 1f);
        fill.offsetMin = new Vector2(3f, 3f);
        fill.offsetMax = new Vector2(-3f, -3f);
        Image fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.color = new Color(0.55f, 0.9f, 1f, 1f);
        fillImage.raycastTarget = false;

        DashCooldownUI ui = root.GetComponent<DashCooldownUI>();
        SerializedObject so = new SerializedObject(ui);
        so.FindProperty("_fill").objectReferenceValue = fill;
        so.FindProperty("_fillImage").objectReferenceValue = fillImage;
        so.FindProperty("_group").objectReferenceValue = root.GetComponent<CanvasGroup>();
        so.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        Debug.Log("[Dash] Đã tạo thanh hồi chiêu dash dưới đáy màn hình. Có thể kéo để đổi vị trí. Nhớ lưu scene (Ctrl+S).");
    }

    [MenuItem("OverKill/Remove Dash Cooldown UI")]
    public static void Remove()
    {
        int removed = 0;
        foreach (DashCooldownUI ui in Object.FindObjectsByType<DashCooldownUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.DestroyObjectImmediate(ui.gameObject);
            removed++;
        }

        if (removed > 0)
        {
            EditorSceneManager.MarkAllScenesDirty();
        }

        Debug.Log("[Dash] Đã xoá " + removed + " thanh hồi chiêu dash. Nhớ lưu scene (Ctrl+S).");
    }

    private static RectTransform NewChild(string name, RectTransform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    private static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
    }
}
