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
        public int Level, Taken;
        public uint StartRevision;
        public bool CouldSort;
        public Guid Anchor;
        public HashSet<Guid> CollectedRequests;
    }

    readonly uint[] skillVersions = new uint[SkillCatalog.Count];
    readonly uint[] seenSkillSnapshots = new uint[SkillCatalog.Count];
    readonly ulong[] skillUnlockers = new ulong[SkillCatalog.Count];
    readonly HashSet<(int skill, int level)> shownSkillUpgrades = new HashSet<(int, int)>();
    readonly SkillCall[] skillCalls = new SkillCall[SkillCatalog.Count];
    readonly Dictionary<(ulong actor, int skill), SkillLease> skillLeases = new();
    readonly List<(ulong actor, int skill)> expiredSkills = new();
    readonly Dictionary<(ulong, int), CoopCardMessage> skillReplies = new Dictionary<(ulong, int), CoopCardMessage>();
    uint snapshotSerial, skillCheckpointSerial, nextSkillRun;
    int receivedSkills, guestRows, publishedRows;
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
        if (actor == local) ClientSkillReply(m);
        else send(actor, m);
    }

    void ReceiveRoomSkill(ulong sender, CoopCardMessage m)
    {
        if (!IsSkill(m.PhysicalPose) || m.Request == 0) return;
        if (local == host)
        {
            if (m.Action == CoopCardAction.SkillUse || m.Action == CoopCardAction.SkillUpgrade || m.Action == CoopCardAction.SkillResult)
                HostSkillRequest(sender, m);
        }
        else if (sender == host)
        {
            if (m.Action == CoopCardAction.SkillSnapshot) ReadSkillSnapshot(m);
            else if (m.Action == CoopCardAction.SkillGrant || m.Action == CoopCardAction.SkillReply) ClientSkillReply(m);
        }
    }

    void HostSkillRequest(ulong actor, CoopCardMessage m)
    {
        if (actor != local && (!cursors.TryGetValue(actor, out var cursor) || cursor.Stream != m.Card)) return;
        int skill = m.PhysicalPose;
        var key = (actor, skill);
        skillLeases.TryGetValue(key, out var lease);
        if (m.Action == CoopCardAction.SkillResult && lease != null && lease.Actor == actor
            && m.Card == lease.Grant.Card && m.Request == lease.Grant.Request)
        {
            FinishSkill(lease, m.Position.x);
            return;
        }
        if (skillReplies.TryGetValue(key, out var last) && last.Card == m.Card && m.Request <= last.Request)
        {
            if (m.Request == last.Request) DeliverSkill(actor, last);
            return;
        }
        if (m.Action == CoopCardAction.SkillResult) return;
        int purchasedLevel = 0;
        bool eligible = SkillsReady && m.Revision == skillVersions[skill];
        if (eligible && m.Action == CoopCardAction.SkillUse && lease == null && CanActorUse(actor, skill))
        {
            m.Action = CoopCardAction.SkillGrant;
            m.SkillRun = ++nextSkillRun;
            skillLeases[key] = new SkillLease { Actor = actor, Grant = m, Deadline = Time.unscaledTime + 12f,
                Level = SkillProgress.Level(skill), StartRevision = revision, CouldSort = skill == (int)CardSkill.Sort && HeldCount(actor) >= 2 };
            skillCheckpointSerial++;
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
        if (purchasedLevel > 0) PublishSkill(skill);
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

    void FinishSkill(SkillLease lease, float duration)
    {
        int skill = lease.Grant.PhysicalPose;
        var key = (lease.Actor, skill);
        skillLeases.Remove(key);
        var valid = duration >= 0f && !float.IsInfinity(duration);
        bool used = skill == (int)CardSkill.Assemble ? lease.Taken > 0 : valid;
        if (used) StartActorTimers(lease.Actor, skill, lease.Level, valid ? Mathf.Min(duration, 60f) : 0f);
        skillCheckpointSerial++;
        var reply = lease.Grant;
        reply.Action = CoopCardAction.SkillReply;
        reply.Position.x = used ? 1f : 0f;
        skillReplies[key] = reply;
        if (!IsMember(lease.Actor)) return;
        if (lease.Actor != local) send(lease.Actor, SkillSnapshot(skill, lease.Actor));
        DeliverSkill(lease.Actor, reply);
    }

    void ForgetSkillPeer(ulong actor)
    {
        for (int i = 0; i < SkillCatalog.Count; i++)
        {
            if (skillLeases.TryGetValue((actor, i), out var lease)) FinishSkill(lease, lease.CouldSort ? 0f : -1f);
            skillReplies.Remove((actor, i));
        }
    }

    bool RoomSkillClockRunning()
    {
        for (int i = 0; i < SkillCatalog.Count; i++)
            if (SkillProgress.Cooldown(i) > 0f || SkillProgress.ActiveTime(i) > 0f) return true;
        foreach (var clock in guestClocks.Values)
            if (clock.readyAt > Time.timeAsDouble) return true;
        return false;
    }

    void TickRoomSkills()
    {
        if (!SkillProgress.Ready) return;
        SkillProgress.Tick(Time.deltaTime);
        float now = Time.unscaledTime;
        if (local == host)
        {
            expiredSkills.Clear();
            foreach (var entry in skillLeases)
                if (now >= entry.Value.Deadline) expiredSkills.Add(entry.Key);
            foreach (var key in expiredSkills)
                if (skillLeases.TryGetValue(key, out var lease)) FinishSkill(lease, lease.CouldSort ? 0f : -1f);
            if (now < nextSkillSnapshot) return;
            nextSkillSnapshot = now + 1f;
            bool rowsChanged = publishedRows != SkillProgress.CompletedRows;
            publishedRows = SkillProgress.CompletedRows;
            if (rowsChanged)
                for (int i = 0; i < SkillCatalog.Count; i++) PublishSkill(i);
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
        for (int i = 0; i < SkillCatalog.Count; i++) send(peer, SkillSnapshot(i, peer));
    }

    void PublishSkill(int skill)
    {
        foreach (ulong peer in members) if (peer != local && cursors.ContainsKey(peer)) send(peer, SkillSnapshot(skill, peer));
    }

    CoopCardMessage SkillSnapshot(int skill, ulong peer)
    {
        var timers = GuestTimes(peer, skill);
        return new CoopCardMessage
        {
            Action = CoopCardAction.SkillSnapshot, PhysicalPose = (byte)skill,
            Request = ++snapshotSerial, Revision = skillVersions[skill], Actor = skillUnlockers[skill],
            Position = new Vector3(SkillProgress.Level(skill), timers.x, timers.y),
            Velocity = new Vector3(SkillProgress.CompletedRows, 0f, 0f)
        };
    }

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
