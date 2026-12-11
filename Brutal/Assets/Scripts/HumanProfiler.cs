// Performance report: press F9 and for 5 seconds it records where every frame's time goes, then writes a JSON file to
// your Desktop (StickmanPerf_<date>_<time>.json) and says where it saved it on screen.
//
// What's in the report, most expensive first:
//  - frames: average fps, average and worst frame times, the slowest 1% of frames
//  - unity: Unity's own measurements (scripts, physics, rendering, draw calls, triangles, garbage made each frame...)
//  - scripts: every piece of our code, per object: which object, which script, which method, how many milliseconds a
//    frame it takes on average, how many times a frame it runs, and its share of the frame
//  - sections: named heavy jobs inside the code (rebuilding a wounded body part's surface, the F3 layers...)
//  - objects: everything in the scene, grouped by its top object: its script time, triangles, renderers, shadow
//    casters, physics bodies (and how many are awake) and colliders, plus its heaviest children
//  - notes: plain hints on what looks expensive
// It costs nothing when it isn't recording. Works in the editor and in development builds (Unity's own numbers need one
// of those; in a normal build those come out as 0, everything else still works).
// HumanSandbox adds it. Set the length, key and folder on the component.
using System;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.InputSystem;

// the timers in our scripts: `using var perf = PerfLog.Time(this, "FixedUpdate");` at the top of a method
public static class PerfLog
{
    public static bool Recording;
    static readonly double TickMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;

    public class Entry { public string obj, root, script, method; public double ms, worst; public long calls; }
    public static readonly Dictionary<(UnityEngine.Object, string), Entry> Entries = new Dictionary<(UnityEngine.Object, string), Entry>();

    public struct Scope : IDisposable
    {
        readonly UnityEngine.Object owner; readonly string what; readonly long start; readonly bool on;
        public Scope(UnityEngine.Object owner, string what) { this.owner = owner; this.what = what; on = Recording; start = on ? System.Diagnostics.Stopwatch.GetTimestamp() : 0; }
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
        }
    }

    public static Scope Time(UnityEngine.Object owner, string method) => new Scope(owner, method);
    public static Scope Section(string name) => new Scope(null, name);
}

public class HumanProfiler : MonoBehaviour
{
    public float seconds = 5f;
    [Tooltip("Folder to save in. Empty = your Desktop")] public string folder = "";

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
    [Serializable] public class Setup { public bool inEditor; public string renderPipeline, resolution; public int vSyncCount, targetFrameRate, physicsStepsPerSecond, lights; public float physicsStepsPerFrame; }
    [Serializable] public class Stat { public string name, unit; public double avgPerFrame, maxPerFrame; }
    [Serializable] public class Script { public string obj, root, script, method; public double msPerFrame, callsPerFrame, shareOfFramePercent, worstCallMs; }
    [Serializable] public class Obj
    {
        public string name; public double scriptMsPerFrame; public int triangles, renderers, visibleRenderers, shadowCasters, rigidbodies, awakeRigidbodies, colliders, children;
        public List<Child> heaviestChildren = new List<Child>();
    }
    [Serializable] public class Child { public string name; public int triangles; public bool castsShadows, awake; }

    bool recording; float t0; readonly List<float> frameMs = new List<float>();
    double cpuSum, rtSum, gpuSum; int timingN;
    readonly FrameTiming[] timing = new FrameTiming[1];
    readonly List<(ProfilerRecorder rec, string name, string unit)> recs = new List<(ProfilerRecorder, string, string)>();
    readonly Dictionary<string, (double sum, double max)> statSums = new Dictionary<string, (double, double)>();
    string message; float messageUntil;

    // Unity's own numbers worth having, when it has them
    static readonly string[] Wanted = {
        "Main Thread", "Render Thread", "PlayerLoop", "BehaviourUpdate", "FixedBehaviourUpdate", "LateBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate",
        "Physics.Simulate", "Physics.Processing", "Physics.ProcessReports", "Physics.Contacts", "Physics.UpdateBodies", "Physics.Interpolation",
        "Camera.Render", "Render.OpaqueGeometry", "Shadows.RenderShadowMap", "RenderLoop.Draw", "Gfx.WaitForPresentOnGfxThread", "Gfx.WaitForGfxCommandsFromMainThread",
        "Mesh.UploadMeshData", "Mesh.RecalculateBounds", "GUI.Repaint", "GC.Collect",
        "Draw Calls Count", "Batches Count", "SetPass Calls Count", "Triangles Count", "Vertices Count", "Shadow Casters Count",
        "GC Allocated In Frame", "GC Allocation In Frame Count", "System Used Memory", "Total Used Memory", "GC Used Memory",
        // where the rest of the main thread goes: the editor itself, drawing (culling, shadows, the SRP Batcher), waiting
        // for the frame limit, objects being made and removed (any that this version of Unity doesn't have are skipped)
        "EditorLoop", "PostLateUpdate.FinishFrameRendering", "RenderPipelineManager.DoRenderLoop_Internal()", "Inl_UniversalRenderPipeline.RenderSingleCameraInternal",
        "CullScriptable", "CullResults.CreateSharedRendererScene", "SceneCulling", "ShadowCulling", "CullShadowCasters", "RenderLoop.DrawSRPBatcher", "SRPBatcher.Flush",
        "Gfx.PresentFrame", "Gfx.WaitForRenderThread", "WaitForTargetFPS", "Update.ScriptRunBehaviourUpdate", "FixedUpdate.ScriptRunBehaviourFixedUpdate",
        "Physics.FetchResults", "Physics.Simulate", "Physics.SyncColliderTransform", "Physics.SyncRigidbodyTransform",
        "Instantiate", "Destroy", "GameObject.Activate", "GameObject.Deactivate", "AddComponent", "Mesh.CreateVertexBuffer", "Physics.BakeCollisionMeshes",
        "Mesh.Bake Scaled Mesh PhysX CollisionData", "Texture.AwakeFromLoad", "Texture3D.Apply", "Shader.CreateGPUProgram" };

    void Update()
    {
        var k = Keyboard.current;
        if (k != null && k.f9Key.wasPressedThisFrame && !recording) Begin();
        if (!recording) return;
        frameMs.Add(Time.unscaledDeltaTime * 1000f);
        // how long the CPU and the graphics card each spent on a frame (says which one is holding the fps back)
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

    void Begin()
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
        // skip the frame we started on
        frameMs.Clear();
    }

    void Finish()
    {
        recording = false; PerfLog.Recording = false;
        int n = Mathf.Max(1, frameMs.Count);
        var r = new Report
        {
            game = "Stickman3D", build = HumanSandbox.Build, date = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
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
        r.setup.lights = FindObjectsByType<Light>(FindObjectsSortMode.None).Length;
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
            var sc = new Script { obj = e.obj, root = e.root, script = e.script, method = e.method, msPerFrame = Round(e.ms / n), callsPerFrame = Round((double)e.calls / n), shareOfFramePercent = Round(100.0 * e.ms / Math.Max(0.001, total)), worstCallMs = Round(e.worst) };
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
            var kids = new List<Child>();
            foreach (var mr in go.GetComponentsInChildren<Renderer>())
            {
                o.renderers++;
                if (mr.isVisible) o.visibleRenderers++;
                bool shadows = mr.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off;
                if (shadows) o.shadowCasters++;
                int tris = 0;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) for (int sm = 0; sm < mf.sharedMesh.subMeshCount; sm++) tris += (int)(mf.sharedMesh.GetIndexCount(sm) / 3);
                o.triangles += tris;
                var rb0 = mr.GetComponentInParent<Rigidbody>();
                kids.Add(new Child { name = mr.gameObject.name, triangles = tris, castsShadows = shadows, awake = rb0 != null && !rb0.IsSleeping() });
            }
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>()) { o.rigidbodies++; if (!rb.IsSleeping()) { o.awakeRigidbodies++; awakeAll++; } }
            o.colliders = go.GetComponentsInChildren<Collider>().Length;
            o.children = go.GetComponentsInChildren<Transform>().Length - 1;
            kids.Sort((a, b) => b.triangles.CompareTo(a.triangles));
            for (int i = 0; i < Mathf.Min(8, kids.Count); i++) o.heaviestChildren.Add(kids[i]);
            r.objects.Add(o);
        }
        r.objects.Sort((a, b) => (b.scriptMsPerFrame * 20000 + b.triangles).CompareTo(a.scriptMsPerFrame * 20000 + a.triangles));
        Notes(r, awakeAll, avg);

        string json = JsonUtility.ToJson(r, true);
        string dir = string.IsNullOrEmpty(folder) ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) : folder;
        string path;
        try
        {
            if (string.IsNullOrEmpty(dir)) dir = Application.persistentDataPath;
            Directory.CreateDirectory(dir);
            path = Path.Combine(dir, "StickmanPerf_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".json");
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            path = Path.Combine(Application.persistentDataPath, "StickmanPerf_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".json");
            File.WriteAllText(path, json);
            Debug.LogWarning("Couldn't save to " + dir + " (" + ex.Message + "), saved here instead.");
        }
        Debug.Log("Performance report saved: " + path);
        message = "Performance report saved:\n" + path; messageUntil = Time.unscaledTime + 8f;
    }

    void Notes(Report r, int awake, double avg)
    {
        double Get(string name) { foreach (var s in r.unity) if (s.name == name) return s.avgPerFrame; return -1; }
        double phys = Get("Physics.Simulate"), scripts = 0; foreach (var s in r.scripts) scripts += s.msPerFrame;
        r.notes.Add($"Average {r.frameStats.avgFps:0} fps ({avg:0.0} ms a frame). Our scripts take {scripts:0.00} ms of that.");
        bool zero = true; foreach (var s in r.unity) if (s.avgPerFrame != 0) zero = false;
        if (r.unity.Count == 0 || zero) r.notes.Add("Unity's own numbers came out empty: they need the editor or a Development Build.");
        if (r.setup.inEditor) r.notes.Add("Recorded in the editor: the editor itself costs frame time (the Scene view and Inspector redrawing). A build runs faster.");
        double ed = Get("EditorLoop");
        if (ed > 2) r.notes.Add($"The editor itself took {ed:0.0} ms a frame (EditorLoop: the Scene view, Hierarchy and Inspector). Close the Scene tab and collapse World in the Hierarchy while testing, or make a build.");
        if (r.frameStats.gpuMs > 0f) r.notes.Add($"Processor {Mathf.Max(r.frameStats.cpuMainThreadMs, r.frameStats.cpuRenderThreadMs):0.0} ms, graphics card {r.frameStats.gpuMs:0.0} ms a frame: held back by the {r.frameStats.limitedBy}.");
        if (phys > avg * 0.3) r.notes.Add($"Physics is heavy ({phys:0.0} ms a frame). {awake} physics bodies are awake: gore chunks and severed limbs all count until they settle.");
        if (r.scripts.Count > 0 && r.scripts[0].shareOfFramePercent > 15) r.notes.Add($"The heaviest script is {r.scripts[0].script}.{r.scripts[0].method} on {r.scripts[0].obj} at {r.scripts[0].msPerFrame:0.00} ms a frame.");
        // one slow call (a spike) shows up separately from the everyday cost
        Script spike = null;
        foreach (var s in r.scripts) if (spike == null || s.worstCallMs > spike.worstCallMs) spike = s;
        foreach (var s in r.sections) if (spike == null || s.worstCallMs > spike.worstCallMs) spike = s;
        if (spike != null && spike.worstCallMs > 30) r.notes.Add($"Biggest single spike: {spike.script}.{spike.method} took {spike.worstCallMs:0} ms once.");
        if (r.sections.Count > 0 && r.sections[0].msPerFrame > 1) r.notes.Add($"{r.sections[0].method} takes {r.sections[0].msPerFrame:0.00} ms a frame on average: that's wounded body parts being rebuilt.");
        double dc = Get("Draw Calls Count"), tris = Get("Triangles Count");
        if (dc > 1500) r.notes.Add($"{dc:0} draw calls a frame is a lot: many separate meshes (splinters, gore chunks, drops).");
        if (tris > 2e6) r.notes.Add($"{tris / 1e6:0.0} million triangles a frame: shadows draw everything again, so shadow casters count twice.");
        double gc = Get("GC Allocated In Frame");
        if (gc > 50000) r.notes.Add($"{gc / 1024:0} KB of garbage made each frame: the garbage collector will cause hitches.");
        if (r.frameStats.worstMs > avg * 4) r.notes.Add($"The worst frame took {r.frameStats.worstMs:0} ms: spikes like that are usually a big wound being rebuilt, a tree breaking or the garbage collector.");
    }

    static double Round(double v) => Math.Round(v, 3);

    void OnGUI()
    {
        GUI.depth = -10;
        string s = recording ? $"Recording performance... {Mathf.Max(0f, seconds - (Time.unscaledTime - t0)):0.0} s" : Time.unscaledTime < messageUntil ? message : null;
        if (s == null) return;
        var st = new GUIStyle(GUI.skin.label) { fontSize = 15 }; st.normal.textColor = Color.white;
        var size = st.CalcSize(new GUIContent(s));
        var rect = new Rect(Screen.width / 2f - size.x / 2f - 8, 40, size.x + 16, size.y + 8);
        GUI.color = new Color(0, 0, 0, 0.6f); GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white; GUI.Label(new Rect(rect.x + 8, rect.y + 4, size.x, size.y), s, st);
    }

    void OnDestroy() { PerfLog.Recording = false; foreach (var r in recs) r.rec.Dispose(); }
}
