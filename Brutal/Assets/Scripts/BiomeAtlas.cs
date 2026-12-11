// The biome atlas (L): a map of the world round you, every biome in its colour, and a list of all of them with how
// far the nearest one is. Click a biome in the list to go to the nearest of it, or click anywhere on the map to go
// there. The game pauses while it's open; L or Esc closes it.
// The map (8 km across) and the distances are worked out on a worker thread when it opens, so opening it doesn't
// stall the game; biomes not on the map are looked for further out (to 14 km).
// Where you land: firm, dry, gentle ground in that biome (for the sea: the nearest shore or spire top), the ground
// there made on the spot, and you standing on it.
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

public class BiomeAtlas : MonoBehaviour
{
    public static BiomeAtlas Instance { get; private set; }
    public static bool IsOpen => Instance != null && Instance.open;

    const int Px = 256;            // the map, pixels across
    const float Step = 32f;        // metres a pixel
    const float FarSearch = 14000f;

    bool open; float savedScale = 1f; bool savedLocked;
    Texture2D map; Color32[] pixels; byte[] biomeAt;
    volatile bool ready; Task work;
    Vector3 centre;                       // where the map was made round
    readonly Vector3[] nearest = new Vector3[Count];
    readonly float[] nearestD = new float[Count];
    static readonly int Count = System.Enum.GetValues(typeof(Gen.Biome)).Length;
    string message = ""; float messageT;

    // each biome's colour on the map
    static readonly Color[] Colours =
    {
        C(0.10f, 0.25f, 0.60f), C(0.85f, 0.80f, 0.55f), C(0.98f, 0.95f, 0.80f), C(0.35f, 0.55f, 0.70f),   // ocean, beach, tropical beach, Spire Sea
        C(0.95f, 0.97f, 1.00f), C(0.60f, 0.75f, 0.75f), C(1.00f, 1.00f, 1.00f), C(0.80f, 0.85f, 0.90f),   // snowfields, snowy taiga, Titan, snowy peaks
        C(0.62f, 0.62f, 0.42f), C(0.20f, 0.40f, 0.30f), C(0.10f, 0.30f, 0.20f),                           // tundra, taiga, old taiga
        C(0.60f, 0.85f, 0.30f), C(0.20f, 0.55f, 0.15f), C(0.35f, 0.40f, 0.20f), C(1.00f, 0.60f, 0.80f), C(0.55f, 0.55f, 0.50f),   // meadow, forest, swamp, cherry, rocky peaks
        C(0.75f, 0.70f, 0.30f), C(0.80f, 0.50f, 0.20f), C(0.05f, 0.45f, 0.05f),                           // savanna, woodland, jungle
        C(0.75f, 0.35f, 0.20f), C(0.95f, 0.80f, 0.50f), C(0.60f, 0.25f, 0.15f),                           // badlands, desert, mesa
        C(0.99f, 0.99f, 0.97f), C(0.15f, 0.55f, 0.65f),                                                     // Salt Flats, Bluewood
    };
    static Color C(float r, float g, float b) => new Color(r, g, b);
    static bool Rare(Gen.Biome b) => b == Gen.Biome.Titan || b == Gen.Biome.Cherry || b == Gen.Biome.Bluewood || b == Gen.Biome.SaltFlats || b == Gen.Biome.SpireSea;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
    }
    void OnDestroy()
    {
        if (Instance != this) return;
        if (open) Time.timeScale = savedScale;
        if (map != null) Destroy(map);
        Instance = null;
    }

    static HumanBody Player() => HumanCamera.Main != null ? HumanCamera.Main.target : null;

    void Update()
    {
        var k = Keyboard.current;
        if (k == null) return;
        if (!open && k.lKey.wasPressedThisFrame && !HumanPowers.MenuOpen && VoxelTerrain.Main != null) Open(true);
        else if (open && (k.lKey.wasPressedThisFrame || k.escapeKey.wasPressedThisFrame)) Open(false);
        if (open) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        if (ready && map != null && pixels != null && work != null && work.IsCompleted) { map.SetPixels32(pixels); map.Apply(); work = null; }
        if (messageT > 0f) messageT -= Time.unscaledDeltaTime;
    }

    void Open(bool on)
    {
        if (on == open) return;
        open = on;
        if (on)
        {
            savedScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            savedLocked = Cursor.lockState == CursorLockMode.Locked;
            Time.timeScale = 0f;
            Make();
        }
        else
        {
            Time.timeScale = savedScale;
            Cursor.lockState = savedLocked ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !savedLocked;
            HumanPowers.ClosedFrame = Time.frameCount;   // (so the key doesn't also do something in the game)
        }
    }

    // the map and the distances, on a worker thread
    void Make()
    {
        var hb = Player();
        centre = hb != null && hb[Bone.Pelvis] != null ? hb[Bone.Pelvis].t.position : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);
        if (map == null) { map = new Texture2D(Px, Px, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp }; pixels = new Color32[Px * Px]; biomeAt = new byte[Px * Px]; }
        for (int i = 0; i < Px * Px; i++) pixels[i] = new Color32(20, 22, 28, 255);
        map.SetPixels32(pixels); map.Apply();
        ready = false;
        for (int b = 0; b < Count; b++) nearestD[b] = -1f;   // (-1: still looking)
        int seed = VoxelTerrain.Main.seed;
        Vector3 c = centre;
        work = Task.Run(() =>
        {
            try
            {
                var h = new float[Px * Px];
                var best = new float[Count]; var at = new Vector3[Count];
                for (int b = 0; b < Count; b++) best[b] = float.MaxValue;
                for (int y = 0; y < Px; y++)
                    for (int x = 0; x < Px; x++)
                    {
                        float wx = c.x + (x - Px / 2) * Step, wz = c.z + (y - Px / 2) * Step;
                        var bio = Gen.BiomeAt(wx, wz, seed);
                        biomeAt[x + Px * y] = (byte)bio;
                        h[x + Px * y] = Gen.Height(wx, wz, seed);
                        float d = (wx - c.x) * (wx - c.x) + (wz - c.z) * (wz - c.z);
                        if (d < best[(int)bio]) { best[(int)bio] = d; at[(int)bio] = new Vector3(wx, 0f, wz); }
                    }
                // the map's colours: the biome's, shaded by the slope (lit from the north-west), water blue
                for (int y = 0; y < Px; y++)
                    for (int x = 0; x < Px; x++)
                    {
                        float hh = h[x + Px * y];
                        float dx = h[Mathf.Min(x + 1, Px - 1) + Px * y] - hh, dy = h[x + Px * Mathf.Min(y + 1, Px - 1)] - hh;
                        float shade = Mathf.Clamp(1f + (-dx + dy) / Step * 1.2f, 0.55f, 1.35f);
                        Color col = Colours[biomeAt[x + Px * y]] * shade;
                        if (hh < Gen.Water && biomeAt[x + Px * y] != (byte)Gen.Biome.Ocean) col = Color.Lerp(col, new Color(0.2f, 0.4f, 0.7f), 0.75f);
                        col.a = 1f;
                        pixels[x + Px * y] = col;
                    }
                // the ones not on the map: further out, ring by ring
                for (float r = Px * Step * 0.5f; r < FarSearch; r += 128f)
                {
                    bool missing = false;
                    for (int b = 0; b < Count; b++) if (best[b] == float.MaxValue) { missing = true; break; }
                    if (!missing) break;
                    int n = Mathf.CeilToInt(2f * Mathf.PI * r / 128f);
                    for (int i = 0; i < n; i++)
                    {
                        float a = i * 2f * Mathf.PI / n, wx = c.x + Mathf.Cos(a) * r, wz = c.z + Mathf.Sin(a) * r;
                        var bio = Gen.BiomeAt(wx, wz, seed);
                        if (best[(int)bio] == float.MaxValue) { best[(int)bio] = r * r; at[(int)bio] = new Vector3(wx, 0f, wz); }
                    }
                }
                for (int b = 0; b < Count; b++) { nearestD[b] = best[b] == float.MaxValue ? float.PositiveInfinity : Mathf.Sqrt(best[b]); nearest[b] = at[b]; }
            }
            catch (System.Exception e) { Debug.LogWarning("Biome atlas: " + e.Message); }
            ready = true;
        });
    }

    // ---- going there
    void GoTo(Vector3 where, int biome)
    {
        var world = VoxelTerrain.Main; var hb = Player();
        if (world == null || hb == null || hb[Bone.Pelvis] == null) return;
        int seed = world.seed;
        // firm, dry, gentle ground near there (in that biome if one was asked for); the sea: the nearest place to stand
        bool sea = biome == (int)Gen.Biome.Ocean;
        Vector3 spot = Vector3.zero; bool found = false;
        for (int pass = 0; pass < 2 && !found; pass++)
            for (int r = 0; r < 900 && !found; r++)
            {
                float a = r * 2.4f, d = r * 2f;
                float x = where.x + Mathf.Cos(a) * d, z = where.z + Mathf.Sin(a) * d;
                if (pass == 0 && biome >= 0 && !sea && (int)Gen.BiomeAt(x, z, seed) != biome) continue;
                float h = Gen.Height(x, z, seed);
                if (Gen.WaterAt(x, z, seed, h - 0.5f) > h - 0.5f) continue;
                if (Gen.Slope(x, z, seed, h) > 0.8f) continue;
                if (Gen.Density(x, h - 0.6f, z, seed, h) < 0.3f) continue;
                spot = new Vector3(x, h, z); found = true;
            }
        if (!found) { message = "Nowhere to stand there"; messageT = 3f; return; }
        Vector3 ground = world.Arrive(spot);   // (the ground there made right now)
        // him: standing on it, still
        float footY = Mathf.Min(hb[Bone.FootL] != null ? hb[Bone.FootL].t.position.y : hb[Bone.Pelvis].t.position.y - 1f, hb[Bone.FootR] != null ? hb[Bone.FootR].t.position.y : hb[Bone.Pelvis].t.position.y - 1f);
        Vector3 off = new Vector3(ground.x - hb[Bone.Pelvis].t.position.x, ground.y + 0.12f - footY, ground.z - hb[Bone.Pelvis].t.position.z);
        PowerFx.Move(hb, off);
        foreach (var p in hb.parts) if (p.rb != null && !p.severed && !p.rb.isKinematic) { p.rb.linearVelocity = Vector3.zero; p.rb.angularVelocity = Vector3.zero; }
        message = biome >= 0 ? Gen.BiomeNames[biome] : Gen.BiomeNames[(int)Gen.BiomeAt(ground.x, ground.z, seed)]; messageT = 3f;
        Open(false);
    }

    // ---- drawing it
    const float H = 900f;
    Texture2D white; GUIStyle title, label, small, row;
    void Styles()
    {
        if (white != null) return;
        white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply();
        title = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        label = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        small = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleRight };
        row = new GUIStyle(GUI.skin.button) { fontSize = 15, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(34, 8, 2, 2) };
        foreach (var st in new[] { title, label, small }) st.normal.textColor = Color.white;
    }
    void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, white); GUI.color = Color.white; }

    void OnGUI()
    {
        Styles();
        float s = Screen.height / H, W = Screen.width / s;
        var keep = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        if (!open)
        {
            if (messageT > 0f) { GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(messageT)); GUI.Label(new Rect(0, 60, W, 40), message, title); GUI.color = Color.white; }
            else if (!HumanPowers.MenuOpen && VoxelTerrain.Main != null) { GUI.color = new Color(1f, 1f, 1f, 0.75f); GUI.Label(new Rect(W - 190, H - 58, 180, 26), "L  biomes", small); GUI.color = Color.white; }
            GUI.matrix = keep;
            return;
        }
        Fill(new Rect(0, 0, W, H), new Color(0.03f, 0.03f, 0.05f, 0.85f));
        float mapS = 760f, listW = 600f, gap = 30f;
        float x0 = Mathf.Max(10f, (W - (mapS + gap + listW)) / 2f), y0 = (H - mapS) / 2f + 10f;
        GUI.Label(new Rect(0, 8, W, 40), "BIOMES", title);
        // the map
        Rect mr = new Rect(x0, y0, mapS, mapS);
        Fill(new Rect(mr.x - 3, mr.y - 3, mr.width + 6, mr.height + 6), new Color(1f, 1f, 1f, 0.15f));
        if (map != null) GUI.DrawTexture(mr, map);
        // (you: in the middle; north up)
        Fill(new Rect(mr.center.x - 5, mr.center.y - 5, 10, 10), Color.black);
        Fill(new Rect(mr.center.x - 3, mr.center.y - 3, 6, 6), new Color(1f, 0.25f, 0.2f));
        Vector2 mouse = Event.current.mousePosition;
        if (ready && mr.Contains(mouse))
        {
            int px = Mathf.Clamp((int)((mouse.x - mr.x) / mapS * Px), 0, Px - 1), py = Mathf.Clamp((int)((mr.yMax - mouse.y) / mapS * Px), 0, Px - 1);
            Vector3 w = centre + new Vector3((px - Px / 2) * Step, 0f, (py - Px / 2) * Step);
            int b = biomeAt[px + Px * py];
            float dist = new Vector2(w.x - centre.x, w.z - centre.z).magnitude;
            string tip = Gen.BiomeNames[b] + "   " + Distance(dist) + "   (click to go)";
            Fill(new Rect(mouse.x + 14, mouse.y + 8, 330, 26), new Color(0f, 0f, 0f, 0.8f));
            GUI.Label(new Rect(mouse.x + 20, mouse.y + 8, 330, 26), tip, label);
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0) { Event.current.Use(); GUI.matrix = keep; GoTo(w, -1); return; }
        }
        if (!ready) GUI.Label(new Rect(mr.x, mr.yMax + 4, mapS, 24), "Mapping the world...", label);
        else GUI.Label(new Rect(mr.x, mr.yMax + 4, mapS, 24), "8 km across, north up, you in the middle.   L or Esc: back", label);
        // the list: two columns
        float lx = mr.xMax + gap, ly = y0, rh = 30f, colW = (listW - 10f) / 2f;
        int perCol = (Count + 1) / 2;
        for (int i = 0; i < Count; i++)
        {
            var b = (Gen.Biome)i;
            Rect r = new Rect(lx + (i / perCol) * (colW + 10f), ly + (i % perCol) * (rh + 4f), colW, rh);
            bool can = ready && nearestD[i] >= 0f && !float.IsInfinity(nearestD[i]);
            GUI.enabled = can;
            if (GUI.Button(r, (Rare(b) ? "* " : "") + Gen.BiomeNames[i], row)) { GUI.enabled = true; GUI.matrix = keep; GoTo(nearest[i], i); return; }
            GUI.enabled = true;
            Fill(new Rect(r.x + 7, r.y + 7, 18, 16), Color.black);
            Fill(new Rect(r.x + 8, r.y + 8, 16, 14), Colours[i]);
            string d = !ready || nearestD[i] < 0f ? "..." : float.IsInfinity(nearestD[i]) ? "not near" : Distance(nearestD[i]);
            GUI.Label(new Rect(r.xMax - 90, r.y, 84, rh), d, small);
        }
        GUI.Label(new Rect(lx, ly + perCol * (rh + 4f) + 8, listW, 24), "* rare.   Click one to go to the nearest.", label);
        GUI.matrix = keep;
    }
    static string Distance(float m) => m < 1000f ? Mathf.RoundToInt(m / 10f) * 10 + " m" : (m / 1000f).ToString("0.0") + " km";
}
