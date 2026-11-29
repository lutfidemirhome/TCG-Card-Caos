#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public partial class CoopShopQaPlayer
{
    readonly WorldCard[] upperCards = new WorldCard[3];
    readonly Component[] upperSlots = new Component[3];
    readonly Dictionary<Guid, Guid> galleryPlacements = new Dictionary<Guid, Guid>();
    static Vector3 UpperSpot(int floor) => new Vector3(-8.1f, ShopDecks[floor - 1], 1.45f);

    // These displays exist only inside the isolated players for this test.
    void BuildUpperFixtures()
    {
        for (int i = 0; i < upperCards.Length; i++)
        {
            var root = new GameObject("QA gallery display " + i);
            root.transform.position = UpperSpot(i == 0 ? 3 : 4) + Vector3.right * .45f * i + Vector3.up;
            var holder = new GameObject("Last slot");
            holder.transform.SetParent(root.transform, false);
            var start = root.transform.position - Vector3.forward * .4f;
            if (i == 0)
            {
                var shelf = root.AddComponent<CardShelf>();
                var seat = holder.AddComponent<CardShelfSlot>();
                upperSlots[i] = seat;
                shelf.RefreshSlotCache();
                var art = CardCatalog.All.First(c => c.ShelfCategoryId == shelf.CategoryId && c.ShelfSlotNumber == seat.SlotNumber);
                upperCards[i] = CardFactory.CreateWorldCard(start, Quaternion.identity, art, 0);
            }
            else
            {
                var cabinet = root.AddComponent<PsaCabinet>();
                var seat = holder.AddComponent<PsaCabinetSlot>();
                seat.SetSlotNumber(8);
                upperSlots[i] = seat;
                cabinet.CollectSlots();
                upperCards[i] = CardFactory.CreateWorldPsaCard(start, Quaternion.identity, 8, 1,
                    cardSet: i == 1 ? PsaCardSet.English : PsaCardSet.Japanese);
            }
            StableId(upperCards[i], 8000 + i);
        }
        pack = new GameObject("QA upper gallery Japanese pack").AddComponent<WorldBoosterPack>();
        pack.transform.position = UpperSpot(3) + Vector3.up * .07f;
        pack.Initialize(null, preRolledContents: CardCatalog.All.Where(c => c.IsJapanese).Take(5).ToArray(), packSet: PackCardSet.Japanese);
    }

    void PositionUpperActor(Vector3 floorPoint)
    {
        StandNear(peer == 2 ? floorPoint : floorPoint - Vector3.forward * 2f);
        if (peer == 2) return;
        bodies[2].position = floorPoint - Vector3.forward + Vector3.up * .05f;
        Camera.main.transform.LookAt(bodies[2].position + Vector3.up * 1.5f);
    }

    IEnumerator CheckRemoteGrip(Transform item)
    {
        if (peer == 2) yield break;
        var view = bodies[2].GetComponent<CoopAvatarView>();
        var name = view.GetComponentInChildren<TMPro.TextMeshPro>(true);
        while (!item.parent || !item.parent.GetComponent<CoopHeldAnchor>() ||
            (item.position - view.Grip.position).sqrMagnitude > .09f || !name.enabled) yield return null;
        Check(view.ItemsHeld > 0 && name.text == "Guest 2", "named remote avatar holding item at grip");
    }

    IEnumerator CarryPackOnStairs()
    {
        // Both endpoints and the middle tread are sampled from the actual stair collider.
        var gallery = GameObject.Find("Fourth Floor").transform;
        foreach (float progress in new[] { .1f, .5f, .9f })
        {
            var sample = new Vector3(-5.72f, Mathf.Lerp(ShopDecks[2], ShopDecks[3], progress),
                Mathf.Lerp(6.92f, 2.57f, progress));
            var step = Physics.RaycastAll(sample + Vector3.up * .45f, Vector3.down, .95f)
                .First(hit => hit.collider.transform.IsChildOf(gallery) && hit.normal.y > .9f);
            var feet = step.point + Vector3.up * .04f;
            bodies[2].position = feet;
            if (peer != 2)
            {
                StandNear(feet - Vector3.forward * 2f);
                Camera.main.transform.LookAt(feet + Vector3.up * 1.5f);
                yield return null;
                yield return CheckRemoteGrip(pack.transform);
                var name = bodies[2].GetComponentInChildren<TMPro.TextMeshPro>();
                var pixel = Camera.main.WorldToViewportPoint(name.transform.position);
                Check(pixel.x > 0 && pixel.x < 1 && pixel.y > 0 && pixel.y < 1 && pixel.z > 0,
                    "name remains inside the observer's view on the stair");
            }
            yield return WaitForPeers("stair-carry-" + Mathf.RoundToInt(progress * 10));
        }
    }

    IEnumerator UpperDisconnect(string action)
    {
        if (peer == 2)
        {
            net.Dispose();
            net = null;
            GameScenes.ReturnToMenu();
            while (!CoopSession.CanEnter) yield return null;
            WriteMarker(action + "-left");
        }
        while (!Exists(action + "-left")) yield return null;
        if (peer != 2)
        {
            fullRoster.Remove(2);
            // Presence removes the avatar before the authority receives its inventory tick.
            var old = bodies[2];
            bodies[2] = null;
            Destroy(old.gameObject);
            net.Tick();
        }
        yield return WaitForPeers(action + "-left-seen");
        if (peer != 2)
        {
            fullRoster.Add(2);
            bodies[2] = new GameObject("Returning guest 2").transform;
            var view = bodies[2].gameObject.AddComponent<CoopAvatarView>();
            view.Configure(CoopAppearance.SavedAppearance(1));
            view.SetPlayerName("Guest 2", CoopPlayerColors.For(2, peers), 2);
        }
        yield return WaitForPeers(action + "-admitted");
        if (peer == 2)
        {
            while (System.IO.File.Exists(Wire(1, peer, received[1] + 1))) received[1]++;
            yield return EnterFullShop();
        }
        yield return WaitForPeers(action + "-returned");
    }

    IEnumerator PlaceGalleryPrint(int floor)
    {
        var root = GameObject.Find(floor == 3 ? "Third Floor" : "Fourth Floor");
        var shelf = root.transform.Find("Japanese wall cabinets").GetComponentsInChildren<CardShelf>()
            .OrderBy(s => s.CategoryId, StringComparer.Ordinal).First();
        var layout = net.BotLayout;
        var item = layout.Cards.Where(p => p.Value.Definition && p.Value.ShelfCategoryId == shelf.CategoryId)
            .OrderBy(p => p.Value.Definition.DefinitionId, StringComparer.Ordinal).First();
        var card = item.Value;
        var slot = shelf.GetComponentsInChildren<CardShelfSlot>().Where(s => s.IsEmpty && shelf.IsCorrectPlacement(card, s))
            .OrderBy(s => layout.SlotIds[s]).First();
        Guid slotId = layout.SlotIds[slot];
        PositionUpperActor(card.transform.position);
        yield return WaitForPeers("at-gallery-print-" + floor);
        if (peer == 2) Check(localHand.TryPickup(card), "guest picks up the authored Japanese print");
        while (!card.IsHeld) yield return null;
        yield return CheckRemoteGrip(card.transform);
        var stand = slot.transform.position;
        stand.y = ShopDecks[floor - 1];
        PositionUpperActor(stand);
        yield return WaitForPeers("at-gallery-cabinet-" + floor);
        if (peer == 2) Check(net.RequestShelf(card, slot), "guest shelves the Japanese print");
        var display = layout.Slots[slotId];
        while (display.Occupant != card || card.IsFlyingToShelf) yield return null;
        Check(display.CorrectFor(card), "matching Japanese cabinet on floor " + floor);
        galleryPlacements.Add(slotId, item.Key);
        Record("gallery floor " + floor + " stored " + card.Definition.DefinitionId + " in " + slotId);
        yield return WaitForPeers("gallery-print-placed-" + floor);
    }

    IEnumerator CheckPlayerContacts()
    {
        var local = localHand.GetComponent<FirstPersonController>();
        var cc = local.GetComponent<CharacterController>();
        var entrance = local.transform.position;
        local.enabled = false;
        int partner = peer % 2 == 0 ? peer - 1 : peer + 1;
        var direction = peer % 2 == 0 ? Vector3.left : Vector3.right;
        var start = entrance - 1.2f * direction + (peer > 2 ? 2f : 0f) * Vector3.forward;
        var originals = peers.ToDictionary(id => id, id => bodies[id].position);
        foreach (int round in new[] { 0, 1 })
        {
            local.ApplyCoopContact(start);
            string phase = "contact-" + round;
            WriteMarker(phase + "-pose-" + peer, JsonUtility.ToJson(local.transform.position));
            yield return WaitForPeers(phase + "-positions");
            foreach (var id in peers)
                if ((int)id != peer)
                    bodies[id].position = JsonUtility.FromJson<Vector3>(System.IO.File.ReadAllText(ResultPath(phase + "-pose-" + id)));
            Physics.SyncTransforms();
            if (peer % 2 == round)
            {
                var obstacle = bodies[(ulong)partner].position;
                for (int step = 0; step < 65; step++) cc.Move(direction * .05f - Vector3.up * .012f);
                float gap = Vector3.Dot(obstacle - local.transform.position, direction);
                Check(gap > .44f && gap < .79f && cc.isGrounded, "player stopped against partner " + partner + " gap=" + gap);
                Record("physical contact with peer " + partner + ", centre distance " + gap.ToString("F3"));
            }
            yield return WaitForPeers(phase + "-complete");
        }
        foreach (var pair in originals)
            if ((int)pair.Key != peer) bodies[pair.Key].position = pair.Value;
        local.ApplyCoopContact(entrance);
        local.enabled = true;
        Physics.SyncTransforms();
    }

    IEnumerator UpperShop()
    {
        BeginPhase("upper gallery displays and remote grips", 260);
        yield return EnterFullShop();
        yield return WaitForPeers("upper-ready");
        yield return CheckPlayerContacts();
        foreach (int i in new[] { 0, 1, 2 })
        {
            var card = upperCards[i];
            PositionUpperActor(UpperSpot(i == 0 ? 3 : 4));
            yield return WaitForPeers("at-display-" + i);
            if (peer == 2) Check(localHand.TryPickup(card), "guest pickup " + i);
            while (!card.IsHeld) yield return null;
            yield return CheckRemoteGrip(card.transform);
            yield return WaitForPeers("carrying-" + i);
            if (peer == 2) Check(net.RequestShelf(card, upperSlots[i]), "guest placement " + i);
            while (!card.IsFlyingToShelf && net.BotLayout.Slots[net.BotLayout.SlotIds[upperSlots[i]]].Occupant != card) yield return null;
            if (i == 2)
            {
                if (peer == 2) Check(card.IsFlyingToShelf, "disconnect during Japanese PSA placement flight");
                yield return UpperDisconnect("psa-flight");
            }
            var occupied = net.BotLayout.Slots[net.BotLayout.SlotIds[upperSlots[i]]];
            while (occupied.Occupant != upperCards[i] || upperCards[i].IsFlyingToShelf) yield return null;
            yield return WaitForPeers("upper-display-" + i);
        }

        BeginPhase("guest places authored Japanese prints on both new floors", 90);
        yield return PlaceGalleryPrint(3);
        yield return PlaceGalleryPrint(4);

        BeginPhase("carry sealed pack upstairs and disconnect", 220);
        PositionUpperActor(UpperSpot(3));
        yield return WaitForPeers("at-pack");
        if (peer == 2) Check(localHand.TryPickupPack(pack), "guest picks up sealed pack");
        while (!pack.IsHeld) yield return null;
        yield return CarryPackOnStairs();
        PositionUpperActor(UpperSpot(4));
        yield return CheckRemoteGrip(pack.transform);
        yield return WaitForPeers("carrying-upstairs");
        yield return UpperDisconnect("sealed");
        while (!pack || pack.IsHeld || Mathf.Abs(pack.transform.position.y - ShopDecks[3]) > .2f) yield return null;
        yield return WaitForPeers("sealed-on-fourth-floor");

        BeginPhase("disconnect during five-card reveal collection", 220);
        PositionUpperActor(UpperSpot(4));
        yield return WaitForPeers("at-reveal");
        if (peer == 2)
        {
            Check(localHand.TryPickupPack(pack), "pick up released pack");
            while (!pack.IsHeld) yield return null;
            Check(localHand.TryOpenHeldPackFromInput(), "guest opens released pack");
            while (!localHand.IsAwaitingRevealCollect) yield return null;
            localHand.RequestRevealCollect();
            while (!productIds.Any(id => net.BotLayout.Cards.TryGetValue(id, out var c) && c.IsFlyingToHand)) yield return null;
            WriteMarker("reveal-flight");
        }
        while (!Exists("reveal-flight")) yield return null;
        yield return UpperDisconnect("collect-flight");
        foreach (var id in productIds)
        {
            WorldCard card;
            while (!net.BotLayout.Cards.TryGetValue(id, out card) || card.IsInHand ||
                Mathf.Abs(card.transform.position.y - ShopDecks[3]) > .2f) yield return null;
            Check(card.Definition.IsJapanese, "restored Japanese print " + id);
        }
        Check(!net.BotLayout.UnconsumedPack(source) && productIds.Distinct().Count() == 5, "one complete pack transaction");
        Check(upperSlots.Select((slot, i) => net.BotLayout.Slots[net.BotLayout.SlotIds[slot]].Occupant == upperCards[i]).All(ok => ok),
            "all upper displays survived reconnects");
        foreach (var placement in galleryPlacements)
            Check(net.BotLayout.Slots[placement.Key].Occupant == net.BotLayout.Cards[placement.Value],
                "authored Japanese print kept its cabinet after reconnect");
        Record("three remote grips/displays and three guest reconnects verified on all replicas");
        yield return WaitForPeers("upper-finished");
        net.Dispose();
        net = null;
    }
}
#endif
