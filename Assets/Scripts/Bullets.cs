using System.Collections.Generic;
using UnityEngine;

// Every bullet in flight. A bullet is a point moving fast, checked along the whole stretch it covers each physics step
// (so it can't skip through anything). It goes into what it hits and loses energy in it: through a body (entry and exit
// holes, the organs on the way), through thin walls and wood, into dirt; it glances off hard surfaces at shallow angles.
// Plus the look of it: a faint streak, sparks, dust and chips, shell casings. Made by itself. You don't add this anywhere.
[DefaultExecutionOrder(150)]
public class Bullets : MonoBehaviour
{
    // Energy units: 100 = a 9mm round at the muzzle
    public const float Nine = 100f;

    private sealed class Round
    {
        public Vector2 pos, dir, start;
        public float speed0, energy, energy0, life, travelled;
        public StickmanController shooter;
        public readonly HashSet<Rigidbody2D> through = new HashSet<Rigidbody2D>();
        public SpriteRenderer streak;
        public bool alive, drawnOnce;
    }

    private struct Casing { public Vector2 pos, vel; public float rot, spin, life; public bool resting; }

    private static Bullets instance;
    private static Bullets I { get { if (instance == null) instance = new GameObject("Bullets").AddComponent<Bullets>(); return instance; } }

    private readonly List<Round> flying = new List<Round>();
    private readonly Stack<Round> spare = new Stack<Round>();
    private const int MaxCasings = 60;
    private readonly Casing[] casings = new Casing[MaxCasings];
    private readonly SpriteRenderer[] casingViews = new SpriteRenderer[MaxCasings];
    private int nextCasing;
    private Sprite pixel, streakSprite, casingSprite;
    private Material mat;
    private int sortingLayer;
    private readonly List<(Vector2, Color32)> bits = new List<(Vector2, Color32)>();

    private static float Upm => World.Instance != null ? World.Instance.UnitsPerMetre : WorldCoordinates.UnitsPerMeter;

    // ================= Public =================
    // Fires one bullet. speed in m/s, energy in the units above
    public static void Fire(Vector2 muzzle, Vector2 dir, float speedMs, float energy, StickmanController shooter)
    {
        Bullets b = I;
        Round r = b.spare.Count > 0 ? b.spare.Pop() : new Round();
        r.pos = r.start = muzzle; r.dir = dir.normalized;
        r.speed0 = speedMs * Upm; r.energy = r.energy0 = energy;
        r.life = 2.5f; r.travelled = 0f; r.shooter = shooter; r.through.Clear();
        r.alive = true; r.drawnOnce = false;
        if (r.streak == null) r.streak = b.MakeStreak();
        r.streak.enabled = false;
        b.flying.Add(r);
    }

    // A spent case flicks out of the ejection port, up and back
    public static void Eject(Vector2 port, Vector2 vel)
    {
        Bullets b = I;
        int i = b.nextCasing;
        b.nextCasing = (b.nextCasing + 1) % MaxCasings;
        b.casings[i] = new Casing { pos = port, vel = vel, rot = Random.Range(0f, 360f), spin = Random.Range(-1500f, 1500f), life = 25f };
        SpriteRenderer sr = b.casingViews[i];
        sr.enabled = true;
        sr.transform.position = port;
    }

    // ================= Setup =================
    private void Awake()
    {
        instance = this;
        var tex = new Texture2D(1, 1) { filterMode = FilterMode.Point };
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();
        pixel = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        streakSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(1f, 0.5f), 1f);   // pivot at the front: it trails behind
        // A case: brass, a darker mouth
        var ct = new Texture2D(3, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        Color brass = new Color(0.86f, 0.68f, 0.3f), dark = new Color(0.55f, 0.4f, 0.16f), light = new Color(0.98f, 0.86f, 0.5f);
        ct.SetPixel(0, 0, dark); ct.SetPixel(1, 0, brass); ct.SetPixel(2, 0, brass);
        ct.SetPixel(0, 1, brass); ct.SetPixel(1, 1, light); ct.SetPixel(2, 1, light);
        ct.Apply();
        float px = World.Instance != null ? World.Instance.PixelSize : 0.02f * Upm;
        float casePx = 0.019f * Upm / 3f;                          // 19 mm long
        casingSprite = Sprite.Create(ct, new Rect(0, 0, 3, 2), new Vector2(0.5f, 0.5f), 1f / Mathf.Max(casePx, px * 0.5f));
        SpriteRenderer template = World.Instance != null ? World.Instance.GetComponentInChildren<SpriteRenderer>() : null;
        if (template != null) { mat = template.sharedMaterial; sortingLayer = template.sortingLayerID; }
        for (int i = 0; i < MaxCasings; i++)
        {
            var go = new GameObject("case");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = casingSprite;
            Look(sr, 4);
            sr.enabled = false;
            casingViews[i] = sr;
        }
    }

    private void Look(SpriteRenderer sr, int order)
    {
        if (mat != null) sr.sharedMaterial = mat;
        sr.sortingLayerID = sortingLayer;
        sr.sortingOrder = order;
    }

    private SpriteRenderer MakeStreak()
    {
        var go = new GameObject("streak");
        go.transform.SetParent(transform, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = streakSprite;
        sr.color = new Color(1f, 0.92f, 0.7f, 0.38f);
        Look(sr, 40);
        return sr;
    }

    // ================= Flight =================
    private void FixedUpdate()
    {
        using var perf = PerfLog.Time(this, "FixedUpdate");
        float dt = Time.fixedDeltaTime;
        float g = 9.81f * Upm;
        for (int k = flying.Count - 1; k >= 0; k--)
        {
            Round r = flying[k];
            if (r.alive)
            {
                r.life -= dt;
                // speed goes with the square root of the energy left; gravity bends it (barely, at these speeds)
                float speed = r.speed0 * Mathf.Sqrt(Mathf.Max(0f, r.energy / r.energy0));
                Vector2 v = r.dir * speed + Vector2.down * g * dt;
                r.dir = v.normalized;
                Fly(r, v.magnitude * dt);
                if (r.life <= 0f || r.energy < 3f || (World.Instance != null && !World.Loaded(r.pos))) r.alive = false;
            }
            if (!r.alive && r.drawnOnce)
            {
                r.streak.enabled = false;
                flying.RemoveAt(k);
                spare.Push(r);
            }
        }
        StepCasings(dt, g);
    }

    // Moves the bullet this far, going into everything on the way
    private void Fly(Round r, float dist)
    {
        float upm = Upm;
        for (int guard = 0; guard < 12 && dist > 1e-5f && r.alive; guard++)
        {
            // the first body or loose thing on the line
            CollisionBubbles.Ray(r.pos, r.dir, dist);
            RaycastHit2D[] hits = Physics2D.RaycastAll(r.pos, r.dir, dist);
            RaycastHit2D best = default;
            float bestD = float.MaxValue;
            bool hitSomething = false, hitWall = false;
            if (hits != null)
                foreach (RaycastHit2D h in hits)
                {
                    Collider2D c = h.collider;
                    if (c == null || c.isTrigger || h.distance >= bestD) continue;
                    Rigidbody2D rb = c.attachedRigidbody;
                    bool fixedThing = rb == null || rb.bodyType == RigidbodyType2D.Static;
                    if (fixedThing && World.Instance != null) continue;            // the ground and walls: read from the world's pixels below
                    if (rb != null && r.through.Contains(rb)) continue;
                    StickmanController sc = StickmanController.FromCollider(c);
                    if (sc != null && sc == r.shooter) continue;                    // never his own body
                    best = h; bestD = h.distance; hitSomething = true; hitWall = fixedThing;
                }
            // the ground and walls
            float wallD = World.Instance != null ? TerrainHit(r.pos, r.dir, hitSomething ? bestD : dist) : float.MaxValue;
            if (wallD < float.MaxValue)
            {
                r.pos += r.dir * wallD; r.travelled += wallD; dist -= wallD;
                IntoTerrain(r, ref dist);
                continue;
            }
            if (hitSomething)
            {
                r.pos = best.point; r.travelled += bestD; dist -= bestD;
                if (hitWall) { Puff(best.point, best.normal, new Color32(140, 132, 120, 255), 0.5f); r.alive = false; break; }
                IntoBody(r, best, ref dist);
                continue;
            }
            r.pos += r.dir * dist; r.travelled += dist; dist = 0f;
        }
    }

    // How far along this line the first solid world pixel is (or MaxValue)
    private static float TerrainHit(Vector2 from, Vector2 dir, float dist)
    {
        World w = World.Instance;
        float step = w.PixelSize * 0.6f;
        if (World.SolidAt(from)) return 0f;
        for (float t = step; t <= dist; t += step)
            if (World.SolidAt(from + dir * t)) return t;
        return float.MaxValue;
    }

    // Which way a surface faces here (from the solid pixels around it)
    private static Vector2 SurfaceNormal(Vector2 at)
    {
        World w = World.Instance;
        float r = w.PixelSize * 3f;
        Vector2 n = Vector2.zero;
        for (int k = 0; k < 16; k++)
        {
            float a = k * Mathf.PI / 8f;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            if (World.SolidAt(at + d * r)) n -= d;
        }
        return n.sqrMagnitude > 1e-6f ? n.normalized : Vector2.up;
    }

    // Into the ground or a wall: glances off if it's hard and the angle is shallow; otherwise goes in, and through if it's thin enough
    private void IntoTerrain(Round r, ref float dist)
    {
        World w = World.Instance;
        WorldGen.M m = World.MaterialAt(r.pos);
        float strength = WorldGen.Strength((byte)m);
        Color32 col = World.ColorAt(r.pos);
        Vector2 n = SurfaceNormal(r.pos);
        float cos = -Vector2.Dot(r.dir, n);                     // 1 = straight in, 0 = skimming along it
        float k = Mathf.Clamp01(r.energy / Nine);
        // A ricochet
        if (strength >= 1.1f && cos < 0.32f && Random.value < 0.8f)
        {
            Vector2 reflect = r.dir - 2f * Vector2.Dot(r.dir, n) * n;
            r.dir = (reflect + Random.insideUnitCircle * 0.12f + n * 0.05f).normalized;
            r.energy *= Random.Range(0.35f, 0.6f);
            r.pos += n * w.PixelSize * 1.5f;
            Sparks(r.pos, n, m == WorldGen.M.Metal || strength >= 1.5f ? 8 : 3, col);
            World.Carve(r.pos - n * w.PixelSize, 0.012f * Upm, 1.4f * k, false);   // a scuff
            return;
        }
        // In: the hole where it went in
        Vector2 entry = r.pos;
        World.Carve(entry, 0.024f * Upm, 2.5f * Mathf.Sqrt(k), false);
        Puff(entry, n, col, 0.6f + k);
        if (strength >= 1.4f) Sparks(entry, n, 2, col);
        // Through the material, losing energy as it goes (a 9mm gets through plaster and wood, not far into dirt, chips concrete)
        float step = w.PixelSize * 0.6f, perMetre = 1200f * Mathf.Pow(strength, 1.5f);
        float inside = 0f;
        Vector2 p = entry;
        while (r.energy > 0f)
        {
            p += r.dir * step; inside += step;
            if (!World.SolidAt(p))
            {
                // out the other side: a bigger, broken-out hole on the back of it
                World.Carve(p - r.dir * step, 0.03f * Upm, 2.6f * Mathf.Sqrt(Mathf.Clamp01(r.energy / Nine)) + 0.4f, true);
                Puff(p, r.dir, col, 0.5f);
                r.pos = p; r.travelled += inside; dist = Mathf.Max(0f, dist - inside);
                return;
            }
            WorldGen.M here = World.MaterialAt(p);
            float s = WorldGen.Strength((byte)here);
            perMetre = 1200f * Mathf.Pow(s, 1.5f);
            r.energy -= perMetre * step / Upm;
            if (inside > 0.6f * Upm) break;
        }
        // stuck in it
        r.pos = p; r.energy = 0f; r.alive = false;
    }

    // Into something with a body: a person, a loose piece of the world, a severed limb...
    private void IntoBody(Round r, RaycastHit2D h, ref float dist)
    {
        Rigidbody2D rb = h.collider.attachedRigidbody;
        StickmanController sc = StickmanController.FromCollider(h.collider);
        float upm = Upm;
        if (sc != null && rb != null && sc.Shot(rb, h.point, r.dir, r.energy, r.shooter, out float used, out bool passed, out Vector2 exit))
        {
            r.through.Add(rb);
            r.energy -= used;
            if (!passed || r.energy < 3f) { r.alive = false; return; }
            // carries on from where it came out (a little past it, and never backwards)
            float along = Mathf.Max(0f, Vector2.Dot(exit - h.point, r.dir));
            r.pos = h.point + r.dir * (along + 0.01f * upm);
            dist = Mathf.Max(0f, dist - along);
            return;
        }
        if (rb == null) { r.alive = false; return; }
        r.through.Add(rb);
        LooseChunk chunk = rb.GetComponent<LooseChunk>();
        // a loose piece of the world: it stops the bullet and gets shoved
        float push = Mathf.Clamp01(r.energy / Nine) * 0.012f * upm * 360f / 50f;
        if (rb.bodyType == RigidbodyType2D.Dynamic) rb.AddForceAtPosition(r.dir * push, h.point, ForceMode2D.Impulse);
        if (chunk != null)
        {
            Puff(h.point, h.normal, chunk.PixelAt(h.point, out _) ? new Color32(150, 140, 125, 255) : new Color32(140, 132, 120, 255), 0.6f);
            r.alive = false;
            return;
        }
        // anything else soft and small (bits of people): straight through, a bit slower
        r.energy -= 15f;
        r.pos = h.point + r.dir * 0.02f * upm;
    }

    // ================= Effects =================
    private void Puff(Vector2 at, Vector2 normal, Color32 col, float amount)
    {
        float upm = Upm;
        WorldFX.Dust(at + normal * 0.03f * upm, 0.04f * upm * amount, Mathf.RoundToInt(2 + 3 * amount));
        bits.Clear();
        int n = Mathf.RoundToInt(4 + 6 * amount);
        for (int i = 0; i < n; i++) bits.Add((at + (normal * Random.Range(0.2f, 1f) + Random.insideUnitCircle * 0.6f) * 0.03f * upm, Shade(col, Random.Range(0.75f, 1.1f))));
        WorldFX.Debris(bits, at - normal * 0.05f * upm, 0.6f + amount * 0.5f);
    }

    private void Sparks(Vector2 at, Vector2 normal, int n, Color32 col)
    {
        float upm = Upm;
        bits.Clear();
        for (int i = 0; i < n; i++) bits.Add((at + (normal + Random.insideUnitCircle) * 0.02f * upm, Random.value < 0.7f ? new Color32(255, 214, 120, 255) : new Color32(255, 250, 220, 255)));
        WorldFX.Debris(bits, at - normal * 0.04f * upm, 2.2f);
    }

    private static Color32 Shade(Color32 c, float k) => new Color32((byte)Mathf.Clamp(c.r * k, 0, 255), (byte)Mathf.Clamp(c.g * k, 0, 255), (byte)Mathf.Clamp(c.b * k, 0, 255), 255);

    // The streaks: drawn over the stretch each bullet covered since the last frame (so it reads as one quick line)
    private void LateUpdate()
    {
        using var perf = PerfLog.Time(this, "LateUpdate");
        float upm = Upm;
        float thick = (World.Instance != null ? World.Instance.PixelSize : 0.02f * upm) * 0.8f;
        foreach (Round r in flying)
        {
            SpriteRenderer sr = r.streak;
            float speed = r.speed0 * Mathf.Sqrt(Mathf.Max(0f, r.energy / r.energy0));
            float len = Mathf.Min(r.travelled, Mathf.Max(1.2f * upm, speed * Time.deltaTime));
            if (!r.alive && r.drawnOnce) { sr.enabled = false; continue; }
            if (len < thick) { sr.enabled = false; if (!r.alive) r.drawnOnce = true; continue; }   // (not out of the muzzle yet)
            sr.enabled = true;
            sr.transform.position = new Vector3(r.pos.x, r.pos.y, 0f);
            sr.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(r.dir.y, r.dir.x) * Mathf.Rad2Deg);
            sr.transform.localScale = new Vector3(len, thick, 1f);
            Color c = sr.color; c.a = 0.38f * Mathf.Clamp01(r.energy / r.energy0 + 0.3f); sr.color = c;
            r.drawnOnce = true;
        }
    }

    // Cases: fall, bounce and tinkle along the ground, lie there a while, then go
    private void StepCasings(float dt, float g)
    {
        for (int i = 0; i < MaxCasings; i++)
        {
            ref Casing c = ref casings[i];
            SpriteRenderer sr = casingViews[i];
            if (!sr.enabled) continue;
            c.life -= dt;
            if (c.life <= 0f) { sr.enabled = false; continue; }
            if (!c.resting)
            {
                c.vel.y -= g * dt;
                Vector2 np = c.pos + c.vel * dt;
                if (World.SolidAt(np))
                {
                    // bounce: mostly up off the ground, losing most of it
                    bool floor = !World.SolidAt(new Vector2(np.x, c.pos.y));
                    if (floor) c.vel = new Vector2(c.vel.x * 0.5f, -c.vel.y * 0.35f);    // off the ground
                    else c.vel = new Vector2(-c.vel.x * 0.4f, c.vel.y * 0.6f);         // off a wall
                    c.spin = -c.spin * 0.5f + Random.Range(-200f, 200f);
                    if (c.vel.sqrMagnitude < 0.25f * Upm * Upm) { c.resting = true; c.rot = Random.value < 0.5f ? 0f : 180f; }
                }
                else c.pos = np;
                c.rot += c.spin * dt;
            }
            else if (!World.SolidAt(c.pos + Vector2.down * (World.Instance != null ? World.Instance.PixelSize : 0.02f) * 1.5f)) c.resting = false;   // ground gone from under it
            sr.transform.position = new Vector3(c.pos.x, c.pos.y, 0f);
            sr.transform.rotation = Quaternion.Euler(0f, 0f, c.rot);
            if (c.life < 1f) { Color col = sr.color; col.a = c.life; sr.color = col; }
            else sr.color = Color.white;
        }
    }
}
