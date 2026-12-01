using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Marker for one card seat on a cabinet shelf.
/// In the editor a translucent card-shaped plane is always visible so you can place seats by eye.
/// Parent under an object with <see cref="CardShelf"/>. Forward (blue axis) = card face direction.
/// </summary>
[ExecuteAlways]
public class CardShelfSlot : MonoBehaviour
{
    public const string PreviewObjectName = "SlotCardPreview";

    static readonly Color PreviewFillColor = new Color(1f, 0.82f, 0.12f, 0.45f);
    static readonly Color PreviewEdgeColor = new Color(1f, 0.92f, 0.2f, 0.95f);

    static Mesh _sharedCardPlaneMesh;
    static Material _sharedFillMaterial;
    static Material _sharedEdgeMaterial;
    static long _nextPlacementOrder;

    [SerializeField] WorldCard occupiedCard;
    [SerializeField] int rowIndex;
    [SerializeField] int columnIndex;

    Transform _previewRoot;
    MeshRenderer _fillRenderer;
    MeshRenderer _edgeRenderer;
    bool _previewDeferred;
    bool _previewHiddenForPlay;
    long _placementOrder;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetPlacementOrder() => _nextPlacementOrder = 0;

    public bool IsEmpty
    {
        get
        {
            if (occupiedCard == null)
            {
                _placementOrder = 0;
                return true;
            }
            if (occupiedCard.IsInHand)
            {
                ReleaseOccupancy();
                return true;
            }

            return false;
        }
    }

    public WorldCard OccupiedCard => occupiedCard;

    /// <summary>Reservation order, used to preserve the first correctly placed series on a row.</summary>
    public long PlacementOrder => _placementOrder;

    /// <summary>Older saves pass zero and retain the deterministic order assigned during restore.</summary>
    public void RestorePlacementOrder(long order)
    {
        if (occupiedCard == null)
            return;
        if (order > 0)
        {
            _placementOrder = order;
            if (order > _nextPlacementOrder)
                _nextPlacementOrder = order;
        }
        else if (_placementOrder == 0)
            _placementOrder = ++_nextPlacementOrder;
    }

    /// <summary>Row on the cabinet (0 = first ShelfSlots_Level).</summary>
    public int RowIndex => rowIndex;

    /// <summary>Column on the row (0 at shelf local -X).</summary>
    public int ColumnIndex => columnIndex;

    /// <summary>Customer-facing slot number (1 = leftmost when facing the cabinet).</summary>
    public int SlotNumber
    {
        get
        {
            CardShelf shelf = GetComponentInParent<CardShelf>();
            if (shelf != null)
                return shelf.ResolveSlotNumber(this);

            return CardShelfCategories.ColumnToSlotNumber(columnIndex, OwnerShelfSlotsPerRow);
        }
    }

    public int OwnerShelfSlotsPerRow
    {
        get
        {
            CardShelf shelf = GetComponentInParent<CardShelf>();
            return shelf != null
                ? shelf.SlotsPerRow
                : CardShelfCategories.DefaultSlotsPerRow;
        }
    }

    public void SyncIndicesFromName()
    {
        if (CardShelfSlotNaming.TryParse(gameObject.name, out int _, out int column))
            columnIndex = column;
    }

    public void SyncIndicesFromHierarchy()
    {
        Transform levelRoot = transform.parent;
        if (levelRoot != null
            && CardShelfSlotNaming.TryParseLevelRowIndex(levelRoot.name, out int levelRow))
        {
            rowIndex = levelRow;
        }

        SyncIndicesFromName();
    }

    public bool RestoreOccupiedCard(WorldCard card, float surfacePadding, bool isCorrect)
    {
        return RestoreOccupiedCard(card, surfacePadding, isCorrect, playPlacementFeedback: true);
    }

    public bool RestoreOccupiedCard(
        WorldCard card,
        float surfacePadding,
        bool isCorrect,
        bool playPlacementFeedback)
    {
        if (card == null)
            return false;

        Occupy(card);
        card.PlaceOnShelfSlot(transform, surfacePadding);
        if (playPlacementFeedback)
            card.NotifyShelfPlacement(isCorrect);
        return true;
    }

    public void Occupy(WorldCard card)
    {
        // Occupy is called at reservation and again when a flight settles. Only a new
        // occupant gets a new order, so late arrivals cannot steal an established row.
        if (occupiedCard != card || (card != null && _placementOrder == 0))
            _placementOrder = card != null ? ++_nextPlacementOrder : 0;
        occupiedCard = card;
        RefreshPreviewVisibility();
    }

    public void ClearIfMatches(WorldCard card)
    {
        if (occupiedCard != card)
            return;

        ReleaseOccupancy();
        CardGroundQuery.UntrackShelfCard(card);
        card?.SetPlayerAimFocus(false);
        RefreshPreviewVisibility();

        CardShelf shelf = GetComponentInParent<CardShelf>();
        if (shelf != null)
            CabinetSignCompleteOverlay.Refresh(shelf);
    }

    public void RefreshOccupancy()
    {
        if (occupiedCard != null && occupiedCard.IsInHand)
            ReleaseOccupancy();
        RefreshPreviewVisibility();
    }

    void ReleaseOccupancy()
    {
        occupiedCard = null;
        _placementOrder = 0;
        GetComponentInParent<CardShelf>()?.ResetCompletionFeedback(rowIndex);
    }

    void Awake()
    {
        // Enabled slots hide their preview in OnEnable. Disabled authored slots
        // still receive Awake and must also hide their guide in Editor play mode.
        if (Application.isPlaying && !enabled)
            HidePreviewForPlayMode();
    }

    void OnEnable()
    {
        SyncIndicesFromHierarchy();
        if (Application.isPlaying)
        {
            _previewHiddenForPlay = false;
            HidePreviewForPlayMode();
            return;
        }

        EnsurePreview();
#if UNITY_EDITOR
        if (!IsEditingPrefabAsset())
            RefreshPreviewVisibility();
#else
        RefreshPreviewVisibility();
#endif
    }

    /// <summary>
    /// In play mode the slot is purely data: the editor preview stays hidden and occupancy is
    /// driven by explicit calls. A single scene holds 3000+ slots, so keeping LateUpdate alive
    /// only to re-hide already hidden renderers costs a measurable amount of frame time.
    /// Disabling the component skips that dispatch while leaving every public member usable.
    /// </summary>
    void Start()
    {
        if (!Application.isPlaying)
            return;

        HidePreviewForPlayMode();
        enabled = false;
    }

    void OnDisable()
    {
        // Scene unloading and player builds can remove the guide before the
        // slot is disabled. Only hide renderers that were actually bound.
        if (Application.isPlaying)
            HidePreviewForPlayMode();
        else
            SetPreviewRenderersEnabled(false);
    }

    void OnValidate()
    {
        if (Application.isPlaying)
            return;
#if UNITY_EDITOR
        if (IsEditingPrefabAsset())
            return;
#endif
        // SetParent/AddComponent are illegal during OnValidate — defer to editor delayCall.
        SchedulePreviewRefresh();
    }

    void SchedulePreviewRefresh()
    {
        if (Application.isPlaying || _previewDeferred)
            return;

        _previewDeferred = true;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += ApplyDeferredPreview;
#else
        _previewDeferred = false;
#endif
    }

#if UNITY_EDITOR
    void ApplyDeferredPreview()
    {
        _previewDeferred = false;
        if (this == null)
            return;

        if (IsEditingPrefabAsset())
            return;

        if (Application.isPlaying)
        {
            HidePreviewForPlayMode();
            return;
        }

        EnsurePreview();
        RefreshPreviewVisibility();
    }
#endif

    void RefreshPreviewVisibility()
    {
        bool show = !Application.isPlaying && IsEmpty;
        SetPreviewActive(show);
    }

    /// <summary>
    /// Editor preview uses renderer.enabled only — never GameObject.SetActive on the prefab asset
    /// (that flips m_IsActive and fills SourceTree with ~50 cabinet prefab diffs).
    /// </summary>
    void SetPreviewActive(bool active)
    {
        if (Application.isPlaying)
        {
            HidePreviewForPlayMode();
            return;
        }

        EnsurePreview();
        if (_previewRoot == null)
            return;

#if UNITY_EDITOR
        if (IsEditingPrefabAsset())
            return;
#endif

        SetPreviewRenderersEnabled(active);
    }

    void HidePreviewForPlayMode()
    {
        if (_previewHiddenForPlay)
            return;

        // Runtime slots need only occupancy data. Bind and hide any authored preview
        // once; never create or reposition editor-only meshes while aiming at a shelf.
        if (_previewRoot == null)
            _previewRoot = transform.Find(PreviewObjectName);
        if (_previewRoot != null)
        {
            if (_fillRenderer == null)
                _fillRenderer = _previewRoot.Find("Fill")?.GetComponent<MeshRenderer>();
            if (_edgeRenderer == null)
                _edgeRenderer = _previewRoot.Find("Edge")?.GetComponent<MeshRenderer>();
        }
        SetPreviewRenderersEnabled(false);
        _previewHiddenForPlay = true;
    }

    void SetPreviewRenderersEnabled(bool enabled)
    {
        if (!_fillRenderer && !_edgeRenderer)
            return;
#if UNITY_EDITOR
        if (IsEditingPrefabAsset())
            return;
#endif

        if (_fillRenderer != null)
            _fillRenderer.enabled = enabled;
        if (_edgeRenderer != null)
            _edgeRenderer.enabled = enabled;
    }

#if UNITY_EDITOR
    bool IsEditingPrefabAsset() =>
        PrefabUtility.IsPartOfPrefabAsset(gameObject);
#endif

    void EnsurePreview()
    {
#if UNITY_EDITOR
        if (BuildPipeline.isBuildingPlayer)
            return;
#endif
        if (_previewRoot == null)
        {
            Transform existing = transform.Find(PreviewObjectName);
            if (existing != null)
                _previewRoot = existing;
        }

        if (_previewRoot == null)
        {
            var go = new GameObject(PreviewObjectName);
            go.transform.SetParent(transform, false);
#if UNITY_EDITOR
            if (!IsEditingPrefabAsset())
                go.hideFlags = HideFlags.DontSave;
#endif
            _previewRoot = go.transform;
        }
        else if (!_previewRoot.gameObject.activeSelf)
        {
            // Prefab ships with SlotCardPreview inactive; enable only on scene instances (not prefab assets).
#if UNITY_EDITOR
            if (!IsEditingPrefabAsset())
                _previewRoot.gameObject.SetActive(true);
#else
            _previewRoot.gameObject.SetActive(true);
#endif
        }

        _previewRoot.localPosition = Vector3.zero;
        _previewRoot.localRotation = Quaternion.identity;
        _previewRoot.localScale = Vector3.one;

        EnsureSharedAssets();

        if (_fillRenderer == null)
            _fillRenderer = EnsureChildRenderer(_previewRoot, "Fill", _sharedCardPlaneMesh, _sharedFillMaterial);
        if (_edgeRenderer == null)
            _edgeRenderer = EnsureChildRenderer(_previewRoot, "Edge", CardVisualResources.InteractionBorderFrameMesh, _sharedEdgeMaterial);

        // Card plane: pivot at bottom-center, face along +Z (slot forward).
        Transform fillT = _fillRenderer.transform;
        fillT.localPosition = Vector3.zero;
        fillT.localRotation = Quaternion.identity;
        fillT.localScale = Vector3.one * CardDimensions.WorldCardScale;

        // Border mesh is authored in card-visual XY space (centered). Lift to card center.
        float halfHeight = PreviewCardHeight() * CardDimensions.WorldCardScale * 0.5f;
        Transform edgeT = _edgeRenderer.transform;
        edgeT.localPosition = new Vector3(0f, halfHeight, 0f);
        edgeT.localRotation = Quaternion.identity;
        edgeT.localScale = Vector3.one * CardDimensions.WorldCardScale;
    }

    static MeshRenderer EnsureChildRenderer(Transform parent, string childName, Mesh mesh, Material material)
    {
        Transform child = parent.Find(childName);
        GameObject go = child != null ? child.gameObject : new GameObject(childName);
        if (child == null)
            go.transform.SetParent(parent, false);

        var filter = go.GetComponent<MeshFilter>();
        if (filter == null)
            filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;

        var renderer = go.GetComponent<MeshRenderer>();
        if (renderer == null)
            renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    static void EnsureSharedAssets()
    {
        CardArtLibrary.EnsureLoaded();

        if (_sharedCardPlaneMesh == null)
            _sharedCardPlaneMesh = BuildUprightCardPlaneMesh();

        if (_sharedFillMaterial == null)
        {
            _sharedFillMaterial = RuntimeMaterialUtility.CreateUnlitMaterial(
                PreviewFillColor,
                enableInstancing: false,
                renderQueue: (int)RenderQueue.Transparent);
            SetMaterialTransparent(_sharedFillMaterial, PreviewFillColor);
        }

        if (_sharedEdgeMaterial == null)
        {
            _sharedEdgeMaterial = RuntimeMaterialUtility.CreateUnlitMaterial(
                PreviewEdgeColor,
                enableInstancing: false,
                renderQueue: (int)RenderQueue.Transparent + 1);
            SetMaterialTransparent(_sharedEdgeMaterial, PreviewEdgeColor);
        }
    }

    static void SetMaterialTransparent(Material material, Color color)
    {
        if (material == null)
            return;

        material.color = color;
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);

        material.SetOverrideTag("RenderType", "Transparent");
        material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.DisableKeyword("_ALPHATEST_ON");
        material.EnableKeyword("_ALPHABLEND_ON");
        material.renderQueue = (int)RenderQueue.Transparent;
    }

    static float PreviewCardWidth()
    {
        float width = CardDimensions.Width;
        return width > 0.001f ? width : 0.126f;
    }

    static float PreviewCardHeight()
    {
        float height = CardDimensions.Height;
        return height > 0.001f ? height : 0.176f;
    }

    /// <summary>
    /// Upright card quad in local space: bottom-center pivot, face toward +Z.
    /// </summary>
    static Mesh BuildUprightCardPlaneMesh()
    {
        float halfW = PreviewCardWidth() * 0.5f;
        float height = PreviewCardHeight();
        const float z = 0.001f;

        var mesh = new Mesh { name = "ShelfSlotCardPlane" };
        mesh.vertices = new[]
        {
            new Vector3(-halfW, 0f, z),
            new Vector3(halfW, 0f, z),
            new Vector3(halfW, height, z),
            new Vector3(-halfW, height, z),
        };
        mesh.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f),
        };
        // Front + back so it reads from both sides while editing.
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
