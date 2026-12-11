// Drop this on one empty GameObject in an empty scene and press Play. It makes the arena (HumanArena), a sun, the
// camera, and spawns him in the middle. It also has the gore test keys and the health readout.
//
// Third person: move WASD, Shift sprint, Ctrl/C crouch, Space jump, the mouse swings the camera round him, scroll
// zooms, hold Left/Right mouse to reach and grab with that hand, Q go limp, hold B to block (a ball in the air). The test keys hit what's under the dot in
// the middle of the screen, and holding G grabs what's under the dot (him or anything loose).
// Tab frees the mouse pointer: hold Right mouse to swing the camera, point at him or something loose and hold Left
// mouse to grab and drag it (scroll then pulls it closer or pushes it away), and the test keys hit whatever the
// pointer is on. Tab again locks the mouse.
// Test keys: 1 shoot, 2 explosion, 3 cut off, 4 punch, 5 shove, R respawn, F1 show this text.
// The prologue (Prologue.cs) runs in the open world unless Prologue is unticked below. While it runs, the spawn keys
// (R respawn, 7 dummy, 9 blueprint) and the power menu are off.
using UnityEngine;
using UnityEngine.InputSystem;

public class HumanSandbox : MonoBehaviour
{
    public const string Build = "build 191 (hard impacts: flattened and split, not scooped out)";   // shows on screen, so you can tell the new scripts are running
    public bool makeArena = true;
    [Tooltip("The endless open world instead of the arena")] public bool makeWorld = true;
    [Tooltip("The city (the real world) instead of the nature world (the simulation). Needs Make World on")] public bool city = true;
    [Tooltip("People walking the city's sidewalks (CityCrowd). Off for now")] public bool cityPeople = false;
    [Tooltip("A new city every time you press Play (untick it to keep the City Seed below)")] public bool newCityEachTime = true;
    [Tooltip("The city's seed: the same number makes the same city (with New City Each Time on, it shows the one made)")] public int citySeed = 1234;
    [Tooltip("How big the city's map is (m across, ocean included)")] public float citySize = 4096f;
    [Tooltip("A new world every time you press Play (untick it to keep the World Seed below)")] public bool newWorldEachTime = true;
    [Tooltip("The world's seed: the same number makes the same world (with New World Each Time on, it shows the one made)")] public int worldSeed = 1234;
    [Tooltip("Physics steps a second. 75 is cheaper; 100 holds his ragdoll a little tighter")] public float physicsRate = 75f;
    public Vector3 spawn = new Vector3(0, 0.02f, 0);
    [Tooltip("Run the prologue (Scene 1: the active-time clock and the gunshots) in the open world")] public bool prologue = true;
    public float bulletEnergy = 1.5f;
    [Tooltip("How hard 5 shoves him, as the speed in m/s it knocks him to")] [SerializeField] float shoveStrength = 5f;
    [Header("Grab")]
    [Tooltip("Strongest pull, in times his own weight")] public float grabStrength = 10f;
    public float grabSpring = 60f, grabDamping = 10f;

    HumanBody human;
    BonePart grabbed; Vector3 grabLocal; float grabDist; Ray lastRay;
    Rigidbody grabbedProp; Vector3 grabPropLocal;   // something loose (a cut-off limb, a chunk of rock) being dragged
    HumanCamera cam;
    bool showText = false;   // F1 shows it
    GUIStyle style;
    Texture2D black;

    void Start()
    {
        // physics steps a second: 75 is cheaper, 100 holds his ragdoll together a little tighter (set it back if he gets wobbly)
        Time.fixedDeltaTime = 1f / Mathf.Clamp(physicsRate, 30f, 200f);
        // a slow frame is never allowed to queue up more than 50 ms of physics to catch up on: otherwise every slow frame
        // makes the next one slower (more physics steps), and one big hit snowballs into a freeze
        Time.maximumDeltaTime = 0.05f;
        Physics.reuseCollisionCallbacks = true;   // collisions reuse the same data instead of making garbage every contact
        if (GetComponent<HumanProfiler>() == null) gameObject.AddComponent<HumanProfiler>();   // F9: performance report
        if (GetComponent<HumanPowers>() == null) gameObject.AddComponent<HumanPowers>();     // your powers (T: the tree), kept when you respawn
        if (GetComponent<GameSettings>() == null) gameObject.AddComponent<GameSettings>();   // F2: graphics (shadows, view distance, the look)
        bool inCity = makeWorld && city;
        if (makeWorld && !inCity && GetComponent<BiomeAtlas>() == null) gameObject.AddComponent<BiomeAtlas>();   // L: the biome map, click to go there
        if (inCity)
        {
            // the city: its map made first (the ground reads it), then the ground, then its buildings
            if (newCityEachTime) citySeed = new System.Random().Next(1, 999999);
            var cm = CityMap.Build(citySeed, citySize);
            Debug.Log("City seed " + citySeed + " (put it in City Seed and untick New City Each Time to get this city back): made in " + cm.buildSeconds.ToString("0.0") + " s, " + cm.buildings.Count + " buildings and bridge pieces");
            var startClock = System.Diagnostics.Stopwatch.StartNew();
            spawn = VoxelTerrain.Create(citySeed).SpawnPoint();
            float groundS = (float)startClock.Elapsed.TotalSeconds; startClock.Restart();
            CityBuildings.Make(cm);
            Debug.Log("City startup: ground " + groundS.ToString("0.0") + " s, buildings " + startClock.Elapsed.TotalSeconds.ToString("0.0") + " s (" + CityBuildings.StartTimes + ")");
            if (GetComponent<CityAtlas>() == null) gameObject.AddComponent<CityAtlas>();   // M: the city map, click to go there
            if (cityPeople && GetComponent<CityCrowd>() == null) gameObject.AddComponent<CityCrowd>();   // people on the sidewalks (City People)
        }
        else if (makeWorld)
        {
            // the open world: he starts on the ground near the middle
            if (newWorldEachTime) worldSeed = new System.Random().Next(1, 999999);
            Debug.Log("World seed " + worldSeed + " (put it in World Seed and untick New World Each Time to get this world back)");
            spawn = VoxelTerrain.Create(worldSeed).SpawnPoint();
        }
        else if (makeArena) HumanArena.Build();
        if (makeWorld && !inCity && prologue && GetComponent<Prologue>() == null) gameObject.AddComponent<Prologue>();
        if (FindAnyObjectByType<Light>() == null)
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.1f; sun.color = new Color(1f, 0.96f, 0.9f);
            sun.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
            sun.shadows = LightShadows.None;
        }
        // (shadows: the graphics settings decide, F2)
        var c = Camera.main;
        if (c == null) { c = new GameObject("Main Camera").AddComponent<Camera>(); c.tag = "MainCamera"; }
        c.clearFlags = CameraClearFlags.SolidColor;
        c.backgroundColor = new Color(0.55f, 0.6f, 0.66f);
        cam = c.GetComponent<HumanCamera>();
        if (cam == null) cam = c.gameObject.AddComponent<HumanCamera>();
        Spawn();
        Warmup();
    }

    // things that are slow the first time they're used, done once now instead of mid-fight: the wound jobs (Burst
    // compiles them on first use in the editor), the goo and effect materials, the effect meshes
    void Warmup()
    {
        if (human == null) return;
        var chest = human[Bone.Chest];
        if (chest != null && chest.grid != null) chest.grid.WarmJobs();
        Melt.GooMaterial();
        PowerFx.Warm();
    }

    void Awake()
    {
        // only one sandbox runs, even if the component was added more than once
        foreach (var other in FindObjectsByType<HumanSandbox>(FindObjectsSortMode.None))
            if (other != this && other.enabled) { enabled = false; return; }
    }

    void Spawn()
    {
        // always exactly one of him: clear out every stickman already in the scene
        foreach (var old in FindObjectsByType<HumanBody>(FindObjectsSortMode.None)) Destroy(old.gameObject);
        human = null;
        var go = new GameObject("Human");
        go.transform.position = spawn;
        human = go.AddComponent<HumanBody>();
        go.AddComponent<HumanHealth>();
        go.AddComponent<HumanGore>();
        go.AddComponent<HumanMotion>();
        go.AddComponent<HumanRegen>();
        go.AddComponent<HumanElastic>();
        PowerBehaviour.AddAll(go);
        cam.target = human;
    }


    // the prologue: a fresh him (full health) at a place, facing a way. Only he is replaced: everyone else stays.
    public HumanBody RespawnPlayer(Vector3 at, float yaw)
    {
        if (human != null) Destroy(human.gameObject);
        var go = new GameObject("Human");
        go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
        spawn = at;
        human = go.AddComponent<HumanBody>();
        go.AddComponent<HumanHealth>();
        go.AddComponent<HumanGore>();
        go.AddComponent<HumanMotion>();
        go.AddComponent<HumanRegen>();
        go.AddComponent<HumanElastic>();
        PowerBehaviour.AddAll(go);
        cam.target = human;
        if (HumanCamera.Main != null) HumanCamera.Main.SetView(yaw, 10f);
        return human;
    }
    public HumanBody Player => human;

    readonly System.Collections.Generic.List<HumanBody> dummies = new System.Collections.Generic.List<HumanBody>();
    void SpawnDummy(Vector3 at)
    {
        dummies.RemoveAll(d => d == null);
        if (dummies.Count >= 3) { Destroy(dummies[0].gameObject); dummies.RemoveAt(0); }
        var go = new GameObject("Dummy");
        go.transform.position = at;
        var hb = go.AddComponent<HumanBody>();
        go.AddComponent<HumanHealth>();
        go.AddComponent<HumanGore>();
        go.AddComponent<HumanMotion>().playerControlled = false;
        dummies.Add(hb);
    }

    void Update()
    {


        using var perf = PerfLog.Time(this, "Update");
        var k = Keyboard.current; if (k == null) return;
        if (HumanPowers.MenuOpen) { grabbed = null; grabbedProp = null; return; }   // the power tree is open: the game is paused
        if (k.f1Key.wasPressedThisFrame) showText = !showText;
        if (k.f3Key.wasPressedThisFrame) HumanXRay.View = (HumanXRay.View + 1) % 3;   // skin, muscle, skeleton
        bool locked = Prologue.LocksSandbox;   // the prologue: no spawn keys
        if (k.rKey.wasPressedThisFrame && !locked) Spawn();
        if (k.f10Key.wasPressedThisFrame) HumanDiag.Run(human);         // a check of how his look is drawn (diag.txt)
        if (human == null) return;

        bool free = Cursor.lockState != CursorLockMode.Locked;
        var m = Mouse.current;
        Ray ray = free && m != null ? Camera.main.ScreenPointToRay(m.position.ReadValue()) : Camera.main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        lastRay = ray;

        // grab: left mouse with the pointer free, or G with the mouse locked
        bool wantGrab = free ? m != null && m.leftButton.isPressed : k.gKey.isPressed;
        if (wantGrab && grabbed == null && grabbedProp == null && Aim(ray, out RaycastHit hg))
        {
            var gp = HumanBody.PartOf(hg.collider);
            if (gp != null && gp.rb != null && !gp.gone) { grabbed = gp; grabLocal = gp.Local(hg.point); grabDist = hg.distance; }
            else if (gp == null && hg.rigidbody != null && !hg.rigidbody.isKinematic)
            { grabbedProp = hg.rigidbody; grabPropLocal = hg.rigidbody.transform.InverseTransformPoint(hg.point); grabDist = hg.distance; }
        }
        if (!wantGrab) { grabbed = null; grabbedProp = null; }
        if ((grabbed != null || grabbedProp != null) && m != null)
        {
            float sc = m.scroll.ReadValue().y;
            if (free && Mathf.Abs(sc) > 0.01f) grabDist = Mathf.Clamp(grabDist + Mathf.Sign(sc) * 0.25f, 0.5f, 20f);
        }

        // the test keys are timed on their own, so their damage (a big one-off) doesn't look like everyday Update cost
        bool testing = k.digit1Key.wasPressedThisFrame || k.digit2Key.wasPressedThisFrame || k.digit3Key.wasPressedThisFrame || k.digit4Key.wasPressedThisFrame;
        if (testing) TestKeys(k, ray);
        else Rest(k, ray);
    }

    void TestKeys(Keyboard k, Ray ray)
    {
        using var perf = PerfLog.Section("Test keys 1 to 4 (the damage they do)");
        if (k.digit1Key.wasPressedThisFrame) HumanDamage.Shoot(ray.origin + ray.direction * 0.05f, ray.direction, bulletEnergy);   // goes through him and into the next part
        if (k.digit2Key.wasPressedThisFrame && Aim(ray, out RaycastHit h2))
        {
            var p = HumanBody.PartOf(h2.collider);
            if (p != null) HumanDamage.Blast(p, h2.point, ray.direction, 1.6f);   // on him: blows a chunk out
            else HumanDamage.Explode(h2.point, 3f, 2f);
        }
        if (k.digit3Key.wasPressedThisFrame && Aim(ray, out RaycastHit h3))
        {
            var p = HumanBody.PartOf(h3.collider); if (p != null) HumanDamage.Slash(p, h3.point, ray.direction);
        }
        if (k.digit4Key.wasPressedThisFrame && Aim(ray, out RaycastHit h4))
        {
            var p = HumanBody.PartOf(h4.collider); if (p != null) HumanDamage.Punch(p, h4.point, ray.direction, 2.5f);
        }
    }

    void Rest(Keyboard k, Ray ray)
    {
        // 7: a practice dummy where you're aiming (someone to try your powers on). Up to three; R clears them.
        bool locked = Prologue.LocksSandbox;   // the prologue: no spawn keys
        if (k.digit7Key.wasPressedThisFrame && !locked)
        {
            Vector3 at = Aim(ray, out RaycastHit h7) ? h7.point : ray.origin + ray.direction * 4f;
            SpawnDummy(new Vector3(at.x, (VoxelTerrain.Main != null ? at.y : Mathf.Max(at.y, 0f)) + 0.05f, at.z));
        }
        // 9: the next blueprint (Resources/Blueprints) built where you're aiming, facing you
        if (k.digit9Key.wasPressedThisFrame && !locked)
        {
            Vector3 at = Aim(ray, out RaycastHit h9) ? h9.point : ray.origin + ray.direction * 8f;
            blueprintLog = VoxelBlueprint.PlaceNext(at, ray.direction);
        }
        if (k.digit5Key.wasPressedThisFrame)
        {
            Vector3 d = ray.direction; d.y = 0f; d.Normalize();
            foreach (var p in human.parts) if (!p.severed) { CorpseFreeze.Wake(p.rb); p.rb.AddForce((d + Vector3.up * 0.3f) * shoveStrength, ForceMode.VelocityChange); }
            human.GetComponent<HumanHealth>().KnockedDown?.Invoke();
        }
    }

    // pulls the grabbed point toward where the pointer is, like a hand on a spring. Too hard a pull for his weight
    // and it can't lift him; let go mid-swing and he flies.
    void FixedUpdate()
    {
        using var perf = PerfLog.Time(this, "FixedUpdate");
        if (grabbedProp != null)
        {
            // something loose: the same spring, its own weight
            Vector3 pa = grabbedProp.transform.TransformPoint(grabPropLocal);
            Vector3 pt = lastRay.origin + lastRay.direction * grabDist;
            Vector3 pv = grabbedProp.GetPointVelocity(pa);
            Vector3 PF = ((pt - pa) * grabSpring - pv * grabDamping) * grabbedProp.mass;
            CorpseFreeze.Wake(grabbedProp);
            grabbedProp.AddForceAtPosition(Vector3.ClampMagnitude(PF, grabbedProp.mass * -Physics.gravity.y * grabStrength), pa);
        }
        if (grabbed == null || human == null) return;
        if (grabbed.rb == null || grabbed.gone) { grabbed = null; return; }
        Vector3 at = grabbed.World(grabLocal);
        Vector3 target = lastRay.origin + lastRay.direction * grabDist;
        Vector3 v = grabbed.rb.GetPointVelocity(at);
        float mass = grabbed.severed ? LimbMass(grabbed) : human.TotalMass;
        Vector3 F = ((target - at) * grabSpring - v * grabDamping) * mass;
        F = Vector3.ClampMagnitude(F, mass * -Physics.gravity.y * grabStrength);
        CorpseFreeze.Wake(grabbed.rb);
        grabbed.rb.AddForceAtPosition(F, at);
    }

    // mass of a cut-off piece (the part and everything still attached below it)
    static float LimbMass(BonePart p) { float m = p.mass; foreach (var c in p.children) m += LimbMass(c); return m; }


    bool Aim(Ray ray, out RaycastHit hit)
    {
        CollisionBubbles.Ray(ray.origin, ray.direction, 100f);
        var hits = Physics.RaycastAll(ray, 100f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var h in hits) { var p = HumanBody.PartOf(h.collider); if (p != null && p.gone) continue; hit = h; return true; }
        hit = default; return false;
    }

    void OnGUI()
    {

        using var perf = PerfLog.Time(this, "OnGUI");
        if (black == null) { black = new Texture2D(1, 1); black.SetPixel(0, 0, Color.white); black.Apply(); }
        if (style == null) { style = new GUIStyle(GUI.skin.label) { fontSize = 14 }; style.normal.textColor = Color.white; }
        var health = human != null ? human.GetComponent<HumanHealth>() : null;
        var motion = human != null ? human.GetComponent<HumanMotion>() : null;

        GUI.color = Color.white;
        if (Cursor.lockState == CursorLockMode.Locked) GUI.DrawTexture(new Rect(Screen.width / 2 - 2, Screen.height / 2 - 2, 4, 4), black);
        if (grabbed != null && grabbed.t != null && Camera.main != null)   // (the part may have been blown off and gone)
        {
            Vector3 sp = Camera.main.WorldToScreenPoint(grabbed.World(grabLocal));
            if (sp.z > 0f) { GUI.color = new Color(1f, 0.85f, 0.2f); GUI.DrawTexture(new Rect(sp.x - 4, Screen.height - sp.y - 4, 8, 8), black); GUI.color = Color.white; }
        }

        if (HumanXRay.View != 0)
        {
            string v = "F3  showing: " + HumanXRay.Names[HumanXRay.View] + "   (F3 again for " + HumanXRay.Names[(HumanXRay.View + 1) % 3] + ")";
            GUI.color = new Color(0, 0, 0, 0.45f); GUI.DrawTexture(new Rect(Screen.width - 380, 8, 372, 26), black);
            GUI.color = Color.white; GUI.Label(new Rect(Screen.width - 372, 12, 372, 24), v, style);
        }
        if (!showText || health == null) return;
        bool free = Cursor.lockState != CursorLockMode.Locked;
        // the text is put together 5 times a second, not every time OnGUI runs (two or three times a frame): building
        // it made a lot of garbage
        if (hud != null && Time.unscaledTime < hudT) { DrawHud(hud); return; }
        hudT = Time.unscaledTime + 0.2f;
        string s = "WASD move   Shift sprint   Ctrl crouch   Space jump   mouse camera   scroll zoom   hold LMB/RMB his hands reach   Q limp\n"
                 + (free ? "MOUSE FREE: hold RMB to swing the camera, point at him or something loose and hold LMB to grab and drag   Tab: lock the mouse\n"
                         : "Tab: free the mouse to point and grab   (or hold G to grab what's under the dot)\n")
                 + "1 shoot   2 explosion   3 cut off   4 punch   5 shove   R respawn   F1 hide   F9 performance report\n"
                 + (Prologue.LocksSandbox ? "PROLOGUE: spawn keys and the power menu are off (untick Prologue on HumanSandbox to get them back)   K play a clip   J mocap moves on/off\n"
                    : "T power tree   O +1 upgrade point (testing)   F4 change power (testing)   7 practice dummy   K play a clip (Shift+K next clip)   J mocap moves on/off\n")
                 + "9 build a blueprint   Prologue: F6 show its clock   F7 +30 s on the clock   F8 restart Scene 1\n"
                 + (blueprintLog.Length > 0 ? blueprintLog + "\n" : "") + "\n"
                 + Build + (makeWorld ? (city ? "   city " + citySeed : "   world " + worldSeed) : "") + "   F3 layers (skin, muscle, skeleton)\n"
                 + (motion != null ? $"{motion.state}   speed {motion.Speed:0.0} m/s   stamina {health.Stamina * 100f:0}%\n" : "")
                 + (motion != null ? $"feet: support {motion.SupportNow:0.00}   stepping {(motion.GaitWalking ? "yes" : "no")}   swing {(motion.SwingSide < 0 ? "L" : "R")} {motion.GaitT:0.00}   off target L {motion.FootError(-1):0.00} m  R {motion.FootError(1):0.00} m\n" : "")
                 + health.Report();
        hud = s; hudLines = 1; foreach (char ch in s) if (ch == '\n') hudLines++;
        DrawHud(s);
    }
    string hud; float hudT; int hudLines;
    string blueprintLog = "";
    void DrawHud(string s)
    {
        GUI.color = new Color(0, 0, 0, 0.45f);
        GUI.DrawTexture(new Rect(8, 8, 560, 20 + 17 * hudLines), black);
        GUI.color = Color.white;
        GUI.Label(new Rect(16, 12, 560, 1000), s, style);
    }
}
