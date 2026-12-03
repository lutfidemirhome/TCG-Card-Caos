using System;
using UnityEngine;

public static class CoopAppearance
{
    public const int Characters = 4;
    const int FirstCharacter = 3; // Stable model ID of the first character shown in the wardrobe.
    public const int Outfits = 2;
    const string LegacyWardrobe = "coop.wardrobe.v1";
    const string ProfilesPreference = "coop.characters.v2";
    [Serializable] struct CharacterProfile
    {
        public int outfit;
        public string wardrobe;
    }
    [Serializable] sealed class ProfileBook
    {
        public CharacterProfile[] characters = new CharacterProfile[Characters];
    }
    static ProfileBook profiles = new ProfileBook();
    public static CoopWardrobe Wardrobe { get; private set; }
    const string Preference = "coop.appearance.v1";
    public static bool Valid(int value) => value >= 0 && value < Characters * Outfits;
    public static byte Encode(int character, int outfit) => (byte)(character * Outfits + outfit);
    public static int Character(byte value) => value / Outfits;
    public static int DisplayNumber(byte value) => (Character(value) - FirstCharacter + Characters) % Characters + 1;
    public static int Outfit(byte value) => value % Outfits;
    public static byte Selected { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Load()
    {
        byte first = Encode(FirstCharacter, 0);
        int saved = PlayerPrefs.GetInt(Preference, first);
        Selected = Valid(saved) ? (byte)saved : first;
        profiles = null;
        if (PlayerPrefs.HasKey(ProfilesPreference))
        {
            try { profiles = JsonUtility.FromJson<ProfileBook>(PlayerPrefs.GetString(ProfilesPreference)); }
            catch (ArgumentException) { /* Recover the selected character from the older preferences. */ }
        }
        int character = Character(Selected);
        if (profiles?.characters?.Length != Characters)
        {
            profiles = new ProfileBook();
            // The old save held one wardrobe, belonging to the character that wore it.
            profiles.characters[character].wardrobe = PlayerPrefs.GetString(LegacyWardrobe);
        }
        profiles.characters[character].outfit = Outfit(Selected);
        Wardrobe = SavedWardrobe(character);
    }

    public static CoopWardrobe SavedWardrobe(int character) => CoopWardrobe.Parse(profiles.characters[character].wardrobe);
    public static byte SavedAppearance(int character)
    {
        int outfit = profiles.characters[character].outfit;
        return Encode(character, (uint)outfit < Outfits ? outfit : 0);
    }

    public static void Save(byte value) => Save(value, default);

    public static void Save(byte value, CoopWardrobe wardrobe)
    {
        if (!Valid(value) || !wardrobe.Valid) return;
        profiles.characters[Character(value)].wardrobe = wardrobe.Serialize();
        Commit(value);
    }

    public static void SaveCharacters(byte value, CoopWardrobe[] wardrobes)
    {
        if (!Valid(value) || wardrobes == null || wardrobes.Length != Characters) return;
        foreach (var wardrobe in wardrobes) if (!wardrobe.Valid) return;
        for (int i = 0; i < Characters; i++) profiles.characters[i].wardrobe = wardrobes[i].Serialize();
        Commit(value);
    }

    static void Commit(byte value)
    {
        Selected = value;
        int character = Character(value);
        profiles.characters[character].outfit = Outfit(value);
        Wardrobe = SavedWardrobe(character);
        PlayerPrefs.SetString(ProfilesPreference, JsonUtility.ToJson(profiles));
        PlayerPrefs.SetInt(Preference, value);
        PlayerPrefs.DeleteKey(LegacyWardrobe);
        PlayerPrefs.Save();
    }
}
