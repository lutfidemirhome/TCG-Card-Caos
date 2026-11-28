using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// PSA slab art under Resources/Cards/PsaCard/ (English) and
/// Resources/Cards/PsaCard/Japanese/ (Japanese). Cabinet slots 7–10.
/// </summary>
public static class PsaArtLibrary
{
    public static readonly int[] CabinetSlotNumbers = { 7, 8, 9, 10 };
    public const int CabinetSlotCount = 4;
    public const int MinCabinetSlotNumber = 7;
    public const int MaxCabinetSlotNumber = 10;
    public const int MaxVariantsPerSlot = 64;
    public const string SlabTextureFileName = "card_diffuseMAT";
    public const string PreviewTextureSuffix = "_Preview";
    const string ModelResourcePath = "Cards/PsaCard/plastic_card_holder";

    static GameObject _modelPrefab;
    static Material _sharedSlabTemplate;

    public static bool IsCabinetSlotNumber(int slotNumber) =>
        slotNumber >= MinCabinetSlotNumber && slotNumber <= MaxCabinetSlotNumber;

    public static int ClampCabinetSlotNumber(int slotNumber)
    {
        if (!IsCabinetSlotNumber(slotNumber))
            return MinCabinetSlotNumber;
        return slotNumber;
    }

    public static int SlotNumberToCabinetIndex(int slotNumber) => slotNumber - MinCabinetSlotNumber;

    public static string GetSlotFolderName(int slotNumber) => $"psa_{ClampCabinetSlotNumber(slotNumber)}";

    public static string GetVariantFolderName(int slotNumber, int variantIndex) =>
        $"{GetSlotFolderName(slotNumber)}_{Mathf.Max(1, variantIndex)}";

    public static string GetVariantResourceFolder(int slotNumber, int variantIndex) =>
        GetVariantResourceFolder(slotNumber, variantIndex, PsaCardSet.English);

    public static string GetVariantResourceFolder(int slotNumber, int variantIndex, PsaCardSet cardSet)
    {
        string slotFolder = GetSlotFolderName(slotNumber);
        string variantFolder = GetVariantFolderName(slotNumber, variantIndex);
        if (cardSet == PsaCardSet.Japanese)
            return $"Cards/PsaCard/Japanese/{slotFolder}/{variantFolder}";

        return $"Cards/PsaCard/{slotFolder}/{variantFolder}";
    }

    public static GameObject LoadModelPrefab()
    {
        if (_modelPrefab == null)
            _modelPrefab = Resources.Load<GameObject>(ModelResourcePath);

        return _modelPrefab;
    }

    public static Texture2D GetSlabTexture(int slotNumber, int variantIndex)
    {
        return GetSlabTexture(slotNumber, variantIndex, PsaCardSet.English, allowFallback: true);
    }

    public static Texture2D GetSlabTexture(int slotNumber, int variantIndex, PsaCardSet cardSet)
    {
        return GetSlabTexture(slotNumber, variantIndex, cardSet, allowFallback: true);
    }

    public static Texture2D GetSlabTexture(int slotNumber, int variantIndex, bool allowFallback)
    {
        return GetSlabTexture(slotNumber, variantIndex, PsaCardSet.English, allowFallback);
    }

    public static Texture2D GetSlabTexture(int slotNumber, int variantIndex, PsaCardSet cardSet, bool allowFallback)
    {
        slotNumber = ClampCabinetSlotNumber(slotNumber);
        variantIndex = Mathf.Max(1, variantIndex);

        string uniqueName = GetVariantFolderName(slotNumber, variantIndex) + "_slab";
        Texture2D texture = Resources.Load<Texture2D>(
            GetVariantResourceFolder(slotNumber, variantIndex, cardSet) + "/" + uniqueName);
        if (texture == null)
            texture = LoadNamedTextureInVariantFolder(slotNumber, variantIndex, uniqueName, cardSet);
        if (texture == null)
            texture = LoadNamedTextureInVariantFolder(slotNumber, variantIndex, SlabTextureFileName, cardSet);
        if (texture == null && allowFallback && variantIndex != 1)
            texture = GetSlabTexture(slotNumber, 1, cardSet, allowFallback: false);
        return texture;
    }

    /// <summary>UI inspect preview — upright PNG per variant, like Pack0N_Preview.</summary>
    public static Texture2D GetVariantPreview(int slotNumber, int variantIndex)
    {
        return GetVariantPreview(slotNumber, variantIndex, PsaCardSet.English);
    }

    public static Texture2D GetVariantPreview(int slotNumber, int variantIndex, PsaCardSet cardSet)
    {
        slotNumber = ClampCabinetSlotNumber(slotNumber);
        variantIndex = Mathf.Max(1, variantIndex);

        string previewName = GetVariantFolderName(slotNumber, variantIndex) + PreviewTextureSuffix;
        Texture2D preview = LoadNamedTextureInVariantFolder(slotNumber, variantIndex, previewName, cardSet);
        if (preview == null && variantIndex != 1)
            preview = GetVariantPreview(slotNumber, 1, cardSet);
        return preview;
    }

    /// <summary>
    /// Folder-scoped load. Every variant file is named card_diffuseMAT; a global
    /// Resources.Load by that name can return psa_10 after the new imports.
    /// </summary>
    static Texture2D LoadNamedTextureInVariantFolder(
        int slotNumber,
        int variantIndex,
        string textureName,
        PsaCardSet cardSet = PsaCardSet.English)
    {
        string folder = GetVariantResourceFolder(slotNumber, variantIndex, cardSet);
        Texture2D[] textures = Resources.LoadAll<Texture2D>(folder);
        if (textures != null)
        {
            for (int i = 0; i < textures.Length; i++)
            {
                Texture2D texture = textures[i];
                if (texture != null && string.Equals(texture.name, textureName, StringComparison.Ordinal))
                    return texture;
            }
        }

        return Resources.Load<Texture2D>(folder + "/" + textureName);
    }

    public static bool HasVariant(int slotNumber, int variantIndex)
    {
        return HasVariant(slotNumber, variantIndex, PsaCardSet.English);
    }

    public static bool HasVariant(int slotNumber, int variantIndex, PsaCardSet cardSet)
    {
        return GetSlabTexture(slotNumber, variantIndex, cardSet, allowFallback: false) != null;
    }

    public static int CountVariantsInSlot(int slotNumber)
    {
        return CountVariantsInSlot(slotNumber, PsaCardSet.English);
    }

    public static int CountVariantsInSlot(int slotNumber, PsaCardSet cardSet)
    {
        slotNumber = ClampCabinetSlotNumber(slotNumber);
        int count = 0;
        for (int variantIndex = 1; variantIndex <= MaxVariantsPerSlot; variantIndex++)
        {
            if (!HasVariant(slotNumber, variantIndex, cardSet))
                break;

            count = variantIndex;
        }

        return Mathf.Max(1, count);
    }

    /// <summary>English graded PSA cards (Mix All + HUD denominator). Japanese is separate.</summary>
    public static int CountAllVariants()
    {
        int total = 0;
        for (int i = 0; i < CabinetSlotNumbers.Length; i++)
            total += CountVariantsInSlot(CabinetSlotNumbers[i], PsaCardSet.English);

        return total;
    }

    public static int CountJapaneseVariants()
    {
        int total = 0;
        for (int i = 0; i < CabinetSlotNumbers.Length; i++)
            total += CountVariantsInSlot(CabinetSlotNumbers[i], PsaCardSet.Japanese);

        return total;
    }

    public static Material CreateSlabMaterial(int slotNumber, int variantIndex)
    {
        return CreateSlabMaterial(slotNumber, variantIndex, PsaCardSet.English);
    }

    public static Material CreateSlabMaterial(int slotNumber, int variantIndex, PsaCardSet cardSet)
    {
        Material template = GetSharedSlabTemplate();
        var material = new Material(template);
        ApplyCardTexture(material, GetSlabTexture(slotNumber, variantIndex, cardSet));
        CardArtLibrary.ConfigureHandDetailMaterial(material);
        return material;
    }

    public static void ApplySlabMaterials(Transform modelRoot, int slotNumber, int variantIndex)
    {
        ApplySlabMaterials(modelRoot, slotNumber, variantIndex, PsaCardSet.English);
    }

    public static void ApplySlabMaterials(Transform modelRoot, int slotNumber, int variantIndex, PsaCardSet cardSet,
        List<Material> ownedMaterials = null)
    {
        if (modelRoot == null)
            return;

        Texture2D texture = GetSlabTexture(slotNumber, variantIndex, cardSet);

        Renderer[] renderers = modelRoot.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || IsOutlineObject(renderer.gameObject))
                continue;

            Material[] source = renderer.sharedMaterials;
            if (source == null || source.Length == 0)
                continue;

            var materials = new Material[source.Length];
            for (int m = 0; m < source.Length; m++)
            {
                Material sourceMaterial = source[m];
                if (sourceMaterial == null)
                    continue;

                if (IsCardDiffuseMaterial(sourceMaterial))
                {
                    materials[m] = new Material(sourceMaterial);
                    // Only these copies belong to this visual. Other slots still use prefab assets.
                    ownedMaterials?.Add(materials[m]);
                    ApplyCardTexture(materials[m], texture);
                    CardArtLibrary.ConfigureHandDetailMaterial(materials[m]);
                }
                else
                {
                    materials[m] = sourceMaterial;
                }
            }

            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }

    static void ApplyCardTexture(Material material, Texture2D texture)
    {
        if (material == null || texture == null)
            return;

        CardArtLibrary.SharpenGroundItemTexture(texture);
        if (material.HasProperty("_BaseMap"))
            material.SetTexture("_BaseMap", texture);
        if (material.HasProperty("_MainTex"))
            material.SetTexture("_MainTex", texture);
    }

    static bool IsCardDiffuseMaterial(Material material)
    {
        string materialName = material.name;
        return materialName.IndexOf("Card", StringComparison.OrdinalIgnoreCase) >= 0
            || materialName.IndexOf("Diffuse", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static Material GetSharedSlabTemplate()
    {
        if (_sharedSlabTemplate != null)
            return _sharedSlabTemplate;

        CardArtLibrary.EnsureLoaded();
        _sharedSlabTemplate = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        _sharedSlabTemplate.name = "PsaSlabTemplate";
        return _sharedSlabTemplate;
    }

    static bool IsOutlineObject(GameObject gameObject)
    {
        if (gameObject == null)
            return false;

        string objectName = gameObject.name;
        return objectName == "InteractionOutline" || objectName == "HandSelectionOutline";
    }
}
