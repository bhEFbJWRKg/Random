// Recorded animation clips (made by mocap.py from videos or motion-capture files) played on him.
//
// His moves: with clips called Walk, Run, JumpStand, JumpWalk and JumpRun in Assets/Resources/Clips, those ARE how he
// moves. WASD walks him with the Walk clip, Shift runs with Run, Space jumps with whichever jump fits (standing still,
// walking, running). Walking and running go at the speed the clip was recorded at (his stride matched to his own leg
// length), the clip slowing down as he gets going so his feet don't slide. A jump plays its crouch, launches him at the
// moment the recording left the ground, holds its in-the-air pose for as long as he's in the air, and lands when he
// lands. Still in the air after that (jumping off something high, or walking off an edge), he goes into Fall: arms
// wheeling, legs pedalling. Dropping too fast (HumanMotion.fallRagdollSpeed) he loses it and goes to the ragdoll.
// Letting go of the keys, he eases back to standing and his own balance takes over. Crouching (Ctrl or C) uses
// CrouchIdle standing still and CrouchWalk moving. J switches these moves off and on (off: his old procedural moves).
//
// Punches (F, with any power but Elastic, whose rubber punch is its own): a clip with a "hand" and a "hit" line
// (mocap.py --punch) is a punch. F picks one for the hand whose turn it is (StraightL/R, HookL/R, UppercutL/R),
// turns him to where you aim and plays it. Walking, running or crouching, only his upper body punches (the legs keep
// going); standing still, all of him does. Whatever the fist meets around the clip's "hit" moment gets hit. Punches
// play faster than they were recorded, his chest and arms turn further into them than the boxer's did, and he drives
// a step in as the fist lands, so they hit hard and look it.
// Any clip: K plays the chosen one (K again stops it), Shift+K picks the next.
//
// While a clip has him he's still his ragdoll: every part is a real physics body sent to where the clip has it each
// step (HumanMotion's animated mode), his arms and head a little loosely so they carry some weight. Walls and the
// ground push back; a real hit knocks him off course and drops him into the full ragdoll, mid-move, as in GTA.
//
// What a clip holds, for each frame and each of 14 parts (not the hands: they follow the forearms): the way the part
// points and the axis its joint bends round (for the hips, chest and head, their up and their right), in his own space
// (+z forward at the start). Each part is turned from its standing pose to that. Optional lines: "loop 1" (repeats),
// "stride" (how fast it moved, in leg lengths a second), "takeoff" and "land" (a jump's seconds in the air).
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-20)]   // (poses him before HumanMotion lays the pose out each physics step)
public class HumanClips : MonoBehaviour
{
    public class Clip
    {
        public string name; public float fps; public int frames;
        public bool loop;                  // repeats until stopped (walks, runs: mocap.py --loop)
        public float stride;               // how fast the actor went, in leg lengths a second (0: not known)
        public float takeoff = -1f, land = -1f;   // a jump: when it leaves the ground and comes down (seconds)
        public int hand = -1; public float hit = -1f;   // a punch: which hand (0 left, 1 right) and when it lands (seconds)
        public Vector3[] d, h;             // [frame * 14 + part]
        public float Length => frames / fps;
        public bool IsJump => takeoff >= 0f && land > takeoff;
        public bool IsPunch => hand >= 0 && hit > 0f;
    }

    static readonly Bone[] Parts = { Bone.Pelvis, Bone.Spine, Bone.Chest, Bone.Head, Bone.UpperArmL, Bone.LowerArmL, Bone.UpperArmR, Bone.LowerArmR,
                                     Bone.ThighL, Bone.ShinL, Bone.FootL, Bone.ThighR, Bone.ShinR, Bone.FootR };
    const int N = 14;
    const float EaseIn = 0.25f, Blend = 0.2f, Settle = 0.2f, PunchBlend = 0.06f, PunchOut = 0.12f;
    const float PunchRate = 1.25f;   // punches play this much faster than the recording
    const float PunchAmp = 1.3f;     // and turn his chest and arms this much further than the boxer did (1: as recorded)
    const float PunchLunge = 2.2f;   // the step he drives in with as it lands (m/s, at normal size)
    static readonly bool[] Upper = new bool[16];   // the parts a punch moves while his legs keep walking
    static HumanClips() { foreach (var b in new[] { Bone.Spine, Bone.Chest, Bone.Head, Bone.UpperArmL, Bone.LowerArmL, Bone.HandL, Bone.UpperArmR, Bone.LowerArmR, Bone.HandR }) Upper[(int)b] = true; }

    static List<Clip> clips;
    public static IReadOnlyList<Clip> All { get { Load(); return clips; } }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { clips = null; }
    static Clip Find(string name) { Load(); foreach (var c in clips) if (c.name == name) return c; return null; }

    public bool moves = true;              // J: walk, run and jump with the clips

    HumanBody body; HumanMotion motion;
    int pick;
    Clip playing; bool auto;               // what's playing, and whether his moves chose it (not K)
    float t, w; bool started; float waitT;
    float blendT; bool settling; float settleT;
    bool launched; float airT;
    float legLen = 0.85f;
    readonly Quaternion[] restInv = new Quaternion[16];
    readonly Quaternion[] from = new Quaternion[16];      // the pose it's blending from (where he was)
    readonly Quaternion[] last = new Quaternion[16];      // the last pose it set (to blend out of into the next)
    readonly Quaternion[] rot = new Quaternion[16];
    readonly Quaternion[] rotO = new Quaternion[16];      // a punch's pose, over the top of a walk
    readonly Quaternion[] rotF = new Quaternion[16];      // the punch's first pose (what it's turned further from)
    bool lunged;
    Clip over; float overT, overBlendT;                    // a punch played on his upper body only
    readonly Quaternion[] rotFall = new Quaternion[16];   // the Fall clip's pose (in the air too long)
    float fallW, fallT, offT, holdT;
    readonly int[] lastPunch = { -1, -1 };
    Quaternion hipFrom, hipLast = Quaternion.identity;
    string note = ""; float noteT;

    public string Playing => playing != null ? playing.name : null;

    void Start()
    {
        body = GetComponent<HumanBody>(); motion = GetComponent<HumanMotion>();
        if (motion != null) motion.jumpHook = TryJump;
        // his leg, hip joint to ankle (the clips' speeds are in leg lengths)
        var th = body[Bone.ThighL]; var ft = body[Bone.FootL];
        if (th != null && ft != null) legLen = Mathf.Max(0.3f, Vector3.Distance(th.t.position, ft.t.position));
        for (int i = 0; i < 16; i++) { last[i] = Quaternion.identity; from[i] = Quaternion.identity; }
    }

    // ------------------------------------------------------------------ loading
    static void Load()
    {
        if (clips != null) return;
        clips = new List<Clip>();
        foreach (var ta in Resources.LoadAll<TextAsset>("Clips"))
        {
            var c = Parse(ta.text, ta.name);
            if (c != null) clips.Add(c); else Debug.LogWarning($"Clips: {ta.name} isn't a clip from mocap.py");
        }
        clips.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
    }

    static Clip Parse(string text, string fallbackName)
    {
        var lines = text.Split('\n');
        if (lines.Length < 6 || !lines[0].StartsWith("STICKCLIP")) return null;
        var c = new Clip { name = fallbackName, fps = 30f };
        int row = 1;
        for (; row < lines.Length; row++)
        {
            var l = lines[row].Trim();
            if (l.StartsWith("name ")) c.name = l.Substring(5).Trim();
            else if (l.StartsWith("fps ")) c.fps = F(l.Substring(4));
            else if (l.StartsWith("frames ")) c.frames = int.Parse(l.Substring(7), CultureInfo.InvariantCulture);
            else if (l.StartsWith("loop ")) c.loop = l.Substring(5).Trim() == "1";
            else if (l.StartsWith("stride ")) c.stride = F(l.Substring(7));
            else if (l.StartsWith("takeoff ")) c.takeoff = F(l.Substring(8));
            else if (l.StartsWith("land ")) c.land = F(l.Substring(5));
            else if (l.StartsWith("hand ")) c.hand = Mathf.RoundToInt(F(l.Substring(5)));
            else if (l.StartsWith("hit ")) c.hit = F(l.Substring(4));
            else if (l.StartsWith("parts ")) { row++; break; }
        }
        if (c.frames <= 0 || c.fps <= 0f) return null;
        c.d = new Vector3[c.frames * N]; c.h = new Vector3[c.frames * N];
        for (int f = 0; f < c.frames; f++, row++)
        {
            if (row >= lines.Length) { c.frames = f; break; }
            var v = lines[row].Split(' ');
            if (v.Length < N * 6) { c.frames = f; break; }
            for (int k = 0; k < N; k++) { c.d[f * N + k] = V(v, k * 6); c.h[f * N + k] = V(v, k * 6 + 3); }
        }
        return c.frames > 0 ? c : null;
    }
    static Vector3 V(string[] v, int i) => new Vector3(F(v[i]), F(v[i + 1]), F(v[i + 2]));
    static float F(string s) => float.Parse(s.Trim(), CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ keys
    void Update()
    {
        var k = Keyboard.current; if (k == null || body == null || motion == null) return;
        if (HumanPowers.MenuOpen || !motion.playerControlled) return;   // (someone else's body: no keys)
        if (k.jKey.wasPressedThisFrame)
        {
            moves = !moves;
            if (!moves && auto) Stop();
            Say(moves ? "Mocap moves ON (walk, run, jump from the clips)   J to switch off" : "Mocap moves OFF (his own walk)   J to switch on");
        }
        if (k.kKey.wasPressedThisFrame)
        {
            Load();
            if (clips.Count == 0) Say("No clips: put mocap.py's .txt files in Assets/Resources/Clips");
            else if (k.leftShiftKey.isPressed) { pick = (pick + 1) % clips.Count; Say($"Clip: {clips[pick].name} ({clips[pick].Length:0.0} s)   K to play"); }
            else if (playing != null && !auto) Stop();
            else Play(clips[Mathf.Clamp(pick, 0, clips.Count - 1)], false);
        }
    }

    void Say(string s) { note = s; noteT = Time.unscaledTime + 3f; }

    bool CanMove => moves && motion.state == HumanMotion.State.Standing && !motion.noControl && !motion.animated && !motion.externalPose
                     && !motion.floating && body.parts != null && Time.time - motion.AnimatedHitAt > 1f;

    Clip WantMove()
    {
        bool going = motion.Wish.sqrMagnitude > 0.04f;
        if (motion.Crouching) return going ? Find("CrouchWalk") : Find("CrouchIdle");
        return !going ? null : motion.SprintHeld ? Find("Run") ?? Find("Walk") : Find("Walk");
    }
    bool Busy => playing != null && (playing.IsJump || playing.IsPunch);   // (plays to the end before his moves change)

    // ------------------------------------------------------------------ punches (PowerKit's F)
    public bool PunchActive => over != null || (playing != null && playing.IsPunch);
    float PunchTime => over != null ? overT : t;
    Clip PunchClip => over ?? (playing != null && playing.IsPunch ? playing : null);
    // around the moment the fist lands: whatever it meets now gets hit
    public bool PunchStriking { get { var c = PunchClip; return c != null && PunchTime > c.hit - 0.12f && PunchTime < c.hit + 0.08f; } }

    // side: -1 left, +1 right. False: no punch clip for that hand, or he can't (PowerKit throws its own punch then)
    public bool Punch(int side)
    {
        if (!CanMove || PunchActive || (playing != null && (!auto || playing.IsJump))) return false;
        int hand = side > 0 ? 1 : 0;
        Load();
        int n = 0; foreach (var c in clips) if (c.hand == hand && c.IsPunch) n++;
        if (n == 0) return false;
        // a different one from last time (if there's more than one)
        int pickN = n > 1 ? Random.Range(0, n - 1) : 0;
        if (n > 1 && pickN >= lastPunch[hand]) pickN++;
        lastPunch[hand] = pickN;
        Clip pick = null; int k = 0;
        foreach (var c in clips) if (c.hand == hand && c.IsPunch && k++ == pickN) { pick = c; break; }
        motion.faceAim = true;
        if (playing != null && playing.loop && !settling) { over = pick; overT = 0f; overBlendT = 0f; }   // walking: arms and chest only
        else Play(pick, true);                                                                             // standing: all of him
        Pose(pick, 0f, rotF);
        lunged = false;
        return true;
    }

    // Space: a mocap jump, if there is one for how he's moving (otherwise his own jump)
    bool TryJump()
    {
        // (landing from one jump, you can go straight into the next)
        bool midJump = playing != null && playing.IsJump && !(launched && t >= playing.land);
        if (midJump && auto) return true;   // (pressed again mid-jump: nothing. Letting it through gave a second, physics-only jump: the jerk)
        if (!CanMove || (playing != null && !auto) || motion.SupportNow < 0.5f) return false;
        float spd = motion.Speed;
        var c = spd < 0.6f ? Find("JumpStand") : motion.SprintHeld && spd > 2.5f ? Find("JumpRun") : Find("JumpWalk");
        if (c == null) c = Find("JumpStand");
        if (c == null || !c.IsJump) return false;
        Play(c, true);
        return true;
    }

    public void Play(Clip c, bool byMoves)
    {
        if (motion.state != HumanMotion.State.Standing) { if (!byMoves) Say("He has to be standing to play a clip"); return; }
        bool switching = playing != null && motion.clipOn;
        // blend from wherever he is: the last clip's pose if one was playing, otherwise his body as it is now
        foreach (var p in body.parts)
        {
            if (p == null || p.t == null) continue;
            int i = (int)p.id;
            from[i] = switching ? last[i] : p.parent != null && p.parent.t != null ? Quaternion.Inverse(p.parent.t.rotation) * p.t.rotation : Quaternion.identity;
        }
        hipFrom = switching ? hipLast : Quaternion.Inverse(Quaternion.Euler(0f, motion.Facing, 0f)) * body[Bone.Pelvis].t.rotation;
        foreach (var p in body.parts)
        {
            if (p == null) continue;
            restInv[(int)p.id] = Quaternion.Inverse(p.IsTorso || p.id == Bone.Head ? Frame(Vector3.up, Vector3.right) : Frame(p.b - p.a, Vector3.right));
        }
        // a walk turning into a run (or back) carries on at the same point in its stride
        float phase = switching && playing.loop && c.loop ? (t / playing.Length) % 1f : 0f;
        if (!c.loop) over = null;   // (a jump or a punch has all of him)
        playing = c; auto = byMoves; t = phase * c.Length; blendT = 0f; settling = false;
        started = switching; waitT = 0f; launched = false; airT = 0f;
        motion.clipOn = true;
        motion.clipSpeed = c.stride > 0f && (c.loop || c.IsJump) ? c.stride * legLen : 0f;
        if (!byMoves) Say($"Playing {c.name}");
    }

    public void Stop()
    {
        playing = null; auto = false; settling = false; over = null;
        if (motion != null) { motion.clipOn = false; motion.clipHip = Quaternion.identity; motion.clipSpeed = 0f; motion.faceAim = false; }
    }

    static Quaternion Frame(Vector3 d, Vector3 h)
    {
        if (d.sqrMagnitude < 1e-8f) d = Vector3.down;
        if (Vector3.Cross(d, h).sqrMagnitude < 1e-6f) h = Mathf.Abs(d.z) < 0.9f ? Vector3.forward : Vector3.up;
        return Quaternion.LookRotation(d, h);
    }

    // ------------------------------------------------------------------ choosing his moves and playing
    void FixedUpdate()
    {
        if (motion == null || body == null) return;
        float dt = Time.fixedDeltaTime;

        // his moves: which clip, if any, he should be in now
        if (playing == null || auto)
        {
            bool canMove = CanMove;
            if (canMove && playing != null && playing.IsPunch && started)
            {
                // starting to move in the middle of a punch: the punch carries on over his upper body, his legs walk
                var go = WantMove();
                if (go != null && go.loop) { over = playing; overT = t; overBlendT = PunchBlend; Play(go, true); }
            }
            if (!Busy)
            {
                Clip want = canMove ? WantMove() : null;
                if (want != null && want != playing) Play(want, true);
                else if (want == null && playing != null && !settling) { settling = true; settleT = 0f; }
                else if (want != null) settling = false;
            }
            if (!canMove && playing != null && !started) { Stop(); return; }
            if (!canMove && over != null) over = null;
        }
        if (playing == null) return;

        // knocked out of it (hit, fell, a power took over): it's over, the ragdoll has him
        if (started && !motion.Animated) { Stop(); return; }
        if (!started)
        {
            if (motion.Animated) started = true;
            else if ((waitT += dt) > 0.3f) { if (!auto) Say("Couldn't start the clip (he needs his feet on the ground)"); Stop(); return; }
        }
        var c = playing;

        // how fast it plays: a walk or run at the pace he's actually going (so his feet keep up with the ground)
        float rate = 1f;
        if (c.loop && c.stride > 0f) rate = Mathf.Clamp(motion.Speed / Mathf.Max(0.1f, c.stride * legLen), 0.35f, 1.3f);
        if (c.IsPunch) rate = PunchRate;

        // a jump: launched at its take-off; in the air it holds its in-the-air pose until he comes down
        if (c.IsJump)
        {
            if (!launched && t >= c.takeoff) { motion.QueueJump(); launched = true; airT = 0f; }
            if (launched)
            {
                airT += dt;
                bool down = motion.SupportNow > 0.5f && airT > 0.12f;
                if (!down && t >= c.land - 1f / c.fps) rate = 0f;          // still up: hold
                else if (down && t < c.land) rate = 4f;                     // down sooner than the recording: hurry to the landing (jumping straight there was a jerk)
            }
        }

        if (t >= c.Length && !c.loop)
        {
            if (!auto) { Stop(); return; }
            // a jump's landing done: straight on into walking or running, or ease back to standing
            t = c.Length;
            var next = CanMove ? WantMove() : null;
            if (next != null) { Play(next, true); return; }
            if (!settling) { settling = true; settleT = 0f; }
        }
        // blending: in from where he was, and (letting go of the keys) out to standing straight
        blendT += dt;
        w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(blendT / (!auto ? EaseIn : c.IsPunch ? PunchBlend : Blend)));
        float stand = 0f;
        if (settling)
        {
            settleT += dt;
            stand = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(settleT / Settle));
            rate *= 1f - stand;
            if (settleT >= Settle) { Stop(); return; }
        }

        Pose(c, t, rot);

        // in the air longer than the clip expects (a jump's in-the-air pose held past its moment, or walked off an
        // edge): into Fall, arms wheeling; touching down, straight back out of it
        bool held = c.IsJump && launched && rate == 0f;
        holdT = held ? holdT + dt : 0f;
        offT = c.loop && motion.SupportNow < 0.5f ? offT + dt : 0f;
        float fallWant = holdT > 0.15f || offT > 0.3f ? 1f : 0f;
        var fall = fallWant > 0f || fallW > 0f ? Find("Fall") : null;
        if (fall == null) fallW = 0f;
        else
        {
            fallW = Mathf.MoveTowards(fallW, fallWant, dt * (fallWant > fallW ? 4f : 8f));
            fallT += dt;
            Pose(fall, fallT, rotFall);
            for (int i = 0; i < 16; i++) rot[i] = Quaternion.Slerp(rot[i], rotFall[i], fallW);
        }

        // a punch over the top of a walk: its chest, head and arms, blended in fast and out at the end
        float ow = 0f;
        if (over != null)
        {
            overT += dt * PunchRate; overBlendT += dt;
            if (overT >= over.Length) over = null;
            else
            {
                Pose(over, overT, rotO);
                ow = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(overBlendT / PunchBlend)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((over.Length - overT) / PunchOut));
            }
        }
        motion.faceAim = PunchActive;
        // the punch drives him a step in just before the fist lands
        var pc = PunchClip;
        if (pc != null && !lunged && PunchTime >= pc.hit - 0.08f)
        {
            lunged = true;
            motion.Lunge(Quaternion.Euler(0f, motion.Facing, 0f) * Vector3.forward * PunchLunge * (legLen / 0.85f));
        }

        Quaternion hip = Quaternion.Slerp(Quaternion.Slerp(hipFrom, rot[(int)Bone.Pelvis], w), Quaternion.identity, stand);
        motion.clipHip = hip; hipLast = hip;
        foreach (var p in body.parts)
        {
            if (p == null || p.parent == null || p.joint == null || p.severed) continue;
            int i = (int)p.id, pi = (int)p.parent.id;
            Quaternion clipLocal = Quaternion.Inverse(rot[pi]) * rot[i];
            if (Upper[i] && c.IsPunch) clipLocal = Harder(clipLocal, i, pi);
            if (ow > 0f && Upper[i]) clipLocal = Quaternion.Slerp(clipLocal, Harder(Quaternion.Inverse(rotO[pi]) * rotO[i], i, pi), ow);
            Quaternion local = Quaternion.Slerp(Quaternion.Slerp(from[i], clipLocal, w), Quaternion.identity, stand);
            last[i] = local;
            body.PoseRotation(p, local);
        }
        t += dt * rate;
    }

    // each part's turn at a moment of a clip (from its standing pose), into R
    void Pose(Clip c, float time, Quaternion[] R)
    {
        int f0, f1; float ft;
        if (c.loop) { ft = (time * c.fps) % c.frames; f0 = Mathf.FloorToInt(ft) % c.frames; f1 = (f0 + 1) % c.frames; }
        else { ft = Mathf.Min(time * c.fps, c.frames - 1.001f); f0 = Mathf.FloorToInt(ft); f1 = Mathf.Min(f0 + 1, c.frames - 1); }
        float u = ft - Mathf.Floor(ft);
        for (int k = 0; k < N; k++)
        {
            Vector3 d = Vector3.Lerp(c.d[f0 * N + k], c.d[f1 * N + k], u), h = Vector3.Lerp(c.h[f0 * N + k], c.h[f1 * N + k], u);
            int i = (int)Parts[k];
            R[i] = Frame(d, h) * restInv[i];
        }
        R[(int)Bone.HandL] = R[(int)Bone.LowerArmL]; R[(int)Bone.HandR] = R[(int)Bone.LowerArmR];
    }

    // a punch, turned further than the boxer turned it (from its first pose), so it whips round harder
    Quaternion Harder(Quaternion local, int i, int pi) => Quaternion.SlerpUnclamped(Quaternion.Inverse(rotF[pi]) * rotF[i], local, PunchAmp);

    void OnGUI()
    {
        bool show = playing != null && !auto;
        if (Time.unscaledTime > noteT && !show) return;
        string s = show ? (playing.loop ? $"Clip: {playing.name} (looping)   K stops it" : $"Clip: {playing.name}  {t:0.0} / {playing.Length:0.0} s   (K stops it)") : note;
        GUI.Label(new Rect(Screen.width / 2 - 250, Screen.height - 60, 500, 24), s);
    }

    void OnDisable() { Stop(); if (motion != null && motion.jumpHook == TryJump) motion.jumpHook = null; }
}
