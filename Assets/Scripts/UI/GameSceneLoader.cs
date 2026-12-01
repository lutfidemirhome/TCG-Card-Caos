using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Loads the gameplay scene behind a loading overlay and waits until cards/bootstrap are ready.
/// </summary>
public class GameSceneLoader : MonoBehaviour
{
    public const string EditorPendingSlotKey = "TCGCardCaos.PendingSaveSlot";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        _runner = null;
        _isLoading = false;
        _pendingLoadMode = GameLoadMode.NewGame;
        _pendingSlotId = null;
    }

    static GameSceneLoader _runner;
    static bool _isLoading;
    static GameLoadMode _pendingLoadMode = GameLoadMode.NewGame;
    static string _pendingSlotId;

    public static bool IsLoading => _isLoading;

    public static GameLoadMode PendingLoadMode
    {
        get
        {
            ConsumeEditorPendingIfNeeded();
            return _pendingLoadMode;
        }
    }

    public static string PendingSlotId
    {
        get
        {
            ConsumeEditorPendingIfNeeded();
            return _pendingSlotId;
        }
    }

    public static void StartNewGame()
    {
        _pendingLoadMode = GameLoadMode.NewGame;
        _pendingSlotId = null;
        LoadGame();
    }

    public static void ContinueGame()
    {
        SaveSlotMetadata latest = GameSaveManager.GetLatestValidSave();
        if (latest == null)
            return;

        _pendingLoadMode = GameLoadMode.Continue;
        _pendingSlotId = latest.slotId;
        LoadGame();
    }

    public static void LoadSaveSlot(string slotId)
    {
        if (string.IsNullOrEmpty(slotId) || !SaveFileIO.TryLoadMetadata(slotId, out _))
            return;

        _pendingLoadMode = GameLoadMode.LoadSlot;
        _pendingSlotId = slotId;
        LoadGame();
    }

    public static void ClearPendingLoad()
    {
        _pendingLoadMode = GameLoadMode.NewGame;
        _pendingSlotId = null;
    }

    public static void LoadGame()
    {
        if (_isLoading || !Application.isPlaying)
            return;

        GameSaveManager.NotifySceneLoadStarting();
        _isLoading = true;

        LoadingScreenUI loadingScreen = LoadingScreenUI.Ensure();
        if (loadingScreen != null)
            loadingScreen.Show();

        InGamePauseView pause = Object.FindAnyObjectByType<InGamePauseView>();
        if (pause != null)
            pause.Hide();

        GamePause.SetPaused(false);
        EnsureRunner().StartCoroutine(LoadGameRoutine(loadingScreen));
    }

    static void ConsumeEditorPendingIfNeeded()
    {
#if UNITY_EDITOR
        string slotId = UnityEditor.SessionState.GetString(EditorPendingSlotKey, string.Empty);
        if (string.IsNullOrEmpty(slotId))
            return;

        UnityEditor.SessionState.EraseString(EditorPendingSlotKey);
        _pendingLoadMode = GameLoadMode.LoadSlot;
        _pendingSlotId = slotId;
#endif
    }

    static GameSceneLoader EnsureRunner()
    {
        if (_runner != null)
            return _runner;

        var root = new GameObject(nameof(GameSceneLoader));
        if (Application.isPlaying)
            DontDestroyOnLoad(root);
        _runner = root.AddComponent<GameSceneLoader>();
        return _runner;
    }

    static IEnumerator LoadGameRoutine(LoadingScreenUI loadingScreen)
    {
        if (loadingScreen == null)
            loadingScreen = LoadingScreenUI.Ensure();

        if (loadingScreen != null)
            loadingScreen.Show();

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        yield return null;

        yield return GameSaveManager.PrepareForSceneLoadRoutine();
        GameAssetPrewarm.EnsureReady();
        GamePlayBootstrap.PrepareForSceneReload();
        CardInstancedRenderManager.ResetGameplayReady();

        WelcomePopupView.CaptureFromLoadedMenu();
        DemoCompleteView.CaptureFromLoadedMenu();
        TutorialHintView.CaptureFromLoadedMenu();

        ThreadPriority previousPriority = Application.backgroundLoadingPriority;
        // The four-floor shop is a foreground transition. Allow Unity more time
        // to integrate its assets while the overlay is visible.
        bool coopShop = CoopSession.InShop;
        Application.backgroundLoadingPriority = coopShop ? ThreadPriority.High : ThreadPriority.Normal;
        bool sceneLoaded = false;
        // Defer before new scene OnEnable, not only in the later sceneLoaded callback.
        CardInstancedRenderManager.BeginBulkGroundLoad();
        try
        {
            bool reloadActiveGame = GameScenes.IsActiveGameScene();
            string shopScene = coopShop ? GameScenes.CoopShop : GameScenes.Game;
            AsyncOperation loadOperation = SceneManager.LoadSceneAsync(shopScene, LoadSceneMode.Single);
            if (loadOperation == null)
            {
                Debug.LogError("GameSceneLoader: Failed to start loading " + shopScene + ".");
                if (loadingScreen != null)
                    loadingScreen.Hide();
                _isLoading = false;
                yield break;
            }

            // Reloading the scene you are already in deadlocks if activation is held at 0.9.
            if (!reloadActiveGame && !coopShop)
            {
                loadOperation.allowSceneActivation = false;
                while (loadOperation.progress < 0.9f)
                    yield return null;
            }
            loadOperation.allowSceneActivation = true;
            while (!loadOperation.isDone)
                yield return null;
            sceneLoaded = true;
        }
        finally
        {
            Application.backgroundLoadingPriority = previousPriority;
            if (!sceneLoaded)
                CardInstancedRenderManager.EndBulkGroundLoad();
        }

        while (!CardInstancedRenderManager.IsGameplayReady)
            yield return null;

        yield return null;
        if (loadingScreen != null)
            loadingScreen.Hide();
        _isLoading = false;
    }

    void OnDestroy()
    {
        if (_runner == this)
            _runner = null;
    }
}
