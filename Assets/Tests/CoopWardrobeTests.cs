using System.Collections;
using System.Linq;
using System.Runtime.InteropServices;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using S = CoopStyleSlot;

public sealed class CoopWardrobeTests
{
    [Test]
    public void AllChoicesRoundTripAndInactiveOverlaysYieldToNewChoices()
    {
        Assert.That(Marshal.SizeOf<CoopWardrobe>(), Is.EqualTo(16));
        for (int i = 0; i < CoopWardrobe.Slots; i++)
        {
            var slot = (S)i;
            for (int n = 0; n <= CoopWardrobe.Last(slot); n++)
            {
                var value = new CoopWardrobe().With(slot,n);
                Assert.That(value.Get(slot), Is.EqualTo(n));
                Assert.That(value.Valid && CoopWardrobe.Parse(value.Serialize()).Equals(value), Is.True);
            }
        }
        var peer = new CoopWardrobe().With(S.Skin,6).With(S.Glasses,2).With(S.ScarfColor,9);
        var packet = Marshal.AllocHGlobal(Marshal.SizeOf<CoopWardrobe>());
        try
        {
            Marshal.StructureToPtr(peer,packet,false);
            Assert.That(Marshal.PtrToStructure<CoopWardrobe>(packet), Is.EqualTo(peer));
        }
        finally { Marshal.FreeHGlobal(packet); }
        Assert.That(CoopWardrobe.Parse("ffffffffffffffffffffffffffffffff").Empty, Is.True);
        Assert.That(CoopWardrobe.Parse("").Empty, Is.True);
        var set = new CoopWardrobe().With(S.Bottom,5).With(S.Top,3).With(S.Suit,4);
        Assert.That(set.With(S.Bottom,6).Get(S.Suit), Is.Zero);
        Assert.That(set.With(S.Suit,0).Get(S.Top), Is.EqualTo(3));
        Assert.That(set.With(S.Hat,5).With(S.Hair,2).Get(S.Hat), Is.Zero);
    }

    [Test]
    public void CatalogContainsEverySelectableMeshAttachmentAndMaterial()
    {
        foreach (string gender in new[] { "F", "M" })
        {
            var body = Resources.Load<CoopWardrobePart>("Coop/Wardrobe/"+gender+"/Body");
            Assert.That(body.body.Length, Is.EqualTo(12));
            foreach (var section in body.body) Assert.That(section.mesh && section.surface, Is.True);
            Check(gender,"Head",4); Check(gender,"Top",13); Check(gender,"Bot",6); Check(gender,"Outfit",4);
        }
        Check("Shared","Hairstyle",31); Check("Shared","Shoes",7); Check("Shared","Hat",11);
        Check("Shared","Glasses",2); Check("Shared","Scarf",3);
    }

    static void Check(string folder, string category, int count)
    {
        for (int n = 1; n <= count; n++)
        {
            string path = "Coop/Wardrobe/"+folder+"/"+category+n;
            var p = Resources.Load<CoopWardrobePart>(path);
            Assert.That(p, Is.Not.Null, path);
            var skins = p.meshes;
            int parts = 0;
            if (skins != null) foreach (var skin in skins)
            {
                Assert.That(skin && skin.sharedMesh, Is.True, path);
                CheckSurface(skin,path);
                parts++;
            }
            if (p.objects != null) foreach (var a in p.objects)
            {
                Assert.That(a.prefab, Is.Not.Null, path);
                var renderers = a.prefab.GetComponentsInChildren<Renderer>(true);
                Assert.That(renderers.Length, Is.Positive, path);
                foreach (var r in renderers) CheckSurface(r,path);
                parts++;
            }
            Assert.That(parts, Is.Positive, path);
        }
    }

    static void CheckSurface(Renderer r, string path)
    {
        Assert.That(r.sharedMaterials.Length, Is.Positive, path);
        foreach (var m in r.sharedMaterials)
            Assert.That(m && m.shader && m.shader.name == "Universal Render Pipeline/Simple Lit", Is.True, path + " / " + m);
    }

    [UnityTest]
    public IEnumerator FourCharactersHaveDistinctFacesSkinHairEyesAndShoesWhenChangingClothes()
    {
        var heads = new System.Collections.Generic.HashSet<Mesh>();
        var skins = new System.Collections.Generic.HashSet<Material>();
        var haircuts = new System.Collections.Generic.HashSet<string>();
        var eyes = new System.Collections.Generic.HashSet<Material>();
        var shoes = new System.Collections.Generic.HashSet<Mesh>();
        var actor = new GameObject("Character roster");
        var view = actor.AddComponent<CoopAvatarView>();
        Mesh MeshOf(Renderer r) => r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>().sharedMesh;
        (Mesh head, Material skin, string hair, Material iris, Mesh shoe) Look()
        {
            var visible = view.Model.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            var head = visible.Single(r => r.sharedMaterials.Any(m => m.name.Contains("_face_")));
            var hair = visible.Where(r => r.sharedMaterials.Any(m => m.name.StartsWith("mat_hair")))
                .Select(r => MeshOf(r).name).OrderBy(n => n);
            var skin = visible.SelectMany(r => r.sharedMaterials).First(m => m.name.Contains("_body_"));
            var iris = head.sharedMaterials.Single(m => m.name.StartsWith("Eye"));
            var shoe = visible.First(r => r.sharedMaterials.Any(m => m.name.StartsWith("mat_shoes")));
            return (MeshOf(head), skin, string.Join("/",hair), iris, MeshOf(shoe));
        }
        try
        {
            for (int i = 0; i < CoopAppearance.Characters; i++)
            {
                var id = CoopAppearance.Encode(i,0);
                view.Configure(id);
                var initial = Look();
                Assert.That(heads.Add(initial.head) && skins.Add(initial.skin) && eyes.Add(initial.iris)
                    && initial.hair.Length > 0 && haircuts.Add(initial.hair) && shoes.Add(initial.shoe), Is.True, "Character " + (i+1));
                view.Configure(id, wardrobe: new CoopWardrobe().With(S.Top, 2));
                Assert.That(Look(), Is.EqualTo(initial), "Changing the jacket must preserve the character.");
            }
            yield return null;
        }
        finally { Object.Destroy(actor); }
    }

    [UnityTest]
    public IEnumerator FourDistinctPeersKeepTheirRigGripAndSkinBindingsAcrossChanges()
    {
        var group = new GameObject("Wardrobe peers");
        try
        {
            for (int i = 0; i < 4; i++)
            {
                var peer = new GameObject("Peer "+i);
                peer.transform.SetParent(group.transform);
                peer.transform.localPosition = Vector3.right * i * 2;
                var avatar = peer.AddComponent<CoopAvatarView>();
                byte preset = CoopAppearance.Encode(i,i%2);
                avatar.Configure(preset);
                var rig = avatar.Model;
                var grip = avatar.Grip;
                var style = new CoopWardrobe().With(S.Skin,i+1).With(S.Hair, 9+i).With(S.Eyes,i+1)
                    .With(S.Shoes,i+1).With(S.Glasses,2).With(S.Scarf,1+i%3).With(S.Suit,i+1);
                avatar.Configure(preset, wardrobe: CoopWardrobe.Parse(style.Serialize()));
                Assert.That(avatar.Model, Is.SameAs(rig));
                Assert.That(avatar.Grip, Is.SameAs(grip));
                var meshes = rig.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled).ToArray();
                Assert.That(meshes.Any(r => r.name.ToLowerInvariant().Contains("outfit") || r.sharedMaterials.Any(m => m.name.Contains("outfit"))), Is.True);
                foreach (var r in meshes)
                {
                    Assert.That(r.bones.Length, Is.EqualTo(r.sharedMesh.bindposeCount), r.name);
                    Assert.That(r.bones.All(b => b && b.IsChildOf(rig.transform)), Is.True,r.name);
                }
                var skin = meshes.First(r => r.sharedMaterials.Any(m => m.name.EndsWith("body") || m.name.EndsWith("face")));
                var block = new MaterialPropertyBlock();
                int surface = System.Array.FindIndex(skin.sharedMaterials,m=>m.name.EndsWith("body") || m.name.EndsWith("face"));
                skin.GetPropertyBlock(block,surface);
                Assert.That((Color32)block.GetColor("_BaseColor"), Is.EqualTo((Color32)CoopWardrobe.Swatch(S.Skin,i+1)));
                avatar.Configure(preset, wardrobe: style);
                Assert.That(rig.GetComponentsInChildren<SkinnedMeshRenderer>().Count(r => r.enabled), Is.EqualTo(meshes.Length));
                avatar.Configure(preset);
                Assert.That(avatar.Wardrobe.Empty, Is.True);
                Assert.That(rig.GetComponentsInChildren<SkinnedMeshRenderer>().Count(r => r.enabled), Is.Positive);
            }
            yield return null;
        }
        finally { Object.Destroy(group); }
    }
}

