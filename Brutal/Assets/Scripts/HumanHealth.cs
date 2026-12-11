// Everything that can go wrong with his body: health, blood and bleeding, shock, heart rate, consciousness,
// organs (brain, heart, lungs, liver, guts, spinal cord), cut arteries, broken bones and severed limbs.
// Ported from the 2D stickman, toughness and all. HumanGore draws it, HumanMotion feels it.
using System.Collections.Generic;
using UnityEngine;

public enum DamageKind { Bullet, Blunt, Cut, Blast, Burn, Cold, Acid, Shock }

// a power that changes how much he gets hurt (armour, ice, fireproof): 1 = normal, 0 = nothing gets through
public interface IDamageFilter { float DamageScale(BonePart p, DamageKind kind); }
// armour that stops a blade cutting a limb off where it covers him (Bone Blades' plates); `at` in world space
public interface IArmour { bool Shields(BonePart p, Vector3 at); }

public class Organ
{
    public string name; public Bone bone; public Vector3 local; public float radius;
    public float hp = 1f;          // 1 healthy, 0 destroyed
    public float internalBleed;    // litres a minute once it's hit
    public Organ(string n, Bone b, Vector3 l, float r, float bleed) { name = n; bone = b; local = l; radius = r; internalBleed = bleed; }
}

[RequireComponent(typeof(HumanBody))]
public class HumanHealth : MonoBehaviour
{
    [Header("Toughness")]
    [Tooltip("Divides all damage. Also makes bones and limbs harder to break or tear off.")] public float toughness = 1.8f;
    public float maxHealth = 100f;
    [Tooltip("How fast in m/s a part can hit something before it hurts")] public float impactSafe = 6f;
    [HideInInspector] public float impactScale = 1f;
    // for a moment, crashes hurt him much less (his own Micro Punch II sending someone flying right past him)
    [HideInInspector] public float softLandingUntil;

    [Header("Blood")]
    public float bloodVolume = 5f;                 // litres
    [Range(0f, 1f)] public float passOutLoss = 0.40f;
    [Range(0f, 1f)] public float deathLoss = 0.55f;
    public float clotTime = 90f;                    // seconds for a normal wound to slow to a third
    public float arteryClotTime = 420f;

    public float Health { get; private set; }
    public bool IsDead { get; private set; }
    public string CauseOfDeath { get; private set; } = "";
    public float Consciousness { get; private set; } = 1f;  // 0..1
    public bool Unconscious => Consciousness < 0.25f;
    public float BloodLost { get; private set; }
    public float BloodLeft => Mathf.Max(0f, bloodVolume - BloodLost);
    public float BloodLossShare => bloodVolume > 0f ? BloodLost / bloodVolume : 0f;
    public int ShockClass => BloodLossShare < 0.15f ? 1 : BloodLossShare < 0.3f ? 2 : BloodLossShare < passOutLoss ? 3 : 4;
    public float HeartRate { get; private set; } = 70f;
    public float BleedingPerMinute { get; private set; }
    public float Stun { get; private set; }        // 0..1, knocks him off balance
    public float Pain { get; private set; }        // 0..1
    public float Concussion { get; private set; }
    public float Stamina { get; private set; } = 1f;
    public float StaminaCap => Mathf.Clamp01((1f - 0.6f * LungDamage) * (1f - 0.8f * BloodLossShare / passOutLoss));
    public float Energy { get; private set; } = 100f;       // hunger, 100 = fed
    public float BodyTemperature { get; private set; } = 37f;
    public float DamageTaken { get; private set; }
    public bool CardiacArrest => heartStopped > 0f;
    public bool Paralysed { get; private set; }            // neck: nothing moves
    public bool LegsParalysed { get; private set; }        // back: legs gone
    public float LungDamage => 1f - (lungL.hp + lungR.hp) * 0.5f;
    public readonly List<Organ> organs = new List<Organ>();

    static readonly List<IDamageFilter> filters = new List<IDamageFilter>();
    [HideInInspector] public bool noFallDamage;               // a power: landings and slams don't hurt
    [HideInInspector] public float smotherUntil;              // a power (water bubble, ooze) over his face: he can't breathe
    float koUntil;
    public bool KnockedOut => Time.time < koUntil;
    // a power knocks him out cold (or seizes him up) for a while: no muscles, he drops
    public void KnockOut(float seconds) { koUntil = Mathf.Max(koUntil, Time.time + seconds); Stun = 1f; if (KnockedDown != null) KnockedDown(); }
    public System.Action<BonePart, float, DamageKind> Damaged;
    public System.Action KnockedDown;
    public System.Action Died;

    HumanBody body; HumanElastic elastic;
    Organ brain, heart, lungL, lungR, liver, guts, spineCord, neckCord;
    float heartStopped, suffocate, deadTime;

    void Awake()
    {
        body = GetComponent<HumanBody>();
        Health = maxHealth;
        foreach (var d in Layout) organs.Add(new Organ(d.name, d.bone, d.local, d.radius, d.bleed));
        Organ Find(string n) { foreach (var o in organs) if (o.name == n) return o; return null; }
        brain = Find("Brain"); heart = Find("Heart"); lungL = Find("Left lung"); lungR = Find("Right lung");
        liver = Find("Liver"); guts = Find("Guts"); spineCord = Find("Spinal cord"); neckCord = Find("Neck");
    }

    void Start() { elastic = GetComponent<HumanElastic>(); }   // (added after this one)

    // where his organs sit inside each part (local space), how big, how fast they bleed once hit, and their colour
    public struct OrganDef { public string name; public Bone bone; public Vector3 local; public float radius, bleed; public Color color;
        public OrganDef(string n, Bone b, Vector3 l, float r, float bl, Color c) { name = n; bone = b; local = l; radius = r; bleed = bl; color = c; } }
    public static readonly Color BrainColor = new Color(0.82f, 0.66f, 0.68f);
    public static readonly OrganDef[] Layout =
    {
        new OrganDef("Brain", Bone.Head, new Vector3(0, 0.175f, -0.005f), 0.13f, 0f, BrainColor),
        new OrganDef("Neck", Bone.Head, new Vector3(0, 0.02f, -0.03f), 0.025f, 0.05f, new Color(0.9f, 0.85f, 0.7f)),
        new OrganDef("Heart", Bone.Chest, new Vector3(-0.03f, 0.08f, 0.035f), 0.05f, 1.6f, new Color(0.5f, 0.06f, 0.07f)),
        new OrganDef("Left lung", Bone.Chest, new Vector3(-0.085f, 0.1f, -0.005f), 0.07f, 0.3f, new Color(0.82f, 0.48f, 0.52f)),
        new OrganDef("Right lung", Bone.Chest, new Vector3(0.085f, 0.1f, -0.005f), 0.07f, 0.3f, new Color(0.82f, 0.48f, 0.52f)),
        new OrganDef("Liver", Bone.Spine, new Vector3(0.06f, 0.07f, 0.02f), 0.065f, 0.8f, new Color(0.33f, 0.06f, 0.05f)),
        new OrganDef("Stomach", Bone.Spine, new Vector3(-0.055f, 0.08f, 0.03f), 0.055f, 0.2f, new Color(0.78f, 0.45f, 0.42f)),
        new OrganDef("Kidneys", Bone.Spine, new Vector3(0, 0.03f, -0.055f), 0.05f, 0.4f, new Color(0.45f, 0.12f, 0.1f)),
        new OrganDef("Spinal cord", Bone.Spine, new Vector3(0, 0.06f, -0.08f), 0.022f, 0.05f, new Color(0.9f, 0.85f, 0.7f)),
        new OrganDef("Guts", Bone.Pelvis, new Vector3(0, 0.01f, 0.03f), 0.09f, 0.25f, new Color(0.8f, 0.52f, 0.47f)),
    };

    // ------------------------------------------------------------------ taking damage
    // the core of every hurt: returns what was actually dealt
    // Where the hit that's being dealt landed (world space), for filters that care (armour plates): set with At()
    // just before, good for the one hit. PendingAmount is how much it was before any filter.
    public bool HasHitAt { get; private set; }
    public Vector3 HitAt { get; private set; }
    public float PendingAmount { get; private set; }
    public void At(Vector3 world) { HasHitAt = true; HitAt = world; }
    readonly List<IArmour> armours = new List<IArmour>();
    bool Shielded(BonePart p, Vector3 at)
    {
        GetComponents(armours);
        foreach (var a in armours) if (a.Shields(p, at)) return true;
        return false;
    }

    public float Wound(BonePart p, float amount, DamageKind kind)
    {
        if (p == null) { HasHitAt = false; return 0f; }
        GetComponents(filters);
        PendingAmount = amount;
        foreach (var f in filters) amount *= f.DamageScale(p, kind);
        HasHitAt = false;
        if (amount <= 0f) return 0f;
        float dealt = amount * p.dmgMult / Mathf.Max(0.1f, toughness);
        p.hp -= dealt;
        DamageTaken += dealt;
        if (!IsDead) Health -= dealt * (p.IsTorso || p.id == Bone.Head ? 0.55f : 0.3f);
        Pain = Mathf.Clamp01(Pain + dealt / 60f);
        if (!Punching)   // (a punch hurts, but never knocks him over or out)
        {
            Stun = Mathf.Clamp01(Stun + dealt / (kind == DamageKind.Blunt ? 25f : 45f));
            if (Stun > 0.6f && KnockedDown != null) KnockedDown();
        }
        if (Damaged != null) Damaged(p, dealt, kind);
        if (Health <= 0f) Die("Too many injuries");
        return dealt;
    }

    // a bullet went in at entry and (if it went through) out at exit, both in world space
    public void Bullet(BonePart p, Vector3 entry, Vector3 exit, bool through, float energy)
    {
        // regeneration armour where it went in takes the punch out of it
        float armour = p.grid != null ? p.grid.ToughAt(p.Local(entry)) : 1f;
        float dmg = 22f * energy / armour;
        At(entry);
        Wound(p, dmg, DamageKind.Bullet);
        p.bleed += (through ? 0.22f : 0.12f) * energy / armour;
        Vector3 a = p.Local(entry), b = through ? p.Local(exit) : p.Local(entry + (exit - entry).normalized * p.radius * 1.4f);
        foreach (var o in organs)
            if (o.bone == p.id && SegDist(o.local, a, b) < o.radius) HurtOrgan(o, 0.55f * energy / Mathf.Sqrt(toughness));
        ArteryCheck(p, a, b, energy);
        if (!p.IsTorso && p.id != Bone.Head && Random.value < 0.25f * energy / toughness) Break(p);
        LimbCheck(p);
    }

    public void Cut(BonePart p, float force)
    {
        bool had = HasHitAt; Vector3 at = HitAt;
        Wound(p, 30f * force, DamageKind.Cut);
        p.bleed += 0.4f * force;
        if (had && Shielded(p, at)) return;          // the blade hit armour: it cuts, but doesn't take the limb off
        if (p.id != Bone.Pelvis) Sever(p);
    }

    public void Blast(BonePart p, Vector3 point, float force)
    {
        using var perf = PerfLog.Section("Big hit: the damage (organs, bleeding, does it come off)");
        At(point);
        Wound(p, 55f * force, DamageKind.Blast);
        p.bleed += 0.6f * force;
        Vector3 l = p.Local(point);
        foreach (var o in organs) if (o.bone == p.id && (o.local - l).magnitude < 0.12f * force + o.radius) HurtOrgan(o, 0.8f * force / Mathf.Sqrt(toughness));
        if (!p.IsTorso) p.artery = Mathf.Max(p.artery, 0.5f * force);
        LimbCheck(p);
    }

    // a blunt hit at a spot (world space): toughened skin there (regeneration) takes it better
    public void Blunt(BonePart p, float force, Vector3 at)
    {
        if (p != null && p.grid != null) force /= p.grid.ToughAt(p.Local(at));
        At(at);
        Blunt(p, force);
    }

    public void Blunt(BonePart p, float force)
    {
        if (elastic != null) force *= elastic.BluntScale;                  // Elastic, Bounce II: rubber soaks up punches
        float dealt = Wound(p, 14f * force, DamageKind.Blunt);
        if (p.id == Bone.Head && !Punching) Concussion = Mathf.Clamp01(Concussion + dealt / 25f);
        if (!p.IsTorso && force / toughness > 1.6f && Random.value < 0.5f) Break(p);
        if (p.id == Bone.Chest && force / toughness > 2f) HurtOrgan(Random.value < 0.5f ? lungL : lungR, 0.2f);
        if (p.id == Bone.Head && force / toughness > 3.5f && !Punching) HurtOrgan(brain, 0.25f);
    }

    // a punch: it bruises, hurts and can break a bone, but it never knocks him down or out (that got annoying).
    // While it's being dealt, Punching is true, so his balance doesn't take it as a knock either.
    public bool Punching { get; private set; }
    public void Punch(BonePart p, float force, Vector3 at)
    {
        Punching = true;
        try { Blunt(p, force, at); } finally { Punching = false; }
    }

    // a hard hit against anything from the physics
    public void Impact(BonePart p, Collision c)
    {
        if (p.severed && p.parent != null && p.parent.severed) return;
        if (Time.time < p.rubberUntil) return;                             // Elastic: a stretched arm smacking into things
        if (elastic != null && elastic.NoFallDamage) return;               // Elastic, Bounce: he just bounces
        if (noFallDamage) return;                                           // other powers (Feather, Flight, Ooze...)
        // how fast he hit it, straight on (not the impulse: a foot holding up the whole body takes a big impulse at no speed)
        Vector3 n = c.contactCount > 0 ? c.GetContact(0).normal : c.relativeVelocity.normalized;
        float dv = Mathf.Abs(Vector3.Dot(c.relativeVelocity, n));
        if (p.id == Bone.FootL || p.id == Bone.FootR || p.id == Bone.ShinL || p.id == Bone.ShinR) dv *= 0.6f;   // legs bend and take landings
        dv /= impactScale;                                                  // (Giant: a bigger body lands harder at the same pace)
        if (Time.time < softLandingUntil) dv *= 0.3f;
        if (dv < impactSafe) return;
        // one slam, one injury: the bounces and scrapes in the half second after it only count if they're harder
        // (every contact was a new wound, so one fall left him covered in them)
        if (Time.time - p.slamTime < 0.5f && dv <= p.slamSpeed * 1.15f) return;
        p.slamTime = Time.time; p.slamSpeed = dv;
        float force = (dv - impactSafe) / 2.5f;
        // the gore (it crushes, splits and breaks him, but a landing never takes a limb off: Impacting is on while it's
        // dealt, and Sever and the gore's tearing apart do nothing then)
        Impacting = true;
        try
        {
            var gore = GetComponent<HumanGore>();
            if (gore != null && c.contactCount > 0)
            {
                var cp = c.GetContact(0);
                Vector3 into = cp.normal; if (Vector3.Dot(into, p.t.position - cp.point) < 0f) into = -into;   // from what he hit, into him
                gore.ImpactGore(p, cp.point, into, dv / Mathf.Sqrt(toughness));
            }
            if (c.contactCount > 0) Blunt(p, force, c.GetContact(0).point); else Blunt(p, force);
        }
        finally { Impacting = false; }
        if (dv > impactSafe + 3f && KnockedDown != null) KnockedDown();
    }

    void ArteryCheck(BonePart p, Vector3 a, Vector3 b, float energy)
    {
        // big arteries run on the inside of the thigh and upper arm, and up the neck
        Vector3 art; float r;
        switch (p.id)
        {
            case Bone.ThighL: case Bone.ThighR: art = new Vector3(-0.03f * p.side, -0.12f, 0.025f); r = 0.03f; break;
            case Bone.UpperArmL: case Bone.UpperArmR: art = new Vector3(-0.02f * p.side, -0.12f, 0.015f); r = 0.022f; break;
            case Bone.Head: art = new Vector3(0, 0.03f, 0.02f); r = 0.04f; break;
            default: return;
        }
        if (SegDist(art, a, b) < r) p.artery = Mathf.Clamp01(p.artery + 0.6f * energy);
    }

    // a power reaching inside him: the organ nearest that spot in this part takes it
    public void HurtOrganAt(BonePart p, Vector3 world, float amount)
    {
        Organ best = null; float bd = float.MaxValue; Vector3 l = p.Local(world);
        foreach (var o in organs) if (o.bone == p.id) { float d = (o.local - l).sqrMagnitude; if (d < bd) { bd = d; best = o; } }
        if (best != null) HurtOrgan(best, amount);
        else Wound(p, 25f * amount, DamageKind.Blast);
    }

    void HurtOrgan(Organ o, float amount)
    {
        if (o.hp <= 0f) return;
        o.hp = Mathf.Max(0f, o.hp - amount);
        if (o == brain) { Concussion = 1f; if (o.hp < 0.35f) Die("Brain destroyed"); }
        if (o == heart && o.hp < 0.4f && heartStopped <= 0f) heartStopped = 0.0001f;
        if (o == spineCord && o.hp < 0.5f) LegsParalysed = true;
        if (o == neckCord && o.hp < 0.5f) { Paralysed = true; LegsParalysed = true; }
    }

    public void HurtBrain(float amount) => HurtOrgan(brain, amount);

    public void Break(BonePart p)
    {
        if (p.broken || p.IsTorso || p.id == Bone.Head) return;
        p.broken = true;
        Pain = Mathf.Clamp01(Pain + 0.5f);
        p.bleed += 0.05f;                           // bleeding inside from the broken bone
        body.ApplyLimits(p, 25f);                   // a broken limb flops past where it should stop
        if (p.IsLeg && KnockedDown != null) KnockedDown();
    }

    void LimbCheck(BonePart p)
    {
        if (p.hp > -p.maxHp * 0.2f * toughness) return;
        if (p.id == Bone.Head) { Die("Head destroyed"); return; }
        if (p.IsTorso) return;
        Sever(p);
    }

    public bool Impacting { get; private set; }   // (a hard landing or slam being dealt: nothing comes off from that)
    // ...except past what any body holds together through (far past a skydiver's top speed): a limb that takes it is
    // torn off at its joint, whole
    public void SeverBySlam(BonePart p)
    {
        bool was = Impacting; Impacting = false;
        try { Sever(p); } finally { Impacting = was; }
    }
    public void Sever(BonePart p)
    {
        if (p.severed || p.joint == null || Impacting) return;
        using var perf = PerfLog.Section("Limb comes off (all of it)");
        body.Detach(p);
        p.artery = Mathf.Max(p.artery, 1f);
        if (p.parent != null) p.parent.artery = Mathf.Max(p.parent.artery, 0.8f);
        Pain = 1f; Stun = 1f;
        if (KnockedDown != null) KnockedDown();
        var gore = GetComponent<HumanGore>();
        using (PerfLog.Section("Limb comes off: cutting the ends")) { if (gore != null) gore.Stumps(p); }
        if (p.id == Bone.Head) Die("Decapitated");
        if (p.id == Bone.Spine || p.id == Bone.Chest) Die("Cut in half");
    }

    // a limb broke apart part way along (shot or blown through): it bleeds hard and hurts like hell
    public void Torn(BonePart p)
    {
        p.artery = Mathf.Max(p.artery, 1f);
        Pain = 1f; Stun = 1f;
        if (KnockedDown != null) KnockedDown();
    }

    // a power that keeps him alive through what would kill him (Ooze, liquid): asked with the cause; true = he lives
    public System.Func<string, bool> Survives;

    public void Die(string cause)
    {
        if (IsDead) return;
        if (Survives != null && Survives(cause)) { if (Health < 1f) Health = 1f; return; }
        IsDead = true; Health = 0f; CauseOfDeath = cause; Consciousness = 0f;
        if (Died != null) Died();
    }

    // ------------------------------------------------------------------ over time
    void FixedUpdate()
    {
        using var perf = PerfLog.Time(this, "FixedUpdate");
        float dt = Time.fixedDeltaTime;

        // bleeding: open wounds and arteries pump with the heart, organs bleed inside
        float pump = IsDead || CardiacArrest ? 0.12f : Mathf.Clamp(HeartRate / 70f, 0.4f, 2.2f);
        float rate = 0f;
        foreach (var p in body.parts)
        {
            if (p == null) continue;   // (an empty slot: parts can be missing)
            p.bleed *= Mathf.Exp(-dt / clotTime);
            p.artery *= Mathf.Exp(-dt / arteryClotTime);
            if (p.bleed < 0.001f) p.bleed = 0f;
            rate += p.bleed + p.artery * 2.2f;
        }
        foreach (var o in organs) rate += (1f - o.hp) * o.internalBleed;
        BleedingPerMinute = rate * pump;
        if (BloodLeft > 0f) BloodLost = Mathf.Min(bloodVolume, BloodLost + BleedingPerMinute / 60f * dt);

        if (IsDead)
        {
            deadTime += dt;
            HeartRate = 0f;
            BodyTemperature = Mathf.Lerp(20f, 37f, Mathf.Exp(-deadTime / 3600f));
            return;
        }

        // heart: races as he loses blood, then gives up
        float target = 70f + 140f * Mathf.Clamp01(BloodLossShare / 0.35f) + 30f * Pain;
        if (BloodLossShare > passOutLoss) target = Mathf.Lerp(200f, 40f, Mathf.InverseLerp(passOutLoss, deathLoss, BloodLossShare));
        if (CardiacArrest) { heartStopped += dt; target = 0f; }
        HeartRate = Mathf.MoveTowards(HeartRate, target, 40f * dt);

        // breathing: both lungs gone, or the neck cut, and he suffocates
        bool cantBreathe = (lungL.hp + lungR.hp) < 0.3f || Paralysed || Time.time < smotherUntil;
        suffocate = cantBreathe ? suffocate + dt : Mathf.Max(0f, suffocate - dt * 2f);

        // consciousness
        float c = 1f;
        c = Mathf.Min(c, 1f - Mathf.InverseLerp(0.3f, passOutLoss, BloodLossShare));
        c = Mathf.Min(c, Mathf.InverseLerp(0.35f, 0.75f, brain.hp));
        c = Mathf.Min(c, 1f - Concussion);
        if (CardiacArrest) c = Mathf.Min(c, 1f - heartStopped / 8f);
        if (cantBreathe) c = Mathf.Min(c, 1f - suffocate / 40f);
        c = Mathf.Clamp01(c);
        Consciousness = c < Consciousness ? Mathf.MoveTowards(Consciousness, c, dt * 2f) : Mathf.MoveTowards(Consciousness, c, dt * 0.15f);

        Concussion = Mathf.MoveTowards(Concussion, 0f, dt * 0.06f);
        Stun = Mathf.MoveTowards(Stun, 0f, dt * 0.5f);
        Pain = Mathf.MoveTowards(Pain, BrokenCount() * 0.15f, dt * 0.02f);
        Energy = Mathf.Max(0f, Energy - dt * 100f / 7200f);

        // dying
        if (BloodLossShare >= deathLoss) Die("Bled out");
        else if (heartStopped > 15f) Die("Heart stopped");
        else if (suffocate > 70f) Die("Suffocated");

        // slow recovery while he's not bleeding much
        if (BleedingPerMinute < 0.05f && BloodLossShare < 0.2f) Health = Mathf.Min(maxHealth * (1f - BloodLossShare), Health + dt * 0.15f);
    }

    // regeneration: a part grows back some of what it lost (hp), and he gets some health back and hurts less
    public void Heal(BonePart p, float amount)
    {
        if (IsDead || amount <= 0f) return;
        if (p != null) p.hp = Mathf.Min(p.maxHp, p.hp + amount);
        float cap = maxHealth * (1f - BloodLossShare);
        if (Health < cap) Health = Mathf.Min(cap, Health + amount * 0.5f);
        Pain = Mathf.Max(0f, Pain - amount / 150f);
    }

    int BrokenCount() { int n = 0; foreach (var p in body.parts) if (p.broken) n++; return n; }

    public void SpendStamina(float amount) { Stamina = Mathf.Clamp(Stamina - amount, 0f, StaminaCap); }
    public void RestStamina(float dt) { Stamina = Mathf.MoveTowards(Stamina, StaminaCap, dt * 0.12f); }

    // how hard his muscles can work right now, 0..1
    public float MotorScale
    {
        get
        {
            if (IsDead || Paralysed || Time.time < koUntil) return 0f;
            float m = Mathf.InverseLerp(0.25f, 0.8f, Consciousness);
            m *= 1f - 0.5f * Stun;
            m *= 1f - 0.25f * Pain;
            m *= 1f - 0.4f * Mathf.InverseLerp(0.15f, passOutLoss, BloodLossShare);
            m *= Mathf.Lerp(0.6f, 1f, Energy / 100f);
            return Mathf.Clamp01(m);
        }
    }

    // how much a leg can hold, 0..1 (side -1 left, +1 right)
    public float LegSupport(int side)
    {
        if (LegsParalysed) return 0f;
        Bone t = side < 0 ? Bone.ThighL : Bone.ThighR, s = side < 0 ? Bone.ShinL : Bone.ShinR, f = side < 0 ? Bone.FootL : Bone.FootR;
        var th = body[t]; var sh = body[s]; var ft = body[f];
        if (th.severed || sh.severed || ft.severed) return 0f;
        float k = 1f;
        if (th.broken) k *= 0.2f; if (sh.broken) k *= 0.25f; if (ft.broken) k *= 0.6f;
        k *= Mathf.Lerp(0.5f, 1f, Mathf.Clamp01((th.hp + sh.hp) / (th.maxHp + sh.maxHp)));
        return k;
    }

    public string Report()
    {
        var s = new System.Text.StringBuilder();
        s.Append(IsDead ? $"DEAD ({CauseOfDeath})" : Unconscious ? "Unconscious" : "Alive");
        s.Append($"\nHealth {Health:0}/{maxHealth:0}   conscious {Consciousness * 100f:0}%");
        s.Append($"\nBlood {BloodLeft:0.00} L ({(1f - BloodLossShare) * 100f:0}%)  class {ShockClass}  bleeding {BleedingPerMinute:0.00} L/min");
        s.Append($"\nHeart {HeartRate:0} bpm{(CardiacArrest ? " (stopped)" : "")}   pain {Pain * 100f:0}%   stun {Stun * 100f:0}%");
        foreach (var o in organs) if (o.hp < 1f) s.Append($"\n  {o.name}: {o.hp * 100f:0}%");
        foreach (var p in body.parts)
        {
            if (p.severed && (p.parent == null || !p.parent.severed)) s.Append($"\n  {p.id}: severed");
            else if (p.broken) s.Append($"\n  {p.id}: broken");
            if (p.artery > 0.15f && !(p.parent != null && p.parent.severed)) s.Append($"\n  {p.id}: artery bleeding");
        }
        if (LegsParalysed) s.Append(Paralysed ? "\n  Paralysed from the neck down" : "\n  Legs paralysed");
        return s.ToString();
    }

    static float SegDist(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a; float L = ab.sqrMagnitude;
        float t = L > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / L) : 0f;
        return (p - (a + ab * t)).magnitude;
    }
}
