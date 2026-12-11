// Builds the stickman at runtime: 16 body parts, each a solid (see HumanVoxels) with its own Rigidbody, collider and a
// ConfigurableJoint to its parent with exact limits (+ = forward). No prefab or model needed, just add this to an
// empty GameObject (HumanSandbox does it for you). He stands on y = 0 facing +Z, 1.8 m tall.
using System.Collections.Generic;
using UnityEngine;

public enum Bone { Pelvis, Spine, Chest, Head, UpperArmL, LowerArmL, HandL, UpperArmR, LowerArmR, HandR, ThighL, ShinL, FootL, ThighR, ShinR, FootR }

public class BonePart
{
    public Bone id;
    public BonePart parent;
    public readonly List<BonePart> children = new List<BonePart>();
    public Transform t;
    public Rigidbody rb;
    public ConfigurableJoint joint;
    public Collider col;
    public MeshRenderer mr;           // the first slab's renderer (the part's own GameObject)
    public Mesh mesh;                 // the first slab's mesh
    public Mesh[] meshes;             // the surface, in slabs along the part (a wound only rebuilds its slab)
    public MeshRenderer[] rends;
    public void SetBlock(MaterialPropertyBlock b) { if (rends != null) foreach (var r in rends) r.SetPropertyBlock(b); }
    public void SetVisible(bool v) { if (rends != null) foreach (var r in rends) r.enabled = v; }
    public VoxelGrid grid;            // the solid part: skin, fat, muscle, bone, organs
    public float repaintT;
    public Texture3D paintTex;        // the grid's paint, for the shader
    public Texture3D toughTex;        // how tough regeneration has made each bit of him (one value a sample: small, cheap to send)
    public MaterialPropertyBlock block;

    public Vector3 a, b;              // local bone axis, a = joint end, b = far end
    public float radius;              // typical radius of this part
    public float lo, hi, twist, swing;// limits: flex lo..hi (+ = forward), twist and sideways swing (each way)
    public float flexSign;            // +1 for parts pointing up (spine, head), -1 for parts hanging down
    public int side;                  // -1 left, +1 right, 0 middle
    public float mass, spring;        // spring = full servo strength of the joint
    public float give;                // soft limit, degrees he can push past the limit

    public bool severed, broken, gone;   // gone = blown apart, nothing left to show
    public bool gooHalf; public float gooLimit = 1f;   // Ooze: this part only grows back this far along it (0..1)
    public float hp, maxHp, dmgMult = 1f;
    public float bleed, artery;       // litres a minute from open wounds, 0..1 cut artery
    public float slamTime = -9f, slamSpeed;   // (its last hard hit: a bounce right after the same slam isn't a new one)
    public bool cut; public Vector3 cutPoint, cutAxis;   // broken off part way along: nothing past cutPoint (along cutAxis) is his any more
    public Vector3 bFull;             // where the far end was before anything broke off
    public bool regrowing;            // a lost limb growing back (Profound Regeneration II)
    public float rubberUntil;         // Elastic: a stretched arm flying about doesn't hurt itself hitting things
    public bool frozen;               // powers (ice, stone): the joint is held stiff where it is, nothing poses it
    public Color fxCol, fxGlow; public bool fxSet;
    public Vector3 baseAnchor;        // where its joint sits on the parent, in the parent's own (unscaled) space   // the power look last sent to the shader (so it's only sent when it changes)

    public bool IsLeg => id == Bone.ThighL || id == Bone.ShinL || id == Bone.FootL || id == Bone.ThighR || id == Bone.ShinR || id == Bone.FootR;
    public bool IsArm => id >= Bone.UpperArmL && id <= Bone.HandR;
    public bool IsTorso => id <= Bone.Chest;
    public Vector3 World(Vector3 local) => t.TransformPoint(local);
    public Vector3 Local(Vector3 world) => t.InverseTransformPoint(world);
    public Vector3 Axis => (b - a).normalized;

    // nearest point on the bone axis (local space)
    public Vector3 AxisPoint(Vector3 local)
    {
        Vector3 ab = b - a; float L = ab.sqrMagnitude;
        float k = L > 1e-6f ? Mathf.Clamp01(Vector3.Dot(local - a, ab) / L) : 0f;
        return a + ab * k;
    }
}

public class HumanBody : MonoBehaviour
{
    [Header("Look")]
    public bool randomSkin = true;
    public Color skin = new Color(0.86f, 0.66f, 0.52f);
    [Tooltip("Size of the little blocks his body is made of, in metres. Smaller = finer wounds, slower.")] [Range(0.008f, 0.02f)] public float voxelSize = 0.012f;
    [Tooltip("Arms and legs are built from slightly bigger blocks than the rest (1.25 = 15 mm when voxelSize is 12 mm): about half the blocks, wounds there rebuild about twice as fast. Set 1 for the old look.")] [Range(1f, 1.5f)] public float limbCoarseness = 1.25f;

    [Header("Joints")]
    [Tooltip("Tick this only if his knees and elbows bend the wrong way in your Unity version.")]
    public bool invertJointX = false;
    [Tooltip("Degrees a limb can slowly push past its limit")] public float limitGive = 3.5f;
    [Tooltip("How hard the limit pushes back once he is past it")] public float limitPushBack = 450f;
    public float strength = 1f;
    // extra muscle on top (Giant: a bigger body needs that much more to move its longer, heavier limbs at the same pace)
    public float StrengthBoost { get; private set; } = 1f;
    [HideInInspector] public bool formless;   // a cloud (Swarm) or liquid (Ooze): no hands to hold anything with
    public void SetStrengthBoost(float b)
    {
        b = Mathf.Max(0.01f, b);
        if (Mathf.Abs(b - StrengthBoost) < 0.001f || parts == null) return;
        StrengthBoost = b;
        for (int i = 0; i < lastDrive.Length; i++) lastDrive[i] = -1f;
        foreach (var p in parts) if (p != null && !p.severed && !p.frozen) Drive(p, 1f);
    }

    public BonePart[] parts;
    public BonePart this[Bone b] => parts[(int)b];
    public float TotalMass { get; private set; }
    public float Darkness { get; private set; }
    public Material Material { get; private set; }
    public System.Action<BonePart> Detached;
    public System.Action<BonePart, Collision> Bumped;   // a part of him hit something (Giant: smashing the arena)
    // what a bit of him that comes off looks like, if not his own body (Ooze, liquid: goo, and it melts away)
    [HideInInspector] public Material lostLook;
    public System.Action<BonePart> Regrown;            // a new part replaced a lost one (things that cache parts listen)
    // how each part was made, so a lost limb can be made again (Profound Regeneration II)
    struct Spec { public Bone? parent; public Vector3 jointWorld, jointInParent; public float mass, flexSign, lo, hi, twist, swing, spring; }
    readonly Spec[] specs = new Spec[16];
    readonly List<(Bone, Bone)> ignored = new List<(Bone, Bone)>();
    public readonly List<BonePart> loose = new List<BonePart>();   // lost parts lying about: they still show their wounds

    static readonly Dictionary<Collider, BonePart> owner = new Dictionary<Collider, BonePart>();
    static readonly Dictionary<Collider, HumanBody> ownerBody = new Dictionary<Collider, HumanBody>();
    public static BonePart PartOf(Collider c) => c != null && owner.TryGetValue(c, out var p) ? p : null;
    public static HumanBody BodyOf(Collider c) => c != null && ownerBody.TryGetValue(c, out var h) ? h : null;
    public bool Owns(Collider c) => c != null && ownerBody.TryGetValue(c, out var h) && h == this;

    MaterialPropertyBlock mpb;
    static Material shared;

    public static Material SharedMaterial()
    {
        if (shared) return shared;
        var sh = Shader.Find("Human/LowPoly");
        if (sh == null)
        {
            // a built game leaves out shaders nothing points at: put the shaders in Assets/Resources, or add them to
            // Project Settings > Graphics > Always Included Shaders
            Debug.LogError("Human/LowPoly shader not found. Put HumanLowPoly.shader and HumanSplat.shader in Assets/Resources (or add them to Project Settings > Graphics > Always Included Shaders), then build again.");
            sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            if (sh == null) sh = Shader.Find("Hidden/InternalErrorShader");
        }
        shared = new Material(sh); shared.name = "Human LowPoly";
        return shared;
    }

    void Awake() { Build(); }

    void OnDestroy()
    {
        if (parts == null) return;
        foreach (var p in parts) if (p != null && p.col != null) { owner.Remove(p.col); ownerBody.Remove(p.col); }
        foreach (var p in loose) if (p != null && p.col != null) { owner.Remove(p.col); ownerBody.Remove(p.col); }
        HumanLight.Unregister(this);
    }

    // ------------------------------------------------------------------ building

    void Build()
    {
        if (randomSkin) RandomSkin();
        Darkness = 1f - Mathf.Clamp01((skin.r * 0.3f + skin.g * 0.59f + skin.b * 0.11f - 0.18f) / 0.55f);
        Material = SharedMaterial();
        mpb = new MaterialPropertyBlock();
        parts = new BonePart[16];

        // part, parent, joint (world, at rest), mass, flex sign, flex lo, hi, twist, swing, spring
        // Joint heights are the 2D stickman's, from its sprites (1 sprite pixel = P metres, so he stands 1.8 m tall)
        Make(Bone.Pelvis, null, new Vector3(0, Y(-16f), 0), 11f, 1, 0, 0, 0, 0, 0);
        Make(Bone.Spine, Bone.Pelvis, new Vector3(0, Y(-10f), 0), 9f, 1, -5f, 20f, 15f, 12f, 1100f);
        Make(Bone.Chest, Bone.Spine, new Vector3(0, Y(0f), 0), 14f, 1, -5f, 15f, 20f, 10f, 900f);
        Make(Bone.Head, Bone.Chest, new Vector3(0, Y(17.2f), 0), 5.5f, 1, -45f, 55f, 70f, 35f, 220f);
        for (int s = -1; s <= 1; s += 2)
        {
            bool r = s > 0; float x = 17f * P * s, hx = 7.5f * P * s;
            Make(r ? Bone.UpperArmR : Bone.UpperArmL, Bone.Chest, new Vector3(x, Y(10f), 0), 2.2f, -1, -60f, 177f, 70f, 95f, 170f);
            Make(r ? Bone.LowerArmR : Bone.LowerArmL, r ? Bone.UpperArmR : Bone.UpperArmL, new Vector3(x, Y(-14f), 0), 1.4f, -1, -2.5f, 150f, 80f, 3f, 95f);
            Make(r ? Bone.HandR : Bone.HandL, r ? Bone.LowerArmR : Bone.LowerArmL, new Vector3(x, Y(-36f), 0), 0.5f, -1, -80f, 70f, 10f, 25f, 22f);
            Make(r ? Bone.ThighR : Bone.ThighL, Bone.Pelvis, new Vector3(hx, Y(-22f), 0), 9f, -1, -30f, 120f, 30f, 40f, 950f);
            Make(r ? Bone.ShinR : Bone.ShinL, r ? Bone.ThighR : Bone.ThighL, new Vector3(hx, Y(-54f), 0), 4f, -1, -135f, 2.5f, 4f, 2f, 750f);
            Make(r ? Bone.FootR : Bone.FootL, r ? Bone.ShinR : Bone.ShinL, new Vector3(hx, Y(-86f), 0), 1.2f, -1, -50f, 20f, 10f, 20f, 170f);
        }
        TotalMass = 0f; foreach (var p in parts) TotalMass += p.mass;

        foreach (var p in parts) if (p.parent != null) MakeJoint(p);

        // parts that touch at rest and are not joined to each other
        Ignore(Bone.Spine, Bone.ThighL); Ignore(Bone.Spine, Bone.ThighR);
        Ignore(Bone.Spine, Bone.UpperArmL); Ignore(Bone.Spine, Bone.UpperArmR);
        Ignore(Bone.Pelvis, Bone.UpperArmL); Ignore(Bone.Pelvis, Bone.UpperArmR);
        Ignore(Bone.Spine, Bone.LowerArmL); Ignore(Bone.Spine, Bone.LowerArmR);
        Ignore(Bone.ThighL, Bone.UpperArmL); Ignore(Bone.ThighR, Bone.UpperArmR);
        Ignore(Bone.Chest, Bone.Head); Ignore(Bone.Pelvis, Bone.Chest);
        Ignore(Bone.Pelvis, Bone.HandL); Ignore(Bone.Pelvis, Bone.HandR);
        Ignore(Bone.Pelvis, Bone.LowerArmL); Ignore(Bone.Pelvis, Bone.LowerArmR);
        Ignore(Bone.ThighL, Bone.LowerArmL); Ignore(Bone.ThighR, Bone.LowerArmR); Ignore(Bone.ThighL, Bone.HandL); Ignore(Bone.ThighR, Bone.HandR);

        HumanLight.Register(this);
        if (GetComponent<HumanXRay>() == null) gameObject.AddComponent<HumanXRay>();
    }

    void RandomSkin()
    {
        Color[] tones = {
            new Color(0.96f, 0.80f, 0.69f), new Color(0.92f, 0.72f, 0.58f), new Color(0.86f, 0.66f, 0.52f), new Color(0.78f, 0.57f, 0.42f),
            new Color(0.66f, 0.45f, 0.31f), new Color(0.55f, 0.36f, 0.24f), new Color(0.42f, 0.27f, 0.18f), new Color(0.31f, 0.20f, 0.14f) };
        skin = tones[Random.Range(0, tones.Length)];
    }

    BonePart Make(Bone id, Bone? parentId, Vector3 jointWorld, float mass, float flexSign, float lo, float hi, float twist, float swing, float spring, bool again = false)
    {
        var p = new BonePart { id = id, mass = mass, flexSign = flexSign, lo = lo, hi = hi, twist = twist, swing = swing, spring = spring };
        string n = id.ToString();
        p.side = n.EndsWith("L") && id != Bone.Pelvis ? -1 : n.EndsWith("R") ? 1 : 0;
        if (parentId.HasValue) { p.parent = parts[(int)parentId.Value]; p.parent.children.Add(p); }
        parts[(int)id] = p;

        var go = new GameObject(n);
        go.transform.SetParent(transform, false);
        if (again && p.parent != null)
        {
            // grown back: on the joint where the parent is now, lined up with it
            go.transform.position = p.parent.t.TransformPoint(specs[(int)id].jointInParent);
            go.transform.rotation = p.parent.t.rotation;
        }
        else
        {
            go.transform.position = transform.TransformPoint(jointWorld);
            go.transform.rotation = transform.rotation;
            specs[(int)id] = new Spec { parent = parentId, jointWorld = jointWorld, mass = mass, flexSign = flexSign, lo = lo, hi = hi, twist = twist, swing = swing, spring = spring,
                jointInParent = p.parent != null ? p.parent.t.InverseTransformPoint(go.transform.position) : Vector3.zero };
        }
        p.t = go.transform;

        var prims = Shape(id, out Vector3 far, out float radius);
        bool limb = id == Bone.UpperArmL || id == Bone.UpperArmR || id == Bone.LowerArmL || id == Bone.LowerArmR || id == Bone.ThighL || id == Bone.ThighR || id == Bone.ShinL || id == Bone.ShinR;
        float vs = id == Bone.HandL || id == Bone.HandR || id == Bone.FootL || id == Bone.FootR ? voxelSize * 0.8f : limb ? voxelSize * limbCoarseness : voxelSize;
        p.grid = VoxelGrid.Build(prims, vs);
        int S = p.grid.SectionCount;
        p.meshes = new Mesh[S]; p.rends = new MeshRenderer[S];
        for (int sct = 0; sct < S; sct++)
        {
            var host = sct == 0 ? go : new GameObject(n + " slab " + sct);
            if (sct > 0) host.transform.SetParent(go.transform, false);
            var m = new Mesh { name = sct == 0 ? n : n + " slab " + sct };
            m.MarkDynamic();
            host.AddComponent<MeshFilter>().sharedMesh = m;
            var r = host.AddComponent<MeshRenderer>();
            r.sharedMaterial = Material;
            p.meshes[sct] = m; p.rends[sct] = r;
        }
        p.mesh = p.meshes[0]; p.mr = p.rends[0];
        p.grid.QueueSections(p.meshes, id);
        SurfaceBuilder.Run();
        p.grid.Rebuilt();
        ApplyColors(p);

        p.a = Vector3.zero;
        p.b = far; p.bFull = far;
        p.radius = radius;

        p.col = MakeCollider(p, go);
        var mat = new PhysicsMaterial(n);
        bool foot = id == Bone.FootL || id == Bone.FootR;
        mat.dynamicFriction = foot ? 0.8f : 0.6f; mat.staticFriction = foot ? 0.9f : 0.7f; mat.bounciness = 0f;
        mat.frictionCombine = PhysicsMaterialCombine.Maximum; mat.bounceCombine = PhysicsMaterialCombine.Minimum;
        p.col.sharedMaterial = mat;
        owner[p.col] = p; ownerBody[p.col] = this;

        p.rb = go.AddComponent<Rigidbody>();
        CollisionBubbles.Watch(p.rb);   // (the city's buildings get colliders round him as he moves)
        p.rb.mass = mass;
        p.rb.linearDamping = 0.05f; p.rb.angularDamping = 0.5f;
        p.rb.interpolation = RigidbodyInterpolation.Interpolate;
        p.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        p.rb.solverIterations = 12; p.rb.solverVelocityIterations = 4;
        p.rb.maxAngularVelocity = 30f;
        p.rb.sleepThreshold = 0f;   // never sleep: a sleeping part stops reporting that it's touching the ground

        p.maxHp = id == Bone.Head ? 70f : p.IsTorso ? 160f : id == Bone.HandL || id == Bone.HandR || foot ? 35f : 70f;
        p.hp = p.maxHp;
        p.dmgMult = id == Bone.Head ? 2.2f : id == Bone.Chest ? 1.1f : p.IsTorso ? 1f : 0.7f;
        p.give = id == Bone.Spine || id == Bone.Chest ? 0f : limitGive;
        go.AddComponent<BoneContact>().Init(this, p);
        return p;
    }

    // ------------------------------------------------------------------ growing a lost limb back (Profound Regeneration II)
    // The lost one carries on as a loose piece; a new one is made on the joint, joined on, and starts as almost nothing:
    // a little lump at the joint that HumanRegen grows out into the whole limb.
    public BonePart Regrow(Bone id)
    {
        var old = parts[(int)id];
        var sp = specs[(int)id];
        if (old == null || !sp.parent.HasValue) return null;
        var parent = parts[(int)sp.parent.Value];
        if (parent == null || parent.severed) return null;
        loose.Add(old);
        if (old.parent != null) old.parent.children.Remove(old);
        lastDrive[(int)id] = -1f;
        var p = Make(id, sp.parent, sp.jointWorld, sp.mass, sp.flexSign, sp.lo, sp.hi, sp.twist, sp.swing, sp.spring, true);
        p.rb.linearVelocity = parent.rb.linearVelocity;
        MakeJoint(p);
        foreach (var (x, y) in ignored) if (x == id || y == id) Ignore(x, y);
        // nothing there yet but a lump at the joint
        var g = p.grid;
        float seed = Mathf.Max(2.2f * g.h, p.radius * 0.6f);
        for (int k = 0; k < g.nz; k++) for (int j = 0; j < g.ny; j++) for (int i = 0; i < g.nx; i++)
                {
                    int n = g.Index(i, j, k);
                    g.carve[n] = (g.Pos(i, j, k) - p.a).magnitude < seed ? -1f : 1f;
                }
        g.NoteHurt(0, g.nx - 1, 0, g.ny - 1, 0, g.nz - 1);
        g.MarkDirty(0, g.ny - 1);
        p.regrowing = true;
        if (Regrown != null) Regrown(p);
        return p;
    }

    // a lost limb back all at once, whole (Swarm's Rebuild: the pieces put it back together)
    public BonePart RegrowWhole(Bone id)
    {
        var p = Regrow(id);
        if (p == null) return null;
        var g = p.grid;
        for (int n = 0; n < g.carve.Length; n++) g.carve[n] = -1f;
        g.NoteHurt(0, g.nx - 1, 0, g.ny - 1, 0, g.nz - 1);
        g.MarkDirty(0, g.ny - 1);
        p.regrowing = false;
        return p;
    }

    // the part a part hangs off right now (it may have grown back since)
    public BonePart ParentNow(Bone id) { var sp = specs[(int)id]; return sp.parent.HasValue ? parts[(int)sp.parent.Value] : null; }

    // only part of a limb, from its joint (0..1 of its length): its collider and far end end there (Ooze growing back half)
    public void Shorten(BonePart p, float frac)
    {
        p.cut = true; p.b = Vector3.Lerp(p.a, p.bFull, Mathf.Clamp(frac, 0.1f, 1f));
        owner.Remove(p.col); ownerBody.Remove(p.col);
        var mat = p.col.sharedMaterial;
        Destroy(p.col);
        p.col = MakeCollider(p, p.t.gameObject);
        p.col.sharedMaterial = mat;
        owner[p.col] = p; ownerBody[p.col] = this;
        foreach (var (x, y) in ignored) if (x == p.id || y == p.id) Ignore(x, y);
    }

    // a limb that broke part way along has grown back past the break: its collider and far end go back to whole
    public void Mended(BonePart p)
    {
        if (!p.cut) return;
        p.cut = false; p.b = p.bFull;
        owner.Remove(p.col); ownerBody.Remove(p.col);
        var mat = p.col.sharedMaterial;
        Destroy(p.col);
        p.col = MakeCollider(p, p.t.gameObject);
        p.col.sharedMaterial = mat;
        owner[p.col] = p; ownerBody[p.col] = this;
        foreach (var (x, y) in ignored) if (x == p.id || y == p.id) Ignore(x, y);
    }

    Collider MakeCollider(BonePart p, GameObject go)
    {
        switch (p.id)
        {
            case Bone.Pelvis: { var c = go.AddComponent<BoxCollider>(); c.center = Vector3.zero; c.size = V(24f * P, 26f * P, 16f * P); return c; }
            case Bone.Spine: { var c = go.AddComponent<BoxCollider>(); c.center = V(0, 2f * P, 0); c.size = V(26f * P, 18f * P, 16f * P); return c; }
            case Bone.Chest: { var c = go.AddComponent<BoxCollider>(); c.center = V(0, 9f * P, 0); c.size = V(26f * P, 20f * P, 16f * P); return c; }
            case Bone.Head: { var c = go.AddComponent<SphereCollider>(); c.center = V(0, 12.6f * P, 0); c.radius = 13.5f * P; return c; }
            case Bone.HandL: case Bone.HandR: { var c = go.AddComponent<SphereCollider>(); c.center = V(0, -2.1f * P, 0); c.radius = 6.4f * P; return c; }
            case Bone.FootL: case Bone.FootR: { var c = go.AddComponent<BoxCollider>(); c.center = V(0, -1.2f * P, 2.14f * P); c.size = V(10f * P, 11f * P, 21f * P); return c; }
        }
        var cap = go.AddComponent<CapsuleCollider>();
        cap.direction = 1;
        switch (p.id)
        {
            case Bone.UpperArmL: case Bone.UpperArmR: cap.center = V(0, -12f * P, 0); cap.height = 36f * P; cap.radius = 6f * P; break;
            case Bone.LowerArmL: case Bone.LowerArmR: cap.center = V(0, -11f * P, 0); cap.height = 33f * P; cap.radius = 5.2f * P; break;
            case Bone.ThighL: case Bone.ThighR: cap.center = V(0, -16f * P, 0); cap.height = 46f * P; cap.radius = 7f * P; break;
            default: cap.center = V(0, -16f * P, 0); cap.height = 45f * P; cap.radius = 6.2f * P; break;   // shins
        }
        return cap;
    }

    // The stickman, built from the 2D one: same heights, same joints, same big ball head sitting right on the torso.
    // The 2D sprites only showed him from the side, so in 3D the torso is as deep as the 2D torso (18 px) but wider
    // across, and each limb is a little thicker in the middle and narrower at its joints so elbows and knees show.
    // Each part is built in its own space (origin = its joint); the rounded ends overlap so he looks joined up.
    // The shapes are filled solid (HumanVoxels): skin, fat, muscle, bone, organs.
    public const float P = 1.8f / 137f;                              // metres per sprite pixel (he is 137 px tall)
    static float Y(float px) => (px + 93.2f) * P;                    // sprite height (torso centre = 0) to height above the ground
    static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

    public static List<Prim> Shape(Bone id, out Vector3 far, out float radius)
    {
        var c = new List<Prim>();
        const float TW = 14f / 9f, PW = 13f / 9f;   // torso and pelvis: this many times wider across than deep
        switch (id)
        {
            case Bone.Pelvis: c.Add(Prim.Capsule(V(0, -6f * P, 0), V(0, 6f * P, 0), 9f * P, 9f * P, 0f, 0.5f, PW)); far = V(0, 6f * P, 0); radius = 11f * P; break;
            case Bone.Spine: c.Add(Prim.Capsule(V(0, 0, 0), V(0, 10f * P, 0), 9f * P, 9f * P, 0f, 0.5f, TW)); far = V(0, 10f * P, 0); radius = 11.5f * P; break;
            case Bone.Chest: c.Add(Prim.Capsule(V(0, 0, 0), V(0, 10f * P, 0), 9f * P, 9f * P, 0f, 0.5f, TW)); far = V(0, 19f * P, 0); radius = 11.5f * P; break;
            case Bone.Head: c.Add(Prim.Ball(V(0, 12.6f * P, 0), 14f * P)); far = V(0, 26.6f * P, 0); radius = 14f * P; break;
            case Bone.UpperArmL: case Bone.UpperArmR: c.Add(Prim.Capsule(V(0, 0, 0), V(0, -24f * P, 0), 5.6f * P, 5f * P, 6.6f * P, 0.35f)); far = V(0, -24f * P, 0); radius = 5.8f * P; break;
            case Bone.LowerArmL: case Bone.LowerArmR: c.Add(Prim.Capsule(V(0, 0, 0), V(0, -22f * P, 0), 5f * P, 4.2f * P, 5.8f * P, 0.3f)); far = V(0, -22f * P, 0); radius = 5f * P; break;
            case Bone.HandL: case Bone.HandR: c.Add(Prim.Ball(V(0, -2.1f * P, 0), 6.5f * P)); far = V(0, -8.6f * P, 0); radius = 6.5f * P; break;
            case Bone.ThighL: case Bone.ThighR: c.Add(Prim.Capsule(V(0, 0, 0), V(0, -32f * P, 0), 7.2f * P, 6f * P, 8.2f * P, 0.3f)); far = V(0, -32f * P, 0); radius = 7.2f * P; break;
            case Bone.ShinL: case Bone.ShinR: c.Add(Prim.Capsule(V(0, 0, 0), V(0, -32f * P, 0), 6.1f * P, 4.8f * P, 7f * P, 0.28f)); far = V(0, -32f * P, 0); radius = 6f * P; break;
            default: c.Add(Prim.Capsule(V(0, -1.2f * P, -2.86f * P), V(0, -1.2f * P, 7.14f * P), 5.6f * P, 5.4f * P)); far = V(0, -1.2f * P, 7.14f * P); radius = 5.5f * P; break;   // feet
        }
        return c;
    }

    // the paint grid goes up to the shader as a 3D texture it reads per pixel
    public static void UploadPaint(BonePart p)
    {
        var g = p.grid;
        if (p.paintTex == null)
        {
            p.paintTex = new Texture3D(g.px, g.py, g.pz, TextureFormat.RG16, false);
            p.paintTex.wrapMode = TextureWrapMode.Clamp; p.paintTex.filterMode = FilterMode.Bilinear;
        }
        p.paintTex.SetPixelData(g.paint, 0);
        p.paintTex.Apply(false);
        g.paintDirty = false;
        if (p.block != null && p.mr != null)
        {
            p.block.SetTexture("_Paint", p.paintTex);
            p.block.SetVector("_PaintMin", g.min);
            p.block.SetVector("_PaintSize", g.PaintSize);
            p.SetBlock(p.block);
        }
    }

    // toughened skin (regeneration) goes up to the shader to show darker
    public static void UploadTough(BonePart p)
    {
        var g = p.grid;
        if (g.toughShow == null) return;
        if (p.toughTex == null)
        {
            p.toughTex = new Texture3D(g.nx, g.ny, g.nz, TextureFormat.R8, false);
            p.toughTex.wrapMode = TextureWrapMode.Clamp; p.toughTex.filterMode = FilterMode.Bilinear;
        }
        p.toughTex.SetPixelData(g.toughShow, 0);
        p.toughTex.Apply(false);
        g.toughDirty = false;
        if (p.block != null)
        {
            p.block.SetTexture("_Tough", p.toughTex);
            p.block.SetVector("_ToughMin", g.min - Vector3.one * (g.h * 0.5f));
            p.block.SetVector("_ToughSize", new Vector3(g.nx * g.h, g.ny * g.h, g.nz * g.h));
            p.block.SetFloat("_ToughOn", 1f);
            p.SetBlock(p.block);
        }
    }

    public void ApplyColors(BonePart p)
    {
        if (p.block == null) p.block = new MaterialPropertyBlock();
        if (p.paintTex == null && p.grid != null) { UploadPaint(p); }
        p.block.SetColor("_Skin", skin);
        p.block.SetFloat("_Dark", Darkness);
        p.SetBlock(p.block);
    }

    void MakeJoint(BonePart p)
    {
        var j = p.t.gameObject.AddComponent<ConfigurableJoint>();
        j.connectedBody = p.parent.rb;
        j.anchor = Vector3.zero;
        // Where the joint sits on the parent, worked out once now and pinned. Left on automatic, Unity works it out
        // again from wherever the parts happen to be every time any joint setting changes (the muscles' strength
        // changes many times a second), so a joint that was pulled a little apart stays apart: hands end up off the
        // ends of the arms and the shoulders jitter as the joint keeps being re-centred on a moving spot.
        // Unity works the spot out itself (in whatever units it wants, at the size he is now), then it's pinned
        j.autoConfigureConnectedAnchor = true;
        Vector3 auto = j.connectedAnchor, mine = p.parent.t.InverseTransformPoint(p.t.position);
        j.autoConfigureConnectedAnchor = false;
        j.connectedAnchor = auto.sqrMagnitude > 1e-8f || mine.sqrMagnitude < 1e-8f ? auto : mine;
        p.baseAnchor = j.connectedAnchor;
        j.axis = Vector3.right; j.secondaryAxis = Vector3.up;
        j.xMotion = ConfigurableJointMotion.Locked; j.yMotion = ConfigurableJointMotion.Locked; j.zMotion = ConfigurableJointMotion.Locked;
        j.angularXMotion = ConfigurableJointMotion.Limited; j.angularYMotion = ConfigurableJointMotion.Limited; j.angularZMotion = ConfigurableJointMotion.Limited;
        j.enablePreprocessing = false;
        j.rotationDriveMode = RotationDriveMode.Slerp;
        p.joint = j;
        ApplyLimits(p);
        Drive(p, 1f);
    }

    // + = forward. The joint measures angles the opposite way round to the part's rotation, so they get flipped here.
    public void ApplyLimits(BonePart p, float widen = 0f)
    {
        var j = p.joint; if (j == null) return;
        float t0 = p.flexSign * (p.lo - widen), t1 = p.flexSign * (p.hi + widen);
        float mn = Mathf.Min(t0, t1), mx = Mathf.Max(t0, t1);
        float jlo = -mx, jhi = -mn;
        if (invertJointX) { jlo = mn; jhi = mx; }
        float cd = Mathf.Max(0.5f, p.give);
        j.lowAngularXLimit = new SoftJointLimit { limit = Mathf.Clamp(jlo, -177f, 177f), bounciness = 0f, contactDistance = cd };
        j.highAngularXLimit = new SoftJointLimit { limit = Mathf.Clamp(jhi, -177f, 177f), bounciness = 0f, contactDistance = cd };
        j.angularYLimit = new SoftJointLimit { limit = Mathf.Clamp(p.twist + widen, 0.5f, 177f), bounciness = 0f, contactDistance = cd };
        j.angularZLimit = new SoftJointLimit { limit = Mathf.Clamp(p.swing + widen, 0.5f, 177f), bounciness = 0f, contactDistance = cd };
        // soft limit: once past it he can push a few degrees further, then it shoves back, harder the further he goes
        float push = p.give > 0f ? limitPushBack * p.mass * (3.5f / Mathf.Max(0.5f, p.give)) : 0f;
        var spring = new SoftJointLimitSpring { spring = push, damper = push > 0f ? 0.08f * push : 0f };
        j.angularXLimitSpring = spring; j.angularYZLimitSpring = spring;
    }

    // servo strength, 0..1 of the part's full strength
    readonly float[] lastDrive = new float[16];
    public void Drive(BonePart p, float k)
    {
        if (p.joint == null || p.frozen) return;
        if (Mathf.Abs(lastDrive[(int)p.id] - k) < 0.01f && k > 0f) return;
        lastDrive[(int)p.id] = k;
        float s = p.spring * strength * StrengthBoost * Mathf.Max(0f, k);
        // arms are light for how strong their muscles are, so they get more damping (they settle instead of buzzing)
        float damp = p.id >= Bone.UpperArmL && p.id <= Bone.HandR ? 0.14f : 0.06f;
        // (the base damping goes with how heavy and strong he is now: at Giant sizes, kept as it was it held a tiny man's
        // limbs still, too damped to move)
        float baseDamp = p.mass * 0.4f * (StrengthBoost != 1f ? MassScale * StrengthBoost : 1f);
        p.joint.slerpDrive = new JointDrive { positionSpring = s, positionDamper = s * damp + baseDamp, maximumForce = float.MaxValue };
    }

    // pose target: flex (+ forward), twist and swing (+ away from the body) in degrees, relative to the parent
    public void Pose(BonePart p, float flex, float twist = 0f, float swing = 0f)
    {
        if (p.joint == null || p.frozen) return;
        flex = Mathf.Clamp(flex, p.lo, p.hi);
        twist = Mathf.Clamp(twist, -p.twist, p.twist);
        swing = Mathf.Clamp(swing, -p.swing, p.swing);
        Quaternion local = Quaternion.AngleAxis(swing * (p.side != 0 ? p.side : 1), Vector3.forward)
                         * Quaternion.AngleAxis(p.flexSign * flex, Vector3.right)
                         * Quaternion.AngleAxis(twist, Vector3.up);
        p.joint.targetRotation = Quaternion.Inverse(local);   // rest pose is identity for every part
    }

    // pose target as a rotation relative to the parent (the joint limits still apply)
    public void PoseRotation(BonePart p, Quaternion local)
    {
        if (p.joint == null || p.frozen) return;
        p.joint.targetRotation = Quaternion.Inverse(local);
    }

    // ------------------------------------------------------------------ for the powers
    // hold a joint stiff exactly where it is now (frozen solid, turned to stone), or let it go again
    public void Freeze(BonePart p, bool on, float stiffness = 25f)
    {
        if (p == null || p.joint == null || p.frozen == on) return;
        if (on)
        {
            var par = p.parent != null ? p.parent.t : transform;
            p.joint.targetRotation = Quaternion.Inverse(Quaternion.Inverse(par.rotation) * p.t.rotation);
            float s = p.spring * Mathf.Max(1f, strength) * stiffness + p.mass * 400f;
            p.joint.slerpDrive = new JointDrive { positionSpring = s, positionDamper = s * 0.1f, maximumForce = float.MaxValue };
            p.frozen = true;
        }
        else { p.frozen = false; lastDrive[(int)p.id] = -1f; Drive(p, 1f); }
    }

    // Bigger or smaller (Giant, Rubber Titan): taller, not just fatter. The whole body is scaled round his hips, every
    // part is moved out (or in) to where it belongs at the new size, and each joint is told its attachment points again:
    // Unity works joint positions out in metres when they're set, so without that the joints would keep pulling the
    // parts back to their old distances and he'd only get wider. His legs (HumanMotion) and the camera follow the size.
    public float Size { get; private set; } = 1f;
    public void SetSize(float s)
    {
        s = Mathf.Clamp(s, 0.05f, 20f);
        if (Mathf.Abs(s - Size) < 0.0005f || parts == null) return;
        var hips = this[Bone.Pelvis];
        if (hips == null || hips.t == null) return;
        // he grows from the floor under him, not from his hips: growing round his hips pushed his feet down into the
        // floor, the physics shoved them back out, and the joints were remade round wherever they'd got to (gaps at
        // his joints for good). From the floor, his feet stay on it and he grows up.
        Vector3 c = hips.t.position;
        float below = GroundBelow(c, 3f * Size);
        if (below > -1e8f) c.y = below;
        // where every attached part is now, relative to the hips (severed bits lying about are left where they are)
        var keep = new Vector3[parts.Length]; var keepRot = new Quaternion[parts.Length];
        for (int i = 0; i < parts.Length; i++) if (parts[i] != null && parts[i].t != null) { keep[i] = parts[i].t.position; keepRot[i] = parts[i].t.rotation; }
        float r = s / Size; Size = s;
        Vector3 local = transform.InverseTransformPoint(c);
        transform.localScale = Vector3.one * s;
        transform.position = c - transform.rotation * Vector3.Scale(local, Vector3.one * s);
        for (int i = 0; i < parts.Length; i++)
        {
            var p = parts[i];
            if (p == null || p.t == null) continue;
            Vector3 to = p.severed ? keep[i] : c + (keep[i] - c) * r;
            p.t.position = to; p.t.rotation = keepRot[i];
            if (p.rb != null) { p.rb.position = to; p.rb.rotation = keepRot[i]; }
        }
        // and every part put back exactly on its joint, hips outwards (parents come before their children in parts[]),
        // so even if something was stuck or pushed, the joints are remade where they belong and any gap closes.
        // (Not a part whose joint can stretch: an Elastic arm stays as long as it is.)
        for (int i = 0; i < parts.Length; i++)
        {
            var p = parts[i];
            if (p == null || p.t == null || p.severed || p.parent == null || p.parent.severed || p.parent.t == null) continue;
            if (p.joint != null && p.joint.xMotion != ConfigurableJointMotion.Locked) continue;
            Vector3 at = p.parent.t.TransformPoint(specs[i].jointInParent);
            p.t.position = at; if (p.rb != null) p.rb.position = at;
        }
        Physics.SyncTransforms();
        // Every joint is made again, now that the parts are where they belong at the new size. Unity works a joint's
        // attachment points out in metres when the joint is made and never again, so the old joints kept pulling the
        // parts back to their old distances (bigger parts, same height). A new joint starts from where the parts are now.
        foreach (var p in parts)
        {
            if (p == null || p.joint == null || p.severed || p.parent == null || p.parent.rb == null) continue;
            var old = p.joint;
            var lin = old.xMotion; var limit = old.linearLimit;
            p.joint = null;
            DestroyImmediate(old);
            lastDrive[(int)p.id] = -1f;
            // A joint measures every pose from how the two parts sat when it was made, so it has to be made with the
            // part in its standing pose (lined up with its parent, as when he was built), then put back how it was.
            // Made in a bent pose, that bend would become his new "straight" and he'd crumple (the Titan bug).
            Quaternion now = p.t.rotation;
            p.t.rotation = p.parent.t.rotation; if (p.rb != null) p.rb.rotation = p.parent.t.rotation;
            Physics.SyncTransforms();
            MakeJoint(p);
            p.t.rotation = now; if (p.rb != null) p.rb.rotation = now;
            if (lin != ConfigurableJointMotion.Locked) { p.joint.xMotion = lin; p.joint.yMotion = lin; p.joint.zMotion = lin; p.joint.linearLimit = limit; }
            if (p.frozen) { p.frozen = false; Freeze(p, true); }
        }
        var m = GetComponent<HumanMotion>(); if (m != null) m.sizeScale = s;
        // small, the physics needs to notice contact sooner relative to him (its default is set for a normal man)
        foreach (var p in parts) if (p != null && p.col != null) p.col.contactOffset = Mathf.Clamp(0.01f * s, 0.0015f, 0.01f);
        if (HumanCamera.Main != null && HumanCamera.Main.target == this) HumanCamera.Main.scale = Mathf.Max(0.35f, s);
    }

    // the top of whatever is under a point that isn't him (very low if nothing)
    static readonly RaycastHit[] groundHits = new RaycastHit[16];
    float GroundBelow(Vector3 at, float range)
    {
        CollisionBubbles.Ray(at + Vector3.up * 0.05f, Vector3.down, range);
        int n = Physics.RaycastNonAlloc(at + Vector3.up * 0.05f, Vector3.down, groundHits, range, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue, y = -1e9f;
        for (int i = 0; i < n; i++)
        {
            var h = groundHits[i];
            if (Owns(h.collider) || PartOf(h.collider) != null) continue;
            if (h.distance < best) { best = h.distance; y = h.point.y; }
        }
        return y;
    }

    // heavier or lighter (Density, Giant): his weight and his muscles change together, so he moves the same, but
    // he hits, lands and gets pushed about like something that weighs that much
    public float MassScale { get; private set; } = 1f;
    // how hard he is when he hits something (0 flesh, which squashes and takes most of a blow itself; 1 steel, which
    // puts nearly all of it into what it hits: Impacts). Density's iron sets it.
    public float ImpactHardness;
    public void SetMassScale(float k)
    {
        k = Mathf.Max(0.05f, k);
        if (Mathf.Abs(k - MassScale) < 0.001f) return;
        float r = k / MassScale; MassScale = k;
        foreach (var p in parts) if (p.rb != null && !p.severed) p.rb.mass = p.mass * k;
        TotalMass *= r; strength *= r;
        for (int i = 0; i < lastDrive.Length; i++) lastDrive[i] = -1f;
        foreach (var p in parts) if (!p.severed && !p.frozen) Drive(p, 1f);
    }

    static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) + Mathf.Abs(a.a - b.a) < 0.004f;

    // a power's look over every part: a material colour (a = how much) and a glow
    public void SetFx(Color col, Color glow) { foreach (var p in parts) SetFx(p, col, glow); }
    public void SetFx(BonePart p, Color col, Color glow)
    {
        if (p == null || p.rends == null) return;
        if (p.fxSet && Same(p.fxCol, col) && Same(p.fxGlow, glow)) return;   // nothing changed: skip the upload
        p.fxSet = true; p.fxCol = col; p.fxGlow = glow;
        if (p.block == null) p.block = new MaterialPropertyBlock();
        p.block.SetColor("_FxCol", col); p.block.SetColor("_FxGlow", glow);
        p.SetBlock(p.block);
    }

    void Ignore(Bone x, Bone y)
    {
        if (!ignored.Contains((x, y))) ignored.Add((x, y));
        if (this[x].col != null && this[y].col != null) Physics.IgnoreCollision(this[x].col, this[y].col, true);
    }

    // cut a part off at its joint: it and everything below it fall free
    public void Detach(BonePart p)
    {
        if (p.joint == null || p.severed) return;
        Destroy(p.joint); p.joint = null;
        MarkSevered(p);
        if (Detached != null) Detached(p);
    }

    // this part and everything below it no longer belong to his working body
    public void MarkSevered(BonePart p)
    {
        p.severed = true;
        Drive(p, 0.04f);
        if (p.t != null && p.t.GetComponent<CorpseFreeze>() == null) p.t.gameObject.AddComponent<CorpseFreeze>();   // settles, then freezes
        if (p.t != null && p.t.GetComponent<Melt>() == null) p.t.gameObject.AddComponent<Melt>();                   // with Regeneration: melts away
        if (lostLook != null && p.t != null)
        {
            // lost as goo: it looks like goo, and melts into a puddle
            if (p.rends != null) foreach (var r in p.rends) if (r != null) r.sharedMaterial = lostLook;
            var m = p.t.GetComponent<Melt>(); if (m != null) m.ooze = true;
        }
        foreach (var c in p.children) MarkSevered(c);
    }

    public bool Attached(BonePart p) => !p.severed;

    static readonly List<VoxelGrid> rebuilt = new List<VoxelGrid>();

    void LateUpdate()
    {
        using var perf = PerfLog.Time(this, "LateUpdate");
        // every wounded slab of every part is rebuilt at the same time, on all the processor's cores (Burst jobs)
        rebuilt.Clear();
        foreach (var p in parts) Refresh(p);
        foreach (var p in loose) if (p.t != null) Refresh(p);
        SurfaceBuilder.Run();
        foreach (var g in rebuilt) g.Rebuilt();
    }

    void Refresh(BonePart p)
    {
        if (p.grid == null) return;
        if (p.grid.dirty) { p.grid.QueueSections(p.meshes, p.id); rebuilt.Add(p.grid); }
        if (p.grid.paintDirty && Time.time >= p.repaintT) { UploadPaint(p); p.repaintT = Time.time + 0.08f; }
        if (p.grid.toughDirty) UploadTough(p);
    }

    // ------------------------------------------------------------------ painting and denting (used by the gore)
    // paint soaked into him: channel 0 blood, 1 bruise (2, torn flesh, now shows by itself where he's torn open)
    public void Paint(BonePart p, Vector3 local, float radius, int channel, float amount)
    {
        if (p.grid == null || channel > 1 || amount <= 0f) return;
        if (channel == 1) amount /= p.grid.ToughAt(local);   // toughened skin (regeneration) bruises less
        p.grid.Soak(local, radius, amount, channel);
    }

    // a stroke of paint from a to b
    public void Streak(BonePart p, Vector3 a, Vector3 b, float radius, int channel, float amount)
    {
        int n = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / (radius * 0.5f)));
        for (int i = 0; i <= n; i++) Paint(p, Vector3.Lerp(a, b, (float)i / n), radius, channel, amount);
    }

    // push the surface in around a point (blunt hits)
    public void Dent(BonePart p, Vector3 local, float radius, float depth) { if (p.grid != null) p.grid.Dent(local, radius, depth / p.grid.ToughAt(local)); }

}

// Remembers what each part touches this physics step, and turns hard hits into damage.
public class BoneContact : MonoBehaviour
{
    public HumanBody body; public BonePart part;
    public bool touching;          // touching anything that is not him
    public Vector3 normal = Vector3.up;
    public Collider touched;
    public void Init(HumanBody b, BonePart p) { body = b; part = p; }

    void OnCollisionEnter(Collision c)
    {

        using var perf = PerfLog.Time(this, "OnCollisionEnter");
        if (body.Owns(c.collider)) return;
        Note(c);
        if (body.Bumped != null) body.Bumped(part, c);
        var h = body.GetComponent<HumanHealth>();
        if (h != null) h.Impact(part, c);
    }
    void OnCollisionStay(Collision c)
    {
        using var perf = PerfLog.Time(this, "OnCollisionStay");
        if (body.Owns(c.collider)) return;
        Note(c);
        if (gore == null) gore = body.GetComponent<HumanGore>();
        if (gore != null) gore.Rub(part, c);
    }
    HumanGore gore;

    void Note(Collision c)
    {
        touching = true; touched = c.collider;
        if (c.contactCount > 0)
        {
            var cp = c.GetContact(0);
            Vector3 n = cp.normal;
            if (Vector3.Dot(n, transform.position - cp.point) < 0f) n = -n;
            normal = n;
        }
    }
    public void Clear() { touching = false; touched = null; }
}
