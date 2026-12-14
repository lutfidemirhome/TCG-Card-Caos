using UnityEngine;

/// <summary>
/// Checks whether an interaction target is hidden behind glass, floors, or other blockers.
/// </summary>
public static class InteractionOcclusion
{
    const float Clearance = 0.03f;
    const float FloorThroughMargin = 0.08f;
    static RaycastHit[] Hits = new RaycastHit[32];

    static int Query(Ray ray, float distance)
    {
        CardLayers.EnsureInitialized();
        int mask = CoopActorCollision.EnvironmentMask(Physics.DefaultRaycastLayers & ~CardLayers.WorldCardMask);
        int count;
        while ((count = Physics.RaycastNonAlloc(ray, Hits, distance, mask, QueryTriggerInteraction.Ignore)) == Hits.Length)
            System.Array.Resize(ref Hits, Hits.Length * 2);
        return count;
    }

    // Some gallery tiles are single-sided meshes. Probe from the higher endpoint
    // so the same solid deck blocks both clients looking up and clients looking down.
    internal static bool CrossesCoopFloor(Vector3 from, Vector3 to)
    {
        if (Mathf.Abs(from.y - to.y) <= FloorThroughMargin) return false;
        Vector3 top = from.y > to.y ? from : to;
        Vector3 bottom = from.y > to.y ? to : from;
        Vector3 direction = (bottom - top).normalized;
        var ray = new Ray(top - direction * Clearance, direction);
        int count = Query(ray, Vector3.Distance(top, bottom) + Clearance);
        for (int i = 0; i < count; i++)
        {
            var hit = Hits[i];
            if (hit.point.y > bottom.y + FloorThroughMargin && IsCoopFloor(hit.collider))
                return true;
        }
        return false;
    }

    static bool IsCoopFloor(Collider collider)
    {
        string name = collider.name;
        return name.StartsWith("Floor_Var01", System.StringComparison.Ordinal)
            || name.StartsWith("Gallery tile ", System.StringComparison.Ordinal)
            || name.StartsWith("Deck slab ", System.StringComparison.Ordinal)
            || ShopDogArea.IsStructuralFloor(collider);
    }

    public static bool IsOccluded(Ray ray, float targetDistance, float maxDistance, bool recoverItemInsidePlant = false)
    {
        if (targetDistance >= float.MaxValue * 0.5f)
            return false;

        float probeDistance = Mathf.Min(maxDistance, targetDistance - Clearance);
        if (probeDistance <= 0f)
            return false;

        int hitCount = Query(ray, probeDistance);

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = Hits[i];
            Collider collider = hit.collider;
            if (collider == null || hit.distance > targetDistance - Clearance)
                continue;

            if (collider is CharacterController)
                continue;

            // Older saves and authored floor cards may already lie inside a newly
            // blocked plant. Allow taking those items out, while still blocking
            // targets behind the column and all shelf placement through it.
            if (recoverItemInsidePlant
                && collider.TryGetComponent(out CardSlideOffSurface plant)
                && plant.ContainsCeilingBlockedPoint(collider, ray.GetPoint(targetDistance)))
                continue;

            if (IsFloorSlab(collider) || (CoopSession.InShop && IsCoopFloor(collider)))
            {
                if (BlocksThroughFloor(hit, ray, targetDistance))
                    return true;

                continue;
            }

            if (InteractionBlocker.IsBlocker(collider))
                return true;
        }

        return CoopSession.InShop && ray.direction.y > 0f
            && CrossesCoopFloor(ray.origin, ray.GetPoint(Mathf.Min(targetDistance, maxDistance)));
    }

    static bool IsFloorSlab(Collider collider)
    {
        return collider != null && NameLooksLikeFloorSlab(collider.gameObject.name);
    }

    static bool NameLooksLikeFloorSlab(string objectName)
    {
        if (string.IsNullOrEmpty(objectName))
            return false;

        return objectName.StartsWith("Cube", System.StringComparison.OrdinalIgnoreCase)
            || objectName.StartsWith("Floor", System.StringComparison.OrdinalIgnoreCase)
            || objectName.StartsWith("Ceiling", System.StringComparison.OrdinalIgnoreCase)
            || objectName.Equals("Ground", System.StringComparison.OrdinalIgnoreCase);
    }

    static bool BlocksThroughFloor(RaycastHit hit, Ray ray, float targetDistance)
    {
        float normalY = hit.normal.y;

        if (normalY < -0.15f)
            return true;

        if (normalY > 0.15f)
        {
            Vector3 targetPoint = ray.GetPoint(targetDistance);
            return targetPoint.y < hit.point.y - FloorThroughMargin;
        }

        return true;
    }
}
