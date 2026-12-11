// The world: endless hills, valleys, mountains and caves, built of the same 20 cm cubes as the trees, rocks and
// buildings, so all of it breaks the same way. Made fresh from a seed: walk any way and it keeps going.
//
// The ground:
//  - 20 cm cubes in 16 m chunks (80 cubes a side). Each cube is grass, dirt, rock, cave rock or snow: grass on the
//    gentle tops, dirt under it, rock on the steep faces and deeper down, darker rock in the caves, snow up high.
//  - the land: rolling hills, wide valleys, now and then a mountain. Under it, winding tunnels and big caverns
//    (down to 44 m below; below that is solid bedrock), with a cave mouth opening to the surface here and there.
//  - chunks are made round you as you go (6 chunks, about 100 m, each way) and dropped behind you; the haze hides the
//    edge. The deep chunks (all underground) are only made close to you.
//  - a crater, a blast, a bullet: the cubes in it are knocked out and that chunk (and any next to it) is redrawn.
//    Every hole is remembered (as the hole, not the cubes), so ground you've dug into comes back as you left it.
// What grows on it (VoxelWorld objects, the same cubes; up to 5 chunks out):
//  - trees: broad leafy ones in the lowlands, pines higher up, thicker in the forests. Chop through a trunk and the
//    top falls as one piece.
//  - rocks and boulders, bushes under the trees, and tufts of tall grass (one cube each, drawn instanced, no colliders,
//    gone where the ground is blown away).
//
// Kept cheap:
//  - the heavy maths (the shape of the land, the cubes, the surface) runs as Burst jobs, many at once over all the
//    processor's cores; a few chunks start each frame, nearest first
//  - a chunk's faces are merged into the biggest flat rectangles of one kind of ground (like the walls): an open
//    field is a handful of triangles per terrace
//  - colliders are the chunk's own surface, baked on the job threads too
//  - only the chunks right round you keep their cubes in memory (for quick redraws when you dig); the rest are made
//    again from the seed and the holes if you dig into them
//  - trees and rocks are built one a frame
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

// a change to the ground: box 0 a hole (a ragged ellipsoid), 1 a box cleared (r: half its size), 2 a crater.
// A crater is worked out once, when it's made, column by column (VoxelTerrain.Crater): for every column of cubes
// round it, where the top of the ground was and where it is now (lower in the bowl and the cracks, higher on the
// rim and where debris landed). Those two heights, a pair of ints a column, are its grid (gx0, gz0: its corner in
// cubes; gw x gh columns; gridAt: where it starts in the grid array; grid: which one it is, on the main thread).
// r is then how far it reaches each way. fill: what's thrown up; rubble: bits of the surface mixed into it.
public struct TerrainEdit { public Vector3 at, r; public int box; public byte fill, rubble; public int gx0, gz0, gw, gh, gridAt, grid; }
public struct TerrainPath { public Vector2 a, b; public float w; }    // a trodden path painted on the ground: from a to b, w wide each side (a == b: a round patch)
// one corner of the ground's mesh, packed (see VoxelTerrain.VertexLayout): 20 bytes
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public struct TerrainVertex { public Vector3 pos; public sbyte nx, ny, nz, nw; public Color32 col; }

public class VoxelTerrain : MonoBehaviour
{
    public static VoxelTerrain Main;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Main = null; mat = null; grassMat = null; grassMesh = null; flowerMeshes = null; waterMat = null; waterMissing = false; }

    public const float Cell = VoxelWorld.H;    // one cube (the same as everything else)
    public const int CS = 80, S = CS + 2;      // cubes a chunk side, and with the one round it each way
    public const float Size = CS * Cell;       // 16 m
    public const int MinCY = -3;               // the lowest chunks (48 m down; bedrock from 44 m)
    const int DeepRadius = 2, KeepRadius = 2;

    [Tooltip("The same seed makes the same world")] public int seed = 1234;
    [Tooltip("How many chunks (16 m) out the ground is made")] public int viewChunks = 6;
    [Tooltip("How many chunks out trees, rocks and bushes grow")] public int growChunks = 5;
    [Tooltip("How many chunks (16 m) out the ground has colliders (further out it's only drawn; colliders are baked as you come near)")] public int colliderChunks = 4;
    [Tooltip("How far the grass is drawn (m)")] public float grassDistance = 40f;
    // the graphics settings (F2): how thick the grass grows on new ground (1 normal, 0 none), and hills casting shadows
    public static float GrassDensity = 1f;
    public static bool CornerShading = true;   // the dark corners where cubes meet, baked into the ground (off on MAX LOW)
    public static bool GroundShadows;
    public static void SetGroundShadows(bool on)
    {
        GroundShadows = on;
        if (Main == null) return;
        foreach (var ch in Main.chunks.Values)
            if (ch.go != null && ch.go.TryGetComponent<MeshRenderer>(out var r)) r.shadowCastingMode = Main.CastsShadow(ch) ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
    }
    [Tooltip("Distance haze: how far (m) until it's thick")] public float hazeDistance = 58f;
    public Color haze = new Color(0.55f, 0.6f, 0.66f);

    class Chunk
    {
        public Vector3Int c; public Vector3 origin;
        public byte[] d;              // its cubes (with the ring round it), kept only near you
        public bool dirty, generated, empty;
        public GameObject go; public Mesh mesh; public MeshCollider col;
        public int slot = -1;
        public bool hasCol, colBaking; public JobHandle colBake;   // its collider (only near you), and one being baked
        public Column column;         // the column it's in
        public int lod;               // the cube size it was drawn with: 1 (20 cm), 2 (40 cm) or 4 (80 cm); 0 not yet
        public bool queued;           // waiting in toMake
    }
    class Column
    {
        public Vector2Int c; public int lo, hi; public bool deep;
        public float low;   // the lowest the land in it goes (chunks wholly under it can't cast a shadow anyone sees)
        public int lod = 1; // the cube size its ground is drawn with: 1 close, 2 or 4 further off (see Detail)
        public bool solid = true;   // its trees, rocks and buildings have colliders (only close to you, see Detail)
        public readonly List<Chunk> chunks = new List<Chunk>();
        public bool grown; public readonly List<GameObject> things = new List<GameObject>();
        public Matrix4x4[] grass; public int grassN;
        public Matrix4x4[][] flowers;   // per flower colour
        public GameObject water; public Mesh waterMesh, iceMesh;
        public float mid;   // the land's height in its middle (where the grass is drawn round)
        public Color grassTint = Color.white; public MaterialPropertyBlock grassBlock;
        public readonly List<VoxelVillage.Piece> pieces = new List<VoxelVillage.Piece>();   // the village buildings standing in it
        public bool built;  // (they're put up the moment its ground is made)
        // its plants (trees, rocks, bushes, logs...): planned, then made on a worker thread; far off they're one merged
        // mesh, close (within the detail distance) the real voxel objects, swapped in all at once
        public readonly List<Sprout> plan = new List<Sprout>();
        public bool grassDone, working, farReady, shown, real, gone;
        public List<Plants.PlantShape> shapes;      // (kept while it's close enough to need the real ones)
        public GameObject far; public Mesh farMesh;
        public readonly List<GameObject> pending = new List<GameObject>(); public int realIdx;   // its lakes and rivers (only where the land dips under the water line)
    }
    readonly Dictionary<Vector3Int, Chunk> chunks = new Dictionary<Vector3Int, Chunk>();
    readonly Dictionary<Vector2Int, Column> cols = new Dictionary<Vector2Int, Column>();
    readonly List<TerrainEdit> edits = new List<TerrainEdit>();   // every hole ever made
    readonly List<int[]> craterGrids = new List<int[]>();          // every crater's grid (TerrainEdit.grid)
    // how much each kind of ground gives way (Matter.GroundK: soil 1, asphalt about half, rock a third), for the jobs
    NativeArray<float> groundK; NativeArray<byte> groundMat;   // (and what each is: Matter.M, for the shader's look)
    // which holes reach into each column (so a new chunk only looks at the ones near it, however many there are)
    readonly Dictionary<Vector2Int, List<int>> editCols = new Dictionary<Vector2Int, List<int>>();
    void AddEdit(TerrainEdit e)
    {
        int idx = edits.Count;
        edits.Add(e);
        Vector3 r = ChunkJob.Reach(e) + Vector3.one * Cell;   // (as far as Touches reaches)
        for (int cz = Mathf.FloorToInt((e.at.z - r.z) / Size); cz <= Mathf.FloorToInt((e.at.z + r.z) / Size); cz++)
            for (int cx = Mathf.FloorToInt((e.at.x - r.x) / Size); cx <= Mathf.FloorToInt((e.at.x + r.x) / Size); cx++)
            {
                var key = new Vector2Int(cx, cz);
                if (!editCols.TryGetValue(key, out var list)) editCols[key] = list = new List<int>();
                list.Add(idx);
            }
    }

    // the cubes kept for chunks near you, handed back and reused (each is half a megabyte: made fresh and thrown away
    // as you walked, they kept the garbage collector busy)
    static readonly Stack<byte[]> spareCubes = new Stack<byte[]>();
    static byte[] TakeCubes() => spareCubes.Count > 0 ? spareCubes.Pop() : new byte[S * S * S];
    static void GiveCubes(Chunk ch) { if (ch.d == null) return; if (spareCubes.Count < 48) spareCubes.Push(ch.d); ch.d = null; }

    // the ground's vertices, packed: position, normal (8 bits a direction) and colour (8 bits a channel), 20 bytes
    // instead of 40, so half as much to send to the graphics card for each chunk
    static readonly UnityEngine.Rendering.VertexAttributeDescriptor[] VertexLayout =
    {
        new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.Position, UnityEngine.Rendering.VertexAttributeFormat.Float32, 3),
        new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.Normal, UnityEngine.Rendering.VertexAttributeFormat.SNorm8, 4),
        new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.Color, UnityEngine.Rendering.VertexAttributeFormat.UNorm8, 4),
    };
    static readonly Bounds ChunkBounds = new Bounds(Vector3.one * (Size * 0.5f), Vector3.one * (Size + 2f * Cell));
    readonly List<Chunk> colPending = new List<Chunk>();
    readonly List<Chunk> toMake = new List<Chunk>();
    Transform root;

    // ------------------------------------------------------------------ making it
    public static VoxelTerrain Create(int seed)
    {
        var go = new GameObject("World");
        var t = go.AddComponent<VoxelTerrain>();
        t.seed = seed; t.root = go.transform;
        Main = t;
        Shader.SetGlobalVector("_HL_Fog", new Vector4(t.haze.r, t.haze.g, t.haze.b, 1f / Mathf.Max(5f, t.hazeDistance)));
        // the ground round the start, made right now (so he has something to stand on)
        t.spawn = t.FindSpawn();
        t.detailCol = ColumnOf(t.spawn);
        t.Stream(t.spawn, 2, true);
        return t;
    }

    Vector3 spawn;
    public Vector3 SpawnPoint() => spawn;
    // where to start him: on the ground near the middle, not in a cave mouth
    Vector3 FindSpawn()
    {
        if (CityMap.On) return CityMap.Current.spawn;   // (the city: a sidewalk downtown)
        // (out in a spiral, up to about 2.5 km, for a friendly place: not the sea, the peaks, the snow or the desert)
        for (int r = 0; r < 700; r++)
        {
            float a = r * 2.4f, d = r * 3.6f;
            float x = Mathf.Cos(a) * d, z = Mathf.Sin(a) * d;
            var b = Gen.BiomeAt(x, z, seed);
            if (r < 650 && !(b == Gen.Biome.Meadow || b == Gen.Biome.Forest || b == Gen.Biome.Woodland || b == Gen.Biome.Cherry || b == Gen.Biome.Savanna || b == Gen.Biome.Taiga || b == Gen.Biome.Bluewood)) continue;
            float h = Gen.Height(x, z, seed);
            if (Gen.WaterAt(x, z, seed, h - 0.8f) > h - 0.8f) continue;   // (not in a lake or river, low or high)
            if (Gen.Slope(x, z, seed, h) > 0.7f) continue;                    // (not halfway up a cliff)
            if (Gen.Density(x, h - 0.6f, z, seed, h) > 0.3f && Gen.Density(x, h - 2f, z, seed, h) > 0.5f) return new Vector3(x, Top(h) + 0.05f, z);
        }
        return new Vector3(0f, Top(Gen.Height(0f, 0f, seed)) + 0.05f, 0f);
    }
    // the land's height (the smooth one the cubes are cut from)
    public float Height(Vector3 at) => Gen.Height(at.x, at.z, seed);
    // the top of the cubes where the land is h high (a cube is ground when its middle is under the land)
    public static float Top(float h) => (Mathf.Floor(h / Cell - 0.5f) + 1f) * Cell;

    // every job still running, finished (before the city's data they read is freed)
    public void CompleteJobs()
    {
        foreach (var s in slots) { s.job.Complete(); s.bake.Complete(); }
        foreach (var ch in colPending) if (ch.colBaking) ch.colBake.Complete();
    }
    void OnDestroy()
    {
        foreach (var ch in colPending) if (ch.colBaking) { ch.colBake.Complete(); ch.colBaking = false; }
        foreach (var s in slots) s.Dispose();
        if (groundK.IsCreated) { groundK.Dispose(); groundMat.Dispose(); }
        if (Main == this) { Main = null; Shader.SetGlobalVector("_HL_Fog", Vector4.zero); }
    }

    Vector3 Centre() { var c = Camera.main; return c != null ? c.transform.position : spawn; }

    float tidyT;
    void Update()
    {
        using var perf = PerfLog.Time(this, "Update");
        Shader.SetGlobalVector("_HL_Fog", new Vector4(haze.r, haze.g, haze.b, 1f / Mathf.Max(5f, hazeDistance)));
        Finish(0);
        Stream(Centre(), viewChunks, false);
        Detail();
        Launch(6);
        Colliders(6);
        JobHandle.ScheduleBatchedJobs();   // (start them now, not at Unity's next sync point)
        Grow(1);
        DrawGrass();
        // once a second: chunks you've walked away from let go of their cubes
        tidyT -= Time.deltaTime;
        if (tidyT <= 0f)
        {
            tidyT = 1f;
            Vector3 at = Centre();
            int ccx = Mathf.FloorToInt(at.x / Size), ccz = Mathf.FloorToInt(at.z / Size);
            int pcy = Mathf.FloorToInt(at.y / Size);
            foreach (var ch in chunks.Values)
                if (ch.d != null && ch.slot < 0 && (Mathf.Abs(ch.c.x - ccx) > KeepRadius + 1 || Mathf.Abs(ch.c.z - ccz) > KeepRadius + 1 || Mathf.Abs(ch.c.y - pcy) > 2)) GiveCubes(ch);
        }
    }

    void LateUpdate()
    {
        // chunks dug into this frame: redrawn now, all at once over the job threads
        bool any = false;
        foreach (var ch in chunks.Values) if (ch.dirty && ch.slot < 0 && ch.generated) { any = true; break; }
        if (!any) return;
        using var perf = PerfLog.Time(this, "Redraw");
        redraw.Clear();
        foreach (var ch in chunks.Values) if (ch.dirty && ch.slot < 0 && ch.generated) redraw.Add(ch);
        foreach (var ch in redraw) { ch.dirty = false; Begin(ch, -1, true); }
        // (not waited for: it used to hold the whole frame up for every bullet hole and blast until the chunk was redrawn
        // and its collider baked. Now it's done on the job threads and shows next frame.)
        JobHandle.ScheduleBatchedJobs();
    }
    readonly List<Chunk> redraw = new List<Chunk>();

    // colliders for the ground near you that hasn't got one (made far away it was only drawn): baked on the job
    // threads, up to n started a frame, put on when they're done
    void Colliders(int n)
    {
        for (int i = colPending.Count - 1; i >= 0; i--)
        {
            var ch = colPending[i];
            if (!ch.colBaking) { colPending.RemoveAt(i); continue; }   // (its column was dropped, or its mesh was redone)
            if (!ch.colBake.IsCompleted) continue;
            ch.colBake.Complete(); ch.colBaking = false; colPending.RemoveAt(i);
            if (ch.col != null && ch.mesh != null) { ch.col.sharedMesh = null; ch.col.sharedMesh = ch.mesh; ch.hasCol = true; }
        }
        Vector3 at = Centre();
        int ccx = Mathf.FloorToInt(at.x / Size), ccz = Mathf.FloorToInt(at.z / Size), R = colliderChunks;
        // nearest first, ring by ring (running at Speed's 10x, the ground just ahead is the one that matters)
        for (int ring = 0; ring <= R && n > 0; ring++)
          for (int dz = -ring; dz <= ring && n > 0; dz++)
            for (int dx = -ring; dx <= ring && n > 0; dx++)
            {
                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != ring) continue;
                if (!cols.TryGetValue(new Vector2Int(ccx + dx, ccz + dz), out var col)) continue;
                foreach (var ch in col.chunks)
                {
                    if (n <= 0) break;
                    if (ch.hasCol || ch.colBaking || ch.slot >= 0 || !ch.generated || ch.empty || ch.mesh == null || ch.col == null) continue;
                    ch.colBake = new BakeJob { mesh = ch.mesh.GetEntityId() }.Schedule();
                    ch.colBaking = true; colPending.Add(ch); n--;
                }
            }
    }
    bool ColliderNear(Chunk ch)
    {
        Vector3 at = Centre();
        int ccx = Mathf.FloorToInt(at.x / Size), ccz = Mathf.FloorToInt(at.z / Size);
        return Mathf.Abs(ch.c.x - ccx) <= colliderChunks && Mathf.Abs(ch.c.z - ccz) <= colliderChunks;
    }

    // ------------------------------------------------------------------ detail by distance
    // Ground further off is drawn with bigger cubes: 20 cm close, 40 cm further out, 80 cm far away (a quarter or a
    // sixteenth of the faces). Its edges always close up (each chunk draws its own sides, see ChunkJob.Faces), so where
    // a coarse chunk meets a finer one there's a small step, never a gap. Only close by do the trees, rocks and
    // buildings have colliders, and only the ground near you (and on the surface) casts hill shadows.
    // Worked out again each time you cross into another column; a chunk changing detail is made again on the job
    // threads, nearest first, and keeps its old look until the new one is ready.
    const int SolidRing = 2;        // columns out that trees, rocks and buildings have colliders (at least 32 m all round)
    const int ShadowRing = 3;       // columns out that the ground casts hill shadows
    int FineRing => Mathf.Max(3, Mathf.CeilToInt(grassDistance / Size));   // full detail at least as far as the grass grows
    Vector2Int detailCol;
    static Vector2Int ColumnOf(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / Size), Mathf.FloorToInt(p.z / Size));
    int Ring(Column col) => Mathf.Max(Mathf.Abs(col.c.x - detailCol.x), Mathf.Abs(col.c.y - detailCol.y));
    // the cube size a column's ground should have (now: had, so it doesn't flick back and forth on the line)
    int WantLod(Column col, int now)
    {
        int r = Ring(col), fine = FineRing, mid = fine + 3;
        if (col.deep) return 1;
        if (now == 1) return r <= fine + 1 ? 1 : r <= mid ? 2 : 4;
        if (now == 2) return r <= fine ? 1 : r <= mid + 1 ? 2 : 4;
        if (now == 4) return r <= fine ? 1 : r <= mid ? 2 : 4;
        return r <= fine ? 1 : r <= mid ? 2 : 4;
    }
    bool CastsShadow(Chunk ch)
    {
        if (!GroundShadows) return false;
        var col = ch.column;
        if (col == null) return true;
        if (ch.origin.y + Size < col.low - 1f) return false;   // all of it under the land: the sun never sees it
        return Ring(col) <= ShadowRing;
    }
    void Detail()
    {
        var c = ColumnOf(Centre());
        if (c != detailCol) MoveDetail(c);
        // chunks that changed detail while they were being made: again, once they're free
        for (int i = relodLater.Count - 1; i >= 0; i--)
        {
            var ch = relodLater[i];
            if (ch.slot >= 0) continue;
            relodLater.RemoveAt(i);
            if (chunks.TryGetValue(ch.c, out var cur) && cur == ch && !ch.column.gone && ch.column.lod != ch.lod) Requeue(ch);
        }
        // trees, rocks and buildings getting or losing their colliders: a millisecond or two's worth a frame, the ones
        // getting them first, nearest first (the nearest of those is still a column away from you)
        if (solidAt < solidQueue.Count)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (solidAt < solidQueue.Count && clock.ElapsedTicks < GrowTicks / 2)
            {
                var (col, v) = solidQueue[solidAt++];
                if (v != null && !col.gone) v.SetSolid(col.solid);
            }
            if (solidAt >= solidQueue.Count) { solidQueue.Clear(); solidAt = 0; }
        }
    }
    readonly List<Chunk> relodLater = new List<Chunk>();
    readonly List<(Column col, VoxelWorld v)> solidQueue = new List<(Column, VoxelWorld)>(); int solidAt;
    readonly List<Column> solidCols = new List<Column>();
    void MoveDetail(Vector2Int c)
    {
        detailCol = c;
        solidCols.Clear();
        foreach (var col in cols.Values)
        {
            // its ground's cube size
            int lod = WantLod(col, col.lod);
            if (lod != col.lod)
            {
                col.lod = lod;
                foreach (var ch in col.chunks)
                {
                    if (!ch.generated || ch.lod == lod) continue;
                    if (ch.empty && (ch.lod == 1 || lod > ch.lod)) continue;   // (empty stays empty: only coarse could have missed a few cubes)
                    Requeue(ch);
                }
            }
            // its colliders
            if (col.solid != (Ring(col) <= SolidRing)) { col.solid = !col.solid; solidCols.Add(col); }
            // hill shadows
            if (GroundShadows)
                foreach (var ch in col.chunks)
                    if (ch.go != null && ch.go.TryGetComponent<MeshRenderer>(out var mr))
                    {
                        var want = CastsShadow(ch) ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                        if (mr.shadowCastingMode != want) mr.shadowCastingMode = want;
                    }
        }
        // colliders on before off, nearest first (running fast, what's ahead matters). What was still waiting from
        // last time stays in the list (each object takes its column's latest say when its turn comes).
        solidCols.Sort((a, b) => a.solid != b.solid ? (a.solid ? -1 : 1) : Ring(a).CompareTo(Ring(b)));
        var rest = new List<(Column, VoxelWorld)>();
        for (int i = solidAt; i < solidQueue.Count; i++) rest.Add(solidQueue[i]);
        solidQueue.Clear(); solidAt = 0;
        foreach (var col in solidCols)
        {
            foreach (var g in col.things) if (g != null && g.TryGetComponent<VoxelWorld>(out var v)) solidQueue.Add((col, v));
            foreach (var g in col.pending) if (g != null && g.TryGetComponent<VoxelWorld>(out var v)) solidQueue.Add((col, v));
        }
        solidQueue.AddRange(rest);
    }
    void Requeue(Chunk ch)
    {
        if (ch.queued) return;
        if (ch.slot >= 0) { if (!relodLater.Contains(ch)) relodLater.Add(ch); return; }
        ch.queued = true; toMake.Add(ch); needSort = true;
    }

    // which columns there should be round a point: new ones queued, far ones dropped; the deep chunks of the ones close by
    readonly List<Vector2Int> drop = new List<Vector2Int>();
    void Stream(Vector3 at, int radius, bool now)
    {
        int ccx = Mathf.FloorToInt(at.x / Size), ccz = Mathf.FloorToInt(at.z / Size);
        for (int dz = -radius; dz <= radius; dz++)
            for (int dx = -radius; dx <= radius; dx++)
            {
                if (dx * dx + dz * dz > radius * radius + radius) continue;
                var key = new Vector2Int(ccx + dx, ccz + dz);
                if (!cols.TryGetValue(key, out var col)) col = AddColumn(key);
                if (!col.deep && Mathf.Abs(dx) <= DeepRadius && Mathf.Abs(dz) <= DeepRadius) AddDeep(col);
            }
        drop.Clear();
        int far = radius + 2;
        foreach (var kv in cols) { int dx = kv.Key.x - ccx, dz = kv.Key.y - ccz; if (dx * dx + dz * dz > far * far + far) drop.Add(kv.Key); }
        foreach (var k in drop) RemoveColumn(k);
        if (now) { while (toMake.Count > 0 || Busy()) { Launch(slots.Length); Finish(2); } }
        // nearest first (sorted again only when there's something new or he's moved a fair way)
        // (only when chunks were added: taking them off the front doesn't change the order, and it used to sort every frame)
        if (toMake.Count > 1 && (needSort || (at - sortedAt).sqrMagnitude > 64f))
        {
            sortFrom = at; sortedAt = at; needSort = false;
            toMake.Sort(ByDistance);
        }
    }
    static Vector3 sortFrom; Vector3 sortedAt = new Vector3(1e9f, 0f, 0f); bool needSort;
    static readonly System.Comparison<Chunk> ByDistance = (a, b) => (a.origin - sortFrom).sqrMagnitude.CompareTo((b.origin - sortFrom).sqrMagnitude);

    Column AddColumn(Vector2Int key)
    {
        var col = new Column { c = key };
        // how low and high the land in it goes (a few samples, plus room for the bumps between them)
        float top = -1e9f, low = 1e9f;
        for (int k = 0; k < 25; k++)
        {
            float x = (key.x + (k % 5) * 0.25f) * Size, z = (key.y + (k / 5) * 0.25f) * Size;
            float h = Gen.Height(x, z, seed); top = Mathf.Max(top, h); low = Mathf.Min(low, h);
        }
        // (room above for the sharp peaks and crags between the samples)
        col.hi = Mathf.FloorToInt((top + 4f + (top - low) * 0.35f) / Size);
        col.mid = (top + low) * 0.5f;
        // the villages here: every building whose ground reaches into this column has its ground cleared now, before
        // the chunks are made (so they come out flat where it stands, instead of being cut flat after they show), and
        // the buildings standing in this column are noted, to go up as soon as its ground is made
        VoxelVillage.Near(key.x * Size, key.y * Size, (key.x + 1) * Size, (key.y + 1) * Size, seed, spawn, colVillages);
        foreach (var v in colVillages)
            foreach (var pc in v.pieces)
            {
                if (!VoxelBlueprint.ClearArea(VoxelBlueprint.Get(pc.bp), pc.at, pc.turns, pc.floor, out Vector3 bm, out Vector3 bh)) continue;
                if (bm.x + bh.x < key.x * Size - 1f || bm.x - bh.x > (key.x + 1) * Size + 1f || bm.z + bh.z < key.y * Size - 1f || bm.z - bh.z > (key.y + 1) * Size + 1f) continue;
                PreClear(bm, bh);
                if (Mathf.FloorToInt(pc.at.x / Size) == key.x && Mathf.FloorToInt(pc.at.z / Size) == key.y) col.pieces.Add(pc);
            }
        col.lo = Mathf.Max(MinCY, Mathf.FloorToInt((low - 8f) / Size));   // the surface and a little under it (caves open there)
        col.low = low;
        col.lod = WantLod(col, 0); col.solid = Ring(col) <= SolidRing;   // (how far it is from you decides how it's made)
        for (int y = col.lo; y <= col.hi; y++) AddChunk(col, y);
        cols[key] = col;
        // (water: by the lakes and rivers, or up on the desert plateau where the high rivers run)
        if (low < Gen.Water + 3f) MakeWater(col);
        else if (low < Gen.HighWater + 1f && top > Gen.HighWater - 6f)
        {
            var cb = Gen.BiomeAt((key.x + 0.5f) * Size, (key.y + 0.5f) * Size, seed);
            if (cb == Gen.Biome.Badlands || cb == Gen.Biome.Mesa) MakeWater(col);
        }
        return col;
    }
    readonly List<VoxelVillage.Village> colVillages = new List<VoxelVillage.Village>();
    // a building's box of ground, remembered as cleared before the ground is made (once: the same box from the next
    // column over is already there)
    void PreClear(Vector3 at, Vector3 r)
    {
        if (editCols.TryGetValue(new Vector2Int(Mathf.FloorToInt(at.x / Size), Mathf.FloorToInt(at.z / Size)), out var here))
            foreach (int i in here) { var old = edits[i]; if (old.box == 1 && old.at == at && old.r == r) return; }
        AddEdit(new TerrainEdit { at = at, r = r, box = 1 });
        // (any of its chunks made already are made again with it)
        Vector3 lo = at - r * 1.25f - Vector3.one * Cell * 2f, hi = at + r * 1.25f + Vector3.one * Cell * 2f;
        for (int cz = Mathf.FloorToInt(lo.z / Size); cz <= Mathf.FloorToInt(hi.z / Size); cz++)
            for (int cy = Mathf.FloorToInt(lo.y / Size); cy <= Mathf.FloorToInt(hi.y / Size); cy++)
                for (int cx = Mathf.FloorToInt(lo.x / Size); cx <= Mathf.FloorToInt(hi.x / Size); cx++)
                    if (chunks.TryGetValue(new Vector3Int(cx, cy, cz), out var ch) && (ch.generated || ch.slot >= 0))
                    {
                        if (ch.d != null) Apply(ch.d, ch.origin, edits[edits.Count - 1]);
                        ch.dirty = true;
                    }
    }

    void AddDeep(Column col)
    {
        col.deep = true;
        for (int y = MinCY; y < col.lo; y++) AddChunk(col, y);
    }
    void AddChunk(Column col, int y)
    {
        var c = new Vector3Int(col.c.x, y, col.c.y);
        var ch = new Chunk { c = c, origin = new Vector3(c.x, c.y, c.z) * Size, column = col, queued = true };
        chunks[c] = ch; col.chunks.Add(ch); toMake.Add(ch); needSort = true;
    }

    void RemoveColumn(Vector2Int key)
    {
        var col = cols[key];
        foreach (var ch in col.chunks)
        {
            if (ch.slot >= 0) { slots[ch.slot].job.Complete(); slots[ch.slot].bake.Complete(); slots[ch.slot].Free(); ch.slot = -1; }
            if (ch.colBaking) { ch.colBake.Complete(); ch.colBaking = false; }   // (before its mesh goes)
            GiveCubes(ch);
            if (ch.go != null) Destroy(ch.go);
            if (ch.mesh != null) Destroy(ch.mesh);
            chunks.Remove(ch.c); toMake.Remove(ch);
        }
        foreach (var g in col.things) if (g != null) Destroy(g);
        foreach (var g in col.pending) if (g != null) Destroy(g);
        if (col.far != null) Destroy(col.far);
        if (col.farMesh != null) Destroy(col.farMesh);
        col.gone = true;   // (a worker still making its plants: what it hands back is thrown away)
        if (col.water != null) Destroy(col.water);
        if (col.waterMesh != null) Destroy(col.waterMesh);
        if (col.iceMesh != null) Destroy(col.iceMesh);
        cols.Remove(key);
    }

    // ------------------------------------------------------------------ the water
    // A flat surface at the water line over every 2 m of the column where the land (as it was made, before any
    // digging) dips under it: so a lake or river fills, but a hole you dig or a cave doesn't. Two water lines: the
    // lakes and rivers (Gen.Water), and the desert's high rivers on the plateau (Gen.HighWater). Rows of wet squares
    // at one level are joined into strips. They reach a little under the banks (the banks hide them), and the shader
    // fades them out at the shore.
    // Waterfalls: where a high river's edge looks out over a drop (the canyon rim), the water goes on over it: from
    // there outward, a hanging sheet down every cliff and a thin flow across every ledge, until it reaches the river
    // in the canyon (or the land rises again).
    static Material waterMat; static bool waterMissing;
    public static Material WaterMaterial()
    {
        if (waterMat != null || waterMissing) return waterMat;
        var sh = Shader.Find("Human/Water");
        if (sh == null) { waterMissing = true; Debug.LogWarning("Human/Water shader not found: put HumanWater.shader in Assets/Resources/Shaders"); return null; }
        waterMat = new Material(sh) { name = "Water" };
        return waterMat;
    }
    const float WStep = 2f;
    void MakeWater(Column col)
    {
        var m = WaterMaterial();
        if (m == null) return;
        const int N = (int)(Size / WStep);   // squares across
        const int W = N + 3;                 // corners, with a ring of squares round the column
        float bx = col.c.x * Size, bz = col.c.y * Size;
        var h = new float[W * W];
        for (int k = 0; k < W; k++) for (int i = 0; i < W; i++) h[i + W * k] = Gen.Height(bx + (i - 1) * WStep, bz + (k - 1) * WStep, seed);
        // each square (and the ring round it): its lowest corner and its water line (or none)
        const int Q = N + 2;
        var lvl = new float[Q * Q]; var low = new float[Q * Q];
        for (int k = 0; k < Q; k++)
            for (int i = 0; i < Q; i++)
            {
                float lo = Mathf.Min(Mathf.Min(h[i + W * k], h[i + 1 + W * k]), Mathf.Min(h[i + W * (k + 1)], h[i + 1 + W * (k + 1)]));
                low[i + Q * k] = lo;
                float wl = Gen.WaterAt(bx + (i - 0.5f) * WStep, bz + (k - 0.5f) * WStep, seed, lo);
                lvl[i + Q * k] = wl > lo + 0.1f ? wl : float.NaN;
                // (frozen over in the frozen lands: ice, a hand higher so it covers the shore's edge)
                if (!float.IsNaN(lvl[i + Q * k]) && wl < Gen.HighWater - 1f && Gen.Frozen(Gen.BiomeAt(bx + (i - 0.5f) * WStep, bz + (k - 0.5f) * WStep, seed))) lvl[i + Q * k] = wl + IceLift;
            }
        var verts = new List<Vector3>(); var tris = new List<int>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>();
        var iceV = new List<Vector3>();
        // the surfaces (the column's own squares), a strip per run of one level
        for (int k = 0; k < N; k++)
        {
            int run = -1; float runL = 0f;
            for (int i = 0; i <= N; i++)
            {
                float L = i < N ? lvl[i + 1 + Q * (k + 1)] : float.NaN;
                bool same = run >= 0 && !float.IsNaN(L) && L == runL;
                if (run >= 0 && !same)
                {
                    bool ice = runL > Gen.Water + IceLift * 0.5f && runL < Gen.Water + IceLift * 1.5f;
                    Flat(verts, tris, norms, uvs, new Vector3(run * WStep, runL, k * WStep), new Vector3(i * WStep, runL, (k + 1) * WStep), ice ? 0.25f : 0f);
                    if (ice) { iceV.Add(new Vector3(run * WStep, runL, k * WStep)); iceV.Add(new Vector3(run * WStep, runL, (k + 1) * WStep)); iceV.Add(new Vector3(i * WStep, runL, (k + 1) * WStep)); iceV.Add(new Vector3(i * WStep, runL, k * WStep)); }
                    run = -1;
                }
                if (run < 0 && !float.IsNaN(L)) { run = i; runL = L; }
            }
        }
        // the falls: a high river's square with a drop beside it
        for (int k = 0; k < N; k++)
            for (int i = 0; i < N; i++)
            {
                float L = lvl[i + 1 + Q * (k + 1)];
                if (float.IsNaN(L) || L < Gen.HighWater - 0.5f) continue;
                for (int dir = 0; dir < 4; dir++)
                {
                    int dx = dir == 0 ? 1 : dir == 1 ? -1 : 0, dz = dir == 2 ? 1 : dir == 3 ? -1 : 0;
                    int ni = i + 1 + dx, nk = k + 1 + dz;
                    if (!float.IsNaN(lvl[ni + Q * nk]) && lvl[ni + Q * nk] >= L - 0.5f) continue;   // (more of the river that way)
                    if (low[ni + Q * nk] > L - 3f) continue;                                         // (just its bank)
                    Cascade(verts, tris, norms, uvs, bx, bz, i, k, dx, dz, L);
                }
            }
        if (verts.Count == 0) return;
        var mesh = new Mesh { name = "Water" };
        if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        var go = new GameObject("Water");
        go.transform.SetParent(root, false);
        go.transform.position = new Vector3(bx, 0f, bz);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = m;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = true;
        col.water = go; col.waterMesh = mesh;
        mr.enabled = col.shown;
        // the ice: something to walk on (a flat collider under it)
        if (iceV.Count > 0)
        {
            var it = new List<int>();
            for (int q = 0; q < iceV.Count; q += 4) { it.Add(q); it.Add(q + 1); it.Add(q + 2); it.Add(q); it.Add(q + 2); it.Add(q + 3); }
            var im = new Mesh { name = "Ice" };
            im.SetVertices(iceV); im.SetTriangles(it, 0);
            var ig = new GameObject("Ice");
            ig.transform.SetParent(go.transform, false);
            ig.AddComponent<MeshCollider>().sharedMesh = im;
            col.iceMesh = im;
        }
    }
    // a flat piece of water from a to b (corners, at a's height); uv.y = 0 marks it as still water
    // (uv.y 0.25: ice)
    const float IceLift = 0.08f;
    static void Flat(List<Vector3> v, List<int> t, List<Vector3> n, List<Vector2> uv, Vector3 a, Vector3 b, float kind)
    {
        int s = v.Count;
        v.Add(new Vector3(a.x, a.y, a.z)); v.Add(new Vector3(a.x, a.y, b.z)); v.Add(new Vector3(b.x, a.y, b.z)); v.Add(new Vector3(b.x, a.y, a.z));
        for (int q = 0; q < 4; q++) { n.Add(Vector3.up); uv.Add(new Vector2(0f, kind)); }
        t.Add(s); t.Add(s + 1); t.Add(s + 2); t.Add(s); t.Add(s + 2); t.Add(s + 3);
    }
    // the water going over the edge of square (i, k) the way (dx, dz): step by step outward, a hanging sheet down
    // each drop and a thin flow over each ledge, down to the river below. (Points are relative to the column.)
    void Cascade(List<Vector3> v, List<int> t, List<Vector3> n, List<Vector2> uv, float bx, float bz, int i, int k, int dx, int dz, float L)
    {
        // the edge it goes over: the side of the square facing (dx, dz)
        Vector3 c = new Vector3((i + 0.5f) * WStep, 0f, (k + 0.5f) * WStep);
        Vector3 d = new Vector3(dx, 0f, dz), side = new Vector3(-dz, 0f, dx) * (WStep * 0.5f);
        Vector3 at = c + d * (WStep * 0.5f);
        float level = L, top = L;
        for (int step = 0; step < 40 && level > Gen.Water + 0.2f; step++)
        {
            Vector3 next = at + d * WStep;
            Vector3 mid = (at + next) * 0.5f;
            float g = Gen.Height(bx + mid.x, bz + mid.z, seed);
            if (g < level - 0.6f)
            {
                // a drop: the sheet hangs from here down to the ground (or the river), and the flow carries on below
                float bottom = Mathf.Max(g, Gen.Water);
                Sheet(v, t, n, uv, at - side, at + side, level, bottom, top);
                level = bottom + (bottom > Gen.Water + 0.1f ? 0.12f : 0f);
            }
            else if (g > level + 0.3f) break;   // (the land rises: it pools there)
            if (level <= Gen.Water + 0.2f) break;
            // the thin flow over this stretch
            int s0 = v.Count;
            v.Add(at - side + Vector3.up * level); v.Add(next - side + Vector3.up * level); v.Add(next + side + Vector3.up * level); v.Add(at + side + Vector3.up * level);
            for (int q = 0; q < 4; q++) { n.Add(Vector3.up); uv.Add(new Vector2(0f, 0.5f)); }   // (uv.y 0.5: flowing water, foamy)
            bool cw = Vector3.Cross(v[s0 + 1] - v[s0], v[s0 + 2] - v[s0]).y > 0f;
            if (cw) { t.Add(s0); t.Add(s0 + 1); t.Add(s0 + 2); t.Add(s0); t.Add(s0 + 2); t.Add(s0 + 3); }
            else { t.Add(s0); t.Add(s0 + 2); t.Add(s0 + 1); t.Add(s0); t.Add(s0 + 3); t.Add(s0 + 2); }
            at = next;
        }
    }
    // a hanging sheet of falling water between two points on the lip, from the level down to the bottom.
    // uv: x = metres it has fallen (from the top of the whole fall), y = 1 (marks it as a fall)
    static void Sheet(List<Vector3> v, List<int> t, List<Vector3> n, List<Vector2> uv, Vector3 a, Vector3 b, float from, float to, float top)
    {
        int s = v.Count;
        Vector3 out_ = Vector3.Cross(b - a, Vector3.up).normalized;
        // (pushed out a little from the rock face, and leaning out as it falls)
        Vector3 lean = out_ * Mathf.Min(1.2f, (from - to) * 0.06f);
        v.Add(new Vector3(a.x, from, a.z) + out_ * 0.15f); v.Add(new Vector3(b.x, from, b.z) + out_ * 0.15f);
        v.Add(new Vector3(b.x, to, b.z) + out_ * 0.15f + lean); v.Add(new Vector3(a.x, to, a.z) + out_ * 0.15f + lean);
        for (int q = 0; q < 4; q++) n.Add(out_);
        uv.Add(new Vector2(top - from, 1f)); uv.Add(new Vector2(top - from, 1f)); uv.Add(new Vector2(top - to, 1f)); uv.Add(new Vector2(top - to, 1f));
        t.Add(s); t.Add(s + 1); t.Add(s + 2); t.Add(s); t.Add(s + 2); t.Add(s + 3);
    }

    // ------------------------------------------------------------------ the jobs
    class Slot
    {
        public bool busy, bakeOn, urgent, made;
        public int editMark;   // how many holes there were when it started
        public int lod;        // the cube size it's drawing with
        public Chunk ch;
        public NativeArray<byte> d;
        public NativeArray<TerrainEdit> holes;
        public NativeArray<int> craters;
        public NativeArray<TerrainPath> paths;
        public NativeArray<TerrainVertex> v; public NativeArray<int> tri;
        public NativeArray<int> count;      // [0] corners, [1] corners used by triangles, [2] overflowed
        public int cap;
        public JobHandle job, bake;
        public void Alloc(int cap)
        {
            if (v.IsCreated) { v.Dispose(); tri.Dispose(); }
            this.cap = cap;
            v = new NativeArray<TerrainVertex>(cap, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            tri = new NativeArray<int>(cap * 3 / 2, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        }
        public void Free() { busy = false; bakeOn = false; if (holes.IsCreated) holes.Dispose(); if (craters.IsCreated) craters.Dispose(); if (paths.IsCreated) paths.Dispose(); }
        public void Dispose()
        {
            job.Complete(); bake.Complete();
            if (holes.IsCreated) holes.Dispose(); if (craters.IsCreated) craters.Dispose(); if (paths.IsCreated) paths.Dispose();
            if (d.IsCreated) d.Dispose(); if (count.IsCreated) count.Dispose();
            if (v.IsCreated) { v.Dispose(); tri.Dispose(); }
        }
    }
    readonly Slot[] slots = MakeSlots(10);
    static Slot[] MakeSlots(int k)
    {
        var a = new Slot[k];
        for (int i = 0; i < k; i++)
        {
            a[i] = new Slot { d = new NativeArray<byte>(S * S * S, Allocator.Persistent), count = new NativeArray<int>(3, Allocator.Persistent) };
            a[i].Alloc(64000);
        }
        return a;
    }
    bool Busy() { foreach (var s in slots) if (s.busy) return true; return false; }

    // somewhere far off, right now (the biome atlas, L): the columns round it added and their ground made at once
    // (nearest first, with colliders), and the top of the ground at that point
    public Vector3 Arrive(Vector3 at)
    {
        int ccx = Mathf.FloorToInt(at.x / Size), ccz = Mathf.FloorToInt(at.z / Size);
        MoveDetail(new Vector2Int(ccx, ccz));   // (the ground here made at full detail, and the far ground round it coarser)
        var want = new List<Chunk>();
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                var key = new Vector2Int(ccx + dx, ccz + dz);
                if (!cols.TryGetValue(key, out var col)) col = AddColumn(key);
                want.AddRange(col.chunks);
            }
        sortFrom = at; sortedAt = at; needSort = false;
        toMake.Sort(ByDistance);
        for (int guard = 0; guard < 4000; guard++)
        {
            bool all = true;
            foreach (var ch in want) if (!ch.generated || ch.slot >= 0) { all = false; break; }
            if (all) break;
            Launch(slots.Length); JobHandle.ScheduleBatchedJobs(); Finish(2);
        }
        return new Vector3(at.x, Top(Gen.Height(at.x, at.z, seed)) + 0.05f, at.z);
    }

    void Launch(int n)
    {
        for (int i = 0; i < slots.Length && n > 0 && toMake.Count > 0; i++)
        {
            if (slots[i].busy) continue;
            var ch = toMake[0]; toMake.RemoveAt(0); ch.queued = false;
            if (ch.slot >= 0) continue;   // (already being redrawn: that does it)
            Begin(ch, i, false);
            n--;
        }
    }

    // a chunk's job: its cubes made (from the seed and the holes) or taken from what it kept, then its faces
    void Begin(Chunk ch, int slot, bool urgent)
    {
        if (slot < 0) { for (int i = 0; i < slots.Length; i++) if (!slots[i].busy) { slot = i; break; } }
        if (slot < 0) { ch.dirty = true; return; }   // (all busy: next frame)
        var s = slots[slot];
        s.busy = true; s.ch = ch; s.bakeOn = false; s.urgent = urgent; ch.slot = slot; s.editMark = edits.Count;
        s.lod = ch.column != null ? ch.column.lod : 1;
        bool make = ch.d == null;
        s.made = make;
        if (!make) s.d.CopyFrom(ch.d);
        // the holes that reach into it
        Vector3 lo = ch.origin - Vector3.one * Cell, hi = ch.origin + Vector3.one * (Size + Cell);
        int nh = 0;
        List<int> near = null;
        if (make && editCols.TryGetValue(new Vector2Int(ch.c.x, ch.c.z), out near)) foreach (int e in near) if (Touches(edits[e], lo, hi)) nh++;
        s.holes = new NativeArray<TerrainEdit>(Mathf.Max(1, nh), Allocator.Persistent);
        if (nh > 0) { int k = 0; foreach (int e in near) if (Touches(edits[e], lo, hi)) s.holes[k++] = edits[e]; }
        // the craters' grids among them, one after another (each told where its own starts)
        int nc = 0;
        for (int k = 0; k < nh; k++) if (s.holes[k].box == 2) nc += craterGrids[s.holes[k].grid].Length;
        s.craters = new NativeArray<int>(Mathf.Max(1, nc), Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        for (int k = 0, at0 = 0; k < nh; k++)
        {
            var he = s.holes[k]; if (he.box != 2) continue;
            var g = craterGrids[he.grid];
            NativeArray<int>.Copy(g, 0, s.craters, at0, g.Length);
            he.gridAt = at0; s.holes[k] = he; at0 += g.Length;
        }
        // the villages' paths across it (painted into the ground as it's made)
        pathList.Clear();
        if (make) VoxelVillage.Paths(lo.x, lo.z, hi.x, hi.z, seed, spawn, pathList);
        s.paths = new NativeArray<TerrainPath>(Mathf.Max(1, pathList.Count), Allocator.Persistent);
        for (int k = 0; k < pathList.Count; k++) s.paths[k] = pathList[k];
        if (!groundK.IsCreated)
        {
            groundK = new NativeArray<float>(256, Allocator.Persistent); groundMat = new NativeArray<byte>(256, Allocator.Persistent);
            for (int m = 0; m < 256; m++) { groundK[m] = Matter.GroundK(Matter.Ground[m]); groundMat[m] = (byte)Matter.Ground[m]; }
        }
        s.job = new ChunkJob { d = s.d, holes = s.holes, holeCount = nh, groundK = groundK, groundMat = groundMat, craters = s.craters, paths = s.paths, pathCount = pathList.Count, v = s.v, tri = s.tri, count = s.count, origin = ch.origin, seed = seed, make = make, ao = CornerShading, lod = s.lod, city = CityNow() }.Schedule();
    }
    // the city's ground for the jobs (or nothing: city.on false)
    public static CityGround CityNow() => CityMap.On ? CityMap.Current.ground : default;
    readonly List<TerrainPath> pathList = new List<TerrainPath>();
    static bool Touches(TerrainEdit e, Vector3 lo, Vector3 hi)
    {
        Vector3 r = ChunkJob.Reach(e) + Vector3.one * Cell;
        return e.at.x + r.x >= lo.x && e.at.x - r.x <= hi.x && e.at.y + r.y >= lo.y && e.at.y - r.y <= hi.y && e.at.z + r.z >= lo.z && e.at.z - r.z <= hi.z;
    }

    // finished jobs: the cubes kept (if it's near you), the mesh put up, the collider baked
    // (mode 0: only what's done; 1: wait for the ones redrawing a hole this frame; 2: wait for all of them)
    void Finish(int mode)
    {
        Vector3 at = Centre();
        int ccx = Mathf.FloorToInt(at.x / Size), ccz = Mathf.FloorToInt(at.z / Size);
        foreach (var s in slots)
        {
            if (!s.busy) continue;
            bool wait = mode == 2 || (mode == 1 && s.urgent);
            if (!s.bakeOn)
            {
                if (!wait && !s.job.IsCompleted) continue;
                s.job.Complete();
                var ch = s.ch;
                if (s.made)
                {
                    ch.generated = true;
                    int pcy = Mathf.FloorToInt(at.y / Size);
                    if (s.count[0] > 0 && Mathf.Abs(ch.c.x - ccx) <= KeepRadius && Mathf.Abs(ch.c.z - ccz) <= KeepRadius && Mathf.Abs(ch.c.y - pcy) <= 1)
                    {
                        ch.d = TakeCubes(); s.d.CopyTo(ch.d);
                        // holes made while it was being made: knocked into what it keeps, and drawn again
                        Vector3 lo = ch.origin - Vector3.one * Cell, hi = ch.origin + Vector3.one * (Size + Cell);
                        for (int e = s.editMark; e < edits.Count; e++) if (Touches(edits[e], lo, hi) && Apply(ch.d, ch.origin, edits[e]) > 0) ch.dirty = true;
                    }
                    else if (edits.Count > s.editMark) ch.dirty = true;
                }
                if (s.count[2] != 0)
                {
                    // more surface than the slot holds (very broken-up ground): a bigger one, and again (from the cubes it has)
                    if (s.cap >= 1024000) { s.Free(); ch.slot = -1; continue; }
                    s.Alloc(s.cap * 2); s.made = false;
                    s.job = new ChunkJob { d = s.d, holes = s.holes, holeCount = 0, groundK = groundK, groundMat = groundMat, craters = s.craters, paths = s.paths, pathCount = 0, v = s.v, tri = s.tri, count = s.count, origin = ch.origin, seed = seed, make = false, ao = CornerShading, lod = s.lod, city = CityNow() }.Schedule();
                    if (!wait) continue;
                    s.job.Complete();
                    if (s.count[2] != 0) { s.Free(); ch.slot = -1; continue; }
                }
                int nv = s.count[0], nt = s.count[1];
                ch.empty = nv == 0;
                ch.lod = s.lod;
                if (ch.column != null && ch.column.lod != ch.lod) Requeue(ch);   // (you moved while it was being made)
                if (nv == 0)
                {
                    if (ch.go != null) ch.go.SetActive(false);
                    s.Free(); ch.slot = -1; continue;
                }
                if (ch.go == null) MakeObject(ch);
                ch.go.SetActive(true);
                if (ch.colBaking) { ch.colBake.Complete(); ch.colBaking = false; }   // (a collider still baking from its old mesh)
                var m = ch.mesh;
                m.Clear();
                // straight into the mesh's buffers, packed, with nothing checked or worked out again (the bounds are the chunk's)
                const UnityEngine.Rendering.MeshUpdateFlags quick = UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds | UnityEngine.Rendering.MeshUpdateFlags.DontValidateIndices;
                m.SetVertexBufferParams(nv, VertexLayout);
                m.SetVertexBufferData(s.v, 0, 0, nv, 0, quick);
                m.SetIndexBufferParams(nt, UnityEngine.Rendering.IndexFormat.UInt32);
                m.SetIndexBufferData(s.tri, 0, 0, nt, quick);
                m.subMeshCount = 1;
                m.SetSubMesh(0, new UnityEngine.Rendering.SubMeshDescriptor(0, nt) { bounds = ChunkBounds, vertexCount = nv }, quick);
                m.bounds = ChunkBounds;
                // a collider only near you (further out it's baked when you come near, see Colliders)
                ch.hasCol = false;
                if (mode != 2 && !ColliderNear(ch))   // (the ground made at the start, waited for, always gets one)
                {
                    if (ch.col.sharedMesh != null) ch.col.sharedMesh = null;
                    s.Free(); ch.slot = -1; continue;
                }
                s.bake = new BakeJob { mesh = m.GetEntityId() }.Schedule();
                s.bakeOn = true;
                if (!wait) continue;
            }
            if (!wait && !s.bake.IsCompleted) continue;
            s.bake.Complete();
            s.ch.col.sharedMesh = null; s.ch.col.sharedMesh = s.ch.mesh; s.ch.hasCol = true;
            s.ch.slot = -1; s.Free();
        }
    }

    void MakeObject(Chunk ch)
    {
        ch.go = new GameObject("Ground " + ch.c);
        ch.go.transform.SetParent(root, false);
        ch.go.transform.position = ch.origin;
        ch.mesh = new Mesh { name = "Ground " + ch.c };   // (not marked dynamic: it changes only when it's dug into)
        ch.go.AddComponent<MeshFilter>().sharedMesh = ch.mesh;
        var mr = ch.go.AddComponent<MeshRenderer>(); mr.sharedMaterial = Material;
        // (hidden until its column's plants are ready, so the ground and everything on it appear together)
        mr.enabled = !cols.TryGetValue(new Vector2Int(ch.c.x, ch.c.z), out var owner) || owner.shown;
        mr.shadowCastingMode = CastsShadow(ch) ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        ch.col = ch.go.AddComponent<MeshCollider>();
        ch.go.AddComponent<TerrainHit>();
    }

    static Material mat;
    public static Material Material
    {
        get
        {
            if (mat == null) { mat = new Material(HumanBody.SharedMaterial()) { name = "Ground" }; mat.SetFloat("_Ground", 1f); mat.SetColor("_Base", Color.white); }
            return mat;
        }
    }

    public static bool Owns(Collider c) => c != null && c.GetComponent<TerrainHit>() != null;

    // what the ground is made of at a point (0 air): from the cubes it kept, or worked out from the seed
    public byte MaterialAt(Vector3 p)
    {
        var c = new Vector3Int(Mathf.FloorToInt(p.x / Size), Mathf.FloorToInt(p.y / Size), Mathf.FloorToInt(p.z / Size));
        if (chunks.TryGetValue(c, out var ch) && ch.d != null)
        {
            Vector3 l = (p - ch.origin) / Cell;
            int i = Mathf.Clamp(Mathf.FloorToInt(l.x) + 1, 0, S - 1), j = Mathf.Clamp(Mathf.FloorToInt(l.y) + 1, 0, S - 1), k = Mathf.Clamp(Mathf.FloorToInt(l.z) + 1, 0, S - 1);
            return ch.d[i + S * (j + S * k)];
        }
        float h = Gen.Height(p.x, p.z, seed);
        if (Gen.Density(p.x, p.y, p.z, seed, h) <= 0f) return 0;
        return Gen.Material(p.x, p.y, p.z, seed, h - p.y, Gen.Slope(p.x, p.z, seed, h), (byte)Gen.BiomeAt(p.x, p.z, seed));
    }
    // the colour of the ground at (just inside) a point, if there's ground there
    public bool ColourAt(Vector3 p, out Color col)
    {
        byte m = MaterialAt(p);
        col = Gen.MaterialColour(m);
        return m != 0;
    }

    // ------------------------------------------------------------------ breaking it
    // a hole: everything within radius of a point gone (an explosion, a blast, a bullet)
    public static void Carve(Vector3 at, float radius) { if (Main != null) Main.Remove(new TerrainEdit { at = at, r = new Vector3(radius, radius, radius) }, true); }
    // a crater: a bowl radius wide and depth deep, under a point on the ground
    // (made like the arena's craters: a bowl, a rim, rays, cracks in hard ground; see ChunkJob.Crater)
    public static void Dig(Vector3 at, float radius, float depth) { if (Main != null) Main.Crater(at, radius, Mathf.Max(depth, Cell)); }
    // an explosion at a point: if the ground's under it (within about its size), a crater where it meets the ground
    public static void Blasted(Vector3 at, float radius, float depth)
    {
        if (Main == null) return;
        for (float down = 0f; down <= Mathf.Max(radius, 0.6f); down += Cell * 0.5f)
            if (Main.MaterialAt(at - Vector3.up * down) != 0)
            {
                // (the top of the ground there)
                Vector3 g = at - Vector3.up * down;
                for (int k = 0; k < 8 && Main.MaterialAt(g + Vector3.up * Cell * 0.5f) != 0; k++) g += Vector3.up * Cell * 0.5f;
                Main.Crater(g, radius, depth * (1f - 0.6f * down / Mathf.Max(radius, 0.6f)));
                return;
            }
    }
    // the cube at a cube position (world, in cubes): from the cubes kept near you (fast), else worked out from the seed
    Chunk lastCh; Vector3Int lastC = new Vector3Int(int.MinValue, 0, 0);
    byte CubeAt(int gx, int gy, int gz)
    {
        var c = new Vector3Int(FloorDiv(gx, CS), FloorDiv(gy, CS), FloorDiv(gz, CS));
        if (c != lastC) { lastC = c; chunks.TryGetValue(c, out lastCh); }
        if (lastCh != null && lastCh.d != null)
            return lastCh.d[(gx - c.x * CS + 1) + S * ((gy - c.y * CS + 1) + S * (gz - c.z * CS + 1))];
        return MaterialAt(new Vector3(gx + 0.5f, gy + 0.5f, gz + 0.5f) * Cell);
    }
    static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);
    // the top solid cube of a column near row `from` (looking up to `up` rows above it and `down` below): the highest
    // cube with open air over it, found by climbing from `from`. int.MinValue: none (a wall or a cliff, or no ground)
    int TopOf(int gx, int gz, int from, int up, int down)
    {
        if (CubeAt(gx, from, gz) != 0)
        {
            for (int y = from; y < from + up; y++) if (CubeAt(gx, y + 1, gz) == 0) return y;
            return int.MinValue;   // (solid all the way up: the side of something tall)
        }
        for (int y = from - 1; y >= from - down; y--) if (CubeAt(gx, y, gz) != 0) return y;
        return int.MinValue;       // (nothing under it near enough: off the edge of a drop)
    }

    // a crater, like the arena floor's (VoxelFloor.Dig), worked out column by column on the ground's real surface:
    //  - the bowl: about a fifth as deep as it is wide, rounded, steep near the edge, a few cubes of rubble in the
    //    bottom; weaker ground gives way further, harder ground less (Matter.GroundK)
    //  - a raised rim, uneven all round, highest just outside the bowl and sloping away; it builds up to a height over
    //    the ground where it went off, so craters on craters don't pile up into mounds, and partly fills old holes
    //  - a ragged outline; rays of debris streaking out, broken up; loose bits round it
    //  - cracks out across hard ground (asphalt, concrete, rock), deeper near the crater
    //  - what's thrown up is what was dug out (dirt from under grass, the fill from under a road) with bits of the
    //    surface in it (sods of turf, broken asphalt or paving)
    // It never puts anything in the air: only on top of a column's ground, and only where a column has ground near the
    // crater's height (not over a drop, not up the side of a wall).
    void Crater(Vector3 at, float radius, float depth)
    {
        if (radius < Cell * 0.5f) return;
        using var perf = PerfLog.Section("Ground: working out a crater");
        lastC = new Vector3Int(int.MinValue, 0, 0);   // (chunks may have come and gone since)
        int cx = Mathf.FloorToInt(at.x / Cell), cz = Mathf.FloorToInt(at.z / Cell);
        int g0 = TopOf(cx, cz, Mathf.FloorToInt(at.y / Cell), 8, 8);
        if (g0 == int.MinValue) return;
        byte top = CubeAt(cx, g0, cz);
        float k = Mathf.Clamp(Matter.GroundK(Matter.Ground[top]), 0.3f, 1.3f);
        radius *= k; depth = Mathf.Max(depth * k, Cell);
        float rim = Mathf.Clamp(depth * 0.35f, Cell, 3f * Cell);
        int maxUp = Mathf.CeilToInt(rim / Cell) + 1;
        // what's thrown up
        int bowlRows = Mathf.Max(1, Mathf.RoundToInt(depth / Cell));
        byte fill = CubeAt(cx, g0 - bowlRows, cz); if (fill == 0) fill = top;
        var fm = Matter.Ground[fill];
        if (fm == Matter.M.Turf || fm == Matter.M.Topsoil) fill = 2;
        else if (fm == Matter.M.Asphalt || fm == Matter.M.Concrete || fm == Matter.M.Pavers || fm == Matter.M.Steel) fill = 45;
        var tm = Matter.Ground[top];
        byte rubble = tm == Matter.M.Asphalt || tm == Matter.M.Concrete || tm == Matter.M.Pavers || tm == Matter.M.Turf ? top : (byte)0;
        if (rubble == fill) rubble = 0;
        bool hard = k < 0.8f;
        // the columns it reaches
        float seed = Mathf.Abs(at.x * 1.37f + at.z * 2.11f) % 100f;
        int half = Mathf.CeilToInt(radius * 2.9f / Cell) + 1;
        int gw = half * 2 + 1, gx0 = cx - half, gz0 = cz - half;
        var grid = new int[gw * gw * 2];
        int reachUp = Mathf.CeilToInt((radius * 0.9f + 0.6f) / Cell), reachDown = Mathf.CeilToInt((radius * 0.9f + depth * 1.6f + 0.6f) / Cell);
        int rays = 5 + (int)(seed * 7f) % 4;
        float rayTurn = seed * 0.9f;
        int lo = int.MaxValue, hi = int.MinValue;
        int rowFrom = g0;
        for (int lz = 0; lz < gw; lz++)
        {
            int from = rowFrom;
            for (int lx = 0; lx < gw; lx++)
            {
                int gx = gx0 + lx, gz = gz0 + lz, c = (lz * gw + lx) * 2;
                int ot = TopOf(gx, gz, Mathf.Clamp(from, g0 - reachDown, g0 + reachUp), reachUp, reachDown);
                if (ot != int.MinValue && (ot > g0 + reachUp || ot < g0 - reachDown)) ot = int.MinValue;
                if (ot == int.MinValue) { grid[c] = grid[c + 1] = int.MinValue; continue; }   // (left as it is)
                from = ot; if (lx == 0) rowFrom = ot;
                int nt = ot;
                float ox = (gx + 0.5f) * Cell - at.x, oz = (gz + 0.5f) * Cell - at.z;
                float ang = Mathf.Atan2(oz, ox);
                float wobble = 1f + 0.16f * (Mathf.PerlinNoise(seed + Mathf.Cos(ang) * 1.6f, seed * 0.7f + Mathf.Sin(ang) * 1.6f) - 0.5f) * 2f;
                float d = Mathf.Sqrt(ox * ox + oz * oz) / (radius * wobble);
                float wx = (gx + 0.5f) * Cell, wz = (gz + 0.5f) * Cell;
                float n1 = Mathf.PerlinNoise(wx * 2.3f + seed, wz * 2.3f), n2 = Mathf.PerlinNoise(wx * 6.1f, wz * 6.1f + seed);
                // this column's ground against the middle's: weaker gives way further
                float kl = Mathf.Clamp(Matter.GroundK(Matter.Ground[CubeAt(gx, ot, gz)]) / k, 0.7f, 1.4f);
                float dl = d / kl;
                if (dl < 1f)
                {
                    float bowl = depth * kl * (1f - dl * dl) * (0.9f + 0.2f * n1);
                    int deep = Mathf.RoundToInt(bowl / Cell);
                    if (dl < 0.65f && n2 > 0.68f && deep > 1) deep -= 1;                       // rubble in the bottom
                    nt = Mathf.Min(ot, g0 - deep);
                    if (d > 0.88f && ot >= g0) nt = Mathf.Max(nt, g0 + Mathf.RoundToInt(rim * (d - 0.88f) / 0.12f * 0.6f / Cell));   // (the lip)
                }
                else if (d < 2.9f)
                {
                    float r = d < 1.9f ? rim * Mathf.Exp(-(d - 1f) * (d - 1f) / 0.09f) * (0.65f + 0.7f * n1) : 0f;
                    float rayAng = (ang + Mathf.PI + rayTurn) * rays / (Mathf.PI * 2f);
                    float toRay = Mathf.Abs(rayAng - Mathf.Round(rayAng)) * (Mathf.PI * 2f / rays) * d * radius;
                    if (d > 1.15f && d < 2.8f && toRay < Mathf.Lerp(0.3f, 0.08f, (d - 1.15f) / 1.65f) * Mathf.Max(1f, radius) && n2 > 0.42f) r = Mathf.Max(r, Cell);
                    if (d > 1.25f && d < 2.2f && n2 > 0.78f) r = Mathf.Max(r, Cell);
                    int up = Mathf.Clamp(Mathf.RoundToInt(r / Cell), 0, 3);
                    if (up > 0)
                    {
                        // up to that height over the ground where it went off; low ground (an old hole) only partly filled
                        nt = ot >= g0 ? Mathf.Max(ot, g0 + up) : Mathf.Min(g0, ot + up);
                        nt = Mathf.Min(nt, ot + maxUp);
                    }
                }
                grid[c] = ot; grid[c + 1] = nt;
                if (nt != ot) { lo = Mathf.Min(lo, Mathf.Min(ot, nt)); hi = Mathf.Max(hi, Mathf.Max(ot, nt)); }
            }
        }
        // cracks running out from the rim across hard ground
        if (hard)
        {
            int cracks = 4 + (int)(seed * 13f) % 4;
            for (int q = 0; q < cracks; q++)
            {
                float ang = q * Mathf.PI * 2f / cracks + (Mathf.PerlinNoise(seed, q * 1.3f) - 0.5f) * 1.2f;
                float len = radius * (1.2f + Mathf.PerlinNoise(q * 2.1f, seed) * 1.6f);
                Vector2 p = new Vector2(at.x, at.z) + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius * 0.95f;
                float heading = ang;
                for (float run = 0f; run < len; run += Cell * 0.8f)
                {
                    heading += (Mathf.PerlinNoise(run * 3f + q * 7f, seed) - 0.5f) * 0.5f;
                    p += new Vector2(Mathf.Cos(heading), Mathf.Sin(heading)) * Cell * 0.8f;
                    int lx = Mathf.FloorToInt(p.x / Cell) - gx0, lz = Mathf.FloorToInt(p.y / Cell) - gz0;
                    if (lx < 0 || lz < 0 || lx >= gw || lz >= gw) break;
                    int c = (lz * gw + lx) * 2, ot = grid[c], nt = grid[c + 1];
                    if (ot == int.MinValue) continue;
                    if (nt > ot) { grid[c + 1] = ot; continue; }                 // through the rim: just a gap
                    if (nt < ot) continue;                                       // (in the bowl already)
                    int crack = run < len * 0.4f && radius > 1f ? 2 : 1;         // deeper near the crater
                    grid[c + 1] = ot - crack;
                    lo = Mathf.Min(lo, ot - crack); hi = Mathf.Max(hi, ot);
                }
            }
        }
        if (lo > hi) return;
        // (where it reaches: the columns, and the rows between the lowest and highest it changed)
        float ymid = (lo + hi + 1) * 0.5f * Cell, yhalf = (hi - lo + 1) * 0.5f * Cell;
        var e = new TerrainEdit
        {
            box = 2, fill = fill, rubble = rubble, gx0 = gx0, gz0 = gz0, gw = gw, gh = gw, grid = craterGrids.Count,
            at = new Vector3((gx0 + gw * 0.5f) * Cell, ymid, (gz0 + gw * 0.5f) * Cell), r = new Vector3(gw * 0.5f * Cell, yhalf + Cell, gw * 0.5f * Cell)
        };
        craterGrids.Add(grid);
        Remove(e, true, new Vector3(at.x, (g0 + 1) * Cell, at.z));
    }
    // a footprint or a dent: a shallow scoop
    public static void Dent(Vector3 at, float radius) { if (Main != null) Main.Remove(new TerrainEdit { at = at, r = new Vector3(radius, Mathf.Max(radius * 0.4f, Cell * 0.6f), radius) }, false); }
    // a box of ground cleared away (centre, half its size each way): room for a building
    public static void ClearBox(Vector3 centre, Vector3 half) { if (Main != null) Main.Remove(new TerrainEdit { at = centre, r = half, box = 1 }, false); }

    void Remove(TerrainEdit e, bool rubble, Vector3? hit = null)
    {
        Vector3 at = e.at, r = e.r; bool box = e.box == 1;
        if (!box && r.x < Cell * 0.5f) return;
        // a building's box cleared again (a village you've come back to): it's remembered already
        if (box && editCols.TryGetValue(new Vector2Int(Mathf.FloorToInt(at.x / Size), Mathf.FloorToInt(at.z / Size)), out var here))
            foreach (int i in here) { var old = edits[i]; if (old.box == 1 && old.at == at && old.r == r) return; }
        // what's being knocked out (for the colour of what flies out, and its dust)
        Vector3 hp = hit ?? at;   // (a crater: where it went off, not the middle of all it reaches)
        byte was = MaterialAt(hp - Vector3.up * Cell * 0.5f); if (was == 0) was = MaterialAt(hp);
        bool hadGround = was != 0; Color what = Gen.MaterialColour(was);
        Vector3 reach = ChunkJob.Reach(e);
        Vector3 lo = at - reach - Vector3.one * Cell * 2f, hi = at + reach + Vector3.one * Cell * 2f;
        int x0 = Mathf.FloorToInt(lo.x / Size), x1 = Mathf.FloorToInt(hi.x / Size);
        int y0 = Mathf.FloorToInt(lo.y / Size), y1 = Mathf.FloorToInt(hi.y / Size);
        int z0 = Mathf.FloorToInt(lo.z / Size), z1 = Mathf.FloorToInt(hi.z / Size);
        int gone = 0; bool any = false;
        for (int cz = z0; cz <= z1; cz++)
            for (int cy = y0; cy <= y1; cy++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    if (!chunks.TryGetValue(new Vector3Int(cx, cy, cz), out var ch)) continue;
                    any = true;
                    if (ch.d != null) gone += Apply(ch.d, ch.origin, e);   // the cubes it kept: knocked out now
                    else if (ch.generated) gone += 8;                         // (made again with the hole in it)
                    if (ch.generated || ch.slot >= 0) ch.dirty = true;
                }
        if (!any) return;
        AddEdit(e);
        if (gone == 0) return;
        // tall grass in it goes
        float rr = (e.box == 2 ? r.x * 0.55f : Mathf.Max(r.x, r.z)) + 0.3f;   // (a crater's: the bowl and rim, not the rays' reach)
        for (int cz = Mathf.FloorToInt((at.z - rr) / Size); cz <= Mathf.FloorToInt((at.z + rr) / Size); cz++)
            for (int cx = Mathf.FloorToInt((at.x - rr) / Size); cx <= Mathf.FloorToInt((at.x + rr) / Size); cx++)
                if (cols.TryGetValue(new Vector2Int(cx, cz), out var col) && col.grass != null)
                    for (int g = col.grassN - 1; g >= 0; g--)
                    {
                        Vector3 gp = col.grass[g].GetColumn(3);
                        if (new Vector2(gp.x - at.x, gp.z - at.z).sqrMagnitude < rr * rr && gp.y > at.y - r.y - 0.5f) col.grass[g] = col.grass[--col.grassN];
                    }
        // dust off it (earth and sand a lot, rock and asphalt less) and sparks off rock and rails
        if (rubble && hadGround)
        {
            var mp = Matter.Of(Matter.Ground[was]);
            float n = Mathf.Min(gone, 400);
            Matter.Burst(hp, Vector3.up, mp.dustColour, mp.dust * n * 0.25f, mp.sparks * Mathf.Min(n, 6f), e.box == 2 ? r.x * 0.35f : r.x);
        }
        // cubes of it thrown out, the colour of what was there
        if (rubble && hadGround)
        {
            int bits = Mathf.Min(10, 2 + gone / 10);
            for (int k = 0; k < bits; k++)
            {
                Vector3 out_ = Random.onUnitSphere; out_.y = Mathf.Abs(out_.y);
                float s = Random.Range(0.08f, 0.18f);
                HumanDebris.Wood(hp + out_ * (e.box == 2 ? r.x * 0.2f : r.x * 0.5f), out_ * Random.Range(2f, 6f) + Vector3.up * 2.5f, new Vector3(s, s, s), Random.rotation, what * Random.Range(0.85f, 1.05f));
            }
        }
    }

    // a hole knocked into a chunk's cubes (the same test the job uses); returns how many went
    int Apply(byte[] d, Vector3 origin, TerrainEdit e)
    {
        Vector3 rr = ChunkJob.Reach(e);
        int i0 = Mathf.Max(0, Mathf.FloorToInt((e.at.x - rr.x - origin.x) / Cell) + 1), i1 = Mathf.Min(S - 1, Mathf.CeilToInt((e.at.x + rr.x - origin.x) / Cell) + 1);
        int j0 = Mathf.Max(0, Mathf.FloorToInt((e.at.y - rr.y - origin.y) / Cell) + 1), j1 = Mathf.Min(S - 1, Mathf.CeilToInt((e.at.y + rr.y - origin.y) / Cell) + 1);
        int k0 = Mathf.Max(0, Mathf.FloorToInt((e.at.z - rr.z - origin.z) / Cell) + 1), k1 = Mathf.Min(S - 1, Mathf.CeilToInt((e.at.z + rr.z - origin.z) / Cell) + 1);
        int gone = 0;
        for (int k = k0; k <= k1; k++)
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    int idx = i + S * (j + S * k);
                    byte m = d[idx];
                    if (m == 0 && e.box != 2) continue;
                    Vector3 p = origin + new Vector3(i - 0.5f, j - 0.5f, k - 0.5f) * Cell;
                    byte now;
                    if (e.box == 2)
                    {
                        int gx = Mathf.FloorToInt(p.x / Cell), gy = Mathf.FloorToInt(p.y / Cell), gz = Mathf.FloorToInt(p.z / Cell);
                        int lx = gx - e.gx0, lz = gz - e.gz0;
                        if (lx < 0 || lz < 0 || lx >= e.gw || lz >= e.gh) continue;
                        var g = craterGrids[e.grid]; int c = (lz * e.gw + lx) * 2;
                        now = ChunkJob.CraterCube(e, gx, gy, gz, m, g[c], g[c + 1]);
                    }
                    else now = ChunkJob.Edit(e, p, m, Matter.GroundK(Matter.Ground[m]));
                    if (now == m) continue;
                    d[idx] = now; gone++;
                }
        return gone;
    }

    // ------------------------------------------------------------------ what grows on it
    public struct Sprout { public Vector2Int col; public int kind; public Vector3 at; public int seed; public float big; public VoxelVillage.Piece piece; }
    readonly List<VoxelVillage.Village> nearVillages = new List<VoxelVillage.Village>();


    // a column's trees, rocks, bushes and grass, once its ground is up (one thing built a frame)
    // ---- the plants: planned for every column in view, made on worker threads, shown with the ground
    // Each column's plants are planned on the main thread (where they stand, what they are: cheap), then a worker
    // thread makes every one's cubes and, from them, one merged mesh of the lot at half the cube size (the far plants:
    // one draw for the whole column). The column's ground, water and buildings are hidden until that's back, then
    // all appear together. Within the detail distance the real voxel objects (that break, fall, burn...) are made
    // from the very same cubes, a few milliseconds' worth a frame, kept hidden until they're all done, then swapped
    // in for the merged mesh in one frame.
    static readonly System.Diagnostics.Stopwatch growClock = new System.Diagnostics.Stopwatch();
    static readonly long GrowTicks = System.Diagnostics.Stopwatch.Frequency * 3 / 1000;   // 3 ms
    sealed class PlantWork { public Column col; public List<Sprout> plan; public bool far, keep; public Vector3 origin; public List<Plants.PlantShape> shapes; public Plants.FarMesh mesh; public string error; }
    readonly System.Collections.Concurrent.ConcurrentQueue<PlantWork> plantsDone = new System.Collections.Concurrent.ConcurrentQueue<PlantWork>();
    int working;
    static readonly int MaxWorkers = Mathf.Max(1, System.Environment.ProcessorCount / 3);   // (the rest stay free for the ground's jobs)

    void Grow(int budget)
    {
        Vector3 at = Centre();
        int ccx = Mathf.FloorToInt(at.x / Size), ccz = Mathf.FloorToInt(at.z / Size);
        int near2 = growChunks * growChunks + growChunks;
        float grassR = grassDistance + Size * 1.5f;
        growClock.Restart();
        // what the workers have finished
        while (plantsDone.TryDequeue(out var w))
        {
            working--;
            var col = w.col;
            col.working = false;
            if (w.error != null) Debug.LogWarning("Plants for " + col.c + " failed: " + w.error);
            if (col.gone) continue;
            if (w.mesh != null && !col.real) MakeFar(col, w.mesh);
            if (w.shapes != null) col.shapes = w.shapes;
            col.farReady = true;
        }
        Column plan = null; int planD = int.MaxValue;
        foreach (var col in cols.Values)
        {
            int dx = col.c.x - ccx, dz = col.c.y - ccz, d = dx * dx + dz * dz;
            if (!col.grown) { if (d < planD) { plan = col; planD = d; } continue; }
            if (!col.shown && col.farReady) Show(col);
            // the grass, once it's close enough to be drawn
            if (!col.grassDone && d * Size * Size <= grassR * grassR) PlanGrass(col);
            // the village buildings: with the ground
            if (!col.built && col.shown && col.pieces.Count > 0)
            {
                bool ready = true;
                foreach (var ch in col.chunks) if (!ch.generated || ch.slot >= 0) { ready = false; break; }
                if (ready)
                {
                    col.built = true;
                    foreach (var pc in col.pieces)
                    {
                        var b = VoxelBlueprint.Build(VoxelBlueprint.Get(pc.bp), pc.at, pc.turns, root, pc.floor, pc.low);
                        if (b != null) { if (!col.solid) b.SetSolid(false); col.things.Add(b.gameObject); }
                    }
                }
            }
            // close: the real plants (their cubes made again on a worker if they weren't kept)
            if (d <= near2 && col.farReady && !col.real)
            {
                if (col.shapes == null) { if (!col.working && working < MaxWorkers) Work(col, false, true); }
                else RealiseSome(col);
            }
        }
        // plan the nearest columns not planned yet (and send them off to be made), while there's time and a worker free
        while (plan != null && working < MaxWorkers && growClock.ElapsedTicks < GrowTicks)
        {
            Populate(plan);
            if (plan.plan.Count == 0) plan.farReady = true;   // (nothing grows there)
            else Work(plan, true, planD <= near2 + 2 * growChunks + 3);   // (cubes kept only if it'll soon need the real ones)
            plan = null; planD = int.MaxValue;
            foreach (var col in cols.Values)
            {
                if (col.grown) continue;
                int dx = col.c.x - ccx, dz = col.c.y - ccz, d = dx * dx + dz * dz;
                if (d < planD) { plan = col; planD = d; }
            }
        }
    }

    // a worker thread makes a column's plants: their cubes (and from them the merged far mesh)
    void Work(Column col, bool far, bool keep)
    {
        var w = new PlantWork { col = col, plan = new List<Sprout>(col.plan), far = far, keep = keep, origin = new Vector3(col.c.x * Size, 0f, col.c.y * Size) };
        col.working = true; working++;
        System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                var list = new List<Plants.PlantShape>(w.plan.Count);
                Plants.Capture = list;
                foreach (var sp in w.plan) MakePlant(null, sp);
                Plants.Capture = null;
                if (w.far) w.mesh = Plants.MergeFar(list, w.origin);
                if (w.keep) w.shapes = list;
            }
            catch (System.Exception e) { w.error = e.Message; Plants.Capture = null; }
            plantsDone.Enqueue(w);
        });
    }

    // the column's ground, water and far plants appear (all at once)
    void Show(Column col)
    {
        col.shown = true;
        foreach (var ch in col.chunks) if (ch.go != null && ch.go.TryGetComponent<MeshRenderer>(out var mr)) mr.enabled = true;
        if (col.water != null && col.water.TryGetComponent<MeshRenderer>(out var wr)) wr.enabled = true;
        if (col.far != null) col.far.SetActive(true);
    }

    // the merged far plants of a column
    void MakeFar(Column col, Plants.FarMesh m)
    {
        if (m.v.Length == 0) return;
        var mesh = new Mesh { name = "Far plants " + col.c };
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.vertices = m.v; mesh.normals = m.n; mesh.colors32 = m.c; mesh.triangles = m.t;
        mesh.RecalculateBounds();
        var go = new GameObject("Far plants " + col.c);
        go.transform.SetParent(root, false);
        go.transform.position = new Vector3(col.c.x * Size, 0f, col.c.y * Size);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = Material;   // (the ground's material: the same shader, the world's look)
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // (that far off, past the real plants, their shadows hardly show)
        go.SetActive(col.shown);
        col.far = go; col.farMesh = mesh;
    }

    // the real plants, a few milliseconds' worth a frame, hidden until they're all made, then swapped in at once
    void RealiseSome(Column col)
    {
        while (col.realIdx < col.shapes.Count && growClock.ElapsedTicks < GrowTicks)
        {
            var g = Plants.Realise(col.shapes[col.realIdx++], root, col.solid);
            if (g != null) { g.SetActive(false); col.pending.Add(g); }
        }
        if (col.realIdx < col.shapes.Count) return;
        foreach (var g in col.pending) if (g != null) { g.SetActive(true); col.things.Add(g); }
        col.pending.Clear();
        if (col.far != null) { Destroy(col.far); col.far = null; }
        if (col.farMesh != null) { Destroy(col.farMesh); col.farMesh = null; }
        col.real = true; col.shapes = null;   // (the cubes now belong to the objects)
    }

    // one plant from its plan (on a worker thread, Plants.Capture keeps its cubes instead of making the object)
    static GameObject MakePlant(Transform root, Sprout sp)
    {
        var rng = new System.Random(sp.seed);
        // (the trees are all made by TreeGen, each one different)
        return sp.kind switch
        {
            0 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.Broadleaf), 1 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.Pine, 0, sp.big > 0.5f),
            2 => Plants.Rock(root, sp.at, rng, sp.big),
            5 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.Birch), 6 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.Oak),
            7 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.Autumn, (int)sp.big),
            8 => Plants.Log(root, sp.at, rng), 9 => Plants.Mushrooms(root, sp.at, rng), 10 => Plants.Boulder(root, sp.at, rng),
            11 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.Cactus), 12 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.Acacia),
            13 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.Dead), 14 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.DryBush),
            15 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.Jungle), 16 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.Palm),
            17 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.Cherry), 18 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.Swamp),
            19 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.Bluewood), 20 => TreeGen.Grow(root, sp.at, rng, TreeGen.Kind.GiantSpruce),
            _ => Plants.Bush(root, sp.at, rng)
        };
    }

    void Populate(Column col)
    {
        col.grown = true;
        if (CityMap.On) { PopulateCity(col); return; }
        var rng = new System.Random(seed * 7919 + col.c.x * 92821 + col.c.y * 68917);
        float bx = col.c.x * Size, bz = col.c.y * Size;
        // the villages here first: the pieces standing in this column (each is built by the column its middle is in),
        // and nothing else grows inside a village
        VoxelVillage.Near(bx, bz, bx + Size, bz + Size, seed, spawn, nearVillages);
        // (the buildings themselves go up with the ground: see Grow)
        // what grows here goes by the biome (in its middle) and how wooded this stretch is
        float forest = Gen.Noise3(bx / 90f, 9.1f, bz / 90f, seed + 70);
        var bio = Gen.BiomeAt(bx + Size * 0.5f, bz + Size * 0.5f, seed);
        float wood = Mathf.Clamp01((forest + 0.35f) * 1.6f);   // (0 a clearing .. 1 thick)
        int T(int lo, int hi) => lo + Mathf.RoundToInt((hi - lo) * wood) + (rng.NextDouble() < 0.3 ? rng.Next(0, 2) : 0);
        int trees = 0, rocks = rng.Next(0, 2), bushes = 0, logs = 0, shrooms = 0, boulders = rng.NextDouble() < 0.1 ? 1 : 0;
        switch (bio)
        {
            case Gen.Biome.Forest: trees = T(2, 6); bushes = T(1, 3); logs = Chance(0.35); shrooms = Chance(0.4); break;
            case Gen.Biome.Woodland: trees = T(2, 5); bushes = T(1, 3); logs = Chance(0.3); break;
            case Gen.Biome.Meadow: trees = Chance(0.35); bushes = Chance(0.5); break;
            case Gen.Biome.Cherry: trees = T(2, 4); bushes = Chance(0.4); break;
            case Gen.Biome.Swamp: trees = T(1, 4); bushes = T(1, 2); logs = Chance(0.4); shrooms = Chance(0.5); break;
            case Gen.Biome.Bluewood: trees = T(3, 7); bushes = Chance(0.5); logs = Chance(0.3); shrooms = Chance(0.4); break;
            case Gen.Biome.Jungle: trees = T(3, 6); bushes = T(3, 6); logs = Chance(0.3); break;
            case Gen.Biome.Savanna: trees = T(0, 2); bushes = T(1, 3); break;
            case Gen.Biome.Taiga: trees = T(3, 6); bushes = Chance(0.5); logs = Chance(0.4); shrooms = Chance(0.3); boulders = Chance(0.25); break;
            case Gen.Biome.OldTaiga: trees = T(3, 6); logs = Chance(0.5); shrooms = Chance(0.4); boulders = Chance(0.25); break;
            case Gen.Biome.SnowyTaiga: trees = T(3, 6); boulders = Chance(0.2); break;
            case Gen.Biome.Tundra: trees = Chance(0.25); bushes = T(1, 3); rocks = rng.Next(1, 3); boulders = Chance(0.3); break;
            case Gen.Biome.Snowfields: trees = Chance(0.2); boulders = Chance(0.2); break;
            case Gen.Biome.SnowyPeaks: case Gen.Biome.RockyPeaks: trees = T(0, 3); boulders = Chance(0.4); break;
            case Gen.Biome.Titan: trees = 0; rocks = 0; boulders = Chance(0.3); break;
            case Gen.Biome.TropicalBeach: trees = T(0, 3); rocks = 0; break;
            case Gen.Biome.Beach: trees = 0; rocks = rng.Next(0, 2); break;
            case Gen.Biome.SpireSea: trees = Chance(0.5); bushes = Chance(0.6); break;
            case Gen.Biome.Desert: trees = T(0, 2); bushes = T(0, 2); rocks = Chance(0.3); break;
            case Gen.Biome.Badlands: case Gen.Biome.Mesa: trees = Chance(0.5); bushes = T(0, 2); break;
            case Gen.Biome.SaltFlats: trees = 0; rocks = 0; boulders = 0; break;
            default: trees = 0; rocks = 0; boulders = 0; break;   // (the sea)
        }
        int autumnHue = Mathf.Abs(Mathf.FloorToInt(Gen.Noise3(bx / 60f, 1.3f, bz / 60f, seed + 73) * 3f + 3f)) % 3;
        float birchy = Gen.Noise3(bx / 160f, 3.7f, bz / 160f, seed + 71);
        int extra = logs + shrooms + boulders;
        for (int i = 0; i < trees + rocks + bushes + extra; i++)
        {
            // on the grid of cubes, on firm ground (not a cave mouth), not too steep, not in the water
            float x = Snap(bx + (float)rng.NextDouble() * Size), z = Snap(bz + (float)rng.NextDouble() * Size);
            float h = Gen.Height(x, z, seed);
            if (Gen.Density(x, h - 0.6f, z, seed, h) < 0.2f) continue;
            if (Gen.WaterAt(x, z, seed, h - 0.5f) > h - 0.5f) continue;
            if (VoxelVillage.Inside(x, z, nearVillages, 2f)) continue;
            float slope = Gen.Slope(x, z, seed, h);
            var where = new Vector3(x, Top(h), z);
            int kind = -1; float big = h > 30f ? 1.5f : 1f;
            if (i < trees)
            {
                if (slope > 1.0f) continue;
                double roll = rng.NextDouble();
                switch (bio)
                {
                    case Gen.Biome.Forest: kind = birchy > 0.25f ? 5 : roll < 0.12 ? 6 : roll < 0.25 ? 5 : 0; break;
                    case Gen.Biome.Woodland: kind = roll < 0.6 ? 7 : roll < 0.85 ? 5 : 6; big = kind == 7 ? (autumnHue + i) % 3 : big; break;
                    case Gen.Biome.Meadow: kind = roll < 0.7 ? 6 : 0; break;
                    case Gen.Biome.Cherry: kind = 17; break;
                    case Gen.Biome.Swamp: kind = 18; break;
                    case Gen.Biome.Bluewood: kind = 19; break;
                    case Gen.Biome.Jungle: kind = roll < 0.55 ? 15 : roll < 0.75 ? 16 : 0; break;
                    case Gen.Biome.Savanna: kind = 12; break;
                    case Gen.Biome.Taiga: kind = 1; big = h > 30f ? 1f : 0f; break;
                    case Gen.Biome.OldTaiga: kind = roll < 0.55 ? 20 : 1; big = 0f; break;
                    case Gen.Biome.SnowyTaiga: case Gen.Biome.Snowfields: case Gen.Biome.Tundra: kind = 1; big = 1f; break;
                    case Gen.Biome.SnowyPeaks: if (h < 70f) { kind = 1; big = 1f; } break;
                    case Gen.Biome.RockyPeaks: if (h < 55f) { kind = 1; big = h > 45f ? 1f : 0f; } break;
                    case Gen.Biome.TropicalBeach: kind = 16; break;
                    case Gen.Biome.SpireSea: kind = h > 10f ? 0 : -1; break;
                    case Gen.Biome.Desert: kind = roll < 0.75 ? 11 : 13; break;
                    case Gen.Biome.Badlands: case Gen.Biome.Mesa: kind = roll < 0.5 ? 13 : 11; break;
                }
            }
            else if (i < trees + rocks) kind = 2;
            else if (i < trees + rocks + bushes) { if (slope < 1.1f) kind = Gen.Sandy(bio) || bio == Gen.Biome.Savanna && rng.NextDouble() < 0.5 ? 14 : 3; }
            else
            {
                int e = i - (trees + rocks + bushes);
                if (e < logs) { if (slope < 0.5f) kind = 8; }
                else if (e < logs + shrooms) { if (slope < 0.7f) kind = 9; }
                else if (slope < 1.2f) kind = 10;
            }
            if (kind >= 0) col.plan.Add(new Sprout { col = col.c, kind = kind, at = where, seed = rng.Next(), big = big });
        }
        int Chance(double p) => rng.NextDouble() < p ? 1 : 0;
    }

    // the city's trees: the map places every one (parks, the mountain's forest, street trees along the curbs, back
    // yards and front gardens, the park island), each where it can't be on a road or in a building (CityMap.Trees);
    // here they're only sorted into the columns they stand in
    Dictionary<Vector2Int, List<int>> cityTrees; CityMap treesOf;
    void PopulateCity(Column col)
    {
        var m = CityMap.Current;
        if (treesOf != m)
        {
            treesOf = m; cityTrees = new Dictionary<Vector2Int, List<int>>();
            for (int i = 0; i < m.trees.Count; i++)
            {
                var k = new Vector2Int(Mathf.FloorToInt(m.trees[i].x / Size), Mathf.FloorToInt(m.trees[i].z / Size));
                if (!cityTrees.TryGetValue(k, out var l)) cityTrees[k] = l = new List<int>();
                l.Add(i);
            }
        }
        if (!cityTrees.TryGetValue(col.c, out var list)) return;
        foreach (int i in list)
        {
            var t = m.trees[i];
            float x = Snap(t.x), z = Snap(t.z), h = m.ground.Height(x, z);
            if (h < CityGround.Sea + 0.3f) continue;
            col.plan.Add(new Sprout { col = col.c, kind = t.kind, at = new Vector3(x, Top(h), z), seed = seed * 31 + i * 7919, big = t.big });
        }
    }

    // the grass and flowers (only for the columns near enough to draw them)
    void PlanGrass(Column col)
    {
        col.grassDone = true;
        if (CityMap.On) return;
        var rng = new System.Random(seed * 3571 + col.c.x * 51787 + col.c.y * 92033);
        float bx = col.c.x * Size, bz = col.c.y * Size;
        VoxelVillage.Near(bx, bz, bx + Size, bz + Size, seed, spawn, nearVillages);
        var bio = Gen.BiomeAt(bx + Size * 0.5f, bz + Size * 0.5f, seed);
        // how much grass, and its colour, by the biome; the flowers: how many, and which colours (a bit each)
        float grassK, flowerK; int flowerMask; Color tint;
        GrassOf(bio, out grassK, out tint, out flowerK, out flowerMask);
        col.grassTint = tint;
        bool dry = grassK <= 0f && flowerK <= 0f;
        // the grass and flowers are checked against a grid of the land made once (a height every metre, a cave check
        // every 2 m), not by working the land out three or four times for every tuft (thousands a column)
        const int GN = (int)Size + 1;
        if (gridH == null) { gridH = new float[GN * GN]; gridCave = new bool[9 * 9]; }
        bool anyPlants = !dry && GrassDensity > 0f;
        if (anyPlants)
        {
            for (int k = 0; k < GN; k++) for (int i = 0; i < GN; i++) gridH[i + GN * k] = Gen.Height(bx + i, bz + k, seed);
            for (int k = 0; k < 9; k++) for (int i = 0; i < 9; i++)
                {
                    float h = gridH[i * 2 + GN * k * 2];
                    gridCave[i + 9 * k] = Gen.Density(bx + i * 2, h - 0.4f, bz + k * 2, seed, h) < 0.2f;
                }
        }
        // tall grass: tufts of one cube on the gentle green ground
        var list = new List<Matrix4x4>();
        int tufts = Mathf.RoundToInt(260 * GrassDensity * grassK);   // (the graphics settings: sparse, normal, dense)
        for (int i = 0; i < tufts; i++)
        {
            float x = Snap(bx + (float)rng.NextDouble() * Size), z = Snap(bz + (float)rng.NextDouble() * Size);
            if (Gen.Noise3(x * 0.08f, 2.2f, z * 0.08f, seed + 80) < -0.2f) continue;   // in patches
            if (!GridOk(x - bx, z - bz, 70f, 0.6f, out float ga)) continue;
            if (Gen.WaterAt(x, z, seed, ga - 0.9f) > ga - 0.9f) continue;
            float h = Gen.Height(x, z, seed);   // (exact, for where it stands)
            if (VoxelVillage.Inside(x, z, nearVillages)) continue;                     // not through the floors
            float tall = Cell * (0.6f + (float)rng.NextDouble() * 0.9f);
            list.Add(Matrix4x4.TRS(new Vector3(x, Top(h), z), Quaternion.identity, new Vector3(Cell * 0.9f, tall, Cell * 0.9f)));
        }
        col.grass = list.ToArray(); col.grassN = col.grass.Length;
        // flowers: drifts of one colour in the meadows (a slow noise picks where, another which colour)
        for (int k = 0; k < FlowerKinds; k++) flowerLists[k].Clear();
        int flowers = Mathf.RoundToInt(70 * GrassDensity * flowerK);
        for (int i = 0; i < flowers; i++)
        {
            float x = Snap(bx + (float)rng.NextDouble() * Size), z = Snap(bz + (float)rng.NextDouble() * Size);
            float meadow = Gen.Noise3(x * 0.05f, 6.1f, z * 0.05f, seed + 81);
            if (meadow < 0.25f) continue;
            if (!GridOk(x - bx, z - bz, 70f, 0.5f, out float ga)) continue;
            if (Gen.WaterAt(x, z, seed, ga - 0.9f) > ga - 0.9f) continue;
            float h = Gen.Height(x, z, seed);
            if (VoxelVillage.Inside(x, z, nearVillages)) continue;
            int kind = Mathf.Abs(Mathf.FloorToInt(Gen.Noise3(x * 0.03f, 8.3f, z * 0.03f, seed + 82) * 5f + 10f)) % FlowerKinds;
            if ((flowerMask & (1 << kind)) == 0) { kind = 0; while ((flowerMask & (1 << kind)) == 0) kind++; }   // (only this biome's colours)
            float tall = Cell * (0.9f + (float)rng.NextDouble() * 0.7f);
            flowerLists[kind].Add(Matrix4x4.TRS(new Vector3(x, Top(h), z), Quaternion.identity, new Vector3(Cell * 0.8f, tall, Cell * 0.8f)));
        }
        col.flowers = new Matrix4x4[FlowerKinds][];
        for (int k = 0; k < FlowerKinds; k++) col.flowers[k] = flowerLists[k].ToArray();
    }
    // from the column's grid (x, z from its corner): low enough, gentle enough, not over a cave mouth
    float[] gridH; bool[] gridCave;
    bool GridOk(float x, float z, float maxH, float maxSlope, out float h)
    {
        const int GN = (int)Size + 1;
        int i = Mathf.Clamp((int)x, 0, GN - 2), k = Mathf.Clamp((int)z, 0, GN - 2);
        float fx = x - i, fz = z - k;
        float a = gridH[i + GN * k], b = gridH[i + 1 + GN * k], c = gridH[i + GN * (k + 1)], d = gridH[i + 1 + GN * (k + 1)];
        h = Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
        if (h > maxH) return false;
        float slope = (Mathf.Abs(b - a) + Mathf.Abs(d - c)) * 0.5f + (Mathf.Abs(c - a) + Mathf.Abs(d - b)) * 0.5f;
        if (slope > maxSlope) return false;
        return !gridCave[Mathf.Clamp(Mathf.RoundToInt(x * 0.5f), 0, 8) + 9 * Mathf.Clamp(Mathf.RoundToInt(z * 0.5f), 0, 8)];
    }
    const int FlowerKinds = 5;   // red, yellow, white, purple, pink
    static readonly Color[] FlowerColours = { new Color(0.85f, 0.15f, 0.12f), new Color(0.95f, 0.8f, 0.15f), new Color(0.95f, 0.95f, 0.92f), new Color(0.55f, 0.3f, 0.8f), new Color(1f, 0.62f, 0.78f) };
    readonly List<Matrix4x4>[] flowerLists = { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() };
    // each biome's grass (how thick, what colour: a tint on the grass's own green) and flowers (how many, which colours)
    static void GrassOf(Gen.Biome b, out float grass, out Color tint, out float flowers, out int colours)
    {
        tint = Color.white; flowers = 0f; colours = 0b01111;
        switch (b)
        {
            case Gen.Biome.Meadow: grass = 1.3f; flowers = 2.5f; break;
            case Gen.Biome.Forest: grass = 1f; flowers = 0.8f; break;
            case Gen.Biome.Woodland: grass = 1f; tint = new Color(1.12f, 1f, 0.75f); flowers = 0.6f; colours = 0b00011; break;
            case Gen.Biome.Cherry: grass = 1.1f; tint = new Color(1.05f, 1.1f, 0.9f); flowers = 2f; colours = 0b10100; break;
            case Gen.Biome.Swamp: grass = 1f; tint = new Color(0.72f, 0.78f, 0.5f); flowers = 0.3f; colours = 0b01000; break;
            case Gen.Biome.Bluewood: grass = 0.7f; tint = new Color(0.7f, 0.95f, 0.95f); flowers = 0.6f; colours = 0b01100; break;
            case Gen.Biome.Jungle: grass = 1.4f; tint = new Color(0.72f, 1.12f, 0.68f); flowers = 0.5f; colours = 0b01001; break;
            case Gen.Biome.Savanna: grass = 1.2f; tint = new Color(1.4f, 1.1f, 0.55f); flowers = 0.3f; colours = 0b00010; break;
            case Gen.Biome.Taiga: case Gen.Biome.OldTaiga: grass = 0.6f; tint = new Color(0.75f, 0.88f, 0.62f); flowers = 0.25f; colours = 0b01100; break;
            case Gen.Biome.Tundra: grass = 0.55f; tint = new Color(1.15f, 1.0f, 0.6f); flowers = 0.25f; colours = 0b00100; break;
            case Gen.Biome.RockyPeaks: grass = 0.6f; tint = new Color(0.9f, 0.95f, 0.8f); flowers = 0.3f; break;
            case Gen.Biome.SpireSea: grass = 0.8f; break;
            case Gen.Biome.TropicalBeach: grass = 0.15f; tint = new Color(1.1f, 1.1f, 0.8f); break;
            default: grass = 0f; break;   // (snow, sand, salt, rock, the sea: none)
        }
    }
    static Mesh[] flowerMeshes;
    static float Snap(float v) => (Mathf.Floor(v / Cell) + 0.5f) * Cell;   // the middle of a cube

    static Material grassMat; static Mesh grassMesh;
    void DrawGrass()
    {
        if (GrassDensity <= 0f) return;
        if (grassMesh == null) grassMesh = Plants.GrassMesh();
        if (grassMat == null) { grassMat = new Material(HumanBody.SharedMaterial()) { name = "Grass", enableInstancing = true }; grassMat.SetFloat("_Weapon", 1f); grassMat.SetFloat("_Sway", 1f); grassMat.SetColor("_Base", Color.white); }
        Vector3 at = Centre();
        var rp = new RenderParams(grassMat) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false };
        float r = grassDistance + Size;
        foreach (var col in cols.Values)
        {
            if (col.grassN == 0 && col.flowers == null) continue;
            Vector3 c = new Vector3((col.c.x + 0.5f) * Size, at.y, (col.c.y + 0.5f) * Size);
            if ((c - at).sqrMagnitude > r * r) continue;
            rp.worldBounds = new Bounds(new Vector3(c.x, col.mid, c.z), new Vector3(Size + 2f, 260f, Size + 2f));   // (worked out once, not every frame)
            // (drawn straight from the column's own list: it used to be copied into another array first, every frame)
            if (col.grassN > 0)
            {
                // (tinted by the biome: _GrassTint, a plain property, so it reaches every tuft drawn)
                if (col.grassBlock == null) { col.grassBlock = new MaterialPropertyBlock(); col.grassBlock.SetColor("_GrassTint", new Color(col.grassTint.r, col.grassTint.g, col.grassTint.b, 1f)); }
                var tinted = rp; tinted.matProps = col.grassBlock;
                Graphics.RenderMeshInstanced(tinted, grassMesh, 0, col.grass, Mathf.Min(col.grassN, 1023));
            }
            if (col.flowers != null)
            {
                if (flowerMeshes == null || flowerMeshes[0] == null) { flowerMeshes = new Mesh[FlowerKinds]; for (int k = 0; k < FlowerKinds; k++) flowerMeshes[k] = Plants.FlowerMesh(FlowerColours[k]); }
                for (int k = 0; k < FlowerKinds; k++)
                    if (col.flowers[k] != null && col.flowers[k].Length > 0) Graphics.RenderMeshInstanced(rp, flowerMeshes[k], 0, col.flowers[k], col.flowers[k].Length);
            }
        }
    }
}

// on each ground chunk: lets a bullet or a punch know it hit the ground, and anything that slams into it (a body, a
// falling tree, a chunk of rock) digs a crater as big as the energy that went into it (Impacts: the same physics as
// walls, against what the ground is there: soil, sand, asphalt, rock)
public class TerrainHit : MonoBehaviour
{
    void OnCollisionEnter(Collision c) => Impacts.Ground(c, true);
}

// ------------------------------------------------------------------ one chunk: its cubes (if new) and its faces
[BurstCompile]
public struct ChunkJob : IJob
{
    public NativeArray<byte> d;
    [ReadOnly] public NativeArray<TerrainEdit> holes; public int holeCount;
    [ReadOnly] public NativeArray<float> groundK;
    [ReadOnly] public NativeArray<byte> groundMat;
    [ReadOnly] public NativeArray<int> craters;   // the craters' grids (old top, new top a column), for these holes
    [ReadOnly] public NativeArray<TerrainPath> paths; public int pathCount;
    public NativeArray<TerrainVertex> v; public NativeArray<int> tri;
    public NativeArray<int> count;
    public Vector3 origin; public int seed; public bool make;
    public bool ao;   // corner shading on (off on MAX LOW)
    public CityGround city;   // the city (city.on), read here directly: Gen's hand-over (CityHook) is left out of Burst code
    public int lod;   // the cube size: 1 (20 cm), 2 or 4 times that further off
    const int S = VoxelTerrain.S, CS = VoxelTerrain.CS; const float Cell = VoxelTerrain.Cell;

    // is a point inside a hole (a ragged ellipsoid, or a box)
    // on one of the paths (their edges a little uneven, so they look walked rather than drawn)
    bool OnPath(float x, float z)
    {
        var p = new Vector2(x, z);
        float wob = Gen.Noise3(x * 0.7f, 4.2f, z * 0.7f, 97) * 0.18f;
        for (int i = 0; i < pathCount; i++)
        {
            var e = paths[i];
            Vector2 ab = e.b - e.a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - e.a, ab) / ab.sqrMagnitude) : 0f;
            if ((p - (e.a + ab * t)).sqrMagnitude <= (e.w + wob) * (e.w + wob)) return true;
        }
        return false;
    }

    // how far round its middle a change can reach (each way)
    public static Vector3 Reach(TerrainEdit e) =>
        e.box != 0 ? e.r :
        e.r * 1.75f;   // (1.25 for its ragged edge, times up to 1.4 for the weakest ground, which gives way furthest)

    // what a cube (at p, of ground m, which gives way km: Matter.GroundK) becomes after a hole or a box
    public static byte Edit(TerrainEdit e, Vector3 p, byte m, float km)
    {
        if (e.box == 1) return Mathf.Abs(p.x - e.at.x) <= e.r.x && Mathf.Abs(p.y - e.at.y) <= e.r.y && Mathf.Abs(p.z - e.at.z) <= e.r.z ? (byte)0 : m;
        if (m == 0) return 0;
        Vector3 q = new Vector3((p.x - e.at.x) / e.r.x, (p.y - e.at.y) / e.r.y, (p.z - e.at.z) / e.r.z);
        float ragged = 1f + 0.18f * Gen.Noise3(p.x * 1.3f, p.y * 1.3f, p.z * 1.3f, 99);
        return q.magnitude <= ragged * Mathf.Min(km, 1.4f) ? (byte)0 : m;   // (weak ground gives way further, hard ground less)
    }
    // ... and after a crater: its column's old and new top (cube rows, the top solid one): between them it's dug out
    // (new below old) or filled in (new above old: only where there's nothing there already). Nothing above the old
    // top or below the new is touched, so the fill always lies on the ground and never hangs in the air.
    public static byte CraterCube(TerrainEdit e, int gx, int gy, int gz, byte m, int ot, int nt)
    {
        if (ot == nt) return m;
        if (gy > nt && gy <= ot) return 0;
        if (gy > ot && gy <= nt && m == 0)
            return e.rubble != 0 && (Gen.HashU(gx, gy, gz, 4417) & 255u) < 90u ? e.rubble : e.fill;   // (a third of it bits of the surface)
        return m;
    }
    public static byte Crater(TerrainEdit e, Vector3 p, byte m, NativeArray<int> grid)
    {
        int gx = Mathf.FloorToInt(p.x / Cell), gy = Mathf.FloorToInt(p.y / Cell), gz = Mathf.FloorToInt(p.z / Cell);
        int lx = gx - e.gx0, lz = gz - e.gz0;
        if (lx < 0 || lz < 0 || lx >= e.gw || lz >= e.gh) return m;
        int c = e.gridAt + (lz * e.gw + lx) * 2;
        return CraterCube(e, gx, gy, gz, m, grid[c], grid[c + 1]);
    }

    public void Execute()
    {
        // (a chunk that's all sky: nothing to make, nothing to draw)
        if (make && !Make()) { count[0] = 0; count[1] = 0; count[2] = 0; return; }
        Faces();
    }

    // the cubes: the land's height and steepness for every column, the caves on a coarse grid (they're big and smooth,
    // so filled in between), then each cube: ground or air, and what kind of ground; then the holes knocked out.
    // Returns false (and makes nothing) if the whole chunk is above the land.
    //
    // Kept cheap (the land's height is the costly part, 11 noises a call):
    //  - the heights are worked out once on a grid a metre (5 cubes) wider than the chunk, and the steepness comes from
    //    that grid (it's the height a metre further on each way, which the grid already has), instead of two more
    //    height calls per column
    //  - the caves' grid works out each of its columns' height once, not once per cave point up the column
    //  - a chunk that's all sky stops before the caves
    bool Make()
    {
        const int E = 5;                         // one metre, in cubes (the steepness looks this far)
        const int SE = S + E;
        var hgt = new NativeArray<float>(SE * SE, Allocator.Temp);
        float top = float.MinValue;
        for (int k = 0; k < SE; k++)
            for (int i = 0; i < SE; i++)
            {
                float x = origin.x + (i - 0.5f) * Cell, z = origin.z + (k - 0.5f) * Cell;
                float h = city.on ? city.Height(x, z) : Gen.Height(x, z, seed);
                hgt[i + SE * k] = h;
                if (i < S && k < S && h > top) top = h;
            }
        // all of it above the land (and above the bedrock): sky
        float lowest = origin.y - 0.5f * Cell;
        if (lowest >= top && lowest >= -44f) { hgt.Dispose(); return false; }
        // caves every 4 cubes (0.8 m)
        const int G = 4; int L = (S + G - 1) / G + 1;
        var cave = new NativeArray<float>(L * L * L, Allocator.Temp);
        for (int c2 = 0; c2 < L; c2++)
            for (int a = 0; a < L; a++)
            {
                float x = origin.x + (a * G - 0.5f) * Cell, z = origin.z + (c2 * G - 0.5f) * Cell;
                float h = city.on ? city.Height(x, z) : Gen.Height(x, z, seed);   // (once for the whole column of cave points)
                for (int b = 0; b < L; b++)
                {
                    float y = origin.y + (b * G - 0.5f) * Cell;
                    cave[a + L * (b + L * c2)] = city.on ? -10f : Gen.Hollow(x, y, z, seed, h - y);
                }
            }
        // the biome every 4 cubes (0.8 m: its climate takes some working out)
        const int BG = 4; int BL = S / BG + 2;
        var bio = new NativeArray<byte>(BL * BL, Allocator.Temp);
        for (int bk = 0; bk < BL; bk++)
            for (int bi = 0; bi < BL; bi++)
                bio[bi + BL * bk] = city.on ? (byte)Gen.Biome.TropicalBeach : (byte)Gen.BiomeAt(origin.x + (bi * BG - 0.5f) * Cell, origin.z + (bk * BG - 0.5f) * Cell, seed);
        var kind = new NativeArray<byte>(S, Allocator.Temp);   // one column: 0 open air, 1 solid, 2 cave (hollow, under the surface)
        for (int k = 0; k < S; k++)
            for (int i = 0; i < S; i++)
            {
                float h = hgt[i + SE * k];
                float sl = Mathf.Abs(hgt[i + E + SE * k] - h) + Mathf.Abs(hgt[i + SE * (k + E)] - h);   // (= Gen.Slope)
                float x = origin.x + (i - 0.5f) * Cell, z = origin.z + (k - 0.5f) * Cell;
                byte b = bio[(i + BG / 2) / BG + BL * ((k + BG / 2) / BG)];
                for (int j = 0; j < S; j++)
                {
                    float y = origin.y + (j - 0.5f) * Cell;
                    float depth = h - y;
                    byte m = 0; byte kd = 0;
                    if (y < -44f) { m = 4; kd = 1; }                       // bedrock
                    else if (depth > 0f)
                    {
                        float fa = (float)i / G, fb = (float)j / G, fc = (float)k / G;
                        int a0 = (int)fa, b0 = (int)fb, c0 = (int)fc;
                        float ta = fa - a0, tb = fb - b0, tc = fc - c0;
                        float h00 = Mathf.Lerp(cave[a0 + L * (b0 + L * c0)], cave[a0 + 1 + L * (b0 + L * c0)], ta);
                        float h10 = Mathf.Lerp(cave[a0 + L * (b0 + 1 + L * c0)], cave[a0 + 1 + L * (b0 + 1 + L * c0)], ta);
                        float h01 = Mathf.Lerp(cave[a0 + L * (b0 + L * (c0 + 1))], cave[a0 + 1 + L * (b0 + L * (c0 + 1))], ta);
                        float h11 = Mathf.Lerp(cave[a0 + L * (b0 + 1 + L * (c0 + 1))], cave[a0 + 1 + L * (b0 + 1 + L * (c0 + 1))], ta);
                        float hollow = Mathf.Lerp(Mathf.Lerp(h00, h10, tb), Mathf.Lerp(h01, h11, tb), tc);
                        if (hollow <= 0f) { m = city.on ? city.Material(x, y, z, depth) : Gen.Material(x, y, z, seed, depth, sl, b); kd = 1; }
                        else kd = depth > 1.5f ? (byte)2 : (byte)0;
                        // a village path: the top of the ground trodden bare
                        if (pathCount > 0 && depth < 0.45f && (m == 1 || m == 7 || m == 2 || m == 13 || m == 16 || m == 19) && OnPath(x, z)) m = 9;
                    }
                    d[i + S * (j + S * k)] = m;
                    kind[j] = kd;
                }
                // ---- the caves' insides, down this column. Every gap of cave (with rock above and below it in this
                // chunk) gets dripstone: cones hanging from the ceiling and rising from the floor, centred on points
                // every 60 cm or so (some of them), sharp at the tip. Deep down, in some places, they're glowing
                // crystal instead, and the odd crystal grows in the ceiling. Cave floors in the wet lands grow moss.
                {
                    int sx = Mathf.FloorToInt(x / 0.6f), sz = Mathf.FloorToInt(z / 0.6f);
                    uint sh = Gen.HashU(sx, 7, sz, seed + 77);
                    float ox = (sx + 0.25f + (sh & 255u) / 255f * 0.5f) * 0.6f, oz = (sz + 0.25f + (sh >> 8 & 255u) / 255f * 0.5f) * 0.6f;
                    float sd = Mathf.Sqrt((x - ox) * (x - ox) + (z - oz) * (z - oz));
                    float sr = 0.28f + (sh >> 16 & 15u) / 15f * 0.3f;
                    bool spike = (sh >> 20 & 3u) == 0u && sd < sr;
                    float taper = spike ? 1f - sd / sr : 0f;
                    float lenTop = (0.6f + (sh >> 22 & 31u) / 31f * 2.6f) * taper, lenBot = (0.3f + (sh >> 27 & 31u) / 31f * 1.6f) * taper;
                    bool lush = b == (byte)Gen.Biome.Jungle || b == (byte)Gen.Biome.Swamp || b == (byte)Gen.Biome.OldTaiga || b == (byte)Gen.Biome.Cherry;
                    for (int j = 1; j < S - 1; j++)
                    {
                        if (kind[j] != 2) continue;
                        // the gap this cave cube is in
                        int lo = j; while (lo > 0 && kind[lo - 1] == 2) lo--;
                        int hi = j; while (hi < S - 1 && kind[hi + 1] == 2) hi++;
                        bool floor = lo > 0 && kind[lo - 1] == 1, ceiling = hi < S - 1 && kind[hi + 1] == 1;
                        float y0 = origin.y + (lo - 0.5f) * Cell;
                        bool geode = y0 < -12f && Gen.Noise3(x * 0.04f, y0 * 0.04f, z * 0.04f, seed + 78) > 0.38f;
                        byte drip = geode ? (byte)24 : (byte)25;
                        for (int q = lo; q <= hi; q++)
                        {
                            float fromTop = (hi - q + 1) * Cell, fromBot = (q - lo + 1) * Cell;
                            if ((ceiling && fromTop <= lenTop) || (floor && fromBot <= lenBot)) d[i + S * (q + S * k)] = drip;
                        }
                        // the floor and the ceiling of the gap
                        if (floor)
                        {
                            int fi = i + S * (lo - 1 + S * k);
                            byte fm = d[fi];
                            if (fm == 3 || fm == 4 || fm == 2 || fm == 22)
                            {
                                if (lush && Gen.Noise3(x * 0.3f, y0 * 0.3f, z * 0.3f, seed + 79) > -0.2f) d[fi] = 23;
                                else if (geode) d[fi] = 24;
                            }
                        }
                        if (ceiling && origin.y + hi * Cell < -12f)
                        {
                            int ci = i + S * (hi + 1 + S * k);
                            if ((Gen.HashU(i + (int)(origin.x / Cell), hi + (int)(origin.y / Cell), k + (int)(origin.z / Cell), seed + 80) & 63u) == 0u) d[ci] = 24;
                        }
                        j = hi;
                    }
                }
            }
        bio.Dispose(); kind.Dispose();
        hgt.Dispose(); cave.Dispose();
        // the holes
        for (int hI = 0; hI < holeCount; hI++)
        {
            var e = holes[hI];
            Vector3 rr = Reach(e);
            int i0 = Mathf.Max(0, Mathf.FloorToInt((e.at.x - rr.x - origin.x) / Cell) + 1), i1 = Mathf.Min(S - 1, Mathf.CeilToInt((e.at.x + rr.x - origin.x) / Cell) + 1);
            int j0 = Mathf.Max(0, Mathf.FloorToInt((e.at.y - rr.y - origin.y) / Cell) + 1), j1 = Mathf.Min(S - 1, Mathf.CeilToInt((e.at.y + rr.y - origin.y) / Cell) + 1);
            int k0 = Mathf.Max(0, Mathf.FloorToInt((e.at.z - rr.z - origin.z) / Cell) + 1), k1 = Mathf.Min(S - 1, Mathf.CeilToInt((e.at.z + rr.z - origin.z) / Cell) + 1);
            for (int k = k0; k <= k1; k++)
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        int idx = i + S * (j + S * k);
                        byte m = d[idx];
                        Vector3 cp = origin + new Vector3(i - 0.5f, j - 0.5f, k - 0.5f) * Cell;
                        if (e.box == 2) d[idx] = Crater(e, cp, m, craters);
                        else if (m != 0) d[idx] = Edit(e, cp, m, groundK[m]);
                    }
        }
        return true;
    }

    // the faces of the cubes that show, merged into the biggest rectangles of one kind of ground (slice by slice, each
    // of the six ways a face can point)
    // The faces. Close by (lod 1) straight from the cubes; further off (lod 2 or 4) from a coarser copy where each
    // 2 x 2 x 2 (or 4 x 4 x 4) block of cubes becomes one big cube if at least half of it is ground, coloured by its
    // topmost cube (so the grass stays on top).
    // Every chunk draws its own sides (the four round it; a coarse one its top and bottom too) as if there were nothing
    // past them: where it meets a chunk drawn at another detail the two don't quite line up, and this closes the gap
    // with a small step instead of a slit you'd see the sky through. (Against solid ground those sides are hidden, and
    // being flat rock they merge into a few big faces.)
    void Faces()
    {
        if (lod <= 1) { Mesh(d, CS, S, Cell, true); return; }
        int n = CS / lod, gs = n + 2;
        var g = new NativeArray<byte>(gs * gs * gs, Allocator.Temp);   // (cleared: all round it, nothing)
        int F = lod, half = F * F * F;
        for (int cz = 0; cz < n; cz++)
            for (int cy = 0; cy < n; cy++)
                for (int cx = 0; cx < n; cx++)
                {
                    int solidN = 0; byte top = 0;
                    for (int y = F - 1; y >= 0; y--)
                        for (int z = 0; z < F; z++)
                            for (int x = 0; x < F; x++)
                            {
                                byte m = d[(cx * F + x + 1) + S * ((cy * F + y + 1) + S * (cz * F + z + 1))];
                                if (m == 0) continue;
                                solidN++;
                                if (top == 0) top = m;
                            }
                    if (solidN * 2 >= half) g[(cx + 1) + gs * ((cy + 1) + gs * (cz + 1))] = top;
                }
        Mesh(g, n, gs, Cell * F, false);
        g.Dispose();
    }

    // g: the cubes, n a side plus a ring round them (gs = n + 2), each cell big. sidesOpen: the four sides round the
    // chunk drawn as if nothing were past them (a coarse copy has nothing in its ring anyway, so all six are)
    void Mesh(NativeArray<byte> g, int n, int gs, float cell, bool sidesOpen)
    {
        int nv = 0, nt = 0, cap = v.Length; bool over = false;
        // each face: its material, and (bits 8-15) how shaded each of its 4 corners is. Faces only merge with ones that
        // match on both, so the corner shading never smears across a merged face.
        var mask = new NativeArray<int>(n * n, Allocator.Temp);
        // how many cubes there are in each layer, each way (only the chunk's own cubes across the layer): a layer with
        // none has no faces, and nothing shows against a layer that's full. Deep rock and open sky skip almost every slice.
        var solid = new NativeArray<int>(3 * gs, Allocator.Temp);
        for (int z = 1; z <= n; z++)
            for (int y = 0; y < gs; y++)
                for (int x = 0; x < gs; x++)
                {
                    if (g[x + gs * (y + gs * z)] == 0) continue;
                    bool inX = x >= 1 && x <= n, inY = y >= 1 && y <= n;
                    if (inY) solid[0 * gs + x]++;          // layers across x: count y and z inside
                    if (inX) solid[1 * gs + y]++;          // across y: x and z inside
                }
        for (int z = 0; z < gs; z++)
            for (int y = 1; y <= n; y++)
                for (int x = 1; x <= n; x++)
                    if (g[x + gs * (y + gs * z)] != 0) solid[2 * gs + z]++;   // across z: x and y inside
        int Full = n * n;
        for (int dI = 0; dI < 3 && !over; dI++)
        {
            int uI = (dI + 1) % 3, wI = (dI + 2) % 3;
            bool openAxis = sidesOpen && dI != 1;   // (x and z: the sides)
            for (int back = 0; back < 2 && !over; back++)
            {
                int dir = back == 0 ? 1 : -1;
                for (int s = 0; s < n && !over; s++)
                {
                    bool edge = openAxis && (s + dir < 0 || s + dir >= n);   // the layer past it is outside the chunk
                    if (solid[dI * gs + s + 1] == 0 || (!edge && solid[dI * gs + s + 1 + dir] == Full)) continue;
                    for (int jw = 0; jw < n; jw++)
                        for (int iu = 0; iu < n; iu++)
                        {
                            int x = 0, y = 0, z = 0;
                            Set(ref x, ref y, ref z, dI, s); Set(ref x, ref y, ref z, uI, iu); Set(ref x, ref y, ref z, wI, jw);
                            byte m = g[(x + 1) + gs * ((y + 1) + gs * (z + 1))];
                            int f = 0;
                            if (m != 0)
                            {
                                int ax = x + (dI == 0 ? dir : 0), ay = y + (dI == 1 ? dir : 0), az = z + (dI == 2 ? dir : 0);
                                if (edge || g[(ax + 1) + gs * ((ay + 1) + gs * (az + 1))] == 0)
                                    f = m | (ao ? Corners(g, gs, ax, ay, az, uI, wI) << 8 : 0xFF00);
                            }
                            mask[iu + n * jw] = f;
                        }
                    for (int jw = 0; jw < n && !over; jw++)
                        for (int iu = 0; iu < n;)
                        {
                            int m = mask[iu + n * jw];
                            if (m == 0) { iu++; continue; }
                            int wd = 1; while (iu + wd < n && mask[iu + wd + n * jw] == m) wd++;
                            int ht = 1; bool ok = true;
                            while (jw + ht < n && ok)
                            {
                                for (int q = 0; q < wd; q++) if (mask[iu + q + n * (jw + ht)] != m) { ok = false; break; }
                                if (ok) ht++;
                            }
                            for (int a = 0; a < ht; a++) for (int q = 0; q < wd; q++) mask[iu + q + n * (jw + a)] = 0;
                            if (nv + 4 > cap || nt + 6 > tri.Length) { over = true; break; }
                            Vector3 o = Vector3.zero; o[dI] = (s + (dir > 0 ? 1 : 0)) * cell; o[uI] = iu * cell; o[wI] = jw * cell;
                            Vector3 du = Vector3.zero; du[uI] = wd * cell;
                            Vector3 dw = Vector3.zero; dw[wI] = ht * cell;
                            Vector3 nn = Vector3.zero; nn[dI] = dir;
                            Color col = Gen.MaterialColour((byte)(m & 0xFF));
                            if (dI == 1 && dir < 0) col *= 0.8f;           // undersides (cave roofs) a little darker
                            int c = m >> 8;   // the corners' shading: (u0,w0) (u1,w0) (u1,w1) (u0,w1), 2 bits each, 3 = open
                            Quad(ref nv, ref nt, o, o + du, o + du + dw, o + dw, nn, col, c & 3, (c >> 2) & 3, (c >> 4) & 3, (c >> 6) & 3, groundMat[m & 0xFF]);
                            iu += wd;
                        }
                }
            }
        }
        mask.Dispose(); solid.Dispose();
        count[0] = over ? 0 : nv; count[1] = over ? 0 : nt; count[2] = over ? 1 : 0;
    }

    static void Set(ref int x, ref int y, ref int z, int axis, int val) { if (axis == 0) x = val; else if (axis == 1) y = val; else z = val; }

    // Corner shading (the classic voxel ambient occlusion): looking from the air in front of a face, each of its corners
    // is darker for every cube next to it there: the two along its edges and the one diagonally out. 3 = nothing there,
    // 0 = tucked right into a corner. (ax, ay, az: the air cell in front of the face, chunk coordinates.)
    static int Corners(NativeArray<byte> g, int gs, int ax, int ay, int az, int uI, int wI)
    {
        int r = 0;
        for (int k = 0; k < 4; k++)
        {
            int cu = (k == 1 || k == 2) ? 1 : -1, cw = k >= 2 ? 1 : -1;   // (u0,w0) (u1,w0) (u1,w1) (u0,w1)
            int s1 = Solid(g, gs, ax, ay, az, uI, cu, wI, 0), s2 = Solid(g, gs, ax, ay, az, uI, 0, wI, cw), sc = Solid(g, gs, ax, ay, az, uI, cu, wI, cw);
            int level = s1 == 1 && s2 == 1 ? 0 : 3 - (s1 + s2 + sc);
            r |= level << (2 * k);
        }
        return r;
    }
    static int Solid(NativeArray<byte> g, int gs, int x, int y, int z, int uI, int du, int wI, int dw)
    {
        if (uI == 0) x += du; else if (uI == 1) y += du; else z += du;
        if (wI == 0) x += dw; else if (wI == 1) y += dw; else z += dw;
        // (the corner of a side drawn open can look one past the ring: counted as nothing there)
        if (x < -1 || y < -1 || z < -1 || x > gs - 2 || y > gs - 2 || z > gs - 2) return 0;
        return g[(x + 1) + gs * ((y + 1) + gs * (z + 1))] != 0 ? 1 : 0;
    }

    // how dark each corner-shading level is (0 tucked into a corner .. 3 open)
    // (the shade darkens the colour only: the alpha is the material's own, which the shader reads: 0.8 glows)
    static Color Shaded(Color c, int level) { float k = Shade(level); return new Color(c.r * k, c.g * k, c.b * k, c.a); }
    static float Shade(int level) => level == 0 ? 0.52f : level == 1 ? 0.7f : level == 2 ? 0.86f : 1f;

    void Quad(ref int nv, ref int nt, Vector3 a, Vector3 b, Vector3 cc, Vector3 dd, Vector3 nn, Color col, int la, int lb, int lc, int ld, byte mat)
    {
        // (the normal is always straight along an axis: -1, 0 or 1, which 8 bits hold exactly; its 4th byte, which the
        // normal doesn't need, says what the ground's made of: Matter.M, for the shader's look)
        var tv = new TerrainVertex { nx = (sbyte)(nn.x * 127f), ny = (sbyte)(nn.y * 127f), nz = (sbyte)(nn.z * 127f), nw = (sbyte)mat };
        // (the shade darkens the colour only: the alpha stays 1, the shader reads alpha for other things)
        tv.pos = a; tv.col = Shaded(col, la); v[nv] = tv;
        tv.pos = b; tv.col = Shaded(col, lb); v[nv + 1] = tv;
        tv.pos = cc; tv.col = Shaded(col, lc); v[nv + 2] = tv;
        tv.pos = dd; tv.col = Shaded(col, ld); v[nv + 3] = tv;
        // split along the diagonal that keeps the shading even (the other way it shows as a crease)
        bool flip = la + lc < lb + ld;
        int i0 = flip ? 1 : 0;   // the quad as (i0, i0+1, i0+2), (i0, i0+2, i0+3), going round from b instead of a
        int A = nv + i0, B = nv + (i0 + 1) % 4, C = nv + (i0 + 2) % 4, D = nv + (i0 + 3) % 4;
        if (Vector3.Dot(Vector3.Cross(b - a, cc - a), nn) >= 0f) { tri[nt] = A; tri[nt + 1] = B; tri[nt + 2] = C; tri[nt + 3] = A; tri[nt + 4] = C; tri[nt + 5] = D; }
        else { tri[nt] = A; tri[nt + 1] = C; tri[nt + 2] = B; tri[nt + 3] = A; tri[nt + 4] = D; tri[nt + 5] = C; }
        nv += 4; nt += 6;
    }
}

// the collider of a finished chunk, baked off the main thread
public struct BakeJob : IJob
{
    public EntityId mesh;
    public void Execute() { Physics.BakeMesh(mesh, false); }
}

// ------------------------------------------------------------------ the shape of the land (Burst-friendly: plain maths)
public static class Gen
{
    static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);
    public static uint HashU(int x, int y, int z, int s) => Hash(x, y, z, s);
    static uint Hash(int x, int y, int z, int s)
    {
        unchecked
        {
            uint h = (uint)x * 0x8da6b343u ^ (uint)y * 0xd8163841u ^ (uint)z * 0xcb1ab31fu ^ (uint)s * 0x165667b1u;
            h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12; h *= 0x297a2d39u; h ^= h >> 15;
            return h;
        }
    }
    static float Grad(uint h, float x, float y, float z)
    {
        int k = (int)(h & 15u);
        float u = k < 8 ? x : y;
        float v = k < 4 ? y : (k == 12 || k == 14 ? x : z);
        return ((k & 1) == 0 ? u : -u) + ((k & 2) == 0 ? v : -v);
    }
    // smooth noise, about -1 to 1
    public static float Noise3(float x, float y, float z, int s)
    {
        int X = Mathf.FloorToInt(x), Y = Mathf.FloorToInt(y), Z = Mathf.FloorToInt(z);
        float fx = x - X, fy = y - Y, fz = z - Z;
        float u = Fade(fx), v = Fade(fy), w = Fade(fz);
        float a = Mathf.Lerp(Grad(Hash(X, Y, Z, s), fx, fy, fz), Grad(Hash(X + 1, Y, Z, s), fx - 1f, fy, fz), u);
        float b = Mathf.Lerp(Grad(Hash(X, Y + 1, Z, s), fx, fy - 1f, fz), Grad(Hash(X + 1, Y + 1, Z, s), fx - 1f, fy - 1f, fz), u);
        float c = Mathf.Lerp(Grad(Hash(X, Y, Z + 1, s), fx, fy, fz - 1f), Grad(Hash(X + 1, Y, Z + 1, s), fx - 1f, fy, fz - 1f), u);
        float d = Mathf.Lerp(Grad(Hash(X, Y + 1, Z + 1, s), fx, fy - 1f, fz - 1f), Grad(Hash(X + 1, Y + 1, Z + 1, s), fx - 1f, fy - 1f, fz - 1f), u);
        return Mathf.Lerp(Mathf.Lerp(a, b, v), Mathf.Lerp(c, d, v), w);
    }

    // ---- the land
    // Biomes come from the climate, like Minecraft's: five slow, broad noises over the world.
    //  - temperature: frozen, cold, temperate, warm, hot (in that order across the land, so a hot biome never touches a
    //    cold one: there's always temperate country between)
    //  - humidity: dry, normal, wet
    //  - continentalness: the ocean, the coast (beaches), the land
    //  - erosion: where the land rises into mountains (and what kind follows the temperature)
    //  - weirdness: the rare ones, our own: the Spire Sea (stone needles towering out of the ocean), the Salt Flats (a
    //    white crust dead flat to the horizon, with mirror pools), the Bluewood (tall slender trees with teal-blue
    //    leaves over mossy hills), the Titan Peaks (snow mountains absurdly high), and the cherry groves
    // The land's shape is a blend of a few shapes (flat plains, hills, dunes, the canyon plateau, swamp, salt flats,
    // peaks, the alpine ranges, the titans, the ocean floor, beaches, the spires), each weighted smoothly by the
    // climate, so one biome rolls into the next. The biome (for the ground's colour and what grows) is whichever the
    // climate is in.
    public enum Biome : byte
    {
        Ocean, Beach, TropicalBeach, SpireSea,
        Snowfields, SnowyTaiga, Titan, SnowyPeaks,
        Tundra, Taiga, OldTaiga,
        Meadow, Forest, Swamp, Cherry, RockyPeaks,
        Savanna, Woodland, Jungle,
        Badlands, Desert, Mesa,
        SaltFlats, Bluewood,
    }
    public static readonly string[] BiomeNames =
    {
        "Ocean", "Beach", "Tropical beach", "Spire Sea", "Snowfields", "Snowy taiga", "Titan peaks", "Snowy peaks",
        "Tundra", "Taiga", "Old-growth taiga", "Meadow", "Forest", "Swamp", "Cherry grove", "Rocky peaks",
        "Savanna", "Woodland", "Jungle", "Badlands canyon", "Desert", "Mesa", "Salt Flats", "Bluewood",
    };
    // the lakes' and rivers' surface (the water draws itself at this height wherever the land is lower)
    public const float Water = -1f;
    // the high rivers on the badlands plateau: their water line, and the plateau's top
    public const float HighWater = 44.4f, Plateau = 46f;
    static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
    static float Step(float v, float edge, float w) => Smooth(edge - w, edge + w, v);   // (0 below the edge, 1 above)

    // the climate at a point
    public struct Climate { public float t, m, c, e, w; }
    // the edges between the bands
    const float T0 = -0.25f, T1 = -0.11f, T2 = 0.1f, T3 = 0.24f;   // frozen | cold | temperate | warm | hot
    const float M0 = -0.12f, M1 = 0.13f;                          // dry | normal | wet
    const float C0 = -0.27f, C1 = -0.19f;                         // ocean | coast | land
    const float E0 = 0.2f;                                        // lowland | mountains
    const float W0 = 0.27f;                                       // ordinary | rare
    const float BW = 0.025f;                                      // (how wide a blend between two bands is)
    public static Climate ClimateAt(float x, float z, int s)
    {
        Climate c;
        c.t = Noise3(x / 2300f, 2.3f, z / 2300f, s + 100) + Noise3(x / 520f, 4.1f, z / 520f, s + 101) * 0.05f;
        c.m = Noise3(x / 1600f, 6.7f, z / 1600f, s + 102) + Noise3(x / 450f, 1.9f, z / 450f, s + 103) * 0.05f;
        c.c = Noise3(x / 2800f, 3.1f, z / 2800f, s + 104) + Noise3(x / 700f, 8.2f, z / 700f, s + 105) * 0.07f + 0.05f;
        c.e = Noise3(x / 1000f, 5.3f, z / 1000f, s + 106) + Noise3(x / 330f, 7.4f, z / 330f, s + 107) * 0.06f;
        c.w = Noise3(x / 800f, 9.6f, z / 800f, s + 108);
        return c;
    }
    static int TBand(float t) => t < T0 ? 0 : t < T1 ? 1 : t < T2 ? 2 : t < T3 ? 3 : 4;
    static int MBand(float m) => m < M0 ? 0 : m < M1 ? 1 : 2;

    // which biome a point is in
    public static Biome BiomeAt(float x, float z, int s)
    {
        bool city = false; CityHook.Flag(ref city); if (city) return Biome.TropicalBeach;   // (the city: CityMap)
        return Classify(ClimateAt(x, z, s));
    }
    public static Biome Classify(Climate c)
    {
        int tb = TBand(c.t), mb = MBand(c.m);
        bool rare = c.w > W0;
        if (c.c < C0) return rare ? Biome.SpireSea : Biome.Ocean;
        if (c.c < C1) return tb >= 3 ? Biome.TropicalBeach : tb == 0 ? Biome.Snowfields : Biome.Beach;
        if (c.e > E0)
            return tb == 0 ? (rare ? Biome.Titan : Biome.SnowyPeaks) : tb == 1 ? Biome.SnowyPeaks : tb == 4 ? Biome.Mesa : Biome.RockyPeaks;
        switch (tb)
        {
            case 0: return mb == 2 ? Biome.SnowyTaiga : Biome.Snowfields;
            case 1: return mb == 0 ? Biome.Tundra : mb == 1 ? Biome.Taiga : Biome.OldTaiga;
            case 2: return rare ? (mb < 2 ? Biome.Cherry : Biome.Bluewood) : mb == 0 ? Biome.Meadow : mb == 1 ? Biome.Forest : Biome.Swamp;
            case 3: return mb == 0 ? Biome.Savanna : mb == 1 ? Biome.Woodland : Biome.Jungle;
            default: return mb == 0 ? (rare ? Biome.SaltFlats : Biome.Badlands) : mb == 1 ? Biome.Desert : Biome.Jungle;
        }
    }
    // how wooded a biome is (0 bare to 1 thick forest), and the colour of its crowns from afar (the far horizon)
    public static float TreeCover(Biome b)
    {
        switch (b)
        {
            case Biome.Forest: case Biome.Jungle: case Biome.OldTaiga: case Biome.SnowyTaiga: return 1f;
            case Biome.Taiga: case Biome.Woodland: case Biome.Swamp: case Biome.Cherry: return 0.8f;
            case Biome.Meadow: case Biome.Savanna: case Biome.RockyPeaks: case Biome.TropicalBeach: return 0.25f;
            case Biome.Bluewood: return 0.9f;
            case Biome.Tundra: case Biome.SnowyPeaks: case Biome.Snowfields: case Biome.SpireSea: return 0.15f;
            default: return 0f;
        }
    }
    public static Color Canopy(Biome b)
    {
        switch (b)
        {
            case Biome.Cherry: return new Color(0.9f, 0.6f, 0.72f);
            case Biome.Jungle: return new Color(0.12f, 0.38f, 0.1f);
            case Biome.Taiga: case Biome.OldTaiga: case Biome.Tundra: return new Color(0.12f, 0.25f, 0.14f);
            case Biome.SnowyTaiga: case Biome.Snowfields: case Biome.SnowyPeaks: return new Color(0.6f, 0.66f, 0.66f);
            case Biome.Woodland: return new Color(0.6f, 0.38f, 0.14f);
            case Biome.Savanna: return new Color(0.36f, 0.42f, 0.17f);
            case Biome.Swamp: return new Color(0.2f, 0.28f, 0.12f);
            case Biome.Bluewood: return new Color(0.16f, 0.42f, 0.5f);
            default: return new Color(0.17f, 0.30f, 0.12f);
        }
    }
    public static bool Frozen(Biome b) => b == Biome.Snowfields || b == Biome.SnowyTaiga || b == Biome.Titan || b == Biome.SnowyPeaks || b == Biome.Tundra;
    public static bool Sandy(Biome b) => b == Biome.Desert || b == Biome.Badlands || b == Biome.Mesa;

    static float Ridge(float x, float z, float scale, int s) { float r = 1f - Mathf.Abs(Noise3(x / scale, 1.9f, z / scale, s)); return r * r; }
    // the river noise (and the badlands' canyons): where it's near nothing there's water
    static float River(float x, float z, int s)
    {
        float wob = Noise3(x / 90f, 6.6f, z / 90f, s + 41) * 0.12f;
        return Mathf.Abs(Noise3(x / 340f, 8.8f, z / 340f, s + 40) + wob);
    }
    // the plateau's high rivers (near nothing: the channel), only in some stretches of it
    static float HighRiverAt(float x, float z, int s)
    {
        if (Noise3(x / 520f, 7.1f, z / 520f, s + 122) < 0.05f) return 1f;
        float wob = Noise3(x / 70f, 3.2f, z / 70f, s + 121) * 0.1f;
        return Mathf.Abs(Noise3(x / 210f, 5.4f, z / 210f, s + 120) + wob);
    }

    // the shapes the land can take (blended by the climate)
    const int ShOcean = 0, ShBeach = 1, ShIsle = 2, ShPlains = 3, ShHills = 4, ShSwamp = 5, ShDunes = 6, ShCanyon = 7, ShPeaks = 8, ShAlpine = 9, ShTitan = 10, Shapes = 11;

    public static float Height(float x, float z, int s)
    {
        bool city = false; float ch = 0f; CityHook.Height(x, z, ref city, ref ch); if (city) return ch;   // (the city: CityMap)
        var c = ClimateAt(x, z, s);
        // the bands, each a weight (they add up to 1, blending over a little at each edge)
        float pT0 = Step(c.t, T0, BW), pT1 = Step(c.t, T1, BW), pT2 = Step(c.t, T2, BW), pT3 = Step(c.t, T3, BW);
        float frozen = 1f - pT0, cold = pT0 - pT1, temperate = pT1 - pT2, warm = pT2 - pT3, hot = pT3;
        float pM0 = Step(c.m, M0, BW), pM1 = Step(c.m, M1, BW);
        float dry = 1f - pM0, mid = pM0 - pM1, wet = pM1;
        float pC0 = Step(c.c, C0, 0.02f), pC1 = Step(c.c, C1, 0.02f);
        float ocean = 1f - pC0, coast = pC0 - pC1, land = pC1;
        float mount = Step(c.e, E0, 0.04f) * land, low = land - mount;
        float rare = Step(c.w, W0, 0.03f);
        // how much of each shape
        float w0 = ocean, w2 = ocean * rare;   // (the ocean floor; the Spire Sea's needles rise out of it)
        float w1 = coast;
        float wPlains = low * (frozen * (1f - wet) + cold * dry + temperate * dry * (1f - rare) + warm * dry);
        float wHills = low * (frozen * wet + cold * (mid + wet) + temperate * (mid * (1f - rare) + rare) + warm * (mid + wet) + hot * wet);
        float wSwamp = low * temperate * wet * (1f - rare);
        float wDunes = low * hot * mid;
        float wCanyon = low * hot * dry * (1f - rare) + mount * hot;
        float wSalt = low * hot * dry * rare;
        float wPeaks = mount * (temperate + warm);
        float wAlpine = mount * (cold + frozen * (1f - rare));
        float wTitan = mount * frozen * rare;

        float n = 0f, a = 1f, f = 1f / 180f, tot = 0f;
        for (int o = 0; o < 4; o++) { n += Noise3(x * f, 0.37f, z * f, s + o) * a; tot += a; a *= 0.5f; f *= 2f; }
        n /= tot;
        float rough = Noise3(x / 30f, 3.3f, z / 30f, s + 20) * 2f + Noise3(x / 13f, 5.1f, z / 13f, s + 21) * 0.6f;
        float rv = River(x, z, s);
        float h = 0f, steep = 0f;
        if (w0 > 0.001f) h += w0 * (-15f + n * 10f + rough * 0.4f);
        if (w1 > 0.001f) h += w1 * (Water + 0.7f + n * 2.5f + rough * 0.15f);
        if (w2 > 0.001f)
        {
            // the Spire Sea: a stone needle in some of the 34 m cells, sheer-sided, 20-60 m out of the water, its top
            // a little dome (added to the sea floor where it stands)
            float gx = x / 34f, gz = z / 34f; int ix = Mathf.FloorToInt(gx), iz = Mathf.FloorToInt(gz);
            float spire = 0f;
            for (int oz = -1; oz <= 1; oz++) for (int ox = -1; ox <= 1; ox++)
                {
                    uint hh = Hash(ix + ox, 3, iz + oz, s + 144);
                    if ((hh & 3u) == 0u) continue;   // (three cells in four have one)
                    float cx = ix + ox + 0.2f + (hh >> 4 & 255u) / 255f * 0.6f, cz = iz + oz + 0.2f + (hh >> 12 & 255u) / 255f * 0.6f;
                    float r = 3.5f + (hh >> 20 & 15u) / 15f * 6f, tall = 22f + (hh >> 24 & 63u) / 63f * 40f;
                    float d = Mathf.Sqrt((gx - cx) * (gx - cx) + (gz - cz) * (gz - cz)) * 34f;
                    float wob = 1f + 0.18f * Noise3(x / 4f, (hh & 255u) * 0.1f, z / 4f, s + 145);
                    float side = 1f - Smooth(r * 0.82f * wob, r * wob, d);           // (sheer)
                    float dome = Mathf.Max(0f, 1f - d / r) * 2.5f;
                    spire = Mathf.Max(spire, side * (tall + 15f + dome));
                }
            h += w2 * spire;
        }
        if (wPlains > 0.001f) h += wPlains * (3f + n * 10f + Noise3(x / 70f, 4.4f, z / 70f, s + 22) * 2f + rough * 0.6f);
        if (wHills > 0.001f)
        {
            float hills = Noise3(x / 70f, 4.4f, z / 70f, s + 22) * 7f;
            // rocky crags: sharp outcrops a few metres high, in patches
            float crag = Mathf.Max(0f, Noise3(x / 21f, 7.3f, z / 21f, s + 23) - 0.18f) * 22f * Smooth(0.0f, 0.25f, Noise3(x / 160f, 2.8f, z / 160f, s + 24));
            h += wHills * (5f + n * 28f + hills + crag + rough); steep += wHills * crag * 2f;
        }
        if (wSwamp > 0.001f) h += wSwamp * (Water + 0.35f + n * 2f + Noise3(x / 9f, 1.4f, z / 9f, s + 141) * 0.5f);
        // the Salt Flats: dead flat, a hand above the water, with shallow pools where it dips a little under
        if (wSalt > 0.001f) h += wSalt * (Water + 0.25f + Noise3(x / 55f, 2.8f, z / 55f, s + 146) * 0.5f + Noise3(x / 13f, 6.1f, z / 13f, s + 147) * 0.12f);
        if (wDunes > 0.001f)
        {
            // dunes: long ridges across the wind, crests sharp, their lengths wandering
            float dx = x * 0.8f + z * 0.6f, dz = -x * 0.6f + z * 0.8f;
            float dune = Ridge(dx * 0.5f, dz * 2.2f, 40f, s + 142) * 9f + Ridge(dx, dz * 1.4f, 14f, s + 143) * 2.5f;
            h += wDunes * (4f + n * 9f + dune);
        }
        if (wCanyon > 0.001f) h += wCanyon * Canyon(x, z, s, rv, rough, mount);
        if (wPeaks > 0.001f)
        {
            float r1 = Ridge(x, z, 230f, s + 12), r2 = Ridge(x, z, 95f, s + 13), r3 = Ridge(x, z, 38f, s + 14);
            float peaks = (r1 * r1 * 0.55f + r1 * r2 * 0.3f + r1 * r2 * r3 * 0.15f) * 110f;
            h += wPeaks * (8f + n * 20f + peaks + rough); steep += wPeaks * peaks;
        }
        if (wAlpine + wTitan > 0.001f)
        {
            // the high mountains: ridged noise piled up, so the peaks are jagged all the way up (the titans: the same
            // ranges, absurdly high)
            float r1 = Ridge(x, z, 420f, s + 130), r2 = Ridge(x, z, 160f, s + 131), r3 = Ridge(x, z, 60f, s + 132), r4 = Ridge(x, z, 22f, s + 133);
            float big = Smooth(-0.25f, 0.35f, Noise3(x / 600f, 6.2f, z / 600f, s + 134));
            float ridge = r1 * r1; ridge *= ridge;
            float shape = ridge * 0.6f + ridge * r2 * 0.28f + ridge * r2 * r3 * 0.1f + ridge * r2 * r3 * r4 * 0.02f;
            if (wAlpine > 0.001f) { float p = shape * (110f + 150f * big); h += wAlpine * (6f + n * 18f + p + rough * 1.5f); steep += wAlpine * p; }
            if (wTitan > 0.001f) { float p = (r1 * r1 * 0.55f + r1 * r2 * 0.3f + r1 * r2 * r3 * 0.12f + r1 * r2 * r3 * r4 * 0.03f) * 620f; h += wTitan * (40f + n * 30f + p + rough * 2f); steep += wTitan * p; }
        }
        // rivers: where the river noise crosses zero the land is cut down to a channel under the water, with sloping
        // banks; mountains keep their shape (the rivers wind round them); the canyons are their own river valleys,
        // and the sea needs none
        float bank = Mathf.Max(Smooth(0.012f, 0.07f, rv), Mathf.Clamp01(steep / 14f));
        bank = Mathf.Lerp(bank, 1f, Mathf.Clamp01(wCanyon + ocean + wSalt));
        float bed = Water - 1.4f;
        if (h > bed) h = bed + (h - bed) * bank;
        return h;
    }

    // the badlands: a high flat plateau with its high rivers' channels cut into it, cut by the rivers into deep stepped
    // canyons (ledges and cliffs, like the Grand Canyon), with buttes left standing in them (the mesas: higher)
    static float Canyon(float x, float z, int s, float rv, float rough, float mount)
    {
        float top = Plateau + Mathf.Max(0f, rough) * 0.5f + mount * 30f;
        float chan = Smooth(0.03f, 0.06f, HighRiverAt(x, z, s));
        top = Mathf.Lerp(HighWater - 1.8f, top, Mathf.Max(chan, mount));
        float t = Smooth(0.02f, 0.26f, rv);
        float ts = t * 5f + Noise3(x / 26f, 9.4f, z / 26f, s + 111) * 0.3f;
        float step = Mathf.Floor(ts) + Smooth(0.72f, 1f, ts - Mathf.Floor(ts));
        float terr = Mathf.Clamp01(step / 5f);
        float floorH = Mathf.Lerp(Water - 1.4f, Water + 0.7f, Smooth(0.006f, 0.02f, rv));
        float dh = Mathf.Lerp(floorH, top, terr);
        float b = Noise3(x / 48f, 3.9f, z / 48f, s + 112);
        float butte = Smooth(0.3f, 0.33f, b) * Smooth(0.04f, 0.06f, rv) * (1f - Smooth(0.2f, 0.25f, rv));
        return Mathf.Lerp(dh, top, butte);
    }

    // the water line over a point of land, or below everything if there's none: the high rivers' on the plateau
    // (where the land is in their channel, not over the canyon below), otherwise the sea's, lakes' and rivers'
    public static float WaterAt(float x, float z, int s, float h)
    {
        if (h < Water) return Water;
        if (h < HighWater && h > HighWater - 4f)
        {
            var b = BiomeAt(x, z, s);
            if ((b == Biome.Badlands || b == Biome.Mesa) && HighRiverAt(x, z, s) < 0.06f) return HighWater;
        }
        return -1e6f;
    }

    // how much of a cave there is at a point (metres of hollow at its middle; negative: solid rock). depth: how far
    // under the land's surface the point is.
    // Winding tunnels, big caverns (more and bigger the deeper you go) with stone pillars standing in them, thin
    // noodle tunnels, and ravines: long narrow slits open to the sky, 20-30 m deep.
    public static float Hollow(float x, float y, float z, int s, float depth)
    {
        if (depth <= -3f || y < -44f) return -10f;
        bool city = false; CityHook.Flag(ref city); if (city) return -10f;   // (no caves under the city)
        float fx = x * 0.03f, fy = y * 0.045f, fz = z * 0.03f;
        float t1 = Noise3(fx, fy, fz, s + 31), t2 = Noise3(fx + 31.4f, fy, fz, s + 47);
        float tunnel = (0.085f - Mathf.Max(Mathf.Abs(t1), Mathf.Abs(t2))) * 40f;
        // noodles: thinner, twistier
        float n1 = Noise3(x * 0.07f, y * 0.09f, z * 0.07f, s + 57), n2 = Noise3(x * 0.07f + 13.1f, y * 0.09f, z * 0.07f, s + 58);
        float noodle = (0.05f - Mathf.Max(Mathf.Abs(n1), Mathf.Abs(n2))) * 30f;
        // caverns: bigger and more of them deeper down
        float deep = Mathf.Clamp01(-y / 40f);
        float cave = (Noise3(x * 0.015f, y * 0.025f, z * 0.015f, s + 53) - 0.42f + deep * 0.12f) * 30f;
        // stone pillars standing in the caverns, pinched in the middle like dripstone joined up
        if (cave > -2f)
        {
            float px = x / 7f, pz = z / 7f;
            int ix = Mathf.FloorToInt(px), iz = Mathf.FloorToInt(pz);
            uint hh = Hash(ix, 0, iz, s + 59);
            if ((hh & 7u) == 0u)
            {
                float ox = ix + 0.2f + (hh >> 8 & 255u) / 255f * 0.6f, oz = iz + 0.2f + (hh >> 16 & 255u) / 255f * 0.6f;
                float d = Mathf.Sqrt((px - ox) * (px - ox) + (pz - oz) * (pz - oz)) * 7f;
                float r = 1.1f + 0.7f * Mathf.Abs(Mathf.Sin(y * 0.35f + (hh >> 24) * 0.1f));
                cave -= Mathf.Max(0f, r - d) * 12f;
            }
        }
        float hollow = Mathf.Max(Mathf.Max(tunnel, noodle), cave);
        // a roof kept on near the surface, except where a cave mouth opens
        float mouth = Noise3(x * 0.012f, 7.7f, z * 0.012f, s + 61);
        if (mouth < 0.35f) hollow -= Mathf.Clamp01((6f - depth) / 4.5f) * 6f;
        // ravines: a long slit, open at the top, 20-30 m deep, in some places
        float rv = Mathf.Abs(Noise3(x / 150f, 7.7f, z / 150f, s + 66) + Noise3(x / 40f, 2.2f, z / 40f, s + 67) * 0.06f);
        float where = Smooth(0.25f, 0.4f, Noise3(x / 420f, 3.4f, z / 420f, s + 68));
        if (where > 0f)
        {
            float floorDepth = 20f + 10f * Noise3(x / 60f, 1.1f, z / 60f, s + 69);
            float ravine = (0.022f - rv) * 180f * where - Smooth(floorDepth - 4f, floorDepth, depth) * 12f;
            hollow = Mathf.Max(hollow, ravine);
        }
        return hollow;
    }

    // how far into the ground a point is (metres; negative: in the air or a cave). h: the land's height there.
    public static float Density(float x, float y, float z, int s, float h)
    {
        float d = Mathf.Min(h - y, -Hollow(x, y, z, s, h - y));
        return Mathf.Max(d, -44f - y);                                  // bedrock under 44 m down
    }

    // what the ground is made of at a point inside it. depth: under the land's surface; slope: how steep the land is
    // there (rise per metre, both ways added); b: the biome (worked out once per column).
    //  1 grass, 2 dirt, 3 rock, 4 cave rock, 5 snow, 6 sand, 7 dry grass, 8 mud, 9 path, 10-12 and 14 the badlands'
    //  rock bands (red, orange, cream, dark red), 13 desert sand, 15 tundra grass, 16 forest floor, 17 swamp grass,
    //  18 jungle grass, 19 savanna earth, 20 white sand, 21 salt crust, 22 deepslate, 23 moss, 24 crystal (glows),
    //  25 dripstone, 26 pink petals (cherry), 27 gravel
    public static byte Material(float x, float y, float z, int s, float depth, float slope, byte b)
    {
        bool city = false; byte cm = 0; CityHook.Material(x, y, z, depth, ref city, ref cm); if (city) return cm;   // (the city: CityMap)
        var bio = (Biome)b;
        // deep down: deepslate
        if (depth > 7f) return y < -22f + Noise3(x * 0.1f, y * 0.1f, z * 0.1f, s + 91) * 3f ? (byte)22 : (byte)4;
        // by the water: sand on the shore and the shallows (white in the tropics, mud in the swamp), darker mud deeper
        if (depth < 0.8f && slope < 1.2f && y < Water + 0.9f + Noise3(x * 0.2f, 1.1f, z * 0.2f, s + 93) * 0.25f)
        {
            if (y < Water - 2.2f) return bio == Biome.Ocean ? (byte)6 : (byte)8;
            if (bio == Biome.Swamp) return 8;
            if (bio == Biome.SaltFlats) return 21;
            if (bio == Biome.SpireSea && y > Water + 2f) return 3;
            if (bio == Biome.TropicalBeach || bio == Biome.Jungle) return 20;
            if (Frozen(bio)) return 27;
            return 6;
        }
        // the badlands and mesas: the rock in level bands of colour, a little wavy, the same all through the hill (so
        // the cliffs are striped)
        if (bio == Biome.Badlands || bio == Biome.Mesa)
        {
            if (depth < 0.4f && slope < 0.6f) return 13;
            float band = (y + Noise3(x * 0.03f, 0.5f, z * 0.03f, s + 98) * 1.6f) / 2.6f;
            int k = ((int)Mathf.Floor(band) % 6 + 6) % 6;
            return k == 0 || k == 3 ? (byte)10 : k == 1 ? (byte)11 : k == 2 ? (byte)14 : k == 4 ? (byte)12 : (byte)11;
        }
        if (bio == Biome.Desert) return depth < 2.5f ? (byte)13 : (byte)12;   // sand, sandstone under it
        // snow: low down in the frozen lands, higher up the colder it is; never on the steepest faces
        float snowLine = bio == Biome.Snowfields || bio == Biome.SnowyTaiga || bio == Biome.Titan ? -100f
                       : bio == Biome.SnowyPeaks ? 22f : bio == Biome.Tundra || bio == Biome.Taiga || bio == Biome.OldTaiga ? 40f
                       : bio == Biome.RockyPeaks || bio == Biome.Forest || bio == Biome.Meadow ? 62f : 1e6f;
        snowLine += Noise3(x * 0.05f, 0f, z * 0.05f, s + 90) * 6f;
        if (y > snowLine && depth < 1f && slope < 1.9f) return 5;
        if (depth < 0.25f && slope < 0.9f)
        {
            float patch = Noise3(x * 0.022f, 7.7f, z * 0.022f, s + 95) + Noise3(x * 0.6f, 2.9f, z * 0.6f, s + 96) * 0.06f;
            switch (bio)
            {
                case Biome.Beach: return 6;
                case Biome.TropicalBeach: return 20;
                case Biome.Ocean: return 6;
                case Biome.SpireSea: return y > 15f ? (byte)1 : (byte)3;
                case Biome.SaltFlats: return 21;
                case Biome.Bluewood: return patch > -0.1f ? (byte)23 : (byte)1;
                case Biome.Tundra: return patch > 0.25f ? (byte)27 : (byte)15;
                case Biome.Taiga: case Biome.OldTaiga: return patch > 0.05f ? (byte)16 : (byte)1;
                case Biome.Swamp: return patch > 0.3f ? (byte)8 : (byte)17;
                case Biome.Jungle: return 18;
                case Biome.Savanna: return patch > 0.15f ? (byte)19 : (byte)7;
                case Biome.Cherry: return patch > 0.2f ? (byte)26 : (byte)1;
                case Biome.RockyPeaks: return y > 40f ? (byte)3 : (byte)1;
                case Biome.SnowyPeaks: case Biome.Titan: return 3;
                default: return patch > 0.3f ? (byte)7 : (byte)1;
            }
        }
        if (depth < 3f) return slope >= 0.9f && depth < 1.5f ? (byte)3 : (byte)2;
        return 3;
    }
    public static Color MaterialColour(byte m)
    {
        switch (m)
        {
            case 1: return new Color(0.36f, 0.53f, 0.22f);   // grass
            case 2: return new Color(0.47f, 0.35f, 0.24f);   // dirt
            case 3: return new Color(0.5f, 0.49f, 0.47f);    // rock
            case 4: return new Color(0.39f, 0.38f, 0.37f);   // cave rock
            case 5: return new Color(0.92f, 0.94f, 0.97f);   // snow
            case 6: return new Color(0.80f, 0.72f, 0.52f);   // sand
            case 7: return new Color(0.56f, 0.55f, 0.27f);   // dry grass
            case 8: return new Color(0.34f, 0.30f, 0.24f);   // mud
            case 9: return new Color(0.53f, 0.42f, 0.30f);   // trodden path
            case 10: return new Color(0.68f, 0.33f, 0.20f);  // red rock
            case 11: return new Color(0.80f, 0.49f, 0.27f);  // orange rock
            case 12: return new Color(0.86f, 0.75f, 0.58f);  // cream rock
            case 13: return new Color(0.87f, 0.67f, 0.44f);  // desert sand
            case 14: return new Color(0.48f, 0.26f, 0.17f);  // dark red rock
            case 15: return new Color(0.55f, 0.54f, 0.36f);  // tundra grass
            case 16: return new Color(0.38f, 0.31f, 0.19f);  // forest floor (needles)
            case 17: return new Color(0.30f, 0.37f, 0.18f);  // swamp grass
            case 18: return new Color(0.22f, 0.54f, 0.15f);  // jungle grass
            case 19: return new Color(0.63f, 0.45f, 0.28f);  // savanna earth
            case 20: return new Color(0.96f, 0.92f, 0.80f);  // white sand
            case 21: return new Color(0.94f, 0.94f, 0.91f);  // salt crust
            case 22: return new Color(0.25f, 0.25f, 0.28f);  // deepslate
            case 23: return new Color(0.29f, 0.47f, 0.17f);  // moss
            case 24: return new Color(0.70f, 0.40f, 0.98f, 0.8f);   // crystal (alpha 0.8: it glows)
            case 25: return new Color(0.56f, 0.44f, 0.33f);  // dripstone
            case 26: return new Color(0.93f, 0.66f, 0.76f);  // pink petals
            case 27: return new Color(0.55f, 0.54f, 0.52f);  // gravel
            // the city's (CityMat)
            case 30: return new Color(0.24f, 0.24f, 0.26f);  // asphalt
            case 31: return new Color(0.93f, 0.93f, 0.9f);   // white road paint
            case 32: return new Color(0.96f, 0.78f, 0.22f);  // yellow road paint
            case 33: return new Color(0.74f, 0.74f, 0.72f);  // sidewalk
            case 34: return new Color(0.62f, 0.62f, 0.62f);  // curb
            case 35: return new Color(0.32f, 0.56f, 0.22f);  // median grass
            case 36: return new Color(0.38f, 0.62f, 0.26f);  // park grass
            case 37: return new Color(0.76f, 0.73f, 0.67f);  // plaza paving
            case 38: return new Color(0.76f, 0.63f, 0.6f);   // promenade (pink paving)
            case 39: return new Color(0.64f, 0.64f, 0.62f);  // seawall concrete
            case 40: return new Color(0.44f, 0.42f, 0.4f);   // rail ballast
            case 41: return new Color(0.52f, 0.5f, 0.48f);   // rail steel
            case 42: return new Color(0.6f, 0.6f, 0.58f);    // yard paving
            case 43: return new Color(0.9f, 0.86f, 0.72f);   // city sand
            case 44: return new Color(0.8f, 0.8f, 0.78f);    // station platform
            case 45: return new Color(0.5f, 0.46f, 0.4f);    // fill under the paving
            default: return new Color(0.5f, 0.5f, 0.5f);
        }
    }
    public static float Slope(float x, float z, int s, float h) => Mathf.Abs(Height(x + 1f, z, s) - h) + Mathf.Abs(Height(x, z + 1f, s) - h);
}


// ------------------------------------------------------------------ trees, pines, rocks, bushes, grass
public static class Plants
{
    static readonly Color[] TreeCols = { new Color(0.36f, 0.25f, 0.16f), new Color(0.3f, 0.21f, 0.13f), new Color(0.28f, 0.48f, 0.2f), new Color(0.22f, 0.4f, 0.16f), new Color(0.34f, 0.54f, 0.22f) };
    static readonly Color[] PineCols = { new Color(0.33f, 0.23f, 0.15f), new Color(0.27f, 0.19f, 0.12f), new Color(0.15f, 0.32f, 0.18f), new Color(0.12f, 0.27f, 0.15f), new Color(0.19f, 0.37f, 0.2f) };
    static readonly Color[] RockCols = { new Color(0.5f, 0.49f, 0.47f), new Color(0.43f, 0.42f, 0.41f), new Color(0.56f, 0.55f, 0.52f) };
    static readonly Color[] BushCols = { new Color(0.27f, 0.45f, 0.19f), new Color(0.22f, 0.38f, 0.16f), new Color(0.32f, 0.5f, 0.21f) };
    // autumn groves: the same trees, their leaves turned
    static readonly Color[][] AutumnCols =
    {
        new[] { new Color(0.36f, 0.25f, 0.16f), new Color(0.3f, 0.21f, 0.13f), new Color(0.85f, 0.45f, 0.12f), new Color(0.75f, 0.33f, 0.1f), new Color(0.92f, 0.58f, 0.18f) },   // orange
        new[] { new Color(0.36f, 0.25f, 0.16f), new Color(0.3f, 0.21f, 0.13f), new Color(0.72f, 0.18f, 0.12f), new Color(0.6f, 0.13f, 0.1f), new Color(0.82f, 0.28f, 0.14f) },    // red
        new[] { new Color(0.36f, 0.25f, 0.16f), new Color(0.3f, 0.21f, 0.13f), new Color(0.88f, 0.72f, 0.2f), new Color(0.78f, 0.6f, 0.15f), new Color(0.95f, 0.82f, 0.32f) },   // yellow
    };
    // birch: white bark with dark marks, small bright leaves
    static readonly Color[] BirchCols = { new Color(0.88f, 0.86f, 0.8f), new Color(0.15f, 0.14f, 0.13f), new Color(0.48f, 0.66f, 0.26f), new Color(0.42f, 0.6f, 0.22f), new Color(0.56f, 0.72f, 0.3f) };
    // oak: a dark heavy trunk, deep green
    static readonly Color[] OakCols = { new Color(0.3f, 0.21f, 0.13f), new Color(0.25f, 0.17f, 0.11f), new Color(0.2f, 0.4f, 0.15f), new Color(0.16f, 0.33f, 0.12f), new Color(0.26f, 0.46f, 0.18f) };
    // a fallen log: bark, the pale cut ends, moss
    static readonly Color[] LogCols = { new Color(0.33f, 0.23f, 0.15f), new Color(0.27f, 0.19f, 0.12f), new Color(0.72f, 0.58f, 0.4f), new Color(0.3f, 0.45f, 0.17f) };
    // mushrooms: pale stalks, red caps with white spots, or brown ones
    static readonly Color[] ShroomCols = { new Color(0.9f, 0.87f, 0.8f), new Color(0.78f, 0.14f, 0.1f), new Color(0.95f, 0.94f, 0.9f), new Color(0.55f, 0.38f, 0.24f) };
    // big boulders: grey with moss on top
    static readonly Color[] BoulderCols = { new Color(0.5f, 0.49f, 0.47f), new Color(0.43f, 0.42f, 0.41f), new Color(0.56f, 0.55f, 0.52f), new Color(0.3f, 0.44f, 0.18f) };
    const float H = VoxelWorld.H;

    static float R(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

    // a broad leafy tree: a trunk with a fork, a few round clumps of leaves on top
    public static GameObject Tree(Transform parent, Vector3 at, System.Random rng) => Tree(parent, at, rng, TreeCols, 1f, 1f, "Tree");
    // the same tree in its autumn colours (which: 0 orange, 1 red, 2 yellow)
    public static GameObject Autumn(Transform parent, Vector3 at, System.Random rng, int which) => Tree(parent, at, rng, AutumnCols[which % 3], 1f, 1f, "Tree");
    // an oak: short and thick, with a wide spreading crown
    public static GameObject Oak(Transform parent, Vector3 at, System.Random rng) => Tree(parent, at, rng, OakCols, 1.5f, 1.7f, "Tree");

    static GameObject Tree(Transform parent, Vector3 at, System.Random rng, Color[] pal, float crownK, float trunkK, string name)
    {
        float trunkH = R(rng, 3.2f, 5.5f) * (crownK > 1.2f ? 0.75f : 1f), canopy = R(rng, 1.5f, 2.2f) * crownK;
        int nx = Mathf.CeilToInt((canopy * 2.6f + 0.8f) / H), ny = Mathf.CeilToInt((trunkH + canopy * 1.9f + 0.6f) / H), nz = nx;
        var cells = new byte[nx * ny * nz];
        float cx = nx * 0.5f, cz = nz * 0.5f, sink = 0.6f / H;
        float tr = R(rng, 1.4f, 2f) * trunkK;   // trunk radius, in cubes
        float lean = R(rng, -0.08f, 0.08f), leanZ = R(rng, -0.08f, 0.08f);
        // trunk
        for (int y = 0; y < (trunkH + 0.6f) / H; y++)
        {
            float px = cx + lean * y, pz = cz + leanZ * y, r = tr * (y < sink + 2 ? 1.35f : 1f);
            for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++)
                    if ((x + 0.5f - px) * (x + 0.5f - px) + (z + 0.5f - pz) * (z + 0.5f - pz) <= r * r) Set(cells, nx, ny, x, y, z, (byte)((x + y * 3 + z) % 5 == 0 ? 2 : 1));
        }
        // leaves: a few clumps
        float top = (trunkH + 0.6f) / H;
        int clumps = rng.Next(3, 6) + (crownK > 1.2f ? 3 : 0);
        for (int k = 0; k < clumps; k++)
        {
            float a = k * 2.4f + R(rng, 0f, 1f), off = k == 0 ? 0f : R(rng, 0.35f, 0.75f) * canopy / H;
            Vector3 c = new Vector3(cx + lean * top + Mathf.Cos(a) * off, top + (k == 0 ? canopy * 0.35f : R(rng, -0.2f, 0.6f) * canopy) / H, cz + leanZ * top + Mathf.Sin(a) * off);
            float r = (k == 0 ? canopy : canopy * R(rng, 0.6f, 0.85f)) / H;
            Blob(cells, nx, ny, nz, c, r, rng, 3, 3);
        }
        return Place(parent, name, at, cells, nx, ny, nz, sink, pal, (trunkH + 0.2f) * 0.7f);
    }

    // a birch: tall and slim, white bark ringed with dark marks, a light, airy crown
    public static GameObject Birch(Transform parent, Vector3 at, System.Random rng)
    {
        float trunkH = R(rng, 5f, 7.5f), canopy = R(rng, 1.1f, 1.5f);
        int nx = Mathf.CeilToInt((canopy * 2.4f + 0.8f) / H), ny = Mathf.CeilToInt((trunkH + canopy * 1.6f + 0.6f) / H), nz = nx;
        var cells = new byte[nx * ny * nz];
        float cx = nx * 0.5f, cz = nz * 0.5f, sink = 0.6f / H, tr = 1.05f;
        float lean = R(rng, -0.05f, 0.05f), leanZ = R(rng, -0.05f, 0.05f);
        for (int y = 0; y < (trunkH + 0.6f) / H; y++)
        {
            float px = cx + lean * y, pz = cz + leanZ * y;
            bool mark = (y * 7 + 3) % 11 < 2;   // dark bands now and then up the trunk
            for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++)
                    if ((x + 0.5f - px) * (x + 0.5f - px) + (z + 0.5f - pz) * (z + 0.5f - pz) <= tr * tr) Set(cells, nx, ny, x, y, z, (byte)(mark && (x + z) % 2 == 0 ? 2 : 1));
        }
        float top = (trunkH + 0.6f) / H;
        for (int k = 0; k < 4; k++)
        {
            float a = k * 2.1f + R(rng, 0f, 1f), off = k == 0 ? 0f : R(rng, 0.3f, 0.6f) * canopy / H;
            Vector3 c = new Vector3(cx + lean * top + Mathf.Cos(a) * off, top - (k * 0.45f * canopy) / H, cz + leanZ * top + Mathf.Sin(a) * off);
            Blob(cells, nx, ny, nz, c, (canopy * (k == 0 ? 1f : 0.75f)) / H, rng, 3, 3, 1.25f);
        }
        return Place(parent, "Tree", at, cells, nx, ny, nz, sink, BirchCols, trunkH * 0.6f);
    }

    // a fallen tree: a mossy log lying on the ground, its cut ends pale
    public static GameObject Log(Transform parent, Vector3 at, System.Random rng)
    {
        float len = R(rng, 2.4f, 4.2f), rad = R(rng, 0.24f, 0.36f);
        bool alongX = rng.NextDouble() < 0.5;
        int L = Mathf.CeilToInt(len / H), D = Mathf.CeilToInt(rad * 2f / H) + 2;
        int nx = alongX ? L : D, nz = alongX ? D : L, ny = D;
        var cells = new byte[nx * ny * nz];
        float r = rad / H, c = D * 0.5f;
        for (int i = 0; i < L; i++)
            for (int a = 0; a < D; a++) for (int b = 0; b < D; b++)
                {
                    float da = a + 0.5f - c, db = b + 0.5f - c;
                    if (da * da + db * db > r * r) continue;
                    byte col = (byte)((i + a * 3 + b) % 4 == 0 ? 2 : 1);
                    if (i == 0 || i == L - 1) col = 3;                                     // the cut ends
                    else if (db > r * 0.45f && Gen.Noise3(i * 0.4f, a * 0.4f, 3.3f, 11) > -0.1f) col = 4;   // moss along the top
                    int x = alongX ? i : a, z = alongX ? a : i;
                    Set(cells, nx, ny, x, b, z, col);
                }
        return Place(parent, "Log", at, cells, nx, ny, nz, r * 0.5f, LogCols);
    }

    // a ring of mushrooms: pale stalks, caps red with white spots or plain brown
    public static GameObject Mushrooms(Transform parent, Vector3 at, System.Random rng)
    {
        int n = 7, ny = 4;
        var cells = new byte[n * ny * n];
        bool red = rng.NextDouble() < 0.6;
        int count = rng.Next(2, 5);
        for (int k = 0; k < count; k++)
        {
            int x = rng.Next(1, n - 1), z = rng.Next(1, n - 1), h = rng.Next(1, 3);
            for (int y = 0; y < h; y++) Set(cells, n, ny, x, y, z, 1);
            for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = x + dx, cz = z + dz;
                    if (cx < 0 || cz < 0 || cx >= n || cz >= n || (dx != 0 && dz != 0 && rng.NextDouble() < 0.5)) continue;
                    Set(cells, n, ny, cx, h, cz, (byte)(red ? ((cx + cz) % 3 == 0 ? 3 : 2) : 4));
                }
        }
        return Place(parent, "Mushrooms", at, cells, n, ny, n, 0f, ShroomCols);
    }

    // a big boulder, half sunk, moss on its top
    public static GameObject Boulder(Transform parent, Vector3 at, System.Random rng)
    {
        float r = R(rng, 1.4f, 2.4f);
        int n = Mathf.CeilToInt(r * 2.4f / H) + 2, ny = Mathf.CeilToInt(r * 1.6f / H) + 2;
        var cells = new byte[n * ny * n];
        Blob(cells, n, ny, n, new Vector3(n * 0.5f, r * 0.5f / H, n * 0.5f), r / H, rng, 1, 3, 0.7f);
        // moss on the top faces
        for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
                for (int y = ny - 1; y >= 0; y--)
                {
                    if (Get(cells, n, ny, x, y, z) == 0) continue;
                    if (Gen.Noise3(x * 0.3f, 1.7f, z * 0.3f, 12) > -0.15f) Set(cells, n, ny, x, y, z, 4);
                    break;
                }
        return Place(parent, "Rock", at, cells, n, ny, n, r * 0.4f / H, BoulderCols);
    }

    // a pine: a tall straight trunk, layers of branches getting narrower to a point
    public static GameObject Pine(Transform parent, Vector3 at, System.Random rng)
    {
        float hgt = R(rng, 5.5f, 8.5f), wide = R(rng, 1.4f, 2f);
        int nx = Mathf.CeilToInt((wide * 2f + 0.6f) / H), ny = Mathf.CeilToInt((hgt + 0.8f) / H), nz = nx;
        var cells = new byte[nx * ny * nz];
        float cx = nx * 0.5f, cz = nz * 0.5f, sink = 0.6f / H, tr = 1.3f;
        for (int y = 0; y < ny - 2; y++)
            for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++)
                    if ((x + 0.5f - cx) * (x + 0.5f - cx) + (z + 0.5f - cz) * (z + 0.5f - cz) <= tr * tr) Set(cells, nx, ny, x, y, z, 1);
        float start = sink + 1.4f / H, end = ny - 1;
        for (int y = Mathf.CeilToInt(start); y < end; y++)
        {
            float t = (y - start) / (end - start);
            float layer = (y - start) % (2.2f / H) / (2.2f / H);              // each tier flares out, then narrows
            float r = (wide * (1f - t) * (0.55f + 0.45f * (1f - layer)) + 0.2f) / H;
            for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++)
                {
                    float dx = x + 0.5f - cx, dz = z + 0.5f - cz;
                    float wob = 1f + 0.12f * Mathf.Sin(Mathf.Atan2(dz, dx) * 5f + y * 0.7f);
                    if (dx * dx + dz * dz <= r * r * wob * wob && Get(cells, nx, ny, x, y, z) == 0) Set(cells, nx, ny, x, y, z, (byte)(3 + (x * 7 + y * 3 + z * 5) % 3));
                }
        }
        return Place(parent, "Pine", at, cells, nx, ny, nz, sink, PineCols, 0.8f);
    }

    // a rock: a lumpy boulder, partly buried
    public static GameObject Rock(Transform parent, Vector3 at, System.Random rng, float big)
    {
        float r = R(rng, 0.45f, 1.3f) * big;
        int n = Mathf.CeilToInt(r * 2.4f / H) + 2, ny = Mathf.CeilToInt(r * 1.7f / H) + 2;
        var cells = new byte[n * ny * n];
        Blob(cells, n, ny, n, new Vector3(n * 0.5f, r * 0.55f / H, n * 0.5f), r / H, rng, 1, 3, 0.75f);
        return Place(parent, "Rock", at, cells, n, ny, n, r * 0.35f / H, RockCols);
    }

    // a bush: a couple of low leafy clumps
    public static GameObject Bush(Transform parent, Vector3 at, System.Random rng)
    {
        float r = R(rng, 0.45f, 0.8f);
        int n = Mathf.CeilToInt(r * 3.2f / H) + 2, ny = Mathf.CeilToInt(r * 1.8f / H) + 2;
        var cells = new byte[n * ny * n];
        Blob(cells, n, ny, n, new Vector3(n * 0.5f, r * 0.7f / H, n * 0.5f), r / H, rng, 1, 3, 0.8f);
        Blob(cells, n, ny, n, new Vector3(n * 0.5f + R(rng, -1f, 1f) * r / H, r * 0.6f / H, n * 0.5f + R(rng, -1f, 1f) * r / H), r * 0.7f / H, rng, 1, 3, 0.8f);
        return Place(parent, "Bush", at, cells, n, ny, n, 0.1f / H, BushCols, 0f, 1);   // (all leaves: walk through it)
    }

    // a lumpy ball of cubes (colours from first to first + kinds - 1)
    static void Blob(byte[] cells, int nx, int ny, int nz, Vector3 c, float r, System.Random rng, int first, int kinds, float squash = 1f)
    {
        float s1 = R(rng, 0f, 100f);
        int x0 = Mathf.Max(0, Mathf.FloorToInt(c.x - r - 1)), x1 = Mathf.Min(nx - 1, Mathf.CeilToInt(c.x + r + 1));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(c.y - r - 1)), y1 = Mathf.Min(ny - 1, Mathf.CeilToInt(c.y + r + 1));
        int z0 = Mathf.Max(0, Mathf.FloorToInt(c.z - r - 1)), z1 = Mathf.Min(nz - 1, Mathf.CeilToInt(c.z + r + 1));
        for (int z = z0; z <= z1; z++) for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                {
                    Vector3 d = new Vector3(x + 0.5f - c.x, (y + 0.5f - c.y) / squash, z + 0.5f - c.z);
                    float lump = 1f + 0.22f * Gen.Noise3(x * 0.35f + s1, y * 0.35f, z * 0.35f, 7);
                    if (d.magnitude > r * lump) continue;
                    if (Get(cells, nx, ny, x, y, z) != 0 && Get(cells, nx, ny, x, y, z) < first) continue;   // (leaves don't swallow the trunk)
                    Set(cells, nx, ny, x, y, z, (byte)(first + (int)((Gen.Noise3(x * 0.5f, y * 0.5f, z * 0.5f + s1, 8) * 0.5f + 0.5f) * kinds) % kinds));
                }
    }
    static void Set(byte[] a, int nx, int ny, int x, int y, int z, byte v) => a[(z * ny + y) * nx + x] = v;
    static byte Get(byte[] a, int nx, int ny, int x, int y, int z) => a[(z * ny + y) * nx + x];

    // stood on the ground at `at`, sunk `sink` cubes in, held up from the bottom
    static GameObject Place(Transform parent, string name, Vector3 at, byte[] cells, int nx, int ny, int nz, float sink, Color[] pal, float swayFrom = -1f, byte leafFrom = 0)
    {
        Vector3 min = at - new Vector3(nx * H * 0.5f, sink * H, nz * H * 0.5f);
        return Emit(parent, name, min, nx, ny, nz, cells, pal, swayFrom >= 0f ? at.y + swayFrom : NoSway, leafFrom);
    }

    // ---- a plant's cubes, made either into the voxel object now, or (on a worker thread) kept for later
    public const float NoSway = -1e9f;
    public sealed class PlantShape { public string name; public Vector3 min; public int nx, ny, nz; public byte[] cells; public Color[] pal; public byte leafFrom; public float swayY; }
    [System.ThreadStatic] static List<PlantShape> capture;
    public static List<PlantShape> Capture { get => capture; set => capture = value; }
    public static GameObject Emit(Transform parent, string name, Vector3 min, int nx, int ny, int nz, byte[] cells, Color[] pal, float swayY, byte leafFrom)
    {
        var s = new PlantShape { name = name, min = min, nx = nx, ny = ny, nz = nz, cells = cells, pal = pal, leafFrom = leafFrom, swayY = swayY };
        if (capture != null) { capture.Add(s); return null; }
        return Realise(s, parent);
    }
    // solid: with colliders (only close to you; further off it's only drawn, and gets them as you come near).
    // Small things (under about a metre: bushes, mushrooms, small rocks) cast no shadow: you'd hardly see it, and every
    // shadow caster is drawn again for each shadow layer.
    public static GameObject Realise(PlantShape s, Transform parent, bool solid = true)
    {
        bool shadows = s.ny * H >= 1f;
        var v = VoxelWorld.Shape(parent, s.name, s.min, s.nx, s.ny, s.nz, s.cells, s.pal, VoxelWorld.Anchor.Bottom, shadows, s.leafFrom, solid);
        if (v != null && s.swayY > NoSway * 0.5f) v.Sway(s.swayY);   // (its crown sways in the wind)
        return v != null ? v.gameObject : null;
    }

    // ---- the far plants: every plant of a column in one mesh, at twice the cube size (2 x 2 x 2 cubes become one,
    // whichever most of them are), only the outside faces, leaves solid (that far, holes would only shimmer).
    // Positions are relative to the column's corner. Made on a worker thread: plain arrays, no Unity objects.
    public sealed class FarMesh { public Vector3[] v; public Vector3[] n; public Color32[] c; public int[] t; }
    public static FarMesh MergeFar(List<PlantShape> shapes, Vector3 origin)
    {
        var V = new List<Vector3>(); var N = new List<Vector3>(); var C = new List<Color32>(); var T = new List<int>();
        const int F = 2; const float FH = H * F;
        var vals = new byte[8];
        foreach (var s in shapes)
        {
            int mx = (s.nx + F - 1) / F, my = (s.ny + F - 1) / F, mz = (s.nz + F - 1) / F;
            var g = new byte[mx * my * mz];
            for (int z = 0; z < mz; z++) for (int y = 0; y < my; y++) for (int x = 0; x < mx; x++)
                    {
                        int k = 0;
                        for (int dz = 0; dz < F; dz++) for (int dy = 0; dy < F; dy++) for (int dx = 0; dx < F; dx++)
                                {
                                    int ax = x * F + dx, ay = y * F + dy, az = z * F + dz;
                                    if (ax >= s.nx || ay >= s.ny || az >= s.nz) continue;
                                    byte v = s.cells[(az * s.ny + ay) * s.nx + ax];
                                    if (v != 0) vals[k++] = v;
                                }
                        if (k < 3) continue;                           // (mostly air: air)
                        // the value most of them are (wood wins a tie, so trunks stay)
                        byte best = vals[0]; int bc = 0;
                        for (int a = 0; a < k; a++) { int c = 0; for (int b = 0; b < k; b++) if (vals[b] == vals[a]) c++; if (c > bc || (c == bc && vals[a] < best)) { bc = c; best = vals[a]; } }
                        g[(z * my + y) * mx + x] = best;
                    }
            Vector3 o = s.min - origin;
            // the faces that show, merged into rectangles of one colour, slice by slice (as VoxelWorld does)
            int[] size = { mx, my, mz };
            int big = Mathf.Max(mx, Mathf.Max(my, mz));
            var mask = new int[big * big];
            for (int d = 0; d < 3; d++)
            {
                int u = (d + 1) % 3, w = (d + 2) % 3, MU = size[u];
                for (int back = 0; back < 2; back++)
                {
                    int dir = back == 0 ? 1 : -1;
                    for (int sl = 0; sl < size[d]; sl++)
                    {
                        for (int j = 0; j < size[w]; j++)
                            for (int i = 0; i < size[u]; i++)
                            {
                                int x = d == 0 ? sl : d == 1 ? j : i, y = d == 0 ? i : d == 1 ? sl : j, z = d == 0 ? j : d == 1 ? i : sl;
                                int v = g[(z * my + y) * mx + x], m = 0;
                                if (v != 0)
                                {
                                    int ax = x + (d == 0 ? dir : 0), ay = y + (d == 1 ? dir : 0), az = z + (d == 2 ? dir : 0);
                                    bool open = ax < 0 || ay < 0 || az < 0 || ax >= mx || ay >= my || az >= mz || g[(az * my + ay) * mx + ax] == 0;
                                    if (open) m = v;
                                }
                                mask[j * MU + i] = m;
                            }
                        for (int j = 0; j < size[w]; j++)
                            for (int i = 0; i < size[u];)
                            {
                                int m = mask[j * MU + i];
                                if (m == 0) { i++; continue; }
                                int wd = 1; while (i + wd < size[u] && mask[j * MU + i + wd] == m) wd++;
                                int ht = 1; bool ok = true;
                                while (j + ht < size[w] && ok) { for (int k = 0; k < wd; k++) if (mask[(j + ht) * MU + i + k] != m) { ok = false; break; } if (ok) ht++; }
                                for (int a = 0; a < ht; a++) for (int k = 0; k < wd; k++) mask[(j + a) * MU + i + k] = 0;
                                Vector3 p0 = Vector3.zero; p0[d] = (sl + (dir > 0 ? 1 : 0)) * FH; p0[u] = i * FH; p0[w] = j * FH;
                                Vector3 du = Vector3.zero; du[u] = wd * FH;
                                Vector3 dw = Vector3.zero; dw[w] = ht * FH;
                                Vector3 nn = Vector3.zero; nn[d] = dir;
                                Color col = m >= 1 && m <= s.pal.Length ? s.pal[m - 1] : new Color(0.5f, 0.5f, 0.5f);
                                col.a = 1f;
                                Color32 c32 = col;
                                int b0 = V.Count;
                                V.Add(o + p0); V.Add(o + p0 + du); V.Add(o + p0 + du + dw); V.Add(o + p0 + dw);
                                for (int q = 0; q < 4; q++) { N.Add(nn); C.Add(c32); }
                                if (Vector3.Dot(Vector3.Cross(du, du + dw), nn) >= 0f) { T.Add(b0); T.Add(b0 + 1); T.Add(b0 + 2); T.Add(b0); T.Add(b0 + 2); T.Add(b0 + 3); }
                                else { T.Add(b0); T.Add(b0 + 2); T.Add(b0 + 1); T.Add(b0); T.Add(b0 + 3); T.Add(b0 + 2); }
                                i += wd;
                            }
                    }
                }
            }
        }
        return new FarMesh { v = V.ToArray(), n = N.ToArray(), c = C.ToArray(), t = T.ToArray() };
    }


    // a flower: a green stalk, a coloured head (scaled per flower like the grass)
    public static Mesh FlowerMesh(Color head)
    {
        var m = new Mesh { name = "Flower" };
        var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>(); var n = new List<Vector3>();
        Color stalk = new Color(0.25f, 0.42f, 0.15f);
        void Box(Vector3 lo, Vector3 hi, Color col)
        {
            for (int f = 0; f < 6; f++)
            {
                Vector3 nn = f switch { 0 => Vector3.right, 1 => Vector3.left, 2 => Vector3.up, 3 => Vector3.down, 4 => Vector3.forward, _ => Vector3.back };
                Vector3 u = Mathf.Abs(nn.y) > 0.5f ? Vector3.right : Vector3.up, w = Vector3.Cross(nn, u);
                Vector3 mid = (lo + hi) * 0.5f, half = (hi - lo) * 0.5f;
                Vector3 o = mid + Vector3.Scale(nn, half), hu = Vector3.Scale(u, half), hw = Vector3.Scale(w, half);
                int b = v.Count;
                Vector3[] q = { o - hu - hw, o + hu - hw, o + hu + hw, o - hu + hw };
                foreach (var p in q) { v.Add(p); n.Add(nn); c.Add(col); }
                bool cw = Vector3.Dot(Vector3.Cross(q[1] - q[0], q[2] - q[0]), nn) > 0f;
                if (cw) { t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3); }
                else { t.Add(b); t.Add(b + 2); t.Add(b + 1); t.Add(b); t.Add(b + 3); t.Add(b + 2); }
            }
        }
        Box(new Vector3(-0.15f, 0f, -0.15f), new Vector3(0.15f, 0.7f, 0.15f), stalk);    // stalk
        Box(new Vector3(-0.5f, 0.62f, -0.5f), new Vector3(0.5f, 1f, 0.5f), head);        // head
        Box(new Vector3(-0.17f, 0.95f, -0.17f), new Vector3(0.17f, 1.08f, 0.17f), new Color(0.95f, 0.8f, 0.2f));   // the middle
        m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
        return m;
    }

    // a tuft of tall grass: one cube, dark at the root, lighter at the top (scaled per tuft)
    public static Mesh GrassMesh()
    {
        var m = new Mesh { name = "Grass tuft" };
        var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>(); var n = new List<Vector3>();
        Color root = new Color(0.27f, 0.45f, 0.16f), tip = new Color(0.45f, 0.62f, 0.26f);
        for (int f = 0; f < 6; f++)
        {
            Vector3 nn = f switch { 0 => Vector3.right, 1 => Vector3.left, 2 => Vector3.up, 3 => Vector3.down, 4 => Vector3.forward, _ => Vector3.back };
            Vector3 u = Mathf.Abs(nn.y) > 0.5f ? Vector3.right : Vector3.up, w = Vector3.Cross(nn, u);
            Vector3 o = new Vector3(0f, 0.5f, 0f) + nn * 0.5f;
            int b = v.Count;
            Vector3[] q = { o - u * 0.5f - w * 0.5f, o + u * 0.5f - w * 0.5f, o + u * 0.5f + w * 0.5f, o - u * 0.5f + w * 0.5f };
            foreach (var p in q) { v.Add(p); n.Add(nn); c.Add(Color.Lerp(root, tip, p.y)); }
            // (wound so it faces out)
            bool cw = Vector3.Dot(Vector3.Cross(q[1] - q[0], q[2] - q[0]), nn) > 0f;
            if (cw) { t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3); }
            else { t.Add(b); t.Add(b + 2); t.Add(b + 1); t.Add(b); t.Add(b + 3); t.Add(b + 2); }
        }
        m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
        return m;
    }
}

