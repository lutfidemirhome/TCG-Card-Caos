#if UNITY_EDITOR
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public class CoopCabinetVisualTests
{
    GameObject root;
    Camera camera;
    RenderTexture target;
    Texture2D pixels;
    bool wasInShop;

    [SetUp]
    public void SetUp()
    {
        wasInShop = CoopSession.InShop;
        typeof(CoopSession).GetProperty(nameof(CoopSession.InShop)).SetValue(null, true);
        root = new GameObject("Co-op cabinet render fixture");
        root.transform.position = new Vector3(1000, 1000, 1000);
        camera = new GameObject("Fixture camera").AddComponent<Camera>();
        camera.transform.SetParent(root.transform, false);
        camera.transform.localPosition = Vector3.back * 3;
        camera.enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.nearClipPlane = .1f;
        camera.farClipPlane = 8;
        camera.allowHDR = false;
        camera.allowMSAA = false;
        target = new RenderTexture(384, 192, 24, RenderTextureFormat.ARGB32);
        camera.targetTexture = target;
        pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
    }

    [TearDown]
    public void TearDown()
    {
        typeof(CoopSession).GetProperty(nameof(CoopSession.InShop)).SetValue(null, wasInShop);
        camera.targetTexture = null;
        Object.DestroyImmediate(root);
        Object.DestroyImmediate(pixels);
        Object.DestroyImmediate(target);
    }

    Color32[] Render()
    {
        camera.Render();
        var previous = RenderTexture.active;
        try
        {
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            pixels.Apply();
            return pixels.GetPixels32();
        }
        finally { RenderTexture.active = previous; }
    }

    GameObject Shape(PrimitiveType type, Transform parent, string name, Vector3 scale)
    {
        var obj = GameObject.CreatePrimitive(type);
        obj.name = name;
        obj.transform.SetParent(parent, false);
        obj.transform.localScale = scale;
        return obj;
    }

    [TestCase(false)]
    [TestCase(true)]
    public void GuideDrawsOnlyTheCabinetContourThroughAWall(bool psa)
    {
        var cabinet = new GameObject("Cabinet");
        cabinet.transform.SetParent(root.transform, false);
        Shape(PrimitiveType.Cube, cabinet.transform, psa ? "Table_Visual" : "Shelf_kicg9f", Vector3.one);
        var wall = Shape(PrimitiveType.Cube, root.transform, "Opaque wall", new Vector3(5, 3, .2f));
        wall.transform.localPosition = Vector3.back;
        var blocked = Render();
        SkillMarker marker = psa ? SkillMarker.ForPsaCabinet(cabinet.AddComponent<PsaCabinet>()) :
            SkillMarker.ForShelf(cabinet.AddComponent<CardShelf>());
        var marked = Render();
        Assert.That(marked.Where((p, i) => !p.Equals(blocked[i])).Count(), Is.GreaterThan(12));
        int center = target.width * (target.height / 2) + target.width / 2;
        Assert.That(marked[center], Is.EqualTo(blocked[center]), "Wall remains visible inside the outline");
        marker.gameObject.SetActive(false);
        Assert.That(Render(), Is.EqualTo(blocked));
    }

    [TestCase(30)]
    [TestCase(50)]
    [TestCase(100)]
    public void GreenFramePreservesTheSignArtwork(int count)
    {
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ModernSupermarket/Prefabs/Furniture/Sign_04h2fw.prefab");
        var sign = Object.Instantiate(prefab, root.transform);
        sign.transform.localPosition = Vector3.zero;
        sign.transform.localRotation = Quaternion.Euler(0, 180, 0);
        sign.transform.localScale = Vector3.one * 2;
        var source = sign.GetComponent<MeshRenderer>();
        var category = UnityEditor.AssetDatabase.FindAssets("t:CardShelfCategoryDefinition")
            .Select(id => UnityEditor.AssetDatabase.LoadAssetAtPath<CardShelfCategoryDefinition>(UnityEditor.AssetDatabase.GUIDToAssetPath(id)))
            .First(c => c && c.SlotsPerRow == count / 10 && c.SignMaterial && c.SignMaterial.mainTexture);
        source.sharedMaterial = category.SignMaterial;
        var original = Render();
        int artworkColors = original.Where((p, i) => i / target.width >= 82 && i / target.width < 110 &&
            i % target.width >= 115 && i % target.width < 269).Distinct().Count();
        Assert.That(artworkColors, Is.GreaterThan(6), "Category artwork is visible to the camera");
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        var overlay = typeof(CabinetSignCompleteOverlay);
        var texture = (Texture2D)overlay.GetMethod("TextureForSlotsPerRow", flags).Invoke(null, new object[] { category.SlotsPerRow });
        overlay.GetMethod("CreateOverlay", flags).Invoke(null, new object[] { sign.transform, texture });
        var complete = Render();
        int changed = complete.Where((p, i) => !p.Equals(original[i]) && p.g > p.r && p.g > p.b).Count();
        Assert.That(changed, Is.GreaterThan(20), "Green frame was drawn");
        for (int y = 82; y < 110; y++)
            for (int x = 115; x < 269; x++)
                Assert.That(complete[y * target.width + x], Is.EqualTo(original[y * target.width + x]), "Sign face under the frame");
    }
}
#endif
