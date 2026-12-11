// Villages: little settlements of the blueprints (Assets/Resources/Blueprints, made by voxelize.py) out in the world.
//
// How they're laid out:
//  - the world is split into 128 m squares (8 terrain chunks a side). Each square has a village or not, worked out
//    from the world's seed, so the same seed always has the same villages in the same places. The square next to where
//    you start always gets one (if the land there allows it), so you meet one straight away.
//  - a village wants low, gentle ground: not up in the snow, not on a cliff, not in a cave mouth.
//  - its buildings stand in a ring round an open square in the middle, each one's front (the model's front) facing
//    the square. A building whose spot is too steep is left out; fewer than 3 left and there's no village there.
//  - trees from the blueprints stand round the outside.
//  - the game's own trees, rocks, bushes and tall grass don't grow inside a village.
//
// Which blueprints go where: any blueprint with "pine" or "tree" in its name is a village tree; every other one is a
// building. So a new model just needs voxelizing and dropping in the folder (call a tree "Oak_Tree", say).
//
// Building them: VoxelTerrain asks for the pieces standing in each 16 m column as it grows it, and builds them one a
// frame like its trees (VoxelBlueprint.Build: the ground cut flat under each, a stone footing below). They go when you
// walk away and come back, the same, when you return.
using System.Collections.Generic;
using UnityEngine;

public static class VoxelVillage
{
    public const int Region = 8;                                      // chunks a side of a village square
    public const float RegionSize = Region * VoxelTerrain.Size;       // 128 m
    const float Chance = 0.4f;                                        // how many squares have a village
    const float MaxHeight = 30f;                                      // no villages higher (pines and snow up there)

    public struct Piece { public string bp; public Vector3 at; public int turns; public float floor, low; }
    public class Village { public Vector2 centre; public float radius; public readonly List<Piece> pieces = new List<Piece>(); }

    static readonly Dictionary<Vector3Int, Village> cache = new Dictionary<Vector3Int, Village>();
    static List<VoxelBlueprint.Print> buildings, trees;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { cache.Clear(); buildings = null; trees = null; }

    static void Sort()
    {
        if (buildings != null) return;
        buildings = new List<VoxelBlueprint.Print>(); trees = new List<VoxelBlueprint.Print>();
        foreach (var p in VoxelBlueprint.All)
        {
            string n = p.name.ToLowerInvariant();
            if (n.Contains("pine") || n.Contains("tree")) trees.Add(p); else buildings.Add(p);
        }
    }

    // the village in a square (null if there isn't one)
    public static Village In(int rx, int rz, int seed, Vector3 spawn)
    {
        var key = new Vector3Int(rx, rz, seed);
        if (cache.TryGetValue(key, out var v)) return v;
        v = Make(rx, rz, seed, spawn);
        cache[key] = v;
        return v;
    }

    // the villages that could reach into a box of ground (x0..x1, z0..z1)
    public static void Near(float x0, float z0, float x1, float z1, int seed, Vector3 spawn, List<Village> into)
    {
        if (CityMap.On) { into.Clear(); return; }   // (no villages in the city)
        into.Clear();
        const float reach = 60f;   // no village reaches further than this from its middle
        int ax = Mathf.FloorToInt((x0 - reach) / RegionSize), bx = Mathf.FloorToInt((x1 + reach) / RegionSize);
        int az = Mathf.FloorToInt((z0 - reach) / RegionSize), bz = Mathf.FloorToInt((z1 + reach) / RegionSize);
        for (int rz = az; rz <= bz; rz++)
            for (int rx = ax; rx <= bx; rx++)
            {
                var v = In(rx, rz, seed, spawn);
                if (v != null) into.Add(v);
            }
    }

    // is a point inside one of these villages (with a margin round it)
    public static bool Inside(float x, float z, List<Village> near, float margin = 0f)
    {
        foreach (var v in near)
        {
            float dx = x - v.centre.x, dz = z - v.centre.y, r = v.radius + margin;
            if (dx * dx + dz * dz < r * r) return true;
        }
        return false;
    }

    // the trodden paths of the villages that reach into a box of ground: a round patch of bare earth in each square,
    // and a path from it to each building's door
    public static void Paths(float x0, float z0, float x1, float z1, int seed, Vector3 spawn, List<TerrainPath> into)
    {
        if (CityMap.On) { into.Clear(); return; }
        Near(x0, z0, x1, z1, seed, spawn, near);
        foreach (var v in near)
        {
            into.Add(new TerrainPath { a = v.centre, b = v.centre, w = 3.2f });
            foreach (var pc in v.pieces)
            {
                string n = pc.bp.ToLowerInvariant();
                if (n.Contains("pine") || n.Contains("tree")) continue;
                var p = VoxelBlueprint.Get(pc.bp);
                float half = p != null ? Mathf.Max(p.nx, p.nz) * VoxelWorld.H * 0.5f : 3f;
                Vector2 at = new Vector2(pc.at.x, pc.at.z), dir = (at - v.centre).normalized;
                into.Add(new TerrainPath { a = v.centre + dir * 2.5f, b = at - dir * half * 0.85f, w = 0.7f });
            }
        }
    }
    static readonly List<Village> near = new List<Village>();

    static float Snap(float v) => (Mathf.Floor(v / VoxelWorld.H) + 0.5f) * VoxelWorld.H;
    static float R(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

    // firm, dry ground (not a cave mouth, not in a lake or river) at a point, and the top of its cubes
    static bool Firm(float x, float z, int seed, out float top, out float h)
    {
        h = Gen.Height(x, z, seed);
        top = VoxelTerrain.Top(h);
        if (Gen.WaterAt(x, z, seed, h - 1.2f) > h - 1.2f) return false;
        // (villages stand only where people would live: not on the peaks, the sea spires, the salt or in the swamp)
        var b = Gen.BiomeAt(x, z, seed);
        if (b == Gen.Biome.Titan || b == Gen.Biome.SnowyPeaks || b == Gen.Biome.SpireSea || b == Gen.Biome.SaltFlats || b == Gen.Biome.Swamp || b == Gen.Biome.Ocean || b == Gen.Biome.Mesa) return false;
        return Gen.Density(x, h - 0.6f, z, seed, h) > 0.2f && Gen.Density(x, h - 2f, z, seed, h) > 0.4f;
    }

    // where a blueprint's floor goes and how far down its footing reaches: the ground under its footprint, 9 points,
    // the middle height for the floor (as VoxelBlueprint.Place does), the lowest for the footing
    static bool Ground(VoxelBlueprint.Print p, float x, float z, int seed, out float floor, out float low, float steep)
    {
        float half = Mathf.Max(p.nx, p.nz) * VoxelWorld.H * 0.45f;
        var hs = new float[9];
        for (int k = 0; k < 9; k++)
        {
            if (!Firm(x + ((k % 3) - 1) * half, z + ((k / 3) - 1) * half, seed, out float t, out _)) { floor = low = 0f; return false; }
            hs[k] = t;
        }
        System.Array.Sort(hs);
        floor = hs[4]; low = hs[0];
        return hs[8] - hs[0] <= steep;
    }

    static Village Make(int rx, int rz, int seed, Vector3 spawn)
    {
        Sort();
        if (buildings.Count == 0) return null;
        var rng = new System.Random(seed * 48611 + rx * 15485863 + rz * 32452843 + 7);
        bool home = rx == Mathf.FloorToInt(spawn.x / RegionSize) && rz == Mathf.FloorToInt(spawn.z / RegionSize);
        if (!home && rng.NextDouble() > Chance) return null;

        int houses = rng.Next(3, 7);
        float ring = Mathf.Max(11f, houses * 2.6f + 1f);    // the buildings' distance from the middle (room between them)
        float radius = ring + 14f;                          // all of it, the trees included

        // the middle: a few tries for low, gentle, firm ground, the whole village inside its square, away from the start
        for (int tryN = 0; tryN < 10; tryN++)
        {
            float cx = Snap(rx * RegionSize + R(rng, radius, RegionSize - radius));
            float cz = Snap(rz * RegionSize + R(rng, radius, RegionSize - radius));
            if (!Firm(cx, cz, seed, out _, out float h) || h > MaxHeight || Gen.Slope(cx, cz, seed, h) > 0.45f) continue;
            float sdx = cx - spawn.x, sdz = cz - spawn.z;
            if (sdx * sdx + sdz * sdz < (radius + 8f) * (radius + 8f)) continue;   // not on top of where you start

            var v = new Village { centre = new Vector2(cx, cz), radius = radius };
            var placed = new List<Vector3>();
            float a0 = R(rng, 0f, Mathf.PI * 2f);
            for (int i = 0; i < houses; i++)
            {
                var p = buildings[rng.Next(buildings.Count)];
                float a = a0 + i * Mathf.PI * 2f / houses + R(rng, -0.1f, 0.1f);
                float d = ring + R(rng, -0.5f, 1.5f);
                float x = Snap(cx + Mathf.Sin(a) * d), z = Snap(cz + Mathf.Cos(a) * d);
                float half = Mathf.Max(p.nx, p.nz) * VoxelWorld.H * 0.5f;
                bool roomy = true;   // corners can turn toward each other: keep them a whole footprint apart
                foreach (var b in placed) if (new Vector2(x - b.x, z - b.z).magnitude < (b.y + half) * 1.42f + 1f) { roomy = false; break; }
                if (!roomy || !Ground(p, x, z, seed, out float floor, out float low, 2.6f)) continue;
                // its front toward the middle (the same turn rule as test key 9, looking out from the middle)
                int turns = Mathf.RoundToInt(Mathf.Atan2(x - cx, z - cz) * Mathf.Rad2Deg / 90f);
                v.pieces.Add(new Piece { bp = p.name, at = new Vector3(x, floor, z), turns = turns, floor = floor, low = low });
                placed.Add(new Vector3(x, Mathf.Max(p.nx, p.nz) * VoxelWorld.H * 0.5f, z));
            }
            if (v.pieces.Count < 3) return null;   // the land here doesn't suit a village

            // trees round the outside, clear of the buildings
            if (trees.Count > 0)
            {
                int n = rng.Next(5, 10), tries = n * 3;
                for (int i = 0; i < tries && n > 0; i++)
                {
                    var p = trees[rng.Next(trees.Count)];
                    float a = R(rng, 0f, Mathf.PI * 2f), d = R(rng, ring + 7f, radius - 2f);
                    float x = Snap(cx + Mathf.Sin(a) * d), z = Snap(cz + Mathf.Cos(a) * d);
                    bool clear = true;
                    foreach (var b in placed)
                        if (new Vector2(x - b.x, z - b.z).magnitude < b.y + Mathf.Max(p.nx, p.nz) * VoxelWorld.H * 0.5f + 1.5f) { clear = false; break; }
                    if (!clear || !Ground(p, x, z, seed, out float floor, out float low, 1.6f)) continue;
                    v.pieces.Add(new Piece { bp = p.name, at = new Vector3(x, floor, z), turns = rng.Next(4), floor = floor, low = low });
                    placed.Add(new Vector3(x, Mathf.Max(p.nx, p.nz) * VoxelWorld.H * 0.5f, z));
                    n--;
                }
            }
            return v;
        }
        return null;
    }
}
