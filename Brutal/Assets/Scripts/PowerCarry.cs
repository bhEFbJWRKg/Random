// Carrying, shared by the powers that make him strong enough (Density heavy, Giant big): how much he can lift is the
// power's Capacity. Hold a mouse button with a hand on something heavy to lift it (or drag it if it's too heavy), F
// throws it; heavy enough (over 140 kg), hold on to a wall to rip a lump out into your fist, F smashes with it, let go
// throws it.
using System.Collections.Generic;
using UnityEngine;

public abstract partial class PowerBehaviour
{
    // the keys (from Update, before the punch)
    void CarryKeys(float dt)
    {
        // F with something in his arms: throw it, as hard as he can for its weight
        if (carried != null && Tap(K.fKey))
        {
            float speed = Mathf.Clamp(Capacity / Mathf.Max(1f, carried.mass) * 10f, 4f, 28f);
            CorpseFreeze.Wake(carried);
            carried.linearVelocity = AimDir * speed + Vector3.up * 1.5f;
            if (HumanCamera.Main != null) HumanCamera.Main.Shake(Mathf.Clamp(carried.mass / 4000f, 0.05f, 0.35f), Centre);
            EndCarry(); thrownAt = Time.time;
        }
        // F with a lump of wall in his fist: smash with it
        if (chunk != null && chunkPunchT < 0f && Tap(K.fKey)) { chunkPunchT = 0f; chunkHit = false; }
        ChunkPunch(dt);
    }

    protected string CarryHint()
    {
        if (chunk != null) return "   LUMP IN HAND: F smash   let go to throw";
        if (carried != null) return "   CARRYING " + Mathf.RoundToInt(carried.mass) + " kg" + (carried.mass > Capacity ? " (too heavy, dragging)" : "") + "   F throw";
        return "   lifts " + Mathf.RoundToInt(Capacity) + " kg   you weigh " + Mathf.RoundToInt(body.TotalMass) + " kg" + (CanRip ? ": rips walls" : "");
    }

    // ------------------------------------------------------------------ carrying
    // The heavier he is, the more he can lift: 60 kg at his normal weight, times his weight squared (15 kg light, 540 kg
    // heavy, 1500 kg heavy with Iron I, thousands as a Neutron Star). Hold a mouse button with a hand on something:
    // light things (under 15 kg) and people are grabbed as before; anything heavier he holds out in front of him where
    // you aim (press the other button too and both arms take it). Too heavy to lift, it stays on the floor under its
    // full weight and he hauls it along by the spot he grabbed (pulling along the ground takes twice what he can lift).
    // Either way he's tied to it: he can't walk off further than he can reach, it holds him back, and if it gets torn
    // away from him he lets go. F throws it.
    // Weighing over 140 kg (heavy, or more), holding on to a wall, pillar or cover wall rips a lump out of it
    // into his fist: F smashes with it (big hits, craters, and the lump wears away as it hits), and letting go of the
    // button throws it where you aim.
    protected virtual float Capacity => 0f;                 // kg he can lift (0: this power doesn't carry)
    const float RipWeight = 140f;
    protected bool CanRip => body.TotalMass > RipWeight;
    // the biggest lump he rips out: 4x4x4 cubes at normal size, as much bigger as he is
    int RipCubes => Mathf.Clamp(Mathf.RoundToInt(Capacity * 0.85f / CubeMass), 30, Mathf.Clamp(Mathf.RoundToInt(64f * body.Size * body.Size * body.Size), 64, 1500));
    bool CarryBusy => carried != null || chunk != null || Time.time - thrownAt < 0.3f;
    protected Rigidbody carried; Vector3 carryGrip; float carryDist; int carrySides;   // 1 left hand, 2 right hand
    float ripT, thrownAt = -10f;
    static readonly Collider[] handCols = new Collider[8];
    const float CubeMass = VoxelWorld.H * VoxelWorld.H * VoxelWorld.H * 2400f;
    // the lump in his fist
    protected Rigidbody chunk; int chunkSide; Quaternion chunkRot; float chunkR, chunkPunchT = -1f, unignoreAt; bool chunkHit, ignoring;
    readonly List<Collider> chunkCols = new List<Collider>(), thrownCols = new List<Collider>();

    void Carry(float dt)
    {
        if (ignoring && Time.time > unignoreAt) { Ignore(thrownCols, false); thrownCols.Clear(); ignoring = false; }
        if (chunk != null) { HoldChunk(); return; }
        if (carried == null) { Reach(dt); return; }
        if (!carried) { EndCarry(); return; }                                    // it crumbled away
        if (motion.Reaching(-1)) carrySides |= 1;
        if (motion.Reaching(1)) carrySides |= 2;
        bool held = ((carrySides & 1) != 0 && motion.Reaching(-1)) || ((carrySides & 2) != 0 && motion.Reaching(1));
        if (!held) { EndCarry(); return; }
        motion.noGrabL = motion.aimL = (carrySides & 1) != 0;
        motion.noGrabR = motion.aimR = (carrySides & 2) != 0;

        float mass = carried.mass, cap = Capacity, g = -Physics.gravity.y;
        bool lift = mass <= cap;
        Vector3 grip = carried.transform.TransformPoint(carryGrip);
        // tied to it: no walking off further than he can reach
        Vector3 point = lift ? carried.worldCenterOfMass : grip;
        float reach = (lift ? carryDist + 0.6f : 1f) * body.Size, dist = Vector3.Distance(Centre, point);
        if (dist > reach + 1.5f * body.Size) { EndCarry(); return; }          // torn out of his hands
        if (dist > reach) Tether((point - Centre) / dist, dist - reach);

        Vector3 target = Centre + Vector3.up * 0.15f * body.Size + AimDir * carryDist;
        CorpseFreeze.Wake(carried);
        if (lift)
        {
            // held up out in front of him where you aim, steady in his hands
            Vector3 at = carried.worldCenterOfMass;
            Vector3 want = Vector3.ClampMagnitude((target - at) * 7f, 12f);
            Vector3 acc = (want - carried.linearVelocity) * 9f;
            Vector3 fh = Vector3.ClampMagnitude(new Vector3(acc.x, 0f, acc.z) * mass, cap * g * 0.9f);
            float fv = Mathf.Clamp((acc.y + g) * mass, 0f, cap * g * 1.25f);
            carried.AddForce(fh + Vector3.up * fv);
            carried.angularVelocity *= 1f - Mathf.Clamp01(4f * dt);
        }
        else
        {
            // too heavy to lift: no lift at all. He hauls on the spot he grabbed, along the ground, towards where he
            // stands (a hand's length in front of him), so it scrapes and tips along after him
            Vector3 pullTo = Centre + Vector3.ProjectOnPlane(point - Centre, Vector3.up).normalized * 0.7f * body.Size;
            Vector3 to = pullTo - grip; to.y = 0f;
            Vector3 v = carried.GetPointVelocity(grip); v.y = 0f;
            Vector3 want = Vector3.ClampMagnitude(to * 3f, 3f);
            Vector3 fh = Vector3.ClampMagnitude((want - v) * mass * 6f, cap * g * 2f);
            carried.AddForceAtPosition(fh, grip);
        }
    }

    // past his reach: whatever he's holding holds him back (he can't move away from it, and it draws him in)
    void Tether(Vector3 toward, float excess)
    {
        foreach (var p in body.parts)
        {
            if (p == null || p.rb == null || p.severed || p.rb.isKinematic) continue;
            float away = Vector3.Dot(p.rb.linearVelocity, toward);
            if (away < 0f) p.rb.linearVelocity -= toward * away;
            p.rb.AddForce(toward * Mathf.Min(excess, 0.5f) * 40f, ForceMode.Acceleration);
        }
    }

    // a hand reaching out: something heavy to carry, or (heavy enough) a wall to rip a lump out of
    void Reach(float dt)
    {
        bool reaching = false;
        for (int side = -1; side <= 1 && carried == null && chunk == null; side += 2)
        {
            if (!motion.Reaching(side)) continue;
            reaching = true;
            var hand = body[side < 0 ? Bone.HandL : Bone.HandR];
            if (hand.severed) continue;
            int n = Physics.OverlapSphereNonAlloc(hand.t.position, 0.14f * body.Size, handCols, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n && carried == null && chunk == null; i++)
            {
                var c = handCols[i];
                if (HumanBody.BodyOf(c) != null) continue;
                var rb = c.attachedRigidbody;
                if (rb != null && !rb.isKinematic)
                {
                    if (rb.mass >= 15f) StartCarry(rb, side, hand.t.position);
                    continue;
                }
                var vh = c.GetComponentInParent<VoxelHit>();
                if (vh == null || vh.world == null || !CanRip) continue;
                // hold on a moment and a lump tears out into his fist
                ripT += dt;
                if (ripT < 0.35f) break;
                ripT = 0f;
                var lump = vh.world.TearOff(hand.t.position, RipCubes);
                if (lump == null) break;
                PowerWave.Impact(hand.t.position, (Centre - hand.t.position).normalized, 2.5f);
                Equip(lump, side);
            }
        }
        if (!reaching) ripT = 0f;
    }

    void StartCarry(Rigidbody rb, int side, Vector3 handAt)
    {
        carried = rb; carrySides = side < 0 ? 1 : 2; ripT = 0f;
        carryGrip = rb.transform.InverseTransformPoint(handAt);
        motion.Release(side);
        var cols = new List<Collider>(); rb.GetComponentsInChildren<Collider>(cols);
        float extent = Extent(cols, 0.3f);
        carryDist = Mathf.Clamp(extent + 0.5f * body.Size, 0.8f * body.Size, 6f);
    }

    static float Extent(List<Collider> cols, float fallback)
    {
        Bounds b = default; bool any = false;
        foreach (var c in cols) { if (c == null) continue; if (any) b.Encapsulate(c.bounds); else { b = c.bounds; any = true; } }
        return any ? Mathf.Max(b.extents.x, Mathf.Max(b.extents.y, b.extents.z)) : fallback;
    }

    void EndCarry()
    {
        carried = null; carrySides = 0;
        motion.noGrabL = motion.noGrabR = false; motion.aimL = motion.aimR = false;
    }

    // ---- the lump in his fist: it goes where his hand goes (it doesn't knock into his own arm)
    void Equip(Rigidbody rb, int side)
    {
        chunk = rb; chunkSide = side; chunkPunchT = -1f;
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        chunkCols.Clear(); rb.GetComponentsInChildren<Collider>(chunkCols);
        Ignore(chunkCols, true);
        chunkR = Extent(chunkCols, 0.3f);
        var hand = body[side < 0 ? Bone.HandL : Bone.HandR];
        chunkRot = Quaternion.Inverse(hand.t.rotation) * rb.rotation;
        motion.Release(side);
        if (side < 0) motion.noGrabL = true; else motion.noGrabR = true;
    }

    // where the lump sits: in his palm, sticking out past the fist
    Vector3 ChunkAt(BonePart hand) => hand.t.position + hand.t.rotation * Vector3.down * (0.04f * body.Size + chunkR * 0.7f);

    void HoldChunk()
    {
        var hand = body[chunkSide < 0 ? Bone.HandL : Bone.HandR];
        if (!chunk || hand.severed) { Unequip(false); return; }
        // keep it centred on the fist (its own middle, not its corner)
        Vector3 off = chunk.worldCenterOfMass - chunk.position;
        chunk.MovePosition(ChunkAt(hand) - off);
        chunk.MoveRotation(hand.t.rotation * chunkRot);
        if (!motion.Reaching(chunkSide) && chunkPunchT < 0f) Unequip(true);   // let go: thrown
    }

    void Unequip(bool thrown)
    {
        if (chunk)
        {
            chunk.isKinematic = false;
            CorpseFreeze.Wake(chunk);
            if (thrown)
            {
                float speed = Mathf.Clamp(Capacity / Mathf.Max(1f, chunk.mass) * 12f, 8f, 30f);
                chunk.linearVelocity = AimDir * speed + Vector3.up * 1f;
                if (HumanCamera.Main != null) HumanCamera.Main.Shake(0.15f, Centre);
                thrownAt = Time.time;
            }
            // it passes his own body a moment longer, then knocks into him like anything else
            thrownCols.AddRange(chunkCols); ignoring = true; unignoreAt = Time.time + 0.4f;
        }
        chunk = null; chunkCols.Clear(); chunkPunchT = -1f;
        motion.noGrabL = motion.noGrabR = false; motion.aimL = motion.aimR = false;
    }

    void Ignore(List<Collider> cols, bool ignore)
    {
        foreach (var c in cols)
        {
            if (c == null) continue;
            foreach (var p in body.parts) if (p != null && p.col != null) Physics.IgnoreCollision(p.col, c, ignore);
        }
    }

    // a smash with the lump: like a punch (wind-up, swing), but it hits with the whole lump, much harder, and craters
    // what it hits. The lump chips away a little each time.
    void ChunkPunch(float dt)
    {
        if (chunkPunchT < 0f) return;
        if (chunk == null || !chunk) { chunkPunchT = -1f; return; }
        chunkPunchT += dt;
        var hand = body[chunkSide < 0 ? Bone.HandL : Bone.HandR];
        bool swing = chunkPunchT > 0.08f && chunkPunchT < 0.4f;
        if (chunkSide < 0) motion.aimL = swing; else motion.aimR = swing;
        if (hand.rb != null)
        {
            if (chunkPunchT < 0.08f) hand.rb.AddForce((-AimDir + Vector3.up) * 40f, ForceMode.Acceleration);
            else if (chunkPunchT < 0.22f) hand.rb.AddForce(AimDir * 130f, ForceMode.Acceleration);
        }
        if (!chunkHit && chunkPunchT > 0.1f && chunkPunchT < 0.4f)
        {
            Vector3 c = ChunkAt(hand);
            int n = Physics.OverlapSphereNonAlloc(c + AimDir * chunkR * 0.3f, chunkR * 0.9f, handCols, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n && !chunkHit; i++)
            {
                var col = handCols[i];
                if (col.attachedRigidbody == chunk || HumanBody.BodyOf(col) == body) continue;
                // (ClosestPoint only works on simple shapes and convex meshes: the ground's chunks aren't)
                bool simple = !(col is MeshCollider mc) || mc.convex;
                Vector3 at = simple ? col.ClosestPoint(c) : col.bounds.ClosestPoint(c), dir = AimDir;
                Vector3 normal = (c - at).sqrMagnitude > 1e-6f ? (c - at).normalized : -dir;
                float force = PunchForce * 1.8f;
                var part = HumanBody.PartOf(col);
                if (part != null) { PowerFx.Hit(part, at, dir, force); var hb = HumanBody.BodyOf(col); if (hb != null) PowerFx.Knock(hb); }
                else
                {
                    if (col.attachedRigidbody != null && col.GetComponent<VoxelHit>() == null) PowerFx.Impulse(col.attachedRigidbody, dir * 12f * force, at);
                    else PowerWave.Crater(at, normal, Mathf.Max(PunchCrater, 0.25f) * 1.6f + 0.2f, col);
                }
                chunkHit = true;
                PowerWave.Impact(at, normal, 3f);
                // the lump chips where it hit
                VoxelWorld.Blast(at - dir * 0.12f, VoxelWorld.H * 0.9f);
            }
        }
        if (chunkPunchT > 0.55f) { chunkPunchT = -1f; motion.aimL = motion.aimR = false; }
    }

}
