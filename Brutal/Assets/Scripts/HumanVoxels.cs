// Solid body parts. Each part is a 3D grid filled from its shape, with real layers inside like the 2D stickman's pixel
// anatomy: skin, fat, muscle, bone and marrow in the limbs, skull and brain in the head, ribs, spine and organs in the
// torso. Damage removes material (holes, tunnels, craters, cut faces) or pushes it in (dents), and the surface is
// rebuilt smooth from the grid, so whatever is exposed shows the right layer.
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

// one capsule (or ball) of a part's shape, in the part's own space
public struct Prim
{
    public Vector3 a, b;
    public float ra, rb, mid, midT;   // radius at a, at b, and an optional thicker ring part way along (muscle)
    public float wide, flat;          // stretch across (x) and squash front to back (z), for the torso
    public bool ball;                 // a ball at a with radius ra

    public static Prim Capsule(Vector3 a, Vector3 b, float ra, float rb, float mid = 0f, float midT = 0.5f, float wide = 1f, float flat = 1f)
        => new Prim { a = a, b = b, ra = ra, rb = rb, mid = mid, midT = midT, wide = wide, flat = flat };
    public static Prim Ball(Vector3 c, float r) => new Prim { a = c, b = c, ra = r, rb = r, wide = 1f, flat = 1f, ball = true };

    public float RadiusAt(float t)
    {
        if (mid <= 0f) return Mathf.Lerp(ra, rb, t);
        return t < midT ? Mathf.Lerp(ra, mid, t / midT) : Mathf.Lerp(mid, rb, (t - midT) / Mathf.Max(1e-4f, 1f - midT));
    }

    // signed distance: < 0 inside
    public float Sdf(Vector3 p)
    {
        if (ball) return (p - a).magnitude - ra;
        Vector3 q = p - a; q.x /= wide; q.z /= flat;
        Vector3 ab = b - a;
        float t = Mathf.Clamp01(Vector3.Dot(q, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude));
        return ((q - ab * t).magnitude - RadiusAt(t)) * Mathf.Min(wide, flat);
    }

    // how far along (0..1) and how far from the middle line
    public void Axis(Vector3 p, out float t, out float dist, out float radius)
    {
        if (ball) { t = 0.5f; dist = (p - a).magnitude; radius = ra; return; }
        Vector3 ab = b - a;
        t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude));
        Vector3 q = p - (a + ab * t); q.x /= wide; q.z /= flat;
        dist = q.magnitude; radius = RadiusAt(t);
    }
}

public class VoxelGrid
{
    public float h;                  // sample spacing
    public Vector3 min;              // local position of sample (0,0,0)
    public int nx, ny, nz;
    public float[] shape;            // the untouched shape (distance to the skin)
    public float[] dent;             // how far the surface has been pushed in at each sample
    public float[] carve;            // material taken away (> 0 = removed)
    // paint soaked into him (blood, bruising), on its own finer grid so a trickle can be a thin line:
    // 2 bytes a cell (r blood, g bruise), read per pixel by the shader as a 3D texture
    public const float PaintCell = 0.005f;
    public const int PaintStride = 2;
    public int px, py, pz;
    public byte[] paint;
    public bool paintDirty;
    public Prim main;                // the part's main capsule, for slicing and bones
    public int[] sliceFull;          // solid samples in each slice along the main axis, when whole
    public bool dirty = true;
    public int dirtyLo = 0, dirtyHi = int.MaxValue;   // the rows (grid y) that changed since the last rebuild
    public int version;              // goes up every time the surface is rebuilt (the F3 layers follow it)
    // for regeneration: the box (in grid samples) where he's been carved or dented, and where he's bruised (in paint
    // cells), so healing only looks there
    public bool hurt, hurtAll; public int hi0, hi1, hj0, hj1, hk0, hk1;
    public bool bruised; public int bi0, bi1, bj0, bj1, bk0, bk1;
    public bool bloody; public int li0, li1, lj0, lj1, lk0, lk1;   // where blood has been painted on him (paint cells)
    public float[] tough;            // how much tougher each sample is (1 = normal), made the first time he toughens
    public byte[] toughShow;         // the same, for the shader (darker skin): 0 normal, 255 the toughest there will be
    public byte[] graze;             // 1 = scraped off by rubbing along the ground: heals without making armour
    public bool toughDirty;
    public byte[] layer;             // what each sample is, for healing: 0 skin, 1 muscle, 2 bone/brain, 255 not worked out yet
    const int Slices = 20;

    public int Index(int i, int j, int k) => i + nx * (j + ny * k);

    public void MarkDirty(int j0, int j1)
    {
        if (!dirty) { dirtyLo = j0; dirtyHi = j1; }
        else { dirtyLo = Mathf.Min(dirtyLo, j0); dirtyHi = Mathf.Max(dirtyHi, j1); }
        dirty = true;
    }

    // a body part's surface is built in slabs along its length (about 16 samples each), so a wound only rebuilds the
    // slab or two it's in
    public int SectionCount => Mathf.Max(1, Mathf.RoundToInt(ny / 16f));
    public void SectionRange(int s, out int j0, out int j1) { int S = SectionCount; j0 = s * ny / S; j1 = (s + 1) * ny / S; }
    public bool SectionDirty(int s) { SectionRange(s, out int j0, out int j1); return dirty && dirtyHi >= j0 - 2 && dirtyLo <= j1 + 1; }

    // queue the slabs that need it (SurfaceBuilder.Run builds them all at once), then call Rebuilt
    public void QueueSections(Mesh[] meshes, Bone id)
    {
        int S = Mathf.Min(SectionCount, meshes.Length);
        for (int sct = 0; sct < S; sct++)
            if (SectionDirty(sct)) { SectionRange(sct, out int j0, out int j1); SurfaceBuilder.Add(this, meshes[sct], id, j0, j1); }
    }
    public void NoteHurt(int i0, int i1, int j0, int j1, int k0, int k1)
    {
        if (!hurt) { hi0 = i0; hi1 = i1; hj0 = j0; hj1 = j1; hk0 = k0; hk1 = k1; hurt = true; return; }
        hi0 = Mathf.Min(hi0, i0); hi1 = Mathf.Max(hi1, i1); hj0 = Mathf.Min(hj0, j0); hj1 = Mathf.Max(hj1, j1); hk0 = Mathf.Min(hk0, k0); hk1 = Mathf.Max(hk1, k1);
    }
    void NoteBruise(int i0, int i1, int j0, int j1, int k0, int k1)
    {
        if (!bruised) { bi0 = i0; bi1 = i1; bj0 = j0; bj1 = j1; bk0 = k0; bk1 = k1; bruised = true; return; }
        bi0 = Mathf.Min(bi0, i0); bi1 = Mathf.Max(bi1, i1); bj0 = Mathf.Min(bj0, j0); bj1 = Mathf.Max(bj1, j1); bk0 = Mathf.Min(bk0, k0); bk1 = Mathf.Max(bk1, k1);
    }
    void NoteBlood(int i0, int i1, int j0, int j1, int k0, int k1)
    {
        if (!bloody) { li0 = i0; li1 = i1; lj0 = j0; lj1 = j1; lk0 = k0; lk1 = k1; bloody = true; return; }
        li0 = Mathf.Min(li0, i0); li1 = Mathf.Max(li1, i1); lj0 = Mathf.Min(lj0, j0); lj1 = Mathf.Max(lj1, j1); lk0 = Mathf.Min(lk0, k0); lk1 = Mathf.Max(lk1, k1);
    }

    // a graze (rubbing along the ground): what grows back there doesn't turn into armour
    public void MarkGraze(Vector3 c, float radius)
    {
        if (graze == null) graze = new byte[shape.Length];
        Bounds(c - Vector3.one * radius, c + Vector3.one * radius, out int i0, out int i1, out int j0, out int j1, out int k0, out int k1);
        float r2 = radius * radius;
        for (int k = k0; k <= k1; k++) for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
                    if ((Pos(i, j, k) - c).sqrMagnitude < r2) graze[Index(i, j, k)] = 1;
    }

    // how tough he is around a point (the toughest sample nearby, 1 = normal)
    public float ToughAt(Vector3 p)
    {
        if (tough == null) return 1f;
        Vector3 f = (p - min) / h;
        int ci = Mathf.RoundToInt(f.x), cj = Mathf.RoundToInt(f.y), ck = Mathf.RoundToInt(f.z);
        float m = 1f;
        for (int dk = -1; dk <= 1; dk++)
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    int i = ci + di, j = cj + dj, k = ck + dk;
                    if (i < 0 || j < 0 || k < 0 || i >= nx || j >= ny || k >= nz) continue;
                    m = Mathf.Max(m, tough[Index(i, j, k)]);
                }
        return m;
    }
    public void Rebuilt() { dirty = false; dirtyLo = int.MaxValue; dirtyHi = -1; version++; }
    public Vector3 Pos(int i, int j, int k) => min + new Vector3(i * h, j * h, k * h);
    public float Sdf(int n) => Mathf.Max(shape[n] + dent[n], carve[n]);

    // a blank grid to fill in yourself (the F3 layers)
    public static VoxelGrid Empty(Vector3 min, float h, int nx, int ny, int nz)
    {
        var g = new VoxelGrid { h = h, min = min, nx = nx, ny = ny, nz = nz, main = Prim.Ball(Vector3.zero, 0.1f) };
        int n = nx * ny * nz;
        g.shape = new float[n]; g.dent = new float[n]; g.carve = new float[n];
        for (int i = 0; i < n; i++) g.carve[i] = -1f;
        g.px = g.py = g.pz = 1; g.paint = new byte[PaintStride]; g.sliceFull = new int[Slices];
        return g;
    }

    public static VoxelGrid Build(List<Prim> prims, float h)
    {
        var g = new VoxelGrid { h = h, main = prims[0] };
        Vector3 lo = Vector3.one * 1e9f, hi = -Vector3.one * 1e9f;
        foreach (var p in prims)
        {
            float r = Mathf.Max(p.ra, p.rb, p.mid) * Mathf.Max(p.wide, p.flat) + 2f * h;
            lo = Vector3.Min(lo, Vector3.Min(p.a, p.b) - Vector3.one * r);
            hi = Vector3.Max(hi, Vector3.Max(p.a, p.b) + Vector3.one * r);
        }
        g.min = lo;
        g.nx = Mathf.CeilToInt((hi.x - lo.x) / h) + 1; g.ny = Mathf.CeilToInt((hi.y - lo.y) / h) + 1; g.nz = Mathf.CeilToInt((hi.z - lo.z) / h) + 1;
        int n = g.nx * g.ny * g.nz;
        g.shape = new float[n]; g.dent = new float[n]; g.carve = new float[n];
        Vector3 size = new Vector3((g.nx - 1) * h, (g.ny - 1) * h, (g.nz - 1) * h);
        g.px = Mathf.CeilToInt(size.x / PaintCell) + 1; g.py = Mathf.CeilToInt(size.y / PaintCell) + 1; g.pz = Mathf.CeilToInt(size.z / PaintCell) + 1;
        g.paint = new byte[g.px * g.py * g.pz * PaintStride];
        for (int k = 0; k < g.nz; k++)
            for (int j = 0; j < g.ny; j++)
                for (int i = 0; i < g.nx; i++)
                {
                    Vector3 p = g.Pos(i, j, k);
                    float d = float.MaxValue;
                    foreach (var pr in prims) d = Mathf.Min(d, pr.Sdf(p));
                    int idx = g.Index(i, j, k);
                    g.shape[idx] = d; g.carve[idx] = -1f;
                }
        g.sliceFull = g.SliceCounts();
        return g;
    }

    public VoxelGrid Clone()
    {
        var g = (VoxelGrid)MemberwiseClone();
        g.shape = (float[])shape.Clone(); g.dent = (float[])dent.Clone(); g.carve = (float[])carve.Clone(); g.paint = (byte[])paint.Clone();
        if (tough != null) { g.tough = (float[])tough.Clone(); g.toughShow = (byte[])toughShow.Clone(); } if (layer != null) g.layer = (byte[])layer.Clone();
        g.sliceFull = (int[])sliceFull.Clone(); g.dirty = true; g.dirtyLo = 0; g.dirtyHi = int.MaxValue;
        return g;
    }

    // ---------------------------------------------------------------- sampling
    public float Sample(Vector3 p) => Trilinear(p, 0);
    public float Depth(Vector3 p) => -Trilinear(p, 1);
    // the paint grid covers the same box as the solid
    public Vector3 PaintSize => new Vector3((px - 1) * PaintCell, (py - 1) * PaintCell, (pz - 1) * PaintCell);
    public float BloodAt(Vector3 p)
    {
        int i = Mathf.Clamp(Mathf.RoundToInt((p.x - min.x) / PaintCell), 0, px - 1), j = Mathf.Clamp(Mathf.RoundToInt((p.y - min.y) / PaintCell), 0, py - 1), k = Mathf.Clamp(Mathf.RoundToInt((p.z - min.z) / PaintCell), 0, pz - 1);
        return paint[(i + px * (j + py * k)) * PaintStride] / 255f;
    }

    // which way is out at a point (local)
    public Vector3 Normal(Vector3 p)
    {
        float e = h * 0.6f;
        Vector3 g = new Vector3(Sample(p + new Vector3(e, 0, 0)) - Sample(p - new Vector3(e, 0, 0)), Sample(p + new Vector3(0, e, 0)) - Sample(p - new Vector3(0, e, 0)), Sample(p + new Vector3(0, 0, e)) - Sample(p - new Vector3(0, 0, e)));
        return g.sqrMagnitude > 1e-12f ? g.normalized : Vector3.up;
    }

    // move a point onto the surface
    public Vector3 Snap(Vector3 p)
    {
        for (int i = 0; i < 3; i++) { float d = Sample(p); p -= Normal(p) * d; }
        return p;
    }

    public bool Inside(Vector3 p) { Vector3 f = (p - min) / h; return f.x >= 0 && f.y >= 0 && f.z >= 0 && f.x < nx - 1 && f.y < ny - 1 && f.z < nz - 1; }

    float Trilinear(Vector3 p, int what)
    {
        Vector3 f = (p - min) / h;
        int i = Mathf.Clamp(Mathf.FloorToInt(f.x), 0, nx - 2), j = Mathf.Clamp(Mathf.FloorToInt(f.y), 0, ny - 2), k = Mathf.Clamp(Mathf.FloorToInt(f.z), 0, nz - 2);
        float u = Mathf.Clamp01(f.x - i), v = Mathf.Clamp01(f.y - j), w = Mathf.Clamp01(f.z - k);
        float V(int a, int b, int c) { int n = Index(i + a, j + b, k + c); return what == 0 ? Sdf(n) : shape[n] + dent[n]; }
        float x00 = Mathf.Lerp(V(0, 0, 0), V(1, 0, 0), u), x10 = Mathf.Lerp(V(0, 1, 0), V(1, 1, 0), u);
        float x01 = Mathf.Lerp(V(0, 0, 1), V(1, 0, 1), u), x11 = Mathf.Lerp(V(0, 1, 1), V(1, 1, 1), u);
        return Mathf.Lerp(Mathf.Lerp(x00, x10, v), Mathf.Lerp(x01, x11, v), w);
    }

    // first solid point along a ray (local space), or -1
    public float March(Vector3 o, Vector3 d, float maxT)
    {
        float step = h * 0.5f;
        for (float t = 0f; t < maxT; t += step) if (Sample(o + d * t) < 0f) return t;
        return -1f;
    }

    // ---------------------------------------------------------------- damage
    void Bounds(Vector3 lo, Vector3 hi, out int i0, out int i1, out int j0, out int j1, out int k0, out int k1)
    {
        i0 = Mathf.Clamp(Mathf.FloorToInt((lo.x - min.x) / h), 0, nx - 1); i1 = Mathf.Clamp(Mathf.CeilToInt((hi.x - min.x) / h), 0, nx - 1);
        j0 = Mathf.Clamp(Mathf.FloorToInt((lo.y - min.y) / h), 0, ny - 1); j1 = Mathf.Clamp(Mathf.CeilToInt((hi.y - min.y) / h), 0, ny - 1);
        k0 = Mathf.Clamp(Mathf.FloorToInt((lo.z - min.z) / h), 0, nz - 1); k1 = Mathf.Clamp(Mathf.CeilToInt((hi.z - min.z) / h), 0, nz - 1);
    }

    // take away a tapered tube from a to b (a ball if a == b). ragged 0..1 roughens the edge.
    // Fills `removed` with the local positions of solid samples that were taken away (for flying chunks).
    public int CarveTube(Vector3 a, Vector3 b, float ra, float rb, float ragged, List<Vector3> removed)
    {
        float r = Mathf.Max(ra, rb) * (1f + ragged);
        Bounds(Vector3.Min(a, b) - Vector3.one * r, Vector3.Max(a, b) + Vector3.one * r, out int i0, out int i1, out int j0, out int j1, out int k0, out int k1);
        long cells = (long)(i1 - i0 + 1) * (j1 - j0 + 1) * (k1 - k0 + 1);
        int count, lo, hi;
        if (cells > 800)
        {
            // big: a Burst job (copying the grid in and out costs less than the work saved)
            var job = new CarveTubeJob
            {
                carve = new NativeArray<float>(carve, Allocator.TempJob), shape = new NativeArray<float>(shape, Allocator.TempJob), dent = new NativeArray<float>(dent, Allocator.TempJob),
                min = min, h = h, nx = nx, ny = ny, nz = nz, i0 = i0, i1 = i1, j0 = j0, j1 = j1, k0 = k0, k1 = k1,
                a = a, b = b, ra = ra, rb = rb, ragged = ragged,
                tough = tough != null ? new NativeArray<float>(tough, Allocator.TempJob) : new NativeArray<float>(1, Allocator.TempJob), hasTough = tough != null,
                picked = new NativeArray<Vector3>(64, Allocator.TempJob), outs = new NativeArray<int>(3, Allocator.TempJob)
            };
            job.Run();
            job.carve.CopyTo(carve); job.tough.Dispose();
            count = job.outs[0]; lo = job.outs[1]; hi = job.outs[2];
            if (removed != null) for (int q = 0; q < Mathf.Min(count, 64); q++) removed.Add(job.picked[q]);
            job.carve.Dispose(); job.shape.Dispose(); job.dent.Dispose(); job.picked.Dispose(); job.outs.Dispose();
        }
        else
        {
            Vector3 ab = b - a; float L = ab.sqrMagnitude; count = 0; lo = int.MaxValue; hi = -1;
            for (int k = k0; k <= k1; k++)
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        Vector3 p = Pos(i, j, k);
                        float t = L > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / L) : 0f;
                        float rr = Mathf.Lerp(ra, rb, t) * (1f + ragged * (Noise(p * 30f) - 0.5f) * 0.7f);
                        float val = rr - (p - (a + ab * t)).magnitude;
                        int n = Index(i, j, k);
                        if (tough != null && val > 0f) val /= tough[n];   // toughened skin: cuts go half as deep (2x)
                        bool was = Sdf(n) < 0f;
                        if (val > carve[n]) { carve[n] = val; if (j < lo) lo = j; if (j > hi) hi = j; }
                        if (was && Sdf(n) >= 0f) { count++; if (removed != null) removed.Add(p); }
                    }
        }
        if (count > 0) MarkDirty(lo, hi);
        if (hi >= lo) NoteHurt(i0, i1, j0, j1, k0, k1);
        return count;
    }

    // take away everything on the side of the plane the normal points to (a Burst job: it covers the whole part)
    public int CarvePlane(Vector3 point, Vector3 normal, float ragged, List<Vector3> removed)
    {
        var job = new CarvePlaneJob
        {
            carve = new NativeArray<float>(carve, Allocator.TempJob), shape = new NativeArray<float>(shape, Allocator.TempJob), dent = new NativeArray<float>(dent, Allocator.TempJob),
            min = min, h = h, nx = nx, ny = ny, nz = nz, point = point, normal = normal, ragged = ragged,
            picked = new NativeArray<Vector3>(64, Allocator.TempJob), outs = new NativeArray<int>(3, Allocator.TempJob)
        };
        job.Run();
        job.carve.CopyTo(carve);
        int count = job.outs[0];
        if (removed != null) for (int q = 0; q < Mathf.Min(count, 64); q++) removed.Add(job.picked[q]);
        if (count > 0) MarkDirty(job.outs[1], job.outs[2]);
        job.carve.Dispose(); job.shape.Dispose(); job.dent.Dispose(); job.picked.Dispose(); job.outs.Dispose();
        return count;
    }

    // Runs each wound job once on a copy of this grid and throws the result away. In the editor, Burst compiles a job
    // the first time it's used, which can freeze the game for a moment (the first limb coming off). Doing it once
    // while the game starts moves that wait to the start. Nothing on the grid changes. (In a built game Burst is
    // compiled ahead of time and this costs almost nothing.)
    public void WarmJobs()
    {
        using var perf = PerfLog.Section("Warm up wound jobs (once, at start)");
        var plane = new CarvePlaneJob
        {
            carve = new NativeArray<float>(carve, Allocator.TempJob), shape = new NativeArray<float>(shape, Allocator.TempJob), dent = new NativeArray<float>(dent, Allocator.TempJob),
            min = min, h = h, nx = nx, ny = ny, nz = nz, point = min, normal = Vector3.up, ragged = 0f,
            picked = new NativeArray<Vector3>(64, Allocator.TempJob), outs = new NativeArray<int>(3, Allocator.TempJob)
        };
        plane.Run();
        plane.carve.Dispose(); plane.shape.Dispose(); plane.dent.Dispose(); plane.picked.Dispose(); plane.outs.Dispose();
        var tube = new CarveTubeJob
        {
            carve = new NativeArray<float>(carve, Allocator.TempJob), shape = new NativeArray<float>(shape, Allocator.TempJob), dent = new NativeArray<float>(dent, Allocator.TempJob),
            min = min, h = h, nx = nx, ny = ny, nz = nz, i0 = 0, i1 = nx - 1, j0 = 0, j1 = ny - 1, k0 = 0, k1 = nz - 1,
            a = min, b = min, ra = h, rb = h, ragged = 0f,
            tough = new NativeArray<float>(1, Allocator.TempJob), hasTough = false,
            picked = new NativeArray<Vector3>(64, Allocator.TempJob), outs = new NativeArray<int>(3, Allocator.TempJob)
        };
        tube.Run();
        tube.carve.Dispose(); tube.shape.Dispose(); tube.dent.Dispose(); tube.tough.Dispose(); tube.picked.Dispose(); tube.outs.Dispose();
        SliceCounts();
    }

    // soak paint in around a point: blood (what 0) or bruising (what 1)
    // (Works in paint cells, row by row, and only visits the cells inside the ball: a big wound on the chest used to
    // walk every cell of a box round it doing vector maths on each, hundreds of thousands of them, and froze the game
    // for a moment on every big hit.)
    public void Soak(Vector3 c, float radius, float amount, int what = 0)
    {
        radius = Mathf.Max(radius, PaintCell * 0.9f);
        Vector3 lo = (c - Vector3.one * radius - min) / PaintCell, hi = (c + Vector3.one * radius - min) / PaintCell;
        int i0 = Mathf.Max(0, Mathf.FloorToInt(lo.x)), i1 = Mathf.Min(px - 1, Mathf.CeilToInt(hi.x));
        int j0 = Mathf.Max(0, Mathf.FloorToInt(lo.y)), j1 = Mathf.Min(py - 1, Mathf.CeilToInt(hi.y));
        int k0 = Mathf.Max(0, Mathf.FloorToInt(lo.z)), k1 = Mathf.Min(pz - 1, Mathf.CeilToInt(hi.z));
        if (i1 < i0 || j1 < j0 || k1 < k0) return;
        if (what == 1) NoteBruise(i0, i1, j0, j1, k0, k1);
        if (what == 0) NoteBlood(i0, i1, j0, j1, k0, k1);
        // the centre and radius in paint cells
        float cx = (c.x - min.x) / PaintCell, cy = (c.y - min.y) / PaintCell, cz = (c.z - min.z) / PaintCell;
        float rc = radius / PaintCell, r2 = rc * rc, inv = 1f / r2, scale = amount * 255f;
        var pt = paint;
        for (int k = k0; k <= k1; k++)
        {
            float dz = k - cz, dz2 = dz * dz;
            if (dz2 >= r2) continue;
            for (int j = j0; j <= j1; j++)
            {
                float dy = j - cy, dyz = dy * dy + dz2;
                if (dyz >= r2) continue;
                // the run of this row that's inside the ball
                float span = Mathf.Sqrt(r2 - dyz);
                int a = Mathf.Max(i0, Mathf.CeilToInt(cx - span)), b = Mathf.Min(i1, Mathf.FloorToInt(cx + span));
                int row = px * (j + py * k);
                for (int i = a; i <= b; i++)
                {
                    float dx = i - cx, d2 = dx * dx + dyz;
                    if (d2 >= r2) continue;
                    int n = (row + i) * PaintStride + what;
                    int v = pt[n] + (int)(scale * (1f - d2 * inv) + 0.5f);
                    pt[n] = (byte)(v > 255 ? 255 : v);
                }
            }
        }
        paintDirty = true;
    }

    // push the surface in around a point (blunt hits): the skin stays skin, it just caves in
    public void Dent(Vector3 c, float radius, float depth)
    {
        Bounds(c - Vector3.one * radius, c + Vector3.one * radius, out int i0, out int i1, out int j0, out int j1, out int k0, out int k1);
        float r2 = radius * radius;
        for (int k = k0; k <= k1; k++)
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    float d2 = (Pos(i, j, k) - c).sqrMagnitude;
                    if (d2 >= r2) continue;
                    float f = 1f - d2 / r2;
                    int n = Index(i, j, k);
                    dent[n] = Mathf.Min(dent[n] + depth * f * f, 0.035f);
                }
        MarkDirty(j0, j1);
        NoteHurt(i0, i1, j0, j1, k0, k1);
    }

    // solid samples in each slice along the main axis (a Burst job: it covers the whole part)
    public int[] SliceCounts()
    {
        var job = new SliceJob
        {
            shape = new NativeArray<float>(shape, Allocator.TempJob), dent = new NativeArray<float>(dent, Allocator.TempJob), carve = new NativeArray<float>(carve, Allocator.TempJob),
            min = min, h = h, nx = nx, ny = ny, nz = nz, main = main, slices = new NativeArray<int>(Slices, Allocator.TempJob)
        };
        job.Run();
        var c = job.slices.ToArray();
        job.shape.Dispose(); job.dent.Dispose(); job.carve.Dispose(); job.slices.Dispose();
        return c;
    }

    // where along the main axis (0..1) it has been shot or blown nearly through, or -1
    public float BrokenAt(float keep = 0.15f)
    {
        var now = SliceCounts();
        float worst = 1f; int at = -1;
        for (int s = 1; s < Slices - 1; s++)
        {
            if (sliceFull[s] < 8) continue;
            float f = (float)now[s] / sliceFull[s];
            if (f < worst) { worst = f; at = s; }
        }
        return worst < keep ? (at + 0.5f) / Slices : -1f;
    }

    // smooth value noise, 0..1
    public static float Noise(Vector3 p)
    {
        Vector3 i = new Vector3(Mathf.Floor(p.x), Mathf.Floor(p.y), Mathf.Floor(p.z)), f = p - i;
        f = new Vector3(f.x * f.x * (3 - 2 * f.x), f.y * f.y * (3 - 2 * f.y), f.z * f.z * (3 - 2 * f.z));
        float H(float x, float y, float z) { float v = Mathf.Sin(x * 127.1f + y * 311.7f + z * 74.7f) * 43758.5453f; return v - Mathf.Floor(v); }
        float a = Mathf.Lerp(H(i.x, i.y, i.z), H(i.x + 1, i.y, i.z), f.x), b = Mathf.Lerp(H(i.x, i.y + 1, i.z), H(i.x + 1, i.y + 1, i.z), f.x);
        float c = Mathf.Lerp(H(i.x, i.y, i.z + 1), H(i.x + 1, i.y, i.z + 1), f.x), d = Mathf.Lerp(H(i.x, i.y + 1, i.z + 1), H(i.x + 1, i.y + 1, i.z + 1), f.x);
        return Mathf.Lerp(Mathf.Lerp(a, b, f.y), Mathf.Lerp(c, d, f.y), f.z);
    }

    // ---------------------------------------------------------------- the surface
    // Surface nets: one vertex per cell the surface passes through, joined into quads. Colour = the layer at that spot.
    // rebuild the whole surface now (in a Burst job). colour/fibre: your own colouring (the F3 layers), else what he's
    // made of
    public void Mesh(Mesh m, Bone id, System.Func<Vector3, Color> colour = null, System.Func<Vector3, Vector3> fibre = null)
    {
        SurfaceBuilder.Add(this, m, id, 0, ny, colour, fibre);
        SurfaceBuilder.Run();
        Rebuilt();
    }

    // walk outward from inside the body until reaching the skin (local), for hits that land on the smaller collider
    public Vector3 SurfaceFrom(Vector3 p, Vector3 outward)
    {
        for (int i = 0; i < 40 && Sample(p) < 0f; i++) p += outward * h * 0.5f;
        return p;
    }


    // the 12 edges of a cell, as pairs of corners (corner bits: x = 1, y = 2, z = 4)
}

// What he's made of under the skin (HumanAnatomy): skin, fat, muscle, bone with marrow, the skull and the brain.
// Alpha 1 = skin (the shader uses his skin tone), else rgb.
public static class Tissue
{
    public static readonly Color Fat = new Color(0.86f, 0.7f, 0.36f), Muscle = new Color(0.56f, 0.07f, 0.08f), Flesh = new Color(0.36f, 0.025f, 0.03f);
    public static readonly Color BoneWhite = new Color(0.89f, 0.85f, 0.74f), Marrow = new Color(0.45f, 0.08f, 0.06f);
    public const float Skin = 0.004f;

    public static Color Color(Bone id, Vector3 p, float depth, Prim main) => Color(id, p, depth, main, out _);
    public static Color Color(Bone id, Vector3 p, float depth, Prim main, out Vector3 fibre)
    {
        fibre = Vector3.zero;
        if (depth < Skin) return new Color(0, 0, 0, 1);
        Color c = Anatomy.Inside(id, p, depth, out fibre);
        c.a = 1f - Mathf.Clamp01((depth - Skin) / 0.002f);
        return c;
    }

    // the colour underneath at any point (also used for flying chunks)
    public static Color Inner(Bone id, Vector3 p, float depth, Prim main) => Anatomy.Inside(id, p, depth, out _);
}
