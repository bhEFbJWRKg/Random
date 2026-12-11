using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Collections;
using UnityEngine;

// CityReal: the real city. Central Miami at real scale (8 km square: Little Havana's east side to the Atlantic past
// South Beach, the Rickenbacker Causeway to the Design District), read from Resources/MiamiMap.bytes, which is made
// from OpenStreetMap data (c) OpenStreetMap contributors, ODbL 1.0, by the converter (miami/*.py):
//  - the land and water: the real coastline, Biscayne Bay, the Miami River and the canals, every island, its distance
//    to the shore and the shore's kind (beach where there's sand, riprap by breakwaters, seawall elsewhere) every 4 m
//  - what the ground is where nothing's built: parks, beaches, plazas and parking, mangrove and hammock, yards, lots,
//    the port
//  - every road, path and rail as straight pieces at their real widths, lanes and directions, sidewalks along the
//    streets, the marked crossings, the piers
//  - the bridges and elevated roads and rail (the causeways, I-95 and I-395, the drawbridges over the river, Metrorail
//    and Metromover) as pieces with their decks' heights, ramps down where they meet a street
//  - the buildings on their real outlines and heights (towers in their parts: a podium, the tower set back on it),
//    their use where the map says it, the neighbourhood they're in
//  - the neighbourhoods' names, and the trees (palms down the streets, live oaks in the old neighbourhoods and on the
//    islands, mangroves and sea grape by the water, shade trees in the parks)
// What the map doesn't say (a building's use or height when missing, its look up close) is worked out here by the
// neighbourhood's own rules.
public partial class CityMap
{
    public const string Credit = "Map data (c) OpenStreetMap contributors, ODbL";

    static CityMap Real(byte[] data, int seed)
    {
        var rd = new BinaryReader(new MemoryStream(data));
        string Str() { int len = rd.ReadInt16(); return len > 0 ? Encoding.UTF8.GetString(rd.ReadBytes(len)) : ""; }
        if (Encoding.ASCII.GetString(rd.ReadBytes(4)) != "MIA1") throw new System.Exception("MiamiMap: not a map file");
        rd.ReadInt32();
        float size = rd.ReadSingle(), cell = rd.ReadSingle(); int n = rd.ReadInt32(); rd.ReadDouble(); rd.ReadDouble();
        var m = new CityMap { seed = seed, size = size, half = size * 0.5f, n = n, rng = new System.Random(seed) };
        int N = n * n;
        m.dist = new float[N]; m.style = new byte[N]; m.mass = new byte[N]; m.belt = new float[N];
        for (int i = 0; i < N; i++) { m.dist[i] = rd.ReadInt16() * 0.1f; m.belt[i] = 1e5f; }
        m.mass = rd.ReadBytes(N); m.style = rd.ReadBytes(N);
        var cover = rd.ReadBytes(N);
        m.landMask = new bool[N];
        for (int i = 0; i < N; i++) m.landMask[i] = m.dist[i] >= 0f;

        // the roads, paths, crossings, rails, plazas, piers: straight pieces at an angle
        int ns = rd.ReadInt32();
        for (int i = 0; i < ns; i++)
        {
            byte kind = rd.ReadByte(), sub = rd.ReadByte(), lanes = rd.ReadByte(); rd.ReadByte();
            float x0 = rd.ReadSingle(), z0 = rd.ReadSingle(), x1 = rd.ReadSingle(), z1 = rd.ReadSingle(), hw = rd.ReadSingle();
            m.rects.Add(Piece(kind, sub, lanes, x0, z0, x1, z1, hw));
        }
        // the bridges' pieces
        int nb = rd.ReadInt32();
        var decks = new List<Building>(nb);
        for (int i = 0; i < nb; i++)
        {
            byte kind = rd.ReadByte(), sub = rd.ReadByte(), lanes = rd.ReadByte(), pillar = rd.ReadByte();
            float x0 = rd.ReadSingle(), z0 = rd.ReadSingle(), x1 = rd.ReadSingle(), z1 = rd.ReadSingle(), hw = rd.ReadSingle(), h0 = rd.ReadSingle(), h1 = rd.ReadSingle();
            float wh = hw + 0.6f;
            var p = new Building
            {
                use = Use.Bridge, oriented = true, ax = x0, az = z0, bx = x1, bz = z1, ha = h0, hb = h1, width = hw * 2f,
                deckKind = kind, deckSub = sub, deckLanes = lanes, pillar = pillar != 0, rail = kind == 1, seed = m.rng.Next(),
                x0 = Mathf.Min(x0, x1) - wh, x1 = Mathf.Max(x0, x1) + wh, z0 = Mathf.Min(z0, z1) - wh, z1 = Mathf.Max(z0, z1) + wh,
                wall = new Color(0.76f, 0.76f, 0.74f), trim = new Color(0.68f, 0.68f, 0.66f), roof = new Color(0.22f, 0.22f, 0.24f), glass = new Color(0.95f, 0.95f, 0.9f)
            };
            p.y0 = CityGround.Sea - 4f;
            decks.Add(p);
        }
        // the buildings
        int nbld = rd.ReadInt32();
        var raw = new List<(byte role, byte q, byte cover, bool hasH, float h, int levels, string name, string tag, Footprint outline, Footprint[] parts)>(nbld);
        Vector2[][] Rings()
        {
            int nr = rd.ReadInt32(); var rings = new Vector2[nr][];
            for (int r = 0; r < nr; r++) { int np = rd.ReadInt32(); var pts = new Vector2[np]; for (int k = 0; k < np; k++) pts[k] = new Vector2(rd.ReadSingle(), rd.ReadSingle()); rings[r] = pts; }
            return rings;
        }
        for (int i = 0; i < nbld; i++)
        {
            byte role = rd.ReadByte(), q = rd.ReadByte(), cv = rd.ReadByte(), flags = rd.ReadByte();
            float h = rd.ReadSingle(); int lv = rd.ReadInt16();
            string name = Str(), tag = Str();
            var outline = new Footprint { minH = 0f, maxH = h, rings = Rings() };
            int np = rd.ReadInt32(); var parts = new Footprint[np];
            for (int k = 0; k < np; k++) { float mh = rd.ReadSingle(), ph = rd.ReadSingle(); parts[k] = new Footprint { minH = mh, maxH = ph, rings = Rings() }; }
            raw.Add((role, q, cv, (flags & 1) != 0, h, lv, name, tag, outline, parts));
        }
        int npl = rd.ReadInt32();
        for (int i = 0; i < npl; i++) { string nm = Str(); float x = rd.ReadSingle(), z = rd.ReadSingle(); m.places.Add((nm, new Vector2(x, z))); }
        int nt = rd.ReadInt32();
        for (int i = 0; i < nt; i++) { float x = rd.ReadSingle(), z = rd.ReadSingle(); byte k = rd.ReadByte(); float big = rd.ReadSingle(); m.trees.Add(new TreeSpot { x = x, z = z, kind = k, big = big }); }

        // the ground for the jobs
        m.Upload();
        m.ground.real = true;
        m.ground.cover = new NativeArray<byte>(cover, Allocator.Persistent);
        m.ground.oceanX = OceanEdge(m);
        // the buildings (after the ground: which way each faces is the side its street is on)
        var cands = new List<RealCand>(nbld + 512);
        foreach (var r in raw) m.Candidates(r.role, r.q, r.cover, r.hasH, r.h, r.levels, r.name, r.tag, r.outline, r.parts, cands);
        m.PlaceReal(cands);
        // (no tree in a street or a crossing, or within 1.8 m of one)
        m.trees.RemoveAll(t => m.TreeInStreet(t.x, t.z));
        m.EnsureServices();
        foreach (var p in decks) { p.index = m.buildings.Count; m.buildings.Add(p); }
        m.spawn = m.RealSpawn();
        return m;
    }

    static CityRect Piece(byte kind, byte sub, byte lanes, float x0, float z0, float x1, float z1, float hw)
    {
        float dx = x1 - x0, dz = z1 - z0, len = Mathf.Sqrt(dx * dx + dz * dz);
        float ux = dx / len, uz = dz / len;
        // (a little longer than its length, so pieces of one road meet without a gap at a bend)
        float hl = len * 0.5f + Mathf.Min(hw, 2f) * 0.5f;
        float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
        float ex = Mathf.Abs(ux) * hl + Mathf.Abs(uz) * hw, ez = Mathf.Abs(uz) * hl + Mathf.Abs(ux) * hw;
        return new CityRect { axis = 2, kind = kind, sub = sub, lanes = lanes, cx = cx, cz = cz, ux = ux, uz = uz, hl = hl, hw = hw, x0 = cx - ex, x1 = cx + ex, z0 = cz - ez, z1 = cz + ez };
    }

    // where the open Atlantic starts: east of Miami Beach's shore (the most easterly land, row by row, at its furthest west)
    static float OceanEdge(CityMap m)
    {
        float edge = m.half;
        for (int k = 0; k < m.n; k++)
        {
            for (int i = m.n - 1; i >= 0; i--)
                if (m.dist[i + m.n * k] >= 0f) { edge = Mathf.Min(edge, -m.half + (i + 1) * Cell); break; }
        }
        return Mathf.Max(edge, m.half - 1500f);
    }

    // ------------------------------------------------------------------ a real building
    static Quarter QuarterOf(byte q)
    {
        switch (q)
        {
            case 10: return Quarter.Brickell;
            case 11: return Quarter.Downtown;
            case 12: return Quarter.Edgewater;
            case 13: return Quarter.Wynwood;
            case 14: return Quarter.Overtown;
            case 15: return Quarter.LittleHavana;
            case 16: return Quarter.TheRoads;
            case 17: return Quarter.Islands;
            case 18: return Quarter.SouthBeach;
            case 19: return Quarter.MiamiBeach;
            case 20: return Quarter.Port;
            case 21: return Quarter.Park;
            default: return Quarter.Suburb;
        }
    }

    // a real building, as the city's own: where it stands, how big and how tall, what it's for come from the map;
    // its shape, walls, windows, rooms and roof are the city's own buildings (Dress, CityLooks), as everywhere else.
    // Our buildings stand square to the grid, so each footprint becomes one box: a nearly square one its own size,
    // a turned one the biggest square box inside it (never out over its street). A tower mapped in parts stands as
    // its parts (the podium and the tower on it, each its own building).
    class RealCand { public float x0, z0, x1, z1, area, h; public int floors, levels; public byte role, q, cv; public bool hasH; public string name, tag; public int seed; }

    void Candidates(byte role, byte qb, byte cv, bool hasH, float h, int levels, string name, string tag, Footprint outline, Footprint[] parts, List<RealCand> into)
    {
        var ring = outline.rings[0];
        float x0 = 1e9f, z0 = 1e9f;
        foreach (var v in ring) { x0 = Mathf.Min(x0, v.x); z0 = Mathf.Min(z0, v.y); }
        float area = Mathf.Abs(Area(ring));
        var q = QuarterOf(qb);
        var r = new System.Random((int)(x0 * 7.3f + z0 * 3.1f) ^ seed);
        float Rf() => (float)r.NextDouble();
        bool core = q == Quarter.Brickell || q == Quarter.Downtown || q == Quarter.Edgewater;
        bool beach = q == Quarter.SouthBeach || q == Quarter.MiamiBeach;

        // how tall, if the map doesn't say: by what it is and where
        int floors;
        if (levels > 0) floors = levels;
        else if (hasH && h > 0f) floors = Mathf.Max(1, Mathf.RoundToInt((h - 4.5f) / 3.3f) + 1);
        else
        {
            if (q == Quarter.Islands || q == Quarter.TheRoads || role == 11 || cv == 7 && area < 450f) floors = Rf() < 0.35f ? 2 : 1;
            else if (q == Quarter.SouthBeach) floors = 2 + r.Next(3);
            else if (core) floors = area > 1200f ? 4 + r.Next(5) : 2 + r.Next(3);
            else if (cv == 9 || q == Quarter.Port || q == Quarter.Wynwood) floors = 1 + (Rf() < 0.3f ? 1 : 0);
            else floors = 1 + r.Next(2);
        }
        floors = Mathf.Clamp(floors, 1, 90);

        // its boxes: each part standing on the ground (or its whole outline), each part as tall as it is
        float top = 0f; foreach (var p in parts) top = Mathf.Max(top, p.maxH);
        bool useParts = parts.Length > 0 && top > 1f;
        var pieces = useParts ? parts : new[] { outline };
        foreach (var p in pieces)
        {
            if (p.rings == null || p.rings.Length == 0 || p.rings[0].Length < 3) continue;
            int fl = useParts ? Mathf.Clamp(Mathf.RoundToInt(floors * p.maxH / top), 1, 90) : floors;
            if (!Fit(p.rings[0], out float bx0, out float bz0, out float bx1, out float bz1)) continue;
            into.Add(new RealCand { x0 = bx0, z0 = bz0, x1 = bx1, z1 = bz1, area = area, floors = fl, levels = levels, h = h, hasH = hasH, role = role, q = qb, cv = cv, name = name, tag = tag, seed = r.Next() });
        }
    }

    // a footprint's box, square to the grid. Turned less than 8 degrees: its own length and width round its middle.
    // More: the biggest square box inside it (worked out on a 0.5 m grid)
    static bool Fit(Vector2[] ring, out float x0, out float z0, out float x1, out float z1)
    {
        x0 = z0 = x1 = z1 = 0f;
        int n = ring.Length;
        if (n > 2 && (ring[0] - ring[n - 1]).sqrMagnitude < 1e-6f) n--;
        if (n < 3) return false;
        // the narrowest box round it, at any angle (one of its sides lies along one of the outline's edges)
        float best = float.MaxValue, bAng = 0f, bu0 = 0f, bu1 = 0f, bv0 = 0f, bv1 = 0f;
        for (int i = 0; i < n; i++)
        {
            Vector2 e = ring[(i + 1) % n] - ring[i];
            if (e.sqrMagnitude < 1e-4f) continue;
            e.Normalize(); var o = new Vector2(-e.y, e.x);
            float u0 = 1e9f, u1 = -1e9f, v0 = 1e9f, v1 = -1e9f;
            for (int k = 0; k < n; k++) { float u = Vector2.Dot(ring[k], e), v = Vector2.Dot(ring[k], o); u0 = Mathf.Min(u0, u); u1 = Mathf.Max(u1, u); v0 = Mathf.Min(v0, v); v1 = Mathf.Max(v1, v); }
            float a = (u1 - u0) * (v1 - v0);
            if (a < best) { best = a; bAng = Mathf.Atan2(e.y, e.x); bu0 = u0; bu1 = u1; bv0 = v0; bv1 = v1; }
        }
        if (best == float.MaxValue) return false;
        float ang = bAng * Mathf.Rad2Deg;
        float turn = Mathf.Repeat(ang + 45f, 90f) - 45f;   // (how far from square, -45 to 45)
        if (Mathf.Abs(turn) <= 8f)
        {
            Vector2 e = new Vector2(Mathf.Cos(bAng), Mathf.Sin(bAng)), o = new Vector2(-e.y, e.x);
            Vector2 c = e * ((bu0 + bu1) * 0.5f) + o * ((bv0 + bv1) * 0.5f);
            float lu = bu1 - bu0, lv = bv1 - bv0;
            bool uAlongX = Mathf.Abs(e.x) >= Mathf.Abs(e.y);
            float wx = uAlongX ? lu : lv, wz = uAlongX ? lv : lu;
            // (a little smaller by how far it's turned, so its corners stay inside the real one)
            float s = Mathf.Abs(Mathf.Sin(turn * Mathf.Deg2Rad));
            float fx = Mathf.Max(wx * 0.5f, wx - wz * s), fz = Mathf.Max(wz * 0.5f, wz - wx * s);
            x0 = c.x - fx * 0.5f; x1 = c.x + fx * 0.5f; z0 = c.y - fz * 0.5f; z1 = c.y + fz * 0.5f;
            return fx >= 3f && fz >= 3f;
        }
        // turned: the biggest square box inside, on a grid
        float ax0 = 1e9f, az0 = 1e9f, ax1 = -1e9f, az1 = -1e9f;
        for (int k = 0; k < n; k++) { ax0 = Mathf.Min(ax0, ring[k].x); az0 = Mathf.Min(az0, ring[k].y); ax1 = Mathf.Max(ax1, ring[k].x); az1 = Mathf.Max(az1, ring[k].y); }
        float g = Mathf.Max(0.5f, Mathf.Max(ax1 - ax0, az1 - az0) / 300f);
        int gx = Mathf.Max(1, Mathf.CeilToInt((ax1 - ax0) / g)), gz = Mathf.Max(1, Mathf.CeilToInt((az1 - az0) / g));
        var hgt = new int[gx]; var cross = new List<float>();
        int bestA = 0, rx0 = 0, rx1 = 0, rz0 = 0, rz1 = 0;
        var stack = new int[gx + 1];
        for (int z = 0; z < gz; z++)
        {
            // this row's cells inside (even-odd, their middles), stacked on the rows below
            float zc = az0 + (z + 0.5f) * g;
            cross.Clear();
            for (int i = 0, j = n - 1; i < n; j = i++)
                if ((ring[i].y > zc) != (ring[j].y > zc)) cross.Add((ring[j].x - ring[i].x) * (zc - ring[i].y) / (ring[j].y - ring[i].y) + ring[i].x);
            cross.Sort();
            int ci = 0;
            for (int x = 0; x < gx; x++)
            {
                float xc = ax0 + (x + 0.5f) * g;
                while (ci < cross.Count && cross[ci] <= xc) ci++;
                hgt[x] = (ci & 1) == 1 ? hgt[x] + 1 : 0;
            }
            // the biggest rectangle under this row's heights
            int sp = 0;
            for (int x = 0; x <= gx; x++)
            {
                int hh = x < gx ? hgt[x] : 0;
                while (sp > 0 && hgt[stack[sp - 1]] >= hh)
                {
                    int top = hgt[stack[--sp]];
                    int left = sp > 0 ? stack[sp - 1] + 1 : 0;
                    int a = top * (x - left);
                    if (a > bestA) { bestA = a; rx0 = left; rx1 = x; rz1 = z + 1; rz0 = z + 1 - top; }
                }
                if (x < gx) stack[sp++] = x;
            }
        }
        x0 = ax0 + rx0 * g; x1 = ax0 + rx1 * g; z0 = az0 + rz0 * g; z1 = az0 + rz1 * g;
        return x1 - x0 >= 3f && z1 - z0 >= 3f;
    }

    // the boxes put down: the tallest first; each one after kept off the streets and trimmed off the ones already
    // standing (it keeps its biggest side of them); too big ones split in two along their length
    void PlaceReal(List<RealCand> cands)
    {
        cands.Sort((a, b) => b.floors != a.floors ? b.floors.CompareTo(a.floors) : ((b.x1 - b.x0) * (b.z1 - b.z0)).CompareTo((a.x1 - a.x0) * (a.z1 - a.z0)));
        const float G = 64f;
        var grid = new Dictionary<long, List<int>>();
        var placed = new List<Rect>();
        long Key(int i, int k) => ((long)i << 32) ^ (uint)k;
        var near = new List<int>(); var seen = new HashSet<int>();
        foreach (var c in cands)
        {
            var queue = new List<Rect> { Rect.MinMaxRect(c.x0, c.z0, c.x1, c.z1) };
            // (too long: split, a 4 m alley between)
            for (int qi = 0; qi < queue.Count; qi++)
            {
                var r = queue[qi];
                if (r.width > 90f) { float m = r.xMin + r.width * 0.5f; queue[qi] = Rect.MinMaxRect(r.xMin, r.yMin, m - 2f, r.yMax); queue.Add(Rect.MinMaxRect(m + 2f, r.yMin, r.xMax, r.yMax)); qi--; continue; }
                if (r.height > 90f) { float m = r.yMin + r.height * 0.5f; queue[qi] = Rect.MinMaxRect(r.xMin, r.yMin, r.xMax, m - 2f); queue.Add(Rect.MinMaxRect(r.xMin, m + 2f, r.xMax, r.yMax)); qi--; continue; }
            }
            foreach (var r0 in queue)
            {
                var r = r0;
                if (!OffStreets(ref r)) continue;
                // off the ones standing
                bool ok = true;
                for (int pass = 0; pass < 8 && ok; pass++)
                {
                    near.Clear(); seen.Clear();
                    for (int i = Mathf.FloorToInt(r.xMin / G); i <= Mathf.FloorToInt(r.xMax / G); i++)
                        for (int k = Mathf.FloorToInt(r.yMin / G); k <= Mathf.FloorToInt(r.yMax / G); k++)
                            if (grid.TryGetValue(Key(i, k), out var l)) foreach (int j in l) if (seen.Add(j)) near.Add(j);
                    bool hit = false;
                    foreach (int j in near)
                    {
                        var p = placed[j];
                        if (r.xMax <= p.xMin + 0.05f || r.xMin >= p.xMax - 0.05f || r.yMax <= p.yMin + 0.05f || r.yMin >= p.yMax - 0.05f) continue;
                        hit = true;
                        // its biggest piece outside that one
                        Rect best = default; float ba = 0f;
                        void Try(Rect t) { if (t.width >= 3f && t.height >= 3f && t.width * t.height > ba) { ba = t.width * t.height; best = t; } }
                        Try(Rect.MinMaxRect(r.xMin, r.yMin, p.xMin, r.yMax));
                        Try(Rect.MinMaxRect(p.xMax, r.yMin, r.xMax, r.yMax));
                        Try(Rect.MinMaxRect(r.xMin, r.yMin, r.xMax, p.yMin));
                        Try(Rect.MinMaxRect(r.xMin, p.yMax, r.xMax, r.yMax));
                        if (ba <= 0f) { ok = false; break; }
                        r = best;
                    }
                    if (!hit) break;
                    if (pass == 7) ok = false;
                }
                if (!ok || r.width < 3f || r.height < 3f) continue;
                int idx = placed.Count; placed.Add(r);
                for (int i = Mathf.FloorToInt(r.xMin / G); i <= Mathf.FloorToInt(r.xMax / G); i++)
                    for (int k = Mathf.FloorToInt(r.yMin / G); k <= Mathf.FloorToInt(r.yMax / G); k++)
                        (grid.TryGetValue(Key(i, k), out var l) ? l : grid[Key(i, k)] = new List<int>()).Add(idx);
                RealBuilding(c, r);
            }
        }
    }

    // its sides moved in off any street, crossing or rail under them (false: nothing left)
    bool OffStreets(ref Rect r)
    {
        for (int it = 0; it < 80; it++)
        {
            bool moved = false;
            for (int side = 0; side < 4; side++)
            {
                bool bad = false;
                float len = side == 0 || side == 2 ? r.width : r.height;
                int nsm = Mathf.Max(3, Mathf.CeilToInt(len / 2f));
                for (int k = 0; k <= nsm && !bad; k++)
                {
                    float t = Mathf.Lerp(0.2f, len - 0.2f, k / (float)nsm);
                    float x = side == 1 ? r.xMax - 0.2f : side == 3 ? r.xMin + 0.2f : r.xMin + t;
                    float z = side == 0 ? r.yMin + 0.2f : side == 2 ? r.yMax - 0.2f : r.yMin + t;
                    int ri = ground.RectAt(x, z, out _);
                    if (ri >= 0) { byte kd = ground.rects[ri].kind; bad = kd == CityKind.Road || kd == CityKind.Crosswalk || kd == CityKind.Ballast || kd == CityKind.Platform; }
                }
                if (!bad) continue;
                moved = true;
                if (side == 0) r.yMin += 0.5f; else if (side == 2) r.yMax -= 0.5f; else if (side == 1) r.xMax -= 0.5f; else r.xMin += 0.5f;
                if (r.width < 3f || r.height < 3f) return false;
            }
            if (!moved) return true;
        }
        return false;
    }

    void RealBuilding(RealCand c, Rect box)
    {
        byte role = c.role, cv = c.cv; float area = c.area, h = c.h; bool hasH = c.hasH; string name = c.name;
        int floors = c.floors;
        var q = QuarterOf(c.q);
        var r = new System.Random(c.seed);
        float Rf() => (float)r.NextDouble();
        bool core = q == Quarter.Brickell || q == Quarter.Downtown || q == Quarter.Edgewater;
        bool beach = q == Quarter.SouthBeach || q == Quarter.MiamiBeach;

        // what it's for, if the map doesn't say: by its neighbourhood, the ground it's on, its size
        Role ro;
        if (role != 255) ro = (Role)role;
        else if (q == Quarter.Port || cv == 9) ro = Role.Warehouse;
        else if (q == Quarter.Wynwood) ro = floors >= 4 ? Role.Apartments : Rf() < 0.6f ? Role.Warehouse : Rf() < 0.5f ? Role.Shop : Role.Restaurant;
        else if (q == Quarter.Islands || q == Quarter.TheRoads) ro = floors >= 4 ? Role.Apartments : Role.House;
        else if (core) ro = floors >= 10 ? (q == Quarter.Downtown && Rf() < 0.55f || q == Quarter.Brickell && Rf() < 0.3f ? Role.Office : Rf() < 0.12f ? Role.Hotel : Role.Apartments)
            : floors >= 3 ? (Rf() < 0.5f ? Role.Office : Role.Apartments) : Rf() < 0.6f ? Role.Shop : Role.Restaurant;
        else if (beach) ro = floors >= 3 && (q == Quarter.SouthBeach && Rf() < 0.45f) ? Role.Hotel : cv == 8 && floors <= 2 ? (Rf() < 0.5f ? Role.Shop : Role.Restaurant) : floors <= 2 && area < 350f ? Role.House : Role.Apartments;
        else if (cv == 8) ro = floors <= 2 ? (Rf() < 0.55f ? Role.Shop : Rf() < 0.6f ? Role.Restaurant : Role.Supermarket) : Role.Office;
        else ro = floors <= 2 && area < 400f ? Role.House : Role.Apartments;
        if (ro == Role.House && floors > 3) ro = Role.Apartments;

        District dis = ro == Role.Warehouse || ro == Role.Factory ? District.Industry
            : ro == Role.House ? District.Houses
            : ro == Role.Shop || ro == Role.Restaurant || ro == Role.Supermarket ? District.Shops
            : ro == Role.Hotel && floors < 12 ? District.Hotel
            : floors >= 12 ? District.Towers : District.Midrise;
        if ((ro == Role.Shop || ro == Role.Restaurant) && floors >= 4) dis = District.Midrise;

        var b = new Building { use = Use.Building, district = dis, quarter = q, role = ro, seed = r.Next(), name = name, style = r.Next(3) };
        // (its cubes' grid: the box, and the margin CityFacades keeps for what stands out from the walls)
        const float M = CityFacades.Margin * 0.2f;
        b.x0 = Mathf.Floor((box.xMin - M) / 0.2f) * 0.2f; b.z0 = Mathf.Floor((box.yMin - M) / 0.2f) * 0.2f;
        b.x1 = Mathf.Ceil((box.xMax + M) / 0.2f) * 0.2f; b.z1 = Mathf.Ceil((box.yMax + M) / 0.2f) * 0.2f;
        b.y0 = 0.8f;
        b.groundH = dis == District.Industry ? 0f : 4.5f;
        b.floorH = dis == District.Industry ? Mathf.Clamp(hasH ? h - 1f : 6f + Rf() * 3f, 4f, 14f) : ro == Role.Office ? 3.8f : 3.2f;
        if (dis == District.Industry) floors = 1;
        b.floors = floors;
        b.height = (dis == District.Industry ? b.floorH : b.groundH + (b.floors - 1) * b.floorH) + 1f;
        b.front = FrontOfReal(b);
        b.index = buildings.Count;
        RealLook(b, r);
        buildings.Add(b);
    }

    bool TreeInStreet(float x, float z)
    {
        for (int k = 0; k < 9; k++)
        {
            float a = k * 0.785f, d = k == 8 ? 0f : 1.8f;
            int ri = ground.RectAt(x + Mathf.Cos(a) * d, z + Mathf.Sin(a) * d, out _);
            if (ri >= 0) { byte kd = ground.rects[ri].kind; if (kd == CityKind.Road || kd == CityKind.Crosswalk) return true; }
        }
        return false;
    }

    static float Area(Vector2[] p) { float a = 0f; for (int i = 0, j = p.Length - 1; i < p.Length; j = i++) a += (p[j].x + p[i].x) * (p[j].y - p[i].y); return a * 0.5f; }

    // which side faces its street: the side with the most street just outside it
    int FrontOfReal(Building b)
    {
        int best = 0, bestN = -1;
        for (int side = 0; side < 4; side++)
        {
            int count = 0;
            for (int k = 1; k <= 3; k++)
            {
                float t = k / 4f;
                for (float off = 2f; off <= 8f; off += 3f)
                {
                    float x = side == 1 ? b.x1 + off : side == 3 ? b.x0 - off : Mathf.Lerp(b.x0, b.x1, t);
                    float z = side == 0 ? b.z0 - off : side == 2 ? b.z1 + off : Mathf.Lerp(b.z0, b.z1, t);
                    int ri = ground.RectAt(x, z, out _);
                    if (ri >= 0) { byte kd = ground.rects[ri].kind; if (kd == CityKind.Road || kd == CityKind.Sidewalk || kd == CityKind.Crosswalk) count += kd == CityKind.Road ? 2 : 1; }
                }
            }
            if (count > bestN) { bestN = count; best = side; }
        }
        return best;
    }

    // is a point (world) inside a real building at a height (m over its ground)? (CityFacades: each storey's outline)
    public static bool InsideReal(Building b, float x, float z, float y)
    {
        if (b.shape == null) return x >= b.x0 && x <= b.x1 && z >= b.z0 && z <= b.z1;
        bool any = false;
        foreach (var f in b.shape)
        {
            if (y < f.minH - 0.5f || y > f.maxH - 0.5f) continue;
            any = true;
            if (InRings(f.rings, x, z)) return true;
        }
        // (a storey no part covers, at the bottom: the building's outline)
        if (!any && b.shapeBase != null && y < 1f) return InRings(b.shapeBase.rings, x, z);
        return false;
    }
    static bool InRings(Vector2[][] rings, float x, float z)
    {
        bool inside = false;
        foreach (var p in rings)
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                if ((p[i].y > z) != (p[j].y > z) && x < (p[j].x - p[i].x) * (z - p[i].y) / (p[j].y - p[i].y) + p[i].x) inside = !inside;
        return inside;
    }

    // ------------------------------------------------------------------ how each neighbourhood builds
    static readonly Color[] Deco = { new Color(0.62f, 0.86f, 0.80f), new Color(0.98f, 0.76f, 0.80f), new Color(0.80f, 0.74f, 0.92f), new Color(0.99f, 0.84f, 0.66f), new Color(0.70f, 0.86f, 0.97f), new Color(0.99f, 0.95f, 0.72f), new Color(0.97f, 0.97f, 0.95f), new Color(0.98f, 0.70f, 0.58f) };
    static readonly Color[] Stucco = { new Color(0.96f, 0.95f, 0.91f), new Color(0.95f, 0.91f, 0.82f), new Color(0.93f, 0.88f, 0.78f), new Color(0.97f, 0.97f, 0.96f), new Color(0.90f, 0.86f, 0.78f), new Color(0.94f, 0.90f, 0.86f) };
    static readonly Color[] Faded = { new Color(0.86f, 0.80f, 0.62f), new Color(0.78f, 0.84f, 0.72f), new Color(0.88f, 0.72f, 0.66f), new Color(0.72f, 0.80f, 0.86f), new Color(0.92f, 0.88f, 0.80f), new Color(0.84f, 0.70f, 0.76f), new Color(0.95f, 0.82f, 0.55f) };
    static readonly Color[] Murals = { new Color(0.95f, 0.25f, 0.45f), new Color(0.15f, 0.65f, 0.85f), new Color(0.98f, 0.78f, 0.12f), new Color(0.45f, 0.82f, 0.35f), new Color(0.6f, 0.35f, 0.85f), new Color(0.98f, 0.5f, 0.15f), new Color(0.12f, 0.12f, 0.14f), new Color(0.95f, 0.95f, 0.95f) };
    static readonly Color[] TowerGlass = { new Color(0.42f, 0.62f, 0.70f), new Color(0.30f, 0.48f, 0.58f), new Color(0.50f, 0.62f, 0.66f), new Color(0.26f, 0.36f, 0.44f), new Color(0.55f, 0.70f, 0.76f) };
    static readonly Color[] TowerConcrete = { new Color(0.94f, 0.94f, 0.92f), new Color(0.86f, 0.86f, 0.84f), new Color(0.90f, 0.88f, 0.84f), new Color(0.72f, 0.74f, 0.76f) };
    static readonly Color[] BarrelTile = { new Color(0.72f, 0.38f, 0.25f), new Color(0.78f, 0.47f, 0.30f), new Color(0.66f, 0.34f, 0.24f) };

    void RealLook(Building b, System.Random r)
    {
        float Rf() => (float)r.NextDouble();
        Color Pick(Color[] c) => c[r.Next(c.Length)];
        Color Shade(Color c, float a) { float k = 1f + (Rf() * 2f - 1f) * a; return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k)); }
        // the existing rules for its use (its insides, its sign, its windows' rhythm) first, then Miami over them
        b.wall = Shade(Pick(Stucco), 0.03f); b.trim = new Color(0.96f, 0.96f, 0.94f); b.glass = Shade(Pick(TowerGlass), 0.06f); b.roof = new Color(0.62f, 0.62f, 0.62f);
        int floors = b.floors; float height = b.height, groundH = b.groundH, floorH = b.floorH;
        Dress(b, r);
        b.floors = floors; b.height = height; b.groundH = groundH; b.floorH = floorH;   // (its real height stands)
        if (b.facade == Facade.Brick) b.facade = Facade.Punched;                         // (no brick in Miami: block and stucco)
        bool tower = b.district == District.Towers;
        switch (b.quarter)
        {
            case Quarter.SouthBeach:
                // Art Deco and MiMo: pastel stucco, white trim, ribbons of windows round the corners, flat roofs
                b.wall = Shade(Pick(Deco), 0.04f); b.trim = new Color(0.98f, 0.98f, 0.96f); b.accent = Pick(Deco);
                b.facade = tower ? Facade.Curtain : Rf() < 0.5f ? Facade.Ribbon : Facade.Punched;
                b.pitched = false; b.strip = !tower && Rf() < 0.5f; b.balconies = !tower && Rf() < 0.3f;
                b.awning = b.role == Role.Restaurant || b.role == Role.Shop || b.role == Role.Hotel && Rf() < 0.5f;
                break;
            case Quarter.MiamiBeach:
                b.wall = Shade(Rf() < 0.6f ? Pick(Stucco) : Pick(Deco), 0.04f);
                b.facade = tower ? (Rf() < 0.5f ? Facade.Curtain : Facade.Punched) : Rf() < 0.4f ? Facade.Ribbon : Facade.Punched;
                b.balconies = b.role == Role.Apartments || b.role == Role.Hotel; b.pitched = b.role == Role.House && Rf() < 0.6f;
                break;
            case Quarter.Brickell: case Quarter.Downtown: case Quarter.Edgewater:
                // glass towers and white concrete condos with balconies all the way up
                if (b.district == District.Towers || b.district == District.Midrise && b.floors >= 6)
                {
                    b.wall = Shade(Pick(TowerConcrete), 0.03f); b.glass = Shade(Pick(TowerGlass), 0.06f);
                    b.facade = b.role == Role.Office || Rf() < 0.45f ? Facade.Curtain : Facade.Ribbon;
                    b.balconies = b.role == Role.Apartments || b.role == Role.Hotel;
                }
                else { b.wall = Shade(Rf() < 0.6f ? Pick(Stucco) : Pick(Faded), 0.04f); b.facade = Rf() < 0.5f ? Facade.Punched : Facade.Ribbon; }
                b.pitched = false;
                break;
            case Quarter.Islands: case Quarter.TheRoads:
                // Mediterranean and modern villas: pale stucco, barrel tile roofs, big glass on the newer ones
                b.wall = Shade(Pick(Stucco), 0.03f); b.roof = Pick(BarrelTile);
                b.facade = Rf() < 0.3f ? Facade.Curtain : Facade.Punched;
                b.pitched = b.role == Role.House && b.facade != Facade.Curtain; b.balconies = b.role == Role.House ? Rf() < 0.4f : b.balconies;
                break;
            case Quarter.Wynwood:
                // warehouses painted in murals, a few new blocks
                b.wall = Shade(Pick(Murals), 0.05f); b.trim = Shade(Pick(Murals), 0.05f); b.accent = Pick(Murals);
                b.strip = true; b.pitched = false; b.facade = b.district == District.Industry ? Facade.Punched : b.facade;
                break;
            case Quarter.Overtown: case Quarter.LittleHavana:
                // low concrete block buildings in faded pastels, shops with awnings on the main streets
                b.wall = Shade(Pick(Faded), 0.05f); b.facade = Facade.Punched;
                b.pitched = b.role == Role.House && Rf() < 0.5f; b.awning = b.role == Role.Shop || b.role == Role.Restaurant;
                break;
            case Quarter.Port:
                b.wall = Shade(Rf() < 0.7f ? new Color(0.92f, 0.92f, 0.9f) : new Color(0.75f, 0.78f, 0.8f), 0.03f); b.pitched = false;
                break;
            default:
                b.wall = Shade(Rf() < 0.6f ? Pick(Stucco) : Pick(Faded), 0.04f);
                b.pitched = b.role == Role.House && Rf() < 0.7f;
                break;
        }
        if (b.role == Role.House && b.pitched) b.roof = Pick(BarrelTile);
    }

    // ------------------------------------------------------------------ where you start: Brickell, on the sidewalk
    Vector3 RealSpawn()
    {
        // (Brickell City Centre, 25.7668 N 80.1931 W)
        const float lat0 = 25.773f, lon0 = -80.165f;
        float phi = lat0 * Mathf.Deg2Rad;
        float mLat = 111132.954f - 559.822f * Mathf.Cos(2f * phi), mLon = 111412.84f * Mathf.Cos(phi) - 93.5f * Mathf.Cos(3f * phi);
        float cx = (-80.1931f - lon0) * mLon, cz = (25.7668f - lat0) * mLat;
        for (int k = 0; k < 600; k++)
        {
            float a = k * 2.4f, d = k * 0.8f;
            float x = cx + Mathf.Cos(a) * d, z = cz + Mathf.Sin(a) * d;
            int ri = ground.RectAt(x, z, out _);
            if (ri < 0 || ground.rects[ri].kind != CityKind.Sidewalk) continue;
            bool inside = false;
            foreach (var b in buildings) if (b.use == Use.Building && x > b.x0 - 1f && x < b.x1 + 1f && z > b.z0 - 1f && z < b.z1 + 1f && InsideReal(b, x, z, 1f)) { inside = true; break; }
            if (!inside) return new Vector3(x, CityGround.Walk, z);
        }
        return new Vector3(cx, CityGround.Walk, cz);
    }
}
