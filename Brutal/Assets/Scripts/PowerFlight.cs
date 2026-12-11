// FLIGHT: fly freely.
// Space again in the air: fly (Space twice to stop). WASD, Space up, Ctrl down, Shift boost (Flight III).
// Z dive, E flap, X Skyfall.
using UnityEngine;

public class PowerFlight : PowerBehaviour
{
    public override string Id => "flight";
    bool flying; float fuel; float lastSpace = -1f;
    float diveUntil; Vector3 diveDir; bool diveHit;
    float whirlUntil; Vector3 whirlAt; Cooldown flapCd, skyCd;
    HumanBody carried; FixedJoint carryJoint; float skyT = -1f;

    float MaxFuel => A >= 2 ? float.PositiveInfinity : A >= 1 ? 10f : 3f;

    protected override void End()
    {
        Land(); EndSky();
    }

    void Land() { flying = false; motion.floating = false; health.noFallDamage = false; diveUntil = 0f; }

    protected override void Tick(float dt)
    {
        if (motion.Grounded && !flying) fuel = MaxFuel;
        // Space in the air starts flying; Space twice quickly while flying stops
        if (Tap(K.spaceKey))
        {
            if (!flying && !motion.Grounded && fuel > 0f) { flying = true; }
            else if (flying && Time.time - lastSpace < 0.3f) Land();
            lastSpace = Time.time;
        }
        if (flying)
        {
            if (!float.IsInfinity(fuel)) fuel -= dt;
            if (fuel <= 0f) Land();
            if (motion.Grounded && Velocity.y <= 0.1f && Time.time > diveUntil && !Hold(K.spaceKey)) Land();
        }
        if (flying && AS >= 1 && Tap(K.zKey)) { diveUntil = Time.time + 1.5f; diveDir = AimDir; diveHit = false; }
        if (BS >= 1 && flapCd.Ok && Tap(K.eKey))
        {
            flapCd.Use(1.2f);
            PowerFx.ConePush(Centre, AimDir, 5f, 45f, 9f, body, true);
            PowerFx.Pulse(Centre + AimDir * 1.5f, 0.3f, 2.5f, new Color(0.8f, 0.9f, 1f, 0.3f), 0.3f);
            if (BS >= 2) { whirlUntil = Time.time + 4f; whirlAt = Ground(AimPoint(15f)); }
        }
        if (Cap && skyCd.Ok && skyT < 0f && Tap(K.xKey)) StartSky();
        if (Time.time < whirlUntil) PowerFx.Ball(whirlAt + Vector3.up * 1.5f, 1.8f, new Color(0.85f, 0.9f, 0.95f, 0.12f));
    }

    protected override void Step(float dt)
    {
        if (!On) return;
        motion.floating = flying || skyT >= 0f;
        health.noFallDamage = flying || skyT >= 0f || Time.time < diveUntil + 0.5f;
        if (Time.time < whirlUntil) Whirl(dt);
        if (skyT >= 0f) { Sky(dt); return; }
        if (!flying) return;

        Vector3 v = Velocity;
        if (Time.time < diveUntil)
        {
            Accelerate((diveDir * 25f - v) * 8f - Physics.gravity);
            PowerFx.Near(Centre + diveDir * 0.5f, 0.8f, body);
            foreach (var hb in PowerFx.People)
            {
                var p = PowerFx.Nearest(hb, Centre);
                if (p != null) PowerFx.Hit(p, p.t.position, diveDir, 4f);
                PowerFx.Launch(hb, diveDir * 10f); PowerFx.Knock(hb);
                diveUntil = 0f; diveHit = true;
            }
            if (motion.Grounded || diveUntil == 0f)
            {
                if (AS >= 2) { PowerFx.Shove(Pelvis.t.position, 4f, 8f, body, 0.5f, true, 1f); PowerFx.Pulse(Pelvis.t.position, 0.3f, 4f, new Color(0.8f, 0.75f, 0.7f, 0.5f), 0.4f); }
                diveUntil = 0f;
            }
            return;
        }

        float speed = A >= 3 && Hold(K.leftShiftKey) ? 30f : 8f;
        // carrying: without the right upgrade it drags him down and slows him
        float load = Carry(dt);
        speed *= Mathf.Lerp(1f, 0.35f, load);
        Vector3 want = motion.Wish * speed;
        if (Hold(K.spaceKey)) want.y += speed * 0.6f;
        if (Hold(K.leftCtrlKey) || Hold(K.cKey)) want.y -= speed * 0.6f;
        Accelerate((want - v) * 3f - Physics.gravity * (1f - load * 0.7f));
    }

    // holding something in a hand while flying; returns how much it weighs him down (0 none, 1 a lot)
    float Carry(float dt)
    {
        float load = 0f; int held = 0;
        for (int side = -1; side <= 1; side += 2)
        {
            var j = motion.GrabJoint(side);
            if (j == null || j.connectedBody == null) continue;
            held++;
            var who = PowerFx.Owner(j.connectedBody);
            bool heavy = who != null || j.connectedBody.mass > 20f;
            bool ok = who != null ? B >= 1 : !heavy || B >= 2;
            if (held > 1 && B < 3) ok = false;
            if (!ok) { load = 1f; continue; }
            // hold it up: lift its weight
            if (who != null) foreach (var p in who.parts) { if (p.rb != null && !p.severed) p.rb.AddForce(-Physics.gravity * 0.9f, ForceMode.Acceleration); }
            else j.connectedBody.AddForce(-Physics.gravity * 0.9f, ForceMode.Acceleration);
        }
        return load;
    }

    void Whirl(float dt)
    {
        PowerFx.Near(whirlAt, 3.5f, body);
        foreach (var rb in PowerFx.Things)
        {
            Vector3 d = rb.worldCenterOfMass - whirlAt; d.y = 0f;
            CorpseFreeze.Wake(rb);
            rb.AddForce(Vector3.Cross(Vector3.up, d.normalized) * 20f + Vector3.up * 13f - d * 3f, ForceMode.Acceleration);
        }
        foreach (var hb in PowerFx.People)
        {
            Vector3 d = hb[Bone.Pelvis].t.position - whirlAt; d.y = 0f;
            PowerFx.Launch(hb, (Vector3.Cross(Vector3.up, d.normalized) * 8f + Vector3.up * 9f - d * 2f) * dt);
            PowerFx.Knock(hb);
        }
    }

    // Skyfall: take someone up high, then throw them down
    void StartSky()
    {
        if (motion.HandBusy(1)) return;   // (his right hand carries them: not while it holds a weapon)
        var who = AimBody(4f, out _);
        if (who == null) return;
        skyCd.Use(10f);
        carried = who;
        var hand = body[Bone.HandR];
        var target = who[Bone.Chest];
        PowerFx.Move(who, hand.t.position + AimDir * 0.3f - target.t.position);
        carryJoint = hand.t.gameObject.AddComponent<FixedJoint>();
        carryJoint.connectedBody = target.rb;
        skyT = 0f; flying = true;
    }
    void Sky(float dt)
    {
        skyT += dt;
        Vector3 v = Velocity;
        if (skyT < 1.4f)
        {
            Accelerate((Vector3.up * 22f - v) * 5f - Physics.gravity);
            if (carried != null) foreach (var p in carried.parts) if (p.rb != null && !p.severed) p.rb.AddForce(-Physics.gravity, ForceMode.Acceleration);
            return;
        }
        // let go and throw them straight down
        if (carried != null)
        {
            Vector3 down = Vector3.down + AimDir * 0.3f; down.Normalize();
            EndSky();
            foreach (var p in carried.parts) if (p.rb != null && !p.severed) p.rb.linearVelocity = down * 35f;
            carried = null;
        }
        else EndSky();
        Accelerate(-v * 4f - Physics.gravity);
    }
    void EndSky()
    {
        if (carryJoint != null) Destroy(carryJoint);
        carryJoint = null; skyT = -1f;
    }

    protected override string Hint()
    {
        string s = flying ? "FLIGHT: flying" + (float.IsInfinity(fuel) ? "" : " (" + Mathf.Max(0f, fuel).ToString("0.0") + " s)") + "   Space/Ctrl up/down   Space twice: stop" : "FLIGHT: jump, then Space again to fly";
        if (A >= 3 && flying) s += "   Shift boost";
        if (AS >= 1 && flying) s += "   Z dive";
        if (BS >= 1) s += "   E flap";
        if (Cap) s += skyCd.Ok ? "   X skyfall" : "   X in " + Mathf.CeilToInt(skyCd.Left);
        return s;
    }
}
