using System;
using UnityEngine;

public static class CoopVoiceVolume
{
    public const string PreferenceKey = "coop.voice.volume";
    public const int DefaultPercent = 125;
    public const int MaxPercent = 200;

    static int? preview;
    public static event Action Changed;

    public static int Percent => preview ?? Mathf.Clamp(PlayerPrefs.GetInt(PreferenceKey, DefaultPercent), 0, MaxPercent);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        preview = null;
        Changed = null;
    }

    public static void Preview(int percent)
    {
        percent = Mathf.Clamp(percent, 0, MaxPercent);
        if (percent == Percent) return;
        preview = percent;
        Changed?.Invoke();
    }

    public static void EndPreview()
    {
        if (!preview.HasValue) return;
        int previous = preview.Value;
        preview = null;
        if (Percent != previous) Changed?.Invoke();
    }

    public static void SetPercent(int percent)
    {
        int previous = Percent;
        percent = Mathf.Clamp(percent, 0, MaxPercent);
        preview = null;
        PlayerPrefs.SetInt(PreferenceKey, percent);
        PlayerPrefs.Save();
        if (percent != previous) Changed?.Invoke();
    }
}
