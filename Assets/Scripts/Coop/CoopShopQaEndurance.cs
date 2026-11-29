#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Profiling;

public partial class CoopShopQaPlayer
{
    static readonly float[] ShopDecks = { .06f, 4.304f, 8.548f, 12.792f };

    void CheckGalleryRoutes(ShopDogArea area)
    {
        var filter = new NavMeshQueryFilter { agentTypeID = ShopDogArea.AgentTypeId, areaMask = 1 };
        var path = new NavMeshPath();
        for (int floor = 1; floor < 3; floor++)
        foreach (float x in new[] { -5.72f, 9.82f })
        {
            Check(area.TryApproach(new Vector3(x, ShopDecks[floor], 8.05f), .8f, out var start),
                "stair base on floor " + (floor + 1) + " x=" + x);
            Check(area.TryApproach(new Vector3(x, ShopDecks[floor + 1], 1.45f), .8f, out var end),
                "stair landing on floor " + (floor + 2) + " x=" + x);
            foreach (bool up in new[] { true, false })
            {
                Check(NavMesh.CalculatePath(up ? start : end, up ? end : start, filter, path)
                    && path.status == NavMeshPathStatus.PathComplete && path.corners.All(p => Mathf.Abs(p.x - x) < 2.5f),
                    $"direct stair route on floor {floor + 1}, x={x}, up={up}: {string.Join(" ", path.corners.Select(p => p.ToString("F1")))}");
            }
        }
    }

    static string SavedDisplays(CoopShopLayout layout) => string.Join("\n", layout.Slots
        .Where(pair => pair.Value.Occupant)
        .Select(pair => pair.Key + " " + layout.CardIds[pair.Value.Occupant]).OrderBy(value => value));

    [Serializable] sealed class LegacySave { public LegacyItem[] items; }
    [Serializable] sealed class LegacyItem { public string id, slot; public Vector3 position; public bool keyUsed; }

    IEnumerator LegacyRoom()
    {
        BeginPhase("two successive loads of the pre-gallery two-floor checkpoint", 180);
        string path = ResultPath("legacy.json");
        var original = JsonUtility.FromJson<LegacySave>(File.ReadAllText(path));
        for (int load = 1; load <= 2; load++)
        {
            yield return Enter("coop");
            FindAnyObjectByType<CoopBotShop>().enabled = false;
            var room = CoopShopCards.Active;
            Check(room.UseCheckpoint(path, true), "open existing checkpoint on load " + load);
            var layout = room.BotLayout;
            var sources = new HashSet<Guid>();
            var displayed = new List<WorldCard>();
            int products = 0;
            foreach (var item in original.items)
            {
                if (item.keyUsed) continue;
                var id = Guid.Parse(item.id);
                Check(layout.Cards.TryGetValue(id, out var card), "missing legacy card " + id);
                if (!string.IsNullOrEmpty(item.slot))
                {
                    Check(layout.Slots[Guid.Parse(item.slot)].Occupant == card, "legacy slot " + item.slot);
                    displayed.Add(card);
                    continue;
                }
                Check(Vector3.Distance(card.transform.position, item.position) < .10f, "restored ground pose " + id);
                if (!layout.SourcePack(id, out Guid pack)) continue;
                Check(card.Definition.IsJapanese && !layout.UnconsumedPack(pack), "Japanese product and consumed source");
                sources.Add(pack);
                products++;
            }
            Check(displayed.Count == 3 && displayed.Any(c => !c.UsesPsaSlab) &&
                displayed.Any(c => c.UsesPsaSlab && !c.IsJapanesePsa) && displayed.Any(c => c.IsJapanesePsa),
                "regular and both PSA collections on their original displays");
            Check(sources.Count == 1 && products == 5 && CardDimensions.MaxHandSize == 12,
                "complete Japanese pack and shared capacity");
            Check(room.FlushCheckpoint(), "write legacy checkpoint on load " + load);
            Record("load " + load + " restored three displays, five Japanese products, loose card and shared capacity");
            yield return Leave();
        }
    }

    IEnumerator FourFloorEndurance()
    {
        BeginPhase("four-floor navigation and one hour of bot play", 3770);
        yield return Enter("coop");
        var area = FindAnyObjectByType<ShopDogArea>();
        var bots = FindAnyObjectByType<CoopBotShop>();
        var agents = bots.GetComponentsInChildren<NavMeshAgent>();
        var dog = area.GetComponentInChildren<NavMeshAgent>();
        Check(agents.Length == 3 && dog, "four navigation agents");
        CheckGalleryRoutes(area);
        var actors = agents.Concat(new[] { dog }).ToArray();
        var visits = new int[actors.Length];
        var save = ResultPath("endurance-room.json");
        Check(CoopShopCards.Active.UseCheckpoint(save, false), "start endurance save");
        var body = FindAnyObjectByType<FirstPersonController>();
        body.enabled = false;
        body.GetComponent<CharacterController>().enabled = false;
        var camera = Camera.main;
        var frames = new List<float>(8192);
        var csv = ResultPath("four-floors.csv");
        File.WriteAllText(csv, "minute,deck,frames,p95_ms,p99_ms,max_ms,unity_MiB,managed_MiB,regular,slabs,packs,bot1_floors,bot2_floors,bot3_floors,dog_floors\n");
        // Measure wall time independently of time scale, pauses and QA movement steps.
        double started = Time.realtimeSinceStartupAsDouble;
        for (int minute = 0; minute < 60; minute++)
        {
            int deck = minute % ShopDecks.Length;
            body.transform.position = new Vector3(deck == 0 ? 2.18f : -8.1f, ShopDecks[deck] + .12f, deck == 0 ? -7f : 1.45f);
            camera.transform.LookAt(new Vector3(5f, ShopDecks[deck] + .7f, 7.5f));
            frames.Clear();
            yield return null;
            while (Time.realtimeSinceStartupAsDouble < started + 60d * (minute + 1))
            {
                frames.Add(Time.unscaledDeltaTime * 1000f);
                for (int i = 0; i < actors.Length; i++)
                {
                    float y = actors[i].transform.position.y;
                    for (int floor = 0; floor < ShopDecks.Length; floor++)
                        if (Mathf.Abs(y - ShopDecks[floor]) < .2f) visits[i] |= 1 << floor;
                }
                yield return null;
            }
            Check(frames.Count > 0, "no player updates");
            frames.Sort();
            File.AppendAllText(csv, FormattableString.Invariant($"{minute+1},{deck+1},{frames.Count},{frames[(frames.Count-1)*95/100]:F2},{frames[(frames.Count-1)*99/100]:F2},{frames[frames.Count-1]:F2},{Profiler.GetTotalAllocatedMemoryLong()/1048576},{GC.GetTotalMemory(false)/1048576},{bots.RegularPlacements},{bots.SlabPlacements},{bots.PacksOpened},") + string.Join(",",visits) + "\n");
        }
        bots.enabled = false;
        yield return new WaitForSecondsRealtime(1.5f);
        Check(bots.RegularPlacements > 0 && bots.SlabPlacements > 0 && bots.PacksOpened > 0, "bot jobs finished");
        var net = CoopShopCards.Active;
        string displays = SavedDisplays(net.BotLayout);
        var cards = new HashSet<Guid>(net.BotLayout.Cards.Keys);
        Check(net.FlushCheckpoint(), "save after one hour");
        yield return Leave();
        yield return Enter("coop");
        FindAnyObjectByType<CoopBotShop>().enabled = false;
        net = CoopShopCards.Active;
        Check(net.UseCheckpoint(save, true) && cards.SetEquals(net.BotLayout.Cards.Keys)
            && displays == SavedDisplays(net.BotLayout), "same cards and occupied slots after reload");
        Record("One-hour reload matched " + cards.Count + " card IDs and " + displays.Split('\n').Length + " displays");
        Check(visits.All(mask => mask == 15), "each bot and the dog visited all four floors: "+string.Join(",",visits));
    }
}
#endif
