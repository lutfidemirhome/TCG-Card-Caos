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
        public bool Online => true;
        public bool Busy => false;
        public bool InRoom { get; private set; }
        public bool IsHost { get; set; }
        public bool NeedsPassword { get; private set; }
        public bool RequiresPassword;
        public bool IsPrivate => false;
        public bool IsLocked => false;
        public string StatusKey => null;
        public ulong LocalId => IsHost ? 1UL : 2UL;
        public string DisplayName { get; set; } = "Mavi <TCG>";
        public ulong HostId => 1;
        public bool AllowJoin => true;
        public bool CanResume { get; set; }
        public int NewShopRequests;
        public ulong Removed;
        public bool CanReconnect => false;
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
        public void Host(bool inviteOnly, string password) => Assert.Fail();
        public void StartShop() => NewShopRequests++;
        public void SubmitPassword(string password) => Assert.Fail();
        public void Invite() => Assert.Fail();
        public void ToggleJoin() => Assert.Fail();
        public void RemovePlayer(ulong id) => Removed = id;
        public void Reconnect() => Assert.Fail();
        public void ContinueShop() => Assert.Fail();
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

    [UnityTest]
    public IEnumerator HostConfirmsReplacingShopAndRemovingUnreadyGuest()
    {
        room.IsHost = room.CanResume = true;
        room.Join(12);
        yield return null;
        Click(LocalizationKeys.CoopStart);
        yield return null;
        Click("load.confirm_no");
        yield return null;
        Assert.That(room.NewShopRequests, Is.Zero);
        Click(LocalizationKeys.CoopStart);
        yield return null;
        Click("load.confirm_yes");
        yield return null;
        Assert.That(room.NewShopRequests, Is.EqualTo(1));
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
                if (row.key == LocalizationKeys.CoopBotNumber || row.key == LocalizationKeys.CoopCharacterNumber ||
                    row.key == LocalizationKeys.CoopOutfitNumber)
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
            yield return CheckScreen(LocalizationKeys.CoopTitle, "coop.character", "coop.browse", "coop.room_code", LocalizationKeys.CoopCreate);
            Click(LocalizationKeys.CoopCreate);
            yield return CheckScreen(LocalizationKeys.CoopPublic, LocalizationKeys.CoopPrivate, LocalizationKeys.CoopOptionalPassword);
            Click(LocalizationKeys.CoopBack);
            yield return null;
            room.RequiresPassword = true;
            Click("coop.browse");
            yield return CheckScreen("coop.browse", LocalizationKeys.CoopRefresh);
            ButtonWith("Public shop   1 / 4 · " + Localization.Get(LocalizationKeys.CoopLocked)).onClick.Invoke();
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
            ButtonWith("Public shop   1 / 4").onClick.Invoke();
            yield return null;
            Click("coop.character");
            yield return null;
            var preview = menu.GetComponentInChildren<CoopAvatarPreview>();
            var arrows = menu.GetComponentsInChildren<Button>()
                .Where(b => b.GetComponentInChildren<TMP_Text>()?.text == "›")
                .OrderByDescending(b => ((RectTransform)b.transform).anchoredPosition.y).ToArray();
            foreach (var arrow in arrows) arrow.onClick.Invoke();
            int character = (CoopAppearance.Character(CoopAppearance.Selected) + 1) % CoopAppearance.Characters + 1;
            int outfit = (CoopAppearance.Outfit(CoopAppearance.Selected) + 1) % CoopAppearance.Outfits + 1;
            for (int i = 0; i < GameLanguages.Count; i++)
            {
                Localization.SetLanguagePreview((GameLanguage)i);
                yield return null;
                Assert.That(menu.GetComponentInChildren<CoopAvatarPreview>(), Is.SameAs(preview));
                Assert.That(ButtonWith(Localization.Get(LocalizationKeys.CoopTitle)), Is.Not.Null);
                var labels = menu.GetComponentInChildren<CoopLobbyPanel>().transform.Find("Co-op").GetComponentsInChildren<TMP_Text>();
                var captions = labels.Select(label => label.text).ToArray();
                foreach (string key in new[] { "coop.character", "coop.members", "coop.rotate", "coop.apply_look", LocalizationKeys.CoopBack })
                    Assert.That(captions, Does.Contain(Localization.Get(key)), key + " / " + (GameLanguage)i);
                Assert.That(captions, Does.Contain(Localization.Format(LocalizationKeys.CoopCharacterNumber, character)));
                Assert.That(captions, Does.Contain(Localization.Format(LocalizationKeys.CoopOutfitNumber, outfit)));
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
    public IEnumerator WardrobeSavesOnlyOnConfirmAndReopensFromLobby()
    {
        byte original = CoopAppearance.Selected;
        const string preference = "coop.appearance.v1";
        bool hadPreference = PlayerPrefs.HasKey(preference);
        try
        {
            Click("coop.character");
            yield return null;
            var name = menu.GetComponentsInChildren<TMP_Text>().Single(t => t.text == room.DisplayName);
            Assert.That(name.richText, Is.False);
            room.DisplayName = "Mavi 星";
            CoopSession.Notify();
            yield return null;
            Assert.That(name.text, Is.EqualTo(room.DisplayName));
            var next = menu.GetComponentsInChildren<Button>()
                .Where(b => b.GetComponentInChildren<TMP_Text>()?.text == "›")
                .OrderByDescending(b => ((RectTransform)b.transform).anchoredPosition.y).ToArray();
            next[0].onClick.Invoke();
            Click(LocalizationKeys.CoopBack);
            yield return null;
            Assert.That(CoopAppearance.Selected, Is.EqualTo(original));

            Click("coop.character");
            yield return null;
            next = menu.GetComponentsInChildren<Button>()
                .Where(b => b.GetComponentInChildren<TMP_Text>()?.text == "›").ToArray();
            foreach (var button in next) button.onClick.Invoke();
            byte expected = CoopAppearance.Encode((CoopAppearance.Character(original) + 1) % CoopAppearance.Characters,
                (CoopAppearance.Outfit(original) + 1) % CoopAppearance.Outfits);
            Click("coop.apply_look");
            yield return null;
            Assert.That(PlayerPrefs.GetInt(preference), Is.EqualTo(expected));
            Click("coop.browse");
            yield return null;
            ButtonWith("Public shop   1 / 4").onClick.Invoke();
            yield return null;
            Click("coop.character");
            yield return null;
            Assert.That(Object.FindAnyObjectByType<CoopAvatarView>().Appearance, Is.EqualTo(expected));
            Assert.That(menu.GetComponentsInChildren<TMP_Text>().Any(t => t.text == room.Members[0]), Is.True);
            Click(LocalizationKeys.CoopBack);
            yield return null;
            Assert.That(room.InRoom, Is.True);
        }
        finally
        {
            CoopAppearance.Save(original);
            if (!hadPreference) { PlayerPrefs.DeleteKey(preference); PlayerPrefs.Save(); }
        }
    }

    [UnityTest]
    public IEnumerator BrowseJoinReadyAndLeave()
    {
        Click("coop.browse");
        yield return null;
        Assert.That(room.Searches, Is.EqualTo(1));
        ButtonWith("Public shop   1 / 4").onClick.Invoke();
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
        string label = "Public shop   1 / 4 · " + Localization.Get(LocalizationKeys.CoopLocked);
        ButtonWith(label).onClick.Invoke();
        yield return null;
        Assert.That(room.NeedsPassword, Is.True);
        Click(LocalizationKeys.CoopBack);
        yield return null;
        Assert.That(room.NeedsPassword, Is.False);
        Assert.That(room.Searches, Is.EqualTo(2));
        Assert.That(ButtonWith(label).interactable, Is.True);
    }

    [UnityTest]
    public IEnumerator PasteCodeAndInviteAnOnlineFriend()
    {
        var input = menu.GetComponentsInChildren<TMP_InputField>().Single();
        Assert.That(ButtonWith(Localization.Get(LocalizationKeys.CoopJoin)).interactable, Is.False);
        input.text = room.RoomCode;
        Click(LocalizationKeys.CoopJoin);
        yield return null;
        Click(LocalizationKeys.CoopInvite);
        yield return null;
        ButtonWith("Friend").onClick.Invoke();
        yield return null;
        Assert.That(room.Invited, Is.EqualTo(3UL));
        Assert.That(ButtonWith("Friend  · " + Localization.Get("coop.invited")).interactable, Is.False);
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
