using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Hides the brick backing submesh on placed House_*_Wall_* meshes when MainScene loads.
/// </summary>
static class InteriorWallBackingBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AfterSceneLoad()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!GameScenes.IsGameScene(scene))
            return;

        ExteriorWallToonUtility.HideAllPlacedHouseWallBacking(useSharedMaterials: false);
    }
}
