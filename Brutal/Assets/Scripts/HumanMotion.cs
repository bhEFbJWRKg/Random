// The active ragdoll, Euphoria style. A clean walk/run animation (built from real human gait data: how the hip, knee
// and ankle bend through a stride) is the pose his body tries to follow. His muscles (joint servos) pull toward it, and
// a hidden force holds each knee and foot where the animation puts them, so the legs always look right. On top of
// that he balances like a person: knocked off balance he stumbles in whatever direction his weight is going (back,
// sideways) with his arms out, and if he can't catch himself he falls, throwing his arms out to the ground.
// Hurt, he reaches for his wounds; badly hurt on the ground he clutches the worst one and writhes.
// Balance, lift and walking forces only act while his feet are on solid ground, so he can't hold himself up in the
// air. He can't get up until he has landed and stopped moving, and not on steep slopes.
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(HumanBody), typeof(HumanHealth))]
public partial class HumanMotion : MonoBehaviour   // (the brain, HumanBrain.cs, is the rest of him)
{
    public enum State { Standing, Falling, Down, GettingUp }

    [Header("Moving (while Use Brain is on, these come from Stickman > Movement Tuning)")]
    public bool playerControlled = true;
    public float walkSpeed = 2.6f, sprintSpeed = 7f, crouchSpeed = 1.4f;
    public float acceleration = 7f, sprintAcceleration = 10f;
    [Tooltip("How hard he brakes when you let go or change direction")] public float deceleration = 16f;
    [Tooltip("Take-off speed in m/s (higher = higher jump)")] public float jumpSpeed = 4.6f;
    public float turnSpeed = 360f;                 // degrees a second

    [Header("Gait")]
    [Tooltip("How much his stride lengthens with speed (1 = normal). The step rate always matches the ground his legs cover, so the planted foot stays put")] public float strideScale = 1f;
    [Tooltip("How firmly the knees and feet are held to the animation (hidden force). Lower = looser, more physical")] public float footHold = 1f;
    [Tooltip("Lean forward walking and running (degrees)")] public float walkLean = 3f, runLean = 11f;
    [Tooltip("How far the swinging foot clears the ground at its lowest point (m), walking and running")] public float walkClearance = 0.2f, runClearance = 0.32f;

    [Header("Balance")]
    public float uprightStrength = 60f, uprightDamping = 9f;
    public float liftStrength = 14f, liftDamping = 6f;
    [Tooltip("Lean past this many degrees for a moment and he loses his balance")] public float fallAngle = 55f;

    [Header("Euphoria")]
    [Tooltip("How much he keeps his balance by stepping where his weight is going, instead of by stiffness. Higher = more stumbling")]
    [Range(0f, 1f)] public float stepBalance = 0.6f;
    [Tooltip("How much getting hit knocks him off balance")] public float staggerFromHits = 1f;
    [Tooltip("Throws his arms out toward the ground when he falls")] public bool braceWhenFalling = true;
    [Tooltip("Falling faster than this (m/s) he loses it and goes to the ragdoll (about a 3.5 m drop)")] public float fallRagdollSpeed = 8.5f;
    [Tooltip("Hurt and on the ground he clutches his worst wound, curls up and writhes")] public bool writheWhenHurt = true;
    [Tooltip("Reaches for a fresh wound while standing")] public bool clutchWounds = true;

    [Header("Getting up")]
    public float settledSpeed = 0.25f;             // m/s
    public float settledSpin = 60f;                // degrees a second
    public float settledTime = 0.5f;
    public float maxGetUpSlope = 38f;
    public float getUpTime = 1.3f;

    [Header("Hands")]
    public bool canGrab = true;

    public State state { get; private set; } = State.Standing;
    [Tooltip("Why he last lost his footing (for tuning)")] public string fallWhy = "";
    public float Speed { get; private set; }
    public bool Grounded => footing > 0.01f;
    public float GroundY => groundY;   // the height of the ground under him
    public float Stagger => stagger;

    HumanBody body; HumanHealth health; HumanCamera cam;
    BoneContact[] contacts;
    Vector2 moveIn; bool sprint, crouch, jumpQueued, reachL, reachR, limp, block;
    // B: blocking. Standing, his forearms come up in front of his face; in the air (or tumbling) he tucks into a ball
    public bool Blocking => block && !health.IsDead;
    [HideInInspector] public bool aiBlock;   // someone else (not you) blocking
    float facing, tiltTime, airTime, stillTime, getUp, lostFooting, downCooldown, footing, footRaw;
    float groundY; Vector3 groundN = Vector3.up;
    float stagger, lastHitT = -10f; BonePart lastHit;
    FixedJoint grabL, grabR;
    // for powers (Elastic): which hands are reaching, what they hold, and rules for grabbing
    public bool Reaching(int side) => side < 0 ? reachL && !busyL : reachR && !busyR;
    // something in that hand: it can't reach, grab, punch or do anything for a power (nothing sets it now: weapons are gone)
    [HideInInspector] public bool busyL, busyR;
    public bool HandBusy(int side) => side < 0 ? busyL : busyR;
    // carrying something heavy: how much of a run he still has (0 only walking) and his walking pace
    [HideInInspector] public float loadRun = 1f, loadWalk = 1f;
    public FixedJoint GrabJoint(int side) => side < 0 ? grabL : grabR;
    public void Release(int side) => ReleaseGrab(side < 0);
    [HideInInspector] public bool aimL, aimR;                  // point that arm where the camera looks (a rubber punch)
    [HideInInspector] public bool unbreakableGrip;             // Wrap: nothing tears a grab loose
    // something driving an arm itself (a weapon swing): where the upper arm points in the chest's own space, how bent
    // the elbow is (degrees) and how hard the arm is driven. on = false leaves the arm to him.
    public struct ArmDrive { public bool on; public Vector3 dir; public float elbow, drive; }
    [HideInInspector] public ArmDrive armL, armR;
    [HideInInspector] public float chestTwist;                 // degrees the shoulders turn (a swing)
    public System.Func<int, Collider, bool> CanGrabThing;       // a power can refuse a grab (side, what it touched)
    [HideInInspector] public bool noGrabL, noGrabR;            // a power is using that hand itself (Density carrying)
    // for the other powers
    [HideInInspector] public float speedScale = 1f, jumpScale = 1f;   // Speed, Density, Giant...
    [HideInInspector] public float legRate = 1f;                      // Speed: how many times faster than a man his legs can cycle
    [HideInInspector] public bool steerOn; [HideInInspector] public Vector3 steer;   // a power steering him (Speed's reflexes), length 0..1
    [HideInInspector] public float sizeScale = 1f;                    // Giant: how tall he is now (his legs hold him up at that height)
    // Giant: at any size he moves exactly like a normal man, only scaled (same timing, same balance): gravity on him,
    // his balance, lift, leg and walking forces all grow with his size. Off, size only changes his shape (Rubber Titan).
    [HideInInspector] public bool scaledPhysics;
    float S => scaledPhysics ? sizeScale : 1f;
    [HideInInspector] public bool steadfast;                          // Density, Iron II: hits and blasts never knock him over
    [HideInInspector] public bool floating;                           // flying, gliding, walking on air: off the ground isn't falling
    [HideInInspector] public bool noControl;
    [HideInInspector] public bool inputLocked;   // the prologue: the keys and mouse don't move him, but he still stands and balances
    [HideInInspector] public bool externalPose;                       // a power is posing his limbs itself (Density skydiving)
    // a recorded clip playing (HumanClips): animated like Speed's sprint, every joint posed by the clip, his hips turned
    // by clipHip (on top of the way he's facing) and held at the height that puts his lowest foot on the ground
    [HideInInspector] public bool clipOn;
    [HideInInspector] public float clipSpeed;                        // a clip's own speed (m/s): his top speed while it plays (0: his usual)
    public System.Func<bool> jumpHook;                               // asked first when you jump: true = a clip is doing the jump
    public void QueueJump() { jumpQueued = true; }                   // (a clip's take-off moment)
    public bool Crouching => crouch;
    // the prologue: put him straight back on his feet (out of the ragdoll, out of any clip), as if nothing happened
    public void ResetToStanding()
    {
        if (animOn) StopAnimated();
        state = State.Standing; tiltTime = 0f; airTime = 0f; stillTime = 0f; stagger = 0f; stumbling = false;
    }
    public void FaceTowards(float yaw) { facing = yaw; }
    // moved somewhere else in one go (the crowd reusing someone): his feet are planted afresh where he is now
    public void Warped() { BrainStop(); ResetToStanding(); }   // (someone not under your control: which way he faces)
    const float ClipFollow = 0.7f;                                   // how tightly a clip's arms and head follow it (1: exactly)
    Vector3 lunge;
    public void Lunge(Vector3 dv) { lunge += dv; }                   // a sudden step (a punch driving in), next physics step
    [HideInInspector] public bool faceAim;                           // turn to face where the camera looks (a mocap punch)
    [HideInInspector] public Quaternion clipHip = Quaternion.identity;
    [HideInInspector] public bool noJump;
    [HideInInspector] public float hunch;                             // 0 upright, 1 hunched right over (Ooze, liquid)
    // Speed's sprint: the ragdoll is off. His body plays the run animation exactly (every part moved to where the pose
    // puts it, nothing flopping, tripping or wobbling), his feet glide over the ground and his arms and legs pass
    // through what they brush (his body and head still hit things). The moment he's hit, knocked or runs into
    // something hard it switches itself off and the ragdoll takes over from exactly how he was moving.
    [HideInInspector] public bool animated;
    public bool Animated => animOn;
    public float AnimatedHitAt { get; private set; } = -99f;          // when a hit last switched it off
    public void AnimatedImpulseOk() => animTrack = false;             // a power moved him on purpose (Lightspeed): not a hit
    // Elastic: an arm stretched out and holding on goes slack (no muscles fighting a hand that can't move): this is
    // what stopped the arms jittering while hanging or reeling in
    [HideInInspector] public bool looseArmL, looseArmR;
    bool Loose(int side) => side < 0 ? looseArmL : looseArmR;
    void LooseArm(int side)
    {
        foreach (var id in side < 0 ? new[] { Bone.UpperArmL, Bone.LowerArmL, Bone.HandL } : new[] { Bone.UpperArmR, Bone.LowerArmR, Bone.HandR })
            body.Drive(body[id], 0.03f);
    }                             // Space is being used by a power (Elastic reeling in)                          // a power is moving him (a cloud, a puddle): no walking, no balance
    public Vector3 Wish { get; private set; }                          // where you're steering him, flat, 0..1 long
    public bool JumpHeld { get; private set; }
    public bool CrouchHeld => crouch;
    public bool SprintHeld => sprint;
    public float Facing => facing;
    public void Knock() => Fall();                                     // a power knocks him down
    public System.Action<Vector3> Stepped;                             // a foot came down here (Giant's stomps)
    // not player controlled (a practice dummy, a clone): where to walk, in the world, 0..1 long
    [HideInInspector] public Vector3 aiWish; [HideInInspector] public bool aiSprint, aiJump;

    float AnkleH => 0.0946f * sizeScale;                 // ankle joint above the sole
    float L1 => 32f * HumanBody.P * sizeScale;           // hip to knee
    float L2 => 32f * HumanBody.P * sizeScale;           // knee to ankle
    float HipBelowPelvis => 6f * HumanBody.P * sizeScale;   // hip joints sit this far below the pelvis origin

    void Awake()
    {
        body = GetComponent<HumanBody>();
        health = GetComponent<HumanHealth>();
    }

    void Start()
    {
        contacts = new BoneContact[body.parts.Length];
        for (int i = 0; i < contacts.Length; i++) contacts[i] = body.parts[i].t.GetComponent<BoneContact>();
        body.Regrown += p => contacts[(int)p.id] = p.t.GetComponent<BoneContact>();   // a limb grew back
        facing = transform.eulerAngles.y;
        health.KnockedDown += () => { if (!steadfast && (state == State.Standing || state == State.GettingUp)) { fallWhy = "knocked down (a hit)"; Fall(); } };
        // every hit rocks him: he loses balance in proportion and has to stumble to catch himself
        health.Damaged += (p, dealt, kind) => { lastHit = p; lastHitT = Time.time; if (health.Punching) return;   // (a punch doesn't rock him off his feet)
            if (animOn) DropAnimated(); if (!steadfast) stagger = Mathf.Clamp01(stagger + dealt / 25f * staggerFromHits); lastHit = p; lastHitT = Time.time; };
        health.Died += () => { Fall(); ReleaseGrab(true); ReleaseGrab(false); };
    }

    void Update()
    {

        using var perf = PerfLog.Time(this, "Update");
        if (cam == null) cam = HumanCamera.Main;
        if (!playerControlled) { moveIn = Vector2.zero; block = aiBlock; return; }
        if (inputLocked) { moveIn = Vector2.zero; sprint = false; reachL = reachR = false; block = false; return; }
        var k = Keyboard.current; var m = Mouse.current;
        if (k == null) return;
        moveIn = Vector2.zero;
        if (k.wKey.isPressed) moveIn.y += 1; if (k.sKey.isPressed) moveIn.y -= 1;
        if (k.dKey.isPressed) moveIn.x += 1; if (k.aKey.isPressed) moveIn.x -= 1;
        moveIn = Vector2.ClampMagnitude(moveIn, 1f);
        sprint = k.leftShiftKey.isPressed;
        crouch = k.leftCtrlKey.isPressed || k.cKey.isPressed;
        if (k.spaceKey.wasPressedThisFrame && !noJump && (jumpHook == null || !jumpHook())) jumpQueued = true;   // (a mocap jump launches him itself, at its take-off)
        JumpHeld = k.spaceKey.isPressed;
        if (k.qKey.wasPressedThisFrame) limp = !limp;
        block = k.bKey.isPressed;
        bool locked = Cursor.lockState == CursorLockMode.Locked;
        reachL = m != null && locked && m.leftButton.isPressed;
        reachR = m != null && locked && m.rightButton.isPressed;
    }

    // ------------------------------------------------------------------ senses
    float FootTouch(Bone foot, Bone shin, int side)
    {
        var f = contacts[(int)foot]; var s = contacts[(int)shin];
        if (body[foot].severed) return 0f;
        bool on = f.touching && Vector3.Angle(f.normal, Vector3.up) <= maxGetUpSlope + 10f;
        bool knee = s.touching && Vector3.Angle(s.normal, Vector3.up) <= maxGetUpSlope;
        return (on ? 1f : knee ? 0.5f : 0f) * health.LegSupport(side);
    }

    bool TorsoTouching() => contacts[(int)Bone.Pelvis].touching || contacts[(int)Bone.Spine].touching || contacts[(int)Bone.Chest].touching || contacts[(int)Bone.Head].touching;
    bool AnythingTouching() { foreach (var c in contacts) if (c.touching) return true; return false; }
    // on the ground: touching it, or lying right on it (a ray down from his hips)
    bool Landed() => footing > 0f || TorsoTouching() || AnythingTouching() || body[Bone.Pelvis].t.position.y - groundY < 0.35f;

    bool Stopped()
    {
        var p = body[Bone.Pelvis].rb; var c = body[Bone.Chest].rb;
        return p.linearVelocity.magnitude < settledSpeed && c.linearVelocity.magnitude < settledSpeed * 1.5f
            && p.angularVelocity.magnitude * Mathf.Rad2Deg < settledSpin && c.angularVelocity.magnitude * Mathf.Rad2Deg < settledSpin;
    }

    static readonly RaycastHit[] groundHits = new RaycastHit[32];   // reused every step: no garbage

    void Ground()
    {
        Vector3 from = body[Bone.Pelvis].t.position;
        groundY = from.y - 3f; groundN = Vector3.up;
        CollisionBubbles.Ray(from + Vector3.up * 0.1f, Vector3.down, 3f);
        int count = Physics.RaycastNonAlloc(from + Vector3.up * 0.1f, Vector3.down, groundHits, 3f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            var h = groundHits[i];
            if (body.Owns(h.collider)) continue;
            if (h.distance < best) { best = h.distance; groundY = h.point.y; groundN = h.normal; }
        }
    }

    // ------------------------------------------------------------------ the loop
    void FixedUpdate()
    {
        using var perf = PerfLog.Time(this, "FixedUpdate");
        float dt = Time.fixedDeltaTime;
        if (useBrain) ApplyTuning();   // (Stickman > Movement Tuning)
        // scaled physics: gravity pulls on him as many times harder as he is bigger (so he falls and swings at a
        // normal man's pace, not in slow motion)
        if (scaledPhysics && Mathf.Abs(sizeScale - 1f) > 0.01f && body.parts != null)
            foreach (var p in body.parts) if (p != null && !p.severed && p.rb != null && !p.rb.isKinematic && p.rb.useGravity) p.rb.AddForce(Physics.gravity * (sizeScale - 1f), ForceMode.Acceleration);
        Ground();
        // smoothed a little so stepping from foot to foot doesn't make him bob, but off the ground it's gone in a tenth of a second
        footRaw = Mathf.Clamp01((FootTouch(Bone.FootL, Bone.ShinL, -1) + FootTouch(Bone.FootR, Bone.ShinR, 1)) * 0.6f);
        footing = footRaw >= footing ? footRaw : Mathf.MoveTowards(footing, footRaw, dt * (footRaw <= 0f ? 10f : 3f));
        float slope = Vector3.Angle(groundN, Vector3.up);
        stagger = Mathf.MoveTowards(stagger, 0f, dt * 0.55f);
        float motor = health.MotorScale;
        if (limp) motor = 0f;

        var chest = body[Bone.Chest]; var pelvis = body[Bone.Pelvis];
        float tilt = Vector3.Angle(chest.t.up, Vector3.up);

        // where he wants to go, relative to the camera
        float camYaw = cam != null && playerControlled ? cam.Yaw : facing;   // (someone else: the camera is yours, not theirs)
        Vector3 fwd = Quaternion.Euler(0, camYaw, 0) * Vector3.forward, right = Quaternion.Euler(0, camYaw, 0) * Vector3.right;
        Vector3 wish = fwd * moveIn.y + right * moveIn.x;
        if (!playerControlled) { wish = Vector3.ClampMagnitude(new Vector3(aiWish.x, 0f, aiWish.z), 1f); sprint = aiSprint; if (aiJump) { aiJump = false; jumpQueued = true; } }
        Wish = wish;
        if (steerOn) wish = steer;   // (Wish stays what you pressed)
        bool firstPerson = cam != null && cam.View == HumanCamera.ViewMode.First;
        bool reaching = reachL || reachR || faceAim;
        if (!stumbling)
        {
            if (wish.sqrMagnitude > 0.01f && !(firstPerson || reaching))
            {
                // he turns to face where he's going, except going backwards: then he keeps facing the way the camera
                // looks and walks backwards (the stride plays backwards), so the camera doesn't swing round behind him
                float go = Mathf.Atan2(wish.x, wish.z) * Mathf.Rad2Deg;
                float off = Mathf.DeltaAngle(camYaw, go);
                float face = Mathf.Abs(off) > 100f && playerControlled ? go + 180f : go;   // (someone else just turns and goes)
                facing = Mathf.MoveTowardsAngle(facing, face, turnSpeed * dt);
            }
            else if (firstPerson || reaching) facing = Mathf.MoveTowardsAngle(facing, camYaw, turnSpeed * dt);
        }

        // ---- state changes
        switch (state)
        {
            case State.Standing:
                // dropping too fast to land on his feet: he loses it, mid-air
                if (!noControl && !floating && pelvis.rb.linearVelocity.y < -fallRagdollSpeed * Mathf.Sqrt(S)) { fallWhy = "dropping too fast"; Fall(); break; }
                tiltTime = tilt > fallAngle ? tiltTime + dt : 0f;
                airTime = footing <= 0f && !floating ? airTime + dt : 0f;
                // (a power has him: hidden, a cloud, goo. The time off his feet doesn't count either, or he'd fall the
                // moment he's himself again)
                if (noControl || animOn) { tiltTime = 0f; airTime = 0f; break; }
                if (tiltTime > 0.15f || airTime > (brainLive && bAir ? 2.5f : 0.9f) || motor < 0.2f || health.LegSupport(-1) + health.LegSupport(1) < 0.4f)
                {
                    fallWhy = tiltTime > 0.15f ? "leaning past " + fallAngle + " degrees (" + tilt.ToString("0") + ")" : airTime > 0.9f ? "too long off his feet" : motor < 0.2f ? "too weak to stand" : "legs can't hold him";
                    Fall();
                }
                break;
            case State.Falling:
                if (Landed()) state = State.Down;
                break;
            case State.Down:
                downCooldown -= dt;
                // pressing a key makes him try to get up as soon as he's nearly still, instead of waiting it out
                bool wantsUp = moveIn.sqrMagnitude > 0.01f || jumpQueued;
                bool still = Stopped() || wantsUp && pelvis.rb.linearVelocity.magnitude < 0.8f;
                stillTime = Landed() && still ? stillTime + dt : 0f;
                if (stillTime >= (wantsUp ? 0.15f : settledTime) && slope <= maxGetUpSlope && motor > 0.35f && downCooldown <= 0f
                    && health.LegSupport(-1) + health.LegSupport(1) >= 0.4f && !health.IsDead)
                { state = State.GettingUp; getUp = 0f; lostFooting = 0f; }
                break;
            case State.GettingUp:
                getUp += dt / getUpTime * Mathf.Lerp(0.5f, 1f, motor);
                // he pushes up off whatever he's lying on; lose contact with the ground (knocked into the air) and it stops
                lostFooting = Landed() ? 0f : lostFooting + dt;
                if (lostFooting > 0.3f || slope > maxGetUpSlope + 5f || motor < 0.2f) { state = State.Down; downCooldown = 0.6f; stillTime = 0f; }
                else if (getUp >= 1f && tilt < 40f) { state = State.Standing; tiltTime = 0f; airTime = 0f; }
                else if (getUp > 2.5f) { state = State.Down; downCooldown = 0.4f; stillTime = 0f; }
                break;
        }

        // ---- Speed's sprint without the ragdoll: on (or off) as asked, but only standing, and never mid-stumble
        bool animWant = (animated || clipOn) && state == State.Standing && !noControl && !health.IsDead && Time.time - AnimatedHitAt > 1f
                        && (animOn || footing > 0.2f);   // (it only starts with his feet on the ground)
        if (animWant != animOn) { if (animWant) StartAnimated(); else StopAnimated(); }

        // ---- the brain (HumanBrain.cs): standing, it decides everything he does with his body
        bool brainWant = useBrain && state == State.Standing && !animOn && !externalPose && !clipOn && !noControl && !floating;
        if (!brainWant && brainLive) BrainStop();
        if (brainWant) BrainStep(dt, wish, motor);
        else { OldMoves(dt, wish, motor, pelvis, chest); if (animOn) return; }

        // ---- hands
        if (canGrab) { Grab(ref grabL, Bone.HandL, reachL && motor > 0.3f); Grab(ref grabR, Bone.HandR, reachR && motor > 0.3f); }

        Footsteps(dt);

        bool running = sprint && wish.sqrMagnitude > 0.1f && state == State.Standing;
        if (running) health.SpendStamina(dt * 0.08f); else health.RestStamina(dt);

        foreach (var c in contacts) c.Clear();
    }

    // his movement before the brain (Use Brain off), and the pose while he's down or getting up
    void OldMoves(float dt, Vector3 wish, float motor, BonePart pelvis, BonePart chest)
    {
        if (state == State.Standing) Gait(dt, wish); else { gaitW = 0f; swingL = swingR = 0f; stumbling = false; }
        if (!externalPose && !clipOn) PoseBody(dt, motor);   // (a clip poses him itself)
        if (animOn) { Animate(dt, wish, motor); Footsteps(dt); foreach (var c in contacts) c.Clear(); return; }

        // ---- balance: only through the feet
        // getting up he pushes off the ground with whatever is touching it, so it counts as support while he's on it
        float support = state == State.Standing ? footing : state == State.GettingUp ? (Landed() ? Mathf.Max(footing, 0.8f) : 0f) * Mathf.SmoothStep(0f, 1f, getUp) : 0f;
        support *= motor;
        if (noControl) support = 0f;
        SupportNow = support;
        if (floating && support < 0.3f && state == State.Standing && !noControl)
        {
            // in the air on purpose: he keeps himself upright and facing where he's going
            Upright(pelvis.rb, Quaternion.Euler(0f, facing, 0f), 0.7f * motor);
            Upright(chest.rb, Quaternion.Euler(0f, facing, 0f), 0.7f * motor);
        }
        if (support > 0f)
        {
            float lean = Mathf.Lerp(walkLean, runLean, sprintK) * gaitW * (stumbling ? 0f : 1f) + (crouch ? 12f : 0f);
            // the hips turn a little with each stride and the shoulders turn against them
            float twist = 6f * Mathf.Sin(cycle * Mathf.PI * 2f) * gaitW * (stumbling ? 0f : 1f);
            // hunched (Ooze): the balance holds his hips tipped forward and his chest bent right over, not upright
            Quaternion up = Quaternion.Euler(lean * 0.5f + 18f * hunch, facing + twist, 0f), upChest = Quaternion.Euler(lean + 55f * hunch, facing - twist * 0.6f, 0f);
            // he isn't held upright like a post: when he's knocked off balance he has to stumble to catch himself
            float keep = support * Mathf.Lerp(1f, 0.45f, stepBalance * Mathf.Max(stagger, urgency)) * (1f - 0.75f * stagger);
            Vector3 tq = Upright(pelvis.rb, up, keep) + Upright(chest.rb, upChest, keep);
            Upright(body[Bone.Spine].rb, Quaternion.Slerp(up, upChest, 0.5f), keep * 0.6f);
            Lift(support);
            Move(wish, support, dt);
            HoldLegs(support);
        }
        else Speed = Mathf.MoveTowards(Speed, 0f, dt * 4f);

        // ---- jump
        if (jumpQueued)
        {
            jumpQueued = false;
            if (state == State.Standing && footing > 0.4f && health.Stamina > 0.1f && motor > 0.5f)
            {
                float v = jumpSpeed * jumpScale * Mathf.Lerp(0.5f, 1f, motor) * Mathf.Min(health.LegSupport(-1), health.LegSupport(1));
                foreach (var p in body.parts) if (!p.severed) p.rb.AddForce(Vector3.up * v, ForceMode.VelocityChange);
                health.SpendStamina(0.12f);
                airTime = 0f;
            }
        }
    }

    void Fall()
    {
        if (animOn) StopAnimated();
        if (state == State.Falling || state == State.Down) return;
        state = State.Falling; tiltTime = 0f; stillTime = 0f; downCooldown = 0.6f;
    }

    // ------------------------------------------------------------------ animated (Speed's sprint, no ragdoll)
    // Every physics step the pose (the same gait and arm swing the muscles normally chase) is laid out bone by bone from
    // his hips, and each part is given exactly the velocity that carries it there by the next step. So it's still all
    // real rigidbodies moving smoothly (the camera, the afterimages, hits all work as usual), just not floppy.
    const int LimbLayer = 30;                  // arms and legs while animated: collide with nothing (raycasts still hit them)
    bool animOn, animTrack, animGround;
    Vector3 animExpect;                        // the hips' velocity next step if nothing hits him
    float animJumpT = -9f;
    readonly Vector3[] animOff = new Vector3[16];          // where each part sits on its parent, in the parent's space
    readonly int[] animLayer = new int[16];
    readonly Vector3[] fkPos = new Vector3[16];
    readonly Quaternion[] fkRot = new Quaternion[16];
    readonly bool[] fkOk = new bool[16];

    void StartAnimated()
    {
        // (asks the physics itself, every time: Unity puts the layer settings back when play stops, and with domain
        // reload off a remembered "done" would carry over to the next play while the setting didn't. That made his
        // animated legs scrape the floor and his limbs smash into other people.)
        if (!Physics.GetIgnoreLayerCollision(LimbLayer, 0) || !Physics.GetIgnoreLayerCollision(LimbLayer, LimbLayer))
            for (int l = 0; l < 32; l++) Physics.IgnoreLayerCollision(LimbLayer, l, true);
        foreach (var p in body.parts)
        {
            if (p == null || p.t == null) continue;
            int i = (int)p.id;
            if (p.parent != null && p.parent.t != null)
                animOff[i] = Quaternion.Inverse(p.parent.t.rotation) * (p.t.position - p.parent.t.position);
            if (p.rb != null) p.rb.maxAngularVelocity = 200f;   // (legs cycling 10 strides a second)
            if (p.col != null && (p.IsArm || p.IsLeg) && !p.severed) { animLayer[i] = p.col.gameObject.layer; p.col.gameObject.layer = LimbLayer; }
            else animLayer[i] = -1;
        }
        animOn = true; animTrack = false; stagger = 0f; stumbling = false;
        // (a clip moves him the same way: real physics bodies sent where the clip has them each step, so he stays a
        // ragdoll underneath. Walls and the ground push back, his arms and head swing a little behind the pose,
        // and a real hit knocks him off course and out of it.)
    }
    // In a clip, before he moves, a body-sized capsule (knee height up to his shoulders, so he still steps over low
    // things) is swept the way he's going; a wall, rock, tree or building in the way stops him running into it, and
    // he slides along it instead of grinding into it.
    static readonly RaycastHit[] blockHits = new RaycastHit[16];
    Vector3 ClipBlock(Vector3 vh, float dt)
    {
        float len = vh.magnitude * dt;
        if (len < 1e-5f) return vh;
        var pelvis = body[Bone.Pelvis];
        float r = 0.22f * S;
        Vector3 p0 = pelvis.rb.position;
        Vector3 bottom = new Vector3(p0.x, groundY + 0.45f * S + r, p0.z), top = new Vector3(p0.x, p0.y + 0.55f * S, p0.z);
        if (top.y < bottom.y) top.y = bottom.y;
        Vector3 dir = vh / vh.magnitude;
        int n = Physics.CapsuleCastNonAlloc(bottom, top, r, dir, blockHits, len + 0.05f * S, ~0, QueryTriggerInteraction.Ignore);
        for (int k = 0; k < n; k++)
        {
            var h = blockHits[k];
            if (body.Owns(h.collider)) continue;
            var hrb = h.collider.attachedRigidbody;
            if (hrb != null && !hrb.isKinematic) continue;   // (loose things: he shoves them aside)
            if (h.distance <= 0f) continue;   // (already overlapping it: no direction to slide, and his body's own collisions push him out)
            Vector3 nrm = h.normal;
            nrm.y = 0f;
            if (nrm.sqrMagnitude < 1e-4f) continue;
            nrm.Normalize();
            float into = Vector3.Dot(vh, nrm);
            if (into < 0f) vh -= nrm * into;   // the part going into it is taken off: he slides along
        }
        return vh;
    }

    void StopAnimated()
    {
        if (!animOn) return;
        animOn = false;
        foreach (var p in body.parts)
        {
            if (p == null || p.t == null) continue;
            int i = (int)p.id;
            if (p.rb != null) p.rb.maxAngularVelocity = 30f;
            if (animLayer[i] >= 0 && p.col != null) p.col.gameObject.layer = animLayer[i];
            animLayer[i] = -1;
        }
        // the ragdoll picks up from here: every part already moving as it was, the muscles chasing the same pose
        tiltTime = 0f; airTime = 0f;
    }

    // a hit, a blow, a crash: the ragdoll is back on, and stays on a moment
    void DropAnimated() { AnimatedHitAt = Time.time; StopAnimated(); }

    // a clip's pose laid out from his hips: how high above his lowest foot (or shin, kneeling) his hips are
    readonly Vector3[] clipPos = new Vector3[16];
    readonly Quaternion[] clipRot = new Quaternion[16];
    readonly bool[] clipOk = new bool[16];
    float ClipStandHeight(Quaternion hipRot)
    {
        float low = float.MaxValue;
        for (int k = 0; k < clipOk.Length; k++) clipOk[k] = false;
        foreach (var p in body.parts)   // (parents come before their children)
        {
            if (p == null || p.t == null || p.severed) continue;
            int i = (int)p.id;
            if (p.parent == null) { clipPos[i] = Vector3.zero; clipRot[i] = hipRot; }
            else
            {
                int pi = (int)p.parent.id;
                if (p.joint == null || !clipOk[pi]) continue;
                clipRot[i] = clipRot[pi] * Quaternion.Inverse(p.joint.targetRotation);
                clipPos[i] = clipPos[pi] + clipRot[pi] * animOff[i];
            }
            clipOk[i] = true;
            if (!p.IsLeg) continue;
            Vector3 sc = p.t.lossyScale;
            float r = p.radius * sc.y;
            low = Mathf.Min(low, Mathf.Min((clipPos[i] + clipRot[i] * Vector3.Scale(sc, p.a)).y, (clipPos[i] + clipRot[i] * Vector3.Scale(sc, p.b)).y) - r);
        }
        return low < float.MaxValue ? -low : StandHeight();
    }

    // how high his legs hold his hips above the ground in this pose (as Lift works it out)
    float StandHeight()
    {
        float legs = Mathf.Max(LegHeight(-1, true), LegHeight(1, true));
        if (legs <= 0f) legs = Mathf.Max(LegHeight(-1, false), LegHeight(1, false));
        return legs + HipBelowPelvis - 0.005f;
    }

    void Animate(float dt, Vector3 wish, float motor)
    {
        var pelvis = body[Bone.Pelvis];
        Vector3 v = pelvis.rb.linearVelocity;
        // knocked off course by something (a blow, a blast, slamming into a wall): the ragdoll takes over
        if (animTrack && (v - animExpect).magnitude > 8f * S) { DropAnimated(); return; }

        // ---- running: straight to the speed you want, as fast as his acceleration allows (as Move, without the feet)
        float legs = Mathf.Min(1f, (health.LegSupport(-1) + health.LegSupport(1)) * 0.5f);
        bool canSprint = sprint && health.Stamina > 0.05f && !crouch;
        float top = (crouch ? crouchSpeed : canSprint ? Mathf.Lerp(walkSpeed, sprintSpeed, loadRun) : walkSpeed) * loadWalk * legs * Mathf.Lerp(0.4f, 1f, motor) * speedScale;
        if (clipOn && clipSpeed > 0f) top = clipSpeed * loadWalk * legs * Mathf.Lerp(0.4f, 1f, motor) * speedScale;   // (a mocap walk or run goes at the speed it was recorded at, so the feet don't slide)
        Vector3 vh = new Vector3(v.x, 0f, v.z), want = wish * top;
        bool braking = want.sqrMagnitude < vh.sqrMagnitude * 0.9f || Vector3.Dot(want, vh) < 0f;
        float rate = braking ? deceleration : Mathf.Lerp(acceleration, sprintAcceleration, sprintK);
        vh += Vector3.ClampMagnitude((want - vh) * rate * dt, 11f * Mathf.Max(1f, speedScale) * Mathf.Max(1f, S) * dt);
        Speed = Mathf.Lerp(Speed, vh.magnitude, dt * 8f);

        // ---- up and down: his hips held at standing height over the ground, his feet skimming it. Off an edge (more
        // of a drop than he could step down at this speed) he flies on and falls, still running, until he lands.
        float hipY = groundY + (clipOn ? ClipStandHeight(Quaternion.Euler(0f, facing, 0f) * clipHip) : StandHeight()), y = pelvis.t.position.y;
        bool jumping = Time.time - animJumpT < 0.25f;
        // (going downhill, a drop of up to half a metre is stepped down, not fallen: falling off every terrace step
        // and thumping down on the next was the jerk)
        animGround = !jumping && y - hipY < 0.5f * S + vh.magnitude * dt && v.y < 3f;
        float vy = animGround ? Mathf.Clamp((hipY - y) * 15f, -10f, 10f) : v.y + Physics.gravity.y * dt;   // (in the air: falling)
        if (jumpQueued)
        {
            jumpQueued = false;
            if (animGround && health.Stamina > 0.1f && !noJump)
            {
                vy = jumpSpeed * jumpScale * Mathf.Lerp(0.5f, 1f, motor) * Mathf.Min(health.LegSupport(-1), health.LegSupport(1));
                health.SpendStamina(0.12f);
                animJumpT = Time.time; animGround = false;
            }
        }
        footing = animGround ? 1f : 0f;
        SupportNow = animGround ? 1f : 0f;
        if (sprint && wish.sqrMagnitude > 0.1f) health.SpendStamina(dt * 0.08f); else health.RestStamina(dt);
        if (clipOn)
        {
            vh += lunge; lunge = Vector3.zero;   // (a punch's step in)
            vh = ClipBlock(vh, dt);              // (he slides along walls rather than grinding into them)
        }
        v = new Vector3(vh.x, vy, vh.z);

        // ---- his hips: upright, leaning into the run, turned with each stride (as the balance would hold them)
        float lean = Mathf.Lerp(walkLean, runLean, sprintK) * gaitW + (crouch ? 12f : 0f);
        float twist = 6f * Mathf.Sin(cycle * Mathf.PI * 2f) * gaitW;
        Quaternion hipRot = Quaternion.Euler(lean * 0.5f + 18f * hunch, facing + twist, 0f);
        if (clipOn) hipRot = Quaternion.Euler(0f, facing, 0f) * clipHip;

        // ---- the whole pose laid out from the hips, as it will be next step
        Vector3 g = Physics.gravity * dt;
        fkPos[0] = pelvis.rb.position + v * dt; fkRot[0] = hipRot;
        for (int k = 0; k < fkOk.Length; k++) fkOk[k] = false;
        foreach (var p in body.parts)   // (parents come before their children)
        {
            if (p == null || p.rb == null || p.t == null || p.severed || p.rb.isKinematic) continue;
            int i = (int)p.id;
            if (p.parent != null)
            {
                if (p.joint == null || !fkOk[(int)p.parent.id]) continue;   // (whatever it hung from is gone: it's loose)
                int pi = (int)p.parent.id;
                if (animOff[i].sqrMagnitude < 1e-8f) animOff[i] = Quaternion.Inverse(p.parent.t.rotation) * (p.t.position - p.parent.t.position);   // (grown back since)
                fkRot[i] = fkRot[pi] * Quaternion.Inverse(p.joint.targetRotation);   // (its pose relative to its parent; rest is lined up with it)
                fkPos[i] = fkPos[pi] + fkRot[pi] * animOff[i];
            }
            fkOk[i] = true;
            // the velocity that gets it there (gravity is added on after this, so it's taken off here)
            Vector3 vel = (fkPos[i] - p.rb.position) / dt - g;
            Quaternion d = fkRot[i] * Quaternion.Inverse(p.rb.rotation);
            d.ToAngleAxis(out float ang, out Vector3 axis);
            if (ang > 180f) ang -= 360f;
            Vector3 w = float.IsNaN(axis.x) || axis.sqrMagnitude < 1e-6f ? Vector3.zero : axis.normalized * (ang * Mathf.Deg2Rad / dt);
            if (clipOn && (p.IsArm || p.id == Bone.Head))
            {
                // a clip: his arms and head follow the pose a touch loosely, so they carry a little weight and swing
                vel = Vector3.Lerp(p.rb.linearVelocity, vel, ClipFollow);
                w = Vector3.Lerp(p.rb.angularVelocity, w, ClipFollow);
            }
            p.rb.linearVelocity = vel;
            p.rb.angularVelocity = w;
        }
        animExpect = v;   // (the hips are moving at exactly v next step, unless something hits him)
        animTrack = true;
    }

    // PD torque toward a rotation
    Vector3 Upright(Rigidbody rb, Quaternion target, float k)
    {
        Quaternion err = target * Quaternion.Inverse(rb.rotation);
        err.ToAngleAxis(out float ang, out Vector3 axis);
        if (ang > 180f) ang -= 360f;
        if (float.IsNaN(axis.x) || axis.sqrMagnitude < 1e-6f) return Vector3.zero;
        // Worked out round each of the part's own axes, because a part turns much more easily round some axes than others
        // (the chest twists left and right very easily). The slowing-down (damping) part is capped at what that axis
        // can take in one physics step: any more and it overshoots, flips direction every step and the part buzzes
        // back and forth. That buzz was the shaking shoulders (the chest twisting a little each way, 75 times a second).
        Quaternion frame = rb.rotation * rb.inertiaTensorRotation, inv = Quaternion.Inverse(frame);
        Vector3 I = rb.inertiaTensor;
        Vector3 e = inv * (axis.normalized * (ang * Mathf.Deg2Rad));
        Vector3 w = inv * rb.angularVelocity;
        float dt = Time.fixedDeltaTime, kp = uprightStrength * rb.mass * k * S * S, kd = uprightDamping * rb.mass * k * S * S;   // (a bigger body turns that much harder)
        Vector3 local = new Vector3(
            e.x * kp - w.x * Mathf.Min(kd, 0.9f * I.x / dt),
            e.y * kp - w.y * Mathf.Min(kd, 0.9f * I.y / dt),
            e.z * kp - w.z * Mathf.Min(kd, 0.9f * I.z / dt));
        Vector3 tq = frame * local;
        rb.AddTorque(tq);
        return tq;
    }

    // Holds his hips up at the height his standing leg puts them (so he walks tall, with a natural bob in his stride,
    // and crouches when his knees bend). The same force goes into his feet, so with no ground under them it cancels out.
    void Lift(float support)
    {
        var pelvis = body[Bone.Pelvis];
        float want;
        if (state == State.GettingUp) want = groundY + (1.0f - Mathf.Lerp(0.45f, 0f, Mathf.SmoothStep(0f, 1f, getUp))) * sizeScale;   // (his height)
        else
        {
            float legs = Mathf.Max(LegHeight(-1, true), LegHeight(1, true));
            if (legs <= 0f) legs = Mathf.Max(LegHeight(-1, false), LegHeight(1, false));   // both feet off the ground mid-stride (running)
            want = groundY + legs + HipBelowPelvis - 0.005f;
        }
        float err = want - pelvis.t.position.y;
        float vy = pelvis.rb.linearVelocity.y;
        float g = -Physics.gravity.y, gS = g * S;
        float F = (gS * 0.85f + err * liftStrength * g - vy * liftDamping) * body.TotalMass * support;
        F = Mathf.Clamp(F, 0f, body.TotalMass * gS * 1.8f);
        pelvis.rb.AddForce(Vector3.up * F * 0.6f);
        body[Bone.Chest].rb.AddForce(Vector3.up * F * 0.4f);
        PushFeet(Vector3.down * F);
    }

    // how high above the ankle a leg holds the hip in its current pose (vertical, ignoring how his hips are tipped)
    float LegHeight(int s, bool onlyStanding)
    {
        float hip = s < 0 ? hipL : hipR, knee = s < 0 ? kneeL : kneeR;
        if (onlyStanding && (s < 0 ? swingL : swingR) > 0.5f) return 0f;   // a leg in the air holds nothing up
        // hip to the lowest point of the foot: the heel at heel strike, the toes at push off, the sole in between
        return Vert(hip, knee) - FootLow(hip, knee, s < 0 ? ankleL : ankleR);
    }

    void Move(Vector3 wish, float support, float dt)
    {
        var pelvis = body[Bone.Pelvis];
        float legs = Mathf.Min(1f, (health.LegSupport(-1) + health.LegSupport(1)) * 0.5f);
        bool canSprint = sprint && health.Stamina > 0.05f && !crouch;
        float top = (crouch ? crouchSpeed : canSprint ? Mathf.Lerp(walkSpeed, sprintSpeed, loadRun) : walkSpeed) * loadWalk * legs * Mathf.Lerp(0.4f, 1f, health.MotorScale) * speedScale;
        Vector3 v = pelvis.rb.linearVelocity; v.y = 0f;
        Speed = Mathf.Lerp(Speed, v.magnitude, dt * 8f);
        if (stumbling) return;   // stumbling: his momentum is in charge, he's only trying to catch himself
        Vector3 want = wish * top;
        // speeding up uses his acceleration; slowing down or turning brakes much harder
        bool braking = want.sqrMagnitude < v.sqrMagnitude * 0.9f || Vector3.Dot(want, v) < 0f;
        float rate = braking ? deceleration : Mathf.Lerp(acceleration, sprintAcceleration, sprintK);
        Vector3 F = (want - v) * rate * body.TotalMass * support;
        F = Vector3.ClampMagnitude(F, body.TotalMass * 11f * Mathf.Max(1f, speedScale) * Mathf.Max(1f, S));
        pelvis.rb.AddForce(F * 0.5f);
        body[Bone.Spine].rb.AddForce(F * 0.2f);
        body[Bone.Chest].rb.AddForce(F * 0.3f);
    }

    // the other side of the lift goes into the feet on the ground (not the one swinging through)
    void PushFeet(Vector3 force)
    {
        var l = contacts[(int)Bone.FootL]; var r = contacts[(int)Bone.FootR];
        float wl = l.touching && !body[Bone.FootL].severed ? 1f - swingL : 0f;
        float wr = r.touching && !body[Bone.FootR].severed ? 1f - swingR : 0f;
        float sum = wl + wr;
        if (sum < 1e-3f) return;
        if (wl > 0f) body[Bone.FootL].rb.AddForce(force * (wl / sum));
        if (wr > 0f) body[Bone.FootR].rb.AddForce(force * (wr / sum));
    }

    // ------------------------------------------------------------------ the gait
    // Joint angles through a stride, every 10% of the cycle (0 = this foot comes down), from human gait data.
    // Hip + = thigh forward, knee + = bent, ankle + = toes up.
    static readonly float[] WalkHip = { 25f, 20f, 12f, 4f, -4f, -10f, -6f, 10f, 22f, 27f };
    static readonly float[] WalkKnee = { 5f, 17f, 13f, 7f, 5f, 12f, 38f, 58f, 40f, 12f };
    static readonly float[] WalkAnkle = { 0f, -5f, 2f, 8f, 10f, 0f, -10f, 6f, 8f, 4f };
    static readonly float[] RunHip = { 32f, 20f, 6f, -8f, -15f, -6f, 18f, 42f, 52f, 44f };
    static readonly float[] RunKnee = { 22f, 40f, 32f, 20f, 18f, 55f, 95f, 112f, 85f, 42f };
    static readonly float[] RunAnkle = { 5f, 12f, 6f, -12f, -20f, 4f, 12f, 12f, 12f, 8f };

    float cycle;              // 0..1 through a stride: left foot comes down at 0, right at 0.5
    float gaitW;              // 0 standing still .. 1 in full stride
    float sprintK;            // 0 walking .. 1 running
    float urgency;            // how far off balance he is, 0..1
    float swingL, swingR;     // 1 while that leg is in the air
    float hipL, hipR, kneeL, kneeR, ankleL, ankleR;     // the pose this frame
    bool stumbling;
    public bool Stumbling => stumbling;
    Vector3 moveLocal = Vector3.forward;                 // the way he's moving, in his own space (for stepping back or sideways)
    Vector3 kneeTargetL, kneeTargetR, ankleTargetL, ankleTargetR;
    public float SupportNow { get; private set; }

    float strideAmp = 1f, footSlip;
    // how far in front of (+) or behind the hip a leg puts the ankle
    float FootX(float hip, float knee) => L1 * Mathf.Sin(hip * Mathf.Deg2Rad) + L2 * Mathf.Sin((hip - knee) * Mathf.Deg2Rad);

    static float Curve(float[] k, float t)
    {
        t = Mathf.Repeat(t, 1f) * k.Length;
        int i = Mathf.FloorToInt(t); float f = t - i; int n = k.Length;
        float p0 = k[(i - 1 + n) % n], p1 = k[i % n], p2 = k[(i + 1) % n], p3 = k[(i + 2) % n];
        // Catmull-Rom: smooth through every key
        return 0.5f * (2f * p1 + (-p0 + p2) * f + (2f * p0 - 5f * p1 + 4f * p2 - p3) * f * f + (-p0 + 3f * p1 - 3f * p2 + p3) * f * f * f);
    }
    float Gaitf(float[] walk, float[] run, float t) => Mathf.Lerp(Curve(walk, t), Curve(run, t), sprintK);

    void Gait(float dt, Vector3 wish)
    {
        var pelvis = body[Bone.Pelvis];
        Vector3 v = pelvis.rb.linearVelocity; v.y = 0f;
        bool canSprint = sprint && health.Stamina > 0.05f && !crouch;
        float top = (crouch ? crouchSpeed : canSprint ? Mathf.Lerp(walkSpeed, sprintSpeed, loadRun) : walkSpeed) * loadWalk * (scaledPhysics ? speedScale : 1f);   // (scaled physics: as fast as his size lets him)
        Vector3 want = wish * top;

        // Balance the way a person does it: the capture point is where he'd have to step to stop his momentum. Hit,
        // shoved, or stopping too sharply, it runs out past his feet and he stumbles after it until he's caught himself.
        float gS = -Physics.gravity.y * S;
        float hh = Mathf.Max(0.5f * S, pelvis.t.position.y - groundY);
        Vector3 cpOff = v / Mathf.Sqrt(gS / hh);
        Vector3 feetMid = (body[Bone.FootL].t.position + body[Bone.FootR].t.position) * 0.5f; feetMid.y = 0f;
        Vector3 hip = pelvis.t.position; hip.y = 0f;
        Vector3 wantOff = want / Mathf.Sqrt(gS / hh);
        float offBalance = (hip + cpOff - feetMid).magnitude - (want.sqrMagnitude > 0.01f * S * S ? wantOff.magnitude : 0f);
        urgency = Mathf.Clamp01((offBalance - 0.15f * S) / (0.3f * S));
        stumbling = stagger > 0.25f;   // only hits and shoves make him stumble; stopping is just braking

        Vector3 dir; float spd;
        if (stumbling) { dir = v.sqrMagnitude > 0.04f * S * S ? v.normalized : (hip + cpOff - feetMid).normalized; spd = Mathf.Max(v.magnitude, 0.9f * S); }
        else { spd = Mathf.Max(v.magnitude, want.magnitude * 0.85f); dir = want.sqrMagnitude > 0.01f * S * S ? want.normalized : v.sqrMagnitude > 0.04f * S * S ? v.normalized : pelvis.t.forward; }
        spd /= S;                                        // (from here on, as fast as that is for a man his size)
        moveLocal = Vector3.Slerp(moveLocal, pelvis.t.InverseTransformDirection(dir).normalized, dt * 8f);

        float moving = Mathf.Clamp01((spd - 0.12f) / 0.4f);
        gaitW = Mathf.MoveTowards(gaitW, moving, dt * 3f);
        sprintK = Mathf.MoveTowards(sprintK, stumbling ? 0f : Mathf.InverseLerp(walkSpeed * 1.15f, sprintSpeed, spd), dt * 2f);

        // cadence from speed: the stride covers ground at the speed he's going, so the feet don't skate
        // longer strides the faster he goes; the step rate is exactly what keeps the planted foot still on the ground
        strideAmp = Mathf.Clamp(spd / Mathf.Lerp(1.6f, 4.5f, sprintK) * strideScale, 0.45f, 1.5f);
        float stanceEnd = Mathf.Lerp(0.6f, 0.38f, sprintK);
        float reach = FootX(Gaitf(WalkHip, RunHip, 0f) * strideAmp, Gaitf(WalkKnee, RunKnee, 0f)) - FootX(Gaitf(WalkHip, RunHip, stanceEnd) * strideAmp, Gaitf(WalkKnee, RunKnee, stanceEnd));
        float stride = Mathf.Max(0.2f * S, reach / stanceEnd);
        float freq = Mathf.Clamp(spd * S / stride, 0.5f, 3.5f * legRate) * (stumbling ? 1.35f : 1f);
        // faster than his legs can carry him (Speed): the planted foot skims along at what the stride can't cover,
        // instead of being held still and dragged
        footSlip = gaitW > 0.3f && !stumbling ? Mathf.Clamp01(1f - freq * stride / Mathf.Max(0.01f, spd * S)) : 0f;
        // stepping backward plays the stride backward
        float sign = moveLocal.z < -0.3f ? -1f : 1f;
        if (gaitW > 0.01f) cycle = Mathf.Repeat(cycle + sign * freq * dt, 1f);
        else cycle = Mathf.MoveTowards(cycle, cycle < 0.5f ? 0f : 1f, dt * 0.5f);

        // which foot is in the air
        float swingStart = Mathf.Lerp(0.6f, 0.38f, sprintK);
        swingL = gaitW > 0.3f && Mathf.Repeat(cycle, 1f) > swingStart ? 1f : 0f;
        swingR = gaitW > 0.3f && Mathf.Repeat(cycle + 0.5f, 1f) > swingStart ? 1f : 0f;
    }

    // the leg pose from the gait, blended toward standing still as he slows down
    void LegAngles(int s, out float hip, out float knee, out float ankle, out float splay)
    {
        float t = cycle + (s > 0 ? 0.5f : 0f);
        float fwd = Mathf.Abs(moveLocal.z), side = moveLocal.x;
        hip = Gaitf(WalkHip, RunHip, t) * gaitW * strideAmp * Mathf.Lerp(0.35f, 1f, fwd) + 2f;
        knee = Mathf.Lerp(6f, Gaitf(WalkKnee, RunKnee, t), gaitW);
        ankle = Gaitf(WalkAnkle, RunAnkle, t) * gaitW;
        // stepping sideways: the leg in the air swings out the way he's going
        float inAir = (s < 0 ? swingL : swingR);
        splay = 3f + side * s * 18f * gaitW * inAir;
        if (crouch) { hip += 55f; knee += 80f; ankle += 22f; }
    }

    // The swinging foot must clear the ground. With his hips at the height his standing leg holds them, find the lowest
    // point of the swinging foot (its real size, tipped by the ankle) and, if it would scrape, bend the knee more, lift
    // the thigh a little and bring the toes up until it clears.
    static readonly float[] FootZ = { -8.36f * 1.8f / 137f, 12.64f * 1.8f / 137f }, FootY = { -6.7f * 1.8f / 137f, 4.3f * 1.8f / 137f };
    float Vert(float hip, float knee) => L1 * Mathf.Cos(hip * Mathf.Deg2Rad) + L2 * Mathf.Cos((hip - knee) * Mathf.Deg2Rad);
    float FootLow(float hip, float knee, float ankle)
    {
        float pitch = (hip - knee + ankle) * Mathf.Deg2Rad, lo = 1f;
        foreach (float y in FootY) foreach (float z in FootZ) lo = Mathf.Min(lo, y * Mathf.Cos(pitch) + z * Mathf.Sin(pitch));
        return lo * sizeScale;
    }
    void ClearGround(float[,] a)
    {
        bool airL = swingL > 0.5f, airR = swingR > 0.5f;
        if (!airL && !airR) return;
        // hips: held up by whichever leg is standing (both off the ground mid-run: the longer one)
        float hipY = 0f;
        for (int i = 0; i < 2; i++) if (!(i == 0 ? airL : airR)) hipY = Mathf.Max(hipY, Vert(a[i, 0], a[i, 1]) - FootLow(a[i, 0], a[i, 1], a[i, 2]));
        if (hipY <= 0f) for (int i = 0; i < 2; i++) hipY = Mathf.Max(hipY, Vert(a[i, 0], a[i, 1]) - FootLow(a[i, 0], a[i, 1], a[i, 2]));
        float need = Mathf.Lerp(walkClearance, runClearance, sprintK) * S;
        for (int i = 0; i < 2; i++)
        {
            if (!(i == 0 ? airL : airR)) continue;
            for (int it = 0; it < 30; it++)
            {
                float low = hipY - Vert(a[i, 0], a[i, 1]) + FootLow(a[i, 0], a[i, 1], a[i, 2]);
                if (low >= need) break;
                a[i, 1] = Mathf.Min(a[i, 1] + 4f, 130f);      // bend the knee
                a[i, 0] = Mathf.Min(a[i, 0] + 1.5f, 90f);     // lift the thigh a touch
                a[i, 2] = Mathf.Min(a[i, 2] + 2f, 18f);       // toes up
            }
        }
    }

    // the hidden force: knee and foot held where the animated pose puts them, the leg in the air carried along
    void HoldLegs(float support)
    {
        if (state != State.Standing) return;
        float g = -Physics.gravity.y * S;
        Vector3 bodyV = body[Bone.Pelvis].rb.linearVelocity;
        for (int s = -1; s <= 1; s += 2)
        {
            var foot = body[s < 0 ? Bone.FootL : Bone.FootR];
            var shin = body[s < 0 ? Bone.ShinL : Bone.ShinR];
            if (foot.severed || shin.severed || health.LegSupport(s) <= 0.05f) continue;
            float legMass = (body[s < 0 ? Bone.ThighL : Bone.ThighR].mass + shin.mass + foot.mass) * (scaledPhysics ? body.MassScale : 1f);
            bool inAir = (s < 0 ? swingL : swingR) > 0.5f;
            Vector3 kneeT = s < 0 ? kneeTargetL : kneeTargetR, ankleT = s < 0 ? ankleTargetL : ankleTargetR;
            float hold = footHold * support * (1f - 0.6f * stagger);
            // (legs cycling faster than a man's (Speed) are held that much tighter, or they lag behind the stride and barely move)
            float r = legRate, r2 = r * r;
            Vector3 Fk = ((kneeT - shin.t.position) * 220f * r2 + (bodyV - shin.rb.linearVelocity) * 18f * r) * legMass * 0.5f;
            shin.rb.AddForce(Vector3.ClampMagnitude(Fk, legMass * 60f * S * r2) * hold);
            Vector3 aErr = ankleT - foot.t.position;
            if (!inAir) aErr.y = Mathf.Min(aErr.y, 0f);   // a foot on the ground is only ever pressed down, never lifted
            Vector3 footV = inAir ? bodyV : new Vector3(bodyV.x, 0f, bodyV.z) * footSlip;
            Vector3 Fa = (aErr * 240f * r2 + (footV - foot.rb.linearVelocity) * 18f * r) * legMass * 0.5f;
            foot.rb.AddForce((Vector3.ClampMagnitude(Fa, legMass * 70f * S * r2) + (inAir ? Vector3.up * legMass * g : Vector3.zero)) * hold);
        }
    }

    // ------------------------------------------------------------------ poses
    void PoseBody(float dt, float motor)
    {
        bool down = state == State.Falling || state == State.Down;
        // down but alive he keeps some tension in him (dead, he has none)
        float tone = health.IsDead ? 0.02f : down ? Mathf.Lerp(0.06f, 0.35f, motor) : motor;

        // spine always keeps some stiffness, it shouldn't fold like paper
        float spineTone = health.IsDead ? 0.25f : Mathf.Max(0.45f, tone);
        foreach (var p in body.parts)
        {
            if (p.joint == null) continue;
            float k = p.id == Bone.Spine || p.id == Bone.Chest ? spineTone : tone;
            if (p.broken) k *= 0.12f;
            if (p.severed) k = 0.04f;
            if (p.IsLeg && health.LegsParalysed) k = 0.03f;
            body.Drive(p, k);
        }

        float camPitch = cam != null && playerControlled ? cam.Pitch : 0f, camYaw = cam != null && playerControlled ? cam.Yaw : facing;
        float look = Mathf.DeltaAngle(body[Bone.Chest].t.eulerAngles.y, camYaw);
        float lean = crouch ? 10f : 0f;

        // ---- legs: work out both, make sure the swinging foot clears the ground, then pose them
        var ang = new float[2, 4];
        for (int s = -1; s <= 1; s += 2)
        {
            float hip, knee, ankle, splay;
            if (state == State.Standing) LegAngles(s, out hip, out knee, out ankle, out splay);
            else if (state == State.GettingUp)
            {
                // tuck the legs under him first, then stand
                float g = Mathf.SmoothStep(0f, 1f, getUp);
                hip = Mathf.Lerp(105f, 2f, g); knee = Mathf.Lerp(120f, 6f, g); ankle = Mathf.Lerp(25f, 0f, g); splay = 3f;
                lean = Mathf.Lerp(35f, 0f, g);
            }
            else { hip = 15f; knee = 20f; ankle = 5f; splay = 4f; lean = 5f; }
            int i0 = s < 0 ? 0 : 1;
            ang[i0, 0] = hip; ang[i0, 1] = knee; ang[i0, 2] = ankle; ang[i0, 3] = splay;
        }
        if (state == State.Standing && hunch > 0.001f)
            for (int i = 0; i < 2; i++) { ang[i, 0] += 18f * hunch; ang[i, 1] += 30f * hunch; ang[i, 2] += 8f * hunch; ang[i, 3] += 4f * hunch; }   // sunk at the knees
        if (state == State.Standing) ClearGround(ang);

        for (int s = -1; s <= 1; s += 2)
        {
            int i0 = s < 0 ? 0 : 1;
            float hip = ang[i0, 0], knee = ang[i0, 1], ankle = ang[i0, 2], splay = ang[i0, 3];
            var thigh = body[s < 0 ? Bone.ThighL : Bone.ThighR];
            var shin = body[s < 0 ? Bone.ShinL : Bone.ShinR];
            var foot = body[s < 0 ? Bone.FootL : Bone.FootR];
            if (s < 0) { hipL = hip; kneeL = knee; ankleL = ankle; } else { hipR = hip; kneeR = knee; ankleR = ankle; }
            body.Pose(thigh, hip, 0f, splay);
            body.Pose(shin, -knee);
            body.Pose(foot, ankle);

            // where that pose puts the knee and ankle in the world, for the hidden leg force
            var pel = body[Bone.Pelvis].t;
            float h = hip * Mathf.Deg2Rad, sh = (hip - knee) * Mathf.Deg2Rad;
            Vector3 kneeW = thigh.t.position + pel.TransformDirection(new Vector3(0f, -Mathf.Cos(h), Mathf.Sin(h))) * L1;
            Vector3 ankleW = kneeW + pel.TransformDirection(new Vector3(0f, -Mathf.Cos(sh), Mathf.Sin(sh))) * L2;
            ankleW.y = Mathf.Max(ankleW.y, groundY + AnkleH);
            if (s < 0) { kneeTargetL = kneeW; ankleTargetL = ankleW; } else { kneeTargetR = kneeW; ankleTargetR = ankleW; }
            float quick = legRate * legRate;   // (Speed: muscles quick enough for the faster stride)
            if (state == State.Standing) { body.Drive(thigh, tone * 0.9f * quick); body.Drive(shin, tone * 0.9f * quick); body.Drive(foot, tone * 1.1f * quick); }
        }

        // ---- spine and head: steady head, eyes on where the camera looks
        float run = sprintK * gaitW;
        // hunched (Ooze): back rounded right over, head pushed forward and craned up to see
        float hb = state == State.Standing ? hunch : 0f;
        body.Pose(body[Bone.Spine], lean * 0.5f + 2f * run + 20f * hb, look * 0.15f + chestTwist * 0.4f);
        body.Pose(body[Bone.Chest], lean * 0.5f + 4f * run + 30f * hb, look * 0.2f + chestTwist * 0.6f);
        body.Pose(body[Bone.Head], down ? 0f : camPitch * 0.75f - lean - 5f * run - 30f * hb, down ? 0f : look * 0.65f);

        // ---- arms: they swing against the legs, easy walking, pumping hard with bent elbows running;
        // stumbling, they go out to the sides to catch his balance
        for (int s = -1; s <= 1; s += 2)
        {
            bool reach = ((s < 0 ? reachL : reachR) || (s < 0 ? aimL : aimR)) && !down;
            var ad = s < 0 ? armL : armR;
            if (ad.on && !down && !Loose(s)) { DrivenArm(s, ad, motor); continue; }
            if (Blocking && !down && !Loose(s)) { GuardArm(s, motor); continue; }
            ArmPose(s, reach, motor);
        }

        // ---- Euphoria-style reflexes
        bool aware = !health.IsDead && motor > 0.15f;
        // Falling, Red Dead style: high up he flails, arms wheeling and legs pedalling for footing; close to the ground
        // he throws his arms out to catch himself. Tumbling along the ground he covers his head; once he's stopped,
        // hurt, he writhes. Dead, none of it: the plain ragdoll.
        float above = body[Bone.Pelvis].t.position.y - groundY;
        float fallV = -body[Bone.Pelvis].rb.linearVelocity.y;
        if (Blocking && aware && (state == State.Falling || (state == State.Down && body[Bone.Chest].rb.linearVelocity.magnitude > 2.5f))) Ball(motor);
        else if (state == State.Falling && aware && braceWhenFalling)
        {
            if (above - Mathf.Max(0f, fallV) * 0.25f > 1.2f * S && !AnythingTouching()) Flail(motor); else Brace(motor);
        }
        else if (state == State.Down && aware && body[Bone.Chest].rb.linearVelocity.magnitude > 2.5f) Protect(motor);
        else if (state == State.Down && aware && writheWhenHurt && health.Pain > 0.25f) Writhe(motor);
        else if (state == State.Standing && aware && clutchWounds && lastHit != null && Time.time - lastHitT < 3f && health.Pain > 0.15f && !reachL && !reachR && !stumbling)
            Clutch(lastHit, motor * 0.9f);
    }

    // blocking: the forearm up in front of his face, elbow in, fist at his brow
    void GuardArm(int side, float motor)
    {
        var u = body[side < 0 ? Bone.UpperArmL : Bone.UpperArmR]; var l = body[side < 0 ? Bone.LowerArmL : Bone.LowerArmR]; var h = body[side < 0 ? Bone.HandL : Bone.HandR];
        if (u.severed || u.joint == null) return;
        body.Pose(u, GuardShoulder, GuardTwist * side, GuardOut);
        body.Pose(l, GuardElbow);
        body.Pose(h, 0f);
        body.Drive(u, 1.4f * motor); body.Drive(l, 1.3f * motor);
    }
    // (the guard's angles: upper arm raised forward, its twist (- turns the forearm in across his face), out to the
    // side (+ swings the elbow out, which with the twist brings the fists together), and the elbow's bend)
    // (measured in Unity: fists 7 cm either side of the middle of his face, at eye height, 18 cm in front of it)
    public static float GuardShoulder = 80f, GuardTwist = -50f, GuardOut = 30f, GuardElbow = 148f;

    // blocking in the air or tumbling: a cannonball. Knees pulled up to his chest, arms wrapped round his shins,
    // back rounded and head tucked down
    void Ball(float motor)
    {
        for (int s = -1; s <= 1; s += 2)
        {
            var u = body[s < 0 ? Bone.UpperArmL : Bone.UpperArmR]; var l = body[s < 0 ? Bone.LowerArmL : Bone.LowerArmR];
            if (u.joint != null && !u.severed && !Loose(s))
            {
                body.Pose(u, 50f, 0f, 14f);
                body.Pose(l, 110f);
                body.Drive(u, 1.4f * motor); body.Drive(l, 1.3f * motor);
            }
            else if (Loose(s)) LooseArm(s);
            var th = body[s < 0 ? Bone.ThighL : Bone.ThighR]; var sh = body[s < 0 ? Bone.ShinL : Bone.ShinR];
            if (th.joint == null || th.severed) continue;
            body.Pose(th, 125f, 0f, 4f); body.Pose(sh, -145f);
            body.Drive(th, 1.3f * motor); body.Drive(sh, 1.2f * motor);
        }
        body.Pose(body[Bone.Spine], 30f); body.Pose(body[Bone.Chest], 25f);
        body.Drive(body[Bone.Spine], 1.2f * motor); body.Drive(body[Bone.Chest], 1.2f * motor);
        body.Pose(body[Bone.Head], 40f);
        body.Drive(body[Bone.Head], 1f * motor);
    }

    void DrivenArm(int side, ArmDrive ad, float motor)
    {
        var u = body[side < 0 ? Bone.UpperArmL : Bone.UpperArmR]; var l = body[side < 0 ? Bone.LowerArmL : Bone.LowerArmR]; var h = body[side < 0 ? Bone.HandL : Bone.HandR];
        body.PoseRotation(u, Quaternion.FromToRotation(Vector3.down, ad.dir.normalized));
        body.Pose(l, ad.elbow);
        body.Pose(h, 0f);
        body.Drive(u, ad.drive * motor); body.Drive(l, ad.drive * 0.8f * motor);
    }

    void ArmPose(int side, bool reach, float motor)
    {
        if (Loose(side)) { LooseArm(side); return; }
        var u = body[side < 0 ? Bone.UpperArmL : Bone.UpperArmR]; var l = body[side < 0 ? Bone.LowerArmL : Bone.LowerArmR]; var h = body[side < 0 ? Bone.HandL : Bone.HandR];
        if (reach && cam != null)
        {
            // aim from geometry: point the arm along the look direction, measured in the chest's own space
            Vector3 d = body[Bone.Chest].t.InverseTransformDirection(cam.Forward).normalized;
            d.x += 0.12f * side;                          // a little out to the side so the hands don't cross
            body.PoseRotation(u, Quaternion.FromToRotation(Vector3.down, d.normalized));
            body.Pose(l, 4f);
            body.Pose(h, 0f);
            body.Drive(u, Mathf.Min(1.6f, motor * 1.6f));
            return;
        }
        if (stumbling && state == State.Standing)
        {
            float n = VoxelGrid.Noise(new Vector3(Time.time * 3f, side * 5f, 3f));
            body.Pose(u, 15f + 50f * (n - 0.5f), 0f, 55f + 20f * n);
            body.Pose(l, 25f + 20f * n);
            body.Pose(h, 0f);
            return;
        }
        // the arm swings with the opposite leg (against the leg on its own side)
        float sameHip = side < 0 ? hipL : hipR;
        float swing = -(sameHip - 8f * gaitW) * Mathf.Lerp(0.55f, 1.1f, sprintK) * gaitW;
        float elbow = Mathf.Lerp(12f, 88f, sprintK * gaitW) + Mathf.Max(0f, swing) * 0.35f;
        float hb = state == State.Standing ? hunch : 0f;
        swing = swing * (1f - 0.6f * hb) + 22f * hb;          // hunched: arms hang heavy and forward
        elbow += 15f * hb;
        body.Pose(u, swing + 3f, 0f, Mathf.Lerp(6f, 10f, sprintK));
        body.Pose(l, elbow);
        body.Pose(h, 4f + 8f * sprintK);
    }

    // falling: arms thrown out toward the ground he's about to hit, head tucked in
    void Brace(float motor)
    {
        var chest = body[Bone.Chest];
        Vector3 v = chest.rb.linearVelocity; v.y = 0f;
        Vector3 fall = v.sqrMagnitude > 0.25f ? v.normalized : Vector3.ProjectOnPlane(chest.t.up, Vector3.up).normalized;
        for (int s = -1; s <= 1; s += 2)
        {
            var u = body[s < 0 ? Bone.UpperArmL : Bone.UpperArmR]; var l = body[s < 0 ? Bone.LowerArmL : Bone.LowerArmR];
            if (u.joint == null || u.severed) continue;
            if (Loose(s)) { LooseArm(s); continue; }
            Vector3 d = chest.t.InverseTransformDirection((fall * 0.9f + Vector3.down).normalized);
            d.x += 0.3f * s;
            body.PoseRotation(u, Quaternion.FromToRotation(Vector3.down, d.normalized));
            body.Pose(l, 18f);
            body.Drive(u, 1.3f * motor); body.Drive(l, 1.1f * motor);
        }
        body.Pose(body[Bone.Head], 35f);
        body.Drive(body[Bone.Head], 1f * motor);
    }

    // in the air: arms wheeling out and up, out of step with each other, legs pedalling, head up looking for the ground
    void Flail(float motor)
    {
        float t = Time.time * 9f;
        for (int s = -1; s <= 1; s += 2)
        {
            var u = body[s < 0 ? Bone.UpperArmL : Bone.UpperArmR]; var l = body[s < 0 ? Bone.LowerArmL : Bone.LowerArmR];
            if (u.joint != null && !u.severed && !Loose(s))
            {
                float a = t + (s < 0 ? 0f : 2.7f);
                body.Pose(u, 50f * Mathf.Cos(a), 0f, 80f + 30f * Mathf.Sin(a));
                body.Pose(l, 35f + 25f * Mathf.Sin(a + 1.2f));
                body.Drive(u, 1.2f * motor); body.Drive(l, 0.9f * motor);
            }
            else if (Loose(s)) LooseArm(s);
            var th = body[s < 0 ? Bone.ThighL : Bone.ThighR]; var sh = body[s < 0 ? Bone.ShinL : Bone.ShinR];
            if (th.joint == null || th.severed) continue;
            float b = t * 0.8f + (s < 0 ? 0f : Mathf.PI);
            body.Pose(th, 25f + 25f * Mathf.Sin(b), 0f, 6f);
            body.Pose(sh, -(35f + 30f * Mathf.Sin(b + 1f)));
            body.Drive(th, 0.8f * motor); body.Drive(sh, 0.7f * motor);
        }
        body.Pose(body[Bone.Spine], -5f); body.Pose(body[Bone.Chest], -5f);
        body.Pose(body[Bone.Head], -10f);
        body.Drive(body[Bone.Head], 0.8f * motor);
    }

    // tumbling along the ground: forearms up round his head, knees drawn up, curled
    void Protect(float motor)
    {
        for (int s = -1; s <= 1; s += 2)
        {
            var u = body[s < 0 ? Bone.UpperArmL : Bone.UpperArmR]; var l = body[s < 0 ? Bone.LowerArmL : Bone.LowerArmR];
            if (u.joint != null && !u.severed && !Loose(s))
            {
                body.Pose(u, 120f, 0f, 25f);
                body.Pose(l, 130f);
                body.Drive(u, 1.1f * motor); body.Drive(l, 1f * motor);
            }
            var th = body[s < 0 ? Bone.ThighL : Bone.ThighR]; var sh = body[s < 0 ? Bone.ShinL : Bone.ShinR];
            if (th.joint == null || th.severed) continue;
            body.Pose(th, 55f); body.Pose(sh, -70f);
            body.Drive(th, 0.6f * motor); body.Drive(sh, 0.6f * motor);
        }
        body.Pose(body[Bone.Spine], 15f); body.Pose(body[Bone.Chest], 10f);
        body.Pose(body[Bone.Head], 35f);
        body.Drive(body[Bone.Head], 1f * motor);
    }

    // hurt on the ground: one hand on his worst wound, legs drawing up and kicking slowly, body curling
    void Writhe(float motor)
    {
        BonePart worst = WorstWound();
        if (worst != null) Clutch(worst, motor * 0.8f);
        float t = Time.time, pain = health.Pain;
        float k = Mathf.Lerp(0.15f, 0.45f, pain) * motor;
        for (int s = -1; s <= 1; s += 2)
        {
            var th = body[s < 0 ? Bone.ThighL : Bone.ThighR]; var sh = body[s < 0 ? Bone.ShinL : Bone.ShinR];
            if (th.joint == null || th.severed) continue;
            float n1 = VoxelGrid.Noise(new Vector3(t * 0.6f, s * 7.3f, 1f)), n2 = VoxelGrid.Noise(new Vector3(t * 0.8f, s * 3.1f, 5f));
            body.Pose(th, 20f + 70f * n1 * pain, 0f, 10f * (n2 - 0.5f));
            body.Pose(sh, -(30f + 80f * n2 * pain));
            body.Drive(th, k); body.Drive(sh, k);
        }
        float curl = VoxelGrid.Noise(new Vector3(t * 0.5f, 2f, 9f));
        body.Pose(body[Bone.Spine], 10f + 15f * curl * pain);
        body.Pose(body[Bone.Chest], 5f + 10f * curl * pain);
        body.Pose(body[Bone.Head], 20f * curl, 40f * (VoxelGrid.Noise(new Vector3(t * 0.4f, 4f, 2f)) - 0.5f));
    }

    BonePart WorstWound()
    {
        BonePart best = null; float score = 0.05f;
        foreach (var p in body.parts)
        {
            if (p.severed || p.grid == null) continue;
            float sc = (1f - Mathf.Clamp01(p.hp / p.maxHp)) + p.artery * 0.6f + p.bleed * 0.5f + (p.broken ? 0.3f : 0f);
            if (sc > score) { score = sc; best = p; }
        }
        if (lastHit != null && !lastHit.severed && Time.time - lastHitT < 4f) best = lastHit;
        return best;
    }

    // a hand goes to a wound and presses on it
    void Clutch(BonePart wound, float strength)
    {
        if (wound == null || wound.t == null) return;
        Vector3 at = wound.World((wound.a + wound.b) * 0.5f);
        // the hand on the same side unless that arm is the one that's hurt (or gone)
        int side = Vector3.Dot(at - body[Bone.Chest].t.position, body[Bone.Chest].t.right) >= 0f ? 1 : -1;
        bool hurtArm(int sd) => wound.IsArm && wound.side == sd;
        bool usable(int sd) => !body[sd < 0 ? Bone.UpperArmL : Bone.UpperArmR].severed && body[sd < 0 ? Bone.UpperArmL : Bone.UpperArmR].joint != null;
        if (hurtArm(side) || !usable(side)) side = -side;
        if (hurtArm(side) || !usable(side)) return;
        var u = body[side < 0 ? Bone.UpperArmL : Bone.UpperArmR]; var l = body[side < 0 ? Bone.LowerArmL : Bone.LowerArmR];
        var chest = body[Bone.Chest];
        Vector3 to = at - u.t.position;
        float A = 24f * HumanBody.P, B = 28f * HumanBody.P;
        float dist = Mathf.Clamp(to.magnitude, 0.08f, (A + B) * 0.98f);
        float elbow = 180f - Mathf.Acos(Mathf.Clamp((A * A + B * B - dist * dist) / (2f * A * B), -1f, 1f)) * Mathf.Rad2Deg;
        // point the upper arm a little outside the line to the wound, so with the elbow bent the hand lands on it
        float open = Mathf.Acos(Mathf.Clamp((A * A + dist * dist - B * B) / (2f * A * dist), -1f, 1f)) * Mathf.Rad2Deg;
        Vector3 d = chest.t.InverseTransformDirection(to.normalized);
        Vector3 bendAxis = Vector3.Cross(d, Vector3.forward); if (bendAxis.sqrMagnitude < 1e-4f) bendAxis = Vector3.right;
        Vector3 upperDir = Quaternion.AngleAxis(-open, bendAxis.normalized) * d;
        body.PoseRotation(u, Quaternion.FromToRotation(Vector3.down, upperDir));
        body.Pose(l, elbow);
        body.Drive(u, strength); body.Drive(l, strength);
    }

    // ------------------------------------------------------------------ for the on-screen readout
    public bool GaitWalking => gaitW > 0.1f;
    public float GaitT => cycle;
    public int SwingSide => swingL > swingR ? -1 : 1;
    public Vector3 FootTarget(int side) => side < 0 ? ankleTargetL : ankleTargetR;
    public float FootError(int side) { var f = body[side < 0 ? Bone.FootL : Bone.FootR]; return (FootTarget(side) - f.t.position).magnitude; }

    // walking through blood: the next steps leave bloody footprints
    float stepT; bool leftStep; int bloodyFeet;
    void Footsteps(float dt)
    {
        if (state != State.Standing || Speed < 0.3f || footing <= 0f) return;
        stepT += Speed * dt / 0.7f;
        if (stepT < 1f) return;
        stepT -= 1f; leftStep = !leftStep;
        var foot = body[leftStep ? Bone.FootL : Bone.FootR];
        if (foot.severed) return;
        Vector3 at = foot.World(new Vector3(0, -6f * HumanBody.P, 2.14f * HumanBody.P)); at.y = groundY;
        if (Stepped != null) Stepped(at);
        if (BloodFX.WetAt(at) > 0.25f) { bloodyFeet = 10; body.Paint(foot, foot.Local(at), 0.05f, 0, 0.8f); }
        else if (bloodyFeet > 0) { BloodFX.Footprint(at + Vector3.up * 0.001f, foot.t.forward, bloodyFeet / 10f); bloodyFeet--; }
    }

    // ------------------------------------------------------------------ grabbing
    // A grabbing hand sticks exactly where it grabbed. On something that can't move (the floor, walls, pillars) the hand
    // is pinned in place (no physics on it at all, so nothing can make it slide); on something that moves, it's put
    // back on the same spot of that thing every physics step. The arm can still stretch and swing from it.
    class Hold { public bool on, pinned; public Rigidbody rb; public Vector3 local; public Quaternion localRot; public readonly System.Collections.Generic.List<Collider> ignored = new System.Collections.Generic.List<Collider>(); }
    readonly Hold holdL = new Hold(), holdR = new Hold();

    void Stick(Hold h, BonePart hand)
    {
        if (!h.on || hand.rb == null) return;
        if (h.pinned) return;
        if (h.rb == null) return;
        Vector3 at = h.rb.transform.TransformPoint(h.local);
        Quaternion q = h.rb.rotation * h.localRot;
        float len = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
        if (len < 1e-4f || float.IsNaN(len)) return;   // (whatever it held is broken or gone)
        q = new Quaternion(q.x / len, q.y / len, q.z / len, q.w / len);
        hand.rb.position = at; hand.rb.rotation = q;
        hand.rb.linearVelocity = h.rb.GetPointVelocity(at);
    }
    void Unstick(Hold h, BonePart hand)
    {
        if (!h.on) return;
        h.on = false;
        if (h.pinned && hand.rb != null) { hand.rb.isKinematic = false; hand.rb.linearVelocity = Vector3.zero; }
        Touching(h, hand, true);
        h.pinned = false; h.rb = null;
    }

    void Grab(ref FixedJoint g, Bone handId, bool want)
    {
        var hand = body[handId];
        var hold = handId == Bone.HandL ? holdL : holdR;
        if (handId == Bone.HandL ? noGrabL || busyL : noGrabR || busyR) want = false;
        if (!want || hand.severed) { if (g != null) { Destroy(g); g = null; } Unstick(hold, hand); return; }
        if (g == null && hold.on) Unstick(hold, hand);          // the grip broke
        if (g != null) { Stick(hold, hand); return; }
        // what the hand is on: what the physics says it touched, or failing that (a fast stretched hand landing on the
        // floor or a wall can arrive between physics reports) whatever is right at its fingertips
        var c = contacts[(int)handId];
        Collider touched = c.touching ? c.touched : null;
        if (touched == null) touched = AtHand(hand);
        if (touched == null) return;
        if (CanGrabThing != null && !CanGrabThing(handId == Bone.HandL ? -1 : 1, touched)) return;
        g = hand.t.gameObject.AddComponent<FixedJoint>();
        var rb = touched.attachedRigidbody;
        if (rb != null) g.connectedBody = rb;
        g.breakForce = unbreakableGrip ? float.PositiveInfinity : body.TotalMass * -Physics.gravity.y * 3f;
        g.breakTorque = g.breakForce;
        hold.on = true; hold.rb = rb;
        if (rb == null || rb.isKinematic) { hold.pinned = true; hand.rb.linearVelocity = Vector3.zero; hand.rb.isKinematic = true; }
        else
        {
            hold.pinned = false; hold.local = rb.transform.InverseTransformPoint(hand.t.position); hold.localRot = Quaternion.Inverse(rb.rotation) * hand.rb.rotation;
            // a held thing doesn't bump against the hand and arm holding it: the hand itself never hurts it
            hold.ignored.Clear();
            var who = HumanBody.BodyOf(touched);
            if (who != null && who != body) { foreach (var p in who.parts) if (p.col != null) hold.ignored.Add(p.col); }
            else hold.ignored.AddRange(rb.GetComponentsInChildren<Collider>());
            Touching(hold, hand, false);
        }
    }

    static readonly Collider[] atHand = new Collider[8];
    Collider AtHand(BonePart hand)
    {
        float r = hand.radius * body.Size + 0.02f;
        int n = Physics.OverlapSphereNonAlloc(hand.t.position, r, atHand, ~0, QueryTriggerInteraction.Ignore);
        Collider best = null; float bd = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var o = atHand[i];
            if (o == null || body.Owns(o)) continue;
            float d = o is TerrainCollider ? 0f : (o.ClosestPoint(hand.t.position) - hand.t.position).sqrMagnitude;   // (ClosestPoint doesn't work on terrain)
            if (d < bd) { bd = d; best = o; }
        }
        return best;
    }

    // the held thing against this side's hand and forearm: collisions off while holding, back on after
    void Touching(Hold h, BonePart hand, bool on)
    {
        var lower = hand.parent;
        foreach (var c in h.ignored)
        {
            if (c == null) continue;
            if (hand.col != null) Physics.IgnoreCollision(hand.col, c, !on);
            if (lower != null && lower.col != null) Physics.IgnoreCollision(lower.col, c, !on);
        }
        if (on) h.ignored.Clear();
    }

    void ReleaseGrab(bool left)
    {
        if (left) { if (grabL != null) Destroy(grabL); grabL = null; Unstick(holdL, body[Bone.HandL]); }
        else { if (grabR != null) Destroy(grabR); grabR = null; Unstick(holdR, body[Bone.HandR]); }
    }
}
