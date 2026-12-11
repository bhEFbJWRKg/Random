// GIANT: grow huge or shrink tiny. His whole body scales (the parts hang off his root object, so the root is scaled and
// moved so his hips stay where they are); weight, strength, stride and the camera go with it.
// E grow, Z shrink, F punch, X smallest/biggest (Size Shift).
using UnityEngine;

public class PowerGiant : PowerBehaviour, IDamageFilter
{
    public override string Id => "giant";
    static readonly float[] Sizes = { 0.125f, 0.25f, 0.5f, 1f, 1.5f, 2f, 3f, 5f };
    const int Normal = 3;
    int level = Normal;
    float s = 1f, want = 1f, burstUntil;      // s: his size now; want: where the smooth growth has got to
    bool hooked;

    int MaxLevel => Normal + 1 + A;         // 1.5x, then 2, 3, 5
    int MinLevel => Normal - B;             // 0.5, 0.25, 0.125
    float Target => Sizes[level];

    protected override void Begin() { if (!hooked) { motion.Stepped += Step_; body.Bumped += Bumped; hooked = true; } }
    protected override void End()
    {
        if (hooked) { motion.Stepped -= Step_; body.Bumped -= Bumped; hooked = false; }
        if (passing != null) { Pass(passing, false); passing = null; }
        level = Normal; burstUntil = 0f; want = 1f; Apply(1f);
        motion.scaledPhysics = false; body.SetStrengthBoost(1f); health.impactScale = 1f; motion.speedScale = 1f; motion.jumpScale = 1f;
    }

    protected override void Tick(float dt)
    {
        if (Tap(K.eKey)) level = Mathf.Min(level + 1, MaxLevel);
        if (Tap(K.zKey)) level = Mathf.Max(level - 1, MinLevel);
        if (Cap && Tap(K.xKey)) level = level == MaxLevel ? MinLevel : MaxLevel;
        level = Mathf.Clamp(level, MinLevel, MaxLevel);
        float t = Target;
        // growing takes a moment (in steps of size, so small and big feel the same); Size Shift: instant
        // (the smooth size runs on its own, so a fast frame rate's tiny steps still add up)
        want = Cap || Time.time < burstUntil ? t : Mathf.Exp(Mathf.MoveTowards(Mathf.Log(want), Mathf.Log(t), dt * 1.4f));
        // he follows it in steps of at least 4% (or straight to the size it's heading for): each step rebuilds his joints
        if (Mathf.Abs(want - s) > 0.0001f && (Mathf.Abs(want - t) < 0.0001f || Mathf.Abs(want - s) / s > 0.04f)) Apply(want);
    }

    void Apply(float ns)
    {
        s = ns;
        body.SetSize(s);                // taller (or shorter), not just fatter
        body.SetMassScale(s * s);
        // and moving just like a normal man at that size: muscle for his longer, heavier limbs, gravity, balance and
        // stride all scaled with him (see HumanMotion.scaledPhysics), so he walks, keeps his feet and punches as usual
        motion.scaledPhysics = Mathf.Abs(s - 1f) > 0.001f;
        body.SetStrengthBoost(s * s);
        // big, he lumbers: the bigger, the slower he goes (0.87x at 1.5x, 0.78x at 2x, 0.68x at 3x, 0.57x at 5x a normal
        // man's speed, in huge slow strides); shrunk, he goes as fast as a man his size
        motion.speedScale = s > 1f ? Mathf.Pow(s, -0.35f) : s;
        motion.jumpScale = s;
        health.impactScale = Mathf.Max(1f, s);
    }

    // ------------------------------------------------------------------ footsteps of a giant
    // Every step at 1.5x and up thumps: a ring of dust off the floor and a jolt of the camera, more the bigger he is;
    // from 3x each foot presses a footprint into the floor. Stomp I: each step sends out a shockwave that knocks people
    // (and loose things) over and away. Stomp II: whoever is under the foot is crushed.
    void Step_(Vector3 at)
    {
        if (!On || s < 1.5f) return;
        PowerWave.Impact(at, Vector3.up, 0.45f * s);
        // a footprint pressed into the floor: flat, no rim, never deeper than one step (he'd wade through his own
        // holes and slow right down otherwise), and only once he's big enough that it can't trip him
        // (pressed at the ground under the foot: the foot itself is above it)
        if (s >= 2f && VoxelFloor.Any)
        {
            Vector3 g = Ground(at, 0.6f * s);
            VoxelFloor.DentAt(g, 0.13f * s);
            // huge, the ground cracks round the print too
            if (s >= 3.5f) VoxelFloor.DigAt(g + Vector3.down * 0.05f, 0.09f * s, 0.06f * s);
        }
        if (AS >= 1) PowerWave.Hit(at, 1.1f * s, 1.3f * s, body, 0f);
        if (AS >= 2)
        {
            // anything right under the foot
            PowerFx.Near(at + Vector3.up * 0.15f * s, 0.35f * s, body);
            foreach (var hb in PowerFx.People)
            {
                var h = hb.GetComponent<HumanHealth>(); if (h == null) continue;
                var p = PowerFx.Nearest(hb, at);
                h.Blunt(p, 2f + s);
                if (!p.IsTorso && p.id != Bone.Head) h.Break(p);
                PowerFx.Launch(hb, Vector3.down * 3f);
                BloodFX.Burst(at, 0.2f * s, 1f);
            }
        }
    }

    // ------------------------------------------------------------------ his body smashing the arena
    // Big (1.4x and up), any part of him hitting a wall, pillar or cover knocks a hole as big as that part; anything but
    // his feet hitting the floor hard (falling over) blows a crater, and his body landing makes a shockwave.
    float bumpRest;
    void Bumped(BonePart p, Collision c)
    {
        if (!On || s < 1.4f || Time.time < bumpRest || c.contactCount == 0) return;
        var cp = c.GetContact(0);
        float dv = Mathf.Abs(Vector3.Dot(c.relativeVelocity, cp.normal)) / s;      // how hard, at his scale
        bool foot = p.id == Bone.FootL || p.id == Bone.FootR || p.id == Bone.ShinL || p.id == Bone.ShinR;
        if (c.collider.GetComponent<VoxelHit>() != null)
        {
            if (dv < 1.2f) return;
            bumpRest = Time.time + 0.06f;
            VoxelWorld.Blast(cp.point, p.radius * s * Mathf.Clamp(dv / 3f, 0.7f, 1.6f));
            PowerWave.Impact(cp.point, cp.normal, 0.4f * s);
            return;
        }
        if (foot || dv < 2.5f || !VoxelFloor.IsGround(c.collider)) return;
        bumpRest = Time.time + 0.15f;
        float k = Mathf.Clamp(dv / 4f, 0.5f, 2f), dig = 0.16f * s * k;
        if (p.IsTorso || p.id == Bone.Head) PowerWave.Hit(cp.point, 1.2f * s * k, 1.6f * s * k, body, dig);    // he's come down
        else { if (VoxelFloor.Any) VoxelFloor.DigAt(cp.point, dig, dig * 0.45f); PowerWave.Impact(cp.point, Vector3.up, 0.5f * s * k); }
    }

    // carrying (PowerCarry.cs): he lifts 60 kg times his weight squared (he's size² heavier): about 300 kg at 1.5x,
    // 1 t at 2x, 5 t at 3x, 37 t at 5x. Big enough to weigh over 140 kg, he rips lumps out of walls, as big as he is.
    protected override float Capacity => 60f * body.MassScale * body.MassScale;
    // his punch knocks holes in walls and craters in the floor, as big as he is
    protected override float PunchCrater => s >= 1.4f ? 0.22f * s : 0f;

    protected override float PunchForce
    {
        get
        {
            if (s < 1f && BS >= 1) return 1.6f;                         // Micro Punch I: full strength
            return 1.6f * s;
        }
    }
    // Micro Punch II: shrunk, the punch hits with enormous knockback: people are sent flying, loose things too, with a burst of air off the fist out of all proportion to its size
    bool MicroKnock => s < 0.99f && BS >= 2;
    protected override float PunchKnock => MicroKnock ? 7f : 1f;
    protected override void OnPunch(BonePart target, HumanBody who, Vector3 at, Vector3 dir)
    {
        if (!MicroKnock || who == null) return;
        // the body he sends flying tears away right past him: for half a second it passes through him (it was smashing
        // into him at 17 m/s and killing him), and anything else he bumps into then hurts him less
        Pass(who, true); passing = who; passEnd = Time.time + 0.5f;
        health.softLandingUntil = Time.time + 0.5f;
        PowerFx.Launch(who, (dir + Vector3.up * 0.35f).normalized * 17f);
        PowerFx.Knock(who);
        PowerWave.Impact(at, -dir, 2.5f);
        if (HumanCamera.Main != null) HumanCamera.Main.Shake(0.25f, at);
    }

    HumanBody passing; float passEnd;
    void Pass(HumanBody other, bool through)
    {
        if (other == null || other.parts == null) return;
        foreach (var a in body.parts)
            if (a != null && a.col != null)
                foreach (var b in other.parts) if (b != null && b.col != null) Physics.IgnoreCollision(a.col, b.col, through);
    }
    protected override void Step(float dt)
    {
        if (passing != null && Time.time > passEnd) { Pass(passing, false); passing = null; }
    }

    public float DamageScale(BonePart p, DamageKind kind) => !On || s <= 1f ? 1f : 1f / Mathf.Pow(s, 0.7f);

    protected override string Hint()
    {
        string s_ = "GIANT: x" + Sizes[level] + "   E grow";
        if (B >= 1) s_ += "   Z shrink"; else s_ += "   Z back down";
        if (Cap) s_ += "   X smallest/biggest";
        if (s >= 1.4f) s_ += CarryHint();
        return s_;
    }
}
