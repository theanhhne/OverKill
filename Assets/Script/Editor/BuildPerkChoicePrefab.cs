using System.Collections.Generic;
using System.IO;
using FMODUnity;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static UIBuildKit;

/// Menu: Tools/UI/Build Perk Choice Prefab
/// Tạo 2 prefab cho màn chọn nâng cấp giữa các wave:
///   Assets/Prefaps/UI/PerkCard.prefab    - 1 thẻ (sửa prefab này là cả 3 thẻ đổi theo)
///   Assets/Prefaps/UI/PerkChoice.prefab  - nền mờ + tiêu đề + 3 thẻ + nút Reroll + dòng hướng dẫn
/// Kéo PerkChoice.prefab vào Canvas HUD của scene Game (đặt cuối danh sách con để vẽ đè lên HUD).
/// Prefab lưu ở trạng thái đang bật để dễ xem; script hiển thị sẽ tự ẩn / hiện sau.
/// Chạy lại menu sẽ ghi đè 2 prefab (mọi chỉnh sửa tay trong prefab sẽ mất).
public static class BuildPerkChoicePrefab
{
    private const string Folder = "Assets/Prefaps/UI";
    public const string CardPath = Folder + "/PerkCard.prefab";
    public const string ChoicePath = Folder + "/PerkChoice.prefab";

    private const string ClickEventPath = "event:/UI/button_click";
    private const string EpicRevealEventPath = "event:/UI/NewBest";   // tạm dùng chung, có thể thay event riêng

    // Màu theo độ hiếm (dùng cho chữ tên thẻ, nhãn và viền sáng).
    public static readonly Color RareColor = new Color32(0x4F, 0xA3, 0xFF, 255);
    public static readonly Color EpicColor = new Color32(0xB9, 0x6B, 0xFF, 255);

    [MenuItem("Tools/UI/Build Perk Choice Prefab")]
    public static void Build()
    {
        if (!LoadFont())
        {
            EditorUtility.DisplayDialog("Perk Choice", "Không tìm thấy font: " + FontPath, "OK");
            return;
        }

        // Import đúng kiểu pixel art cho icon + 9-slice cho khung / nút
        foreach (string n in new[] { "icon_up_damage", "icon_coin" })
            FixImport(X4 + n + ".png");
        foreach (string n in new[] { "ui_panel", "ui_row", "ui_btn_dark", "ui_btn_dark_hover", "ui_btn_dark_pressed" })
        {
            FixImport(X4 + n + ".png");
            EnsureBorder(X4 + n + ".png", 8f);
        }

        List<string> missing = new List<string>();
        Sprite panel = Load(X4 + "ui_panel.png", missing);
        Sprite row = Load(X4 + "ui_row.png", missing);
        Sprite iconDamage = Load(X4 + "icon_up_damage.png", missing);
        Sprite coin = Load(X4 + "icon_coin.png", missing);
        Sprite btnDark = Load(X4 + "ui_btn_dark.png", missing);
        Sprite btnDarkHover = Load(X4 + "ui_btn_dark_hover.png", missing);
        Sprite btnDarkPressed = Load(X4 + "ui_btn_dark_pressed.png", missing);

        if (!Directory.Exists(Folder)) Directory.CreateDirectory(Folder);
        AssetDatabase.Refresh();

        // ---------- 1) Prefab thẻ ----------
        GameObject card = BuildCard(panel, row, iconDamage);
        GameObject cardPrefab = PrefabUtility.SaveAsPrefabAsset(card, CardPath);
        Object.DestroyImmediate(card);

        // ---------- 2) Prefab màn chọn (lồng 3 thẻ) ----------
        GameObject choice = BuildChoice(cardPrefab, coin, btnDark, btnDarkHover, btnDarkPressed);
        GameObject choicePrefab = PrefabUtility.SaveAsPrefabAsset(choice, ChoicePath);
        Object.DestroyImmediate(choice);

        AssetDatabase.SaveAssets();
        Selection.activeObject = choicePrefab;
        EditorGUIUtility.PingObject(choicePrefab);

        if (missing.Count > 0)
            Debug.LogWarning("[PerkChoice] Thiếu sprite: " + string.Join(", ", missing));

        Debug.Log("[PerkChoice] Đã tạo " + CardPath + " và " + ChoicePath +
                  ". Kéo PerkChoice vào Canvas HUD của scene Game (cuối danh sách con).");
    }

    // ------------------------------------------------------------------ thẻ

    private static GameObject BuildCard(Sprite panel, Sprite row, Sprite icon)
    {
        GameObject rootGo = new GameObject("PerkCard", typeof(RectTransform));
        rootGo.layer = LayerMask.NameToLayer("UI");
        RectTransform root = rootGo.GetComponent<RectTransform>();
        PlaceC(root, 0f, 0f, 360f, 520f);

        // Viền sáng theo độ hiếm (tắt sẵn = thẻ thường). Nằm SAU khung nên vẽ trước.
        RectTransform glow = NewRect("Glow", root);
        Stretch(glow, -6f, -6f, -6f, -6f);
        AddImage(glow, panel, RareColor, true);
        glow.gameObject.SetActive(false);

        // Khung thẻ: nhận click.
        RectTransform frame = NewRect("Frame", root);
        Stretch(frame, 0f, 0f, 0f, 0f);
        Image frameImg = AddImage(frame, panel, Color.white, true);
        frameImg.raycastTarget = true;

        // Vùng vệt sáng quét chéo (chỉ hiện với thẻ Epic), nằm trên Frame, dưới chữ / icon.
        RectTransform shineArea = NewRect("ShineArea", root);
        Stretch(shineArea, 6f, 6f, 6f, 6f);
        shineArea.gameObject.AddComponent<RectMask2D>();
        RectTransform shine = NewRect("Shine", shineArea);
        PlaceC(shine, 0f, 0f, 56f, 900f);
        shine.localRotation = Quaternion.Euler(0f, 0f, -20f);
        AddImage(shine, null, new Color(1f, 1f, 1f, 0f), false);
        shineArea.gameObject.SetActive(false);

        Button button = rootGo.AddComponent<Button>();
        button.targetGraphic = frameImg;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = new Color32(0xE6, 0xE6, 0xE6, 255);
        colors.highlightedColor = Color.white;
        colors.selectedColor = Color.white;
        colors.pressedColor = new Color32(0xBF, 0xBF, 0xBF, 255);
        colors.fadeDuration = 0.08f;
        button.colors = colors;

        // Phóng to khi rê chuột (dùng unscaled time nên chạy được cả khi game đang dừng).
        MenuButtonHover hover = rootGo.AddComponent<MenuButtonHover>();
        SerializedObject hso = new SerializedObject(hover);
        SetFloat(hso, "hoverScale", 1.06f);
        hso.ApplyModifiedPropertiesWithoutUndo();

        AddClickSfx(rootGo);
        rootGo.AddComponent<CanvasGroup>();

        // Nhãn độ hiếm ở mép trên
        RectTransform badge = NewRect("RarityBadge", root);
        badge.anchorMin = badge.anchorMax = new Vector2(0.5f, 1f);
        badge.pivot = new Vector2(0.5f, 0.5f);
        badge.sizeDelta = new Vector2(200f, 44f);
        badge.anchoredPosition = Vector2.zero;
        AddImage(badge, row, Color.white, true);

        RectTransform badgeLabel = NewRect("Label", badge);
        Stretch(badgeLabel, 0f, 0f, 0f, 0f);
        AddText(badgeLabel, "COMMON", 14f, Cream, TextAlignmentOptions.Center);

        // Icon
        RectTransform slot = NewRect("IconSlot", root);
        PlaceC(slot, 0f, 120f, 176f, 176f);
        AddImage(slot, row, Color.white, true);

        RectTransform iconRt = NewRect("Icon", slot);
        PlaceC(iconRt, 0f, 0f, 144f, 144f);   // icon 4x là 72px -> nhân đôi nguyên số, giữ nét pixel
        Image iconImg = AddImage(iconRt, icon, Color.white, false);
        iconImg.preserveAspect = true;

        // Chữ
        RectTransform name = NewRect("Name", root);
        PlaceC(name, 0f, -10f, 320f, 56f);
        TextMeshProUGUI nameText = AddText(name, "DAMAGE UP", 22f, Cream, TextAlignmentOptions.Center);
        nameText.textWrappingMode = TextWrappingModes.Normal;

        RectTransform level = NewRect("Level", root);
        PlaceC(level, 0f, -55f, 320f, 28f);
        AddText(level, "LV 1 > 2", 14f, Muted, TextAlignmentOptions.Center);

        RectTransform desc = NewRect("Desc", root);
        PlaceC(desc, 0f, -135f, 300f, 110f);
        TextMeshProUGUI descText = AddText(desc, "+15% damage", 14f, Cream, TextAlignmentOptions.Top);
        descText.textWrappingMode = TextWrappingModes.Normal;
        descText.lineSpacing = 20f;

        RectTransform key = NewRect("KeyHint", root);
        PlaceC(key, 0f, -230f, 320f, 24f);
        TMP_Text keyText = AddText(key, "[1]", 14f, Muted, TextAlignmentOptions.Center);

        // Script hiển thị: nối sẵn mọi ô tham chiếu.
        PerkCardView view = rootGo.AddComponent<PerkCardView>();
        SerializedObject vso = new SerializedObject(view);
        SetRef(vso, "_glow", glow.GetComponent<Image>());
        SetRef(vso, "_frame", frameImg);
        SetRef(vso, "_rarityLabel", badgeLabel.GetComponent<TMP_Text>());
        SetRef(vso, "_icon", iconImg);
        SetRef(vso, "_name", nameText);
        SetRef(vso, "_level", level.GetComponent<TMP_Text>());
        SetRef(vso, "_desc", descText);
        SetRef(vso, "_keyHint", keyText);
        SetRef(vso, "_shineArea", shineArea);
        SetEvent(vso.FindProperty("_epicRevealEvent"), EpicRevealEventPath, rootGo.name);
        vso.ApplyModifiedPropertiesWithoutUndo();

        return rootGo;
    }

    // ------------------------------------------------------------------ màn chọn

    private static GameObject BuildChoice(GameObject cardPrefab, Sprite coin,
        Sprite btnNormal, Sprite btnHover, Sprite btnPressed)
    {
        GameObject rootGo = new GameObject("PerkChoice", typeof(RectTransform), typeof(CanvasGroup));
        rootGo.layer = LayerMask.NameToLayer("UI");
        RectTransform root = rootGo.GetComponent<RectTransform>();
        Stretch(root, 0f, 0f, 0f, 0f);
        root.pivot = new Vector2(0.5f, 0.5f);

        // Nền tối, chặn click xuyên xuống game
        RectTransform dim = NewRect("Dim", root);
        Stretch(dim, 0f, 0f, 0f, 0f);
        Image dimImg = AddImage(dim, null, new Color(0f, 0f, 0f, 0.7f), false);
        dimImg.raycastTarget = true;

        RectTransform title = NewRect("Title", root);
        PlaceC(title, 0f, 380f, 1000f, 60f);
        AddText(title, "CHOOSE A PERK", 40f, Yellow, TextAlignmentOptions.Center);

        RectTransform subtitle = NewRect("Subtitle", root);
        PlaceC(subtitle, 0f, 320f, 1000f, 32f);
        AddText(subtitle, "WAVE 3 CLEARED", 18f, Muted, TextAlignmentOptions.Center);

        // 3 thẻ xếp ngang
        RectTransform cards = NewRect("Cards", root);
        PlaceC(cards, 0f, -10f, 1200f, 520f);
        HorizontalLayoutGroup layout = cards.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 48f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        for (int i = 0; i < 3; i++)
        {
            GameObject c = (GameObject)PrefabUtility.InstantiatePrefab(cardPrefab, cards);
            c.name = "Card_" + (i + 1);
            TMP_Text keyHint = c.transform.Find("KeyHint").GetComponent<TMP_Text>();
            keyHint.text = "[" + (i + 1) + "]";
        }

        // Nút đổi bộ thẻ
        RectTransform reroll = NewRect("RerollButton", root);
        PlaceC(reroll, 0f, -340f, 360f, 72f);
        MakeButton(reroll, btnNormal, btnHover, btnPressed, "REROLL  20", 18f, Color.white,
            out Image _, out TMP_Text rerollLabel);
        RectTransform labelRt = rerollLabel.rectTransform;
        PlaceC(labelRt, 20f, 0f, 240f, 40f);
        AddClickSfx(reroll.gameObject);

        RectTransform coinRt = NewRect("CoinIcon", reroll);
        PlaceC(coinRt, -110f, 0f, 40f, 40f);
        Image coinImg = AddImage(coinRt, coin, Color.white, false);
        coinImg.preserveAspect = true;

        RectTransform hint = NewRect("Hint", root);
        PlaceC(hint, 0f, -410f, 900f, 28f);
        AddText(hint, "CLICK OR PRESS 1 / 2 / 3   -   R TO REROLL", 12f, Muted, TextAlignmentOptions.Center);

        // Script màn chọn: tự tìm thẻ / tiêu đề phụ / nút reroll theo tên khi chạy.
        rootGo.AddComponent<PerkChoiceUI>();

        return rootGo;
    }

    // ------------------------------------------------------------------ tiện ích

    private static void AddClickSfx(GameObject go)
    {
        ButtonClickSFX sfx = go.AddComponent<ButtonClickSFX>();
        SerializedObject so = new SerializedObject(sfx);
        SetEvent(so.FindProperty("clickEvent"), ClickEventPath, go.name);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    /// Gán một EventReference theo đường dẫn FMOD (vd "event:/UI/button_click").
    /// Không tìm thấy event thì để trống và báo cảnh báo, không làm hỏng việc dựng prefab.
    private static void SetEvent(SerializedProperty prop, string eventPath, string ownerName)
    {
        if (prop == null) return;

        EventReference ev;
        try
        {
            ev = EventReference.Find(eventPath);
        }
        catch (System.Exception)
        {
            ev = default;
        }

        if (ev.Guid.IsNull)
        {
            Debug.LogWarning("[PerkChoice] Không tìm thấy " + eventPath + ", hãy chọn event bằng tay trên " + ownerName);
            return;
        }

        SerializedProperty guid = prop.FindPropertyRelative("Guid");
        guid.FindPropertyRelative("Data1").intValue = ev.Guid.Data1;
        guid.FindPropertyRelative("Data2").intValue = ev.Guid.Data2;
        guid.FindPropertyRelative("Data3").intValue = ev.Guid.Data3;
        guid.FindPropertyRelative("Data4").intValue = ev.Guid.Data4;
        SerializedProperty path = prop.FindPropertyRelative("Path");
        if (path != null) path.stringValue = ev.Path;
    }

    private static void SetFloat(SerializedObject so, string field, float value)
    {
        SerializedProperty p = so.FindProperty(field);
        if (p != null) p.floatValue = value;
    }
}
