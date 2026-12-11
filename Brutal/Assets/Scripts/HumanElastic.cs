// The Elastic power, doing whatever the power tree (HumanPowers) has unlocked:
//   Elastic        hold Left or Right mouse and that hand shoots out to what you aim at (up to 3 m) and grabs it. Aim at
//                  nothing in reach and the arm doesn't stretch. Let go: the arm drops and reels back in like a fishing
//                  line. F: a rubber punch.
//   Reach I-III    5, 8, 12 m. II: holding on pulls the thing in. III: grab walls and ledges and get pulled to them.
//   Slingshot      I: E grabs the floor either side of you. Walk back (or forward): the further you go the harder it
//                  gets, up to your reach. E again lets go and fires you the other way, harder the further you went.
//                  II: holding something? E flings it instead. 3 s cooldown.
//   Bounce         I: no fall damage, he bounces. II: blunt hits do half. III: bullets bounce off him.
//   Wrap           yank: holding anything that can move, sweep your aim to swing it and let go to throw them (II: twice as
//                  strong). 7.5 s rest after a throw. Your grip can't be broken.
//   Rubber Titan   X: grows half as big again for 10 s, reach 1.5x, every punch launches. 20 s cooldown.
// How the stretch works: the hand stays one physics body joined to the forearm, and that joint is let out like a rubber
// band. While stretched, his own upper arm and forearm are drawn stretched along a rope that hangs from the shoulder to
// the hand (same shape, longer, a little thinner), sagging when slack and bending round corners it wraps on. Holding on with both hands he hangs calmly, and if his arms
// are fully out his chest and belly stretch a little too. Cheap: no extra physics bodies.
// HumanSandbox puts it on him.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(HumanBody))]
public class HumanElastic : MonoBehaviour
{
    [Tooltip("How fast a reaching hand shoots out, m/s")] public float shootSpeed = 24f;
    [Tooltip("How fast a rubber punch flies, m/s")] public float punchSpeed = 34f;
    [Tooltip("How fast an arm reels back in at first, and at most, m/s")] public Vector2 reelSpeed = new Vector2(1.5f, 12f);
    [Tooltip("How long a let-go arm lies there before reeling in, s")] public float flopTime = 0.35f;
    [Tooltip("How fast Space reels in what you hold (or you to it), m/s (Reach II)")] public float reelInSpeed = 16f;
    [Tooltip("Slingshot launch speed, barely stretched to fully stretched, m/s")] public Vector2 slingSpeed = new Vector2(12f, 60f);
    [Tooltip("Slingshot cooldown, s")] public float slingCooldown = 10f;
    [Tooltip("How much bouncier he is with Bounce (0 none, 1 perfect bounce)")] [Range(0f, 1f)] public float bounciness = 0.7f;
    public const float TitanTime = 10f, TitanCooldown = 20f, TitanSize = 1.5f, TitanPuff = 0.012f;

    // read by HumanHealth and the bullets (HumanDamage.Shoot)
    public bool NoFallDamage => On && pw.BounceLevel >= 1;
    public float BluntScale => On && pw.BounceLevel >= 2 ? 0.5f : 1f;
    public bool BulletsBounce => On && pw.BounceLevel >= 3;
    public bool Titan => Time.time < titanEnd;

    HumanBody body; HumanMotion motion; HumanHealth health; HumanPowers pw;
    bool On => pw != null && pw.Has(HumanPowers.Elastic);

    enum Mode { Rest, Reach, Punch, Back, Sling }
    class Arm
    {
        public int side; public Mode mode; public float limit, travelled, backT; public Vector3 dir; public bool hit;
        public readonly List<Vector3> bends = new List<Vector3>();   // corners the rubber arm is wrapped round
        public FixedJoint pin;                                        // slingshot: the hand held to the floor
        public bool bent, wasHeld, ropeOn;
        public readonly Vector3[] node = new Vector3[RopeN], prev = new Vector3[RopeN];                                     // drawn bent along the rope
        public BonePart Hand(HumanBody b) => b[side < 0 ? Bone.HandL : Bone.HandR];
        public BonePart Lower(HumanBody b) => b[side < 0 ? Bone.LowerArmL : Bone.LowerArmR];
        public BonePart Upper(HumanBody b) => b[side < 0 ? Bone.UpperArmL : Bone.UpperArmR];
    }
    readonly Arm[] arms = { new Arm { side = -1 }, new Arm { side = 1 } };
    const int RopeN = 20;
    float scrollAcc; bool reelHeld;
    float titanEnd = -100f, titanReady, puff;
    bool wasOn; float nextSizeStep; int lastPunch = -1;
    bool punchQueued, eQueued;
    // slingshot
    bool slinging; Vector3 slingMid, slingStart; float slingReady, noGrabUntil;
    // hanging from two holds
    bool hanging, hangingBoth; float torsoStretch;
    // wrapped people: their arms held stiff while wrapped
    bool bouncy; readonly Dictionary<Collider, (float b, PhysicsMaterialCombine c)> oldBounce = new Dictionary<Collider, (float, PhysicsMaterialCombine)>();
    static readonly RaycastHit[] rayHits = new RaycastHit[32];
    static readonly Collider[] near = new Collider[16];

    void Awake() { body = GetComponent<HumanBody>(); motion = GetComponent<HumanMotion>(); health = GetComponent<HumanHealth>(); }

    void Start()
    {
        if (motion == null) return;
        // a stretched hand only grabs walls and pillars with Reach III; at arm's length it grabs anything, like before
        motion.CanGrabThing = (side, c) =>
        {
            var a = side < 0 ? arms[0] : arms[1];
            if (On && (slinging || Time.time < noGrabUntil)) return false;   // no grabbing while slingshotting, or just after
            if (!On || a.limit < 0.1f || c.attachedRigidbody != null) return true;
            return pw.GrabWalls;
        };
    }

    // ---------------------------------------------------------------- input
    void Update()
    {
        pw = HumanPowers.Instance;
        if (!On || HumanPowers.MenuOpen) return;
        var k = Keyboard.current; if (k == null) return;
        bool alive = health == null || !health.IsDead;
        if (!alive) return;
        if (k.fKey.wasPressedThisFrame) punchQueued = true;
        if (k.zKey.wasPressedThisFrame) Rip();
        if (Mouse.current != null) scrollAcc += Mouse.current.scroll.ReadValue().y;
        // hold Space while holding on with one stretched arm: it reels in for as long as Space is held (Reach II),
        // instead of jumping. Holding on with both hands, Space does nothing (the scroll wheel works both arms).
        int holds = 0; bool stretchedHold = false;
        foreach (var a in arms) if (motion != null && motion.GrabJoint(a.side) != null) { holds++; if (a.limit > 0.3f) stretchedHold = true; }
        bool spaceReels = stretchedHold && holds == 1 && pw.PullIn;
        if (motion != null) motion.noJump = spaceReels || holds == 2;
        reelHeld = spaceReels && k.spaceKey.isPressed;
        if (k.eKey.wasPressedThisFrame) eQueued = true;
        if (pw.Has(HumanPowers.Titan) && k.xKey.wasPressedThisFrame && Time.time >= titanReady)
        {
            titanEnd = Time.time + TitanTime; titanReady = titanEnd + TitanCooldown;
        }
    }

    // ---------------------------------------------------------------- the arms
    // Bounce makes his body bouncy, his fists too, and a bouncy rubber fist sprang back off a wall or the floor before
    // the punch could land: while it's punching, the hand has its own material that doesn't bounce
    readonly Dictionary<Collider, PhysicsMaterial> handMat = new Dictionary<Collider, PhysicsMaterial>();
    PhysicsMaterial deadFist;
    void FistBounce()
    {
        foreach (var a in arms)
        {
            var hand = a.Hand(body);
            if (hand == null || hand.col == null || hand.severed) continue;
            bool punching = On && a.mode == Mode.Punch;
            if (punching)
            {
                if (!handMat.ContainsKey(hand.col)) handMat[hand.col] = hand.col.sharedMaterial;
                if (deadFist == null) deadFist = new PhysicsMaterial("Fist") { bounciness = 0f, bounceCombine = PhysicsMaterialCombine.Minimum, dynamicFriction = 0.6f, staticFriction = 0.6f };
                if (hand.col.sharedMaterial != deadFist) hand.col.sharedMaterial = deadFist;
            }
            else if (handMat.TryGetValue(hand.col, out var m)) { hand.col.sharedMaterial = m; handMat.Remove(hand.col); }
        }
    }

    void FixedUpdate()
    {
        FistBounce();
        pw = HumanPowers.Instance;
        if (body.parts == null) return;
        if (!On) { if (wasOn) { wasOn = false; Reset(); } return; }
        wasOn = true;
        float dt = Time.fixedDeltaTime;
        SetBouncy(pw.BounceLevel >= 1);
        if (motion != null) motion.unbreakableGrip = pw.Has(HumanPowers.Wrap1);
        // Titan grows in a few steps (each step rebuilds his joints)
        float wantSize = Titan ? TitanSize : 1f;
        if (Mathf.Abs(body.Size - wantSize) > 0.001f && Time.time >= nextSizeStep) { nextSizeStep = Time.time + 0.06f; body.SetSize(Mathf.MoveTowards(body.Size, wantSize, 0.1f)); }
        float reach = pw.ReachDistance * (Titan ? 1.5f : 1f);
        Vector3 aimFrom, aimDir; Aim(out aimFrom, out aimDir);

        if (eQueued) { eQueued = false; PressE(aimDir, reach); }
        if (slinging) SlingStep(reach);

        Yank(aimFrom, aimDir);
        // F: a rubber punch with a free hand
        if (punchQueued)
        {
            punchQueued = false;
            // left and right in turn (whichever is free if the other is busy)
            var first = lastPunch < 0 ? arms[1] : arms[0]; var second = lastPunch < 0 ? arms[0] : arms[1];
            var a = Free(first) ? first : Free(second) ? second : null;
            if (a != null) lastPunch = a.side;
            if (a != null && !slinging) { a.mode = Mode.Punch; a.travelled = 0f; a.hit = false; a.dir = aimDir; }
        }

        // the scroll wheel, turned into metres of arm: one notch is 0.4 m (some mice report 120 a notch, some 1)
        float notches = Mathf.Abs(scrollAcc) >= 50f ? scrollAcc / 120f : scrollAcc;
        scrollAcc = 0f;
        float reel = notches * 0.4f;

        int heldStatic = 0;
        foreach (var a in arms) if (motion != null && motion.GrabJoint(a.side) != null && IsStatic(Holding(a))) heldStatic++;
        hangingBoth = heldStatic == 2;
        hanging = hangingBoth && motion != null && !motion.Grounded;
        if (motion != null) { motion.floating = hanging || slinging; motion.noControl = hanging; }

        foreach (var a in arms)
        {
            var hand = a.Hand(body); var lower = a.Lower(body);
            if (hand.severed || lower.severed || hand.joint == null) { a.mode = Mode.Rest; a.limit = 0f; a.bends.Clear(); continue; }
            bool held = motion != null && motion.GrabJoint(a.side) != null;
            bool reaching = motion != null && motion.Reaching(a.side);
            if (motion != null) { if (a.side < 0) motion.aimL = a.mode == Mode.Punch; else motion.aimR = a.mode == Mode.Punch; }
            Vector3 wrist = lower.World(lower.b);
            Vector3 handPos = hand.t.position;

            switch (a.mode)
            {
                case Mode.Rest:
                    if (reaching) { a.mode = Mode.Reach; break; }
                    // not stretching and not holding anything: the hand belongs on the end of the arm. If it's been left
                    // off it (a floating hand), it's brought back and the wrist only locks once it's there.
                    if (!held && a.bends.Count > 0) { a.limit = Mathf.Max(a.limit, Vector3.Distance(wrist, handPos)); ReelAlong(a, hand, reelSpeed.y, dt); }
                    else if (!held)
                    {
                        float gap = Vector3.Distance(wrist, handPos);
                        if (gap > 0.03f)
                        {
                            a.limit = gap;
                            Vector3 home = (wrist - handPos) / gap;
                            hand.rb.linearVelocity = Vector3.Lerp(hand.rb.linearVelocity, home * Mathf.Min(10f, gap / dt * 0.5f) + lower.rb.linearVelocity, 0.6f);
                        }
                        else a.limit = 0f;
                    }
                    break;
                case Mode.Reach:
                    if (!reaching) { a.mode = Mode.Back; a.backT = 0f; a.wasHeld = false; break; }
                    if (held)
                    {
                        // the moment it grabs, the arm's length right then is as long as it gets: it never lets out
                        // by itself after that, so he can swing from it
                        if (!a.wasHeld) { a.wasHeld = true; a.limit = Mathf.Clamp(Vector3.Distance(wrist, handPos), 0.02f, reach); }
                        // hold Space: reel in while it's held (Reach II). Scroll down: shorter, scroll up: longer (up to
                        // his reach). Holding with both hands, the scroll works both arms together, and with both hands
                        // on things that don't move it can't be shortened past what would pull him apart.
                        if (reelHeld) Reel(a, handPos, wrist);
                        if (reel != 0f) a.limit = Mathf.Clamp(a.limit + reel, MinLimit(a), reach);
                        break;
                    }
                    a.wasHeld = false;
                    // fly out to what he's aiming at, but only if it's within reach: no stretching into thin air
                    if (Target(aimFrom, aimDir, wrist, reach, out Vector3 target))
                    {
                        Vector3 to = target - handPos;
                        float want = Mathf.Min(reach, (target - wrist).magnitude + 0.1f);
                        a.limit = Mathf.MoveTowards(a.limit, want, shootSpeed * dt);
                        if (to.magnitude > 0.05f) hand.rb.linearVelocity = Vector3.Lerp(hand.rb.linearVelocity, to.normalized * Mathf.Min(shootSpeed, to.magnitude / dt * 0.5f), 0.6f);
                    }
                    else a.limit = Mathf.MoveTowards(a.limit, 0f, shootSpeed * dt);
                    break;
                case Mode.Punch:
                {
                    a.limit = Mathf.Min(reach, a.limit + punchSpeed * dt);
                    hand.rb.linearVelocity = a.dir * punchSpeed;
                    a.travelled += punchSpeed * dt;
                    if (!a.hit && HitWith(hand, a.dir)) a.hit = true;
                    if (a.hit || a.travelled >= reach) { a.mode = Mode.Back; a.backT = flopTime * 0.6f; }
                    break;
                }
                case Mode.Back:
                    if (reaching && !a.hit) { a.mode = Mode.Reach; break; }
                    // let go: the arm drops where it is, then reels in like a fishing line, slowly at first
                    a.backT += dt;
                    if (a.backT > flopTime)
                    {
                        float k = Mathf.Clamp01((a.backT - flopTime) / 1.2f);
                        float rs = Mathf.Lerp(reelSpeed.x, reelSpeed.y, k * k);
                        a.limit = Mathf.MoveTowards(a.limit, 0f, rs * dt);
                        if (!held) ReelAlong(a, hand, rs, dt);
                    }
                    if (a.limit <= 0.001f) { a.mode = Mode.Rest; a.bends.Clear(); }
                    break;
                case Mode.Sling:
                    break;
            }
            Bends(a, wrist, handPos);
            bool loose = a.limit > 0.15f && (held || a.mode == Mode.Sling);
            if (motion != null) { if (a.side < 0) motion.looseArmL = loose; else motion.looseArmR = loose; }
            SetLimit(a, a.limit, wrist, handPos, loose);
            if (a.limit > 0.03f) { hand.rubberUntil = Time.time + 0.4f; lower.rubberUntil = Time.time + 0.4f; a.Upper(body).rubberUntil = Time.time + 0.4f; }
        }
        Swing(dt);
        Torso(reach, dt);
    }

    void Reset()
    {
        foreach (var a in arms) { a.mode = Mode.Rest; a.limit = 0f; a.bends.Clear(); Unpin(a); if (a.Hand(body).joint != null) SetLimit(a, 0f, Vector3.zero, Vector3.zero); }
        SetBouncy(false);
        if (motion != null && (hanging || slinging)) { motion.floating = false; motion.noControl = false; }
        if (motion != null) { motion.unbreakableGrip = false; motion.noJump = false; motion.speedScale = 1f; motion.looseArmL = motion.looseArmR = false; }
        hanging = false; slinging = false;
        if (body.Size != 1f) body.SetSize(1f);   // back from Rubber Titan
        torsoStretch = 0f; StretchTorso(0f);
        yanked = null; yankedRb = null;
    }

    // Swinging: hanging in the air from something that doesn't move, WASD pumps the swing (pushes him along the arc,
    // never along the arm), so you can build momentum back and forth, let go at the top of the forward swing, grab
    // the next thing with the other hand and swing on across the arena.
    [Tooltip("How hard WASD pumps a swing, m/s²")] public float swingPump = 2.5f;
    void Swing(float dt)
    {
        if (motion == null || motion.Grounded || slinging || reelHeld) return;
        Arm by = null;
        foreach (var a in arms) if (a.mode == Mode.Reach && motion.GrabJoint(a.side) != null && IsStatic(Holding(a)) && a.limit > 0.3f) by = a;
        if (by == null) return;
        Vector3 pivot = by.Hand(body).t.position, c = body[Bone.Chest].t.position;
        Vector3 arm = (pivot - c).normalized;
        motion.floating = true; motion.noControl = true;     // no stepping or balancing in mid-air: he just swings
        Vector3 push = Vector3.ProjectOnPlane(motion.Wish, arm);
        if (push.sqrMagnitude < 1e-4f) return;
        foreach (var p in body.parts) if (!p.severed && p.rb != null && p != by.Hand(body)) p.rb.AddForce(push * swingPump, ForceMode.Acceleration);
    }

    // Reeling in (hold Space): the pull goes straight onto his whole body (or onto what he's holding, if it can move),
    // smoothly up to reelInSpeed, and the arm just shortens to keep up. Shortening the arm and letting the wrist joint
    // drag a 70 kg body by a 0.5 kg hand is what made the limbs go crazy.
    void Reel(Arm a, Vector3 handPos, Vector3 wrist)
    {
        var held = Holding(a);
        var chest = body[Bone.Chest];
        Vector3 d = handPos - chest.t.position; float dist = d.magnitude;
        if (dist < 0.4f) return;
        Vector3 dir = d / dist;
        var who = PowerFx.Owner(held);
        bool pullThing = held != null && !held.isKinematic && (who != null ? who.TotalMass : held.mass) < body.TotalMass * 1.5f;
        if (pullThing)
        {
            // bring it to him
            if (who != null)
            {
                float v = Vector3.Dot(who[Bone.Chest].rb.linearVelocity, -dir);
                float acc = Mathf.Clamp((reelInSpeed - v) * 6f, 0f, 70f);
                foreach (var p in who.parts) if (!p.severed && p.rb != null) p.rb.AddForce(-dir * acc, ForceMode.Acceleration);
            }
            else
            {
                float v = Vector3.Dot(held.linearVelocity, -dir);
                CorpseFreeze.Wake(held);
                held.AddForce(-dir * Mathf.Clamp((reelInSpeed - v) * 6f, 0f, 70f), ForceMode.Acceleration);
            }
        }
        else
        {
            // take him to it
            float v = Vector3.Dot(chest.rb.linearVelocity, dir);
            float acc = Mathf.Clamp((reelInSpeed - v) * 6f, 0f, 70f);
            var hand = a.Hand(body);
            foreach (var p in body.parts) if (!p.severed && p.rb != null && p != hand) p.rb.AddForce(dir * acc - Physics.gravity * 0.6f, ForceMode.Acceleration);
            if (motion != null) { motion.noControl = true; motion.floating = true; }
        }
        // the arm follows: never longer than it now is
        a.limit = Mathf.Max(0.02f, Mathf.Min(a.limit, Vector3.Distance(wrist, handPos) + 0.03f));
    }

    // the shortest an arm can be reeled with the scroll wheel: holding two things that can't move, the arms together
    // must still reach from one to the other
    float MinLimit(Arm a)
    {
        if (!hangingBoth) return 0.02f;
        var L = arms[0]; var R = arms[1];
        Vector3 hl = L.Hand(body).t.position, hr = R.Hand(body).t.position;
        float span = Vector3.Distance(L.Lower(body).World(L.Lower(body).b), R.Lower(body).World(R.Lower(body).b));
        float need = Vector3.Distance(hl, hr) - span;
        return Mathf.Max(0.02f, need * 0.5f + 0.05f);
    }

    static bool IsStatic(Rigidbody rb) => rb == null || rb.isKinematic;
    bool Free(Arm a) => a.mode == Mode.Rest && (motion == null || (motion.GrabJoint(a.side) == null && !motion.HandBusy(a.side))) && !a.Hand(body).severed;
    Rigidbody Holding(Arm a) { var j = motion != null ? motion.GrabJoint(a.side) : null; return j != null ? j.connectedBody : null; }

    // ---------------------------------------------------------------- the rubber band (the wrist joint)
    // let the wrist joint out (0 = a normal wrist). Wrapped round corners, the straight line from wrist to hand is shorter
    // than the arm really is, so the joint is let out that much less.
    void SetLimit(Arm a, float limit, Vector3 wrist, Vector3 hand, bool soft = false)
    {
        var j = a.Hand(body).joint;
        if (j == null) return;
        float eff = limit;
        if (a.bends.Count > 0)
        {
            float path = 0f; Vector3 prev = wrist;
            foreach (var b in a.bends) { path += Vector3.Distance(prev, b); prev = b; }
            path += Vector3.Distance(prev, hand);
            eff = Mathf.Max(0.02f, limit - (path - Vector3.Distance(wrist, hand)));
            // wrapped round a corner, the joint can only pull the hand straight at the wrist, which is through the
            // wall or ceiling it's wrapped round: it never pulls shorter than the hand is now. Reeling in moves the
            // hand back along the arm's path instead (ReelAlong).
            eff = Mathf.Max(eff, Vector3.Distance(wrist, hand) + 0.01f);
        }
        var m = eff > 0.005f ? ConfigurableJointMotion.Limited : ConfigurableJointMotion.Locked;
        if (j.xMotion != m) { j.xMotion = m; j.yMotion = m; j.zMotion = m; }
        if (m == ConfigurableJointMotion.Limited) j.linearLimit = new SoftJointLimit { limit = eff, bounciness = 0f, contactDistance = 0.01f };
        // holding his weight: a stiff spring instead of a hard stop, so the arm takes the load smoothly instead of
        // the solver kicking the light hand and forearm about (a few centimetres of give at most)
        float k = soft ? body.TotalMass * 350f : 0f;
        if (Mathf.Abs(j.linearLimitSpring.spring - k) > 1f) j.linearLimitSpring = new SoftJointLimitSpring { spring = k, damper = soft ? body.TotalMass * 30f : 0f };
    }

    // the arm bends round the corners of walls and pillars between his shoulder and his hand, and comes off them again
    static readonly RaycastHit[] bendHits = new RaycastHit[8];
    void Bends(Arm a, Vector3 wrist, Vector3 hand)
    {
        if (a.limit < 0.2f && (a.bends.Count == 0 || Clear(wrist, hand))) { a.bends.Clear(); return; }
        Vector3 from = a.bends.Count > 0 ? a.bends[a.bends.Count - 1] : wrist;
        // come off the last corner when the arm can see past it again
        if (a.bends.Count > 0)
        {
            Vector3 before = a.bends.Count > 1 ? a.bends[a.bends.Count - 2] : wrist;
            if (Clear(before, hand)) { a.bends.RemoveAt(a.bends.Count - 1); return; }
        }
        // wrap round a new corner when something solid gets in the way
        if (a.bends.Count < 6 && Blocked(from, hand, out RaycastHit h))
        {
            Vector3 corner = h.point + h.normal * 0.05f;
            if ((corner - from).sqrMagnitude > 0.04f && (corner - hand).sqrMagnitude > 0.04f) a.bends.Add(corner);
        }
    }
    bool Blocked(Vector3 a, Vector3 b, out RaycastHit hit)
    {
        hit = default;
        Vector3 d = b - a; float len = d.magnitude;
        if (len < 0.15f) return false;
        int n = Physics.SphereCastNonAlloc(a, 0.03f, d / len, bendHits, len - 0.12f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var c = bendHits[i].collider;
            if (body.Owns(c) || c.attachedRigidbody != null || bendHits[i].distance <= 0f) continue;   // only walls, pillars, the floor
            if (bendHits[i].distance < best) { best = bendHits[i].distance; hit = bendHits[i]; }
        }
        return best < float.MaxValue;
    }
    bool Clear(Vector3 a, Vector3 b) => !Blocked(a, b, out _);

    // a hand round a corner coming back: it's drawn to the corner it's wrapped round (then the next), the way the
    // arm runs, never straight at the wrist through the wall
    void ReelAlong(Arm a, BonePart hand, float speed, float dt)
    {
        if (a.bends.Count == 0 || hand.rb == null) return;
        Vector3 to = a.bends[a.bends.Count - 1] - hand.t.position;
        float d = to.magnitude;
        if (d < 0.02f) return;
        hand.rb.linearVelocity = Vector3.Lerp(hand.rb.linearVelocity, to / d * Mathf.Min(speed, d / dt * 0.5f), 0.6f);
    }

    // ---------------------------------------------------------------- hanging from two holds
    // he hangs calmly (no flailing), and with both arms fully out his chest and belly give a little: the chest more,
    // because that's where the arms pull
    void Torso(float reach, float dt)
    {
        float want = 0f;
        if (hanging)
        {
            float taut = 0f;
            foreach (var a in arms)
            {
                var lower = a.Lower(body); var hand = a.Hand(body);
                if (lower.severed || hand.severed) continue;
                float d = Vector3.Distance(lower.World(lower.b), hand.t.position);
                if (a.limit >= reach - 0.05f) taut = Mathf.Max(taut, Mathf.Clamp01(d / Mathf.Max(0.1f, a.limit)));
            }
            want = taut > 0.97f ? 1f : 0f;
        }
        torsoStretch = Mathf.MoveTowards(torsoStretch, want, dt * 2f);
        StretchTorso(torsoStretch);
    }
    float lastTorso = -1f;
    void StretchTorso(float k)
    {
        if (Mathf.Abs(k - lastTorso) < 0.01f) return;
        lastTorso = k;
        Stretch(body[Bone.Chest], 0.07f * k);   // chest from belly
        Stretch(body[Bone.Spine], 0.035f * k);  // belly from hips
    }
    static void Stretch(BonePart p, float limit)
    {
        if (p == null || p.joint == null || p.severed) return;
        var j = p.joint;
        var m = limit > 0.003f ? ConfigurableJointMotion.Limited : ConfigurableJointMotion.Locked;
        if (j.xMotion != m) { j.xMotion = m; j.yMotion = m; j.zMotion = m; }
        if (m == ConfigurableJointMotion.Limited)
        {
            j.linearLimit = new SoftJointLimit { limit = limit, bounciness = 0f, contactDistance = 0.005f };
            j.linearLimitSpring = new SoftJointLimitSpring { spring = p.mass * 3000f, damper = p.mass * 120f };   // gives smoothly, no jitter
        }
    }

    // ---------------------------------------------------------------- slingshot
    void PressE(Vector3 aimDir, float reach)
    {
        if (!pw.Has(HumanPowers.Sling1)) return;
        if (slinging) { Fire(reach); return; }
        if (Time.time < slingReady) return;
        // Slingshot II: holding something? fling it where you aim
        if (pw.Has(HumanPowers.Sling2))
            foreach (var a in arms)
            {
                var rb = Holding(a);
                if (rb == null || rb.isKinematic) continue;
                motion.Release(a.side);
                CorpseFreeze.Wake(rb);
                var hb = PowerFx.Owner(rb);
                Vector3 v = (aimDir + Vector3.up * 0.15f).normalized * slingSpeed.y;
                if (hb != null && hb != body) { foreach (var p in hb.parts) if (!p.severed && p.rb != null) p.rb.linearVelocity = v; }
                else rb.linearVelocity = v * 1.2f;
                slingReady = Time.time + slingCooldown;
                return;
            }
        if (motion == null || !motion.Grounded) return;
        // grab the floor either side of him
        var chest = body[Bone.Chest].t;
        Vector3 right = Vector3.ProjectOnPlane(chest.right, Vector3.up).normalized;
        slingMid = Floor(body[Bone.Pelvis].t.position);
        slingStart = body[Bone.Pelvis].t.position;
        int pinned = 0;
        foreach (var a in arms)
        {
            var hand = a.Hand(body); var lower = a.Lower(body);
            if (hand.severed || lower.severed || hand.joint == null) continue;
            if (motion.GrabJoint(a.side) != null) motion.Release(a.side);
            Vector3 spot = Floor(slingMid + right * a.side * 0.75f) + Vector3.up * 0.04f;
            Vector3 wrist = lower.World(lower.b);
            a.limit = Vector3.Distance(wrist, spot) + 0.02f;
            a.mode = Mode.Sling; a.bends.Clear();
            SetLimit(a, a.limit, wrist, spot);
            hand.rb.position = spot; hand.t.position = spot; hand.rb.linearVelocity = Vector3.zero;
            a.pin = hand.t.gameObject.AddComponent<FixedJoint>();
            a.pin.connectedBody = null;
            hand.rb.isKinematic = true;   // the hands stay exactly where they grabbed the floor
            pinned++;
        }
        slinging = pinned > 0;
    }

    Vector3 Floor(Vector3 at)
    {
        CollisionBubbles.Ray(at + Vector3.up * 1.5f, Vector3.down, 6f);
        int n = Physics.RaycastNonAlloc(at + Vector3.up * 1.5f, Vector3.down, rayHits, 6f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue; Vector3 p = new Vector3(at.x, 0f, at.z);
        for (int i = 0; i < n; i++) if (!body.Owns(rayHits[i].collider) && rayHits[i].distance < best) { best = rayHits[i].distance; p = rayHits[i].point; }
        return p;
    }

    // while stretched: the further from where he grabbed the floor, the harder it pulls him back and the slower he walks
    float SlingStretch(out Vector3 back)
    {
        back = slingMid - body[Bone.Pelvis].t.position; back.y = 0f;
        return back.magnitude;
    }
    void SlingStep(float reach)
    {
        bool anyPinned = false;
        foreach (var a in arms) if (a.pin != null) anyPinned = true;
        if (!anyPinned || (health != null && health.IsDead)) { CancelSling(); return; }
        float s = SlingStretch(out Vector3 back);
        float k = Mathf.Clamp01(s / Mathf.Max(0.5f, reach));
        motion.speedScale = Mathf.Lerp(1f, 0.08f, Mathf.Sqrt(k));
        // the arms let out as far as he's walked, never past his reach
        foreach (var a in arms)
        {
            if (a.pin == null) continue;
            var lower = a.Lower(body); var hand = a.Hand(body);
            float d = Vector3.Distance(lower.World(lower.b), hand.t.position);
            a.limit = Mathf.Clamp(Mathf.Max(a.limit, d), 0.05f, reach + 0.3f);
        }
        if (s > 0.05f)
        {
            Vector3 pull = back / s * (k * k * 14f);
            foreach (var p in body.parts) if (!p.severed && p.rb != null && p.id != Bone.HandL && p.id != Bone.HandR) p.rb.AddForce(pull, ForceMode.Acceleration);
        }
    }
    void Fire(float reach)
    {
        float s = SlingStretch(out Vector3 back);
        float k = Mathf.Clamp01(s / Mathf.Max(0.5f, reach));
        CancelSling();
        slingReady = Time.time + slingCooldown;
        noGrabUntil = Time.time + 0.5f;
        if (s < 0.2f) return;
        // fired towards where the hands were (behind him if he walked forwards)
        Vector3 dir = (back / s + Vector3.up * 0.3f).normalized;
        Vector3 v = dir * Mathf.Lerp(slingSpeed.x, slingSpeed.y, Mathf.Sqrt(k));
        foreach (var p in body.parts) if (!p.severed && p.rb != null) p.rb.AddForce(v, ForceMode.VelocityChange);
    }
    void CancelSling()
    {
        slinging = false;
        if (motion != null) motion.speedScale = 1f;
        foreach (var a in arms) { Unpin(a); if (a.mode == Mode.Sling) { a.mode = Mode.Back; a.backT = 0f; } }
    }
    void Unpin(Arm a)
    {
        if (a.pin == null) return;
        Destroy(a.pin); a.pin = null;
        var hand = a.Hand(body); if (hand.rb != null && !hand.severed) hand.rb.isKinematic = false;
    }

    // ---------------------------------------------------------------- aiming, punching
    void Aim(out Vector3 from, out Vector3 dir)
    {
        var cam = Camera.main;
        if (cam != null) { from = cam.transform.position; dir = cam.transform.forward; }
        else { from = body[Bone.Chest].t.position; dir = body[Bone.Chest].t.forward; }
    }

    // the first thing (not him) along the aim; false if there's nothing within reach of the wrist
    bool Target(Vector3 from, Vector3 dir, Vector3 wrist, float reach, out Vector3 at)
    {
        float max = (from - wrist).magnitude + reach;
        CollisionBubbles.Ray(from, dir, max);
        int n = Physics.RaycastNonAlloc(from, dir, rayHits, max, ~0, QueryTriggerInteraction.Ignore);
        float best = max; at = from + dir * max; bool found = false;
        for (int i = 0; i < n; i++)
        {
            var h = rayHits[i];
            if (body.Owns(h.collider) || h.distance >= best) continue;
            best = h.distance; at = h.point; found = true;
        }
        return found && (at - wrist).magnitude <= reach;
    }

    bool HitWith(BonePart hand, Vector3 dir)
    {
        int n = Physics.OverlapSphereNonAlloc(hand.t.position, 0.14f * body.Size, near, ~0, QueryTriggerInteraction.Ignore);
        float k = Titan ? 4f : 1f;
        for (int i = 0; i < n; i++)
        {
            var c = near[i];
            if (body.Owns(c)) continue;
            Vector3 at = c.ClosestPoint(hand.t.position);
            var part = HumanBody.PartOf(c);
            if (part != null) { PowerFx.Hit(part, at, dir, 2.5f * k); return true; }
            var rb = c.attachedRigidbody;
            if (rb != null && c.GetComponent<VoxelHit>() == null) { CorpseFreeze.Wake(rb); rb.AddForceAtPosition(dir * 12f * k * Mathf.Min(rb.mass, 20f), at, ForceMode.Impulse); PowerWave.Impact(at, -dir, k); return true; }
            // a wall, a pillar or the floor: the punch stops there and knocks a crater in it. A normal rubber punch
            // knocks out 1 to 4 cubes; Rubber Titan's punch blows a proper crater and sends out a small shockwave.
            Vector3 normal = (hand.t.position - at).sqrMagnitude > 1e-6f ? (hand.t.position - at).normalized : -dir;
            if (Titan)
            {
                PowerWave.Crater(at, normal, 0.9f, c);
                PowerWave.Impact(at, normal, 3f);
                if (normal.y > 0.5f) PowerWave.Hit(at, 4f, 7f, body, 0f);
            }
            else
            {
                PowerWave.Knock(at, normal, Random.Range(2, 5), c);
                PowerWave.Impact(at, normal, 1.2f);
            }
            return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- yank (the Wrap upgrades)
    // Holding anything that can move (a person, a loose limb) with Wrap I, it's swung about on the end of your
    // arm by where you aim, like a physics gun: sweep your aim and let go mid-swing to throw it with that momentum.
    // Wrap II is twice as strong (faster swing, harder throw). After a throw it rests for yankCooldown seconds.
    [Tooltip("Yank: fastest a held thing is swung (Wrap I; Wrap II is twice this), m/s")] public float yankSpeed = 9f;
    [Tooltip("Yank: rest after a throw, s")] public float yankCooldown = 7.5f;
    HumanBody yanked; Rigidbody yankedRb; float yankDist, yankReady;
    // Wrap II: holding on to a wall, pillar or cover, Z rips a chunk out of it into that hand, to swing and throw like
    // anything else you yank. Only when the throw is ready, and the throw uses it up (the rest starts, no ripping or
    // yanking till it's over).
    Rigidbody ripped;
    void Rip()
    {
        if (!pw.Has(HumanPowers.Wrap2) || Time.time < yankReady || motion == null) return;
        foreach (var a in arms)
        {
            if (motion.GrabJoint(a.side) == null || Holding(a) != null) continue;     // holding the world, not a thing
            var hand = a.Hand(body);
            int n = Physics.OverlapSphereNonAlloc(hand.t.position, 0.16f * body.Size, near, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var vh = near[i].GetComponentInParent<VoxelHit>();
                if (vh == null || vh.world == null || vh.world.Loose) continue;
                var lump = vh.world.TearOff(hand.t.position, Titan ? 120 : 40);
                if (lump == null) return;
                lump.mass = Mathf.Min(lump.mass, Titan ? 400f : 60f);             // rubber can swing it
                ripped = lump;
                motion.Release(a.side);                                              // the hand takes the chunk next step
                PowerWave.Impact(hand.t.position, (body[Bone.Chest].t.position - hand.t.position).normalized, Titan ? 3f : 1.5f);
                return;
            }
        }
    }

    void Yank(Vector3 aimFrom, Vector3 aimDir)
    {
        HumanBody who = null; Rigidbody thing = null; Arm by = null;
        if (pw.Has(HumanPowers.Wrap1) && Time.time >= yankReady)
            foreach (var a in arms)
            {
                var rb = Holding(a);
                if (rb == null || rb.isKinematic) continue;
                var hb = PowerFx.Owner(rb);
                if (hb == body) continue;
                who = hb; thing = hb == null ? rb : null; by = a;
            }
        if (who != yanked || thing != yankedRb)
        {
            // let go of something being swung: that was a throw
            bool lettingGo = (yanked != null || yankedRb != null) && who == null && thing == null;
            if (lettingGo)
            {
                float k = pw.Has(HumanPowers.Wrap2) ? 1f : 0.5f;
                Rigidbody c = yanked != null ? yanked[Bone.Chest].rb : yankedRb;
                if (yankedRb != null && yankedRb == ripped) { yankReady = Time.time + yankCooldown; ripped = null; }   // a ripped chunk always uses it up
                if (c != null && c.linearVelocity.magnitude > 3f)
                {
                    Vector3 extra = c.linearVelocity * 0.25f * k;
                    if (yanked != null) { foreach (var p in yanked.parts) if (!p.severed && p.rb != null) p.rb.AddForce(extra, ForceMode.VelocityChange); PowerFx.Knock(yanked); }
                    else c.AddForce(extra, ForceMode.VelocityChange);
                    yankReady = Time.time + yankCooldown;
                }
            }
            yanked = who; yankedRb = thing;
            Vector3 at = who != null ? who[Bone.Chest].t.position : thing != null ? thing.worldCenterOfMass : Vector3.zero;
            if (who != null || thing != null) yankDist = Mathf.Max(1f, Vector3.Distance(body[Bone.Chest].t.position, at));
        }
        if (yanked == null && yankedRb == null) return;
        // where it's held: out along your aim, as far away as it was when you grabbed it. How heavy it is matters:
        // light things swing like a feather, heavy ones lag and sag. Rubber Titan lifts ten times as much.
        float mass = yanked != null ? yanked.TotalMass : yankedRb.mass;
        float lift = Mathf.Clamp((Titan ? 600f : 60f) / Mathf.Max(0.1f, mass), 0.1f, 2f);
        float strength = (pw.Has(HumanPowers.Wrap2) ? 2f : 1f) * lift;
        Vector3 target = by.Upper(body).t.position + aimDir * yankDist;
        Rigidbody core = yanked != null ? yanked[Bone.Chest].rb : yankedRb;
        if (core == null) return;
        Vector3 pos = yanked != null ? yanked[Bone.Chest].t.position : yankedRb.worldCenterOfMass;
        Vector3 want = Vector3.ClampMagnitude((target - pos) * 6f, yankSpeed * strength);
        Vector3 acc = Vector3.ClampMagnitude((want - core.linearVelocity) * 8f, 60f * strength) - Physics.gravity * 0.95f * Mathf.Min(1f, lift);
        if (yanked != null)
        {
            foreach (var p in yanked.parts) if (!p.severed && p.rb != null) { CorpseFreeze.Wake(p.rb); p.rb.AddForce(acc, ForceMode.Acceleration); }
            PowerFx.Knock(yanked);
        }
        else { CorpseFreeze.Wake(yankedRb); yankedRb.AddForce(acc, ForceMode.Acceleration); }
        by.limit = Mathf.Max(by.limit, Mathf.Min(pw.ReachDistance * (Titan ? 1.5f : 1f), yankDist + 0.5f));
    }

    // Bounce: every part of him gets bouncy
    void SetBouncy(bool on)
    {
        if (on == bouncy) return;
        bouncy = on;
        foreach (var p in body.parts)
        {
            if (p.col == null) continue;
            var m = p.col.sharedMaterial; if (m == null) continue;
            if (on) { oldBounce[p.col] = (m.bounciness, m.bounceCombine); m.bounciness = bounciness; m.bounceCombine = PhysicsMaterialCombine.Maximum; }
            else if (oldBounce.TryGetValue(p.col, out var o)) { m.bounciness = o.b; m.bounceCombine = o.c; }
        }
    }

    // ---------------------------------------------------------------- drawing the rubber arm
    static Mesh tube, ball;
    MaterialPropertyBlock tubeBlock;
    readonly List<Vector3> path = new List<Vector3>();

    void LateUpdate()
    {
        if (body.parts == null) return;
        // Rubber Titan: a slight puff on top of growing
        float wantPuff = On && Titan ? TitanPuff : 0f;
        if (!Mathf.Approximately(puff, wantPuff) || (puff > 0f && Time.frameCount % 30 == 0))
        {
            puff = Mathf.MoveTowards(puff, wantPuff, Time.deltaTime * 0.04f);
            foreach (var p in body.parts) if (p.block != null) { p.block.SetFloat("_Inflate", puff); p.SetBlock(p.block); }
        }
        foreach (var a in arms)
        {
            var hand = a.Hand(body); var lower = a.Lower(body); var upper = a.Upper(body);
            bool stretched = On && !hand.severed && !lower.severed && !upper.severed && (a.limit > 0.08f || a.mode == Mode.Sling);
            if (!stretched) { if (a.bent) Unbend(a); a.ropeOn = false; continue; }
            Vector3 sh = upper.t.position, end = hand.t.position;
            float restU = Vector3.Distance(upper.World(upper.a), upper.World(upper.b));
            float restL = Vector3.Distance(lower.World(lower.a), lower.World(lower.b));
            float rest = restU + restL;
            // the arm's line. In the slingshot it's dead straight (a loaded band) and round corners it follows them;
            // the rest of the time it's the soft rubber arm: it hangs and gives naturally between shoulder and hand,
            // and once you let go it goes slack, drops and gets dragged back in.
            path.Clear();
            if (a.mode == Mode.Sling || a.bends.Count > 0)
            {
                path.Add(sh); path.AddRange(a.bends); path.Add(end);
                a.ropeOn = false;
            }
            else
            {
                float straight = Vector3.Distance(sh, end);
                float L = a.mode == Mode.Back ? Mathf.Max(straight, rest + a.limit) : straight;
                Rope(a, sh, end, L);
                path.AddRange(a.node);
            }
            float total = 0f; for (int i = 1; i < path.Count; i++) total += Vector3.Distance(path[i - 1], path[i]);
            // same arm, stretched out: thinner the further it goes, but never too thin
            float girth = Mathf.Clamp(Mathf.Pow(Mathf.Max(1f, total / Mathf.Max(0.05f, rest)), -0.3f), 0.6f, 1f);
            if (a.mode == Mode.Sling)
            {
                // loaded slingshot: a band pulled tight, thinner the further back he's gone
                float pull = Mathf.Clamp01(SlingStretch(out _) / Mathf.Max(0.5f, pw.ReachDistance));
                girth = Mathf.Lerp(0.85f, 0.5f, pull);
            }
            Vector3 R = upper.t.TransformDirection(Across(upper));
            R = Bend(upper, 0f, restU / rest, total, girth, R);
            Bend(lower, restU / rest, 1f, total, girth, R);
            a.bent = true;
        }
    }

    // ---------------------------------------------------------------- the slack arm, like a rope
    // A chain of points from the shoulder to the hand that fall, keep their spacing and lie on the floor: the arm gives
    // a little when it's tight and drapes and gets dragged back in once you let go. Only drawn, no physics bodies.
    readonly float[] ropeFloor = new float[RopeN];
    static readonly RaycastHit[] ropeHits = new RaycastHit[8];
    // the top of whatever is under a point (not him), looking from a little above it
    float GroundUnder(Vector3 at)
    {
        CollisionBubbles.Ray(at + Vector3.up * 0.6f * body.Size, Vector3.down, 8f * body.Size);
        int n = Physics.RaycastNonAlloc(at + Vector3.up * 0.6f * body.Size, Vector3.down, ropeHits, 8f * body.Size, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue, y = at.y - 100f;
        for (int i = 0; i < n; i++)
        {
            var h = ropeHits[i];
            if (body.Owns(h.collider) || h.rigidbody != null && !h.rigidbody.isKinematic) continue;   // not him, not loose things
            if (h.distance < best) { best = h.distance; y = h.point.y; }
        }
        return y;
    }

    void Rope(Arm a, Vector3 from, Vector3 to, float length)
    {
        if (!a.ropeOn)
        {
            for (int i = 0; i < RopeN; i++) { a.node[i] = Vector3.Lerp(from, to, i / (RopeN - 1f)); a.prev[i] = a.node[i]; }
            a.ropeOn = true;
        }
        float dt = Mathf.Min(Time.deltaTime, 0.033f), seg = length / (RopeN - 1);
        Vector3 g = Physics.gravity * dt * dt;
        for (int i = 1; i < RopeN - 1; i++)
        {
            Vector3 v = (a.node[i] - a.prev[i]) * 0.97f;
            a.prev[i] = a.node[i];
            a.node[i] += v + g;
        }
        // the real ground under each bit of the arm (the floor has craters and rubble now, and he can be on a pillar or
        // in a hole: it used to be taken as flat at height 0, which pulled the arm up out of sight in a crater)
        for (int i = 1; i < RopeN - 1; i++) ropeFloor[i] = GroundUnder(a.node[i]) + 0.03f * body.Size;
        for (int it = 0; it < 16; it++)
        {
            a.node[0] = from; a.node[RopeN - 1] = to;
            for (int i = 0; i < RopeN - 1; i++)
            {
                Vector3 d = a.node[i + 1] - a.node[i]; float dist = d.magnitude;
                if (dist < 1e-5f) continue;
                Vector3 fix = d * ((dist - seg) / dist * 0.5f);
                if (i > 0) a.node[i] += fix;
                if (i + 1 < RopeN - 1) a.node[i + 1] -= fix;
            }
            for (int i = 1; i < RopeN - 1; i++) if (a.node[i].y < ropeFloor[i]) a.node[i].y = ropeFloor[i];   // lies on the ground
        }
        a.node[0] = from; a.node[RopeN - 1] = to;
    }

    // a part's direction across its bone (its own "forward", square to the bone), in its own space
    static Vector3 Across(BonePart p)
    {
        Vector3 ax = (p.b - p.a).normalized;
        Vector3 e = Vector3.ProjectOnPlane(Vector3.forward, ax);
        if (e.sqrMagnitude < 1e-4f) e = Vector3.ProjectOnPlane(Vector3.right, ax);
        return e.normalized;
    }

    // tells the shader to draw this part along the stretch of the path from u0 to u1 (0 shoulder, 1 hand).
    // R = the world direction its "across" points at the start; returns it at the end, for the next part.
    readonly Vector4[] bendP = new Vector4[9], bendT = new Vector4[9], bendR = new Vector4[9];
    Vector3 Bend(BonePart p, float u0, float u1, float total, float girth, Vector3 R)
    {
        for (int k = 0; k < 9; k++)
        {
            float s = (u0 + (u1 - u0) * k / 8f) * total;
            Vector3 at = Along(s, out Vector3 T);
            R = Vector3.ProjectOnPlane(R, T); if (R.sqrMagnitude < 1e-6f) R = Vector3.ProjectOnPlane(Vector3.up, T);
            R.Normalize();
            bendP[k] = at; bendT[k] = T; bendR[k] = R;
        }
        Vector3 ax = p.b - p.a; float len = ax.magnitude; ax /= Mathf.Max(1e-5f, len);
        Vector3 e1 = Across(p), e2 = Vector3.Cross(ax, e1);
        float scale = p.t.lossyScale.x;
        if (p.block == null) p.block = new MaterialPropertyBlock();
        p.block.SetFloat("_Bend", 1f);
        p.block.SetVector("_BendA", p.a);
        p.block.SetVector("_BendAx", new Vector4(ax.x, ax.y, ax.z, len));
        p.block.SetVector("_BendE1", e1); p.block.SetVector("_BendE2", e2);
        p.block.SetVector("_BendG", new Vector4(girth * scale, scale, 0f, 0f));
        p.block.SetVectorArray("_BendP", bendP); p.block.SetVectorArray("_BendT", bendT); p.block.SetVectorArray("_BendR", bendR);
        p.SetBlock(p.block);
        // the part is drawn far from where its physics body is: make sure it isn't culled for being off screen
        Vector3 mid = bendP[4];
        foreach (var r in p.rends) if (r != null) r.bounds = new Bounds(mid, Vector3.one * (total + 1f));
        return R;
    }

    // the point s metres along the path, and the way it runs there
    Vector3 Along(float s, out Vector3 dir)
    {
        float run = 0f;
        for (int i = 1; i < path.Count; i++)
        {
            float len = Vector3.Distance(path[i - 1], path[i]);
            if (run + len >= s || i == path.Count - 1)
            {
                dir = len > 1e-5f ? (path[i] - path[i - 1]) / len : Vector3.down;
                return Vector3.Lerp(path[i - 1], path[i], len > 1e-5f ? Mathf.Clamp01((s - run) / len) : 0f);
            }
            run += len;
        }
        dir = Vector3.down; return path.Count > 0 ? path[0] : Vector3.zero;
    }

    void Unbend(Arm a)
    {
        a.bent = false;
        foreach (var p in new[] { a.Upper(body), a.Lower(body) })
        {
            if (p == null || p.block == null) continue;
            p.block.SetFloat("_Bend", 0f); p.SetBlock(p.block);
            if (p.rends != null) foreach (var r in p.rends) if (r != null) r.ResetBounds();
        }
    }

    void DrawArm(BonePart lower)
    {
        if (tube == null) tube = MakeTube();
        if (ball == null) ball = MakeBall();
        if (tubeBlock == null) tubeBlock = new MaterialPropertyBlock();
        tubeBlock.SetColor("_Skin", body.skin);
        tubeBlock.SetFloat("_Dark", body.Darkness);
        tubeBlock.SetFloat("_Inflate", 0f);
        if (lower.paintTex != null) tubeBlock.SetTexture("_Paint", lower.paintTex);
        tubeBlock.SetVector("_PaintMin", Vector3.one * -1000f);    // the rubber arm has no blood of its own
        tubeBlock.SetVector("_PaintSize", Vector3.one);
        var rp = new RenderParams(body.Material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true, matProps = tubeBlock };
        // as thick as his arm: upper arm at the shoulder, thinning to the forearm at the hand
        float total = 0f; for (int i = 1; i < path.Count; i++) total += Vector3.Distance(path[i - 1], path[i]);
        float run = 0f, s = body.Size;
        for (int i = 1; i < path.Count; i++)
        {
            Vector3 a = path[i - 1], b = path[i]; float len = Vector3.Distance(a, b);
            float r = Mathf.Lerp(0.045f, 0.034f, Mathf.Clamp01(run / Mathf.Max(0.01f, total))) * s;
            run += len;
            if (len > 0.001f) Graphics.RenderMesh(rp, tube, 0, Matrix4x4.TRS(a, Quaternion.FromToRotation(Vector3.up, (b - a) / len), new Vector3(r, len, r)));
            Graphics.RenderMesh(rp, ball, 0, Matrix4x4.TRS(a, Quaternion.identity, Vector3.one * r));   // a smooth bend
        }

    }

    // a skin tube, 1 long (up) and 1 across: vertex colour alpha 1 tells the shader it's skin
    static Mesh MakeTube()
    {
        const int seg = 12;
        var V = new Vector3[(seg + 1) * 2]; var N = new Vector3[V.Length]; var C = new Color[V.Length]; var T = new int[seg * 6];
        for (int i = 0; i <= seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            Vector3 n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            V[i * 2] = n; V[i * 2 + 1] = n + Vector3.up; N[i * 2] = n; N[i * 2 + 1] = n;
            C[i * 2] = C[i * 2 + 1] = new Color(0f, 0f, 0f, 1f);
        }
        for (int i = 0; i < seg; i++)
        {
            int b = i * 2, t = i * 6;
            T[t] = b; T[t + 1] = b + 1; T[t + 2] = b + 2; T[t + 3] = b + 2; T[t + 4] = b + 1; T[t + 5] = b + 3;
        }
        FaceOut(V, T, true);
        var m = new Mesh { name = "Rubber arm" };
        m.vertices = V; m.normals = N; m.colors = C; m.triangles = T;
        m.RecalculateBounds();
        return m;
    }

    // a small skin ball (radius 1) for the bends
    static Mesh MakeBall()
    {
        const int la = 6, lo = 10;
        var V = new List<Vector3>(); var T = new List<int>();
        for (int i = 0; i <= la; i++)
            for (int j = 0; j <= lo; j++)
            {
                float th = Mathf.PI * i / la, ph = Mathf.PI * 2f * j / lo;
                V.Add(new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph)));
            }
        for (int i = 0; i < la; i++)
            for (int j = 0; j < lo; j++)
            {
                int a = i * (lo + 1) + j, b = a + lo + 1;
                T.Add(a); T.Add(b); T.Add(a + 1); T.Add(a + 1); T.Add(b); T.Add(b + 1);
            }
        var va = V.ToArray(); var ta = T.ToArray();
        FaceOut(va, ta, false);
        var C = new Color[va.Length]; for (int i = 0; i < C.Length; i++) C[i] = new Color(0f, 0f, 0f, 1f);
        var m = new Mesh { name = "Rubber bend" };
        m.vertices = va; m.normals = va; m.colors = C; m.triangles = ta;
        m.RecalculateBounds();
        return m;
    }

    // face every triangle outward whatever the winding came out as
    static void FaceOut(Vector3[] V, int[] T, bool flat)
    {
        for (int i = 0; i < T.Length; i += 3)
        {
            Vector3 p0 = V[T[i]], p1 = V[T[i + 1]], p2 = V[T[i + 2]];
            Vector3 mid = (p0 + p1 + p2) / 3f; if (flat) mid.y = 0f;
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), mid) < 0f) { int tmp = T[i + 1]; T[i + 1] = T[i + 2]; T[i + 2] = tmp; }
        }
    }

    // ---------------------------------------------------------------- what he can do, on screen
    GUIStyle style;
    void OnGUI()
    {
        if (!On || HumanPowers.MenuOpen || Event.current.type != EventType.Repaint) return;
        if (style == null) { style = new GUIStyle(GUI.skin.label) { fontSize = 14 }; style.normal.textColor = Color.white; }
        string s = "LMB/RMB stretch and grab   holding: scroll up longer, down shorter" + (pw.PullIn ? ", hold Space reel in" : "") + "   F " + "rubber punch";
        if (pw.Has(HumanPowers.Wrap1)) s += Time.time >= yankReady ? "   holding something: aim to swing, let go to throw" + (pw.Has(HumanPowers.Wrap2) ? ", holding a wall: Z rip a chunk" : "") : $"   throw in {yankReady - Time.time:0.0}s";
        if (pw.Has(HumanPowers.Sling1))
        {
            if (slinging) s += $"   SLINGSHOT {SlingStretch(out _) / Mathf.Max(0.5f, pw.ReachDistance) * 100f:0}%  E fire";
            else s += Time.time >= slingReady ? "   E slingshot" : $"   E in {slingReady - Time.time:0.0}s";
        }
        if (pw.Has(HumanPowers.Titan)) s += Titan ? $"   TITAN {titanEnd - Time.time:0}s" : Time.time >= titanReady ? "   X Rubber Titan" : $"   X Titan in {titanReady - Time.time:0}s";
        GUI.Label(new Rect(16, Screen.height - 70, 900, 24), s, style);
    }
}
