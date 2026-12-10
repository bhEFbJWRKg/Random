// COLLISION BUBBLES, 2D (overwhelmed 4: ported from Arena's CollisionBubbles.cs). The world's ground has no colliders
// of its own: only its pixels. Every physics step, before anything moves, real colliders are put on just the chunks of
// ground round whatever can move: a bubble round each physics body (the stickman's parts, gibs, loose chunks, entrails).
// A bubble grows with speed (it covers where the thing can get to in the next few steps, and more). Chunks no bubble has
// wanted for half a second lose their colliders again.
// Rays: anything about to look along a line or at a spot (bullets, blood, the feet feeling for the ground, spawning)
// first calls Ray or Area, which gives the chunks it will cross their colliders; then Unity's physics answers as it
// always did.
// Arena did this per collision box of its buildings; here it's per chunk (a chunk's colliders are built in one go, and
// a chunk is small: 64 pixels, about 1.3 m).
// Switch: "collisionBubbles" in glow.json (off: every loaded chunk has its colliders, as before). Made by the GLOW
// engine. You don't add this anywhere.
// OFF BY DEFAULT, measured (GLOW bench, in the editor, two runs each, 2026-12-09): crossing the land ran 36 and 35 fps
// with it off, 25 and 34 with it on, with more frames over 50 ms (158 and 36 against 8 and 6); the blasts part was the
// same either way (57 to 58). The ground's colliders only cost about 0.6 ms of physics a frame here (Arena had 382,000
// building colliders; this world has a few hundred chunks), and a chunk built when a bubble reaches it is a small
// hitch. Worth trying again when the world holds far more at once (a zoomed-out camera, many bodies, big rubble).
// Dropped boxes landed the same with it on and off (one small fast box fell through a crater floor in both).
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-1000)]   // (before everything else's FixedUpdate: the colliders are there before anything moves)
public class CollisionBubbles : MonoBehaviour
{
    static CollisionBubbles inst;
    public static int Step = 1;
    const int Linger = 25;   // steps a chunk keeps its colliders after it's last wanted (half a second at 50 a second)
    public static bool On => Tune.D.collisionBubbles;

    // the moving things: every physics body that isn't the ground (found again four times a second)
    static readonly HashSet<Rigidbody2D> watched = new HashSet<Rigidbody2D>();
    static readonly List<Rigidbody2D> gone = new List<Rigidbody2D>();
    static readonly Dictionary<Rigidbody2D, float> size = new Dictionary<Rigidbody2D, float>();
    static readonly List<Collider2D> cols = new List<Collider2D>();
    float refreshT;

    public static void Ensure() { if (inst == null) { inst = new GameObject("Collision bubbles").AddComponent<CollisionBubbles>(); DontDestroyOnLoad(inst.gameObject); } }
    public static void Watch(Rigidbody2D rb) { if (rb != null) watched.Add(rb); }

    void OnDestroy() { watched.Clear(); size.Clear(); }

    void FixedUpdate()
    {
        using var perf = PerfLog.Time(this, "FixedUpdate");
        Step++;
        World w = World.Instance;
        if (w == null || !w.Ready || !On) return;
        if (Time.time >= refreshT)
        {
            refreshT = Time.time + 0.25f;
            foreach (var rb in FindObjectsByType<Rigidbody2D>()) if (rb.bodyType != RigidbodyType2D.Static) watched.Add(rb);
        }
        float upm = w.UnitsPerMetre, ahead = 3f * Time.fixedDeltaTime;
        gone.Clear();
        foreach (var rb in watched)
        {
            if (rb == null) { gone.Add(rb); continue; }
            if (rb.bodyType != RigidbodyType2D.Dynamic || !rb.simulated || !rb.gameObject.activeInHierarchy) continue;
            // how big it is (worked out once)
            if (!size.TryGetValue(rb, out float ext))
            {
                ext = 0.1f * upm;
                int n = rb.GetAttachedColliders(cols);
                for (int i = 0; i < n; i++) ext = Mathf.Max(ext, cols[i].bounds.extents.magnitude);
                size[rb] = ext;
            }
            // asleep: hasn't moved into anything, a small bubble. Awake: a metre, plus three steps' travel (capped: what
            // can be hit in the next step is all that matters)
            float speed = rb.linearVelocity.magnitude;
            float r = ext + (rb.IsSleeping() ? 0.3f * upm : 0.8f * upm + Mathf.Min(speed * ahead, 4f * upm));
            Vector2 c = rb.worldCenterOfMass;
            w.Want(c.x - r, c.y - r, c.x + r, c.y + r, Step);
        }
        foreach (var rb in gone) { watched.Remove(rb); size.Remove(rb); }
        w.Release(Step, Linger);
    }

    // ------------------------------------------------------------------ before a ray or an area is checked
    // a ray about to be cast: colliders on the chunks along it (its bounding box: a chunk is small, rays here are short
    // or straight down, so the box is close to the line)
    public static void Ray(Vector2 origin, Vector2 dir, float dist)
    {
        World w = World.Instance;
        if (!On || w == null || !w.Ready || dist <= 0f) return;
        Vector2 end = origin + dir.normalized * Mathf.Min(dist, 200f * w.UnitsPerMetre);
        float pad = 0.1f * w.UnitsPerMetre;
        // (a long slanted ray is walked in pieces, so it doesn't want every chunk in a huge box)
        float len = Vector2.Distance(origin, end), piece = 4f * w.UnitsPerMetre;
        int pieces = Mathf.Max(1, Mathf.CeilToInt(len / piece));
        for (int i = 0; i < pieces; i++)
        {
            Vector2 a = Vector2.Lerp(origin, end, (float)i / pieces), b = Vector2.Lerp(origin, end, (float)(i + 1) / pieces);
            w.Want(Mathf.Min(a.x, b.x) - pad, Mathf.Min(a.y, b.y) - pad, Mathf.Max(a.x, b.x) + pad, Mathf.Max(a.y, b.y) + pad, Step);
        }
    }
    // a spot or an area about to be checked (overlap tests)
    public static void Area(Vector2 centre, float radius)
    {
        World w = World.Instance;
        if (!On || w == null || !w.Ready) return;
        w.Want(centre.x - radius, centre.y - radius, centre.x + radius, centre.y + radius, Step);
    }
}
