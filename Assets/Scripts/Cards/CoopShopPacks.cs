using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class CoopShopCards
{
    const float PackSampleInterval = 1f / 15f;
    struct PackMotionSample
    {
        public WorldBoosterPack Pack;
        public Pose From, To;
        public float ReceivedAt;
    }

    readonly Dictionary<Guid, ulong> packHolders = new Dictionary<Guid, ulong>();
    readonly Dictionary<Guid, CoopHeldAnchor> packAnchors = new Dictionary<Guid, CoopHeldAnchor>();
    readonly Dictionary<Guid, WorldBoosterPack> movingPacks = new Dictionary<Guid, WorldBoosterPack>();
    readonly Dictionary<Guid, uint> packSamples = new Dictionary<Guid, uint>();
    readonly Dictionary<Guid, PackMotionSample> remotePackMotion = new Dictionary<Guid, PackMotionSample>();
    readonly List<Guid> packChanges = new List<Guid>();
    float nextPackSample;

    public static bool ControlsPack(WorldBoosterPack pack) => Active != null && Active.layout.PackId(pack, out _);

    public bool PickupPack(WorldBoosterPack pack) => layout.PackId(pack, out var id)
        && Request(new CoopCardMessage { Card = id, Action = CoopCardAction.Take });

    public bool ThrowPack(WorldBoosterPack pack, Vector3 velocity) => layout.PackId(pack, out var id)
        && Request(new CoopCardMessage { Card = id, Action = CoopCardAction.Throw,
            Position = pack.transform.position, Rotation = pack.transform.rotation, Velocity = velocity });

    bool ChangePack(ulong actor, CoopCardMessage old, CoopCardMessage m, WorldBoosterPack pack)
    {
        if (packOwners.ContainsKey(m.Card)) return false;
        if (m.Action == CoopCardAction.Take)
        {
            if (packHolders.ContainsKey(m.Card) || !InReach(actor, pack.transform.position)
                || HeldCount(actor) >= CardDimensions.MaxHandSize) return false;
            m.Position = pack.transform.position;
            m.Rotation = pack.transform.rotation;
            m.Action = CoopCardAction.Held;
        }
        else
        {
            if (old.Action != CoopCardAction.Held || old.Actor != actor) return false;
            if (m.Action == CoopCardAction.Return) { DropAbandonedPack(m.Card); return true; }
            if (!InReach(actor, m.Position) || !(m.Velocity.sqrMagnitude <= 100f) || !UnitRotation(m.Rotation)) return false;
            m.Action = CoopCardAction.Flight;
        }
        Commit(m);
        return true;
    }

    void DropAbandonedPack(Guid id)
    {
        var pack = layout.AvailablePack(id);
        if (!pack) return;
        Commit(new CoopCardMessage { Card = id, Action = CoopCardAction.Ground,
            Position = DropPosition(packHolders[id], pack.transform.position), Rotation = Quaternion.identity });
    }

    bool ApplyPack(CoopCardMessage m, WorldBoosterPack pack, bool restoring)
    {
        states.TryGetValue(m.Card, out var old);
        ClearPendingOnPlacement(m, old);
        states[m.Card] = m;
        var hand = PlayerCardHand.Instance;
        if (packHolders.TryGetValue(m.Card, out ulong previous) && previous == local && hand)
            hand.ClearHeldPackReference(pack);
        packHolders.Remove(m.Card);
        packSamples.Remove(m.Card);
        remotePackMotion.Remove(m.Card);
        if (m.Action == CoopCardAction.Held)
        {
            movingPacks.Remove(m.Card);
            RemovePackAnchor(m.Card);
            packHolders[m.Card] = m.Actor;
            if (m.Actor == local)
            {
                if (!hand || !hand.CanPickUpPack || !(restoring ? hand.RestoreHeldPack(pack) : hand.AnimatePackPickup(pack)))
                    Request(new CoopCardMessage { Card = m.Card, Action = CoopCardAction.Return });
                else if (restoring) hand.SelectRightmostFanEntry();
            }
            else
            {
                var anchor = CoopHeldAnchor.Create("Held co-op pack");
                var body = playerBody(m.Actor);
                anchor.Follow(body);
                packAnchors[m.Card] = anchor;
                ArrangeRemoteHand(m.Actor);
                void AtGrip()
                {
                    if (anchor && pack && pack.transform.parent == anchor.transform)
                        pack.ApplyHeldPose(Vector3.zero, Quaternion.identity, CoopHeldAnchor.HeldScale);
                }
                if (restoring || !body) { pack.RestoreIntoHand(anchor.transform, CoopHeldAnchor.HeldScale); AtGrip(); }
                else
                {
                    if (body.TryGetComponent<CoopAvatarView>(out var view)) view.ReachFor(pack.transform.position, .4f);
                    pack.BeginPickupFlight(anchor.transform, CoopHeldAnchor.HeldScale, .4f, .18f, AtGrip);
                    anchor.Track(pack);
                }
            }
            return true;
        }
        if (m.Action != CoopCardAction.Flight && m.Action != CoopCardAction.Ground) return false;
        if (local == host && m.Action == CoopCardAction.Flight && !pack.IsPhysicsSimulating)
        {
            pack.transform.SetPositionAndRotation(m.Position, m.Rotation);
            pack.DropWithPhysics(m.Velocity);
        }
        else if (local != host || !pack.IsPhysicsSimulating)
        {
            pack.transform.SetParent(null, true);
            pack.transform.localScale = Vector3.one * CardDimensions.GroundCardScale;
            pack.transform.SetPositionAndRotation(m.Position, m.Rotation);
            pack.RestoreSavedWorldPose(false, 0, true);
            CardGroundStack.TrackPhysicsPack(pack);
        }
        RemovePackAnchor(m.Card);
        if (previous != 0 && previous != local) ArrangeRemoteHand(previous);
        if (local == host && pack.IsPhysicsSimulating) movingPacks[m.Card] = pack;
        if (m.Actor == local && !restoring && m.Action == CoopCardAction.Flight && old.Action == CoopCardAction.Held)
            GameSoundEffects.Play(GameSoundEffects.Id.CardThrow);
        return true;
    }

    void RemovePackAnchor(Guid id)
    {
        if (packAnchors.TryGetValue(id, out var anchor) && anchor)
        {
            anchor.Follow(null);
            UnityEngine.Object.Destroy(anchor.gameObject);
        }
        packAnchors.Remove(id);
    }

    bool SamplePack(CoopCardMessage m)
    {
        var pack = layout.AvailablePack(m.Card);
        if (!pack) return false;
        if (!states.TryGetValue(m.Card, out var state) || state.Action != CoopCardAction.Flight || state.Revision != m.Revision) return true;
        if (packSamples.TryGetValue(m.Card, out var seq) && seq >= m.Request) return true;
        packSamples[m.Card] = m.Request;
        remotePackMotion[m.Card] = new PackMotionSample
        {
            Pack = pack, From = new Pose(pack.transform.position, pack.transform.rotation),
            To = new Pose(m.Position, m.Rotation), ReceivedAt = Time.unscaledTime
        };
        return true;
    }

    void TickPacks()
    {
        foreach (var pair in packAnchors) pair.Value.Follow(playerBody(packHolders[pair.Key]));
        if (local != host)
        {
            float now = Time.unscaledTime;
            foreach (var sample in remotePackMotion.Values)
            {
                if (!sample.Pack) continue;
                float t = Mathf.Clamp01((now - sample.ReceivedAt) / PackSampleInterval);
                sample.Pack.transform.SetPositionAndRotation(Vector3.Lerp(sample.From.position, sample.To.position, t),
                    Quaternion.Slerp(sample.From.rotation, sample.To.rotation, t));
            }
            return;
        }
        packChanges.Clear();
        foreach (var pair in packHolders) if (!IsMember(pair.Value)) packChanges.Add(pair.Key);
        foreach (var id in packChanges) DropAbandonedPack(id);
        if (Time.unscaledTime < nextPackSample) return;
        nextPackSample = Time.unscaledTime + PackSampleInterval;
        packChanges.Clear();
        packChanges.AddRange(movingPacks.Keys);
        foreach (var id in packChanges)
        {
            var pack = movingPacks[id];
            var body = pack ? pack.PhysicsBody : null;
            if (!body) { movingPacks.Remove(id); continue; }
            var m = states[id];
            bool resting = body.IsSleeping();
            if (resting && m.Action == CoopCardAction.Ground) continue;
            m.Position = body.position;
            m.Rotation = body.rotation;
            if (resting || m.Action == CoopCardAction.Ground)
            {
                m.Action = resting ? CoopCardAction.Ground : CoopCardAction.Flight;
                Commit(m);
            }
            else
            {
                packSamples.TryGetValue(id, out uint seq);
                m.Request = packSamples[id] = seq + 1;
                m.Action = CoopCardAction.Motion;
                BroadcastMotion(m);
            }
        }
    }

    void DisposePacks()
    {
        foreach (var id in packHolders.Keys)
        {
            var pack = layout.AvailablePack(id);
            if (!pack) continue;
            if (PlayerCardHand.Instance) PlayerCardHand.Instance.ClearHeldPackReference(pack);
            pack.transform.SetParent(null, true);
            pack.RestoreSavedWorldPose(false, 0);
        }
        foreach (var anchor in packAnchors.Values) if (anchor) UnityEngine.Object.Destroy(anchor.gameObject);
    }
}
