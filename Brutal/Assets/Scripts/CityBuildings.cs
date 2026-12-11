// The city's buildings and bridges (CityMap says where each one is, how big, what colours).
//
// Near you (Real Radius): each one is put up in breakable 20 cm cubes (a VoxelWorld object, like the trees and rocks):
//  - its walls, with windows (glass cubes: break them), a door on the street side, a slab of floor at every storey,
//    a flat roof with a low wall round it, and on top a helipad (the towers, sometimes) or air-conditioning boxes
//  - a bridge: its deck (asphalt, white edge lines, a railing each side), rising from the road at each end to 9 m over
//    the water, on a pillar down to the sea floor
//  - the cubes are worked out on a worker thread, then drawn a few blocks a frame (VoxelWorld.Pump), so putting up a
//    tower doesn't stall the game. Further than Drop Radius it's taken down again (and comes back whole next time:
//    damage isn't remembered yet)
//  - at most Memory MB of them at once (a 40-storey tower is about 15 MB of cubes); past that the rest stay stand-ins
// Everywhere else: a stand-in, the same size and colours (walls, a band of windows per storey, the roof), all of a
// 256 m square in one mesh. So downtown's skyline shows from across the bay.
//
// Also here, for seeing the city from afar: the whole map's land as one coarse mesh (16 m steps) and the ocean out to the
// horizon, both past where the far horizon tiles (VoxelHorizon) stop, and the haze pushed far back.
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

public class CityBuildings : MonoBehaviour
{
    public static CityBuildings Main;
    [Tooltip("Buildings closer than this (m) are put up in breakable cubes")] public float realRadius = 90f;
    [Tooltip("Buildings closer than this (m) start being made, so they're ready before you're near")] public float prepareRadius = 125f;
    [Tooltip("Breakable buildings further than this (m) are taken down again (back to a stand-in)")] public float dropRadius = 165f;
    [Tooltip("Most memory (MB) the breakable buildings may take at once (their cubes, meshes and collision boxes)")] public int memoryMB = 1500;
    [Tooltip("Buildings only get colliders round things that move (much faster physics). Off: every collision box is a collider, as before build 166. Takes effect for buildings made after it's changed.")] public bool collisionBubbles = true;
    [Tooltip("Buildings worked out at the same time (on worker threads)")] public int parallel = 3;
    [Tooltip("How far you can see the city (m): the haze is thick by about here")] public float viewDistance = 2600f;

    CityMap map;
    const float Tile = 256f;
    int tn;
    Mesh[] tileMesh; GameObject[] tileGo; bool[] tileDirty;
    List<BoxCollider>[] tileBoxes;   // (the stand-ins are solid: you can't walk through a building that isn't up in cubes yet)
    List<int>[] tileList;

    class Real { public CityMap.Building b; public VoxelWorld v; public long bytes; public bool shown, measured; public Cubes shape; }
    // the buildings that went down, kept on the disk (CityMemory) and read back from there when you come back
    CityMemory memory;
    int fromDisk, madeFresh;
    readonly Dictionary<int, Real> real = new Dictionary<int, Real>();
    class Job { public Task<Cubes> task; public CityMap.Building b; }
    readonly List<Job> jobs = new List<Job>();
    long usedBytes;
    long Budget => memoryMB * 1048576L;
    float scanT;
    // loading: at the start, and after a long jump (the map), the game waits (paused, a screen saying so) until every
    // building near you is fully made, so nothing changes look in front of you
    public bool Loading { get; private set; }
    float loadingSince, timeScaleBefore = 1f; int loadNeed, loadDone;
    Vector3 lastAt; bool haveLast;
    GameObject farLand, sea; Material farMat, seaMat;

    public struct Cubes { public byte[] cells; public int nx, ny, nz; public Vector3 min; public Color[] palette; public byte glass, leafFrom; public float glassThick; public int[][] boxes; public int[] texBoxes; public byte[][] texData; public int[] scars; public bool fromDisk; public float ms; }

    public static string StartTimes = "";   // (how long the start took, for the log)
    public static CityBuildings Make(CityMap m)
    {
        var go = new GameObject("City");
        var c = go.AddComponent<CityBuildings>();
        c.map = m; Main = c;
        c.memory = new CityMemory();
        c.StartLoading();   // (the game waits until the buildings round the start are made)
        Shader.SetGlobalFloat("_HL_City", 1f);   // the city's ground and buildings: smooth real surfaces, not the nature world's cube shading
        var clock = System.Diagnostics.Stopwatch.StartNew();
        c.Skyline();
        float sky = (float)clock.Elapsed.TotalSeconds; clock.Restart();
        c.FarLand();
        StartTimes = "stand-ins " + sky.ToString("0.0") + " s, far land " + clock.Elapsed.TotalSeconds.ToString("0.0") + " s";
        return c;
    }

    // just before the camera draws (after it's moved this frame): a traced block round it is drawn from inside
    void OnEnable() => UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += BeforeCamera;
    void OnDisable() => UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= BeforeCamera;
    static void BeforeCamera(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != Camera.main) return;
        using (PerfLog.Section("City: blocks round the camera (Watch)")) VoxelWorld.Watch(cam.transform.position);
        // what the camera can't see (behind solid walls) isn't drawn; still casts its shadow, keeps its colliders
        using (PerfLog.Section("City: hiding what can't be seen (Cull)")) VoxelWorld.Cull(cam, 0.8f);
    }

    void OnDestroy()
    {
        foreach (var j in jobs) { try { j.task.Wait(); } catch { } }
        jobs.Clear();
        if (Loading) { Time.timeScale = timeScaleBefore; Loading = false; }
        Blank(false);
        if (loadWhite != null) Destroy(loadWhite);
        // the jobs reading the city's ground, finished before it's freed
        if (VoxelTerrain.Main != null) VoxelTerrain.Main.CompleteJobs();
        if (VoxelHorizon.Main != null) VoxelHorizon.Main.CompleteJobs();
        if (memory != null) memory.Clear();   // (the game's stopping: what was kept on the disk is deleted)
        if (map != null) map.Dispose();
        if (tileMesh != null) foreach (var m in tileMesh) if (m != null) Destroy(m);
        if (Main == this) Main = null;
        Shader.SetGlobalFloat("_HL_City", 0f);   // (set every time: shader globals outlive a play with domain reload off)
        CityFacades.ClearCache();
    }

    // ------------------------------------------------------------------ the stand-ins
    void Skyline()
    {
        // every building's shape from afar worked out first, on all the cores (a tower's curved form is ~40 ms of it)
        System.Threading.Tasks.Parallel.ForEach(map.buildings, b => { if (b.use != CityMap.Use.Bridge) CityFacades.Blocks(b, new List<CityFacades.Block>()); });
        tn = Mathf.CeilToInt(map.size / Tile);
        tileMesh = new Mesh[tn * tn]; tileGo = new GameObject[tn * tn]; tileDirty = new bool[tn * tn]; tileList = new List<int>[tn * tn]; tileBoxes = new List<BoxCollider>[tn * tn];
        foreach (var b in map.buildings)
        {
            int tx = Mathf.Clamp(Mathf.FloorToInt(((b.x0 + b.x1) * 0.5f + map.half) / Tile), 0, tn - 1);
            int tz = Mathf.Clamp(Mathf.FloorToInt(((b.z0 + b.z1) * 0.5f + map.half) / Tile), 0, tn - 1);
            b.tile = tx + tn * tz;
            (tileList[b.tile] ??= new List<int>()).Add(b.index);
            tileDirty[b.tile] = true;
        }
        for (int t = 0; t < tileDirty.Length; t++) if (tileDirty[t]) BuildTile(t);
    }

    static readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
    static readonly List<Color32> C = new List<Color32>();
    static readonly List<int> T = new List<int>();

    void BuildTile(int t)
    {
        tileDirty[t] = false;
        V.Clear(); N.Clear(); C.Clear(); T.Clear(); solids.Clear();
        if (tileList[t] != null)
            foreach (int i in tileList[t])
            {
                var b = map.buildings[i];
                if (real.TryGetValue(i, out var r) && r.shown) continue;   // (the real one stands there)
                if (b.use == CityMap.Use.Bridge) StandInBridge(b); else { StandIn(b); Solids(b); }
            }
        if (tileMesh[t] == null)
        {
            tileMesh[t] = new Mesh { name = "City stand-ins", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            var go = new GameObject("City stand-ins " + t);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = tileMesh[t];
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = VoxelTerrain.Material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            tileGo[t] = go;
        }
        var mesh = tileMesh[t];
        mesh.Clear();
        mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetColors(C); mesh.SetTriangles(T, 0);
        mesh.RecalculateBounds();
        // the stand-ins' collision: a box for each of their blocks (kept and reused, the spare ones off)
        var list = tileBoxes[t] ??= new List<BoxCollider>();
        for (int k = 0; k < solids.Count; k++)
        {
            BoxCollider box;
            if (k < list.Count) box = list[k]; else { box = tileGo[t].AddComponent<BoxCollider>(); list.Add(box); }
            box.enabled = true; box.center = solids[k].center; box.size = solids[k].size;
        }
        for (int k = solids.Count; k < list.Count; k++) list[k].enabled = false;
    }

    // the boxes a stand-in building fills (its blocks, crowns aside)
    static readonly List<Bounds> solids = new List<Bounds>();
    static void Solids(CityMap.Building b)
    {
        float[] ys = Shape.Storeys(b);
        CityFacades.Blocks(b, blocks);
        foreach (var k in blocks)
        {
            if (k.crown) continue;
            int sTop = Mathf.Min(k.s1, ys.Length - 1), s0 = Mathf.Clamp(k.s0, 0, ys.Length - 1);
            float y0 = b.y0 + ys[s0], y1 = b.y0 + ys[sTop] + (k.s1 >= ys.Length - 1 && !k.pitched ? 1f : 0f);
            if (y1 - y0 < 0.1f) continue;
            var min = new Vector3(k.min.x, y0, k.min.z); var max = new Vector3(k.max.x, y1, k.max.z);
            solids.Add(new Bounds((min + max) * 0.5f, max - min));
        }
    }

    static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color col)
    {
        int i = V.Count; Color32 cc = col;
        V.Add(a); V.Add(b); V.Add(c); V.Add(d);
        N.Add(n); N.Add(n); N.Add(n); N.Add(n);
        C.Add(cc); C.Add(cc); C.Add(cc); C.Add(cc);
        // (facing the way n says, whichever order the corners came in)
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) >= 0f) { T.Add(i); T.Add(i + 1); T.Add(i + 2); T.Add(i); T.Add(i + 2); T.Add(i + 3); }
        else { T.Add(i); T.Add(i + 2); T.Add(i + 1); T.Add(i); T.Add(i + 3); T.Add(i + 2); }
    }
    // a wall face from (x0,z0), its left end seen from outside, to (x1,z1), its right end; y0 to y1
    static void Face(float x0, float z0, float x1, float z1, float y0, float y1, Color col)
    {
        var n = Vector3.Cross(Vector3.up, new Vector3(x1 - x0, 0f, z1 - z0)).normalized;
        Quad(new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z1), new Vector3(x1, y0, z1), n, col);
    }
    static void Box(Vector3 min, Vector3 max, Color wall, Color top)
    {
        Quad(new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.up, top);
        Face(min.x, min.z, max.x, min.z, min.y, max.y, wall);   // -z
        Face(max.x, min.z, max.x, max.z, min.y, max.y, wall);   // +x
        Face(max.x, max.z, min.x, max.z, min.y, max.y, wall);   // +z
        Face(min.x, max.z, min.x, min.z, min.y, max.y, wall);   // -x
    }

    // how much of each storey is window (from the sill up), by the kind of building
    static float GlassPart(CityMap.Building b) => b.district switch
    {
        CityMap.District.Towers => 0.72f, CityMap.District.Midrise => 0.5f, CityMap.District.Hotel => 0.55f,
        CityMap.District.Shops => 0.45f, CityMap.District.Houses => 0.35f, _ => 0.15f,
    };

    // a building seen from afar: its real shape (CityFacades.Blocks: its outline storey by storey, as boxes), each face a
    // band of wall and a band of glass per storey, a pitched roof on houses
    static readonly List<CityFacades.Block> blocks = new List<CityFacades.Block>();
    void StandIn(CityMap.Building b)
    {
        if (b.form == CityMap.Form.Real && b.shape != null) { StandInReal(b); return; }
        float[] ys = Shape.Storeys(b);
        float glass = GlassPart(b);
        CityFacades.Blocks(b, blocks);
        foreach (var k in blocks)
        {
            if (k.crown)
            {
                // the crown: a thin box above the roof
                float rt = b.y0 + Shape.Height(b);
                Box(new Vector3(k.min.x, rt, k.min.z), new Vector3(k.max.x, rt + k.max.y, k.max.z), b.trim, b.trim);
                continue;
            }
            float x0 = k.min.x, z0 = k.min.z, x1 = k.max.x, z1 = k.max.z;
            int sTop = Mathf.Min(k.s1, ys.Length - 1);
            bool roofHere = k.s1 >= ys.Length - 1;
            float top = b.y0 + ys[sTop] + (roofHere && !k.pitched ? 1f : 0f);
            for (int f = 0; f < 4; f++)
            {
                float ax, az, bx, bz;
                switch (f)
                {
                    case 0: ax = x0; az = z0; bx = x1; bz = z0; break;   // -z
                    case 1: ax = x1; az = z0; bx = x1; bz = z1; break;   // +x
                    case 2: ax = x1; az = z1; bx = x0; bz = z1; break;   // +z
                    default: ax = x0; az = z1; bx = x0; bz = z0; break;  // -x
                }
                for (int s = k.s0; s < sTop; s++)
                {
                    float y0 = b.y0 + ys[s], y1 = b.y0 + ys[s + 1], h = y1 - y0;
                    float g = s == 0 && b.district == CityMap.District.Shops ? 0.7f : glass;
                    float sill = y0 + h * (1f - g) * 0.45f, head = sill + h * g;
                    Color fw = CityLooks.FarWall(b, s, ys.Length - 1, f);   // (its colours from afar too)
                    Face(ax, az, bx, bz, y0, sill, s == 0 ? b.trim : fw);
                    Face(ax, az, bx, bz, sill, head, b.glass);
                    Face(ax, az, bx, bz, head, y1, fw);
                }
                if (roofHere && !k.pitched) Face(ax, az, bx, bz, b.y0 + ys[sTop], top, b.wall);   // (the parapet)
            }
            if (k.pitched)
            {
                // a pitched roof: two slopes up to a ridge along the longer side, two gable ends
                float rise = Mathf.Min(x1 - x0, z1 - z0) * 0.25f, cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
                if (k.ridgeX)
                {
                    Vector3 a0 = new Vector3(x0, top, z0), a1 = new Vector3(x1, top, z0), r0 = new Vector3(x0, top + rise, cz), r1 = new Vector3(x1, top + rise, cz), c0 = new Vector3(x0, top, z1), c1 = new Vector3(x1, top, z1);
                    Quad(a0, r0, r1, a1, new Vector3(0f, 1f, -1f).normalized, b.roof); Quad(c1, r1, r0, c0, new Vector3(0f, 1f, 1f).normalized, b.roof);
                    Quad(a0, c0, r0, r0, Vector3.left, b.wall); Quad(c1, a1, r1, r1, Vector3.right, b.wall);
                }
                else
                {
                    Vector3 a0 = new Vector3(x0, top, z0), a1 = new Vector3(x0, top, z1), r0 = new Vector3(cx, top + rise, z0), r1 = new Vector3(cx, top + rise, z1), c0 = new Vector3(x1, top, z0), c1 = new Vector3(x1, top, z1);
                    Quad(a1, r1, r0, a0, new Vector3(-1f, 1f, 0f).normalized, b.roof); Quad(c0, r0, r1, c1, new Vector3(1f, 1f, 0f).normalized, b.roof);
                    Quad(a0, r0, c0, c0, Vector3.back, b.wall); Quad(c1, r1, a1, a1, Vector3.forward, b.wall);
                }
            }
            else Quad(new Vector3(x0, top, z0), new Vector3(x0, top, z1), new Vector3(x1, top, z1), new Vector3(x1, top, z0), Vector3.up, b.roof);
        }
        if (b.helipad && !b.pitched)
        {
            float top = b.y0 + Shape.Height(b);
            float cx = (b.x0 + b.x1) * 0.5f, cz = (b.z0 + b.z1) * 0.5f, r = Mathf.Min(b.x1 - b.x0, b.z1 - b.z0) * 0.2f;
            Quad(new Vector3(cx - r, top + 0.05f, cz - r), new Vector3(cx - r, top + 0.05f, cz + r), new Vector3(cx + r, top + 0.05f, cz + r), new Vector3(cx + r, top + 0.05f, cz - r), Vector3.up, Shape.Helipad);
        }
    }

    // a real map's building from afar: each part's own outline put up (a wall along each of its edges, the same bands
    // of wall and glass per storey as the others), a flat roof on top. (Not its 1 m boxes: a rotated or curved tower is
    // hundreds of them, most of their walls hidden inside it.)
    void StandInReal(CityMap.Building b)
    {
        float[] ys = Shape.Storeys(b);
        float glass = GlassPart(b), roofY = ys[ys.Length - 1];
        bool anyLow = false;
        foreach (var f in b.shape) if (f.minH < 1f) anyLow = true;
        foreach (var f in b.shape) StandInPart(b, f.rings, Mathf.Max(0f, f.minH), Mathf.Min(f.maxH, roofY), ys, glass);
        // (a building whose parts all start higher up: its outline at the bottom storey)
        if (!anyLow && b.shapeBase != null && ys.Length > 1) StandInPart(b, b.shapeBase.rings, 0f, ys[1], ys, glass);
    }
    void StandInPart(CityMap.Building b, Vector2[][] rings, float lo, float hi, float[] ys, float glass)
    {
        if (hi - lo < 0.1f || rings == null) return;
        int top = ys.Length - 1;
        foreach (var p in rings)
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            {
                float ax = p[j].x, az = p[j].y, bx = p[i].x, bz = p[i].y, dx = bx - ax, dz = bz - az;
                float len = Mathf.Sqrt(dx * dx + dz * dz);
                if (len < 0.05f) continue;
                // (outside on its right: Face's normal is (dz, -dx); flipped if that side is inside)
                float mx = (ax + bx) * 0.5f + dz / len * 0.05f, mz = (az + bz) * 0.5f - dx / len * 0.05f;
                if (InRings(rings, mx, mz)) { (ax, bx) = (bx, ax); (az, bz) = (bz, az); dx = -dx; dz = -dz; }
                // (which way it faces, for its colours: 0 -z, 1 +x, 2 +z, 3 -x, as StandIn's)
                int side = Mathf.Abs(dz) > Mathf.Abs(dx) ? (dz > 0f ? 1 : 3) : (dx > 0f ? 0 : 2);
                for (int s = 0; s < top; s++)
                {
                    float s0 = ys[s], s1 = ys[s + 1];
                    if (s1 <= lo || s0 >= hi) continue;
                    float y0 = b.y0 + Mathf.Max(s0, lo), y1 = b.y0 + Mathf.Min(s1, hi), h = y1 - y0;
                    float g = s == 0 && b.district == CityMap.District.Shops ? 0.7f : glass;
                    float sill = y0 + h * (1f - g) * 0.45f, head = sill + h * g;
                    Color fw = CityLooks.FarWall(b, s, top, side);
                    Face(ax, az, bx, bz, y0, sill, s == 0 ? b.trim : fw);
                    Face(ax, az, bx, bz, sill, head, b.glass);
                    Face(ax, az, bx, bz, head, y1, fw);
                }
            }
        // the roof: each outer ring as triangles (a courtyard's ring is left open under it)
        float ry = b.y0 + hi;
        foreach (var p in rings)
        {
            if (p.Length < 3) continue;
            if (Hole(rings, p)) continue;
            Roof(p, ry, b.roof);
        }
    }
    static bool InRings(Vector2[][] rings, float x, float z)
    {
        bool inside = false;
        foreach (var p in rings)
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                if ((p[i].y > z) != (p[j].y > z) && x < (p[j].x - p[i].x) * (z - p[i].y) / (p[j].y - p[i].y) + p[i].x) inside = !inside;
        return inside;
    }
    // a ring inside an odd number of the others is a courtyard
    static bool Hole(Vector2[][] rings, Vector2[] ring)
    {
        int count = 0;
        float x = ring[0].x, z = ring[0].y;
        foreach (var p in rings)
        {
            if (p == ring) continue;
            bool inside = false;
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                if ((p[i].y > z) != (p[j].y > z) && x < (p[j].x - p[i].x) * (z - p[i].y) / (p[j].y - p[i].y) + p[i].x) inside = !inside;
            if (inside) count++;
        }
        return (count & 1) == 1;
    }
    // a flat roof over a ring (ear clipping; a ring that can't be cut cleanly gets the rest as a fan)
    static readonly List<int> earIdx = new List<int>();
    static void Roof(Vector2[] p, float y, Color col)
    {
        int n = p.Length;
        if (n > 2 && (p[0] - p[n - 1]).sqrMagnitude < 1e-6f) n--;   // (a closed ring's repeated last point)
        if (n < 3) return;
        float area = 0f;
        for (int i = 0, j = n - 1; i < n; j = i++) area += (p[j].x - p[i].x) * (p[j].y + p[i].y);
        bool ccw = area < 0f;   // (counter-clockwise seen from above, x right, z up)
        earIdx.Clear();
        for (int i = 0; i < n; i++) earIdx.Add(i);
        int at = V.Count; Color32 cc = col;
        for (int i = 0; i < n; i++) { V.Add(new Vector3(p[i].x, y, p[i].y)); N.Add(Vector3.up); C.Add(cc); }
        int guard = n * n;
        while (earIdx.Count > 3 && guard-- > 0)
        {
            bool cut = false;
            for (int k = 0; k < earIdx.Count; k++)
            {
                int ia = earIdx[(k + earIdx.Count - 1) % earIdx.Count], ib = earIdx[k], ic = earIdx[(k + 1) % earIdx.Count];
                Vector2 a = p[ia], bb = p[ib], c = p[ic];
                float cr = (bb.x - a.x) * (c.y - a.y) - (bb.y - a.y) * (c.x - a.x);
                if (ccw ? cr <= 0f : cr >= 0f) continue;   // (a reflex corner: not an ear)
                bool empty = true;
                foreach (int o in earIdx)
                {
                    if (o == ia || o == ib || o == ic) continue;
                    if (InTri(p[o], a, bb, c)) { empty = false; break; }
                }
                if (!empty) continue;
                RoofTri(at + ia, at + ib, at + ic);
                earIdx.RemoveAt(k);
                cut = true;
                break;
            }
            if (!cut) break;
        }
        for (int k = 1; k + 1 < earIdx.Count; k++) RoofTri(at + earIdx[0], at + earIdx[k], at + earIdx[k + 1]);
    }
    static bool InTri(Vector2 q, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = (q.x - b.x) * (a.y - b.y) - (a.x - b.x) * (q.y - b.y), d2 = (q.x - c.x) * (b.y - c.y) - (b.x - c.x) * (q.y - c.y), d3 = (q.x - a.x) * (c.y - a.y) - (c.x - a.x) * (q.y - a.y);
        bool neg = d1 < 0f || d2 < 0f || d3 < 0f, pos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(neg && pos);
    }
    // (facing up whichever way round its corners came)
    static void RoofTri(int a, int b, int c)
    {
        if (Vector3.Cross(V[b] - V[a], V[c] - V[a]).y >= 0f) { T.Add(a); T.Add(b); T.Add(c); }
        else { T.Add(a); T.Add(c); T.Add(b); }
    }

    void StandInBridge(CityMap.Building p)
    {
        if (p.oriented)
        {
            // a real bridge's piece at an angle: its deck as a slab along it
            float dx = p.bx - p.ax, dz = p.bz - p.az, len = Mathf.Max(0.01f, Mathf.Sqrt(dx * dx + dz * dz));
            Vector3 side = new Vector3(-dz / len, 0f, dx / len) * (p.width * 0.5f);
            Vector3 a = new Vector3(p.ax, CityGround.Street + p.ha, p.az), b = new Vector3(p.bx, CityGround.Street + p.hb, p.bz);
            Vector3 down = Vector3.down * 0.8f;
            Quad(a - side, a + side, b + side, b - side, Vector3.up, p.roof);
            Quad(a - side + down, b - side + down, b + side + down, a + side + down, Vector3.down, p.wall);
            Quad(a + side, a + side + down, b + side + down, b + side, side.normalized, p.wall);
            Quad(a - side, b - side, b - side + down, a - side + down, -side.normalized, p.wall);
            if (p.pillar && p.ha + p.hb > 2f)
            {
                Vector3 m = (a + b) * 0.5f;
                Box(new Vector3(m.x - 0.7f, p.y0, m.z - 0.7f), new Vector3(m.x + 0.7f, m.y - 0.8f, m.z + 0.7f), p.trim, p.trim);
            }
            return;
        }
        float a0 = p.deckA, a1 = p.deckB, mid = (a0 + a1) * 0.5f;
        float y = CityMap.DeckAt(p, mid);
        Vector3 min = p.axis == 0 ? new Vector3(a0, y - 0.8f, p.z0) : new Vector3(p.x0, y - 0.8f, a0);
        Vector3 max = p.axis == 0 ? new Vector3(a1, y, p.z1) : new Vector3(p.x1, y, a1);
        Box(min, max, p.wall, p.roof);
        float pc = mid, half = 1.2f;
        float pw = (p.axis == 0 ? p.z1 - p.z0 : p.x1 - p.x0) * 0.35f;
        float pcx = p.axis == 0 ? pc : (p.x0 + p.x1) * 0.5f, pcz = p.axis == 0 ? (p.z0 + p.z1) * 0.5f : pc;
        Vector3 pmin = new Vector3(pcx - (p.axis == 0 ? half : pw), CityGround.Sea - 8f, pcz - (p.axis == 0 ? pw : half));
        Vector3 pmax = new Vector3(pcx + (p.axis == 0 ? half : pw), y - 0.8f, pcz + (p.axis == 0 ? pw : half));
        if (pmax.y > pmin.y + 1f) Box(pmin, pmax, p.trim, p.trim);
    }

    // ------------------------------------------------------------------ the far land and the ocean
    void FarLand()
    {
        var g = map.ground;
        const float Step = 8f;
        int cells = Mathf.CeilToInt(map.size / Step);
        var v = new List<Vector3>(); var c = new List<Color32>(); var n = new List<Vector3>(); var t = new List<int>();
        var hs = new float[(cells + 1) * (cells + 1)];
        for (int k = 0; k <= cells; k++) for (int i = 0; i <= cells; i++) hs[i + (cells + 1) * k] = Mathf.Max(g.Height(-map.half + i * Step, -map.half + k * Step), CityGround.Sea - 12f);
        for (int k = 0; k < cells; k++)
            for (int i = 0; i < cells; i++)
            {
                float h00 = hs[i + (cells + 1) * k], h10 = hs[i + 1 + (cells + 1) * k], h01 = hs[i + (cells + 1) * (k + 1)], h11 = hs[i + 1 + (cells + 1) * (k + 1)];
                if (Mathf.Max(Mathf.Max(h00, h10), Mathf.Max(h01, h11)) < CityGround.Sea - 0.3f) continue;   // (under the sea: the ocean covers it)
                float x = -map.half + i * Step, z = -map.half + k * Step;
                float mx = x + Step * 0.5f, mz = z + Step * 0.5f, hm = (h00 + h10 + h01 + h11) * 0.25f;
                Color col = Gen.MaterialColour(g.Material(mx, hm - 0.1f, mz, 0.1f));
                int b = v.Count;
                const float Sink = 1.2f;
                v.Add(new Vector3(x, h00 - Sink, z)); v.Add(new Vector3(x, h01 - Sink, z + Step)); v.Add(new Vector3(x + Step, h11 - Sink, z + Step)); v.Add(new Vector3(x + Step, h10 - Sink, z));
                var nn = Vector3.Cross(new Vector3(0f, h01 - h00, Step), new Vector3(Step, h10 - h00, 0f)).normalized;
                Color32 cc = col;
                for (int q = 0; q < 4; q++) { c.Add(cc); n.Add(nn); }
                t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3);
            }
        var mesh = new Mesh { name = "City far land", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.SetVertices(v); mesh.SetColors(c); mesh.SetNormals(n); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
        farMat = new Material(HumanBody.SharedMaterial()) { name = "City far land" };
        farMat.SetFloat("_Ground", 1f); farMat.SetColor("_Base", Color.white);
        farLand = new GameObject("City far land");
        farLand.transform.SetParent(transform, false);
        farLand.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = farLand.AddComponent<MeshRenderer>(); mr.sharedMaterial = farMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        // the ocean: one big sheet, 3 times the map across
        var wm = VoxelTerrain.WaterMaterial();
        if (wm != null)
        {
            seaMat = new Material(wm) { name = "City ocean" };
            float R = map.size * 1.5f, y = CityGround.Sea;
            var sm = new Mesh { name = "City ocean" };
            sm.SetVertices(new List<Vector3> { new Vector3(-R, y, -R), new Vector3(-R, y, R), new Vector3(R, y, R), new Vector3(R, y, -R) });
            sm.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            sm.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            sm.SetUVs(0, new List<Vector2> { Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero });
            sm.RecalculateBounds();
            sea = new GameObject("City ocean");
            sea.transform.SetParent(transform, false);
            sea.AddComponent<MeshFilter>().sharedMesh = sm;
            var sr = sea.AddComponent<MeshRenderer>(); sr.sharedMaterial = seaMat; sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    // ------------------------------------------------------------------ each frame
    void Update()
    {
        VoxelWorld.Bubbles = collisionBubbles;   // (for buildings made from now on)
        var world = VoxelTerrain.Main; var cam = Camera.main;
        if (world == null || cam == null || map == null) return;
        // seeing far: thin haze, a long camera; the far land and ocean start where the horizon tiles stop
        world.hazeDistance = Mathf.Max(world.hazeDistance, viewDistance / 1.75f);
        cam.farClipPlane = Mathf.Max(cam.farClipPlane, viewDistance * 1.3f);
        float clip = VoxelHorizon.Main != null ? VoxelHorizon.Main.radius - 6f : Mathf.Max(16f, (world.viewChunks - 1) * VoxelTerrain.Size - 4f);
        if (farMat != null) farMat.SetFloat("_FarClip", clip);
        if (seaMat != null) seaMat.SetFloat("_FarClip", clip);

        Vector3 at = cam.transform.position;
        VoxelWorld.PumpFocus = at;   // (the nearest building is drawn first)
        // a long jump (the map, a respawn far off): wait again until everything round you is made
        if (haveLast && (at - lastAt).sqrMagnitude > 150f * 150f) StartLoading();
        lastAt = at; haveLast = true;
        // buildings' cubes, ready: put them up (drawn a few blocks a frame from now, unseen until all drawn)
        for (int k = jobs.Count - 1; k >= 0; k--)
        {
            var j = jobs[k];
            if (!j.task.IsCompleted) continue;
            jobs.RemoveAt(k);
            var b = j.b;
            if (j.task.Status == TaskStatus.RanToCompletion && real.TryGetValue(b.index, out var r) && r.v == null)
            {
                var cu = j.task.Result;
                // (a building's two layers, finish and core: CityConstruction; a bridge is concrete through)
                var lay = b.use == CityMap.Use.Bridge ? null : CityConstruction.Spec(b);
                r.v = VoxelWorld.ShapeDeferred(transform, b.use == CityMap.Use.Bridge ? "Bridge" : "Building", cu.min, cu.nx, cu.ny, cu.nz, cu.cells, cu.palette, VoxelWorld.Anchor.Bottom, true, cu.leafFrom, cu.glass, cu.glassThick, cu.boxes, cu.texBoxes, cu.texData,
                    lay != null ? lay.core : b.facade == CityMap.Facade.Brick ? Matter.BrickBuilding : Matter.ConcreteBuilding, cu.scars, lay?.coreCol, lay?.finish);
                // (what it is, without its big arrays: for writing it to the disk when it goes down)
                r.shape = new Cubes { nx = cu.nx, ny = cu.ny, nz = cu.nz, min = cu.min, palette = cu.palette, glass = cu.glass, leafFrom = cu.leafFrom, glassThick = cu.glassThick };
                if (cu.fromDisk) { fromDisk++; memory.loaded++; if (cu.scars != null) memory.loadedDamaged++; memory.lastLoadMs = cu.ms; }
                else { madeFresh++; memory.lastMakeMs = cu.ms; }
            }
            else if (j.task.Status != TaskStatus.RanToCompletion) { Debug.LogWarning("City: a building failed: " + j.task.Exception?.GetBaseException().Message); real.Remove(b.index); }
        }
        using (PerfLog.Section("City: making buildings' blocks (Pump)")) VoxelWorld.Pump(Loading ? 60f : 5f);
        // finished drawing: it shows and its stand-in goes, in the same frame
        var shownNow = false;
        foreach (var r in real.Values)
            if (!r.shown && r.v != null && r.v.Ready) { r.shown = true; tileDirty[r.b.tile] = true; shownNow = true; Measure(r); }
        if (shownNow) for (int t = 0; t < tileDirty.Length; t++) if (tileDirty[t]) BuildTile(t);

        scanT -= Time.unscaledDeltaTime;
        if (scanT <= 0f || Loading)
        {
            scanT = 0.1f;
            using (PerfLog.Section("City: choosing buildings to make (Scan)")) Scan(at);
        }
        if (Loading) { Blank(true); CheckLoaded(at); }   // (the camera may only now exist, or be a new one)
        int rebuilt = 0;
        using (PerfLog.Section("City: stand-ins (BuildTile)"))
            for (int t = 0; t < tileDirty.Length && (rebuilt < 2 || Loading); t++) if (tileDirty[t]) { BuildTile(t); rebuilt++; }
    }

    // what it really takes, now it's made (it was a guess till now)
    void Measure(Real r)
    {
        long now = r.v.MemoryBytes();
        usedBytes += now - r.bytes; r.bytes = now; r.measured = true;
    }

    void StartLoading()
    {
        if (Loading) return;
        Loading = true; loadingSince = Time.realtimeSinceStartup;
        timeScaleBefore = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;   // (everything stops while it's made: he can't fall or be hurt meanwhile)
        shownProgress = 0f;
        Blank(true);
    }

    // while it loads the camera draws nothing (a black screen: no time spent drawing the city half made)
    Camera blankCam; int blankMask; CameraClearFlags blankClear; Color blankBack;
    void Blank(bool on)
    {
        if (on)
        {
            var cam = Camera.main;
            if (cam == null || cam == blankCam) return;
            Blank(false);
            blankCam = cam; blankMask = cam.cullingMask; blankClear = cam.clearFlags; blankBack = cam.backgroundColor;
            cam.cullingMask = 0; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
        }
        else if (blankCam != null)
        {
            blankCam.cullingMask = blankMask; blankCam.clearFlags = blankClear; blankCam.backgroundColor = blankBack;
            blankCam = null;
        }
    }

    // done when every building within reach is up and fully drawn (or after a minute, whatever happens)
    void CheckLoaded(Vector3 at)
    {
        loadNeed = 0; loadDone = 0;
        foreach (var b in map.buildings)
        {
            if (DistTo(b, at) > realRadius) continue;
            loadNeed++;
            if (real.TryGetValue(b.index, out var r) && r.v != null && r.v.Ready) loadDone++;
            else if (!real.ContainsKey(b.index) && usedBytes + Shape.Bytes(b) > Budget) loadDone++;   // (no room for it: it stays a solid stand-in)
        }
        if (loadDone >= loadNeed || Time.realtimeSinceStartup - loadingSince > 60f)
        {
            Debug.Log("City: loaded " + loadDone + " of " + loadNeed + " buildings round you in " + (Time.realtimeSinceStartup - loadingSince).ToString("0.0") + " s");
            Loading = false;
            Time.timeScale = timeScaleBefore;
            Blank(false);
            for (int t = 0; t < tileDirty.Length; t++) if (tileDirty[t]) BuildTile(t);
        }
    }

    // what the disk memory is doing (top right)
    GUIStyle hudStyle;
    void MemoryHud()
    {
        if (memory == null || memory.Off) return;
        hudStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight, fontSize = 12 };
        string t = "Disk memory: " + memory.Saved + " buildings kept (" + (memory.Bytes / 1048576f).ToString("0.0") + " MB)"
                 + "\nread back from disk: " + memory.loaded + " (" + memory.loadedDamaged + " still damaged), made fresh: " + madeFresh
                 + "\nlast read " + memory.lastLoadMs.ToString("0") + " ms, last made " + memory.lastMakeMs.ToString("0") + " ms (worker threads)";
        var r = new Rect(Screen.width - 520, 8, 512, 60);
        var old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.7f); GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), t, hudStyle);
        GUI.color = Color.white; GUI.Label(r, t, hudStyle);
        GUI.color = old;
    }

    // the loading screen: black, a progress bar (it never goes back)
    float shownProgress; Texture2D loadWhite;
    void OnGUI()
    {
        if (!Loading) { MemoryHud(); return; }
        if (loadWhite == null) { loadWhite = new Texture2D(1, 1); loadWhite.SetPixel(0, 0, Color.white); loadWhite.Apply(); }
        if (loadNeed > 0) shownProgress = Mathf.Max(shownProgress, (float)loadDone / loadNeed);
        var old = GUI.color;
        GUI.color = Color.black; GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), loadWhite);
        float w = Screen.width * 0.4f, h = Mathf.Max(6f, Screen.height * 0.012f), x = (Screen.width - w) * 0.5f, y = Screen.height * 0.5f - h * 0.5f;
        GUI.color = new Color(1f, 1f, 1f, 0.18f); GUI.DrawTexture(new Rect(x, y, w, h), loadWhite);
        GUI.color = Color.white; GUI.DrawTexture(new Rect(x, y, w * shownProgress, h), loadWhite);
        GUI.color = old;
    }

    static float DistTo(CityMap.Building b, Vector3 p)
    {
        float dx = Mathf.Max(0f, Mathf.Max(b.x0 - p.x, p.x - b.x1)), dz = Mathf.Max(0f, Mathf.Max(b.z0 - p.z, p.z - b.z1));
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    readonly List<int> gone = new List<int>();
    void Scan(Vector3 at)
    {
        // far ones down
        gone.Clear();
        foreach (var kv in real) if (!Busy(kv.Value.b) && DistTo(kv.Value.b, at) > dropRadius) gone.Add(kv.Key);
        foreach (int i in gone)
        {
            var r = real[i];
            if (r.v != null) { memory.Save(i, r.v, r.shape); Destroy(r.v.gameObject); }
            usedBytes -= r.bytes;
            real.Remove(i);
            tileDirty[r.b.tile] = true;
        }
        // the nearest ones not up yet: their cubes worked out, a few at once on worker threads (loading: as many as
        // there are cores)
        int most = Loading ? Mathf.Max(parallel, System.Environment.ProcessorCount - 1) : parallel;
        noRoom.Clear();
        while (jobs.Count < most)
        {
            CityMap.Building best = null; float bd = Loading ? realRadius : prepareRadius;
            foreach (var b in map.buildings)
            {
                if (real.ContainsKey(b.index) || noRoom.Contains(b.index)) continue;
                float d = DistTo(b, at);
                if (d < bd) { bd = d; best = b; }
            }
            if (best == null) return;
            long bytes = Shape.Bytes(best);
            // no room: the furthest ones out past the real radius make room for it (nearest always wins)
            if (bytes <= Budget) while (usedBytes + bytes > Budget && DropFurthest(at, Mathf.Max(bd, realRadius))) { }
            // (still no room, or bigger than the whole budget (a real megaproject): it stays a stand-in, and the next
            // nearest is tried instead of waiting on it for ever)
            if (usedBytes + bytes > Budget) { noRoom.Add(best.index); continue; }
            usedBytes += bytes;
            real[best.index] = new Real { b = best, bytes = bytes };
            var bb = best;
            if (bb.use == CityMap.Use.Bridge) bb.y0 = Shape.SeaFloor(bb);   // (the ground is read here, on the main thread)
            // been here before: it's on the disk (once it's finished being written), read back instead of made again
            var mem = memory; int idx = bb.index; bool remembered = mem.Has(idx); var writing = mem.Pending(idx);
            jobs.Add(new Job { b = bb, task = Task.Run(() =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Cubes cu = default; bool loaded = false;
                if (remembered)
                {
                    writing?.Wait();
                    loaded = mem.TryLoad(idx, out cu, out int[] scars);
                    cu.scars = scars;
                }
                if (!loaded) cu = bb.use == CityMap.Use.Bridge ? Shape.Bridge(bb) : Shape.Building(bb);
                cu.fromDisk = loaded;
                // (its knocked-out cubes marked for its textures, so the faces round them show broken)
                if (cu.scars != null) foreach (int sc in cu.scars) if (sc >= 0 && sc < cu.cells.Length && cu.cells[sc] == 0) cu.cells[sc] = 255;
                VoxelWorld.PlanTextures(cu.cells, cu.nx, cu.ny, cu.nz, out cu.texBoxes, out cu.texData);   // (each block's cubes for drawing)
                if (cu.scars != null) foreach (int sc in cu.scars) if (sc >= 0 && sc < cu.cells.Length && cu.cells[sc] == 255) cu.cells[sc] = 0;
                // (its collision boxes too, here off the main thread: working them out there was most of a frame's work)
                cu.boxes = VoxelWorld.PlanBoxes(cu.cells, cu.nx, cu.ny, cu.nz, cu.leafFrom);
                cu.ms = (float)clock.Elapsed.TotalMilliseconds;
                return cu;
            }) });
        }
    }
    readonly HashSet<int> noRoom = new HashSet<int>();
    bool Busy(CityMap.Building b) { foreach (var j in jobs) if (j.b == b) return true; return false; }

    // take down the furthest breakable building further than `beyond` (m); false if there's none
    bool DropFurthest(Vector3 at, float beyond)
    {
        int far = -1; float fd = beyond;
        foreach (var kv in real)
        {
            if (Busy(kv.Value.b)) continue;
            float d = DistTo(kv.Value.b, at);
            if (d > fd) { fd = d; far = kv.Key; }
        }
        if (far < 0) return false;
        var r = real[far];
        if (r.v != null) { memory.Save(far, r.v, r.shape); Destroy(r.v.gameObject); }
        usedBytes -= r.bytes;
        real.Remove(far);
        tileDirty[r.b.tile] = true;
        return true;
    }

    // ------------------------------------------------------------------ the cubes of one building or bridge piece
    public static class Shape
    {
        public static readonly Color Helipad = new Color(0.24f, 0.55f, 0.3f);
        const float H = VoxelWorld.H;
        static int Cubes(float m) => Mathf.Max(1, Mathf.RoundToInt(m / H));

        public static float Height(CityMap.Building b) => Cubes(b.height) * H;
        // where each storey starts (m above its base), and the roof as the last
        public static float[] Storeys(CityMap.Building b)
        {
            int[] s = StoreyCubes(b, out int roof);
            var f = new float[s.Length + 1];
            for (int i = 0; i < s.Length; i++) f[i] = s[i] * H;
            f[s.Length] = roof * H;
            return f;
        }
        static int[] StoreyCubes(CityMap.Building b, out int roof)
        {
            int n = b.district == CityMap.District.Industry ? 1 : b.floors;
            var s = new int[n];
            int y = 0;
            for (int i = 0; i < n; i++) { s[i] = y; y += Cubes(i == 0 && b.district != CityMap.District.Industry ? b.groundH : b.floorH); }
            roof = y;
            return s;
        }
        public static int Bytes(CityMap.Building b)
        {
            if (b.use == CityMap.Use.Bridge) return Cubes(b.x1 - b.x0) * Cubes(b.z1 - b.z0) * 110;
            // (plus the stair hut on the roof, the sign over the door, a factory's chimney: CityInteriors, CityFacades)
            // (and its cubes again on the graphics card, and its collision boxes; measured once it's made)
            return 2 * Cubes(b.x1 - b.x0) * Cubes(b.z1 - b.z0) * (Cubes(b.height) + 20 + (b.role == CityMap.Role.Factory ? 44 : 0));
        }

        // a building: its plan (outline storey by storey, stairs, lift: CityInteriors), its shell (floors, walls, windows,
        // balconies, the door, signs, the roof: CityFacades), its inside (CityInteriors), its roof top, then the palette
        // (CityInteriors' values: 1 wall, 2 trim, 3 glass, 4 roof, 5 helipad, 6 white, 7 dark, 8 machinery, 9 on inside,
        // 30 leaves). Glass (3) is drawn see-through and leaves (30 up) as leaves by VoxelWorld.
        public static Cubes Building(CityMap.Building b)
        {
            int nx = Cubes(b.x1 - b.x0), nz = Cubes(b.z1 - b.z0), ny0 = Cubes(b.height);
            int[] storeys = StoreyCubes(b, out int roof);
            roof = Mathf.Min(roof, ny0 - 2);
            var plan = CityInteriors.MakePlan(b, nx, ny0, nz, storeys, roof);
            int ny = plan.ny;
            var cells = new byte[nx * ny * nz];
            CityFacades.Shell(cells, plan);
            CityInteriors.Fill(cells, plan);
            CityFacades.RoofTop(cells, plan);
            CityInteriors.Roof(cells, plan);
            CityLooks.Paint(cells, plan);    // its colour scheme on its walls and floor edges, the slab rings
            CityLooks.Nature(cells, plan);   // ivy, window boxes, terrace and roof gardens
            CityConstruction.Build(cells, plan);   // what it's built of: grouted cells, tie beams, columns, beams, ceilings, studs
            var pal = CityInteriors.Colours(b);
            pal[0] = b.wall; pal[1] = b.trim; pal[2] = b.glass; pal[3] = b.roof; pal[4] = Helipad; pal[5] = new Color(0.95f, 0.95f, 0.93f); pal[6] = new Color(0.2f, 0.2f, 0.22f); pal[7] = new Color(0.7f, 0.71f, 0.72f);
            CityConstruction.Colours(b, pal);
            return new Cubes { cells = cells, nx = nx, ny = ny, nz = nz, min = new Vector3(b.x0, b.y0, b.z0), palette = pal, glass = CityInteriors.Glass, leafFrom = CityInteriors.LeafFrom, glassThick = b.glassThick };
        }

        static void Slab(byte[] cells, int nx, int ny, int nz, int y, byte v)
        {
            if (y < 0 || y >= ny) return;
            for (int z = 0; z < nz; z++) { int row = (z * ny + y) * nx; for (int x = 0; x < nx; x++) cells[row + x] = v; }
        }
        // the outer ring of cubes at height y, each one's value from where it is along its face (u of len)
        static void Ring(byte[] cells, int nx, int ny, int nz, int y, System.Func<int, int, byte> at)
        {
            for (int x = 0; x < nx; x++) { cells[(0 * ny + y) * nx + x] = at(x, nx); cells[((nz - 1) * ny + y) * nx + x] = at(nx - 1 - x, nx); }
            for (int z = 1; z < nz - 1; z++) { cells[(z * ny + y) * nx + 0] = at(nz - 1 - z, nz); cells[(z * ny + y) * nx + nx - 1] = at(z, nz); }
        }

        // a bridge piece: palette 1 concrete, 2 pillar, 3 asphalt, 4 white paint, 5 yellow paint, 6 railing
        public static Cubes Bridge(CityMap.Building p)
        {
            if (p.oriented) return BridgeAtAngle(p);
            float lo = Mathf.Floor(Mathf.Min(p.y0, CityGround.Sea - 2f) / H) * H;
            float hiTop = Mathf.Max(CityMap.DeckAt(p, p.deckA), CityMap.DeckAt(p, p.deckB));
            hiTop = Mathf.Max(hiTop, CityMap.DeckAt(p, (p.deckA + p.deckB) * 0.5f)) + 1.2f;
            int L = Cubes(p.deckB - p.deckA), W = Cubes(p.axis == 0 ? p.z1 - p.z0 : p.x1 - p.x0), ny = Cubes(hiTop - lo) + 1;
            int nx = p.axis == 0 ? L : W, nz = p.axis == 0 ? W : L;
            var cells = new byte[nx * ny * nz];
            int Idx(int x, int y, int z) => (z * ny + y) * nx + x;
            void Set(int a, int w, int y, byte v) { int x = p.axis == 0 ? a : w, z = p.axis == 0 ? w : a; if (y >= 0 && y < ny) cells[Idx(x, y, z)] = v; }
            int centre = W / 2;
            for (int a = 0; a < L; a++)
            {
                float along = p.deckA + (a + 0.5f) * H;
                int top = Mathf.RoundToInt((CityMap.DeckAt(p, along) - lo) / H) - 1;   // the deck's top cube
                bool dash = Mod(along, 9f) < 3f;
                for (int w = 0; w < W; w++)
                {
                    // the deck: 0.8 m of concrete, asphalt on top
                    for (int y = top - 3; y < top; y++) Set(a, w, y, 1);
                    byte surf = 3;
                    if (w == 2 || w == W - 3) surf = 4;                                   // white edge lines
                    else if ((w == centre || w == centre - 1) && dash) surf = 5;          // yellow dashes down the middle
                    Set(a, w, top, surf);
                    if (w == 0 || w == W - 1) for (int y = top + 1; y <= top + 5; y++) Set(a, w, y, 6);   // the railings
                }
            }
            // the pillar, in the middle of the piece, down to the sea floor
            {
                int a0 = L / 2 - 6, a1 = L / 2 + 6, w0 = W / 2 - W * 30 / 100, w1 = W / 2 + W * 30 / 100;
                float mid = (p.deckA + p.deckB) * 0.5f;
                int under = Mathf.RoundToInt((CityMap.DeckAt(p, mid) - lo) / H) - 4;
                for (int a = a0; a <= a1; a++) for (int w = w0; w <= w1; w++) for (int y = 0; y < under; y++) Set(a, w, y, 2);
            }
            var pal = new[] { p.wall, p.trim, p.roof, new Color(0.93f, 0.93f, 0.9f), new Color(0.96f, 0.78f, 0.22f), new Color(0.55f, 0.57f, 0.6f) };
            var min = p.axis == 0 ? new Vector3(p.deckA, lo, p.z0) : new Vector3(p.x0, lo, p.deckA);
            return new Cubes { cells = cells, nx = nx, ny = ny, nz = nz, min = min, palette = pal };
        }
        // a real bridge's piece at an angle (CityReal): its deck from one end's height to the other's over the street,
        // 0.8 m of concrete with asphalt on top (a line down the middle of a two-way road; ballast and rails for the
        // rail), railings along both edges, a pillar in its middle down to the ground or the bay's floor.
        // Palette: 1 concrete, 2 pillar, 3 asphalt, 4 white paint, 5 yellow paint, 6 railing, 7 ballast, 8 rail
        static Cubes BridgeAtAngle(CityMap.Building p)
        {
            float lo = Mathf.Floor(Mathf.Min(p.y0, CityGround.Street - 1.2f) / H) * H;
            float hiTop = CityGround.Street + Mathf.Max(p.ha, p.hb) + 1.4f;
            int nx = Cubes(p.x1 - p.x0), nz = Cubes(p.z1 - p.z0), ny = Cubes(hiTop - lo) + 1;
            var cells = new byte[nx * ny * nz];
            float dx = p.bx - p.ax, dz = p.bz - p.az, len = Mathf.Max(0.01f, Mathf.Sqrt(dx * dx + dz * dz)), ux = dx / len, uz = dz / len;
            float hw = p.width * 0.5f;
            bool twoWay = p.deckKind == 0 && (p.deckSub == 0 || p.deckSub == 4);
            for (int z = 0; z < nz; z++)
                for (int x = 0; x < nx; x++)
                {
                    float wx = p.x0 + (x + 0.5f) * H - p.ax, wz = p.z0 + (z + 0.5f) * H - p.az;
                    float t = wx * ux + wz * uz, a = wz * ux - wx * uz;
                    if (t < -H * 0.5f || t > len + H * 0.5f || Mathf.Abs(a) > hw + 0.3f) continue;
                    float deck = CityGround.Street + Mathf.Lerp(p.ha, p.hb, Mathf.Clamp01(t / len));
                    int top = Mathf.RoundToInt((deck - lo) / H) - 1;
                    int bottom = Mathf.Max(0, top - 4);
                    if (p.ha + p.hb < 1.2f) bottom = 0;   // (where it's still down at the street: solid under it, an embankment)
                    for (int y = bottom; y < top && y < ny; y++) cells[(z * ny + y) * nx + x] = 1;
                    if (top < 0 || top >= ny) continue;
                    byte surf;
                    float aa = Mathf.Abs(a);
                    if (p.deckKind == 1) surf = aa > 0.6f && aa < 0.8f ? (byte)8 : (byte)7;
                    else surf = twoWay && aa < 0.15f ? (byte)5 : aa > hw - 0.5f && aa < hw - 0.3f ? (byte)4 : (byte)3;
                    if (aa > hw - 0.1f)
                    {
                        surf = 1;
                        for (int y = top + 1; y <= top + 5 && y < ny; y++) cells[(z * ny + y) * nx + x] = 6;   // the railing
                    }
                    cells[(z * ny + top) * nx + x] = surf;
                    // the pillar, in the middle of the piece
                    if (p.pillar && Mathf.Abs(t - len * 0.5f) < 0.7f && aa < Mathf.Max(0.8f, hw * 0.55f))
                        for (int y = 0; y < bottom; y++) cells[(z * ny + y) * nx + x] = 2;
                }
            var pal = new[] { p.wall, p.trim, p.roof, new Color(0.93f, 0.93f, 0.9f), new Color(0.96f, 0.78f, 0.22f), new Color(0.6f, 0.62f, 0.64f), new Color(0.44f, 0.42f, 0.4f), new Color(0.52f, 0.5f, 0.48f) };
            return new Cubes { cells = cells, nx = nx, ny = ny, nz = nz, min = new Vector3(p.x0, lo, p.z0), palette = pal };
        }
        public static float SeaFloor(CityMap.Building p)
        {
            var g = CityMap.Current != null ? CityMap.Current.ground : default;
            if (!g.on) return CityGround.Sea - 8f;
            if (p.oriented)
            {
                // (the lowest ground or bay floor under it)
                float lowest = 1e9f;
                for (int k = 0; k <= 4; k++) { float t = k / 4f; lowest = Mathf.Min(lowest, g.Height(Mathf.Lerp(p.ax, p.bx, t), Mathf.Lerp(p.az, p.bz, t))); }
                return lowest - 0.4f;
            }
            float mid = (p.deckA + p.deckB) * 0.5f;
            float x = p.axis == 0 ? mid : (p.x0 + p.x1) * 0.5f, z = p.axis == 0 ? (p.z0 + p.z1) * 0.5f : mid;
            return g.Height(x, z) - 0.4f;
        }
        static float Mod(float v, float m) => v - Mathf.Floor(v / m) * m;
    }
}
