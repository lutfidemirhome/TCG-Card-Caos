using UnityEngine;
using UnityEngine.AI;

public static class CoopActorCollision
{
    static readonly int ActorLayer = LayerMask.NameToLayer("CoopActor");
    static readonly int PlayerLayer = LayerMask.NameToLayer("CoopPlayerBody");
    const float Radius = .3f, Height = 1.8f;
    static int ActorMask => 1 << ActorLayer;
    static int PlayerMask => 1 << PlayerLayer;
    internal static int EnvironmentMask(int mask) => CoopSession.InShop ? mask & ~(ActorMask | PlayerMask) : mask;

    internal static void ConfigurePlayer(CharacterController controller)
    {
        controller.gameObject.layer = PlayerLayer;
        controller.excludeLayers |= ActorMask;
    }

    internal static void ConfigureRemote(GameObject actor, float feet)
    {
        if (!actor.TryGetComponent<CapsuleCollider>(out var body)) body = actor.AddComponent<CapsuleCollider>();
        actor.layer = PlayerLayer;
        body.radius = Radius;
        body.height = Height;
        body.center = Vector3.up * (feet + Height * .5f);
        body.excludeLayers = ~PlayerMask;
    }

    internal static void ConfigureVisual(GameObject visual)
    {
        foreach (var body in visual.GetComponentsInChildren<Collider>(true))
        {
            if (body.isTrigger) continue;
            body.gameObject.layer = ActorLayer;
            body.excludeLayers |= ActorMask | PlayerMask;
        }
    }

    // Network samples and navigation agents can move farther than one body per tick.
    // Find the first point of contact along their movement. Actors already touching
    // may separate, and avatars on other storeys do not block one another.
    public static float TravelFraction(Vector3 from, Vector3 to, Vector3 other)
    {
        Vector2 start = new Vector2(from.x - other.x, from.z - other.z);
        Vector2 move = new Vector2(to.x - from.x, to.z - from.z);
        float speedSq = move.sqrMagnitude, towards = -Vector2.Dot(start, move);
        if (towards <= 0f || speedSq < .00000001f) return 1f;
        const float separation = 2f * Radius;
        float discriminant = towards * towards - speedSq * (start.sqrMagnitude - separation * separation);
        if (discriminant <= 0f) return 1f;
        float contact = Mathf.Max(0f, (towards - Mathf.Sqrt(discriminant)) / speedSq);
        if (contact >= 1f || Mathf.Abs(Mathf.Lerp(from.y, to.y, contact) - other.y) >= Height) return 1f;
        return contact;
    }

    internal static Vector3 EntranceOffset(ICoopRoomControls room)
    {
        if (room.LocalId == room.HostId) return Vector3.zero;
        int seat = 0;
        foreach (ulong id in room.Players)
        {
            if (id == room.HostId) continue;
            if (id == room.LocalId)
                return seat == 0 ? Vector3.left : seat == 1 ? Vector3.right : Vector3.forward;
            seat++;
        }
        return Vector3.zero;
    }

    public static bool OverlapsPlayer(Vector3 position, Vector3 other)
    {
        float dx = position.x - other.x, dz = position.z - other.z;
        return Mathf.Abs(position.y - other.y) < Height && dx * dx + dz * dz < 4f * Radius * Radius;
    }

    public static bool TryArrivalPoint(Vector3 near, out Vector3 feet)
    {
        int mask = EnvironmentMask(Physics.DefaultRaycastLayers & ~CardLayers.WorldCardMask);
        feet = near;
        if (!Physics.Raycast(near + Vector3.up * .55f, Vector3.down, out var ground, 1.2f, mask,
                QueryTriggerInteraction.Ignore) || ground.normal.y < .7f) return false;
        feet.y = ground.point.y + .025f;
        return !Physics.CheckCapsule(feet + Vector3.up * Radius, feet + Vector3.up * (Height - Radius),
            Radius, mask, QueryTriggerInteraction.Ignore);
    }

    internal static void ConfigureAgent(NavMeshAgent agent)
    {
        // Disabling steering avoidance alone still resolves overlapping agent
        // cylinders. Static wall and stair clearance comes from the baked mesh.
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
        agent.radius = 0f;
    }
}
