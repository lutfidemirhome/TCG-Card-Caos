using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class CoopShopCards
{
    sealed class SkillCall
    {
        public CoopCardMessage Message;
        public Func<float> Effect;
        public bool Accepted;
    }

    sealed class SkillLease
    {
        public ulong Actor;
        public CoopCardMessage Grant;
        public float Deadline;
        public Dictionary<ulong, HandParticipant> Hands;
        public bool Charged;
    }

    readonly uint[] skillVersions = new uint[SkillCatalog.Count];
    readonly uint[] seenSkillSnapshots = new uint[SkillCatalog.Count];
    readonly ulong[] skillUnlockers = new ulong[SkillCatalog.Count];
    readonly HashSet<(int skill, int level)> shownSkillUpgrades = new HashSet<(int, int)>();
    readonly SkillCall[] skillCalls = new SkillCall[SkillCatalog.Count];
    readonly SkillLease[] skillLeases = new SkillLease[SkillCatalog.Count];
    readonly Dictionary<(ulong, int), CoopCardMessage> skillReplies = new Dictionary<(ulong, int), CoopCardMessage>();
    uint snapshotSerial, skillCheckpointSerial;
    int receivedSkills, guestRows, publishedRows, tickingSkills;
    float nextSkillSnapshot, nextSkillRetry;

    internal int? GuestSkillRows => local == host ? (int?)null : guestRows;
    public bool SkillsReady => SkillProgress.Ready && ReadyForInteraction && (local == host || receivedSkills == (1 << SkillCatalog.Count) - 1);
    static bool IsSkill(int skill) => skill >= 0 && skill < SkillCatalog.Count;

    public bool RequestSkillUpgrade(int skill) => StartSkillCall(skill, CoopCardAction.SkillUpgrade, null);
    public bool RequestSkillUse(int skill, Func<float> use) => use != null && StartSkillCall(skill, CoopCardAction.SkillUse, use);

    bool StartSkillCall(int skill, CoopCardAction action, Func<float> effect)
    {
        if (!SkillsReady || !IsSkill(skill) || skillCalls[skill] != null) return false;
        if (action == CoopCardAction.SkillUse ? !SkillProgress.CanUse(skill) :
            SkillProgress.Points == 0 || SkillProgress.Level(skill) >= SkillCatalog.MaxLevel(skill)) return false;
        var call = new SkillCall { Effect = effect, Message = new CoopCardMessage { Action = action, PhysicalPose = (byte)skill,
            Revision = skillVersions[skill], Request = ++nextRequest, Card = stream } };
        skillCalls[skill] = call;
        SendSkillRequest(call.Message);
        return local != host || call.Accepted || skillCalls[skill] == call;
    }

    void SendSkillRequest(CoopCardMessage m)
    {
        if (local == host) HostSkillRequest(local, m);
        else send(host, m);
    }

    void DeliverSkill(ulong actor, CoopCardMessage m)
    {
        if (actor == local && m.Action == CoopCardAction.SkillHandGrant) ApplyHandGrant(m);
        else if (actor == local) ClientSkillReply(m);
        else send(actor, m);
    }

    void ReceiveRoomSkill(ulong sender, CoopCardMessage m)
    {
        if (!IsSkill(m.PhysicalPose) || m.Request == 0) return;
        if (local == host)
        {
            if (m.Action == CoopCardAction.SkillHandResult) ReceiveHandResult(sender, m);
            else if (m.Action == CoopCardAction.SkillUse || m.Action == CoopCardAction.SkillUpgrade || m.Action == CoopCardAction.SkillResult)
                HostSkillRequest(sender, m);
        }
        else if (sender == host)
        {
            if (m.Action == CoopCardAction.SkillSnapshot) ReadSkillSnapshot(m);
            else if (m.Action == CoopCardAction.SkillHandGrant) ApplyHandGrant(m);
            else if (m.Action == CoopCardAction.SkillGrant || m.Action == CoopCardAction.SkillReply) ClientSkillReply(m);
        }
    }

    void HostSkillRequest(ulong actor, CoopCardMessage m)
    {
        if (actor != local && (!cursors.TryGetValue(actor, out var cursor) || cursor.Stream != m.Card)) return;
        int skill = m.PhysicalPose;
        var key = (actor, skill);
        var lease = skillLeases[skill];
        if (m.Action == CoopCardAction.SkillResult && lease != null && lease.Actor == actor
            && m.Card == lease.Grant.Card && m.Request == lease.Grant.Request)
        {
            RecordHandResult(skill, actor, m.Position.x);
            return;
        }
        if (skillReplies.TryGetValue(key, out var last) && last.Card == m.Card && m.Request <= last.Request)
        {
            if (m.Request == last.Request) DeliverSkill(actor, last);
            return;
        }
        if (m.Action == CoopCardAction.SkillResult) return;
        int purchasedLevel = 0;
        bool eligible = SkillsReady && m.Revision == skillVersions[skill] && lease == null;
        if (eligible && m.Action == CoopCardAction.SkillUse && SkillProgress.CanUse(skill))
        {
            m.Action = CoopCardAction.SkillGrant;
            lease = skillLeases[skill] = new SkillLease { Actor = actor, Grant = m, Deadline = Time.unscaledTime + 12f };
            skillVersions[skill]++;
            skillCheckpointSerial++;
            m.SkillRun = skillVersions[skill];
            lease.Grant = m;
            SelectSkillHands(lease);
        }
        else
        {
            bool upgraded = eligible && m.Action == CoopCardAction.SkillUpgrade && SkillProgress.UpgradeLocally(skill);
            if (upgraded)
            {
                skillVersions[skill]++;
                purchasedLevel = SkillProgress.Level(skill);
                if (purchasedLevel == 1)
                {
                    skillUnlockers[skill] = actor;
                    if (actor != local) MinorSkillUnlockView.Instance?.QueueTeamUnlock(skill, false, actor);
                }
            }
            m.Action = CoopCardAction.SkillReply;
            m.Position.x = upgraded ? 1f : 0f;
        }
        skillReplies[key] = m;
        PublishSkill(skill);
        if (m.Action == CoopCardAction.SkillGrant) GrantOtherHands(lease);
        DeliverSkill(actor, m);
        if (purchasedLevel > 1) NotifySkillUpgrade(actor, skill, purchasedLevel);
    }

    void NotifySkillUpgrade(ulong actor, int skill, int level)
    {
        // The receipt belongs to the recipient's current shop visit. A new stream
        // gets current skill levels through snapshots without replaying purchases.
        var notice = new CoopCardMessage { Action = CoopCardAction.SkillUpgradeNotice,
            Actor = actor, PhysicalPose = (byte)skill, Request = (uint)level };
        foreach (ulong peer in members)
        {
            if (peer == local || peer == actor || !cursors.TryGetValue(peer, out var cursor) || !cursor.HandsReady) continue;
            notice.Card = cursor.Stream;
            cursor.SkillUpgradeNotices.Enqueue(notice);
        }
        ShowSkillUpgrade(actor, skill, (uint)level);
    }

    void ShowSkillUpgrade(ulong actor, int skill, uint level)
    {
        if (actor == 0 || actor == local || !IsSkill(skill) || level < 2 || level > SkillCatalog.MaxLevel(skill)) return;
        if (shownSkillUpgrades.Add((skill, (int)level)))
            CoopSkillUpgradeNotice.Show(actor, skill, (int)level);
    }

    void ClientSkillReply(CoopCardMessage m)
    {
        int skill = m.PhysicalPose;
        var call = skillCalls[skill];
        if (call == null || m.Card != stream || m.Request != call.Message.Request) return;
        if (m.Action == CoopCardAction.SkillReply)
        {
            call.Accepted = m.Position.x > 0f;
            skillCalls[skill] = null;
            return;
        }
        if (call.Effect != null)
        {
            var effect = call.Effect;
            call.Effect = null;
            call.Message.Action = CoopCardAction.SkillResult;
            call.Message.Position.x = -1f;
            try { call.Message.Position.x = RunGrantedEffect(m, effect); }
            finally { SendSkillRequest(call.Message); }
        }
        else if (call.Message.Action == CoopCardAction.SkillResult) SendSkillRequest(call.Message);
    }

    void FinishSkill(int skill)
    {
        var lease = skillLeases[skill];
        skillLeases[skill] = null;
        skillVersions[skill]++;
        skillCheckpointSerial++;
        var reply = lease.Grant;
        reply.Action = CoopCardAction.SkillReply;
        reply.Position.x = lease.Charged ? 1f : 0f;
        skillReplies[(lease.Actor, skill)] = reply;
        PublishSkill(skill);
        if (IsMember(lease.Actor)) DeliverSkill(lease.Actor, reply);
    }

    void ForgetSkillPeer(ulong actor)
    {
        for (int i = 0; i < SkillCatalog.Count; i++)
        {
            InterruptHand(i, actor);
            skillReplies.Remove((actor, i));
        }
    }

    void InterruptSkill(int skill)
    {
        var lease = skillLeases[skill];
        foreach (ulong actor in lease.Hands.Keys) InterruptHand(skill, actor);
    }

    static bool RoomSkillClockRunning()
    {
        for (int i = 0; i < SkillCatalog.Count; i++)
            if (SkillProgress.Cooldown(i) > 0f || SkillProgress.ActiveTime(i) > 0f) return true;
        return false;
    }

    void TickRoomSkills()
    {
        if (!SkillProgress.Ready) return;
        SkillProgress.Tick(Time.deltaTime);
        float now = Time.unscaledTime;
        if (local == host)
        {
            for (int i = 0; i < skillLeases.Length; i++)
            {
                var lease = skillLeases[i];
                if (lease != null && now >= lease.Deadline) InterruptSkill(i);
            }
            if (now < nextSkillSnapshot) return;
            nextSkillSnapshot = now + 1f;
            bool rowsChanged = publishedRows != SkillProgress.CompletedRows;
            publishedRows = SkillProgress.CompletedRows;
            int previousTimers = tickingSkills;
            tickingSkills = 0;
            for (int i = 0; i < SkillCatalog.Count; i++)
            {
                int bit = 1 << i;
                if (SkillProgress.Cooldown(i) > 0f || SkillProgress.ActiveTime(i) > 0f) tickingSkills |= bit;
                if (rowsChanged || ((previousTimers | tickingSkills) & bit) != 0) PublishSkill(i);
            }
        }
        else if (now >= nextSkillRetry)
        {
            nextSkillRetry = now + 1f;
            foreach (var call in skillCalls) if (call != null) send(host, call.Message);
        }
    }

    void SendRoomSkills(ulong peer)
    {
        if (!SkillProgress.Ready) return;
        for (int i = 0; i < SkillCatalog.Count; i++) send(peer, SkillSnapshot(i));
    }

    void PublishSkill(int skill)
    {
        var snapshot = SkillSnapshot(skill);
        foreach (ulong peer in members) if (peer != local && cursors.ContainsKey(peer)) send(peer, snapshot);
    }

    CoopCardMessage SkillSnapshot(int skill) => new CoopCardMessage {
        Action = CoopCardAction.SkillSnapshot, PhysicalPose = (byte)skill,
        Request = ++snapshotSerial, Revision = skillVersions[skill], Actor = skillUnlockers[skill], Position = new Vector3(SkillProgress.Level(skill),
        SkillProgress.Cooldown(skill), SkillProgress.ActiveTime(skill)), Velocity = new Vector3(SkillProgress.CompletedRows, 0f, 0f)
    };

    void ReadSkillSnapshot(CoopCardMessage m)
    {
        int i = m.PhysicalPose;
        if (m.Request <= seenSkillSnapshots[i] || !(m.Position.x >= 0f && m.Position.x <= SkillCatalog.MaxLevel(i))
            || !(m.Position.y >= 0f && m.Position.y <= SkillCatalog.MaxCooldown(i)) || !(m.Position.z >= 0f && m.Position.z <= 60f)
            || !(m.Velocity.x >= 0f && m.Velocity.x < 100000f)) return;
        // The first state is the joining player's baseline, including unlocks from a saved shop.
        bool newlyUnlocked = seenSkillSnapshots[i] != 0 && SkillProgress.Level(i) == 0 && m.Position.x >= 1;
        seenSkillSnapshots[i] = m.Request;
        skillVersions[i] = m.Revision;
        bool ready = SkillsReady;
        receivedSkills |= 1 << i;
        if (!ready && SkillsReady) nextSync = 0f;
        bool changed = guestRows < (int)m.Velocity.x;
        guestRows = Math.Max(guestRows, (int)m.Velocity.x);
        SkillProgress.SetRoomSkill(i, (int)m.Position.x, m.Position.y, m.Position.z, changed);
        if (newlyUnlocked && m.Actor != 0 && m.Actor != local)
            MinorSkillUnlockView.Instance?.QueueTeamUnlock(i, false, m.Actor);
    }
}
