using System;
using System.Globalization;
using System.Runtime.InteropServices;
using UnityEngine;

public enum CoopStyleSlot
{
    Face, Skin, Hair, HairColor, Eyes, Top, TopColor, Bottom, BottomColor,
    Shoes, ShoeColor, Suit, SuitColor, Hat, HatColor, Glasses, GlassesColor, Scarf, ScarfColor
}

// Zero in a slot means to use the selected character/preset's original choice.
// Numeric indices are saved on disk and exchanged on the Steam presence channel.
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct CoopWardrobe : IEquatable<CoopWardrobe>
{
    const int Bits = 6, Half = 10;
    public const int Slots = 19;
    ulong first, second;
    static readonly string[] keys = { "face", "skin", "hair", "hair_color", "eyes", "top", "top_color",
        "bottom", "bottom_color", "shoes", "shoe_color", "suit", "suit_color", "hat", "hat_color",
        "glasses", "glasses_color", "scarf", "scarf_color" };
    static readonly int[] last = { 4, 8, 32, 10, 6, 13, 10, 6, 10, 8, 10, 4, 10, 11, 10, 2, 10, 4, 10 };
    static readonly Color32[] skinTones = {
        new Color32(255,225,205,255), new Color32(247,202,172,255), new Color32(228,176,143,255),
        new Color32(203,148,115,255), new Color32(175,119,87,255), new Color32(143,92,68,255),
        new Color32(109,69,52,255), new Color32(78,49,40,255) };
    static readonly Color32[] colors = {
        new Color32(48,42,43,255), new Color32(105,70,55,255), new Color32(187,130,82,255),
        new Color32(238,203,141,255), new Color32(238,232,223,255), new Color32(136,146,157,255),
        new Color32(185,75,78,255), new Color32(74,110,161,255), new Color32(98,145,107,255),
        new Color32(159,109,170,255) };
    static readonly Color32[] irises = { new Color32(101,67,47,255), new Color32(68,131,126,255),
        new Color32(80,122,160,255), new Color32(120,150,83,255), new Color32(154,114,57,255), new Color32(98,104,120,255) };

    public static string Label(CoopStyleSlot slot) => "wardrobe." + keys[(int)slot];
    public static int Last(CoopStyleSlot slot) => last[(int)slot];
    public static Color Swatch(CoopStyleSlot slot, int value) => value == 0 ? Color.white :
        slot == CoopStyleSlot.Skin ? skinTones[value-1] : slot == CoopStyleSlot.Eyes ? irises[value-1] : colors[value-1];

    public int Get(CoopStyleSlot slot)
    {
        int index = (int)slot;
        return (int)(((index < Half ? first : second) >> ((index % Half) * Bits)) & 63);
    }

    public CoopWardrobe With(CoopStyleSlot slot, int value)
    {
        if ((uint)slot >= Slots || value < 0 || value > Last(slot)) return this;
        var next = this;
        int index = (int)slot, shift = index % Half * Bits;
        ulong mask = 63UL << shift;
        if (index < Half) next.first = (first & ~mask) | ((ulong)value << shift);
        else next.second = (second & ~mask) | ((ulong)value << shift);
        if ((slot == CoopStyleSlot.Top || slot == CoopStyleSlot.Bottom) && next.Get(CoopStyleSlot.Suit) != 0)
            return next.With(CoopStyleSlot.Suit, 0);
        if (slot == CoopStyleSlot.Hair && next.Get(CoopStyleSlot.Hat) != 0) return next.With(CoopStyleSlot.Hat, 0);
        return next;
    }

    public bool Empty => (first | second) == 0;
    public bool Valid
    {
        get
        {
            if ((first >> (Half * Bits)) != 0 || (second >> ((Slots - Half) * Bits)) != 0) return false;
            for (int i = 0; i < Slots; i++) if (Get((CoopStyleSlot)i) > last[i]) return false;
            return true;
        }
    }

    public bool Equals(CoopWardrobe other) => first == other.first && second == other.second;
    public override bool Equals(object obj) => obj is CoopWardrobe other && Equals(other);
    public override int GetHashCode() => first.GetHashCode() ^ second.GetHashCode();
    public string Serialize() => first.ToString("x16") + second.ToString("x16");
    public static CoopWardrobe Parse(string saved)
    {
        var value = new CoopWardrobe();
        if (saved == null || saved.Length != 32 ||
            !ulong.TryParse(saved.Substring(0,16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value.first) ||
            !ulong.TryParse(saved.Substring(16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value.second) ||
            !value.Valid) return default;
        return value;
    }
}

