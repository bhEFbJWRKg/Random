// The Regeneration power, doing whatever the power tree (HumanPowers) has unlocked:
//   Regeneration   bruises fade, dents pop back out, skin-deep cuts close (skin grows up from what's under it, so a
//                  deep wound never gets skinned over with nothing underneath). Blood on him soaks back in.
//   Stronger       what heals comes back as armour, tougher each time up to the cap (4x, 10x, 25x). Level I: skin only;
//                  from level II, muscle and bone too. Bruises (rubbing, knocks) just heal, they never make armour. Armour shows as grey cement turning to obsidian.
//   Wider          the armour spreads past the wound (2.5 cm, then 5 cm round it)
//   Better         I: muscle near the surface grows back. II and III: everything heals 2x, then 3.5x faster.
//   Profound       I: deep muscle and bone grow back, broken bones mend. II: no limits, lost limbs grow back.
//   Primal         regrown limbs come back at full armour (5x, obsidian).
// HumanSandbox puts it on him. It only looks where he's been hurt, a few times a second.
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(HumanBody))]
public class HumanRegen : MonoBehaviour
{
    [Header("Speeds before Better (metres a second)")]
    [Tooltip("Skin (a sample takes about half a second)")] public float skinRate = 0.03f;
    [Tooltip("Muscle")] public float muscleRate = 0.006f;
    [Tooltip("Bone, and the inside of the head")] public float boneRate = 0.004f;
    [Tooltip("A lost limb growing back (Profound II)")] public float limbRate = 0.012f;
    [Tooltip("A dent popping back out")] public float dentRate = 0.01f;
    [Header("Fading (all of it in about 1/this seconds)")]
    public float bruiseRate = 0.5f;
    public float bloodRate = 0.8f;
    [Header("Other")]
    [Tooltip("Seconds a broken bone takes to mend (Profound I), before Better")] public float boneMend = 6f;
    [Tooltip("Extra seconds after a limb comes off (and the 1.5 s wait) before it starts growing back (Profound II)")] public float regrowDelay = 0f;
    [Tooltip("Seconds after he's hurt before anything starts to heal")] public float delay = 1.5f;
    [Tooltip("Seconds between healing steps")] public float tick = 0.1f;

    public const float MaxTough = 25f;   // the toughest armour gets (Stronger III, Primal's regrown limbs: obsidian)

    HumanBody body; HumanHealth health; HumanGore gore;
    float acc, paintAcc, lastHurt = -100f;
    readonly HashSet<int> toughened = new HashSet<int>();
    readonly Dictionary<BonePart, float> mending = new Dictionary<BonePart, float>();
    readonly Dictionary<Bone, float> lostAt = new Dictionary<Bone, float>();
    HumanPowers pw; float cap, speed, wider, shade; int depth; bool toughAll, primal;
    // Ooze, liquid: the same healing without the power, and without Stronger (no armour): wounds close and lost parts
    // grow back, but only half of what was lost (see gooHalf)
    [HideInInspector] public bool gooMode;
    [Tooltip("Ooze: how fast goo heals and grows back, like Better")] public float gooSpeed = 4f;
    // Ooze, fed on a dissolving head: for now, what he lost grows all the way back, not just half
    [HideInInspector] public bool gooFull;
    public void GrowFull()
    {
        if (body.parts == null) return;
        foreach (var p in body.parts)
        {
            if (p == null || p.severed || p.gone || p.grid == null) continue;
            if (!p.gooHalf && !p.cut) continue;
            p.gooHalf = false; p.gooLimit = 1f;
            p.grid.NoteHurt(0, p.grid.nx - 1, 0, p.grid.ny - 1, 0, p.grid.nz - 1);
        }
    }
    bool goo;
    [Tooltip("How much thicker Primal makes the skin it heals, in metres")] public float primalBulk = 0.004f;

    void Awake() { body = GetComponent<HumanBody>(); health = GetComponent<HumanHealth>(); gore = GetComponent<HumanGore>(); }
    void Start() { if (health != null) health.Damaged += (p, dealt, kind) => lastHurt = Time.time; }   // every hit starts the wait again

    void Update()
    {
        pw = HumanPowers.Instance;
        bool regenPower = pw != null && pw.Has(HumanPowers.Regen);
        goo = gooMode && !regenPower;
        if ((!regenPower && !goo) || body.parts == null) return;
        if (health != null && health.IsDead) return;
        if (Time.time - lastHurt < delay) { acc = 0f; return; }   // nothing heals until he's had a moment
        acc += Time.deltaTime;
        if (acc < tick) return;
        float dt = acc; acc = 0f;
        using var perf = PerfLog.Time(this, "Heal");
        if (goo) { cap = 1f; speed = gooSpeed; wider = 0f; depth = 4; toughAll = false; primal = false; shade = 0f; }
        else { cap = pw.ToughCap; speed = pw.Speed; wider = pw.WiderRadius; depth = pw.Depth; toughAll = pw.ToughensAll; primal = pw.PrimalLimbs; shade = pw.FluidShade; }

        // the paint (bruises, blood) is only touched 4 times a second: every change means sending that part's paint to
        // the graphics card again, and that's the expensive bit
        paintAcc += dt;
        bool paintStep = paintAcc >= 0.25f;
        float paintDt = paintAcc; if (paintStep) paintAcc = 0f;

        if (goo || pw.RegrowLimbs) Regrow();
        foreach (var p in body.parts)
        {
            if (p.grid == null || p.severed || p.gone) continue;
            // Profound II: a limb that broke off part way grows back past the break, so all of it needs looking at
            if (depth >= 4 && p.cut && !p.grid.hurtAll) { p.grid.NoteHurt(0, p.grid.nx - 1, 0, p.grid.ny - 1, 0, p.grid.nz - 1); p.grid.hurtAll = true; }
            float healed = 0f;
            toughened.Clear();
            if (paintStep && p.grid.bruised) healed += Bruises(p, paintDt);
            if (p.grid.hurt) healed += Flesh(p, dt);
            if (healed > 0f && health != null) health.Heal(p, healed);
            if (toughened.Count > 0) ShowTough(p);
            if (paintStep && p.grid.bloody) Blood(p, paintDt);
            if (depth >= 3 && p.broken) Mend(p, dt);
            // wounds that have closed stop bleeding
            if (gore != null && (p.bleed > 0f || p.artery > 0f) && gore.OpenWounds(p) == 0)
            {
                p.bleed *= Mathf.Exp(-dt * speed / 1.5f);
                p.artery *= Mathf.Exp(-dt * speed / 1.5f);
            }
        }
    }

    // ---------------------------------------------------------------- lost limbs grow back (Profound II)
    void Regrow()
    {
        for (int i = 0; i < body.parts.Length; i++)
        {
            var p = body.parts[i];
            if (p == null || !p.severed || p.IsTorso || (p.id == Bone.Head && !goo)) continue;
            var on = body.ParentNow(p.id);   // what it grows out of (which may itself have grown back)
            if (on == null || on.severed || on.regrowing || on.cut) continue;
            if (!lostAt.TryGetValue(p.id, out float t)) { lostAt[p.id] = Time.time; continue; }
            if (Time.time - t < regrowDelay) continue;
            lostAt.Remove(p.id);
            var np = body.Regrow(p.id);
            if (np == null) continue;
            if (goo && !gooFull) { np.gooHalf = true; np.gooLimit = 0.5f; }      // goo: only half of it comes back
            on.artery = 0f;   // the stump closes over as the new limb comes out of it
            // with Stronger, the whole new limb is stone: cement, or obsidian at the top (Primal: always obsidian)
            float stone = primal ? MaxTough : cap;
            if (stone > 1f)
            {
                var g = np.grid;
                g.tough = new float[g.shape.Length]; g.toughShow = new byte[g.shape.Length];
                byte show = (byte)Mathf.RoundToInt(shade * 255f);
                for (int q = 0; q < g.tough.Length; q++) { g.tough[q] = stone; g.toughShow[q] = show; }
                g.toughDirty = true;
            }
            // Primal: the new limb comes out a little thicker all over
            if (primal)
            {
                var g = np.grid;
                for (int q = 0; q < g.shape.Length; q++) if (Mathf.Abs(g.shape[q]) < 1.5f * g.h) g.dent[q] = -primalBulk;
            }
        }
    }

    // a broken bone knits back together (Profound I)
    void Mend(BonePart p, float dt)
    {
        mending.TryGetValue(p, out float t);
        t += dt * speed;
        if (t >= boneMend) { p.broken = false; body.ApplyLimits(p); mending.Remove(p); return; }
        mending[p] = t;
    }

    // ---------------------------------------------------------------- bruises fade
    float Bruises(BonePart p, float dt)
    {
        var g = p.grid;
        int step = Mathf.Max(1, Mathf.CeilToInt(bruiseRate * speed * dt * 255f));
        float sum = 0f; bool any = false;
        for (int k = g.bk0; k <= g.bk1; k++)
            for (int j = g.bj0; j <= g.bj1; j++)
                for (int i = g.bi0; i <= g.bi1; i++)
                {
                    int n = (i + g.px * (j + g.py * k)) * VoxelGrid.PaintStride + 1;
                    int b = g.paint[n];
                    if (b == 0) continue;
                    int nb = Mathf.Max(0, b - step);
                    g.paint[n] = (byte)nb;
                    if (nb > 0) any = true;
                    sum += (b - nb) / 255f;   // bruises (rubbing, grazing, knocks) just heal: no armour from them
                }
        if (sum > 0f) g.paintDirty = true;
        if (!any) g.bruised = false;
        return sum * 0.01f;
    }

    // ---------------------------------------------------------------- dents pop out, cut away flesh grows back
    float Flesh(BonePart p, float dt)
    {
        var g = p.grid;
        float h = g.h, skinDepth = SkinDepth(p), healed = 0f;
        int lo = int.MaxValue, hi = -1; bool any = false;
        bool growing = p.regrowing, noLimit = depth >= 4;
        // goo: a limb broken off part way grows back half of what's missing; a regrown one, half its length
        if (goo && !gooFull && p.cut && !p.gooHalf)
        {
            Vector3 ax0 = p.bFull - p.a;
            float tc = Mathf.Clamp01(Vector3.Dot(p.cutPoint - p.a, ax0) / Mathf.Max(1e-6f, ax0.sqrMagnitude));
            p.gooHalf = true; p.gooLimit = tc + (1f - tc) * 0.5f;
        }
        float limit = goo && !gooFull && p.gooHalf ? p.gooLimit : 2f;
        Vector3 axis = p.bFull - p.a; float axis2 = Mathf.Max(1e-6f, axis.sqrMagnitude);
        if (g.layer == null) { g.layer = new byte[g.shape.Length]; for (int q = 0; q < g.layer.Length; q++) g.layer[q] = 255; }
        for (int k = g.hk0; k <= g.hk1; k++)
            for (int j = g.hj0; j <= g.hj1; j++)
                for (int i = g.hi0; i <= g.hi1; i++)
                {
                    int n = g.Index(i, j, k);
                    // a dent pops back out (that's bruising: the first level does it)
                    if (g.dent[n] > 0f)
                    {
                        float d = Mathf.Min(g.dent[n], dentRate * speed * dt);
                        g.dent[n] -= d; if (g.dent[n] < 1e-5f) g.dent[n] = 0f; else any = true;
                        if (j < lo) lo = j; if (j > hi) hi = j;
                        healed += d * 10f;
                        if (cap > 1f && -g.shape[n] < skinDepth) Toughen(p, n, d / 0.01f * 0.3f * cap);
                    }
                    float bodyV = g.shape[n] + g.dent[n];
                    if (bodyV >= 0f) continue;               // never was him
                    float c = g.carve[n];
                    if (c <= bodyV) continue;                // not cut away
                    if (limit < 1.5f && Vector3.Dot(g.Pos(i, j, k) - p.a, axis) / axis2 > limit) continue;   // goo: past half
                    any = true;
                    int L = g.layer[n];
                    if (L == 255) { L = Anatomy.Layer(p.id, g.Pos(i, j, k), -g.shape[n], skinDepth); g.layer[n] = (byte)L; }
                    if (!growing && !CanHeal(L)) continue;
                    if (p.cut && !noLimit && Vector3.Dot(g.Pos(i, j, k) - p.cutPoint, p.cutAxis) > -0.5f * h) continue;
                    if (c >= 0f)
                    {
                        // gone: it can only grow back onto him. Skin grows up from what's under it; the rest from any side.
                        if (!GrowsFrom(g, i, j, k, n, growing ? 1 : L)) continue;
                        c = Mathf.Min(c, 0.5f * h);
                    }
                    c -= (growing ? limbRate : L == 0 ? skinRate : L <= 2 ? muscleRate : boneRate) * speed * dt;
                    if (c <= bodyV)
                    {
                        c = -1f;
                        healed += L == 0 ? 0.4f : 0.8f;
                        bool grazed = g.graze != null && g.graze[n] != 0;
                        if (grazed) g.graze[n] = 0;
                        else if (!growing && cap > 1f && (L == 0 || toughAll))
                        {
                            Toughen(p, n, 0.5f * cap);   // (a regrowing limb is already all stone; grazes just heal)
                            if (primal && L == 0) Bulk(g, i, j, k, ref lo, ref hi);
                        }
                    }
                    g.carve[n] = c;
                    if (j < lo) lo = j; if (j > hi) hi = j;
                }
        if (hi >= lo) g.MarkDirty(Mathf.Max(0, lo - 1), Mathf.Min(g.ny - 1, hi + 1));
        if (!any)
        {
            g.hurt = false;
            if (p.regrowing) p.regrowing = false;
            if (goo && p.gooHalf) { if (p.gooLimit < 0.999f) body.Shorten(p, p.gooLimit); }   // goo: grown back as far as it goes
            else if (p.cut && noLimit) body.Mended(p);    // grown back past where it broke
        }
        return healed;
    }

    // how deep the unlocked upgrades let it heal: 0 skin, 1 muscle near the surface, 2 deep muscle, 3 bone, 4 the head's inside
    bool CanHeal(int layer) => layer == 0 || (layer == 1 && depth >= 1) || ((layer == 2 || layer == 3) && depth >= 3) || depth >= 4;

    // is there something solid for this sample to grow back onto?
    static bool GrowsFrom(VoxelGrid g, int i, int j, int k, int n, int layer)
    {
        float need = g.shape[n] - 0.35f * g.h;      // skin: only from something deeper down
        for (int s = 0; s < 6; s++)
        {
            int a = i + (s == 0 ? 1 : s == 1 ? -1 : 0), b = j + (s == 2 ? 1 : s == 3 ? -1 : 0), c = k + (s == 4 ? 1 : s == 5 ? -1 : 0);
            if (a < 0 || b < 0 || c < 0 || a >= g.nx || b >= g.ny || c >= g.nz) continue;
            int m = g.Index(a, b, c);
            if (g.Sdf(m) >= 0f) continue;
            if (layer != 0 || g.shape[m] < need) return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- armour (Stronger, Wider)
    void Toughen(BonePart p, int n, float amount, float to = -1f)
    {
        var g = p.grid;
        float top = to > 0f ? to : cap;
        Raise(g, n, amount, top);
        if (wider <= 0f) return;
        // Wider: the skin round it toughens too, less the further out
        int r = Mathf.CeilToInt(wider / g.h);
        int ci = n % g.nx, cj = (n / g.nx) % g.ny, ck = n / (g.nx * g.ny);
        float skin = SkinDepth(p);
        for (int dk = -r; dk <= r; dk++)
            for (int dj = -r; dj <= r; dj++)
                for (int di = -r; di <= r; di++)
                {
                    int i = ci + di, j = cj + dj, k = ck + dk;
                    if (i < 0 || j < 0 || k < 0 || i >= g.nx || j >= g.ny || k >= g.nz || (di == 0 && dj == 0 && dk == 0)) continue;
                    float d = Mathf.Sqrt(di * di + dj * dj + dk * dk) * g.h;
                    if (d > wider) continue;
                    int m = g.Index(i, j, k);
                    if (Mathf.Abs(g.shape[m]) > skin) continue;    // only round the surface
                    Raise(g, m, amount * (1f - d / wider * 0.6f), top);
                }
    }

    void Raise(VoxelGrid g, int n, float amount, float top)
    {
        if (g.tough == null) { g.tough = new float[g.shape.Length]; for (int q = 0; q < g.tough.Length; q++) g.tough[q] = 1f; }
        float t = Mathf.Min(top, g.tough[n] + amount);
        if (t > g.tough[n]) { g.tough[n] = t; toughened.Add(n); }
    }

    // the armour shows in the colour of the fluid it hardened from (the Stronger level at the time): light grey, dark
    // grey, black obsidian, Primal. A darker level hardening over lighter armour darkens it.
    void ShowTough(BonePart p)
    {
        var g = p.grid;
        if (g.toughShow == null) g.toughShow = new byte[g.shape.Length];
        byte s = (byte)Mathf.RoundToInt(shade * 255f);
        // the surface is drawn between samples inside him and samples just outside, so the outside ones get the colour
        // too: otherwise the surface would only ever show half of it (cement too light, obsidian grey)
        foreach (int n in toughened)
        {
            int ci = n % g.nx, cj = (n / g.nx) % g.ny, ck = n / (g.nx * g.ny);
            for (int dk = -1; dk <= 1; dk++) for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++)
                    {
                        int i = ci + di, j = cj + dj, k = ck + dk;
                        if (i < 0 || j < 0 || k < 0 || i >= g.nx || j >= g.ny || k >= g.nz) continue;
                        int m = g.Index(i, j, k);
                        if (m != n && g.shape[m] < 0f && (g.tough == null || g.tough[m] <= 1f)) continue;   // untouched skin next to it stays skin
                        if (s > g.toughShow[m]) g.toughShow[m] = s;
                    }
        }
        g.toughDirty = true;
    }

    // Primal: the fluid overfills what it heals, so the skin there bulks out a little (the surface sits a few mm further out)
    void Bulk(VoxelGrid g, int ci, int cj, int ck, ref int lo, ref int hi)
    {
        for (int dk = -1; dk <= 1; dk++)
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    int i = ci + di, j = cj + dj, k = ck + dk;
                    if (i < 0 || j < 0 || k < 0 || i >= g.nx || j >= g.ny || k >= g.nz) continue;
                    int m = g.Index(i, j, k);
                    if (Mathf.Abs(g.shape[m]) > 1.5f * g.h || g.dent[m] <= -primalBulk) continue;
                    if (g.dent[m] > 0f) continue;                       // a dent heals first
                    g.dent[m] = -primalBulk;
                    if (g.shape[m] > 0f && g.carve[m] > g.shape[m] - primalBulk && g.carve[m] < 0.5f * g.h) g.carve[m] = -1f;   // the thin band just outside him fills
                    Raise(g, m, 0.5f * cap, cap); toughened.Add(m);   // the new bit is armour too
                    if (j < lo) lo = j; if (j > hi) hi = j;
                }
    }

    // ---------------------------------------------------------------- blood on him soaks back in, so the wounds show
    void Blood(BonePart p, float dt)
    {
        var g = p.grid;
        int step = Mathf.Max(1, Mathf.CeilToInt(bloodRate * speed * dt * 255f));
        bool any = false, changed = false;
        for (int k = g.lk0; k <= g.lk1; k++)
            for (int j = g.lj0; j <= g.lj1; j++)
                for (int i = g.li0; i <= g.li1; i++)
                {
                    int n = (i + g.px * (j + g.py * k)) * VoxelGrid.PaintStride;
                    int b = g.paint[n];
                    if (b == 0) continue;
                    int nb = Mathf.Max(0, b - step);
                    g.paint[n] = (byte)nb; changed = true;
                    if (nb > 0) any = true;
                }
        if (changed) g.paintDirty = true;
        if (!any) g.bloody = false;
    }

    // how deep counts as skin: the skin and fat, plus half a sample (the outermost samples are what make the surface)
    static float SkinDepth(BonePart p) => Anatomy.FatOf(p.id) + 0.5f * p.grid.h;
}
