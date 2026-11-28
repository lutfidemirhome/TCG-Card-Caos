using UnityEngine;
using UnityEngine.AI;

internal static class CoopActorCollision
{
    // Only actor colliders use this layer. A camera, held card or interaction
    // trigger parented to a player retains its own layer.
    static readonly int ActorLayer = LayerMask.NameToLayer("CoopActor");
    internal static int Mask => ActorLayer < 0 ? 0 : 1 << ActorLayer;
    internal static int EnvironmentMask(int mask) => CoopSession.InShop ? mask & ~Mask : mask;

    internal static void ConfigureBody(Collider body)
    {
        if (ActorLayer < 0 || body.isTrigger) return;
        body.gameObject.layer = ActorLayer;
        body.excludeLayers |= Mask;
    }

    internal static void ConfigureVisual(GameObject visual)
    {
        foreach (var body in visual.GetComponentsInChildren<Collider>(true)) ConfigureBody(body);
    }

    internal static void ConfigureAgent(NavMeshAgent agent)
    {
        // Disabling steering avoidance alone still resolves overlapping agent
        // cylinders. Static wall and stair clearance comes from the baked mesh.
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
        agent.radius = 0f;
    }
}
