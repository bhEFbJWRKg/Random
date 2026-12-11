// The city map (M): the whole city from above, north up: land, roads, parks, the railway, every building (darker the
// taller), the bridges, and you (the red dot, with a line the way you're facing). Click anywhere on land to go there.
// The game pauses while it's open; M or Esc closes it. The map is drawn the first time it's opened (a moment).
using UnityEngine;
using UnityEngine.InputSystem;

public class CityAtlas : MonoBehaviour
{
    public static CityAtlas Instance;
    const int Px = 640;
    Texture2D map;
    bool open; float savedScale = 1f; bool savedLocked;
    string message; float messageT;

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
        if (k == null || !CityMap.On) return;
        if (!open && k.mKey.wasPressedThisFrame && !HumanPowers.MenuOpen) Open(true);
        else if (open && (k.mKey.wasPressedThisFrame || k.escapeKey.wasPressedThisFrame)) Open(false);
        if (open) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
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
            if (map == null) Draw();
        }
        else
        {
            Time.timeScale = savedScale;
            Cursor.lockState = savedLocked ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !savedLocked;
            HumanPowers.ClosedFrame = Time.frameCount;
        }
    }

    // the map's picture: the ground's own colours, the sea by depth, the buildings over it
    void Draw()
    {
        var m = CityMap.Current; var g = m.ground;
        map = new Texture2D(Px, Px, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[Px * Px];
        float step = m.size / Px;
        for (int k = 0; k < Px; k++)
            for (int i = 0; i < Px; i++)
            {
                float x = -m.half + (i + 0.5f) * step, z = -m.half + (k + 0.5f) * step;
                float h = g.Height(x, z);
                Color c;
                if (h < CityGround.Sea) c = Color.Lerp(new Color(0.4f, 0.66f, 0.78f), new Color(0.1f, 0.24f, 0.42f), Mathf.Clamp01((CityGround.Sea - h) / 9f));
                else
                {
                    c = Gen.MaterialColour(g.Material(x, h - 0.1f, z, 0.1f));
                    if (h > 3f) c *= 0.75f + 0.25f * Mathf.Clamp01(h / 140f);
                }
                c.a = 1f; px[i + Px * k] = c;
            }
        foreach (var b in m.buildings)
        {
            int x0 = (int)((b.x0 + m.half) / step), x1 = (int)((b.x1 + m.half) / step), z0 = (int)((b.z0 + m.half) / step), z1 = (int)((b.z1 + m.half) / step);
            Color c = b.use == CityMap.Use.Bridge ? new Color(0.85f, 0.85f, 0.82f) : Color.Lerp(b.wall, new Color(0.15f, 0.16f, 0.2f), Mathf.Clamp01(b.height / 160f) * 0.7f);
            Color32 cc = c;
            for (int k = z0; k <= z1; k++) for (int i = x0; i <= x1; i++)
                if (i >= 0 && k >= 0 && i < Px && k < Px)
                {
                    // (a real building: only the pixels inside its outline)
                    if (b.shape != null && !CityMap.InsideReal(b, -m.half + (i + 0.5f) * step, -m.half + (k + 0.5f) * step, 0.5f)) continue;
                    px[i + Px * k] = cc;
                }
        }
        map.SetPixels32(px); map.Apply();
    }

    void GoTo(Vector3 where)
    {
        var world = VoxelTerrain.Main; var hb = Player(); var m = CityMap.Current;
        if (world == null || hb == null || hb[Bone.Pelvis] == null || m == null) return;
        // the nearest dry ground to stand on, out from where was clicked
        Vector3 spot = Vector3.zero; bool found = false;
        for (int r = 0; r < 400 && !found; r++)
        {
            float a = r * 2.4f, d = r * 1.5f;
            float x = where.x + Mathf.Cos(a) * d, z = where.z + Mathf.Sin(a) * d;
            float h = m.ground.Height(x, z);
            if (h < CityGround.Sea + 0.3f) continue;
            // not inside a building
            bool inside = false;
            foreach (var b in m.buildings) if (b.use == CityMap.Use.Building && x > b.x0 - 1f && x < b.x1 + 1f && z > b.z0 - 1f && z < b.z1 + 1f && (b.shape == null || CityMap.InsideReal(b, x, z, 0.5f))) { inside = true; break; }
            if (inside) continue;
            spot = new Vector3(x, h, z); found = true;
        }
        if (!found) { message = "Nowhere to stand there"; messageT = 3f; return; }
        Vector3 ground = world.Arrive(spot);
        float footY = Mathf.Min(hb[Bone.FootL] != null ? hb[Bone.FootL].t.position.y : hb[Bone.Pelvis].t.position.y - 1f, hb[Bone.FootR] != null ? hb[Bone.FootR].t.position.y : hb[Bone.Pelvis].t.position.y - 1f);
        Vector3 off = new Vector3(ground.x - hb[Bone.Pelvis].t.position.x, ground.y + 0.12f - footY, ground.z - hb[Bone.Pelvis].t.position.z);
        PowerFx.Move(hb, off);
        foreach (var p in hb.parts) if (p != null && p.rb != null && !p.severed && !p.rb.isKinematic) { p.rb.linearVelocity = Vector3.zero; p.rb.angularVelocity = Vector3.zero; }
        message = PlaceName(ground); messageT = 3f;
        Open(false);
    }

    static string PlaceName(Vector3 at)
    {
        var m = CityMap.Current; if (m == null) return "";
        string near = m.PlaceAt(at.x, at.z);
        if (near != null) return near;
        int id = m.ground.MassAt(at.x, at.z);
        foreach (var o in m.masses) if (o.id == id) return o.name;
        return "";
    }

    // ---- drawing it
    const float H = 900f;
    Texture2D white; GUIStyle title, label, small;
    void Styles()
    {
        if (white != null) return;
        white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply();
        title = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        label = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        small = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleRight };
        foreach (var st in new[] { title, label, small }) st.normal.textColor = Color.white;
    }
    void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, white); GUI.color = Color.white; }

    void OnGUI()
    {
        if (!CityMap.On) return;
        Styles();
        float s = Screen.height / H, W = Screen.width / s;
        var keep = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        if (!open)
        {
            if (messageT > 0f) { GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(messageT)); GUI.Label(new Rect(0, 60, W, 40), message, title); GUI.color = Color.white; }
            else if (!HumanPowers.MenuOpen) { GUI.color = new Color(1f, 1f, 1f, 0.75f); GUI.Label(new Rect(W - 190, H - 58, 180, 26), "M  map", small); GUI.color = Color.white; }
            GUI.matrix = keep;
            return;
        }
        var m = CityMap.Current;
        Fill(new Rect(0, 0, W, H), new Color(0.03f, 0.03f, 0.05f, 0.85f));
        float mapS = 800f;
        Rect mr = new Rect((W - mapS) / 2f, (H - mapS) / 2f + 14f, mapS, mapS);
        bool realMap = m.ground.real;
        GUI.Label(new Rect(0, 6, W, 40), realMap ? "MIAMI" : "THE CITY", title);
        if (realMap) GUI.Label(new Rect(mr.x, mr.yMax + 6, mr.width, 22), CityMap.Credit, new GUIStyle(small) { alignment = TextAnchor.MiddleRight });
        Fill(new Rect(mr.x - 3, mr.y - 3, mr.width + 6, mr.height + 6), new Color(1f, 1f, 1f, 0.15f));
        if (map != null) GUI.DrawTexture(mr, map);
        Vector2 ToMap(Vector3 w) => new Vector2(mr.x + (w.x + m.half) / m.size * mapS, mr.yMax - (w.z + m.half) / m.size * mapS);
        // the places' names
        foreach (var pl in m.places)
        {
            var p = ToMap(new Vector3(pl.at.x, 0f, pl.at.y));
            GUI.Label(new Rect(p.x - 80, p.y - 12, 160, 24), pl.name, new GUIStyle(label) { alignment = TextAnchor.MiddleCenter });
        }
        // you
        var hb = Player();
        if (hb != null && hb[Bone.Pelvis] != null)
        {
            var at = hb[Bone.Pelvis].t.position; var p = ToMap(at);
            var fwd = Camera.main != null ? Camera.main.transform.forward : Vector3.forward;
            var tip = p + new Vector2(fwd.x, -fwd.z).normalized * 16f;
            for (int i = 0; i <= 8; i++) { var q = Vector2.Lerp(p, tip, i / 8f); Fill(new Rect(q.x - 1.5f, q.y - 1.5f, 3, 3), Color.white); }
            Fill(new Rect(p.x - 6, p.y - 6, 12, 12), Color.black);
            Fill(new Rect(p.x - 4, p.y - 4, 8, 8), new Color(1f, 0.25f, 0.2f));
        }
        Vector2 mouse = Event.current.mousePosition;
        if (mr.Contains(mouse))
        {
            float wx = -m.half + (mouse.x - mr.x) / mapS * m.size, wz = -m.half + (mr.yMax - mouse.y) / mapS * m.size;
            float h = m.ground.Height(wx, wz);
            string tip = h < CityGround.Sea ? "The river" : PlaceName(new Vector3(wx, 0f, wz)) + "   (click to go)";
            Fill(new Rect(mouse.x + 14, mouse.y + 8, 260, 26), new Color(0f, 0f, 0f, 0.8f));
            GUI.Label(new Rect(mouse.x + 20, mouse.y + 8, 260, 26), tip, label);
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0) { Event.current.Use(); GUI.matrix = keep; GoTo(new Vector3(wx, 0f, wz)); return; }
        }
        GUI.Label(new Rect(mr.x, mr.yMax + 4, mapS, 24), (m.size / 1000f).ToString("0.#") + " km across, north up.   Click to go there.   M or Esc: back", label);
        GUI.matrix = keep;
    }
}
