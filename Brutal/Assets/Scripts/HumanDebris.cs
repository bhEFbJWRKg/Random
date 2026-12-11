// Debris (splinters of wood, goo puddles) without physics: no colliders, no rigidbodies, no GameObjects.
// Each bit is just data: it flies, spins and falls, one cheap ray a frame tells it where it lands, and about 2 seconds
// after it was made it shrinks away. All the bits of one kind are drawn together in one go (GPU instancing).
// Body parts that come off settle and then freeze (CorpseFreeze, below): the same trick Hitman uses for its bodies.
// With Regeneration, a lost limb melts away into a puddle of goo instead (Melt, below).
using System.Collections.Generic;
using UnityEngine;

public class HumanDebris : MonoBehaviour
{
    public static float Life = 2f;         // seconds from flying off to gone
    const float FadeTime = 0.4f;           // the last part of that, it shrinks away
    const int Max = 400;                   // per kind; the oldest go first

    class Bit { public Vector3 pos, vel, scale, spinAxis; public Quaternion rot; public float spin, age, life, grow; public Color colour; public bool landed, splats; }
    class Kind
    {
        public Material mat; public string colourName; public Mesh mesh;
        public readonly List<Bit> bits = new List<Bit>();
        public readonly Matrix4x4[] m = new Matrix4x4[Max];
        public readonly Vector4[] c = new Vector4[Max];
        public MaterialPropertyBlock block = new MaterialPropertyBlock();
    }

    static HumanDebris inst;
    Kind wood, goo, shard, slime;
    static readonly RaycastHit[] hits = new RaycastHit[8];

    static HumanDebris Get()
    {
        if (inst == null) inst = new GameObject("Debris").AddComponent<HumanDebris>();
        return inst;
    }

    // a bit of wood (a smashed tree)
    public static void Wood(Vector3 at, Vector3 vel, Vector3 scale, Quaternion rot, Color colour)
    {
        var d = Get();
        if (d.wood == null) d.wood = new Kind { mat = WoodMaterial(), colourName = "_Base" };
        d.Add(d.wood, at, vel, scale, rot, colour, false);
    }

    // the wood material: draws many pieces together (GPU instancing), colour from _Base
    static Material woodMat;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetWood() { woodMat = null; }
    static Material WoodMaterial()
    {
        if (woodMat == null)
        {
            woodMat = new Material(HumanBody.SharedMaterial()) { name = "Wood", enableInstancing = true };
            woodMat.SetFloat("_Prop", 1f); woodMat.SetColor("_Base", Color.white);
        }
        return woodMat;
    }

    // a puddle of Ooze's slime (its own look: SlimeLook)
    public static void Slime(Vector3 at, float radius, float grow, float life)
    {
        var m = SlimeLook.Mat;
        if (m == null) { Puddle(at, radius, SlimeLook.Fallback, grow, life); return; }
        var d = Get();
        if (d.slime == null || d.slime.mat != m) d.slime = new Kind { mat = m, colourName = null, mesh = BloodFX.DropMesh() };
        var b = d.Add(d.slime, at, Vector3.zero, new Vector3(radius * 2f, Mathf.Max(0.006f, radius * 0.12f), radius * 2f), Quaternion.Euler(0f, Random.value * 360f, 0f), Color.white, false);
        b.landed = true; b.life = life; b.grow = grow;
    }

    // a chip of bone (Bone Blades: a plate or a blade breaking)
    public static void Shard(Vector3 at, Vector3 vel, Vector3 scale, Quaternion rot, Color colour)
    {
        var d = Get();
        if (d.shard == null) d.shard = new Kind { mat = BoneShapes.ShardMaterial(), colourName = "_Base" };
        d.Add(d.shard, at, vel, scale, rot, colour, false);
    }

    // a puddle of goo (a limb melting): grows for `grow` seconds, sits, and is gone `life` seconds after it started
    public static void Puddle(Vector3 at, float radius, Color colour, float grow, float life)
    {
        var d = Get();
        if (d.goo == null) d.goo = new Kind { mat = Melt.GooMaterial(), colourName = "_Tint", mesh = BloodFX.DropMesh() };
        var b = d.Add(d.goo, at, Vector3.zero, new Vector3(radius * 2f, Mathf.Max(0.006f, radius * 0.12f), radius * 2f), Quaternion.Euler(0f, Random.value * 360f, 0f), colour, false);
        b.landed = true; b.life = life; b.grow = grow;
    }

    Bit Add(Kind k, Vector3 at, Vector3 vel, Vector3 scale, Quaternion rot, Color colour, bool bloody)
    {
        Bit b;
        if (k.bits.Count >= Max) { b = k.bits[0]; k.bits.RemoveAt(0); } else b = new Bit();
        b.pos = at; b.vel = vel; b.scale = scale; b.rot = rot; b.colour = colour; b.age = 0f; b.landed = false; b.splats = bloody; b.life = Life; b.grow = 0f;
        b.spinAxis = Random.onUnitSphere; b.spin = Random.Range(200f, 900f);
        k.bits.Add(b);
        return b;
    }

    void Update()
    {
        using var perf = PerfLog.Time(this, "Update");
        float dt = Time.deltaTime;
        if (wood != null) Run(wood, dt);
        if (goo != null) Run(goo, dt);
        if (shard != null) Run(shard, dt);
        if (slime != null) Run(slime, dt);
    }

    void Run(Kind k, float dt)
    {
        Vector3 g = Physics.gravity;
        int n = 0;
        for (int i = k.bits.Count - 1; i >= 0; i--)
        {
            var b = k.bits[i];
            b.age += dt;
            if (b.age >= b.life) { k.bits.RemoveAt(i); continue; }
            if (!b.landed)
            {
                b.vel += g * dt; b.vel *= 1f - 0.3f * dt;
                Vector3 step = b.vel * dt;
                float len = step.magnitude;
                if (len > 1e-5f)
                {
                    // where it lands: the first thing in the way that isn't him (bits come out of him, so they pass through)
                    CollisionBubbles.Ray(b.pos, step / len, len + 0.01f);
                    int c = Physics.RaycastNonAlloc(b.pos, step / len, hits, len + 0.01f, ~0, QueryTriggerInteraction.Ignore);
                    float best = float.MaxValue; int at = -1;
                    for (int q = 0; q < c; q++)
                        if (hits[q].distance < best && HumanBody.PartOf(hits[q].collider) == null) { best = hits[q].distance; at = q; }
                    if (at >= 0)
                    {
                        var h = hits[at];
                        b.landed = true;
                        b.pos = h.point + h.normal * (Mathf.Min(b.scale.x, Mathf.Min(b.scale.y, b.scale.z)) * 0.5f);
                        if (b.splats) BloodFX.Splat(h.point, h.normal, b.scale.x * 1.5f);
                    }
                    else b.pos += step;
                }
                if (!b.landed) b.rot = Quaternion.AngleAxis(b.spin * dt, b.spinAxis) * b.rot;
                if (b.pos.y < -50f) { k.bits.RemoveAt(i); continue; }
            }
            if (n >= Max) continue;
            float left = b.life - b.age, s = left < FadeTime ? left / FadeTime : 1f;
            if (b.grow > 0f && b.age < b.grow) s *= Mathf.Lerp(0.2f, 1f, b.age / b.grow);
            k.m[n] = Matrix4x4.TRS(b.pos, b.rot, b.scale * s);
            k.c[n] = b.colour;
            n++;
        }
        if (n == 0) return;
        if (k.colourName != null) k.block.SetVectorArray(k.colourName, k.c);
        var rp = new RenderParams(k.mat)
        {
            shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false,
            worldBounds = new Bounds(Vector3.zero, Vector3.one * 400f), matProps = k.block
        };
        Graphics.RenderMeshInstanced(rp, k.mesh != null ? k.mesh : HumanGore.CubeMesh(), 0, k.m, n);
    }
}

// A body part that came off: once it's lying still for a moment it freezes (no more physics, it costs almost nothing),
// like the bodies in Hitman. A bullet, a blast or grabbing it wakes it up again.
public class CorpseFreeze : MonoBehaviour
{
    Rigidbody rb; float still;
    void Awake() { rb = GetComponent<Rigidbody>(); }
    void FixedUpdate()
    {
        if (rb == null || rb.isKinematic) return;
        if (rb.linearVelocity.sqrMagnitude < 0.15f * 0.15f && rb.angularVelocity.sqrMagnitude < 1f) still += Time.fixedDeltaTime; else still = 0f;
        if (still > 0.75f) { rb.isKinematic = true; still = 0f; }
    }
    public static void Wake(Rigidbody r)
    {
        if (r == null || !r.isKinematic) return;
        var f = r.GetComponent<CorpseFreeze>(); if (f == null) return;
        r.isKinematic = false; f.still = 0f;
    }
}

// A lost limb melting away (Regeneration): once it has lain still for a moment (or after a couple of seconds), it turns
// to goo (with no Stronger upgrade it disappears instead: the moment you look away, or it dissolves after 10 s of staring), grey like cement or black like obsidian depending on how far up Stronger you are, slumps down into a puddle
// and is gone; the puddle fades 2 seconds later. Nothing is left to simulate or draw.
public class Melt : MonoBehaviour
{
    public const float MeltTime = 1.2f, PuddleLife = 2f;
    static Material goo;
    public static Material GooMaterial()
    {
        if (goo == null) { goo = new Material(HumanBody.SharedMaterial()) { name = "Goo", enableInstancing = true }; goo.SetFloat("_Goo", 1f); }
        return goo;
    }
    // the same colour as his blood and armour at his Stronger level
    public static Color GooColour()
    {
        var pw = HumanPowers.Instance;
        return HumanPowers.FluidColour(pw != null ? Mathf.Max(HumanPowers.ShadeI, pw.FluidShade) : HumanPowers.ShadeI);
    }

    public const float StareTime = 10f, DissolveTime = 1f;
    // lost as Ooze's goo: it melts whatever powers he has, quickly, into a green puddle
    [HideInInspector] public bool ooze;
    public static Color OozePuddle = new Color(0.02f, 0.62f, 0.02f);
    Rigidbody rb; float t, still, melt = -1f, seen, dissolve = -1f; bool waiting; Vector3 scale0, low; Renderer[] rends; MaterialPropertyBlock block;
    static readonly Plane[] planes = new Plane[6];
    static readonly RaycastHit[] downHits = new RaycastHit[16];

    void Awake() { rb = GetComponent<Rigidbody>(); }

    void Update()
    {
        var pw = HumanPowers.Instance;
        if (!ooze && (pw == null || !pw.Has(HumanPowers.Regen))) return;   // only a regenerator's lost bits melt (and goo)
        t += Time.deltaTime;
        if (waiting) { Vanish(); return; }
        if (melt < 0f)
        {
            // wait until it has landed and stopped, or a couple of seconds at most
            bool stopped = rb == null || rb.isKinematic || rb.linearVelocity.sqrMagnitude < 0.25f;
            still = stopped ? still + Time.deltaTime : 0f;
            if (ooze ? still > 0.15f || t > 1.2f : still > 0.3f || t > 2.5f) Begin();
            return;
        }
        melt += Time.deltaTime;
        float k = Mathf.Clamp01(melt / MeltTime);
        // slumps down onto the ground and spreads a little as it goes
        float e = k * k;
        transform.localScale = new Vector3(scale0.x * (1f + 0.4f * e), scale0.y * (1f - e), scale0.z * (1f + 0.4f * e));
        transform.position = Vector3.Lerp(transform.position, low, Time.deltaTime * 3f * k);
        if (k >= 1f)
        {
            if (GetComponent<GorePiece>() != null) Destroy(gameObject);
            else gameObject.SetActive(false);   // a body part: hidden, not destroyed (his body still knows it)
        }
    }

    // no Stronger: nothing to melt into. It goes the moment you're not looking at it; stare at it for 10 seconds and it
    // dissolves away in front of you.
    void Vanish()
    {
        if (dissolve >= 0f)
        {
            dissolve += Time.deltaTime;
            float k = Mathf.Clamp01(dissolve / DissolveTime);
            foreach (var r in rends) { if (r == null) continue; r.GetPropertyBlock(block); block.SetFloat("_Dissolve", k); r.SetPropertyBlock(block); }
            if (k >= 1f) Gone();
            return;
        }
        if (!Seen()) { Gone(); return; }
        seen += Time.deltaTime;
        if (seen >= StareTime) { dissolve = 0f; rends = GetComponentsInChildren<Renderer>(); }
    }

    bool Seen()
    {
        var cam = Camera.main;
        if (cam == null) return false;
        if (rends == null) rends = GetComponentsInChildren<Renderer>();
        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        foreach (var r in rends) if (r != null && r.enabled && GeometryUtility.TestPlanesAABB(planes, r.bounds)) return true;
        return false;
    }

    void Gone()
    {
        if (GetComponent<GorePiece>() != null) Destroy(gameObject);
        else gameObject.SetActive(false);   // a body part: hidden, not destroyed (his body still knows it)
    }

    // the floor under a point: the first thing below that isn't him or a bit of him
    static float GroundUnder(Vector3 p, float fallback)
    {
        CollisionBubbles.Ray(p + Vector3.up * 0.5f, Vector3.down, 6f);
        int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.5f, Vector3.down, downHits, 6f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue, y = fallback;
        for (int i = 0; i < n; i++)
        {
            var h = downHits[i];
            if (HumanBody.PartOf(h.collider) != null || h.collider.GetComponentInParent<GorePiece>() != null) continue;
            if (h.distance < best) { best = h.distance; y = h.point.y; }
        }
        return y;
    }

    void Begin()
    {
        var pw = HumanPowers.Instance;
        if (!ooze && (pw == null || pw.ToughCap <= 1f))
        {
            waiting = true; block = new MaterialPropertyBlock();
            if (rb != null) rb.isKinematic = true;
            foreach (var col in GetComponentsInChildren<Collider>()) col.enabled = false;
            Vanish();
            return;
        }
        melt = 0f;
        if (rb != null) { rb.isKinematic = true; }
        foreach (var col in GetComponentsInChildren<Collider>()) col.enabled = false;
        rends = GetComponentsInChildren<Renderer>();
        block = new MaterialPropertyBlock();
        Color c0 = ooze ? OozePuddle : GooColour();
        block.SetColor("_Tint", c0);
        Bounds bounds = default; bool first = true;
        foreach (var r in rends)
        {
            if (!ooze) { r.sharedMaterial = GooMaterial(); r.SetPropertyBlock(block); }       // goo stays its own slime
            if (first) { bounds = r.bounds; first = false; } else bounds.Encapsulate(r.bounds);
        }
        scale0 = transform.localScale;
        // where it pools: on the ground under it
        Vector3 c = first ? transform.position : bounds.center;
        float y = GroundUnder(c, (first ? c.y : bounds.min.y));
        low = new Vector3(transform.position.x, y, transform.position.z);
        // puddles along it (a long limb leaves a long puddle)
        float len = first ? 0.1f : Mathf.Max(bounds.size.x, bounds.size.z), rad = first ? 0.06f : Mathf.Clamp(Mathf.Min(bounds.size.x, bounds.size.z) * 0.9f, 0.05f, 0.14f);
        Vector3 along = first ? Vector3.right : (bounds.size.x > bounds.size.z ? Vector3.right : Vector3.forward);
        int n = Mathf.Clamp(Mathf.RoundToInt(len / rad), 1, 4);
        for (int i = 0; i < n; i++)
        {
            float f = n == 1 ? 0f : (i / (n - 1f) - 0.5f) * len * 0.8f;
            Vector3 at = new Vector3(c.x, 0f, c.z) + along * f;
            at.y = GroundUnder(at + Vector3.up * (c.y - at.y), y);              // right on the floor under that bit
            float pr = rad * Random.Range(0.9f, 1.25f);
            at.y += Mathf.Max(0.006f, pr * 0.12f) * 0.35f;                       // a flat blob sitting on the floor, not floating
            if (ooze) HumanDebris.Slime(at, pr, MeltTime, MeltTime + PuddleLife);
            else HumanDebris.Puddle(at, pr, c0 * Random.Range(0.9f, 1.1f), MeltTime, MeltTime + PuddleLife);
        }
    }
}
