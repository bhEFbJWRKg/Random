// What's inside him, in the style of the 2D stickman: under the skin a thin layer of yellow fat, then one smooth layer of
// muscle filling his whole shape (the head ball too), with white tendons near the elbows, wrists, knees and ankles,
// then a simple skeleton: one bone per arm and leg part with proper joint ends, a spine of stacked vertebrae, a ribcage
// with a breastbone, collarbones, a pelvis, a simple bone in each hand and foot, and a skull with eye sockets, a nose
// hole, teeth and a jaw, with a wrinkled brain inside it. No face, no eyes, no hair.
// Everything is in each body part's own space (origin = its joint, limbs hang down -Y, +Z forward, +X his right).
// The solid body (HumanVoxels) uses it to decide what every wound shows; F3 shows the layers on their own (HumanXRay).
using System.Collections.Generic;
using UnityEngine;

// a piece of a shape: ball, capsule or ellipsoid, added smoothly (k = how much it blends into what's there) or cut away
public struct Bit
{
    public int type;            // 0 ball, 1 capsule, 2 ellipsoid, 3 turned ellipsoid
    public Vector3 a, b, r3, ax, ay, az; public float ra, rb, k; public bool cut;
    public static Bit Ball(Vector3 c, float r, float k = 0f) => new Bit { type = 0, a = c, b = c, ra = r, k = k };
    public static Bit Cap(Vector3 a, Vector3 b, float ra, float rb, float k = 0f) => new Bit { type = 1, a = a, b = b, ra = ra, rb = rb, k = k };
    public static Bit Ell(Vector3 c, Vector3 r, float k = 0f) => new Bit { type = 2, a = c, b = c, r3 = r, ra = Mathf.Max(r.x, Mathf.Max(r.y, r.z)), k = k };
    // an ellipsoid turned yaw degrees about the up axis, then tipped roll degrees about the forward axis
    public static Bit EllT(Vector3 c, Vector3 r, float yaw, float roll, float k = 0f)
    {
        float y = yaw * Mathf.Deg2Rad, z = roll * Mathf.Deg2Rad;
        Vector3 ax = new Vector3(Mathf.Cos(y), 0f, -Mathf.Sin(y)), az = new Vector3(Mathf.Sin(y), 0f, Mathf.Cos(y)), ay = Vector3.up;
        Vector3 ax2 = ax * Mathf.Cos(z) + ay * Mathf.Sin(z), ay2 = ay * Mathf.Cos(z) - ax * Mathf.Sin(z);
        return new Bit { type = 3, a = c, b = c, r3 = r, ax = ax2, ay = ay2, az = az, ra = Mathf.Max(r.x, Mathf.Max(r.y, r.z)), k = k };
    }
    public Bit Cut() { var c = this; c.cut = true; return c; }
    public float Reach => (type == 2 ? ra : Mathf.Max(ra, rb)) + k;

    public float Sdf(Vector3 p)
    {
        if (type == 0) return (p - a).magnitude - ra;
        if (type == 1)
        {
            Vector3 ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-10f, ab.sqrMagnitude));
            return (p - (a + ab * t)).magnitude - Mathf.Lerp(ra, rb, t);
        }
        Vector3 d = p - a;
        if (type == 3) d = new Vector3(Vector3.Dot(d, ax), Vector3.Dot(d, ay), Vector3.Dot(d, az));
        float k0 = new Vector3(d.x / r3.x, d.y / r3.y, d.z / r3.z).magnitude, k1 = new Vector3(d.x / (r3.x * r3.x), d.y / (r3.y * r3.y), d.z / (r3.z * r3.z)).magnitude;
        return k1 > 1e-8f ? k0 * (k0 - 1f) / k1 : -Mathf.Min(r3.x, Mathf.Min(r3.y, r3.z));
    }
}

// a baked distance field on a grid (part space)
public class Field
{
    public Vector3 min; public float h; public int nx, ny, nz; public float[] d;
    public int Index(int i, int j, int k) => i + nx * (j + ny * k);
    public Vector3 Pos(int i, int j, int k) => min + new Vector3(i * h, j * h, k * h);

    public static Field Bake(List<Bit> bits, float h)
    {
        var f = new Field { h = h };
        Vector3 lo = Vector3.one * 1e9f, hi = -Vector3.one * 1e9f;
        foreach (var b in bits) { if (b.cut) continue; float r = b.Reach + 2f * h; lo = Vector3.Min(lo, Vector3.Min(b.a, b.b) - Vector3.one * r); hi = Vector3.Max(hi, Vector3.Max(b.a, b.b) + Vector3.one * r); }
        if (lo.x > hi.x) { lo = Vector3.zero; hi = Vector3.one * h; }
        f.min = lo;
        f.nx = Mathf.CeilToInt((hi.x - lo.x) / h) + 1; f.ny = Mathf.CeilToInt((hi.y - lo.y) / h) + 1; f.nz = Mathf.CeilToInt((hi.z - lo.z) / h) + 1;
        int n = f.nx * f.ny * f.nz; f.d = new float[n];
        for (int i = 0; i < n; i++) f.d[i] = 1f;
        // every piece only where it reaches, so the hundreds of little pieces stay quick. Cuts go last.
        for (int pass = 0; pass < 2; pass++)
            foreach (var b in bits)
            {
                if (b.cut != (pass == 1)) continue;
                float r = b.Reach + 2f * h;
                Vector3 bl = Vector3.Min(b.a, b.b) - Vector3.one * r, bh = Vector3.Max(b.a, b.b) + Vector3.one * r;
                int i0 = Mathf.Max(0, Mathf.FloorToInt((bl.x - f.min.x) / h)), i1 = Mathf.Min(f.nx - 1, Mathf.CeilToInt((bh.x - f.min.x) / h));
                int j0 = Mathf.Max(0, Mathf.FloorToInt((bl.y - f.min.y) / h)), j1 = Mathf.Min(f.ny - 1, Mathf.CeilToInt((bh.y - f.min.y) / h));
                int k0 = Mathf.Max(0, Mathf.FloorToInt((bl.z - f.min.z) / h)), k1 = Mathf.Min(f.nz - 1, Mathf.CeilToInt((bh.z - f.min.z) / h));
                for (int k = k0; k <= k1; k++)
                    for (int j = j0; j <= j1; j++)
                        for (int i = i0; i <= i1; i++)
                        {
                            int idx = f.Index(i, j, k);
                            float v = b.Sdf(f.Pos(i, j, k)), cur = f.d[idx];
                            if (b.cut) { f.d[idx] = Mathf.Max(cur, -v); continue; }
                            if (b.k <= 0f) { f.d[idx] = Mathf.Min(cur, v); continue; }
                            // smooth union: the piece grows into what's there instead of meeting it at a crease
                            float hh = Mathf.Clamp01(0.5f + 0.5f * (cur - v) / b.k);
                            f.d[idx] = Mathf.Lerp(cur, v, hh) - b.k * hh * (1f - hh);
                        }
            }
        return f;
    }

    public float Sample(Vector3 p)
    {
        Vector3 q = (p - min) / h;
        int i = Mathf.FloorToInt(q.x), j = Mathf.FloorToInt(q.y), k = Mathf.FloorToInt(q.z);
        if (i < 0 || j < 0 || k < 0 || i >= nx - 1 || j >= ny - 1 || k >= nz - 1) return 1f;
        float u = q.x - i, v = q.y - j, w = q.z - k;
        float A(int a0, int b0, int c0) => d[Index(i + a0, j + b0, k + c0)];
        float x00 = Mathf.Lerp(A(0, 0, 0), A(1, 0, 0), u), x10 = Mathf.Lerp(A(0, 1, 0), A(1, 1, 0), u);
        float x01 = Mathf.Lerp(A(0, 0, 1), A(1, 0, 1), u), x11 = Mathf.Lerp(A(0, 1, 1), A(1, 1, 1), u);
        return Mathf.Lerp(Mathf.Lerp(x00, x10, v), Mathf.Lerp(x01, x11, v), w);
    }
}

public static class Anatomy
{
    public static readonly Color BoneColor = new Color(0.89f, 0.85f, 0.74f), BoneShade = new Color(0.2f, 0.16f, 0.14f), Teeth = new Color(0.95f, 0.93f, 0.85f);
    public static readonly Color Muscle = new Color(0.56f, 0.07f, 0.08f), Tendon = new Color(0.88f, 0.86f, 0.8f), Brain = new Color(0.86f, 0.64f, 0.66f);
    public static readonly Color Marrow = new Color(0.45f, 0.08f, 0.06f), Spongy = new Color(0.82f, 0.62f, 0.52f);
    public const float FatDepth = 0.009f, FatSmall = 0.006f;

    class Part { public Field bone, marrow, brain; public List<Bit> sockets = new List<Bit>(), teeth = new List<Bit>(); public Bit skullIn; public bool hasSkull; }
    static readonly Dictionary<Bone, Part> parts = new Dictionary<Bone, Part>();
    static Part Get(Bone id) { if (!parts.TryGetValue(id, out var p)) { p = Build(id); parts[id] = p; } return p; }

    public static float FatOf(Bone id) => id == Bone.Head || id == Bone.HandL || id == Bone.HandR || id == Bone.FootL || id == Bone.FootR ? FatSmall : FatDepth;
    public static Field BoneField(Bone id) => Get(id).bone;
    public static Field BrainField(Bone id) => Get(id).brain;
    public static float BoneSdf(Bone id, Vector3 p) => Get(id).bone.Sample(p);
    public static bool IsMarrow(Bone id, Vector3 p) { var a = Get(id); return a.marrow != null && a.marrow.Sample(p) < 0f; }

    // what a spot is, for healing: 0 skin (and the fat under it), 1 muscle near the surface, 2 deep muscle, 3 bone,
    // 4 the brain or the inside of the skull
    public static int Layer(Bone id, Vector3 p, float depth, float skinDepth)
    {
        var a = Get(id);
        if (a.brain != null && a.brain.Sample(p) < 0f) return 4;
        if (a.hasSkull && a.skullIn.Sdf(p) < 0f) return 4;
        if (a.bone.Sample(p) < 0.002f) return 3;
        if (depth < skinDepth) return 0;
        return depth < skinDepth + ShallowMuscle ? 1 : 2;
    }
    public const float ShallowMuscle = 0.025f;   // muscle this far under the fat counts as near the surface

    static bool IsLimb(Bone id) => id >= Bone.UpperArmL && id != Bone.HandL && id != Bone.HandR && id != Bone.FootL && id != Bone.FootR;
    static float LimbLength(Bone id) => id == Bone.UpperArmL || id == Bone.UpperArmR ? 24f * HumanBody.P : id == Bone.LowerArmL || id == Bone.LowerArmR ? 22f * HumanBody.P : 32f * HumanBody.P;

    // ---------------------------------------------------------------- what a spot inside him is (for wounds)
    public static Color Inside(Bone id, Vector3 p, float depth, out Vector3 fibre)
    {
        fibre = Vector3.zero;
        var a = Get(id);
        float b = a.bone.Sample(p);
        if (b < 0f)
        {
            if (a.marrow != null && a.marrow.Sample(p) < 0f) return Marrow;
            if (b < -0.007f) return Spongy;
            return BoneColour(id, p);
        }
        if (a.brain != null && a.brain.Sample(p) < 0f) return BrainColour(p);
        if (a.hasSkull && a.skullIn.Sdf(p) < 0f) return Tissue.Flesh;          // the gap around the brain
        if (depth < FatOf(id)) return Tissue.Fat;
        fibre = FibreDir(id);
        return MuscleColour(id, p, depth);
    }

    public static Vector3 FibreDir(Bone id) => Vector3.up;

    // ---------------------------------------------------------------- the same anatomy for the Burst jobs
    static readonly Dictionary<Bone, AnatomyN> natives = new Dictionary<Bone, AnatomyN>();
    static bool hooked;

    public static AnatomyN Native(Bone id)
    {
        if (natives.TryGetValue(id, out var n)) return n;
        var a = Get(id);
        n = new AnatomyN
        {
            id = (int)id, bone = ToNative(a.bone), marrow = ToNative(a.marrow), brain = ToNative(a.brain),
            teeth = new Unity.Collections.NativeArray<Bit>(a.teeth.ToArray(), Unity.Collections.Allocator.Persistent),
            sockets = new Unity.Collections.NativeArray<Bit>(a.sockets.ToArray(), Unity.Collections.Allocator.Persistent),
            skullIn = a.skullIn, hasSkull = a.hasSkull
        };
        natives[id] = n;
        if (!hooked)
        {
            hooked = true;
            Application.quitting += DisposeNative;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += DisposeNative;
#endif
        }
        return n;
    }

    static FieldN ToNative(Field f)
    {
        if (f == null) return new FieldN { d = new Unity.Collections.NativeArray<float>(1, Unity.Collections.Allocator.Persistent), valid = false };
        return new FieldN { d = new Unity.Collections.NativeArray<float>(f.d, Unity.Collections.Allocator.Persistent), min = f.min, h = f.h, nx = f.nx, ny = f.ny, nz = f.nz, valid = true };
    }

    static void DisposeNative()
    {
        foreach (var n in natives.Values)
        {
            if (n.bone.d.IsCreated) n.bone.d.Dispose(); if (n.marrow.d.IsCreated) n.marrow.d.Dispose(); if (n.brain.d.IsCreated) n.brain.d.Dispose();
            if (n.teeth.IsCreated) n.teeth.Dispose(); if (n.sockets.IsCreated) n.sockets.Dispose();
        }
        natives.Clear();
    }

    // smooth red muscle, white tendons near the joints of the arms and legs
    public static Color MuscleColour(Bone id, Vector3 p, float depth)
    {
        Color c = Muscle;
        if (IsLimb(id))
        {
            float L = LimbLength(id), t = -p.y / L;
            bool upper = id == Bone.UpperArmL || id == Bone.UpperArmR || id == Bone.ThighL || id == Bone.ThighR;
            float zone = Mathf.Max(Mathf.Clamp01((t - 0.8f) / 0.12f), upper ? 0f : Mathf.Clamp01((0.1f - t) / 0.08f));
            // a few straps of tendon around the limb, not a solid white band
            float ang = Mathf.Atan2(p.z, p.x);
            float strap = Mathf.Clamp01((Mathf.Sin(ang * 5f + VoxelGrid.Noise(p * 25f) * 3f) - 0.35f) * 2.5f);
            c = Color.Lerp(c, Tendon, zone * strap);
        }
        c.a = 1f;
        return c;
    }

    public static Color BoneColour(Bone id, Vector3 p)
    {
        var a = Get(id);
        Color c = BoneColor * (0.94f + 0.08f * VoxelGrid.Noise(p * 110f));
        foreach (var t in a.teeth)
            if (t.Sdf(p) < 0.002f)
            {
                c = Teeth;
                // the gaps between teeth
                if (Mathf.Repeat(p.x + 0.0065f, 0.0135f) < 0.0022f) c = Color.Lerp(Teeth, BoneShade, 0.7f);
                break;
            }
        // shadowed inside the eye sockets and the nose hole
        foreach (var s in a.sockets) { float d = s.Sdf(p); if (d < 0.009f) c = Color.Lerp(c, BoneShade, Mathf.Clamp01(1f - d / 0.009f) * 0.95f); }
        c.a = 1f;
        return c;
    }

    public static Color BrainColour(Vector3 p)
    {
        float n = VoxelGrid.Noise(p * 42f), m = VoxelGrid.Noise(p * 90f + Vector3.one * 7f);
        float fold = Mathf.Abs(n - 0.5f) < 0.05f ? 0.62f : 1f;                    // the grooves between the folds
        Color c = Brain * (fold * (0.92f + 0.16f * m));
        if (Mathf.Abs(p.x) < 0.004f && p.y > 0.17f) c = Brain * 0.55f;           // the split down the middle
        c.a = 1f;
        return c;
    }

    // ---------------------------------------------------------------- the shapes
    static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
    const float H = 0.004f;   // field spacing

    static Part Build(Bone id)
    {
        var P = new Part();
        var bo = new List<Bit>(); var ma = new List<Bit>(); var br = new List<Bit>();
        int s = id.ToString().EndsWith("L") && id != Bone.Pelvis ? -1 : id.ToString().EndsWith("R") ? 1 : 0;
        switch (id)
        {
            case Bone.Head:
            {
                // the head is a ball 0.184 across, centre 0.166 up. The skull fills most of it, face low at the front.
                var cran = Bit.Ell(V(0f, 0.2f, -0.018f), V(0.136f, 0.128f, 0.15f));
                bo.Add(cran);
                bo.Add(Bit.Ell(V(0f, 0.15f, 0.085f), V(0.1f, 0.06f, 0.065f), 0.03f));            // brow and around the eyes
                bo.Add(Bit.Ell(V(0f, 0.1f, 0.08f), V(0.085f, 0.05f, 0.07f), 0.03f));             // cheeks and upper jaw
                for (int k = -1; k <= 1; k += 2)
                {
                    bo.Add(Bit.Cap(V(k * 0.06f, 0.125f, 0.115f), V(k * 0.12f, 0.13f, 0.02f), 0.017f, 0.013f, 0.012f));   // cheekbones
                    bo.Add(Bit.Cap(V(k * 0.085f, 0.035f, 0.035f), V(k * 0.098f, 0.115f, -0.01f), 0.02f, 0.016f, 0.014f));  // jaw, up to the ear
                    bo.Add(Bit.Cap(V(k * 0.085f, 0.035f, 0.035f), V(k * 0.032f, 0.028f, 0.115f), 0.021f, 0.02f, 0.014f));   // jaw, round to the chin
                }
                bo.Add(Bit.Cap(V(-0.032f, 0.028f, 0.115f), V(0.032f, 0.028f, 0.115f), 0.022f, 0.022f, 0.012f));            // chin
                // teeth: a smooth row top and bottom round the front of the jaw (the gaps are drawn on)
                foreach (float ty in new[] { 0.074f, 0.054f })
                {
                    Vector3 prev = default;
                    for (int k = 0; k <= 8; k++)
                    {
                        float a0 = Mathf.Lerp(-1.2f, 1.2f, k / 8f);
                        var c = V(Mathf.Sin(a0) * 0.06f, ty, 0.068f + Mathf.Cos(a0) * 0.06f);
                        if (k > 0) { var tooth = Bit.Cap(prev, c, 0.0105f, 0.0105f, 0.003f); bo.Add(tooth); P.teeth.Add(tooth); }
                        prev = c;
                    }
                }
                // the hollow of the skull, the eye sockets (with a back to them), the nose hole and the hole at the base
                var inner = Bit.Ell(V(0f, 0.205f, -0.025f), V(0.122f, 0.114f, 0.13f));
                bo.Add(inner.Cut()); P.skullIn = inner; P.hasSkull = true;
                for (int k = -1; k <= 1; k += 2) { var e = Bit.Ell(V(k * 0.048f, 0.152f, 0.148f), V(0.032f, 0.029f, 0.032f)); bo.Add(e.Cut()); P.sockets.Add(e); }
                var nose = Bit.Cap(V(0f, 0.118f, 0.152f), V(0f, 0.092f, 0.154f), 0.007f, 0.016f); bo.Add(nose.Cut()); P.sockets.Add(nose);
                bo.Add(Bit.Ball(V(0f, 0.085f, -0.065f), 0.022f).Cut());
                // neck vertebrae under the skull
                for (int k = 0; k < 4; k++)
                {
                    float y = -0.012f + k * 0.022f;
                    bo.Add(Bit.Ell(V(0f, y, -0.045f), V(0.02f, 0.008f, 0.017f)));
                    bo.Add(Bit.Cap(V(0f, y, -0.06f), V(0f, y - 0.006f, -0.078f), 0.006f, 0.005f, 0.003f));
                }
                // the brain: two halves, folded, with the little brain at the back underneath
                br.Add(Bit.Ell(V(0f, 0.21f, -0.025f), V(0.114f, 0.104f, 0.122f)));
                br.Add(Bit.Ell(V(0f, 0.125f, -0.085f), V(0.075f, 0.04f, 0.045f), 0.02f));
                br.Add(Bit.Cap(V(0f, 0.15f, -0.04f), V(0f, 0.09f, -0.055f), 0.016f, 0.012f, 0.012f));   // brain stem
                br.Add(Bit.Ell(V(0f, 0.27f, -0.025f), V(0.004f, 0.06f, 0.115f)).Cut());                   // split down the middle
                break;
            }
            case Bone.Chest:
            {
                // ribcage: eight pairs of ribs curving from the spine round to the breastbone, sloping down to the front
                for (int k = 0; k < 8; k++)
                {
                    float y = 0.04f + k * 0.022f;
                    float rx = 0.11f + 0.035f * Mathf.Sin(Mathf.PI * (k + 1.2f) / 9.5f), rz = 0.082f;
                    float end = k < 2 ? 0.7f : 0.88f;
                    for (int sd = -1; sd <= 1; sd += 2)
                    {
                        Vector3 prev = default;
                        for (int j = 0; j <= 10; j++)
                        {
                            float ph = Mathf.PI * end * j / 10f;
                            var pt = V(sd * rx * Mathf.Sin(ph), y - 0.03f * ph / Mathf.PI, -rz * Mathf.Cos(ph) - 0.004f);
                            if (j > 0) bo.Add(Bit.Cap(prev, pt, 0.0075f, 0.0075f, 0.003f));
                            prev = pt;
                        }
                        if (k >= 2) bo.Add(Bit.Cap(prev, V(sd * 0.014f, prev.y + 0.012f, 0.086f), 0.006f, 0.006f, 0.004f));
                    }
                }
                bo.Add(Bit.Ell(V(0f, 0.13f, 0.087f), V(0.017f, 0.085f, 0.008f), 0.006f));          // breastbone
                Spine(bo, 9, 0.02f, 0.024f, -0.07f, 0.019f);
                for (int sd = -1; sd <= 1; sd += 2)
                    bo.Add(Bit.Cap(V(sd * 0.02f, 0.205f, 0.08f), V(sd * 0.19f, 0.15f, 0.0f), 0.009f, 0.011f, 0.006f));   // collarbones
                break;
            }
            case Bone.Spine:
                Spine(bo, 5, -0.015f, 0.03f, -0.06f, 0.024f);
                break;
            case Bone.Pelvis:
            {
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    bo.Add(Bit.EllT(V(sd * 0.088f, 0.025f, -0.012f), V(0.056f, 0.06f, 0.009f), sd * 38f, sd * -22f, 0.012f));   // hip wing, flared
                    bo.Add(Bit.Cap(V(sd * 0.05f, 0.07f, -0.05f), V(sd * 0.13f, 0.065f, 0.02f), 0.008f, 0.009f, 0.01f));           // its rim
                    bo.Add(Bit.Ball(V(sd * 0.087f, -0.079f, 0f), 0.033f, 0.02f));                                      // hip socket
                    bo.Add(Bit.Cap(V(sd * 0.087f, -0.085f, 0.02f), V(0f, -0.098f, 0.058f), 0.013f, 0.012f, 0.012f));   // front of the pelvis
                    bo.Add(Bit.Cap(V(sd * 0.087f, -0.085f, 0f), V(sd * 0.052f, -0.122f, -0.03f), 0.014f, 0.013f, 0.012f));   // sitting bone
                }
                bo.Add(Bit.Ell(V(0f, -0.01f, -0.066f), V(0.032f, 0.052f, 0.015f), 0.02f));                              // sacrum
                bo.Add(Bit.Cap(V(0f, -0.065f, -0.07f), V(0f, -0.092f, -0.058f), 0.007f, 0.005f, 0.006f));               // tailbone
                bo.Add(Bit.Ball(V(0.087f, -0.079f, 0f), 0.027f).Cut()); bo.Add(Bit.Ball(V(-0.087f, -0.079f, 0f), 0.027f).Cut());   // the sockets are cups
                Spine(bo, 1, 0.065f, 0.03f, -0.06f, 0.024f);
                break;
            }
            case Bone.UpperArmL: case Bone.UpperArmR:
                LongBone(bo, ma, V(-s * 0.01f, -0.004f, 0f), 0.03f, V(0f, -0.03f, 0f), V(0f, -0.29f, 0f), 0.014f, V(0f, -0.302f, 0f), V(0.032f, 0.016f, 0.02f));
                break;
            case Bone.LowerArmL: case Bone.LowerArmR:
                LongBone(bo, ma, V(0f, 0.004f, -0.004f), 0.02f, V(0f, -0.01f, 0f), V(0f, -0.27f, 0f), 0.012f, V(0f, -0.278f, 0f), V(0.026f, 0.013f, 0.02f));
                bo.Add(Bit.Ball(V(0f, 0.012f, -0.022f), 0.016f, 0.01f));   // the point of the elbow
                break;
            case Bone.HandL: case Bone.HandR:
                // a fist: palm, a row of knuckles, curled fingers, the thumb
                bo.Add(Bit.Ell(V(0f, -0.035f, 0f), V(0.018f, 0.04f, 0.036f), 0.01f));
                bo.Add(Bit.Cap(V(0f, -0.075f, -0.034f), V(0f, -0.075f, 0.034f), 0.014f, 0.014f, 0.012f));
                bo.Add(Bit.Cap(V(-s * 0.02f, -0.09f, -0.03f), V(-s * 0.02f, -0.09f, 0.03f), 0.012f, 0.012f, 0.012f));
                bo.Add(Bit.Cap(V(-s * 0.012f, -0.02f, 0.03f), V(-s * 0.03f, -0.06f, 0.05f), 0.011f, 0.009f, 0.01f));
                break;
            case Bone.FootL: case Bone.FootR:
                bo.Add(Bit.Ball(V(0f, -0.006f, 0f), 0.024f));                                                    // ankle
                bo.Add(Bit.Ball(V(0f, -0.048f, -0.048f), 0.03f, 0.02f));                                          // heel
                bo.Add(Bit.Ell(V(0f, -0.04f, 0.04f), V(0.034f, 0.02f, 0.06f), 0.02f));                            // the middle of the foot
                bo.Add(Bit.Cap(V(-0.034f, -0.06f, 0.115f), V(0.034f, -0.06f, 0.11f), 0.012f, 0.011f, 0.015f));    // toes
                break;
            case Bone.ThighL: case Bone.ThighR:
                LongBone(bo, ma, V(-s * 0.012f, 0f, 0f), 0.028f, V(s * 0.018f, -0.05f, 0f), V(0f, -0.38f, 0f), 0.017f, V(0f, -0.4f, -0.004f), V(0.04f, 0.022f, 0.03f));
                bo.Add(Bit.Cap(V(-s * 0.008f, -0.006f, 0f), V(s * 0.02f, -0.05f, 0f), 0.017f, 0.017f, 0.012f));    // neck of the femur
                bo.Add(Bit.Ball(V(s * 0.04f, -0.035f, -0.006f), 0.02f, 0.014f));                                 // the bump on the side of the hip
                bo.Add(Bit.Ell(V(0f, -0.392f, 0.05f), V(0.022f, 0.026f, 0.011f), 0.006f));                        // kneecap
                break;
            case Bone.ShinL: case Bone.ShinR:
                LongBone(bo, ma, V(0f, -0.012f, 0.004f), 0f, V(0f, -0.02f, 0.012f), V(0f, -0.395f, 0.004f), 0.016f, V(0f, -0.405f, 0f), V(0.026f, 0.014f, 0.022f));
                bo.Add(Bit.Ell(V(0f, -0.012f, 0.004f), V(0.04f, 0.017f, 0.033f), 0.015f));                       // top of the shin bone
                break;
        }
        P.bone = Field.Bake(bo, id == Bone.HandL || id == Bone.HandR || id == Bone.FootL || id == Bone.FootR ? 0.0035f : H);
        if (ma.Count > 0) P.marrow = Field.Bake(ma, H);
        if (br.Count > 0) P.brain = Field.Bake(br, H);
        return P;
    }

    // a long bone: a ball or rounded end at the joint, a shaft, a wider end at the far joint, blended into one bone,
    // hollow down the middle where the marrow is
    static void LongBone(List<Bit> bo, List<Bit> ma, Vector3 top, float topR, Vector3 a, Vector3 b, float r, Vector3 end, Vector3 endR)
    {
        if (topR > 0f) bo.Add(Bit.Ball(top, topR));
        bo.Add(Bit.Cap(a, b, r * 1.25f, r, 0.02f));
        bo.Add(Bit.Ell(end, endR, 0.02f));
        Vector3 ab = b - a;
        ma.Add(Bit.Cap(a + ab * 0.12f, a + ab * 0.88f, r * 0.45f, r * 0.45f));
    }

    // stacked vertebrae with a little gap between them, and the bump at the back of each
    static void Spine(List<Bit> bo, int count, float y0, float step, float z, float r)
    {
        for (int k = 0; k < count; k++)
        {
            float y = y0 + k * step;
            bo.Add(Bit.Ell(V(0f, y, z), V(r, step * 0.36f, r * 0.82f)));
            bo.Add(Bit.Cap(V(0f, y, z - r * 0.7f), V(0f, y - step * 0.35f, z - r * 1.8f), r * 0.3f, r * 0.24f, 0.004f));
            bo.Add(Bit.Cap(V(-r * 1.6f, y + step * 0.1f, z - r * 0.5f), V(r * 1.6f, y + step * 0.1f, z - r * 0.5f), r * 0.22f, r * 0.22f, 0.004f));
        }
    }
}

// F3: see his layers. Skin as normal, then the muscle, then the skeleton with the brain.
// The layers follow the damage: whatever has been shot, cut or blown off him is missing from them too.
public class HumanXRay : MonoBehaviour
{
    public static int View;   // 0 skin, 1 muscle, 2 skeleton
    public static readonly string[] Names = { "skin", "muscle", "skeleton" };

    HumanBody body;
    class Layer { public BonePart part; public GameObject go; public Mesh mesh; public MeshRenderer mr; public MaterialPropertyBlock mpb; public int built = -1; public float t; }
    Layer[][] layers;   // per part: muscle, bones, brain
    int lastView = -1;

    void Start() { body = GetComponent<HumanBody>(); }

    void LateUpdate()
    {

        using var perf = PerfLog.Time(this, "LateUpdate");
        if (body == null || body.parts == null) return;
        if (layers == null) { layers = new Layer[body.parts.Length][]; for (int i = 0; i < layers.Length; i++) layers[i] = new Layer[3]; }
        bool changed = View != lastView; lastView = View;
        for (int i = 0; i < body.parts.Length; i++)
        {
            var p = body.parts[i];
            if (p == null || p.mr == null || p.grid == null) continue;
            if (changed) p.SetVisible(View == 0);
            for (int k = 0; k < 3; k++)
            {
                bool want = View == 1 ? k == 0 : View == 2 && k > 0 && (k == 1 || p.id == Bone.Head);
                var L = layers[i][k];
                if (!want) { if (L != null && L.go != null && L.go.activeSelf) L.go.SetActive(false); continue; }
                if (L != null && L.part != p) { if (L.go != null) Destroy(L.go); if (L.mesh != null) Destroy(L.mesh); L = layers[i][k] = null; }   // the part grew back
                if (L == null) L = layers[i][k] = Make(p, k);
                if (!L.go.activeSelf) L.go.SetActive(true);
                // rebuild after damage, at most a few times a second
                if (L.built != p.grid.version && Time.time >= L.t) { L.built = p.grid.version; Build(p, k, L.mesh); L.t = Time.time + 0.2f; }
                if (p.paintTex != null) { L.mpb.SetTexture("_Paint", p.paintTex); L.mpb.SetVector("_PaintMin", p.grid.min); L.mpb.SetVector("_PaintSize", p.grid.PaintSize); L.mr.SetPropertyBlock(L.mpb); }
            }
        }
    }

    Layer Make(BonePart p, int kind)
    {
        var L = new Layer { part = p };
        L.go = new GameObject(kind == 0 ? "Muscle" : kind == 1 ? "Bones" : "Brain");
        L.go.transform.SetParent(p.t, false);
        L.mesh = new Mesh(); L.mesh.MarkDynamic();
        L.go.AddComponent<MeshFilter>().sharedMesh = L.mesh;
        L.mr = L.go.AddComponent<MeshRenderer>();
        L.mr.sharedMaterial = body.Material;
        L.mpb = new MaterialPropertyBlock();
        L.mpb.SetFloat("_Layer", 1f);
        L.mr.SetPropertyBlock(L.mpb);
        return L;
    }

    // kind 0 muscle, 1 bones, 2 brain
    public static void Build(BonePart p, int kind, Mesh mesh)
    {
        using var perf = PerfLog.Section("HumanXRay.Build (F3 layers)");
        var g = p.grid; var id = p.id;
        VoxelGrid layer;
        if (kind == 0)
        {
            // the muscle is his own shape, just under the fat. Wounds cut into it as they cut into him.
            float fat = Anatomy.FatOf(id), h = 0.005f;
            layer = VoxelGrid.Empty(g.min, h, Mathf.CeilToInt((g.nx - 1) * g.h / h) + 1, Mathf.CeilToInt((g.ny - 1) * g.h / h) + 1, Mathf.CeilToInt((g.nz - 1) * g.h / h) + 1);
            for (int k = 0; k < layer.nz; k++) for (int j = 0; j < layer.ny; j++) for (int i = 0; i < layer.nx; i++)
                    {
                        Vector3 q = layer.Pos(i, j, k); int n = layer.Index(i, j, k);
                        layer.shape[n] = g.Inside(q) ? Mathf.Max(-g.Depth(q) + fat, g.Sample(q)) : 1f;
                    }
            layer.Mesh(mesh, id, q => { var c = Anatomy.MuscleColour(id, q, 1f); c.a = 0.45f; return c; }, q => Anatomy.FibreDir(id));
            return;
        }
        var f = kind == 1 ? Anatomy.BoneField(id) : Anatomy.BrainField(id);
        if (f == null) { mesh.Clear(); return; }
        layer = VoxelGrid.Empty(f.min, f.h, f.nx, f.ny, f.nz);
        for (int k = 0; k < f.nz; k++) for (int j = 0; j < f.ny; j++) for (int i = 0; i < f.nx; i++)
                {
                    int n = f.Index(i, j, k); float d = f.d[n];
                    Vector3 q = f.Pos(i, j, k);
                    // only what's still there inside his (damaged) body
                    float clip = d < 2f * f.h ? (g.Inside(q) ? g.Sample(q) + 0.002f : 1f) : -1f;
                    layer.shape[n] = Mathf.Max(d, clip);
                }
        if (kind == 1) layer.Mesh(mesh, id, q => { var c = Anatomy.BoneColour(id, q); c.a = 0.12f; return c; });
        else layer.Mesh(mesh, id, q => { var c = Anatomy.BrainColour(q); c.a = 0.55f; return c; });
    }

    void OnDestroy()
    {
        if (layers == null) return;
        foreach (var arr in layers) foreach (var L in arr) if (L != null && L.mesh != null) Destroy(L.mesh);
    }
}
