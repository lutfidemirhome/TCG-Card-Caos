#if TCG_STEAMWORKS_NET && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX)
using System;
using Steamworks;
using UnityEngine;

/// <summary>
/// Steamworks.NET 2025.164.1 adapter. Owns SteamAPI lifetime; do not add a second
/// SteamManager. This file deliberately lives outside TCGCardCaos.asmdef so the core game
/// stays independent of the installed SDK. The Standalone build enables TCG_STEAMWORKS_NET.
/// See Docs/SteamSkillAchievements.md for the remaining Steamworks backend configuration.
/// </summary>
public sealed class SteamSkillAchievementsProvider : MonoBehaviour
{
    const float InitializeRetrySeconds = 30f;
    const float FailureRetrySeconds = 120f;
    const float MinimumStoreInterval = 15f;
    const float CallbackTimeout = 60f;
    static SteamSkillAchievementsProvider instance;

    readonly bool[] confirmed = new bool[SteamSkillAchievements.Count];
    readonly bool[] locallySet = new bool[SteamSkillAchievements.Count];
    Callback<UserStatsStored_t> statsStored;
    Callback<UserAchievementStored_t> achievementStored;
    SteamCoopRooms coopRooms;
    bool initialized, waitingForStore, warningShown, preferencesDirty;
    float nextAttempt, nextStoreAllowed, storeStarted, nextPreferencesFlush, nextNetworkWarning;
    int highestRows;
    bool gameCompleted, journalLoaded;
    ulong steamUser;
    string progressKey;
    string completionKey, coopKey;
    ulong coopGoals;
    void OnCoopGoals(ulong goals)
    {
        try
        {
            if (!AccountMatches()) return;
            coopGoals |= goals;
            RememberProgress();
            nextAttempt = Mathf.Max(Time.realtimeSinceStartup + 2f, nextStoreAllowed);
        }
        catch (Exception e) { WarnOnce("Steam co-op achievements will retry: " + e.Message); }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSession() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        // Unity preview never changes a developer's real Steam account.
        if (Application.isEditor || GameAudioSettings.SilentQa || !SteamSkillAchievements.IsAvailableForBuild || instance) return;
        var owner = new GameObject("Steam Skill Achievements");
        DontDestroyOnLoad(owner);
        instance = owner.AddComponent<SteamSkillAchievementsProvider>();
    }

    void Awake()
    {
        if (Application.isEditor || GameAudioSettings.SilentQa || !SteamSkillAchievements.IsAvailableForBuild)
        {
            enabled = false;
            return;
        }
        highestRows = SteamSkillAchievements.HighestCompletedRows;
        gameCompleted = SteamSkillAchievements.GameCompleted;
        SteamSkillAchievements.ProgressChanged += OnProgress;
        SteamSkillAchievements.CoopGoalsEarned += OnCoopGoals;
        SteamSkillAchievements.CompletionEarned += OnCompletion;
    }

    void OnCompletion()
    {
        try
        {
            if (initialized && !AccountMatches()) return;
            gameCompleted = true;
            RememberProgress();
            nextAttempt = Mathf.Max(Time.realtimeSinceStartup + 2f, nextStoreAllowed);
        }
        catch (Exception exception)
        {
            nextAttempt = nextStoreAllowed = Time.realtimeSinceStartup + FailureRetrySeconds;
            WarnOnce("Steam completion sync will retry: " + exception.Message);
        }
    }

    void OnProgress(int rows)
    {
        try
        {
            if (initialized && !AccountMatches()) return;
            highestRows = Mathf.Max(highestRows, rows);
            RememberProgress();
            // Batch rows completed together; a failed upload retains its retry backoff.
            nextAttempt = Mathf.Max(Time.realtimeSinceStartup + 2f, nextStoreAllowed);
        }
        catch (Exception exception)
        {
            // This handler is invoked by the gameplay/save path, which must remain independent.
            nextAttempt = nextStoreAllowed = Time.realtimeSinceStartup + FailureRetrySeconds;
            WarnOnce("Steam achievement sync will retry: " + exception.Message);
        }
    }

    void Update()
    {
        float now = Time.realtimeSinceStartup;
        if (initialized)
        {
            try { SteamAPI.RunCallbacks(); } catch (Exception e) { WarnNetwork(now, e); }
            try { coopRooms?.Tick(); } catch (Exception e) { WarnNetwork(now, e); }
        }
        try
        {
            if (!initialized)
            {
                if (now < nextAttempt) return;
                nextAttempt = now + InitializeRetrySeconds;
                TryInitialize();
                return;
            }

            if (preferencesDirty && now >= nextPreferencesFlush)
            {
                nextPreferencesFlush = now + FailureRetrySeconds;
                FlushPreferences();
            }
            if (waitingForStore)
            {
                if (now - storeStarted < CallbackTimeout) return;
                // No acknowledgement: keep every unconfirmed achievement and retry later.
                waitingForStore = false;
                nextAttempt = nextStoreAllowed = now + FailureRetrySeconds;
            }
            if (now < nextAttempt) return;
            nextAttempt = now + FailureRetrySeconds;
            PrepareAchievements();
            SyncAchievements();
        }
        catch (Exception exception)
        {
            // Steam availability must never interrupt card placement, saving, or loading.
            nextAttempt = nextStoreAllowed = now + FailureRetrySeconds;

            waitingForStore = false;
            WarnOnce("Steam achievement sync will retry: " + exception.Message);
        }
    }

    void WarnNetwork(float now, Exception error)
    {
        if (now < nextNetworkWarning) return;
        nextNetworkWarning = now + 5f;
        Debug.LogWarning("[Steam Co-op] " + error.Message);
    }

    void TryInitialize()
    {
        if (!SteamAPI.Init())
        {
            return; // Steam may start later; continue the game without it.
        }
        try
        {
            if (SteamUtils.GetAppID().m_AppId != SteamFullGameStore.FullGameAppId)
            {
                WarnOnce("Steam achievements are disabled: the running App ID is not the full game's App ID.");
                SteamAPI.Shutdown();
                initialized = false;
                enabled = false;
                return;
            }
            steamUser = SteamUser.GetSteamID().m_SteamID;
            if (steamUser == 0)
            {
                SteamAPI.Shutdown();
                initialized = false;
                return;
            }

            coopRooms = new SteamCoopRooms(new CSteamID(steamUser));
            CoopSession.SetRooms(coopRooms);
            initialized = true;
            nextAttempt = Time.realtimeSinceStartup;
        }
        catch
        {
            if (coopRooms != null) { coopRooms.Dispose(); coopRooms = null; CoopSession.SetRooms(null); }
            SteamAPI.Shutdown();
            throw;
        }
    }

    void PrepareAchievements()
    {
        statsStored ??= Callback<UserStatsStored_t>.Create(OnStatsStored);
        achievementStored ??= Callback<UserAchievementStored_t>.Create(OnAchievementStored);
        if (journalLoaded) { RememberProgress(); return; }
        // This is an earned-progress journal, NOT a claim that Steam has stored anything.
        // Keeping it per account prevents another Steam user's pending unlocks leaking across accounts.
        progressKey = "SteamSkillRows." + SteamFullGameStore.FullGameAppId + "." + steamUser;
        completionKey = "SteamShopComplete." + SteamFullGameStore.FullGameAppId + "." + steamUser;
        coopKey = "SteamCoopGoals." + SteamFullGameStore.FullGameAppId + "." + steamUser;
        if (ulong.TryParse(PlayerPrefs.GetString(coopKey, "0"), out var saved)) coopGoals |= saved;
        gameCompleted |= PlayerPrefs.GetInt(completionKey, 0) != 0;
        highestRows = Mathf.Clamp(Mathf.Max(highestRows, PlayerPrefs.GetInt(progressKey, 0)),
            0, SteamSkillAchievements.RequiredRows(SteamSkillAchievements.MilestoneCount - 1));
        journalLoaded = true;
        RememberProgress();
    }

    void SyncAchievements()
    {
        // Steam account switching requires restarting this integration, never transferring its queue.
        if (!AccountMatches()) return;
        bool haveChanges = false;
        for (int i = 0; i < SteamSkillAchievements.Count; i++)
        {
            if (confirmed[i] || ((coopGoals & (1UL << i)) == 0 && !SteamSkillAchievements.IsEarned(i, highestRows, gameCompleted))) continue;
            string id = SteamSkillAchievements.ApiName(i);
            if (!SteamUserStats.GetAchievement(id, out bool achieved))
            {
                WarnOnce("Steam achievement definitions are unavailable. Check the published API names; sync will retry.");
                continue;
            }
            // A value we set this session is only in Steam's memory until acknowledged.
            if (achieved && !locallySet[i])
            {
                confirmed[i] = true;
                continue;
            }
            if (!SteamUserStats.SetAchievement(id)) continue;
            locallySet[i] = true;
            haveChanges = true;
        }
        if (!haveChanges) return;
        float now = Time.realtimeSinceStartup;
        if (!SteamUserStats.StoreStats())
        {
            nextAttempt = nextStoreAllowed = now + FailureRetrySeconds;
            return;
        }
        waitingForStore = true;
        storeStarted = now;
        nextStoreAllowed = now + MinimumStoreInterval;
    }

    void OnStatsStored(UserStatsStored_t result)
    {
        if (result.m_nGameID != SteamFullGameStore.FullGameAppId || !AccountMatches()) return;
        waitingForStore = false;
        if (result.m_eResult != EResult.k_EResultOK)
        {
            // Keep locallySet flags: GetAchievement(true) after a failed store is not proof of upload.
            nextAttempt = nextStoreAllowed = Time.realtimeSinceStartup + FailureRetrySeconds;
            WarnOnce("Steam could not store achievements yet (" + result.m_eResult + "); sync will retry.");
            return;
        }
        // Per-achievement callbacks below identify exactly what was committed, including late replies.
        // Unacknowledged IDs remain retryable; an unrelated successful stats callback clears nothing.
        nextAttempt = Mathf.Max(Time.realtimeSinceStartup + 2f, nextStoreAllowed);
    }

    void OnAchievementStored(UserAchievementStored_t result)
    {
        if (result.m_nGameID != SteamFullGameStore.FullGameAppId || result.m_nCurProgress != 0 || result.m_nMaxProgress != 0 || !AccountMatches()) return;
        for (int i = 0; i < SteamSkillAchievements.Count; i++)
        {
            if (!string.Equals(result.m_rgchAchievementName, SteamSkillAchievements.ApiName(i), StringComparison.Ordinal)) continue;
            confirmed[i] = true;
            locallySet[i] = false;
            break;
        }
    }

    bool AccountMatches() => initialized && SteamUser.GetSteamID().m_SteamID == steamUser;

    void RememberProgress()
    {
        if (!journalLoaded) return;
        bool rowsChanged = PlayerPrefs.GetInt(progressKey, 0) < highestRows;
        bool completionChanged = gameCompleted && PlayerPrefs.GetInt(completionKey, 0) == 0;
        string bits = coopGoals.ToString(System.Globalization.CultureInfo.InvariantCulture);
        bool coopChanged = PlayerPrefs.GetString(coopKey, "0") != bits;
        if (!rowsChanged && !completionChanged && !coopChanged) return;
        if (coopChanged) PlayerPrefs.SetString(coopKey, bits);
        if (rowsChanged) PlayerPrefs.SetInt(progressKey, highestRows);
        if (completionChanged) PlayerPrefs.SetInt(completionKey, 1);
        preferencesDirty = true;
        nextPreferencesFlush = Time.realtimeSinceStartup + 15f;
    }

    void FlushPreferences()
    {
        if (!preferencesDirty) return;
        PlayerPrefs.Save();
        preferencesDirty = false;
    }

    void OnApplicationPause(bool paused) { if (paused) FlushPreferences(); }
    void OnApplicationQuit() => FlushPreferences();

    void OnDestroy()
    {
        SteamSkillAchievements.ProgressChanged -= OnProgress;
        SteamSkillAchievements.CoopGoalsEarned -= OnCoopGoals;
        SteamSkillAchievements.CompletionEarned -= OnCompletion;
        FlushPreferences();
        coopRooms?.Dispose();
        if (coopRooms != null) CoopSession.SetRooms(null);
        statsStored?.Dispose();
        achievementStored?.Dispose();
        if (initialized) SteamAPI.Shutdown();
        if (instance == this) instance = null;
    }

    void WarnOnce(string message)
    {
        if (warningShown) return;
        warningShown = true;
        Debug.LogWarning("[Steam Skills] " + message);
    }
}
#endif
