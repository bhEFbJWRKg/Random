using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Put this on Player, next to RagdollBuilder.
// He's an ACTIVE RAGDOLL: every body part is always real physics, and his muscles (the joint motors) move him.
// Standing, walking, jumping, stumbling, falling and getting up are all done with his own body: see StickmanMotion.cs.
// This file: health, wounds, blood, bones, breathing, food, death and rotting, input, and the public API.
[DefaultExecutionOrder(100)]
public partial class StickmanController : MonoBehaviour
{
    [Header("Control")]
    [Tooltip("On: you control him with the keyboard. Off: something else drives him (for example a test dummy)")]
    [SerializeField] private bool playerControlled = true;
    [Tooltip("Which side he's on. The player is team 0")]
    [SerializeField] private int team = 0;

    [Header("Movement (real-world: metres and seconds, see WorldCoordinates for the scale)")]
    [Tooltip("Walking speed, m/s. A normal walk is about 1.4")]
    [SerializeField] private float walkSpeedMs = 1.4f;
    [Tooltip("Sprint top speed, m/s: untrained (Sprinting level 0) and fully trained (level 10). Fast untrained adults reach about 7-8, Usain Bolt about 12")]
    [SerializeField] private Vector2 sprintSpeedMs = new Vector2(6f, 9f);
    [Tooltip("How fast he speeds up into a sprint, m/s per second: untrained and trained")]
    [SerializeField] private Vector2 sprintAccelMs = new Vector2(2.5f, 4.5f);
    [SerializeField] private float acceleration = 20f;
    [SerializeField] private float braking = 18f;
    [Tooltip("How high his body rises in a jump, metres: untrained (Jumping level 0) and trained (level 10). An average man jumps about 0.45")]
    [SerializeField] private Vector2 jumpHeightM = new Vector2(0.55f, 0.8f);
    [Tooltip("Gravity, m/s². Real = 9.81")]
    [SerializeField] private float gravityMs = 9.81f;

    [Header("Air control")]
    [Tooltip("How quickly he can nudge himself sideways in the air. Real people can't steer much once they've jumped")]
    [SerializeField] private float airControl = 4f;
    [Tooltip("Air steering at full health, as a multiple of Air Control")]
    [SerializeField, Range(0.5f, 2f)] private float airControlFullHealth = 1.15f;
    [Tooltip("Air steering on the brink of death")]
    [SerializeField, Range(0f, 1f)] private float airControlNearDeath = 0.05f;
    [Tooltip("Fastest he can push himself sideways in the air from a standing jump (a running jump keeps its momentum)")]
    [SerializeField] private float airSteerSpeed = 2.5f;

    [Header("Tic Tac (jump into a wall, then press jump again: one push per jump)")]
    [Tooltip("Extra height a good tic tac gives, metres: untrained and trained")]
    [SerializeField] private Vector2 ticTacHeightM = new Vector2(0.35f, 0.6f);
    [Tooltip("How hard he pushes away from the wall, m/s")]
    [SerializeField] private float ticTacPushMs = 2.2f;
    [Tooltip("Success chance at Tic Tac level 0 and level 10 (level 5 is about 70%)")]
    [SerializeField] private Vector2 ticTacChance = new Vector2(0.05f, 0.97f);
    [Tooltip("When a tic tac fails, the chance he loses his balance and falls (less as he gets better)")]
    [SerializeField, Range(0f, 1f)] private float ticTacFallChance = 0.35f;
    [Tooltip("How long after a tic tac you can't steer back toward the wall")]
    [SerializeField] private float ticTacLockTime = 0.2f;
    [SerializeField] private float kickTime = 0.12f;

    [Header("Safety Roll (hold S as you land)")]
    [Tooltip("Success chance untrained and trained")]
    [SerializeField] private Vector2 rollChance = new Vector2(0.25f, 0.95f);
    [Tooltip("How much of the fall damage and fracture risk a good roll takes away: untrained and trained")]
    [SerializeField] private Vector2 rollAbsorb = new Vector2(0.3f, 0.75f);
    [SerializeField] private float rollTime = 0.55f;

    [Header("Falls (real heights, in metres)")]
    [Tooltip("Damage by fall height. Real people get hurt from about 2-3 m, are badly hurt from 6 m, and rarely survive 25-30 m")]
    [SerializeField] private AnimationCurve fallDamage = new AnimationCurve(
        new Keyframe(2f, 0f), new Keyframe(3f, 6f), new Keyframe(6f, 30f), new Keyframe(10f, 55f), new Keyframe(15f, 80f), new Keyframe(25f, 120f));
    [Tooltip("Chance of breaking a leg by fall height")]
    [SerializeField] private AnimationCurve fallFracture = new AnimationCurve(
        new Keyframe(2f, 0f), new Keyframe(3f, 0.08f), new Keyframe(6f, 0.6f), new Keyframe(10f, 0.95f));
    [Tooltip("Landing from higher than this knocks him over (a good roll doubles it)")]
    [SerializeField] private float fallKnockdownM = 3f;

    [Header("Stamina: Breath (short-term) and Fatigue (long-term)")]
    [Tooltip("Breath, untrained. Endurance level 10 gives 80% more")]
    [SerializeField] private float breathMax = 100f;
    [Tooltip("Seconds of flat-out sprinting on a full breath, untrained. Real people hold top speed for about 10 s")]
    [SerializeField] private float sprintSeconds = 12f;
    [Tooltip("Seconds standing still to get back half of the missing breath (real recovery is slower, about 30 s)")]
    [SerializeField] private float breathHalfLife = 6f;
    [Tooltip("Recovery while walking, compared to standing still. Jogging barely recovers, sprinting and being in the air don't")]
    [SerializeField, Range(0f, 1f)] private float walkingRecovery = 0.6f;
    [Tooltip("Seconds after an effort before breath starts coming back")]
    [SerializeField] private float recoveryDelay = 0.8f;
    [Tooltip("Run out of breath and he's winded: no sprinting or tic tacs until he's back to this share")]
    [SerializeField, Range(0f, 1f)] private float windedUntil = 0.35f;
    [Tooltip("Below this share of breath he starts slowing down and jumping lower")]
    [SerializeField, Range(0f, 1f)] private float tiredBelow = 0.4f;
    [Tooltip("Top speed and jump height with no breath left")]
    [SerializeField, Range(0.3f, 1f)] private float exhaustedPower = 0.7f;
    [SerializeField] private float jumpCost = 7f;
    [SerializeField] private float ticTacCost = 10f;
    [SerializeField] private float rollCost = 8f;
    [SerializeField] private float getUpCost = 5f;
    [Tooltip("Fatigue: every bit of breath used wears him down a little, lowering his max breath (up to Max Fatigue %)")]
    [SerializeField] private float fatiguePerBreath = 0.1f;
    [SerializeField, Range(0f, 80f)] private float maxFatigue = 40f;
    [Tooltip("Fatigue (in %) that wears off per second while he's breathing easy. 40% takes about 2 minutes")]
    [SerializeField] private float fatigueRecovery = 0.35f;
    [Tooltip("Adrenaline: breath gained per point of damage taken, and seconds of faster recovery after a hit")]
    [SerializeField] private Vector2 adrenaline = new Vector2(0.8f, 4f);

    [Header("Broken bones")]
    [Tooltip("Damage in one hit where an average bone might break, and where it surely breaks (and breaks open through the skin). " +
             "Each bone has its own strength: the thigh bone, pelvis and skull are the strongest, the ribs, forearm and hand break easily")]
    [SerializeField] private Vector2 fractureDamage = new Vector2(12f, 40f);
    [Tooltip("Speed limping on a broken foot or a cut Achilles tendon. A broken thigh bone or pelvis: he can't stand at all")]
    [SerializeField, Range(0f, 1f)] private float brokenLegSpeed = 0.4f;
    [Tooltip("Speed hobbling on a broken shin, or a knee whose tendon is cut (he can barely put weight on it)")]
    [SerializeField, Range(0f, 1f)] private float hobbleSpeed = 0.18f;
    [Tooltip("Jump height limping on a broken foot")]
    [SerializeField, Range(0f, 1f)] private float brokenLegJump = 0.15f;
    [Tooltip("Seconds for a broken bone to heal by itself. 0 = never")]
    [SerializeField] private float boneHealTime = 600f;

    [Header("Animation")]
    [Tooltip("Arms swept back at full sprint")]
    [SerializeField] private bool animeSprintArms = false;
    [SerializeField] private float getUpSpeed = 1f;
    [Tooltip("Chance he kip-ups off his back at Kip Up level 10 (level 0 = never)")]
    [SerializeField, Range(0f, 1f)] private float kipUpChanceMax = 0.65f;

    [Header("Reflexes (while knocked over)")]
    [Tooltip("Seconds for his muscles to fade out after a hit. 0 = limp instantly")]
    [SerializeField] private float limpTime = 1.2f;
    [Tooltip("How hard he braces, reaches for the ground and curls up")]
    [SerializeField, Range(0f, 2f)] private float reflexStrength = 1f;
    [Tooltip("How hard he fights to stay on his feet after a small hit")]
    [SerializeField, Range(0f, 2f)] private float balanceStrength = 1f;
    [Tooltip("Hits below this much damage make him stagger instead of dropping")]
    [SerializeField] private float staggerDamage = 25f;
    [Tooltip("Muscle speed. Higher = snappier reflexes")]
    [SerializeField] private float muscleFrequency = 4f;

    [Header("Hit reactions")]
    [Tooltip("How much of a hit goes into the body part that was struck (the rest pushes the whole body)")]
    [SerializeField, Range(0f, 1f)] private float hitFocus = 0.6f;

    [Header("Injury (how much worse he gets near death)")]
    [Tooltip("Health % where he starts feeling it. 1 = every hit hurts him")]
    [SerializeField, Range(0f, 1f)] private float injuryBegins = 1f;
    [Tooltip("Below 1: the very first hits already hurt a lot. Above 1: he holds up, then falls apart")]
    [SerializeField, Range(0.3f, 3f)] private float injuryShape = 0.7f;
    [Tooltip("Move speed on the brink of death (1 = unaffected)")]
    [SerializeField, Range(0.05f, 1f)] private float speedNearDeath = 0.22f;
    [Tooltip("Jump height on the brink of death")]
    [SerializeField, Range(0.05f, 1f)] private float jumpNearDeath = 0.2f;
    [Tooltip("Get-up speed on the brink of death")]
    [SerializeField, Range(0.05f, 1f)] private float getUpNearDeath = 0.2f;
    [Tooltip("How much longer he stays down on the brink of death")]
    [SerializeField, Range(1f, 8f)] private float timeDownNearDeath = 4f;
    [Tooltip("Reflex and balance strength on the brink of death")]
    [SerializeField, Range(0f, 1f)] private float reflexesNearDeath = 0.1f;
    [Tooltip("Extra forward hunch on the brink of death, in degrees")]
    [SerializeField] private float hunchNearDeath = 28f;
    [Tooltip("How much he sways and wobbles when hurt, in degrees")]
    [SerializeField] private float wobbleNearDeath = 9f;
    [Tooltip("Everything else near death: sprint build-up, acceleration, braking, air control, muscle speed, " +
             "how long he fights before going limp, wall grip, how well he takes falls and hits")]
    [SerializeField, Range(0.05f, 1f)] private float everythingElseNearDeath = 0.3f;
    [Tooltip("Kip-up chance near death (multiplies Kip Up Chance)")]
    [SerializeField, Range(0f, 1f)] private float kipUpNearDeath = 0f;
    [Tooltip("Below this health % he's too hurt to sprint")]
    [SerializeField, Range(0f, 1f)] private float noSprintBelow = 0.3f;

    [Header("Ragdoll")]
    [SerializeField] private float maxHealth = 100f;
    [Tooltip("How tough his body is. Every hit, bullet, fall, crush and blast is divided by this before it hurts him or tears his " +
             "flesh, and it takes this many times more force to dent him, tear a limb off or blow a part apart. 1 = as before")]
    [SerializeField, Range(1f, 5f)] private float toughness = 1.8f;
    [SerializeField] private float minRagdollTime = 1.2f;

    [Header("Impact damage (slamming into things)")]
    [Tooltip("Body parts hitting something slower than this don't get hurt")]
    [SerializeField] private float safeImpactSpeed = 7f;
    [Tooltip("Damage = (impact speed - safe speed) ^ 1.5 x this x the body part's multiplier")]
    [SerializeField] private float impactDamage = 0.6f;
    [Tooltip("Running into a wall faster than this while on his feet knocks him over and hurts")]
    [SerializeField] private float wallSlamSpeed = 14f;

    [Header("Body parts (damage multipliers)")]
    [SerializeField] private float headDamage = 2f;
    [SerializeField] private float chestDamage = 1f;
    [SerializeField] private float hipsDamage = 0.9f;
    [SerializeField] private float armDamage = 0.45f;
    [SerializeField] private float handDamage = 0.25f;
    [SerializeField] private float legDamage = 0.6f;
    [SerializeField] private float footDamage = 0.3f;

    [Header("Wounds and bleeding")]
    [Tooltip("Damage to one body part that wounds it completely")]
    [SerializeField] private float woundDamage = 35f;
    [Tooltip("Seconds for a wound's bleeding to slow to about a third (it fades out gradually). Real wounds take minutes to clot")]
    [SerializeField] private float woundClotTime = 90f;
    [Tooltip("How much wounded legs slow him down and shorten his jumps")]
    [SerializeField, Range(0f, 1f)] private float legWoundEffect = 0.5f;
    [Tooltip("How much a wounded body part's muscles weaken (reflexes, bracing)")]
    [SerializeField, Range(0f, 1f)] private float muscleWoundEffect = 0.8f;
    [Tooltip("A hit to the head this hard knocks him out cold")]
    [SerializeField] private float knockoutDamage = 18f;
    [Tooltip("Seconds he stays out cold")]
    [SerializeField] private float knockoutTime = 3f;

    [Header("Blood, heart and blood loss")]
    [Tooltip("Litres of blood in his body. A 1.75 m adult has about 5")]
    [SerializeField] private float bloodVolume = 5f;
    [Tooltip("Litres per second from a fully bleeding wound at a resting heart rate. A faster heart pumps more out")]
    [SerializeField] private float bleedRate = 0.02f;
    [SerializeField] private float restingHeartRate = 70f;
    [SerializeField] private float maxHeartRate = 185f;
    [Tooltip("Share of his blood lost where he passes out (real: about 40%)")]
    [SerializeField, Range(0f, 1f)] private float passOutLoss = 0.4f;
    [Tooltip("Share of his blood lost that kills him (real: about 50%)")]
    [SerializeField, Range(0f, 1f)] private float deathLoss = 0.5f;
    [Tooltip("Litres his body makes back per second when he's not bleeding (real takes weeks; this is about 40 minutes for 5 L)")]
    [SerializeField] private float bloodRegen = 0.002f;
    [Tooltip("Internal bleeding from a broken bone (a broken thigh can lose over a litre, a broken pelvis more)")]
    [SerializeField] private float fractureBleed = 0.25f;

    [Header("Arteries and veins")]
    [Tooltip("A cut artery (neck, armpit, wrist, groin, inner thigh, behind the knee) spurts bright red with every heartbeat, weaker as his blood pressure drops. " +
             "Litres per second from a fully cut one at a resting heart rate (a cut femoral artery: about 1.5 L a minute)")]
    [SerializeField] private float arteryBleedRate = 0.025f;
    [Tooltip("Chance a deep wound in one of those places cuts the artery")]
    [SerializeField, Range(0f, 1f)] private float arteryChance = 0.65f;
    [Tooltip("Seconds for a cut artery to slow to about a third by itself. Big arteries barely clot on their own")]
    [SerializeField] private float arteryClotTime = 900f;
    [Tooltip("Small cuts clot this fast (seconds to slow to a third). Big wounds take Wound Clot Time. Once a wound stops bleeding it scabs over, then heals into a scar")]
    [SerializeField] private float smallCutClotTime = 20f;
    [Tooltip("Arterial blood is bright red (full of oxygen), venous blood darker")]
    [SerializeField] private Color arterialBlood = new Color(0.75f, 0.05f, 0.06f);
    [SerializeField] private Color venousBlood = new Color(0.33f, 0.02f, 0.05f);

    [Header("Breathing")]
    [Tooltip("Breaths a minute, resting and flat out (real: about 14 and 45). Blood loss, a damaged lung and broken ribs make it faster and shallower")]
    [SerializeField] private Vector2 breathRate = new Vector2(14f, 45f);
    [Tooltip("A blow to the stomach this hard knocks the wind out of him")]
    [SerializeField] private float windDamage = 8f;
    [Tooltip("Seconds he's doubled over gasping: light blow, very hard blow")]
    [SerializeField] private Vector2 windTime = new Vector2(2.5f, 6f);

    [Header("Tendons")]
    [Tooltip("Chance a cut at the back of the ankle (Achilles), across the wrist, or just above or below the kneecap cuts the tendon: " +
             "the foot or hand hangs limp, or the knee gives way. Cut tendons don't heal by themselves")]
    [SerializeField, Range(0f, 1f)] private float tendonChance = 0.6f;

    [Header("Food and energy")]
    [Tooltip("Minutes from fully fed to empty while resting. Hard effort and healing burn it faster")]
    [SerializeField] private float energyMinutes = 60f;
    [Tooltip("Below this % he's hungry: weaker, slower, less breath, slower recovery. At 0 he's starving and slowly loses health")]
    [SerializeField, Range(0f, 100f)] private float hungryBelow = 40f;
    [SerializeField] private float starvingDamage = 0.05f;
    [Tooltip("How fed he is when he spawns: a random % between these")]
    [SerializeField] private Vector2 startEnergy = new Vector2(60f, 100f);

    [Header("Healing")]
    [Tooltip("Health he gets back per second while nothing is bleeding, he has enough blood and he isn't starving")]
    [SerializeField] private float naturalHealing = 0.08f;
    [Tooltip("Seconds for a wounded body part to work properly again (once it's stopped bleeding)")]
    [SerializeField] private float woundHealTime = 300f;

    [Header("Dismemberment and gibs")]
    [Tooltip("A limb only comes off when the flesh and bone all around its joint have been destroyed")]
    [SerializeField] private bool dismemberment = true;
    [Tooltip("Share of the flesh around a joint that has to be gone before the limb falls off")]
    [SerializeField, Range(0.5f, 1f)] private float severWhenCut = 0.8f;
    [Tooltip("A joint that's at least this cut through can also be ripped off by a hard pull")]
    [SerializeField, Range(0.3f, 1f)] private float tearWhenCut = 0.55f;
    [Tooltip("Pulling force that rips a mostly-cut limb off (less the more it's cut)")]
    [SerializeField] private float tearForce = 6000f;
    [Tooltip("Body parts can be blown apart into meat by point-blank explosions")]
    [SerializeField] private bool gibs = true;
    [Tooltip("Damage to one body part in a single blast that blows it apart")]
    [SerializeField] private float gibBlastDamage = 150f;
    [Tooltip("A torn-off limb bursts into blood and meat when this little of it is left, or after this much damage")]
    [SerializeField, Range(0f, 1f)] private float limbBurstLeft = 0.45f;
    [SerializeField] private float limbBurstDamage = 150f;

    [Header("After death")]
    [Tooltip("Hours of play from death to a dry skeleton (18 = 18 hours). Real decomposition takes weeks; here every stage happens in the same order: " +
             "pale and waxy, blood settling to the lowest side, stiffening, green discolouration and marbling, bloating and purge, " +
             "active decay with maggots and flies, advanced decay, then bones. After that it stops updating")]
    [SerializeField] private float decompositionHours = 18f;
    private float decompositionTime => Mathf.Max(0.001f, decompositionHours) * 3600f;
    [Tooltip("How much a corpse still bleeds compared to a living body. 0.1 = a tenth")]
    [SerializeField, Range(0f, 1f)] private float corpseBlood = 0.08f;
    [Tooltip("Like a real body: completely limp at death, rigor mortis sets in later, peaks, then passes and he goes limp again. " +
             "Shares of Decomposition Time: when it starts, when it's strongest, when it's gone (real: 2-6 hours, about 12, 1.5-2 days)")]
    [SerializeField] private Vector3 rigorTimes = new Vector3(0.006f, 0.024f, 0.08f);
    [Tooltip("How stiff rigor makes him at its strongest. 0 = never stiffens, 1 = locked solid")]
    [SerializeField, Range(0f, 1f)] private float rigorStrength = 0.55f;
    [Tooltip("Joint friction of a dead body: limbs are heavy and flop, then come to rest. Higher = settles sooner, lower = floppier")]
    [SerializeField, Range(0f, 5f)] private float corpseDamping = 0.6f;
    [Tooltip("How much each joint can still bend at full rigor, in degrees")]
    [SerializeField] private float stiffSlack = 2f;
    [Tooltip("Most flies around a corpse at once")]
    [SerializeField] private int maxFlies = 14;
    [Tooltip("Air temperature, °C. A body cools toward it after death")]
    [SerializeField] private float ambientTemperature = 20f;

    [Header("Debug")]
    [Tooltip("Show his health and stats on screen while playing. Press H to log them to the Console")]
    [SerializeField] private bool showHealthDebug = true;

    public float Health { get; private set; }
    // The mouse is holding him (dragging him around)
    public bool MouseHeld => builder != null && builder.MouseHeld;
    public bool IsRagdoll => state != State.Normal;
    public bool IsDead => Health <= 0f;
    public StickmanBlood Blood => blood;
    // For the camera: smooth (interpolated) position, velocity, and whether he's standing on something
    // For the camera: a smoothed body position and velocity. A physics body bobs and shudders a little every step; following
    // that directly shook the whole screen, which made him look like he was jittering
    public Vector2 SmoothPosition => parts.Count == 0 ? (Vector2)transform.position : camReady ? camPos : (Vector2)parts[torso].rb.transform.position;
    public Vector2 Velocity => parts.Count == 0 ? Vector2.zero : motionReady ? camVelSmooth : parts[torso].rb.linearVelocity;
    public bool IsGrounded => state != State.Ragdoll && grounded;

    // 0 = healthy, 1 = on the brink of death
    public float Injury
    {
        get
        {
            float hp = maxHealth > 0f ? Health / maxHealth : 0f;
            return Mathf.Pow(Mathf.InverseLerp(injuryBegins, 0f, hp), injuryShape);
        }
    }
    // Full health = above normal (1 + bonus), near death = the "Near Death" value
    private float Hurt(float nearDeath) => Mathf.Lerp(1f, nearDeath, Injury);

    // ================= Real-world scale and skills =================
    private static float UPM => WorldCoordinates.UnitsPerMeter;
    private float GravityU => gravityMs * UPM;
    private float WalkU => walkSpeedMs * UPM;
    private float SprintU => Mathf.Lerp(sprintSpeedMs.x, sprintSpeedMs.y, Sk(Skills.Id.Sprinting)) * UPM;
    private float JumpVel(float heightM) => Mathf.Sqrt(2f * GravityU * Mathf.Max(0f, heightM) * UPM);
    private Skills skills;
    public Skills SkillSet => skills;
    private float Sk(Skills.Id id) => skills != null ? skills.Amount(id) : 0f;
    private void Train(Skills.Id id, float amount) { if (skills != null && !IsDead) skills.Practice(id, amount); }

    // ================= Stamina =================
    // Two layers, like real energy systems:
    //   Breath (the bar): the quick-burn energy for sprints, jumps and climbs. Drains fast, comes back in seconds.
    //   Fatigue: the slow wear of a long day. Every effort adds a little, and it lowers how full the bar can get.
    //   It only wears off over minutes of taking it easy.
    public float Stamina { get; private set; } = -1f;        // breath
    public float Fatigue { get; private set; }               // 0..Max Fatigue, in %
    public bool Winded { get; private set; }
    public float MaxStamina => breathMax * (1f + 0.8f * Sk(Skills.Id.Endurance));
    public float StaminaCap => MaxStamina * (1f - Fatigue / 100f) * (1f - 0.5f * lungDamage) * (1f - 0.35f * Hunger);
    private float staminaWait, adrenalineT;

    // Uses breath; returns how much of it was actually there (0..1), so an exhausted jump is a weak jump
    private float Spend(float amount)
    {
        if (amount <= 0f) return 1f;
        float k = Sk(Skills.Id.Endurance);
        amount *= 1f - 0.3f * k;                                  // trained: more efficient
        if (Stamina < 0f) Stamina = StaminaCap;
        float have = Mathf.Clamp01(Stamina / amount);
        Stamina = Mathf.Max(0f, Stamina - amount);
        Fatigue = Mathf.Min(maxFatigue, Fatigue + amount * fatiguePerBreath * (1f - 0.5f * k));
        staminaWait = recoveryDelay;
        Train(Skills.Id.Endurance, amount * 0.1f);
        if (Stamina <= 0.01f && !Winded) { Winded = true; LogHealth("out of breath"); }
        return have;
    }

    // 1 = fresh, down to Exhausted Power with no breath left. Fades in gently below Tired Below
    private float Tired => Mathf.Lerp(exhaustedPower, 1f, Mathf.InverseLerp(0f, tiredBelow * Mathf.Max(1f, StaminaCap), Stamina));

    private void StaminaStep(float dt)
    {
        if (Stamina < 0f) Stamina = StaminaCap;
        if (windT > 0f) { windT -= dt; staminaWait = Mathf.Max(staminaWait, 0.1f); }    // can't get a breath in yet
        float k = Sk(Skills.Id.Endurance);
        adrenalineT -= dt;

        // How well he can recover right now depends on what he's doing
        float speed = state == State.Normal ? Mathf.Abs(comVel.x) : 0f;
        float activity;
        if (state == State.Ragdoll) activity = IsDead ? 0f : 0.7f;           // lying there catching his breath
        else if (state == State.GettingUp) activity = 0.2f;
        else if (!grounded) activity = 0f;
        else if (speed < WalkU * 0.3f) activity = 1f;                          // standing still
        else if (speed <= WalkU * 1.2f) activity = walkingRecovery;          // walking
        else activity = 0.15f;                                                 // jogging

        if (staminaWait > 0f) staminaWait -= dt;
        else if (activity > 0f)
        {
            float rate = activity * (1f + 0.6f * k) * Hurt(everythingElseNearDeath) * BloodFactor * (adrenalineT > 0f ? 2f : 1f)
                         * (1f - 0.6f * lungDamage) * (RibsBroken ? 0.75f : 1f) * (1f - 0.4f * Hunger);   // a damaged lung, broken ribs, hunger
            float cap = StaminaCap;
            // Comes back fast at first, then slower as he gets close to full (like real breathing)
            float t = 1f - Mathf.Exp(-0.693f / Mathf.Max(0.1f, breathHalfLife) * rate * dt);
            Stamina = Mathf.Min(cap, Stamina + (cap - Stamina) * t + 1.5f * rate * dt);
        }
        if (Stamina > StaminaCap) Stamina = Mathf.MoveTowards(Stamina, StaminaCap, 20f * dt);

        // Fatigue only wears off while he's breathing easy
        if (Stamina >= StaminaCap * 0.9f && activity >= walkingRecovery)
            Fatigue = Mathf.Max(0f, Fatigue - fatigueRecovery * activity * (1f + 0.5f * k) * dt);

        if (Winded && Stamina >= windedUntil * StaminaCap) Winded = false;
    }

    // ================= Read by the Skill Stats inspector =================
    public float MaxHealth => maxHealth;
    public void SetHealth(float hp) { Health = Mathf.Clamp(hp, 0f, maxHealth); }
    public void SetBreath(float breath) { Stamina = Mathf.Clamp(breath, 0f, StaminaCap); }
    public void SetFatigue(float pct) { Fatigue = Mathf.Clamp(pct, 0f, maxFatigue); }
    public float JumpHeightNowM => Mathf.Lerp(jumpHeightM.x, jumpHeightM.y, Sk(Skills.Id.Jumping)) * Hurt(jumpNearDeath) * LegFactor()
                                   * LegJump(LegsSupport) * Tired * (1f - 0.3f * Hunger);
    public float SprintSpeedNowMs => SprintU / UPM * Hurt(speedNearDeath) * LegFactor() * LegSpeed(LegsSupport) * Tired * (1f - 0.25f * Hunger);
    public string BrokenList
    {
        get
        {
            string list = "";
            foreach (Part p in parts) if (p.broken) list += (list.Length > 0 ? ", " : "") + p.key;
            return list.Length > 0 ? list : "none";
        }
    }

    // What a skill does for him right now, in plain words
    public string SkillEffect(Skills.Id id)
    {
        float k = Sk(id);
        switch (id)
        {
            case Skills.Id.TicTac:
                return $"{Mathf.Lerp(ticTacChance.x, ticTacChance.y, 1f - (1f - k) * (1f - k)) * 100f:0}% success, +{Mathf.Lerp(ticTacHeightM.x, ticTacHeightM.y, k) * 100f:0} cm";
            case Skills.Id.SafetyRoll:
                return $"{Mathf.Lerp(rollChance.x, rollChance.y, k) * 100f:0}% success, takes {Mathf.Lerp(rollAbsorb.x, rollAbsorb.y, k) * 100f:0}% off";
            case Skills.Id.Sprinting:
                return $"top speed {Mathf.Lerp(sprintSpeedMs.x, sprintSpeedMs.y, k):0.0} m/s, build-up {Mathf.Lerp(sprintAccelMs.x, sprintAccelMs.y, k):0.0} m/s²";
            case Skills.Id.Jumping: return $"jump {Mathf.Lerp(jumpHeightM.x, jumpHeightM.y, k) * 100f:0} cm";
            case Skills.Id.Endurance:
                return $"breath {MaxStamina:0}, {sprintSeconds * (1f + 0.8f * k) / (1f - 0.3f * k):0} s sprint, recovery x{1f + 0.6f * k:0.0}";
            case Skills.Id.Toughness: return $"{35f * k:0}% less damage";
            case Skills.Id.Clotting: return $"{50f * k:0}% less bleeding, clots x{1f + 1.5f * k:0.0} faster";
            case Skills.Id.IronBones: return $"{70f * k:0}% fewer fractures, {35f * k:0}% softer falls";
            case Skills.Id.PainTolerance: return $"drops from hits over {staggerDamage * (1f + k):0} damage";
            case Skills.Id.HardHead: return $"knocked out by head hits over {knockoutDamage * (1f + 1.5f * k):0}";
            case Skills.Id.Balance: return $"balance x{0.6f + 0.8f * k:0.00}";
            case Skills.Id.CatchYourself: return $"bracing reflexes x{0.5f + 0.8f * k:0.00}";
            case Skills.Id.QuickRecovery: return $"get-up speed x{0.8f + 0.5f * k:0.00}";
            case Skills.Id.KipUp: return k <= 0f ? "can't kip up yet" : $"{kipUpChanceMax * k * 100f:0}% kip-up off his back";
            default: return "";
        }
    }

    // Getting hurt floods him with adrenaline: a burst of breath and faster recovery for a few seconds
    private void Adrenaline(float dealt)
    {
        if (IsDead || dealt < 3f || Stamina < 0f) return;
        Stamina = Mathf.Min(StaminaCap, Stamina + dealt * adrenaline.x);
        adrenalineT = adrenaline.y;
    }

    private void LogHealth(string why)
    {
        Debug.Log($"[{name}] HP {Health:0}/{maxHealth:0} ({why}). " +
                  $"Speed {Hurt(speedNearDeath) * 100f:0}%, jump {Hurt(jumpNearDeath) * 100f:0}%, get-up {Hurt(getUpNearDeath) * 100f:0}%", this);
    }

    // ================= Being hit by the world =================
    private static readonly List<StickmanController> instances = new List<StickmanController>();
    public static IReadOnlyList<StickmanController> All => instances;
    // The one you play as (the first player-controlled stickman)
    public static StickmanController Player
    {
        get
        {
            foreach (StickmanController s in instances) if (s != null && s.playerControlled) return s;
            return null;
        }
    }
    public bool IsPlayer => playerControlled;
    public int Team => team;
    public bool FacingRight => facingRight;
    public bool IsDown => state != State.Normal;                  // knocked down, ragdolling or getting up

    public bool IsStanding => state == State.Normal;
    public bool IsGettingUp => state == State.GettingUp;

    // ================= Gore testing (used by GoreTester) =================
    public string PartNameAt(Vector2 point) => parts.Count > 0 ? Nearest(point).key : "";

    // A wound right here, without knocking him over
    public void TestWound(Vector2 point, float damage)
    {
        if (parts.Count == 0) return;
        Part p = Nearest(point);
        float bs = BloodScale;
        float dealt = Wound(p, damage, point, true);
        if (BloodSystem.Instance != null && dealt > 0f) BloodSystem.Instance.Spray(point, Vector2.up, dealt / 40f * bs, Vector2.zero, 70f);
    }

    // Tear off the limb nearest this point (the torso and pelvis can't come off this way)
    public void TestSever(Vector2 point)
    {
        if (parts.Count == 0) return;
        Part p = Nearest(point);
        if (p.hinge == null || p.key == "Pelvis") return;
        Sever(p, point);
    }

    // Blow apart the part nearest this point
    public void TestGib(Vector2 point)
    {
        if (parts.Count == 0) return;
        GibPart(Nearest(point), point, 5f);
    }

    // Tear the belly open (the front of the lower torso) until the guts come out
    public void TestDisembowel()
    {
        if (parts.Count == 0 || blood == null) return;
        Part belly = parts[torso];
        Vector2 at = blood.UVToWorld(belly.rb, new Vector2(0.66f, 0.3f));
        bool before = gutsOut;
        gutsOut = false;
        for (int k = 0; k < 3; k++) Wound(belly, 45f, at + Random.insideUnitCircle * 0.04f, true);
        if (!gutsOut) SpillGuts(belly.rb, at);                       // always show them, even if this hit didn't reach them
        gutsOut |= before;
        if (BloodSystem.Instance != null) BloodSystem.Instance.Spray(at, Vector2.up, 0.6f * BloodScale, Vector2.zero, 60f);
    }

    // ================= Multiplayer (used by NetworkStickman) =================
    // Your own stickman runs normally. Everyone else's is a PUPPET on your screen: no physics or simulation of its own,
    // its body is just placed where its owner says it is.
    public bool IsReady => parts.Count > 0 && motionReady;
    public bool IsPuppet { get; private set; }
    public int PartCount => parts.Count;

    public void SetControl(bool player) => playerControlled = player;

    public void SetPuppet(bool on)
    {
        IsPuppet = on;
        if (!on || !IsReady) return;
        playerControlled = false;
        foreach (Part p in parts)
        {
            p.rb.bodyType = RigidbodyType2D.Kinematic;
            p.rb.interpolation = RigidbodyInterpolation2D.None;     // we place it ourselves, smoothly
            p.rb.linearVelocity = Vector2.zero;
            p.rb.angularVelocity = 0f;
        }
        if (builder != null) builder.enabled = false;               // no mouse dragging someone else's body
    }

    // Put him somewhere (spawning). Only on his owner's machine
    // Put him somewhere (spawning), standing. Only on his owner's machine
    public void Teleport(Vector2 position)
    {
        if (!IsReady) return;
        Vector2 shift = position - parts[torso].rb.position;
        foreach (Part p in parts)
        {
            if (p.severed || p.gibbed) continue;
            p.rb.position += shift;
            p.rb.transform.position += (Vector3)shift;
            p.rb.linearVelocity = Vector2.zero;
            p.rb.angularVelocity = 0f;
        }
        state = State.Normal;
        gait = Gait.Start;
        vCmd = 0f;
        wasAirborne = false;
        maxFallSpeed = 0f;
    }

    // His body right now, for sending: every part's position and angle, which way he faces, which parts are visible
    public void GetPose(Vector2[] pos, float[] rot, out bool facing, out int visible)
    {
        visible = 0;
        for (int i = 0; i < parts.Count && i < pos.Length; i++)
        {
            pos[i] = parts[i].rb.position;
            rot[i] = parts[i].rb.rotation;
            if (parts[i].sr.enabled) visible |= 1 << i;
        }
        facing = facingRight;
    }

    // A puppet takes the pose it was sent
    public void ApplyPose(Vector2[] pos, float[] rot, bool facing, int visible)
    {
        for (int i = 0; i < parts.Count && i < pos.Length; i++)
        {
            Part p = parts[i];
            p.rb.transform.SetPositionAndRotation(pos[i], Quaternion.Euler(0f, 0f, rot[i]));
            p.rb.position = pos[i];
            p.rb.rotation = rot[i];
            bool show = (visible & (1 << i)) != 0;
            if (p.sr.enabled != show) p.sr.enabled = show;
            if (p.col != null && p.col.enabled != show) p.col.enabled = show;
            p.sr.flipX = !facing;
        }
        facingRight = facing;
    }

    public bool CanStandUp => CanStand;                            // false with a leg missing or both broken: a crawler

    // Keep him on the ground for a while. Limp = lies still like a corpse (playing dead, feeding)
    public void HoldDown(float seconds, Vector2 push = default, bool limp = false)
    {
        if (parts.Count == 0) return;
        if (state != State.Ragdoll) GoRagdoll(push, limp ? 0f : 0.2f, parts[torso].rb.position);
        holdDownT = Mathf.Max(holdDownT, seconds);
        if (limp) knockout = Mathf.Max(knockout, seconds);
    }
    public void ReleaseDown() { holdDownT = 0f; knockout = 0f; }
    public bool HeldDown => holdDownT > 0f || knockout > 0f;

    // Leans over a low wall and topples over it, landing on the other side
    public void TumbleOver(float dir)
    {
        if (state != State.Normal || parts.Count == 0) return;
        GoRagdoll(new Vector2(dir * 1.6f, 3.9f) * UPM, 0.1f, parts[torso].rb.position + Vector2.up * 0.3f);
        parts[torso].rb.angularVelocity -= dir * 260f;
    }

    public bool Grounded => state == State.Normal && grounded;
    // The ground under his feet (between his ankles, at the sole of his lowest foot)
    public Vector2 FeetPosition => !motionReady ? (Vector2)transform.position
        : new Vector2((Ankle("_Front").x + Ankle("_Back").x) * 0.5f, LowestFoot());

    // ----- For AI (or any other script) driving a stickman that isn't player controlled -----
    public void SetInput(float move, bool sprint, bool roll = false)
    {
        if (playerControlled) return;
        moveInput = Mathf.Clamp(move, -1f, 1f);
        sprintHeld = sprint;
        rollHeld = roll;
    }
    public void PressJump() { if (!playerControlled && state == State.Normal && !IsDead) jumpBuffer = 0.12f; }
    public void Face(bool right) { if (state == State.Normal && rollT < 0f) SetFacing(right); }
    private void OnEnable() => instances.Add(this);
    private void OnDisable() => instances.Remove(this);

    // Which stickman (if any) a collider belongs to: one of his body parts or his invisible mover
    public static StickmanController FromCollider(Collider2D c)
    {
        if (c == null) return null;
        foreach (StickmanController s in instances)
        {
            if (s == null) continue;
            if (c.transform.IsChildOf(s.transform)) return s.IsSeveredCollider(c) ? null : s;
        }
        return null;
    }

    // Steady damage from something heavy sitting on him. Knocks him down if he's standing.
    private float crushLogNext, crushBloodNext;
    public void Crush(float damage, Vector2 point)
    {
        if (damage <= 0f || parts.Count == 0) return;
        if (!IsDead)
        {
            Wound(Nearest(point), damage, point, false);
            if (Time.time > crushLogNext) { LogHealth(IsDead ? "crushed to death" : "being crushed"); crushLogNext = Time.time + 0.5f; }
        }
        if (Time.time > crushBloodNext)
        {
            if (BloodSystem.Instance != null && Random.value < BloodScale * 2f) BloodSystem.Instance.Spray(point, Vector2.up, 0.15f * BloodScale, Vector2.zero, 70f);
            if (blood != null)
            {
                Part under = Nearest(point);
                under.bleed = Mathf.Min(1f, under.bleed + blood.Damage(under.rb, point, 8f) * 0.035f);
            }
            crushBloodNext = Time.time + 0.25f;
        }
        if (state != State.Ragdoll) GoRagdoll(Vector2.down * 2f, 0f, point);
        else if (IsDead) consciousness = 0f;
    }

    // A bandage: the bleeding mostly stops (strength 1 = completely)
    public void Bandage(float strength)
    {
        if (IsDead) return;
        foreach (Part p in parts) p.bleed *= 1f - Mathf.Clamp01(strength);
        LogHealth("bandaged");
    }

    // Heal him (for health pickups etc.)
    public void Heal(float amount)
    {
        if (amount <= 0f || IsDead) return;
        Health = Mathf.Min(maxHealth, Health + amount);
        float k = Mathf.Clamp01(1f - amount / Mathf.Max(1f, maxHealth));
        foreach (Part p in parts) { p.wound *= k; p.bleed *= k; }
        LogHealth($"healed {amount:0}");
    }
    public Vector2 Position => parts.Count == 0 ? (Vector2)transform.position : parts[torso].rb.position;

    private enum State { Normal, Ragdoll, GettingUp }
    private static readonly string[] Sides = { "_Front", "_Back" };

    // ================= Data =================
    private class Part
    {
        public string key;
        public Rigidbody2D rb;
        public Collider2D col;
        public SpriteRenderer sr;
        public HingeJoint2D hinge;
        public int parent = -1;
        public Vector2 anchor, connectedAnchor;  // as built, facing right
        public float lo = -180f, hi = 180f;      // limits, + = swing forward
        public bool circle, horizontal;          // collider shape
        public float halfLen, radius;
        public Vector2 offset;
        public Vector2 posR; public float angR;  // pose in facing-right space, relative to torso
        public Vector2 lastPos, vel; public float lastRot, angVel;
        public float mass;
        public float dmgMult = 1f, wound, bleed, dripT, lastImpact = -1f; // injuries to this part
        public bool limb, broken;                                           // arms and legs can break (and the ribs, pelvis and skull)
        public float artery, internalBleed;                                 // a cut artery (0..1); bleeding inside from a broken bone
        public string arteryName;
        public bool tendonCut, clotted;                                     // hand/foot limp or knee gone; its bleeding has scabbed over
        public Vector2 kinkShift;                                           // how far this joint moved because the bone above it is bent
        public float brokenTime;
        public bool severed, gibbed;                                        // torn off / blown apart
        public float jointHP, maxJointHP, severTime, limbDamage;            // limbDamage: punishment a torn-off limb has taken
        public SavedJoint saved;                                            // to put it back on revive
        public Spring spring;                    // normal mode follow-through (null = exact)
        public Spring getUpSpring;
        public float motorSign = -1f, signVotes, lastRel, lastJA;
        public bool signLocked, signSeen;
        public string bone;                      // "Thigh", "Head"... (the key without the side)            // which way Unity counts this joint (checked while he moves)
    }

    private class SavedJoint
    {
        public Vector2 anchor, connectedAnchor;
        public JointAngleLimits2D limits;
        public bool useLimits, useMotor, facingRight;
        public JointMotor2D motor;
    }

    private class Spring
    {
        public float freq, damp, x, v;
        public bool started;
        public Spring(float f, float z) { freq = f; damp = z; }
        public void Reset(float value) { x = value; v = 0f; started = true; }
        public float Step(float target, float dt)
        {
            if (float.IsNaN(target) || float.IsInfinity(target)) target = started ? x : 0f;
            if (!started || float.IsNaN(x) || float.IsNaN(v)) { Reset(target); return x; }
            float w = 2f * Mathf.PI * freq;
            v += (w * w * Mathf.DeltaAngle(x, target) - 2f * damp * w * v) * dt;
            x += v * dt;
            return x;
        }
    }


    private readonly List<Part> parts = new List<Part>();
    private readonly List<int> order = new List<int>();
    private readonly Dictionary<string, int> keyIndex = new Dictionary<string, int>();
    private readonly ContactPoint2D[] contacts = new ContactPoint2D[16];
    private int torso;


    private readonly List<Collider2D> myColliders = new List<Collider2D>();

    private float consciousness;
    private ContactFilter2D groundFilter;

    private State state = State.Normal;
    private bool facingRight = true, hingesFacingRight = true, skipVelocity = true;
    private bool grounded, wasGrounded, sprintHeld, rollHeld, wallJumpUsed, accelerating, skidding;
    private float rollT = -1f;
    private float holdDownT;
    private const float BreakSlack = 35f; // a broken joint bends this much further than it should
    private float knockout, impactLogNext;
    private float rotAge, rotTick, stillTime, rotStart;
    private float[] deathPose;
    private RagdollBuilder builder;
    private float BloodScale => IsDead ? corpseBlood * CorpseWet : 1f; // a dead heart doesn't pump
    // How much liquid blood a body still has: all of it alive. In a corpse it settles, thickens and drains away,
    // gone by active decay. A skeleton has none at all
    private float CorpseWet => IsDead ? 1f - Smooth((RotAmount - 0.04f) / 0.36f) : 1f;
    private float LimbAge(Part p) => p.severed ? (Time.time - p.severTime) / Mathf.Max(1f, decompositionTime) : 0f;
    private float Wet(Part p) => Mathf.Min(CorpseWet, 1f - Smooth((LimbAge(p) - 0.04f) / 0.36f));
    // Soft insides (guts, organs) liquefy in active decay: after that there's nothing left to spill
    private bool Liquefied => IsDead && RotAmount > 0.35f;
    // How strong a corpse's joints still are: the ligaments and tendons rot, until the tiniest bit of tissue is all
    // that holds a skeleton together. Fully decomposed, nothing does (see FallApart)
    private float JointHold => IsDead ? Mathf.Lerp(0.03f, 1f, 1f - Smooth((RotAmount - 0.15f) / 0.6f)) : 1f;
    private bool fellApart;
    private bool rotDone;
    private JointAngleLimits2D[] deathLimits;
    private bool[] deathHadJoint;
    private float[] deathDamping;
    private RigidbodyInterpolation2D[] deathInterp;
    private CollisionDetectionMode2D[] deathCollision;
    public float RotAmount => decompositionTime > 0f ? Mathf.Clamp01(rotAge / decompositionTime) : 1f;
    private CorpseFlies flies;
    // Where a corpse is in decomposition, in the stages forensic scientists use
    public string DecompositionStage
    {
        get
        {
            float t = RotAmount;
            return t < 0.1f ? "fresh" : t < 0.3f ? "bloat" : t < 0.6f ? "active decay" : t < 0.85f ? "advanced decay" : "skeletal";
        }
    }
    // Body temperature: 37 °C alive; a corpse cools toward the air around it
    public float BodyTemperature => IsDead ? Mathf.Lerp(ambientTemperature, 37f, Mathf.Exp(-RotAmount / 0.02f)) : 37f;
    private StickmanBlood blood;
    private readonly Dictionary<Rigidbody2D, int> partOf = new Dictionary<Rigidbody2D, int>();
    private static readonly string[] LegBones = { "Thigh", "Shin", "Foot" };
    private static readonly string[] ArmBones = { "UpperArm", "LowerArm", "Hand" };
    private int wallSide, lastWallSide;
    private float moveInput, jumpBuffer, coyote, wallCoyote, lockTimer, lastFallSpeed, lastVx;
    private float phase, squash, wallJumpT = -1f;
    private float ragdollTimer, settleTimer;

    // getting up
    private float seqT, groundY, getUpX, wallLeft, wallRight;

    // ================= Setup =================
    private void Start()
    {
        Health = maxHealth;
        LogHealth("start");
        builder = GetComponent<RagdollBuilder>();
        skills = GetComponent<Skills>();
        if (skills == null) skills = gameObject.AddComponent<Skills>();
        blood = GetComponent<StickmanBlood>();
        if (blood == null) blood = gameObject.AddComponent<StickmanBlood>();
        blood.GutsSpilled += SpillGuts;

        var index = new Dictionary<Rigidbody2D, int>();
        foreach (Rigidbody2D rb in GetComponentsInChildren<Rigidbody2D>())
        {
            index[rb] = parts.Count;
            var p = new Part { key = KeyOf(rb.name), rb = rb, col = rb.GetComponent<Collider2D>(), mass = rb.mass, sr = rb.GetComponent<SpriteRenderer>(), hinge = rb.GetComponent<HingeJoint2D>() };
            keyIndex[p.key] = parts.Count;

            CircleCollider2D cc = rb.GetComponent<CircleCollider2D>();
            CapsuleCollider2D cap = rb.GetComponent<CapsuleCollider2D>();
            if (cc != null) { p.circle = true; p.radius = cc.radius; p.offset = cc.offset; }
            else if (cap != null)
            {
                p.horizontal = cap.direction == CapsuleDirection2D.Horizontal;
                float along = p.horizontal ? cap.size.x : cap.size.y;
                float across = p.horizontal ? cap.size.y : cap.size.x;
                p.radius = across * 0.5f;
                p.halfLen = Mathf.Max(0f, along * 0.5f - p.radius);
                p.offset = cap.offset;
            }

            string b = p.key.Split('_')[0];
            p.bone = b;
            if (b == "Head") p.spring = new Spring(4f, .6f);
            else if (b == "Hand") p.spring = new Spring(3.2f, .35f);
            else if (b == "UpperArm" || b == "LowerArm") p.spring = new Spring(5.5f, .55f);
            p.getUpSpring = new Spring(7f, .72f);
            p.dmgMult = DamageMultiplier(b);
            p.maxJointHP = p.jointHP = JointStrength(b);
            p.limb = b == "UpperArm" || b == "LowerArm" || b == "Hand" || b == "Thigh" || b == "Shin" || b == "Foot";
            partOf[rb] = parts.Count;
            StickmanBodyPart relay = rb.GetComponent<StickmanBodyPart>();
            if (relay == null) relay = rb.gameObject.AddComponent<StickmanBodyPart>();
            relay.owner = this;
            parts.Add(p);
        }

        foreach (Part p in parts)
        {
            if (p.hinge == null || p.hinge.connectedBody == null) continue;
            p.parent = index[p.hinge.connectedBody];
            p.anchor = p.hinge.anchor;
            p.connectedAnchor = p.hinge.connectedAnchor;
            float give = builder != null ? builder.GiveFor(p.rb.name) : 0f;   // the hinge stops a little past the real limit
            p.lo = -p.hinge.limits.max + give; // RagdollBuilder stores limits flipped
            p.hi = -p.hinge.limits.min - give;
        }
        torso = parts.FindIndex(p => p.parent < 0);

        // Parents before children
        var added = new bool[parts.Count];
        bool progress = true;
        while (order.Count < parts.Count && progress)
        {
            progress = false;
            for (int i = 0; i < parts.Count; i++)
            {
                if (added[i] || (parts[i].parent >= 0 && !added[parts[i].parent])) continue;
                order.Add(i); added[i] = true; progress = true;
            }
        }

        // Stickmen never physically touch each other: they pass through .
        foreach (Collider2D c in GetComponentsInChildren<Collider2D>()) myColliders.Add(c);
        foreach (StickmanController o in instances)
        {
            if (o == null || o == this) continue;
            foreach (Collider2D a in myColliders)
                foreach (Collider2D b in o.myColliders)
                    if (a != null && b != null) Physics2D.IgnoreCollision(a, b, true);
        }

        groundFilter = new ContactFilter2D();
        groundFilter.NoFilter();
        groundFilter.useTriggers = false;
        MotionSetup();
    }


    private Part P(string key) => parts[keyIndex[key]];

    private static string KeyOf(string n)
    {
        string[] s = n.Split('_');
        if (s.Length > 1 && (s[1] == "Front" || s[1] == "Back")) return s[0] + "_" + s[1];
        return s[0];
    }

    private static void SetKinematic(Part p)
    {
        if (p.severed) return;                      // a torn-off limb is just loose physics now
        p.rb.bodyType = RigidbodyType2D.Kinematic;
        p.rb.linearVelocity = Vector2.zero;
        p.rb.angularVelocity = 0f;
    }

    // ================= Public =================
    // Call this from enemies, bullets, explosions, etc.
    public void TakeHit(Vector2 knockback, float damage) => TakeHit(knockback, damage, parts[torso].rb.position);

    // Same, but blood comes out where the hit landed
    // The damage is scaled by WHERE it lands: a head hit hurts far more than a hand hit.
    public void TakeHit(Vector2 knockback, float damage, Vector2 hitPoint) => TakeHit(knockback, damage, hitPoint, null);

    // Somebody hit somebody (victim, attacker or null, damage)
    public static event System.Action<StickmanController, StickmanController, float> Hit;   // victim, attacker (or null), damage

    // Same, with who did it
    public void TakeHit(Vector2 knockback, float damage, Vector2 hitPoint, StickmanController attacker)
    {
        Part hit = Nearest(hitPoint);
        float bloodScale = BloodScale;          // the killing blow still bleeds like a living body
        float dealt = Wound(hit, damage, hitPoint, true);
        LogHealth(IsDead ? $"{hit.key} took {dealt:0} damage, DEAD" : $"{hit.key} took {dealt:0} damage");

        // Blood sprays the way the hit pushes him; a hit with no push (hard landing) bursts outward
        if (BloodSystem.Instance != null && dealt > 0f)
        {
            bool pushed = knockback.sqrMagnitude > 0.01f;
            Vector2 dir = pushed ? knockback.normalized : Vector2.up;
            BloodSystem.Instance.Spray(hitPoint, dir, dealt / 40f * bloodScale, parts[torso].vel, pushed ? 35f : 80f);
        }
        if (playerControlled) CameraFollow.Shake(Mathf.Clamp01(dealt / 60f) * 0.6f + knockback.magnitude * 0.01f);
        if (state == State.Normal && !IsDead && knockout <= 0f && Awareness(dealt) >= 1f && CanStand)
        {
            // A small hit: it shoves him for real, and his balance (stepping, arms out) decides if he stays up
            ApplyHit(knockback, hitPoint);
            stumbleT = 0f;
            gait = Gait.Start;
        }
        else GoRagdoll(knockback, Awareness(dealt), hitPoint);
        Hit?.Invoke(this, attacker, dealt);
    }

    // Small hits leave him fighting to stay up; big hits knock the fight out of him
    private float Awareness(float dealt)
    {
        if (IsDead || knockout > 0f) return 0f;
        float stagger = staggerDamage * (1f + Sk(Skills.Id.PainTolerance)) * Hurt(everythingElseNearDeath);
        return dealt < stagger ? 1f : Mathf.Clamp01(1f - (dealt - stagger) / 40f);
    }

    // ================= Corpse rotting =================
    // The corpse stiffens over time (rigor mortis: joints lock in whatever pose he's in)
    // and his body discolours until he's completely rotted. Then it all stops, to save work.
    private void Rotting(float dt)
    {
        if (rotDone) return;
        if (deathLimits == null)
        {
            // Just died: remember how his joints were, so a revive can undo it
            deathLimits = new JointAngleLimits2D[parts.Count];
            deathHadJoint = new bool[parts.Count];
            deathDamping = new float[parts.Count];
            deathInterp = new RigidbodyInterpolation2D[parts.Count];
            deathCollision = new CollisionDetectionMode2D[parts.Count];
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i].hinge != null) { deathLimits[i] = parts[i].hinge.limits; deathHadJoint[i] = true; }
                deathDamping[i] = parts[i].rb.angularDamping;
                deathInterp[i] = parts[i].rb.interpolation;
                deathCollision[i] = parts[i].rb.collisionDetectionMode;
            }
            rotAge = 0f;
            if (blood != null) blood.Died();
            flies = GetComponent<CorpseFlies>();
            if (flies == null) flies = gameObject.AddComponent<CorpseFlies>();
            flies.Setup(parts[torso].rb, blood != null ? blood.PixelSize(parts[torso].rb) : 1f / 64f, maxFlies);
            rotStart = rotAge;
            rotTick = 0f;
            stillTime = 0f;
            deathPose = null;
            if (builder != null) builder.SoftJoints = false; // no muscle tone or ligament springs: nothing to twitch
            foreach (Part p in parts) p.rb.angularDamping = Mathf.Max(p.rb.angularDamping, corpseDamping); // dead weight: limbs flop, then settle
        }

        rotAge += dt;

        // Wait for the body to come to rest, then remember that pose: that's what he stiffens into
        if (deathPose == null)
        {
            bool still = true;
            foreach (Part p in parts)
                if (p.rb.linearVelocity.sqrMagnitude > 0.04f || Mathf.Abs(p.rb.angularVelocity) > 10f) { still = false; break; }
            stillTime = still ? stillTime + dt : 0f;
            if (stillTime < 0.5f && rotAge - rotStart < 4f) return;
            deathPose = new float[parts.Count];
            for (int i = 0; i < parts.Count; i++)
                if (parts[i].hinge != null) deathPose[i] = parts[i].hinge.jointAngle;
            if (blood != null) blood.SettleBlood();               // blood sinks into whatever side is lowest
        }

        rotTick -= dt;
        if (rotTick > 0f) return;
        rotTick = 1f;                           // slow process, once a second is plenty

        float sinceDeath = (rotAge - rotStart) / Mathf.Max(0.1f, decompositionTime);
        if (blood != null) blood.SetDecay(RotAmount);           // decomposition carries on the whole time
        if (flies != null) flies.SetAmount(Smooth(RotAmount / 0.04f) * (1f - Smooth((RotAmount - 0.6f) / 0.3f)));
        if (sinceDeath < rigorTimes.x)
        {
            // Still limp: keep track of how he's lying, so rigor sets in on the pose he's actually in by then
            for (int i = 0; i < parts.Count; i++) if (parts[i].hinge != null) deathPose[i] = parts[i].hinge.jointAngle;
            return;
        }
        float stiff = Rigor(sinceDeath) * rigorStrength;
        for (int i = 0; i < parts.Count; i++)
        {
            Part p = parts[i];
            if (p.hinge == null) continue;
            float a = p.hinge.jointAngle, pose = deathPose[i];
            JointAngleLimits2D o = deathLimits[i];
            // The range closes in on the pose he settled in, but never jumps past where the limb is now
            float lo = Mathf.Min(Mathf.Lerp(o.min, pose - stiffSlack, stiff), a);
            float hi = Mathf.Max(Mathf.Lerp(o.max, pose + stiffSlack, stiff), a);
            p.hinge.limits = new JointAngleLimits2D { min = lo, max = hi };
            p.rb.angularDamping = Mathf.Lerp(Mathf.Max(deathDamping[i], corpseDamping), 10f, stiff);
        }

        if (RotAmount >= 0.97f) FallApart();
        if (RotAmount >= 1f && (rotAge - rotStart) / Mathf.Max(0.1f, decompositionTime) >= rigorTimes.z)
        {
            rotDone = true;
            foreach (Part p in parts)
            {
                p.rb.interpolation = RigidbodyInterpolation2D.None;
                p.rb.collisionDetectionMode = CollisionDetectionMode2D.Discrete;
                p.bleed = 0f;
            }
            if (flies != null) flies.SetAmount(0f);
            Debug.Log("[Stickman] Only a skeleton left. Decomposition stopped.", this);
        }
    }

    // How far into rigor mortis he is (0..1) at this point after death (0..1 of Rot Duration): none, sets in, peaks, passes
    private float Rigor(float t)
    {
        float start = rigorTimes.x, peak = Mathf.Max(start + 0.01f, rigorTimes.y), end = Mathf.Max(peak + 0.01f, rigorTimes.z);
        if (t <= start || t >= end) return 0f;
        return t < peak ? Smooth((t - start) / (peak - start)) : 1f - Smooth((t - peak) / (end - peak));
    }

    // Fully decomposed: nothing holds the bones together any more. Every joint lets go and the skeleton collapses into loose bones
    private void FallApart()
    {
        if (fellApart) return;
        fellApart = true;
        foreach (Part q in parts)
        {
            if (q.hinge == null) continue;
            q.saved = new SavedJoint
            {
                anchor = q.hinge.anchor, connectedAnchor = q.hinge.connectedAnchor, limits = deathLimits != null && deathHadJoint[parts.IndexOf(q)] ? deathLimits[parts.IndexOf(q)] : q.hinge.limits,
                useLimits = q.hinge.useLimits, useMotor = q.hinge.useMotor, motor = q.hinge.motor, facingRight = hingesFacingRight,
            };
            Destroy(q.hinge);
            q.hinge = null;
            q.severed = true;
            q.severTime = Time.time - rotAge;
            q.bleed = 0f;
            if (q.rb.bodyType != RigidbodyType2D.Dynamic && !q.gibbed) q.rb.bodyType = RigidbodyType2D.Dynamic;
        }
        // Every bone now lands on and rolls off the others
        for (int i = 0; i < parts.Count; i++)
            for (int j = i + 1; j < parts.Count; j++)
                if (parts[i].col != null && parts[j].col != null && !parts[i].gibbed && !parts[j].gibbed)
                    Physics2D.IgnoreCollision(parts[i].col, parts[j].col, false);
        Debug.Log("[Stickman] Nothing holds his bones together any more: the skeleton falls apart.", this);
    }

    // A bone that's mostly been smashed away crumbles: whatever's left falls in dry fragments, and anything attached comes loose
    private void Crumble(Part p, Vector2 at)
    {
        if (p.gibbed) return;
        int pi = parts.IndexOf(p);
        foreach (Part c in parts) if (c.parent == pi && c.hinge != null) Sever(c, at, true);
        if (p.hinge != null) Sever(p, at, true);
        p.severed = true;
        BurstLimb(p, at);
    }

    private void UndoRot()
    {
        if (deathLimits != null)
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i].hinge != null && deathHadJoint[i]) parts[i].hinge.limits = deathLimits[i];
                parts[i].rb.angularDamping = deathDamping[i];
                parts[i].rb.interpolation = deathInterp[i];
                parts[i].rb.collisionDetectionMode = deathCollision[i];
            }
        deathLimits = null;
        deathPose = null;
        rotAge = 0f;
        if (flies != null) Destroy(flies);
        flies = null;
        fellApart = false;
        rotDone = false;
        if (builder != null) builder.SoftJoints = true;
    }

    // ================= Wounds =================
    private float DamageMultiplier(string bone)
    {
        switch (bone)
        {
            case "Head": return headDamage;
            case "Torso": return chestDamage;
            case "Pelvis": return hipsDamage;
            case "UpperArm": case "LowerArm": return armDamage;
            case "Hand": return handDamage;
            case "Thigh": case "Shin": return legDamage;
            case "Foot": return footDamage;
            default: return 1f;
        }
    }

    private Part Nearest(Vector2 point)
    {
        Part best = parts[torso];
        float bestD = float.MaxValue;
        foreach (Part p in parts)
        {
            if (p.gibbed || (p.severed && !fellApart)) continue;           // once a skeleton falls apart, every loose bone can be hit
            Vector2 c = p.col != null ? p.col.ClosestPoint(point) : p.rb.position;
            float d = (c - point).sqrMagnitude;
            if (d < bestD) { bestD = d; best = p; }
        }
        return best;
    }

    // Hurts one body part: costs health, wounds the part, makes it bleed, and stains him with blood.
    // Returns the damage actually dealt.
    // blunt: slammed into something hard (walls, the ground, falling): the skin splits open, worst over bone
    private float Wound(Part p, float damage, Vector2 point, bool stain, bool useMultiplier = true, bool canBreak = true, bool blunt = false)
    {
        damage /= Mathf.Max(1f, toughness);
        float dealt = damage * (useMultiplier ? p.dmgMult : 1f) * (1f - 0.35f * Sk(Skills.Id.Toughness));
        if (dealt <= 0f) return 0f;
        // What the flesh takes: the full force of the blow. (The body part multipliers are about how much it matters
        // to his health, a hand matters less than a head, not about how tough the skin is)
        float tissue = damage * (1f - 0.35f * Sk(Skills.Id.Toughness));
        if (p.severed) { HurtLimb(p, dealt, point); return 0f; }
        bool aliveBefore = !IsDead;             // bones only break on the living (a corpse's joints are handled by rotting)
        Train(Skills.Id.Toughness, dealt * 0.5f);
        Adrenaline(dealt);
        if (dealt > 15f) Train(Skills.Id.IronBones, dealt * 0.2f);
        if (p.key == "Head") Train(Skills.Id.HardHead, dealt * 0.5f);
        Health = Mathf.Max(0f, Health - dealt);
        float w = dealt / Mathf.Max(1f, woundDamage);
        p.wound = Mathf.Min(1f, p.wound + w);
        // The wound itself: tissue opens where he was hit, and open wounds are what bleed
        int opened = stain && blood != null ? (blunt ? blood.Impact(p.rb, point, tissue) : blood.Damage(p.rb, point, tissue)) : 0;
        p.bleed = Mathf.Min(1f, p.bleed + opened * 0.035f * (1f - 0.5f * Sk(Skills.Id.Clotting)) * CorpseWet);
        // A skeleton's bones chip and crack; once half a bone is gone, what's left of it crumbles
        if (IsDead && blood != null && blood.IsBare(p.rb) && blood.BoneLeft(p.rb) <= 0.5f) { Crumble(p, point); return dealt; }
        if (opened > 0) { CheckJoints(p); p.clotted = false; }   // was that the last of the flesh holding a limb on?
        if (aliveBefore && blood != null) WoundEffects(p, dealt, tissue, point, opened);
        if (canBreak && aliveBefore && Breakable(p) && !p.broken)
        {
            float bs = BoneStrength(p.key.Split('_')[0]);
            float chance = Mathf.InverseLerp(fractureDamage.x * bs, fractureDamage.y * bs, dealt) * (1f - 0.7f * Sk(Skills.Id.IronBones));
            if (Random.value < chance) Break(p, dealt > fractureDamage.y * bs, point);
        }
        if (p.key == "Head" && dealt >= knockoutDamage * (1f + 1.5f * Sk(Skills.Id.HardHead)) * Hurt(everythingElseNearDeath))
        {
            knockout = Mathf.Max(knockout, knockoutTime * Mathf.Lerp(1f, 2f, Injury));
            consciousness = 0f;
            Debug.Log($"[Stickman] Knocked out cold ({dealt:0} to the head)", this);
        }
        return dealt;
    }

    // Worst wound on one leg (thigh, shin or foot)
    private float LegWound(string side)
    {
        float w = 0f;
        foreach (string b in LegBones)
        {
            Part p = Find(Key(b, side));
            if (p != null) w = Mathf.Max(w, p.wound);
        }
        return w;
    }
    private float LegFactor() => 1f - legWoundEffect * (LegWound("_Front") + LegWound("_Back")) * 0.5f;

    // What a wound did beyond the damage, depending on exactly where it landed and how deep it went
    private void WoundEffects(Part p, float dealt, float tissue, Vector2 point, int opened)
    {
        string b = p.key.Split('_')[0];
        string side = p.key.Contains("_") ? p.key.Substring(p.key.IndexOf('_')) : "";
        blood.Locate(p.rb, point, out float u, out float v);         // u: 0 his back .. 1 his front, v: 0 bottom .. 1 top of the part
        int depth = opened > 0 ? blood.OpenDepth(p.rb, point, 1.5f + tissue * 0.06f) : 0;

        // Arteries: deep wounds where the big ones run close under the surface
        string artery = null;
        switch (b)
        {
            case "Head": if (v < 0.28f) artery = "carotid artery (neck)"; break;
            case "Torso": if (v > 0.86f) artery = "subclavian artery (base of the neck)"; break;
            case "UpperArm": if (v > 0.72f) artery = "axillary artery (armpit)"; break;
            case "LowerArm": if (v < 0.22f) artery = "radial artery (wrist)"; break;
            case "Pelvis": if (v < 0.35f && u > 0.45f) artery = "femoral artery (groin)"; break;
            case "Thigh":
                if (v > 0.55f) artery = "femoral artery (inner thigh)";
                else if (v < 0.15f && u < 0.5f) artery = "popliteal artery (behind the knee)";
                break;
            case "Shin": if (v > 0.85f && u < 0.5f) artery = "popliteal artery (behind the knee)"; break;
        }
        if (artery != null && depth >= 2 && Random.value < arteryChance)
            CutArtery(p, artery, Mathf.Lerp(0.5f, 1f, Mathf.InverseLerp(10f, 45f, tissue)));
        else if (depth >= 3 && Random.value < 0.2f) CutArtery(p, "an artery deep by the bone", 0.3f);

        // Tendons sit just under the skin: a cut that gets through is enough
        if (depth >= 1 && Random.value < tendonChance)
        {
            Part limp = null; string what = null;
            if ((b == "Shin" && v < 0.22f && u < 0.45f) || (b == "Foot" && u < 0.3f && v > 0.35f)) { limp = Find(Key("Foot", side)); what = "Achilles tendon: his foot hangs limp"; }
            else if (b == "LowerArm" && v < 0.25f) { limp = Find(Key("Hand", side)); what = "wrist tendons: his hand hangs limp"; }
            else if ((b == "Thigh" && v < 0.2f && u > 0.55f) || (b == "Shin" && v > 0.82f && u > 0.55f)) { limp = Find(Key("Shin", side)); what = "kneecap tendon: the knee gives way"; }
            if (limp != null && !limp.tendonCut) { limp.tendonCut = true; Debug.Log($"[Stickman] Cut his {what}", this); }
        }

        // A hard blow to the stomach knocks the wind out of him
        bool belly = (b == "Torso" && v < 0.45f && u > 0.35f) || (b == "Pelvis" && v > 0.55f && u > 0.35f);
        if (belly && dealt >= windDamage) Wind(dealt);

        // A blunt hit that didn't break the skin still bleeds under it: a bruise
        if (opened == 0 && tissue >= 6f) blood.Bruise(p.rb, point, 1.5f + tissue * 0.05f, Mathf.InverseLerp(5f, 35f, tissue));
    }

    private void CutArtery(Part p, string name, float amount)
    {
        if (p.artery >= amount) return;
        p.artery = Mathf.Clamp01(amount);
        p.arteryName = name;
        p.clotted = false;
        Debug.Log($"[Stickman] Cut his {name}! It spurts with every heartbeat", this);
    }

    // Getting the wind knocked out of him: no breath, doubled over, gasping, until his diaphragm lets go
    private float windT;
    private void Wind(float dealt)
    {
        if (IsDead) return;
        windT = Mathf.Max(windT, Mathf.Lerp(windTime.x, windTime.y, Mathf.InverseLerp(windDamage, windDamage * 6f, dealt)));
        if (Stamina < 0f) Stamina = StaminaCap;
        Stamina = Mathf.Min(Stamina, StaminaCap * 0.05f);
        Winded = true;
        staminaWait = Mathf.Max(staminaWait, windT);
        Debug.Log("[Stickman] Knocked the wind out of him", this);
    }

    // ================= Dismemberment and gibs =================
    // How much damage each joint can take (by the part it holds on): the neck and spine are strong, wrists weak
    private float JointStrength(string bone)
    {
        float hp;
        switch (bone)
        {
            case "Head": hp = 160f; break;
            case "Pelvis": hp = 220f; break;
            case "UpperArm": hp = 90f; break;
            case "LowerArm": hp = 80f; break;
            case "Hand": hp = 55f; break;
            case "Thigh": hp = 130f; break;
            case "Shin": hp = 110f; break;
            case "Foot": hp = 70f; break;
            default: hp = 999999f; break;
        }
        return hp;
    }

    private Vector2 JointWorld(Part q) =>
        q.hinge != null ? (Vector2)q.rb.transform.TransformPoint(q.hinge.anchor) : q.rb.position;

    // A limb comes off only when the flesh and bone all around its joint are destroyed.
    // Checked after tissue damage, for this part's own joint and the joints of anything attached to it
    private void JointTrauma(Part hit, float dealt, Vector2 point, float multiplier) => CheckJoints(hit);

    private void CheckJoints(Part hit)
    {
        if (!dismemberment || blood == null || hit == null) return;
        int hi = parts.IndexOf(hit);
        for (int i = 0; i < parts.Count; i++)
        {
            Part q = parts[i];
            if (q.severed || q.hinge == null || (q != hit && q.parent != hi)) continue;
            if (blood.CutFraction(q.rb, parts[q.parent].rb, JointWorld(q)) >= severWhenCut) Sever(q, JointWorld(q));
        }
    }

    // A joint that's already mostly cut through can be ripped off by a hard pull (dragging, a swinging limb)
    private float tearTick;
    private void TearCheck()
    {
        if (!dismemberment || blood == null) return;
        tearTick -= Time.fixedDeltaTime;
        if (tearTick > 0f) return;
        tearTick = 0.1f;
        foreach (Part q in parts)
        {
            if (q.severed || q.hinge == null) continue;
            float cut = blood.CutFraction(q.rb, parts[q.parent].rb, JointWorld(q));
            float hold = JointHold;                                              // a rotting joint comes apart with a tug
            if (cut < tearWhenCut && hold > 0.8f) continue;
            if (q.hinge.reactionForce.magnitude > tearForce * toughness * (1f - Mathf.Min(cut, 0.95f)) * hold) { Sever(q, JointWorld(q), hold < 0.5f); return; }
        }
    }

    // A torn-off limb taking punishment: when there's little left of it, it bursts into blood and meat and is gone
    private void HurtLimb(Part p, float damage, Vector2 point)
    {
        if (!p.severed || p.gibbed) return;
        p.limbDamage += damage;
        if (blood != null) blood.Damage(p.rb, point, damage);
        // A bare bone: it chips and cracks, and once half of it is gone what's left crumbles
        bool bare = blood != null && blood.IsBare(p.rb);
        float left = blood == null ? 1f : bare ? blood.BoneLeft(p.rb) : blood.IntactFraction(p.rb);
        if (p.limbDamage >= limbBurstDamage * toughness * (bare ? 0.5f : 1f) || left <= (bare ? 0.5f : limbBurstLeft)) BurstLimb(p, point);
    }

    private void BurstLimb(Part p, Vector2 from)
    {
        if (p.gibbed) return;
        int pi = parts.IndexOf(p);
        // whatever was still attached to it (a hand on a forearm) drops off
        for (int i = 0; i < parts.Count; i++)
        {
            Part c = parts[i];
            if (c.parent != pi || c.hinge == null) continue;
            Destroy(c.hinge);
            c.hinge = null;
        }
        float wet = Wet(p);
        if (BloodSystem.Instance != null && wet > 0.02f)
            for (int k = 0; k < 3; k++)
                BloodSystem.Instance.Spray(p.rb.position, Random.insideUnitCircle.normalized + Vector2.up * 0.5f, wet, p.rb.linearVelocity, 180f);
        if (blood != null && gibs)
        {
            bool bare = blood.IsBare(p.rb);
            var world = new List<Vector2>();
            var colors = new List<Color32>();
            var cells = new List<Vector2Int>();
            blood.FleshPixels(p.rb, world, colors, cells, out float px);
            Gib.NextWet = wet;
            Gib.Burst(world, colors, cells, px, p.rb.rotation, from, p.rb.linearVelocity, bare ? 2.5f : 4f, p.rb.gameObject.layer, p.sr);
            Gib.Pieces(p.rb.position, p.rb.linearVelocity, bare ? 2.5f : 4f, px, p.rb.gameObject.layer, p.sr, Random.Range(2, 4), bare ? 0 : Random.Range(1, 3), 0);   // the bone shatters
            Gib.NextWet = 1f;
        }
        p.gibbed = true;
        p.sr.enabled = false;
        if (p.col != null) p.col.enabled = false;
        p.rb.simulated = false;
        p.bleed = 0f;
        CameraFollow.Shake(0.2f);
    }

    private bool IsSeveredCollider(Collider2D c)
    {
        foreach (Part p in parts) if (p.severed && p.col == c) return true;
        return false;
    }

    private void Descendants(int root, List<int> into)
    {
        into.Add(root);
        for (int i = 0; i < parts.Count; i++) if (parts[i].parent == root && !into.Contains(i)) Descendants(i, into);
    }

    private bool gutsOut;
    private readonly HashSet<Organs.Kind> organsOut = new HashSet<Organs.Kind>();   // one body, one of each

    private static readonly Organs.Kind[] Belly = { Organs.Kind.Liver, Organs.Kind.Stomach, Organs.Kind.KidneyLeft, Organs.Kind.KidneyRight, Organs.Kind.Spleen };
    private static readonly Organs.Kind[] Chest = { Organs.Kind.Heart, Organs.Kind.LungLeft, Organs.Kind.LungRight };
    private static readonly Organs.Kind[] Skull = { Organs.Kind.Brain, Organs.Kind.EyeLeft, Organs.Kind.EyeRight };

    // Throw these organs out of 'at', violently, in a spread around 'dir'
    private void EjectOrgans(Organs.Kind[] which, Vector2 at, Vector2 dir, float force, Part from)
    {
        float px = blood != null ? blood.PixelSize(from.rb) : 1f / 32f;
        Gib.NextWet = CorpseWet;
        foreach (Organs.Kind k in which)
        {
            if (organsOut.Contains(k)) continue;
            organsOut.Add(k);
            Vector2 away = Rot(Random.Range(-55f, 55f), dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector2.up);
            Organs.Spawn(k, at + Random.insideUnitCircle * 0.06f, from.rb.linearVelocity, away, force * Random.Range(0.7f, 1.2f), px, from.rb.gameObject.layer, from.sr);
        }
    }

    // Torn apart at the waist: two big halves, with entrails, organs and a broken rib coming out of the break.
    // (What a massive hit to the torso does, instead of the whole torso turning to confetti)
    private void Rupture(Vector2 from, float force, bool everything = false)
    {
        Part t = parts[torso];
        Part pelvis = Find("Pelvis");
        bool split = pelvis != null && !pelvis.severed && pelvis.hinge != null;
        Vector2 waist = split ? JointWorld(pelvis) : blood != null ? blood.UVToWorld(t.rb, new Vector2(0.5f, 0.08f)) : t.rb.position;
        if (state != State.Ragdoll) GoRagdoll(Vector2.zero, 0f, waist);
        if (split) Sever(pelvis, from);                                   // the lower half comes away
        else foreach (string side in Sides) { Part th = Find(Key("Thigh", side)); if (th != null && !th.severed) Sever(th, from); }
        if (!IsDead) { Health = 0f; LogHealth("torn in half"); }
        float px = blood != null ? blood.PixelSize(t.rb) : 1f / 32f;
        Vector2 down = (waist - t.rb.worldCenterOfMass).sqrMagnitude > 1e-4f ? (waist - t.rb.worldCenterOfMass).normalized : Vector2.down;
        // The insides come out of the break: intestines (small and large) hang out, the belly's organs fly.
        // A body far enough gone has nothing soft left inside
        Vector2 blastDir = (waist - from).sqrMagnitude > 1e-4f ? (waist - from).normalized : Vector2.up;
        float wet = CorpseWet;
        Gib.NextWet = wet;
        if (!Liquefied)
        {
            Entrails.Spill(t.rb, waist, down, px, t.rb.gameObject.layer, t.sr, myColliders);
            Entrails.Spill(split ? pelvis.rb : t.rb, waist, -down, px, t.rb.gameObject.layer, t.sr, myColliders, true);
            EjectOrgans(Belly, waist, blastDir + Vector2.up * 0.5f, Mathf.Clamp(force * 1.4f, 4f, 9f), t);
            if (split) EjectOrgans(new[] { Organs.Kind.Bladder }, waist, -blastDir + Vector2.up * 0.4f, 4f, pelvis);
        }
        if (everything && Liquefied)
        {
            Gib.Pieces(blood != null ? blood.UVToWorld(t.rb, new Vector2(0.6f, 0.7f)) : t.rb.position, t.rb.linearVelocity, force, px,
                       t.rb.gameObject.layer, t.sr, Random.Range(3, 6), 0, 0);                                             // dry ribs shatter
        }
        else if (everything)
        {
            // The chest bursts too
            Vector2 chest = blood != null ? blood.UVToWorld(t.rb, new Vector2(0.6f, 0.7f)) : t.rb.position;
            EjectOrgans(Chest, chest, (chest - from).normalized + Vector2.up * 0.5f, Mathf.Clamp(force * 1.4f, 4f, 9f), t);
            Gib.Pieces(chest, t.rb.linearVelocity, force, px, t.rb.gameObject.layer, t.sr, Random.Range(2, 4), 1, 0);   // shattered ribs
            if (blood != null) for (int k = 0; k < 3; k++) blood.Damage(t.rb, chest + Random.insideUnitCircle * 0.12f, 60f);
        }
        Gib.Pieces(waist, t.rb.linearVelocity, Mathf.Clamp(force, 3f, 6f), px, t.rb.gameObject.layer, t.sr, 1, Liquefied ? 0 : 2, 0);
        Gib.NextWet = 1f;
        t.bleed = wet;
        // The halves fly apart from the blast
        Vector2 push = (t.rb.position - from).sqrMagnitude > 1e-4f ? (t.rb.position - from).normalized : Vector2.up;
        t.rb.AddForce(push * Mathf.Clamp(force, 2f, 6f) * t.rb.mass, ForceMode2D.Impulse);
        if (split) pelvis.rb.AddForce((-push + Vector2.down * 0.3f) * Mathf.Clamp(force, 2f, 6f) * 0.6f * pelvis.rb.mass, ForceMode2D.Impulse);
        if (BloodSystem.Instance != null && wet > 0.02f) { BloodSystem.Instance.Spray(waist, push, wet, t.rb.linearVelocity, 70f); BloodSystem.Instance.Spray(waist, -push, 0.8f * wet, Vector2.zero, 70f); }
        CameraFollow.Shake(0.6f);
    }

    // Testing: tear him in half at the waist
    public void TestRupture(Vector2 from) { if (parts.Count > 0) Rupture(from, 4f); }

    // The belly was torn open far enough: the intestines slide out and hang from the wound
    private void SpillGuts(Rigidbody2D part, Vector2 at)
    {
        if (!partOf.TryGetValue(part, out int idx)) return;
        Part p = parts[idx];
        if (p.gibbed || p.severed || Liquefied) return;
        Vector2 outward = at - p.rb.worldCenterOfMass;
        Entrails.Spill(p.rb, at, outward, blood.PixelSize(p.rb), p.rb.gameObject.layer, p.sr, myColliders);
        // Pieces of organ come out with them and drop into the blood
        if (gibs) Gib.Pieces(at, p.rb.linearVelocity + outward.normalized * 1.5f, 1.5f, blood.PixelSize(p.rb), p.rb.gameObject.layer, p.sr, 0, 1, Random.Range(1, 3));
        gutsOut = true;
        p.bleed = Mathf.Min(1f, p.bleed + 0.5f);
        if (!IsDead)
        {
            Health = Mathf.Max(0f, Health - 15f);                      // a gut wound is devastating
            LogHealth("disembowelled");
        }
    }

    // Tears a limb off at its joint. Everything attached below it comes off with it
    // dry: a rotten joint just comes apart (no stump, no blood, no gore)
    private void Sever(Part q, Vector2 from, bool dry = false)
    {
        if (!dismemberment || q.severed || q.hinge == null) return;
        float wet = dry ? 0f : CorpseWet;
        Vector2 joint = JointWorld(q);
        Part parent = parts[q.parent];

        q.saved = new SavedJoint
        {
            anchor = q.hinge.anchor, connectedAnchor = q.hinge.connectedAnchor, limits = q.hinge.limits,
            useLimits = q.hinge.useLimits, useMotor = q.hinge.useMotor, motor = q.hinge.motor, facingRight = hingesFacingRight,
        };
        Destroy(q.hinge);
        q.hinge = null;

        var limb = new List<int>();
        Descendants(parts.IndexOf(q), limb);
        float limbBlood = 0f;
        foreach (int i in limb)
        {
            Part l = parts[i];
            l.severed = true;
            l.severTime = Time.time;
            if (l.rb.bodyType != RigidbodyType2D.Dynamic && !l.gibbed)
            {
                l.rb.bodyType = RigidbodyType2D.Dynamic;
                l.rb.linearVelocity = l.vel;
                l.rb.angularVelocity = l.angVel;
            }
            limbBlood += l.mass * 0.065f;                                   // blood is about 6.5% of body weight
        }
        // The loose limb now bumps into his body instead of passing through it
        foreach (int i in limb)
            foreach (Part b in parts)
                if (!b.severed && parts[i].col != null && b.col != null) Physics2D.IgnoreCollision(parts[i].col, b.col, false);

        // Ragged ends on both sides: meat, the bone showing in the middle, torn skin; the stump spurts with every heartbeat.
        // A rotten joint just comes apart at the bones
        if (blood != null && !dry && !Liquefied)
        {
            blood.Stump(q.rb, joint);
            blood.Stump(parent.rb, joint);
            Gib.NextWet = wet;
            if (gibs) Gib.Pieces(joint, q.rb.linearVelocity, 2.5f, blood.PixelSize(q.rb), q.rb.gameObject.layer, q.sr,
                                 Random.value < 0.5f ? 1 : 0, Random.Range(1, 3), 0);   // torn scraps and a splinter
            Gib.NextWet = 1f;
        }
        parent.bleed = Mathf.Min(1f, parent.bleed + 0.9f * wet);
        q.bleed = Mathf.Max(q.bleed, 0.5f * wet);
        if (dry) q.severTime = Time.time - rotAge;                          // it's as old as the rest of him
        if (!IsDead) BloodLost = Mathf.Min(bloodVolume, BloodLost + limbBlood);
        if (BloodSystem.Instance != null && wet > 0.02f) BloodSystem.Instance.Spray(joint, (joint - from).normalized + Vector2.up * 0.3f, 0.9f * wet, q.rb.linearVelocity, 45f);
        if (!dry) CameraFollow.Shake(0.5f);

        // The shock of it; losing the head or being cut in half is the end
        if (!IsDead)
        {
            bool fatal = q.key == "Head" || q.key == "Pelvis";
            Health = fatal ? 0f : Mathf.Max(0f, Health - (q.key.StartsWith("Thigh") ? 35f : 20f));
            LogHealth(q.key == "Head" ? "decapitated" : q.key == "Pelvis" ? "torn in half" : $"lost his {q.key}");
            consciousness = Mathf.Min(consciousness, 0.3f);
            if (state != State.Ragdoll) GoRagdoll(Vector2.zero, IsDead ? 0f : 0.3f, joint);
        }
    }

    // Blown apart: the part becomes flying meat, anything attached to it comes off whole, the joint above is a stump
    private void GibPart(Part p, Vector2 from, float force)
    {
        if (!gibs || p.gibbed) return;
        if (p.parent < 0 && blood != null && blood.IsBare(p.rb)) { Crumble(p, from); return; }   // a bare ribcage just shatters
        if (p.parent < 0) { Rupture(from, force, true); return; }     // the torso doesn't vanish: the body tears apart, chest and all
        int pi = parts.IndexOf(p);
        for (int i = 0; i < parts.Count; i++)
            if (parts[i].parent == pi && !parts[i].severed) Sever(parts[i], from);     // the hand flies off when the forearm goes
        if (p.hinge != null) Sever(p, from);
        else if (!IsDead) { Health = 0f; LogHealth("blown apart"); }              // the torso: nothing left to live with
        p.severed = true;
        p.gibbed = true;

        float wet = Wet(p);
        if (blood != null)
        {
            var world = new List<Vector2>();
            var colors = new List<Color32>();
            var cells = new List<Vector2Int>();
            blood.FleshPixels(p.rb, world, colors, cells, out float px);
            Gib.NextWet = wet;
            Gib.Burst(world, colors, cells, px, p.rb.rotation, from, p.rb.linearVelocity, Mathf.Max(4f, force), p.rb.gameObject.layer, p.sr);
            bool trunk = p.key == "Torso" || p.key == "Pelvis";
            if (!Liquefied)
            {
                if (p.key == "Head") EjectOrgans(Skull, p.rb.position, (p.rb.position - from).normalized + Vector2.up * 0.4f, Mathf.Max(4f, force), p);
                Gib.Pieces(p.rb.position, p.rb.linearVelocity, Mathf.Max(4f, force), px, p.rb.gameObject.layer, p.sr,
                           Random.Range(2, 5), Random.Range(2, 4), trunk ? Random.Range(2, 4) : 0);      // bone, meat, and organs from the trunk
                if (trunk) Entrails.Spill(p.rb, p.rb.position, (p.rb.position - from).normalized, px, p.rb.gameObject.layer, p.sr, myColliders);
            }
            Gib.NextWet = 1f;
        }
        if (BloodSystem.Instance != null && wet > 0.02f) BloodSystem.Instance.Spray(p.rb.position, (p.rb.position - from).normalized + Vector2.up * 0.4f, wet, p.rb.linearVelocity, 70f);
        p.sr.enabled = false;
        if (p.col != null) p.col.enabled = false;
        p.rb.simulated = false;
        p.bleed = 0f;
        if (p.key == "Head" && !IsDead) { Health = 0f; LogHealth("head blown apart"); }
    }

    // An explosion: every part takes its own share by distance (wounds, torn joints, gibs), then one hit for health and knockback
    public void Blast(Vector2 center, float reach, Vector2 push, float damage)
    {
        if (parts.Count == 0) return;
        float worst = 0f;
        Vector2 worstPoint = center;
        foreach (Part p in parts.ToArray())
        {
            if (p.gibbed) continue;
            Vector2 at = p.col != null && p.col.enabled ? p.col.ClosestPoint(center) : p.rb.position;
            float k = 1f - Mathf.Clamp01(Vector2.Distance(at, center) / Mathf.Max(0.01f, reach));
            float dmg = damage * k * k / Mathf.Max(1f, toughness);
            if (dmg <= 0f) continue;
            float dealt = dmg * p.dmgMult;
            if (p.severed) { HurtLimb(p, dealt, at); p.rb.AddForce(push * p.mass * 0.5f, ForceMode2D.Impulse); continue; }
            if (dealt > worst) { worst = dealt; worstPoint = at; }
            if (gibs && dealt >= gibBlastDamage) { GibPart(p, center, push.magnitude); continue; }
            if (blood != null) p.bleed = Mathf.Min(1f, p.bleed + blood.Damage(p.rb, at, dealt) * 0.035f);
            CheckJoints(p);
        }
        TakeHit(push, damage * Mathf.Clamp01(worst * toughness / Mathf.Max(1f, damage)), worstPoint);   // (toughness is applied once, in there)
    }

    // Torn-off limbs rot on their own clock, from the moment they came off
    private float limbRotTick;
    private void LimbRot(float dt)
    {
        limbRotTick -= dt;
        if (limbRotTick > 0f || blood == null) return;
        limbRotTick = 1f;
        foreach (Part p in parts)
            if (p.severed && !p.gibbed) blood.SetPartRot(p.rb, (Time.time - p.severTime) / Mathf.Max(1f, decompositionTime));
    }

    // Revive puts everything back where it belongs
    private void Reattach()
    {
        bool any = false;
        foreach (Part p in parts)
        {
            if (!p.severed) continue;
            any = true;
            p.gibbed = false;
            p.sr.enabled = true;
            if (p.col != null) p.col.enabled = true;
            p.rb.simulated = true;
            if (p.saved != null && p.hinge == null && p.parent >= 0)
            {
                var h = p.rb.gameObject.AddComponent<HingeJoint2D>();
                h.connectedBody = parts[p.parent].rb;
                h.autoConfigureConnectedAnchor = false;
                bool mirror = p.saved.facingRight != hingesFacingRight;
                h.anchor = mirror ? new Vector2(-p.saved.anchor.x, p.saved.anchor.y) : p.saved.anchor;
                h.connectedAnchor = mirror ? new Vector2(-p.saved.connectedAnchor.x, p.saved.connectedAnchor.y) : p.saved.connectedAnchor;
                h.useLimits = p.saved.useLimits;
                h.limits = mirror ? new JointAngleLimits2D { min = -p.saved.limits.max, max = -p.saved.limits.min } : p.saved.limits;
                h.useMotor = p.saved.useMotor;
                h.motor = p.saved.motor;
                h.enableCollision = false;
                p.hinge = h;
                p.saved = null;
            }
            p.severed = false;
            p.jointHP = p.maxJointHP;
            p.sr.flipX = !facingRight;
        }
        foreach (Part p in parts) p.jointHP = p.maxJointHP;
        if (!any) return;
        // Body parts ignore each other again
        for (int i = 0; i < parts.Count; i++)
            for (int j = i + 1; j < parts.Count; j++)
                if (parts[i].col != null && parts[j].col != null) Physics2D.IgnoreCollision(parts[i].col, parts[j].col, true);
    }

    // ================= Broken bones =================
    private bool LegBroken(string side)
    {
        foreach (string b in LegBones) { Part p = Find(Key(b, side)); if (p != null && (p.broken || p.severed)) return true; }
        return false;
    }
    private bool LegMissing(string side)
    {
        foreach (string b in LegBones) { Part p = Find(Key(b, side)); if (p != null && p.severed) return true; }
        return false;
    }
    // How much weight one leg can take: 1 = fine, 0.5 = a limp (broken foot, cut Achilles), 0.15 = barely (broken shin,
    // knee tendon cut), 0 = none at all (broken thigh bone, or the leg is gone)
    private float LegSupport(string side)
    {
        if (LegMissing(side)) return 0f;
        Part thigh = Find(Key("Thigh", side)), shin = Find(Key("Shin", side)), foot = Find(Key("Foot", side));
        if (thigh != null && thigh.broken) return 0f;
        if (shin != null && (shin.broken || shin.tendonCut)) return 0.15f;
        if (foot != null && (foot.broken || foot.tendonCut)) return 0.5f;
        return 1f;
    }
    private float LegsSupport => Mathf.Min(LegSupport("_Front"), LegSupport("_Back"));
    private float LegSpeed(float support) => support >= 1f ? 1f : support >= 0.5f ? brokenLegSpeed : hobbleSpeed;
    private float LegJump(float support) => support >= 1f ? 1f : support >= 0.5f ? brokenLegJump : 0f;
    private bool PelvisBroken { get { Part p = Find("Pelvis"); return p != null && p.broken; } }
    private bool RibsBroken { get { Part p = Find("Torso"); return p != null && p.broken; } }
    // A broken thigh bone or pelvis, a missing leg, or two legs that can't take weight: he can't stand
    private bool CanStand
    {
        get
        {
            float f = LegSupport("_Front"), b = LegSupport("_Back");
            return f > 0f && b > 0f && (f >= 0.5f || b >= 0.5f) && !Severed("Pelvis") && !PelvisBroken;
        }
    }

    // Which bones can break, and how strong each is compared to an average bone
    private static bool Breakable(Part p) => p.limb || p.key == "Torso" || p.key == "Pelvis" || p.key == "Head";
    private static float BoneStrength(string bone)
    {
        switch (bone)
        {
            case "Thigh": return 1.9f;     // the femur: the strongest bone in the body
            case "Pelvis": return 2f;
            case "Head": return 2.2f;      // the skull
            case "Shin": return 1.4f;
            case "UpperArm": return 1.2f;
            case "Foot": return 0.8f;
            case "LowerArm": return 0.8f;  // the forearm and wrist break easily
            case "Torso": return 0.9f;     // ribs
            case "Hand": return 0.6f;
            default: return 1f;
        }
    }
    private static string BoneName(string bone)
    {
        switch (bone)
        {
            case "Thigh": return "thigh bone";
            case "Shin": return "shin bone";
            case "UpperArm": return "upper arm";
            case "LowerArm": return "forearm";
            case "Head": return "skull";
            case "Torso": return "ribs";
            case "Pelvis": return "pelvis";
            default: return bone.ToLower();
        }
    }
    private bool Severed(string key) { Part p = Find(key); return p != null && p.severed; }
    private int BrokenLegs() => (LegBroken("_Front") ? 1 : 0) + (LegBroken("_Back") ? 1 : 0);
    private bool ArmBroken(string side)
    {
        foreach (string b in ArmBones) { Part p = Find(Key(b, side)); if (p != null && p.broken) return true; }
        return false;
    }

    private void Break(Part p, bool open = false, Vector2? at = null)
    {
        if (p.broken || !Breakable(p)) return;
        p.broken = true;
        p.brokenTime = 0f;
        string b = p.key.Split('_')[0];
        Vector2 where = at ?? p.rb.position;
        // Broken bones bleed inside: a broken pelvis or thigh can lose litres, ribs and small bones less
        p.internalBleed = fractureBleed * (b == "Pelvis" ? 2.5f : b == "Thigh" ? 1.5f : b == "Torso" || b == "Head" ? 0.6f : 0.5f);
        if (open) p.bleed = Mathf.Min(1f, p.bleed + 0.3f);
        if (blood != null)
        {
            if (open) blood.ExposeBone(p.rb, where, true);
            blood.Bruise(p.rb, where, open ? 3f : 4f, 0.9f);                       // it swells and bruises round the break
            // A long bone snapped across bends where it broke
            if (b == "Thigh" || b == "Shin" || b == "UpperArm" || b == "LowerArm")
            {
                blood.KinkBone(p.rb, where, Random.Range(10f, open ? 26f : 18f), Random.value < 0.5f ? 1 : -1, open);
                Rekink(p);
            }
        }
        // A broken limb's joint now bends where it shouldn't, and its muscles give out (see Muscle)
        if (p.limb && p.hinge != null)
        {
            JointAngleLimits2D l = p.hinge.limits;
            p.hinge.limits = new JointAngleLimits2D { min = l.min - BreakSlack, max = l.max + BreakSlack };
        }
        if (b == "Torso" && open && Random.value < 0.5f)
        {
            lungPuncture = Mathf.Max(lungPuncture, 0.35f);
            Debug.Log("[Stickman] A broken rib punctured his lung", this);
        }
        if (b == "Head") { knockout = Mathf.Max(knockout, knockoutTime * 2f); consciousness = 0f; }
        if (open && BloodSystem.Instance != null) BloodSystem.Instance.Spray(where, Vector2.up, 0.2f * BloodScale, Vector2.zero, 60f);
        CameraFollow.Shake(0.25f);
        Debug.Log($"[Stickman] Broke his {BoneName(b)}{(p.key.Contains("_Back") ? " (back)" : p.key.Contains("_Front") ? " (front)" : "")}" +
                  (open ? ", an open fracture" : "") + (!CanStand ? ". He can't stand." : ""), this);
    }

    // The joint below a bent bone moves with the bent part
    private void Rekink(Part p)
    {
        if (blood == null) return;
        int pi = parts.IndexOf(p);
        foreach (Part c in parts)
        {
            if (c.parent != pi) continue;
            Vector2 off = blood.KinkOffset(p.rb, c.connectedAnchor - c.kinkShift) - c.kinkShift;
            if (off.sqrMagnitude < 1e-10f) continue;
            c.kinkShift += off;
            c.connectedAnchor += off;
            if (c.hinge != null) c.hinge.connectedAnchor += hingesFacingRight ? off : new Vector2(-off.x, off.y);
        }
    }

    private void Unkink()
    {
        foreach (Part c in parts)
        {
            if (c.kinkShift == Vector2.zero) continue;
            c.connectedAnchor -= c.kinkShift;
            if (c.hinge != null) c.hinge.connectedAnchor -= hingesFacingRight ? c.kinkShift : new Vector2(-c.kinkShift.x, c.kinkShift.y);
            c.kinkShift = Vector2.zero;
        }
    }

    // Healed (it stays bent if it was: a bone left alone heals crooked)
    private void Mend(Part p)
    {
        if (!p.broken) return;
        p.broken = false;
        p.internalBleed = 0f;
        if (p.limb && p.hinge != null)
        {
            JointAngleLimits2D l = p.hinge.limits;
            p.hinge.limits = new JointAngleLimits2D { min = l.min + BreakSlack, max = l.max - BreakSlack };
        }
        Debug.Log($"[Stickman] His {p.key} has healed.", this);
    }

    private void BonesStep(float dt)
    {
        if (boneHealTime <= 0f || IsDead) return;
        foreach (Part p in parts)
        {
            if (!p.broken) continue;
            p.brokenTime += dt;
            if (p.brokenTime >= boneHealTime) Mend(p);
        }
    }

    // A hard landing on his feet: real fall heights decide the damage, a roll softens it, legs can break
    private void Land(float fallSpeedU)
    {
        float hM = fallSpeedU > 0f ? fallSpeedU * fallSpeedU / (2f * GravityU) / UPM : 0f;
        bool rolled = false;
        if (hM > 1.5f && rollHeld && rollT < 0f)
        {
            Train(Skills.Id.SafetyRoll, 1f);
            float k = Sk(Skills.Id.SafetyRoll);
            float chance = Mathf.Lerp(rollChance.x, rollChance.y, k) * Hurt(everythingElseNearDeath) * (BrokenLegs() > 0 ? 0.3f : 1f);
            if (Random.value < chance * Spend(rollCost))
            {
                rolled = true;
                rollT = 0f;
                Train(Skills.Id.SafetyRoll, 0.5f);
            }
        }
        float absorb = rolled ? Mathf.Lerp(rollAbsorb.x, rollAbsorb.y, Sk(Skills.Id.SafetyRoll)) : 0f;
        float bones = 1f - 0.7f * Sk(Skills.Id.IronBones);
        float dmg = fallDamage.Evaluate(hM) * (1f - absorb) * (1f - 0.35f * Sk(Skills.Id.IronBones));
        float breakChance = fallFracture.Evaluate(hM) * (1f - absorb) * bones;
        if (hM > 2f) Train(Skills.Id.IronBones, hM * 0.3f);

        string side = Random.value < 0.5f ? "_Front" : "_Back";
        Part foot = Find(Key("Foot", side)) ?? parts[torso];
        bool broke = false;
        if (breakChance > 0f && Random.value < breakChance)
        {
            Part leg = Find((Random.value < 0.5f ? "Shin" : Random.value < 0.6f ? "Foot" : "Thigh") + side);
            if (leg != null && !leg.broken) { Break(leg, hM > 8f, leg.rb.position); broke = true; }
            if (hM > 8f && Random.value < breakChance * 0.6f) { Part other = Find("Shin" + (side == "_Front" ? "_Back" : "_Front")); if (other != null) Break(other); }
        }
        if (dmg > 0.5f)
        {
            float dealt = Wound(foot, dmg, foot.rb.position, true, false, false, true);
            if (BloodSystem.Instance != null && dealt > 10f) BloodSystem.Instance.Spray(foot.rb.position, Vector2.up, dealt / 60f * BloodScale, Vector2.zero, 80f);
            LogHealth($"fell {hM:0.0} m{(rolled ? ", rolled out of it" : "")}, {dealt:0} damage");
        }
        else if (rolled) Debug.Log($"[Stickman] Rolled out of a {hM:0.0} m drop", this);

        bool knocked = hM > fallKnockdownM * (rolled ? 2f : 1f) * Mathf.Sqrt(Hurt(everythingElseNearDeath)) || broke || !CanStand || IsDead;
        if (knocked)
        {
            rollT = -1f;
            CameraFollow.Shake(Mathf.Clamp01(hM / 12f));
            GoRagdoll(new Vector2(comVel.x * 0.3f, 0f), Awareness(dmg), foot.rb.position);
            return;
        }
        squash = Mathf.Max(squash, Mathf.Clamp01(hM / 3f));
    }

    // ================= Blood, heart, blood loss =================
    public float BloodLost { get; private set; }               // litres
    public float BloodLeft => Mathf.Max(0f, bloodVolume - BloodLost);
    public float BloodLossShare => bloodVolume > 0f ? BloodLost / bloodVolume : 0f;
    public float HeartRate { get; private set; } = 70f;
    public float BleedingPerMinute { get; private set; }       // litres per minute right now
    private float beatT;
    private bool passedOut;

    // Hemorrhagic shock, the way doctors grade it: I under 15% lost (no symptoms), II 15-30% (racing heart, anxious),
    // III 30-40% (weak, confused, pale, breathing fast), IV over 40% (collapse)
    public int ShockClass => BloodLossShare < 0.15f ? 1 : BloodLossShare < 0.3f ? 2 : BloodLossShare < passOutLoss ? 3 : 4;

    // A part has stopped bleeding: its wounds scab over
    private void ClotCheck(Part p)
    {
        if (p.clotted || IsDead || p.severed || blood == null || !blood.HasOpenWound(p.rb)) return;
        blood.Clot(p.rb);
        p.clotted = true;
    }

    // ================= Breathing =================
    public float BreathRate { get; private set; } = 14f;          // breaths a minute
    private float breathPhase, breathDepth = 0.4f, coughT = 3f, coughKick;
    // 0 = breathed out, 1 = breathed in (a quick breath in, a longer breath out)
    private float Inhale => breathPhase < 0.4f ? Smooth(breathPhase / 0.4f) : 1f - Smooth((breathPhase - 0.4f) / 0.6f);

    private void BreathStep(float dt)
    {
        if (IsDead)
        {
            BreathRate = 0f;
            if (blood != null) blood.SetBreath(0f);
            return;
        }
        float exertion = Stamina >= 0f ? 1f - Mathf.Clamp01(Stamina / Mathf.Max(1f, StaminaCap)) : 0f;
        float shock = Mathf.InverseLerp(0.15f, passOutLoss, BloodLossShare);
        bool ribs = RibsBroken;
        float drive = Mathf.Clamp01(exertion * 0.8f + shock * 0.5f + lungDamage * 0.6f + (ribs ? 0.2f : 0f) + (windT > 0f ? 0.6f : 0f));
        BreathRate = Mathf.MoveTowards(BreathRate, Mathf.Lerp(breathRate.x, breathRate.y, drive), 30f * dt);
        // Deep when he's working hard; shallow with a damaged lung, broken ribs (it hurts) or the wind knocked out of him
        float target = Mathf.Lerp(0.35f, 1f, exertion) * (1f - 0.6f * lungDamage) * (ribs ? 0.6f : 1f) * (windT > 0f ? 0.25f : 1f);
        breathDepth = Mathf.MoveTowards(breathDepth, target, dt);
        breathPhase = Mathf.Repeat(breathPhase + dt * BreathRate / 60f, 1f);
        if (blood != null) blood.SetBreath(breathDepth > 0.3f ? Inhale : 0f);

        // A damaged lung: he coughs up bright, frothy blood
        if (lungDamage > 0.05f)
        {
            coughT -= dt;
            if (coughT <= 0f)
            {
                coughT = Random.Range(2f, 7f) / Mathf.Lerp(0.6f, 2f, lungDamage);
                Cough();
            }
        }
        coughKick = Mathf.MoveTowards(coughKick, 0f, dt * 4f);
    }

    private void Cough()
    {
        coughKick = 1f;
        if (Stamina > 0f) Stamina = Mathf.Max(0f, Stamina - 4f);
        if (blood == null || BloodSystem.Instance == null || !blood.MouthPoint(out Vector2 mouth)) return;
        Vector2 dir = Rot(parts[Find("Head") != null ? keyIndex["Head"] : torso].rb.rotation, new Vector2(facingRight ? 1f : -1f, -0.2f));
        BloodSystem.Instance.BeginTint(arterialBlood);
        BloodSystem.Instance.Spray(mouth, dir, 0.08f + 0.2f * lungDamage, Velocity, 25f);
        BloodSystem.Instance.EndTint();
        BloodLost += 0.01f * lungDamage;
    }

    // ================= Organs =================
    private float organT, lungDamage, heartDamage, liverDamage, lungPuncture;
    private void OrgansStep(float dt)
    {
        organT -= dt;
        if (organT > 0f) return;
        organT = 0.5f;
        if (blood == null) return;
        Rigidbody2D chest = parts[torso].rb;
        lungDamage = Mathf.Max(blood.LungDamage(chest), lungPuncture);
        heartDamage = blood.HeartDamage(chest);
        liverDamage = blood.LiverDamage(chest);
        ShotOrgans(0.5f);
        if (IsDead) return;
        if (heartDamage >= 0.5f) { Health = 0f; LogHealth("his heart was destroyed"); return; }
        // Not enough lung left to breathe with: he slowly suffocates
        if (lungDamage > 0.6f) Health = Mathf.Max(0f, Health - (lungDamage - 0.6f) * 3f);
    }

    // ================= Food and energy =================
    public float Energy { get; private set; } = -1f;             // % (100 = well fed)
    public float Hunger => Energy < 0f ? 0f : Mathf.InverseLerp(hungryBelow, 0f, Energy);   // 0 = fine, 1 = starving
    public void Eat(float percent) { if (Energy < 0f) Energy = 100f; Energy = Mathf.Clamp(Energy + percent, 0f, 100f); }

    private void EnergyStep(float dt)
    {
        if (IsDead) return;
        if (Energy < 0f) Energy = Random.Range(Mathf.Min(startEnergy.x, startEnergy.y), Mathf.Max(startEnergy.x, startEnergy.y));
        float burn = 100f / Mathf.Max(1f, energyMinutes * 60f);
        float effort = Stamina >= 0f ? 1f - Mathf.Clamp01(Stamina / Mathf.Max(1f, StaminaCap)) : 0f;
        float healing = Health < maxHealth || BloodLost > 0f ? 0.3f : 0f;
        Energy = Mathf.Max(0f, Energy - burn * (1f + effort * 2f + healing) * dt);
        if (Energy <= 0f)
        {
            Health = Mathf.Max(0f, Health - starvingDamage * dt);
            if (Health <= 0f) LogHealth("starved");
        }
    }

    // ================= Healing =================
    private void HealStep(float dt)
    {
        if (blood != null) blood.Alive = !IsDead;
        if (IsDead) return;
        float bleeding = 0f;
        foreach (Part p in parts) if (!p.severed) bleeding += p.bleed + p.artery;
        foreach (Part p in parts)
            if (p.wound > 0f && p.bleed <= 0f && p.artery <= 0f) p.wound = Mathf.Max(0f, p.wound - dt / Mathf.Max(1f, woundHealTime));
        if (bleeding < 0.05f && Energy > 0f && BloodLossShare < passOutLoss && Health < maxHealth)
            Health = Mathf.Min(maxHealth, Health + naturalHealing * dt * (1f - 0.5f * Hunger) * BloodFactor);
    }

    // How much blood loss is hurting him: 1 = fine, lower = weak, slow and dizzy (from 15% lost, worst at 40%)
    private float BloodFactor => Mathf.Lerp(1f, 0.55f, Mathf.InverseLerp(0.15f, passOutLoss, BloodLossShare));

    private void HeartStep(float dt)
    {
        if (IsDead) { HeartRate = Mathf.MoveTowards(HeartRate, 0f, 60f * dt); return; }   // no pulse
        // Exertion, adrenaline, blood loss (the heart races to make up for it) and pain all speed it up
        float exertion = Stamina >= 0f ? 1f - Mathf.Clamp01(Stamina / Mathf.Max(1f, MaxStamina)) : 0f;
        float shock = Mathf.InverseLerp(0.1f, passOutLoss, BloodLossShare);
        int brokenBones = 0;
        foreach (Part p in parts) if (p.broken) brokenBones++;
        float drive = Mathf.Clamp01(exertion * 0.75f + (adrenalineT > 0f ? 0.35f : 0f) + shock * 0.6f + Injury * 0.15f
                                    + Mathf.Min(0.3f, brokenBones * 0.08f) + lungDamage * 0.4f + (windT > 0f ? 0.3f : 0f));   // pain, not enough air
        HeartRate = Mathf.MoveTowards(HeartRate, Mathf.Lerp(restingHeartRate, maxHeartRate, drive), 25f * dt);

        beatT += dt * HeartRate / 60f;
        if (beatT < 1f) return;
        beatT -= 1f;
        // Each beat: a cut artery spurts bright red. The jet weakens as his blood pressure falls
        if (blood == null || BloodSystem.Instance == null) return;
        foreach (Part p in parts)
        {
            if (p.artery < 0.05f || p.severed) continue;
            if (!blood.Bleed(p.rb, out Vector2 at, out Vector2 outward)) continue;
            Vector2 v = state == State.Ragdoll ? p.rb.linearVelocity : p.vel;
            float pressure = Mathf.Clamp(HeartRate / restingHeartRate, 0.5f, 2.2f) * BloodFactor * BloodFactor;
            BloodSystem.Instance.BeginTint(arterialBlood);
            BloodSystem.Instance.Spray(at, outward + Vector2.up * 0.25f, (0.08f + 0.22f * p.artery) * pressure, v, 7f);
            BloodSystem.Instance.EndTint();
        }
    }

    // Wounds bleed until they clot. Blood loss is its own stat: pale, weak, dizzy, then out cold, then dead
    private void Bleeding(float dt)
    {
        // Big wounds clot slowly, and after heavy blood loss the blood itself clots worse
        float clotDeep = Mathf.Max(0.1f, woundClotTime * Mathf.Lerp(1f, 2f, Injury) * (BloodLossShare > 0.3f ? 1.5f : 1f));
        float pressure = IsDead ? corpseBlood * CorpseWet : Mathf.Clamp(HeartRate / restingHeartRate, 0.6f, 2.2f);
        float clotSkill = 1f + 1.5f * Sk(Skills.Id.Clotting);
        float lost = 0f;
        foreach (Part p in parts)
        {
            if (p.bleed <= 0f && p.artery <= 0f) { ClotCheck(p); continue; }
            Train(Skills.Id.Clotting, p.bleed * dt);
            bool noPulse = IsDead || p.severed;                                 // a corpse or a torn-off limb just oozes
            // Small cuts clot in seconds, big wounds take minutes
            float clotTime = Mathf.Lerp(smallCutClotTime, clotDeep, Smooth(p.bleed / 0.6f));
            p.bleed *= Mathf.Exp(-clotSkill * (noPulse ? 4f : 1f) / Mathf.Max(0.1f, clotTime) * dt);
            if (p.bleed < 0.01f) p.bleed = 0f;
            // A cut artery hardly clots at all while the heart pushes blood through it
            p.artery *= Mathf.Exp(-(noPulse ? 1f / 15f : clotSkill / Mathf.Max(1f, arteryClotTime)) * dt);
            if (p.artery < 0.01f) p.artery = 0f;
            float flow = p.severed ? corpseBlood * 3f * Wet(p) : pressure;
            if (flow <= 0.0005f && (IsDead || p.severed)) { p.bleed = 0f; p.artery = 0f; continue; }   // nothing left to bleed
            if (!p.severed) lost += (p.bleed * bleedRate + p.artery * arteryBleedRate * BloodFactor) * pressure * dt;   // a severed limb's blood is already gone from him

            // Steady ooze from open wounds between beats: a drop falls, a trickle runs down the skin
            p.dripT -= dt * (p.bleed + p.artery * 0.5f) * 2.5f * flow;
            if (p.dripT > 0f) continue;
            p.dripT += Random.Range(0.4f, 1.2f);
            if (blood != null && blood.Bleed(p.rb, out Vector2 at, out Vector2 outward) && BloodSystem.Instance != null)
            {
                BloodSystem.Instance.BeginTint(p.artery > p.bleed ? arterialBlood : venousBlood);
                // Lying still: it pours straight onto the ground and the pool under him grows. Otherwise it drips
                bool lyingStill = (p.severed ? p.rb.linearVelocity.sqrMagnitude : (state == State.Ragdoll ? parts[torso].rb.linearVelocity.sqrMagnitude : 9f)) < 0.25f;
                if (!lyingStill || !BloodSystem.Instance.Pour(at, 1 + Mathf.RoundToInt((p.bleed + p.artery) * 2f)))
                {
                    Vector2 v = state == State.Ragdoll || p.severed ? p.rb.linearVelocity : p.vel;
                    BloodSystem.Instance.Emit(at, v * 0.5f + outward * 0.3f, 1);
                }
                BloodSystem.Instance.EndTint();
            }
        }
        // Bleeding inside: broken bones, and a damaged heart, liver or lung. None of it shows, all of it counts
        if (!IsDead)
        {
            float inside = 0f;
            foreach (Part p in parts)
            {
                if (p.internalBleed <= 0f) continue;
                inside += p.internalBleed * bleedRate * pressure;
                p.internalBleed *= Mathf.Exp(-dt / 600f);
                if (p.internalBleed < 0.005f) p.internalBleed = 0f;
            }
            inside += heartDamage * 0.05f + liverDamage * 0.012f + lungDamage * 0.002f;
            lost += inside * dt;
        }
        BleedingPerMinute = dt > 0f ? lost / dt * 60f : 0f;
        BloodLost = Mathf.Min(bloodVolume, BloodLost + lost);
        if (!IsDead && lost <= 0.0001f) BloodLost = Mathf.Max(0f, BloodLost - bloodRegen * dt);   // slowly makes it back

        float pale = Mathf.InverseLerp(0.12f, 0.45f, BloodLossShare);
        if (blood != null) blood.SetPale(pale);
        if (IsDead) return;                                          // can't bleed out what isn't flowing
        if (BloodLossShare >= deathLoss)
        {
            Health = 0f;
            LogHealth($"bled out ({BloodLost:0.0} L lost)");
            return;
        }
        // Too little blood reaching the brain: he passes out until enough comes back
        if (BloodLossShare >= passOutLoss)
        {
            if (!passedOut) { passedOut = true; Debug.Log($"[Stickman] Passed out from blood loss ({BloodLost:0.0} L lost)", this); }
            knockout = Mathf.Max(knockout, 0.5f);
            if (state != State.Ragdoll) GoRagdoll(Vector2.zero, 0f, parts[torso].rb.position);
        }
        else if (passedOut && BloodLossShare < passOutLoss - 0.03f) passedOut = false;
    }

    // ================= Smears and footprints =================
    private readonly Dictionary<Rigidbody2D, float> lastSmear = new Dictionary<Rigidbody2D, float>();
    private float stepT;
    private bool frontStep;
    private int bloodyFeet;

    // Called by StickmanBodyPart while a body part touches something: bloody limbs smear the ground,
    // and lying in a fresh puddle soaks him
    public void PartSlide(Rigidbody2D body, Collision2D c)
    {
        if (blood != null && c.contactCount > 0) Rub(body, c);
        if (blood != null && c.contactCount > 0) WeightCrush(body, c);
        if (blood == null || BloodSystem.Instance == null || c.contactCount == 0) return;
        if (!partOf.TryGetValue(body, out int bi) || (state != State.Ragdoll && !parts[bi].severed)) return;
        if (c.rigidbody != null && c.rigidbody.bodyType == RigidbodyType2D.Dynamic) return;    // only the world
        if (lastSmear.TryGetValue(body, out float t) && Time.time - t < 0.05f) return;
        lastSmear[body] = Time.time;
        ContactPoint2D cp = c.GetContact(0);
        Vector2 v = body.linearVelocity;
        float slide = (v - cp.normal * Vector2.Dot(v, cp.normal)).magnitude;
        if (Random.value < 0.15f && BloodSystem.Instance.WetAt(cp.point, 0.04f)) blood.SoakFrom(body, cp.point);
        if (slide < 0.5f) return;
        float wet = blood.Wetness(body);
        if (wet > 0f) BloodSystem.Instance.Smear(cp.point, cp.normal, wet * Mathf.Clamp01(slide / 3f));
    }

    // ================= Crushing =================
    // A heavy impact caves the body in where it lands. How deep goes with the energy of the impact (half his mass that
    // stopped, times the speed squared): slammed into the ground by your hand, a fall, or something heavy landing on him
    // (a boulder hitting him carries its own weight). A wide thing (a boulder, the flat ground) makes a wider dent
    private readonly Dictionary<Rigidbody2D, float> lastDent = new Dictionary<Rigidbody2D, float>();
    private readonly Dictionary<Rigidbody2D, float> crushedPx = new Dictionary<Rigidbody2D, float>();

    private float MaxCrush(Part p) => p.limb ? 4f : 8f;                       // how far in a part can be pushed (stickman pixels)

    private void ImpactDent(Rigidbody2D body, Collision2D c)
    {
        if (blood == null || c.contactCount == 0 || !partOf.TryGetValue(body, out int idx)) return;
        Part p = parts[idx];
        if (p.gibbed) return;
        if (c.collider.transform.IsChildOf(transform) && !p.severed && !IsSeveredCollider(c.collider)) return;   // his own parts
        Rigidbody2D other = c.rigidbody;
        bool moving = other != null && other.bodyType == RigidbodyType2D.Dynamic;
        if (state != State.Ragdoll && !moving && !p.severed && (p.key.StartsWith("Foot") || p.key.StartsWith("Shin"))) return;   // walking, landing on his feet
        if (lastDent.TryGetValue(body, out float t) && Time.time - t < 0.1f) return;
        ContactPoint2D cp = c.GetContact(0);
        float vn = Mathf.Abs(Vector2.Dot(c.relativeVelocity, cp.normal)) / UPM;           // m/s, straight in
        float m1 = body.mass, mEff = moving ? m1 * other.mass / (m1 + other.mass) : m1;
        float energy = 0.5f * mEff * vn * vn;
        float dentAt = dentEnergy * toughness;
        if (energy < dentAt) return;
        lastDent[body] = Time.time;
        float depth = Mathf.Clamp(0.8f + (energy - dentAt) / Mathf.Max(1f, dentEnergyPerPixel * toughness), 0.8f, MaxCrush(p));
        DentPart(p, cp.point, c.collider, depth);
        LogHealth($"{p.key} crushed in {depth:0.0} px ({energy:0} J)");
    }

    // Something heavy resting on him: crushed in a little at a time, bones give, and a head under it doesn't survive
    private readonly Dictionary<Rigidbody2D, float> lastWeight = new Dictionary<Rigidbody2D, float>();
    private void WeightCrush(Rigidbody2D body, Collision2D c)
    {
        Rigidbody2D other = c.rigidbody;
        if (other == null || other.bodyType != RigidbodyType2D.Dynamic || other.transform.IsChildOf(transform)) return;
        if (!partOf.TryGetValue(body, out int idx)) return;
        Part p = parts[idx];
        if (p.gibbed || p.severed) return;
        float now = Time.time;
        if (lastWeight.TryGetValue(body, out float t) && now - t < 0.15f) return;
        float push = 0f;
        for (int k = 0; k < c.contactCount; k++) push += c.GetContact(k).normalImpulse;
        float force = push / Mathf.Max(1e-4f, Time.fixedDeltaTime);                       // pressing on this part
        float ratio = force / Mathf.Max(0.1f, bodyMass * GravityU);                         // in his body weights
        if (ratio < crushWeight * Mathf.Sqrt(toughness)) return;
        float dt = lastWeight.ContainsKey(body) ? Mathf.Min(0.3f, now - t) : 0.15f;
        lastWeight[body] = now;
        ContactPoint2D cp = c.GetContact(0);
        float over = ratio - crushWeight;
        DentPart(p, cp.point, c.collider, Mathf.Clamp(0.4f + over * 0.25f, 0.4f, 1.5f));
        if (!IsDead)
        {
            Health -= (8f + over * 6f) * dt * p.dmgMult / toughness;
            if (over > 1f && Breakable(p) && !p.broken) Break(p, false, cp.point);
            if (p.key == "Head" && crushedPx.TryGetValue(body, out float cr) && cr >= MaxCrush(p) * 0.7f) { Health = 0f; LogHealth("head crushed"); }
        }
    }

    private void DentPart(Part p, Vector2 point, Collider2D by, float depthPx)
    {
        crushedPx.TryGetValue(p.rb, out float done);
        depthPx = Mathf.Min(depthPx, MaxCrush(p) - done);
        if (depthPx <= 0.2f) return;
        crushedPx[p.rb] = done + depthPx;
        // as wide as what hit him (the flat ground: a broad, shallow dent), within reason
        float basePx = blood.PixelSize(p.rb) * StickmanBlood.CurrentDetail;
        float wide = by != null ? Mathf.Min(by.bounds.extents.x, by.bounds.extents.y) : 0f;
        bool ground = by == null || by.attachedRigidbody == null || by.attachedRigidbody.bodyType == RigidbodyType2D.Static;
        float radiusPx = ground ? 3.5f + depthPx * 0.8f : Mathf.Clamp(wide / Mathf.Max(1e-5f, basePx) * 0.7f, 2.5f, p.limb ? 6f : 10f);
        blood.Dent(p.rb, point, p.rb.worldCenterOfMass - point, depthPx, radiusPx);
    }

    // ================= Friction burns =================
    // Dragged or sliding along the ground, the skin takes it: first it reddens and bruises, then (faster, harder,
    // rougher ground) it scrapes raw, a graze along the way he slid. How much depends on how fast he's sliding, how hard
    // he's pressed into it, and what it is (asphalt and concrete are worst, grass and mud are soft)
    [Header("Crushing")]
    [Tooltip("Impact energy on one body part (joules) that starts to cave it in. Just falling over is about 90 J on the chest (no dent); slammed down hard, 200 J and up")]
    [SerializeField] private float dentEnergy = 110f;
    [Tooltip("Extra joules for each pixel deeper the dent goes")]
    [SerializeField] private float dentEnergyPerPixel = 60f;
    [Tooltip("Something resting on him pressing this many times his whole weight into one part crushes it in, slowly (a boulder five times his weight: 5)")]
    [SerializeField] private float crushWeight = 2.5f;

    [Header("Friction")]
    [Tooltip("How easily sliding along the ground bruises and grazes him (0 = never)")]
    [SerializeField, Range(0f, 3f)] private float frictionBurns = 1f;
    private readonly Dictionary<Rigidbody2D, float> rubbed = new Dictionary<Rigidbody2D, float>();
    private readonly Dictionary<Rigidbody2D, float> lastRub = new Dictionary<Rigidbody2D, float>();

    private static float Roughness(WorldGen.M m)
    {
        switch (m)
        {
            case WorldGen.M.Asphalt: case WorldGen.M.Gravel: case WorldGen.M.Rubble: return 1.3f;
            case WorldGen.M.Concrete: case WorldGen.M.Rock: case WorldGen.M.DeepRock: case WorldGen.M.Brick: return 1.1f;
            case WorldGen.M.TestTop: case WorldGen.M.TestGrid: return 0.9f;
            case WorldGen.M.Wood: case WorldGen.M.Plaster: return 0.6f;
            case WorldGen.M.Dirt: case WorldGen.M.Clay: case WorldGen.M.Topsoil: return 0.45f;
            case WorldGen.M.Grass: return 0.3f;
            case WorldGen.M.Metal: case WorldGen.M.Glass: case WorldGen.M.Tile: return 0.35f;
            default: return 0.8f;
        }
    }

    private void Rub(Rigidbody2D body, Collision2D c)
    {
        if (frictionBurns <= 0f || !partOf.TryGetValue(body, out int bi)) return;
        Part p = parts[bi];
        if (p.gibbed) return;
        if (c.rigidbody != null && c.rigidbody.bodyType == RigidbodyType2D.Dynamic && c.rigidbody.GetComponent<LooseChunk>() == null) return;   // the ground, walls, falling pieces of them
        if (p.key.StartsWith("Foot") && state == State.Normal && !p.severed) return;   // walking on his soles is fine
        float now = Time.time;
        if (lastRub.TryGetValue(body, out float t) && now - t < 0.06f) return;
        float dt = lastRub.ContainsKey(body) ? Mathf.Min(0.2f, now - t) : 0.06f;
        lastRub[body] = now;

        ContactPoint2D cp = c.GetContact(0);
        Vector2 v = body.linearVelocity - (c.rigidbody != null ? c.rigidbody.linearVelocity : Vector2.zero);
        Vector2 along = v - cp.normal * Vector2.Dot(v, cp.normal);
        float slide = along.magnitude / UPM;                                       // m/s across the surface
        if (slide < 0.5f) { if (rubbed.TryGetValue(body, out float r0)) rubbed[body] = Mathf.Max(0f, r0 - dt * 0.5f); return; }
        // how hard he's pressed into it, against his weight
        float press = 0f;
        for (int k = 0; k < c.contactCount; k++) press += c.GetContact(k).normalImpulse;
        press = press / Mathf.Max(1e-4f, Time.fixedDeltaTime) / Mathf.Max(0.1f, body.mass * GravityU);
        press = Mathf.Clamp(press, 0.2f, 4f);
        float rough = World.Instance != null ? Roughness(World.MaterialAt(cp.point - cp.normal * 0.02f * UPM)) : 0.8f;

        float heat = slide * press * rough * frictionBurns * dt;                  // this rub
        float total = (rubbed.TryGetValue(body, out float r) ? r : 0f) + heat;
        rubbed[body] = total;

        // a red, bruised patch where it's rubbing
        float bruise = Mathf.Clamp01(heat * 0.8f + total * 0.05f);
        if (bruise > 0.08f) blood.Bruise(body, cp.point, Mathf.Lerp(1.2f, 2.6f, Mathf.Clamp01(total / 3f)), bruise);
        // fast and hard on rough ground: the skin scrapes off, in a graze along the way he's sliding
        if (heat > 0.35f && total > 0.6f)
        {
            Vector2 dir = along.sqrMagnitude > 1e-6f ? along.normalized : Vector2.right;
            float depth = Mathf.Clamp(heat * 0.35f, 0.15f, 0.7f);        // only the skin: a graze weeps a little, it doesn't pour
            int opened = blood.ScratchWorld(body, cp.point, -dir, Mathf.Clamp(slide * 2.5f, 2f, 7f), depth, heat > 0.9f ? 2 : 1);
            if (opened > 0 && !IsDead) Health -= opened * 0.01f;
        }
    }

    // Walking: each step checks for blood under the foot. Step in a puddle and the next few steps leave prints
    private void Footsteps(float dt, float speed)
    {
        if (!grounded || speed < 0.3f || BloodSystem.Instance == null || blood == null) return;
        stepT += speed * dt / (0.7f * UPM * Mathf.Lerp(0.8f, 1.6f, Mathf.Clamp01(speed / Mathf.Max(0.1f, SprintU))));
        if (stepT < 1f) return;
        stepT -= 1f;
        frontStep = !frontStep;
        Part foot = Find(frontStep ? "Foot_Front" : "Foot_Back");
        if (foot == null || foot.severed) return;
        Vector2 from = foot.rb.position + Vector2.up * 0.1f;
        float best = float.MaxValue;
        Vector2 ground = default;
        CollisionBubbles.Ray(from, Vector2.down, 0.6f);
        int hits = Physics2D.Raycast(from, Vector2.down, worldFilter, groundHits, 0.6f);
        for (int h = 0; h < hits; h++)
            if (IsWorld(groundHits[h].collider) && groundHits[h].distance < best) { best = groundHits[h].distance; ground = groundHits[h].point; }
        if (best == float.MaxValue) return;

        if (BloodSystem.Instance.WetAt(ground, 0.05f))
        {
            bloodyFeet = 10;
            blood.SoakFrom(foot.rb, ground + Vector2.up * 0.02f);
        }
        else if (bloodyFeet > 0 || blood.Wetness(foot.rb) >= 1f)
        {
            BloodSystem.Instance.Footprint(ground, facingRight, bloodyFeet > 0 ? bloodyFeet / 10f : 0.6f);
            if (bloodyFeet > 0) bloodyFeet--;
        }
    }

    // Called by StickmanBodyPart when one of his body parts hits something.
    // Damage comes from how suddenly that part is stopped: a wall stops it dead,
    // a light crate barely slows it, and a boulder flying at him hits like a wall.
    public void PartImpact(Rigidbody2D body, Collision2D c)
    {
        ImpactDent(body, c);
        if (rotDone || c.contactCount == 0 || parts.Count == 0 || !partOf.TryGetValue(body, out int idx)) return;
        if (c.collider.transform.IsChildOf(transform) && !parts[idx].severed && !IsSeveredCollider(c.collider)) return;
        Rigidbody2D other = c.rigidbody;
        if (other != null && other.GetComponent<LooseChunk>() != null) return; // falling pieces of the world deal their own damage
        bool moving = other != null && other.bodyType == RigidbodyType2D.Dynamic;
        Part p = parts[idx];
        // On his feet, his feet and legs meeting the ground is just walking and landing (Land works out falls)
        if (state != State.Ragdoll && !moving && !p.severed && (p.key.StartsWith("Foot") || p.key.StartsWith("Shin"))) return;

        ContactPoint2D cp = c.GetContact(0);
        float speed = Mathf.Abs(Vector2.Dot(c.relativeVelocity, cp.normal));
        float share = moving ? other.mass / (other.mass + p.mass) : 1f;
        float dv = speed * share;                                  // how fast this part gets stopped or shoved
        float safe = safeImpactSpeed * Mathf.Sqrt(Hurt(everythingElseNearDeath));
        if (dv < safe || Time.time - p.lastImpact < 0.12f) return;
        p.lastImpact = Time.time;

        float damage = Mathf.Pow(dv - safe, 1.5f) * impactDamage;
        if (p.severed) { HurtLimb(p, damage, cp.point); return; }    // a loose limb hitting things: he doesn't feel it
        if (state != State.Ragdoll)
        {
            // The physics already pushed him; this is just the hurt (and maybe the fall)
            TakeHit(Vector2.zero, damage, cp.point);
            return;
        }

        float dealt = Wound(p, damage, cp.point, true, true, true, true);
        if (dealt <= 0f) return;
        Vector2 outward = Vector2.Dot(cp.normal, p.rb.worldCenterOfMass - cp.point) < 0f ? -cp.normal : cp.normal;
        if (BloodSystem.Instance != null && Random.value < BloodScale * 2f)
            BloodSystem.Instance.Spray(cp.point, outward, dealt / 50f * BloodScale, Vector2.zero, 70f);
        consciousness = Mathf.Min(consciousness, Awareness(dealt));
        CameraFollow.Shake(Mathf.Clamp01(dealt / 60f) * 0.5f);
        if (Time.time > impactLogNext || IsDead)
        {
            LogHealth($"{p.key} slammed at {dv:0.0} m/s, {dealt:0} damage" + (IsDead ? ", DEAD" : ""));
            impactLogNext = Time.time + 0.3f;
        }
    }

    // Go limp with no knockback and no reflexes
    public void GoLimp() => GoRagdoll(Vector2.zero, 0f, parts[torso].rb.position);

    // Sent by RagdollBuilder when you grab him with the mouse: he struggles a little
    private void OnGrabbed() => GoRagdoll(Vector2.zero, 0.5f, parts[torso].rb.position);

    // ================= Input =================
    private void Update()
    {
        using var perf = PerfLog.Time(this, "Update");
        if (!playerControlled || IsPuppet) return;      // an AI (or another script) sets the inputs instead
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        moveInput = 0f;
        if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) moveInput -= 1f;
        if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) moveInput += 1f;
        sprintHeld = kb.leftShiftKey.isPressed;
        rollHeld = kb.sKey.isPressed || kb.downArrowKey.isPressed;
        // No jumping while he's knocked down, getting up, or dead
        if ((kb.spaceKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) && state == State.Normal && !IsDead) jumpBuffer = 0.12f;

        if (kb.pKey.wasPressedThisFrame) GoLimp();
        if (kb.hKey.wasPressedThisFrame) LogHealth("H pressed");
        if (kb.fKey.wasPressedThisFrame && showHealthDebug && !IsDead) { Eat(25f); Debug.Log($"[Stickman] Ate something: energy {Energy:0}%", this); }
        if (kb.rKey.wasPressedThisFrame && IsDead) Revive();
    }

    private void Revive()
    {
        Reattach();
        UndoRot();
        Health = maxHealth;
        knockout = 0f;
        foreach (Part p in parts)
        {
            p.wound = 0f; p.bleed = 0f; Mend(p);
            p.artery = 0f; p.arteryName = null; p.tendonCut = false; p.clotted = false; p.internalBleed = 0f;
        }
        Unkink();
        lungPuncture = lungDamage = heartDamage = liverDamage = 0f;
        ResetShots();
        crushedPx.Clear();
        windT = 0f; coughKick = 0f;
        Energy = 100f;
        BreathRate = breathRate.x;
        Stamina = MaxStamina;
        Fatigue = 0f;
        Winded = false;
        BloodLost = 0f;
        HeartRate = restingHeartRate;
        passedOut = false;
        if (blood != null) blood.Clean();
        organsOut.Clear();
        LogHealth("revived");
    }


    // On-screen health readout (top left of the Game view)
    private GUIStyle debugStyle;
    private string guiText;
    private float guiNext;
    private void OnGUI()
    {
        if (!DebugOverlay.Show()) return;                       // hidden unless F3
        DiagnosticsGUI();
        if (!showHealthDebug || !Application.isPlaying || !playerControlled) return;
        if (debugStyle == null) debugStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true };

        float hp = maxHealth > 0f ? Health / maxHealth : 0f;
        Rect box = new Rect(10, 10, 300, 400);
        GUI.Box(box, GUIContent.none);

        // Health bar: green when healthy, red near death
        Rect bar = new Rect(20, 20, 240, 18);
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(bar, Texture2D.whiteTexture);
        GUI.color = Color.Lerp(Color.red, Color.green, hp);
        GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * hp, bar.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        // The text is rebuilt 5 times a second, not every GUI call (building these strings every frame made garbage and cost frames)
        if (Time.unscaledTime >= guiNext || guiText == null)
        {
            guiNext = Time.unscaledTime + 0.2f;
            string stateText = IsDead ? (rotDone ? "<color=red>DEAD</color>, skeleton (R to revive)"
                                                 : $"<color=red>DEAD</color>, {DecompositionStage} {RotAmount * 100f:0}%, {BodyTemperature:0.0} °C (R to revive)") : state.ToString();
            Part worst = null;
            foreach (Part p in parts) if (worst == null || p.wound > worst.wound) worst = p;
            string woundText = worst != null && worst.wound > 0.01f ? $"Worst wound: {worst.key} {worst.wound * 100f:0}%" : "No wounds";
            woundText += $"\nBlood {BloodLeft:0.0} L ({(1f - BloodLossShare) * 100f:0}%) class {ShockClass}   heart {HeartRate:0} bpm";
            string arteries = "";
            foreach (Part p in parts) if (p.artery > 0f && p.arteryName != null) arteries += (arteries.Length > 0 ? ", " : "") + p.arteryName;
            if (arteries.Length > 0) woundText += $"\n<color=red>Artery cut: {arteries}</color>";
            woundText += $"\nBreathing {BreathRate:0}/min" + (lungDamage > 0.01f ? $"   <color=orange>lung {lungDamage * 100f:0}%</color>" : "")
                       + (RibsBroken ? "   <color=orange>ribs broken</color>" : "") + (windT > 0f ? "   <color=yellow>winded</color>" : "");
            woundText += $"\nEnergy {Mathf.Max(0f, Energy):0}%" + (Energy <= 0f ? "   <color=red>starving</color>" : Hunger > 0f ? "   <color=yellow>hungry</color>" : "") + "   (F: eat)";
            string tendons = "";
            foreach (Part p in parts) if (p.tendonCut) tendons += (tendons.Length > 0 ? ", " : "") + p.key;
            if (tendons.Length > 0) woundText += $"\n<color=orange>Tendon cut: {tendons}</color>";
            if (BleedingPerMinute > 0.005f) woundText += $"\n<color=red>Bleeding {BleedingPerMinute:0.00} L/min</color>";
            if (passedOut) woundText += "   <color=yellow>passed out</color>";
            if (knockout > 0f) woundText += $"   <color=yellow>KO {knockout:0.0}s</color>";
            string brokenText = "";
            foreach (Part p in parts) if (p.broken) brokenText += (brokenText.Length > 0 ? ", " : "") + p.key;
            if (brokenText.Length > 0) woundText += $"\n<color=orange>Broken: {brokenText}</color>";
            if (Winded) woundText += "\n<color=orange>Out of breath</color>";
            guiText = $"<b>HP {Health:0} / {maxHealth:0}</b>   injury {Injury * 100f:0}%   breath {Mathf.Max(0f, Stamina):0}  fatigue {Fatigue:0}%\n" +
            $"Speed {Hurt(speedNearDeath) * 100f:0}%   Jump {Hurt(jumpNearDeath) * 100f:0}%\n" +
            $"Get-up {Hurt(getUpNearDeath) * 100f:0}%   Reflexes {Hurt(reflexesNearDeath) * 100f:0}%\n" +
            $"Everything else {Hurt(everythingElseNearDeath) * 100f:0}%\n" +
            woundText + "\n" +
            $"State: {stateText}" + (state == State.Ragdoll ? $"   awake {consciousness * 100f:0}%" : "") +
            (Health <= maxHealth * noSprintBelow && !IsDead ? "\n<color=orange>Too hurt to sprint</color>" : "");
        }
        // Stamina bar under the health bar
        // Breath bar under the health bar; the dark end is what fatigue has taken away
        float st = MaxStamina > 0f ? Mathf.Clamp01(Stamina / MaxStamina) : 0f;
        float fat = Fatigue / 100f;
        Rect sbar = new Rect(20, 40, 240, 6);
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(sbar, Texture2D.whiteTexture);
        GUI.color = Winded ? new Color(1f, 0.4f, 0.2f) : new Color(1f, 0.85f, 0.3f);
        GUI.DrawTexture(new Rect(sbar.x, sbar.y, sbar.width * st, sbar.height), Texture2D.whiteTexture);
        GUI.color = new Color(0.25f, 0.2f, 0.15f, 0.9f);
        GUI.DrawTexture(new Rect(sbar.x + sbar.width * (1f - fat), sbar.y, sbar.width * fat, sbar.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUI.Label(new Rect(20, 48, 285, 360), guiText, debugStyle);
    }

    private Part Find(string key) => keyIndex.TryGetValue(key, out int i) ? parts[i] : null;

    // ================= Physics =================
    private void FixedUpdate()
    {
        using var perf = PerfLog.Time(this, "FixedUpdate");
        float dt = Time.fixedDeltaTime;
        if (parts.Count == 0 || IsPuppet) return;                   // a puppet is moved by its owner, not simulated here
        using (PerfLog.Section("Body: HeartStep")) HeartStep(dt);
        using (PerfLog.Section("Body: BreathStep")) BreathStep(dt);
        using (PerfLog.Section("Body: Bleeding")) Bleeding(dt);
        using (PerfLog.Section("Body: OrgansStep")) OrgansStep(dt);
        using (PerfLog.Section("Body: LimbRot")) LimbRot(dt);
        using (PerfLog.Section("Body: StaminaStep")) StaminaStep(dt);
        using (PerfLog.Section("Body: EnergyStep")) EnergyStep(dt);
        using (PerfLog.Section("Body: HealStep")) HealStep(dt);
        using (PerfLog.Section("Body: BonesStep")) BonesStep(dt);
        if (IsDead && state != State.Ragdoll) GoRagdoll(Vector2.zero, 0f, parts[torso].rb.position); // dropped dead on his feet
        using (PerfLog.Section("Body: MotionStep")) MotionStep(dt);
    }

    // The hit goes into the body part that was struck, and the joints pass it on to the rest,
    // so a head shot snaps the head back and a hit to the shin sweeps the leg.
    private void ApplyHit(Vector2 knockback, Vector2 hitPoint)
    {
        if (knockback.sqrMagnitude < 1e-4f) return;

        Part hit = parts[torso];
        float best = float.MaxValue, total = 0f;
        foreach (Part p in parts)
        {
            if (p.severed) continue;
            total += p.mass;
            Vector2 closest = p.col != null ? p.col.ClosestPoint(hitPoint) : p.rb.position;
            float d = (closest - hitPoint).sqrMagnitude;
            if (d < best) { best = d; hit = p; }
        }

        // A small part can't take the whole hit without flying off, so cap it and pass the rest on
        Vector2 focused = knockback * hitFocus * total;
        float cap = hit.mass * 4f * knockback.magnitude;
        Vector2 intoPart = Vector2.ClampMagnitude(focused, cap);
        Vector2 passedOn = (focused - intoPart) / Mathf.Max(0.01f, total - hit.mass);

        foreach (Part p in parts)
            if (!p.severed) p.rb.linearVelocity += knockback * (1f - hitFocus) + (p == hit ? Vector2.zero : passedOn);
        hit.rb.AddForceAtPosition(intoPart, hitPoint, ForceMode2D.Impulse);
    }
}
