using UnityEngine;

public sealed partial class CoopShopCards
{
    GameProgressCounter.Snapshot? sharedProgress;
    CoopCardMessage? pendingProgress;
    uint progressRevision;
    float nextProgress;
    ulong lastWorldRevision;
    int lastRows = -1;
    int hostJoinRows = -1;
    bool hostJoinedComplete;
    ulong observedGoals;

    void ObserveGoals(int joinRows, bool joinedComplete, int rows, bool complete)
    {
        ulong earned = SteamSkillAchievements.CrossedGoals(joinRows, joinedComplete, rows, complete);
        ulong added = earned & ~observedGoals;
        observedGoals |= earned;
        SteamSkillAchievements.NotifyCoopGoals(added);
    }

    public bool TryGetProgress(out GameProgressCounter.Snapshot value)
    {
        value = sharedProgress.GetValueOrDefault();
        return local != host && sharedProgress.HasValue;
    }

    void TickProgress()
    {
        if (local != host) return;
        int rows = SkillProgress.CompletedRows;
        if (rows == lastRows && Time.unscaledTime < nextProgress &&
            (lastWorldRevision == GameProgressCounter.Revision || Time.unscaledTime < nextProgress - .8f)) return;
        lastRows = rows;
        lastWorldRevision = GameProgressCounter.Revision;
        nextProgress = Time.unscaledTime + 1f;
        var m = ProgressMessage();
        bool complete = (m.PhysicalPose & 1) != 0;
        if (SkillProgress.Ready)
        {
            if (hostJoinRows < 0) { hostJoinRows = (int)m.Request; hostJoinedComplete = complete; }
            ObserveGoals(hostJoinRows, hostJoinedComplete, (int)m.Request, complete);
        }
        foreach (ulong id in members)
            if (id != local && cursors.TryGetValue(id, out var cursor)) SendProgress(id, cursor, m);
    }

    void SendProgress(ulong id, ReplayCursor cursor, CoopCardMessage m)
    {
        if (SkillProgress.Ready)
        {
            if (cursor.JoinRows < 0)
            {
                cursor.JoinRows = (int)m.Request;
                cursor.JoinedComplete = (m.PhysicalPose & 1) != 0;
            }
            m.Card = cursor.Stream;
            m.SkillRun = (uint)cursor.JoinRows;
            m.PhysicalPose |= (byte)(cursor.JoinedComplete ? 6 : 4);
        }
        send(id, m);
    }

    CoopCardMessage ProgressMessage()
    {
        var s = GameProgressCounter.Capture();
        return new CoopCardMessage { Action = CoopCardAction.Progress, Revision = revision, Request = (uint)SkillProgress.CompletedRows,
            PhysicalPose = (byte)(GameCompleteView.IsComplete(s) ? 1 : 0),
            Position = new Vector3(s.cardsPlaced, s.shelvesCompleted, s.cabinetsCompleted),
            Velocity = new Vector3(s.totalCards, s.totalShelves, s.totalCabinets) };
    }

    void ReceiveProgress(CoopCardMessage m)
    {
        if (m.Revision < progressRevision) return;
        if (m.Revision > revision)
        {
            // Finish the first advertised snapshot even when new moves keep arriving.
            if (!pendingProgress.HasValue || m.Revision < pendingProgress.Value.Revision) pendingProgress = m;
            return;
        }
        if (pendingProgress.HasValue && pendingProgress.Value.Revision <= m.Revision) pendingProgress = null;
        progressRevision = m.Revision;
        var snapshot = new GameProgressCounter.Snapshot((int)m.Position.x, (int)m.Velocity.x,
            (int)m.Position.y, (int)m.Velocity.y, (int)m.Position.z, (int)m.Velocity.z);
        if (m.Card == stream && (m.PhysicalPose & 4) != 0)
            ObserveGoals((int)m.SkillRun, (m.PhysicalPose & 2) != 0, (int)m.Request, (m.PhysicalPose & 1) != 0);
        if (sharedProgress.HasValue && sharedProgress.Value.Equals(snapshot)) return;
        bool skillsWereReady = SkillsReady;
        if (!sharedProgress.HasValue) RefreshRestoredSigns();
        sharedProgress = snapshot;
        if (!skillsWereReady && SkillsReady) nextSync = 0f;
        GameProgressCounter.InvalidateCache();
    }
}
