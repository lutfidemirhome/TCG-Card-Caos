using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class CardWorldAtlasBuilder
{
    const string Folder = "Assets/Resources/Cards/WorldAtlas";
    const string GalleryFolder = "Assets/Resources/CoopShop/WorldAtlas";
    const int Size = 4096, TileWidth = 128, TileHeight = 256, Padding = 16;
    const int Columns = Size / TileWidth, PerPage = Columns * (Size / TileHeight);

    [MenuItem("TCG Card Chaos/Diagnostics/Bake Distant Card Atlases")]
    public static void Bake() => Bake(Folder, "Assets/Resources/Cards/Definitions", false);

    [MenuItem("TCG Card Chaos/Diagnostics/Bake Co-op Gallery Card Atlases")]
    public static void BakeGallery() => Bake(GalleryFolder, "Assets/CoopShop/JapaneseGallery", true);

    static void Bake(string folder, string sourceFolder, bool gallery)
    {
        if (Application.isPlaying) throw new System.InvalidOperationException("Exit Play mode before baking.");
        Directory.CreateDirectory(folder);
        var definitions = AssetDatabase.FindAssets("t:CardDefinition", new[] { sourceFolder })
            .Select(id => AssetDatabase.LoadAssetAtPath<CardDefinition>(AssetDatabase.GUIDToAssetPath(id)))
            .Where(d => d && d.FrontTexture).OrderBy(d => d.DefinitionId, System.StringComparer.Ordinal).ToArray();
        string path = folder + "/Catalog.asset";
        var catalog = AssetDatabase.LoadAssetAtPath<CardWorldAtlas>(path);
        int pageCount = (definitions.Length + PerPage - 1) / PerPage;
        var signatures = new string[gallery ? pageCount : 0];
        if (gallery)
        {
            for (int page = 0; page < pageCount; page++)
            {
                var hash = new Hash128();
                for (int i = page * PerPage; i < Mathf.Min((page + 1) * PerPage, definitions.Length); i++)
                {
                    var definition = definitions[i];
                    hash.Append(AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(definition)).ToString());
                    hash.Append(AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(definition.FrontTexture)).ToString());
                }
                signatures[page] = hash.ToString();
            }
            if (catalog && catalog.sourceSignatures != null && signatures.SequenceEqual(catalog.sourceSignatures)
                && catalog.pages.Length == pageCount && catalog.pages.All(p => p && p.mainTexture)) return;
        }
        var entries = new List<CardWorldAtlas.Entry>(definitions.Length);
        var pages = new List<Material>();
        var previousRT = RenderTexture.active;
        bool previousSRGB = GL.sRGBWrite;
        const int width = TileWidth - Padding * 2, height = TileHeight - Padding * 2;
        var rt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var readback = new Texture2D(width, height, TextureFormat.RGB24, false, false);
        rt.Create();
        try
        {
            for (int start = 0; start < definitions.Length; start += PerPage)
            {
                int page = start / PerPage;
                int count = Mathf.Min(PerPage, definitions.Length - start);
                if (gallery && catalog && catalog.sourceSignatures != null && page < catalog.sourceSignatures.Length
                    && page < catalog.pages.Length && catalog.pages[page] && catalog.pages[page].mainTexture
                    && catalog.entries.Length >= start + count && catalog.sourceSignatures[page] == signatures[page])
                {
                    pages.Add(catalog.pages[page]);
                    for (int i = 0; i < count; i++) entries.Add(catalog.entries[start + i]);
                    continue;
                }
                var pixels = new Color32[Size * Size];
                for (int i = 0; i < count; i++)
                {
                    var definition = definitions[start + i];
                    GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
                    Graphics.Blit(definition.FrontTexture, rt);
                    RenderTexture.active = rt;
                    readback.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                    var source = readback.GetPixels32();
                    int x = i % Columns * TileWidth, y = i / Columns * TileHeight;
                    // Extruded edges prevent neighboring art bleeding into ordinary world mip levels.
                    for (int ty = 0; ty < TileHeight; ty++)
                    {
                        int sy = Mathf.Clamp(ty - Padding, 0, height - 1) * width;
                        int dest = (y + ty) * Size + x;
                        for (int tx = 0; tx < TileWidth; tx++)
                            pixels[dest + tx] = source[sy + Mathf.Clamp(tx - Padding, 0, width - 1)];
                    }
                    entries.Add(new CardWorldAtlas.Entry { definitionId = definition.DefinitionId, page = page,
                        uvRect = new Vector4((width - 1f) / Size, (height - 1f) / Size, (x + Padding + .5f) / Size, (y + Padding + .5f) / Size) });
                }
                RenderTexture.active = previousRT;
                var atlas = new Texture2D(Size, Size, TextureFormat.RGB24, false, false);
                atlas.SetPixels32(pixels); atlas.Apply(false);
                string texturePath = $"{folder}/Page{page:D2}.png";
                File.WriteAllBytes(texturePath, atlas.EncodeToPNG());
                Object.DestroyImmediate(atlas);
                AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true; importer.alphaSource = TextureImporterAlphaSource.None;
                importer.mipmapEnabled = true; importer.streamingMipmaps = false;
                importer.isReadable = false; importer.maxTextureSize = Size;
                importer.wrapMode = TextureWrapMode.Clamp; importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 4; importer.textureCompression = TextureImporterCompression.CompressedHQ;
                var defaults = importer.GetDefaultPlatformTextureSettings();
                defaults.maxTextureSize = Size; defaults.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SetPlatformTextureSettings(defaults);
                var standalone = importer.GetPlatformTextureSettings("Standalone");
                standalone.maxTextureSize = Size; standalone.overridden = true;
                standalone.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SetPlatformTextureSettings(standalone);
                importer.SaveAndReimport();
                string materialPath = $"{folder}/Page{page:D2}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if (!material) { material = new Material(Shader.Find("TCG/Card Color Preserving")); AssetDatabase.CreateAsset(material, materialPath); }
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
                material.SetColor("_BaseColor", Color.white);
                material.EnableKeyword("_CARD_SINGLE_PASS"); material.EnableKeyword("_CARD_WORLD_ATLAS");
                material.enableInstancing = true; material.renderQueue = 2000;
                EditorUtility.SetDirty(material); pages.Add(material);
                File.WriteAllText("Temp/world-atlas-bake.txt", $"Page {page + 1}, cards {entries.Count}/{definitions.Length}");
            }
            if (!catalog) { catalog = ScriptableObject.CreateInstance<CardWorldAtlas>(); AssetDatabase.CreateAsset(catalog, path); }
            catalog.sourceSignatures = signatures;
            catalog.pages = pages.ToArray(); catalog.entries = entries.ToArray(); EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            File.WriteAllText("Temp/world-atlas-bake.txt", $"COMPLETE: {entries.Count} cards, {pages.Count} pages.");
            Debug.Log($"Baked distant card atlases: {entries.Count} cards, {pages.Count} pages.");
        }
        finally
        {
            RenderTexture.active = previousRT; GL.sRGBWrite = previousSRGB;
            rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(readback);
        }
    }
}


public sealed class CoopGalleryAtlasBuildCheck : UnityEditor.Build.IPreprocessBuildWithReport
{
    public int callbackOrder => 0;
    public void OnPreprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
    {
        if (!GameBuildVariant.IsDemo) CardWorldAtlasBuilder.BakeGallery();
    }
}
