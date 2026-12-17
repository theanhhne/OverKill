using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using static UIBuildKit;

/// Menu: Tools/UI/Build Minimap  /  Tools/UI/Remove Minimap
/// Dựng khung minimap vuông ở góc dưới bên phải Canvas HUD của scene đang mở (scene Game) và nối mọi field
/// của script Minimap. Nếu chưa có ảnh map thì tự chạy OverKill > Bake Minimap trước.
/// Chạy lại sẽ xoá khung cũ và dựng lại. Nhớ lưu scene (Ctrl+S) sau khi dựng.
public static class BuildMinimap
{
    private const string ObjectName = "Minimap";

    // Cạnh vùng map vuông (pixel theo Canvas Scaler 1920x1080).
    private const float MapSize = 180f;
    private const float Padding = 10f;
    private const float Margin = 24f;

    [MenuItem("Tools/UI/Build Minimap")]
    public static void Build()
    {
        Canvas canvas = FindHudCanvas();
        if (canvas == null)
        {
            Debug.LogError("[Minimap] Không thấy Canvas HUD trong scene đang mở. Hãy mở scene Game rồi chạy lại.");
            return;
        }

        // Ảnh nền map
        Sprite mapSprite = AssetDatabase.LoadAssetAtPath<Sprite>(BakeMinimap.OutputPath);
        if (mapSprite == null)
        {
            BakeMinimap.Bake();
            mapSprite = AssetDatabase.LoadAssetAtPath<Sprite>(BakeMinimap.OutputPath);
        }
        if (mapSprite == null)
        {
            Debug.LogError("[Minimap] Không tạo được ảnh map. Xem lỗi của Bake Minimap ở trên.");
            return;
        }

        // Khung viền dùng chung sprite panel với các popup khác.
        string panelPath = X4 + "ui_panel.png";
        FixImport(panelPath);
        EnsureBorder(panelPath, 8f);
        List<string> missing = new List<string>();
        Sprite panelSprite = Load(panelPath, missing);

        // Xoá bản cũ (chạy lại để dựng lại).
        RemoveExisting();

        // Gốc: neo góc dưới bên phải.
        GameObject rootGo = new GameObject(ObjectName, typeof(RectTransform), typeof(CanvasGroup), typeof(Minimap));
        Undo.RegisterCreatedObjectUndo(rootGo, "Build Minimap");
        rootGo.layer = canvas.gameObject.layer;
        rootGo.transform.SetParent(canvas.transform, false);

        RectTransform root = rootGo.GetComponent<RectTransform>();
        root.anchorMin = root.anchorMax = new Vector2(1f, 0f);
        root.pivot = new Vector2(1f, 0f);
        root.anchoredPosition = new Vector2(-Margin, Margin);
        root.sizeDelta = new Vector2(MapSize + Padding * 2f, MapSize + Padding * 2f);

        CanvasGroup group = rootGo.GetComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;

        // Khung viền
        RectTransform frame = Child("Frame", root);
        Fill(frame, 0f);
        Image frameImg = AddImage(frame, panelSprite, Color.white, true);
        if (panelSprite == null) frameImg.color = new Color(0.16f, 0.11f, 0.09f, 0.9f);

        // Vùng map vuông: nền tối (phần ngoài đấu trường) + cắt mọi thứ tràn ra ngoài.
        RectTransform mapArea = Child("MapArea", root);
        Fill(mapArea, Padding);
        mapArea.gameObject.AddComponent<RectMask2D>();
        AddImage(mapArea, null, new Color(0.06f, 0.05f, 0.045f, 1f), false);

        // Ảnh map: Minimap tự đặt kích thước / vị trí mỗi frame theo chế độ.
        RectTransform mapImage = Child("MapImage", mapArea);
        mapImage.anchorMin = mapImage.anchorMax = new Vector2(0.5f, 0.5f);
        mapImage.pivot = new Vector2(0.5f, 0.5f);
        mapImage.sizeDelta = new Vector2(MapSize, MapSize);
        Image mapImg = AddImage(mapImage, mapSprite, Color.white, false);
        mapImg.preserveAspect = false;

        // Lớp biểu tượng phủ kín vùng map, gốc toạ độ ở giữa.
        RectTransform icons = Child("Icons", mapArea);
        Fill(icons, 0f);

        // Khung vùng camera: 4 cạnh mảnh.
        RectTransform view = Child("ViewFrame", icons);
        view.anchorMin = view.anchorMax = new Vector2(0.5f, 0.5f);
        view.pivot = new Vector2(0.5f, 0.5f);
        view.sizeDelta = new Vector2(60f, 34f);
        Color edgeColor = new Color(1f, 1f, 1f, 0.75f);
        Edge(view, "Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 2f), edgeColor);
        Edge(view, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 2f), edgeColor);
        Edge(view, "Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(2f, 0f), edgeColor);
        Edge(view, "Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(2f, 0f), edgeColor);

        // Mũi tên người chơi (sprite gán lúc chạy game).
        RectTransform player = Child("Player", icons);
        player.anchorMin = player.anchorMax = new Vector2(0.5f, 0.5f);
        player.pivot = new Vector2(0.5f, 0.5f);
        player.sizeDelta = new Vector2(16f, 16f);
        Image playerImg = AddImage(player, null, Color.white, false);

        Minimap minimap = rootGo.GetComponent<Minimap>();
        SerializedObject so = new SerializedObject(minimap);
        SetRef(so, "_mapArea", mapArea);
        SetRef(so, "_mapImage", mapImage);
        SetRef(so, "_iconLayer", icons);
        SetRef(so, "_playerIcon", playerImg);
        SetRef(so, "_viewFrame", view);
        SetRef(so, "_group", group);
        so.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(rootGo.scene);
        Selection.activeGameObject = rootGo;

        if (missing.Count > 0)
            Debug.LogWarning("[Minimap] Thiếu sprite khung: " + string.Join(", ", missing) + ". Đã dùng nền màu thay thế.");

        Debug.Log("[Minimap] Đã dựng minimap vuông ở góc dưới bên phải (phím M: theo người chơi / cả map / ẩn). Nhớ lưu scene (Ctrl+S).");
    }

    [MenuItem("Tools/UI/Remove Minimap")]
    public static void Remove()
    {
        int removed = RemoveExisting();
        if (removed > 0) EditorSceneManager.MarkAllScenesDirty();
        Debug.Log("[Minimap] Đã xoá " + removed + " minimap. Nhớ lưu scene (Ctrl+S).");
    }

    private static int RemoveExisting()
    {
        int removed = 0;
        foreach (Minimap m in Object.FindObjectsByType<Minimap>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.DestroyObjectImmediate(m.gameObject);
            removed++;
        }
        return removed;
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
        if (named != null && named.transform.parent == null && named.TryGetComponent(out Canvas byName))
            return byName;

        Canvas any = Object.FindFirstObjectByType<Canvas>();
        return any != null ? any.rootCanvas : null;
    }

    // ---------- Tiện ích dựng UI ----------

    private static RectTransform Child(string name, RectTransform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    private static void Fill(RectTransform r, float inset)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.pivot = new Vector2(0.5f, 0.5f);
        r.offsetMin = new Vector2(inset, inset);
        r.offsetMax = new Vector2(-inset, -inset);
    }

    private static void Edge(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 pivot, Vector2 size, Color color)
    {
        RectTransform e = Child(name, parent);
        e.anchorMin = anchorMin;
        e.anchorMax = anchorMax;
        e.pivot = pivot;
        e.anchoredPosition = Vector2.zero;
        e.sizeDelta = size;
        AddImage(e, null, color, false);
    }
}
