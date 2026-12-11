// The bone that Bone Blades grows, modelled in code: blades, spurs, back spines, shoulder horns, Ossuary's long bones,
// and the armour plates (Plating) that sit on his body like the Armored Titan's: separate plates over the muscles,
// with gaps between them at the seams, the joints and the face. All of it bone white to light grey, never red.
// Drawn with his own material in bone mode (_BoneMat in HumanLowPoly.shader): matte with a soft sheen, porous, fine
// growth lines running along it, darker in the creases (vertex colour alpha = how open a spot is, 1 open, 0 a crease).
using System.Collections.Generic;
using UnityEngine;

public static class BoneShapes
{
    public static readonly Color White = new Color(0.93f, 0.91f, 0.86f), Grey = new Color(0.7f, 0.7f, 0.68f);

    static Mesh blade, bladeII, bladeIII, horn, process_, longBone, thinBone, dart;
    public static Mesh Blade(int level) => level >= 3 ? (bladeIII != null ? bladeIII : bladeIII = MakeBlade(3)) :
                                           level >= 2 ? (bladeII != null ? bladeII : bladeII = MakeBlade(2)) :
                                           (blade != null ? blade : blade = MakeBlade(0));
    public static Mesh Horn => horn != null ? horn : horn = MakeHorn();             // a curved, ringed spike (shoulders, elbow spurs)
    public static Mesh Process => process_ != null ? process_ : process_ = MakeProcess();   // a flat spine off the back
    public static Mesh LongBone => longBone != null ? longBone : longBone = MakeLongBone(0.022f, 0.034f, "Long bone");
    public static Mesh ThinBone => thinBone != null ? thinBone : thinBone = MakeLongBone(0.011f, 0.019f, "Thin bone");
    public static Mesh Dart => dart != null ? dart : dart = MakeDart();

    // ------------------------------------------------------------------ building tubes
    // Rings of points round +y, each ring ordered from +x round towards +z (that order makes the faces point out).
    public class Build
    {
        public readonly List<Vector3> V = new List<Vector3>(), F = new List<Vector3>();
        public readonly List<Color> C = new List<Color>();
        public readonly List<int> T = new List<int>();
        public int Add(Vector3 p, Color c, Vector3 fib) { V.Add(p); C.Add(c); F.Add(fib); return V.Count - 1; }
        public void Tube(int start, int rings, int around)
        {
            for (int r = 0; r < rings - 1; r++)
                for (int k = 0; k < around; k++)
                {
                    int a = start + r * around + k, b = start + r * around + (k + 1) % around, c = a + around, d = b + around;
                    T.Add(a); T.Add(c); T.Add(b); T.Add(b); T.Add(c); T.Add(d);
                }
        }
        // close the first ring with a flat cap facing back down the tube
        public void CapStart(int start, int around, Color col)
        {
            Vector3 mid = Vector3.zero; for (int k = 0; k < around; k++) mid += V[start + k]; mid /= around;
            int c = Add(mid, col, F[start]);
            for (int k = 0; k < around; k++) { T.Add(c); T.Add(start + k); T.Add(start + (k + 1) % around); }
        }
        public void CapEnd(int start, int around, Color col)
        {
            Vector3 mid = Vector3.zero; for (int k = 0; k < around; k++) mid += V[start + k]; mid /= around;
            int c = Add(mid, col, F[start]);
            for (int k = 0; k < around; k++) { T.Add(c); T.Add(start + (k + 1) % around); T.Add(start + k); }
        }
        public Mesh Finish(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(V); m.SetColors(C); m.SetUVs(1, F); m.SetTriangles(T, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }

    static float Hash(float x) { float s = Mathf.Sin(x * 127.1f) * 43758.5453f; return s - Mathf.Floor(s); }
    public static float SS(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
    static Color Tone(Color c, float ao) { c.a = Mathf.Clamp01(ao); return c; }

    // ------------------------------------------------------------------ the blade
    // 1 long (scaled to length when drawn). It comes out of the arm as a gnarled knuckle of bone (two knobs, like the end
    // of a femur), then runs on as a flattened bone: a thick rounded back with a raised crest down each flat, a shallow
    // groove (fuller) beside it, a thin sharp edge along the front with small natural chips, curving forward to a hooked
    // point. Blades II: broader and heavier. Blades III: a jagged bone-saw edge and a second crest.
    static Mesh MakeBlade(int level)
    {
        bool saw = level >= 3;
        float W = level >= 3 ? 0.048f : level >= 2 ? 0.042f : 0.034f, TH = level >= 3 ? 0.021f : level >= 2 ? 0.019f : 0.016f;
        int rings = saw ? 90 : 46;
        const int around = 12;
        var b = new Build();
        Color baseCol = level >= 3 ? Color.Lerp(White, Grey, 0.25f) : White;
        for (int r = 0; r < rings; r++)
        {
            float t = r / (float)(rings - 1);
            // the knuckle where it grows out: two knobs side by side, lumpy
            float knob = 0.75f * Mathf.Exp(-t * t / 0.003f) + 0.35f * Mathf.Exp(-(t - 0.06f) * (t - 0.06f) / 0.0012f);
            float w = W * Mathf.Pow(1f - t, 0.5f) * (0.85f + 0.3f * Mathf.Sin(Mathf.PI * Mathf.Min(t, 0.95f))) * (1f + knob * 0.6f);
            float th = TH * Mathf.Pow(1f - t, 0.65f) * (1f + knob);
            if (r == rings - 1) { w = 0f; th = 0f; }
            // the edge: little chips, or saw teeth leaning towards the tip
            float edge = 1f - 0.07f * Hash(r * 3.7f + level);
            if (saw && t > 0.1f && t < 0.88f) { float f = t * 26f - Mathf.Floor(t * 26f); edge = 1f + 0.42f * Mathf.Pow(f, 1.6f); }
            float crest = 1f + (t > 0.08f && t < 0.75f ? 0.28f * SS(0.08f, 0.2f, t) * (1f - SS(0.55f, 0.75f, t)) : 0f);
            float nod = t < 0.35f ? 1f + 0.14f * Mathf.Max(0f, Mathf.Sin(t * 70f)) : 1f;           // nodules on the back near the root
            Vector3 c = new Vector3(0.09f * t * t * t, t, 0f);                                       // the forward hook
            float lump = t < 0.14f ? 0.12f : 0f;
            Vector2[] ring = {
                new Vector2(1.0f * edge, 0f),                 // the edge
                new Vector2(0.72f, 0.26f),
                new Vector2(0.38f, 0.5f),                     // the fuller (a groove)
                new Vector2(0.06f, 0.86f * crest),            // the crest
                new Vector2(-0.34f, 0.92f * nod),
                new Vector2(-0.62f, 0.72f * nod),
                new Vector2(-0.76f, 0f),                      // the thick back
                new Vector2(-0.62f, -0.72f * nod),
                new Vector2(-0.34f, -0.92f * nod),
                new Vector2(0.06f, -0.86f * crest),
                new Vector2(0.38f, -0.5f),
                new Vector2(0.72f, -0.26f) };
            int start = b.V.Count;
            for (int k = 0; k < around; k++)
            {
                float jitter = 1f + lump * (Hash(r * 11.3f + k * 5.1f) - 0.5f) * 2f;
                Vector3 p = c + new Vector3(ring[k].x * w * jitter, 0f, ring[k].y * th * jitter);
                float ao = 1f;
                if (k == 2 || k == 10) ao = 0.72f;                                                   // the groove
                if (k == 0 || k == 1 || k == 11) ao = 1f;
                ao *= Mathf.Lerp(0.45f, 1f, SS(0f, 0.12f, t));                                       // dark where it meets the arm
                if (saw && k == 0) ao *= 0.85f + 0.15f * edge;
                Color col = Color.Lerp(Grey, baseCol, SS(0.02f, 0.3f, t)) * (k == 0 ? 1.05f : 1f);
                b.Add(p, Tone(col, ao), Vector3.up);
            }
        }
        b.Tube(0, rings, around);
        b.CapStart(0, around, Tone(Grey, 0.4f));
        return b.Finish(level >= 3 ? "Bone blade III" : level >= 2 ? "Bone blade II" : "Bone blade");
    }

    // a horn: round, curving back, with growth rings; 1 long
    static Mesh MakeHorn()
    {
        const int rings = 22, around = 9;
        var b = new Build();
        for (int r = 0; r < rings; r++)
        {
            float t = r / (float)(rings - 1);
            float ridge = t < 0.75f ? 0.09f * Mathf.Sin(t * 48f) : 0f;
            float rad = r == rings - 1 ? 0f : 0.16f * Mathf.Pow(1f - t, 0.8f) * (1f + ridge) * (1f + 0.35f * Mathf.Exp(-t * t / 0.006f));
            Vector3 c = new Vector3(0f, t, -0.28f * t * t);
            for (int k = 0; k < around; k++)
            {
                float a = k * Mathf.PI * 2f / around;
                float ao = (0.8f + 0.2f * Mathf.Clamp01(0.5f + ridge * 6f)) * Mathf.Lerp(0.5f, 1f, SS(0f, 0.12f, t));
                b.Add(c + new Vector3(Mathf.Cos(a) * rad, 0f, Mathf.Sin(a) * rad), Tone(Color.Lerp(Grey, White, SS(0f, 0.5f, t)), ao), Vector3.up);
            }
        }
        b.Tube(0, rings, around);
        b.CapStart(0, around, Tone(Grey, 0.4f));
        return b.Finish("Bone horn");
    }

    // a spine off the back like a vertebra's: thin side to side (x), long at the base front to back (z), sweeping back
    // to a point; a ridge down its leading edge. 1 tall.
    static Mesh MakeProcess()
    {
        const int rings = 16, around = 10;
        var b = new Build();
        for (int r = 0; r < rings; r++)
        {
            float t = r / (float)(rings - 1);
            float hx = r == rings - 1 ? 0f : 0.09f * Mathf.Pow(1f - t, 0.7f) * (1f + 0.5f * Mathf.Exp(-t * t / 0.01f));
            float hz = r == rings - 1 ? 0f : 0.34f * Mathf.Pow(1f - t, 1.15f);
            Vector3 c = new Vector3(0f, t, -0.32f * t * t);
            for (int k = 0; k < around; k++)
            {
                float a = k * Mathf.PI * 2f / around;
                float cx = Mathf.Cos(a), sz = Mathf.Sin(a);
                float lead = sz > 0.6f ? 1.15f : 1f;                                  // the leading edge sticks out a touch
                float ao = Mathf.Lerp(0.45f, 1f, SS(0f, 0.15f, t)) * (Mathf.Abs(cx) > 0.9f ? 0.92f : 1f);
                b.Add(c + new Vector3(cx * hx, 0f, sz * hz * lead), Tone(Color.Lerp(Grey, White, SS(0f, 0.45f, t)), ao), Vector3.up);
            }
        }
        b.Tube(0, rings, around);
        b.CapStart(0, around, Tone(Grey, 0.4f));
        return b.Finish("Bone spine");
    }

    // a long bone (Ossuary's arms): a shaft that's slightly twisted and flattened, flaring at each end into two knobs
    // (condyles). 1 long, radius in metres.
    static Mesh MakeLongBone(float shaft, float end, string name)
    {
        const int rings = 24, around = 10;
        var b = new Build();
        for (int r = 0; r < rings; r++)
        {
            float t = r / (float)(rings - 1);
            float flare = Mathf.Exp(-t * t / 0.008f) + Mathf.Exp(-(1f - t) * (1f - t) / 0.008f);
            float rad = Mathf.Lerp(shaft, end, flare);
            float twist = t * 0.6f;
            for (int k = 0; k < around; k++)
            {
                float a = k * Mathf.PI * 2f / around;
                float knobs = 1f + 0.22f * flare * Mathf.Cos(2f * (a - twist));           // two knobs at each end
                float flat = 1f - 0.12f * (1f - flare) * Mathf.Cos(2f * a + twist);         // the shaft isn't round
                float rr = rad * knobs * flat;
                float ao = 0.85f + 0.15f * (1f - flare) - (flare > 0.5f && Mathf.Cos(2f * (a - twist)) < -0.6f ? 0.25f : 0f);
                b.Add(new Vector3(Mathf.Cos(a) * rr, t, Mathf.Sin(a) * rr), Tone(Color.Lerp(White, Grey, 0.25f * flare), ao), Vector3.up);
            }
        }
        b.Tube(0, rings, around);
        b.CapStart(0, around, Tone(Grey, 0.6f));
        b.CapEnd((rings - 1) * around, around, Tone(Grey, 0.6f));
        return b.Finish(name);
    }

    // a spine dart in flight: a slim needle, 1 long
    static Mesh MakeDart()
    {
        const int rings = 8, around = 6;
        var b = new Build();
        for (int r = 0; r < rings; r++)
        {
            float t = r / (float)(rings - 1);
            float rad = r == rings - 1 ? 0f : 0.05f * Mathf.Pow(1f - t, 0.8f) * (1f + 0.4f * Mathf.Exp(-t * t / 0.02f));
            for (int k = 0; k < around; k++)
            {
                float a = k * Mathf.PI * 2f / around;
                b.Add(new Vector3(Mathf.Cos(a) * rad, t, Mathf.Sin(a) * rad), Tone(White, 0.9f), Vector3.up);
            }
        }
        b.Tube(0, rings, around);
        b.CapStart(0, around, Tone(Grey, 0.5f));
        return b.Finish("Bone dart");
    }

    // ------------------------------------------------------------------ drawing
    static Material shardMat;
    public static Material ShardMaterial()
    {
        if (shardMat != null) return shardMat;
        shardMat = new Material(HumanBody.SharedMaterial()) { name = "Bone shards", enableInstancing = true };
        shardMat.SetFloat("_BoneMat", 1f);
        return shardMat;
    }
    static MaterialPropertyBlock mpb;
    public static MaterialPropertyBlock Props
    {
        get
        {
            if (mpb == null) { mpb = new MaterialPropertyBlock(); mpb.SetFloat("_BoneMat", 1f); mpb.SetColor("_Base", Color.white); }
            return mpb;
        }
    }
    public static void Draw(Mesh m, Matrix4x4 at)
    {
        var rp = new RenderParams(HumanBody.SharedMaterial()) { matProps = Props, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true };
        Graphics.RenderMesh(rp, m, 0, at);
    }
    // a few chips of bone flying off (a plate or a blade breaking)
    public static void Shards(Vector3 at, Vector3 outward, int count, float size)
    {
        for (int i = 0; i < count; i++)
        {
            Vector3 v = (outward * Random.Range(1.5f, 3.5f) + Random.insideUnitSphere * 2f + Vector3.up * 1.2f);
            Vector3 s = new Vector3(Random.Range(0.6f, 1.4f), Random.Range(0.25f, 0.5f), Random.Range(0.6f, 1.2f)) * size;
            HumanDebris.Shard(at + Random.insideUnitSphere * size, v, s, Random.rotation, Color.Lerp(White, Grey, Random.value * 0.6f));
        }
    }
}

// ---------------------------------------------------------------------- the shape of one part of him
// Measured from his own mesh, so plates and spines sit right on him: an axis through the part, and how far out his
// surface is at every height along it (t, 0 to 1) and every angle round it (degrees: 0 his front, 90 his right).
public class BoneFrame
{
    public Vector3 O, U, F, X; public float lo, hi;
    const int NT = 24, NA = 36;
    readonly float[] r = new float[NT * NA];

    public static BoneFrame For(BonePart p)
    {
        const float P = HumanBody.P;
        var f = new BoneFrame { O = Vector3.zero, F = Vector3.forward, X = Vector3.right };
        switch (p.id)
        {
            case Bone.Pelvis: f.U = Vector3.up; f.lo = -13f * P; f.hi = 6f * P; break;
            case Bone.Spine: f.U = Vector3.up; f.lo = 0f; f.hi = 10f * P; break;
            case Bone.Chest: f.U = Vector3.up; f.lo = 0f; f.hi = 19.5f * P; break;
            case Bone.Head: f.U = Vector3.up; f.lo = -1.4f * P; f.hi = 26.6f * P; break;
            case Bone.UpperArmL: case Bone.UpperArmR: f.U = Vector3.down; f.lo = -4f * P; f.hi = 24f * P; break;
            case Bone.LowerArmL: case Bone.LowerArmR: f.U = Vector3.down; f.lo = 0f; f.hi = 22f * P; break;
            case Bone.HandL: case Bone.HandR: f.U = Vector3.down; f.lo = -1f * P; f.hi = 8.6f * P; break;
            case Bone.ThighL: case Bone.ThighR: case Bone.ShinL: case Bone.ShinR: f.U = Vector3.down; f.lo = 0f; f.hi = 32f * P; break;
            default: f.O = new Vector3(0f, -1.2f * P, 0f); f.U = Vector3.forward; f.F = Vector3.up; f.lo = -8.4f * P; f.hi = 12.5f * P; break;  // feet
        }
        f.Measure(p);
        return f;
    }

    void Measure(BonePart p)
    {
        for (int i = 0; i < r.Length; i++) r[i] = -1f;
        if (p.meshes != null)
            foreach (var m in p.meshes)
            {
                if (m == null) continue;
                var vs = m.vertices;
                foreach (var v in vs)
                {
                    Coords(v, out float t, out float deg, out float rad);
                    if (t < -0.03f || t > 1.03f) continue;
                    int ti = Mathf.Clamp((int)(t * NT), 0, NT - 1), ai = Mathf.Clamp((int)((deg + 180f) / 360f * NA), 0, NA - 1);
                    int i = ti * NA + ai;
                    if (rad > r[i]) r[i] = rad;
                }
            }
        // fill holes from the nearest measured angle, then the nearest measured height
        for (int ti = 0; ti < NT; ti++)
            for (int ai = 0; ai < NA; ai++)
            {
                if (r[ti * NA + ai] >= 0f) continue;
                for (int d = 1; d < NA / 2; d++)
                {
                    float a = r[ti * NA + (ai + d) % NA], b = r[ti * NA + (ai - d + NA) % NA];
                    if (a >= 0f || b >= 0f) { r[ti * NA + ai] = Mathf.Max(a, b); break; }
                }
            }
        for (int ti = 0; ti < NT; ti++)
            if (r[ti * NA] < 0f)
                for (int d = 1; d < NT; d++)
                {
                    int s = ti - d >= 0 && r[(ti - d) * NA] >= 0f ? ti - d : ti + d < NT && r[(ti + d) * NA] >= 0f ? ti + d : -1;
                    if (s >= 0) { for (int ai = 0; ai < NA; ai++) r[ti * NA + ai] = r[s * NA + ai]; break; }
                }
        for (int i = 0; i < r.Length; i++) if (r[i] < 0f) r[i] = p.radius;
        // smooth out the voxel steps a little
        var tmp = (float[])r.Clone();
        for (int ti = 0; ti < NT; ti++)
            for (int ai = 0; ai < NA; ai++)
                r[ti * NA + ai] = Mathf.Max(tmp[ti * NA + ai] * 0.5f + 0.25f * (tmp[ti * NA + (ai + 1) % NA] + tmp[ti * NA + (ai - 1 + NA) % NA]), tmp[ti * NA + ai] - 0.003f);
    }

    public void Coords(Vector3 local, out float t, out float deg, out float rad)
    {
        Vector3 d = local - O;
        float s = Vector3.Dot(d, U);
        t = (s - lo) / (hi - lo);
        Vector3 across = d - U * s;
        rad = across.magnitude;
        deg = Mathf.Atan2(Vector3.Dot(across, X), Vector3.Dot(across, F)) * Mathf.Rad2Deg;
    }

    public float Radius(float t, float deg)
    {
        float tf = Mathf.Clamp(t * NT - 0.5f, 0f, NT - 1.001f);
        int t0 = (int)tf; float ft = tf - t0;
        float af = Mathf.Repeat(deg + 180f, 360f) / 360f * NA - 0.5f;
        if (af < 0f) af += NA;
        int a0 = (int)af % NA, a1 = (a0 + 1) % NA; float fa = af - Mathf.Floor(af);
        float r00 = r[t0 * NA + a0], r01 = r[t0 * NA + a1], r10 = r[(t0 + 1) * NA + a0], r11 = r[(t0 + 1) * NA + a1];
        return Mathf.Lerp(Mathf.Lerp(r00, r01, fa), Mathf.Lerp(r10, r11, fa), ft);
    }

    public Vector3 Dir(float deg) { float a = deg * Mathf.Deg2Rad; return F * Mathf.Cos(a) + X * Mathf.Sin(a); }
    public Vector3 Surface(float t, float deg) => O + U * (lo + t * (hi - lo)) + Dir(deg) * Radius(t, deg);
    public Vector3 Normal(float t, float deg)
    {
        const float dt = 0.02f, da = 4f;
        Vector3 st = Surface(t + dt, deg) - Surface(t - dt, deg), sa = Surface(t, deg + da) - Surface(t, deg - da);
        Vector3 n = Vector3.Cross(st, sa);
        if (n.sqrMagnitude < 1e-12f) return Dir(deg);
        n.Normalize();
        Vector3 outward = Dir(deg) * Radius(t, deg) + U * 0.0001f;
        if (Vector3.Dot(n, outward) < 0f) n = -n;
        // near the ends of a part (the top of the head, the shoulder) the surface turns to face along the axis
        return n;
    }
}

// ---------------------------------------------------------------------- the armour plates
// One plate: a patch of his surface between two heights (t0, t1) and two angles at each height (the bottom and top
// edges can be different widths), lifted off him: flat, the same thickness all over with a narrow chamfer, and a rim
// dropping back into him all round, so it has a crisp edge.
public struct PlateDef
{
    public int level; public float t0, t1, a0, a1, b0, b1, thick;
    public PlateDef(int level, float t0, float t1, float a0, float a1, float b0, float b1, float thick = 1f)
    { this.level = level; this.t0 = t0; this.t1 = t1; this.a0 = a0; this.a1 = a1; this.b0 = b0; this.b1 = b1; this.thick = thick; }
    public PlateDef Mirror() => new PlateDef(level, t0, t1, -a1, -a0, -b1, -b0, thick);
}

public class BonePlate
{
    public PlateDef def; public Mesh mesh; public Vector3 centre, normal;
    public float hp, maxHp, regrowAt = -1f, grow;
    public bool Up => hp > 0f;
    public bool Covers(float t, float deg)
    {
        if (t < def.t0 || t > def.t1) return false;
        float v = (t - def.t0) / (def.t1 - def.t0);
        float l = Mathf.Lerp(def.a0, def.b0, v), r = Mathf.Lerp(def.a1, def.b1, v);
        float d = deg;
        if (!(d >= l && d <= r)) d = deg + 360f;
        if (!(d >= l && d <= r)) d = deg - 360f;
        if (!(d >= l && d <= r)) return false;
        // the corners are rounded off (the same squircle the plate is made in)
        float x = 2f * (d - l) / Mathf.Max(1e-3f, r - l) - 1f, y = 2f * v - 1f;
        return Mathf.Pow(Mathf.Abs(x), 3.2f) + Mathf.Pow(Mathf.Abs(y), 3.2f) <= 1f;
    }
}

public static class BoneArmour
{
    // ---- where the plates go, for his right side (left side mirrored). Heights 0 to 1 up the part (down the limbs,
    // towards the toes on the feet), angles in degrees round it: 0 the front, 90 his right (outside of a right limb),
    // 180 the back. The gaps between them are the weak spots.
    static readonly List<PlateDef> chest = new List<PlateDef>(), spine = new List<PlateDef>(), pelvis = new List<PlateDef>(), head = new List<PlateDef>();
    static readonly List<PlateDef> upperArm = new List<PlateDef>(), lowerArm = new List<PlateDef>(), hand = new List<PlateDef>();
    static readonly List<PlateDef> thigh = new List<PlateDef>(), shin = new List<PlateDef>(), foot = new List<PlateDef>();
    static bool laid;

    static void Sym(List<PlateDef> l, PlateDef d) { l.Add(d); l.Add(d.Mirror()); }
    static void Lay()
    {
        if (laid) return; laid = true;
        // Like the Armored Titan: a few big flat plates where the muscles are biggest, and everything else left open
        // (his sides, the inside of his arms and legs, the joints, the neck, between the plates).
        // Plating I: two big pecs, the six-pack (three rows of two), and two big plates over the shoulder blades
        Sym(chest, new PlateDef(1, 0.06f, 0.56f, 4f, 50f, 4f, 58f));
        Sym(chest, new PlateDef(1, 0.1f, 0.6f, 118f, 174f, 108f, 174f));
        Sym(spine, new PlateDef(1, 0.06f, 0.46f, 4f, 40f, 4f, 41f));
        Sym(spine, new PlateDef(1, 0.54f, 0.94f, 4f, 41f, 4f, 42f));
        Sym(pelvis, new PlateDef(1, 0.62f, 0.97f, 4f, 36f, 4f, 38f));
        Sym(spine, new PlateDef(1, 0.08f, 0.92f, 125f, 174f, 125f, 174f, 0.8f));
        // Plating II: a shoulder cap, a long plate down the outside of the forearm, the front of the thigh, a shin guard
        // running up over the knee
        upperArm.Add(new PlateDef(2, 0.0f, 0.36f, -20f, 165f, -10f, 160f));
        lowerArm.Add(new PlateDef(2, 0.1f, 0.88f, 35f, 165f, 45f, 155f));
        thigh.Add(new PlateDef(2, 0.1f, 0.78f, -35f, 55f, -28f, 48f));
        shin.Add(new PlateDef(2, -0.06f, 0.86f, -42f, 42f, -32f, 32f));
        // Plating III: the brow and crown, the jaw and cheeks (the eyes stay open), the back of the hand, the top of the foot
        head.Add(new PlateDef(3, 0.6f, 0.92f, -72f, 72f, -48f, 48f));
        head.Add(new PlateDef(3, 0.14f, 0.46f, -50f, 50f, -62f, 62f));
        hand.Add(new PlateDef(3, 0.2f, 0.85f, 35f, 145f, 40f, 140f, 0.8f));
        foot.Add(new PlateDef(3, 0.35f, 0.92f, -55f, 55f, -45f, 45f));
    }

    public static List<PlateDef> Layout(Bone id, out bool mirror)
    {
        Lay();
        mirror = id == Bone.UpperArmL || id == Bone.LowerArmL || id == Bone.HandL || id == Bone.ThighL || id == Bone.ShinL || id == Bone.FootL;
        switch (id)
        {
            case Bone.Chest: return chest;
            case Bone.Spine: return spine;
            case Bone.Pelvis: return pelvis;
            case Bone.Head: return head;
            case Bone.UpperArmL: case Bone.UpperArmR: return upperArm;
            case Bone.LowerArmL: case Bone.LowerArmR: return lowerArm;
            case Bone.HandL: case Bone.HandR: return hand;
            case Bone.ThighL: case Bone.ThighR: return thigh;
            case Bone.ShinL: case Bone.ShinR: return shin;
            default: return foot;
        }
    }

    // the plate itself, fitted to him
    public static BonePlate Make(BoneFrame f, PlateDef d, float thick, Color col, int seed)
    {
        float mid = (d.t0 + d.t1) * 0.5f;
        float span = Mathf.Max(d.a1 - d.a0, d.b1 - d.b0);
        float across = span * Mathf.Deg2Rad * f.Radius(mid, (d.a0 + d.a1) * 0.5f), along = (d.t1 - d.t0) * (f.hi - f.lo);
        int NU = Mathf.Clamp(Mathf.CeilToInt(across / 0.012f), 3, 20) + 1, NV = Mathf.Clamp(Mathf.CeilToInt(along / 0.012f), 2, 16) + 1;
        float th = thick * d.thick;
        float eu = Mathf.Clamp(0.008f / Mathf.Max(across, 0.01f), 0.03f, 0.2f), ev = Mathf.Clamp(0.008f / Mathf.Max(along, 0.01f), 0.03f, 0.2f);
        float tint = 0.95f + 0.1f * ((seed * 0.6180339f) % 1f);
        Color c = col * tint;

        var top = new Vector3[NU * NV]; var low = new Vector3[NU * NV]; var nrm = new Vector3[NU * NV]; var ao = new float[NU * NV];
        Vector3 centre = Vector3.zero;
        for (int j = 0; j < NV; j++)
            for (int i = 0; i < NU; i++)
            {
                float u0 = i / (float)(NU - 1), v0 = j / (float)(NV - 1);
                // rounded, not square: the grid is squeezed into a rounded shape (a squircle), so the corners curve
                Rounded(u0, v0, out float u, out float v);
                float t = Mathf.Lerp(d.t0, d.t1, v);
                float deg = Mathf.Lerp(Mathf.Lerp(d.a0, d.a1, u), Mathf.Lerp(d.b0, d.b1, u), v);
                Vector3 p = f.Surface(t, deg), n = f.Normal(t, deg);
                // flat: the same thickness all over, with just a narrow chamfer round the edge
                float bu = BoneShapes.SS(0f, eu, u0) * BoneShapes.SS(0f, eu, 1f - u0), bv = BoneShapes.SS(0f, ev, v0) * BoneShapes.SS(0f, ev, 1f - v0);
                float h = 0.002f + th * (0.55f + 0.45f * bu * bv);
                int k = j * NU + i;
                top[k] = p + n * h; low[k] = p - n * 0.004f; nrm[k] = n;
                ao[k] = 0.8f + 0.2f * bu * bv;
                centre += top[k];
            }
        centre /= NU * NV;

        var b = new BoneShapes.Build();
        Vector3 fib = f.U;
        // the face of the plate
        for (int k = 0; k < top.Length; k++) b.Add(top[k], new Color(c.r, c.g, c.b, ao[k]), fib);
        for (int j = 0; j < NV - 1; j++)
            for (int i = 0; i < NU - 1; i++)
            {
                int a = j * NU + i, bb = a + 1, cc = a + NU, dd = cc + 1;
                Tri(b, a, bb, cc, nrm[a]); Tri(b, bb, dd, cc, nrm[a]);
            }
        // the rim: round the edge, from the face back down into him
        var loop = new List<int>();
        for (int i = 0; i < NU; i++) loop.Add(i);
        for (int j = 1; j < NV; j++) loop.Add(j * NU + NU - 1);
        for (int i = NU - 2; i >= 0; i--) loop.Add((NV - 1) * NU + i);
        for (int j = NV - 2; j >= 1; j--) loop.Add(j * NU);
        int rimStart = b.V.Count;
        Color rc = new Color(c.r * 0.86f, c.g * 0.86f, c.b * 0.86f, 0.5f);
        foreach (int k in loop) { b.Add(top[k], rc, fib); b.Add(low[k], new Color(rc.r, rc.g, rc.b, 0.3f), fib); }
        for (int q = 0; q < loop.Count; q++)
        {
            int k0 = loop[q], k1 = loop[(q + 1) % loop.Count];
            int t0 = rimStart + q * 2, l0 = t0 + 1, t1 = rimStart + ((q + 1) % loop.Count) * 2, l1 = t1 + 1;
            Vector3 outward = (top[k0] + top[k1]) * 0.5f - centre;
            outward -= nrm[k0] * Vector3.Dot(outward, nrm[k0]);
            Tri(b, t0, t1, l0, outward); Tri(b, t1, l1, l0, outward);
        }
        var plate = new BonePlate { def = d, mesh = b.Finish("Bone plate"), centre = centre, normal = f.Normal(mid, (d.a0 + d.a1 + d.b0 + d.b1) * 0.25f) };
        return plate;
    }

    // a point of the unit square moved onto the same-shaped rounded square (a squircle, power 3.2): each ring of the
    // grid keeps its place, so the edge of the plate comes out round-cornered
    static void Rounded(float u, float v, out float ru, out float rv)
    {
        float x = 2f * u - 1f, y = 2f * v - 1f;
        float sq = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y));
        if (sq < 1e-5f) { ru = u; rv = v; return; }
        const float p = 3.2f;
        float rp = Mathf.Pow(Mathf.Pow(Mathf.Abs(x), p) + Mathf.Pow(Mathf.Abs(y), p), 1f / p);
        float k = sq / rp;
        ru = (x * k + 1f) * 0.5f; rv = (y * k + 1f) * 0.5f;
    }

    // a triangle facing the way given
    static void Tri(BoneShapes.Build b, int x, int y, int z, Vector3 facing)
    {
        Vector3 n = Vector3.Cross(b.V[y] - b.V[x], b.V[z] - b.V[x]);
        if (Vector3.Dot(n, facing) >= 0f) { b.T.Add(x); b.T.Add(y); b.T.Add(z); }
        else { b.T.Add(x); b.T.Add(z); b.T.Add(y); }
    }
}
