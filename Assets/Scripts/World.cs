using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

// The world. Press Play and it builds itself around you: an endless strip of ground, ruined city and forest,
// made only where the camera can see (plus a little margin) and put away again once you've moved on.
// Everything is destructible pixel by pixel: World.Explode, World.Dig. Pieces left hanging fall as real
// physics chunks and settle back into the world. Every change is kept as a small edit, so a place you come
// back to (or another player's game) is rebuilt exactly as you left it.
//
// You don't need to add this: it creates itself when the scene starts. Add it to a GameObject yourself only to change settings.
[DefaultExecutionOrder(-45)]
public class World : MonoBehaviour
{
    [Header("World")]
    [Tooltip("The same seed always makes the same world. 0 = a new world every time you press Play (in multiplayer the host's seed is used)")]
    [SerializeField] private int seed = 0;
    [Tooltip("A test map: perfectly flat, endless, a grid on it like a sandbox editor, nothing else. Off = the city and the forest")]
    [SerializeField] private bool testMap = true;
    [Tooltip("Terrain pixels per metre. Higher = finer, more memory and time")]
    [SerializeField] private float pixelsPerMetre = 48f;
    [Tooltip("How tall the stickman is in real life: the world is sized to him")]
    [SerializeField] private float playerHeightMetres = 1.75f;
    [Tooltip("World units per metre. 0 = measure the stickman (head to feet)")]
    [SerializeField] private float unitsPerMetre = 0f;

    [Header("Streaming")]
    [Tooltip("Chunks made ahead beyond the edge of the screen (on other cores, before you get there)")]
    [SerializeField, Range(0, 6)] private int margin = 3;
    [Tooltip("Chunks kept beyond that before they're put away")]
    [SerializeField, Range(1, 8)] private int keepMargin = 4;
    [Tooltip("Most chunks being made at once on other cores")]
    [SerializeField, Range(1, 16)] private int maxJobs = 6;
    [Tooltip("Most chunk colliders rebuilt per frame")]
    [SerializeField, Range(1, 64)] private int collidersPerFrame = 12;

    [Header("Look")]
    [SerializeField] private int foreOrder = -10;
    [SerializeField] private int backOrder = -20;
    [Tooltip("Left empty: copied from the stickman's sprites, so the world is lit the same way")]
    [SerializeField] private Material material;

    [Header("Destruction")]
    [Tooltip("A piece cut loose bigger than this (pixels) is treated as still attached")]
    [SerializeField] private int maxLoosePixels = 40000;
    [Tooltip("Most falling pieces at once; the oldest crumble past this")]
    [SerializeField] private int maxLoose = 24;
    [Tooltip("How hard something has to hit the ground to dent it (kinetic energy, joules-ish)")]
    [SerializeField] private float impactEnergy = 900f;

    [Header("Start")]
    [Tooltip("Switch off old hand-placed floors and walls in the scene (anything solid that isn't part of a stickman)")]
    [SerializeField] private bool hideOldScenery = false;

    public static World Instance { get; private set; }

    public WorldGen.Settings Settings { get; private set; }
    public float UnitsPerMetre { get; private set; } = 1f;
    public float PPU { get; private set; } = 48f;                // pixels per world unit
    public float PixelSize => 1f / PPU;
    public int Seed => Settings != null ? Settings.seed : 0;
    public bool Ready { get; private set; }
    public static bool Networked => WorldSync.Active;

    private int C => Settings.chunk;

    // ================= Chunks =================
    public sealed class Chunk
    {
        public Vector2Int key;
        public WorldGen.ChunkData d;
        public GameObject go;
        public SpriteRenderer fore, back;
        public Texture2D ft, bt;
        public readonly List<BoxCollider2D> boxes = new List<BoxCollider2D>();
        public CompositeCollider2D comp;
        public bool texDirty, colDirty;
        public bool colOn;                                        // has its colliders right now (collision bubbles)
        public int wantStep = -1000;                              // the physics step a bubble or a ray last wanted them
        public int editsApplied;                                  // edits replayed so far (by index)
    }

    private readonly Dictionary<Vector2Int, Chunk> chunks = new Dictionary<Vector2Int, Chunk>();
    private readonly HashSet<Vector2Int> pending = new HashSet<Vector2Int>();
    private readonly ConcurrentQueue<(WorldGen.ChunkData d, int edits, int generation)> done = new ConcurrentQueue<(WorldGen.ChunkData, int, int)>();
    private readonly Stack<Chunk> pool = new Stack<Chunk>();
    private readonly List<Vector2Int> wanted = new List<Vector2Int>();
    // (kept and reused: streaming runs twice a frame, and anything new here was garbage every frame)
    private readonly List<Vector2Int> goneKeys = new List<Vector2Int>();
    private readonly List<WorldGen.Plot> groundPlots = new List<WorldGen.Plot>();
    private static readonly List<Edit> NoEdits = new List<Edit>();   // (never changed: most chunks have no edits)
    private static readonly Vector2Int[] Sides4 = { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down };
    private Vector2 sortCentre;
    private System.Comparison<Vector2Int> nearestFirst;
    private bool[] cellSolid, cellUsed;
    private int jobs, generation;
    private int sortingLayer;
    private Transform root;

    // ================= Edits =================
    public enum EditType : byte { Carve, Clear, Put }

    // One change to the world: a hole (carve), pixels taken away (clear), pixels put down (put)
    public sealed class Edit
    {
        public EditType type;
        public int cx, cy, r, seed;                             // carve: centre and radius in world pixels
        public float power;
        public int[] spans;                                      // clear/put: rows of pixels, as (y, x0, x1) triples
        public byte[] mats;                                      // put: the material of each span
        public RectInt bounds;
        public int index;
    }

    private readonly List<Edit> edits = new List<Edit>();
    private readonly Dictionary<Vector2Int, List<int>> editsByChunk = new Dictionary<Vector2Int, List<int>>();
    public IReadOnlyList<Edit> Edits => edits;
    public event System.Action<Edit> EditMade;                   // a local change (WorldSync sends it on)

    // ================= Start =================
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (FindFirstObjectByType<World>() == null) new GameObject("World").AddComponent<World>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
        root = transform;
    }

    private void OnDestroy() { if (Instance == this) Instance = null; }

    private System.Collections.IEnumerator Start()
    {
        if (hideOldScenery) HideOldScenery();
        // The world is sized to the stickman: wait for one (in multiplayer he only appears once you've joined)
        float upm = unitsPerMetre;
        float waited = 0f;
        while (upm <= 0f)
        {
            float tall = MeasureStickman();
            if (tall > 0.01f) upm = tall / Mathf.Max(0.5f, playerHeightMetres);
            else if (waited > 0.25f) { upm = 0.35f; Debug.Log("[World] No stickman in the scene yet: using the usual scale (0.35 units per metre)", this); }
            else { waited += Time.unscaledDeltaTime; yield return null; }
        }
        UnitsPerMetre = upm;
        PPU = pixelsPerMetre / upm;
        PickLayer();
        Begin(seed != 0 ? seed : Random.Range(1, int.MaxValue));
        WorldCoordinates.SetSurface(0f);
        WorldSync.Attach(this);
        if (GetComponent<WorldViewKeeper>() == null) gameObject.AddComponent<WorldViewKeeper>();
        Debug.Log($"[World] Seed {Settings.seed}. {upm:0.000} units per metre, {PPU:0.#} pixels per unit", this);
    }

    // Starts the world over with this seed (and these edits, from the host in multiplayer)
    public void Begin(int newSeed, List<Edit> replay = null)
    {
        foreach (var kv in chunks) Recycle(kv.Value);
        chunks.Clear();
        pending.Clear();
        generation++;
        edits.Clear();
        editsByChunk.Clear();
        LooseChunk.ClearAll();
        Settings = new WorldGen.Settings { seed = newSeed, ppm = pixelsPerMetre, chunk = 64, testMap = testMap };
        if (replay != null) foreach (Edit e in replay) AddEdit(e);
        if (material == null) material = TemplateMaterial(out sortingLayer);
        // Build what's on screen right now and where you'll start, all at once, so you never start in the void
        StreamNow(true, null);
        Vector2 spawn = SpawnFor(0);
        StreamNow(true, spawn);
        // (with collision bubbles, colliders come on the first physics step, round whatever is there)
        if (!CollisionBubbles.On) foreach (var kv in chunks) { BuildColliders(kv.Value); kv.Value.colDirty = false; }
        Ready = true;
        LootSpots.Reset();
    }

    // Where a player starts: on the street near the middle of the world, side by side
    public Vector2 SpawnFor(int player)
    {
        if (Settings == null) return Vector2.zero;
        Vector2 s = WorldGen.SpawnPoint(Settings);
        float x = s.x + player * 1.5f;
        float g = WorldGen.Ground(Settings, x, WorldGen.PlotsIn(Settings, x - 5f, x + 5f));
        return new Vector2(x, g + 1.2f) * UnitsPerMetre;
    }

    // The ground goes on a physics layer the stickman actually collides with (a code-made world starts on Default, and
    // if your Player layer is set not to touch Default in the Physics 2D settings, he falls straight through it)
    private void PickLayer()
    {
        StickmanController p = StickmanController.Player;
        if (p == null) foreach (StickmanController sc in FindObjectsByType<StickmanController>(FindObjectsSortMode.None)) { p = sc; break; }
        if (p == null) return;
        Rigidbody2D body = p.GetComponentInChildren<Rigidbody2D>();
        int pl = body != null ? body.gameObject.layer : p.gameObject.layer;
        int best = -1, bestScore = -1;
        for (int L = 0; L < 32; L++)
        {
            string n = LayerMask.LayerToName(L);
            if (string.IsNullOrEmpty(n) || Physics2D.GetIgnoreLayerCollision(pl, L)) continue;
            string low = n.ToLower();
            int score = low.Contains("ground") || low.Contains("terrain") || low.Contains("world") ? 3 : L == 0 ? 2 : L == pl ? 0 : 1;
            if (score > bestScore) { bestScore = score; best = L; }
        }
        if (best < 0) { Debug.LogError($"[World] Your stickman's layer \"{LayerMask.LayerToName(pl)}\" collides with nothing (Edit > Project Settings > Physics 2D > Layer Collision Matrix): he'll fall through the ground", this); return; }
        gameObject.layer = best;
        Debug.Log($"[World] Ground is on the \"{LayerMask.LayerToName(best)}\" layer (your stickman is on \"{LayerMask.LayerToName(pl)}\")", this);
    }

    private void HideOldScenery()
    {
        foreach (Collider2D c in FindObjectsByType<Collider2D>(FindObjectsSortMode.None))
        {
            if (c == null || c.isTrigger) continue;
            if (c.attachedRigidbody != null && c.attachedRigidbody.bodyType != RigidbodyType2D.Static) continue;
            if (c.GetComponentInParent<StickmanController>() != null || c.transform.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<Camera>() != null) continue;
            c.gameObject.SetActive(false);
        }
    }

    private static float MeasureStickman()
    {
        foreach (StickmanController sc in FindObjectsByType<StickmanController>(FindObjectsSortMode.None))
        {
            float top = float.MinValue, bottom = float.MaxValue;
            foreach (SpriteRenderer sr in sc.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr.sprite == null) continue;
                if (sr.name.StartsWith("Head")) top = Mathf.Max(top, sr.bounds.max.y);
                if (sr.name.StartsWith("Foot")) bottom = Mathf.Min(bottom, sr.bounds.min.y);
            }
            if (top > bottom) return top - bottom;
        }
        return 0f;
    }

    private static Material TemplateMaterial(out int layer)
    {
        layer = 0;
        foreach (StickmanController sc in FindObjectsByType<StickmanController>(FindObjectsSortMode.None))
        {
            SpriteRenderer sr = sc.GetComponentInChildren<SpriteRenderer>();
            if (sr != null) { layer = sr.sortingLayerID; return sr.sharedMaterial; }
        }
        var tmp = new GameObject("tmp").AddComponent<SpriteRenderer>();
        Material m = tmp.sharedMaterial;
        Destroy(tmp.gameObject);
        return m;
    }

    // ================= Streaming =================
    private void LateUpdate()
    {
        using var perf = PerfLog.Time(this, "LateUpdate");
        if (Settings == null) return;
        using (PerfLog.Section("World: streaming")) StreamNow(false, null);
        // finished chunks from the other cores
        int take = 16;
        while (take-- > 0 && done.TryDequeue(out var job))
        using (PerfLog.Section("World: installing a chunk"))
        {
            jobs--;
            pending.Remove(job.d.key);
            if (job.generation != generation || chunks.ContainsKey(job.d.key)) { WorldGen.GiveChunk(job.d); continue; }
            Install(job.d, job.edits);
        }
        // colliders for chunks that changed (and their neighbours' shared edges)
        int built = 0;
        foreach (var kv in chunks)
        {
            Chunk c = kv.Value;
            // (with collision bubbles, only chunks that have colliders are kept up to date; the rest get theirs when
            // a bubble wants them)
            if (c.colOn ? !c.colDirty : CollisionBubbles.On) continue;
            if (built >= collidersPerFrame && !NearBody(kv.Key)) continue;   // (the ground under anyone is always solid at once)
            c.colDirty = false;
            using (PerfLog.Section("World: chunk colliders")) BuildColliders(c);
            built++;
        }
        foreach (var kv in chunks)
        {
            Chunk c = kv.Value;
            if (!c.texDirty) continue;
            c.texDirty = false;
            using var up = PerfLog.Section("World: chunk texture upload");
            c.ft.SetPixels32(c.d.fore);
            c.ft.Apply(false);
            c.bt.SetPixels32(c.d.back);
            c.bt.Apply(false);
        }
    }

    // A chunk someone (or something loose) is on or next to
    private bool NearBody(Vector2Int k)
    {
        float cu = C / PPU;
        foreach (StickmanController sc in StickmanController.All)
        {
            if (sc == null) continue;
            Vector2 p = sc.Position;
            if (Mathf.Abs(Mathf.FloorToInt(p.x / cu) - k.x) <= 2 && Mathf.Abs(Mathf.FloorToInt(p.y / cu) - k.y) <= 2) return true;
        }
        return false;
    }

    // What the camera sees right now (world units): its centre and half its width and height. Works for a perspective
    // camera too (what it sees at the depth of the world)
    private bool View(out Vector2 centre, out float hw, out float hh)
    {
        Camera cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
        if (cam != null)
        {
            centre = cam.transform.position;
            if (cam.orthographic) hh = cam.orthographicSize;
            else hh = Mathf.Abs(cam.transform.position.z) * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            hw = hh * cam.aspect;
            return true;
        }
        StickmanController p = StickmanController.Player;
        centre = p != null ? p.SmoothPosition : (Vector2)SpawnFor(0);
        hh = 12f * UnitsPerMetre; hw = hh * 1.8f;
        return false;
    }

    // The chunks in view (and ahead of it) are made; ones far away are put away.
    // Everything the camera can see is made right now, this frame, before it's drawn: you never see the world missing.
    // The ring just outside the view is made ahead of time on the other cores, so usually that's already done
    private void StreamNow(bool immediate, Vector2? around)
    {
        View(out Vector2 centre, out float hw, out float hh);
        if (around.HasValue) centre = around.Value;
        float cu = C / PPU;                                       // a chunk's size in world units
        // the view itself (and one chunk round it, for safety)
        int v0 = Mathf.FloorToInt((centre.x - hw) / cu) - 1, v1 = Mathf.FloorToInt((centre.x + hw) / cu) + 1;
        int w0 = Mathf.FloorToInt((centre.y - hh) / cu) - 1, w1 = Mathf.FloorToInt((centre.y + hh) / cu) + 1;
        // and ahead of it
        int x0 = v0 - margin, x1 = v1 + margin, y0 = w0 - margin, y1 = w1 + margin;

        // put away what's far off
        var gone = goneKeys; gone.Clear();
        foreach (var kv in chunks)
        {
            Vector2Int k = kv.Key;
            if (k.x < x0 - keepMargin || k.x > x1 + keepMargin || k.y < y0 - keepMargin || k.y > y1 + keepMargin) gone.Add(k);
        }
        if (around.HasValue) gone.Clear();
        foreach (Vector2Int k in gone) { Recycle(chunks[k]); chunks.Remove(k); }
        if (gone.Count > 0) LootSpots.Prune(this);

        // in view and missing: made now (even if it's being made on another core: that one is thrown away)
        wanted.Clear();
        for (int y = w0; y <= w1; y++)
            for (int x = v0; x <= v1; x++)
            {
                var k = new Vector2Int(x, y);
                if (!chunks.ContainsKey(k)) wanted.Add(k);
            }
        if (immediate)
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var k = new Vector2Int(x, y);
                    if (!chunks.ContainsKey(k) && !wanted.Contains(k)) wanted.Add(k);
                }
        if (wanted.Count > 0)
        {
            var list = new List<Vector2Int>(wanted);
            var made = new WorldGen.ChunkData[list.Count];
            var marks = new int[list.Count];
            WorldGen.Settings s = Settings;
            List<Edit>[] replay = new List<Edit>[list.Count];
            for (int i = 0; i < list.Count; i++) { marks[i] = edits.Count; replay[i] = EditsFor(list[i]); }
            Parallel.For(0, list.Count, i =>
            {
                var d = WorldGen.TakeChunk(list[i], s.chunk);
                WorldGen.Generate(s, d);
                foreach (Edit e in replay[i]) ApplyEdit(s, d, e, null);
                made[i] = d;
            });
            for (int i = 0; i < made.Length; i++) { pending.Remove(list[i]); Install(made[i], marks[i]); }
        }
        if (immediate) return;

        // ahead of the view: on the other cores, nearest first
        wanted.Clear();
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var k = new Vector2Int(x, y);
                if (!chunks.ContainsKey(k) && !pending.Contains(k)) wanted.Add(k);
            }
        if (wanted.Count == 0) return;
        Vector2 cc = centre / cu;
        sortCentre = cc;
        nearestFirst ??= (a, b) => ((Vector2)a - sortCentre).sqrMagnitude.CompareTo(((Vector2)b - sortCentre).sqrMagnitude);
        wanted.Sort(nearestFirst);
        foreach (Vector2Int k in wanted)
        {
            if (jobs >= maxJobs) break;
            jobs++;
            pending.Add(k);
            WorldGen.Settings s = Settings;
            List<Edit> replay = EditsFor(k);
            int mark = edits.Count, gen = generation;
            Task.Run(() =>
            {
                var d = WorldGen.TakeChunk(k, s.chunk);
                try
                {
                    WorldGen.Generate(s, d);
                    foreach (Edit e in replay) ApplyEdit(s, d, e, null);
                }
                catch (System.Exception ex) { Debug.LogException(ex); }
                done.Enqueue((d, mark, gen));
            });
        }
    }

    // Run again at the very end of the frame, after the camera has moved, so what it sees this frame is there
    public void KeepViewFilled() { if (Settings != null) StreamNow(false, null); }

    private List<Edit> EditsFor(Vector2Int k)
    {
        if (!editsByChunk.TryGetValue(k, out List<int> ids) || ids.Count == 0) return NoEdits;
        var list = new List<Edit>(ids.Count);
        foreach (int id in ids) list.Add(edits[id]);
        return list;
    }

    private void Install(WorldGen.ChunkData d, int editsSeen)
    {
        // changes made while it was being built
        if (editsByChunk.TryGetValue(d.key, out List<int> ids))
            foreach (int id in ids) if (id >= editsSeen) ApplyEdit(Settings, d, edits[id], null);
        Chunk c = pool.Count > 0 ? pool.Pop() : NewChunk();
        c.key = d.key;
        c.d = d;
        c.go.name = $"Chunk {d.key.x},{d.key.y}";
        c.go.transform.position = new Vector3(d.key.x * C / PPU, d.key.y * C / PPU, 0f);
        c.go.SetActive(true);
        c.ft.SetPixels32(d.fore); c.ft.Apply(false);
        c.bt.SetPixels32(d.back); c.bt.Apply(false);
        if (c.fore.sprite == null || !Mathf.Approximately(c.fore.sprite.pixelsPerUnit, PPU))
        {
            c.fore.sprite = Sprite.Create(c.ft, new Rect(0, 0, C, C), Vector2.zero, PPU, 0, SpriteMeshType.FullRect);
            c.back.sprite = Sprite.Create(c.bt, new Rect(0, 0, C, C), Vector2.zero, PPU, 0, SpriteMeshType.FullRect);
        }
        chunks[d.key] = c;
        c.colDirty = true;
        foreach (Vector2Int n in Sides4)
            if (chunks.TryGetValue(d.key + n, out Chunk nb)) nb.colDirty = true;
        LootSpots.ChunkLoaded(this, d.key);
    }

    private Chunk NewChunk()
    {
        var c = new Chunk { go = new GameObject("Chunk") };
        c.go.transform.SetParent(root, false);
        c.go.layer = gameObject.layer;
        var body = c.go.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Static;
        c.comp = c.go.AddComponent<CompositeCollider2D>();
        c.comp.geometryType = CompositeCollider2D.GeometryType.Polygons;
        c.comp.generationType = CompositeCollider2D.GenerationType.Manual;
        c.go.AddComponent<WorldImpacts>();
        c.ft = new Texture2D(C, C, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "terrain" };
        c.bt = new Texture2D(C, C, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "terrain back" };
        c.fore = c.go.AddComponent<SpriteRenderer>();
        var b = new GameObject("Back");
        b.transform.SetParent(c.go.transform, false);
        c.back = b.AddComponent<SpriteRenderer>();
        foreach (SpriteRenderer sr in new[] { c.fore, c.back })
        {
            if (material != null) sr.sharedMaterial = material;
            sr.sortingLayerID = sortingLayer;
        }
        c.fore.sortingOrder = foreOrder;
        c.back.sortingOrder = backOrder;
        return c;
    }

    private void Recycle(Chunk c)
    {
        c.go.SetActive(false);
        foreach (BoxCollider2D b in c.boxes) b.enabled = false;
        c.comp.enabled = false; c.colOn = false;
        WorldGen.GiveChunk(c.d);   // (its arrays, for the next chunk made)
        c.d = null;
        pool.Push(c);
    }

    // ================= Looking things up =================
    public Vector2Int ToPx(Vector2 world) => new Vector2Int(Mathf.FloorToInt(world.x * PPU), Mathf.FloorToInt(world.y * PPU));
    public Vector2 ToWorld(int gx, int gy) => new Vector2((gx + 0.5f) / PPU, (gy + 0.5f) / PPU);
    private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

    private bool Get(int gx, int gy, out Chunk c, out int i)
    {
        i = 0;
        if (Settings == null || !chunks.TryGetValue(new Vector2Int(FloorDiv(gx, C), FloorDiv(gy, C)), out c)) { c = null; return false; }
        i = (gy - c.key.y * C) * C + gx - c.key.x * C;
        return true;
    }

    // Is this point inside solid ground or a wall? (read straight from the pixels: fast and exact)
    public static bool SolidAt(Vector2 world)
    {
        World w = Instance;
        if (w == null) return false;
        Vector2Int p = w.ToPx(world);
        return w.Get(p.x, p.y, out Chunk c, out int i) && c.d.mat[i] != 0;
    }

    // Is this part of the world made (on screen or near it)?
    public static bool Loaded(Vector2 world)
    {
        World w = Instance;
        if (w == null) return false;
        Vector2Int p = w.ToPx(world);
        return w.Get(p.x, p.y, out _, out _);
    }

    public static WorldGen.M MaterialAt(Vector2 world)
    {
        World w = Instance;
        if (w == null) return WorldGen.M.Empty;
        Vector2Int p = w.ToPx(world);
        return w.Get(p.x, p.y, out Chunk c, out int i) ? (WorldGen.M)c.d.mat[i] : WorldGen.M.Empty;
    }

    // The colour of the world here (front layer if solid, else the wall behind)
    public static Color32 ColorAt(Vector2 world)
    {
        World w = Instance;
        if (w == null) return default;
        Vector2Int p = w.ToPx(world);
        if (!w.Get(p.x, p.y, out Chunk c, out int i)) return default;
        return c.d.mat[i] != 0 ? c.d.fore[i] : c.d.back[i];
    }

    // Ground height at x as the world was made (world units, ignores holes)
    public float GroundAt(float x)
    {
        float xm = x / UnitsPerMetre;
        return WorldGen.Ground(Settings, xm, WorldGen.PlotsIn(Settings, xm - 5f, xm + 5f, groundPlots)) * UnitsPerMetre;
    }

    // ================= Changing the world =================
    // Blows a hole: everything in the radius that's weaker than the blast there is destroyed, the rest is scorched.
    // Pieces it cuts loose fall. Returns how many pixels went.
    public static int Carve(Vector2 centre, float radius, float power = 3f, bool effects = true)
    {
        World w = Instance;
        if (w == null || w.Settings == null || radius <= 0f) return 0;
        Vector2Int c = w.ToPx(centre);
        var e = new Edit { type = EditType.Carve, cx = c.x, cy = c.y, r = Mathf.Max(1, Mathf.RoundToInt(radius * w.PPU)), power = power, seed = Random.Range(0, 1 << 30) };
        e.bounds = new RectInt(e.cx - e.r - 2, e.cy - e.r - 2, e.r * 2 + 5, e.r * 2 + 5);
        var removed = effects ? new List<(Vector2, Color32)>() : null;
        int n = w.Make(e, removed);
        if (effects && removed.Count > 0) WorldFX.Debris(removed, centre, power);
        w.CheckLoose(e);
        return n;
    }

    // Quietly digs a hole (a shovel): no blast, a little dirt
    public static int Dig(Vector2 centre, float radius) => Carve(centre, radius, 1.4f, true);

    // An explosion: a crater, debris, and everything nearby thrown and hurt
    public static void Explode(Vector2 centre, float radius, float force, float damage)
    {
        using var perf = PerfLog.Section("World: explosion");
        World w = Instance;
        float reach = radius * 2.2f;
        using (PerfLog.Section("World: explosion carve")) Carve(centre, radius, 3f);
        HitStop.Blast(centre, radius);                          // (GLOW: a close one holds the game a moment)
        using (PerfLog.Section("World: explosion dust")) WorldFX.Dust(centre, radius * 1.5f, 30);
        using (PerfLog.Section("World: explosion push"))
        foreach (Collider2D col in Physics2D.OverlapCircleAll(centre, reach))
        {
            Rigidbody2D rb = col.attachedRigidbody;
            if (rb == null || rb.bodyType != RigidbodyType2D.Dynamic || StickmanController.FromCollider(col) != null) continue;
            Vector2 d = rb.worldCenterOfMass - centre;
            float k = 1f - Mathf.Clamp01(d.magnitude / reach);
            rb.AddForce((d.normalized + Vector2.up * 0.3f) * force * k * rb.mass, ForceMode2D.Impulse);
        }
        using (PerfLog.Section("World: explosion gibs")) Gib.BlastAll(centre, reach, force, damage);
        using (PerfLog.Section("World: explosion entrails")) Entrails.BlastAll(centre, reach, force);
        foreach (StickmanController s in FindObjectsByType<StickmanController>(FindObjectsSortMode.None))
        {
            float d = Vector2.Distance(s.Position, centre);
            if (d > reach) continue;
            float k = 1f - d / reach;
            Vector2 dir = ((s.Position - centre).normalized + Vector2.up * 0.4f).normalized;
            using (PerfLog.Section("World: explosion hits a body")) s.Blast(centre, reach, dir * force * k, damage);
        }
    }

    // Records an edit, applies it to what's loaded, and tells the network. Returns pixels changed
    private int Make(Edit e, List<(Vector2, Color32)> removed)
    {
        AddEdit(e);
        int n = ApplyLoaded(e, removed);
        EditMade?.Invoke(e);
        return n;
    }

    // An edit from another player (or replayed): applied as is, no effects beyond crumbling dust
    public void Receive(Edit e)
    {
        if (Settings == null) return;
        AddEdit(e);
        var removed = e.type == EditType.Clear ? new List<(Vector2, Color32)>() : null;
        ApplyLoaded(e, removed);
        if (removed != null && removed.Count > 0) WorldFX.Debris(removed, ToWorld(e.bounds.x + e.bounds.width / 2, e.bounds.y + e.bounds.height / 2), 0.5f);
        if (e.type == EditType.Carve && removed == null) WorldFX.Dust(ToWorld(e.cx, e.cy), e.r / PPU, 10);
    }

    private void AddEdit(Edit e)
    {
        e.index = edits.Count;
        edits.Add(e);
        int kx0 = FloorDiv(e.bounds.xMin, C), kx1 = FloorDiv(e.bounds.xMax, C), ky0 = FloorDiv(e.bounds.yMin, C), ky1 = FloorDiv(e.bounds.yMax, C);
        for (int ky = ky0; ky <= ky1; ky++)
            for (int kx = kx0; kx <= kx1; kx++)
            {
                var k = new Vector2Int(kx, ky);
                if (!editsByChunk.TryGetValue(k, out List<int> l)) editsByChunk[k] = l = new List<int>();
                l.Add(e.index);
            }
    }

    private int ApplyLoaded(Edit e, List<(Vector2, Color32)> removed)
    {
        int n = 0;
        int kx0 = FloorDiv(e.bounds.xMin, C), kx1 = FloorDiv(e.bounds.xMax, C), ky0 = FloorDiv(e.bounds.yMin, C), ky1 = FloorDiv(e.bounds.yMax, C);
        for (int ky = ky0; ky <= ky1; ky++)
            for (int kx = kx0; kx <= kx1; kx++)
            {
                if (!chunks.TryGetValue(new Vector2Int(kx, ky), out Chunk c)) continue;
                int got = ApplyEdit(Settings, c.d, e, removed, PPU);
                if (got == 0 && e.type != EditType.Carve) continue;
                n += got;
                c.texDirty = true;
                c.colDirty = true;
                // the edge with the neighbours may have changed too
                if (e.bounds.xMin <= kx * C && chunks.TryGetValue(new Vector2Int(kx - 1, ky), out Chunk l)) l.colDirty = true;
                if (e.bounds.xMax >= (kx + 1) * C && chunks.TryGetValue(new Vector2Int(kx + 1, ky), out Chunk r)) r.colDirty = true;
                if (e.bounds.yMin <= ky * C && chunks.TryGetValue(new Vector2Int(kx, ky - 1), out Chunk b)) b.colDirty = true;
                if (e.bounds.yMax >= (ky + 1) * C && chunks.TryGetValue(new Vector2Int(kx, ky + 1), out Chunk t)) t.colDirty = true;
            }
        return n;
    }

    private static readonly Color32 Clear = new Color32(0, 0, 0, 0);

    // What an edit does to one chunk's pixels. Thread-safe (used while chunks are being made). Deterministic:
    // the same edit on the same pixels always gives the same result, on every machine
    public static int ApplyEdit(WorldGen.Settings s, WorldGen.ChunkData d, Edit e, List<(Vector2, Color32)> removed, float ppu = 0f)
    {
        int Cn = d.size, gx0 = d.key.x * Cn, gy0 = d.key.y * Cn, n = 0;
        int ax = Mathf.Max(gx0, e.bounds.xMin), bx = Mathf.Min(gx0 + Cn - 1, e.bounds.xMax);
        int ay = Mathf.Max(gy0, e.bounds.yMin), by = Mathf.Min(gy0 + Cn - 1, e.bounds.yMax);
        if (ax > bx || ay > by) return 0;
        if (e.type == EditType.Carve)
        {
            float r = e.r, grain = Mathf.Max(1.5f, r * 0.18f);
            float scorchR = (r + 2f) * 1.25f;
            for (int gy = ay; gy <= by; gy++)
                for (int gx = ax; gx <= bx; gx++)
                {
                    float dx = gx - e.cx, dy = gy - e.cy, dd = (dx * dx + dy * dy) / (r * r);
                    int i = (gy - gy0) * Cn + gx - gx0;
                    if (dd > (scorchR * scorchR) / (r * r)) continue;
                    float rough = 0.7f + 0.6f * WorldGen.Noise2(gx / grain, gy / grain, e.seed);
                    float p = e.power * (1f - dd) * rough;
                    byte m = d.mat[i];
                    if (m != 0 && p > WorldGen.Strength(m))
                    {
                        if (removed != null && ppu > 0f && (gx + gy) % 3 == 0) removed.Add((new Vector2((gx + 0.5f) / ppu, (gy + 0.5f) / ppu), d.fore[i]));
                        d.mat[i] = 0; d.fore[i] = Clear; n++;
                    }
                    // the wall behind: decoration (trees, wallpaper) is torn away, buried soil is scorched
                    if (d.backKind[i] == WorldGen.BackDecor && p > 0.35f) { d.back[i] = Clear; d.backKind[i] = WorldGen.BackNone; }
                    else if (d.backKind[i] == WorldGen.BackSoil && dd < 1f && e.power >= 2f) d.back[i] = Darken(d.back[i], 0.82f);
                    // scorch what's left at the rim of a blast
                    if (d.mat[i] != 0 && e.power >= 2f && dd < 1.5f) d.fore[i] = Darken(d.fore[i], 0.7f + 0.3f * Mathf.Clamp01(dd - 0.5f));
                }
            return n;
        }
        // spans: (y, x0, x1)
        for (int k = 0; k + 2 < e.spans.Length; k += 3)
        {
            int gy = e.spans[k];
            if (gy < ay || gy > by) continue;
            int x0 = Mathf.Max(ax, e.spans[k + 1]), x1 = Mathf.Min(bx, e.spans[k + 2]);
            byte m = e.type == EditType.Put ? e.mats[k / 3] : (byte)0;
            for (int gx = x0; gx <= x1; gx++)
            {
                int i = (gy - gy0) * Cn + gx - gx0;
                if (e.type == EditType.Clear)
                {
                    if (d.mat[i] == 0) continue;
                    if (removed != null && ppu > 0f && (gx + gy) % 5 == 0) removed.Add((new Vector2((gx + 0.5f) / ppu, (gy + 0.5f) / ppu), d.fore[i]));
                    d.mat[i] = 0; d.fore[i] = Clear; n++;
                }
                else
                {
                    if (d.mat[i] != 0) continue;
                    d.mat[i] = m; d.fore[i] = WorldGen.MatColor(s, m, gx, gy); n++;
                }
            }
        }
        return n;
    }

    private static Color32 Darken(Color32 c, float k) => new Color32((byte)(c.r * k), (byte)(c.g * k), (byte)(c.b * k), c.a);

    // ================= Pieces cut loose =================
    // After a hole: anything around it that isn't held up by the ground any more comes down
    private readonly Queue<long> bfs = new Queue<long>();
    private readonly HashSet<long> seen = new HashSet<long>();
    private readonly List<long> piece = new List<long>();
    private static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

    private void CheckLoose(Edit e)
    {
        seen.Clear();
        // start from the solid pixels just outside the hole, every few pixels all the way round
        foreach (int r in new[] { e.r + 1, e.r + 3 })
        {
            int samples = Mathf.Clamp(Mathf.CeilToInt(2f * Mathf.PI * r / 3f), 16, 400);
            for (int a = 0; a < samples; a++)
            {
                float ang = a / (float)samples * Mathf.PI * 2f;
                int sx = e.cx + Mathf.RoundToInt(Mathf.Cos(ang) * r), sy = e.cy + Mathf.RoundToInt(Mathf.Sin(ang) * r);
                if (!Get(sx, sy, out Chunk c, out int i) || c.d.mat[i] == 0 || seen.Contains(Key(sx, sy))) continue;
                if (Flood(sx, sy, out bool anchored) && !anchored) Detach();
            }
        }
    }

    // Everything solid joined to this pixel. Anchored = it reaches the ground (or the edge of what's loaded, or it's huge)
    private bool Flood(int sx, int sy, out bool anchored)
    {
        anchored = false;
        piece.Clear();
        bfs.Clear();
        bfs.Enqueue(Key(sx, sy));
        seen.Add(Key(sx, sy));
        while (bfs.Count > 0)
        {
            long k = bfs.Dequeue();
            int x = (int)(k >> 32), y = (int)k;
            if (!Get(x, y, out Chunk c, out int i)) { anchored = true; break; }
            byte m = c.d.mat[i];
            if (m == 0) continue;
            if (WorldGen.Natural(m)) { anchored = true; break; }
            piece.Add(k);
            if (piece.Count > maxLoosePixels) { anchored = true; break; }
            for (int q = 0; q < 4; q++)
            {
                int nx = x + (q == 0 ? 1 : q == 1 ? -1 : 0), ny = y + (q == 2 ? 1 : q == 3 ? -1 : 0);
                long nk = Key(nx, ny);
                if (seen.Contains(nk)) continue;
                if (Get(nx, ny, out Chunk nc, out int ni) && nc.d.mat[ni] == 0) continue;
                seen.Add(nk);
                bfs.Enqueue(nk);
            }
        }
        // whatever this touched counts as seen, so the next start point skips it
        while (bfs.Count > 0) seen.Add(bfs.Dequeue());
        return true;
    }

    // Takes the piece out of the world (as an edit everyone gets) and drops it as a physics body,
    // or in multiplayer crumbles it to dust (a falling body wouldn't land the same way on every machine)
    private void Detach()
    {
        if (piece.Count == 0) return;
        var cells = new List<Vector2Int>(piece.Count);
        var mats = new List<byte>(piece.Count);
        var cols = new List<Color32>(piece.Count);
        foreach (long k in piece)
        {
            int x = (int)(k >> 32), y = (int)k;
            Get(x, y, out Chunk c, out int i);
            cells.Add(new Vector2Int(x, y)); mats.Add(c.d.mat[i]); cols.Add(c.d.fore[i]);
        }
        Edit e = SpansEdit(EditType.Clear, cells, null);
        var removed = Networked ? new List<(Vector2, Color32)>() : null;
        Make(e, removed);
        if (Networked) { WorldFX.Debris(removed, removed.Count > 0 ? removed[0].Item1 : Vector2.zero, 0.3f); return; }
        if (cells.Count < 12) return;
        LooseChunk.Spawn(this, cells, mats, cols, maxLoose);
    }

    // Puts pixels down (a piece that fell has come to rest). Only into empty space that's loaded
    public void Put(List<Vector2Int> cells, List<byte> mats)
    {
        var keepC = new List<Vector2Int>(); var keepM = new List<byte>();
        for (int k = 0; k < cells.Count; k++)
        {
            if (!Get(cells[k].x, cells[k].y, out Chunk c, out int i) || c.d.mat[i] != 0) continue;
            keepC.Add(cells[k]); keepM.Add(mats[k]);
        }
        if (keepC.Count > 0) Make(SpansEdit(EditType.Put, keepC, keepM), null);
    }

    // Rows of pixels, packed as spans (small to keep and send). Put spans also need one material per span
    private static Edit SpansEdit(EditType type, List<Vector2Int> cells, List<byte> mats)
    {
        var order = new List<int>(cells.Count);
        for (int k = 0; k < cells.Count; k++) order.Add(k);
        order.Sort((a, b) => cells[a].y != cells[b].y ? cells[a].y.CompareTo(cells[b].y) : cells[a].x.CompareTo(cells[b].x));
        var spans = new List<int>();
        var sm = new List<byte>();
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        for (int q = 0; q < order.Count;)
        {
            Vector2Int a = cells[order[q]];
            byte m = mats != null ? mats[order[q]] : (byte)0;
            int end = a.x, j = q + 1;
            while (j < order.Count && cells[order[j]].y == a.y && cells[order[j]].x == end + 1 && (mats == null || mats[order[j]] == m)) { end++; j++; }
            spans.Add(a.y); spans.Add(a.x); spans.Add(end);
            sm.Add(m);
            minX = Mathf.Min(minX, a.x); maxX = Mathf.Max(maxX, end); minY = Mathf.Min(minY, a.y); maxY = Mathf.Max(maxY, a.y);
            q = j;
        }
        return new Edit { type = type, spans = spans.ToArray(), mats = type == EditType.Put ? sm.ToArray() : null, bounds = new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1) };
    }

    // Something heavy and fast hit the ground: a dent (WorldImpacts calls this)
    public void Impact(Vector2 point, float energy)
    {
        if (energy < impactEnergy) return;
        float radius = Mathf.Min(1.2f, 0.12f * Mathf.Sqrt(energy / impactEnergy)) * UnitsPerMetre;
        Carve(point, radius, 1.8f, true);
    }

    // ================= Colliders =================
    // The solid pixels as collision: rebuilt only for chunks that changed.
    // Cells of 2x2 pixels (solid if at least 2 of the 4 are); an outside chunk that isn't loaded counts as solid.
    private const int Cell = 2;

    private bool CellSolid(int cx, int cy)
    {
        int gx = cx * Cell, gy = cy * Cell, cnt = 0;
        if (!Get(gx, gy, out Chunk c, out int i)) return true;
        int Cn = C;
        int lx = gx - c.key.x * Cn, ly = gy - c.key.y * Cn;
        for (int y = 0; y < Cell; y++)
            for (int x = 0; x < Cell; x++)
                if (lx + x < Cn && ly + y < Cn && c.d.mat[(ly + y) * Cn + lx + x] != 0) cnt++;
        return cnt * 2 >= Cell * Cell;
    }

    // ================= Collision bubbles =================
    public int ChunksLoaded => chunks.Count;
    public int ChunksColliding { get; private set; }
    // The chunks touching this box (world units) get their colliders now, if they haven't got them or they're out of date
    public void Want(float x0, float y0, float x1, float y1, int step)
    {
        if (Settings == null) return;
        float cu = C / PPU;
        int kx0 = Mathf.FloorToInt(x0 / cu), kx1 = Mathf.FloorToInt(x1 / cu), ky0 = Mathf.FloorToInt(y0 / cu), ky1 = Mathf.FloorToInt(y1 / cu);
        if ((kx1 - kx0 + 1) * (ky1 - ky0 + 1) > 400) return;   // (a runaway box: something nonsensical, not worth a hitch)
        for (int ky = ky0; ky <= ky1; ky++)
            for (int kx = kx0; kx <= kx1; kx++)
            {
                if (!chunks.TryGetValue(new Vector2Int(kx, ky), out Chunk c)) continue;
                c.wantStep = step;
                if (c.colOn && !c.colDirty) continue;
                c.colDirty = false;
                using (PerfLog.Section("Bubbles: building a chunk's colliders")) BuildColliders(c);
            }
    }
    // Chunks nothing has wanted for a while lose their colliders (the boxes are kept, to be used again)
    public void Release(int step, int linger)
    {
        int on = 0;
        foreach (var kv in chunks)
        {
            Chunk c = kv.Value;
            if (!c.colOn) continue;
            if (step - c.wantStep <= linger) { on++; continue; }
            c.colOn = false; c.comp.enabled = false;
            foreach (BoxCollider2D b in c.boxes) b.enabled = false;
        }
        ChunksColliding = on;
    }

    // Solid, not just an outline: the solid cells as boxes (each as wide, then as tall, as it can go), merged by a
    // composite collider into polygons. A body pushed into solid ground is pushed back out (a thin outline let his feet,
    // pressed into the ground to stand, slip through it and fall out of the world)
    private void BuildColliders(Chunk c)
    {
        c.colOn = true; c.comp.enabled = true;
        int n = C / Cell, cx0 = c.key.x * n, cy0 = c.key.y * n;
        if (cellSolid == null || cellSolid.Length != n * n) { cellSolid = new bool[n * n]; cellUsed = new bool[n * n]; }
        var solid = cellSolid; var used = cellUsed;
        System.Array.Clear(used, 0, used.Length);
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) solid[y * n + x] = CellSolid(cx0 + x, cy0 + y);
        float px = Cell / PPU;
        int count = 0;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                if (used[y * n + x] || !solid[y * n + x]) continue;
                int rw = 1;
                while (x + rw < n && !used[y * n + x + rw] && solid[y * n + x + rw]) rw++;
                int rh = 1;
                while (y + rh < n)
                {
                    bool full = true;
                    for (int k = 0; k < rw && full; k++) full = !used[(y + rh) * n + x + k] && solid[(y + rh) * n + x + k];
                    if (!full) break;
                    rh++;
                }
                for (int yy = 0; yy < rh; yy++) for (int xx = 0; xx < rw; xx++) used[(y + yy) * n + x + xx] = true;
                BoxCollider2D box;
                if (count < c.boxes.Count) box = c.boxes[count];
                else
                {
                    box = c.go.AddComponent<BoxCollider2D>();
                    box.compositeOperation = Collider2D.CompositeOperation.Merge;
                    c.boxes.Add(box);
                }
                box.enabled = true;
                box.size = new Vector2(rw * px, rh * px);
                box.offset = new Vector2((x + rw * 0.5f) * px, (y + rh * 0.5f) * px);
                count++;
            }
        for (int k = count; k < c.boxes.Count; k++) c.boxes[k].enabled = false;
        c.comp.GenerateGeometry();
    }
}

// On every chunk: something heavy hitting the ground hard dents it (falling pieces, cars, thrown objects).
// Soft things (bodies, meat) don't break rock. Created by World.
public class WorldImpacts : MonoBehaviour
{
    private static float lastAt;
    private void OnCollisionEnter2D(Collision2D c)
    {
        Rigidbody2D rb = c.rigidbody;
        World w = World.Instance;
        if (rb == null || w == null || rb.bodyType != RigidbodyType2D.Dynamic || c.contactCount == 0) return;
        if (rb.GetComponent<Gib>() != null || StickmanController.FromCollider(c.collider) != null || rb.GetComponentInParent<StickmanController>() != null) return;
        ContactPoint2D cp = c.GetContact(0);
        float v = Mathf.Abs(Vector2.Dot(c.relativeVelocity, cp.normal)) / w.UnitsPerMetre;   // m/s into the ground
        float energy = 0.5f * rb.mass * v * v;
        if (energy < 50f || Time.time - lastAt < 0.05f) return;
        lastAt = Time.time;
        Vector2 point = cp.point;
        WorldFX.Dust(point, 0.4f * w.UnitsPerMetre, Mathf.Clamp((int)(energy / 100f), 2, 12));
        // changing colliders inside a physics callback isn't safe: next frame
        WorldFX.Later(() => w.Impact(point, energy));
    }
}

// Checks once more at the very end of every frame, after the camera has moved, that everything in view is made
[DefaultExecutionOrder(900)]
public class WorldViewKeeper : MonoBehaviour
{
    private World world;
    private void Awake() => world = GetComponent<World>();
    private void LateUpdate() { using var perf = PerfLog.Time(this, "LateUpdate"); if (world != null) world.KeepViewFilled(); }
}
