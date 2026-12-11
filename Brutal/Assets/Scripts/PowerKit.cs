// Shared pieces for the powers: the base every power script builds on (keys, aiming, a punch, the hint line), and
// PowerFx, the world helpers (shoves, knockdowns, impulses that wait while time is frozen, see-through effects).
// Every power script sits on him all the time and does nothing unless it's the power you've chosen.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public abstract partial class PowerBehaviour : MonoBehaviour
{
    protected HumanBody body; protected HumanMotion motion; protected HumanHealth health;
    protected HumanPowers pw => HumanPowers.Instance;
    public abstract string Id { get; }
    public virtual bool On => pw != null && pw.Chosen == Id && pw.Has(Id);
    bool wasOn;

    // upgrades: a1..a3 left branch, as1..as2 its side branch, b1..b3 right branch, bs1..bs2 its side branch, cap the top
    protected bool H(string s) => pw != null && pw.Has(Id + "." + s);
    protected int A => H("a3") ? 3 : H("a2") ? 2 : H("a1") ? 1 : 0;
    protected int AS => H("as2") ? 2 : H("as1") ? 1 : 0;
    protected int B => H("b3") ? 3 : H("b2") ? 2 : H("b1") ? 1 : 0;
    protected int BS => H("bs2") ? 2 : H("bs1") ? 1 : 0;
    protected bool Cap => H("cap");

    protected bool Alive => health == null || !health.IsDead;
    protected bool Ready => On && Alive && !HumanPowers.MenuOpen && HumanPowers.ClosedFrame != Time.frameCount && Keyboard.current != null;
    protected static Keyboard K => Keyboard.current;
    protected bool Tap(UnityEngine.InputSystem.Controls.KeyControl k) => Ready && k.wasPressedThisFrame;
    protected bool Hold(UnityEngine.InputSystem.Controls.KeyControl k) => Ready && k.isPressed;
    protected bool Let(UnityEngine.InputSystem.Controls.KeyControl k) => Ready && k.wasReleasedThisFrame;

    protected BonePart Pelvis => body[Bone.Pelvis];
    protected BonePart Chest => body[Bone.Chest];
    protected Vector3 Centre => Chest.t.position;
    protected Vector3 Velocity => Pelvis.rb != null ? Pelvis.rb.linearVelocity : Vector3.zero;

    // the scripts for powers you haven't chosen switch themselves off (no Update, FixedUpdate or OnGUI each frame);
    // choosing a power wakes them all to check again
    static readonly List<PowerBehaviour> all = new List<PowerBehaviour>();
    public static void WakeAll() { foreach (var b in all) if (b != null) b.enabled = true; }

    protected virtual void Awake()
    {
        all.Add(this);
        body = GetComponent<HumanBody>(); motion = GetComponent<HumanMotion>(); health = GetComponent<HumanHealth>();
    }

    protected virtual void Update()
    {
        bool on = On && body != null && body.parts != null;
        if (on != wasOn) { wasOn = on; if (on) Begin(); else { End(); EndCarry(); Unequip(false); } }
        if (!on) { if (body != null && body.parts != null) enabled = false; return; }
        Tick(Time.deltaTime);
        if (Capacity > 0f || carried != null || chunk != null) CarryKeys(Time.deltaTime);
        TickPunch();
    }

    protected virtual void FixedUpdate()
    {
        if (!wasOn || body == null || body.parts == null) return;
        Step(Time.fixedDeltaTime);
        if (Capacity > 0f || carried != null || chunk != null) Carry(Time.fixedDeltaTime);
    }

    protected virtual void Begin() { }      // this power was just chosen (or he spawned with it)
    protected virtual void End() { }        // another power was chosen: undo everything
    protected virtual void Tick(float dt) { }
    protected virtual void Step(float dt) { }
    protected virtual string Hint() => "";
    void OnDestroy() { all.Remove(this); if (wasOn) End(); }

    static GUIStyle hintStyle;
    void OnGUI()
    {
        if (!wasOn || HumanPowers.MenuOpen || Event.current.type != EventType.Repaint) return;   // drawn once a frame
        string h = Hint();
        if (string.IsNullOrEmpty(h)) return;
        if (hintStyle == null) { hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 16 }; hintStyle.normal.textColor = Color.white; }
        var st = hintStyle;
        GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.Label(new Rect(21, Screen.height - 69, 900, 26), h, st);
        GUI.color = Color.white; GUI.Label(new Rect(20, Screen.height - 70, 900, 26), h, st);
    }

    // ------------------------------------------------------------------ aiming (from the camera, past him)
    protected Ray AimRay
    {
        get
        {
            var c = Camera.main;
            if (c == null) return new Ray(Centre, Quaternion.Euler(0f, motion.Facing, 0f) * Vector3.forward);
            return new Ray(c.transform.position, c.transform.forward);
        }
    }
    protected Vector3 AimDir => AimRay.direction;
    static readonly RaycastHit[] aimHits = new RaycastHit[32];
    // the first thing the aim hits that isn't him, within range of him
    protected bool AimHit(float range, out RaycastHit hit)
    {
        var r = AimRay;
        float extra = Vector3.Distance(r.origin, Centre);
        CollisionBubbles.Ray(r.origin, r.direction, range + extra);
        int n = Physics.RaycastNonAlloc(r, aimHits, range + extra, ~0, QueryTriggerInteraction.Ignore);
        hit = default; float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var h = aimHits[i];
            if (HumanBody.BodyOf(h.collider) == body) continue;
            if (h.distance < best) { best = h.distance; hit = h; }
        }
        return best < float.MaxValue && Vector3.Distance(hit.point, Centre) <= range;
    }
    protected Vector3 AimPoint(float range)
    {
        if (AimHit(range, out var h)) return h.point;
        return Centre + AimDir * range;
    }
    protected HumanBody AimBody(float range, out BonePart part)
    {
        part = null;
        if (!AimHit(range, out var h)) return null;
        part = HumanBody.PartOf(h.collider);
        return HumanBody.BodyOf(h.collider);
    }

    // ------------------------------------------------------------------ moving him
    protected void AddVelocity(Vector3 v) { foreach (var p in body.parts) if (p.rb != null && !p.severed) p.rb.AddForce(v, ForceMode.VelocityChange); }
    protected void SetVelocity(Vector3 v) { foreach (var p in body.parts) if (p.rb != null && !p.severed) p.rb.linearVelocity = v; }
    // move all of him at once, standing where he was, still
    protected void Teleport(Vector3 pelvisTo)
    {
        Vector3 off = pelvisTo - Pelvis.t.position;
        foreach (var p in body.parts)
        {
            if (p.severed || p.rb == null) continue;
            p.rb.position += off; p.t.position += off;
            if (!p.rb.isKinematic) { p.rb.linearVelocity = Vector3.zero; p.rb.angularVelocity = Vector3.zero; }
        }
    }
    // the floor (or whatever is under) a point
    // (the nearest thing under it that isn't a person: the ray used to stop at his own body and give up, which in the
    // open world put the ground at height 0, somewhere in the air or deep underground)
    static readonly RaycastHit[] groundHits = new RaycastHit[16];
    protected static Vector3 Ground(Vector3 at, float up = 1.5f)
    {
        CollisionBubbles.Ray(at + Vector3.up * up, Vector3.down, up + 20f);
        int n = Physics.RaycastNonAlloc(at + Vector3.up * up, Vector3.down, groundHits, up + 20f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue; Vector3 p = new Vector3(at.x, 0f, at.z);
        for (int i = 0; i < n; i++)
        {
            var h = groundHits[i];
            if (h.distance >= best || HumanBody.BodyOf(h.collider) != null || (h.rigidbody != null && !h.rigidbody.isKinematic)) continue;
            best = h.distance; p = h.point;
        }
        return p;
    }
    // gone from the world for a moment (a cloud, puddles): hidden, nothing can hit him, held where he is
    protected bool Hidden { get; private set; }
    protected void Hide(bool on)
    {
        Hidden = on;
        foreach (var p in body.parts)
        {
            if (p.severed) continue;
            p.SetVisible(!on);
            if (p.rb != null) { p.rb.isKinematic = on; if (!on) { p.rb.linearVelocity = Vector3.zero; p.rb.angularVelocity = Vector3.zero; } }
            if (p.col != null) p.col.enabled = !on;
        }
        motion.noControl = on;
    }
    protected void Accelerate(Vector3 a) { foreach (var p in body.parts) if (p.rb != null && !p.severed) p.rb.AddForce(a, ForceMode.Acceleration); }

    // ------------------------------------------------------------------ the punch every power has (F)
    // the right arm shoots out where you aim; whatever the hand meets in the next moment gets hit
    protected virtual bool HasPunch => true;
    protected virtual float PunchForce => 1.6f;
    // how big a hole a punch knocks in walls and the floor (metres; 0 none). Density sets it by Iron level.
    protected virtual float PunchCrater => 0f;
    // how hard a punch throws what it hits (Giant, Micro Punch II: a tiny fist that sends people flying)
    protected virtual float PunchKnock => 1f;
    protected virtual void OnPunch(BonePart target, HumanBody who, Vector3 at, Vector3 dir) { }

    // A punch in three beats, each driven through his body so it reads at a glance:
    //  wind-up (0 to 0.1 s): the fist pulls back, shoulders turn away, weight shifts back
    //  strike (0.1 to 0.28 s): shoulders whip round, he lunges a half step in, the fist snaps out along your aim
    //  follow-through: the arm stays out a moment, then he settles
    // Landing it: a burst of dust and a ring off whatever it hit, a camera kick as hard as the punch, and on walls and
    // the floor a crater as big as PunchCrater.
    // With punch clips (HumanClips, mocap.py --punch) it's a recorded punch instead: the clip moves him, and it hits
    // around the clip's own landing moment. Without them, or when he can't play one (a jump, a power posing him), the
    // three beats above.
    float punchT = -1f; bool punchLanded; Vector3 punchDir; int punchSide = -1;   // left and right in turn
    bool mocapPunch, brainPunch; HumanClips clips;
    // the prologue's hidden force (Scene 13): his punches hit this many times harder and throw people this fast (m/s)
    public static float SurgeForce = 1f, SurgeKnock = 0f;
    static readonly Collider[] punchCols = new Collider[16];
    const float WindUp = 0.1f, StrikeEnd = 0.28f, PunchEnd = 0.5f;
    void TickPunch()
    {
        if (!HasPunch || CarryBusy) return;
        if (punchT < 0f && Tap(K.fKey))
        {
            punchSide = -punchSide;
            // that hand's gone, or holding a weapon: the other one (neither free: no punch)
            bool Free(int s) => !body[s > 0 ? Bone.HandR : Bone.HandL].severed && !motion.HandBusy(s);
            if (!Free(punchSide)) punchSide = -punchSide;
            if (Free(punchSide))
            {
                punchT = 0f; punchLanded = false; punchDir = AimDir;
                if (clips == null) clips = GetComponent<HumanClips>();
                brainPunch = motion.BrainOn && motion.BrainPunch(punchSide, AimDir);   // the brain throws it (HumanBrain)
                mocapPunch = !brainPunch && clips != null && clips.enabled && clips.Punch(punchSide);
            }
        }
        if (punchT < 0f) return;
        punchT += Time.deltaTime;
        var hand = body[punchSide > 0 ? Bone.HandR : Bone.HandL];
        if (hand.severed) { punchT = -1f; Aim(false); return; }
        if (brainPunch)
        {
            // the brain throws it: watch for what the fist meets while it lands
            if (!motion.BrainPunchActive) { punchT = -1f; brainPunch = false; return; }
            if (!punchLanded && motion.BrainPunchStriking) PunchContact(hand, Mathf.Clamp(PunchForce / 1.6f, 0.6f, 3f));
            return;
        }
        if (mocapPunch)
        {
            // the clip throws it: just watch for what the fist meets while it lands
            if (!clips.PunchActive) { punchT = -1f; mocapPunch = false; return; }
            punchDir = AimDir;
            if (!punchLanded && clips.PunchStriking) PunchContact(hand, Mathf.Clamp(PunchForce / 1.6f, 0.6f, 3f));
            return;
        }
        float k = Mathf.Clamp(PunchForce / 1.6f, 0.6f, 3f);                         // stronger punches move him more
        Vector3 flat = new Vector3(punchDir.x, 0f, punchDir.z).normalized;
        var chest = Chest.rb;
        if (punchT < WindUp)
        {
            // wind up: fist back, shoulders turned away
            Aim(false);
            if (hand.rb != null) hand.rb.AddForce((-punchDir * 35f + Vector3.up * 6f) * body.Size, ForceMode.Acceleration);
            if (chest != null) chest.AddTorque(Vector3.up * 40f * k * punchSide, ForceMode.Acceleration);
        }
        else if (punchT < StrikeEnd)
        {
            // strike: shoulders whip round, a lunge in, the fist snaps out
            Aim(true);
            float f = 1f - (punchT - WindUp) / (StrikeEnd - WindUp);
            if (hand.rb != null) hand.rb.AddForce(punchDir * 110f * f * body.Size, ForceMode.Acceleration);
            if (chest != null) chest.AddTorque(-Vector3.up * 90f * k * f * punchSide, ForceMode.Acceleration);
            if (punchT - Time.deltaTime < WindUp && Pelvis.rb != null)
                foreach (var p in body.parts) if (p.rb != null && !p.severed) p.rb.AddForce(flat * 1.4f * Mathf.Min(k, 1.6f) * body.Size, ForceMode.VelocityChange);
        }
        else Aim(punchT < StrikeEnd + 0.12f);

        if (!punchLanded && punchT > WindUp && punchT < StrikeEnd + 0.04f) PunchContact(hand, k);
        if (punchT > PunchEnd) { punchT = -1f; Aim(false); }
    }
    void PunchContact(BonePart hand, float k)
    {
        {
            int n = Physics.OverlapSphereNonAlloc(hand.t.position, 0.16f * body.Size, punchCols, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n && !punchLanded; i++)
            {
                var c = punchCols[i];
                var hb = HumanBody.BodyOf(c);
                if (hb == body) continue;
                Vector3 at = c.ClosestPoint(hand.t.position), dir = punchDir;
                Vector3 normal = (hand.t.position - at).sqrMagnitude > 1e-6f ? (hand.t.position - at).normalized : -dir;
                var part = HumanBody.PartOf(c);
                if (part != null)
                {
                    PowerFx.Hit(part, at, dir, PunchForce * SurgeForce); OnPunch(part, hb, at, dir); punchLanded = true;
                    if (SurgeKnock > 0f && hb != null)
                    {
                        PowerFx.Launch(hb, (new Vector3(dir.x, 0f, dir.z).normalized + Vector3.up * 0.3f) * SurgeKnock); PowerFx.Knock(hb);
                        if (HumanCamera.Main != null) HumanCamera.Main.Shake(0.5f, at);
                    }
                }
                else
                {
                    if (c.attachedRigidbody != null && c.GetComponent<VoxelHit>() == null) { PowerFx.Impulse(c.attachedRigidbody, dir * 6f * PunchForce * PunchKnock, at); punchLanded = true; }
                    else { punchLanded = true; PowerWave.Crater(at, normal, PunchCrater, c); }   // a wall, a pillar, the floor
                }
                if (punchLanded)
                {
                    PowerWave.Impact(at, normal, k);
                    if (hand.rb != null && !hand.rb.isKinematic) hand.rb.linearVelocity *= 0.2f;   // the fist stops dead (a clip's is placed, not pushed)
                }
            }
        }
    }
    void Aim(bool on) { if (punchSide > 0) motion.aimR = on; else motion.aimL = on; }

    // ------------------------------------------------------------------ every power, put on him when he spawns
    public static void AddAll(GameObject go)
    {
        go.AddComponent<PowerBasic>();
        go.AddComponent<PowerDensity>();
        go.AddComponent<PowerBones>();
        go.AddComponent<PowerOoze>();
        go.AddComponent<PowerGiant>();
        go.AddComponent<PowerSwarm>();
        go.AddComponent<PowerSpeed>();
        go.AddComponent<PowerFlight>();
    }
}

// The punch (F) for when the chosen power doesn't bring its own: Regeneration, or no power chosen yet. Every other
// power has the same punch built in (Elastic has its rubber punch).
public class PowerBasic : PowerBehaviour
{
    public override string Id => "basic";
    public override bool On => pw != null && (pw.Chosen == "" || pw.Chosen == HumanPowers.Regen);
}

// a simple cooldown
public struct Cooldown
{
    float ready;
    public bool Ok => Time.time >= ready;
    public float Left => Mathf.Max(0f, ready - Time.time);
    public void Use(float seconds) { ready = Time.time + seconds; }
}

public static class PowerFx
{
    // ------------------------------------------------------------------ pushes that respect time being frozen
    // a rigidbody frozen in time (Time power) saves hits up and takes them all when time starts again
    static readonly Dictionary<Rigidbody, Vector3> held = new Dictionary<Rigidbody, Vector3>();
    public static readonly HashSet<Rigidbody> TimeFrozen = new HashSet<Rigidbody>();
    public static void Impulse(Rigidbody rb, Vector3 impulse, Vector3 at)
    {
        if (rb == null) return;
        if (TimeFrozen.Contains(rb)) { held.TryGetValue(rb, out var v); held[rb] = v + impulse; return; }
        CorpseFreeze.Wake(rb);
        rb.AddForceAtPosition(impulse, at, ForceMode.Impulse);
    }
    public static Vector3 TakeHeld(Rigidbody rb) { if (held.TryGetValue(rb, out var v)) { held.Remove(rb); return v; } return Vector3.zero; }

    // ------------------------------------------------------------------ who and what is near a point
    static readonly Collider[] cols = new Collider[128];
    public static readonly List<HumanBody> People = new List<HumanBody>();
    public static readonly List<Rigidbody> Things = new List<Rigidbody>();   // loose rigidbodies that aren't part of a person
    // fills People and Things (at most 20 things: the perf rules), never including 'self'
    public static void Near(Vector3 c, float r, HumanBody self)
    {
        People.Clear(); Things.Clear();
        int n = Physics.OverlapSphereNonAlloc(c, r, cols, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var col = cols[i];
            var hb = HumanBody.BodyOf(col);
            if (hb != null) { if (hb != self && People.Count < 20 && !People.Contains(hb)) People.Add(hb); continue; }
            var rb = col.attachedRigidbody;
            if (rb == null || rb.isKinematic || Things.Count >= 20 || Things.Contains(rb)) continue;
            Things.Add(rb);
        }
    }

    // ------------------------------------------------------------------ shoves and knockdowns
    // everything within r of c gets pushed away, harder near the middle. knock: people fall over. hurt: blunt damage.
    public static void Shove(Vector3 c, float r, float speed, HumanBody self, float up = 0.3f, bool knock = true, float hurt = 0f)
    {
        Near(c, r, self);
        foreach (var hb in People)
        {
            Vector3 d = hb[Bone.Pelvis].t.position - c; float k = 1f - Mathf.Clamp01(d.magnitude / r) * 0.6f;
            d.y = 0f; d = (d.sqrMagnitude > 0.0001f ? d.normalized : Vector3.forward) + Vector3.up * up;
            Launch(hb, d * speed * k);
            if (knock) Knock(hb);
            if (hurt > 0f) { var h = hb.GetComponent<HumanHealth>(); if (h != null) h.Blunt(hb[Bone.Chest], hurt * k); }
        }
        foreach (var rb in Things)
        {
            Vector3 d = rb.worldCenterOfMass - c; float k = 1f - Mathf.Clamp01(d.magnitude / r) * 0.6f;
            d = (d.sqrMagnitude > 0.0001f ? d.normalized : Vector3.forward) + Vector3.up * up;
            CorpseFreeze.Wake(rb);
            if (!TimeFrozen.Contains(rb)) rb.AddForce(d * speed * k, ForceMode.VelocityChange);
        }
    }
    // move a whole person (or one loose object) by an offset
    public static void Move(HumanBody hb, Vector3 off)
    {
        foreach (var p in hb.parts) if (!p.severed && p.rb != null) { p.rb.position += off; p.t.position += off; }
    }
    public static void MoveRb(Rigidbody rb, Vector3 off) { rb.position += off; rb.transform.position += off; }
    // a push in a cone in front of a point (dir), angle in degrees either side
    public static void ConePush(Vector3 c, Vector3 dir, float r, float angle, float speed, HumanBody self, bool knock)
    {
        Near(c, r, self);
        float cos = Mathf.Cos(angle * Mathf.Deg2Rad);
        foreach (var hb in People)
        {
            Vector3 d = hb[Bone.Chest].t.position - c;
            if (Vector3.Dot(d.normalized, dir) < cos) continue;
            Launch(hb, (dir + Vector3.up * 0.3f) * speed * (1f - 0.5f * d.magnitude / r));
            if (knock) Knock(hb);
        }
        foreach (var rb in Things)
        {
            Vector3 d = rb.worldCenterOfMass - c;
            if (Vector3.Dot(d.normalized, dir) < cos || TimeFrozen.Contains(rb)) continue;
            CorpseFreeze.Wake(rb);
            rb.AddForce((dir + Vector3.up * 0.3f) * speed * (1f - 0.5f * d.magnitude / r), ForceMode.VelocityChange);
        }
    }
    // the person a rigidbody belongs to, or null
    public static HumanBody Owner(Rigidbody rb) => rb == null ? null : HumanBody.BodyOf(rb.GetComponent<Collider>());
    public static void Launch(HumanBody hb, Vector3 v)
    {
        foreach (var p in hb.parts) if (p.rb != null && !p.severed && !TimeFrozen.Contains(p.rb)) { CorpseFreeze.Wake(p.rb); p.rb.AddForce(v, ForceMode.VelocityChange); }
    }
    // a cut that bleeds without taking anything off (depth about 0.3 to 2)
    public static void Damage(BonePart p, Vector3 at, Vector3 dir, float depth)
    {
        if (p == null || p.gone) return;
        var hb = p.t.GetComponentInParent<HumanBody>(); if (hb == null) return;
        var h = hb.GetComponent<HumanHealth>(); var g = hb.GetComponent<HumanGore>();
        if (h != null) { h.At(at); h.Wound(p, 18f * depth, DamageKind.Cut); }
        p.bleed += 0.25f * depth;
        if (g != null) g.BlastWound(p, at, dir, 0.2f * depth);
    }
    // plain-named effects the powers use (they call the game's existing damage code)
    public static void Hit(BonePart p, Vector3 at, Vector3 dir, float force) { if (p != null && !p.gone) HumanDamage.Punch(p, at, dir, force); }
    public static void Detach(BonePart p, Vector3 at, Vector3 dir, float force = 1f) { if (p != null && !p.gone) HumanDamage.Slash(p, at, dir, force); }
    public static void Burst(BonePart p, Vector3 at, Vector3 dir, float force) { if (p != null && !p.gone) HumanDamage.Blast(p, at, dir, force); }
    public static void Pressure(BonePart p, float force) { var h = HealthOf(p); if (h != null) h.Blunt(p, force); }
    public static void Weaken(BonePart p) { var h = HealthOf(p); if (h != null && !p.IsTorso && p.id != Bone.Head) h.Break(p); }
    public static void Remove(BonePart p) { var h = HealthOf(p); if (h != null && p.id != Bone.Pelvis) h.Sever(p); }
    public static HumanHealth HealthOf(BonePart p) => p == null || p.t == null ? null : p.t.GetComponentInParent<HumanHealth>();

    // the nearest part of a person to a point
    public static BonePart Nearest(HumanBody hb, Vector3 at)
    {
        BonePart best = null; float bd = float.MaxValue;
        foreach (var p in hb.parts) if (!p.severed && !p.gone && p.t != null) { float d = (p.t.position - at).sqrMagnitude; if (d < bd) { bd = d; best = p; } }
        return best;
    }

    public static void Knock(HumanBody hb)
    {
        var m = hb.GetComponent<HumanMotion>();
        if (m != null && !m.steadfast) m.Knock();
    }

    // ------------------------------------------------------------------ see-through effects (bubbles, flashes)
    static Material fxMat; static Mesh sphere;
    public static Material Mat
    {
        get
        {
            if (fxMat == null)
            {
                var sh = Shader.Find("Human/PowerFx");
                fxMat = sh != null ? new Material(sh) : new Material(HumanBody.SharedMaterial());
                fxMat.enableInstancing = true;
            }
            return fxMat;
        }
    }
    public static Mesh Sphere
    {
        get
        {
            if (sphere == null)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere = g.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(g);
            }
            return sphere;
        }
    }
    // make the material and meshes now (at the start) rather than the first time a power uses them
    public static void Warm() { var m = Mat; var s = Sphere; var c = Cube; var r = Runner; }
    static MaterialPropertyBlock mpb;
    // one frame of a see-through ball
    // ------------------------------------------------------------------ level of detail (rule 6)
    // effects further than this from the camera, or behind it, aren't drawn. Small things go sooner than big ones.
    public static float DrawDistance = 60f;
    static Transform camT; static int camFrame = -1;
    public static bool Visible(Vector3 at, float radius)
    {
        if (camFrame != Time.frameCount) { camFrame = Time.frameCount; var c = Camera.main; camT = c != null ? c.transform : null; }
        if (camT == null) return true;
        Vector3 d = at - camT.position; float dist = d.magnitude;
        if (dist > DrawDistance * Mathf.Clamp(radius * 4f, 0.25f, 1.5f) + radius) return false;      // far and small
        if (dist > radius + 2f && Vector3.Dot(d, camT.forward) < -radius) return false;              // behind the camera
        return true;
    }

    public static void Ball(Vector3 at, float radius, Color col, float glow = 0f, float rim = 1f)
    {
        if (!Visible(at, radius)) return;
        if (mpb == null) mpb = new MaterialPropertyBlock();
        mpb.SetColor("_Color", col); mpb.SetFloat("_Add", glow); mpb.SetFloat("_Rim", rim);
        var rp = new RenderParams(Mat) { matProps = mpb };
        Graphics.RenderMesh(rp, Sphere, 0, Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * radius * 2f));
    }
    static Mesh cube;
    public static Mesh Cube
    {
        get
        {
            if (cube == null)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube = g.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(g);
            }
            return cube;
        }
    }
    static MaterialPropertyBlock boxMpb;
    // one frame of a box from a to b (blades, strands, beams). width across, thick the other way, up = which way is "width"
    public static void Box(Vector3 a, Vector3 b, float width, float thick, Color col, Vector3 up, float glow = 0f)
    {
        Vector3 d = b - a; float len = d.magnitude;
        if (len < 0.001f || !Visible((a + b) * 0.5f, len * 0.5f + width)) return;
        if (boxMpb == null) boxMpb = new MaterialPropertyBlock();
        boxMpb.SetColor("_Color", col); boxMpb.SetFloat("_Add", glow); boxMpb.SetFloat("_Rim", col.a >= 0.99f ? 0f : 1f);
        var rot = Quaternion.LookRotation(d / len, up.sqrMagnitude > 0.0001f ? up : Vector3.up);
        var rp = new RenderParams(Mat) { matProps = boxMpb };
        Graphics.RenderMesh(rp, Cube, 0, Matrix4x4.TRS((a + b) * 0.5f, rot, new Vector3(width, thick, len)));
    }

    // ------------------------------------------------------------------ copies of how a body looks right now
    // (afterimages, a decoy left behind): the meshes and where they were, drawn see-through later
    public class Snapshot { public readonly List<Mesh> meshes = new List<Mesh>(); public readonly List<Matrix4x4> at = new List<Matrix4x4>(); }
    public static Snapshot Snap(HumanBody hb, Snapshot reuse = null)
    {
        var s = reuse ?? new Snapshot(); s.meshes.Clear(); s.at.Clear();
        foreach (var p in hb.parts)
        {
            if (p.severed || p.rends == null || p.meshes == null) continue;
            for (int i = 0; i < p.rends.Length && i < p.meshes.Length; i++)
            {
                var r = p.rends[i]; if (r == null || p.meshes[i] == null) continue;
                s.meshes.Add(p.meshes[i]); s.at.Add(r.transform.localToWorldMatrix);
            }
        }
        return s;
    }
    static MaterialPropertyBlock snapMpb;
    public static void Draw(Snapshot s, Color col, float rim = 1f)
    {
        if (s == null || s.at.Count == 0) return;
        Vector3 c = s.at[0].GetColumn(3);
        if (!Visible(c, 1.2f)) return;
        if (snapMpb == null) snapMpb = new MaterialPropertyBlock();
        snapMpb.SetColor("_Color", col); snapMpb.SetFloat("_Rim", rim); snapMpb.SetFloat("_Add", 0.3f);
        var rp = new RenderParams(Mat) { matProps = snapMpb };
        for (int i = 0; i < s.meshes.Count; i++) Graphics.RenderMesh(rp, s.meshes[i], 0, s.at[i]);
    }

    // ------------------------------------------------------------------ projectiles (data only, no GameObjects)
    public class Shot
    {
        public Vector3 pos, vel; public float radius = 0.06f, gravity, life = 3f; public Color col = Color.white; public float glow;
        public HumanBody owner; public System.Action<RaycastHit, Shot> hit; public System.Action<Shot> tick;
        public System.Action<Shot> draw;      // draws it instead of the plain ball
    }
    public static void Fire(Shot s) => Runner.Fire(s);
    // projectiles are reused from a pool (rule 8): take one, fill it in, Fire it
    static readonly Stack<Shot> shotPool = new Stack<Shot>();
    public static Shot NewShot()
    {
        var s = shotPool.Count > 0 ? shotPool.Pop() : new Shot();
        s.vel = Vector3.zero; s.radius = 0.06f; s.gravity = 0f; s.life = 3f; s.col = Color.white; s.glow = 0f;
        s.owner = null; s.hit = null; s.tick = null; s.draw = null;
        return s;
    }
    public static void Recycle(Shot s) { if (s != null && shotPool.Count < 64) shotPool.Push(s); }

    // a flash that grows and fades out (shockwaves, blasts)
    public static void Pulse(Vector3 at, float r0, float r1, Color col, float life) => Runner.Add(at, r0, r1, col, life);

    static PowerFxRunner runner;
    static PowerFxRunner Runner
    {
        get
        {
            if (runner == null) runner = new GameObject("PowerFx").AddComponent<PowerFxRunner>();
            return runner;
        }
    }
}

// draws the effects that last a while
public class PowerFxRunner : MonoBehaviour
{
    class P { public Vector3 at; public float r0, r1, life, t; public Color col; }
    readonly List<P> pulses = new List<P>();
    readonly List<PowerFx.Shot> shots = new List<PowerFx.Shot>();
    static readonly RaycastHit[] hits = new RaycastHit[16];
    public void Fire(PowerFx.Shot s) { if (shots.Count >= 40) { PowerFx.Recycle(shots[0]); shots.RemoveAt(0); } shots.Add(s); }
    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var s = shots[i];
            s.life -= dt;
            if (s.life <= 0f) { shots.RemoveAt(i); PowerFx.Recycle(s); continue; }
            s.vel += Vector3.down * 9.81f * s.gravity * dt;
            if (s.tick != null) s.tick(s);
            Vector3 step = s.vel * dt; float len = step.magnitude;
            if (len < 1e-5f) continue;
            CollisionBubbles.Ray(s.pos, step / len, len, s.radius);
            int n = Physics.SphereCastNonAlloc(s.pos, s.radius, step / len, hits, len, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; RaycastHit bh = default;
            for (int j = 0; j < n; j++)
            {
                var h = hits[j];
                if (s.owner != null && HumanBody.BodyOf(h.collider) == s.owner) continue;
                if (h.distance < best) { best = h.distance; bh = h; }
            }
            if (best < float.MaxValue)
            {
                if (bh.distance <= 0f && bh.point.sqrMagnitude < 1e-8f) bh.point = s.pos;
                shots.RemoveAt(i);
                if (s.hit != null) s.hit(bh, s);
                PowerFx.Recycle(s);
                continue;
            }
            s.pos += step;
        }
    }
    public void Add(Vector3 at, float r0, float r1, Color col, float life)
    {
        if (pulses.Count >= 20) pulses.RemoveAt(0);
        pulses.Add(new P { at = at, r0 = r0, r1 = r1, col = col, life = Mathf.Max(0.05f, life) });
    }
    void LateUpdate()
    {
        foreach (var s in shots) { if (s.draw != null) s.draw(s); else PowerFx.Ball(s.pos, s.radius, s.col, s.glow); }
        for (int i = pulses.Count - 1; i >= 0; i--)
        {
            var p = pulses[i]; p.t += Time.deltaTime;
            float k = p.t / p.life;
            if (k >= 1f) { pulses.RemoveAt(i); continue; }
            var c = p.col; c.a *= 1f - k;
            PowerFx.Ball(p.at, Mathf.Lerp(p.r0, p.r1, 1f - (1f - k) * (1f - k)), c, 0.5f);
        }
    }
}
