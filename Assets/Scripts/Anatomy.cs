using System.Collections.Generic;
using UnityEngine;

// The inside of the body, drawn at high resolution when a stickman spawns. You don't add this anywhere: StickmanBlood uses it.
// Every body part gets a stack of tissue under each pixel, from the outside in: skin, fat, muscle, bone, organs,
// and in the chest, belly and head the far wall of the body on the other side. A wound peels the stack a layer at a time.
// Drawing facing right (front = +x), y up. All sizes follow the body part's own size, so any height or bulk works.
public static partial class Anatomy
{
    public enum T : byte
    {
        None, Skin, Fat, Muscle, Tendon, Cartilage, Bone, Marrow, Teeth, Cavity, Dura, Brain, Eye,
        Heart, Lung, Liver, Gall, Stomach, Bowel, Colon, Kidney, Spleen, Bladder, Vessel, Tongue, Count
    }

    // What kind of thing each tissue is, for the gore rules: 1 skin, 2 soft (bleeds, rots), 3 hard (stays when he rots), 4 an organ
    public static byte Kind(T t)
    {
        switch (t)
        {
            case T.Skin: return 1;
            case T.Bone: case T.Teeth: case T.Cavity: return 3;
            case T.Brain: case T.Eye: case T.Heart: case T.Lung: case T.Liver: case T.Gall: case T.Stomach:
            case T.Bowel: case T.Colon: case T.Kidney: case T.Spleen: case T.Bladder: return 4;
            case T.None: return 0;
            default: return 2;
        }
    }

    // How much each tissue takes to destroy (skin = 1)
    public static float Toughness(T t)
    {
        switch (t)
        {
            case T.Skin: return 1f;
            case T.Fat: return 0.3f;
            case T.Muscle: return 1.3f;
            case T.Tongue: return 1.1f;
            case T.Tendon: return 2.4f;
            case T.Cartilage: return 2.2f;
            case T.Bone: return 5f;
            case T.Teeth: return 6f;
            case T.Cavity: return 3f;
            case T.Marrow: return 0.6f;
            case T.Dura: return 1.4f;
            case T.Brain: return 0.45f;
            case T.Eye: return 0.5f;
            case T.Heart: return 1.4f;
            case T.Lung: return 0.55f;
            case T.Liver: return 0.7f;
            case T.Bowel: case T.Colon: return 1.8f;      // slippery and tough: they bulge out rather than burst
            case T.Vessel: return 0.9f;
            default: return 0.8f;
        }
    }

    public const int K = 8;                                       // most layers under one pixel

    // One body part's insides, shared by every stickman with the same part at the same size
    public sealed class Data
    {
        public int w, h, n;
        public float S;
        public T[] tis;                                           // n * K, outermost first
        public Color32[] art;                                     // n * K
        public byte[] cnt;                                        // layers at each pixel
        public byte[] depth;                                      // pixels to the outside edge
        public byte[] vein;
        public float[] seed, pick;
        public int[] tissueCount = new int[(int)T.Count];         // pixels with that tissue anywhere in the stack
        public T Tis(int i, int k) => k < cnt[i] ? tis[i * K + k] : T.None;
        public int Find(int i, T t) { for (int k = 0; k < cnt[i]; k++) if (tis[i * K + k] == t) return k; return -1; }
        public int FindKind(int i, byte kind, int from = 0) { for (int k = from; k < cnt[i]; k++) if (Kind(tis[i * K + k]) == kind) return k; return -1; }
    }

    private static readonly Dictionary<string, Data> cache = new Dictionary<string, Data>();

    // body: which pixels are body. S: how many pixels per old pixel (a size hint for details). hasPelvis: the torso is only the chest
    public static Data Build(string part, int w, int h, bool[] body, float S, bool hasPelvis)
    {
        var key = new System.Text.StringBuilder(part).Append('|').Append(w).Append('x').Append(h).Append('|').Append(hasPelvis);
        int hash = 17;
        for (int i = 0; i < body.Length; i++) if (body[i]) hash = hash * 31 + i;
        key.Append('|').Append(hash);
        if (cache.TryGetValue(key.ToString(), out Data hit)) return hit;

        var c = new Ctx(w, h, body, S);
        switch (part)
        {
            case "Head": PaintHead(c); break;
            case "Torso": if (hasPelvis) PaintChest(c, 0f, 1f); else PaintTorsoFull(c); break;
            case "Pelvis": PaintAbdomen(c); break;
            case "UpperArm": PaintUpperArm(c); break;
            case "LowerArm": PaintLowerArm(c); break;
            case "Hand": PaintHand(c); break;
            case "Thigh": PaintThigh(c); break;
            case "Shin": PaintShin(c); break;
            case "Foot": PaintFoot(c); break;
            default: PaintGeneric(c); break;
        }
        Data d = c.Finish();
        cache[key.ToString()] = d;
        return d;
    }

    // ================= Smooth outline from a small sprite =================
    // The sprite's outline, S times bigger, with round edges instead of steps: the edge of a blurred distance field
    public static bool[] Upscale(bool[] low, int w, int h, int S, out int W, out int H)
    {
        W = w * S; H = h * S;
        // A plain capsule or circle (the stickman's parts are): draw the exact shape, perfectly round
        if (IsCapsule(low, w, h)) return CapsuleMask(W, H);
        var sd = new float[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool inside = low[y * w + x];
                float best = 1e9f;
                for (int yy = -1; yy <= h; yy++)
                    for (int xx = -1; xx <= w; xx++)
                    {
                        bool o = xx >= 0 && yy >= 0 && xx < w && yy < h && low[yy * w + xx];
                        if (o == inside) continue;
                        float d = (xx - x) * (xx - x) + (yy - y) * (yy - y);
                        if (d < best) best = d;
                    }
                float dist = Mathf.Sqrt(best) - 0.5f;
                sd[y * w + x] = inside ? dist : -dist;
            }
        // A light blur takes the staircase out of the curves
        var bl = new float[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float s = 0f, k = 0f;
                for (int yy = -1; yy <= 1; yy++)
                    for (int xx = -1; xx <= 1; xx++)
                    {
                        int px = Mathf.Clamp(x + xx, 0, w - 1), py = Mathf.Clamp(y + yy, 0, h - 1);
                        float wt = xx == 0 && yy == 0 ? 4f : (xx == 0 || yy == 0) ? 2f : 1f;
                        float v = sd[py * w + px];
                        if (x + xx < 0 || y + yy < 0 || x + xx >= w || y + yy >= h) v = Mathf.Min(v, -0.5f);
                        s += v * wt; k += wt;
                    }
                bl[y * w + x] = s / k;
            }
        float At(int x, int y) => x < 0 || y < 0 || x >= w || y >= h ? -1f : bl[y * w + x];
        var hi = new bool[W * H];
        for (int Y = 0; Y < H; Y++)
            for (int X = 0; X < W; X++)
            {
                float fx = (X + 0.5f) / S - 0.5f, fy = (Y + 0.5f) / S - 0.5f;
                int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
                float tx = fx - x0, ty = fy - y0;
                float v = (At(x0, y0) * (1 - tx) + At(x0 + 1, y0) * tx) * (1 - ty) + (At(x0, y0 + 1) * (1 - tx) + At(x0 + 1, y0 + 1) * tx) * ty;
                hi[Y * W + X] = v > 0f;
            }
        return hi;
    }

    // A capsule filling a w x h box (a circle if square), standing up if it's taller than wide
    public static bool[] CapsuleMask(int w, int h)
    {
        var m = new bool[w * h];
        float r = Mathf.Min(w, h) * 0.5f;
        Vector2 a, b;
        if (w == h) { a = b = new Vector2(w * 0.5f, h * 0.5f); }
        else if (h > w) { a = new Vector2(w * 0.5f, r); b = new Vector2(w * 0.5f, h - r); }
        else { a = new Vector2(r, h * 0.5f); b = new Vector2(w - r, h * 0.5f); }
        Vector2 ab = b - a;
        float L2 = ab.sqrMagnitude;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                float t = L2 > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / L2) : 0f;
                m[y * w + x] = (p - (a + ab * t)).sqrMagnitude <= r * r;
            }
        return m;
    }

    private static bool IsCapsule(bool[] low, int w, int h)
    {
        bool[] ideal = CapsuleMask(w, h);
        int diff = 0, on = 0;
        for (int i = 0; i < low.Length; i++) { if (low[i] != ideal[i]) diff++; if (low[i]) on++; }
        return on > 0 && diff <= Mathf.Max(2, on / 40);
    }

    // ================= Noise =================
    public static float Hash(int x, int y, int s)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + s * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
        }
    }

    public static float Noise(float x, float y, int s)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float tx = x - x0, ty = y - y0;
        tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty);
        float a = Hash(x0, y0, s), b = Hash(x0 + 1, y0, s), c = Hash(x0, y0 + 1, s), d = Hash(x0 + 1, y0 + 1, s);
        return (a + (b - a) * tx) * (1 - ty) + (c + (d - c) * tx) * ty;
    }

    public static float Fbm(float x, float y, int s, int oct = 3)
    {
        float v = 0f, amp = 0.5f, sum = 0f;
        for (int o = 0; o < oct; o++) { v += Noise(x, y, s + o * 101) * amp; sum += amp; x *= 2.03f; y *= 2.03f; amp *= 0.5f; }
        return v / sum;
    }

    // ================= Shapes =================
    // A shape on the part's grid, built from circles, capsules, curves and polygons, then filled with a tissue
    public sealed class M
    {
        public readonly int w, h;
        public readonly bool[] m;
        public int x0, y0, x1, y1;
        public M(int w, int h) { this.w = w; this.h = h; m = new bool[w * h]; Clear(); }
        public M Clear() { System.Array.Clear(m, 0, m.Length); x0 = w; y0 = h; x1 = -1; y1 = -1; return this; }
        public bool Any => x1 >= x0;
        public bool this[int x, int y] => x >= 0 && y >= 0 && x < w && y < h && m[y * w + x];

        private void Put(int x, int y, bool on)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return;
            m[y * w + x] = on;
            if (on) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
        }

        private void Box(float ax, float ay, float bx, float by, out int lx, out int ly, out int hx, out int hy)
        {
            lx = Mathf.Max(0, Mathf.FloorToInt(ax) - 1); ly = Mathf.Max(0, Mathf.FloorToInt(ay) - 1);
            hx = Mathf.Min(w - 1, Mathf.CeilToInt(bx) + 1); hy = Mathf.Min(h - 1, Mathf.CeilToInt(by) + 1);
        }

        public M Ellipse(Vector2 c, float rx, float ry, float rotDeg = 0f, bool on = true)
        {
            float r = Mathf.Max(rx, ry);
            Box(c.x - r, c.y - r, c.x + r, c.y + r, out int lx, out int ly, out int hx, out int hy);
            float ca = Mathf.Cos(rotDeg * Mathf.Deg2Rad), sa = Mathf.Sin(rotDeg * Mathf.Deg2Rad);
            rx = Mathf.Max(0.5f, rx); ry = Mathf.Max(0.5f, ry);
            for (int y = ly; y <= hy; y++)
                for (int x = lx; x <= hx; x++)
                {
                    float dx = x + 0.5f - c.x, dy = y + 0.5f - c.y;
                    float u = (dx * ca + dy * sa) / rx, v = (-dx * sa + dy * ca) / ry;
                    if (u * u + v * v <= 1f) Put(x, y, on);
                }
            return this;
        }

        public M Disc(Vector2 c, float r, bool on = true) => Ellipse(c, r, r, 0f, on);

        // A capsule whose radius goes from ra at a to rb at b
        public M Capsule(Vector2 a, Vector2 b, float ra, float rb, bool on = true)
        {
            float r = Mathf.Max(ra, rb);
            Box(Mathf.Min(a.x, b.x) - r, Mathf.Min(a.y, b.y) - r, Mathf.Max(a.x, b.x) + r, Mathf.Max(a.y, b.y) + r, out int lx, out int ly, out int hx, out int hy);
            Vector2 ab = b - a;
            float L2 = Mathf.Max(1e-6f, ab.sqrMagnitude);
            for (int y = ly; y <= hy; y++)
                for (int x = lx; x <= hx; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / L2);
                    float rr = ra + (rb - ra) * t;
                    if ((p - (a + ab * t)).sqrMagnitude <= rr * rr) Put(x, y, on);
                }
            return this;
        }

        // A thick line through points, its width going from w0 to w1 (full widths)
        public M Stroke(IList<Vector2> pts, float w0, float w1, bool on = true)
        {
            float total = 0f;
            for (int i = 1; i < pts.Count; i++) total += (pts[i] - pts[i - 1]).magnitude;
            float run = 0f;
            for (int i = 1; i < pts.Count; i++)
            {
                float seg = (pts[i] - pts[i - 1]).magnitude;
                float ta = total > 0 ? run / total : 0f, tb = total > 0 ? (run + seg) / total : 1f;
                Capsule(pts[i - 1], pts[i], Mathf.Lerp(w0, w1, ta) * 0.5f, Mathf.Lerp(w0, w1, tb) * 0.5f, on);
                run += seg;
            }
            return this;
        }

        public M Curve(Vector2 a, Vector2 ctl, Vector2 b, float w0, float w1, bool on = true) => Stroke(Bez(a, ctl, b, 14), w0, w1, on);
        public M Curve(Vector2 a, Vector2 c1, Vector2 c2, Vector2 b, float w0, float w1, bool on = true) => Stroke(Bez(a, c1, c2, b, 18), w0, w1, on);

        public M Poly(IList<Vector2> P, bool on = true)
        {
            float minY = float.MaxValue, maxY = float.MinValue, minX = float.MaxValue, maxX = float.MinValue;
            foreach (Vector2 p in P) { minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); }
            var xs = new List<float>();
            for (int y = Mathf.Max(0, Mathf.FloorToInt(minY)); y <= Mathf.Min(h - 1, Mathf.CeilToInt(maxY)); y++)
            {
                float yc = y + 0.5f;
                xs.Clear();
                for (int i = 0; i < P.Count; i++)
                {
                    Vector2 a = P[i], b = P[(i + 1) % P.Count];
                    if ((a.y <= yc && yc < b.y) || (b.y <= yc && yc < a.y)) xs.Add(a.x + (yc - a.y) / (b.y - a.y) * (b.x - a.x));
                }
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                    for (int x = Mathf.FloorToInt(xs[k] + 0.5f); x < Mathf.FloorToInt(xs[k + 1] + 0.5f); x++) Put(x, y, on);
            }
            return this;
        }

        // A closed smooth blob through these points (a loop of curves)
        public M Blob(IList<Vector2> P, bool on = true)
        {
            var pts = new List<Vector2>();
            int n = P.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = P[(i - 1 + n) % n], p1 = P[i], p2 = P[(i + 1) % n], p3 = P[(i + 2) % n];
                for (int k = 0; k < 8; k++)
                {
                    float t = k / 8f, t2 = t * t, t3 = t2 * t;
                    pts.Add(0.5f * ((2f * p1) + (-1f * p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-1f * p0 + 3f * p1 - 3f * p2 + p3) * t3));
                }
            }
            return Poly(pts, on);
        }

        public M Or(M o) { for (int i = 0; i < m.Length; i++) if (o.m[i]) Put(i % w, i / w, true); return this; }
        public M Cut(M o) { for (int i = 0; i < m.Length; i++) if (o.m[i]) m[i] = false; return this; }
        public M And(M o) { for (int i = 0; i < m.Length; i++) if (!o.m[i]) m[i] = false; return this; }
        public M And(bool[] o) { for (int i = 0; i < m.Length; i++) if (!o[i]) m[i] = false; return this; }
        public M Copy() { var c = new M(w, h); System.Array.Copy(m, c.m, m.Length); c.x0 = x0; c.y0 = y0; c.x1 = x1; c.y1 = y1; return c; }
        public int Count() { int k = 0; foreach (bool b in m) if (b) k++; return k; }
    }

    public static List<Vector2> Bez(Vector2 a, Vector2 c, Vector2 b, int n)
    {
        var l = new List<Vector2>(n + 1);
        for (int i = 0; i <= n; i++) { float t = i / (float)n, u = 1 - t; l.Add(u * u * a + 2 * u * t * c + t * t * b); }
        return l;
    }

    public static List<Vector2> Bez(Vector2 a, Vector2 c1, Vector2 c2, Vector2 b, int n)
    {
        var l = new List<Vector2>(n + 1);
        for (int i = 0; i <= n; i++) { float t = i / (float)n, u = 1 - t; l.Add(u * u * u * a + 3 * u * u * t * c1 + 3 * u * t * t * c2 + t * t * t * b); }
        return l;
    }

    // ================= Filling a shape =================
    // Everything a material needs to know about one pixel of a shape
    public struct P
    {
        public int x, y;
        public float d, k;            // distance to the shape's edge in pixels; 0 at the edge, 1 at its thickest
        public float nx, ny, nz;      // surface normal (the shape is drawn as if rounded)
        public float lit, spec;       // light on it (0..1), and a wet highlight (0..1)
        public float u, v;            // along and across the fibres (pixels)
        public float t;               // 0..1 along the fibres from start to end
        public float S;               // detail scale
    }

    public delegate Color Mat(P p);

    // How fibres run through a shape
    public struct Fib
    {
        public int kind;              // 0 none, 1 parallel from a to b, 2 fanning in to b
        public Vector2 a, b;
        public static Fib Line(Vector2 a, Vector2 b) => new Fib { kind = 1, a = a, b = b };
        public static Fib Fan(Vector2 from, Vector2 to) => new Fib { kind = 2, a = from, b = to };
    }

    private static readonly Vector3L Light = new Vector3L(0.38f, 0.58f, 0.72f);
    private struct Vector3L { public float x, y, z; public Vector3L(float x, float y, float z) { float m = Mathf.Sqrt(x * x + y * y + z * z); this.x = x / m; this.y = y / m; this.z = z / m; } }

    public sealed class Plane
    {
        public readonly T[] t;
        public readonly Color32[] c;
        public Plane(int n) { t = new T[n]; c = new Color32[n]; }
    }

    // Painting one body part
    public sealed class Ctx
    {
        public readonly int w, h, n;
        public readonly bool[] body;
        public readonly float S;
        public readonly float[] edge;                 // distance of each body pixel to the outside
        public readonly List<Plane> planes = new List<Plane>();
        public int bx0, by0, bx1, by1;                // the body's bounds
        public float W => bx1 - bx0 + 1;
        public float H => by1 - by0 + 1;
        private readonly float[] dist, ht;

        public Ctx(int w, int h, bool[] body, float S)
        {
            this.w = w; this.h = h; n = w * h; this.body = body; this.S = S;
            dist = new float[n]; ht = new float[n];
            bx0 = w; by0 = h; bx1 = -1; by1 = -1;
            for (int i = 0; i < n; i++)
                if (body[i]) { int x = i % w, y = i / w; bx0 = Mathf.Min(bx0, x); bx1 = Mathf.Max(bx1, x); by0 = Mathf.Min(by0, y); by1 = Mathf.Max(by1, y); }
            if (bx1 < 0) { bx0 = 0; by0 = 0; bx1 = w - 1; by1 = h - 1; }
            var all = new M(w, h);
            for (int i = 0; i < n; i++) if (body[i]) all.m[i] = true;
            all.x0 = bx0; all.y0 = by0; all.x1 = bx1; all.y1 = by1;
            edge = new float[n];
            Distance(all, edge);
        }

        public M Shape() => new M(w, h);
        public Plane Add() { var p = new Plane(n); planes.Add(p); return p; }

        // A vertical limb: u across (0 his back, 1 his front), t along the bone (0 the lower joint, 1 the upper one)
        public float JR => W * 0.5f;
        public float fy0 = float.NaN, fy1;            // set to draw into just part of the body (the full-length torso)
        public M clip;                                // if set, nothing is drawn outside it
        public Vector2 J(float u, float t) => float.IsNaN(fy0) ? new Vector2(bx0 + u * W, by0 + JR + t * (H - 2f * JR)) : new Vector2(bx0 + u * W, fy0 + t * (fy1 - fy0));
        public float L => float.IsNaN(fy0) ? H - 2f * JR : fy1 - fy0;   // joint to joint
        // A box frame: u across, v up, both 0..1 of the body's bounds
        public Vector2 B(float u, float v) => new Vector2(bx0 + u * W, by0 + v * H);
        // A round frame (head, hand): -1..1 from the centre, in units of the radius
        public Vector2 C(float u, float v) => new Vector2(bx0 + W * 0.5f + u * W * 0.5f, by0 + H * 0.5f + v * H * 0.5f);
        public float R => W * 0.5f;

        // Chamfer distance from each pixel of the shape to its outside
        public void Distance(M s, float[] o)
        {
            const float D1 = 1f, D2 = 1.4142f;
            int lx = Mathf.Max(0, s.x0 - 1), ly = Mathf.Max(0, s.y0 - 1), hx = Mathf.Min(w - 1, s.x1 + 1), hy = Mathf.Min(h - 1, s.y1 + 1);
            for (int y = ly; y <= hy; y++) for (int x = lx; x <= hx; x++) { int i = y * w + x; o[i] = s.m[i] ? 1e6f : 0f; }
            for (int y = ly; y <= hy; y++)
                for (int x = lx; x <= hx; x++)
                {
                    int i = y * w + x; if (!s.m[i]) continue;
                    float v = o[i];
                    v = Mathf.Min(v, (x > 0 ? o[i - 1] : 0f) + D1);
                    v = Mathf.Min(v, (y > 0 ? o[i - w] : 0f) + D1);
                    v = Mathf.Min(v, (x > 0 && y > 0 ? o[i - w - 1] : 0f) + D2);
                    v = Mathf.Min(v, (x < w - 1 && y > 0 ? o[i - w + 1] : 0f) + D2);
                    o[i] = v;
                }
            for (int y = hy; y >= ly; y--)
                for (int x = hx; x >= lx; x--)
                {
                    int i = y * w + x; if (!s.m[i]) continue;
                    float v = o[i];
                    v = Mathf.Min(v, (x < w - 1 ? o[i + 1] : 0f) + D1);
                    v = Mathf.Min(v, (y < h - 1 ? o[i + w] : 0f) + D1);
                    v = Mathf.Min(v, (x < w - 1 && y < h - 1 ? o[i + w + 1] : 0f) + D2);
                    v = Mathf.Min(v, (x > 0 && y < h - 1 ? o[i + w - 1] : 0f) + D2);
                    o[i] = v;
                }
            for (int y = ly; y <= hy; y++) for (int x = lx; x <= hx; x++) { int i = y * w + x; if (s.m[i]) o[i] -= 0.5f; }
        }

        // Fills the shape (inside the body) on a plane with a tissue, its colour from the material.
        // round: how far in the surface keeps curving (pixels; 0 = the whole shape is one dome)
        public void Fill(Plane pl, M s, T tis, Mat mat, Fib fib = default, float round = 0f, bool onlyEmpty = false)
        {
            s.And(body);
            if (clip != null) s.And(clip);
            if (!s.Any) return;
            Distance(s, dist);
            float maxD = 0.5f;
            for (int y = s.y0; y <= s.y1; y++) for (int x = s.x0; x <= s.x1; x++) { int i = y * w + x; if (s.m[i] && dist[i] > maxD) maxD = dist[i]; }
            float Rr = round > 0f ? round : maxD;
            for (int y = s.y0; y <= s.y1; y++)
                for (int x = s.x0; x <= s.x1; x++)
                {
                    int i = y * w + x; if (!s.m[i]) continue;
                    float q = 1f - Mathf.Min(dist[i] / Rr, 1f);
                    ht[i] = Rr * Mathf.Sqrt(Mathf.Max(0f, 1f - q * q));
                }
            float H(int x, int y) { if (x < 0 || y < 0 || x >= w || y >= h) return 0f; int j = y * w + x; return s.m[j] ? ht[j] : 0f; }
            for (int y = s.y0; y <= s.y1; y++)
                for (int x = s.x0; x <= s.x1; x++)
                {
                    int i = y * w + x; if (!s.m[i]) continue;
                    if (onlyEmpty && pl.t[i] != T.None) continue;
                    float gx = (H(x + 1, y) - H(x - 1, y)) * 0.5f, gy = (H(x, y + 1) - H(x, y - 1)) * 0.5f;
                    float nx = -gx, ny = -gy, nz = 1f, m = Mathf.Sqrt(nx * nx + ny * ny + nz * nz);
                    nx /= m; ny /= m; nz /= m;
                    var p = new P { x = x, y = y, d = dist[i], k = Mathf.Clamp01(dist[i] / maxD), nx = nx, ny = ny, nz = nz, S = S };
                    p.lit = Mathf.Max(0f, nx * Light.x + ny * Light.y + nz * Light.z);
                    // half vector between the light and the camera
                    float hx = Light.x, hy = Light.y, hz = Light.z + 1f, hm = Mathf.Sqrt(hx * hx + hy * hy + hz * hz);
                    float sp = Mathf.Max(0f, (nx * hx + ny * hy + nz * hz) / hm);
                    p.spec = Mathf.Pow(sp, 24f);
                    Vector2 here = new Vector2(x + 0.5f, y + 0.5f);
                    if (fib.kind == 1)
                    {
                        Vector2 dir = (fib.b - fib.a).normalized, side = new Vector2(-dir.y, dir.x);
                        p.u = Vector2.Dot(here - fib.a, dir); p.v = Vector2.Dot(here - fib.a, side);
                        p.t = Mathf.Clamp01(p.u / Mathf.Max(1f, (fib.b - fib.a).magnitude));
                    }
                    else if (fib.kind == 2)
                    {
                        Vector2 o = here - fib.b;
                        float rad = (fib.a - fib.b).magnitude;
                        p.u = rad - o.magnitude;
                        p.v = Mathf.Atan2(o.y, o.x) * rad;
                        p.t = Mathf.Clamp01(p.u / Mathf.Max(1f, rad));
                    }
                    Color c = mat(p);
                    c.a = 1f;
                    pl.t[i] = tis;
                    pl.c[i] = c;
                }
        }

        // The stack under each pixel, outermost first
        public Data Finish()
        {
            var d = new Data { w = w, h = h, n = n, S = S, tis = new T[n * K], art = new Color32[n * K], cnt = new byte[n], depth = new byte[n], vein = new byte[n], seed = new float[n], pick = new float[n] };
            var seen = new bool[(int)T.Count];
            for (int i = 0; i < n; i++)
            {
                if (!body[i]) continue;
                int k = 0;
                // Too many layers here: drop the ones just under the skin first (never the skin or the last)
                int have = 0;
                foreach (Plane p in planes) if (p.t[i] != T.None) have++;
                int skip = Mathf.Max(0, have - K);
                System.Array.Clear(seen, 0, seen.Length);
                int idx = 0;
                foreach (Plane p in planes)
                {
                    T t = p.t[i];
                    if (t == T.None) continue;
                    idx++;
                    if (skip > 0 && idx > 1 && idx < have) { skip--; continue; }
                    if (k > 0 && d.tis[i * K + k - 1] == t && t != T.Bone && t != T.Muscle) { d.art[i * K + k - 1] = p.c[i]; continue; }   // the same thing twice: one layer
                    d.tis[i * K + k] = t;
                    d.art[i * K + k] = p.c[i];
                    k++;
                    if (!seen[(int)t]) { seen[(int)t] = true; d.tissueCount[(int)t]++; }
                    if (k >= K) break;
                }
                d.cnt[i] = (byte)k;
                d.depth[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(edge[i] + 0.5f), 0, 255);
            }
            // Rot spreads in patches; veins wander under the skin (they show through as he decomposes)
            float cell = 3f * S;
            for (int i = 0; i < n; i++)
            {
                int x = i % w, y = i / w;
                d.seed[i] = Mathf.Clamp01(Noise(x / cell, y / cell, 11) * 0.8f + Hash(x, y, 12) * 0.2f);
                d.pick[i] = Hash(x, y, 13) < 0.8f ? Hash(Mathf.FloorToInt(x / cell), Mathf.FloorToInt(y / cell), 14) : Hash(x, y, 15);
                float vn = Fbm(x / (6f * S), y / (6f * S), 21, 3);
                if (body[i] && Mathf.Abs(vn - 0.5f) < 0.012f + 0.004f * S / 3f && Hash(x / 9, y / 9, 22) < 0.55f) d.vein[i] = 1;
            }
            return d;
        }
    }

    // ================= Materials =================
    public static Color Shade(Color baseC, P p, float amb = 0.52f, float dif = 0.62f, float rim = 0.62f, float rimW = 1f)
    {
        Color c = baseC * (amb + dif * p.lit);
        if (p.d < rimW) c *= rim;
        c.a = 1f;
        return c;
    }

    public static Color Wet(Color c, P p, float k = 0.45f) { c = c + new Color(1f, 0.95f, 0.92f) * (p.spec * k); c.a = 1f; return c; }

    public static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);

    public static Color Skin(P p) => Color.white;                  // the skin layer takes its colour from the sprite

    public static Color FatMat(P p)
    {
        // Little rounded lobules of yellow fat, a fine web between them, the odd thread of a vessel
        float lob = Noise(p.x / (1.3f * p.S), p.y / (1.3f * p.S), 31);
        Color c = Color.Lerp(Hex(0xE3C064), Hex(0xF0D688), Mathf.SmoothStep(0.2f, 0.8f, lob));
        if (Mathf.Abs(lob - 0.5f) < 0.035f) c = Color.Lerp(c, Hex(0xD2A44E), 0.6f);
        if (Hash(p.x, p.y, 32) < 0.006f) c = Hex(0xC8584A);
        return Wet(Shade(c, p, 0.72f, 0.38f, 0.88f), p, 0.25f);
    }

    // Muscle: red meat with fibres running along it, darker sheaths round each muscle, wet sheen. tendonEnd: how much of each end turns into tendon
    public static Mat MuscleMat(int tone = 0, float tendonA = 0f, float tendonB = 0f, float fiber = 1f)
    {
        return p =>
        {
            Color baseC = tone == 0 ? Hex(0xA8252A) : tone == 1 ? Hex(0x952024) : tone == 2 ? Hex(0xB83034) : Hex(0x7E1A1E);
            float sp = 1.25f * p.S * fiber;                             // pixels between fibre bundles
            float wob = (Noise(p.u / (4f * p.S), p.v / (4f * p.S), 41) - 0.5f) * 1.6f;
            float f = Mathf.Repeat(p.v / sp + wob, 1f);
            Color c = baseC;
            if (f < 0.28f) c = Color.Lerp(baseC, Hex(0x5E0E12), 0.55f);  // the dark line between bundles
            else if (f > 0.62f && f < 0.82f) c = Color.Lerp(baseC, Hex(0xD9575A), 0.35f);
            c = Color.Lerp(c, Hex(0x6A1014), Noise(p.x / (2f * p.S), p.y / (2f * p.S), 43) * 0.25f);
            // tendon at the ends
            float tend = Mathf.Max(tendonA > 0 ? Mathf.InverseLerp(tendonA, 0f, p.t) : 0f, tendonB > 0 ? Mathf.InverseLerp(1f - tendonB, 1f, p.t) : 0f);
            if (tend > 0f)
            {
                Color tc = Color.Lerp(Hex(0xE8E2D6), Hex(0xC9C2B4), Mathf.Repeat(p.v / (0.9f * p.S), 1f) < 0.35f ? 1f : 0f);
                c = Color.Lerp(c, tc, Mathf.SmoothStep(0f, 1f, tend * 1.4f));
            }
            c = Shade(c, p, 0.5f, 0.62f, 0.55f, 1f + 0.25f * p.S);
            return Wet(c, p, 0.35f);
        };
    }

    public static Color TendonMat(P p)
    {
        // Pearly, a little blue-grey, with fine lines along it
        float f = Mathf.Repeat(p.v / (0.9f * p.S) + Noise(p.u / (5f * p.S), 0f, 51) * 0.6f, 1f);
        Color c = f < 0.3f ? Hex(0xB9B4AA) : Hex(0xDAD6CC);
        c = Color.Lerp(c, Hex(0xC9A9A0), Noise(p.x / (3f * p.S), p.y / (3f * p.S), 52) * 0.35f);
        c = Shade(c, p, 0.58f, 0.42f, 0.7f);
        return Wet(c, p, 0.5f);
    }

    public static Color FasciaMat(P p)
    {
        Color c = Color.Lerp(Hex(0xD9CFC2), Hex(0xBFAE9F), Noise(p.x / (2f * p.S), p.y / (2f * p.S), 55));
        return Wet(Shade(c, p, 0.65f, 0.4f, 0.75f), p, 0.6f);
    }

    // Bone: ivory, rounded, darker where it turns away, spongy at the ends, a few pores
    public static Mat BoneMat(float porous = 0f, int tone = 0)
    {
        return p =>
        {
            Color baseC = tone == 0 ? Hex(0xE9E0C8) : tone == 1 ? Hex(0xD8CCAE) : Hex(0xF2EBD8);
            float n = Fbm(p.x / (2.2f * p.S), p.y / (2.2f * p.S), 61, 2);
            Color c = Color.Lerp(baseC, Hex(0xC4B48F), n * 0.45f);
            float por = porous > 0f ? porous * (1f - p.k * 0.5f) : 0f;
            if (por > 0f)
            {
                float sp = Noise(p.x / (0.9f * p.S), p.y / (0.9f * p.S), 63);
                if (sp < 0.3f * por) c = Color.Lerp(c, Hex(0xA08A68), 0.6f);
                else if (sp > 1f - 0.2f * por) c = Color.Lerp(c, Hex(0xFFF8E8), 0.5f);
            }
            if (Hash(p.x, p.y, 64) < 0.012f) c = Color.Lerp(c, Hex(0x8C7A5E), 0.6f);        // a pore
            c = Shade(c, p, 0.52f, 0.58f, 0.7f, 1f);
            if (p.d < 0.8f) c = Color.Lerp(c, Hex(0x6E5E48), 0.3f);
            return c;
        };
    }

    // A darker, dimmer version of any material: the far side of the body, seen through
    public static Mat Far(Mat m, float k = 0.55f) => p => { Color c = m(p) * k; c.a = 1f; return c; };

    public static Color CartilageMat(P p)
    {
        Color c = Color.Lerp(Hex(0xC9D6D8), Hex(0xE6EEEC), Noise(p.x / (2f * p.S), p.y / (2f * p.S), 71));
        return Wet(Shade(c, p, 0.6f, 0.5f, 0.7f), p, 0.7f);
    }

    public static Color MarrowMat(P p)
    {
        float n = Noise(p.x / (1.1f * p.S), p.y / (1.1f * p.S), 81);
        Color c = n < 0.35f ? Hex(0x7A1418) : n < 0.75f ? Hex(0x9E2A22) : Hex(0xD9A84E);      // red marrow with yellow fat
        return Wet(Shade(c, p, 0.6f, 0.45f, 0.7f), p, 0.4f);
    }

    public static Color CavityMat(P p)
    {
        Color c = Color.Lerp(Hex(0x2A1A14), Hex(0x3E2A20), Noise(p.x / (2f * p.S), p.y / (2f * p.S), 91));
        if (p.d < 1f + 0.3f * p.S) c = Hex(0x5A4636);
        c.a = 1f;
        return c;
    }

    // Plain soft tissue for any part this doesn't know
    private static void PaintGeneric(Ctx c)
    {
        var all = c.Shape();
        for (int i = 0; i < c.n; i++) if (c.body[i]) all.m[i] = true;
        all.x0 = c.bx0; all.y0 = c.by0; all.x1 = c.bx1; all.y1 = c.by1;
        c.Fill(c.Add(), all.Copy(), T.Skin, Skin);
        FatLayer(c, all);
        c.Fill(c.Add(), all.Copy(), T.Muscle, MuscleMat(), Fib.Line(c.B(0.5f, 0f), c.B(0.5f, 1f)));
    }

    // The whole body shape (a fresh copy)
    public static M Body(Ctx c)
    {
        var all = c.Shape();
        for (int i = 0; i < c.n; i++) if (c.body[i]) all.m[i] = true;
        all.x0 = c.bx0; all.y0 = c.by0; all.x1 = c.bx1; all.y1 = c.by1;
        return all;
    }

    // Skin and the fat right under it, everywhere
    public static void SkinAndFat(Ctx c)
    {
        M all = Body(c);
        c.Fill(c.Add(), all.Copy(), T.Skin, Skin);
        FatLayer(c, all);
    }

    private static void FatLayer(Ctx c, M all) => c.Fill(c.Add(), all.Copy(), T.Fat, FatMat, default, 1.5f * c.S);
}
