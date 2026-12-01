using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

// Normal cabinet slots carry editor placement guides in their prefabs.
// Strip those child meshes from the built shop while keeping the actual seats.
public sealed class CoopShopBuildPreviews : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null || scene.path != "Assets/Scenes/CoopShop.unity") return;

        int removed = 0;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var slot in root.GetComponentsInChildren<CardShelfSlot>(true))
            {
                var preview = slot.transform.Find(CardShelfSlot.PreviewObjectName);
                if (!preview) continue;
                Object.DestroyImmediate(preview.gameObject);
                removed++;
            }
        }
        Debug.Log($"Co-op shop build removed {removed} editor-only slot previews.");
    }
}
