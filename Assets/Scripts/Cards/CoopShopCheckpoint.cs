using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

public sealed partial class CoopShopCards
{
    [Serializable] class Checkpoint { public int version; public List<Item> items; public SkillSaveRecord skills; public List<GuestSkillTime> guestTimers; }
    [Serializable] sealed class GuestSkillTime { public ulong actor; public int skill; public float cooldown, active; }
    [Serializable] class Item
    {
        public string id, slot;
        public Vector3 position;
        public Quaternion rotation;
        public ulong placedBy;
        public bool physicalPose;
        public bool keyUsed;
        public ThrownPhysicsSaveState physics;
        // Detached capture data. The writer orders and formats it for the existing save format.
        [NonSerialized] public uint revision;
        [NonSerialized] public Guid cardId;
        [NonSerialized] public Guid? slotId;
    }
    readonly HashSet<CardShelf> restoredShelves = new();
    void RefreshRestoredSigns()
    {
        foreach (var shelf in restoredShelves) CabinetSignCompleteOverlay.Refresh(shelf);
        restoredShelves.Clear();
    }

    string checkpointPath;
    uint savedRevision;
    long savedSkillStamp, pendingSkillStamp;
    long SkillStamp => ((long)SkillProgress.Revision << 32) | skillCheckpointSerial;
    bool checkpointInMotion, checkpointWithTimers;
    float nextTimerCheckpoint;
    bool recoveredBackup;
    float nextCheckpoint;
    Task<string> pendingWrite;
    uint pendingRevision;
    bool pendingMotion, pendingTimers;

    public static string SavePath(ulong owner) => Path.Combine(Application.persistentDataPath, "coop-" + owner + ".json");
    public static bool HasSave(ulong owner) => File.Exists(SavePath(owner)) || File.Exists(SavePath(owner) + ".bak");

    public static DateTime? LastSaveTime(ulong owner)
    {
        string path = SavePath(owner);
        if (!File.Exists(path)) path += ".bak";
        return File.Exists(path) ? File.GetLastWriteTime(path) : (DateTime?)null;
    }

    public bool UseCheckpoint(string path, bool resume)
    {
        if (local != host || string.IsNullOrEmpty(path)) return false;
        if (resume)
        {
            List<(CoopCardMessage message, ThrownPhysicsSaveState physics)> placements = null;
            SkillSaveRecord savedSkills = null;
            List<GuestSkillTime> guestTimers = null;
            foreach (string candidate in new[] { path, path + ".bak" })
            {
                try
                {
                    if (!File.Exists(candidate)) continue;
                    placements = DecodeCheckpoint(File.ReadAllText(candidate), out savedSkills, out guestTimers);
                    if (placements != null) { recoveredBackup = candidate != path; break; }
                }
                catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is UnauthorizedAccessException)
                { Debug.LogWarning("Co-op save: " + ex.Message); }
            }
            if (placements == null) return false;
            foreach (var placement in placements)
            {
                var m = placement.message;
                Commit(m, true);
                if (placement.physics == null || !placement.physics.isSimulating) continue;
                var pack = layout.AvailablePack(m.Card);
                var body = pack ? pack.PhysicsBody : layout.Cards[m.Card].PhysicsBody;
                if (!body) continue;
                body.transform.SetPositionAndRotation(m.Position, m.Rotation);
                placement.physics.Apply(body);
                checkpointInMotion |= !placement.physics.isSleeping;
                if (placement.physics.isSleeping)
                {
                    m.Action = CoopCardAction.Ground;
                    Commit(m);
                }
            }
            RefreshRestoredSigns();
            if (savedSkills != null || CoopSession.InShop) SkillProgress.Restore(savedSkills);
            guestClocks.Clear();
            if (guestTimers != null)
                foreach (var timer in guestTimers)
                    if (timer != null && timer.actor != 0 && timer.actor != host && IsSkill(timer.skill)
                        && SkillProgress.Level(timer.skill) > 0 && timer.cooldown >= 0 && timer.cooldown <= SkillCatalog.MaxCooldown(timer.skill)
                        && timer.active >= 0 && timer.active <= 60)
                        SetGuestTimes(timer.actor, timer.skill, timer.cooldown, timer.active);
        }
        checkpointPath = path;
        savedRevision = resume && !recoveredBackup ? revision : uint.MaxValue;
        // Refresh legacy checkpoints after rebuilding completed rows from the restored placements.
        savedSkillStamp = ~SkillStamp;
        return FlushCheckpoint();
    }

    List<(CoopCardMessage message, ThrownPhysicsSaveState physics)> DecodeCheckpoint(string json, out SkillSaveRecord skills, out List<GuestSkillTime> guestTimers)
    {
        guestTimers = null;
        skills = null;
        var data = JsonUtility.FromJson<Checkpoint>(json);
        if (data == null || (data.version != 1 && data.version != 2) || data.items == null) return null;
        var result = new List<(CoopCardMessage, ThrownPhysicsSaveState)>(data.items.Count);
        var ids = new HashSet<Guid>();
        var slots = new HashSet<Guid>();
        foreach (var item in data.items)
        {
            if (item == null || !Guid.TryParse(item.id, out var id) || id == Guid.Empty || !ids.Add(id)
                || !UnitRotation(item.rotation) || !(item.position.sqrMagnitude < 1e10f)) return null;
            if (keys.ContainsKey(id))
            {
                if (!string.IsNullOrEmpty(item.slot) || (item.physics != null && item.physics.isSimulating) || item.physicalPose) return null;
                result.Add((new CoopCardMessage { Card = id, Action = item.keyUsed ? CoopCardAction.KeyUsed : CoopCardAction.KeyGround,
                    Position = item.position, Rotation = item.rotation }, null));
                continue;
            }
            if (item.keyUsed) return null;
            if (!layout.AvailablePack(id) && !layout.Cards.ContainsKey(id) && !layout.SourcePack(id, out _)) return null;
            var m = new CoopCardMessage { Card = id, Position = item.position, Rotation = item.rotation,
                PhysicalPose = (byte)(item.physicalPose ? 1 : 0), Action = CoopCardAction.Ground };
            if (!string.IsNullOrEmpty(item.slot))
            {
                if (!Guid.TryParse(item.slot, out m.Slot) || !layout.CanRestorePlacement(id, m.Slot) || !slots.Add(m.Slot)) return null;
                m.Action = CoopCardAction.OnShelf;
                m.Actor = item.placedBy;
                m.PlacementCredit = (byte)(item.placedBy == 0 ? 0 : 1);
            }
            if (item.physics != null && item.physics.isSimulating)
            {
                if (m.Action != CoopCardAction.Ground) return null;
                m.Action = CoopCardAction.Flight;
            }
            result.Add((m, item.physics));
        }
        foreach (Guid id in ids)
            if (layout.SourcePack(id, out var pack))
            {
                if (ids.Contains(pack)) return null;
                foreach (Guid sibling in layout.Products(pack)) if (!ids.Contains(sibling)) return null;
            }
        guestTimers = data.guestTimers;
        skills = data.skills;
        return result;
    }

    void TickCheckpoint()
    {
        if (pendingWrite != null)
        {
            if (!pendingWrite.IsCompleted) return;
            FinishPendingWrite();
        }
        if (checkpointPath == null || Time.unscaledTime < nextCheckpoint) return;
        nextCheckpoint = Time.unscaledTime + 4f;
        bool timerRefresh = checkpointWithTimers && (Time.unscaledTime >= nextTimerCheckpoint || !RoomSkillClockRunning());
        if (savedRevision == revision && savedSkillStamp == SkillStamp && !checkpointInMotion && !timerRefresh) return;
        var data = CaptureCheckpoint(out pendingMotion, out pendingTimers);
        string path = checkpointPath;
        bool preserveBackup = recoveredBackup;
        pendingRevision = revision;
        pendingSkillStamp = SkillStamp;
        pendingWrite = Task.Run(() => WriteCheckpoint(path, data, preserveBackup));
    }

    public bool FlushCheckpoint()
    {
        if (pendingWrite != null) FinishPendingWrite();
        if (checkpointPath == null || (savedRevision == revision && savedSkillStamp == SkillStamp && !checkpointInMotion && !checkpointWithTimers)) return true;
        var data = CaptureCheckpoint(out bool moving, out bool timers);
        return RecordWrite(WriteCheckpoint(checkpointPath, data, recoveredBackup), revision, SkillStamp, moving, timers);
    }

    void FinishPendingWrite()
    {
        string error = pendingWrite.GetAwaiter().GetResult();
        pendingWrite = null;
        RecordWrite(error, pendingRevision, pendingSkillStamp, pendingMotion, pendingTimers);
    }

    static string WriteCheckpoint(string path, Checkpoint data, bool preserveBackup)
    {
        try
        {
            // Shelf rows are claimed in placement order. Disk and backup restores use this same order.
            data.items.Sort((a, b) => a.revision.CompareTo(b.revision));
            foreach (var item in data.items)
            {
                item.id = item.cardId.ToString("N");
                item.slot = item.slotId?.ToString("N");
            }
            return SaveFileIO.TryWriteAtomic(path, JsonUtility.ToJson(data), out var error, preserveBackup) ? null : error;
        }
        catch (Exception ex) { return ex.Message; }
    }

    bool RecordWrite(string error, uint writtenRevision, long skillStamp, bool moving, bool timers)
    {
        if (error != null) { Debug.LogError("Co-op save: " + error); return false; }
        savedRevision = writtenRevision;
        savedSkillStamp = skillStamp;
        checkpointInMotion = moving;
        checkpointWithTimers = timers;
        nextTimerCheckpoint = Time.unscaledTime + 30f;
        recoveredBackup = false;
        return true;
    }

#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
    internal int QaCaptureCheckpoint() => CaptureCheckpoint(out _, out _).items.Count;
#endif

    // Read live transforms on the main thread before handing a detached snapshot to the writer.
    Checkpoint CaptureCheckpoint(out bool moving, out bool timers)
    {
        moving = timers = false;
        var data = new Checkpoint { version = 2, items = new List<Item>(states.Count), skills = SkillProgress.Capture() };
        if (data.skills != null)
        {
            // Selection and the currently aimed shelf belong to each individual player.
            data.skills.autoshelving = null;
            for (int i = 0; i < SkillCatalog.Count; i++)
                timers |= data.skills.cooldowns[i] > 0f || data.skills.activeTimes[i] > 0f;
            data.guestTimers = new List<GuestSkillTime>();
            foreach (var entry in guestClocks)
            {
                var time = GuestTimes(entry.Key.actor, entry.Key.skill);
                if (time == Vector2.zero) continue;
                data.guestTimers.Add(new GuestSkillTime { actor = entry.Key.actor, skill = entry.Key.skill, cooldown = time.x, active = time.y });
                timers = true;
            }
            foreach (var entry in skillLeases)
            {
                var lease = entry.Value;
                if (!lease.CouldSort && lease.Taken == 0) continue;
                int skill = entry.Key.skill;
                float cost = SkillCatalog.Cooldown(skill, lease.Level);
                if (lease.Actor == host) data.skills.cooldowns[skill] = cost;
                else data.guestTimers.Add(new GuestSkillTime { actor = lease.Actor, skill = skill, cooldown = cost });
                timers = true;
            }
        }
        foreach (var m in states.Values)
        {
            if (IsKeyState(m.Action))
            {
                var position = m.Action == CoopCardAction.KeyHeld ? DropPosition(m.Actor, m.Position) : m.Position;
                data.items.Add(new Item { cardId = m.Card, revision = m.Revision, position = position,
                    rotation = keys[m.Card].AuthoredRotation, keyUsed = m.Action == CoopCardAction.KeyUsed });
                continue;
            }
            var pack = layout.AvailablePack(m.Card);
            layout.Cards.TryGetValue(m.Card, out var card);
            if (!card && !layout.UnconsumedPack(m.Card)) continue;
            Transform t = pack ? pack.transform : card ? card.transform : null;
            Vector3 p = m.Position;
            Quaternion q = m.Rotation;
            if (t) t.GetPositionAndRotation(out p, out q);
            if (m.Action == CoopCardAction.Held || m.Action == CoopCardAction.PackClaimed)
            {
                p = DropPosition(m.Actor, p);
                q = Quaternion.identity;
            }
            var physics = m.PhysicalPose == 0 ? null : ThrownPhysicsSaveState.Capture(pack ? pack.PhysicsBody : card ? card.PhysicsBody : null);
            moving |= physics != null && !physics.isSleeping;
            data.items.Add(new Item { cardId = m.Card, revision = m.Revision, position = p, rotation = q, physics = physics,
                physicalPose = m.PhysicalPose != 0 && (m.Action == CoopCardAction.Flight || m.Action == CoopCardAction.Ground),
                placedBy = m.Action == CoopCardAction.OnShelf && m.PlacementCredit == 1 ? m.Actor : 0,
                slotId = m.Action == CoopCardAction.OnShelf ? m.Slot : (Guid?)null });
        }
        return data;
    }
}
