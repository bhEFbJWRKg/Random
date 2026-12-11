// The heavy maths of his solid body, run as Burst jobs: compiled to fast machine code and spread over all the
// processor's cores instead of the main thread. Rebuilding a wounded part's surface (the shape and the colour of every
// point of it), cutting wounds in, cutting limbs off, and checking whether a limb has been shot nearly through.
// Needs the Burst package (it comes with URP; otherwise Window > Package Manager > Burst).
// The code is written with Unity's ordinary Vector3 and Mathf so it gives exactly the same results as before.
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

// ---------------------------------------------------------------- the data the jobs read
// one body part's solid, copied in for the jobs
public struct GridN
{
    [ReadOnly] public NativeArray<float> shape, dent, carve;
    public Vector3 min; public float h; public int nx, ny, nz;
    public int Index(int i, int j, int k) => i + nx * (j + ny * k);

    // the same as VoxelGrid.Depth: how far under the skin (shape and dents only)
    public float Depth(Vector3 p)
    {
        Vector3 f = (p - min) / h;
        int i = Mathf.Clamp(Mathf.FloorToInt(f.x), 0, nx - 2), j = Mathf.Clamp(Mathf.FloorToInt(f.y), 0, ny - 2), k = Mathf.Clamp(Mathf.FloorToInt(f.z), 0, nz - 2);
        float u = Mathf.Clamp01(f.x - i), v = Mathf.Clamp01(f.y - j), w = Mathf.Clamp01(f.z - k);
        float x00 = Mathf.Lerp(SD(i, j, k), SD(i + 1, j, k), u), x10 = Mathf.Lerp(SD(i, j + 1, k), SD(i + 1, j + 1, k), u);
        float x01 = Mathf.Lerp(SD(i, j, k + 1), SD(i + 1, j, k + 1), u), x11 = Mathf.Lerp(SD(i, j + 1, k + 1), SD(i + 1, j + 1, k + 1), u);
        return -Mathf.Lerp(Mathf.Lerp(x00, x10, v), Mathf.Lerp(x01, x11, v), w);
    }
    float SD(int i, int j, int k) { int n = Index(i, j, k); return shape[n] + dent[n]; }
}

// one of the anatomy fields (bone, marrow, brain)
public struct FieldN
{
    [ReadOnly] public NativeArray<float> d;
    public Vector3 min; public float h; public int nx, ny, nz; public bool valid;

    public float Sample(Vector3 p)
    {
        if (!valid) return 1f;
        Vector3 q = (p - min) / h;
        int i = Mathf.FloorToInt(q.x), j = Mathf.FloorToInt(q.y), k = Mathf.FloorToInt(q.z);
        if (i < 0 || j < 0 || k < 0 || i >= nx - 1 || j >= ny - 1 || k >= nz - 1) return 1f;
        float u = q.x - i, v = q.y - j, w = q.z - k;
        int b = i + nx * (j + ny * k), sy = nx, sz = nx * ny;
        float x00 = Mathf.Lerp(d[b], d[b + 1], u), x10 = Mathf.Lerp(d[b + sy], d[b + sy + 1], u);
        float x01 = Mathf.Lerp(d[b + sz], d[b + sz + 1], u), x11 = Mathf.Lerp(d[b + sy + sz], d[b + sy + sz + 1], u);
        return Mathf.Lerp(Mathf.Lerp(x00, x10, v), Mathf.Lerp(x01, x11, v), w);
    }
}

// a body part's anatomy for the jobs (see HumanAnatomy)
public struct AnatomyN
{
    public int id;
    public FieldN bone, marrow, brain;
    [ReadOnly] public NativeArray<Bit> teeth, sockets;
    public Bit skullIn; public bool hasSkull;
}

// ---------------------------------------------------------------- what every point is (the same as Tissue/Anatomy)
public static class TissueN
{
    const float Skin = 0.004f;

    public static Color Colour(in AnatomyN a, in GridN g, Vector3 p, out Vector3 fibre)
    {
        fibre = Vector3.zero;
        float depth = g.Depth(p);
        if (depth < Skin) return new Color(0, 0, 0, 1);
        Color c = Inside(a, p, depth, out fibre);
        c.a = 1f - Mathf.Clamp01((depth - Skin) / 0.002f);
        return c;
    }

    static Color Inside(in AnatomyN a, Vector3 p, float depth, out Vector3 fibre)
    {
        fibre = Vector3.zero;
        float b = a.bone.Sample(p);
        if (b < 0f)
        {
            if (a.marrow.Sample(p) < 0f) return new Color(0.45f, 0.08f, 0.06f);    // marrow
            if (b < -0.007f) return new Color(0.82f, 0.62f, 0.52f);                // spongy bone
            return BoneColour(a, p);
        }
        if (a.brain.Sample(p) < 0f) return BrainColour(p);
        if (a.hasSkull && a.skullIn.Sdf(p) < 0f) return new Color(0.36f, 0.025f, 0.03f);   // the gap round the brain
        bool small = a.id == (int)Bone.Head || a.id == (int)Bone.HandL || a.id == (int)Bone.HandR || a.id == (int)Bone.FootL || a.id == (int)Bone.FootR;
        if (depth < (small ? 0.006f : 0.009f)) return new Color(0.86f, 0.7f, 0.36f);        // fat
        fibre = Vector3.up;
        return MuscleColour(a.id, p);
    }

    static Color MuscleColour(int id, Vector3 p)
    {
        Color c = new Color(0.56f, 0.07f, 0.08f);
        bool limb = id >= (int)Bone.UpperArmL && id != (int)Bone.HandL && id != (int)Bone.HandR && id != (int)Bone.FootL && id != (int)Bone.FootR;
        if (limb)
        {
            float P = 1.8f / 137f;
            float L = id == (int)Bone.UpperArmL || id == (int)Bone.UpperArmR ? 24f * P : id == (int)Bone.LowerArmL || id == (int)Bone.LowerArmR ? 22f * P : 32f * P;
            float t = -p.y / L;
            bool upper = id == (int)Bone.UpperArmL || id == (int)Bone.UpperArmR || id == (int)Bone.ThighL || id == (int)Bone.ThighR;
            float zone = Mathf.Max(Mathf.Clamp01((t - 0.8f) / 0.12f), upper ? 0f : Mathf.Clamp01((0.1f - t) / 0.08f));
            float ang = Mathf.Atan2(p.z, p.x);
            float strap = Mathf.Clamp01((Mathf.Sin(ang * 5f + VoxelGrid.Noise(p * 25f) * 3f) - 0.35f) * 2.5f);
            c = Color.Lerp(c, new Color(0.88f, 0.86f, 0.8f), zone * strap);
        }
        c.a = 1f;
        return c;
    }

    static Color BoneColour(in AnatomyN a, Vector3 p)
    {
        Color teeth = new Color(0.95f, 0.93f, 0.85f), shade = new Color(0.2f, 0.16f, 0.14f);
        Color c = new Color(0.89f, 0.85f, 0.74f) * (0.94f + 0.08f * VoxelGrid.Noise(p * 110f));
        for (int i = 0; i < a.teeth.Length; i++)
            if (a.teeth[i].Sdf(p) < 0.002f)
            {
                c = teeth;
                if (Mathf.Repeat(p.x + 0.0065f, 0.0135f) < 0.0022f) c = Color.Lerp(teeth, shade, 0.7f);
                break;
            }
        for (int i = 0; i < a.sockets.Length; i++) { float d = a.sockets[i].Sdf(p); if (d < 0.009f) c = Color.Lerp(c, shade, Mathf.Clamp01(1f - d / 0.009f) * 0.95f); }
        c.a = 1f;
        return c;
    }

    static Color BrainColour(Vector3 p)
    {
        Color brain = new Color(0.86f, 0.64f, 0.66f);
        float n = VoxelGrid.Noise(p * 42f), m = VoxelGrid.Noise(p * 90f + Vector3.one * 7f);
        float fold = Mathf.Abs(n - 0.5f) < 0.05f ? 0.62f : 1f;
        Color c = brain * (fold * (0.92f + 0.16f * m));
        if (Mathf.Abs(p.x) < 0.004f && p.y > 0.17f) c = brain * 0.55f;
        c.a = 1f;
        return c;
    }
}

// ---------------------------------------------------------------- building a surface (surface nets)
// Builds the surface for grid points jFrom..jTo-1 (a slab of the part; all of it for the whole part). Neighbouring slabs
// share their edge vertices exactly, so they join without a seam.
[BurstCompile]
public struct SurfaceJob : IJob
{
    public GridN g;
    public int jFrom, jTo;
    public NativeArray<float> sd;          // scratch: every grid point's distance
    public NativeArray<int> cell;          // scratch: which vertex each cell made
    public NativeArray<Vector3> verts, norms;
    public NativeArray<int> tris;
    public NativeArray<int> counts;        // out: [0] vertices, [1] indices

    public void Execute()
    {
        int nx = g.nx, ny = g.ny, nz = g.nz, cx = nx - 1, cy = ny - 1, cz = nz - 1;
        int c0 = Mathf.Max(0, jFrom - 1), c1 = Mathf.Min(cy, jTo);     // the cells this slab needs
        int r0 = c0, r1 = Mathf.Min(ny - 1, jTo);                     // the grid rows those touch
        for (int k = 0; k < nz; k++)
            for (int j = r0; j <= r1; j++)
            {
                int row = nx * (j + ny * k);
                for (int i = 0; i < nx; i++) { int n = row + i; sd[n] = Mathf.Max(g.shape[n] + g.dent[n], g.carve[n]); }
            }
        int vc = 0, tc = 0;
        int sx = 1, sy = nx, sz = nx * ny;
        for (int k = 0; k < cz; k++)
            for (int j = c0; j < c1; j++)
            {
                int row = nx * (j + ny * k), crow = cx * (j + cy * k);
                for (int i = 0; i < cx; i++)
                {
                    int ci = crow + i, b0 = row + i;
                    cell[ci] = -1;
                    float s0 = sd[b0], s1 = sd[b0 + sx], s2 = sd[b0 + sy], s3 = sd[b0 + sx + sy];
                    float s4 = sd[b0 + sz], s5 = sd[b0 + sx + sz], s6 = sd[b0 + sy + sz], s7 = sd[b0 + sx + sy + sz];
                    int mask = (s0 < 0f ? 1 : 0) | (s1 < 0f ? 2 : 0) | (s2 < 0f ? 4 : 0) | (s3 < 0f ? 8 : 0) | (s4 < 0f ? 16 : 0) | (s5 < 0f ? 32 : 0) | (s6 < 0f ? 64 : 0) | (s7 < 0f ? 128 : 0);
                    if (mask == 0 || mask == 255) continue;
                    float ax = 0f, ay = 0f, az = 0f; int cnt = 0;
                    // the 12 edges, in the same order as VoxelGrid
                    Edge(s0, s1, 0, 1, ref ax, ref ay, ref az, ref cnt); Edge(s2, s3, 2, 3, ref ax, ref ay, ref az, ref cnt);
                    Edge(s4, s5, 4, 5, ref ax, ref ay, ref az, ref cnt); Edge(s6, s7, 6, 7, ref ax, ref ay, ref az, ref cnt);
                    Edge(s0, s2, 0, 2, ref ax, ref ay, ref az, ref cnt); Edge(s1, s3, 1, 3, ref ax, ref ay, ref az, ref cnt);
                    Edge(s4, s6, 4, 6, ref ax, ref ay, ref az, ref cnt); Edge(s5, s7, 5, 7, ref ax, ref ay, ref az, ref cnt);
                    Edge(s0, s4, 0, 4, ref ax, ref ay, ref az, ref cnt); Edge(s1, s5, 1, 5, ref ax, ref ay, ref az, ref cnt);
                    Edge(s2, s6, 2, 6, ref ax, ref ay, ref az, ref cnt); Edge(s3, s7, 3, 7, ref ax, ref ay, ref az, ref cnt);
                    Vector3 pos = new Vector3(g.min.x + (i + ax / cnt) * g.h, g.min.y + (j + ay / cnt) * g.h, g.min.z + (k + az / cnt) * g.h);
                    Vector3 gr = new Vector3((s1 + s3 + s5 + s7) - (s0 + s2 + s4 + s6), (s2 + s3 + s6 + s7) - (s0 + s1 + s4 + s5), (s4 + s5 + s6 + s7) - (s0 + s1 + s2 + s3));
                    cell[ci] = vc;
                    verts[vc] = pos; norms[vc] = gr.sqrMagnitude > 1e-12f ? gr.normalized : Vector3.up;
                    vc++;
                }
            }
        // quads across every grid edge the surface crosses, for the grid points this slab owns
        for (int k = 0; k < nz; k++)
            for (int j = jFrom; j < jTo; j++)
            {
                int row = nx * (j + ny * k);
                for (int i = 0; i < nx; i++)
                {
                    int b0 = row + i;
                    bool inside = sd[b0] < 0f;
                    if (i < cx && j > 0 && k > 0 && j < cy && k < cz && inside != (sd[b0 + sx] < 0f))
                        Quad(cx, cy, i, j - 1, k - 1, i, j, k - 1, i, j, k, i, j - 1, k, ref tc);
                    if (j < cy && i > 0 && k > 0 && i < cx && k < cz && inside != (sd[b0 + sy] < 0f))
                        Quad(cx, cy, i - 1, j, k - 1, i, j, k - 1, i, j, k, i - 1, j, k, ref tc);
                    if (k < cz && i > 0 && j > 0 && i < cx && j < cy && inside != (sd[b0 + sz] < 0f))
                        Quad(cx, cy, i - 1, j - 1, k, i, j - 1, k, i, j, k, i - 1, j, k, ref tc);
                }
            }
        counts[0] = vc; counts[1] = tc;
    }

    static void Edge(float a, float b, int c0, int c1, ref float ax, ref float ay, ref float az, ref int cnt)
    {
        if ((a < 0f) == (b < 0f)) return;
        float t = a / (a - b);
        ax += (c0 & 1) + ((c1 & 1) - (c0 & 1)) * t;
        ay += ((c0 >> 1) & 1) + (((c1 >> 1) & 1) - ((c0 >> 1) & 1)) * t;
        az += ((c0 >> 2) & 1) + (((c1 >> 2) & 1) - ((c0 >> 2) & 1)) * t;
        cnt++;
    }

    void Quad(int cx, int cy, int a0, int a1, int a2, int b0, int b1, int b2, int c0, int c1, int c2, int d0, int d1, int d2, ref int tc)
    {
        int A = cell[a0 + cx * (a1 + cy * a2)], B = cell[b0 + cx * (b1 + cy * b2)], C = cell[c0 + cx * (c1 + cy * c2)], D = cell[d0 + cx * (d1 + cy * d2)];
        if (A < 0 || B < 0 || C < 0 || D < 0) return;
        Vector3 n = Vector3.Cross(verts[B] - verts[A], verts[C] - verts[A]);
        if (Vector3.Dot(n, norms[A] + norms[B] + norms[C] + norms[D]) < 0f) { tris[tc++] = A; tris[tc++] = C; tris[tc++] = B; tris[tc++] = A; tris[tc++] = D; tris[tc++] = C; }
        else { tris[tc++] = A; tris[tc++] = B; tris[tc++] = C; tris[tc++] = A; tris[tc++] = C; tris[tc++] = D; }
    }
}

// the colour (what it's made of) and the muscle fibre direction of every vertex the surface job made
[BurstCompile]
public struct TissueJob : IJob
{
    public AnatomyN a; public GridN g;
    [ReadOnly] public NativeArray<Vector3> verts;
    [ReadOnly] public NativeArray<int> counts;
    public NativeArray<Color> cols; public NativeArray<Vector3> fib;
    public void Execute()
    {
        int n = counts[0];
        for (int i = 0; i < n; i++) { cols[i] = TissueN.Colour(a, g, verts[i], out Vector3 f); fib[i] = f; }
    }
}

// ---------------------------------------------------------------- wounds
// cut away a tapered tube (a ball when a == b); keeps up to 64 of the removed points, picked evenly, for flying chunks
[BurstCompile]
public struct CarveTubeJob : IJob
{
    public NativeArray<float> carve; [ReadOnly] public NativeArray<float> shape, dent;
    public Vector3 min; public float h; public int nx, ny, nz;
    public int i0, i1, j0, j1, k0, k1;
    public Vector3 a, b; public float ra, rb, ragged;
    [ReadOnly] public NativeArray<float> tough; public bool hasTough;   // toughened skin (regeneration)
    public NativeArray<Vector3> picked;    // 64
    public NativeArray<int> outs;          // [0] count removed, [1] lowest row changed, [2] highest row changed

    public void Execute()
    {
        Vector3 ab = b - a; float L = ab.sqrMagnitude; int count = 0, lo = int.MaxValue, hi = -1;
        for (int k = k0; k <= k1; k++)
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    Vector3 p = min + new Vector3(i * h, j * h, k * h);
                    float t = L > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / L) : 0f;
                    float rr = Mathf.Lerp(ra, rb, t) * (1f + ragged * (VoxelGrid.Noise(p * 30f) - 0.5f) * 0.7f);
                    float val = rr - (p - (a + ab * t)).magnitude;
                    int n = i + nx * (j + ny * k);
                    if (hasTough && val > 0f) val /= tough[n];
                    float body = shape[n] + dent[n];
                    bool was = Mathf.Max(body, carve[n]) < 0f;
                    if (val > carve[n]) { carve[n] = val; if (j < lo) lo = j; if (j > hi) hi = j; }
                    if (was && Mathf.Max(body, carve[n]) >= 0f) { Pick(ref count, p); }
                }
        outs[0] = count; outs[1] = lo; outs[2] = hi;
    }

    // an even pick of every removed point, without keeping them all
    void Pick(ref int count, Vector3 p)
    {
        int cap = picked.Length;
        if (count < cap) picked[count] = p;
        else { uint hsh = (uint)(count * 2654435761u); int slot = (int)(hsh % (uint)(count + 1)); if (slot < cap) picked[slot] = p; }
        count++;
    }
}

// cut away everything on one side of a plane (a limb coming off)
[BurstCompile]
public struct CarvePlaneJob : IJob
{
    public NativeArray<float> carve; [ReadOnly] public NativeArray<float> shape, dent;
    public Vector3 min; public float h; public int nx, ny, nz;
    public Vector3 point, normal; public float ragged;
    public NativeArray<Vector3> picked;
    public NativeArray<int> outs;

    public void Execute()
    {
        int count = 0, lo = int.MaxValue, hi = -1;
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    Vector3 p = min + new Vector3(i * h, j * h, k * h);
                    float val = Vector3.Dot(p - point, normal) + ragged * (VoxelGrid.Noise(p * 35f) - 0.5f) * 0.02f;
                    int n = i + nx * (j + ny * k);
                    float body = shape[n] + dent[n];
                    bool was = Mathf.Max(body, carve[n]) < 0f;
                    if (val > carve[n]) { carve[n] = val; if (j < lo) lo = j; if (j > hi) hi = j; }
                    if (was && Mathf.Max(body, carve[n]) >= 0f)
                    {
                        int cap = picked.Length;
                        if (count < cap) picked[count] = p;
                        else { uint hsh = (uint)(count * 2654435761u); int slot = (int)(hsh % (uint)(count + 1)); if (slot < cap) picked[slot] = p; }
                        count++;
                    }
                }
        outs[0] = count; outs[1] = lo; outs[2] = hi;
    }
}

// solid points in each of the slices along the part (to tell when a limb's been shot nearly through)
[BurstCompile]
public struct SliceJob : IJob
{
    [ReadOnly] public NativeArray<float> shape, dent, carve;
    public Vector3 min; public float h; public int nx, ny, nz;
    public Prim main;
    public NativeArray<int> slices;
    public void Execute()
    {
        int S = slices.Length;
        for (int s = 0; s < S; s++) slices[s] = 0;
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    int n = i + nx * (j + ny * k);
                    if (Mathf.Max(shape[n] + dent[n], carve[n]) >= 0f) continue;
                    main.Axis(min + new Vector3(i * h, j * h, k * h), out float t, out _, out _);
                    int sl = Mathf.Min(S - 1, (int)(t * S));
                    slices[sl] = slices[sl] + 1;
                }
    }
}

// ---------------------------------------------------------------- running the surface jobs
// Rebuilds are queued, then all run at once: every queued part (and every slab of a part) is built at the same time on
// different cores, then put into its mesh.
public static class SurfaceBuilder
{
    class Work
    {
        public VoxelGrid grid; public Mesh mesh; public Bone id; public int j0, j1;
        public System.Func<Vector3, Color> colour; public System.Func<Vector3, Vector3> fibre;
        public SurfaceJob surf; public TissueJob tissue; public JobHandle handle; public bool tissueInJob;
    }
    static readonly List<Work> queue = new List<Work>();
    static readonly Dictionary<VoxelGrid, GridN> copies = new Dictionary<VoxelGrid, GridN>();

    public static void Add(VoxelGrid g, Mesh m, Bone id, int j0, int j1, System.Func<Vector3, Color> colour = null, System.Func<Vector3, Vector3> fibre = null)
        => queue.Add(new Work { grid = g, mesh = m, id = id, j0 = j0, j1 = j1, colour = colour, fibre = fibre });

    public static int Queued => queue.Count;

    public static void Run()
    {
        if (queue.Count == 0) return;
        using var perf = PerfLog.Section("VoxelGrid.Mesh (rebuilding a body part's surface)");
        // copy each grid in once, however many slabs of it are queued
        foreach (var w in queue)
        {
            if (copies.ContainsKey(w.grid)) continue;
            var g = w.grid;
            copies[w.grid] = new GridN
            {
                shape = new NativeArray<float>(g.shape, Allocator.TempJob), dent = new NativeArray<float>(g.dent, Allocator.TempJob), carve = new NativeArray<float>(g.carve, Allocator.TempJob),
                min = g.min, h = g.h, nx = g.nx, ny = g.ny, nz = g.nz
            };
        }
        foreach (var w in queue)
        {
            var gn = copies[w.grid];
            int n = gn.nx * gn.ny * gn.nz, cx = gn.nx - 1, cy = gn.ny - 1, cz = gn.nz - 1;
            int c0 = Mathf.Max(0, w.j0 - 1), c1 = Mathf.Min(cy, w.j1);
            int maxV = Mathf.Max(1, cx * Mathf.Max(0, c1 - c0) * cz);
            int maxT = Mathf.Max(6, cx * Mathf.Max(0, w.j1 - w.j0) * cz * 18);   // 3 edges a point, 6 indices each
            var opt = NativeArrayOptions.UninitializedMemory;
            w.surf = new SurfaceJob
            {
                g = gn, jFrom = w.j0, jTo = w.j1,
                sd = new NativeArray<float>(n, Allocator.TempJob, opt), cell = new NativeArray<int>(Mathf.Max(1, cx * cy * cz), Allocator.TempJob, opt),
                verts = new NativeArray<Vector3>(maxV, Allocator.TempJob, opt), norms = new NativeArray<Vector3>(maxV, Allocator.TempJob, opt),
                tris = new NativeArray<int>(maxT, Allocator.TempJob, opt), counts = new NativeArray<int>(2, Allocator.TempJob)
            };
            var h = w.surf.Schedule();
            w.tissueInJob = w.colour == null;
            w.tissue = new TissueJob
            {
                a = Anatomy.Native(w.id), g = gn, verts = w.surf.verts, counts = w.surf.counts,
                cols = new NativeArray<Color>(maxV, Allocator.TempJob, opt), fib = new NativeArray<Vector3>(maxV, Allocator.TempJob, opt)
            };
            if (w.tissueInJob) h = w.tissue.Schedule(h);
            w.handle = h;
        }
        JobHandle.ScheduleBatchedJobs();
        foreach (var w in queue)
        {
            w.handle.Complete();
            int vc = w.surf.counts[0], tc = w.surf.counts[1];
            if (!w.tissueInJob)
                for (int i = 0; i < vc; i++) { var p = w.surf.verts[i]; w.tissue.cols[i] = w.colour(p); w.tissue.fib[i] = w.fibre != null ? w.fibre(p) : Vector3.zero; }
            var m = w.mesh;
            m.Clear();
            m.indexFormat = vc > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.SetVertices(w.surf.verts, 0, vc); m.SetNormals(w.surf.norms, 0, vc); m.SetColors(w.tissue.cols, 0, vc); m.SetUVs(1, w.tissue.fib, 0, vc);
            m.SetIndices(w.surf.tris, 0, tc, MeshTopology.Triangles, 0, false);
            m.RecalculateBounds();
            w.surf.sd.Dispose(); w.surf.cell.Dispose(); w.surf.verts.Dispose(); w.surf.norms.Dispose(); w.surf.tris.Dispose(); w.surf.counts.Dispose();
            w.tissue.cols.Dispose(); w.tissue.fib.Dispose();
        }
        foreach (var gn in copies.Values) { gn.shape.Dispose(); gn.dent.Dispose(); gn.carve.Dispose(); }
        copies.Clear();
        queue.Clear();
    }
}
