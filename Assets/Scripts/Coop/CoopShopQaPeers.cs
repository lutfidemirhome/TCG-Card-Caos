#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public partial class CoopShopQaPlayer
{
    readonly ulong[] peers =
    {
        1,
        2,
        3,
        4
    };
    readonly int[] sent = new int[5], received = new int[5];
    readonly Transform[] bodies = new Transform[5];
    readonly WorldCard[] finals = new WorldCard[2];
    readonly CardShelfSlot[] targets = new CardShelfSlot[2];
    CoopShopCards net;
    PlayerCardHand localHand;
    WorldCard spare, slab;
    PsaCabinetSlot cabinet;
    WorldBoosterPack pack;
    Guid[] productIds;
    string[] originalPrints;
    Guid source;
    int discarded, duplicated, reversed;
    CoopCardMessage? delayed;
    float nextPoll;
    bool faults, repaired;
    static readonly int MessageSize = Marshal.SizeOf<CoopCardMessage>();
    bool Exists(string name) => File.Exists(ResultPath(name));
    string Wire(int from, int to, int n) => ResultPath("wire-" + from + "-" + to + "-" + n);
    void Send(ulong recipient, CoopCardMessage message)
    {
        if (streamTransport) { WriteShopPacket((int)recipient, message); return; }
        if (mode.StartsWith("recover"))
            return;
        if (faults && peer == 4 && !repaired)
        {
            discarded++;
            return;
        }

        int to = (int)recipient;
        var bytes = new byte[MessageSize];
        var h = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            Marshal.StructureToPtr(message, h.AddrOfPinnedObject(), false);
        }
        finally
        {
            h.Free();
        }

        string dest = Wire(peer, to, ++sent[to]);
        File.WriteAllBytes(dest + ".writing", bytes);
        File.Move(dest + ".writing", dest);
    }

    void Update()
    {
        if (net == null || !GameScenes.IsActiveGameScene() || mode.StartsWith("recover") || firstError != null || Time.realtimeSinceStartup < nextPoll)
            return;
        nextPoll = Time.realtimeSinceStartup + .025f;
        try
        {
            net.Tick();
            if (streamTransport) { ReadShopPackets(); return; }
            foreach (ulong from in peers)
            {
                if ((int)from == peer)
                    continue;
                for (int i = 0; i < 64; i++)
                {
                    string path = Wire((int)from, peer, received[from] + 1);
                    if (!File.Exists(path))
                        break;
                    byte[] bytes;
                    try { bytes = File.ReadAllBytes(path); }
                    catch (IOException e) when ((e.HResult & 0xffff) == 32 || (e.HResult & 0xffff) == 33)
                    { break; } // Retry the same sequence after Windows releases the packet.
                    Check(bytes.Length == MessageSize, "truncated QA packet " + path);
                    received[from]++;
                    var h = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                    CoopCardMessage m;
                    try
                    {
                        m = Marshal.PtrToStructure<CoopCardMessage>(h.AddrOfPinnedObject());
                    }
                    finally
                    {
                        h.Free();
                    }

                    if (peer == 4 && faults && !repaired)
                    {
                        discarded++;
                        continue;
                    }

                    if (peer == 4 && repaired && reversed == 0 && (m.Action == CoopCardAction.Held || m.Action == CoopCardAction.OnShelf))
                    {
                        if (!delayed.HasValue)
                        {
                            delayed = m;
                            continue;
                        }

                        if (delayed.Value.Revision != m.Revision)
                        {
                            net.Receive(from, m);
                            net.Receive(from, delayed.Value);
                            net.Receive(from, delayed.Value);
                            reversed++;
                            duplicated++;
                            delayed = null;
                            continue;
                        }
                    }

                    if (m.Action == CoopCardAction.SnapshotSkip) snapshotSkips++;
                    if (m.Action == CoopCardAction.DogPose) dogSamples++;
                    net.Receive(from, m);
                }
            }
        }
        catch (Exception e)
        {
            firstError = e.ToString();
        }
    }

    IEnumerator WaitForPeers(string name)
    {
        WriteMarker(name + "-" + peer);
        while (!peers.All(n => Exists(name + "-" + n)))
            yield return null;
    }

    IEnumerator RunPeerScenario()
    {
        BeginPhase("configure local peers");
        var menu = SceneManager.GetActiveScene();
        var shop = SceneManager.CreateScene(GameScenes.CoopShop);
        SceneManager.SetActiveScene(shop);
        yield return SceneManager.UnloadSceneAsync(menu);
        typeof(CoopSession).GetProperty("InShop").SetValue(null, true);
        typeof(CardInstancedRenderManager).GetProperty("IsGameplayReady").SetValue(null, true);
        GamePause.SetPaused(false);
        var body = new GameObject("Test local body");
        localHand = body.AddComponent<PlayerCardHand>();
        var camera = new GameObject("Local camera", typeof(Camera), typeof(AudioListener));
        camera.tag = "MainCamera";
        camera.transform.SetParent(body.transform, false);
        camera.transform.localPosition = Vector3.up * 1.55f;
        foreach (ulong id in peers)
            bodies[id] = (int)id == peer ? body.transform : new GameObject("Peer " + id).transform;
        for (int i = 0; i < 2; i++)
        {
            var s = new GameObject("Display " + i).AddComponent<CardShelf>();
            s.transform.position = new Vector3(i, 1, 1);
            var seat = new GameObject("Seat");
            seat.transform.SetParent(s.transform, false);
            targets[i] = seat.AddComponent<CardShelfSlot>();
            s.RefreshSlotCache();
            var art = CardCatalog.All.First(c => c.ShelfCategoryId == s.CategoryId && c.ShelfSlotNumber == targets[i].SlotNumber);
            finals[i] = CardFactory.CreateWorldCard(new Vector3(i, 1, 0), Quaternion.identity, art, 0);
            StableId(finals[i], i + 1);
        }

        spare = CardFactory.CreateWorldCard(Vector3.up * .6f, Quaternion.identity, finals[0].Definition, 0);
        StableId(spare, 3);
        if (mode.EndsWith("psa"))
        {
            slab = CardFactory.CreateWorldPsaCard(Vector3.up, Quaternion.identity, 7, 1, cardSet: PsaCardSet.English);
            StableId(slab, 4);
            cabinet = new GameObject("Graded slot").AddComponent<PsaCabinetSlot>();
            cabinet.transform.position = new Vector3(0, 1, .5f);
        }

        pack = new GameObject("Five fixed cards").AddComponent<WorldBoosterPack>();
        pack.transform.position = Vector3.forward * .6f;
        pack.Initialize(null, preRolledContents: CardCatalog.All.Where(c => c.IsJapanese).Take(5).ToArray(), packSet: PackCardSet.Japanese);
        originalPrints = pack.PeekPreRolledContents().Select(c => c.DefinitionId).ToArray();
        GameProgressCounter.InvalidateCache();
        typeof(GameProgressCounter).GetField("_lockedTotalCards", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, 2);
        var canvas = new GameObject("Ending HUD", typeof(RectTransform), typeof(Canvas));
        GameCompleteView.Ensure(canvas.transform);
        net = new CoopShopCards((ulong)peer, 1, peers, Send, id => bodies[id]);
        Check(net.BotLayout.PackId(pack, out source), "deterministic pack");
        productIds = net.BotLayout.Products(source);
        if (mode.StartsWith("recover"))
        {
            yield return Recover();
            yield break;
        }

        while (!net.ReadyForInteraction)
            yield return null;
        yield return WaitForPeers("connected");
        if (mode == "pressure")
            yield return Pressure();
        else
            yield return Crash();
        net?.Dispose();
        net = null;
    }

    static void StableId(WorldCard c, int i) => PersistentId.GetOrCreate(c.gameObject).AssignExisting(i.ToString("x32"));
    IEnumerator Pressure()
    {
        BeginPhase("four simultaneous actions across a two-second outage");
        GameCompleteView.Observe(GameProgressCounter.Capture());
        yield return WaitForPeers("input");
        if (peer == 4)
            faults = true;
        bool requested = peer == 4 ? localHand.TryPickupPack(pack) : localHand.TryPickup(peer == 1 ? spare : finals[peer - 2]);
        Check(requested, "local pick " + peer);
        if (peer == 4)
        {
            yield return new WaitForSecondsRealtime(2.2f);
            repaired = true;
        }

        while (!spare.IsHeld || !finals.All(c => c.IsHeld) || !pack.IsHeld)
            yield return null;
        yield return WaitForPeers("hands");
        if (peer == 4)
        {
            Check(discarded > 0 && reversed > 0 && duplicated > 0, "fault injection counts");
            Record("dropped=" + discarded + " duplicate=" + duplicated + " reordered=" + reversed);
            Check(localHand.TryOpenHeldPackFromInput(), "guest opens pack");
            while (!localHand.IsAwaitingRevealCollect)
                yield return null;
            localHand.RequestRevealCollect();
            localHand.RequestRevealCollect();
            while (localHand.IsOpeningPack)
                yield return null;
        }

        while (pack || productIds.Any(id => !net.BotLayout.Cards.TryGetValue(id, out var c) || !c.IsHeld))
            yield return null;
        BeginPhase("two final placements");
        yield return WaitForPeers("final-input");
        if (peer == 2 || peer == 3)
            Check(net.RequestShelf(finals[peer - 2], targets[peer - 2]), "final shelf");
        while (!Enumerable.Range(0, 2).All(i => targets[i].OccupiedCard == finals[i] && !finals[i].IsFlyingToShelf))
            yield return null;
        var popup = FindAnyObjectByType<GameCompleteView>();
        while (!GameCompleteView.ConsumesInput)
        {
            GameCompleteView.Observe(GameProgressCounter.Capture());
            yield return null;
        }

        var stats = GameProgressCounter.Capture();
        Check(stats.cardsPlaced == 2 && stats.cabinetsCompleted == 2 && stats.totalCards == 2 && stats.totalCabinets == 2, "shared counters " + stats.cardsPlaced + "/" + stats.totalCards + " " + stats.cabinetsCompleted + "/" + stats.totalCabinets);
        var expected = new HashSet<Guid>(peer == 4 ? productIds : peer == 1 ? new[] { net.BotLayout.CardIds[spare] } : Array.Empty<Guid>());
        var held = new List<WorldCard>();
        localHand.CopyHeldCards(held);
        Check(expected.SetEquals(held.Select(c => net.BotLayout.CardIds[c])) && held.Count == expected.Count, "local hand identities");
        var states = (Dictionary<Guid, CoopCardMessage>)typeof(CoopShopCards).GetField("states", PrivateInstance).GetValue(net);
        string digest = string.Join("\n", states.OrderBy(k => k.Key).Select(k => k.Key + "/" + k.Value.Action + "/" + k.Value.Actor + "/" + k.Value.Slot + "/" + k.Value.Revision));
        WriteMarker("digest-" + peer, digest);
        yield return WaitForPeers("digests");
        Check(peers.All(id => File.ReadAllText(ResultPath("digest-" + id)) == digest), "identical authority replicas");
        var panel = popup.transform.Find("Panel");
        Check(panel.gameObject.activeSelf, "end visible");
        panel.Find("Body/Continue").GetComponent<Button>().onClick.Invoke();
        float until = Time.realtimeSinceStartup + 2f;
        while (Time.realtimeSinceStartup < until)
        {
            GameCompleteView.Observe(GameProgressCounter.Capture());
            Check(!panel.gameObject.activeSelf, "repeated ending");
            yield return null;
        }

        Record("one ending, two shelves, five exact product IDs and inventories matched");
        yield return WaitForPeers("finished");
    }

    IEnumerator Crash()
    {
        BeginPhase("host loss " + mode);
        if (peer != 1)
        {
            while (!Exists("host-pid"))
                yield return null;
            using (var process = System.Diagnostics.Process.GetProcessById(int.Parse(File.ReadAllText(ResultPath("host-pid")))))
            {
                while (!process.HasExited)
                    yield return null;
            }

            net.Dispose();
            net = null;
            while (!CoopSession.TryReturnAfterRoomClosed())
                yield return null;
            while (!CoopSession.CanEnter)
                yield return null;
            Check(!CoopSession.InShop && CoopShopCards.Active == null, "guest left failed host");
            Record("returned to MenuScene");
            yield break;
        }

        Check(net.UseCheckpoint(ResultPath("room.json"), false), "fresh checkpoint");
        WriteMarker("host-pid", System.Diagnostics.Process.GetCurrentProcess().Id.ToString());
        if (mode == "crash-psa")
        {
            Check(net.BotAction(2, CoopCardAction.Take, net.BotLayout.CardIds[slab]), "grab graded card");
            while (!slab.IsHeld)
                yield return null;
            Check(net.FlushCheckpoint(), "persist previous safe state");
            Check(net.BotAction(2, CoopCardAction.Shelve, net.BotLayout.CardIds[slab], net.BotLayout.SlotIds[cabinet]), "start PSA flight");
            Check(slab.IsFlyingToShelf, "in flight when host killed");
        }
        else
        {
            Check(net.BotAction(2, CoopCardAction.Take, source), "take");
            Check(net.BotAction(2, CoopCardAction.OpenPack, source), "claim");
            Check(net.FlushCheckpoint(), "persist uncollected pack");
            if (mode == "crash-after" || mode == "crash-ack")
            {
                Check(net.BotAction(2, CoopCardAction.Collect, productIds[0]), "confirm collection");
                Check(productIds.All(id => net.BotLayout.Cards.ContainsKey(id)), "five confirmed by authority");
                if (mode == "crash-after")
                {
                    while (!SnapshotContainsProducts())
                        yield return new WaitForSecondsRealtime(.1f);
                }
            }
        }

        WriteMarker("kill-ready", mode);
        // Freeze the tested frame until the external Windows controller terminates this host.
        var controllerDeadline = System.Diagnostics.Stopwatch.StartNew();
        while (controllerDeadline.Elapsed.TotalSeconds < 20)
            System.Threading.Thread.Sleep(20);
        throw new TimeoutException("Windows controller did not terminate the test host");
    }

    bool SnapshotContainsProducts()
    {
        try
        {
            using var file = new FileStream(ResultPath("room.json"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(file);
            string json = reader.ReadToEnd();
            return productIds.All(id => json.Contains(id.ToString("N")));
        }
        catch (IOException)
        {
            return false;
        }
    }

    IEnumerator Recover()
    {
        BeginPhase("reload last durable shop " + mode);
        Check(net.UseCheckpoint(ResultPath("room.json"), true), "load last checkpoint");
        yield return null;
        bool opened = mode == "recover-after" || (mode == "recover-ack" && SnapshotContainsProducts());
        Check((bool)pack != opened, "original pack visibility");
        var products = FindObjectsByType<WorldCard>().Where(c => productIds.Contains(net.BotLayout.CardIds[c])).ToArray();
        Check(products.Length == (opened ? 5 : 0) && products.Select(c => net.BotLayout.CardIds[c]).Distinct().Count() == products.Length, "atomic recovery");
        if (opened)
            Check(products.All(c => c.Definition.DefinitionId == originalPrints[Array.IndexOf(productIds, net.BotLayout.CardIds[c])] && !c.IsInHand), "restored print and released owners");
        else
            Check(pack.PeekPreRolledContents().Select(c => c.DefinitionId).SequenceEqual(originalPrints), "sealed pack contents changed");
        if (slab)
            Check(FindObjectsByType<WorldCard>().Count(c => c.UsesPsaSlab) == 1 && !slab.IsInHand && !slab.IsFlyingToShelf && !cabinet.OccupiedCard, "restore the graded card to its last saved floor position");
        Record("recovered pack=" + ((bool)pack) + " products=" + products.Length + " PSA=" + (slab ? (cabinet.OccupiedCard ? "seated" : "floor") : "0"));
        net.Dispose();
        net = null;
    }
}
#endif
