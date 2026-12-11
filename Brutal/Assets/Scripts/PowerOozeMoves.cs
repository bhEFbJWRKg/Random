// OOZE, the moves. Each one runs his body itself for its few seconds (he's "away": no physics on him, nothing can hit
// him, his legs stay tucked away), then puts him back as the slime he was.
//  Seep II (Z, liquid): he sinks down into the floor in a shrinking blob, travels under it as a line of bubbling slime
//      to where you aim (up to 15 m), and wells back up out of a puddle there.
//  Splash (V): he bursts into globs of slime that fly out and land, wobbling, with a spray of drops. V again (or after
//      2.5 s) they flow back together into one (Splash II: into the one nearest where you aim) and he rises out of it.
//  Engulf (liquid, touching someone): slime wraps round their nearest limb (Engulf II: their head, and they can't
//      breathe) in a wobbling shell joined to him by a stretched strand, and he drags it along. Engulf III: what's inside
//      dissolves into slime that flows up the strand into him and heals him (and speeds up his goo growing back).
//      Dissolving a head (on someone, dead or alive, or one lying loose) feeds him enough to grow back whole limbs,
//      not just half; after about 3.5 s the head is gone.
//      F flings them where you aim.
//  Primordial Soup (X): he becomes a breaking wave of slime that surges where you aim at 12 m/s, spraying, sweeping
//      people and loose things up and along, until it crashes (after 2.5 s, or into a wall) into a great splash, and he rises
//      out of the puddle it leaves.
using System.Collections.Generic;
using UnityEngine;

public partial class PowerOoze
{
    enum Move { None, Seep, Splash, Wave }
    Move move; float moveT; int phase;
    bool ghost;                              // his body run by a move
    Cooldown waveCd;
    float SinkDepth => BlobHeight + 0.55f * body.Size;     // how far below the floor he goes

    // ------------------------------------------------------------------ his body during a move
    void Ghost(bool on)
    {
        if (on == ghost) return;
        ghost = on;
        foreach (var p in body.parts)
        {
            if (p == null || p.severed || p.rb == null) continue;
            if (on) { p.rb.linearVelocity = Vector3.zero; p.rb.angularVelocity = Vector3.zero; }
            p.rb.isKinematic = on;
            if (!on) { p.rb.linearVelocity = Vector3.zero; p.rb.angularVelocity = Vector3.zero; }
            if (p.col != null) p.col.enabled = !on && !(liquid && IsLeg(p.id));   // (liquid, his legs stay tucked away)
        }
        motion.noControl = on || sliding;
        if (!on) ShowBody(true);
    }
    // seen or not (his legs stay away inside the slime while he's liquid)
    void ShowBody(bool show)
    {
        foreach (var p in body.parts)
            if (p != null && !p.severed) p.SetVisible(show && !(IsLeg(p.id) && (ghost || sliding || liquid)));
    }
    void MoveBody(Vector3 d)
    {
        foreach (var p in body.parts)
            if (p != null && !p.severed && p.rb != null) { p.rb.position += d; p.t.position += d; }
    }
    // the slime he stands in, at a spot on the floor: h how tall (0..1 of the blob), w how wide
    void DrawBlobAt(Vector3 ground, float h, float w)
    {
        var m = GooMat(); if (m == null || h <= 0.01f && w <= 0.01f) return;
        Graphics.RenderMesh(new RenderParams(m), Blob(), 0,
            Matrix4x4.TRS(ground, Quaternion.Euler(0f, slideYaw, 0f), new Vector3(body.Size * w, Mathf.Max(0.02f, BlobHeight * 1.1f * h), body.Size * w)));
    }
    Vector3 FloorAt(Vector3 at) => new Vector3(at.x, GroundY(at + Vector3.up * 1.2f), at.z);

    void StopMove()
    {
        if (move == Move.None && !ghost) return;
        move = Move.None; globs.Clear();
        Ghost(false);
    }

    void TickMove(float dt)
    {
        if (move == Move.None) return;
        moveT += dt;
        if (move == Move.Seep) TickSeep(dt);
        else if (move == Move.Splash) TickSplash(dt);
        else if (move == Move.Wave) TickWave(dt);
    }

    // rising up out of the floor at a spot, as the slime blob he slides on (the last part of every move)
    float riseT = -1f; Vector3 riseAt;
    void BeginRise(Vector3 ground)
    {
        riseAt = ground; riseT = 0f;
        Vector3 hips = ground + Vector3.up * (BlobHeight - SinkDepth);
        MoveBody(hips - Pelvis.t.position);
        ShowBody(true);
        HumanDebris.Slime(ground + Vector3.up * 0.004f, 0.55f * body.Size, 0.25f, 2.5f);
    }
    // true when he's all the way up
    bool TickRise(float dt)
    {
        const float T = 0.45f;
        float k0 = riseT / T; riseT += dt; float k1 = Mathf.Min(1f, riseT / T);
        MoveBody(Vector3.up * SinkDepth * (BoneShapes.SS(0f, 1f, k1) - BoneShapes.SS(0f, 1f, k0)));
        DrawBlobAt(riseAt, k1, 1.6f - 0.6f * k1);
        if (Random.value < 0.4f) BloodFX.Drop(riseAt + Random.insideUnitSphere * 0.3f, Vector3.up * Random.Range(1f, 2.5f) + Random.insideUnitSphere, Random.Range(0.012f, 0.025f), true);
        if (k1 < 1f) return false;
        riseT = -1f;
        if (!liquid) SetLiquid(true);
        liquidUntil = Mathf.Max(liquidUntil, Time.time + 1f);
        return true;
    }

    // ------------------------------------------------------------------ Seep II
    Vector3 seepFrom, seepTo; float seepDist, seepGone, bubbleAt;
    void StartSeep()
    {
        Vector3 hips = Pelvis.t.position;
        seepFrom = FloorAt(hips);
        Vector3 aim = AimPoint(15f);
        Vector3 flat = new Vector3(aim.x - hips.x, 0f, aim.z - hips.z);
        if (flat.magnitude > 15f) flat = flat.normalized * 15f;
        seepTo = FloorAt(seepFrom + flat - (AimHit(15f, out var h) && h.normal.y < 0.5f ? flat.normalized * 0.6f : Vector3.zero));   // not inside a wall
        seepDist = Vector3.Distance(new Vector3(seepFrom.x, 0f, seepFrom.z), new Vector3(seepTo.x, 0f, seepTo.z));
        move = Move.Seep; moveT = 0f; phase = 0; seepGone = 0f; bubbleAt = 0f;
        Ghost(true);
        HumanDebris.Slime(seepFrom + Vector3.up * 0.004f, 0.6f * body.Size, 0.2f, 2.5f);
    }
    void TickSeep(float dt)
    {
        const float Sink = 0.4f, Speed = 20f;
        if (phase == 0)
        {
            // down into the floor, the blob spreading flat as he goes
            float k0 = (moveT - dt) / Sink, k1 = Mathf.Min(1f, moveT / Sink);
            MoveBody(Vector3.down * SinkDepth * (BoneShapes.SS(0f, 1f, k1) - BoneShapes.SS(0f, 1f, Mathf.Max(0f, k0))));
            DrawBlobAt(seepFrom, 1f - k1, 1f + 0.7f * k1);
            if (k1 >= 1f) { phase = 1; ShowBody(false); }
            return;
        }
        if (phase == 1)
        {
            // along under the floor: a line of bubbling slime coming up where he passes
            float step = Speed * dt; seepGone = Mathf.Min(seepDist, seepGone + step);
            Vector3 at = Vector3.Lerp(seepFrom, seepTo, seepDist > 0.01f ? seepGone / seepDist : 1f);
            at = FloorAt(at);
            Vector3 hips = at + Vector3.up * (BlobHeight - SinkDepth);
            MoveBody(hips - Pelvis.t.position);
            while (bubbleAt <= seepGone)
            {
                Vector3 b = FloorAt(Vector3.Lerp(seepFrom, seepTo, seepDist > 0.01f ? bubbleAt / seepDist : 1f));
                HumanDebris.Slime(b + Vector3.up * 0.004f + Random.insideUnitSphere * 0.06f, Random.Range(0.1f, 0.2f) * body.Size, 0.08f, 1.2f);
                if (Random.value < 0.5f) BloodFX.Drop(b + Vector3.up * 0.02f, Vector3.up * Random.Range(1f, 2.2f) + Random.insideUnitSphere * 0.6f, Random.Range(0.01f, 0.02f), true);
                bubbleAt += 0.35f;
            }
            if (seepGone >= seepDist) { phase = 2; BeginRise(seepTo); }
            return;
        }
        if (TickRise(dt)) StopMove();
    }

    // ------------------------------------------------------------------ Splash
    class Glob { public Vector3 pos, vel; public float size, grow, spin; public bool landed; }
    readonly List<Glob> globs = new List<Glob>();
    int globTarget;
    static readonly RaycastHit[] globHits = new RaycastHit[8];
    void StartSplash()
    {
        if (!liquid) SetLiquid(true);
        Vector3 c = Pelvis.t.position + Vector3.up * 0.2f * body.Size;
        slideYaw = Chest.t.eulerAngles.y;
        move = Move.Splash; moveT = 0f; phase = 0;
        Ghost(true); ShowBody(false);
        globs.Clear();
        int n = BS >= 2 ? 5 : 4;
        for (int i = 0; i < n; i++)
        {
            Vector2 r = i == 0 ? Vector2.zero : Random.insideUnitCircle.normalized;
            float sp = i == 0 ? 0.5f : Random.Range(3.5f, 6f);
            globs.Add(new Glob { pos = c, vel = new Vector3(r.x * sp, Random.Range(2.5f, 4.5f), r.y * sp), size = (i == 0 ? 0.32f : Random.Range(0.18f, 0.27f)) * body.Size, spin = Random.Range(0f, 360f) });
        }
        // the burst
        for (int i = 0; i < 45; i++) BloodFX.Drop(c + Random.insideUnitSphere * 0.25f, Random.onUnitSphere * Random.Range(2f, 6f) + Vector3.up * 2f, Random.Range(0.012f, 0.03f), true);
        HumanDebris.Slime(FloorAt(c) + Vector3.up * 0.004f, 0.7f * body.Size, 0.15f, 3f);
        if (HumanCamera.Main != null) HumanCamera.Main.Shake(0.1f, c);
    }
    void TickSplash(float dt)
    {
        var m = GooMat();
        if (phase == 0)
        {
            foreach (var g in globs) FlyGlob(g, dt);
            if (moveT > 2.5f || (moveT > 0.3f && Tap(K.vKey)))
            {
                globTarget = 0;
                if (BS >= 2)
                {
                    Vector3 aim = AimPoint(30f); float bd = float.MaxValue;
                    for (int i = 0; i < globs.Count; i++) { float d = (globs[i].pos - aim).sqrMagnitude; if (d < bd) { bd = d; globTarget = i; } }
                }
                phase = 1; moveT = 0f;
            }
        }
        else if (phase == 1)
        {
            // flowing back together across the floor into one
            var t = globs[globTarget];
            float k = Mathf.Min(1f, moveT / 0.5f);
            for (int i = 0; i < globs.Count; i++)
            {
                if (i == globTarget) continue;
                var g = globs[i];
                Vector3 to = t.pos - g.pos; to.y = 0f;
                g.pos += to * Mathf.Min(1f, dt * 7f);
                g.pos.y = GroundY(g.pos + Vector3.up * 0.5f);
                g.size = Mathf.MoveTowards(g.size, 0f, dt * 0.6f);
                if (Random.value < 0.5f) HumanDebris.Slime(g.pos + Vector3.up * 0.004f, g.size * 1.6f, 0.05f, 1f);
            }
            t.size = Mathf.Lerp(t.size, 0.42f * body.Size, dt * 4f);
            if (k >= 1f) { phase = 2; BeginRise(FloorAt(t.pos)); globs.Clear(); }
        }
        else if (TickRise(dt)) StopMove();
        // draw them: round while flying, slumped blobs once down
        if (m == null) return;
        foreach (var g in globs)
        {
            if (g.size <= 0.005f) continue;
            if (!g.landed)
            {
                float st = Mathf.Clamp(g.vel.magnitude * 0.06f, 0f, 0.7f);
                Graphics.RenderMesh(new RenderParams(m), PowerFx.Sphere, 0, Matrix4x4.TRS(g.pos, Quaternion.FromToRotation(Vector3.up, g.vel.sqrMagnitude > 0.01f ? g.vel.normalized : Vector3.up), new Vector3(1f, 1f + st, 1f) * g.size * 2f));
            }
            else
            {
                g.grow = Mathf.Min(1f, g.grow + dt * 4f);
                float wob = 1f + 0.08f * Mathf.Sin(Time.time * 9f + g.spin);
                Graphics.RenderMesh(new RenderParams(m), Blob(), 0, Matrix4x4.TRS(g.pos, Quaternion.Euler(0f, g.spin, 0f), new Vector3(g.size * 2.4f * wob, g.size * 1.3f * Mathf.Lerp(1.6f, 1f, g.grow) / wob, g.size * 2.4f * wob)));
            }
        }
    }
    void FlyGlob(Glob g, float dt)
    {
        if (g.landed) return;
        g.vel += Physics.gravity * dt;
        Vector3 step = g.vel * dt; float len = step.magnitude;
        if (len < 1e-5f) return;
        CollisionBubbles.Ray(g.pos, step / len, len, g.size * 0.5f);
        int n = Physics.SphereCastNonAlloc(g.pos, g.size * 0.5f, step / len, globHits, len, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue; RaycastHit hit = default;
        for (int i = 0; i < n; i++) if (globHits[i].distance < best && HumanBody.BodyOf(globHits[i].collider) != body && HumanBody.PartOf(globHits[i].collider) == null) { best = globHits[i].distance; hit = globHits[i]; }
        if (best == float.MaxValue) { g.pos += step; return; }
        if (hit.normal.y > 0.5f)
        {
            // landed: splat
            g.pos = hit.point; g.vel = Vector3.zero; g.landed = true; g.grow = 0f;
            HumanDebris.Slime(hit.point + Vector3.up * 0.004f, g.size * 2f, 0.1f, 3f);
            for (int i = 0; i < 6; i++) BloodFX.Drop(hit.point + Vector3.up * 0.03f, Random.onUnitSphere * 2f + Vector3.up * 1.5f, Random.Range(0.01f, 0.02f), true);
        }
        else { g.pos += step.normalized * Mathf.Max(0f, best - 0.01f); g.vel = Vector3.Reflect(g.vel, hit.normal) * 0.3f; }   // off a wall
    }

    // ------------------------------------------------------------------ Engulf
    BonePart held; float holdT, meltT; HumanBody heldBody;
    void Engulf(float dt)
    {
        if (!liquid || ghost || B < 1) { held = null; return; }
        if (held == null || held.gone || held.t == null || (held.severed && held.id != Bone.Head))
        {
            held = null;
            // the nearest bit of anyone he's touching: a head first (one lying loose too), then with Engulf II their head
            int n = Physics.OverlapSphereNonAlloc(Centre, 0.75f * body.Size, engulfCols, ~0, QueryTriggerInteraction.Ignore);
            BonePart pick = null; HumanBody pickBody = null; float bd = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var part = HumanBody.PartOf(engulfCols[i]); var hb = HumanBody.BodyOf(engulfCols[i]);
                if (part == null || hb == null || hb == body || part.gone) continue;
                float d = (part.t.position - Centre).sqrMagnitude - (part.id == Bone.Head ? 100f : 0f);
                if (d < bd) { bd = d; pick = part; pickBody = hb; }
            }
            if (pick != null && pick.id != Bone.Head && B >= 2)
            {
                var head = pickBody[Bone.Head];
                if (head != null && !head.severed && !head.gone) pick = head;
            }
            if (pick != null)
            {
                var hb = pickBody; held = pick;
                heldBody = hb; holdT = 0f; meltT = 0.4f; heldFed = 0;
                PowerFx.Knock(hb);
                for (int i = 0; i < 20; i++) BloodFX.Drop(held.t.position + Random.insideUnitSphere * 0.1f, Random.onUnitSphere * 2f, Random.Range(0.01f, 0.02f), true);
            }
            if (held == null) return;
        }
        holdT += dt;
        // held in front of him, wherever he slides
        Vector3 flat = Vector3.ProjectOnPlane(Chest.t.forward, Vector3.up); if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
        Vector3 spot = Centre + flat.normalized * 0.55f * body.Size + Vector3.up * 0.1f * body.Size;
        Vector3 to = spot - held.t.position;
        if (to.magnitude > 2.5f * body.Size) { held = null; return; }          // torn free
        if (held.rb != null) { CorpseFreeze.Wake(held.rb); held.rb.AddForce(to * 70f - held.rb.linearVelocity * 9f, ForceMode.Acceleration); }
        if (heldBody != null) foreach (var p in heldBody.parts) if (p != held && !p.severed && p.rb != null) p.rb.AddForce(-p.rb.linearVelocity * 1.5f, ForceMode.Acceleration);   // dragged, struggling
        if (B >= 2 && held.id == Bone.Head)
        {
            var h = held.t.GetComponentInParent<HumanHealth>(); if (h != null) h.smotherUntil = Time.time + 0.3f;
        }
        meltT -= dt;
        if (B >= 3 && meltT <= 0f)
        {
            // dissolving: the skin and flesh inside the slime melts away
            meltT = 0.35f;
            Vector3 dir = Random.onUnitSphere;
            Vector3 at = held.t.position + dir * held.radius * (heldBody != null ? heldBody.Size : 1f);
            PowerFx.Damage(held, at, -dir, 0.6f);
            // what melts off turns to slime and is drawn up the strand into him
            for (int i = 0; i < 4; i++) BloodFX.Drop(at, Random.onUnitSphere * 0.8f, Random.Range(0.01f, 0.018f), true);
            bool head = held.id == Bone.Head;
            if (feeds.Count < 12) feeds.Add(new Feed { from = at, t = 0f, size = Random.Range(0.035f, 0.055f) * (head ? 1.3f : 1f), head = head });
            // a head is all gone after about 3.5 s
            if (head && ++heldFed >= 10) Consume(held);
        }
    }
    static readonly Collider[] engulfCols = new Collider[24];
    int heldFed;
    // dissolved away completely: nothing left (and whoever it belonged to is dead)
    void Consume(BonePart p)
    {
        var h = p.t.GetComponentInParent<HumanHealth>();
        for (int i = 0; i < 30; i++) BloodFX.Drop(p.t.position + Random.insideUnitSphere * 0.1f, Random.onUnitSphere * 2.5f, Random.Range(0.012f, 0.025f), true);
        HumanDebris.Slime(Ground(p.t.position), 0.3f, 0.2f, 3f);
        p.gone = true; p.SetVisible(false);
        if (p.col != null) p.col.enabled = false;
        if (h != null && !h.IsDead) h.Die("Dissolved");
        held = null;
    }

    // ---- Engulf III: slime flowing from what he's dissolving into him, healing him when it arrives
    class Feed { public Vector3 from; public float t, size; public bool head; }
    readonly List<Feed> feeds = new List<Feed>();
    float feedBoostUntil, fullUntil;
    void TickFeeds(float dt)
    {
        if (regen != null)
        {
            regen.gooSpeed = Time.time < feedBoostUntil ? 9f : 4f;       // fed: grows back faster
            bool full = Time.time < fullUntil;                            // fed on a head: grows back whole
            if (full && !regen.gooFull) { regen.gooFull = true; regen.GrowFull(); }
            else if (!full) regen.gooFull = false;
        }
        if (feeds.Count == 0) return;
        var m = GooMat();
        for (int i = feeds.Count - 1; i >= 0; i--)
        {
            var f = feeds[i];
            f.t += dt / 0.45f;
            Vector3 to = Centre;
            if (f.t >= 1f)
            {
                // into him: heals his most hurt part, and his body as a whole
                BonePart worst = null; float most = 0f;
                foreach (var p in body.parts) if (p != null && !p.severed && p.maxHp - p.hp > most) { most = p.maxHp - p.hp; worst = p; }
                health.Heal(worst != null ? worst : Chest, 6f);
                feedBoostUntil = Time.time + 2f;
                if (f.head) { fullUntil = Time.time + 8f; if (regen != null && regen.gooFull) regen.GrowFull(); }
                feeds.RemoveAt(i); continue;
            }
            if (m == null) continue;
            // along the strand, bulging it as it goes
            Vector3 pos = Vector3.Lerp(f.from, to, BoneShapes.SS(0f, 1f, f.t)) + Vector3.up * Mathf.Sin(f.t * Mathf.PI) * 0.06f;
            Graphics.RenderMesh(new RenderParams(m), PowerFx.Sphere, 0, Matrix4x4.TRS(pos, Quaternion.identity, Vector3.one * f.size * 2f * body.Size));
        }
    }
    void Fling()
    {
        if (held == null || heldBody == null) { held = null; return; }
        Vector3 v = AimDir * 14f + Vector3.up * 4f;
        foreach (var p in heldBody.parts) if (!p.severed && p.rb != null) { CorpseFreeze.Wake(p.rb); p.rb.linearVelocity = v; }
        PowerFx.Knock(heldBody);
        for (int i = 0; i < 25; i++) BloodFX.Drop(held.t.position + Random.insideUnitSphere * 0.1f, v * 0.5f + Random.onUnitSphere * 2f, Random.Range(0.01f, 0.025f), true);
        held = null; flungAt = Time.time;
    }
    float flungAt = -10f;
    // the slime round what he holds, and the strand joining it to him
    void DrawEngulf()
    {
        var m = GooMat();
        if (m == null || held == null || held.t == null) return;
        float sz = heldBody != null ? heldBody.Size : 1f;
        Vector3 a, b; float r;
        if (held.id == Bone.Head) { a = b = held.t.TransformPoint(Vector3.up * 12.6f * HumanBody.P); r = 14f * HumanBody.P * sz * 1.35f; }
        else { a = held.t.TransformPoint(held.a); b = held.t.TransformPoint(held.b); r = held.radius * sz * 1.45f; }
        float wob = 1f + 0.06f * Mathf.Sin(Time.time * 7f);
        Vector3 c = (a + b) * 0.5f, ax = b - a;
        var rot = ax.sqrMagnitude > 1e-6f ? Quaternion.FromToRotation(Vector3.up, ax.normalized) : Quaternion.identity;
        float grow = Mathf.Min(1f, holdT / 0.25f);
        Graphics.RenderMesh(new RenderParams(m), PowerFx.Sphere, 0, Matrix4x4.TRS(c, rot, new Vector3(2f * r * wob, ax.magnitude + 2f * r / wob, 2f * r * wob) * grow));
        // the strand: from his nearest hand (or his chest) to it, thinning as it stretches
        Vector3 from = Centre; float best = (Centre - c).sqrMagnitude;
        foreach (var hid in new[] { Bone.HandL, Bone.HandR })
        {
            var hp = body[hid]; if (hp == null || hp.severed) continue;
            float d = (hp.t.position - c).sqrMagnitude; if (d < best) { best = d; from = hp.t.position; }
        }
        Vector3 s = c - from; float len = s.magnitude;
        if (len > 0.05f)
        {
            float thick = Mathf.Lerp(0.09f, 0.035f, Mathf.Clamp01(len / 1.5f)) * body.Size;
            Graphics.RenderMesh(new RenderParams(m), PowerFx.Sphere, 0, Matrix4x4.TRS((from + c) * 0.5f, Quaternion.FromToRotation(Vector3.up, s / len), new Vector3(thick, len * 0.5f + thick, thick) * 2f));
        }
    }

    // ------------------------------------------------------------------ Primordial Soup
    Vector3 wavePos, waveDir; float waveGone, waveTrail;
    const float WaveTime = 2.5f, WaveSpeed = 12f;
    void StartWave()
    {
        waveCd.Use(12f);
        if (!liquid) SetLiquid(true);
        held = null;
        waveDir = AimDir; waveDir.y = 0f;
        if (waveDir.sqrMagnitude < 0.01f) waveDir = Chest.t.forward; waveDir.y = 0f; waveDir.Normalize();
        wavePos = FloorAt(Pelvis.t.position); waveGone = 0f; waveTrail = 0f;
        slideYaw = Mathf.Atan2(waveDir.x, waveDir.z) * Mathf.Rad2Deg;
        move = Move.Wave; moveT = 0f; phase = 0;
        Ghost(true); ShowBody(false);
        for (int i = 0; i < 30; i++) BloodFX.Drop(wavePos + Vector3.up * 0.5f + Random.insideUnitSphere * 0.4f, waveDir * 4f + Random.onUnitSphere * 3f + Vector3.up * 3f, Random.Range(0.015f, 0.03f), true);
    }
    float WaveHeight => phase == 0 ? Mathf.Clamp01(moveT / 0.4f) : 0f;
    void TickWave(float dt)
    {
        if (phase == 0)
        {
            float step = WaveSpeed * dt;
            // a wall in the way: it crashes into it
            bool crash = moveT >= WaveTime;
            CollisionBubbles.Ray(wavePos + Vector3.up * 0.6f * body.Size, waveDir, step + 1.1f * body.Size);
            if (Physics.Raycast(wavePos + Vector3.up * 0.6f * body.Size, waveDir, out var h, step + 1.1f * body.Size, ~0, QueryTriggerInteraction.Ignore)
                && HumanBody.BodyOf(h.collider) == null && (h.rigidbody == null || h.rigidbody.isKinematic || h.rigidbody.mass > 300f)) crash = true;
            if (!crash)
            {
                wavePos = FloorAt(wavePos + waveDir * step); waveGone += step;
                Vector3 hips = wavePos + Vector3.up * 0.4f * body.Size;
                MoveBody(hips - Pelvis.t.position);
                // spray off the crest, and a wide trail of slime behind
                Vector3 side = Vector3.Cross(Vector3.up, waveDir);
                for (int i = 0; i < 3; i++)
                    BloodFX.Drop(wavePos + Vector3.up * 2f * body.Size * WaveHeight + side * Random.Range(-1.4f, 1.4f) * body.Size + waveDir * 0.4f,
                        waveDir * Random.Range(5f, 10f) + Vector3.up * Random.Range(1f, 4f) + Random.insideUnitSphere * 1.5f, Random.Range(0.015f, 0.035f), true);
                while (waveTrail <= waveGone)
                {
                    HumanDebris.Slime(wavePos - waveDir * 0.8f + side * Random.Range(-1.2f, 1.2f) * body.Size + Vector3.up * 0.004f, Random.Range(0.3f, 0.5f) * body.Size, 0.1f, 3f);
                    waveTrail += 0.5f;
                }
                DrawWave(WaveHeight);
                return;
            }
            // the crash: a great splash, and he rises out of what's left
            phase = 1; moveT = 0f;
            for (int i = 0; i < 80; i++) BloodFX.Drop(wavePos + Vector3.up * 1.2f * body.Size + Random.insideUnitSphere * 0.8f, waveDir * Random.Range(2f, 7f) + Random.onUnitSphere * 4f + Vector3.up * 4f, Random.Range(0.015f, 0.04f), true);
            HumanDebris.Slime(wavePos + Vector3.up * 0.004f, 1.6f * body.Size, 0.3f, 5f);
            PowerFx.Near(wavePos + waveDir * 0.6f, 2.6f * body.Size, body);
            foreach (var hb in PowerFx.People) { PowerFx.Launch(hb, waveDir * 8f + Vector3.up * 5f); PowerFx.Knock(hb); }
            if (HumanCamera.Main != null) HumanCamera.Main.Shake(0.3f, wavePos);
            return;
        }
        if (phase == 1)
        {
            // the wave collapsing
            float k = Mathf.Min(1f, moveT / 0.35f);
            DrawWave(1f - k, 1f + 0.6f * k);
            if (k >= 1f) { phase = 2; BeginRise(wavePos); }
            return;
        }
        if (TickRise(dt)) StopMove();
    }
    // everything in front of it is swept up and carried along
    void WavePush(float dt)
    {
        if (phase != 0) return;
        Vector3 front = wavePos + waveDir * 0.9f * body.Size + Vector3.up * 0.6f;
        PowerFx.Near(front, 1.9f * body.Size, body);
        foreach (var hb in PowerFx.People)
        {
            foreach (var p in hb.parts)
            {
                if (p.severed || p.rb == null) continue;
                CorpseFreeze.Wake(p.rb);
                Vector3 v = p.rb.linearVelocity;
                p.rb.AddForce(new Vector3(waveDir.x * WaveSpeed * 1.1f - v.x, Mathf.Max(0f, 3f - v.y), waveDir.z * WaveSpeed * 1.1f - v.z) * 6f, ForceMode.Acceleration);
            }
            PowerFx.Knock(hb);
        }
        foreach (var rb in PowerFx.Things) { CorpseFreeze.Wake(rb); rb.AddForce(waveDir * 40f + Vector3.up * 10f, ForceMode.Acceleration); }
    }

    // a breaking wave: a cross-section that rises from a long back slope to a crest curling over the front, swept
    // sideways and tapering at both ends, lumpy along its length. 1 wide, 1 tall, 1 deep; drawn facing where it goes.
    static Mesh wave;
    static Mesh WaveMesh()
    {
        if (wave != null) return wave;
        Vector2[] sec = {
            new Vector2(-1.0f, 0f), new Vector2(-0.7f, 0.18f), new Vector2(-0.4f, 0.45f), new Vector2(-0.1f, 0.76f), new Vector2(0.15f, 0.95f),
            new Vector2(0.35f, 1.0f), new Vector2(0.52f, 0.9f), new Vector2(0.58f, 0.72f), new Vector2(0.5f, 0.6f), new Vector2(0.38f, 0.62f),
            new Vector2(0.3f, 0.48f), new Vector2(0.34f, 0.28f), new Vector2(0.42f, 0.1f), new Vector2(0.4f, 0f) };
        const int slices = 22;
        var b = new BoneShapes.Build();
        int n = sec.Length;
        var mids = new List<Vector3>();
        for (int s = 0; s < slices; s++)
        {
            float x = s / (slices - 1f) * 2f - 1f;
            float taper = Mathf.Sqrt(Mathf.Max(0f, 1f - x * x));
            float lump = 1f + 0.07f * Mathf.Sin(x * 9f) + 0.035f * Mathf.Sin(x * 21f + 1f);
            Vector3 mid = Vector3.zero;
            for (int k = 0; k < n; k++)
            {
                var p = new Vector3(x * 0.5f, sec[k].y * taper * lump, sec[k].x * 0.5f * (0.4f + 0.6f * taper) + 0.08f * Mathf.Sin(x * 4f));
                b.Add(p, Color.white, Vector3.up); mid += p;
            }
            mids.Add(mid / n);
        }
        for (int s = 0; s < slices - 1; s++)
            for (int k = 0; k < n; k++)
            {
                int a0 = s * n + k, a1 = s * n + (k + 1) % n, c0 = a0 + n, c1 = a1 + n;
                Face(b, a0, c0, a1, (mids[s] + mids[s + 1]) * 0.5f);
                Face(b, a1, c0, c1, (mids[s] + mids[s + 1]) * 0.5f);
            }
        wave = b.Finish("Slime wave");
        return wave;
    }
    // a triangle turned to face away from a point inside
    static void Face(BoneShapes.Build b, int x, int y, int z, Vector3 inside)
    {
        Vector3 nrm = Vector3.Cross(b.V[y] - b.V[x], b.V[z] - b.V[x]);
        Vector3 c = (b.V[x] + b.V[y] + b.V[z]) / 3f;
        if (Vector3.Dot(nrm, c - inside) >= 0f) { b.T.Add(x); b.T.Add(y); b.T.Add(z); } else { b.T.Add(x); b.T.Add(z); b.T.Add(y); }
    }
    void DrawWave(float h, float spread = 1f)
    {
        var m = GooMat(); if (m == null) return;
        float wob = 1f + 0.05f * Mathf.Sin(Time.time * 6f);
        Graphics.RenderMesh(new RenderParams(m), WaveMesh(), 0, Matrix4x4.TRS(wavePos, Quaternion.LookRotation(waveDir),
            new Vector3(3.2f * body.Size * spread, Mathf.Max(0.05f, 2.0f * body.Size * Mathf.Lerp(0.25f, 1f, h)) * wob, 2.2f * body.Size * spread)));
    }
}
