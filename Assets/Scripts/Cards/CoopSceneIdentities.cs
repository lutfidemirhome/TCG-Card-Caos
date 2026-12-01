using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CoopSceneIdentities : MonoBehaviour
{
    [Serializable]
    public struct Entry
    {
        public Transform target;
        public string id;
    }
    [SerializeField] Entry[] entries = Array.Empty<Entry>();
    internal int EntryCount => entries.Length;
    [SerializeField] CardDefinition[] floorCards = Array.Empty<CardDefinition>();
    readonly Dictionary<string,CardDefinition> floorById = new Dictionary<string,CardDefinition>(StringComparer.Ordinal);
    public IReadOnlyList<CardDefinition> FloorCards => floorCards;
    static CoopSceneIdentities current;
    public static CoopSceneIdentities Active => current && current.gameObject.scene == UnityEngine.SceneManagement.SceneManager.GetActiveScene() ? current : null;

    void OnEnable()
    {
        if (gameObject.scene.name == GameScenes.CoopShop) current = this;
    }
    void OnDisable()
    {
        if (current == this) current = null;
        floorById.Clear();
    }

    void OnApplicationQuit()
    {
        if (Active != this) return;
        // Card transforms and shared skills must still exist when the host captures its last save.
        CoopShopCards.Active?.CloseScene();
        CardGroundStack.ClearAll();
    }

    public bool TryGetFloorCard(string id, out CardDefinition card)
    {
        if (floorById.Count == 0)
            foreach (var definition in floorCards)
                if (definition) floorById.Add(definition.DefinitionId, definition);
        return floorById.TryGetValue(id, out card);
    }

    public void CopyTo(Dictionary<Transform, Guid> ids)
    {
        foreach (var entry in entries)
            if (entry.target && Guid.TryParse(entry.id, out var id)) ids.Add(entry.target, id);
    }
#if UNITY_EDITOR
    public void SetFloorCards(CardDefinition[] cards) { floorCards = cards; floorById.Clear(); }
    public void SetEntries(Entry[] updated) => entries = updated;
#endif
}
