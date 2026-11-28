using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CoopSceneIdentityBake
{
    [MenuItem("Tools/Co-op QA/Update authored shop identities")]
    public static void Bake()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit mode required.");
        const string path = "Assets/Scenes/MainScene.unity";
        var scene = SceneManager.GetSceneByPath(path);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            if (scene.isDirty) throw new InvalidOperationException("Save your scene edits before baking.");
            var roots = scene.GetRootGameObjects();
            var map = roots.SelectMany(r => r.GetComponentsInChildren<CoopSceneIdentities>(true)).SingleOrDefault();
            var previous = new Dictionary<Transform, Guid>();
            if (map) map.CopyTo(previous);
            var all = new HashSet<Transform>();
            foreach (var root in roots)
            {
                foreach (var slot in root.GetComponentsInChildren<CardShelfSlot>(true)) all.Add(slot.transform);
                foreach (var slot in root.GetComponentsInChildren<PsaCabinetSlot>(true)) all.Add(slot.transform);
                foreach (var pack in root.GetComponentsInChildren<WorldBoosterPack>(true)) all.Add(pack.transform);
            }
            var cards = roots.SelectMany(r => r.GetComponentsInChildren<WorldCard>(true)).ToArray();
            var groups = cards.GroupBy(c => c.TryGetComponent<PersistentId>(out var id) && Guid.TryParse(id.Value, out var guid) ? guid : Guid.Empty);
            foreach (var group in groups)
                foreach (var card in group)
                    if (group.Key == Guid.Empty || group.Count() > 1 || previous.ContainsKey(card.transform)) all.Add(card.transform);
            using var hash = SHA256.Create();
            var used = new HashSet<Guid>(previous.Values);
            var entries = all.Select(t =>
            {
                if (!previous.TryGetValue(t, out var id))
                {
                    id = CoopShopCards.LegacyObjectId(hash, t);
                    if (!used.Add(id)) { id = Guid.NewGuid(); used.Add(id); }
                }
                return new CoopSceneIdentities.Entry { target = t, id = id.ToString("N") };
            }).OrderBy(e => e.id, StringComparer.Ordinal).ToArray();
            if (map && entries.Length == previous.Count && entries.All(e => previous.ContainsKey(e.target))) return;
            if (!map)
            {
                var owner = new GameObject("Co-op shop identities");
                SceneManager.MoveGameObjectToScene(owner, scene);
                map = owner.AddComponent<CoopSceneIdentities>();
            }
            map.SetEntries(entries);
            EditorUtility.SetDirty(map);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the identity map.");
            Debug.Log($"Recorded {entries.Length} stable co-op shop identities.");
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }
}
