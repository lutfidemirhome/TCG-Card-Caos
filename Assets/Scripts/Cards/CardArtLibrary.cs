using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Loads the shared trading-card mesh and front/back materials.
/// Run "TCG Card Chaos → Refresh Card Textures From Templates" after editing template PNGs
/// (or reimport the PNG — copies under Assets/Resources/Cards update automatically).
/// </summary>
public static class CardArtLibrary
{
    public const string FrontTextureAssetPath = "Assets/Art/Cards/card_texture_ön_test.png";
    public const string BackTextureAssetPath = "Assets/Art/Cards/kart_arka_template.png";
    public const string JapaneseBackTextureAssetPath = "Assets/Art/Cards/Japanese/kart_arka_template_japon.png";
    public const string JapaneseBackResourcePath = "Cards/JapaneseCardBack/kart_arka_template_japon";
    public const string FrontMaterialAssetPath = "Assets/Art/Cards/CardFront.mat";
    public const string BackMaterialAssetPath = "Assets/Art/Cards/CardBack.mat";

    public const string RuntimeMeshResourcePath = "Cards/TradingCardMesh";
    public const string RuntimeInstancedMeshResourcePath = "Cards/InstancedCardMesh";
    public const string RuntimeInstancedBackMeshResourcePath = "Cards/InstancedCardBackMesh";
    public const string RuntimeFrontWorldMaterialResourcePath = "Cards/CardFrontWorld";
    public const string RuntimeBackWorldMaterialResourcePath = "Cards/CardBackWorld";
    public const string RuntimeFrontDetailMaterialResourcePath = "Cards/CardFrontDetail";
    public const string RuntimeBackDetailMaterialResourcePath = "Cards/CardBackDetail";

    /// <summary>Lays the imported upright card model flat on the table.</summary>
    public static readonly Quaternion WorldVisualRotation = Quaternion.Euler(-90f, 0f, 0f);

    /// <summary>Cancels horizontal mirror for flat ground cards (left-right text).</summary>
    public static readonly Vector3 WorldVisualScale = new Vector3(-1f, 1f, 1f);

    /// <summary>
    /// When true, card faces ignore shop lights (Unlit). Bloom can still glow on very bright pixels.
    /// Flip off to restore URP Lit.
    /// </summary>
    public const bool UseUnlitCardMaterials = true;

    /// <summary>Orientates the textured face toward the camera in the hand fan.</summary>
    public static readonly Quaternion HandVisualRotation = Quaternion.Euler(-90f, 180f, 0f);

    /// <summary>Cancels the horizontal mirror from HandVisualRotation (left-right symmetry).</summary>
    public static readonly Vector3 HandVisualScale = new Vector3(-1f, 1f, 1f);

    /// <summary>Pitches a reveal card flat toward the camera (same basis as the hand fan).</summary>
    public static readonly Quaternion RevealRootLocalRotation =
        Quaternion.FromToRotation(Vector3.up, -Vector3.forward);

    /// <summary>Pack reveal: front submesh (+Z) toward the camera (matches the hand fan).</summary>
    public static readonly Quaternion RevealFrontVisualLocalRotation = HandVisualRotation;

    /// <summary>
    /// Pack reveal: back toward camera, logo upright. X shows the back face; Z corrects art orientation.
    /// </summary>
    public static readonly Quaternion RevealBackVisualLocalRotation =
        HandVisualRotation * Quaternion.Euler(180f, 0f, 180f);

    /// <summary>Upright card on shelf slots (+Y height, +Z face).</summary>
    public static readonly Quaternion ShelfVisualRotation = Quaternion.identity;

    /// <summary>Cancels horizontal mirror for upright shelf cards (left-right text).</summary>
    public static readonly Vector3 ShelfVisualScale = new Vector3(-1f, 1f, 1f);

    /// <summary>Shader UV scale/offset for shared back materials (cancels mesh back flipU + visual scale X = -1).</summary>
    public static readonly Vector2 BackTextureUScale = new Vector2(-1f, 1f);

    /// <summary>Shader UV offset paired with <see cref="BackTextureUScale"/>.</summary>
    public static readonly Vector2 BackTextureUOffset = new Vector2(1f, 0f);

    public static readonly Quaternion ModelCorrectionRotation = WorldVisualRotation;

    static Mesh _cardMesh;
    static Mesh _handCardMesh;
    static Mesh _instancedCardMesh;
    static Mesh _instancedCardBackMesh;
    static Material _sharedFrontWorldTemplate;
    static Material _sharedBackWorldTemplate;
    static Material _sharedFrontDetailTemplate;
    static Material _sharedBackDetailTemplate;
    static Material _instancedGroundBackMaterial;
    static Material _runtimeMeshBackDetailMaterial;
    static Material _runtimeMeshBackWorldMaterial;
    static Material _japaneseInstancedGroundBackMaterial;
    static Material _japaneseMeshBackDetailMaterial;
    static Material _japaneseMeshBackWorldMaterial;
    static Texture2D _japaneseBackTexture;
    static Vector3? _flatSize;
    static Rect? _frontArtUvRect;
    static readonly Dictionary<int, Material> FrontWorldMaterialsByPalette = new Dictionary<int, Material>();
    static readonly Dictionary<int, Material> FrontDetailMaterialsByPalette = new Dictionary<int, Material>();
    static readonly Dictionary<string, Material> FrontWorldMaterialsByDefinition = new Dictionary<string, Material>();
    static readonly Dictionary<string, Material> FrontDetailMaterialsByDefinition = new Dictionary<string, Material>();

    public static float FlatWidth => FlatSize.x;
    public static float FlatHeight => FlatSize.z;
    public static float FlatThickness => FlatSize.y;

    public static Vector3 FlatSize
    {
        get
        {
            EnsureLoaded();
            if (_flatSize == null)
                _flatSize = ComputeFlatSize(_cardMesh);

            return _flatSize.Value;
        }
    }

    public static Bounds MeshBounds
    {
        get
        {
            EnsureLoaded();
            return _cardMesh != null ? _cardMesh.bounds : new Bounds(Vector3.zero, new Vector3(0.126f, 0.176f, 0.004f));
        }
    }

    /// <summary>Corner radius of the card mesh silhouette in mesh-local XY space.</summary>
    public static float MeshCornerRadius => CardModelDimensions.CornerRadius;

    public static Mesh CardMesh
    {
        get
        {
            EnsureLoaded();
            return _cardMesh;
        }
    }

    /// <summary>
    /// Front/back faces only — no perimeter edge strips. Hand cards face the camera directly,
    /// so edge UVs would show the art's black padding as a jagged top border.
    /// </summary>
    public static Mesh HandCardMesh
    {
        get
        {
            EnsureLoaded();
            if (_handCardMesh == null && _cardMesh != null)
            {
                _handCardMesh = CardMeshBuilder.CreateTradingCardMeshFromReference(
                    _cardMesh,
                    includeEdgeGeometry: false);
                if (_handCardMesh != null)
                    _handCardMesh.name = "HandCardMesh";
            }

            return _handCardMesh != null ? _handCardMesh : _cardMesh;
        }
    }

    /// <summary>Lightweight front-face quad for GPU-instanced ground cards.</summary>
    public static Mesh InstancedCardMesh
    {
        get
        {
            EnsureLoaded();
            return _instancedCardMesh != null ? _instancedCardMesh : _cardMesh;
        }
    }

    /// <summary>Lightweight back-face quad for GPU-instanced face-down ground cards.</summary>
    public static Mesh InstancedCardBackMesh
    {
        get
        {
            EnsureLoaded();
            return _instancedCardBackMesh != null ? _instancedCardBackMesh : _instancedCardMesh;
        }
    }

    /// <summary>UV rect of the readable front art, for screen-space inspect UI.</summary>
    public static Rect FrontArtUvRect
    {
        get
        {
            EnsureLoaded();
            if (_frontArtUvRect == null)
            {
                if (_cardMesh != null && CardMeshBuilder.TryGetFrontFaceUvRect(_cardMesh, out Rect rect))
                    _frontArtUvRect = rect;
                else
                    _frontArtUvRect = new Rect(0f, 0f, 1f, 1f);
            }

            return _frontArtUvRect.Value;
        }
    }

    public static Material GetBackMaterial(CardTextureQuality quality)
    {
        return GetBackMaterial(quality, japanese: false);
    }

    public static Material GetBackMaterial(CardTextureQuality quality, CardDefinition definition)
    {
        return GetBackMaterial(quality, definition != null && definition.IsJapanese);
    }

    public static Material GetBackMaterial(CardTextureQuality quality, bool japanese)
    {
        EnsureLoaded();
        if (japanese)
            return GetJapaneseBackMaterial(quality);

        if (quality == CardTextureQuality.World)
        {
            if (_runtimeMeshBackWorldMaterial == null || IsBrokenMaterial(_runtimeMeshBackWorldMaterial))
            {
                _runtimeMeshBackWorldMaterial = CreateMaterialFromTemplate(
                    _sharedBackWorldTemplate,
                    "CardBackWorldMeshRuntime");
                ApplyBackTextureUFlip(_runtimeMeshBackWorldMaterial);
                ApplySharperGroundBackTexture(_runtimeMeshBackWorldMaterial);
                ConfigureGroundWorldMaterial(_runtimeMeshBackWorldMaterial);
            }

            return _runtimeMeshBackWorldMaterial;
        }

        if (_runtimeMeshBackDetailMaterial == null || IsBrokenMaterial(_runtimeMeshBackDetailMaterial))
        {
            _runtimeMeshBackDetailMaterial = CreateMaterialFromTemplate(
                _sharedBackDetailTemplate,
                "CardBackDetailMeshRuntime");
            ApplyBackTextureUFlip(_runtimeMeshBackDetailMaterial);
            ConfigureHandDetailMaterial(_runtimeMeshBackDetailMaterial);
        }

        return _runtimeMeshBackDetailMaterial;
    }

    /// <summary>
    /// Instanced face-down ground cards: mesh UVs are U-flipped like fronts, with no WorldVisualScale.x = -1.
    /// V flip cancels the instanced draw's 180° X rotation; U flip keeps the back aligned with in-flight art.
    /// Do not use <see cref="ApplyBackTextureUFlip"/> here — that flip is only for shelf/hand/detail back faces.
    /// </summary>
    public static Material GetInstancedGroundBackMaterial()
    {
        return GetInstancedGroundBackMaterial(japanese: false);
    }

    public static Material GetInstancedGroundBackMaterial(bool japanese)
    {
        EnsureLoaded();
        if (japanese)
            return GetJapaneseInstancedGroundBackMaterial();

        if (_instancedGroundBackMaterial == null)
        {
            _instancedGroundBackMaterial = new Material(_sharedBackWorldTemplate)
            {
                name = "CardBackWorldInstancedGround",
                enableInstancing = true,
            };
            ApplyInstancedGroundBackTextureTransform(_instancedGroundBackMaterial);
            ApplySharperGroundBackTexture(_instancedGroundBackMaterial);
            ConfigureGroundWorldMaterial(_instancedGroundBackMaterial);
        }

        return _instancedGroundBackMaterial;
    }

    static Texture2D GetJapaneseBackTexture()
    {
        if (_japaneseBackTexture == null)
            _japaneseBackTexture = Resources.Load<Texture2D>(JapaneseBackResourcePath);

        return _japaneseBackTexture;
    }

    static Material GetJapaneseBackMaterial(CardTextureQuality quality)
    {
        Texture2D japaneseBack = GetJapaneseBackTexture();
        if (quality == CardTextureQuality.World)
        {
            if (_japaneseMeshBackWorldMaterial == null || IsBrokenMaterial(_japaneseMeshBackWorldMaterial))
            {
                _japaneseMeshBackWorldMaterial = CreateMaterialFromTemplate(
                    _sharedBackWorldTemplate,
                    "CardBackWorldMeshRuntimeJapan");
                ApplyTextureMap(_japaneseMeshBackWorldMaterial, japaneseBack);
                ApplyBackTextureUFlip(_japaneseMeshBackWorldMaterial);
                if (japaneseBack != null)
                    SharpenGroundItemTexture(japaneseBack);
                ConfigureGroundWorldMaterial(_japaneseMeshBackWorldMaterial);
            }

            return _japaneseMeshBackWorldMaterial;
        }

        if (_japaneseMeshBackDetailMaterial == null || IsBrokenMaterial(_japaneseMeshBackDetailMaterial))
        {
            _japaneseMeshBackDetailMaterial = CreateMaterialFromTemplate(
                _sharedBackDetailTemplate,
                "CardBackDetailMeshRuntimeJapan");
            ApplyTextureMap(_japaneseMeshBackDetailMaterial, japaneseBack);
            ApplyBackTextureUFlip(_japaneseMeshBackDetailMaterial);
            ConfigureHandDetailMaterial(_japaneseMeshBackDetailMaterial);
        }

        return _japaneseMeshBackDetailMaterial;
    }

    static Material GetJapaneseInstancedGroundBackMaterial()
    {
        if (_japaneseInstancedGroundBackMaterial == null)
        {
            Texture2D japaneseBack = GetJapaneseBackTexture();
            _japaneseInstancedGroundBackMaterial = new Material(_sharedBackWorldTemplate)
            {
                name = "CardBackWorldInstancedGroundJapan",
                enableInstancing = true,
            };
            ApplyTextureMap(_japaneseInstancedGroundBackMaterial, japaneseBack);
            ApplyInstancedGroundBackTextureTransform(_japaneseInstancedGroundBackMaterial);
            if (japaneseBack != null)
                SharpenGroundItemTexture(japaneseBack);
            ConfigureGroundWorldMaterial(_japaneseInstancedGroundBackMaterial);
        }

        return _japaneseInstancedGroundBackMaterial;
    }

    static void ApplyTextureMap(Material material, Texture2D texture)
    {
        if (material == null || texture == null)
            return;

        if (material.HasProperty("_BaseMap"))
            material.SetTexture("_BaseMap", texture);
        if (material.HasProperty("_MainTex"))
            material.SetTexture("_MainTex", texture);
    }

    public static bool IsBrokenMaterial(Material material)
    {
        if (material == null || material.shader == null)
            return true;

        // A headless player reports every shader as unsupported. Replacing a cached
        // material there would allocate an identical fallback on every card move.
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            return false;

        string shaderName = material.shader.name;
        return string.IsNullOrEmpty(shaderName)
            || shaderName.IndexOf("InternalError") >= 0
            || !material.shader.isSupported;
    }

    public static void InvalidateFrontMaterials(CardDefinition definition, int paletteIndex)
    {
        if (definition != null && !string.IsNullOrEmpty(definition.DefinitionId))
        {
            FrontDetailMaterialsByDefinition.Remove(definition.DefinitionId + ":" + (int)CardTextureQuality.Detail);
            FrontWorldMaterialsByDefinition.Remove(definition.DefinitionId + ":" + (int)CardTextureQuality.World);
        }

        FrontDetailMaterialsByPalette.Remove(paletteIndex);
        FrontWorldMaterialsByPalette.Remove(paletteIndex);
    }

    public static Material CreateFallbackLitMaterial(Texture2D texture, string materialName)
    {
        Shader shader = UseUnlitCardMaterials
            ? Shader.Find("Universal Render Pipeline/Unlit")
            : Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");

        var material = new Material(shader)
        {
            name = string.IsNullOrEmpty(materialName) ? "CardFallbackLit" : materialName
        };
        ApplyFrontTexture(material, texture);
        ConfigureHandDetailMaterial(material);
        return material;
    }

    public static Material GetFrontMaterial(int paletteIndex, CardTextureQuality quality = CardTextureQuality.Detail)
    {
        EnsureLoaded();

        Dictionary<int, Material> cache = quality == CardTextureQuality.World
            ? FrontWorldMaterialsByPalette
            : FrontDetailMaterialsByPalette;

        Material template = quality == CardTextureQuality.World
            ? _sharedFrontWorldTemplate
            : _sharedFrontDetailTemplate;

        if (cache.TryGetValue(paletteIndex, out Material frontMaterial) && IsBrokenMaterial(frontMaterial))
        {
            cache.Remove(paletteIndex);
            frontMaterial = null;
        }

        if (frontMaterial == null)
        {
            frontMaterial = CreateMaterialFromTemplate(template, "CardFrontPalette_" + paletteIndex);
            if (quality == CardTextureQuality.World)
            {
                frontMaterial.enableInstancing = true;
                ConfigureGroundWorldMaterial(frontMaterial);
            }
            else
            {
                ConfigureHandDetailMaterial(frontMaterial);
            }

            cache[paletteIndex] = frontMaterial;
        }

        return frontMaterial;
    }

    public static Material GetFrontMaterial(CardDefinition definition, CardTextureQuality quality = CardTextureQuality.Detail)
    {
        EnsureLoaded();

        if (definition == null || definition.FrontTexture == null)
            return GetFrontMaterial(0, quality);

        Dictionary<string, Material> cache = quality == CardTextureQuality.World
            ? FrontWorldMaterialsByDefinition
            : FrontDetailMaterialsByDefinition;

        Material template = quality == CardTextureQuality.World
            ? _sharedFrontWorldTemplate
            : _sharedFrontDetailTemplate;

        string cacheKey = definition.DefinitionId + ":" + (int)quality;
        if (cache.TryGetValue(cacheKey, out Material frontMaterial) && IsBrokenMaterial(frontMaterial))
        {
            cache.Remove(cacheKey);
            frontMaterial = null;
        }

        if (frontMaterial == null)
        {
            Material prepared = quality == CardTextureQuality.Detail
                ? CardInstancedRenderManager.Instance?.CoopLoadingFrontTemplate : null;
            string materialName = "CardFront_" + definition.DefinitionId;
            frontMaterial = prepared != null
                ? new Material(prepared) { name = materialName }
                : CreateMaterialFromTemplate(template, materialName);
            ApplyFrontTexture(frontMaterial, definition.FrontTexture);
            if (quality == CardTextureQuality.World)
            {
                frontMaterial.enableInstancing = true;
                ConfigureGroundWorldMaterial(frontMaterial);
            }
            else if (prepared == null)
            {
                ConfigureHandDetailMaterial(frontMaterial);
            }

            cache[cacheKey] = frontMaterial;
        }

        return frontMaterial;
    }

    internal static Material CreateCoopLoadingFrontTemplate()
    {
        // The authored fronts share the same render state. Configure it once before
        // cloning each definition's private material and assigning its own texture.
        // An incomplete template still goes through the ordinary per-card repair.
        if (IsBrokenMaterial(_sharedFrontDetailTemplate)
            || !_sharedFrontDetailTemplate.HasProperty("_BaseMap")
            || !_sharedFrontDetailTemplate.HasProperty("_MainTex"))
            return null;
        var prepared = new Material(_sharedFrontDetailTemplate) { name = "Co-op loading card front" };
        ConfigureHandDetailMaterial(prepared);
        return prepared;
    }

    static Material CreateMaterialFromTemplate(Material template, string materialName)
    {
        Material material;
        if (template != null && !IsBrokenMaterial(template))
            material = new Material(template);
        else
            material = CreateFallbackLitMaterial(null, materialName);

        if (!string.IsNullOrEmpty(materialName))
            material.name = materialName;
        return material;
    }

    static void ApplyFrontTexture(Material material, Texture2D texture)
    {
        if (material == null || texture == null)
            return;

        SharpenGroundItemTexture(texture);
        if (material.HasProperty("_BaseMap"))
            material.SetTexture("_BaseMap", texture);
        if (material.HasProperty("_MainTex"))
            material.SetTexture("_MainTex", texture);
    }

    /// <summary>
    /// Ground cards and packs sit almost edge-on to the camera. Default aniso=1 then picks a
    /// blurry mip a few metres out.
    /// </summary>
    public static void SharpenGroundItemTexture(Texture texture)
    {
        if (texture == null)
            return;

        if (texture.anisoLevel < 8)
            texture.anisoLevel = 8;
        texture.mipMapBias = -0.75f;
    }

    /// <summary>
    /// Shared world back is baked at 512px; unique fronts stay at 2048. Use the 1024 detail
    /// back on the floor so face-down cards match the sharpened fronts.
    /// </summary>
    static void ApplySharperGroundBackTexture(Material material)
    {
        if (material == null || _sharedBackDetailTemplate == null)
            return;

        Texture detail = _sharedBackDetailTemplate.HasProperty("_BaseMap")
            ? _sharedBackDetailTemplate.GetTexture("_BaseMap")
            : null;
        if (detail == null && _sharedBackDetailTemplate.HasProperty("_MainTex"))
            detail = _sharedBackDetailTemplate.GetTexture("_MainTex");
        if (detail == null)
            return;

        SharpenGroundItemTexture(detail);
        if (material.HasProperty("_BaseMap"))
            material.SetTexture("_BaseMap", detail);
        if (material.HasProperty("_MainTex"))
            material.SetTexture("_MainTex", detail);
    }

    public static Material[] GetCardMaterials(int paletteIndex, CardTextureQuality quality = CardTextureQuality.Detail)
    {
        return new[]
        {
            GetFrontMaterial(paletteIndex, quality),
            GetBackMaterial(quality),
        };
    }

    public static Material[] GetCardMaterials(CardDefinition definition, CardTextureQuality quality = CardTextureQuality.Detail)
    {
        EnsureLoaded();
        return new[]
        {
            GetFrontMaterial(definition, quality),
            GetBackMaterial(quality, definition),
        };
    }

    public static Texture2D GetDefinitionFrontTexture(CardDefinition definition)
    {
        return definition != null ? definition.FrontTexture : null;
    }

    public static void ResetCache()
    {
        _cardMesh = null;
        _handCardMesh = null;
        _instancedCardMesh = null;
        _instancedCardBackMesh = null;
        _instancedGroundBackMaterial = null;
        _runtimeMeshBackDetailMaterial = null;
        _runtimeMeshBackWorldMaterial = null;
        _japaneseInstancedGroundBackMaterial = null;
        _japaneseMeshBackDetailMaterial = null;
        _japaneseMeshBackWorldMaterial = null;
        _japaneseBackTexture = null;
        _sharedFrontWorldTemplate = null;
        _sharedBackWorldTemplate = null;
        _sharedFrontDetailTemplate = null;
        _sharedBackDetailTemplate = null;
        _flatSize = null;
        _frontArtUvRect = null;
        FrontWorldMaterialsByPalette.Clear();
        FrontDetailMaterialsByPalette.Clear();
        FrontWorldMaterialsByDefinition.Clear();
        FrontDetailMaterialsByDefinition.Clear();
        CardVisualResources.ResetOutlineCache();
    }

    public static void EnsureLoaded()
    {
        if (_cardMesh != null
            && _sharedFrontWorldTemplate != null
            && _sharedBackWorldTemplate != null
            && _sharedFrontDetailTemplate != null
            && _sharedBackDetailTemplate != null)
        {
            return;
        }

        if (!TryLoadRuntimeAssets())
        {
            Debug.LogError(
                "CardArtLibrary: Missing runtime card assets. In Unity, run TCG Card Chaos → Setup Card Art, then respawn cards.");
        }
    }

    static bool TryLoadRuntimeAssets()
    {
        _cardMesh = Resources.Load<Mesh>(RuntimeMeshResourcePath);
        _instancedCardMesh = Resources.Load<Mesh>(RuntimeInstancedMeshResourcePath);
        _instancedCardMesh = PrepareInstancedFrontMesh(_instancedCardMesh);
        _instancedCardBackMesh = Resources.Load<Mesh>(RuntimeInstancedBackMeshResourcePath);
        if (_instancedCardBackMesh == null)
            _instancedCardBackMesh = CardMeshBuilder.CreatePrototypeInstancedBackQuad();
        _instancedCardBackMesh = PrepareInstancedFrontMesh(_instancedCardBackMesh);
        _sharedFrontWorldTemplate = Resources.Load<Material>(RuntimeFrontWorldMaterialResourcePath);
        _sharedBackWorldTemplate = Resources.Load<Material>(RuntimeBackWorldMaterialResourcePath);
        _sharedFrontDetailTemplate = Resources.Load<Material>(RuntimeFrontDetailMaterialResourcePath);
        _sharedBackDetailTemplate = Resources.Load<Material>(RuntimeBackDetailMaterialResourcePath);

        if (_sharedFrontDetailTemplate == null)
            _sharedFrontDetailTemplate = Resources.Load<Material>("Cards/CardFrontDetail");

        if (_sharedBackDetailTemplate == null)
            _sharedBackDetailTemplate = Resources.Load<Material>("Cards/CardBackDetail");

        if (_sharedFrontWorldTemplate == null && _sharedFrontDetailTemplate != null)
        {
            _sharedFrontWorldTemplate = new Material(_sharedFrontDetailTemplate)
            {
                name = "CardFrontWorld_RuntimeFallback"
            };
        }

        if (_sharedBackWorldTemplate == null && _sharedBackDetailTemplate != null)
        {
            _sharedBackWorldTemplate = new Material(_sharedBackDetailTemplate)
            {
                name = "CardBackWorld_RuntimeFallback"
            };
        }

        return _cardMesh != null && _sharedFrontDetailTemplate != null && _sharedBackDetailTemplate != null;
    }

    /// <summary>
    /// GPU-instanced ground quads only. Queue 2501 draws after SSAO; mesh cards must stay opaque (Detail).
    /// </summary>
    public static void ConfigureGroundWorldMaterial(Material material, bool preserveCardColors = true)
    {
        if (material == null)
            return;

        ApplyUnlitCardShader(material, preserveCardColors);
        ApplyNoShadowMaterialSettings(material);
        ForceOpaqueSurface(material);
        if (material.HasProperty("_ZWrite"))
            material.SetFloat("_ZWrite", 1f);

        // One-sided instanced quads vanish when a card is slightly tilted. Two-sided draw keeps
        // the remaining GPU-instanced cards visible from both faces.
        if (material.HasProperty("_Cull"))
            material.SetFloat("_Cull", (float)CullMode.Off);

        if (material.HasProperty("_BaseMap"))
            SharpenGroundItemTexture(material.GetTexture("_BaseMap"));
        if (material.HasProperty("_MainTex"))
            SharpenGroundItemTexture(material.GetTexture("_MainTex"));

        material.renderQueue = 2501;
    }

    /// <summary>
    /// Mesh cards (hand, throw, shelf flight, PSA slabs): solid opaque. Unlit when
    /// <see cref="UseUnlitCardMaterials"/> is on so art is not relit by the shop.
    /// </summary>
    public static void ConfigureHandDetailMaterial(Material material)
    {
        if (material == null)
            return;

        ApplyUnlitCardShader(material);
        ApplyNoShadowMaterialSettings(material);
        ForceOpaqueSurface(material);
        material.renderQueue = (int)RenderQueue.Geometry;
    }

    static void ApplyUnlitCardShader(Material material, bool preserveCardColors = true)
    {
        if (material == null || !UseUnlitCardMaterials)
            return;

        Shader unlit = preserveCardColors ? CardArtColorCorrection.GetShader() : null;
        if (unlit == null)
            unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlit == null || material.shader == unlit)
            return;

        Texture baseMap = material.HasProperty("_BaseMap") ? material.GetTexture("_BaseMap") : null;
        Texture mainTex = material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
        Color baseColor = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : Color.white;
        Vector2 baseScale = material.HasProperty("_BaseMap") ? material.GetTextureScale("_BaseMap") : Vector2.one;
        Vector2 baseOffset = material.HasProperty("_BaseMap") ? material.GetTextureOffset("_BaseMap") : Vector2.zero;

        material.shader = unlit;

        if (material.HasProperty("_BaseMap") && baseMap != null)
        {
            material.SetTexture("_BaseMap", baseMap);
            material.SetTextureScale("_BaseMap", baseScale);
            material.SetTextureOffset("_BaseMap", baseOffset);
        }

        if (material.HasProperty("_MainTex") && mainTex != null)
            material.SetTexture("_MainTex", mainTex);

        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", baseColor);
        if (material.HasProperty("_Color"))
            material.SetColor("_Color", baseColor);
    }

    static void ApplyNoShadowMaterialSettings(Material material)
    {
        if (material == null)
            return;

        if (material.HasProperty("_ReceiveShadows"))
            material.SetFloat("_ReceiveShadows", 0f);

        material.EnableKeyword("_RECEIVE_SHADOWS_OFF");
        material.SetShaderPassEnabled("ShadowCaster", false);
    }

    static void ForceOpaqueSurface(Material material)
    {
        if (material == null)
            return;

        if (material.HasProperty("_Surface"))
            material.SetFloat("_Surface", 0f);

        material.SetOverrideTag("RenderType", "Opaque");
        material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.DisableKeyword("_ALPHABLEND_ON");

        if (material.HasProperty("_Blend"))
            material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_SrcBlend"))
            material.SetFloat("_SrcBlend", (float)BlendMode.One);
        if (material.HasProperty("_DstBlend"))
            material.SetFloat("_DstBlend", (float)BlendMode.Zero);
        if (material.HasProperty("_SrcBlendAlpha"))
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        if (material.HasProperty("_DstBlendAlpha"))
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.Zero);
        if (material.HasProperty("_ZWrite"))
            material.SetFloat("_ZWrite", 1f);

        if (material.HasProperty("_BaseColor"))
        {
            Color baseColor = material.GetColor("_BaseColor");
            baseColor.a = 1f;
            material.SetColor("_BaseColor", baseColor);
        }

        if (material.HasProperty("_Color"))
        {
            Color color = material.GetColor("_Color");
            color.a = 1f;
            material.SetColor("_Color", color);
        }
    }

    public static void ApplyGroundWorldRendererSettings(Renderer renderer)
    {
        if (renderer == null)
            return;

        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        Material[] materials = renderer.materials;
        for (int i = 0; i < materials.Length; i++)
            ConfigureGroundWorldMaterial(materials[i]);
        renderer.materials = materials;
    }

    /// <summary>
    /// Baked instanced quads ship with legacy UVs; flip U at runtime so ground fronts read correctly
    /// without negative instanced scale (which backface-culls the quad).
    /// </summary>
    static Mesh PrepareInstancedFrontMesh(Mesh source)
    {
        if (source == null)
            return CardMeshBuilder.CreatePrototypeInstancedQuad();

        Vector2[] uvs = source.uv;
        if (uvs == null || uvs.Length < 4)
            return source;

        // Already flipped: first corner maps to U=1 on the left vertex.
        if (Mathf.Approximately(uvs[0].x, 1f) && Mathf.Approximately(uvs[1].x, 0f))
            return source;

        var flipped = Object.Instantiate(source);
        flipped.name = source.name + "_FrontUFlipped";
        Vector2[] flippedUvs = flipped.uv;
        for (int i = 0; i < flippedUvs.Length; i++)
            flippedUvs[i] = new Vector2(1f - flippedUvs[i].x, flippedUvs[i].y);
        flipped.uv = flippedUvs;
        return flipped;
    }

    /// <summary>
    /// Detail/shelf/hand backs: mesh flipU + WorldVisualScale.x = -1 mirror the art horizontally.
    /// Shader U flip cancels that mirror. Instanced ground backs skip this — use
    /// <see cref="GetInstancedGroundBackMaterial"/> instead.
    /// </summary>
    public static void ApplyBackTextureUFlip(Material material)
    {
        if (material == null)
            return;

        if (material.HasProperty("_BaseMap"))
        {
            material.SetTextureScale("_BaseMap", BackTextureUScale);
            material.SetTextureOffset("_BaseMap", BackTextureUOffset);
        }

        if (material.HasProperty("_MainTex"))
        {
            material.SetTextureScale("_MainTex", BackTextureUScale);
            material.SetTextureOffset("_MainTex", BackTextureUOffset);
        }
    }

    static readonly Vector2 InstancedGroundBackTextureScale = new Vector2(-1f, -1f);
    static readonly Vector2 InstancedGroundBackTextureOffset = new Vector2(1f, 1f);

    static void ApplyInstancedGroundBackTextureTransform(Material material)
    {
        if (material == null)
            return;

        if (material.HasProperty("_BaseMap"))
        {
            material.SetTextureScale("_BaseMap", InstancedGroundBackTextureScale);
            material.SetTextureOffset("_BaseMap", InstancedGroundBackTextureOffset);
        }

        if (material.HasProperty("_MainTex"))
        {
            material.SetTextureScale("_MainTex", InstancedGroundBackTextureScale);
            material.SetTextureOffset("_MainTex", InstancedGroundBackTextureOffset);
        }
    }

    static void ApplyIdentityTextureTransform(Material material)
    {
        if (material == null)
            return;

        if (material.HasProperty("_BaseMap"))
        {
            material.SetTextureScale("_BaseMap", Vector2.one);
            material.SetTextureOffset("_BaseMap", Vector2.zero);
        }

        if (material.HasProperty("_MainTex"))
        {
            material.SetTextureScale("_MainTex", Vector2.one);
            material.SetTextureOffset("_MainTex", Vector2.zero);
        }
    }

    static Vector3 ComputeFlatSize(Mesh mesh)
    {
        if (mesh == null)
            return new Vector3(CardModelDimensions.Width, CardModelDimensions.Thickness, CardModelDimensions.Height);

        Vector3 meshSize = mesh.bounds.size;
        return new Vector3(meshSize.x, meshSize.z, meshSize.y);
    }
}
