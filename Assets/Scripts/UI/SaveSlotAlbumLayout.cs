using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal static class SaveSlotAlbumLayout
{
    public const float FooterY = -405f;

    public static void Apply(Transform panel, Button cancelButton, LoadGameConfirmView confirmView)
    {
        var backdrop = panel.Find("Background") ?? panel.Find("Dimmer");
        if (backdrop) MenuAlbumArt.Dim(backdrop.GetComponent<Image>());
        var frame = (RectTransform)panel.Find("ListFrame");
        MenuAlbumArt.ApplyCover(frame.GetComponent<Image>(), "RoomBrowser", 1.6f);
        frame.localScale = Vector3.one;
        MenuAlbumArt.Center(frame, 0, 0, 1410, 990);
        var title = (RectTransform)panel.Find("Title");
        MenuAlbumArt.Center(title, 0, 428, 372, 74);
        var titleText = title.GetComponent<TMP_Text>();
        titleText.enableAutoSizing = true;
        titleText.fontSizeMax = titleText.fontSize;
        titleText.fontSizeMin = 18;
        // Leave space for the wider outlines of the CJK fallback glyphs beside the stars.
        titleText.margin = new Vector4(16, 0, 16, 0);
        titleText.textWrappingMode = TextWrappingModes.NoWrap;
        if (title.GetSiblingIndex() < frame.GetSiblingIndex()) title.SetSiblingIndex(frame.GetSiblingIndex());
        var viewport = (RectTransform)frame.Find("Viewport");
        viewport.offsetMin = new Vector2(70, 178);
        viewport.offsetMax = new Vector2(-96, -139);

        var scroll = frame.GetComponent<ScrollRect>();
        if (scroll.verticalScrollbar)
        {
            var track = (RectTransform)scroll.verticalScrollbar.transform;
            track.offsetMin = new Vector2(-74, 186);
            track.offsetMax = new Vector2(-49, -147);
            MenuAlbumArt.Apply(track.GetComponent<Image>(), "CharacterPlate", 4f);
        }
        var content = viewport.Find("Content");
        content.GetComponent<VerticalLayoutGroup>().spacing = 14;
        foreach (var row in content.GetComponentsInChildren<LoadGameSlotView>(true))
            StyleRow(row);
        if (cancelButton)
        {
            MenuAlbumArt.Center((RectTransform)cancelButton.transform, 0, FooterY, 324, 70);
            MenuAlbumArt.Apply(cancelButton.image, "Orange");
        }
        if (confirmView)
        {
            var band = (RectTransform)confirmView.transform.Find("Band");
            MenuAlbumArt.Center(band, 0, 0, 920, 360);
            MenuAlbumArt.Apply(band.GetComponent<Image>(), "CharacterPlate", 1.6f);
            var message = band.Find("Message").GetComponent<TMP_Text>();
            MenuAlbumArt.Center(message.rectTransform, 0, 68, 794, 120);
            message.enableAutoSizing = true;
            message.fontSizeMax = 39;
            message.fontSizeMin = 23;
            message.textWrappingMode = TextWrappingModes.Normal;
            var buttons = band.Find("ButtonRow");
            MenuAlbumArt.Apply(buttons.Find("Button_Yes").GetComponent<Image>(), "Lime", 2f);
            MenuAlbumArt.Apply(buttons.Find("Button_No").GetComponent<Image>(), "Orange");
        }
    }

    static void StyleRow(LoadGameSlotView row)
    {
        var layout = row.GetComponent<LayoutElement>();
        layout.minHeight = layout.preferredHeight = 174;
        MenuAlbumArt.Apply(row.SelectButton.image, "CharacterPlate", 2.6f);
        var thumb = (RectTransform)row.transform.Find("Thumbnail");
        thumb.sizeDelta = new Vector2(116, 116);
        thumb.anchoredPosition = new Vector2(26, 0);
        var name = row.transform.Find("SaveName").GetComponent<TMP_Text>();
        var nameRect = name.rectTransform;
        nameRect.anchorMin = new Vector2(0, 1);
        nameRect.anchorMax = nameRect.pivot = Vector2.one;
        nameRect.offsetMin = new Vector2(170, -66);
        nameRect.offsetMax = new Vector2(-32, -13);
        name.color = new Color32(255, 222, 151, 255);
        name.alignment = TextAlignmentOptions.MidlineLeft;

        var stats = (RectTransform)row.transform.Find("Stats");
        stats.GetComponent<VerticalLayoutGroup>().enabled = false;
        stats.anchorMin = Vector2.zero;
        stats.anchorMax = Vector2.one;
        stats.offsetMin = new Vector2(170, 18);
        stats.offsetMax = new Vector2(-32, -68);
        for (int i = 0; i < stats.childCount; i++)
        {
            var field = (RectTransform)stats.GetChild(i);
            field.GetComponent<HorizontalLayoutGroup>().enabled = false;
            field.anchorMin = new Vector2((float)i / stats.childCount, 0);
            field.anchorMax = new Vector2((i + 1f) / stats.childCount, 1);
            field.offsetMin = Vector2.zero;
            field.offsetMax = new Vector2(-10, 0);
            StyleStat(field.Find("Label").GetComponent<TMP_Text>(), .51f, 1, new Color32(184, 218, 249, 255));
            StyleStat(field.Find("Value").GetComponent<TMP_Text>(), 0, .51f, Color.white);
        }
    }

    static void StyleStat(TMP_Text text, float bottom, float top, Color color)
    {
        var rect = text.rectTransform;
        rect.anchorMin = new Vector2(0, bottom);
        rect.anchorMax = new Vector2(1, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.color = color;
    }
}
