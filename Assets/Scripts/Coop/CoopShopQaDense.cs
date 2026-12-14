#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using TMPro;
using UnityEngine;

public partial class CoopShopQaPlayer
{
    // Ordered links on the same machine. Thousands of snapshot messages share a file per
    // direction. Each receiver still processes the production protocol one packet at a time.
    bool streamTransport;
    readonly FileStream[] writers = new FileStream[5], readers = new FileStream[5];
    readonly byte[] packetBytes = new byte[MessageSize];
    double firstSnapshotAt;
    bool rejectedSnapshot, rejectedLive, awaitingRetry;
    CoopCardMessage rejectedMessage;
    bool TrySendShopReplay(ulong to, CoopCardMessage message)
    {
        if (mode == "dense-join" && peer == 1 && to == 4)
        {
            if (awaitingRetry)
            {
                Check(message.Action == rejectedMessage.Action && message.Revision == rejectedMessage.Revision &&
                    message.Card == rejectedMessage.Card && message.Request == rejectedMessage.Request,
                    "host skipped a reliable update after queue rejection");
                awaitingRetry = false;
            }
            else if ((message.Snapshot != 0 && !rejectedSnapshot) ||
                (message.Snapshot == 0 && message.Action != CoopCardAction.SnapshotSkip && !rejectedLive))
            {
                if (message.Snapshot != 0) rejectedSnapshot = true; else rejectedLive = true;
                rejectedMessage = message;
                awaitingRetry = true;
                Record($"peer 4 queue temporarily full for {message.Action} revision {message.Revision}, snapshot={message.Snapshot}");
                return false;
            }
        }
        Send(to, message);
        return true;
    }

    void WriteShopPacket(int to, CoopCardMessage message)
    {
        writers[to] ??= new FileStream(ResultPath($"link-{peer}-{to}.bin"), FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite);
        MemoryMarshal.Write(packetBytes.AsSpan(), ref message);
        writers[to].Write(packetBytes, 0, MessageSize);
    }
    void ReadShopPackets()
    {
        foreach (var stream in writers) stream?.Flush();
        foreach (var sender in peers)
        {
            int from = (int)sender;
            if (from == peer) continue;
            var input = readers[from];
            if (input == null)
            {
                var path = ResultPath($"link-{from}-{peer}.bin");
                if (!File.Exists(path)) continue;
                readers[from] = input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            }
            long available = input.Length - input.Position;
            for (int i = 0; i < Mathf.Min(128, (int)(available / MessageSize)); i++)
            {
                int n = 0;
                while (n < MessageSize)
                {
                    int count = input.Read(packetBytes, n, MessageSize - n);
                    Check(count > 0, "truncated local packet stream");
                    n += count;
                }
                var message = MemoryMarshal.Read<CoopCardMessage>(packetBytes.AsSpan());
                net.Receive(sender, message);
                if (peer == 4 && mode == "dense-join" && firstSnapshotAt == 0 && message.Snapshot != 0)
                {
                    firstSnapshotAt = Time.realtimeSinceStartupAsDouble;
                    WriteMarker("fourth-receiving");
                }
            }
        }
    }
    void OnDestroy()
    {
        foreach (var stream in readers) stream?.Dispose();
        foreach (var stream in writers) stream?.Dispose();
    }
    void DismissCabinetHelp()
    {
        if (CabinetTutorialView.ConsumesInput && GamePause.IsPaused)
            Invoke(FindAnyObjectByType<CabinetTutorialView>(), "Dismiss");
    }
    Dictionary<Guid, Guid> ReadDisplayPlan() => File.ReadLines(ResultPath("../plan.tsv"))
        .Select(line => line.Split('\t')).ToDictionary(pair => Guid.Parse(pair[0]), pair => Guid.Parse(pair[1]));

    void RestoreRoomCopy(string filename)
    {
        string copy = ResultPath("working-room.json");
        File.Copy(ResultPath("../" + filename), copy);
        Check(net.UseCheckpoint(copy, true), "open isolated room " + filename);
    }

    ShopDogArea denseArea;

    void StandAtDenseShelf(int actor, Component slot, Vector3 target)
    {
        Transform cabinet = slot is CardShelfSlot ? slot.GetComponentInParent<CardShelf>().transform
            : slot.GetComponentInParent<PsaCabinet>().transform;
        float floor = denseArea.FloorBelow(cabinet.position.y);
        for (int i = 0; i < 16; i++)
        {
            var feet = target + Quaternion.Euler(0, i * 22.5f, 0) * Vector3.back;
            if (!denseArea.TryFootHeight(feet, floor, out float height)) continue;
            feet.y = height;
            var eye = feet + Vector3.up * 1.6f;
            var aim = target - eye;
            if (InteractionOcclusion.IsOccluded(new Ray(eye, aim), aim.magnitude, 6f)) continue;
            if (actor == peer) new ShopViewpoint { feet = feet, target = target }.Apply();
            else bodies[actor].position = feet;
            return;
        }
        Check(false, $"no visible standing position at cabinet {cabinet.name}, floor {floor:F2}, slot {target:F2}");
    }

    IEnumerator PlaceAsGuest(int actor, Guid id, Guid slotId, string phase)
    {
        var layout = net.BotLayout;
        var card = layout.Cards[id];
        var display = layout.Slots[slotId];
        var component = layout.SlotIds.First(p => p.Value == slotId).Key;
        // The test transport carries inventory. Publish the same interaction pose at each peer.
        if (peer == actor) StandNear(card.transform.position);
        else bodies[actor].position = card.transform.position - Vector3.forward;
        WriteMarker(phase + "-take-ready-" + peer);
        while (!Exists(phase + "-take-ready-1")) yield return null;
        if (peer == actor)
        {
            DismissCabinetHelp();
            Check(localHand.TryPickup(card), phase + " pickup");
        }
        while (!card.IsHeld) { DismissCabinetHelp(); yield return null; }
        StandAtDenseShelf(actor, component, display.Position);
        WriteMarker(phase + "-shelf-ready-" + peer);
        while (!Exists(phase + "-shelf-ready-1")) yield return null;
        if (mode == "dense-resume") yield return WaitForPeers(phase + "-held");
        if (peer == actor) Check(net.RequestShelf(card, component), phase + " place");
        while (display.Occupant != card || card.IsFlyingToShelf) { DismissCabinetHelp(); yield return null; }
    }

    IEnumerator VerifyDenseDisplays(int expected, Dictionary<Guid, Guid> plan, string phase)
    {
        while (GameProgressCounter.Capture().cardsPlaced != expected) yield return null;
        var layout = net.BotLayout;
        int count = 0;
        foreach (var pair in plan)
        {
            var slot = layout.Slots[pair.Value];
            if (!slot.Occupant) continue;
            Check(layout.CardIds[slot.Occupant] == pair.Key && slot.CorrectFor(slot.Occupant), "wrong print " + pair.Value);
            count++;
        }
        if (phase == "reopened" || phase == "late-join")
        {
            int complete = 0;
            foreach (var shelf in FindObjectsByType<CardShelf>())
            {
                var frame = shelf.GetComponentInChildren<CabinetSignCompleteView>(true);
                bool hasFrame = frame && frame.gameObject.activeInHierarchy;
                Check(hasFrame == shelf.IsComplete(), "restored sign must match its contents: " + shelf.name);
                if (hasFrame) complete++;
            }
            Check(complete > 0, "restored completed signs");
            Record(complete + " completed green signs before further interaction");
        }
        Check(count == expected, "local occupied slots " + count + " expected " + expected);
        using var sha = SHA256.Create();
        var digest = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(SavedDisplays(layout))));
        WriteMarker(phase + "-digest-" + peer, digest);
        yield return WaitForPeers(phase + "-checked");
        Check(peers.All(id => File.ReadAllText(ResultPath(phase + "-digest-" + id)) == digest), phase + " replicas disagree");
        Record($"{phase}: {count} identical, individually verified card/slot pairs, SHA-256 {digest}");
    }

    IEnumerator DenseRoom()
    {
        bool resume = mode == "dense-resume";
        BeginPhase(mode + " open authored shop", 800);
        streamTransport = true;
        if (peer != 1) while (!Exists("host-loaded")) yield return null;
        if (!resume && peer == 4) while (!Exists("ready-2") || !Exists("ready-3")) yield return null;
        double start = Time.realtimeSinceStartupAsDouble;
        yield return EnterFullShop();
        denseArea = FindAnyObjectByType<ShopDogArea>();
        var layout = net.BotLayout;
        var plan = ReadDisplayPlan();
        var components = layout.SlotIds.ToDictionary(p => p.Value, p => p.Key);
        if (peer == 1)
        {
            RestoreRoomCopy(resume ? "almost.json" : "dense.json");
            int count = layout.Slots.Values.Count(s => s.Occupant);
            Check(resume ? count == 10257 : count >= 9747 && count < 9800, "restored slot count " + count);
            var first = plan.First(p => !layout.Slots[p.Value].Occupant && layout.Cards.ContainsKey(p.Key));
            WriteMarker("during-join-card", first.Key.ToString());
            WriteMarker("host-loaded", count.ToString());
        }
        if (peer == 4 && !resume)
        {
            Check(firstSnapshotAt > 0, "late guest received a real state snapshot");
            Record(FormattableString.Invariant($"menu to interactive {(Time.realtimeSinceStartupAsDouble - start):F3}s; first snapshot packet to interactive {(Time.realtimeSinceStartupAsDouble - firstSnapshotAt):F3}s"));
        }
        WriteMarker("ready-" + peer);
        if (!resume)
        {
            if (peer == 1 || peer == 2)
            {
                while (!Exists("fourth-receiving")) yield return null;
                Guid id = Guid.Parse(File.ReadAllText(ResultPath("during-join-card")));
                yield return PlaceAsGuest(2, id, plan[id], "during-join");
                if (peer == 1)
                {
                    var extra = plan.First(p => !layout.Slots[p.Value].Occupant && layout.Cards.ContainsKey(p.Key));
                    var card = layout.Cards[extra.Key];
                    StandNear(card.transform.position);
                    Check(localHand.TryPickup(card), "host takes a second card during join");
                    yield return AwaitShopAction(() => card.IsHeld, "host pickup during join");
                    StandAtDenseShelf(1, components[extra.Value], layout.Slots[extra.Value].Position);
                    Check(net.RequestShelf(card, components[extra.Value]), "host shelves during join");
                    Check(!Exists("ready-4"), "both placements happened while fourth peer was receiving the snapshot");
                    Record("host and guest 2 shelved two distinct cards before guest 4 became interactive");
                }
            }
            yield return WaitForPeers("joined");
            yield return VerifyDenseDisplays(int.Parse(File.ReadAllText(ResultPath("host-loaded"))) + 2, plan, "late-join");
            if (peer == 1)
            {
                Check(rejectedSnapshot && rejectedLive && !awaitingRetry, "both refused packets reached late guest on retry");
                var lastPack = FindObjectsByType<WorldBoosterPack>().Single();
                StandNear(lastPack.transform.position);
                Check(localHand.TryPickupPack(lastPack), "pick up last pack");
                while (!lastPack.IsHeld) yield return null;
                Check(localHand.TryOpenHeldPackFromInput(), "open last pack");
                while (!localHand.IsAwaitingRevealCollect) yield return null;
                localHand.RequestRevealCollect();
                while (localHand.IsOpeningPack) yield return null;
                var remaining = plan.Where(p => !layout.Slots[p.Value].Occupant).OrderBy(p => p.Key).ToArray();
                var batch = remaining.Where(p => !layout.Cards[p.Key].IsInHand).ToArray();
                IEnumerator EmptyHand()
                {
                    while (localHand.OccupiedHandSlots > 0)
                    {
                        DismissCabinetHelp();
                        var card = localHand.SelectedHeldCard;
                        if (!card || !card.IsHeld) { yield return null; continue; }
                        var slot = plan[layout.CardIds[card]];
                        StandAtDenseShelf(1, components[slot], layout.Slots[slot].Position);
                        Check(net.RequestShelf(card, components[slot]), $"host place {card.name} at {layout.Slots[slot].Position:F2} from {localHand.transform.position:F2}");
                    }
                }
                yield return EmptyHand();
                int toPlace = batch.Length - 3;
                for (int i = 0; i < toPlace; i++)
                {
                    var card = layout.Cards[batch[i].Key];
                    StandNear(card.transform.position);
                    Check(localHand.TryPickup(card), "take in final batch");
                    if (i % 8 == 7 || i + 1 == toPlace) yield return EmptyHand();
                }
            }
            yield return VerifyDenseDisplays(10257, plan, "almost");
            if (peer == 1)
            {
                Check(net.UseCheckpoint(ResultPath("../almost.json"), false), "write near-complete disk save");
                WriteMarker("saved-to-disk");
            }
            while (!Exists("saved-to-disk")) yield return null;
        }
        else
        {
            yield return VerifyDenseDisplays(10257, plan, "reopened");
            var remaining = plan.Where(p => !layout.Slots[p.Value].Occupant).OrderBy(p => p.Key).ToArray();
            for (int i = 0; i < remaining.Length; i++)
            {
                yield return PlaceAsGuest(i + 2, remaining[i].Key, remaining[i].Value, "last-" + i);
                yield return WaitForPeers("last-seen-" + i);
            }
            yield return VerifyDenseDisplays(10260, plan, "ending");
            var panel = FindAnyObjectByType<GameCompleteView>().transform.Find("Panel");
            while (!panel.gameObject.activeInHierarchy) yield return null;
            var hud = FindAnyObjectByType<InGameHudView>().transform.Find("Panel_TopLeft");
            Check(hud.Find("CardsValue").GetComponent<TMP_Text>().text == "10260 / 10260" && hud.Find("ShelvesValue").GetComponent<TMP_Text>().text == "186 / 186", "visible final counters");
            SaveBackgroundFrame(ResultPath("ending-" + peer + ".png"));
            yield return WaitForPeers("all-saw-ending");
        }
    }
}
#endif
