// World: one place to ask "what's along this line?" (collision bubbles plan, step 1). It asks Unity's physics (bodies,
// debris, the ground, everything with colliders) AND the breakable objects' cubes themselves (VoxelWorld.Raycast), and
// gives back the nearest. Once the city's buildings stop having colliders everywhere (step 2), bullets, the camera, blood
// and the rest still hit them through this. Not used by anything yet: call sites move over to it one by one.
using UnityEngine;

public struct WorldHit
{
    public Vector3 point, normal;
    public float distance;
    public Collider collider;     // what Unity's physics hit (null when it was the cubes)
    public VoxelWorld world;      // the breakable object hit (from either)
    public byte cube;             // the cube's value, when it was the cubes
    public Rigidbody rigidbody => collider != null ? collider.attachedRigidbody : null;
}

public static class World
{
    public static bool Raycast(Vector3 origin, Vector3 dir, out WorldHit hit, float maxDist = 1000f, int mask = ~0, QueryTriggerInteraction triggers = QueryTriggerInteraction.Ignore)
    {
        hit = default;
        dir = dir.normalized;
        bool any = false;
        if (Physics.Raycast(origin, dir, out RaycastHit ph, maxDist, mask, triggers))
        {
            var vh = ph.collider.GetComponent<VoxelHit>();
            hit = new WorldHit { point = ph.point, normal = ph.normal, distance = ph.distance, collider = ph.collider, world = vh != null ? vh.world : null };
            maxDist = ph.distance; any = true;
        }
        if (VoxelWorld.RaycastAll(origin, dir, maxDist, out VoxelWorld.RayHit c) && (!any || c.distance < hit.distance - 1e-4f))
        {
            hit = new WorldHit { point = c.point, normal = c.normal, distance = c.distance, world = c.world, cube = c.value };
            any = true;
        }
        return any;
    }
}
