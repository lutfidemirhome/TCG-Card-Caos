#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

public partial class CoopShopQaPlayer
{
    IEnumerator BusyShop()
    {
        BeginPhase("matching 1080p routes with four participants", 520);
        streamTransport = true;
        if (peer != 1) while (!Exists("busy-loaded")) yield return null;
        yield return EnterFullShop();
        var layout = net.BotLayout;
        if (peer == 1)
        {
            if (mode == "busy-full") RestoreRoomCopy("dense.json");
            WriteMarker("busy-loaded");
        }
        yield return WaitForPeers("loaded");
        var snapshot = JsonUtility.FromJson<LegacySave>(File.ReadAllText(ResultPath("../dense.json")));
        var saved = new HashSet<Guid>(snapshot.items.Select(item => Guid.Parse(item.id)));
        var floorCards = layout.Cards.Where(p => !saved.Contains(p.Key) && !layout.SourcePack(p.Key, out _))
            .OrderBy(p => p.Key).Take(15).ToArray();
        Check(floorCards.Length == 15, "same fifteen loose cards in both stores");
        var booster = FindObjectsByType<WorldBoosterPack>().Single(p =>
            layout.PackId(p, out var id) && layout.Products(id).All(product => !saved.Contains(product)));
        layout.PackId(booster, out var boosterId);
        int placed = layout.Slots.Values.Count(s => s.Occupant);
        Check(placed == (mode == "busy-full" ? snapshot.items.Count(i => !string.IsNullOrEmpty(i.slot)) : 0), "starting shelf occupancy");
        if (peer == 1)
        {
            foreach (int index in new[] { MinorSkillProgress.CapacityPlusTwo, MinorSkillProgress.CapacityPlusThree })
            {
                if (MinorSkillProgress.IsUnlocked(index)) continue;
                var key = FindObjectsByType<WorldMinorSkillKey>().Single(k => k.SkillIndex == index);
                var chest = FindObjectsByType<WorldMinorSkillChest>().Single(c => c.SkillIndex == index);
                StandNear(key.transform.position);
                Check(net.RequestKeyPickup(key), "take capacity key");
                StandNear(chest.transform.position);
                Check(net.RequestKeyUse(chest), "unlock shared capacity");
            }
            foreach (var pair in floorCards)
            {
                bodies[2].position = pair.Value.transform.position;
                Check(net.BotAction(2, CoopCardAction.Take, pair.Key), "guest 2 capacity setup");
            }
            bodies[3].position = booster.transform.position;
            WriteMarker("take-booster");
        }
        if (peer == 3)
        {
            while (!Exists("take-booster")) yield return null;
            StandNear(booster.transform.position);
            Check(localHand.TryPickupPack(booster), "guest 3 takes the pack");
        }
        while (!booster.IsHeld || floorCards.Any(p => !p.Value.IsHeld)) yield return null;
        Check(CardDimensions.MaxHandSize == 15, "shared fifteen-card capacity");
        if (peer == 2) Check(localHand.OccupiedHandSlots == 15, "guest holds all fifteen");
        else Check(bodies[2].GetComponent<CoopAvatarView>().ItemsHeld == 15, "visible fifteen-card hand");

        // Sample the actual treads once. The two walkers use opposite sides of the same staircase.
        var stair = GameObject.Find("Fourth Floor").transform;
        var up = new Vector3[61];
        var down = new Vector3[61];
        for (int i = 0; i < up.Length; i++)
        {
            float t = Mathf.Lerp(.1f, .9f, i / 60f);
            var middle = new Vector3(-5.72f, Mathf.Lerp(ShopDecks[2], ShopDecks[3], t), Mathf.Lerp(6.92f, 2.57f, t));
            for (int lane = 0; lane < 2; lane++)
            {
                var point = middle + Vector3.right * (lane == 0 ? -.40f : .40f);
                var hit = Physics.RaycastAll(point + Vector3.up * .65f, Vector3.down, 1.3f)
                    .Where(h => h.collider.transform.IsChildOf(stair) && h.normal.y > .9f)
                    .OrderBy(h => Mathf.Abs(h.point.y - point.y)).First();
                (lane == 0 ? up : down)[i] = hit.point + Vector3.up * .04f;
            }
        }
        var player = localHand.GetComponent<FirstPersonController>();
        player.enabled = false;
        player.GetComponent<CharacterController>().enabled = false;
        var cam = Camera.main;
        var packSpot = up[60] - Vector3.forward * 1.65f;
        bodies[3].position = packSpot;
        bodies[1].position = up[0] + Vector3.forward * 1.25f;
        void Pose(float t)
        {
            var k = Mathf.RoundToInt(Mathf.PingPong(t / 2.5f, 1f) * 60f);
            bodies[2].SetPositionAndRotation(up[k], Quaternion.LookRotation(Vector3.back));
            bodies[4].SetPositionAndRotation(down[60 - k], Quaternion.identity);
            if (peer == 1) cam.transform.LookAt((up[k] + down[60 - k]) * .5f + Vector3.up * 1.1f);
        }
        Pose(0);
        yield return WaitForPeers("busy-ready");
        var frame = peer == 1 ? RenderTexture.GetTemporary(1920, 1080, 24, RenderTextureFormat.ARGB32) : null;
        var request = new RenderPipeline.StandardRequest { destination = frame };
        var frames = new List<double>(1024);
        var cpu = new List<double>(1024);
        var gpu = new List<double>(1024);
        double previous = Time.realtimeSinceStartupAsDouble;
        void Draw()
        {
            double before = Time.realtimeSinceStartupAsDouble;
            RenderPipeline.SubmitRenderRequest(cam, request);
            var completion = AsyncGPUReadback.Request(frame, 0, 0, 1, 0, 1, 0, 1);
            completion.WaitForCompletion();
            Check(!completion.hasError, "completed GPU render at 1920x1080");
            double now = Time.realtimeSinceStartupAsDouble;
            frames.Add((now - previous) * 1000);
            cpu.Add((before - previous) * 1000);
            gpu.Add((now - before) * 1000);
            previous = now;
        }
        try
        {
            if (peer == 1)
            {
                Application.targetFrameRate = -1;
                for (int i = 0; i < 60; i++) { Draw(); yield return null; }
                WriteMarker("busy-start", DateTime.UtcNow.AddSeconds(1).Ticks.ToString());
            }
            while (!Exists("busy-start")) yield return null;
            var start = new DateTime(long.Parse(File.ReadAllText(ResultPath("busy-start"))), DateTimeKind.Utc);
            while (DateTime.UtcNow < start) yield return null;
            previous = Time.realtimeSinceStartupAsDouble;
            frames.Clear(); cpu.Clear(); gpu.Clear();
            bool opening = false, collected = false;
            float seconds;
            while ((seconds = (float)(DateTime.UtcNow - start).TotalSeconds) < 12f)
            {
                Pose(seconds);
                if (peer == 3 && seconds > 1 && !opening)
                {
                    Check(localHand.TryOpenHeldPackFromInput(), "open pack while walkers cross");
                    opening = true;
                }
                if (peer == 3 && localHand.IsAwaitingRevealCollect && !collected)
                {
                    localHand.RequestRevealCollect();
                    collected = true;
                }
                if (peer == 1) Draw();
                yield return null;
            }
            if (peer == 1)
            {
                Check(frames.Count >= 120, "at least 120 rendered frames");
                var report = new List<string> { "metric,frames,p50_ms,p95_ms,p99_ms,max_ms" };
                void Report(string label, List<double> sample)
                {
                    sample.Sort();
                    int n = sample.Count - 1;
                    report.Add(FormattableString.Invariant($"{label},{n + 1},{sample[n / 2]:F2},{sample[n * 95 / 100]:F2},{sample[n * 99 / 100]:F2},{sample[n]:F2}"));
                }
                Report("completed-frame", frames);
                Report("between-draws", cpu);
                Report("render-and-readback", gpu);
                File.WriteAllLines(ResultPath("frames-1080p.csv"), report);
            }
            if (peer == 3) Check(collected && localHand.OccupiedHandSlots == 5, "guest collected five cards during sample");
            Check(layout.Products(boosterId).All(id => layout.Cards.ContainsKey(id)), "pack resolved on every peer");
            Record($"{placed} occupied slots, fifteen-card hand, opened booster, two walkers crossed four times.");
            if (placed > 0 && peer == 1)
            {
                var distant = layout.Slots.Values.Select(s => s.Occupant).Where(c => c && !c.UsesPsaSlab)
                    .SelectMany(c => c.GetComponentsInChildren<MeshRenderer>())
                    .Where(r => r.sharedMaterial && r.sharedMaterial.name.StartsWith("World card atlas", StringComparison.Ordinal))
                    .ToArray();
                Check(distant.Length > 0, "distant display cards batched");
                var renderer = distant[0];
                var print = renderer.GetComponentInParent<WorldCard>();
                var cameraTransform = cam.transform;
                cameraTransform.position = renderer.bounds.center + print.transform.forward * .75f;
                cameraTransform.LookAt(renderer.bounds.center);
                for (int i = 0; i < 35; i++) yield return null;
                Check(renderer.sharedMaterial.GetTexture("_BaseMap") == print.Definition.FrontTexture, "near shelf uses original print");
                Record($"{distant.Length} distant shelf faces used the atlas. Close view used the original texture for {print.name}.");
                int expectedItems = net.QaCaptureCheckpoint();
                Check(expectedItems >= placed, "dense snapshot includes all shelved cards");
                var captures = new List<string> { "sample,items,capture_ms,allocated_bytes" };
                for (int sample = 1; sample <= 7; sample++)
                {
                    yield return null;
                    long allocated = GC.GetAllocatedBytesForCurrentThread();
                    double began = Time.realtimeSinceStartupAsDouble;
                    int items = net.QaCaptureCheckpoint();
                    double ms = (Time.realtimeSinceStartupAsDouble - began) * 1000;
                    long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
                    Check(items == expectedItems, "checkpoint item count stayed stable");
                    // Some Mono players do not expose the per-thread allocation counter.
                    string allocatedBytes = bytes > 0 ? bytes.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
                    captures.Add(FormattableString.Invariant($"{sample},{items},{ms:F3},{allocatedBytes}"));
                }
                File.WriteAllLines(ResultPath("checkpoint-capture.csv"), captures);
            }
            yield return WaitForPeers("busy-finished");
        }
        finally { if (frame) RenderTexture.ReleaseTemporary(frame); }
    }
}
#endif
