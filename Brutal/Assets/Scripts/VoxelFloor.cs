// The arena floor, made of voxels (cubes 15.6 cm across, up to 8 deep) so big impacts can dig craters into it.
// Craters are shaped like real ones: a bowl about a fifth as deep as it is wide, a raised rim of thrown-up floor
// round the edge, a ragged outline (never a perfect circle) and loose bits scattered outside it.
// Cheap on purpose:
//  - what you see is one mesh per 32 x 32 patch of floor; flat areas are merged into big rectangles, so an untouched
//    floor is a handful of triangles. Only patches that get dug are rebuilt, a few per frame at most.
//  - what things stand on is a Unity heightfield (TerrainCollider): one simple collider for the whole floor, changed
//    in place where it's dug. No mesh colliders, no collider per voxel.
//  - dug voxels just disappear: no particles, no pieces (the power that dug may throw its own dust).
// Under pillars, cover walls and right next to the outer walls it can't be dug, so nothing is left floating.
// HumanArena makes it. VoxelFloor.Main.Dig(...) digs a crater.
using System.Collections.Generic;
using UnityEngine;

public class VoxelFloor : MonoBehaviour
{
    public static VoxelFloor Main;
    // the ground, whichever there is (this arena floor or the open world's VoxelTerrain): a crater, a dent, a few cubes
    public static bool Any => Main != null || VoxelTerrain.Main != null;
    public static void DigAt(Vector3 at, float radius, float depth) { if (Main != null) Main.Dig(at, radius, depth); else VoxelTerrain.Dig(at, radius, depth); }
    public static void DentAt(Vector3 at, float radius) { if (Main != null) Main.Dent(at, radius); else VoxelTerrain.Dent(at, radius); }
    public static void PitAt(Vector3 at, int cubes) { if (Main != null) Main.Pit(at, cubes); else VoxelTerrain.Dig(at, VoxelTerrain.Cell * (0.5f + 0.2f * cubes), VoxelTerrain.Cell * 0.6f); }
    public static bool IsGround(Collider c) => c != null && (c.GetComponentInParent<VoxelFloor>() != null || VoxelTerrain.Owns(c));
    public const int Res = 256, Chunk = 32, MaxDepth = 8, MaxRise = 3;
    public const float Size = HumanArena.Half * 2f;          // 40 m across, inside the walls
    public static float Cell => Size / Res;                     // one voxel, 15.6 cm
    public static float Bottom => -MaxDepth * Cell;             // as deep as it can be dug
    const float BaseY = -2f, HeightRange = 2.5f;                // the heightfield runs from -2 m to +0.5 m

    readonly sbyte[] lv = new sbyte[Res * Res];                 // each column's top, in voxels: 0 the floor, - dug, + raised
    readonly byte[] tint = new byte[Res * Res];                 // dust darkening round craters, 0 to 3
    readonly bool[] locked = new bool[Res * Res];               // can't be dug (under pillars, cover, by the walls)
    readonly MeshFilter[] meshes = new MeshFilter[(Res / Chunk) * (Res / Chunk)];
    readonly bool[] dirty = new bool[(Res / Chunk) * (Res / Chunk)];
    TerrainData data; TerrainCollider col;
    Color floorCol;
    public Color Colour => floorCol;
    float[,] patch = new float[1, 1];

    static Vector3 Origin => new Vector3(-Size / 2f, 0f, -Size / 2f);

    public static VoxelFloor Build(Transform root, Color floorCol, List<(Vector3 pos, Vector3 size)> solid)
    {
        var go = new GameObject("Floor");
        go.transform.SetParent(root, false);
        var f = go.AddComponent<VoxelFloor>();
        f.floorCol = floorCol;
        Main = f;
        // columns that can't be dug: under anything standing on the floor, and a strip along the walls
        for (int z = 0; z < Res; z++)
            for (int x = 0; x < Res; x++)
            {
                Vector3 c = CellCentre(x, z);
                bool near = Mathf.Abs(c.x) > Size / 2f - 0.4f || Mathf.Abs(c.z) > Size / 2f - 0.4f;
                foreach (var (pos, size) in solid)
                    if (Mathf.Abs(c.x - pos.x) < size.x / 2f + 0.25f && Mathf.Abs(c.z - pos.z) < size.z / 2f + 0.25f) { near = true; break; }
                f.locked[z * Res + x] = near;
            }
        // the heightfield things stand on
        f.data = new TerrainData { heightmapResolution = Res + 1 };
        f.data.size = new Vector3(Size, HeightRange, Size);
        var h = new float[Res + 1, Res + 1];
        for (int z = 0; z <= Res; z++) for (int x = 0; x <= Res; x++) h[z, x] = (0f - BaseY) / HeightRange;
        f.data.SetHeights(0, 0, h);
        var cgo = new GameObject("Floor Collider");
        cgo.transform.SetParent(go.transform, false);
        cgo.transform.position = new Vector3(-Size / 2f, BaseY, -Size / 2f);
        f.col = cgo.AddComponent<TerrainCollider>();
        cgo.AddComponent<VoxelFloorHit>();
        f.col.terrainData = f.data;
        // what you see
        var mat = VoxelTerrain.Material;   // (the ground's material, shared: the SRP Batcher draws the patches together)
        for (int i = 0; i < f.meshes.Length; i++)
        {
            var m = new GameObject("Floor patch " + i);
            m.transform.SetParent(go.transform, false);
            var mf = m.AddComponent<MeshFilter>(); mf.sharedMesh = new Mesh { name = "Floor patch" };
            var mr = m.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            f.meshes[i] = mf; f.dirty[i] = true;
        }
        for (int i = 0; i < f.meshes.Length; i++) f.Rebuild(i);
        return f;
    }

    static Vector3 CellCentre(int x, int z) => Origin + new Vector3((x + 0.5f) * Cell, 0f, (z + 0.5f) * Cell);
    float Top(int x, int z) => lv[z * Res + x] * Cell;

    // ------------------------------------------------------------------ digging
    // A crater: radius metres across the bowl, depth metres deep in the middle. Shaped like a real impact in a concrete
    // floor:
    //  - the bowl, about a fifth as deep as it is wide, rounded at the bottom and steep near the edge, with broken
    //    rubble lying in the bottom
    //  - a raised rim of thrown-up floor, uneven all the way round, highest just outside the bowl and sloping away
    //  - a ragged outline, never a perfect circle
    //  - rays of thrown-out debris streaking away in a few directions, broken up as they go
    //  - cracks running out across the floor from the rim, jagged and branching a little
    //  - the floor round it darkened with dust, most near the rim
    // Digging over an old crater deepens it; a new rim partly fills old holes it lands in.
    public void Dig(Vector3 at, float radius, float depth)
    {
        if (radius < Cell * 0.5f || depth < Cell * 0.5f) return;
        float reach = radius * 3f;
        float rim = Mathf.Clamp(depth * 0.35f, Cell, MaxRise * Cell);
        float seed = Mathf.Abs(at.x * 1.37f + at.z * 2.11f) % 100f;
        int x0 = Mathf.Max(0, Mathf.FloorToInt((at.x - reach - Origin.x) / Cell)), x1 = Mathf.Min(Res - 1, Mathf.CeilToInt((at.x + reach - Origin.x) / Cell));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((at.z - reach - Origin.z) / Cell)), z1 = Mathf.Min(Res - 1, Mathf.CeilToInt((at.z + reach - Origin.z) / Cell));
        if (x0 > x1 || z0 > z1) return;
        // the directions the debris rays go
        int rays = 5 + (int)(seed * 7f) % 4;
        float rayTurn = seed * 0.9f;
        bool any = false;
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int i = z * Res + x;
                if (locked[i]) continue;
                Vector3 c = CellCentre(x, z);
                Vector2 off = new Vector2(c.x - at.x, c.z - at.z);
                float ang = Mathf.Atan2(off.y, off.x);
                float wobble = 1f + 0.16f * (Mathf.PerlinNoise(seed + Mathf.Cos(ang) * 1.6f, seed * 0.7f + Mathf.Sin(ang) * 1.6f) - 0.5f) * 2f;
                float d = off.magnitude / (radius * wobble);
                int now = lv[i], want = now;
                float n1 = Mathf.PerlinNoise(c.x * 2.3f + seed, c.z * 2.3f), n2 = Mathf.PerlinNoise(c.x * 6.1f, c.z * 6.1f + seed);
                if (d < 1f)
                {
                    float bowl = depth * (1f - d * d) * (0.9f + 0.2f * n1);
                    int deep = -Mathf.Clamp(Mathf.RoundToInt(bowl / Cell), 0, MaxDepth);
                    if (d < 0.65f && n2 > 0.68f && deep < -1) deep += 1;                       // rubble in the bottom
                    want = Mathf.Min(now, deep);
                    if (d > 0.88f && now >= 0) want = Mathf.Max(want, Mathf.RoundToInt(rim * (d - 0.88f) / 0.12f * 0.6f / Cell));
                }
                else if (d < 3f)
                {
                    // the rim, uneven all round
                    float r = d < 1.9f ? rim * Mathf.Exp(-(d - 1f) * (d - 1f) / 0.09f) * (0.65f + 0.7f * n1) : 0f;
                    // rays of debris: thin streaks heading out, broken up
                    float rayAng = (ang + Mathf.PI + rayTurn) * rays / (Mathf.PI * 2f);
                    float toRay = Mathf.Abs(rayAng - Mathf.Round(rayAng)) * (Mathf.PI * 2f / rays) * d * radius;   // metres from the ray's middle
                    if (d > 1.15f && d < 2.8f && toRay < Mathf.Lerp(0.3f, 0.08f, (d - 1.15f) / 1.65f) * Mathf.Max(1f, radius) && n2 > 0.42f) r = Mathf.Max(r, Cell);
                    // loose bits scattered round
                    if (d > 1.25f && d < 2.2f && n2 > 0.78f) r = Mathf.Max(r, Cell);
                    int up = Mathf.Clamp(Mathf.RoundToInt(r / Cell), 0, MaxRise);
                    if (up > 0) want = now >= 0 ? Mathf.Max(now, up) : Mathf.Min(0, now + up);
                    // dust round it
                    float dust = Mathf.Clamp01(1f - (d - 0.9f) / 1.8f) * (0.6f + 0.6f * n1);
                    byte t = (byte)Mathf.Clamp(Mathf.RoundToInt(dust * 3f), 0, 3);
                    if (t > tint[i]) { tint[i] = t; any = true; }
                }
                if (want == now) continue;
                lv[i] = (sbyte)Mathf.Clamp(want, -MaxDepth, MaxRise); any = true;
            }
        // cracks running out from the rim across the floor
        int cracks = 4 + (int)(seed * 13f) % 4;
        for (int k = 0; k < cracks; k++)
        {
            float ang = k * Mathf.PI * 2f / cracks + (Mathf.PerlinNoise(seed, k * 1.3f) - 0.5f) * 1.2f;
            float len = radius * (1.2f + Mathf.PerlinNoise(k * 2.1f, seed) * 1.6f);
            Vector2 p = new Vector2(at.x, at.z) + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius * 0.95f;
            float heading = ang;
            for (float run = 0f; run < len; run += Cell * 0.8f)
            {
                heading += (Mathf.PerlinNoise(run * 3f + k * 7f, seed) - 0.5f) * 0.5f;
                p += new Vector2(Mathf.Cos(heading), Mathf.Sin(heading)) * Cell * 0.8f;
                int cx = Mathf.FloorToInt((p.x - Origin.x) / Cell), cz = Mathf.FloorToInt((p.y - Origin.z) / Cell);
                if (cx < x0 || cz < z0 || cx > x1 || cz > z1) break;
                int i = cz * Res + cx;
                if (locked[i] || lv[i] < 0) continue;
                int crack = run < len * 0.4f && radius > 1f ? -2 : -1;                  // deeper near the crater
                if (lv[i] > 0) crack = 0;                                                // through the rim: just a gap
                if (crack < lv[i]) { lv[i] = (sbyte)crack; any = true; }
            }
        }
        if (!any) return;
        // the patches touched (and their neighbours, whose side faces can change)
        for (int cz = Mathf.Max(0, (z0 - 1) / Chunk); cz <= Mathf.Min(Res / Chunk - 1, (z1 + 1) / Chunk); cz++)
            for (int cx = Mathf.Max(0, (x0 - 1) / Chunk); cx <= Mathf.Min(Res / Chunk - 1, (x1 + 1) / Chunk); cx++) dirty[cz * (Res / Chunk) + cx] = true;
        Heights(Mathf.Max(0, x0 - 1), Mathf.Max(0, z0 - 1), Mathf.Min(Res - 1, x1 + 1), Mathf.Min(Res - 1, z1 + 1));
    }

    // a footprint: the floor pressed down one step (one cube) in a rough patch, with no rim thrown up round it, and
    // never deeper than that however often it's trodden on (a giant walking about mustn't dig himself into holes)
    public void Dent(Vector3 at, float radius)
    {
        int x0 = Mathf.FloorToInt((at.x - Origin.x) / Cell), z0 = Mathf.FloorToInt((at.z - Origin.z) / Cell);
        int r = Mathf.CeilToInt(radius / Cell);
        bool any = false;
        for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int x = x0 + dx, z = z0 + dz;
                if (x < 0 || z < 0 || x >= Res || z >= Res) continue;
                float d = Mathf.Sqrt(dx * dx + dz * dz) * Cell;
                if (d > radius * (0.8f + 0.35f * Mathf.PerlinNoise(x * 0.7f, z * 0.7f))) continue;
                int i = z * Res + x;
                if (locked[i] || lv[i] < 0) continue;
                lv[i] = -1; any = true;
                dirty[(z / Chunk) * (Res / Chunk) + x / Chunk] = true;
            }
        if (any) Heights(Mathf.Max(0, x0 - r - 1), Mathf.Max(0, z0 - r - 1), Mathf.Min(Res - 1, x0 + r + 1), Mathf.Min(Res - 1, z0 + r + 1));
    }

    // a small knock: just a few cubes taken out round a point (count of them, the one hit hardest goes 2 deep)
    public void Pit(Vector3 at, int count)
    {
        int x0 = Mathf.FloorToInt((at.x - Origin.x) / Cell), z0 = Mathf.FloorToInt((at.z - Origin.z) / Cell);
        int done = 0;
        for (int ring = 0; ring <= 2 && done < count; ring++)
            for (int dz = -ring; dz <= ring && done < count; dz++)
                for (int dx = -ring; dx <= ring && done < count; dx++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != ring) continue;
                    if (ring > 0 && Random.value < 0.4f) continue;           // not a neat square
                    int x = x0 + dx, z = z0 + dz;
                    if (x < 0 || z < 0 || x >= Res || z >= Res) continue;
                    int i = z * Res + x;
                    if (locked[i]) continue;
                    lv[i] = (sbyte)Mathf.Max(-MaxDepth, lv[i] - (ring == 0 && count > 2 ? 2 : 1));
                    done++;
                    dirty[(z / Chunk) * (Res / Chunk) + x / Chunk] = true;
                }
        if (done == 0) return;
        Heights(Mathf.Max(0, x0 - 3), Mathf.Max(0, z0 - 3), Mathf.Min(Res - 1, x0 + 3), Mathf.Min(Res - 1, z0 + 3));
    }

    // how high the floor is at a point (for effects that sit on it)
    public float HeightAt(Vector3 p)
    {
        int x = Mathf.FloorToInt((p.x - Origin.x) / Cell), z = Mathf.FloorToInt((p.z - Origin.z) / Cell);
        if (x < 0 || z < 0 || x >= Res || z >= Res) return 0f;
        return Top(x, z);
    }

    // the heightfield over those columns: each corner sits at the highest of the columns touching it, so nothing
    // sinks into the side of a crater
    void Heights(int x0, int z0, int x1, int z1)
    {
        int w = x1 - x0 + 2, hgt = z1 - z0 + 2;
        if (patch.GetLength(0) != hgt || patch.GetLength(1) != w) patch = new float[hgt, w];
        for (int j = 0; j < hgt; j++)
            for (int i = 0; i < w; i++)
            {
                int cx = x0 + i, cz = z0 + j;
                float top = float.MinValue;
                for (int dz = -1; dz <= 0; dz++) for (int dx = -1; dx <= 0; dx++)
                    {
                        int x = cx + dx, z = cz + dz;
                        if (x < 0 || z < 0 || x >= Res || z >= Res) continue;
                        top = Mathf.Max(top, Top(x, z));
                    }
                if (top == float.MinValue) top = 0f;
                patch[j, i] = Mathf.Clamp01((top - BaseY) / HeightRange);
            }
        data.SetHeights(x0, z0, patch);
    }

    void LateUpdate()
    {
        // a few patches a frame at most
        int done = 0;
        for (int i = 0; i < dirty.Length && done < 4; i++) if (dirty[i]) { Rebuild(i); done++; }
    }

    // ------------------------------------------------------------------ one patch's mesh
    static readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
    static readonly List<Color> C = new List<Color>();
    static readonly List<Vector2> FU = new List<Vector2>();
    static readonly List<int> T = new List<int>();
    static readonly bool[] used = new bool[Chunk * Chunk];

    void Rebuild(int ci)
    {
        dirty[ci] = false;
        int bx = (ci % (Res / Chunk)) * Chunk, bz = (ci / (Res / Chunk)) * Chunk;
        V.Clear(); N.Clear(); C.Clear(); T.Clear();
        System.Array.Clear(used, 0, used.Length);
        // tops: merged into the biggest rectangles of the same depth
        for (int z = 0; z < Chunk; z++)
            for (int x = 0; x < Chunk; x++)
            {
                if (used[z * Chunk + x]) continue;
                sbyte d = lv[(bz + z) * Res + bx + x];
                byte tn = tint[(bz + z) * Res + bx + x];
                int w = 1; while (x + w < Chunk && !used[z * Chunk + x + w] && lv[(bz + z) * Res + bx + x + w] == d && tint[(bz + z) * Res + bx + x + w] == tn) w++;
                int h = 1; bool grow = true;
                while (z + h < Chunk && grow)
                {
                    for (int k = 0; k < w; k++) { int q = (bz + z + h) * Res + bx + x + k; if (used[(z + h) * Chunk + x + k] || lv[q] != d || tint[q] != tn) { grow = false; break; } }
                    if (grow) h++;
                }
                for (int j = 0; j < h; j++) for (int k = 0; k < w; k++) used[(z + j) * Chunk + x + k] = true;
                float y = d * Cell;
                Vector3 a = Origin + new Vector3((bx + x) * Cell, y, (bz + z) * Cell);
                Quad(a, a + new Vector3(0, 0, h * Cell), a + new Vector3(w * Cell, 0, h * Cell), a + new Vector3(w * Cell, 0, 0), Vector3.up, Shade(d, false, tn));
            }
        // sides: wherever a column stands higher than the one next to it
        for (int z = 0; z < Chunk; z++)
            for (int x = 0; x < Chunk; x++)
            {
                int gx = bx + x, gz = bz + z;
                float top = lv[gz * Res + gx] * Cell;
                Side(gx, gz, gx + 1, gz, top, Vector3.right);
                Side(gx, gz, gx - 1, gz, top, Vector3.left);
                Side(gx, gz, gx, gz + 1, top, Vector3.forward);
                Side(gx, gz, gx, gz - 1, top, Vector3.back);
            }
        var m = meshes[ci].sharedMesh;
        m.Clear();
        m.indexFormat = V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        m.SetVertices(V); m.SetNormals(N); m.SetColors(C); m.SetTriangles(T, 0);
        // what it's made of (by its colour, Matter.Guess), for the shader's look: 200 + it says in the world's space
        FU.Clear(); var fu = new Vector2(200f + (float)Matter.Guess(floorCol), 0f);
        for (int i = 0; i < V.Count; i++) FU.Add(fu);
        m.SetUVs(2, FU);
        m.RecalculateBounds();
    }

    void Side(int x, int z, int nx, int nz, float top, Vector3 n)
    {
        if (nx < 0 || nz < 0 || nx >= Res || nz >= Res) return;
        float low = Top(nx, nz);
        if (low >= top - 1e-4f) return;
        Vector3 c = CellCentre(x, z) + n * (Cell * 0.5f);
        Vector3 across = Vector3.Cross(Vector3.up, n) * (Cell * 0.5f);
        Vector3 a = c - across, b = c + across;
        Quad(new Vector3(a.x, low, a.z), new Vector3(a.x, top, a.z), new Vector3(b.x, top, b.z), new Vector3(b.x, low, b.z), n, Shade(lv[z * Res + x], true, tint[z * Res + x]));
    }

    // freshly broken floor: darker the deeper it goes, sides a touch darker still, raised rubble a dusty grey-brown
    Color Shade(int level, bool side, int dust)
    {
        float dk = 1f - dust * 0.07f;
        if (level > 0)
        {
            float u = 0.92f + level * 0.03f - (side ? 0.1f : 0f);
            u *= dk;
            return new Color(floorCol.r * u * 1.02f, floorCol.g * u * 0.97f, floorCol.b * u * 0.9f, floorCol.a);
        }
        float k = (1f + level * 0.055f - (side ? 0.12f : 0f) - (level < 0 ? 0.06f : 0f)) * dk;
        return new Color(floorCol.r * k, floorCol.g * k * 0.98f, floorCol.b * k * 0.95f, floorCol.a);
    }

    static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color col)
    {
        int s = V.Count;
        V.Add(a); V.Add(b); V.Add(c); V.Add(d);
        for (int i = 0; i < 4; i++) { N.Add(n); C.Add(col); }
        // face the way n points
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) >= 0f) { T.Add(s); T.Add(s + 1); T.Add(s + 2); T.Add(s); T.Add(s + 2); T.Add(s + 3); }
        else { T.Add(s); T.Add(s + 2); T.Add(s + 1); T.Add(s); T.Add(s + 3); T.Add(s + 2); }
    }
}

// Anything that slams into the floor (a body, a falling or thrown piece of wall, debris) digs a crater as big as
// the energy that went into it (Impacts: the same physics as walls)
public class VoxelFloorHit : MonoBehaviour
{
    void OnCollisionEnter(Collision c) { if (VoxelFloor.Main != null) Impacts.Ground(c, false); }
}
