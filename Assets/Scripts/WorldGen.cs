using System.Collections.Generic;
using UnityEngine;

// Makes the world from a seed: the ground, the biomes (a ruined city and a forest, blending into each other),
// one-floor buildings to loot, trees, rocks and street clutter. Used by World. You don't add this anywhere.
//
// It only ever looks at the seed and the position, never at Unity's random numbers or the time, so every
// machine with the same seed makes exactly the same world, chunk by chunk, in any order, on any thread.
// Side view: x along the world (metres, 0 = where you start), y up (0 = the ground's base level).
public static class WorldGen
{
    // ================= Materials =================
    // What a pixel of the world is made of
    public enum M : byte { Empty, Grass, Topsoil, Dirt, Clay, Gravel, Rock, DeepRock, Asphalt, Concrete, Brick, Wood, Metal, Glass, Plaster, Rubble, Tile, TestTop, TestGrid, Count }

    // The ground itself (holds everything up: buildings stand on it, it never falls)
    public static bool Natural(byte m) => (m >= (byte)M.Grass && m <= (byte)M.Asphalt) || m == (byte)M.TestTop || m == (byte)M.TestGrid;

    // How much it takes to break (dirt 0.6 .. metal 2.5)
    public static float Strength(byte m)
    {
        switch ((M)m)
        {
            case M.Grass: case M.Topsoil: return 0.5f;
            case M.Dirt: return 0.6f;
            case M.Clay: return 0.8f;
            case M.Gravel: return 0.7f;
            case M.Rock: return 1.6f;
            case M.DeepRock: return 2.2f;
            case M.Asphalt: return 1.2f;
            case M.Concrete: return 1.5f;
            case M.Brick: return 1.2f;
            case M.Tile: return 1.1f;
            case M.Wood: return 0.9f;
            case M.Metal: return 2.5f;
            case M.Glass: return 0.15f;
            case M.Plaster: return 0.5f;
            case M.Rubble: return 0.4f;
            case M.TestTop: case M.TestGrid: return 0.8f;
            default: return 1f;
        }
    }

    // Weight of a piece of it, kg per square metre of the picture (for falling pieces)
    public static float Density(byte m)
    {
        switch ((M)m)
        {
            case M.Wood: return 180f;
            case M.Glass: return 250f;
            case M.Metal: return 400f;
            case M.Plaster: return 220f;
            default: return 600f;
        }
    }

    public const byte BackNone = 0, BackSoil = 1, BackDecor = 2;   // what the back layer is at a pixel

    public sealed class Settings
    {
        public int seed = 1337;
        public float ppm = 48f;            // pixels per metre
        public int chunk = 64;             // pixels per chunk side
        public bool testMap;               // a perfectly flat test floor with a grid on it, nothing else
        public Settings Copy() => (Settings)MemberwiseClone();
    }

    // One square of the world: what each pixel is, its colour, and the wall behind it
    public sealed class ChunkData
    {
        public Vector2Int key;
        public int size;
        public byte[] mat;                 // front layer: solid, you walk on it
        public Color32[] fore, back;       // colours; back = behind everything you touch (walls inside, trees, the soil of a crater)
        public byte[] backKind;
        public ChunkData(Vector2Int key, int size)
        {
            this.key = key; this.size = size;
            int n = size * size;
            mat = new byte[n]; fore = new Color32[n]; back = new Color32[n]; backKind = new byte[n];
        }
        // empty again (Generate leaves the sky untouched: it counts on everything starting empty)
        public void Clear()
        {
            System.Array.Clear(mat, 0, mat.Length); System.Array.Clear(fore, 0, fore.Length);
            System.Array.Clear(back, 0, back.Length); System.Array.Clear(backKind, 0, backKind.Length);
        }
    }

    // Chunk data is pooled (overwhelmed 5): each chunk is 40 KB of arrays, and crossing the land at 10 m/s brings in
    // about 90 chunks a second, so making them new was about 3.6 MB of garbage a second. Taken on any thread (the
    // chunks are made on the other cores); given back by World when a chunk is put away or a finished one isn't needed.
    private static readonly System.Collections.Concurrent.ConcurrentBag<ChunkData> spare = new System.Collections.Concurrent.ConcurrentBag<ChunkData>();
    private const int SpareMax = 160;   // (at most 6.4 MB waiting: more than a screenful of chunks turning over)
    public static ChunkData TakeChunk(Vector2Int key, int size)
    {
        while (spare.TryTake(out ChunkData d))
        {
            if (d.size != size) continue;   // (a world made with another chunk size: let it go)
            d.key = key; d.Clear();
            return d;
        }
        return new ChunkData(key, size);
    }
    public static void GiveChunk(ChunkData d) { if (d != null && spare.Count < SpareMax) spare.Add(d); }

    // ================= Noise (deterministic: integer hashing and plain arithmetic only) =================
    public static float Hash(int x, int y, int s)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)s * 1274126177u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xffffff) / 16777215f;
        }
    }

    private static int Fl(float v) { int i = (int)v; return v < i ? i - 1 : i; }
    private static float Sm(float t) => t * t * (3f - 2f * t);

    public static float Noise1(float x, int s)
    {
        int x0 = Fl(x);
        float t = Sm(x - x0);
        float a = Hash(x0, 0, s), b = Hash(x0 + 1, 0, s);
        return a + (b - a) * t;
    }

    public static float Noise2(float x, float y, int s)
    {
        int x0 = Fl(x), y0 = Fl(y);
        float tx = Sm(x - x0), ty = Sm(y - y0);
        float a = Hash(x0, y0, s), b = Hash(x0 + 1, y0, s), c = Hash(x0, y0 + 1, s), d = Hash(x0 + 1, y0 + 1, s);
        return (a + (b - a) * tx) * (1f - ty) + (c + (d - c) * tx) * ty;
    }

    public static float Fbm1(float x, int s, int oct = 3)
    {
        float v = 0f, amp = 0.5f, sum = 0f;
        for (int o = 0; o < oct; o++) { v += Noise1(x, s + o * 131) * amp; sum += amp; x *= 2.07f; amp *= 0.5f; }
        return v / sum;
    }

    public static float Fbm2(float x, float y, int s, int oct = 3)
    {
        float v = 0f, amp = 0.5f, sum = 0f;
        for (int o = 0; o < oct; o++) { v += Noise2(x, y, s + o * 131) * amp; sum += amp; x *= 2.07f; y *= 2.07f; amp *= 0.5f; }
        return v / sum;
    }

    private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    private static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
    private static float SmoothStep(float a, float b, float v) => Sm(Clamp01((v - a) / (b - a)));

    // ================= Biomes and the shape of the ground =================
    // 0 = ruined city, 1 = forest. Long stretches of each, blending over a few dozen metres.
    // The first 120 m either side of the start are always city.
    public static float Forest(Settings s, float xm)
    {
        float v = Fbm1(xm / 420f, s.seed + 11, 3);
        float f = SmoothStep(0.47f, 0.53f, v);
        float home = SmoothStep(120f, 180f, xm < 0f ? -xm : xm);
        return f * home;
    }

    // Ground height in metres before buildings flatten it
    public static float RawGround(Settings s, float xm)
    {
        if (s.testMap) return 0f;
        float city = (Noise1(xm / 70f, s.seed + 21) - 0.5f) * 0.5f;
        float hills = (Fbm1(xm / 55f, s.seed + 22, 3) - 0.5f) * 8f + (Noise1(xm / 11f, s.seed + 23) - 0.5f) * 0.9f;
        return Lerp(city, hills, Forest(s, xm));
    }

    // ================= Plots: buildings in the city, cabins in the forest =================
    public enum B : byte { House, Apartment, Grocery, Pharmacy, Police, GasStation, Warehouse, Hardware, Cabin }

    public sealed class Plot
    {
        public B type;
        public int id;                 // the same plot on every machine
        public float x0, x1;           // walls, outside edges (m)
        public float floor;            // the floor's top (m)
        public float height;           // inside, floor to ceiling (m)
        public float wall;             // wall thickness (m)
        public M wallMat, roofMat, floorMat;
        public bool gable;             // pointed roof
        public float damage;           // 0 tidy .. 1 wrecked
        public int seed;
        public float canopyX0, canopyX1;   // a gas station's forecourt roof
    }

    private const float CityCell = 20f, CabinCell = 90f;
    private static readonly Dictionary<long, Plot> plotCache = new Dictionary<long, Plot>();

    // Every plot whose footprint (plus a margin) touches x0..x1 metres
    public static List<Plot> PlotsIn(Settings s, float x0, float x1) => PlotsIn(s, x0, x1, new List<Plot>());
    // (into a list you keep: no garbage. It's emptied first)
    public static List<Plot> PlotsIn(Settings s, float x0, float x1, List<Plot> list)
    {
        list.Clear();
        if (s.testMap) return list;
        for (int i = Fl(x0 / CityCell) - 1; i <= Fl(x1 / CityCell) + 1; i++)
        {
            Plot p = CityPlot(s, i);
            if (p != null && p.x1 + 4f >= x0 && p.x0 - 4f <= x1) list.Add(p);
        }
        for (int i = Fl(x0 / CabinCell) - 1; i <= Fl(x1 / CabinCell) + 1; i++)
        {
            Plot p = CabinPlot(s, i);
            if (p != null && p.x1 + 4f >= x0 && p.x0 - 4f <= x1) list.Add(p);
        }
        return list;
    }

    // Already made? (checked before the maker is made: a lambda that captures s and i is a new object on every call,
    // even when the plot was cached, and these are asked for for every chunk and every ground lookup)
    private static bool Have(Settings s, int kind, int i, out Plot p)
    {
        long key = ((long)s.seed << 32) ^ ((long)kind << 28) ^ (uint)i;
        lock (plotCache) return plotCache.TryGetValue(key, out p);
    }

    private static Plot Cached(Settings s, int kind, int i, System.Func<Plot> make)
    {
        long key = ((long)s.seed << 32) ^ ((long)kind << 28) ^ (uint)i;
        lock (plotCache)
        {
            if (plotCache.TryGetValue(key, out Plot p)) return p;
        }
        Plot made = make();
        lock (plotCache)
        {
            if (plotCache.Count > 4000) plotCache.Clear();
            plotCache[key] = made;
        }
        return made;
    }

    private static Plot CityPlot(Settings s, int i) => Have(s, 1, i, out Plot p) ? p : MakeCityPlot(s, i);
    private static Plot MakeCityPlot(Settings s, int i) => Cached(s, 1, i, () =>
    {
        int seed = s.seed * 31 + i * 7919;
        float r(int k) => Hash(i, k, s.seed + 300);
        float cx = (i + 0.5f) * CityCell;
        if (Forest(s, cx) > 0.25f) return null;               // the forest has taken this street back
        if (r(0) < 0.16f) return null;                         // an empty lot
        var p = new Plot { id = 1000000 + i, seed = seed, damage = r(5) * r(6) * 1.2f };
        float pick = r(1);
        p.type = pick < 0.24f ? B.House : pick < 0.4f ? B.Apartment : pick < 0.54f ? B.Grocery : pick < 0.64f ? B.Pharmacy
               : pick < 0.72f ? B.Police : pick < 0.8f ? B.GasStation : pick < 0.91f ? B.Warehouse : B.Hardware;
        float width;
        switch (p.type)
        {
            case B.House: width = 8f + r(2) * 4f; p.height = 2.8f; p.wall = 0.3f; p.wallMat = r(3) < 0.5f ? M.Wood : M.Brick; p.roofMat = M.Wood; p.floorMat = M.Wood; p.gable = true; break;
            case B.Apartment: width = 12f + r(2) * 5f; p.height = 3.1f; p.wall = 0.35f; p.wallMat = r(3) < 0.5f ? M.Brick : M.Concrete; p.roofMat = M.Concrete; p.floorMat = M.Tile; break;
            case B.Grocery: width = 14f + r(2) * 5f; p.height = 3.4f; p.wall = 0.35f; p.wallMat = M.Concrete; p.roofMat = M.Concrete; p.floorMat = M.Tile; break;
            case B.Pharmacy: width = 9f + r(2) * 4f; p.height = 3.2f; p.wall = 0.35f; p.wallMat = M.Brick; p.roofMat = M.Concrete; p.floorMat = M.Tile; break;
            case B.Police: width = 13f + r(2) * 4f; p.height = 3.3f; p.wall = 0.4f; p.wallMat = M.Concrete; p.roofMat = M.Concrete; p.floorMat = M.Tile; break;
            case B.GasStation: width = 7f + r(2) * 2f; p.height = 3.0f; p.wall = 0.3f; p.wallMat = M.Concrete; p.roofMat = M.Metal; p.floorMat = M.Tile; break;
            case B.Warehouse: width = 16f + r(2) * 6f; p.height = 5.2f; p.wall = 0.25f; p.wallMat = M.Metal; p.roofMat = M.Metal; p.floorMat = M.Concrete; break;
            default: width = 10f + r(2) * 4f; p.height = 3.4f; p.wall = 0.35f; p.wallMat = M.Brick; p.roofMat = M.Concrete; p.floorMat = M.Concrete; break;
        }
        float room = CityCell - 2.2f - (p.type == B.GasStation ? 9f : 0f);
        width = width < room ? width : room;
        p.x0 = i * CityCell + 1.1f + r(4) * Mathf.Max(0f, room - width);
        p.x1 = p.x0 + width;
        if (p.type == B.GasStation)
        {
            bool canopyLeft = r(7) < 0.5f;
            if (canopyLeft) { p.x0 += 8.5f; p.x1 += 8.5f; p.canopyX0 = p.x0 - 8.5f; p.canopyX1 = p.x0 - 0.5f; }
            else { p.canopyX0 = p.x1 + 0.5f; p.canopyX1 = p.x1 + 8.5f; }
        }
        // Never right on top of where you start
        if (i == 0 || i == -1) { p.x0 = (i == 0 ? 6f : -6f - width); p.x1 = p.x0 + width; p.canopyX0 = p.canopyX1 = 0f; if (p.type == B.GasStation) p.type = B.Grocery; }
        p.floor = Round(RawGround(s, (p.x0 + p.x1) * 0.5f) + 0.05f, s);
        return p;
    });

    private static Plot CabinPlot(Settings s, int i) => Have(s, 2, i, out Plot p) ? p : MakeCabinPlot(s, i);
    private static Plot MakeCabinPlot(Settings s, int i) => Cached(s, 2, i, () =>
    {
        float cx = (i + 0.5f) * CabinCell;
        if (Forest(s, cx) < 0.9f || Hash(i, 0, s.seed + 400) > 0.45f) return null;
        var p = new Plot { id = 2000000 + i, seed = s.seed * 17 + i * 104729, type = B.Cabin, height = 2.6f, wall = 0.35f,
                           wallMat = M.Wood, roofMat = M.Wood, floorMat = M.Wood, gable = true, damage = Hash(i, 1, s.seed + 400) * 0.6f };
        float width = 7f + Hash(i, 2, s.seed + 400) * 3f;
        p.x0 = cx - width * 0.5f + (Hash(i, 3, s.seed + 400) - 0.5f) * 30f;
        p.x1 = p.x0 + width;
        p.floor = Round(RawGround(s, cx) + 0.1f, s);
        return p;
    });

    private static float Round(float m, Settings s) => Fl(m * s.ppm + 0.5f) / s.ppm;

    // Ground height in metres, with buildings sitting on flattened ground
    public static float Ground(Settings s, float xm, List<Plot> plots)
    {
        float h = RawGround(s, xm);
        if (plots == null) return h;
        foreach (Plot p in plots)
        {
            float a = Mathf.Min(p.x0, p.type == B.GasStation ? p.canopyX0 : p.x0) - 1.5f, b = Mathf.Max(p.x1, p.type == B.GasStation ? p.canopyX1 : p.x1) + 1.5f;
            if (xm < a - 2.5f || xm > b + 2.5f) continue;
            float w = xm < a ? 1f - (a - xm) / 2.5f : xm > b ? 1f - (xm - b) / 2.5f : 1f;
            h = Lerp(h, p.floor, Sm(Clamp01(w)));
        }
        return h;
    }

    // Where you start: a clear patch of street near x = 0
    public static Vector2 SpawnPoint(Settings s)
    {
        float x = 0f;
        var plots = PlotsIn(s, -20f, 20f);
        return new Vector2(x, Ground(s, x, plots));
    }

    // ================= Loot spots =================
    public enum Box : byte { Cabinet, Fridge, Shelf, Locker, Crate, Counter, Medicine, Toolbox, Wardrobe, Trash }

    public struct Container
    {
        public int id;                 // the same container on every machine
        public Box box;
        public float x, y;             // metres: bottom middle
        public B where;                // what kind of building: decides what's in it
    }

    public static List<Container> ContainersIn(Settings s, float x0, float x1)
    {
        var list = new List<Container>();
        if (s.testMap) return list;
        foreach (Plot p in PlotsIn(s, x0, x1))
        {
            int k = 0;
            void Add(Box b, float x) { if (x >= x0 && x < x1) list.Add(new Container { id = p.id * 16 + k, box = b, x = x, y = p.floor, where = p.type }); k++; }
            float a = p.x0 + p.wall + 0.8f, b2 = p.x1 - p.wall - 0.8f, w = b2 - a;
            float r(int q) => Hash(p.id, q, s.seed + 500);
            switch (p.type)
            {
                case B.House: Add(Box.Fridge, a + w * 0.12f); Add(Box.Cabinet, a + w * (0.35f + r(1) * 0.15f)); Add(Box.Wardrobe, a + w * 0.85f); break;
                case B.Apartment: Add(Box.Fridge, a + w * 0.08f); Add(Box.Cabinet, a + w * 0.3f); Add(Box.Wardrobe, a + w * 0.62f); Add(Box.Cabinet, a + w * 0.9f); break;
                case B.Grocery: Add(Box.Fridge, a + w * 0.06f); Add(Box.Shelf, a + w * 0.3f); Add(Box.Shelf, a + w * 0.52f); Add(Box.Shelf, a + w * 0.74f); Add(Box.Counter, a + w * 0.95f); break;
                case B.Pharmacy: Add(Box.Medicine, a + w * 0.15f); Add(Box.Medicine, a + w * 0.5f); Add(Box.Counter, a + w * 0.88f); break;
                case B.Police: Add(Box.Locker, a + w * 0.1f); Add(Box.Locker, a + w * 0.22f); Add(Box.Cabinet, a + w * 0.55f); Add(Box.Locker, a + w * 0.9f); break;
                case B.GasStation: Add(Box.Shelf, a + w * 0.3f); Add(Box.Counter, a + w * 0.8f); break;
                case B.Warehouse: Add(Box.Crate, a + w * 0.1f); Add(Box.Crate, a + w * 0.3f); Add(Box.Toolbox, a + w * 0.55f); Add(Box.Crate, a + w * 0.8f); break;
                case B.Hardware: Add(Box.Toolbox, a + w * 0.15f); Add(Box.Shelf, a + w * 0.45f); Add(Box.Shelf, a + w * 0.7f); Add(Box.Counter, a + w * 0.92f); break;
                case B.Cabin: Add(Box.Cabinet, a + w * 0.2f); Add(Box.Crate, a + w * 0.75f); break;
            }
        }
        // a few bins along the city streets
        for (int i = Fl(x0 / 13f) - 1; i <= Fl(x1 / 13f) + 1; i++)
        {
            float x = (i + 0.3f + Hash(i, 0, s.seed + 600) * 0.4f) * 13f;
            if (x < x0 || x >= x1 || Hash(i, 1, s.seed + 600) > 0.35f || Forest(s, x) > 0.2f) continue;
            bool inside = false;
            foreach (Plot p in PlotsIn(s, x - 1f, x + 1f)) if (x > p.x0 - 1f && x < p.x1 + 1f) inside = true;
            if (!inside) list.Add(new Container { id = 3000000 + i, box = Box.Trash, x = x, y = Ground(s, x, PlotsIn(s, x - 1f, x + 1f)), where = B.House });
        }
        return list;
    }

    // ================= Colours =================
    public static Color32 C(int rgb, int a = 255) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)a);
    private static Color32 Mix(Color32 a, Color32 b, float t)
    {
        t = Clamp01(t);
        return new Color32((byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t), (byte)(a.a + (b.a - a.a) * t));
    }
    private static Color32 Mul(Color32 a, float k) =>
        new Color32((byte)Mathf.Min(255f, a.r * k), (byte)Mathf.Min(255f, a.g * k), (byte)Mathf.Min(255f, a.b * k), a.a);

    // What a pixel of this material looks like here (pixel texture: grain, cracks, bricks, planks...)
    public static Color32 MatColor(Settings s, byte m, int gx, int gy)
    {
        float ppm = s.ppm, n = Hash(gx, gy, s.seed + 1 + m), lo = Noise2(gx / (0.35f * ppm), gy / (0.35f * ppm), s.seed + 2 + m);
        switch ((M)m)
        {
            case M.Grass: return Mix(C(0x4F7A2C), C(0x6E9A3A), n * 0.6f + lo * 0.4f);
            case M.Topsoil: { Color32 c = Mix(C(0x3E2A1A), C(0x523825), lo); if (n < 0.05f) c = C(0x6A5038); return c; }
            case M.Dirt: { Color32 c = Mix(C(0x5E4029), C(0x765237), lo * 0.7f + n * 0.3f); if (n > 0.97f) c = C(0x8A7A66); return c; }
            case M.Clay: return Mix(C(0x6E4A34), C(0x82583E), lo * 0.6f + n * 0.4f);
            case M.Gravel: { Color32 c = Mix(C(0x6A645C), C(0x8C857A), n); if (Hash(gx / 2, gy / 2, s.seed + 9) < 0.3f) c = Mul(c, 0.78f); return c; }
            case M.Rock:
            {
                float strata = Noise2(gx / (2.5f * ppm), gy / (0.25f * ppm), s.seed + 31);
                Color32 c = Mix(C(0x5C5A58), C(0x7E7A74), strata * 0.7f + n * 0.3f);
                if (Mathf.Abs(Noise2(gx / (1.4f * ppm), gy / (0.9f * ppm), s.seed + 32) - 0.5f) < 0.006f) c = Mul(c, 0.7f);   // the odd crack
                return c;
            }
            case M.DeepRock: return Mix(C(0x403E44), C(0x57545C), lo * 0.6f + n * 0.4f);
            case M.Asphalt: { Color32 c = Mix(C(0x2E2E32), C(0x3E3E44), n); if (n > 0.96f) c = C(0x5A5A60); return c; }
            case M.Concrete:
            {
                Color32 c = Mix(C(0x8E8A82), C(0xA29E95), lo * 0.5f + n * 0.5f);
                if (Mathf.Abs(Noise2(gx / (0.9f * ppm), gy / (0.9f * ppm), s.seed + 41) - 0.5f) < 0.012f) c = Mul(c, 0.62f);   // cracks
                if (Noise2(gx / (0.5f * ppm), gy / (1.5f * ppm), s.seed + 42) < 0.18f) c = Mul(c, 0.82f);                      // water stains
                return c;
            }
            case M.Brick:
            {
                int bw = Mathf.Max(4, Fl(0.23f * ppm)), bh = Mathf.Max(2, Fl(0.075f * ppm));
                int row = Fl(gy / (float)bh), off = (row & 1) * bw / 2;
                bool mortar = ((gy % bh) + bh) % bh == 0 || (((gx + off) % bw) + bw) % bw == 0;
                if (mortar) return Mix(C(0xA49A8C), C(0xB8AE9E), n);
                float brick = Hash(Fl((gx + off) / (float)bw), row, s.seed + 43);
                return Mix(Mix(C(0x7E3A2A), C(0x9C4C34), brick), C(0x6A3226), n * 0.25f);
            }
            case M.Tile:
            {
                int t = Mathf.Max(3, Fl(0.3f * ppm));
                bool grout = ((gx % t) + t) % t == 0;
                return grout ? C(0x6E6A64) : Mix(C(0xB6B0A4), C(0xC8C2B6), Hash(Fl(gx / (float)t), 0, s.seed + 44) * 0.6f + n * 0.4f);
            }
            case M.Wood:
            {
                int pl = Mathf.Max(3, Fl(0.14f * ppm));
                int plank = Fl(gy / (float)pl);
                bool gap = ((gy % pl) + pl) % pl == 0;
                if (gap) return C(0x3A2616);
                float grain = Noise2(gx / (0.6f * ppm), gy / (0.04f * ppm) + plank * 7f, s.seed + 45);
                Color32 c = Mix(Mix(C(0x7A532E), C(0x96683A), Hash(plank, 0, s.seed + 46)), C(0x5C3E22), grain * 0.5f);
                if (Hash(gx, plank, s.seed + 47) < 0.004f) c = C(0x3E2A18);       // a knot
                return c;
            }
            case M.Metal:
            {
                int rib = Mathf.Max(3, Fl(0.1f * ppm));
                float k = (((gx % rib) + rib) % rib) / (float)rib;
                Color32 c = Mix(C(0x6E767E), C(0x949CA4), k < 0.5f ? k * 2f : 2f - k * 2f);
                float rust = Noise2(gx / (0.4f * ppm), gy / (0.4f * ppm), s.seed + 48);
                if (rust < 0.3f) c = Mix(c, C(0x8A4E2A), (0.3f - rust) * 3f);
                return c;
            }
            case M.Glass: { Color32 c = Mix(C(0x8EB8C8, 150), C(0xB6D6E2, 170), n * 0.3f); if (((gx + gy) % Mathf.Max(6, Fl(0.6f * ppm))) == 0) c = C(0xE6F4FA, 200); return c; }
            case M.Plaster: return Mix(C(0xB8AE9C), C(0xC8BEAC), lo * 0.5f + n * 0.5f);
            case M.TestTop:
            {
                // the cream top, a faint grain, a darker lip where it meets the side
                Color32 c = Mix(C(0xD6CFBF), C(0xE2DCCD), n * 0.5f + lo * 0.5f);
                if (Mathf.Abs(Noise2(gx / (1.2f * ppm), gy / (0.3f * ppm), s.seed + 71) - 0.5f) < 0.01f) c = Mul(c, 0.93f);
                return c;
            }
            case M.TestGrid:
            {
                // slate blue with a light grid every half metre (lines in world space, so they run on across chunks)
                int cell = Mathf.Max(4, Fl(0.5f * ppm));
                int lx = ((gx % cell) + cell) % cell, ly = ((gy % cell) + cell) % cell;
                Color32 c = Mix(C(0x4C4C62), C(0x52526A), n * 0.6f + lo * 0.4f);
                if (lx == 0 || ly == 0) c = Mix(C(0x72728C), C(0x7A7A94), n);
                else if (lx == 1 || ly == cell - 1) c = Mul(c, 1.04f);
                return c;
            }
            case M.Rubble:
            {
                float pick = Hash(gx / 3, gy / 3, s.seed + 49);
                Color32 c = pick < 0.35f ? C(0x8C887E) : pick < 0.6f ? C(0x7E3A2A) : pick < 0.8f ? C(0x6A645C) : C(0x9E968A);
                return Mul(c, 0.8f + n * 0.3f);
            }
        }
        return C(0xFF00FF);
    }

    // The soil you see behind a crater: the same material, much darker
    public static Color32 BackSoilColor(Settings s, byte m, int gx, int gy) => Mul(MatColor(s, m, gx, gy), 0.42f);

    // ================= Making a chunk =================
    // Fills in one chunk of the world. Safe to call from any thread.
    [System.ThreadStatic] private static List<Plot> genPlots;   // (one per core making chunks)
    public static void Generate(Settings s, ChunkData d)
    {
        if (s.testMap) { TestFloor(s, d); return; }
        int Cn = d.size, gx0 = d.key.x * Cn, gy0 = d.key.y * Cn;
        float ppm = s.ppm;
        float xm0 = gx0 / ppm, xm1 = (gx0 + Cn) / ppm;
        var plots = PlotsIn(s, xm0 - 6f, xm1 + 6f, genPlots ??= new List<Plot>());
        var cv = new Canvas(s, d);

        // The ground, column by column
        for (int x = 0; x < Cn; x++)
        {
            int gx = gx0 + x;
            float xm = (gx + 0.5f) / ppm;
            float forest = Forest(s, xm);
            int surf = Fl(Ground(s, xm, plots) * ppm);        // the top pixel of the ground is surf - 1
            if (gy0 >= surf && gy0 - surf > ppm * 30f) continue;   // high sky: nothing here
            bool road = forest < 0.5f;
            float soil = 2.2f + Noise1(xm / 7f, s.seed + 51) * 2.5f, rock = soil + 3f + Noise1(xm / 13f, s.seed + 52) * 4f;
            for (int y = 0; y < Cn; y++)
            {
                int gy = gy0 + y;
                if (gy >= surf) continue;
                float depth = (surf - gy) / ppm;
                byte m;
                if (road) m = depth < 0.22f ? (byte)M.Asphalt : depth < 0.5f ? (byte)M.Gravel : depth < soil ? (byte)M.Dirt : depth < rock ? (byte)M.Clay : (byte)M.Rock;
                else m = depth < 3f / ppm ? (byte)M.Grass : depth < 0.4f ? (byte)M.Topsoil : depth < soil ? (byte)M.Dirt : depth < rock ? (byte)M.Clay : (byte)M.Rock;
                if (depth > 25f + Noise1(xm / 20f, s.seed + 53) * 6f) m = (byte)M.DeepRock;
                // round stones buried in the soil, the odd pocket of gravel
                if (m == (byte)M.Dirt || m == (byte)M.Clay || m == (byte)M.Topsoil)
                {
                    if (Pebble(s, gx, gy)) m = (byte)M.Rock;
                    else if (Noise2(gx / (0.7f * ppm), gy / (0.7f * ppm), s.seed + 54) < 0.06f) m = (byte)M.Gravel;
                }
                int i = y * Cn + x;
                d.mat[i] = m;
                d.fore[i] = MatColor(s, m, gx, gy);
                d.back[i] = BackSoilColor(s, m, gx, gy);
                d.backKind[i] = BackSoil;
            }
        }

        // What stands on it
        foreach (Plot p in plots)
        {
            if (p.type == B.Cabin) Cabin(cv, p); else Building(cv, p);
        }
        Forest(cv, plots);
        Street(cv, plots);
    }

    // A stone: one chance per little cell of ground, a rounded lump somewhere in it
    private static bool Pebble(Settings s, int gx, int gy)
    {
        float cell = 0.32f * s.ppm;
        int cx = Fl(gx / cell), cy = Fl(gy / cell);
        for (int oy = -1; oy <= 1; oy++)
            for (int ox = -1; ox <= 1; ox++)
            {
                int qx = cx + ox, qy = cy + oy;
                if (Hash(qx, qy, s.seed + 55) > 0.3f) continue;
                float px = (qx + Hash(qx, qy, s.seed + 56)) * cell, py = (qy + Hash(qx, qy, s.seed + 57)) * cell;
                float r = (0.03f + Hash(qx, qy, s.seed + 58) * 0.09f) * s.ppm, sq = 0.6f + Hash(qx, qy, s.seed + 59) * 0.5f;
                float dx = gx + 0.5f - px, dy = (gy + 0.5f - py) / sq;
                if (dx * dx + dy * dy < r * r) return true;
            }
        return false;
    }

    // The test map: the ground is flat at y = 0, forever, a cream top over grid lines all the way down
    private static void TestFloor(Settings s, ChunkData d)
    {
        int Cn = d.size, gx0 = d.key.x * Cn, gy0 = d.key.y * Cn;
        int top = Mathf.Max(3, Fl(0.12f * s.ppm));                // thickness of the cream top
        for (int y = 0; y < Cn; y++)
        {
            int gy = gy0 + y;
            if (gy >= 0) continue;                                    // above ground: empty
            for (int x = 0; x < Cn; x++)
            {
                int gx = gx0 + x, i = y * Cn + x;
                byte m = gy >= -top ? (byte)M.TestTop : (byte)M.TestGrid;
                Color32 c = MatColor(s, m, gx, gy);
                if (gy == -top - 1) c = Mul(c, 0.7f);                 // the shadow under the top's edge
                d.mat[i] = m;
                d.fore[i] = c;
                d.back[i] = BackSoilColor(s, m, gx, gy);
                d.backKind[i] = BackSoil;
            }
        }
    }

    // ================= Drawing into a chunk (world pixel coordinates, clipped to the chunk) =================
    public sealed class Canvas
    {
        public readonly Settings s;
        public readonly ChunkData d;
        public readonly int gx0, gy0, n;
        public readonly float ppm;
        public Canvas(Settings s, ChunkData d) { this.s = s; this.d = d; n = d.size; gx0 = d.key.x * n; gy0 = d.key.y * n; ppm = s.ppm; }
        public int P(float m) => Fl(m * ppm);
        public bool In(int gx, int gy) => gx >= gx0 && gy >= gy0 && gx < gx0 + n && gy < gy0 + n;
        public bool Touches(float x0, float y0, float x1, float y1) => P(x1) >= gx0 && P(x0) < gx0 + n && P(y1) >= gy0 && P(y0) < gy0 + n;
        public byte Mat(int gx, int gy) => In(gx, gy) ? d.mat[(gy - gy0) * n + gx - gx0] : (byte)0;

        public void Fore(int gx, int gy, M m) => Fore(gx, gy, m, MatColor(s, (byte)m, gx, gy));
        public void Fore(int gx, int gy, M m, Color32 c)
        {
            if (!In(gx, gy)) return;
            int i = (gy - gy0) * n + gx - gx0;
            d.mat[i] = (byte)m;
            d.fore[i] = m == M.Empty ? new Color32(0, 0, 0, 0) : c;
        }
        public void Clear(int gx, int gy) => Fore(gx, gy, M.Empty, default);
        public void Back(int gx, int gy, Color32 c, byte kind = BackDecor)
        {
            if (!In(gx, gy)) return;
            int i = (gy - gy0) * n + gx - gx0;
            if (d.backKind[i] == BackSoil && kind == BackDecor && d.mat[i] != 0) return;   // never paint decor over buried soil
            d.back[i] = c;
            d.backKind[i] = c.a == 0 ? BackNone : kind;
        }
        public void ClearBack(int gx, int gy) { if (!In(gx, gy)) return; int i = (gy - gy0) * n + gx - gx0; d.back[i] = default; d.backKind[i] = BackNone; }

        // the pixel range of a box in metres, clipped to this chunk
        public bool Range(float x0, float y0, float x1, float y1, out int a, out int b, out int c, out int e)
        {
            a = Mathf.Max(P(x0), gx0); b = Mathf.Min(P(x1) - 1, gx0 + n - 1);
            c = Mathf.Max(P(y0), gy0); e = Mathf.Min(P(y1) - 1, gy0 + n - 1);
            return a <= b && c <= e;
        }

        public void ForeBox(float x0, float y0, float x1, float y1, M m)
        {
            if (!Range(x0, y0, x1, y1, out int a, out int b, out int c, out int e)) return;
            for (int gy = c; gy <= e; gy++) for (int gx = a; gx <= b; gx++) Fore(gx, gy, m);
        }
        public void ClearBox(float x0, float y0, float x1, float y1)
        {
            if (!Range(x0, y0, x1, y1, out int a, out int b, out int c, out int e)) return;
            for (int gy = c; gy <= e; gy++) for (int gx = a; gx <= b; gx++) Clear(gx, gy);
        }
        public void BackBox(float x0, float y0, float x1, float y1, Color32 col)
        {
            if (!Range(x0, y0, x1, y1, out int a, out int b, out int c, out int e)) return;
            for (int gy = c; gy <= e; gy++) for (int gx = a; gx <= b; gx++) Back(gx, gy, col);
        }
        public void BackDisc(float cx, float cy, float r, System.Func<int, int, float, Color32> col)
        {
            if (!Range(cx - r, cy - r, cx + r, cy + r, out int a, out int b, out int c, out int e)) return;
            float rp = r * ppm, px = cx * ppm, py = cy * ppm;
            for (int gy = c; gy <= e; gy++)
                for (int gx = a; gx <= b; gx++)
                {
                    float dx = gx + 0.5f - px, dy = gy + 0.5f - py, dd = dx * dx + dy * dy;
                    if (dd > rp * rp) continue;
                    Color32 k = col(gx, gy, Mathf.Sqrt(dd) / rp);
                    if (k.a > 0) Back(gx, gy, k);
                }
        }
        // a line in the back layer, wd metres thick
        public void BackLine(float x0, float y0, float x1, float y1, float wd0, float wd1, Color32 col, Color32 shade)
        {
            float len = Mathf.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            float wmax = Mathf.Max(wd0, wd1) * 0.5f;
            if (!Touches(Mathf.Min(x0, x1) - wmax, Mathf.Min(y0, y1) - wmax, Mathf.Max(x0, x1) + wmax, Mathf.Max(y0, y1) + wmax)) return;
            int steps = Mathf.Max(2, Fl(len * ppm * 1.5f));
            for (int k = 0; k <= steps; k++)
            {
                float t = k / (float)steps, x = x0 + (x1 - x0) * t, y = y0 + (y1 - y0) * t, wd = (wd0 + (wd1 - wd0) * t) * 0.5f;
                Range(x - wd, y - wd, x + wd, y + wd, out int a, out int b, out int c, out int e);
                for (int gy = c; gy <= e; gy++)
                    for (int gx = a; gx <= b; gx++)
                    {
                        float dx = (gx + 0.5f) / ppm - x, dy = (gy + 0.5f) / ppm - y;
                        if (dx * dx + dy * dy > wd * wd) continue;
                        Back(gx, gy, dx < -wd * 0.3f ? shade : col);       // the side away from the light, darker
                    }
            }
        }
    }

    // ================= Buildings =================
    private static Color32 Wallpaper(Settings st, Plot p, int gx, int gy, float ppm, int seed)
    {
        float r = Hash(p.id, 9, seed);
        Color32 a, b;
        switch (p.type)
        {
            case B.Pharmacy: a = C(0xD8DCD2); b = C(0xC6CEC2); break;
            case B.Police: a = C(0x9AA6B2); b = C(0x8A96A2); break;
            case B.Grocery: case B.GasStation: a = C(0xD2C8AE); b = C(0xC0B698); break;
            case B.Warehouse: a = C(0x6A6E72); b = C(0x5E6266); break;
            case B.Hardware: a = C(0xB8AA88); b = C(0xA89A78); break;
            case B.Cabin: return Mul(MatColor(st, (byte)M.Wood, gx, gy), 0.62f);
            default: a = r < 0.33f ? C(0xA88E72) : r < 0.66f ? C(0x8C9A86) : C(0xA67E7A); b = Mul(a, 0.9f); break;
        }
        int stripe = Mathf.Max(3, Fl(0.18f * ppm));
        Color32 c = ((gx % stripe) + stripe) % stripe < stripe / 2 ? a : b;
        float stain = Noise2(gx / (0.8f * ppm), gy / (1.6f * ppm), seed + p.id);
        if (stain < 0.25f) c = Mix(c, C(0x5A4A36), (0.25f - stain) * 2.2f);
        return Mul(c, 0.72f);                                   // it's inside: in shade
    }

    private static void Building(Canvas cv, Plot p)
    {
        Settings s = cv.s;
        float ppm = cv.ppm, f = p.floor, H = p.height, t = p.wall, slab = 0.25f;
        float roofTop = f + H + 0.3f + (p.gable ? 2.2f : 0.6f);
        if (!cv.Touches(Mathf.Min(p.x0, p.canopyX0 == 0 ? p.x0 : p.canopyX0) - 1f, f - 2f, Mathf.Max(p.x1, p.canopyX1) + 1f, roofTop + 2f)) return;
        int seed = s.seed + p.id;
        float R(int k) => Hash(p.id, k, s.seed + 700);

        // Foundation under it, and a clean floor slab
        cv.ForeBox(p.x0, f - 1.2f, p.x1, f - slab, M.Concrete);
        cv.ForeBox(p.x0, f - slab, p.x1, f, p.floorMat);

        // Inside: the back wall (wallpaper, skirting, windows), seen through the cut-away front
        float ix0 = p.x0 + t, ix1 = p.x1 - t;
        if (cv.Range(ix0, f, ix1, f + H, out int a, out int b, out int c, out int e))
            for (int gy = c; gy <= e; gy++)
                for (int gx = a; gx <= b; gx++)
                {
                    float ym = (gy + 0.5f) / ppm - f;
                    Color32 col = ym < 0.12f ? C(0x4A3A2C) : Wallpaper(s, p, gx, gy, ppm, s.seed);
                    cv.Back(gx, gy, col);
                }
        // windows along the back wall: some intact (dark glass with a reflection), some smashed (the sky shows through)
        float winW = p.type == B.Warehouse ? 1.6f : 1.1f, winY0 = f + (p.type == B.Warehouse ? 3.2f : 1.0f), winY1 = winY0 + (p.type == B.Warehouse ? 1.0f : 1.2f);
        int wins = Mathf.Max(1, Fl((ix1 - ix0) / 3.2f));
        for (int k = 0; k < wins; k++)
        {
            float cx = ix0 + (k + 0.5f) * (ix1 - ix0) / wins;
            if ((p.type == B.Grocery || p.type == B.Pharmacy || p.type == B.Hardware) && k % 2 == 1) continue;
            bool smashed = Hash(p.id, 20 + k, s.seed) < 0.3f + p.damage * 0.5f;
            if (!cv.Range(cx - winW * 0.5f - 0.08f, winY0 - 0.08f, cx + winW * 0.5f + 0.08f, winY1 + 0.08f, out a, out b, out c, out e)) continue;
            for (int gy = c; gy <= e; gy++)
                for (int gx = a; gx <= b; gx++)
                {
                    float xm = (gx + 0.5f) / ppm, ym = (gy + 0.5f) / ppm;
                    bool frame = xm < cx - winW * 0.5f || xm > cx + winW * 0.5f || ym < winY0 || ym > winY1 || Mathf.Abs(xm - cx) < 0.03f;
                    if (frame) { cv.Back(gx, gy, C(0x5A4A3A)); continue; }
                    if (smashed && Noise2(gx / (0.25f * ppm), gy / (0.25f * ppm), seed + k) > 0.3f) { cv.ClearBack(gx, gy); continue; }
                    float refl = (xm - cx) + (ym - winY0) * 0.6f;
                    cv.Back(gx, gy, Mathf.Repeat(refl * 2f, 1f) < 0.15f ? C(0x6E8A96) : C(0x34444C));
                }
        }
        Furniture(cv, p, ix0, ix1);

        // Walls at both ends, with a doorway in each
        float doorH = p.type == B.Warehouse ? 3.2f : 2.15f;
        cv.ForeBox(p.x0, f, p.x0 + t, f + H, p.wallMat);
        cv.ForeBox(p.x1 - t, f, p.x1, f + H, p.wallMat);
        cv.ClearBox(p.x0 - 0.01f, f, p.x0 + t + 0.01f, f + doorH);
        cv.ClearBox(p.x1 - t - 0.01f, f, p.x1 + 0.01f, f + doorH);
        // the door frames, in the back layer, so you can see where the door was
        cv.BackBox(p.x0, f, p.x0 + t, f + doorH + 0.08f, C(0x4A3624));
        cv.BackBox(p.x1 - t, f, p.x1, f + doorH + 0.08f, C(0x4A3624));
        cv.BackBox(p.x0 + 0.06f, f, p.x0 + t - 0.06f, f + doorH, C(0x1E1814));
        cv.BackBox(p.x1 - t + 0.06f, f, p.x1 - 0.06f, f + doorH, C(0x1E1814));

        // The roof
        if (p.gable) GableRoof(cv, p, f + H);
        else
        {
            cv.ForeBox(p.x0 - 0.15f, f + H, p.x1 + 0.15f, f + H + 0.3f, p.roofMat);
            cv.ForeBox(p.x0 - 0.15f, f + H + 0.3f, p.x0 + 0.1f, f + H + 0.6f, p.wallMat);   // the parapet
            cv.ForeBox(p.x1 - 0.1f, f + H + 0.3f, p.x1 + 0.15f, f + H + 0.6f, p.wallMat);
            RoofClutter(cv, p, f + H + 0.3f);
        }
        if (p.type == B.GasStation) Forecourt(cv, p);
        Sign(cv, p, f + H);
        Ruin(cv, p, f, H);
    }

    private static void GableRoof(Canvas cv, Plot p, float eave)
    {
        float ppm = cv.ppm, mid = (p.x0 + p.x1) * 0.5f, half = (p.x1 - p.x0) * 0.5f + 0.35f, peak = Mathf.Min(2.4f, half * 0.55f);
        if (!cv.Range(p.x0 - 0.4f, eave, p.x1 + 0.4f, eave + peak + 0.3f, out int a, out int b, out int c, out int e)) return;
        Color32 shingleA = p.type == B.Cabin ? C(0x4A3A2A) : C(0x5A3A34), shingleB = Mul(shingleA, 0.8f);
        for (int gy = c; gy <= e; gy++)
            for (int gx = a; gx <= b; gx++)
            {
                float xm = (gx + 0.5f) / ppm, ym = (gy + 0.5f) / ppm - eave;
                float top = peak * (1f - Mathf.Abs(xm - mid) / half);
                if (ym > top || ym < 0f) continue;
                if (ym > top - 0.28f)
                {
                    int rowH = Mathf.Max(2, Fl(0.09f * ppm));
                    bool line = ((gy % rowH) + rowH) % rowH == 0;
                    cv.Fore(gx, gy, M.Wood, line ? shingleB : Mix(shingleA, shingleB, Hash(gx / 3, gy / rowH, cv.s.seed + 61)));
                }
                else
                {
                    cv.Fore(gx, gy, M.Empty, default);
                    cv.Back(gx, gy, (((gx % 6) + 6) % 6 == 0) ? C(0x3A2A1E) : C(0x2A2018));   // the dark attic, rafters
                }
            }
        cv.ForeBox(p.x0, eave, p.x1, eave + 0.2f, M.Wood);     // the ceiling joists you can stand on
    }

    private static void RoofClutter(Canvas cv, Plot p, float top)
    {
        float R(int k) => Hash(p.id, k, cv.s.seed + 800);
        if (R(1) < 0.6f)   // an air-conditioning box
        {
            float x = p.x0 + 1f + R(2) * (p.x1 - p.x0 - 3f);
            cv.BackBox(x, top, x + 1.1f, top + 0.7f, C(0x8A9096));
            cv.BackBox(x + 0.1f, top + 0.1f, x + 1.0f, top + 0.6f, C(0x5E646A));
            for (float k = 0.15f; k < 1f; k += 0.12f) cv.BackBox(x + k, top + 0.12f, x + k + 0.03f, top + 0.58f, C(0x3E4246));
        }
        if (R(3) < 0.5f)   // an aerial
        {
            float x = p.x0 + 0.6f + R(4) * (p.x1 - p.x0 - 1.2f);
            cv.BackLine(x, top, x, top + 1.6f, 0.04f, 0.03f, C(0x5A5E62), C(0x44484C));
            cv.BackLine(x - 0.4f, top + 1.3f, x + 0.4f, top + 1.3f, 0.03f, 0.03f, C(0x5A5E62), C(0x44484C));
        }
    }

    // A painted sign on the front edge of the roof, by what the place was
    private static void Sign(Canvas cv, Plot p, float roof)
    {
        float y = roof + 0.4f, w = Mathf.Min(4f, (p.x1 - p.x0) * 0.45f), x = (p.x0 + p.x1) * 0.5f - w * 0.5f;
        if (p.gable) return;
        switch (p.type)
        {
            case B.Pharmacy:
                cv.BackBox(x, y, x + w, y + 0.9f, C(0xE8ECE6));
                cv.BackBox(x + w * 0.5f - 0.32f, y + 0.33f, x + w * 0.5f + 0.32f, y + 0.57f, C(0x2E9A4A));
                cv.BackBox(x + w * 0.5f - 0.12f, y + 0.13f, x + w * 0.5f + 0.12f, y + 0.77f, C(0x2E9A4A));
                break;
            case B.Police:
                cv.BackBox(x, y, x + w, y + 0.7f, C(0x24345A));
                cv.BackBox(x + 0.1f, y + 0.25f, x + w - 0.1f, y + 0.45f, C(0xD8DCE2));
                cv.BackBox(x + w * 0.5f - 0.5f, y + 0.75f, x + w * 0.5f - 0.05f, y + 0.95f, C(0xC83030));   // the light bar
                cv.BackBox(x + w * 0.5f + 0.05f, y + 0.75f, x + w * 0.5f + 0.5f, y + 0.95f, C(0x3050D0));
                break;
            case B.Grocery: case B.GasStation:
                cv.BackBox(x, y, x + w, y + 0.8f, C(0xC8382E));
                for (float k = 0.2f; k < w - 0.2f; k += 0.32f) cv.BackBox(x + k, y + 0.25f, x + k + 0.18f, y + 0.55f, C(0xF2E6D2));
                break;
            case B.Hardware:
                cv.BackBox(x, y, x + w, y + 0.8f, C(0xE0A020));
                for (float k = 0.2f; k < w - 0.2f; k += 0.32f) cv.BackBox(x + k, y + 0.25f, x + k + 0.18f, y + 0.55f, C(0x2A2A2A));
                break;
        }
    }

    // A gas station's forecourt: a metal roof on two posts over the pumps
    private static void Forecourt(Canvas cv, Plot p)
    {
        float y = p.floor + 4.0f, a = p.canopyX0, b = p.canopyX1;
        cv.ForeBox(a, y, b, y + 0.35f, M.Metal);
        cv.BackBox(a, y - 0.15f, b, y, C(0xC8382E));
        cv.ForeBox(a, p.floor - 0.25f, b, p.floor, M.Concrete);
        foreach (float px in new[] { a + 1f, b - 1.3f })
        {
            cv.BackBox(px, p.floor, px + 0.3f, y, C(0x8E8A82));
            cv.BackBox(px + 0.25f, p.floor, px + 0.3f, y, C(0x6E6A64));
        }
        for (int k = 0; k < 2; k++)   // the pumps
        {
            float x = a + 2.4f + k * 2.6f;
            cv.BackBox(x, p.floor, x + 0.7f, p.floor + 1.5f, C(0xD8D4CC));
            cv.BackBox(x + 0.1f, p.floor + 0.9f, x + 0.6f, p.floor + 1.3f, C(0x2A3A44));
            cv.BackBox(x, p.floor + 1.5f, x + 0.7f, p.floor + 1.7f, C(0xC8382E));
            cv.BackLine(x + 0.7f, p.floor + 1.1f, x + 0.9f, p.floor + 0.6f, 0.05f, 0.05f, C(0x222222), C(0x111111));
        }
    }

    // What each kind of place has against its back wall (decoration; the loot is in containers in front of it)
    private static void Furniture(Canvas cv, Plot p, float ix0, float ix1)
    {
        float f = p.floor, w = ix1 - ix0;
        float R(int k) => Hash(p.id, k, cv.s.seed + 900);
        switch (p.type)
        {
            case B.House: case B.Apartment: case B.Cabin:
                Table(cv, ix0 + w * 0.5f, f, R(1));
                if (w > 8f) Sofa(cv, ix0 + w * 0.7f, f, R(2));
                Picture(cv, ix0 + w * 0.42f, f + 1.6f, R(3));
                Lamp(cv, ix0 + w * 0.25f, f + p.height, R(4));
                break;
            case B.Grocery: case B.GasStation: case B.Hardware:
                for (float x = ix0 + 1.5f; x < ix1 - 1.5f; x += 2.2f) ShelfUnit(cv, x, f, 1.6f, R((int)(x * 10f)), p.type == B.Hardware);
                break;
            case B.Pharmacy:
                for (float x = ix0 + 0.8f; x < ix1 - 1f; x += 1.8f) ShelfUnit(cv, x, f, 1.4f, R((int)(x * 10f)), false, true);
                break;
            case B.Police:
                for (float x = ix0 + 0.5f; x < ix0 + w * 0.35f; x += 0.65f) LockerArt(cv, x, f);
                Table(cv, ix0 + w * 0.6f, f, R(5));
                cv.BackBox(ix0 + w * 0.6f - 0.4f, f + 1.4f, ix0 + w * 0.6f + 0.6f, f + 2.1f, C(0x2E5A3A));   // a notice board
                break;
            case B.Warehouse:
                for (float x = ix0 + 1f; x < ix1 - 2f; x += 3.1f) Pallets(cv, x, f, R((int)(x * 10f)));
                break;
        }
    }

    private static void Table(Canvas cv, float x, float f, float r)
    {
        cv.BackBox(x - 0.7f, f + 0.72f, x + 0.7f, f + 0.8f, C(0x5E4026));
        cv.BackBox(x - 0.62f, f, x - 0.55f, f + 0.72f, C(0x4A3220));
        cv.BackBox(x + 0.55f, f, x + 0.62f, f + 0.72f, C(0x4A3220));
        if (r < 0.5f) cv.BackBox(x - 0.2f, f + 0.8f, x - 0.05f, f + 0.98f, C(0xC8C0B0));   // a mug
    }

    private static void Sofa(Canvas cv, float x, float f, float r)
    {
        Color32 c = r < 0.5f ? C(0x5A3A4A) : C(0x3A4A5A), sh = Mul(c, 0.75f);
        cv.BackBox(x - 0.9f, f + 0.1f, x + 0.9f, f + 0.45f, sh);
        cv.BackBox(x - 0.9f, f + 0.45f, x + 0.9f, f + 0.85f, c);
        cv.BackBox(x - 1f, f + 0.1f, x - 0.8f, f + 0.65f, sh);
        cv.BackBox(x + 0.8f, f + 0.1f, x + 1f, f + 0.65f, sh);
    }

    private static void Picture(Canvas cv, float x, float y, float r)
    {
        cv.BackBox(x - 0.32f, y - 0.24f, x + 0.32f, y + 0.24f, C(0x3A2818));
        cv.BackBox(x - 0.26f, y - 0.18f, x + 0.26f, y + 0.18f, r < 0.5f ? C(0x6A8A9A) : C(0x8A7A4A));
        cv.BackBox(x - 0.26f, y - 0.18f, x + 0.26f, y - 0.05f, r < 0.5f ? C(0x4A6A3A) : C(0x5A4A2A));
    }

    private static void Lamp(Canvas cv, float x, float ceiling, float r)
    {
        cv.BackLine(x, ceiling, x, ceiling - 0.5f, 0.02f, 0.02f, C(0x222222), C(0x222222));
        cv.BackBox(x - 0.18f, ceiling - 0.65f, x + 0.18f, ceiling - 0.5f, r < 0.7f ? C(0xC8B888) : C(0x4A4A44));
    }

    private static void ShelfUnit(Canvas cv, float x, float f, float wd, float r, bool tools, bool medicine = false)
    {
        float top = f + 1.9f;
        cv.BackBox(x, f, x + 0.06f, top, C(0x6A6E72));
        cv.BackBox(x + wd - 0.06f, f, x + wd, top, C(0x6A6E72));
        for (int k = 0; k < 4; k++)
        {
            float y = f + 0.15f + k * 0.45f;
            cv.BackBox(x, y, x + wd, y + 0.05f, C(0x8A8E92));
            // what's left on it: products in rows, many gaps (it's been picked over)
            for (float px = x + 0.1f; px < x + wd - 0.15f; px += 0.14f)
            {
                float h = Hash((int)(px * 100f), k, (int)(r * 9999f));
                if (h < 0.45f) continue;
                Color32 c = medicine ? (h < 0.7f ? C(0xE8E8E2) : C(0x5A9AD0)) : tools ? (h < 0.65f ? C(0x9A3020) : C(0x6A6E72))
                          : (h < 0.6f ? C(0xC84A3A) : h < 0.78f ? C(0xE8C04A) : h < 0.9f ? C(0x4A8AC8) : C(0x5AA04A));
                float ph = 0.18f + (h - 0.45f) * 0.25f;
                cv.BackBox(px, y + 0.05f, px + 0.1f, y + 0.05f + ph, c);
            }
        }
    }

    private static void LockerArt(Canvas cv, float x, float f)
    {
        cv.BackBox(x, f, x + 0.6f, f + 1.9f, C(0x5A6A7A));
        cv.BackBox(x + 0.04f, f + 0.04f, x + 0.56f, f + 1.86f, C(0x6E7E8E));
        for (float y = f + 1.5f; y < f + 1.75f; y += 0.06f) cv.BackBox(x + 0.15f, y, x + 0.45f, y + 0.02f, C(0x4A5A6A));
    }

    private static void Pallets(Canvas cv, float x, float f, float r)
    {
        int stacks = 1 + (int)(r * 3f);
        for (int k = 0; k < stacks; k++)
        {
            float y = f + k * 0.85f;
            cv.BackBox(x, y, x + 1.8f, y + 0.12f, C(0x8A6A42));
            cv.BackBox(x + 0.1f, y + 0.12f, x + 1.7f, y + 0.82f, k % 2 == 0 ? C(0xA88A5A) : C(0x7A8A6A));
            cv.BackBox(x + 0.1f, y + 0.45f, x + 1.7f, y + 0.5f, C(0x6A5034));
        }
    }

    // Time and fighting: holes blown in the walls and roof, scorch marks, a collapsed corner with its rubble on the floor
    private static void Ruin(Canvas cv, Plot p, float f, float H)
    {
        if (p.damage < 0.12f) return;
        Settings s = cv.s;
        float ppm = cv.ppm;
        int seed = s.seed + p.id * 3;
        float top = f + H + (p.gable ? 2.6f : 0.7f);
        if (!cv.Range(p.x0 - 0.5f, f, p.x1 + 0.5f, top, out int a, out int b, out int c, out int e)) return;
        float hole = 0.18f + p.damage * 0.12f;
        for (int gy = c; gy <= e; gy++)
            for (int gx = a; gx <= b; gx++)
            {
                byte m = cv.Mat(gx, gy);
                float ym = (gy + 0.5f) / ppm;
                if (m != 0 && ym > f + 0.05f && !Natural(m))
                {
                    float big = Noise2(gx / (1.1f * ppm), gy / (1.1f * ppm), seed + 1);
                    if (big < hole * p.damage + (ym > f + H ? 0.08f * p.damage : 0f)) { cv.Clear(gx, gy); continue; }
                }
                // scorch and soot
                float burn = Noise2(gx / (1.5f * ppm), gy / (1.5f * ppm), seed + 2);
                if (burn < 0.22f * p.damage)
                {
                    int i = (gy - cv.gy0) * cv.n + gx - cv.gx0;
                    float k = 0.62f + burn * 1.4f;
                    if (cv.d.mat[i] != 0) cv.d.fore[i] = Mul(cv.d.fore[i], k);
                    if (cv.d.backKind[i] == BackDecor) cv.d.back[i] = Mul(cv.d.back[i], k);
                }
            }
        // a collapsed section: the roof is gone over part of it, the rubble is on the floor
        if (p.damage > 0.55f)
        {
            float span = (p.x1 - p.x0) * (0.2f + Hash(p.id, 1, s.seed + 1000) * 0.25f);
            float cx = p.x0 + 1f + Hash(p.id, 2, s.seed + 1000) * (p.x1 - p.x0 - 2f - span);
            cv.ClearBox(cx, f + H - 0.05f, cx + span, top);
            if (cv.Range(cx - 0.5f, f, cx + span + 0.5f, f + 1.4f, out a, out b, out c, out e))
                for (int gy = c; gy <= e; gy++)
                    for (int gx = a; gx <= b; gx++)
                    {
                        float xm = (gx + 0.5f) / ppm, ym = (gy + 0.5f) / ppm - f;
                        float u = (xm - cx) / span - 0.5f;
                        float pile = 1.2f * (1f - u * u * 3.2f) + (Noise1(gx / (0.3f * ppm), seed + 5) - 0.5f) * 0.4f;
                        if (ym < pile && cv.Mat(gx, gy) == 0) cv.Fore(gx, gy, M.Rubble);
                    }
        }
    }

    private static void Cabin(Canvas cv, Plot p)
    {
        Building(cv, p);
        // a little porch step and a woodpile outside
        cv.ForeBox(p.x1, p.floor - 0.25f, p.x1 + 0.8f, p.floor, M.Wood);
        float wx = p.x0 - 1.6f;
        for (int k = 0; k < 3; k++)
            for (int j = 0; j < 4 - k; j++)
            {
                float x = wx + j * 0.32f + k * 0.16f, y = p.floor + k * 0.28f + 0.14f;
                cv.BackDisc(x, y, 0.15f, (gx, gy, dd) => dd < 0.45f ? C(0xB08A5A) : dd < 0.6f ? C(0x8A6A42) : C(0x5A4228));
            }
    }

    // ================= The forest =================
    private static void Forest(Canvas cv, List<Plot> plots)
    {
        Settings s = cv.s;
        float ppm = cv.ppm;
        float xm0 = cv.gx0 / ppm - 8f, xm1 = (cv.gx0 + cv.n) / ppm + 8f;
        // trees: one slot every 3.2 m, filled if the forest is thick enough here
        for (int i = Fl(xm0 / 3.2f); i <= Fl(xm1 / 3.2f); i++)
        {
            float x = (i + 0.2f + Hash(i, 0, s.seed + 1100) * 0.6f) * 3.2f;
            float forest = Forest(s, x);
            float density = forest * (0.55f + 0.45f * Noise1(x / 40f, s.seed + 1101));
            if (Hash(i, 1, s.seed + 1100) > density) continue;
            if (OnPlot(x, plots, 2f)) continue;
            float g = Ground(s, x, plots);
            float kind = Hash(i, 2, s.seed + 1100);
            if (kind < 0.42f) Oak(cv, x, g, i);
            else if (kind < 0.82f) Pine(cv, x, g, i);
            else if (kind < 0.92f) DeadTree(cv, x, g, i);
            else Bush(cv, x, g, i);
        }
        // undergrowth: bushes, ferns and grass tufts
        for (int i = Fl(xm0 / 0.9f); i <= Fl(xm1 / 0.9f); i++)
        {
            float x = (i + Hash(i, 0, s.seed + 1200)) * 0.9f;
            float forest = Forest(s, x);
            if (forest < 0.2f || OnPlot(x, plots, 0.5f)) continue;
            float g = Ground(s, x, plots), r = Hash(i, 1, s.seed + 1200);
            if (r < 0.12f * forest) Bush(cv, x, g, i + 50000);
            else if (r < 0.7f) Tuft(cv, x, g, i);
        }
        // boulders and fallen logs you can climb on (solid)
        for (int i = Fl(xm0 / 17f); i <= Fl(xm1 / 17f); i++)
        {
            float x = (i + Hash(i, 0, s.seed + 1300)) * 17f;
            if (Forest(s, x) < 0.6f || OnPlot(x, plots, 3f)) continue;
            float g = Ground(s, x, plots), r = Hash(i, 1, s.seed + 1300);
            if (r < 0.35f) Boulder(cv, x, g, i);
            else if (r < 0.6f) Log(cv, x, g, i);
        }
    }

    private static bool OnPlot(float x, List<Plot> plots, float margin)
    {
        foreach (Plot p in plots)
        {
            float a = p.type == B.GasStation && p.canopyX0 != 0 ? Mathf.Min(p.x0, p.canopyX0) : p.x0, b = p.type == B.GasStation ? Mathf.Max(p.x1, p.canopyX1) : p.x1;
            if (x > a - margin && x < b + margin) return true;
        }
        return false;
    }

    private static Color32 Leaf(Settings s, int gx, int gy, float light, float hue)
    {
        float n = Hash(gx / 2, gy / 2, s.seed + 1400);
        Color32 dark = Mix(C(0x1E3A1A), C(0x2A3A16), hue), mid = Mix(C(0x2E5A24), C(0x4A5A20), hue), lit = Mix(C(0x4E8034), C(0x7A8A34), hue);
        float k = light + (n - 0.5f) * 0.35f;
        return k < 0.35f ? dark : k < 0.7f ? mid : lit;
    }

    private static void Oak(Canvas cv, float x, float g, int i)
    {
        Settings s = cv.s;
        float h = 6f + Hash(i, 3, s.seed + 1500) * 5f, trunk = 0.35f + Hash(i, 4, s.seed + 1500) * 0.25f, hue = Hash(i, 5, s.seed + 1500);
        float canopyR = 2.2f + h * 0.18f;
        if (!cv.Touches(x - canopyR * 1.6f, g - 0.5f, x + canopyR * 1.6f, g + h + canopyR)) return;
        Color32 bark = C(0x4A3826), barkDark = C(0x2E2218);
        cv.BackLine(x, g - 0.3f, x + (Hash(i, 6, s.seed) - 0.5f) * 0.6f, g + h * 0.75f, trunk, trunk * 0.55f, bark, barkDark);
        // branches up into the crown
        for (int k = 0; k < 4; k++)
        {
            float by = g + h * (0.45f + k * 0.1f), dir = k % 2 == 0 ? 1f : -1f;
            cv.BackLine(x, by, x + dir * canopyR * (0.6f + Hash(i, 10 + k, s.seed) * 0.4f), by + 1.2f + k * 0.3f, trunk * 0.4f, trunk * 0.15f, bark, barkDark);
        }
        // the crown: overlapping clumps of leaves, lit from above
        for (int k = 0; k < 7; k++)
        {
            float cx = x + (Hash(i, 20 + k, s.seed) - 0.5f) * canopyR * 1.8f, cy = g + h * 0.78f + (Hash(i, 30 + k, s.seed) - 0.3f) * canopyR * 0.9f;
            float r = canopyR * (0.5f + Hash(i, 40 + k, s.seed) * 0.35f);
            float cyc = cy;
            cv.BackDisc(cx, cy, r, (gx, gy, dd) =>
            {
                float edge = Noise2(gx / (0.3f * s.ppm), gy / (0.3f * s.ppm), s.seed + i);
                if (dd > 0.82f + edge * 0.18f) return default;
                float light = 0.5f + ((gy + 0.5f) / s.ppm - cyc) / r * 0.45f - dd * 0.2f;
                return Leaf(s, gx, gy, light, hue);
            });
        }
    }

    private static void Pine(Canvas cv, float x, float g, int i)
    {
        Settings s = cv.s;
        float h = 8f + Hash(i, 3, s.seed + 1600) * 7f, wd = 1.6f + h * 0.12f, hue = Hash(i, 5, s.seed + 1600) * 0.4f;
        if (!cv.Touches(x - wd, g - 0.5f, x + wd, g + h + 0.5f)) return;
        cv.BackLine(x, g - 0.3f, x, g + h * 0.95f, 0.32f, 0.08f, C(0x4A3424), C(0x2E2018));
        if (!cv.Range(x - wd, g + 1.2f, x + wd, g + h + 0.4f, out int a, out int b, out int c, out int e)) return;
        float ppm = s.ppm;
        for (int gy = c; gy <= e; gy++)
            for (int gx = a; gx <= b; gx++)
            {
                float xm = (gx + 0.5f) / ppm - x, ym = (gy + 0.5f) / ppm - g;
                float t = (ym - 1.2f) / (h - 1.2f);                       // 0 bottom of the branches .. 1 the tip
                float tier = Mathf.Repeat(t * 5f, 1f);                   // five layers of drooping branches
                float half = wd * (1f - t * 0.92f) * (0.35f + 0.65f * (1f - tier) * (1f - tier * 0.3f));
                half *= 0.85f + Noise2(gx / (0.25f * ppm), gy / (0.25f * ppm), s.seed + i) * 0.3f;
                if (Mathf.Abs(xm) > half) continue;
                float light = 0.35f + tier * 0.4f + (xm > 0 ? 0.1f : -0.1f);
                cv.Back(gx, gy, Leaf(s, gx, gy, light, hue));
            }
    }

    private static void DeadTree(Canvas cv, float x, float g, int i)
    {
        Settings s = cv.s;
        float h = 5f + Hash(i, 3, s.seed + 1700) * 4f;
        if (!cv.Touches(x - 3f, g - 0.5f, x + 3f, g + h + 1f)) return;
        Color32 c = C(0x5A4E44), d = C(0x3A322C);
        cv.BackLine(x, g - 0.3f, x + 0.2f, g + h, 0.4f, 0.1f, c, d);
        for (int k = 0; k < 5; k++)
        {
            float by = g + h * (0.35f + k * 0.12f), dir = k % 2 == 0 ? 1f : -1f, len = 0.8f + Hash(i, 10 + k, s.seed) * 1.6f;
            cv.BackLine(x + 0.1f, by, x + dir * len, by + len * 0.7f, 0.12f, 0.03f, c, d);
        }
    }

    private static void Bush(Canvas cv, float x, float g, int i)
    {
        Settings s = cv.s;
        float r = 0.5f + Hash(i, 3, s.seed + 1800) * 0.7f, hue = Hash(i, 4, s.seed + 1800);
        if (!cv.Touches(x - r * 2f, g - 0.2f, x + r * 2f, g + r * 2f)) return;
        for (int k = 0; k < 3; k++)
        {
            float cx = x + (k - 1) * r * 0.7f, cy = g + r * 0.6f + (k == 1 ? r * 0.3f : 0f);
            float cyc = cy;
            cv.BackDisc(cx, cy, r * 0.8f, (gx, gy, dd) => dd > 0.9f ? default : Leaf(s, gx, gy, 0.45f + ((gy + 0.5f) / s.ppm - cyc) / r * 0.5f, hue));
        }
    }

    private static void Tuft(Canvas cv, float x, float g, int i)
    {
        Settings s = cv.s;
        float ppm = s.ppm;
        if (!cv.Touches(x - 0.3f, g - 0.1f, x + 0.3f, g + 0.5f)) return;
        int blades = 4 + (int)(Hash(i, 3, s.seed + 1900) * 5f);
        for (int k = 0; k < blades; k++)
        {
            float bx = x + (Hash(i, 10 + k, s.seed) - 0.5f) * 0.5f, h = 0.12f + Hash(i, 20 + k, s.seed) * 0.3f, lean = (Hash(i, 30 + k, s.seed) - 0.5f) * 0.2f;
            int steps = Mathf.Max(2, Fl(h * ppm));
            for (int q = 0; q < steps; q++)
            {
                float t = q / (float)steps;
                int gx = Fl((bx + lean * t * t) * ppm), gy = Fl(g * ppm) + q;
                cv.Back(gx, gy, t > 0.7f ? C(0x7A9A3A) : C(0x4E7A2C));
            }
        }
        if (Hash(i, 5, s.seed + 1900) < 0.15f)   // a flower
        {
            int gx = Fl(x * ppm), gy = Fl(g * ppm) + Fl(0.3f * ppm);
            Color32 fc = Hash(i, 6, s.seed) < 0.5f ? C(0xE8D04A) : C(0xD86A9A);
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if (dx == 0 || dy == 0) cv.Back(gx + dx, gy + dy, fc);
        }
    }

    private static void Boulder(Canvas cv, float x, float g, int i)
    {
        Settings s = cv.s;
        float ppm = s.ppm, rx = 0.6f + Hash(i, 3, s.seed + 2000) * 0.9f, ry = rx * (0.55f + Hash(i, 4, s.seed + 2000) * 0.3f);
        if (!cv.Range(x - rx, g - ry, x + rx, g + ry * 1.2f, out int a, out int b, out int c, out int e)) return;
        for (int gy = c; gy <= e; gy++)
            for (int gx = a; gx <= b; gx++)
            {
                float u = ((gx + 0.5f) / ppm - x) / rx, v = ((gy + 0.5f) / ppm - g) / ry;
                float wob = (Noise2(gx / (0.3f * ppm), gy / (0.3f * ppm), s.seed + i) - 0.5f) * 0.3f;
                if (u * u + v * v > 1f + wob) continue;
                Color32 col = MatColor(s, (byte)M.Rock, gx, gy);
                if (v > 0.5f) col = Mul(col, 1.15f);
                if (v > 0.6f && Hash(gx / 2, gy / 2, s.seed + 2001) < 0.4f) col = C(0x4E6A2E);   // moss on top
                cv.Fore(gx, gy, M.Rock, col);
            }
    }

    private static void Log(Canvas cv, float x, float g, int i)
    {
        Settings s = cv.s;
        float ppm = s.ppm, len = 2.5f + Hash(i, 3, s.seed + 2100) * 3f, r = 0.22f + Hash(i, 4, s.seed + 2100) * 0.15f;
        float gl = g;
        if (!cv.Range(x - len * 0.5f, gl - 0.05f, x + len * 0.5f, gl + r * 2f, out int a, out int b, out int c, out int e)) return;
        for (int gy = c; gy <= e; gy++)
            for (int gx = a; gx <= b; gx++)
            {
                float xm = (gx + 0.5f) / ppm, ym = (gy + 0.5f) / ppm - gl - r;
                if (Mathf.Abs(ym) > r) continue;
                bool end = Mathf.Abs(xm - x) > len * 0.5f - 0.05f;
                Color32 col = end ? (Mathf.Repeat(Mathf.Sqrt(ym * ym) * 20f, 1f) < 0.3f ? C(0x8A6A42) : C(0xB08A5A))
                            : Mix(C(0x4A3826), C(0x5E4A34), Noise2(gx / (0.5f * ppm), gy / (0.05f * ppm), s.seed + 2102));
                if (ym > r * 0.5f && Hash(gx / 2, gy / 2, s.seed + 2103) < 0.3f) col = C(0x4E6A2E);
                cv.Fore(gx, gy, M.Wood, col);
            }
    }

    // ================= Street clutter =================
    private static void Street(Canvas cv, List<Plot> plots)
    {
        Settings s = cv.s;
        float ppm = s.ppm;
        float xm0 = cv.gx0 / ppm - 4f, xm1 = (cv.gx0 + cv.n) / ppm + 4f;
        for (int i = Fl(xm0 / 9f); i <= Fl(xm1 / 9f); i++)
        {
            float x = (i + 0.5f) * 9f;
            if (Forest(s, x) > 0.3f) continue;
            float g = Ground(s, x, plots), r = Hash(i, 0, s.seed + 2200);
            bool clear = !OnPlot(x, plots, 1.2f);
            if (r < 0.4f && clear)   // a street light, some bent or broken
            {
                float lean = (Hash(i, 1, s.seed + 2200) - 0.5f) * (Hash(i, 2, s.seed + 2200) < 0.3f ? 1.4f : 0.15f);
                cv.BackLine(x, g, x + lean, g + 4.2f, 0.12f, 0.08f, C(0x4A5056), C(0x33383C));
                cv.BackLine(x + lean, g + 4.2f, x + lean + 0.9f, g + 4.4f, 0.07f, 0.06f, C(0x4A5056), C(0x33383C));
                cv.BackBox(x + lean + 0.7f, g + 4.15f, x + lean + 1.1f, g + 4.32f, Hash(i, 3, s.seed) < 0.5f ? C(0xC8C0A0) : C(0x3A3A36));
            }
            else if (r < 0.6f && clear)   // a concrete barrier you have to jump over
            {
                cv.ForeBox(x - 0.8f, g, x + 0.8f, g + 0.35f, M.Concrete);
                cv.ForeBox(x - 0.55f, g + 0.35f, x + 0.55f, g + 0.8f, M.Concrete);
                cv.BackBox(x - 0.8f, g + 0.15f, x + 0.8f, g + 0.25f, C(0xC8A030));
            }
            else if (r < 0.75f && clear)   // a pile of rubble and junk
            {
                float w = 1f + Hash(i, 4, s.seed) * 1.5f;
                if (cv.Range(x - w, g, x + w, g + 0.8f, out int a, out int b, out int c, out int e))
                    for (int gy = c; gy <= e; gy++)
                        for (int gx = a; gx <= b; gx++)
                        {
                            float u = ((gx + 0.5f) / ppm - x) / w, ym = (gy + 0.5f) / ppm - g;
                            if (ym < 0.7f * (1f - u * u) + (Noise1(gx / (0.2f * ppm), s.seed + i) - 0.5f) * 0.2f) cv.Fore(gx, gy, M.Rubble);
                        }
            }
            else if (r < 0.88f && clear)   // a chain-link fence, torn
            {
                if (cv.Range(x - 1.8f, g, x + 1.8f, g + 1.8f, out int a, out int b, out int c, out int e))
                    for (int gy = c; gy <= e; gy++)
                        for (int gx = a; gx <= b; gx++)
                        {
                            float xm = (gx + 0.5f) / ppm - x, ym = (gy + 0.5f) / ppm - g;
                            bool post = Mathf.Abs(Mathf.Repeat(xm + 1.8f, 1.8f)) < 0.06f;
                            bool mesh = ((gx + gy) % 5 == 0 || (gx - gy) % 5 == 0) && Noise2(gx / (0.5f * ppm), gy / (0.5f * ppm), s.seed + i) > 0.3f;
                            if (post) cv.Back(gx, gy, C(0x5A5E62));
                            else if (mesh) cv.Back(gx, gy, C(0x7A7E82));
                        }
            }
        }
        // the sidewalk kerb in front of each building
        foreach (Plot p in plots)
        {
            if (p.type == B.Cabin) continue;
            cv.ForeBox(p.x0 - 1.5f, p.floor - 0.12f, p.x0, p.floor, M.Concrete);
            cv.ForeBox(p.x1, p.floor - 0.12f, p.x1 + 1.5f, p.floor, M.Concrete);
        }
    }
}
