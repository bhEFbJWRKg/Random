// SWARM: his body bursts into a cloud of real chunks of himself (a few big lumps, more middling ones, lots of small
// bits: skin on the outside, his insides on the cut faces) with drops of his blood floating among them. Coming back
// together, everything spins up into a little tornado on the spot and he's built back up out of it, feet first.
// E cloud. Z sends a piece of an arm off as a swarm: 6 shots, the hands, then the forearms, then the upper arms
// (bigger clouds); each flies home and builds itself back onto him. X Hive: ten tiny copies of him, until X again.
using System.Collections.Generic;
using UnityEngine;

public class PowerSwarm : PowerBehaviour
{
    public override string Id => "swarm";
    const float BurstTime = 0.3f;
    // the tornado: pieces spin up into it, then leave it for their place on him, bottom first
    const float SpinUp = 0.5f, BuildTime = 0.6f, Materialise = 0.3f, ReformTime = SpinUp + BuildTime + Materialise;

    // ------------------------------------------------------------------ chunks of him
    // Each chunk is cut out of one of his parts' voxel grid (a lumpy ball of it, on the same samples), so it shows
    // exactly what's there: skin where it reached his surface, fat, muscle, bone and organs on the cut faces, his blood
    // soaked in. Each chunk is drawn several times over (big ones once), so a whole cloud is a handful of draws.
    class Chunk { public Mesh mesh; public BonePart part; public Vector3 centre; public float r; public readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock(); }
    struct Mix { public int n, per; public float rMin, rMax; public bool surface; public Mix(int n, float a, float b, int per, bool s) { this.n = n; rMin = a; rMax = b; this.per = per; surface = s; } }
    // the cloud: 3 big lumps (a sixth of his head, a slab of his chest), 5 middling, 10 kinds of small bits
    static readonly Mix[] CloudMix = { new Mix(3, 0.075f, 0.105f, 1, true), new Mix(5, 0.045f, 0.06f, 3, true), new Mix(10, 0.02f, 0.035f, 7, false) };
    // a sent swarm, by what was sent: a hand, a forearm, an upper arm
    static readonly Mix[][] LimbMix = {
        new[] { new Mix(3, 0.022f, 0.03f, 4, true), new Mix(3, 0.015f, 0.022f, 6, false) },
        new[] { new Mix(4, 0.026f, 0.036f, 4, true), new Mix(4, 0.018f, 0.026f, 7, false) },
        new[] { new Mix(5, 0.032f, 0.044f, 4, true), new Mix(5, 0.022f, 0.03f, 8, false) } };
    // a sent swarm's chunks are drawn this much bigger while they're away (so you can see them), back to true size as
    // they build back onto him
    static float Big(int size) => 1.9f + 0.3f * size;
    const float JoinTime = 0.6f, DissolveOut = 0.15f;

    Material chunkMat, dropMat;
    readonly Matrix4x4[] cm = new Matrix4x4[128];
    readonly Matrix4x4[] dm = new Matrix4x4[256];

    // a set of chunks and the pieces drawn from them
    class Pieces
    {
        public readonly List<Chunk> chunks = new List<Chunk>();
        public readonly List<int> chunkOf = new List<int>();       // per piece
        public readonly List<Vector3> off = new List<Vector3>();   // per piece: where it sits in the cloud
        public readonly List<Vector3> start = new List<Vector3>(); // per piece: where it flew out from
        public readonly List<float> spin = new List<float>();      // per piece: how fast it tumbles (big ones slower)
        public int Count => chunkOf.Count;
        public void Clear() { chunkOf.Clear(); off.Clear(); start.Clear(); spin.Clear(); }
    }

    void EnsureMat() { if (chunkMat == null) chunkMat = new Material(body.Material) { name = "Swarm chunks", enableInstancing = true }; }

    // cut chunks out of the given parts, as the mix says; their meshes are made in one go after (SurfaceBuilder.Run)
    void Cut(Pieces into, List<BonePart> from, Mix[] mix, float spread)
    {
        EnsureMat();
        var w = new List<float>(); float total = 0f;
        foreach (var p in from) { var g = p.grid; float v = (g.nx - 1) * (g.ny - 1) * (g.nz - 1) * g.h * g.h * g.h; w.Add(v); total += v; }
        int c = 0;
        into.Clear();
        foreach (var m in mix)
            for (int k = 0; k < m.n; k++, c++)
            {
                float pick = Random.value * total; int s = 0;
                while (s < from.Count - 1 && pick > w[s]) { pick -= w[s]; s++; }
                var part = from[s]; var g = part.grid;
                float r = Random.Range(m.rMin, m.rMax);
                Vector3 centre = (g.main.a + g.main.b) * 0.5f;
                for (int tries = 0; tries < 60; tries++)
                {
                    int i = Random.Range(1, g.nx - 1), j = Random.Range(1, g.ny - 1), kk = Random.Range(1, g.nz - 1);
                    float sd = g.Sdf(g.Index(i, j, kk));
                    // surface lumps: near the skin, so they carry some of it; others anywhere inside
                    if (m.surface ? sd < -0.003f && sd > -r * 0.6f : sd < -0.004f) { centre = g.Pos(i, j, kk); break; }
                }
                Chunk ch;
                if (c < into.chunks.Count) ch = into.chunks[c]; else { ch = new Chunk { mesh = new Mesh { name = "Swarm chunk" } }; into.chunks.Add(ch); }
                ch.part = part; ch.centre = centre; ch.r = r;
                var cut = CutGrid(g, centre, r, c * 7.31f + Random.value * 50f);
                SurfaceBuilder.Add(cut, ch.mesh, part.id, 0, cut.ny);
                ch.mpb.Clear();
                part.rends[0].GetPropertyBlock(ch.mpb);       // his skin tone, his blood soaked in, his power's look
                ch.mpb.SetFloat("_Bend", 0f);
                for (int q = 0; q < m.per; q++)
                {
                    into.chunkOf.Add(c);
                    into.off.Add(Random.insideUnitSphere * spread + Vector3.up * Random.Range(-0.2f, 0.35f) * spread);
                    into.start.Add(Vector3.zero);
                    into.spin.Add(Mathf.Min(450f, Random.Range(120f, 300f) * 0.03f / Mathf.Max(0.01f, r)));   // degrees a second
                }
            }
        while (into.chunks.Count > c) { Destroy(into.chunks[into.chunks.Count - 1].mesh); into.chunks.RemoveAt(into.chunks.Count - 1); }
    }

    // a lumpy ball of a part's grid, closed off where it was cut (only as big as the part, so a small part is cheap)
    static VoxelGrid CutGrid(VoxelGrid g, Vector3 c, float r, float seed)
    {
        float h = g.h, m = r * 1.3f + h;
        int i0 = Mathf.Max(-1, Mathf.FloorToInt((c.x - m - g.min.x) / h)), i1 = Mathf.Min(g.nx, Mathf.CeilToInt((c.x + m - g.min.x) / h));
        int j0 = Mathf.Max(-1, Mathf.FloorToInt((c.y - m - g.min.y) / h)), j1 = Mathf.Min(g.ny, Mathf.CeilToInt((c.y + m - g.min.y) / h));
        int k0 = Mathf.Max(-1, Mathf.FloorToInt((c.z - m - g.min.z) / h)), k1 = Mathf.Min(g.nz, Mathf.CeilToInt((c.z + m - g.min.z) / h));
        int nx = i1 - i0 + 1, ny = j1 - j0 + 1, nz = k1 - k0 + 1;
        var o = VoxelGrid.Empty(g.min + new Vector3(i0, j0, k0) * h, h, nx, ny, nz);
        o.main = g.main;
        Vector3 sd3 = Vector3.one * seed;
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    int idx = o.Index(i, j, k);
                    int si = i0 + i, sj = j0 + j, sk = k0 + k;
                    float carve = -1f;
                    if (si >= 0 && sj >= 0 && sk >= 0 && si < g.nx && sj < g.ny && sk < g.nz && i > 0 && j > 0 && k > 0 && i < nx - 1 && j < ny - 1 && k < nz - 1)
                    {
                        int sn = g.Index(si, sj, sk);
                        o.shape[idx] = g.shape[sn]; o.dent[idx] = g.dent[sn]; carve = g.carve[sn];
                    }
                    else { o.shape[idx] = 1f; continue; }   // the edge of the box: outside, so it closes
                    Vector3 p = o.Pos(i, j, k);
                    float d = (p - c).magnitude;
                    // lumpy, not a ball (the noise only matters near the cut)
                    float lump = d < r * 0.7f ? r : d > r * 1.3f ? r * 0.5f : r * (0.75f + 0.5f * VoxelGrid.Noise(p * 45f + sd3));
                    o.carve[idx] = Mathf.Max(carve, d - lump);
                }
        return o;
    }

    Vector3 Home(Pieces s, int q)
    {
        var ch = s.chunks[s.chunkOf[q]];
        return ch.part != null && ch.part.t != null ? ch.part.t.TransformPoint(ch.centre) : Centre;
    }

    // ------------------------------------------------------------------ the cloud
    readonly Pieces cloudBits = new Pieces();
    int cloudStamp = -1;
    bool cloud; float cloudUntil, burstAt, reformAt = -1f; Vector3 cpos, cvel, dropFrom, spot;
    const int DropN = 48;
    Vector3[] dropOff; float[] dropSize, dropH; float[] pieceH;
    float stingT, stolen;
    Cooldown hiveCd;

    float Duration => A >= 3 ? float.PositiveInfinity : A >= 1 ? 4f : 2f;
    float CloudSpeed => A >= 2 ? 9f : 4.5f;
    const float CloudCeiling = 30f;   // metres above the arena floor
    static float Smooth(float x) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(x));

    protected override void Awake()
    {
        base.Awake();
        dropOff = new Vector3[DropN]; dropSize = new float[DropN]; dropH = new float[DropN];
        for (int i = 0; i < DropN; i++) { dropOff[i] = Random.insideUnitSphere * 0.75f + Vector3.up * 0.1f; dropSize[i] = Random.Range(0.01f, 0.024f); dropH[i] = Random.value; }
        if (!interceptorAdded) { HumanDamage.Interceptors.Add(BulletAtMinis); interceptorAdded = true; }
    }

    protected override void End()
    {
        RecallAll();
        if (cloud) { HiveOff(); Finish(); }
        if (minis != null) foreach (var m in minis) if (m != null && m.go != null) Destroy(m.go);
        minis = null;
    }

    protected override bool HasPunch => !cloud && OutCount == 0;

    // the cloud's chunks, cut fresh only when he has changed (a new wound, a lost or regrown limb)
    void CloudChunks()
    {
        int stamp = 17;
        var from = new List<BonePart>();
        foreach (var p in body.parts)
        {
            if (p == null) continue;
            stamp = stamp * 31 + (p.severed || p.gone ? 1 : p.grid != null ? p.grid.version + 2 : 0);
            if (p.severed || p.gone || p.grid == null || p.rends == null || p.rends.Length == 0 || p.rends[0] == null) continue;
            from.Add(p);
        }
        if (from.Count == 0) return;
        if (stamp == cloudStamp && cloudBits.Count > 0) return;
        cloudStamp = stamp;
        Cut(cloudBits, from, CloudMix, 0.6f);
        SurfaceBuilder.Run();
        pieceH = new float[cloudBits.Count];
    }

    void Burst()
    {
        RecallAll();
        CloudChunks();
        cloud = true; body.formless = true; cloudUntil = Time.time + Duration; burstAt = Time.time; reformAt = -1f;
        cpos = Centre; cvel = Velocity; stolen = 0f; dropFrom = Centre;
        for (int q = 0; q < cloudBits.Count; q++) cloudBits.start[q] = Home(cloudBits, q);
        Hide(true);
    }

    // put him back together: he's put (hidden) where he'll stand, everything spins up into a tornado there, then
    // each piece leaves it for its place on him, feet first, and each part of him shows as its pieces arrive
    readonly bool[] shown = new bool[32];
    void Reform()
    {
        if (reformAt >= 0f) return;
        HiveOff();
        reformAt = Time.time;
        Vector3 g0 = Ground(cpos);
        spot = g0;
        Teleport(new Vector3(cpos.x, g0.y + 1.0f * body.Size, cpos.z));
        float S = 1.8f * body.Size;
        for (int q = 0; q < cloudBits.Count; q++) pieceH[q] = Mathf.Clamp01((Home(cloudBits, q).y - spot.y) / S);
        for (int i = 0; i < shown.Length; i++) shown[i] = false;
        PowerWave.Impact(spot, Vector3.up, 0.35f);   // a gust off the floor as it spins up
    }

    void Finish()
    {
        cloud = false; body.formless = false; reformAt = -1f;
        Hide(false);
        foreach (var p in body.parts) if (p != null) SetDissolve(p, 0f);
        PowerWave.Impact(spot, Vector3.up, 0.5f);
        // Rebuild I: lost limbs come back, whole
        if (BS >= 1)
            for (int i = 0; i < body.parts.Length; i++)
            {
                var p = body.parts[i];
                if (p != null && p.severed && !p.IsTorso && p.id != Bone.Head) body.RegrowWhole(p.id);
            }
        // Rebuild II: what the cloud took from people heals him
        if (BS >= 2 && stolen > 0f) foreach (var p in body.parts) if (!p.severed) health.Heal(p, stolen);
    }

    // during the build: each part materialises speck by speck as its pieces reach it, feet first
    readonly float[] revealAt = new float[32];
    void RevealParts(float t)
    {
        float S = 1.8f * body.Size;
        for (int i = 0; i < body.parts.Length && i < shown.Length; i++)
        {
            var p = body.parts[i];
            if (p == null || p.severed) continue;
            if (!shown[i])
            {
                float h = Mathf.Clamp01((p.t.position.y - spot.y) / S);
                if (t < SpinUp + BuildTime * h - 0.05f) continue;
                shown[i] = true; revealAt[i] = t;
                p.SetVisible(true);
            }
            SetDissolve(p, 1f - Smooth((t - revealAt[i]) / Materialise));
        }
    }

    // where a cloud piece is: bursting out, in the cloud, or in the tornado and on its way home
    Vector3 CloudPiece(int q, float tt, out float scale, out Quaternion rot)
    {
        float S = body.Size;
        Vector3 o = cloudBits.off[q] + new Vector3(Mathf.Sin(tt * 3f + q), Mathf.Sin(tt * 2.3f + q * 1.7f), Mathf.Cos(tt * 2.7f + q)) * 0.12f;
        Vector3 inCloud = cpos + o * S;
        scale = S;
        rot = Quaternion.Euler(q * 37f + tt * cloudBits.spin[q], q * 53f + tt * cloudBits.spin[q] * 0.4f, 0f);
        if (reformAt < 0f) return Vector3.Lerp(cloudBits.start[q], inCloud, Smooth((tt - burstAt) / BurstTime));
        float t = tt - reformAt, h = pieceH[q];
        Vector3 twister = Twister(q * 2.39996f, h, t);
        Vector3 at = Vector3.Lerp(inCloud, twister, Smooth(t / SpinUp));
        // its turn (its height): it whips out of the tornado onto its place, and sinks into him as he materialises
        float arrive = SpinUp + BuildTime * h, k = Smooth((t - (arrive - 0.2f)) / 0.2f);
        at = Vector3.Lerp(at, Home(cloudBits, q), k);
        if (k > 0f) rot = Quaternion.Slerp(rot, cloudBits.chunks[cloudBits.chunkOf[q]].part.t.rotation, k);
        scale = S * (1f - Smooth((t - arrive) / 0.15f));
        return at;
    }

    // a point in the tornado: pieces sweep in low and spiral up to their height; narrow at the floor, wide at the
    // top, spinning faster and faster, and pulling in tight round him as he's built
    Vector3 Twister(float phase, float h, float t)
    {
        float S = body.Size;
        float a = phase + 7f * t + 7f * t * t;
        float rise = Smooth(t / SpinUp - h * 0.4f);
        float tighten = 1f - 0.6f * Smooth((t - SpinUp) / BuildTime);
        float r = (0.18f + 0.55f * h * rise) * S * tighten * (1f + 0.18f * Mathf.Sin(t * 9f + phase * 3f));
        float y = (0.05f + h * 1.85f * rise) * S + Mathf.Sin(t * 11f + phase * 5f) * 0.04f * S;
        return spot + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
    }

    bool jumpQueued, punchQueued;

    protected override void Tick(float dt)
    {
        if (Tap(K.eKey) && !hiveOn) { if (cloud && reformAt < 0f) Reform(); else if (!cloud) Burst(); }
        if (cloud && !hiveOn && reformAt < 0f && Time.time > cloudUntil) Reform();
        if (cloud && reformAt >= 0f)
        {
            float t = Time.time - reformAt;
            RevealParts(t);
            if (t >= ReformTime) Finish();
        }

        // Split: a piece of an arm off as a swarm
        if (B >= 1 && !cloud && Tap(K.zKey)) Fire();

        // Hive: ten little copies of him, until X again (the cooldown starts when it ends)
        if (hiveOn && Tap(K.xKey)) { hiveCd.Use(20f); Reform(); }
        else if (Cap && hiveCd.Ok && !hiveOn && reformAt < 0f && Tap(K.xKey)) StartHive();
        if (hiveOn)
        {
            if (Tap(K.spaceKey)) jumpQueued = true;
            if (Tap(K.fKey)) punchQueued = true;
        }

        DrawCloud();
        DrawLimbs();
        if (hiveOn) DrawMinis();
    }

    protected override void Step(float dt)
    {
        if (!On) return;
        if (cloud && !hiveOn && reformAt < 0f)
        {
            // steer the cloud
            Vector3 want = motion.Wish * CloudSpeed;
            if (Hold(K.spaceKey)) want.y += CloudSpeed * 0.7f;
            if (Hold(K.leftCtrlKey) || Hold(K.cKey)) want.y -= CloudSpeed * 0.7f;
            // almost no friction: it speeds up toward where you steer (about half a second to full speed), and once you
            // let go it keeps gliding, slowing only gently (a 2 s push still has it drifting 5 s later)
            float accel = CloudSpeed * 1.8f, glide = 0.3f;
            Vector3 flat = new Vector3(cvel.x, 0f, cvel.z), wantFlat = new Vector3(want.x, 0f, want.z);
            flat = wantFlat.sqrMagnitude > 0.01f ? Vector3.MoveTowards(flat, wantFlat, accel * dt) : flat * Mathf.Exp(-glide * dt);
            float vy = Mathf.Abs(want.y) > 0.01f ? Mathf.MoveTowards(cvel.y, want.y, accel * dt) : cvel.y * Mathf.Exp(-glide * dt);
            cvel = new Vector3(flat.x, vy, flat.z);
            Vector3 next = cpos + cvel * dt;
            float floor = Ground(next).y + 0.3f;
            if (next.y < floor) { next.y = floor; cvel.y = Mathf.Max(0f, cvel.y); }
            if (next.y > floor + CloudCeiling) { next.y = floor + CloudCeiling; cvel.y = Mathf.Min(0f, cvel.y); }   // no higher than 30 m over the ground
            CollisionBubbles.Area(next, 0.2f); CollisionBubbles.Area(cpos, 0.2f);
            if (!Physics.CheckSphere(next, 0.2f, ~0, QueryTriggerInteraction.Ignore) || Physics.CheckSphere(cpos, 0.2f, ~0, QueryTriggerInteraction.Ignore)) cpos = next;
            else cvel = Vector3.zero;
            Teleport(cpos);   // his hidden body rides along with the cloud (so the camera follows it)
            // Sting
            stingT -= dt;
            if (AS >= 1 && stingT <= 0f) { stingT = 0.25f; Sting(cpos, 0.8f, AS >= 2 ? 1.2f : 0.5f); }
        }
        if (hiveOn) StepHive(dt);
        StepLimbs(dt);
    }

    HumanBody NearestPerson(Vector3 at, float r)
    {
        PowerFx.Near(at, r, body);
        HumanBody best = null; float bd = float.MaxValue;
        foreach (var hb in PowerFx.People)
        {
            var h = hb.GetComponent<HumanHealth>(); if (h != null && h.IsDead) continue;
            float d = (hb[Bone.Pelvis].t.position - at).sqrMagnitude; if (d < bd) { bd = d; best = hb; }
        }
        return best;
    }

    void Sting(Vector3 at, float r, float depth)
    {
        PowerFx.Near(at, r, body);
        foreach (var hb in PowerFx.People)
        {
            var p = PowerFx.Nearest(hb, at);
            if (p == null) continue;
            PowerFx.Damage(p, p.t.position + Random.insideUnitSphere * p.radius, (p.t.position - at).normalized, depth);
            stolen += 4f * depth;
        }
    }

    void DrawCloud()
    {
        if (!cloud || hiveOn || cloudBits.Count == 0 || !PowerFx.Visible(reformAt >= 0f ? spot : cpos, 2f * body.Size)) return;
        float tt = Time.time, S = body.Size;
        var bounds = new Bounds(cpos, Vector3.one * 200f);
        for (int c = 0; c < cloudBits.chunks.Count; c++)
        {
            var ch = cloudBits.chunks[c];
            int n = 0;
            for (int q = 0; q < cloudBits.Count && n < cm.Length; q++)
            {
                if (cloudBits.chunkOf[q] != c) continue;
                Vector3 at = CloudPiece(q, tt, out float sc, out Quaternion rot);
                if (sc <= 0f) continue;
                cm[n++] = Matrix4x4.TRS(at, rot, Vector3.one * sc) * Matrix4x4.Translate(-ch.centre);
            }
            if (n > 0) Graphics.RenderMeshInstanced(new RenderParams(chunkMat) { matProps = ch.mpb, worldBounds = bounds }, ch.mesh, 0, cm, n);
        }
        // his blood, floating among the pieces (and spun up in the tornado, then soaked back into him)
        int d = 0;
        for (int i = 0; i < DropN; i++)
        {
            Vector3 o = dropOff[i] + new Vector3(Mathf.Sin(tt * 1.7f + i * 2.1f), Mathf.Sin(tt * 1.3f + i), Mathf.Cos(tt * 1.9f + i * 1.3f)) * 0.12f;
            Vector3 at = cpos + o * S; float k = 1f;
            if (reformAt < 0f) at = Vector3.Lerp(dropFrom, at, Smooth((tt - burstAt) / BurstTime));
            else
            {
                float t = tt - reformAt;
                at = Vector3.Lerp(at, Twister(i * 1.7f, dropH[i], t), Smooth(t / SpinUp));
                float arrive = SpinUp + BuildTime * dropH[i];
                at = Vector3.Lerp(at, Centre, Smooth((t - (arrive - 0.2f)) / 0.2f));
                k = 1f - Smooth((t - arrive) / 0.1f);
                if (k <= 0f) continue;
            }
            float wob = 1f + 0.25f * Mathf.Sin(tt * 6f + i);
            dm[d++] = Matrix4x4.TRS(at, Quaternion.Euler(0f, i * 40f, 0f), new Vector3(wob, 1f / wob, wob) * dropSize[i] * S * k);
        }
        DrawDrops(d, bounds);
    }

    void DrawDrops(int d, Bounds bounds)
    {
        if (d <= 0) return;
        if (dropMat == null)
        {
            dropMat = new Material(HumanBody.SharedMaterial()) { name = "Swarm blood", enableInstancing = true };
            dropMat.SetFloat("_Decal", 1f);
        }
        dropMat.SetColor("_Tint", BloodFX.DropColour);   // his blood as it is now (Stronger turns it grey to black)
        Graphics.RenderMeshInstanced(new RenderParams(dropMat) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false, worldBounds = bounds }, BloodFX.DropMesh(), 0, dm, d);
    }

    // ------------------------------------------------------------------ Split: his arms, a piece at a time, as swarms
    // Z fires the next piece still on him: right hand, left hand, right forearm, left forearm, right upper arm, left
    // upper arm. The piece vanishes from him and becomes a swarm of chunks of itself (bigger piece, bigger cloud, harder
    // stings) that streams to where you aim, whirls round whoever is there stinging them, then streams back and builds
    // itself back onto him, spiralling in round the limb. A piece waits for the one it hangs from to be back first.
    static readonly Bone[] Slots = { Bone.HandR, Bone.HandL, Bone.LowerArmR, Bone.LowerArmL, Bone.UpperArmR, Bone.UpperArmL };
    const int Trail = 28;
    class Limb
    {
        public int slot, size; public BonePart part; public Pieces bits;
        public Vector3 pos, vel; public HumanBody target; public Vector3 targetAt;
        public float t, life, stingT, joinT = -1f, orbit; public bool back; public float[] along; public Vector3 ax; public float len;
        public readonly Vector3[] trail = new Vector3[Trail]; public int head;
        public int[] delay;
    }
    readonly Limb[] limbs = new Limb[6];
    readonly Pieces[] slotBits = new Pieces[6];   // each slot's chunks, re-cut each shot into the same meshes
    int OutCount { get { int n = 0; foreach (var l in limbs) if (l != null) n++; return n; } }
    int Ammo
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Slots.Length; i++) { var p = body[Slots[i]]; if (limbs[i] == null && p != null && !p.severed) n++; }
            return n;
        }
    }

    void Fire()
    {
        int slot = -1;
        for (int i = 0; i < Slots.Length; i++) { var p = body[Slots[i]]; if (limbs[i] == null && p != null && !p.severed && p.grid != null && !motion.HandBusy(p.side)) { slot = i; break; } }   // (not an arm holding a weapon)
        if (slot < 0) return;
        var part = body[Slots[slot]];
        var l = new Limb { slot = slot, size = slot / 2, part = part, life = B >= 2 ? 6f : 4f, bits = slotBits[slot] ?? (slotBits[slot] = new Pieces()) };
        Cut(l.bits, new List<BonePart> { part }, LimbMix[l.size], 0.22f + 0.12f * l.size);
        SurfaceBuilder.Run();
        l.delay = new int[l.bits.Count];
        for (int q = 0; q < l.bits.Count; q++) { l.bits.start[q] = Home(l.bits, q); l.delay[q] = Random.Range(0, 8 + 4 * l.size); }
        l.pos = part.t.position; l.vel = AimDir * 6f;
        for (int i = 0; i < Trail; i++) l.trail[i] = l.pos;
        l.target = AimBody(30f, out _);
        l.targetAt = AimPoint(30f);
        if (l.target == null && B >= 2) l.target = NearestPerson(l.targetAt, 6f);   // Split II: it finds someone near where you aimed
        if (part.col != null) part.col.enabled = false;   // it melts away into the swarm (StepLimbs), and can't be hit meanwhile
        limbs[slot] = l;
        for (int i = 0; i < 4 + 3 * l.size; i++) BloodFX.Drop(part.t.position + Random.insideUnitSphere * 0.03f, AimDir * 2f + Random.insideUnitSphere, Random.Range(0.006f, 0.012f));
    }

    // a lent piece of him: not seen, not hit
    static void Show(BonePart p, bool on)
    {
        if (p == null || p.severed) return;
        p.SetVisible(on);
        if (p.col != null) p.col.enabled = on;
    }

    void RecallAll()
    {
        for (int i = 0; i < limbs.Length; i++) if (limbs[i] != null) { Show(limbs[i].part, true); SetDissolve(limbs[i].part, 0f); limbs[i] = null; }
    }

    // the speck by speck dissolve the shader has (0 solid, 1 gone): a part melting into a swarm, or building back up
    static void SetDissolve(BonePart p, float v)
    {
        if (p == null || p.block == null || p.severed) return;
        p.block.SetFloat("_Dissolve", v);
        p.SetBlock(p.block);
    }

    void StepLimbs(float dt)
    {
        for (int i = 0; i < limbs.Length; i++)
        {
            var l = limbs[i];
            if (l == null) continue;
            if (l.part == null || l.part.severed) { limbs[i] = null; continue; }   // lost while it was away: nothing to come back to
            float before = l.t;
            l.t += dt;
            float size = 1f + 0.5f * l.size;
            Vector3 home = l.part.t.position;
            // just fired: the piece melts away off him as its chunks burst out
            if (before < DissolveOut) { if (l.t >= DissolveOut) { Show(l.part, false); SetDissolve(l.part, 0f); } else SetDissolve(l.part, l.t / DissolveOut); }
            if (l.joinT >= 0f)
            {
                // back: it builds up on him again, speck by speck, as its chunks wrap round and sink in
                float j0 = l.joinT;
                l.joinT += dt;
                l.ax = AxisOf(l, out l.len);
                l.pos = home;
                if (j0 < 0.1f && l.joinT >= 0.1f) { l.part.SetVisible(true); SetDissolve(l.part, 1f); }
                if (l.joinT >= 0.1f) SetDissolve(l.part, 1f - Smooth((l.joinT - 0.1f) / (JoinTime - 0.15f)));
                if (l.joinT >= JoinTime) { SetDissolve(l.part, 0f); Show(l.part, true); limbs[i] = null; continue; }
            }
            else if (!l.back)
            {
                // out: stream to the target, then whirl round them stinging
                Vector3 aim = l.target != null ? l.target[Bone.Chest].t.position : l.targetAt;
                float dist = (aim - l.pos).magnitude;
                if (dist < 1.2f)
                {
                    l.orbit += dt * (7f - l.size);
                    aim += new Vector3(Mathf.Cos(l.orbit), Mathf.Sin(l.orbit * 1.3f) * 0.3f, Mathf.Sin(l.orbit)) * 0.45f * size;
                    l.stingT -= dt;
                    if (l.stingT <= 0f) { l.stingT = 0.3f; Sting(l.pos, 0.6f + 0.3f * l.size, (B >= 3 ? 2f : 1f) * (0.4f + 0.25f * l.size)); }
                }
                Steer(l, aim, 16f - 2f * l.size, 45f, dt);
                if (l.t > l.life) l.back = true;
            }
            else
            {
                // back: stream home along a curve; wait close by if what it hangs from isn't back yet
                Steer(l, home, 18f, 55f, dt);
                int parentSlot = System.Array.IndexOf(Slots, l.part.parent != null ? l.part.parent.id : Bone.Pelvis);
                bool parentOut = parentSlot >= 0 && limbs[parentSlot] != null;
                if ((l.pos - home).magnitude < 0.5f * size && !parentOut)
                {
                    for (int q = 0; q < l.bits.Count; q++) l.bits.start[q] = PieceAt(l, q, Time.time, out _);
                    // how far along the limb each piece's place is (from the joint end), so they go on in order
                    Vector3 ax = AxisOf(l, out float len); l.ax = ax; l.len = len;
                    if (l.along == null || l.along.Length < l.bits.Count) l.along = new float[l.bits.Count];
                    for (int q = 0; q < l.bits.Count; q++) l.along[q] = Mathf.Clamp01(Vector3.Dot(Home(l.bits, q) - home, ax) / Mathf.Max(1e-4f, len));
                    l.joinT = 0f;
                }
            }
            l.head = (l.head + 1) % Trail;
            l.trail[l.head] = l.pos;
        }
    }

    // fly like something alive: turn toward where it's going, quick but not instant
    static void Steer(Limb l, Vector3 to, float speed, float accel, float dt)
    {
        Vector3 want = Vector3.ClampMagnitude((to - l.pos) * 4f, speed);
        l.vel = Vector3.MoveTowards(l.vel, want, accel * dt);
        l.pos += l.vel * dt;
    }

    // which way a limb runs (from its joint) and how long it is, from where its chunks sit
    Vector3 AxisOf(Limb l, out float len)
    {
        Vector3 j = l.part.t.position, far = j; float best = 0f;
        for (int q = 0; q < l.bits.Count; q++) { Vector3 h = Home(l.bits, q); float d = (h - j).sqrMagnitude; if (d > best) { best = d; far = h; } }
        len = Mathf.Sqrt(best);
        return len > 1e-4f ? (far - j) / len : -l.part.t.up;
    }

    // a piece of a sent swarm, and how big it's drawn: following the swarm's path a little behind (so it streams like a
    // ribbon), tumbling round it. Coming home: it wraps round the limb in a tightening spiral, and the pieces go on in
    // order from the joint to the tip, each sinking in where it belongs.
    Vector3 PieceAt(Limb l, int q, float tt, out float scale)
    {
        float size = 1f + 0.5f * l.size, big = Big(l.size);
        if (l.joinT >= 0f)
        {
            float t = l.joinT, arrive = 0.15f + 0.35f * l.along[q];
            Vector3 home = Home(l.bits, q), j = l.part.t.position;
            Vector3 ax = l.ax; float len = l.len;
            Vector3 side = Vector3.Cross(ax, Vector3.up); if (side.sqrMagnitude < 1e-4f) side = Vector3.right; side.Normalize();
            float tight = Smooth(t / arrive);
            float a = q * 2.4f + t * 24f;
            Vector3 coil = j + ax * len * l.along[q] + (Quaternion.AngleAxis(a * Mathf.Rad2Deg, ax) * side) * (0.12f + 0.05f * size) * (1f - tight) * body.Size;
            Vector3 at = Vector3.Lerp(l.bits.start[q], coil, Smooth(t / 0.15f));
            at = Vector3.Lerp(at, home, Smooth((t - (arrive - 0.12f)) / 0.12f));
            scale = Mathf.Lerp(big, 1f, Smooth(t / arrive)) * (1f - Smooth((t - arrive) / 0.1f));
            return at;
        }
        Vector3 onPath = l.trail[(l.head - l.delay[q] + Trail * 4) % Trail];
        Vector3 o = l.bits.off[q];
        o = Quaternion.Euler(0f, tt * 140f + q * 23f, 0f) * o;
        Vector3 inSwarm = onPath + o * body.Size;
        float launch = Smooth(l.t / 0.25f);
        scale = Mathf.Lerp(1f, big, launch);
        return Vector3.Lerp(l.bits.start[q], inSwarm, launch);
    }

    void DrawLimbs()
    {
        if (OutCount == 0) return;
        float tt = Time.time;
        int d = 0;
        foreach (var l in limbs)
        {
            if (l == null || !PowerFx.Visible(l.pos, 1f)) continue;
            var bounds = new Bounds(l.pos, Vector3.one * 100f);
            for (int c = 0; c < l.bits.chunks.Count; c++)
            {
                var ch = l.bits.chunks[c];
                int n = 0;
                for (int q = 0; q < l.bits.Count && n < cm.Length; q++)
                {
                    if (l.bits.chunkOf[q] != c) continue;
                    var rot = Quaternion.Euler(q * 41f + tt * l.bits.spin[q], q * 29f, 0f);
                    if (l.joinT >= 0f) rot = Quaternion.Slerp(rot, l.part.t.rotation, Smooth(l.joinT / (0.15f + 0.35f * l.along[q])));
                    Vector3 at = PieceAt(l, q, tt, out float sc);
                    if (sc <= 0.001f) continue;
                    cm[n++] = Matrix4x4.TRS(at, rot, Vector3.one * body.Size * sc) * Matrix4x4.Translate(-ch.centre);
                }
                if (n > 0) Graphics.RenderMeshInstanced(new RenderParams(chunkMat) { matProps = ch.mpb, worldBounds = bounds }, ch.mesh, 0, cm, n);
            }
            // a few drops of his blood in the stream
            if (l.joinT < 0f)
                for (int i = 0; i < 10 + 5 * l.size && d < dm.Length; i++)
                {
                    Vector3 at = l.trail[(l.head - (i * 2) % Trail + Trail * 4) % Trail] + Quaternion.Euler(0f, tt * 120f + i * 31f, 0f) * dropOff[i] * (0.3f + 0.12f * l.size);
                    dm[d++] = Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * dropSize[i] * 1.4f * body.Size);
                }
        }
        DrawDrops(d, new Bounds(Centre, Vector3.one * 200f));
    }

    // ------------------------------------------------------------------ Hive: ten tiny copies of him (until X again)
    // Each is one capsule with a rigidbody (no voxels, no gore, no ragdoll), drawn as a smooth faceted, faceless him.
    // You are the 10th. The others fight like little animals, each its own way, and pick their own targets (they
    // spread out over several people rather than all piling on one):
    //  Circler: circles its target, speeding up and slowing, and cuts in for a leaping punch when it sees a chance
    //  Charger: sprints straight in and throws punch after punch (up to three), then backs off to go again
    //  Zigzag:  comes at them in sharp zigs and zags and leaps in off a zag, from the side
    //  Hopper:  bounces about non-stop, and from further off drops on them from above, at the head
    //  Sneak:   goes wide round to their back, waits for its moment and hits them in the back of the head
    //  Tackler: low and fast at the legs, a short leap into the knees that knocks them off their feet
    //  Pouncer: hangs back about 5 m, still and watching, then one long flying leap at the head
    //  Feinter: darts in and crouches to strike, backs off, once or twice, then the real one
    //  Opportunist: keeps its distance until they're down, stumbling or already being hit by another, then piles in
    // It lasts until you press X again (or they're all gone); the 20 s cooldown starts then.
    // A punch is a crouch (you can see it coming), then a leap aimed at where the target will be, fist out. Each is a
    // man's punch. A bullet or a blast pops a mini into blood.
    const int Player = -1, MiniN = 10, Moods = 9;
    const float MH = 0.62f, MiniPunch = 1.6f;
    enum St { Move, Windup, Leap, Recover }
    class Mini
    {
        public GameObject go; public Rigidbody rb; public CapsuleCollider col;
        public int mood; public bool alive, grounded;
        public St st; public float stT, windFor, leapT;
        public HumanBody target; public HumanMotion targetMotion; public float think;
        public float nextStrike, zigT, zigSide, side, ang, phase, yaw, recoverFor;
        public int combo; public bool hitDone; public Vector3 strikeDir, lastVel, leapVel; public Bone aimAt;
        public float stuckT, losT; public bool los;          // getting around: how long it's been stuck, can it see its target
    }
    Mini[] minis;
    int you = -1;
    readonly MiniNav nav = new MiniNav();
    bool hiveOn;
    HumanBody focus; float focusUntil;   // who you went for: they all go for them too
    static bool interceptorAdded;
    static PowerSwarm hiveOwner;

    void StartHive()
    {
        if (!cloud) Burst();
        cloudUntil = float.PositiveInfinity;
        hiveOn = true; hiveOwner = this; jumpQueued = punchQueued = false;
        if (minis == null) MakeMinis();
        Vector3 c = Ground(cpos);
        Vector3 look = AimDir; float baseYaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
        for (int i = 0; i < MiniN; i++)
        {
            var m = minis[i];
            float a = (i / (float)MiniN) * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Vector3 at = Ground(c + dir * 0.6f) + Vector3.up * 0.05f;
            m.go.transform.position = at; m.rb.position = at;
            m.go.SetActive(true);
            m.rb.linearVelocity = dir * 2f + Vector3.up * 3f; m.lastVel = m.rb.linearVelocity;
            m.alive = true; m.mood = i < MiniN - 1 ? i : Player; m.st = St.Move; m.stT = 0f; m.combo = 0;
            m.target = null; m.targetMotion = null; m.think = Random.value * 0.3f;
            m.nextStrike = Time.time + Random.Range(1f, 3f); m.side = Random.value < 0.5f ? -1f : 1f; m.zigSide = m.side; m.zigT = 0f;
            m.phase = Random.value * 10f; m.yaw = i == MiniN - 1 ? baseYaw : Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg; m.ang = a;
        }
        for (int i = 0; i < MiniN; i++) for (int j = i + 1; j < MiniN; j++) Physics.IgnoreCollision(minis[i].col, minis[j].col);   // they weave past each other
        you = MiniN - 1;
        for (int i = 0; i < 14; i++) BloodFX.Drop(cpos + Random.insideUnitSphere * 0.2f, Random.insideUnitSphere * 2.5f + Vector3.up * 1.5f, Random.Range(0.01f, 0.02f));
    }

    // the minis go back into the cloud (he reforms from where you were)
    void HiveOff()
    {
        if (!hiveOn) return;
        hiveOn = false;
        if (you >= 0 && minis[you].alive) cpos = minis[you].rb.position + Vector3.up * 0.5f;
        foreach (var m in minis) { m.alive = false; m.go.SetActive(false); }
        you = -1;
    }

    void MakeMinis()
    {
        minis = new Mini[MiniN];
        for (int i = 0; i < MiniN; i++)
        {
            var go = new GameObject("Hive mini " + (i + 1));
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 8f; rb.constraints = RigidbodyConstraints.FreezeRotation; rb.interpolation = RigidbodyInterpolation.Interpolate;
            var col = go.AddComponent<CapsuleCollider>();
            col.radius = 0.11f; col.height = MH; col.center = Vector3.up * MH * 0.5f;
            var m = new Mini { go = go, rb = rb, col = col };
            int idx = i;
            go.AddComponent<SwarmMiniHit>().hit = c => MiniBumped(idx, c);
            go.SetActive(false);
            minis[i] = m;
        }
    }

    void MiniBumped(int i, Collision c)
    {
        var m = minis != null ? minis[i] : null;
        if (!hiveOn || m == null || !m.alive || c.collider.GetComponent<SwarmMiniHit>() != null) return;
        if (c.impulse.magnitude / m.rb.mass > 7f) Pop(i);
    }

    // hit too hard: it bursts into blood
    void Pop(int i)
    {
        var m = minis[i];
        if (!m.alive) return;
        m.alive = false;
        Vector3 at = m.rb.position + Vector3.up * MH * 0.5f;
        m.go.SetActive(false);
        for (int k = 0; k < 16; k++) BloodFX.Drop(at + Random.insideUnitSphere * 0.1f, Random.insideUnitSphere * 3f + Vector3.up * 2f, Random.Range(0.012f, 0.025f));
        BloodFX.Splat(Ground(at), Vector3.up, 0.08f);
        if (i == you)
        {
            // you were that one: you carry on as the nearest one left
            int best = -1; float bd = float.MaxValue;
            for (int k = 0; k < MiniN; k++)
                if (minis[k].alive) { float d = (minis[k].rb.position - m.rb.position).sqrMagnitude; if (d < bd) { bd = d; best = k; } }
            if (best < 0) { cpos = at; hiveCd.Use(20f); Reform(); return; }   // all of them gone: it ends
            you = best; minis[best].mood = Player; minis[best].st = St.Move;
        }
    }

    // bullets hit the minis (they're not part of anyone, so a bullet would pass through them otherwise)
    static bool BulletAtMinis(Vector3 o, Vector3 d, float energy)
    {
        var s = hiveOwner;
        if (s == null || !s.hiveOn || s.minis == null) return false;
        return s.ShotAt(o, d.normalized);
    }

    bool ShotAt(Vector3 o, Vector3 d)
    {
        int best = -1; float bt = float.MaxValue;
        for (int i = 0; i < MiniN; i++)
        {
            var m = minis[i];
            if (!m.alive) continue;
            for (int h = 0; h < 3; h++)
            {
                Vector3 c = m.rb.position + Vector3.up * (0.14f + h * 0.17f) - o;
                float t = Vector3.Dot(c, d);
                if (t < 0f || t > 200f) continue;
                if ((c - d * t).sqrMagnitude < 0.12f * 0.12f && t < bt) { bt = t; best = i; }
            }
        }
        if (best < 0) return false;
        // a wall or a person in front of it takes the bullet instead
        CollisionBubbles.Ray(o, d, bt);
        if (Physics.Raycast(o, d, out var hit, bt, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponent<SwarmMiniHit>() == null && hit.distance < bt - 0.2f) return false;
        Pop(best);
        return true;
    }

    // who to go for: near, not already crowded by the others, and it sticks with the one it has
    void PickTarget(Mini m)
    {
        Vector3 pos = m.rb.position;
        // you went for someone: everyone goes for them
        if (focus != null && Time.time < focusUntil)
        {
            var fh = focus.GetComponent<HumanHealth>();
            if (fh == null || !fh.IsDead) { if (m.target != focus) { m.target = focus; m.targetMotion = focus.GetComponent<HumanMotion>(); } return; }
            focus = null;
        }
        PowerFx.Near(pos, 25f, body);
        HumanBody best = null; float bs = float.MaxValue;
        foreach (var hb in PowerFx.People)
        {
            var h = hb.GetComponent<HumanHealth>(); if (h != null && h.IsDead) continue;
            float score = (hb[Bone.Pelvis].t.position - pos).magnitude;
            foreach (var o in minis) if (o != m && o.alive && o.mood != Player && o.target == hb) score += 2.5f;
            if (hb == m.target) score -= 1.5f;
            if (score < bs) { bs = score; best = hb; }
        }
        if (best != m.target) { m.target = best; m.targetMotion = best != null ? best.GetComponent<HumanMotion>() : null; }
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    // the velocity that carries a point from a to b in time T, falling as it goes
    static Vector3 Ballistic(Vector3 a, Vector3 b, float T) => (b - a - 0.5f * Physics.gravity * T * T) / T;

    void StartWindup(Mini m, float time, Bone aimAt)
    {
        m.st = St.Windup; m.stT = 0f; m.windFor = time; m.aimAt = aimAt; m.hitDone = false;
    }

    void Leap(Mini m, float T)
    {
        Vector3 from = m.rb.position + Vector3.up * MH * 0.6f;
        Vector3 v;
        if (m.target != null && m.target[m.aimAt] != null && !m.target[m.aimAt].severed)
        {
            // aimed at where they'll be by then
            var tp = m.target[m.aimAt].t.position;
            var pr = m.target[Bone.Pelvis].rb;
            if (pr != null) tp += Flat(pr.linearVelocity) * T;
            v = Vector3.ClampMagnitude(Ballistic(from, tp, T), 10f);
        }
        else
        {
            Vector3 f = Quaternion.Euler(0f, m.yaw, 0f) * Vector3.forward;
            v = f * 5.5f + Vector3.up * 3f;
        }
        m.st = St.Leap; m.stT = 0f; m.leapVel = v; m.strikeDir = Flat(v).sqrMagnitude > 0.01f ? Flat(v).normalized : Quaternion.Euler(0f, m.yaw, 0f) * Vector3.forward;
        m.rb.linearVelocity = v;
    }

    void Focus(HumanBody who) { if (who == null || who == body) return; focus = who; focusUntil = Time.time + 10f; }

    // can it see that point (nothing solid in between at its height)? Checked a few times a second.
    bool Sees(Mini m, Vector3 at, float dt)
    {
        m.losT -= dt;
        if (m.losT > 0f) return m.los;
        m.losT = 0.15f;
        Vector3 from = m.rb.position + Vector3.up * 0.35f; at.y = Mathf.Max(at.y - 0.6f, from.y);
        m.los = !nav.Solid(from, at);
        return m.los;
    }

    void StepHive(float dt)
    {
        if (you >= 0 && minis[you].alive) nav.Follow(minis[you].rb.position);
        nav.Build(260);   // a bit of the map each step (a full pass every couple of seconds: walls that get broken open up)
        var me = you >= 0 ? minis[you] : null;
        for (int i = 0; i < MiniN; i++)
        {
            var m = minis[i];
            if (!m.alive) continue;
            Vector3 pos = m.rb.position, v = m.rb.linearVelocity;
            // something shoved it far harder than it moves itself (a blast): pop
            if ((v - m.lastVel).magnitude > 9f && m.st != St.Leap) { Pop(i); continue; }
            m.grounded = Physics.Raycast(pos + Vector3.up * 0.06f, Vector3.down, 0.12f, ~0, QueryTriggerInteraction.Ignore);
            m.stT += dt;

            Vector3 want = Vector3.zero; bool jump = false;
            Vector3 face = Flat(v);
            bool player = m.mood == Player;

            // who and where
            Vector3 tp = Vector3.zero, dir = Vector3.forward; float dist = 99f;
            if (!player)
            {
                m.think -= dt;
                if (m.think <= 0f || m.target == null) { m.think = 0.6f; PickTarget(m); }
            }
            if (m.target != null)
            {
                tp = m.target[Bone.Chest].t.position;
                Vector3 to = Flat(tp - pos); dist = to.magnitude;
                dir = dist > 1e-3f ? to / dist : Vector3.forward;
                // a wall between them: it goes the way round instead (and doesn't strike until it can see them)
                if (!player && !Sees(m, tp, dt) && nav.Route(pos, tp, m.target, out Vector3 rd, out float rdist)) { dir = rd; dist = Mathf.Max(dist, rdist); }
            }

            switch (m.st)
            {
                case St.Move:
                    if (player) want = PlayerMove(m, ref jump);
                    else if (m.target != null) { want = Personality(m, me, pos, tp, dir, dist, ref jump); face = dir; }
                    else if (me != null)
                    {
                        // nobody to fight: stay round you
                        float a = m.mood / (float)Moods * Mathf.PI * 2f + Time.time * 0.4f;
                        Vector3 spot = me.rb.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 1.2f;
                        Vector3 go = Flat(spot - pos);
                        if (go.magnitude > 2f && !Sees(m, me.rb.position + Vector3.up * 0.3f, dt) && nav.Route(pos, me.rb.position, me, out Vector3 rd, out _)) go = rd * 3f;
                        want = Vector3.ClampMagnitude(go * 2f, 4f);
                        if (m.mood == 3 && m.grounded) jump = true;
                    }
                    if (player && want.sqrMagnitude > 0.01f) face = want;
                    break;
                case St.Windup:
                    // crouched, turning to face them, coiled: then the leap
                    if (m.target != null && !player) face = dir; else face = m.strikeDir;
                    want = Vector3.zero;
                    // a feint (Feinter): the crouch, then it backs off instead (the last one is real)
                    if (m.mood == 7 && m.stT >= m.windFor && m.combo > 0) { m.combo--; m.st = St.Recover; m.stT = 0f; m.recoverFor = 0.25f; m.side = -m.side; break; }
                    if (m.stT >= m.windFor) Leap(m, m.mood == 3 ? 0.5f : m.mood == 6 ? Mathf.Clamp(dist / 9f, 0.4f, 0.65f) : m.mood == 5 ? Mathf.Clamp(dist / 9f, 0.15f, 0.3f) : Mathf.Clamp(dist / 7f, 0.2f, 0.42f));
                    break;
                case St.Leap:
                    face = m.strikeDir;
                    if (!m.hitDone && m.stT > 0.03f && MiniHit(m))
                    {
                        m.rb.linearVelocity = -m.strikeDir * 2.2f + Vector3.up * 2.4f;   // bounces off what it hit
                        v = m.rb.linearVelocity;
                    }
                    if ((m.stT > 0.15f && m.grounded) || m.stT > 1.4f)
                    {
                        // landed: a combo (Charger), or back off and go again
                        if (m.mood == 1 && m.hitDone && m.combo < 2 && m.target != null && dist < 2f) { m.combo++; StartWindup(m, 0.08f, Bone.Chest); }
                        else
                        {
                            m.combo = 0; m.st = St.Recover; m.stT = 0f;
                            m.recoverFor = player ? 0.1f : m.mood switch { 0 => 0.5f, 1 => 0.7f, 2 => 0.35f, 3 => 0.15f, 5 => 0.8f, 6 => 1.2f, 7 => 0.4f, 8 => 0.3f, _ => 0.6f };
                            m.side = Random.value < 0.5f ? -1f : 1f;
                        }
                    }
                    break;
                case St.Recover:
                    if (!player && m.target != null)
                    {
                        // out of reach again, its own way
                        Vector3 across = Vector3.Cross(Vector3.up, dir) * m.side;
                        want = m.mood switch { 0 => (-dir + across).normalized * 4f, 2 => across * 5f, 4 => (-dir + across * 1.5f).normalized * 4.5f, 3 => -dir * 3f,
                                               5 => (-dir * 0.5f + across).normalized * 5f, 6 => -dir * 6f, 7 => (-dir + across * 0.6f).normalized * 5f, 8 => across * 3f, _ => -dir * 4f };
                        if (m.mood == 3 && m.grounded) jump = true;
                        face = dir;
                    }
                    else if (player) want = PlayerMove(m, ref jump);
                    if (m.stT >= m.recoverFor) { m.st = St.Move; m.stT = 0f; m.nextStrike = Time.time + Random.Range(1.2f, 3.5f); }
                    break;
            }

            // spread out: they keep a little room between them
            if (m.st == St.Move || m.st == St.Recover)
                foreach (var o in minis)
                {
                    if (o == m || !o.alive) continue;
                    Vector3 away = Flat(pos - o.rb.position); float d = away.magnitude;
                    if (d < 0.55f && d > 1e-3f) want += away / d * (0.55f - d) * 10f;
                }
            // stuck (in a crater, on a lip, wedged on something): a big hop out the way it wants to go
            if (m.st == St.Move && m.grounded && want.sqrMagnitude > 2f && Flat(v).magnitude < 0.5f) m.stuckT += dt; else m.stuckT = 0f;
            if (m.stuckT > 0.3f) { m.stuckT = 0f; v = Flat(want).normalized * 3f + Vector3.up * 5.2f; m.rb.linearVelocity = v; m.lastVel = v; continue; }
            // something low in the way: hop it
            if (m.grounded && m.st == St.Move && want.sqrMagnitude > 1f
                && Physics.Raycast(pos + Vector3.up * 0.12f, want.normalized, out var block, 0.35f, ~0, QueryTriggerInteraction.Ignore)
                && block.collider.GetComponent<SwarmMiniHit>() == null && HumanBody.BodyOf(block.collider) == null) jump = true;

            if (m.st != St.Leap)
            {
                Vector3 flat = Flat(v);
                float grip = m.st == St.Windup ? 20f : m.grounded ? 12f : 3f;
                flat = Vector3.Lerp(flat, Flat(want), 1f - Mathf.Exp(-grip * dt));
                v.x = flat.x; v.z = flat.z;
                if (jump && m.grounded) v.y = m.mood == 3 ? 3.4f : 3.8f;
                m.rb.linearVelocity = v;
            }
            m.lastVel = m.rb.linearVelocity;
            if (face.sqrMagnitude > 0.01f) m.yaw = Mathf.MoveTowardsAngle(m.yaw, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg, 900f * dt);
            m.phase += Flat(m.rb.linearVelocity).magnitude * dt * 9f;
        }
        // his hidden body rides along with you (so the camera follows you), and he reforms where you are
        if (me != null && me.alive) { cpos = me.rb.position + Vector3.up * 0.5f; Teleport(me.rb.position); }
    }

    Vector3 PlayerMove(Mini m, ref bool jump)
    {
        if (jumpQueued) { jump = true; jumpQueued = false; }
        if (punchQueued && m.st == St.Move)
        {
            punchQueued = false;
            Vector3 aim = Flat(AimDir); aim = aim.sqrMagnitude > 1e-4f ? aim.normalized : Quaternion.Euler(0f, m.yaw, 0f) * Vector3.forward;
            m.strikeDir = aim; m.yaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
            // a little help aiming: someone close in front of you gets it
            m.target = null;
            var near = NearestPerson(m.rb.position, 3f);
            if (near != null)
            {
                Vector3 to = Flat(near[Bone.Chest].t.position - m.rb.position);
                if (to.sqrMagnitude > 1e-4f && Vector3.Angle(to, aim) < 55f) { m.target = near; m.strikeDir = to.normalized; Focus(near); }
            }
            StartWindup(m, 0.06f, Bone.Chest);
            return Vector3.zero;
        }
        punchQueued = false;
        return motion.Wish * 5f;
    }

    // each mini's way of fighting, while it's moving about (returns where it wants to go)
    Vector3 Personality(Mini m, Mini me, Vector3 pos, Vector3 tp, Vector3 dir, float dist, ref bool jump)
    {
        Vector3 across = Vector3.Cross(Vector3.up, dir);
        switch (m.mood)
        {
            case 0:   // Circler
            {
                float r = 2f + 0.5f * Mathf.Sin(Time.time * 0.8f + m.phase);
                float speed = 4f + 1.5f * Mathf.Sin(Time.time * 1.3f + m.phase);
                Vector3 tangent = across * m.side;
                Vector3 inward = dir * (dist - r) * 2.5f;
                if (Time.time >= m.nextStrike && dist < 2.8f) { StartWindup(m, 0.14f, Random.value < 0.5f ? Bone.Chest : Bone.Head); return Vector3.zero; }
                return Vector3.ClampMagnitude(tangent * speed + inward, 6f);
            }
            case 1:   // Charger
                if (dist < 1.7f) { StartWindup(m, 0.1f, Bone.Chest); return Vector3.zero; }
                return dir * 6.5f;
            case 2:   // Zigzag
            {
                m.zigT -= Time.fixedDeltaTime;
                if (m.zigT <= 0f) { m.zigT = Random.Range(0.3f, 0.55f); m.zigSide = -m.zigSide; }
                // leaps in right off a zag, from the side
                if (dist < 2.1f && m.zigT > 0.2f) { StartWindup(m, 0.1f, Bone.Chest); return Vector3.zero; }
                return dir * 3.5f + across * m.zigSide * 5f;
            }
            case 3:   // Hopper
                if (m.grounded) jump = true;
                if (dist < 3.2f && dist > 1f && m.grounded && Time.time >= m.nextStrike - 1f) { StartWindup(m, 0.08f, Bone.Head); return Vector3.zero; }
                return dir * (dist > 1.5f ? 4.5f : -2f);
            case 5:   // Tackler: low and fast at the legs, a leap into the knees that takes them off their feet
            {
                if (dist < 2.4f && Time.time >= m.nextStrike - 1.5f) { StartWindup(m, 0.1f, Random.value < 0.5f ? Bone.ShinL : Bone.ShinR); return Vector3.zero; }
                return dir * 6f + across * m.side * 1.5f;
            }
            case 6:   // Pouncer: hangs back at a distance, still and watching, then one long flying leap at the head
            {
                float keep = 5f;
                if (dist < 6f && dist > 3.5f && Time.time >= m.nextStrike) { StartWindup(m, 0.3f, Bone.Head); return Vector3.zero; }
                return dir * Mathf.Clamp((dist - keep) * 2f, -3f, 4f) + across * m.side * 0.8f;
            }
            case 7:   // Feinter: darts in and crouches as if to strike, backs off, again, then the real one
            {
                if (dist < 2.2f && Time.time >= m.nextStrike - 1f)
                {
                    if (m.combo == 0) m.combo = Random.Range(1, 3);   // one or two fakes first
                    StartWindup(m, 0.12f, Random.value < 0.5f ? Bone.Head : Bone.Chest);
                    return Vector3.zero;
                }
                return dir * 5f + across * m.side * 2f;
            }
            case 8:   // Opportunist: keeps its distance until someone's down, stumbling or already being hit, then piles in
            {
                bool open = m.targetMotion != null && (m.targetMotion.state != HumanMotion.State.Standing || m.targetMotion.Stumbling);
                if (!open) foreach (var o in minis) if (o != m && o.alive && o.target == m.target && (o.st == St.Leap || o.st == St.Windup)) open = true;
                if (open && dist < 2.5f) { StartWindup(m, 0.06f, m.targetMotion != null && m.targetMotion.state != HumanMotion.State.Standing ? Bone.Head : Bone.Chest); return Vector3.zero; }
                if (open) return dir * 6.5f;
                return dir * Mathf.Clamp((dist - 3f) * 2f, -3f, 3f) + across * m.side * 2.5f;
            }
            default:  // Sneak
            {
                // their back: the way they're facing, turned round
                float fy = m.targetMotion != null ? m.targetMotion.Facing : Mathf.Atan2(-dir.x, -dir.z) * Mathf.Rad2Deg;
                Vector3 fwd = Quaternion.Euler(0f, fy, 0f) * Vector3.forward;
                Vector3 behind = tp - fwd * 1.3f;
                Vector3 rel = Flat(pos - tp);
                bool atBack = Vector3.Dot(rel.normalized, -fwd) > 0.6f;
                if (atBack && dist < 2f && Time.time >= m.nextStrike - 1.5f) { StartWindup(m, 0.12f, Bone.Head); return Vector3.zero; }
                // go wide round the side, not past their front
                Vector3 go = Flat(behind - pos);
                if (Vector3.Dot(rel, fwd) > -0.2f) go += Vector3.Cross(Vector3.up, fwd) * Mathf.Sign(Vector3.Dot(rel, Vector3.Cross(Vector3.up, fwd)) + 0.01f) * 2.5f;
                return Vector3.ClampMagnitude(go * 3f, atBack ? 3f : 5f);
            }
        }
    }

    // the fist of a leaping mini: whoever (or whatever) it reaches gets a man's punch
    bool MiniHit(Mini m)
    {
        Vector3 fwd = Quaternion.Euler(0f, m.yaw, 0f) * Vector3.forward;
        Vector3 fist = m.rb.position + Vector3.up * MH * 0.62f + fwd * 0.2f;
        float reach = 0.12f + m.rb.linearVelocity.magnitude * Time.fixedDeltaTime;
        PowerFx.Near(fist, 0.4f + reach, body);
        foreach (var hb in PowerFx.People)
        {
            var part = PowerFx.Nearest(hb, fist);
            if (part == null) continue;
            if (Vector3.Distance(part.t.position, fist) - part.radius > reach) continue;
            Vector3 at = part.col != null ? part.col.ClosestPoint(fist) : part.t.position;
            Vector3 d = m.rb.linearVelocity.sqrMagnitude > 0.1f ? m.rb.linearVelocity.normalized : m.strikeDir;
            PowerFx.Hit(part, at, d, MiniPunch);
            if (m.mood == Player) Focus(hb);
            if (m.mood == 5) PowerFx.Knock(hb);   // the Tackler takes their legs out
            PowerWave.Impact(at, -d, 1f);
            m.hitDone = true;
            return true;
        }
        return false;
    }

    // ---- the minis' look: him, shrunk. Every part is his own shape (the same capsules and balls his body is built
    // from: the three pieces of his torso, the muscle swell on his arms and legs, no neck), made of a few big flat
    // panels instead of his full detail, faceless, in his skin tone. About 1,100 triangles a mini.
    const float MiniScale = MH / 1.8f;
    static readonly Bone[] Kinds = { Bone.Pelvis, Bone.Spine, Bone.Chest, Bone.Head, Bone.UpperArmR, Bone.LowerArmR, Bone.HandR, Bone.ThighR, Bone.ShinR, Bone.FootR };
    static Mesh[] kindMesh;
    Material miniMat; MaterialPropertyBlock miniMpb; static Texture3D blank;
    readonly Matrix4x4[][] kindM = new Matrix4x4[10][];
    readonly int[] kindN = new int[10];

    // where his joints are when he stands at rest (the same numbers HumanBody.Build uses: sprite pixels to metres)
    static float Yp(float px) => (px + 93.2f) * HumanBody.P;
    static Vector3 J(Bone b, int side)
    {
        float P = HumanBody.P, x = 17f * P * side, hx = 7.5f * P * side;
        switch (b)
        {
            case Bone.Pelvis: return new Vector3(0f, Yp(-16f), 0f);
            case Bone.Spine: return new Vector3(0f, Yp(-10f), 0f);
            case Bone.Chest: return new Vector3(0f, Yp(0f), 0f);
            case Bone.Head: return new Vector3(0f, Yp(17.2f), 0f);
            case Bone.UpperArmR: return new Vector3(x, Yp(10f), 0f);
            case Bone.LowerArmR: return new Vector3(x, Yp(-14f), 0f);
            case Bone.HandR: return new Vector3(x, Yp(-36f), 0f);
            case Bone.ThighR: return new Vector3(hx, Yp(-22f), 0f);
            case Bone.ShinR: return new Vector3(hx, Yp(-54f), 0f);
            default: return new Vector3(hx, Yp(-86f), 0f);   // foot
        }
    }

    static void MakeMiniMeshes()
    {
        kindMesh = new Mesh[Kinds.Length];
        for (int i = 0; i < Kinds.Length; i++)
        {
            var sh = new Shape();
            foreach (var pr in HumanBody.Shape(Kinds[i], out _, out _)) sh.Prim(pr, Kinds[i] == Bone.Head ? 8 : 7);
            kindMesh[i] = sh.Make("Mini " + Kinds[i]);
        }
    }

    void Put(int kind, Matrix4x4 m) { var a = kindM[kind] ?? (kindM[kind] = new Matrix4x4[MiniN * 2]); a[kindN[kind]++] = m; }
    static Matrix4x4 Joint(Matrix4x4 parent, Bone b, Bone parentBone, int side, Quaternion turn)
        => parent * Matrix4x4.TRS(J(b, side) - J(parentBone, side), turn, Vector3.one);

    void DrawMinis()
    {
        if (kindMesh == null) MakeMiniMeshes();
        if (miniMat == null) miniMat = new Material(HumanBody.SharedMaterial()) { name = "Hive minis", enableInstancing = true };
        if (blank == null) { blank = new Texture3D(1, 1, 1, TextureFormat.RGBA32, false); blank.SetPixel(0, 0, 0, Color.clear); blank.Apply(); }
        if (miniMpb == null)
        {
            miniMpb = new MaterialPropertyBlock();
            miniMpb.SetTexture("_Paint", blank); miniMpb.SetVector("_PaintMin", Vector4.zero); miniMpb.SetVector("_PaintSize", Vector4.one);
        }
        var cb = Chest.block;
        miniMpb.SetColor("_Skin", cb != null && cb.HasColor("_Skin") ? cb.GetColor("_Skin") : miniMat.GetColor("_Skin"));

        for (int k = 0; k < kindN.Length; k++) kindN[k] = 0;
        bool any = false;
        for (int i = 0; i < MiniN; i++)
        {
            var m = minis[i];
            if (!m.alive) continue;
            Vector3 pos = m.go.transform.position;
            if (!PowerFx.Visible(pos + Vector3.up * 0.3f, 0.5f)) continue;
            any = true;
            Vector3 vel = m.rb.linearVelocity;
            float move = Mathf.Clamp01(Flat(vel).magnitude / 4f);
            float s = Mathf.Sin(m.phase);
            // the pose: angles for thigh/knee and upper arm/elbow (left, right), how low he crouches, how far he leans
            float thL = -s * 38f * move, thR = s * 38f * move;
            float knL = Mathf.Max(0f, Mathf.Sin(m.phase + 1.2f)) * 60f * move + 6f, knR = Mathf.Max(0f, Mathf.Sin(m.phase + 1.2f + Mathf.PI)) * 60f * move + 6f;
            float uaL = s * 32f * move, uaR = -s * 32f * move, elL = -25f - 30f * move, elR = -25f - 30f * move;
            float crouch = 0f, lean = 12f * move;
            if (!m.grounded && m.st == St.Move) { thL = -45f; thR = -20f; knL = 85f; knR = 50f; uaL = uaR = -70f; elL = elR = -40f; }
            if (m.st == St.Windup)
            {
                float k = Smooth(m.stT / Mathf.Max(0.01f, m.windFor));
                crouch = 0.05f * k; lean = 25f * k;
                thL = thR = -55f * k; knL = knR = 95f * k;
                uaR = 45f * k; elR = -120f * k; uaL = -40f * k; elL = -70f * k;   // the fist drawn back
            }
            else if (m.st == St.Leap)
            {
                uaR = -95f; elR = 0f; uaL = 40f; elL = -60f;                     // the fist straight out
                thL = -50f; knL = 80f; thR = 25f; knR = 30f; lean = 20f;
            }
            else if (m.st == St.Recover) { uaL = uaR = -50f; elL = elR = -110f; lean = -6f; }   // guard up

            // his skeleton at rest, shrunk, posed joint by joint from the hips
            var root = Matrix4x4.TRS(pos + Vector3.down * crouch, Quaternion.Euler(0f, m.yaw, 0f), Vector3.one * MiniScale);
            var pelvis = root * Matrix4x4.TRS(J(Bone.Pelvis, 0), Quaternion.Euler(lean * 0.3f, 0f, 0f), Vector3.one);
            var spine = Joint(pelvis, Bone.Spine, Bone.Pelvis, 0, Quaternion.Euler(lean * 0.4f, 0f, 0f));
            var chest = Joint(spine, Bone.Chest, Bone.Spine, 0, Quaternion.Euler(lean * 0.3f, 0f, 0f));
            var head = Joint(chest, Bone.Head, Bone.Chest, 0, Quaternion.Euler(-lean * 0.6f, 0f, 0f));
            Put(0, pelvis); Put(1, spine); Put(2, chest); Put(3, head);
            for (int side = -1; side <= 1; side += 2)
            {
                bool r = side > 0;
                float ua = r ? uaR : uaL, el = r ? elR : elL, th = r ? thR : thL, kn = r ? knR : knL;
                var upper = Joint(chest, Bone.UpperArmR, Bone.Chest, side, Quaternion.Euler(ua, 0f, 5f * side));
                var lower = Joint(upper, Bone.LowerArmR, Bone.UpperArmR, side, Quaternion.Euler(el, 0f, 0f));
                var hand = Joint(lower, Bone.HandR, Bone.LowerArmR, side, Quaternion.identity);
                var thigh = Joint(pelvis, Bone.ThighR, Bone.Pelvis, side, Quaternion.Euler(th, 0f, 2f * side));
                var shin = Joint(thigh, Bone.ShinR, Bone.ThighR, side, Quaternion.Euler(kn, 0f, 0f));
                var foot = Joint(shin, Bone.FootR, Bone.ShinR, side, Quaternion.Euler(-(th + kn) * 0.8f, 0f, 0f));   // the foot stays about flat
                Put(4, upper); Put(5, lower); Put(6, hand);   // (his shapes are the same both sides)
                Put(7, thigh); Put(8, shin); Put(9, foot);
            }
        }
        if (!any) return;
        var rp = new RenderParams(miniMat) { matProps = miniMpb, worldBounds = new Bounds(cpos, Vector3.one * 200f) };
        for (int k = 0; k < Kinds.Length; k++) if (kindN[k] > 0) Graphics.RenderMeshInstanced(rp, kindMesh[k], 0, kindM[k], kindN[k]);
    }

    // rings of big flat panels round each of his shapes, all skin
    class Shape
    {
        readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>(); readonly List<Color> C = new List<Color>(); readonly List<int> T = new List<int>();
        static readonly Color Skin = new Color(0f, 0f, 0f, 1f);

        // one of his body's shapes (a capsule with its muscle swell, wider across for the torso; or a ball)
        public void Prim(Prim p, int seg)
        {
            if (p.ball)
            {
                int rings = 6;
                var g = new Vector3[(rings + 1) * (seg + 1)];
                for (int i = 0; i <= rings; i++)
                    for (int j = 0; j <= seg; j++)
                    {
                        float th = Mathf.PI * i / rings, ph = Mathf.PI * 2f * j / seg;
                        g[i * (seg + 1) + j] = p.a + new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph)) * p.ra;
                    }
                Grid(g, rings, seg, q => p.a);
                return;
            }
            // rings along it: a rounded end, the body (with the swell if it has one), a rounded end
            Vector3 ab = p.b - p.a, d = ab.normalized;
            Vector3 e1 = Mathf.Abs(d.x) < 0.9f ? (Vector3.right - d * Vector3.Dot(Vector3.right, d)).normalized : Vector3.up;
            Vector3 e2 = Vector3.Cross(d, e1);
            var along = new List<float> { 0f }; if (p.mid > 0f) along.Add(p.midT); along.Add(1f);
            var ringC = new List<Vector3>(); var ringR = new List<float>();
            const int cap = 2;
            ringC.Add(p.a - d * p.ra); ringR.Add(0f);                                       // the tip
            for (int i = 1; i < cap; i++) { float th = Mathf.PI * 0.5f * i / cap; ringC.Add(p.a - d * p.ra * Mathf.Cos(th)); ringR.Add(p.ra * Mathf.Sin(th)); }
            foreach (float t in along) { ringC.Add(p.a + ab * t); ringR.Add(p.RadiusAt(t)); }
            for (int i = 1; i <= cap; i++) { float th = Mathf.PI * 0.5f * i / cap; ringC.Add(p.b + d * p.rb * Mathf.Sin(th)); ringR.Add(p.rb * Mathf.Cos(th)); }
            int rn = ringC.Count - 1;
            var gg = new Vector3[(rn + 1) * (seg + 1)];
            for (int i = 0; i <= rn; i++)
                for (int j = 0; j <= seg; j++)
                {
                    float ph = Mathf.PI * 2f * j / seg;
                    Vector3 o = (e1 * Mathf.Cos(ph) + e2 * Mathf.Sin(ph)) * ringR[i];
                    o.x *= p.wide; o.z *= p.flat;                       // the torso: wider across than front to back
                    gg[i * (seg + 1) + j] = ringC[i] + o;
                }
            Grid(gg, rn, seg, q => p.a + ab * Mathf.Clamp01(Vector3.Dot(q - p.a, ab) / ab.sqrMagnitude));
        }

        void Grid(Vector3[] g, int rings, int seg, System.Func<Vector3, Vector3> inside)
        {
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < seg; j++)
                {
                    Vector3 p0 = g[i * (seg + 1) + j], p1 = g[i * (seg + 1) + j + 1], p2 = g[(i + 1) * (seg + 1) + j + 1], p3 = g[(i + 1) * (seg + 1) + j];
                    Panel(p0, p1, p2, p3, inside((p0 + p1 + p2 + p3) * 0.25f));
                }
        }

        // one flat panel (both its triangles share one normal, so it reads as a flat face)
        void Panel(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 inside)
        {
            Vector3 n = Vector3.Cross(p2 - p0, p3 - p1);
            if (n.sqrMagnitude < 1e-14f) n = Vector3.Cross(p1 - p0, p2 - p0);
            if (n.sqrMagnitude < 1e-14f) return;
            n.Normalize();
            Vector3 mid = (p0 + p1 + p2 + p3) * 0.25f;
            bool flip = Vector3.Dot(n, mid - inside) < 0f;
            if (flip) n = -n;
            int k = V.Count;
            V.Add(p0); V.Add(p1); V.Add(p2); V.Add(p3);
            for (int q = 0; q < 4; q++) { N.Add(n); C.Add(Skin); }
            // (Unity's front faces: the winding whose cross product points out)
            if (!flip) { T.Add(k); T.Add(k + 1); T.Add(k + 2); T.Add(k); T.Add(k + 2); T.Add(k + 3); }
            else { T.Add(k); T.Add(k + 2); T.Add(k + 1); T.Add(k); T.Add(k + 3); T.Add(k + 2); }
        }

        public Mesh Make(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(V); m.SetNormals(N); m.SetColors(C); m.SetTriangles(T, 0);
            m.RecalculateBounds();
            return m;
        }
    }

    protected override string Hint()
    {
        if (hiveOn)
        {
            int left = 0; foreach (var m in minis) if (m.alive) left++;
            return "SWARM: HIVE (" + left + " left)   you: WASD, Space jump, F jump-punch   X back together";
        }
        if (cloud && reformAt >= 0f) return "SWARM: reforming...";
        string s = cloud ? "SWARM: cloud   WASD steer, Space up, Ctrl down   E reform" : "SWARM: E burst into a cloud";
        if (cloud && !float.IsInfinity(cloudUntil)) s += " (" + Mathf.Max(0f, cloudUntil - Time.time).ToString("0.0") + " s)";
        if (B >= 1) s += "   Z send a limb (" + Ammo + " left)";
        if (Cap) s += hiveCd.Ok ? "   X hive" : "   X in " + Mathf.CeilToInt(hiveCd.Left);
        return s;
    }
}

// tells Swarm when one of its Hive minis is hit
// A coarse map of the arena for Swarm's Hive minis to find their way round walls, pillars and cover: half-metre
// squares, each solid or open at a mini's height (only things that don't move count; people and each other
// they just go round up close). Built a slice at a time and kept up to date, so walls broken open open up the map.
// Going for someone, a mini can't see past a wall: it follows a map of how many squares every square is from them
// (filled out from where they stand, kept a short while per target), downhill, cutting straight to the furthest
// point along the way it can see.
public class MiniNav
{
    const float Cell = 0.5f; const int N = 88;
    Vector3 Origin = new Vector3(-22f, 0f, -22f);   // (the arena; in the open world it moves with you)
    readonly bool[] solid = new bool[N * N];
    int buildAt; bool built;
    static readonly Collider[] boxHits = new Collider[16];
    static readonly RaycastHit[] rayHits = new RaycastHit[16];
    class Field { public readonly int[] d = new int[N * N]; public float at = -99f; public int goal = -1; }
    readonly Dictionary<object, Field> fields = new Dictionary<object, Field>();
    readonly int[] queue = new int[N * N];

    static bool Fixed(Collider c) => !c.isTrigger && (c.attachedRigidbody == null || c.attachedRigidbody.isKinematic)
                                     && HumanBody.BodyOf(c) == null && c.GetComponent<SwarmMiniHit>() == null;
    int CellOf(Vector3 p) { int x = Mathf.Clamp(Mathf.FloorToInt((p.x - Origin.x) / Cell), 0, N - 1), z = Mathf.Clamp(Mathf.FloorToInt((p.z - Origin.z) / Cell), 0, N - 1); return x + z * N; }
    Vector3 Centre(int c) => Origin + new Vector3((c % N + 0.5f) * Cell, 0f, (c / N + 0.5f) * Cell);

    // the open world: the map is the 44 m round you, moved (and made again) when you've gone 10 m from its middle
    public void Follow(Vector3 at)
    {
        if (VoxelTerrain.Main == null) return;
        Vector3 mid = Origin + new Vector3(N * Cell * 0.5f, 0f, N * Cell * 0.5f);
        if (new Vector2(at.x - mid.x, at.z - mid.z).sqrMagnitude < 100f) return;
        Origin = new Vector3(Mathf.Round(at.x) - N * Cell * 0.5f, 0f, Mathf.Round(at.z) - N * Cell * 0.5f);
        buildAt = 0; built = false; fields.Clear();
    }

    public void Build(int count)
    {
        for (int k = 0; k < count; k++)
        {
            int c = buildAt;
            Vector3 at = Centre(c) + Vector3.up * 0.4f;
            if (VoxelTerrain.Main != null) at.y += VoxelTerrain.Main.Height(at);   // (on the hills: just above the ground there)
            CollisionBubbles.Area(at, 0.3f);
            int n = Physics.OverlapBoxNonAlloc(at, new Vector3(0.22f, 0.18f, 0.22f), boxHits, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            bool s = false;
            for (int i = 0; i < n && !s; i++) if (boxHits[i] != null && Fixed(boxHits[i])) s = true;
            solid[c] = s;
            buildAt++;
            if (buildAt >= N * N) { buildAt = 0; built = true; }
        }
    }

    // anything solid (that doesn't move) on the straight line between two points
    public bool Solid(Vector3 a, Vector3 b)
    {
        Vector3 d = b - a; float len = d.magnitude;
        if (len < 0.05f) return false;
        CollisionBubbles.Ray(a, d / len, len, 0.1f);
        int n = Physics.SphereCastNonAlloc(a, 0.1f, d / len, rayHits, len, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++) if (rayHits[i].collider != null && rayHits[i].distance > 0f && Fixed(rayHits[i].collider)) return true;
        return false;
    }

    // the way to go (flat, length 1) to get to goal round whatever is in the way, and how far it is that way
    public bool Route(Vector3 from, Vector3 goal, object key, out Vector3 dir, out float dist)
    {
        dir = Vector3.zero; dist = 0f;
        if (!built) return false;
        if (!fields.TryGetValue(key, out var f)) { if (fields.Count > 12) fields.Clear(); fields[key] = f = new Field(); }
        int g = CellOf(goal);
        if (Time.time - f.at > 0.4f || f.goal != g) Fill(f, g);
        int c = CellOf(from);
        if (f.d[c] < 0)
        {
            // standing in a solid square (pressed up to a wall): from the best open one next to it
            int best = -1;
            for (int k = 0; k < 8; k++) { int nb = Step(c, k); if (nb >= 0 && f.d[nb] >= 0 && (best < 0 || f.d[nb] < f.d[best])) best = nb; }
            if (best < 0) return false;
            c = best;
        }
        // downhill as far as it can see along the way (up to 8 squares), and head straight for that
        int at = c, look = c;
        for (int s = 0; s < 8; s++)
        {
            int next = -1;
            for (int k = 0; k < 8; k++)
            {
                int nb = Step(at, k);
                if (nb < 0 || f.d[nb] < 0 || f.d[nb] >= f.d[at]) continue;
                if (next < 0 || f.d[nb] < f.d[next]) next = nb;
            }
            if (next < 0) break;
            at = next;
            if (!Solid(from + Vector3.up * 0.35f, Centre(at) + Vector3.up * 0.35f)) look = at;
            else break;
        }
        if (look == c && c == CellOf(from))
        {
            // can't see even the next square: just the next one downhill
            for (int k = 0; k < 8; k++) { int nb = Step(c, k); if (nb >= 0 && f.d[nb] >= 0 && f.d[nb] < f.d[look]) look = nb; }
        }
        Vector3 to = Centre(look) - from; to.y = 0f;
        if (to.sqrMagnitude < 1e-4f) return false;
        dir = to.normalized; dist = f.d[c] * Cell;
        return true;
    }

    // the eight squares round one (-1 off the map); diagonals only where both sides are open, so it never cuts a corner
    int Step(int c, int k)
    {
        int x = c % N, z = c / N;
        int dx = k switch { 0 => 1, 1 => -1, 4 => 1, 5 => -1, 6 => 1, 7 => -1, _ => 0 };
        int dz = k switch { 2 => 1, 3 => -1, 4 => 1, 5 => 1, 6 => -1, 7 => -1, _ => 0 };
        int nx = x + dx, nz = z + dz;
        if (nx < 0 || nz < 0 || nx >= N || nz >= N) return -1;
        if (dx != 0 && dz != 0 && (solid[nx + z * N] || solid[x + nz * N])) return -1;
        return nx + nz * N;
    }

    // how many squares every open square is from the goal (-1 solid or cut off)
    void Fill(Field f, int goal)
    {
        f.at = Time.time; f.goal = goal;
        for (int i = 0; i < f.d.Length; i++) f.d[i] = -1;
        int head = 0, tail = 0;
        f.d[goal] = 0; queue[tail++] = goal;
        while (head < tail)
        {
            int c = queue[head++];
            for (int k = 0; k < 8; k++)
            {
                int nb = Step(c, k);
                if (nb < 0 || solid[nb] || f.d[nb] >= 0) continue;
                f.d[nb] = f.d[c] + 1; queue[tail++] = nb;
            }
        }
    }
}

public class SwarmMiniHit : MonoBehaviour
{
    public System.Action<Collision> hit;
    void OnCollisionEnter(Collision c) { hit?.Invoke(c); }
}
