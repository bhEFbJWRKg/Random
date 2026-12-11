// GLOW BENCH, 2D (overwhelmed 2: ported from Arena's GlowBench.cs). The built-in benchmark. F7 starts it (F7 or Esc
// stops it). Hands off the mouse and keys while it runs: about 65 seconds.
//
// Both parts run on their own world, always the same seed (1234), so every run measures the same thing:
//   1. BLASTS AND BLOOD (30 s): you stand at the start of the world while explosions go off round you (never close
//      enough to hurt you), 6 to 14 m away on both sides: craters, flying dirt, buildings coming down as loose chunks,
//      and blood sprayed over it all, running and pooling. Measured from 4 s to 28 s.
//   2. ACROSS THE LAND (32 s): you are carried across the world at 10 m/s, a metre over the ground, so new ground keeps
//      streaming in and old ground is dropped. Measured from 4 s to 30 s.
// The explosions come in the same order every run (Unity's random numbers are seeded at the start and put back after).
//
// For each: the average frame, the middle frame, the slowest 1%, the single worst frame, frames over 50 ms, and the
// garbage made per frame. F9's full report is saved for each part too ("GLOW bench" folder next to glow.json).
// The results show on screen (F7 or Esc to close) and are added to glow_bench.txt (next to glow.json) with the build
// and the date, so runs can be compared over time.
// Afterwards your own world comes back as you left it (its seed, every hole you made, what you took from containers),
// and you're put back where you stood. The hit-stop is off while it runs and the frame rate cap is lifted, then put back.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class GlowBench : MonoBehaviour
{
    const int Seed = 1234;
    static GlowBench run;
    public static bool Running => run != null && run.stage != Stage.Done;
    public static void Toggle()
    {
        if (run == null) { run = new GameObject("GLOW Bench").AddComponent<GlowBench>(); return; }
        if (run.stage == Stage.Done) { Destroy(run.gameObject); run = null; return; }
        run.Finish("stopped");
    }

    enum Stage { Blasts, Land, Done }
    Stage stage = Stage.Blasts;
    float t0, nextBlast, nextSpray, groundY; int blastN, groundFrame;
    World world; StickmanController you;
    Vector2 home, startAt;
    readonly List<float> frames = new List<float>();
    double gcSum; int gcN;
    Unity.Profiling.ProfilerRecorder gc;
    readonly List<string> lines = new List<string>();
    string status = "";
    // what's put back afterwards
    int oldSeed, oldVsync, oldTarget; bool oldHitStop;
    List<World.Edit> oldEdits;
    readonly List<KeyValuePair<int, List<ItemStack>>> oldLoot = new List<KeyValuePair<int, List<ItemStack>>>();
    Random.State oldRandom;
    GlowProfiler prof; string oldFolder; bool profiled;
    GUIStyle style;

    float UPM => world != null ? world.UnitsPerMetre : 1f;

    void Awake() { useGUILayout = false; }
    void Start()
    {
        world = World.Instance; you = StickmanController.Player;
        if (world == null || !world.Ready || world.Settings == null) { lines.Add("The world isn't made yet: nothing to measure."); stage = Stage.Done; return; }
        if (you == null || !you.IsReady || you.IsDead) { lines.Add("There's no living player to run it with (R revives you)."); stage = Stage.Done; return; }
        // what to put back
        oldSeed = world.Seed; oldEdits = new List<World.Edit>(world.Edits);
        foreach (var kv in LootSpots.Opened) oldLoot.Add(new KeyValuePair<int, List<ItemStack>>(kv.Key, new List<ItemStack>(kv.Value)));
        home = you.Position;
        oldVsync = QualitySettings.vSyncCount; oldTarget = Application.targetFrameRate; oldHitStop = Tune.D.hitStop;
        oldRandom = Random.state;
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; Tune.D.hitStop = false;
        Random.InitState(Seed);
        // (F9's reports from the bench go in their own folder, not on the desktop)
        prof = GlowProfiler.Instance;
        if (prof != null) { oldFolder = prof.folder; prof.folder = System.IO.Path.Combine(Application.persistentDataPath, "GLOW bench"); }
        gc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame");
        lines.Add("GLOW bench, " + Glow.Build + ", " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ", " + Screen.width + "x" + Screen.height + ", " + SystemInfo.processorType + ", " + SystemInfo.graphicsDeviceName + (Application.isEditor ? " (in the editor)" : ""));
        // the bench's own world
        world.Begin(Seed);
        startAt = world.SpawnFor(0);
        you.Teleport(startAt);
        BeginBlasts();
    }

    void BeginBlasts()
    {
        stage = Stage.Blasts; t0 = Time.realtimeSinceStartup; profiled = false; Clear();
        nextBlast = 1f; nextSpray = 0.5f; blastN = 0;
        status = "1/2  BLASTS AND BLOOD";
    }

    void BeginLand()
    {
        stage = Stage.Land; t0 = Time.realtimeSinceStartup; profiled = false; Clear();
        you.Teleport(startAt);
        groundY = world.GroundAt(startAt.x); groundFrame = 0;
        status = "2/2  ACROSS THE LAND";
    }

    void Clear() { frames.Clear(); gcSum = 0; gcN = 0; }

    void Update()
    {
        var k = Keyboard.current;
        if (stage == Stage.Done)
        {
            if (GlowEngine.AutoBenching) { foreach (var l in lines) Debug.Log("GLOW bench: " + l); Application.Quit(); }   // (couldn't run, or finished: nobody is watching)
            if (k != null && k.escapeKey.wasPressedThisFrame) { Destroy(gameObject); run = null; }
            return;
        }
        if (k != null && k.escapeKey.wasPressedThisFrame) { Finish("stopped"); return; }
        if (you == null || world == null) { Finish("stopped"); return; }
        float t = Time.realtimeSinceStartup - t0;
        if (!you.IsDead && you.Health < you.MaxHealth) you.Heal(you.MaxHealth);   // (kept whole: nothing should reach him, this is a net)
        if (stage == Stage.Blasts)
        {
            float upm = UPM;
            if (t >= nextBlast && t < 27f)
            {
                nextBlast += 0.6f;
                // both sides in turn, 6 to 14 m out: always past the blast's reach (2.2 x its radius)
                float side = (blastN++ & 1) == 0 ? 1f : -1f;
                float x = startAt.x + side * Random.Range(6f, 14f) * upm;
                float r = Random.Range(0.8f, 1.6f) * upm;
                Vector2 at = new Vector2(x, world.GroundAt(x) + Random.Range(-0.5f, 0.3f) * upm);
                World.Explode(at, r, 7f * upm, 60f);
            }
            if (t >= nextSpray && t < 27f && BloodSystem.Instance != null)
            {
                nextSpray += 0.25f;
                float x = startAt.x + Random.Range(-10f, 10f) * upm;
                Vector2 at = new Vector2(x, world.GroundAt(x) + Random.Range(1f, 3f) * upm);
                BloodSystem.Instance.Spray(at, new Vector2(Random.Range(-1f, 1f), Random.Range(-0.2f, 1f)).normalized, Random.Range(0.6f, 1.4f));
            }
            Measure(t, 4f, 28f);
            if (t >= 30f) { lines.Add(Result("Blasts and blood")); BeginLand(); }
        }
        else if (stage == Stage.Land)
        {
            if (t > 2f)
            {
                // carried across the land at 10 m/s, a metre over the ground as it was made (the ground is looked up every
                // 6th frame: each look makes a small list, and the bench measures garbage too)
                float upm = UPM;
                Vector2 p = you.Position;
                float nx = p.x + 10f * upm * Time.unscaledDeltaTime;
                if (groundFrame++ % 6 == 0) groundY = world.GroundAt(nx);
                you.Teleport(new Vector2(nx, groundY + 1.2f * upm));
            }
            Measure(t, 4f, 30f);
            if (t >= 32f) { lines.Add(Result("Across the land")); Finish("done"); }
        }
    }

    void Measure(float t, float from, float to)
    {
        if (t < from || t >= to) return;
        if (!profiled)
        {
            profiled = true;
            if (prof != null && !prof.Recording) { prof.seconds = to - from; prof.Begin(); }
        }
        frames.Add(Time.unscaledDeltaTime);
        if (gc.Valid) { gcSum += gc.LastValue; gcN++; }
    }

    string Result(string what)
    {
        if (frames.Count == 0) return what + ": no frames measured";
        var f = new List<float>(frames); f.Sort();
        double sum = 0; foreach (var x in f) sum += x;
        float avg = (float)(sum / f.Count), med = f[f.Count / 2], p99 = f[Mathf.Min(f.Count - 1, (int)(f.Count * 0.99f))], worst = f[f.Count - 1];
        int over = 0; foreach (var x in f) if (x > 0.05f) over++;
        return $"{what}: {1f / avg:0} fps average ({avg * 1000f:0.0} ms), middle frame {med * 1000f:0.0} ms, slowest 1% {p99 * 1000f:0} ms, worst {worst * 1000f:0} ms, {over} frames over 50 ms, garbage {(gcN > 0 ? gcSum / gcN / 1024.0 : 0):0.0} KB a frame ({f.Count} frames)";
    }

    void Finish(string how)
    {
        if (stage == Stage.Done) return;
        if (how != "done") lines.Add("Stopped early.");
        stage = Stage.Done; status = "";
        // your world back: its seed, every hole you made, what you took, and you where you stood
        if (world != null && oldEdits != null)
        {
            world.Begin(oldSeed, oldEdits);
            foreach (var kv in oldLoot) LootSpots.SetContents(kv.Key, kv.Value, false);
            if (you != null) you.Teleport(home);
        }
        Random.state = oldRandom;
        QualitySettings.vSyncCount = oldVsync; Application.targetFrameRate = oldTarget; Tune.D.hitStop = oldHitStop;
        if (gc.Valid) gc.Dispose();
        if (prof != null) prof.folder = oldFolder;
        try
        {
            string file = System.IO.Path.Combine(Application.persistentDataPath, "glow_bench.txt");
            System.IO.File.AppendAllText(file, string.Join("\n", lines) + "\n\n");
            lines.Add("Saved to " + file);
        }
        catch (System.Exception e) { lines.Add("Couldn't save: " + e.Message); }
        foreach (var l in lines) Debug.Log(l);
        lines.Add("Esc or F7 to close.");
        if (GlowEngine.AutoBenching) Application.Quit();   // (started by -glowbench: nobody is watching)
    }

    void OnDestroy() { if (run == this) run = null; if (stage != Stage.Done) Finish("stopped"); }

    // (drawn over everything: the results show over the game)
    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        GUI.depth = -30;
        if (style == null) { style = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true }; style.normal.textColor = new Color(0.85f, 1f, 0.85f); }
        var c = GUI.color;
        if (stage != Stage.Done)
        {
            float t = Time.realtimeSinceStartup - t0;
            var r = new Rect((Screen.width - 460f) * 0.5f, 50f, 460f, 30f);
            GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = c;
            GUI.Label(new Rect(r.x + 10f, r.y + 6f, r.width - 20f, r.height), "GLOW BENCH  " + status + "  " + t.ToString("0") + " s   (hands off; Esc stops)", style);
            return;
        }
        float w = Mathf.Min(Screen.width - 40f, 900f), lh = 36f, h = lh * lines.Count + 16f;
        var box = new Rect((Screen.width - w) * 0.5f, 50f, w, h);
        GUI.color = new Color(0f, 0f, 0f, 0.75f); GUI.DrawTexture(box, Texture2D.whiteTexture); GUI.color = c;
        for (int i = 0; i < lines.Count; i++) GUI.Label(new Rect(box.x + 12f, box.y + 8f + i * lh, w - 24f, lh), lines[i], style);
    }
}
