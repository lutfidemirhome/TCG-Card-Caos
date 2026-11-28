using System;

/// <summary>
/// Runtime audio preferences. Settings UI will call the setters later; defaults keep music on.
/// </summary>
public static class GameAudioSettings
{
    public static bool SilentQa
    {
        get
        {
#if TCG_SILENT_QA && UNITY_STANDALONE_WIN && !UNITY_EDITOR
            return true;
#else
            return false;
#endif
        }
    }

#if TCG_SILENT_QA && UNITY_STANDALONE_WIN && !UNITY_EDITOR
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    static void SilenceTestPlayer()
    {
        ApplyMasterVolume(0f);
        UnityEngine.AudioListener.pause = true;
        UnityEngine.Debug.Log($"[Silent QA] listener volume={UnityEngine.AudioListener.volume}, paused={UnityEngine.AudioListener.pause}, Steam voice disabled");
    }
#endif

    public static void ApplyMasterVolume(float volume)
    {
        UnityEngine.AudioListener.volume = SilentQa ? 0f : volume;
    }

    public const string MusicEnabledPlayerPrefsKey = "TCGCardCaos.MusicEnabled";
    public const string MusicVolumePlayerPrefsKey = "TCGCardCaos.MusicVolume";
    public const string SfxEnabledPlayerPrefsKey = "TCGCardCaos.SfxEnabled";
    public const string SfxVolumePlayerPrefsKey = "TCGCardCaos.SfxVolume";

    public const float DefaultMusicVolume = 0.6f;
    public const float DefaultSfxVolume = 1f;

    static bool _musicEnabled = true;
    static float _musicVolume = DefaultMusicVolume;
    static bool _sfxEnabled = true;
    static float _sfxVolume = DefaultSfxVolume;
    static bool _loaded;

    public static bool MusicEnabled
    {
        get
        {
            EnsureLoaded();
            return _musicEnabled;
        }
    }

    public static float MusicVolume
    {
        get
        {
            EnsureLoaded();
            return _musicVolume;
        }
    }

    public static bool SfxEnabled
    {
        get
        {
            EnsureLoaded();
            return _sfxEnabled;
        }
    }

    public static float SfxVolume
    {
        get
        {
            EnsureLoaded();
            return _sfxVolume;
        }
    }

    public static event Action Changed;

    public static void SetMusicEnabled(bool enabled)
    {
        EnsureLoaded();
        if (_musicEnabled == enabled)
            return;

        _musicEnabled = enabled;
        Save();
        Changed?.Invoke();
    }

    public static void SetMusicVolume(float volume)
    {
        EnsureLoaded();
        volume = UnityEngine.Mathf.Clamp01(volume);
        if (UnityEngine.Mathf.Approximately(_musicVolume, volume))
            return;

        _musicVolume = volume;
        Save();
        Changed?.Invoke();
    }

    public static void SetSfxEnabled(bool enabled)
    {
        EnsureLoaded();
        if (_sfxEnabled == enabled)
            return;

        _sfxEnabled = enabled;
        Save();
        Changed?.Invoke();
    }

    public static void SetSfxVolume(float volume)
    {
        EnsureLoaded();
        volume = UnityEngine.Mathf.Clamp01(volume);
        if (UnityEngine.Mathf.Approximately(_sfxVolume, volume))
            return;

        _sfxVolume = volume;
        Save();
        Changed?.Invoke();
    }

    static void EnsureLoaded()
    {
        if (_loaded)
            return;

        _loaded = true;
        _musicEnabled = UnityEngine.PlayerPrefs.GetInt(MusicEnabledPlayerPrefsKey, 1) == 1;
        _musicVolume = UnityEngine.Mathf.Clamp01(
            UnityEngine.PlayerPrefs.GetFloat(MusicVolumePlayerPrefsKey, DefaultMusicVolume));
        _sfxEnabled = UnityEngine.PlayerPrefs.GetInt(SfxEnabledPlayerPrefsKey, 1) == 1;
        _sfxVolume = UnityEngine.Mathf.Clamp01(
            UnityEngine.PlayerPrefs.GetFloat(SfxVolumePlayerPrefsKey, DefaultSfxVolume));
    }

    static void Save()
    {
        if (SilentQa) return;
        UnityEngine.PlayerPrefs.SetInt(MusicEnabledPlayerPrefsKey, _musicEnabled ? 1 : 0);
        UnityEngine.PlayerPrefs.SetFloat(MusicVolumePlayerPrefsKey, _musicVolume);
        UnityEngine.PlayerPrefs.SetInt(SfxEnabledPlayerPrefsKey, _sfxEnabled ? 1 : 0);
        UnityEngine.PlayerPrefs.SetFloat(SfxVolumePlayerPrefsKey, _sfxVolume);
        UnityEngine.PlayerPrefs.Save();
    }
}
