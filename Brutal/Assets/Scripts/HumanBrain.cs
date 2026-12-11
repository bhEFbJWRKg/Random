// THE BRAIN: how he stands, walks, runs, turns, crouches, jumps and punches, worked out live every physics step.
// No animation, no stored stride: nothing tells his legs what shape to make. Each step the brain looks at his body
// as it really is and decides what to do with it, the way Euphoria (GTA, Red Dead) does.
//
//  - It finds his centre of mass and how it's moving, and from that the capture point: the spot he'd have to put a
//    foot on to stop dead. Where you steer him moves where he wants that point to be.
//  - Feet: each one is either planted (holding where it landed) or stepping. When to step and where is decided from
//    his momentum: moving, he steps at the rate his speed needs, each foot landing where it carries him on at the
//    speed you want; pushed, shoved or stopping hard, the foot goes where his momentum is really taking him (that's
//    what catches him); standing, he only shuffles a foot when it's out of place or he has turned. Targets are found
//    on the real ground under them (steps, slopes).
//  - Legs: from where the hip is and where the foot has to be, it works out the thigh's angle and how far the knee
//    bends (two-bone IK), knees following the toes, feet laid flat on the ground (toes up mid-swing, pushing off at
//    the back of the stride). His hips can only be as high as his standing leg can reach, so the bob of his walk is
//    his legs, not a curve.
//  - Body: he leans into speeding up and back when braking, his hips turn with his legs and his shoulders against
//    them, his head stays steady and looks where you look.
//  - Arms: each one swings against whichever leg is actually forward. Off balance, they go out to the sides to catch
//    it; in the air they rise.
//  - Jump: a quick dip, legs drive, he tucks in the air and reaches his feet down for the landing, then soaks it up
//    in his knees (harder landings, deeper).
//  - Punch: the fist is reached to where you aim (arm IK), shoulders and hips turn into it, the lead foot steps in.
//
// Falling, the ragdoll, getting up, grabbing and the powers are as before (HumanMotion). Untick Use Brain for his
// old movement.
using UnityEngine;

public partial class HumanMotion
{
    [Header("Brain")]
    [Tooltip("He moves by the brain (live balance and stepping). Off: his old movement. Every brain number is in Stickman > Movement Tuning")] public bool useBrain = true;

    // the numbers he moves with (Stickman > Movement Tuning), and what he's doing, for its readout
    static MovementTuning Tn => MovementTuning.Current;
    public float StepsPerSecond { get; private set; }
    public string GaitName { get; private set; } = "Standing";
    float lastStepAt = -9f;
    readonly float[] stepTimes = new float[8]; int stepCount;
    public float LastStepGap { get; private set; }
    // steps a second: a true count of the last few steps over the time they took (an average of 1/gap reads high
    // when the gaps are uneven)
    void CountStep()
    {
        float now = Time.time; LastStepGap = now - lastStepAt; lastStepAt = now;
        stepTimes[stepCount % stepTimes.Length] = now; stepCount++;
        int n = Mathf.Min(stepCount, stepTimes.Length);
        if (n >= 3)
        {
            float first = stepTimes[(stepCount - n) % stepTimes.Length];
            StepsPerSecond = now - first > 0.05f ? (n - 1) / (now - first) : StepsPerSecond;
        }
    }
    // the tuning's speeds and balance numbers onto him (other scripts read these, so they're kept here too)
    void ApplyTuning()
    {
        var t = Tn;
        walkSpeed = t.walkSpeed; sprintSpeed = t.sprintSpeed; crouchSpeed = t.crouchSpeed;
        acceleration = t.acceleration; sprintAcceleration = t.sprintAcceleration; deceleration = t.deceleration;
        turnSpeed = t.turnSpeed; jumpSpeed = t.jumpSpeed;
        uprightStrength = t.uprightStrength; uprightDamping = t.uprightDamping; liftStrength = t.liftStrength; liftDamping = t.liftDamping;
        fallAngle = t.fallAngle; stepBalance = t.stepBalance; staggerFromHits = t.staggerFromHits; footHold = t.legStrength;
    }

    struct BFoot { public bool swing; public float t, dur, yaw; public Vector3 from, to, at; }
    readonly BFoot[] bf = new BFoot[2];
    bool brainLive, bAir; int lastStepper = 1, forceStep;
    float sinceStep, crouchK, hipDip, bJumpT = -1f, bAirT, brainTwist, bBreath;
    Vector3 vCmd, com, comV;
    readonly float[] stanceT = new float[2];   // how long each foot has been on the ground
    readonly float[] liftAt = { -9f, -9f };    // when each foot last left the ground (running: keeps the feet half a stride apart)
    int bPunchSide; float bPunchT = -1f; Vector3 bPunchDir;
    static float BWind => Tn.punchWindUp;
    static float BStrike => Mathf.Max(Tn.punchStrikeEnd, Tn.punchWindUp + 0.02f);
    static float BEnd => Mathf.Max(Tn.punchEnd, BStrike + 0.05f);

    public bool BrainOn => brainLive;
    public Vector3 CentreOfMass => com;
    // a punch thrown by the brain (PowerKit: F): which hand and where to
    public bool BrainPunch(int side, Vector3 dir)
    {
        if (!brainLive || bPunchT >= 0f || bAir) return false;
        bPunchSide = side; bPunchDir = dir.normalized; bPunchT = 0f;
        facing = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        return true;
    }
    public bool BrainPunchActive => brainLive && bPunchT >= 0f;
    public bool BrainPunchStriking => brainLive && bPunchT > BWind && bPunchT < BStrike + 0.04f;

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    float LegLen => (L1 + L2);

    void BrainStart()
    {
        brainLive = true; bAir = false; bJumpT = -1f; hipDip = 0f; sinceStep = 0f; forceStep = 0;
        for (int i = 0; i < 2; i++)
        {
            var f = body[i == 0 ? Bone.FootL : Bone.FootR];
            bf[i] = new BFoot { swing = false, at = f.t.position, yaw = facing + (i == 0 ? -8f : 8f) };
        }
        var pv = body[Bone.Pelvis].rb.linearVelocity; vCmd = Flat(pv);
    }

    void BrainStop()
    {
        brainLive = false; bPunchT = -1f; bJumpT = -1f; bAir = false; brainTwist = 0f; legsTracked = false;
        swingL = swingR = 0f;
    }

    void Mass()
    {
        float m = 0f; Vector3 c = Vector3.zero, v = Vector3.zero;
        foreach (var p in body.parts)
        {
            if (p == null || p.severed || p.rb == null) continue;
            m += p.rb.mass; c += p.rb.worldCenterOfMass * p.rb.mass; v += p.rb.linearVelocity * p.rb.mass;
        }
        if (m > 0f) { com = c / m; comV = v / m; }
    }

    // the ground under a spot (for a foot about to land there): its height, or his usual ground if there's nothing
    float GroundAt(Vector3 at, float fallback)
    {
        CollisionBubbles.Ray(new Vector3(at.x, at.y + 0.9f * S, at.z), Vector3.down, 2.2f * S);
        int n = Physics.RaycastNonAlloc(new Vector3(at.x, at.y + 0.9f * S, at.z), Vector3.down, groundHits, 2.2f * S, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue, y = fallback;
        for (int i = 0; i < n; i++)
        {
            var h = groundHits[i];
            if (body.Owns(h.collider) || (h.collider.attachedRigidbody != null && HumanBody.BodyOf(h.collider) != null)) continue;
            if (h.distance < best) { best = h.distance; y = h.point.y; }
        }
        return y;
    }

    // ------------------------------------------------------------------ every physics step, standing
    void BrainStep(float dt, Vector3 wish, float motor)
    {
        if (!brainLive) BrainStart();
        var Tu = Tn;
        if (Time.time - lastStepAt > 1.5f) { StepsPerSecond = Mathf.MoveTowards(StepsPerSecond, 0f, dt * 4f); stepCount = 0; }
        var pelvis = body[Bone.Pelvis]; var chest = body[Bone.Chest];
        Mass();
        float g = -Physics.gravity.y, gS = g * S;
        float h = Mathf.Max(0.5f * S, com.y - groundY);
        float w = Mathf.Sqrt(gS / h);
        Vector3 v = Flat(comV);
        Vector3 fwd = Quaternion.Euler(0f, facing, 0f) * Vector3.forward, right = Quaternion.Euler(0f, facing, 0f) * Vector3.right;

        // ---- what he wants: the speed you're steering him at, reached at his acceleration (braking harder)
        float legs = Mathf.Min(1f, (health.LegSupport(-1) + health.LegSupport(1)) * 0.5f);
        bool canSprint = sprint && health.Stamina > 0.05f && !crouch;
        float top = (crouch ? crouchSpeed : canSprint ? Mathf.Lerp(walkSpeed, sprintSpeed, loadRun) : walkSpeed) * loadWalk * legs * Mathf.Lerp(0.4f, 1f, motor) * speedScale;
        Vector3 want = wish * top;
        bool braking = want.sqrMagnitude < vCmd.sqrMagnitude * 0.9f || Vector3.Dot(want, vCmd) < 0f;
        vCmd = Vector3.MoveTowards(vCmd, want, (braking ? deceleration : Mathf.Lerp(acceleration, sprintAcceleration, sprintK)) * dt);
        // (blocked by a wall he doesn't keep winding up an ever bigger stride)
        if ((vCmd - v).magnitude > 1.2f * S) vCmd = v + (vCmd - v).normalized * 1.2f * S;
        Speed = Mathf.Lerp(Speed, v.magnitude, dt * 8f);
        float spd = v.magnitude / S;
        sprintK = Mathf.MoveTowards(sprintK, Mathf.InverseLerp(walkSpeed * 1.15f, sprintSpeed, Mathf.Max(spd, vCmd.magnitude / S)), dt * 2f);
        gaitW = Mathf.MoveTowards(gaitW, Mathf.Clamp01((Mathf.Max(spd, vCmd.magnitude / S) - 0.12f) / 0.5f), dt * 3f);
        crouchK = Mathf.MoveTowards(crouchK, crouch ? 1f : 0f, dt * 4f);
        float run = sprintK;

        // ---- balance: momentum he didn't ask for (shoved, hit, or still going when he's stopping). Not yet being as
        // fast as he wants is just speeding up, not being off balance.
        Vector3 extra = v - vCmd;
        if (vCmd.sqrMagnitude > 1e-4f) { Vector3 dc = vCmd.normalized; float along = Vector3.Dot(extra, dc); if (along < 0f) extra -= dc * along; }
        float off = extra.magnitude / w;
        urgency = Mathf.Clamp01((off - 0.12f * S) / (0.3f * S));
        stumbling = stagger > 0.25f || urgency > Tu.stumbleAt;

        // ---- in the air (jumped, or stepped off something): legs reach down for the landing
        bool feetDown = contacts[(int)Bone.FootL].touching || contacts[(int)Bone.FootR].touching || contacts[(int)Bone.ShinL].touching || contacts[(int)Bone.ShinR].touching;
        bool striding = bf[0].swing || bf[1].swing;   // (a running stride is in the air between steps: that's not falling)
        if (!bAir && footRaw <= 0f && bJumpT < 0f) { bAirT += dt; if (bAirT > (striding ? 0.4f : 0.12f)) bAir = true; } else if (!bAir) bAirT = 0f;
        if (bAir)
        {
            bAirT += dt;
            if (bAirT > 0.1f && feetDown && comV.y <= 0.5f)
            {
                // landing: soak it up in the knees, harder landings deeper
                bAir = false; bAirT = 0f;
                hipDip = Mathf.Clamp(-comV.y * Tu.landingSoak, Mathf.Min(0.04f, Tu.landingSoakMax), Tu.landingSoakMax) * S;
                for (int i = 0; i < 2; i++) { bf[i].swing = false; bf[i].at = body[i == 0 ? Bone.FootL : Bone.FootR].t.position; }
                sinceStep = 0f;
            }
        }

        // ---- jump: a dip, then the legs drive
        if (jumpQueued)
        {
            jumpQueued = false;
            if (bJumpT < 0f && !bAir && footing > 0.4f && health.Stamina > 0.1f && motor > 0.5f && bPunchT < 0f) bJumpT = 0f;
        }
        if (bJumpT >= 0f)
        {
            // a dip, then his legs push for a moment, straightening as they go, and he's carried up to his take-off
            // speed over that push (not all at once)
            bJumpT += dt;
            float dipT = Tu.jumpDipTime, pushT = Mathf.Max(0.02f, Tu.jumpPushTime);
            if (bJumpT < dipT) hipDip = Mathf.MoveTowards(hipDip, Tu.jumpDip * S, dt * Tu.jumpDip / Mathf.Max(0.02f, dipT * 0.8f) * S);
            else
            {
                float k = Mathf.Clamp01((bJumpT - dipT) / pushT);
                float jv = jumpSpeed * jumpScale * Mathf.Lerp(0.5f, 1f, motor) * Mathf.Min(health.LegSupport(-1), health.LegSupport(1));
                hipDip = Mathf.Lerp(Tu.jumpDip * S, -0.03f * S, k);   // (legs straight by the end, up on his toes)
                float dv = jv * k - comV.y;
                if (dv > 0f) foreach (var p in body.parts) if (!p.severed) p.rb.AddForce(Vector3.up * dv, ForceMode.VelocityChange);
                if (k >= 1f)
                {
                    health.SpendStamina(0.12f);
                    airTime = 0f; bJumpT = -1f; bAir = true; bAirT = 0f; hipDip = 0f;
                    for (int i = 0; i < 2; i++) bf[i].swing = false;
                }
            }
        }
        else hipDip = Mathf.MoveTowards(hipDip, 0f, dt * 0.55f * S);

        // ---- the feet: when, which and where
        // how often he steps: his usual rate, faster when his speed would need a longer stride than his legs have
        // (walking his feet stay on the ground about a leg's length apart; running he's in the air between, so longer)
        float pace = Mathf.Max(v.magnitude, vCmd.magnitude);
        // walking: the steps a second the setting says at full walking speed, a few less going slower (people slow
        // down mostly by shortening their stride, a little by stepping less often)
        float cad = Tu.walkStepsPerSecond * Mathf.Clamp(Mathf.Sqrt(pace / Mathf.Max(0.1f, walkSpeed * S)), 0.6f, 1.25f) * legRate * (stumbling ? 1.4f : 1f);
        // running: both feet off the ground between steps (that's what makes a running stride long). It starts once
        // he's going faster than a walk can carry him with Shift held, or is simply going that fast.
        bool runGait = !crouch && !stumbling && pace > Tu.runStartSpeed * S && (sprint || pace > Tu.runWithoutShift * S);
        float stance = 0f;
        if (runGait)
        {
            // steps a second rise only a little with speed (a runner mostly lengthens his stride); his foot is on the
            // ground for a short push, shorter the faster he goes
            // the steps a second the setting says at full sprint, a few less jogging (runners speed up mostly by
            // lengthening their stride)
            cad = Tu.runStepsPerSecond * Mathf.Clamp(Mathf.Pow(pace / Mathf.Max(0.1f, sprintSpeed * S), 0.35f), 0.7f, 1.15f) * legRate;
            stance = Mathf.Lerp(Tu.runContactJog, Tu.runContactSprint, Mathf.InverseLerp(3f, 8f, pace / S)) / legRate;
        }
        float T = 1f / Mathf.Min(cad, 5f * legRate);
        float width = Tu.stanceWidth * S * Mathf.Lerp(1f, Tu.runStanceWidth, run) * (1f + 0.4f * crouchK);
        // where foot i should land, if it lands lead seconds from now: planned for where his body will be by then
        // (a running foot is in the air almost half a second, in which time he's gone the best part of a metre)
        Vector3 Target(int i, float lead)
        {
            float s = i == 0 ? -1f : 1f;
            Vector3 drift = v * Mathf.Max(0f, lead);
            Vector3 hipFlat = Flat(body[i == 0 ? Bone.ThighL : Bone.ThighR].t.position) + drift;
            float ahead = runGait ? stance * Tu.runLandAhead : T * Tu.walkLandAhead;
            Vector3 t = Flat(com) + drift + vCmd * ahead + extra / w * Tu.catchGain + right * s * width;
            Vector3 d = t - hipFlat; float max = (runGait ? Tu.runMaxReach : Tu.walkMaxReach) * LegLen;
            if (d.magnitude > max) t = hipFlat + d.normalized * max;
            return t;
        }
        sinceStep += dt;
        bool anySwing = bf[0].swing || bf[1].swing;
        bool canStep = !bAir && bJumpT < 0f && footing > 0f;
        if (runGait && canStep && forceStep == 0)
        {
            for (int i = 0; i < 2; i++)
            {
                if (bf[i].swing) continue;
                stanceT[i] += dt;
                var footB = body[i == 0 ? Bone.FootL : Bone.FootR];
                if (footB.severed || health.LegSupport(i == 0 ? -1 : 1) < 0.1f) continue;
                float behind = -Vector3.Dot(Flat(bf[i].at) - Flat(com), fwd);
                // pushed off: his short contact is over (or the foot is already well behind him)
                // (not until most of half a stride after the other foot left, so the two stay evenly spaced; only a
                // foot left far behind him goes anyway)
                bool otherJustLeft = Time.time - liftAt[1 - i] < T * 0.8f && behind < 0.8f * LegLen;
                if ((stanceT[i] >= stance || behind > 0.42f * LegLen) && !otherJustLeft)
                {
                    ref var f = ref bf[i];
                    f.swing = true; f.t = 0f; f.from = footB.t.position;
                    // in rhythm: this foot should leave the ground half a stride (T) after the other one did. If the
                    // gap was off, this stride is made a little shorter or longer to win some of it back, so a
                    // gallop (short gap, long gap) evens out over a few strides instead of lasting for ever
                    float gap = Time.time - liftAt[1 - i], fix = 0f;
                    if (gap < 2f * T) fix = Mathf.Clamp(gap - T, -0.3f * T, 0.3f * T) * 0.35f;
                    liftAt[i] = Time.time;
                    f.dur = Mathf.Max(0.18f, 2f * T - stance - fix); f.to = Target(i, f.dur);
                    f.yaw = facing + (i == 0 ? -8f : 8f);
                    lastStepper = i; sinceStep = 0f; CountStep();
                }
            }
        }
        else if (!anySwing && canStep)
        {
            bool moving = vCmd.magnitude > 0.15f * S || v.magnitude > 0.3f * S;
            int pick = -1;
            float d0 = (Flat(bf[0].at) - Target(0, 0f)).magnitude, d1 = (Flat(bf[1].at) - Target(1, 0f)).magnitude;
            // a planted leg stretched too far (left behind, or the body pushed past it): that foot steps now
            float st0 = (Flat(body[Bone.ThighL].t.position) - Flat(bf[0].at)).magnitude, st1 = (Flat(body[Bone.ThighR].t.position) - Flat(bf[1].at)).magnitude;
            float stretch = 0.6f * LegLen;
            if (forceStep != 0) { pick = forceStep < 0 ? 0 : 1; forceStep = 0; }
            else if (Mathf.Max(st0, st1) > stretch && sinceStep > 0.04f) pick = st0 > st1 ? 0 : 1;
            else if (urgency > 0.3f && sinceStep > 0.05f) pick = d0 > d1 ? 0 : 1;                         // catching himself
            else if (moving && sinceStep >= T * 0.98f) pick = Mathf.Max(d0, d1) > 0.35f * LegLen ? (d0 > d1 ? 0 : 1) : 1 - lastStepper;   // his stride
            else if (!moving && sinceStep > 0.22f)
            {
                // standing: only a foot that's out of place, or turned away from where he faces
                float y0 = Mathf.Abs(Mathf.DeltaAngle(bf[0].yaw, facing - 8f)), y1 = Mathf.Abs(Mathf.DeltaAngle(bf[1].yaw, facing + 8f));
                float s0 = d0 / (0.1f * S) + y0 / 35f, s1 = d1 / (0.1f * S) + y1 / 35f;
                if (Mathf.Max(s0, s1) > 1f) pick = s0 > s1 ? 0 : 1;
            }
            if (pick >= 0 && (body[pick == 0 ? Bone.FootL : Bone.FootR].severed || health.LegSupport(pick == 0 ? -1 : 1) < 0.1f)) pick = -1;
            if (pick >= 0)
            {
                ref var f = ref bf[pick];
                f.swing = true; f.t = 0f; f.from = body[pick == 0 ? Bone.FootL : Bone.FootR].t.position;
                f.dur = Mathf.Clamp(T * Mathf.Lerp(Tu.walkSwingPart, 0.95f, run), Mathf.Lerp(0.2f, 0.14f, run), 0.5f) / (urgency > 0.3f ? 1.25f : 1f);
                f.to = Target(pick, f.dur);
                f.yaw = facing + (pick == 0 ? -8f : 8f);
                lastStepper = pick; sinceStep = 0f; CountStep();
            }
        }
        for (int i = 0; i < 2; i++)
        {
            ref var f = ref bf[i];
            var foot = body[i == 0 ? Bone.FootL : Bone.FootR];
            if (!f.swing)
            {
                // planted: it stays where it landed (if he's been dragged off it, it's wherever it is now)
                if ((Flat(foot.t.position) - Flat(f.at)).magnitude > 0.3f * S) f.at = foot.t.position;
                continue;
            }
            f.t += dt;
            float s = Mathf.Clamp01(f.t / f.dur);
            if (s < 0.7f) f.to = Target(i, f.dur - f.t);   // it keeps aiming where he'll need it until it's nearly down
            // the standing leg is getting stretched: hurry this foot down
            int o = 1 - i;
            // (walking only: running, the back leg is always stretched out behind him, and this hurried every stride)
            if (!runGait && !bf[o].swing && (Flat(body[o == 0 ? Bone.ThighL : Bone.ThighR].t.position) - Flat(bf[o].at)).magnitude > 0.55f * LegLen) f.t += dt;
            float gy = GroundAt(f.to, groundY) + AnkleH;
            float lift = Mathf.Lerp(Tu.walkFootLift, Tu.runFootLift, run) * S * Mathf.Lerp(0.55f, 1f, gaitW) + Mathf.Max(0f, gy - f.from.y);
            float e = s * s * (3f - 2f * s);
            Vector3 p = Vector3.Lerp(Flat(f.from), f.to, e);
            // up off the ground first (highest a third of the way through), then forward and down onto the spot
            p.y = Mathf.Lerp(f.from.y, gy, e) + lift * Mathf.Sin(Mathf.PI * Mathf.Sqrt(s));
            f.at = p;
            // it's down when its time is up, or when it touches the ground near where it was going on the way down
            // (not just any touch: at the start of the step the foot is still on the ground it's leaving)
            bool near = (Flat(foot.t.position) - Flat(f.to)).magnitude < 0.15f * S;
            // (running, only near the end of the stride: an early touch cut every stride short, so he stepped faster than set)
            bool touched = contacts[(int)(i == 0 ? Bone.FootL : Bone.FootR)].touching && s > (runGait ? 0.88f : 0.6f) && near && foot.rb.linearVelocity.y - comV.y <= 0.2f;
            if (s >= 1f || touched) { f.swing = false; stanceT[i] = 0f; f.at = new Vector3(foot.t.position.x, Mathf.Min(foot.t.position.y, gy), foot.t.position.z); }
        }
        GaitName = bAir ? "In the air" : bJumpT >= 0f ? "Jumping" : stumbling ? "Stumbling" : crouch ? "Crouching" : runGait ? "Running" : pace > 0.3f * S ? "Walking" : "Standing";
        swingL = bf[0].swing || bAir ? 1f : 0f; swingR = bf[1].swing || bAir ? 1f : 0f;
        footSlip = 0f;

        // ---- the punch's timing (the arm and turn are posed below)
        if (bPunchT >= 0f)
        {
            float was = bPunchT; bPunchT += dt;
            if (was < BWind && bPunchT >= BWind)
            {
                // the strike: weight drives in, the lead foot steps
                Vector3 flat = Flat(bPunchDir).normalized;
                foreach (var p in body.parts) if (p.rb != null && !p.severed) p.rb.AddForce(flat * Tu.punchLunge * S, ForceMode.VelocityChange);
                if (!anySwing) forceStep = -bPunchSide;
            }
            if (bPunchT > BEnd) bPunchT = -1f;
            else facing = Mathf.Atan2(bPunchDir.x, bPunchDir.z) * Mathf.Rad2Deg;
        }
        float pk = bPunchT < 0f ? 0f : bPunchT < BWind ? bPunchT / BWind : bPunchT < BStrike ? 1f - 2f * (bPunchT - BWind) / (BStrike - BWind) : -1f + (bPunchT - BStrike) / (BEnd - BStrike);
        brainTwist = Tu.punchTwist * pk * bPunchSide;   // wound away, whipped through, settling back

        // ---- pose everything, then hold him up through his feet
        BrainPose(dt, motor, fwd, right);
        float support = footing * motor;
        bool pushing = bJumpT >= Tu.jumpDipTime;
        if (noControl || bAir || pushing) support = 0f;   // (off the ground his legs push on nothing; pushing off, the jump is doing it)
        SupportNow = support;
        // in the air he holds himself upright with his body (as a diver or a gymnast does), loosely
        if (bAir || bJumpT >= 0f && support < 0.3f)
        {
            Upright(pelvis.rb, Quaternion.Euler(0f, facing, 0f), Tu.airPosture * motor);
            Upright(chest.rb, Quaternion.Euler(4f, facing, 0f), Tu.airPosture * motor);
        }
        if (support > 0f)
        {
            // leaning: into speeding up, back when braking, forward with speed; crouched, over his knees
            Vector3 lean = vCmd / S * Mathf.Lerp(Tu.leanWalk, Tu.leanRun, run) + (vCmd - v) / S * Tu.leanIntoSpeedUp;
            lean = Vector3.ClampMagnitude(lean, Tu.maxLean) * (stumbling ? 0.3f : 1f);
            Quaternion leanQ = lean.sqrMagnitude > 1e-4f ? Quaternion.AngleAxis(lean.magnitude, Vector3.Cross(Vector3.up, lean.normalized)) : Quaternion.identity;
            // hips turn with whichever leg is forward, shoulders against them
            float zl = Vector3.Dot(Flat(bf[0].at) - Flat(pelvis.t.position), fwd), zr = Vector3.Dot(Flat(bf[1].at) - Flat(pelvis.t.position), fwd);
            float hipTwist = Mathf.Clamp((zl - zr) / (0.5f * S), -1f, 1f) * Tu.hipTwist * gaitW;
            float bend = Tu.crouchBend * crouchK + 18f * hunch;
            Quaternion up = Quaternion.Slerp(Quaternion.identity, leanQ, 0.6f) * Quaternion.Euler(bend * 0.5f, facing + hipTwist - brainTwist * 0.35f, 0f);
            Quaternion upChest = leanQ * Quaternion.Euler(bend + 37f * hunch, facing - hipTwist * Tu.shoulderCounter - brainTwist, 0f);
            float keep = support * Mathf.Lerp(1f, 0.4f, stepBalance * Mathf.Max(stagger, urgency)) * (1f - 0.7f * stagger);
            Upright(pelvis.rb, up, keep); Upright(chest.rb, upChest, keep);
            Upright(body[Bone.Spine].rb, Quaternion.Slerp(up, upChest, 0.5f), keep * 0.6f);

            // his hips: standing tall (lower crouched or soaking up a landing), but never higher than a planted leg reaches
            // (a leg behind him comes up on its toes, so it reaches a little higher); never sunk below a crouch by it
            float stand = AnkleH + LegLen * Tu.standHeight, low = AnkleH + LegLen * Tu.crouchHeight;
            float hipY = groundY + Mathf.Lerp(stand, low, crouchK) - hipDip;
            float reach = -1f;
            for (int i = 0; i < 2; i++)
            {
                if (bf[i].swing || bAir) continue;
                Vector3 hj = body[i == 0 ? Bone.ThighL : Bone.ThighR].t.position;
                float hd = (Flat(hj) - Flat(bf[i].at)).magnitude, L = LegLen * 0.995f;
                reach = Mathf.Max(reach, bf[i].at.y + Mathf.Sqrt(Mathf.Max(0f, L * L - hd * hd)) + Mathf.Clamp01(hd / (0.4f * LegLen)) * 0.07f * S);
            }
            if (reach > 0f) hipY = Mathf.Min(hipY, Mathf.Max(reach, groundY + AnkleH + LegLen * Mathf.Lerp(Mathf.Min(0.72f, Tu.standHeight), Mathf.Min(0.58f, Tu.crouchHeight), crouchK) - hipDip));
            BrainLift(hipY + HipBelowPelvis, support);
            // stumbling he still brakes and steers with whatever leg is under him, only less (a person never stops pushing)
            bool st = stumbling; stumbling = false;
            Move(wish, support * (st ? Tu.stumbleBraking : 1f), dt);
            stumbling = st;
            BrainLegs(support, dt);
        }
        for (int i = 0; i < 2; i++) { prevKnee[i] = i == 0 ? kneeTargetL : kneeTargetR; prevAnkle[i] = i == 0 ? ankleTargetL : ankleTargetR; }
        legsTracked = true;
    }

    // His leg muscles carrying each knee and foot along the path the brain worked out, at that path's own speed: a
    // stepping foot really swings through faster than his body is going (it has to, to get in front of him), and a
    // planted one stays still on the ground, only ever pressed down into it.
    readonly Vector3[] prevKnee = new Vector3[2], prevAnkle = new Vector3[2];
    bool legsTracked;
    void BrainLegs(float support, float dt)
    {
        float g = -Physics.gravity.y * S;
        var Tu = Tn;
        for (int i = 0; i < 2; i++)
        {
            int s = i == 0 ? -1 : 1;
            var foot = body[s < 0 ? Bone.FootL : Bone.FootR]; var shin = body[s < 0 ? Bone.ShinL : Bone.ShinR];
            if (foot.severed || shin.severed || health.LegSupport(s) <= 0.05f) continue;
            float legMass = (body[s < 0 ? Bone.ThighL : Bone.ThighR].mass + shin.mass + foot.mass) * (scaledPhysics ? body.MassScale : 1f);
            bool inAir = bf[i].swing || bAir;
            Vector3 kT = s < 0 ? kneeTargetL : kneeTargetR, aT = s < 0 ? ankleTargetL : ankleTargetR;
            // how fast the targets are moving (where they were last step, against now)
            Vector3 kV = legsTracked ? (kT - prevKnee[i]) / dt : Vector3.zero, aV = legsTracked ? (aT - prevAnkle[i]) / dt : Vector3.zero;
            kV = Vector3.ClampMagnitude(kV, 14f * S); aV = Vector3.ClampMagnitude(aV, 16f * S);
            float hold = footHold * support * (1f - 0.6f * stagger);
            float r = legRate, r2 = r * r;
            Vector3 Fk = ((kT - shin.t.position) * Tu.kneePull * r2 + (kV - shin.rb.linearVelocity) * Tu.legDamping * r) * legMass * 0.5f;
            shin.rb.AddForce(Vector3.ClampMagnitude(Fk, legMass * 60f * S * r2) * hold);
            Vector3 aErr = aT - foot.t.position;
            if (!inAir) { aErr.y = Mathf.Min(aErr.y, 0f); aV = Vector3.zero; }
            Vector3 Fa = (aErr * Tu.footPull * r2 + (aV - foot.rb.linearVelocity) * Tu.legDamping * r) * legMass * 0.5f;
            foot.rb.AddForce((Vector3.ClampMagnitude(Fa, legMass * 90f * S * r2) + (inAir ? Vector3.up * legMass * g : Vector3.zero)) * hold);
        }
    }

    void BrainLift(float want, float support)
    {
        var pelvis = body[Bone.Pelvis];
        float err = want - pelvis.t.position.y, vy = pelvis.rb.linearVelocity.y;
        float g = -Physics.gravity.y, gS = g * S;
        float F = (gS * 0.93f + err * liftStrength * g - vy * liftDamping) * body.TotalMass * support;
        F = Mathf.Clamp(F, 0f, body.TotalMass * gS * Tn.legPushLimit);   // (legs can push about three times his weight: a landing)
        pelvis.rb.AddForce(Vector3.up * F * 0.6f);
        body[Bone.Chest].rb.AddForce(Vector3.up * F * 0.4f);
        PushFeet(Vector3.down * F);
    }

    // ------------------------------------------------------------------ posing: muscles, legs, body, arms
    void BrainPose(float dt, float motor, Vector3 fwd, Vector3 right)
    {
        var Tu = Tn;
        foreach (var p in body.parts)
        {
            if (p.joint == null) continue;
            float k = p.id == Bone.Spine || p.id == Bone.Chest ? Mathf.Max(0.45f, motor) : motor;
            if (p.broken) k *= 0.12f;
            if (p.severed) k = 0.04f;
            if (p.IsLeg && health.LegsParalysed) k = 0.03f;
            if (p.IsLeg && !p.severed && !p.broken && !health.LegsParalysed) k *= p.id == Bone.FootL || p.id == Bone.FootR ? 1.1f * legRate * legRate : 0.95f * legRate * legRate;
            body.Drive(p, k);
        }

        // ---- legs, by IK to where each foot has to be
        var pel = body[Bone.Pelvis].t;
        for (int i = 0; i < 2; i++)
        {
            int s = i == 0 ? -1 : 1;
            var thigh = body[s < 0 ? Bone.ThighL : Bone.ThighR]; var shin = body[s < 0 ? Bone.ShinL : Bone.ShinR]; var foot = body[s < 0 ? Bone.FootL : Bone.FootR];
            if (thigh.severed || thigh.joint == null) continue;
            Vector3 H = thigh.t.position;
            Vector3 A = bf[i].at;
            Quaternion fy = Quaternion.Euler(0f, bf[i].yaw, 0f);
            if (bAir)
            {
                // in the air: knees up at first, then legs reaching down (and a little ahead) for the ground
                float rise = Mathf.Clamp01(bAirT / 0.35f);
                float drop = comV.y < 0f ? 1f : 0f;
                float len = LegLen * Mathf.Lerp(0.62f, 0.92f, Mathf.Max(drop * rise, 1f - Mathf.Clamp01(bAirT / 0.15f)));
                A = H + Vector3.down * len + Flat(comV) * 0.08f + right * s * Tu.stanceWidth * 0.3f * S + fwd * (s * 0.06f * S);
                fy = Quaternion.Euler(0f, facing + s * 8f, 0f);
            }
            A.y = Mathf.Max(A.y, groundY + AnkleH * 0.98f - 0.05f * S);
            Vector3 d = A - H; float dist = d.magnitude;
            Vector3 dn = dist > 1e-4f ? d / dist : Vector3.down;
            dist = Mathf.Clamp(dist, 0.25f * LegLen, 0.995f * LegLen);
            float a1 = Mathf.Acos(Mathf.Clamp((L1 * L1 + dist * dist - L2 * L2) / (2f * L1 * dist), -1f, 1f)) * Mathf.Rad2Deg;
            float kneeA = 180f - Mathf.Acos(Mathf.Clamp((L1 * L1 + L2 * L2 - dist * dist) / (2f * L1 * L2), -1f, 1f)) * Mathf.Rad2Deg;
            Vector3 pole = fy * Vector3.forward;
            Vector3 ax = Vector3.Cross(dn, pole); if (ax.sqrMagnitude < 1e-6f) ax = Vector3.Cross(dn, pel.forward);
            Vector3 thighDir = Quaternion.AngleAxis(a1, ax.normalized) * dn;
            Vector3 kf = Vector3.ProjectOnPlane(pole, thighDir); if (kf.sqrMagnitude < 1e-6f) kf = pel.forward;
            body.PoseRotation(thigh, Quaternion.Inverse(pel.rotation) * Quaternion.LookRotation(kf.normalized, -thighDir));
            if (!shin.severed) body.Pose(shin, -kneeA);
            // the foot: flat to the ground; toes up through the swing, pushing off at the back of the stride
            if (!foot.severed && !shin.severed)
            {
                Vector3 n = bAir ? Vector3.up : groundN;
                Vector3 ff = Vector3.ProjectOnPlane(fy * Vector3.forward, n).normalized;
                float pitch = 0f;
                if (bf[i].swing) pitch = -Tu.toesUpInSwing * Mathf.Sin(Mathf.PI * Mathf.Clamp01(bf[i].t / bf[i].dur));
                else if (!bAir) { float behind = -Vector3.Dot(Flat(A) - Flat(com), fwd); pitch = Mathf.Clamp((behind - 0.22f * S) / (0.15f * S), 0f, 1f) * Tu.pushOffToes * gaitW; }
                else pitch = 10f;
                Quaternion want = Quaternion.AngleAxis(pitch, Vector3.Cross(n, ff)) * Quaternion.LookRotation(ff, n);
                body.PoseRotation(foot, Quaternion.Inverse(shin.t.rotation) * want);
            }
            // for the hidden leg hold and the readout: where this puts the knee and ankle, and the angles
            Vector3 kneeW = H + thighDir * L1;
            if (s < 0) { kneeTargetL = kneeW; ankleTargetL = A; } else { kneeTargetR = kneeW; ankleTargetR = A; }
            Vector3 tl = pel.InverseTransformDirection(thighDir);
            float hipAng = Mathf.Atan2(tl.z, -tl.y) * Mathf.Rad2Deg;
            if (s < 0) { hipL = hipAng; kneeL = kneeA; ankleL = 0f; } else { hipR = hipAng; kneeR = kneeA; ankleR = 0f; }
        }

        // ---- spine and head: a steady head, eyes where you look; breathing
        bBreath += dt;
        float camPitch = cam != null && playerControlled ? cam.Pitch : 0f, camYaw = cam != null && playerControlled ? cam.Yaw : facing;   // (someone else looks where he's going, not where your camera does)
        float look = Mathf.DeltaAngle(body[Bone.Chest].t.eulerAngles.y, camYaw);
        float breath = Mathf.Sin(bBreath * 1.6f) * Tu.breathing * (1f - gaitW);
        body.Pose(body[Bone.Spine], 5f * crouchK + 2f * sprintK * gaitW + 20f * hunch + breath * 0.5f, look * 0.15f + chestTwist * 0.4f - brainTwist * 0.3f);
        body.Pose(body[Bone.Chest], 5f * crouchK + 4f * sprintK * gaitW + 30f * hunch - breath, look * 0.2f + chestTwist * 0.6f - brainTwist * 0.5f);
        body.Pose(body[Bone.Head], camPitch * 0.75f - 10f * crouchK - 5f * sprintK * gaitW - 30f * hunch, look * 0.65f);

        // ---- arms
        for (int s = -1; s <= 1; s += 2)
        {
            bool reach = (s < 0 ? reachL : reachR) || (s < 0 ? aimL : aimR);
            var ad = s < 0 ? armL : armR;
            if (ad.on && !Loose(s)) { DrivenArm(s, ad, motor); continue; }
            if (bPunchT >= 0f && s == bPunchSide) { PunchArm(s, motor); continue; }
            if (Blocking && !Loose(s)) { GuardArm(s, motor); continue; }   // B: forearms up over his face
            if (reach || Loose(s)) { ArmPose(s, reach, motor); continue; }
            var u = body[s < 0 ? Bone.UpperArmL : Bone.UpperArmR]; var l = body[s < 0 ? Bone.LowerArmL : Bone.LowerArmR]; var hnd = body[s < 0 ? Bone.HandL : Bone.HandR];
            if (u.severed) continue;
            if (bPunchT >= 0f)
            {
                // the other hand comes up to guard his face
                body.Pose(u, 35f, 0f, 12f); body.Pose(l, 125f); body.Pose(hnd, 0f);
                continue;
            }
            // each arm swings with the opposite leg: forward as that foot comes forward, back as it goes back. How far
            // forward the opposite foot is against this side's foot, over the stride, says where in the swing it is.
            Vector3 pel0 = Flat(body[Bone.Pelvis].t.position);
            float zSame = Vector3.Dot(Flat(bf[s < 0 ? 0 : 1].at) - pel0, fwd), zOpp = Vector3.Dot(Flat(bf[s < 0 ? 1 : 0].at) - pel0, fwd);
            float phase = Mathf.Clamp((zOpp - zSame) / (0.55f * LegLen), -1f, 1f);
            float runArm = sprintK * gaitW;
            float swing = phase * Mathf.Lerp(Tu.walkArmSwing, Tu.runArmSwing, runArm) * gaitW;
            // walking the elbow is nearly straight, bending a little on the forward swing; running it's held at a right
            // angle and the hand drives up toward the chin going forward, back past the hip going back
            float elbow = Mathf.Lerp(Tu.walkElbow, Tu.runElbow, runArm) + Mathf.Max(0f, swing) * Mathf.Lerp(Tu.walkElbowOnSwing, Tu.runElbowOnSwing, runArm) + 20f * crouchK;
            float outA = Mathf.Lerp(Tu.walkArmsOut, Tu.runArmsOut, runArm) + (stumbling ? urgency * Tu.stumbleArmsOut : 0f) + (bAir && bJumpT < 0f && !(bf[0].swing || bf[1].swing) ? 30f : 0f);
            body.Drive(u, motor * Mathf.Lerp(1f, Tu.runArmStrength, runArm)); body.Drive(l, motor * Mathf.Lerp(1f, 1f + (Tu.runArmStrength - 1f) * 0.6f, runArm));
            if (stumbling) swing += 40f * (VoxelGrid.Noise(new Vector3(Time.time * 3f, s * 5f, 3f)) - 0.5f) * urgency;   // windmilling to catch it
            if (bJumpT >= 0f) swing = bJumpT < Tu.jumpDipTime ? -40f : 65f;   // swung back in the dip, driven up pushing off
            else if (bAir && bAirT < 0.25f) swing = Mathf.Lerp(65f, 25f, bAirT / 0.25f);   // and settling in the air
            swing = swing * (1f - 0.6f * hunch) + 22f * hunch; elbow += 15f * hunch;
            body.Pose(u, swing + 3f, 0f, outA);
            body.Pose(l, elbow);
            body.Pose(hnd, 4f + 8f * sprintK);
        }
    }

    // the punching arm: fist by the chin, then reached out to where you aim, then back to guard
    void PunchArm(int s, float motor)
    {
        var u = body[s < 0 ? Bone.UpperArmL : Bone.UpperArmR]; var l = body[s < 0 ? Bone.LowerArmL : Bone.LowerArmR]; var hnd = body[s < 0 ? Bone.HandL : Bone.HandR];
        if (u.severed || u.joint == null) return;
        var chest = body[Bone.Chest].t;
        if (bPunchT < BWind || bPunchT > BStrike + 0.06f)
        {
            body.Pose(u, 30f, 0f, 20f); body.Pose(l, 135f); body.Pose(hnd, 0f);
            body.Drive(u, 1.2f * motor); body.Drive(l, 1.2f * motor);
            return;
        }
        // arm IK: shoulder to the target, the elbow behind and below, the forearm folding toward the target
        float La = 24f * HumanBody.P * sizeScale, Lb = 26f * HumanBody.P * sizeScale;
        Vector3 Sh = u.t.position;
        Vector3 T = Sh + bPunchDir * (La + Lb) * Tn.punchReach;
        Vector3 d = T - Sh; float dist = Mathf.Clamp(d.magnitude, 0.3f * (La + Lb), 0.995f * (La + Lb)); Vector3 dn = d.normalized;
        float a1 = Mathf.Acos(Mathf.Clamp((La * La + dist * dist - Lb * Lb) / (2f * La * dist), -1f, 1f)) * Mathf.Rad2Deg;
        float elbow = 180f - Mathf.Acos(Mathf.Clamp((La * La + Lb * Lb - dist * dist) / (2f * La * Lb), -1f, 1f)) * Mathf.Rad2Deg;
        Vector3 pole = (Vector3.down + chest.right * s * 0.6f).normalized;
        Vector3 ax = Vector3.Cross(dn, pole); if (ax.sqrMagnitude < 1e-6f) ax = chest.right;
        Vector3 upper = Quaternion.AngleAxis(a1, ax.normalized) * dn;
        Vector3 fold = Vector3.ProjectOnPlane(dn, upper); if (fold.sqrMagnitude < 1e-6f) fold = Vector3.ProjectOnPlane(chest.forward, upper);
        body.PoseRotation(u, Quaternion.Inverse(chest.rotation) * Quaternion.LookRotation(fold.normalized, -upper));
        body.Pose(l, elbow); body.Pose(hnd, 0f);
        body.Drive(u, 1.9f * motor); body.Drive(l, 1.6f * motor);
        // the muscles snapping it out
        if (hnd.rb != null) hnd.rb.AddForce((T - hnd.t.position) * Tn.punchSnap * sizeScale, ForceMode.Acceleration);
    }
}
