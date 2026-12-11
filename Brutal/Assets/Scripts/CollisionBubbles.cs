// COLLISION BUBBLES: the city's buildings have no colliders of their own (382,000 of them made physics slow). Instead,
// every physics step, before anything moves, real colliders are put on just the buildings' collision boxes round
// whatever can move: a bubble round each body (all its parts together), each loose piece, each thrown thing. A bubble
// grows with speed (it covers where the thing can get to before the next step, and more). Colliders that nothing has
// wanted for half a second go back to a pool.
// Rays: anything about to look along a line (bullets, the camera, aiming, blood, drips) first calls Ray or Area, which
// walks the cubes along it and puts colliders where it will hit; then Unity's physics answers as it always did.
// Safety net: a body part or piece found inside solid cubes (after a lag spike, a teleport) is put back out at once.
// Switch: VoxelWorld.Bubbles (CityBuildings' "collisionBubbles" sets it): off, buildings get all their colliders.
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-1000)]   // (before everything else's FixedUpdate: the colliders are there before anything moves)
public class CollisionBubbles : MonoBehaviour
{
    static CollisionBubbles inst;
    public static int Step = 1;
    const int Linger = 40;   // steps a collider stays after it's last wanted (about half a second)

    // the moving things: every rigidbody (found again now and then, and told about straight away by what makes them)
    static readonly HashSet<Rigidbody> watched = new HashSet<Rigidbody>();
    static readonly List<Rigidbody> scratch = new List<Rigidbody>();
    static readonly Dictionary<Rigidbody, float> size = new Dictionary<Rigidbody, float>();
    static readonly List<Bounds> regions = new List<Bounds>();
    static readonly List<VoxelWorld> near = new List<VoxelWorld>();
    static readonly Dictionary<HumanBody, Bounds> bodies = new Dictionary<HumanBody, Bounds>();
    float refreshT;

    public static void Ensure() { if (inst == null) inst = new GameObject("Collision bubbles").AddComponent<CollisionBubbles>(); }
    public static void Watch(Rigidbody rb) { if (rb != null) watched.Add(rb); }

    void OnDestroy()
    {
        watched.Clear(); size.Clear(); regions.Clear(); bodies.Clear();
        VoxelWorld.ClearGrid();
    }

    void FixedUpdate()
    {
        using var perf = PerfLog.Time(this, "FixedUpdate");
        Step++;
        if (VoxelWorld.Bubbly.Count == 0) return;
        // every rigidbody now and then (things made without telling us still get bubbles within a few steps)
        if (Time.time >= refreshT)
        {
            refreshT = Time.time + 0.25f;
            foreach (var rb in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None)) watched.Add(rb);
        }
        regions.Clear(); bodies.Clear();
        scratch.Clear();
        foreach (var rb in watched)
        {
            if (rb == null) { scratch.Add(rb); continue; }
            if (rb.isKinematic || !rb.gameObject.activeInHierarchy) continue;
            float speed = rb.linearVelocity.magnitude;
            // how big it is (worked out once)
            if (!size.TryGetValue(rb, out float ext))
            {
                ext = 0.2f;
                foreach (var c in rb.GetComponentsInChildren<Collider>()) if (c.attachedRigidbody == rb) ext = Mathf.Max(ext, c.bounds.extents.magnitude);
                size[rb] = ext;
            }
            var col = rb.GetComponent<Collider>();
            var hb = col != null ? HumanBody.BodyOf(col) : null;
            Vector3 c0 = rb.worldCenterOfMass;
            if (hb != null)
            {
                // a body: one bubble round all its parts (they're near each other), a little bigger (he reaches, steps, falls)
                // (speed: about three physics steps' travel, capped: zooming across the map at 100 m/s made bubbles
                // 15 m across and thousands of colliders a step; what can be hit in the next step is all that matters)
                float r = ext + 1.2f + Mathf.Min(speed * 0.04f, 4f);
                var b = new Bounds(c0, Vector3.one * (2f * r));
                if (bodies.TryGetValue(hb, out var have)) { have.Encapsulate(b); bodies[hb] = have; } else bodies[hb] = b;
            }
            else
            {
                float r = ext + (rb.IsSleeping() ? 0.4f : 1f + Mathf.Min(speed * 0.04f, 3f));
                regions.Add(new Bounds(c0, Vector3.one * (2f * r)));
            }
            SafetyNet(rb, c0);
        }
        foreach (var rb in scratch) { watched.Remove(rb); size.Remove(rb); }
        foreach (var b in bodies.Values) regions.Add(b);
        // the colliders
        foreach (var b in regions)
        {
            VoxelWorld.Near(b, near);
            foreach (var v in near) v.Want(b, Step);
        }
        foreach (var v in VoxelWorld.Bubbly) if (v != null) v.Release(Step, Linger);
    }

    // after a hit changed a building's boxes: round everything moving, its colliders now (not next step)
    public static void Again(VoxelWorld v)
    {
        foreach (var b in regions) if (b.Intersects(v.WorldBounds())) v.Want(b, Step);
    }

    // inside solid cubes: out again, the shortest way (up first)
    static void SafetyNet(Rigidbody rb, Vector3 at)
    {
        VoxelWorld.Near(new Bounds(at, Vector3.one * 0.1f), near);
        foreach (var v in near)
        {
            if (!v.SolidAtWorld(at)) continue;
            if (v.FreeNear(at, 12, out Vector3 free))
            {
                rb.position += free - at;
                if (Vector3.Dot(rb.linearVelocity, free - at) < 0f) rb.linearVelocity = Vector3.ProjectOnPlane(rb.linearVelocity, (free - at).normalized);
            }
            return;
        }
    }

    // ------------------------------------------------------------------ before a ray or an area is checked
    static readonly Vector3[] entries = new Vector3[6];
    // a ray (sphere cast: radius) about to be cast: colliders on the cubes it will meet
    public static void Ray(Vector3 origin, Vector3 dir, float dist, float radius = 0f)
    {
        if (VoxelWorld.Bubbly.Count == 0 || dist <= 0f) return;
        dir = dir.normalized;
        if (dist > 2000f) dist = 2000f;
        var b = new Bounds(origin, Vector3.zero); b.Encapsulate(origin + dir * dist); b.Expand(2f * radius + 0.1f);
        VoxelWorld.Near(b, near);
        if (near.Count == 0) return;
        float pad = radius + 0.4f;
        Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized, up = Vector3.Cross(dir, side);
        int rays = radius > 0.05f ? 5 : 1;
        for (int i = 0; i < near.Count; i++)
        {
            var v = near[i];
            for (int k = 0; k < rays; k++)
            {
                Vector3 o = origin + (k == 1 ? side : k == 2 ? -side : k == 3 ? up : k == 4 ? -up : Vector3.zero) * radius;
                int n = v.Entries(o, dir, dist, entries, entries.Length);
                for (int e = 0; e < n; e++) v.Want(new Bounds(entries[e], Vector3.one * (2f * pad)), Step);
            }
        }
    }
    // an area about to be checked (overlap tests)
    public static void Area(Vector3 centre, float radius)
    {
        if (VoxelWorld.Bubbly.Count == 0) return;
        var b = new Bounds(centre, Vector3.one * (2f * radius + 0.2f));
        VoxelWorld.Near(b, near);
        for (int i = 0; i < near.Count; i++) near[i].Want(b, Step);
    }
}
