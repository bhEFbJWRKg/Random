// The far land: past where the real ground (VoxelTerrain's cubes) is made, out to 250 or 400 m (GameSettings' "Far
// horizon"), a cheap stand-in: the same hills, valleys, rivers and lakes from the same seed, made as tiles of plain
// low-poly ground (one height every 4 m, each little triangle one flat colour: grass, dry grass, rock, sand, snow,
// darker green where the woods are) with the water over its dips. So from a hilltop you see the land roll away into the
// haze instead of the world ending at the haze.
// It's drawn a little lower than the real ground and not at all inside the circle where the real ground is (the
// shader's _FarClip), so the two never fight. The tiles' heights are worked out on the job threads.
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

public class VoxelHorizon : MonoBehaviour
{
    public static VoxelHorizon Main;
    public float radius = 400f;   // how far out it goes (m)
    const float Tile = 64f;       // each tile's side
    const int N = 16;             // steps across a tile (4 m each)
    const float Sink = 0.6f;      // drawn this much lower than the real ground (it hides under it where they overlap)

    class T { public Vector2Int c; public GameObject go; public Mesh mesh, waterMesh; public GameObject water; public JobHandle job; public NativeArray<float> h; public bool busy; }
    readonly Dictionary<Vector2Int, T> tiles = new Dictionary<Vector2Int, T>();
    readonly List<T> pending = new List<T>();
    Material ground, water;
    Vector2Int lastCentre = new Vector2Int(int.MinValue, 0);

    public static void Set(float r)
    {
        if (r <= 0f) { if (Main != null) Destroy(Main.gameObject); return; }
        if (Main == null) Main = new GameObject("Far horizon").AddComponent<VoxelHorizon>();
        if (!Mathf.Approximately(Main.radius, r)) { Main.radius = r; Main.lastCentre = new Vector2Int(int.MinValue, 0); }
    }

    // every job still running, finished (before the city's data they read is freed)
    public void CompleteJobs() { foreach (var t in tiles.Values) if (t.busy) t.job.Complete(); foreach (var t in pending) if (t.busy) t.job.Complete(); }
    void OnDestroy()
    {
        foreach (var t in tiles.Values) Free(t);
        tiles.Clear(); pending.Clear();
        if (ground != null) Destroy(ground);
        if (water != null) Destroy(water);
        var near = VoxelTerrain.WaterMaterial();
        if (near != null) near.SetFloat("_NearClip", 0f);
        if (Main == this) Main = null;
    }

    void Free(T t)
    {
        if (t.busy) { t.job.Complete(); t.busy = false; }
        if (t.h.IsCreated) t.h.Dispose();
        if (t.go != null) Destroy(t.go);
        if (t.water != null) Destroy(t.water);
        if (t.mesh != null) Destroy(t.mesh);
        if (t.waterMesh != null) Destroy(t.waterMesh);
    }

    void Update()
    {
        var world = VoxelTerrain.Main;
        var cam = Camera.main;
        if (world == null || cam == null) return;
        if (ground == null)
        {
            ground = new Material(HumanBody.SharedMaterial()) { name = "Far ground" };
            ground.SetFloat("_Ground", 1f); ground.SetColor("_Base", Color.white);
            var wm = VoxelTerrain.WaterMaterial();
            if (wm != null) water = new Material(wm) { name = "Far water" };
        }
        // not drawn inside the circle where the real ground is surely made
        float clip = Mathf.Max(16f, (world.viewChunks - 1) * VoxelTerrain.Size - 4f);
        ground.SetFloat("_FarClip", clip);
        if (water != null) water.SetFloat("_FarClip", clip);
        var near = VoxelTerrain.WaterMaterial();
        if (near != null) near.SetFloat("_NearClip", clip);   // (the near lakes stop where the far ones start)

        Vector3 at = cam.transform.position;
        var centre = new Vector2Int(Mathf.FloorToInt(at.x / Tile), Mathf.FloorToInt(at.z / Tile));
        if (centre != lastCentre)
        {
            lastCentre = centre;
            int R = Mathf.CeilToInt(radius / Tile) + 1;
            var want = new HashSet<Vector2Int>();
            for (int dz = -R; dz <= R; dz++)
                for (int dx = -R; dx <= R; dx++)
                {
                    // a tile that's wholly inside the real ground, or wholly past the far edge, isn't needed
                    Vector2 mid = new Vector2((centre.x + dx + 0.5f) * Tile, (centre.y + dz + 0.5f) * Tile);
                    float d = Vector2.Distance(mid, new Vector2(at.x, at.z));
                    if (d - Tile * 0.71f > radius + 8f || d + Tile * 0.71f < clip) continue;
                    want.Add(new Vector2Int(centre.x + dx, centre.y + dz));
                }
            var gone = new List<Vector2Int>();
            foreach (var kv in tiles) if (!want.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (var k in gone) { var t = tiles[k]; pending.Remove(t); Free(t); tiles.Remove(k); }
            foreach (var k in want) if (!tiles.ContainsKey(k)) { var t = new T { c = k }; tiles[k] = t; pending.Add(t); }
            pending.Sort((a, b) => ((a.c - centre).sqrMagnitude).CompareTo((b.c - centre).sqrMagnitude));
        }
        // finished heights made into meshes; a few more started
        int running = 0;
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            var t = pending[i];
            if (!t.busy) continue;
            if (!t.job.IsCompleted) { running++; continue; }
            t.job.Complete(); t.busy = false;
            Build(t, world.seed);
            t.h.Dispose();
            pending.RemoveAt(i);
        }
        for (int i = 0; i < pending.Count && running < 4; i++)
        {
            var t = pending[i];
            if (t.busy) continue;
            t.h = new NativeArray<float>((N + 3) * (N + 3), Allocator.Persistent);
            t.job = new HeightJob { h = t.h, x0 = t.c.x * Tile - Tile / N, z0 = t.c.y * Tile - Tile / N, step = Tile / N, n = N + 3, seed = world.seed, city = VoxelTerrain.CityNow() }.Schedule();
            t.busy = true; running++;
        }
    }

    [BurstCompile]
    struct HeightJob : IJob
    {
        public NativeArray<float> h; public float x0, z0, step; public int n, seed;
        public CityGround city;   // (the city: its ground, read directly)
        public void Execute() { for (int k = 0; k < n; k++) for (int i = 0; i < n; i++) h[i + n * k] = city.on ? city.Height(x0 + i * step, z0 + k * step) : Gen.Height(x0 + i * step, z0 + k * step, seed); }
    }

    // the tile's mesh: two flat triangles a square, each coloured by what the ground there is
    void Build(T t, int seed)
    {
        const int W = N + 3;   // (a ring of heights round the tile, for the slopes at its edge)
        float step = Tile / N, bx = t.c.x * Tile, bz = t.c.y * Tile;
        float H(int i, int k) => t.h[(i + 1) + W * (k + 1)];
        var v = new List<Vector3>(N * N * 6); var c = new List<Color32>(N * N * 6); var n = new List<Vector3>(N * N * 6);
        var tri = new List<int>(N * N * 6);
        var wv = new List<Vector3>(); var wt = new List<int>(); var wu = new List<Vector2>();
        for (int k = 0; k < N; k++)
            for (int i = 0; i < N; i++)
            {
                float h00 = H(i, k), h10 = H(i + 1, k), h01 = H(i, k + 1), h11 = H(i + 1, k + 1);
                Vector3 p00 = new Vector3(i * step, h00 - Sink, k * step), p10 = new Vector3((i + 1) * step, h10 - Sink, k * step);
                Vector3 p01 = new Vector3(i * step, h01 - Sink, (k + 1) * step), p11 = new Vector3((i + 1) * step, h11 - Sink, (k + 1) * step);
                float hm = (h00 + h10 + h01 + h11) * 0.25f;
                float wx = bx + (i + 0.5f) * step, wz = bz + (k + 0.5f) * step;
                float slope = (Mathf.Abs(H(i + 1, k) - H(i - 1, k)) + Mathf.Abs(H(i, k + 1) - H(i, k - 1))) / (2f * step);
                var bio = Gen.BiomeAt(wx, wz, seed);
                Color col = Gen.MaterialColour(Gen.Material(wx, hm - 0.1f, wz, seed, 0.1f, slope, (byte)bio));
                // where the woods are (the same noise, per 16 m column, that decides how many trees the real ground
                // grows): darker, the crowns' colour mixed in
                float cx = Mathf.Floor(wx / VoxelTerrain.Size) * VoxelTerrain.Size, cz = Mathf.Floor(wz / VoxelTerrain.Size) * VoxelTerrain.Size;
                float trees = Mathf.Clamp01((Gen.Noise3(cx / 90f, 9.1f, cz / 90f, seed + 70) + 0.15f) * 9f / 6f) * Gen.TreeCover(bio);
                if (hm > Gen.Water + 0.5f && slope < 0.9f) col = Color.Lerp(col, Gen.Canopy(bio), trees * 0.7f);
                col *= 0.94f + 0.12f * Mathf.Abs(Gen.Noise3(wx * 0.11f, 2.2f, wz * 0.11f, seed + 7));
                col.a = 1f;
                Tri(v, c, n, tri, p00, p01, p11, col);
                Tri(v, c, n, tri, p00, p11, p10, col);
                float lowest = Mathf.Min(Mathf.Min(h00, h10), Mathf.Min(h01, h11));
                float y = Gen.WaterAt(wx, wz, seed, lowest);   // (the lakes and rivers, or a high river on the plateau)
                if (y > lowest + 0.1f)
                {
                    int b = wv.Count;
                    wv.Add(new Vector3(i * step, y, k * step)); wv.Add(new Vector3(i * step, y, (k + 1) * step));
                    wv.Add(new Vector3((i + 1) * step, y, (k + 1) * step)); wv.Add(new Vector3((i + 1) * step, y, k * step));
                    wt.Add(b); wt.Add(b + 1); wt.Add(b + 2); wt.Add(b); wt.Add(b + 2); wt.Add(b + 3);
                    var wkind = new Vector2(0f, y < Gen.HighWater - 1f && Gen.Frozen(bio) ? 0.25f : 0f);   // (ice in the frozen lands)
                    wu.Add(wkind); wu.Add(wkind); wu.Add(wkind); wu.Add(wkind);
                }
            }
        t.mesh = new Mesh { name = "Far land" };
        t.mesh.SetVertices(v); t.mesh.SetColors(c); t.mesh.SetNormals(n); t.mesh.SetTriangles(tri, 0);
        t.mesh.RecalculateBounds();
        t.go = new GameObject("Far land " + t.c);
        t.go.transform.SetParent(transform, false);
        t.go.transform.position = new Vector3(bx, 0f, bz);
        t.go.AddComponent<MeshFilter>().sharedMesh = t.mesh;
        var mr = t.go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = ground;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (wv.Count > 0 && water != null)
        {
            t.waterMesh = new Mesh { name = "Far water" };
            t.waterMesh.SetVertices(wv); t.waterMesh.SetTriangles(wt, 0); t.waterMesh.SetUVs(0, wu);
            var up = new Vector3[wv.Count]; for (int q = 0; q < up.Length; q++) up[q] = Vector3.up;
            t.waterMesh.normals = up;
            t.waterMesh.RecalculateBounds();
            t.water = new GameObject("Far water " + t.c);
            t.water.transform.SetParent(transform, false);
            t.water.transform.position = new Vector3(bx, 0f, bz);
            t.water.AddComponent<MeshFilter>().sharedMesh = t.waterMesh;
            var wr = t.water.AddComponent<MeshRenderer>();
            wr.sharedMaterial = water;
            wr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    static void Tri(List<Vector3> v, List<Color32> c, List<Vector3> n, List<int> tri, Vector3 a, Vector3 b, Vector3 d, Color col)
    {
        Vector3 nn = Vector3.Cross(b - a, d - a).normalized;
        int i = v.Count;
        v.Add(a); v.Add(b); v.Add(d);
        Color32 cc = col; c.Add(cc); c.Add(cc); c.Add(cc);
        n.Add(nn); n.Add(nn); n.Add(nn);
        tri.Add(i); tri.Add(i + 1); tri.Add(i + 2);
    }
}
