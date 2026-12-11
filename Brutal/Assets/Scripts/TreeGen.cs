// Trees made in code, every one different. A tree is drawn as limbs (tapering lines of cubes: the trunk, bending as
// it grows, forking into branches that fork again) and clumps of leaves (lumpy balls of cubes at the ends of the
// branches), then turned into a voxel object like the rocks and buildings. Each tree's own random numbers pick its
// height, how thick and bent its trunk is, how many branches and which way they go, how big and how many its clumps
// are, and it gets its own shade of leaves and bark (the kind's colours, shifted a little).
// Kinds: broadleaf (the common leafy tree), oak (low, thick, very wide), autumn (orange, red or yellow), birch (slim
// white stems, often two or three from one root), pine (tiers of drooping branches; snow on them up high), and for the
// desert: saguaro cactus, acacia (a flat umbrella crown on a crooked trunk), dead tree, dry bush. And the jungle's
// giants (a tall thick trunk, buttress roots, a broad crown on top, vines hanging from it), palms (a curving trunk,
// fronds drooping all round), cherry trees (pink), swamp trees (dark, draped in vines), the Bluewood's tall slender
// trees with teal-blue leaves, and giant spruces.
// The leaves don't collide (you walk through them) and are see-through in little square holes (VoxelWorld, the shader).
// Palette: 1, 2 bark (or cactus), 3, 4, 5 leaves, 6 snow on leaves; values 3 and up are leaves.
using System.Collections.Generic;
using UnityEngine;

public static class TreeGen
{
    public enum Kind { Broadleaf, Oak, Autumn, Birch, Pine, Cactus, Acacia, Dead, DryBush, Jungle, Palm, Cherry, Swamp, Bluewood, GiantSpruce }
    const float H = VoxelWorld.H;

    struct Limb { public Vector3 a, b; public float ra, rb; public byte v; }
    struct Clump { public Vector3 c; public Vector3 r; }
    // (one pair of lists per thread: trees are made on worker threads, several at once)
    [System.ThreadStatic] static List<Limb> limbsT;
    [System.ThreadStatic] static List<Clump> clumpsT;
    static List<Limb> limbs => limbsT ??= new List<Limb>();
    static List<Clump> clumps => clumpsT ??= new List<Clump>();

    static float R(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
    static Vector3 Dir(float yaw, float tilt) => new Vector3(Mathf.Sin(tilt) * Mathf.Cos(yaw), Mathf.Cos(tilt), Mathf.Sin(tilt) * Mathf.Sin(yaw));

    // the kinds' colours: bark, dark bark, three leaf shades
    static readonly Color[] BroadCols = { C(0.36f, 0.25f, 0.16f), C(0.29f, 0.2f, 0.13f), C(0.28f, 0.48f, 0.2f), C(0.22f, 0.4f, 0.16f), C(0.34f, 0.54f, 0.22f) };
    static readonly Color[] OakCols = { C(0.3f, 0.21f, 0.13f), C(0.24f, 0.16f, 0.1f), C(0.2f, 0.4f, 0.15f), C(0.16f, 0.33f, 0.12f), C(0.26f, 0.46f, 0.18f) };
    static readonly Color[][] AutumnCols =
    {
        new[] { C(0.36f, 0.25f, 0.16f), C(0.3f, 0.21f, 0.13f), C(0.85f, 0.45f, 0.12f), C(0.75f, 0.33f, 0.1f), C(0.92f, 0.58f, 0.18f) },
        new[] { C(0.36f, 0.25f, 0.16f), C(0.3f, 0.21f, 0.13f), C(0.72f, 0.18f, 0.12f), C(0.6f, 0.13f, 0.1f), C(0.82f, 0.28f, 0.14f) },
        new[] { C(0.36f, 0.25f, 0.16f), C(0.3f, 0.21f, 0.13f), C(0.88f, 0.72f, 0.2f), C(0.78f, 0.6f, 0.15f), C(0.95f, 0.82f, 0.32f) },
    };
    static readonly Color[] BirchCols = { C(0.88f, 0.86f, 0.8f), C(0.15f, 0.14f, 0.13f), C(0.48f, 0.66f, 0.26f), C(0.42f, 0.6f, 0.22f), C(0.56f, 0.72f, 0.3f) };
    static readonly Color[] PineCols = { C(0.33f, 0.23f, 0.15f), C(0.27f, 0.19f, 0.12f), C(0.15f, 0.32f, 0.18f), C(0.12f, 0.27f, 0.15f), C(0.19f, 0.37f, 0.2f) };
    static readonly Color[] CactusCols = { C(0.3f, 0.5f, 0.24f), C(0.24f, 0.42f, 0.2f), C(0.36f, 0.56f, 0.28f), C(0.3f, 0.5f, 0.24f), C(0.3f, 0.5f, 0.24f) };
    static readonly Color[] AcaciaCols = { C(0.38f, 0.28f, 0.2f), C(0.3f, 0.22f, 0.16f), C(0.42f, 0.5f, 0.2f), C(0.36f, 0.44f, 0.17f), C(0.48f, 0.56f, 0.24f) };
    static readonly Color[] DeadCols = { C(0.45f, 0.38f, 0.32f), C(0.36f, 0.3f, 0.25f), C(0.55f, 0.48f, 0.36f), C(0.5f, 0.42f, 0.3f), C(0.6f, 0.52f, 0.38f) };
    static readonly Color[] JungleCols = { C(0.42f, 0.33f, 0.2f), C(0.34f, 0.26f, 0.16f), C(0.12f, 0.42f, 0.1f), C(0.16f, 0.5f, 0.12f), C(0.1f, 0.35f, 0.08f) };
    static readonly Color[] PalmCols = { C(0.62f, 0.5f, 0.33f), C(0.5f, 0.39f, 0.25f), C(0.3f, 0.6f, 0.2f), C(0.25f, 0.52f, 0.17f), C(0.36f, 0.66f, 0.24f) };
    static readonly Color[] CherryCols = { C(0.33f, 0.21f, 0.2f), C(0.27f, 0.17f, 0.16f), C(0.96f, 0.64f, 0.76f), C(0.9f, 0.52f, 0.68f), C(1f, 0.78f, 0.86f) };
    static readonly Color[] SwampCols = { C(0.3f, 0.25f, 0.18f), C(0.24f, 0.2f, 0.14f), C(0.22f, 0.34f, 0.14f), C(0.18f, 0.28f, 0.12f), C(0.27f, 0.38f, 0.16f) };
    static readonly Color[] BlueCols = { C(0.62f, 0.6f, 0.58f), C(0.46f, 0.45f, 0.44f), C(0.18f, 0.5f, 0.58f), C(0.13f, 0.4f, 0.5f), C(0.26f, 0.6f, 0.66f) };
    static Color C(float r, float g, float b) => new Color(r, g, b);

    public static GameObject Grow(Transform parent, Vector3 at, System.Random rng, Kind kind, int autumnHue = 0, bool snowy = false)
    {
        limbs.Clear(); clumps.Clear();
        Color[] basePal; float swayFrom; bool hasLeaves = true;
        switch (kind)
        {
            case Kind.Oak: basePal = OakCols; swayFrom = Broadleaf(rng, 0.75f, 1.6f, 1.5f); break;
            case Kind.Autumn: basePal = AutumnCols[((autumnHue % 3) + 3) % 3]; swayFrom = Broadleaf(rng, 1f, 1f, 1f); break;
            case Kind.Birch: basePal = BirchCols; swayFrom = Birch(rng); break;
            case Kind.Pine: basePal = PineCols; swayFrom = Pine(rng, 1f); break;
            case Kind.Cactus: basePal = CactusCols; swayFrom = -1f; hasLeaves = false; Cactus(rng); break;
            case Kind.Acacia: basePal = AcaciaCols; swayFrom = Acacia(rng); break;
            case Kind.Dead: basePal = DeadCols; swayFrom = -1f; hasLeaves = false; Dead(rng, 1f); break;
            case Kind.DryBush: basePal = DeadCols; swayFrom = -1f; hasLeaves = false; Dead(rng, 0.35f); break;
            case Kind.Jungle: basePal = JungleCols; swayFrom = JungleTree(rng); break;
            case Kind.Palm: basePal = PalmCols; swayFrom = Palm(rng); break;
            case Kind.Cherry: basePal = CherryCols; swayFrom = Broadleaf(rng, 0.85f, 1.45f, 1.1f); break;
            case Kind.Swamp: basePal = SwampCols; swayFrom = Broadleaf(rng, 0.9f, 1.3f, 1.2f); Vines(rng, 3, 2.5f); break;
            case Kind.Bluewood: basePal = BlueCols; swayFrom = Bluewood(rng); break;
            case Kind.GiantSpruce: basePal = PineCols; swayFrom = Pine(rng, 1.9f); break;
            default: basePal = BroadCols; swayFrom = Broadleaf(rng, 1f, 1f, 1f); break;
        }
        // its own colours: the kind's, shifted a little in hue, brightness and how green
        var pal = new Color[6];
        float hue = R(rng, -0.025f, 0.025f), val = R(rng, 0.88f, 1.12f), sat = R(rng, 0.85f, 1.15f), bark = R(rng, 0.85f, 1.15f);
        for (int i = 0; i < 5; i++)
        {
            Color.RGBToHSV(basePal[i], out float h, out float s, out float v);
            if (i >= 2) { h = Mathf.Repeat(h + hue, 1f); s = Mathf.Clamp01(s * sat); v = Mathf.Clamp01(v * val); }
            else v = Mathf.Clamp01(v * bark);
            pal[i] = Color.HSVToRGB(h, s, v);
        }
        pal[5] = new Color(0.92f, 0.94f, 0.97f);   // snow

        // the box it all fits in, then the cubes
        Vector3 lo = new Vector3(1e9f, 1e9f, 1e9f), hi = -lo;
        foreach (var l in limbs) { float r = Mathf.Max(l.ra, l.rb); lo = Vector3.Min(lo, Vector3.Min(l.a, l.b) - Vector3.one * r); hi = Vector3.Max(hi, Vector3.Max(l.a, l.b) + Vector3.one * r); }
        foreach (var c in clumps) { lo = Vector3.Min(lo, c.c - c.r * 1.3f); hi = Vector3.Max(hi, c.c + c.r * 1.3f); }
        // (centred on the trunk, as Place expects; the bottom at the lowest point)
        float half = Mathf.Max(Mathf.Max(-lo.x, hi.x), Mathf.Max(-lo.z, hi.z)) + H;
        int nx = Mathf.CeilToInt(half * 2f / H), nz = nx, ny = Mathf.CeilToInt((hi.y - lo.y) / H) + 1;
        var cells = new byte[nx * ny * nz];
        Vector3 origin = new Vector3(-nx * H * 0.5f, lo.y, -nz * H * 0.5f);   // (the grid's corner, relative to the base)
        float seedN = R(rng, 0f, 100f);
        foreach (var c in clumps) DrawClump(cells, nx, ny, nz, origin, c, seedN, rng);
        foreach (var l in limbs) DrawLimb(cells, nx, ny, nz, origin, l);   // (wood over leaves: the branches run through the clumps)
        if (snowy)
        {
            // snow lying on the top of each tier: the topmost leaf cube in each column
            for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++)
                    for (int y = ny - 1; y >= 0; y--)
                    {
                        byte v = cells[(z * ny + y) * nx + x];
                        if (v == 0) continue;
                        if (v >= 3 && Gen.Noise3(x * 0.4f, y * 0.4f, z * 0.4f + seedN, 9) > -0.25f) cells[(z * ny + y) * nx + x] = 6;
                        break;
                    }
        }
        float sink = -origin.y / H;   // (the trunk starts under the ground)
        Vector3 min = at - new Vector3(nx * H * 0.5f, sink * H, nz * H * 0.5f);
        string name = kind == Kind.Cactus ? "Cactus" : kind == Kind.Pine ? "Pine" : kind == Kind.DryBush ? "Bush" : "Tree";
        // (made into the voxel object now, or on a worker thread kept as cubes for later: Plants.Emit)
        return Plants.Emit(parent, name, min, nx, ny, nz, cells, pal, swayFrom >= 0f ? at.y + swayFrom : Plants.NoSway, hasLeaves ? (byte)3 : (byte)0);
    }

    // ---- the kinds (each puts its limbs and clumps in the lists, in metres from the base; returns where the sway starts)
    // a leafy tree: a trunk bending as it rises, forking into 2-4 limbs that fork again, a clump at every tip
    static float Broadleaf(System.Random rng, float tall, float wide, float thick)
    {
        float trunkH = R(rng, 2.6f, 5f) * tall, r0 = R(rng, 0.24f, 0.4f) * thick;
        Vector3 p = new Vector3(0f, -0.6f, 0f);
        float yaw = R(rng, 0f, 6.28f), tilt = R(rng, 0f, 0.18f);
        int segs = 3;
        float r = r0;
        for (int s = 0; s < segs; s++)
        {
            Vector3 q = p + Dir(yaw, tilt) * ((trunkH + 0.6f) / segs);
            float rn = r * R(rng, 0.85f, 0.95f);
            Add(p, q, r * (s == 0 ? 1.3f : 1f), rn, 1);
            p = q; r = rn;
            yaw += R(rng, -0.9f, 0.9f); tilt = Mathf.Clamp(tilt + R(rng, -0.15f, 0.15f), 0f, 0.3f);
        }
        Roots(rng, r0);
        int forks = rng.Next(2, 5);
        float spread = R(rng, 0.45f, 0.95f) * wide;
        for (int f = 0; f < forks; f++)
            Branch(rng, p, f * 6.28f / forks + R(rng, -0.5f, 0.5f), R(rng, 0.35f, 0.75f) * Mathf.Lerp(1f, 1.6f, wide - 1f), R(rng, 1.4f, 2.6f) * Mathf.Sqrt(wide), r * 0.75f, 2, spread);
        // a clump or two round the top of the trunk too, so the middle isn't bare
        clumps.Add(new Clump { c = p + Vector3.up * R(rng, 0.6f, 1.2f), r = new Vector3(1.3f, 1f, 1.3f) * R(rng, 0.9f, 1.3f) * spread * 1.4f });
        return trunkH * 0.7f;
    }
    static void Branch(System.Random rng, Vector3 from, float yaw, float tilt, float len, float r, int depth, float leafy)
    {
        Vector3 to = from + Dir(yaw, tilt) * len;
        Add(from, to, r, r * 0.65f, 2);
        if (depth > 1 && rng.NextDouble() < 0.8)
        {
            int n = rng.Next(2, 4);
            for (int k = 0; k < n; k++) Branch(rng, to, yaw + R(rng, -0.9f, 0.9f), Mathf.Clamp(tilt + R(rng, -0.3f, 0.35f), 0.15f, 1.2f), len * R(rng, 0.45f, 0.7f), r * 0.6f, depth - 1, leafy);
        }
        else
        {
            float cr = R(rng, 0.9f, 1.6f) * (0.6f + leafy * 0.6f);
            clumps.Add(new Clump { c = to + Vector3.up * cr * 0.25f, r = new Vector3(cr * R(rng, 0.9f, 1.25f), cr * R(rng, 0.65f, 0.9f), cr * R(rng, 0.9f, 1.25f)) });
        }
    }
    static void Roots(System.Random rng, float r0)
    {
        int n = rng.Next(3, 6);
        for (int k = 0; k < n; k++)
        {
            float a = k * 6.28f / n + R(rng, -0.4f, 0.4f);
            Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Add(new Vector3(0f, 0.15f, 0f), d * R(rng, 0.5f, 0.9f) + Vector3.down * 0.25f, r0 * 0.7f, r0 * 0.25f, 1);
        }
    }
    // a birch: one to three slim white stems from one root, leaning apart, small airy clumps up their top half
    static float Birch(System.Random rng)
    {
        int stems = rng.NextDouble() < 0.45 ? 1 : rng.Next(2, 4);
        float top = 0f;
        for (int s = 0; s < stems; s++)
        {
            float hgt = R(rng, 5f, 8f) * (s == 0 ? 1f : 0.8f), r = R(rng, 0.13f, 0.19f);
            float yaw = R(rng, 0f, 6.28f), tilt = stems == 1 ? R(rng, 0f, 0.08f) : R(rng, 0.08f, 0.22f);
            Vector3 p = new Vector3(0f, -0.6f, 0f);
            int segs = 4;
            for (int k = 0; k < segs; k++)
            {
                Vector3 q = p + Dir(yaw, tilt) * ((hgt + 0.6f) / segs);
                Add(p, q, r, r * 0.88f, 1);
                if (k >= 2)
                    for (int c = 0; c < 2; c++)
                    {
                        float cr = R(rng, 0.7f, 1.1f);
                        Vector3 off = new Vector3(R(rng, -0.6f, 0.6f), R(rng, -0.3f, 0.5f), R(rng, -0.6f, 0.6f));
                        clumps.Add(new Clump { c = q + off, r = new Vector3(cr, cr * 1.25f, cr) });
                    }
                p = q; r *= 0.88f; yaw += R(rng, -0.4f, 0.4f);
            }
            clumps.Add(new Clump { c = p + Vector3.up * 0.4f, r = new Vector3(0.9f, 1.2f, 0.9f) * R(rng, 0.8f, 1.2f) });
            top = Mathf.Max(top, hgt);
        }
        return top * 0.55f;
    }
    // a pine: a straight trunk, tiers of branches sloping down from it, widest low down, to a point. Some are tall
    // narrow spruces, some broad and shaggy
    static float Pine(System.Random rng, float size)
    {
        float hgt = R(rng, 5.5f, 10f) * size, wide = R(rng, 1.2f, 2.3f) * (hgt / 8f) * (size > 1f ? 0.8f : 1f), r = R(rng, 0.2f, 0.32f) * Mathf.Sqrt(size);
        float lean = R(rng, 0f, 0.06f), yaw = R(rng, 0f, 6.28f);
        Vector3 top = Dir(yaw, lean) * hgt;
        Add(new Vector3(0f, -0.6f, 0f), top, r * 1.2f, 0.06f, 1);
        Roots(rng, r);
        float start = R(rng, 1.2f, 2.2f);
        int tiers = Mathf.RoundToInt((hgt - start) / R(rng, 0.8f, 1.3f));
        for (int t = 0; t < tiers; t++)
        {
            float f = (float)t / Mathf.Max(1, tiers - 1);
            float y = Mathf.Lerp(start, hgt - 0.6f, f);
            Vector3 c = top * (y / hgt);
            float span = wide * (1f - f * 0.9f) * R(rng, 0.85f, 1.1f);
            int arms = rng.Next(5, 9);
            float droop = R(rng, 0.25f, 0.55f);
            for (int a = 0; a < arms; a++)
            {
                float ang = a * 6.28f / arms + R(rng, -0.3f, 0.3f) + t * 0.7f;
                Vector3 d = new Vector3(Mathf.Cos(ang), -droop, Mathf.Sin(ang)).normalized;
                Vector3 end = c + d * span;
                clumps.Add(new Clump { c = (c + end) * 0.5f, r = new Vector3(span * 0.55f, 0.32f, span * 0.55f) });
            }
        }
        clumps.Add(new Clump { c = top, r = new Vector3(0.35f, 0.6f, 0.35f) });
        return start;
    }
    // a saguaro: a tall ribbed column, and up to three arms going out and turning up
    static void Cactus(System.Random rng)
    {
        float hgt = R(rng, 2.2f, 5f), r = R(rng, 0.2f, 0.3f);
        Add(new Vector3(0f, -0.4f, 0f), new Vector3(0f, hgt, 0f), r, r * 0.9f, 1);
        int arms = rng.Next(0, 4);
        for (int a = 0; a < arms; a++)
        {
            float y = R(rng, hgt * 0.35f, hgt * 0.7f), ang = R(rng, 0f, 6.28f), out_ = R(rng, 0.45f, 0.8f);
            Vector3 d = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            Vector3 p = new Vector3(0f, y, 0f), q = p + d * out_ + Vector3.up * 0.15f;
            Add(p, q, r * 0.7f, r * 0.7f, 2);
            Add(q, q + Vector3.up * R(rng, 0.7f, 1.6f), r * 0.7f, r * 0.62f, 1);
        }
    }
    // an acacia: a crooked trunk that splits into a few limbs spreading out, each under a flat wide layer of leaves
    static float Acacia(System.Random rng)
    {
        float hgt = R(rng, 2.5f, 4f), r = R(rng, 0.18f, 0.28f);
        Vector3 p = new Vector3(0f, -0.6f, 0f), q = Dir(R(rng, 0f, 6.28f), R(rng, 0.1f, 0.35f)) * (hgt * 0.6f);
        Add(p, q, r, r * 0.85f, 1);
        int n = rng.Next(2, 4);
        float top = 0f;
        for (int k = 0; k < n; k++)
        {
            Vector3 e = q + Dir(k * 6.28f / n + R(rng, -0.4f, 0.4f), R(rng, 0.5f, 0.9f)) * R(rng, 1.4f, 2.4f);
            Add(q, e, r * 0.7f, r * 0.4f, 2);
            float w = R(rng, 1.4f, 2.2f);
            clumps.Add(new Clump { c = e + Vector3.up * 0.2f, r = new Vector3(w, 0.35f, w) });
            top = Mathf.Max(top, e.y);
        }
        return hgt * 0.5f;
    }
    // a dead tree (or, small, a dry bush): grey twisted limbs, no leaves
    static void Dead(System.Random rng, float size)
    {
        float hgt = R(rng, 2.5f, 4.5f) * size, r = R(rng, 0.14f, 0.24f) * Mathf.Max(0.5f, size);
        Vector3 p = new Vector3(0f, -0.4f, 0f);
        float yaw = R(rng, 0f, 6.28f), tilt = R(rng, 0f, 0.3f);
        Vector3 q = p + Dir(yaw, tilt) * hgt;
        Add(p, q, r, r * 0.7f, 1);
        int n = rng.Next(2, 5);
        for (int k = 0; k < n; k++)
        {
            Vector3 from = Vector3.Lerp(p, q, R(rng, 0.45f, 1f));
            Vector3 to = from + Dir(R(rng, 0f, 6.28f), R(rng, 0.4f, 1.1f)) * R(rng, 0.6f, 1.5f) * size;
            Add(from, to, r * 0.55f, r * 0.25f, 2);
            if (rng.NextDouble() < 0.6) Add(to, to + Dir(R(rng, 0f, 6.28f), R(rng, 0.2f, 0.9f)) * R(rng, 0.3f, 0.8f) * size, r * 0.25f, r * 0.15f, 2);
        }
    }

    // a jungle giant: a tall thick trunk with buttress roots, a few limbs near the top under a broad flat crown, and
    // vines hanging down from it
    static float JungleTree(System.Random rng)
    {
        float hgt = R(rng, 10f, 16f), r = R(rng, 0.4f, 0.6f);
        float yaw = R(rng, 0f, 6.28f);
        Vector3 p = new Vector3(0f, -0.6f, 0f);
        for (int sgm = 0; sgm < 4; sgm++)
        {
            Vector3 q = p + Dir(yaw, R(rng, 0f, 0.12f)) * ((hgt + 0.6f) / 4f);
            Add(p, q, r * (sgm == 0 ? 1.2f : 1f), r * 0.92f, 1);
            p = q; r *= 0.92f; yaw += R(rng, -0.5f, 0.5f);
        }
        // buttress roots: flat fins round the foot
        int fins = rng.Next(4, 7);
        for (int k = 0; k < fins; k++)
        {
            float a = k * 6.28f / fins + R(rng, -0.3f, 0.3f);
            Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Add(new Vector3(0f, 1.6f, 0f), d * R(rng, 1.2f, 2f) + Vector3.down * 0.3f, 0.3f, 0.12f, 1);
        }
        int limbs = rng.Next(3, 6);
        for (int k = 0; k < limbs; k++)
        {
            Vector3 from = p + Vector3.down * R(rng, 0f, 2f);
            Vector3 to = from + Dir(k * 6.28f / limbs + R(rng, -0.4f, 0.4f), R(rng, 0.7f, 1.1f)) * R(rng, 2.5f, 4f);
            Add(from, to, r * 0.6f, r * 0.35f, 2);
            float cr = R(rng, 1.8f, 2.6f);
            clumps.Add(new Clump { c = to + Vector3.up * 0.4f, r = new Vector3(cr, cr * 0.5f, cr) });
        }
        clumps.Add(new Clump { c = p + Vector3.up * 0.8f, r = new Vector3(2.4f, 1.1f, 2.4f) * R(rng, 0.9f, 1.2f) });
        Vines(rng, 8, 4.5f);
        return hgt * 0.75f;
    }
    // vines: thin strands of leaves hanging from the bottom of the clumps
    static void Vines(System.Random rng, int perClump, float maxLen)
    {
        int n = clumps.Count;
        for (int c = 0; c < n; c++)
        {
            var cl = clumps[c];
            int k = rng.Next(perClump / 2, perClump + 1);
            for (int i = 0; i < k; i++)
            {
                float a = R(rng, 0f, 6.28f), rr = R(rng, 0.3f, 0.95f);
                Vector3 top = cl.c + new Vector3(Mathf.Cos(a) * cl.r.x * rr, -cl.r.y * 0.6f, Mathf.Sin(a) * cl.r.z * rr);
                Add(top, top + Vector3.down * R(rng, 0.8f, maxLen), H * 0.5f, H * 0.5f, (byte)(3 + rng.Next(0, 3)));
            }
        }
    }
    // a palm: a trunk curving up and over, and fronds: long drooping strands of leaves all round the top
    static float Palm(System.Random rng)
    {
        float hgt = R(rng, 7f, 12f), r = R(rng, 0.26f, 0.34f);
        float yaw = R(rng, 0f, 6.28f), bend = R(rng, 0.04f, 0.3f);
        Vector3 p = new Vector3(0f, -0.6f, 0f);
        int segs = 6;
        for (int k = 0; k < segs; k++)
        {
            float t = (k + 1f) / segs;
            Vector3 q = p + Dir(yaw, bend * t) * ((hgt + 0.6f) / segs);
            float rb = r * (1.3f - 0.3f * k / segs), rt = r * (1.3f - 0.3f * (k + 1f) / segs);   // (wider at its foot)
            Add(p, q, rb, rt, (byte)(k % 2 == 0 ? 1 : 2));   // (rings up the trunk)
            p = q;
        }
        int fronds = rng.Next(10, 14);
        for (int f = 0; f < fronds; f++)
        {
            float a = f * 6.28f / fronds + R(rng, -0.2f, 0.2f), len = R(rng, 3f, 4.4f);
            Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Vector3 q0 = p;
            for (int k = 1; k <= 5; k++)
            {
                float t = k / 5f;
                Vector3 q1 = p + d * (len * t) + Vector3.up * (0.6f * t - 1.6f * t * t);   // (up a little, then drooping)
                Add(q0, q1, 0.3f * (1f - t * 0.6f), 0.26f * (1f - t * 0.6f), (byte)(3 + (f + k) % 3));
                q0 = q1;
            }
        }
        clumps.Add(new Clump { c = p, r = new Vector3(0.7f, 0.55f, 0.7f) });
        return hgt * 0.4f;
    }
    // a Bluewood tree: tall and slender, a pale grey trunk, small clumps of teal-blue leaves up its top half, and a
    // narrow spire of them at the top
    static float Bluewood(System.Random rng)
    {
        float hgt = R(rng, 9f, 14f), r = R(rng, 0.18f, 0.26f);
        float yaw = R(rng, 0f, 6.28f);
        Vector3 p = new Vector3(0f, -0.6f, 0f);
        int segs = 5;
        for (int k = 0; k < segs; k++)
        {
            Vector3 q = p + Dir(yaw, R(rng, 0f, 0.08f)) * ((hgt + 0.6f) / segs);
            Add(p, q, r, r * 0.9f, 1);
            if (k >= 2)
                for (int c = 0; c < 3; c++)
                {
                    float cr = R(rng, 0.7f, 1.2f) * (1.2f - k * 0.12f);
                    Vector3 off = new Vector3(R(rng, -0.9f, 0.9f), R(rng, -0.4f, 0.6f), R(rng, -0.9f, 0.9f));
                    Add(Vector3.Lerp(p, q, 0.5f), Vector3.Lerp(p, q, 0.5f) + off, r * 0.4f, r * 0.25f, 2);
                    clumps.Add(new Clump { c = Vector3.Lerp(p, q, 0.5f) + off, r = new Vector3(cr, cr * 0.8f, cr) });
                }
            p = q; r *= 0.9f; yaw += R(rng, -0.3f, 0.3f);
        }
        clumps.Add(new Clump { c = p + Vector3.up * 0.8f, r = new Vector3(0.7f, 1.6f, 0.7f) });
        return hgt * 0.5f;
    }

    static void Add(Vector3 a, Vector3 b, float ra, float rb, byte v) => limbs.Add(new Limb { a = a, b = b, ra = Mathf.Max(ra, H * 0.5f), rb = Mathf.Max(rb, H * 0.5f), v = v });

    // ---- drawing them in cubes
    static void DrawLimb(byte[] cells, int nx, int ny, int nz, Vector3 origin, Limb l)
    {
        float r = Mathf.Max(l.ra, l.rb) + H;
        Vector3 lo = Vector3.Min(l.a, l.b) - Vector3.one * r - origin, hi = Vector3.Max(l.a, l.b) + Vector3.one * r - origin;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(lo.x / H)), x1 = Mathf.Min(nx - 1, Mathf.CeilToInt(hi.x / H));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(lo.y / H)), y1 = Mathf.Min(ny - 1, Mathf.CeilToInt(hi.y / H));
        int z0 = Mathf.Max(0, Mathf.FloorToInt(lo.z / H)), z1 = Mathf.Min(nz - 1, Mathf.CeilToInt(hi.z / H));
        Vector3 ab = l.b - l.a; float len2 = Mathf.Max(ab.sqrMagnitude, 1e-6f);
        for (int z = z0; z <= z1; z++) for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                {
                    Vector3 p = origin + new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * H;
                    float t = Mathf.Clamp01(Vector3.Dot(p - l.a, ab) / len2);
                    float rr = Mathf.Lerp(l.ra, l.rb, t);
                    if ((p - (l.a + ab * t)).sqrMagnitude > rr * rr) continue;
                    // bark: the odd darker cube (birch: dark marks in bands); a strand of leaves (vines, fronds) doesn't
                    // cover the wood
                    byte v = l.v;
                    if (v >= 3) { int k0 = cells[(z * ny + y) * nx + x]; if (k0 != 0 && k0 < 3) continue; }
                    if (v == 1 && ((x * 7 + y * 3 + z * 5) % 6 == 0)) v = 2;
                    cells[(z * ny + y) * nx + x] = v;
                }
    }
    static void DrawClump(byte[] cells, int nx, int ny, int nz, Vector3 origin, Clump c, float seedN, System.Random rng)
    {
        Vector3 lo = c.c - c.r * 1.3f - origin, hi = c.c + c.r * 1.3f - origin;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(lo.x / H)), x1 = Mathf.Min(nx - 1, Mathf.CeilToInt(hi.x / H));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(lo.y / H)), y1 = Mathf.Min(ny - 1, Mathf.CeilToInt(hi.y / H));
        int z0 = Mathf.Max(0, Mathf.FloorToInt(lo.z / H)), z1 = Mathf.Min(nz - 1, Mathf.CeilToInt(hi.z / H));
        // (the noise is only looked up near the clump's surface, where it decides the lumpy edge: well inside is
        // leaves and well outside isn't, with no noise at all. It used to look up noise for every cube in the box)
        Vector3 inv = new Vector3(1f / c.r.x, 1f / c.r.y, 1f / c.r.z);
        int seedI = (int)(seedN * 1000f);
        for (int z = z0; z <= z1; z++) for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                {
                    float px = origin.x + (x + 0.5f) * H, py = origin.y + (y + 0.5f) * H, pz = origin.z + (z + 0.5f) * H;
                    float ex = (px - c.c.x) * inv.x, ey = (py - c.c.y) * inv.y, ez = (pz - c.c.z) * inv.z;
                    float e2 = ex * ex + ey * ey + ez * ez;
                    if (e2 > 1.5625f) continue;                          // (past the lumpiest the edge can be: 1.25)
                    int idx = (z * ny + y) * nx + x;
                    int k = cells[idx];
                    if (k != 0 && k < 3) continue;                       // (leaves don't swallow the wood)
                    if (e2 > 0.5625f)                                    // (between 0.75 and 1.25: the lumpy edge)
                    {
                        float e = Mathf.Sqrt(e2);
                        float lump = 1f + 0.25f * Gen.Noise3(px * 1.6f + seedN, py * 1.6f, pz * 1.6f, 7);
                        if (e > lump) continue;
                        if (e > lump * 0.8f && Hash(x, y, z, seedI) < 0.45f) continue;   // (ragged: some outer cubes missing)
                    }
                    // the three shades in patches about 60 cm across (so the faces merge into big pieces)
                    cells[idx] = (byte)(3 + (int)(Hash(Mathf.FloorToInt(px * 1.6f), Mathf.FloorToInt(py * 1.6f), Mathf.FloorToInt(pz * 1.6f), seedI + 1) * 2.999f));
                }
    }
    static float Hash(int x, int y, int z, int s)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647 + s * 144665);
        h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
        return (h & 0xFFFFFF) / 16777216f;
    }
}
