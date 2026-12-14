using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public class CoopLobbyNavigationTests
{
    sealed class GuestRoom : ICoopRooms, ICoopPlayerProfile, ICoopRoomControls, ICoopRoomInvites
    {
        public bool Online { get; set; } = true;
        public bool Busy => false;
        public bool InRoom { get; private set; }
        public bool IsHost { get; set; }
        public bool NeedsPassword { get; private set; }
        public bool RequiresPassword;
        public bool IsPrivate { get; private set; }
        public bool IsLocked { get; private set; }
        public string HostedPassword, SubmittedPassword;
        public int SteamInviteRequests;
        public string StatusKey { get; private set; }
        public void RejectEntry(string reason) { NeedsPassword = false; StatusKey = reason; CoopSession.Notify(); }
        public ulong LocalId => IsHost ? 1UL : 2UL;
        public string DisplayName { get; set; } = "Mavi <TCG>";
        public ulong HostId => 1;
        public bool AllowJoin => true;
        public System.DateTime? SavedShopTime { get; set; }
        public CoopShopStart? HostedShop;
        public int StartRequests;
        public ulong Removed;
        public bool CanReconnect { get; set; }
        public string RoomCode => "00000001-12345678-00000001";
        public IReadOnlyList<ulong> Players => new ulong[] { 1, 2 };
        public IReadOnlyList<string> Members => new[] { "Host", "Guest" };
        readonly List<CoopRoomInfo> results = new List<CoopRoomInfo>();
        public IReadOnlyList<CoopRoomInfo> PublicRooms => results;
        public int Searches;
        public bool GuestReady;
        public ulong Invited;
        public bool Ready(ulong id) => id == HostId ? !IsHost : GuestReady;
        public void ToggleReady() { GuestReady = !GuestReady; CoopSession.Notify(); }
        public void Search()
        {
            Searches++;
            results.Clear();
            results.Add(new CoopRoomInfo(12, "Public shop", 1, 4, RequiresPassword));
            CoopSession.Notify();
        }
        public void Join(ulong lobby)
        {
            Assert.That(lobby, Is.EqualTo(12));
            NeedsPassword = RequiresPassword;
            InRoom = !NeedsPassword;
            CoopSession.Notify();
        }
        public void JoinByCode(string code) { Assert.That(code, Is.EqualTo(RoomCode)); Join(12); }
        public void GetOnlineFriends(List<CoopFriend> friends) { friends.Clear(); friends.Add(new CoopFriend(3, "Friend")); }
        public bool InviteFriend(ulong id) { Invited = id; return true; }
        public void Leave() { InRoom = GuestReady = NeedsPassword = false; results.Clear(); CoopSession.Notify(); }
        public void Host(bool inviteOnly, string password, CoopShopStart shop)
        {
            HostedShop = shop;
            IsPrivate = inviteOnly;
            IsLocked = !string.IsNullOrEmpty(password);
            HostedPassword = password;
        }
        public void ConfirmHostedRoom() { IsHost = InRoom = true; CoopSession.Notify(); }
        public void StartShop() => StartRequests++;
        public void SubmitPassword(string password)
        {
            Assert.That(NeedsPassword, Is.True);
            SubmittedPassword = password;
            NeedsPassword = false;
            InRoom = true;
            CoopSession.Notify();
        }
        public void Invite() => SteamInviteRequests++;
        public void ToggleJoin() => Assert.Fail();
        public void RemovePlayer(ulong id) => Removed = id;
        public void Reconnect() => Assert.Fail();
    }

    sealed class StoredAppearance : System.IDisposable
    {
        const string Selected = "coop.appearance.v1", Legacy = "coop.wardrobe.v1", Profiles = "coop.characters.v2";
        readonly int originalSelected = PlayerPrefs.GetInt(Selected,-1);
        readonly string originalLegacy = ReadString(Legacy), originalProfiles = ReadString(Profiles);
        static string ReadString(string key) => PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
        static void RestoreString(string key, string value)
        {
            if (value == null) PlayerPrefs.DeleteKey(key);
            else PlayerPrefs.SetString(key,value);
        }
        public void Dispose()
        {
            if (originalSelected < 0) PlayerPrefs.DeleteKey(Selected);
            else PlayerPrefs.SetInt(Selected,originalSelected);
            RestoreString(Legacy,originalLegacy);
            RestoreString(Profiles,originalProfiles);
            PlayerPrefs.Save();
            CoopAppearance.Load();
        }
    }

    GuestRoom room;
    MainMenuView menu;
    Scene previousScene;
    ICoopRooms previousRooms;

    [UnitySetUp]
    public IEnumerator OpenMultiplayer()
    {
        previousScene = SceneManager.GetActiveScene();
        previousRooms = CoopSession.Rooms;
        yield return SceneManager.LoadSceneAsync(GameScenes.MainMenu, LoadSceneMode.Additive);
        var scene = SceneManager.GetSceneByName(GameScenes.MainMenu);
        SceneManager.SetActiveScene(scene);
        menu = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<MainMenuView>(true)).Single();
        room = new GuestRoom();
        CoopSession.SetRooms(room);
        var entry = menu.GetComponentsInChildren<Button>().Single(b => b.name == "Button_Coop");
        Assert.That(entry.GetComponentInChildren<TMP_Text>().text, Is.EqualTo(Localization.Get(LocalizationKeys.CoopTitle)));
        entry.onClick.Invoke();
        yield return null;
        Assert.That(room.Searches, Is.Zero);
    }

    Button ButtonWith(string text) => menu.GetComponentsInChildren<Button>()
        .Single(b => b.GetComponentInChildren<TMP_Text>()?.text == text);
    void Click(string key) => ButtonWith(Localization.Get(key)).onClick.Invoke();

    Button PublicRoomCard(bool locked = false)
    {
        var list = menu.GetComponentsInChildren<ScrollRect>().Single(scroll => scroll.name == "Room list");
        var row = list.content.GetComponentsInChildren<Button>().Single(button =>
            button.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "Public shop"));
        var captions = row.GetComponentsInChildren<TMP_Text>().Select(label => label.text).ToArray();
        Assert.That(captions, Does.Contain(Localization.Format("coop.room_players", 1, 4)));
        Assert.That(captions.Contains(Localization.Get(LocalizationKeys.CoopLocked)), Is.EqualTo(locked));
        return row;
    }

    [UnityTest]
    public IEnumerator OfflineLobbyShowsSteamStatusAndOnlyCharacterAndBackAreActionable()
    {
        room.Online = false;
        var overlay = menu.GetComponentInChildren<CoopLobbyPanel>().transform.Find("Co-op");
        foreach (var service in new ICoopRooms[] { room, null })
        {
            CoopSession.SetRooms(service);
            yield return null;
            var enabled = overlay.GetComponentsInChildren<Button>().Where(b => b.IsInteractable());
            Assert.That(enabled.Select(b => b.GetComponentInChildren<TMP_Text>().text), Is.EquivalentTo(new[] {
                Localization.Get("coop.select_character"), Localization.Get(LocalizationKeys.CoopBack)
            }));
            Assert.That(overlay.GetComponentsInChildren<TMP_Text>().Any(label =>
                label.text == Localization.Get(LocalizationKeys.CoopOffline)), Is.True);
            Assert.That(overlay.GetComponentInChildren<TMP_InputField>().interactable, Is.False);
            Assert.That(CoopSession.InShop, Is.False);
        }
    }

    [UnityTest]
    public IEnumerator HostSubmitsVisibilityAndOptionalPasswordAndWaitsForTheRoom()
    {
        foreach (bool inviteOnly in new[] { true, false })
        {
            Click(LocalizationKeys.CoopCreate);
            yield return null;
            if (inviteOnly)
            {
                Click(LocalizationKeys.CoopPrivate);
                yield return null;
                menu.GetComponentInChildren<TMP_InputField>().text = "lobby-42";
            }
            Click(LocalizationKeys.CoopCreate);
            yield return null;
            Assert.That(room.IsPrivate, Is.EqualTo(inviteOnly));
            Assert.That(room.HostedPassword, Is.EqualTo(inviteOnly ? "lobby-42" : string.Empty));
            Assert.That(ButtonWith(Localization.Get(LocalizationKeys.CoopCreate)), Is.Not.Null);
            Assert.That(room.InRoom || CoopSession.InShop, Is.False);
            room.ConfirmHostedRoom();
            yield return null;
            Assert.That(ButtonWith(Localization.Get(LocalizationKeys.CoopInvite)), Is.Not.Null);
            Click(LocalizationKeys.CoopLeave);
            yield return null;
        }
    }

    [UnityTest]
    public IEnumerator ExistingSaveIsSelectedOnHomeBeforeHosting()
    {
        Assert.That(menu.GetComponentsInChildren<TMP_Text>().Any(t => t.text == Localization.Get("coop.my_saved_game")), Is.False);
        var savedAt = new System.DateTime(2026, 10, 4, 19, 45, 0);
        room.SavedShopTime = savedAt;
        room.CanReconnect = true;
        CoopSession.Notify();
        yield return null;
        var originalLanguage = Localization.CurrentLanguage;
        try
        {
            for (int i = 0; i < GameLanguages.Count; i++)
            {
                Localization.SetLanguagePreview((GameLanguage)i);
                yield return null;
                var saved = ButtonWith(Localization.Get("coop.my_saved_game"));
                var labels = saved.GetComponentsInChildren<TMP_Text>();
                foreach (var label in labels)
                {
                    label.ForceMeshUpdate();
                    Assert.That(label.isTextTruncated, Is.False, label.text);
                }
                var culture = System.Globalization.CultureInfo.GetCultureInfo(GameLanguages.GetCultureCode((GameLanguage)i));
                Assert.That(labels.Select(label => label.text), Does.Contain(savedAt.ToString("g", culture)));
                var reconnect = ButtonWith(Localization.Get("coop.reconnect"));
                Assert.That(reconnect.IsInteractable(), Is.True);
                Assert.That(((RectTransform)saved.transform).anchoredPosition.y,
                    Is.GreaterThan(((RectTransform)reconnect.transform).anchoredPosition.y + 66));
            }
        }
        finally { Localization.SetLanguagePreview(originalLanguage); }
        yield return null;
        Click("coop.my_saved_game");
        yield return null;
        Click(LocalizationKeys.CoopPrivate);
        yield return null;
        menu.GetComponentInChildren<TMP_InputField>().text = "resume-42";
        Click("coop.continue");
        Assert.That(room.HostedShop, Is.EqualTo(CoopShopStart.Resume));
        Assert.That(room.HostedPassword, Is.EqualTo("resume-42"));
        Assert.That(room.IsPrivate, Is.True);
        Assert.That(room.StartRequests, Is.Zero);
        room.ConfirmHostedRoom();
        yield return null;
        Assert.That(menu.GetComponentsInChildren<TMP_Text>().Any(t => t.text == Localization.Get("coop.continue")), Is.False);
        Click("coop.ready");
        Assert.That(room.StartRequests, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator HostConfirmsNewGameBeforeCreatingRoomAndMayRemoveUnreadyGuest()
    {
        room.SavedShopTime = System.DateTime.Now;
        CoopSession.Notify();
        yield return null;
        Click(LocalizationKeys.CoopCreate);
        yield return null;
        Assert.That(menu.GetComponentsInChildren<TMP_Text>().Any(t => t.text == Localization.Get("coop.continue")), Is.False);
        Click(LocalizationKeys.CoopCreate);
        yield return null;
        Click("load.confirm_no");
        yield return null;
        Assert.That(room.HostedShop, Is.Null);
        Click(LocalizationKeys.CoopCreate);
        yield return null;
        Click("load.confirm_yes");
        Assert.That(room.HostedShop, Is.EqualTo(CoopShopStart.ReplaceSave));
        room.ConfirmHostedRoom();
        yield return null;
        Assert.That(room.StartRequests, Is.Zero);
        Assert.That(menu.GetComponentsInChildren<TMP_Text>().Any(t => t.text == Localization.Get("coop.my_saved_game")), Is.False);
        Click("coop.remove");
        yield return null;
        Click("load.confirm_no");
        yield return null;
        Assert.That(room.Removed, Is.Zero);
        Click("coop.remove");
        yield return null;
        room.GuestReady = true;
        CoopSession.Notify();
        yield return null;
        Assert.That(room.Removed, Is.Zero);
        room.GuestReady = false;
        CoopSession.Notify();
        yield return null;
        Click("coop.remove");
        yield return null;
        Click("load.confirm_yes");
        Assert.That(room.Removed, Is.EqualTo(2UL));
    }

    [Test]
    public void EveryCoopTranslationHasAllShippingLanguagesAndRenderableGlyphs()
    {
        var table = Resources.Load<LocalizationTable>(LocalizationTable.ResourcePath);
        var font = UiMenuFont.Font;
        Assert.That(font.name, Is.EqualTo("Baloo2-ExtraBold SDF"));
        // Check dynamic glyph coverage without baking every translation into the editor's font atlases.
        var faces = new[] { font }.Concat(font.fallbackFontAssetTable).Where(face => face != null).ToArray();
        var checkedGlyphs = new HashSet<char>();
        var keys = new HashSet<string>();
        foreach (var row in table.Entries.Where(row => row.key.StartsWith("coop.")))
        {
            Assert.That(keys.Add(row.key), Is.True, row.key);
            Assert.That(row.values.Length, Is.EqualTo(GameLanguages.Count), row.key);
            for (int i = 0; i < GameLanguages.Count; i++)
            {
                string context = row.key + " / " + (GameLanguage)i;
                Assert.That(string.IsNullOrWhiteSpace(row.values[i]), Is.False, context);
                string text = table.Get(row.key, (GameLanguage)i);
                if (row.key == LocalizationKeys.CoopBotNumber || row.key == LocalizationKeys.CoopCharacterNumber)
                    Assert.That(string.Format(text, 3), Does.Contain("3"), context);
                foreach (char glyph in text)
                    if (!char.IsWhiteSpace(glyph) && checkedGlyphs.Add(glyph))
                        Assert.That(font.HasCharacter(glyph, searchFallbacks: true) || faces.Any(face =>
                            face.atlasPopulationMode == AtlasPopulationMode.Dynamic && face.sourceFontFile && face.sourceFontFile.HasCharacter(glyph)),
                            Is.True, context + " U+" + ((int)glyph).ToString("X4"));
            }
        }
        Assert.That(keys, Does.Contain(LocalizationKeys.CoopTitle));
    }

    [UnityTest]
    public IEnumerator RoomControlsUseTranslatedCaptionsThatFit()
    {
        var original = Localization.CurrentLanguage;
        var overlay = menu.GetComponentInChildren<CoopLobbyPanel>().transform.Find("Co-op");
        IEnumerator CheckScreen(params string[] keys)
        {
            for (int i = 0; i < GameLanguages.Count; i++)
            {
                Localization.SetLanguagePreview((GameLanguage)i);
                yield return null;
                var labels = overlay.GetComponentsInChildren<TMP_Text>();
                foreach (var key in keys)
                    Assert.That(labels.Any(label => label.text == Localization.Get(key)), Is.True, key + " / " + (GameLanguage)i);
                foreach (var label in labels)
                {
                    Assert.That(label.font, Is.SameAs(UiMenuFont.Font), label.text);
                    label.ForceMeshUpdate();
                    Assert.That(label.isTextTruncated, Is.False, (GameLanguage)i + " / " + label.text);
                }
            }
        }
        try
        {
            yield return CheckScreen(LocalizationKeys.CoopTitle, "coop.select_character", "coop.browse", "coop.room_code", LocalizationKeys.CoopCreate);
            Click(LocalizationKeys.CoopCreate);
            yield return CheckScreen(LocalizationKeys.CoopPublic, LocalizationKeys.CoopPrivate, LocalizationKeys.CoopOptionalPassword);
            Click(LocalizationKeys.CoopBack);
            yield return null;
            room.RequiresPassword = true;
            Click("coop.browse");
            yield return CheckScreen("coop.browse", LocalizationKeys.CoopRefresh);
            PublicRoomCard(locked: true).onClick.Invoke();
            yield return CheckScreen(LocalizationKeys.CoopPassword, LocalizationKeys.CoopLocked, LocalizationKeys.CoopJoin);
        }
        finally { Localization.SetLanguagePreview(original); }
    }

    [UnityTest]
    public IEnumerator MultiplayerAndWardrobeFollowEveryLanguageWithTheMenuFont()
    {
        var original = Localization.CurrentLanguage;
        try
        {
            Click("coop.browse");
            yield return null;
            PublicRoomCard().onClick.Invoke();
            yield return null;
            Click("coop.character");
            yield return null;
            var preview = menu.GetComponentInChildren<CoopAvatarPreview>();
            ButtonWith("›").onClick.Invoke();
            int character = CoopAppearance.DisplayNumber(CoopAppearance.Selected) % CoopAppearance.Characters + 1;
            for (int i = 0; i < GameLanguages.Count; i++)
            {
                Localization.SetLanguagePreview((GameLanguage)i);
                yield return null;
                Assert.That(menu.GetComponentInChildren<CoopAvatarPreview>(), Is.SameAs(preview));
                Assert.That(ButtonWith(Localization.Get(LocalizationKeys.CoopTitle)), Is.Not.Null);
                var labels = menu.GetComponentInChildren<CoopLobbyPanel>().transform.Find("Co-op").GetComponentsInChildren<TMP_Text>();
                var captions = labels.Select(label => label.text).ToArray();
                foreach (string key in new[] { "coop.character", "wardrobe.customize", "coop.members", "coop.apply_look", LocalizationKeys.CoopBack })
                    Assert.That(captions, Does.Contain(Localization.Get(key)), key + " / " + (GameLanguage)i);
                var rotationHint = menu.GetComponentsInChildren<Image>().Single(image => image.name == "Horizontal rotation hint");
                Assert.That(rotationHint.sprite, Is.SameAs(Resources.Load<Sprite>("UI/Wardrobe/RotateHorizontal")));
                Assert.That(rotationHint.sprite, Is.Not.Null);
                Assert.That(captions, Does.Contain(Localization.Format(LocalizationKeys.CoopCharacterNumber, character)));
                Assert.That(captions.Count(text => text == "‹"), Is.EqualTo(1));
                Assert.That(captions.Count(text => text == "›"), Is.EqualTo(1));
                Assert.That(captions, Does.Contain(room.DisplayName));
                Assert.That(captions, Does.Contain(room.Members[0]));
                foreach (var label in labels)
                {
                    Assert.That(label.font, Is.SameAs(UiMenuFont.Font), label.text);
                    label.ForceMeshUpdate();
                    Assert.That(label.isTextTruncated, Is.False, (GameLanguage)i + " / " + label.text);
                }
            }
            Click(LocalizationKeys.CoopBack);
            yield return null;
            Click(LocalizationKeys.CoopInvite);
            yield return null;
            for (int i = 0; i < GameLanguages.Count; i++)
            {
                Localization.SetLanguagePreview((GameLanguage)i);
                yield return null;
                var button = ButtonWith(Localization.Get(LocalizationKeys.CoopInviteSteam));
                var caption = button.GetComponentInChildren<TMP_Text>();
                caption.ForceMeshUpdate();
                Assert.That(caption.font, Is.SameAs(UiMenuFont.Font));
                Assert.That(caption.isTextTruncated, Is.False, caption.text);
                Assert.That(ButtonWith("Friend"), Is.Not.Null);
            }
        }
        finally { Localization.SetLanguagePreview(original); }
    }

    [UnityTest]
    public IEnumerator WardrobeCameraFollowsTheLastSelectionAndKeepsTheDragAngle()
    {
        Click("coop.select_character");
        yield return null;
        var preview = menu.GetComponentInChildren<CoopAvatarPreview>();
        var portrait = GameObject.Find("Portrait camera").GetComponent<Camera>();
        var rig = GameObject.Find("Wardrobe studio").GetComponentInChildren<Animator>();
        float fullSize = portrait.orthographicSize;
        float overviewHeight = portrait.transform.position.y;
        float oldTimeScale = Time.timeScale;
        void Press(string name) => menu.GetComponentsInChildren<Button>().Single(b => b.name == name).onClick.Invoke();
        var settle = new WaitForSecondsRealtime(.4f);
        try
        {
            Time.timeScale = 0f;
            Click("wardrobe.customize");
            Press("Next Hair");
            Press("Next Eyes");
            Assert.That(portrait.orthographicSize, Is.EqualTo(fullSize), "The first frame should not snap.");
            yield return settle;
            float eyesSize = portrait.orthographicSize;
            Assert.That(eyesSize, Is.LessThan(fullSize * .35f));
            Assert.That(portrait.transform.position.y, Is.GreaterThan(overviewHeight));
            var drag = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                { delta = Vector2.right * 95f, button = UnityEngine.EventSystems.PointerEventData.InputButton.Left };
            var initialRotation = portrait.transform.rotation;
            preview.OnBeginDrag(drag);
            preview.OnDrag(drag);
            preview.OnEndDrag(drag);
            var rotated = portrait.transform.rotation;
            Assert.That(Quaternion.Angle(initialRotation, rotated), Is.GreaterThan(8f));
            Vector3 head = portrait.WorldToViewportPoint(rig.GetBoneTransform(HumanBodyBones.Head).position);
            Assert.That(head.x, Is.InRange(.15f,.85f));
            Assert.That(head.y, Is.InRange(.05f,.85f));
            CoopSession.Notify();
            yield return null;
            Assert.That(portrait.orthographicSize, Is.EqualTo(eyesSize).Within(.001f));
            Click("wardrobe.clothes");
            Press("Next Top");
            Click("wardrobe.outfits");
            Press("Next Shoes");
            yield return settle;
            Assert.That(portrait.transform.position.y, Is.LessThan(overviewHeight - .3f));
            foreach (var foot in new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
            {
                var point = portrait.WorldToViewportPoint(rig.GetBoneTransform(foot).position);
                Assert.That(point.x, Is.InRange(.05f,.95f));
                Assert.That(point.y, Is.InRange(.05f,.95f));
            }
            Assert.That(Quaternion.Angle(rotated, portrait.transform.rotation), Is.LessThan(.01f));
            Click(LocalizationKeys.CoopBack);
            yield return settle;
            Assert.That(portrait.orthographicSize, Is.EqualTo(fullSize).Within(.001f));
            Assert.That(portrait.transform.position.y, Is.EqualTo(overviewHeight).Within(.001f));
        }
        finally { Time.timeScale = oldTimeScale; }
    }

    [UnityTest]
    public IEnumerator ClothingDetailsPreviewCancelSaveAndTranslateOnEveryPage()
    {
        var original = CoopAppearance.Wardrobe;
        using var stored = new StoredAppearance();
        var language = Localization.CurrentLanguage;
        try
        {
            Click("coop.select_character");
            yield return null;
            Click("wardrobe.customize");
            var root = menu.GetComponentsInChildren<RectTransform>().Single(r => r.name == "Clothing options");
            var preview = menu.GetComponentInChildren<CoopAvatarPreview>();
            Button Next(Transform parent) => parent.GetComponentsInChildren<Button>()
                .First(b => b.GetComponentInChildren<TMP_Text>().text == "›");
            Next(root.Find("Option 1")).onClick.Invoke();
            var expected = original.With(CoopStyleSlot.Skin,(original.Get(CoopStyleSlot.Skin)+1)%9);
            Assert.That(Object.FindAnyObjectByType<CoopAvatarView>().Wardrobe, Is.EqualTo(expected));
            var order = new[] { ("wardrobe.accessories", "Hat", 6), ("wardrobe.clothes", "Top", 4),
                ("wardrobe.body", "Face", 5), ("wardrobe.outfits", "Suit", 4) };
            foreach (var (category, firstSlot, count) in order)
            {
                Click(category);
                Assert.That(root.Find("Option 0").GetComponentsInChildren<Button>().Any(b => b.name == "Next " + firstSlot));
                Assert.That(root.GetComponentsInChildren<RectTransform>().Count(t => t.name.StartsWith("Option ")), Is.EqualTo(count));
                Assert.That(root.Find("Option 1/Color"), Is.Null);
                Assert.That(Object.FindAnyObjectByType<CoopAvatarView>().Wardrobe, Is.EqualTo(expected));
                for (int i = 0; i < GameLanguages.Count; i++)
                {
                    Localization.SetLanguagePreview((GameLanguage)i);
                    yield return null;
                    Assert.That(menu.GetComponentInChildren<CoopAvatarPreview>(), Is.SameAs(preview));
                    foreach (var (key, _, _) in order)
                    {
                        var tab = ButtonWith(Localization.Get(key));
                        Assert.That(tab.transform.Find("Icon").GetComponent<Image>().sprite, Is.Not.Null);
                        Assert.That(tab.image.overrideSprite == tab.image.sprite, Is.EqualTo(key == category));
                    }
                    foreach (var label in root.GetComponentsInChildren<TMP_Text>())
                    {
                        Assert.That(label.font, Is.SameAs(UiMenuFont.Font));
                        label.ForceMeshUpdate();
                        Assert.That(label.isTextTruncated, Is.False, i+" / "+label.text);
                        Assert.That(label.text, Does.Not.StartWith("wardrobe."));
                    }
                }
            }
            Click(LocalizationKeys.CoopBack);
            Click(LocalizationKeys.CoopBack);
            yield return null;
            Assert.That(CoopAppearance.Wardrobe, Is.EqualTo(original));
            Click("coop.select_character");
            yield return null;
            Click("wardrobe.customize");
            root = menu.GetComponentsInChildren<RectTransform>().Single(r => r.name == "Clothing options");
            Next(root.Find("Option 1")).onClick.Invoke();
            Click("coop.apply_look");
            yield return null;
            Assert.That(CoopAppearance.Wardrobe, Is.EqualTo(expected));
            CoopAppearance.Load();
            Assert.That(CoopAppearance.Wardrobe, Is.EqualTo(expected));
            Click("coop.select_character");
            yield return null;
            Assert.That(Object.FindAnyObjectByType<CoopAvatarView>().Wardrobe, Is.EqualTo(expected));
        }
        finally
        {
            Localization.SetLanguagePreview(language);
        }
    }

    [UnityTest]
    public IEnumerator CharacterArrowsKeepSeparateDraftsAndMigrateOnlyTheActiveLegacyLook()
    {
        using var stored = new StoredAppearance();
        var old = new CoopWardrobe().With(CoopStyleSlot.Hair, 21).With(CoopStyleSlot.Skin, 6);
        PlayerPrefs.DeleteKey("coop.characters.v2");
        PlayerPrefs.SetInt("coop.appearance.v1", CoopAppearance.Encode(0, 1));
        PlayerPrefs.SetString("coop.wardrobe.v1", old.Serialize());
        CoopAppearance.Load();
        for (int i = 1; i < CoopAppearance.Characters; i++)
        {
            Assert.That(CoopAppearance.SavedWardrobe(i).Empty, Is.True);
            Assert.That(CoopAppearance.SavedAppearance(i), Is.EqualTo(CoopAppearance.Encode(i, 0)));
        }
        CoopWardrobe Preview() => Object.FindAnyObjectByType<CoopAvatarView>().Wardrobe;
        void NextSkin()
        {
            var button = menu.GetComponentsInChildren<Button>().Single(b => b.name == "Next Skin");
            button.onClick.Invoke();
        }
        Click("coop.select_character");
        yield return null;
        Assert.That(Preview(), Is.EqualTo(old));
        Click("wardrobe.customize");
        NextSkin();
        var first = old.With(CoopStyleSlot.Skin, 7);
        Click(LocalizationKeys.CoopBack);
        ButtonWith("›").onClick.Invoke();
        Assert.That(Preview().Empty, Is.True);
        Click("wardrobe.customize");
        NextSkin();
        var second = new CoopWardrobe().With(CoopStyleSlot.Skin, 1);
        Click(LocalizationKeys.CoopBack);
        ButtonWith("‹").onClick.Invoke();
        Assert.That(Preview(), Is.EqualTo(first));
        ButtonWith("›").onClick.Invoke();
        Assert.That(Preview(), Is.EqualTo(second));
        Click("coop.apply_look");
        yield return null;
        CoopAppearance.Load();
        Assert.That(CoopAppearance.Character(CoopAppearance.Selected), Is.EqualTo(1));
        Assert.That(CoopAppearance.Wardrobe, Is.EqualTo(second));
        Assert.That(CoopAppearance.SavedWardrobe(0), Is.EqualTo(first));
        Assert.That(CoopAppearance.SavedAppearance(0), Is.EqualTo(CoopAppearance.Encode(0, 1)));
        Click("coop.select_character");
        yield return null;
        Click("wardrobe.customize");
        Click("wardrobe.restore");
        Click(LocalizationKeys.CoopBack);
        ButtonWith("‹").onClick.Invoke();
        Assert.That(Preview(), Is.EqualTo(first));
        Click(LocalizationKeys.CoopBack);
        yield return null;
        Assert.That(CoopAppearance.Wardrobe, Is.EqualTo(second), "Cancelling must discard the draft reset.");
        Click("coop.select_character");
        yield return null;
        Click("wardrobe.customize");
        Click("wardrobe.restore");
        Click("coop.apply_look");
        yield return null;
        CoopAppearance.Load();
        Assert.That(CoopAppearance.Wardrobe.Empty, Is.True);
        Assert.That(CoopAppearance.SavedWardrobe(0), Is.EqualTo(first));
    }

    [UnityTest]
    public IEnumerator WardrobeSavesOnlyOnConfirmAndReopensFromLobby()
    {
        byte original = CoopAppearance.Selected;
        var originalStyle = CoopAppearance.Wardrobe;
        const string preference = "coop.appearance.v1";
        using var stored = new StoredAppearance();
        byte previousLook = CoopAppearance.Encode(CoopAppearance.Character(original), 1);
        CoopAppearance.Save(previousLook, originalStyle);
        Click("coop.select_character");
        yield return null;
        var name = menu.GetComponentsInChildren<TMP_Text>().Single(t => t.text == room.DisplayName);
        Assert.That(name.richText, Is.False);
        room.DisplayName = "Mavi 星";
        CoopSession.Notify();
        yield return null;
        Assert.That(name.text, Is.EqualTo(room.DisplayName));
        ButtonWith("›").onClick.Invoke();
        Click(LocalizationKeys.CoopBack);
        yield return null;
        Assert.That(CoopAppearance.Selected, Is.EqualTo(previousLook));

        Click("coop.select_character");
        yield return null;
        ButtonWith("›").onClick.Invoke();
        int nextCharacter = (CoopAppearance.Character(previousLook) + 1) % CoopAppearance.Characters;
        byte expected = CoopAppearance.SavedAppearance(nextCharacter);
        var expectedStyle = CoopAppearance.SavedWardrobe(nextCharacter);
        Click("coop.apply_look");
        yield return null;
        Assert.That(PlayerPrefs.GetInt(preference), Is.EqualTo(expected));
        Assert.That(CoopAppearance.Wardrobe, Is.EqualTo(expectedStyle));
        Assert.That(CoopAppearance.SavedAppearance(CoopAppearance.Character(previousLook)), Is.EqualTo(previousLook));
        Click("coop.browse");
        yield return null;
        PublicRoomCard().onClick.Invoke();
        yield return null;
        Click("coop.character");
        yield return null;
        Assert.That(Object.FindAnyObjectByType<CoopAvatarView>().Appearance, Is.EqualTo(expected));
        Assert.That(menu.GetComponentsInChildren<TMP_Text>().Any(t => t.text == room.Members[0]), Is.True);
        Click(LocalizationKeys.CoopBack);
        yield return null;
        Assert.That(room.InRoom, Is.True);
    }

    [UnityTest]
    public IEnumerator BrowseJoinReadyAndLeave()
    {
        Click("coop.browse");
        yield return null;
        Assert.That(room.Searches, Is.EqualTo(1));
        PublicRoomCard().onClick.Invoke();
        yield return null;
        Assert.That(menu.GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains(room.RoomCode)), Is.False);
        Click("coop.show_code");
        yield return null;
        Assert.That(ButtonWith(room.RoomCode), Is.Not.Null);
        Click("coop.ready");
        yield return null;
        Assert.That(room.GuestReady, Is.True);
        Click("coop.unready");
        yield return null;
        Click(LocalizationKeys.CoopLeave);
        yield return null;
        Assert.That(room.InRoom, Is.False);
        Assert.That(ButtonWith(Localization.Get("coop.browse")), Is.Not.Null);
    }

    [UnityTest]
    public IEnumerator BackFromPasswordReturnsToPopulatedRoomList()
    {
        room.RequiresPassword = true;
        Click("coop.browse");
        yield return null;
        PublicRoomCard(locked: true).onClick.Invoke();
        yield return null;
        Assert.That(room.NeedsPassword, Is.True);
        Click(LocalizationKeys.CoopBack);
        yield return null;
        Assert.That(room.NeedsPassword, Is.False);
        Assert.That(room.Searches, Is.EqualTo(2));
        Assert.That(PublicRoomCard(locked: true).interactable, Is.True);
    }

    [UnityTest]
    public IEnumerator ClosedRoomDismissesPasswordAndAllowsAnotherSelection()
    {
        room.RequiresPassword = true;
        Click("coop.browse");
        yield return null;
        PublicRoomCard(locked: true).onClick.Invoke();
        yield return null;
        Assert.That(menu.GetComponentsInChildren<TMP_InputField>().Single().contentType, Is.EqualTo(TMP_InputField.ContentType.Password));
        room.RejectEntry(LocalizationKeys.CoopRoomUnavailable);
        yield return null;
        Assert.That(menu.GetComponentsInChildren<TMP_InputField>(), Is.Empty);
        var original = Localization.CurrentLanguage;
        try
        {
            for (int i = 0; i < GameLanguages.Count; i++)
            {
                Localization.SetLanguagePreview((GameLanguage)i);
                yield return null;
                string caption = Localization.Get(LocalizationKeys.CoopRoomUnavailable);
                var label = menu.GetComponentsInChildren<TMP_Text>().First(t => t.text == caption);
                Assert.That(caption, Is.Not.EqualTo(LocalizationKeys.CoopRoomUnavailable));
                Assert.That(label.font, Is.SameAs(UiMenuFont.Font));
                label.ForceMeshUpdate();
                Assert.That(label.isTextTruncated, Is.False, caption);
            }
        }
        finally { Localization.SetLanguagePreview(original); }
        yield return null;
        Click(LocalizationKeys.CoopRefresh);
        yield return null;
        PublicRoomCard(locked: true).onClick.Invoke();
        yield return null;
        Assert.That(room.NeedsPassword, Is.True);
    }

    [UnityTest]
    public IEnumerator PasteCodeAndInviteAnOnlineFriend()
    {
        room.RequiresPassword = true;
        var input = menu.GetComponentsInChildren<TMP_InputField>().Single();
        Assert.That(ButtonWith(Localization.Get(LocalizationKeys.CoopJoin)).interactable, Is.False);
        input.text = room.RoomCode;
        Click(LocalizationKeys.CoopJoin);
        yield return null;
        Assert.That(room.NeedsPassword, Is.True);
        input = menu.GetComponentInChildren<TMP_InputField>();
        Assert.That(input.contentType, Is.EqualTo(TMP_InputField.ContentType.Password));
        input.text = "join-42";
        Click(LocalizationKeys.CoopJoin);
        yield return null;
        Assert.That(room.SubmittedPassword, Is.EqualTo("join-42"));
        Click(LocalizationKeys.CoopInvite);
        yield return null;
        Click(LocalizationKeys.CoopInviteSteam);
        Assert.That(room.SteamInviteRequests, Is.EqualTo(1));
        ButtonWith("Friend").onClick.Invoke();
        yield return null;
        Assert.That(room.Invited, Is.EqualTo(3UL));
        var invitedFriend = ButtonWith("Friend");
        Assert.That(invitedFriend.interactable, Is.False);
        Assert.That(invitedFriend.GetComponentsInChildren<TMP_Text>().Select(label => label.text),
            Does.Contain(Localization.Get("coop.invited")));
        Click(LocalizationKeys.CoopBack);
        yield return null;
        Assert.That(room.InRoom, Is.True);
    }

    [UnityTearDown]
    public IEnumerator CloseMenu()
    {
        CoopSession.ShowLobby(false);
        CoopSession.SetRooms(previousRooms);
        SceneManager.SetActiveScene(previousScene);
        yield return SceneManager.UnloadSceneAsync(GameScenes.MainMenu);
    }
}
