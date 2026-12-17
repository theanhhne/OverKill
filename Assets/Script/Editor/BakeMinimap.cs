using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Menu: OverKill > Bake Minimap
/// Chụp toàn bộ đấu trường (đúng vùng ArenaBounds) trong scene Game thành một ảnh tĩnh
/// để Minimap dùng làm nền. Chạy lại mỗi khi sửa map (tilemap, nền, xe, cây...).
/// Player và các object sinh lúc chạy game (quái, thùng nổ, vùng nguy hiểm) không bị chụp vào.
public static class BakeMinimap
{
    public const string OutputPath = "Assets/Sprites/Minimap/minimap_bake.png";

    // Số pixel cho mỗi đơn vị world. Đấu trường 21.6 x 32.4 => ảnh khoảng 432 x 648.
    private const int PixelsPerUnit = 20;

    // Các object động / không thuộc map, tạm tắt khi chụp (theo tên object gốc trong scene).
    private static readonly string[] HiddenRootNames = { "Player", "Barrels", "HazardZones", "Canvas", "EventSystem" };

    [MenuItem("OverKill/Bake Minimap")]
    public static void Bake()
    {
        ArenaBounds bounds = Object.FindFirstObjectByType<ArenaBounds>();
        if (bounds == null)
        {
            Debug.LogError("[Minimap] Không thấy ArenaBounds trong scene đang mở. Hãy mở scene Game rồi chạy lại.");
            return;
        }

        Vector2 min = bounds.Min;
        Vector2 max = bounds.Max;
        Vector2 size = max - min;
        if (size.x <= 0f || size.y <= 0f)
        {
            Debug.LogError("[Minimap] ArenaBounds có kích thước không hợp lệ.");
            return;
        }

        int width = Mathf.Max(16, Mathf.RoundToInt(size.x * PixelsPerUnit));
        int height = Mathf.Max(16, Mathf.RoundToInt(size.y * PixelsPerUnit));

        // Tạm tắt những thứ không thuộc map.
        List<GameObject> hidden = new List<GameObject>();
        foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (!root.activeSelf) continue;
            bool hide = root.CompareTag("Player");
            foreach (string n in HiddenRootNames)
                if (root.name == n) hide = true;
            if (root.GetComponentInChildren<Canvas>(true) != null) hide = true;

            if (hide)
            {
                root.SetActive(false);
                hidden.Add(root);
            }
        }

        GameObject camGo = new GameObject("TempMinimapBakeCamera") { hideFlags = HideFlags.HideAndDontSave };
        RenderTexture rt = null;
        Texture2D tex = null;

        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = size.y * 0.5f;
            cam.aspect = size.x / size.y;
            Vector2 centre = (min + max) * 0.5f;
            cam.transform.position = new Vector3(centre.x, centre.y, -10f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.07f, 0.06f, 1f);
            cam.cullingMask = ~(1 << LayerMask.NameToLayer("UI"));
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 100f;

            rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;

            cam.targetTexture = null;

            string dir = Path.GetDirectoryName(OutputPath);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(OutputPath, tex.EncodeToPNG());
        }
        finally
        {
            foreach (GameObject go in hidden)
                if (go != null) go.SetActive(true);

            if (rt != null) Object.DestroyImmediate(rt);
            if (tex != null) Object.DestroyImmediate(tex);
            Object.DestroyImmediate(camGo);
        }

        AssetDatabase.ImportAsset(OutputPath, ImportAssetOptions.ForceUpdate);

        TextureImporter imp = (TextureImporter)AssetImporter.GetAtPath(OutputPath);
        if (imp != null)
        {
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Bilinear;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.maxTextureSize = 2048;
            imp.SaveAndReimport();
        }

        Debug.Log($"[Minimap] Đã chụp map {width}x{height} px vào {OutputPath}. " +
                  "Chạy 'Tools/UI/Build Minimap' nếu chưa dựng khung minimap.");
    }
}
