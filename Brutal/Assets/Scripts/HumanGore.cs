// The gore. His body parts are solid (HumanVoxels), so damage takes real material out of him: bullets tunnel through
// with a small hole in and a torn hole out, big hits blow chunks of skin, fat, muscle, bone and organ out and leave
// craters, limbs shot or blown through break off at the break, cut-off parts show their cross-section. Bruises, dents
// and blood stains go on the surface. Blood drips, spurts with his heartbeat, splashes and pools on the ground.
// HumanDamage at the bottom is the one place to hurt him from: bullets, explosions, cuts, punches.
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(HumanBody), typeof(HumanHealth))]
public class HumanGore : MonoBehaviour
{
    // his blood, or slime if he's liquid goo right now (Ooze): only ever from his own wounds
    bool Goo => BloodFX.GooBodies.Contains(body);
    // Every bit of blood he lets out goes through these three, and is counted (litres): once he's shed bleedLimit he's
    // run dry and stops bleeding altogether.
    void GDrop(Vector3 pos, Vector3 vel, float size)
    {
        if (Dry) return;
        Shed(size * size * size * 524000f * 4f * 0.001f);   // (a drop's blood, as BloodFX counts it for pools: ml to litres)
        BloodFX.Drop(pos, vel, size, Goo);
    }
    void GBurst(Vector3 at, float radius, float strength)
    {
        if (Dry) return;
        if (Goo) { Shed(radius * radius * 0.5f); HumanDebris.Slime(at, Mathf.Clamp(radius * 0.6f, 0.1f, 0.5f), 0.2f, 3f); }
        else Shed(BloodFX.Burst(at + Vector3.up * 0.02f, radius, strength) * 0.001f);   // (from just above the ground, not inside it)
    }
    void GSeep(Vector3 at, float ml)
    {
        if (Dry) return;
        Shed(ml * 0.001f);
        BloodFX.Seep(at, ml);
    }
    void Shed(float litres)
    {
        BloodShed += litres;
        if (!Dry && BloodShed >= bleedLimit)
        {
            Dry = true;
            // run dry: nothing left to bleed (the health model's bleeding stops too)
            if (body != null && body.parts != null) foreach (var p in body.parts) if (p != null) { p.bleed = 0f; p.artery = 0f; }
        }
    }
    public float BloodShed { get; private set; }   // litres he's let out so far
    public bool Dry { get; private set; }          // shed bleedLimit: no more blood comes out

    [Tooltip("How much blood comes out of wounds (drops, spurts, splashes). 1 = normal")]
    [Range(0f, 5f)] public float bloodAmount = 1f;
    [Tooltip("Most blood (litres) a body can lose before it stops bleeding (a person holds about 5)")]
    [Range(0.2f, 5f)] public float bleedLimit = 3f;

    class Wound { public BonePart p; public Vector3 local, nLocal; public float size, nextTrickle, seep; }
    // a line of blood crawling down over him: it follows the shape of his body downhill, paints as it goes, and drips
    // off when it reaches an underside, like the trickles in 2D
    class Trickle { public BonePart p; public Vector3 pos, spread; public float flow, life, wobble, speed; }
    readonly List<Trickle> trickles = new List<Trickle>();
    const int MaxTrickles = 60;
    // a raw end that bleeds: on him (pumps with his heart) or on a piece that came off (just drains)
    class Stump { public BonePart p; public Transform t; public Rigidbody rb; public Vector3 local, nLocal; public bool pumped; public float beat, age, seep; }

    // a torn-open end pouring blood for the first seconds after a limb comes off: a jet from his side (pulsing with
    // his heart), a heavy drain from the piece, both easing off as the vessels empty
    class Gush { public Transform t; public Rigidbody rb; public Vector3 local, nLocal; public bool pumped; public float rate, speed, age, life, carry; }
    readonly List<Gush> gushes = new List<Gush>();

    HumanBody body; HumanHealth health;
    readonly List<Wound> wounds = new List<Wound>();
    readonly List<Stump> stumps = new List<Stump>();
    readonly List<Vector3> removed = new List<Vector3>();

    void Awake() { body = GetComponent<HumanBody>(); health = GetComponent<HumanHealth>(); }

    // ------------------------------------------------------------------ bullets: a real tunnel through him
    // entry and exit in world space; the hole is small going in and torn wide coming out
    public void Bullet(BonePart p, Vector3 entry, Vector3 exit, Vector3 dir, bool through, float energy)
    {
        if (p.grid == null) return;
        Vector3 dl = p.t.InverseTransformDirection(dir).normalized;
        Vector3 o = p.Local(entry) - dl * 0.3f;
        float t0 = p.grid.March(o, dl, 0.6f);
        Vector3 s0 = t0 >= 0f ? o + dl * t0 : p.Local(entry);
        Vector3 s1;
        if (through)
        {
            Vector3 o2 = p.Local(exit) + dl * 0.3f;
            float t1 = p.grid.March(o2, -dl, 0.6f);
            s1 = t1 >= 0f ? o2 - dl * t1 : p.Local(exit);
        }
        else s1 = s0 + dl * Mathf.Min(p.radius * 1.4f, 0.12f);

        removed.Clear();
        float exitR = through ? 0.017f + 0.014f * energy : 0.013f;
        p.grid.CarveTube(s0 - dl * 0.01f, s1 + dl * 0.01f, 0.012f, exitR, 0.45f, removed);
        if (through) p.grid.CarveTube(s1, s1 - dl * 0.012f, exitR * 1.6f, exitR, 0.9f, removed);   // the exit blows out wider

        body.Paint(p, s0, 0.03f, 0, 1f);
        body.Paint(p, s0, 0.045f, 1, 0.3f);
        wounds.Add(new Wound { p = p, local = s0, nLocal = -dl, size = 0.01f });
        Vector3 w0 = p.World(s0);
        for (int i = 0; i < 6 * bloodAmount; i++) GDrop(w0 - dir * 0.01f, -dir * Random.Range(0.5f, 1.5f) + Random.insideUnitSphere * 0.8f + p.rb.linearVelocity, Random.Range(0.008f, 0.016f));
        if (through)
        {
            body.Paint(p, s1, 0.05f, 0, 1f);
            body.Paint(p, s1, 0.065f, 1, 0.3f);
            wounds.Add(new Wound { p = p, local = s1, nLocal = dl, size = exitR });
            Vector3 w1 = p.World(s1);
            for (int i = 0; i < 24 * bloodAmount; i++) GDrop(w1 + dir * 0.01f, dir * Random.Range(1.5f, 4.5f) + Random.insideUnitSphere * 1f + p.rb.linearVelocity, Random.Range(0.008f, 0.02f));
            // and a fine spray blown out behind it
            for (int i = 0; i < 14 * bloodAmount; i++) GDrop(w1 + dir * 0.01f, dir * Random.Range(3f, 7f) + Random.insideUnitSphere * 2.2f + p.rb.linearVelocity, Random.Range(0.003f, 0.006f));
        }
        CheckBreak(p);
    }

    // ------------------------------------------------------------------ blades: a cut that goes as deep as the swing can push it
    // A blade doesn't go through him like butter: every centimetre it pushes through costs energy, a little for skin and
    // fat, more for muscle, a lot for bone (most of it hard outer bone, the marrow inside is soft), and the brain is soft
    // inside a hard skull. The cut goes in from where the edge met him, the way the blade was moving, until the swing has
    // nothing left. What's left of the energy comes back so the blade carries on (through the arm and into the chest).
    // A cut that gets all the way across a limb takes it off (the same check as a limb shot through).
    // energy in joules, sharp: how well it cuts (1 a good sword, more for a razor edge). Returns the energy used.
    public const float CostSkin = 150f, CostMuscle = 400f, CostBone = 6000f, CostMarrow = 500f, CostBrain = 200f;   // joules per metre
    public float BladeCut(BonePart p, Vector3 entryWorld, Vector3 travelWorld, Vector3 edgeWorld, float energy, float sharp, out bool through, out bool hitBone)
    {
        through = false; hitBone = false;
        if (p.grid == null || p.gone || energy <= 0f) return 0f;
        Vector3 d = p.t.InverseTransformDirection(travelWorld).normalized;
        Vector3 e = p.t.InverseTransformDirection(edgeWorld); e -= d * Vector3.Dot(e, d);
        e = e.sqrMagnitude > 1e-6f ? e.normalized : Vector3.Cross(d, Vector3.up).normalized;
        // where the edge actually meets the skin
        Vector3 o = p.Local(entryWorld) - d * 0.08f;
        float t0 = p.grid.March(o, d, 0.25f);
        if (t0 < 0f) return 0f;
        Vector3 s0 = o + d * t0;
        float skinD = Anatomy.FatOf(p.id), step = 0.003f, depth = 0f, left = energy, maxT = p.radius * 3.2f + 0.05f;
        float tough = p.grid.ToughAt(s0);
        bool inside = true; float outRun = 0f, solid = 0f;
        while (depth < maxT)
        {
            Vector3 q = s0 + d * (depth + step * 0.5f);
            float cost = 0f;
            if (p.grid.Sample(q) < 0f)
            {
                outRun = 0f; inside = true; solid += step;
                int layer = Anatomy.Layer(p.id, q, p.grid.Depth(q), skinD);
                if (layer == 3)
                {
                    hitBone = true;
                    cost = Anatomy.IsMarrow(p.id, q) ? CostMarrow : CostBone;
                }
                else cost = layer == 4 ? CostBrain : layer == 0 ? CostSkin : CostMuscle;
            }
            else { outRun += step; if (inside && outRun > 0.02f) { inside = false; } }
            cost *= step * tough / Mathf.Max(0.2f, sharp);
            if (cost > left) { depth += step * left / Mathf.Max(cost, 1e-6f); left = 0f; break; }
            left -= cost; depth += step;
            // past the far side with nothing more of him ahead: it went right through
            if (!inside && p.grid.March(s0 + d * depth, d, maxT - depth) < 0f) { through = true; break; }
        }
        if (depth < 0.002f) return energy - left;

        // the slit: the edge swept in to that depth, as wide as the part across the edge
        removed.Clear();
        float kerf = Mathf.Max(0.0035f, p.grid.h * 0.55f), half = p.radius * 1.6f + 0.02f;
        for (float w = -half; w <= half + 1e-4f; w += kerf * 1.5f)
        {
            Vector3 a = s0 + e * w - d * 0.01f;
            p.grid.CarveTube(a, a + d * (depth + 0.01f), kerf, kerf * 0.8f, 0.35f, removed);
        }

        // blood: along the cut, worse the deeper it went
        Vector3 mid = s0 + d * depth * 0.5f;
        body.Paint(p, s0, Mathf.Min(0.06f, 0.02f + depth * 0.6f), 0, 1f);
        body.Paint(p, mid, Mathf.Min(0.08f, 0.03f + depth * 0.5f), 0, 0.6f);
        wounds.Add(new Wound { p = p, local = s0, nLocal = -d, size = Mathf.Min(0.03f, 0.006f + depth * 0.2f) });
        Vector3 w0 = p.World(s0), back = -travelWorld.normalized, edgeW = p.t.TransformDirection(e);
        int drops = Mathf.RoundToInt(Mathf.Min(40f, 8f + depth * 400f) * bloodAmount);
        for (int i = 0; i < drops; i++)
            GDrop(w0 + edgeW * Random.Range(-p.radius, p.radius), (travelWorld.normalized * Random.Range(0.5f, 2.5f) + back * 0.3f + Random.insideUnitSphere * 1.2f) + p.rb.linearVelocity, Random.Range(0.007f, 0.016f));

        // what it did to him
        float frac = Mathf.Clamp01(depth / (p.radius * 2f));
        health.At(w0);
        health.Wound(p, 12f + 60f * frac, DamageKind.Cut);
        p.bleed = Mathf.Min(2f, p.bleed + 0.15f + frac * 0.8f);
        if (!p.IsTorso && frac > 0.35f) p.artery = Mathf.Max(p.artery, frac);
        if (p.IsTorso && depth > 0.04f) health.HurtOrganAt(p, p.World(s0 + d * Mathf.Min(depth, 0.1f)), Mathf.Clamp01(depth * 6f));
        if (p.id == Bone.Head && depth > 0.03f) health.HurtBrain(Mathf.Clamp01((depth - 0.03f) * 12f));
        if (hitBone && !p.IsTorso) health.Break(p);
        // beheaded, or cut in half: only when the cut went right across him, not a slice off the side
        if (through && solid > p.radius * 1.5f && (p.id == Bone.Head || p.IsTorso) && p.joint != null) health.Sever(p);
        else CheckBreak(p);
        return energy - left;
    }

    // a point going in (a thrown knife, a thrust): the same costs but on a small area, so it goes deeper for the same
    // energy. Returns how deep it went (metres) and where the tip stopped (world).
    public float Stab(BonePart p, Vector3 entryWorld, Vector3 dirWorld, float energy, float sharp, float width, out Vector3 tipWorld)
    {
        tipWorld = entryWorld;
        if (p.grid == null || p.gone || energy <= 0f) return 0f;
        Vector3 d = p.t.InverseTransformDirection(dirWorld).normalized;
        Vector3 o = p.Local(entryWorld) - d * 0.08f;
        float t0 = p.grid.March(o, d, 0.25f);
        if (t0 < 0f) return 0f;
        Vector3 s0 = o + d * t0;
        float skinD = Anatomy.FatOf(p.id), step = 0.003f, depth = 0f, left = energy, tough = p.grid.ToughAt(s0);
        float area = Mathf.Clamp(width / 0.05f, 0.15f, 1f);   // (a narrow point needs far less than a whole edge)
        while (depth < p.radius * 2.5f)
        {
            Vector3 q = s0 + d * (depth + step * 0.5f);
            float cost = 0f;
            if (p.grid.Sample(q) < 0f)
            {
                int layer = Anatomy.Layer(p.id, q, p.grid.Depth(q), skinD);
                cost = layer == 3 ? CostBone : layer == 4 ? CostBrain : layer == 0 ? CostSkin : CostMuscle;
            }
            cost *= step * tough * area / Mathf.Max(0.2f, sharp);
            if (cost > left) { depth += step * left / Mathf.Max(cost, 1e-6f); break; }
            left -= cost; depth += step;
        }
        if (depth < 0.004f) return 0f;
        removed.Clear();
        p.grid.CarveTube(s0 - d * 0.01f, s0 + d * depth, width * 0.5f, width * 0.25f, 0.3f, removed);
        body.Paint(p, s0, 0.03f + width, 0, 1f);
        wounds.Add(new Wound { p = p, local = s0, nLocal = -d, size = width * 0.5f });
        Vector3 w0 = p.World(s0);
        for (int i = 0; i < 10 * bloodAmount; i++) GDrop(w0 - dirWorld * 0.01f, -dirWorld * Random.Range(0.3f, 1.2f) + Random.insideUnitSphere * 0.8f + p.rb.linearVelocity, Random.Range(0.008f, 0.016f));
        health.At(w0);
        health.Wound(p, 10f + 200f * depth, DamageKind.Cut);
        p.bleed = Mathf.Min(2f, p.bleed + 0.2f + depth * 4f);
        if (p.IsTorso) health.HurtOrganAt(p, p.World(s0 + d * depth), Mathf.Clamp01(depth * 8f));
        if (p.id == Bone.Head && depth > 0.025f) health.HurtBrain(Mathf.Clamp01((depth - 0.025f) * 15f));
        tipWorld = p.World(s0 + d * depth);
        return depth;
    }

    // ------------------------------------------------------------------ blunt: the surface caves in and bruises
    public void BluntMark(BonePart p, Vector3 point, Vector3 dirIn, float force)
    {
        if (p.grid == null) return;
        using var perf = PerfLog.Section("Blunt hit: dent and bruise");
        Vector3 l = p.Local(point);
        body.Dent(p, l, 0.045f + 0.02f * force, 0.006f * force);
        body.Paint(p, l, 0.05f + 0.025f * force, 1, 0.35f * force);
        if (force > 1.2f) body.Paint(p, l, 0.03f + 0.01f * force, 0, 0.35f * (force - 1.2f));   // scraped open
    }

    // ------------------------------------------------------------------ hitting the ground (or anything) hard
    // How bad it gets depends on how fast that part hit, straight on (already softened by his toughness):
    //   from about 6 m/s   bruised, the surface dented in
    //   from about 10 m/s  the skin splits open where he hit, bleeding (a fall of about 5 m)
    //   from about 14 m/s  bones break through the skin (about 10 m)
    //   from about 20 m/s  that part is crushed: flesh and bone burst out, blood splashes across the ground
    //   from about 32 m/s  it bursts apart; arms and legs tear off, the head and torso rupture (a very long fall)
    public void ImpactGore(BonePart p, Vector3 point, Vector3 into, float speed)
    {
        if (p.grid == null || speed < 6f) return;
        using var perf = PerfLog.Section("Hitting the ground hard: the wound");
        Vector3 n = p.t.InverseTransformDirection(into).normalized;       // into him, local
        Vector3 skin = p.grid.SurfaceFrom(p.Local(point), -n);           // the real surface where he hit
        float f = speed - 6f;
        // bruising and the dent
        body.Dent(p, skin, 0.045f + 0.006f * Mathf.Min(f, 14f), 0.004f * Mathf.Min(f, 9f));
        body.Paint(p, skin, 0.04f + 0.004f * Mathf.Min(f, 14f), 1, Mathf.Clamp01(0.25f + f * 0.08f));
        removed.Clear();
        Vector3 wp = p.World(skin), up = -into;

        if (speed > 10f)
        {
            // the skin splits open across the spot that took the hit
            Vector3 tangent = Vector3.Cross(n, Random.onUnitSphere).normalized;
            float w = Mathf.Min(0.006f + 0.0015f * (speed - 10f), 0.02f), len = Mathf.Min(0.02f + 0.005f * (speed - 10f), 0.07f);
            Vector3 c = skin - n * w * 0.4f;
            p.grid.CarveTube(c - tangent * len, c + tangent * len, w, w * 0.6f, 0.8f, removed);
            body.Paint(p, skin, len * 1.1f, 0, 1f);
            p.bleed = Mathf.Min(2f, p.bleed + 0.04f * (speed - 9f));
            wounds.Add(new Wound { p = p, local = skin, nLocal = -n, size = w });
            for (int i = 0; i < Mathf.Min(40, (speed - 9f) * 3f) * bloodAmount; i++)
                GDrop(wp + up * 0.01f, (up * Random.Range(0.5f, 2f) + Random.insideUnitSphere * 1.5f) * Mathf.Min(speed * 0.15f, 3f), Random.Range(0.008f, 0.02f));
        }
        if (speed > 14f && !p.IsTorso && p.id != Bone.Head)
        {
            // an open fracture: bone forced out through the side of the limb
            health.Break(p);
            Vector3 side = Vector3.Cross(p.Axis, n).normalized * (Random.value < 0.5f ? 1f : -1f);
            Vector3 at = p.AxisPoint(skin) + side * p.radius * 0.9f;
            p.grid.CarveTube(at, at + side * 0.01f, 0.014f, 0.01f, 0.7f, removed);
            body.Paint(p, at, 0.035f, 0, 1f);
            p.bleed = Mathf.Min(2f, p.bleed + 0.15f);
        }
        // Blunt trauma doesn't take flesh away: the part flattens where it hit (soft tissue and, past ~20 m/s, the bone
        // under it), the skin splits over it, bones break. (It used to scoop a ball out of every part that touched,
        // right through an elbow or a wrist, so a limb hung on with a gap in it.)
        if (speed > 20f)
        {
            float f2 = speed - 20f;
            float R = Mathf.Min(0.05f + 0.006f * f2, p.radius * 2f);
            body.Dent(p, skin, R * 2f, Mathf.Min(p.radius * 0.45f, 0.004f + 0.0025f * f2));   // flattened, never cut through
            body.Paint(p, skin, R * 1.2f, 0, 1f);
            body.Paint(p, skin, R * 1.7f, 1, 0.5f);
            // burst lacerations: the skin splits in a star across the flattened spot
            for (int k = 0; k < 2; k++)
            {
                Vector3 tg = Vector3.Cross(n, Random.onUnitSphere).normalized;
                float w = Mathf.Min(0.006f + 0.001f * f2, 0.016f), len = Mathf.Min(0.03f + 0.004f * f2, p.radius * 1.5f);
                Vector3 c = skin - n * w * 0.5f;
                p.grid.CarveTube(c - tg * len, c + tg * len, w, w * 0.5f, 0.8f, removed);
            }
            p.bleed = Mathf.Min(2f, p.bleed + 0.1f);
            if (p.IsTorso) p.artery = Mathf.Max(p.artery, Mathf.Clamp01(f2 / 40f));   // (bleeding inside: liver, spleen, aorta)
            if (p.id == Bone.Head) health.HurtBrain(Mathf.Clamp01(f2 / 25f));      // (skull fractured, then crushed)
        }

        // Past what a body holds together through (55 m/s: a skydiver tops out near there; only powers get past it):
        // the head and the trunk rupture, a limb that takes it is torn off at its joint, whole
        if (speed > 55f)
        {
            float force = Mathf.Clamp(1.2f + (speed - 55f) / 15f, 1.2f, 3f);
            if (p.IsTorso || p.id == Bone.Head)
            {
                BlastWound(p, p.World(p.AxisPoint(skin)), into, force);
                health.Blast(p, wp, force);
            }
            else if (p.joint != null && !p.severed) health.SeverBySlam(p);
        }

        // the ground around him: a splash that grows with how hard he hit
        if (speed > 10f) GBurst(wp - up * 0.02f, Mathf.Min(0.08f + 0.02f * (speed - 10f), 1.8f), Mathf.Clamp01((speed - 10f) / 25f));
    }

    // ------------------------------------------------------------------ big hits: blown open
    public void BlastWound(BonePart p, Vector3 point, Vector3 dir, float force)
    {
        if (p.grid == null) return;
        using var perf = PerfLog.Section("Big hit: blown open (all of it)");
        Vector3 dl = p.t.InverseTransformDirection(dir).normalized;
        Vector3 l = p.Local(point);
        removed.Clear();
        if (p.id == Bone.Head && force > 1.2f)
        {
            // the head bursts: most of it goes, the back of the skull and the jaw hang on
            Vector3 c = new Vector3(0, 12.6f * HumanBody.P, 0) + dl * 0.03f;
            p.grid.CarveTube(c, c, 0.15f, 0.15f, 1.2f, removed);
            body.Paint(p, c, 0.19f, 0, 1f);
            for (int i = 0; i < 90 * bloodAmount; i++) GDrop(p.World(c), dir * Random.Range(1f, 5f) + Random.insideUnitSphere * 4f, Random.Range(0.01f, 0.025f));
            stumps.Add(new Stump { p = p, t = p.t, rb = p.rb, local = c - dl * 0.05f, nLocal = Vector3.up, pumped = true });
            health.Die("Head blown apart");
            return;
        }
        float R = Mathf.Min(0.045f + 0.045f * force, p.radius * 2.2f);
        Vector3 c0 = l + dl * R * 0.35f;
        using (PerfLog.Section("Big hit: carving the hole"))
        {
            p.grid.CarveTube(c0, c0, R, R, 1f, removed);
            // a few smaller bites around the edge so it isn't a neat ball
            for (int i = 0; i < 3; i++) { Vector3 c = c0 + Random.insideUnitSphere * R * 0.9f; float r = R * Random.Range(0.35f, 0.6f); p.grid.CarveTube(c, c, r, r, 1f, removed); }
        }
        using (PerfLog.Section("Big hit: blood and bruising soaked in"))
        {
            body.Paint(p, l, R * 1.25f, 0, 1f);
            body.Paint(p, l, R * 1.6f, 1, 0.3f);
        }
        wounds.Add(new Wound { p = p, local = c0, nLocal = -dl, size = R });
        using (PerfLog.Section("Big hit: blood drops thrown"))
            for (int i = 0; i < 45 * bloodAmount; i++) GDrop(point, dir * Random.Range(1f, 4f) + Random.insideUnitSphere * 3f, Random.Range(0.009f, 0.022f));
        using (PerfLog.Section("Big hit: does the limb break (and splitting it)")) CheckBreak(p);
    }

    // ------------------------------------------------------------------ coming apart
    // shot or blown nearly through? then it breaks there
    void CheckBreak(BonePart p)
    {
        if (p.IsTorso || p.id == Bone.Head || p.grid == null) return;
        if (health != null && health.Impacting) return;   // (a landing crushes and splits a limb, it doesn't tear it apart)
        float t = p.grid.BrokenAt();
        if (t < 0f) return;
        bool small = p.id == Bone.HandL || p.id == Bone.HandR || p.id == Bone.FootL || p.id == Bone.FootR;
        if (small || t < 0.22f) { if (p.joint != null) health.Sever(p); return; }   // tears off at the joint
        Split(p, t);
    }

    // the far end of a limb breaks away as its own piece, taking anything attached below it
    void Split(BonePart p, float t)
    {
        Prim m = p.grid.main;
        Vector3 ax = (m.b - m.a).normalized, at = Vector3.Lerp(m.a, m.b, t);
        var far = p.grid.Clone();
        far.CarvePlane(at - ax * 0.003f, -ax, 1f, null);   // the piece keeps only what's past the break
        p.grid.CarvePlane(at + ax * 0.003f, ax, 1f, null); // and he keeps only what's before it

        var go = new GameObject(p.id + " (torn off)");
        go.transform.SetPositionAndRotation(p.t.position, p.t.rotation);
        var mesh = new Mesh(); mesh.MarkDynamic(); far.Mesh(mesh, p.id);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = body.lostLook != null ? body.lostLook : body.Material;
        if (p.block != null) mr.SetPropertyBlock(p.block);
        var cap = go.AddComponent<CapsuleCollider>();
        cap.direction = 1; cap.center = (at + m.b) * 0.5f; cap.radius = p.radius * 0.85f; cap.height = (m.b - at).magnitude + cap.radius * 2f;
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = Mathf.Max(0.2f, p.mass * (1f - t));
        rb.linearVelocity = p.rb.linearVelocity; rb.angularVelocity = p.rb.angularVelocity;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        go.AddComponent<GorePiece>();
        go.AddComponent<CorpseFreeze>();   // settles, then freezes
        go.AddComponent<Melt>().ooze = body.lostLook != null;   // with Regeneration (or as Ooze's goo): melts away

        // whatever hung off the end now hangs off the piece
        foreach (var c in p.children)
        {
            if (c.joint == null) continue;
            c.joint.connectedBody = rb;
            body.MarkSevered(c);
        }
        // what's left of the limb on him
        if (p.col is CapsuleCollider pc) { pc.center = (m.a + at) * 0.5f; pc.height = (at - m.a).magnitude + pc.radius * 2f; }
        p.b = at;
        p.cut = true; p.cutPoint = at; p.cutAxis = ax;   // regeneration never grows past here
        health.Torn(p);

        stumps.Add(new Stump { p = p, t = p.t, rb = p.rb, local = at, nLocal = ax, pumped = true });
        stumps.Add(new Stump { t = go.transform, rb = rb, local = at, nLocal = -ax, pumped = false });
        body.Paint(p, at, p.radius * 1.3f, 0, 0.3f);
        for (int i = 0; i < 30 * bloodAmount; i++) GDrop(p.World(at), p.t.TransformDirection(ax) * Random.Range(-2f, 2f) + Random.insideUnitSphere * 2f, Random.Range(0.009f, 0.02f));
        TearOpen(p.t, p.rb, at, ax, go.transform, rb, at, -ax, p.radius);
    }

    // a limb coming off: what was inside it comes out all at once. A burst of blood both ways from the break (big
    // globs and a fine spray), a splash on the floor under it, and both ends start gushing.
    void TearOpen(Transform bodyT, Rigidbody bodyRb, Vector3 bodyLocal, Vector3 bodyN, Transform pieceT, Rigidbody pieceRb, Vector3 pieceLocal, Vector3 pieceN, float radius)
    {
        Vector3 at = bodyT.TransformPoint(bodyLocal), n = bodyT.TransformDirection(bodyN);
        Vector3 v = bodyRb != null ? bodyRb.linearVelocity : Vector3.zero;
        float big = Mathf.Clamp(radius / 0.05f, 0.6f, 1.6f);   // (a thigh holds far more than a forearm)
        int n1 = Mathf.RoundToInt(110 * big * bloodAmount);
        for (int i = 0; i < n1; i++)
        {
            Vector3 dir = (Random.value < 0.5f ? n : -n) * Random.Range(0.5f, 1f) + Random.insideUnitSphere * 0.9f;
            float size = Random.value < 0.15f ? Random.Range(0.025f, 0.04f) : Random.Range(0.01f, 0.022f);
            GDrop(at + Random.insideUnitSphere * radius * 0.5f, dir * Random.Range(1.5f, 5.5f) + Vector3.up * Random.Range(0f, 1.5f) + v, size);
        }
        for (int i = 0; i < 40 * bloodAmount; i++) GDrop(at, Random.onUnitSphere * Random.Range(3f, 8f) + v, Random.Range(0.003f, 0.007f));   // (mist)
        // what pours straight down onto the floor under the break
        GSeep(at, 220f * big * bloodAmount);
        if (!Goo)
        {
            gushes.Add(new Gush { t = bodyT, rb = bodyRb, local = bodyLocal, nLocal = bodyN, pumped = true, rate = 110f * big, speed = 3.5f, life = 9f });
            if (pieceT != null) gushes.Add(new Gush { t = pieceT, rb = pieceRb, local = pieceLocal, nLocal = pieceN, pumped = false, rate = 80f * big, speed = 1.2f, life = 5f });
        }
    }

    void RunGushes(float dt, float pump, bool alive)
    {
        for (int i = gushes.Count - 1; i >= 0; i--)
        {
            var g = gushes[i];
            g.age += dt;
            if (g.t == null || !g.t.gameObject.activeInHierarchy || g.age > g.life) { gushes.RemoveAt(i); continue; }
            float ease = Mathf.Exp(-g.age / (g.life * 0.35f));
            float beat = 1f;
            if (g.pumped)
            {
                // his heart: a hard push each beat, a weaker flow between (none once it's stopped: then it just drains)
                float ph = Mathf.Repeat(Time.time * health.HeartRate / 60f, 1f);
                beat = alive ? 0.35f + 1.6f * Mathf.Exp(-ph * 9f) : 0.25f;
            }
            float want = g.rate * ease * beat * bloodAmount * (g.pumped && alive ? Mathf.Clamp(pump, 0.6f, 2f) : 1f) * dt + g.carry;
            int n = Mathf.FloorToInt(want); g.carry = want - n;
            if (n <= 0) continue;
            Vector3 wp = g.t.TransformPoint(g.local), wn = g.t.TransformDirection(g.nLocal);
            Vector3 v = g.rb != null ? g.rb.linearVelocity : Vector3.zero;
            float sp = g.speed * (0.4f + 0.6f * ease) * (g.pumped ? beat : 1f);
            for (int k = 0; k < n; k++)
                GDrop(wp + wn * 0.01f + Random.insideUnitSphere * 0.01f, wn * sp * Random.Range(0.7f, 1.15f) + Random.insideUnitSphere * 0.35f + v, Random.Range(0.009f, 0.02f));
        }
    }

    // after a part comes off at its joint: both ends become raw cut faces, and the body side pumps
    public void Stumps(BonePart child)
    {
        var parent = child.parent;
        if (parent == null || child.grid == null) return;
        Vector3 ax = child.Axis;
        Vector3 jointW = child.World(child.a), axisW = child.t.TransformDirection(ax);
        removed.Clear();
        // the part that came off: everything on the body side of the joint goes, showing the inside of the limb
        child.grid.CarvePlane(child.a + ax * 0.012f, -ax, 1f, removed);
        // the body side: a torn socket where it was attached
        Vector3 pl = parent.Local(jointW);
        if (parent.grid != null) parent.grid.CarveTube(pl, pl, child.radius * 0.9f, child.radius * 0.9f, 1f, removed);
        body.Paint(child, child.a + ax * 0.02f, child.radius * 1.2f, 0, 0.28f);   // a wet film, so the cut still shows bone, muscle and fat
        body.Paint(parent, pl, child.radius * 1.2f, 0, 0.35f);
        stumps.Add(new Stump { p = child, t = child.t, rb = child.rb, local = child.a + ax * 0.012f, nLocal = -ax, pumped = false });
        stumps.Add(new Stump { p = parent, t = parent.t, rb = parent.rb, local = pl, nLocal = parent.t.InverseTransformDirection(axisW).normalized, pumped = true });
        for (int i = 0; i < 30 * bloodAmount; i++) GDrop(jointW, axisW * Random.Range(-1f, 1f) * 2f + Random.insideUnitSphere * 2f, Random.Range(0.009f, 0.02f));
        TearOpen(parent.t, parent.rb, pl, parent.t.InverseTransformDirection(axisW).normalized, child.t, child.rb, child.a + ax * 0.012f, -ax, child.radius);
    }

    // ------------------------------------------------------------------ friction burns
    // Dragged or sliding along the ground, the skin takes it: first it reddens and bruises, then (faster, harder) it
    // scrapes raw in a graze along the way he slid. Walking on his feet is fine.
    [Header("Friction")]
    [Tooltip("How easily sliding along the ground bruises and grazes him (0 = never)")] [Range(0f, 3f)] public float frictionBurns = 1f;
    readonly Dictionary<BonePart, float> rubbed = new Dictionary<BonePart, float>();
    readonly Dictionary<BonePart, float> lastRub = new Dictionary<BonePart, float>();

    PowerDensity density; float sparkCarry;
    public void Rub(BonePart p, Collision c)
    {
        if (frictionBurns <= 0f || p.grid == null || c.contactCount == 0) return;
        if (Time.time < p.rubberUntil) return;   // Elastic: a stretched arm dragging along
        if (c.rigidbody != null && !c.rigidbody.isKinematic && c.rigidbody.mass < p.mass * 0.5f) return;   // light loose things don't count
        var motion = GetComponent<HumanMotion>();
        bool foot = p.id == Bone.FootL || p.id == Bone.FootR;
        if (foot && !p.severed && motion != null && motion.state == HumanMotion.State.Standing) return;   // walking on his soles
        float now = Time.time;
        float dt = lastRub.TryGetValue(p, out float t) ? Mathf.Min(0.2f, now - t) : 0.06f;
        if (lastRub.ContainsKey(p) && dt < 0.06f) return;
        lastRub[p] = now;

        var cp = c.GetContact(0);
        Vector3 n = cp.normal; if (Vector3.Dot(n, p.t.position - cp.point) < 0f) n = -n;   // from the ground into him
        Vector3 v = p.rb.GetPointVelocity(cp.point) - (c.rigidbody != null ? c.rigidbody.GetPointVelocity(cp.point) : Vector3.zero);
        Vector3 along = v - n * Vector3.Dot(v, n);
        float slide = along.magnitude;
        if (slide < 0.5f) { if (rubbed.TryGetValue(p, out float r0)) rubbed[p] = Mathf.Max(0f, r0 - dt * 0.5f); return; }
        float press = Mathf.Clamp(c.impulse.magnitude / Mathf.Max(1e-4f, Time.fixedDeltaTime) / Mathf.Max(0.1f, p.mass * -Physics.gravity.y), 0.2f, 4f);
        // metal scraping along: sparks. Density's iron (more with every Iron level), or Regeneration's hardened armour
        // where it's rubbing (more the harder it is, fewer than iron)
        if (slide > 1f)
        {
            if (density == null) density = GetComponent<PowerDensity>();
            float iron = density != null ? density.SparkMetal : 0f;
            float armour = Mathf.Clamp01((p.grid.ToughAt(p.Local(cp.point)) - 1f) / (HumanRegen.MaxTough - 1f)) * 0.45f;
            float metal = Mathf.Max(iron, armour);
            // ...only off what sparks: steel and rock the most, concrete and brick some, asphalt a little, nothing off
            // soil, grass, sand, snow, wood or plaster (Matter)
            if (metal > 0.01f) metal *= Matter.SparkFactor(Matter.At(c.collider, cp.point, -n));
            if (metal > 0.01f)
            {
                float want = metal * Mathf.Min(slide, 12f) * press * 1.44f * Mathf.Max(dt, 0.06f) * 10f + sparkCarry;   // (40% fewer than build 161)
                int count = Mathf.FloorToInt(want); sparkCarry = want - count;
                Sparks.Scrape(cp.point, n, along, Mathf.Min(count, 60));
            }
        }
        float heat = slide * press * frictionBurns * dt;
        float total = (rubbed.TryGetValue(p, out float r) ? r : 0f) + heat;
        rubbed[p] = total;

        Vector3 lp = p.Local(cp.point), outward = p.t.InverseTransformDirection(-n).normalized;
        Vector3 skin = p.grid.SurfaceFrom(lp, outward);
        // a red, bruised patch where it's rubbing
        float bruise = Mathf.Clamp01(heat * 0.8f + total * 0.05f);
        if (bruise > 0.08f) body.Paint(p, skin, Mathf.Lerp(0.02f, 0.045f, Mathf.Clamp01(total / 3f)), 1, bruise);
        // fast and hard: the skin scrapes off in a graze along the way he's sliding
        if (heat > 0.35f && total > 0.6f)
        {
            Vector3 dir = p.t.InverseTransformDirection(along.normalized);
            float depth = Mathf.Clamp(heat * 0.004f, 0.003f, total > 4f && heat > 1.2f ? 0.012f : 0.007f);   // deep road rash only when it's bad
            float R = 0.03f, len = Mathf.Clamp(slide * 0.02f, 0.015f, 0.06f);
            Vector3 c0 = skin + outward * (R - depth);
            p.grid.MarkGraze((c0 - dir * len + c0) * 0.5f, R + len);   // grazes heal without making armour
            if (p.grid.CarveTube(c0 - dir * len, c0, R, R, 0.6f, null) > 0)
            {
                body.Paint(p, skin, 0.035f, 0, 0.5f);
                p.bleed = Mathf.Min(1f, p.bleed + 0.01f);
                if (!health.IsDead) health.Wound(p, 0.5f, DamageKind.Blunt);
            }
        }
    }

    // ------------------------------------------------------------------ healing (regeneration)
    // forgets the wounds on a part that have closed up (they stop dripping and trickling), returns how many are still open
    public int OpenWounds(BonePart p)
    {
        if (p.grid == null) return 0;
        int open = 0;
        for (int i = wounds.Count - 1; i >= 0; i--)
        {
            var w = wounds[i]; if (w.p != p) continue;
            if (p.grid.Sample(w.local - w.nLocal * 0.008f) < 0f) { wounds.RemoveAt(i); continue; }   // solid just under where it was: closed
            open++;
        }
        for (int i = stumps.Count - 1; i >= 0; i--)
        {
            var s = stumps[i]; if (s.p != p || !s.pumped) continue;
            if (p.grid.Sample(s.local - s.nLocal * 0.008f) < 0f) { stumps.RemoveAt(i); continue; }
            open++;
        }
        return open;
    }

    // the open wounds on a part (local position, and how far round them blood stays): regeneration cleans the rest
    public void WoundSpots(BonePart p, List<Vector4> spots)
    {
        foreach (var w in wounds) if (w.p == p) { Vector3 l = w.local; spots.Add(new Vector4(l.x, l.y, l.z, w.size + 0.035f)); }
        foreach (var s in stumps) if (s.p == p && s.pumped) { Vector3 l = s.local; spots.Add(new Vector4(l.x, l.y, l.z, p.radius + 0.03f)); }
    }

    // ------------------------------------------------------------------ bleeding over time
    void Update()
    {
        using var perf = PerfLog.Time(this, "Update");
        if (body.parts == null) return;
        float dt = Time.deltaTime;
        float pump = health.IsDead || health.CardiacArrest ? 0.1f : Mathf.Clamp(health.HeartRate / 70f, 0.3f, 2.2f);
        bool alive = !health.IsDead && !health.CardiacArrest;

        // drips from open wounds
        foreach (var w in wounds)
        {
            if (w.p.t == null || !w.p.t.gameObject.activeInHierarchy) continue;
            int onPart = 0; foreach (var o in wounds) if (o.p == w.p) onPart++;
            float rate = (w.p.bleed + w.p.artery * 0.5f) / onPart * 30f * pump * bloodAmount;   // drops a second
            // lying still, the blood also runs off him onto the floor under the wound: a pool spreads there
            if (w.p.rb != null && w.p.rb.linearVelocity.sqrMagnitude < 0.16f)
            {
                w.seep += (w.p.bleed + w.p.artery) / onPart * 6f * pump * bloodAmount * dt;   // (ml)
                if (w.seep > 3f) { GSeep(w.p.World(w.local), w.seep); w.seep = 0f; }
            }
            if (Random.value < rate * dt)
            {
                Vector3 wp = w.p.World(w.local), wn = w.p.t.TransformDirection(w.nLocal);
                GDrop(wp + wn * 0.008f, wn * Random.Range(0.05f, 0.4f) + w.p.rb.linearVelocity, Random.Range(0.007f, 0.014f));
            }
        }

        // stumps: arteries spurt with each heartbeat, pieces that came off just drain
        foreach (var s in stumps)
        {
            if (s.t == null || s.rb == null || !s.t.gameObject.activeInHierarchy) continue;
            s.age += dt;
            Vector3 wp = s.t.TransformPoint(s.local), wn = s.t.TransformDirection(s.nLocal);
            float artery = s.p != null ? s.p.artery : 0f;
            if (s.pumped && alive && artery > 0.05f)
            {
                s.beat += dt * health.HeartRate / 60f;
                if (s.beat >= 1f)
                {
                    s.beat -= 1f;
                    int n = Mathf.RoundToInt(Random.Range(7, 13) * artery * bloodAmount);
                    float sp = Mathf.Lerp(0.8f, 3.2f, artery) * Mathf.Clamp01(1f - health.BloodLossShare * 1.6f);
                    for (int i = 0; i < n; i++) GDrop(wp + wn * 0.01f, wn * sp * Random.Range(0.7f, 1.1f) + Random.insideUnitSphere * 0.25f + s.rb.linearVelocity, Random.Range(0.008f, 0.016f));
                }
            }
            else if (s.age < 25f && Random.value < (s.pumped ? 6f * pump : 8f * Mathf.Exp(-s.age / 8f)) * dt * bloodAmount)
                GDrop(wp + wn * 0.01f, wn * 0.2f + s.rb.linearVelocity, Random.Range(0.007f, 0.014f));
            // a stump lying still empties onto the floor: a pool spreads under it
            if (s.rb.linearVelocity.sqrMagnitude < 0.16f && s.age < 90f)
            {
                s.seep += (s.pumped && alive ? 4f + 14f * artery * pump : 6f * Mathf.Exp(-s.age / 20f)) * bloodAmount * dt;
                if (s.seep > 3f) { GSeep(wp, s.seep); s.seep = 0f; }
            }
        }

        // wounds start trickles, more the harder they bleed
        foreach (var w in wounds)
        {
            if (w.p.t == null || w.p.grid == null || !w.p.t.gameObject.activeInHierarchy) continue;
            float flow = w.p.bleed + w.p.artery;
            if (Dry || flow < 0.01f || Time.time < w.nextTrickle || trickles.Count >= MaxTrickles) continue;
            w.nextTrickle = Time.time + Random.Range(0.6f, 1.4f) / Mathf.Clamp(flow * 3f * pump, 0.2f, 6f);
            // each one sets off from somewhere around the edge of the wound
            Vector3 start = w.p.grid.Snap(w.local + Random.insideUnitSphere * (w.size + Random.Range(0.006f, 0.02f)));
            trickles.Add(new Trickle { p = w.p, pos = start, spread = Random.onUnitSphere, flow = Mathf.Clamp(flow, 0.3f, 1.5f), life = Random.Range(2.5f, 7f), wobble = Random.value * 100f, speed = Random.Range(0.02f, 0.06f) });
        }
        RunTrickles(dt);
        RunGushes(dt, pump, alive);
    }

    void RunTrickles(float dt)
    {
        for (int i = trickles.Count - 1; i >= 0; i--)
        {
            var tr = trickles[i];
            var g = tr.p.grid;
            if (tr.p.t == null || g == null || tr.life <= 0f || !g.Inside(tr.pos) || !tr.p.t.gameObject.activeInHierarchy) { trickles.RemoveAt(i); continue; }
            tr.life -= dt;
            Vector3 n = g.Normal(tr.pos);
            Vector3 down = tr.p.t.InverseTransformDirection(Vector3.down);
            // facing the ground: it gathers and drips off
            if (Vector3.Dot(n, down) > 0.75f)
            {
                GDrop(tr.p.World(tr.pos) + tr.p.t.TransformDirection(n) * 0.006f, tr.p.rb.linearVelocity, Random.Range(0.007f, 0.013f));
                trickles.RemoveAt(i); continue;
            }
            Vector3 slide = down - n * Vector3.Dot(down, n);
            // on a surface facing up it spreads out from the wound until it finds a way down the side
            Vector3 flat = tr.spread - n * Vector3.Dot(tr.spread, n);
            slide = slide * Mathf.Clamp01(slide.magnitude * 3f) + flat.normalized * (1f - Mathf.Clamp01(slide.magnitude * 3f));
            if (slide.sqrMagnitude < 1e-6f) { tr.life -= dt * 2f; continue; }
            slide.Normalize();
            // side to side wander, like a real run of blood
            Vector3 side = Vector3.Cross(n, slide);
            float wander = (VoxelGrid.Noise(new Vector3(tr.wobble, tr.life * 4f, 0f)) - 0.5f) * 2f;
            float step = tr.speed * Mathf.Lerp(0.5f, 1.2f, tr.flow) * dt;
            Vector3 next = g.Snap(tr.pos + (slide + side * wander).normalized * step);
            body.Streak(tr.p, tr.pos, next, 0.005f + 0.002f * tr.flow, 0, 0.9f);
            tr.pos = next;
            tr.flow = Mathf.Max(0.15f, tr.flow - dt * 0.1f);
        }
    }

    static Mesh cube;
    public static Mesh CubeMesh()
    {
        if (cube != null) return cube;
        var V = new List<Vector3>(); var C = new List<Color>(); var T = new List<int>(); var N = new List<Vector3>();
        Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        foreach (var d in dirs)
        {
            Vector3 u = Mathf.Abs(d.y) > 0.5f ? Vector3.right : Vector3.up, w = Vector3.Cross(d, u);
            int k = V.Count;
            V.Add((d - u - w) * 0.5f); V.Add((d + u - w) * 0.5f); V.Add((d + u + w) * 0.5f); V.Add((d - u + w) * 0.5f);
            for (int i = 0; i < 4; i++) { C.Add(Color.white); N.Add(d); }
            T.Add(k); T.Add(k + 1); T.Add(k + 2); T.Add(k); T.Add(k + 2); T.Add(k + 3);
        }
        cube = new Mesh { name = "Gore Cube" };
        cube.vertices = V.ToArray(); cube.colors = C.ToArray(); cube.normals = N.ToArray(); cube.triangles = T.ToArray();
        cube.RecalculateBounds();
        return cube;
    }
}

// a piece of limb that broke away
public class GorePiece : MonoBehaviour { }

// Blood drops fly as little round drops. Landing on him they soak in (and can run down him). Landing on the ground
// they're painted into the ground's blood map (it follows you about, so there's blood wherever you are): a soft splat
// with ragged edges. Landing on anything else that stands still (walls, the buildings' floors and furniture, rocks,
// trees) they leave a stain there (BloodDecal.shader). Where blood keeps landing in one spot (a body lying still, a
// stump dripping) it gathers into a pool that spreads with how much blood has run into it. Fresh blood is bright and
// wet; over a few minutes it darkens and dulls. Stepping through it leaves bloody footprints.
public class BloodFX : MonoBehaviour
{
    // a drop is just data: they're all drawn together in one go with GPU instancing (no GameObjects to move about)
    class D { public Vector3 pos, vel, scale; public Quaternion rot; public float size; public bool live, goo; }
    // bodies bleeding slime instead of blood right now (Ooze, liquid): their own wounds throw green goo drops (see
    // HumanGore.GDrop), which leave small slime puddles where they land instead of blood
    public static readonly List<HumanBody> GooBodies = new List<HumanBody>();
    public static Color GooDrop = new Color(0.03f, 0.6f, 0.03f);

    static BloodFX inst;
    readonly List<D> drops = new List<D>();
    readonly Stack<D> spare = new Stack<D>();   // drops that landed, ready to use again (no hunting through the list for one)
    const int MaxDrops = 1200;
    public static readonly Color Fresh = new Color(0.42f, 0.015f, 0.02f);   // his blood's colour (fresh, wet)
    public static Color DropColour = Fresh;    // Stronger turns his blood into the grey-to-black hardening fluid
    static Mesh dropMesh;
    // how much blood each drop stands for (a drop of about a centimetre carries a few millilitres: what a wound really
    // loses, so pools grow at a believable rate)
    const float DropVolume = 4f;

    // the ground paint: one texture laid over the floor from above, following the camera (it shifts its contents when
    // you've moved far enough, so nothing you've just bled on disappears). Normally it lives on the graphics card and every
    // splat is drawn straight into it. If the splat shader can't be found it falls back to painting bytes on the processor.
    public const int Res = 2048;
    public const float Size = 42f;                 // metres across
    Vector2 origin = new Vector2(-Size / 2f, -Size / 2f);
    bool gpu;
    // processor fallback
    Texture2D map; Unity.Collections.NativeArray<byte> px; bool mapDirty; float applyT;   // one byte a texel: how much blood
    // graphics card path
    RenderTexture rt, rtSpare; Material splatMat; Mesh splatMesh, shiftQuad; UnityEngine.Rendering.CommandBuffer cmd;
    readonly List<Vector3> sv = new List<Vector3>(); readonly List<Vector4> sa = new List<Vector4>(), sb = new List<Vector4>(); readonly List<int> si = new List<int>();
    const int MaxSplatsPerFrame = 8000;
    // a small copy of the map kept on the processor, only so WetAt (wet feet) can ask how bloody the floor is
    const int WetRes = 512;
    byte[] wet = new byte[WetRes * WetRes], wetSpare = new byte[WetRes * WetRes];

    static BloodFX Get()
    {
        if (inst == null) inst = new GameObject("Blood").AddComponent<BloodFX>();
        return inst;
    }
    public static void Ensure() => Get();

    public static void Drop(Vector3 pos, Vector3 vel, float size, bool goo = false) => Get().Add(pos, vel, size, goo);
    public static void Splat(Vector3 pos, Vector3 normal, float size) => Get().Land(pos, normal, null, size, 0f);
    // a big splash of blood across the ground: a smear where he hit, and drops thrown out low from that spot that land
    // around it (what they leave builds the splatter and the pool, so nothing appears that didn't fly there).
    // Gives back how much blood that was (ml).
    public static float Burst(Vector3 at, float radius, float strength)
    {
        var b = Get();
        float smear = Mathf.Clamp(radius * 0.25f, 0.02f, 0.15f), ml = smear * smear * 600f;
        b.PaintR(at, smear, 1f);
        int n = Mathf.RoundToInt(Mathf.Min(8f + radius * 40f * (0.4f + strength), 90f));
        for (int i = 0; i < n; i++)
        {
            Vector2 o = Random.insideUnitCircle.normalized;
            Vector3 d = new Vector3(o.x, 0f, o.y);
            float up = Random.Range(0.6f, 2f), reach = radius * 1.2f * Mathf.Sqrt(Random.value) + 0.05f;
            float size = Random.Range(0.006f, 0.016f);
            b.Add(at + d * 0.05f + Vector3.up * 0.04f, d * (reach * 9.81f / (2f * up)) + Vector3.up * up, size, false);
            ml += size * size * size * 524000f * DropVolume;
        }
        return ml;
    }

    void Awake()
    {
        var sh = Shader.Find("Hidden/HumanSplat");
        gpu = sh != null && sh.isSupported && SystemInfo.supportsRenderTextures;
        Texture tex;
        if (gpu)
        {
            var fmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8) ? RenderTextureFormat.R8 : RenderTextureFormat.ARGB32;
            rt = NewMap(fmt, "Blood map"); rtSpare = NewMap(fmt, "Blood map (shifting)");
            splatMat = new Material(sh) { name = "Blood splats" };
            splatMesh = new Mesh { name = "Blood splats" }; splatMesh.MarkDynamic();
            cmd = new UnityEngine.Rendering.CommandBuffer { name = "Blood splats" };
            cmd.SetRenderTarget(rt); cmd.ClearRenderTarget(false, true, Color.clear);
            cmd.SetRenderTarget(rtSpare); cmd.ClearRenderTarget(false, true, Color.clear);
            Graphics.ExecuteCommandBuffer(cmd); cmd.Clear();
            tex = rt;
        }
        else
        {
            Debug.LogWarning("BloodFX: Hidden/HumanSplat shader not found (put HumanSplat.shader next to HumanLowPoly.shader / in Resources). Painting floor blood on the processor instead.");
            // one channel (blood amount), written straight into the texture
            map = new Texture2D(Res, Res, TextureFormat.R8, false);
            map.wrapMode = TextureWrapMode.Clamp; map.filterMode = FilterMode.Bilinear;
            px = map.GetRawTextureData<byte>();
            for (int i = 0; i < px.Length; i++) px[i] = 0;
            map.Apply(false);
            tex = map;
        }
        // centred where the camera is now (the arena's middle if there's none yet)
        var cam = Camera.main;
        if (cam != null) origin = Snap(new Vector2(cam.transform.position.x, cam.transform.position.z) - Vector2.one * (Size / 2f));
        Shader.SetGlobalTexture("_HL_Blood", tex);
        Shader.SetGlobalVector("_HL_BloodRect", new Vector4(origin.x, origin.y, Size, Size));
        Shader.SetGlobalFloat("_HL_BloodOn", 1f);
        for (int b = 0; b < Batches; b++) { decalProps[b] = new MaterialPropertyBlock(); decalM[b] = new Matrix4x4[1023]; decalI[b] = new Vector4[1023]; }
        cmds = new Unity.Collections.NativeArray<RaycastCommand>(MaxDrops, Unity.Collections.Allocator.Persistent);
        hits = new Unity.Collections.NativeArray<RaycastHit>(MaxDrops, Unity.Collections.Allocator.Persistent);
    }
    RenderTexture NewMap(RenderTextureFormat fmt, string nm)
    {
        var r = new RenderTexture(Res, Res, 0, fmt, RenderTextureReadWrite.Linear) { name = nm, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, useMipMap = false };
        r.Create();
        return r;
    }

    void OnDestroy()
    {
        Shader.SetGlobalFloat("_HL_BloodOn", 0f);
        if (rt != null) rt.Release();
        if (rtSpare != null) rtSpare.Release();
        cmd?.Release();
        if (cmds.IsCreated) cmds.Dispose();
        if (hits.IsCreated) hits.Dispose();
        if (decalMat != null) Destroy(decalMat);
        groundCache.Clear();
    }

    // ------------------------------------------------------------------ the map follows the camera
    // (shifted by a whole number of the small copy's texels, so the map and the copy move together exactly)
    const int Step = Res / WetRes;
    static Vector2 Snap(Vector2 o) { float t = Size / Res * Step; return new Vector2(Mathf.Round(o.x / t) * t, Mathf.Round(o.y / t) * t); }
    void Follow()
    {
        var cam = Camera.main; if (cam == null) return;
        Vector2 c = new Vector2(cam.transform.position.x, cam.transform.position.z), mid = origin + Vector2.one * (Size / 2f);
        if (Mathf.Abs(c.x - mid.x) < Size * 0.22f && Mathf.Abs(c.y - mid.y) < Size * 0.22f) return;
        Vector2 o2 = Snap(c - Vector2.one * (Size / 2f));
        int dx = Mathf.RoundToInt((o2.x - origin.x) / Size * Res), dz = Mathf.RoundToInt((o2.y - origin.y) / Size * Res);
        if (dx == 0 && dz == 0) return;
        if (gpu) FlushSplats();   // (this frame's splats go where they were meant to first)
        // the part both maps share, copied across (texel x in the old map is x - dx in the new)
        int sx0 = Mathf.Max(0, dx), sz0 = Mathf.Max(0, dz), w = Res - Mathf.Abs(dx), h = Res - Mathf.Abs(dz);
        int tx0 = Mathf.Max(0, -dx), tz0 = Mathf.Max(0, -dz);   // (the processor copy's rows: row z is z in the world)
        if (gpu)
        {
            // (drawn the same way the splats are, through the splat shader's second pass: a quad over the whole map)
            if (shiftQuad == null)
            {
                shiftQuad = new Mesh { name = "Blood map shift" };
                shiftQuad.vertices = new[] { new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 1, 0), new Vector3(1, 0, 0) };
                shiftQuad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                shiftQuad.bounds = new Bounds(new Vector3(0.5f, 0.5f, 0f), new Vector3(4f, 4f, 2f));
            }
            rt.filterMode = FilterMode.Point;   // (whole texels: no blur from shifting)
            cmd.Clear();
            cmd.SetRenderTarget(rtSpare);
            cmd.ClearRenderTarget(false, true, Color.clear);
            cmd.SetViewProjectionMatrices(Matrix4x4.identity, GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(0f, 1f, 0f, 1f, -1f, 1f), true));
            cmd.SetGlobalTexture("_ShiftSrc", rt);
            cmd.SetGlobalVector("_Shift", new Vector4((float)dx / Res, (float)dz / Res, 0f, 0f));
            cmd.DrawMesh(shiftQuad, Matrix4x4.identity, splatMat, 0, 1);
            Graphics.ExecuteCommandBuffer(cmd); cmd.Clear();
            rt.filterMode = FilterMode.Bilinear;
            (rt, rtSpare) = (rtSpare, rt);
            Shader.SetGlobalTexture("_HL_Blood", rt);
        }
        else
        {
            var copy = new byte[Res * Res];
            for (int z = 0; z < h; z++) for (int x = 0; x < w; x++) copy[(tz0 + z) * Res + tx0 + x] = px[(sz0 + z) * Res + sx0 + x];
            px.CopyFrom(copy); mapDirty = true;
        }
        // the small copy the same way
        int ddx = dx / Step, ddz = dz / Step, ww = WetRes - Mathf.Abs(ddx), wh = WetRes - Mathf.Abs(ddz);
        System.Array.Clear(wetSpare, 0, wetSpare.Length);
        for (int z = 0; z < wh; z++) for (int x = 0; x < ww; x++) wetSpare[(Mathf.Max(0, -ddz) + z) * WetRes + Mathf.Max(0, -ddx) + x] = wet[(Mathf.Max(0, ddz) + z) * WetRes + Mathf.Max(0, ddx) + x];
        (wet, wetSpare) = (wetSpare, wet);
        origin = o2;
        Shader.SetGlobalVector("_HL_BloodRect", new Vector4(origin.x, origin.y, Size, Size));
        // pools on the ground out of the map now are forgotten
        for (int i = pools.Count - 1; i >= 0; i--) if (pools[i].onMap && !OnMap(pools[i].at)) pools.RemoveAt(i);
    }
    bool OnMap(Vector3 p) => p.x >= origin.x && p.z >= origin.y && p.x < origin.x + Size && p.z < origin.y + Size;

    void Add(Vector3 pos, Vector3 vel, float size, bool goo)
    {
        D d;
        if (spare.Count > 0) d = spare.Pop();
        else
        {
            if (drops.Count >= MaxDrops) return;
            d = new D();
            drops.Add(d);
        }
        d.pos = pos; d.vel = vel; d.size = size; d.live = true; d.goo = goo;
        d.rot = Quaternion.identity; d.scale = Vector3.one * size;
    }

    Material dropMat, gooMat;
    readonly Matrix4x4[] dropMatrices = new Matrix4x4[MaxDrops], gooMatrices = new Matrix4x4[MaxDrops];

    // every live drop in a few draws (and the goo ones in another)
    void DrawDrops()
    {
        int n = 0, g = 0;
        foreach (var d in drops)
        {
            if (!d.live) continue;
            if (d.goo) gooMatrices[g++] = Matrix4x4.TRS(d.pos, d.rot, d.scale * 1.3f);
            else dropMatrices[n++] = Matrix4x4.TRS(d.pos, d.rot, d.scale * 1.25f);
        }
        if (n == 0 && g == 0) return;
        if (dropMat == null)
        {
            dropMat = new Material(HumanBody.SharedMaterial()) { name = "Blood drops", enableInstancing = true };
            dropMat.SetFloat("_Decal", 1f);
        }
        if (gooMat == null)
        {
            gooMat = new Material(HumanBody.SharedMaterial()) { name = "Goo drops", enableInstancing = true };
            gooMat.SetFloat("_Decal", 1f);
        }
        dropMat.SetColor("_Tint", DropColour);
        gooMat.SetColor("_Tint", GooDrop);
        var bounds = new Bounds(Vector3.zero, Vector3.one * 4000f);
        var slime = SlimeLook.Mat;                       // slime drops: the one slime look if it's there
        for (int s = 0; s < n; s += 1023) Graphics.RenderMeshInstanced(new RenderParams(dropMat) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false, worldBounds = bounds }, DropMesh(), 0, dropMatrices, Mathf.Min(1023, n - s), s);
        for (int s = 0; s < g; s += 1023) Graphics.RenderMeshInstanced(new RenderParams(slime != null ? slime : gooMat) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false, worldBounds = bounds }, DropMesh(), 0, gooMatrices, Mathf.Min(1023, g - s), s);
    }

    // every flying drop's step this frame, checked for what it hits all at once on worker threads
    Unity.Collections.NativeArray<RaycastCommand> cmds; Unity.Collections.NativeArray<RaycastHit> hits;
    readonly List<D> moving = new List<D>(); readonly List<Vector3> nexts = new List<Vector3>();

    void Update()
    {
        using var perf = PerfLog.Time(this, "Update");
        Follow();
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        Vector3 g = Physics.gravity;
        moving.Clear(); nexts.Clear();
        var q = new QueryParameters(~0, false, QueryTriggerInteraction.Ignore, false);
        foreach (var d in drops)
        {
            if (!d.live) continue;
            d.vel += g * dt; d.vel *= 1f - 0.4f * dt;
            Vector3 next = d.pos + d.vel * dt, step = next - d.pos;
            float len = step.magnitude;
            cmds[moving.Count] = new RaycastCommand(d.pos, len > 1e-6f ? step / len : Vector3.down, q, len + 0.001f);
            CollisionBubbles.Ray(d.pos, len > 1e-6f ? step / len : Vector3.down, len + 0.01f);   // (a wall it's about to hit gets its colliders)
            moving.Add(d); nexts.Add(next);
        }
        if (moving.Count > 0)
        {
            RaycastCommand.ScheduleBatch(cmds.GetSubArray(0, moving.Count), hits.GetSubArray(0, moving.Count), 32, 1).Complete();
            for (int k = 0; k < moving.Count; k++)
            {
                var d = moving[k]; var h = hits[k];
                if (h.collider != null) { Hit(d, h); continue; }
                d.pos = nexts[k];
                // stretched a little along the way it's flying, like a real drop
                float sp = d.vel.magnitude;
                // (fast ones stretch out into streaks: a spurt reads as a stream, not beads)
                if (sp > 0.1f) { d.rot = Quaternion.LookRotation(d.vel); d.scale = new Vector3(d.size, d.size, d.size * Mathf.Clamp(1f + sp * 0.35f, 1f, 4f)); }
                if (d.pos.y < -50f) Kill(d);
            }
        }
        if (gpu) FlushSplats();
        else if (mapDirty && Time.time >= applyT) { map.Apply(false); mapDirty = false; applyT = Time.time + 0.1f; }
        RunRuns(dt);
        if (decalsDirty) BuildDecalBatches();
        Shader.SetGlobalFloat("_HL_Now", Time.time);
        DrawDrops();
        DrawDecals();
    }

    // a drop landed on something
    void Hit(D d, RaycastHit h)
    {
        var part = HumanBody.PartOf(h.collider);
        var hb = HumanBody.BodyOf(h.collider);
        if (d.goo)
        {
            // slime: no stain; now and then a little puddle on the ground
            if (part == null && h.normal.y > 0.5f && Random.value < 0.25f) HumanDebris.Slime(h.point + Vector3.up * 0.004f, d.size * Random.Range(3f, 5f), 0.1f, 2f);
            Kill(d); return;
        }
        if (part != null && hb != null)
        {
            if (part.grid != null) { Vector3 lp = part.grid.SurfaceFrom(part.Local(h.point), part.t.InverseTransformDirection(-h.normal)); hb.Paint(part, lp, d.size * 1.4f + 0.008f, 0, 0.6f); }
        }
        else if (h.collider.GetComponent<GorePiece>() == null) Land(h.point, h.normal, h.collider, d.size, d.vel.magnitude);
        Kill(d);
    }

    void Kill(D d) { if (!d.live) return; d.live = false; spare.Push(d); }

    // ------------------------------------------------------------------ where blood lands
    // the ground (what reads the blood map: the land, the arena floor, the city's streets) or something else
    static readonly Dictionary<Collider, bool> groundCache = new Dictionary<Collider, bool>();
    static bool IsGround(Collider c)
    {
        if (groundCache.TryGetValue(c, out bool g)) return g;
        g = false;
        if (c.GetComponent<VoxelHit>() == null && c.TryGetComponent<Renderer>(out var r) && r.sharedMaterial != null && r.sharedMaterial.HasProperty("_Ground") && r.sharedMaterial.GetFloat("_Ground") > 0.5f) g = true;
        if (groundCache.Count > 4000) groundCache.Clear();   // (forget colliders long gone)
        groundCache[c] = g;
        return g;
    }

    // a drop (size m, landing at speed m/s) on the ground or a still surface. c null: the ground below
    void Land(Vector3 at, Vector3 n, Collider c, float size, float speed)
    {
        if (c != null && c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) return;   // (something moving: it'd be left behind)
        float splash = 1f + Mathf.Clamp01((speed - 2f) / 8f) * 0.8f;   // (a fast drop spreads wider)
        bool ground = c == null || IsGround(c);
        if (ground && n.y > 0.5f && OnMap(at))
        {
            Paint(at, size * splash, 1f);
            Pool(at, n, null, size * size * size * 524000f * DropVolume);   // (ml: a drop's volume)
        }
        else
        {
            Decal(at, n, Mathf.Clamp(size * 2.6f * splash, 0.012f, 0.09f), 1f);
            // on a wall: blood runs down it (a big drop always, smaller ones now and then; where several land together
            // the run that's already there takes them and goes further)
            if (n.y < 0.6f && n.y > -0.5f) Trickle(at, n, size * size * size * 524000f * DropVolume, size);
            if (n.y > 0.6f) Pool(at, n, c, size * size * size * 524000f * DropVolume);
        }
    }

    // paint a soft, ragged splat of blood onto the ground paint
    void Paint(Vector3 at, float size, float amount)
    {
        PaintR(at, Mathf.Clamp(size * 2.6f, 0.012f, 0.1f), amount);
        // a few flecks thrown out around a bigger splat
        float r = Mathf.Clamp(size * 2.6f, 0.012f, 0.1f);
        if (size > 0.011f) for (int k = 0; k < 4; k++) { Vector2 o = Random.insideUnitCircle * r * 2.8f; PaintDot(at.x + o.x, at.z + o.y, r * 0.2f); }
    }
    void PaintR(Vector3 at, float r, float amount)
    {
        float cx = (at.x - origin.x) / Size * Res, cz = (at.z - origin.y) / Size * Res, rp = r / Size * Res;
        float seed = Random.value * 100f;
        if (gpu) { QueueSplat(cx, cz, rp, seed, amount, false); WetDisc(cx, cz, rp, amount * 150f * 0.8f); }
        else
        {
            int x0 = Mathf.FloorToInt(cx - rp * 1.6f), x1 = Mathf.CeilToInt(cx + rp * 1.6f), z0 = Mathf.FloorToInt(cz - rp * 1.6f), z1 = Mathf.CeilToInt(cz + rp * 1.6f);
            for (int z = Mathf.Max(0, z0); z <= Mathf.Min(Res - 1, z1); z++)
                for (int x = Mathf.Max(0, x0); x <= Mathf.Min(Res - 1, x1); x++)
                {
                    float dx = (x - cx) / rp, dz = (z - cz) / rp;
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    float edge = 0.75f + 0.5f * VoxelGrid.Noise(new Vector3(x * 0.35f, z * 0.35f, seed));
                    if (d > edge * 1.5f) continue;
                    float w = Mathf.Clamp01((edge - d) / 0.35f + 0.3f) * amount;
                    if (w <= 0f) continue;
                    int i = x + z * Res;
                    px[i] = (byte)Mathf.Min(255, px[i] + w * 150f);    // how much blood
                }
            mapDirty = true;
        }
    }

    void PaintDot(float wx, float wz, float r)
    {
        float cx = (wx - origin.x) / Size * Res, cz = (wz - origin.y) / Size * Res, rp = Mathf.Max(0.7f, r / Size * Res);
        if (gpu) { QueueSplat(cx, cz, rp, 0f, 120f / 150f, true); WetDisc(cx, cz, rp, 120f); return; }
        for (int z = Mathf.FloorToInt(cz - rp); z <= Mathf.CeilToInt(cz + rp); z++)
            for (int x = Mathf.FloorToInt(cx - rp); x <= Mathf.CeilToInt(cx + rp); x++)
            {
                if (x < 0 || z < 0 || x >= Res || z >= Res) continue;
                if ((x - cx) * (x - cx) + (z - cz) * (z - cz) > rp * rp) continue;
                int i = x + z * Res; px[i] = (byte)Mathf.Min(255, px[i] + 120);
            }
        mapDirty = true;
    }

    // blood running off a body (or a stump) lying still: into a pool on whatever is under that spot (ml)
    static readonly RaycastHit[] downHits = new RaycastHit[8];
    public static void Seep(Vector3 at, float ml)
    {
        var b = Get();
        CollisionBubbles.Ray(at + Vector3.up * 0.05f, Vector3.down, 1.2f);
        int n = Physics.RaycastNonAlloc(at + Vector3.up * 0.05f, Vector3.down, downHits, 1.2f, ~0, QueryTriggerInteraction.Ignore);
        int k = -1; float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var c = downHits[i].collider;
            if (c == null || HumanBody.BodyOf(c) != null || c.GetComponent<GorePiece>() != null) continue;
            if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue;
            if (downHits[i].distance < best) { best = downHits[i].distance; k = i; }
        }
        if (k < 0 || downHits[k].normal.y < 0.6f) return;
        b.Pool(downHits[k].point, downHits[k].normal, downHits[k].collider, ml);
    }

    // ------------------------------------------------------------------ runs down walls
    // A line of blood crawling down a wall: it follows the surface downhill (round corners and down steps, wandering a
    // little side to side), leaving a streak that thins as it goes, until what it carried is used up (a bead at the
    // end) or it runs off an edge (and drips off it).
    class Run { public Vector3 at, n; public float ml, width, wobble, speed, stepAcc; public int steps; }
    readonly List<Run> runs = new List<Run>();
    const int MaxRuns = 120;
    void Trickle(Vector3 at, Vector3 n, float ml, float size)
    {
        // a run near enough takes this blood too
        foreach (var r in runs)
            if ((r.at - at).sqrMagnitude < 0.05f * 0.05f || (Mathf.Abs(r.at.y - at.y) < 0.25f && (new Vector2(r.at.x - at.x, r.at.z - at.z)).sqrMagnitude < 0.03f * 0.03f)) { r.ml += ml; return; }
        if (ml < 1.2f && Random.value > 0.35f) return;   // (a fine fleck just stays where it hit)
        if (runs.Count >= MaxRuns) return;
        runs.Add(new Run { at = at, n = n, ml = ml, width = Mathf.Clamp(size * 0.9f, 0.006f, 0.014f), wobble = Random.value * 100f, speed = Random.Range(0.06f, 0.14f) });
    }

    void RunRuns(float dt)
    {
        const float step = 0.015f;   // (a mark every 1.5 cm)
        for (int i = runs.Count - 1; i >= 0; i--)
        {
            var r = runs[i];
            // fuller runs move faster; a thin one crawls and stops
            r.stepAcc += r.speed * Mathf.Clamp(r.ml / 4f, 0.35f, 2f) * dt;
            bool done = false;
            while (r.stepAcc >= step && !done)
            {
                r.stepAcc -= step;
                Vector3 down = Vector3.down - r.n * Vector3.Dot(Vector3.down, r.n);
                if (down.sqrMagnitude < 0.02f) { done = true; break; }   // (it's reached a floor: it stops)
                down.Normalize();
                Vector3 side = Vector3.Cross(r.n, down);
                float wander = (VoxelGrid.Noise(new Vector3(r.wobble, r.steps * 0.25f, 0f)) - 0.5f) * 0.7f;
                Vector3 dir = (down + side * wander).normalized;
                Vector3 next = r.at + dir * step;
                // still on the surface? (find it again a little ahead)
                CollisionBubbles.Area(next, 0.08f);
                if (Physics.Raycast(next + r.n * 0.03f, -r.n, out RaycastHit h, 0.07f, ~0, QueryTriggerInteraction.Ignore) && Vector3.Dot(h.normal, r.n) > 0.6f
                    && HumanBody.BodyOf(h.collider) == null && (h.collider.attachedRigidbody == null || h.collider.attachedRigidbody.isKinematic))
                {
                    // the streak: a long thin mark from here to there
                    float w = r.width * Mathf.Clamp(0.55f + r.ml / 6f, 0.55f, 1.2f);
                    Decal((r.at + h.point) * 0.5f, h.normal, w, 1.1f, (h.point - r.at).normalized, (step * 0.62f) / w + 0.6f, false);
                    r.at = h.point; r.n = h.normal; r.steps++;
                    r.ml -= 0.18f + w * 6f;   // (what the streak left behind)
                    if (r.ml <= 0f) { Decal(r.at, r.n, w * 1.3f, 1.4f); done = true; }   // (a bead where it ran out)
                    if (h.normal.y > 0.7f) { Pool(r.at, r.n, h.collider, Mathf.Max(0f, r.ml)); done = true; }   // (onto a floor: what's left pools)
                }
                else
                {
                    // off an edge: it drips off
                    Drop(r.at + dir * 0.01f + r.n * 0.005f, dir * 0.15f, Mathf.Clamp(Mathf.Pow(Mathf.Max(r.ml, 0.5f) / (524000f * DropVolume), 1f / 3f), 0.007f, 0.016f));
                    done = true;
                }
                if (r.steps > 160) done = true;
            }
            if (done) runs.RemoveAt(i);
        }
    }

    // ------------------------------------------------------------------ pools
    // Blood landing near where blood already gathered runs into it. A pool spreads over a flat floor about 2 mm deep, so
    // its size follows from how much is in it: 100 ml about 25 cm across, a litre about 80 cm. Its middle is where its
    // blood came from (each lot weighted by how much it was): a body bleeding out where it lies pulls the pool under it,
    // instead of the pool growing round wherever the first drop happened to land.
    class PoolSpot { public Vector3 at, n; public float ml, paintedR; public bool onMap; public int decal = -1, stamp; }
    readonly List<PoolSpot> pools = new List<PoolSpot>();
    const int MaxPools = 160;
    static float PoolRadius(float ml) => Mathf.Min(0.9f, Mathf.Sqrt(ml * 1e-6f / 0.002f / Mathf.PI));
    void Pool(Vector3 at, Vector3 n, Collider c, float ml)
    {
        bool onMap = c == null || IsGround(c);
        if (onMap && !OnMap(at)) return;
        PoolSpot p = null; float best = float.MaxValue;
        foreach (var q in pools)
        {
            if (q.onMap != onMap) continue;
            float reach = Mathf.Max(0.06f, PoolRadius(q.ml) * 0.9f);
            float d = (q.at - at).sqrMagnitude;
            if (d < reach * reach && d < best && Mathf.Abs(q.at.y - at.y) < 0.15f) { best = d; p = q; }
        }
        if (p == null)
        {
            if (pools.Count >= MaxPools) pools.RemoveAt(0);
            p = new PoolSpot { at = at, n = n, onMap = onMap };
            pools.Add(p);
        }
        if (p.ml > 0f) p.at = Vector3.Lerp(p.at, at, ml / (p.ml + ml));   // (the middle moves toward where it's flowing in)
        p.ml += ml;
        float r = PoolRadius(p.ml);
        if (r < 0.035f || r < p.paintedR + 0.01f) return;   // (painted again each time it's spread another centimetre)
        p.paintedR = r;
        if (onMap)
        {
            // the pool: a big soft splat, and a darker thicker middle
            PaintR(p.at, r, 0.35f);
            PaintR(p.at, r * 0.6f, 0.3f);
        }
        else
        {
            // a pool on a floor that isn't the ground: one stain that grows (the same one each time)
            if (p.decal >= 0 && decalStamp[p.decal] == p.stamp) { decals[p.decal].size = r; decals[p.decal].at = p.at; decalsDirty = true; }
            else { p.decal = Decal(p.at, p.n, r, 1.4f); p.stamp = p.decal >= 0 ? decalStamp[p.decal] : 0; }
        }
    }

    // ------------------------------------------------------------------ stains on everything else
    // (len: how far it's drawn out along `along` on the surface, 1 round: a run down a wall is a chain of long ones)
    struct DecalData { public Vector3 at, n, along; public float size, len, spin, seed, born, thick; }
    const int Batches = 6, MaxDecals = Batches * 1023;   // (six draws of 1023)
    readonly DecalData[] decals = new DecalData[MaxDecals];
    readonly int[] decalStamp = new int[MaxDecals];
    int decalCount, decalNext, stampNext = 1;
    bool decalsDirty;
    Material decalMat; Mesh decalMesh;
    readonly Matrix4x4[][] decalM = new Matrix4x4[Batches][];
    readonly Vector4[][] decalI = new Vector4[Batches][];
    readonly MaterialPropertyBlock[] decalProps = new MaterialPropertyBlock[Batches];   // (made in Awake: Unity won't make them in a field initializer)
    readonly int[] decalN = new int[Batches];

    // a stain of radius r (m) where blood hit a surface facing n. Shrunk till it sits on the surface (no stain hanging
    // over an edge in the air). Returns its slot (-1: none)
    int Decal(Vector3 at, Vector3 n, float r, float thick) => Decal(at, n, r, thick, Vector3.zero, 1f, true);
    int Decal(Vector3 at, Vector3 n, float r, float thick, Vector3 along, float len, bool check)
    {
        if (!check) return Put(new DecalData { at = at, n = n, along = along, size = r, len = len, spin = 0f, seed = Random.value * 100f, born = Time.time, thick = thick });
        Vector3 t1 = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, t2 = Vector3.Cross(n, t1);
        CollisionBubbles.Area(at, r + 0.05f);
        for (int tries = 0; tries < 3; tries++)
        {
            bool fits = true;
            for (int k = 0; k < 4 && fits; k++)
            {
                Vector3 o = (k == 0 ? t1 : k == 1 ? -t1 : k == 2 ? t2 : -t2) * r * 0.7f;
                if (!Physics.Raycast(at + o + n * 0.03f, -n, out RaycastHit h, 0.06f, ~0, QueryTriggerInteraction.Ignore) || Vector3.Dot(h.normal, n) < 0.85f) fits = false;
            }
            if (fits) break;
            r *= 0.5f;
            if (r < 0.006f) return -1;
        }
        return Put(new DecalData { at = at, n = n, size = r, len = 1f, spin = Random.value * 360f, seed = Random.value * 100f, born = Time.time, thick = thick });
    }
    int Put(DecalData d)
    {
        int i = decalNext; decalNext = (decalNext + 1) % MaxDecals; decalCount = Mathf.Min(MaxDecals, decalCount + 1);
        decals[i] = d;
        decalStamp[i] = stampNext++;
        decalsDirty = true;
        return i;
    }

    // stains where cubes were blown away go with them (VoxelWorld.Blast)
    public static void ClearNear(Vector3 at, float radius)
    {
        if (inst == null) return;
        float r2 = (radius + 0.05f) * (radius + 0.05f);
        for (int i = 0; i < inst.decalCount; i++)
            if (inst.decals[i].size > 0f && (inst.decals[i].at - at).sqrMagnitude < r2) { inst.decals[i].size = 0f; inst.decalsDirty = true; }
    }

    void BuildDecalBatches()
    {
        decalsDirty = false;
        for (int b = 0; b < Batches; b++) decalN[b] = 0;
        int bb = 0;
        for (int i = 0; i < decalCount; i++)
        {
            var d = decals[i];
            if (d.size <= 0f) continue;
            while (bb < Batches - 1 && decalN[bb] >= 1023) bb++;
            if (decalN[bb] >= 1023) break;
            int b = bb;
            int k = decalN[b]++;
            Quaternion rot;
            if (d.along.sqrMagnitude > 0.5f) rot = Quaternion.LookRotation(d.along, d.n);   // (its length lies along the run)
            else rot = Quaternion.FromToRotation(Vector3.up, d.n) * Quaternion.AngleAxis(d.spin, Vector3.up);
            decalM[b][k] = Matrix4x4.TRS(d.at + d.n * 0.003f, rot, new Vector3(d.size, 1f, d.size * d.len));
            decalI[b][k] = new Vector4(d.seed, d.born, d.thick, d.size);
        }
        for (int b = 0; b < Batches; b++) if (decalN[b] > 0) decalProps[b].SetVectorArray("_Info", decalI[b]);
    }

    void DrawDecals()
    {
        if (decalN[0] == 0) return;
        if (decalMat == null)
        {
            var sh = Shader.Find("Human/BloodDecal");
            if (sh == null || !sh.isSupported) return;
            decalMat = new Material(sh) { name = "Blood stains", enableInstancing = true };
        }
        decalMesh ??= DecalQuad();
        var bounds = new Bounds(Vector3.zero, Vector3.one * 4000f);
        for (int b = 0; b < Batches; b++)
            if (decalN[b] > 0)
                Graphics.RenderMeshInstanced(new RenderParams(decalMat) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = true, worldBounds = bounds, matProps = decalProps[b] }, decalMesh, 0, decalM[b], decalN[b]);
    }
    static Mesh DecalQuad()
    {
        var m = new Mesh { name = "Blood stain" };
        m.vertices = new[] { new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, -1) };
        m.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        m.uv = new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) };
        m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        m.RecalculateBounds();
        return m;
    }

    // one quad for the splat shader. Positions are in 0..1 across the map; the shader works in texels.
    void QueueSplat(float cx, float cz, float rp, float seed, float amount, bool dot)
    {
        float ext = rp * (dot ? 1f : 1.6f) + 1f;                     // a texel of slack so the edge isn't clipped
        if (cx + ext < 0 || cz + ext < 0 || cx - ext > Res || cz - ext > Res) return;
        if (sv.Count / 4 >= MaxSplatsPerFrame) return;
        float k = ext / (rp * (dot ? 1f : 1.6f));                     // corner in the shader's units (1 = edge of the quad's disc box)
        int b = sv.Count;
        // texel centres sit at +0.5, the processor painting used whole numbers: shift so both paint the same place
        float tx = cx + 0.5f, tz = cz + 0.5f;
        for (int c = 0; c < 4; c++)
        {
            float ux = (c == 1 || c == 2) ? 1f : -1f, uz = c >= 2 ? 1f : -1f;
            sv.Add(new Vector3((tx + ux * ext) / Res, (tz + uz * ext) / Res, 0f));
            sa.Add(new Vector4(ux * k, uz * k, rp, seed));
            sb.Add(new Vector4(tx - 0.5f, tz - 0.5f, amount, dot ? 1f : 0f));
        }
        si.Add(b); si.Add(b + 1); si.Add(b + 2); si.Add(b); si.Add(b + 2); si.Add(b + 3);
    }

    // draw this frame's splats into the map in one go
    void FlushSplats()
    {
        if (sv.Count == 0) return;
        if (!rt.IsCreated()) { rt.Create(); }
        splatMesh.Clear();
        splatMesh.indexFormat = sv.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        splatMesh.SetVertices(sv); splatMesh.SetUVs(0, sa); splatMesh.SetUVs(1, sb);
        splatMesh.SetTriangles(si, 0, false);
        splatMesh.bounds = new Bounds(new Vector3(0.5f, 0.5f, 0f), new Vector3(4f, 4f, 2f));
        cmd.Clear();
        cmd.SetRenderTarget(rt);
        cmd.SetViewProjectionMatrices(Matrix4x4.identity, GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(0f, 1f, 0f, 1f, -1f, 1f), true));
        cmd.DrawMesh(splatMesh, Matrix4x4.identity, splatMat, 0, 0);
        Graphics.ExecuteCommandBuffer(cmd);
        sv.Clear(); sa.Clear(); sb.Clear(); si.Clear();
    }

    // keep the little processor copy roughly in step (what wet feet read)
    void WetDisc(float cx, float cz, float rp, float add)
    {
        float s = (float)WetRes / Res;
        float wx = cx * s, wz = cz * s, wr = Mathf.Max(0.5f, rp * s);
        float cover = Mathf.Min(1f, rp * s * 2f);                     // a splat smaller than a copy texel only wets it a bit
        int v = Mathf.RoundToInt(add * cover);
        if (v <= 0) return;
        for (int z = Mathf.FloorToInt(wz - wr); z <= Mathf.CeilToInt(wz + wr); z++)
            for (int x = Mathf.FloorToInt(wx - wr); x <= Mathf.CeilToInt(wx + wr); x++)
            {
                if (x < 0 || z < 0 || x >= WetRes || z >= WetRes) continue;
                if ((x - wx) * (x - wx) + (z - wz) * (z - wz) > wr * wr + 0.5f) continue;
                int i = x + z * WetRes; wet[i] = (byte)Mathf.Min(255, wet[i] + v);
            }
    }

    // how much blood is on the ground here (0..1)
    public static float WetAt(Vector3 at)
    {
        if (inst == null) return 0f;
        if (inst.gpu)
        {
            int wx = Mathf.FloorToInt((at.x - inst.origin.x) / Size * WetRes), wz = Mathf.FloorToInt((at.z - inst.origin.y) / Size * WetRes);
            if (wx < 0 || wz < 0 || wx >= WetRes || wz >= WetRes) return 0f;
            return inst.wet[wx + wz * WetRes] / 255f;
        }
        int x = Mathf.FloorToInt((at.x - inst.origin.x) / Size * Res), z = Mathf.FloorToInt((at.z - inst.origin.y) / Size * Res);
        if (x < 0 || z < 0 || x >= Res || z >= Res) return 0f;
        return inst.px[x + z * Res] / 255f;
    }

    // a bloody footprint, facing the way he's walking
    public static void Footprint(Vector3 at, Vector3 forward, float amount)
    {
        var b = Get(); forward.y = 0f; if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward; forward.Normalize();
        Vector3 side = new Vector3(forward.z, 0, -forward.x);
        for (int k = 0; k < 7; k++)
        {
            float t = k / 6f - 0.5f;
            Vector3 p = at + forward * t * 0.2f;
            float w = t > 0.1f ? 0.045f : 0.032f;
            for (int s = -1; s <= 1; s++) b.PaintDot(p.x + side.x * s * w * 0.35f, p.z + side.z * s * w * 0.35f, w * 0.45f * amount + 0.004f);
        }
    }

    // a round drop (smooth, so it reads as a drop and not a shard)
    public static Mesh DropMesh()
    {
        if (dropMesh != null) return dropMesh;
        var V = new List<Vector3>(); var N = new List<Vector3>(); var C = new List<Color>(); var T = new List<int>();
        int rings = 6, seg = 8;
        for (int r = 0; r <= rings; r++)
            for (int s2 = 0; s2 <= seg; s2++)
            {
                float a = Mathf.PI * r / rings, b = Mathf.PI * 2f * s2 / seg;
                Vector3 n = new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(b));
                V.Add(n * 0.5f); N.Add(n); C.Add(Color.white);
            }
        for (int r = 0; r < rings; r++)
            for (int s2 = 0; s2 < seg; s2++)
            {
                int a = r * (seg + 1) + s2, b = a + seg + 1;
                T.Add(a); T.Add(a + 1); T.Add(b); T.Add(b); T.Add(a + 1); T.Add(b + 1);
            }
        // face outward whatever the winding came out as
        for (int i = 0; i < T.Count; i += 3)
        {
            Vector3 p0 = V[T[i]], p1 = V[T[i + 1]], p2 = V[T[i + 2]];
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), p0 + p1 + p2) < 0f) { int tmp = T[i + 1]; T[i + 1] = T[i + 2]; T[i + 2] = tmp; }
        }
        dropMesh = new Mesh(); dropMesh.vertices = V.ToArray(); dropMesh.normals = N.ToArray(); dropMesh.colors = C.ToArray(); dropMesh.triangles = T.ToArray();
        dropMesh.RecalculateBounds();
        return dropMesh;
    }
}

// ---------------------------------------------------------------------- hurting him
// a power that changes what a bullet does to him: 0 = hurts as normal, 1 = passes through him harmlessly, 2 = stopped
// on him harmlessly (flattened, bounced, caught)
public interface IBulletProof { int Bullet(BonePart p, RaycastHit hit, Vector3 dir, float energy); }

public static class HumanDamage
{
    // powers that stop or turn bullets before they hit anything (force fields, telekinesis): return true = the bullet is
    // dealt with. origin, direction, energy.
    public static readonly List<System.Func<Vector3, Vector3, float, bool>> Interceptors = new List<System.Func<Vector3, Vector3, float, bool>>();
    static int intercepting;
    static readonly List<IBulletProof> proofs = new List<IBulletProof>();
    // a bullet along a ray: goes in, out the other side and on into the next part while it has energy left
    static int bounces, passes, noIntercept;
    public static void Shoot(Vector3 origin, Vector3 dir, float energy = 1f, float range = 200f)
    {
        dir.Normalize();
        if (passes == 0 && noIntercept == 0 && intercepting == 0) CityCrowd.Gunshot(origin);   // (everyone in earshot runs)
        if (intercepting < 4 && noIntercept == 0)   // (out the far side of a wall: it was already checked)
        {
            intercepting++;
            bool taken = false;
            for (int i = 0; i < Interceptors.Count && !taken; i++) taken = Interceptors[i](origin, dir, energy);
            intercepting--;
            if (taken) return;
        }
        CollisionBubbles.Ray(origin, dir, range);   // (the buildings it will meet get their colliders first)
        var hits = Physics.RaycastAll(origin, dir, range, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var h in hits)
        {
            var part = HumanBody.PartOf(h.collider); var hb = HumanBody.BodyOf(h.collider);
            if (part == null || hb == null)
            {
                if (h.collider.attachedRigidbody != null && h.collider.GetComponent<VoxelHit>() == null) continue;
                var vh = h.collider.GetComponent<VoxelHit>();
                if (vh != null && vh.world != null)
                {
                    // into what it's made of, cube by cube: through plaster and wood, stopped by brick, concrete and
                    // steel (Matter), and on out the other side with what it has left
                    BloodFX.Splat(h.point, h.normal, 0.004f);
                    if (vh.world.Bullet(h.point, h.normal, dir, ref energy, out Vector3 outAt) && passes < 6)
                    {
                        float left = range - Vector3.Distance(origin, outAt);
                        if (left > 0.1f) { passes++; noIntercept++; try { Shoot(outAt + dir * 0.02f, dir, energy, left); } finally { passes--; noIntercept--; } }
                    }
                    break;
                }
                if (VoxelTerrain.Owns(h.collider)) VoxelTerrain.Carve(h.point - h.normal * 0.15f, 0.3f);   // a little of the ground (less in hard ground: Matter)
                BloodFX.Splat(h.point, h.normal, 0.004f); break;
            }
            if (part.gone) continue;
            // Elastic, Bounce III: rubber skin, the bullet bounces off (a little jolt, no wound)
            var el = hb.GetComponent<HumanElastic>();
            if (el != null && el.BulletsBounce && bounces < 3)
            {
                CorpseFreeze.Wake(part.rb);
                PowerFx.Impulse(part.rb, dir * 3f * energy, h.point);
                bounces++;
                Shoot(h.point + h.normal * 0.02f, Vector3.Reflect(dir, h.normal), energy * 0.85f, range - h.distance);
                bounces--;
                break;
            }
            // powers on him (ooze, phasing, iron skin...)
            int proof = 0;
            hb.GetComponents(proofs);
            foreach (var bp in proofs) proof = Mathf.Max(proof, bp.Bullet(part, h, dir, energy));
            if (proof == 1) continue;
            if (proof == 2) break;
            var health = hb.GetComponent<HumanHealth>(); var gore = hb.GetComponent<HumanGore>();
            float thick = part.radius * 2f;
            bool through = energy > thick * 4f;
            Vector3 exit = h.point + dir * thick;
            if (through && h.collider.Raycast(new Ray(h.point + dir * 0.6f, -dir), out RaycastHit back, 0.6f)) exit = back.point;
            if (gore != null) gore.Bullet(part, h.point, exit, dir, through, energy);
            if (health != null) health.Bullet(part, h.point, exit, through, energy);
            CorpseFreeze.Wake(part.rb);
            PowerFx.Impulse(part.rb, dir * 14f * energy, h.point);   // a real jolt: he rocks and has to catch himself
            energy -= thick * 4f;
            if (!through || energy <= 0.05f) break;
        }
    }

    static readonly HashSet<HumanBody> blasted = new HashSet<HumanBody>();
    static Collider[] blastCols = new Collider[1024];
    public static void Explode(Vector3 center, float radius = 3f, float force = 2f)
    {
        CityCrowd.Alarm(center, 60f);   // (everyone near enough to hear it runs)
        using var perf = PerfLog.Section("Explosion (all of it)");
        // the arena breaks too: a hole in whatever's there, and a crater if it's on the floor
        using (PerfLog.Section("Explosion: breaking the world (trees, rocks, buildings, ground)"))
        {
            VoxelWorld.Blast(center, radius * 0.4f * Mathf.Clamp(force / 2f, 0.5f, 2f));
            if (VoxelFloor.Main != null) { if (center.y < 0.6f) VoxelFloor.Main.Dig(center, radius * 0.35f, radius * 0.12f); }
            else VoxelTerrain.Blasted(center, radius * 0.35f, radius * 0.12f);   // (the open world's and the city's ground: the same crater as the arena's)
        }
        using var perf2 = PerfLog.Section("Explosion: pushing and hurting what's near");
        // (the lists are kept and reused; an explosion set off by this one gets its own)
        Collider[] list; int nc; HashSet<HumanBody> done;
        if (exploding == 0)
        {
            nc = Physics.OverlapSphereNonAlloc(center, radius, blastCols, ~0, QueryTriggerInteraction.Ignore);
            while (nc == blastCols.Length) { blastCols = new Collider[blastCols.Length * 2]; nc = Physics.OverlapSphereNonAlloc(center, radius, blastCols, ~0, QueryTriggerInteraction.Ignore); }   // (a full list might have missed someone)
            list = blastCols; done = blasted; done.Clear();
        }
        else { list = Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Ignore); nc = list.Length; done = new HashSet<HumanBody>(); }
        exploding++;
        try { Push(list, nc, done, center, radius, force); } finally { exploding--; }
    }
    static int exploding;
    static void Push(Collider[] list, int nc, HashSet<HumanBody> done, Vector3 center, float radius, float force)
    {
        for (int ci = 0; ci < nc; ci++)
        {
            var c = list[ci];
            var rb = c.attachedRigidbody;
            CorpseFreeze.Wake(rb);
            if (rb != null) rb.AddExplosionForce(force * 5f * rb.mass, center, radius, 0.4f, ForceMode.Impulse);   // about 10 m/s right next to it
            var part = HumanBody.PartOf(c); var hb = HumanBody.BodyOf(c);
            if (part == null || hb == null || part.gone) continue;
            float d = Vector3.Distance(c.ClosestPoint(center), center);
            float k = force * Mathf.Clamp01(1f - d / radius);
            if (k <= 0.05f) continue;
            var health = hb.GetComponent<HumanHealth>(); var gore = hb.GetComponent<HumanGore>();
            Vector3 at = c.ClosestPoint(center), dir = (part.t.position - center).normalized;
            if (k > 0.9f) { if (gore != null) gore.BlastWound(part, at, dir, k * 0.8f); if (health != null) health.Blast(part, at, k * 0.8f); }
            else { if (gore != null) gore.BluntMark(part, at, dir, k * 2f); if (health != null) health.Blunt(part, k * 2f, at); }
            if (health != null && done.Add(hb) && health.KnockedDown != null) health.KnockedDown();
        }
    }

    public static void Blast(BonePart part, Vector3 at, Vector3 dir, float force)
    {
        using var perf = PerfLog.Section("Big hit on him (all of it)");
        var hb = part.t.GetComponentInParent<HumanBody>(); if (hb == null || part.gone) return;
        var gore = hb.GetComponent<HumanGore>(); var health = hb.GetComponent<HumanHealth>();
        if (gore != null) gore.BlastWound(part, at, dir, force);
        if (health != null) health.Blast(part, at, force);
        CorpseFreeze.Wake(part.rb);
        PowerFx.Impulse(part.rb, dir * 30f * force, at);
    }

    public static void Slash(BonePart part, Vector3 at, Vector3 dir, float force = 1f)
    {
        var hb = part.t.GetComponentInParent<HumanBody>(); if (hb == null || part.gone) return;
        var health = hb.GetComponent<HumanHealth>();
        if (health != null) { health.At(at); health.Cut(part, force); }
        CorpseFreeze.Wake(part.rb);
        PowerFx.Impulse(part.rb, dir * 4f, at);
    }

    public static void Punch(BonePart part, Vector3 at, Vector3 dir, float force = 2f)
    {
        var hb = part.t.GetComponentInParent<HumanBody>(); if (hb == null || part.gone) return;
        var gore = hb.GetComponent<HumanGore>(); var health = hb.GetComponent<HumanHealth>();
        if (gore != null) gore.BluntMark(part, at, dir, force);
        if (health != null) health.Punch(part, force, at);
        CorpseFreeze.Wake(part.rb);
        // on his feet, most of the shove goes into all of him (a step back his feet can catch) and only a little snaps
        // the part that was hit: all of it on one part flung that part at about 10 m/s and threw him over. Down or dead,
        // the whole shove goes where it hit, as before.
        var mo = hb.GetComponent<HumanMotion>();
        bool standing = mo != null && mo.state == HumanMotion.State.Standing && (health == null || !health.IsDead);
        if (!standing) { PowerFx.Impulse(part.rb, dir * 25f * force, at); return; }
        PowerFx.Impulse(part.rb, dir * 25f * force * 0.15f, at);
        Vector3 flat = new Vector3(dir.x, 0f, dir.z);
        if (flat.sqrMagnitude < 1e-4f || hb.TotalMass <= 0f) return;
        Vector3 dv = flat.normalized * (25f * force * 0.85f / hb.TotalMass);
        foreach (var q in hb.parts) if (q != null && !q.severed && q.rb != null && !q.rb.isKinematic) q.rb.AddForce(dv, ForceMode.VelocityChange);
    }
}
