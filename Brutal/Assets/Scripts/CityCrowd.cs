// THE CROWD: people walking the city's sidewalks around you, like GTA.
//
//  - Up to Count of them (20) at once, each a full person (the same body, gore and health as you, a random skin).
//    They're made one at a time on sidewalks 22 to 44 m from you, behind the camera where it can, so you don't see
//    them pop in; anyone who gets further than the ground's colliders reach (48 m from the camera) is taken away again
//    (out there the ground is only drawn, and he'd fall through it).
//  - Walking: each keeps to a sidewalk, on his own line along it, at his own pace. He crosses at the zebra crossings,
//    now and then turns the corner onto the other street, turns round at a dead end, and steps round anyone in his way.
//  - Trouble: a gunshot, an explosion, someone hurt or killed near him and he runs along the sidewalks,
//    whichever way takes him furthest from it (a hard run, not a flat-out sprint), for 8 to 15 seconds, then he calms down and walks on.
//  - Knocked over, he gets up by himself (his own body does that). Dead, he stays where he fell for a minute, then
//    he's cleared away once you're not looking (or are far off).
// HumanSandbox puts this on in the city. Everything it reads about the streets comes from CityMap's rectangles.
using System.Collections.Generic;
using UnityEngine;

public class CityCrowd : MonoBehaviour
{
    [Tooltip("How many people at most (corpses count until they're cleared)")] [Range(0, 20)] public int count = 20;
    [Tooltip("Nearest and furthest they're made from you (m). Kept inside where the ground has colliders")] public float spawnNear = 22f, spawnFar = 44f;
    // (the ground only has colliders within VoxelTerrain's colliderChunks of the camera: anyone further out would drop
    // through it, so that's where people are taken away)
    static float Reach => VoxelTerrain.Main != null ? (VoxelTerrain.Main.colliderChunks - 1) * VoxelTerrain.Size : 48f;
    static float Cheb(Vector3 a, Vector3 b) => Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.z - b.z));
    [Tooltip("Seconds between making one person and the next (each is a whole body, so they're spread out)")] public float spawnEvery = 0.4f;
    [Tooltip("How far (m) a gunshot is heard: everyone closer runs")] public float gunshotHeard = 45f;
    [Tooltip("How far (m) people notice someone being hurt")] public float hurtSeen = 18f;
    public static bool Paused;   // (a story scene can stop it making anyone new)

    class Walker
    {
        public HumanBody hb; public HumanMotion m; public HumanHealth h;
        public Vector3 head;          // which way along the street (one of the four)
        public float lane;            // where across his sidewalk he keeps (0..1)
        public float pace;            // how fast he walks (0..1 of a walk)
        public float sinceTurn;       // metres walked since he last turned
        public float fleeUntil; public Vector3 fleeFrom;
        public Vector3 lastPos; public float checkT;
        public float deadSince = -1f;
        public float dodge, dodgeUntil;   // stepping out round something: which side, and until when
        public float run;                 // how hard he runs when he runs (0..1 of a flat-out sprint)
        public float think;
    }
    readonly List<Walker> walkers = new List<Walker>();
    static readonly List<CityCrowd> all = new List<CityCrowd>();
    float nextSpawn;
    public int Alive { get; private set; }

    void Start() { nextSpawn = Time.time + 2f; }   // (the ground round you is made first)
    void OnEnable() { all.Add(this); }
    void OnDisable() { all.Remove(this); }
    void OnDestroy() { foreach (var w in walkers) if (w.hb != null) Destroy(w.hb.gameObject); walkers.Clear(); }

    // ------------------------------------------------------------------ trouble: everyone near it runs
    public static void Alarm(Vector3 at, float radius)
    {
        for (int c = 0; c < all.Count; c++)
            foreach (var w in all[c].walkers)
            {
                if (w.hb == null || w.deadSince >= 0f) continue;
                Vector3 p = w.hb[Bone.Pelvis].t.position;
                if ((p - at).sqrMagnitude > radius * radius) continue;
                w.fleeFrom = at;
                w.fleeUntil = Mathf.Max(w.fleeUntil, Time.time + Random.Range(8f, 15f));
            }
    }
    public static void Gunshot(Vector3 at) { for (int c = 0; c < all.Count; c++) Alarm(at, all[c].gunshotHeard); }
    public static void Hurt(Vector3 at) { for (int c = 0; c < all.Count; c++) Alarm(at, all[c].hurtSeen); }
    // is this body one of the crowd (not you, not a story character)
    public static bool IsCrowd(HumanBody hb)
    {
        for (int c = 0; c < all.Count; c++) foreach (var w in all[c].walkers) if (w.hb == hb) return true;
        return false;
    }

    // ------------------------------------------------------------------ the streets
    static CityGround G => CityMap.Current.ground;
    // what's at a point: the rectangle's kind (0 nothing) and which way it runs
    static byte KindAt(Vector3 p, out int axis, out CityRect q)
    {
        axis = 0; q = default;
        if (!CityMap.On) return 0;
        int i = G.RectAt(p.x, p.z, out _);
        if (i < 0) return 0;
        q = G.rects[i]; axis = q.axis;
        return q.kind;
    }
    static bool Walkable(Vector3 p) { byte k = KindAt(p, out _, out _); return k == CityKind.Sidewalk || k == CityKind.Crosswalk; }
    static bool SidewalkAlong(Vector3 p, Vector3 dir)
    {
        byte k = KindAt(p, out int axis, out _);
        return k == CityKind.Sidewalk && axis == (Mathf.Abs(dir.x) > 0.5f ? 0 : 1);
    }
    static Vector3 Perp(Vector3 d) => new Vector3(-d.z, 0f, d.x);
    static readonly Vector3[] Ways = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };

    // ------------------------------------------------------------------ every frame
    void Update()
    {
        using var perf = PerfLog.Time(this, "Update");
        var cam = HumanCamera.Main;
        if (!CityMap.On || cam == null || cam.target == null) return;
        Vector3 you = cam.target[Bone.Pelvis].t.position;

        // the dead and the far away
        Alive = 0;
        for (int i = walkers.Count - 1; i >= 0; i--)
        {
            var w = walkers[i];
            if (w.hb == null) { walkers.RemoveAt(i); continue; }
            Vector3 p = w.hb[Bone.Pelvis].t.position;
            float d = Vector3.Distance(p, you), out_ = Cheb(p, cam.transform.position);
            bool dead = w.h == null || w.h.IsDead;
            if (dead && w.deadSince < 0f) w.deadSince = Time.time;
            bool seen = d < 40f && Vector3.Dot(cam.Forward, (p - cam.transform.position).normalized) > 0.3f;
            // out of range and unhurt: moved to a new spot instead of made again (making a body takes about 150 ms, a
            // hitch every time; moving one costs next to nothing)
            if (out_ > Reach && !dead && w.h.DamageTaken < 1f && w.m != null && w.m.state == HumanMotion.State.Standing && Recycle(w, you, cam)) continue;
            if (out_ > Reach || (dead && Time.time - w.deadSince > 60f && !seen))
            {
                Destroy(w.hb.gameObject); walkers.RemoveAt(i); continue;
            }
            if (!dead) Alive++;
        }

        // someone new, now and then. While the city's loading screen is up (the game paused) one every frame: the
        // hitch of making a body is hidden there, so the crowd is mostly made before you can move
        bool loading = CityBuildings.Main != null && CityBuildings.Main.Loading;
        if (!Paused && walkers.Count < count && (loading || Time.time >= nextSpawn))
        {
            nextSpawn = Time.time + spawnEvery;
            if (FindSpot(you, cam, out Vector3 at, out Vector3 dir)) Make(at + Vector3.up * 0.02f, dir);
        }

        // where each one's going (a few each frame: they don't need it every frame)
        foreach (var w in walkers)
        {
            if (w.deadSince >= 0f || Time.time < w.think) continue;
            w.think = Time.time + 0.2f;
            Think(w, you);
        }
    }

    // ------------------------------------------------------------------ making someone
    static readonly RaycastHit[] downHits = new RaycastHit[8];
    bool FindSpot(Vector3 you, HumanCamera cam, out Vector3 spot, out Vector3 way)
    {
        spot = way = Vector3.zero;
        Vector3 camF = cam.Forward; camF.y = 0f; camF.Normalize();
        for (int tries = 0; tries < 16; tries++)
        {
            Vector2 r = Random.insideUnitCircle.normalized * Random.Range(spawnNear, spawnFar);
            Vector3 at = you + new Vector3(r.x, 0f, r.y);
            if (Cheb(at, cam.transform.position) > Reach - 4f) continue;   // (well inside where the ground is solid)
            // out of sight where it can (behind the camera, or far off), the first tries only
            if (tries < 10 && Vector3.Dot(camF, new Vector3(r.x, 0f, r.y).normalized) > 0.2f && r.magnitude < 38f) continue;
            if (KindAt(at, out int axis, out CityRect q) != CityKind.Sidewalk) continue;
            // stand him on his sidewalk's middle line, then find its real surface
            float mid = axis == 0 ? (q.z0 + q.z1) * 0.5f : (q.x0 + q.x1) * 0.5f;
            if (axis == 0) at.z = mid; else at.x = mid;
            bool crowded = false;
            foreach (var o in walkers) if (o.hb != null && (o.hb[Bone.Pelvis].t.position - at).sqrMagnitude < 9f) { crowded = true; break; }
            if (crowded) continue;
            float top = G.Height(at.x, at.z) + 6f;
            Vector3 from = new Vector3(at.x, top, at.z);
            CollisionBubbles.Ray(from, Vector3.down, 12f);
            int n = Physics.RaycastNonAlloc(from, Vector3.down, downHits, 12f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; Vector3 ground = Vector3.zero;
            for (int i = 0; i < n; i++)
                if (HumanBody.BodyOf(downHits[i].collider) == null && downHits[i].distance < best) { best = downHits[i].distance; ground = downHits[i].point; }
            // the first thing under him has to be the sidewalk itself, not a tree, a lamp or an awning over it (he'd be
            // stood on top of it and fall off), and the ground has to be there already
            if (best == float.MaxValue || Mathf.Abs(ground.y - (top - 6f)) > 0.8f) continue;
            Vector3 dir = axis == 0 ? (Random.value < 0.5f ? Vector3.right : Vector3.left) : (Random.value < 0.5f ? Vector3.forward : Vector3.back);
            spot = ground; way = dir;
            return true;
        }
        return false;
    }

    // someone who walked out of range, put down on a new sidewalk near you as if new
    bool Recycle(Walker w, Vector3 you, HumanCamera cam)
    {
        if (!FindSpot(you, cam, out Vector3 at, out Vector3 dir)) return false;
        var hb = w.hb;
        float footY = Mathf.Min(hb[Bone.FootL] != null ? hb[Bone.FootL].t.position.y : hb[Bone.Pelvis].t.position.y - 1f, hb[Bone.FootR] != null ? hb[Bone.FootR].t.position.y : hb[Bone.Pelvis].t.position.y - 1f);
        Vector3 pel = hb[Bone.Pelvis].t.position;
        PowerFx.Move(hb, new Vector3(at.x - pel.x, at.y + 0.05f - footY, at.z - pel.z));
        foreach (var q in hb.parts) if (q != null && q.rb != null && !q.severed && !q.rb.isKinematic) { q.rb.linearVelocity = Vector3.zero; q.rb.angularVelocity = Vector3.zero; }
        w.m.FaceTowards(Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg);
        w.m.Warped();
        w.m.aiWish = Vector3.zero;
        w.head = dir; w.sinceTurn = 0f; w.fleeUntil = 0f; w.dodgeUntil = 0f;
        w.lastPos = at; w.checkT = Time.time + 3f; w.think = 0f;
        return true;
    }

    void Make(Vector3 at, Vector3 dir)
    {
        using var perf = PerfLog.Section("Crowd: making a person");
        var go = new GameObject("Pedestrian");
        go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir));
        var hb = go.AddComponent<HumanBody>();
        var h = go.AddComponent<HumanHealth>();
        go.AddComponent<HumanGore>();
        var m = go.AddComponent<HumanMotion>();
        m.playerControlled = false;
        m.FaceTowards(Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg);
        var w = new Walker { hb = hb, m = m, h = h, head = dir, lane = Random.Range(0.25f, 0.75f), pace = Random.Range(0.55f, 0.8f), run = Random.Range(0.55f, 0.7f), lastPos = at, checkT = Time.time + 3f };
        // (hurt while already running, from falling or bumping into something, he doesn't set everyone off again)
        // (a scrape, a hand clipping a tree, doesn't set anyone off: a real hurt does)
        h.Damaged += (p, dealt, kind) => { if (w.hb != null && dealt >= 8f && Time.time >= w.fleeUntil) Hurt(w.hb[Bone.Pelvis].t.position); };
        h.Died += () => { if (w.hb != null) Hurt(w.hb[Bone.Pelvis].t.position); };
        walkers.Add(w);
    }

    // ------------------------------------------------------------------ deciding where to go
    void Think(Walker w, Vector3 you)
    {
        var m = w.m;
        if (m == null) return;
        if (m.state != HumanMotion.State.Standing) { m.aiWish = Vector3.zero; m.aiSprint = false; return; }   // (down: his body gets him up)
        Vector3 p = w.hb[Bone.Pelvis].t.position; p.y = 0f;
        bool flee = Time.time < w.fleeUntil;

        if (flee)
        {
            // run whichever way along the streets takes him furthest from it
            Vector3 away = p - new Vector3(w.fleeFrom.x, 0f, w.fleeFrom.z);
            away = away.sqrMagnitude > 0.01f ? away.normalized : -w.head;
            Vector3 bestD = w.head; float best = -9f;
            foreach (var d in Ways)
            {
                if (!Walkable(p + d * 2f)) continue;
                float s = Vector3.Dot(d, away) + (d == w.head ? 0.25f : 0f);   // (a little loyal to the way he's going)
                if (s > best) { best = s; bestD = d; }
            }
            if (best == -9f) bestD = away;   // (off the sidewalks: just away)
            if (bestD != w.head) { w.head = bestD; w.sinceTurn = 0f; }
        }
        else
        {
            Vector3 ahead = p + w.head * 1.6f;
            byte k = KindAt(ahead, out _, out _);
            bool go = k == CityKind.Sidewalk || k == CityKind.Crosswalk;
            // at a corner (the zebra right ahead), now and then he turns onto the other street instead of crossing
            if (go && k == CityKind.Crosswalk && w.sinceTurn > 10f && Random.value < 0.35f) go = !TryTurn(w, p);
            else if (!go && !TryTurn(w, p)) { w.head = -w.head; w.sinceTurn = 0f; }   // a dead end: back the way he came
        }

        // keep to his own line along the sidewalk (not while stepping out round something)
        Vector3 wish = w.head;
        bool dodging = Time.time < w.dodgeUntil;
        if (dodging) wish += Perp(w.head) * w.dodge * 0.6f;
        else if (KindAt(p, out int axis, out CityRect q) == CityKind.Sidewalk && axis == (Mathf.Abs(w.head.x) > 0.5f ? 0 : 1))
        {
            float lo = axis == 0 ? q.z0 : q.x0, hi = axis == 0 ? q.z1 : q.x1;
            float want = Mathf.Lerp(lo + 0.4f, hi - 0.4f, w.lane), now = axis == 0 ? p.z : p.x;
            Vector3 across = axis == 0 ? Vector3.forward : Vector3.right;
            wish += across * Mathf.Clamp((want - now) * 0.6f, -0.5f, 0.5f);
        }
        // step round anyone in the way (the others, and you): further ahead when he's running
        float look = flee ? 4f : 1.6f;
        foreach (var o in walkers)
        {
            if (o == w || o.hb == null) continue;
            Vector3 op = o.hb[Bone.Pelvis].t.position; op.y = 0f;
            Avoid(ref wish, p, op, w.head, look);
        }
        Vector3 yp = you; yp.y = 0f; Avoid(ref wish, p, yp, w.head, look);
        // and round anything standing on the sidewalk (a lamp post, a tree, a bin, a wall): running into one at a run
        // knocks him flat
        Obstacle(w, ref wish, flee ? 4.5f : 1.8f);

        wish.y = 0f;
        // running: a hard run (4 to 5 m/s), not his flat-out sprint: a sidewalk is full of trees, posts and people
        m.aiWish = wish.normalized * (flee ? w.run : w.pace);
        m.aiSprint = flee;
        w.sinceTurn += 0.2f * (flee ? 5f : 1.4f * w.pace);

        // stuck (a wall, a car, something in the way): turn round
        if (Time.time > w.checkT)
        {
            if ((p - w.lastPos).sqrMagnitude < 0.3f * 0.3f) { w.head = -w.head; w.sinceTurn = 0f; }
            w.lastPos = p; w.checkT = Time.time + 3f;
        }
    }

    // onto the street that crosses his, left or right (whichever there's sidewalk for)
    static bool TryTurn(Walker w, Vector3 p)
    {
        Vector3 l = Perp(w.head), r = -l;
        bool okL = SidewalkAlong(p + l * 2.5f, l) || SidewalkAlong(p + w.head * 1.5f + l * 2.5f, l);
        bool okR = SidewalkAlong(p + r * 2.5f, r) || SidewalkAlong(p + w.head * 1.5f + r * 2.5f, r);
        if (!okL && !okR) return false;
        w.head = okL && okR ? (Random.value < 0.5f ? l : r) : okL ? l : r;
        w.sinceTurn = 0f;
        return true;
    }

    static void Avoid(ref Vector3 wish, Vector3 p, Vector3 o, Vector3 head, float look)
    {
        Vector3 d = o - p; float dist = d.magnitude;
        if (dist > look || dist < 0.01f) return;
        if (Vector3.Dot(d, head) < -0.2f) return;   // (behind him: not his problem)
        Vector3 side = Perp(head);
        if (Mathf.Abs(Vector3.Dot(d, side)) > 1.2f) return;   // (well off to the side: not in his way)
        float s = Vector3.Dot(d, side) > 0f ? -1f : 1f;   // step to the side he isn't on
        wish += side * s * (1f - dist / look) * 1.5f;
    }

    // something solid ahead at body height (not a person, not the ground): go round it on whichever side is clear
    static readonly RaycastHit[] aheadHits = new RaycastHit[8];
    static void Obstacle(Walker w, ref Vector3 wish, float dist)
    {
        Vector3 from = w.hb[Bone.Pelvis].t.position + Vector3.up * 0.2f;
        Vector3 dir = wish; dir.y = 0f; if (dir.sqrMagnitude < 1e-4f) return; dir.Normalize();
        if (!Blocked(w.hb, from, dir, dist, out float at)) return;
        Vector3 side = Perp(dir);
        bool l = !Blocked(w.hb, from, (dir + side).normalized, dist, out _), r = !Blocked(w.hb, from, (dir - side).normalized, dist, out _);
        float k = 1.8f * (1f - at / dist) + 0.4f;
        // the side he's already stepping to if it's clear (no dithering), else whichever is clear; and he holds that
        // line a second, till he's past it
        float sgn = Time.time < w.dodgeUntil && ((w.dodge > 0f && l) || (w.dodge < 0f && r)) ? w.dodge : l && (!r || Random.value < 0.5f) ? 1f : r ? -1f : 0f;
        if (sgn != 0f) { wish += side * sgn * k; w.dodge = Vector3.Dot(side, Perp(w.head)) > 0f ? sgn : -sgn; w.dodgeUntil = Time.time + 1f; }
        else { wish = -w.head; w.head = -w.head; w.sinceTurn = 0f; }   // (boxed in: back the way he came)
    }
    static bool Blocked(HumanBody self, Vector3 from, Vector3 dir, float dist, out float at)
    {
        at = dist;
        CollisionBubbles.Ray(from, dir, dist, 0.25f);
        int n = Physics.SphereCastNonAlloc(from, 0.25f, dir, aheadHits, dist, ~0, QueryTriggerInteraction.Ignore);
        bool hit = false;
        for (int i = 0; i < n; i++)
        {
            var h = aheadHits[i];
            if (h.distance <= 0f || h.normal.y > 0.6f) continue;               // (the ground, or a step he can walk up)
            if (HumanBody.BodyOf(h.collider) != null) continue;               // (people: Avoid sees to them)
            if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue;   // (loose bits: he kicks them)
            if (h.distance < at) at = h.distance;
            hit = true;
        }
        return hit;
    }
}
