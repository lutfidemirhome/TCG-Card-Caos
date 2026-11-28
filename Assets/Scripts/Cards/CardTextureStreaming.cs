using System.Collections.Generic;
using UnityEngine;

/// <summary>Shares full-resolution streaming requests across nearby, hovered, held and inspected cards.</summary>
public static class CardTextureStreaming
{
    static readonly Dictionary<Texture2D, int> Owners = new Dictionary<Texture2D, int>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        foreach (Texture2D texture in Owners.Keys)
            if (texture != null) texture.ClearRequestedMipmapLevel();
        Owners.Clear();
    }

    public static void AcquireFullDetail(Texture2D texture)
    {
        if (texture == null || !texture.streamingMipmaps) return;
        Owners.TryGetValue(texture, out int count);
        Owners[texture] = count + 1;
        if (count == 0) texture.requestedMipmapLevel = 0;
    }

    public static void ReleaseFullDetail(Texture2D texture)
    {
        // A destroyed Unity object can still be a dictionary key until its owner releases it.
        if (ReferenceEquals(texture, null) || !Owners.TryGetValue(texture, out int count)) return;
        if (count > 1) { Owners[texture] = count - 1; return; }
        Owners.Remove(texture);
        if (texture != null) texture.ClearRequestedMipmapLevel();
    }
}

// Instanced draws have no per-card Renderer for Unity's mip estimator. Use the shop's
// existing ground and cabinet indices for both rendering paths, on a slower camera clock.
internal sealed class NearbyCardTextures
{
    const float Radius = 4f;
    const int TextureLimit = 24;
    readonly List<WorldCard> candidates = new(192);
    readonly Dictionary<Texture2D, float> scores = new(96);
    readonly List<KeyValuePair<Texture2D, float>> ranked = new(96);
    HashSet<Texture2D> requested = new(), next = new();
    float nextScan;

    internal void Refresh(Camera camera)
    {
        if (!camera || !camera.isActiveAndEnabled || !QualitySettings.streamingMipmapsActive)
        {
            if (requested.Count != 0) Clear();
            return;
        }
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + .2f;
        Vector3 eye = camera.transform.position;
        CardGroundStack.CollectNearby(eye, Radius, candidates);
        int groundCount = candidates.Count;
        CardGroundQuery.AppendNearbyShelfCards(eye, Radius, candidates);
        scores.Clear();
        for (int i = 0; i < candidates.Count; i++)
        {
            WorldCard card = candidates[i];
            if (!card || !card.isActiveAndEnabled || card.IsInHand || card.UsesPsaSlab || !card.Definition) continue;
            if (i < groundCount && card.GroundVisualShowsBack) continue;
            Vector3 position = card.transform.position;
            float distance = (position - eye).sqrMagnitude;
            if (distance > Radius * Radius) continue;
            Vector3 view = camera.WorldToViewportPoint(position);
            if (view.z <= 0f || view.x < -.04f || view.x > 1.04f || view.y < -.04f || view.y > 1.04f) continue;
            Texture2D texture = card.Definition.FrontTexture;
            if (!texture || !texture.streamingMipmaps) continue;
            // At a similar distance, give the art near the crosshair priority.
            float score = distance * (1f + Mathf.Abs(view.x - .5f) + Mathf.Abs(view.y - .5f));
            if (!scores.TryGetValue(texture, out float current) || score < current) scores[texture] = score;
        }
        ranked.Clear();
        ranked.AddRange(scores);
        ranked.Sort((a, b) => a.Value.CompareTo(b.Value));
        next.Clear();
        for (int i = 0; i < Mathf.Min(TextureLimit, ranked.Count); i++) next.Add(ranked[i].Key);
        foreach (var texture in requested)
            if (!next.Contains(texture)) CardTextureStreaming.ReleaseFullDetail(texture);
        foreach (var texture in next)
            if (!requested.Contains(texture)) CardTextureStreaming.AcquireFullDetail(texture);
        (requested, next) = (next, requested);
    }

    internal void Clear()
    {
        foreach (var texture in requested) CardTextureStreaming.ReleaseFullDetail(texture);
        requested.Clear();
        next.Clear();
        scores.Clear();
        ranked.Clear();
        candidates.Clear();
        nextScan = 0f;
    }
}
