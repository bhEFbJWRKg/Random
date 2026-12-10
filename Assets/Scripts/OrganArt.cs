using System.Collections.Generic;
using UnityEngine;

// What the organs look like, drawn at high resolution. Used for the organs inside the body and for the ones that fly out of it.
// Part of Anatomy. You don't add this anywhere.
public static partial class Anatomy
{
    // ================= Materials =================
    public static Color LungMat(P p)
    {
        // Spongy pink: fine darker and lighter flecks, the faint outlines of the lobules, grey specks of soot
        float n = Noise(p.x / (0.8f * p.S), p.y / (0.8f * p.S), 101);
        Color c = Color.Lerp(Hex(0xC97C80), Hex(0xEFB5B0), n);
        float lob = Noise(p.x / (3.2f * p.S), p.y / (3.2f * p.S), 102);
        if (Mathf.Abs(lob - 0.5f) < 0.03f) c = Color.Lerp(c, Hex(0x9E5560), 0.55f);
        if (Hash(p.x / 2, p.y / 2, 103) < 0.03f) c = Color.Lerp(c, Hex(0x5E4C58), 0.6f);
        c = Shade(c, p, 0.6f, 0.5f, 0.6f, 1f + 0.2f * p.S);
        return Wet(c, p, 0.55f);
    }

    public static Color HeartMat(P p)
    {
        float n = Noise(p.x / (1.4f * p.S), p.y / (1.4f * p.S), 111);
        Color c = Color.Lerp(Hex(0x7E161C), Hex(0xA4262A), n);
        if (Mathf.Repeat(p.v / (1.4f * p.S) + n, 1f) < 0.2f) c = Color.Lerp(c, Hex(0x5C0E12), 0.4f);
        c = Shade(c, p, 0.5f, 0.6f, 0.55f, 1f + 0.25f * p.S);
        return Wet(c, p, 0.6f);
    }

    public static Color EpicardialFat(P p)
    {
        Color c = Color.Lerp(Hex(0xE2B95A), Hex(0xF2D68A), Noise(p.x / (1f * p.S), p.y / (1f * p.S), 112));
        return Wet(Shade(c, p, 0.65f, 0.45f, 0.75f), p, 0.6f);
    }

    public static Mat VesselMat(bool artery) => p =>
    {
        Color c = artery ? Hex(0xC2383A) : Hex(0x4E3C72);
        c = Shade(c, p, 0.55f, 0.6f, 0.6f);
        return Wet(c, p, 0.8f);
    };

    public static Color LiverMat(P p)
    {
        float n = Noise(p.x / (1.1f * p.S), p.y / (1.1f * p.S), 121);
        Color c = Color.Lerp(Hex(0x6A2019), Hex(0x8A3324), n);
        if (Hash(p.x, p.y, 122) < 0.05f) c = Color.Lerp(c, Hex(0x4C140F), 0.5f);
        c = Shade(c, p, 0.5f, 0.6f, 0.55f, 1f + 0.25f * p.S);
        return Wet(c, p, 0.9f);
    }

    public static Color GallMat(P p) => Wet(Shade(Color.Lerp(Hex(0x4E6A2C), Hex(0x6E8C3E), p.lit), p, 0.6f, 0.5f, 0.6f), p, 0.9f);

    public static Mat StomachMat => p =>
    {
        // Pinkish-beige with the folds of its lining showing through, vessels along its curve
        float fold = Mathf.Repeat((p.v + Noise(p.u / (3f * p.S), p.v / (3f * p.S), 131) * 4f * p.S) / (2.2f * p.S), 1f);
        Color c = Color.Lerp(Hex(0xD49888), Hex(0xEAB8A6), Noise(p.x / (1.5f * p.S), p.y / (1.5f * p.S), 132));
        if (fold < 0.22f) c = Color.Lerp(c, Hex(0xA8665E), 0.5f);
        c = Shade(c, p, 0.55f, 0.55f, 0.6f, 1f + 0.25f * p.S);
        return Wet(c, p, 0.6f);
    };

    // Small intestine: a pink tube with fine rings across it
    public static Mat BowelMat(int tone) => p =>
    {
        Color baseC = tone == 0 ? Hex(0xE3A49A) : tone == 1 ? Hex(0xD8968E) : Hex(0xEAB2A6);
        Color c = baseC;
        if (Mathf.Repeat(p.u / (1.5f * p.S), 1f) < 0.18f) c = Color.Lerp(c, Hex(0xB46A6A), 0.35f);
        c = Color.Lerp(c, Hex(0xF6D0C4), Noise(p.x / (2f * p.S), p.y / (2f * p.S), 141) * 0.25f);
        c = Shade(c, p, 0.45f, 0.7f, 0.5f, 1f + 0.2f * p.S);
        return Wet(c, p, 0.75f);
    };

    // Large intestine: paler and greyer, pinched into pouches, a pale band along it
    public static Mat ColonMat(float pouch) => p =>
    {
        Color c = Color.Lerp(Hex(0xC69C86), Hex(0xD9B49C), Noise(p.x / (2f * p.S), p.y / (2f * p.S), 151));
        float ph = Mathf.Repeat(p.u / pouch, 1f);
        if (ph < 0.14f) c = Color.Lerp(c, Hex(0x7E5A4C), 0.6f);
        if (Mathf.Abs(p.v) < 0.5f * p.S) c = Color.Lerp(c, Hex(0xEADCC6), 0.5f);
        c = Shade(c, p, 0.48f, 0.66f, 0.5f, 1f + 0.2f * p.S);
        return Wet(c, p, 0.6f);
    };

    public static Color KidneyMat(P p)
    {
        Color c = Color.Lerp(Hex(0x6A2420), Hex(0x8C3A2C), Noise(p.x / (1.2f * p.S), p.y / (1.2f * p.S), 161));
        c = Shade(c, p, 0.5f, 0.62f, 0.55f, 1f + 0.25f * p.S);
        return Wet(c, p, 0.85f);
    }

    public static Color SpleenMat(P p) => Wet(Shade(Color.Lerp(Hex(0x5A2240), Hex(0x7A3456), Noise(p.x / (1.2f * p.S), p.y / (1.2f * p.S), 171)), p, 0.5f, 0.6f, 0.55f), p, 0.8f);

    public static Color BladderMat(P p)
    {
        Color c = Color.Lerp(Hex(0xE2BC9E), Hex(0xF0D6BC), Noise(p.x / (1.5f * p.S), p.y / (1.5f * p.S), 181));
        if (Mathf.Abs(Noise(p.x / (3f * p.S), p.y / (3f * p.S), 182) - 0.5f) < 0.025f) c = Hex(0xC2564E);
        return Wet(Shade(c, p, 0.6f, 0.5f, 0.6f), p, 0.7f);
    }

    // Brain: winding folds (gyri) with dark grooves between, tiny vessels on the surface
    public static Mat BrainMat(float scale) => p =>
    {
        float n = Fbm(p.x / (scale * p.S), p.y / (scale * p.S), 191, 2);
        float f = Mathf.Repeat(n * 4f, 1f);
        Color c = Color.Lerp(Hex(0xC8968F), Hex(0xEACAC0), Mathf.Sin(f * Mathf.PI));   // each fold lit across its round top
        if (f < 0.1f || f > 0.95f) c = Color.Lerp(c, Hex(0x6E3E46), 0.85f);
        if (Mathf.Abs(Fbm(p.x / (5f * p.S), p.y / (5f * p.S), 193, 2) - 0.5f) < 0.012f) c = Color.Lerp(c, Hex(0xA8323A), 0.7f);
        c = Shade(c, p, 0.6f, 0.45f, 0.6f, 1f + 0.2f * p.S);
        return Wet(c, p, 0.5f);
    };

    // Cerebellum: fine parallel folds
    public static Mat CerebellumMat(Vector2 centre) => p =>
    {
        float r = Mathf.Sqrt((p.x - centre.x) * (p.x - centre.x) + (p.y - centre.y) * (p.y - centre.y));
        float f = Mathf.Repeat(r / (1.3f * p.S) + Noise(p.x / (4f * p.S), p.y / (4f * p.S), 195) * 1.2f, 1f);
        Color c = f < 0.22f ? Hex(0x8A5A5E) : Color.Lerp(Hex(0xC9968E), Hex(0xE2BAB2), Mathf.Sin((f - 0.22f) / 0.78f * Mathf.PI));
        c = Shade(c, p, 0.6f, 0.45f, 0.6f);
        return Wet(c, p, 0.4f);
    };

    public static Color DuraMat(P p)
    {
        Color c = Color.Lerp(Hex(0xCFC2BA), Hex(0xE2D8CE), Noise(p.x / (2f * p.S), p.y / (2f * p.S), 201));
        if (Mathf.Abs(Fbm(p.x / (4f * p.S), p.y / (4f * p.S), 202, 2) - 0.5f) < 0.018f) c = Hex(0xB23A3E);
        return Wet(Shade(c, p, 0.7f, 0.35f, 0.8f), p, 0.5f);
    }

    public static Color TongueMat(P p)
    {
        Color c = Color.Lerp(Hex(0xB85660), Hex(0xD27880), Noise(p.x / (1f * p.S), p.y / (1f * p.S), 211));
        if (Hash(p.x, p.y, 212) < 0.08f) c = Color.Lerp(c, Hex(0xEAA0A4), 0.6f);
        return Wet(Shade(c, p, 0.55f, 0.55f, 0.6f), p, 0.6f);
    }

    public static Color TracheaMat(P p)
    {
        Color c = Mathf.Repeat(p.u / (1.6f * p.S), 1f) < 0.55f ? Hex(0xD6DCDA) : Hex(0xB48A88);
        return Wet(Shade(c, p, 0.6f, 0.5f, 0.6f), p, 0.6f);
    }

    // ================= Organs =================
    // Lungs: a soft wedge, split into lobes by deep grooves, the airways and vessels going in at the root
    private static void Lung(Ctx c, Plane pl, M shape, Vector2 top, Vector2 bottomFront, Vector2 bottomBack, Vector2 root, bool threeLobes)
    {
        c.Fill(pl, shape, T.Lung, LungMat, default, 0f);
        float S = c.S, wd = Mathf.Max(1f, 0.6f * S);
        // oblique fissure from high at the back down to the front of the base; the horizontal one in a right lung
        Tint(c, pl, c.Shape().Stroke(Bez(Vector2.Lerp(top, bottomBack, 0.35f), root, bottomFront + (bottomBack - bottomFront) * 0.2f, 12), wd, wd), Hex(0x6E3440), 0.8f, T.Lung);
        if (threeLobes)
            Tint(c, pl, c.Shape().Stroke(new[] { root, root + (bottomFront - root) * 0.15f + new Vector2((bottomFront - bottomBack).magnitude * 0.45f, 0f) }, wd, wd), Hex(0x6E3440), 0.8f, T.Lung);
    }

    // The heart: a fist-sized muscle tilted forward, fat in its grooves, the vessels on it, the big vessels leaving the top
    private static void Heart(Ctx c, Plane pl, Vector2 at, float size, float tilt)
    {
        float s = size;
        Vector2 D(float u, float v)
        {
            float a = tilt * Mathf.Deg2Rad, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
            return at + new Vector2(u * ca - v * sa, u * sa + v * ca) * s;
        }
        // aorta arching up and back, the pulmonary trunk, the vena cava
        c.Fill(pl, c.Shape().Stroke(Bez(D(-0.05f, 0.45f), D(-0.1f, 1.15f), D(-0.75f, 0.95f), 12), 0.32f * s, 0.28f * s), T.Vessel, VesselMat(true));
        c.Fill(pl, c.Shape().Stroke(Bez(D(0.15f, 0.42f), D(0.3f, 0.9f), D(-0.25f, 0.85f), 10), 0.28f * s, 0.22f * s), T.Vessel, VesselMat(true));
        c.Fill(pl, c.Shape().Capsule(D(-0.42f, 0.25f), D(-0.42f, 1.0f), 0.13f * s, 0.12f * s), T.Vessel, VesselMat(false));
        var h = c.Shape().Blob(new[] { D(-0.45f, 0.35f), D(0.0f, 0.55f), D(0.45f, 0.35f), D(0.55f, -0.1f), D(0.3f, -0.55f), D(0.0f, -0.82f), D(-0.25f, -0.5f), D(-0.5f, -0.05f) });
        c.Fill(pl, h, T.Heart, HeartMat, Fib.Fan(D(0f, 0.5f), D(0.05f, -0.8f)));
        // the right atrium's ear, fat in the grooves, the coronary vessels
        c.Fill(pl, c.Shape().Ellipse(D(-0.42f, 0.28f), 0.18f * s, 0.14f * s, tilt + 20f), T.Heart, HeartMat);
        var groove = c.Shape().Stroke(Bez(D(-0.42f, 0.18f), D(0.0f, 0.3f), D(0.48f, 0.12f), 10), 0.13f * s, 0.1f * s)
                              .Stroke(Bez(D(0.05f, 0.3f), D(0.2f, -0.1f), D(0.08f, -0.7f), 10), 0.1f * s, 0.05f * s);
        c.Fill(pl, groove.Copy(), T.Heart, EpicardialFat);
        c.Fill(pl, c.Shape().Stroke(Bez(D(-0.4f, 0.2f), D(0.0f, 0.3f), D(0.46f, 0.12f), 10), 0.045f * s + 0.5f, 0.035f * s + 0.5f), T.Heart, VesselMat(true));
        c.Fill(pl, c.Shape().Stroke(Bez(D(0.04f, 0.28f), D(0.2f, -0.1f), D(0.07f, -0.66f), 10), 0.04f * s + 0.5f, 0.03f * s + 0.5f), T.Heart, VesselMat(false));
    }

    private static void Liver(Ctx c, Plane pl, M shape, Vector2 gall, float gallSize)
    {
        c.Fill(pl, shape, T.Liver, LiverMat, default, 0f);
        if (gallSize > 0f) c.Fill(pl, c.Shape().Ellipse(gall, gallSize * 0.55f, gallSize, 25f), T.Gall, GallMat);
    }

    private static void Stomach(Ctx c, Plane pl, Vector2 at, float s)
    {
        var st = c.Shape().Blob(new[] { at + new Vector2(-0.35f, 0.6f) * s, at + new Vector2(0.25f, 0.55f) * s, at + new Vector2(0.55f, 0.1f) * s,
                                        at + new Vector2(0.35f, -0.45f) * s, at + new Vector2(-0.2f, -0.55f) * s, at + new Vector2(-0.45f, -0.1f) * s });
        c.Fill(pl, st, T.Stomach, StomachMat, Fib.Line(at + new Vector2(-0.4f, 0.4f) * s, at + new Vector2(0.4f, -0.4f) * s));
        c.Fill(pl, c.Shape().Capsule(at + new Vector2(-0.3f, 0.5f) * s, at + new Vector2(-0.45f, 1.0f) * s, 0.12f * s, 0.1f * s), T.Stomach, StomachMat);   // the gullet coming in
    }

    // Loops of small intestine packed into a box, each loop a rounded tube lying over the one behind it
    private static void SmallIntestine(Ctx c, Plane pl, Vector2 lo, Vector2 hi, float tube, int seed)
    {
        float rows = Mathf.Max(2f, (hi.y - lo.y) / (tube * 0.85f));
        int n = Mathf.CeilToInt(rows);
        var order = new List<int>();
        for (int k = 0; k < n; k++) order.Add(k);
        // shuffle so the loops overlap in a natural jumble
        for (int k = n - 1; k > 0; k--) { int j = Mathf.FloorToInt(Hash(k, seed, 301) * (k + 1)); int t = order[k]; order[k] = order[j]; order[j] = t; }
        foreach (int k in order)
        {
            float y = lo.y + (k + 0.5f) * (hi.y - lo.y) / n;
            var pts = new List<Vector2>();
            int segs = 10;
            bool rev = k % 2 == 1;
            for (int s = 0; s <= segs; s++)
            {
                float u = s / (float)segs;
                float x = Mathf.Lerp(lo.x + tube * 0.3f, hi.x - tube * 0.3f, rev ? 1f - u : u);
                float wob = (Noise(u * 3f, k, seed) - 0.5f) * tube * 1.3f + Mathf.Sin(u * Mathf.PI * (2f + k % 3)) * tube * 0.35f;
                pts.Add(new Vector2(x, y + wob));
            }
            // the bend into the next row
            Vector2 end = pts[pts.Count - 1];
            pts.Add(end + new Vector2(rev ? -tube * 0.35f : tube * 0.35f, tube * 0.45f));
            pts.Add(end + new Vector2(0f, tube * 0.85f));
            c.Fill(pl, c.Shape().Stroke(pts, tube, tube), T.Bowel, BowelMat(k % 3), Fib.Line(pts[0], pts[pts.Count - 1]), tube * 0.5f);
            // a little fat and a vessel in the folds of the mesentery
            if (Hash(k, seed, 302) < 0.5f)
                c.Fill(pl, c.Shape().Ellipse(pts[segs / 2] + new Vector2(0f, -tube * 0.55f), tube * 0.5f, tube * 0.22f), T.Fat, FatMat, default, 0f, true);
        }
    }

    private static void Colon(Ctx c, Plane pl, IList<Vector2> path, float tube)
    {
        c.Fill(pl, c.Shape().Stroke(path, tube, tube), T.Colon, ColonMat(tube * 0.7f), Fib.Line(path[0], path[path.Count - 1]), tube * 0.5f);
    }

    private static void Kidney(Ctx c, Plane pl, Vector2 at, float s, float rot)
    {
        var k = c.Shape().Ellipse(at, 0.32f * s, 0.55f * s, rot).Cut(c.Shape().Ellipse(at + new Vector2(0.3f * s, 0f), 0.12f * s, 0.18f * s, rot));
        c.Fill(pl, k, T.Kidney, KidneyMat);
        c.Fill(pl, c.Shape().Stroke(new[] { at + new Vector2(0.16f * s, -0.05f * s), at + new Vector2(0.3f * s, -0.4f * s), at + new Vector2(0.26f * s, -1.1f * s) }, 0.07f * s + 0.5f, 0.05f * s + 0.5f), T.Vessel, TendonMat);
        c.Fill(pl, c.Shape().Capsule(at + new Vector2(0.14f * s, 0.05f * s), at + new Vector2(0.5f * s, 0.1f * s), 0.07f * s, 0.07f * s), T.Vessel, VesselMat(false));
        c.Fill(pl, c.Shape().Ellipse(at + new Vector2(-0.05f * s, 0.55f * s), 0.24f * s, 0.12f * s, rot), T.Fat, EpicardialFat);   // the adrenal on top
    }

    private static void Bladder(Ctx c, Plane pl, Vector2 at, float s) =>
        c.Fill(pl, c.Shape().Blob(new[] { at + new Vector2(-0.5f, 0.3f) * s, at + new Vector2(0.1f, 0.55f) * s, at + new Vector2(0.5f, 0.1f) * s, at + new Vector2(0.2f, -0.45f) * s, at + new Vector2(-0.4f, -0.3f) * s }), T.Bladder, BladderMat);

    private static void Spleen(Ctx c, Plane pl, Vector2 at, float s, float rot) =>
        c.Fill(pl, c.Shape().Ellipse(at, 0.3f * s, 0.6f * s, rot).Cut(c.Shape().Ellipse(at + new Vector2(0.28f * s, 0f), 0.12f * s, 0.3f * s, rot)), T.Spleen, SpleenMat);

    // Brain: the big folded cerebrum, its deep side groove, the cerebellum tucked under the back, the stem going down
    private static void Brain(Ctx c, Plane pl, M cerebrum, Vector2 sylviusA, Vector2 sylviusB, Vector2 cb, float cbR, Vector2 stemTop, Vector2 stemBot, float stemW)
    {
        c.Fill(pl, c.Shape().Capsule(stemTop, stemBot, stemW * 0.5f, stemW * 0.4f), T.Brain, BrainMat(7f));
        c.Fill(pl, c.Shape().Ellipse(cb, cbR * 1.15f, cbR * 0.8f, -12f), T.Brain, CerebellumMat(cb + new Vector2(cbR * 0.4f, cbR * 0.6f)));
        c.Fill(pl, cerebrum, T.Brain, BrainMat(4.2f), default, 3f * c.S);
        Tint(c, pl, c.Shape().Stroke(Bez(sylviusA, Vector2.Lerp(sylviusA, sylviusB, 0.5f) + new Vector2(0f, -0.4f * c.S), sylviusB, 10), Mathf.Max(1f, 0.8f * c.S), Mathf.Max(1f, 0.4f * c.S)), Hex(0x5A3438), 0.85f, T.Brain);
    }

    // An eye: the white, the iris and pupil looking forward, a wet glint, the nerve out of the back
    private static void Eye(Ctx c, Plane pl, Vector2 at, float r, Color iris)
    {
        c.Fill(pl, c.Shape().Capsule(at, at + new Vector2(-1.3f * r, -0.2f * r), 0.22f * r, 0.18f * r), T.Eye, TendonMat);
        c.Fill(pl, c.Shape().Disc(at, r), T.Eye, p =>
        {
            float dx = p.x + 0.5f - at.x, dy = p.y + 0.5f - at.y;
            Color col = Color.Lerp(Hex(0xEFEAE0), Hex(0xD8CFC6), 1f - p.k);
            if (Mathf.Abs(Fbm(p.x / (1.5f * p.S), p.y / (1.5f * p.S), 221, 2) - 0.5f) < 0.02f) col = Hex(0xC8565A);   // little red vessels
            float irisX = dx - r * 0.62f;
            if (irisX * irisX * 4f + dy * dy < (r * 0.42f) * (r * 0.42f)) col = Color.Lerp(iris, iris * 0.6f, Hash(p.x, p.y, 222) * 0.6f);
            if (irisX * irisX * 4f + dy * dy < (r * 0.2f) * (r * 0.2f)) col = Hex(0x0C0A0A);
            col = Shade(col, p, 0.62f, 0.5f, 0.6f);
            return Wet(col, p, 1.2f);
        });
    }

    private static void Tongue(Ctx c, Plane pl, Vector2 tip, Vector2 root, float thick) =>
        c.Fill(pl, c.Shape().Capsule(tip, root, thick * 0.4f, thick * 0.6f), T.Tongue, TongueMat, Fib.Line(root, tip));
}

// ================= Loose pieces: organs and meat flying out of a body =================
public static partial class Anatomy
{
    private static Ctx Canvas(int w, int h, float S)
    {
        var body = new bool[w * h];
        for (int i = 0; i < body.Length; i++) body[i] = true;
        return new Ctx(w, h, body, S);
    }

    private static void Collect(Ctx c, Plane pl, List<Vector2Int> cells, List<Color32> colors, bool mirror, float bloody)
    {
        Color blood = new Color(0.42f, 0.02f, 0.04f);
        for (int i = 0; i < c.n; i++)
        {
            if (pl.t[i] == T.None) continue;
            int x = i % c.w, y = i / c.w;
            Color col = Color.Lerp(pl.c[i], blood, bloody * Hash(x / Mathf.Max(1, (int)c.S), y / Mathf.Max(1, (int)c.S), 401));
            col.a = 1f;
            cells.Add(new Vector2Int(mirror ? c.w - 1 - x : x, y));
            colors.Add(col);
        }
    }

    // An organ as its own picture, at real size next to the body (a heart is about the size of a fist). S = detail
    // kind: 0 heart, 1 lung, 2 liver, 3 stomach, 4 kidney, 5 spleen, 6 bladder, 7 brain, 8 eye
    public static void OrganPicture(int kind, int S, bool mirror, List<Vector2Int> cells, List<Color32> colors)
    {
        S = Mathf.Max(1, S);
        Ctx c; Plane pl;
        switch (kind)
        {
            case 0:
                c = Canvas(10 * S, 13 * S, S); pl = c.Add();
                Heart(c, pl, new Vector2(c.w * 0.5f, c.h * 0.44f), 6.2f * S, -15f);
                break;
            case 1:
                c = Canvas(9 * S, 15 * S, S); pl = c.Add();
                var lung = c.Shape().Blob(new[] { new Vector2(4.2f, 14.5f) * S, new Vector2(7.4f, 10.5f) * S, new Vector2(8.4f, 3f) * S, new Vector2(5f, 0.6f) * S, new Vector2(0.8f, 1.6f) * S, new Vector2(2f, 9f) * S });
                c.Fill(pl, c.Shape().Capsule(new Vector2(4.2f, 15f) * S, new Vector2(4.2f, 11.5f) * S, 0.9f * S, 0.8f * S), T.Cartilage, TracheaMat);
                Lung(c, pl, lung, new Vector2(4.2f, 14f) * S, new Vector2(7f, 2f) * S, new Vector2(1.5f, 2f) * S, new Vector2(4f, 8f) * S, mirror);
                break;
            case 2:
                c = Canvas(15 * S, 9 * S, S); pl = c.Add();
                var liver = c.Shape().Blob(new[] { new Vector2(0.6f, 6.5f) * S, new Vector2(7f, 8.4f) * S, new Vector2(14.4f, 6f) * S, new Vector2(10f, 2.4f) * S, new Vector2(4f, 0.8f) * S, new Vector2(1.2f, 3f) * S });
                Liver(c, pl, liver, new Vector2(7f, 1.6f) * S, 1.6f * S);
                break;
            case 3:
                c = Canvas(12 * S, 11 * S, S); pl = c.Add();
                Stomach(c, pl, new Vector2(6f, 5f) * S, 7.5f * S);
                break;
            case 4:
                c = Canvas(6 * S, 9 * S, S); pl = c.Add();
                Kidney(c, pl, new Vector2(2.6f, 5.4f) * S, 6f * S, 0f);
                break;
            case 5:
                c = Canvas(8 * S, 5 * S, S); pl = c.Add();
                Spleen(c, pl, new Vector2(4f, 2.5f) * S, 5f * S, 90f);
                break;
            case 6:
                c = Canvas(7 * S, 6 * S, S); pl = c.Add();
                Bladder(c, pl, new Vector2(3.5f, 3f) * S, 5.5f * S);
                break;
            case 7:
                c = Canvas(15 * S, 11 * S, S); pl = c.Add();
                var cere = c.Shape().Ellipse(new Vector2(7.5f, 6.4f) * S, 7f * S, 4.4f * S, -4f);
                Brain(c, pl, cere, new Vector2(10f, 4.6f) * S, new Vector2(5f, 5.6f) * S, new Vector2(3.4f, 2.4f) * S, 2.2f * S, new Vector2(6f, 3f) * S, new Vector2(6.4f, 0.4f) * S, 1.4f * S);
                break;
            default:
                c = Canvas(6 * S, 5 * S, S); pl = c.Add();
                Eye(c, pl, new Vector2(3.6f, 2.6f) * S, 2f * S, Hex(0x6A4428));
                break;
        }
        Collect(c, pl, cells, colors, mirror, 0.2f);
    }

    // A loose piece out of a wound: 0 a splinter of bone, 1 a chunk of meat, 2 a piece of organ, 3 a loop of bowel
    public static void Piece(int kind, int S, List<Vector2Int> cells, List<Color32> colors)
    {
        S = Mathf.Max(1, S);
        int seed = Random.Range(0, 100000);
        float R(float a, float b) => a + (b - a) * Hash(seed, cells.Count + colors.Count, 501 + (int)(a * 10f + b));
        Ctx c; Plane pl;
        if (kind == 0)
        {
            float len = R(4f, 9f) * S, wd = (Hash(seed, 1, 7) < 0.75f ? 2f : 1.2f) * S;
            c = Canvas(Mathf.CeilToInt(len + 2 * S), Mathf.CeilToInt(wd + 2 * S), S); pl = c.Add();
            Vector2 a = new Vector2(S, c.h * 0.5f), b = new Vector2(c.w - S, c.h * 0.5f + R(-0.5f, 0.5f) * S);
            c.Fill(pl, c.Shape().Capsule(a, b, wd * 0.5f, wd * 0.3f), T.Bone, LongBone(0.15f), Fib.Line(a, b), wd * 0.5f);
            Tint(c, pl, c.Shape().Disc(a, wd * 0.7f), new Color(0.42f, 0.02f, 0.04f), 0.6f);               // the bloody broken end
            Tint(c, pl, c.Shape().Capsule(a + new Vector2(0, -wd * 0.15f), b, wd * 0.12f, wd * 0.1f), Hex(0x9E2A22), 0.5f);   // a streak of marrow
        }
        else if (kind == 3)
        {
            float len = R(7f, 11f) * S, tube = 3f * S;
            c = Canvas(Mathf.CeilToInt(len + tube), Mathf.CeilToInt(tube * 2.4f), S); pl = c.Add();
            var pts = Bez(new Vector2(tube * 0.5f, c.h * 0.5f), new Vector2(c.w * 0.5f, c.h * 0.5f + R(-1f, 1f) * tube * 0.7f), new Vector2(c.w - tube * 0.5f, c.h * 0.5f), 10);
            c.Fill(pl, c.Shape().Stroke(pts, tube, tube * 0.9f), T.Bowel, BowelMat(Mathf.FloorToInt(R(0f, 2.99f))), Fib.Line(pts[0], pts[pts.Count - 1]), tube * 0.5f);
        }
        else
        {
            bool organ = kind == 2;
            float rx = (organ ? R(2.5f, 3.8f) : R(1.6f, 2.8f)) * S, ry = rx * R(0.6f, 0.95f);
            c = Canvas(Mathf.CeilToInt(rx * 2 + 2), Mathf.CeilToInt(ry * 2 + 2), S); pl = c.Add();
            Vector2 mid = new Vector2(c.w * 0.5f, c.h * 0.5f);
            var shape = c.Shape().Ellipse(mid, rx, ry, R(0f, 180f));
            if (!organ)
                for (int k = 0; k < 5; k++) shape.Cut(c.Shape().Disc(mid + new Vector2(R(-1f, 1f) * rx, R(-1f, 1f) * ry) * 1.1f, R(0.3f, 0.7f) * S));   // ragged
            if (organ) c.Fill(pl, shape, Hash(seed, 2, 9) < 0.6f ? T.Liver : T.Lung, Hash(seed, 2, 9) < 0.6f ? (Mat)LiverMat : LungMat);
            else
            {
                c.Fill(pl, shape.Copy(), T.Muscle, MuscleMat(Mathf.FloorToInt(R(0f, 2.99f))), Fib.Line(mid - new Vector2(rx, 0), mid + new Vector2(rx, ry)), 1.5f * S);
                for (int k = 0; k < 2; k++) c.Fill(pl, c.Shape().Disc(mid + new Vector2(R(-0.6f, 0.6f) * rx, R(-0.6f, 0.6f) * ry), R(0.4f, 0.8f) * S).And(shape), T.Fat, FatMat);
                if (Hash(seed, 3, 11) < 0.6f)                                                                   // a scrap of skin on one side
                    c.Fill(pl, c.Shape().Ellipse(mid + new Vector2(0, ry * 0.8f), rx, ry * 0.3f).And(shape), T.Skin, p => Hex(0x3A2A26));
            }
        }
        Collect(c, pl, cells, colors, false, 0.25f);
    }
}
