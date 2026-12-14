using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Cabinet shelf that places held cards into author-placed <see cref="CardShelfSlot"/> markers.
/// Look at a board / near a slot while holding a card — yellow outline shows the target seat — press E.
/// </summary>
public class CardShelf : MonoBehaviour, IInteractable
{
    [SerializeField] Transform placementRoot;
    [Tooltip("Legacy fallback when no view ray is available.")]
    [SerializeField] float levelYTolerance = 0.28f;
    [Tooltip("Max distance from the crosshair ray to an empty slot center.")]
    [SerializeField] float slotAimMaxDistance = 0.22f;
    [SerializeField] float surfacePadding = 0.003f;

    [Header("Placement flight")]
    [SerializeField] float shelfFlightDuration = 0.4f;
    [SerializeField] float shelfFlightArcHeight = 0.22f;

    [Header("Cabinet category")]
    [Tooltip("Category asset for this cabinet (id + sign material). When set, overrides Category Id below.")]
    [SerializeField] CardShelfCategoryDefinition categoryDefinition;
    [Tooltip("Only cards with the same Shelf Category Id can be placed here.")]
    [SerializeField] string categoryId = CardShelfCategories.NormalCommon;

    readonly List<CardShelfSlot> _slots = new List<CardShelfSlot>(32);
    readonly Dictionary<CardShelfSlot, int> _resolvedSlotNumbers = new Dictionary<CardShelfSlot, int>(32);
    bool _slotCacheValid;
    readonly List<ProgressSlotState> _progressSlots = new List<ProgressSlotState>(100);
    bool _progressCacheValid, _progressComplete;
    int _progressCorrectCount, _progressSlotsPerRow;
    string _progressCategory;

    struct ProgressSlotState
    {
        public CardShelfSlot Slot;
        public WorldCard Card;
        public string DefinitionId, Category;
        public int RequiredNumber, Row, Number;
        public long PlacementOrder;

        public bool Matches(ProgressSlotState other) =>
            ReferenceEquals(Slot, other.Slot) && ReferenceEquals(Card, other.Card)
            && DefinitionId == other.DefinitionId && Category == other.Category
            && RequiredNumber == other.RequiredNumber && Row == other.Row && Number == other.Number
            && PlacementOrder == other.PlacementOrder;
    }

    struct ShelfFlightEntry
    {
        public WorldCard Card;
        public CardShelfSlot Slot;
        public bool IsCorrect;
    }

    readonly List<ShelfFlightEntry> _shelfFlights = new List<ShelfFlightEntry>(4);
    // Visual feedback only. Saves and skill progression keep their existing completion rules.
    readonly HashSet<int> _celebratedRows = new HashSet<int>();
    bool _celebratedCabinet;

    Vector3 _aimWorldPoint;
    bool _hasAimPoint;
    Ray _aimRay;
    bool _hasAimRay;
    GameObject _placementOutline;
    CardShelfSlot _previewSlot;

    void Awake()
    {
        if (placementRoot == null)
            placementRoot = transform;
        PersistentId.GetOrCreate(gameObject);
        // OnEnable invalidates the cache immediately after Awake. The first
        // shelf query builds it from the active scene, including all its rows.
        if (!CoopSession.InShop) RefreshSlotCache();
    }

    void Start()
    {
        CabinetSignCompleteOverlay.Refresh(this);
    }

    void OnEnable()
    {
        _slotCacheValid = false;
    }

    void OnTransformChildrenChanged()
    {
        _slotCacheValid = false;
    }

    void OnDestroy()
    {
        CabinetCompletionEffect.Cancel(transform);
        DestroyPlacementOutline();
    }

    void OnDisable() => CabinetCompletionEffect.Cancel(transform);

    void LateUpdate()
    {
        if (_shelfFlights.Count == 0)
            return;

        UpdateShelfFlights();
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        _slotCacheValid = false;
        if (categoryDefinition != null && !string.IsNullOrWhiteSpace(categoryDefinition.CategoryId))
            categoryId = categoryDefinition.CategoryId;
    }
#endif

    /// <summary>
    /// Force a topology/numbering rebuild after authoring or changing the runtime slot layout.
    /// Card placement only changes occupancy, so gameplay reads reuse this topology.
    /// </summary>
    public void RefreshSlotCache()
    {
        _slotCacheValid = false;
        _progressCacheValid = false;
        _slots.Clear();
        _resolvedSlotNumbers.Clear();
        GetComponentsInChildren(true, _slots);
        for (int i = 0; i < _slots.Count; i++)
        {
            CardShelfSlot slot = _slots[i];
            if (slot == null)
                continue;

            slot.SyncIndicesFromHierarchy();
            if (!slot.gameObject.activeInHierarchy)
            {
                _slots[i] = null;
            }
        }

        _slots.RemoveAll(slot => slot == null);
        RebuildResolvedSlotNumbers();
        _slotCacheValid = true;
    }

    void EnsureSlotCache(bool refreshInEditor = false)
    {
        if (!_slotCacheValid || (refreshInEditor && !Application.isPlaying))
            RefreshSlotCache();
    }

    /// <summary>
    /// Customer-facing slot number (1 = leftmost along the row when standing in the aisle).
    /// Derived from world layout so cabinet rotation does not invert numbering.
    /// </summary>
    public int ResolveSlotNumber(CardShelfSlot slot)
    {
        if (slot == null)
            return 0;

        EnsureSlotCache();

        if (_resolvedSlotNumbers.TryGetValue(slot, out int number))
            return number;

        return CardShelfCategories.ColumnToSlotNumber(slot.ColumnIndex, SlotsPerRow);
    }

    void RebuildResolvedSlotNumbers()
    {
        _resolvedSlotNumbers.Clear();
        if (_slots.Count == 0)
            return;

        var slotsByRow = new Dictionary<int, List<CardShelfSlot>>(8);
        for (int i = 0; i < _slots.Count; i++)
        {
            CardShelfSlot slot = _slots[i];
            if (slot == null || !slot.gameObject.activeInHierarchy)
                continue;

            if (!slotsByRow.TryGetValue(slot.RowIndex, out List<CardShelfSlot> rowSlots))
            {
                rowSlots = new List<CardShelfSlot>(8);
                slotsByRow.Add(slot.RowIndex, rowSlots);
            }

            rowSlots.Add(slot);
        }

        Vector3 customerView = -GetCustomerFacingDirectionFromCachedSlots();
        customerView.y = 0f;
        if (customerView.sqrMagnitude < 0.0001f)
            customerView = Vector3.forward;
        else
            customerView.Normalize();

        Vector3 right = Vector3.Cross(Vector3.up, customerView);
        if (right.sqrMagnitude < 0.0001f)
            return;
        right.Normalize();

        int slotsPerRow = SlotsPerRow;
        foreach (KeyValuePair<int, List<CardShelfSlot>> entry in slotsByRow)
        {
            List<CardShelfSlot> rowSlots = entry.Value;
            rowSlots.Sort((a, b) =>
            {
                float aDot = Vector3.Dot(a.transform.position, right);
                float bDot = Vector3.Dot(b.transform.position, right);
                return aDot.CompareTo(bDot);
            });

            int numberedSlots = Mathf.Min(rowSlots.Count, slotsPerRow);
            for (int i = 0; i < numberedSlots; i++)
                _resolvedSlotNumbers[rowSlots[i]] = i + 1;
        }
    }

    /// <summary>Horizontal direction customers face when reading cards on this shelf.</summary>
    public Vector3 GetCustomerFacingDirection()
    {
        EnsureSlotCache();
        return GetCustomerFacingDirectionFromCachedSlots();
    }

    Vector3 GetCustomerFacingDirectionFromCachedSlots()
    {
        for (int i = 0; i < _slots.Count; i++)
        {
            CardShelfSlot slot = _slots[i];
            if (slot == null)
                continue;

            // Slot blue axis = card face toward the aisle.
            Vector3 face = slot.transform.forward;
            face.y = 0f;
            if (face.sqrMagnitude > 0.0001f)
                return face.normalized;
        }

        Transform root = placementRoot != null ? placementRoot : transform;
        Vector3 fallback = root.forward;
        fallback.y = 0f;
        if (fallback.sqrMagnitude < 0.0001f)
            return Vector3.forward;

        return fallback.normalized;
    }

    public string CategoryId =>
        categoryDefinition != null && !string.IsNullOrWhiteSpace(categoryDefinition.CategoryId)
            ? categoryDefinition.CategoryId
            : categoryId;

    public CardShelfCategoryDefinition CategoryDefinition => categoryDefinition;

    public string CategoryDisplayName => CardShelfCategories.GetDisplayName(CategoryId);

    public int SlotsPerRow =>
        categoryDefinition != null
            ? categoryDefinition.SlotsPerRow
            : CardShelfCategories.GetDefaultSlotsPerRow(categoryId);

    public bool AcceptsDefinition(CardDefinition definition)
    {
        return CardShelfRules.CanPlaceOnShelf(CategoryId, definition);
    }

    public bool CanPlaceCardInSlot(WorldCard card, CardShelfSlot slot)
    {
        return card != null && slot != null && slot.IsEmpty && !CoopShopCards.SlotPending(slot);
    }

    public bool IsCorrectPlacement(WorldCard card, CardShelfSlot slot)
    {
        if (card == null || slot == null)
            return false;

        EnsureSlotCache();

        return CardShelfRules.IsCorrectShelfPlacement(CategoryId, card.Definition, slot, _slots, this);
    }

    public void SetAimHit(RaycastHit hit, Ray aimRay)
    {
        _aimRay = aimRay;
        _hasAimRay = true;
        _aimWorldPoint = hit.point;
        _hasAimPoint = hit.collider != null;
        RefreshPlacementPreview();
    }

    public void SetAimHit(RaycastHit hit)
    {
        SetAimHit(hit, default);
        _hasAimRay = false;
    }

    public void ClearAim()
    {
        _hasAimPoint = false;
        _hasAimRay = false;
        _previewSlot = null;
        HidePlacementOutline();
    }

    public string GetPromptText()
    {
        PlayerCardHand hand = FindHand();
        if (hand == null)
            return string.Empty;

        bool aimOnOccupied = IsAimOnOccupiedSlot();

        if (hand.HasSelectedHeldCard() && !aimOnOccupied)
        {
            WorldCard selectedCard = hand.SelectedHeldCard;
            if (selectedCard == null || selectedCard.UsesPsaSlab)
            {
                HidePlacementOutline();
                return string.Empty;
            }

            RefreshOccupancy();
            CardShelfSlot slot = FindAimTargetSlot();
            if (slot == null)
            {
                HidePlacementOutline();
                return string.Empty;
            }

            return InteractPrompt.Format(Localization.Get(LocalizationKeys.PromptPlaceCard));
        }

        HidePlacementOutline();
        return string.Empty;
    }

    public void Interact(GameObject interactor)
    {
        PlayerCardHand hand = ResolveHand(interactor);
        if (hand == null)
            return;

        if (!hand.HasSelectedHeldCard() || IsAimOnOccupiedSlot())
            return;

        // Resolve and validate the seat BEFORE the card leaves the hand. A taken card is still
        // HandState.Held, so the old rollback (TryPickup) always refused it and left the card
        // visually in hand but absent from every hand list — undroppable and unplaceable forever.
        // This fires whenever the prompt says "Shelf Full" or the aim sits between shelf levels.
        RefreshOccupancy();
        CardShelfSlot slot = FindAimTargetSlot();
        WorldCard selectedCard = hand.SelectedHeldCard;
        if (slot == null || selectedCard == null || selectedCard.UsesPsaSlab || !CanPlaceCardInSlot(selectedCard, slot))
            return;

        if (CoopShopCards.Controls(selectedCard))
        {
            if (CoopShopCards.Active.RequestShelf(selectedCard, slot)) ClearAim();
            return;
        }
        if (!hand.TryTakeSelectedHeldCard(out WorldCard card))
            return;

        if (card != selectedCard || !CanPlaceCardInSlot(card, slot))
        {
            hand.ReturnHeldCard(card);
            return;
        }

        bool isCorrect = IsCorrectPlacement(card, slot);
        HidePlacementOutline();
        slot.Occupy(card);
        BeginShelfFlight(card, slot, isCorrect);
        ClearAim();
    }

    public int CountPlaceableSlots()
    {
        EnsureSlotCache(refreshInEditor: true);
        return _slots.Count;
    }

    public int CountOccupiedSlots()
    {
        EnsureSlotCache(refreshInEditor: true);
        int count = 0;
        for (int i = 0; i < _slots.Count; i++)
        {
            if (_slots[i] != null && !_slots[i].IsEmpty)
                count++;
        }

        return count;
    }

    public int CountCorrectlyPlacedCards()
    {
        CollectHudProgress(out int placed, out _);
        return placed;
    }

    public bool IsComplete()
    {
        CollectHudProgress(out _, out bool complete);
        return complete;
    }

    /// <summary>Reuse this cabinet's validated counts while its exact occupancy is unchanged.</summary>
    public void CollectHudProgress(out int correctlyPlaced, out bool complete)
    {
        EnsureSlotCache(refreshInEditor: true);
        // The global HUD cache is invalidated by any pickup/placement in the shop. Series
        // validation scans a cabinet for each card, so repeating it for every already-filled
        // cabinet makes later placements increasingly expensive. A cheap exact snapshot
        // detects changes here without relying on every restore/removal path firing an event.
        bool changed = !_progressCacheValid || _progressCategory != CategoryId
            || _progressSlotsPerRow != SlotsPerRow || _progressSlots.Count != _slots.Count;
        for (int i = 0; i < _slots.Count; i++)
        {
            CardShelfSlot slot = _slots[i];
            WorldCard card = slot != null && !slot.IsEmpty ? slot.OccupiedCard : null;
            CardDefinition definition = card != null ? card.Definition : null;
            var state = new ProgressSlotState
            {
                Slot = slot != null ? slot : null,
                Card = card != null ? card : null,
                DefinitionId = definition != null ? definition.DefinitionId : null,
                Category = definition != null ? definition.ShelfCategoryId : null,
                RequiredNumber = definition != null ? definition.ShelfSlotNumber : 0,
                Row = card != null ? slot.RowIndex : -1,
                Number = card != null ? ResolveSlotNumber(slot) : 0,
                PlacementOrder = card != null ? slot.PlacementOrder : 0,
            };
            if (i >= _progressSlots.Count)
                _progressSlots.Add(state);
            else
            {
                changed |= !_progressSlots[i].Matches(state);
                _progressSlots[i] = state;
            }
        }
        if (_progressSlots.Count > _slots.Count)
            _progressSlots.RemoveRange(_slots.Count, _progressSlots.Count - _slots.Count);
        if (!changed)
        {
            correctlyPlaced = _progressCorrectCount;
            complete = _progressComplete;
            return;
        }

        correctlyPlaced = 0;
        complete = _slots.Count > 0;

        for (int i = 0; i < _slots.Count; i++)
        {
            CardShelfSlot slot = _slots[i];
            if (slot == null || slot.IsEmpty)
            {
                complete = false;
                continue;
            }

            WorldCard card = slot.OccupiedCard;
            if (card != null && !card.IsInHand && IsCorrectPlacement(card, slot))
                correctlyPlaced++;
            else
                complete = false;
        }
        _progressCorrectCount = correctlyPlaced;
        _progressComplete = complete;
        _progressCategory = CategoryId;
        _progressSlotsPerRow = SlotsPerRow;
        _progressCacheValid = true;
    }

    /// <summary>
    /// One row is full of correctly placed cards from the same series (3 on rare, 5 on uncommon,
    /// 10 on common). Does not require filling the whole cabinet.
    /// </summary>
    public bool HasCompletedSeriesRow()
    {
        EnsureSlotCache(refreshInEditor: true);
        int needed = SlotsPerRow;
        if (needed <= 0 || _slots.Count == 0)
            return false;

        for (int i = 0; i < _slots.Count; i++)
        {
            CardShelfSlot start = _slots[i];
            if (start == null)
                continue;

            int row = start.RowIndex;
            bool seen = false;
            for (int previous = 0; previous < i; previous++)
            {
                if (_slots[previous] != null && _slots[previous].RowIndex == row)
                {
                    seen = true;
                    break;
                }
            }

            if (seen)
                continue;

            if (IsSeriesRowComplete(row, needed))
                return true;
        }

        return false;
    }

    public void CopyCompletedSkillRows(List<int> rows)
    {
        rows.Clear();
        EnsureSlotCache(refreshInEditor: true);
        foreach (CardShelfSlot slot in _slots)
            if (slot != null && !rows.Contains(slot.RowIndex)) rows.Add(slot.RowIndex);
        for (int i = rows.Count - 1; i >= 0; i--)
        {
            bool landed = true;
            foreach (CardShelfSlot slot in _slots)
                if (slot != null && slot.RowIndex == rows[i] && slot.OccupiedCard != null && slot.OccupiedCard.IsFlyingToShelf)
                    landed = false;
            if (!landed || !IsSeriesRowComplete(rows[i], SlotsPerRow)) rows.RemoveAt(i);
        }
    }

    public bool TryGetCompletedSkillSeries(int rowIndex, out string series)
    {
        series = null;
        EnsureSlotCache();
        if (!IsSeriesRowComplete(rowIndex, SlotsPerRow)) return false;
        foreach (CardShelfSlot slot in _slots)
            if (slot != null && slot.RowIndex == rowIndex && slot.OccupiedCard != null)
                return CardShelfSeries.TryGetSeriesId(slot.OccupiedCard.Definition, out series);
        return false;
    }

    public bool TryGetSkillAimRow(Ray ray, out int rowIndex)
    {
        EnsureSlotCache();
        CardShelfSlot slot = FindClosestSlotToAim(includeOccupied: true, ray, useRay: true);
        rowIndex = slot != null ? slot.RowIndex : -1;
        return slot != null;
    }

    public bool TryFindSkillSlot(WorldCard card, out CardShelfSlot result) =>
        TryFindSkillSlot(card, -1, out result);

    public bool TryFindSkillSlot(WorldCard card, int rowIndex, out CardShelfSlot result)
    {
        result = null;
        if (card == null || card.UsesPsaSlab || !AcceptsDefinition(card.Definition)) return false;
        EnsureSlotCache(refreshInEditor: true);
        foreach (CardShelfSlot slot in _slots)
            if (slot != null && (rowIndex < 0 || slot.RowIndex == rowIndex)
                && slot.gameObject.activeInHierarchy && slot.IsEmpty
                && CanPlaceCardInSlot(card, slot) && IsCorrectPlacement(card, slot))
            { result = slot; return true; }
        return false;
    }

    public bool TryPlaceSkillCard(PlayerCardHand hand, WorldCard card) =>
        TryPlaceSkillCard(hand, card, -1);

    public bool TryPlaceSkillCard(PlayerCardHand hand, WorldCard card, int rowIndex)
    {
        if (hand == null || !card || !card.IsHeld || hand.IsHandInputLocked
            || !TryFindSkillSlot(card, rowIndex, out CardShelfSlot slot)) return false;
        if (CoopShopCards.Controls(card)) return CoopShopCards.Active.RequestShelf(card, slot, autoshelving: true);
        if (!hand.TryTakeHeldCardForSkill(card)) return false;
        // Occupy immediately, just like manual placement, so successive flights cannot share a slot.
        slot.Occupy(card);
        BeginShelfFlight(card, slot, true);
        return true;
    }

    bool IsSeriesRowComplete(int rowIndex, int needed)
    {
        int correct = 0;
        string seriesId = null;
        for (int i = 0; i < _slots.Count; i++)
        {
            CardShelfSlot slot = _slots[i];
            if (slot == null || slot.RowIndex != rowIndex)
                continue;

            if (slot.IsEmpty)
                continue;

            WorldCard card = slot.OccupiedCard;
            if (card == null || card.IsInHand || !IsCorrectPlacement(card, slot))
                return false;

            if (!CardShelfSeries.TryGetSeriesId(card.Definition, out string cardSeries))
                return false;

            if (seriesId == null)
                seriesId = cardSeries;
            else if (!string.Equals(seriesId, cardSeries, System.StringComparison.Ordinal))
                return false;

            correct++;
        }

        return seriesId != null && correct >= needed;
    }

    bool IsRowReadyForCompletionFeedback(int rowIndex)
    {
        if (!IsSeriesRowComplete(rowIndex, SlotsPerRow))
            return false;

        // Slots are reserved before placement flights finish. Wait for the last arrival
        // instead of flashing the whole row again on every card's landing callback.
        for (int i = 0; i < _slots.Count; i++)
        {
            CardShelfSlot slot = _slots[i];
            if (slot != null && slot.RowIndex == rowIndex
                && slot.OccupiedCard != null && slot.OccupiedCard.IsFlyingToShelf)
                return false;
        }

        return true;
    }

    // Rearm visuals on removal only. Earned progress stays in SkillProgress.
    internal void ResetCompletionFeedback(int rowIndex)
    {
        _celebratedRows.Remove(rowIndex);
        _celebratedCabinet = false;
    }

    void PlayRowCompleteFeedback(int rowIndex)
    {
        if (!IsRowReadyForCompletionFeedback(rowIndex) || !_celebratedRows.Add(rowIndex))
            return;

        for (int i = 0; i < _slots.Count; i++)
        {
            CardShelfSlot slot = _slots[i];
            if (slot == null || slot.RowIndex != rowIndex)
                continue;

            WorldCard card = slot.OccupiedCard;
            if (card == null || card.IsInHand)
                continue;

            card.PlayShelfRowCompleteFeedback();
        }
    }

    bool TryPlayCabinetCompleteFeedback()
    {
        if (_celebratedCabinet || !IsComplete()) return false;
        foreach (CardShelfSlot slot in _slots)
        {
            WorldCard card = slot != null ? slot.OccupiedCard : null;
            if (!card || !card.isActiveAndEnabled || card.IsFlyingToShelf) return false;
        }
        CabinetSignCompleteOverlay.Refresh(this);
        if (!CabinetCompletionEffect.Play(this)) return false;
        _celebratedCabinet = true;
        foreach (CardShelfSlot slot in _slots) _celebratedRows.Add(slot.RowIndex);
        return true;
    }

    public float SurfacePadding => surfacePadding;

    public bool TryRestoreCard(WorldCard card, int rowIndex, int columnIndex)
    {
        return TryRestoreCard(card, rowIndex, columnIndex, null, Vector3.zero);
    }

    public bool TryRestoreCard(
        WorldCard card,
        int rowIndex,
        int columnIndex,
        string slotName,
        Vector3 worldHint)
    {
        if (card == null)
            return false;

        CardShelfSlot slot = FindSlotForRestore(card, rowIndex, columnIndex, worldHint);
        if (slot == null)
            return false;

        return slot.RestoreOccupiedCard(card, surfacePadding, IsCorrectPlacement(card, slot));
    }

    public CardShelfSlot FindSlotByRelativePath(string relativePath)
    {
        if (string.IsNullOrEmpty(relativePath))
            return null;

        Transform found = FindRelativeTransform(transform, relativePath);
        if (found == null)
            return null;

        return found.GetComponent<CardShelfSlot>();
    }

    static Transform FindRelativeTransform(Transform root, string relativePath)
    {
        if (root == null || string.IsNullOrEmpty(relativePath))
            return null;

        string[] parts = relativePath.Split('/');
        Transform current = root;
        for (int i = 0; i < parts.Length; i++)
        {
            if (string.IsNullOrEmpty(parts[i]))
                continue;

            current = FindDirectChild(current, parts[i]);
            if (current == null)
                return null;
        }

        return current;
    }

    static Transform FindDirectChild(Transform parent, string childName)
    {
        if (parent == null)
            return null;

        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child != null && child.name == childName)
                return child;
        }

        return null;
    }

    public CardShelfSlot FindSlotByAuthoredHierarchy(int rowIndex, int columnIndex)
    {
        string levelName = rowIndex <= 0 ? "ShelfSlots_Level" : "ShelfSlots_Level (" + rowIndex + ")";
        string slotName = CardShelfSlotNaming.BuildName(0, columnIndex);
        Transform level = FindDescendant(transform, levelName);
        if (level == null)
            return null;

        for (int i = 0; i < level.childCount; i++)
        {
            Transform child = level.GetChild(i);
            if (child == null || child.name != slotName || !child.gameObject.activeInHierarchy)
                continue;

            return child.GetComponent<CardShelfSlot>();
        }

        return null;
    }

    static Transform FindDescendant(Transform root, string objectName)
    {
        if (root == null || !root.gameObject.activeInHierarchy)
            return null;
        if (root.name == objectName)
            return root;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindDescendant(root.GetChild(i), objectName);
            if (found != null)
                return found;
        }

        return null;
    }

    public CardShelfSlot FindSlotForRestore(WorldCard card, int rowIndex, int columnIndex, Vector3 worldHint)
    {
        EnsureSlotCache(refreshInEditor: true);
        CardShelfSlot rowColMatch = null;
        CardShelfSlot nearest = null;
        float nearestSq = 3f * 3f;

        for (int i = 0; i < _slots.Count; i++)
        {
            CardShelfSlot slot = _slots[i];
            if (slot == null)
                continue;

            if (!slot.gameObject.activeInHierarchy)
                continue;
            if (!slot.IsEmpty && slot.OccupiedCard != card)
                continue;

            if (rowColMatch == null
                && slot.RowIndex == rowIndex
                && slot.ColumnIndex == columnIndex)
                rowColMatch = slot;

            float sq = (slot.transform.position - worldHint).sqrMagnitude;
            if (sq < nearestSq)
            {
                nearestSq = sq;
                nearest = slot;
            }
        }

        return rowColMatch != null ? rowColMatch : nearest;
    }

    public bool IsAimOnOccupiedSlot()
    {
        return IsAimOnOccupiedSlot(_aimRay, _hasAimRay);
    }

    public bool IsAimOnOccupiedSlot(Ray aimRay)
    {
        return IsAimOnOccupiedSlot(aimRay, aimRay.direction.sqrMagnitude > 0.0001f);
    }

    bool IsAimOnOccupiedSlot(Ray aimRay, bool useRay)
    {
        RefreshOccupancy();
        CardShelfSlot closest = FindClosestSlotToAim(includeOccupied: true, aimRay, useRay);
        return closest != null && !closest.IsEmpty;
    }

    internal void PlaceCoopCard(WorldCard card, CardShelfSlot slot, bool playSound)
    {
        bool isCorrect = IsCorrectPlacement(card, slot);
        slot.Occupy(card);
        BeginShelfFlight(card, slot, isCorrect, playSound);
    }

    internal void CancelCoopFlight(WorldCard card) => RemoveShelfFlight(card);

    void BeginShelfFlight(WorldCard card, CardShelfSlot slot, bool isCorrect, bool playSound = true)
    {
        if (card == null || slot == null)
            return;

        if (playSound) GameSoundEffects.Play(GameSoundEffects.Id.CardThrow);

        _shelfFlights.Add(new ShelfFlightEntry
        {
            Card = card,
            Slot = slot,
            IsCorrect = isCorrect,
        });

        card.BeginShelfFlight(
            slot.transform,
            CardDimensions.WorldCardScale,
            shelfFlightDuration,
            shelfFlightArcHeight,
            surfacePadding,
            () =>
            {
                RemoveShelfFlight(card);
                if (TryPlayCabinetCompleteFeedback())
                { /* The whole cabinet supersedes the last row's separate pulse. */ }
                else if (IsRowReadyForCompletionFeedback(slot.RowIndex))
                    PlayRowCompleteFeedback(slot.RowIndex);
                else if (IsCorrectPlacement(card, slot))
                {
                    card.NotifyShelfPlacement(true);
                    AssemblePickupTrail.PlayShelfPlacement(card);
                }
                else
                    card.NotifyShelfPlacement(false);
                if (playSound) GameSoundEffects.Play(GameSoundEffects.Id.CardShelfPlace);
                GameSaveSignals.MarkDirty();
                SkillProgress.NotifyShelfChanged(this);
                if (IsComplete())
                    GameSaveSignals.NotifyMilestone();
                CabinetSignCompleteOverlay.Refresh(this);
            });
        // The occupied slot is already captured by saves, including during this flight.
        // Pausing/exiting before landing must not leave that committed placement unsaved.
        GameSaveDirtyTracker.MarkDirty();
    }

    void RemoveShelfFlight(WorldCard card)
    {
        for (int i = _shelfFlights.Count - 1; i >= 0; i--)
        {
            if (_shelfFlights[i].Card == card)
                _shelfFlights.RemoveAt(i);
        }
    }

    void UpdateShelfFlights()
    {
        for (int i = 0; i < _shelfFlights.Count; i++)
        {
            ShelfFlightEntry flight = _shelfFlights[i];
            WorldCard card = flight.Card;
            CardShelfSlot slot = flight.Slot;
            if (card == null || slot == null || !card.IsFlyingToShelf)
                continue;

            GetSlotFlightPose(slot.transform, out Vector3 targetPos, out Quaternion targetRot);
            card.UpdateShelfFlight(targetPos, targetRot);
        }

        for (int i = _shelfFlights.Count - 1; i >= 0; i--)
        {
            WorldCard card = _shelfFlights[i].Card;
            if (card == null || !card.IsFlyingToShelf)
                _shelfFlights.RemoveAt(i);
        }
    }

    void GetSlotFlightPose(Transform slot, out Vector3 position, out Quaternion rotation)
    {
        float halfHeight = CardDimensions.Height * CardDimensions.WorldCardScale * 0.5f;
        rotation = slot.rotation;
        position = slot.position + slot.up * (halfHeight + surfacePadding);
    }

    void RefreshPlacementPreview()
    {
        PlayerCardHand hand = FindHand();
        if (hand == null || !hand.HasSelectedHeldCard() || !_hasAimPoint)
        {
            HidePlacementOutline();
            return;
        }

        if (IsAimOnOccupiedSlot())
        {
            HidePlacementOutline();
            return;
        }

        RefreshOccupancy();
        WorldCard selectedCard = hand.SelectedHeldCard;
        if (selectedCard == null)
        {
            HidePlacementOutline();
            return;
        }

        CardShelfSlot slot = FindAimTargetSlot();
        if (slot == null)
        {
            _previewSlot = null;
            HidePlacementOutline();
            return;
        }

        _previewSlot = slot;
        ShowPlacementOutline(slot);
    }

    CardShelfSlot FindAimTargetSlot()
    {
        if (!HasAnySlots())
            return null;

        return FindClosestSlotToAim(includeOccupied: false, _aimRay, _hasAimRay);
    }

    CardShelfSlot FindClosestSlotToAim(bool includeOccupied, Ray aimRay, bool useRay)
    {
        CardShelfSlot best = null;
        float bestDistSq = float.MaxValue;
        float maxDistSq = slotAimMaxDistance * slotAimMaxDistance;

        for (int i = 0; i < _slots.Count; i++)
        {
            CardShelfSlot slot = _slots[i];
            if (slot == null || (!includeOccupied && !slot.IsEmpty))
                continue;

            // Slot markers sit at the bottom edge. Aim at the visible card center,
            // using the same pose as placement and its outline, not the shelf board above it.
            GetSlotFlightPose(slot.transform, out Vector3 cardCenter, out _);
            float distSq = GetAimDistanceSq(cardCenter, aimRay, useRay);
            if (distSq > maxDistSq || distSq >= bestDistSq)
                continue;

            bestDistSq = distSq;
            best = slot;
        }

        return best;
    }

    float GetAimDistanceSq(Vector3 slotPosition, Ray aimRay, bool useRay)
    {
        if (useRay)
            return DistanceSqPointToRay(slotPosition, aimRay);

        Vector3 aim = _hasAimPoint ? _aimWorldPoint : transform.position;
        return FindAimTargetSlotFromHitPoint(slotPosition, aim);
    }

    float FindAimTargetSlotFromHitPoint(Vector3 slotPosition, Vector3 aim)
    {
        if (Mathf.Abs(slotPosition.y - aim.y) > levelYTolerance)
            return float.MaxValue;

        return HorizontalAimDistanceSq(slotPosition, aim);
    }

    static float DistanceSqPointToRay(Vector3 point, Ray ray)
    {
        Vector3 originToPoint = point - ray.origin;
        float alongRay = Vector3.Dot(originToPoint, ray.direction);
        if (alongRay < 0f)
            alongRay = 0f;

        Vector3 closestOnRay = ray.origin + ray.direction * alongRay;
        return (point - closestOnRay).sqrMagnitude;
    }

    static float HorizontalAimDistanceSq(Vector3 slotPos, Vector3 aim)
    {
        float dx = slotPos.x - aim.x;
        float dz = slotPos.z - aim.z;
        return dx * dx + dz * dz;
    }

    void RefreshOccupancy()
    {
        EnsureSlotCache();

        for (int i = 0; i < _slots.Count; i++)
        {
            if (_slots[i] != null)
                _slots[i].RefreshOccupancy();
        }
    }

    bool HasAnySlots()
    {
        EnsureSlotCache();
        return _slots.Count > 0;
    }

    void ShowPlacementOutline(CardShelfSlot slot)
    {
        EnsurePlacementOutline();
        CardArtLibrary.EnsureLoaded();

        GetSlotFlightPose(slot.transform, out Vector3 outlinePos, out Quaternion outlineRotation);

        Transform t = _placementOutline.transform;
        t.SetPositionAndRotation(outlinePos, outlineRotation);
        t.localScale = Vector3.one * CardDimensions.WorldCardScale;
        _placementOutline.SetActive(true);
    }

    void HidePlacementOutline()
    {
        if (_placementOutline != null)
            _placementOutline.SetActive(false);
    }

    void EnsurePlacementOutline()
    {
        if (_placementOutline != null)
            return;

        CardArtLibrary.EnsureLoaded();

        _placementOutline = new GameObject("ShelfPlacementOutline");
        _placementOutline.transform.SetParent(null, true);

        var meshFilter = _placementOutline.AddComponent<MeshFilter>();
        meshFilter.sharedMesh = CardVisualResources.InteractionBorderFrameMesh;

        var meshRenderer = _placementOutline.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = CardVisualResources.ShelfPlacementOutlineMaterial;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
    }

    void DestroyPlacementOutline()
    {
        if (_placementOutline == null)
            return;

        if (Application.isPlaying)
            Destroy(_placementOutline);
        else
            DestroyImmediate(_placementOutline);

        _placementOutline = null;
    }

    static PlayerCardHand FindHand() => PlayerCardHand.Instance;

    static PlayerCardHand ResolveHand(GameObject interactor) =>
        PlayerCardHandResolver.FromInteractorOrInstance(interactor);
}
