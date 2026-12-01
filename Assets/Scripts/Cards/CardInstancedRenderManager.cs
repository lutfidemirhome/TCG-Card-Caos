using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// GPU-instanced draws for static world cards that share mesh/material batches.
/// Definition-art cards batch by <see cref="CardDefinition.DefinitionId"/>;
/// English and Japanese face-down cards use separate back batches.
/// </summary>
public class CardInstancedRenderManager : MonoBehaviour
{
    public const string BackBatchKey = "__back__";
    public const string JapaneseBackBatchKey = "__back_japan__";
    public const string PaletteBatchPrefix = "palette:";

    const int MaxInstancesPerBatch = 1023;
    const int CardsRegisteredPerFrame = 256;
    // While the overlay covers the shop, spend up to 12 ms on registration
    // before yielding. Low frame rates otherwise add a full frame per 5 ms of work.
    const double CoopLoadingSliceSeconds = .012;

    [SerializeField] float drawDistance = 40f;

    static CardInstancedRenderManager _instance;

    readonly Dictionary<string, HashSet<WorldCard>> _cardsByBatchKey = new Dictionary<string, HashSet<WorldCard>>(160);
    readonly Dictionary<WorldCard, string> _batchKeyByCard = new Dictionary<WorldCard, string>(2048);
    readonly Matrix4x4[] _matrixBuffer = new Matrix4x4[MaxInstancesPerBatch];
    readonly List<string> _scratchBatchKeys = new List<string>(160);
    readonly List<WorldCard> _drawSortScratch = new List<WorldCard>(2048);
    readonly Plane[] _frustumPlanes = new Plane[6];
    readonly NearbyCardTextures _nearbyArt = new NearbyCardTextures();

    Camera _camera;
    float _drawDistanceSq;
    Coroutine _playModeSetupRoutine;

    public static CardInstancedRenderManager Instance => _instance;
    internal Material CoopLoadingFrontTemplate { get; private set; }

    public static bool DeferGroundRegistration { get; private set; }

    public static bool IsGameplayReady { get; private set; }

    public static void ResetGameplayReady()
    {
        IsGameplayReady = false;
        if (_instance) _instance._nearbyArt.Clear();
        GameProgressCounter.ClearLockedTotal();
    }

    public static void BeginBulkGroundLoad()
    {
        GameSaveRestore.ClearPendingPhysics();
        DeferGroundRegistration = true;
    }

    public static void EndBulkGroundLoad()
    {
        DeferGroundRegistration = false;
    }

    public void SchedulePlayModeSetup()
    {
        if (_playModeSetupRoutine != null)
        {
            StopCoroutine(_playModeSetupRoutine);
            ReleaseLoadingFrontTemplate();
        }

        _playModeSetupRoutine = StartCoroutine(PlayModeSetupRoutine());
    }

    IEnumerator PlayModeSetupRoutine()
    {
        yield return null;

        CardArtLibrary.EnsureLoaded();
        CardCatalog.EnsureLoaded();
        GameSaveManager.EnsureExists();
        yield return GameSoundEffects.PreloadRoutine();

        GameLoadMode loadMode = GameSceneLoader.PendingLoadMode;
        string pendingSlotId = GameSceneLoader.PendingSlotId;
        bool restoreFromSave = loadMode == GameLoadMode.Continue || loadMode == GameLoadMode.LoadSlot;

        if (restoreFromSave)
        {
            if (string.IsNullOrEmpty(pendingSlotId) && loadMode == GameLoadMode.Continue)
            {
                SaveSlotMetadata latest = GameSaveManager.GetLatestValidSave();
                pendingSlotId = latest != null ? latest.slotId : null;
            }

            if (!string.IsNullOrEmpty(pendingSlotId))
            {
                yield return GameSaveRestore.RestoreRoutine(pendingSlotId);
                if (GameSaveRestore.LastRestoreSucceeded)
                    GameSaveManager.NotifySaveRestored();
                else
                {
                    PhysicsLevelLayout.RestoreAuthoredItemsAfterFailedLoad();
                    yield return StartAuthoredLevelRoutine();
                    GameSaveManager.NotifyNewGameWorldReady();
                }
            }
            else
            {
                Debug.LogWarning("[Save] Continue/Load requested but no valid slot was found. Using the scene level.");
                yield return StartAuthoredLevelRoutine();
                GameSaveManager.NotifyNewGameWorldReady();
            }
        }
        else
        {
            yield return StartAuthoredLevelRoutine();
            GameSaveManager.NotifyNewGameWorldReady();
        }

        GameSceneLoader.ClearPendingLoad();
        EndBulkGroundLoad();
        if (CoopSession.InShop)
            CoopLoadingFrontTemplate = CardArtLibrary.CreateCoopLoadingFrontTemplate();
        try
        {
            yield return RegisterAllGroundCardsRoutine();
        }
        finally
        {
            ReleaseLoadingFrontTemplate();
        }
        yield return CardGroundStack.RebuildAllAsync();
        // Re-apply shelf/PSA poses AFTER ground rebuild — ApplyPileLayers used to snap Y to floor.
        RefreshAllShelfCardVisuals();
        RefreshAllPsaCabinetCardVisuals();
        yield return null;

        yield return ExteriorTrafficSpawner.PrewarmAll();
        IsGameplayReady = true;
        GameProgressCounter.LockTotalFromWorld();
        GameSaveRestore.ResumePendingPhysics();
        _playModeSetupRoutine = null;
    }

    static void RefreshAllShelfCardVisuals()
    {
        CardArtLibrary.EnsureLoaded();
        CardShelfSlot[] slots = Object.FindObjectsByType<CardShelfSlot>(
            FindObjectsInactive.Exclude);
        for (int i = 0; i < slots.Length; i++)
        {
            CardShelfSlot slot = slots[i];
            if (slot == null || slot.IsEmpty)
                continue;

            WorldCard card = slot.OccupiedCard;
            if (card == null)
                continue;

            CardShelf shelf = slot.GetComponentInParent<CardShelf>();
            float padding = shelf != null ? shelf.SurfacePadding : 0.003f;
            bool isCorrect = shelf != null && shelf.IsCorrectPlacement(card, slot);
            slot.RestoreOccupiedCard(card, padding, isCorrect, playPlacementFeedback: false);
            card.RefreshShelfVisualAfterLoad();
        }

        RefreshAllShelfCompleteSigns();
    }

    static void RefreshAllShelfCompleteSigns()
    {
        CardShelf[] shelves = Object.FindObjectsByType<CardShelf>(
            FindObjectsInactive.Exclude);
        for (int i = 0; i < shelves.Length; i++)
        {
            if (shelves[i] != null)
                CabinetSignCompleteOverlay.Refresh(shelves[i]);
        }
    }

    static void RefreshAllPsaCabinetCardVisuals()
    {
        PsaCabinetSlot[] slots = Object.FindObjectsByType<PsaCabinetSlot>(
            FindObjectsInactive.Exclude);
        for (int i = 0; i < slots.Length; i++)
        {
            PsaCabinetSlot slot = slots[i];
            if (slot == null || slot.IsEmpty)
                continue;

            WorldCard card = slot.OccupiedCard;
            if (card == null)
                continue;

            slot.RestoreOccupiedCard(card, playPlacementFeedback: false);
        }
    }

    IEnumerator StartAuthoredLevelRoutine()
    {
        // Leftover ScatteredCards from the old random spawn must not mix with the Grabbit scene.
        CardScatterUtility.ClearTestCards();
        PhysicsLevelLayout.NotifyNewGameUsingAuthoredLayout();
        yield break;
    }

    IEnumerator RegisterAllGroundCardsRoutine()
    {
        int processed = 0;

        WorldBoosterPack[] packs = Object.FindObjectsByType<WorldBoosterPack>(
            FindObjectsInactive.Exclude);
        for (int i = 0; i < packs.Length; i++)
        {
            WorldBoosterPack pack = packs[i];
            if (pack == null || pack.IsInHand)
                continue;

            pack.RegisterForAuthoredGround();
            processed++;
            if (processed % CardsRegisteredPerFrame == 0)
            {
                yield return null;
            }
        }

        WorldCard[] cards = Object.FindObjectsByType<WorldCard>(
            FindObjectsInactive.Exclude);
        // A fixed 256 cards per rendered frame makes a 10,000-card room wait for
        // nearly 40 frames even when the main thread has time left for loading.
        bool timedLoad = CoopSession.InShop;
        int checkInterval = timedLoad ? 32 : CardsRegisteredPerFrame;
        double sliceStarted = Time.realtimeSinceStartupAsDouble;
        for (int pass = 0; pass < 2; pass++)
        {
            bool demoPass = pass == 0;
            for (int i = 0; i < cards.Length; i++)
            {
                WorldCard card = cards[i];
                if (card == null || card.IsInHand)
                    continue;
                if (IsDemoAreaItem(card) != demoPass)
                    continue;

                // Restored display cards already belong to a shelf. Tracking them as ground
                // would rebuild their piles, then untrack/rebuild again in the final visual pass.
                if (card.GetComponentInParent<CardShelfSlot>() != null
                    || card.GetComponentInParent<PsaCabinetSlot>() != null)
                    continue;

                card.RegisterForInstancedGround();
                processed++;
                if (processed % checkInterval == 0 && (!timedLoad || Time.realtimeSinceStartupAsDouble - sliceStarted >= CoopLoadingSliceSeconds))
                {
                    yield return null;
                    sliceStarted = Time.realtimeSinceStartupAsDouble;
                }
            }
        }
    }

    static bool IsDemoAreaItem(Component component)
    {
        PhysicsLevelItem item = component.GetComponent<PhysicsLevelItem>();
        return item != null && item.Area == PhysicsLevelItem.AreaKind.Demo;
    }

    public static CardInstancedRenderManager EnsureExists()
    {
        if (_instance != null)
        {
            _instance.EnsureBucketsInitialized();
            return _instance;
        }

        var existing = FindAnyObjectByType<CardInstancedRenderManager>();
        if (existing != null)
        {
            _instance = existing;
            _instance.EnsureBucketsInitialized();
            return _instance;
        }

        var managerObject = new GameObject(nameof(CardInstancedRenderManager));
        var created = managerObject.AddComponent<CardInstancedRenderManager>();
        created.EnsureBucketsInitialized();
        return created;
    }

    void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        CacheDistances();
        EnsureBucketsInitialized();
    }

    void EnsureBucketsInitialized()
    {
        if (_drawDistanceSq <= 0f)
            CacheDistances();
    }

    void OnDisable() => _nearbyArt.Clear();

    void OnDestroy()
    {
        ReleaseLoadingFrontTemplate();
        if (_instance == this)
        {
            _instance = null;
        }
    }

    void ReleaseLoadingFrontTemplate()
    {
        if (CoopLoadingFrontTemplate != null)
            Destroy(CoopLoadingFrontTemplate);
        CoopLoadingFrontTemplate = null;
    }

    void OnValidate()
    {
        CacheDistances();
    }

    void CacheDistances()
    {
        drawDistance = Mathf.Max(4f, drawDistance);
        _drawDistanceSq = drawDistance * drawDistance;
    }

    void LateUpdate()
    {
        if (_camera == null)
            _camera = Camera.main;

        if (_camera != null)
            GeometryUtility.CalculateFrustumPlanes(_camera, _frustumPlanes);

        if (IsGameplayReady && _instance == this) _nearbyArt.Refresh(_camera);
        DrawInstancedCards();
        CullGroundPackRenderers();
    }

    public void Register(WorldCard card)
    {
        if (card == null || card.IsInHand)
            return;

        EnsureBucketsInitialized();
        CardGroundStack.Track(card);

        if (!card.CanUseInstancedRendering && !card.CanUseInstancedBackRendering)
            return;

        string batchKey = card.GetInstancedBatchKey();
        if (!_cardsByBatchKey.TryGetValue(batchKey, out HashSet<WorldCard> bucket))
        {
            bucket = new HashSet<WorldCard>();
            _cardsByBatchKey[batchKey] = bucket;
        }

        if (_batchKeyByCard.TryGetValue(card, out string previousKey) && previousKey != batchKey)
        {
            if (_cardsByBatchKey.TryGetValue(previousKey, out HashSet<WorldCard> previousBucket))
                previousBucket.Remove(card);
        }

        bucket.Add(card);
        _batchKeyByCard[card] = batchKey;
    }

    public void Unregister(WorldCard card)
    {
        if (card == null)
            return;

        EnsureBucketsInitialized();
        if (!_batchKeyByCard.TryGetValue(card, out string batchKey))
            return;

        if (_cardsByBatchKey.TryGetValue(batchKey, out HashSet<WorldCard> bucket))
            bucket.Remove(card);

        _batchKeyByCard.Remove(card);
    }

    public static void ReleaseFromGround(WorldCard card)
    {
        Instance?.Unregister(card);
        CardGroundStack.Untrack(card);
    }

    void DrawInstancedCards()
    {
        if (_camera == null || _batchKeyByCard.Count == 0)
            return;

        EnsureBucketsInitialized();

        Mesh frontMesh = CardArtLibrary.InstancedCardMesh;
        Mesh backMesh = CardArtLibrary.InstancedCardBackMesh;
        if (frontMesh == null)
            return;

        _scratchBatchKeys.Clear();

        foreach (KeyValuePair<string, HashSet<WorldCard>> pair in _cardsByBatchKey)
        {
            if (pair.Value != null && pair.Value.Count > 0)
                _scratchBatchKeys.Add(pair.Key);
        }

        for (int i = 0; i < _scratchBatchKeys.Count; i++)
        {
            string batchKey = _scratchBatchKeys[i];
            if (!_cardsByBatchKey.TryGetValue(batchKey, out HashSet<WorldCard> cards))
                continue;

            bool backFace = batchKey == BackBatchKey || batchKey == JapaneseBackBatchKey;
            Mesh mesh = backFace ? backMesh : frontMesh;
            if (mesh == null)
                continue;

            _drawSortScratch.Clear();
            foreach (WorldCard card in cards)
            {
                if (card == null)
                    continue;
                if (backFace ? !card.CanUseInstancedBackRendering : !card.CanUseInstancedRendering)
                    continue;
                if (!ShouldRenderCard(card))
                    continue;

                _drawSortScratch.Add(card);
            }

            if (_drawSortScratch.Count == 0)
                continue;

            // Resolve textures/materials only after at least one card is visible.
            Material material = ResolveBatchMaterial(batchKey);
            if (material == null)
                continue;

            if (_drawSortScratch.Count <= 256)
                _drawSortScratch.Sort(CompareDrawOrder);

            int writeIndex = 0;
            for (int c = 0; c < _drawSortScratch.Count; c++)
            {
                _matrixBuffer[writeIndex++] = _drawSortScratch[c].GetInstancedDrawMatrix();
                if (writeIndex < MaxInstancesPerBatch)
                    continue;

                DrawBatch(mesh, material, _matrixBuffer, writeIndex);
                writeIndex = 0;
            }

            if (writeIndex > 0)
                DrawBatch(mesh, material, _matrixBuffer, writeIndex);
        }
    }

    static Material ResolveBatchMaterial(string batchKey)
    {
        if (batchKey == JapaneseBackBatchKey)
            return CardArtLibrary.GetInstancedGroundBackMaterial(japanese: true);

        if (batchKey == BackBatchKey)
            return CardArtLibrary.GetInstancedGroundBackMaterial();

        if (batchKey.StartsWith(PaletteBatchPrefix))
        {
            string paletteText = batchKey.Substring(PaletteBatchPrefix.Length);
            if (int.TryParse(paletteText, out int paletteIndex))
                return CardArtLibrary.GetFrontMaterial(paletteIndex, CardTextureQuality.World);
        }

        if (CardCatalog.TryGetById(batchKey, out CardDefinition definition))
            return CardArtLibrary.GetFrontMaterial(definition, CardTextureQuality.World);

        return null;
    }

    static int CompareDrawOrder(WorldCard a, WorldCard b)
    {
        int layerCompare = a.GroundStackLayer.CompareTo(b.GroundStackLayer);
        if (layerCompare != 0)
            return layerCompare;

        return WorldCardDrawOrder.CompareStableInstanceId(a, b);
    }

    bool ShouldRenderCard(WorldCard card)
    {
        Bounds bounds = card.GetInstancedCullBounds();
        if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, bounds))
            return false;

        if (_camera == null)
            return true;

        Vector3 closestPoint = bounds.ClosestPoint(_camera.transform.position);
        return (closestPoint - _camera.transform.position).sqrMagnitude <= _drawDistanceSq;
    }

    void CullGroundPackRenderers()
    {
        if (_camera == null)
            return;

        int packCount = CardGroundStack.TrackedPackCount;
        for (int i = 0; i < packCount; i++)
        {
            WorldBoosterPack pack = CardGroundStack.TrackedPackAt(i);
            if (pack == null)
                continue;

            if (pack.IsInHand || pack.HasActivePhysics || pack.State != WorldBoosterPack.PackState.World)
            {
                pack.SetGroundModelVisible(true);
                continue;
            }

            pack.SetGroundModelVisible(ShouldRenderPack(pack));
        }
    }

    bool ShouldRenderPack(WorldBoosterPack pack)
    {
        if (pack.IsAuthoredLevelItem)
            return true;

        Bounds bounds = pack.GetCullBounds();
        if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, bounds))
            return false;

        Vector3 closestPoint = bounds.ClosestPoint(_camera.transform.position);
        return (closestPoint - _camera.transform.position).sqrMagnitude <= _drawDistanceSq;
    }

    static void DrawBatch(Mesh mesh, Material material, Matrix4x4[] matrices, int count)
    {
        Graphics.DrawMeshInstanced(
            mesh,
            0,
            material,
            matrices,
            count,
            properties: null,
            ShadowCastingMode.Off,
            receiveShadows: false,
            CardLayers.WorldCard);
    }
}
