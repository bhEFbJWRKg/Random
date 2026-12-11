// CITY LOOKS: every building's shape, colours and plants, rolled from its own seed (and the city's seed is new every
// play, so the city is new every time). A building's look is a recipe of many independent choices, so there are
// millions of combinations:
//
// SHAPE (towers and many mid-rises; the old forms stay in the mix too)
//  - the base, seen from above: square, rounded square or squircle, circle or oval, diamond, triangle, pentagon,
//    hexagon, octagon (rounded or sharp), a star of 4 to 8 points, a flower of 3 to 8 petals, a gear, a cross, a
//    lens, a blob, twin towers joined by a bridge, a square with its corners bitten out, or stacked blocks each set
//    in or out from the one under it (like Jenga), each with its own proportions and turn
//  - how tall: from a bit lower than the plan to nearly twice as tall
//  - the profile up its height: straight, tapering, flaring out, bulging in the middle, an hourglass, setbacks, a
//    wave in and out, a narrow base under a wider top, a spindle, a ziggurat
//  - twist: none, or up to three quarters of a turn, smoothly or in steps every few storeys
//  - lean: straight up, leaning one way, or an S
//  - each storey's edge waving in and out round the building (the floors seem to ripple)
//  - a spiral garden: a terrace winding round and up the building, planted (one turn or several)
//
// COLOUR
//  - a palette of 30 colours along a path or a set: one colour family, neighbouring hues, sunset (yellow to pink),
//    complementary pairs, triads, the rainbow, pastel candy, earth tones, ocean, citrus, neon, neutrals with one
//    loud colour, forest, berry, desert, ice; each pastel, bright, deep or muted
//  - how it's laid on: one colour, a gradient up the building, bands of storeys, random coloured panels (blocks of
//    bays by storeys), vertical stripes, each side its own colour, a checkerboard, a two-tone base and top, a
//    rainbow round the building, a mosaic, diagonal bands, a gradient along the front
//  - on the walls, on the floor edges only (white walls, coloured slab edges), or both
//  - coloured slab rings sticking out at every floor (or every other), straight or waving
//  - the glass: blue, teal, green, gold, bronze, rose, violet, smoke or silver
//
// NATURE
//  - ivy and vines climbing the walls from the ground, patchy, on some sides or all
//  - window boxes of plants and flowers under the windows
//  - terrace gardens wherever the building steps in (lawn, bushes, small trees)
//  - roof gardens: lawn, bushes along the parapet, trees
//  - leaves in five greens and flowers in the building's own colours (pink, yellow, white, purple, red, orange)
//
// The public buildings (hospital, police, fire station, school, bank) keep their colours, so you can tell them
// apart, but get the plants too.
using UnityEngine;

public class CityLook
{
    // shape
    public bool custom, calm;
    public int baseKind, sides, profile, twistStep, leanKind, wobbleN, blockH, lensAxis;
    public float pExp, depth, rot0, pa, pb, twist, leanX, leanZ, wobble, bite, armW;
    public bool round;            // measured in the lot's shorter half both ways (keeps its shape when turned)
    public bool spiral; public float spiralTurns, spiralWidth; public int spiralDepth;
    // colour
    public bool paint;            // false: the role's own colours (a public building)
    public Color[] ramp = new Color[30];
    public int scheme, a, bIdx, k, stripeW, mode;   // mode: 0 walls, 1 floor edges only, 2 both
    public int lip, lipEvery; public bool lipWave; public float lipWaves;
    // nature
    public float vines; public int vineFaces; public bool windowBoxes, terraceGarden, roofGarden;
    public float flowers;
    public Color[] leaves = new Color[10];
}

public static class CityLooks
{
    public const byte Lawn = 28, Bed = 29, Paint0 = 30, LeafGreen0 = 200, Flower0 = 205;   // (70 to 199: CityConstruction)
    const int Schemes = 13;

    static float H01(int a, int b, int c, int s)
    {
        unchecked
        {
            uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663) ^ (uint)(c * 83492791) ^ (uint)(s * 2654435761u);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }

    // ------------------------------------------------------------------ rolling the recipe
    public static void Dress(CityMap.Building b, System.Random r)
    {
        float Rf() => (float)r.NextDouble();
        float R(float lo, float hi) => lo + (hi - lo) * Rf();
        var L = new CityLook();
        b.look = L;
        bool service = b.role == CityMap.Role.Hospital || b.role == CityMap.Role.Police || b.role == CityMap.Role.FireStation || b.role == CityMap.Role.School || b.role == CityMap.Role.Bank;
        bool industry = b.district == CityMap.District.Industry;

        var q = b.quarter;
        bool core = q == CityMap.Quarter.Core, down = core || q == CityMap.Quarter.Downtown;
        // how tall: downtown's towers vary more (the core's tallest)
        if (!service && !industry && b.use == CityMap.Use.Building && b.district == CityMap.District.Towers)
        {
            int f = Mathf.Clamp(Mathf.RoundToInt(b.floors * (core ? R(0.9f, 1.35f) : R(0.85f, 1.15f))), 1, 80);
            if (f != b.floors) { b.floors = f; b.height = b.groundH + (b.floors - 1) * b.floorH + 1f; }
        }

        // ---- shape
        bool shapeable = !service && !industry && (b.role == CityMap.Role.Office || b.role == CityMap.Role.Apartments || b.role == CityMap.Role.Hotel);
        // (a real city: most towers are boxes; a few downtown stand out)
        float chance = b.district == CityMap.District.Towers ? (core ? 0.35f : 0.2f) : 0f;
        if (shapeable && b.floors >= 3 && Rf() < chance)
        {
            L.custom = true; b.form = CityMap.Form.Custom;
            L.baseKind = r.Next(14);
            L.pExp = new[] { 1f, 1.5f, 2f, 2f, 2.6f, 3.5f, 5f, 8f }[r.Next(8)];
            L.sides = 3 + r.Next(6);                          // 3 to 8
            L.depth = R(0.12f, 0.34f);
            L.rot0 = R(0f, 360f) * Mathf.Deg2Rad;
            if (L.baseKind == 0 && Rf() < 0.5f) L.rot0 = 0f;  // (square to the street, often)
            L.bite = R(0.18f, 0.34f); L.armW = R(0.42f, 0.62f); L.lensAxis = r.Next(2);
            L.blockH = 2 + r.Next(5);
            L.round = L.baseKind != 0 && L.baseKind != 8 && L.baseKind != 9 || Rf() < 0.4f;
            L.profile = r.Next(10);
            L.pa = R(0.55f, 0.82f); L.pb = R(0.2f, 1f);
            float tw = Rf();
            L.twist = tw < 0.7f ? 0f : tw < 0.9f ? R(20f, 60f) : R(60f, 150f);
            if (Rf() < 0.5f) L.twist = -L.twist;
            L.twistStep = Rf() < 0.6f ? 0 : 2 + r.Next(5);
            L.leanKind = Rf() < 0.7f ? 0 : 1 + r.Next(2);
            float la = R(0f, Mathf.PI * 2f), lm = R(0.06f, 0.14f);
            L.leanX = Mathf.Cos(la) * lm; L.leanZ = Mathf.Sin(la) * lm;
            L.wobble = Rf() < 0.35f ? R(0.03f, 0.08f) : 0f; L.wobbleN = 2 + r.Next(5);
            L.spiral = b.floors >= 6 && Rf() < 0.3f;
            L.spiralTurns = R(0.8f, 3.5f); L.spiralWidth = R(0.5f, 1.2f); L.spiralDepth = 4 + r.Next(5);
        }

        // ---- colour: not every building is painted. How likely by neighbourhood: the plateau's row houses and the
        // suburbs often, downtown and the old town hardly (glass, stone, brick), the poor streets now and then
        float colourful = core || down ? 0.12f : q == CityMap.Quarter.OldTown ? 0.05f : q == CityMap.Quarter.Plateau ? 0.4f : q == CityMap.Quarter.Rich ? 0.08f
            : q == CityMap.Quarter.Poor ? 0.12f : q == CityMap.Quarter.Suburb ? 0.35f : q == CityMap.Quarter.Port ? 0.25f : 0.06f;
        L.paint = !service && Rf() < colourful;
        MakeRamp(L, r);
        L.scheme = r.Next(Schemes);
        L.a = r.Next(30); L.bIdx = (L.a + 8 + r.Next(14)) % 30; L.k = 1 + r.Next(5); L.stripeW = 4 + r.Next(14);
        float md = Rf(); L.mode = md < 0.55f ? 0 : md < 0.8f ? 1 : 2;
        if (b.facade == CityMap.Facade.Curtain && L.mode == 0 && Rf() < 0.6f) L.mode = 2;   // (a glass tower shows colour on its floor bands)
        L.lip = Rf() < 0.3f ? 1 + r.Next(2) : 0; L.lipEvery = Rf() < 0.7f ? 1 : 2; L.lipWave = Rf() < 0.5f; L.lipWaves = 2 + r.Next(6);
        // houses and shops in a row: mostly one bright colour each with white trim, like a painted street
        bool row = b.role == CityMap.Role.House || b.role == CityMap.Role.Shop || b.role == CityMap.Role.Restaurant;
        if (row && Rf() < 0.7f) { L.scheme = 0; L.mode = 0; }
        // brick stays brick, mostly: only its trim and floor edges painted
        if (b.facade == CityMap.Facade.Brick && Rf() < 0.7f) L.mode = 1;
        if (L.paint)
        {
            // the building's own colours from it: the stand-in seen from afar, and what isn't painted cube by cube
            if (L.mode != 1) b.wall = L.ramp[L.a];
            else if (b.facade != CityMap.Facade.Brick) b.wall = Neutral(r);
            b.trim = L.mode == 0 ? (row ? new Color(0.95f, 0.95f, 0.93f) : Shade(b.wall, 0.82f)) : L.ramp[L.bIdx];
            b.glass = Glass(r, L);
        }

        // ---- nature
        bool leafy = q == CityMap.Quarter.Rich || q == CityMap.Quarter.Plateau || q == CityMap.Quarter.OldTown;
        L.vines = Rf() < (leafy ? 0.45f : 0.12f) ? R(0.25f, 1f) : 0f;
        L.vineFaces = Rf() < 0.3f ? 15 : 1 << r.Next(4) | (Rf() < 0.5f ? 1 << r.Next(4) : 0);
        L.windowBoxes = (b.facade == CityMap.Facade.Punched || b.facade == CityMap.Facade.Brick) && Rf() < (leafy ? 0.35f : 0.08f);
        L.terraceGarden = Rf() < 0.85f;
        L.roofGarden = !b.pitched && !b.helipad && b.role != CityMap.Role.Factory && b.role != CityMap.Role.Warehouse && Rf() < (down ? 0.3f : leafy ? 0.12f : 0.05f);
        L.flowers = Rf() < 0.6f ? R(0.05f, 0.35f) : 0f;
        for (int i = 0; i < 5; i++)
        {
            Color.RGBToHSV(new Color(0.25f, 0.5f, 0.2f), out float h, out _, out _);
            L.leaves[i] = Color.HSVToRGB(Mathf.Repeat(h + R(-0.05f, 0.06f), 1f), R(0.45f, 0.75f), R(0.32f, 0.6f));
        }
        Color[] blooms = { new Color(0.96f, 0.45f, 0.65f), new Color(0.98f, 0.85f, 0.25f), new Color(0.97f, 0.97f, 0.95f), new Color(0.62f, 0.4f, 0.85f), new Color(0.9f, 0.2f, 0.25f), new Color(0.98f, 0.6f, 0.2f), new Color(0.85f, 0.55f, 0.9f) };
        for (int i = 5; i < 10; i++) L.leaves[i] = Rf() < 0.4f && L.paint ? Color.Lerp(L.ramp[r.Next(30)], Color.white, 0.2f) : blooms[r.Next(blooms.Length)];
    }

    static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);
    static Color Neutral(System.Random r)
    {
        Color[] n = { new Color(0.95f, 0.95f, 0.93f), new Color(0.92f, 0.9f, 0.85f), new Color(0.85f, 0.86f, 0.88f), new Color(0.3f, 0.31f, 0.34f), new Color(0.97f, 0.94f, 0.88f) };
        return n[r.Next(n.Length)];
    }
    static Color Glass(System.Random r, CityLook L)
    {
        Color[] g = { new Color(0.32f, 0.5f, 0.62f), new Color(0.25f, 0.55f, 0.55f), new Color(0.3f, 0.55f, 0.38f), new Color(0.7f, 0.58f, 0.3f),
            new Color(0.5f, 0.38f, 0.28f), new Color(0.7f, 0.45f, 0.52f), new Color(0.45f, 0.38f, 0.65f), new Color(0.22f, 0.24f, 0.28f), new Color(0.62f, 0.66f, 0.7f) };
        if (r.NextDouble() < 0.3) { var c = Color.Lerp(L.ramp[r.Next(30)], new Color(0.3f, 0.4f, 0.5f), 0.5f); return c; }
        return g[r.Next(g.Length)];
    }

    // the 30 colours: along a path of hues, or a set repeated, at one of four strengths
    static void MakeRamp(CityLook L, System.Random r)
    {
        float Rf() => (float)r.NextDouble();
        float R(float lo, float hi) => lo + (hi - lo) * Rf();
        int harmony = r.Next(16), strength = r.Next(4);
        float s0, s1, v0, v1;
        switch (strength)
        {
            case 0: s0 = 0.22f; s1 = 0.42f; v0 = 0.88f; v1 = 1f; break;    // pastel
            case 1: s0 = 0.65f; s1 = 0.95f; v0 = 0.85f; v1 = 1f; break;    // bright
            case 2: s0 = 0.55f; s1 = 0.85f; v0 = 0.42f; v1 = 0.7f; break;  // deep
            default: s0 = 0.18f; s1 = 0.38f; v0 = 0.55f; v1 = 0.82f; break; // muted
        }
        float h0 = Rf();
        float[] set = null; float span = 0f;
        switch (harmony)
        {
            case 0: span = 0.02f; break;                                            // one colour family
            case 1: span = R(0.08f, 0.16f); break;                                  // neighbouring hues
            case 2: h0 = 0.15f; span = -0.22f; break;                               // sunset: yellow, orange, red, pink
            case 3: set = new[] { h0, h0 + 0.5f }; break;                           // complementary
            case 4: set = new[] { h0, h0 + 0.333f, h0 + 0.667f }; break;            // triad
            case 5: span = R(0.7f, 1f); break;                                      // rainbow
            case 6: set = new[] { 0.93f, 0.45f, 0.75f, 0.13f, 0.55f }; s0 = 0.25f; s1 = 0.42f; v0 = 0.92f; v1 = 1f; break;   // candy
            case 7: set = new[] { 0.05f, 0.09f, 0.12f, 0.2f }; s0 = Mathf.Min(s0, 0.6f); break;                              // earth: terracotta, ochre, sand, olive
            case 8: h0 = 0.45f; span = 0.17f; break;                                // ocean: teal to deep blue
            case 9: h0 = 0.25f; span = -0.17f; break;                               // citrus: lime, yellow, orange
            case 10: span = R(0.3f, 0.6f); s0 = 0.85f; s1 = 1f; v0 = 0.9f; v1 = 1f; break;   // neon
            case 11: set = new[] { -1f, -1f, -1f, h0 }; break;                       // neutrals and one loud colour
            case 12: h0 = 0.28f; span = 0.12f; break;                               // forest
            case 13: h0 = 0.83f; span = 0.15f; break;                               // berry
            case 14: h0 = 0.07f; span = 0.06f; s0 = Mathf.Min(s0, 0.5f); break;     // desert
            default: h0 = 0.52f; span = 0.1f; s0 = Mathf.Min(s0, 0.35f); v0 = Mathf.Max(v0, 0.8f); break;   // ice
        }
        for (int i = 0; i < 30; i++)
        {
            float t = i / 29f;
            float h, s = Mathf.Lerp(s0, s1, 0.5f + 0.5f * Mathf.Sin(i * 1.7f)), v = Mathf.Lerp(v0, v1, 0.5f + 0.5f * Mathf.Cos(i * 2.3f));
            if (set != null)
            {
                float sh = set[i % set.Length];
                if (sh < 0f) { float g = Mathf.Lerp(0.82f, 0.97f, (i % 7) / 6f); L.ramp[i] = new Color(g, g, g * 0.98f); continue; }
                h = sh + (i / set.Length) * 0.004f;
            }
            else h = h0 + span * t;
            L.ramp[i] = Color.HSVToRGB(Mathf.Repeat(h, 1f), Mathf.Clamp01(s), Mathf.Clamp01(v));
        }
    }

    // ------------------------------------------------------------------ the shape: is (du, dw) in storey s of n?
    // du, dw: from the middle of the lot (cubes); hu, hw: the lot's half size inside its margin
    public static bool Inside(CityMap.Building b, float du, float dw, float hu, float hw, int s, int n)
    {
        var L = b.look;
        float t = n > 1 ? s / (float)(n - 1) : 0f;
        float hmin = Mathf.Min(hu, hw);
        float Hx = L.round ? hmin : hu, Hz = L.round ? hmin : hw;
        // the profile
        float pa = L.calm ? Mathf.Max(L.pa, 0.82f) : L.pa, k;
        switch (L.profile)
        {
            case 1: k = Mathf.Lerp(1f, pa, t); break;                                         // tapering
            case 2: k = Mathf.Lerp(pa, 1f, t * t); break;                                     // flaring out
            case 3: k = pa + (1f - pa) * Mathf.Sin(Mathf.PI * t); break;                      // bulging
            case 4: k = 1f - (1f - pa) * Mathf.Sin(Mathf.PI * t); break;                      // hourglass
            case 5: { int steps = 2 + Mathf.RoundToInt(L.pb * 4f); k = 1f - (1f - pa) * Mathf.Floor(t * steps) / steps; break; }   // setbacks
            case 6: k = 1f - (1f - pa) * (0.5f + 0.5f * Mathf.Sin(t * Mathf.PI * 2f * (1f + L.pb * 2f) + L.rot0)); break;   // waving in and out
            case 7: k = t < 0.25f + L.pb * 0.35f ? pa : 1f; break;                            // a narrow base under a wider top
            case 8: k = t < 0.6f ? 1f : Mathf.Lerp(1f, pa, Mathf.Sqrt((t - 0.6f) / 0.4f)); break;   // a spindle
            case 9: { int steps = 6; k = 1f - (1f - pa * 0.8f) * Mathf.Floor(t * steps) / steps; break; }   // a ziggurat
            default: k = 1f; break;
        }
        // leaning
        float lean = L.calm ? 0f : L.leanKind == 1 ? t : L.leanKind == 2 ? Mathf.Sin(Mathf.PI * t) : 0f;
        float lx = L.leanX * lean, lz = L.leanZ * lean;
        k *= 1f - Mathf.Max(Mathf.Abs(L.leanX), Mathf.Abs(L.leanZ)) * (L.leanKind != 0 && !L.calm ? 1f : 0f);
        float x = du / Hx - lx, z = dw / Hz - lz;
        // turning
        float turn = L.calm ? 0f : L.twistStep > 0 ? Mathf.Floor(s / (float)L.twistStep) * L.twistStep / Mathf.Max(1f, n - 1f) : t;
        float ang = L.rot0 + turn * L.twist * Mathf.Deg2Rad;
        float c = Mathf.Cos(ang), sn = Mathf.Sin(ang);
        float rx = (x * c + z * sn) / k, rz = (-x * sn + z * c) / k;
        float F = BaseF(L, rx, rz, s);
        if (L.wobble > 0f && !L.calm) F *= 1f + L.wobble * Mathf.Sin(L.wobbleN * Mathf.Atan2(rz, rx) + s * 0.6f);
        if (F > 1f) return false;
        // the spiral garden: a terrace cut into the edge, winding round as it rises
        if (L.spiral && s > 0 && !L.calm)
        {
            float depthN = L.spiralDepth / Mathf.Max(4f, hmin * k);
            if (F > 1f - depthN)
            {
                float a0 = Mathf.Atan2(dw, du);
                float want = t * L.spiralTurns * Mathf.PI * 2f + L.rot0;
                float d = Mathf.Abs(Mathf.DeltaAngle(a0 * Mathf.Rad2Deg, want * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                if (d < L.spiralWidth) return false;
            }
        }
        return true;
    }

    // how far out a point is against the base shape's edge (1 on it)
    static float BaseF(CityLook L, float x, float z, int s)
    {
        float ax = Mathf.Abs(x), az = Mathf.Abs(z), r = Mathf.Sqrt(x * x + z * z), th = Mathf.Atan2(z, x);
        switch (L.baseKind)
        {
            case 0: return Mathf.Pow(Mathf.Pow(ax, L.pExp) + Mathf.Pow(az, L.pExp), 1f / L.pExp);                     // superellipse: diamond to squircle to square
            case 1: case 2: { float sec = Mathf.PI * 2f / L.sides, a = Mathf.Repeat(th, sec) - sec * 0.5f; return r * Mathf.Cos(a) / Mathf.Cos(Mathf.PI / L.sides); }   // polygon
            case 3: { int N = Mathf.Max(4, L.sides); return r / (1f - L.depth * (0.5f + 0.5f * Mathf.Cos(N * th))); }   // star
            case 4: return r / (0.76f + 0.24f * Mathf.Abs(Mathf.Cos(L.sides * th * 0.5f)));                            // flower
            case 5: return r / (Mathf.Cos(Mathf.Max(6, L.sides * 2) * th) > 0.2f ? 1f : 0.86f);                         // gear
            case 6: return Mathf.Min(Mathf.Max(ax / L.armW, az), Mathf.Max(ax, az / L.armW));                         // cross
            case 7: { float px = L.lensAxis == 0 ? x : z, pz = L.lensAxis == 0 ? z : x; float a = Mathf.Sqrt((px - 0.6f) * (px - 0.6f) + pz * pz) / 1.6f, b2 = Mathf.Sqrt((px + 0.6f) * (px + 0.6f) + pz * pz) / 1.6f; return Mathf.Max(Mathf.Max(a, b2), Mathf.Max(ax, az)); }   // lens
            case 8: return r / (0.84f + 0.08f * Mathf.Sin(2f * th + L.rot0 * 3f) + 0.06f * Mathf.Sin(3f * th + L.pb * 9f) + 0.02f * Mathf.Sin(5f * th));   // blob
            case 9:   // twin towers with a bridge between
            {
                float a = Mathf.Sqrt((x - 0.48f) * (x - 0.48f) + z * z) / 0.52f, b2 = Mathf.Sqrt((x + 0.48f) * (x + 0.48f) + z * z) / 0.52f;
                float bridge = Mathf.Max(ax, az / 0.3f);
                return Mathf.Min(Mathf.Min(a, b2), bridge);
            }
            case 10:  // a square with its corners bitten out
                if (ax > 1f - L.bite && az > 1f - L.bite) return 2f;
                return Mathf.Max(ax, az);
            case 11:  // stacked blocks, each set in or out from the one under it
            {
                int blk = s / Mathf.Max(1, L.blockH);
                float i0 = H01(blk, 1, 7, (int)(L.pb * 9999)) * 0.38f, i1 = H01(blk, 2, 7, (int)(L.pb * 9999)) * 0.38f;
                float j0 = H01(blk, 3, 7, (int)(L.pb * 9999)) * 0.38f, j1 = H01(blk, 4, 7, (int)(L.pb * 9999)) * 0.38f;
                return x >= -1f + i0 && x <= 1f - i1 && z >= -1f + j0 && z <= 1f - j1 ? 0f : 2f;
            }
            case 12: return Mathf.Max(ax * 0.75f + az * 0.25f, Mathf.Max(ax, az) * 0.9f) / 0.9f;   // an elongated octagon
            default: return Mathf.Pow(Mathf.Pow(ax, 4f) + Mathf.Pow(az, 2.2f), 1f / 3f);               // a soft pebble
        }
    }

    // ------------------------------------------------------------------ colour, cube by cube
    // which of the 30 colours a wall cube gets: storey s of n, along its face a, facing nm (0..3), at angle th round
    // the middle, y up from its storey's floor
    public static int Idx(CityLook L, int s, int n, int a, int nm, float th, int y, int seed, bool trim)
    {
        int A = trim && L.mode == 2 ? (L.a + 15) % 30 : L.a, B = trim && L.mode == 2 ? (L.bIdx + 15) % 30 : L.bIdx;
        float t = n > 1 ? s / (float)(n - 1) : 0f;
        switch (L.scheme)
        {
            case 0: return A;                                                                    // one colour
            case 1: return Mathf.Clamp(Mathf.RoundToInt(t * 29f), 0, 29);                        // a gradient up it
            case 2: return (s / L.k) % 2 == 0 ? A : B;                                           // bands of storeys
            case 3: return (int)(H01(a / L.stripeW, s / L.k, nm, seed) * 29.99f);                // random coloured panels
            case 4: return (a / L.stripeW) % 3 == 0 ? A : (a / L.stripeW) % 3 == 1 ? B : (A + B) / 2;   // vertical stripes
            case 5: return (A + nm * 7) % 30;                                                    // each side its own colour
            case 6: return ((a / L.stripeW) + (s / L.k)) % 2 == 0 ? A : B;                       // a checkerboard
            case 7: return t < 0.3f ? B : A;                                                     // a two-tone base and top
            case 8: return Mathf.Clamp((int)((th / (Mathf.PI * 2f) + 0.5f) * 29.99f), 0, 29);    // a rainbow round it
            case 9: return (int)(H01(a, s * 31 + y, nm, seed) * 2.99f) * 10 + (A % 10);         // a mosaic
            case 10: return (((a + s * 3 * L.k) / L.stripeW) % 2 == 0) ? A : B;                  // diagonal bands
            case 11: return Mathf.Clamp((a * 29) / Mathf.Max(1, L.stripeW * 12), 0, 29);         // a gradient along it
            default: return (int)(H01(s / L.k, nm, 3, seed) * 29.99f);                           // each band of storeys its own colour
        }
    }

    // what it looks like far off (the stand-in): storey s of n, side f
    public static Color FarWall(CityMap.Building b, int s, int n, int f)
    {
        var L = b.look;
        if (L == null || !L.paint || L.mode == 1) return b.wall;
        return L.ramp[Idx(L, s, n, (s * 5 + f * 11) * 3, f, f * 1.57f - 3.1f, 0, b.seed, false)];
    }

    // the building's walls (and floor edges) painted in its scheme, after its shell is made
    public static void Paint(byte[] cells, CityInteriors.Plan p)
    {
        var b = p.b; var L = b.look;
        if (L == null || !L.paint) return;
        int U = p.U, D = p.D, n = p.n;
        float cu = (U - 1) * 0.5f, cw = (D - 1) * 0.5f;
        bool walls = L.mode != 1, trims = L.mode != 0;
        for (int s = 0; s < n; s++)
        {
            int y0 = p.Slab(s), y1 = s == n - 1 ? Mathf.Min(p.ny - 1, p.roof + 5) : p.Top(s) - 1;
            var mk = p.mask[s]; var dist = p.dist[s]; var nrm = p.norm[s];
            for (int w = 0; w < D; w++)
                for (int u = 0; u < U; u++)
                {
                    int i = w * U + u;
                    if (mk[i] && dist[i] > 1) continue;   // (inside: its own walls stay plaster and wall)
                    int nm = mk[i] ? nrm[i] : 0;
                    int a = mk[i] ? (nm < 2 ? u : w) : u + w;
                    float th = Mathf.Atan2(w - cw, u - cu);
                    for (int y = y0; y <= y1; y++)
                    {
                        byte v = p.GetRaw(u, y, w);
                        if (v == CityInteriors.Wall && walls) p.SetRaw(u, y, w, (byte)(Paint0 + Idx(L, s, n, a, nm, th, y - y0, b.seed, false)));
                        else if (v == CityInteriors.Trim && trims) p.SetRaw(u, y, w, (byte)(Paint0 + Idx(L, s, n, a, nm, th, y - y0, b.seed, true)));
                    }
                }
        }
        if (L.lip > 0) Lips(p);
    }

    // coloured slab rings sticking out round each floor
    static void Lips(CityInteriors.Plan p)
    {
        var b = p.b; var L = b.look;
        int U = p.U, D = p.D, n = p.n;
        float cu = (U - 1) * 0.5f, cw = (D - 1) * 0.5f;
        var near1 = new bool[U * D];
        for (int s = 1; s < n; s++)
        {
            if (s % L.lipEvery != 0) continue;
            var mk = p.mask[s]; var under = p.mask[s - 1];
            int sb = p.Slab(s);
            System.Array.Clear(near1, 0, near1.Length);
            for (int w = 0; w < D; w++) for (int u = 0; u < U; u++)
            {
                int i = w * U + u; if (mk[i] || under[i]) continue;
                near1[i] = Near(mk, under, U, D, u, w, 1);
            }
            for (int w = 0; w < D; w++) for (int u = 0; u < U; u++)
            {
                int i = w * U + u; if (mk[i] || under[i]) continue;
                float th = Mathf.Atan2(w - cw, u - cu);
                int want = L.lipWave ? (Mathf.Sin(th * L.lipWaves + s * 0.7f) > -0.2f ? 2 : 1) : L.lip;
                bool on = near1[i] || want >= 2 && Near(near1, null, U, D, u, w, 1);
                if (!on) continue;
                byte c = (byte)(Paint0 + Idx(L, s, n, u + w, 0, th, 0, b.seed, true));
                for (int y = sb; y <= sb + 1; y++) if (p.GetRaw(u, y, w) == 0) p.SetRaw(u, y, w, c);
            }
        }
    }
    static bool Near(bool[] a, bool[] b, int U, int D, int u, int w, int r)
    {
        for (int dw = -r; dw <= r; dw++) for (int du = -r; du <= r; du++)
        {
            int x = u + du, z = w + dw;
            if (x < 0 || z < 0 || x >= U || z >= D) continue;
            int j = z * U + x;
            if (a[j] || (b != null && b[j])) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ the plants
    static readonly int[] OU = { 0, 0, -1, 1 }, OW = { -1, 1, 0, 0 };
    static byte Leafy(CityLook L, int a, int b, int c, int seed)
    {
        float h = H01(a, b, c, seed);
        if (h < L.flowers) return (byte)(Flower0 + (int)(H01(c, a, b, seed + 1) * 4.99f));
        return (byte)(LeafGreen0 + (int)(H01(b, c, a, seed + 2) * 4.99f));
    }
    static int StoreyAt(CityInteriors.Plan p, int y) { int s = 0; while (s + 1 < p.n && p.Slab(s + 1) <= y) s++; return s; }
    static bool FreeAir(CityInteriors.Plan p, int u, int y, int w)
    {
        if (!p.InGrid(u, y, w) || p.GetRaw(u, y, w) != 0) return false;
        int s = StoreyAt(p, y);
        return !(y < p.roof + 2 && p.mask[s][w * p.U + u]);   // (not inside the building)
    }

    public static void Nature(byte[] cells, CityInteriors.Plan p)
    {
        var b = p.b; var L = b.look;
        if (L == null) return;
        p.cells = cells; p.cur = null;
        int U = p.U, D = p.D, n = p.n, seed = b.seed;
        // ivy climbing from the ground: patchy, on the sides it's on
        if (L.vines > 0f)
        {
            int ground = p.FloorY(0), topY = p.roof + 1;
            for (int s = 0; s < n; s++)
            {
                var mk = p.mask[s]; var dist = p.dist[s]; var nrm = p.norm[s];
                int y0 = s == 0 ? ground : p.Slab(s), y1 = p.Top(s) - 1;
                for (int i = 0; i < U * D; i++)
                {
                    if (!mk[i] || dist[i] != 1) continue;
                    int u = i % U, w = i / U, nm = nrm[i];
                    if ((L.vineFaces & (1 << nm)) == 0) continue;
                    int a = nm < 2 ? u : w;
                    if (nm == 0 && Mathf.Abs(u - p.doorU) < 8) continue;   // (not over the door)
                    float patch = H01(a / 5, nm, 11, seed);
                    if (patch > 0.35f + 0.5f * L.vines) continue;
                    int reach = ground + Mathf.RoundToInt((topY - ground) * L.vines * (0.25f + 0.75f * H01(a / 3, nm, 13, seed)) * (0.7f + 0.3f * Mathf.Sin(a * 0.37f)));
                    int ou = u + OU[nm], ow = w + OW[nm];
                    for (int y = y0; y <= Mathf.Min(y1, reach); y++)
                        if (FreeAir(p, ou, y, ow) && H01(a, y, nm, seed + 5) < 0.86f) p.SetRaw(ou, y, ow, Leafy(L, a, y, nm, seed));
                }
            }
        }
        // window boxes under the windows
        if (L.windowBoxes)
            for (int s = 1; s < n; s++)
            {
                var mk = p.mask[s]; var dist = p.dist[s]; var nrm = p.norm[s];
                int f = p.FloorY(s);
                for (int i = 0; i < U * D; i++)
                {
                    if (!mk[i] || dist[i] != 1 || p.corner[s][i]) continue;
                    int u = i % U, w = i / U, nm = nrm[i];
                    if (p.GetRaw(u, f + 5, w) != 0 || p.GetRaw(u, f + 3, w) == 0) continue;   // (a window over a sill)
                    int ou = u + OU[nm], ow = w + OW[nm];
                    if (FreeAir(p, ou, f + 3, ow)) p.SetRaw(ou, f + 3, ow, CityInteriors.Wood);
                    float fl = L.flowers; L.flowers = Mathf.Max(fl, 0.45f);
                    if (FreeAir(p, ou, f + 4, ow)) p.SetRaw(ou, f + 4, ow, Leafy(L, u + w, f, s, seed));
                    L.flowers = fl;
                }
            }
        // terrace gardens wherever it steps in
        if (L.terraceGarden)
            for (int s = 1; s < n; s++)
            {
                var mk = p.mask[s]; var under = p.mask[s - 1]; var ud = p.dist[s - 1];
                int f = p.FloorY(s);
                for (int i = 0; i < U * D; i++)
                {
                    if (!under[i] || mk[i] || ud[i] <= 1) continue;
                    int u = i % U, w = i / U;
                    Garden(p, L, u, f + 1, w, s * 977, false);
                }
            }
        // the roof garden
        if (L.roofGarden)
        {
            int last = n - 1, ry = p.roof + 2;
            var inner = p.inner[last]; var dist = p.dist[last];
            for (int i = 0; i < U * D; i++)
            {
                if (!p.mask[last][i] || dist[i] <= 1) continue;
                int u = i % U, w = i / U;
                if (p.GetRaw(u, ry - 1, w) != CityInteriors.RoofV) continue;
                Garden(p, L, u, ry, w, 4211, true);
            }
        }
    }

    // one spot of garden at (u, y, w): lawn, now and then a bush, now and then a small tree
    static void Garden(CityInteriors.Plan p, CityLook L, int u, int y, int w, int salt, bool roof)
    {
        if (!FreeAir(p, u, y, w)) return;
        int seed = p.b.seed + salt;
        p.SetRaw(u, y, w, Lawn);
        float h = H01(u, w, y, seed);
        if (h < (roof ? 0.008f : 0.012f))
        {
            // a small tree: a trunk and a round crown
            int th = 4 + (int)(H01(w, u, 3, seed) * 6f), cr = 2 + (int)(H01(u, 7, w, seed) * 3f);
            for (int k = 1; k <= th; k++) if (FreeAir(p, u, y + k, w)) p.SetRaw(u, y + k, w, CityInteriors.Wood); else return;
            int cy = y + th + 1;
            for (int dy = -cr; dy <= cr; dy++) for (int dw = -cr; dw <= cr; dw++) for (int du = -cr; du <= cr; du++)
            {
                if (du * du + dy * dy * 1.4f + dw * dw > cr * cr + 0.5f) continue;
                int x = u + du, yy = cy + dy, z = w + dw;
                if (FreeAir(p, x, yy, z) && H01(x, yy, z, seed + 9) < 0.88f) p.SetRaw(x, yy, z, Leafy(L, x, yy, z, seed));
            }
        }
        else if (h < 0.2f)
        {
            int bh = 1 + (int)(H01(w, 5, u, seed) * 2.5f);
            for (int k = 1; k <= bh; k++) if (FreeAir(p, u, y + k, w)) p.SetRaw(u, y + k, w, Leafy(L, u, y + k, w, seed));
        }
    }

    // how much room on the roof the plants need (cubes over the roof)
    public static int RoofRoom(CityMap.Building b) => b.look != null && b.look.roofGarden ? 18 : 0;

    // the palette's added colours: lawn, bed, the 30 paints, the leaves and flowers
    public static void Colours(CityMap.Building b, Color[] c)
    {
        var L = b.look;
        c[Lawn - 1] = new Color(0.34f, 0.56f, 0.24f);
        c[Bed - 1] = new Color(0.36f, 0.26f, 0.18f);
        for (int i = 0; i < 30; i++) c[Paint0 - 1 + i] = L != null ? L.ramp[i] : b.wall;
        for (int i = 0; i < 10; i++) c[LeafGreen0 - 1 + i] = L != null ? L.leaves[i] : new Color(0.25f, 0.5f, 0.2f);
    }
}
