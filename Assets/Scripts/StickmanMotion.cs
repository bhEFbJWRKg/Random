using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// The stickman's body as an ACTIVE RAGDOLL (the Euphoria idea, fully physical).
// Every body part is always a real physics object. Nothing is animated and nothing pushes him from outside:
// his muscles are the joint motors, each one turning its joint toward a target angle with a limited strength.
//   Standing: the ankles and hips keep his weight over his feet, like a real person swaying.
//   Walking: SIMBICON. Each step the swing leg lifts and reaches; where the foot lands is corrected by where his weight
//            is and how fast it's moving, which is what keeps him up. The stance hip holds the trunk up against the planted leg.
//   Hit or tripped: he stumbles and steps to catch himself. If he can't, he falls with real reflexes (arms out to brace).
//   Getting up: goal by goal with his own arms and legs (push up or sit up, feet under, rock forward, rise).
//   Hurt, tired, bleeding, starving: weaker muscles. Knocked out or dead: no muscles at all, he's limp.
// Part of StickmanController (the same component); see StickmanController.cs for health, wounds, blood and the rest.
public partial class StickmanController
{
    // ================= Settings =================
    [Header("Muscles (the body moves itself, nothing is animated)")]
    [Tooltip("Overall muscle strength. 1 = a fit adult. Injury, blood loss, exhaustion and hunger weaken it from there")]
    [SerializeField, Range(0.3f, 2.5f)] private float muscleStrength = 0.8f;
    [Tooltip("How tightly the muscles follow what he's trying to do. Higher = stiffer and snappier, lower = looser and floppier")]
    [SerializeField, Range(0.3f, 2f)] private float muscleTightness = 1f;
    [Tooltip("How much his joints resist when he's limp (knocked out, dead)")]
    [SerializeField, Range(0f, 0.3f)] private float limpFriction = 0.04f;
    [Tooltip("Leans further than this (degrees) and he can't save it: he falls")]
    [SerializeField, Range(30f, 80f)] private float fallAngle = 55f;

    [Header("Animated movement (smooth animation on a real physics body)")]
    [Tooltip("On: his limbs follow the smooth walk / run / sprint animation with their muscles, and hidden forces hold him up and move him. " +
             "Every body part stays real physics, so hits, walls and collisions still shove him, and a hard enough hit knocks him over. " +
             "Off: fully self-balanced stepping (see Walking)")]
    [SerializeField] private bool animated = true;
    [Tooltip("How tightly his limbs follow the animation. Higher = cleaner animation, lower = floppier and more affected by hits")]
    [SerializeField, Range(0.5f, 8f)] private float animationFirmness = 4f;
    [Tooltip("How firmly his body is held at standing height (springiness of the legs)")]
    [SerializeField] private float legSpring = 25f;
    [Tooltip("How much that springiness is calmed. Too low and he bounces off the ground with every step (the old 9 made him hop)")]
    [SerializeField] private float legCalm = 35f;

    [Header("Balance assist (hidden forces, like TABS)")]
    [Tooltip("0 = fully physical (only his muscles). 1 = hidden forces keep his chest upright, hold his weight up, push him along at the speed he wants " +
             "and lift him when he gets up. His arms and legs still move physically. Fades with his muscle power: hurt, exhausted or half conscious = less help")]
    [SerializeField, Range(0f, 1f)] private float assist = 1f;
    [Tooltip("How hard his chest is held upright (x his body weight x his height, per radian of tilt)")]
    [SerializeField] private float uprightHold = 25f;
    [SerializeField] private float uprightCalm = 0.6f;
    [Tooltip("Tipped this far (degrees) from upright and the help lets go: he falls. Lower = easier to knock over")]
    [SerializeField] private float uprightGivesUp = 40f;
    [Tooltip("How hard his hips are held up when his legs sag (x body weight per share of his height lost)")]
    [SerializeField] private float supportStrength = 4f;
    [Tooltip("Most the hips are held up with, x body weight")]
    [SerializeField] private float maxSupport = 1.3f;
    [Tooltip("How quickly he's pushed to the speed he wants (per second)")]
    [SerializeField] private float driveStrength = 6f;
    [Tooltip("Strongest push along the ground, x gravity")]
    [SerializeField] private float maxDrive = 1.2f;
    [Tooltip("Push in the air, compared with on the ground")]
    [SerializeField, Range(0f, 1f)] private float airDrive = 0.12f;
    [Tooltip("Seconds of a lifted get-up (with the assist on). He still tucks his legs, plants his hands and straightens himself")]
    [SerializeField] private float assistedGetUpTime = 1.2f;

    [Header("Getting up (only once he's really down)")]
    [Tooltip("He only gets up lying on something (his chest or hips, or at least 3 parts, touching the ground), and once every part of him is slower than this, m/s")]
    [SerializeField] private float settledSpeed = 0.25f;
    [Tooltip("...and no part spinning faster than this, degrees per second")]
    [SerializeField] private float settledSpin = 60f;
    [Tooltip("Seconds he has to lie still like that before he starts getting up")]
    [SerializeField] private float settledTime = 0.5f;
    [Tooltip("Steepest ground he gets up on, degrees. Steeper and he stays down (or slides on down) until he reaches flatter ground. " +
             "If he's stuck lying still on a steep slope for 5 seconds he tries anyway")]
    [SerializeField, Range(0f, 90f)] private float maxGetUpSlope = 38f;

    [Header("Walking (balance comes only from where he puts his feet)")]
    [Tooltip("Seconds the swing leg spends lifting before it reaches for the ground (less = quicker steps)")]
    [SerializeField] private float stepLiftTime = 0.1407f;
    [SerializeField] private float stepLiftTimePerSpeed = -0.01881f;
    [Tooltip("Swing thigh angle while lifting, degrees forward of straight down")]
    [SerializeField] private float stepLiftHip = 23.54f;
    [SerializeField] private float stepLiftHipPerSpeed = 1.792f;
    [SerializeField] private float stepLiftKnee = -67.78f;
    [SerializeField] private float stepLiftAnkle = 22.3f;
    [Tooltip("Lifting: how much the swing leg reaches further for each m/s he's moving")]
    [SerializeField] private float stepLiftSpeedFeedback = 3.34f;
    [Tooltip("Swing thigh angle as it reaches for the ground")]
    [SerializeField] private float stepReachHip = 3.902f;
    [SerializeField] private float stepReachHipPerSpeed = -0.02621f;
    [SerializeField] private float stepReachKnee = -0.3785f;
    [SerializeField] private float stepReachAnkle = 8f;
    [Tooltip("Reaching: how much further forward the foot goes for each metre his weight is ahead of the planted foot (the balance)")]
    [SerializeField] private float stepBalance = 20.42f;
    [Tooltip("Reaching: how much the foot lands short or long to speed up or slow down to the speed he wants")]
    [SerializeField] private float stepSpeedFeedback = 10.77f;
    [SerializeField] private float stanceKnee = -2.128f;
    [Tooltip("How firmly the planted ankle holds (lower lets the body roll over the foot)")]
    [SerializeField, Range(0.05f, 1f)] private float stanceAnkleStrength = 0.6677f;
    [Tooltip("Chest lean while walking, degrees (negative = forward)")]
    [SerializeField] private float walkTorso = 2.4f;
    [Tooltip("Extra forward lean per m/s")]
    [SerializeField] private float leanPerSpeed = -2.006f;
    [Tooltip("How quickly he gets up to speed, m/s per second (a real person takes a few steps)")]
    [SerializeField] private float walkAcceleration = 1.225f;
    [Tooltip("Starting off: how far (metres) his weight tips past his front foot before the first step")]
    [SerializeField] private float stepStartLean = 0.03046f;
    [Tooltip("Starting off: how far he leans into it, degrees (negative = forward)")]
    [SerializeField] private float startLean = -9.198f;
    [SerializeField] private float maxStepTime = 0.9f;
    [Tooltip("With the assist off: fastest his fully physical gait is tuned for, m/s. Sprinting is capped to it")]
    [SerializeField] private float maxGaitSpeedMs = 1.4f;

    [Header("Standing balance")]
    [SerializeField] private float standOver = 0.07f;
    [SerializeField] private float standBaseLean = -1f;
    [SerializeField] private float ankleBalance = 60f;
    [SerializeField] private float ankleBalanceDamping = 10f;
    [SerializeField] private float ankleMax = 12f;
    [SerializeField] private float hipBalance = 40f;
    [SerializeField] private float hipBalanceDamping = 15f;
    [SerializeField] private float standKnee = -10f;
    [Tooltip("He steps to catch himself when his weight is heading closer than this (units) to the edge of his feet, or past it")]
    [SerializeField] private float stepWhenOff = -0.026f;
    [Tooltip("...or moving faster than this (m/s) without meaning to")]
    [SerializeField] private float stepPushedSpeed = 0.2645f;

    [Header("Jumping (crouch, then his legs drive him up)")]
    [SerializeField] private JumpMoves jumping = new JumpMoves();

    [System.Serializable]
    public class JumpMoves
    {
        [Tooltip("Leg drive for the jump height of an untrained adult (Jump Height M sets the height he aims for)")]
        public float power = 1.873f;
        [Tooltip("Fastest his legs can straighten, degrees a second (real knees: about 1000-1500)")]
        public float legSpeed = 1346f;
        public float quickness = 5.964f;
        public float crouchTime = 0.0803f; public float crouchHip = 91.72f; public float crouchKnee = -105.7f; public float crouchChest = 4.88f;
        public float pushTime = 0.08351f; public float pushAnkle = -40.58f;
        [Header("In the air (rising, falling)")]
        public float airHipRising = 35.57f; public float airHipFalling = 9.366f; public float airKneeRising = -5.149f; public float airKneeFalling = -30.18f;
    }

    [Header("Getting up (with his own arms and legs)")]
    [Tooltip("Gives up on an attempt after this long, lies there a moment and tries again")]
    [SerializeField] private GetUpMoves getUp = new GetUpMoves();

    // Every muscle target of the get-up, stage by stage (degrees: + = forward for a limb, + = leaning back for the chest).
    // Found by optimisation in a physics test bench with the same body, the same engine (Box2D) and the same code
    [System.Serializable]
    public class GetUpMoves
    {
        [Range(0.5f, 2.5f)] public float strength = 1.786f;
        public float timeout = 2.187f;
        [Header("On his back: sit up, hands planted behind")]
        public float sitArm = -26.39f; public float sitElbow = 54.05f; public float sitHip = 53.45f; public float sitKnee = -1.043f;
        public float sitChest = -12.56f; public float sitDone = 57.41f;
        [Header("Face down: push up on his arms, knees drawn under")]
        public float pushArm = 109.9f; public float pushElbow = 87.54f; public float pushHip = 88.4f; public float pushKnee = -139.2f;
        public float pushWaist = 35.61f; public float pushDone = -78.76f; public float pushTime = 0.6102f;
        [Header("Feet drawn in under him")]
        public float tuckHip = 107.6f; public float tuckKnee = -63.23f; public float tuckArmBack = -3.952f; public float tuckArmFront = 95.96f;
        public float tuckWaist = 51.66f; public float tuckTime = 0.6771f;
        [Header("Rocking his weight forward onto his feet")]
        public float rockArm = 93.25f; public float rockArmSpeed = 1.497f; public float rockHips = -56.62f; public float rockKnee = -68.46f;
        public float rockWaist = 45.2f; public float rockOver = 0.1485f;
        [Header("Rising, keeping his weight over his feet")]
        public float riseTime = 0.4611f; public float riseChest = -33.23f; public float riseBalance = 58.51f; public float riseAnkleBalance = 0.004603f;
        public float riseAnkle = 0.9455f;
    }

    // ================= Muscle tables =================
    // Strength (max torque) and quickness of each muscle group for a 25.6 kg body (the default stickman); scaled to his size
    private static float BaseStrength(string bone)
    {
        switch (bone)
        {
            case "Pelvis": return 260f;   // the waist
            case "Thigh": return 260f;    // hip
            case "Shin": return 220f;     // knee
            case "Foot": return 110f;     // ankle
            case "Head": return 30f;      // neck
            case "UpperArm": return 80f;  // shoulder (strong enough to push himself up off the ground)
            case "LowerArm": return 50f;  // elbow
            case "Hand": return 10f;      // wrist
            default: return 20f;
        }
    }
    private static float BaseGain(string bone)
    {
        switch (bone)
        {
            case "Pelvis": return 14f;
            case "Thigh": return 16f;
            case "Shin": return 16f;
            case "Foot": return 14f;
            case "Head": return 10f;
            case "Hand": return 8f;
            default: return 9f;
        }
    }
    private const float MaxJointSpeed = 720f;

    // ================= State =================
    private enum Gait { Start, Lift, Reach }
    private float gaitSpeed, cycleSpeed, landedAgo = 9f;
    private float thighLen = 0.5f, shinLen = 0.5f, soleDrop = 0.1f, animPhase, animSquash, animVx;
    private readonly float[] pose = new float[32], poseSmooth = new float[32];
    private bool poseReady;
    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[8];
    private float reflexFade, limpScale = 0.3f;
    private bool wentLimp;
    private float bodyMass = 25.6f, restPelvisHeight = 0.8f, restTorsoHeight = 1.2f, getUpTor0, getUpGround;
    private float Help => assist * power;
    private float bodyScale = 1f;                 // his size and weight compared with the default stickman (for muscle strength)
    private float restComHeight = 1f;             // centre of mass above his feet, standing straight
    private Vector2 com, comVel;
    private float power = 1f;                     // all muscles, right now (0 = limp)
    private bool footFront, footBack, wasAirborne;
    private float airTime, maxFallSpeed;
    private Gait gait = Gait.Start;
    private string swingSide = "_Front";
    private float gaitT, vCmd, standStill;
    private int recoverySteps;
    private float jumpDrive;
    private float jumpT = -1f, landT = -1f, kickT = -1f, stumbleT = -1f;
    private string kickSide;
    private bool motionReady;
    private int getUpStage;                       // 0 sit up / push up, 1 tuck, 2 rock, 3 rise
    private float getUpT, getUpTries, noFootingT;
    private bool getUpFromBack;
    private ContactFilter2D worldFilter;

    private float F => facingRight ? 1f : -1f;   // facing: +1 right, -1 left

    // ----- What the camera follows: his body, smoothed over a few frames -----
    private Vector2 camPos, camVelocity, camVelSmooth;
    private bool camReady;
    private float groundedT;
    // ----- Diagnostics: press F8 while playing to record 4 seconds of what every joint is doing (a file to send) -----
    private System.Text.StringBuilder rec;
    private float recLeft;
    private bool recDone;
    private string recSaved;
    [Header("Diagnostics")]
    [Tooltip("Records 4 seconds of every joint (from 3 seconds after you press Play) to a file, for tracking down motion bugs. F8 records any time")]
    [SerializeField] private bool recordJointsToFile = false;
    private bool recordJoints => recordJointsToFile;
    private void Record()
    {
        if (rec == null) return;
        recLeft -= Time.fixedDeltaTime;
        rec.Append(Time.time.ToString("0.000")).Append(',').Append(state).Append(',').Append(gait).Append(',')
           .Append(comVel.x.ToString("0.00")).Append(',').Append(comVel.y.ToString("0.00")).Append(',').Append(footFront ? 1 : 0).Append(footBack ? 1 : 0);
        foreach (Part p in parts)
        {
            if (p.hinge == null) continue;
            int i = parts.IndexOf(p);
            rec.Append(',').Append(Rel(p).ToString("0.0")).Append(',').Append(i < poseSmooth.Length ? poseSmooth[i].ToString("0.0") : "0")
               .Append(',').Append(p.hinge.motor.motorSpeed.ToString("0")).Append(',').Append(p.hinge.jointSpeed.ToString("0"))
               .Append(',').Append(p.motorSign.ToString("0")).Append(p.signLocked ? "L" : "?").Append(',').Append(p.rb.IsTouching(groundFilter) ? 1 : 0);
        }
        rec.Append('\n');
        if (recLeft <= 0f)
        {
            string path = System.IO.Path.Combine(Application.persistentDataPath, "stickman_joints.csv");
            rec.Append("# body:");
            foreach (Part p in parts) rec.Append($" {p.key} mass {p.rb.mass:0.00} inertia {p.rb.inertia:0.0000};");
            rec.Append($" fixedDeltaTime {Time.fixedDeltaTime:0.0000}\n");
            System.IO.File.WriteAllText(path, rec.ToString());
            Debug.Log("[Stickman] Joint recording saved: " + path, this);
            recSaved = path;
            rec = null;
        }
    }

    private const string MotionVersion = "motion build 23";
    private void DiagnosticsGUI()
    {
        if (playerControlled) GUI.Label(new Rect(320, 30, 300, 22), MotionVersion);   // which version of this file Unity is actually running
        if (!playerControlled || !recordJoints) return;
        string msg = rec != null ? "Recording joints... keep doing what looks jittery" : recSaved != null ? "Joint recording saved to:  " + recSaved : null;
        if (msg != null) GUI.Label(new Rect(320, 10, 900, 22), msg);
    }

    private void LateUpdate()
    {
        using var perf = PerfLog.Time(this, "LateUpdate");
        bool autoRec = recordJoints && !recDone && Time.timeSinceLevelLoad > 3f;
        if (playerControlled && rec == null && motionReady && (autoRec || (Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame)))
        {
            rec = new System.Text.StringBuilder("time,state,gait,vx,vy,feet");
            foreach (Part p in parts) if (p.hinge != null) rec.Append($",{p.key} angle,{p.key} target,{p.key} motor,{p.key} jointSpeed,{p.key} sign,{p.key} ground");
            rec.Append('\n');
            recLeft = 4f;
            recDone = true;
            Debug.Log("[Stickman] Recording joints for 4 seconds...", this);
        }
        if (!motionReady || parts.Count == 0) return;
        Vector2 at = parts[torso].rb.transform.position;       // interpolated, so it's smooth between physics steps
        if (!camReady || (at - camPos).sqrMagnitude > 4f * UPM * UPM) { camPos = at; camVelocity = Vector2.zero; camReady = true; }   // spawned or teleported
        camPos = Vector2.SmoothDamp(camPos, at, ref camVelocity, 0.06f);
        camVelSmooth = Vector2.Lerp(camVelSmooth, comVel, 1f - Mathf.Exp(-Time.deltaTime * 8f));
    }

    // "Thigh" + "_Front" without making a new string every physics step (that garbage is what made it stutter)
    private static readonly Dictionary<string, Dictionary<string, string>> keyCache = new Dictionary<string, Dictionary<string, string>>();
    private static string Key(string bone, string side)
    {
        if (!keyCache.TryGetValue(bone, out var bySide)) keyCache[bone] = bySide = new Dictionary<string, string>();
        if (!bySide.TryGetValue(side, out string k)) bySide[side] = k = bone + side;
        return k;
    }

    // ================= Setup =================
    private void MotionSetup()
    {
        // Real gravity for everything (the world is in units: see WorldCoordinates)
        float gs = GravityU / Mathf.Max(0.01f, Mathf.Abs(Physics2D.gravity.y));
        float mass = 0f;
        foreach (Part p in parts)
        {
            p.rb.gravityScale = gs;
            p.rb.bodyType = RigidbodyType2D.Dynamic;
            p.rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            p.rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;   // (switching it on and off per part made contacts glitch)
            p.rb.angularDamping = 0.05f;
            p.rb.linearDamping = 0.05f;
            if (p.hinge != null) { p.hinge.useMotor = true; p.motorSign = -1f; }
            mass += p.mass;
        }
        if (builder != null) builder.Driven = true;            // the builder's own joint springs and friction step aside

        // Size: muscle strength scales with weight and leg length (bigger, heavier bodies need stronger muscles)
        float leg = Vector2.Distance(Hip("_Front"), Ankle("_Front"));      // hip to ankle; the default stickman's is 1 unit
        if (leg < 0.1f) leg = 1f;
        bodyScale = (mass / 25.6f) * Mathf.Clamp(leg, 0.6f, 1.6f);
        limpScale = (mass / 25.6f) * Mathf.Clamp(leg, 0.05f, 2f);           // his real leg length: a small body's joints need far less friction

        ReadBody();
        restComHeight = Mathf.Max(0.3f, com.y - LowestFoot());
        Part pel = Find("Pelvis");
        restPelvisHeight = Mathf.Max(0.3f, (pel != null ? pel.rb.position.y : com.y) - LowestFoot());
        restTorsoHeight = Mathf.Max(0.4f, parts[torso].rb.position.y - LowestFoot());
        Part sh = Find("Shin_Front"), ft = Find("Foot_Front");
        if (sh != null && ft != null)
        {
            Vector2 knee = JointWorld(sh), ank = JointWorld(ft);
            thighLen = Vector2.Distance(Hip("_Front"), knee);
            shinLen = Vector2.Distance(knee, ank);
            soleDrop = Mathf.Max(0f, ank.y - LowestFoot());
        }
        worldFilter = new ContactFilter2D();
        worldFilter.NoFilter();
        worldFilter.useTriggers = false;
        motionReady = true;
        Debug.Log($"[Stickman] Body: {bodyMass:0.0} kg, leg {leg:0.00} units, muscle scale {bodyScale:0.00}, centre of mass {restComHeight:0.00} units up, " +
                  $"gravity {GravityU:0.0} units/s²", this);
    }

    // ================= Reading the body =================
    private void ReadBody()
    {
        float m = 0f; Vector2 c = Vector2.zero, v = Vector2.zero;
        foreach (Part p in parts)
        {
            if (p.severed || p.gibbed) continue;
            m += p.mass;
            c += p.rb.worldCenterOfMass * p.mass;
            v += p.rb.linearVelocity * p.mass;
            p.vel = p.rb.linearVelocity;
            p.angVel = p.rb.angularVelocity;
        }
        if (m <= 0f) return;
        com = c / m;
        comVel = v / m;
        bodyMass = m;
        footFront = FootDown("_Front");
        footBack = FootDown("_Back");
    }

    private bool FootDown(string side)
    {
        Part f = Find(Key("Foot", side));
        if (f != null && !f.severed && f.rb.IsTouching(groundFilter)) return true;
        Part s = Find(Key("Shin", side));
        return s != null && !s.severed && f == null && s.rb.IsTouching(groundFilter);
    }

    private float LowestFoot()
    {
        float low = float.MaxValue;
        foreach (string side in Sides)
        {
            Part f = Find(Key("Foot", side));
            if (f != null && !f.severed && f.col != null) low = Mathf.Min(low, f.col.bounds.min.y);
        }
        return low == float.MaxValue ? parts[torso].rb.position.y - 1f : low;
    }

    // World angle of a part in facing space (+ = swung forward for a hanging limb, leaning BACK for the chest)
    private float Ang(Part p) => Mathf.DeltaAngle(0f, p.rb.rotation) * F;
    private float Ang(string key) { Part p = Find(key); return p == null ? 0f : Ang(p); }
    private float Rel(Part p) => p.parent < 0 ? 0f : Mathf.DeltaAngle(parts[p.parent].rb.rotation, p.rb.rotation) * F;
    private Vector2 Ankle(string side)
    {
        Part f = Find(Key("Foot", side));
        if (f == null || f.severed) { Part s = Find(Key("Shin", side)); return s != null ? s.rb.position : com; }
        return JointWorld(f);
    }
    // The ground his feet cover, left to right (x = heel or toe furthest left, y = furthest right)
    private Vector2 Support()
    {
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (string side in Sides)
        {
            Part f = Find(Key("Foot", side));
            if (f == null || f.severed || f.col == null) { Part s = Find(Key("Shin", side)); if (s == null || s.severed || s.col == null) continue; f = s; }
            lo = Mathf.Min(lo, f.col.bounds.min.x); hi = Mathf.Max(hi, f.col.bounds.max.x);
        }
        return lo == float.MaxValue ? new Vector2(com.x - 0.1f, com.x + 0.1f) : new Vector2(lo, hi);
    }
    private Vector2 Hip(string side) { Part t = Find(Key("Thigh", side)); return t != null ? JointWorld(t) : com; }

    // ================= Muscles =================
    // How strong this one muscle is right now (0 = it can't pull at all)
    private float PartStrength(Part p)
    {
        if (p.severed || p.hinge == null) return 0f;
        if (p.tendonCut) return 0f;
        float k = 1f - muscleWoundEffect * p.wound;
        if (p.broken) k *= 0.05f;
        // A broken bone above or below the joint can't take load either
        if (p.parent >= 0 && parts[p.parent].broken && parts[p.parent].limb) k *= 0.3f;
        return Mathf.Max(0f, k);
    }

    // One muscle: turns this joint toward a target angle (degrees, facing space, + = forward for limbs)
    private void Servo(Part p, float target, float strength = 1f, float gain = 1f, float maxSpeed = MaxJointSpeed, float follow = 0f)
    {
        if (p == null || p.hinge == null || p.severed || p.gibbed) return;
        string b = p.bone;
        target = Mathf.Clamp(target, p.lo + 1f, p.hi - 1f);
        float err = Mathf.DeltaAngle(Rel(p), target);
        float speed = Mathf.Clamp(BaseGain(b) * muscleTightness * gain * err, -maxSpeed, maxSpeed);   // facing space
        // Never ask for more than reaches the target this step: a motor told to overshoot flips back next step, and that
        // back-and-forth every step is the buzzing "tased" look. This keeps every joint settling smoothly onto its target
        float reach = Mathf.Abs(err) / Mathf.Max(0.001f, Time.fixedDeltaTime);
        speed = Mathf.Clamp(speed, -reach, reach);
        // Plus how fast the target itself is moving: a swinging arm or leg keeps up with the animation instead of lagging far
        // behind it (and it adds no overshoot: it's the animation's own speed, not a correction)
        speed = Mathf.Clamp(speed + follow, -Mathf.Max(maxSpeed, 1400f), Mathf.Max(maxSpeed, 1400f));
        limpApplied = false;
        JointMotor2D m = p.hinge.motor;
        m.motorSpeed = speed * F * p.motorSign;
        float torque = BaseStrength(b) * bodyScale * muscleStrength * strength * power * PartStrength(p);
        // Human limits: an arm can't hold up his whole body or launch him off a wall, a neck can't lift him.
        // Capped as a share of what it takes to hold up his own weight (his weight x the height of his centre of mass)
        float limit = LimbLimit(b);
        if (limit > 0f) torque = Mathf.Min(torque, limit * bodyMass * GravityU * restComHeight * Mathf.Max(0.3f, power));
        m.maxMotorTorque = torque;
        p.hinge.motor = m;
        if (!p.hinge.useMotor) p.hinge.useMotor = true;
    }
    private void Servo(string key, float target, float strength = 1f, float gain = 1f, float maxSpeed = MaxJointSpeed) => Servo(Find(key), target, strength, gain, maxSpeed);

    // Turn this part to a world angle (moving it, its parent stays)
    private void ServoWorld(string key, float world, float strength = 1f, float gain = 1f)
    {
        Part p = Find(key);
        if (p == null || p.parent < 0) return;
        Servo(p, Mathf.DeltaAngle(Ang(parts[p.parent]), world), strength, gain);
    }

    // This part is planted (a foot on the ground, the stance leg): turn its PARENT to a world angle through this joint
    private void ServoParentWorld(string key, float parentWorld, float strength = 1f, float gain = 1f)
    {
        Part p = Find(key);
        if (p == null) return;
        Servo(p, Mathf.DeltaAngle(parentWorld, Ang(p)), strength, gain);
    }

    [Header("Human limits")]
    [Tooltip("Strongest an arm muscle can pull, as a share of what it takes to hold up his whole body. 0.2 = can't hold himself up or push off walls with one arm")]
    [SerializeField, Range(0.05f, 1f)] private float armLimit = 0.2f;
    [Tooltip("Same for the neck")]
    [SerializeField, Range(0.02f, 0.5f)] private float neckLimit = 0.06f;
    private float LimbLimit(string bone)
    {
        switch (bone)
        {
            case "UpperArm": return armLimit;
            case "LowerArm": return armLimit * 0.7f;
            case "Hand": return armLimit * 0.3f;
            case "Head": return neckLimit;
            default: return 0f;                      // legs and waist: as strong as the animation needs
        }
    }

    // No muscles: limp, just a little stiffness in the joints
    private bool limpApplied;
    private void Limp()
    {
        if (limpApplied) return;                     // set once: rewriting a motor every step keeps the body awake (a corpse would never sleep)
        limpApplied = true;
        foreach (Part p in parts)
        {
            if (p.hinge == null) continue;
            JointMotor2D m = p.hinge.motor;
            m.motorSpeed = 0f;
            m.maxMotorTorque = limpFriction * BaseStrength(p.bone) * limpScale;   // sized to his real body (loose, not stiff)
            p.hinge.motor = m;
            if (!p.hinge.useMotor) p.hinge.useMotor = true;
        }
    }

    // Continuous collision only for parts moving fast enough to pass through something in one step: far cheaper than all of them, always
    private int fastCheck;
    private void FastPartsCheck()
    {
        if (++fastCheck < 6) return;
        fastCheck = 0;
        float fast = 0.12f / Mathf.Max(0.001f, Time.fixedDeltaTime);        // moves more than about 12 cm a step
        foreach (Part p in parts)
        {
            if (p.gibbed || rotDone) continue;
            var want = p.rb.linearVelocity.sqrMagnitude > fast * fast ? CollisionDetectionMode2D.Continuous : CollisionDetectionMode2D.Discrete;
            if (p.rb.collisionDetectionMode != want) p.rb.collisionDetectionMode = want;
        }
    }

    // Unity's joints can count angles either way round: learn which, from how each joint actually moves
    private void CalibrateMotors()
    {
        foreach (Part p in parts)
        {
            if (p.hinge == null || p.parent < 0) continue;
            if (p.signLocked) continue;
            // Compared by ANGLES, not speeds: the joint's own angle and the real angle between the two parts always move together
            // (one way or the other), exactly. Speeds disagree for a step at contacts and limits, and a wrong guess drove a joint backwards
            float rel = Mathf.DeltaAngle(parts[p.parent].rb.rotation, p.rb.rotation), ja = p.hinge.jointAngle;
            if (!p.signSeen) { p.lastRel = rel; p.lastJA = ja; p.signSeen = true; continue; }
            float dRel = Mathf.DeltaAngle(p.lastRel, rel), dJA = Mathf.DeltaAngle(p.lastJA, ja);
            if (Mathf.Abs(dRel) < 2f || Mathf.Abs(dJA) < 2f) continue;
            p.lastRel = rel; p.lastJA = ja;
            p.signVotes += Mathf.Sign(dJA / dRel);
            if (Mathf.Abs(p.signVotes) >= 5f) { p.motorSign = Mathf.Sign(p.signVotes); p.signLocked = true; }
        }
    }

    // All the muscles together, right now: hurt, bleeding, exhausted, starving, half conscious = weaker
    private float MusclePower()
    {
        if (IsDead || IsPuppet) return 0f;
        float k = Mathf.Lerp(0.55f, 1f, Hurt(everythingElseNearDeath)) * Mathf.Lerp(0.5f, 1f, BloodFactor) * Mathf.Lerp(0.75f, 1f, Tired)
                  * (1f - 0.3f * Hunger);
        return k;
    }

    // ================= Every physics step =================
    private void MotionStep(float dt)
    {
        if (!motionReady || IsPuppet) return;
        if (!IsDead && !limpApplied) CalibrateMotors();
        ReadBody();
        Record();
        power = MusclePower();
        switch (state)
        {
            case State.Normal: OnFeet(dt); if (state == State.Normal && !(animated && Help > 0.05f)) AssistOnFeet(dt); break;
            case State.Ragdoll: Down(dt); break;
            case State.GettingUp: GetUpStep(dt); break;
        }
    }

    // ================= The hidden forces (Balance assist) =================
    // Turn a part toward a world angle (facing space) with an outside torque, scaled by how much help he gets
    private void HoldUpright(Part p, float target, float k)
    {
        if (p == null || p.severed || p.gibbed || k <= 0f) return;
        float errDeg = Mathf.DeltaAngle(Ang(p), target);
        k *= 1f - Mathf.InverseLerp(uprightGivesUp * 0.55f, uprightGivesUp, Mathf.Abs(errDeg));   // tipped too far: the help lets go and he falls
        if (k <= 0f) return;
        if (p != parts[torso])
        {
            // Hips: just calmed a little (his waist muscle and legs hold them; the chest is what's held upright)
            p.rb.angularVelocity *= 1f - Mathf.Clamp(0.075f * k, 0f, 0.3f);
            return;
        }
        // His whole upper body (chest, head, arms) is turned about his hips as one piece, by pushing every part the way a rigid
        // body turning would move: each part gets a push in proportion to its own weight. A twist on the chest alone (the old way)
        // had to be huge on a light part, and overshot every step: first as a 50-times-a-second shake, and when softened,
        // as a big sway. Spread over the whole upper body by weight, it's both firm and steady
        float kp = uprightHold * 80f, kd = Mathf.Sqrt(kp) * 1.4f;                          // a calm, critically damped hold
        float w = p.rb.angularVelocity * Mathf.Deg2Rad * F;                                    // rad/s, facing space
        float cap = 22f * uprightHold;
        float alpha = Mathf.Clamp((kp * errDeg * Mathf.Deg2Rad - kd * w) * k, -cap * k, cap * k) * F;   // rad/s², world
        Vector2 pivot = Hip("_Front");
        Part th = Find("Thigh_Front");
        if (th == null || th.severed) { Part pl = Find("Pelvis"); pivot = pl != null ? pl.rb.position : p.rb.position; }
        foreach (Part q in parts)
        {
            if (q.severed || q.gibbed) continue;
            if (q.bone == "Thigh" || q.bone == "Shin" || q.bone == "Foot" || q.bone == "Pelvis") continue;
            Vector2 r = q.rb.worldCenterOfMass - pivot;
            q.rb.AddForce(new Vector2(-alpha * r.y, alpha * r.x) * q.rb.mass);
            q.rb.AddTorque(alpha * q.rb.inertia);
        }
    }

    // Holds his hips up toward standing height while his feet are on the ground
    private void HoldUp(float k)
    {
        Part pel = Find("Pelvis");
        if (pel == null || pel.severed || k <= 0f) return;
        float h = pel.rb.position.y - LowestFoot();
        float sag = (restPelvisHeight - h) / restPelvisHeight;
        if (sag <= -0.02f || comVel.y > 0.3f * UPM) return;      // never pushes him upward, only stops him sinking
        float up = Mathf.Clamp(supportStrength * sag * 1.5f, 0f, maxSupport) * bodyMass * GravityU - 2f * bodyMass * Mathf.Min(0f, comVel.y);
        pel.rb.AddForce(Vector2.up * up * k);
    }

    // Pushes him along toward the speed he wants (or brakes him)
    private void Drive(float wantMs, float k)
    {
        Part pel = Find("Pelvis");
        if (pel == null || pel.severed || k <= 0f) return;
        float dv = wantMs * F * UPM - comVel.x;
        float ax = Mathf.Clamp(driveStrength * dv, -maxDrive * GravityU, maxDrive * GravityU);
        pel.rb.AddForce(Vector2.right * ax * bodyMass * k);
    }

    private void AssistOnFeet(float dt)
    {
        float k = Help;
        if (k <= 0.001f) return;
        bool onGround = footFront || footBack;
        bool airborne = !onGround && airTime > 0.08f;
        float lean = rollT >= 0f ? 0f : walkTorso + leanPerSpeed * vCmd + TrunkLean();
        if (rollT >= 0f) return;                                        // a roll is his own
        if (airborne) { HoldUpright(parts[torso], 0f, k * 0.35f); Drive(vCmd, k * airDrive); return; }
        // Standing still his ankles and hips balance him by themselves (a torque here would only shove him off his feet);
        // once he's stepping or walking the chest is held up
        if (gait != Gait.Start)
        {
            HoldUpright(parts[torso], lean, k);
            HoldUpright(Find("Pelvis"), lean * 0.5f, k * 0.5f);
        }
        if (jumpT < 0f || jumpT < jumping.crouchTime) HoldUp(k * (jumpT >= 0f ? 0.3f : 1f));
        if (jumpT < 0f) Drive(vCmd, k);
    }

    // ----- On his feet: standing, walking, in the air -----
    private void OnFeet(float dt)
    {
        if (IsDead || knockout > 0f) { GoRagdoll(Vector2.zero, 0f, parts[torso].rb.position); return; }
        if (!CanStand) { GoRagdoll(Vector2.zero, 0.6f, parts[torso].rb.position); return; }

        // On the ground: a foot touching it, OR his feet just above it. While walking his feet skim the ground and touch it only
        // now and then; going by touch alone, he counted as "in the air" between touches, and his arms and legs snapped into
        // the jump pose and back every few steps: the jitter while walking
        bool onGround = footFront || footBack || FeetNearGround();
        airTime = onGround ? 0f : airTime + dt;
        bool air = airTime > 0.12f && jumpT < 0f;
        // Grounded for the camera and the rest of the game: a foot touched down in the last moment (contacts flicker
        // every step while walking, and a flickering "grounded" made the camera lurch up and down)
        groundedT = onGround ? 0f : groundedT + dt;
        grounded = groundedT < 0.15f && jumpT < 0f && airTime < 0.15f;

        // Lost it: leaning too far, or his body has sunk too low to hold
        float tilt = Ang(parts[torso]);
        float height = com.y - LowestFoot();
        if (rollT < 0f && (Mathf.Abs(tilt) > fallAngle || (onGround && height < restComHeight * 0.45f)))
        {
            GoRagdoll(Vector2.zero, 1f, com);
            return;
        }

        // Landing
        if (air) { maxFallSpeed = Mathf.Max(maxFallSpeed, -comVel.y); wasAirborne = true; }
        if (onGround && wasAirborne)
        {
            wasAirborne = false;
            landT = 0f;
            landedAgo = 0f;
            Land(maxFallSpeed);
            maxFallSpeed = 0f;
            if (state != State.Normal) return;
        }
        lastFallSpeed = -comVel.y;

        // Turning round: only when he's nearly stopped (people can't turn round mid-stride)
        float input = lockTimer > 0f ? 0f : moveInput;
        lockTimer -= dt;
        if (input != 0f && Mathf.Sign(input) != F && Mathf.Abs(comVel.x) < (animated ? 2f : 0.6f) * UPM && onGround && rollT < 0f)
            Flip(input > 0f);

        // Speed he wants (m/s, forward), from input, legs, injuries, breath...
        float support = LegsSupport;
        bool canSprint = sprintHeld && Health > maxHealth * noSprintBelow && !Winded && support >= 1f && ShockClass < 3 && windT <= 0f;
        float legs = LegFactor() * LegSpeed(support) * Tired * BloodFactor * (1f - 0.25f * Hunger) * (windT > 0f ? 0.3f : 1f) * Hurt(speedNearDeath);
        float want = Mathf.Sign(input) == F ? Mathf.Abs(input) * (canSprint ? SprintU : WalkU) / UPM * legs : 0f;
        if (assist <= 0f) want = Mathf.Min(want, maxGaitSpeedMs);       // without the assist his gait is only tuned this fast

        // Breath: running costs it by effort
        float speedMs = Mathf.Abs(comVel.x) / UPM;
        float effort = Mathf.InverseLerp(WalkU / UPM * 1.3f, SprintU / UPM, speedMs);
        if (effort > 0f) { Spend(breathMax / Mathf.Max(1f, sprintSeconds) * effort * effort * dt); if (speedMs > SprintU / UPM * 0.8f) Train(Skills.Id.Sprinting, dt); }

        // Jump, tic tac
        jumpBuffer -= dt;
        if (jumpBuffer > 0f && jumpT < 0f && onGround && rollT < 0f && windT <= 0f && support > 0.1f) { jumpBuffer = 0f; jumpT = 0f; }
        else if (jumpBuffer > 0f && air && kickT < 0f && !wallJumpUsed) TryTicTac();
        if (onGround) wallJumpUsed = false;


        if (animated && Help > 0.05f && kickT < 0f)
        {
            float tv = input * (canSprint ? SprintU : WalkU) * legs;                // units/s, world x
            AnimatedStep(dt, tv, canSprint, onGround, air);
            Footsteps(dt, Mathf.Abs(comVel.x));
            return;
        }
        if (jumpT >= 0f) { JumpStep(dt); return; }
        if (kickT >= 0f) { KickStep(dt); return; }
        if (rollT >= 0f) { RollStep(dt); return; }
        if (air) { AirStep(dt); return; }
        WalkStep(dt, want);
        Footsteps(dt, Mathf.Abs(comVel.x));
    }

    // ================= Animated movement =================
    // The gait from before (idle, walk, jog, run, sprint, a swinging-leg cycle), now played on the real ragdoll:
    // every joint's muscle pulls toward the animation's angle, and hidden forces hold his chest upright, keep him at
    // standing height over the ground and move him along. Nothing is kinematic: a hit, a wall or a falling chunk shoves
    // the actual body, and if he's tipped too far the forces let go and he falls.
    private struct AnimGait
    {
        public float stride, split, thighA, thighBase, kneeBase, kneeLift, kneeShift, armA, armBase, elbow, elbowA, lean, flight, toe;
        public AnimGait(float stride, float split, float thighA, float thighBase, float kneeBase, float kneeLift, float kneeShift,
                        float armA, float armBase, float elbow, float elbowA, float lean, float flight, float toe)
        {
            this.stride = stride; this.split = split; this.thighA = thighA; this.thighBase = thighBase; this.kneeBase = kneeBase;
            this.kneeLift = kneeLift; this.kneeShift = kneeShift; this.armA = armA; this.armBase = armBase; this.elbow = elbow;
            this.elbowA = elbowA; this.lean = lean; this.flight = flight; this.toe = toe;
        }
        public static AnimGait Lerp(AnimGait a, AnimGait b, float t) => new AnimGait(
            Mathf.Lerp(a.stride, b.stride, t), Mathf.Lerp(a.split, b.split, t), Mathf.Lerp(a.thighA, b.thighA, t), Mathf.Lerp(a.thighBase, b.thighBase, t),
            Mathf.Lerp(a.kneeBase, b.kneeBase, t), Mathf.Lerp(a.kneeLift, b.kneeLift, t), Mathf.Lerp(a.kneeShift, b.kneeShift, t),
            Mathf.Lerp(a.armA, b.armA, t), Mathf.Lerp(a.armBase, b.armBase, t), Mathf.Lerp(a.elbow, b.elbow, t), Mathf.Lerp(a.elbowA, b.elbowA, t),
            Mathf.Lerp(a.lean, b.lean, t), Mathf.Lerp(a.flight, b.flight, t), Mathf.Lerp(a.toe, b.toe, t));
    }
    //                                         stride split thighA base kneeB kneeLift shift armA armBase elbow elbowA lean flight toe
    private static readonly AnimGait AIdle   = new AnimGait(1.6f, 6f,  0f,  0f,  4f,   0f, 0f,   0f,  6f, 12f,  0f,   0f, 0f,    0f);
    private static readonly AnimGait AWalk   = new AnimGait(1.7f, 0f, 24f,  3f,  4f,  32f, 0.3f, 14f, 4f, 14f,  8f,  -3f, 0f,    6f);
    private static readonly AnimGait AJog    = new AnimGait(2.0f, 0f, 32f, 10f, 10f,  75f, 0.5f, 30f, 15f, 85f, 10f, -11f, 0.06f, 15f);
    private static readonly AnimGait ARun    = new AnimGait(2.6f, 0f, 42f, 14f, 10f, 100f, 0.6f, 45f, 15f, 90f, 10f, -19f, 0.08f, 20f);
    private static readonly AnimGait ASprint = new AnimGait(3.2f, 0f, 52f, 20f, 12f, 125f, 0.7f, 62f, 15f, 95f,  0f, -32f, 0.1f,  25f);

    private AnimGait SampleAnimGait(float speed)
    {
        float walk = Mathf.Max(0.01f, WalkU), sprint = Mathf.Max(walk + 0.5f, SprintU);
        if (speed <= walk) return AnimGait.Lerp(AIdle, AWalk, speed / walk);
        float jog = Mathf.Lerp(walk, sprint, 0.42f), run = Mathf.Lerp(walk, sprint, 0.68f);
        if (speed <= jog) return AnimGait.Lerp(AWalk, AJog, Mathf.InverseLerp(walk, jog, speed));
        if (speed <= run) return AnimGait.Lerp(AJog, ARun, Mathf.InverseLerp(jog, run, speed));
        return AnimGait.Lerp(ARun, ASprint, Mathf.InverseLerp(run, sprint, speed));
    }

    private void SetPose(string key, float a) { if (keyIndex.TryGetValue(key, out int i) && i < pose.Length) pose[i] = a; }
    private float GetPose(string key) => keyIndex.TryGetValue(key, out int i) && i < pose.Length ? pose[i] : 0f;
    // How far his sole is below his hip with these leg angles (world thigh angle, knee bend)
    private float LegDrop(float thighWorld, float knee) =>
        thighLen * Mathf.Cos(thighWorld * Mathf.Deg2Rad) + shinLen * Mathf.Cos((thighWorld + knee) * Mathf.Deg2Rad) + soleDrop;

    private bool GroundUnder(Vector2 from, float reach, out float groundY)
    {
        groundY = 0f;
        CollisionBubbles.Ray(from, Vector2.down, reach);
        int n = Physics2D.Raycast(from, Vector2.down, worldFilter, groundHits, reach);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
            if (IsWorld(groundHits[i].collider) && groundHits[i].distance < best) { best = groundHits[i].distance; groundY = groundHits[i].point.y; }
        return best < float.MaxValue;
    }

    // The ground he's standing on: the highest ground under either foot (looking straight down from his chest, at a ledge
    // he saw the floor below and the hidden force let him drop off it). Falls back to under his chest with no feet
    private bool GroundUnderFeet(out float groundY)
    {
        groundY = float.MinValue;
        bool any = false;
        foreach (string side in Sides)
        {
            Part f = Find(Key("Foot", side));
            if (f == null || f.severed) continue;
            Vector2 from = Ankle(side) + Vector2.up * 0.25f;
            if (GroundUnder(from, 0.25f + soleDrop + 0.45f, out float gy)) { groundY = Mathf.Max(groundY, gy); any = true; }
        }
        if (!any) any = GroundUnder(parts[torso].rb.position, restTorsoHeight * 1.6f, out groundY);
        return any;
    }

    private static bool IsArm(Part p) => p.bone == "UpperArm" || p.bone == "LowerArm" || p.bone == "Hand";
    private static bool IsLeg(Part p) => p.bone == "Thigh" || p.bone == "Shin" || p.bone == "Foot";
    // This arm part, or anything further down the same arm, is touching the world (a wall, the ground)
    private bool ArmTouching(Part p)
    {
        string side = p.key.EndsWith("_Front") ? "_Front" : "_Back";
        int start = p.bone == "UpperArm" ? 0 : p.bone == "LowerArm" ? 1 : 2;
        for (int j = start; j < ArmBones.Length; j++)
        {
            Part q = Find(Key(ArmBones[j], side));
            if (q != null && !q.severed && q.col != null && q.rb.IsTouching(worldFilter) && TouchesWorld(q)) return true;
        }
        return false;
    }
    private readonly ContactPoint2D[] armContacts = new ContactPoint2D[4];
    private bool TouchesWorld(Part q)
    {
        int n = q.rb.GetContacts(armContacts);
        for (int c = 0; c < n; c++) if (IsWorld(armContacts[c].collider)) return true;
        return false;
    }

    // His lowest foot is within a few centimetres of the ground under him
    private bool FeetNearGround()
    {
        if (!GroundUnderFeet(out float gy)) return false;
        return LowestFoot() - gy < Mathf.Max(0.02f, 0.08f * restTorsoHeight);
    }

    private void AnimatedStep(float dt, float targetVx, bool sprinting, bool onGround, bool air)
    {
        float k = Help;
        Part tb = parts[torso];
        float speed = Mathf.Abs(comVel.x);

        // ----- horizontal: speed up, brake, sprint build-up (a hidden push, like the old movement, but on the real body) -----
        float gen = Hurt(everythingElseNearDeath);
        float sprintAccel = Mathf.Lerp(sprintAccelMs.x, sprintAccelMs.y, Sk(Skills.Id.Sprinting)) * UPM;
        bool same = targetVx != 0f && (Mathf.Abs(animVx) < 0.05f || Mathf.Sign(targetVx) == Mathf.Sign(animVx));
        float rate = same && Mathf.Abs(targetVx) > Mathf.Abs(animVx) ? (Mathf.Abs(animVx) >= WalkU - 0.05f ? sprintAccel : acceleration) * gen
                   : same ? 8f * gen : braking * gen;
        if (!onGround) { rate = airControl * Mathf.Lerp(airControlFullHealth, airControlNearDeath, Injury); if (targetVx == 0f) rate = 0f; }
        // Follows what really happens to him only when something big did (a shove, a wall): small wobble in his real speed is ignored
        float follow = onGround ? (Mathf.Abs(comVel.x - animVx) > 1.2f * UPM ? 0.15f : 0f) : 1f;
        animVx = Mathf.MoveTowards(Mathf.Lerp(animVx, comVel.x, follow), targetVx, rate * dt);
        float ax = Mathf.Clamp((animVx - comVel.x) * 12f, -3f * GravityU, 3f * GravityU);
        // Pushes his body, not his feet: shoving the feet along the ground made them catch and slip (stick-slip chatter)
        if (onGround || targetVx != 0f)
            foreach (Part p in parts)
                if (!p.severed && !p.gibbed && (!onGround || (p.bone != "Foot" && p.bone != "Shin"))) p.rb.AddForce(new Vector2(ax * p.rb.mass * k, 0f));

        // ----- the animation pose -----
        // Which gait (walk, jog, run, sprint) comes from the speed he's TRYING to go, eased; the leg cycle from his real speed, eased.
        // His real speed wobbles every step: picking the gait from it flipped him between walking and jogging poses many times
        // a second (arms snapping up and down, knees dipping), which was the jitter
        gaitSpeed = Mathf.Lerp(gaitSpeed, Mathf.Abs(animVx), 1f - Mathf.Exp(-dt * 5f));
        cycleSpeed = Mathf.Lerp(cycleSpeed, speed, 1f - Mathf.Exp(-dt * 6f));
        AnimGait g = SampleAnimGait(gaitSpeed);
        animPhase = Mathf.Repeat(animPhase + cycleSpeed * dt / Mathf.Max(0.5f, g.stride) * Mathf.PI * 2f, Mathf.PI * 2f);
        float idleW = 1f - Mathf.Clamp01(gaitSpeed / WalkU);
        float inj = Injury;
        float dizzy = Mathf.Max(inj, 1f - BloodFactor);
        float wobble = (Mathf.Sin(Time.time * 1.7f) + 0.5f * Mathf.Sin(Time.time * 3.1f)) * wobbleNearDeath * dizzy;
        float breathe = (Inhale - 0.5f) * 2f * Mathf.Lerp(1.5f, 7f, breathDepth) * idleW;
        float tor = g.lean + TrunkLean() + wobble * 0.5f;
        float pB = animPhase + Mathf.PI;
        float pelvis = -g.lean * 0.4f + Mathf.Sin(animPhase * 2f) * 3f * (1f - idleW);
        SetPose("Pelvis", pelvis);
        AnimLeg("_Front", animPhase, g, g.split, tor + pelvis);
        AnimLeg("_Back", pB, g, -g.split, tor + pelvis);
        AnimArm("_Front", pB, g, breathe);
        AnimArm("_Back", animPhase, g, -breathe);
        // Running: a real running stride takes over from the walk cycle as he speeds up (see RunLeg)
        float runW = Smooth(Mathf.InverseLerp(WalkU * 1.15f, WalkU * 1.9f, gaitSpeed));
        if (runW > 0f)
        {
            float sprintW = Mathf.InverseLerp(WalkU * 1.9f, Mathf.Max(WalkU * 2f, SprintU), gaitSpeed);
            float u = animPhase / (Mathf.PI * 2f);
            RunLeg("_Front", u, sprintW, tor + pelvis, runW);
            RunLeg("_Back", Mathf.Repeat(u + 0.5f, 1f), sprintW, tor + pelvis, runW);
            RunArm("_Front", Mathf.Repeat(u + 0.5f, 1f), sprintW, runW);
            RunArm("_Back", u, sprintW, runW);
            // A runner's trunk: leaning into it, rocking a little with each push-off, the hips swinging with the legs
            tor += runW * (Mathf.Lerp(-4f, 0f, sprintW) - 2.5f * Mathf.Cos(u * Mathf.PI * 4f));
            pelvis += runW * 4f * Mathf.Sin(u * Mathf.PI * 4f);
            SetPose("Pelvis", pelvis);
        }
        SetPose("Head", -g.lean * 0.6f + Mathf.Sin(animPhase * 2f) * 2f * (1f - idleW) - 22f * inj);
        const float reach = 0f;
        foreach (string side in Sides)
        {
            bool front = side == "_Front";
            SetPose(Key("UpperArm", side), Mathf.Lerp(GetPose(Key("UpperArm", side)), 4f, inj * 0.75f));
            SetPose(Key("LowerArm", side), Mathf.Lerp(GetPose(Key("LowerArm", side)), 6f, inj * 0.75f));
            if (reach > 0f)
            {
                SetPose(Key("UpperArm", side), Mathf.Lerp(GetPose(Key("UpperArm", side)), (front ? 84f : 68f) + Mathf.Sin(Time.time * 1.1f + (front ? 0f : 2f)) * 6f, reach));
                SetPose(Key("LowerArm", side), Mathf.Lerp(GetPose(Key("LowerArm", side)), 15f, reach));
            }
            if (LegBroken(side)) { SetPose(Key("Thigh", side), Mathf.Lerp(GetPose(Key("Thigh", side)), 8f, 0.6f)); SetPose(Key("Shin", side), -4f); }
            if (ArmBroken(side)) { SetPose(Key("UpperArm", side), 2f); SetPose(Key("LowerArm", side), 3f); }
            Part foot = Find(Key("Foot", side)), hand = Find(Key("Hand", side));
            if (foot != null && foot.tendonCut) SetPose(Key("Foot", side), GetPose(Key("Foot", side)) + 30f);
            SetPose(Key("Hand", side), hand != null && hand.tendonCut ? -55f : 0f);
            if (windT > 0f) { SetPose(Key("UpperArm", side), 30f); SetPose(Key("LowerArm", side), 100f); }
        }

        // Landing: knees give, then spring back
        animSquash = Mathf.MoveTowards(animSquash, 0f, dt * 2f);             // knees come back up gently after a landing
        landedAgo += dt;
        if (landT >= 0f) { animSquash = Mathf.Max(animSquash, maxLandSquash); landT = -1f; }
        if (animSquash > 0f)
        {
            foreach (string side in Sides)
            {
                SetPose(Key("Thigh", side), GetPose(Key("Thigh", side)) + 40f * animSquash);
                SetPose(Key("Shin", side), GetPose(Key("Shin", side)) - 70f * animSquash);
                SetPose(Key("Foot", side), -(tor + pelvis + GetPose(Key("Thigh", side)) + GetPose(Key("Shin", side))));
            }
            tor -= 12f * animSquash;
        }

        // In the air: rising, leaping or falling pose
        bool jumping = jumpT >= 0f;
        if (air || jumping)
        {
            float fallW = Mathf.InverseLerp(3f, -6f, comVel.y);
            float rise = 1f - fallW;
            if (air) maxLandSquash = Mathf.Max(0.25f, Mathf.InverseLerp(1.5f * UPM, 8f * UPM, maxFallSpeed));
            AirPose(rise, ref tor);
        }


        // ----- muscles follow the pose -----
        float st = animationFirmness;
        for (int i = 0; i < parts.Count && i < pose.Length; i++)
        {
            Part p = parts[i];
            if (p.hinge == null || p.severed) continue;
            float limbK = p.bone == "Hand" ? 0.5f : p.bone == "Head" ? 1f : 1.2f;
            // A foot flat on the ground lies there by itself: a stiff ankle pressing it against the ground buzzed
            if (p.bone == "Foot" && p.rb.IsTouching(groundFilter)) limbK = 0.35f;
            // An arm pressing on a wall gives way: arm muscles are far weaker than a wall, so they can't push him off it
            bool armBlocked = IsArm(p) && ArmTouching(p);
            // Landing: the legs give and soak it up instead of springing straight back (stiff legs are what bounced him)
            float give = IsLeg(p) ? Mathf.Lerp(0.15f, 1f, Smooth(landedAgo / 0.45f)) : 1f;
            // Eased toward the animation's angle (switching between walking, jumping and landing poses never snaps a joint)
            if (!poseReady) poseSmooth[i] = Rel(p);
            float before = poseSmooth[i];
            poseSmooth[i] = Mathf.LerpAngle(poseSmooth[i], pose[i], 1f - Mathf.Exp(-dt * 30f));
            float poseSpeed = poseReady ? Mathf.DeltaAngle(before, poseSmooth[i]) / Mathf.Max(0.001f, dt) : 0f;
            if (armBlocked) { poseSmooth[i] = Rel(p); Servo(p, Rel(p), 0.05f); continue; }   // just lets the wall hold it
            Servo(p, poseSmooth[i], st * limbK * give, 0.8f, MaxJointSpeed, poseSpeed * give);   // (a quicker correction than 0.8 rang back and forth step to step)
        }

        poseReady = true;

        // ----- hidden forces: chest upright, held at standing height over the ground -----
        // Held upright only while his feet are under him (or in a jump): hanging by his arms, his body just hangs
        float feetK = jumping || FeetNearGround() ? 1f : air ? 0.3f : 0.1f;
        HoldUpright(tb, tor, k * 1.6f * feetK);
        HoldUpright(Find("Pelvis"), tor + pelvis, k * 0.8f * feetK);

        // Jump: a crouch, then the push up to the real takeoff speed for his jump height
        if (jumping)
        {
            jumpT += dt;
            if (jumpT < 0.08f) animSquash = Mathf.Max(animSquash, 0.5f);
            else
            {
                float heightM = Mathf.Lerp(jumpHeightM.x, jumpHeightM.y, Sk(Skills.Id.Jumping));
                float kk = Hurt(jumpNearDeath) * LegFactor() * LegJump(LegsSupport) * Tired * BloodFactor * (1f - 0.3f * Hunger) * Mathf.Lerp(0.5f, 1f, Spend(jumpCost));
                float dv = JumpVel(Mathf.Max(0.02f, heightM * kk)) - comVel.y;
                if (dv > 0f) foreach (Part p in parts) if (!p.severed && !p.gibbed) p.rb.linearVelocity += new Vector2(0f, dv);
                Train(Skills.Id.Jumping, 1f);
                jumpT = -1f; airTime = 0.2f; wasAirborne = true;
            }
        }
        if (air || jumping) return;

        // Standing height: as high as his legs (in this pose) reach above the ground under him
        float drop = Mathf.Max(LegDrop(tor + pelvis + GetPose("Thigh_Front"), GetPose("Shin_Front")),
                               LegDrop(tor + pelvis + GetPose("Thigh_Back"), GetPose("Shin_Back")));
        float restDrop = thighLen + shinLen + soleDrop;
        float sn = Mathf.Sin(animPhase);
        float bob = g.flight * sn * sn * UPM * 0.5f;
        // Only when his feet are actually on (or just above) the ground: hanging off a ledge by his hands, nothing holds him up
        if (GroundUnderFeet(out float groundY) && LowestFoot() - groundY < 0.12f * restTorsoHeight)
        {
            float ty = groundY + restTorsoHeight - (restDrop - drop) + bob - 0.015f * restTorsoHeight;   // a touch low, so his feet really press the ground
            float fy = legSpring * (ty - tb.rb.position.y) - legCalm * comVel.y + GravityU;
            // Already rising (coming back up after a landing): calmed twice as hard, so the legs stand him up instead of bouncing him
            if (comVel.y > 0f) fy -= legCalm * comVel.y;
            fy = Mathf.Clamp(fy, 0f, 3f * GravityU);
            // Already moving up: the hidden hold only carries his weight, it never pushes him up faster. His legs still stand him
            // up out of a crouch, but nothing can spring him off the ground (that was the bounce after landing)
            if (comVel.y > 0.05f * UPM) fy = Mathf.Min(fy, GravityU * (landedAgo < 0.6f ? 0.9f : 1f));
            foreach (Part p in parts)
                if (!p.severed && !p.gibbed && p.bone != "Foot" && p.bone != "Shin") p.rb.AddForce(new Vector2(0f, fy * p.rb.mass * k));
        }
    }

    // ----- Running stride, from how sprinters actually move (side view, degrees; u = 0 is the foot striking the ground) -----
    //   stance (0 - 0.38): the knee bends to take the landing, then the leg drives back and the ankle pushes off
    //   swing (0.38 - 1): the heel whips up under the backside, the knee drives high and forward, then the shin reaches out to land
    private static readonly float[] JogThigh    = { 22f, 10f, -6f, -16f, 4f, 34f, 46f, 34f };
    private static readonly float[] JogKnee     = { -14f, -38f, -28f, -22f, -78f, -100f, -62f, -22f };
    private static readonly float[] SprintThigh = { 30f, 14f, -6f, -24f, 18f, 62f, 76f, 48f };
    private static readonly float[] SprintKnee  = { -16f, -42f, -26f, -28f, -112f, -138f, -78f, -18f };
    private static float Cyclic(float[] k, float u)
    {
        int n = k.Length;
        float f = Mathf.Repeat(u, 1f) * n;
        int i = Mathf.FloorToInt(f); float t = f - i;
        float p0 = k[(i - 1 + n) % n], p1 = k[i % n], p2 = k[(i + 1) % n], p3 = k[(i + 2) % n];
        // Catmull-Rom: a smooth curve through every key
        return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t + (-p0 + 3f * p1 - 3f * p2 + p3) * t * t * t);
    }

    private void RunLeg(string side, float u, float sprintW, float torsoAngle, float w)
    {
        // The thigh keys are measured from straight down (a runner's legs swing about the vertical, however far he leans)
        float thigh = Mathf.Lerp(Cyclic(JogThigh, u), Cyclic(SprintThigh, u), sprintW) - torsoAngle;
        float knee = Mathf.Lerp(Cyclic(JogKnee, u), Cyclic(SprintKnee, u), sprintW);
        // Ankle: flat on the ground through the stance, toes pushing down hard at push-off, then pulled up for the swing
        float flat = -(torsoAngle + thigh + knee);
        float push = Smooth(Mathf.InverseLerp(0.22f, 0.4f, u)) * (1f - Smooth(Mathf.InverseLerp(0.45f, 0.6f, u)));
        float swing = Smooth(Mathf.InverseLerp(0.45f, 0.6f, u)) * (1f - Smooth(Mathf.InverseLerp(0.85f, 1f, u)));
        float foot = flat - Mathf.Lerp(25f, 38f, sprintW) * push + 12f * swing;
        SetPose(Key("Thigh", side), Mathf.Lerp(GetPose(Key("Thigh", side)), thigh, w));
        SetPose(Key("Shin", side), Mathf.Lerp(GetPose(Key("Shin", side)), knee, w));
        SetPose(Key("Foot", side), Mathf.Lerp(GetPose(Key("Foot", side)), foot, w));
    }

    // Arms pump opposite the legs, elbows bent near 90: closing as the hand drives up in front, opening as it goes back past the hip
    private void RunArm(string side, float u, float sprintW, float w)
    {
        float c = Mathf.Cos(u * Mathf.PI * 2f);                  // +1 = arm forward (when the opposite leg is back)
        float amp = Mathf.Lerp(38f, 62f, sprintW);
        float shoulder = Mathf.Lerp(8f, 12f, sprintW) + amp * c;
        float elbow = Mathf.Lerp(85f, 95f, sprintW) + Mathf.Lerp(12f, 22f, sprintW) * c;
        SetPose(Key("UpperArm", side), Mathf.Lerp(GetPose(Key("UpperArm", side)), shoulder, w));
        SetPose(Key("LowerArm", side), Mathf.Lerp(GetPose(Key("LowerArm", side)), elbow, w));
    }

    private void AnimLeg(string side, float p, AnimGait g, float split, float torsoAngle)
    {
        float thigh = g.thighBase + split + g.thighA * Mathf.Sin(p);
        float swing = Mathf.Max(0f, Mathf.Cos(p + g.kneeShift));
        float knee = -(g.kneeBase + g.kneeLift * Mathf.Pow(swing, 1.5f));
        float foot = -(torsoAngle + thigh + knee) - g.toe * swing;
        SetPose(Key("Thigh", side), thigh);
        SetPose(Key("Shin", side), knee);
        SetPose(Key("Foot", side), foot);
    }

    private void AnimArm(string side, float p, AnimGait g, float breathe)
    {
        float sn = Mathf.Sin(p);
        SetPose(Key("UpperArm", side), g.armBase + g.armA * sn + breathe);
        SetPose(Key("LowerArm", side), g.elbow + g.elbowA * Mathf.Max(0f, sn));
    }

    // The old jump poses: knees up and arms thrown up on the way up, legs reaching down and arms out on the way down
    private void AirPose(float rise, ref float tor)
    {
        float r = Mathf.Clamp01(rise), f = 1f - r;
        SetPose("UpperArm_Front", 150f * r + 70f * f); SetPose("LowerArm_Front", 25f * r + 35f * f);
        SetPose("UpperArm_Back", 45f * r + 115f * f); SetPose("LowerArm_Back", 55f * r + 30f * f);
        SetPose("Thigh_Front", 75f * r + 38f * f); SetPose("Shin_Front", -105f * r - 50f * f); SetPose("Foot_Front", -5f * r + 12f * f);
        SetPose("Thigh_Back", -22f * r + 6f * f); SetPose("Shin_Back", -65f * r - 30f * f); SetPose("Foot_Back", -20f * r);
        SetPose("Head", 10f * r - 6f * f);
        SetPose("Pelvis", 0f);
        tor = -8f * r;
    }

    // ----- Standing still: ankles and hips keep his weight over his feet -----
    private void StandStep(float dt)
    {
        float mid = (Ankle("_Front").x + Ankle("_Back").x) * 0.5f + standOver * F;
        float e = (com.x - mid) * F, v = comVel.x * F;
        float lean = Mathf.Clamp(standBaseLean + ankleBalance * e + ankleBalanceDamping * v, -ankleMax, ankleMax);
        float hip = Mathf.Clamp(hipBalance * e + hipBalanceDamping * v, -30f, 12f) + TrunkLean();
        float bal = 0.6f + 0.6f * Sk(Skills.Id.Balance);
        foreach (string side in Sides)
        {
            float target = lean + (side == "_Front" ? 2f : -2f);
            bool toesUp = target < Ang(Key("Shin", side));            // can't pull himself forward by lifting his toes: gravity does that
            ServoParentWorld(Key("Foot", side), target, toesUp ? 0.02f : bal);
            Servo(Key("Shin", side), standKnee + Squash(), 1f);
            ServoParentWorld(Key("Thigh", side), hip, 1f);
        }
        ServoParentWorld("Pelvis", hip * 0.5f + TrunkLean(), 1f);
        UpperBody(0f, dt);
    }

    // ----- Walking (and stepping to catch himself) -----
    private void WalkStep(float dt, float want)
    {
        string st = swingSide == "_Front" ? "_Back" : "_Front", sw = swingSide;
        Vector2 ank = Ankle(st);
        float d = (com.x - ank.x) * F / UPM, v = comVel.x * F / UPM;     // metres, m/s
        float accel = assist > 0f ? Mathf.Lerp(Mathf.Max(walkAcceleration, 2f), Mathf.Lerp(sprintAccelMs.x, sprintAccelMs.y, Sk(Skills.Id.Sprinting)), Mathf.InverseLerp(1.4f, 3f, want))
                                  : walkAcceleration * Mathf.Lerp(1f, 1.8f, Sk(Skills.Id.Sprinting));
        vCmd = Mathf.MoveTowards(vCmd, want, accel * dt);
        float pace = Mathf.Max(1f, Mathf.Abs(vCmd) / 1.4f);            // faster than a walk: quicker, bigger steps
        // Running: steps keep a real cadence (about 2 a second walking, up to 4.5 sprinting) instead of chattering on every touch
        float stepTime = 1f / Mathf.Lerp(1.9f, 4.6f, Mathf.InverseLerp(1.4f, 8f, Mathf.Abs(vCmd)));
        bool running = pace > 1.05f;

        // Standing still and steady: stand. Pushed off balance, or wanting to move: step
        if (gait == Gait.Start)
        {
            // Pushed: where his weight is heading (the capture point) is off his feet, or he's moving without meaning to
            Vector2 feet = Support();
            float xcp = com.x + comVel.x * Mathf.Sqrt(restComHeight / GravityU);
            bool pushed = Help > 0.05f
                ? xcp > feet.y + 0.03f || xcp < feet.x - 0.03f || Mathf.Abs(comVel.x) > 0.8f * UPM         // with the assist: only a real shove
                : xcp > feet.y - stepWhenOff || xcp < feet.x + stepWhenOff || Mathf.Abs(comVel.x) > stepPushedSpeed * UPM;
            if (want < 0.05f && !pushed) { StandStep(dt); return; }
            // Step with the leg that's behind; the one in front takes his weight
            swingSide = (Ankle("_Front").x - Ankle("_Back").x) * F > 0f ? "_Back" : "_Front";
            st = swingSide == "_Front" ? "_Back" : "_Front"; sw = swingSide;
            ank = Ankle(st);
            d = (com.x - ank.x) * F / UPM;
            if (!pushed && d < stepStartLean)
            {
                // Starting off: he leans into it and lets himself tip forward, then the first step catches him
                float lean0 = startLean;
                ServoParentWorld("Pelvis", walkTorso + lean0 + TrunkLean(), 1f);
                foreach (string side in Sides)
                {
                    ServoParentWorld(Key("Thigh", side), lean0, 1f);
                    Servo(Key("Shin", side), stanceKnee, 1f);
                    Servo(Key("Foot", side), 0f, 0.05f);
                }
                UpperBody(0f, dt);
                return;
            }
            gait = Gait.Lift; gaitT = 0f; recoverySteps = want < 0.05f ? 3 : 0;
        }

        gaitT += dt;
        float hip, knee, ankle, cd, cv;
        float liftTime = Mathf.Max(0.07f, (stepLiftTime + stepLiftTimePerSpeed * Mathf.Min(1.4f, Mathf.Abs(vCmd))) / Mathf.Sqrt(pace));
        if (gait == Gait.Lift)
        {
            hip = stepLiftHip + stepLiftHipPerSpeed * Mathf.Min(1.4f, Mathf.Abs(vCmd)) + Mathf.Min(40f, 14f * (pace - 1f)); knee = Mathf.Max(-130f, stepLiftKnee * (1f + 0.35f * (pace - 1f)));
            ankle = stepLiftAnkle; cd = 0f; cv = assist > 0f ? Mathf.Min(stepLiftSpeedFeedback, 3f) : stepLiftSpeedFeedback;
            if (gaitT >= (running ? 0.5f * stepTime : liftTime)) { gait = Gait.Reach; gaitT = 0f; }
        }
        else
        {
            hip = stepReachHip + stepReachHipPerSpeed * Mathf.Abs(vCmd); knee = stepReachKnee; ankle = stepReachAnkle; cd = stepBalance; cv = 0f;
            if (running ? (gaitT > 0.3f * stepTime && FootDown(sw)) || gaitT > 0.65f * stepTime
                        : (gaitT > 0.05f && FootDown(sw)) || gaitT > maxStepTime)
            {
                // Foot down: the legs swap
                swingSide = st; gait = Gait.Lift; gaitT = 0f;
                string t = st; st = sw; sw = t;
                ank = Ankle(st);
                d = (com.x - ank.x) * F / UPM;
                if (recoverySteps > 0) recoverySteps--;
                // Caught himself and nothing to do: back to standing
                if (want < 0.05f && recoverySteps <= 0 && Mathf.Abs(v) < 0.25f && Mathf.Abs(d) < 0.08f) { gait = Gait.Start; StandStep(dt); return; }
            }
        }
        float err = Mathf.Clamp(v - vCmd, -0.5f, 0.5f);
        float swing = hip + cd * d + cv * Mathf.Min(v, 1.4f) + stepSpeedFeedback * err * (gait == Gait.Reach ? 1f : 0f);
        float lean = walkTorso + leanPerSpeed * vCmd + TrunkLean();

        ServoWorld(Key("Thigh", sw), swing, 1f, pace);
        Servo(Key("Shin", sw), knee, 1f, pace);
        ServoWorld(Key("Foot", sw), ankle, 0.5f);
        ServoParentWorld(Key("Thigh", st), lean, 1f);                   // the stance hip holds the trunk up
        Servo(Key("Shin", st), stanceKnee + Squash(), 1f);
        Servo(Key("Foot", st), 0f, stanceAnkleStrength);
        ServoParentWorld("Pelvis", lean, 1f);

        float armSwing = (sw == "_Front" ? -1f : 1f) * Mathf.Clamp01(Mathf.Abs(v)) * 14f * Mathf.Min(3f, pace);
        UpperBody(armSwing, dt);
    }

    // How far forward his trunk leans for reasons other than walking: hurt, winded, a cough
    private float TrunkLean()
    {
        float lean = -hunchNearDeath * Injury * 0.6f - 10f * coughKick;
        if (windT > 0f) lean -= 30f * Mathf.Clamp01(windT / 0.6f);
        return lean;
    }

    // Knees give a bit on landing
    private float Squash()
    {
        if (landT < 0f) return 0f;
        float k = Mathf.Clamp01(maxLandSquash);
        float s = -35f * k * Mathf.Sin(Mathf.PI * Mathf.Clamp01(landT / 0.3f));
        return s;
    }
    private float maxLandSquash;

    // Arms and head: relaxed swing, breathing, injuries
    private void UpperBody(float armSwing, float dt)
    {
        if (landT >= 0f) { landT += dt; if (landT > 0.3f) landT = -1f; }
        float inj = Injury;
        float breathe = (Inhale - 0.5f) * 2f * Mathf.Lerp(1.5f, 7f, breathDepth);
        const float reach = 0f;
        float stumble = stumbleT >= 0f ? Mathf.Clamp01(1f - stumbleT / 0.8f) : 0f;
        if (stumbleT >= 0f) { stumbleT += dt; if (stumbleT > 0.8f) stumbleT = -1f; }
        foreach (string side in Sides)
        {
            bool front = side == "_Front";
            float upper = 6f + (front ? armSwing : -armSwing) + (front ? breathe : -breathe);
            float elbow = 14f + Mathf.Abs(armSwing) * 0.6f;
            upper = Mathf.Lerp(upper, 4f, inj * 0.75f);
            upper = Mathf.Lerp(upper, (front ? 80f : 60f) + Mathf.Sin(Time.time * 1.1f + (front ? 0f : 2f)) * 6f, reach);   // arms out in front
            elbow = Mathf.Lerp(elbow, 15f, reach);
            upper = Mathf.Lerp(upper, front ? 100f : 70f, stumble);                                                  // arms out to catch his balance
            if (windT > 0f) { upper = 30f; elbow = 100f; }                                                           // hands to his stomach
            if (ArmBroken(side)) { upper = 2f; elbow = 3f; }
            Servo(Key("UpperArm", side), upper, 0.6f);
            Servo(Key("LowerArm", side), elbow, 0.6f);
            Part hand = Find(Key("Hand", side));
            Servo(hand, hand != null && hand.tendonCut ? -55f : 0f, 0.5f);
        }
        float head = -22f * inj - 15f * (windT > 0f ? 1f : 0f) - 8f * coughKick;
        ServoWorld("Head", head + Ang(parts[torso]) * 0.2f, 1f);
    }

    // ----- Jumping: crouch, then drive up with the legs -----
    private void JumpStep(float dt)
    {
        jumpT += dt;
        JumpMoves j = jumping;
        float heightM = Mathf.Lerp(jumpHeightM.x, jumpHeightM.y, Sk(Skills.Id.Jumping));
        float k = Hurt(jumpNearDeath) * LegFactor() * LegJump(LegsSupport) * Tired * BloodFactor * (1f - 0.3f * Hunger);
        if (jumpT < j.crouchTime)
        {
            foreach (string side in Sides)
            {
                Servo(Key("Thigh", side), j.crouchHip, 1.2f, 1.5f);
                Servo(Key("Shin", side), j.crouchKnee, 1.2f, 1.5f);
                ServoWorld(Key("Foot", side), 0f, 1f);
            }
            ServoParentWorld("Pelvis", j.crouchChest, 1f);
            UpperBody(-40f, dt);
        }
        else if (jumpT < j.crouchTime + j.pushTime)
        {
            if (jumpT - dt < j.crouchTime)
            {
                // The moment he drives up: how hard depends on how high he can jump right now, and on having the breath for it
                jumpDrive = j.power * Mathf.Sqrt(Mathf.Max(0.02f, heightM * k) / 0.55f) * Mathf.Lerp(0.5f, 1f, Spend(jumpCost));
                Train(Skills.Id.Jumping, 1f);
            }
            float drive = jumpDrive;
            // His legs only push until he's moving up fast enough for a real jump of that height: never a launch
            float takeoff = JumpVel(Mathf.Max(0.02f, heightM * k));
            if (comVel.y >= takeoff) { jumpT = -1f; airTime = 0.2f; return; }
            // The assist helps the legs reach that takeoff speed by the end of the push
            Part pel = Find("Pelvis");
            if (pel != null && !pel.severed && Help > 0f)
            {
                float left = Mathf.Max(0.03f, j.crouchTime + j.pushTime - jumpT);
                float a = Mathf.Clamp((takeoff - comVel.y) / left + GravityU, 0f, 3f * GravityU);
                pel.rb.AddForce(Vector2.up * a * bodyMass * Help);
            }
            foreach (string side in Sides)
            {
                Servo(Key("Thigh", side), 0f, drive, j.quickness, j.legSpeed);
                Servo(Key("Shin", side), -2f, drive, j.quickness, j.legSpeed);
                Servo(Key("Foot", side), j.pushAnkle, drive * 0.8f, j.quickness, j.legSpeed);
            }
            ServoParentWorld("Pelvis", 0f, 1f);
            UpperBody(60f, dt);
        }
        else { jumpT = -1f; airTime = 0.2f; }
    }

    // ----- In the air: legs ready to land, arms out -----
    private void AirStep(float dt)
    {
        JumpMoves j = jumping;
        float falling = Mathf.InverseLerp(0f, -6f * UPM, comVel.y);
        foreach (string side in Sides)
        {
            Servo(Key("Thigh", side), Mathf.Lerp(j.airHipRising, j.airHipFalling, falling) + (side == "_Front" ? 10f : -10f), 0.8f);
            Servo(Key("Shin", side), Mathf.Lerp(j.airKneeRising, j.airKneeFalling, falling), 0.8f);
            ServoWorld(Key("Foot", side), 0f, 0.5f);
        }
        Servo("Pelvis", 10f * falling, 0.6f);
        maxLandSquash = Mathf.InverseLerp(2f * UPM, 8f * UPM, maxFallSpeed);
        UpperBody(Mathf.Lerp(20f, 60f, falling), dt);
        if (rollHeld && falling > 0.3f) TuckPose(0.8f);
    }

    private void TuckPose(float strength)
    {
        foreach (string side in Sides)
        {
            Servo(Key("Thigh", side), 110f, strength);
            Servo(Key("Shin", side), -135f, strength);
            Servo(Key("UpperArm", side), 55f, strength * 0.6f);
            Servo(Key("LowerArm", side), 115f, strength * 0.6f);
        }
        Servo("Pelvis", 40f, strength);
        Servo("Head", -18f, strength);
    }

    // Safety roll: tucked tight, his momentum carries him over (Land decides if it worked)
    private void RollStep(float dt)
    {
        rollT += dt;
        TuckPose(1.1f);
        if (rollT > rollTime && (footFront || footBack) && Mathf.Abs(Ang(parts[torso])) < 40f) rollT = -1f;
        else if (rollT > rollTime * 2.5f) { rollT = -1f; GoRagdoll(Vector2.zero, 0.8f, com); }
    }

    // ----- Tic tac: a foot on the wall, the leg kicks him off it -----
    private void TryTicTac()
    {
        foreach (string side in Sides)
        {
            Part foot = Find(Key("Foot", side)), shin = Find(Key("Shin", side));
            bool onWall = (foot != null && !foot.severed && TouchingWall(foot)) || (shin != null && !shin.severed && TouchingWall(shin));
            if (!onWall) continue;
            jumpBuffer = 0f;
            wallJumpUsed = true;
            Train(Skills.Id.TicTac, 1f);
            float k = Sk(Skills.Id.TicTac);
            float chance = Mathf.Lerp(ticTacChance.x, ticTacChance.y, 1f - (1f - k) * (1f - k)) * Hurt(everythingElseNearDeath) * (Winded ? 0f : 1f);
            if (Random.value > chance * Spend(ticTacCost))
            {
                if (Random.value < ticTacFallChance * (1f - k)) GoRagdoll(new Vector2(-F * 1.5f, 0f) * UPM, 0.7f, foot != null ? foot.rb.position : com);
                return;
            }
            Train(Skills.Id.TicTac, 0.5f);
            if (animated && Help > 0.05f)
            {
                // A measured kick off the wall, like the tic tac always was: the real height and push of a good wall kick.
                // (His leg muscles doing it alone catapulted him up the wall)
                float up = JumpVel(Mathf.Lerp(ticTacHeightM.x, ticTacHeightM.y, k) * Hurt(jumpNearDeath) * Tired);
                float away = WallAway(foot) * ticTacPushMs * UPM;
                foreach (Part p in parts)
                    if (!p.severed && !p.gibbed) p.rb.linearVelocity = new Vector2(Mathf.Abs(away) > 0f ? away : p.rb.linearVelocity.x, Mathf.Max(p.rb.linearVelocity.y, up));
                lockTimer = Mathf.Max(lockTimer, ticTacLockTime);
                if (Mathf.Abs(away) > 0f && Mathf.Sign(away) != F) Flip(away > 0f);
                return;
            }
            kickT = 0f; kickSide = side;
            return;
        }
    }

    // Which way is away from the wall this part is touching: +1 right, -1 left, 0 none
    private float WallAway(Part p)
    {
        if (p == null) return 0f;
        var contacts = new ContactPoint2D[4];
        int n = p.rb.GetContacts(contacts);
        for (int i = 0; i < n; i++)
            if (Mathf.Abs(contacts[i].normal.x) > 0.7f && IsWorld(contacts[i].collider))
            {
                float dir = Mathf.Sign(contacts[i].normal.x);
                // The normal points from the other collider to this body when this body is collider A; make sure it points away from the wall
                if ((contacts[i].point.x - p.rb.worldCenterOfMass.x) * dir > 0f) dir = -dir;
                return dir;
            }
        return 0f;
    }

    private bool TouchingWall(Part p)
    {
        var contacts = new ContactPoint2D[4];
        int n = p.rb.GetContacts(contacts);
        for (int i = 0; i < n; i++) if (Mathf.Abs(contacts[i].normal.x) > 0.7f && IsWorld(contacts[i].collider)) return true;
        return false;
    }

    private void KickStep(float dt)
    {
        kickT += dt;
        float k = Sk(Skills.Id.TicTac);
        float drive = Mathf.Lerp(1.2f, 2f, k);
        Servo(Key("Thigh", kickSide), 10f, drive, 3f);
        Servo(Key("Shin", kickSide), -2f, drive, 3f);
        Servo(Key("Foot", kickSide), -30f, drive, 3f);
        string other = kickSide == "_Front" ? "_Back" : "_Front";
        Servo(Key("Thigh", other), 70f, 1f);
        Servo(Key("Shin", other), -90f, 1f);
        UpperBody(80f, dt);
        if (kickT > kickTime * 1.5f) kickT = -1f;
    }

    // ----- Down: falling, lying, reflexes; then up again -----
    private void Down(float dt)
    {
        ragdollTimer += dt;
        TearCheck();
        if (knockout > 0f) knockout -= dt;
        if (holdDownT > 0f) holdDownT -= dt;
        // Two separate things: his reflexes (bracing, catching himself) are strongest right as he goes down and fade out over
        // Limp Time, so he ends up lying loose like a real ragdoll. He comes round meanwhile, which is what lets him get up
        if (!IsDead) consciousness = knockout > 0f ? 0f : Mathf.MoveTowards(consciousness, 1f, dt / Mathf.Max(0.2f, limpTime * Mathf.Lerp(1f, timeDownNearDeath, Injury)));
        reflexFade = Mathf.MoveTowards(reflexFade, 0f, dt / Mathf.Max(0.1f, limpTime * Hurt(everythingElseNearDeath)));
        if (IsDead || reflexFade < 0.05f || power <= 0.01f) Limp();
        else Reflexes(dt);

        if (IsDead) { Rotting(dt); return; }

        // Caught himself on his feet: straight back to balancing
        if (!wentLimp && reflexFade > 0.3f && ragdollTimer > 0.5f && !Grabbed() && (footFront || footBack) && Mathf.Abs(Ang(parts[torso])) < 30f && com.y - LowestFoot() > restComHeight * 0.75f && CanStand && holdDownT <= 0f)
        {
            state = State.Normal; gait = Gait.Start; Train(Skills.Id.Balance, 1f);
            return;
        }

        // Landed and lying still for a moment: get up. Not while he's still falling, tumbling or sliding down a slope
        float wait = minRagdollTime * Mathf.Lerp(1f, timeDownNearDeath, Injury);
        bool landed = Landed(out float slope);
        bool still = landed && Stopped();
        settleTimer = still && ragdollTimer > wait ? settleTimer + dt : 0f;
        bool groundOk = slope <= maxGetUpSlope || settleTimer > 5f;
        if (knockout <= 0f && holdDownT <= 0f && CanStand && settleTimer > settledTime && groundOk && !Grabbed() && consciousness > 0.5f) StartGetUp();
    }

    // Reflexes while going down: brace with the arms toward the ground, tuck the chin, knees up; fight to stay up if feet are down
    private void Reflexes(float dt)
    {
        Part t = parts[torso];
        float tilt = Ang(t);
        float upright = 1f - Mathf.InverseLerp(25f, 70f, Mathf.Abs(tilt));
        float falling = Mathf.Max(1f - upright, Mathf.InverseLerp(-1f * UPM, -5f * UPM, comVel.y));
        float strength = reflexFade * 0.35f * reflexStrength * (0.5f + 0.8f * Sk(Skills.Id.CatchYourself)) * Hurt(reflexesNearDeath);
        if (strength <= 0.01f) { Limp(); return; }

        // Arms reach for the ground in the direction he's falling (in his own space)
        Vector2 headDir = Rot(t.rb.rotation, Vector2.up);
        Vector2 toGround = new Vector2(headDir.x * 0.9f + comVel.x * 0.05f, -1f).normalized;
        float reach = Mathf.DeltaAngle(t.rb.rotation, LimbAngle(toGround)) * F;
        foreach (string side in Sides)
        {
            bool front = side == "_Front";
            Servo(Key("UpperArm", side), Mathf.Lerp(front ? 75f : 35f, reach + (front ? 8f : -8f), falling), strength);
            Servo(Key("LowerArm", side), Mathf.Lerp(30f, 18f, falling), strength);
            Servo(Key("Hand", side), 0f, strength * 0.5f);
            float thigh = Mathf.Lerp(front ? 8f : -8f, 35f, falling), shin = Mathf.Lerp(-6f, -50f, falling);
            Servo(Key("Thigh", side), thigh, strength);
            Servo(Key("Shin", side), shin, strength);
            Servo(Key("Foot", side), 0f, strength * 0.6f);
        }
        Servo("Head", falling * (tilt > 0f ? -20f : 15f), strength);   // chin tucked falling backward
        Servo("Pelvis", 15f * falling, strength);                        // a protective curl

        // Feet still down: fight for balance with the hips and ankles
        if ((footFront || footBack) && reflexFade > 0.3f && upright > 0.2f)
        {
            float bal = 0.5f * balanceStrength * (0.6f + 0.8f * Sk(Skills.Id.Balance)) * Hurt(reflexesNearDeath) * reflexFade;
            foreach (string side in Sides) ServoParentWorld(Key("Thigh", side), 0f, bal);
            ServoParentWorld("Pelvis", 0f, bal);
            Train(Skills.Id.Balance, dt * reflexFade * upright);
        }
    }

    private static float LimbAngle(Vector2 d) => Mathf.Atan2(d.x, -d.y) * Mathf.Rad2Deg;

    // ----- Is he really down? -----
    private readonly ContactPoint2D[] settleContacts = new ContactPoint2D[8];

    // Lying on something: his chest or hips, or at least 3 parts, touching the world. Also how steep it is under him (degrees)
    private bool Landed(out float slope)
    {
        int touching = 0;
        bool trunk = false;
        Vector2 normals = Vector2.zero;
        foreach (Part p in parts)
        {
            if (p.severed || p.gibbed || p.col == null) continue;
            int n = p.rb.GetContacts(settleContacts);
            bool any = false;
            for (int c = 0; c < n; c++)
            {
                if (!IsWorld(settleContacts[c].collider)) continue;
                Vector2 nn = settleContacts[c].normal;
                if (nn.y < 0f) nn = -nn;                     // the ground's surface, pointing up
                normals += nn;
                any = true;
            }
            if (!any) continue;
            touching++;
            if (p == parts[torso] || p.bone == "Pelvis") trunk = true;
        }
        slope = normals.sqrMagnitude > 0.0001f ? Vector2.Angle(Vector2.up, normals) : 90f;
        return trunk || touching >= 3;
    }

    // Every part of him has stopped (not falling, rolling or sliding)
    private bool Stopped()
    {
        float v = settledSpeed * UPM;
        foreach (Part p in parts)
        {
            if (p.severed || p.gibbed) continue;
            if (p.rb.linearVelocity.sqrMagnitude > v * v || Mathf.Abs(p.rb.angularVelocity) > settledSpin) return false;
        }
        return true;
    }

    // What he's pushing up from while getting up: his feet if they're on the ground, else his hands and knees.
    // 1 = feet, 0.6 = hands or knees, 0 = nothing (he's in the air, or slid off)
    private readonly List<Part> footing = new List<Part>();
    private float Footing()
    {
        footing.Clear();
        foreach (string side in Sides)
        {
            Part f = Find(Key("Foot", side));
            if (f != null && !f.severed && !f.gibbed && TouchesWorld(f)) footing.Add(f);
        }
        if (footing.Count > 0) return 1f;
        foreach (Part p in parts)
            if (!p.severed && !p.gibbed && (p.bone == "Hand" || p.bone == "Shin" || p.bone == "LowerArm") && TouchesWorld(p)) footing.Add(p);
        return footing.Count > 0 ? 0.6f : 0f;
    }

    // Getting up only works pushing off something. Lost it (fell off a ledge, the slope gave way, he's sliding): back down
    private bool LostFooting(float dt)
    {
        bool falling = comVel.y < -1.5f * UPM;
        bool any = Footing() > 0f || Landed(out _);
        noFootingT = any ? 0f : noFootingT + dt;
        if (!falling && noFootingT < 0.2f) return false;
        GoRagdoll(Vector2.zero, 0.8f, com);
        ragdollTimer = 0f;
        return true;
    }

    // ----- Falling down (or being knocked down) -----
    private void GoRagdoll(Vector2 knockback, float awareness, Vector2 hitPoint)
    {
        if (state == State.Ragdoll)
        {
            consciousness = Mathf.Min(consciousness, awareness);
            reflexFade = Mathf.Min(reflexFade, awareness);
            ApplyHit(knockback, hitPoint);
            return;
        }
        consciousness = awareness;
        reflexFade = awareness;
        wentLimp = awareness <= 0.05f;          // went limp on purpose (P, playing dead) or knocked out: no catching himself
        poseReady = false;                    // back on his feet, the animation eases in from however he's lying
        jumpT = kickT = rollT = -1f;
        gait = Gait.Start;
        if (awareness > 0.2f && !IsDead) Train(Skills.Id.CatchYourself, 1f);
        ApplyHit(knockback, hitPoint);
        state = State.Ragdoll;
        jumpBuffer = 0f;
        ragdollTimer = 0f;
        settleTimer = 0f;
    }

    // ----- Getting up, with his own body -----
    private void StartGetUp()
    {
        getUpFromBack = Ang(parts[torso]) > 0f;     // chest up (lying on his back) or face down
        getUpStage = 0;
        getUpT = 0f;
        getUpTor0 = Ang(parts[torso]);
        noFootingT = 0f;
        getUpGround = float.MaxValue;                   // the ground he's lying on: the lowest point of his body
        foreach (Part p in parts) if (!p.severed && !p.gibbed && p.col != null) getUpGround = Mathf.Min(getUpGround, p.col.bounds.min.y);
        Spend(getUpCost);
        state = State.GettingUp;
    }

    private void GetUpStep(float dt)
    {
        if (IsDead || knockout > 0f || !CanStand) { GoRagdoll(Vector2.zero, IsDead ? 0f : 0.3f, com); return; }
        if (LostFooting(dt)) return;
        float speed = getUpSpeed * (0.8f + 0.5f * Sk(Skills.Id.QuickRecovery)) * Hurt(getUpNearDeath);
        if (assist > 0f && Help > 0.05f) { AssistedGetUp(dt, speed); return; }
        getUpT += dt * speed;
        GetUpMoves g = getUp;
        float st = g.strength;
        float ank = (Ankle("_Front").x + Ankle("_Back").x) * 0.5f;
        float tor = Ang(parts[torso]);

        switch (getUpStage)
        {
            case 0:
                if (getUpFromBack)
                {
                    // On his back: hands planted behind, fold at the hips, the chest comes up (the legs are the anchor)
                    foreach (string side in Sides)
                    {
                        Servo(Key("UpperArm", side), g.sitArm, st); Servo(Key("LowerArm", side), g.sitElbow, st);
                        Servo(Key("Thigh", side), g.sitHip, st); Servo(Key("Shin", side), g.sitKnee, st); Servo(Key("Foot", side), 0f, 0.5f);
                    }
                    ServoParentWorld("Pelvis", g.sitChest, st * 1.3f);
                    ServoWorld("Head", 0f, 1f);
                    if (tor < g.sitDone) Next();
                }
                else
                {
                    // Face down: push up on the arms, knees drawn under
                    float r = Smooth(getUpT / Mathf.Max(0.05f, g.pushTime));
                    foreach (string side in Sides)
                    {
                        Servo(Key("UpperArm", side), g.pushArm, st); Servo(Key("LowerArm", side), g.pushElbow * (1f - r), st);
                        Servo(Key("Thigh", side), g.pushHip * r, st); Servo(Key("Shin", side), g.pushKnee * r, st); Servo(Key("Foot", side), -10f, 0.5f);
                    }
                    Servo("Pelvis", g.pushWaist, st);
                    ServoWorld("Head", 0f, 1f);
                    if (getUpT > g.pushTime && tor > g.pushDone) Next();
                }
                break;
            case 1:
                // Feet drawn in, flat on the ground; hands pushing
                foreach (string side in Sides)
                {
                    Servo(Key("Thigh", side), g.tuckHip, st); Servo(Key("Shin", side), g.tuckKnee, st); ServoWorld(Key("Foot", side), 0f, 0.6f);
                    Servo(Key("UpperArm", side), getUpFromBack ? g.tuckArmBack : g.tuckArmFront, st); Servo(Key("LowerArm", side), 5f, st);
                }
                Servo("Pelvis", g.tuckWaist, st * 1.3f);
                ServoWorld("Head", 0f, 1f);
                if (getUpT > g.tuckTime) Next();
                break;
            case 2:
                // Throw the arms forward and pull the hips over the feet: his weight rocks onto his feet
                foreach (string side in Sides)
                {
                    Servo(Key("UpperArm", side), g.rockArm, st * 1.5f, g.rockArmSpeed); Servo(Key("LowerArm", side), 10f, st);
                    if (FootDown(side)) ServoParentWorld(Key("Thigh", side), g.rockHips, st * 1.4f); else Servo(Key("Thigh", side), g.tuckHip, st);
                    Servo(Key("Shin", side), g.rockKnee, st); ServoWorld(Key("Foot", side), 0f, 0.8f);
                }
                Servo("Pelvis", g.rockWaist, st * 1.3f);
                ServoWorld("Head", -10f, 1f);
                if (Mathf.Abs(com.x - ank) < g.rockOver) Next();
                break;
            case 3:
            {
                // Straighten up, keeping his weight over his feet
                float k = Smooth(getUpT / Mathf.Max(0.05f, g.riseTime));
                float e = com.x - (ank + 0.05f * F);
                float hipLean = Mathf.Clamp(g.riseChest * (1f - k) + g.riseBalance * e * F, -45f, 10f);
                foreach (string side in Sides)
                {
                    Servo(Key("Shin", side), Mathf.Lerp(g.rockKnee, -6f, k), st);
                    ServoParentWorld(Key("Thigh", side), hipLean, st);
                    ServoParentWorld(Key("Foot", side), Mathf.Clamp(Mathf.Lerp(g.riseAnkle, 0f, k) + g.riseAnkleBalance * e * F, -40f, 15f), st * 0.8f);
                    Servo(Key("UpperArm", side), Mathf.Lerp(45f, 6f, k), 0.6f); Servo(Key("LowerArm", side), 14f, 0.6f);
                }
                ServoParentWorld("Pelvis", hipLean * 0.5f, st);
                ServoWorld("Head", 0f, 1f);
                if (k >= 1f && com.y - LowestFoot() > restComHeight * 0.85f)
                {
                    state = State.Normal; gait = Gait.Start; vCmd = 0f; wasAirborne = false; Train(Skills.Id.QuickRecovery, 1f);
                    return;
                }
                break;
            }
        }
        // His body gives out (a dead body doesn't always hold up), or it just didn't work: down again, lie a moment, try again
        if (getUpT > g.timeout) { GoRagdoll(Vector2.zero, 0.8f, com); ragdollTimer = 0f; }
    }

    // With the assist: he still tucks his legs in, plants his hands and straightens up with his own muscles, while a hidden
    // "puppet string" lifts his chest up over his feet and turns it upright (lifting from the top is what keeps it stable)
    private void AssistedGetUp(float dt, float speed)
    {
        getUpT += dt * speed;
        if (Footing() <= 0f) getUpT -= dt * speed * 0.5f;                   // nothing to push off yet: the get-up waits
        Part tb = parts[torso];
        float T = Mathf.Max(0.3f, assistedGetUpTime);
        float a = Smooth(getUpT / 0.5f);                                // knees drawn in, hands planted
        float r = Smooth((getUpT - 0.2f) / T);                          // lifted from lying to standing
        float st = Smooth((getUpT - 0.2f - 0.5f * T) / (0.5f * T));     // legs straighten under him
        float lean = TrunkLean();
        foreach (string side in Sides)
        {
            Servo(Key("Thigh", side), Mathf.Lerp(100f * a, 0f, st), 1.3f);
            Servo(Key("Shin", side), Mathf.Lerp(-125f * a, -8f, st), 1.3f);
            ServoWorld(Key("Foot", side), 0f, 0.8f);
            Servo(Key("UpperArm", side), Mathf.Lerp(getUpFromBack ? -55f : 80f, 8f, st), 1f);
            Servo(Key("LowerArm", side), 12f, 1f);
        }
        Servo("Pelvis", Mathf.Lerp(30f * a, 0f, st), 1.2f);
        ServoWorld("Head", 0f, 1f);

        // The lift is a push off what he's standing on, never a hand from the sky: it only works while his feet (or hands and
        // knees) are on the ground, and whatever lifts his chest pushes them down into the ground just as hard. In the air the
        // two cancel out and he just falls; on a slope his feet can slip like anyone's
        float sup = Footing();
        float k = Mathf.Clamp01(Help * getUp.strength) * sup;
        Vector2 baseVel = Vector2.zero;
        foreach (Part q in footing) baseVel += q.rb.linearVelocity;
        if (footing.Count > 0) baseVel /= footing.Count;
        if (GroundUnderFeet(out float gy) && gy > float.MinValue) getUpGround = gy;   // the ground where his feet are now (on a slope it changes)
        float feet = (Ankle("_Front").x + Ankle("_Back").x) * 0.5f;
        float tx = Mathf.Lerp(tb.rb.position.x, feet + 0.05f * F, a);
        float ty = getUpGround + restTorsoHeight * Mathf.Lerp(0.35f, 1f, r);
        Vector2 rel = tb.rb.linearVelocity - baseVel;
        float fx = 30f * (tx - tb.rb.position.x) - 8f * rel.x;
        float fy = 30f * (ty - tb.rb.position.y) - 8f * rel.y + GravityU * r;
        if (rel.y > 1.2f * UPM) fy = Mathf.Min(fy, 0f);                          // rising fast enough already
        Vector2 lift = new Vector2(fx, Mathf.Max(0f, fy)) * bodyMass * r * k;
        if (k > 0f && footing.Count > 0)
        {
            tb.rb.AddForce(lift);
            foreach (Part q in footing) q.rb.AddForce(-lift / footing.Count);   // pushed into the ground just as hard
        }
        HoldUpright(tb, Mathf.Lerp(getUpTor0, lean, r), 0.8f * Mathf.Min(1f, r * 2f) * k);
        HoldUpright(Find("Pelvis"), Mathf.Lerp(getUpTor0, lean * 0.5f, r), 0.4f * r * k);

        // Up: legs straight and his chest roughly upright is enough (the walking animation and the hidden forces take it from there)
        if (st >= 1f && Mathf.Abs(Mathf.DeltaAngle(Ang(tb), lean)) < 30f && com.y - LowestFoot() > restComHeight * 0.72f)
        {
            state = State.Normal; gait = Gait.Start; vCmd = 0f; wasAirborne = false; Train(Skills.Id.QuickRecovery, 1f);
            return;
        }
        if (getUpT > T + 2.5f) { GoRagdoll(Vector2.zero, 0.8f, com); ragdollTimer = 0f; }
    }

    private void Next() { getUpStage++; getUpT = 0f; }

    // ----- Turning round: a side-on body can't turn on the spot, so he's mirrored (the same pose, facing the other way) -----
    private void Flip(bool right)
    {
        if (facingRight == right) return;
        float pivot = com.x;
        int n = parts.Count;
        var pos = new Vector2[n]; var rot = new float[n]; var vel = new Vector2[n]; var ang = new float[n];
        for (int i = 0; i < n; i++)
        {
            Part p = parts[i];
            pos[i] = p.rb.position; rot[i] = p.rb.rotation; vel[i] = p.rb.linearVelocity; ang[i] = p.rb.angularVelocity;
            if (p.severed || p.gibbed) continue;
            p.rb.rotation = 0f;                                       // joints remember the straight angle when changed: line up first
        }
        foreach (Part p in parts)
        {
            if (p.severed || p.gibbed) continue;
            if (p.hinge != null)
            {
                JointAngleLimits2D l = p.hinge.limits;
                p.hinge.limits = new JointAngleLimits2D { min = -l.max, max = -l.min };
                p.hinge.anchor = new Vector2(-p.hinge.anchor.x, p.hinge.anchor.y);
                p.hinge.connectedAnchor = new Vector2(-p.hinge.connectedAnchor.x, p.hinge.connectedAnchor.y);
            }
            if (p.col is CapsuleCollider2D cap) cap.offset = new Vector2(-cap.offset.x, cap.offset.y);
            else if (p.col is CircleCollider2D cc) cc.offset = new Vector2(-cc.offset.x, cc.offset.y);
        }
        for (int i = 0; i < n; i++)
        {
            Part p = parts[i];
            if (p.severed || p.gibbed) { continue; }
            Vector2 np = new Vector2(2f * pivot - pos[i].x, pos[i].y);
            p.rb.position = np;
            p.rb.rotation = -rot[i];
            p.rb.transform.SetPositionAndRotation(new Vector3(np.x, np.y, p.rb.transform.position.z), Quaternion.Euler(0f, 0f, -rot[i]));
            p.rb.linearVelocity = new Vector2(-vel[i].x, vel[i].y);
            p.rb.angularVelocity = -ang[i];
            p.sr.flipX = !right;
        }
        facingRight = right;
        hingesFacingRight = right;
        gait = Gait.Start;
        vCmd = 0f;
    }
    // Kept so other code can ask for it by its old name
    private void SetFacing(bool right) { if (state == State.Normal) Flip(right); }
    private void MatchHinges() { }

    // ================= Small helpers =================
    private bool IsWorld(Collider2D c) => c != null && !c.isTrigger && !c.transform.IsChildOf(transform) && FromCollider(c) == null;
    private bool Grabbed()
    {
        return builder != null && builder.MouseHeld;     // (no GetComponent calls every step)
    }
    private static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
    private static Vector2 Rot(float deg, Vector2 v)
    {
        float r = deg * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }
}
