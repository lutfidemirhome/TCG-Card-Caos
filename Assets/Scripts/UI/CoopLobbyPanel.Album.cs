using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class CoopLobbyPanel
{
    bool showingAlbum;
    Image albumShade;
    CoopAvatarPreview albumPortrait;
    byte albumAppearance;
    CoopWardrobe albumWardrobe;

    static Sprite AlbumArt(string name) => Resources.Load<Sprite>("UI/CoopAlbum/" + name);

    void SetAlbumLayout(bool home, bool useAlbum)
    {
        if (!home && albumPortrait)
        {
            albumPortrait.gameObject.SetActive(false);
            Destroy(albumPortrait.gameObject);
            albumPortrait = null;
        }
        if (showingAlbum != useAlbum)
        {
            showingAlbum = useAlbum;
            var image = panel.GetComponent<Image>();
            SettingsArt.Apply(image, useAlbum ? AlbumArt("Album") : SettingsArt.Panel, new Color(.14f, .20f, .28f));
            image.preserveAspect = false;
            panel.sizeDelta = useAlbum ? new Vector2(1190, 854) : new Vector2(940, 820);
            heading.rectTransform.sizeDelta = new Vector2(useAlbum ? 472 : 760, 80);
            if (useAlbum && !albumShade)
            {
                var shade = Rect("Album backdrop", overlay.transform, Vector2.zero, Vector2.zero);
                shade.SetAsFirstSibling();
                shade.anchorMin = Vector2.zero;
                shade.anchorMax = Vector2.one;
                shade.offsetMin = shade.offsetMax = Vector2.zero;
                albumShade = shade.gameObject.AddComponent<Image>();
                albumShade.color = new Color(0f, 0f, 0f, .36f);
                albumShade.raycastTarget = false;
            }
            if (albumShade) albumShade.enabled = useAlbum;
            if (useAlbum) FitAlbum();
            else panel.localScale = Vector3.one;
        }
    }

    void FitAlbum()
    {
        var area = ((RectTransform)overlay.transform).rect.size;
        if (area.x > 0 && area.y > 0)
            panel.localScale = Vector3.one * Mathf.Min(1.2f, area.x / 1230f, area.y / 884f);
    }

    void OnRectTransformDimensionsChange()
    {
        if (showingAlbum && panel) FitAlbum();
    }

    void DrawAlbumHome(ICoopRooms room, bool online)
    {
        const float right = 277;
        if (!albumPortrait)
        {
            var portrait = Rect("Selected character portrait", panel, new Vector2(272, 328), new Vector2(-280, 43));
            portrait.SetSiblingIndex(contents.GetSiblingIndex());
            portrait.gameObject.AddComponent<RawImage>().raycastTarget = false;
            albumPortrait = portrait.gameObject.AddComponent<CoopAvatarPreview>();
            albumPortrait.ShowPortrait(CoopAppearance.Selected, CoopAppearance.Wardrobe);
        }
        else if (albumAppearance != CoopAppearance.Selected || !albumWardrobe.Equals(CoopAppearance.Wardrobe))
            albumPortrait.ShowPortrait(CoopAppearance.Selected, CoopAppearance.Wardrobe);
        albumAppearance = CoopAppearance.Selected;
        albumWardrobe = CoopAppearance.Wardrobe;
        AlbumImage("Frame", contents, new Vector2(290, 348), new Vector2(-280, 43));
        AlbumButton("coop.select_character", -280, -168, 303, OpenWardrobe, art: "Lime");

        bool canUse = online && !room.Busy;
        AlbumButton(LocalizationKeys.CoopCreate, 144, 130, 246, OpenCreate, canUse, icon: "Add");
        AlbumButton("coop.browse", 408, 130, 254, () => { browsing = true; page = 0; room.Search(); MarkDirty(); },
            canUse, icon: "Search");
        Text(contents, T("coop.room_code"), new Vector2(465, 48), new Vector2(right, 45), 32);
        var invites = room as ICoopRoomInvites;
        var input = InputField(canUse && invites != null, false, 490, new Vector2(right, -12));
        var join = AlbumButton(LocalizationKeys.CoopJoin, right, -93, 350, () => invites?.JoinByCode(codeDraft),
            canUse && invites != null && !string.IsNullOrWhiteSpace(codeDraft), icon: "Members");
        input.onValueChanged.AddListener(value =>
        {
            codeDraft = value;
            bool available = canUse && invites != null && !string.IsNullOrWhiteSpace(value);
            if (join.interactable != available) SetAlbumButtonState(join, available, "Blue");
        });
        input.onSubmit.AddListener(_ => { if (join.IsInteractable()) invites.JoinByCode(codeDraft); });
        if (room is ICoopRoomControls controls && controls.CanReconnect)
            AlbumButton("coop.reconnect", right, -168, 420, controls.Reconnect, !room.Busy);

        string status = online ? room.StatusKey : LocalizationKeys.CoopOffline;
        if (!string.IsNullOrEmpty(status))
        {
            var message = Text(contents, T(status), new Vector2(916, 48), new Vector2(28, -264), 28);
            message.ForceMeshUpdate();
            float iconX = message.rectTransform.anchoredPosition.x + message.textBounds.min.x - 34;
            AlbumImage(online ? "Connection" : "SteamBadge", contents, Vector2.one * (online ? 31 : 48), new Vector2(iconX, -264));
        }
        AlbumButton(LocalizationKeys.CoopBack, 0, -338, 430, Back, art: "Orange");
    }

    void DrawCreateRoom(ICoopRooms room)
    {
        const float left = -277, right = 277;
        bool available = room?.Online == true && !room.Busy;
        heading.text = T(LocalizationKeys.CoopCreate);
        Text(contents, T("coop.visibility"), new Vector2(460, 85), new Vector2(left, 135), 36);
        Text(contents, T(LocalizationKeys.CoopOptionalPassword), new Vector2(475, 85), new Vector2(right, 135), 36);

        void VisibilityOption(string key, bool isPrivate, float y)
        {
            bool selected = inviteOnly == isPrivate;
            var option = AlbumButton(key, left, y, 376, () =>
            {
                if (inviteOnly == isPrivate) return;
                inviteOnly = isPrivate;
                MarkDirty();
            }, available, art: selected ? "Lime" : "Blue");
            if (selected)
            {
                var check = Rect("Selected visibility", option.transform, Vector2.one * 30, new Vector2(-148, 0)).gameObject.AddComponent<Image>();
                check.sprite = SettingsArt.CheckboxOn;
                check.preserveAspect = true;
                check.raycastTarget = false;
            }
        }
        VisibilityOption(LocalizationKeys.CoopPublic, false, 40);
        VisibilityOption(LocalizationKeys.CoopPrivate, true, -47);

        var input = InputField(available, true, 447, new Vector2(right, 40));
        input.onValueChanged.AddListener(value => formPassword = value);
        void Host() { if (room?.Online == true && !room.Busy) room.Host(inviteOnly, formPassword); }
        input.onSubmit.AddListener(_ => Host());
        RoomFormStatus(room);
        AlbumButton(LocalizationKeys.CoopBack, left, -320, 375, Back, art: "Orange");
        AlbumButton(LocalizationKeys.CoopCreate, right, -320, 375, Host, available, art: "Lime", icon: "Add");
    }

    static Image AlbumImage(string name, Transform parent, Vector2 size, Vector2 position)
    {
        var image = Rect(name, parent, size, position).gameObject.AddComponent<Image>();
        image.sprite = AlbumArt(name);
        image.raycastTarget = false;
        return image;
    }

    Button AlbumButton(string key, float x, float y, float width, Action action, bool enabled = true,
        string art = "Blue", string icon = null, string caption = null)
    {
        var button = Button(caption ?? T(key), x, y, width, action, enabled);
        SetAlbumButtonState(button, enabled, art);
        if (icon != null)
        {
            AlbumImage(icon, button.transform, new Vector2(31, 31), new Vector2(32 - width / 2, 1));
            var label = button.GetComponentInChildren<TMP_Text>();
            label.rectTransform.sizeDelta = new Vector2(width - 68, 50);
            label.rectTransform.anchoredPosition = new Vector2(17, 1);
            label.fontSizeMin = 17;
        }
        return button;
    }

    static void SetAlbumButtonState(Button button, bool enabled, string art)
    {
        button.image.sprite = AlbumArt(enabled ? art : "Disabled");
        button.image.type = Image.Type.Simple;
        button.image.preserveAspect = false;
        var colors = button.colors;
        colors.disabledColor = new Color(.85f, .90f, .96f, 1);
        button.colors = colors;
        button.interactable = enabled;
    }
}
