#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.AI;

public partial class CoopShopQaPlayer
{
    sealed class FinishSeat
    {
        public ulong Id;
        public Transform Body;
        public Vector3 Feet;
        public NavMeshPath Path = new NavMeshPath();
        public int Placed, Packs;
        public float Distance;
    }

    // Plan the sorting order from the actual prints in this shop, including still-sealed
    // contents. Every subsequent move must be accepted by the normal interaction rules.
    static Dictionary<Guid, Component> PlanDisplays(CoopShopLayout layout, WorldBoosterPack[] boosters)
    {
        var regular = layout.Cards.Where(p => !p.Value.UsesPsaSlab).ToDictionary(p => p.Key, p => p.Value.Definition);
        foreach (var pack in boosters)
        {
            Check(layout.PackId(pack, out var source), "unregistered pack " + pack.name);
            var contents = pack.PeekPreRolledContents();
            var ids = layout.Products(source);
            Check(contents.Count == 5 && ids.Length == contents.Count, "fixed pack contents " + source);
            for (int i = 0; i < ids.Length; i++) regular.Add(ids[i], contents[i]);
        }
        var result = new Dictionary<Guid, Component>();
        var shelves = FindObjectsByType<CardShelf>().ToDictionary(s => s.CategoryId);
        foreach (var category in regular.GroupBy(pair => pair.Value.ShelfCategoryId))
        {
            var rows = shelves[category.Key].GetComponentsInChildren<CardShelfSlot>()
                .GroupBy(slot => slot.RowIndex).OrderBy(row => row.Key).ToArray();
            var series = category.GroupBy(p => {
                Check(CardShelfSeries.TryGetSeriesId(p.Value, out var id), p.Value.name);
                return id;
            }).OrderBy(group => group.Key, StringComparer.Ordinal).ToArray();
            Check(rows.Length == series.Length, "series/rows mismatch " + category.Key);
            for (int i = 0; i < rows.Length; i++)
            {
                var spaces = rows[i].ToDictionary(s => s.SlotNumber);
                foreach (var print in series[i])
                {
                    Check(spaces.Remove(print.Value.ShelfSlotNumber, out var slot), "duplicate or surplus print " + print.Value.DefinitionId);
                    result.Add(print.Key, slot);
                }
                Check(spaces.Count == 0, "missing print in " + series[i].Key);
            }
        }
        var slabs = layout.Cards.Where(p => p.Value.UsesPsaSlab).ToArray();
        Check(slabs.Select(p => (p.Value.PsaSet, p.Value.PsaSlotNumber, p.Value.PsaVariantIndex)).Distinct().Count() == slabs.Length, "duplicate PSA print");
        foreach (var group in FindObjectsByType<PsaCabinetSlot>().GroupBy(slot => slot.SlotNumber))
        {
            var cards = slabs.Where(p => p.Value.PsaSlotNumber == group.Key)
                .OrderBy(p => p.Value.PsaSet).ThenBy(p => p.Value.PsaVariantIndex).ToArray();
            var slots = group.OrderBy(s => layout.SlotIds[s]).ToArray();
            Check(cards.Length == slots.Length, "PSA count mismatch for " + group.Key);
            for (int i = 0; i < cards.Length; i++) result.Add(cards[i].Key, slots[i]);
        }
        Check(result.Count == layout.Slots.Count && result.Values.Distinct().Count() == result.Count, "inventory/slot bijection");
        return result;
    }

    // Fast-forward along a complete route on the real shop NavMesh, including its
    // staircase corners. Sample short steps and present each section before interacting.
    static bool TryShopRoute(FinishSeat seat, ShopDogArea area, Vector3 target, bool pickup)
    {
        var filter = new NavMeshQueryFilter { agentTypeID = ShopDogArea.AgentTypeId, areaMask = 1 };
        for (int attempt = 0; attempt <= 128; attempt++)
        {
            float angle = (attempt - 1) * Mathf.PI / 16f;
            float radius = attempt == 0 ? 0f : 1f + (attempt - 1) / 32;
            var sample = target + radius * new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
            if (!area.TryApproach(sample, 2.1f, out var stand)) continue;
            var eye = stand + Vector3.up * 1.55f;
            var aim = target - eye;
            if (aim.magnitude > 4.45f || InteractionOcclusion.IsOccluded(new Ray(eye, aim.normalized), aim.magnitude, 4.5f, pickup)) continue;
            if (NavMesh.CalculatePath(seat.Feet, stand, filter, seat.Path) && seat.Path.status == NavMeshPathStatus.PathComplete) return true;
        }
        return false;
    }

    IEnumerator WalkToItem(FinishSeat seat, ShopDogArea area, Vector3 target, bool pickup)
    {
        Check(TryShopRoute(seat, area, target, pickup), $"actor {seat.Id} has no walkable interaction route from {seat.Feet:F2} to {target:F2}, pickup={pickup}");
        float sinceFrame = 0f;
        foreach (var corner in seat.Path.corners)
        {
            var heading = corner - seat.Feet;
            var flat = Vector3.ProjectOnPlane(heading, Vector3.up);
            if (flat.sqrMagnitude > .01f) seat.Body.rotation = Quaternion.LookRotation(flat);
            float remaining = heading.magnitude;
            while (remaining > .001f)
            {
                float step = Mathf.Min(remaining, .75f);
                seat.Feet = Vector3.MoveTowards(seat.Feet, corner, step);
                seat.Body.position = seat.Feet;
                remaining -= step;
                seat.Distance += step;
                sinceFrame += step;
                if (sinceFrame >= 18f) { sinceFrame = 0; yield return null; }
            }
        }
        var towards = Vector3.ProjectOnPlane(target - seat.Feet, Vector3.up);
        if (towards.sqrMagnitude > .001f) seat.Body.rotation = Quaternion.LookRotation(towards);
        if (seat.Id == 1) Camera.main.transform.LookAt(target);
    }

    static IEnumerator AwaitShopAction(Func<bool> done, string context)
    {
        float until = Time.realtimeSinceStartup + 22f;
        while (!done())
        {
            Check(Time.realtimeSinceStartup < until, "interaction timed out: " + context);
            yield return null;
        }
    }

    IEnumerator SortWithSeat(FinishSeat seat, ShopDogArea area, CoopShopCards room,
        WorldBoosterPack[] packs, Guid[] loose, Dictionary<Guid, Component> assigned)
    {
        var layout = room.BotLayout;
        var hand = PlayerCardHand.Instance;
        bool local = seat.Id == 1;
        int index = (int)seat.Id - 1;
        var carry = new List<Guid>();
        IEnumerator PlaceHand()
        {
            yield return AwaitShopAction(() => carry.All(id => layout.Cards[id].IsHeld), "cards reaching actor " + seat.Id);
            while (carry.Count > 0)
            {
                Guid id = local ? layout.CardIds[hand.SelectedHeldCard] : carry[carry.Count - 1];
                Check(carry.Remove(id), "selected a card outside this hand " + id);
                var card = layout.Cards[id];
                var component = assigned[id];
                Guid key = layout.SlotIds[component];
                var slot = layout.Slots[key];
                yield return WalkToItem(seat, area, slot.Position, false);
                Check(slot.CanPlace(card) && slot.CorrectFor(card), "incompatible or occupied slot for " + card.name);
                bool accepted = local ? room.RequestShelf(card, component) : room.BotAction(seat.Id, CoopCardAction.Shelve, id, key);
                Check(accepted, "placement denied for actor " + seat.Id + " " + card.name);
                seat.Placed++;
            }
        }
        for (int i = index; i < packs.Length; i += 4)
        {
            var pack = packs[i];
            Check(layout.PackId(pack, out var source), "missing pack");
            var products = layout.Products(source);
            yield return WalkToItem(seat, area, pack.transform.position, true);
            Check(local ? hand.TryPickupPack(pack) : room.BotAction(seat.Id, CoopCardAction.Take, source), "pack pickup " + source);
            yield return AwaitShopAction(() => pack.IsHeld, "pack reaching actor " + seat.Id);
            if (local)
            {
                Check(hand.TryOpenHeldPackFromInput(), "host opens pack");
                yield return AwaitShopAction(() => hand.IsAwaitingRevealCollect, "pack reveal");
                hand.RequestRevealCollect();
                yield return AwaitShopAction(() => !hand.IsOpeningPack, "pack collection");
            }
            else
            {
                Check(room.BotAction(seat.Id, CoopCardAction.OpenPack, source), "bot opens pack");
                Check(room.BotAction(seat.Id, CoopCardAction.Collect, products[0]), "bot collects five cards");
            }
            carry.AddRange(products);
            seat.Packs++;
            yield return PlaceHand();
        }
        const int batch = 8;
        Check(batch <= CardDimensions.MaxHandSize, "batch exceeds available hand");
        for (int start = index * batch; start < loose.Length; start += 4 * batch)
        {
            for (int i = start; i < Mathf.Min(start + batch, loose.Length); i++)
            {
                Guid id = loose[i];
                var card = layout.Cards[id];
                yield return WalkToItem(seat, area, card.transform.position, true);
                Check(local ? hand.TryPickup(card) : room.BotAction(seat.Id, CoopCardAction.Take, id), $"actor {seat.Id} pickup denied for {card.name} {id}");
                carry.Add(id);
            }
            yield return PlaceHand();
            yield return null;
        }

        // A player who finishes sorting steps clear of the last cabinet, leaving
        // space for teammates to place their last cards and see the full shop.
        yield return WalkToItem(seat, area, new Vector3(2.18f + index * 1.2f, .06f, -4f), false);
        if (local) Camera.main.transform.LookAt(new Vector3(2.18f, 6.15f, 6.85f));
    }

    IEnumerator FinishFullShop()
    {
        BeginPhase("four participants sort the complete shop", 7200);
        yield return Enter("coop");
        var manager = FindAnyObjectByType<CoopBotShop>();
        manager.enabled = false; // The QA itinerary replaces only the random choice of jobs.
        var area = FindAnyObjectByType<ShopDogArea>();
        var room = CoopShopCards.Active;
        var layout = room.BotLayout;
        var player = FindAnyObjectByType<FirstPersonController>();
        var packs = FindObjectsByType<WorldBoosterPack>().OrderBy(p => p.transform.position.y).ThenBy(p => p.transform.position.x).ToArray();
        var assignments = PlanDisplays(layout, packs);
        var loose = layout.Cards.OrderBy(p => p.Value.ShelfCategoryId, StringComparer.Ordinal).ThenBy(p => p.Key).Select(p => p.Key).ToArray();
        Check(layout.Slots.Values.All(s => !s.Occupant) && loose.Length == 9710 && packs.Length == 110 && assignments.Count == 10260, "fresh full shop");
        Record($"Opening inventory: {loose.Length} loose cards, {packs.Length} sealed packs, {assignments.Count} matching slots.");
        if (mode == "dense-seed")
        {
            System.IO.File.WriteAllLines(ResultPath("../plan.tsv"), assignments.Select(pair => pair.Key + "\t" + layout.SlotIds[pair.Value]));
            // Keep one pack sealed for the next session and the busy-shop benchmark.
            packs = packs.Take(packs.Length - 1).ToArray();
        }
        // Audit the whole shop before sorting so one inaccessible card cannot hide others.
        Check(area.TryApproach(area.SpawnPoint, 2f, out var entrance), "entrance on navmesh");
        var probe = new FinishSeat { Feet = entrance };
        var inaccessible = new List<string>();
        foreach (var id in loose)
        {
            var card = layout.Cards[id];
            var p = card.transform.position;
            if (TryShopRoute(probe, area, p, true)) continue;
            int mask = CoopActorCollision.EnvironmentMask(Physics.DefaultRaycastLayers & ~CardLayers.WorldCardMask);
            var props = Physics.OverlapSphere(p, .16f, mask, QueryTriggerInteraction.Ignore);
            var names = string.Join(" | ", props.Select(c => c.name).Distinct());
            inaccessible.Add(FormattableString.Invariant($"{id}\t{p.x:R}\t{p.y:R}\t{p.z:R}\t{card.name}\t{names}"));
        }
        if (inaccessible.Count > 0)
        {
            System.IO.File.WriteAllLines(ResultPath("unreachable-cards.tsv"), inaccessible);
        }
        Check(inaccessible.Count == 0, $"{inaccessible.Count} floor cards have no reachable pickup point. See unreachable-cards.tsv.");
        var bodies = new List<Transform> { player.transform };
        bodies.AddRange(manager.GetComponentsInChildren<NavMeshAgent>().OrderBy(a => a.name).Select(a => a.transform));
        Check(bodies.Count == 4, "host and three bots");
        player.enabled = false;
        player.GetComponent<CharacterController>().enabled = false;
        var seats = new List<FinishSeat>();
        var tasks = new List<Stack<IEnumerator>>();
        for (int i = 0; i < bodies.Count; i++)
        {
            var body = bodies[i];
            Check(area.TryApproach(body.position, 2f, out var feet), "actor spawn on navmesh");
            if (body.TryGetComponent<NavMeshAgent>(out var agent)) agent.ResetPath();
            var seat = new FinishSeat { Id = (ulong)i + 1, Body = body, Feet = feet };
            seats.Add(seat);
            var iterators = new Stack<IEnumerator>();
            iterators.Push(SortWithSeat(seat, area, room, packs, loose, assignments));
            tasks.Add(iterators);
        }
        Application.targetFrameRate = -1;
        Time.captureDeltaTime = .1f;
        Time.timeScale = 4f;
        int nextReport = 100;
        while (tasks.Any(t => t.Count > 0))
        {
            if (CabinetTutorialView.ConsumesInput)
            {
                var tutorial = FindAnyObjectByType<CabinetTutorialView>();
                if (tutorial && GamePause.IsPaused) Invoke(tutorial, "Dismiss");
            }
            foreach (var task in tasks)
                while (task.Count > 0)
                {
                    var action = task.Peek();
                    if (!action.MoveNext()) { task.Pop(); continue; }
                    if (action.Current is IEnumerator child) { task.Push(child); continue; }
                    break;
                }
            room.Tick();
            int total = seats.Sum(s => s.Placed);
            if (mode == "dense-seed" && total >= 9747)
            {
                Check(room.UseCheckpoint(ResultPath("../dense.json"), false), "save the 95% shop");
                Record($"Saved {total} placements from real play, {seats.Sum(s=>s.Packs)} packs opened.");
                Time.captureDeltaTime = 0;
                Time.timeScale = 1f;
                yield break;
            }
            if (total >= nextReport)
            {
                Record($"Accepted {total} placements, {seats.Sum(s=>s.Packs)} packs, {seats.Sum(s=>s.Distance):F0} m along shop routes.");
                nextReport = total + 400;
            }
            yield return null;
        }
        BeginPhase("verify actual occupancy, empty floor, HUD and visible ending", 90);
        yield return AwaitShopAction(() => layout.Slots.Values.All(s => s.Occupant && !s.Occupant.IsFlyingToShelf), "final placement flights");
        var seated = new HashSet<WorldCard>();
        foreach (var slot in layout.Slots.Values)
            Check(slot.CorrectFor(slot.Occupant) && seated.Add(slot.Occupant), "wrong or duplicate card on final display");
        var world = FindObjectsByType<WorldCard>();
        Check(world.Length == seated.Count && world.All(c => seated.Contains(c) && !c.IsInHand), "surplus world or held cards");
        Check(FindObjectsByType<WorldBoosterPack>().Length == 0 && PlayerCardHand.Instance.OccupiedHandSlots == 0, "pack or held item left");
        var progress = GameProgressCounter.Capture();
        Check(progress.cardsPlaced == 10260 && progress.cabinetsCompleted == 186 && GameCompleteView.IsComplete(progress), "incomplete final progress");
        var ending = FindAnyObjectByType<GameCompleteView>();
        yield return AwaitShopAction(() => ending && ending.transform.Find("Panel").gameObject.activeInHierarchy, "visible game completion panel");
        var hud = FindAnyObjectByType<InGameHudView>();
        string Counter(string label) => hud.transform.Find("Panel_TopLeft/" + label).GetComponent<TMP_Text>().text;
        Check(Counter("CardsValue") == "10260 / 10260" && Counter("ShelvesValue") == "186 / 186", "final visible HUD totals");
        // Count each actual cabinet independently of the HUD totals. Keep the per-cabinet
        // results so an incorrect language, missing variant or incomplete row can be located.
        var audit = new List<string> { "Floor\tType\tCabinet\tSlots\tOccupied\tCorrect" };
        int galleryCabinets = 0, galleryCards = 0;
        void Audit(Component cabinet, string type, string name, int slots, int occupied, int correct)
        {
            Check(slots > 0 && occupied == slots && correct == slots, "incomplete cabinet " + name);
            int floor = 1;
            while (floor < ShopDecks.Length && cabinet.transform.position.y >= ShopDecks[floor] - .4f) floor++;
            audit.Add($"{floor}\t{type}\t{name}\t{slots}\t{occupied}\t{correct}");
        }
        foreach (var shelf in FindObjectsByType<CardShelf>().OrderBy(s => s.CategoryId, StringComparer.Ordinal))
        {
            int correct = shelf.CountCorrectlyPlacedCards();
            Audit(shelf, "TCG", shelf.CategoryId, shelf.CountPlaceableSlots(), shelf.CountOccupiedSlots(), correct);
            if (shelf.GetComponentsInParent<Transform>().Any(t => t.name == "Japanese wall cabinets"))
            {
                galleryCabinets++;
                galleryCards += correct;
            }
        }
        foreach (var cabinet in FindObjectsByType<PsaCabinet>().OrderBy(c => c.name, StringComparer.Ordinal))
            Audit(cabinet, "PSA", cabinet.name, cabinet.CountPlaceableSlots(), cabinet.CountOccupiedSlots(), cabinet.CountCorrectlyPlacedCards());
        Check(audit.Count - 1 == 186 && galleryCabinets == 79 && galleryCards == 4780, "cabinet and Japanese gallery totals");
        System.IO.File.WriteAllLines(ResultPath("cabinets.tsv"), audit);
        Record($"Verified Japanese gallery: {galleryCabinets} cabinets and {galleryCards} correctly placed cards.");
        SaveBackgroundFrame(ResultPath("complete-shop.png"));
        Record($"Verified {seated.Count} unique occupied slots, {world.Count(c=>c.UsesPsaSlab)} PSA, no leftover cards or packs, visible ending. Per actor: " +
            string.Join(", ", seats.Select(s => $"{s.Id}={s.Placed} cards/{s.Packs} packs")));
        Time.captureDeltaTime = 0;
        Time.timeScale = 1f;
    }
}
#endif
