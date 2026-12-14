#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public partial class CoopShopQaPlayer
{
    readonly List<ulong> fullRoster = new List<ulong> { 1, 2, 3, 4 };
    int snapshotSkips, dogSamples;

    sealed class FullTestRoom : ICoopRooms
    {
        public bool IsHost { get; }
        public FullTestRoom(bool host) { IsHost = host; }
        public bool Online => true;
        public bool Busy => false;
        public bool InRoom => true;
        public bool NeedsPassword => false;
        public bool IsPrivate => true;
        public bool IsLocked => false;
        public string StatusKey => null;
        public IReadOnlyList<string> Members => Array.Empty<string>();
        public IReadOnlyList<CoopRoomInfo> PublicRooms => Array.Empty<CoopRoomInfo>();
        public void Leave() => CoopSession.SetRooms(null);
        public void Search() {} public void Join(ulong id) {} public void Invite() {}
        public void Host(bool hidden, string password, CoopShopStart shop) {} public void StartShop() {}
        public void SubmitPassword(string password) {}
    }

    IEnumerator EnterFullShop()
    {
        CoopSession.SetRooms(new FullTestRoom(peer == 1));
        CoopSession.BeginShop(freshHost: peer == 1 && (mode == "full-shop" || mode == "upper-shop"));
        while (!GameScenes.IsActiveGameScene() || GameSceneLoader.IsLoading || !CardInstancedRenderManager.IsGameplayReady)
            yield return null;
        Check(SceneManager.sceneCount == 1 && SceneManager.GetActiveScene().name == GameScenes.CoopShop,
            "host and guests use the standalone co-op shop, including on reconnect");
        if (WelcomePopupView.IsWaitingForStart) Invoke(FindAnyObjectByType<WelcomePopupView>(), "OnStartClicked");
        GamePause.SetPaused(false);
        localHand = PlayerCardHand.Instance;
        foreach (ulong id in peers)
        {
            bodies[id] = id == (ulong)peer ? localHand.transform : new GameObject("QA peer " + id).transform;
            if ((mode != "upper-shop" && !mode.StartsWith("busy-") && mode != "throw-shop") || id == (ulong)peer) continue;
            var view = bodies[id].gameObject.AddComponent<CoopAvatarView>();
            view.Configure(CoopAppearance.SavedAppearance((int)id - 1));
            view.SetPlayerName("Guest " + id, CoopPlayerColors.For(id, peers), id);
        }
        if (mode == "upper-shop") BuildUpperFixtures();
        var syncTime = Stopwatch.StartNew();
        net = new CoopShopCards((ulong)peer, 1, fullRoster, Send, id => bodies[id], trySendCatchup: TrySendShopReplay);
        if (mode == "upper-shop")
        {
            Check(net.BotLayout.PackId(pack, out source), "upper floor pack identity");
            productIds = net.BotLayout.Products(source);
        }
        while (!net.SkillsReady) yield return null;
        Record("shop synchronization ms=" + syncTime.ElapsedMilliseconds);
    }

    IEnumerator RejoinAfterLeavingCardsOnStairs()
    {
        BeginPhase("guest carrying four cards disconnects on the middle stair", 150);
        var stateField = typeof(CoopShopCards).GetField("states", PrivateInstance);
        var states = (Dictionary<Guid, CoopCardMessage>)stateField.GetValue(net);
        var cards = states.Values.Where(s => s.Action == CoopCardAction.Held && s.Actor == 3)
            .Select(s => s.Card).OrderBy(id => id).ToArray();
        Check(cards.Length == 4, "four remaining Japanese pack cards before disconnect");
        var stair = new Vector3(-5.72f, 7f, 4.50f);
        if (peer == 3) StandNear(stair + Vector3.forward);
        else bodies[3].SetPositionAndRotation(stair + Vector3.up * .05f, Quaternion.identity);
        net.Tick();
        yield return WaitForPeers("carrier-on-stair");
        if (peer == 3)
        {
            net.Dispose();
            net = null;
            GameScenes.ReturnToMenu();
            while (!CoopSession.CanEnter) yield return null;
            WriteMarker("carrier-away");
        }
        if (peer == 1)
        {
            while (!Exists("carrier-away")) yield return null;
            bodies[3] = null;
            fullRoster.Remove(3);
            while (!cards.All(id => states[id].Action == CoopCardAction.Ground)) yield return null;
            foreach (var id in cards)
            {
                var p = states[id].Position;
                Check(Mathf.Abs(p.x - stair.x) < .4f && Mathf.Abs(p.z - stair.z) < 1.2f &&
                    p.y > ShopDecks[1] + 1f && p.y < ShopDecks[2] - .5f, "released card stayed on the middle stairs");
            }
            var recovered = net.BotLayout.Cards[cards[0]];
            StandNear(recovered.transform.position);
            Check(localHand.TryPickup(recovered), "host picked up a released card while guest was offline");
            while (states[cards[0]].Action != CoopCardAction.Held) yield return null;
            bodies[3] = new GameObject("Returning QA peer 3").transform;
            fullRoster.Add(3);
            WriteMarker("carrier-may-rejoin");
        }
        if (peer == 3)
        {
            while (!Exists("carrier-may-rejoin")) yield return null;
            while (File.Exists(Wire(1, peer, received[1] + 1))) received[1]++;
            yield return EnterFullShop();
            states = (Dictionary<Guid, CoopCardMessage>)stateField.GetValue(net);
            Check(localHand.OccupiedHandSlots == 0, "returning guest did not retain duplicate cards");
        }
        while (!cards.All(id => states.TryGetValue(id, out var state) && (id == cards[0]
            ? state.Action == CoopCardAction.Held && state.Actor == 1 : state.Action == CoopCardAction.Ground))) yield return null;
        foreach (var id in cards)
            Check(net.BotLayout.Cards[id] && net.BotLayout.CardIds.Values.Count(other => other == id) == 1,
                "one registered physical card for " + id);
        yield return WaitForPeers("stair-cards-reconciled");
        Record("stair disconnect and rejoin: four distinct Japanese prints, three on the stairs and one picked up by the host during disconnect");
    }

    IEnumerator FullScene()
    {
        BeginPhase("four full shops from MenuScene", 300);
        yield return EnterFullShop();
        int packOpens = 0, shelfSounds = 0;
        void CountCue(string cue)
        {
            if (cue == GameSoundEffects.PackId.PackOpen) packOpens++;
            if (cue == GameSoundEffects.Id.CardShelfPlace) shelfSounds++;
        }
        GameSoundEffects.CueRequested += CountCue;
        yield return WaitForPeers("full-ready");
        if (peer == 4)
        {
            net.Dispose();
            net = null;
            GameScenes.ReturnToMenu();
            while (!CoopSession.CanEnter) yield return null;
            WriteMarker("guest-away");
        }
        while (!Exists("guest-away")) yield return null;
        if (peer == 3)
        {
            while (!Exists("carry-pack")) yield return null;
            Guid id = Guid.Parse(File.ReadAllText(ResultPath("carry-pack")));
            var jp = net.BotLayout.AvailablePack(id);
            StandNear(jp.transform.position);
            Check(localHand.TryPickupPack(jp), "guest picks up Japanese pack");
            while (!jp.IsHeld) yield return null;
            var upstairs = FindAnyObjectByType<ShopDogArea>().RoamingPoints.First(point => point.y > 12f);
            StandNear(upstairs);
            WriteMarker("carried-upstairs");
            while (!Exists("open-upstairs")) yield return null;
            StartMeasuringAction("guest opens Japanese pack");
            Check(localHand.TryOpenHeldPackFromInput(), "guest opens pack upstairs");
            while (!localHand.IsAwaitingRevealCollect) yield return null;
            FinishMeasuringAction();
            StartMeasuringAction("guest collects Japanese pack");
            localHand.RequestRevealCollect();
            while (localHand.IsOpeningPack) yield return null;
            FinishMeasuringAction();
            WriteMarker("opened-upstairs");
        }
        if (peer == 1)
        {
            fullRoster.Remove(4);
            yield return null;
            var layout = net.BotLayout;
            var cards = layout.Cards.OrderBy(p => p.Key).Where(p => !p.Value.HasActivePhysics && !p.Value.IsInHand &&
                !p.Value.GetComponentInParent<CardShelfSlot>() && !p.Value.GetComponentInParent<PsaCabinetSlot>()).ToArray();
            foreach (int type in new[] { 0, 1, 2 })
            {
                var item = cards.First(p => type == 0 ? !p.Value.UsesPsaSlab : p.Value.UsesPsaSlab && p.Value.IsJapanesePsa == (type == 2));
                var seat = layout.Slots.OrderBy(p => p.Key).First(p => p.Value.CanPlace(item.Value) && p.Value.CorrectFor(item.Value));
                bodies[2].position = item.Value.transform.position;
                Check(net.BotAction(2, CoopCardAction.Take, item.Key), "pickup type " + type);
                bodies[2].position = seat.Value.Position;
                Check(net.BotAction(2, CoopCardAction.Shelve, item.Key, seat.Key), "display type " + type);
            }
            var jp = FindObjectsByType<WorldBoosterPack>().Where(p => p.PackSet == PackCardSet.Japanese && layout.PackId(p, out _))
                .OrderByDescending(p => p.transform.position.y).First();
            Check(layout.PackId(jp, out var packId), "Japanese pack identity");
            bodies[3].position = jp.transform.position;
            WriteMarker("carry-pack", packId.ToString());
            while (!Exists("carried-upstairs")) yield return null;
            bodies[3].position = FindAnyObjectByType<ShopDogArea>().RoamingPoints.First(point => point.y > 12f);
            WriteMarker("open-upstairs");
            while (!Exists("opened-upstairs")) yield return null;
            Check(layout.Products(packId).All(id => layout.Cards.ContainsKey(id)), "five products collected upstairs");
            var key = FindObjectsByType<WorldMinorSkillKey>().First(k => k.SkillIndex == MinorSkillProgress.CapacityPlusTwo);
            var chest = FindObjectsByType<WorldMinorSkillChest>().First(k => k.SkillIndex == key.SkillIndex);
            var keyId = new Guid("a83f1365-2895-455c-af51-8c866ab75902");
            bodies[2].position = key.transform.position;
            Check(net.BotAction(2, CoopCardAction.TakeKey, keyId), "pickup real key");
            bodies[2].position = chest.transform.position;
            Check(net.BotAction(2, CoopCardAction.UseKey, keyId), "share capacity upgrade");

            // Repeatedly move one loose card. A returning player needs its final pose only.
            var loose = cards.Last(p => !p.Value.UsesPsaSlab && net.BotCanFetch(p.Key));
            for (int i = 0; i < 280; i++)
            {
                bodies[2].position = loose.Value.transform.position;
                Check(net.BotAction(2, CoopCardAction.Take, loose.Key) && net.BotAction(2, CoopCardAction.Return, loose.Key), "history cycle " + i);
                if (i % 14 == 13) yield return null;
            }
            var finalRevision = (uint)typeof(CoopShopCards).GetField("revision", PrivateInstance).GetValue(net);
            WriteMarker("full-revision", finalRevision.ToString());
            fullRoster.Add(4);
            WriteMarker("rejoin");
        }
        if (peer == 4)
        {
            while (!Exists("rejoin")) yield return null;
            while (File.Exists(Wire(1, peer, received[1] + 1))) received[1]++;
            var elapsed = Stopwatch.StartNew();
            yield return EnterFullShop();
            Record("full scene reload and catch-up ms=" + elapsed.ElapsedMilliseconds + " skip packets=" + snapshotSkips);
            Check(snapshotSkips > 0, "long session did not use a compact snapshot");
        }
        BeginPhase("verify shared capacity and placements");
        while (!Exists("rejoin") || CardDimensions.MaxHandSize != 12) yield return null;
        var states = (Dictionary<Guid, CoopCardMessage>)typeof(CoopShopCards).GetField("states", PrivateInstance).GetValue(net);
        uint targetRevision = uint.Parse(File.ReadAllText(ResultPath("full-revision")));
        while (states.Values.Count(s => s.Action == CoopCardAction.OnShelf) < 3 ||
            states.Values.Count(s => s.Action == CoopCardAction.Held && s.Actor == 3) != 5 ||
            !states.Values.Any(s => s.Revision >= targetRevision)) yield return null;
        Check(net.CorrectPlacements(2) == 3 && net.CorrectPlacements(3) == 0, "three correct placements and no credit for opening a pack, including after rejoin");
        BeginPhase("verify personal hand and shelf poses");
        var handCards = new List<WorldCard>();
        do { yield return null; handCards.Clear(); localHand.CopyHeldCards(handCards); } while (handCards.Count != (peer == 3 ? 5 : 0));
        Check(handCards.All(c => c.Definition.IsJapanese), "Japanese hand");
        foreach (var m in states.Values.Where(s => s.Action == CoopCardAction.OnShelf))
        {
            var c = net.BotLayout.Cards[m.Card];
            while (c.IsFlyingToShelf) yield return null;
            Check((net.BotLayout.Slots[m.Slot].Position - c.transform.position).sqrMagnitude < 1f, "replicated display pose");
        }
        BeginPhase("verify host dog and four shop digests");
        var area = FindAnyObjectByType<ShopDogArea>();
        while (!area.IsReady || (peer != 1 && dogSamples < 3)) yield return null;
        if (peer != 1)
            Check(!area.GetComponentInChildren<UnityEngine.AI.NavMeshAgent>(true), "guest dog must follow host");
        yield return WaitForPeers("full-positions");
        var progress = GameProgressCounter.Capture();
        string digest = string.Join("\n", states.Values.OrderBy(s => s.Card).Select(s =>
            s.Card + "/" + s.Slot + "/" + s.Revision + "/" + s.Actor + "/" + s.Action)) + "\n" +
            progress.cardsPlaced + "/" + progress.shelvesCompleted + "/" + progress.cabinetsCompleted + "/" + CardDimensions.MaxHandSize;
        WriteMarker("full-digest-" + peer, digest);
        yield return WaitForPeers("full-digests");
        Check(peers.All(id => File.ReadAllText(ResultPath("full-digest-" + id)) == digest), "full shop replica mismatch");
        BeginPhase("credit a revealed Japanese card to its owner on all four peers");
        var product = states.Values.Where(m => m.Action == CoopCardAction.Held && m.Actor == 3)
            .OrderBy(m => m.Card).Select(m => net.BotLayout.Cards[m.Card]).First();
        var destination = net.BotLayout.Slots.OrderBy(p => p.Key)
            .First(p => p.Value.CanPlace(product) && p.Value.CorrectFor(product));
        if (peer == 3) StandNear(destination.Value.Position);
        else bodies[3].position = destination.Value.Position;
        yield return WaitForPeers("at-product-display");
        if (peer == 3)
        {
            var slot = net.BotLayout.SlotIds.First(p => p.Value == destination.Key).Key;
            Check(net.RequestShelf(product, slot), "guest places revealed card");
        }
        while (net.CorrectPlacements(3) == 0) yield return null;
        Check(net.CorrectPlacements(2) == 3 && net.CorrectPlacements(3) == 1, "independent player totals");
        while (product.IsFlyingToShelf) yield return null;
        yield return WaitForPeers("ranked-pack-product");
        GameSoundEffects.CueRequested -= CountCue;
        Check(packOpens == (peer == 3 ? 1 : 0), "only the guest opening the Japanese pack hears it: " + packOpens);
        int expectedPlacements = peer == 2 ? 3 : peer == 3 ? 1 : 0;
        Check(shelfSounds == expectedPlacements, "only own shelf placements sound: " + shelfSounds);
        Record("pack open cues=" + packOpens + "; regular/PSA shelf cues=" + shelfSounds);
        Record("verified three displays, five Japanese products, returning player and individual standings 3/1/0/0");
        yield return RejoinAfterLeavingCardsOnStairs();
        if (peer == 1)
        {
            BeginPhase("host exit confirmation in the authored pause menu");
            string path = ResultPath("host-exit.json");
            Check(net.UseCheckpoint(path, false), "arm isolated host save");
            var pause = FindAnyObjectByType<InGamePauseView>(FindObjectsInactive.Include);
            pause.Show();
            Invoke(pause, "OnQuit");
            var dialog = pause.GetComponentsInChildren<LoadGameConfirmView>().Single(v => v.IsOpen);
            var caption = dialog.transform.Find("Band/Message").GetComponent<TMPro.TMP_Text>();
            Check(caption.text == Localization.Get("coop.close_shop"), "host warning caption");
            dialog.NoButton.onClick.Invoke();
            Check(!dialog.IsOpen && GameScenes.IsActiveGameScene(), "cancel keeps shop open");
            Invoke(pause, "OnQuit");
            dialog.YesButton.onClick.Invoke();
            while (!CoopSession.CanEnter) yield return null;
            net.Dispose();
            net = null;
            var saved = File.ReadAllText(path);
            Check(states.Values.Where(m => m.Action == CoopCardAction.Held || m.Action == CoopCardAction.OnShelf)
                .All(m => saved.Contains(m.Card.ToString("N"))), "leaving preserved the last complete checkpoint");
            Record("cancel kept shop running; confirm saved room and returned host to MenuScene");
        }
        net?.Dispose();
        net = null;
    }
}
#endif
