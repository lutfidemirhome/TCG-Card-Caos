#if UNITY_EDITOR_WIN
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
static class MainSceneTextureTeardown
{
    const string RestoreKey = "TCG.MainScene.RestoreThreadedTextureCreation";
    const string EditValueKey = "TCG.MainScene.ThreadedTextureCreationBeforePlay";

    static MainSceneTextureTeardown()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
        {
            var scene = SceneManager.GetActiveScene();
            if ((!GameScenes.IsGameScene(scene) && scene.name != GameScenes.MainMenu && scene.name != GameScenes.Boot)
                || SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11
                || !Application.unityVersion.StartsWith("6000.6.", StringComparison.Ordinal)) return;
            SessionState.SetBool(EditValueKey, Texture.allowThreadedTextureCreation);
            SessionState.SetBool(RestoreKey, true);
            // The editor can unload the edit scene's textures before the first Play frame.
            Texture.allowThreadedTextureCreation = false;
        }
        else if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(RestoreKey, false))
            EditorApplication.update += RestoreInEditMode;
    }

    static void RestoreInEditMode()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        EditorApplication.update -= RestoreInEditMode;
        Texture.allowThreadedTextureCreation = SessionState.GetBool(EditValueKey, true);
        SessionState.EraseBool(RestoreKey);
        SessionState.EraseBool(EditValueKey);
    }
}
#endif
