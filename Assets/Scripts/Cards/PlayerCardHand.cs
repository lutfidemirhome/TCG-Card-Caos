using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Holds 10–15 cards in a bottom-center fan, according to permanent chest rewards.
/// Newest pickup (card or pack) goes to the right.
/// Each held booster pack uses one fan slot (scroll-selectable, not shelf-placeable).
/// </summary>
public class PlayerCardHand : MonoBehaviour
{
    [Header("Screen placement")]
    [SerializeField] float handDistance = 0.42f;
    [Tooltip("Fraction of each card hidden below the bottom screen edge.")]
    [SerializeField] [Range(0f, 0.65f)] float bottomClipPercent = 0.41f;
    [SerializeField] float handDownwardOffset = 0.025f;

    [Header("Fan layout (VoodooDeck-style arc)")]
    [SerializeField] float minFanAngle = 9f;
    [SerializeField] float maxFanAngle = 36f;
    [SerializeField] float fanAngleRampCardSpan = 8f;
    [SerializeField] float fanAngleHardCap = 40f;
    [SerializeField] float radius = 0.252f;
    [SerializeField] float fanPivotY = -0.036f;
    [SerializeField] float verticalCurve = 0.018f;
    [SerializeField] float cardPitchDegrees = 0f;
    [SerializeField] float heldCardScale = 1.036f;
    [Tooltip("Hand cards render this much smaller than heldCardScale (layout uses the reduced size too).")]
    [SerializeField] [Range(0f, 0.5f)] float handScaleReductionPercent = 0.1536f;
    [SerializeField] float cardDepthStep = 0.0025f;
    [SerializeField] float cardVisualOffsetY = 0f;

    [Header("Fan width budget")]
    [SerializeField] float maxWidth = 0.462f;
    [SerializeField] float extraMaxWidthPerCard = 0.0126f;
    [SerializeField] float maxWidthClamp = 0.882f;
    [SerializeField] float minCardSpacing = 0.0252f;
    [SerializeField] float maxCardSpacing = 0.084f;

    [Header("Hand selection")]
    [Tooltip("Screen-up lift for the selected card as a fraction of held card height.")]
    [SerializeField] [Range(0f, 0.5f)] float selectedLiftPercent = 0.15f;
    [Tooltip("Extra pull toward the camera so the selected card clears every other hand card.")]
    [SerializeField] float selectedForwardMargin = 0.006f;

    [Header("Pickup flight")]
    [SerializeField] float pickupFlightDuration = 0.4f;
    [SerializeField] float pickupFlightArcHeight = 0.22f;

    [Header("Assemble pickup feel")]
    [SerializeField, Min(0.1f)] float skillPickupFlightDuration = 0.66f;
    [SerializeField, Min(0f)] float skillPickupStagger = 0.03f;
    [SerializeField, Min(0f)] float skillPickupSettleDuration = 0.12f;

    [Header("Throw")]
    [SerializeField] float dropScaleTransitionDuration = 0.12f;
    [SerializeField] float throwSpeed = 4.5f;
    internal float ThrowSpeed => throwSpeed;
    [SerializeField] float throwAimFallbackDistance = 8f;
    [SerializeField] KeyCode dropKey = KeyCode.Q;

    [Header("Booster pack")]
    [SerializeField] float openRevealDistance = 0.48f;
    [Tooltip("Pack-only vertical offset during open reveal. Lower = pack sits lower; card row stays fixed.")]
    [SerializeField] float openRevealHeight = -0.06f;
    [SerializeField] float openSequenceDuration = 1.35f;
    [SerializeField] float openPackAnticipationHold = 1f;
    [FormerlySerializedAs("openPackKey")]
    [SerializeField] KeyCode packActionKey = KeyCode.F;

    static readonly RaycastHit[] ThrowAimHits = new RaycastHit[8];
    const float HandViewportLift = 0.045f;

    Transform _handAnchor;
    Camera _camera;
    float _handZoomScale = 1f;
    int _selectedIndex;
    readonly List<WorldCard> _cards = new List<WorldCard>();
    readonly List<WorldBoosterPack> _heldPacks = new List<WorldBoosterPack>();
    readonly List<HandFanEntry> _handFanOrder = new List<HandFanEntry>();
    bool _handInputLocked;
    bool _isOpeningPack;
    bool _awaitingRevealCollect;
    bool _revealCollectRequested;
    bool _packOpenMovementLocked;
    Coroutine _openPackRoutine;
    float _skillPickupBatchDuration;

    public int Count => _cards.Count;
    public static PlayerCardHand Instance { get; private set; }
    public bool IsFull => OccupiedHandSlots >= CardDimensions.MaxHandSize;
    public int OccupiedHandSlots => CountHeldCards() + CountOccupiedPackSlots() + CoopShopCards.ReservedSlots;
    public int AvailableSlots => Mathf.Max(0, CardDimensions.MaxHandSize - OccupiedHandSlots);
    public int SelectedIndex => _selectedIndex;
    public float EffectiveHeldScale => heldCardScale * (1f - handScaleReductionPercent) * _handZoomScale;
    // QuickOutline extrudes in view space, so held outlines need the same FOV compensation explicitly.
    public float HeldOutlineWidthScale => _handZoomScale;
    public float SkillPickupFlightDuration => _skillPickupBatchDuration;
    public bool HasHeldPack => CountOccupiedPackSlots() > 0;
    public bool IsPackSelected => GetSelectedHeldPack() != null;
    public WorldBoosterPack SelectedHeldPack => GetSelectedHeldPack();
    public WorldMinorSkillKey SelectedHeldKey => TryGetEntryAtFanIndex(_selectedIndex, out HandFanEntry entry) ? entry.Key : null;
    public bool IsOpeningPack => _isOpeningPack;
    public bool IsAwaitingRevealCollect => _awaitingRevealCollect;

    public static bool IsPackActionKeyDown()
    {
        if (Instance != null)
            return Instance.WasPackActionKeyPressedThisFrame();

        return Input.GetKeyDown(KeyCode.F);
    }

    bool WasPackActionKeyPressedThisFrame() =>
        Input.GetKeyDown(packActionKey);
    public bool IsHandInputLocked => _handInputLocked || _isOpeningPack;
    public bool IsPackOpenMovementLocked => _packOpenMovementLocked;
    public float OpenRevealDistance => openRevealDistance;
    public float OpenRevealHeight => openRevealHeight;
    public float OpenSequenceDuration => openSequenceDuration;
    public float OpenPackAnticipationHold => openPackAnticipationHold;
    public float PickupFlightArcHeight => pickupFlightArcHeight;

    public bool CanPickUpPack =>
        !IsHandInputLocked
        && AvailableSlots >= CardDimensions.HandSlotsPerBoosterPack;

    /// <summary>Free slots after the selected pack leaves the hand (it occupies one slot until open starts).</summary>
    public int AvailableSlotsAfterOpeningSelectedPack =>
        AvailableSlots + CardDimensions.HandSlotsPerBoosterPack;

    public bool CanOpenSelectedPack =>
        IsPackSelected
        && !IsHandInputLocked
        && AvailableSlotsAfterOpeningSelectedPack >= CardDimensions.CardsPerBoosterPack;

    void Awake()
    {
        Instance = this;
        _camera = Camera.main;
        EnsureHandAnchor();
        WorldMinorSkillKey.BindOwnedKeys();
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    void Update()
    {
        if (Cursor.lockState != CursorLockMode.Locked || SkillPanelView.ConsumesPauseInput || CoopShopCards.WaitingForShop)
            return;

        if (IsHandInputLocked)
            return;

        HandleScrollSelection();

        if (Input.GetKeyDown(dropKey))
        {
            if (SelectedHeldKey != null)
                TryDropSelectedKey();
            else if (IsPackSelected)
                TryDropHeldPack();
            else
                TryDropSelectedCard();
        }
    }

    void LateUpdate()
    {
        UpdateHandAnchorTransform();
        ReclaimOrphanedHeldItems();
        UpdatePickupFlights();
        UpdatePackPickupFlight();

        if (GetHandFanCount() > 0)
            ApplyFanLayout();
    }

    void HandleScrollSelection()
    {
        if (GetHandFanCount() <= 1)
            return;

        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Approximately(scroll, 0f))
            return;

        int direction = scroll > 0f ? 1 : -1;
        int steps = Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(scroll)));
        for (int i = 0; i < steps; i++)
            MoveSelection(direction);
    }

    void MoveSelection(int direction)
    {
        int fanCount = GetHandFanCount();
        if (fanCount <= 1 || direction == 0)
            return;

        int start = _selectedIndex;
        for (int step = 0; step < fanCount; step++)
        {
            _selectedIndex = (_selectedIndex + direction) % fanCount;
            if (_selectedIndex < 0)
                _selectedIndex += fanCount;

            if (IsHandFanIndexSelectable(_selectedIndex))
            {
                if (_selectedIndex != start)
                    GameSoundEffects.Play(
                        GameSoundEffects.Id.CardHandScroll,
                        GameSoundEffects.CardHandScrollVolume);
                return;
            }
        }

        _selectedIndex = start;
    }

    bool IsHandFanIndexSelectable(int fanIndex)
    {
        if (!TryGetEntryAtFanIndex(fanIndex, out HandFanEntry entry))
            return false;

        if (entry.Key != null) return entry.Key.IsHeld;
        if (entry.Card != null)
            return entry.Card.IsHeld || entry.Card.IsFlyingToHand;

        return entry.Pack != null
            && (entry.Pack.IsHeld || entry.Pack.State == WorldBoosterPack.PackState.FlyingToHand);
    }

    bool TryGetEntryAtFanIndex(int fanIndex, out HandFanEntry entry)
    {
        int currentFan = 0;
        for (int i = 0; i < _handFanOrder.Count; i++)
        {
            if (!EntryOccupiesFanSlot(_handFanOrder[i]))
                continue;

            if (currentFan == fanIndex)
            {
                entry = _handFanOrder[i];
                return true;
            }

            currentFan++;
        }

        entry = default;
        return false;
    }

    static bool EntryOccupiesFanSlot(in HandFanEntry entry)
    {
        if (entry.Key != null) return entry.Key.IsHeld;
        if (entry.Card != null)
            return entry.Card.IsHeld || entry.Card.IsFlyingToHand;

        if (entry.Pack == null)
            return false;

        WorldBoosterPack pack = entry.Pack;
        return pack.IsHeld
            || pack.State == WorldBoosterPack.PackState.FlyingToHand
            || pack.State == WorldBoosterPack.PackState.Opening;
    }

    public void AddHeldKey(WorldMinorSkillKey key)
    {
        foreach (var entry in _handFanOrder) if (entry.Key == key) return;
        EnsureHandAnchor();
        key.AttachToHand(_handAnchor);
        _handFanOrder.Add(new HandFanEntry { Key = key });
        _selectedIndex = GetHandFanCount() - 1;
    }

    public void RemoveHeldKey(WorldMinorSkillKey key)
    {
        for (int i = _handFanOrder.Count - 1; i >= 0; i--)
            if (_handFanOrder[i].Key == key)
            {
                _handFanOrder.RemoveAt(i);
                if (_selectedIndex > i) _selectedIndex--;
            }
        ClampSelectionIndex();
    }

    void AddHandFanEntry(in HandFanEntry entry)
    {
        _handFanOrder.Add(entry);
    }

    void RemoveHandFanEntry(WorldCard card)
    {
        if (card == null)
            return;

        for (int i = _handFanOrder.Count - 1; i >= 0; i--)
        {
            if (_handFanOrder[i].Card == card)
            {
                _handFanOrder.RemoveAt(i);
                return;
            }
        }
    }

    void RemoveHandFanEntry(WorldBoosterPack pack)
    {
        if (pack == null)
            return;

        for (int i = _handFanOrder.Count - 1; i >= 0; i--)
        {
            if (_handFanOrder[i].Pack == pack)
            {
                _handFanOrder.RemoveAt(i);
                return;
            }
        }
    }

    int GetFanIndexForCard(WorldCard card)
    {
        int fanIndex = 0;
        for (int i = 0; i < _handFanOrder.Count; i++)
        {
            HandFanEntry entry = _handFanOrder[i];
            if (!EntryOccupiesFanSlot(entry))
                continue;

            if (entry.Card == card)
                return fanIndex;

            fanIndex++;
        }

        return 0;
    }

    int GetFanIndexForPack(WorldBoosterPack pack)
    {
        int fanIndex = 0;
        for (int i = 0; i < _handFanOrder.Count; i++)
        {
            HandFanEntry entry = _handFanOrder[i];
            if (!EntryOccupiesFanSlot(entry))
                continue;

            if (entry.Pack == pack)
                return fanIndex;

            fanIndex++;
        }

        return 0;
    }

    int GetHandFanCount()
    {
        int count = 0;
        for (int i = 0; i < _handFanOrder.Count; i++)
        {
            if (EntryOccupiesFanSlot(_handFanOrder[i]))
                count++;
        }

        return count;
    }

    WorldBoosterPack GetSelectedHeldPack()
    {
        if (!TryGetEntryAtFanIndex(_selectedIndex, out HandFanEntry entry))
            return null;

        WorldBoosterPack pack = entry.Pack;
        if (pack == null)
            return null;
        if (pack.IsHeld || pack.State == WorldBoosterPack.PackState.FlyingToHand)
            return pack;
        return null;
    }

    WorldBoosterPack ResolveHeldPackToOpen()
    {
        WorldBoosterPack selected = GetSelectedHeldPack();
        if (selected != null)
            return selected;

        for (int i = _heldPacks.Count - 1; i >= 0; i--)
        {
            WorldBoosterPack pack = _heldPacks[i];
            if (pack.IsHeld)
                return pack;
        }

        return null;
    }

    bool CanOpenHeldPack(WorldBoosterPack pack)
    {
        return pack != null
            && pack.IsHeld
            && !IsHandInputLocked
            && AvailableSlotsAfterOpeningSelectedPack >= CardDimensions.CardsPerBoosterPack;
    }

    int CountOccupiedPackSlots()
    {
        int count = 0;
        for (int i = 0; i < _heldPacks.Count; i++)
        {
            WorldBoosterPack pack = _heldPacks[i];
            if (pack == null) continue;
            if (pack.IsHeld
                || pack.State == WorldBoosterPack.PackState.FlyingToHand
                || pack.State == WorldBoosterPack.PackState.Opening)
            {
                count++;
            }
        }

        return count;
    }

    void EnsureHandAnchor()
    {
        if (_handAnchor != null)
            return;

        var anchorGo = new GameObject("HandFanAnchor");
        _handAnchor = anchorGo.transform;
        UpdateHandAnchorTransform();
    }

    void UpdateHandAnchorTransform()
    {
        if (_handAnchor == null)
            return;

        if (_camera == null)
            _camera = Camera.main;

        if (_camera == null)
            return;

        if (_handAnchor.parent != _camera.transform)
            _handAnchor.SetParent(_camera.transform, false);

        float halfFovRad = _camera.fieldOfView * 0.5f * Mathf.Deg2Rad;
        // Keep the whole hand at its normal screen size during temporary camera zoom.
        _handZoomScale = Mathf.Tan(halfFovRad) / Mathf.Tan(GameSettings.Fov * 0.5f * Mathf.Deg2Rad);
        float frustumHeight = 2f * handDistance * Mathf.Tan(halfFovRad);
        float cardViewportHeight = GetCardViewportHeight(frustumHeight);

        // Raise the whole fan from the start; unlocking capacity never makes it jump position.
        float centerViewportY = cardViewportHeight * (0.5f - bottomClipPercent) + HandViewportLift;
        float localY = (centerViewportY - 0.5f) * frustumHeight - handDownwardOffset * _handZoomScale;

        _handAnchor.localPosition = new Vector3(0f, localY, handDistance);
        _handAnchor.localRotation = Quaternion.identity;
    }

    float GetCardViewportHeight(float frustumHeight)
    {
        float cardWorldHeight = CardDimensions.Height * EffectiveHeldScale;
        return cardWorldHeight / frustumHeight;
    }

    public bool TryPickup(WorldCard card)
    {
        return TryPickup(card, playSound: true);
    }

    public bool TryPickup(WorldCard card, bool playSound)
    {
        return TryPickup(card, playSound, -1);
    }

    public bool TryPickupForSkill(WorldCard card, int sequenceIndex, WorldCard selected = null)
    {
        return TryPickup(card, sequenceIndex == 0, Mathf.Max(0, sequenceIndex), selected);
    }

    internal float SkillPickupDuration(int sequenceIndex) => _camera != null
        ? Mathf.Max(0.1f, skillPickupFlightDuration) + sequenceIndex * Mathf.Max(0f, skillPickupStagger) + Mathf.Max(0f, skillPickupSettleDuration)
        : Mathf.Max(0.05f, pickupFlightDuration);

    bool TryPickup(WorldCard card, bool playSound, int skillSequenceIndex, WorldCard selected = null)
    {
        if (card == null || card.IsInHand || card.IsFlyingToShelf || card.IsShelfRowCompleteLocked || IsHandInputLocked)
            return false;

        if (OccupiedHandSlots >= CardDimensions.MaxHandSize)
            return false;

        if (skillSequenceIndex >= 0 && (CoopSession.InShop || CoopShopCards.Controls(card)))
            return CoopShopCards.Active?.RequestAssemblePickup(card, selected ?? SelectedHeldCard) == true;

        if (CoopShopCards.Controls(card))
            return CoopShopCards.Active.RequestPickup(card);

        return AnimateCardPickup(card, playSound, skillSequenceIndex);
    }

    internal bool AnimateCardPickup(WorldCard card, bool playSound = true, int skillSequenceIndex = -1)
    {
        if (!card || _cards.Contains(card) || OccupiedHandSlots >= CardDimensions.MaxHandSize) return false;
        EnsureHandAnchor();
        UpdateHandAnchorTransform();

        _cards.Add(card);
        AddHandFanEntry(new HandFanEntry { Card = card });

        if (GetHandFanCount() == 1)
            _selectedIndex = 0;

        if (skillSequenceIndex >= 0 && _camera != null)
        {
            float duration = Mathf.Max(0.1f, skillPickupFlightDuration);
            float delay = skillSequenceIndex * Mathf.Max(0f, skillPickupStagger);
            float settle = Mathf.Max(0f, skillPickupSettleDuration);
            // Reserve the card and stop its physics now. Only its visual motion is delayed.
            card.BeginPickupFlight(_handAnchor, EffectiveHeldScale, duration, pickupFlightArcHeight,
                () => { if (card != null && card.IsHeld && _cards.Contains(card)) SelectRightmostFanEntry(); });
            card.ConfigureSkillPickupFlight(_camera.transform, delay, skillSequenceIndex, settle);
        }
        else
        {
            card.BeginPickupFlight(_handAnchor, EffectiveHeldScale, pickupFlightDuration, pickupFlightArcHeight,
                () => OnCardPickupFlightComplete(card));
        }
        if (skillSequenceIndex >= 0) _skillPickupBatchDuration = SkillPickupDuration(skillSequenceIndex);
        if (playSound)
            GameSoundEffects.Play(GameSoundEffects.Id.CardPickup);
        GameSaveSignals.MarkDirty();
        return true;
    }

    public void SelectRightmostFanEntry()
    {
        int fanCount = GetHandFanCount();
        if (fanCount <= 0)
            return;

        _selectedIndex = fanCount - 1;
    }

    void OnCardPickupFlightComplete(WorldCard card)
    {
        if (card && card.IsHeld && _cards.Contains(card)) SelectRightmostFanEntry();
    }

    public bool HasSelectedHeldCard()
    {
        return GetSelectedHeldCard() != null;
    }

    public WorldCard SelectedHeldCard => GetSelectedHeldCard();

    public bool TryTakeSelectedHeldCard(out WorldCard card)
    {
        card = GetSelectedHeldCard();
        if (card == null || CoopShopCards.Controls(card))
        {
            card = null;
            return false;
        }

        RemoveFromHand(card);
        return true;
    }

    internal void RemoveFromHand(WorldCard card)
    {
        if (!_cards.Remove(card)) return;
        RemoveHandFanEntry(card);
        ClampSelectionIndex();
        ApplyFanLayout();
    }

    /// <summary>
    /// Puts a card taken with <see cref="TryTakeSelectedHeldCard"/> back into the hand. Taking a card
    /// does not change its hand state, so it is still Held and <see cref="TryPickup"/> would reject
    /// it — callers that abort a placement must use this instead.
    /// </summary>
    public void ReturnHeldCard(WorldCard card)
    {
        if (card == null)
            return;

        if (!card.IsHeld)
        {
            TryPickup(card);
            return;
        }

        if (_cards.Contains(card))
        {
            if (!HasHandFanEntry(card))
                AddHandFanEntry(new HandFanEntry { Card = card });
            _selectedIndex = GetFanIndexForCard(card);
            ClampSelectionIndex();
            ApplyFanLayout();
            return;
        }

        if (OccupiedHandSlots >= CardDimensions.MaxHandSize)
            return;

        _cards.Add(card);

        if (!HasHandFanEntry(card))
            AddHandFanEntry(new HandFanEntry { Card = card });

        _selectedIndex = GetFanIndexForCard(card);
        ClampSelectionIndex();
        ApplyFanLayout();
    }

    /// <summary>Pack counterpart of <see cref="ReturnHeldCard"/>.</summary>
    public void ReturnHeldPack(WorldBoosterPack pack)
    {
        if (pack == null || !pack.IsHeld)
            return;

        if (!_heldPacks.Contains(pack))
            _heldPacks.Add(pack);

        if (!HasHandFanEntry(pack))
            AddHandFanEntry(new HandFanEntry { Pack = pack });

        ClampSelectionIndex();
    }

    /// <summary>
    /// Safety net against hand-list desync: anything still parented to the hand anchor and reporting
    /// Held must be tracked, otherwise selection, drop and shelf placement all read an empty hand and
    /// the card can never leave the player's hand again. Costs one child-count compare per frame while
    /// the hand is consistent, which is every frame in normal play.
    /// </summary>
    void ReclaimOrphanedHeldItems()
    {
        if (_handAnchor == null)
            return;

        int childCount = _handAnchor.childCount;
        if (childCount == 0 || childCount <= GetHandFanCount())
            return;

        for (int i = 0; i < childCount; i++)
        {
            Transform child = _handAnchor.GetChild(i);

            if (child.TryGetComponent(out WorldCard card))
            {
                if (card.IsHeld && !_cards.Contains(card))
                    ReturnHeldCard(card);

                continue;
            }

            if (child.TryGetComponent(out WorldBoosterPack pack)
                && pack.IsHeld
                && !_heldPacks.Contains(pack))
            {
                ReturnHeldPack(pack);
            }
        }
    }

    bool HasHandFanEntry(WorldCard card)
    {
        for (int i = 0; i < _handFanOrder.Count; i++)
        {
            if (_handFanOrder[i].Card == card)
                return true;
        }

        return false;
    }

    bool HasHandFanEntry(WorldBoosterPack pack)
    {
        for (int i = 0; i < _handFanOrder.Count; i++)
        {
            if (_handFanOrder[i].Pack == pack)
                return true;
        }

        return false;
    }

    public bool TryPickupPack(WorldBoosterPack pack)
    {
        return TryPickupPack(pack, playSound: true);
    }

    public bool TryPickupPack(WorldBoosterPack pack, bool playSound)
    {
        if (pack == null || pack.IsInHand || pack.State == WorldBoosterPack.PackState.FlyingToHand || !CanPickUpPack)
            return false;

        if (CoopShopCards.ControlsPack(pack)) return CoopShopCards.Active.PickupPack(pack);
        return AnimatePackPickup(pack, playSound);
    }

    internal bool AnimatePackPickup(WorldBoosterPack pack, bool playSound = true)
    {
        if (!pack || _heldPacks.Contains(pack) || !CanPickUpPack) return false;
        EnsureHandAnchor();
        UpdateHandAnchorTransform();
        _heldPacks.Add(pack);
        AddHandFanEntry(new HandFanEntry { Pack = pack });

        pack.BeginPickupFlight(
            _handAnchor,
            EffectiveHeldScale,
            pickupFlightDuration,
            pickupFlightArcHeight,
            () => { if (pack && pack.IsHeld && _heldPacks.Contains(pack)) SelectRightmostFanEntry(); });
        if (playSound)
            GameSoundEffects.Play(GameSoundEffects.Id.CardPickup);
        GameSaveSignals.MarkDirty();
        return true;
    }

    public bool TryOpenHeldPackFromInput()
    {
        if (HasHeldPack && !IsPackSelected)
            SelectLastHeldPack();

        WorldBoosterPack pack = ResolveHeldPackToOpen();
        if (!CanOpenHeldPack(pack) || _openPackRoutine != null) return false;
        return CoopShopCards.Active != null ? CoopShopCards.Active.OpenPack(pack, this) : BeginPackOpening(pack);
    }

    internal bool BeginPackOpening(WorldBoosterPack pack)
    {
        if (!CanOpenHeldPack(pack) || _openPackRoutine != null)
            return false;

        if (!pack.TryGetFixedContents(out _, out string contentsError))
        {
            Debug.LogWarning("[Pack] " + pack.name + ": " + contentsError, pack);
            return false;
        }

        if (_camera == null)
            _camera = Camera.main;

        if (_camera == null)
            return false;

        _isOpeningPack = true;
        _openPackRoutine = StartCoroutine(OpenHeldPackRoutine(pack));
        return true;
    }

    System.Collections.IEnumerator OpenHeldPackRoutine(WorldBoosterPack pack)
    {
        if (pack == null || !pack.IsHeld)
        {
            _isOpeningPack = false;
            _openPackRoutine = null;
            yield break;
        }

        SetPackOpenMovementLocked(true);
        _heldPacks.Remove(pack);
        RemoveHandFanEntry(pack);

        try
        {
            yield return PackOpenSequence.Run(this, pack, _camera);
        }
        finally
        {
            // The sequence normally clears these itself, but if it ever stops early the player would
            // be left unable to move, drop or interact with anything at all.
            if (_packOpenMovementLocked)
                SetPackOpenMovementLocked(false);
            SetAwaitingRevealCollect(false);
            SetHandInputLocked(false);
            _isOpeningPack = false;
            _openPackRoutine = null;
            CoopShopCards.Active?.FinishPackOpening(pack);
        }
    }

    public void ClearHeldPackReference(WorldBoosterPack pack = null)
    {
        if (pack != null)
        {
            _heldPacks.Remove(pack);
            RemoveHandFanEntry(pack);
        }
        ClampSelectionIndex();
    }

    public void SetHandInputLocked(bool locked)
    {
        _handInputLocked = locked;
    }

    public void SetPackOpenMovementLocked(bool locked)
    {
        _packOpenMovementLocked = locked;
    }

    public void SetAwaitingRevealCollect(bool awaiting)
    {
        _awaitingRevealCollect = awaiting;
        if (!awaiting)
            _revealCollectRequested = false;
    }

    public void RequestRevealCollect()
    {
        if (_awaitingRevealCollect)
            _revealCollectRequested = true;
    }

    public bool ConsumeRevealCollectRequest()
    {
        if (!_revealCollectRequested)
            return false;

        _revealCollectRequested = false;
        return true;
    }

    public string GetRevealCollectPromptText()
    {
        return _awaitingRevealCollect
            ? PackActionPrompt.Format(Localization.Get(LocalizationKeys.PromptCollectCards))
            : string.Empty;
    }

    public bool AddRevealedCard(WorldCard card, float duration, float arcHeight)
    {
        if (card == null) return false;
        if (_cards.Contains(card)) return true;
        if (OccupiedHandSlots >= CardDimensions.MaxHandSize) return false;

        EnsureHandAnchor();
        UpdateHandAnchorTransform();

        _cards.Add(card);
        AddHandFanEntry(new HandFanEntry { Card = card });

        card.BeginPickupFlight(
            _handAnchor,
            EffectiveHeldScale,
            duration,
            arcHeight,
            () =>
            {
                OnCardPickupFlightComplete(card);
                AssemblePickupTrail.PlayHandArrival(card);
                GameSoundEffects.PlayPack(GameSoundEffects.PackId.WhileGathering);
            });
        GameSaveSignals.MarkDirty();
        return true;
    }

    public bool TryDropHeldPack()
    {
        if (!IsPackSelected || IsHandInputLocked)
            return false;

        if (_camera == null)
            _camera = Camera.main;

        if (_camera == null)
            return false;

        WorldBoosterPack pack = GetSelectedHeldPack();
        if (pack == null)
            return false;

        Vector3 handPos = pack.transform.position;
        Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        Vector3 aimPoint = GetReticleAimPoint(aimRay);
        Vector3 throwDirection = aimPoint - handPos;
        if (throwDirection.sqrMagnitude < 0.0001f)
            throwDirection = aimRay.direction;
        else
            throwDirection.Normalize();

        if (CoopShopCards.ControlsPack(pack)) return CoopShopCards.Active.ThrowPack(pack, throwDirection * throwSpeed);
        ClearHeldPackReference(pack);
        pack.SetHandSelected(false);
        pack.DropWithPhysics(throwDirection * throwSpeed, dropScaleTransitionDuration);
        GameSaveSignals.MarkDirty();
        GameSoundEffects.Play(GameSoundEffects.Id.CardThrow);
        return true;
    }

    public string GetSelectedPackPromptText()
    {
        if (!IsPackSelected)
            return string.Empty;

        if (!IsHandInputLocked
            && AvailableSlotsAfterOpeningSelectedPack >= CardDimensions.CardsPerBoosterPack)
            return PackActionPrompt.Format(Localization.Get(LocalizationKeys.PromptOpenPack));

        int slotsNeeded = CardDimensions.CardsPerBoosterPack - CardDimensions.HandSlotsPerBoosterPack;
        return Localization.Format(LocalizationKeys.PromptNeedHandSlots, slotsNeeded);
    }

    public bool IsSelectedPackOpenBlocked()
    {
        if (!HasHeldPack)
            return false;

        return IsHandInputLocked
            || AvailableSlotsAfterOpeningSelectedPack < CardDimensions.CardsPerBoosterPack;
    }

    void SelectLastHeldPack()
    {
        for (int i = _handFanOrder.Count - 1; i >= 0; i--)
        {
            HandFanEntry entry = _handFanOrder[i];
            if (entry.Pack != null && entry.Pack.IsHeld)
            {
                _selectedIndex = GetFanIndexForPack(entry.Pack);
                return;
            }
        }
    }

    void UpdatePackPickupFlight()
    {
        if (_handFanOrder.Count == 0 || _handAnchor == null)
            return;

        HandFanLayoutSettings layout = BuildLayoutSettings();
        int fanCount = Mathf.Max(1, GetHandFanCount());

        for (int i = 0; i < _handFanOrder.Count; i++)
        {
            WorldBoosterPack pack = _handFanOrder[i].Pack;
            if (pack == null || pack.State != WorldBoosterPack.PackState.FlyingToHand)
                continue;

            int fanIndex = GetFanIndexForPack(pack);
            HandCardPose targetPose = HandFanLayout.GetPose(fanIndex, fanCount, layout, false);
            Vector3 targetWorldPos = _handAnchor.TransformPoint(targetPose.LocalPosition);
            Quaternion targetWorldRot = _handAnchor.rotation * targetPose.LocalRotation;
            pack.UpdatePickupFlight(targetWorldPos, targetWorldRot, EffectiveHeldScale);
        }
    }

    public bool TryDropSelectedKey()
    {
        var key = SelectedHeldKey;
        if (key == null || IsHandInputLocked) return false;
        if (_camera == null) _camera = Camera.main;
        if (_camera == null) return false;
        Ray ray = _camera.ViewportPointToRay(new Vector3(.5f, .5f, 0));
        Vector3 direction = GetReticleAimPoint(ray) - key.VisualRoot.position;
        if (!key.DropFromHand((direction.sqrMagnitude > .0001f ? direction.normalized : ray.direction) * throwSpeed)) return false;
        GameSoundEffects.Play(GameSoundEffects.Id.CardThrow);
        GameSaveSignals.MarkDirty();
        return true;
    }

    public bool TryDropSelectedCard()
    {
        if (_cards.Count == 0 || IsHandInputLocked || IsPackSelected)
            return false;

        if (_camera == null)
            _camera = Camera.main;

        if (_camera == null)
            return false;

        WorldCard selectedCard = GetSelectedHeldCard();
        if (!selectedCard) return false;

        Vector3 handPos = selectedCard.transform.position;
        Ray aimRay = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        Vector3 aimPoint = GetReticleAimPoint(aimRay);
        Vector3 throwDirection = aimPoint - handPos;
        if (throwDirection.sqrMagnitude < 0.0001f)
            throwDirection = aimRay.direction;
        else
            throwDirection.Normalize();

        Vector3 velocity = throwDirection * throwSpeed;
        if (CoopShopCards.Controls(selectedCard))
            return CoopShopCards.Active.RequestThrow(selectedCard, velocity);
        RemoveFromHand(selectedCard);
        selectedCard.DropWithPhysics(velocity, dropScaleTransitionDuration);
        GameSoundEffects.Play(GameSoundEffects.Id.CardThrow);
        GameSaveSignals.MarkDirty();
        return true;
    }

    Vector3 GetReticleAimPoint(Ray aimRay)
    {
        Vector3 aimPoint = aimRay.GetPoint(throwAimFallbackDistance);

        CardLayers.EnsureInitialized();
        int mask = CoopActorCollision.EnvironmentMask(~CardLayers.WorldCardMask);
        int hitCount = Physics.RaycastNonAlloc(
            aimRay,
            ThrowAimHits,
            throwAimFallbackDistance,
            mask,
            QueryTriggerInteraction.Ignore);

        float bestDistance = float.MaxValue;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = ThrowAimHits[i];
            if (hit.collider == null)
                continue;
            if (hit.collider.GetComponentInParent<FirstPersonController>() != null)
                continue;
            if (hit.distance >= bestDistance)
                continue;

            bestDistance = hit.distance;
            aimPoint = hit.point;
        }

        return aimPoint;
    }

    void ClampSelectionIndex()
    {
        int fanCount = GetHandFanCount();
        if (fanCount == 0)
        {
            _selectedIndex = 0;
            return;
        }

        _selectedIndex = Mathf.Clamp(_selectedIndex, 0, fanCount - 1);

        if (!IsHandFanIndexSelectable(_selectedIndex))
        {
            for (int i = 0; i < fanCount; i++)
            {
                if (IsHandFanIndexSelectable(i))
                {
                    _selectedIndex = i;
                    return;
                }
            }
        }
    }

    void UpdatePickupFlights()
    {
        if (_cards.Count == 0 || _handAnchor == null)
            return;

        HandFanLayoutSettings layout = BuildLayoutSettings();
        int fanCount = Mathf.Max(1, GetHandFanCount());

        for (int i = 0; i < _cards.Count; i++)
        {
            WorldCard card = _cards[i];
            if (!card.IsFlyingToHand)
                continue;

            HandCardPose targetPose = HandFanLayout.GetPose(GetFanIndexForCard(card), fanCount, layout, false);
            Vector3 targetWorldPos = _handAnchor.TransformPoint(targetPose.LocalPosition);
            Quaternion targetWorldRot = _handAnchor.rotation * targetPose.LocalRotation;
            card.UpdatePickupFlight(targetWorldPos, targetWorldRot, EffectiveHeldScale);
        }
    }

    void ApplyFanLayout()
    {
        if (_handAnchor == null)
            return;

        ClampSelectionIndex();

        int fanCount = GetHandFanCount();
        if (fanCount == 0)
            return;

        HandFanLayoutSettings layout = BuildLayoutSettings();
        WorldBoosterPack selectedPack = GetSelectedHeldPack();
        bool packSelected = selectedPack != null;
        WorldCard selectedCard = packSelected ? null : GetSelectedHeldCard();
        int fanIndex = 0;
        int siblingIndex = 0;

        for (int i = 0; i < _handFanOrder.Count; i++)
        {
            HandFanEntry entry = _handFanOrder[i];
            if (!EntryOccupiesFanSlot(entry))
                continue;

            if (entry.Card != null)
            {
                WorldCard card = entry.Card;
                if (card.IsFlyingToHand)
                {
                    // Flying cards already own their slots, including during Assemble's stagger.
                    fanIndex++;
                    continue;
                }

                bool isSelected = !packSelected && selectedCard != null && card == selectedCard;
                card.ApplyFanPose(fanIndex, fanCount, layout, isSelected);
                if (!isSelected)
                {
                    if (card.transform.GetSiblingIndex() != siblingIndex)
                        card.transform.SetSiblingIndex(siblingIndex);
                    siblingIndex++;
                }
                fanIndex++;
                continue;
            }

            if (entry.Key != null)
            {
                entry.Key.ApplyHandPose(_handAnchor, HandFanLayout.GetPose(fanIndex, fanCount, layout, fanIndex == _selectedIndex), fanIndex == _selectedIndex);
                fanIndex++;
                continue;
            }

            WorldBoosterPack pack = entry.Pack;
            if (pack == null || !pack.IsHeld)
            {
                pack?.SetHandSelected(false);
                continue;
            }

            bool isPackSelected = packSelected && pack == selectedPack;
            HandFanLayoutSettings packLayout = layout;
            if (isPackSelected)
                packLayout.SelectedForwardMargin += PackVisualSettings.GetHeldForwardExtraOrDefault();
            HandCardPose packPose = HandFanLayout.GetPose(fanIndex, fanCount, packLayout, isPackSelected);
            pack.ApplyHeldPose(packPose.LocalPosition, packPose.LocalRotation, packPose.Scale);
            pack.SetHandSelected(isPackSelected);
            if (!isPackSelected)
            {
                if (pack.transform.GetSiblingIndex() != siblingIndex)
                    pack.transform.SetSiblingIndex(siblingIndex);
                siblingIndex++;
            }
            fanIndex++;
        }

        // Selected item stays last. Do not move it to the middle and back on
        // every frame: that repeatedly invalidates the hand's transform hierarchy.
        if (selectedCard != null && selectedCard.transform.GetSiblingIndex() != _handAnchor.childCount - 1)
            selectedCard.transform.SetAsLastSibling();
        else if (selectedPack != null && selectedPack.transform.GetSiblingIndex() != _handAnchor.childCount - 1)
            selectedPack.transform.SetAsLastSibling();
    }

    WorldCard GetSelectedHeldCard()
    {
        if (IsPackSelected || _cards.Count == 0)
            return null;

        if (!TryGetEntryAtFanIndex(_selectedIndex, out HandFanEntry entry))
            return null;

        WorldCard card = entry.Card;
        return card != null && (card.IsHeld || card.IsFlyingToHand) ? card : null;
    }

    int CountHeldCards()
    {
        int heldCount = 0;
        for (int i = 0; i < _cards.Count; i++)
        {
            WorldCard card = _cards[i];
            if (card != null && card.IsInHand)
                heldCount++;
        }

        return heldCount;
    }

    int CountHeldPacks()
    {
        int heldCount = 0;
        for (int i = 0; i < _heldPacks.Count; i++)
        {
            if (_heldPacks[i] != null && _heldPacks[i].IsHeld)
                heldCount++;
        }

        return heldCount;
    }

    HandFanLayoutSettings BuildLayoutSettings()
    {
        // Keep the original ten-card depth envelope. Extra slots overlap more,
        // rather than pulling the rightmost card closer and outside the screen.
        int fanCount = GetHandFanCount();
        float depthFit = fanCount > CardDimensions.BaseHandSize
            ? (CardDimensions.BaseHandSize - 1f) / (fanCount - 1f) : 1f;
        return new HandFanLayoutSettings
        {
            HeldScale = EffectiveHeldScale,
            CardPitchDegrees = cardPitchDegrees,
            CardDepthStep = cardDepthStep * depthFit,
            CardVisualOffsetY = cardVisualOffsetY,
            MinFanAngle = minFanAngle,
            MaxFanAngle = maxFanAngle,
            FanAngleRampCardSpan = fanAngleRampCardSpan,
            FanAngleHardCap = fanAngleHardCap,
            Radius = radius * _handZoomScale,
            FanPivotY = fanPivotY * _handZoomScale,
            VerticalCurve = verticalCurve * _handZoomScale,
            MaxWidth = maxWidth * _handZoomScale,
            ExtraMaxWidthPerCard = extraMaxWidthPerCard * _handZoomScale,
            MaxWidthClamp = maxWidthClamp * _handZoomScale,
            MinCardSpacing = minCardSpacing * _handZoomScale,
            MaxCardSpacing = maxCardSpacing * _handZoomScale,
            SelectedLift = CardDimensions.Height * EffectiveHeldScale * selectedLiftPercent,
            SelectedForwardMargin = selectedForwardMargin,
        };
    }

    public bool TryTakeHeldCardForSkill(WorldCard card)
    {
        if (IsHandInputLocked || card == null || CoopSession.InShop || CoopShopCards.Controls(card) || !card.IsHeld || !_cards.Contains(card)) return false;
        RemoveFromHand(card);
        return true;
    }

    public bool SortHeldCardsForSkill()
    {
        if (IsHandInputLocked || _cards.Count == 0 || _cards.Count + _heldPacks.Count < 2) return false;
        foreach (WorldCard card in _cards) if (card == null || !card.IsHeld) return false;
        foreach (WorldBoosterPack pack in _heldPacks) if (pack == null || !pack.IsHeld) return false;
        int fanCards = 0;
        foreach (HandFanEntry entry in _handFanOrder) if (entry.Card != null) fanCards++;
        if (fanCards != _cards.Count) return false;
        HandFanEntry selected = _selectedIndex >= 0 && _handFanOrder.Count > _selectedIndex ? _handFanOrder[_selectedIndex] : default;
        _cards.Sort(CompareCardGroupsForHandSort);
        if (selected.Card != null)
            foreach (WorldCard card in _cards)
                if (CompareHandSortGroups(card, selected.Card) == 0)
                {
                    selected = new HandFanEntry { Card = card };
                    break;
                }
        // Keep packs in their existing relative order, after every normal/PSA card.
        _handFanOrder.RemoveAll(entry => entry.Card != null);
        for (int i = 0; i < _cards.Count; i++)
            _handFanOrder.Insert(i, new HandFanEntry { Card = _cards[i] });
        for (int i = 0; i < _handFanOrder.Count; i++)
            if ((selected.Card != null && _handFanOrder[i].Card == selected.Card)
                || (selected.Pack != null && _handFanOrder[i].Pack == selected.Pack)
                || (selected.Key != null && _handFanOrder[i].Key == selected.Key)) _selectedIndex = i;
        ApplyFanLayout();
        GameSaveSignals.MarkDirty();
        return true;
    }

    // Keep each shelf series together in the hand; numbering only orders that group.
    // Autoshelving retains its existing numeric comparison below.
    static int CompareCardGroupsForHandSort(WorldCard a, WorldCard b)
    {
        int result = CompareHandSortGroups(a, b);
        return result != 0 ? result : CompareCardsForSkill(a, b);
    }

    static int CompareHandSortGroups(WorldCard a, WorldCard b)
    {
        int result = a.UsesPsaSlab.CompareTo(b.UsesPsaSlab);
        if (result != 0) return result;
        if (a.UsesPsaSlab)
        {
            result = ((int)a.PsaSet).CompareTo((int)b.PsaSet);
            if (result == 0) result = a.PsaSlotNumber.CompareTo(b.PsaSlotNumber);
        }
        else
        {
            CardShelfSeries.TryGetSeriesId(a.Definition, out string leftSeries);
            CardShelfSeries.TryGetSeriesId(b.Definition, out string rightSeries);
            result = string.CompareOrdinal(leftSeries, rightSeries);
        }
        return result;
    }

    public static int CompareCardsForSkill(WorldCard a, WorldCard b)
    {
        int left = a.UsesPsaSlab ? a.PsaSlotNumber : a.ShelfSlotNumber;
        int right = b.UsesPsaSlab ? b.PsaSlotNumber : b.ShelfSlotNumber;
        int result = left.CompareTo(right);
        if (result == 0) result = a.UsesPsaSlab.CompareTo(b.UsesPsaSlab);
        if (result == 0 && a.UsesPsaSlab)
        {
            result = ((int)a.PsaSet).CompareTo((int)b.PsaSet);
            if (result == 0) result = a.PsaVariantIndex.CompareTo(b.PsaVariantIndex);
        }
        if (result == 0)
            result = string.CompareOrdinal(a.Definition != null ? a.Definition.DefinitionId : "",
                b.Definition != null ? b.Definition.DefinitionId : "");
        return result != 0 ? result : string.CompareOrdinal(PersistentId.Resolve(a), PersistentId.Resolve(b));
    }

    public void CopyHeldCards(List<WorldCard> destination)
    {
        if (destination == null)
            return;

        destination.Clear();
        destination.AddRange(_cards);
    }

    public void CopyHeldPacks(List<WorldBoosterPack> destination)
    {
        if (destination == null)
            return;

        destination.Clear();
        destination.AddRange(_heldPacks);
    }

    /// <summary>
    /// Test-only: empties the hand lists without dropping items. Placement code then seats them.
    /// </summary>
    public void DetachAllHeldItems(List<WorldCard> cardsOut, List<WorldBoosterPack> packsOut)
    {
        if (cardsOut != null)
        {
            cardsOut.Clear();
            cardsOut.AddRange(_cards);
        }

        if (packsOut != null)
        {
            packsOut.Clear();
            packsOut.AddRange(_heldPacks);
        }

        _cards.Clear();
        _heldPacks.Clear();
        _handFanOrder.RemoveAll(entry => entry.Key == null);
        _selectedIndex = 0;

        if (_openPackRoutine != null)
        {
            StopCoroutine(_openPackRoutine);
            _openPackRoutine = null;
        }

        _isOpeningPack = false;
        SetAwaitingRevealCollect(false);
        SetHandInputLocked(false);
        SetPackOpenMovementLocked(false);
    }

    public bool RestoreHeldCard(WorldCard card)
    {
        if (card == null)
            return false;

        if (!_cards.Contains(card) && OccupiedHandSlots >= CardDimensions.MaxHandSize)
            return false;

        EnsureHandAnchor();
        UpdateHandAnchorTransform();
        if (!_cards.Contains(card))
            _cards.Add(card);
        if (!HasHandFanEntry(card))
            AddHandFanEntry(new HandFanEntry { Card = card });

        card.RestoreIntoHand(_handAnchor, EffectiveHeldScale);
        ClampSelectionIndex();
        ApplyFanLayout();
        return true;
    }

    public bool RestoreHeldPack(WorldBoosterPack pack)
    {
        if (pack == null)
            return false;

        EnsureHandAnchor();
        UpdateHandAnchorTransform();
        if (!_heldPacks.Contains(pack))
            _heldPacks.Add(pack);
        if (!HasHandFanEntry(pack))
            AddHandFanEntry(new HandFanEntry { Pack = pack });

        pack.RestoreIntoHand(_handAnchor, EffectiveHeldScale);
        ClampSelectionIndex();
        ApplyFanLayout();
        return true;
    }

    public string[] CaptureHandOrder()
    {
        var ids = new List<string>(_handFanOrder.Count);
        foreach (HandFanEntry entry in _handFanOrder)
        {
            GameObject item = entry.Card != null ? entry.Card.gameObject : entry.Pack != null ? entry.Pack.gameObject : null;
            if (entry.Key != null) ids.Add("minor-key:" + entry.Key.SkillIndex);
            else if (item != null) ids.Add(PersistentId.GetOrCreate(item).Value);
        }
        return ids.ToArray();
    }

    public void RestoreHandOrder(string[] ids)
    {
        if (ids == null) return;
        int next = 0;
        foreach (string id in ids)
        {
            if (string.IsNullOrEmpty(id)) continue;
            // At most ten entries. Moving only known entries also tolerates missing/older cards.
            for (int i = next; i < _handFanOrder.Count; i++)
            {
                HandFanEntry entry = _handFanOrder[i];
                GameObject item = entry.Card != null ? entry.Card.gameObject : entry.Pack != null ? entry.Pack.gameObject : null;
                string entryId = entry.Key != null ? "minor-key:" + entry.Key.SkillIndex : item != null ? PersistentId.Resolve(item) : null;
                if (entryId != id) continue;
                _handFanOrder.RemoveAt(i);
                _handFanOrder.Insert(next++, entry);
                break;
            }
        }
        // RestoreSelectionIndex applies the final pose after this order has been restored.
    }

    public void RestoreSelectionIndex(int index)
    {
        _selectedIndex = index;
        ClampSelectionIndex();
        ApplyFanLayout();
    }

    struct HandFanEntry
    {
        public WorldCard Card;
        public WorldBoosterPack Pack;
        public WorldMinorSkillKey Key;
    }
}
