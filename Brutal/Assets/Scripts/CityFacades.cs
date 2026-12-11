// FACADES: the outside of every city building, made from its seed and what it's for (CityMap.Role, Form, Facade),
// on the worker thread with the rest of its cubes (CityBuildings.Shape.Building). Plan coordinates as in CityInteriors.
//  - Its shape from above, storey by storey (Rects): a plain block, an L, a U open to the street, a T, a courtyard,
//    a block with its front corners cut, a podium with a tower set back on it, a tower stepping in every few storeys,
//    a tower tapering as it rises. The back stays straight (the stairs go there).
//  - Depth: walls two cubes thick (40 cm), floors two cubes thick; the outside of the wall in its colour, the inside
//    plaster. Windows sit in the inner cube, so each has a 20 cm reveal; real glass (see-through, VoxelWorld).
//  - Styles: Curtain (all glass, thin mullions, a band at each floor), Punched (windows in a wall, pilasters standing
//    out between them, sills and a cornice at each floor), Ribbon (long bands of window), Brick (small windows, white
//    sills and lintels, stone quoins on the corners and a stone base).
//  - The ground floor by role: shop fronts of big glass for shops, restaurants, the bank, lobbies; a fire station's
//    garage doors; a warehouse's roller doors. The street door with its frame, a canopy over it, and a sign above it
//    for the public buildings (HOSPITAL, POLICE, FIRE, SCHOOL, BANK, MARKET, HOTEL, CAFE, SHOP, STORE).
//  - Balconies (flats, hotels, some shops and houses): a slab out from the wall with a glass railing, a glass door to it.
//    Awnings over shop fronts, striped. Terraces where a tower steps in, with a low wall round them.
//  - Roofs: flat with a parapet and a cornice; pitched tiles on houses; a factory's sawtooth with glass on its steep
//    sides and a chimney; helipads (a hospital's has a red cross), machinery.
using System.Collections.Generic;
using UnityEngine;
using R = CityInteriors.Rect;

public static class CityFacades
{
    public const int Margin = 2;   // cubes left round the outline for what stands out from it (pilasters, balconies, signs)
    const byte Wall = CityInteriors.Wall, Trim = CityInteriors.Trim, Glass = CityInteriors.Glass, RoofV = CityInteriors.RoofV, Plaster = CityInteriors.Plaster,
        Dark = CityInteriors.Dark, Base = CityInteriors.Base, Accent = CityInteriors.Accent, White = CityInteriors.White, Machine = CityInteriors.Machine,
        Tile = CityInteriors.Tile, Helipad = CityInteriors.Helipad, SignBoard = CityInteriors.SignBoard, SignText = CityInteriors.SignText, Steel = CityInteriors.Steel, Red = CityInteriors.Red;

    // ------------------------------------------------------------------ its shape, storey by storey
    public static void Rects(CityMap.Building b, CityMap.Form form, int U, int D, int s, int n, List<R> into)
    {
        into.Clear();
        int m = Margin, u0 = m, u1 = U - 1 - m, w0 = m, w1 = D - 1 - m, wd = u1 - u0 + 1, dd = w1 - w0 + 1;
        switch (form)
        {
            case CityMap.Form.L:
            {
                int legW = wd * 45 / 100;
                into.Add(new R(u0, w0 + dd * 45 / 100, u1, w1));
                into.Add(b.formA == 0 ? new R(u0, w0, u0 + legW, w1) : new R(u1 - legW, w0, u1, w1));
                break;
            }
            case CityMap.Form.U:
            {
                int legW = Mathf.Max(20, wd * 28 / 100);
                into.Add(new R(u0, w0 + dd * 40 / 100, u1, w1));
                into.Add(new R(u0, w0, u0 + legW, w1)); into.Add(new R(u1 - legW, w0, u1, w1));
                break;
            }
            case CityMap.Form.T:
                into.Add(new R(u0, w0 + dd / 2, u1, w1));
                into.Add(new R(u0 + wd / 4, w0, u1 - wd / 4, w1));
                break;
            case CityMap.Form.Courtyard:
            {
                int t = 18, tb = 46;
                if (wd < 2 * t + 12 || dd < t + tb + 12) { into.Add(new R(u0, w0, u1, w1)); break; }
                into.Add(new R(u0, w1 - tb + 1, u1, w1)); into.Add(new R(u0, w0, u1, w0 + t - 1));
                into.Add(new R(u0, w0, u0 + t - 1, w1)); into.Add(new R(u1 - t + 1, w0, u1, w1));
                break;
            }
            case CityMap.Form.Podium:
                if (s < Mathf.Max(1, b.formB)) into.Add(new R(u0, w0, u1, w1));
                else into.Add(new R(u0 + wd * 18 / 100, w0 + dd * 28 / 100, u1 - wd * 18 / 100, w1));
                break;
            case CityMap.Form.Stepped: case CityMap.Form.Tapered:
            {
                int maxIns = Mathf.Max(0, Mathf.Min((wd - 44) / 2, dd - 56));
                int ins = form == CityMap.Form.Stepped ? Mathf.Min(maxIns, s / Mathf.Max(2, b.formB) * 5) : n > 1 ? maxIns * s / (n - 1) : 0;
                into.Add(new R(u0 + ins, w0 + ins, u1 - ins, w1));
                break;
            }
            default: into.Add(new R(u0, w0, u1, w1)); break;   // Box, Chamfer (its corners are cut when it's drawn)
        }
    }

    static bool RectForm(CityMap.Form f) => f <= CityMap.Form.Tapered;

    // the outline of storey s, as cubes (the rectangle forms from Rects; the towers' shapes worked out cube by cube)
    [System.ThreadStatic] static CityMap.Building lastShapeB; [System.ThreadStatic] static ulong lastShapeKey; [System.ThreadStatic] static bool[] lastShape;
    [System.ThreadStatic] static bool[] realGrid; [System.ThreadStatic] static List<float> realCross;
    // one part's rings (even-odd, as CityMap.InsideReal) into a building's grid of 0.2 m cubes (x0, z0: its corner), added
    // to what's there: a cube is in when its middle is
    static void FillRings(Vector2[][] rings, float x0, float z0, int nx, int nz, bool[] grid)
    {
        realCross ??= new List<float>();
        for (int z = 0; z < nz; z++)
        {
            float zc = z0 + (z + 0.5f) * 0.2f;
            realCross.Clear();
            foreach (var p in rings)
                for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                    if ((p[i].y > zc) != (p[j].y > zc)) realCross.Add((p[j].x - p[i].x) * (zc - p[i].y) / (p[j].y - p[i].y) + p[i].x);
            if (realCross.Count < 2) continue;
            realCross.Sort();
            for (int k = 0; k + 1 < realCross.Count; k += 2)
            {
                // (in where xs[2k] <= its middle < xs[2k+1])
                int a = Mathf.Max(0, Mathf.CeilToInt((realCross[k] - x0) / 0.2f - 0.5f)), e = Mathf.Min(nx, Mathf.CeilToInt((realCross[k + 1] - x0) / 0.2f - 0.5f));
                for (int x = a; x < e; x++) grid[x + nx * z] = true;
            }
        }
    }
    public static void MaskOf(CityMap.Building b, CityMap.Form form, int U, int D, int s, int n, bool[] mk, List<R> rects)
    {
        System.Array.Clear(mk, 0, mk.Length);
        int m = Margin;
        if (form == CityMap.Form.Real && b.shape != null)
        {
            // the real map's building: its own outline at this storey's height (a tower's parts: the podium below,
            // the tower above it), cube by cube
            int nx = b.front == 0 || b.front == 2 ? U : D, nz = b.front == 0 || b.front == 2 ? D : U;
            bool ind = b.district == CityMap.District.Industry;
            float y0 = s == 0 || ind ? 0f : b.groundH + (s - 1) * b.floorH, sh = s == 0 || ind ? (ind ? b.floorH : b.groundH) : b.floorH;
            float y = y0 + sh * 0.5f;
            // (storeys standing in the same parts have the same outline: the last one's is copied, not worked out again)
            ulong key = 0; bool none = true;
            for (int i = 0; i < b.shape.Length && i < 63; i++) if (y >= b.shape[i].minH - 0.5f && y <= b.shape[i].maxH - 0.5f) { key |= 1UL << i; none = false; }
            if (none && y < 1f) key = 1UL << 63;
            if (lastShapeB == b && lastShapeKey == key && lastShape != null && lastShape.Length == mk.Length) { System.Array.Copy(lastShape, mk, mk.Length); return; }
            // the outline filled row by row (where each row of cubes crosses its edges, filled between): the same cubes
            // CityMap.InsideReal gives, without testing every cube against every edge
            if (realGrid == null || realGrid.Length < nx * nz) realGrid = new bool[nx * nz];
            System.Array.Clear(realGrid, 0, nx * nz);
            bool anyPart = false;
            foreach (var f in b.shape)
            {
                if (y < f.minH - 0.5f || y > f.maxH - 0.5f) continue;
                anyPart = true;
                FillRings(f.rings, b.x0, b.z0, nx, nz, realGrid);
            }
            if (!anyPart && b.shapeBase != null && y < 1f) FillRings(b.shapeBase.rings, b.x0, b.z0, nx, nz, realGrid);
            for (int w = m; w < D - m; w++)
                for (int u = m; u < U - m; u++)
                {
                    int x, z;
                    switch (b.front)
                    {
                        case 0: x = u; z = w; break;
                        case 2: x = nx - 1 - u; z = nz - 1 - w; break;
                        case 1: x = nx - 1 - w; z = u; break;
                        default: x = w; z = nz - 1 - u; break;
                    }
                    mk[w * U + u] = realGrid[x + nx * z];
                }
            lastShapeB = b; lastShapeKey = key;
            if (lastShape == null || lastShape.Length != mk.Length) lastShape = new bool[mk.Length];
            System.Array.Copy(mk, lastShape, mk.Length);
            return;
        }
        if (RectForm(form))
        {
            Rects(b, form, U, D, s, n, rects);
            foreach (var r in rects) for (int w = r.w0; w <= r.w1; w++) for (int u = r.u0; u <= r.u1; u++) mk[w * U + u] = true;
            if (form == CityMap.Form.Chamfer)
            {
                int c = Mathf.Min(U, D) * 22 / 100;
                for (int w = 0; w < D; w++) for (int u = 0; u < U; u++)
                    if ((u - m) + (w - m) < c || (U - 1 - m - u) + (w - m) < c) mk[w * U + u] = false;
            }
            return;
        }
        float cu = (U - 1) * 0.5f, cw = (D - 1) * 0.5f, hu = (U - 2 * m) * 0.5f, hw = (D - 2 * m) * 0.5f, hmin = Mathf.Min(hu, hw);
        float t = n > 1 ? s / (float)(n - 1) : 0f;
        int seed = b.seed;
        for (int w = 0; w < D; w++)
            for (int u = 0; u < U; u++)
            {
                float du = u - cu, dw = w - cw;
                bool inside = false;
                switch (form)
                {
                    case CityMap.Form.Round:
                    {
                        // a round tower (oval in a long lot)
                        float x = du / hu, z = dw / hw; inside = x * x + z * z <= 1f;
                        break;
                    }
                    case CityMap.Form.Twist:
                    {
                        // a square floor, each one turned a little more than the one under it (its corners cut a little)
                        float ang = Mathf.Deg2Rad * b.formB * t, c = Mathf.Cos(ang), sn = Mathf.Sin(ang), a = hmin * 0.7f;
                        float x = du * c + dw * sn, z = -du * sn + dw * c;
                        inside = Mathf.Abs(x) <= a && Mathf.Abs(z) <= a && Mathf.Abs(x) + Mathf.Abs(z) <= a * 1.75f;
                        break;
                    }
                    case CityMap.Form.Wave:
                    {
                        // oval floors, each turned on from the last and a little bigger or smaller (the floors seem to sway)
                        float ang = Mathf.Deg2Rad * 7f * s, c = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                        float k = 0.93f + 0.07f * Mathf.Sin(s * 0.33f + (seed & 7));
                        float x = (du * c + dw * sn) / (hmin * 0.98f * k), z = (-du * sn + dw * c) / (hmin * 0.74f * k);
                        inside = x * x + z * z <= 1f;
                        break;
                    }
                    case CityMap.Form.Bundled:
                    {
                        // nine square tubes, three by three; the outer ones stop at different heights, the middle goes to the top
                        float side = hmin * 2f / 3f;
                        int i = Mathf.Clamp(Mathf.FloorToInt((du + hmin) / side), -1, 3), j = Mathf.Clamp(Mathf.FloorToInt((dw + hmin) / side), -1, 3);
                        if (i < 0 || j < 0 || i > 2 || j > 2) break;
                        float stop = i == 1 && j == 1 ? 1.01f : 0.45f + 0.5f * Hash01(seed + i * 3 + j * 7) * ((i == 1 || j == 1) ? 1f : 0.7f);
                        inside = t <= stop;
                        break;
                    }
                    case CityMap.Form.Flared:
                    {
                        // narrow, then flaring out to a wide crown at the top (a rounded square)
                        float k = 0.6f + 0.4f * Smooth((t - 0.55f) / 0.45f);
                        float x = Mathf.Abs(du) / (hu * k), z = Mathf.Abs(dw) / (hw * k);
                        inside = x * x * x * x + z * z * z * z <= 1f;
                        break;
                    }
                    case CityMap.Form.Stacked:
                    {
                        // blocks of a few storeys each, each one shifted off the one under it
                        int blk = s / Mathf.Max(3, b.formB);
                        float ox = (Hash01(seed + blk * 13) - 0.5f) * 0.25f * hu * 2f, oz = (Hash01(seed + blk * 29 + 5) - 0.5f) * 0.25f * hw * 2f;
                        float sx = hu * (0.7f + 0.08f * Hash01(seed + blk * 41)), sz = hw * (0.7f + 0.08f * Hash01(seed + blk * 53));
                        inside = Mathf.Abs(du - ox) <= sx && Mathf.Abs(dw - oz) <= sz;
                        break;
                    }
                    case CityMap.Form.Custom:
                        inside = CityLooks.Inside(b, du, dw, hu, hw, s, n);
                        break;
                    case CityMap.Form.Tiered:
                    {
                        // three wings round a middle, each wing stepping back in turn as it rises (the middle goes on up)
                        if (du * du + dw * dw <= hmin * hmin * 0.12f) { inside = true; break; }
                        for (int k = 0; k < 3 && !inside; k++)
                        {
                            float ang = Mathf.Deg2Rad * (90f + 120f * k), ax = Mathf.Cos(ang), az = Mathf.Sin(ang);
                            float steps = Mathf.Floor(t * 7f + k * 0.34f);
                            float len = hmin * Mathf.Clamp(1f - steps * 0.13f, 0.3f, 1f), half = hmin * 0.2f;
                            float along = du * ax + dw * az, across = -du * az + dw * ax;
                            inside = along >= 0f && along <= len && Mathf.Abs(across) <= half;
                        }
                        break;
                    }
                }
                mk[w * U + u] = inside && u >= m && w >= m && u < U - m && w < D - m;
            }
    }
    static float Hash01(int k) { unchecked { uint h = (uint)k * 2654435761u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return (h & 0xFFFFFF) / 16777216f; } }
    static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    // every storey's outline, how deep into it each cube is, which way it faces, and its inside
    public static void Outline(CityInteriors.Plan p)
    {
        int n = p.n, U = p.U, D = p.D;
        p.mask = new bool[n][]; p.dist = new byte[n][]; p.norm = new byte[n][]; p.side = new byte[n][]; p.corner = new bool[n][]; p.inner = new bool[n][]; p.bound = new R[n];
        var rects = new List<R>();
        for (int s = 0; s < n; s++)
        {
            var mk = new bool[U * D];
            MaskOf(p.b, p.form, U, D, s, n, mk, rects);
            if (s > 0 && Same(mk, p.mask[s - 1]))
            {
                p.mask[s] = p.mask[s - 1]; p.dist[s] = p.dist[s - 1]; p.norm[s] = p.norm[s - 1]; p.side[s] = p.side[s - 1]; p.corner[s] = p.corner[s - 1]; p.inner[s] = p.inner[s - 1]; p.bound[s] = p.bound[s - 1];
                continue;
            }
            Analyse(p, s, mk);
        }
    }
    static bool Same(bool[] a, bool[] b) { for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }
    static bool Same(List<R> a, List<R> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (a[i].u0 != b[i].u0 || a[i].u1 != b[i].u1 || a[i].w0 != b[i].w0 || a[i].w1 != b[i].w1) return false;
        return true;
    }

    // for every cube in the outline: how many cubes to the outside each way (straight), the nearest of them (its depth
    // into the wall), the next nearest (how far along to the face's end), a corner, and the inside (the wall's
    // thickness in from the outside every way, diagonals too)
    const int FaceMin = 4;
    static int Len(int k, int i, int[] fw0, int[] fw1, int[] fu0, int[] fu1) => k == 0 ? fw0[i] : k == 1 ? fw1[i] : k == 2 ? fu0[i] : fu1[i];

    // for each cube, the length of the run it sits in of neighbours (along the face) with the same value
    static int[] Runs(int[] val, bool[] mk, int U, int D, bool alongU)
    {
        int N = U * D; var r = new int[N];
        int outer = alongU ? D : U, inner = alongU ? U : D;
        for (int o = 0; o < outer; o++)
        {
            int start = 0;
            for (int j = 1; j <= inner; j++)
            {
                int ip = alongU ? o * U + (j - 1) : (j - 1) * U + o;
                bool brk = j == inner;
                if (!brk) { int ic = alongU ? o * U + j : j * U + o; brk = !mk[ic] || !mk[ip] || val[ic] != val[ip]; }
                if (brk)
                {
                    for (int q = start; q < j; q++) r[alongU ? o * U + q : q * U + o] = j - start;
                    start = j;
                }
            }
        }
        return r;
    }

    static void Analyse(CityInteriors.Plan p, int s, bool[] mk)
    {
        int U = p.U, D = p.D, N = U * D, t = p.wallT;
        var dm = new int[N]; var dp = new int[N]; var lm = new int[N]; var lp = new int[N];   // -w, +w, -u, +u
        for (int u = 0; u < U; u++)
        {
            int run = 0; for (int w = 0; w < D; w++) { int i = w * U + u; run = mk[i] ? run + 1 : 0; dm[i] = run; }
            run = 0; for (int w = D - 1; w >= 0; w--) { int i = w * U + u; run = mk[i] ? run + 1 : 0; dp[i] = run; }
        }
        for (int w = 0; w < D; w++)
        {
            int run = 0; for (int u = 0; u < U; u++) { int i = w * U + u; run = mk[i] ? run + 1 : 0; lm[i] = run; }
            run = 0; for (int u = U - 1; u >= 0; u--) { int i = w * U + u; run = mk[i] ? run + 1 : 0; lp[i] = run; }
        }
        // the inside: in by the wall's thickness both ways along u, then of those, both ways along w
        var hok = new bool[N];
        for (int i = 0; i < N; i++) hok[i] = mk[i] && lm[i] > t && lp[i] > t;
        var vm = new int[N]; var vp = new int[N];
        for (int u = 0; u < U; u++)
        {
            int run = 0; for (int w = 0; w < D; w++) { int i = w * U + u; run = hok[i] ? run + 1 : 0; vm[i] = run; }
            run = 0; for (int w = D - 1; w >= 0; w--) { int i = w * U + u; run = hok[i] ? run + 1 : 0; vp[i] = run; }
        }
        // how long the straight face each cube sits on runs (the same depth to the outside, cube after cube): a
        // diagonal or a curve is a staircase of tiny faces, and those are not corners or face ends
        var fw0 = Runs(dm, mk, U, D, true); var fw1 = Runs(dp, mk, U, D, true); var fu0 = Runs(lm, mk, U, D, false); var fu1 = Runs(lp, mk, U, D, false);
        var dist = new byte[N]; var norm = new byte[N]; var side = new byte[N]; var corner = new bool[N]; var inner = new bool[N];
        var bd = new R(U, D, -1, -1);
        var v = new int[4];
        for (int i = 0; i < N; i++)
        {
            if (!mk[i]) continue;
            v[0] = dm[i]; v[1] = dp[i]; v[2] = lm[i]; v[3] = lp[i];
            int best = 0; for (int k = 1; k < 4; k++) if (v[k] < v[best]) best = k;
            int second = 999, sk = best; for (int k = 0; k < 4; k++) if (k != best && v[k] < second) { second = v[k]; sk = k; }
            int lb = Len(best, i, fw0, fw1, fu0, fu1), ls = Len(sk, i, fw0, fw1, fu0, fu1);
            bool straight = lb >= FaceMin && ls >= FaceMin;
            dist[i] = (byte)Mathf.Min(255, v[best]); norm[i] = (byte)best; side[i] = (byte)(lb >= FaceMin ? Mathf.Min(255, second) : 255); corner[i] = straight && second <= t + 1;
            bool inn = hok[i] && vm[i] > t && vp[i] > t;
            inner[i] = inn;
            if (inn) { int u = i % U, w = i / U; if (u < bd.u0) bd.u0 = u; if (w < bd.w0) bd.w0 = w; if (u > bd.u1) bd.u1 = u; if (w > bd.w1) bd.w1 = w; }
        }
        p.mask[s] = mk; p.dist[s] = dist; p.norm[s] = norm; p.side[s] = side; p.corner[s] = corner; p.inner[s] = inner; p.bound[s] = bd;
    }

    static readonly int[] OU = { 0, 0, -1, 1 }, OW = { -1, 1, 0, 0 };   // the way out from each facing

    // ------------------------------------------------------------------ the shell: floors, walls, windows, details
    public static void Shell(byte[] cells, CityInteriors.Plan p)
    {
        p.cells = cells; p.cur = null;
        var b = p.b; var rng = new System.Random(b.seed * 7 + 11);
        int U = p.U, D = p.D, n = p.n;
        // the window rhythm
        int bay = b.facade == CityMap.Facade.Curtain ? 6 + rng.Next(4) : b.facade == CityMap.Facade.Brick ? 8 + rng.Next(3) : 9 + rng.Next(5);
        int win = b.facade == CityMap.Facade.Brick ? 3 : Mathf.Max(3, bay - 4 - rng.Next(2));
        int t = p.wallT;
        // solid wall: some bays have no window (the same all the way up: service shafts, plain panels), the ends of a
        // face are solid for a way, a row building's sides are blank (its neighbours stand against them), shops' and
        // houses' backs are plainer
        int endSolid = b.blank > 0.3f ? 6 + rng.Next(6) : b.blank > 0.1f ? 3 + rng.Next(3) : 0;
        bool plainBack = b.role == CityMap.Role.Shop || b.role == CityMap.Role.Restaurant || b.role == CityMap.Role.Supermarket || b.role == CityMap.Role.House || b.role == CityMap.Role.Warehouse;
        // a band of coloured cladding up the front
        int stripA = b.strip ? (b.formA == 0 ? U / 4 : U * 3 / 5) : -1, stripW = 8 + rng.Next(8);
        bool storefront = b.role == CityMap.Role.Shop || b.role == CityMap.Role.Supermarket || b.role == CityMap.Role.Restaurant || b.role == CityMap.Role.Bank
            || b.role == CityMap.Role.Office || b.role == CityMap.Role.Hotel || b.role == CityMap.Role.Hospital || (b.role == CityMap.Role.Apartments && b.district == CityMap.District.Towers);
        for (int s = 0; s < n; s++)
        {
            int sb = p.Slab(s), f = sb + 1, top = p.Top(s), hh = top - f;
            var mk = p.mask[s]; var dist = p.dist[s]; var nrm = p.norm[s]; var cor = p.corner[s];
            // the floor slab (two cubes), under this storey and over the one below
            for (int i = 0; i < U * D; i++)
            {
                bool under = mk[i] || (s > 0 && p.mask[s - 1][i]);
                if (!under) continue;
                int u = i % U, w = i / U;
                bool edge = (mk[i] && dist[i] <= t) || (s > 0 && p.mask[s - 1][i] && p.dist[s - 1][i] <= t);
                p.SetRaw(u, sb, w, edge ? Trim : RoofV); p.SetRaw(u, f, w, edge ? Trim : RoofV);
            }
            // a terrace where this storey steps in: a low wall round its edge
            if (s > 0)
                for (int i = 0; i < U * D; i++)
                    if (p.mask[s - 1][i] && !mk[i] && p.dist[s - 1][i] == 1)
                    {
                        int u = i % U, w = i / U;
                        for (int y = f + 1; y <= f + 3; y++) p.SetRaw(u, y, w, Wall);
                        p.SetRaw(u, f + 4, w, Trim);
                    }
            bool ground = s == 0;
            for (int i = 0; i < U * D; i++)
            {
                if (!mk[i] || dist[i] > t) continue;
                int u = i % U, w = i / U, d = dist[i], nm = nrm[i];
                int a = nm < 2 ? u : w;
                bool corner = cor[i];
                bool solid = ground && storefront ? b.blankSides && nm >= 2 : Solid(b, nm, a, bay, p.side[s][i], endSolid, plainBack);
                bool strip = stripA >= 0 && !ground && nm == 0 && a >= stripA && a < stripA + stripW;
                bool balcony = !ground && !solid && !strip && b.balconies && nm < 2 && !corner && (a / bay) % 2 == 0 && Out(p, s, u, w, nm, d, 2);
                for (int y = f + 1; y < top; y++)
                {
                    int yy = y - f;
                    p.SetRaw(u, y, w, WallCube(b, ground, storefront, d, t, a, yy, hh, bay, win, corner, balcony, solid, strip));
                }
            }
            // what stands out from the wall: pilasters, sills, cornices, balconies, the awning
            for (int i = 0; i < U * D; i++)
            {
                if (!mk[i] || dist[i] != 1 || cor[i]) continue;
                int u = i % U, w = i / U, nm = nrm[i], a = nm < 2 ? u : w, k = a % bay;
                bool solid = Solid(b, nm, a, bay, p.side[s][i], endSolid, plainBack) || (stripA >= 0 && nm == 0 && a >= stripA && a < stripA + stripW);
                int ou = u + OU[nm], ow = w + OW[nm], ou2 = u + 2 * OU[nm], ow2 = w + 2 * OW[nm];
                bool out1 = Free(p, s, ou, ow), out2 = out1 && Free(p, s, ou2, ow2);
                if (!out1) continue;
                if (s > 0 && (b.facade == CityMap.Facade.Punched || b.facade == CityMap.Facade.Brick)) p.SetRaw(ou, f, ow, Trim);   // the cornice at each floor
                if (!ground && b.facade == CityMap.Facade.Punched && k == 0) for (int y = f + 1; y < top; y++) p.SetRaw(ou, y, ow, Wall);   // a pilaster
                if (!ground && !solid && (b.facade == CityMap.Facade.Punched || b.facade == CityMap.Facade.Brick) && k >= 2 && k < 2 + win) p.SetRaw(ou, f + 3, ow, Trim);   // a sill
                if (!ground && !solid && b.balconies && nm < 2 && (a / bay) % 2 == 0 && out2)
                {
                    // a balcony: its slab, a glass railing round it
                    p.SetRaw(ou, f, ow, Trim); p.SetRaw(ou2, f, ow2, Trim);
                    for (int y = f + 1; y <= f + 4; y++) p.SetRaw(ou2, y, ow2, Glass);
                    if (a % bay == 0 || a % bay == bay - 1) for (int y = f + 1; y <= f + 4; y++) p.SetRaw(ou, y, ow, Glass);
                }
                if (ground && b.awning && nm == 0 && out2)
                {
                    // the awning over the shop front, striped
                    byte c = (a / 3) % 2 == 0 ? Accent : White;
                    p.SetRaw(ou, top - 3, ow, c); p.SetRaw(ou2, top - 4, ow2, c);
                }
            }
        }
        // the roof: its slab, the parapet round it and the cornice under it (or tiles)
        {
            int ry = p.roof, last = n - 1;
            var mk = p.mask[last]; var dist = p.dist[last]; var nrm = p.norm[last];
            for (int i = 0; i < U * D; i++)
            {
                if (!mk[i]) continue;
                int u = i % U, w = i / U;
                bool edge = dist[i] <= t;
                p.SetRaw(u, ry, w, edge ? Trim : RoofV); p.SetRaw(u, ry + 1, w, RoofV);
                if (!b.pitched && dist[i] == 1)
                {
                    for (int y = ry + 2; y <= ry + 4; y++) p.SetRaw(u, y, w, Wall);
                    p.SetRaw(u, ry + 5, w, Trim);
                }
                if (dist[i] == 1 && !p.corner[last][i])
                {
                    int nm = nrm[i], ou = u + OU[nm], ow = w + OW[nm];
                    if (Free(p, last, ou, ow)) p.SetRaw(ou, ry + 1, ow, Trim);
                    if (b.facade == CityMap.Facade.Punched && Free(p, last, u + 2 * OU[nm], w + 2 * OW[nm])) p.SetRaw(u + 2 * OU[nm], ry + 1, w + 2 * OW[nm], Trim);
                }
            }
            if (b.pitched) Pitched(p);
        }
        Entrance(p);
    }

    // is the cube k out from the wall (at depth d, facing nm) free of the building (inside the grid)?
    static bool Out(CityInteriors.Plan p, int s, int u, int w, int nm, int d, int k)
    {
        int eu = u + OU[nm] * (d - 1), ew = w + OW[nm] * (d - 1);   // the wall's outer cube
        for (int j = 1; j <= k; j++) if (!Free(p, s, eu + OU[nm] * j, ew + OW[nm] * j)) return false;
        return true;
    }
    static bool Free(CityInteriors.Plan p, int s, int u, int w) => u >= 0 && w >= 0 && u < p.U && w < p.D && !p.mask[s][w * p.U + u];

    // a solid cube of wall: its colour outside, plaster inside, the wall's colour between
    static byte Pl(int d, int t, byte o) => d == 1 ? o : d == t ? Plaster : Wall;

    // is this column of wall solid (no window)?
    static bool Solid(CityMap.Building b, int nm, int a, int bay, int along, int endSolid, bool plainBack)
    {
        if (b.blankSides && nm >= 2) return true;
        if (along <= endSolid + 1) return true;
        float chance = b.blank + (plainBack && nm == 1 ? 0.35f : 0f);
        return chance > 0f && Hash01(b.seed + (a / bay) * 131 + nm * 977) < chance;
    }

    // one cube of wall: d 1 its outer cube, t its inner (t thick); a along the face; yy up from the floor (hh the storey)
    static byte WallCube(CityMap.Building b, bool ground, bool storefront, int d, int t, int a, int yy, int hh, int bay, int win, bool corner, bool balcony, bool solid, bool strip)
    {
        byte outer = Wall;
        if (corner)
        {
            if (b.facade == CityMap.Facade.Brick && d == 1 && (yy / 2) % 2 == 0) return Base;   // stone quoins
            return Pl(d, t, b.facade == CityMap.Facade.Curtain ? Trim : outer);
        }
        if (strip) return Pl(d, t, Accent);
        if (ground && storefront && !solid)
        {
            // a shop front: big glass from a stone base up, mullions every 2 m
            if (yy <= 1) return Pl(d, t, Base);
            if (yy >= hh - 3) return Pl(d, t, outer);
            if (a % 10 == 0) return d == 1 ? Trim : (byte)0;
            return d == 1 ? Glass : (byte)0;
        }
        if (ground && b.facade == CityMap.Facade.Brick && yy <= 2) return Pl(d, t, Base);
        if (solid) return Pl(d, t, b.facade == CityMap.Facade.Curtain && yy > 2 ? Trim : outer);
        if (balcony && a % bay >= 1 && a % bay <= bay - 2 && yy <= hh - 3)
            return d < t ? (byte)0 : Glass;   // the glass door out onto the balcony
        int k = a % bay;
        switch (b.facade)
        {
            case CityMap.Facade.Curtain:
                // all glass at the outside, a band at the floor, thin mullions
                if (yy <= 2) return Pl(d, t, Trim);
                if (k == 0) return d == 1 ? Trim : (byte)0;
                return d == 1 ? Glass : (byte)0;
            case CityMap.Facade.Ribbon:
            {
                bool w = yy >= 4 && yy <= hh - 3;
                if (!w) return Pl(d, t, outer);
                if (a % 12 == 0) return d < t ? outer : Trim;
                return d < t ? (byte)0 : Glass;
            }
            default:
            {
                // punched and brick: a window in each bay, set back into the wall (sill, lintel)
                int sill = 4, head = hh - (b.facade == CityMap.Facade.Brick ? 4 : 3);
                bool w = k >= 2 && k < 2 + win && yy >= sill && yy <= head;
                if (w) return d < t ? (byte)0 : Glass;
                if (b.facade == CityMap.Facade.Brick && d == 1 && k >= 2 && k < 2 + win && (yy == sill - 1 || yy == head + 1)) return Trim;
                return Pl(d, t, outer);
            }
        }
    }

    // the street door (or the fire station's garage doors, the warehouse's roller doors), its canopy and sign
    static void Entrance(CityInteriors.Plan p)
    {
        var b = p.b;
        int f = p.FloorY(0), hh = p.Top(0) - f, du = p.doorU, dw = p.doorW;
        // the run of front wall the door is in
        int a0 = du, a1 = du;
        while (a0 - 1 >= 0 && p.Mask(0, a0 - 1, dw) && p.norm[0][dw * p.U + a0 - 1] == 0 && !p.corner[0][dw * p.U + a0 - 1] && !p.Mask(0, a0 - 1, dw - 1)) a0--;
        while (a1 + 1 < p.U && p.Mask(0, a1 + 1, dw) && p.norm[0][dw * p.U + a1 + 1] == 0 && !p.corner[0][dw * p.U + a1 + 1] && !p.Mask(0, a1 + 1, dw - 1)) a1++;
        int signU = du; bool door = true;
        if (b.role == CityMap.Role.FireStation || b.role == CityMap.Role.Warehouse || b.role == CityMap.Role.Factory)
        {
            // big doors along the front: open garage doors with red frames, or grey roller doors
            int h = Mathf.Min(hh - 2, 18), wdt = b.role == CityMap.Role.FireStation ? 18 : 16, gap = 5;
            int count = Mathf.Clamp((a1 - a0 + 1 - gap) / (wdt + gap), 1, 3);
            int start = (a0 + a1) / 2 - (count * (wdt + gap) - gap) / 2;
            p.bayStart = start; p.bayCount = count; p.bayW = wdt; p.bayGap = gap;
            // the street door goes beside the big doors (or there's none: the big doors are the way in)
            if (start - 9 - 4 >= a0) { du = start - 9; p.doorU = du; } else door = false;
            for (int k = 0; k < count; k++)
            {
                int u0 = start + k * (wdt + gap), u1 = u0 + wdt - 1;
                Opening(p, f, dw, u0, u1, h, b.role == CityMap.Role.FireStation ? (byte)0 : Machine);
                for (int y = f + 1; y <= f + h + 1; y++) { p.SetRaw(u0 - 1, y, dw, b.role == CityMap.Role.FireStation ? Red : Dark); p.SetRaw(u1 + 1, y, dw, b.role == CityMap.Role.FireStation ? Red : Dark); }
                for (int u = u0 - 1; u <= u1 + 1; u++) p.SetRaw(u, f + h + 1, dw, b.role == CityMap.Role.FireStation ? Red : Dark);
            }
        }
        // the street door: an opening through both cubes of wall, a dark frame round it
        if (door)
        {
            Opening(p, f, dw, du - 3, du + 2, 12, 0);
            for (int y = f + 1; y <= f + 13; y++) { p.SetRaw(du - 4, y, dw, Dark); p.SetRaw(du + 3, y, dw, Dark); }
            for (int u = du - 4; u <= du + 3; u++) p.SetRaw(u, f + 13, dw, Dark);
            for (int u = du - 3; u <= du + 2; u++) p.SetRaw(u, f, dw - 1, Trim);   // a step out to the pavement
        }
        string word = SignWord(b);
        bool canopy = door && b.role != CityMap.Role.House && b.role != CityMap.Role.Warehouse && b.role != CityMap.Role.Factory && b.role != CityMap.Role.FireStation && !b.awning;
        if (canopy && dw >= 2)
            for (int u = du - 6; u <= du + 5; u++) for (int o = 1; o <= 2; o++) if (Free(p, 0, u, dw - o)) p.SetRaw(u, f + 14, dw - o, Trim);
        if (word != null && dw >= 2)
        {
            int len = word.Length * 6 + 3, s0 = signU - len / 2;
            if (s0 >= a0 && s0 + len - 1 <= a1 && p.ny > f + 24)
            {
                // the board out from the wall, the letters standing out from the board
                for (int u = s0; u < s0 + len; u++) for (int y = f + 16; y <= f + 24; y++) if (Free(p, 0, u, dw - 1)) p.SetRaw(u, y, dw - 1, SignBoard);
                for (int c = 0; c < word.Length; c++)
                {
                    var g = Glyph(word[c]);
                    if (g == null) continue;
                    for (int row = 0; row < 7; row++)
                        for (int col = 0; col < 5; col++)
                            if (g[row][col] == '#') p.SetRaw(s0 + 2 + c * 6 + col, f + 23 - row, dw - 2, SignText);
                }
            }
        }
    }

    // an opening through both cubes of the front wall (filled with a door's colour, or left open)
    static void Opening(CityInteriors.Plan p, int f, int dw, int u0, int u1, int h, byte fill)
    {
        for (int u = u0; u <= u1; u++) for (int y = f + 1; y <= f + h; y++) { p.SetRaw(u, y, dw, fill); for (int k = 1; k < p.wallT; k++) p.SetRaw(u, y, dw + k, 0); }
    }

    static string SignWord(CityMap.Building b)
    {
        int k = (b.seed >> 4) & 3;
        switch (b.role)
        {
            case CityMap.Role.Hospital: return "HOSPITAL";
            case CityMap.Role.Police: return "POLICE";
            case CityMap.Role.FireStation: return "FIRE";
            case CityMap.Role.School: return "SCHOOL";
            case CityMap.Role.Bank: return "BANK";
            case CityMap.Role.Supermarket: return "MARKET";
            case CityMap.Role.Hotel: return "HOTEL";
            case CityMap.Role.Restaurant: return k < 2 ? "CAFE" : null;
            case CityMap.Role.Shop: return k == 0 ? "SHOP" : k == 1 ? "STORE" : null;
            default: return null;
        }
    }

    // ---- a pitched roof (houses), built the way they are: a hip (or, on an old frame house, a gable) of wood trusses
    // every 24 in (3 cubes) with posts in them, plywood and underlayment under tile or shingles (one cube, CityConstruction
    // RoofCover), sloping about 6 in 12 from the eaves; an overhang of 2 cubes past the walls with an aluminium fascia
    // at its edge and a vented soffit under it; an attic inside (the ceiling and its insulation are the roof slab:
    // CityConstruction)
    static void Pitched(CityInteriors.Plan p)
    {
        int last = p.n - 1, U = p.U, D = p.D, ry = p.roof + 2;
        var mk = p.mask[last]; var dist = p.dist[last];
        var bd = Bounds(mk, U, D);
        bool ridgeU = bd.SU >= bd.SW, gable = CityConstruction.Gabled(p.b);
        for (int w = 0; w < D; w++)
            for (int u = 0; u < U; u++)
            {
                int i = w * U + u;
                int e, along = 99, k = 0;   // e: how far in from the eaves (1: over the wall's face; 0, -1 the overhang)
                if (mk[i])
                {
                    if (gable)
                    {
                        if (ridgeU) { e = Mathf.Min(Run(mk, U, D, u, w, 0, -1), Run(mk, U, D, u, w, 0, 1)); along = Mathf.Min(Run(mk, U, D, u, w, -1, 0), Run(mk, U, D, u, w, 1, 0)); }
                        else { e = Mathf.Min(Run(mk, U, D, u, w, -1, 0), Run(mk, U, D, u, w, 1, 0)); along = Mathf.Min(Run(mk, U, D, u, w, 0, -1), Run(mk, U, D, u, w, 0, 1)); }
                    }
                    else e = dist[i];
                }
                else
                {
                    k = OutBy(mk, U, D, u, w, Margin);
                    if (k == 0) continue;
                    e = 1 - k;
                }
                int sy = ry - 1 + FloorDiv(e + 1, 2);   // its surface here
                p.SetRaw(u, sy, w, CityConstruction.RoofCover);
                if (!mk[i]) { p.SetRaw(u, sy - 1, w, k == Margin ? CityConstruction.Fascia : CityConstruction.Soffit); continue; }
                // the attic under it: the gable wall at a gable end, else the trusses (top chord, posts) and air
                bool plane = (ridgeU ? u : w) % 3 == 0, post = (ridgeU ? w : u) % 4 == 0;
                for (int y = ry; y < sy; y++)
                {
                    byte v = 0;
                    if (gable && along <= 1) v = Wall;
                    else if (plane && (y == sy - 1 || post)) v = CityConstruction.Truss;
                    p.SetRaw(u, y, w, v);
                }
            }
    }
    static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);
    // how far outside the outline (u, w) is, up to most (0: inside it, or further out)
    static int OutBy(bool[] mk, int U, int D, int u, int w, int most)
    {
        for (int r = 1; r <= most; r++)
            for (int dw = -r; dw <= r; dw++)
                for (int du = -r; du <= r; du++)
                {
                    int x = u + du, z = w + dw;
                    if (x >= 0 && z >= 0 && x < U && z < D && mk[z * U + x]) return r;
                }
        return 0;
    }
    static int Run(bool[] mk, int U, int D, int u, int w, int du, int dw)
    {
        int k = 0;
        while (u >= 0 && w >= 0 && u < U && w < D && mk[w * U + u]) { k++; u += du; w += dw; }
        return k;
    }
    static R Bounds(bool[] mk, int U, int D)
    {
        var r = new R(U, D, -1, -1);
        for (int w = 0; w < D; w++) for (int u = 0; u < U; u++) if (mk[w * U + u]) { r.u0 = Mathf.Min(r.u0, u); r.w0 = Mathf.Min(r.w0, w); r.u1 = Mathf.Max(r.u1, u); r.w1 = Mathf.Max(r.w1, w); }
        return r;
    }

    // how tall the grid must be for what goes on the roof
    public static int RoofNeeds(CityInteriors.Plan p)
    {
        int need = 0;
        if (p.b.pitched) { var bd = Bounds(p.mask[p.n - 1], p.U, p.D); need = p.roof + 2 + (Mathf.Min(bd.SU, bd.SW) + 1) / 4 + 2; }
        if (p.b.role == CityMap.Role.Factory) need = Mathf.Max(need, p.roof + 2 + 44);
        need = Mathf.Max(need, p.roof + 2 + CrownHeight(p) + 2);
        need = Mathf.Max(need, p.FloorY(0) + 26);   // (the sign over the door)
        if (CityLooks.RoofRoom(p.b) > 0) need = Mathf.Max(need, p.roof + 2 + CityLooks.RoofRoom(p.b));   // (its roof garden's trees)
        return need;
    }

    // how tall its crown is (cubes above the roof)
    static int CrownHeight(CityInteriors.Plan p)
    {
        switch (p.b.crown)
        {
            case CityMap.Crown.Spire: { int hs = Mathf.Clamp(p.n * 3, 40, 140); return hs + hs / 2; }
            case CityMap.Crown.Pinnacle: return 6 * 7 + 40;
            case CityMap.Crown.Antennas: return 54;
            default: return 0;
        }
    }

    // a crown on top of a tower: a spire (rings narrowing to a needle), a stepped pinnacle (tiers of rings, a needle),
    // or a pair of antennas (red tips)
    static void Crown(CityInteriors.Plan p, int ry)
    {
        var b = p.b; int last = p.n - 1, U = p.U, D = p.D;
        var mk = p.mask[last];
        float su = 0f, sw = 0f; int cnt = 0;
        for (int i = 0; i < U * D; i++) if (mk[i]) { su += i % U; sw += i / U; cnt++; }
        if (cnt == 0) return;
        float cu = su / cnt, cw = sw / cnt, r0 = Mathf.Sqrt(cnt / Mathf.PI);
        int top = p.ny - 1;
        switch (b.crown)
        {
            case CityMap.Crown.Spire:
            {
                int hs = Mathf.Clamp(p.n * 3, 40, 140);
                for (int k = 0; k < hs && ry + k < top; k++)
                {
                    float r = r0 * 0.8f * Mathf.Pow(1f - k / (float)hs, 1.3f);
                    if (r < 1f) break;
                    Disc(p, cu, cw, r, ry + k, k % 8 < 6 ? Trim : Steel, true);
                }
                Needle(p, cu, cw, ry, ry + hs + hs / 2, top);
                break;
            }
            case CityMap.Crown.Pinnacle:
                for (int tier = 0; tier < 6; tier++)
                {
                    float r = r0 * (0.85f - tier * 0.13f);
                    if (r < 2f) break;
                    for (int k = 0; k < 7; k++)
                    {
                        int y = ry + tier * 7 + k;
                        if (y >= top) break;
                        Disc(p, cu, cw, r, y, k == 6 ? Trim : k >= 2 && k <= 4 ? Glass : Steel, false);
                        if (k == 6) Disc(p, cu, cw, r, y, Trim, true);
                    }
                }
                Needle(p, cu, cw, ry, ry + 42 + 40, top);
                break;
            case CityMap.Crown.Antennas:
                for (int m = 0; m < 2; m++)
                {
                    int au = Mathf.RoundToInt(cu + (m == 0 ? -1f : 1f) * r0 * 0.35f), aw = Mathf.RoundToInt(cw), h = m == 0 ? 54 : 44;
                    for (int y = ry; y < Mathf.Min(top, ry + h); y++)
                        for (int dw = 0; dw < 2; dw++) for (int du = 0; du < 2; du++)
                            p.SetRaw(au + du, y, aw + dw, y >= ry + h - 3 ? Red : y % 10 == 0 ? White : Steel);
                }
                break;
        }
    }
    // a ring (or a solid disc) of cubes at height y
    static void Disc(CityInteriors.Plan p, float cu, float cw, float r, int y, byte v, bool solid)
    {
        int u0 = Mathf.FloorToInt(cu - r), u1 = Mathf.CeilToInt(cu + r), w0 = Mathf.FloorToInt(cw - r), w1 = Mathf.CeilToInt(cw + r);
        float r2 = r * r, ri2 = (r - 1.6f) * (r - 1.6f);
        for (int w = w0; w <= w1; w++) for (int u = u0; u <= u1; u++)
        {
            float d2 = (u - cu) * (u - cu) + (w - cw) * (w - cw);
            if (d2 > r2 || (!solid && d2 < ri2)) continue;
            p.SetRaw(u, y, w, v);
        }
    }
    static void Needle(CityInteriors.Plan p, float cu, float cw, int y0, int y1, int top)
    {
        int u = Mathf.RoundToInt(cu), w = Mathf.RoundToInt(cw);
        for (int y = y0; y < Mathf.Min(top, y1); y++) for (int dw = 0; dw < 2; dw++) for (int du = 0; du < 2; du++) p.SetRaw(u + du, y, w + dw, y >= y1 - 2 ? White : Steel);
    }

    // ------------------------------------------------------------------ on the roof: a helipad, machinery, a factory's sawtooth and chimney
    public static void RoofTop(byte[] cells, CityInteriors.Plan p)
    {
        p.cells = cells; p.cur = null;
        var b = p.b;
        if (b.pitched) return;
        int last = p.n - 1, U = p.U, D = p.D, ry = p.roof + 2;
        var inner = p.inner[last]; var bd = p.bound[last];
        if (bd.u1 < bd.u0) return;
        var rng = new System.Random(b.seed * 5 + 1);
        if (b.role == CityMap.Role.Factory)
        {
            // a sawtooth roof: ridges across it, glass on their steep side; a chimney in a back corner
            for (int w = bd.w0; w <= bd.w1; w++)
            {
                int ph = (w - bd.w0) % 20;
                for (int u = bd.u0; u <= bd.u1; u++)
                {
                    if (!inner[w * U + u] || CityInteriors.OnCore(p, u, w)) continue;
                    for (int y = ry; y < ry + ph / 2; y++) p.SetRaw(u, y, w, RoofV);
                    if (ph == 19) for (int y = ry; y < ry + 10; y++) p.SetRaw(u, y, w, Glass);
                }
            }
            int cu = b.formA == 0 ? bd.u0 + 2 : bd.u1 - 8, cw = bd.w1 - 8;
            for (int y = ry; y < ry + 42 && y < p.ny; y++)
                for (int w = cw; w < cw + 6; w++) for (int u = cu; u < cu + 6; u++)
                    p.SetRaw(u, y, w, y >= ry + 36 ? (((y - ry) / 2) % 2 == 0 ? Red : White) : Base);
            return;
        }
        if (b.crown != CityMap.Crown.None) Crown(p, ry);
        // a helipad: a square clear of the stairs' hut, as big as fits (a hospital's has a red cross, the rest an H)
        bool pad = false;
        if (b.helipad && b.crown != CityMap.Crown.Spire && b.crown != CityMap.Crown.Pinnacle)
        {
            int cx = (bd.u0 + bd.u1) / 2, cz = p.core ? (bd.w0 + p.wb - 6) / 2 : (bd.w0 + bd.w1) / 2;
            int r = Mathf.Min(bd.SU, bd.SW) * 32 / 100;
            while (r >= 8 && !Clear(p, inner, cx - r, cz - r, cx + r, cz + r)) r--;
            if (r >= 8)
            {
                pad = true;
                bool cross = b.role == CityMap.Role.Hospital;
                for (int z = cz - r; z <= cz + r; z++)
                    for (int x = cx - r; x <= cx + r; x++)
                    {
                        int dx = x - cx, dz = z - cz;
                        bool ring = Mathf.Abs(dx) >= r - 1 || Mathf.Abs(dz) >= r - 1;
                        int hh = r * 45 / 100, hw = r * 35 / 100;
                        bool mark = cross ? (Mathf.Abs(dx) <= r / 6 && Mathf.Abs(dz) <= hh) || (Mathf.Abs(dz) <= r / 6 && Mathf.Abs(dx) <= hh)
                            : ((Mathf.Abs(dx + hw) <= 1 || Mathf.Abs(dx - hw) <= 1) && Mathf.Abs(dz) <= hh) || (Mathf.Abs(dz) <= 1 && Mathf.Abs(dx) <= hw);
                        p.SetRaw(x, ry, z, ring ? White : mark ? (cross ? Accent : White) : Helipad);
                    }
            }
        }
        if (!pad && b.role == CityMap.Role.Hospital)
        {
            // no helipad: a big red cross painted on the roof
            int cx = (bd.u0 + bd.u1) / 2, cz = (bd.w0 + bd.w1) / 2, r = Mathf.Min(bd.SU, bd.SW) / 4, t = Mathf.Max(2, r / 3);
            for (int z = cz - r; z <= cz + r; z++) for (int x = cx - r; x <= cx + r; x++)
                if ((Mathf.Abs(x - cx) <= t || Mathf.Abs(z - cz) <= t) && Clear(p, inner, x, z, x, z)) p.SetRaw(x, ry - 1, z, Accent);
        }
        // machinery: air conditioning boxes, vents
        int boxes = pad ? 1 : 1 + rng.Next(Mathf.Clamp(bd.Area / 900, 1, 6));
        for (int i = 0; i < boxes; i++)
        {
            int w = 4 + rng.Next(5), d = 4 + rng.Next(4), h = 3 + rng.Next(4);
            if (bd.SU - w - 2 <= 2 || bd.SW - d - 2 <= 2) break;
            int u0 = bd.u0 + 1 + rng.Next(bd.SU - w - 2), w0 = bd.w0 + 1 + rng.Next(bd.SW - d - 2);
            if (!Clear(p, inner, u0 - 1, w0 - 1, u0 + w, w0 + d)) continue;
            if (b.crown != CityMap.Crown.None && p.GetRaw(u0 + w / 2, ry, w0 + d / 2) != 0) continue;   // (not on the crown)
            for (int y = ry; y < ry + h; y++) for (int z = w0; z < w0 + d; z++) for (int x = u0; x < u0 + w; x++) p.SetRaw(x, y, z, y == ry + h - 1 ? Steel : Machine);
        }
    }

    // a patch of roof that's free: on the roof (inside its parapet) and off the stairs, the lift and the hut
    static bool Clear(CityInteriors.Plan p, bool[] inner, int u0, int w0, int u1, int w1)
    {
        for (int w = w0; w <= w1; w++) for (int u = u0; u <= u1; u++)
            if (u < 0 || w < 0 || u >= p.U || w >= p.D || !inner[w * p.U + u] || CityInteriors.OnCore(p, u, w)) return false;
        return true;
    }

    // ------------------------------------------------------------------ the stand-in seen from afar: its shape as boxes, storey band by band
    public struct Block { public Vector3 min, max; public int s0, s1; public bool pitched, ridgeX, crown; }
    // (worked out once per building: the stand-ins are rebuilt often; CityBuildings clears it when the city goes)
    static readonly Dictionary<CityMap.Building, List<Block>> blockCache = new Dictionary<CityMap.Building, List<Block>>();
    public static void ClearCache() { lock (blockCache) blockCache.Clear(); }

    public static void Blocks(CityMap.Building b, List<Block> into)
    {
        into.Clear();
        lock (blockCache) if (blockCache.TryGetValue(b, out var cached)) { into.AddRange(cached); return; }   // (worked out on many threads at the start)
        const float H = VoxelWorld.H;
        int nx = Mathf.Max(1, Mathf.RoundToInt((b.x1 - b.x0) / H)), nz = Mathf.Max(1, Mathf.RoundToInt((b.z1 - b.z0) / H));
        int U = b.front == 0 || b.front == 2 ? nx : nz, D = b.front == 0 || b.front == 2 ? nz : nx;
        int n = b.district == CityMap.District.Industry ? 1 : b.floors;
        var rects = new List<R>();
        if (RectForm(b.form))
        {
            var last = new List<R>();
            int from = 0;
            for (int s = 0; s <= n; s++)
            {
                if (s < n) Rects(b, b.form, U, D, s, n, rects);
                if (s > 0 && (s == n || !Same(rects, last)))
                {
                    foreach (var r in last) Add(b, nx, nz, r, from, s, s == n && b.pitched, into);
                    from = s;
                }
                if (s < n) { last.Clear(); last.AddRange(rects); }
            }
        }
        else
        {
            // the towers' shapes: each storey's outline at 1 m, storeys alike grouped, each group as a few boxes
            const int Step = 5;
            int cu = (U + Step - 1) / Step, cw = (D + Step - 1) / Step;
            var mk = new bool[U * D];
            bool[] prev = null; int from = 0;
            int every = Mathf.Max(1, n / 24);
            var samples = new List<int>();
            for (int s = 0; s < n; s += every) samples.Add(s);
            samples.Add(n);   // (the end: the last group closes there)
            foreach (int s in samples)
            {
                bool[] coarse = null;
                if (s < n)
                {
                    bool custom = b.form == CityMap.Form.Custom;   // (a recipe shape: only the points sampled are worked out)
                    if (!custom) MaskOf(b, b.form, U, D, s, n, mk, rects);
                    coarse = new bool[cu * cw];
                    float mu = (U - 1) * 0.5f, mw = (D - 1) * 0.5f, hu = (U - 2 * Margin) * 0.5f, hw = (D - 2 * Margin) * 0.5f;
                    for (int w = 0; w < cw; w++) for (int u = 0; u < cu; u++)
                    {
                        int pu = Mathf.Min(U - 1, u * Step + Step / 2), pw = Mathf.Min(D - 1, w * Step + Step / 2);
                        coarse[w * cu + u] = custom ? pu >= Margin && pw >= Margin && pu < U - Margin && pw < D - Margin && CityLooks.Inside(b, pu - mu, pw - mw, hu, hw, s, n) : mk[pw * U + pu];
                    }
                }
                if (prev != null && (coarse == null || !Same(coarse, prev)))
                {
                    // the group's outline as rectangles: a row's runs, grown down while the rows below match
                    var used = new bool[cu * cw];
                    for (int w = 0; w < cw; w++)
                        for (int u = 0; u < cu; u++)
                        {
                            if (!prev[w * cu + u] || used[w * cu + u]) continue;
                            int u1 = u; while (u1 + 1 < cu && prev[w * cu + u1 + 1] && !used[w * cu + u1 + 1]) u1++;
                            int w1 = w;
                            while (w1 + 1 < cw)
                            {
                                bool ok = true;
                                for (int k = u; k <= u1 && ok; k++) ok = prev[(w1 + 1) * cu + k] && !used[(w1 + 1) * cu + k];
                                if (!ok) break;
                                w1++;
                            }
                            for (int ww = w; ww <= w1; ww++) for (int k = u; k <= u1; k++) used[ww * cu + k] = true;
                            Add(b, nx, nz, new R(u * Step, w * Step, Mathf.Min(U, (u1 + 1) * Step) - 1, Mathf.Min(D, (w1 + 1) * Step) - 1), from, s, false, into);
                        }
                    from = s;
                }
                if (coarse != null) prev = coarse;
            }
        }
        for (int i = 0; i < into.Count; i++) { var k = into[i]; k.ridgeX = k.max.x - k.min.x >= k.max.z - k.min.z; into[i] = k; }
        // the crown, as a thin box above the roof
        if (b.crown != CityMap.Crown.None)
        {
            float cx = (b.x0 + b.x1) * 0.5f, cz = (b.z0 + b.z1) * 0.5f, r = Mathf.Min(b.x1 - b.x0, b.z1 - b.z0) * (b.crown == CityMap.Crown.Antennas ? 0.03f : 0.12f);
            float h = (b.crown == CityMap.Crown.Spire ? Mathf.Clamp(n * 3, 40, 140) * 1.5f : b.crown == CityMap.Crown.Pinnacle ? 82f : 54f) * H;
            into.Add(new Block { min = new Vector3(cx - r, 0f, cz - r), max = new Vector3(cx + r, h, cz + r), s0 = n, s1 = n, crown = true });
        }
        lock (blockCache) blockCache[b] = new List<Block>(into);
    }
    static void Add(CityMap.Building b, int nx, int nz, R r, int s0, int s1, bool pitched, List<Block> into)
    {
        Corner(b, nx, nz, r.u0, r.w0, out float xa, out float za);
        Corner(b, nx, nz, r.u1 + 1, r.w1 + 1, out float xb, out float zb);
        into.Add(new Block { min = new Vector3(Mathf.Min(xa, xb), 0f, Mathf.Min(za, zb)), max = new Vector3(Mathf.Max(xa, xb), 0f, Mathf.Max(za, zb)), s0 = s0, s1 = s1, pitched = pitched });
    }
    // a plan corner (between cubes) in the world
    static void Corner(CityMap.Building b, int nx, int nz, int u, int w, out float x, out float z)
    {
        const float H = VoxelWorld.H;
        int cx, cz;
        switch (b.front)
        {
            case 0: cx = u; cz = w; break;
            case 2: cx = nx - u; cz = nz - w; break;
            case 1: cx = nx - w; cz = u; break;
            default: cx = w; cz = nz - u; break;
        }
        x = b.x0 + cx * H; z = b.z0 + cz * H;
    }

    // ---- letters for signs, 5 by 7
    static string[] Glyph(char c)
    {
        switch (c)
        {
            case 'A': return new[] { " ### ", "#   #", "#   #", "#####", "#   #", "#   #", "#   #" };
            case 'B': return new[] { "#### ", "#   #", "#   #", "#### ", "#   #", "#   #", "#### " };
            case 'C': return new[] { " ####", "#    ", "#    ", "#    ", "#    ", "#    ", " ####" };
            case 'E': return new[] { "#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#####" };
            case 'F': return new[] { "#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#    " };
            case 'H': return new[] { "#   #", "#   #", "#   #", "#####", "#   #", "#   #", "#   #" };
            case 'I': return new[] { "#####", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "#####" };
            case 'K': return new[] { "#   #", "#  # ", "# #  ", "##   ", "# #  ", "#  # ", "#   #" };
            case 'L': return new[] { "#    ", "#    ", "#    ", "#    ", "#    ", "#    ", "#####" };
            case 'M': return new[] { "#   #", "## ##", "# # #", "#   #", "#   #", "#   #", "#   #" };
            case 'N': return new[] { "#   #", "##  #", "# # #", "#  ##", "#   #", "#   #", "#   #" };
            case 'O': return new[] { " ### ", "#   #", "#   #", "#   #", "#   #", "#   #", " ### " };
            case 'P': return new[] { "#### ", "#   #", "#   #", "#### ", "#    ", "#    ", "#    " };
            case 'R': return new[] { "#### ", "#   #", "#   #", "#### ", "# #  ", "#  # ", "#   #" };
            case 'S': return new[] { " ####", "#    ", "#    ", " ### ", "    #", "    #", "#### " };
            case 'T': return new[] { "#####", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  " };
            default: return null;
        }
    }
}
