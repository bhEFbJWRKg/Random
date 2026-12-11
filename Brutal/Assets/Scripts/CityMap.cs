// The city (the real world): one fixed map, made from a seed (the same seed always makes the same city).
//
// What's on it (laid out like Montreal, moved and sized by the seed):
//  - land: a big island north of a wide river (the city), the south shore across it (suburbs and a port), a park
//    island in the river off downtown; a canal running west from the old port; a mountain park behind downtown,
//    covered in forest
//  - the coast: seawalls along the old port, the port and the canal (a promenade along the top), rocks and beaches
//    elsewhere
//  - roads: one grid across both shores, the streets across the river 74 to 96 m apart (an avenue every fourth),
//    the streets along it close together through the old town and downtown and further apart beyond (an avenue
//    every third). Sidewalks a cube above the road, zebra crossings, alleys down the middle of the plateau's and the
//    poor streets' blocks
//  - bridges: three long, high ones straight across the river (one over the park island), low ones over the canal
//  - a railway along the canal, with a station
//  - neighbourhoods: downtown (its core of towers, older mid-rises between, wall to wall), the old town (stone and
//    brick, 3 to 6 storeys), the plateau (brick and greystone row houses with balconies, shops on the avenues, back
//    yards and alleys), the heights (big stone and brick houses in gardens on the mountain's west side), the poor
//    streets by the canal and in the east end (sooty brick walk-ups, bare yards, empty lots), the suburbs, the
//    industry along the canal and the port's warehouses and yards; parks among them
//  - trees: placed by the map itself (Trees): the mountain's forest, the parks, street trees (thick in the leafy
//    streets, sparse downtown and in the poor ones), yard and garden trees clear of the buildings, the park island
//
// How the ground is worked out (so it can be made in cubes, a chunk at a time, on the job threads):
//  - a distance map (a value every 4 m): how far a point is from the coast (+ on land, - in the sea), which coast
//    style is nearest, and which piece of land
//  - a list of rectangles (roads, sidewalks, rails, lots, parks...), found through 32 m buckets. Lane paint, medians,
//    rails and zebra stripes are worked out exactly inside their rectangle, so every line is one cube wide and sharp
//  - CityGround is that data in NativeArrays, readable from Burst jobs (VoxelTerrain's chunks, VoxelHorizon's far
//    land); on the main thread Gen's functions hand over to it (CityHook) while the city is on
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

public struct CityRect
{
    public float x0, z0, x1, z1;   // the rectangle (world metres); for one at an angle, the box round it
    public float c;                // the line down its middle (a road's or rail's centre, across its length)
    public byte kind;              // CityKind
    public byte axis;              // 0: it runs along x, 1: along z, 2: at an angle (the real map's: cx..hw)
    public byte sub;               // roads: 0 street, 1 avenue, 2 plain (alley, service road), 3 one way (white lane
                                   // lines), 4 two way with several lanes (yellow down the middle, white between)
                                   // (a plaza strip: 1 a pier, out over the water)
    public byte lanes;             // (at an angle: how many lanes)
    public float cx, cz, ux, uz, hl, hw;   // (at an angle: its middle, the way it runs, half its length and width)

    // where a point is against it: along its length and across it from its middle line, and whether it's inside
    public bool Holds(float x, float z, out float along, out float across)
    {
        if (axis == 2)
        {
            float dx = x - cx, dz = z - cz;
            along = dx * ux + dz * uz; across = dz * ux - dx * uz;
            return along >= -hl && along <= hl && across >= -hw && across <= hw;
        }
        along = axis == 0 ? x : z; across = (axis == 0 ? z : x) - c;
        return x >= x0 && x < x1 && z >= z0 && z < z1;
    }
}

public static class CityKind
{
    public const byte Lot = 1, Plaza = 2, Park = 3, Sidewalk = 4, Ballast = 5, Platform = 6, Road = 7, Crosswalk = 8;
    // the real map's ground cover where nothing's built (CityGround.cover): 0 plain, 1 grass, 2 sand, 3 paving,
    // 4 wild green (mangrove, hammock), 5 sports pitch, 6 bare earth, 7 yards, 8 commercial lots, 9 port and industry
    // which wins where two overlap
    public static int Rank(byte k) => k;
}

// the ground materials the city adds (Gen.MaterialColour has their colours)
public static class CityMat
{
    public const byte Asphalt = 30, LineWhite = 31, LineYellow = 32, Sidewalk = 33, Curb = 34, Median = 35, Park = 36,
        Plaza = 37, Promenade = 38, Seawall = 39, Ballast = 40, Rail = 41, Lot = 42, Sand = 43, Platform = 44, Fill = 45;
}

// (its arrays are only ever read while jobs run, and with no city they're empty: no safety checks on them)
public struct CityGround
{
    public bool on;
    [ReadOnly, NativeDisableContainerSafetyRestriction] public NativeArray<float> dist;    // signed distance to the coast (m), every Cell
    [ReadOnly, NativeDisableContainerSafetyRestriction] public NativeArray<byte> style;    // the nearest coast's style (0 beach, 1 seawall, 2 rocks)
    [ReadOnly, NativeDisableContainerSafetyRestriction] public NativeArray<byte> mass;     // which land (0 none; the nearest one's for the sea)
    [ReadOnly, NativeDisableContainerSafetyRestriction] public NativeArray<float> belt;    // mainland: how far inland the city strip goes there (hills past it)
    [ReadOnly, NativeDisableContainerSafetyRestriction] public NativeArray<CityRect> rects;
    [ReadOnly, NativeDisableContainerSafetyRestriction] public NativeArray<int> bucketStart;   // nb * nb + 1
    [ReadOnly, NativeDisableContainerSafetyRestriction] public NativeArray<int> bucketItems;
    [ReadOnly, NativeDisableContainerSafetyRestriction] public NativeArray<byte> cover;   // (the real map: CityKind's cover, every Cell)
    public int n, nb, seed;
    public bool real;                 // the real map (Miami, CityReal): its own ground cover, sea depths, no hills
    public float oceanX;              // (the real map: east of this the water is the open Atlantic, deeper)
    public float half, cell, bcell;
    public float mx, mz, mr, mh;   // the mountain: its middle, radius and height (0: none)

    public const float Sea = Gen.Water, Street = 0.65f, Walk = 0.85f, BeachW = 40f;

    float Sample(NativeArray<float> a, float x, float z)
    {
        float fx = (x + half) / cell - 0.5f, fz = (z + half) / cell - 0.5f;
        int ix = Mathf.FloorToInt(fx), iz = Mathf.FloorToInt(fz);
        float tx = fx - ix, tz = fz - iz;
        int x0 = Mathf.Clamp(ix, 0, n - 1), x1 = Mathf.Clamp(ix + 1, 0, n - 1), z0 = Mathf.Clamp(iz, 0, n - 1), z1 = Mathf.Clamp(iz + 1, 0, n - 1);
        return Mathf.Lerp(Mathf.Lerp(a[x0 + n * z0], a[x1 + n * z0], tx), Mathf.Lerp(a[x0 + n * z1], a[x1 + n * z1], tx), tz);
    }
    int CellOf(float x, float z)
    {
        int ix = Mathf.Clamp(Mathf.FloorToInt((x + half) / cell), 0, n - 1), iz = Mathf.Clamp(Mathf.FloorToInt((z + half) / cell), 0, n - 1);
        return ix + n * iz;
    }
    public float Dist(float x, float z) => Sample(dist, x, z);
    public int StyleAt(float x, float z) => style[CellOf(x, z)];
    public int MassAt(float x, float z) => mass[CellOf(x, z)];

    // the rectangle that wins at a point (-1: none), and how many roads overlap there (2+: a junction)
    public int RectAt(float x, float z, out int roads)
    {
        roads = 0;
        int bx = Mathf.FloorToInt((x + half) / bcell), bz = Mathf.FloorToInt((z + half) / bcell);
        if (bx < 0 || bz < 0 || bx >= nb || bz >= nb) return -1;
        int b = bx + nb * bz, best = -1, rank = 0;
        for (int i = bucketStart[b]; i < bucketStart[b + 1]; i++)
        {
            int r = bucketItems[i];
            var q = rects[r];
            if (x < q.x0 || x >= q.x1 || z < q.z0 || z >= q.z1) continue;
            if (q.axis == 2 && !q.Holds(x, z, out _, out _)) continue;
            if (q.kind == CityKind.Road) roads++;
            if (q.kind > rank) { rank = q.kind; best = r; }
        }
        return best;
    }

    // what's painted or built into a road at a point: 0 plain asphalt, 1 white line, 2 yellow line, 3 median
    public int RoadMark(CityRect q, float x, float z)
    {
        if (q.axis == 2) return RealMark(q, x, z);
        float along = q.axis == 0 ? x : z, across = (q.axis == 0 ? z : x) - q.c;
        float a = Mathf.Abs(across);
        bool dash = Mod(along, 9f) < 3f;
        if (q.sub == 2) return 0;                                         // an alley: plain asphalt
        if (q.sub == 0) return a < 0.2f && dash ? 2 : 0;                  // street: the yellow dashes down the middle (two cubes)
        if (a < 1.2f) return 3;                                           // avenue: the median (2.4 m)
        if (Mathf.Abs(a - 4.5f) < 0.1f && dash) return 1;                  // the white dashes between its lanes (one cube)
        return 0;
    }
    static float Mod(float v, float m) { float r = v - Mathf.Floor(v / m) * m; return r; }

    // a real road's paint (US style): a solid yellow line down the middle of a two-way road; white dashes 3 m long
    // every 12 m between lanes going the same way; nothing on alleys and service roads
    int RealMark(CityRect q, float x, float z)
    {
        q.Holds(x, z, out float along, out float across);
        if (q.sub == 2) return 0;
        bool dash = Mod(along, 12f) < 3f;
        int lanes = Mathf.Max(1, (int)q.lanes);
        float lw = 2f * q.hw / lanes;
        if (q.sub == 0 || q.sub == 4)
        {
            if (Mathf.Abs(across) < 0.15f) return 2;                       // the yellow line down the middle
            if (q.sub == 4 && lanes >= 4)
            {
                int per = lanes / 2;
                float a = Mathf.Abs(across);
                for (int k = 1; k < per; k++) if (Mathf.Abs(a - k * lw) < 0.1f) return dash ? 1 : 0;
            }
            return 0;
        }
        // one way: white dashes between its lanes
        float fromEdge = across + q.hw;
        for (int k = 1; k < lanes; k++) if (Mathf.Abs(fromEdge - k * lw) < 0.1f) return dash ? 1 : 0;
        return 0;
    }
    int CoverAt(float x, float z) => cover.IsCreated && cover.Length > 0 ? cover[CellOf(x, z)] : 0;

    // the land's height at a point
    public float Height(float x, float z)
    {
        if (real) return RealHeight(x, z);
        float d = Dist(x, z);
        int st = StyleAt(x, z), m = MassAt(x, z);
        float h;
        if (d >= 0f)
        {
            h = Walk;
            if (st == 0 && d < BeachW) h = Mathf.Lerp(Sea - 0.7f, Walk, Smooth(0f, BeachW, d));
            else if (st == 2 && d < 34f)
            {
                float lump = Gen.Noise3(x * 0.09f, 1.3f, z * 0.09f, seed + 301) * 1.8f + Gen.Noise3(x * 0.3f, 2.1f, z * 0.3f, seed + 302) * 0.5f;
                h = Mathf.Lerp(Sea - 0.8f, Walk, Smooth(0f, 34f, d)) + Mathf.Max(0f, lump) * (1f - Smooth(20f, 34f, d));
            }
            if (st == 1 && d < 0.4f) h = Walk + 0.6f;                     // the low wall along the seawall's edge
            h += Mount(x, z);                                             // the mountain (only in its park: no roads or lots on it)
            if (m == 1)
            {
                // the mainland: past its city strip the land rises into hills, mountains at the back
                float inland = d - Sample(belt, x, z);
                if (inland > 0f)
                {
                    float hill = 40f + 60f * Gen.Noise3(x / 700f, 3.3f, z / 700f, seed + 310) + 25f * Gen.Noise3(x / 160f, 1.7f, z / 160f, seed + 311);
                    float rise = Smooth(0f, 700f, inland);
                    h += rise * rise * Mathf.Max(8f, hill + inland * 0.12f) + Gen.Noise3(x / 37f, 4.4f, z / 37f, seed + 312) * 1.2f * rise;
                }
            }
            {
                int r = RectAt(x, z, out int roads);
                if (r >= 0)
                {
                    var q = rects[r];
                    if (q.kind == CityKind.Road || q.kind == CityKind.Crosswalk)
                    {
                        h = Street;
                        if (q.kind == CityKind.Road && roads < 2 && RoadMark(q, x, z) == 3) h = Walk;   // (the median, a cube up)
                    }
                    else if (q.kind == CityKind.Ballast)
                    {
                        float a = Mathf.Abs((q.axis == 0 ? z : x) - q.c);
                        h = a > 0.6f && a < 0.8f ? Walk + 0.2f : Walk;        // the two rails
                    }
                    else if (q.kind == CityKind.Platform) h = Walk + 0.8f;
                }
            }
        }
        else
        {
            // the sea floor: deeper further out; a seawall drops straight to 3.4 m under the water, rising to the same
            // floor as everywhere else further out (so where the nearest coast changes there's no step)
            float off = -d;
            h = Mathf.Lerp(Sea - 0.7f, Sea - 9f, Smooth(0f, 180f, off));
            if (st == 1) h -= 2.7f * (1f - Smooth(10f, 140f, off));
            h += Gen.Noise3(x * 0.05f, 6.2f, z * 0.05f, seed + 303) * 0.5f;
        }
        return h;
    }

    // the real map's ground: flat (Miami's about a metre or two above the water), beaches sloping to the water, the
    // roads a cube under the sidewalks; the bay shallow (2 to 3 m), the Atlantic deeper further out; piers out
    // over the water at walk level
    float RealHeight(float x, float z)
    {
        float d = Dist(x, z);
        int st = StyleAt(x, z);
        int r = RectAt(x, z, out int roads);
        if (d < 0f)
        {
            if (r >= 0 && rects[r].kind == CityKind.Plaza && rects[r].sub == 1) return Walk;   // a pier
            float off = -d;
            bool ocean = x > oceanX;
            float h = ocean ? Mathf.Lerp(Sea - 0.8f, Sea - 10f, Smooth(0f, 400f, off)) : Mathf.Lerp(Sea - 0.7f, Sea - 3f, Smooth(0f, 120f, off));
            if (st == 1 && !ocean) h -= 1.2f * (1f - Smooth(6f, 60f, off));   // (a seawall drops straight into deeper water)
            return h + Gen.Noise3(x * 0.05f, 6.2f, z * 0.05f, seed + 303) * 0.25f;
        }
        float g = Walk;
        if (st == 0 && d < BeachW) g = Mathf.Lerp(Sea - 0.7f, Walk, Smooth(0f, BeachW, d));
        else if (st == 2 && d < 14f) g = Mathf.Lerp(Sea - 0.6f, Walk, Smooth(0f, 14f, d)) + Mathf.Max(0f, Gen.Noise3(x * 0.4f, 2.1f, z * 0.4f, seed + 302)) * 0.6f;
        if (r >= 0)
        {
            var q = rects[r];
            if (q.kind == CityKind.Road || q.kind == CityKind.Crosswalk) return Street;
            if (q.kind == CityKind.Ballast) { q.Holds(x, z, out _, out float a); a = Mathf.Abs(a); return a > 0.6f && a < 0.8f ? Walk + 0.2f : Walk; }
        }
        return g;
    }

    // how far out a point is against the mountain's edge (1 on it): its outline uneven, not a circle
    public float MountR(float x, float z, float cx, float cz, float rad)
    {
        float dx = x - cx, dz = z - cz, d = Mathf.Sqrt(dx * dx + dz * dz);
        float a = Mathf.Atan2(dz, dx);
        float k = 1f + 0.2f * Gen.Noise3(Mathf.Cos(a) * 1.3f, Mathf.Sin(a) * 1.3f, 7.7f, seed + 333) + 0.07f * Gen.Noise3(Mathf.Cos(a) * 4f, Mathf.Sin(a) * 4f, 2.1f, seed + 334);
        return d / (rad * k);
    }
    // the mountain's height over the city at a point: a broad rounded hill, lumpy, with a second shoulder
    public float Mount(float x, float z)
    {
        if (mh <= 0f) return 0f;
        float dx = x - mx, dz = z - mz, r = MountR(x, z, mx, mz, mr);
        if (r >= 1f) return 0f;
        float k = 0.5f + 0.5f * Mathf.Cos(Mathf.PI * r);
        float shoulder = Mathf.Max(0f, 1f - Mathf.Sqrt((dx + mr * 0.35f) * (dx + mr * 0.35f) + (dz - mr * 0.25f) * (dz - mr * 0.25f)) / (mr * 0.45f));
        float lump = 1f + 0.12f * Gen.Noise3(x / 70f, 3.9f, z / 70f, seed + 330) + 0.05f * Gen.Noise3(x / 20f, 1.9f, z / 20f, seed + 331);
        return (mh * Mathf.Pow(k, 1.2f) + mh * 0.25f * shoulder * shoulder * k) * lump;
    }

    // what the ground is at a point inside it (depth: how far under the surface)
    public byte Material(float x, float y, float z, float depth)
    {
        if (real) return RealMaterial(x, y, z, depth);
        float d = Dist(x, z);
        int st = StyleAt(x, z), m = MassAt(x, z);
        if (st == 1 && d > -1.2f && d < 1.4f && y > Sea - 4.6f) return CityMat.Seawall;   // the seawall's face
        if (d < 0f) return y < Sea - 3f ? (byte)6 : (byte)20;                             // the sea floor
        if (depth > 0.3f) return depth > 3f ? (byte)3 : st == 0 && d < BeachW + 5f ? (byte)20 : CityMat.Fill;
        int r = RectAt(x, z, out int roads);
        if (r < 0)
        {
            if (st == 0 && d < BeachW) return 20;                                           // the beach
            if (st == 2 && d < 34f) return d < 22f ? (byte)3 : (byte)20;                    // the rocks
            if (st == 1 && d < 10f) return CityMat.Promenade;
            if (m == 1 && d > Sample(belt, x, z) + 30f)
            {
                float high = Height(x, z);
                return high > 95f ? (byte)3 : (byte)18;                                     // the hills: jungle grass, rock up top
            }
            if (Mount(x, z) > mh * 0.82f && Gen.Noise3(x / 25f, 2.2f, z / 25f, seed + 332) > -0.1f) return 3;   // (rock at the top)
            return CityMat.Park;
        }
        var q = rects[r];
        switch (q.kind)
        {
            case CityKind.Road:
            {
                if (roads >= 2) return CityMat.Asphalt;
                int mark = RoadMark(q, x, z);
                return mark == 1 ? CityMat.LineWhite : mark == 2 ? CityMat.LineYellow : mark == 3 ? CityMat.Median : CityMat.Asphalt;
            }
            case CityKind.Crosswalk:
            {
                float across = q.axis == 0 ? z : x;
                return Mod(across - q.c, 1.2f) < 0.6f ? CityMat.LineWhite : CityMat.Asphalt;
            }
            case CityKind.Sidewalk: return CityMat.Sidewalk;
            case CityKind.Ballast:
            {
                float a = Mathf.Abs((q.axis == 0 ? z : x) - q.c);
                return a > 0.6f && a < 0.8f ? CityMat.Rail : CityMat.Ballast;
            }
            case CityKind.Platform: return CityMat.Platform;
            case CityKind.Park: return CityMat.Park;
            case CityKind.Plaza: return CityMat.Plaza;
            default: return CityMat.Lot;
        }
    }
    static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

    // what the real map's ground is: the roads, sidewalks, crossings and rails; else its cover (grass in the parks
    // and yards, sand on the beaches, paving in the lots, the port's concrete); seawalls at the bay's edge
    byte RealMaterial(float x, float y, float z, float depth)
    {
        float d = Dist(x, z);
        int st = StyleAt(x, z);
        if (st == 1 && d > -1.2f && d < 1.4f && y > Sea - 4.6f) return CityMat.Seawall;
        int r = RectAt(x, z, out int roads);
        if (d < 0f)
        {
            if (r >= 0 && rects[r].kind == CityKind.Plaza && rects[r].sub == 1 && depth < 0.3f) return CityMat.Promenade;   // a pier's deck
            return y < Sea - 3f ? (byte)6 : (byte)20;
        }
        if (depth > 0.3f) return depth > 3f ? (byte)3 : st == 0 && d < BeachW + 5f ? (byte)20 : CityMat.Fill;
        if (r >= 0)
        {
            var q = rects[r];
            q.Holds(x, z, out float along, out float across);
            switch (q.kind)
            {
                case CityKind.Road:
                {
                    if (roads >= 2) return CityMat.Asphalt;
                    int mark = RealMark(q, x, z);
                    return mark == 1 ? CityMat.LineWhite : mark == 2 ? CityMat.LineYellow : CityMat.Asphalt;
                }
                case CityKind.Crosswalk: return Mod(along + q.hl, 1.2f) < 0.6f ? CityMat.LineWhite : CityMat.Asphalt;   // (bars across the way you walk, along the traffic)
                case CityKind.Sidewalk: return CityMat.Sidewalk;
                case CityKind.Ballast: { float a = Mathf.Abs(across); return a > 0.6f && a < 0.8f ? CityMat.Rail : CityMat.Ballast; }
                case CityKind.Plaza: return CityMat.Plaza;
            }
        }
        if (st == 0 && d < BeachW) return 20;
        if (st == 2 && d < 14f) return 3;
        switch (CoverAt(x, z))
        {
            case 1: case 7: return CityMat.Park;
            case 2: return 20;
            case 3: return CityMat.Plaza;
            case 4: return 18;
            case 5: return CityMat.Median;
            case 6: return 2;
            case 8: return CityMat.Lot;
            case 9: return CityMat.Seawall;
            default: return st == 1 && d < 6f ? CityMat.Promenade : CityMat.Park;
        }
    }
}

// Gen's functions ask here first. [BurstDiscard]: inside Burst jobs this is left out (they read the city through
// CityGround themselves); on the main thread it hands over to the city while there is one.
public static class CityHook
{
    [BurstDiscard] public static void Height(float x, float z, ref bool on, ref float h)
    { if (CityMap.On) { on = true; h = CityMap.Current.ground.Height(x, z); } }
    [BurstDiscard] public static void Material(float x, float y, float z, float depth, ref bool on, ref byte m)
    { if (CityMap.On) { on = true; m = CityMap.Current.ground.Material(x, y, z, depth); } }
    [BurstDiscard] public static void Flag(ref bool on) { if (CityMap.On) on = true; }
}

public partial class CityMap
{
    public static CityMap Current;
    public static bool On => Current != null && Current.ground.on;

    public enum MassKind { Mainland, Downtown, Resort, Key }
    public enum District { None, Towers, Midrise, Shops, Houses, Hotel, Industry }
    public enum Use { Building, Bridge }
    // what a building is for (its inside, its sign, its colours and its shape go by it)
    public enum Role { Office, Apartments, Hotel, Hospital, Police, FireStation, School, Bank, Shop, Supermarket, Restaurant, House, Warehouse, Factory }
    // its shape seen from above (CityFacades): a plain block, an L, a U open to the street, a T, a courtyard, cut front
    // corners, a podium with a tower set back on it, a tower stepping in as it rises, a tower tapering as it rises
    // ... and the towers: round (or oval), twisting as it rises, oval floors turning as they rise, a bundle of square tubes
    // stopping at different heights, a crown flaring out at the top, blocks stacked off-centre, three wings round a
    // middle stepping back in turn
    public enum Form { Box, L, U, T, Courtyard, Chamfer, Podium, Stepped, Tapered, Round, Twist, Wave, Bundled, Flared, Stacked, Tiered, Custom, Real }   // (Custom: CityLooks' recipe; Real: its real outline, CityReal)
    // what's on top of a tower: a spire, a stepped pinnacle with a needle, a pair of antennas
    public enum Crown { None, Spire, Pinnacle, Antennas }
    // its outside: all glass, windows punched in a wall (pilasters, cornices), long ribbons of window, brick
    public enum Facade { Curtain, Punched, Ribbon, Brick }

    public class Mass
    {
        public byte id; public MassKind kind; public string name;
        public Vector2 c, h; public float p, wob, beachAt; public int seed;
        public float x0, z0, x1, z1;   // its extent (from the grid)
        public bool city;
    }
    // a building, or a piece of a bridge: what CityBuildings puts up
    public class Building
    {
        public Use use;
        public float x0, z0, x1, z1, y0;    // footprint (world), where it stands
        public int floors; public float floorH, groundH, height;
        public District district; public int style; public int seed;
        public int front;                   // the side facing the street: 0 -z, 1 +x, 2 +z, 3 -x
        public Color wall, trim, glass, roof;
        public bool helipad;
        // a bridge piece
        public int axis; public float deckA, deckB, endA, endB; public float width; public bool rail, pillar;
        public int tile;                    // its skyline tile
        // what it's for and how it looks (AssignLook, from its own seed: the layout is untouched)
        public Role role; public Form form; public Facade facade;
        public int formA, formB;            // the form's numbers (which side the L's leg is on, the podium's storeys, how far it steps in)
        public Crown crown;
        public bool strip;                  // a band of coloured cladding up the front
        public int wallCubes = 2;           // how thick its walls are (cubes)
        public float glassThick = 0.5f;     // how thick its glass is (cubes)
        public float blank;                 // how much of its walls is solid (window bays left out)
        public bool blankSides;             // its side walls solid (in a row, wall to wall with its neighbours)
        public bool balconies, pitched, awning;
        public Color accent;                // the role's colour (the hospital's red, the police's blue...)
        public CityLook look;               // its recipe: shape, colours, plants (CityLooks)
        public Quarter quarter;             // the neighbourhood it's in (rich, poor, downtown...)
        public int index;
        // the real map's: its outline (world metres), as one or more pieces each standing between two heights (a
        // podium, the tower on it), each a set of rings (the first its outside, the rest courtyards)
        public Footprint[] shape;
        public Footprint shapeBase;          // (mapped in parts: its own outline, for a bottom storey no part covers)
        public string name;
        // a real bridge's piece at an angle: from (ax, az) to (bx, bz), its deck that high at each end over the street
        public bool oriented; public float ax, az, bx, bz, ha, hb; public byte deckKind, deckSub, deckLanes;
    }
    public class Footprint { public float minH, maxH; public Vector2[][] rings; }
    public class Bridge { public int axis; public float c, a, b, width; public bool rail; }
    struct Line { public int axis; public float c, w; public bool avenue; public float a, b; public byte mass; }

    public CityGround ground;
    public int seed; public float size, half;
    public const float Cell = 4f, BCell = 32f;
    public int n;
    public float[] dist; public byte[] style, mass; public float[] belt;
    public readonly List<Mass> masses = new List<Mass>();
    public readonly List<CityRect> rects = new List<CityRect>();
    public readonly List<Building> buildings = new List<Building>();
    public readonly List<Bridge> bridges = new List<Bridge>();
    public Vector3 spawn;
    public float buildSeconds;
    System.Random rng;

    // ------------------------------------------------------------------ making it
    public static CityMap Build(int seed, float size)
    {
        if (Current != null) Current.Dispose();
        var t0 = System.Diagnostics.Stopwatch.StartNew();
        var real = Resources.Load<TextAsset>("MiamiMap");
        if (real != null)
        {
            // the real city (Miami, from OpenStreetMap: CityReal)
            var mr = Real(real.bytes, seed);
            Resources.UnloadAsset(real);
            mr.buildSeconds = (float)t0.Elapsed.TotalSeconds;
            Current = mr;
            return mr;
        }
        var m = new CityMap { seed = seed, size = size, half = size * 0.5f, rng = new System.Random(seed) };
        m.n = Mathf.RoundToInt(size / Cell);
        m.Land();
        m.Distances();
        m.Roads();
        m.Upload();
        m.Trees();   // (after the ground's made: they're kept off everything the city put down)
        m.buildSeconds = (float)t0.Elapsed.TotalSeconds;
        Current = m;
        return m;
    }

    public void Dispose()
    {
        ground.on = false;
        if (ground.dist.IsCreated) ground.dist.Dispose();
        if (ground.style.IsCreated) ground.style.Dispose();
        if (ground.mass.IsCreated) ground.mass.Dispose();
        if (ground.belt.IsCreated) ground.belt.Dispose();
        if (ground.rects.IsCreated) ground.rects.Dispose();
        if (ground.bucketStart.IsCreated) ground.bucketStart.Dispose();
        if (ground.bucketItems.IsCreated) ground.bucketItems.Dispose();
        if (ground.cover.IsCreated) ground.cover.Dispose();
        if (Current == this) Current = null;
    }

    float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
    int Idx(int i, int k) => i + n * k;
    float CX(int i) => -half + (i + 0.5f) * Cell;
    int GI(float x) => Mathf.Clamp(Mathf.FloorToInt((x + half) / Cell), 0, n - 1);

    // ---- the land, laid out like Montreal: a big island north of a wide river (the city), the south shore across
    // the river (suburbs, a port), a park island in the river off downtown, a canal running west from the old port,
    // and a mountain park behind downtown. All of it moved, bent and sized by the seed.
    // (the layout is worked out "east-ward" (e): with flip on, the whole thing is mirrored east to west, so the
    // port, the canal and the mountain can be on either side of downtown. dxC and canalX1 are in that space)
    float dxC, canalZ, canalX1, mx, mz, mr, mh; bool flip;
    float E(float x) => flip ? -x : x;
    float W(float e) => flip ? -e : e;
    float RiverN(float x) => -250f + Gen.Noise3(x / 900f, 1.1f, 0.3f, seed + 201) * 120f + Gen.Noise3(x / 260f, 2.3f, 0.7f, seed + 202) * 35f;
    float RiverS(float x) => RiverN(x) - (720f + Gen.Noise3(x / 1100f, 3.1f, 0.9f, seed + 203) * 160f);
    bool Canal(float x, float z) { float e = E(x); return (e < canalX1 + 15f && Mathf.Abs(z - canalZ) < 15f) || (Mathf.Abs(e - canalX1) < 15f && z < canalZ + 15f && z > RiverN(x) - 40f); }
    float MountainR(float x, float z) => ground.MountR(x, z, mx, mz, mr);

    void Land()
    {
        flip = rng.NextDouble() < 0.5;
        dxC = R(-420f, 120f);
        canalX1 = dxC - R(240f, 300f);
        float maxN = -1e9f;
        for (float e = -half; e <= canalX1 + 40f; e += 16f) maxN = Mathf.Max(maxN, RiverN(W(e)));
        canalZ = Snap(maxN + R(230f, 290f));
        ground.seed = seed;   // (the mountain's outline reads it)
        mx = W(dxC + R(150f, 450f)); mz = RiverN(mx) + R(1250f, 1420f); mr = R(420f, 520f); mh = R(85f, 120f);
        var island = new Mass { id = 1, kind = MassKind.Mainland, name = "The Island", city = true };
        var south = new Mass { id = 2, kind = MassKind.Mainland, name = "South Shore", city = true };
        float pc = W(dxC + R(600f, 900f)), pz = (RiverN(pc) + RiverS(pc)) * 0.5f, pw = RiverN(pc) - RiverS(pc);
        var park = new Mass { id = 3, kind = MassKind.Resort, name = "Park Island", city = false, p = 2.6f, wob = 0.08f,
            c = new Vector2(pc, pz), h = new Vector2(R(240f, 360f), Mathf.Min(R(80f, 130f), pw * 0.22f)) };
        masses.Add(island); masses.Add(south); masses.Add(park);
        foreach (var o in masses) { o.seed = seed + o.id * 31; }

        mass = new byte[n * n];
        for (int k = 0; k < n; k++)
            for (int i = 0; i < n; i++)
            {
                float x = CX(i), z = CX(k);
                byte id = 0;
                if (z > RiverN(x)) id = Canal(x, z) ? (byte)0 : (byte)1;
                else if (z < RiverS(x)) id = 2;
                else
                {
                    float ax = Mathf.Abs(x - park.c.x) / park.h.x, az = Mathf.Abs(z - park.c.y) / park.h.y;
                    if (ax < 1.3f && az < 1.3f)
                    {
                        float q = Mathf.Pow(Mathf.Pow(ax, park.p) + Mathf.Pow(az, park.p), 1f / park.p);
                        float wob = Gen.Noise3(x / 90f, 1.7f, z / 90f, park.seed) * park.wob;
                        if (q < 1f + wob) id = 3;
                    }
                }
                mass[Idx(i, k)] = id;
            }
        foreach (var o in masses) { o.x0 = 1e9f; o.z0 = 1e9f; o.x1 = -1e9f; o.z1 = -1e9f; }
        for (int k = 0; k < n; k++)
            for (int i = 0; i < n; i++)
            {
                int id = mass[Idx(i, k)]; if (id == 0) continue;
                var o = masses[id - 1];
                float x = CX(i), z = CX(k);
                o.x0 = Mathf.Min(o.x0, x); o.x1 = Mathf.Max(o.x1, x); o.z0 = Mathf.Min(o.z0, z); o.z1 = Mathf.Max(o.z1, z);
            }
        // the places' names, for the map
        float rn = RiverN(W(dxC)), me = E(mx);
        places.Add(("Downtown", new Vector2(W(dxC), rn + 820f)));
        places.Add(("Old Town", new Vector2(W(dxC), rn + 190f)));
        places.Add(("The Mountain", new Vector2(mx, mz)));
        places.Add(("The Heights", new Vector2(W(me - mr * 1.7f), mz - mr * 0.3f)));
        places.Add(("The Plateau", new Vector2(W(me + mr * 1.6f), mz + mr * 0.4f)));
        places.Add(("Canal District", new Vector2(W(canalX1 - 600f), canalZ + 160f)));
        places.Add((flip ? "West End" : "East End", new Vector2(W(dxC + 1500f), RiverN(W(dxC + 1500f)) + 850f)));
        places.Add(("The Port", new Vector2(W(dxC + 1350f), RiverN(W(dxC + 1350f)) + 230f)));
        places.Add(("North End", new Vector2(W(dxC + 300f), Mathf.Min(half - 150f, mz + mr * 2.2f))));
        places.Add(("South Shore", new Vector2(W(dxC + 200f), RiverS(W(dxC + 200f)) - 450f)));
        places.Add(("Park Island", park.c));
    }
    public readonly List<(string name, Vector2 at)> places = new List<(string, Vector2)>();

    Mass M(int id) => id >= 1 && id <= masses.Count ? masses[id - 1] : null;

    // the coast's style at a point of a piece of land: 0 beach, 1 seawall, 2 rocks
    byte StyleOf(int id, float wx, float z)
    {
        float x = E(wx);
        float rock = Gen.Noise3(wx / 140f, 5.5f, z / 140f, seed + 220);
        switch (id)
        {
            case 1:
                if (x < canalX1 + 60f && Mathf.Abs(z - canalZ) < 60f || Mathf.Abs(x - canalX1) < 60f && z < canalZ + 60f) return 1;   // the canal's walls (x: east-ward)
                if (Mathf.Abs(x - dxC) < 1050f || x > dxC + 1000f && x < dxC + 1750f) return 1;   // the old port and the port
                return rock > 0.15f ? (byte)2 : (byte)0;
            case 2:
                if (x > dxC + 250f && x < dxC + 1500f) return 1;                                  // the south shore's port
                return rock > 0.05f ? (byte)2 : (byte)0;
            default: return rock > -0.1f ? (byte)2 : (byte)0;
        }
    }

    // ---- the distance map: every square's distance to the coast, which land and coast style is nearest
    void Distances()
    {
        int N = n * n;
        var near = new int[N];   // the nearest square of the other kind (land for sea, sea for land)
        var d2 = new float[N];
        for (int i = 0; i < N; i++) { near[i] = -1; d2[i] = float.MaxValue; }
        // the squares on the coast (next to the other kind) start it off
        for (int k = 0; k < n; k++)
            for (int i = 0; i < n; i++)
            {
                int a = Idx(i, k); bool land = mass[a] != 0;
                for (int dk = -1; dk <= 1; dk++)
                    for (int di = -1; di <= 1; di++)
                    {
                        int ii = i + di, kk = k + dk;
                        if (ii < 0 || kk < 0 || ii >= n || kk >= n || (di == 0 && dk == 0)) continue;
                        int b = Idx(ii, kk);
                        if ((mass[b] != 0) != land)
                        {
                            float dd = di * di + dk * dk;
                            if (dd < d2[a]) { d2[a] = dd; near[a] = b; }
                        }
                    }
            }
        // two sweeps, each square taking its neighbours' nearest if that's nearer (only within its own kind)
        for (int pass = 0; pass < 2; pass++)
        {
            int s = pass == 0 ? 1 : -1;
            int kS = pass == 0 ? 0 : n - 1, kE = pass == 0 ? n : -1;
            for (int k = kS; k != kE; k += s)
            {
                for (int i = pass == 0 ? 0 : n - 1; i != (pass == 0 ? n : -1); i += s) Relax(i, k, s, near, d2);
                for (int i = pass == 0 ? n - 1 : 0; i != (pass == 0 ? -1 : n); i -= s) Relax(i, k, s, near, d2);
            }
        }
        dist = new float[N]; style = new byte[N]; belt = new float[N];
        var landStyle = new byte[N];
        for (int k = 0; k < n; k++) for (int i = 0; i < n; i++) { int a = Idx(i, k); if (mass[a] != 0) landStyle[a] = StyleOf(mass[a], CX(i), CX(k)); }
        for (int k = 0; k < n; k++)
            for (int i = 0; i < n; i++)
            {
                int a = Idx(i, k); bool land = mass[a] != 0;
                float dd = near[a] >= 0 ? Mathf.Sqrt(d2[a]) * Cell - Cell * 0.5f : size;
                dist[a] = land ? dd : -dd;
                if (land) style[a] = landStyle[a];
                else if (near[a] >= 0) { style[a] = landStyle[near[a]]; mass[a] = mass[near[a]]; }
                belt[a] = 1e5f;   // (no hills behind the city: the whole island is city; the mountain is its own)
            }
        // (the sea squares took their nearest land's id: keep land-only ids for building the roads)
        landMask = new bool[N];
        for (int a = 0; a < N; a++) landMask[a] = dist[a] >= 0f;
    }
    bool[] landMask;

    void Relax(int i, int k, int s, int[] near, float[] d2)
    {
        int a = Idx(i, k); bool land = mass[a] != 0;
        for (int dk = -1; dk <= 1; dk++)
            for (int di = -1; di <= 1; di++)
            {
                if (di == 0 && dk == 0) continue;
                int ii = i + di, kk = k + dk;
                if (ii < 0 || kk < 0 || ii >= n || kk >= n) continue;
                int b = Idx(ii, kk);
                if ((mass[b] != 0) != land || near[b] < 0) continue;
                int t = near[b], ti = t % n, tk = t / n;
                float dd = (ti - i) * (ti - i) + (tk - k) * (tk - k);
                if (dd < d2[a]) { d2[a] = dd; near[a] = t; }
            }
    }

    float DistAt(float x, float z) { int i = GI(x), k = GI(z); return dist[Idx(i, k)]; }
    int MassAtPt(float x, float z) { int a = Idx(GI(x), GI(z)); return landMask[a] ? mass[a] : 0; }
    int StyleAtPt(float x, float z) => style[Idx(GI(x), GI(z))];
    float Margin(int st) => st == 1 ? 18f : st == 2 ? 40f : 52f;

    // is a point good city ground on a piece of land (far enough from the coast, off the mountain)
    bool OnCityGround(int id, float x, float z, float extra = 0f)
    {
        if (MassAtPt(x, z) != id || !M(id).city) return false;
        float d = DistAt(x, z);
        if (d < Margin(StyleAtPt(x, z)) + extra) return false;
        if (MountainR(x, z) < 1.12f + extra / mr) return false;
        return true;
    }

    // ---- the neighbourhoods
    public enum Quarter { Core, Downtown, OldTown, Plateau, Rich, Poor, Suburb, Industrial, Port, Park,
        // the real map's (Miami)
        Brickell, Edgewater, Wynwood, Overtown, LittleHavana, TheRoads, Islands, SouthBeach, MiamiBeach }
    public Quarter QuarterAt(float wx, float z)
    {
        int id = MassAtPt(wx, z);
        float wob = Gen.Noise3(wx / 260f, 4.4f, z / 260f, seed + 240) * 110f;
        float x = E(wx), mxe = E(mx);   // (east-ward)
        if (id == 0 || id == 3) return Quarter.Park;
        if (id == 2)
        {
            if (RiverS(wx) - z < 380f + wob && x > dxC + 150f && x < dxC + 1650f) return Quarter.Industrial;
            return Gen.Noise3(x / 700f, 5.5f, z / 700f, seed + 241) > 0.3f ? Quarter.Rich : Quarter.Suburb;
        }
        if (MountainR(wx, z) < 1.12f) return Quarter.Park;
        float zr = z - RiverN(wx);
        if (zr < 380f + wob * 0.5f && Mathf.Abs(x - dxC) < 820f + wob && x > canalX1 - 60f) return Quarter.OldTown;
        float ex = (x - dxC) / 950f, ez = (zr - 820f) / 430f, dc = ex * ex + ez * ez;
        if (dc < 1f + wob / 400f) return dc < 0.33f ? Quarter.Core : Quarter.Downtown;
        if (x < canalX1 + 40f && Mathf.Abs(z - canalZ) < 150f + wob * 0.5f) return Quarter.Industrial;
        if (x < canalX1 + 40f && z < canalZ + 460f + wob) return Quarter.Poor;
        if (x > dxC + 950f && zr < 520f + wob) return Quarter.Port;
        if (x > dxC + 1050f && zr < 1350f + wob) return Quarter.Poor;
        float dm = MountainR(wx, z);
        if (x < mxe - 150f && dm < 2.7f + wob / 300f) return Quarter.Rich;
        if (zr < 2200f + wob) return Gen.Noise3(wx / 420f, 6.1f, z / 420f, seed + 242) > 0.45f ? Quarter.Poor : Quarter.Plateau;
        return Quarter.Suburb;
    }
    public string PlaceAt(float x, float z)
    {
        string best = null; float bd = 700f * 700f;
        foreach (var p in places) { float d = (p.at - new Vector2(x, z)).sqrMagnitude; if (d < bd) { bd = d; best = p.name; } }
        return best;
    }

    // ------------------------------------------------------------------ roads, blocks, lots
    readonly List<Line> lines = new List<Line>();
    const float Lane = 3.4f, Side = 3.2f, AvSide = 4f, Median = 2.4f;
    static float RoadW(bool avenue) => avenue ? Median + 4f * Lane : 2f * Lane;
    static float Snap(float v) => Mathf.Round(v / 0.4f) * 0.4f;

    void Roads()
    {
        // the bridges over the river: where they go (one west, one over the park island, one east)
        var pk = M(3);
        var bridgeX = new List<float> { Snap(Mathf.Clamp(W(dxC - R(900f, 1300f)), -half + 200f, half - 200f)), Snap(pk.c.x + R(-60f, 60f)), Snap(Mathf.Clamp(W(dxC + R(1600f, 1900f)), -half + 200f, half - 200f)) };
        // the streets running north to south (across the river), shared by both shores; an avenue every fourth
        var xs = new List<float>(); var xAv = new List<bool>();
        int idx = 0;
        for (float c = -half + R(30f, 60f); c < half - 20f; c = Snap(c + R(74f, 96f)), idx++) { xs.Add(Snap(c)); xAv.Add(idx % 4 == 2); }
        foreach (float bx in bridgeX)
        {
            int best = 0; for (int i = 1; i < xs.Count; i++) if (Mathf.Abs(xs[i] - bx) < Mathf.Abs(xs[best] - bx)) best = i;
            xs[best] = bx; xAv[best] = true;
        }
        // the streets along the river: close together through the old town and downtown, further apart beyond
        float rn = RiverN(W(dxC));
        var zs = new List<float>(); var zAv = new List<bool>();
        idx = 0;
        for (float c = Snap(rn - 160f); c < half - 20f; idx++)
        {
            zs.Add(c); zAv.Add(idx % 3 == 1);
            c = Snap(c + (c - rn < 1350f ? R(96f, 126f) : R(150f, 215f)));
        }
        var zsS = new List<float>(); var zAvS = new List<bool>();
        idx = 0;
        for (float c = Snap(RiverS(W(dxC)) + 120f); c > -half + 20f; c = Snap(c - R(130f, 195f)), idx++) { zsS.Add(c); zAvS.Add(idx % 3 == 1); }
        foreach (var o in masses)
        {
            if (!o.city) continue;
            for (int axis = 0; axis < 2; axis++)
            {
                var cs = axis == 1 ? xs : o.id == 1 ? zs : zsS; var av = axis == 1 ? xAv : o.id == 1 ? zAv : zAvS;
                for (int li = 0; li < cs.Count; li++)
                {
                    float c = cs[li]; bool avenue = av[li];
                    float w = RoadW(avenue), side = avenue ? AvSide : Side, reach = w * 0.5f + side;
                    float a0 = axis == 0 ? o.x0 : o.z0, a1 = axis == 0 ? o.x1 : o.z1;
                    float runA = float.NaN;
                    for (float a = a0 - 4f; a <= a1 + 4f; a += 2f)
                    {
                        bool ok = Good(o.id, axis, a, c, reach);
                        if (ok && float.IsNaN(runA)) runA = a;
                        if ((!ok || a + 2f > a1 + 4f) && !float.IsNaN(runA))
                        {
                            float runB = ok ? a : a - 2f;
                            if (runB - runA > 36f) lines.Add(new Line { axis = axis, c = c, w = w, avenue = avenue, a = Snap(runA), b = Snap(runB), mass = o.id });
                            runA = float.NaN;
                        }
                    }
                }
            }
        }
        foreach (float bx in bridgeX) RiverBridge(bx);
        CanalBridges();
        // the roads, their sidewalks, and where they cross
        foreach (var l in lines)
        {
            float side = l.avenue ? AvSide : Side;
            Add(l.axis, l.a, l.b, l.c - l.w * 0.5f, l.c + l.w * 0.5f, CityKind.Road, l.c, (byte)(l.avenue ? 1 : 0));
            Add(l.axis, l.a, l.b, l.c - l.w * 0.5f - side, l.c - l.w * 0.5f, CityKind.Sidewalk, l.c, 0);
            Add(l.axis, l.a, l.b, l.c + l.w * 0.5f, l.c + l.w * 0.5f + side, CityKind.Sidewalk, l.c, 0);
        }
        junctions.Clear();
        for (int i = 0; i < lines.Count; i++)
        {
            var h = lines[i]; if (h.axis != 0) continue;
            for (int j = 0; j < lines.Count; j++)
            {
                var v = lines[j]; if (v.axis != 1) continue;
                if (v.c < h.a || v.c > h.b || h.c < v.a || h.c > v.b) continue;
                junctions.Add(new Vector2(v.c, h.c));
                // zebra crossings on both roads, either side of the junction
                float hs = h.avenue ? AvSide : Side, vs = v.avenue ? AvSide : Side;
                for (int s = -1; s <= 1; s += 2)
                {
                    float xa = v.c + s * (v.w * 0.5f), xb = xa + s * vs;
                    if (xa > h.a + 2f && xa < h.b - 2f) Add(0, Mathf.Min(xa, xb), Mathf.Max(xa, xb), h.c - h.w * 0.5f, h.c + h.w * 0.5f, CityKind.Crosswalk, h.c - h.w * 0.5f, 0);
                    float za = h.c + s * (h.w * 0.5f), zb = za + s * hs;
                    if (za > v.a + 2f && za < v.b - 2f) Add(1, Mathf.Min(za, zb), Mathf.Max(za, zb), v.c - v.w * 0.5f, v.c + v.w * 0.5f, CityKind.Crosswalk, v.c - v.w * 0.5f, 0);
                }
            }
        }
        Railway();
        Blocks();
        // where he starts: a sidewalk corner near the middle of downtown
        Vector2 want = new Vector2(W(dxC), rn + 820f), best2 = want; float bd = float.MaxValue;
        foreach (var j in junctions) { float dd = (j - want).sqrMagnitude; if (dd < bd && MassAtPt(j.x, j.y) == 1) { bd = dd; best2 = j; } }
        float off = RoadW(true) * 0.5f + 1.6f;
        spawn = new Vector3(best2.x + off, 0.85f, best2.y + off);
    }
    readonly List<Vector2> junctions = new List<Vector2>();

    // does a line's whole width sit on good ground at this point
    bool Good(int id, int axis, float a, float c, float reach)
    {
        float x0 = axis == 0 ? a : c - reach, z0 = axis == 0 ? c - reach : a;
        float x1 = axis == 0 ? a : c + reach, z1 = axis == 0 ? c + reach : a;
        return OnCityGround(id, x0, z0) && OnCityGround(id, x1, z1) && OnCityGround(id, (x0 + x1) * 0.5f, (z0 + z1) * 0.5f);
    }

    void Add(int axis, float a, float b, float lo, float hi, byte kind, float c, byte sub)
    {
        var r = axis == 0 ? new CityRect { x0 = a, x1 = b, z0 = lo, z1 = hi } : new CityRect { x0 = lo, x1 = hi, z0 = a, z1 = b };
        r.kind = kind; r.axis = (byte)axis; r.c = c; r.sub = sub;
        if (r.x1 - r.x0 < 0.05f || r.z1 - r.z0 < 0.05f) return;
        rects.Add(r);
    }
    void AddBox(float x0, float z0, float x1, float z1, byte kind) => rects.Add(new CityRect { x0 = x0, z0 = z0, x1 = x1, z1 = z1, kind = kind });

    // ---- a bridge straight across the river along one of the north-south avenues: from the island's coast to the
    // south shore's (over the park island if it's in the way); the avenue runs on to the water at both ends
    void RiverBridge(float bx)
    {
        int iN = -1, iS = -1;
        for (int i = 0; i < lines.Count; i++)
        {
            var l = lines[i]; if (l.axis != 1 || Mathf.Abs(l.c - bx) > 0.01f) continue;
            if (l.mass == 1 && (iN < 0 || l.a < lines[iN].a)) iN = i;
            if (l.mass == 2 && (iS < 0 || l.b > lines[iS].b)) iS = i;
        }
        if (iN < 0) return;
        var ln = lines[iN];
        // the island's coast going south, then the south shore's
        float cA = float.NaN, cB = float.NaN;
        for (float z = ln.a; z > -half; z -= 2f) if (DistAt(bx, z) < 0f) { cA = z + 2f; break; }
        if (float.IsNaN(cA)) return;
        for (float z = cA - 8f; z > -half; z -= 2f) { int ms = MassAtPt(bx, z); if (ms == 2 && DistAt(bx, z) > 2f) { cB = z + 2f; break; } }
        if (float.IsNaN(cB)) return;
        // (the shores' last bit of land before the water)
        for (float z = cB; z < cA; z += 2f) if (DistAt(bx, z) < 0f) { cB = z; break; }
        ln.a = Mathf.Min(ln.a, Snap(cA)); lines[iN] = ln;
        if (iS >= 0) { var ls = lines[iS]; ls.b = Mathf.Max(ls.b, Snap(cB)); lines[iS] = ls; }
        else lines.Add(new Line { axis = 1, c = bx, w = ln.w, avenue = ln.avenue, a = Snap(cB - 300f), b = Snap(cB), mass = 2 });
        bridges.Add(new Bridge { axis = 1, c = bx, a = Mathf.Min(cA, cB), b = Mathf.Max(cA, cB), width = ln.w + 2f * (ln.avenue ? AvSide : Side) });
    }

    // ---- short bridges over the canal: where an avenue (and some streets) is cut by it, joined across
    void CanalBridges()
    {
        int count = lines.Count;
        for (int i = 0; i < count; i++)
            for (int j = 0; j < count; j++)
            {
                var a = lines[i]; var b = lines[j];
                if (i == j || a.mass != 1 || b.mass != 1 || a.axis != b.axis || Mathf.Abs(a.c - b.c) > 0.01f) continue;
                if (b.a <= a.b || b.a - a.b > 110f) continue;
                if (!a.avenue && (((int)(a.c * 7.3f)) & 1) == 0) continue;   // (half the streets get one)
                // only across the canal's water
                float mid = (a.b + b.a) * 0.5f;
                float x = a.axis == 0 ? mid : a.c, z = a.axis == 0 ? a.c : mid;
                if (DistAt(x, z) >= 0f || !NearCanal(x, z)) continue;
                float e0 = a.b, e1 = b.a;
                for (float t = a.b; t < b.a; t += 2f) { float px = a.axis == 0 ? t : a.c, pz = a.axis == 0 ? a.c : t; if (DistAt(px, pz) < 0f) { e0 = t; break; } }
                for (float t = b.a; t > a.b; t -= 2f) { float px = a.axis == 0 ? t : a.c, pz = a.axis == 0 ? a.c : t; if (DistAt(px, pz) < 0f) { e1 = t; break; } }
                a.b = Snap(e0); b.a = Snap(e1); lines[i] = a; lines[j] = b;
                bridges.Add(new Bridge { axis = a.axis, c = a.c, a = e0, b = e1, width = a.w + 2f * (a.avenue ? AvSide : Side) });
            }
    }
    bool NearCanal(float wx, float z) { float x = E(wx); return x < canalX1 + 40f && Mathf.Abs(z - canalZ) < 40f || Mathf.Abs(x - canalX1) < 40f && z < canalZ + 40f; }

    // ---- the railway: along the canal's north side, from the west to near the old town, with a station
    void Railway()
    {
        float z = Snap(canalZ + 74f);
        float runA = float.NaN;
        var runs = new List<Vector2>();
        // (in east-ward steps, then each run put back the right way round)
        for (float e = -half; e <= canalX1 - 40f; e += 4f)
        {
            float x = W(e);
            bool ok = MassAtPt(x, z) == 1 && DistAt(x, z) > 30f && MountainR(x, z) > 1.2f;
            if (ok && float.IsNaN(runA)) runA = e;
            if ((!ok || e + 4f > canalX1 - 40f) && !float.IsNaN(runA)) { if (e - runA > 200f) runs.Add(new Vector2(runA, e)); runA = float.NaN; }
        }
        foreach (var r in runs) { Add(0, Mathf.Min(W(r.x), W(r.y)), Mathf.Max(W(r.x), W(r.y)), z - 2.2f, z + 2.2f, CityKind.Ballast, z, 0); railZ = z; railX1 = Mathf.Max(railX1, r.y); }
        if (runs.Count > 0)
        {
            var r = runs[runs.Count - 1]; float mid = Snap(W(Mathf.Max(r.x + 70f, r.y - 200f)));
            Add(0, mid - 60f, mid + 60f, z + 2.4f, z + 6.4f, CityKind.Platform, z, 0);
            Add(0, mid - 60f, mid + 60f, z - 6.4f, z - 2.4f, CityKind.Platform, z, 0);
        }
    }
    public float railZ = float.NaN; float railX1 = -1e9f;

    // ---- blocks: the land between neighbouring roads, filled by neighbourhood
    void Blocks()
    {
        foreach (var o in masses)
        {
            if (!o.city) continue;
            var xs = new SortedSet<float>(); var zs = new SortedSet<float>();
            foreach (var l in lines) { if (l.mass != o.id) continue; if (l.axis == 0) zs.Add(l.c); else xs.Add(l.c); }
            var xl = new List<float>(xs); var zl = new List<float>(zs);
            for (int i = 0; i + 1 < xl.Count; i++)
                for (int k = 0; k + 1 < zl.Count; k++)
                {
                    // the block's inside: between the sidewalks of the roads round it
                    float wx0 = HalfReach(o.id, 1, xl[i], zl[k], zl[k + 1]), wx1 = HalfReach(o.id, 1, xl[i + 1], zl[k], zl[k + 1]);
                    float wz0 = HalfReach(o.id, 0, zl[k], xl[i], xl[i + 1]), wz1 = HalfReach(o.id, 0, zl[k + 1], xl[i], xl[i + 1]);
                    float x0 = xl[i] + wx0, x1 = xl[i + 1] - wx1, z0 = zl[k] + wz0, z1 = zl[k + 1] - wz1;
                    if (x1 - x0 < 16f || z1 - z0 < 16f) continue;
                    // all of it good ground (its corners, edges and middle)
                    bool ok = true;
                    for (int s = 0; s <= 4 && ok; s++) for (int t = 0; t <= 4 && ok; t++)
                        ok = OnCityGround(o.id, Mathf.Lerp(x0, x1, s / 4f), Mathf.Lerp(z0, z1, t / 4f), -6f);
                    if (!ok) continue;
                    if (!float.IsNaN(railZ) && o.id == 1 && Mathf.Min(E(x0), E(x1)) < railX1 && z0 < railZ + 8f && z1 > railZ - 8f) continue;   // (not across the railway)
                    // which of its sides face an avenue (-z, +x, +z, -x)
                    var av = new[] { wz0 > 8f, wx1 > 8f, wz1 > 8f, wx0 > 8f };
                    Fill(o, x0, z0, x1, z1, av);
                }
        }
    }
    // how far from a road's centre line its sidewalk reaches, for the road on that line along this stretch (6: none)
    float HalfReach(int id, int axis, float c, float s0, float s1)
    {
        float mid = (s0 + s1) * 0.5f;
        foreach (var l in lines) if (l.mass == id && l.axis == axis && Mathf.Abs(l.c - c) < 0.01f && l.a <= mid && l.b >= mid) return l.w * 0.5f + (l.avenue ? AvSide : Side);
        return 6f;
    }

    // ---- trees: put where they belong (parks, the mountain's forest, street trees, yards), never on a road or in
    // a building. kind: Plants' (0 broadleaf, 1 pine, 3 bush, 5 birch, 6 oak, 7 autumn colours (big: which), 16 palm,
    // 17 cherry in blossom)
    public struct TreeSpot { public float x, z; public byte kind; public float big; }
    public readonly List<TreeSpot> trees = new List<TreeSpot>();
    void Tree(float x, float z, byte kind, float big = 1f) => trees.Add(new TreeSpot { x = x, z = z, kind = kind, big = big });
    // a city tree: mostly maples in their autumn colours, oaks, birches, plain broadleaves, now and then a blossom
    void CityTree(float x, float z, Quarter q)
    {
        double r = rng.NextDouble();
        if (r < 0.38) Tree(x, z, 7, rng.Next(3));
        else if (r < 0.58) Tree(x, z, 0);
        else if (r < 0.72) Tree(x, z, 6);
        else if (r < 0.86) Tree(x, z, 5);
        else if (r < 0.93 && (q == Quarter.Rich || q == Quarter.Plateau)) Tree(x, z, 17);
        else Tree(x, z, 3);
    }
    // a park's trees: loose groves and clearings
    void ParkTrees(float x0, float z0, float x1, float z1, float spacing, Quarter q)
    {
        for (float z = z0 + spacing * 0.5f; z < z1 - 2f; z += spacing)
            for (float x = x0 + spacing * 0.5f; x < x1 - 2f; x += spacing)
            {
                float grove = Gen.Noise3(x / 40f, 7.7f, z / 40f, seed + 250);
                if (rng.NextDouble() > 0.35 + grove * 0.6) continue;
                float jx = x + R(-0.4f, 0.4f) * spacing, jz = z + R(-0.4f, 0.4f) * spacing;
                if (jx < x0 + 2f || jx > x1 - 2f || jz < z0 + 2f || jz > z1 - 2f) continue;
                CityTree(jx, jz, q);
            }
    }
    // is a spot clear of the buildings made since `from` (by `gap` m)
    bool Clear(float x, float z, int from, float gap)
    {
        for (int i = from; i < buildings.Count; i++) { var b = buildings[i]; if (x > b.x0 - gap && x < b.x1 + gap && z > b.z0 - gap && z < b.z1 + gap) return false; }
        return true;
    }

    // is a point within 12 m of a junction (looked up in 24 m squares, not through all of them)
    Dictionary<long, List<Vector2>> jSquares;
    static long Sq(int i, int k) => ((long)i << 32) ^ (uint)k;
    bool NearJunction(float x, float z)
    {
        if (jSquares == null)
        {
            jSquares = new Dictionary<long, List<Vector2>>();
            foreach (var j in junctions)
            {
                long key = Sq(Mathf.FloorToInt(j.x / 24f), Mathf.FloorToInt(j.y / 24f));
                if (!jSquares.TryGetValue(key, out var l)) jSquares[key] = l = new List<Vector2>();
                l.Add(j);
            }
        }
        int i0 = Mathf.FloorToInt(x / 24f), k0 = Mathf.FloorToInt(z / 24f);
        for (int dk = -1; dk <= 1; dk++) for (int di = -1; di <= 1; di++)
            if (jSquares.TryGetValue(Sq(i0 + di, k0 + dk), out var l))
                foreach (var j in l) if (Mathf.Abs(j.x - x) < 12f && Mathf.Abs(j.y - z) < 12f) return true;
        return false;
    }

    // the trees not in blocks: down every street, over the mountain, the park island and the open land by the water
    void Trees()
    {
        // street trees: thick in the leafy neighbourhoods, sparse downtown and in the poor ones, none by the factories
        foreach (var l in lines)
        {
            float off = l.w * 0.5f + 1.1f;
            for (int sd = -1; sd <= 1; sd += 2)
                for (float a = l.a + 6f; a < l.b - 6f; )
                {
                    float x = l.axis == 0 ? a : l.c + sd * off, z = l.axis == 0 ? l.c + sd * off : a;
                    var q = QuarterAt(x, z);
                    float step = q == Quarter.Plateau || q == Quarter.Rich ? 13f : q == Quarter.Suburb ? 16f : q == Quarter.Downtown || q == Quarter.Core ? 18f : q == Quarter.OldTown || q == Quarter.Poor ? 26f : 0f;
                    if (step <= 0f) { a += 20f; continue; }
                    a += step * R(0.85f, 1.15f);
                    if ((q == Quarter.Poor || q == Quarter.OldTown) && rng.NextDouble() < 0.5) continue;
                    if (DistAt(x, z) < 8f) continue;   // (not out on a bridge)
                    if (NearJunction(x, z)) continue;
                    CityTree(x, z, q);
                }
        }
        // the mountain: a forest all over it (pines near the top), a few clearings
        for (float z = mz - mr * 1.3f; z < mz + mr * 1.3f; z += 9f)
            for (float x = mx - mr * 1.3f; x < mx + mr * 1.3f; x += 9f)
            {
                float jx = x + R(-3.5f, 3.5f), jz = z + R(-3.5f, 3.5f), r = MountainR(jx, jz);
                if (r > 1.06f || MassAtPt(jx, jz) != 1) continue;
                if (Gen.Noise3(jx / 60f, 8.8f, jz / 60f, seed + 251) < -0.45f) continue;   // a clearing
                if (r < 0.3f && rng.NextDouble() < 0.5) Tree(jx, jz, 1, 0f);
                else CityTree(jx, jz, Quarter.Park);
            }
        // the open land that isn't anything else: the park island, the riverbanks past the port
        for (float z = -half + 6f; z < half; z += 9f)
            for (float x = -half + 6f; x < half; x += 9f)
            {
                float jx = x + R(-3.5f, 3.5f), jz = z + R(-3.5f, 3.5f);
                int ms = MassAtPt(jx, jz); if (ms == 0 || MountainR(jx, jz) < 1.1f) continue;
                float d = DistAt(jx, jz); if (d < 8f) continue;
                if (StyleAtPt(jx, jz) == 0 && d < CityGround.BeachW + 6f) continue;   // (not on the beach)
                if (ground.RectAt(jx, jz, out _) >= 0) continue;                       // (not on anything the city made)
                double want = ms == 3 ? 0.5 : 0.2;
                if (rng.NextDouble() < want) CityTree(jx, jz, Quarter.Park);
            }
        // last, a check of every one: none on a road, a crossing or the railway, none in or against a building
        var grid = new Dictionary<long, List<int>>();
        for (int i = 0; i < buildings.Count; i++)
        {
            var b = buildings[i]; if (b.use != Use.Building) continue;
            for (int k = Mathf.FloorToInt(b.z0 / 32f); k <= Mathf.FloorToInt(b.z1 / 32f); k++)
                for (int j = Mathf.FloorToInt(b.x0 / 32f); j <= Mathf.FloorToInt(b.x1 / 32f); j++)
                {
                    long key = Sq(j, k);
                    if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<int>();
                    l.Add(i);
                }
        }
        int removed = 0;
        for (int t = trees.Count - 1; t >= 0; t--)
        {
            var tr = trees[t]; bool bad = false;
            int ri = ground.RectAt(tr.x, tr.z, out _);
            if (ri >= 0) { byte kd = ground.rects[ri].kind; bad = kd == CityKind.Road || kd == CityKind.Crosswalk || kd == CityKind.Ballast || kd == CityKind.Platform; }
            if (!bad && grid.TryGetValue(Sq(Mathf.FloorToInt(tr.x / 32f), Mathf.FloorToInt(tr.z / 32f)), out var near))
                foreach (int i in near) { var b = buildings[i]; if (tr.x > b.x0 - 1.5f && tr.x < b.x1 + 1.5f && tr.z > b.z0 - 1.5f && tr.z < b.z1 + 1.5f) { bad = true; break; } }
            if (bad) { trees[t] = trees[trees.Count - 1]; trees.RemoveAt(trees.Count - 1); removed++; }
        }
    }

    // ---- filling a block by its neighbourhood
    void Fill(Mass o, float x0, float z0, float x1, float z1, bool[] av)
    {
        float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
        var q = QuarterAt(cx, cz); curQ = q;
        double roll = rng.NextDouble();
        bool alongX = x1 - x0 >= z1 - z0;
        float park = q == Quarter.Rich ? 0.1f : q == Quarter.Plateau || q == Quarter.Suburb ? 0.07f : q == Quarter.Industrial || q == Quarter.Port ? 0.01f : 0.04f;
        if (q == Quarter.Park || roll < park) { AddBox(x0, z0, x1, z1, CityKind.Park); ParkTrees(x0, z0, x1, z1, 13f, q); return; }
        float lot = q == Quarter.Core || q == Quarter.Downtown || q == Quarter.Poor ? 0.06f : q == Quarter.Industrial || q == Quarter.Port ? 0.1f : 0.01f;
        if (roll < park + lot) { AddBox(x0, z0, x1, z1, CityKind.Lot); return; }   // a car park, a yard
        int from = buildings.Count;
        switch (q)
        {
            case Quarter.Core: case Quarter.Downtown:
                AddBox(x0, z0, x1, z1, CityKind.Plaza);
                Downtown(x0, z0, x1, z1, alongX, q == Quarter.Core);
                break;
            case Quarter.OldTown:
                AddBox(x0, z0, x1, z1, CityKind.Plaza);
                Rows(District.Midrise, x0, z0, x1, z1, alongX, 9f, 20f, 0f, 3, 6, 3.6f, 4.4f, 14f, 22f, 0f, 0f, 0.02f, false, av, District.Shops, 3, 5, 0f);
                break;
            case Quarter.Plateau:
                // row houses (two or three storeys, a little front yard), shops on the avenues, an alley between the
                // back yards, trees in the yards
                AddBox(x0, z0, x1, z1, CityKind.Park);
                Rows(District.Houses, x0, z0, x1, z1, alongX, 7.4f, 10.4f, 3f, 2, 3, 3.1f, 3.3f, 11f, 14f, 0f, 0f, 0.02f, true, av, District.Shops, 2, 4, 0.55f);
                break;
            case Quarter.Rich:
                // big houses on big lots, deep front gardens, trees all round
                AddBox(x0, z0, x1, z1, CityKind.Park);
                Rows(District.Houses, x0, z0, x1, z1, alongX, 13f, 19f, 9f, 2, 3, 3.3f, 3.6f, 12f, 16f, 8f, 16f, 0.03f, false, av, District.Houses, 2, 3, 0.95f);
                break;
            case Quarter.Poor:
                // walk-ups wall to wall, bare yards, an empty lot here and there, hardly a tree
                AddBox(x0, z0, x1, z1, CityKind.Lot);
                Rows(District.Midrise, x0, z0, x1, z1, alongX, 7f, 12f, 0.5f, 2, 4, 3.0f, 3.4f, 12f, 18f, 0f, 0.6f, 0.12f, true, av, District.Shops, 2, 3, 0.12f);
                break;
            case Quarter.Suburb:
                AddBox(x0, z0, x1, z1, CityKind.Park);
                Rows(District.Houses, x0, z0, x1, z1, alongX, 9f, 12f, 7f, 1, 2, 3.0f, 3.2f, 9f, 12f, 5f, 9f, 0.04f, false, av, District.Shops, 1, 2, 0.6f);
                break;
            default:
            {
                // warehouses and factories (bigger by the port), yards round them
                AddBox(x0, z0, x1, z1, CityKind.Lot);
                int count = rng.Next(1, q == Quarter.Port ? 2 : 4);
                for (int i = 0; i < count; i++)
                {
                    float a0 = alongX ? Mathf.Lerp(x0, x1, (float)i / count) + 3f : x0 + 3f, a1 = alongX ? Mathf.Lerp(x0, x1, (float)(i + 1) / count) - 3f : x1 - 3f;
                    float b0 = alongX ? z0 + 3f : Mathf.Lerp(z0, z1, (float)i / count) + 3f, b1 = alongX ? z1 - 3f : Mathf.Lerp(z0, z1, (float)(i + 1) / count) - 3f;
                    if (q == Quarter.Port && rng.NextDouble() < 0.35) continue;   // (an open yard for containers)
                    float sh = R(0.15f, 0.35f);
                    var b = Make(District.Industry, a0, b0 + (b1 - b0) * sh * 0.5f, a1, b1 - (b1 - b0) * sh * 0.5f, 1, R(7f, 11f), 0f);
                    b.front = FrontOf(b, x0, z0, x1, z1);
                }
                break;
            }
        }
    }
    Quarter curQ;

    // downtown: the block built up all round, lot by lot: towers (most in the core) and older mid-rises between,
    // wall to wall along the street
    void Downtown(float x0, float z0, float x1, float z1, bool alongX, bool core)
    {
        float a0 = alongX ? x0 : z0, a1 = alongX ? x1 : z1, b0 = alongX ? z0 : x0, b1 = alongX ? z1 : x1;
        float depth = b1 - b0;
        float a = a0;
        while (a1 - a > 14f)
        {
            float w = Mathf.Min(R(20f, 46f), a1 - a);
            if (a1 - a - w < 14f) w = a1 - a;
            bool tower = rng.NextDouble() < (core ? 0.6 : 0.28) && w > 22f;
            if (tower)
            {
                // a tower, set back a little behind a plaza, as deep as the block allows
                float ins = R(2f, 6f), d = Mathf.Min(depth - 2f * ins, R(24f, 42f));
                float mb = b0 + (depth - d) * R(0.3f, 0.7f);
                int floors = Mathf.RoundToInt((core ? R(24f, 58f) : R(12f, 30f)));
                var t = Make(District.Towers, alongX ? a + ins : mb, alongX ? mb : a + ins, alongX ? a + w - ins : mb + d, alongX ? mb + d : a + w - ins, floors, 3.3f, 4.6f);
                t.helipad = rng.NextDouble() < 0.3;
                t.front = alongX ? 0 : 3;
            }
            else
            {
                // mid-rises along both street fronts of the lot
                bool two = depth > 44f;
                for (int row = 0; row < (two ? 2 : 1); row++)
                {
                    float d = Mathf.Min(two ? depth * 0.5f - 1f : depth, R(16f, 26f));
                    float f0 = row == 0 ? b0 : b1 - d, f1 = row == 0 ? b0 + d : b1;
                    int floors = core ? rng.Next(6, 16) : rng.Next(4, 12);
                    var m = Make(District.Midrise, alongX ? a : f0, alongX ? f0 : a, alongX ? a + w : f1, alongX ? f1 : a + w, floors, 3.3f, 4.4f);
                    m.front = alongX ? (row == 0 ? 0 : 2) : (row == 0 ? 3 : 1);
                }
            }
            a += w;
        }
    }

    // two rows of buildings back to back along a block, each facing its street. Width, setback and depth ranges;
    // gaps between them (0: wall to wall); now and then an empty lot; an alley down the middle (if the block is deep
    // enough); the rows facing an avenue are `onAvenue` instead (shops, a storey or two taller); yard trees (that
    // likely, one per building where there's room behind or in front)
    void Rows(District dis, float x0, float z0, float x1, float z1, bool alongX, float wMin, float wMax, float setback, int fMin, int fMax, float floorH, float groundH,
        float dMin, float dMax, float gapMin, float gapMax, float empty, bool alley, bool[] av, District onAvenue, int avMin, int avMax, float yardTree)
    {
        int from = buildings.Count;
        float a0 = alongX ? x0 : z0, a1 = alongX ? x1 : z1, b0 = alongX ? z0 : x0, b1 = alongX ? z1 : x1;
        float depth = b1 - b0;
        bool two = depth > 2f * (dMin + setback) + 4f;
        float mid = (b0 + b1) * 0.5f;
        bool lane = alley && two && depth > 2f * (dMax + setback) + 14f;
        if (lane)
        {
            // the alley: a narrow lane of asphalt down the middle, no markings
            float h = 2.2f;
            if (alongX) rects.Add(new CityRect { x0 = x0, x1 = x1, z0 = mid - h, z1 = mid + h, kind = CityKind.Road, axis = 0, c = mid, sub = 2 });
            else rects.Add(new CityRect { x0 = mid - h, x1 = mid + h, z0 = z0, z1 = z1, kind = CityKind.Road, axis = 1, c = mid, sub = 2 });
        }
        for (int row = 0; row < (two ? 2 : 1); row++)
        {
            bool avenue = alongX ? av[row == 0 ? 0 : 2] : av[row == 0 ? 3 : 1];
            var rdis = avenue ? onAvenue : dis;
            float sb = avenue && onAvenue == District.Shops ? 0f : setback;
            float a = a0;
            while (a1 - a > wMin)
            {
                float w = Mathf.Min(R(wMin, wMax), a1 - a);
                if (a1 - a - w < wMin) w = a1 - a;
                float gap = gapMax > 0f ? R(gapMin, gapMax) : 0f;
                if (rng.NextDouble() < empty) { a += w + gap; continue; }   // an empty lot
                float bd = Mathf.Min(R(dMin, dMax), (two ? depth * 0.5f - (lane ? 4f : 1f) : depth) - sb);
                if (bd < 6f) { a += w + gap; continue; }
                float f0 = row == 0 ? b0 + sb : b1 - sb - bd, f1 = f0 + bd;
                float bx0 = alongX ? a : f0, bx1 = alongX ? a + w : f1, bz0 = alongX ? f0 : a, bz1 = alongX ? f1 : a + w;
                int floors = avenue ? rng.Next(avMin, avMax + 1) : rng.Next(fMin, fMax + 1);
                var b = Make(rdis, bx0, bz0, bx1, bz1, floors, floorH, groundH);
                b.front = alongX ? (row == 0 ? 0 : 2) : (row == 0 ? 3 : 1);
                // a tree in the yard behind it (or the front garden), clear of every building
                if (rng.NextDouble() < yardTree)
                {
                    float back = row == 0 ? f1 + 3f + R(0f, 3f) : f0 - 3f - R(0f, 3f);
                    float along = a + w * R(0.3f, 0.7f);
                    float tx = alongX ? along : back, tz = alongX ? back : along;
                    bool inYard = back > b0 + 1f && back < b1 - 1f && (!lane || Mathf.Abs(back - mid) > 4.5f);
                    if (inYard) yard.Add(new Vector2(tx, tz));
                }
                if (sb >= 7f && rng.NextDouble() < yardTree)
                {
                    float front = row == 0 ? b0 + sb * 0.5f : b1 - sb * 0.5f, along = a + w * R(0.2f, 0.8f);
                    float tx = alongX ? along : front, tz = alongX ? front : along;
                    yard.Add(new Vector2(tx, tz));
                }
                a += w + gap;
            }
        }
        // (the yard trees once both rows are up, each clear of all of them)
        foreach (var t in yard) if (Clear(t.x, t.y, from, 2.5f)) CityTree(t.x, t.y, curQ);
        yard.Clear();
    }
    readonly List<Vector2> yard = new List<Vector2>();

    int FrontOf(Building b, float x0, float z0, float x1, float z1)
    {
        float dx0 = b.x0 - x0, dx1 = x1 - b.x1, dz0 = b.z0 - z0, dz1 = z1 - b.z1;
        float m = Mathf.Min(Mathf.Min(dx0, dx1), Mathf.Min(dz0, dz1));
        return m == dz0 ? 0 : m == dx1 ? 1 : m == dz1 ? 2 : 3;
    }

    static readonly Color[] TowerWalls = { new Color(0.82f, 0.84f, 0.86f), new Color(0.86f, 0.78f, 0.62f), new Color(0.84f, 0.62f, 0.62f), new Color(0.62f, 0.68f, 0.78f), new Color(0.45f, 0.48f, 0.52f), new Color(0.9f, 0.9f, 0.88f) };
    static readonly Color[] Glasses = { new Color(0.32f, 0.5f, 0.62f), new Color(0.25f, 0.42f, 0.48f), new Color(0.4f, 0.55f, 0.6f), new Color(0.22f, 0.3f, 0.4f), new Color(0.35f, 0.6f, 0.65f) };
    static readonly Color[] Pastels = { new Color(0.96f, 0.72f, 0.74f), new Color(0.66f, 0.88f, 0.8f), new Color(0.62f, 0.8f, 0.95f), new Color(0.97f, 0.95f, 0.88f), new Color(0.98f, 0.86f, 0.5f), new Color(0.98f, 0.62f, 0.45f), new Color(0.78f, 0.68f, 0.92f), new Color(0.95f, 0.95f, 0.95f) };
    static readonly Color[] Industry = { new Color(0.6f, 0.6f, 0.58f), new Color(0.55f, 0.4f, 0.3f), new Color(0.75f, 0.7f, 0.6f), new Color(0.45f, 0.52f, 0.55f) };

    Building Make(District dis, float x0, float z0, float x1, float z1, int floors, float floorH, float groundH)
    {
        var b = new Building { use = Use.Building, district = dis, floors = Mathf.Max(1, floors), floorH = floorH, groundH = groundH, seed = rng.Next() };
        b.x0 = Mathf.Round(x0 / 0.2f) * 0.2f; b.x1 = Mathf.Round(x1 / 0.2f) * 0.2f; b.z0 = Mathf.Round(z0 / 0.2f) * 0.2f; b.z1 = Mathf.Round(z1 / 0.2f) * 0.2f;
        b.y0 = 0.8f;
        b.height = (dis == District.Industry ? floorH : groundH + (b.floors - 1) * floorH) + 1f;
        b.style = rng.Next(3);
        Color Pick(Color[] p) => p[rng.Next(p.Length)];
        Color Shade(Color c, float a) { float k = R(1f - a, 1f + a); return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k)); }
        switch (dis)
        {
            case District.Towers: b.wall = Shade(Pick(TowerWalls), 0.06f); b.glass = Shade(Pick(Glasses), 0.08f); b.trim = Shade(b.wall * 0.85f, 0.03f); b.roof = new Color(0.5f, 0.52f, 0.55f); break;
            case District.Midrise: b.wall = Shade(Pick(R(0f, 1f) < 0.5f ? TowerWalls : Pastels), 0.07f); b.glass = Shade(Pick(Glasses), 0.08f); b.trim = Shade(new Color(0.9f, 0.9f, 0.9f), 0.04f); b.roof = new Color(0.55f, 0.56f, 0.58f); break;
            case District.Hotel: b.wall = Shade(new Color(0.94f, 0.94f, 0.92f), 0.03f); b.glass = Shade(new Color(0.3f, 0.62f, 0.7f), 0.08f); b.trim = Shade(Pick(Pastels), 0.05f); b.roof = new Color(0.6f, 0.62f, 0.64f); break;
            case District.Shops: b.wall = Shade(Pick(Pastels), 0.06f); b.glass = Shade(Pick(Glasses), 0.1f); b.trim = Shade(Pick(Pastels), 0.06f); b.roof = new Color(0.62f, 0.63f, 0.64f); break;
            case District.Houses: b.wall = Shade(Pick(Pastels), 0.05f); b.glass = Shade(new Color(0.3f, 0.4f, 0.48f), 0.1f); b.trim = new Color(0.95f, 0.95f, 0.93f); b.roof = Shade(new Color(0.62f, 0.36f, 0.28f), 0.1f); break;
            default: b.wall = Shade(Pick(Industry), 0.06f); b.glass = new Color(0.35f, 0.4f, 0.42f); b.trim = Shade(b.wall * 0.8f, 0.03f); b.roof = Shade(new Color(0.5f, 0.52f, 0.54f), 0.05f); break;
        }
        b.quarter = curQ;
        b.index = buildings.Count;
        buildings.Add(b);
        AssignLook(b);
        return b;
    }

    // ---- what each building is for, and its shape and style (its own random numbers, so the layout stays the same)
    static readonly Color HospitalRed = new Color(0.85f, 0.12f, 0.14f), PoliceBlue = new Color(0.12f, 0.24f, 0.55f), FireRed = new Color(0.78f, 0.1f, 0.08f),
        SchoolYellow = new Color(0.95f, 0.75f, 0.15f), BankGold = new Color(0.78f, 0.62f, 0.25f), MarketGreen = new Color(0.15f, 0.6f, 0.3f);
    static readonly Color[] Bricks = { new Color(0.66f, 0.32f, 0.24f), new Color(0.58f, 0.28f, 0.22f), new Color(0.72f, 0.45f, 0.32f), new Color(0.5f, 0.3f, 0.26f) };
    static readonly Color[] Awnings = { new Color(0.85f, 0.2f, 0.2f), new Color(0.15f, 0.45f, 0.75f), new Color(0.2f, 0.6f, 0.35f), new Color(0.95f, 0.6f, 0.15f), new Color(0.55f, 0.25f, 0.6f) };

    void AssignLook(Building b)
    {
        var r = new System.Random(b.seed * 13 + 5);
        float roll = (float)r.NextDouble();
        switch (b.district)
        {
            case District.Towers: b.role = roll < 0.62f ? Role.Office : roll < 0.9f ? Role.Apartments : Role.Hotel; break;
            case District.Midrise when b.quarter == Quarter.Poor:
                b.role = roll < 0.82f ? Role.Apartments : roll < 0.88f ? Role.School : roll < 0.92f ? Role.Police : roll < 0.96f ? Role.FireStation : Role.Office; break;
            case District.Midrise when b.quarter == Quarter.OldTown:
                b.role = roll < 0.35f ? Role.Office : roll < 0.62f ? Role.Apartments : roll < 0.85f ? Role.Hotel : Role.Bank; break;
            case District.Midrise:
                b.role = roll < 0.3f ? Role.Office : roll < 0.58f ? Role.Apartments : roll < 0.66f ? Role.School : roll < 0.73f ? Role.Hospital
                    : roll < 0.8f ? Role.Police : roll < 0.86f ? Role.FireStation : roll < 0.92f ? Role.Bank : Role.Hotel;
                break;
            case District.Hotel: b.role = Role.Hotel; break;
            case District.Shops: b.role = roll < 0.45f ? Role.Shop : roll < 0.72f ? Role.Restaurant : roll < 0.9f ? Role.Supermarket : Role.Bank; break;
            case District.Houses: b.role = Role.House; break;
            default: b.role = roll < 0.65f ? Role.Warehouse : Role.Factory; break;
        }
        Dress(b, r);
    }

    // the shape, style and colours for its role
    void Dress(Building b, System.Random r)
    {
        float Rf() => (float)r.NextDouble();
        Color Pick(Color[] c) => c[r.Next(c.Length)];
        b.formA = r.Next(2); b.formB = 0;
        b.balconies = false; b.pitched = false; b.awning = false; b.crown = Crown.None; b.strip = false;
        // walls 2 to 4 cubes thick (heavier for brick and the solid public buildings), glass half a cube (now and then a whole one)
        b.wallCubes = 2 + (Rf() < 0.45f ? 1 : 0) + (Rf() < 0.15f ? 1 : 0);
        b.glassThick = Rf() < 0.1f ? 1f : 0.5f;
        // how much wall is solid: most buildings have some blank bays, some a lot
        b.blank = Rf() < 0.3f ? 0f : Rf() < 0.7f ? 0.15f + 0.15f * Rf() : 0.35f + 0.2f * Rf();
        b.blankSides = (b.district == District.Shops || b.district == District.Midrise || b.district == District.Houses) && Rf() < 0.7f;
        b.accent = Pick(Awnings);
        switch (b.role)
        {
            case Role.Office:
            {
                var forms = b.district == District.Towers
                    ? new[] { Form.Box, Form.Podium, Form.Stepped, Form.Tapered, Form.Chamfer, Form.Round, Form.Twist, Form.Bundled, Form.Flared, Form.Stacked, Form.Tiered, Form.Stacked, Form.Twist }
                    : new[] { Form.Box, Form.L, Form.Chamfer, Form.T, Form.Stacked };
                b.form = forms[r.Next(forms.Length)];
                b.facade = Rf() < 0.6f ? Facade.Curtain : Rf() < 0.5f ? Facade.Ribbon : Facade.Punched;
                b.formB = b.form == Form.Podium ? 2 + r.Next(3) : b.form == Form.Stepped ? 6 + r.Next(8) : b.form == Form.Twist ? 45 + r.Next(50) : b.form == Form.Stacked ? 5 + r.Next(6) : 0;
                if (b.district == District.Towers)
                {
                    float c = Rf();
                    b.crown = b.form == Form.Tiered || c < 0.18f ? Crown.Spire : c < 0.32f ? Crown.Pinnacle : c < 0.45f || b.form == Form.Bundled ? Crown.Antennas : Crown.None;
                }
                b.strip = Rf() < 0.25f;
                if (b.facade == Facade.Curtain) b.blank *= 0.5f;
                break;
            }
            case Role.Apartments:
            {
                var forms = b.district == District.Towers ? new[] { Form.Box, Form.Wave, Form.Round, Form.Twist, Form.Chamfer, Form.Podium, Form.Wave, Form.Stacked }
                    : new[] { Form.Box, Form.L, Form.T, Form.U, Form.Chamfer, Form.Podium };
                b.form = forms[r.Next(forms.Length)];
                b.facade = Rf() < 0.5f ? Facade.Punched : Rf() < 0.5f ? Facade.Ribbon : Facade.Brick;
                b.balconies = Rf() < 0.75f || b.form == Form.Wave;
                b.formB = b.form == Form.Podium ? 1 + r.Next(2) : b.form == Form.Twist ? 30 + r.Next(40) : b.form == Form.Stacked ? 4 + r.Next(5) : 0;
                if (b.form == Form.Wave || b.form == Form.Round) b.facade = Facade.Ribbon;
                if (b.facade == Facade.Brick) b.wall = Pick(Bricks);
                break;
            }
            case Role.Hotel:
                b.form = b.district == District.Towers ? new[] { Form.Flared, Form.Round, Form.Box, Form.Tiered }[r.Next(4)] : new[] { Form.Box, Form.U, Form.L, Form.T, Form.Courtyard }[r.Next(5)];
                if (b.district == District.Towers && Rf() < 0.5f) b.crown = Rf() < 0.5f ? Crown.Pinnacle : Crown.Spire;
                b.facade = Rf() < 0.6f ? Facade.Punched : Facade.Ribbon;
                b.balconies = Rf() < 0.8f;
                break;
            case Role.Hospital:
                b.form = new[] { Form.T, Form.U, Form.Courtyard, Form.L, Form.Box }[r.Next(5)];
                b.facade = Facade.Ribbon;
                b.wall = new Color(0.93f, 0.94f, 0.95f); b.trim = new Color(0.72f, 0.78f, 0.82f); b.glass = new Color(0.35f, 0.6f, 0.7f);
                b.accent = HospitalRed; b.helipad = Rf() < 0.6f;
                break;
            case Role.Police:
                b.form = new[] { Form.Box, Form.L, Form.T }[r.Next(3)];
                b.facade = Facade.Punched; b.wallCubes = 3;
                b.wall = new Color(0.78f, 0.78f, 0.76f); b.trim = PoliceBlue; b.accent = PoliceBlue;
                break;
            case Role.FireStation:
                b.form = Form.Box; b.facade = Facade.Brick; b.wallCubes = 3;
                b.wall = Pick(Bricks); b.trim = new Color(0.92f, 0.9f, 0.85f); b.accent = FireRed;
                break;
            case Role.School:
                b.form = new[] { Form.L, Form.U, Form.T, Form.Box }[r.Next(4)];
                b.facade = Facade.Brick;
                b.wall = Pick(Bricks); b.trim = new Color(0.92f, 0.9f, 0.85f); b.accent = SchoolYellow;
                break;
            case Role.Bank:
                b.form = Form.Box; b.facade = Facade.Punched; b.wallCubes = 4; b.blank = Mathf.Max(b.blank, 0.25f);
                b.wall = new Color(0.86f, 0.83f, 0.76f); b.trim = new Color(0.95f, 0.93f, 0.88f); b.accent = BankGold;
                break;
            case Role.Shop: case Role.Supermarket: case Role.Restaurant:
                b.form = b.role == Role.Supermarket ? Form.Box : Rf() < 0.75f ? Form.Box : Form.Chamfer;
                b.facade = Rf() < 0.5f ? Facade.Punched : Rf() < 0.5f ? Facade.Brick : Facade.Ribbon;
                if (b.facade == Facade.Brick) b.wall = Pick(Bricks);
                b.awning = true; b.balconies = Rf() < 0.4f;
                if (b.role == Role.Supermarket) b.accent = MarketGreen;
                break;
            case Role.House:
                b.form = Rf() < 0.6f ? Form.Box : Form.L;
                b.facade = Rf() < 0.7f ? Facade.Punched : Facade.Brick;
                if (b.facade == Facade.Brick) b.wall = Pick(Bricks);
                b.pitched = true; b.balconies = b.floors >= 2 && Rf() < 0.4f;
                break;
            default:
                b.form = Form.Box; b.facade = Facade.Ribbon;
                break;
        }
        // some kinds of building are never tall: fewer storeys (only its own height changes, nothing round it)
        int cap = b.role == Role.FireStation ? 3 : b.role == Role.School ? 4 : b.role == Role.Bank ? 5 : b.role == Role.Police ? 6 : b.role == Role.Hospital ? 12 : 99;
        if (b.floors > cap)
        {
            b.floors = cap;
            b.height = (b.district == District.Industry ? b.floorH : b.groundH + (b.floors - 1) * b.floorH) + 1f;
        }
        Neighbourhood(b, r);
        // its own look on top: a shape, height, colours and plants rolled from its seed (CityLooks)
        CityLooks.Dress(b, r);
    }

    // how its neighbourhood builds: row houses of brick and greystone with balconies on the plateau, stone and
    // brick mansions in the rich streets, sooty brick walk-ups in the poor ones, stone and brick in the old town
    static readonly Color[] Greystone = { new Color(0.62f, 0.6f, 0.56f), new Color(0.74f, 0.72f, 0.68f), new Color(0.78f, 0.72f, 0.6f), new Color(0.56f, 0.55f, 0.53f) };
    static readonly Color[] DarkBricks = { new Color(0.48f, 0.26f, 0.2f), new Color(0.42f, 0.24f, 0.2f), new Color(0.55f, 0.32f, 0.24f), new Color(0.38f, 0.26f, 0.22f) };
    void Neighbourhood(Building b, System.Random r)
    {
        float Rf() => (float)r.NextDouble();
        Color Pick(Color[] c) => c[r.Next(c.Length)];
        if (b.role == Role.Hospital || b.role == Role.Police || b.role == Role.FireStation || b.role == Role.School || b.role == Role.Bank) return;
        switch (b.quarter)
        {
            case Quarter.Plateau:
                if (b.role == Role.House) { b.pitched = false; b.balconies = Rf() < 0.85f; }
                if (Rf() < 0.65f) { b.facade = Facade.Brick; b.wall = Pick(Bricks); } else { b.facade = Facade.Punched; b.wall = Pick(Greystone); }
                break;
            case Quarter.Rich:
                if (b.role == Role.House) { b.pitched = Rf() < 0.7f; b.balconies = Rf() < 0.3f; }
                if (Rf() < 0.5f) { b.facade = Facade.Brick; b.wall = Pick(Bricks); } else { b.facade = Facade.Punched; b.wall = Pick(Greystone); }
                b.wallCubes = 3;
                break;
            case Quarter.Poor:
                b.form = Form.Box;
                if (Rf() < 0.75f) { b.facade = Facade.Brick; b.wall = Pick(DarkBricks); } else { b.facade = Facade.Punched; var g = Pick(Greystone); b.wall = new Color(g.r * 0.85f, g.g * 0.85f, g.b * 0.85f); }
                b.balconies = Rf() < 0.35f; b.blank = Mathf.Max(b.blank, 0.2f);
                if (b.role == Role.House) b.pitched = false;
                break;
            case Quarter.OldTown:
                b.form = Rf() < 0.8f ? Form.Box : Form.L;
                if (Rf() < 0.5f) { b.facade = Facade.Brick; b.wall = Pick(Bricks); } else { b.facade = Facade.Punched; b.wall = Pick(Greystone); }
                b.wallCubes = 3; b.balconies = false;
                break;
            case Quarter.Core: case Quarter.Downtown:
                if (b.district == District.Midrise && Rf() < 0.35f) { b.facade = Facade.Punched; b.wall = Pick(Greystone); }
                break;
        }
    }

    // every city has at least one hospital, police station, fire station and school: the biggest mid-rises get them
    void EnsureServices()
    {
        Role[] need = { Role.Hospital, Role.Police, Role.FireStation, Role.School };
        foreach (var role in need)
        {
            bool have = false;
            foreach (var b in buildings) if (b.use == Use.Building && b.role == role) { have = true; break; }
            if (have) continue;
            Building best = null; float area = 0f;
            foreach (var b in buildings)
            {
                if (b.use != Use.Building || b.district != District.Midrise) continue;
                if (b.role != Role.Office && b.role != Role.Apartments) continue;
                float a = (b.x1 - b.x0) * (b.z1 - b.z0);
                if (a > area) { area = a; best = b; }
            }
            if (best == null) continue;
            best.role = role;
            Dress(best, new System.Random(best.seed * 13 + 6));
        }
    }

    // ---- into NativeArrays for the jobs, the rectangles sorted into 32 m buckets
    void Upload()
    {
        EnsureServices();
        // the bridges' pieces (one between each pair of pillars), as things for CityBuildings to put up
        foreach (var br in bridges)
        {
            float len = br.b - br.a;
            int pieces = Mathf.Max(1, Mathf.RoundToInt(len / 36f));
            float step = len / pieces;
            for (int i = 0; i < pieces; i++)
            {
                float a = br.a + i * step, b = a + step;
                var p = new Building { use = Use.Bridge, axis = br.axis, deckA = a, deckB = b, width = br.width, seed = rng.Next(), index = buildings.Count };
                float wh = br.width * 0.5f + 0.4f;
                if (br.axis == 0) { p.x0 = a; p.x1 = b; p.z0 = br.c - wh; p.z1 = br.c + wh; }
                else { p.x0 = br.c - wh; p.x1 = br.c + wh; p.z0 = a; p.z1 = b; }
                p.y0 = CityGround.Sea - 9f;
                // the deck's height along it: up from the road at each end to 9 m over the water
                p.endA = br.a; p.endB = br.b;   // (the whole bridge's ends, for the ramps)
                p.pillar = i > 0 || pieces == 1;
                p.wall = new Color(0.72f, 0.72f, 0.7f); p.trim = new Color(0.62f, 0.62f, 0.6f); p.roof = new Color(0.22f, 0.22f, 0.24f); p.glass = new Color(0.95f, 0.95f, 0.9f);
                buildings.Add(p);
            }
        }
        ground.on = true;
        ground.n = n; ground.half = half; ground.cell = Cell; ground.seed = seed;
        ground.mx = mx; ground.mz = mz; ground.mr = mr; ground.mh = mh;
        ground.dist = new NativeArray<float>(dist, Allocator.Persistent);
        ground.style = new NativeArray<byte>(style, Allocator.Persistent);
        ground.mass = new NativeArray<byte>(mass, Allocator.Persistent);
        ground.belt = new NativeArray<float>(belt, Allocator.Persistent);
        ground.rects = new NativeArray<CityRect>(rects.ToArray(), Allocator.Persistent);
        int nb = Mathf.CeilToInt(size / BCell); ground.nb = nb; ground.bcell = BCell;
        var lists = new List<int>[nb * nb];
        for (int r = 0; r < rects.Count; r++)
        {
            var q = rects[r];
            int bx0 = Mathf.Clamp(Mathf.FloorToInt((q.x0 + half) / BCell), 0, nb - 1), bx1 = Mathf.Clamp(Mathf.FloorToInt((q.x1 + half) / BCell), 0, nb - 1);
            int bz0 = Mathf.Clamp(Mathf.FloorToInt((q.z0 + half) / BCell), 0, nb - 1), bz1 = Mathf.Clamp(Mathf.FloorToInt((q.z1 + half) / BCell), 0, nb - 1);
            for (int bz = bz0; bz <= bz1; bz++) for (int bx = bx0; bx <= bx1; bx++) (lists[bx + nb * bz] ??= new List<int>()).Add(r);
        }
        var start = new int[nb * nb + 1]; var items = new List<int>();
        for (int b = 0; b < nb * nb; b++) { start[b] = items.Count; if (lists[b] != null) items.AddRange(lists[b]); }
        start[nb * nb] = items.Count;
        ground.bucketStart = new NativeArray<int>(start, Allocator.Persistent);
        ground.bucketItems = new NativeArray<int>(items.Count > 0 ? items.ToArray() : new int[1], Allocator.Persistent);
    }

    // a bridge's deck height at a point along it (a: where along the bridge's axis)
    // (the top of the deck: level with the road at each end, up to 9 m higher out over the water)
    // (a long bridge over the river stands high, up to 20 m; a short one over the canal is a low hump)
    public static float DeckAt(Building p, float a)
    {
        float len = p.endB - p.endA;
        float top = Mathf.Clamp(len * 0.022f, 1.2f, 20f), ramp = Mathf.Clamp(top * 12f, 6f, len * 0.4f);
        float ends = Mathf.Min(a - p.endA, p.endB - a);
        float t = Mathf.Clamp01(ends / ramp);
        return 0.6f + t * t * (3f - 2f * t) * top;
    }
}
