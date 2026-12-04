using UnityEngine;
using UnityEngine.UI;

public static class MenuAlbumArt
{
    public static void ApplyCover(Image image, string name, float pixelsPerUnit)
    {
        Apply(image, name, pixelsPerUnit);
        if (!image.TryGetComponent<MenuAlbumHeader>(out _))
            image.gameObject.AddComponent<MenuAlbumHeader>();
    }

    public static void Apply(Image image, string name, float pixelsPerUnit = 1f)
    {
        var sprite = Resources.Load<Sprite>("UI/CoopAlbum/" + name);
        if (!sprite) return;
        image.sprite = sprite;
        image.color = Color.white;
        image.type = sprite.border == Vector4.zero ? Image.Type.Simple : Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = pixelsPerUnit;
        image.preserveAspect = false;
    }

    public static void Center(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(x, y);
    }

    public static void Dim(Image backdrop)
    {
        backdrop.sprite = null;
        backdrop.color = new Color(.018f, .036f, .072f, .86f);
    }
}
