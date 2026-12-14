using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// Only immutable identifiers are shared over the network. Unity instance IDs, object
// enumeration order and printed card names can all differ between players.
internal sealed class CoopShopLayout
{
    public readonly Dictionary<Guid, WorldCard> Cards;
    public readonly Dictionary<WorldCard, Guid> CardIds;
    public readonly Dictionary<Guid, DisplaySlot> Slots;
    public readonly Dictionary<Component, Guid> SlotIds;
    readonly Dictionary<Guid, CardDefinition> packContents = new Dictionary<Guid, CardDefinition>();
    readonly Dictionary<Guid, Guid> sourcePacks = new Dictionary<Guid, Guid>();
    readonly Dictionary<WorldBoosterPack, Guid[]> packKeys = new Dictionary<WorldBoosterPack, Guid[]>();
    readonly Dictionary<Guid, Guid[]> products = new Dictionary<Guid, Guid[]>();
    readonly Dictionary<Guid, WorldBoosterPack> packs = new Dictionary<Guid, WorldBoosterPack>();
    readonly Dictionary<Guid, WorldCard> previews = new Dictionary<Guid, WorldCard>();

    internal Dictionary<Guid, WorldBoosterPack>.KeyCollection AvailablePackIds => packs.Keys;

    public CoopShopLayout()
    {
        using var hash = SHA256.Create();
        var maps = UnityEngine.Object.FindObjectsByType<CoopSceneIdentities>();
        int authoredCount = 0;
        foreach (var map in maps) authoredCount += map.EntryCount;
        var authored = new Dictionary<Transform, Guid>(authoredCount);
        foreach (var map in maps) map.CopyTo(authored);

        Guid SceneKey(Transform target) => authored.TryGetValue(target, out var id) ? id : LegacySceneKey(hash, target);

        var cards = UnityEngine.Object.FindObjectsByType<WorldCard>();
        Cards = new Dictionary<Guid, WorldCard>(cards.Length);
        CardIds = new Dictionary<WorldCard, Guid>(cards.Length);
        var seen = new HashSet<Guid>(cards.Length);
        var repeated = new HashSet<Guid>();
        var persistentIds = new Guid[cards.Length];
        for (int i = 0; i < cards.Length; i++)
        {
            // An object without PersistentId only has a path fallback, which cannot be a GUID.
            if (!cards[i].TryGetComponent<PersistentId>(out var source)) continue;
            source.EnsureAssigned();
            if (Guid.TryParse(source.Value, out var id))
            {
                persistentIds[i] = id;
                if (!seen.Add(id)) repeated.Add(id);
            }
        }
        for (int i = 0; i < cards.Length; i++)
        {
            var card = cards[i];
            if (card.IsPackReveal) continue;
            if (!authored.TryGetValue(card.transform, out var id))
            {
                id = persistentIds[i];
                if (id == Guid.Empty || repeated.Contains(id)) id = LegacySceneKey(hash, card.transform);
            }
            AddCard(id, card);
        }
        var regularSlots = UnityEngine.Object.FindObjectsByType<CardShelfSlot>();
        var psaSlots = UnityEngine.Object.FindObjectsByType<PsaCabinetSlot>();
        int slotCount = regularSlots.Length + psaSlots.Length;
        Slots = new Dictionary<Guid, DisplaySlot>(slotCount);
        SlotIds = new Dictionary<Component, Guid>(slotCount);
        foreach (var slot in regularSlots)
            AddSlot(SceneKey(slot.transform), slot, new DisplaySlot(slot, null));
        foreach (var slot in psaSlots)
            AddSlot(SceneKey(slot.transform), slot, new DisplaySlot(null, slot));
        foreach (var pack in UnityEngine.Object.FindObjectsByType<WorldBoosterPack>())
        {
            var contents = pack.PeekPreRolledContents();
            if (contents == null || contents.Count == 0) continue;
            Guid source = SceneKey(pack.transform);
            var keys = new Guid[contents.Count];
            for (int i = 0; i < keys.Length; i++)
            {
                keys[i] = Hash(hash, source.ToString("N") + "/" + i.ToString(CultureInfo.InvariantCulture));
                packContents.Add(keys[i], contents[i]);
                sourcePacks.Add(keys[i], source);
            }
            packKeys.Add(pack, keys);
            products.Add(source, keys);
            packs.Add(source, pack);
        }
    }

    public static Guid LegacySceneKey(HashAlgorithm hash, Transform t)
    {
        Vector3 p = t.position;
        // Several copies of a shelf prefab can have identical hierarchy names.
        string path = PersistentId.BuildPathFallback(t) + string.Format(CultureInfo.InvariantCulture,
            "@{0},{1},{2}", Mathf.RoundToInt(p.x * 1000), Mathf.RoundToInt(p.y * 1000), Mathf.RoundToInt(p.z * 1000));
        return Hash(hash, path);
    }

    static Guid Hash(HashAlgorithm hash, string value)
    {
        var digest = hash.ComputeHash(Encoding.UTF8.GetBytes(value));
        var bytes = new byte[16];
        Array.Copy(digest, bytes, bytes.Length);
        return new Guid(bytes);
    }

    void AddCard(Guid id, WorldCard card)
    {
        Cards.Add(id, card);
        CardIds.Add(card, id);
    }

    void AddSlot(Guid key, Component component, DisplaySlot slot)
    {
        Slots.Add(key, slot);
        SlotIds.Add(component, key);
    }

    internal readonly struct DisplaySlot
    {
        readonly CardShelfSlot regular;
        readonly PsaCabinetSlot psa;
        public DisplaySlot(CardShelfSlot regular, PsaCabinetSlot psa) { this.regular = regular; this.psa = psa; }
        public Vector3 Position
        {
            get
            {
                if (regular) return regular.transform.position;
                psa.GetPlacementPose(out var position, out _);
                return position;
            }
        }
        public WorldCard Occupant => regular ? regular.OccupiedCard : psa.OccupiedCard;
        public bool IsRegular => regular != null;
        public bool Accepts(WorldCard card) => card && (regular ? !card.UsesPsaSlab : psa.AcceptsPsaCard(card));
        public bool CanPlace(WorldCard card) => Accepts(card) && (regular ? regular.IsEmpty : psa.IsEmpty);
        public bool CorrectFor(WorldCard card) => regular ? regular.GetComponentInParent<CardShelf>().IsCorrectPlacement(card, regular) : psa.IsCorrectPlacement(card);
        public bool CanAutoshelve(WorldCard card) => CorrectFor(card) &&
            (regular || psa.GetComponentInParent<PsaCabinet>() is PsaCabinet cabinet && !cabinet.ContainsSkillPrint(card));

        public void Restore(WorldCard card, HashSet<CardShelf> changedShelves)
        {
            CardGroundStack.Untrack(card, restoringRoomPlacement: true);
            if (regular)
            {
                var shelf = regular.GetComponentInParent<CardShelf>();
                regular.RestoreOccupiedCard(card, shelf.SurfacePadding, shelf.IsCorrectPlacement(card, regular), false);
                changedShelves.Add(shelf);
            }
            else psa.RestoreOccupiedCard(card, false);
        }

        public void Place(WorldCard card, bool playSound)
        {
            if (regular) regular.GetComponentInParent<CardShelf>().PlaceCoopCard(card, regular, playSound);
            else psa.PlaceCoopCard(card, playSound);
        }

        public void Remove(WorldCard card)
        {
            if (regular)
            {
                if (card.IsFlyingToShelf) regular.GetComponentInParent<CardShelf>().CancelCoopFlight(card);
                regular.ClearIfMatches(card);
            }
            else psa.RemoveCoopCard(card);
        }
    }

    public void BindReveal(WorldBoosterPack pack, int index, WorldCard preview)
    {
        if (packKeys.TryGetValue(pack, out var keys) && index >= 0 && index < keys.Length)
            previews[keys[index]] = preview;
    }

    public bool TryGetPreviewId(WorldCard preview, out Guid id)
    {
        foreach (var pair in previews)
            if (pair.Value == preview) { id = pair.Key; return true; }
        id = default;
        return false;
    }

    public bool HasPreview(Guid id) => previews.ContainsKey(id);
    public bool TakePreview(Guid id, out WorldCard card) => previews.Remove(id, out card);
    public void DiscardPreview(Guid id) => previews.Remove(id);

    public bool SourcePack(Guid id, out Guid pack) => sourcePacks.TryGetValue(id, out pack);
    public bool CanRestorePlacement(Guid cardId, Guid slotId)
    {
        if (!Slots.TryGetValue(slotId, out var slot)) return false;
        if (Cards.TryGetValue(cardId, out var card)) return slot.Accepts(card);
        // Unopened packs cannot be shelved. Their individual products are regular cards.
        return slot.IsRegular && packContents.ContainsKey(cardId);
    }
    public Guid[] Products(Guid source) => products[source];
    public bool PackId(WorldBoosterPack pack, out Guid id)
    {
        id = default;
        return !ReferenceEquals(pack, null) && packKeys.TryGetValue(pack, out var keys) && SourcePack(keys[0], out id);
    }
    public bool UnconsumedPack(Guid id) => packs.ContainsKey(id);
    public WorldBoosterPack AvailablePack(Guid id) => packs.TryGetValue(id, out var pack) ? pack : null;

    public void ConsumePack(Guid source)
    {
        if (!packs.TryGetValue(source, out var pack)) return;
        packs.Remove(source);
        if (!pack || pack.State == WorldBoosterPack.PackState.Opening) return;
        if (PlayerCardHand.Instance) PlayerCardHand.Instance.ClearHeldPackReference(pack);
        pack.gameObject.SetActive(false);
        UnityEngine.Object.Destroy(pack.gameObject);
    }

    public WorldCard Resolve(Guid id, Vector3 position)
    {
        if (Cards.TryGetValue(id, out var card)) return card;
        if (!packContents.TryGetValue(id, out var definition) || !definition) return null;
        // The opener already has this exact card on screen. Other peers materialize their own copy.
        if (!previews.TryGetValue(id, out card) || !card)
            card = CardFactory.CreateWorldCard(position, Quaternion.identity, definition, 0);
        PersistentId.GetOrCreate(card.gameObject).AssignExisting(id.ToString("N"));
        AddCard(id, card);
        return card;
    }
}
