// DENSITY: heavy as iron or light as a feather.
// E heavy, Z light (the same key again: back to normal, and that key rests 2 s). X Neutron Star.
// Heavy, he looks more like iron with every Iron upgrade (silver and shiny by Iron III), his punches knock people back
// further with every Iron level (Iron III sends them flying), and hard landings dig craters
// into the voxel floor. Light, he can glide (better with every Feather upgrade). The heavier he is, the more he can
// pick up and carry (or drag), and heavy enough he rips lumps out of walls and pillars (see Carry, below).
using System.Collections.Generic;
using UnityEngine;

public class PowerDensity : PowerBehaviour, IBulletProof, IDamageFilter
{
    public override string Id => "density";
    enum Mode { Normal, Heavy, Light }
    Mode mode;
    float k = 1f;                       // weight now
    float eRest, zRest;                 // a key used to go back to normal rests 2 s
    bool wasGrounded = true, meteor, crushed;
    float lowestVy;
    float starUntil, starT; Cooldown starCd;
    const float StarTime = 6f, StarRadius = 10f;

    bool Heavy => mode == Mode.Heavy || Time.time < starUntil;
    // how much his body throws sparks scraping along things (HumanGore.Rub): only heavy, more with every Iron level
    static readonly float[] ironSparks = { 0.3f, 0.55f, 0.8f, 1f };
    static readonly float[] ironHard = { 0.45f, 0.65f, 0.85f, 1f };
    public float SparkMetal => !On ? 0f : Star ? 1.2f : mode == Mode.Heavy ? ironSparks[A] * Mathf.InverseLerp(1f, HeavyWeight, k) : 0f;
    bool Star => Time.time < starUntil;
    float HeavyWeight => A >= 1 ? 5f : 3f;

    protected override void End()
    {
        if (gliding) StopGlide();
        mode = Mode.Normal; k = 1f; starUntil = 0f; meteor = false;
        body.SetMassScale(1f); body.ImpactHardness = 0f;
        motion.speedScale = 1f; motion.jumpScale = 1f; motion.steadfast = false; motion.floating = false;
        health.noFallDamage = false;
        body.SetFx(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0));
    }

    // E or Z: go that way, or back to normal (and then that key rests 2 s). Heavy straight to light is fine.
    void Press(Mode m)
    {
        if (BS < 1 && !motion.Grounded) return;                     // Switch I: any time, even mid-air
        if (mode == m)
        {
            mode = Mode.Normal;
            if (m == Mode.Heavy) eRest = Time.time + 2f; else zRest = Time.time + 2f;
        }
        else
        {
            if (m == Mode.Heavy && Time.time < eRest) return;
            if (m == Mode.Light && Time.time < zRest) return;
            mode = m;
        }
    }

    protected override void Tick(float dt)
    {
        bool grounded = motion.Grounded;
        // Switch II: light, in the air, at the top of the jump: go heavy and drop like a meteor
        if (Tap(K.eKey) && BS >= 2 && mode == Mode.Light && !grounded && Velocity.y < 2f && Time.time >= eRest)
        {
            mode = Mode.Heavy; meteor = true; k = HeavyWeight;
            SetVelocity(new Vector3(Velocity.x * 0.3f, -25f, Velocity.z * 0.3f));
        }
        else if (Tap(K.eKey)) Press(Mode.Heavy);
        if (Tap(K.zKey)) Press(Mode.Light);

        if (Tap(K.xKey) && Cap && starCd.Ok && !Star) { starUntil = Time.time + StarTime; starT = 0f; starCd.Use(StarTime + 15f); }

        float target = Star ? HeavyWeight * 2f : mode == Mode.Heavy ? HeavyWeight : mode == Mode.Light ? 0.5f : 1f;
        // changing takes half a second, unless Switch I
        k = BS >= 1 ? target : Mathf.MoveTowards(k, target, dt * Mathf.Max(2f, Mathf.Abs(target - 1f) * 2f));
        body.SetMassScale(k);
        // how hard he is: iron gets harder with every Iron level (Impacts: a hard body puts its blow into the wall)
        float hk = Mathf.InverseLerp(1f, HeavyWeight, k);
        body.ImpactHardness = Star ? 1f : mode == Mode.Heavy ? ironHard[A] * hk : 0f;

        bool heavy = Heavy, light = mode == Mode.Light;
        motion.speedScale = heavy ? 0.85f : light ? 1.1f : 1f;
        motion.jumpScale = heavy ? 0.75f : light ? (B >= 1 ? 2f : 1.4f) : 1f;
        motion.steadfast = heavy && (A >= 2 || Star);
        health.noFallDamage = (heavy && A >= 2) || (light && B >= 1) || meteor || Star;


        // landings
        float vy = Velocity.y;
        if (!grounded) lowestVy = Mathf.Min(lowestVy, vy);
        if (!grounded && heavy && AS >= 1 && !crushed && vy < -4f) Crush();
        if (grounded && !wasGrounded) Land(-lowestVy, heavy);
        if (grounded) lowestVy = 0f;
        wasGrounded = grounded;

        Look();
        DrawTrails();
        if (Star) DrawStar(dt);
    }

    // a heavy landing: with Crush II (or as a meteor) a shockwave goes out. (The crater itself is Impacts': his weight,
    // speed and hardness against what he lands on.)
    void Land(float impact, bool heavy)
    {
        Vector3 at = (body[Bone.FootL].t.position + body[Bone.FootR].t.position) * 0.5f;
        if (heavy && meteor)
            PowerWave.Hit(at, 8f, 15f, body, 2.2f);
        else if (heavy && impact > 5f && AS >= 2)
        {
            float hard = Mathf.Clamp01((impact - 5f) / 12f) * (k / 3f);
            float dig = Mathf.Lerp(0.4f, 1.6f, hard);
            PowerWave.Hit(at, Mathf.Lerp(3f, 6f, hard), Mathf.Lerp(6f, 12f, hard), body, dig);
        }
        meteor = false; crushed = false; lowestVy = 0f;
    }

    // how he looks: more like iron with every Iron upgrade (silver and shiny by Iron III); light, he looks the same
    void Look()
    {
        float hk = Star ? 1f : Mathf.InverseLerp(1f, HeavyWeight, k);
        Color col, glow;
        if (Star) { col = new Color(0.12f, 0.1f, 0.16f, 0.95f); glow = new Color(0.18f, 0.08f, 0.35f, 0.9f) * (0.75f + 0.25f * Mathf.Sin(Time.time * 9f)); glow.a = 0.9f; }
        else if (hk <= 0.001f) { col = new Color(0, 0, 0, 0); glow = new Color(0, 0, 0, 0); }
        else
        {
            // iron: base heavy a hint of grey, Iron I a dull grey sheen, Iron II dark iron, Iron III polished dark steel
            // (mostly reflections: a dark floor below, bright highlights above, like a steel ball)
            Color[] tone = { new Color(0.5f, 0.5f, 0.52f), new Color(0.42f, 0.43f, 0.46f), new Color(0.5f, 0.51f, 0.54f), new Color(0.62f, 0.63f, 0.66f) };
            float[] amount = { 0.2f, 0.55f, 0.85f, 1f }, metal = { 0f, 0.35f, 0.7f, 1f };
            int lv = A;
            col = tone[lv]; col.a = amount[lv] * hk;
            glow = new Color(0f, 0f, 0f, metal[lv] * hk);
        }
        body.SetFx(col, glow);
    }

    protected override void Step(float dt)
    {
        if (!On) return;
        bool grounded = motion.Grounded;
        bool light = mode == Mode.Light;
        if (!gliding) motion.floating = false;
        bool wantGlide = light && !grounded && B >= 1 && Hold(K.spaceKey) && Velocity.y < 1.5f;
        if (wantGlide) Glide(dt); else if (gliding) StopGlide();
        if (light && !grounded && !gliding && Velocity.y < -3f) Accelerate(Vector3.up * (-3f - Velocity.y) * 5f);   // Feather I: fall slowly
        if (Star) Pull(dt);
    }

    // carrying: the shared code (PowerCarry.cs); he lifts 60 kg times his weight squared
    protected override float Capacity => 60f * k * k;

    // ------------------------------------------------------------------ gliding (light, hold Space in the air)
    // Flies like a skydiver with a wingsuit: he lies belly down, arms out and bent, legs bent behind, and goes where you
    // look. Look down to dive and pick up speed; look up to trade that speed for height (pull up too long and you
    // stall). Feather III is fast and steady; Feather II is just as quick but wobbles and steers loosely; Feather I
    // steers well but never gets going much.
    bool gliding; Vector3 lastFlat; float roll;
    void Glide(float dt)
    {
        if (!gliding) { gliding = true; lastFlat = Velocity; lastFlat.y = 0f; roll = 0f; }
        motion.floating = true; motion.noControl = true; motion.externalPose = true;
        float steer = B >= 3 ? 2.2f : B >= 2 ? 1.1f : 2f;          // how quickly it turns to where you look
        float top = B >= 3 ? 40f : B >= 2 ? 30f : 12f;             // fastest it goes
        float liftK = B >= 3 ? 2f : B >= 2 ? 1.6f : 1.4f;
        Vector3 v = Velocity, look = AimDir;
        float pitch = Mathf.Asin(Mathf.Clamp(look.y, -1f, 1f));
        Vector3 flatLook = new Vector3(look.x, 0f, look.z); float fl = flatLook.magnitude;
        Vector3 hdir = fl > 1e-3f ? flatLook / fl : Vector3.forward;
        float cos2 = Mathf.Cos(pitch); cos2 *= cos2;
        // gravity, eased off when he's level (the wings hold him up)
        v.y += -9.81f * (1f - 0.75f * cos2) * dt;
        Vector3 flat = new Vector3(v.x, 0f, v.z); float hs = flat.magnitude;
        // falling turns into forward speed
        if (v.y < 0f) { float lift = -v.y * liftK * cos2 * dt; v.y += lift; flat += hdir * lift; }
        // looking up turns forward speed into height
        if (pitch > 0f) { float climb = hs * Mathf.Sin(pitch) * 0.8f * dt; v.y += climb * 3.2f; flat -= hdir * climb; }
        // turning towards where you look
        hs = flat.magnitude;
        flat = Vector3.Lerp(flat, hdir * hs, 1f - Mathf.Exp(-steer * dt));
        // Feather II: wobbly
        if (B == 2)
        {
            float t = Time.time * 1.7f;
            Vector3 side = Vector3.Cross(Vector3.up, hdir);
            flat += side * (Mathf.PerlinNoise(t, 3.1f) - 0.5f) * 9f * dt;
            v.y += (Mathf.PerlinNoise(7.3f, t) - 0.5f) * 5f * dt;
        }
        // air drag (Feather I has the most)
        flat *= Mathf.Pow(B >= 2 ? 0.82f : 0.6f, dt);
        v.y *= Mathf.Pow(0.67f, dt);
        flat = Vector3.ClampMagnitude(flat, top);
        v = new Vector3(flat.x, v.y, flat.z);
        // apply it to his whole body (the physics adds gravity after this, so that's taken out here)
        AddVelocity(v - Velocity - Physics.gravity * dt);

        // lie belly down along the way he's going, banking into turns
        Vector3 head = v.sqrMagnitude > 1f ? v.normalized : hdir;
        head = Vector3.Slerp(head, new Vector3(head.x, head.y * 0.6f, head.z).normalized, 0.25f);   // head first, along the dive
        float turn = Vector3.SignedAngle(lastFlat, flat, Vector3.up) / Mathf.Max(dt, 1e-4f);
        lastFlat = flat;
        roll = Mathf.Lerp(roll, Mathf.Clamp(-turn * 0.25f, -45f, 45f) + (B == 2 ? (Mathf.PerlinNoise(Time.time * 2.3f, 1.1f) - 0.5f) * 40f : 0f), 1f - Mathf.Exp(-4f * dt));
        Vector3 belly = Vector3.ProjectOnPlane(Vector3.down, head).normalized;
        if (belly.sqrMagnitude < 0.5f) belly = -hdir;
        Quaternion want = Quaternion.AngleAxis(roll, head) * Quaternion.LookRotation(belly, head);
        Turn(Pelvis.rb, want); Turn(Chest.rb, want); Turn(body[Bone.Spine].rb, want);
        SkydivePose();
    }
    void StopGlide()
    {
        gliding = false; trailN = 0;
        motion.noControl = false; motion.externalPose = false; motion.floating = false;
    }
    static void Turn(Rigidbody rb, Quaternion want)
    {
        if (rb == null) return;
        Quaternion err = want * Quaternion.Inverse(rb.rotation);
        err.ToAngleAxis(out float ang, out Vector3 axis);
        if (ang > 180f) ang -= 360f;
        if (float.IsNaN(axis.x) || axis.sqrMagnitude < 1e-6f) return;
        rb.AddTorque(axis.normalized * (ang * Mathf.Deg2Rad) * 70f - rb.angularVelocity * 12f, ForceMode.Acceleration);
    }
    // a head-first dive: body long and straight, arms swept back along his sides with the hands out a little, legs
    // straight and together trailing behind, toes pointed, head tipped up to look where he's going. Diving steeper,
    // the arms tuck in tighter; levelling out, they open a little.
    void SkydivePose()
    {
        float open = Mathf.Clamp01(1f + Velocity.normalized.y);          // 0 straight down, 1 level
        foreach (var side in new[] { -1, 1 })
        {
            var u = body[side < 0 ? Bone.UpperArmL : Bone.UpperArmR]; var l = body[side < 0 ? Bone.LowerArmL : Bone.LowerArmR];
            var h = body[side < 0 ? Bone.HandL : Bone.HandR];
            var th = body[side < 0 ? Bone.ThighL : Bone.ThighR]; var sh = body[side < 0 ? Bone.ShinL : Bone.ShinR];
            var ft = body[side < 0 ? Bone.FootL : Bone.FootR];
            body.Pose(u, -25f, 0f, Mathf.Lerp(12f, 30f, open)); body.Pose(l, 8f); body.Pose(h, -15f);
            body.Pose(th, -6f, 0f, Mathf.Lerp(2f, 7f, open)); body.Pose(sh, -6f); body.Pose(ft, -35f);
            foreach (var p in new[] { u, l, h, th, sh, ft }) body.Drive(p, 0.9f);
        }
        body.Pose(body[Bone.Spine], -5f); body.Pose(body[Bone.Chest], -6f); body.Pose(body[Bone.Head], -30f);
        Trails();
    }

    // streaks of air off his hands and feet when he's going fast
    readonly Vector3[,] trail = new Vector3[4, 14];
    int trailN, trailHead;
    float trailT;
    void Trails()
    {
        trailT -= Time.fixedDeltaTime;
        if (trailT <= 0f)
        {
            trailT = 0.025f;
            trailHead = (trailHead + 1) % 14; trailN = Mathf.Min(14, trailN + 1);
            Bone[] ends = { Bone.HandL, Bone.HandR, Bone.FootL, Bone.FootR };
            for (int i = 0; i < 4; i++) trail[i, trailHead] = body[ends[i]].t.position;
        }
    }
    void DrawTrails()
    {
        if (!gliding) return;
        float speed = Velocity.magnitude;
        if (speed < 9f) return;
        float k = Mathf.Clamp01((speed - 9f) / 20f);
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < trailN - 1; j++)
            {
                int a = (trailHead - j + 14) % 14, b = (trailHead - j - 1 + 14) % 14;
                float fade = 1f - j / (float)(trailN - 1);
                PowerFx.Box(trail[i, a], trail[i, b], 0.02f * fade + 0.005f, 0.02f * fade + 0.005f, new Color(0.85f, 0.92f, 1f, 0.5f * fade * k), Vector3.up, 1f);
            }
    }

    // Crush I: coming down heavy on someone
    void Crush()
    {
        Vector3 feet = (body[Bone.FootL].t.position + body[Bone.FootR].t.position) * 0.5f;
        PowerFx.Near(feet + Vector3.down * 0.3f, 0.7f, body);
        foreach (var hb in PowerFx.People)
        {
            var under = PowerFx.Nearest(hb, feet);
            if (under == null) continue;
            PowerFx.Pressure(under, 4f * k / 3f);
            PowerFx.Weaken(under);
            PowerFx.Launch(hb, Vector3.down * 4f);
            PowerFx.Knock(hb);
            crushed = true;
        }
    }

    // ------------------------------------------------------------------ Neutron Star
    // For 6 seconds everything loose within 10 m falls towards him (people are knocked off their feet). When it ends,
    // it all gets thrown back out at once: a huge shockwave and a crater. The landing is what hurts.
    void Pull(float dt)
    {
        Vector3 c = Centre;
        float ramp = Mathf.Clamp01(starT / 1.2f);
        PowerFx.Near(c, StarRadius, body);
        foreach (var rb in PowerFx.Things)
        {
            Vector3 d = c - rb.worldCenterOfMass; float dist = d.magnitude;
            if (dist < 0.8f) { rb.linearVelocity *= 0.9f; continue; }
            CorpseFreeze.Wake(rb);
            Vector3 swirl = Vector3.Cross(Vector3.up, d / dist) * 6f;
            rb.AddForce((d / dist * 30f + swirl) * ramp - Physics.gravity * 0.6f * ramp, ForceMode.Acceleration);
        }
        foreach (var hb in PowerFx.People)
        {
            Vector3 d = c - hb[Bone.Pelvis].t.position; float dist = d.magnitude;
            if (dist < 1f) continue;
            Vector3 swirl = Vector3.Cross(Vector3.up, d / dist) * 4f;
            foreach (var p in hb.parts) if (p.rb != null && !p.severed) { CorpseFreeze.Wake(p.rb); p.rb.AddForce((d / dist * 20f + swirl) * ramp - Physics.gravity * 0.5f * ramp, ForceMode.Acceleration); }
            PowerFx.Knock(hb);
        }
        if (Time.time >= starUntil - Time.fixedDeltaTime * 1.5f) Release();
    }

    void Release()
    {
        starUntil = 0f;
        Vector3 c = Centre;
        PowerWave.Hit(c, StarRadius * 1.3f, 24f, body, 2.8f);
        // the flash: a blinding white core, then a violet shell racing out
        PowerFx.Pulse(c, 0.5f, 3f, new Color(1f, 1f, 1f, 0.95f), 0.18f);
        PowerFx.Pulse(c, 1f, StarRadius * 1.4f, new Color(0.55f, 0.35f, 1f, 0.55f), 0.5f);
        PowerFx.Pulse(c, 0.5f, StarRadius * 0.8f, new Color(0.85f, 0.8f, 1f, 0.4f), 0.3f);
        if (HumanCamera.Main != null) HumanCamera.Main.Shake(1.5f, c);
    }

    // What it looks like: a black core with a thin blazing ring of light round its edge, a thick glowing disc of matter
    // falling in (white hot near him, violet further out, winding in as it turns, with depth: layers that turn at
    // different speeds and specks of light scattered through it), and the floor under him slowly caving in.
    // At the end: a blinding flash and everything thrown back out.
    Matrix4x4[] mats = new Matrix4x4[120];
    MaterialPropertyBlock diskMpb, dustMpb;
    float caveT;
    void DrawStar(float dt)
    {
        starT += dt;
        Vector3 c = Centre;
        float grow = Mathf.Clamp01(starT / 0.8f), end = Mathf.Clamp01((starUntil - Time.time) / 0.35f);
        float s = grow * (0.35f + 0.65f * end);
        float throb = 1f + 0.06f * Mathf.Sin(Time.time * 22f);
        // the core and its ring of light
        PowerFx.Ball(c, 0.85f * s, new Color(0f, 0f, 0f, 1f), 0f, 0f);   // solid black
        PowerFx.Ball(c, 0.95f * s * throb, new Color(0.85f, 0.8f, 1f, 0.55f), 1f);
        PowerFx.Ball(c, 1.4f * s, new Color(0.45f, 0.25f, 1f, 0.18f), 1f);
        if (diskMpb == null) { diskMpb = new MaterialPropertyBlock(); dustMpb = new MaterialPropertyBlock(); }
        // the disc, tipped a little and slowly wobbling. It has depth: nine layers stacked through its thickness (thick in
        // the middle, thin at the edge), each turning at its own speed, so it shifts and swirls as the camera moves round
        var tilt = Quaternion.Euler(10f + 4f * Mathf.Sin(Time.time * 0.7f), 0f, 6f * Mathf.Cos(Time.time * 0.5f));
        Vector3 up = tilt * Vector3.up;
        diskMpb.SetColor("_Hot", new Color(1f, 0.95f, 1f, 1f)); diskMpb.SetFloat("_Rim", 0f); diskMpb.SetFloat("_Add", 1f);
        for (int L = -4; L <= 4; L++)
        {
            float f = L / 4f, thick = 0.55f * s;
            float rr = 6f * s * (1f - 0.35f * f * f);                    // outer layers narrower: a lens shape
            diskMpb.SetColor("_Color", new Color(0.45f, 0.22f, 1f, 0.5f * (1f - 0.75f * Mathf.Abs(f))));
            diskMpb.SetFloat("_Disk", 1.6f + L * 0.12f);
            var q = tilt * Quaternion.Euler(0f, Time.time * (25f + L * 6f) + L * 40f, 0f);
            Graphics.RenderMesh(new RenderParams(PowerFx.Mat) { matProps = diskMpb }, PowerWave.DiscMesh, 0, Matrix4x4.TRS(c + up * f * thick, q, new Vector3(rr, 1f, rr)));
        }
        // stars and grit lying along the spiral arms, scattered through the disc's thickness, turning with it
        int n = mats.Length;
        for (int i = 0; i < n; i++)
        {
            float life = Mathf.Repeat(Time.time * 0.12f + i * 0.0831f, 1f);
            float r = Mathf.Lerp(6f, 1.1f, life * life) * s;
            float arm = (i % 3) * (Mathf.PI * 2f / 3f);
            float ang = arm + Mathf.Log(Mathf.Max(r, 0.1f)) * -1.8f + Time.time * 1.6f + Mathf.Sin(i * 3.7f) * 0.25f;
            float h = Mathf.Sin(i * 1.93f) * 0.3f * s * (r / (6f * s));
            Vector3 p = c + tilt * new Vector3(Mathf.Cos(ang) * r, h, Mathf.Sin(ang) * r);
            float size = Mathf.Lerp(0.09f, 0.03f, life) * (i % 7 == 0 ? 2.2f : 1f);
            mats[i] = Matrix4x4.TRS(p, Quaternion.Euler(i * 31f, ang * 57f, 0f), Vector3.one * size);
        }
        dustMpb.SetColor("_Color", new Color(0.88f, 0.84f, 1f, 0.95f)); dustMpb.SetFloat("_Rim", 0f); dustMpb.SetFloat("_Add", 1f); dustMpb.SetFloat("_Disk", 0f);
        Graphics.RenderMeshInstanced(new RenderParams(PowerFx.Mat) { matProps = dustMpb }, PowerFx.Sphere, 0, mats, n);
        // the floor under him caves in, a little more every half second
        caveT -= dt;
        if (caveT <= 0f && VoxelFloor.Any)
        {
            caveT = 0.5f;
            Vector3 g = Ground(c);
            float r = Mathf.Lerp(0.8f, 3.2f, Mathf.Clamp01(starT / StarTime));
            VoxelFloor.DigAt(g, r, r * 0.25f);
        }
        if (HumanCamera.Main != null) HumanCamera.Main.Shake(0.12f + 0.1f * grow, c);
    }

    // punches: harder with every Iron level while heavy, and Neutron Star doubles them. A heavy punch also throws them
    // back, further with every Iron level (Iron III sends them flying), and from Iron I knocks them down
    static readonly float[] ironKnock = { 3f, 6f, 10f, 16f };
    protected override void OnPunch(BonePart target, HumanBody who, Vector3 at, Vector3 dir)
    {
        if (!Heavy || who == null) return;
        float v = ironKnock[A] * (Star ? 1.5f : 1f);
        Vector3 d = dir; d.y = 0f; d = (d.sqrMagnitude > 1e-4f ? d.normalized : dir) + Vector3.up * 0.3f;
        PowerFx.Launch(who, d.normalized * v);
        if (A >= 1) PowerFx.Knock(who);
        if (A >= 2) PowerWave.Impact(at, -dir, 1f + A * 0.5f);
        if (A >= 3 && HumanCamera.Main != null) HumanCamera.Main.Shake(0.2f, at);
    }
    static readonly float[] ironPunch = { 2.2f, 3.2f, 4.2f, 5.4f }, ironCrater = { 0.15f, 0.25f, 0.36f, 0.5f };
    protected override float PunchForce => (Heavy ? ironPunch[A] : mode == Mode.Light ? 1.1f : 1.6f) * (Star ? 2f : 1f);
    protected override float PunchCrater => Heavy ? ironCrater[A] * (Star ? 2f : 1f) : 0f;
    // Neutron Star: twice as hard to hurt
    public float DamageScale(BonePart p, DamageKind kind) => On && Star ? 0.5f : 1f;

    // Iron III: bullets flatten on him while he's heavy
    public int Bullet(BonePart p, RaycastHit hit, Vector3 dir, float energy)
    {
        if (!On || !Heavy || A < 3) return 0;
        PowerFx.Pulse(hit.point, 0.02f, 0.12f, new Color(1f, 0.85f, 0.5f, 0.8f), 0.15f);
        return 2;
    }

    protected override string Hint()
    {
        string s = "DENSITY: " + (Star ? "NEUTRON STAR" : mode == Mode.Heavy ? "HEAVY x" + HeavyWeight : mode == Mode.Light ? "LIGHT x0.5" : "normal");
        s += Time.time < eRest ? "   E rests " + (eRest - Time.time).ToString("0.0") : "   E heavy";
        s += Time.time < zRest ? "   Z rests " + (zRest - Time.time).ToString("0.0") : "   Z light";
        if (B >= 1 && mode == Mode.Light) s += gliding ? "   GLIDING: look down to dive, up to climb" : "   hold Space in the air: glide";
        if (Cap) s += starCd.Ok ? "   X Neutron Star" : "   X in " + Mathf.CeilToInt(starCd.Left);
        s += CarryHint();
        return s;
    }
}
