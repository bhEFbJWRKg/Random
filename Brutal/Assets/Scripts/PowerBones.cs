// BONE BLADES: bone swords out of the forearms, spines on the back, bone armour plates, extra bone arms.
// E blades out/in, F slash, Z spines (Spines II), X extra arms (Ossuary).
// Everything he grows is modelled bone (BoneModels.cs), white to light grey, and you can see every level:
//  Blades: one blade, then both arms, then longer and heavier with a spur at the elbow, then a jagged bone-saw edge.
//  Spines: a row of spines down his back and horns on his shoulders; Spines II makes them bigger, adds two more rows,
//          and Z is the porcupine: spikes burst out all over him and all fly off at once (10 s rest).
//  Plating: separate plates over his muscles like the Armored Titan, with gaps between them at the seams, the joints
//          and the face. I: chest, stomach, back, hips. II: arms and legs too, thicker and greyer. III: hands, feet
//          and a helmet, thickest. A hit on a plate does less and chips it; a hit in a gap hurts as normal (the weak
//          spots). A plate that takes enough breaks off in chips and grows back. A blade on a plate can't take a limb.
//  Ossuary: two skeletal arms from his upper back, poised like a mantis, that stab at whatever comes close (10 s, then
//          a 15 s rest).
using System.Collections.Generic;
using UnityEngine;

public class PowerBones : PowerBehaviour, IDamageFilter, IBulletProof, IArmour
{
    public override string Id => "bones";
    static readonly Color BoneCol = new Color(0.92f, 0.9f, 0.85f, 1f);
    bool out_, ossuary;
    float bladeHp = 100f, regrowAt = -1f, bladeGrow, armsGrow, spineGrow = 1f;
    float slashT = -1f; int slashSide = 1; bool slashHit;
    float spineT, armsT;
    Cooldown dartCd, ossCd; float ossUntil;
    HumanHealth hp_;
    HumanHealth Health => hp_ != null ? hp_ : hp_ = GetComponent<HumanHealth>();
    static readonly Collider[] cols = new Collider[16];

    float BladeLen => A >= 3 ? 0.7f : A >= 2 ? 0.62f : 0.42f;
    bool BladesUp => out_ && regrowAt < 0f;

    protected override void End()
    {
        out_ = false; ossuary = false; quillT = -1f; quills.Clear(); motion.aimL = motion.aimR = false; slashT = -1f;
        bladeGrow = 0f; armsGrow = 0f; spineGrow = 1f;
        body.SetFx(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0));
        ClearArmour();
    }

    protected override bool HasPunch => !BladesUp;

    protected override void Tick(float dt)
    {
        if (Tap(K.eKey)) out_ = !out_;
        // Ossuary: the extra arms last 10 s (X again pulls them in early), then rest 15 s
        if (Tap(K.xKey) && Cap)
        {
            if (ossuary) { ossuary = false; ossCd.Use(15f); }
            else if (ossCd.Ok) { ossuary = true; ossUntil = Time.time + 10f; }
        }
        if (ossuary && Time.time > ossUntil) { ossuary = false; ossCd.Use(15f); }
        if (regrowAt >= 0f && Time.time >= regrowAt) { regrowAt = -1f; bladeHp = 100f; }
        bladeGrow = Mathf.MoveTowards(bladeGrow, BladesUp ? 1f : 0f, dt / 0.18f);
        armsGrow = Mathf.MoveTowards(armsGrow, ossuary && Cap ? 1f : 0f, dt / 0.3f);
        if (spineGrow < 1f) { spineGrow = Mathf.MoveTowards(spineGrow, 1f, dt / 0.8f); SpinesDirty(); }

        // F with the blades out: a slash, each arm in turn (Blades I)
        if (BladesUp && bladeGrow > 0.9f && slashT < 0f && Tap(K.fKey))
        {
            slashSide = A >= 1 ? -slashSide : 1;
            if (motion.HandBusy(slashSide) && A >= 1) slashSide = -slashSide;   // (a hand holding a weapon can't slash)
            if (!motion.HandBusy(slashSide)) { slashT = 0f; slashHit = false; }
        }
        if (slashT >= 0f)
        {
            slashT += dt;
            if (slashSide > 0) motion.aimR = slashT < 0.3f; else motion.aimL = slashT < 0.3f;
            var hand = body[slashSide > 0 ? Bone.HandR : Bone.HandL];
            if (!hand.severed && hand.rb != null && slashT < 0.12f) hand.rb.AddForce((AimDir + Vector3.up * -0.3f) * 70f, ForceMode.Acceleration);
            if (!slashHit && slashT > 0.05f && slashT < 0.3f) slashHit = BladeHit(slashSide);
            if (slashT > 0.45f) { slashT = -1f; motion.aimL = motion.aimR = false; }
        }

        // Spines II, porcupine: Z and bone spikes burst out all over him, then all fly off at once, straight out from
        // where they grew, in every direction. Rests 10 s.
        if (AS >= 2 && Tap(K.zKey) && dartCd.Ok && quillT < 0f) { dartCd.Use(10f); Quills(); }
        TickQuills(dt);

        // Spines I: anyone pressed against him gets cut
        spineT -= dt;
        if (AS >= 1 && spineGrow > 0.6f && spineT <= 0f)
        {
            spineT = 0.3f;
            PowerFx.Near(Centre, 0.45f, body);
            foreach (var hb in PowerFx.People) { var p = PowerFx.Nearest(hb, Centre); if (p != null) PowerFx.Damage(p, p.t.position, (p.t.position - Centre).normalized, 0.4f); }
        }

        Ossuary(dt);
        Armour(dt);
        Draw();
    }

    // the blade's edge, from the wrist out past the hand
    void BladeLine(int side, out Vector3 a, out Vector3 b)
    {
        var lower = body[side > 0 ? Bone.LowerArmR : Bone.LowerArmL];
        var hand = body[side > 0 ? Bone.HandR : Bone.HandL];
        Vector3 wrist = hand.severed ? lower.t.position : hand.t.position;
        Vector3 dir = (wrist - lower.t.position).normalized;
        a = wrist - dir * 0.05f; b = wrist + dir * BladeLen * body.Size;
    }

    bool BladeHit(int side)
    {
        BladeLine(side, out var a, out var b);
        for (int s = 1; s <= 3; s++)
        {
            Vector3 at = Vector3.Lerp(a, b, s / 3f);
            int n = Physics.OverlapSphereNonAlloc(at, 0.09f, cols, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = cols[i];
                if (HumanBody.BodyOf(c) == body) continue;
                var part = HumanBody.PartOf(c);
                if (part != null) { Strike(part, c.ClosestPoint(at), AimDir); Chip(8f, side); return true; }
            }
        }
        return false;
    }

    // one blade hit on a person
    void Strike(BonePart part, Vector3 at, Vector3 dir)
    {
        if (A >= 2 && !part.IsTorso && part.id != Bone.Head) { PowerFx.Detach(part, at, dir, A >= 3 ? 1.3f : 1f); return; }
        PowerFx.Damage(part, at, dir, A >= 3 ? 1.6f : A >= 2 ? 1.2f : 0.8f);
        if (A >= 3 && !part.IsTorso && part.id != Bone.Head)
        {
            var h = part.t.GetComponentInParent<HumanHealth>(); if (h != null) h.Break(part);
        }
    }

    void Chip(float amount, int side)
    {
        if (BS >= 2) return;                      // Marrow II: never break
        bladeHp -= amount;
        if (bladeHp > 0f) return;
        regrowAt = Time.time + (BS >= 1 ? 2f : 10f);
        BladeLine(side, out var a, out var b);
        BoneShapes.Shards(Vector3.Lerp(a, b, 0.6f), AimDir, 8, 0.03f * body.Size);
        bladeGrow = 0f;
    }

    void DartHit(RaycastHit h, PowerFx.Shot s)
    {
        Vector3 d = s.vel.normalized;
        if (HumanBody.PartOf(h.collider) != null) { HumanDamage.Shoot(h.point - d * 0.08f, d, 0.35f, 0.4f); return; }
    }

    // ---- the porcupine
    struct Quill { public BonePart part; public Vector3 local, dir; }   // where on him (his part's space) and which way out
    readonly List<Quill> quills = new List<Quill>();
    float quillT = -1f;
    const float QuillGrow = 0.22f, QuillHold = 0.12f;

    void Quills()
    {
        quills.Clear();
        foreach (var p in body.parts)
        {
            if (p == null || p.severed || p.gone || p.t == null) continue;
            int n = p.id == Bone.Chest ? 7 : p.IsTorso ? 4 : p.id == Bone.Head ? 3 : p.id == Bone.HandL || p.id == Bone.HandR || p.id == Bone.FootL || p.id == Bone.FootR ? 0 : 2;
            Vector3 axis = (p.b - p.a).sqrMagnitude > 1e-6f ? (p.b - p.a).normalized : Vector3.up;
            for (int i = 0; i < n; i++)
            {
                // a random way out, round the part (not along it), a little towards its far end
                Vector3 r = Vector3.ProjectOnPlane(Random.onUnitSphere, axis).normalized;
                if (r.sqrMagnitude < 0.5f) r = Vector3.Cross(axis, Vector3.right).normalized;
                Vector3 dir = (r + axis * Random.Range(-0.2f, 0.35f)).normalized;
                Vector3 at = Vector3.Lerp(p.a, p.b, Random.Range(0.15f, 0.85f));
                if (p.id == Bone.Head) { dir = (Random.onUnitSphere + Vector3.up * 0.6f).normalized; at = p.a + Vector3.up * 12.6f * HumanBody.P; }
                quills.Add(new Quill { part = p, local = at + dir * p.radius * 0.8f, dir = dir });
            }
        }
        quillT = 0f;
        spineGrow = 0f; SpinesDirty();          // the spines on his back go too
    }

    void TickQuills(float dt)
    {
        if (quillT < 0f) return;
        quillT += dt;
        if (quillT < QuillGrow + QuillHold)
        {
            // bursting out of him
            float g = BoneShapes.SS(0f, 1f, Mathf.Min(1f, quillT / QuillGrow));
            foreach (var q in quills)
            {
                if (q.part.severed || q.part.gone) continue;
                Vector3 at = q.part.t.TransformPoint(q.local), dir = q.part.t.TransformDirection(q.dir);
                BoneShapes.Draw(BoneShapes.Horn, Matrix4x4.TRS(at - dir * 0.02f, Quaternion.FromToRotation(Vector3.up, dir), Vector3.one * 0.13f * body.Size * g));
            }
            return;
        }
        // all of them, at once
        foreach (var q in quills)
        {
            if (q.part.severed || q.part.gone) continue;
            Vector3 at = q.part.t.TransformPoint(q.local), dir = q.part.t.TransformDirection(q.dir);
            var dart = PowerFx.NewShot();
            dart.pos = at + dir * 0.08f * body.Size; dart.vel = dir * 38f + Velocity; dart.radius = 0.025f; dart.gravity = 0.15f;
            dart.life = 1.5f; dart.col = BoneCol; dart.owner = body; dart.hit = DartHit; dart.draw = DrawDart;
            PowerFx.Fire(dart);
        }
        if (HumanCamera.Main != null) HumanCamera.Main.Shake(0.12f, Centre);
        quills.Clear(); quillT = -1f;
    }

    void DrawDart(PowerFx.Shot s)
    {
        Vector3 d = s.vel.sqrMagnitude > 0.01f ? s.vel.normalized : Vector3.forward;
        BoneShapes.Draw(BoneShapes.Dart, Matrix4x4.TRS(s.pos - d * 0.08f, Quaternion.FromToRotation(Vector3.up, d), Vector3.one * 0.16f));
    }

    // ------------------------------------------------------------------ Ossuary: two extra arms
    // From his upper back, over his shoulders, held up and forward like a mantis's. Each is a long upper bone, a
    // forearm of two thin bones side by side, and a blade. When someone comes close the arm on their side stabs at
    // them (a fast lunge, the hit, then back), the two taking turns.
    class Arm { public float t = -1f; public BonePart target; public Vector3 at; public bool hit; }
    readonly Arm[] arms = { new Arm(), new Arm() };
    const float L1 = 0.34f, Fore = 0.28f, BladeL = 0.36f, Lunge = 0.12f, Back = 0.2f;

    Vector3 Shoulder(int side) => Chest.t.TransformPoint(new Vector3(side * 0.09f, 17f * HumanBody.P, -0.085f));
    Vector3 Idle(int side)
    {
        float sway = Mathf.Sin(Time.time * 2.3f + side) * 0.05f;
        return Centre + (Chest.t.up * (0.3f + sway) + Chest.t.forward * 0.45f + Chest.t.right * side * 0.36f) * body.Size;
    }

    void Ossuary(float dt)
    {
        armsT -= dt;
        if (armsGrow > 0.95f && armsT <= 0f)
        {
            armsT = 0.15f;
            PowerFx.Near(Centre, 1.5f * body.Size, body);
            BonePart best = null; float bd = float.MaxValue;
            foreach (var hb in PowerFx.People) { var p = PowerFx.Nearest(hb, Centre); if (p != null) { float d = (p.t.position - Centre).sqrMagnitude; if (d < bd) { bd = d; best = p; } } }
            if (best != null)
            {
                Vector3 at = best.t.position;
                int side = Vector3.Dot(at - Centre, Chest.t.right) >= 0f ? 1 : -1;
                var arm = arms[side > 0 ? 1 : 0];
                if (arm.t >= 0f) { side = -side; arm = arms[side > 0 ? 1 : 0]; }
                if (arm.t < 0f) { arm.t = 0f; arm.target = best; arm.at = at; arm.hit = false; }
            }
        }
        for (int i = 0; i < 2; i++)
        {
            var arm = arms[i];
            if (arm.t < 0f) continue;
            arm.t += dt;
            if (arm.target != null && !arm.target.gone) arm.at = arm.target.t.position;
            if (!arm.hit && arm.t >= Lunge)
            {
                arm.hit = true;
                Vector3 dir = (arm.at - Shoulder(i == 1 ? 1 : -1)).normalized;
                if ((arm.at - Shoulder(i == 1 ? 1 : -1)).magnitude < (L1 + Fore + BladeL + 0.15f) * body.Size)
                {
                    if (arm.target != null && !arm.target.gone) Strike(arm.target, arm.at, dir);
                }
            }
            if (arm.t >= Lunge + Back) { arm.t = -1f; arm.target = null; }
        }
    }

    void DrawArms()
    {
        if (armsGrow <= 0.01f) return;
        float s = body.Size * armsGrow;
        for (int i = 0; i < 2; i++)
        {
            int side = i == 1 ? 1 : -1;
            var arm = arms[i];
            Vector3 S = Shoulder(side), tip = Idle(side);
            if (arm.t >= 0f)
            {
                float k = arm.t < Lunge ? BoneShapes.SS(0f, 1f, arm.t / Lunge) : 1f - BoneShapes.SS(0f, 1f, (arm.t - Lunge) / Back);
                tip = Vector3.Lerp(tip, arm.at, k);
            }
            // two-bone reach: the upper bone, then the forearm and blade as one
            float l1 = L1 * s, l2 = (Fore + BladeL) * s;
            Vector3 d = tip - S; float dist = Mathf.Clamp(d.magnitude, 0.05f, l1 + l2 - 0.001f);
            Vector3 dir = d.sqrMagnitude > 1e-6f ? d.normalized : Chest.t.forward;
            float a = (l1 * l1 - l2 * l2 + dist * dist) / (2f * dist), h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
            Vector3 pole = Chest.t.up + Chest.t.right * side * 0.6f - Chest.t.forward * 0.4f;
            Vector3 perp = (pole - dir * Vector3.Dot(pole, dir)).normalized;
            Vector3 E = S + dir * a + perp * h;
            Vector3 fdir = (S + dir * dist - E).normalized;
            Vector3 W = E + fdir * Fore * s;
            Vector3 up = (E - S).normalized;
            BoneShapes.Draw(BoneShapes.LongBone, Matrix4x4.TRS(S, Quaternion.FromToRotation(Vector3.up, up), new Vector3(s, l1, s)));
            Vector3 across = Vector3.Cross(fdir, perp).normalized * 0.013f * s;
            var frot = Quaternion.FromToRotation(Vector3.up, fdir);
            BoneShapes.Draw(BoneShapes.ThinBone, Matrix4x4.TRS(E + across, frot, new Vector3(s, Fore * s, s)));
            BoneShapes.Draw(BoneShapes.ThinBone, Matrix4x4.TRS(E - across, frot, new Vector3(s, Fore * s, s)));
            // a spike off the elbow, and the blade with its edge facing down/out
            BoneShapes.Draw(BoneShapes.Horn, Matrix4x4.TRS(E, Quaternion.LookRotation(perp, up), Vector3.one * 0.09f * s));
            Vector3 edge = -perp;
            BoneShapes.Draw(BoneShapes.Blade(A), Matrix4x4.TRS(W - fdir * 0.03f * s, Quaternion.LookRotation(Vector3.Cross(edge, fdir), fdir), new Vector3(0.9f * s, BladeL * s, 0.9f * s)));
        }
    }

    // ------------------------------------------------------------------ the armour and spines on his body
    // Each part of him that has any gets one mesh: its plates and spines, fitted to his own shape (BoneFrame), drawn
    // with that part, so it moves exactly with him. The mesh is only put together again when something on it changes
    // (a plate breaking or growing back, the spines firing).
    class PartArmour
    {
        public BonePart part; public Transform t; public BoneFrame frame;
        public readonly List<BonePlate> plates = new List<BonePlate>();
        public readonly List<(Mesh mesh, Vector3 pos, Quaternion rot, float size)> spikes = new List<(Mesh, Vector3, Quaternion, float)>();
        public Mesh mesh; public bool dirty;
    }
    readonly PartArmour[] armour = new PartArmour[16];
    int builtB = -1, builtAS = -1, combineAt;
    readonly List<CombineInstance> combine = new List<CombineInstance>();
    static readonly float[] plateThick = { 0f, 0.006f, 0.008f, 0.01f };
    static readonly Color[] plateCol = { Color.white, new Color(0.94f, 0.92f, 0.87f), new Color(0.86f, 0.86f, 0.83f), new Color(0.78f, 0.78f, 0.77f) };
    float PlateScale => B >= 3 ? 0.3f : B >= 2 ? 0.4f : 0.5f;
    float PlateRegrow => BS >= 2 ? 1.5f : BS >= 1 ? 3f : 6f;
    float PlateHp => 35f + 25f * B;

    void ClearArmour()
    {
        for (int i = 0; i < armour.Length; i++)
        {
            var pa = armour[i]; if (pa == null) continue;
            foreach (var pl in pa.plates) if (pl.mesh != null) Destroy(pl.mesh);
            if (pa.mesh != null) Destroy(pa.mesh);
            armour[i] = null;
        }
        builtB = builtAS = -1;
    }

    void BuildArmour()
    {
        ClearArmour();
        builtB = B; builtAS = AS;
        int seed = 0;
        foreach (var p in body.parts)
        {
            if (p == null || p.t == null || p.gone) continue;
            bool torso = p.IsTorso;
            var layout = BoneArmour.Layout(p.id, out bool mirror);
            bool plated = false; foreach (var d in layout) if (d.level <= B) { plated = true; break; }
            bool spiky = AS >= 1 && (p.id == Bone.Chest || p.id == Bone.Spine || p.id == Bone.Pelvis);
            if (!plated && !spiky) continue;
            var pa = new PartArmour { part = p, t = p.t, frame = BoneFrame.For(p), mesh = new Mesh { name = "Bone armour" }, dirty = true };
            pa.mesh.MarkDynamic();
            int n = 0;
            foreach (var def in layout)
            {
                if (def.level > B) continue;
                var pl = BoneArmour.Make(pa.frame, mirror ? def.Mirror() : def, plateThick[B] * (p.id == Bone.Head || p.id == Bone.HandL || p.id == Bone.HandR ? 0.8f : 1f), plateCol[B], seed++);
                pl.maxHp = pl.hp = PlateHp;
                pl.grow = -0.06f * n++;            // they grow in one after another
                pa.plates.Add(pl);
            }
            if (spiky) Spines(pa);
            armour[(int)p.id] = pa;
        }
    }

    // a row of spines down his back, horns on his shoulders; Spines II: bigger, and a row either side
    void Spines(PartArmour pa)
    {
        float big = AS >= 2 ? 1.35f : 1f;
        var f = pa.frame;
        void Add(Mesh m, float t, float deg, float size, float tilt)
        {
            Vector3 pos = f.Surface(t, deg), n = f.Normal(t, deg);
            Vector3 up = Vector3.ProjectOnPlane(f.U, n).normalized;
            Vector3 dir = (n + up * tilt).normalized;
            Vector3 fwd = Vector3.ProjectOnPlane(up, dir).normalized;
            pa.spikes.Add((m, pos - n * 0.01f, Quaternion.LookRotation(fwd, dir), size * big));
        }
        switch (pa.part.id)
        {
            case Bone.Chest:
                float[] ts = { 0.92f, 0.76f, 0.6f, 0.44f, 0.28f, 0.12f };
                for (int i = 0; i < ts.Length; i++) Add(BoneShapes.Process, ts[i], 180f, 0.13f - i * 0.01f, 0.25f);
                for (int s = -1; s <= 1; s += 2)
                {
                    Add(BoneShapes.Horn, 0.95f, s * 100f, 0.1f, 0.9f);
                    Add(BoneShapes.Horn, 0.86f, s * 128f, 0.075f, 0.6f);
                    if (AS >= 2) for (int i = 0; i < 3; i++) Add(BoneShapes.Process, 0.66f - i * 0.17f, s * 158f, 0.06f, 0.2f);
                }
                break;
            case Bone.Spine:
                Add(BoneShapes.Process, 0.75f, 180f, 0.075f, 0.2f);
                Add(BoneShapes.Process, 0.3f, 180f, 0.065f, 0.2f);
                break;
            case Bone.Pelvis:
                Add(BoneShapes.Process, 0.82f, 180f, 0.06f, 0.15f);
                break;
        }
    }

    void SpinesDirty() { foreach (var pa in armour) if (pa != null && pa.spikes.Count > 0) pa.dirty = true; }

    void Armour(float dt)
    {
        bool stale = builtB != B || builtAS != AS;
        if (!stale) foreach (var pa in armour) if (pa != null && (pa.part == null || pa.part.t != pa.t || body[pa.part.id] != pa.part)) { stale = true; break; }
        if (stale) { if (B >= 1 || AS >= 1) BuildArmour(); else ClearArmour(); }
        foreach (var pa in armour)
        {
            if (pa == null) continue;
            foreach (var pl in pa.plates)
            {
                if (!pl.Up && pl.regrowAt >= 0f && Time.time >= pl.regrowAt) { pl.regrowAt = -1f; pl.hp = pl.maxHp; pl.grow = 0f; }
                if (pl.Up && pl.grow < 1f) { pl.grow = Mathf.Min(1f, pl.grow + dt / 0.45f); pa.dirty = true; }
            }
        }
        // put changed meshes together again, a few a frame
        int done = 0;
        for (int k = 0; k < armour.Length && done < 6; k++)
        {
            var pa = armour[(combineAt + k) % armour.Length];
            if (pa == null || !pa.dirty) continue;
            Combine(pa); done++;
        }
        combineAt = (combineAt + 1) % armour.Length;
    }

    void Combine(PartArmour pa)
    {
        pa.dirty = false;
        combine.Clear();
        foreach (var pl in pa.plates)
        {
            if (!pl.Up || pl.grow <= 0.01f) continue;
            float g = BoneShapes.SS(0f, 1f, pl.grow);
            Matrix4x4 m = Matrix4x4.identity;
            if (g < 0.999f)
            {
                // growing out of him: thickening from his skin and spreading from its middle
                var r = Quaternion.LookRotation(pl.normal);
                float lat = Mathf.Lerp(0.55f, 1f, g);
                m = Matrix4x4.TRS(pl.centre, r, new Vector3(lat, lat, g)) * Matrix4x4.TRS(Vector3.zero, Quaternion.Inverse(r), Vector3.one) * Matrix4x4.Translate(-pl.centre);
            }
            combine.Add(new CombineInstance { mesh = pl.mesh, transform = m });
        }
        float sg = Mathf.Max(0.01f, BoneShapes.SS(0f, 1f, spineGrow));
        foreach (var s in pa.spikes)
            combine.Add(new CombineInstance { mesh = s.mesh, transform = Matrix4x4.TRS(s.pos, s.rot, Vector3.one * s.size * sg) });
        pa.mesh.Clear();
        if (combine.Count > 0) pa.mesh.CombineMeshes(combine.ToArray(), true, true);
    }

    void DrawArmour()
    {
        foreach (var pa in armour)
        {
            if (pa == null || pa.part.gone || pa.mesh.vertexCount == 0) continue;
            if (pa.part.mr != null && !pa.part.mr.enabled) continue;
            BoneShapes.Draw(pa.mesh, pa.t.localToWorldMatrix);
        }
    }

    // the plate (still on) at a spot on him, if there is one
    BonePlate PlateAt(BonePart p, Vector3 world, out PartArmour pa)
    {
        pa = p != null ? armour[(int)p.id] : null;
        if (pa == null || pa.part != p || pa.plates.Count == 0) return null;
        pa.frame.Coords(pa.t.InverseTransformPoint(world), out float t, out float deg, out _);
        foreach (var pl in pa.plates) if (pl.Up && pl.grow > 0.6f && pl.Covers(t, deg)) return pl;
        return null;
    }

    void HurtPlate(PartArmour pa, BonePlate pl, float amount)
    {
        pl.hp -= amount;
        if (pl.hp > 0f) return;
        // it breaks off in chips, and grows back later
        pl.hp = 0f; pl.regrowAt = Time.time + PlateRegrow; pl.grow = 0f; pa.dirty = true;
        Vector3 w = pa.t.TransformPoint(pl.centre), n = pa.t.TransformDirection(pl.normal);
        BoneShapes.Shards(w, n, 7, 0.035f * body.Size);
        PowerFx.Pulse(w, 0.02f, 0.12f, new Color(1f, 0.98f, 0.92f, 0.6f), 0.15f);
    }

    public float DamageScale(BonePart p, DamageKind kind)
    {
        if (!On || B < 1) return 1f;
        var pa = p != null ? armour[(int)p.id] : null;
        if (pa == null || pa.part != p || pa.plates.Count == 0) return 1f;
        var h = Health;
        if (h != null && h.HasHitAt)
        {
            var pl = PlateAt(p, h.HitAt, out pa);
            if (pl == null) return 1f;                                   // in a gap: the weak spot
            HurtPlate(pa, pl, h.PendingAmount * (1f - PlateScale));
            return PlateScale;
        }
        // nowhere in particular (poison, a crush): as good as how much of the part is still covered
        int up = 0; foreach (var pl in pa.plates) if (pl.Up) up++;
        return Mathf.Lerp(1f, PlateScale, 0.75f * up / pa.plates.Count);
    }

    public int Bullet(BonePart p, RaycastHit hit, Vector3 dir, float energy)
    {
        if (!On || B < 2) return 0;
        var pl = PlateAt(p, hit.point, out var pa);
        if (pl == null) return 0;
        if (Random.value > (B >= 3 ? 0.6f : 0.3f)) return 0;
        HurtPlate(pa, pl, 8f * energy);                                     // it glances off, chipping the plate
        PowerFx.Pulse(hit.point, 0.01f, 0.08f, new Color(1f, 0.95f, 0.8f, 0.8f), 0.1f);
        return 2;
    }

    public bool Shields(BonePart p, Vector3 at)
    {
        if (!On || B < 1) return false;
        var pl = PlateAt(p, at, out var pa);
        if (pl == null) return false;
        HurtPlate(pa, pl, 20f);
        return true;
    }

    // ------------------------------------------------------------------ drawing
    void Draw()
    {
        if (bladeGrow > 0.01f)
            for (int side = -1; side <= 1; side += 2)
            {
                if (side < 0 && A < 1) continue;
                var lower = body[side > 0 ? Bone.LowerArmR : Bone.LowerArmL];
                if (lower.severed) continue;
                BladeLine(side, out var a, out var b);
                Vector3 along = (b - a).normalized;
                // on the outside of the forearm, cutting edge forward
                Vector3 outside = Vector3.ProjectOnPlane(lower.t.right * side, along).normalized;
                Vector3 edge = Vector3.Cross(outside, along) * -side;
                Vector3 root = a - along * 0.06f * body.Size + outside * lower.radius * 0.8f * body.Size;
                float g = BoneShapes.SS(0f, 1f, bladeGrow), w = Mathf.Lerp(0.4f, 1f, g) * body.Size;
                var rot = Quaternion.LookRotation(Vector3.Cross(edge, along), along);
                BoneShapes.Draw(BoneShapes.Blade(A), Matrix4x4.TRS(root, rot, new Vector3(w, (BladeLen + 0.1f) * body.Size * g, w)));
                if (A >= 2)
                {
                    // a spur off the back of the elbow
                    Vector3 elbow = lower.t.position + outside * lower.radius * 0.7f * body.Size;
                    Vector3 dir = (-along * 0.8f + outside * 0.5f - edge * 0.3f).normalized;
                    BoneShapes.Draw(BoneShapes.Horn, Matrix4x4.TRS(elbow, Quaternion.LookRotation(edge, dir), Vector3.one * (A >= 3 ? 0.13f : 0.1f) * body.Size * g));
                }
            }
        DrawArms();
        DrawArmour();
    }

    protected override string Hint()
    {
        string s = "BONE BLADES: E blades " + (out_ ? "in" : "out");
        if (out_) s += regrowAt >= 0f ? "   (broken, regrowing)" : "   F slash";
        if (AS >= 2) s += dartCd.Ok ? "   Z porcupine" : "   Z in " + Mathf.CeilToInt(dartCd.Left);
        if (Cap) s += ossuary ? "   X extra arms in (" + Mathf.CeilToInt(ossUntil - Time.time) + " s)" : ossCd.Ok ? "   X extra arms" : "   X in " + Mathf.CeilToInt(ossCd.Left);
        if (B >= 1)
        {
            int up = 0, all = 0;
            foreach (var pa in armour) if (pa != null) foreach (var pl in pa.plates) { all++; if (pl.Up) up++; }
            s += "   plates " + up + "/" + all;
        }
        return s;
    }
}
