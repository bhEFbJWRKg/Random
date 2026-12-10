using System.Collections.Generic;
using UnityEngine;

// Each body part put together, outside in: skin, fat, the muscles you see first, the deeper ones, bones, organs,
// and in the chest, belly and head the far wall of the body behind them. Part of Anatomy; StickmanBlood uses it.
public static partial class Anatomy
{
    // A muscle belly between two ends: thin at a, fattest part of the way along, thin at b. bend pushes the middle sideways (pixels)
    public static M Spindle(Ctx c, Vector2 a, Vector2 b, float wa, float wMax, float wb, float peak = 0.45f, float bend = 0f)
    {
        Vector2 dir = (b - a).normalized, side = new Vector2(-dir.y, dir.x);
        var left = new List<Vector2>(); var right = new List<Vector2>();
        const int N = 20;
        for (int i = 0; i <= N; i++)
        {
            float t = i / (float)N;
            float bell = t < peak ? Mathf.Sin(t / peak * Mathf.PI * 0.5f) : Mathf.Cos((t - peak) / (1f - peak) * Mathf.PI * 0.5f);
            float wd = (t < peak ? Mathf.Lerp(wa, wMax, bell) : Mathf.Lerp(wb, wMax, bell)) * 0.5f;
            Vector2 mid = Vector2.LerpUnclamped(a, b, t) + side * (bend * Mathf.Sin(t * Mathf.PI));
            left.Add(mid + side * wd); right.Add(mid - side * wd);
        }
        right.Reverse();
        left.AddRange(right);
        return c.Shape().Poly(left);
    }

    private static void Muscle(Ctx c, Plane pl, M s, Vector2 from, Vector2 to, int tone = 0, float tendonA = 0f, float tendonB = 0f, float fiber = 1f) =>
        c.Fill(pl, s, T.Muscle, MuscleMat(tone, tendonA, tendonB, fiber), Fib.Line(from, to), 2.6f * c.S);

    private static void FanMuscle(Ctx c, Plane pl, M s, Vector2 rim, Vector2 apex, int tone = 0, float tendon = 0f) =>
        c.Fill(pl, s, T.Muscle, MuscleMat(tone, 0f, tendon), Fib.Fan(rim, apex), 2.6f * c.S);

    // A tendon or a flat sheet of it (flat: shaded as a sheet, not a cord)
    private static void Tendon(Ctx c, Plane pl, M s, Vector2 from, Vector2 to, bool flat = false) =>
        c.Fill(pl, s, T.Tendon, TendonMat, Fib.Line(from, to), flat ? c.W : 0f);

    private static void Vein(Ctx c, Plane fat, IList<Vector2> path, float wd) =>
        c.Fill(fat, c.Shape().Stroke(path, wd, wd * 0.8f), T.Vessel, VesselMat(false));

    // Skin and the fat right under it (returns the fat, for veins)
    private static Plane SkinFat(Ctx c)
    {
        M all = Body(c);
        c.Fill(c.Add(), all.Copy(), T.Skin, Skin);
        Plane fat = c.Add();
        c.Fill(fat, all.Copy(), T.Fat, FatMat, default, 1.5f * c.S);
        return fat;
    }

    // Deep muscle wrapped round the bone, filling whatever's left
    private static Plane Deep(Ctx c, Vector2 from, Vector2 to)
    {
        Plane deep = c.Add();
        Muscle(c, deep, Body(c), from, to, 3);
        return deep;
    }

    // ================= Head =================
    private static void PaintHead(Ctx c)
    {
        float R = c.R;
        Vector2 C(float u, float v) => c.C(u, v);
        SkinFat(c);
        Plane sup = c.Add();
        // The scalp's sheet of tendon over the top of the skull, with the forehead and back-of-head muscles in it
        var galea = c.Shape().Ellipse(C(-0.06f, 0.26f), 0.9f * R, 0.76f * R, -6f).Cut(c.Shape().Poly(new[] { C(0.2f, 0.2f), C(1f, 0.2f), C(1f, -1f), C(-1f, -1f), C(-1f, -0.1f), C(-0.5f, -0.15f) }));
        Tendon(c, sup, galea, C(0f, 0.9f), C(0f, 0.1f), true);
        Muscle(c, sup, c.Shape().Blob(new[] { C(0.4f, 0.72f), C(0.72f, 0.56f), C(0.86f, 0.34f), C(0.66f, 0.3f), C(0.44f, 0.38f) }), C(0.6f, 0.75f), C(0.7f, 0.3f), 2, 0.3f);
        Muscle(c, sup, c.Shape().Blob(new[] { C(-0.62f, 0.5f), C(-0.42f, 0.36f), C(-0.5f, 0.04f), C(-0.82f, 0.06f), C(-0.86f, 0.32f) }), C(-0.6f, 0.55f), C(-0.65f, 0.05f), 2, 0.3f);
        // Temporalis: a fan over the temple, down under the cheekbone to the jaw
        FanMuscle(c, sup, c.Shape().Blob(new[] { C(0.32f, 0.46f), C(-0.06f, 0.58f), C(-0.44f, 0.34f), C(-0.4f, 0.0f), C(0.06f, -0.12f), C(0.3f, 0.08f) }), C(-0.1f, 0.55f), C(0.2f, -0.22f), 0, 0.12f);
        // Masseter: the thick chewing muscle from the cheekbone to the angle of the jaw
        Muscle(c, sup, c.Shape().Poly(new[] { C(0.44f, -0.06f), C(0.0f, -0.06f), C(0.0f, -0.4f), C(0.08f, -0.68f), C(0.42f, -0.66f), C(0.46f, -0.3f) }), C(0.3f, -0.04f), C(0.18f, -0.7f), 1, 0.1f, 0.1f);
        // Around the mouth, the cheek, the smile muscle
        Muscle(c, sup, c.Shape().Ellipse(C(0.6f, -0.42f), 0.2f * R, 0.17f * R), C(0.4f, -0.42f), C(0.8f, -0.42f), 2);
        FanMuscle(c, sup, c.Shape().Ellipse(C(0.8f, -0.46f), 0.13f * R, 0.17f * R), C(0.8f, -0.3f), C(0.86f, -0.46f), 2);
        Muscle(c, sup, Spindle(c, C(0.36f, -0.04f), C(0.74f, -0.34f), 0.08f * R, 0.11f * R, 0.06f * R), C(0.36f, -0.04f), C(0.74f, -0.34f), 0);
        // The ring round the eye, and the eye itself in the middle of it
        var ring = c.Shape().Disc(C(0.55f, 0.13f), 0.3f * R).Cut(c.Shape().Disc(C(0.55f, 0.13f), 0.17f * R));
        FanMuscle(c, sup, ring, C(0.55f, 0.43f), C(0.55f, 0.13f), 2);
        Eye(c, sup, C(0.56f, 0.12f), 0.17f * R, Hex(0x6A4428));
        // Neck: the strap from behind the ear down to the front of the neck, and the top of the trapezius behind it
        Muscle(c, sup, Spindle(c, C(-0.32f, -0.36f), C(0.34f, -1.05f), 0.16f * R, 0.26f * R, 0.2f * R), C(-0.32f, -0.36f), C(0.34f, -1.05f), 1, 0.12f);
        Muscle(c, sup, c.Shape().Poly(new[] { C(-0.95f, -0.2f), C(-0.55f, -0.42f), C(-0.42f, -1f), C(-1f, -1f) }), C(-0.7f, -0.3f), C(-0.6f, -1f), 1);

        Plane bone = c.Add(), dura = c.Add(), inside = c.Add(), far = c.Add();
        // Deep neck muscle round the top of the spine
        Muscle(c, bone, c.Shape().Ellipse(C(-0.16f, -0.78f), 0.5f * R, 0.3f * R), C(-0.16f, -0.5f), C(-0.16f, -1f), 3);
        Skull(c, bone, far);
        // The tough lining round the brain, then the brain: cerebrum, cerebellum, the stem
        var vault = c.Shape().Ellipse(C(-0.06f, 0.2f), 0.74f * R, 0.62f * R, -6f).Disc(C(-0.48f, -0.02f), 0.31f * R).Ellipse(C(0.36f, 0.3f), 0.35f * R, 0.31f * R);
        c.Fill(dura, vault.Copy(), T.Dura, DuraMat, default, 2f * c.S);
        var cere = c.Shape().Ellipse(C(-0.06f, 0.24f), 0.7f * R, 0.56f * R, -6f).Ellipse(C(0.34f, 0.3f), 0.32f * R, 0.28f * R).Ellipse(C(0.08f, -0.02f), 0.4f * R, 0.2f * R, 8f);
        Brain(c, inside, cere, C(0.22f, 0.08f), C(-0.32f, 0.22f), C(-0.42f, -0.16f), 0.24f * R, C(-0.14f, -0.08f), C(-0.12f, -0.46f), 0.14f * R);
        // Behind the eye: fat in the socket. In the mouth: the tongue behind the teeth. The nose: its dark hollow
        c.Fill(dura, c.Shape().Disc(C(0.53f, 0.12f), 0.18f * R), T.Fat, FatMat);
        Tongue(c, inside, C(0.74f, -0.5f), C(0.22f, -0.5f), 0.14f * R);
        c.Fill(inside, c.Shape().Ellipse(C(0.66f, -0.06f), 0.16f * R, 0.1f * R), T.Cavity, CavityMat);
    }

    // ================= Chest and belly =================
    private sealed class Trunk { public Plane fat, sup, deep, bone, organ, organ2, far; }

    private static Trunk TrunkPlanes(Ctx c)
    {
        var t = new Trunk();
        t.fat = SkinFat(c);
        t.sup = c.Add(); t.deep = c.Add(); t.bone = c.Add(); t.organ = c.Add(); t.organ2 = c.Add(); t.far = c.Add();
        return t;
    }

    private static void PaintChest(Ctx c, float unusedA, float unusedB) => Chest(c, TrunkPlanes(c), false);

    // No separate pelvis: the chest in the top of the torso, the belly and hips below
    private static void PaintTorsoFull(Ctx c)
    {
        Trunk P = TrunkPlanes(c);
        float split = c.by0 + c.H * 0.42f;
        float r = c.JR;
        c.clip = c.Shape().Poly(new[] { new Vector2(-1f, split), new Vector2(c.w + 1f, split), new Vector2(c.w + 1f, c.h + 1f), new Vector2(-1f, c.h + 1f) });
        c.fy0 = split + (c.by1 + 1 - r - split) * 0.42f; c.fy1 = c.by1 + 1 - r;
        Chest(c, P, true);
        c.clip = c.Shape().Poly(new[] { new Vector2(-1f, -1f), new Vector2(c.w + 1f, -1f), new Vector2(c.w + 1f, split), new Vector2(-1f, split) });
        c.fy0 = c.by0 + r; c.fy1 = c.fy0 + (split - c.fy0) / 1.6f;
        Abdomen(c, P);
        c.clip = null; c.fy0 = float.NaN;
    }

    private static void Chest(Ctx c, Trunk P, bool full)
    {
        float W = c.W;
        // --- the muscles you see first ---
        FanMuscle(c, P.sup, c.Shape().Blob(new[] { c.J(0.02f, 0.78f), c.J(0.26f, 0.86f), c.J(0.5f, 0.84f), c.J(0.56f, 0.56f), c.J(0.44f, 0.0f), c.J(0.3f, -0.5f), c.J(0.0f, -0.5f) }),
                  c.J(0.12f, -0.3f), c.J(0.52f, 0.86f), 1, 0.12f);                              // latissimus dorsi, the wide back muscle
        for (int k = 0; k < 5; k++)                                                              // serratus anterior: fingers along the ribs
            Muscle(c, P.sup, Spindle(c, c.J(0.5f, 0.8f - k * 0.11f), c.J(0.74f + 0.02f * k, 0.6f - k * 0.17f), 0.06f * W, 0.13f * W, 0.07f * W, 0.5f),
                   c.J(0.5f, 0.8f - k * 0.11f), c.J(0.76f, 0.6f - k * 0.17f), 2, 0.25f);
        Muscle(c, P.sup, c.Shape().Blob(new[] { c.J(0.52f, 0.36f), c.J(0.86f, 0.3f), c.J(0.98f, -0.1f), c.J(0.92f, -0.52f), c.J(0.44f, -0.52f), c.J(0.46f, 0.06f) }),
               c.J(0.44f, 0.36f), c.J(0.96f, -0.5f), 0);                                         // external oblique
        Muscle(c, P.sup, c.Shape().Poly(new[] { c.J(0.85f, 0.38f), c.J(1.02f, 0.38f), c.J(1.02f, -0.55f), c.J(0.86f, -0.55f) }), c.J(0.93f, 0.38f), c.J(0.93f, -0.55f), 2);   // top of the six-pack
        Tint(c, P.sup, c.Shape().Stroke(new[] { c.J(0.84f, -0.02f), c.J(1.02f, 0.0f) }, 0.04f * W + 0.5f, 0.04f * W + 0.5f), Hex(0xE2DCD0), 0.85f, T.Muscle);
        FanMuscle(c, P.sup, c.Shape().Blob(new[] { c.J(0.97f, 1.34f), c.J(1.0f, 0.62f), c.J(0.86f, 0.44f), c.J(0.62f, 0.68f), c.J(0.5f, 0.98f), c.J(0.62f, 1.22f) }),
                  c.J(0.96f, 0.9f), c.J(0.5f, 0.96f), 0, 0.12f);                                 // pectoralis major
        FanMuscle(c, P.sup, c.Shape().Blob(new[] { c.J(0.02f, 1.5f), c.J(0.46f, 1.5f), c.J(0.58f, 1.32f), c.J(0.3f, 1.08f), c.J(0.02f, 0.86f) }),
                  c.J(0.05f, 1.05f), c.J(0.55f, 1.32f), 1, 0.1f);                                // trapezius
        Clavicle(c, P.sup, 1.36f);

        // --- deeper: the long muscles beside the spine, the shoulder blade on the back of the ribs ---
        Muscle(c, P.deep, c.Shape().Poly(new[] { c.J(0.02f, 1.5f), c.J(0.3f, 1.5f), c.J(0.32f, -0.55f), c.J(0.02f, -0.55f) }), c.J(0.16f, 1.5f), c.J(0.16f, -0.55f), 3);
        Scapula(c, P.deep);

        // --- the cage: ribs, cartilage, breastbone, and the spine ---
        RibCage(c, P.bone, P.far, 1.34f, -0.5f);
        ThoracicSpine(c, P.bone, 1.5f, -0.55f, 12);

        // --- inside: the lung over everything, the heart showing below its front edge, the diaphragm, the liver under it ---
        var lung = c.Shape().Blob(new[] { c.J(0.42f, 1.36f), c.J(0.66f, 1.28f), c.J(0.86f, 1.0f), c.J(0.86f, 0.62f), c.J(0.66f, 0.34f),
                                          c.J(0.42f, 0.12f), c.J(0.2f, -0.12f), c.J(0.14f, 0.4f), c.J(0.22f, 1.1f) });
        lung.Cut(c.Shape().Ellipse(c.J(0.82f, 0.42f), 0.2f * W, 0.16f * W * 60f / Mathf.Max(1f, c.L), -30f));
        Heart(c, P.organ, c.J(0.7f, 0.58f), 0.36f * W, -32f);
        Lung(c, P.organ, lung, c.J(0.42f, 1.36f), c.J(0.7f, 0.35f), c.J(0.2f, -0.1f), c.J(0.42f, 0.7f), true);
        var liver = c.Shape().Blob(new[] { c.J(0.98f, 0.3f), c.J(0.72f, 0.44f), c.J(0.42f, 0.2f), c.J(0.2f, -0.18f), c.J(0.22f, -0.5f), c.J(0.6f, -0.55f), c.J(1.0f, -0.4f) });
        Liver(c, P.organ, liver, c.J(0.86f, -0.34f), 0.12f * W);
        Muscle(c, P.organ, c.Shape().Stroke(Bez(c.J(0.98f, 0.34f), c.J(0.62f, 0.62f), c.J(0.16f, -0.22f), 16), 0.05f * W + 1f, 0.05f * W + 1f), c.J(0.98f, 0.34f), c.J(0.16f, -0.22f), 0);   // diaphragm

        // --- behind them: the windpipe and gullet, the big vessels, the stomach and spleen on the far side ---
        c.Fill(P.organ2, c.Shape().Capsule(c.J(0.55f, 1.55f), c.J(0.5f, 0.95f), 0.09f * W, 0.09f * W), T.Cartilage, TracheaMat, Fib.Line(c.J(0.55f, 1.55f), c.J(0.5f, 0.95f)));
        Muscle(c, P.organ2, c.Shape().Capsule(c.J(0.42f, 1.55f), c.J(0.4f, -0.2f), 0.06f * W, 0.07f * W), c.J(0.42f, 1.5f), c.J(0.4f, -0.2f), 2);
        c.Fill(P.organ2, c.Shape().Stroke(new[] { c.J(0.36f, 1.0f), c.J(0.36f, 0.3f), c.J(0.34f, -0.55f) }, 0.12f * W, 0.11f * W), T.Vessel, VesselMat(true));
        c.Fill(P.organ2, c.Shape().Stroke(new[] { c.J(0.56f, 0.3f), c.J(0.5f, -0.55f) }, 0.12f * W, 0.12f * W), T.Vessel, VesselMat(false));
        Heart(c, P.organ2, c.J(0.7f, 0.58f), 0.36f * W, -32f);
        Stomach(c, P.organ2, c.J(0.62f, -0.2f), 0.42f * W);
        Spleen(c, P.organ2, c.J(0.26f, -0.2f), 0.4f * W, 10f);
    }

    private static void PaintAbdomen(Ctx c) => Abdomen(c, TrunkPlanes(c));

    private static void Abdomen(Ctx c, Trunk P)
    {
        float W = c.W;
        // --- outside: the side wall of the belly, the six-pack at the front, the hip muscles ---
        Tendon(c, P.sup, c.Shape().Poly(new[] { c.J(0.0f, 1.8f), c.J(0.22f, 1.8f), c.J(0.2f, 0.92f), c.J(0.0f, 0.86f) }), c.J(0.1f, 1.8f), c.J(0.1f, 0.86f), true);
        Tendon(c, P.sup, c.Shape().Poly(new[] { c.J(0.7f, 1.8f), c.J(0.9f, 1.8f), c.J(0.92f, 0.4f), c.J(0.74f, 0.6f) }), c.J(0.8f, 1.8f), c.J(0.8f, 0.4f), true);
        Muscle(c, P.sup, c.Shape().Blob(new[] { c.J(0.2f, 1.82f), c.J(0.82f, 1.82f), c.J(0.84f, 1.2f), c.J(0.72f, 0.9f), c.J(0.46f, 1.0f), c.J(0.2f, 1.04f) }),
               c.J(0.24f, 1.8f), c.J(0.8f, 0.92f), 0);                                         // external oblique
        var rect = c.Shape().Poly(new[] { c.J(0.86f, 1.82f), c.J(1.02f, 1.82f), c.J(1.02f, -0.5f), c.J(0.88f, -0.5f) });
        Muscle(c, P.sup, rect, c.J(0.94f, 1.82f), c.J(0.94f, -0.5f), 2);                        // rectus abdominis
        foreach (float tt in new[] { 1.5f, 1.05f, 0.62f })                                       // the lines that make the six-pack
            Tint(c, P.sup, c.Shape().Stroke(new[] { c.J(0.86f, tt), c.J(1.02f, tt + 0.03f) }, 0.04f * W + 0.6f, 0.04f * W + 0.6f), Hex(0xE2DCD0), 0.85f, T.Muscle);
        FanMuscle(c, P.sup, c.Shape().Blob(new[] { c.J(0.12f, 0.94f), c.J(0.42f, 1.1f), c.J(0.74f, 0.96f), c.J(0.64f, 0.5f), c.J(0.42f, 0.18f), c.J(0.2f, 0.44f) }),
                  c.J(0.42f, 1.08f), c.J(0.36f, -0.2f), 1, 0.1f);                                // gluteus medius
        Muscle(c, P.sup, Spindle(c, c.J(0.84f, 0.88f), c.J(0.8f, -0.75f), 0.16f * W, 0.22f * W, 0.14f * W, 0.4f), c.J(0.84f, 0.88f), c.J(0.8f, -0.75f), 0, 0.12f);   // tensor
        Muscle(c, P.sup, c.Shape().Blob(new[] { c.J(-0.06f, 0.78f), c.J(0.22f, 0.86f), c.J(0.46f, 0.42f), c.J(0.58f, -0.28f), c.J(0.46f, -0.8f), c.J(0.04f, -0.8f) }),
               c.J(0.05f, 0.72f), c.J(0.56f, -0.5f), 1, 0f, 0.1f);                              // gluteus maximus
        Tendon(c, P.sup, c.Shape().Stroke(new[] { c.J(0.86f, 0.86f), c.J(0.9f, 0.3f), c.J(0.96f, -0.3f) }, 0.05f * W + 0.6f, 0.05f * W + 0.6f), c.J(0.86f, 0.86f), c.J(0.96f, -0.3f));   // inguinal ligament

        // --- the inner wall of muscle holding the guts in, and the muscles down the back ---
        Muscle(c, P.deep, c.Shape().Poly(new[] { c.J(0.34f, 1.82f), c.J(1.02f, 1.82f), c.J(1.02f, -0.3f), c.J(0.6f, 0.3f), c.J(0.4f, 0.9f) }), c.J(0.36f, 0.4f), c.J(1.0f, 1.6f), 1, 0f, 0f, 0.9f);
        Muscle(c, P.deep, c.Shape().Poly(new[] { c.J(0.02f, 1.82f), c.J(0.32f, 1.82f), c.J(0.3f, 0.55f), c.J(0.02f, 0.5f) }), c.J(0.16f, 1.82f), c.J(0.16f, 0.5f), 3);

        // --- bones (and the far wall of the belly behind everything) ---
        Muscle(c, P.far, Body(c), c.J(0.9f, 1.8f), c.J(0.3f, 0.2f), 3);
        LumbarSpine(c, P.bone, 1.82f, 0.62f, 5);
        HipBone(c, P.bone, P.far);

        // --- the guts: coils of small intestine, the colon up the side, the bladder low at the front ---
        float tube = 0.13f * W;
        SmallIntestine(c, P.organ, c.J(0.42f, -0.12f), c.J(0.98f, 1.78f), tube, 7);
        var asc = new List<Vector2> { c.J(0.4f, 0.0f), c.J(0.36f, 0.5f), c.J(0.38f, 1.2f), c.J(0.4f, 1.82f) };
        Colon(c, P.organ, asc, tube * 1.55f);
        c.Fill(P.organ, c.Shape().Ellipse(c.J(0.44f, -0.05f), tube * 1.1f, tube * 0.9f), T.Colon, ColonMat(tube));      // the caecum
        c.Fill(P.organ, c.Shape().Curve(c.J(0.5f, -0.12f), c.J(0.58f, -0.3f), c.J(0.5f, -0.4f), tube * 0.35f, tube * 0.25f), T.Bowel, BowelMat(2));   // appendix
        Bladder(c, P.organ, c.J(0.72f, -0.38f), 0.42f * W);

        // --- behind: the kidney against the back, the big muscle down the front of the spine, rectum, the aorta ---
        Muscle(c, P.organ2, Spindle(c, c.J(0.46f, 1.82f), c.J(0.56f, -0.1f), 0.16f * W, 0.3f * W, 0.2f * W, 0.5f), c.J(0.46f, 1.82f), c.J(0.56f, -0.1f), 0);   // psoas
        Kidney(c, P.organ2, c.J(0.3f, 1.42f), 0.48f * W, -8f);
        Colon(c, P.organ2, new List<Vector2> { c.J(0.3f, 0.62f), c.J(0.26f, 0.2f), c.J(0.24f, -0.45f) }, tube * 1.3f);
        c.Fill(P.organ2, c.Shape().Stroke(new[] { c.J(0.44f, 1.82f), c.J(0.44f, 0.9f), c.J(0.58f, 0.3f) }, 0.12f * W, 0.09f * W), T.Vessel, VesselMat(true));
    }

    // ================= Arms =================
    private static void PaintUpperArm(Ctx c)
    {
        float W = c.W;
        Plane fat = SkinFat(c);
        Vein(c, fat, Bez(c.J(0.86f, 1.05f), c.J(0.9f, 0.5f), c.J(0.84f, -0.1f), 12), 0.07f * W + 0.6f);        // cephalic vein
        Plane sup = c.Add();
        Muscle(c, sup, Spindle(c, c.J(0.2f, 1.2f), c.J(0.32f, -0.04f), 0.36f * W, 0.52f * W, 0.3f * W, 0.42f, -0.03f * W), c.J(0.2f, 1.2f), c.J(0.32f, -0.04f), 1, 0f, 0.3f);   // triceps
        Muscle(c, sup, Spindle(c, c.J(0.62f, 0.62f), c.J(0.62f, -0.06f), 0.2f * W, 0.36f * W, 0.16f * W, 0.5f), c.J(0.62f, 0.62f), c.J(0.62f, -0.06f), 3);             // brachialis
        Muscle(c, sup, Spindle(c, c.J(0.8f, 0.36f), c.J(0.84f, -0.22f), 0.1f * W, 0.22f * W, 0.22f * W, 0.6f), c.J(0.8f, 0.36f), c.J(0.84f, -0.22f), 2);               // brachioradialis
        Muscle(c, sup, Spindle(c, c.J(0.74f, 1.02f), c.J(0.7f, 0.0f), 0.2f * W, 0.46f * W, 0.12f * W, 0.56f, 0.03f * W), c.J(0.74f, 1.02f), c.J(0.7f, 0.0f), 0, 0.1f, 0.24f);   // biceps
        Tendon(c, sup, c.Shape().Stroke(new[] { c.J(0.46f, 0.55f), c.J(0.42f, 0.0f) }, 0.05f * W + 0.6f, 0.04f * W + 0.6f), c.J(0.46f, 0.55f), c.J(0.42f, 0.0f));
        FanMuscle(c, sup, c.Shape().Blob(new[] { c.J(0.04f, 1.22f), c.J(0.3f, 1.44f), c.J(0.7f, 1.44f), c.J(0.98f, 1.22f), c.J(0.76f, 0.76f), c.J(0.57f, 0.48f), c.J(0.4f, 0.72f) }),
                  c.J(0.5f, 1.44f), c.J(0.57f, 0.46f), 2, 0.12f);                              // deltoid
        Plane deep = Deep(c, c.J(0.5f, 1.2f), c.J(0.5f, 0f)), marrow = c.Add(), far = c.Add();
        Humerus(c, deep, marrow, far);
    }

    private static void PaintLowerArm(Ctx c)
    {
        float W = c.W;
        Plane fat = SkinFat(c);
        Vein(c, fat, Bez(c.J(0.84f, 1.1f), c.J(0.92f, 0.5f), c.J(0.74f, 0.0f), 12), 0.06f * W + 0.6f);
        Plane sup = c.Add();
        Muscle(c, sup, Spindle(c, c.J(0.84f, 1.1f), c.J(0.86f, 0.06f), 0.36f * W, 0.42f * W, 0.12f * W, 0.35f), c.J(0.84f, 1.1f), c.J(0.86f, 0.06f), 1, 0f, 0.38f);   // flexors
        Muscle(c, sup, Spindle(c, c.J(0.22f, 1.06f), c.J(0.3f, 0.0f), 0.3f * W, 0.32f * W, 0.1f * W, 0.35f), c.J(0.22f, 1.06f), c.J(0.3f, 0.0f), 1, 0f, 0.42f);       // extensor carpi ulnaris
        Muscle(c, sup, Spindle(c, c.J(0.46f, 1.08f), c.J(0.5f, 0.0f), 0.3f * W, 0.34f * W, 0.12f * W, 0.35f), c.J(0.46f, 1.08f), c.J(0.5f, 0.0f), 0, 0f, 0.45f);      // extensor digitorum
        Muscle(c, sup, Spindle(c, c.J(0.64f, 1.16f), c.J(0.68f, 0.04f), 0.3f * W, 0.34f * W, 0.1f * W, 0.32f), c.J(0.64f, 1.16f), c.J(0.68f, 0.04f), 2, 0f, 0.42f);   // wrist extensors
        Muscle(c, sup, Spindle(c, c.J(0.76f, 1.32f), c.J(0.84f, 0.0f), 0.3f * W, 0.38f * W, 0.1f * W, 0.28f), c.J(0.76f, 1.32f), c.J(0.84f, 0.0f), 0, 0f, 0.46f);     // brachioradialis
        FanMuscle(c, sup, c.Shape().Blob(new[] { c.J(0.08f, 1.16f), c.J(0.32f, 1.24f), c.J(0.36f, 0.86f), c.J(0.2f, 0.92f) }), c.J(0.2f, 1.2f), c.J(0.34f, 0.84f), 2);   // anconeus
        Muscle(c, sup, Spindle(c, c.J(0.38f, 0.52f), c.J(0.8f, 0.04f), 0.12f * W, 0.22f * W, 0.08f * W, 0.4f), c.J(0.38f, 0.52f), c.J(0.8f, 0.04f), 2, 0f, 0.42f);    // the thumb muscles crossing over
        Tendon(c, sup, c.Shape().Capsule(c.J(0.04f, 0.12f), c.J(0.96f, 0.06f), 0.07f * W, 0.07f * W), c.J(0f, 0.12f), c.J(1f, 0.06f), true);                       // the band across the wrist
        Plane deep = Deep(c, c.J(0.5f, 1.2f), c.J(0.5f, 0f)), marrow = c.Add(), far = c.Add();
        RadiusUlna(c, deep, marrow, far);
    }

    private static void PaintHand(Ctx c)
    {
        float R = c.R;
        Vector2 C(float u, float v) => c.C(u, v);
        SkinFat(c);
        Plane sup = c.Add();
        // The back of the hand: tendons running down to the knuckles. The palm side: the thumb's pad, the muscle between thumb and finger
        Muscle(c, sup, c.Shape().Blob(new[] { C(-0.7f, 0.3f), C(-0.36f, 0.32f), C(-0.24f, -0.42f), C(-0.62f, -0.3f) }), C(-0.5f, 0.3f), C(-0.4f, -0.4f), 2);
        Muscle(c, sup, c.Shape().Blob(new[] { C(0.22f, 0.36f), C(0.62f, 0.2f), C(0.74f, -0.14f), C(0.4f, -0.06f), C(0.2f, 0.1f) }), C(0.22f, 0.3f), C(0.7f, -0.1f), 0);
        Muscle(c, sup, Spindle(c, C(0.08f, 0.16f), C(0.48f, -0.32f), 0.12f * R, 0.24f * R, 0.1f * R), C(0.08f, 0.16f), C(0.48f, -0.32f), 2);
        for (int k = 0; k < 3; k++)
            Tendon(c, sup, c.Shape().Stroke(new[] { C(-0.3f + k * 0.12f, 0.6f), C(-0.16f + k * 0.12f, -0.1f), C(0.0f + k * 0.1f, -0.56f) }, 0.07f * R + 0.6f, 0.06f * R + 0.6f), C(0f, 0.6f), C(0f, -0.56f));
        // the flexor tendons along the curled fingers
        Tendon(c, sup, c.Shape().Stroke(Bez(C(0.2f, -0.62f), C(0.7f, -0.62f), C(0.66f, -0.14f), 10), 0.08f * R + 0.6f, 0.07f * R + 0.6f), C(0.2f, -0.6f), C(0.66f, -0.14f));
        Plane deep = Deep(c, C(0f, 0.6f), C(0f, -0.6f));
        HandBones(c, deep);
    }

    // ================= Legs =================
    private static void PaintThigh(Ctx c)
    {
        float W = c.W;
        SkinFat(c);
        Plane sup = c.Add();
        Muscle(c, sup, Spindle(c, c.J(0.16f, 1.12f), c.J(0.3f, -0.04f), 0.4f * W, 0.46f * W, 0.12f * W, 0.35f, -0.04f * W), c.J(0.16f, 1.1f), c.J(0.3f, -0.04f), 1, 0f, 0.28f);   // hamstring
        var vl = c.Shape().Blob(new[] { c.J(0.32f, 0.92f), c.J(0.62f, 0.86f), c.J(0.84f, 0.55f), c.J(0.8f, 0.16f), c.J(0.62f, 0.03f), c.J(0.42f, 0.1f), c.J(0.3f, 0.4f) });
        Muscle(c, sup, vl, c.J(0.4f, 0.95f), c.J(0.7f, 0.02f), 2, 0f, 0.14f);                    // vastus lateralis
        Muscle(c, sup, Spindle(c, c.J(0.8f, 1.12f), c.J(0.86f, 0.12f), 0.16f * W, 0.36f * W, 0.16f * W, 0.42f, 0.03f * W), c.J(0.8f, 1.1f), c.J(0.86f, 0.1f), 0, 0.08f, 0.2f);   // rectus femoris
        FanMuscle(c, sup, c.Shape().Blob(new[] { c.J(-0.05f, 1.25f), c.J(0.38f, 1.25f), c.J(0.5f, 0.9f), c.J(0.3f, 0.74f), c.J(0.02f, 0.85f) }), c.J(0.1f, 1.25f), c.J(0.48f, 0.75f), 1, 0.15f);   // gluteus maximus
        Muscle(c, sup, Spindle(c, c.J(0.82f, 1.2f), c.J(0.55f, 0.74f), 0.3f * W, 0.34f * W, 0.12f * W, 0.35f), c.J(0.8f, 1.2f), c.J(0.55f, 0.74f), 0, 0f, 0.3f);   // tensor
        Tendon(c, sup, Spindle(c, c.J(0.46f, 0.8f), c.J(0.52f, -0.06f), 0.3f * W, 0.17f * W, 0.13f * W, 0.2f, 0.02f * W), c.J(0.46f, 0.8f), c.J(0.52f, -0.06f), true);   // iliotibial band
        Tendon(c, sup, Spindle(c, c.J(0.86f, 0.22f), c.J(0.9f, -0.18f), 0.18f * W, 0.26f * W, 0.18f * W, 0.4f), c.J(0.86f, 0.22f), c.J(0.9f, -0.18f));   // quadriceps tendon
        Plane deep = Deep(c, c.J(0.5f, 1.2f), c.J(0.5f, 0f));
        c.Fill(deep, c.Shape().Ellipse(c.J(0.5f, -0.02f), 0.6f * W, 0.32f * W), T.Tendon, FasciaMat);   // the knee's capsule
        Plane marrow = c.Add(), far = c.Add();
        Femur(c, deep, marrow, far);
    }

    private static void PaintShin(Ctx c)
    {
        float W = c.W;
        Plane fat = SkinFat(c);
        Vein(c, fat, Bez(c.J(0.1f, 0.9f), c.J(0.06f, 0.5f), c.J(0.2f, 0.0f), 12), 0.06f * W + 0.6f);       // small saphenous vein
        Plane sup = c.Add();
        Muscle(c, sup, Spindle(c, c.J(0.3f, 0.86f), c.J(0.22f, 0.2f), 0.3f * W, 0.44f * W, 0.2f * W, 0.55f), c.J(0.3f, 0.86f), c.J(0.22f, 0.2f), 1);                    // soleus
        Tendon(c, sup, Spindle(c, c.J(0.2f, 0.56f), c.J(0.14f, -0.1f), 0.3f * W, 0.22f * W, 0.2f * W, 0.2f), c.J(0.2f, 0.56f), c.J(0.14f, -0.1f));                     // Achilles tendon
        Muscle(c, sup, Spindle(c, c.J(0.18f, 1.12f), c.J(0.2f, 0.42f), 0.34f * W, 0.52f * W, 0.24f * W, 0.32f, -0.04f * W), c.J(0.18f, 1.12f), c.J(0.2f, 0.42f), 0, 0.1f, 0.22f);   // gastrocnemius
        Muscle(c, sup, Spindle(c, c.J(0.42f, 0.56f), c.J(0.36f, 0.04f), 0.12f * W, 0.24f * W, 0.08f * W, 0.45f), c.J(0.42f, 0.56f), c.J(0.36f, 0.04f), 2, 0f, 0.3f);  // peroneus brevis
        Muscle(c, sup, Spindle(c, c.J(0.4f, 1.02f), c.J(0.38f, 0.3f), 0.24f * W, 0.3f * W, 0.1f * W, 0.3f), c.J(0.4f, 1.02f), c.J(0.38f, 0.3f), 0, 0f, 0.35f);         // peroneus longus
        Tendon(c, sup, c.Shape().Stroke(new[] { c.J(0.38f, 0.32f), c.J(0.31f, 0.0f), c.J(0.34f, -0.22f) }, 0.07f * W + 0.6f, 0.06f * W + 0.6f), c.J(0.38f, 0.32f), c.J(0.34f, -0.22f));
        Muscle(c, sup, Spindle(c, c.J(0.56f, 0.96f), c.J(0.62f, 0.04f), 0.2f * W, 0.26f * W, 0.08f * W, 0.35f), c.J(0.56f, 0.96f), c.J(0.62f, 0.04f), 2, 0f, 0.42f);   // extensor digitorum longus
        Muscle(c, sup, Spindle(c, c.J(0.7f, 0.96f), c.J(0.78f, 0.0f), 0.24f * W, 0.32f * W, 0.1f * W, 0.32f), c.J(0.7f, 0.96f), c.J(0.78f, 0.0f), 0, 0f, 0.45f);      // tibialis anterior
        Tendon(c, sup, c.Shape().Capsule(c.J(0.44f, 0.16f), c.J(0.92f, 0.12f), 0.06f * W, 0.06f * W), c.J(0.44f, 0.16f), c.J(0.92f, 0.12f), true);                  // retinaculum
        Tendon(c, sup, Spindle(c, c.J(0.86f, 1.24f), c.J(0.8f, 0.86f), 0.26f * W, 0.22f * W, 0.16f * W, 0.3f), c.J(0.86f, 1.24f), c.J(0.8f, 0.86f));                  // the kneecap's tendon
        Plane deep = Deep(c, c.J(0.5f, 1.2f), c.J(0.5f, 0f)), marrow = c.Add(), far = c.Add();
        TibiaFibula(c, deep, marrow, far);
    }

    private static void PaintFoot(Ctx c)
    {
        float W = c.W, Hh = c.H;
        Vector2 F(float u, float v) => c.B(u, v);
        SkinFat(c);
        Plane sup = c.Add();
        Muscle(c, sup, Spindle(c, F(0.1f, 0.14f), F(0.8f, 0.12f), 0.18f * Hh, 0.26f * Hh, 0.1f * Hh, 0.4f), F(0.1f, 0.14f), F(0.8f, 0.12f), 0, 0f, 0.2f);          // along the outside of the sole
        Muscle(c, sup, c.Shape().Blob(new[] { F(0.42f, 0.56f), F(0.62f, 0.62f), F(0.7f, 0.46f), F(0.5f, 0.42f) }), F(0.42f, 0.56f), F(0.7f, 0.44f), 2);            // the short toe extensor
        for (int k = 0; k < 3; k++)
            Tendon(c, sup, c.Shape().Stroke(new[] { F(0.48f, 0.86f - k * 0.04f), F(0.72f, 0.56f - k * 0.05f), F(0.96f, 0.34f - k * 0.03f) }, 0.06f * Hh + 0.6f, 0.05f * Hh + 0.6f), F(0.48f, 0.86f), F(0.96f, 0.34f));
        Tendon(c, sup, c.Shape().Stroke(Bez(F(0.3f, 1.0f), F(0.32f, 0.3f), F(0.58f, 0.16f), 10), 0.08f * Hh + 0.6f, 0.07f * Hh + 0.6f), F(0.3f, 1f), F(0.58f, 0.16f));   // peroneal tendons
        Tendon(c, sup, Spindle(c, F(0.13f, 1.0f), F(0.07f, 0.5f), 0.22f * Hh, 0.24f * Hh, 0.24f * Hh, 0.5f), F(0.13f, 1f), F(0.07f, 0.5f));                     // Achilles going into the heel
        Plane deep = Deep(c, F(0.1f, 0.5f), F(0.9f, 0.3f));
        c.Fill(deep, c.Shape().Ellipse(F(0.18f, 0.06f), 0.16f * W, 0.14f * Hh), T.Fat, FatMat);                                                                // the heel's pad of fat
        FootBones(c, deep);
    }
}
