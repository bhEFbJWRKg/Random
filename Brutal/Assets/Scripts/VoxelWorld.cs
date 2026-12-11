// Everything in the arena that stands on the floor (the walls, pillars, cover walls and the roof) is made of
// voxels (20 cm cubes) that can be broken. The floor itself is VoxelFloor.
//
// What breaks them:
//  - anything hitting them hard enough (a heavy body, a falling chunk): the harder, the bigger the hole
//  - explosions (test key 2), shockwaves that dig craters near them, Neutron Star's release
//  - bullets chip off a cube
// When a piece is no longer connected to what holds it up (a pillar cut through at the bottom, a slab of roof whose
// walls are gone, a chunk knocked out of a wall), it comes loose and falls as one solid piece, and can break again
// when it lands. Tiny pieces just crumble into a few bits of rubble.
//
// Kept cheap:
//  - each object is cut into 32 x 32 x 32 blocks; each block is one mesh whose flat faces are merged into big
//    rectangles (an untouched wall block is a handful of triangles), rebuilt only when that block is hit
//  - colliders are boxes (never mesh colliders), merged into as few as possible: an untouched block is one box
//  - finding what came loose is one quick search through that object, only after it's been hit
//  - at most 10 loose pieces at once; the oldest crumbles away when there are more
using System.Collections.Generic;
using UnityEngine;

public class VoxelWorld : MonoBehaviour
{
    public const float H = 0.2f;                         // one cube
    public const int Chunk = 32, MaxLoose = 10;
    const int TracedChunk = 64;   // (a traced building's blocks: 8 times fewer to draw and to hold collision boxes)
    int ck = Chunk;               // this object's block size
    public static readonly List<VoxelWorld> All = new List<VoxelWorld>();
    // trees, rocks and buildings casting shadows (the graphics settings, F2): new ones follow this, SetShadows changes
    // the ones there are
    public static bool ObjectShadows = true;
    public static void SetShadows(bool on)
    {
        if (on == ObjectShadows && shadowsSet) return;
        ObjectShadows = on; shadowsSet = true;
        foreach (var v in All) if (v != null) v.CastShadows(on);
    }
    static bool shadowsSet;
    // a tree's leaves swaying in the wind (the shader moves everything above baseY, more the higher it is). It's in the
    // mesh (its second uv: x the height, y 1), not a setting on each renderer, so every tree shares one material and the
    // SRP Batcher draws them together
    float swayY; bool sways;
    public void Sway(float baseY)
    {
        swayY = baseY; sways = true;
        if (chunkMesh == null) return;
        foreach (var mf in chunkMesh)
        {
            if (mf == null || mf.sharedMesh == null) continue;
            int n = mf.sharedMesh.vertexCount;
            U.Clear(); var u = new Vector2(baseY, 1f);
            for (int i = 0; i < n; i++) U.Add(u);
            mf.sharedMesh.SetUVs(1, U);
        }
    }
    void CastShadows(bool on)
    {
        on = on && wantShadows;   // (small things never do)
        shadows = on;
        if (chunkMesh == null) return;
        foreach (var mf in chunkMesh)
            if (mf != null && mf.TryGetComponent<MeshRenderer>(out var r)) r.shadowCastingMode = on ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        if (chunkHidden != null) for (int i = 0; i < chunkHidden.Length; i++) if (chunkHidden[i]) { chunkHidden[i] = false; ShowBlock(i, true); }   // (seen again: the culling decides afresh)
    }
    static readonly List<VoxelWorld> loose = new List<VoxelWorld>();

    public enum Anchor { Bottom, Edges, None }
    int nx, ny, nz;
    byte[] cell;                                         // 0 empty, otherwise solid (1.. picks its colour from the palette)
    byte leafFrom;                                       // values from this up are leaves (0: none)
    bool Leaf(int v) => leafFrom != 0 && v >= leafFrom;
    byte glassV;                                         // this value is glass: see-through, drawn in its own pass (0: none)
    float glassInset;                                    // how far in from each side of its cube a pane's faces are (thinner glass)
    int solidCount = -1;                                 // how many cubes it has (kept up to date: counting a tower's every hit was slow)
    bool IsGlass(int v) => glassV != 0 && v == glassV;
    // glass: its own see-through material (Human/Glass), the second material on every block of an object with glass
    static Material glassMat;
    public static Material GlassMaterial
    {
        get
        {
            if (glassMat == null) { var sh = Shader.Find("Human/Glass"); if (sh != null) glassMat = new Material(sh) { name = "Glass" }; }
            return glassMat;
        }
    }
    // traced (Teardown's way, for the city's buildings): no meshes of faces, each block's cubes a 3D texture on the
    // graphics card, drawn as a box that VoxelTrace.shader follows each pixel's ray through. Made at once, and a hole
    // only copies its block again. (Without the shaders, or 3D textures, buildings are meshed as before.)
    static Material traceMat, traceInMat, traceGlassMat;
    static bool TraceReady()
    {
        if (traceMat == null)
        {
            var sh = Shader.Find("Human/VoxelTrace");
            if (sh == null || !sh.isSupported || !SystemInfo.supports3DTextures) return false;
            traceMat = new Material(sh) { name = "Traced" };
            traceInMat = new Material(sh) { name = "Traced (camera inside)" };
            traceInMat.EnableKeyword("VOX_INSIDE");
            traceInMat.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Front);
        }
        if (traceGlassMat == null) { var g = Shader.Find("Human/VoxelTraceGlass"); if (g != null && g.isSupported) traceGlassMat = new Material(g) { name = "Traced glass" }; }
        return true;
    }
    bool traced; Texture3D[] chunkTex; Texture2D palTex; MeshRenderer[] chunkMR; int[] chunkBox; bool[] chunkEmpty;
    bool[] chunkHidden; float[] chunkTested;   // (hidden behind solid walls from where the camera is: not drawn, see Cull)
    public static readonly List<VoxelWorld> Traced = new List<VoxelWorld>();
    static MaterialPropertyBlock traceProps;
    HashSet<int> scar;                                   // where a cube was knocked out (the faces round it show broken; a set, not a flag for every cube of a tower)
    Color colour; Color[] palette;                       // one colour, or a colour per cube value (trees, rocks)
    // a city building's cubes in two layers (CityConstruction): the finish on its untouched faces (palette, finishM:
    // paint, stucco, drywall, tile) and the core that damage opens (coreCol, matter: block, grout and rebar, studs and
    // insulation). The core is what it physically is (weight, strength, bullets, dust); null: the same as the finish
    Color[] coreCol; Matter.M[] finishM;
    // what each cube value is made of (Matter): how hard it is to break, how heavy, what a bullet does in it
    public Matter.M[] matter;
    float maxDig = 1f;                                   // (the most any of its materials gives way: how far a blast can reach in it)
    public Matter.M MatterOf(int v) => matter[v];
    // the material of the cube at a point (world), None if there's no cube of it there
    public Matter.M MatterAtWorld(Vector3 at)
    {
        Vector3 p = transform.InverseTransformPoint(at) / H;
        int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
        return Solid(x, y, z) ? matter[cell[Index(x, y, z)]] : Matter.M.None;
    }
    Anchor anchor;
    bool shadows, wantShadows = true;
    // with colliders. Out in the open world only the ones close to you are: further off they're only drawn (bullets and
    // thrown things pass through out there), and get their colliders as you come near.
    bool solid = true;
    public void SetSolid(bool on)
    {
        if (on == solid || rb != null) return;
        solid = on;
        if (chunkBoxes == null) return;
        if (!on) { foreach (var list in chunkBoxes) if (list != null) foreach (var b in list) if (b != null) b.enabled = false; return; }
        for (int ci = 0; ci < chunkBoxes.Length; ci++)
        {
            if (chunkT[ci] == null) continue;
            int bx = (ci % cx) * ck, by = ((ci / cx) % cy) * ck, bz = (ci / (cx * cy)) * ck;
            Boxes(ci, bx, by, bz, Mathf.Min(ck, nx - bx), Mathf.Min(ck, ny - by), Mathf.Min(ck, nz - bz));
        }
    }
    Rigidbody rb;
    Transform[] chunkT; MeshFilter[] chunkMesh; List<BoxCollider>[] chunkBoxes; bool[] chunkDirty;
    int cx, cy, cz;

    public bool Loose => rb != null;
    public Rigidbody Body => rb;
    int Index(int x, int y, int z) => (z * ny + y) * nx + x;

    // ------------------------------------------------------------------ what you can't see isn't drawn
    // Each traced block in view is checked now and then: rays from the camera to points of its box (its corners and
    // middle). If every one of them is stopped by solid cubes first (this building's or another's; glass and leaves
    // don't stop them: you see through those), the block can't be seen and isn't drawn. It still casts its shadow
    // (no shadows popping), and its colliders are untouched. A block not checked lately counts as seen: better to
    // draw something extra than to miss something. A time budget each frame; nearer blocks are checked more often.
    static int cullWorld, cullBlock;
    static readonly System.Diagnostics.Stopwatch cullClock = new System.Diagnostics.Stopwatch();
    static readonly Plane[] planes = new Plane[6];
    static readonly Vector3[] samples = new Vector3[9];
    public static int HiddenBlocks;
    public static void Cull(Camera cam, float budgetMs)
    {
        if (Traced.Count == 0) return;
        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        Vector3 eye = cam.transform.position;
        float now = Time.unscaledTime;
        cullClock.Restart();
        int visited = 0, total = 0;
        foreach (var v in Traced) if (v != null) total += v.chunkMR.Length;
        // round robin from where it got to last frame
        while (visited < total && cullClock.Elapsed.TotalMilliseconds < budgetMs)
        {
            if (cullWorld >= Traced.Count) cullWorld = 0;
            var v = Traced[cullWorld];
            if (v == null || cullBlock >= v.chunkMR.Length) { cullWorld++; cullBlock = 0; continue; }
            int ci = cullBlock++; visited++;
            var mr = v.chunkMR[ci];
            if (mr == null || v.chunkEmpty[ci]) continue;
            var b = mr.bounds;
            if (!GeometryUtility.TestPlanesAABB(planes, b)) continue;   // (out of view: Unity skips it anyway)
            float dist = Vector3.Distance(eye, b.ClosestPoint(eye));
            if (now - v.chunkTested[ci] < Mathf.Lerp(0.1f, 0.6f, dist / 150f)) continue;   // (checked lately enough)
            v.chunkTested[ci] = now;
            bool hide = dist > 1f && !v.Seen(ci, b, eye);
            if (hide != v.chunkHidden[ci]) { v.chunkHidden[ci] = hide; v.ShowBlock(ci, !hide); HiddenBlocks += hide ? 1 : -1; }
        }
        // blocks not checked lately are shown again (the camera may have moved a long way since)
        foreach (var v in Traced)
            if (v != null)
                for (int ci = 0; ci < v.chunkHidden.Length; ci++)
                    if (v.chunkHidden[ci] && now - v.chunkTested[ci] > 1f) { v.chunkHidden[ci] = false; v.ShowBlock(ci, true); HiddenBlocks--; }
    }

    void ShowBlock(int ci, bool show)
    {
        var mr = chunkMR[ci]; if (mr == null) return;
        if (shadows) { mr.shadowCastingMode = show ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly; mr.forceRenderingOff = false; }
        else mr.forceRenderingOff = !show;
    }

    // can any of the block's corners or its middle be seen from the eye?
    bool Seen(int ci, Bounds b, Vector3 eye)
    {
        Vector3 c = b.center, e = b.extents * 0.92f;
        samples[0] = c;
        for (int k = 0; k < 8; k++) samples[k + 1] = c + new Vector3((k & 1) == 0 ? -e.x : e.x, (k & 2) == 0 ? -e.y : e.y, (k & 4) == 0 ? -e.z : e.z);
        var ray = new Ray();
        for (int s = 0; s < samples.Length; s++)
        {
            Vector3 d = samples[s] - eye; float len = d.magnitude;
            if (len < 1e-3f) return true;
            d /= len;
            // only up to where the ray goes into this block's box (what's inside the block is what we'd be seeing)
            ray.origin = eye; ray.direction = d;
            if (!b.IntersectRay(ray, out float into)) into = len;
            into = Mathf.Max(0f, into - H);
            if (into <= 0f) return true;   // (the eye's in or at the box)
            if (!Blocked(eye, d, into)) return true;
        }
        return false;
    }

    // is anything solid you can't see through (not glass, not leaves) along this stretch, in any traced building?
    static bool Blocked(Vector3 origin, Vector3 dir, float dist)
    {
        var area = new Bounds(origin, Vector3.zero); area.Encapsulate(origin + dir * dist);
        foreach (var v in Traced)
        {
            if (v == null || !v.TracedBounds.Intersects(area)) continue;
            if (v.Opaque(origin, dir, dist)) return true;
        }
        return false;
    }
    Bounds tracedBounds; bool tracedBoundsSet;
    Bounds TracedBounds { get { if (!tracedBoundsSet) { tracedBounds = WorldBounds(); tracedBoundsSet = true; } return tracedBounds; } }

    // the first cube along the ray that you can't see through, within dist
    bool Opaque(Vector3 origin, Vector3 dir, float dist)
    {
        Vector3 ro = transform.InverseTransformPoint(origin) / H, rd = transform.InverseTransformDirection(dir).normalized;
        if (rd.x == 0f) rd.x = 1e-7f; if (rd.y == 0f) rd.y = 1e-7f; if (rd.z == 0f) rd.z = 1e-7f;
        Vector3 inv = new Vector3(1f / rd.x, 1f / rd.y, 1f / rd.z);
        float tx0 = -ro.x * inv.x, tx1 = (nx - ro.x) * inv.x, ty0 = -ro.y * inv.y, ty1 = (ny - ro.y) * inv.y, tz0 = -ro.z * inv.z, tz1 = (nz - ro.z) * inv.z;
        float tIn = Mathf.Max(Mathf.Max(Mathf.Min(tx0, tx1), Mathf.Min(ty0, ty1)), Mathf.Min(tz0, tz1));
        float tOut = Mathf.Min(Mathf.Min(Mathf.Max(tx0, tx1), Mathf.Max(ty0, ty1)), Mathf.Max(tz0, tz1));
        float end = Mathf.Min(tOut, dist / H);
        if (tIn > tOut || tOut < 0f || tIn > end) return false;
        float t = Mathf.Max(tIn, 0f);
        Vector3 p = ro + rd * (t + 1e-4f);
        int x = Mathf.Clamp(Mathf.FloorToInt(p.x), 0, nx - 1), y = Mathf.Clamp(Mathf.FloorToInt(p.y), 0, ny - 1), z = Mathf.Clamp(Mathf.FloorToInt(p.z), 0, nz - 1);
        int sx = rd.x > 0 ? 1 : -1, sy = rd.y > 0 ? 1 : -1, sz = rd.z > 0 ? 1 : -1;
        float mx = (x + (sx > 0 ? 1 : 0) - ro.x) * inv.x, my = (y + (sy > 0 ? 1 : 0) - ro.y) * inv.y, mz = (z + (sz > 0 ? 1 : 0) - ro.z) * inv.z;
        float ddx = Mathf.Abs(inv.x), ddy = Mathf.Abs(inv.y), ddz = Mathf.Abs(inv.z);
        float see = GlassNear / H; see *= see;   // (glass is a wall further off than GlassNear: it's drawn solid there)
        for (int k = 0; k < 100000; k++)
        {
            byte c = cell[Index(x, y, z)];
            if (c != 0 && !Leaf(c))
            {
                if (c != glassV) return true;
                float gx = x + 0.5f - ro.x, gy = y + 0.5f - ro.y, gz = z + 0.5f - ro.z;
                if (gx * gx + gy * gy + gz * gz >= see) return true;
            }
            if (mx < my && mx < mz) { t = mx; mx += ddx; x += sx; if (x < 0 || x >= nx) return false; }
            else if (my < mz) { t = my; my += ddy; y += sy; if (y < 0 || y >= ny) return false; }
            else { t = mz; mz += ddz; z += sz; if (z < 0 || z >= nz) return false; }
            if (t > end) return false;
        }
        return false;
    }

    // ------------------------------------------------------------------ collision bubbles
    // A traced building (the city's) has no colliders of its own. Its collision boxes are kept as numbers, per block,
    // and CollisionBubbles puts real colliders on just the boxes round things that move (bodies, debris, thrown
    // pieces) and where rays are about to look. Colliders no longer wanted go back to a pool after a short while.
    // Off (Bubbles false, before a building is made): every box gets a collider, as before build 166.
    public static bool Bubbles = true;
    bool bubbly;
    int[][] blockBoxes;        // per block: x, y, z, w, h, d for each box (cubes, in the block)
    int[][] boxCol;            // per block, per box: which of the block's colliders is on it (-1 none)
    int[][] boxStamp;          // per block, per box: the physics step it was last wanted
    int[][] cellStart, cellItems;   // per block: which boxes touch each 8-cube cell of it (to find boxes near a point fast)
    Stack<int>[] freeCols;     // per block: colliders not in use
    readonly List<long> active = new List<long>();   // (block << 20 | box) of every collider in use
    const int Cell = 8;

    void StartBubbly(int n)
    {
        bubbly = true;
        blockBoxes = new int[n][]; boxCol = new int[n][]; boxStamp = new int[n][]; cellStart = new int[n][]; cellItems = new int[n][];
        freeCols = new Stack<int>[n];
        Register();
    }

    // a block's boxes worked out (or taken from the worker's plan): what was placed from the old ones goes
    int PlanBlock(int ci, int bx, int by, int bz, int ex, int ey, int ez)
    {
        bool had = false;
        if (boxCol[ci] != null) foreach (int k in boxCol[ci]) if (k >= 0) { had = true; break; }
        int[] bs;
        if (preBoxes != null && preBoxes[ci] != null) { bs = preBoxes[ci]; preBoxes[ci] = null; }
        else
        {
            if (open.Length < ex * ey * ez) open = new bool[ex * ey * ez];
            found.Clear();
            FindBoxes(cell, nx, ny, leafFrom, bx, by, bz, ex, ey, ez, open, found);
            bs = found.ToArray();
        }
        SetBlockBoxes(ci, bs);
        if (had) CollisionBubbles.Again(this);   // (after a hit: what's round things now gets its colliders straight back)
        return bs.Length / 6;
    }

    void SetBlockBoxes(int ci, int[] bs)
    {
        DropBlock(ci);
        int nb = bs.Length / 6;
        blockBoxes[ci] = bs; boxCol[ci] = new int[nb]; boxStamp[ci] = new int[nb];
        for (int q = 0; q < nb; q++) boxCol[ci][q] = -1;
        cellStart[ci] = null; cellItems[ci] = null;   // (the lookup is made the first time something comes near: most blocks never need it)
    }

    // which boxes touch each 8-cube cell of a block
    void BuildCells(int ci)
    {
        var bs = blockBoxes[ci]; int nb = bs.Length / 6;
        int g = (ck + Cell - 1) / Cell, ng = g * g * g;
        var count = new int[ng + 1];
        for (int pass = 0; pass < 2; pass++)
        {
            int[] items = pass == 1 ? new int[count[ng]] : null;
            var fill = pass == 1 ? (int[])count.Clone() : null;
            for (int q = 0; q < nb; q++)
            {
                int j = q * 6;
                int gx0 = bs[j] / Cell, gy0 = bs[j + 1] / Cell, gz0 = bs[j + 2] / Cell;
                int gx1 = (bs[j] + bs[j + 3] - 1) / Cell, gy1 = (bs[j + 1] + bs[j + 4] - 1) / Cell, gz1 = (bs[j + 2] + bs[j + 5] - 1) / Cell;
                for (int z = gz0; z <= gz1; z++) for (int y = gy0; y <= gy1; y++) for (int x = gx0; x <= gx1; x++)
                {
                    int c = (z * g + y) * g + x;
                    if (pass == 0) count[c + 1]++; else items[fill[c]++] = q;
                }
            }
            if (pass == 0) for (int c = 0; c < ng; c++) count[c + 1] += count[c];
            else { cellStart[ci] = count; cellItems[ci] = items; }
        }
    }

    // a block's colliders all back in the pool (its boxes changed)
    void DropBlock(int ci)
    {
        if (boxCol[ci] == null) return;
        var cols = chunkBoxes[ci];
        for (int q = 0; q < boxCol[ci].Length; q++)
        {
            int k = boxCol[ci][q];
            if (k < 0) continue;
            cols[k].enabled = false;
            (freeCols[ci] ??= new Stack<int>()).Push(k);
            boxCol[ci][q] = -1;
        }
    }

    // colliders on every box of this building inside `area` (world), wanted at physics step `stamp`
    public void Want(Bounds area, int stamp)
    {
        Vector3 a = (area.min - transform.position) / H, b = (area.max - transform.position) / H;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(a.x)), y0 = Mathf.Max(0, Mathf.FloorToInt(a.y)), z0 = Mathf.Max(0, Mathf.FloorToInt(a.z));
        int x1 = Mathf.Min(nx, Mathf.CeilToInt(b.x)), y1 = Mathf.Min(ny, Mathf.CeilToInt(b.y)), z1 = Mathf.Min(nz, Mathf.CeilToInt(b.z));
        if (x0 >= x1 || y0 >= y1 || z0 >= z1) return;
        for (int cz_ = z0 / ck; cz_ <= (z1 - 1) / ck; cz_++)
            for (int cy_ = y0 / ck; cy_ <= (y1 - 1) / ck; cy_++)
                for (int cx_ = x0 / ck; cx_ <= (x1 - 1) / ck; cx_++)
                {
                    int ci = (cz_ * cy + cy_) * cx + cx_;
                    if (blockBoxes[ci] == null && !AdoptBlock(ci)) continue;
                    if (cellStart[ci] == null) BuildCells(ci);
                    int ox = cx_ * ck, oy = cy_ * ck, oz = cz_ * ck;
                    // the area in this block's cubes
                    int lx0 = Mathf.Max(0, x0 - ox), ly0 = Mathf.Max(0, y0 - oy), lz0 = Mathf.Max(0, z0 - oz);
                    int lx1 = Mathf.Min(ck, x1 - ox), ly1 = Mathf.Min(ck, y1 - oy), lz1 = Mathf.Min(ck, z1 - oz);
                    int g = (ck + Cell - 1) / Cell;
                    var bs = blockBoxes[ci]; var st = cellStart[ci]; var it = cellItems[ci];
                    for (int gz = lz0 / Cell; gz <= (lz1 - 1) / Cell; gz++)
                        for (int gy = ly0 / Cell; gy <= (ly1 - 1) / Cell; gy++)
                            for (int gx = lx0 / Cell; gx <= (lx1 - 1) / Cell; gx++)
                            {
                                int c = (gz * g + gy) * g + gx;
                                for (int e = st[c]; e < st[c + 1]; e++)
                                {
                                    int q = it[e];
                                    if (boxStamp[ci][q] == stamp) continue;   // (already this step)
                                    int j = q * 6;
                                    if (bs[j] >= lx1 || bs[j] + bs[j + 3] <= lx0 || bs[j + 1] >= ly1 || bs[j + 1] + bs[j + 4] <= ly0 || bs[j + 2] >= lz1 || bs[j + 2] + bs[j + 5] <= lz0) continue;
                                    boxStamp[ci][q] = stamp;
                                    if (boxCol[ci][q] < 0) Place(ci, q);
                                }
                            }
                }
    }

    // a block not made yet (still being drawn in): its boxes from the worker's plan, or worked out now
    bool AdoptBlock(int ci)
    {
        if (preBoxes != null && preBoxes[ci] != null) { SetBlockBoxes(ci, preBoxes[ci]); preBoxes[ci] = null; return true; }
        int bx = (ci % cx) * ck, by = ((ci / cx) % cy) * ck, bz = (ci / (cx * cy)) * ck;
        PlanBlock(ci, bx, by, bz, Mathf.Min(ck, nx - bx), Mathf.Min(ck, ny - by), Mathf.Min(ck, nz - bz));
        return true;
    }

    void Place(int ci, int q)
    {
        EnsureChunk(ci);
        var cols = chunkBoxes[ci];
        int k;
        if (freeCols[ci] != null && freeCols[ci].Count > 0) k = freeCols[ci].Pop();
        else { cols.Add(chunkT[ci].gameObject.AddComponent<BoxCollider>()); k = cols.Count - 1; }
        var bs = blockBoxes[ci]; int j = q * 6;
        var box = cols[k];
        box.center = new Vector3(bs[j] + bs[j + 3] * 0.5f, bs[j + 1] + bs[j + 4] * 0.5f, bs[j + 2] + bs[j + 5] * 0.5f) * H;
        box.size = new Vector3(bs[j + 3], bs[j + 4], bs[j + 5]) * H;
        box.enabled = true;
        boxCol[ci][q] = k;
        active.Add(((long)ci << 20) | (long)q);
    }

    // colliders not wanted for `linger` steps go back to the pool
    public void Release(int stamp, int linger)
    {
        for (int i = active.Count - 1; i >= 0; i--)
        {
            long e = active[i]; int ci = (int)(e >> 20), q = (int)(e & 0xFFFFF);
            bool gone = boxCol[ci] == null || q >= boxCol[ci].Length || boxCol[ci][q] < 0;
            if (!gone && stamp - boxStamp[ci][q] <= linger) continue;
            if (!gone)
            {
                int k = boxCol[ci][q];
                chunkBoxes[ci][k].enabled = false;
                (freeCols[ci] ??= new Stack<int>()).Push(k);
                boxCol[ci][q] = -1;
            }
            active[i] = active[active.Count - 1]; active.RemoveAt(active.Count - 1);
        }
    }
    public int ActiveColliders => active.Count;

    // is there a solid cube (that collides) at this point? and the nearest free spot a short way off
    public bool SolidAtWorld(Vector3 at)
    {
        Vector3 p = transform.InverseTransformPoint(at) / H;
        int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
        if (!Solid(x, y, z)) return false;
        return !Leaf(cell[Index(x, y, z)]);
    }
    public bool FreeNear(Vector3 at, int reach, out Vector3 free)
    {
        free = at;
        Vector3 p = transform.InverseTransformPoint(at) / H;
        int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
        // up first (out onto the floor above), then sideways, then down
        int[] dx = { 0, 1, -1, 0, 0, 0 }, dy = { 1, 0, 0, 0, 0, -1 }, dz = { 0, 0, 0, 1, -1, 0 };
        for (int r = 1; r <= reach; r++)
            for (int d = 0; d < 6; d++)
            {
                int qx = x + dx[d] * r, qy = y + dy[d] * r, qz = z + dz[d] * r;
                if (Solid(qx, qy, qz) && !Leaf(cell[Index(qx, qy, qz)])) continue;
                free = transform.TransformPoint((new Vector3(qx, qy, qz) + Vector3.one * 0.5f) * H);
                return true;
            }
        return false;
    }

    // where ray enters solid cubes (up to `max` times: through a wall into the next), for rays about to be cast
    public int Entries(Vector3 origin, Vector3 dir, float maxDist, Vector3[] into, int max)
    {
        Vector3 ro = transform.InverseTransformPoint(origin) / H, rd = transform.InverseTransformDirection(dir).normalized;
        if (rd.x == 0f) rd.x = 1e-7f; if (rd.y == 0f) rd.y = 1e-7f; if (rd.z == 0f) rd.z = 1e-7f;
        Vector3 inv = new Vector3(1f / rd.x, 1f / rd.y, 1f / rd.z);
        float tx0 = -ro.x * inv.x, tx1 = (nx - ro.x) * inv.x, ty0 = -ro.y * inv.y, ty1 = (ny - ro.y) * inv.y, tz0 = -ro.z * inv.z, tz1 = (nz - ro.z) * inv.z;
        float tIn = Mathf.Max(Mathf.Max(Mathf.Min(tx0, tx1), Mathf.Min(ty0, ty1)), Mathf.Min(tz0, tz1));
        float tOut = Mathf.Min(Mathf.Min(Mathf.Max(tx0, tx1), Mathf.Max(ty0, ty1)), Mathf.Max(tz0, tz1));
        float end = Mathf.Min(tOut, maxDist / H);
        if (tIn > tOut || tOut < 0f || tIn > end) return 0;
        float t = Mathf.Max(tIn, 0f);
        Vector3 p = ro + rd * (t + 1e-4f);
        int x = Mathf.Clamp(Mathf.FloorToInt(p.x), 0, nx - 1), y = Mathf.Clamp(Mathf.FloorToInt(p.y), 0, ny - 1), z = Mathf.Clamp(Mathf.FloorToInt(p.z), 0, nz - 1);
        int sx = rd.x > 0 ? 1 : -1, sy = rd.y > 0 ? 1 : -1, sz = rd.z > 0 ? 1 : -1;
        float mx = (x + (sx > 0 ? 1 : 0) - ro.x) * inv.x, my = (y + (sy > 0 ? 1 : 0) - ro.y) * inv.y, mz = (z + (sz > 0 ? 1 : 0) - ro.z) * inv.z;
        float ddx = Mathf.Abs(inv.x), ddy = Mathf.Abs(inv.y), ddz = Mathf.Abs(inv.z);
        int n = 0; bool was = false;
        for (int k = 0; k < 200000; k++)
        {
            byte v = cell[Index(x, y, z)];
            bool solidHere = v != 0 && !Leaf(v);
            if (solidHere && !was) { into[n++] = transform.TransformPoint((ro + rd * t) * H); if (n >= max) return n; }
            was = solidHere;
            if (mx < my && mx < mz) { t = mx; mx += ddx; x += sx; if (x < 0 || x >= nx) break; }
            else if (my < mz) { t = my; my += ddy; y += sy; if (y < 0 || y >= ny) break; }
            else { t = mz; mz += ddz; z += sz; if (z < 0 || z >= nz) break; }
            if (t > end) break;
        }
        return n;
    }

    // ---- the buildings by where they are (a grid of 32 m squares), so a point or a ray only checks those nearby
    const float GridM = 32f;
    static readonly Dictionary<long, List<VoxelWorld>> grid = new Dictionary<long, List<VoxelWorld>>();
    public static readonly List<VoxelWorld> Bubbly = new List<VoxelWorld>();
    static long Key(int gx, int gz) => ((long)gx << 32) ^ (uint)gz;
    void GridRange(out int gx0, out int gz0, out int gx1, out int gz1)
    {
        var b = placed;
        gx0 = Mathf.FloorToInt(b.min.x / GridM); gz0 = Mathf.FloorToInt(b.min.z / GridM); gx1 = Mathf.FloorToInt(b.max.x / GridM); gz1 = Mathf.FloorToInt(b.max.z / GridM);
    }
    Bounds placed;   // (a building doesn't move: its box in the world, worked out once)
    void Register()
    {
        placed = WorldBounds();
        Bubbly.Add(this);
        GridRange(out int gx0, out int gz0, out int gx1, out int gz1);
        for (int gz = gz0; gz <= gz1; gz++) for (int gx = gx0; gx <= gx1; gx++)
        {
            if (!grid.TryGetValue(Key(gx, gz), out var l)) grid[Key(gx, gz)] = l = new List<VoxelWorld>();
            l.Add(this);
        }
        CollisionBubbles.Ensure();
    }
    void Unregister()
    {
        Bubbly.Remove(this);
        foreach (var l in grid.Values) l.Remove(this);
    }
    // the bubbly buildings whose grid squares an area (world) touches, into `into` (no repeats)
    public static void Near(Bounds area, List<VoxelWorld> into)
    {
        into.Clear();
        int gx0 = Mathf.FloorToInt(area.min.x / GridM), gz0 = Mathf.FloorToInt(area.min.z / GridM), gx1 = Mathf.FloorToInt(area.max.x / GridM), gz1 = Mathf.FloorToInt(area.max.z / GridM);
        if ((gx1 - gx0 + 1) * (gz1 - gz0 + 1) > 64) { foreach (var v in Bubbly) if (v != null && v.placed.Intersects(area)) into.Add(v); return; }   // (a long ray: just check them all)
        for (int gz = gz0; gz <= gz1; gz++) for (int gx = gx0; gx <= gx1; gx++)
            if (grid.TryGetValue(Key(gx, gz), out var l))
                foreach (var v in l) if (v != null && !into.Contains(v) && v.placed.Intersects(area)) into.Add(v);
    }
    public static void ClearGrid() { grid.Clear(); Bubbly.Clear(); }

    // ------------------------------------------------------------------ rays against the cubes themselves
    // (collision bubbles plan, step 1: the city's buildings answer rays from their cubes, without colliders. Not used
    // by anything yet: World.Raycast is what the rest of the game will call.)
    public struct RayHit { public VoxelWorld world; public Vector3 point, normal; public float distance; public int index; public byte value; }

    // the nearest solid cube (leaves don't count, like collision) along a ray in this object's cubes. Objects are
    // turned (debris) or not (buildings): the ray is taken into the object's own space either way.
    public bool Raycast(Vector3 origin, Vector3 dir, float maxDist, out RayHit hit)
    {
        hit = default;
        Vector3 ro = transform.InverseTransformPoint(origin) / H, rd = transform.InverseTransformDirection(dir).normalized;
        if (rd.x == 0f) rd.x = 1e-7f; if (rd.y == 0f) rd.y = 1e-7f; if (rd.z == 0f) rd.z = 1e-7f;
        Vector3 inv = new Vector3(1f / rd.x, 1f / rd.y, 1f / rd.z);
        // the box of the object
        float tx0 = (0f - ro.x) * inv.x, tx1 = (nx - ro.x) * inv.x, ty0 = (0f - ro.y) * inv.y, ty1 = (ny - ro.y) * inv.y, tz0 = (0f - ro.z) * inv.z, tz1 = (nz - ro.z) * inv.z;
        float tIn = Mathf.Max(Mathf.Max(Mathf.Min(tx0, tx1), Mathf.Min(ty0, ty1)), Mathf.Min(tz0, tz1));
        float tOut = Mathf.Min(Mathf.Min(Mathf.Max(tx0, tx1), Mathf.Max(ty0, ty1)), Mathf.Max(tz0, tz1));
        float tMaxAll = maxDist / H;
        if (tIn > tOut || tOut < 0f || tIn > tMaxAll) return false;
        int axis = Mathf.Min(tx0, tx1) >= Mathf.Min(ty0, ty1) && Mathf.Min(tx0, tx1) >= Mathf.Min(tz0, tz1) ? 0 : Mathf.Min(ty0, ty1) >= Mathf.Min(tz0, tz1) ? 1 : 2;
        if (tIn < 0f) axis = -1;
        float t = Mathf.Max(tIn, 0f);
        Vector3 p = ro + rd * (t + 1e-4f);
        int cx_ = Mathf.Clamp(Mathf.FloorToInt(p.x), 0, nx - 1), cy_ = Mathf.Clamp(Mathf.FloorToInt(p.y), 0, ny - 1), cz_ = Mathf.Clamp(Mathf.FloorToInt(p.z), 0, nz - 1);
        int sx = rd.x > 0 ? 1 : -1, sy = rd.y > 0 ? 1 : -1, sz = rd.z > 0 ? 1 : -1;
        float mx = (cx_ + (sx > 0 ? 1 : 0) - ro.x) * inv.x, my = (cy_ + (sy > 0 ? 1 : 0) - ro.y) * inv.y, mz = (cz_ + (sz > 0 ? 1 : 0) - ro.z) * inv.z;
        float dx = Mathf.Abs(inv.x), dy = Mathf.Abs(inv.y), dz = Mathf.Abs(inv.z);
        float end = Mathf.Min(tOut, tMaxAll);
        for (int k = 0; k < 100000; k++)
        {
            int i = Index(cx_, cy_, cz_);
            byte v = cell[i];
            if (v != 0 && !Leaf(v))
            {
                Vector3 nl = axis == 0 ? new Vector3(-sx, 0, 0) : axis == 1 ? new Vector3(0, -sy, 0) : axis == 2 ? new Vector3(0, 0, -sz) : -rd;
                hit = new RayHit { world = this, point = transform.TransformPoint((ro + rd * t) * H), normal = transform.TransformDirection(nl).normalized, distance = t * H, index = i, value = v };
                return true;
            }
            if (mx < my && mx < mz) { axis = 0; t = mx; mx += dx; cx_ += sx; if (cx_ < 0 || cx_ >= nx) return false; }
            else if (my < mz) { axis = 1; t = my; my += dy; cy_ += sy; if (cy_ < 0 || cy_ >= ny) return false; }
            else { axis = 2; t = mz; mz += dz; cz_ += sz; if (cz_ < 0 || cz_ >= nz) return false; }
            if (t > end) return false;
        }
        return false;
    }

    // the nearest cube hit among all breakable objects (only those whose box the ray passes near: a quick bounds test first)
    public static bool RaycastAll(Vector3 origin, Vector3 dir, float maxDist, out RayHit best)
    {
        best = default; bool any = false; float bd = maxDist;
        var ray = new Ray(origin, dir);
        foreach (var v in All)
        {
            if (v == null) continue;
            var b = v.WorldBounds();
            if (!b.IntersectRay(ray, out float d) || d > bd) continue;
            if (v.Raycast(origin, dir, bd, out RayHit h) && h.distance < bd) { best = h; bd = h.distance; any = true; }
        }
        return any;
    }
    // the object's box in the world (its eight corners, turned)
    public Bounds WorldBounds()
    {
        var b = new Bounds(transform.TransformPoint(new Vector3(nx, ny, nz) * (H * 0.5f)), Vector3.zero);
        for (int k = 0; k < 8; k++) b.Encapsulate(transform.TransformPoint(new Vector3((k & 1) * nx, ((k >> 1) & 1) * ny, ((k >> 2) & 1) * nz) * H));
        return b;
    }
    bool Solid(int x, int y, int z) => x >= 0 && y >= 0 && z >= 0 && x < nx && y < ny && z < nz && cell[Index(x, y, z)] != 0;

    // ------------------------------------------------------------------ making
    // a solid box of cubes, its corner at min (world), size in metres (rounded to whole cubes)
    public static VoxelWorld Box(Transform parent, string name, Vector3 centre, Vector3 size, Color colour, Anchor anchor, bool shadows = true)
    {
        int x = Mathf.Max(1, Mathf.RoundToInt(size.x / H)), y = Mathf.Max(1, Mathf.RoundToInt(size.y / H)), z = Mathf.Max(1, Mathf.RoundToInt(size.z / H));
        var cells = new byte[x * y * z];
        for (int i = 0; i < cells.Length; i++) cells[i] = 1;
        Vector3 min = centre - new Vector3(x, y, z) * (H * 0.5f);
        return Make(parent, name, min, Quaternion.identity, x, y, z, cells, colour, anchor, shadows, false, matter: Matter.AllConcrete);   // (the arena's walls, pillars and cover: cast concrete)
    }

    // any shape: cells x by y by z (0 empty, 1.. solid in palette[value - 1]), its corner at min (world)
    // leafFrom: cube values from this one up are leaves (0: none): nothing collides with them, and they're drawn like
    // leaves (see-through in little square holes, the leaves inside showing through)
    // matter: what each cube value is made of (null: plants and rocks by their name, anything else by its colours)
    public static VoxelWorld Shape(Transform parent, string name, Vector3 min, int x, int y, int z, byte[] cells, Color[] palette, Anchor anchor, bool shadows = true, byte leafFrom = 0, bool solid = true, Matter.M[] matter = null)
    {
        matter ??= Matter.IsPlant(name) ? Matter.Plant(name, leafFrom) : Matter.ByColour(palette, palette[0]);
        var v = Make(parent, name, min, Quaternion.identity, x, y, z, cells, palette[0], anchor, shadows, false, palette, leafFrom, solid, matter: matter);
        return v;
    }
    // the same, but drawn a few blocks a frame (Pump) instead of all at once: for big things (a tower is hundreds of
    // blocks). Ready once every block is drawn.
    // glass: the cube value that's see-through glass (0: none)
    // glassThick: how thick its panes are, in cubes (0.5: half a cube, 1: a whole one)
    // boxes: each block's collision boxes worked out ahead (PlanBoxes, on a worker thread), or null
    public static VoxelWorld ShapeDeferred(Transform parent, string name, Vector3 min, int x, int y, int z, byte[] cells, Color[] palette, Anchor anchor, bool shadows = true, byte leafFrom = 0, byte glass = 0, float glassThick = 1f, int[][] boxes = null, int[] texBoxes = null, byte[][] texData = null, Matter.M[] matter = null, int[] scars = null, Color[] core = null, Matter.M[] finish = null)
    {
        var v = Make(parent, name, min, Quaternion.identity, x, y, z, cells, palette[0], anchor, shadows, false, palette, leafFrom, true, true, glass, matter ?? Matter.ByColour(palette, palette[0]), core, finish);
        v.glassInset = Mathf.Clamp01(1f - glassThick) * 0.5f * H;
        if (v.traced && boxes != null && boxes.Length == v.chunkDirty.Length) v.preBoxes = boxes;
        if (v.traced && texData != null && texData.Length == v.chunkDirty.Length) { v.preTexBox = texBoxes; v.preTex = texData; }
        if (scars != null && scars.Length > 0) v.scar = new HashSet<int>(scars);   // (remembered damage: its broken faces)
        return v;
    }

    // every block's collision boxes (for a traced building's 64-cube blocks), worked out off the main thread while the
    // building is made: x, y, z, w, h, d per box, in the block's own cubes
    // each block's cubes for its texture (the box round what's in it, then the bytes), also off the main thread:
    // making them was most of the rest of a block's cost while flying through the city
    public static void PlanTextures(byte[] cells, int nx, int ny, int nz, out int[] boxes, out byte[][] data)
    {
        int K = TracedChunk, cx = (nx + K - 1) / K, cy = (ny + K - 1) / K, cz = (nz + K - 1) / K, n = cx * cy * cz;
        boxes = new int[n * 6]; data = new byte[n][];
        for (int ci = 0; ci < n; ci++)
        {
            int bx = (ci % cx) * K, by = ((ci / cx) % cy) * K, bz = (ci / (cx * cy)) * K;
            int ex = Mathf.Min(K, nx - bx), ey = Mathf.Min(K, ny - by), ez = Mathf.Min(K, nz - bz);
            int x0 = ex, y0 = ey, z0 = ez, x1 = -1, y1 = -1, z1 = -1;
            for (int z = 0; z < ez; z++)
                for (int y = 0; y < ey; y++)
                {
                    int row = ((bz + z) * ny + by + y) * nx + bx;
                    for (int x = 0; x < ex; x++)
                    {
                        if (cells[row + x] == 0) continue;
                        if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; if (z < z0) z0 = z; if (z > z1) z1 = z;
                    }
                }
            int j = ci * 6; boxes[j] = x0; boxes[j + 1] = y0; boxes[j + 2] = z0; boxes[j + 3] = x1; boxes[j + 4] = y1; boxes[j + 5] = z1;
            if (x1 < 0) continue;
            var d = new byte[(x1 - x0 + 1) * (y1 - y0 + 1) * (z1 - z0 + 1)]; int k = 0;
            for (int z = z0; z <= z1; z++)
                for (int y = y0; y <= y1; y++)
                {
                    int row = ((bz + z) * ny + by + y) * nx + bx;
                    for (int x = x0; x <= x1; x++) d[k++] = cells[row + x];
                }
            data[ci] = d;
        }
    }

    public static int[][] PlanBoxes(byte[] cells, int nx, int ny, int nz, byte leafFrom)
    {
        int K = TracedChunk, cx = (nx + K - 1) / K, cy = (ny + K - 1) / K, cz = (nz + K - 1) / K;
        var all = new int[cx * cy * cz][];
        var scratch = new bool[K * K * K]; var list = new List<int>();
        for (int ci = 0; ci < all.Length; ci++)
        {
            int bx = (ci % cx) * K, by = ((ci / cx) % cy) * K, bz = (ci / (cx * cy)) * K;
            list.Clear();
            FindBoxes(cells, nx, ny, leafFrom, bx, by, bz, Mathf.Min(K, nx - bx), Mathf.Min(K, ny - by), Mathf.Min(K, nz - bz), scratch, list);
            all[ci] = list.ToArray();
        }
        return all;
    }
    public bool Ready => pumpAt < 0;
    int pumpAt = -1;   // the next block to draw (-1: all drawn)
    static readonly List<VoxelWorld> pumping = new List<VoxelWorld>();
    static readonly System.Diagnostics.Stopwatch pumpClock = new System.Diagnostics.Stopwatch();
    // draw waiting blocks for up to this many milliseconds
    public static Vector3 PumpFocus;   // (where he is: CityBuildings sets it)
    public static void Pump(float ms)
    {
        pumpClock.Restart();
        while (pumping.Count > 0 && pumpClock.Elapsed.TotalMilliseconds < ms)
        {
            // the nearest one first (not the first in line: a far tower made early held up the one beside him)
            int k = 0; float kd = float.MaxValue;
            for (int i = 0; i < pumping.Count; i++)
            {
                var c = pumping[i];
                if (c == null) { k = i; break; }
                float d = (c.transform.position + new Vector3(c.nx, 0f, c.nz) * (H * 0.5f) - PumpFocus).sqrMagnitude;
                if (d < kd) { kd = d; k = i; }
            }
            var v = pumping[k];
            if (v == null || v.pumpAt < 0) { pumping.RemoveAt(k); continue; }
            int n = v.chunkDirty.Length;
            while (v.pumpAt < n && !v.chunkDirty[v.pumpAt]) v.pumpAt++;
            if (v.pumpAt >= n) { v.pumpAt = -1; pumping.RemoveAt(k); v.Reveal(); continue; }
            v.Rebuild(v.pumpAt++);
        }
    }

    // all its blocks drawn: it shows, all at once
    void Reveal()
    {
        for (int i = 0; i < chunkT.Length; i++)
            if (chunkT[i] != null && chunkT[i].TryGetComponent<MeshRenderer>(out var mr)) mr.enabled = !(traced && chunkEmpty[i]);
    }

    static VoxelWorld Make(Transform parent, string name, Vector3 min, Quaternion rot, int x, int y, int z, byte[] cells, Color colour, Anchor anchor, bool shadows, bool dynamic, Color[] palette = null, byte leafFrom = 0, bool solid = true, bool deferred = false, byte glass = 0, Matter.M[] matter = null, Color[] core = null, Matter.M[] finish = null)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.position = min; go.transform.rotation = rot;
        var v = go.AddComponent<VoxelWorld>();
        bool wanted = shadows;
        shadows = shadows && ObjectShadows;   // (the graphics settings can switch them all off)
        v.nx = x; v.ny = y; v.nz = z; v.cell = cells; v.colour = colour; v.palette = palette; v.anchor = anchor; v.shadows = shadows; v.leafFrom = leafFrom;
        v.matter = matter ?? Matter.ByColour(palette, colour);
        v.coreCol = core; v.finishM = finish;
        for (int k = 1; k < 256; k++) v.maxDig = Mathf.Max(v.maxDig, Matter.DigK(v.matter[k]));
        v.wantShadows = wanted; v.solid = solid || dynamic;
        v.traced = deferred && TraceReady();
        var glassM = glass != 0 ? (v.traced ? traceGlassMat : GlassMaterial) : null;
        v.glassV = glassM != null ? glass : (byte)0;   // (no glass shader: glass is drawn like the rest)
        v.ck = v.traced ? TracedChunk : Chunk;
        v.cx = (x + v.ck - 1) / v.ck; v.cy = (y + v.ck - 1) / v.ck; v.cz = (z + v.ck - 1) / v.ck;
        int n = v.cx * v.cy * v.cz;
        v.chunkT = new Transform[n]; v.chunkMesh = new MeshFilter[n]; v.chunkBoxes = new List<BoxCollider>[n]; v.chunkDirty = new bool[n];
        var mat = v.traced ? traceMat : VoxelTerrain.Material;   // (the ground's material: one shared material, no settings per renderer)
        if (v.traced)
        {
            v.chunkTex = new Texture3D[n]; v.chunkMR = new MeshRenderer[n]; v.chunkBox = new int[n * 6]; v.chunkEmpty = new bool[n];
            v.chunkHidden = new bool[n]; v.chunkTested = new float[n];
            Traced.Add(v);
            // the colours, one texel a value (linear: the shader takes them as they are, like vertex colours)
            v.palTex = new Texture2D(256, 4, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = name + " colours" };
            // (the second row: what its finish is made of, Matter.M, for the shader's look; the third and fourth: its
            // core's colour and material, drawn where damage opened it)
            var px = new Color32[1024];
            for (int k = 0; k < 256; k++)
            {
                px[k] = v.ColourOf((byte)k);
                px[256 + k] = new Color32((byte)(v.finishM != null ? v.finishM[k] : v.matter[k]), 0, 0, 255);
                px[512 + k] = v.coreCol != null ? v.CoreColourOf((byte)k) : v.ColourOf((byte)k) * (0.78f / 0.92f);   // (no core: the old darker broken face)
                px[768 + k] = new Color32((byte)v.matter[k], 0, 0, 255);
            }
            v.palTex.SetPixels32(px); v.palTex.Apply(false, true);
        }
        v.blockMats = v.glassV != 0 ? new[] { mat, glassM } : new[] { mat };
        v.hideNew = deferred;
        for (int i = 0; i < n; i++)
        {
            v.chunkBoxes[i] = new List<BoxCollider>(); v.chunkDirty[i] = true;
            // (a big thing's blocks are made when they're first drawn, and never if they're empty: making a tower's
            // hundreds of objects at once was a long stall)
            if (!deferred) v.EnsureChunk(i);
        }
        if (dynamic)
        {
            v.rb = go.AddComponent<Rigidbody>();
            // as heavy as what it's made of (a cube is 0.2 m a side: 8 litres; concrete 19 kg of it, wood 4, steel 63)
            float kg = 0f; foreach (var b in cells) if (b != 0) kg += Matter.Density(v.matter[b]);
            v.rb.mass = Mathf.Clamp(kg * H * H * H, 2f, 2000f);   // (capped as before: the physics stays steady)
            v.rb.interpolation = RigidbodyInterpolation.Interpolate;
            v.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        }
        All.Add(v);
        if (deferred) { v.pumpAt = 0; pumping.Add(v); v.frozen = true; v.chunkBytes = new int[n]; }
        if (v.traced && Bubbles && v.solid) v.StartBubbly(n);
        if (v.rb != null) CollisionBubbles.Watch(v.rb);   // (a loose piece: the buildings round it get colliders as it moves)
        // drawn now, unless it's a big thing drawn a few blocks a frame (Pump), with what the workers worked out ahead.
        // (Since build 166 this was tied to the line above by mistake: every city building drew all its blocks at once
        // the moment it was made, without the boxes and textures made for it on the worker threads.)
        if (!deferred) for (int i = 0; i < n; i++) v.Rebuild(i);
        return v;
    }

    Material[] blockMats; bool hideNew;
    // a block's object: its mesh (or traced box), renderer, collision boxes
    void EnsureChunk(int i)
    {
        if (chunkT[i] != null) return;
        int bx = i % cx, by = (i / cx) % cy, bz = i / (cx * cy);
        var c = new GameObject(name + " block");
        c.transform.SetParent(transform, false);
        c.transform.localPosition = new Vector3(bx, by, bz) * (ck * H);
        var mf = c.AddComponent<MeshFilter>(); mf.sharedMesh = new Mesh { name = name + " block" };
        var mr = c.AddComponent<MeshRenderer>();
        mr.sharedMaterials = blockMats;
        if (hideNew && pumpAt >= 0) mr.enabled = false;   // (drawn a few blocks a frame: unseen until it's all drawn, then all at once)
        if (!shadows) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        c.AddComponent<VoxelHit>().world = this;
        if (traced) chunkMR[i] = mr;
        chunkT[i] = c.transform; chunkMesh[i] = mf;
    }

    void OnDestroy()
    {
        All.Remove(this); loose.Remove(this); pumping.Remove(this); Traced.Remove(this);
        if (bubbly) Unregister();
        // its meshes go with it (they stayed in memory before: every building taken down and put up again leaked)
        if (chunkMesh != null) foreach (var mf in chunkMesh) if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
        if (chunkTex != null) foreach (var t in chunkTex) if (t != null) Destroy(t);
        if (palTex != null) Destroy(palTex);
    }

    // big things (city buildings): each block's mesh kept on the graphics card only, not a second copy in memory too
    // (a new mesh each time a block changes). MemoryBytes: its cubes, meshes and boxes, roughly
    bool frozen; int[] chunkBytes; long meshBytes;
    // for CityMemory: its cubes as they are now (damage and all) and where cubes were knocked out
    public byte[] RawCells => cell;
    public int[] Scars() { if (scar == null) return null; var a = new int[scar.Count]; scar.CopyTo(a); return a; }
    public bool Damaged => scar != null && scar.Count > 0;
    public long MemoryBytes() => (long)cell.Length + meshBytes + (scar != null ? scar.Count * 12L : 0L);

    // ------------------------------------------------------------------ breaking
    // knock out a ragged ball of cubes round a point (world), from every voxel object it reaches
    public static void Blast(Vector3 at, float radius)
    {
        if (radius < H * 0.5f) return;
        using (PerfLog.Section("Breaking trees, rocks and buildings"))
            for (int i = All.Count - 1; i >= 0; i--) if (i < All.Count && All[i] != null) All[i].Remove(at, radius);
        using (PerfLog.Section("Digging the ground"))
            VoxelTerrain.Carve(at, radius);   // (the open world's ground too)
        BloodFX.ClearNear(at, radius);        // (blood stains on what was blown away go too)
    }
    // a bullet: one cube or so
    public static void Chip(Vector3 at, Vector3 normal) => Blast(at - normal * H * 0.5f, H * 0.75f);

    // a bullet into this, at `at` (on its surface, n out of it), going `dir`, with `energy` (1.5: a 5.56 mm rifle round).
    // It goes cube by cube: each costs it what that material takes to get through (Matter.BulletCost: a cube of
    // plaster board most of a rifle round, wood less than half, brick or concrete several rounds' worth, steel about
    // thirty), and each it gets through is knocked out (its hole). The cube where it stops may be chipped out too, more
    // likely the weaker it is (a rifle round chips brick nearly always, concrete half the time, granite one time in ten,
    // steel never), and a
    // glass pane on its way shatters. Dust and sparks off where it went in (and out). Returns true if it came out
    // the far side, with the point it came out at and the energy it has left.
    public bool Bullet(Vector3 at, Vector3 n, Vector3 dir, ref float energy, out Vector3 exit)
    {
        exit = at;
        Vector3 p = transform.InverseTransformPoint(at - n * H * 0.05f) / H, ld = transform.InverseTransformDirection(dir);
        removed.Clear();
        bool through = false, first = true, inside = false;
        var last = Matter.M.None; var firstM = Matter.M.None;
        int prev = -1;
        for (int step = 0; step < 240; step++)   // (in quarter cubes: 12 m at most)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            if (x < 0 || y < 0 || z < 0 || x >= nx || y >= ny || z >= nz) { through = inside || !first; break; }
            int i = Index(x, y, z);
            if (i != prev)
            {
                prev = i;
                int c = cell[i];
                if (c == 0 || Leaf(c)) { if (!first) { through = true; break; } }   // (out the far side into the open)
                else
                {
                    inside = true;
                    var mt = matter[c];
                    if (first) firstM = mt;
                    last = mt;
                    if (IsGlass(c)) { Shatter(i); energy -= Matter.BulletCost(Matter.M.Glass, H) * 0.2f; first = false; }   // (a pane barely slows it)
                    else
                    {
                        float cost = Matter.BulletCost(mt, H);
                        bool goes = energy >= cost;
                        if (goes || energy >= cost * 0.25f * Random.Range(0.5f, 1.5f))
                        {
                            cell[i] = 0; Scar(i); Lost(1); removed.Add(i);
                            chunkDirty[(z / ck * cy + y / ck) * cx + x / ck] = true;
                        }
                        if (!goes) { energy = 0f; first = false; break; }
                        energy -= cost; first = false;
                    }
                    if (energy <= 0.02f) { energy = 0f; break; }
                }
            }
            p += ld * 0.25f;
        }
        var mp = Matter.Of(firstM);
        Matter.Burst(at, n, mp.dustColour, mp.dust, mp.sparks * (firstM == Matter.M.Steel ? 3f : 1f), H * 0.75f);
        if (through)
        {
            exit = transform.TransformPoint(p * H);
            var lp = Matter.Of(last);
            Matter.Burst(exit, dir, lp.dustColour, lp.dust * 0.7f, lp.sparks * 0.5f, H * 0.75f);
        }
        if (removed.Count > 0) Settle();
        BloodFX.ClearNear(at, H);
        return through && energy > 0.02f;
    }

    // the colour of the cube at a point (world), if one of these objects has a cube there
    public static bool ColourAt(Vector3 at, out Color col)
    {
        col = default;
        for (int i = All.Count - 1; i >= 0; i--)
        {
            var v = All[i]; if (v == null) continue;
            Vector3 p = v.transform.InverseTransformPoint(at) / H;
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            if (!v.Solid(x, y, z)) continue;
            col = v.ColourOf(v.cell[v.Index(x, y, z)]);
            return true;
        }
        return false;
    }

    void Remove(Vector3 worldAt, float radius)
    {
        Vector3 p = transform.InverseTransformPoint(worldAt) / H;     // in cubes
        float r = radius / H, reach = r * Mathf.Min(maxDig, 1.3f);   // (weaker material gives way further, up to 1.3 times as far)
        int x0 = Mathf.Max(0, Mathf.FloorToInt(p.x - reach)), x1 = Mathf.Min(nx - 1, Mathf.CeilToInt(p.x + reach));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(p.y - reach)), y1 = Mathf.Min(ny - 1, Mathf.CeilToInt(p.y + reach));
        int z0 = Mathf.Max(0, Mathf.FloorToInt(p.z - reach)), z1 = Mathf.Min(nz - 1, Mathf.CeilToInt(p.z + reach));
        if (x0 > x1 || y0 > y1 || z0 > z1) return;
        int gone = 0; Color debrisCol = colour;
        float dustAmt = 0f, sparkAmt = 0f; Color dustCol = default;
        removed.Clear();
        float seed = worldAt.x * 3.1f + worldAt.z * 1.7f;
        for (int z = z0; z <= z1; z++)
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = Index(x, y, z);
                    if (cell[i] == 0) continue;
                    Vector3 d = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) - p;
                    float ragged = 0.75f + 0.5f * Mathf.PerlinNoise(x * 0.61f + seed, y * 0.53f + z * 0.47f);   // a ragged hole
                    var mt = matter[cell[i]];
                    if (d.magnitude > r * ragged * Matter.DigK(mt)) continue;   // (weak stuff gives way further out than strong)
                    debrisCol = CoreColourOf(cell[i]);
                    var mp = Matter.Of(mt); dustAmt += mp.dust; sparkAmt += mp.sparks; if (mp.dust > 0.05f) dustCol = mp.dustColour;
                    if (IsGlass(cell[i])) { Shatter(i); continue; }   // glass goes as a whole pane
                    cell[i] = 0; Scar(i); gone++; Lost(1); removed.Add(i);
                    chunkDirty[(z / ck * cy + y / ck) * cx + x / ck] = true;
                }
        if (gone == 0) { if (removed.Count > 0) Settle(); return; }
        // a few bits of it thrown out (the existing data-only debris)
        Matter.Burst(worldAt, Vector3.up, dustCol, dustAmt, sparkAmt, radius);   // (dust off earth and masonry, sparks off metal and stone)
        int bits = Mathf.Min(8, 1 + gone / 6);
        for (int k = 0; k < bits; k++)
        {
            Vector3 out_ = Random.onUnitSphere; float s = Random.Range(0.06f, 0.14f);
            HumanDebris.Wood(worldAt + out_ * radius * 0.5f, out_ * Random.Range(2f, 6f) + Vector3.up * 2f, new Vector3(s, s * 0.8f, s), Random.rotation, debrisCol * 0.9f);
        }
        Settle();
    }

    // after a hit: what came loose falls, then its meshes are made again, once for the lot (each loose bit used to
    // remake them on its own: a punch into a tree's leaves that freed four little clumps remade the tree five times,
    // about 30 ms), and if nothing's left it's gone
    void Settle()
    {
        // (a loose thing: all of it, it keeps its biggest piece; a standing thing, a tree or a building: only what
        // touches the cubes that just went. A tree is made with a few clumps of leaves floating free; looking at all
        // of it, the first hit anywhere dropped them all and remade every block they were in)
        if (anchor == Anchor.None) Islands(); else IslandsLocal(removed);
        RebuildDirty();
        if (Count() == 0) Destroy(gameObject);
    }
    void RebuildDirty() { for (int i = 0; i < chunkDirty.Length; i++) if (chunkDirty[i]) Rebuild(i); }
    static readonly List<int> removed = new List<int>();

    int Count()
    {
        if (solidCount < 0) { solidCount = 0; foreach (var b in cell) if (b != 0) solidCount++; }
        return solidCount;
    }
    void Lost(int n) { if (solidCount >= 0) solidCount -= n; preBoxes = null; preTex = null; }   // (cubes gone: boxes worked out ahead are out of date)

    // a pane of glass hit anywhere breaks as a whole: every glass cube joined to it (the pane, between its frames) goes,
    // as shards flying out
    void Shatter(int start)
    {
        if (!IsGlass(cell[start])) return;
        var pane = new List<int>(); queue.Clear(); queue.Enqueue(start);
        var seen = new HashSet<int> { start };
        while (queue.Count > 0 && pane.Count < 600)
        {
            int i = queue.Dequeue(); pane.Add(i);
            int x = i % nx, y = (i / nx) % ny, z = i / (nx * ny);
            for (int d = 0; d < 6; d++)
            {
                int ax = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ay = y + (d == 2 ? 1 : d == 3 ? -1 : 0), az = z + (d == 4 ? 1 : d == 5 ? -1 : 0);
                if (ax < 0 || ay < 0 || az < 0 || ax >= nx || ay >= ny || az >= nz) continue;
                int j = Index(ax, ay, az);
                if (!IsGlass(cell[j]) || !seen.Add(j)) continue;
                queue.Enqueue(j);
            }
        }
        queue.Clear();
        Color gc = ColourOf(glassV); gc = Color.Lerp(gc, Color.white, 0.5f);
        int every = Mathf.Max(1, pane.Count / 24);   // (up to about 24 shards a pane)
        for (int k = 0; k < pane.Count; k++)
        {
            int i = pane[k];
            int x = i % nx, y = (i / nx) % ny, z = i / (nx * ny);
            cell[i] = 0; Scar(i); removed.Add(i);
            chunkDirty[(z / ck * cy + y / ck) * cx + x / ck] = true;
            if (k % every == 0)
            {
                Vector3 at = transform.TransformPoint(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * H);
                float a = Random.Range(0.05f, 0.18f), b = Random.Range(0.05f, 0.18f);
                HumanDebris.Shard(at, Random.insideUnitSphere * 2.5f + Vector3.down * 0.5f, new Vector3(a, 0.012f, b), Random.rotation, gc);
            }
        }
        Lost(pane.Count);
    }

    // what came loose round some damage: each solid cube next to it is followed (a short way) to see if it still
    // reaches the ground. If it does, or there's a lot of it (it's part of the building), it's held; if not, that
    // piece falls. Only round the damage, so a small hit on a tower doesn't go through the whole tower.
    const int HeldIfOver = 40000;
    // what touches the cubes that just went: each piece of it flooded until it reaches what holds the thing up (or
    // something already found held, or more than HeldIfOver cubes: part of a tower), else it's loose and falls. Marks
    // are kept in one reused array, stamped per call (no clearing, no hash sets)
    static int[] seenBuf = new int[0]; static int seenStamp;
    void IslandsLocal(List<int> gone)
    {
        using var perf = PerfLog.Section("Breaking: finding what came loose");
        if (gone.Count == 0) return;
        if (seenBuf.Length < cell.Length) { seenBuf = new int[Mathf.Max(cell.Length, seenBuf.Length * 2)]; seenStamp = 0; }
        if (seenStamp > int.MaxValue - 1000000) { System.Array.Clear(seenBuf, 0, seenBuf.Length); seenStamp = 0; }
        int callStart = seenStamp + 1;   // (each flood its own stamp: from callStart up, this call's; below, old)
        var seeds = new List<int>();
        foreach (int i in gone)
        {
            int x = i % nx, y = (i / nx) % ny, z = i / (nx * ny);
            for (int d = 0; d < 6; d++)
            {
                int ax = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ay = y + (d == 2 ? 1 : d == 3 ? -1 : 0), az = z + (d == 4 ? 1 : d == 5 ? -1 : 0);
                if (ax < 0 || ay < 0 || az < 0 || ax >= nx || ay >= ny || az >= nz) continue;
                int j = Index(ax, ay, az);
                if (cell[j] != 0) seeds.Add(j);
            }
        }
        var list = new List<int>();
        foreach (int s0 in seeds)
        {
            if (cell[s0] == 0 || seenBuf[s0] >= callStart) continue;
            int cur = ++seenStamp;
            list.Clear(); queue.Clear();
            seenBuf[s0] = cur; queue.Enqueue(s0);
            bool held = false;
            while (queue.Count > 0 && !held)
            {
                int i = queue.Dequeue(); list.Add(i);
                int x = i % nx, y = (i / nx) % ny, z = i / (nx * ny);
                if (Anchored(x, y, z) || list.Count > HeldIfOver) { held = true; break; }
                for (int d = 0; d < 6; d++)
                {
                    int ax = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ay = y + (d == 2 ? 1 : d == 3 ? -1 : 0), az = z + (d == 4 ? 1 : d == 5 ? -1 : 0);
                    if (ax < 0 || ay < 0 || az < 0 || ax >= nx || ay >= ny || az >= nz) continue;
                    int j = Index(ax, ay, az);
                    if (cell[j] == 0) continue;
                    int st = seenBuf[j];
                    if (st == cur) continue;
                    if (st >= callStart) { held = true; break; }   // (joined to a piece already found held this call: loose ones are gone)
                    seenBuf[j] = cur; queue.Enqueue(j);
                }
            }
            queue.Clear();
            if (!held) BreakOff(new List<int>(list));
        }
    }

    Color ColourOf(byte v) => palette != null && v >= 1 && v <= palette.Length ? palette[v - 1] : colour;
    // what's inside it (the finish's colour where it has no core of its own)
    Color CoreColourOf(byte v) => coreCol != null && coreCol[v].a > 0f ? coreCol[v] : ColourOf(v);
    void Scar(int i)
    {
        if (scar == null) scar = new HashSet<int>(); scar.Add(i);
        if (!traced) return;
        // the part of its block that changed (a traced block after a hit only redoes that part)
        int x = i % nx, y = (i / nx) % ny, z = i / (nx * ny);
        int ci = (z / ck * cy + y / ck) * cx + x / ck, lx = x % ck, ly = y % ck, lz = z % ck, j = ci * 6;
        dmg ??= new int[chunkDirty.Length * 6];
        dmgAny ??= new bool[chunkDirty.Length];
        if (!dmgAny[ci]) { dmg[j] = dmg[j + 3] = lx; dmg[j + 1] = dmg[j + 4] = ly; dmg[j + 2] = dmg[j + 5] = lz; dmgAny[ci] = true; }
        else
        {
            if (lx < dmg[j]) dmg[j] = lx; if (ly < dmg[j + 1]) dmg[j + 1] = ly; if (lz < dmg[j + 2]) dmg[j + 2] = lz;
            if (lx > dmg[j + 3]) dmg[j + 3] = lx; if (ly > dmg[j + 4]) dmg[j + 4] = ly; if (lz > dmg[j + 5]) dmg[j + 5] = lz;
        }
    }
    int[] dmg; bool[] dmgAny;   // (per traced block: the box round what's been knocked out since it was last redone)

    // ------------------------------------------------------------------ what came loose
    static readonly Queue<int> queue = new Queue<int>();
    static int[] markBuf = new int[0];
    void Islands()
    {
        using var perf = PerfLog.Section("Breaking: finding what came loose");
        int total = cell.Length;
        if (markBuf.Length < total) markBuf = new int[Mathf.Max(total, markBuf.Length * 2)];   // (kept and reused, not made fresh every hit)
        var mark = markBuf; System.Array.Clear(mark, 0, total);   // 0 not seen, 1 held up, 2+ a loose piece
        // what holds it up
        if (anchor != Anchor.None)
        {
            queue.Clear();
            for (int z = 0; z < nz; z++)
                for (int y = 0; y < ny; y++)
                    for (int x = 0; x < nx; x++)
                    {
                        bool a = anchor == Anchor.Bottom ? y == 0 : (x == 0 || z == 0 || x == nx - 1 || z == nz - 1);
                        int i = Index(x, y, z);
                        if (a && cell[i] != 0 && mark[i] == 0) { mark[i] = 1; queue.Enqueue(i); }
                    }
            Flood(mark, 1);
        }
        // everything else, piece by piece
        var pieces = new List<List<int>>();
        for (int i = 0; i < total; i++)
        {
            if (cell[i] == 0 || mark[i] != 0) continue;
            int id = pieces.Count + 2;
            mark[i] = id; queue.Clear(); queue.Enqueue(i);
            var list = new List<int>();
            Flood(mark, id, list);
            pieces.Add(list);
        }
        if (pieces.Count == 0) return;
        // a loose object keeps its biggest piece; the rest (and everything loose from a standing object) break off
        int keep = -1;
        if (anchor == Anchor.None) { int best = 0; for (int k = 0; k < pieces.Count; k++) if (pieces[k].Count > best) { best = pieces[k].Count; keep = k; } }
        for (int k = 0; k < pieces.Count; k++) if (k != keep) BreakOff(pieces[k]);
    }

    void Flood(int[] mark, int id, List<int> list = null)
    {
        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            if (list != null) list.Add(i);
            int x = i % nx, y = (i / nx) % ny, z = i / (nx * ny);
            for (int d = 0; d < 6; d++)
            {
                int ax = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ay = y + (d == 2 ? 1 : d == 3 ? -1 : 0), az = z + (d == 4 ? 1 : d == 5 ? -1 : 0);
                if (ax < 0 || ay < 0 || az < 0 || ax >= nx || ay >= ny || az >= nz) continue;
                int j = Index(ax, ay, az);
                if (cell[j] == 0 || mark[j] != 0) continue;
                mark[j] = id; queue.Enqueue(j);
            }
        }
    }

    // a piece that came loose: tiny ones crumble, the rest fall as one solid piece
    VoxelWorld BreakOff(List<int> piece)
    {
        using var perf = PerfLog.Section("Breaking: a piece falling off (made into its own object)");
        int mx = int.MaxValue, my = int.MaxValue, mz = int.MaxValue, Mx = 0, My = 0, Mz = 0;
        foreach (int i in piece)
        {
            int x = i % nx, y = (i / nx) % ny, z = i / (nx * ny);
            mx = Mathf.Min(mx, x); my = Mathf.Min(my, y); mz = Mathf.Min(mz, z); Mx = Mathf.Max(Mx, x); My = Mathf.Max(My, y); Mz = Mathf.Max(Mz, z);
        }
        int sx = Mx - mx + 1, sy = My - my + 1, sz = Mz - mz + 1;
        var cells = new byte[sx * sy * sz];
        Color pieceCol = colour;
        foreach (int i in piece)
        {
            int x = i % nx, y = (i / nx) % ny, z = i / (nx * ny);
            cells[((z - mz) * sy + (y - my)) * sx + (x - mx)] = cell[i];   // (it keeps its colours)
            pieceCol = CoreColourOf(cell[i]);
            cell[i] = 0; Scar(i);
            chunkDirty[(z / ck * cy + y / ck) * cx + x / ck] = true;
        }
        Lost(piece.Count);   // (its blocks are remade by Settle, after everything loose has gone)
        Vector3 worldMin = transform.TransformPoint(new Vector3(mx, my, mz) * H);
        bool solid = false;
        for (int i = 0; i < cells.Length && !solid; i++) solid = cells[i] != 0 && !Leaf(cells[i]);
        if (piece.Count < 30 || !solid)   // (a clump of only leaves has nothing to land on: it falls apart)
        {
            Vector3 c = transform.TransformPoint(new Vector3(mx + Mx + 1, my + My + 1, mz + Mz + 1) * (H * 0.5f));
            for (int k = 0; k < Mathf.Min(6, piece.Count); k++)
            {
                float s = Random.Range(0.08f, 0.16f);
                HumanDebris.Wood(c + Random.insideUnitSphere * 0.2f, Random.insideUnitSphere * 2f, new Vector3(s, s, s), Random.rotation, pieceCol * 0.9f);
            }
            return null;
        }
        var v = Make(transform.parent, name + " piece", worldMin, transform.rotation, sx, sy, sz, cells, colour, Anchor.None, shadows, true, palette, leafFrom, true, false, glassV, matter, coreCol, finishM);   // (made of what it came off, both its layers)
        v.glassInset = glassInset;
        if (rb != null) { v.rb.linearVelocity = rb.linearVelocity; v.rb.angularVelocity = rb.angularVelocity; }
        loose.Add(v);
        while (loose.Count > MaxLoose) { var old = loose[0]; loose.RemoveAt(0); if (old != null && old != v) old.Crumble(); }
        return v;
    }

    // Density: rip a lump out of a standing wall, pillar or cover where he's holding it. Up to `cubes` cubes joined to
    // that spot come away (spreading out from it; the row it stands on stays), and anything left hanging falls too.
    // Returns the lump's rigidbody (null if there wasn't enough to take). A loose piece is just picked up as it is.
    public Rigidbody TearOff(Vector3 worldAt, int cubes)
    {
        if (Loose) return rb;
        Vector3 p = transform.InverseTransformPoint(worldAt) / H;
        int best = -1; float bd = float.MaxValue;
        int px = Mathf.FloorToInt(p.x), py = Mathf.FloorToInt(p.y), pz = Mathf.FloorToInt(p.z);
        for (int z = pz - 2; z <= pz + 2; z++)
            for (int y = py - 2; y <= py + 2; y++)
                for (int x = px - 2; x <= px + 2; x++)
                {
                    if (!Solid(x, y, z) || Anchored(x, y, z)) continue;
                    float d = (new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) - p).sqrMagnitude;
                    if (d < bd) { bd = d; best = Index(x, y, z); }
                }
        if (best < 0) return null;
        var mark = new HashSet<int> { best };   // (a set, not a flag for every cube of a tower)
        var list = new List<int>();
        queue.Clear(); queue.Enqueue(best);
        while (queue.Count > 0 && list.Count < cubes)
        {
            int i = queue.Dequeue(); list.Add(i);
            int x = i % nx, y = (i / nx) % ny, z = i / (nx * ny);
            for (int d = 0; d < 6; d++)
            {
                int ax = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ay = y + (d == 2 ? 1 : d == 3 ? -1 : 0), az = z + (d == 4 ? 1 : d == 5 ? -1 : 0);
                if (!Solid(ax, ay, az) || Anchored(ax, ay, az)) continue;
                int j = Index(ax, ay, az);
                if (!mark.Add(j)) continue;
                queue.Enqueue(j);
            }
        }
        queue.Clear();
        if (list.Count < 30) return null;
        removed.Clear(); removed.AddRange(list);
        var piece = BreakOff(list);
        Settle();
        return piece != null ? piece.rb : null;
    }
    bool Anchored(int x, int y, int z) => anchor == Anchor.Bottom ? y == 0 : anchor == Anchor.Edges && (x == 0 || z == 0 || x == nx - 1 || z == nz - 1);

    // gone in a puff of rubble (too many loose pieces about)
    void Crumble()
    {
        Vector3 c = transform.TransformPoint(new Vector3(nx, ny, nz) * (H * 0.5f));
        for (int k = 0; k < 8; k++)
        {
            float s = Random.Range(0.1f, 0.2f);
            HumanDebris.Wood(c + Random.insideUnitSphere * 0.4f, Random.insideUnitSphere * 2f, new Vector3(s, s, s), Random.rotation, colour * 0.9f);
        }
        Destroy(gameObject);
    }

    // hit hard by something: a hole as big as the hit
    // something hit it: how much breaks is worked out from the blow's energy and force against what it's made of (Impacts)
    public void Struck(Collision c) => Impacts.Building(this, c);

    // (what a cube is, for a blow: its core. The finish is a skin: paint, a few mm of stucco, tile on the slab)
    Matter.M CoreOf(byte v) => matter[v];

    // what a blow at `at` (world) going `into` meets: the wall's layers through its thickness (its structural layer: the
    // stiffest), how heavy it is per m2, and how far it runs each way in its plane before something holds it (a
    // different material: a grouted cell, a tie beam, a column, a slab) or it ends at an opening (a free edge)
    public struct Wall
    {
        public bool glass;
        public Matter.M main, face;
        public float hMain, hAll;        // thickness of the structural layer, of the whole wall (m)
        public float areal;              // kg per m2 of wall
        public float gfOthers;           // the other layers' fracture energy per m of crack (J/m): sum of Gf x thickness
        public float span0, span1, span2, span3;   // to what holds it, each way in the plane (m)
        public int free;                 // how many of those end at an opening
    }
    public bool Probe(Vector3 at, Vector3 into, out Wall w)
    {
        w = default;
        Vector3 p = transform.InverseTransformPoint(at) / H, d = transform.InverseTransformDirection(into).normalized;
        var layer = new Matter.M[16]; int n = 0, first = -1;
        for (int k = 0; k < 16; k++)
        {
            Vector3 q = p + d * (k + 0.5f);
            int x = Mathf.FloorToInt(q.x), y = Mathf.FloorToInt(q.y), z = Mathf.FloorToInt(q.z);
            byte v = Solid(x, y, z) ? cell[Index(x, y, z)] : (byte)0;
            if (v == 0 || Leaf(v)) { if (n == 0 && k < 2) continue; break; }
            if (n == 0) { first = k; w.face = CoreOf(v); w.glass = IsGlass(v); }
            layer[n++] = CoreOf(v);
            if (w.glass) break;   // (a pane: what's behind it is another thing)
        }
        if (n == 0) return false;
        // the structural layer: the stiffest
        int best = 0;
        for (int k = 1; k < n; k++) if (Mech.Of(layer[k]).E > Mech.Of(layer[best]).E) best = k;
        w.main = layer[best]; w.hAll = n * H;
        int mid = best, cnt = 0;
        for (int k = 0; k < n; k++)
        {
            var m = layer[k];
            w.areal += Matter.Of(m).density * H;
            if (m == w.main) cnt++; else w.gfOthers += Mech.Of(m).Gf * H;
        }
        w.hMain = cnt * H;
        // its spans, from the middle of the structural layer
        Vector3 q0 = p + d * (first + mid + 0.5f);
        Vector3 a = Vector3.Cross(d, Mathf.Abs(d.y) < 0.9f ? Vector3.up : Vector3.right).normalized, b = Vector3.Cross(d, a);
        Vector3[] dirs = { a, -a, b, -b };
        float[] span = new float[4];
        for (int i = 0; i < 4; i++)
        {
            span[i] = 15 * H;
            for (int s = 1; s <= 15; s++)
            {
                Vector3 q = q0 + dirs[i] * s;
                int x = Mathf.FloorToInt(q.x), y = Mathf.FloorToInt(q.y), z = Mathf.FloorToInt(q.z);
                byte v = Solid(x, y, z) ? cell[Index(x, y, z)] : (byte)0;
                if (v == 0 || Leaf(v)) { span[i] = s * H; w.free++; break; }
                if (CoreOf(v) != w.main) { span[i] = s * H; break; }
            }
        }
        w.span0 = span[0]; w.span1 = span[1]; w.span2 = span[2]; w.span3 = span[3];
        return true;
    }

    // knock out what failed: every cube from `from` to `to` (m) deep along `into` from `at`, within a radius going from
    // r0 at the front to r1 at the back (a punched cone, a panel, a crushed crater). Its pieces fly off at `fly` (m/s,
    // world). Returns how many cubes went, and their mass (kg).
    public int Breakout(Vector3 at, Vector3 into, float r0, float r1, float from, float to, Vector3 fly, out float kg)
    {
        kg = 0f;
        Vector3 p = transform.InverseTransformPoint(at) / H, d = transform.InverseTransformDirection(into).normalized;
        float R = Mathf.Max(r0, r1) / H + 1f, T = to / H + 1f, reach = R + T;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(p.x - reach)), x1 = Mathf.Min(nx - 1, Mathf.CeilToInt(p.x + reach));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(p.y - reach)), y1 = Mathf.Min(ny - 1, Mathf.CeilToInt(p.y + reach));
        int z0 = Mathf.Max(0, Mathf.FloorToInt(p.z - reach)), z1 = Mathf.Min(nz - 1, Mathf.CeilToInt(p.z + reach));
        removed.Clear();
        int gone = 0; float dustAmt = 0f, sparkAmt = 0f; Color dustCol = default, debrisCol = colour;
        float seed = at.x * 3.1f + at.z * 1.7f, depth = Mathf.Max(to, H);
        for (int z = z0; z <= z1; z++)
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = Index(x, y, z);
                    byte v = cell[i];
                    if (v == 0) continue;
                    Vector3 c = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) - p;
                    float t = Vector3.Dot(c, d) * H;
                    if (t < from - H * 0.5f || t > to + H * 0.5f) continue;
                    float side = (c - d * Vector3.Dot(c, d)).magnitude * H;
                    float r = Mathf.Lerp(r0, r1, Mathf.Clamp01(t / depth));
                    float ragged = 0.85f + 0.3f * Mathf.PerlinNoise(x * 0.61f + seed, y * 0.53f + z * 0.47f);   // (cracks aren't circles)
                    if (side > Mathf.Max(r * ragged, H * 0.5f)) continue;
                    var mp = Matter.Of(matter[v]); dustAmt += mp.dust; sparkAmt += mp.sparks; if (mp.dust > 0.05f) dustCol = mp.dustColour;
                    debrisCol = CoreColourOf(v);
                    kg += mp.density * H * H * H;
                    if (IsGlass(v)) { Shatter(i); continue; }
                    cell[i] = 0; Scar(i); gone++; Lost(1); removed.Add(i);
                    chunkDirty[(z / ck * cy + y / ck) * cx + x / ck] = true;
                }
        if (gone == 0 && removed.Count == 0) return 0;
        Matter.Burst(at, -into, dustCol, dustAmt * 0.4f, sparkAmt * 0.4f, Mathf.Max(r0, r1));
        int bits = Mathf.Min(14, 1 + gone / 6);
        for (int k = 0; k < bits; k++)
        {
            Vector3 o = Random.insideUnitSphere * 0.5f; float sz = Random.Range(0.06f, 0.18f);
            HumanDebris.Wood(at + into * Random.Range(0f, to) + o * Mathf.Max(r0, r1), fly + Random.insideUnitSphere * 2f + Vector3.up, new Vector3(sz, sz * 0.8f, sz), Random.rotation, debrisCol * 0.9f);
        }
        Settle();
        BloodFX.ClearNear(at, Mathf.Max(r0, r1));
        return gone;
    }

    // ------------------------------------------------------------------ one block's mesh and boxes
    static readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
    static readonly List<Color32> C = new List<Color32>();   // (4 bytes a corner, not 16: a tower's mesh is big)
    static readonly List<Vector2> U = new List<Vector2>();
    // (each corner's material, Matter.M, and where its block sits in the object, for the shader's look: its third uv.
    // With the block's place the patterns run on across blocks without a seam, and move with a loose piece)
    static readonly List<Vector4> MU = new List<Vector4>(); static float quadMat; static Vector3 quadOff;
    static readonly List<int> T = new List<int>(), TG = new List<int>();   // (TG: the glass faces, the second submesh)
    static readonly int[] mask = new int[Chunk * Chunk];

    void Rebuild(int ci)
    {
        chunkDirty[ci] = false;
        int bx = (ci % cx) * ck, by = ((ci / cx) % cy) * ck, bz = (ci / (cx * cy)) * ck;
        int ex = Mathf.Min(ck, nx - bx), ey = Mathf.Min(ck, ny - by), ez = Mathf.Min(ck, nz - bz);
        V.Clear(); N.Clear(); C.Clear(); T.Clear(); TG.Clear(); MU.Clear(); quadMat = 0f; quadOff = new Vector3(bx, by, bz) * H;
        if (traced) { using (PerfLog.Section("City: a traced block (cubes to the graphics card, collision boxes)")) RebuildTraced(ci, bx, by, bz, ex, ey, ez); return; }
        EnsureChunk(ci);
        // faces, merged: for each of the 6 directions, slice by slice
        int[] size = { ex, ey, ez };
        for (int d = 0; d < 3; d++)
        {
            int u = (d + 1) % 3, w = (d + 2) % 3;
            for (int back = 0; back < 2; back++)
            {
                int dir = back == 0 ? 1 : -1;
                for (int s = 0; s < size[d]; s++)
                {
                    // which faces show in this slice (1 the outside surface, 2 broken inside)
                    for (int j = 0; j < size[w]; j++)
                        for (int i = 0; i < size[u]; i++)
                        {
                            int x = bx + (d == 0 ? s : d == 1 ? j : i), y = by + (d == 0 ? i : d == 1 ? s : j), z = bz + (d == 0 ? j : d == 1 ? i : s);
                            // which faces show: the cube's value (its colour) times two, plus one where it's broken
                            int m = 0, v = cell[Index(x, y, z)];
                            if (v != 0)
                            {
                                int ax = x + (d == 0 ? dir : 0), ay = y + (d == 1 ? dir : 0), az = z + (d == 2 ? dir : 0);
                                bool outOfBox = ax < 0 || ay < 0 || az < 0 || ax >= nx || ay >= ny || az >= nz;
                                if (outOfBox) m = v * 2;
                                else
                                {
                                    int ai = Index(ax, ay, az), nv = cell[ai];
                                    if (nv == 0) m = v * 2 + (scar != null && scar.Contains(ai) ? 1 : palette == null ? 1 : 0);
                                    // glass: the cubes beside it show through it (their faces toward it are drawn); glass
                                    // itself shows only toward the open air
                                    else if (IsGlass(nv) && !IsGlass(v)) m = v * 2;
                                    // through the leaves you see in: wood next to leaves shows, and inside a clump a layer
                                    // of leaf faces every other cube (facing up the axis), holes and all (every cube
                                    // would be many more faces for little more to see)
                                    else if (Leaf(nv) && (!Leaf(v) || (dir > 0 && ((d == 0 ? x : d == 1 ? y : z) & 1) == 0))) m = v * 2;
                                }
                            }
                            mask[j * Chunk + i] = m;
                        }
                    // merged into rectangles
                    for (int j = 0; j < size[w]; j++)
                        for (int i = 0; i < size[u];)
                        {
                            int m = mask[j * Chunk + i];
                            if (m == 0) { i++; continue; }
                            int wdt = 1; while (i + wdt < size[u] && mask[j * Chunk + i + wdt] == m) wdt++;
                            int hgt = 1; bool ok = true;
                            while (j + hgt < size[w] && ok)
                            {
                                for (int k = 0; k < wdt; k++) if (mask[(j + hgt) * Chunk + i + k] != m) { ok = false; break; }
                                if (ok) hgt++;
                            }
                            for (int a = 0; a < hgt; a++) for (int k = 0; k < wdt; k++) mask[(j + a) * Chunk + i + k] = 0;
                            Vector3 o = Vector3.zero; o[d] = (s + (dir > 0 ? 1 : 0)) * H; o[u] = i * H; o[w] = j * H;
                            Vector3 du = Vector3.zero; du[u] = wdt * H;
                            Vector3 dw = Vector3.zero; dw[w] = hgt * H;
                            Vector3 n = Vector3.zero; n[d] = dir;
                            bool opened = (m & 1) != 0;   // (a face damage opened shows the core, an untouched one the finish)
                            Color fc = opened ? CoreColourOf((byte)(m >> 1)) : ColourOf((byte)(m >> 1));
                            if (opened) { fc *= coreCol != null ? 0.92f : 0.78f; fc.a = colour.a; }
                            if (Leaf(m >> 1)) fc.a = 0.5f;   // (alpha 0.5 tells the shader it's leaves)
                            bool glassFace = IsGlass(m >> 1);
                            quadMat = (float)(opened || finishM == null ? matter[m >> 1] : finishM[m >> 1]);
                            if (glassFace) o[d] -= dir * glassInset;   // (a pane thinner than its cube: its faces pulled in toward the middle)
                            Quad(o, o + du, o + du + dw, o + dw, n, fc, glassFace ? TG : T);
                            i += wdt;
                        }
                }
            }
        }
        var mesh = chunkMesh[ci].sharedMesh;
        if (frozen && !mesh.isReadable) { var old = mesh; mesh = new Mesh { name = old.name }; chunkMesh[ci].sharedMesh = mesh; Destroy(old); }
        mesh.Clear();
        mesh.indexFormat = V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetColors(C); mesh.SetUVs(2, MU);
        if (glassV != 0) { mesh.subMeshCount = 2; mesh.SetTriangles(T, 0); mesh.SetTriangles(TG, 1); }
        else mesh.SetTriangles(T, 0);
        if (sways) { U.Clear(); var u = new Vector2(swayY, 1f); for (int i = 0; i < V.Count; i++) U.Add(u); mesh.SetUVs(1, U); }
        mesh.RecalculateBounds();
        int boxes = solid ? Boxes(ci, bx, by, bz, ex, ey, ez) : 0;
        if (frozen)
        {
            mesh.UploadMeshData(true);
            int bytes = V.Count * 36 + (T.Count + TG.Count) * (V.Count > 65000 ? 4 : 2) + boxes * 400;
            meshBytes += bytes - chunkBytes[ci]; chunkBytes[ci] = bytes;
        }
    }

    // a traced block: its cubes copied to a 3D texture (only the box round what's in it), and that box to draw
    void RebuildTraced(int ci, int bx, int by, int bz, int ex, int ey, int ez)
    {
        if (dmgAny != null && dmgAny[ci] && chunkTex[ci] != null && chunkTex[ci].isReadable) { PatchTraced(ci, bx, by, bz, ex, ey, ez); return; }
        if (dmgAny != null) dmgAny[ci] = false;
        // the box round its cubes and its knocked-out spots (the faces beside those are drawn broken)
        int x0 = ex, y0 = ey, z0 = ez, x1 = -1, y1 = -1, z1 = -1;
        byte[] made = null;
        if (preTex != null)
        {
            int j = ci * 6; x0 = preTexBox[j]; y0 = preTexBox[j + 1]; z0 = preTexBox[j + 2]; x1 = preTexBox[j + 3]; y1 = preTexBox[j + 4]; z1 = preTexBox[j + 5];
            made = preTex[ci]; preTex[ci] = null;
        }
        else
        for (int z = 0; z < ez; z++)
            for (int y = 0; y < ey; y++)
            {
                int row = Index(bx, by + y, bz + z);
                for (int x = 0; x < ex; x++)
                {
                    if (cell[row + x] == 0 && (scar == null || !scar.Contains(row + x))) continue;
                    if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; if (z < z0) z0 = z; if (z > z1) z1 = z;
                }
            }
        chunkEmpty[ci] = x1 < 0;
        if (x1 < 0 && chunkT[ci] == null) { meshBytes -= chunkBytes[ci]; chunkBytes[ci] = 0; return; }   // (nothing here: no object at all)
        EnsureChunk(ci);
        var mr = chunkMR[ci]; var mesh = chunkMesh[ci].sharedMesh;
        if (chunkTex[ci] != null) { Destroy(chunkTex[ci]); chunkTex[ci] = null; }
        int bytes = 0;
        if (x1 < 0) { mesh.Clear(); mr.enabled = false; }
        else
        {
            int sx = x1 - x0 + 1, sy = y1 - y0 + 1, sz = z1 - z0 + 1;
            var tex = new Texture3D(sx, sy, sz, TextureFormat.R8, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = name + " cubes" };
            var data = tex.GetPixelData<byte>(0);   // (written straight into the texture: no garbage)
            if (made != null) data.CopyFrom(made);
            else
            {
            int k = 0;
            for (int z = z0; z <= z1; z++)
                for (int y = y0; y <= y1; y++)
                {
                    int row = Index(bx, by + y, bz + z);
                    for (int x = x0; x <= x1; x++, k++)
                    {
                        byte c = cell[row + x];
                        data[k] = c != 0 ? c : scar != null && scar.Contains(row + x) ? (byte)255 : (byte)0;
                    }
                }
            }
            tex.Apply(false, false);   // (kept readable: after a hit only the changed cubes are written again, PatchTraced)
            chunkTex[ci] = tex;
            bytes = data.Length;
            // its box (the same for the glass, the second material)
            Vector3 a = new Vector3(x0, y0, z0) * H, b = new Vector3(x1 + 1, y1 + 1, z1 + 1) * H;
            Color c0 = Color.white;
            Quad(new Vector3(a.x, a.y, a.z), new Vector3(a.x, b.y, a.z), new Vector3(b.x, b.y, a.z), new Vector3(b.x, a.y, a.z), Vector3.back, c0);
            Quad(new Vector3(a.x, a.y, b.z), new Vector3(a.x, b.y, b.z), new Vector3(b.x, b.y, b.z), new Vector3(b.x, a.y, b.z), Vector3.forward, c0);
            Quad(new Vector3(a.x, a.y, a.z), new Vector3(a.x, a.y, b.z), new Vector3(a.x, b.y, b.z), new Vector3(a.x, b.y, a.z), Vector3.left, c0);
            Quad(new Vector3(b.x, a.y, a.z), new Vector3(b.x, a.y, b.z), new Vector3(b.x, b.y, b.z), new Vector3(b.x, b.y, a.z), Vector3.right, c0);
            Quad(new Vector3(a.x, a.y, a.z), new Vector3(a.x, a.y, b.z), new Vector3(b.x, a.y, b.z), new Vector3(b.x, a.y, a.z), Vector3.down, c0);
            Quad(new Vector3(a.x, b.y, a.z), new Vector3(a.x, b.y, b.z), new Vector3(b.x, b.y, b.z), new Vector3(b.x, b.y, a.z), Vector3.up, c0);
            mesh.Clear();
            mesh.SetVertices(V); mesh.SetNormals(N);
            if (glassV != 0) { mesh.subMeshCount = 2; mesh.SetTriangles(T, 0); mesh.SetTriangles(T, 1); }
            else mesh.SetTriangles(T, 0);
            mesh.RecalculateBounds();
            traceProps ??= new MaterialPropertyBlock();
            traceProps.Clear();
            traceProps.SetTexture("_Vox", tex); traceProps.SetTexture("_Pal", palTex);
            traceProps.SetVector("_VoxMin", new Vector4(x0, y0, z0, 0f)); traceProps.SetVector("_VoxMax", new Vector4(x1 + 1, y1 + 1, z1 + 1, 0f));
            traceProps.SetVector("_VoxInfo", new Vector4(glassV, leafFrom, glassInset / H, glassV != 0 ? 1f : 0f));
            mr.SetPropertyBlock(traceProps);
            if (pumpAt < 0) mr.enabled = true;   // (still being made: shown with the rest when it's all done)
        }
        int ib = ci * 6; chunkBox[ib] = x0; chunkBox[ib + 1] = y0; chunkBox[ib + 2] = z0; chunkBox[ib + 3] = x1 + 1; chunkBox[ib + 4] = y1 + 1; chunkBox[ib + 5] = z1 + 1;
        int boxes = 0;
        if (solid && bubbly) using (PerfLog.Section("City: a traced block's collision boxes")) boxes = PlanBlock(ci, bx, by, bz, ex, ey, ez);
        else if (solid) using (PerfLog.Section("City: a traced block's collision boxes")) boxes = Boxes(ci, bx, by, bz, ex, ey, ez);
        bytes += boxes * 400;
        meshBytes += bytes - chunkBytes[ci]; chunkBytes[ci] = bytes;
    }

    // a traced block after a hit: only what changed. Its texture's cubes in the hit area are written again (a cube
    // that was there and isn't any more becomes a knocked-out spot, so the faces beside it show broken: no lookups),
    // and only the collision boxes that touched the hit area are worked out again. (Before: the whole 64-cube block,
    // every time, which was most of a frame while smashing through buildings.)
    void PatchTraced(int ci, int bx, int by, int bz, int ex, int ey, int ez)
    {
        dmgAny[ci] = false;
        int j = ci * 6, ib = ci * 6;
        // the texture covers the box it was made for (what's knocked out was inside it)
        int x0 = chunkBox[ib], y0 = chunkBox[ib + 1], z0 = chunkBox[ib + 2], sx = chunkBox[ib + 3] - x0, sy = chunkBox[ib + 4] - y0;
        int rx0 = Mathf.Max(dmg[j], x0), ry0 = Mathf.Max(dmg[j + 1], y0), rz0 = Mathf.Max(dmg[j + 2], z0);
        int rx1 = Mathf.Min(dmg[j + 3], chunkBox[ib + 3] - 1), ry1 = Mathf.Min(dmg[j + 4], chunkBox[ib + 4] - 1), rz1 = Mathf.Min(dmg[j + 5], chunkBox[ib + 5] - 1);
        var tex = chunkTex[ci];
        var data = tex.GetPixelData<byte>(0);
        for (int z = rz0; z <= rz1; z++)
            for (int y = ry0; y <= ry1; y++)
            {
                int row = Index(bx, by + y, bz + z), t = ((z - z0) * sy + (y - y0)) * sx - x0;
                for (int x = rx0; x <= rx1; x++)
                {
                    byte c = cell[row + x];
                    if (c != 0) data[t + x] = c;
                    else if (data[t + x] != 0) data[t + x] = 255;   // (it was there: knocked out)
                }
            }
        tex.Apply(false, false);
        if (solid && bubbly) using (PerfLog.Section("City: a traced block's collision boxes")) PatchBoxes(ci, bx, by, bz, ex, ey, ez, dmg[j], dmg[j + 1], dmg[j + 2], dmg[j + 3], dmg[j + 4], dmg[j + 5]);
        else if (solid) using (PerfLog.Section("City: a traced block's collision boxes")) Boxes(ci, bx, by, bz, ex, ey, ez);
    }

    // the boxes that touched the hit area (block cubes, inclusive) go; the solid cubes they covered, less what the other
    // boxes still cover, get new boxes
    static readonly List<int> keep = new List<int>();
    void PatchBoxes(int ci, int bx, int by, int bz, int ex, int ey, int ez, int hx0, int hy0, int hz0, int hx1, int hy1, int hz1)
    {
        var bs = blockBoxes[ci];
        if (bs == null) { PlanBlock(ci, bx, by, bz, ex, ey, ez); return; }
        keep.Clear();
        int ux0 = int.MaxValue, uy0 = int.MaxValue, uz0 = int.MaxValue, ux1 = -1, uy1 = -1, uz1 = -1;
        for (int q = 0; q < bs.Length; q += 6)
        {
            bool touch = bs[q] <= hx1 && bs[q] + bs[q + 3] > hx0 && bs[q + 1] <= hy1 && bs[q + 1] + bs[q + 4] > hy0 && bs[q + 2] <= hz1 && bs[q + 2] + bs[q + 5] > hz0;
            if (!touch) { for (int k = 0; k < 6; k++) keep.Add(bs[q + k]); continue; }
            ux0 = Mathf.Min(ux0, bs[q]); uy0 = Mathf.Min(uy0, bs[q + 1]); uz0 = Mathf.Min(uz0, bs[q + 2]);
            ux1 = Mathf.Max(ux1, bs[q] + bs[q + 3]); uy1 = Mathf.Max(uy1, bs[q + 1] + bs[q + 4]); uz1 = Mathf.Max(uz1, bs[q + 2] + bs[q + 5]);
        }
        if (ux1 < 0) return;   // (nothing that collides was there: leaves)
        int uw = ux1 - ux0, uh = uy1 - uy0, ud = uz1 - uz0;
        if (open.Length < uw * uh * ud) open = new bool[uw * uh * ud];
        FillOpen(cell, nx, ny, leafFrom, bx + ux0, by + uy0, bz + uz0, uw, uh, ud, open);
        // what the boxes kept still cover isn't to be boxed again
        int sxz = uw * ud;
        for (int q = 0; q < keep.Count; q += 6)
        {
            int ax0 = Mathf.Max(keep[q], ux0), ay0 = Mathf.Max(keep[q + 1], uy0), az0 = Mathf.Max(keep[q + 2], uz0);
            int ax1 = Mathf.Min(keep[q] + keep[q + 3], ux1), ay1 = Mathf.Min(keep[q + 1] + keep[q + 4], uy1), az1 = Mathf.Min(keep[q + 2] + keep[q + 5], uz1);
            for (int y = ay0; y < ay1; y++) for (int z = az0; z < az1; z++) for (int x = ax0; x < ax1; x++) open[(y - uy0) * sxz + (z - uz0) * uw + (x - ux0)] = false;
        }
        Greedy(open, uw, uh, ud, keep, ux0, uy0, uz0);
        SetBlockBoxes(ci, keep.ToArray());
        CollisionBubbles.Again(this);
    }

    // the camera inside a traced block's box (or nearly): that block drawn from its far faces (VOX_INSIDE), so the
    // view through it is covered. Called each frame with the camera's position (CityBuildings).
    static readonly List<(VoxelWorld v, int ci)> insideNow = new List<(VoxelWorld, int)>(), insideNext = new List<(VoxelWorld, int)>();
    // glass nearer the camera than this (m) is see-through, with the rooms behind it drawn plainly; further off it's
    // solid dark glass (VoxelTrace), and Cull counts it as a wall, so what's behind it isn't drawn
    public static float GlassNear = 10f;
    public static void Watch(Vector3 cam)
    {
        Shader.SetGlobalFloat("_HL_GlassNear", GlassNear);
        insideNext.Clear();
        const float m = 3f;   // (cubes: 0.6 m, more than the near plane)
        foreach (var v in All)
        {
            if (v == null || !v.traced) continue;
            Vector3 p = (cam - v.transform.position) / H;
            if (p.x < -m || p.y < -m || p.z < -m || p.x > v.nx + m || p.y > v.ny + m || p.z > v.nz + m) continue;
            int K = v.ck;
            int ax = Mathf.Clamp(Mathf.FloorToInt((p.x - m) / K), 0, v.cx - 1), bxx = Mathf.Clamp(Mathf.FloorToInt((p.x + m) / K), 0, v.cx - 1);
            int ay = Mathf.Clamp(Mathf.FloorToInt((p.y - m) / K), 0, v.cy - 1), byy = Mathf.Clamp(Mathf.FloorToInt((p.y + m) / K), 0, v.cy - 1);
            int az = Mathf.Clamp(Mathf.FloorToInt((p.z - m) / K), 0, v.cz - 1), bzz = Mathf.Clamp(Mathf.FloorToInt((p.z + m) / K), 0, v.cz - 1);
            for (int z = az; z <= bzz; z++)
                for (int y = ay; y <= byy; y++)
                    for (int x = ax; x <= bxx; x++)
                    {
                        int ci = (z * v.cy + y) * v.cx + x;
                        if (v.chunkEmpty[ci] || v.chunkMR[ci] == null) continue;
                        int ib = ci * 6; float ox = x * K, oy = y * K, oz = z * K;
                        if (p.x < ox + v.chunkBox[ib] - m || p.y < oy + v.chunkBox[ib + 1] - m || p.z < oz + v.chunkBox[ib + 2] - m) continue;
                        if (p.x > ox + v.chunkBox[ib + 3] + m || p.y > oy + v.chunkBox[ib + 4] + m || p.z > oz + v.chunkBox[ib + 5] + m) continue;
                        insideNext.Add((v, ci));
                    }
        }
        foreach (var e in insideNow) if (e.v != null && !insideNext.Contains(e)) e.v.SetInside(e.ci, false);
        foreach (var e in insideNext) if (!insideNow.Contains(e)) e.v.SetInside(e.ci, true);
        insideNow.Clear(); insideNow.AddRange(insideNext);
    }
    void SetInside(int ci, bool on)
    {
        var mr = chunkMR[ci]; if (mr == null) return;
        var mats = mr.sharedMaterials;
        mats[0] = on ? traceInMat : traceMat;
        mr.sharedMaterials = mats;
    }

    // the fewest boxes that fill the block's cubes (worked out ahead for a new traced building, PlanBoxes; here after a
    // hit, or for everything else)
    int[][] preBoxes;
    int[] preTexBox; byte[][] preTex;   // (each block's texture bytes, made ahead on the worker: only good till the first hit)
    static bool[] open = new bool[Chunk * Chunk * Chunk];
    static readonly List<int> found = new List<int>();
    int Boxes(int ci, int bx, int by, int bz, int ex, int ey, int ez)
    {
        var list = chunkBoxes[ci]; int used = 0;
        if (chunkT[ci] == null) return 0;
        int[] bs;
        if (preBoxes != null && preBoxes[ci] != null) { bs = preBoxes[ci]; preBoxes[ci] = null; }   // (only good once: a hit changes the cubes)
        else
        {
            if (open.Length < ex * ey * ez) open = new bool[ex * ey * ez];
            found.Clear();
            FindBoxes(cell, nx, ny, leafFrom, bx, by, bz, ex, ey, ez, open, found);
            bs = null;
        }
        int count = bs != null ? bs.Length / 6 : found.Count / 6;
        for (int q = 0; q < count; q++)
        {
            int j = q * 6;
            int x, y, z, w, h, d;
            if (bs != null) { x = bs[j]; y = bs[j + 1]; z = bs[j + 2]; w = bs[j + 3]; h = bs[j + 4]; d = bs[j + 5]; }
            else { x = found[j]; y = found[j + 1]; z = found[j + 2]; w = found[j + 3]; h = found[j + 4]; d = found[j + 5]; }
            BoxCollider box;
            if (used < list.Count) box = list[used]; else { box = chunkT[ci].gameObject.AddComponent<BoxCollider>(); list.Add(box); }
            box.enabled = true;
            box.center = new Vector3(x + w * 0.5f, y + h * 0.5f, z + d * 0.5f) * H;
            box.size = new Vector3(w, h, d) * H;
            used++;
        }
        for (int i = used; i < list.Count; i++) list[i].enabled = false;
        return used;
    }

    // the greedy search: a copy of the block (which cubes are solid and not yet in a box, one flag each), then boxes grown
    // along x, z, y from each free cube in turn. Plain array work: safe on any thread
    static void FindBoxes(byte[] cell, int nx, int ny, byte leafFrom, int bx, int by, int bz, int ex, int ey, int ez, bool[] open, List<int> into)
    {
        FillOpen(cell, nx, ny, leafFrom, bx, by, bz, ex, ey, ez, open);
        Greedy(open, ex, ey, ez, into, 0, 0, 0);
    }
    // which cubes of a region (cubes, from bx, by, bz) collide: one flag each, y, then z, then x
    static void FillOpen(byte[] cell, int nx, int ny, byte leafFrom, int bx, int by, int bz, int ex, int ey, int ez, bool[] open)
    {
        int sxz = ex * ez;
        for (int y = 0; y < ey; y++)
            for (int z = 0; z < ez; z++)
            {
                int row = ((bz + z) * ny + by + y) * nx + bx, o = y * sxz + z * ex;
                for (int x = 0; x < ex; x++) { int c = cell[row + x]; open[o + x] = c != 0 && !(leafFrom != 0 && c >= leafFrom); }
            }
    }
    // boxes grown along x, z, y from each free flag in turn (ox, oy, oz added to what's written)
    static void Greedy(bool[] open, int ex, int ey, int ez, List<int> into, int ox, int oy, int oz)
    {
        int sxz = ex * ez;
        for (int y = 0; y < ey; y++)
            for (int z = 0; z < ez; z++)
                for (int x = 0; x < ex; x++)
                {
                    int i0 = y * sxz + z * ex + x;
                    if (!open[i0]) continue;
                    int w = 1; while (x + w < ex && open[i0 + w]) w++;
                    int d = 1; bool ok = true;
                    while (z + d < ez && ok) { int r = i0 + d * ex; for (int k = 0; k < w; k++) if (!open[r + k]) { ok = false; break; } if (ok) d++; }
                    int h = 1; ok = true;
                    while (y + h < ey && ok)
                    {
                        for (int a = 0; a < d && ok; a++) { int r = i0 + h * sxz + a * ex; for (int k = 0; k < w; k++) if (!open[r + k]) { ok = false; break; } }
                        if (ok) h++;
                    }
                    for (int b = 0; b < h; b++) for (int a = 0; a < d; a++) { int r = i0 + b * sxz + a * ex; for (int k = 0; k < w; k++) open[r + k] = false; }
                    into.Add(x + ox); into.Add(y + oy); into.Add(z + oz); into.Add(w); into.Add(h); into.Add(d);
                }
    }

    static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color col) => Quad(a, b, c, d, n, col, T);
    static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color col, List<int> into)
    {
        int s = V.Count;
        V.Add(a); V.Add(b); V.Add(c); V.Add(d);
        for (int i = 0; i < 4; i++) { N.Add(n); C.Add(col); MU.Add(new Vector4(quadMat, quadOff.x, quadOff.y, quadOff.z)); }
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) >= 0f) { into.Add(s); into.Add(s + 1); into.Add(s + 2); into.Add(s); into.Add(s + 2); into.Add(s + 3); }
        else { into.Add(s); into.Add(s + 2); into.Add(s + 1); into.Add(s); into.Add(s + 3); into.Add(s + 2); }
    }
}

// on each block: passes hard hits to its voxel object
public class VoxelHit : MonoBehaviour
{
    public VoxelWorld world;
    void OnCollisionEnter(Collision c) { if (world != null) world.Struck(c); }
}
