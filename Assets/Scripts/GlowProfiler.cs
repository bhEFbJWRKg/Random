// Performance report (overwhelmed 2: ported from Arena's HumanProfiler.cs). Press F9 and for 5 seconds it records where
// every frame's time goes, then writes a JSON file to your Desktop (OverwhelmedPerf_<date>_<time>.json) and says where
// it saved it on screen.
//
// What's in the report, most expensive first:
//  - frames: average fps, average and worst frame times, the slowest 1% of frames, processor or graphics card
//  - unity: Unity's own measurements (scripts, 2D physics, rendering, draw calls, garbage made each frame...)
//  - scripts: every timed piece of our code (PerfLog.Time), per object: milliseconds a frame, calls a frame, its share
//    of the frame, its worst single call, and the garbage it made
//  - sections: named heavy jobs inside the code (PerfLog.Section)
//  - objects: everything in the scene, grouped by its top object: script time, renderers, physics bodies (and how many
//    are awake) and colliders
//  - notes: plain hints on what looks expensive
// It costs nothing when it isn't recording. Unity's own numbers need the editor or a Development Build (in a normal
// build they come out as 0; everything else still works). Made by the GLOW engine. You don't add this anywhere.
using System;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.InputSystem;

// the timers in our scripts: `using var perf = PerfLog.Time(this, "FixedUpdate");` at the top of a method,
// or `using (PerfLog.Section("Blood: flow")) { ... }` round a piece of one
public static class PerfLog
{
    public static bool Recording;
    static readonly double TickMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;

    public class Entry { public string obj, root, script, method; public double ms, worst, kb, worstKb; public long calls; }
    public static readonly Dictionary<(UnityEngine.Object, string), Entry> Entries = new Dictionary<(UnityEngine.Object, string), Entry>();

    public struct Scope : IDisposable
    {
        readonly UnityEngine.Object owner; readonly string what; readonly long start, mem0; readonly bool on;
        // (and the garbage it made, from the script heap's size before and after. It counts in pages, so it only sees
        // the big ones, the allocations that cause hitches, which is what it's for)
        public Scope(UnityEngine.Object owner, string what) { this.owner = owner; this.what = what; on = Recording; start = on ? System.Diagnostics.Stopwatch.GetTimestamp() : 0; mem0 = on ? UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() : 0; }
        public void Dispose()
        {
            if (!on || !Recording) return;
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * TickMs;
            if (!Entries.TryGetValue((owner, what), out var e))
            {
                e = new Entry { method = what };
                if (owner is Component c)
                {
                    e.obj = c != null ? c.gameObject.name : "(destroyed)";
                    e.root = c != null ? c.transform.root.name : "(destroyed)";
                    e.script = owner.GetType().Name;
                }
                else { e.obj = "(code)"; e.root = "(code)"; e.script = "section"; }
                Entries[(owner, what)] = e;
            }
            e.ms += ms; e.calls++; if (ms > e.worst) e.worst = ms;
            double kb = Math.Max(0L, UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - mem0) / 1024.0;
            e.kb += kb; if (kb > e.worstKb) e.worstKb = kb;
        }
    }

    public static Scope Time(UnityEngine.Object owner, string method) => new Scope(owner, method);
    public static Scope Section(string name) => new Scope(null, name);
}

public class GlowProfiler : MonoBehaviour
{
    void Awake() { useGUILayout = false; }   // (no GUILayout here: skip the layout pass every frame)
    public float seconds = 5f;
    [Tooltip("Folder to save in. Empty = your Desktop")] public string folder = "";
    public static GlowProfiler Instance { get; private set; }
    void OnEnable() { Instance = this; }
    public bool Recording => recording;
    public string LastPath { get; private set; }

    // ---------------------------------------------------------------- the JSON
    [Serializable] public class Report
    {
        public string game, build, date, unityVersion, device, gpu, scene;
        public float seconds; public int frames;
        public Frames frameStats = new Frames();
        public Setup setup = new Setup();
        public List<Stat> unity = new List<Stat>();
        public List<Script> scripts = new List<Script>();
        public List<Script> sections = new List<Script>();
        public List<Obj> objects = new List<Obj>();
        public List<string> notes = new List<string>();
    }
    [Serializable] public class Frames { public float avgFps, avgMs, worstMs, slowest1PercentMs, bestMs, cpuMainThreadMs, cpuRenderThreadMs, gpuMs; public string limitedBy; }
    [Serializable] public class Setup { public bool inEditor; public string renderPipeline, resolution; public int vSyncCount, targetFrameRate, physicsStepsPerSecond; public float physicsStepsPerFrame; }
    [Serializable] public class Stat { public string name, unit; public double avgPerFrame, maxPerFrame; }
    [Serializable] public class Script { public string obj, root, script, method; public double msPerFrame, callsPerFrame, shareOfFramePercent, worstCallMs, garbageKbPerFrame, worstCallGarbageKb; }
    [Serializable] public class Obj { public string name; public double scriptMsPerFrame; public int renderers, visibleRenderers, rigidbodies, awakeRigidbodies, colliders, children; }

    bool recording; float t0; readonly List<float> frameMs = new List<float>();
    double cpuSum, rtSum, gpuSum; int timingN;
    readonly FrameTiming[] timing = new FrameTiming[1];
    readonly List<(ProfilerRecorder rec, string name, string unit)> recs = new List<(ProfilerRecorder, string, string)>();
    readonly Dictionary<string, (double sum, double max)> statSums = new Dictionary<string, (double, double)>();
    string message; float messageUntil;
    GUIStyle style;

    // Unity's own numbers worth having, when it has them (any this version of Unity doesn't have are skipped)
    static readonly string[] Wanted = {
        "Main Thread", "Render Thread", "PlayerLoop", "BehaviourUpdate", "FixedBehaviourUpdate", "LateBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate",
        "Update.ScriptRunBehaviourUpdate", "FixedUpdate.ScriptRunBehaviourFixedUpdate",
        "Physics2D.Simulate", "Physics2D.Step", "Physics2D.FindNewContacts", "Physics2D.UpdateBodies", "Physics2D.Callbacks", "Physics2D.Interpolation",
        "Camera.Render", "RenderLoop.Draw", "RenderLoop.DrawSRPBatcher", "SRPBatcher.Flush", "Render2D", "Gfx.WaitForPresentOnGfxThread", "Gfx.WaitForGfxCommandsFromMainThread",
        "Gfx.PresentFrame", "Gfx.WaitForRenderThread", "WaitForTargetFPS",
        "Texture2D.Apply", "Mesh.UploadMeshData", "Sprite.Create", "GUI.Repaint", "GC.Collect",
        "Draw Calls Count", "Batches Count", "SetPass Calls Count", "Triangles Count", "Vertices Count",
        "GC Allocated In Frame", "GC Allocation In Frame Count", "System Used Memory", "Total Used Memory", "GC Used Memory",
        "EditorLoop", "PostLateUpdate.FinishFrameRendering", "CullScriptable", "Instantiate", "Destroy", "GameObject.Activate", "GameObject.Deactivate", "AddComponent",
        "Shader.CreateGPUProgram" };

    void Update()
    {
        var k = Keyboard.current;
        if (k != null && k.f9Key.wasPressedThisFrame && !recording) Begin();
        if (!recording) return;
        frameMs.Add(Time.unscaledDeltaTime * 1000f);
        // how long the processor and the graphics card each spent on a frame (says which one is holding the fps back)
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].cpuMainThreadFrameTime > 0)
        { cpuSum += timing[0].cpuMainThreadFrameTime; rtSum += timing[0].cpuRenderThreadFrameTime; gpuSum += timing[0].gpuFrameTime; timingN++; }
        foreach (var (rec, name, unit) in recs)
        {
            if (!rec.Valid) continue;
            double v = rec.LastValue;
            if (unit == "ms") v /= 1e6;                     // Unity counts time in nanoseconds
            else if (unit == "MB") v /= 1024.0 * 1024.0;
            statSums.TryGetValue(name, out var s);
            statSums[name] = (s.sum + v, Math.Max(s.max, v));
        }
        if (Time.unscaledTime - t0 >= seconds) Finish();
    }

    public void Begin()   // (public, for GLOW BENCH)
    {
        recording = true; t0 = Time.unscaledTime;
        frameMs.Clear(); statSums.Clear(); PerfLog.Entries.Clear(); cpuSum = rtSum = gpuSum = 0; timingN = 0;
        foreach (var r in recs) r.rec.Dispose();
        recs.Clear();
        var handles = new List<ProfilerRecorderHandle>();
        ProfilerRecorderHandle.GetAvailable(handles);
        var want = new HashSet<string>(Wanted);
        foreach (var h in handles)
        {
            var d = ProfilerRecorderHandle.GetDescription(h);
            if (!want.Contains(d.Name)) continue;
            want.Remove(d.Name);
            string unit = d.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds ? "ms" : d.UnitType == ProfilerMarkerDataUnit.Bytes ? (d.Name.Contains("In Frame") ? "bytes" : "MB") : "count";
            // started explicitly (the default doesn't start it), and adding up every time it runs in a frame
            var rec = new ProfilerRecorder(h, 4, ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.WrapAroundWhenCapacityReached);
            rec.Start();
            recs.Add((rec, d.Name, unit));
        }
        PerfLog.Recording = true;
        frameMs.Clear();   // (skip the frame we started on)
    }

    void Finish()
    {
        recording = false; PerfLog.Recording = false;
        int n = Mathf.Max(1, frameMs.Count);
        var r = new Report
        {
            game = "Overwhelmed!", build = Glow.Build, date = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            unityVersion = Application.unityVersion, device = SystemInfo.processorType + ", " + SystemInfo.systemMemorySize + " MB RAM",
            gpu = SystemInfo.graphicsDeviceName, scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,
            seconds = seconds, frames = frameMs.Count
        };
        // frames
        var sorted = new List<float>(frameMs); sorted.Sort();
        double total = 0; foreach (var f in frameMs) total += f;
        double avg = total / n;
        r.frameStats.avgMs = (float)avg; r.frameStats.avgFps = (float)(1000.0 / Math.Max(0.001, avg));
        if (sorted.Count > 0)
        {
            r.frameStats.worstMs = sorted[sorted.Count - 1]; r.frameStats.bestMs = sorted[0];
            int c = Mathf.Max(1, sorted.Count / 100); double s1 = 0; for (int i = 0; i < c; i++) s1 += sorted[sorted.Count - 1 - i];
            r.frameStats.slowest1PercentMs = (float)(s1 / c);
        }
        if (timingN > 0)
        {
            r.frameStats.cpuMainThreadMs = (float)Round(cpuSum / timingN); r.frameStats.cpuRenderThreadMs = (float)Round(rtSum / timingN); r.frameStats.gpuMs = (float)Round(gpuSum / timingN);
            float c = Mathf.Max(r.frameStats.cpuMainThreadMs, r.frameStats.cpuRenderThreadMs);
            r.frameStats.limitedBy = r.frameStats.gpuMs <= 0f ? "unknown (no graphics card timing)" : r.frameStats.gpuMs > c ? "graphics card (GPU)" : "processor (CPU)";
        }
        else r.frameStats.limitedBy = "unknown (turn on Frame Timing Stats in Player Settings for this)";
        r.setup.inEditor = Application.isEditor;
        var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        r.setup.renderPipeline = rp != null ? rp.GetType().Name + " (" + rp.name + ")" : "Built-in";
        r.setup.resolution = Screen.width + "x" + Screen.height;
        r.setup.vSyncCount = QualitySettings.vSyncCount; r.setup.targetFrameRate = Application.targetFrameRate;
        r.setup.physicsStepsPerSecond = Mathf.RoundToInt(1f / Time.fixedDeltaTime);
        r.setup.physicsStepsPerFrame = (float)Round((avg / 1000.0) / Time.fixedDeltaTime);
        // Unity's numbers
        foreach (var (rec, name, unit) in recs)
        {
            if (statSums.TryGetValue(name, out var s)) r.unity.Add(new Stat { name = name, unit = unit, avgPerFrame = Round(s.sum / n), maxPerFrame = Round(s.max) });
            rec.Dispose();
        }
        recs.Clear();
        // times first, biggest first; then the counts and memory
        int Rank(string u) => u == "ms" ? 0 : u == "count" ? 1 : 2;
        r.unity.Sort((a, b) => Rank(a.unit) != Rank(b.unit) ? Rank(a.unit).CompareTo(Rank(b.unit)) : b.avgPerFrame.CompareTo(a.avgPerFrame));
        // our code
        var perRoot = new Dictionary<string, double>();
        foreach (var e in PerfLog.Entries.Values)
        {
            var sc = new Script { obj = e.obj, root = e.root, script = e.script, method = e.method, msPerFrame = Round(e.ms / n), callsPerFrame = Round((double)e.calls / n), shareOfFramePercent = Round(100.0 * e.ms / Math.Max(0.001, total)), worstCallMs = Round(e.worst), garbageKbPerFrame = Round(e.kb / n), worstCallGarbageKb = Round(e.worstKb) };
            if (e.script == "section") r.sections.Add(sc);
            else { r.scripts.Add(sc); perRoot.TryGetValue(e.root, out double v); perRoot[e.root] = v + e.ms / n; }
        }
        r.scripts.Sort((a, b) => b.msPerFrame.CompareTo(a.msPerFrame));
        r.sections.Sort((a, b) => b.msPerFrame.CompareTo(a.msPerFrame));
        PerfLog.Entries.Clear();
        // what's in the scene
        int awakeAll = 0;
        foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
        {
            var o = new Obj { name = go.name };
            perRoot.TryGetValue(go.name, out double ms); o.scriptMsPerFrame = Round(ms);
            foreach (var rend in go.GetComponentsInChildren<Renderer>()) { o.renderers++; if (rend.isVisible) o.visibleRenderers++; }
            foreach (var rb in go.GetComponentsInChildren<Rigidbody2D>()) { o.rigidbodies++; if (rb.IsAwake()) { o.awakeRigidbodies++; awakeAll++; } }
            o.colliders = go.GetComponentsInChildren<Collider2D>().Length;
            o.children = go.GetComponentsInChildren<Transform>().Length - 1;
            r.objects.Add(o);
        }
        r.objects.Sort((a, b) => (b.scriptMsPerFrame * 1000 + b.renderers).CompareTo(a.scriptMsPerFrame * 1000 + a.renderers));
        Notes(r, awakeAll, avg);

        string json = JsonUtility.ToJson(r, true);
        string dir = string.IsNullOrEmpty(folder) ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) : folder;
        string file = "OverwhelmedPerf_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".json", path;
        try
        {
            if (string.IsNullOrEmpty(dir)) dir = Application.persistentDataPath;
            Directory.CreateDirectory(dir);
            path = Path.Combine(dir, file);
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            path = Path.Combine(Application.persistentDataPath, file);
            File.WriteAllText(path, json);
            Debug.LogWarning("Couldn't save to " + dir + " (" + ex.Message + "), saved here instead.");
        }
        LastPath = path;
        Debug.Log("Performance report saved: " + path);
        message = "Performance report saved:\n" + path; messageUntil = Time.unscaledTime + 8f;
    }

    void Notes(Report r, int awake, double avg)
    {
        double Get(string name) { foreach (var s in r.unity) if (s.name == name) return s.avgPerFrame; return -1; }
        double phys = Math.Max(Get("Physics2D.Simulate"), Get("Physics2D.Step")), scripts = 0; foreach (var s in r.scripts) scripts += s.msPerFrame;
        r.notes.Add($"Average {r.frameStats.avgFps:0} fps ({avg:0.0} ms a frame). Our timed scripts take {scripts:0.00} ms of that.");
        bool zero = true; foreach (var s in r.unity) if (s.avgPerFrame != 0) zero = false;
        if (r.unity.Count == 0 || zero) r.notes.Add("Unity's own numbers came out empty: they need the editor or a Development Build.");
        if (r.setup.inEditor) r.notes.Add("Recorded in the editor: the editor itself costs frame time (the Scene view and Inspector redrawing). A build runs faster.");
        double ed = Get("EditorLoop");
        if (ed > 2) r.notes.Add($"The editor itself took {ed:0.0} ms a frame (EditorLoop). Close the Scene tab while testing, or make a build.");
        if (r.frameStats.gpuMs > 0f) r.notes.Add($"Processor {Mathf.Max(r.frameStats.cpuMainThreadMs, r.frameStats.cpuRenderThreadMs):0.0} ms, graphics card {r.frameStats.gpuMs:0.0} ms a frame: held back by the {r.frameStats.limitedBy}.");
        if (phys > avg * 0.3) r.notes.Add($"2D physics is heavy ({phys:0.0} ms a frame). {awake} physics bodies are awake: gibs, loose chunks and severed limbs all count until they settle.");
        if (r.scripts.Count > 0 && r.scripts[0].shareOfFramePercent > 15) r.notes.Add($"The heaviest script is {r.scripts[0].script}.{r.scripts[0].method} on {r.scripts[0].obj} at {r.scripts[0].msPerFrame:0.00} ms a frame.");
        // one slow call (a spike) shows up separately from the everyday cost
        Script spike = null;
        foreach (var s in r.scripts) if (spike == null || s.worstCallMs > spike.worstCallMs) spike = s;
        foreach (var s in r.sections) if (spike == null || s.worstCallMs > spike.worstCallMs) spike = s;
        if (spike != null && spike.worstCallMs > 30) r.notes.Add($"Biggest single spike: {spike.script}.{spike.method} took {spike.worstCallMs:0} ms once.");
        double dc = Get("Draw Calls Count");
        if (dc > 1500) r.notes.Add($"{dc:0} draw calls a frame is a lot: many separate sprites (gibs, drops, debris).");
        double gc = Get("GC Allocated In Frame");
        if (gc > 50000) r.notes.Add($"{gc / 1024:0} KB of garbage made each frame: the garbage collector will cause hitches.");
        if (r.frameStats.worstMs > avg * 4) r.notes.Add($"The worst frame took {r.frameStats.worstMs:0} ms: spikes like that are usually the world being rebuilt after a blast, a chunk streaming in, or the garbage collector.");
    }

    static double Round(double v) => Math.Round(v, 3);

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        string s = recording ? $"Recording performance... {Mathf.Max(0f, seconds - (Time.unscaledTime - t0)):0.0} s" : Time.unscaledTime < messageUntil ? message : null;
        if (s == null || GlowBench.Running) return;   // (the bench shows its own line)
        GUI.depth = -10;
        if (style == null) { style = new GUIStyle(GUI.skin.label) { fontSize = 15 }; style.normal.textColor = Color.white; }
        var size = style.CalcSize(new GUIContent(s));
        var rect = new Rect(Screen.width / 2f - size.x / 2f - 8, 40, size.x + 16, size.y + 8);
        GUI.color = new Color(0, 0, 0, 0.6f); GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white; GUI.Label(new Rect(rect.x + 8, rect.y + 4, size.x, size.y), s, style);
    }

    void OnDestroy() { PerfLog.Recording = false; foreach (var r in recs) r.rec.Dispose(); }
}
