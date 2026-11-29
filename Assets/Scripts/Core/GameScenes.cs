using UnityEngine.SceneManagement;

/// <summary>
/// Scene names used for menu vs gameplay flow.
/// </summary>
public static class GameScenes
{
    public const string Boot = "BootScene";
    public const string MainMenu = "MenuScene";
    public const string Game = "MainScene";
    public const string CoopShop = "CoopShop";

    public static bool IsGameScene(Scene scene) =>
        scene.IsValid() && (scene.name == Game || scene.name == CoopShop);

    public static bool IsActiveGameScene() =>
        IsGameScene(SceneManager.GetActiveScene());

    public static void ReturnToMenu()
    {
        // A single-scene load discards the entire store. Rebuilding the remaining
        // piles for each of the thousands of cards being destroyed stalls the exit.
        if (SceneManager.GetActiveScene().name == CoopShop)
        {
            CoopShopCards.Active?.CloseScene();
            CardGroundStack.ClearAll();
        }
        SceneManager.LoadScene(MainMenu);
    }
}
