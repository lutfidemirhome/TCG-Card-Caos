using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using S = CoopStyleSlot;

// Composes a look on the existing animator. Only selecting a different base
// character replaces the rig, so dressing never interrupts a movement or grip.
internal sealed class CoopAvatarWardrobe
{
    const string Root = "Coop/Wardrobe/";
    readonly Renderer[] originals;
    readonly bool[] initiallyEnabled;
    readonly SkinnedMeshRenderer reference;
    readonly Transform[] bones;
    readonly Dictionary<string, Transform> bonesByName = new Dictionary<string, Transform>();
    readonly Animator animator;
    readonly List<GameObject> additions = new List<GameObject>();
    readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
    readonly Material baseSkin, baseFace, baseEyes;
    readonly string gender;
    readonly int character, appearance;
    static readonly int[] hair = { 1, 4, 9, 30 }, bottom = { 4, 1, 2, 6 }, shoes = { 2, 1, 6, 7 };
    static readonly Color32[] presetHair = { new Color32(68,49,45,255), new Color32(58,44,39,255),
        new Color32(132,79,56,255), new Color32(188,138,96,255) };
    static readonly int[] tops = { 1, 11, 3, 12, 6, 11, 5, 13 };
    long hidden;
    int includedScarf;
    CoopWardrobe style;

    public CoopAvatarWardrobe(Animator rig, byte preset)
    {
        animator = rig;
        appearance = preset;
        character = CoopAppearance.Character(preset);
        gender = character % 2 == 0 ? "F" : "M";
        originals = rig.GetComponentsInChildren<Renderer>(true);
        initiallyEnabled = new bool[originals.Length];
        for (int i = 0; i < originals.Length; i++)
        {
            var r = originals[i];
            initiallyEnabled[i] = r.enabled;
            if (r is SkinnedMeshRenderer skin && r.name.Contains("_body_") && !reference) reference = skin;
            foreach (var m in r.sharedMaterials)
            {
                if (!m) continue;
                if (m.name.StartsWith("mat_base_" + gender + "_body")) baseSkin = m;
                if (m.name.StartsWith("mat_base_" + gender + "_face")) baseFace = m;
                if (r.name.Contains("_head.") && m.name.StartsWith("Eye", System.StringComparison.Ordinal)) baseEyes = m;
            }
        }
        bones = reference.bones;
        foreach (var bone in bones) if (bone) bonesByName[bone.name] = bone;
    }

    public void Apply(CoopWardrobe next)
    {
        foreach (var item in additions)
        {
            item.SetActive(false);
            Object.Destroy(item);
        }
        additions.Clear();
        style = next;
        for (int i = 0; i < originals.Length; i++) originals[i].enabled = style.Empty && initiallyEnabled[i];
        if (style.Empty) return;

        hidden = 0;
        includedScarf = 0;
        Add(gender, "Head", Choice(S.Face, character + 1), S.Skin);
        if (style.Get(S.Suit) > 0) Add(gender, "Outfit", style.Get(S.Suit), S.SuitColor);
        else
        {
            Add(gender, "Top", Choice(S.Top, tops[appearance]), S.TopColor);
            Add(gender, "Bot", Choice(S.Bottom, bottom[character]), S.BottomColor);
        }
        int shoe = Choice(S.Shoes, shoes[character]);
        if (shoe <= 7) Add("Shared", "Shoes", shoe, S.ShoeColor);
        int hat = style.Get(S.Hat);
        // The vendor's fitted hats include their own hair underneath the brim.
        if (hat > 0) Add("Shared", "Hat", hat, S.HatColor);
        else
        {
            int hairstyle = Choice(S.Hair, hair[character]);
            if (hairstyle <= 31) Add("Shared", "Hairstyle", hairstyle, S.HairColor);
        }
        Add("Shared", "Glasses", style.Get(S.Glasses), S.GlassesColor);
        int scarf = Choice(S.Scarf, includedScarf);
        if (scarf <= 3) Add("Shared", "Scarf", scarf, S.ScarfColor);
        var body = Resources.Load<CoopWardrobePart>(Root + gender + "/Body");
        foreach (var section in body.body)
            if ((hidden & (1L << section.region)) == 0)
                Skin(section.mesh, new[] { section.surface }, bones, S.Skin);
    }

    int Choice(S slot, int fallback) => style.Get(slot) == 0 ? fallback : style.Get(slot);

    void Add(string folder, string group, int value, S tint)
    {
        if (value == 0) return;
        var part = Resources.Load<CoopWardrobePart>(Root + folder + "/" + group + value);
        hidden |= part.hiddenRegions;
        if (part.includedScarf != 0) includedScarf = part.includedScarf;
        if (part.meshes != null)
            foreach (var source in part.meshes) EquipMesh(source, tint);
        if (part.objects == null) return;
        foreach (var attachment in part.objects)
        {
            var item = Object.Instantiate(attachment.prefab, animator.GetBoneTransform(attachment.targetBone), false);
            additions.Add(item);
            foreach (var r in item.GetComponentsInChildren<Renderer>(true)) Dress(r, tint);
        }
    }

    void EquipMesh(SkinnedMeshRenderer source, S tint)
    {
        var binding = source.bones;
        if (binding.Length == 0) binding = bones;
        else for (int i = 0; i < binding.Length; i++)
            if (binding[i] && bonesByName.TryGetValue(binding[i].name, out var bone)) binding[i] = bone;
            else binding[i] = i < bones.Length ? bones[i] : reference.rootBone;
        Skin(source.sharedMesh, source.sharedMaterials, binding, tint);
    }

    void Skin(Mesh mesh, Material[] surfaces, Transform[] binding, S tint)
    {
        var item = new GameObject(mesh.name);
        item.transform.SetParent(animator.transform, false);
        additions.Add(item);
        var skin = item.AddComponent<SkinnedMeshRenderer>();
        skin.sharedMesh = mesh;
        skin.bones = binding;
        skin.rootBone = reference.rootBone;
        skin.localBounds = reference.localBounds;
        skin.sharedMaterials = surfaces;
        skin.skinnedMotionVectors = false;
        Dress(skin, tint);
    }

    void Dress(Renderer renderer, S garmentTint)
    {
        renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        var surfaces = renderer.sharedMaterials;
        for (int i = 0; i < surfaces.Length; i++)
        {
            var mat = surfaces[i];
            if (!mat) continue;
            string name = mat.name;
            if (name == "glasses" || name.EndsWith("_visor")) continue;
            bool body = name.StartsWith("mat_base_" + gender + "_body");
            bool face = name.StartsWith("mat_base_" + gender + "_face");
            bool iris = name.StartsWith("mat_base_eye");
            bool isHair = name.Contains("hair") && !name.StartsWith("mat_hat");
            var slot = body || face ? S.Skin : iris ? S.Eyes : isHair ? S.HairColor : garmentTint;
            if (slot == S.Skin && !body && !face) continue;
            int choice = style.Get(slot);
            bool presetHairTint = isHair && choice == 0 && (style.Get(S.Hair) != 0 || style.Get(S.Hat) != 0);
            if (body || face) surfaces[i] = choice == 0 ? (body ? baseSkin : baseFace) :
                Resources.Load<Material>(Root + "Colors/" + gender + (body ? "body" : "face"));
            else if (iris)
                surfaces[i] = choice == 0 ? baseEyes : Resources.Load<Material>(Root + "Colors/Eye" + choice);
            else if (choice > 0 || presetHairTint)
            {
                var neutral = Resources.Load<Material>(Root + "Colors/" + name);
                if (neutral) surfaces[i] = neutral;
            }
            if ((choice > 0 || presetHairTint) && !iris)
            {
                properties.Clear();
                properties.SetColor("_BaseColor", presetHairTint ? (Color)presetHair[character] : CoopWardrobe.Swatch(slot, choice));
                renderer.SetPropertyBlock(properties, i);
            }
        }
        renderer.sharedMaterials = surfaces;
    }
}

