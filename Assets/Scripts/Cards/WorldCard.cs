using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// A card lying in the world. Press E to pick up into the right hand.
/// Static world cards render through <see cref="CardInstancedRenderManager"/>; visuals/outlines spawn lazily.
/// </summary>
[SelectionBase]
public class WorldCard : MonoBehaviour, IInteractable, IInteractionHighlight
{
    enum HandState
    {
        World,
        FlyingToHand,
        FlyingToShelf,
        Held,
        PackReveal,
    }

    enum ShelfPlacementStatus
    {
        None,
        Correct,
        Incorrect,
    }

    const int ShelfPlacementFlashPulses = 2;
    const float ShelfPlacementFlashOnSeconds = 0.12f;
    const float ShelfPlacementFlashOffSeconds = 0.1f;
    /// <summary>
    /// Instanced ground draw is a one-sided quad. Only clearly face-up roots are safe;
    /// tilted / face-down cards keep a two-sided mesh so they stay visible.
    /// </summary>
    const float InstancedFaceUpMinY = 0.72f;

    [SerializeField] string cardLabel = "Card";
    [SerializeField] CardDefinition definition;
    [SerializeField] int paletteIndex;
    [Tooltip("0 = normal kart. 7–10 = PSA dolap slot numarası.")]
    [SerializeField] int psaSlotNumber;
    [Tooltip("PSA slot içindeki varyant (psa_7_1 → 1, psa_7_2 → 2).")]
    [SerializeField] int psaVariantIndex;
    [SerializeField] PsaCardSet psaCardSet;

    Collider _collider;
    PsaCardVisualController _psaController;
    Rigidbody _rigidbody;
    Coroutine _thrownPhysicsRoutine;
    int _thrownLandingScope;
    [SerializeField] Transform _cardVisual;
    bool _cardVisualBound;
    Texture2D _fullDetailTexture;
    bool _handSelected;
    GameObject _outlineObject;
    // Only one hover target is active. Keep one spare border between targets
    // instead of creating/destroying a renderer whenever the camera turns.
    static GameObject _spareInteractionOutline;
    GameObject _handSelectionOutlineObject;
    GameObject _shelfStatusOutlineObject;
    ShelfPlacementStatus _shelfPlacementStatus = ShelfPlacementStatus.None;
    Coroutine _shelfPlacementFlashRoutine;
    ShelfCompletionEffect.Handle _shelfRowCompleteEffect;
    HandState _handState = HandState.World;
    bool _authoredPhysicsItem;
    bool _usesReplicatedPhysicsPose;
    float _packRevealFlipT;
    Transform _handAnchor;
    bool _interactionHighlighted;
    float _flightStartWorldScale = 1f;
    float _flightTargetHandScale = 1f;
    float _flightElapsed;
    float _flightDuration;
    Vector3 _flightStartWorldPos;
    Quaternion _flightStartWorldRot;
    float _flightArcHeight;
    System.Action _onPickupFlightComplete;
    Transform _skillPickupView;
    float _skillPickupSide;
    float _skillPickupLane;
    float _skillPickupSettleDuration;
    float _skillPickupSettleStarted;
    bool _skillPickupSettling;
    Vector3 _skillPickupArrivalPosition;
    Quaternion _skillPickupArrivalRotation;
    AssemblePickupTrail.Emitter _skillPickupTrail;
    Transform _shelfFlightSlot;
    float _shelfFlightSurfacePadding;
    System.Action _onShelfFlightComplete;
    bool _usePsaCabinetPlacement;
    bool _psaCabinetPlaced;
    Vector3 _psaCabinetLocalPosition;
    Quaternion _psaCabinetLocalRotation;
    Vector3 _psaCabinetLocalScale = Vector3.one * CardDimensions.GroundCardScale;
    int _groundStackLayer;
    bool _worldColliderRequested;
    bool _landingSurfaceRequested;
    [SerializeField] bool groundShowsBack;

    public bool IsHeld => _handState == HandState.Held;
    public bool IsFlyingToHand => _handState == HandState.FlyingToHand;
    public bool IsFlyingToShelf => _handState == HandState.FlyingToShelf;
    public bool IsPackReveal => _handState == HandState.PackReveal;
    public bool IsInHand => _handState == HandState.Held || _handState == HandState.FlyingToHand;
    public bool HasActivePhysics => _rigidbody != null;
    bool HasActiveShelfCompletionEffect => _shelfRowCompleteEffect != null && _shelfRowCompleteEffect.IsActiveFor(this);
    // Only the short completion animation blocks pickup. Earned progress lives in SkillProgress;
    // completed cards remain movable after that animation, including after loading a save.
    public bool IsShelfRowCompleteLocked => HasActiveShelfCompletionEffect;

    /// <summary>
    /// True for a dynamic physics card, including a sleeping card in a pile. Sleeping bodies
    /// remain dynamic so contacts and removal of their support can wake them naturally.
    /// </summary>
    public bool IsPhysicsSimulating => _rigidbody != null && !_rigidbody.isKinematic;
    internal bool CanUseWorldAtlas => _handState == HandState.World && !UsesPsaSlab
        && !_interactionHighlighted && _fullDetailTexture == null && !HasShelfPlacementFeedback && !IsPhysicsSimulating && !_usesReplicatedPhysicsPose;
    public int CardDefinitionId => definition != null ? definition.GetEntityId().GetHashCode() : 0;
    public int PaletteIndex => paletteIndex;
    public int GroundStackLayer => _groundStackLayer;
    public bool UsesPsaSlab => PsaArtLibrary.IsCabinetSlotNumber(psaSlotNumber);
    public int PsaSlotNumber => psaSlotNumber;
    public int PsaVariantIndex => Mathf.Max(1, psaVariantIndex);
    public PsaCardSet PsaSet => psaCardSet;
    public bool IsJapanesePsa => UsesPsaSlab && psaCardSet == PsaCardSet.Japanese;
    public float GroundRestLift => UsesPsaSlab && _psaController != null ? _psaController.GroundRestLift : 0f;
    internal Transform RootTransform => transform;
    internal Collider PhysCollider => _collider;
    internal Rigidbody PhysicsBody => _rigidbody;
    internal bool GroundVisualShowsBack => groundShowsBack;
    public CardDefinition Definition => definition;
    public bool HasShelfRules => definition != null;
    public string ShelfCategoryId => definition != null ? definition.ShelfCategoryId : string.Empty;
    public int ShelfSlotNumber => definition != null ? definition.ShelfSlotNumber : 0;
    public bool HasShelfPlacementFeedback =>
        _shelfPlacementStatus != ShelfPlacementStatus.None
        || _shelfPlacementFlashRoutine != null
        || HasActiveShelfCompletionEffect;

    public bool CanUseInstancedRendering =>
        Application.isPlaying
        && !_usesReplicatedPhysicsPose
        && !UsesPsaSlab
        && _handState == HandState.World
        && _rigidbody == null
        && _cardVisual == null
        && !_interactionHighlighted
        && !_authoredPhysicsItem
        && !groundShowsBack
        && transform.up.y >= InstancedFaceUpMinY
        && GetComponentInParent<CardShelfSlot>() == null;

    public bool CanUseInstancedBackRendering =>
        Application.isPlaying
        && !_usesReplicatedPhysicsPose
        && !UsesPsaSlab
        && _handState == HandState.World
        && _rigidbody == null
        && _cardVisual == null
        && !_interactionHighlighted
        && !_authoredPhysicsItem
        && groundShowsBack
        && transform.up.y >= InstancedFaceUpMinY
        && GetComponentInParent<CardShelfSlot>() == null;

    public bool IsGroundFaceDown
    {
        get
        {
            // PSA card-ref uses WorldVisualRotation, so visual.forward points down while the
            // slab is face-up. Hover/refresh then applied a 180° flip and showed the back.
            if (UsesPsaSlab)
                return groundShowsBack || transform.up.y < 0f;

            if (_cardVisual != null)
                return _cardVisual.forward.y < 0f;

            return groundShowsBack || transform.up.y < 0f;
        }
    }

    bool UsesDefinitionFrontArt => definition != null && definition.FrontTexture != null;
    bool _singlePassVisual;
    Material[] _singlePassMaterials;

    public string GetInstancedBatchKey()
    {
        if (CanUseInstancedBackRendering)
        {
            return definition != null && definition.IsJapanese
                ? CardInstancedRenderManager.JapaneseBackBatchKey
                : CardInstancedRenderManager.BackBatchKey;
        }

        if (UsesDefinitionFrontArt && definition != null)
            return definition.DefinitionId;

        return CardInstancedRenderManager.PaletteBatchPrefix + PaletteIndex;
    }

    public void SetGroundStackLayer(int layer)
    {
        _groundStackLayer = Mathf.Max(0, layer);
    }

    /// <summary>
    /// Moves the card and drags its physics body along. Auto Sync Transforms is off project-wide, so
    /// writing the transform alone leaves the collider behind: the card then draws where nothing is
    /// solid, and the next card thrown at it stops on the invisible surface and reads as sunk into it.
    /// </summary>
    public void SetGroundRestPosition(Vector3 position)
    {
        transform.position = position;
        if (_rigidbody != null)
            _rigidbody.position = position;
    }

    /// <summary>World center for ground-card aim tests — matches the visible card.</summary>
    public Vector3 GetGroundQueryCenter()
    {
        return transform.position;
    }

    /// <summary>
    /// Keeps a thrown PSA slab's visible mesh above the floor without flattening its landed rotation.
    /// </summary>
    public void LiftPsaMeshAboveFloor()
    {
        if (!UsesPsaSlab || _psaController == null)
            return;
        if (IsInHand || IsFlyingToShelf || _psaCabinetPlaced || IsInPsaCabinetSlot())
            return;
        if (GetComponentInParent<CardShelfSlot>() != null)
            return;

        _psaController.LiftMeshAboveFloor();
    }

    public void SetGroundShowsBack(bool showsBack)
    {
        if (groundShowsBack == showsBack)
            return;

        groundShowsBack = showsBack;
        if (Application.isPlaying && _handState == HandState.World)
            RefreshRenderMode();
    }

    public void Initialize(CardDefinition cardDefinition, int palette)
    {
        definition = cardDefinition;
        paletteIndex = palette;
        psaSlotNumber = 0;
        psaVariantIndex = 0;
        psaCardSet = PsaCardSet.English;

        if (definition != null && !string.IsNullOrWhiteSpace(definition.DisplayName))
            cardLabel = definition.DisplayName;
    }

    /// <summary>PSA slab kartı — normal kart oyun mantığı, 3D holder görseli.</summary>
    public void InitializePsa(int slotNumber, int variantIndex = 1, PsaCardSet cardSet = PsaCardSet.English)
    {
        definition = null;
        paletteIndex = 0;
        psaSlotNumber = PsaArtLibrary.ClampCabinetSlotNumber(slotNumber);
        psaVariantIndex = Mathf.Max(1, variantIndex);
        psaCardSet = cardSet;
        cardLabel = (cardSet == PsaCardSet.Japanese ? "JP TCG " : "TCG ")
            + psaSlotNumber + "-" + psaVariantIndex;
        _psaController = new PsaCardVisualController(this);
        _psaController.Build(psaSlotNumber, psaVariantIndex, psaCardSet);
    }

    public void Initialize(int definitionId, int palette)
    {
        paletteIndex = palette;
        if (CardCatalog.TryGetById(definitionId.ToString(), out CardDefinition found))
        {
            Initialize(found, palette);
            return;
        }

        CardDefinition legacy = Resources.Load<CardDefinition>("Cards/Definitions/" + definitionId);
        if (legacy != null)
            Initialize(legacy, palette);
    }

    void Awake()
    {
        _collider = GetComponent<Collider>();
        _authoredPhysicsItem = GetComponent<PhysicsLevelItem>() != null
            || GetComponentInParent<PhysicsLevelLayout>() != null
            || !IsUnderScatterRoot(transform);

        Transform existingVisual = transform.Find("CardVisual");
        if (existingVisual != null)
            _cardVisual = existingVisual;

        SetWorldColliderEnabled(false);
    }

    static bool IsUnderScatterRoot(Transform t)
    {
        while (t != null)
        {
            if (t.name == CardScatterUtility.ScatterRootName)
                return true;
            t = t.parent;
        }

        return false;
    }

    void OnEnable()
    {
        if (_handState == HandState.World && IsPhysicsSimulating)
            StartThrownPhysicsMonitor(_rigidbody);

        if (CardInstancedRenderManager.DeferGroundRegistration)
            return;

        TryRegisterInstancedRendering();
    }

    void OnDisable()
    {
        CardWorldAtlasRenderer.Untrack(this);
        CabinetCompletionEffect.CancelForCard(this);
        StopShelfRowCompleteFeedback();
        StopSkillPickupTrail(true);
        ReleaseFullDetailTexture();
        StopThrownPhysicsMonitor();
        CardGroundStack.UntrackPhysicsCard(this);
        CardInstancedRenderManager.ReleaseFromGround(this);
    }

    void OnDestroy()
    {
        CardWorldAtlasRenderer.Untrack(this);
        StopShelfRowCompleteFeedback();
        StopSkillPickupTrail(true);
        ReleaseFullDetailTexture();
        StopThrownPhysicsMonitor();
        CardGroundStack.UntrackPhysicsCard(this);
        CardGroundQuery.UntrackShelfCard(this);
        CardInstancedRenderManager.ReleaseFromGround(this);
        _psaController?.ReleaseOwnedMaterials();
    }

    public Matrix4x4 GetInstancedDrawMatrix()
    {
        Vector3 scale = transform.lossyScale;
        Quaternion visualRotation = transform.rotation * CardArtLibrary.WorldVisualRotation;
        if (IsGroundFaceDown)
            visualRotation *= Quaternion.Euler(180f, 0f, 0f);

        Vector3 position = transform.position;
        if (GroundStackLayer == 0)
            position.y += CardGroundStack.GetUniqueDepthBias(this);
        return Matrix4x4.TRS(position, visualRotation, scale);
    }

    public Bounds GetInstancedCullBounds()
    {
        float scale = Mathf.Max(transform.lossyScale.x, 0.01f);
        Vector3 size = new Vector3(
            CardDimensions.Width * scale,
            CardDimensions.Thickness * scale * 4f,
            CardDimensions.Height * scale);
        return new Bounds(transform.position, size);
    }

    public void SetWorldColliderEnabled(bool enabled)
    {
        _worldColliderRequested = enabled;
        ApplyWorldColliderState();
    }

    public void SetPlayerAimFocus(bool focused)
    {
        if (IsInHand || IsFlyingToShelf || _rigidbody != null)
            return;

        SetWorldColliderEnabled(focused);
    }

    void ApplyWorldColliderState()
    {
        if (_collider == null || IsInHand)
            return;

        // Two independent requesters. Aim/render state must not be able to drop the landing surface that
        // is being held for an item in flight: the interaction prompt refreshes the render mode the moment
        // the aim target changes, which used to switch the collider off mid-flight and let a card thrown at
        // the very card the player is looking at pass straight through it and land underneath.
        _collider.enabled = _worldColliderRequested || _landingSurfaceRequested;

        // Authored floor cards keep solid boxes for throw support. Enabling one on aim must
        // not make the walking controller step onto it and lift the camera. Reapply after
        // activation because pickup/disable can clear ignored pairs; card contacts stay solid.
        if (Application.isPlaying && _collider.enabled && _collider.gameObject.activeInHierarchy)
            CardCollisionUtility.IgnorePlayerCollision(_collider);
    }

    public void SetInteractionHighlight(bool highlighted)
    {
        _interactionHighlighted = highlighted && !IsInHand;
        if (_authoredPhysicsItem && !UsesPsaSlab && _cardVisual != null
            && _handState == HandState.World)
        {
            RefreshFullDetailTexture();
            // Authored cards keep their mesh whether highlighted or not. A hover
            // only changes the border; do not reassign materials or the card pose.
            RefreshInteractionOutline();
            return;
        }
        RefreshRenderMode();
    }

    public string GetPromptText()
    {
        if (IsInHand || IsFlyingToShelf || IsShelfRowCompleteLocked)
            return string.Empty;

        PlayerCardHand hand = PlayerCardHand.Instance;
        if (hand != null && (hand.IsFull || hand.AvailableSlots <= 0))
            return Localization.Format(
                LocalizationKeys.PromptHandFull,
                CardDimensions.MaxHandSize,
                CardDimensions.MaxHandSize);

        return InteractPrompt.Format(Localization.Format(LocalizationKeys.PromptPickUp, ResolvePickupName()));
    }

    string ResolvePickupName()
    {
        if (definition != null && !string.IsNullOrWhiteSpace(definition.DisplayName))
            return definition.DisplayName;
        if (psaSlotNumber > 0)
            return (psaCardSet == PsaCardSet.Japanese ? "JP TCG " : "TCG ")
                + psaSlotNumber + "-" + psaVariantIndex;
        return string.IsNullOrWhiteSpace(cardLabel) ? "Card" : cardLabel;
    }

    public void Interact(GameObject interactor)
    {
        if (IsInHand || IsFlyingToShelf || IsShelfRowCompleteLocked)
            return;

        PlayerCardHand hand = PlayerCardHandResolver.FromInteractor(interactor);

        if (hand == null)
            return;

        hand.TryPickup(this);
    }

    public void BeginPickupFlight(
        Transform handAnchor,
        float targetHandScale,
        float duration,
        float arcHeight,
        System.Action onComplete = null)
    {
        ClearSkillPickupMotion();
        _handState = HandState.FlyingToHand;
        _usesReplicatedPhysicsPose = false;
        _handAnchor = handAnchor;
        _flightTargetHandScale = targetHandScale;
        _flightDuration = Mathf.Max(0.05f, duration);
        _flightElapsed = 0f;
        _flightStartWorldPos = transform.position;
        _flightStartWorldRot = transform.rotation;
        _flightStartWorldScale = transform.localScale.x;
        _flightArcHeight = arcHeight;
        _onPickupFlightComplete = onComplete;

        CardShelfSlot shelfSlot = GetComponentInParent<CardShelfSlot>();
        if (shelfSlot != null)
            shelfSlot.ClearIfMatches(this);

        PsaCabinetSlot psaCabinetSlot = GetComponentInParent<PsaCabinetSlot>();
        if (psaCabinetSlot != null)
            psaCabinetSlot.ClearIfMatches(this);

        _psaCabinetPlaced = false;

        ClearShelfPlacementStatus();
        if (CardInteractionFocus.FocusedCard == this) CardInteractionFocus.ClearFocus();
        CardGroundQuery.UntrackShelfCard(this);
        // Ground registration can disable an authored support collider before RemovePhysics.
        CardThrownPhysics.WakeSupportedBodies(_collider);
        CardInstancedRenderManager.ReleaseFromGround(this);
        CardGroundStack.UntrackPhysicsCard(this);

        SetInteractionHighlight(false);
        SetHandSelected(false);
        RemovePhysics();

        if (_collider != null)
            _collider.enabled = false;

        transform.SetParent(null, true);
        EnsureCardVisual();
        ApplyHandVisualOrientation();
        if (UsesPsaSlab && _psaController != null)
            _psaController.AlignRootRotationForHandPickup();
        RefreshRenderMode();
    }

    // Cosmetic only: ownership, capacity and save state were committed by BeginPickupFlight.
    public void ConfigureSkillPickupFlight(Transform view, float delay, int sequenceIndex, float settleDuration)
    {
        if (_handState != HandState.FlyingToHand || view == null)
            return;

        _skillPickupView = view;
        float side = view.InverseTransformPoint(_flightStartWorldPos).x;
        _skillPickupSide = Mathf.Abs(side) > 0.05f ? Mathf.Sign(side) : (sequenceIndex % 2 == 0 ? -1f : 1f);
        _skillPickupLane = sequenceIndex % 3;
        _skillPickupSettleDuration = Mathf.Max(0f, settleDuration);
        _flightElapsed = -Mathf.Max(0f, delay);
    }

    public void UpdatePickupFlight(Vector3 targetWorldPos, Quaternion targetWorldRot, float targetHandScale = -1f)
    {
        if (_handState != HandState.FlyingToHand)
            return;

        if (targetHandScale > 0f) _flightTargetHandScale = targetHandScale;
        if (_skillPickupView != null)
            AdvanceSkillPickupFlight(targetWorldPos, targetWorldRot);
        else
            AdvanceFlightToward(targetWorldPos, targetWorldRot);

        if (_flightElapsed >= _flightDuration)
            CompletePickupFlight();
    }

    void CompletePickupFlight()
    {
        AssemblePickupTrail.Emitter arrivalEffect = _skillPickupTrail;
        // End the world-space trail before parenting into the hand changes local coordinates.
        StopSkillPickupTrail(false);
        if (_skillPickupView != null && _handAnchor != null && _skillPickupSettleDuration > 0f)
        {
            _skillPickupArrivalPosition = _handAnchor.InverseTransformPoint(transform.position);
            _skillPickupArrivalRotation = Quaternion.Inverse(_handAnchor.rotation) * transform.rotation;
            _skillPickupSettleStarted = Time.time;
            _skillPickupSettling = true;
        }
        _skillPickupView = null;
        _handState = HandState.Held;
        transform.SetParent(_handAnchor, false);
        EnsureCardVisual();
        ApplyHandVisualOrientation();
        RefreshRenderMode();

        System.Action callback = _onPickupFlightComplete;
        _onPickupFlightComplete = null;
        callback?.Invoke();
        arrivalEffect?.PlayArrival(this);
    }

    public bool TryGetSkillArrivalGlowSurface(out Transform visual, out Bounds bounds)
    {
        visual = _cardVisual;
        bounds = default;
        if (visual == null) return false;
        if (UsesPsaSlab)
            return _psaController != null && _psaController.TryGetHandFrontBounds(out bounds);
        Mesh mesh = CardArtLibrary.HandCardMesh;
        if (mesh == null) return false;
        bounds = mesh.bounds;
        return true;
    }

    void AdvanceSkillPickupFlight(Vector3 targetWorldPos, Quaternion targetWorldRot)
    {
        _flightElapsed += Time.deltaTime;
        if (_flightElapsed <= 0f)
            return;

        if (_skillPickupTrail == null && Time.deltaTime > 0f && isActiveAndEnabled)
            _skillPickupTrail = AssemblePickupTrail.Begin(transform);

        float t = Mathf.Clamp01(_flightElapsed / _flightDuration);
        Transform view = _skillPickupView;
        Vector3 front = view.TransformPoint(new Vector3(
            _skillPickupSide * (0.12f + _skillPickupLane * 0.035f),
            -0.025f + _skillPickupLane * 0.025f, 0.9f + _skillPickupLane * 0.025f));
        Quaternion frontRotation = view.rotation
            * Quaternion.Euler(0f, 0f, -_skillPickupSide * (12f + _skillPickupLane * 3f))
            * Quaternion.FromToRotation(Vector3.up, -Vector3.forward);

        const float gatherFraction = 0.58f;
        Vector3 position;
        Quaternion rotation;
        if (t < gatherFraction)
        {
            float u = Mathf.SmoothStep(0f, 1f, t / gatherFraction);
            // Approach around the player's side, then turn face-on in front of the camera.
            float sweep = Mathf.Clamp(Vector3.Distance(_flightStartWorldPos, front) * 0.3f, 0.45f, 1.2f);
            Vector3 a = _flightStartWorldPos + view.right * (_skillPickupSide * sweep) + view.up * 0.35f;
            Vector3 b = front + view.forward * 0.5f + view.right * (_skillPickupSide * 0.3f) + view.up * 0.18f;
            position = PickupBezier(_flightStartWorldPos, a, b, front, u);
            rotation = Quaternion.Slerp(_flightStartWorldRot, frontRotation, u);
        }
        else
        {
            float u = Mathf.SmoothStep(0f, 1f, (t - gatherFraction) / (1f - gatherFraction));
            Vector3 a = front - view.forward * 0.2f;
            Vector3 b = targetWorldPos + view.forward * 0.12f + view.up * 0.045f;
            position = PickupBezier(front, a, b, targetWorldPos, u);
            rotation = Quaternion.Slerp(frontRotation, targetWorldRot, u);
        }

        transform.SetPositionAndRotation(position, rotation);
        transform.localScale = Vector3.one * Mathf.Lerp(_flightStartWorldScale, _flightTargetHandScale,
            Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / gatherFraction)));
        _skillPickupTrail?.Follow(position - transform.up * 0.018f);
    }

    static Vector3 PickupBezier(Vector3 start, Vector3 a, Vector3 b, Vector3 end, float t)
    {
        float inverse = 1f - t;
        return inverse * inverse * inverse * start + 3f * inverse * inverse * t * a
            + 3f * inverse * t * t * b + t * t * t * end;
    }

    void ClearSkillPickupMotion()
    {
        // End the shelf's visual pop before a hand, reveal or world pose takes ownership.
        CabinetCompletionEffect.CancelForCard(this);
        StopShelfRowCompleteFeedback();
        StopSkillPickupTrail(true);
        if (_skillPickupView != null || _skillPickupSettling)
            _onPickupFlightComplete = null;
        _skillPickupView = null;
        _skillPickupSettling = false;
    }

    void StopSkillPickupTrail(bool immediate)
    {
        if (immediate) AssemblePickupTrail.CancelArrival(this);
        _skillPickupTrail?.Finish(immediate);
        _skillPickupTrail = null;
    }

    public void RestoreIntoHand(Transform handAnchor, float targetHandScale)
    {
        BeginPickupFlight(handAnchor, targetHandScale, 0.05f, 0f);
        CompletePickupFlight();
    }

    /// <summary>
    /// Shows a detail card during pack reveal before the card joins the hand fan.
    /// When <paramref name="showsBack"/> is true, the card back faces the camera first.
    /// </summary>
    public void BeginRevealPreview(
        Transform parent,
        Vector3 localPosition,
        Quaternion localRotation,
        float scale,
        bool showsBack = false)
    {
        ClearSkillPickupMotion();
        _handState = HandState.PackReveal;
        _packRevealFlipT = showsBack ? 0f : 1f;
        _handAnchor = null;
        RemovePhysics();
        CardInstancedRenderManager.ReleaseFromGround(this);

        if (_collider != null)
            _collider.enabled = false;

        transform.SetParent(parent, false);
        transform.localPosition = localPosition;
        transform.localRotation = localRotation;
        transform.localScale = Vector3.one * scale;
        EnsureCardVisual();
        if (_cardVisual != null)
            _cardVisual.localPosition = Vector3.zero;
        ApplyRevealVisualOrientation(showsBack ? 0f : 1f);
        RefreshRenderMode();
    }

    public PackRevealCardSparkle AttachRevealSparkle(float revealScale)
    {
        EnsureCardVisual();
        Transform anchor = _cardVisual != null ? _cardVisual : transform;
        return PackRevealCardSparkle.Attach(anchor, revealScale);
    }

    void ApplyRevealVisualOrientation(float frontT)
    {
        if (_cardVisual == null)
            return;

        frontT = Mathf.Clamp01(frontT);
        SetCardVisualMesh(CardArtLibrary.HandCardMesh);
        _cardVisual.localRotation = GetRevealPageTurnRotation(frontT);
        _cardVisual.localPosition = Vector3.zero;
        _cardVisual.localScale = CardArtLibrary.HandVisualScale;
    }

    /// <summary>
    /// Page-turn flip around the card center: 0 = back toward camera, 1 = front toward camera.
    /// </summary>
    public static Quaternion GetRevealPageTurnRotation(float frontT)
    {
        frontT = EaseRevealPageTurn(frontT);

        if (frontT < 0.5f)
        {
            float halfT = frontT * 2f;
            float y = halfT * 90f;
            return CardArtLibrary.RevealBackVisualLocalRotation * Quaternion.Euler(0f, y, 0f);
        }

        float frontHalfT = (frontT - 0.5f) * 2f;
        float frontY = Mathf.Lerp(-90f, 0f, frontHalfT);
        return CardArtLibrary.RevealFrontVisualLocalRotation * Quaternion.Euler(0f, frontY, 0f);
    }

    static float EaseRevealPageTurn(float frontT)
    {
        frontT = Mathf.Clamp01(frontT);
        return frontT * frontT * (3f - 2f * frontT);
    }

    public void SetRevealVisualFlip(float frontT)
    {
        if (_handState != HandState.PackReveal)
            return;

        _packRevealFlipT = frontT;
        EnsureCardVisual();
        ApplyRevealVisualOrientation(frontT);
    }

    public void BeginPsaCabinetPlacementFlight(
        Transform anchor,
        Vector3 localPosition,
        Quaternion localRotation,
        Vector3 localScale,
        float targetWorldScale,
        float duration,
        float arcHeight,
        System.Action onComplete = null)
    {
        if (anchor == null)
            return;

        _psaCabinetLocalPosition = localPosition;
        _psaCabinetLocalRotation = localRotation;
        _psaCabinetLocalScale = localScale;

        BeginShelfFlight(anchor, targetWorldScale, duration, arcHeight, 0f, onComplete);
        // BeginShelfFlight clears this flag; re-assert after so CompleteShelfFlight uses PSA pose.
        _usePsaCabinetPlacement = true;
    }

    public void BeginShelfFlight(
        Transform slot,
        float targetWorldScale,
        float duration,
        float arcHeight,
        float surfacePadding,
        System.Action onComplete = null)
    {
        if (slot == null)
            return;

        ClearSkillPickupMotion();
        _usePsaCabinetPlacement = false;
        _handState = HandState.FlyingToShelf;
        _handAnchor = null;
        _flightTargetHandScale = targetWorldScale;
        _flightDuration = Mathf.Max(0.05f, duration);
        _flightElapsed = 0f;
        _flightStartWorldPos = transform.position;
        _flightStartWorldRot = transform.rotation;
        _flightStartWorldScale = transform.localScale.x;
        _flightArcHeight = arcHeight;
        _shelfFlightSlot = slot;
        _shelfFlightSurfacePadding = surfacePadding;
        _onShelfFlightComplete = onComplete;

        SetInteractionHighlight(false);
        SetHandSelected(false);
        RemovePhysics();

        if (_collider != null)
            _collider.enabled = false;

        transform.SetParent(null, true);
        EnsureCardVisual();
        if (UsesPsaSlab && _psaController != null)
            _psaController.ApplyCabinetSlotOrientation();
        else
            ApplyShelfVisualOrientation();
        RefreshRenderMode();
    }

    public void UpdateShelfFlight(Vector3 targetWorldPos, Quaternion targetWorldRot)
    {
        if (_handState != HandState.FlyingToShelf)
            return;

        // The same pooled trail follows both normal and graded cards, even on a wrong slot.
        if (_skillPickupTrail == null && Time.deltaTime > 0f && isActiveAndEnabled)
            _skillPickupTrail = AssemblePickupTrail.Begin(transform);

        AdvanceFlightToward(targetWorldPos, targetWorldRot);
        _skillPickupTrail?.Follow(transform.position - transform.up * 0.018f);

        if (_flightElapsed >= _flightDuration)
            CompleteShelfFlight();
    }

    void CompleteShelfFlight()
    {
        // Release before reparenting/landing feedback; the particles finish their short fade.
        StopSkillPickupTrail(false);
        Transform slot = _shelfFlightSlot;
        float surfacePadding = _shelfFlightSurfacePadding;
        bool usePsaCabinetPlacement = _usePsaCabinetPlacement;
        Vector3 psaLocalPosition = _psaCabinetLocalPosition;
        Quaternion psaLocalRotation = _psaCabinetLocalRotation;
        Vector3 psaLocalScale = _psaCabinetLocalScale;
        _shelfFlightSlot = null;
        _usePsaCabinetPlacement = false;

        if (slot != null)
        {
            if (usePsaCabinetPlacement)
                PlaceOnPsaCabinetSlot(slot, psaLocalPosition, psaLocalRotation, psaLocalScale);
            else
                PlaceOnShelfSlot(slot, surfacePadding);
        }

        System.Action callback = _onShelfFlightComplete;
        _onShelfFlightComplete = null;
        callback?.Invoke();
    }

    void AdvanceFlightToward(Vector3 targetWorldPos, Quaternion targetWorldRot)
    {
        _flightElapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_flightElapsed / _flightDuration);
        float smoothT = Mathf.SmoothStep(0f, 1f, t);

        Vector3 pos = Vector3.Lerp(_flightStartWorldPos, targetWorldPos, smoothT);
        pos += Vector3.up * (Mathf.Sin(smoothT * Mathf.PI) * _flightArcHeight);

        transform.SetPositionAndRotation(pos, Quaternion.Slerp(_flightStartWorldRot, targetWorldRot, smoothT));
        float scale = Mathf.Lerp(_flightStartWorldScale, _flightTargetHandScale, smoothT);
        transform.localScale = Vector3.one * scale;
    }

    // Q aims from the first-person card. Transmit its world-display orientation so the
    // host can release it in that same pose even when the remote avatar's grip differs.
    internal Quaternion ThrowRotation
    {
        get
        {
            var face = UsesPsaSlab ? _psaController?.CardRef : _cardVisual;
            return face ? face.rotation * Quaternion.Inverse(CardArtLibrary.WorldVisualRotation) : transform.rotation;
        }
    }

    public void DropWithPhysics(Vector3 velocity, float worldScaleTransitionDuration = 0.12f, Pose? releasePose = null)
    {
        _usesReplicatedPhysicsPose = false;
        ClearSkillPickupMotion();
        _handState = HandState.World;
        SetHandSelected(false);
        EnsureCardVisual();
        ConvertHandVisualToWorldRoot();
        transform.SetParent(null, true);
        if (releasePose.HasValue)
            transform.SetPositionAndRotation(releasePose.Value.position, releasePose.Value.rotation);

        // Set the final size before fitting the collider and starting physics. Growing a
        // collider during flight can force it through cards already touching its surface.
        transform.localScale = Vector3.one * CardDimensions.GroundCardScale;
        ApplyFlatWorldCollider();

        if (_collider is BoxCollider boxCollider)
        {
            boxCollider.isTrigger = false;
            boxCollider.enabled = true;
            _worldColliderRequested = true;
        }
        else if (_collider != null)
        {
            _collider.enabled = true;
            _worldColliderRequested = true;
        }

        EnsureRigidbody();
        RefreshRenderMode();
        CardCollisionUtility.LaunchThrownBody(_rigidbody, velocity);
        IgnorePlayerCollision();
        if (_collider is BoxCollider thrownBox)
            CardCollisionUtility.UnstickThrownSpawnOverlap(transform, thrownBox, this, _rigidbody);

        StartThrownPhysicsMonitor(_rigidbody);
    }

    public void ResumeSavedPhysics(ThrownPhysicsSaveState state)
    {
        if (state == null || !state.isSimulating || _handState != HandState.World || HasActivePhysics)
            return;

        EnsureRigidbody();
        RefreshRenderMode();
        ApplyFlatWorldCollider();
        if (_collider != null)
        {
            _collider.enabled = true;
            _collider.isTrigger = false;
            _worldColliderRequested = true;
        }
        IgnorePlayerCollision();
        state.Apply(_rigidbody);
        StartThrownPhysicsMonitor(_rigidbody);
    }

    void StartThrownPhysicsMonitor(Rigidbody body)
    {
        StopThrownPhysicsMonitor();
        if (!isActiveAndEnabled || _handState != HandState.World || body == null || body.isKinematic)
            return;

        CardGroundStack.TrackPhysicsCard(this);
        _thrownLandingScope = CardGroundStack.BeginLandingColliderScope();
        _thrownPhysicsRoutine = StartCoroutine(MonitorThrownCardRoutine(body, _thrownLandingScope));
    }

    void StopThrownPhysicsMonitor()
    {
        Coroutine routine = _thrownPhysicsRoutine;
        int landingScope = _thrownLandingScope;
        _thrownPhysicsRoutine = null;
        _thrownLandingScope = 0;
        if (routine != null)
            StopCoroutine(routine);
        if (landingScope != 0)
            CardGroundStack.EndLandingColliderScope(landingScope);
    }

    IEnumerator MonitorThrownCardRoutine(Rigidbody body, int landingScope)
    {
        var boxCollider = _collider as BoxCollider;

        try
        {
            yield return CardThrownPhysics.Monitor(
                transform,
                body,
                boxCollider,
                () => isActiveAndEnabled && _handState == HandState.World && body != null && _rigidbody == body,
                onSettled: () => CardSettlePlacement.RegisterSleepingPose(this),
                landingScopeId: landingScope);
        }
        finally
        {
            CardGroundStack.EndLandingColliderScope(landingScope);
            if (_thrownLandingScope == landingScope)
            {
                _thrownLandingScope = 0;
                _thrownPhysicsRoutine = null;
            }
        }

        if (_handState != HandState.World || body == null || _rigidbody != body)
            yield break;

        SetInteractionHighlight(false);
        RefreshRenderMode();
    }

    void IgnorePlayerCollision()
    {
        CardCollisionUtility.IgnorePlayerCollision(_collider);
    }

    /// <summary>Solid collider for nearby cards while another card is flying.</summary>
    public void EnableLandingCollider()
    {
        if (IsInHand || IsPhysicsSimulating)
            return;

        _landingSurfaceRequested = true;

        if (_collider is BoxCollider boxCollider)
        {
            if (UsesPsaSlab && _psaController != null)
                _psaController.ApplyBodyCollider();
            else
                CardCollisionUtility.ApplyFlatWorldSize(boxCollider);
            boxCollider.isTrigger = false;
        }

        ApplyWorldColliderState();
    }

    public void RestoreGroundCollider()
    {
        _landingSurfaceRequested = false;
        if (IsInHand || _rigidbody != null)
            return;

        if (_collider is BoxCollider boxCollider)
            boxCollider.isTrigger = true;

        ApplyWorldColliderState();
    }

    /// <summary>
    /// Editor level-builder: shows the real card mesh and a solid BoxCollider so Grabbit can drop it.
    /// Does not change artwork, UVs, or gameplay data.
    /// </summary>
    public void PrepareEditorPhysicsPlacement()
    {
        RefreshAuthoredVisual();
        ApplySolidEditorCollider();
        if (_collider is BoxCollider boxCollider)
            CardCollisionUtility.ApplyAuthoringWorldSize(boxCollider);
    }

    /// <summary>
    /// Rebinds CardVisual, restores the card mesh, and rebuilds URP materials.
    /// Use after Grabbit/bake when a card turns magenta (missing shader).
    /// </summary>
    public void RefreshAuthoredVisual()
    {
        CardArtLibrary.EnsureLoaded();
        CardArtLibrary.InvalidateFrontMaterials(definition, paletteIndex);

        if (UsesPsaSlab)
        {
            EnsureCardVisual();
            return;
        }

        BindExistingCardVisual();
        EnsureCardVisual();
        RestoreCardVisualMeshAndRenderer();
        ApplyCardVisualTextureQuality();
        if (_cardVisual != null)
        {
            _cardVisual.localPosition = Vector3.zero;
            if (!_cardVisual.gameObject.activeSelf)
                _cardVisual.gameObject.SetActive(true);
        }
    }

    public void ApplySolidEditorCollider()
    {
        if (_collider == null)
            _collider = GetComponent<Collider>();

        ApplyFlatWorldCollider();
        if (_collider is BoxCollider boxCollider)
            boxCollider.isTrigger = false;

        _worldColliderRequested = true;
        _landingSurfaceRequested = false;
        ApplyWorldColliderState();
    }

    public void StripEditorRigidbody()
    {
        RemovePhysics();
    }

    void ApplyFlatWorldCollider()
    {
        if (UsesPsaSlab && _psaController != null)
        {
            _psaController.ApplyBodyCollider();
            return;
        }

        if (_collider is BoxCollider boxCollider)
            CardCollisionUtility.ApplyFlatWorldSize(boxCollider);
    }

    /// <summary>
    /// Always flat on the floor (never upright). Keeps the landing yaw — no 90°/180° remapping.
    /// </summary>
    void FlattenAndSnapToGround()
    {
        EnsureCardVisual();
        ApplyFlatWorldCollider();

        bool frontFaceUp = (_cardVisual != null ? _cardVisual.forward : transform.up).y >= 0f;

        Vector3 heading = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (heading.sqrMagnitude < 0.0001f)
            heading = Vector3.ProjectOnPlane(transform.right, Vector3.up);
        if (heading.sqrMagnitude < 0.0001f)
            heading = Vector3.forward;
        heading.Normalize();

        transform.rotation = Quaternion.LookRotation(heading, Vector3.up);
        groundShowsBack = !frontFaceUp;
        ApplyWorldVisualOrientation();

        CardGroundStack.ApplyStackHeight(this, placeOnTop: true);

        if (_collider is BoxCollider box)
            box.isTrigger = true;
        SetWorldColliderEnabled(false);
    }

    /// <summary>
    /// Preserves world-space card art when changing local visual from Hand to World rotation.
    /// </summary>
    void ConvertHandVisualToWorldRoot()
    {
        if (UsesPsaSlab && _psaController != null)
        {
            groundShowsBack = false;
            _psaController.ConvertHandVisualToWorldRoot();
            return;
        }

        EnsureCardVisual();
        if (_cardVisual == null)
            return;

        // Hand always shows the front. The bake below assumes WorldVisualRotation (front-up local).
        // A leftover groundShowsBack from a face-down pickup would apply an extra 180° and flash
        // the back toward the camera — most obvious when throwing while looking upward.
        transform.rotation = _cardVisual.rotation * Quaternion.Inverse(CardArtLibrary.WorldVisualRotation);
        groundShowsBack = false;
        ApplyWorldVisualOrientation();
    }

    bool IsCardFaceUp()
    {
        if (_cardVisual != null)
            return _cardVisual.forward.y >= 0f;

        return !IsGroundFaceDown;
    }

    void RemovePhysics()
    {
        CardThrownPhysics.WakeSupportedBodies(_collider);
        StopThrownPhysicsMonitor();
        CardGroundStack.UntrackPhysicsCard(this);
        Rigidbody rb = _rigidbody != null ? _rigidbody : GetComponent<Rigidbody>();
        if (rb == null)
        {
            _rigidbody = null;
            return;
        }

        // Destroy() is deferred — raycast skips cards with a Rigidbody, so clear it now.
        DestroyImmediate(rb);
        _rigidbody = null;
    }

    void EnsureRigidbody()
    {
        if (_rigidbody == null)
            _rigidbody = GetComponent<Rigidbody>();

        if (_rigidbody != null)
            return;

        _rigidbody = gameObject.AddComponent<Rigidbody>();
        CardCollisionUtility.ConfigureThrownBody(_rigidbody);
    }

    public void ApplyFanPose(int fanIndex, int fanCount, in HandFanLayoutSettings layout, bool isSelected)
    {
        HandCardPose pose = HandFanLayout.GetPose(fanIndex, fanCount, layout, isSelected);
        ApplyFanPose(pose, isSelected);
    }

    public void ApplyFanPose(HandCardPose pose, bool isSelected)
    {
        if (_handState != HandState.Held)
            return;

        EnsureCardVisual();
        transform.localPosition = pose.LocalPosition;
        transform.localRotation = pose.LocalRotation;
        transform.localScale = Vector3.one * pose.Scale;
        if (_skillPickupSettling)
        {
            float t = Mathf.Clamp01((Time.time - _skillPickupSettleStarted) / _skillPickupSettleDuration);
            float smooth = Mathf.SmoothStep(0f, 1f, t);
            float pulse = Mathf.Sin(t * Mathf.PI);
            transform.localPosition = Vector3.Lerp(_skillPickupArrivalPosition, pose.LocalPosition, smooth)
                + Vector3.up * (pulse * 0.008f);
            transform.localRotation = Quaternion.Slerp(_skillPickupArrivalRotation, pose.LocalRotation, smooth);
            transform.localScale *= 1f + pulse * 0.018f;
            if (t >= 1f)
                _skillPickupSettling = false;
        }
        ApplyHandVisualOrientation();
        SetHandSelected(isSelected);
    }

    void ApplyHandVisualOrientation()
    {
        if (UsesPsaSlab && _psaController != null)
        {
            _psaController.ApplyHandOrientation();
            return;
        }

        if (_cardVisual == null)
            return;

        _cardVisual.localPosition = Vector3.zero;
        _cardVisual.localRotation = CardArtLibrary.HandVisualRotation;
        _cardVisual.localScale = CardArtLibrary.HandVisualScale;
        SetCardVisualMesh(CardArtLibrary.HandCardMesh);
    }

    void ApplyWorldVisualOrientation()
    {
        if (UsesPsaSlab && _psaController != null)
        {
            _psaController.ApplyWorldOrientation(alignModelToGround: !HasActivePhysics && !_usesReplicatedPhysicsPose);
            _psaController.ApplyBodyCollider();
            return;
        }

        if (_cardVisual == null)
            return;

        _cardVisual.localRotation = groundShowsBack
            ? CardArtLibrary.WorldVisualRotation * Quaternion.Euler(180f, 0f, 0f)
            : CardArtLibrary.WorldVisualRotation;
        _cardVisual.localScale = CardArtLibrary.WorldVisualScale;
        SetCardVisualMesh(CardArtLibrary.CardMesh);
    }

    void ApplyShelfVisualOrientation()
    {
        if (_cardVisual == null)
            return;

        _cardVisual.localRotation = CardArtLibrary.ShelfVisualRotation;
        _cardVisual.localScale = CardArtLibrary.ShelfVisualScale;
        SetCardVisualMesh(CardArtLibrary.CardMesh);
    }

    void SetCardVisualMesh(Mesh mesh)
    {
        if (_cardVisual == null || mesh == null)
            return;

        if (_singlePassVisual)
            mesh = CardSinglePassMesh.Get(mesh) ?? mesh;

        var meshFilter = _cardVisual.GetComponent<MeshFilter>();
        if (meshFilter != null && meshFilter.sharedMesh != mesh)
            meshFilter.sharedMesh = mesh;
    }

    void SetVisualRotation(Quaternion localRotation)
    {
        if (_cardVisual != null)
            _cardVisual.localRotation = localRotation;
    }

    public void SetHandSelected(bool selected)
    {
        _handSelected = selected;

        if (UsesPsaSlab && _psaController != null)
        {
            ReleaseHandSelectionOutline();
            if (_shelfPlacementFlashRoutine != null)
                return;

            _psaController.RefreshOutlineState(_interactionHighlighted, selected);
            return;
        }

        if (selected)
            EnsureHandSelectionOutlineRenderer();
        else if (!IsInHand)
            ReleaseHandSelectionOutline();

        // While cycling through held cards, hide and reuse each small border.
        // Drop/release still destroys it, so floor cards do not retain hand UI.
        if (_handSelectionOutlineObject != null)
            _handSelectionOutlineObject.SetActive(selected && IsHeld);
    }

    public void NotifyShelfPlacement(bool isCorrect)
    {
        PsaCabinetSlot cabinetSlot = GetComponentInParent<PsaCabinetSlot>();
        if (cabinetSlot != null)
            cabinetSlot.NotifyPlacementFeedback(isCorrect);

        if (_shelfPlacementFlashRoutine != null)
        {
            StopCoroutine(_shelfPlacementFlashRoutine);
            _shelfPlacementFlashRoutine = null;
        }

        if (isCorrect)
            _shelfPlacementFlashRoutine = StartCoroutine(ShelfPlacementFlashRoutine(ShelfPlacementStatus.Correct));
        else
            _shelfPlacementFlashRoutine = StartCoroutine(ShelfPlacementFlashRoutine(ShelfPlacementStatus.Incorrect));
    }

    /// <summary>
    /// Celebrates a completed row with a short gold light effect, keeping every card in its slot.
    /// Pickup and aim are locked until this finishes.
    /// </summary>
    public void PlayShelfRowCompleteFeedback()
    {
        if (!isActiveAndEnabled || UsesPsaSlab || _handState != HandState.World
            || GetComponentInParent<CardShelfSlot>() == null)
            return;

        StopShelfRowCompleteFeedback();
        AssemblePickupTrail.CancelArrival(this);

        if (_shelfPlacementFlashRoutine != null)
        {
            StopCoroutine(_shelfPlacementFlashRoutine);
            _shelfPlacementFlashRoutine = null;
        }

        _shelfPlacementStatus = ShelfPlacementStatus.None;
        ReleaseShelfStatusOutline();
        SetInteractionHighlight(false);
        EnsureCardVisual();
        _shelfRowCompleteEffect = ShelfCompletionEffect.Play(this, _cardVisual, CardArtLibrary.CardMesh);
    }

    public void ClearShelfPlacementStatus()
    {
        PsaCabinetSlot cabinetSlot = GetComponentInParent<PsaCabinetSlot>();
        if (cabinetSlot != null)
            cabinetSlot.ClearPlacementFeedback();

        if (_shelfPlacementFlashRoutine != null)
        {
            StopCoroutine(_shelfPlacementFlashRoutine);
            _shelfPlacementFlashRoutine = null;
        }

        StopShelfRowCompleteFeedback();
        _shelfPlacementStatus = ShelfPlacementStatus.None;
        ReleaseShelfStatusOutline();
        if (UsesPsaSlab && _psaController != null)
            _psaController.DisableOutline();
        RefreshRenderMode();
    }

    System.Collections.IEnumerator ShelfPlacementFlashRoutine(ShelfPlacementStatus flashStatus)
    {
        _shelfPlacementStatus = flashStatus;
        bool psaCabinet = UsesPsaSlab && GetComponentInParent<PsaCabinetSlot>() != null;
        EnsureShelfStatusOutline();

        for (int pulse = 0; pulse < ShelfPlacementFlashPulses; pulse++)
        {
            ApplyShelfStatusOutlineMaterial(flashStatus);
            if (_shelfStatusOutlineObject != null)
                _shelfStatusOutlineObject.SetActive(true);
            if (psaCabinet && _psaController != null)
                _psaController.ShowPlacementOutline(flashStatus == ShelfPlacementStatus.Correct);

            yield return new WaitForSeconds(ShelfPlacementFlashOnSeconds);

            if (_shelfStatusOutlineObject != null)
                _shelfStatusOutlineObject.SetActive(false);
            if (psaCabinet && _psaController != null)
                _psaController.DisableOutline();

            yield return new WaitForSeconds(ShelfPlacementFlashOffSeconds);
        }

        _shelfPlacementStatus = ShelfPlacementStatus.None;
        ReleaseShelfStatusOutline();
        if (psaCabinet && _psaController != null)
            _psaController.DisableOutline();
        _shelfPlacementFlashRoutine = null;
        RefreshRenderMode();
    }

    void StopShelfRowCompleteFeedback()
    {
        if (HasActiveShelfCompletionEffect) ShelfCompletionEffect.Cancel(this);
        _shelfRowCompleteEffect = null;
    }

    void RefreshRenderMode()
    {
        RefreshFullDetailTexture();
        CardInstancedRenderManager.Instance?.Unregister(this);

        if (CanUseInstancedRendering || CanUseInstancedBackRendering)
        {
            ReleaseCardVisual();

            if (HasShelfPlacementFeedback)
            {
                EnsureShelfStatusOutline();
                ApplyShelfStatusOutlineMaterial(_shelfPlacementStatus);
                if (_shelfStatusOutlineObject != null)
                    _shelfStatusOutlineObject.SetActive(true);
                ReleaseInteractionOutline();
            }
            else if (_interactionHighlighted)
            {
                EnsureInteractionOutlineRenderer();
                if (_outlineObject != null)
                    _outlineObject.SetActive(true);
            }
            else
            {
                ReleaseInteractionOutline();
            }

            SetWorldColliderEnabled(false);
            CardInstancedRenderManager.Instance?.Register(this);
            return;
        }

        EnsureCardVisual();
        ApplyCardVisualTextureQuality();
        ApplyActiveVisualOrientation();

        RefreshInteractionOutline();
    }

    void RefreshFullDetailTexture()
    {
        Texture2D texture = isActiveAndEnabled && !UsesPsaSlab && (IsInHand || IsPackReveal || _interactionHighlighted)
            && definition != null ? definition.FrontTexture : null;
        if (texture != null && !texture.streamingMipmaps) texture = null;
        if (ReferenceEquals(_fullDetailTexture, texture)) return;
        ReleaseFullDetailTexture();
        _fullDetailTexture = texture;
        CardTextureStreaming.AcquireFullDetail(texture);
    }

    void ReleaseFullDetailTexture()
    {
        CardTextureStreaming.ReleaseFullDetail(_fullDetailTexture);
        _fullDetailTexture = null;
    }

    void ApplyActiveVisualOrientation()
    {
        if (UsesPsaSlab && _psaController != null)
        {
            ApplyPsaVisualOrientation();
            return;
        }

        if (_cardVisual == null)
            return;

        if (_handState == HandState.PackReveal)
        {
            ApplyRevealVisualOrientation(_packRevealFlipT);
            return;
        }

        if (_handState == HandState.Held || _handState == HandState.FlyingToHand)
        {
            ApplyHandVisualOrientation();
            return;
        }

        if (_handState == HandState.FlyingToShelf)
        {
            ApplyShelfVisualOrientation();
            return;
        }

        if (GetComponentInParent<CardShelfSlot>() != null)
        {
            ApplyShelfVisualOrientation();
            return;
        }

        ApplyWorldVisualOrientation();
    }

    void ApplyPsaVisualOrientation()
    {
        if (_handState == HandState.Held || _handState == HandState.FlyingToHand)
        {
            _psaController.ApplyHandOrientation();
            return;
        }

        if (_psaCabinetPlaced || IsInPsaCabinetSlot() || (_handState == HandState.FlyingToShelf && _usePsaCabinetPlacement))
        {
            _psaController.ApplyCabinetSlotOrientation();
            return;
        }

        _psaController.ApplyWorldOrientation(alignModelToGround: !HasActivePhysics && !_usesReplicatedPhysicsPose);
        _psaController.ApplyBodyCollider();
    }

    bool IsInPsaCabinetSlot() => GetComponentInParent<PsaCabinetSlot>() != null;

    void RefreshInteractionOutline()
    {
        if (HasActiveShelfCompletionEffect)
        {
            ReleaseInteractionOutline();
            ReleaseHandSelectionOutline();
            ReleaseShelfStatusOutline();
            return;
        }

        if (UsesPsaSlab && _psaController != null)
        {
            PsaCabinetSlot cabinetSlot = GetComponentInParent<PsaCabinetSlot>();
            if (cabinetSlot != null)
            {
                ReleaseInteractionOutline();
                ReleaseHandSelectionOutline();
                if (_shelfPlacementFlashRoutine != null || cabinetSlot.IsPlacementFlashActive)
                    return;

                ReleaseShelfStatusOutline();
                _psaController.DisableOutline();
                cabinetSlot.SetOccupiedCardAimOutline(_interactionHighlighted);
                return;
            }

            ReleaseInteractionOutline();
            ReleaseHandSelectionOutline();

            if (_shelfPlacementFlashRoutine != null)
            {
                _psaController.DisableOutline();
                return;
            }

            if (HasShelfPlacementFeedback)
            {
                _psaController.DisableOutline();
                EnsureShelfStatusOutline();
                ApplyShelfStatusOutlineMaterial(_shelfPlacementStatus);
                if (_shelfStatusOutlineObject != null)
                    _shelfStatusOutlineObject.SetActive(true);
                return;
            }

            ReleaseShelfStatusOutline();
            _psaController.RefreshOutlineState(_interactionHighlighted, _handSelected);
            return;
        }

        if (_shelfPlacementFlashRoutine != null)
        {
            ReleaseInteractionOutline();
            return;
        }

        if (HasShelfPlacementFeedback)
        {
            ReleaseInteractionOutline();
            EnsureShelfStatusOutline();
            ApplyShelfStatusOutlineMaterial(_shelfPlacementStatus);
            if (_shelfStatusOutlineObject != null)
                _shelfStatusOutlineObject.SetActive(true);
            return;
        }

        ReleaseShelfStatusOutline();

        if (_interactionHighlighted)
        {
            EnsureInteractionOutlineRenderer();
            if (_outlineObject != null)
                _outlineObject.SetActive(true);
        }
        else
        {
            ReleaseInteractionOutline();
        }
    }

    /// <summary>
    /// Ground setup for play. Scene-authored Grabbit cards keep their mesh and world pose.
    /// Only leftover runtime scatter cards that are clearly face-up may GPU-instance.
    /// </summary>
    public void RegisterForInstancedGround()
    {
        if (IsInHand)
            return;

        CardInstancedRenderManager.EnsureExists();
        ReleaseInteractionOutline();
        ReleaseHandSelectionOutline();
        ReleaseShelfStatusOutline();
        SetWorldColliderEnabled(false);
        RefreshRenderMode();
        CardGroundStack.Track(this);
    }

    void TryRegisterInstancedRendering()
    {
        CardInstancedRenderManager.EnsureExists();
        RefreshRenderMode();
    }

    void EnsureCardVisual()
    {
        if (UsesPsaSlab)
        {
            if (_psaController == null)
            {
                _psaController = new PsaCardVisualController(this);
                _psaController.Build(psaSlotNumber, psaVariantIndex, psaCardSet);
            }
            else
                _psaController.EnsureVisual();

            _cardVisual = _psaController.CardRef;
            return;
        }

        if (_cardVisual == null || !_cardVisualBound)
            BindExistingCardVisual();
        if (_cardVisual != null)
            return;

        CardArtLibrary.EnsureLoaded();

        var visualGo = new GameObject("CardVisual");
        visualGo.transform.SetParent(transform, false);
        visualGo.transform.localRotation = CardArtLibrary.WorldVisualRotation;
        CardLayers.ApplyToGameObject(visualGo);

        var meshFilter = visualGo.AddComponent<MeshFilter>();
        meshFilter.sharedMesh = CardArtLibrary.CardMesh;

        var meshRenderer = visualGo.AddComponent<MeshRenderer>();
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        ApplyUnlitRendererProbeSettings(meshRenderer);

        _cardVisual = visualGo.transform;
        _cardVisualBound = true;
        ApplyCardVisualTextureQuality();
    }

    void BindExistingCardVisual()
    {
        if (_cardVisual == null)
        {
            Transform found = transform.Find("CardVisual");
            if (found != null)
                _cardVisual = found;
        }

        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child == null || !child.name.StartsWith("CardVisual"))
                continue;

            if (_cardVisual == null)
                _cardVisual = child;
            else if (child != _cardVisual)
            {
                if (Application.isPlaying)
                    Destroy(child.gameObject);
                else
                    DestroyImmediate(child.gameObject);
            }
        }

        // Keep first-use duplicate cleanup and explicit authored refreshes, but do not
        // walk every held card's children again for each unchanged hand pose.
        _cardVisualBound = _cardVisual != null;
        if (_cardVisualBound)
            ApplyUnlitRendererProbeSettings(_cardVisual.GetComponent<MeshRenderer>());
    }

    void RestoreCardVisualMeshAndRenderer()
    {
        if (_cardVisual == null)
            return;

        MeshFilter meshFilter = _cardVisual.GetComponent<MeshFilter>();
        if (meshFilter == null)
            meshFilter = _cardVisual.gameObject.AddComponent<MeshFilter>();
        if (CardArtLibrary.CardMesh != null)
            SetCardVisualMesh(CardArtLibrary.CardMesh);

        MeshRenderer meshRenderer = _cardVisual.GetComponent<MeshRenderer>();
        if (meshRenderer == null)
            meshRenderer = _cardVisual.gameObject.AddComponent<MeshRenderer>();

        meshRenderer.enabled = true;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        ApplyUnlitRendererProbeSettings(meshRenderer);
    }

    static void ApplyUnlitRendererProbeSettings(Renderer renderer)
    {
        if (renderer == null || !CardArtLibrary.UseUnlitCardMaterials)
            return;

        // Card art and its unlit borders do not sample lighting/reflection probes.
        // Keep thousands of placed cards out of that per-renderer bookkeeping.
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    void ApplyCardVisualTextureQuality()
    {
        if (_cardVisual == null)
            return;

        var meshRenderer = _cardVisual.GetComponent<MeshRenderer>();
        if (meshRenderer == null)
            return;

        // Detail getters configure shared materials when created or repaired. Reapplying
        // their shader settings on every hover/pickup also touches all other cards sharing them.
        Material[] materials = UsesDefinitionFrontArt
            ? CardArtLibrary.GetCardMaterials(definition, CardTextureQuality.Detail)
            : CardArtLibrary.GetCardMaterials(paletteIndex, CardTextureQuality.Detail);

        Texture2D frontTexture = UsesDefinitionFrontArt ? definition.FrontTexture : null;
        for (int i = 0; i < materials.Length; i++)
        {
            if (CardArtLibrary.IsBrokenMaterial(materials[i]))
            {
                materials[i] = CardArtLibrary.CreateFallbackLitMaterial(
                    i == 0 ? frontTexture : null,
                    i == 0 ? "CardFrontFallback" : "CardBackFallback");
            }
        }

        meshRenderer.enabled = true;
        var meshFilter = _cardVisual.GetComponent<MeshFilter>();
        if (Application.isPlaying && !UsesPsaSlab && meshFilter != null
            && materials.Length == 2 && materials[0].shader == CardArtColorCorrection.GetShader())
        {
            Mesh combined = CardSinglePassMesh.Get(meshFilter.sharedMesh);
            if (combined != null)
            {
                // Same faces, thin edge geometry and authored pose; one submission instead of two.
                // English/Japanese backs come from the existing paired material.
                Texture back = materials[1].GetTexture("_BaseMap");
                if (materials[0].GetTexture("_CardBackMap") != back)
                    materials[0].SetTexture("_CardBackMap", back);
                if (!materials[0].IsKeywordEnabled("_CARD_SINGLE_PASS"))
                    materials[0].EnableKeyword("_CARD_SINGLE_PASS");
                _singlePassVisual = true;
                meshFilter.sharedMesh = combined;
                // Setting sharedMaterial alone leaves a previous second material slot
                // alive, which would draw the entire combined mesh a second time.
                if (_singlePassMaterials == null || _singlePassMaterials.Length != 1)
                    _singlePassMaterials = new Material[1];
                _singlePassMaterials[0] = materials[0];
                meshRenderer.sharedMaterials = _singlePassMaterials;
                CardWorldAtlasRenderer.Track(this, meshRenderer, materials[0]);
                return;
            }
        }
        _singlePassVisual = false;
        CardWorldAtlasRenderer.Untrack(this);
        if (meshFilter != null)
            meshFilter.sharedMesh = CardSinglePassMesh.GetSourceOrSelf(meshFilter.sharedMesh);
        meshRenderer.sharedMaterials = materials;
    }

    void ReleaseCardVisual()
    {
        CardWorldAtlasRenderer.Untrack(this);
        _cardVisualBound = false;
        ReleaseInteractionOutline();
        ReleaseHandSelectionOutline();

        if (UsesPsaSlab && _psaController != null)
        {
            _psaController.ReleaseVisual();
            _cardVisual = null;
            return;
        }

        if (_cardVisual == null)
            return;

        if (Application.isPlaying)
            Destroy(_cardVisual.gameObject);
        else
            DestroyImmediate(_cardVisual.gameObject);

        _cardVisual = null;
    }

    Transform GetOutlineParent()
    {
        EnsureCardVisual();
        return _cardVisual != null ? _cardVisual : transform;
    }

    void EnsureInteractionOutlineRenderer()
    {
        if (_outlineObject != null)
        {
            if (_cardVisual == null)
                _outlineObject.transform.localPosition = Vector3.up * GetOutlineLift();
            return;
        }

        if (Application.isPlaying && _spareInteractionOutline != null)
        {
            _outlineObject = _spareInteractionOutline;
            _spareInteractionOutline = null;
        }
        else
        {
            _outlineObject = new GameObject("InteractionOutline");
        }
        Transform outlineParent = _cardVisual != null ? _cardVisual : transform;
        _outlineObject.transform.SetParent(outlineParent, false);
        _outlineObject.transform.localPosition = Vector3.zero;
        _outlineObject.transform.localRotation = Quaternion.identity;
        _outlineObject.transform.localScale = Vector3.one;
        if (_cardVisual == null)
        {
            _outlineObject.transform.localRotation = CardArtLibrary.WorldVisualRotation;
            _outlineObject.transform.localPosition = Vector3.up * GetOutlineLift();
        }

        var meshFilter = _outlineObject.GetComponent<MeshFilter>();
        if (meshFilter == null)
            meshFilter = _outlineObject.AddComponent<MeshFilter>();
        meshFilter.sharedMesh = CardVisualResources.InteractionBorderFrameMesh;

        var meshRenderer = _outlineObject.GetComponent<MeshRenderer>();
        if (meshRenderer == null)
            meshRenderer = _outlineObject.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = CardVisualResources.InteractionOutlineMaterial;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        ApplyUnlitRendererProbeSettings(meshRenderer);
    }

    void EnsureHandSelectionOutlineRenderer()
    {
        if (_handSelectionOutlineObject != null)
            return;

        _handSelectionOutlineObject = new GameObject("HandSelectionOutline");
        _handSelectionOutlineObject.transform.SetParent(GetOutlineParent(), false);

        var meshFilter = _handSelectionOutlineObject.AddComponent<MeshFilter>();
        meshFilter.sharedMesh = CardVisualResources.HandSelectionBorderFrameMesh;

        var meshRenderer = _handSelectionOutlineObject.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = CardVisualResources.HandSelectionOutlineMaterial;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        ApplyUnlitRendererProbeSettings(meshRenderer);
    }

    /// <summary>
    /// Per-layer tiebreak only. The frame mesh already spans the card's own thickness, so lifting it any
    /// further would stand it over a card resting on this one and hide that card's edge.
    /// </summary>
    float GetOutlineLift()
    {
        return _groundStackLayer * 0.00025f;
    }

    void ReleaseInteractionOutline()
    {
        if (_outlineObject == null)
            return;

        if (Application.isPlaying && _spareInteractionOutline == null)
        {
            _outlineObject.SetActive(false);
            _outlineObject.transform.SetParent(null, false);
            _spareInteractionOutline = _outlineObject;
        }
        else if (Application.isPlaying)
            Destroy(_outlineObject);
        else
            DestroyImmediate(_outlineObject);

        _outlineObject = null;
    }

    void ReleaseHandSelectionOutline()
    {
        if (_handSelectionOutlineObject == null)
            return;

        if (Application.isPlaying)
            Destroy(_handSelectionOutlineObject);
        else
            DestroyImmediate(_handSelectionOutlineObject);

        _handSelectionOutlineObject = null;
    }

    void EnsureShelfStatusOutline()
    {
        if (_shelfStatusOutlineObject != null)
            return;

        _shelfStatusOutlineObject = new GameObject("ShelfStatusOutline");
        _shelfStatusOutlineObject.transform.SetParent(GetOutlineParent(), false);

        var meshFilter = _shelfStatusOutlineObject.AddComponent<MeshFilter>();
        meshFilter.sharedMesh = CardVisualResources.InteractionBorderFrameMesh;

        var meshRenderer = _shelfStatusOutlineObject.AddComponent<MeshRenderer>();
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        ApplyUnlitRendererProbeSettings(meshRenderer);
    }

    void ApplyShelfStatusOutlineMaterial(ShelfPlacementStatus status, Material overrideMaterial = null)
    {
        if (_shelfStatusOutlineObject == null)
            return;

        var meshRenderer = _shelfStatusOutlineObject.GetComponent<MeshRenderer>();
        if (meshRenderer == null)
            return;

        if (overrideMaterial != null)
        {
            meshRenderer.sharedMaterial = overrideMaterial;
            return;
        }

        Material material = status == ShelfPlacementStatus.Correct
            ? CardVisualResources.ShelfCorrectOutlineMaterial
            : CardVisualResources.ShelfIncorrectOutlineMaterial;
        meshRenderer.sharedMaterial = material;
    }

    void ReleaseShelfStatusOutline()
    {
        if (_shelfStatusOutlineObject == null)
            return;

        if (Application.isPlaying)
            Destroy(_shelfStatusOutlineObject);
        else
            DestroyImmediate(_shelfStatusOutlineObject);

        _shelfStatusOutlineObject = null;
    }

    /// <summary>
    /// Places the card face-up flat on the ground without physics.
    /// </summary>
    public void PlaceOnSurface(Transform parent, Vector3 worldPosition, Quaternion worldRotation, bool replicatedPhysics = false)
    {
        ClearSkillPickupMotion();
        _usesReplicatedPhysicsPose = replicatedPhysics;
        _psaCabinetPlaced = false;
        _handState = HandState.World;
        ClearShelfPlacementStatus();
        SetInteractionHighlight(false);
        SetHandSelected(false);
        RemovePhysics();

        EnsureCardVisual();
        ConvertHandVisualToWorldRoot();

        if (_collider != null)
        {
            _collider.enabled = true;
            ApplyFlatWorldCollider();
        }

        transform.SetParent(parent, true);
        transform.SetPositionAndRotation(worldPosition, worldRotation);
        transform.localScale = Vector3.one * CardDimensions.GroundCardScale;

        // Networked throws keep their two-sided mesh while following the host's physics.
        // Destroying it here lets the same frame's refresh rebind a child pending destruction.
        if (!UsesPsaSlab && !replicatedPhysics)
            ReleaseCardVisual();

        RefreshRenderMode();
    }

    /// <summary>
    /// Parents a PSA slab into a cabinet holder anchor using a tuned local pose.
    /// </summary>
    public void PlaceOnPsaCabinetSlot(
        Transform anchor,
        Vector3 localPosition,
        Quaternion localRotation,
        Vector3 localScale)
    {
        if (anchor == null)
            return;

        ClearSkillPickupMotion();
        _psaCabinetPlaced = true;
        _handState = HandState.World;
        SetInteractionHighlight(false);
        SetHandSelected(false);
        RemovePhysics();

        if (_collider != null)
            _collider.enabled = false;

        transform.SetParent(anchor, false);
        transform.localPosition = localPosition;
        transform.localRotation = localRotation;
        transform.localScale = localScale;

        if (UsesPsaSlab && _psaController != null)
            _psaController.ApplyCabinetSlotOrientation();

        CardInstancedRenderManager.ReleaseFromGround(this);
        SetPlayerAimFocus(false);
        CardGroundQuery.TrackShelfCard(this);
        RefreshRenderMode();
    }

    /// <summary>
    /// Places the card using the slot marker's full rotation (tilt, yaw, etc.).
    /// Card local axes match the slot: +Y = height, +Z = face, bottom pivot at origin.
    /// </summary>
    public void PlaceOnShelfSlot(Transform slot, float surfacePadding)
    {
        if (slot == null)
            return;

        StopShelfRowCompleteFeedback();
        ClearSkillPickupMotion();
        _handState = HandState.World;
        SetInteractionHighlight(false);
        SetHandSelected(false);
        RemovePhysics();

        CardInstancedRenderManager.ReleaseFromGround(this);

        EnsureCardVisual();
        ApplyShelfVisualOrientation();
        ApplyCardVisualTextureQuality();

        if (_collider != null && _collider is BoxCollider boxCollider)
            CardCollisionUtility.ApplyUprightShelfSize(boxCollider);

        transform.SetParent(slot, false);
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one * CardDimensions.WorldCardScale;
        // CardMesh is center-pivoted. localScale is already WorldCardScale, so half-height in
        // parent space is Height * 0.5 * scale — omit the scale and the card sinks into the slot.
        transform.localPosition = new Vector3(
            0f,
            CardDimensions.Height * 0.5f * CardDimensions.WorldCardScale + surfacePadding,
            0f);

        CardGroundQuery.TrackShelfCard(this);
        SetPlayerAimFocus(false);
        RefreshRenderMode();
    }

    public void RefreshShelfVisualAfterLoad()
    {
        StopShelfRowCompleteFeedback();
        CardArtLibrary.EnsureLoaded();
        CardInstancedRenderManager.ReleaseFromGround(this);
        EnsureCardVisual();
        ApplyShelfVisualOrientation();
        ApplyCardVisualTextureQuality();
        if (_cardVisual == null)
            return;

        if (!_cardVisual.gameObject.activeSelf)
            _cardVisual.gameObject.SetActive(true);

        MeshRenderer renderer = _cardVisual.GetComponent<MeshRenderer>();
        if (renderer != null)
            renderer.enabled = true;

        if (transform.parent != null)
        {
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one * CardDimensions.WorldCardScale;
            CardShelf shelf = GetComponentInParent<CardShelf>();
            float padding = shelf != null ? shelf.SurfacePadding : 0.003f;
            transform.localPosition = new Vector3(
                0f,
                CardDimensions.Height * 0.5f * CardDimensions.WorldCardScale + padding,
                0f);
        }

        CardGroundQuery.TrackShelfCard(this);
        RefreshRenderMode();
    }
}
