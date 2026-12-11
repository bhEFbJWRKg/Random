// SPEED: run absurdly fast.
// Shift sprint, F punch (a flurry while sprinting, Blur Punch I), E whirlwind (Wall Run II), X Lightspeed.
// Reflexes steer him round whatever is in the way while he sprints.
// Sprinting, the ragdoll is off: he runs exactly as animated, nothing flopping or tripping (HumanMotion.animated). The
// moment he's hit, knocked down or crashes into something, the ragdoll is back on and he tumbles from how he was moving;
// a second later, still sprinting and back on his feet, it goes off again. Running up walls and the whirlwind are
// left to the ragdoll.
using System.Collections.Generic;
using UnityEngine;

public class PowerSpeed : PowerBehaviour
{
    public override string Id => "speed";
    bool ccd;
    float whirlUntil; Vector3 whirlAt; Cooldown whirlCd, lightCd;
    float flurryT = -1f;
    float jumpAt = -9f;

    float Mult => A >= 3 ? 10f : A >= 2 ? 5f : A >= 1 ? 3f : 2f;
    // how many times faster than a man his legs can cycle at each level (the physics can show about 10 strides a second)
    float LegMax => A >= 3 ? 2.8f : A >= 2 ? 2.3f : A >= 1 ? 1.8f : 1.4f;
    float Top => motion.sprintSpeed * Mult;
    float Flat => new Vector2(Velocity.x, Velocity.z).magnitude;
    int Lv => Mathf.Clamp(A, 0, 3);

    protected override void End()
    {
        motion.speedScale = 1f; motion.legRate = 1f; motion.steerOn = false; motion.floating = false; motion.animated = false;
        if (ccd) { ccd = false; foreach (var p in body.parts) if (p.rb != null) p.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; }
        whirlUntil = 0f; wallRun = false; laneOn = false; following = false; boomAt = -1f;
        foreach (var g in ghosts) if (g != null) g.born = -99f;
    }

    protected override bool HasPunch => !(BS >= 1 && motion.SprintHeld && Flat > 4f);
    protected override float PunchForce => BS >= 2 ? 1.6f * (1f + Flat / 6f) : 1.6f;

    protected override void Tick(float dt)
    {
        motion.speedScale = motion.SprintHeld ? Mult : 1f;
        // past a man's top speed his legs cycle faster (and are held tighter) to keep up
        motion.legRate = 1f + (LegMax - 1f) * Mathf.InverseLerp(motion.sprintSpeed, Top, Flat);
        // the expensive kind of collision checking only while he's going fast enough to pass through a wall
        bool fast = Flat > 10f;
        if (fast != ccd) { ccd = fast; foreach (var p in body.parts) if (p.rb != null && !p.severed) p.rb.collisionDetectionMode = fast ? CollisionDetectionMode.ContinuousDynamic : CollisionDetectionMode.ContinuousSpeculative; }

        if (motion.SprintHeld && Tap(K.spaceKey)) jumpAt = Time.time;

        // Blur Punch I: a flurry
        if (BS >= 1 && motion.SprintHeld && Flat > 4f && flurryT < 0f && !motion.HandBusy(-1) && !motion.HandBusy(1) && Tap(K.fKey)) flurryT = 0f;
        if (flurryT >= 0f)
        {
            float before = flurryT; flurryT += dt;
            motion.aimR = true; motion.aimL = true;
            if (Mathf.FloorToInt(flurryT / 0.03f) != Mathf.FloorToInt(before / 0.03f))
            {
                PowerFx.Near(Centre + AimDir * 0.8f, 0.8f, body);
                foreach (var hb in PowerFx.People) { var p = PowerFx.Nearest(hb, Centre); if (p != null) PowerFx.Hit(p, p.t.position, AimDir, 0.6f * PunchForce / 1.6f); }
            }
            if (flurryT > 0.3f) { flurryT = -1f; motion.aimR = motion.aimL = false; }
        }

        // Wall Run II: the whirlwind
        if (AS >= 2 && whirlCd.Ok && Tap(K.eKey)) { whirlCd.Use(6f); whirlUntil = Time.time + 3f; whirlAt = Pelvis.t.position; }

        // Lightspeed
        if (Cap && lightCd.Ok && Tap(K.xKey)) Lightspeed();
        LightTick();

        Afterimages(dt);
        if (Time.time < whirlUntil) PowerFx.Ball(whirlAt + Vector3.up, 3.2f, new Color(0.9f, 0.9f, 0.8f, 0.08f));
    }

    protected override void Step(float dt)
    {
        if (!On) return;
        motion.floating = false;
        bool jumped = Time.time - jumpAt < 0.8f;
        WallRun(dt, jumped);
        // the ragdoll off while he sprints (HumanMotion switches it back on by itself when he's hit)
        motion.animated = motion.SprintHeld && motion.Wish.sqrMagnitude > 0.1f && !wallRun && Time.time >= whirlUntil
                          && motion.GrabJoint(-1) == null && motion.GrabJoint(1) == null
                          && health.LegSupport(-1) + health.LegSupport(1) >= 1.2f;
        Reflexes(jumped);
        if (motion.Grounded && !wallRun) wallT = 0f;

        // the whirlwind: he runs round and round, everything inside gets thrown about
        if (Time.time < whirlUntil)
        {
            Vector3 r = Pelvis.t.position - whirlAt; r.y = 0f;
            if (r.sqrMagnitude < 0.01f) r = Vector3.right;
            Vector3 tangent = Vector3.Cross(Vector3.up, r.normalized);
            Vector3 wantV = tangent * 14f + (r.normalized * 3f - r) * 3f;
            Vector3 v = Velocity;
            Accelerate(new Vector3((wantV.x - v.x) * 6f, 0f, (wantV.z - v.z) * 6f));
            PowerFx.Near(whirlAt, 4f, body);
            foreach (var rb in PowerFx.Things)
            {
                Vector3 d = rb.worldCenterOfMass - whirlAt; d.y = 0f;
                CorpseFreeze.Wake(rb);
                rb.AddForce(Vector3.Cross(Vector3.up, d.normalized) * 30f + Vector3.up * 14f - d * 3f, ForceMode.Acceleration);
            }
            foreach (var hb in PowerFx.People)
            {
                Vector3 d = hb[Bone.Pelvis].t.position - whirlAt; d.y = 0f;
                PowerFx.Launch(hb, (Vector3.Cross(Vector3.up, d.normalized) * 10f + Vector3.up * 6f) * dt);
                PowerFx.Knock(hb);
            }
        }
    }

    // ------------------------------------------------------------------ looking ahead (sphere casts that skip his own body)
    static readonly RaycastHit[] hits = new RaycastHit[48];
    bool Cast(Vector3 from, Vector3 to, out RaycastHit hit, float r = 0.4f)
    {
        hit = default;
        Vector3 d = to - from; float len = d.magnitude;
        if (len < 0.01f) return false;
        d /= len;
        CollisionBubbles.Ray(from, d, len, r);
        int n = Physics.SphereCastNonAlloc(from, r, d, hits, len, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue; bool any = false;
        for (int i = 0; i < n; i++)
        {
            var h = hits[i];
            // (already touching, himself, or the floor: anything low and facing up, so the top edge of low cover still counts)
            if (h.distance <= 0f || HumanBody.BodyOf(h.collider) == body) continue;
            if (h.point.y < motion.GroundY + 0.12f || (h.normal.y > 0.7f && h.point.y < motion.GroundY + 0.35f)) continue;
            if (h.distance < best) { best = h.distance; hit = h; any = true; }
        }
        return any;
    }
    static Vector3 FlatN(Vector3 n) { n.y = 0f; return n.sqrMagnitude > 1e-4f ? n.normalized : Vector3.forward; }

    // ------------------------------------------------------------------ Wall Run I
    bool wallRun; Vector3 wallN; float wallT;
    void WallRun(float dt, bool jumped)
    {
        if (AS < 1) { wallRun = false; return; }
        bool want = motion.SprintHeld && motion.Wish.sqrMagnitude > 0.1f;
        if (wallRun)
        {
            CollisionBubbles.Ray(Centre, -wallN, 4.5f);
            if (want && wallT < 1.5f && Physics.Raycast(Centre, -wallN, out var w, 4.5f, ~0, QueryTriggerInteraction.Ignore) && HumanBody.BodyOf(w.collider) == null)
            {
                wallT += dt;
                motion.floating = true;
                Vector3 v = Velocity;
                Vector3 wantV = Vector3.up * 7f - wallN * Mathf.Clamp((w.distance - 0.45f) * 6f, -3f, 15f);
                Accelerate((wantV - v) * 8f - Physics.gravity);
                return;
            }
            // over the top: a hop up and onto it
            if (want && wallT < 1.5f) AddVelocity(Vector3.up * 2f - wallN * 3f);
            wallRun = false; wallT = 2f;
            return;
        }
        // with reflexes he'd steer off the wall, so with them you jump at it
        if (!want || wallT > 0f || (B >= 1 && !jumped)) return;
        Vector3 v0 = Velocity, flat = new Vector3(v0.x, 0f, v0.z);
        Vector3 dir = flat.sqrMagnitude > 4f ? flat.normalized : motion.Wish.normalized;
        // looks as far ahead as he'll go in the next few physics steps, so he finds the wall before he hits it
        if (!Cast(Centre, Centre + dir * (0.9f + flat.magnitude * dt * 3f), out var h, 0.3f)) return;
        if (HumanBody.BodyOf(h.collider) != null || Mathf.Abs(h.normal.y) > 0.5f) return;
        if (h.rigidbody != null && !h.rigidbody.isKinematic) return;   // (something loose gets run into, not up)
        Vector3 n = FlatN(h.normal);
        if (Vector3.Dot(dir, -n) < 0.5f) return;
        wallRun = true; wallN = n; wallT = 0f;
        // the speed goes up the wall: he closes the last bit gently instead of hitting it
        float into = Mathf.Max(0f, Vector3.Dot(flat, -n));
        float close = Mathf.Min(into, Mathf.Max(0f, h.distance - 0.3f) / 0.15f);
        SetVelocity(Vector3.up * Mathf.Max(7f, v0.y) - n * close);
    }

    // ------------------------------------------------------------------ Reflexes: steering round what's in the way
    // He keeps a line: the way you're running and where you started. Something on it, he finds the smallest step to
    // one side that gets past it, turns onto that, and once it's behind him (Reflex II and III) turns back onto the line.
    // Reflex III: a wall in the way (nothing gets round it), he runs along it until you stop sprinting.
    // Whatever the level, he never goes faster than lets him stop for (or get round) what he can see: he always looks
    // at least as far ahead as he needs to stop, and he digs in to brake and turn even mid-stride, with both feet off
    // the ground (his legs alone only push while a foot is down, which at 10x isn't often enough to stop in time).
    const float BrakeA = 50f, TurnA = 40f, AssistA = 60f;   // m/s/s: braking, turning, the most his reflexes add
    bool laneOn, following; Vector3 laneO, laneD, followN, followT; float laneOff, stand = 1.2f;
    void Reflexes(bool jumped)
    {
        motion.steerOn = false;
        bool run = B >= 1 && motion.SprintHeld && motion.Wish.sqrMagnitude > 0.1f && motion.state == HumanMotion.State.Standing
                   && !wallRun && !motion.noControl && Time.time >= whirlUntil;
        if (!run) { laneOn = false; following = false; return; }
        // jumping at a wall to run up it: he doesn't brake or turn away from walls (other things he still dodges)
        bool wallsOk = jumped && AS >= 1;

        Vector3 raw = motion.Wish; float mag = Mathf.Min(1f, raw.magnitude);
        Vector3 d = raw / raw.magnitude;
        Vector3 pos = Pelvis.t.position; pos.y = motion.GroundY + 0.55f;   // (shin to waist: low cover, not the floor)
        Vector3 vf = new Vector3(Velocity.x, 0f, Velocity.z);
        float flat = vf.magnitude, top = Top * mag;
        if (!laneOn || Vector3.Angle(d, laneD) > 15f) { laneOn = true; laneD = d; laneO = pos; laneOff = 0f; following = false; }
        else laneD = d;   // (small turns just turn the line)

        Vector3 right = Vector3.Cross(Vector3.up, laneD);
        Vector3 rel = pos - laneO; rel.y = 0f;
        float along = Vector3.Dot(rel, laneD), lat = Vector3.Dot(rel, right);
        float T = B >= 3 ? 1f : B >= 2 ? 0.6f : 0.35f;                       // how far ahead he plans, in seconds of running
        float stop = flat * flat / (2f * BrakeA);                            // how far he needs to stop
        float look = Mathf.Clamp(Mathf.Max(flat * T, stop + 4f), B >= 3 ? 5f : 3f, 60f);
        float maxOff = B >= 3 ? 12f : B >= 2 ? 6f : 2.5f;                    // the furthest he'll step aside
        float cap = top;                                                     // the fastest he can safely go
        Vector3 aim;

        if (following && (Vector3.Dot(d, -followN) < 0.2f || wallsOk)) { following = false; laneO = pos; laneOff = 0f; }   // turned away from the wall
        if (following)
        {
            if (Cast(pos, pos - followN * Mathf.Max(4f, look), out var w) && Mathf.Abs(w.normal.y) < 0.5f)
            {
                followN = FlatN(w.normal);
                followT = (followT - followN * Vector3.Dot(followT, followN)).normalized;
                float dist = w.distance;
                // something along the wall (a pillar, cover): step further out round it. Nothing gets round it: a corner,
                // slow for it and turn onto the next wall
                bool ca = Cast(Along(0f, stand), Along(look, stand), out var c);
                if (!ca) ca = Cast(pos, Along(look, stand), out c);
                if (ca)
                {
                    float cd = c.distance, found = -1f;
                    for (float sd = 1.2f; sd <= 6.01f && found < 0f; sd += 0.75f)
                        if (!Cast(Along(0f, sd), Along(cd + 3f, sd), out _) && !Cast(pos, Along(cd + 3f, sd), out _)) found = sd;
                    if (found > 0f)
                    {
                        stand = found;
                        float st = Mathf.Abs(stand - dist);
                        if (st > 0.1f) cap = Mathf.Min(cap, Mathf.Max(0f, cd - 1f) * Mathf.Sqrt(TurnA / (2f * st)) + 2f);
                    }
                    else
                    {
                        cap = Mathf.Min(cap, Mathf.Sqrt(2f * BrakeA * Mathf.Max(0f, cd - 1.5f)) + 2f);
                        if (cd < 2f + flat * 0.1f) { followT = followN; followN = FlatN(c.normal); stand = 1.2f; }
                    }
                }
                else if (stand > 1.2f && Mathf.Abs(dist - stand) < 0.4f && !Cast(Along(0f, 1.2f), Along(Mathf.Min(look, 10f), 1.2f), out _) && !Cast(pos, Along(Mathf.Min(look, 10f), 1.2f), out _)) stand = 1.2f;
                // in to about a metre off it, never faster toward it than he can stop
                aim = followT * Mathf.Max(2.5f, flat * 0.3f) + followN * (stand - dist);
                if (Vector3.Dot(vf, -followN) > Mathf.Sqrt(2f * BrakeA * Mathf.Max(0f, dist - stand))) aim = followT + followN;
                Vector3 Along(float t, float sd) { Vector3 p = pos + followN * (sd - dist) + followT * t; p.y = pos.y; return p; }
            }
            else { following = false; laneO = pos; laneOff = 0f; aim = laneD; }   // the wall ended: on you go
        }
        else
        {
            // (the line itself, not the way he's cutting across to it, or every step would look a bit further aside)
            Cast(Lane(along, laneOff), Lane(along + look, laneOff), out var h0); bool hit0 = h0.collider != null;
            Cast(pos, Lane(along + look, laneOff), out var h1); bool hit1 = h1.collider != null;
            if (hit0 || hit1)
            {
                var h = !hit1 || (hit0 && h0.distance <= h1.distance) ? h0 : h1;
                float hd = h.distance, past = hd + 3f;
                bool soon = hd < Mathf.Max(flat * T, stop + 6f) + 2f;   // (further off than that: later)
                // a way round it: clear until a few metres past it (whatever is further on, he deals with after)
                bool Clear(float o) => Mathf.Abs(o) <= maxOff + 0.01f && !Cast(Lane(along, o), Lane(along + past, o), out _) && !Cast(pos, Lane(along + past, o), out _);
                float hitLat = Vector3.Dot(h.point - laneO, right);
                float pref = hitLat > lat ? -1f : 1f;                            // step away from the side it's on
                float best = float.NaN;
                if (soon)
                    for (float k = 0.75f; k <= maxOff * 2f + 0.01f && float.IsNaN(best); k += 0.75f)
                        for (int s = 0; s < 2 && float.IsNaN(best); s++)
                        {
                            float o = laneOff + k * (s == 0 ? pref : -pref);
                            if (Clear(o)) best = o;
                        }
                if (!float.IsNaN(best))
                {
                    laneOff = best;
                    // slow enough to get across in time
                    float step = Mathf.Abs(laneOff - lat);
                    if (step > 0.1f) cap = Mathf.Min(cap, Mathf.Max(0f, hd - 1f) * Mathf.Sqrt(TurnA / (2f * step)) + 2f);
                }
                else if (soon && !wallsOk)
                {
                    // nothing gets round it: a wall
                    if (B >= 3 && hd < stop + 6f)
                    {
                        // run along it, the way you were already leaning (or the way with more room)
                        following = true; stand = 1.2f; followN = FlatN(h.normal);
                        followT = Vector3.Cross(Vector3.up, followN);
                        float side = Vector3.Dot(followT, laneD);
                        if (Mathf.Abs(side) < 0.1f)
                        {
                            float a = Cast(pos, pos + followT * 15f, out var ha) ? ha.distance : 15f;
                            float b = Cast(pos, pos - followT * 15f, out var hb) ? hb.distance : 15f;
                            if (b > a) followT = -followT;
                        }
                        else if (side < 0f) followT = -followT;
                    }
                    // stop in time for it
                    cap = Mathf.Min(cap, Mathf.Sqrt(2f * BrakeA * Mathf.Max(0f, hd - 1.5f)));
                }
            }
            else if (laneOff != 0f && Mathf.Abs(lat - laneOff) < 0.4f)
            {
                // it's behind him: Reflex II and III go back to your line, Reflex I carries on from here
                if (B >= 2) { float back = Mathf.Min(look, 10f); if (!Cast(Lane(along, 0f), Lane(along + back, 0f), out _) && !Cast(pos, Lane(along + back, 0f), out _)) laneOff = 0f; }
                else { laneO = pos; laneOff = 0f; }
            }
            else if (laneOff == 0f && Mathf.Abs(lat) < 0.3f) laneO = pos;   // on the line: the line moves with him
            aim = Lane(along + Mathf.Max(2.5f, flat * 0.3f), laneOff) - pos;
        }

        aim.y = 0f;
        aim = aim.sqrMagnitude > 1e-4f ? aim.normalized : laneD;
        // a sharper turn than he can make at this speed: slow for it
        float ang = flat > 1f ? Vector3.Angle(aim, vf) * Mathf.Deg2Rad : 0f;
        if (ang > 0.2f) cap = Mathf.Min(cap, Mathf.Sqrt(TurnA * Mathf.Max(2.5f, flat * 0.3f) / ang));
        // whatever the plan, never faster than he can stop for what's straight ahead, both the way he's heading and the
        // way he's actually going
        if (!wallsOk)
        {
            if (Cast(pos, pos + aim * (stop + 3f), out var g)) cap = Mathf.Min(cap, Mathf.Sqrt(2f * BrakeA * Mathf.Max(0f, g.distance - 1f)));
            if (flat > 0.5f && Cast(pos, pos + vf / flat * (stop + 3f), out g)) cap = Mathf.Min(cap, Mathf.Sqrt(2f * BrakeA * Mathf.Max(0f, g.distance - 1f)));
        }
        cap = Mathf.Clamp(cap, 0f, top);
        motion.steer = aim * mag * (Top > 0.01f ? cap / top : 1f);
        motion.steerOn = true;
        // his reflexes: brake and turn toward that, feet down or not (never pushing him on faster)
        Vector3 dv = aim * cap - vf;
        if (flat > 0.5f) { float fwd = Vector3.Dot(dv, vf / flat); if (fwd > 0f) dv -= vf / flat * fwd; }
        Accelerate(Vector3.ClampMagnitude(dv * 8f, AssistA));

        Vector3 Lane(float a, float o) { Vector3 p = laneO + laneD * a + right * o; p.y = pos.y; return p; }
    }

    // ------------------------------------------------------------------ Lightspeed
    Vector3 boomFrom, boomTo; float boomAt = -1f;
    static MaterialPropertyBlock streakMpb;
    readonly List<HumanBody> boomed = new List<HumanBody>();

    void Lightspeed()
    {
        lightCd.Use(6f);
        Vector3 from = Pelvis.t.position;
        Vector3 to = AimPoint(40f);
        Vector3 d = to - from; d.y = 0f;
        if (d.magnitude > 40f) d = d.normalized * 40f;
        Vector3 end = Ground(from + d * 0.95f) + Vector3.up * 1.0f;
        // a trail of afterimages all along the way, fading toward where he started
        int n = Mathf.Clamp(Mathf.RoundToInt(d.magnitude / 2.5f), 3, 12);
        for (int i = 0; i < n; i++)
        {
            var g = NewGhost();
            PowerFx.Snap(body, g.s);
            Vector3 at = Vector3.Lerp(from, end, (i + 0.5f) / n), off = at - Pelvis.t.position;
            for (int j = 0; j < g.s.at.Count; j++) { var m = g.s.at[j]; m.m03 += off.x; m.m13 += off.y; m.m23 += off.z; g.s.at[j] = m; }
            // (all gone the moment it booms; the ones nearer where he started are older, so redder)
            float older = 0.3f * (1f - (i + 1f) / n);
            g.at = at; g.dir = d.normalized; g.k = 1f; g.born = Time.time - older; g.life = 0.75f + older;
        }
        Teleport(end);
        AddVelocity(d.normalized * 6f);
        motion.AnimatedImpulseOk();   // (his own doing, not a hit)
        PowerFx.Pulse(from, 0.3f, 2f, new Color(1f, 0.9f, 0.5f, 0.5f), 0.3f);
        boomFrom = from; boomTo = end; boomAt = Time.time + 0.75f;
    }

    void LightTick()
    {
        if (boomAt < 0f) return;
        float left = boomAt - Time.time;
        if (left <= 0f) { boomAt = -1f; Boom(); return; }
        // the air he tore through glows, tightening and flickering until it goes off
        Vector3 a = boomFrom, b = boomTo, mid = (a + b) * 0.5f, d = b - a;
        float len = d.magnitude; if (len < 0.1f) return;
        float build = 1f - left / 0.75f;
        float flick = 0.85f + 0.15f * Mathf.Sin(Time.time * 70f);
        if (streakMpb == null) streakMpb = new MaterialPropertyBlock();
        var rot = Quaternion.LookRotation(d / len);
        var rp = new RenderParams(PowerFx.Mat) { matProps = streakMpb, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false };
        float w = Mathf.Lerp(0.5f, 0.12f, build) * flick;
        streakMpb.SetColor("_Color", new Color(1f, 0.75f, 0.3f, 0.25f + 0.25f * build)); streakMpb.SetFloat("_Rim", 1f); streakMpb.SetFloat("_Add", 1f);
        Graphics.RenderMesh(rp, PowerFx.Sphere, 0, Matrix4x4.TRS(mid, rot, new Vector3(w, w, len)));
        w = Mathf.Lerp(0.06f, 0.05f, build) * flick;
        streakMpb.SetColor("_Color", new Color(1f, 1f, 0.95f, 0.5f + 0.5f * build));
        Graphics.RenderMesh(rp, PowerFx.Sphere, 0, Matrix4x4.TRS(mid, rot, new Vector3(w, w, len)));
    }

    // the sonic boom: goes off all along the way he went at once
    void Boom()
    {
        Vector3 a = boomFrom, b = boomTo;
        int n = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / 4f));
        // the hurt first, once per person however many booms reach them
        boomed.Clear();
        for (int i = 0; i <= n; i++)
        {
            Vector3 p = Vector3.Lerp(a, b, i / (float)n);
            PowerFx.Near(p, 3.5f, body);
            foreach (var hb in PowerFx.People) if (!boomed.Contains(hb) && boomed.Count < 20) boomed.Add(hb);
        }
        foreach (var hb in boomed) { var h = hb.GetComponent<HumanHealth>(); if (h != null) h.Blunt(hb[Bone.Chest], 3f); }
        // then the booms: rings, dust, little craters and the push
        for (int i = 0; i <= n; i++) PowerWave.Hit(Vector3.Lerp(a, b, i / (float)n), 3.5f, 11f, body, 0.4f);
    }

    // ------------------------------------------------------------------ afterimages
    // Copies of him left behind as he runs, spaced by distance. The higher the Speed level, the more of them, the
    // longer they last, the hotter the colours (pale gold at Speed, white hot to red at Speed III) and the more they
    // smear out the way he ran. All drawn instanced: one draw per piece of his body, however many copies.
    class Ghost { public readonly PowerFx.Snapshot s = new PowerFx.Snapshot(); public float born = -99f, life = 0.1f, k; public Vector3 at, dir; }
    readonly Ghost[] ghosts = new Ghost[16];
    int ghostNext; float ghostRun;
    static readonly int[] GhostCount = { 3, 5, 8, 12 };
    static readonly float[] GhostLife = { 0.18f, 0.25f, 0.35f, 0.5f };
    static readonly float[] GhostAlpha = { 0.22f, 0.3f, 0.38f, 0.45f };
    static readonly float[] GhostSmear = { 0.1f, 0.3f, 0.6f, 1f };
    static readonly Color[] Head = { new Color(1f, 0.92f, 0.7f), new Color(1f, 0.93f, 0.6f), new Color(1f, 0.97f, 0.8f), new Color(1f, 1f, 1f) };
    static readonly Color[] Mid = { new Color(1f, 0.85f, 0.5f), new Color(1f, 0.8f, 0.35f), new Color(1f, 0.75f, 0.25f), new Color(1f, 0.78f, 0.22f) };
    static readonly Color[] Tail = { new Color(1f, 0.8f, 0.45f), new Color(1f, 0.62f, 0.2f), new Color(1f, 0.42f, 0.1f), new Color(0.85f, 0.1f, 0.04f) };

    Ghost NewGhost()
    {
        var g = ghosts[ghostNext] ?? (ghosts[ghostNext] = new Ghost());
        ghostNext = (ghostNext + 1) % ghosts.Length;
        return g;
    }

    static Material ghostMat; static MaterialPropertyBlock ghostMpb;
    static Material GhostMat
    {
        get
        {
            if (ghostMat == null)
            {
                var sh = Shader.Find("Human/Ghost");
                ghostMat = new Material(sh != null ? sh : PowerFx.Mat.shader);
                ghostMat.enableInstancing = true;
            }
            return ghostMat;
        }
    }
    static readonly Matrix4x4[] gm = new Matrix4x4[16], gStretch = new Matrix4x4[16];
    static readonly Vector4[] gc = new Vector4[16], gd = new Vector4[16], aC = new Vector4[16], aD = new Vector4[16];
    static readonly Ghost[] alive = new Ghost[16];

    void Afterimages(float dt)
    {
        int L = Lv;
        float flat = Flat, fast = Mathf.InverseLerp(motion.sprintSpeed * 0.9f, Top, flat);
        // leave a new one every so far: spread over how long they last, so there are about as many as the level gives
        if (motion.SprintHeld && flat > motion.sprintSpeed * 0.9f && !motion.noControl)
        {
            ghostRun += flat * dt;
            float spacing = Mathf.Max(0.3f, flat * GhostLife[L] / GhostCount[L]);
            if (ghostRun >= spacing)
            {
                ghostRun = 0f;
                var g = NewGhost();
                PowerFx.Snap(body, g.s);
                g.born = Time.time; g.life = GhostLife[L] * (0.6f + 0.4f * fast); g.k = fast;
                g.at = Pelvis.t.position; g.dir = new Vector3(Velocity.x, 0f, Velocity.z).normalized;
            }
        }
        else ghostRun = 0f;

        // the ones still showing, newest first
        float now = Time.time; int na = 0;
        for (int i = 1; i <= ghosts.Length; i++)
        {
            var g = ghosts[(ghostNext - i + ghosts.Length) % ghosts.Length];
            if (g == null || now - g.born >= g.life || g.s.at.Count == 0 || !PowerFx.Visible(g.at, 1.5f)) continue;
            alive[na++] = g;
        }
        if (na == 0) return;

        var bounds = new Bounds(alive[0].at, Vector3.one * 4f);
        for (int i = 0; i < na; i++)
        {
            var g = alive[i];
            float f = Mathf.Clamp01((now - g.born) / g.life);
            Color c = f < 0.4f ? Color.Lerp(Head[L], Mid[L], f / 0.4f) : Color.Lerp(Mid[L], Tail[L], (f - 0.4f) / 0.6f);
            float a = GhostAlpha[L] * (0.55f + 0.45f * g.k) * Mathf.Pow(1f - f, 1.5f);
            aC[i] = new Vector4(c.r, c.g, c.b, a);
            float smear = GhostSmear[L] * Mathf.Max(0.3f, g.k);
            aD[i] = new Vector4(g.dir.x, g.dir.y, g.dir.z, smear);
            // stretched out the way he ran, more the older it is
            float s = 1f + smear * 0.6f * (0.3f + f);
            Vector3 u = g.dir, p = g.at;
            var M = Matrix4x4.identity;
            M.m00 = 1f + (s - 1f) * u.x * u.x; M.m01 = (s - 1f) * u.x * u.y; M.m02 = (s - 1f) * u.x * u.z;
            M.m10 = (s - 1f) * u.y * u.x; M.m11 = 1f + (s - 1f) * u.y * u.y; M.m12 = (s - 1f) * u.y * u.z;
            M.m20 = (s - 1f) * u.z * u.x; M.m21 = (s - 1f) * u.z * u.y; M.m22 = 1f + (s - 1f) * u.z * u.z;
            Vector3 sp = M.MultiplyVector(p);
            M.m03 = p.x - sp.x; M.m13 = p.y - sp.y; M.m23 = p.z - sp.z;
            gStretch[i] = M;
            bounds.Encapsulate(new Bounds(p, Vector3.one * (4f + s)));
        }

        if (ghostMpb == null) ghostMpb = new MaterialPropertyBlock();
        var rp = new RenderParams(GhostMat) { matProps = ghostMpb, worldBounds = bounds, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false };
        var key = alive[0].s;
        for (int m = 0; m < key.meshes.Count; m++)
        {
            var mesh = key.meshes[m];
            if (mesh == null) continue;
            int n = 0;
            for (int i = 0; i < na; i++)
            {
                var s = alive[i].s;
                if (s.meshes.Count <= m || s.meshes[m] != mesh) continue;   // (a part lost since that copy)
                gm[n] = gStretch[i] * s.at[m]; gc[n] = aC[i]; gd[n] = aD[i]; n++;
            }
            if (n == 0) continue;
            ghostMpb.SetVectorArray("_Color", gc); ghostMpb.SetVectorArray("_Dir", gd);
            Graphics.RenderMeshInstanced(rp, mesh, 0, gm, n);
        }
    }

    protected override string Hint()
    {
        string s = "SPEED: Shift sprint x" + Mult;
        if (BS >= 1) s += "   F while sprinting: flurry";
        if (AS >= 1 && B >= 1) s += "   Space just before a wall: run up it";
        if (AS >= 2) s += whirlCd.Ok ? "   E whirlwind" : "   E in " + Mathf.CeilToInt(whirlCd.Left);
        if (Cap) s += lightCd.Ok ? "   X lightspeed" : "   X in " + Mathf.CeilToInt(lightCd.Left);
        return s;
    }
}
