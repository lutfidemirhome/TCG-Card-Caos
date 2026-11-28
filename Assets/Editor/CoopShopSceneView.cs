using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
static class CoopShopSceneView
{
    const string ShopPath = "Assets/Scenes/CoopShop.unity";
    const string MenuPath = "Assets/Scenes/MenuScene.unity";
    const string PreviousStart = "TCG.CoopShop.PreviousPlayScene";
    const string NotSet = "<unset>";

    static CoopShopSceneView()
    {
        EditorSceneManager.sceneOpened += (scene, _) =>
        {
            if (scene.path == ShopPath) QueueShopView();
        };
        EditorSceneManager.activeSceneChangedInEditMode += (_, current) =>
        {
            SetPlayStart(current);
            if (current.path == ShopPath) QueueShopView();
        };
        EditorApplication.delayCall += () =>
        {
            var scene = SceneManager.GetActiveScene();
            SetPlayStart(scene);
            if (scene.path == ShopPath && !SessionState.GetBool("TCG.CoopShop.ViewInitialized", false)) QueueShopView();
        };
        EditorApplication.quitting += RestorePlayStart;
    }

    static void QueueShopView()
    {
        EditorApplication.update -= FrameShop;
        EditorApplication.update += FrameShop;
    }

    static void FrameShop()
    {
        if (EditorApplication.isUpdating || EditorApplication.isCompiling || BuildPipeline.isBuildingPlayer) return;
        EditorApplication.update -= FrameShop;
        var scene = SceneManager.GetActiveScene();
        if (!scene.isLoaded || scene.path != ShopPath || EditorApplication.isPlayingOrWillChangePlaymode) return;
        SetPlayStart(scene);
        SessionState.SetBool("TCG.CoopShop.ViewInitialized", true);
        var view = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
        view.in2DMode = false;
        // Frame the upper galleries from inside the atrium so the ceiling is also visible.
        view.LookAt(new Vector3(2.1f, 12f, 5.5f), Quaternion.LookRotation(new Vector3(0, .18f, 1)), 7.5f, false, true);
        view.Focus();
        view.Repaint();
    }

    static void SetPlayStart(Scene scene)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer) return;
        if (scene.path != ShopPath) { RestorePlayStart(); return; }
        if (SessionState.GetString(PreviousStart, NotSet) != NotSet) return;
        SessionState.SetString(PreviousStart, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
        EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MenuPath);
    }

    static void RestorePlayStart()
    {
        var previous = SessionState.GetString(PreviousStart, NotSet);
        if (previous == NotSet) return;
        if (AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) == MenuPath)
            EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
        SessionState.EraseString(PreviousStart);
    }
}
