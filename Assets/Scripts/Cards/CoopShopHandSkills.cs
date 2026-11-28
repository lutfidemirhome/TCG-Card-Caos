using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class CoopShopCards
{
    sealed class HandParticipant
    {
        public Guid Stream, Anchor;
        public uint Token;
        public int Limit, Taken;
        public bool Done, CouldSort;
        public HashSet<Guid> CollectedRequests;
    }

    readonly Func<int, float> applyHandSkill;
    uint localAssembleRun;
    readonly CoopCardMessage[] lastHandResults = new CoopCardMessage[SkillCatalog.Count];
    static bool IsHandSkill(int skill) => skill == (int)CardSkill.Sort || skill == (int)CardSkill.Assemble;

    void SelectSkillHands(SkillLease lease)
    {
        int skill = lease.Grant.PhysicalPose;
        lease.Hands = new Dictionary<ulong, HandParticipant>(members.Count);
        foreach (ulong peer in members)
        {
            Guid peerStream;
            if (peer == local) peerStream = stream;
            else if (peer == lease.Actor) peerStream = lease.Grant.Card;
            else if (cursors.TryGetValue(peer, out var cursor) && cursor.HandsReady) peerStream = cursor.Stream;
            else continue;
            lease.Hands.Add(peer, new HandParticipant { Stream = peerStream, Token = skillVersions[skill],
                Limit = SkillCatalog.Effect(skill, SkillProgress.Level(skill)), CouldSort = skill == (int)CardSkill.Sort && HeldCount(peer) >= 2 });
        }
    }

    void GrantOtherHands(SkillLease lease)
    {
        foreach (var entry in lease.Hands)
        {
            if (entry.Key == lease.Actor) continue;
            var grant = new CoopCardMessage { Action = CoopCardAction.SkillHandGrant, PhysicalPose = lease.Grant.PhysicalPose,
                Card = entry.Value.Stream, Request = entry.Value.Token, SkillRun = entry.Value.Token };
            DeliverSkill(entry.Key, grant);
        }
    }

    // These grants target the current peer stream. Snapshots sent to a later arrival contain timers only.
    void ApplyHandGrant(CoopCardMessage grant)
    {
        int skill = grant.PhysicalPose;
        if (!IsHandSkill(skill) || grant.Card != stream) return;
        var result = lastHandResults[skill];
        if (grant.Request < result.Request) return;
        if (grant.Request == result.Request) { SendHandResult(result); return; }
        grant.Action = CoopCardAction.SkillHandResult;
        grant.Position.x = -1f;
        lastHandResults[skill] = grant;
        try { if (SkillsReady) grant.Position.x = RunGrantedEffect(grant, () => applyHandSkill(skill)); }
        finally { lastHandResults[skill] = grant; SendHandResult(grant); }
    }

    float RunGrantedEffect(CoopCardMessage grant, Func<float> use)
    {
        if (grant.PhysicalPose != (int)CardSkill.Assemble) return use();
        localAssembleRun = grant.SkillRun;
        try { return use(); }
        finally { localAssembleRun = 0; }
    }

    void SendHandResult(CoopCardMessage result)
    {
        if (local == host) ReceiveHandResult(local, result);
        else send(host, result);
    }

    void ReceiveHandResult(ulong actor, CoopCardMessage result)
    {
        int skill = result.PhysicalPose;
        var lease = skillLeases[skill];
        if (lease?.Hands == null || lease.Actor == actor || !lease.Hands.TryGetValue(actor, out var hand)
            || result.Card != hand.Stream || result.Request != hand.Token) return;
        RecordHandResult(skill, actor, result.Position.x);
    }

    void RecordHandResult(int skill, ulong actor, float duration)
    {
        var lease = skillLeases[skill];
        if (lease?.Hands == null || !lease.Hands.TryGetValue(actor, out var hand) || hand.Done) return;
        hand.Done = true;
        bool valid = duration >= 0f && !float.IsInfinity(duration);
        bool used = skill == (int)CardSkill.Assemble ? hand.Taken > 0 : valid;
        if (used && !lease.Charged)
        {
            lease.Charged = true;
            SkillProgress.Used(skill, valid ? Mathf.Clamp(duration, 0f, 60f) : 0f);
            skillCheckpointSerial++;
            PublishSkill(skill);
        }
        foreach (var participant in lease.Hands.Values) if (!participant.Done) return;
        FinishSkill(skill, lease.Charged ? 0f : -1f);
    }

    void InterruptHand(int skill, ulong actor)
    {
        var lease = skillLeases[skill];
        if (lease?.Hands == null || !lease.Hands.TryGetValue(actor, out var hand) || hand.Done) return;
        RecordHandResult(skill, actor, hand.CouldSort ? 0f : -1f);
    }

    bool PreservePendingHandCooldown(int skill)
    {
        var lease = skillLeases[skill];
        if (lease?.Hands == null || lease.Charged) return false;
        foreach (var hand in lease.Hands.Values)
            if (!hand.Done && (hand.Taken > 0 || hand.CouldSort)) return true;
        return false;
    }
}
