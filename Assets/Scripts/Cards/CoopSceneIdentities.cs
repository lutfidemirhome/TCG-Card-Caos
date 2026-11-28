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
    public void CopyTo(Dictionary<Transform, Guid> ids)
    {
        foreach (var entry in entries)
            if (entry.target && Guid.TryParse(entry.id, out var id)) ids.Add(entry.target, id);
    }
#if UNITY_EDITOR
    public void SetEntries(Entry[] updated) => entries = updated;
#endif
}
