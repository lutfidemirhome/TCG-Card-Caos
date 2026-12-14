using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class CoopLobbyPanel
{
    bool singlePageCover;
    Image albumCover;
    CoopAvatarPreview albumPortrait;
    byte albumAppearance;
    CoopWardrobe albumWardrobe;

    static Sprite AlbumArt(string name) => Resources.Load<Sprite>("UI/CoopAlbum/" + name);

    void SetAlbumLayout(bool home, bool singlePage)
    {
        if (!home && albumPortrait)
        {
            albumPortrait.gameObject.SetActive(false);
            Destroy(albumPortrait.gameObject);
            albumPortrait = null;
        }
        if (singlePageCover != singlePage || !albumCover.sprite)
        {
            singlePageCover = singlePage;
            albumCover.sprite = AlbumArt(singlePage ? "RoomBrowser" : "Album");
            FitAlbum();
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
        if (panel) FitAlbum();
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
        var savedShop = (room as ICoopRoomControls)?.SavedShopTime;
        if (savedShop.HasValue)
        {
            var saved = AlbumButton("coop.my_saved_game", right, 214, 490, () => OpenCreate(true), canUse, art: "Lime");
            ((RectTransform)saved.transform).sizeDelta = new Vector2(490, 76);
            var label = saved.GetComponentInChildren<TMP_Text>();
            label.rectTransform.anchoredPosition = new Vector2(0, 12);
            label.rectTransform.sizeDelta = new Vector2(445, 50);
            label.fontSizeMin = 18;
            label.fontSizeMax = 30;
            var culture = System.Globalization.CultureInfo.GetCultureInfo(GameLanguages.GetCultureCode(Localization.CurrentLanguage));
            Text(saved.transform, savedShop.Value.ToString("g", culture), new Vector2(445, 34), new Vector2(0, -17), 20);
        }
        AlbumButton(LocalizationKeys.CoopCreate, 144, 130, 246, () => OpenCreate(false), canUse, icon: "Add");
        AlbumButton("coop.browse", 408, 130, 254, () => { browsing = true; roomScrollOffset = 0; room.Search(); MarkDirty(); },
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
            AlbumButton("coop.reconnect", right, -168, 420, controls.Reconnect, canUse);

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

    void DrawRoomBrowser(ICoopRooms room)
    {
        heading.text = T("coop.browse");
        var rooms = room.PublicRooms;
        if (rooms.Count == 0)
        {
            string status = !string.IsNullOrEmpty(room.StatusKey) ? room.StatusKey :
                room.Busy ? LocalizationKeys.CoopWorking : LocalizationKeys.CoopEmpty;
            var well = AlbumImage("CodeWell", contents, new Vector2(728, 90), new Vector2(0, 40));
            Text(well.transform, T(status), new Vector2(680, 64), Vector2.zero, 33);
        }
        else
        {
            DrawScrollingRooms(room);
            if (!string.IsNullOrEmpty(room.StatusKey)) Note(room.StatusKey);
        }

        AlbumButton(LocalizationKeys.CoopBack, -277, -320, 375, Back, art: "Orange");
        AlbumButton(LocalizationKeys.CoopRefresh, 277, -320, 430, room.Search,
            !room.Busy, art: "Lime", icon: "Search");
    }

    float roomScrollOffset;
    const float RoomRowWidth = 832, RoomRowHeight = 77, RoomRowStride = 89;

    sealed class RoomRow
    {
        public ulong RoomId;
        public Button Button;
        public TMP_Text Host, Occupancy, Locked;
    }

    void DrawScrollingRooms(ICoopRooms room)
    {
        const float height = 450;
        var viewport = Rect("Room list", contents, new Vector2(RoomRowWidth + 24, height), new Vector2(0, 38));
        viewport.gameObject.AddComponent<Image>().color = Color.clear;
        viewport.gameObject.AddComponent<RectMask2D>();
        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = RoomRowStride * .8f;
        scroll.viewport = viewport;
        var rooms = room.PublicRooms;
        float length = rooms.Count * RoomRowStride - (RoomRowStride - RoomRowHeight);
        var list = Rect("Rooms", viewport, new Vector2(RoomRowWidth, Mathf.Max(height, length)), Vector2.zero);
        list.anchorMin = list.anchorMax = list.pivot = new Vector2(.5f, 1);
        roomScrollOffset = Mathf.Clamp(roomScrollOffset, 0, Mathf.Max(0, length - height));
        list.anchoredPosition = new Vector2(0, roomScrollOffset);
        scroll.content = list;

        if (length > height)
        {
            var track = Rect("Room scrollbar", contents, new Vector2(30, height), new Vector2(RoomRowWidth / 2 + 27, 38));
            var rail = track.gameObject.AddComponent<Image>();
            rail.sprite = AlbumArt("Blue");
            rail.type = Image.Type.Sliced;
            rail.pixelsPerUnitMultiplier = 6;
            rail.color = new Color(.27f, .38f, .5f);
            var handle = Rect("Thumb", track, Vector2.zero, Vector2.zero);
            handle.anchorMin = Vector2.zero;
            handle.anchorMax = Vector2.one;
            handle.offsetMin = new Vector2(3, 3);
            handle.offsetMax = new Vector2(-3, -3);
            var thumb = handle.gameObject.AddComponent<Image>();
            thumb.sprite = rail.sprite;
            thumb.type = Image.Type.Sliced;
            thumb.pixelsPerUnitMultiplier = rail.pixelsPerUnitMultiplier;
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.targetGraphic = thumb;
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.handleRect = handle;
            scroll.verticalScrollbar = bar;
        }

        var rows = new RoomRow[Mathf.Min(rooms.Count, Mathf.CeilToInt(height / RoomRowStride) + 1)];
        for (int i = 0; i < rows.Length; i++) rows[i] = CreateRoomRow(list, room);
        int lastFirst = -1;
        void BindVisibleRows()
        {
            roomScrollOffset = list.anchoredPosition.y;
            int first = Mathf.Clamp(Mathf.FloorToInt(roomScrollOffset / RoomRowStride), 0, Mathf.Max(0, rooms.Count - rows.Length));
            if (first == lastFirst) return;
            lastFirst = first;
            for (int i = 0; i < rows.Length && first + i < rooms.Count; i++)
            {
                var row = rows[i];
                var item = rooms[first + i];
                row.RoomId = item.Id;
                row.Host.text = CoopSession.SingleLineName(item.HostName);
                row.Occupancy.text = Localization.Format("coop.room_players", item.Players, item.Capacity);
                row.Locked.gameObject.SetActive(item.PasswordRequired);
                row.Button.name = item.HostName + "   " + item.Players + " / " + item.Capacity + (item.PasswordRequired ? " · " + row.Locked.text : "");
                ((RectTransform)row.Button.transform).anchoredPosition = new Vector2(0, -(first + i) * RoomRowStride);
            }
        }
        BindVisibleRows();
        scroll.onValueChanged.AddListener(_ => BindVisibleRows());
    }

    RoomRow CreateRoomRow(RectTransform parent, ICoopRooms room)
    {
        var row = new RoomRow();
        var button = Button("", 0, 0, RoomRowWidth, () => room.Join(row.RoomId), !room.Busy, parent: parent);
        row.Button = button;
        SetAlbumButtonState(button, !room.Busy, "Blue");
        var tile = (RectTransform)button.transform;
        tile.anchorMin = tile.anchorMax = tile.pivot = new Vector2(.5f, 1);
        tile.sizeDelta = new Vector2(RoomRowWidth, RoomRowHeight);
        button.image.type = Image.Type.Sliced;
        button.image.pixelsPerUnitMultiplier = 2;
        row.Host = button.GetComponentInChildren<TMP_Text>();
        row.Host.rectTransform.sizeDelta = new Vector2(356, 60);
        row.Host.rectTransform.anchoredPosition = new Vector2(-208, 1);
        row.Host.alignment = TextAlignmentOptions.MidlineLeft;
        row.Host.fontSizeMin = 16;
        var well = AlbumImage("CodeWell", tile, new Vector2(378, 49), new Vector2(172, 0));
        AlbumImage("Members", well.transform, Vector2.one * 26, new Vector2(-166, 0));
        row.Occupancy = Text(well.transform, "", new Vector2(166, 42), new Vector2(-60, 0), 24);
        row.Occupancy.alignment = TextAlignmentOptions.MidlineLeft;
        row.Locked = Text(well.transform, T(LocalizationKeys.CoopLocked), new Vector2(155, 42), new Vector2(102, 0), 22);
        row.Locked.alignment = TextAlignmentOptions.MidlineRight;
        row.Locked.color = new Color(1f, .85f, .43f);
        Text(tile, "›", new Vector2(37, 48), new Vector2(381, 2), 39);
        return row;
    }

    void DrawCreateRoom(ICoopRooms room)
    {
        const float left = -277, right = 277;
        bool available = room?.Online == true && !room.Busy;
        var controls = room as ICoopRoomControls;
        heading.text = T(resumeSavedShop ? "coop.my_saved_game" : LocalizationKeys.CoopCreate);
        if (confirmOverwrite)
        {
            Text(contents, T("coop.replace_save_prompt"), new Vector2(450, 235), new Vector2(left, 35), 35);
            AlbumButton("load.confirm_no", right, -34, 360, Back, art: "Orange");
            AlbumButton("load.confirm_yes", right, 54, 360, () =>
            {
                if (room?.Online != true || room.Busy) return;
                confirmOverwrite = false;
                room.Host(inviteOnly, formPassword, CoopShopStart.ReplaceSave);
                MarkDirty();
            }, available, art: "Lime");
            RoomFormStatus(room);
            return;
        }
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
        void Host()
        {
            if (room?.Online != true || room.Busy) return;
            if (!resumeSavedShop && controls?.SavedShopTime != null)
            {
                confirmOverwrite = true;
                MarkDirty();
                return;
            }
            room.Host(inviteOnly, formPassword, resumeSavedShop ? CoopShopStart.Resume : CoopShopStart.New);
        }
        input.onSubmit.AddListener(_ => Host());
        RoomFormStatus(room);
        AlbumButton(LocalizationKeys.CoopBack, left, -320, 375, Back, art: "Orange");
        AlbumButton(resumeSavedShop ? "coop.continue" : LocalizationKeys.CoopCreate, right, -320, 375,
            Host, available, art: "Lime", icon: resumeSavedShop ? null : "Add");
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
