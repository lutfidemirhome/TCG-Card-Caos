using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

public enum CoopCardAction : byte { Sync, Take, Collect, Throw, Shelve, OpenPack, CancelPack, Return, Denied, PackClaimed, PackReleased, Held, OnShelf, Flight, Ground, Motion, Progress, TakeKey, DropKey, UseKey, KeyHeld, KeyGround, KeyUsed, AssemblePickup, SkillUpgrade, SkillUse, SkillGrant, SkillResult, SkillReply, SkillSnapshot, SkillHandGrant, SkillHandResult, SnapshotSkip, DogPose, SkillUpgradeNotice }

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct CoopCardMessage
{
    public CoopCardAction Action;
    public byte PhysicalPose, Snapshot, PlacementCredit;
    public Guid Card, Slot;
    public ulong Actor;
    public uint Revision, Request, SkillRun;
    public Vector3 Position, Velocity;
    public Quaternion Rotation;
}

public sealed partial class CoopShopCards : IDisposable
{
    static readonly Guid EntranceCard = new Guid("fdc2d8ec316e4d94bbe9b1456e942322");
    readonly ulong local, host;
    readonly UnityEngine.SceneManagement.Scene shopScene;
    bool closed;
    readonly IReadOnlyList<ulong> members;
    readonly Action<ulong, CoopCardMessage> send;
    readonly Func<ulong, CoopCardMessage, bool> trySendCatchup;
    readonly Func<ulong, Transform> playerBody;
    readonly Dictionary<Guid, CoopCardMessage> states = new Dictionary<Guid, CoopCardMessage>();
    readonly Dictionary<Guid, uint> throwStartRevision = new Dictionary<Guid, uint>();
    readonly Dictionary<Guid, CoopCardMessage> pending = new Dictionary<Guid, CoopCardMessage>();
    readonly Dictionary<Guid, ulong> packOwners = new Dictionary<Guid, ulong>();
    readonly Dictionary<Guid, CoopHeldAnchor> remoteHands = new Dictionary<Guid, CoopHeldAnchor>();
    readonly HashSet<Guid> held = new HashSet<Guid>();
    readonly List<Guid> changed = new List<Guid>();
    readonly List<CoopCardMessage> retry = new List<CoopCardMessage>();
    // Reliable changes are replayable in commit order. An untouched authored card needs no packet.
    readonly List<CoopCardMessage> history = new List<CoopCardMessage>();
    uint historyBase;
    const int CompactAfter = 256;
    readonly Dictionary<Guid, CoopCardMessage> heldBeforeClaim = new Dictionary<Guid, CoopCardMessage>();
    sealed class ReplayCursor
    {
        public Guid Stream;
        public uint Sent, Acknowledged;
        public float LastAdvance, RetryAfter;
        public bool HandsReady;
        public readonly Queue<CoopCardMessage> SkillUpgradeNotices = new Queue<CoopCardMessage>();
        public List<CoopCardMessage> Snapshot;
        public uint SnapshotEnd;
        public int SnapshotIndex;
        public int JoinRows = -1;
        public bool JoinedComplete;
    }
    readonly List<Guid> fanOrder = new List<Guid>(16);
    const uint ReplayWindow = 128;
    readonly Guid stream = Guid.NewGuid();
    readonly Dictionary<ulong, ReplayCursor> cursors = new Dictionary<ulong, ReplayCursor>();
    readonly Dictionary<ulong, (Vector3 position, Vector3 forward)> lastBodyPoses = new Dictionary<ulong, (Vector3, Vector3)>(CoopSession.Capacity);
    readonly List<ulong> departedPeers = new List<ulong>();
    readonly CoopCardFlights flights;
    readonly CoopShopLayout layout;
    uint revision, nextRequest, lastAcknowledged;
    bool missingChange;
    float nextRepair;
    int reservations;
    float nextSync, nextRetry, nextDogPose;
    uint dogSequence;
    readonly Dictionary<ulong, int> placedByPlayer = new Dictionary<ulong, int>();
    public int CorrectPlacements(ulong actor) => placedByPlayer.TryGetValue(actor, out int count) ? count : 0;

    void CountPlacement(CoopCardMessage state, int delta)
    {
        if (state.Actor != 0 && state.Action == CoopCardAction.OnShelf && state.PlacementCredit == 1)
            placedByPlayer[state.Actor] = CorrectPlacements(state.Actor) + delta;
    }

    public static CoopShopCards Active { get; private set; }
#if TCG_SILENT_QA && TCG_COOP_SIMULATION
    internal CoopShopLayout BotLayout => layout;
    internal bool BotCanFetch(Guid id) => !states.TryGetValue(id, out var state) || state.Action == CoopCardAction.Ground;

    internal bool BotAction(ulong actor, CoopCardAction action, Guid card, Guid slot = default)
    {
        if (local != host || actor == local || !IsMember(actor)) return false;
        // The host or another player may have shelved the item while the bot was walking to it.
        if (action == CoopCardAction.Take && !BotCanFetch(card)) return false;
        states.TryGetValue(card, out var old);
        return HandleRequest(actor, new CoopCardMessage { Action = action, Card = card, Slot = slot, Revision = old.Revision, Request = ++nextRequest });
    }

    internal bool BotThrow(ulong actor, Guid id, Vector3 velocity)
    {
        if (local != host || actor == local || !IsMember(actor) || !states.TryGetValue(id, out var heldCard)) return false;
        var pose = layout.Cards.TryGetValue(id, out var card) && card ? card.transform : layout.AvailablePack(id)?.transform;
        if (!pose) return false;
        return HandleRequest(actor, new CoopCardMessage { Action = CoopCardAction.Throw, Card = id,
            Revision = heldCard.Revision, Request = ++nextRequest, Position = pose.position,
            Rotation = card ? card.ThrowRotation : pose.rotation, Velocity = velocity });
    }
#endif
    internal bool IsGuest => local != host;
    public bool ReadyForInteraction => local == host || sharedProgress.HasValue;
    public static bool WaitingForShop => CoopSession.InShop && (Active != null
        ? !Active.ReadyForInteraction : CoopSession.Rooms?.InRoom == true);
    public static int ReservedSlots => Active?.reservations ?? 0;
    public static bool Controls(WorldCard card) => card && Active != null && Active.layout.CardIds.ContainsKey(card);
    public static bool SlotPending(Component slot) => Active != null && Active.IsSlotPending(slot);

    public CoopShopCards(ulong local, ulong host, IReadOnlyList<ulong> members,
        Action<ulong, CoopCardMessage> send, Func<ulong, Transform> playerBody,
        Func<ulong, CoopCardMessage, bool> trySendCatchup = null)
    {
        shopScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        this.local = local;
        this.host = host;
        this.members = members;
        this.send = send;
        this.trySendCatchup = trySendCatchup ?? ((peer, message) => { send(peer, message); return true; });
        this.playerBody = playerBody;
        layout = new CoopShopLayout();
        FindRoomKeys();
        flights = new CoopCardFlights(local == host, BroadcastMotion, Commit);
        SetUpEntranceCard();
        Active = this;
    }

#if UNITY_EDITOR
    public static Guid LegacyObjectId(System.Security.Cryptography.HashAlgorithm hash, Transform target) =>
        CoopShopLayout.LegacySceneKey(hash, target);
#endif

    void SetUpEntranceCard()
    {
        if (!layout.Cards.TryGetValue(EntranceCard, out var card)) return;
        var counter = GameObject.Find("KartTutucu9 (2)/Counter_attlsv");
        if (!counter || !counter.TryGetComponent(out Collider top)) return;
        var b = top.bounds;
        var above = b.center + new Vector3(b.extents.x * .52f, b.extents.y + .35f, -b.extents.z * .66f);
        if (top.Raycast(new Ray(above, Vector3.down), out var hit, b.size.y + .7f))
            CoopCardFlights.ShowGround(card, hit.point + Vector3.up * (.002f + CardDimensions.Thickness * CardDimensions.GroundCardScale * .5f), Quaternion.identity);
    }

    public void Tick()
    {
        if (closed || !shopScene.isLoaded) return;
        if (local == host)
        {
            for (int i = 0; i < members.Count; i++)
            {
                ulong actor = members[i];
                Transform body = playerBody(actor);
                if (body) lastBodyPoses[actor] = (body.position, body.forward);
            }
            ReleaseDepartedKeys();
            changed.Clear();
            foreach (var id in held) if (!IsMember(states[id].Actor)) changed.Add(id);
            foreach (var id in changed) Release(id);
            changed.Clear();
            foreach (var pair in packOwners) if (!IsMember(pair.Value)) changed.Add(pair.Key);
            foreach (var id in changed) Commit(new CoopCardMessage { Card = id, Action = CoopCardAction.PackReleased });
            departedPeers.Clear();
            foreach (var peer in cursors.Keys) if (!IsMember(peer)) departedPeers.Add(peer);
            foreach (var peer in departedPeers)
            {
                cursors.Remove(peer);
                ForgetSkillPeer(peer);
            }
            for (int i = 0; i < members.Count; i++)
            {
                ulong peer = members[i];
                if (peer == local || !cursors.TryGetValue(peer, out var cursor)) continue;
                SendCatchup(peer, cursor);
            }
            TrimAcknowledgedHistory();
            if (cursors.Count != 0 && Time.unscaledTime >= nextDogPose)
            {
                nextDogPose = Time.unscaledTime + .1f;
                if (ShopDogArea.CaptureRoomDog(out var dog))
                {
                    dog.Request = ++dogSequence;
                    foreach (var peer in cursors.Keys) send(peer, dog);
                }
            }
        }
        else
        {
            float now = Time.unscaledTime;
            bool repair = missingChange && now >= nextRepair;
            if (now >= nextSync || revision - lastAcknowledged >= ReplayWindow / 4 || repair)
            {
                nextSync = now + 2f;
                if (repair) { missingChange = false; nextRepair = now + .5f; }
                lastAcknowledged = revision;
                send(host, new CoopCardMessage { Action = CoopCardAction.Sync, Card = stream, Revision = revision,
                    Request = (SkillsReady ? 4u : 1u) | (repair ? 2u : 0u) });
            }
            if (pending.Count != 0 && now >= nextRetry)
            {
                nextRetry = now + 1f;
                retry.Clear();
                retry.AddRange(pending.Values);
                foreach (var request in retry) send(host, request);
            }
        }
        if (ReadyForInteraction && restoredShelves.Count > 0) RefreshRestoredSigns();
        TickPacks();
        if (local == host && lastBodyPoses.Count != 0)
        {
            departedPeers.Clear();
            foreach (ulong actor in lastBodyPoses.Keys) if (!IsMember(actor)) departedPeers.Add(actor);
            foreach (ulong actor in departedPeers) lastBodyPoses.Remove(actor);
        }
        flights.Tick();
        TickRoomSkills();
        TickCheckpoint();
        TickProgress();
        foreach (var pair in remoteHands)
        {
            Transform body = playerBody(states[pair.Key].Actor);
            var anchor = pair.Value;
            anchor.Follow(body);
        }
    }

    public bool RequestPickup(WorldCard card) =>
        Request(new CoopCardMessage { Action = CoopCardAction.Take, Card = layout.CardIds[card] });

    public bool RequestShelf(WorldCard card, Component slot, bool autoshelving = false)
    {
        if (!slot || !layout.SlotIds.TryGetValue(slot, out var key) || !layout.Slots[key].CanPlace(card) || IsSlotPending(slot)) return false;
        if (local != host && !InReach(local, layout.Slots[key].Position, checkFloor: true)) return false;
        // Shelve requests carry no physics pose. This flag asks the host to recheck the automatic placement rules.
        return Request(new CoopCardMessage { Action = CoopCardAction.Shelve, Card = layout.CardIds[card], Slot = key,
            PhysicalPose = (byte)(autoshelving ? 1 : 0) });
    }

    bool IsSlotPending(Component slot)
    {
        if (pending.Count == 0 || !slot || !layout.SlotIds.TryGetValue(slot, out var key)) return false;
        foreach (var request in pending.Values) if (request.Action == CoopCardAction.Shelve && request.Slot == key) return true;
        return false;
    }

    public bool RequestThrow(WorldCard card, Vector3 velocity) => Request(new CoopCardMessage
    {
        Action = CoopCardAction.Throw, Card = layout.CardIds[card], Position = card.transform.position,
        Rotation = card.ThrowRotation, Velocity = velocity
    });

    public static void BindReveal(WorldBoosterPack pack, int index, WorldCard card) => Active?.layout.BindReveal(pack, index, card);

    internal Guid[] RevealProducts(WorldBoosterPack pack) => layout.PackId(pack, out var id) ? layout.Products(id) : null;

    public static bool CollectReveal(WorldCard preview)
    {
        if (Active == null || !Active.layout.TryGetPreviewId(preview, out var id) || !Active.layout.SourcePack(id, out var source)) return false;
        return Active.RequestRevealBatch(Active.layout.Products(source));
    }

    internal bool RequestRevealBatch(Guid[] products) => states.ContainsKey(products[0]) || pending.ContainsKey(products[0]) ||
        Request(new CoopCardMessage { Action = CoopCardAction.Collect, Card = products[0] });

    internal bool RevealBatchPending(Guid[] products) => !RevealBatchConfirmed(products) &&
        (pending.ContainsKey(products[0]) || states.ContainsKey(products[0]));

    // Host journal entries for all products are consecutive and replayed in order.
    internal bool RevealBatchConfirmed(Guid[] products) => states.ContainsKey(products[products.Length - 1]);

    internal bool OwnsOpening(Guid first) => layout.SourcePack(first, out var pack) &&
        packOwners.TryGetValue(pack, out var owner) && owner == local;

    internal void FinishRevealCard(Guid id, PlayerCardHand hand, float duration, bool restore)
    {
        if (!layout.TakePreview(id, out var card) || !card || !states.TryGetValue(id, out var state)
            || state.Action != CoopCardAction.Held || state.Actor != local) return;
        card.transform.SetParent(null, true);
        if (hand && (restore ? hand.RestoreHeldCard(card) : hand.AddRevealedCard(card, duration, hand.PickupFlightArcHeight))) return;
        Request(new CoopCardMessage { Card = id, Action = CoopCardAction.Return });
    }

    internal void ForgetPreview(Guid id) => layout.DiscardPreview(id);

    public bool OpenPack(WorldBoosterPack pack, PlayerCardHand hand)
    {
        if (!layout.PackId(pack, out var id)) return hand.BeginPackOpening(pack);
        return !packOwners.ContainsKey(id) && Request(new CoopCardMessage { Action = CoopCardAction.OpenPack, Card = id });
    }

    public void FinishPackOpening(WorldBoosterPack pack)
    {
        if (layout.PackId(pack, out var id) && packOwners.TryGetValue(id, out ulong owner) && owner == local)
            Request(new CoopCardMessage { Action = CoopCardAction.CancelPack, Card = id });
    }

    static bool NeedsSlot(CoopCardAction action) => action == CoopCardAction.Take || action == CoopCardAction.Collect || action == CoopCardAction.AssemblePickup;

    bool Request(CoopCardMessage request)
    {
        if (!ReadyForInteraction && request.Action != CoopCardAction.Return && request.Action != CoopCardAction.CancelPack) return false;
        if (pending.ContainsKey(request.Card)) return false;
        states.TryGetValue(request.Card, out var previous);
        if (previous.Action == CoopCardAction.Held && NeedsSlot(request.Action)) return false;
        bool packRequest = request.Action == CoopCardAction.OpenPack || request.Action == CoopCardAction.CancelPack;
        if (!IsKeyRequest(request.Action) && !packRequest && !NeedsSlot(request.Action) && (previous.Action != CoopCardAction.Held || previous.Actor != local)) return false;
        request.Request = ++nextRequest;
        request.Revision = previous.Revision;
        pending.Add(request.Card, request);
        if (NeedsSlot(request.Action)) reservations++;
        if (local != host)
        {
            if (request.Action == CoopCardAction.Throw && layout.Cards.TryGetValue(request.Card, out var thrown))
            {
                // Free the selection for the next Q immediately. Keep its inventory slot
                // reserved until the host replies, so a denial can always restore the card.
                if (PlayerCardHand.Instance) PlayerCardHand.Instance.RemoveFromHand(thrown);
                reservations++;
                flights.Start(thrown, request);
                GameSoundEffects.Play(GameSoundEffects.Id.CardThrow);
            }
            send(host, request);
            return true;
        }
        return HandleRequest(local, request);
    }

    void ClearPending(Guid id)
    {
        if (!pending.TryGetValue(id, out var request)) return;
        if (NeedsSlot(request.Action) || flights.IsPredicted(id)) reservations--;
        pending.Remove(id);
    }

    void ClearPendingOnPlacement(CoopCardMessage change, CoopCardMessage previous)
    {
        bool physicsTransition = change.Action == CoopCardAction.Ground && previous.Action == CoopCardAction.Flight
            || change.Action == CoopCardAction.Flight && previous.Action == CoopCardAction.Ground;
        if (physicsTransition && pending.TryGetValue(change.Card, out var take) && IsFloorPickup(take.Action)) return;
        ClearPending(change.Card);
    }

    public void Receive(ulong sender, CoopCardMessage m)
    {
        if (!IsMember(sender)) return;
        if (m.Action == CoopCardAction.SkillUpgradeNotice)
        {
            if (local != host && sender == host && m.Card == stream)
                ShowSkillUpgrade(m.Actor, m.PhysicalPose, m.Request);
            return;
        }
        if (m.Action >= CoopCardAction.SkillUpgrade && m.Action <= CoopCardAction.SkillHandResult)
        {
            ReceiveRoomSkill(sender, m);
            return;
        }
        if (local == host)
        {
            if (m.Action == CoopCardAction.Sync)
            {
                uint received = Math.Min(m.Revision, revision);
                float now = Time.unscaledTime;
                bool newStream = !cursors.TryGetValue(sender, out var cursor) || cursor.Stream != m.Card;
                if (newStream)
                {
                    if (cursor != null) ForgetSkillPeer(sender);
                    cursor = new ReplayCursor { Stream = m.Card, Acknowledged = received, Sent = received, LastAdvance = now };
                    if (received < historyBase || revision - received > CompactAfter) PrepareSnapshot(cursor);
                    cursors[sender] = cursor;
                }
                else if (received >= cursor.Acknowledged && received <= cursor.Sent)
                {
                    bool stalled = received == cursor.Acknowledged && now - cursor.LastAdvance >= 3f;
                    if (received > cursor.Acknowledged || stalled || (m.Request & 2u) != 0) cursor.LastAdvance = now;
                    cursor.Acknowledged = received;
                    if (stalled || (m.Request & 2u) != 0)
                    {
                        cursor.Sent = received;
                        cursor.SnapshotIndex = 0;
                    }
                    if (received >= cursor.SnapshotEnd) cursor.Snapshot = null;
                }
                if ((m.Request & 4u) != 0) cursors[sender].HandsReady = true;
                if ((m.Request & 1u) != 0) SendProgress(sender, cursors[sender], ProgressMessage());
                if (newStream || (m.Request & 1u) != 0) SendRoomSkills(sender);
            }
            else if ((m.Action >= CoopCardAction.Take && m.Action <= CoopCardAction.Return || IsKeyRequest(m.Action)
                || m.Action == CoopCardAction.AssemblePickup) && m.Request != 0)
                HandleRequest(sender, m);
            return;
        }
        if (sender != host) return;
        if (m.Action == CoopCardAction.DogPose)
        {
            if (m.Request > dogSequence && UnitRotation(m.Rotation) && m.Position.sqrMagnitude < 100000000f)
            {
                dogSequence = m.Request;
                ShopDogArea.ReceiveRoomDog(m);
            }
            return;
        }
        if (m.Action == CoopCardAction.SnapshotSkip)
        {
            if (m.Card != stream || m.Request <= revision) return;
            if (m.Revision != revision) { missingChange = true; return; }
            AdvanceRevision(m.Request);
            return;
        }
        if (m.Action == CoopCardAction.Progress) { ReceiveProgress(m); return; }
        if (m.Action == CoopCardAction.Denied)
        {
            // A retry can reach the host twice before its accepted change reaches this guest.
            // Keep the original request until the guest has seen the host's state for the item.
            if (m.Revision <= revision && pending.TryGetValue(m.Card, out var request) && request.Request == m.Request)
            {
                bool undoThrow = flights.IsPredicted(m.Card);
                ClearPending(m.Card);
                if (undoThrow)
                {
                    flights.Forget(m.Card);
                    if (PlayerCardHand.Instance) PlayerCardHand.Instance.RestoreHeldCard(layout.Cards[m.Card]);
                }
                if (request.Action == CoopCardAction.UseKey) MinorSkillProgress.RefreshRoomKeys();
            }
            return;
        }
        if (m.Action == CoopCardAction.Motion) { if (!SamplePack(m)) flights.Sample(m); return; }
        if (!(m.Action >= CoopCardAction.PackClaimed && m.Action <= CoopCardAction.Ground || IsKeyState(m.Action)) || m.Revision <= revision) return;
        if (m.Revision != revision + 1) { missingChange = true; return; }
        if (Apply(m, m.Snapshot != 0 || !ReadyForInteraction)) AdvanceRevision(m.Revision);
    }

    void AdvanceRevision(uint value)
    {
        revision = value;
        if (pendingProgress.HasValue && pendingProgress.Value.Revision <= revision) ReceiveProgress(pendingProgress.Value);
    }

    static bool IsFloorPickup(CoopCardAction action) => action == CoopCardAction.Take || action == CoopCardAction.AssemblePickup;

    int HeldCount(ulong actor)
    {
        int n = 0;
        foreach (var id in held) if (states[id].Actor == actor) n++;
        foreach (var owner in packHolders.Values) if (owner == actor) n++;
        foreach (var claim in packOwners)
            if (claim.Value == actor) n += layout.Products(claim.Key).Length - 1;
        return n;
    }

    bool HandleRequest(ulong sender, CoopCardMessage m)
    {
        states.TryGetValue(m.Card, out var old);
        // A sleeping item can wake and settle again before a guest's click arrives.
        // All those poses belong to one throw until another inventory action wins.
        bool sameThrow = IsFloorPickup(m.Action) && throwStartRevision.TryGetValue(m.Card, out uint start) &&
            m.Revision >= start && m.Revision <= old.Revision;
        bool competingAssemble = m.Action == CoopCardAction.AssemblePickup && old.Action == CoopCardAction.Held &&
            old.SkillRun != 0 && old.Actor != sender && skillLeases.TryGetValue((sender, (int)CardSkill.Assemble), out var lease) &&
            m.SkillRun == lease.Grant.SkillRun && old.Revision > lease.StartRevision;
        if ((old.Revision == m.Revision || sameThrow || competingAssemble) && TryChange(sender, old, m)) return true;
        if (sender == local) ClearPending(m.Card);
        else
        {
            m.Action = CoopCardAction.Denied;
            m.Revision = old.Revision;
            send(sender, m);
        }
        return false;
    }

    bool TryChange(ulong actor, CoopCardMessage old, CoopCardMessage m)
    {
        m.Actor = actor;
        m.Snapshot = 0;
        if (m.Action == CoopCardAction.AssemblePickup) return TryAssemblePickup(actor, m, old);
        m.SkillRun = 0;
        if (IsKeyRequest(m.Action)) return ChangeKey(old, m);
        var physicalPack = layout.AvailablePack(m.Card);
        if (physicalPack && (m.Action == CoopCardAction.Take || m.Action == CoopCardAction.Throw || m.Action == CoopCardAction.Return))
            return ChangePack(actor, old, m, physicalPack);
        if (m.Action == CoopCardAction.OpenPack || m.Action == CoopCardAction.CancelPack)
        {
            if (m.Action == CoopCardAction.OpenPack)
            {
                if (!physicalPack || old.Action != CoopCardAction.Held || old.Actor != actor || packOwners.ContainsKey(m.Card)
                    || HeldCount(actor) + layout.Products(m.Card).Length - 1 > CardDimensions.MaxHandSize) return false;
                m.Action = CoopCardAction.PackClaimed;
            }
            else
            {
                if (!packOwners.TryGetValue(m.Card, out ulong owner) || owner != actor) return false;
                m.Action = CoopCardAction.PackReleased;
            }
            Commit(m);
            return true;
        }
        if (m.Action == CoopCardAction.Collect)
        {
            if (old.Revision != 0 || !layout.SourcePack(m.Card, out var pack)
                || !packOwners.TryGetValue(pack, out ulong owner) || owner != actor) return false;
            Transform body = playerBody(actor);
            if (!body) return false;
            m.Position = FloorBy(body);
            m.Rotation = Quaternion.identity;
            // Commit the entire fixed pack in one host turn, even if the opener disconnects during delivery.
            foreach (Guid product in layout.Products(pack))
            {
                m.Card = product;
                m.Action = CoopCardAction.Held;
                Commit(m);
            }
            return true;
        }
        else if (!layout.Cards.TryGetValue(m.Card, out var card) || !card) return false;
        else if (m.Action == CoopCardAction.Take)
        {
            if (old.Action == CoopCardAction.Held || card.IsFlyingToShelf || card.IsShelfRowCompleteLocked
                || HeldCount(actor) >= CardDimensions.MaxHandSize || !InReach(actor, card.transform.position)) return false;
            m.Position = card.transform.position;
            m.Rotation = card.transform.rotation;
            m.Action = CoopCardAction.Held;
        }
        else
        {
            if (old.Action != CoopCardAction.Held || old.Actor != actor) return false;
            switch (m.Action)
            {
                case CoopCardAction.Shelve:
                    if (!layout.Slots.TryGetValue(m.Slot, out var slot) || !slot.CanPlace(card) || !InReach(actor, slot.Position, checkFloor: true)) return false;
                    if (m.PhysicalPose != 0 && (!ActorHasActiveSkill(actor, (int)CardSkill.Autoshelving) || !slot.CanAutoshelve(card)))
                        return false;
                    m.PhysicalPose = 0;
                    // Row ownership may change later. Replay the host decision at placement time.
                    m.PlacementCredit = (byte)(slot.CorrectFor(card) ? 1 : 0);
                    m.Action = CoopCardAction.OnShelf;
                    break;
                case CoopCardAction.Throw:
                    if (!InReach(actor, m.Position) || !(m.Velocity.sqrMagnitude <= 100f) || !UnitRotation(m.Rotation)) return false;
                    m.Action = CoopCardAction.Flight;
                    break;
                case CoopCardAction.Return:
                    Release(m.Card);
                    return true;
                default: return false;
            }
        }
        Commit(m);
        return true;
    }

    static bool UnitRotation(Quaternion q)
    {
        float norm = Quaternion.Dot(q, q);
        return norm > .99f && norm < 1.01f;
    }

    bool InReach(ulong actor, Vector3 position, bool checkFloor = false)
    {
        Transform body = playerBody(actor);
        // Steam sends the character root at its feet. The co-op camera sits 1.6 m above it.
        return body && (body.position + Vector3.up - position).sqrMagnitude <= 36f
            && (!checkFloor || !InteractionOcclusion.CrossesCoopFloor(body.position + Vector3.up * 1.6f, position));
    }

    Vector3 DropPosition(ulong actor, Vector3 fallback)
    {
        var body = playerBody(actor);
        if (body) return FloorBy(body);
        // Steam can remove the avatar before the inventory observes the departure.
        return lastBodyPoses.TryGetValue(actor, out var pose) ? FloorBy(pose.position, pose.forward) : fallback;
    }

    static Vector3 FloorBy(Transform body) => FloorBy(body.position, body.forward);

    static Vector3 FloorBy(Vector3 position, Vector3 forward)
    {
        var origin = position + forward * .65f + Vector3.up;
        int mask = CoopActorCollision.EnvironmentMask(Physics.DefaultRaycastLayers & ~CardLayers.WorldCardMask);
        return Physics.Raycast(origin, Vector3.down, out var hit, 6f, mask,
            QueryTriggerInteraction.Ignore) ? hit.point + Vector3.up * .01f : position + Vector3.up * .01f;
    }

    void Release(Guid id)
    {
        var previous = states[id];
        Vector3 position = DropPosition(previous.Actor, previous.Position);
        Commit(new CoopCardMessage { Card = id, Action = CoopCardAction.Ground, Position = position, Rotation = Quaternion.identity });
    }

    void Commit(CoopCardMessage m) => Commit(m, false);

    void Commit(CoopCardMessage m, bool restoring)
    {
        m.Revision = revision + 1;
        if (m.Action == CoopCardAction.Flight)
        {
            throwStartRevision.TryAdd(m.Card, m.Revision);
            m.PhysicalPose = 1;
        }
        else if (m.Action == CoopCardAction.Ground && throwStartRevision.ContainsKey(m.Card))
            m.PhysicalPose = 1;
        else throwStartRevision.Remove(m.Card);
        // Store before presenting. A full local hand can immediately return a newly granted card.
        revision = m.Revision;
        history.Add(m);
        Apply(m, restoring);
    }

    bool Apply(CoopCardMessage m, bool restoring)
    {
        if (IsKeyState(m.Action)) return ApplyKey(m, restoring);
        if (m.Action == CoopCardAction.PackClaimed || m.Action == CoopCardAction.PackReleased)
        {
            bool requestedOpen = pending.TryGetValue(m.Card, out var opening) && opening.Action == CoopCardAction.OpenPack && opening.Request == m.Request;
            ClearPending(m.Card);
            if (m.Action == CoopCardAction.PackClaimed && states.TryGetValue(m.Card, out var heldPack))
                heldBeforeClaim[m.Card] = heldPack;
            else heldBeforeClaim.Remove(m.Card);
            states[m.Card] = m;
            if (m.Action == CoopCardAction.PackReleased)
            {
                packOwners.Remove(m.Card);
                if (packHolders.TryGetValue(m.Card, out ulong holder))
                {
                    var released = m;
                    released.Action = CoopCardAction.Held;
                    released.Actor = holder;
                    states[m.Card] = released;
                }
            }
            else
            {
                packOwners[m.Card] = m.Actor;
                if (m.Actor == local && requestedOpen)
                {
                    var pack = layout.AvailablePack(m.Card);
                    var hand = PlayerCardHand.Instance;
                    if (!hand || !pack || !hand.BeginPackOpening(pack))
                        Request(new CoopCardMessage { Card = m.Card, Action = CoopCardAction.CancelPack });
                }
            }
            return true;
        }
        var physicalPack = layout.AvailablePack(m.Card);
        if (physicalPack) return ApplyPack(m, physicalPack, restoring);
        bool revealingLocally = layout.HasPreview(m.Card) && !restoring && m.Action == CoopCardAction.Held && m.Actor == local;
        var card = layout.Resolve(m.Card, m.Position);
        if (!card) return false;
        if (!revealingLocally) layout.DiscardPreview(m.Card);
        if (m.Action == CoopCardAction.OnShelf && !layout.Slots.ContainsKey(m.Slot)) return false;
        states.TryGetValue(m.Card, out var previous);
        Guid source = default;
        bool packProduct = previous.Revision == 0 && layout.SourcePack(m.Card, out source);
        if (packProduct)
        {
            heldBeforeClaim.Remove(source);
            packOwners.Remove(source);
            states.Remove(source);
            packHolders.Remove(source);
            layout.ConsumePack(source);
            RemovePackAnchor(source);
        }
        int pickupSequence = LocalAssembleSequence(m);
        ClearPendingOnPlacement(m, previous);
        CountPlacement(previous, -1);
        CountPlacement(m, 1);
        states[m.Card] = m;
        CoopHeldAnchor oldHand = null;
        if (previous.Action == CoopCardAction.Held)
        {
            if (previous.Actor != local) remoteHands.Remove(m.Card, out oldHand);
            held.Remove(m.Card);
            if (previous.Actor == local && PlayerCardHand.Instance) PlayerCardHand.Instance.RemoveFromHand(card);
        }
        if (previous.Action == CoopCardAction.OnShelf && layout.Slots.TryGetValue(previous.Slot, out var previousSlot))
            previousSlot.Remove(card);
        if (m.Action != CoopCardAction.Flight && m.Action != CoopCardAction.Ground) flights.Forget(m.Card);

        switch (m.Action)
        {
            case CoopCardAction.Held:
                held.Add(m.Card);
                // The reveal sequence starts each visible card's flight at its authored beat.
                if (revealingLocally) break;
                if (m.Actor == local)
                {
                    var hand = PlayerCardHand.Instance;
                    if (!hand || !(restoring ? hand.RestoreHeldCard(card) : hand.AnimateCardPickup(card, pickupSequence <= 0, pickupSequence)))
                        Request(new CoopCardMessage { Action = CoopCardAction.Return, Card = m.Card });
                    else if (restoring) hand.SelectRightmostFanEntry();
                }
                else
                {
                    var anchor = CoopHeldAnchor.Create("Co-op card hand");
                    Transform body = playerBody(m.Actor);
                    anchor.Follow(body);
                    remoteHands.Add(m.Card, anchor);
                    ArrangeRemoteHand(m.Actor);
                    void AtGrip()
                    {
                        if (!anchor || !card || card.transform.parent != anchor.transform) return;
                        card.transform.localPosition = Vector3.zero;
                        card.transform.localRotation = Quaternion.identity;
                        card.transform.localScale = Vector3.one * CoopHeldAnchor.HeldScale;
                    }
                    if (restoring || !body) { card.RestoreIntoHand(anchor.transform, CoopHeldAnchor.HeldScale); AtGrip(); }
                    else
                    {
                        if (packProduct)
                        {
                            // Other players see the cards emerge from the opened pack at the palm.
                            card.transform.position = body.TryGetComponent<CoopAvatarView>(out var carrier) && carrier.Grip
                                ? carrier.Grip.position + body.forward * .12f + Vector3.up * .15f : anchor.transform.position;
                        }
                        else if (body.TryGetComponent<CoopAvatarView>(out var view)) view.ReachFor(card.transform.position, .4f);
                        card.BeginPickupFlight(anchor.transform, CoopHeldAnchor.HeldScale, .4f, .18f, AtGrip);
                        anchor.Track(card);
                    }
                }
                break;
            case CoopCardAction.OnShelf:
                var display = layout.Slots[m.Slot];
                if (m.Snapshot != 0 && display.Occupant && display.Occupant != card)
                    display.Remove(display.Occupant);
                if (!restoring && m.Actor != local)
                {
                    var body = playerBody(m.Actor);
                    if (body && body.TryGetComponent<CoopAvatarView>(out var view)) view.ReachFor(display.Position, .4f);
                }
                if (restoring) display.Restore(card, restoredShelves);
                else display.Place(card, m.Actor == local);
                break;
            case CoopCardAction.Flight:
                bool predicted = flights.IsPredicted(m.Card);
                flights.Start(card, m);
                if (m.Actor == local && !restoring && !predicted && previous.Action == CoopCardAction.Held) GameSoundEffects.Play(GameSoundEffects.Id.CardThrow);
                break;
            case CoopCardAction.Ground:
                flights.Land(card, m);
                break;
        }
        // Drop/shelve reparents the card first, so destroying the old hand cannot destroy it.
        if (oldHand)
        {
            oldHand.Follow(null);
            UnityEngine.Object.Destroy(oldHand.gameObject);
            ArrangeRemoteHand(previous.Actor);
        }
        if (m.Action == CoopCardAction.OnShelf || previous.Action == CoopCardAction.OnShelf)
            GameProgressCounter.InvalidateCache();
        return true;
    }

    void ArrangeRemoteHand(ulong actor)
    {
        fanOrder.Clear();
        foreach (var pair in remoteHands) if (states[pair.Key].Actor == actor) fanOrder.Add(pair.Key);
        foreach (var pair in packAnchors) if (packHolders.TryGetValue(pair.Key, out var holder) && holder == actor) fanOrder.Add(pair.Key);
        fanOrder.Sort(ComparePickupOrder);
        float Thickness(Guid id) => !remoteHands.ContainsKey(id) ? .006f : layout.Cards[id].UsesPsaSlab ? .0048f : .0016f;
        float depth = 0f;
        foreach (var id in fanOrder) depth += Thickness(id);
        float halfDepth = depth * .5f;
        float edge = halfDepth;
        for (int i = 0; i < fanOrder.Count; i++)
        {
            var id = fanOrder[i];
            var anchor = remoteHands.TryGetValue(id, out var cardAnchor) ? cardAnchor : packAnchors[id];
            float thickness = Thickness(id);
            anchor.SetFanSlot(i, fanOrder.Count, edge - thickness * .5f, halfDepth);
            edge -= thickness;
        }
    }

    int ComparePickupOrder(Guid a, Guid b)
    {
        int byTime = states[a].Revision.CompareTo(states[b].Revision);
        return byTime != 0 ? byTime : a.CompareTo(b);
    }

    bool IsMember(ulong id)
    {
        for (int i = 0; i < members.Count; i++) if (members[i] == id) return true;
        return false;
    }

    void BroadcastMotion(CoopCardMessage m)
    {
        for (int i = 0; i < members.Count; i++) if (members[i] != local) send(members[i], m);
    }

    internal void CloseScene()
    {
        if (closed) return;
        closed = true;
        if (shopScene.isLoaded) FlushCheckpoint();
        else if (pendingWrite != null) FinishPendingWrite();
        if (Active == this) Active = null;
    }

    public void Dispose()
    {
        CloseScene();
        if (!shopScene.isLoaded) return;
        DisposePacks();
        foreach (var id in held)
        {
            if (!layout.Cards.TryGetValue(id, out var card) || !card) continue;
            if (states[id].Actor == local && PlayerCardHand.Instance) PlayerCardHand.Instance.RemoveFromHand(card);
            CoopCardFlights.ShowGround(card, states[id].Position, Quaternion.identity);
        }
        foreach (var anchor in remoteHands.Values) if (anchor) UnityEngine.Object.Destroy(anchor.gameObject);
    }
}
