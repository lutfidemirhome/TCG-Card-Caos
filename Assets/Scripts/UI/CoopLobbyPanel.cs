using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class CoopLobbyPanel : MonoBehaviour
{
    const int FriendsPerPage = 4;
    GameObject overlay;
    RectTransform panel, contents;
    CanvasGroup menuGroup;
    TMP_Text menuLabel, heading;
    bool browsing, viewingFriends, revealCode;
    string codeDraft = string.Empty;
    readonly List<CoopFriend> friends = new List<CoopFriend>();
    readonly HashSet<ulong> invitations = new HashSet<ulong>();
    bool previousInteractable, dirty;
    bool creating, inviteOnly, wasPrompt;
    string formPassword = string.Empty;
    int page;
    bool wardrobe, confirmOverwrite;
    ulong removeTarget;
    byte draft;
    readonly CoopWardrobe[] draftStyles = new CoopWardrobe[CoopAppearance.Characters];
    CoopWardrobe DraftStyle
    {
        get => draftStyles[CoopAppearance.Character(draft)];
        set => draftStyles[CoopAppearance.Character(draft)] = value;
    }
    bool editingParts;
    int stylePage;
    RectTransform presetControls, partControls;
    Button restorePreset;
    static readonly (string Key, string Icon, CoopStyleSlot[] Slots)[] categories = {
        ("wardrobe.body", "Face", new[] { CoopStyleSlot.Face, CoopStyleSlot.Skin, CoopStyleSlot.Hair, CoopStyleSlot.HairColor, CoopStyleSlot.Eyes }),
        ("wardrobe.clothes", "Shirt", new[] { CoopStyleSlot.Top, CoopStyleSlot.TopColor, CoopStyleSlot.Bottom, CoopStyleSlot.BottomColor }),
        ("wardrobe.outfits", "Shoe", new[] { CoopStyleSlot.Suit, CoopStyleSlot.SuitColor, CoopStyleSlot.Shoes, CoopStyleSlot.ShoeColor }),
        ("wardrobe.accessories", "Glasses", new[] { CoopStyleSlot.Hat, CoopStyleSlot.HatColor, CoopStyleSlot.Glasses, CoopStyleSlot.GlassesColor, CoopStyleSlot.Scarf, CoopStyleSlot.ScarfColor })
    };
    readonly Image[] categoryTabs = new Image[categories.Length];
    Sprite inactiveTab;
    sealed class PartRow
    {
        public RectTransform Root;
        public TMP_Text Caption, Value;
        public Button Previous, Next;
    }
    readonly PartRow[] partRows = new PartRow[6];
    CoopAvatarPreview portraitPreview;
    TMP_Text wardrobeName;
    TMP_Text wardrobePeers, wardrobePeersHeading;
    TMP_Text wardrobeCharacter;

    public static void Install(MainMenuView menu, Button entry)
    {
        var view = menu.gameObject.AddComponent<CoopLobbyPanel>();
        view.menuLabel = entry.GetComponentInChildren<TMP_Text>(true);
        view.menuGroup = menu.GetComponent<CanvasGroup>();
        if (!view.menuGroup) view.menuGroup = menu.gameObject.AddComponent<CanvasGroup>();
        entry.onClick.AddListener(view.Open);
    }

    void OnEnable()
    {
        CoopSession.Changed += MarkDirty;
        Localization.LanguageChanged += MarkDirty;
        dirty = true;
    }

    void OnDisable()
    {
        formPassword = string.Empty;
        CoopSession.Changed -= MarkDirty;
        Localization.LanguageChanged -= MarkDirty;
        if (overlay && overlay.activeSelf && menuGroup)
        {
            overlay.SetActive(false);
            menuGroup.interactable = previousInteractable;
        }
    }

    void MarkDirty() => dirty = true;

    void Open()
    {
        if (!CoopSession.CanEnter) return;
        wardrobe = confirmOverwrite = false;
        removeTarget = 0;
        browsing = viewingFriends = revealCode = false;
        codeDraft = string.Empty;
        page = 0;
        CoopSession.ShowLobby(true);
    }

    void Update()
    {
        if (GameSceneLoader.IsLoading) return;
        if (dirty)
        {
            dirty = false;
            if (CoopSession.ShowLobbyOnMenu) Render();
            else if (overlay && overlay.activeSelf)
            {
                overlay.SetActive(false);
                menuGroup.interactable = previousInteractable;
            }
        }
        if (overlay && overlay.activeSelf && Input.GetKeyDown(KeyCode.Escape)) Back();
    }

    void Back()
    {
        if (confirmOverwrite || removeTarget != 0) { confirmOverwrite = false; removeTarget = 0; MarkDirty(); return; }
        if (wardrobe && editingParts)
        {
            editingParts = false;
            portraitPreview.Show(draft, DraftStyle);
            RefreshWardrobe();
            return;
        }
        if (wardrobe) { wardrobe = false; MarkDirty(); return; }
        if (viewingFriends) { viewingFriends = false; page = 0; MarkDirty(); return; }
        var rooms = CoopSession.Rooms;
        if (creating || rooms?.NeedsPassword == true)
        {
            creating = false;
            formPassword = string.Empty;
            rooms?.Leave();
            if (browsing) rooms?.Search();
            MarkDirty();
            return;
        }
        if (rooms != null && rooms.InRoom)
        {
            revealCode = browsing = false;
            invitations.Clear();
            rooms.Leave();
            return;
        }
        if (browsing)
        {
            browsing = false;
            rooms?.Leave();
            MarkDirty();
            return;
        }
        rooms?.Leave();
        CoopSession.ShowLobby(false);
    }

    void BuildPanel()
    {
        RectTransform shade = Rect("Co-op", transform, Vector2.zero, Vector2.zero);
        shade.anchorMin = Vector2.zero; shade.anchorMax = Vector2.one;
        shade.offsetMin = shade.offsetMax = Vector2.zero;
        overlay = shade.gameObject;
        overlay.AddComponent<CanvasGroup>().ignoreParentGroups = true;
        var blocker = overlay.AddComponent<Image>();
        blocker.color = new Color(.035f, .055f, .09f, .9f);
        var backdrop = Rect("Album backdrop", shade, Vector2.zero, Vector2.zero);
        backdrop.anchorMin = Vector2.zero;
        backdrop.anchorMax = Vector2.one;
        backdrop.offsetMin = backdrop.offsetMax = Vector2.zero;
        var dim = backdrop.gameObject.AddComponent<Image>();
        dim.color = new Color(0, 0, 0, .36f);
        dim.raycastTarget = false;
        panel = Rect("Panel", shade, new Vector2(1190, 854), Vector2.zero);
        albumCover = panel.gameObject.AddComponent<Image>();
        heading = Text(panel, string.Empty, new Vector2(472, 80), new Vector2(0, 336), 64);
        overlay.SetActive(false);
    }

    void Render()
    {
        if (!menuGroup) return;
        if (!overlay) BuildPanel();
        if (!overlay.activeSelf)
        {
            previousInteractable = menuGroup.interactable;
            menuGroup.interactable = false;
            overlay.SetActive(true);
            overlay.transform.SetAsLastSibling();
        }
        if (wardrobe && portraitPreview && portraitPreview.isActiveAndEnabled) { RefreshWardrobe(); return; }
        if (contents)
        {
            contents.gameObject.SetActive(false);
            Destroy(contents.gameObject);
        }

        var room = CoopSession.Rooms;
        bool prompt = room?.NeedsPassword == true;
        if (prompt != wasPrompt)
        {
            formPassword = string.Empty;
            wasPrompt = prompt;
            if (prompt) creating = false;
        }
        bool roomBrowser = browsing && room?.Online == true && !room.InRoom && !prompt && !creating && !wardrobe;
        bool isHome = !wardrobe && room?.InRoom != true && !prompt && !creating && !roomBrowser;
        bool createForm = creating && room?.InRoom != true && !prompt;
        bool friendList = viewingFriends && room?.InRoom == true && room is ICoopRoomInvites;
        SetAlbumLayout(isHome, !wardrobe && (roomBrowser || prompt || friendList));
        contents = Rect("Room controls", panel, panel.sizeDelta, Vector2.zero);
        heading.text = T(LocalizationKeys.CoopTitle);
        if (wardrobe) { DrawWardrobe(); return; }
        if (room?.InRoom == true)
        {
            creating = browsing = false;
            codeDraft = formPassword = string.Empty;
            if (viewingFriends && room is ICoopRoomInvites inviteList) DrawFriends(room, inviteList);
            else DrawLobby(room);
            return;
        }
        viewingFriends = revealCode = confirmOverwrite = false;
        removeTarget = 0;
        invitations.Clear();
        if (createForm) { DrawCreateRoom(room); return; }
        if (prompt) { DrawPasswordPrompt(room); return; }

        if (roomBrowser) DrawRoomBrowser(room);
        else DrawAlbumHome(room, room?.Online == true);
    }

    void DrawLobby(ICoopRooms room)
    {
        var controls = room as ICoopRoomControls;
        var invites = room as ICoopRoomInvites;
        bool host = room.IsHost;
        int count = room.Members.Count;
        if (host && controls != null && (confirmOverwrite || removeTarget != 0))
        {
            int targetIndex = -1;
            for (int i = 0; i < controls.Players.Count; i++)
                if (controls.Players[i] == removeTarget) targetIndex = i;
            if (confirmOverwrite || (targetIndex >= 0 && !controls.Ready(removeTarget)))
            {
                string prompt = confirmOverwrite ? T("save.overwrite_confirm") :
                    Localization.Format("coop.remove_confirm", room.Members[targetIndex]);
                Text(contents, prompt, new Vector2(445, 230), new Vector2(-277, 38), 37);
                AlbumButton("load.confirm_no", 277, -34, 360, Back, art: "Orange");
                AlbumButton("load.confirm_yes", 277, 54, 360, () =>
                {
                    bool overwrite = confirmOverwrite;
                    ulong id = removeTarget;
                    confirmOverwrite = false;
                    removeTarget = 0;
                    if (room.IsHost && room.InRoom)
                    {
                        if (overwrite) room.StartShop();
                        else if (!controls.Ready(id)) controls.RemovePlayer(id);
                    }
                    MarkDirty();
                }, art: "Lime");
                return;
            }
            removeTarget = 0;
        }
        string access = T(room.IsPrivate ? LocalizationKeys.CoopPrivate : LocalizationKeys.CoopPublic);
        if (room.IsLocked) access += " · " + T(LocalizationKeys.CoopLocked);
        const float left = -277, right = 277;
        Text(contents, Localization.Format("coop.roster_count", count, CoopSession.Capacity),
            new Vector2(465, 70), new Vector2(left, 182), 36);
        Text(contents, access, new Vector2(465, 70), new Vector2(right, 182), 35);
        string code = invites?.RoomCode;
        if (!string.IsNullOrEmpty(code))
        {
            AlbumButton("coop.show_code", right, 105, 445, () => { revealCode = !revealCode; MarkDirty(); },
                caption: revealCode ? code : null);
            AlbumButton("coop.copy", right, 31, 445, () => GUIUtility.systemCopyBuffer = code);
        }
        for (int i = 0; i < CoopSession.Capacity; i++)
        {
            float y = 108 - i * 64;
            var slot = AlbumImage("CodeWell", contents, new Vector2(445, 55), new Vector2(left, y));
            if (i >= count)
            {
                slot.color = new Color(1, 1, 1, .32f);
                continue;
            }
            ulong id = controls != null && i < controls.Players.Count ? controls.Players[i] : 0;
            bool ready = id != 0 && controls.Ready(id);
            bool canRemove = host && id != 0 && id != controls.LocalId && !ready;
            var portrait = id != 0 && room is ICoopMemberPortraits profiles ? profiles.GetPortrait(id) : null;
            if (portrait)
            {
                var image = Rect("Steam avatar", slot.transform, Vector2.one * 37, new Vector2(-190, 0)).gameObject.AddComponent<RawImage>();
                image.texture = portrait;
                image.uvRect = new Rect(0, 1, 1, -1);
                image.raycastTarget = false;
            }
            else AlbumImage("Members", slot.transform, Vector2.one * 29, new Vector2(-190, 0));
            float nameWidth = ready || canRemove ? 202 : 365;
            var label = Text(slot.transform, CoopSession.SingleLineName(room.Members[i]), new Vector2(nameWidth, 45),
                new Vector2(-159 + nameWidth / 2, 0), 30);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            if (ready)
            {
                var state = Text(slot.transform, T("coop.ready"), new Vector2(130, 42), new Vector2(142, 0), 25);
                state.color = new Color(.65f, 1, .56f);
            }
            else if (canRemove)
            {
                var remove = WardrobeButton(T("coop.remove"), slot.transform, 132, 0, 160, 42,
                    () => { removeTarget = id; MarkDirty(); }, "Orange");
                var caption = remove.GetComponentInChildren<TMP_Text>();
                caption.textWrappingMode = TextWrappingModes.NoWrap;
                caption.fontSizeMin = 15;
                caption.fontSizeMax = 26;
            }
        }
        if (controls != null && (!host || controls.Ready(controls.LocalId)))
            AlbumButton(controls.Ready(controls.LocalId) ? "coop.unready" : "coop.ready",
                right, -75, 445, controls.ToggleReady, art: controls.Ready(controls.LocalId) ? "Blue" : "Lime");
        else if (host)
        {
            bool canResume = controls?.CanResume == true;
            AlbumButton(canResume ? LocalizationKeys.CoopStart : "coop.ready", right, -75, 445,
                () => { if (controls?.CanResume == true) { confirmOverwrite = true; MarkDirty(); } else room.StartShop(); }, art: "Lime");
            if (canResume)
            {
                var date = CoopShopCards.LastSaveTime(controls.LocalId);
                string caption = T("coop.continue");
                if (date.HasValue) caption += "\n" + date.Value.ToString("g", System.Globalization.CultureInfo.GetCultureInfo(
                    GameLanguages.GetCultureCode(Localization.CurrentLanguage)));
                AlbumButton("coop.continue", right, -156, 445, controls.ContinueShop, caption: caption);
            }
        }
        AlbumButton(LocalizationKeys.CoopInvite, left, -156, 445, () =>
        {
            if (invites == null) room.Invite();
            else { viewingFriends = true; page = 0; MarkDirty(); }
        }, icon: "Members");
        if (!string.IsNullOrEmpty(room.StatusKey)) Note(room.StatusKey);
        else if (controls?.Ready(controls.LocalId) == true) Note("coop.wait_ready");
        AlbumButton("coop.character", right, -320, 375, OpenWardrobe);
        AlbumButton(LocalizationKeys.CoopLeave, left, -320, 375, Back, art: "Orange");
    }

    void OpenWardrobe()
    {
        draft = CoopAppearance.Selected;
        for (int i = 0; i < draftStyles.Length; i++) draftStyles[i] = CoopAppearance.SavedWardrobe(i);
        stylePage = 0;
        editingParts = false;
        wardrobe = true;
        MarkDirty();
    }

    void RefreshWardrobe()
    {
        heading.text = T(editingParts ? "wardrobe.customize" : "coop.character");
        presetControls.gameObject.SetActive(!editingParts);
        partControls.gameObject.SetActive(editingParts);
        if (editingParts) RefreshParts();
        wardrobeCharacter.text = Localization.Format(LocalizationKeys.CoopCharacterNumber, CoopAppearance.DisplayNumber(draft));
        string name = (CoopSession.Rooms as ICoopPlayerProfile)?.DisplayName;
        wardrobeName.text = string.IsNullOrWhiteSpace(name) ? T("coop.local_player") : CoopSession.SingleLineName(name);
        var room = CoopSession.Rooms;
        wardrobePeers.text = string.Empty;
        wardrobePeersHeading.gameObject.SetActive(false);
        if (room?.InRoom != true || !(room is ICoopRoomControls roster)) return;
        for (int i = 0; i < Mathf.Min(room.Members.Count, roster.Players.Count); i++)
        {
            if (roster.Players[i] == roster.LocalId) continue;
            if (wardrobePeers.text.Length > 0) wardrobePeers.text += "\n";
            wardrobePeers.text += CoopSession.SingleLineName(room.Members[i]);
        }
        if (wardrobePeers.text.Length > 0) wardrobePeersHeading.gameObject.SetActive(true);
    }

    void DrawWardrobe()
    {
        const float left = -280, right = 277;
        var screen = Rect("Turntable", contents, new Vector2(318, 414), new Vector2(left, 40));
        screen.gameObject.AddComponent<RawImage>();
        portraitPreview = screen.gameObject.AddComponent<CoopAvatarPreview>();
        AlbumImage("Frame", contents, new Vector2(338, 436), screen.anchoredPosition);
        presetControls = Rect("Presets", contents, contents.sizeDelta, Vector2.zero);
        partControls = Rect("Clothing options", contents, contents.sizeDelta, Vector2.zero);
        var nameTab = AlbumImage("Blue", contents, new Vector2(326, 46), new Vector2(0, 282));
        nameTab.color = new Color(.48f, .57f, .69f);
        wardrobeName = Text(nameTab.transform, "", new Vector2(295, 40), Vector2.zero, 29);
        wardrobePeersHeading = Text(presetControls, "", new Vector2(403, 32), new Vector2(right, -130), 23);
        BindCaption(wardrobePeersHeading, LocalizationKeys.CoopMembers);
        wardrobePeers = Text(presetControls, "", new Vector2(418, 76), new Vector2(right, -186), 24);
        var numberPlate = AlbumImage("CharacterPlate", presetControls, new Vector2(270, 83), new Vector2(right, 76));
        wardrobeCharacter = Text(numberPlate.transform, "", new Vector2(241, 62), Vector2.zero, 37);
        void ShowCharacter(int offset)
        {
            int character = (CoopAppearance.Character(draft) + offset + CoopAppearance.Characters) % CoopAppearance.Characters;
            draft = CoopAppearance.SavedAppearance(character);
            RefreshWardrobe();
            portraitPreview.Show(draft, DraftStyle);
        }
        WardrobeButton("‹", presetControls, right - 187, 76, 88, 80, () => ShowCharacter(-1));
        WardrobeButton("›", presetControls, right + 187, 76, 88, 80, () => ShowCharacter(1));
        var customize = WardrobeButton("", presetControls, right, -56, 430, 84,
            () => { editingParts = true; RefreshWardrobe(); }, "Lime");
        customize.name = "Customize character";
        BindCaption(customize, "wardrobe.customize");
        var customizeCaption = customize.GetComponentInChildren<TMP_Text>();
        customizeCaption.rectTransform.sizeDelta = new Vector2(323, 67);
        customizeCaption.rectTransform.anchoredPosition = new Vector2(25, 1);
        var shirt = Rect("Shirt", customize.transform, new Vector2(49, 49), new Vector2(-157, 1)).gameObject.AddComponent<Image>();
        shirt.sprite = Resources.Load<Sprite>("UI/Wardrobe/Shirt");
        shirt.preserveAspect = true;
        shirt.raycastTarget = false;
        BuildPartControls();
        var rotateHint = Rect("Horizontal rotation hint", presetControls, new Vector2(180, 64), new Vector2(left, -209))
            .gameObject.AddComponent<Image>();
        rotateHint.sprite = Resources.Load<Sprite>("UI/Wardrobe/RotateHorizontal");
        rotateHint.raycastTarget = false;
        restorePreset = WardrobeButton("", partControls, left, -206, 355, 56, () =>
        {
            DraftStyle = default;
            portraitPreview.Show(draft);
            RefreshParts();
        });
        BindCaption(restorePreset,"wardrobe.restore");
        BindCaption(WardrobeButton("", contents, left, -320, 375, 68, Back, "Orange"), LocalizationKeys.CoopBack);
        BindCaption(WardrobeButton("", contents, right, -320, 375, 68, () => { CoopAppearance.SaveCharacters(draft, draftStyles); editingParts = false; Back(); }, "Lime"), "coop.apply_look");
        ShowCharacter(0);
    }

    Button WardrobeButton(string caption, Transform parent, float x, float y, float width, float height,
        Action click, string art = "Blue")
    {
        var button = Button(caption, x, y, width, click, parent: parent);
        var rect = (RectTransform)button.transform;
        rect.sizeDelta = new Vector2(width, height);
        button.image.sprite = AlbumArt(art);
        button.image.type = width < 250 ? Image.Type.Sliced : Image.Type.Simple;
        button.image.pixelsPerUnitMultiplier = 2;
        button.image.preserveAspect = false;
        var label = button.GetComponentInChildren<TMP_Text>();
        label.rectTransform.sizeDelta = new Vector2(width - 28, height - 6);
        if (caption == "‹" || caption == "›")
        {
            // Keep a straight section between the rounded caps on the compact controls.
            button.image.pixelsPerUnitMultiplier = Mathf.Max(2f, button.image.sprite.border.x / (height * .45f));
            label.rectTransform.sizeDelta = new Vector2(width - 12, height + 8);
            label.alignment = TextAlignmentOptions.MidlineGeoAligned;
            // Centre the glyph on the blue face above the heavier bottom bevel.
            label.rectTransform.anchoredPosition = Vector2.up * (height * .035f);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.fontSizeMin = 18;
            label.fontSizeMax = height * .84f;
        }
        return button;
    }

    void BuildPartControls()
    {
        inactiveTab = AlbumArt("Blue");
        for (int i = 0; i < categories.Length; i++)
        {
            int index = i;
            var category = categories[i];
            var tab = WardrobeButton("", partControls, 151 + 247 * (i % 2), 211 - 62 * (i / 2), 238, 56,
                () => SelectCategory(index), "Lime");
            tab.name = category.Key;
            categoryTabs[i] = tab.image;
            var caption = tab.GetComponentInChildren<TMP_Text>();
            caption.rectTransform.sizeDelta = new Vector2(177, 50);
            caption.rectTransform.anchoredPosition = new Vector2(18, 1);
            caption.textWrappingMode = TextWrappingModes.Normal;
            caption.lineSpacing = -14f;
            caption.fontSizeMin = 15;
            caption.fontSizeMax = 24;
            BindCaption(tab, category.Key);
            var icon = Rect("Icon", tab.transform, new Vector2(30, 30), new Vector2(-90, 1)).gameObject.AddComponent<Image>();
            icon.sprite = Resources.Load<Sprite>("UI/Wardrobe/" + category.Icon);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
        }
        for (int i = 0; i < partRows.Length; i++)
        {
            int rowIndex = i;
            var row = partRows[i] = new PartRow();
            row.Root = Rect("Option " + i, partControls, new Vector2(445, 50), new Vector2(277, 82 - i * 54));
            row.Caption = Text(row.Root, "", new Vector2(278, 29), new Vector2(0, 11), 25);
            row.Value = Text(row.Root, "", new Vector2(275, 24), new Vector2(0, -14), 21);
            row.Previous = WardrobeButton("‹", row.Root, -188, 0, 66, 45, () => ChangePart(rowIndex, -1));
            row.Next = WardrobeButton("›", row.Root, 188, 0, 66, 45, () => ChangePart(rowIndex, 1));
        }
    }

    void SelectCategory(int index)
    {
        if (stylePage == index) return;
        stylePage = index;
        portraitPreview.Show(draft, DraftStyle);
        RefreshParts();
    }

    void ChangePart(int row, int increment)
    {
        var slot = categories[stylePage].Slots[row];
        int count = CoopWardrobe.Last(slot) + 1;
        DraftStyle = DraftStyle.With(slot, (DraftStyle.Get(slot) + increment + count) % count);
        portraitPreview.Show(draft, DraftStyle, slot);
        RefreshParts();
    }

    void RefreshParts()
    {
        restorePreset.interactable = !DraftStyle.Empty;
        for (int i = 0; i < categoryTabs.Length; i++)
            categoryTabs[i].overrideSprite = i == stylePage ? null : inactiveTab;
        var slots = categories[stylePage].Slots;
        for (int i = 0; i < partRows.Length; i++)
        {
            var row = partRows[i];
            row.Root.gameObject.SetActive(i < slots.Length);
            if (i >= slots.Length) continue;
            var slot = slots[i];
            int value = DraftStyle.Get(slot);
            row.Next.name = "Next " + slot;
            row.Previous.name = "Previous " + slot;
            row.Caption.text = T(CoopWardrobe.Label(slot));
            row.Value.text = PartValue(slot, value);
            bool enabled = true;
            if (slot == CoopStyleSlot.HatColor) enabled = DraftStyle.Get(CoopStyleSlot.Hat) > 0;
            if (slot == CoopStyleSlot.ScarfColor)
            {
                int scarf = DraftStyle.Get(CoopStyleSlot.Scarf), suit = DraftStyle.Get(CoopStyleSlot.Suit);
                enabled = scarf < 4 && (scarf > 0 || (suit == 0 && DraftStyle.Get(CoopStyleSlot.Top) == 10) ||
                    (suit == 4 && CoopAppearance.Character(draft) % 2 == 0));
            }
            if (slot == CoopStyleSlot.GlassesColor) enabled = DraftStyle.Get(CoopStyleSlot.Glasses) > 0;
            if (slot == CoopStyleSlot.SuitColor) enabled = DraftStyle.Get(CoopStyleSlot.Suit) > 0;
            if (slot == CoopStyleSlot.TopColor || slot == CoopStyleSlot.BottomColor) enabled = DraftStyle.Get(CoopStyleSlot.Suit) == 0;
            if (slot == CoopStyleSlot.HairColor) enabled = DraftStyle.Get(CoopStyleSlot.Hair) != 32 || DraftStyle.Get(CoopStyleSlot.Hat) != 0;
            if (slot == CoopStyleSlot.ShoeColor) enabled = DraftStyle.Get(CoopStyleSlot.Shoes) != 8;
            row.Previous.interactable = row.Next.interactable = enabled;
        }
    }

    static string PartValue(CoopStyleSlot slot, int value)
    {
        if (value == 0)
        {
            bool accessory = slot == CoopStyleSlot.Hat || slot == CoopStyleSlot.Glasses || slot == CoopStyleSlot.Suit;
            return T(accessory ? "wardrobe.none" : "wardrobe.preset");
        }
        int last = CoopWardrobe.Last(slot);
        if (slot == CoopStyleSlot.Hair || slot == CoopStyleSlot.Shoes || slot == CoopStyleSlot.Scarf)
        {
            if (value == last) return T("wardrobe.none");
            last--;
        }
        if (slot == CoopStyleSlot.Bottom || slot == CoopStyleSlot.Shoes || slot == CoopStyleSlot.Glasses)
            return T(CoopWardrobe.Label(slot) + "_" + value);
        if (slot == CoopStyleSlot.Hat)
        {
            if (value == 11) return T("wardrobe.helmet");
            return T(value <= 5 ? "wardrobe.cap" : "wardrobe.beanie") + " " + ((value - 1) % 5 + 1);
        }
        return value + " / " + last;
    }

    void DrawFriends(ICoopRooms room, ICoopRoomInvites invites)
    {
        heading.text = T(LocalizationKeys.CoopInvite);
        invites.GetOnlineFriends(friends);
        DrawFriendPages(friends.Count);
        if (friends.Count == 0)
        {
            var well = AlbumImage("CodeWell", contents, new Vector2(788, 92), new Vector2(0, 52));
            Text(well.transform, T("coop.no_friends"), new Vector2(742, 66), Vector2.zero, 34);
        }
        for (int i = page * FriendsPerPage; i < Mathf.Min((page + 1) * FriendsPerPage, friends.Count); i++)
        {
            var friend = friends[i];
            bool sent = invitations.Contains(friend.Id);
            var button = AlbumButton(null, 0, 202 - (i % FriendsPerPage) * 90, 802, () =>
            {
                if (invites.InviteFriend(friend.Id)) invitations.Add(friend.Id);
                MarkDirty();
            }, !sent, icon: "Members", caption: friend.Name);
            button.image.type = Image.Type.Sliced;
            button.image.pixelsPerUnitMultiplier = 2;
            var name = button.GetComponentInChildren<TMP_Text>();
            name.rectTransform.sizeDelta = new Vector2(540, 55);
            name.rectTransform.anchoredPosition = new Vector2(-64, 1);
            name.alignment = TextAlignmentOptions.MidlineLeft;
            if (sent)
            {
                var status = Text(button.transform, T("coop.invited"), new Vector2(148, 50), new Vector2(300, 1), 25);
                status.alignment = TextAlignmentOptions.MidlineRight;
            }
            else AlbumImage("Add", button.transform, Vector2.one * 25, new Vector2(356, 0));
        }
        if (!string.IsNullOrEmpty(room.StatusKey)) Note(room.StatusKey);
        AlbumButton(LocalizationKeys.CoopBack, -277, -320, 375, Back, art: "Orange");
        AlbumButton(LocalizationKeys.CoopInviteSteam, 277, -320, 450, room.Invite, art: "Lime", icon: "SteamBadge");
    }

    void DrawFriendPages(int count)
    {
        int pages = Mathf.Max(1, (count + FriendsPerPage - 1) / FriendsPerPage);
        page = Mathf.Clamp(page, 0, pages - 1);
        if (pages == 1) return;
        void Arrow(string glyph, int direction, bool enabled)
        {
            void Turn() { page += direction; MarkDirty(); }
            var arrow = WardrobeButton(glyph, contents, direction * 150, -157, 75, 55, Turn, enabled ? "Blue" : "Disabled");
            arrow.interactable = enabled;
        }
        Arrow("‹", -1, page > 0);
        AlbumImage("CharacterPlate", contents, new Vector2(132, 56), new Vector2(0, -157));
        Text(contents, (page + 1) + " / " + pages, new Vector2(118, 48), new Vector2(0, -157), 30);
        Arrow("›", 1, page < pages - 1);
    }

    void OpenCreate()
    {
        creating = true;
        inviteOnly = false;
        formPassword = string.Empty;
        MarkDirty();
    }

    void DrawPasswordPrompt(ICoopRooms room)
    {
        bool busy = room?.Busy == true;
        bool available = room?.Online == true;
        heading.text = T(LocalizationKeys.CoopLocked);
        Text(contents, T(LocalizationKeys.CoopPassword), new Vector2(660, 60), new Vector2(0, 104), 38);
        var input = InputField(available && !busy, true, 630, new Vector2(0, 28));
        Action submit = () =>
        {
            if (room?.Online == true && !room.Busy && formPassword.Length > 0)
                room.SubmitPassword(formPassword);
        };
        var confirm = AlbumButton(LocalizationKeys.CoopJoin, 277, -320, 410, submit,
            available && !busy && formPassword.Length > 0, art: "Lime", icon: "Members");
        input.onValueChanged.AddListener(value =>
        {
            formPassword = value;
            bool canJoin = available && !busy && value.Length > 0;
            if (canJoin != confirm.interactable) SetAlbumButtonState(confirm, canJoin, "Lime");
        });
        input.onSubmit.AddListener(_ => { if (confirm.IsInteractable()) submit(); });
        RoomFormStatus(room, -57);
        AlbumButton(LocalizationKeys.CoopBack, -277, -320, 375, Back, art: "Orange");
    }

    void RoomFormStatus(ICoopRooms room, float y = -244)
    {
        if (room?.Online != true) Note(LocalizationKeys.CoopOffline, y);
        else if (room?.StatusKey == LocalizationKeys.CoopFailed || room?.StatusKey == LocalizationKeys.CoopWorking
            || room?.StatusKey == LocalizationKeys.CoopWrongPassword) Note(room.StatusKey, y);
    }

    TMP_InputField InputField(bool enabled, bool password, float width, Vector2 position)
    {
        var box = Rect(password ? "Password" : "Room code", contents, new Vector2(width, 66), position);
        var background = box.gameObject.AddComponent<Image>();
        background.sprite = AlbumArt("CodeWell");
        var viewport = Rect("Viewport", box, box.sizeDelta - new Vector2(36, 6), Vector2.zero);
        viewport.gameObject.AddComponent<RectMask2D>();
        var label = Text(viewport, string.Empty, viewport.sizeDelta, Vector2.zero, 34);
        label.enableAutoSizing = false;
        label.fontSize = password ? 34 : 28;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        var input = box.gameObject.AddComponent<TMP_InputField>();
        input.targetGraphic = background;
        input.textViewport = viewport;
        input.textComponent = label;
        input.fontAsset = label.font;
        input.contentType = password ? TMP_InputField.ContentType.Password : TMP_InputField.ContentType.Standard;
        input.asteriskChar = '*';
        input.characterLimit = CoopSession.MaxPasswordLength;
        input.SetTextWithoutNotify(password ? formPassword : codeDraft);
        input.interactable = enabled;
        return input;
    }

    static string T(string key) => Localization.Get(key);
    static void BindCaption(Component control, string key) =>
        control.GetComponentInChildren<TMP_Text>(true).gameObject.AddComponent<LocalizedText>().SetKey(key);
    void Note(string key, float y = -244) => Text(contents, T(key), new Vector2(790, 55), new Vector2(0, y), 28);

    Button Button(string caption, float x, float y, float width, Action click, bool enabled = true, Transform parent = null)
    {
        RectTransform rect = Rect("Button", parent ? parent : contents, new Vector2(width, 66), new Vector2(x, y));
        var image = rect.gameObject.AddComponent<Image>();
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.interactable = enabled;
        button.onClick.AddListener(() => click());
        Text(rect, caption, new Vector2(width - 36, 55), Vector2.zero, 34);
        return button;
    }

    TMP_Text Text(Transform parent, string value, Vector2 size, Vector2 position, float fontSize)
    {
        var label = Rect("Label", parent, size, position).gameObject.AddComponent<TextMeshProUGUI>();
        if (menuLabel && UiMenuFont.IsPrimary(menuLabel.font))
        {
            label.font = menuLabel.font;
            label.fontSharedMaterial = menuLabel.fontSharedMaterial;
        }
        else UiMenuFont.ApplyControl(label);
        label.richText = false;
        label.raycastTarget = false;
        label.alignment = TextAlignmentOptions.Center;
        label.enableAutoSizing = true;
        label.fontSizeMin = fontSize * .65f;
        label.fontSizeMax = fontSize;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.text = value;
        return label;
    }

    static RectTransform Rect(string name, Transform parent, Vector2 size, Vector2 position)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }
}
