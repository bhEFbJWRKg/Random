// MATTER: what every cube is made of, with real numbers. A cube used to be only a colour; now each one is a material
// with a density (how heavy), a strength (how hard it is to break) and how far a rifle bullet gets into it. The game
// uses them for: how much an explosion or a hit breaks (stronger materials lose less), how heavy broken-off pieces
// are, whether a bullet goes through, and what flies off (sparks off metal and stone, dust off earth and masonry).
// The look of each material (brick, asphalt, wood grain, metal...) is drawn by Matter.hlsl from the same ids.
//
// The numbers (sources in "Materials.txt" in the project):
//  density      kg/m3: dry bulk density for soils, the solid for everything else
//  strength     MPa: unconfined compressive strength (what a cube of it takes before it crushes). Soils: their
//               unconfined strength (sand and gravel have almost none: they only hold together when squeezed)
//  rifleStop    m: thickness that stops a 5.56 mm rifle round (the game's bullet at its default energy, 1.5)
//  sparks, dust 0 to 1: how much flies off when it's hit or scraped
//
// What a blast breaks: each cube within the blast's reach is broken if it's within reach x DigK of the middle, and
// DigK = (5 MPa / strength) ^ (1/6). (Physically, in the strength regime, a crater's volume goes as energy/strength,
// so its radius goes as strength^(-1/3); the game uses half that exponent so concrete buildings still break: the
// order and the ratios between materials are real, squashed. Sand 3.0 (the most), mud and gravel 2.8, snow and
// topsoil 2.5, turf 2.35, soil 2.0, clay 1.8, asphalt and plaster 1.09, wood 0.89, brick 0.79, concrete 0.74,
// granite 0.57, steel 0.48.)
// The ground (VoxelTerrain) measures against soil instead: soil digs as it always did, turf a bit more, asphalt
// about half as far, rock a third.
using UnityEngine;

public static class Matter
{
    public enum M : byte
    {
        None, Turf, Topsoil, Soil, Clay, Mud, Sand, Gravel, Snow, Salt, Sandstone, Granite, Slate, Limestone, Quartz,
        Asphalt, Concrete, Pavers, Brick, Gypsum, Wood, Steel, Aluminium, Glass, Ceramic, Fabric, Plastic, Leaves,
        PlantFlesh, Fill,
        // construction (CityConstruction): what buildings are really put together from
        Cmu, GroutedCmu, ReinforcedConcrete, Stucco, Batt, MineralWool, Foam, Plywood, ClayTile, ConcreteTile, Shingle,
        Membrane, CeilingTile, SheetMetal, CompositeSlab, Framing,
        Count
    }

    public struct Props
    {
        public string name;
        public float density, strength, rifleStop, sparks, dust;
        public Color dustColour;
    }

    // (wood: 40 MPa along the grain but about 5 across it; 10 is what a beam takes in a blast, between the two)
    public static readonly Props[] All = new Props[(int)M.Count];
    static Matter()
    {
        Color earth = new Color(0.55f, 0.45f, 0.33f), grey = new Color(0.72f, 0.72f, 0.7f), sandC = new Color(0.86f, 0.78f, 0.6f);
        S(M.None,      "air",                   0f,    0f,      100f,   0f,   0f,   Color.clear);
        S(M.Turf,      "grass on topsoil",      1300f, 0.03f,   0.4f,   0f,   0.8f, earth);
        S(M.Topsoil,   "topsoil (organic)",     1100f, 0.02f,   0.45f,  0f,   0.9f, earth * 0.85f);
        S(M.Soil,      "soil (packed subsoil)", 1700f, 0.08f,   0.35f,  0f,   1f,   earth);
        S(M.Clay,      "clay",                  1900f, 0.15f,   0.3f,   0f,   0.7f, new Color(0.66f, 0.47f, 0.32f));
        S(M.Mud,       "mud (wet clay)",        1600f, 0.01f,   0.5f,   0f,   0.1f, earth * 0.7f);
        S(M.Sand,      "sand",                  1600f, 0.005f,  0.3f,   0f,   1f,   sandC);
        S(M.Gravel,    "gravel",                1800f, 0.01f,   0.3f,   0.15f,0.6f, grey);
        S(M.Snow,      "snow (packed)",         400f,  0.02f,   1.5f,   0f,   1f,   new Color(0.95f, 0.96f, 1f));
        S(M.Salt,      "salt crust",            2100f, 2f,      0.1f,   0f,   0.8f, new Color(0.95f, 0.95f, 0.93f));
        S(M.Sandstone, "sandstone",             2300f, 50f,     0.04f,  0.4f, 0.7f, new Color(0.85f, 0.68f, 0.5f));
        S(M.Granite,   "granite",               2700f, 150f,    0.03f,  0.6f, 0.5f, grey);
        S(M.Slate,     "slate",                 2800f, 120f,    0.03f,  0.6f, 0.4f, new Color(0.4f, 0.4f, 0.43f));
        S(M.Limestone, "limestone",             2600f, 60f,     0.04f,  0.4f, 0.7f, new Color(0.85f, 0.82f, 0.75f));
        S(M.Quartz,    "quartz crystal",        2650f, 1100f,   0.03f,  0.6f, 0.2f, new Color(0.85f, 0.8f, 0.95f));
        S(M.Asphalt,   "asphalt",               2350f, 3f,      0.08f,  0.15f,0.4f, new Color(0.35f, 0.35f, 0.36f));
        S(M.Concrete,  "concrete",              2400f, 30f,     0.05f,  0.3f, 0.8f, grey);
        S(M.Pavers,    "concrete pavers",       2300f, 50f,     0.05f,  0.3f, 0.6f, grey);
        S(M.Brick,     "brick",                 1900f, 20f,     0.07f,  0.2f, 0.9f, new Color(0.72f, 0.42f, 0.32f));
        S(M.Gypsum,    "gypsum plaster / board",800f,  3f,      0.25f,  0f,   1f,   new Color(0.95f, 0.95f, 0.93f));
        S(M.Wood,      "wood (pine)",           500f,  10f,     0.5f,   0f,   0.5f, new Color(0.72f, 0.58f, 0.4f));
        S(M.Steel,     "steel",                 7850f, 400f,    0.0064f,1f,   0f,   Color.clear);
        S(M.Aluminium, "aluminium",             2700f, 270f,    0.02f,  0.3f, 0f,   Color.clear);
        S(M.Glass,     "glass",                 2500f, 1000f,   0.5f,   0f,   0f,   Color.clear);
        S(M.Ceramic,   "ceramic tile",          2300f, 250f,    0.03f,  0.4f, 0.3f, new Color(0.9f, 0.9f, 0.88f));
        S(M.Fabric,    "fabric and padding",    300f,  0.1f,    1f,     0f,   0.3f, new Color(0.85f, 0.85f, 0.85f));
        S(M.Plastic,   "plastic",               1050f, 50f,     0.3f,   0f,   0.1f, Color.clear);
        S(M.Leaves,    "leaves",                400f,  0.05f,   50f,    0f,   0.2f, new Color(0.3f, 0.45f, 0.2f));
        S(M.PlantFlesh,"plant flesh",           900f,  0.1f,    1f,     0f,   0.1f, new Color(0.4f, 0.55f, 0.3f));
        S(M.Fill,      "compacted fill",        1900f, 0.2f,    0.3f,   0.1f, 0.9f, earth);
        // construction. Walls are counted as the wall they make, not the solid: a hollow 8 in block wall is about
        // 55 lb/ft2 (1300 kg/m3 over its 7-5/8 in) and its strength over the whole face about half the 13.1 MPa
        // (ASTM C90) of the block's net concrete; grouted cells with rebar are near solid concrete
        S(M.Cmu,               "hollow concrete block wall",     1300f, 7f,     0.12f,  0.3f, 0.9f, grey);
        S(M.GroutedCmu,        "grouted block with rebar",       2150f, 15f,    0.05f,  0.35f,0.8f, grey);
        S(M.ReinforcedConcrete,"reinforced concrete",            2450f, 35f,    0.045f, 0.4f, 0.7f, grey);
        S(M.Stucco,            "cement stucco",                  1850f, 10f,    0.07f,  0.2f, 0.9f, new Color(0.9f, 0.88f, 0.82f));
        S(M.Batt,              "fibreglass batt insulation",     12f,   0.001f, 20f,    0f,   0.5f, new Color(0.95f, 0.75f, 0.7f));
        S(M.MineralWool,       "mineral wool",                   64f,   0.01f,  10f,    0f,   0.5f, new Color(0.75f, 0.72f, 0.6f));
        S(M.Foam,              "foam board (polyiso)",           32f,   0.14f,  8f,     0f,   0.3f, new Color(0.93f, 0.88f, 0.7f));
        S(M.Plywood,           "plywood / OSB",                  550f,  15f,    0.45f,  0f,   0.4f, new Color(0.8f, 0.68f, 0.48f));
        S(M.ClayTile,          "clay roof tile",                 1900f, 30f,    0.07f,  0.3f, 0.6f, new Color(0.75f, 0.4f, 0.28f));
        S(M.ConcreteTile,      "concrete roof tile",             2100f, 25f,    0.06f,  0.3f, 0.8f, grey);
        S(M.Shingle,           "asphalt shingles",               1100f, 2f,     0.4f,   0f,   0.3f, new Color(0.3f, 0.3f, 0.3f));
        S(M.Membrane,          "roof membrane (TPO)",            950f,  10f,    0.6f,   0f,   0.05f,new Color(0.9f, 0.9f, 0.88f));
        S(M.CeilingTile,       "mineral fibre ceiling tile",     300f,  0.4f,   2f,     0f,   1f,   new Color(0.95f, 0.95f, 0.93f));
        S(M.SheetMetal,        "sheet metal (duct, door)",       250f,  50f,    1.5f,   1f,   0f,   Color.clear);
        S(M.CompositeSlab,     "concrete on steel deck",         2050f, 30f,    0.05f,  0.5f, 0.7f, grey);
        S(M.Framing,           "wood framing (studs, trusses)",  550f,  10f,    0.5f,   0f,   0.5f, new Color(0.8f, 0.7f, 0.5f));
        for (int i = 0; i < All.Length; i++) digK[i] = DigKOf((M)i);
    }

    static void S(M m, string n, float rho, float mpa, float stop, float sparks, float dust, Color dc) =>
        All[(int)m] = new Props { name = n, density = rho, strength = mpa, rifleStop = stop, sparks = sparks, dust = dust, dustColour = dc };

    // how far a blast or a hit reaches into it, against 5 MPa (see the top)
    static readonly float[] digK = new float[(int)M.Count];
    static float DigKOf(M m)
    {
        if (m == M.Glass) return 1.6f;     // (strong when squeezed, but brittle: a pane goes at once, VoxelWorld.Shatter)
        if (m == M.Leaves) return 3f;
        if (m == M.None) return 1f;
        return Mathf.Clamp(Mathf.Pow(5f / Mathf.Max(All[(int)m].strength, 1e-4f), 1f / 6f), 0.3f, 3f);
    }
    public static float DigK(M m) => digK[(int)m];
    // the ground's: against soil (soil 1)
    public static float GroundK(M m) => digK[(int)m] / digK[(int)M.Soil];
    // a bullet (energy 1.5: a 5.56 mm rifle round) through one cube of it: how much of its energy that takes
    public static float BulletCost(M m, float cube) => 1.5f * cube / Mathf.Max(All[(int)m].rifleStop, 1e-4f);

    // what a collider is made of at a point on it (into: the way into its surface)
    public static M At(Collider c, Vector3 point, Vector3 into)
    {
        if (c == null) return M.None;
        Vector3 p = point + into.normalized * 0.05f;
        var vh = c.GetComponent<VoxelHit>();
        if (vh != null && vh.world != null) { var m = vh.world.MatterAtWorld(p); return m != M.None ? m : vh.world.MatterAtWorld(point); }
        if (VoxelTerrain.Owns(c) && VoxelTerrain.Main != null) { byte g = VoxelTerrain.Main.MaterialAt(p); return g != 0 ? Ground[g] : M.Soil; }
        if (c.GetComponentInParent<VoxelFloor>() != null) return Guess(VoxelFloor.Main != null ? VoxelFloor.Main.Colour : Color.grey);
        if (HumanBody.PartOf(c) != null) return M.None;   // (another body: skin, no sparks)
        return M.Concrete;                                // (anything else solid: a stand-in for a building, a wall)
    }
    // how much metal scraping along it throws sparks, against concrete (1): steel and hard rock the most, asphalt and
    // gravel a little (their stones), soil, grass, sand, snow, wood, plaster, fabric and skin none
    public static float SparkFactor(M m) => Mathf.Clamp(All[(int)m].sparks / 0.3f, 0f, 2f);

    // what flies off a hit: dust (its total over the broken cubes) and sparks (theirs), round a point
    public static void Burst(Vector3 at, Vector3 n, Color dustCol, float dust, float sparks, float size)
    {
        if (dust > 0.05f) Dust.Puff(at, n, dustCol, Mathf.Sqrt(dust) * Mathf.Clamp(size / 0.15f, 0.6f, 1.5f));
        if (sparks > 0.05f) Sparks.Scrape(at, n, Random.onUnitSphere * 2f, Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(sparks) * 5f), 1, 40));
    }
    public static float Density(M m) => All[(int)m].density;
    public static Props Of(M m) => All[(int)m];

    // a 256-entry table (cube value to material) of DigK, for the ground's worker jobs
    public static float[] DigTable(M[] map)
    {
        var t = new float[256];
        for (int i = 0; i < 256; i++) t[i] = DigK(map[i]);
        return t;
    }

    // ---------------------------------------------------------------- what each kind of cube is
    // the open world's and the city's ground (Gen.Material's numbers, CityMat's)
    public static readonly M[] Ground = MakeGround();
    static M[] MakeGround()
    {
        var g = new M[256];
        for (int i = 1; i < 256; i++) g[i] = M.Soil;
        g[1] = M.Turf; g[2] = M.Soil; g[3] = M.Granite; g[4] = M.Granite; g[5] = M.Snow; g[6] = M.Sand; g[7] = M.Turf;
        g[8] = M.Mud; g[9] = M.Soil; g[10] = M.Sandstone; g[11] = M.Sandstone; g[12] = M.Sandstone; g[13] = M.Sand;
        g[14] = M.Sandstone; g[15] = M.Turf; g[16] = M.Topsoil; g[17] = M.Turf; g[18] = M.Turf; g[19] = M.Clay;
        g[20] = M.Sand; g[21] = M.Salt; g[22] = M.Slate; g[23] = M.Topsoil; g[24] = M.Quartz; g[25] = M.Limestone;
        g[26] = M.Turf; g[27] = M.Gravel;
        g[30] = M.Asphalt; g[31] = M.Asphalt; g[32] = M.Asphalt; g[33] = M.Concrete; g[34] = M.Concrete; g[35] = M.Turf;
        g[36] = M.Turf; g[37] = M.Pavers; g[38] = M.Pavers; g[39] = M.Concrete; g[40] = M.Gravel; g[41] = M.Steel;
        g[42] = M.Concrete; g[43] = M.Sand; g[44] = M.Concrete; g[45] = M.Fill;
        return g;
    }

    // the city's buildings (CityInteriors' palette numbers); the outer wall by its facade
    public static M[] Building(bool brick)
    {
        var b = new M[256];
        for (int i = 1; i < 256; i++) b[i] = M.Concrete;
        b[1] = brick ? M.Brick : M.Concrete; b[2] = M.Concrete; b[3] = M.Glass; b[4] = M.Concrete; b[5] = M.Concrete;
        b[6] = M.Aluminium; b[7] = M.Steel; b[8] = M.Steel; b[9] = M.Concrete; b[10] = M.Gypsum; b[11] = M.Wood;
        b[12] = M.Fabric; b[13] = M.Fabric; b[14] = M.Steel; b[15] = M.Aluminium; b[16] = M.Soil; b[17] = M.Concrete;
        b[18] = M.Plastic; b[19] = M.Plastic; b[20] = M.Plastic; b[21] = M.Aluminium; b[22] = M.Plastic; b[23] = M.Concrete;
        b[24] = M.Wood; b[25] = M.Steel; b[26] = M.Ceramic; b[27] = M.Fabric;
        b[28] = M.Turf; b[29] = M.Soil;                 // (a roof's or terrace's lawn and beds; 30 to 59: painted walls, concrete)
        for (int i = CityInteriors.LeafFrom; i < 256; i++) b[i] = M.Leaves;
        return b;
    }

    public static readonly M[] AllConcrete = Fill(M.Concrete);
    static M[] Fill(M m) { var a = new M[256]; for (int i = 1; i < 256; i++) a[i] = m; return a; }
    public static readonly M[] BrickBuilding = Building(true), ConcreteBuilding = Building(false);
    public static bool IsPlant(string name) => name == "Tree" || name == "Pine" || name == "Bush" || name == "Cactus" || name == "Log" || name == "Mushrooms" || name == "Rock";

    // trees, pines, logs (bark 1-2, leaves 3-5, snow 6), bushes, cacti, mushrooms, rocks: by the plant's name
    static readonly System.Collections.Generic.Dictionary<(string, byte), M[]> plants = new System.Collections.Generic.Dictionary<(string, byte), M[]>();
    public static M[] Plant(string name, byte leafFrom)
    {
        if (plants.TryGetValue((name, leafFrom), out var have)) return have;
        var p = new M[256];
        M body = name == "Rock" ? M.Granite : name == "Cactus" || name == "Mushrooms" ? M.PlantFlesh : name == "Bush" ? M.Leaves : M.Wood;
        for (int i = 1; i < 256; i++) p[i] = body;
        if (body == M.Wood) { for (int i = 3; i < 6; i++) p[i] = M.Leaves; p[6] = M.Snow; }
        if (leafFrom > 0) for (int i = leafFrom; i < 256; i++) p[i] = name == "Rock" ? M.Granite : M.Leaves;
        plants[(name, leafFrom)] = p;
        return p;
    }

    // anything else (the arena's walls, blueprints): by each colour, as well as a colour can say it
    public static M[] ByColour(Color[] palette, Color single)
    {
        var p = new M[256];
        for (int i = 1; i < 256; i++) p[i] = Guess(palette != null && i - 1 < palette.Length ? palette[i - 1] : single);
        return p;
    }
    public static M Guess(Color c)
    {
        Color.RGBToHSV(c, out float h, out float s, out float v);
        h *= 360f;
        if (c.a < 0.6f) return M.Glass;
        if (s < 0.14f) return v > 0.82f ? M.Gypsum : v > 0.3f ? M.Concrete : M.Asphalt;
        if (h >= 75f && h < 170f) return s > 0.25f ? M.Leaves : M.Concrete;
        if (h >= 170f && h < 260f) return v > 0.55f && s < 0.5f ? M.Glass : M.Steel;
        if (h < 18f || h >= 340f) return s > 0.35f ? M.Brick : M.Concrete;
        if (h < 50f) return v < 0.55f ? M.Wood : s > 0.45f ? M.Brick : M.Sandstone;
        return M.Concrete;
    }
}
