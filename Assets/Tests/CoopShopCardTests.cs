using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class CoopShopCardTests
{
    const ulong Host = 11, Guest = 22;
    readonly List<CoopCardMessage> delivered = new List<CoopCardMessage>();
    GameObject root;
    WorldCard first, second;
    WorldBoosterPack fixturePack;
    CardShelfSlot slot;
    CoopShopCards session;
    PlayerCardHand hand;

    [SetUp]
    public void SetUp()
    {
        delivered.Clear();
        session = null;
        root = new GameObject("Co-op fixture");
        if (!UnityEngine.Object.FindAnyObjectByType<AudioListener>()) root.AddComponent<AudioListener>();
        hand = PlayerCardHand.Instance;
        if (!hand) hand = root.AddComponent<PlayerCardHand>();
        var shelf = root.AddComponent<CardShelf>();
        var marker = new GameObject("Fixture slot");
        marker.transform.SetParent(root.transform, false);
        slot = marker.AddComponent<CardShelfSlot>();
        shelf.RefreshSlotCache();
        var art = CardCatalog.All.First(definition => definition.ShelfCategoryId == shelf.CategoryId
            && definition.ShelfSlotNumber == slot.SlotNumber);
        first = CardFactory.CreateWorldCard(Vector3.up, Quaternion.identity, art, 0);
        second = CardFactory.CreateWorldCard(Vector3.up + Vector3.right, Quaternion.identity, art, 0);
    }

    void StartSession(ulong local, bool synchronized = true)
    {
        session = new CoopShopCards(local, Host, new[] { Host, Guest },
            (_, message) => delivered.Add(message), _ => root.transform);
        if (local == Guest && synchronized)
            session.Receive(Host, new CoopCardMessage { Action = CoopCardAction.Progress });
    }

    [Test]
    public void LateGuestWaitsForMissingCardChangesBeforePickingUp()
    {
        StartSession(Guest, synchronized: false);
        var progress = new CoopCardMessage { Action = CoopCardAction.Progress, Revision = 2, Position = Vector3.one };
        session.Receive(Host, progress);
        Assert.That(session.RequestPickup(first), Is.False);
        var placement = new CoopCardMessage { Action = CoopCardAction.Ground, Card = Id(first), Revision = 2,
            Position = Vector3.up, Rotation = Quaternion.identity };
        session.Receive(Host, placement);
        Assert.That(session.ReadyForInteraction, Is.False);
        var earlier = placement;
        earlier.Revision = 1;
        earlier.Card = Id(second);
        session.Receive(Host, earlier);
        Assert.That(session.ReadyForInteraction, Is.False);
        session.Receive(Host, placement);
        Assert.That(session.ReadyForInteraction, Is.True);
        Assert.That(session.TryGetProgress(out var received) && received.cardsPlaced == 1, Is.True);
        Assert.That(session.RequestPickup(first), Is.True);
    }

    [TestCase(Host)]
    [TestCase(Guest)]
    public void LookingAtAGroundCardAndPressingInteractUsesTheRoomPickup(ulong local)
    {
        var cameraObject = new GameObject("Player view", typeof(Camera));
        cameraObject.transform.SetParent(hand.transform, false);
        cameraObject.transform.position = first.transform.position + Vector3.up * 2f;
        cameraObject.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        var interaction = cameraObject.AddComponent<InteractionController>();
        var frame = (Action<bool, bool, bool>)Delegate.CreateDelegate(typeof(Action<bool, bool, bool>), interaction,
            typeof(InteractionController).GetMethod("UpdateInteraction", BindingFlags.Instance | BindingFlags.NonPublic));
        var inShop = typeof(CoopSession).GetProperty(nameof(CoopSession.InShop));
        bool previous = CoopSession.InShop;
        try
        {
            inShop.SetValue(null, true);
            StartSession(local);
            CardGroundStack.Track(first);
            Physics.SyncTransforms();
            frame(true, false, false);
            Assert.That(CardInteractionFocus.FocusedCard, Is.SameAs(first));
            frame(true, true, false);
            if (local == Host) Assert.That(hand.SelectedHeldCard, Is.SameAs(first));
            else
            {
                var request = delivered.Single(m => m.Action == CoopCardAction.Take);
                Assert.That(first.IsHeld, Is.False);
                session.Receive(Host, new CoopCardMessage { Action = CoopCardAction.Held, Card = request.Card,
                    Actor = Guest, Revision = 1, Request = request.Request });
                Assert.That(hand.SelectedHeldCard, Is.SameAs(first));
            }
        }
        finally
        {
            inShop.SetValue(null, previous);
            CardInteractionFocus.ClearFocus();
            UnityEngine.Object.DestroyImmediate(cameraObject);
        }
    }

    static Guid Id(WorldCard card) => Guid.Parse(PersistentId.Resolve(card));

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator RemotePickupMovesFromFloorToGripAndAnInterruptedPickupStaysOnTheFloor()
    {
        StartSession(Guest);
        Vector3 source = first.transform.position;
        var pickup = new CoopCardMessage { Card = Id(first), Actor = Host, Action = CoopCardAction.Held, Revision = 1 };
        CardInteractionFocus.SetFocusedCard(second);
        session.Receive(Host, pickup);
        Assert.That(first.IsFlyingToHand && first.transform.position == source);
        Assert.That(CardInteractionFocus.FocusedCard, Is.SameAs(second));
        yield return new WaitForSeconds(.15f);
        Assert.That(first.IsFlyingToHand && Vector3.Distance(first.transform.position, source) > .01f);
        yield return new WaitForSeconds(.4f);
        var anchor = first.GetComponentInParent<CoopHeldAnchor>();
        Assert.That(first.IsHeld && anchor);
        Assert.That(Vector3.Distance(first.transform.position, anchor.transform.position), Is.LessThan(.01f));
        pickup.Card = Id(second);
        pickup.Revision++;
        session.Receive(Host, pickup);
        Assert.That(second.IsFlyingToHand);
        var floor = new Vector3(2f, .03f, 1f);
        session.Receive(Host, new CoopCardMessage { Card = Id(second), Action = CoopCardAction.Ground,
            Revision = 3, Position = floor, Rotation = Quaternion.identity });
        yield return new WaitForSeconds(.5f);
        Assert.That(second.IsInHand, Is.False);
        Assert.That(Vector3.Distance(second.transform.position, floor), Is.LessThan(.02f));
    }

    [Test]
    public void LateJoinRestoresHeldCardAndClaimedPackBeforeAcceptingLiveInteractions()
    {
        var packObject = new GameObject("Late join pack");
        packObject.transform.SetParent(root.transform, false);
        var pack = fixturePack = packObject.AddComponent<WorldBoosterPack>();
        pack.Initialize(null, preRolledContents: CardCatalog.All.Take(CardDimensions.CardsPerBoosterPack).ToArray());
        StartSession(Guest);
        Assert.That(session.PickupPack(pack), Is.True);
        var packId = delivered.Single(m => m.Action == CoopCardAction.Take).Card;
        session.Dispose();
        StartSession(Guest, synchronized: false);
        session.Receive(Host, new CoopCardMessage { Action = CoopCardAction.Progress, Revision = 3 });
        session.Receive(Host, new CoopCardMessage { Card = Id(first), Action = CoopCardAction.Held, Actor = Host, Revision = 1 });
        session.Receive(Host, new CoopCardMessage { Card = packId, Action = CoopCardAction.Held, Actor = Host, Revision = 2 });
        Assert.That(session.ReadyForInteraction, Is.False);
        Assert.That(first.IsHeld && pack.IsHeld && !hand.HasHeldPack);
        session.Receive(Host, new CoopCardMessage { Card = packId, Action = CoopCardAction.PackClaimed, Actor = Host, Revision = 3 });
        Assert.That(session.ReadyForInteraction, Is.True);
        Assert.That(hand.IsOpeningPack || session.OpenPack(pack, hand), Is.False);
        session.Receive(Host, new CoopCardMessage { Card = packId, Action = CoopCardAction.PackReleased, Revision = 4 });
        session.Receive(Host, new CoopCardMessage { Card = packId, Action = CoopCardAction.Ground, Revision = 5, Rotation = Quaternion.identity });
        Assert.That(pack.IsInHand, Is.False);
        Assert.That(session.PickupPack(pack), Is.True);
    }

    [Test]
    public void HoveredAndHeldCopiesShareTheFullResolutionCardArtRequest()
    {
        StartSession(Host);
        var art = first.Definition.FrontTexture;
        Assert.That(art, Is.SameAs(second.Definition.FrontTexture));
        Assert.That(art && art.streamingMipmaps && art.mipmapCount > 1, Is.True);

        int original = art.requestedMipmapLevel;
        art.ClearRequestedMipmapLevel();
        int automatic = art.requestedMipmapLevel;
        try
        {
            art.requestedMipmapLevel = 1;
            first.SetInteractionHighlight(true);
            Assert.That(art.requestedMipmapLevel, Is.Zero);
            Assert.That(hand.TryPickup(second), Is.True);
            Assert.That(second.IsInHand, Is.True);
            first.SetInteractionHighlight(false);
            Assert.That(art.requestedMipmapLevel, Is.Zero);

            // Unity may report mip zero both for automatic selection and an explicit request.
            // A distinct value makes it observable which release actually clears the request.
            first.SetInteractionHighlight(true);
            art.requestedMipmapLevel = 1;
            first.SetInteractionHighlight(false);
            Assert.That(art.requestedMipmapLevel, Is.EqualTo(1), "The held copy still owns the request.");
            second.gameObject.SetActive(false);
            Assert.That(art.requestedMipmapLevel, Is.EqualTo(automatic), "The final owner releases the override.");
        }
        finally
        {
            first.SetInteractionHighlight(false);
            second.gameObject.SetActive(false);
            art.ClearRequestedMipmapLevel();
            if (original != automatic) art.requestedMipmapLevel = original;
        }
    }

    [Test]
    public void RefreshingRegularCardArtRepairsAnEmptyMaterialArrayAfterScriptReload()
    {
        StartSession(Host);
        Assert.That(session.RequestPickup(first), Is.True);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var cache = typeof(WorldCard).GetField("_singlePassMaterials", flags);
        cache.SetValue(first, Array.Empty<Material>());
        var refresh = typeof(WorldCard).GetMethod("ApplyCardVisualTextureQuality", flags);
        refresh.Invoke(first, null);
        var materials = (Material[])cache.GetValue(first);
        Assert.That(materials.Length, Is.EqualTo(1));
        Assert.That(materials[0], Is.Not.Null);
    }

    static WorldMinorSkillKey CreateKey(GameObject owner)
    {
        owner.SetActive(false);
        owner.transform.position = Vector3.up;
        owner.AddComponent<BoxCollider>().size = Vector3.one * .15f;
        var visual = new GameObject("Key model").transform;
        visual.SetParent(owner.transform, false);
        var key = owner.AddComponent<WorldMinorSkillKey>();
        key.Configure(0, visual);
        owner.SetActive(true);
        return key;
    }

    [TestCase(Host)]
    [TestCase(Guest)]
    public void InteractTakesTheKeyInFrontOfACardWithoutReservingACardSlot(ulong local)
    {
        var keyObject = new GameObject("Skill key");
        var cameraObject = new GameObject("Key view", typeof(Camera));
        var inShop = typeof(CoopSession).GetProperty(nameof(CoopSession.InShop));
        var ready = typeof(CardInstancedRenderManager).GetProperty(nameof(CardInstancedRenderManager.IsGameplayReady));
        bool previousShop = CoopSession.InShop, previousReady = CardInstancedRenderManager.IsGameplayReady;
        bool skillsReady = MinorSkillProgress.Ready;
        var skills = MinorSkillProgress.Capture();
        try
        {
            MinorSkillProgress.Restore(null);
            var key = CreateKey(keyObject);
            inShop.SetValue(null, true);
            ready.SetValue(null, true);
            cameraObject.transform.SetParent(hand.transform, false);
            cameraObject.transform.position = key.transform.position + Vector3.up;
            cameraObject.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            first.transform.position = key.transform.position + Vector3.down * .25f;
            CardGroundStack.Track(first);
            var interaction = cameraObject.AddComponent<InteractionController>();
            var update = (Action<bool, bool, bool>)Delegate.CreateDelegate(typeof(Action<bool, bool, bool>), interaction,
                typeof(InteractionController).GetMethod("UpdateInteraction", BindingFlags.Instance | BindingFlags.NonPublic));
            StartSession(local);
            Physics.SyncTransforms();
            update(true, true, false);
            if (local == Guest)
            {
                var take = delivered.Single(m => m.Action == CoopCardAction.TakeKey);
                Assert.That(session.RequestKeyPickup(key), Is.False);
                Assert.That(CoopShopCards.ReservedSlots, Is.Zero);
                Assert.That(key.IsHeld, Is.False);
                take.Action = CoopCardAction.KeyHeld;
                take.Revision = 1;
                take.Actor = local;
                session.Receive(Host, take);
            }
            Assert.That(hand.SelectedHeldKey, Is.SameAs(key));
            Assert.That(key.IsHeld && MinorSkillProgress.HasKey(0), Is.True);
            Assert.That(first.IsHeld, Is.False);
        }
        finally
        {
            inShop.SetValue(null, previousShop);
            ready.SetValue(null, previousReady);
            CardInteractionFocus.ClearFocus();
            UnityEngine.Object.DestroyImmediate(cameraObject);
            UnityEngine.Object.DestroyImmediate(keyObject);
            if (skillsReady) MinorSkillProgress.Restore(skills); else MinorSkillProgress.PrepareForSceneReload();
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void DepartingPlayerDropsKeyAndLatestUnlockSurvivesAnInFlightCheckpoint(bool leaveOnFourthFloor)
    {
        string path = System.IO.Path.Combine(Application.temporaryCachePath, Guid.NewGuid() + ".json");
        var keyObject = new GameObject("Shared key");
        var chestObject = new GameObject("Matching chest");
        var skills = MinorSkillProgress.Capture();
        bool skillsReady = MinorSkillProgress.Ready;
        try
        {
            MinorSkillProgress.Restore(null);
            var key = CreateKey(keyObject);
            var chest = chestObject.AddComponent<WorldMinorSkillChest>();
            chest.Configure(0, null);
            StartSession(Guest);
            Assert.That(session.RequestKeyPickup(key), Is.True);
            var take = delivered.Single(m => m.Action == CoopCardAction.TakeKey);
            session.Dispose();
            var members = new List<ulong> { Host, Guest };
            var guest = new GameObject("Guest avatar");
            guest.transform.SetParent(root.transform, false);
            var hostBody = new GameObject("Host avatar").transform;
            hostBody.SetParent(root.transform, false);
            session = new CoopShopCards(Host, Host, members, (_, m) => delivered.Add(m),
                actor => actor == Host ? hostBody : guest ? guest.transform : null);
            Assert.That(session.UseCheckpoint(path, false), Is.True);
            session.Receive(Guest, take);
            Assert.That(keyObject.GetComponent<Collider>().enabled, Is.False);
            Assert.That(session.RequestKeyPickup(key) || session.RequestKeyUse(chest), Is.False);
            var landing = new Vector3(-8.1f, 12.792f, 1.45f);
            if (leaveOnFourthFloor)
            {
                var floor = new GameObject("Fourth floor landing").AddComponent<BoxCollider>();
                floor.transform.SetParent(root.transform, false);
                floor.size = new Vector3(4f, .2f, 4f);
                floor.transform.position = landing - Vector3.up * .1f;
                guest.transform.position = landing + Vector3.up * .12f;
                Physics.SyncTransforms();
            }
            session.Tick();
            members.Remove(Guest);
            UnityEngine.Object.DestroyImmediate(guest);
            session.Tick();
            Assert.That(keyObject.GetComponent<Collider>().enabled, Is.True);
            if (leaveOnFourthFloor)
            {
                var drop = landing + Vector3.forward * .65f + Vector3.up * .01f;
                Assert.That(Vector3.Distance(key.transform.position, drop), Is.LessThan(.03f));
                Assert.That(session.RequestKeyPickup(key), Is.False, "host is still downstairs");
                hostBody.position = landing;
            }
            Assert.That(session.RequestKeyPickup(key), Is.True);
            Assert.That(session.RequestKeyDrop(key), Is.True);
            Assert.That(hand.SelectedHeldKey, Is.Null);
            Assert.That(session.RequestKeyPickup(key), Is.True);
            chestObject.transform.position = Vector3.forward * 100f;
            Assert.That(session.RequestKeyUse(chest), Is.False);
            chestObject.transform.position = hostBody.position;
            Assert.That(session.RequestKeyUse(chest), Is.True);
            Assert.That(MinorSkillProgress.IsUnlocked(0) && !MinorSkillProgress.HasKey(0), Is.True);
            session.Dispose();
            MinorSkillProgress.Restore(null);
            StartSession(Host);
            Assert.That(session.UseCheckpoint(path, true), Is.True);
            Assert.That(MinorSkillProgress.IsUnlocked(0), Is.True);
            Assert.That(session.RequestKeyPickup(key), Is.False);
            delivered.Clear();
            session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync, Request = 1 });
            session.Tick();
            var replay = delivered.ToArray();
            session.Dispose();
            MinorSkillProgress.Restore(null);
            StartSession(Guest, synchronized: false);
            int notices = 0;
            void CountNotice(int index) => notices++;
            MinorSkillProgress.Unlocked += CountNotice;
            try
            {
                foreach (var message in replay) session.Receive(Host, message);
                Assert.That(session.ReadyForInteraction && MinorSkillProgress.IsUnlocked(0), Is.True);
                Assert.That(notices, Is.Zero);
                Assert.That(keyObject.GetComponent<Collider>().enabled, Is.False);
            }
            finally { MinorSkillProgress.Unlocked -= CountNotice; }
        }
        finally
        {
            session?.Dispose();
            session = null;
            UnityEngine.Object.DestroyImmediate(keyObject);
            UnityEngine.Object.DestroyImmediate(chestObject);
            if (skillsReady) MinorSkillProgress.Restore(skills); else MinorSkillProgress.PrepareForSceneReload();
            System.IO.File.Delete(path);
            System.IO.File.Delete(path + ".bak");
        }
    }

    [Test]
    public void CompetingPickupsAndShelfRequestsLeaveOneOwnerPerCardAndSlot()
    {
        StartSession(Host);
        session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync });
        Assert.That(hand.TryPickup(first), Is.True);
        var take = new CoopCardMessage { Action = CoopCardAction.Take, Card = Id(first), Request = 1 };
        session.Receive(Guest, take);
        Assert.That(delivered.Last().Action, Is.EqualTo(CoopCardAction.Denied));
        take.Card = Id(second);
        session.Receive(Guest, take);
        Assert.That(second.IsFlyingToHand, Is.True);
        Assert.That(hand.SelectedHeldCard, Is.SameAs(first));

        Assert.That(slot.GetComponentInParent<CardShelf>().IsCorrectPlacement(first, slot), Is.True);
        Assert.That(session.RequestShelf(first, slot), Is.True);
        Assert.That(slot.OccupiedCard, Is.SameAs(first));
        session.Tick();
        var guestCard = delivered.Single(m => m.Card == Id(second) && m.Action == CoopCardAction.Held);
        var shelf = delivered.Single(m => m.Action == CoopCardAction.OnShelf);
        session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Shelve, Request = 2,
            Card = guestCard.Card, Revision = guestCard.Revision, Slot = shelf.Slot });
        Assert.That(delivered.Last().Action, Is.EqualTo(CoopCardAction.Denied));
        Assert.That(slot.OccupiedCard, Is.SameAs(first));
        Assert.That(second.IsInHand, Is.True);
        Assert.That(session.CorrectPlacements(Guest), Is.Zero);
        Assert.That(session.CorrectPlacements(Host), Is.EqualTo(1));
        delivered.Clear();
        session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync, Request = 3 });
        session.Tick();
        Assert.That(delivered.Any(m => m.Card == Id(second) && m.Action == CoopCardAction.Held && m.Actor == Guest), Is.True);
        Assert.That(delivered.Any(m => m.Card == Id(first) && m.Action == CoopCardAction.OnShelf && m.Slot == shelf.Slot), Is.True);
    }

    [Test]
    public void ReplayedOrRemovedPlacementCountsOnlyOnceForItsCurrentPlayer()
    {
        StartSession(Guest);
        var layout = typeof(CoopShopCards).GetField("layout", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(session);
        var slots = (Dictionary<Component, Guid>)layout.GetType().GetField("SlotIds").GetValue(layout);
        var state = new CoopCardMessage { Card = Id(first), Slot = slots[slot], Action = CoopCardAction.OnShelf,
            Rotation = Quaternion.identity, Actor = Host, Revision = 1, Snapshot = 1, PlacementCredit = 1 };
        session.Receive(Host, state);
        session.Receive(Host, state);
        Assert.That(session.CorrectPlacements(Host), Is.EqualTo(1));
        session.Receive(Host, new CoopCardMessage { Card = state.Card, Action = CoopCardAction.Ground,
            Revision = 2, Snapshot = 1, Rotation = Quaternion.identity, Position = Vector3.up });
        Assert.That(session.CorrectPlacements(Host), Is.Zero);
        state.Actor = Guest;
        state.Revision = 3;
        state.PlacementCredit = 0;
        session.Receive(Host, state);
        Assert.That(session.CorrectPlacements(Guest), Is.Zero);
        state.Revision = 4;
        state.PlacementCredit = 1;
        session.Receive(Host, state);
        Assert.That(session.CorrectPlacements(Host), Is.Zero);
        Assert.That(session.CorrectPlacements(Guest), Is.EqualTo(1));
    }

    [Test]
    public void GuestPickupSentBeforeAnotherPlayerShelvedTheCardIsDenied()
    {
        StartSession(Host);
        Guid id = Id(first);
        Assert.That(hand.TryPickup(first), Is.True);
        Assert.That(session.RequestShelf(first, slot), Is.True);
        session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Take, Card = id, Request = 1, Revision = 0 });
        Assert.That(delivered.Last().Action, Is.EqualTo(CoopCardAction.Denied));
        Assert.That(slot.OccupiedCard, Is.SameAs(first));
    }

    [Test]
    public void AClaimedPackCanOnlyBeReleasedByItsOpener()
    {
        var packObject = new GameObject("Fixture pack");
        packObject.transform.SetParent(root.transform, false);
        var pack = fixturePack = packObject.AddComponent<WorldBoosterPack>();
        pack.Initialize(null, preRolledContents: CardCatalog.All.Take(CardDimensions.CardsPerBoosterPack).ToArray());
        StartSession(Guest);
        Assert.That(session.PickupPack(pack), Is.True);
        var request = delivered.Single();
        session.Dispose();
        delivered.Clear();

        StartSession(Host);
        session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync });
        session.Receive(Guest, request);
        session.Tick();
        var heldPack = delivered.Single(m => m.Action == CoopCardAction.Held);
        Assert.That(session.PickupPack(pack), Is.False);
        var open = new CoopCardMessage { Card = heldPack.Card, Action = CoopCardAction.OpenPack,
            Revision = heldPack.Revision, Request = 2 };
        session.Receive(Guest, open);
        session.Receive(Guest, open);
        session.Tick();
        var claim = delivered.Single(m => m.Action == CoopCardAction.PackClaimed);
        Assert.That(claim.Actor, Is.EqualTo(Guest));
        var denial = delivered.Single(m => m.Action == CoopCardAction.Denied && m.Request == open.Request);
        Assert.That(denial.Revision, Is.EqualTo(claim.Revision));
        Assert.That(session.OpenPack(pack, hand), Is.False);
        var cancel = new CoopCardMessage { Action = CoopCardAction.CancelPack, Card = claim.Card,
            Revision = claim.Revision, Request = 2 };
        session.Receive(Host, cancel);
        Assert.That(session.OpenPack(pack, hand), Is.False);
        session.Receive(Guest, cancel);
        session.Tick();
        Assert.That(delivered.Count(m => m.Action == CoopCardAction.PackReleased), Is.EqualTo(1));
    }

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator GuestOpensPackWhenRetryDenialArrivesBeforeApproval()
    {
        var camera = new GameObject("Pack camera", typeof(Camera));
        camera.transform.SetParent(root.transform, false);
        camera.tag = "MainCamera";
        var packObject = new GameObject("Retried pack");
        packObject.transform.SetParent(root.transform, false);
        var pack = fixturePack = packObject.AddComponent<WorldBoosterPack>();
        pack.Initialize(null, preRolledContents: CardCatalog.All.Take(CardDimensions.CardsPerBoosterPack).ToArray());
        StartSession(Guest);
        Assert.That(session.PickupPack(pack), Is.True);
        var held = delivered.Single();
        held.Action = CoopCardAction.Held;
        held.Actor = Guest;
        held.Revision = 1;
        session.Receive(Host, held);
        Assert.That(pack.State, Is.EqualTo(WorldBoosterPack.PackState.FlyingToHand));
        yield return new WaitForSeconds(.65f);
        Assert.That(pack.IsHeld, Is.True);
        Assert.That(hand.TryOpenHeldPackFromInput(), Is.True);
        var reply = delivered.Single(m => m.Action == CoopCardAction.OpenPack);
        reply.Action = CoopCardAction.Denied;
        reply.Revision = 2;
        session.Receive(Host, reply);
        Assert.That(hand.IsOpeningPack, Is.False);
        reply.Action = CoopCardAction.PackClaimed;
        reply.Actor = Guest;
        session.Receive(Host, reply);
        Assert.That(hand.IsOpeningPack, Is.True);
    }

    [Test]
    public void DisconnectReleasesAnUnopenedPackForTheRemainingPlayer()
    {
        var packObject = new GameObject("Held pack");
        packObject.transform.SetParent(root.transform, false);
        var pack = fixturePack = packObject.AddComponent<WorldBoosterPack>();
        pack.Initialize(null, preRolledContents: CardCatalog.All.Take(CardDimensions.CardsPerBoosterPack).ToArray());
        StartSession(Guest);
        Assert.That(session.PickupPack(pack), Is.True);
        var request = delivered.Single();
        session.Dispose();
        var roster = new List<ulong> { Host, Guest };
        session = new CoopShopCards(Host, Host, roster, (_, m) => delivered.Add(m), _ => root.transform);
        session.Receive(Guest, request);
        Assert.That(pack.State, Is.EqualTo(WorldBoosterPack.PackState.FlyingToHand));
        roster.Remove(Guest);
        session.Tick();
        Assert.That(pack.IsInHand, Is.False);
        Assert.That(session.PickupPack(pack), Is.True);
        Assert.That(hand.HasHeldPack, Is.True);
    }

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator SinglePlayerCollectsTheVisiblePackRowIntoTheHand()
        => CollectVisiblePackRow(0);

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator HostCollectsTheVisiblePackRowIntoTheHand()
        => CollectVisiblePackRow(Host);

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator GuestCollectsTheVisiblePackRowWithADelayedRepeatedHostReply()
        => CollectVisiblePackRow(Guest);

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator HostCanFillTheLastFiveSlotsExactlyOnce()
        => CollectVisiblePackRow(Host, true);

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator GuestCanFillTheLastFiveSlotsAfterRepeatedCollectAndApproval()
        => CollectVisiblePackRow(Guest, true);

    System.Collections.IEnumerator CollectVisiblePackRow(ulong local, bool checkCapacity = false)
    {
        var camera = new GameObject("Pack collection camera", typeof(Camera));
        camera.transform.SetParent(root.transform, false);
        camera.transform.localPosition = Vector3.up * 1.6f;
        camera.tag = "MainCamera";
        var packObject = new GameObject("Pack collection fixture");
        packObject.transform.SetParent(root.transform, false);
        var pack = fixturePack = packObject.AddComponent<WorldBoosterPack>();
        int count = CardDimensions.CardsPerBoosterPack;
        bool japanese = local == Guest;
        var contents = CardCatalog.All.Where(c => c.IsJapanese == japanese).Take(count).ToArray();
        pack.Initialize(null, preRolledContents: contents, packSet: japanese ? PackCardSet.Japanese : PackCardSet.English);
        if (local != 0) StartSession(local);

        WorldCard[] row = Array.Empty<WorldCard>();
        Guid[] productIds = null;
        var held = new List<WorldCard>();
        var fillers = new List<WorldCard>();
        float originalStep = Time.captureDeltaTime;
        try
        {
            // Sample the authored stagger consistently even on an unattended or unfocused editor.
            Time.captureDeltaTime = 1f / 60f;
            if (checkCapacity)
                for (int i = 0; i < CardDimensions.MaxHandSize - count + 1; i++)
                {
                    var filler = CardFactory.CreateWorldCard(Vector3.zero, Quaternion.identity, contents[0], 0);
                    fillers.Add(filler);
                    Assert.That(hand.RestoreHeldCard(filler), Is.True);
                }
            Assert.That(hand.TryPickupPack(pack), Is.True);
            if (local == Guest)
            {
                var take = delivered.Single(m => m.Action == CoopCardAction.Take);
                var layout = typeof(CoopShopCards).GetField("layout", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
                productIds = (Guid[])layout.GetType().GetMethod("Products").Invoke(layout, new object[] { take.Card });
                take.Action = CoopCardAction.Held;
                take.Actor = Guest;
                take.Revision = 1;
                session.Receive(Host, take);
            }
            yield return new WaitForSeconds(.65f);
            if (checkCapacity)
            {
                Assert.That(hand.AvailableSlotsAfterOpeningSelectedPack, Is.EqualTo(count - 1));
                Assert.That(hand.TryOpenHeldPackFromInput(), Is.False);
                Assert.That(pack.IsHeld && hand.HasHeldPack, Is.True);
                Assert.That(delivered.Any(m => m.Action == CoopCardAction.OpenPack), Is.False);
                var last = fillers[fillers.Count - 1];
                typeof(PlayerCardHand).GetMethod("RemoveFromHand", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(hand, new object[] { last });
                fillers.Remove(last);
                UnityEngine.Object.DestroyImmediate(last.gameObject);
                Assert.That(hand.AvailableSlotsAfterOpeningSelectedPack, Is.EqualTo(count));
            }
            Assert.That(hand.TryOpenHeldPackFromInput(), Is.True);
            if (local == Guest)
            {
                var open = delivered.Single(m => m.Action == CoopCardAction.OpenPack);
                open.Action = CoopCardAction.PackClaimed;
                open.Actor = Guest;
                open.Revision = 2;
                session.Receive(Host, open);
            }
            for (int frame = 0; frame < 600 && !hand.IsAwaitingRevealCollect; frame++) yield return null;
            Assert.That(hand.IsAwaitingRevealCollect, Is.True);
            row = camera.GetComponentsInChildren<WorldCard>().Where(c => c.IsPackReveal)
                .OrderBy(c => c.transform.localPosition.x).ToArray();
            CollectionAssert.AreEqual(contents, row.Select(c => c.Definition).ToArray());
            Assert.That(hand.Count, Is.EqualTo(fillers.Count));

            var origins = row.Select(c => c.transform.position).ToArray();
            var departureFrames = Enumerable.Repeat(-1, count).ToArray();
            var movedWhileVisible = new bool[count];
            int replyAt = -1;
            hand.RequestRevealCollect();
            for (int frame = 0; frame < 240; frame++)
            {
                if (checkCapacity) hand.RequestRevealCollect();
                yield return null;
                if (local == Guest)
                {
                    var request = delivered.FirstOrDefault(m => m.Action == CoopCardAction.Collect);
                    if (request.Request != 0 && replyAt < 0)
                    {
                        Assert.That(hand.IsPackOpenMovementLocked, Is.False, "Collect releases movement before the host replies");
                        replyAt = frame + 72;
                    }
                    if (frame == replyAt)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            var grant = new CoopCardMessage { Action = CoopCardAction.Held, Actor = Guest,
                                Card = productIds[i], Request = request.Request, Revision = (uint)(3 + i),
                                Position = Vector3.up * .02f, Rotation = Quaternion.identity };
                            session.Receive(Host, grant);
                            session.Receive(Host, grant);
                        }
                    }
                }
                for (int i = 0; i < count; i++)
                {
                    var card = row[i];
                    Assert.That(card && card.gameObject.activeInHierarchy, Is.True, $"Reveal card {i} vanished in transit");
                    if (!card.IsFlyingToHand) continue;
                    float distance = Vector3.Distance(origins[i], card.transform.position);
                    if (departureFrames[i] < 0)
                    {
                        departureFrames[i] = frame;
                        Assert.That(distance, Is.LessThan(.12f), $"Card {i} departed away from its reveal position");
                    }
                    if (!movedWhileVisible[i] && distance > .005f)
                        movedWhileVisible[i] = card.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled);
                }
                if (!hand.IsOpeningPack && row.All(c => c.IsHeld) && (local != Guest || (replyAt >= 0 && frame >= replyAt))) break;
            }
            Assert.That(movedWhileVisible, Is.All.True, "Each card must move visibly between its reveal and hand poses");
            Assert.That(departureFrames.Distinct().Count(), Is.EqualTo(count));
            Assert.That(departureFrames, Is.Ordered);
            Assert.That(row.All(c => c.IsHeld), Is.True);
            Assert.That(hand.IsOpeningPack, Is.False);
            hand.CopyHeldCards(held);
            CollectionAssert.AreEquivalent(fillers.Concat(row), held, "Each revealed card must occupy exactly one hand slot");
            if (checkCapacity) Assert.That(hand.AvailableSlots, Is.Zero);
            if (local == Guest)
            {
                Assert.That(replyAt, Is.GreaterThanOrEqualTo(0));
                CollectionAssert.AreEqual(productIds, row.Select(Id).ToArray());
            }
        }
        finally
        {
            Time.captureDeltaTime = originalStep;
            hand.CopyHeldCards(held);
            session?.Dispose();
            session = null;
            foreach (var card in held.Concat(row).Concat(fillers).Distinct())
                if (card) UnityEngine.Object.DestroyImmediate(card.gameObject);
        }
    }

    [Test]
    public void SavedShelfAndHandRestoreIntoAFreshShopAndReplayForALateGuest()
    {
        string path = System.IO.Path.Combine(Application.temporaryCachePath, Guid.NewGuid() + ".json");
        string firstId = PersistentId.Resolve(first), secondId = PersistentId.Resolve(second);
        try
        {
            StartSession(Host);
            Assert.That(session.UseCheckpoint(path, false), Is.True);
            Assert.That(hand.TryPickup(first), Is.True);
            Assert.That(session.RequestShelf(first, slot), Is.True);
            Assert.That(hand.TryPickup(second), Is.True);
            Assert.That(session.FlushCheckpoint(), Is.True);
            TearDown();
            SetUp();
            PersistentId.GetOrCreate(first.gameObject).AssignExisting(firstId);
            PersistentId.GetOrCreate(second.gameObject).AssignExisting(secondId);
            StartSession(Host);
            Assert.That(session.UseCheckpoint(path, true), Is.True);
            Assert.That(session.CorrectPlacements(Host), Is.EqualTo(1));
            Assert.That(slot.OccupiedCard, Is.SameAs(first));
            Assert.That(second.IsInHand, Is.False);
            session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync });
            session.Tick();
            Assert.That(delivered.Count(m => m.Action == CoopCardAction.OnShelf), Is.EqualTo(1));
            Assert.That(delivered.Count(m => m.Action == CoopCardAction.Ground && m.Card == Id(second)), Is.EqualTo(1));
        }
        finally
        {
            session?.Dispose();
            session = null;
            System.IO.File.Delete(path);
            System.IO.File.Delete(path + ".bak");
        }
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void PickupDuringLandingSucceedsOnceAndDoesNotTransferTheNextOwnersCard(bool wakes, bool settlesAgain)
    {
        StartSession(Host);
        var id = Id(first);
        session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync });
        Assert.That(session.RequestPickup(first), Is.True);
        Assert.That(session.RequestThrow(first, Vector3.up), Is.True);
        session.Tick();
        var flight = delivered.Single(m => m.Card == id && m.Action == CoopCardAction.Flight);
        first.GetComponent<Rigidbody>().Sleep();
        // A fixed step normally emits the landing. Commit the pose now to control packet order.
        var commit = typeof(CoopShopCards).GetMethod("Commit", BindingFlags.Instance | BindingFlags.NonPublic,
            null, new[] { typeof(CoopCardMessage) }, null);
        void Pose(CoopCardAction action) => commit.Invoke(session, new object[] { new CoopCardMessage {
            Action = action, Card = id, Position = Vector3.up, Rotation = Quaternion.identity } });
        Pose(CoopCardAction.Ground);
        if (wakes) Pose(CoopCardAction.Flight);
        if (settlesAgain) Pose(CoopCardAction.Ground);
        var observed = wakes ? flight.Revision + 1 : flight.Revision;
        var take = new CoopCardMessage { Action = CoopCardAction.Take, Card = id, Revision = observed, Request = 23 };
        session.Receive(Guest, take);
        session.Tick();
        Assert.That(delivered.Count(m => m.Action == CoopCardAction.Held && m.Actor == Guest), Is.EqualTo(1));
        session.Receive(Guest, take);
        Assert.That(delivered.Last().Action, Is.EqualTo(CoopCardAction.Denied));
    }

    [Test]
    public void SlowGuestAcknowledgesBoundedHistoryAndCanRequestMissingChanges()
    {
        StartSession(Host);
        var id = Id(first);
        for (uint i = 0; i < 160; i += 2)
        {
            session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Take, Card = id, Revision = i, Request = i + 1 });
            session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Return, Card = id, Revision = i + 1, Request = i + 2 });
        }
        var sync = new CoopCardMessage { Action = CoopCardAction.Sync, Card = Guid.NewGuid() };
        for (int tick = 0; tick < 16; tick++) { session.Receive(Guest, sync); session.Tick(); }
        uint[] Changes() => delivered.Where(m => m.Action == CoopCardAction.Held || m.Action == CoopCardAction.Ground)
            .Select(m => m.Revision).ToArray();
        Assert.That(Changes(), Is.EqualTo(Enumerable.Range(1, 128)));
        delivered.Clear();
        sync.Revision = 100;
        session.Receive(Guest, sync);
        for (int tick = 0; tick < 4; tick++) session.Tick();
        Assert.That(Changes(), Is.EqualTo(Enumerable.Range(129, 32)));
        delivered.Clear();
        sync.Revision = 145;
        sync.Request = 2;
        session.Receive(Guest, sync);
        session.Tick();
        Assert.That(Changes(), Is.EqualTo(Enumerable.Range(146, 15)));
        delivered.Clear();
        sync.Card = Guid.NewGuid(); sync.Revision = sync.Request = 0;
        session.Receive(Guest, sync);
        session.Tick();
        Assert.That(Changes(), Is.EqualTo(Enumerable.Range(1, 16)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CorruptPrimaryRestoresAndPreservesTheLastGoodBackup(bool slabOnRegularShelf)
    {
        string path = System.IO.Path.Combine(Application.temporaryCachePath, Guid.NewGuid() + ".json");
        WorldCard slab = null;
        try
        {
            StartSession(Host);
            Assert.That(session.UseCheckpoint(path, false), Is.True);
            Assert.That(session.RequestPickup(first), Is.True);
            Assert.That(session.RequestShelf(first, slot), Is.True);
            Assert.That(session.FlushCheckpoint(), Is.True);
            string good = System.IO.File.ReadAllText(path);
            System.IO.File.WriteAllText(path + ".bak", good);
            string firstId = PersistentId.Resolve(first), secondId = PersistentId.Resolve(second);
            TearDown();
            SetUp();
            PersistentId.GetOrCreate(first.gameObject).AssignExisting(firstId);
            PersistentId.GetOrCreate(second.gameObject).AssignExisting(secondId);
            slab = CardFactory.CreateWorldPsaCard(Vector3.up, Quaternion.identity, 8, 2);
            string invalid = slabOnRegularShelf ? good.Replace(Id(first).ToString("N"), Id(slab).ToString("N")) : "{\"version\":-1}";
            Assert.That(invalid, Is.Not.EqualTo(good));
            System.IO.File.WriteAllText(path, invalid);
            StartSession(Host);
            Assert.That(session.UseCheckpoint(path, true), Is.True);
            Assert.That(slot.OccupiedCard, Is.SameAs(first));
            Assert.That(first.IsFlyingToShelf, Is.False);
            Assert.That(System.IO.File.ReadAllText(path + ".bak"), Is.EqualTo(good));
            Assert.That(System.IO.File.ReadAllText(path), Does.Contain(firstId.Replace("-", string.Empty)));
        }
        finally
        {
            session?.Dispose(); session = null;
            if (slab) UnityEngine.Object.DestroyImmediate(slab.gameObject);
            System.IO.File.Delete(path);
            System.IO.File.Delete(path + ".bak");
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void DisconnectDuringPackRevealKeepsEitherThePackOrAllFiveProducts(bool collected)
    {
        var packObject = new GameObject("Interrupted pack");
        packObject.transform.SetParent(root.transform, false);
        var pack = fixturePack = packObject.AddComponent<WorldBoosterPack>();
        pack.Initialize(null, preRolledContents: CardCatalog.All.Take(CardDimensions.CardsPerBoosterPack).ToArray());
        StartSession(Guest);
        Assert.That(session.PickupPack(pack), Is.True);
        var take = delivered.Single();
        session.Dispose();
        delivered.Clear();
        var roster = new List<ulong> { Host, Guest };
        session = new CoopShopCards(Host, Host, roster, (_, m) => delivered.Add(m), _ => root.transform);
        session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync });
        session.Receive(Guest, take);
        session.Tick();
        var held = delivered.Single(m => m.Action == CoopCardAction.Held);
        session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.OpenPack, Card = held.Card, Revision = held.Revision, Request = 2 });
        session.Tick();
        Assert.That(delivered.Count(m => m.Action == CoopCardAction.PackClaimed), Is.EqualTo(1));
        var layout = typeof(CoopShopCards).GetField("layout", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
        var ids = (Guid[])layout.GetType().GetMethod("Products").Invoke(layout, new object[] { held.Card });
        var claim = new CoopCardMessage { Action = CoopCardAction.Collect, Card = ids[0], Request = 3 };
        if (collected) { session.Receive(Guest, claim); session.Receive(Guest, claim); }
        var products = UnityEngine.Object.FindObjectsByType<WorldCard>().Where(c => ids.Contains(Id(c))).ToArray();
        try
        {
            if (collected)
            {
                CollectionAssert.AreEquivalent(ids, products.Select(Id).ToArray());
                Assert.That(products.All(c => c.IsInHand && c.IsFlyingToHand &&
                    Vector3.Distance(c.transform.position, root.transform.position) < 1.8f), Is.True,
                    "The five committed products start visibly at the remote hand before the opener disconnects");
                Assert.That(hand.Count, Is.Zero);
            }
            roster.Remove(Guest);
            session.Tick();
            session.Receive(Guest, claim);
            var afterDisconnect = UnityEngine.Object.FindObjectsByType<WorldCard>().Where(c => ids.Contains(Id(c)));
            CollectionAssert.AreEquivalent(products, afterDisconnect.ToArray());
            Assert.That(products.Length, Is.EqualTo(collected ? CardDimensions.CardsPerBoosterPack : 0));
            Assert.That(products.All(c => !c.IsInHand), Is.True);
            Assert.That(pack && pack.gameObject.activeSelf && !pack.IsInHand, Is.EqualTo(!collected));
        }
        finally { foreach (var item in products) UnityEngine.Object.DestroyImmediate(item.gameObject); }
    }

    [TestCase(4, false, false)]
    [TestCase(5, true, false)]
    [TestCase(5, false, true)]
    public void ReloadAcceptsOnlyACompletePackTransaction(int savedCards, bool alsoSavePack, bool expectProducts)
    {
        string path = System.IO.Path.Combine(Application.temporaryCachePath, Guid.NewGuid() + ".json");
        var packObject = new GameObject("Recoverable Japanese pack");
        packObject.transform.SetParent(root.transform, false);
        var pack = fixturePack = packObject.AddComponent<WorldBoosterPack>();
        var original = CardCatalog.All.Where(c => c.IsJapanese).Take(CardDimensions.CardsPerBoosterPack).ToArray();
        pack.Initialize(null, preRolledContents: original, packSet: PackCardSet.Japanese);
        StartSession(Guest);
        Assert.That(session.PickupPack(pack), Is.True);
        var source = delivered.Single().Card;
        var layout = typeof(CoopShopCards).GetField("layout", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
        var products = (Guid[])layout.GetType().GetMethod("Products").Invoke(layout, new object[] { source });
        session.Dispose();
        session = null;

        string Snapshot(IEnumerable<Guid> ids)
        {
            var items = ids.Select(id => "{\"id\":\"" + id.ToString("N") + "\",\"rotation\":{\"w\":1}}");
            return "{\"version\":2,\"items\":[" + string.Join(",", items) + "]}";
        }

        try
        {
            System.IO.File.WriteAllText(path + ".bak", Snapshot(new[] { source }));
            var saved = products.Take(savedCards);
            System.IO.File.WriteAllText(path, Snapshot(alsoSavePack ? saved.Append(source) : saved));
            StartSession(Host);
            Assert.That(session.UseCheckpoint(path, true), Is.True);
            var restored = UnityEngine.Object.FindObjectsByType<WorldCard>().Where(c => products.Contains(Id(c))).ToArray();
            CollectionAssert.AreEquivalent(expectProducts ? products : Array.Empty<Guid>(), restored.Select(Id));
            foreach (var card in restored)
            {
                Assert.That(card.Definition, Is.SameAs(original[Array.IndexOf(products, Id(card))]));
                Assert.That(card.IsInHand, Is.False);
            }
            Assert.That(pack && pack.gameObject.activeSelf, Is.EqualTo(!expectProducts));
            if (!expectProducts) CollectionAssert.AreEqual(original, pack.PeekPreRolledContents());
        }
        finally
        {
            session?.Dispose();
            session = null;
            foreach (var c in UnityEngine.Object.FindObjectsByType<WorldCard>().Where(c => products.Contains(Id(c))))
                UnityEngine.Object.DestroyImmediate(c.gameObject);
            System.IO.File.Delete(path);
            System.IO.File.Delete(path + ".bak");
        }
    }

    [Test]
    public void ReloadingDuringAThrowRestoresVelocityAndSpin()
    {
        string path = System.IO.Path.Combine(Application.temporaryCachePath, Guid.NewGuid() + ".json");
        string id = PersistentId.Resolve(first);
        var speed = new Vector3(1, 2, 3);
        var spin = new Vector3(3, -2, 1);
        try
        {
            StartSession(Host);
            Assert.That(session.UseCheckpoint(path, false), Is.True);
            Assert.That(hand.TryPickup(first), Is.True);
            Assert.That(session.RequestThrow(first, speed), Is.True);
            var body = first.GetComponent<Rigidbody>();
            body.linearVelocity = speed;
            body.angularVelocity = spin;
            Assert.That(session.FlushCheckpoint(), Is.True);
            TearDown();
            SetUp();
            PersistentId.GetOrCreate(first.gameObject).AssignExisting(id);
            StartSession(Host);
            Assert.That(session.UseCheckpoint(path, true), Is.True);
            body = first.GetComponent<Rigidbody>();
            Assert.That(body, Is.Not.Null);
            Assert.That(body.isKinematic, Is.False);
            Assert.That(body.linearVelocity, Is.EqualTo(speed));
            Assert.That(body.angularVelocity, Is.EqualTo(spin));
        }
        finally
        {
            session?.Dispose();
            session = null;
            System.IO.File.Delete(path);
            System.IO.File.Delete(path + ".bak");
        }
    }

    [TestCase(PsaCardSet.English)]
    [TestCase(PsaCardSet.Japanese)]
    public void PsaSlabKeepsItsPrintWhenARegularShelfRejectsIt(PsaCardSet set)
    {
        var slab = CardFactory.CreateWorldPsaCard(Vector3.up, Quaternion.identity, 8, 2, cardSet: set);
        try
        {
            StartSession(Host);
            Assert.That(hand.TryPickup(slab), Is.True);
            Assert.That(session.RequestShelf(slab, slot), Is.False);
            Assert.That(hand.SelectedHeldCard, Is.SameAs(slab));
            Assert.That(slab.IsJapanesePsa, Is.EqualTo(set == PsaCardSet.Japanese));
            Assert.That(slab.PsaSlotNumber, Is.EqualTo(8));
            Assert.That(slab.PsaVariantIndex, Is.EqualTo(2));
        }
        finally
        {
            session?.Dispose();
            session = null;
            UnityEngine.Object.DestroyImmediate(slab.gameObject);
        }
    }

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator MissingThrowSamplesKeepFallingUntilTheFloor()
    {
        StartSession(Guest);
        // An isolated landing surface keeps the test independent of the active shop's colliders.
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.SetParent(root.transform, false);
        floor.transform.position = new Vector3(900f, 100f, 900f);
        floor.transform.localScale = new Vector3(20f, .1f, 20f);
        Physics.SyncTransforms();
        var release = floor.transform.position + Vector3.up * .64f;
        var flight = new CoopCardMessage { Action = CoopCardAction.Flight, Card = Id(first), Revision = 1,
            Position = release, Rotation = Quaternion.identity, Velocity = Vector3.right * 2f };
        session.Receive(Host, flight);
        // Drop five consecutive unreliable 15 Hz samples. The reliable flight and final landing still arrive.
        float start = Time.unscaledTime;
        while (Time.unscaledTime - start < .39f) { session.Tick(); yield return null; }
        session.Tick();
        Assert.That(first.transform.position.y, Is.InRange(floor.transform.position.y + .035f, release.y - .2f),
            "the visible replica should fall during the sample gap and stop at the floor");
        Assert.That(first.transform.position.x, Is.GreaterThan(release.x + .45f));
        flight.Action = CoopCardAction.Ground;
        flight.Revision++;
        flight.Position = floor.transform.position + new Vector3(.66f, .055f, 0f);
        session.Receive(Host, flight);
        Assert.That(Vector3.Distance(first.transform.position, flight.Position), Is.LessThan(.0001f));
    }

    [Test]
    public void DelayedFlightSamplesCannotMoveALandedCard()
    {
        StartSession(Guest);
        var packet = new CoopCardMessage { Action = CoopCardAction.Flight, Card = Id(first), Revision = 1,
            Rotation = Quaternion.identity, Position = Vector3.up };
        session.Receive(Host, packet);
        Assert.That(first.HasActivePhysics, Is.False);
        packet.Action = CoopCardAction.Motion;
        packet.Position = Vector3.one;
        packet.Request = 2;
        session.Receive(Host, packet);
        var landing = new CoopCardMessage { Action = CoopCardAction.Ground, Card = packet.Card, Revision = 2,
            Position = new Vector3(2, .5f, 3), Rotation = Quaternion.Euler(18, 45, 173) };
        session.Receive(Host, landing);
        session.Receive(Host, packet);
        session.Tick();
        Assert.That(Vector3.Distance(first.transform.position, landing.Position), Is.LessThan(.0001f));
        Assert.That(Quaternion.Angle(first.transform.rotation, landing.Rotation), Is.LessThan(.05f));
    }

    [Test]
    public void VoiceUsesRoomMembershipAndSpeakerIdentity()
    {
        var peers = new List<ulong> { Host, Guest, 33, 44 };
        Assert.That(CoopVoiceRoute.Accept(7, 7, Host, Host, Guest, Guest, peers), Is.True);
        Assert.That(CoopVoiceRoute.Accept(7, 7, 33, Host, Host, Guest, peers), Is.True);
        Assert.That(CoopVoiceRoute.Accept(7, 7, Host, Host, Guest, 33, peers), Is.False);
        Assert.That(CoopVoiceRoute.Accept(7, 7, 33, Host, Guest, Guest, peers), Is.False);
        Assert.That(CoopVoiceRoute.Accept(7, 8, 33, Host, Host, Guest, peers), Is.False);
        peers.Remove(Guest);
        Assert.That(CoopVoiceRoute.Accept(7, 7, 33, Host, Host, Guest, peers), Is.False);
    }

    [Test]
    public void ShortVoiceBurstsFinishBeforeTheNextUtterance()
    {
        var buffer = new CoopVoiceBuffer();
        var output = new float[240];
        foreach (byte level in new byte[] { 32, 64 })
        {
            var syllable = new byte[240];
            for (int i = 1; i < syllable.Length; i += 2) syllable[i] = level;
            buffer.Write(syllable, syllable.Length);
            for (int i = 0; i < 10; i++)
            {
                buffer.Read(output);
                Assert.That(output.All(sample => sample == 0f), Is.True);
            }
            buffer.Read(output);
            Assert.That(output.Take(120).All(sample => sample == level / 128f), Is.True);
            Assert.That(output.Skip(120).All(sample => sample == 0f), Is.True);
            buffer.Read(output);
            Assert.That(output.All(sample => sample == 0f), Is.True);
        }
    }

    [Test]
    public void VoiceBuffersJitterAndProducesSilenceAfterTheSpeakerStops()
    {
        var audio = new CoopVoiceBuffer();
        var pcm = new byte[4800];
        for (int i = 1; i < pcm.Length; i += 2) pcm[i] = 64;
        var output = new float[120];
        audio.Write(pcm, 240);
        audio.Read(output);
        Assert.That(output.All(s => s == 0f), Is.True);
        audio.Write(pcm, pcm.Length - 240);
        for (int chunk = 0; chunk < 20; chunk++)
        {
            audio.Read(output);
            Assert.That(output.All(s => s == .5f), Is.True);
        }
        audio.Read(output);
        Assert.That(output.All(s => s == 0f), Is.True);
    }

    static SkillSaveRecord SingleRoomPoint() => new SkillSaveRecord {
        version = 2, completedRows = new[] { "room-a:row:0", "room-b:row:0" }
    };

    bool previousSkillTestInShop;
    SkillSaveRecord BeginSkillTest()
    {
        var previous = SkillProgress.Capture();
        previousSkillTestInShop = CoopSession.InShop;
        typeof(CoopSession).GetProperty(nameof(CoopSession.InShop)).SetValue(null, true);
        return previous;
    }

    void RestoreSkillsAfterTest(SkillSaveRecord previous)
    {
        session?.Dispose();
        session = null;
        try
        {
            if (previous != null) SkillProgress.Restore(previous);
            else typeof(SkillProgress).GetMethod("Reset", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        }
        finally { typeof(CoopSession).GetProperty(nameof(CoopSession.InShop)).SetValue(null, previousSkillTestInShop); }
    }

    [TestCase(CardSkill.ShelfGuide)]
    [TestCase(CardSkill.Insight)]
    [TestCase(CardSkill.Autoshelving)]
    public void SharedPurchaseAllowsConcurrentUseAndReconnectRestoresOnlyOwnTimer(CardSkill ability)
    {
        int skill = (int)ability;
        var previous = BeginSkillTest();
        var guestStream = Guid.NewGuid();
        try
        {
            StartSession(Host);
            SkillProgress.Restore(SingleRoomPoint());
            session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync, Card = guestStream, Request = 1 });
            var buy = new CoopCardMessage { Action = CoopCardAction.SkillUpgrade, Card = guestStream,
                Request = 1, PhysicalPose = (byte)skill };
            session.Receive(Guest, buy);
            session.Receive(Guest, buy);
            Assert.That(SkillProgress.Level(skill), Is.EqualTo(1));
            Assert.That(SkillProgress.Points, Is.Zero);
            Assert.That(session.RequestSkillUpgrade((int)CardSkill.Sort), Is.False);

            var snapshot = delivered.Last(m => m.Action == CoopCardAction.SkillSnapshot && m.PhysicalPose == skill);
            var use = buy;
            use.Action = CoopCardAction.SkillUse;
            use.Request = 2;
            use.Revision = snapshot.Revision;
            session.Receive(Guest, use);
            var grant = delivered.Single(m => m.Action == CoopCardAction.SkillGrant);
            int hostUses = 0;
            Assert.That(session.RequestSkillUse(skill, () => { hostUses++; return 0f; }), Is.True);
            Assert.That(hostUses, Is.EqualTo(1));
            var result = grant;
            result.Action = CoopCardAction.SkillResult;
            result.Position.x = 0f;
            session.Receive(Guest, result);
            SkillProgress.Tick(2f);
            session.Receive(Guest, result);
            Assert.That(SkillProgress.ActiveTime(skill), Is.EqualTo(SkillCatalog.Effect(skill, 1) - 2f));
            Assert.That(SkillProgress.Cooldown(skill), Is.EqualTo(SkillCatalog.Cooldown(skill, 1)));

            delivered.Clear();
            session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync, Card = Guid.NewGuid(), Request = 1 });
            var replay = delivered.ToArray();
            Assert.That(replay.Count(m => m.Action == CoopCardAction.SkillSnapshot), Is.EqualTo(SkillCatalog.Count));
            session.Dispose();
            SkillProgress.Restore(null, true);
            StartSession(Guest, synchronized: false);
            Assert.That(session.SkillsReady, Is.False);
            foreach (var m in replay) session.Receive(Host, m);
            Assert.That(session.SkillsReady, Is.True);
            Assert.That(SkillProgress.CompletedRows, Is.EqualTo(2));
            Assert.That(SkillProgress.Level(skill), Is.EqualTo(1));
            Assert.That(SkillProgress.Points, Is.Zero);
            Assert.That(SkillProgress.ActiveTime(skill), Is.EqualTo(SkillCatalog.Effect(skill, 1)).Within(0.15f));
            Assert.That(SkillProgress.Cooldown(skill), Is.EqualTo(SkillCatalog.Cooldown(skill, 1)));
            session.Receive(Host, snapshot);
            Assert.That(session.RequestSkillUse(skill, () => 0f), Is.False);
        }
        finally { RestoreSkillsAfterTest(previous); }
    }

    [Test]
    public void GuestRunsOneLocalEffectOnlyAfterTheMatchingHostGrant()
    {
        int skill = (int)CardSkill.Sort;
        var previous = BeginSkillTest();
        try
        {
            StartSession(Host);
            SkillProgress.Restore(SingleRoomPoint());
            Assert.That(session.RequestSkillUpgrade(skill), Is.True);
            session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync, Card = Guid.NewGuid(), Request = 1 });
            var replay = delivered.ToArray();
            session.Dispose();
            SkillProgress.Restore(null, true);
            StartSession(Guest, synchronized: false);
            foreach (var m in replay) session.Receive(Host, m);
            delivered.Clear();
            int uses = 0;
            Assert.That(session.RequestSkillUse(skill, () => { uses++; return 0f; }), Is.True);
            var grant = delivered.Single(m => m.Action == CoopCardAction.SkillUse);
            grant.Action = CoopCardAction.SkillGrant;
            var unrelated = grant;
            unrelated.Card = Guid.NewGuid();
            session.Receive(Host, unrelated);
            session.Receive(Guest, grant);
            Assert.That(uses, Is.Zero);
            session.Receive(Host, grant);
            session.Receive(Host, grant);
            Assert.That(uses, Is.EqualTo(1));
            Assert.That(delivered.Count(m => m.Action == CoopCardAction.SkillResult && m.Request == grant.Request), Is.EqualTo(2));
            grant.Action = CoopCardAction.SkillReply;
            grant.Position.x = 1f;
            session.Receive(Host, grant);
            grant.Action = CoopCardAction.SkillGrant;
            session.Receive(Host, grant);
            Assert.That(uses, Is.EqualTo(1));
        }
        finally { RestoreSkillsAfterTest(previous); }
    }

    [Test]
    public void RoomCheckpointPersistsSharedSkillUpgradeAndTimersWithoutMovingAnyCards()
    {
        int skill = (int)CardSkill.Insight;
        string path = System.IO.Path.Combine(Application.temporaryCachePath, Guid.NewGuid() + ".json");
        var previous = BeginSkillTest();
        try
        {
            StartSession(Host);
            SkillProgress.Restore(SingleRoomPoint());
            Assert.That(session.UseCheckpoint(path, false), Is.True);
            Assert.That(session.RequestSkillUpgrade(skill), Is.True);
            Assert.That(session.RequestSkillUse(skill, () => -1f), Is.False);
            Assert.That(SkillProgress.Cooldown(skill), Is.Zero);
            Assert.That(session.RequestSkillUse(skill, () => 0f), Is.True);
            SkillProgress.Tick(3f);
            Assert.That(session.FlushCheckpoint(), Is.True);
            session.Dispose();
            SkillProgress.Restore(null, true);
            StartSession(Host);
            Assert.That(session.UseCheckpoint(path, true), Is.True);
            Assert.That(SkillProgress.Level(skill), Is.EqualTo(1));
            Assert.That(SkillProgress.Points, Is.Zero);
            Assert.That(SkillProgress.ActiveTime(skill), Is.EqualTo(SkillCatalog.Effect(skill, 1) - 3f));
            Assert.That(SkillProgress.Cooldown(skill), Is.EqualTo(SkillCatalog.Cooldown(skill, 1)));
            Assert.That(session.RequestSkillUse(skill, () => 0f), Is.False);
        }
        finally
        {
            RestoreSkillsAfterTest(previous);
            System.IO.File.Delete(path);
            System.IO.File.Delete(path + ".bak");
        }
    }

    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator FullSendQueueRetriesSkipSnapshotAndLiveChangeInOrder()
    {
        var refused = new HashSet<(CoopCardAction, uint)>();
        var accepted = new List<CoopCardMessage>();
        bool Enqueue(ulong _, CoopCardMessage message)
        {
            if (refused.Add((message.Action, message.Revision))) return false;
            accepted.Add(message);
            return true;
        }
        session = new CoopShopCards(Host, Host, new[] { Host, Guest }, (_, m) => delivered.Add(m),
            _ => root.transform, trySendCatchup: Enqueue);
        var commit = typeof(CoopShopCards).GetMethod("Commit", BindingFlags.NonPublic | BindingFlags.Instance,
            null, new[] { typeof(CoopCardMessage) }, null);
        var move = new CoopCardMessage { Action = CoopCardAction.Ground, Card = Id(first), Rotation = Quaternion.identity };
        for (int i = 0; i < 535; i++) commit.Invoke(session, new object[] { move });
        var sync = new CoopCardMessage { Action = CoopCardAction.Sync, Card = Guid.NewGuid() };
        session.Receive(Guest, sync);
        session.Tick();
        Assert.That(accepted, Is.Empty);
        yield return new WaitForSecondsRealtime(.07f);
        session.Tick();
        var skip = accepted.Single();
        Assert.That(skip.Action, Is.EqualTo(CoopCardAction.SnapshotSkip));
        Assert.That(skip.Request, Is.EqualTo(534));
        sync.Revision = skip.Request;
        session.Receive(Guest, sync);
        session.Tick();
        Assert.That(accepted.Count, Is.EqualTo(1));
        yield return new WaitForSecondsRealtime(.07f);
        session.Tick();
        Assert.That(accepted[1].Revision, Is.EqualTo(535));
        Assert.That(accepted[1].Snapshot, Is.EqualTo(1));
        commit.Invoke(session, new object[] { move });
        session.Tick();
        yield return new WaitForSecondsRealtime(.07f);
        session.Tick();
        Assert.That(accepted.Select(m => m.Revision), Is.EqualTo(new uint[] { 0, 535, 536 }));
        Assert.That(accepted[2].Snapshot, Is.Zero);
    }

    [Test]
    public void LongSessionRepairsMissingSnapshotBeforeGoingLive()
    {
        StartSession(Host);
        var authority = session;
        var commit = typeof(CoopShopCards).GetMethod("Commit", BindingFlags.NonPublic | BindingFlags.Instance, null,
            new[] { typeof(CoopCardMessage) }, null);
        var move = new CoopCardMessage { Action = CoopCardAction.Ground, Card = Id(first), Rotation = Quaternion.identity };
        try
        {
            for (int i = 0; i < 535; i++)
            {
                move.Position = new Vector3(i % 3, .05f, 1f);
                commit.Invoke(authority, new object[] { move });
            }
            authority.Tick();
            StartSession(Guest, false);
            session.Tick();
            var sync = delivered.Last(m => m.Action == CoopCardAction.Sync);
            delivered.Clear();
            authority.Receive(Guest, sync);
            authority.Tick();
            var skip = delivered.Single(m => m.Action == CoopCardAction.SnapshotSkip);
            session.Receive(Host, delivered.First(m => m.Action == CoopCardAction.Progress));
            var outOfOrder = move;
            outOfOrder.Revision = 535;
            session.Receive(Host, outOfOrder);
            Assert.That(session.ReadyForInteraction, Is.False);
            sync.Request |= 2;
            delivered.Clear();
            authority.Receive(Guest, sync);
            authority.Tick();
            Assert.That(delivered.Count(m => m.Action == CoopCardAction.SnapshotSkip), Is.EqualTo(1));
            session.Receive(Host, skip);
            session.Receive(Host, skip);
            sync.Revision = skip.Request;
            authority.Receive(Guest, sync);
            authority.Tick();
            var current = delivered.Single(m => m.Action == CoopCardAction.Ground);
            session.Receive(Host, current);
            session.Receive(Host, current);
            Assert.That(session.ReadyForInteraction, Is.True);
            Assert.That(current.Revision, Is.EqualTo(535));
            delivered.Clear();
            move.Position += Vector3.right;
            commit.Invoke(authority, new object[] { move });
            authority.Tick();
            var delta = delivered.Single(m => m.Action == CoopCardAction.Ground);
            Assert.That(delta.Revision, Is.EqualTo(536));
            session.Receive(Host, delta);
            Assert.That(Vector3.Distance(first.transform.position, move.Position), Is.LessThan(.01f));
        }
        finally { authority.Dispose(); }
    }

    [Test]
    public void CoopMilestonesOnlyIncludeThresholdsCrossedWhilePresent()
    {
        int ten = Enumerable.Range(0, SteamSkillAchievements.MilestoneCount).Single(i => SteamSkillAchievements.RequiredRows(i) == 10);
        ulong finish = 1UL << SteamSkillAchievements.MilestoneCount;
        Assert.That(SteamSkillAchievements.CrossedGoals(9, false, 11, true), Is.EqualTo((3UL << ten) | finish));
        Assert.That(SteamSkillAchievements.CrossedGoals(10, false, 11, false), Is.EqualTo(1UL << (ten + 1)));
        Assert.That(SteamSkillAchievements.CrossedGoals(11, true, 11, true), Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FinalProgressReplayHonorsWhichSideOfTheLastPlacementGuestJoined(bool joinedAfterFinish)
    {
        StartSession(Guest);
        const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
        var stream = (Guid)typeof(CoopShopCards).GetField("stream", fields).GetValue(session);
        var seen = typeof(CoopShopCards).GetField("observedGoals", fields);
        var progress = new CoopCardMessage { Action = CoopCardAction.Progress, Card = stream,
            Request = 10, SkillRun = 10, PhysicalPose = (byte)(joinedAfterFinish ? 7 : 4) };
        session.Receive(Host, progress);
        Assert.That((ulong)seen.GetValue(session), Is.Zero);
        progress.PhysicalPose |= 1;
        session.Receive(Host, progress);
        session.Receive(Host, progress);
        ulong expected = joinedAfterFinish ? 0UL : 1UL << SteamSkillAchievements.MilestoneCount;
        Assert.That((ulong)seen.GetValue(session), Is.EqualTo(expected));
    }

    [TestCase(1)]
    [TestCase(2)]
    public void OldCheckpointFindsRenamedAndMovedShelfByBakedIdentity(int version)
    {
        string path = System.IO.Path.Combine(Application.temporaryCachePath, Guid.NewGuid() + ".json");
        using var hash = System.Security.Cryptography.SHA256.Create();
        var position = slot.transform.position;
        // This is the exact path/position algorithm used by existing saves.
        string pathKey = PersistentId.BuildPathFallback(slot.transform) + string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "@{0},{1},{2}", Mathf.RoundToInt(position.x * 1000), Mathf.RoundToInt(position.y * 1000), Mathf.RoundToInt(position.z * 1000));
        Guid legacy = new Guid(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(pathKey)).Take(16).ToArray());
        var map = root.AddComponent<CoopSceneIdentities>();
        typeof(CoopSceneIdentities).GetField("entries", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(map,
            new[] { new CoopSceneIdentities.Entry { target = slot.transform, id = legacy.ToString("N") } });
        slot.name = "Moved display";
        slot.transform.position += Vector3.right * 3;
        try
        {
            var json = "{\"version\":" + version + ",\"items\":[{\"id\":\"" + Id(first) + "\",\"slot\":\"" +
                legacy + "\",\"rotation\":{\"w\":1}}]}";
            System.IO.File.WriteAllText(path, json);
            StartSession(Host);
            Assert.That(session.UseCheckpoint(path, true), Is.True);
            Assert.That(slot.OccupiedCard, Is.SameAs(first));
            session.Dispose();
            session = null;
        }
        finally { System.IO.File.Delete(path); System.IO.File.Delete(path + ".bak"); }
    }

    [Test]
    public void HostReservesAllFivePackProductsAgainstConcurrentPickups()
    {
        var previous = MinorSkillProgress.Capture();
        var extra = new List<WorldCard>();
        try
        {
            MinorSkillProgress.Restore(null);
            for (int i = 0; i < 12; i++)
                extra.Add(CardFactory.CreateWorldCard(Vector3.up, Quaternion.identity, first.Definition, 0));
            var obj = new GameObject("Capacity pack");
            obj.transform.SetParent(root.transform, false);
            fixturePack = obj.AddComponent<WorldBoosterPack>();
            fixturePack.Initialize(null, preRolledContents: CardCatalog.All.Take(5).ToArray());
            StartSession(Guest);
            Assert.That(session.PickupPack(fixturePack), Is.True);
            var packId = delivered.Last().Card;
            session.Dispose();
            StartSession(Host);
            delivered.Clear();
            session.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync });
            uint request = 0;
            bool Act(CoopCardAction action, Guid id)
            {
                uint version = delivered.LastOrDefault(m => m.Card == id && m.Action != CoopCardAction.Denied).Revision;
                int before = delivered.Count;
                session.Receive(Guest, new CoopCardMessage { Action = action, Card = id, Revision = version, Request = ++request });
                session.Tick();
                return delivered.Skip(before).Single(m => m.Card == id && (m.Action == CoopCardAction.Denied ||
                    m.Action == CoopCardAction.Held || m.Action == CoopCardAction.Ground || m.Action == CoopCardAction.PackClaimed)).Action != CoopCardAction.Denied;
            }
            for (int i = 0; i < 6; i++) Assert.That(Act(CoopCardAction.Take, Id(extra[i])), Is.True);
            Assert.That(Act(CoopCardAction.Take, packId), Is.True);
            Assert.That(Act(CoopCardAction.OpenPack, packId), Is.False);
            Assert.That(Act(CoopCardAction.Return, Id(extra[0])), Is.True);
            Assert.That(Act(CoopCardAction.OpenPack, packId), Is.True);
            Assert.That(Act(CoopCardAction.Take, Id(extra[6])), Is.False);
            MinorSkillProgress.Restore(new MinorSkillSaveRecord { unlockedSkillsMask = 1 << MinorSkillProgress.CapacityPlusTwo });
            Assert.That(Act(CoopCardAction.Take, Id(extra[6])), Is.True);
            Assert.That(Act(CoopCardAction.Take, Id(extra[7])), Is.True);
            Assert.That(Act(CoopCardAction.Take, Id(extra[8])), Is.False);
        }
        finally
        {
            session?.Dispose();
            session = null;
            foreach (var c in extra) if (c) UnityEngine.Object.DestroyImmediate(c.gameObject);
            MinorSkillProgress.Restore(previous);
        }
    }

    [TearDown]
    public void TearDown()
    {
        session?.Dispose();
        if (first) UnityEngine.Object.DestroyImmediate(first.gameObject);
        if (second) UnityEngine.Object.DestroyImmediate(second.gameObject);
        if (fixturePack) UnityEngine.Object.DestroyImmediate(fixturePack.gameObject);
        if (root) UnityEngine.Object.DestroyImmediate(root);
    }
}
