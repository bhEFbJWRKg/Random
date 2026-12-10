using System.Collections.Generic;
using UnityEngine;

// The skeleton, bone by bone, drawn at high resolution inside each body part (side view, facing right).
// Part of Anatomy; StickmanBlood uses it. When a body rots away, this is what's left.
public static partial class Anatomy
{
    // A bone that's spongy at its ends and smooth along the shaft (t along the fibre line, bottom .. top)
    private static Mat LongBone(float ends = 0.2f, int tone = 0)
    {
        Mat solid = BoneMat(0f, tone), spongy = BoneMat(1f, tone);
        return p => Mathf.Min(p.t, 1f - p.t) < ends ? spongy(p) : solid(p);
    }

    public static Color TeethMat(P p)
    {
        Color c = Color.Lerp(Hex(0xF6F1E2), Hex(0xE2D6B6), p.t);           // whiter at the biting edge, yellower at the root
        c = Shade(c, p, 0.62f, 0.48f, 0.82f);
        return Wet(c, p, 0.6f);
    }

    // Darkens or tints what's already drawn on a plane inside a shape (ridges, grooves, sutures, holes)
    public static void Tint(Ctx c, Plane pl, M s, Color col, float k, T only = T.None)
    {
        if (!s.Any) return;
        for (int y = Mathf.Max(0, s.y0); y <= Mathf.Min(c.h - 1, s.y1); y++)
            for (int x = Mathf.Max(0, s.x0); x <= Mathf.Min(c.w - 1, s.x1); x++)
            {
                int i = y * c.w + x;
                if (!s.m[i] || pl.t[i] == T.None || (only != T.None && pl.t[i] != only)) continue;
                Color n = Color.Lerp(pl.c[i], col, k);
                n.a = 1f;
                pl.c[i] = n;
            }
    }

    private static void Groove(Ctx c, Plane pl, IList<Vector2> pts, float wd, float k = 0.55f) =>
        Tint(c, pl, c.Shape().Stroke(pts, wd, wd), Hex(0x6B5A44), k, T.Bone);

    private static void Ridge(Ctx c, Plane pl, IList<Vector2> pts, float wd, float k = 0.45f) =>
        Tint(c, pl, c.Shape().Stroke(pts, wd, wd), Hex(0xFFF7E4), k, T.Bone);

    // A wiggly suture line between two skull bones
    private static void Suture(Ctx c, Plane pl, IList<Vector2> path, float amp, float k = 0.6f)
    {
        var pts = new List<Vector2>();
        float step = Mathf.Max(1f, 0.9f * c.S);
        for (int i = 1; i < path.Count; i++)
        {
            Vector2 a = path[i - 1], b = path[i];
            Vector2 side = new Vector2(-(b - a).normalized.y, (b - a).normalized.x);
            int n = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / step));
            for (int k2 = 0; k2 < n; k2++)
            {
                float t = k2 / (float)n;
                float off = (Hash(i * 31 + k2, pts.Count, 77) - 0.5f) * 2f * amp;
                pts.Add(Vector2.Lerp(a, b, t) + side * off);
            }
        }
        if (pts.Count > 1) Groove(c, pl, pts, Mathf.Max(1f, 0.45f * c.S), k);
    }

    private static void Hole(Ctx c, Plane pl, Vector2 at, float rx, float ry, float rot = 0f)
    {
        M s = c.Shape().Ellipse(at, rx, ry, rot).And(c.body);
        for (int i = 0; i < c.n; i++)
        {
            if (!s.m[i] || (pl.t[i] != T.Bone && pl.t[i] != T.Cavity)) continue;
            int x = i % c.w, y = i / c.w;
            float dx = (x + 0.5f - at.x) / Mathf.Max(0.5f, rx), dy = (y + 0.5f - at.y) / Mathf.Max(0.5f, ry);
            float edge = Mathf.Sqrt(dx * dx + dy * dy);
            // darkest in the middle, with a lit lower lip (light comes from above)
            Color col = Color.Lerp(Hex(0x24170F), Hex(0x5A4634), Mathf.SmoothStep(0.55f, 1f, edge));
            if (edge > 0.7f && dy < -0.2f) col = Color.Lerp(col, Hex(0xB9A888), 0.5f);
            pl.t[i] = T.Cavity;
            pl.c[i] = col;
        }
    }

    // One vertebra in side view: the round body at the front, a disc of cartilage under it, the spine sticking out back and down,
    // the side wing, and the little joints between them. 'back' = which way is the back of the body (-1 = left)
    private static void Vertebra(Ctx c, Plane pl, Vector2 at, float w, float h, float spine, float slant, Mat bone, bool disc = true)
    {
        var body = c.Shape().Capsule(at + new Vector2(0f, h * 0.25f), at - new Vector2(0f, h * 0.25f), w * 0.5f, w * 0.5f);
        body.And(c.Shape().Poly(new[] { at + new Vector2(-w, -h * 0.5f), at + new Vector2(w, -h * 0.5f), at + new Vector2(w, h * 0.5f), at + new Vector2(-w, h * 0.5f) }));
        // arch, pedicle and the spinous process
        Vector2 arch = at + new Vector2(-w * 0.62f, h * 0.05f);
        Vector2 tip = arch + new Vector2(-spine, -spine * slant);
        var proc = c.Shape().Capsule(arch, tip, h * 0.3f, h * 0.17f);
        proc.Ellipse(arch, w * 0.34f, h * 0.42f);
        c.Fill(pl, proc, T.Bone, bone, Fib.Line(arch, tip), h * 0.25f);
        c.Fill(pl, body, T.Bone, bone, Fib.Line(at - new Vector2(0, h), at + new Vector2(0, h)), w * 0.35f);
        // the transverse process, pointing out at the viewer: a knob
        var tp = c.Shape().Ellipse(arch + new Vector2(-w * 0.1f, h * 0.05f), w * 0.18f, h * 0.22f);
        c.Fill(pl, tp, T.Bone, BoneMat(0.3f, 2), default, w * 0.15f);
        Groove(c, pl, new[] { at + new Vector2(-w * 0.45f, h * 0.38f), at + new Vector2(w * 0.45f, h * 0.38f) }, Mathf.Max(1f, 0.4f * c.S), 0.25f);
        if (disc)
        {
            var d = c.Shape().Capsule(at + new Vector2(-w * 0.32f, -h * 0.58f), at + new Vector2(w * 0.32f, -h * 0.58f), h * 0.13f + 0.4f * c.S, h * 0.13f + 0.4f * c.S);
            c.Fill(pl, d, T.Cartilage, CartilageMat);
        }
    }

    // ================= Head: the skull, teeth and the top of the neck =================
    private static void Skull(Ctx c, Plane bone, Plane far)
    {
        float R = c.R, S = c.S;
        Mat B = BoneMat(0.15f), Bs = BoneMat(0.6f, 1);
        Vector2 C(float u, float v) => c.C(u, v);

        // The two top neck vertebrae, under the skull
        Vertebra(c, bone, C(-0.12f, -0.78f), 0.2f * R, 0.13f * R, 0.24f * R, 0.35f, Bs);
        var atlas = c.Shape().Ellipse(C(-0.16f, -0.6f), 0.22f * R, 0.06f * R, -4f);
        c.Fill(bone, atlas, T.Bone, Bs, default, 0.05f * R);

        // The cranium: the big vault, the bulge at the back, the forehead
        var sk = c.Shape();
        sk.Ellipse(C(-0.06f, 0.2f), 0.8f * R, 0.68f * R, -6f);
        sk.Disc(C(-0.5f, -0.02f), 0.36f * R);
        sk.Ellipse(C(0.38f, 0.32f), 0.42f * R, 0.38f * R);
        // The face: cheekbone, upper jaw, nose
        sk.Poly(new[] { C(0.28f, 0.14f), C(0.72f, 0.22f), C(0.86f, 0.08f), C(0.88f, -0.18f), C(0.86f, -0.37f), C(0.46f, -0.37f), C(0.26f, -0.2f) });
        sk.Stroke(new[] { C(0.44f, -0.08f), C(0.12f, -0.05f), C(-0.18f, -0.1f) }, 0.11f * R, 0.09f * R);   // zygomatic arch
        sk.Ellipse(C(-0.3f, -0.35f), 0.09f * R, 0.15f * R, 10f);                                           // mastoid process
        sk.Ellipse(C(-0.13f, -0.44f), 0.16f * R, 0.08f * R);                                              // skull base
        c.Fill(bone, sk, T.Bone, B, Fib.Line(C(0f, -0.4f), C(0f, 0.9f)), 0.55f * R);
        // styloid: a thin spike pointing down and forward
        c.Fill(bone, c.Shape().Capsule(C(-0.22f, -0.38f), C(-0.1f, -0.58f), 0.03f * R, 0.012f * R + 0.3f), T.Bone, Bs, default, 0.02f * R);

        // The lower jaw: body, the angle, the branch up to the joint in front of the ear, and the coronoid
        var jaw = c.Shape();
        jaw.Stroke(new[] { C(0.84f, -0.62f), C(0.5f, -0.65f), C(0.12f, -0.63f) }, 0.22f * R, 0.2f * R);
        jaw.Stroke(new[] { C(0.08f, -0.64f), C(0.0f, -0.42f), C(-0.04f, -0.2f) }, 0.2f * R, 0.14f * R);
        jaw.Disc(C(-0.05f, -0.17f), 0.075f * R);
        jaw.Poly(new[] { C(0.06f, -0.4f), C(0.22f, -0.13f), C(0.32f, -0.42f) });
        jaw.Ellipse(C(0.83f, -0.67f), 0.09f * R, 0.11f * R);
        jaw.Cut(c.Shape().Disc(C(0.12f, -0.27f), 0.07f * R));
        c.Fill(bone, jaw, T.Bone, B, Fib.Line(C(0f, -0.75f), C(0f, -0.2f)), 0.1f * R);
        Groove(c, bone, Bez(C(0.12f, -0.7f), C(0.45f, -0.74f), C(0.8f, -0.74f), 10), Mathf.Max(1f, 0.5f * S), 0.35f);   // the jaw's lower edge
        Ridge(c, bone, Bez(C(0.2f, -0.56f), C(0.5f, -0.57f), C(0.78f, -0.55f), 10), Mathf.Max(1f, 0.5f * S), 0.3f);

        // Teeth: incisors at the front, the canine, premolars, molars toward the back. Upper row, then lower
        float[] wd = { 0.055f, 0.055f, 0.065f, 0.065f, 0.07f, 0.095f, 0.095f, 0.09f };
        float[] ht = { 0.1f, 0.1f, 0.115f, 0.09f, 0.085f, 0.08f, 0.08f, 0.075f };
        for (int row = 0; row < 2; row++)
        {
            float x = 0.84f;
            for (int k = 0; k < wd.Length; k++)
            {
                float tw = wd[k] * R, th = ht[k] * R;
                Vector2 edge = C(x - wd[k] * 0.5f, row == 0 ? -0.455f : -0.465f);
                Vector2 root = edge + new Vector2(0f, row == 0 ? th : -th);
                var tooth = c.Shape().Capsule(edge, root, tw * 0.5f, tw * 0.42f);
                c.Fill(bone, tooth, T.Teeth, TeethMat, Fib.Line(edge, root), tw * 0.4f);
                x -= wd[k] + 0.008f;
            }
            // the gum line, where the teeth go into the jaw
            Tint(c, bone, c.Shape().Stroke(new[] { C(0.88f, row == 0 ? -0.34f : -0.58f), C(0.24f, row == 0 ? -0.36f : -0.6f) }, 0.035f * R, 0.035f * R), Hex(0xB06A62), 0.5f, T.Teeth);
        }

        // Openings: the eye socket, the nose, the ear, little foramina
        Hole(c, bone, C(0.55f, 0.13f), 0.2f * R, 0.19f * R);
        Ridge(c, bone, Bez(C(0.36f, 0.3f), C(0.56f, 0.38f), C(0.74f, 0.28f), 10), Mathf.Max(1f, 0.7f * S), 0.45f);   // brow ridge
        Groove(c, bone, Bez(C(0.36f, 0.12f), C(0.4f, -0.08f), C(0.6f, -0.07f), 8), Mathf.Max(1f, 0.5f * S), 0.3f);   // the socket's lower rim
        Hole(c, bone, C(0.81f, -0.06f), 0.055f * R, 0.1f * R, -10f);
        Ridge(c, bone, new[] { C(0.76f, 0.22f), C(0.84f, 0.06f) }, Mathf.Max(1f, 0.5f * S), 0.4f);                 // nasal bone
        Hole(c, bone, C(-0.16f, -0.14f), 0.065f * R, 0.07f * R);
        Hole(c, bone, C(0.62f, -0.12f), 0.025f * R + 0.4f, 0.025f * R + 0.4f);
        Hole(c, bone, C(0.66f, -0.64f), 0.025f * R + 0.4f, 0.025f * R + 0.4f);
        Hole(c, bone, C(-0.12f, -0.47f), 0.06f * R, 0.03f * R);                                                    // where the spinal cord goes in

        // Sutures where the plates of the skull meet, and the faint temporal line
        Suture(c, bone, Bez(C(0.14f, 0.86f), C(0.06f, 0.55f), C(0.2f, 0.2f), 10), 0.35f * S);
        Suture(c, bone, Bez(C(-0.38f, 0.76f), C(-0.66f, 0.5f), C(-0.72f, 0.08f), 10), 0.4f * S);
        Suture(c, bone, Bez(C(-0.4f, 0.0f), C(-0.12f, 0.26f), C(0.2f, 0.14f), 10), 0.25f * S, 0.4f);
        Suture(c, bone, Bez(C(0.2f, 0.18f), C(0.26f, 0.06f), C(0.3f, -0.04f), 6), 0.2f * S, 0.35f);
        Ridge(c, bone, Bez(C(0.4f, 0.5f), C(-0.1f, 0.72f), C(-0.56f, 0.36f), 14), Mathf.Max(1f, 0.5f * S), 0.22f);
        Groove(c, bone, Bez(C(0.3f, -0.36f), C(0.6f, -0.36f), C(0.86f, -0.34f), 8), Mathf.Max(1f, 0.4f * S), 0.3f);

        // The inside of the far side of the skull, behind the brain
        var inner = c.Shape().Ellipse(C(-0.06f, 0.2f), 0.72f * R, 0.6f * R, -6f).Disc(C(-0.48f, -0.02f), 0.3f * R).Ellipse(C(0.36f, 0.3f), 0.34f * R, 0.3f * R);
        c.Fill(far, inner, T.Bone, Far(BoneMat(0.4f, 1), 0.5f));
        Suture(c, far, Bez(C(0.1f, 0.78f), C(0.04f, 0.5f), C(0.16f, 0.25f), 8), 0.3f * S, 0.4f);
    }

    // ================= Chest: spine, ribs, breastbone, collarbone, shoulder blade =================
    private static void ThoracicSpine(Ctx c, Plane pl, float tTop, float tBot, int count)
    {
        float W = c.W;
        Mat B = BoneMat(0.25f);
        float span = (tTop - tBot) / count;
        for (int k = 0; k < count; k++)
        {
            float t = tTop - span * (k + 0.5f);
            float wv = (0.16f + 0.05f * k / count) * W;
            Vertebra(c, pl, c.J(0.31f, t), wv, span * c.L * 0.78f, 0.2f * W, 0.75f, B);
        }
    }

    private static void RibCage(Ctx c, Plane ribs, Plane far, float tTop, float tBot)
    {
        float W = c.W, S = c.S;
        Mat B = LongBone(0.08f);
        // Under the ribs: the muscles between them, filling the side of the chest
        var cage = c.Shape().Blob(new[] { c.J(0.24f, tTop + 0.05f), c.J(0.6f, tTop + 0.1f), c.J(0.92f, tTop - 0.05f), c.J(0.96f, Mathf.Lerp(tTop, tBot, 0.5f)),
                                          c.J(0.84f, tBot + 0.12f), c.J(0.5f, tBot - 0.02f), c.J(0.18f, tBot), c.J(0.1f, Mathf.Lerp(tTop, tBot, 0.5f)) });
        c.Fill(ribs, cage.Copy(), T.Muscle, MuscleMat(1, 0f, 0f, 0.8f), Fib.Line(c.J(0.2f, tTop), c.J(0.9f, tBot)), 0.06f * W);
        c.Fill(far, cage.Copy(), T.Muscle, Far(MuscleMat(3), 0.55f), Fib.Line(c.J(0.9f, tTop), c.J(0.2f, tBot)));
        int n = 12;
        float span = (tTop - tBot) / (n + 0.5f);
        float tX = tTop - (tTop - tBot) * 0.55f;                    // the bottom of the breastbone
        for (int k = 0; k < n; k++)
        {
            float t0 = tTop - span * k - span * 0.3f;               // where it leaves the spine
            bool floating = k >= 10;
            float reach = floating ? 0.62f - (k - 10) * 0.12f : 0.86f - 0.01f * k;
            float wd = (0.07f + 0.02f * Mathf.Sin(k / (float)n * Mathf.PI)) * W;
            Vector2 a = c.J(0.34f, t0), b = c.J(reach, t0 - span * (floating ? 1.8f : 2.8f + 0.06f * k));
            // back from the spine to its angle, then sweeping down and forward round the side of the chest
            var path = Bez(a, c.J(0.1f, t0 - span * 0.5f), c.J(0.42f, t0 - span * 2.9f), b, 18);
            c.Fill(ribs, c.Shape().Stroke(path, wd * 1.1f, wd * 0.9f), T.Bone, B, Fib.Line(a, b), wd * 0.5f);
            // The far side's rib, seen through the chest: dimmer, a little lower
            var fpath = Bez(c.J(0.32f, t0 - span * 0.2f), c.J(0.12f, t0 - span * 0.7f), c.J(0.5f, t0 - span * 2.6f), c.J(reach - 0.04f, t0 - span * (floating ? 2f : 3.05f + 0.06f * k)), 16);
            c.Fill(far, c.Shape().Stroke(fpath, wd, wd * 0.85f), T.Bone, Far(B, 0.6f), Fib.Line(a, b), wd * 0.5f);
            if (floating) continue;
            // Costal cartilage: on to the breastbone (the lower ones join the one above, making the edge of the ribcage)
            Vector2 st = k < 7 ? c.J(0.93f, tTop - (k + 0.7f) * (tTop - tX) / 7.4f) : c.J(0.9f - 0.03f * (k - 6), tX - span * 0.3f * (k - 6));
            var cart = Bez(b, Vector2.Lerp(b, st, 0.5f) + new Vector2(0f, -span * c.L * 0.2f), st, 8);
            c.Fill(ribs, c.Shape().Stroke(cart, wd * 0.85f, wd * 0.75f), T.Cartilage, CartilageMat, default, wd * 0.4f);
        }
        // Breastbone: the handle at the top, the blade, the little cartilage tip
        Vector2 jug = c.J(0.94f, tTop + 0.02f), xi = c.J(0.93f, tX);
        var stern = c.Shape().Capsule(jug, xi, 0.075f * W, 0.06f * W).Ellipse(Vector2.Lerp(jug, xi, 0.1f), 0.085f * W, 0.11f * W);
        c.Fill(ribs, stern, T.Bone, BoneMat(0.5f), Fib.Line(xi, jug), 0.05f * W);
        Groove(c, ribs, new[] { Vector2.Lerp(jug, xi, 0.24f) + new Vector2(-0.06f * W, 0), Vector2.Lerp(jug, xi, 0.24f) + new Vector2(0.07f * W, 0) }, Mathf.Max(1f, 0.5f * S), 0.4f);
        c.Fill(ribs, c.Shape().Capsule(xi, xi + new Vector2(-0.02f * W, -0.08f * W), 0.04f * W, 0.02f * W + 0.5f), T.Cartilage, CartilageMat);
    }

    private static void Clavicle(Ctx c, Plane pl, float t)
    {
        float W = c.W;
        var path = Bez(c.J(0.95f, t), c.J(0.78f, t + 0.06f), c.J(0.62f, t - 0.05f), c.J(0.46f, t + 0.02f), 14);
        c.Fill(pl, c.Shape().Stroke(path, 0.1f * W, 0.11f * W), T.Bone, LongBone(0.15f), Fib.Line(path[0], path[path.Count - 1]), 0.05f * W);
        Ridge(c, pl, path.GetRange(2, 10), Mathf.Max(1f, 0.4f * c.S), 0.3f);
    }

    private static void Scapula(Ctx c, Plane pl)
    {
        float W = c.W, S = c.S;
        var sc = c.Shape().Poly(new[] { c.J(0.47f, 1.06f), c.J(0.4f, 1.3f), c.J(0.14f, 1.33f), c.J(0.06f, 1.02f), c.J(0.2f, 0.48f), c.J(0.42f, 0.92f) });
        c.Fill(pl, sc, T.Bone, BoneMat(0.1f, 1), Fib.Line(c.J(0.2f, 0.48f), c.J(0.3f, 1.3f)), 0.05f * W);
        // its spine across the top, the acromion over the shoulder, the coracoid hook, the socket for the arm
        var sp = c.Shape().Stroke(new[] { c.J(0.08f, 1.18f), c.J(0.3f, 1.25f), c.J(0.5f, 1.32f) }, 0.06f * W, 0.09f * W).Ellipse(c.J(0.55f, 1.31f), 0.13f * W, 0.06f * W, 8f);
        c.Fill(pl, sp, T.Bone, BoneMat(0.3f), Fib.Line(c.J(0.08f, 1.18f), c.J(0.6f, 1.3f)), 0.04f * W);
        c.Fill(pl, c.Shape().Capsule(c.J(0.52f, 1.2f), c.J(0.66f, 1.2f), 0.035f * W, 0.028f * W), T.Bone, BoneMat(0.3f), default, 0.03f * W);
        c.Fill(pl, c.Shape().Ellipse(c.J(0.48f, 1.03f), 0.06f * W, 0.11f * W), T.Cartilage, CartilageMat);
        Ridge(c, pl, new[] { c.J(0.42f, 0.92f), c.J(0.21f, 0.52f) }, Mathf.Max(1f, 0.6f * S), 0.35f);
        Groove(c, pl, new[] { c.J(0.12f, 1.1f), c.J(0.4f, 1.18f) }, Mathf.Max(1f, 0.5f * S), 0.3f);
    }

    // ================= Belly and hips: lumbar spine, sacrum, hip bone =================
    private static void LumbarSpine(Ctx c, Plane pl, float tTop, float tBot, int count)
    {
        float W = c.W, span = (tTop - tBot) / count;
        for (int k = 0; k < count; k++)
            Vertebra(c, pl, c.J(0.32f, tTop - span * (k + 0.5f)), 0.24f * W, span * c.L * 0.74f, 0.24f * W, 0.25f, BoneMat(0.25f));
    }

    private static void HipBone(Ctx c, Plane pl, Plane far)
    {
        float W = c.W, S = c.S;
        Mat B = BoneMat(0.25f);
        // Sacrum and tailbone, curving back down
        var sac = c.Shape().Blob(new[] { c.J(0.18f, 0.62f), c.J(0.44f, 0.6f), c.J(0.36f, 0.05f), c.J(0.2f, -0.35f), c.J(0.1f, -0.38f), c.J(0.06f, 0.1f) });
        c.Fill(pl, sac, T.Bone, BoneMat(0.5f, 1), Fib.Line(c.J(0.1f, -0.4f), c.J(0.3f, 0.62f)), 0.12f * W);
        for (int k = 0; k < 4; k++) Hole(c, pl, c.J(0.22f - k * 0.02f, 0.45f - k * 0.18f), 0.03f * W + 0.4f, 0.028f * W + 0.4f);
        for (int k = 0; k < 3; k++) Groove(c, pl, new[] { c.J(0.12f - k * 0.015f, 0.38f - k * 0.18f), c.J(0.36f - k * 0.03f, 0.36f - k * 0.18f) }, Mathf.Max(1f, 0.4f * S), 0.3f);
        var cocc = new List<Vector2> { c.J(0.12f, -0.36f), c.J(0.12f, -0.48f), c.J(0.18f, -0.58f) };
        for (int k = 0; k < cocc.Count; k++) c.Fill(pl, c.Shape().Disc(cocc[k], (0.05f - 0.01f * k) * W), T.Bone, BoneMat(0.3f, 1));

        // The wing of the hip bone, its crest on top, the deep notch at the back
        var il = c.Shape().Blob(new[] { c.J(0.1f, 0.82f), c.J(0.3f, 1.02f), c.J(0.6f, 1.06f), c.J(0.86f, 0.9f), c.J(0.84f, 0.66f), c.J(0.74f, 0.5f),
                                         c.J(0.66f, 0.16f), c.J(0.5f, 0.0f), c.J(0.34f, 0.12f), c.J(0.3f, 0.38f) });
        il.Cut(c.Shape().Ellipse(c.J(0.2f, 0.28f), 0.15f * W, 0.22f * W));
        // Pubis forward and down, ischium back and down to the sitting bone, the ring between them
        il.Stroke(new[] { c.J(0.58f, -0.02f), c.J(0.78f, -0.22f), c.J(0.92f, -0.4f) }, 0.18f * W, 0.14f * W);
        il.Stroke(new[] { c.J(0.42f, -0.12f), c.J(0.36f, -0.4f), c.J(0.34f, -0.6f) }, 0.22f * W, 0.2f * W);
        il.Disc(c.J(0.35f, -0.63f), 0.12f * W);
        il.Stroke(new[] { c.J(0.38f, -0.66f), c.J(0.64f, -0.6f), c.J(0.9f, -0.46f) }, 0.1f * W, 0.12f * W);
        c.Fill(pl, il, T.Bone, B, Fib.Line(c.J(0.5f, -0.7f), c.J(0.5f, 1.06f)), 0.14f * W);
        Hole(c, pl, c.J(0.63f, -0.4f), 0.13f * W, 0.11f * W, 20f);                                         // obturator foramen
        Ridge(c, pl, Bez(c.J(0.12f, 0.84f), c.J(0.45f, 1.12f), c.J(0.85f, 0.88f), 14), Mathf.Max(1f, 0.9f * S), 0.5f);   // iliac crest
        Groove(c, pl, Bez(c.J(0.16f, 0.78f), c.J(0.45f, 1.0f), c.J(0.8f, 0.84f), 12), Mathf.Max(1f, 0.4f * S), 0.3f);
        Groove(c, pl, Bez(c.J(0.3f, 0.7f), c.J(0.5f, 0.6f), c.J(0.62f, 0.3f), 10), Mathf.Max(1f, 0.4f * S), 0.25f);    // gluteal lines
        Groove(c, pl, Bez(c.J(0.26f, 0.5f), c.J(0.44f, 0.42f), c.J(0.5f, 0.22f), 10), Mathf.Max(1f, 0.4f * S), 0.2f);
        // The hip socket: a deep cup with a smooth horseshoe of cartilage and a dark middle
        Vector2 ac = c.J(0.5f, 0f);
        c.Fill(pl, c.Shape().Disc(ac, 0.27f * W), T.Bone, BoneMat(0.2f, 1), default, 0.1f * W);
        c.Fill(pl, c.Shape().Disc(ac, 0.2f * W).Cut(c.Shape().Ellipse(ac + new Vector2(0.05f * W, -0.1f * W), 0.09f * W, 0.11f * W)), T.Cartilage, CartilageMat);
        Hole(c, pl, ac + new Vector2(0.03f * W, -0.04f * W), 0.08f * W, 0.08f * W);
        Ridge(c, pl, Bez(ac + new Vector2(-0.26f * W, 0.06f * W), ac + new Vector2(0f, 0.32f * W), ac + new Vector2(0.26f * W, 0.06f * W), 10), Mathf.Max(1f, 0.6f * S), 0.4f);

        // the far hip bone, seen through the belly
        var fil = c.Shape().Blob(new[] { c.J(0.16f, 0.8f), c.J(0.34f, 0.98f), c.J(0.6f, 1.0f), c.J(0.8f, 0.86f), c.J(0.7f, 0.42f), c.J(0.54f, 0.06f), c.J(0.36f, 0.2f) });
        c.Fill(far, fil, T.Bone, Far(BoneMat(0.4f, 1), 0.68f));
    }

    // ================= Arms =================
    private static void Humerus(Ctx c, Plane bone, Plane marrow, Plane far)
    {
        float W = c.W, S = c.S;
        var f = c.Shape();
        f.Disc(c.J(0.48f, 1f), 0.3f * W);                                        // the ball of the shoulder
        f.Ellipse(c.J(0.7f, 1.0f), 0.17f * W, 0.22f * W);                       // greater tubercle
        f.Stroke(Bez(c.J(0.5f, 0.92f), c.J(0.54f, 0.5f), c.J(0.5f, 0.1f), 14), 0.32f * W, 0.3f * W);
        f.Ellipse(c.J(0.56f, 0.55f), 0.2f * W, 0.07f * W, 80f);                 // deltoid tuberosity
        f.Poly(new[] { c.J(0.3f, 0.16f), c.J(0.72f, 0.16f), c.J(0.86f, 0.0f), c.J(0.74f, -0.08f), c.J(0.26f, -0.08f), c.J(0.14f, 0.02f) });   // the flat lower end
        f.Ellipse(c.J(0.6f, -0.03f), 0.2f * W, 0.15f * W);                      // capitulum and trochlea
        c.Fill(bone, f, T.Bone, LongBone(0.14f), Fib.Line(c.J(0.5f, -0.15f), c.J(0.5f, 1.25f)), 0.17f * W);
        Groove(c, bone, Bez(c.J(0.3f, 0.95f), c.J(0.46f, 0.86f), c.J(0.7f, 0.92f), 10), Mathf.Max(1f, 0.5f * S), 0.45f);   // anatomical neck
        Groove(c, bone, new[] { c.J(0.62f, 1.1f), c.J(0.62f, 0.82f) }, Mathf.Max(1f, 0.6f * S), 0.4f);                     // the groove for the biceps tendon
        Hole(c, bone, c.J(0.38f, 0.04f), 0.1f * W, 0.08f * W);                                                        // olecranon fossa
        Ridge(c, bone, Bez(c.J(0.22f, 0.3f), c.J(0.18f, 0.12f), c.J(0.16f, 0.0f), 6), Mathf.Max(1f, 0.6f * S), 0.4f);    // epicondyle ridge
        Hole(c, bone, c.J(0.42f, 0.5f), 0.3f * S, 0.55f * S, 15f);
        var med = c.Shape().Stroke(Bez(c.J(0.5f, 0.8f), c.J(0.54f, 0.5f), c.J(0.5f, 0.22f), 10), 0.13f * W, 0.13f * W);
        c.Fill(marrow, med, T.Marrow, MarrowMat);
        c.Fill(far, med.Copy(), T.Bone, Far(BoneMat(0.8f, 1), 0.6f));
    }

    private static void RadiusUlna(Ctx c, Plane bone, Plane marrow, Plane far)
    {
        float W = c.W, S = c.S;
        // Ulna at the back: the point of the elbow, the hook round the humerus, down to its little head at the wrist
        var u = c.Shape();
        u.Ellipse(c.J(0.26f, 1.1f), 0.17f * W, 0.2f * W);
        u.Stroke(Bez(c.J(0.3f, 1.0f), c.J(0.36f, 0.6f), c.J(0.32f, 0.05f), 14), 0.3f * W, 0.17f * W);
        u.Disc(c.J(0.32f, 0.0f), 0.12f * W);
        u.Cut(c.Shape().Disc(c.J(0.48f, 1.02f), 0.14f * W));                      // the trochlear notch
        c.Fill(bone, u, T.Bone, LongBone(0.12f), Fib.Line(c.J(0.3f, -0.1f), c.J(0.3f, 1.25f)), 0.1f * W);
        c.Fill(bone, c.Shape().Capsule(c.J(0.3f, -0.02f), c.J(0.28f, -0.12f), 0.05f * W, 0.03f * W), T.Bone, BoneMat(0.4f), default, 0.03f * W);
        // Radius at the front: the disc of its head, the neck, the shaft bowing out, the wide end at the wrist
        var r = c.Shape();
        r.Ellipse(c.J(0.64f, 0.97f), 0.17f * W, 0.07f * W);
        r.Stroke(Bez(c.J(0.64f, 0.95f), c.J(0.76f, 0.5f), c.J(0.64f, 0.08f), 14), 0.16f * W, 0.24f * W);
        r.Ellipse(c.J(0.6f, 0.86f), 0.08f * W, 0.06f * W);                      // radial tuberosity
        r.Poly(new[] { c.J(0.5f, 0.14f), c.J(0.82f, 0.16f), c.J(0.86f, -0.04f), c.J(0.46f, -0.06f) });
        r.Capsule(c.J(0.82f, 0.0f), c.J(0.86f, -0.1f), 0.06f * W, 0.03f * W);   // radial styloid
        c.Fill(bone, r, T.Bone, LongBone(0.12f, 2), Fib.Line(c.J(0.65f, -0.1f), c.J(0.65f, 1.0f)), 0.1f * W);
        Groove(c, bone, new[] { c.J(0.5f, 0.96f), c.J(0.78f, 0.96f) }, Mathf.Max(1f, 0.5f * S), 0.4f);
        Groove(c, bone, Bez(c.J(0.56f, 0.12f), c.J(0.66f, 0.06f), c.J(0.8f, 0.1f), 6), Mathf.Max(1f, 0.4f * S), 0.3f);
        Hole(c, bone, c.J(0.68f, 0.6f), 0.3f * S, 0.5f * S);
        var m1 = c.Shape().Stroke(Bez(c.J(0.34f, 0.85f), c.J(0.37f, 0.55f), c.J(0.33f, 0.2f), 10), 0.08f * W, 0.06f * W);
        var m2 = c.Shape().Stroke(Bez(c.J(0.66f, 0.8f), c.J(0.74f, 0.5f), c.J(0.65f, 0.2f), 10), 0.07f * W, 0.09f * W);
        c.Fill(marrow, m1.Copy().Or(m2), T.Marrow, MarrowMat);
        c.Fill(far, m1.Or(m2), T.Bone, Far(BoneMat(0.8f, 1), 0.6f));
    }

    // A clenched fist from the side: wrist bones, the long bones of the palm, fingers curled under, the thumb along the front
    private static void HandBones(Ctx c, Plane bone)
    {
        float R = c.R, S = c.S;
        Mat B = BoneMat(0.35f), Bf = BoneMat(0.2f, 1);
        Vector2 C(float u, float v) => c.C(u, v);
        // far fingers first (dimmer), then the near one
        for (int f = 3; f >= 0; f--)
        {
            float off = (f - 1.5f) * 0.07f;
            Mat m = f == 0 ? B : Far(Bf, 0.78f + 0.06f * (3 - f));
            Vector2 mcp = C(0.1f + off, -0.42f), pip = C(0.56f + off * 0.5f, -0.5f), dip = C(0.62f + off * 0.4f, -0.1f), tip = C(0.38f + off * 0.3f, -0.12f);
            c.Fill(bone, c.Shape().Capsule(C(-0.02f + off * 0.5f, 0.22f), mcp, 0.11f * R, 0.13f * R), T.Bone, m, Fib.Line(C(0f, 0.22f), mcp), 0.08f * R);
            c.Fill(bone, c.Shape().Capsule(mcp, pip, 0.13f * R, 0.1f * R), T.Bone, m, Fib.Line(mcp, pip), 0.07f * R);
            c.Fill(bone, c.Shape().Capsule(pip, dip, 0.1f * R, 0.085f * R), T.Bone, m, Fib.Line(pip, dip), 0.06f * R);
            c.Fill(bone, c.Shape().Capsule(dip, tip, 0.08f * R, 0.06f * R), T.Bone, m, Fib.Line(dip, tip), 0.05f * R);
        }
        // the wrist bones: a little cluster of pebbles
        float[] cp = { -0.32f, 0.42f, -0.06f, 0.48f, 0.2f, 0.42f, -0.2f, 0.24f, 0.06f, 0.24f, 0.3f, 0.2f, -0.12f, 0.06f, 0.16f, 0.06f };
        for (int k = 0; k < cp.Length; k += 2)
            c.Fill(bone, c.Shape().Ellipse(C(cp[k], cp[k + 1]), (0.13f + 0.02f * Hash(k, 1, 5)) * R, 0.1f * R, 20f * (k % 3)), T.Bone, BoneMat(0.7f, k % 4 == 0 ? 1 : 0), default, 0.08f * R);
        // the thumb along the front
        Vector2 t0 = C(0.34f, 0.24f), t1 = C(0.62f, -0.02f), t2 = C(0.78f, -0.24f), t3 = C(0.9f, -0.36f);
        c.Fill(bone, c.Shape().Capsule(t0, t1, 0.12f * R, 0.11f * R), T.Bone, B, Fib.Line(t0, t1), 0.08f * R);
        c.Fill(bone, c.Shape().Capsule(t1, t2, 0.1f * R, 0.09f * R), T.Bone, B, Fib.Line(t1, t2), 0.07f * R);
        c.Fill(bone, c.Shape().Capsule(t2, t3, 0.085f * R, 0.06f * R), T.Bone, B, Fib.Line(t2, t3), 0.05f * R);
        c.Fill(bone, c.Shape().Disc(C(0.6f, -0.1f), 0.04f * R + 0.5f), T.Bone, BoneMat(0.2f, 2));      // a sesamoid
    }

    // ================= Legs =================
    private static void Femur(Ctx c, Plane bone, Plane marrow, Plane far)
    {
        float W = c.W, S = c.S;
        Vector2 head = c.J(0.5f, 1f);
        var f = c.Shape();
        f.Disc(head, 0.25f * W);                                                    // the ball of the hip joint
        f.Capsule(head, c.J(0.42f, 0.9f), 0.17f * W, 0.17f * W);                    // its neck
        f.Ellipse(c.J(0.3f, 0.93f), 0.19f * W, 0.24f * W, 10f);                      // greater trochanter
        f.Ellipse(c.J(0.47f, 0.82f), 0.14f * W, 0.1f * W);                          // lesser trochanter
        f.Stroke(Bez(c.J(0.42f, 0.88f), c.J(0.54f, 0.5f), c.J(0.47f, 0.12f), 16), 0.34f * W, 0.3f * W);   // the shaft bows a little forward
        f.Poly(new[] { c.J(0.3f, 0.2f), c.J(0.64f, 0.2f), c.J(0.8f, 0.04f), c.J(0.78f, -0.06f), c.J(0.18f, -0.06f), c.J(0.16f, 0.06f) });
        f.Ellipse(c.J(0.43f, -0.02f), 0.29f * W, 0.25f * W);                        // lateral condyle
        f.Ellipse(c.J(0.68f, 0.01f), 0.15f * W, 0.18f * W);                         // the groove the kneecap runs in
        c.Fill(bone, f, T.Bone, LongBone(0.17f), Fib.Line(c.J(0.47f, -0.2f), c.J(0.47f, 1.15f)), 0.18f * W);
        Groove(c, bone, Bez(c.J(0.33f, 0.98f), c.J(0.42f, 0.94f), c.J(0.5f, 0.87f), 8), Mathf.Max(1f, 0.6f * S), 0.4f);
        Groove(c, bone, Bez(c.J(0.3f, 0.78f), c.J(0.38f, 0.5f), c.J(0.32f, 0.2f), 12), Mathf.Max(1f, 0.7f * S), 0.35f);
        Ridge(c, bone, Bez(c.J(0.33f, 0.77f), c.J(0.41f, 0.5f), c.J(0.35f, 0.21f), 12), Mathf.Max(1f, 0.6f * S), 0.3f);   // linea aspera
        Groove(c, bone, Bez(c.J(0.58f, -0.08f), c.J(0.6f, 0.02f), c.J(0.57f, 0.1f), 6), Mathf.Max(1f, 1.1f * S), 0.5f);
        Groove(c, bone, Bez(c.J(0.22f, 0.13f), c.J(0.5f, 0.17f), c.J(0.74f, 0.12f), 8), Mathf.Max(1f, 0.5f * S), 0.22f);   // old growth lines
        Groove(c, bone, Bez(c.J(0.3f, 0.86f), c.J(0.45f, 0.88f), c.J(0.6f, 0.94f), 8), Mathf.Max(1f, 0.5f * S), 0.22f);
        Ridge(c, bone, Bez(c.J(0.2f, 0.04f), c.J(0.3f, -0.1f), c.J(0.5f, -0.12f), 6), Mathf.Max(1f, 0.6f * S), 0.35f);
        Hole(c, bone, c.J(0.36f, 0.55f), 0.35f * S, 0.6f * S, 20f);                // nutrient foramen
        // Kneecap, in front of the knee, in its tendon
        c.Fill(bone, c.Shape().Ellipse(c.J(0.88f, 0.02f), 0.13f * W, 0.22f * W, -8f), T.Bone, BoneMat(0.4f, 2), Fib.Line(c.J(0.88f, -0.2f), c.J(0.88f, 0.24f)), 0.1f * W);
        Ridge(c, bone, new[] { c.J(0.84f, 0.18f), c.J(0.86f, -0.14f) }, Mathf.Max(1f, 0.5f * S), 0.3f);
        var med = c.Shape().Stroke(Bez(c.J(0.44f, 0.8f), c.J(0.53f, 0.5f), c.J(0.47f, 0.22f), 12), 0.13f * W, 0.13f * W);
        c.Fill(marrow, med, T.Marrow, MarrowMat);
        c.Fill(far, med.Copy(), T.Bone, Far(BoneMat(0.8f, 1), 0.6f));
    }

    private static void TibiaFibula(Ctx c, Plane bone, Plane marrow, Plane far)
    {
        float W = c.W, S = c.S;
        // Tibia: the flat top of the knee with its two condyles, the bump the kneecap tendon pulls on, the sharp front edge, down to the ankle
        var t = c.Shape();
        t.Poly(new[] { c.J(0.14f, 1.04f), c.J(0.86f, 1.04f), c.J(0.84f, 0.92f), c.J(0.72f, 0.84f), c.J(0.36f, 0.84f), c.J(0.16f, 0.92f) });
        t.Ellipse(c.J(0.5f, 0.98f), 0.36f * W, 0.1f * W);
        t.Ellipse(c.J(0.8f, 0.86f), 0.1f * W, 0.08f * W);                       // tibial tuberosity
        t.Stroke(Bez(c.J(0.55f, 0.86f), c.J(0.62f, 0.45f), c.J(0.56f, 0.08f), 14), 0.38f * W, 0.26f * W);
        t.Poly(new[] { c.J(0.36f, 0.14f), c.J(0.74f, 0.14f), c.J(0.78f, -0.04f), c.J(0.32f, -0.04f) });
        c.Fill(bone, t, T.Bone, LongBone(0.12f), Fib.Line(c.J(0.55f, -0.1f), c.J(0.55f, 1.06f)), 0.16f * W);
        Ridge(c, bone, Bez(c.J(0.78f, 0.82f), c.J(0.78f, 0.45f), c.J(0.7f, 0.14f), 12), Mathf.Max(1f, 0.8f * S), 0.45f);   // the shin's front edge
        Groove(c, bone, Bez(c.J(0.74f, 0.8f), c.J(0.74f, 0.45f), c.J(0.66f, 0.15f), 12), Mathf.Max(1f, 0.4f * S), 0.25f);
        Groove(c, bone, new[] { c.J(0.18f, 0.96f), c.J(0.82f, 0.96f) }, Mathf.Max(1f, 0.5f * S), 0.3f);
        Hole(c, bone, c.J(0.48f, 0.68f), 0.3f * S, 0.55f * S);
        // The meniscus: a wedge of cartilage on top
        c.Fill(bone, c.Shape().Capsule(c.J(0.18f, 1.06f), c.J(0.82f, 1.06f), 0.045f * W, 0.045f * W), T.Cartilage, CartilageMat);
        // Fibula: thin, behind and outside the tibia, its head under the knee, the knob of the outer ankle at the bottom
        var f = c.Shape();
        f.Ellipse(c.J(0.26f, 0.9f), 0.13f * W, 0.09f * W);
        f.Stroke(Bez(c.J(0.27f, 0.88f), c.J(0.24f, 0.45f), c.J(0.36f, 0.06f), 14), 0.12f * W, 0.13f * W);
        f.Ellipse(c.J(0.38f, -0.04f), 0.12f * W, 0.16f * W);                     // lateral malleolus
        c.Fill(bone, f, T.Bone, LongBone(0.12f, 1), Fib.Line(c.J(0.3f, -0.15f), c.J(0.27f, 0.95f)), 0.07f * W);
        Ridge(c, bone, Bez(c.J(0.25f, 0.8f), c.J(0.22f, 0.45f), c.J(0.32f, 0.12f), 10), Mathf.Max(1f, 0.4f * S), 0.3f);
        var med = c.Shape().Stroke(Bez(c.J(0.58f, 0.75f), c.J(0.63f, 0.45f), c.J(0.57f, 0.22f), 10), 0.13f * W, 0.1f * W);
        c.Fill(marrow, med, T.Marrow, MarrowMat);
        c.Fill(far, med.Copy(), T.Bone, Far(BoneMat(0.8f, 1), 0.6f));
    }

    // The foot from the outside: heel bone, the ankle bone on top, the small bones of the arch, the long bones, the toes
    private static void FootBones(Ctx c, Plane bone)
    {
        float W = c.W, Hh = c.H, S = c.S;
        Vector2 F(float u, float v) => c.B(u, v);
        Mat B = BoneMat(0.4f), Bt = BoneMat(0.2f, 1);
        // metatarsals and toes of the far side first, dimmer
        for (int k = 3; k >= 0; k--)
        {
            float dv = k * 0.06f, du = k * 0.015f;
            Mat m = k == 0 ? B : Far(Bt, 0.75f + 0.06f * (3 - k));
            Vector2 a = F(0.52f + du, 0.4f + dv), b = F(0.8f - du, 0.16f + dv * 0.6f), p1 = F(0.88f - du, 0.13f + dv * 0.5f), p2 = F(0.94f - du * 1.5f, 0.13f + dv * 0.5f);
            c.Fill(bone, c.Shape().Capsule(a, b, 0.07f * Hh, 0.08f * Hh), T.Bone, m, Fib.Line(a, b), 0.05f * Hh);
            c.Fill(bone, c.Shape().Capsule(b, p1, 0.065f * Hh, 0.055f * Hh), T.Bone, m, Fib.Line(b, p1), 0.04f * Hh);
            c.Fill(bone, c.Shape().Capsule(p1, p2, 0.05f * Hh, 0.04f * Hh), T.Bone, m, Fib.Line(p1, p2), 0.03f * Hh);
        }
        // the fifth metatarsal's bump on the outside edge
        c.Fill(bone, c.Shape().Ellipse(F(0.56f, 0.17f), 0.05f * W, 0.07f * Hh), T.Bone, B, default, 0.05f * Hh);
        // cuboid and the wedge bones of the arch
        c.Fill(bone, c.Shape().Ellipse(F(0.47f, 0.3f), 0.06f * W, 0.13f * Hh, 10f), T.Bone, BoneMat(0.7f), default, 0.08f * Hh);
        c.Fill(bone, c.Shape().Ellipse(F(0.52f, 0.5f), 0.05f * W, 0.1f * Hh), T.Bone, BoneMat(0.7f, 1), default, 0.07f * Hh);
        // calcaneus, the heel
        var cal = c.Shape().Blob(new[] { F(0.06f, 0.5f), F(0.2f, 0.58f), F(0.38f, 0.46f), F(0.44f, 0.28f), F(0.3f, 0.16f), F(0.12f, 0.08f), F(0.04f, 0.2f) });
        c.Fill(bone, cal, T.Bone, BoneMat(0.6f), Fib.Line(F(0.05f, 0.2f), F(0.45f, 0.4f)), 0.18f * Hh);
        Groove(c, bone, Bez(F(0.18f, 0.5f), F(0.28f, 0.42f), F(0.36f, 0.44f), 6), Mathf.Max(1f, 0.5f * S), 0.35f);
        // talus on top of it, its dome under the ankle joint
        var tal = c.Shape().Ellipse(F(0.37f, 0.62f), 0.1f * W, 0.15f * Hh).Capsule(F(0.38f, 0.58f), F(0.5f, 0.56f), 0.1f * Hh, 0.08f * Hh);
        c.Fill(bone, tal, T.Bone, Bt, default, 0.1f * Hh);
        c.Fill(bone, c.Shape().Ellipse(F(0.36f, 0.72f), 0.07f * W, 0.06f * Hh), T.Cartilage, CartilageMat);
        Hole(c, bone, F(0.3f, 0.47f), 0.02f * W + 0.4f, 0.03f * Hh + 0.4f);
    }
}
