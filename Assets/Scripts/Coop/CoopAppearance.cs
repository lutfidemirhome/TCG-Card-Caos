using UnityEngine;

public static class CoopAppearance
{
    public const int Characters = 4;
    public const int Outfits = 2;
    const string Preference = "coop.appearance.v1";
    public static bool Valid(int value) => value >= 0 && value < Characters * Outfits;
    public static byte Encode(int character, int outfit) => (byte)(character * Outfits + outfit);
    public static int Character(byte value) => value / Outfits;
    public static int Outfit(byte value) => value % Outfits;
    public static byte Selected { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Load()
    {
        int saved = PlayerPrefs.GetInt(Preference);
        Selected = Valid(saved) ? (byte)saved : (byte)0;
    }

    public static void Save(byte value)
    {
        if (!Valid(value)) return;
        Selected = value;
        PlayerPrefs.SetInt(Preference, value);
        PlayerPrefs.Save();
    }
}
