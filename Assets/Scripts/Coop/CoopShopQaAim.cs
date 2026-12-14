#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public partial class CoopShopQaPlayer
{
    [Serializable]
    sealed class ShopViewpoint
    {
        public Vector3 feet, target;
        public void Apply()
        {
            var owner = PlayerCardHand.Instance.transform;
            var player = owner.GetComponent<FirstPersonController>();
            player.enabled = false;
            owner.GetComponent<CharacterController>().enabled = false;
            owner.position = feet;
            var camera = Camera.main.transform;
            camera.position = feet + Vector3.up * 1.55f;
            camera.LookAt(target);
            Physics.SyncTransforms();
        }
    }
    // Feed the E edge to the same entry used by Input.GetKeyDown. Selection, occlusion
    // and dispatch still come entirely from the gameplay camera and controller.
    InteractionController reticleController;
    Component Reticle(bool press)
    {
        if (!reticleController) reticleController = FindAnyObjectByType<InteractionController>();
        Invoke(reticleController, "UpdateInteraction", true, press, false);
        return typeof(InteractionController).GetField("_currentTarget", PrivateInstance).GetValue(reticleController) as Component;
    }
    [Serializable] sealed class ReachableSpots { public List<Vector3> feet = new List<Vector3>(); }
    ReachableSpots ReachableAround(Vector3 point, ShopDogArea area)
    {
        var spots = new ReachableSpots();
        Check(area.TryApproach(area.SpawnPoint, 2f, out var start), "entrance floor");
        var path = new UnityEngine.AI.NavMeshPath();
        var filter = new UnityEngine.AI.NavMeshQueryFilter { agentTypeID = ShopDogArea.AgentTypeId, areaMask = 1 };
        for (int i = 0; i < 81; i++)
        {
            float angle = i * Mathf.PI / 8f;
            float radius = i == 0 ? 0f : .6f + (i - 1) / 16 * .65f;
            var desired = point + radius * new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            if (!area.TryApproach(desired, .9f, out var feet)) continue;
            if (UnityEngine.AI.NavMesh.CalculatePath(start, feet, filter, path) && path.status == UnityEngine.AI.NavMeshPathStatus.PathComplete)
                spots.feet.Add(feet);
        }
        return spots;
    }
    ShopViewpoint FindPickupView(Component item, ReachableSpots spots, out WorldCard covering, out ShopViewpoint coverView)
    {
        covering = null;
        coverView = null;
        DismissCabinetHelp();
        var point = item.transform.position;
        foreach (var feet in spots.feet)
        {
            foreach (var offset in new[] { Vector3.zero, item.transform.right * .035f, -item.transform.right * .035f, item.transform.forward * .055f, -item.transform.forward * .055f })
            {
                var view = new ShopViewpoint { feet = feet, target = point + offset };
                view.Apply();
                var hit = Reticle(false);
                if (hit == item) return view;
                if (!covering && hit is WorldCard obstruction && !obstruction.IsInHand &&
                    (obstruction.transform.position - point).sqrMagnitude < .09f)
                {
                    covering = obstruction;
                    coverView = view;
                }
            }
        }
        return null;
    }
    static bool HeldItem(Component item) => item is WorldCard card ? card.IsHeld : ((WorldBoosterPack)item).IsHeld;

    static bool IsRailing(Collider collider)
    {
        for (var t = collider.transform; t; t = t.parent)
            if (t.name.StartsWith("Fence", StringComparison.OrdinalIgnoreCase) ||
                t.name.IndexOf("railing", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    IEnumerator ReticleShop()
    {
        BeginPhase("reticle selection and E in the four-floor store", 180);
        yield return Enter("coop");
        var bots = FindAnyObjectByType<CoopBotShop>();
        bots.enabled = false;
        var room = CoopShopCards.Active;
        var area = FindAnyObjectByType<ShopDogArea>();
        var cards = room.BotLayout.Cards.Values.ToArray();
        var hand = PlayerCardHand.Instance;
        DismissCabinetHelp();
        for (int storey = 1; storey < ShopDecks.Length; storey++)
        {
            float deck = ShopDecks[storey];
            foreach (int direction in new[] { 1, -1 })
            {
                bool checkedCabinet = false;
                foreach (var slot in room.BotLayout.SlotIds.Keys)
                {
                    Vector3 target = slot.transform.position;
                    float offset = (target.y - deck) * direction;
                    if (offset < .15f || offset > 2.8f) continue;
                    Vector3 eye = new Vector3(target.x + .15f, deck - direction * .65f, target.z + .1f);
                    if (!InteractionOcclusion.CrossesCoopFloor(eye, target)) continue;
                    new ShopViewpoint { feet = eye - Vector3.up * 1.55f, target = target }.Apply();
                    var selected = Reticle(false);
                    var tcg = slot.GetComponentInParent<CardShelf>();
                    var psa = slot.GetComponentInParent<PsaCabinet>();
                    Check((!tcg || (reticleController.AimedSkillShelf != tcg && (!selected || selected.GetComponentInParent<CardShelf>() != tcg)))
                        && (!psa || (reticleController.AimedSkillPsaCabinet != psa && (!selected || selected.GetComponentInParent<PsaCabinet>() != psa))),
                        "cabinet behind solid floor " + storey + " is not an interaction target");
                    checkedCabinet = true;
                    break;
                }
                Check(checkedCabinet, "solid floor sightline at storey " + storey + ", direction " + direction);
            }
        }
        Record("upper and lower cabinet targeting blocked across each of the three intermediate decks");
        IEnumerator Pick(Component item, string label)
        {
            DismissCabinetHelp();
            var before = hand.OccupiedHandSlots;
            var view = FindPickupView(item, ReachableAround(item.transform.position, area), out _, out _);
            Check(view != null, label + " has no selectable face: " + item.name + " " + item.transform.position);
            Check(Reticle(false) == item, label + " hover selection");
            Reticle(true);
            while (!HeldItem(item)) { DismissCabinetHelp(); yield return null; }
            Check(hand.OccupiedHandSlots == before + 1, label + " added exactly one item");
            Record(label + " selected " + item.name + " using the reticle and E");
        }
        var prints = cards.Where(c => !c.UsesPsaSlab).OrderBy(c => room.BotLayout.CardIds[c]).ToArray();
        var pile = prints.Take(3).ToArray();
        // Place three known prints in a physical stack in a clear part of the entrance.
        for (int i = 0; i < pile.Length; i++)
            CoopCardFlights.ShowGround(pile[i], new Vector3(2.42f, .075f + i * .012f, 5.10f), Quaternion.identity);
        for (int i = pile.Length - 1; i >= 0; i--) yield return Pick(pile[i], "stack layer " + i);
        var stairs = new Vector3(2.18f, .07f, 5.9f);
        yield return Pick(prints.Where(c => !c.IsInHand).OrderBy(c => (c.transform.position - stairs).sqrMagnitude).First(), "under main stair");
        var shelf = FindObjectsByType<CardShelf>().OrderBy(s => s.transform.position.y).ThenBy(s => s.CategoryId).First();
        yield return Pick(prints.Where(c => !c.IsInHand).OrderBy(c => (c.transform.position - shelf.transform.position).sqrMagnitude).First(), "cabinet base");
        foreach (bool jp in new[] { false, true })
            yield return Pick(cards.First(c => c.UsesPsaSlab && c.IsJapanesePsa == jp), jp ? "Japanese PSA" : "English PSA");
        var booster = FindObjectsByType<WorldBoosterPack>().OrderBy(p => p.transform.position.y).First();
        yield return Pick(booster, "sealed pack");
    }

    IEnumerator ThrowRecovery()
    {
        BeginPhase("throws across store geometry and guest pickup", 420);
        streamTransport = true;
        yield return EnterFullShop();
        int throwsHeard = 0;
        void CountThrow(string cue) { if (cue == GameSoundEffects.Id.CardThrow) throwsHeard++; }
        GameSoundEffects.CueRequested += CountThrow;
        yield return WaitForPeers("throw-ready");
        var layout = net.BotLayout;
        var normal = layout.Cards.OrderBy(p => p.Key).Where(p => !p.Value.UsesPsaSlab).Take(3).Select(p => (Component)p.Value).ToArray();
        var slabs = layout.Cards.OrderBy(p => p.Key).Where(p => p.Value.UsesPsaSlab).ToArray();
        var graded = new Component[] { slabs.First(p => !p.Value.IsJapanesePsa).Value, slabs.First(p => p.Value.IsJapanesePsa).Value, slabs.Last().Value };
        var packs = FindObjectsByType<WorldBoosterPack>().OrderBy(p => { layout.PackId(p, out var id); return id; }).Take(3).ToArray();
        var area = FindAnyObjectByType<ShopDogArea>();
        var states = (Dictionary<Guid, CoopCardMessage>)typeof(CoopShopCards).GetField("states", PrivateInstance).GetValue(net);
        for (int site = 0; site < 3; site++)
            for (int type = 0; type < 3; type++)
            {
                Component item = type == 0 ? normal[site] : type == 1 ? graded[site] : packs[site];
                var card = item as WorldCard;
                Guid id;
                if (card) id = layout.CardIds[card]; else Check(layout.PackId((WorldBoosterPack)item, out id), "pack ID");
                string phase = "throw-" + site + "-" + type;
                int receiver = type + 2;
                int beforeThrow = throwsHeard;
                yield return WaitForPeers(phase + "-listening");
                if (peer == 1)
                {
                    StandNear(item.transform.position);
                    Check(card ? localHand.TryPickup(card) : localHand.TryPickupPack((WorldBoosterPack)item), "take before throw");
                    while (!HeldItem(item)) { DismissCabinetHelp(); yield return null; }
                    ShopViewpoint launch;
                    if (site < 2)
                    {
                        // Inner edge of the upper west gallery. One throw clears the rail,
                        // the other is aimed directly at the railing below hand height.
                        var feet = site == 0 ? new Vector3(-6.8f, ShopDecks[3], -5f) : new Vector3(2.18f, ShopDecks[3], 8.15f);
                        Check(area.TryApproach(feet, .9f, out feet), "upper launch floor");
                        var target = feet + Vector3.right * 4f + Vector3.up * 2.1f;
                        if (site == 1)
                        {
                            var eye = feet + Vector3.up * 1.55f;
                            var colliders = GameObject.Find("Fourth Floor").GetComponentsInChildren<Collider>();
                            var rail = colliders.Where(IsRailing).OrderBy(c => c.bounds.SqrDistance(eye)).FirstOrDefault();
                            Check(rail && rail.bounds.SqrDistance(eye) < 16f, "fourth floor railing beside launch position");
                            var ray = new Ray(eye, (rail.bounds.center - eye).normalized);
                            Check(rail.Raycast(ray, out var face, 5f), "aim hits fourth floor railing");
                            target = face.point;
                            Record("aiming at railing " + rail.name);
                        }
                        launch = new ShopViewpoint { feet = feet, target = target };
                    }
                    else
                    {
                        var shelf = FindObjectsByType<CardShelf>().Where(s => s.transform.position.y < 3f).OrderBy(s => s.CategoryId).First();
                        var target = shelf.GetComponentsInChildren<CardShelfSlot>().OrderBy(s => s.transform.position.y).First().transform.position;
                        var facing = shelf.transform.forward;
                        var aisle = target + facing * 1.4f;
                        Check(area.TryApproach(aisle, 3f, out var feet), "cabinet launch floor");
                        launch = new ShopViewpoint { feet = feet, target = target };
                    }
                    launch.Apply();
                    yield return null;
                    yield return null;
                    Record($"{phase} launch feet={launch.feet:F2}, target={launch.target:F2}");
                    Check(card ? localHand.TryDropSelectedCard() : localHand.TryDropHeldPack(), phase + " throw through player hand");
                }
                while (!states.TryGetValue(id, out var state) || state.Action != CoopCardAction.Ground) yield return null;
                Check(throwsHeard - beforeThrow == (peer == 1 ? 1 : 0), phase + " only the thrower hears the throw");
                var landed = item.transform.position;
                var rotation = item.transform.rotation;
                if (peer == 1)
                {
                    if (site == 0) Check(landed.y < ShopDecks[3] - 2f, "throw cleared upper railing");
                    WriteMarker(phase + "-land", JsonUtility.ToJson(landed));
                    WriteMarker(phase + "-spots", JsonUtility.ToJson(ReachableAround(landed, area)));
                    WriteMarker(phase + "-rotation", JsonUtility.ToJson(rotation));
                }
                while (!Exists(phase + "-rotation")) yield return null;
                var agreed = JsonUtility.FromJson<Vector3>(File.ReadAllText(ResultPath(phase + "-land")));
                Check(Vector3.Distance(agreed, landed) < .075f, phase + " landing mismatch: " + landed + " vs " + agreed);
                var hostRotation = JsonUtility.FromJson<Quaternion>(File.ReadAllText(ResultPath(phase + "-rotation")));
                Check(Quaternion.Angle(hostRotation, rotation) < 4f, phase + " landing rotation mismatch");
                for (int layer = 0; !HeldItem(item); layer++)
                {
                    string turn = phase + "-layer-" + layer;
                    Check(layer < 8, phase + " buried under too many overlapping prints");
                    if (peer == receiver)
                    {
                        var spots = JsonUtility.FromJson<ReachableSpots>(File.ReadAllText(ResultPath(phase + "-spots")));
                        var view = FindPickupView(item, spots, out var cover, out var coverView);
                        Check(view != null || cover, phase + " no selectable face or covering print at " + landed);
                        WriteMarker(turn + "-item", (view != null ? id : layout.CardIds[cover]).ToString());
                        WriteMarker(turn + "-view", JsonUtility.ToJson(view ?? coverView));
                    }
                    while (!Exists(turn + "-view")) yield return null;
                    var pickup = JsonUtility.FromJson<ShopViewpoint>(File.ReadAllText(ResultPath(turn + "-view")));
                    var picking = Guid.Parse(File.ReadAllText(ResultPath(turn + "-item")));
                    Component selected = picking == id ? item : layout.Cards[picking];
                    if (peer == receiver) pickup.Apply(); else bodies[receiver].position = pickup.feet;
                    yield return WaitForPeers(turn + "-poses");
                    if (peer == receiver)
                    {
                        DismissCabinetHelp();
                        Check(Reticle(false) == selected, turn + " visible before E");
                        Reticle(true);
                    }
                    yield return AwaitShopAction(() => HeldItem(selected), turn + " E pickup");
                    yield return WaitForPeers(turn + "-held");
                    if (picking == id) break;
                    Record(phase + " lifted covering print " + picking);
                }
                Check(states[id].Actor == (ulong)receiver, phase + " recovered by guest");
                yield return WaitForPeers(phase + "-recovered");
                Record($"{phase} landed {agreed:F3}; guest {receiver} recovered {item.name}");
            }
        GameSoundEffects.CueRequested -= CountThrow;
    }
}
#endif
