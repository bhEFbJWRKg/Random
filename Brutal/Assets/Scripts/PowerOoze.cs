// OOZE: his body turns liquid. Bullets pass through, he seeps through cracks, wraps round people, splashes
// apart and comes back together. The moves (seep, splash, engulf, the wave) are in PowerOozeMoves.cs.
// E liquid, Z seep (Seep II), V splash apart (Splash), F fling who you're engulfing, X Primordial Soup.
// Liquid, he's glossy green slime (HumanGoo.shader), hunched over, and blobs of him sag off him, stretch and drip to
// the floor in little puddles. From the waist down he's melted into one big blob of slime he slides around on (WASD,
// Shift faster, Space hops), leaving a slime trail. Anything cut off him while liquid falls off as goo and melts into a
// puddle; the goo grows back half of what was lost (a lost arm comes back as half an upper arm).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public partial class PowerOoze : PowerBehaviour, IBulletProof, IDamageFilter
{
    public override string Id => "ooze";
    static readonly Color GooTint = new Color(0.35f, 0.75f, 0.25f, 0.85f), GooPuddle = new Color(0.02f, 0.62f, 0.02f);
    bool liquid; float liquidUntil;

    float Duration => A >= 3 ? float.PositiveInfinity : A >= 2 ? 8f : A >= 1 ? 4f : 2f;

    protected override void End()
    {
        SetLiquid(false);
        motion.hunch = 0f; Goo(false); drips.Clear();
        Slide(false); body.lostLook = null; BloodFX.GooBodies.Remove(body);
        if (regen != null) regen.gooMode = false;
        health.Survives = null; alive = false;
        if (Hidden) Hide(false);
        StopMove(); held = null;
        body.SetFx(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0));
    }

    void SetLiquid(bool on)
    {
        liquid = on; body.formless = on;
        if (on) liquidUntil = Time.time + Duration; else held = null;
        health.noFallDamage = on;
        // solid again with no head: that's it
        var head = body[Bone.Head];
        if (!on && !health.IsDead && (head == null || head.severed || head.gone)) health.Die("Turned solid without a head");
    }

    protected override void Tick(float dt)
    {
        bool busy = move != Move.None;
        if (!busy && Tap(K.eKey)) SetLiquid(!liquid);
        if (liquid && Time.time > liquidUntil && !busy) SetLiquid(false);
        if (!busy && liquid && AS >= 2 && Tap(K.zKey)) StartSeep();
        else if (!busy && BS >= 1 && Tap(K.vKey)) StartSplash();
        else if (!busy && Cap && waveCd.Ok && Tap(K.xKey)) StartWave();
        else if (held != null && Tap(K.fKey)) Fling();
        TickMove(dt);

        bool wet = liquid || move != Move.None;
        Goo(wet);
        if (GooMat() != null) body.SetFx(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0));
        else
        {
            // no goo shader in the project: just tint him
            float wob = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
            body.SetFx(wet ? GooTint : new Color(0, 0, 0, 0), wet ? new Color(0.02f * wob, 0.06f * wob, 0.01f * wob, 0f) : new Color(0, 0, 0, 0));
        }
        motion.hunch = 0f;                                // (the slide poses him itself)
        body.lostLook = wet ? GooMat() : null;
        // he bleeds slime while liquid
        bool bleedsGoo = wet && !ghost;
        if (bleedsGoo != BloodFX.GooBodies.Contains(body)) { if (bleedsGoo) BloodFX.GooBodies.Add(body); else BloodFX.GooBodies.Remove(body); }
        Drips(dt, wet && !ghost);
        if (wet && !ghost) DrawBlob(dt);
        DrawEngulf();
        TickFeeds(dt);
        GooLife();
    }

    protected override bool HasPunch => held == null && Time.time - flungAt > 0.3f;

    protected override void Step(float dt)
    {
        if (!On) return;
        bool wet = liquid || move != Move.None;
        Slide(wet && !ghost);
        if (sliding) SlideMove(dt);
        if (move == Move.Wave) WavePush(dt);
        motion.noControl = sliding || ghost || Hidden;
        Engulf(dt);
    }

    public int Bullet(BonePart p, RaycastHit hit, Vector3 dir, float energy) => On && liquid ? 1 : 0;
    public float DamageScale(BonePart p, DamageKind kind) => !On || !liquid ? 1f : kind == DamageKind.Blunt ? 0.2f : 0.5f;

    // ------------------------------------------------------------------ the goo look
    static Material GooMat() => SlimeLook.Mat;      // (one slime look for everything: SlimeLook.cs)

    bool gooOn;
    // his body drawn in goo instead of skin (checked every frame: a wound can add a new piece of his surface)
    void Goo(bool on)
    {
        var m = GooMat();
        if (dissolved || m == null || (!on && !gooOn)) return;
        gooOn = on;
        foreach (var p in body.parts)
        {
            // only what's still on him: a bit that came off keeps the look it came off with (goo if he was liquid)
            if (p == null || p.rends == null || p.severed) continue;
            var want = on ? m : body.Material;
            foreach (var r in p.rends) if (r != null && r.sharedMaterial != want) r.sharedMaterial = want;
        }
    }

    // ---- blobs drooping off him: one swells on his surface, sags and stretches downwards on a thinning neck, lets go,
    // falls, and leaves a small puddle where it lands. Data only, at most 16 at once.
    class Drip { public BonePart part; public Vector3 local; public float age, hang, size; public bool falling; public Vector3 pos, vel; }
    readonly List<Drip> drips = new List<Drip>();
    float nextDrip;
    static readonly RaycastHit[] dripHits = new RaycastHit[6];

    void Drips(float dt, bool wet)
    {
        if (wet && Time.time > nextDrip && drips.Count < 16)
        {
            nextDrip = Time.time + Random.Range(0.08f, 0.2f);
            var p = body.parts[Random.Range(0, body.parts.Length)];
            if (p != null && !p.severed && !p.gone && p.id != Bone.FootL && p.id != Bone.FootR && !(sliding && IsLeg(p.id)))
            {
                Vector3 axis = (p.b - p.a).sqrMagnitude > 1e-6f ? (p.b - p.a).normalized : Vector3.up;
                Vector3 r = Vector3.ProjectOnPlane(Random.onUnitSphere, axis).normalized;
                Vector3 at = p.id == Bone.Head ? p.a + Vector3.up * 12.6f * HumanBody.P + Random.onUnitSphere * p.radius * 0.9f
                                               : Vector3.Lerp(p.a, p.b, Random.Range(0.1f, 0.9f)) + r * p.radius * 0.85f;
                drips.Add(new Drip { part = p, local = at, hang = Random.Range(0.6f, 1.3f), size = Random.Range(0.022f, 0.04f) });
            }
        }
        var m = GooMat();
        for (int i = drips.Count - 1; i >= 0; i--)
        {
            var d = drips[i];
            d.age += dt;
            float s = d.size * body.Size;
            if (!d.falling)
            {
                if (d.part.severed || d.part.gone) { drips.RemoveAt(i); continue; }
                Vector3 root = d.part.t.TransformPoint(d.local);
                float k = Mathf.Clamp01(d.age / d.hang);
                float sag = (0.01f + 0.07f * k * k) * body.Size;                       // it slides and stretches down
                d.pos = root + Vector3.down * sag;
                if (m != null)
                {
                    float r = s * Mathf.Lerp(0.5f, 1f, k);
                    Graphics.RenderMesh(new RenderParams(m), PowerFx.Sphere, 0, Matrix4x4.TRS(d.pos, Quaternion.identity, new Vector3(r, r * (1f + 0.6f * k), r) * 2f));
                    // the neck it hangs by, thinning as it goes
                    Vector3 mid = (root + d.pos) * 0.5f; float neck = r * Mathf.Lerp(0.8f, 0.35f, k);
                    Graphics.RenderMesh(new RenderParams(m), PowerFx.Sphere, 0, Matrix4x4.TRS(mid, Quaternion.identity, new Vector3(neck, Mathf.Max(neck, (d.pos - root).magnitude * 0.5f + neck), neck) * 2f));
                }
                if (k >= 1f || !wet)
                {
                    d.falling = true;
                    d.vel = d.part.rb != null ? d.part.rb.GetPointVelocity(d.pos) : Vector3.zero;
                }
                continue;
            }
            // falling
            d.vel += Physics.gravity * dt;
            Vector3 step = d.vel * dt; float len = step.magnitude;
            bool landed = false;
            if (len > 1e-5f)
            {
                CollisionBubbles.Ray(d.pos, step / len, len + 0.02f);
                int n = Physics.RaycastNonAlloc(d.pos, step / len, dripHits, len + 0.02f, ~0, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue; Vector3 at = Vector3.zero;
                for (int q = 0; q < n; q++) if (dripHits[q].distance < best && HumanBody.BodyOf(dripHits[q].collider) != body) { best = dripHits[q].distance; at = dripHits[q].point; }
                if (best < float.MaxValue) { landed = true; HumanDebris.Slime(at + Vector3.up * 0.005f, s * Random.Range(2.2f, 3.2f), 0.15f, 2.5f); }
                else d.pos += step;
            }
            if (landed || d.age > d.hang + 2f) { drips.RemoveAt(i); continue; }
            if (m != null)
            {
                float stretch = Mathf.Clamp(d.vel.magnitude * 0.08f, 0f, 0.8f);
                Graphics.RenderMesh(new RenderParams(m), PowerFx.Sphere, 0, Matrix4x4.TRS(d.pos, Quaternion.FromToRotation(Vector3.up, d.vel.sqrMagnitude > 0.01f ? -d.vel.normalized : Vector3.up), new Vector3(s, s * (1f + stretch), s) * 2f));
            }
        }
    }

    // ------------------------------------------------------------------ sliding on a blob
    // His legs are folded away inside a big blob of slime (hidden, not bumping into anything) and he moves himself:
    // held up at blob height over the floor, hunched right over, turning to where he's going.
    bool sliding; float trailT, slideYaw;
    static readonly RaycastHit[] groundHits = new RaycastHit[12];
    static bool IsLeg(Bone id) => id == Bone.ThighL || id == Bone.ThighR || id == Bone.ShinL || id == Bone.ShinR || id == Bone.FootL || id == Bone.FootR;
    float BlobHeight => 0.72f * body.Size;

    void Slide(bool on)
    {
        if (on != sliding)
        {
            sliding = on;
            motion.externalPose = on;
            motion.noControl = on || ghost || Hidden;
            if (on) slideYaw = Chest.t.eulerAngles.y;
            foreach (var p in body.parts) if (p.rb != null && !p.severed) p.rb.useGravity = !on;
        }
        // the legs: away inside the blob while sliding (checked every step: a split or a seep shows them again)
        foreach (var p in body.parts)
        {
            if (p.severed && p.rb != null && !p.rb.useGravity) p.rb.useGravity = true;   // a bit that came off falls
            if (on && !p.severed && p.rb != null && p.rb.useGravity) p.rb.useGravity = false;   // (one that grew back too)
            if (!IsLeg(p.id) || p.severed || Hidden || ghost) continue;   // (a move runs his body itself)
            if (p.col != null && p.col.enabled == on) p.col.enabled = !on;
            p.SetVisible(!on);
        }
    }

    float GroundY(Vector3 at)
    {
        CollisionBubbles.Ray(at + Vector3.up * 0.3f, Vector3.down, 4f);
        int n = Physics.RaycastNonAlloc(at + Vector3.up * 0.3f, Vector3.down, groundHits, 4f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue, y = at.y - 0.9f;
        for (int i = 0; i < n; i++)
        {
            var h = groundHits[i];
            if (HumanBody.BodyOf(h.collider) == body) continue;
            if (h.distance < best) { best = h.distance; y = h.point.y; }
        }
        return y;
    }

    void SlideMove(float dt)
    {
        var kb = Keyboard.current;
        Vector2 inp = Vector2.zero;
        if (kb != null && Ready)
        {
            if (kb.wKey.isPressed) inp.y += 1f; if (kb.sKey.isPressed) inp.y -= 1f;
            if (kb.dKey.isPressed) inp.x += 1f; if (kb.aKey.isPressed) inp.x -= 1f;
        }
        float yaw = HumanCamera.Main != null ? HumanCamera.Main.Yaw : slideYaw;
        Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
        Vector3 wish = Vector3.ClampMagnitude(fwd * inp.y + right * inp.x, 1f);
        float speed = (kb != null && kb.leftShiftKey.isPressed ? 8.5f : 5.5f) * Mathf.Sqrt(body.Size);
        if (wish.sqrMagnitude > 0.01f) slideYaw = Mathf.MoveTowardsAngle(slideYaw, Mathf.Atan2(wish.x, wish.z) * Mathf.Rad2Deg, 360f * dt);

        float ground = GroundY(Pelvis.t.position);
        bool onGround = Pelvis.t.position.y - ground < BlobHeight + 0.35f * body.Size;
        Vector3 v = Pelvis.rb.linearVelocity;
        Vector3 accH = new Vector3(wish.x * speed - v.x, 0f, wish.z * speed - v.z) * (onGround ? 7f : 1.5f);
        float accY = onGround ? (ground + BlobHeight - Pelvis.t.position.y) * 45f - v.y * 9f : Physics.gravity.y;
        if (kb != null && Ready && kb.spaceKey.wasPressedThisFrame && onGround) { AddVelocity(Vector3.up * (5.5f - Mathf.Max(0f, v.y))); accY = 0f; }
        Accelerate(accH + Vector3.up * accY);

        // hunched over, turned to where he's going; arms hanging forward, legs tucked up in the blob
        Hold(Pelvis, Quaternion.Euler(14f, slideYaw, 0f));
        Hold(body[Bone.Spine], Quaternion.Euler(34f, slideYaw, 0f));
        Hold(Chest, Quaternion.Euler(52f, slideYaw, 0f));
        body.Pose(body[Bone.Spine], 20f); body.Pose(Chest, 15f);
        body.Pose(body[Bone.Head], -40f);
        for (int s = -1; s <= 1; s += 2)
        {
            float sw = Mathf.Sin(Time.time * 3f + s) * 6f;
            body.Pose(body[s < 0 ? Bone.UpperArmL : Bone.UpperArmR], 30f + sw, 0f, 10f);
            body.Pose(body[s < 0 ? Bone.LowerArmL : Bone.LowerArmR], 25f);
            body.Pose(body[s < 0 ? Bone.HandL : Bone.HandR], 10f);
            body.Pose(body[s < 0 ? Bone.ThighL : Bone.ThighR], 90f);
            body.Pose(body[s < 0 ? Bone.ShinL : Bone.ShinR], -120f);
        }

        // a slime trail
        trailT -= dt;
        if (onGround && trailT <= 0f && new Vector2(v.x, v.z).sqrMagnitude > 1f)
        {
            trailT = 0.12f;
            HumanDebris.Slime(new Vector3(Pelvis.t.position.x, ground + 0.004f, Pelvis.t.position.z) + Random.insideUnitSphere * 0.08f, Random.Range(0.18f, 0.28f) * body.Size, 0.1f, 1.8f);
        }
    }

    // turn a part towards a rotation (a spring and a damper, like his own balance)
    void Hold(BonePart p, Quaternion target)
    {
        if (p == null || p.rb == null || p.severed) return;
        Quaternion d = target * Quaternion.Inverse(p.rb.rotation);
        d.ToAngleAxis(out float ang, out Vector3 axis);
        if (ang > 180f) ang -= 360f;
        if (float.IsNaN(axis.x) || Mathf.Abs(ang) < 0.01f) axis = Vector3.zero;
        p.rb.AddTorque((axis * (ang * Mathf.Deg2Rad) * 60f - p.rb.angularVelocity * 9f), ForceMode.Acceleration);
    }

    // the blob: a mound of slime from his hips down to the floor, lumpy, with drippy folds running down it and a puddle
    // spreading round its foot. One mesh, made once, drawn each frame at his hips (squashed or stretched to fit).
    static Mesh blob;
    static Mesh Blob()
    {
        if (blob != null) return blob;
        float[] h = { 0f, 0.015f, 0.05f, 0.12f, 0.22f, 0.36f, 0.52f, 0.68f, 0.82f, 0.93f, 1f };
        float[] r = { 0.5f, 0.47f, 0.38f, 0.31f, 0.27f, 0.245f, 0.23f, 0.22f, 0.2f, 0.16f, 0.06f };
        const int around = 28;
        var b = new BoneShapes.Build();
        for (int i = 0; i < h.Length; i++)
            for (int k = 0; k < around; k++)
            {
                float a = k * Mathf.PI * 2f / around;
                float down = 1f - h[i];
                float lumps = 1f + (0.1f * Mathf.Sin(3f * a + h[i] * 5f) + 0.07f * Mathf.Sin(5f * a - h[i] * 9f + 1f) + 0.05f * Mathf.Sin(9f * a + 2f)) * (0.4f + 0.6f * down);
                float rr = r[i] * lumps;
                b.Add(new Vector3(Mathf.Cos(a) * rr, h[i], Mathf.Sin(a) * rr), Color.white, Vector3.up);
            }
        b.Tube(0, h.Length, around);
        b.CapStart(0, around, Color.white);
        b.CapEnd((h.Length - 1) * around, around, Color.white);
        blob = b.Finish("Slime blob");
        return blob;
    }

    void DrawBlob(float dt)
    {
        var m = GooMat();
        if (m == null || !sliding) return;
        Vector3 hips = Pelvis.t.position;
        float ground = GroundY(hips);
        float height = Mathf.Max(0.15f, hips.y + 0.08f * body.Size - ground);
        float pulse = 1f + 0.04f * Mathf.Sin(Time.time * 5f);
        Graphics.RenderMesh(new RenderParams(m), Blob(), 0,
            Matrix4x4.TRS(new Vector3(hips.x, ground, hips.z), Quaternion.Euler(0f, slideYaw, 0f), new Vector3(body.Size * pulse, height, body.Size / pulse)));
    }

    // ------------------------------------------------------------------ goo: healing, and very hard to kill
    // While liquid he heals like Regeneration does (without Stronger: no armour), and what he loses grows back, but only
    // half of it (HumanRegen's goo mode). Nothing kills him (his head blown off, cut in half, bled out) until 30% of
    // him is gone: then he dies, his whole body melting into the floor. Going solid again with no head kills him.
    const float DeathShare = 0.3f;
    HumanRegen regen; bool alive;
    bool Gooey => liquid || move != Move.None;
    float GoneShare()
    {
        float all = 0f, gone = 0f;
        foreach (var p in body.parts) { if (p == null) continue; all += p.mass; if (p.severed || p.gone) gone += p.mass; }
        return all > 0f ? gone / all : 0f;
    }
    void GooLife()
    {
        if (regen == null) regen = GetComponent<HumanRegen>();
        if (regen != null) regen.gooMode = Gooey;
        if (!alive) { alive = true; health.Survives = cause => On && Gooey && GoneShare() < DeathShare; }
        if (Gooey && !health.IsDead)
        {
            if (GoneShare() >= DeathShare) { Dissolve(); return; }
            // he oozes slime from wounds, but never gushes
            foreach (var p in body.parts) if (p != null && !p.severed) { p.bleed = Mathf.Min(p.bleed, 0.3f); p.artery = Mathf.Min(p.artery, 0.3f); }
        }
    }

    // dead as goo: everything left of him slumps and melts into puddles on the floor
    bool dissolved;
    void Dissolve()
    {
        dissolved = true;
        var m = GooMat();
        StopMove();
        Slide(false);
        if (Hidden) Hide(false);
        health.Survives = null; alive = false;
        health.Die("Dissolved");
        if (regen != null) regen.gooMode = false;
        foreach (var p in body.parts)
        {
            if (p == null || p.t == null || p.gone) continue;
            if (m != null && p.rends != null) foreach (var r in p.rends) if (r != null) r.sharedMaterial = m;
            if (p.rb != null) p.rb.useGravity = true;
            var melt = p.t.GetComponent<Melt>(); if (melt == null) melt = p.t.gameObject.AddComponent<Melt>();
            melt.ooze = true;
        }
        HumanDebris.Slime(Ground(Pelvis.t.position), 0.7f * body.Size, 1.2f, 6f);
        drips.Clear(); liquid = false;
    }

    protected override string Hint()
    {
        if (move == Move.Seep) return "OOZE: seeping through the floor...";
        if (move == Move.Splash) return "OOZE: splashed apart   V come back together" + (BS >= 2 ? " (in the blob nearest where you aim)" : "");
        if (move == Move.Wave) return "OOZE: PRIMORDIAL SOUP";
        if (held != null) return "OOZE: ENGULFING" + (held.id == Bone.Head && B >= 2 ? " (smothering)" : "") + (B >= 3 ? ", dissolving" : "") + "   F fling them   E solid";
        string s = "OOZE: E " + (liquid ? "solid" : "liquid");
        if (liquid && !float.IsInfinity(liquidUntil)) s += " (" + Mathf.Max(0f, liquidUntil - Time.time).ToString("0.0") + " s)";
        if (liquid && AS >= 2) s += "   Z seep";
        if (BS >= 1) s += "   V splash apart";
        if (Cap) s += waveCd.Ok ? "   X wave" : "   X in " + Mathf.CeilToInt(waveCd.Left);
        return s;
    }
}
