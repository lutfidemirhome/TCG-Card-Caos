using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class CoopCardSkillTests
{
    const ulong Host = 11, Guest = 22, Other = 33;
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<WorldCard> cards = new List<WorldCard>();
    readonly List<(ulong peer, CoopCardMessage packet)> sent = new List<(ulong, CoopCardMessage)>();
    GameObject root;
    CoopShopCards room;
    SkillSaveRecord original;
    bool wasInShop;

    [SetUp]
    public void SetUp()
    {
        original = SkillProgress.Capture();
        wasInShop = CoopSession.InShop;
        typeof(CoopSession).GetProperty(nameof(CoopSession.InShop)).SetValue(null, true);
        SkillProgress.Restore(new SkillSaveRecord { version = 2, levels = new[] { 1, 1, 1, 1, 1 } });
        root = new GameObject("Shared skills fixture");
    }

    [TearDown]
    public void TearDown()
    {
        room?.Dispose();
        room = null;
        foreach (WorldCard card in cards) if (card) UnityEngine.Object.DestroyImmediate(card.gameObject);
        cards.Clear();
        if (root) UnityEngine.Object.DestroyImmediate(root);
        sent.Clear();
        if (original != null) SkillProgress.Restore(original);
        else typeof(SkillProgress).GetMethod("Reset", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        typeof(CoopSession).GetProperty(nameof(CoopSession.InShop)).SetValue(null, wasInShop);
    }

    void StartRoom(ulong local, Func<int, float> handSkill = null)
    {
        room = new CoopShopCards(local, Host, new[] { Host, Guest, Other },
            (peer, value) => sent.Add((peer, value)), _ => root.transform, handSkill);
    }

    WorldCard Spawn(Vector3 position, CardDefinition art = null, PsaCardSet language = PsaCardSet.English)
    {
        WorldCard card = art ? CardFactory.CreateWorldCard(position, Quaternion.identity, art, 0)
            : CardFactory.CreateWorldPsaCard(position, Quaternion.identity, 8, 1, cardSet: language);
        cards.Add(card);
        CardGroundStack.Track(card);
        return card;
    }

    static Guid Id(WorldCard card) => Guid.Parse(PersistentId.Resolve(card));

    [TestCase(CardSkill.Sort, false)]
    [TestCase(CardSkill.Sort, true)]
    [TestCase(CardSkill.ShelfGuide, false)]
    [TestCase(CardSkill.ShelfGuide, true)]
    [TestCase(CardSkill.Insight, false)]
    [TestCase(CardSkill.Insight, true)]
    [TestCase(CardSkill.Autoshelving, false)]
    [TestCase(CardSkill.Autoshelving, true)]
    public void EmptyInitiatorCanUseAnEligibleTeammatesHandOnce(CardSkill ability, bool guestHasCards)
    {
        int skill = (int)ability, hostCalls = 0, guestCalls = 0;
        var fromGuest = new List<CoopCardMessage>();
        using var guestRoom = new CoopShopCards(Guest, Host, new[] { Host, Guest, Other },
            (_, value) => fromGuest.Add(value), _ => root.transform,
            _ => { guestCalls++; return guestHasCards ? 0f : -1f; });
        StartRoom(Host);
        guestRoom.Tick();
        room.Receive(Guest, fromGuest.Single(x => x.Action == CoopCardAction.Sync));
        foreach (var item in sent.ToArray()) if (item.peer == Guest) guestRoom.Receive(Host, item.packet);
        Assert.That(guestRoom.SkillsReady, Is.True);
        fromGuest.Clear();
        guestRoom.Tick();
        room.Receive(Guest, fromGuest.Single(x => x.Action == CoopCardAction.Sync && (x.Request & 4) != 0));
        sent.Clear();
        Assert.That(room.RequestSkillUse(skill, () => { hostCalls++; return -1f; }), Is.True);
        var grant = sent.Single(x => x.peer == Guest && x.packet.Action == CoopCardAction.SkillHandGrant).packet;
        Assert.That(sent.Any(x => x.peer == Other && x.packet.Action == CoopCardAction.SkillHandGrant), Is.False);
        Assert.That(hostCalls, Is.EqualTo(1));
        room.Receive(Other, new CoopCardMessage { Action = CoopCardAction.Sync, Card = Guid.NewGuid(), Request = 4 });
        Assert.That(sent.Any(x => x.peer == Other && x.packet.Action == CoopCardAction.SkillHandGrant), Is.False,
            "Joining during an ongoing skill does not replay the original button press");
        guestRoom.Receive(Host, grant);
        guestRoom.Receive(Host, grant);
        Assert.That(guestCalls, Is.EqualTo(1));
        var results = fromGuest.Where(m => m.Action == CoopCardAction.SkillHandResult).ToArray();
        Assert.That(results.Length, Is.EqualTo(2));
        foreach (var result in results) room.Receive(Guest, result);
        Assert.That(SkillProgress.Cooldown(skill) > 0f, Is.EqualTo(guestHasCards));
        Assert.That(SkillProgress.ActiveTime(skill), Is.EqualTo(guestHasCards && ability != CardSkill.Sort ? SkillCatalog.Effect(skill, 1) : 0));
    }

    [Test]
    public void TwoAssembleHandsContendingForTheSameCardReceiveDistinctCardsOnce()
    {
        CardDefinition art = CardCatalog.All.First(c => CardShelfSeries.TryGetSeriesId(c, out _));
        var firstAnchor = Spawn(Vector3.up, art);
        var secondAnchor = Spawn(Vector3.up + Vector3.right, art);
        var contested = Spawn(Vector3.right * 10f, art);
        var alternative = Spawn(Vector3.right * 11f, art);
        var spare = Spawn(Vector3.right * 12f, art);
        StartRoom(Host, _ => -1f);
        var guestStream = Guid.NewGuid();
        room.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync, Card = guestStream, Request = 4 });
        room.Receive(Other, new CoopCardMessage { Action = CoopCardAction.Sync, Card = Guid.NewGuid(), Request = 4 });
        room.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Take, Card = Id(firstAnchor), Request = 1 });
        room.Receive(Other, new CoopCardMessage { Action = CoopCardAction.Take, Card = Id(secondAnchor), Request = 1 });
        room.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.SkillUse, PhysicalPose = (byte)CardSkill.Assemble,
            Card = guestStream, Request = 2 });
        var initiator = sent.Single(x => x.peer == Guest && x.packet.Action == CoopCardAction.SkillGrant).packet;
        var teammate = sent.Single(x => x.peer == Other && x.packet.Action == CoopCardAction.SkillHandGrant).packet;
        var take = new CoopCardMessage { Action = CoopCardAction.AssemblePickup, Slot = Id(firstAnchor), Card = Id(contested),
            SkillRun = initiator.SkillRun, Request = 3 };
        room.Receive(Guest, take);
        take.Slot = Id(secondAnchor);
        take.SkillRun = teammate.SkillRun;
        room.Receive(Other, take);
        room.Receive(Other, take);
        Assert.That(contested.IsInHand && alternative.IsInHand && !spare.IsInHand, Is.True);
        initiator.Action = CoopCardAction.SkillResult;
        room.Receive(Guest, initiator);
        Assert.That(SkillProgress.Cooldown((int)CardSkill.Assemble), Is.GreaterThan(0f),
            "All hands see the cooldown as soon as one use succeeds");
        teammate.Action = CoopCardAction.SkillHandResult;
        room.Receive(Other, teammate);
        room.Tick();
        var collected = sent.Where(x => x.peer == Guest && x.packet.Action == CoopCardAction.Held && x.packet.SkillRun != 0)
            .Select(x => (x.packet.Actor, x.packet.Card)).ToArray();
        Assert.That(collected, Is.EquivalentTo(new[] { (Guest, Id(contested)), (Other, Id(alternative)) }));
        take.Card = Id(spare);
        take.Request++;
        room.Receive(Other, take);
        Assert.That(spare.IsInHand, Is.False, "A completed batch cannot claim another card");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AssembleUsesOneGrantForOneActorAndOneMatchingDistantCard(bool psa)
    {
        CardDefinition art = CardCatalog.All.First(c => CardShelfSeries.TryGetSeriesId(c, out _));
        var anchor = Spawn(Vector3.up, psa ? null : art);
        Vector3 far = Vector3.right * 21f;
        var wrong = Spawn(far, psa ? art : null);
        var match = Spawn(far + Vector3.forward, psa ? null : art, PsaCardSet.Japanese);
        var extra = Spawn(far + Vector3.back, psa ? null : art);
        StartRoom(Host);
        Guid stream = Guid.NewGuid();
        room.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync, Request = 1, Card = stream });
        room.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Take, Card = Id(anchor), Request = 1 });
        Assert.That(anchor.IsInHand, Is.True);

        var batch = new CoopCardMessage { Action = CoopCardAction.AssemblePickup, Slot = Id(anchor), Card = Id(match), Request = 2 };
        room.Receive(Guest, batch);
        Assert.That(match.IsInHand, Is.False, "Distant pickup requires an active Assemble grant");
        var use = new CoopCardMessage { Action = CoopCardAction.SkillUse, Card = stream, Request = 3, PhysicalPose = (byte)CardSkill.Assemble };
        room.Receive(Guest, use);
        batch.SkillRun = sent.Single(x => x.peer == Guest && x.packet.Action == CoopCardAction.SkillGrant).packet.SkillRun;
        Assert.That(batch.SkillRun, Is.Positive);
        batch.Request++;
        room.Receive(Other, batch);
        Assert.That(match.IsInHand, Is.False, "A second player cannot reuse the first player's grant");
        batch.Card = Id(wrong);
        room.Receive(Guest, batch);
        Assert.That(wrong.IsInHand, Is.False);
        batch.Card = Id(match);
        batch.Request++;
        room.Receive(Guest, batch);
        room.Receive(Guest, batch);
        Assert.That(match.IsInHand, Is.True, "Includes matching Japanese/English slabs of the same grade");
        batch.Card = Id(extra);
        batch.Request++;
        room.Receive(Guest, batch);
        Assert.That(extra.IsInHand, Is.False, "Level one collects at most one card");

        use.Action = CoopCardAction.SkillResult;
        use.Position.x = -1f;
        room.Receive(Guest, use);
        Assert.That(SkillProgress.Cooldown((int)CardSkill.Assemble), Is.GreaterThan(0f),
            "Host-confirmed card transfer consumes the shared use even after a failed acknowledgment");
    }

    [Test]
    public void AssembleCollectsAnOpenedPackCardAfterItsFirstOwnerDropsIt()
    {
        var art = CardCatalog.All.First(c => CardShelfSeries.TryGetSeriesId(c, out _));
        var selected = Spawn(Vector3.up, art);
        var packObject = new GameObject("Shared skill pack");
        packObject.transform.SetParent(root.transform);
        var pack = packObject.AddComponent<WorldBoosterPack>();
        pack.Initialize(null, preRolledContents: new[] { art });
        StartRoom(Guest);
        room.Receive(Host, new CoopCardMessage { Action = CoopCardAction.Progress });
        Assert.That(room.PickupPack(pack), Is.True);
        var preview = Spawn(Vector3.forward, art);
        CoopShopCards.BindReveal(pack, 0, preview);
        Assert.That(CoopShopCards.CollectReveal(preview), Is.True);
        var takePack = sent.Single(x => x.packet.Action == CoopCardAction.Take).packet;
        var collect = sent.Single(x => x.packet.Action == CoopCardAction.Collect).packet;
        room.Dispose();

        StartRoom(Host);
        var stream = Guid.NewGuid();
        room.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync, Request = 1, Card = stream });
        room.Receive(Other, takePack);
        room.Receive(Other, new CoopCardMessage { Action = CoopCardAction.OpenPack, Card = takePack.Card, Revision = 1, Request = 2 });
        room.Receive(Other, collect);
        var product = UnityEngine.Object.FindObjectsByType<WorldCard>().Single(card => Id(card) == collect.Card);
        cards.Add(product);
        Assert.That(product.IsInHand, Is.True);
        room.Receive(Other, new CoopCardMessage { Action = CoopCardAction.Return, Card = collect.Card, Revision = 3, Request = 3 });
        Assert.That(product.IsInHand, Is.False);
        room.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Take, Card = Id(selected), Request = 1 });
        var skill = new CoopCardMessage { Action = CoopCardAction.SkillUse, Card = stream, Request = 2, PhysicalPose = (byte)CardSkill.Assemble };
        room.Receive(Guest, skill);
        room.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.AssemblePickup, Card = collect.Card, Slot = Id(selected),
            Revision = 4, Request = 3, SkillRun = sent.Last(x => x.peer == Guest && x.packet.Action == CoopCardAction.SkillGrant).packet.SkillRun });
        skill.Action = CoopCardAction.SkillResult;
        room.Receive(Guest, skill);
        Assert.That(product.IsInHand && SkillProgress.Cooldown((int)CardSkill.Assemble) > 0f, Is.True);
    }

    [Test]
    public void TwoGuestsTryingTheLastSealedPackGetOneHolderAndOneDenial()
    {
        var node = new GameObject("Last sealed pack");
        node.transform.SetParent(root.transform, false);
        var pack = node.AddComponent<WorldBoosterPack>();
        pack.Initialize(null, preRolledContents: CardCatalog.All.Where(c => c.IsJapanese).Take(5).ToArray(), packSet: PackCardSet.Japanese);
        StartRoom(Host);
        var layout = typeof(CoopShopCards).GetField("layout", Private).GetValue(room);
        object[] args = { pack, Guid.Empty };
        Assert.That(layout.GetType().GetMethod("PackId").Invoke(layout, args), Is.True);
        room.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Sync });
        room.Receive(Other, new CoopCardMessage { Action = CoopCardAction.Sync });
        var take = new CoopCardMessage { Action = CoopCardAction.Take, Card = (Guid)args[1], Request = 1 };
        room.Receive(Guest, take);
        room.Receive(Other, take);
        room.Receive(Other, take);
        room.Tick();
        Assert.That(room.PickupPack(pack), Is.False);
        Assert.That(sent.Any(e => e.peer == Other && e.packet.Action == CoopCardAction.Denied && e.packet.Card == take.Card), Is.True);
        Assert.That(sent.Where(e => e.packet.Action == CoopCardAction.Held && e.packet.Card == take.Card)
            .Select(e => e.packet.Actor).Distinct(), Is.EquivalentTo(new[] { Guest }));
    }

    [TestCase(PsaCardSet.English)]
    [TestCase(PsaCardSet.Japanese)]
    public void TwoGuestsFillingTheSameLastPsaSlotKeepBothPrints(PsaCardSet language)
    {
        var cabinet = root.AddComponent<PsaCabinet>();
        var node = new GameObject("Last available PSA slot");
        node.transform.SetParent(root.transform, false);
        var slot = node.AddComponent<PsaCabinetSlot>();
        slot.SetSlotNumber(8);
        cabinet.CollectSlots();
        var first = Spawn(Vector3.up, language: language);
        var second = Spawn(Vector3.up + Vector3.right, language: language);
        StartRoom(Host);
        var layout = typeof(CoopShopCards).GetField("layout", Private).GetValue(room);
        var slotId = ((Dictionary<Component, Guid>)layout.GetType().GetField("SlotIds").GetValue(layout))[slot];
        room.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Take, Card = Id(first), Request = 1 });
        room.Receive(Other, new CoopCardMessage { Action = CoopCardAction.Take, Card = Id(second), Request = 1 });
        room.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Shelve, Card = Id(first), Slot = slotId, Request = 2, Revision = 1 });
        room.Receive(Other, new CoopCardMessage { Action = CoopCardAction.Shelve, Card = Id(second), Slot = slotId, Request = 2, Revision = 2 });
        Assert.That(slot.OccupiedCard, Is.SameAs(first));
        Assert.That(second.IsInHand, Is.True);
        Assert.That(sent.Any(x => x.peer == Other && x.packet.Action == CoopCardAction.Denied && x.packet.Card == Id(second)), Is.True);
    }

    [Test]
    public void RacingAutoshelfRequestsForDuplicatePsaPrintsLeaveTheSecondCardWithItsOwner()
    {
        var cabinet = root.AddComponent<PsaCabinet>();
        PsaCabinetSlot NewSlot(string name, float x)
        {
            var seat = new GameObject(name);
            seat.transform.SetParent(root.transform, false);
            seat.transform.localPosition = Vector3.right * x;
            var slot = seat.AddComponent<PsaCabinetSlot>();
            slot.SetSlotNumber(8);
            return slot;
        }
        var left = NewSlot("Left", -.2f);
        var right = NewSlot("Right", .2f);
        cabinet.CollectSlots();
        var first = Spawn(Vector3.up);
        var duplicate = Spawn(Vector3.up + Vector3.right);
        StartRoom(Host);
        var layout = typeof(CoopShopCards).GetField("layout", Private).GetValue(room);
        var ids = (Dictionary<Component, Guid>)layout.GetType().GetField("SlotIds").GetValue(layout);
        room.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Take, Card = Id(first), Request = 1 });
        room.Receive(Other, new CoopCardMessage { Action = CoopCardAction.Take, Card = Id(duplicate), Request = 1 });
        SkillProgress.Used((int)CardSkill.Autoshelving);
        room.Receive(Guest, new CoopCardMessage { Action = CoopCardAction.Shelve, PhysicalPose = 1, Card = Id(first),
            Slot = ids[left], Request = 2, Revision = 1 });
        room.Receive(Other, new CoopCardMessage { Action = CoopCardAction.Shelve, PhysicalPose = 1, Card = Id(duplicate),
            Slot = ids[right], Request = 2, Revision = 2 });
        Assert.That(left.OccupiedCard, Is.SameAs(first));
        Assert.That(right.IsEmpty && duplicate.IsInHand, Is.True);
        Assert.That(sent.Any(x => x.peer == Other && x.packet.Action == CoopCardAction.Denied && x.packet.Card == Id(duplicate)), Is.True);
    }

    [Test]
    public void LateGuestSeesSharedMarkersAndCanAutoshelveTheirOwnCard()
    {
        var shelf = root.AddComponent<CardShelf>();
        var holder = new GameObject("Shared target slot");
        holder.transform.SetParent(root.transform);
        var slot = holder.AddComponent<CardShelfSlot>();
        shelf.RefreshSlotCache();
        var art = CardCatalog.All.First(c => c.ShelfCategoryId == shelf.CategoryId && c.ShelfSlotNumber == slot.SlotNumber);
        var selected = Spawn(Vector3.zero, art);
        var match = Spawn(Vector3.right * 6, art);
        var hand = PlayerCardHand.Instance;
        if (!hand) hand = root.AddComponent<PlayerCardHand>();
        var skills = root.AddComponent<CardSkillController>();
        root.AddComponent<Camera>().enabled = false;
        var interaction = root.AddComponent<InteractionController>();
        typeof(CardSkillController).GetMethod("Start", Private).Invoke(skills, null);
        typeof(CardSkillController).GetField("_interaction", Private).SetValue(skills, interaction);
        StartRoom(Guest);
        room.Receive(Host, new CoopCardMessage { Action = CoopCardAction.Held, Card = Id(selected), Actor = Guest, Revision = 1 });
        room.Receive(Host, new CoopCardMessage { Action = CoopCardAction.Progress, Revision = 1 });
        for (int i = 0; i < SkillCatalog.Count; i++)
        {
            room.Receive(Host, new CoopCardMessage { Action = CoopCardAction.SkillSnapshot, PhysicalPose = (byte)i,
                Request = (uint)(i + 1), Revision = 1, Actor = Host, Position = new Vector3(1, 15, i >= 2 ? 5 : 0) });
        }
        Assert.That(room.SkillsReady && hand.SelectedHeldCard == selected, Is.True);
        typeof(CardSkillController).GetMethod("RefreshMarkers", Private).Invoke(skills, null);
        Assert.That(match.GetComponentInChildren<SkillMarker>(), Is.Not.Null, "Guest sees their Insight matches");
        Assert.That(shelf.transform.Find("SkillCabinetOutline"), Is.Not.Null, "Guest sees their Shelf Guide");
        var effect = typeof(CardSkillController).GetMethod("EffectActive", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.That((bool)effect.Invoke(null, new object[] { CardSkill.Autoshelving }), Is.True);
        typeof(InteractionController).GetProperty(nameof(InteractionController.AimedSkillShelf)).SetValue(interaction, shelf);
        typeof(InteractionController).GetField("_cachedSkillRow", Private).SetValue(interaction, slot.RowIndex);
        var auto = typeof(CardSkillController).GetMethod("TryAutoshelf", Private);
        Assert.That((bool)auto.Invoke(skills, new object[] { false }), Is.True);
        Assert.That((bool)auto.Invoke(skills, new object[] { true }), Is.True);
        Assert.That(sent.Single(x => x.packet.Action == CoopCardAction.Shelve).packet.Card, Is.EqualTo(Id(selected)));
        Assert.That(slot.IsEmpty && selected.IsHeld, Is.True, "Placement awaits the room owner's acknowledgment");
    }
}
