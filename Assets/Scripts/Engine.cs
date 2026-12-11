// GLOW ENGINE, 2D (overwhelmed 2: ported from Arena's Engine.cs). The engine layer: the settings you can change while
// the game runs, the measuring tools, and the parts that decide how much work things get. It makes itself when the
// game starts. You don't add this anywhere.
//
//   Tune      numbers you can change while the game runs: edit glow.json (Unity's persistent data folder: on Windows
//             %USERPROFILE%\AppData\LocalLow\<company>\Overwhelmed!\glow.json). Read again within a second of saving;
//             new settings appear in the file by themselves.
//   Hud       F6: frame rate, frame time, the worst frame in the last second, garbage made a frame, bodies, the Clock
//   Clock     jobs that run every so often (looking, deciding, planning a way), spread over frames within a budget.
//             Nothing uses it yet (there is no AI in the game right now): it's here for when there is
//   HitStop   a split-second freeze on your heavy moments (an explosion close to you, for now)
//   Bubbles   the ground has colliders only round what moves (CollisionBubbles.cs)
//   Bench     F7: GLOW BENCH (GlowBench.cs), the built-in benchmark
//   Report    F9: five seconds of where every frame's time goes, saved as a file (GlowProfiler.cs)
// (Arena's Director tiers, blob shadows and dynamic resolution are not here: there is only the player for the tiers to
// work on, a 2D game casts no shadows, and the pixel camera draws at a fixed pixel size.)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public static class Glow
{
    // The build, shown in the F6 readout, the F9 report and glow_bench.txt. Bump it with every change worth measuring
    public const string Build = "overwhelmed 5 (streaming garbage)";
}

// ------------------------------------------------------------------------------------------------- tunables
[System.Serializable]
public class TuneData
{
    public bool hud = true;               // F6 readout
    public bool hitStop = true;           // a split-second freeze on your heavy moments
    public float hitStopLength = 1f;      // 1 = as tuned; 0.5 half as long, 2 twice
    public float hitStopBlastRange = 25f; // metres: explosions further than this from the camera don't hold the game
    public float clockBudget = 2f;        // ms a frame for the Clock's jobs; what doesn't fit runs first next frame
    public bool collisionBubbles = false; // the ground has colliders only round what moves (CollisionBubbles.cs: off, it measured no faster here)
}

public static class Tune
{
    public static TuneData D = new TuneData();
    static string path; static System.DateTime stamp; static float nextCheck;
    public static string Path => path;
    public static void Init()
    {
        path = System.IO.Path.Combine(Application.persistentDataPath, "glow.json");
        Load(true);
    }
    // read the file if it changed (checked once a second: editing it while playing just works)
    public static void Poll()
    {
        if (Time.unscaledTime < nextCheck || path == null) return;
        nextCheck = Time.unscaledTime + 1f;
        Load(false);
    }
    static void Load(bool first)
    {
        try
        {
            if (!System.IO.File.Exists(path)) { Save(); return; }
            var t = System.IO.File.GetLastWriteTimeUtc(path);
            if (!first && t == stamp) return;
            stamp = t;
            var d = new TuneData();
            JsonUtility.FromJsonOverwrite(System.IO.File.ReadAllText(path), d);
            D = d;
            if (first) Save();   // (adds any new settings to an old file)
        }
        catch (System.Exception e) { Debug.LogWarning("glow.json: " + e.Message); }
    }
    static void Save()
    {
        try { System.IO.File.WriteAllText(path, JsonUtility.ToJson(D, true)); stamp = System.IO.File.GetLastWriteTimeUtc(path); }
        catch (System.Exception e) { Debug.LogWarning("glow.json: " + e.Message); }
    }
}

// ------------------------------------------------------------------------------------------------- the engine object
[DefaultExecutionOrder(100)]
public class GlowEngine : MonoBehaviour
{
    static GlowEngine inst;
    public static Transform Cam;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (inst != null) return;
        Tune.Init();
        var go = new GameObject("GLOW Engine");
        inst = go.AddComponent<GlowEngine>();
        go.AddComponent<GlowProfiler>();
        CollisionBubbles.Ensure();
        DontDestroyOnLoad(go);
    }

    Unity.Profiling.ProfilerRecorder gc;
    GUIStyle style;

    void Awake() { useGUILayout = false; }   // (no GUILayout here: skip the layout pass every frame)
    void OnEnable() { gc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame"); }
    void OnDisable() { if (gc.Valid) gc.Dispose(); }

    void Update()
    {
        Tune.Poll();
        HitStop.Tick();
        using (PerfLog.Section("Clock: all jobs this frame")) Clock.Tick();
        var k = Keyboard.current;
        if (k != null && k.f6Key.wasPressedThisFrame) Tune.D.hud = !Tune.D.hud;
        if (k != null && k.f7Key.wasPressedThisFrame) GlowBench.Toggle();
        AutoBench();
        var cm = Camera.main; Cam = cm != null ? cm.transform : null;
        Frames();
    }

    // ---- "-glowbench" on the command line: the bench starts by itself 5 s after the world is made, and the game quits
    // when it's done (for measuring a build without anyone at the keys: Overwhelmed!.exe -glowbench)
    static bool autoChecked, autoBench; static float autoT = -1f;
    public static bool AutoBenching => autoBench;
    void AutoBench()
    {
        if (!autoChecked) { autoChecked = true; autoBench = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-glowbench") >= 0; if (autoBench) Application.runInBackground = true; }
        if (!autoBench || autoT == -2f) return;
        var w = World.Instance;
        if (w == null || !w.Ready) return;
        if (autoT < 0f) autoT = Time.realtimeSinceStartup + 5f;
        if (Time.realtimeSinceStartup >= autoT) { autoT = -2f; GlowBench.Toggle(); }
    }

    // ---- frame times (the last second), and the readout built from them twice a second
    static readonly float[] ring = new float[240]; static int ringN, ringI;
    float hudT, gcSum; int gcN;
    string hudLine = "", hudLine2 = "";
    void Frames()
    {
        ring[ringI] = Time.unscaledDeltaTime; ringI = (ringI + 1) % ring.Length; ringN = Mathf.Min(ringN + 1, ring.Length);
        if (gc.Valid) { gcSum += gc.LastValue; gcN++; }
        if ((hudT -= Time.unscaledDeltaTime) > 0f || !Tune.D.hud) return;
        hudT = 0.5f;   // (twice a second: each new line of text is built from scratch)
        float sum = 0f, worst = 0f, span = 0f; int n = 0;
        for (int i = 0; i < ringN && span < 1f; i++)
        {
            float d = ring[(ringI - 1 - i + ring.Length) % ring.Length];
            sum += d; span += d; n++; if (d > worst) worst = d;
        }
        float avg = n > 0 ? sum / n : 0f;
        float kb = gcN > 0 ? gcSum / gcN / 1024f : 0f; gcSum = 0f; gcN = 0;
        int bodies = 0; foreach (var s in StickmanController.All) if (s != null) bodies++;
        hudLine = $"GLOW  {(avg > 0f ? 1f / avg : 0f):0} FPS   {avg * 1000f:0.0} ms   worst {worst * 1000f:0} ms";
        var w = World.Instance;
        string ground = w == null ? "" : CollisionBubbles.On ? $"   ground colliders {w.ChunksColliding}/{w.ChunksLoaded} chunks" : $"   ground colliders all {w.ChunksLoaded} chunks";
        hudLine2 = $"garbage {(gc.Valid ? kb.ToString("0.0") + " KB" : "?")} a frame   bodies {bodies}   clock {Clock.Ran}/{Clock.Jobs} jobs{ground}";
    }

    void OnGUI()
    {
        if (!Tune.D.hud || Event.current.type != EventType.Repaint) return;
        if (style == null) { style = new GUIStyle(GUI.skin.label) { fontSize = 12 }; style.normal.textColor = new Color(0.85f, 1f, 0.85f); }
        float w = 470f, h = 18f, y = Screen.height - 10f - 2f * h;
        var c = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.45f); GUI.DrawTexture(new Rect(8f, y - 3f, w, 2f * h + 6f), Texture2D.whiteTexture);
        GUI.color = c;
        GUI.Label(new Rect(14f, y, w, h), hudLine, style);
        GUI.Label(new Rect(14f, y + h, w, h), hudLine2, style);
    }
}

// ------------------------------------------------------------------------------------------------- hit-stop
// Devil May Cry's trick: when something lands hard, everything holds for a few hundredths of a second, so the blow
// reads as heavy. Never more than once every 0.15 s (a burst doesn't stutter the game). Whatever time speed the rest of
// the game set this frame is what gets held, then given back.
public static class HitStop
{
    public static float Factor { get; private set; } = 1f;   // how much the freeze is slowing time right now (1 none)
    const float Hold = 0.04f;                                // time runs at 4% while it holds
    static float until, lastAt = -9f, applied = -1f, under = 1f;

    // strength 0..1: 30 ms for a light one up to 100 ms for the heaviest
    public static void Hit(float strength)
    {
        if (!Tune.D.hitStop) return;
        float now = Time.unscaledTime;
        if (now - lastAt < 0.15f) return;
        lastAt = now;
        until = Mathf.Max(until, now + Mathf.Lerp(0.03f, 0.1f, Mathf.Clamp01(strength)) * Mathf.Max(0f, Tune.D.hitStopLength));
    }
    // an explosion (world units): the closer to the camera and the bigger, the longer (nothing past hitStopBlastRange)
    public static void Blast(Vector2 at, float radius)
    {
        var cam = GlowEngine.Cam; if (cam == null) return;
        float upm = World.Instance != null ? Mathf.Max(0.0001f, World.Instance.UnitsPerMetre) : 1f;   // (the World's size, the one blasts are made in)
        float d = Vector2.Distance(cam.position, at) / upm, r = radius / upm;
        float k = Mathf.Clamp01(1f - d / Mathf.Max(1f, Tune.D.hitStopBlastRange)) * Mathf.Clamp01(r / 2f);
        if (k > 0.15f) Hit(0.4f + 0.6f * k);
    }

    // (the engine, once a frame, after everything else has set the time speed)
    public static void Tick()
    {
        // give back what we held last frame, unless someone else has set the speed since
        if (applied >= 0f && Mathf.Abs(Time.timeScale - applied) < 1e-6f) Time.timeScale = under;
        applied = -1f; Factor = 1f;
        if (Time.unscaledTime >= until) return;
        if (Time.timeScale < 0.01f || GlowBench.Running) { until = 0f; return; }
        under = Time.timeScale;
        Time.timeScale = under * Hold;
        applied = Time.timeScale; Factor = Hold;
    }
}

// THE CLOCK (Arena 81). One list of jobs that run every so often. Each runs at its own rate, starting at a random point
// so they don't all fall on one frame; each frame the ones that are due run until the budget (Tune.clockBudget, ms) is
// spent, and the rest run first next frame. Use it for anything that thinks on a timer: Clock.Add(this, 0.2f, Look).
public static class Clock
{
    public sealed class Job
    {
        public System.Action run; public float every, next; public Behaviour owner; public bool gone;
        public void Soon() { next = 0f; }   // (as soon as the budget allows)
    }
    static readonly List<Job> jobs = new List<Job>();
    static int cursor;
    static readonly System.Diagnostics.Stopwatch sw = new System.Diagnostics.Stopwatch();
    public static int Ran, Waited, Jobs;   // (last frame: the F6 readout)

    public static Job Add(Behaviour owner, float every, System.Action run, bool soon = false)
    {
        var j = new Job { owner = owner, every = Mathf.Max(0.01f, every), run = run };
        j.next = soon ? 0f : Time.time + Random.value * j.every;
        jobs.Add(j);
        return j;
    }
    public static void Remove(Job j) { if (j != null) j.gone = true; }   // (taken out of the list on the next tick)

    // once a frame (the engine)
    public static void Tick()
    {
        float now = Time.time, budget = Tune.D.clockBudget;
        Ran = 0; Waited = 0;
        // the gone taken out (swap with the last: order doesn't matter, the cursor wraps)
        for (int i = jobs.Count - 1; i >= 0; i--) if (jobs[i].gone || jobs[i].owner == null) { jobs[i] = jobs[jobs.Count - 1]; jobs.RemoveAt(jobs.Count - 1); }
        int n = jobs.Count; Jobs = n;
        if (n == 0) return;
        if (cursor >= n) cursor = 0;
        sw.Restart();
        int c = 0;
        for (; c < n; c++)
        {
            var j = jobs[(cursor + c) % n];
            if (now < j.next || !j.owner.isActiveAndEnabled) continue;
            if (Ran > 0 && sw.Elapsed.TotalMilliseconds >= budget) { for (int r = c; r < n; r++) { var w = jobs[(cursor + r) % n]; if (now >= w.next && w.owner.isActiveAndEnabled) Waited++; } break; }
            j.next = now + j.every * Random.Range(0.85f, 1.15f);   // (a little jitter keeps them spread)
            using (PerfLog.Section("Clock: a job")) j.run();
            Ran++;
        }
        cursor = (cursor + c) % n;   // (next frame starts where this one stopped: what waited goes first)
    }
}
