using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class CoopShopCards
{
    const int LiveReplayBatch = 16;
    const int SnapshotReplayBatch = 64;
    const double SnapshotSecondsPerPeer = .00075;

    void PrepareSnapshot(ReplayCursor cursor)
    {
        cursor.SnapshotEnd = revision;
        cursor.SnapshotIndex = 0;
        var snapshot = new List<CoopCardMessage>(states.Count + heldBeforeClaim.Count);
        foreach (var pair in heldBeforeClaim)
            if (pair.Value.Revision > cursor.Sent) snapshot.Add(pair.Value);
        foreach (var state in states.Values)
        {
            if (state.Revision <= cursor.Sent) continue;
            var m = state;
            if (m.Action == CoopCardAction.Flight)
            {
                var pack = layout.AvailablePack(m.Card);
                Transform t = pack ? pack.transform : layout.Cards[m.Card].transform;
                m.Position = t.position;
                m.Rotation = t.rotation;
            }
            snapshot.Add(m);
        }
        snapshot.Sort((a, b) => a.Revision.CompareTo(b.Revision));
        cursor.Snapshot = snapshot;
    }

    void SendCatchup(ulong peer, ReplayCursor cursor)
    {
        if (Time.unscaledTime < cursor.RetryAfter) return;
        while (cursor.SkillUpgradeNotices.Count != 0)
        {
            if (!trySendCatchup(peer, cursor.SkillUpgradeNotices.Peek()))
            {
                cursor.RetryAfter = Time.unscaledTime + .05f;
                return;
            }
            cursor.SkillUpgradeNotices.Dequeue();
        }
        if (revision - Math.Max(cursor.SnapshotEnd, cursor.Acknowledged) > CompactAfter * 8)
        {
            cursor.Sent = cursor.Acknowledged;
            PrepareSnapshot(cursor);
        }
        bool sendingSnapshot = cursor.Sent < cursor.SnapshotEnd;
        int budget = sendingSnapshot ? SnapshotReplayBatch : LiveReplayBatch;
        // Each joining peer gets its own slice. A slow send cannot use the other guests' slices.
        double deadline = sendingSnapshot ? Time.realtimeSinceStartupAsDouble + SnapshotSecondsPerPeer : 0;
        while (budget-- > 0 && cursor.Sent < revision && cursor.Sent - cursor.Acknowledged < ReplayWindow)
        {
            CoopCardMessage next;
            uint sentThrough;
            if (cursor.Sent < cursor.SnapshotEnd)
            {
                var snapshot = cursor.Snapshot;
                while (cursor.SnapshotIndex < snapshot.Count && snapshot[cursor.SnapshotIndex].Revision <= cursor.Sent)
                    cursor.SnapshotIndex++;
                uint skipTo = cursor.SnapshotIndex < snapshot.Count ? snapshot[cursor.SnapshotIndex].Revision - 1 : cursor.SnapshotEnd;
                if (skipTo > cursor.Sent)
                {
                    next = new CoopCardMessage { Action = CoopCardAction.SnapshotSkip, Card = cursor.Stream,
                        Revision = cursor.Sent, Request = skipTo };
                    sentThrough = skipTo;
                }
                else
                {
                    next = snapshot[cursor.SnapshotIndex];
                    next.Snapshot = 1;
                    sentThrough = next.Revision;
                }
            }
            else
            {
                next = history[(int)(cursor.Sent - historyBase)];
                sentThrough = next.Revision;
            }
            if (!trySendCatchup(peer, next))
            {
                // Steam can reject a reliable message when this peer's send buffer is full.
                cursor.RetryAfter = Time.unscaledTime + .05f;
                return;
            }
            cursor.Sent = sentThrough;
            if (sendingSnapshot)
            {
                if (Time.realtimeSinceStartupAsDouble >= deadline) return;
                if (cursor.Sent >= cursor.SnapshotEnd) budget = Math.Min(budget, LiveReplayBatch);
            }
        }
    }

    void TrimAcknowledgedHistory()
    {
        if (history.Count < CompactAfter * 2) return;
        uint trimTo = revision - CompactAfter;
        foreach (var cursor in cursors.Values)
            trimTo = Math.Min(trimTo, Math.Max(cursor.SnapshotEnd, cursor.Acknowledged));
        if (trimTo <= historyBase || trimTo - historyBase < CompactAfter) return;
        history.RemoveRange(0, (int)(trimTo - historyBase));
        historyBase = trimTo;
    }
}
