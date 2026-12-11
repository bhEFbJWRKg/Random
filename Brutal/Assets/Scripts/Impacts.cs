using System.Collections.Generic;
using UnityEngine;

// Impacts: what happens when something hits a wall, a ceiling, a floor or the ground, from contact mechanics,
// plate theory, fracture mechanics and momentum, with every material value from test data or a design code
// (Mech.cs lists them and where they come from). The same model for walls and for the ground.
//
// 1. Contact (Hertz). The thing that hit is a sphere (its radius, its stiffness: flesh about 0.3 MPa, which gives the
//    10 to 30 kN that crash tests measure for a body hitting a wall at running speed; Density's iron up to steel's
//    200 GPa); the wall is a plate (Kirchhoff: D = E h^3 / 12(1 - nu^2)) clamped where it's held (a centre load on a
//    clamped plate: k = 16 pi D / R^2). The collision's energy is the relative kinetic energy, 1/2 mu v^2 (mu: the
//    reduced mass with the part of the wall that moves). At the peak the contact and the plate hold all of it:
//      (2/5) F delta(F) + F^2 / (2 k) = 1/2 mu v^2,    delta = (F / (4/3 E* sqrt R))^(2/3)
//    which gives the peak force F, the contact's radius a = sqrt(R delta) and its peak pressure p0 = 3F / (2 pi a^2).
// 2. Strength at that rate: concrete, masonry and stone get stronger the faster they're loaded (CEB-FIP 1990), steel
//    too (Cowper-Symonds). The strain rate: v / 2a at the contact, 6 h v / L^2 in bending.
// 3. What fails, if anything (each against its own strength, tension, compression and shear apart):
//    - crushing under the contact: p0 beyond bearing (1.7 f'c, ACI 318) crushes a crater; its volume is the energy
//      that went into the wall locally (Hertz: shared by compliance, (1 - nu^2)/E) over that bearing pressure.
//    - punching shear: F beyond vc pi (2a + h) h (ACI 318 two-way shear, its perimeter half the depth out) pushes a
//      cone out (45 degrees).
//    - bending: F beyond what the plate takes at a point load (yield lines: 2 pi m, with m = ft h^2 / 6 cracking it, or
//      rho fy d^2 (1 - 0.59 rho fy / f'c) for reinforced; each side that ends at an opening, not a support, takes a
//      quarter off). Unreinforced (hollow block, brick, glass), the panel between its supports breaks out. Reinforced
//      (grouted cells, concrete, slabs), it bends and holds unless the energy left beats its plastic hinges turning
//      5 degrees (UFC 3-340-02's limit for severe damage): then it breaks open.
//    The supports are the wall's own construction: where its material changes (a grouted cell, a tie beam, a column,
//    a slab) it's held; where it ends at a window or a hole it's free.
// 4. Through or not (momentum and fracture energy): what broke out is carried along (a perfectly plastic collision:
//    v = m v0 / (m + m_piece)); the cracks round it cost the fracture energy of each layer over their area (the
//    rebar crossing them yields and tears). Energy left over: through, at the speed it leaves; none: it stops in the
//    damage it did, and a wall that nearly went scabs off its back face.
// Not modelled: the building as a whole moving or racking from the blow (it's held; what's cut loose falls,
// VoxelWorld.Settle), friction along a glancing blow, and cracks spreading after the hit.
public static class Impacts
{
    const float H = VoxelWorld.H;
    const float FleshE = 3e5f, SteelE = 2e11f;     // Pa
    const float HingeLimit = 0.087f;               // rad (5 degrees, UFC 3-340-02)
    const float BarStrain = 0.09f, BarDebond = 0.15f;   // ASTM A615 elongation; the length a bar pulls free over (about 10 bar diameters)

    public struct Blow
    {
        public Rigidbody rb; public HumanBody body; public BonePart part;
        public Vector3 at, n;          // where, and the surface's normal (out of it, toward what hit it)
        public float mass, speed, R, E, nu;   // its mass, speed into the surface, contact radius, stiffness
    }

    // the last blow and what it did (for checking: the numbers it worked from)
    public static string Last = "";
    static readonly Dictionary<Object, float> rest = new Dictionary<Object, float>();
    static float restClean;

    // the blow from a collision (seen from the wall or the ground: c.collider is what hit it). A body's parts touch one
    // after another in a hit; the first one takes the whole body's blow and the rest are left for 0.1 s.
    public static bool Read(Collision c, out Blow b)
    {
        b = default;
        var rb = c.rigidbody;
        if (rb == null || c.contactCount == 0) return false;
        var cp = c.GetContact(0);
        b.at = cp.point; b.n = cp.normal;
        if (Vector3.Dot(b.n, rb.worldCenterOfMass - b.at) < 0f) b.n = -b.n;
        b.speed = Mathf.Abs(Vector3.Dot(c.relativeVelocity, b.n));
        b.body = HumanBody.BodyOf(c.collider); b.part = HumanBody.PartOf(c.collider); b.rb = rb;
        Object key = b.body != null ? (Object)b.body : rb;
        if (rest.TryGetValue(key, out float until) && Time.time < until) return false;
        if (b.body != null)
        {
            // a body: all of it behind the blow if his trunk or head hits; a limb brings about half of him
            bool core = b.part == null || b.part.IsTorso || b.part.id == Bone.Head;
            b.mass = b.body.TotalMass * (core ? 1f : 0.5f);
            float h = Mathf.Clamp01(b.body.ImpactHardness);
            b.E = Mathf.Exp(Mathf.Lerp(Mathf.Log(FleshE), Mathf.Log(SteelE), h));
            b.nu = Mathf.Lerp(0.45f, 0.3f, h);
            b.R = Mathf.Max(b.part != null ? b.part.radius : 0.12f, 0.06f);
        }
        else
        {
            b.mass = rb.mass;
            var m = Matter.At(c.collider, b.at, b.n);
            var x = Mech.Of(m == Matter.M.None ? Matter.M.Concrete : m);
            b.E = x.E; b.nu = x.nu;
            var e = c.collider.bounds.extents;
            b.R = Mathf.Clamp(Mathf.Min(e.x, Mathf.Min(e.y, e.z)), 0.03f, 1.5f);
        }
        if (0.5f * b.mass * b.speed * b.speed < 5f) return false;   // (under 5 J: nothing can break; saves the work)
        return true;
    }
    static void Rest(Blow b)
    {
        Object key = b.body != null ? (Object)b.body : b.rb;
        rest[key] = Time.time + 0.1f;
        if (Time.time > restClean) { restClean = Time.time + 10f; var old = new List<Object>(); foreach (var kv in rest) if (kv.Value < Time.time) old.Add(kv.Key); foreach (var k in old) rest.Remove(k); }
    }

    // the peak force when energy `ke` goes into a Hertz contact (K = 4/3 E* sqrt R) in series with a plate of stiffness
    // kp (infinite: the ground, a half-space)
    static float PeakForce(float ke, float K, float kp)
    {
        float lo = 0f, hi = 1e10f;
        for (int i = 0; i < 60; i++)
        {
            float F = Mathf.Sqrt(Mathf.Max(lo, 1e-3f) * hi);   // (bisection in log)
            float d = Mathf.Pow(F / K, 2f / 3f);
            float u = 0.4f * F * d + (kp > 0f && !float.IsInfinity(kp) ? F * F / (2f * kp) : 0f);
            if (u > ke) hi = F; else lo = F;
        }
        return Mathf.Sqrt(Mathf.Max(lo, 1e-3f) * hi);
    }

    // ------------------------------------------------------------------ a wall, a ceiling, a floor (any voxel thing)
    public static void Building(VoxelWorld w, Collision c)
    {
        if (!Read(c, out var b)) return;
        Vector3 into = -b.n;
        if (!w.Probe(b.at, into, out var wall)) return;
        var T = Mech.Of(wall.main);
        float h = wall.glass ? 0.012f : Mathf.Max(wall.hMain, H);               // (a pane: 12 mm laminated)
        float areal = wall.glass ? 2500f * 0.012f : wall.areal;
        float Rp = Mathf.Clamp(0.5f * Mathf.Min(wall.span0 + wall.span1, wall.span2 + wall.span3), 0.2f, 3f);
        float mWall = areal * Mathf.PI * Rp * Rp;
        float m = b.mass, v = b.speed;
        float mu = m * mWall / (m + mWall);
        float ke = 0.5f * mu * v * v;

        // 1. contact and plate
        float c1 = (1f - b.nu * b.nu) / b.E, c2 = (1f - T.nu * T.nu) / T.E;
        float Es = 1f / (c1 + c2), K = 4f / 3f * Es * Mathf.Sqrt(b.R);
        float D = T.E * h * h * h / (12f * (1f - T.nu * T.nu)), kp = 16f * Mathf.PI * D / (Rp * Rp);
        float F = PeakForce(ke, K, kp);
        float delta = Mathf.Pow(F / K, 2f / 3f), a = Mathf.Max(Mathf.Sqrt(b.R * delta), 0.005f);
        float p0 = 3f * F / (2f * Mathf.PI * a * a);
        float eContact = 0.4f * F * delta, eLocal = eContact * c2 / (c1 + c2);

        // 2. strength at this rate
        float rateC = v / (2f * a), rateB = 6f * h * v / (4f * Rp * Rp);
        float ft = T.ft * Mech.Dif(wall.main, rateB, true), fv = T.fv * Mech.Dif(wall.main, rateB, true);
        float fc = T.fc * Mech.Dif(wall.main, rateC, false);
        float fy = T.fy * Mech.Dif(Matter.M.Steel, rateB, true);

        // 3. what fails (the body's other parts are left alone for 0.1 s only once something has: a light brush or a
        // blow the wall takes doesn't hide the real hit a moment later)
        float bearing = 1.7f * fc;
        bool crushed = false;
        if (!wall.glass && p0 > bearing && eLocal > 0f)
        {
            float ap = Mathf.Sqrt(F / (Mathf.PI * bearing));
            float depth = Mathf.Min(eLocal / bearing / (Mathf.PI * ap * ap), wall.hAll);
            if (depth > H * 0.4f) { w.Breakout(b.at, into, ap, ap * 0.7f, 0f, depth, b.n * 2f, out _); crushed = true; Rest(b); }
        }
        float freeK = Mathf.Max(0.5f, 1f - 0.25f * wall.free);
        bool reinforced = T.rho > 0f;
        float mCrack = ft * h * h / 6f;
        float dEff = 0.8f * h;
        float mUlt = reinforced ? T.rho * fy * dEff * dEff * (1f - 0.59f * T.rho * fy / Mathf.Max(fc, 1f)) : mCrack;
        float pCrack = 2f * Mathf.PI * mCrack * freeK, pUlt = 2f * Mathf.PI * Mathf.Max(mUlt, mCrack) * freeK;
        float aLoad = Mathf.Max(a, b.R);   // (a blunt thing loads the wall over its own face, not just its elastic contact)
        float vPunch = fv * Mathf.PI * (2f * aLoad + h) * h;

        Last = $"{(b.body != null ? "body" : b.rb.name)} {m:0} kg at {v:0.0} m/s (R {b.R:0.00}) into {wall.main} h {h:0.000} m, span {Rp:0.0} m: F {F / 1e3:0.0} kN, p0 {p0 / 1e6:0} MPa, cracks at {(reinforced ? pUlt : pCrack) / 1e3:0.0} kN, punches at {vPunch / 1e3:0.0} kN";
        // which goes first as the force rises
        bool punch = F >= vPunch && vPunch <= (reinforced ? pUlt : pCrack);
        bool bend = !punch && F >= (reinforced ? pUlt : pCrack);
        float hinges = 0f;
        if (bend && reinforced)
        {
            // reinforced: it yields and bends; it only breaks open if the energy beyond yield turns its hinges past 5 degrees
            hinges = pUlt * HingeLimit * Rp;
            float beyond = ke - eContact - pUlt * pUlt / (2f * kp);
            if (beyond < hinges) { Last += " -> bends, holds"; Rest(b); Shake(b, ke); return; }   // (bent and cracked, held)
        }
        if (!punch && !bend) { Last += crushed ? " -> holds, surface crushed" : " -> holds"; if (crushed) Shake(b, eLocal); return; }

        Rest(b);
        // 4. the piece that breaks out, the cracks round it, and whether it gets through
        float r0, r1, crackArea, crackLen;
        if (punch)
        {
            // the plug: from the face of what hit, widening to 1.5 h further out at the back (about 34 degrees: the scabbing
            // cones of perforation tests). With it the model's perforation speeds for hard missiles into reinforced
            // concrete land within about 30% of the CEA-EDF formula (fitted to real tests) across 20 kg to 1 t, 10 to
            // 40 cm thick, as near as those formulas agree with each other.
            r0 = Mathf.Max(aLoad, H * 0.5f); r1 = r0 + 1.5f * h;
            crackArea = Mathf.PI * (r0 + r1) * Mathf.Sqrt(h * h + (r1 - r0) * (r1 - r0)); crackLen = 2f * Mathf.PI * r1;
        }
        else { r0 = r1 = Rp; crackLen = 4f * Rp + 2f * Mathf.PI * Rp; crackArea = crackLen * h; }   // (yield lines: four radial cracks and the ring)
        float rMid = 0.5f * (r0 + r1);
        float mPiece = areal * Mathf.PI * rMid * rMid;
        float work = T.Gf * crackArea + wall.gfOthers * crackLen + hinges;
        if (crushed) work += eLocal;   // (what went into crushing under the contact is spent too)
        if (reinforced) work += T.rho * crackLen * h * fy * BarStrain * BarDebond;
        float vTogether = m * v / (m + mPiece);
        float left = 0.5f * (m + mPiece) * vTogether * vTogether - work;
        if (left > 0f)
        {
            float vOut = Mathf.Sqrt(2f * left / (m + mPiece));
            int n = w.Breakout(b.at, into, r0, r1, 0f, wall.hAll, into * vOut, out _);
            Last += $" -> {(punch ? "punched" : "broke")} through at {vOut:0.0} m/s ({n} cubes, cracks {work:0} J)";
            Push(b, into * vOut);
            Shake(b, ke);
        }
        else
        {
            // not through: it cracked, and the back face of what nearly went scabs off
            float nearly = Mathf.Clamp01((0.5f * (m + mPiece) * vTogether * vTogether) / Mathf.Max(work, 1f));
            Last += $" -> {(punch ? "punched" : "cracked")}, stopped (cracks need {work:0} J)";
            if (nearly > 0.5f && wall.hAll > H) w.Breakout(b.at, into, r1 * 0.8f, r1, wall.hAll - H, wall.hAll, into * 2f, out _);
            Shake(b, ke);
        }
    }
    // what got through carries on: the solver stopped it at the wall, so it gets its speed back
    static void Push(Blow b, Vector3 vel)
    {
        Vector3 into = -b.n;
        if (b.body != null)
        {
            foreach (var p in b.body.parts)
                if (p.rb != null && !p.severed) { float now = Vector3.Dot(p.rb.linearVelocity, into); p.rb.AddForce(into * Mathf.Max(0f, vel.magnitude - now), ForceMode.VelocityChange); }
        }
        else { float now = Vector3.Dot(b.rb.linearVelocity, into); b.rb.AddForce(into * Mathf.Max(0f, vel.magnitude - now), ForceMode.VelocityChange); }
    }

    // ------------------------------------------------------------------ the ground (the open world's, the arena's floor)
    // a half-space: the Hertz contact alone. If the mean contact pressure beats the ground's bearing capacity (soils:
    // Bowles; rock and pavement: 1.7 f'c), the energy that went into the ground over that pressure is the volume it
    // throws out of a crater.
    public static void Ground(Collision c, bool terrain)
    {
        if (!Read(c, out var b)) return;
        var gm = Matter.At(c.collider, b.at, -b.n);
        if (gm == Matter.M.None) gm = Matter.M.Soil;
        var G = Mech.Of(gm);
        float m = b.mass, v = b.speed, ke = 0.5f * m * v * v;
        float c1 = (1f - b.nu * b.nu) / b.E, c2 = (1f - G.nu * G.nu) / G.E;
        float K = 4f / 3f / (c1 + c2) * Mathf.Sqrt(b.R);
        float F = PeakForce(ke, K, float.PositiveInfinity);
        float delta = Mathf.Pow(F / K, 2f / 3f), a = Mathf.Max(Mathf.Sqrt(b.R * delta), 0.005f);
        float pMean = F / (Mathf.PI * a * a);
        float q = G.q > 0f ? G.q : 1.7f * G.fc * Mech.Dif(gm, v / (2f * a), false);
        if (pMean <= q) return;
        float eGround = 0.4f * F * delta * c2 / (c1 + c2);
        float vol = eGround / q;
        if (vol < H * H * H * 1.5f) return;
        Rest(b);
        float r = Mathf.Clamp(Mathf.Pow(vol / 0.84f, 1f / 3f), H, 4f);   // (a bowl half as deep as it's wide: 0.84 r^3)
        if (terrain) VoxelTerrain.Dig(b.at, r, r * 0.4f); else VoxelFloor.DigAt(b.at, r, r * 0.4f);
        var mp = Matter.Of(gm);
        Matter.Burst(b.at, b.n, mp.dustColour, mp.dust * Mathf.Clamp(r * 3f, 0.5f, 6f), mp.sparks, r);
        Shake(b, eGround);
    }

    static void Shake(Blow b, float joules)
    {
        if (joules < 3000f || HumanCamera.Main == null) return;
        HumanCamera.Main.Shake(Mathf.Clamp(joules / 60000f, 0.15f, 1f), b.at);
    }
}
