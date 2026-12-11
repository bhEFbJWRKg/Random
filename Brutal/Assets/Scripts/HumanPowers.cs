// Superpowers, Clone Drone style: at the start you choose one power, then you unlock its tree one small upgrade at a
// time. T shows the tree (the game pauses while it's open). Each upgrade costs one upgrade point.
// For now P gives you a point (for testing): later, winning a round will. F4 lets you choose again (testing): your
// upgrades are cleared and their points given back.
// HumanSandbox puts this on its own object, so your powers stay when you respawn (R).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class HumanPowers : MonoBehaviour
{
    // the upgrades (the ids the rest of the game asks about)
    public const string Regen = "regen",
        Stronger1 = "stronger1", Stronger2 = "stronger2", Stronger3 = "stronger3", Wider1 = "wider1", Wider2 = "wider2",
        Better1 = "better1", Better2 = "better2", Better3 = "better3", Profound1 = "profound1", Profound2 = "profound2",
        Primal = "primal";
    public const string Elastic = "elastic",
        Reach1 = "reach1", Reach2 = "reach2", Reach3 = "reach3", Sling1 = "sling1", Sling2 = "sling2",
        Bounce1 = "bounce1", Bounce2 = "bounce2", Bounce3 = "bounce3", Wrap1 = "wrap1", Wrap2 = "wrap2", Titan = "titan";

    // what the unlocked upgrades add up to (HumanRegen reads these)
    public float ToughCap => Has(Stronger3) ? 25f : Has(Stronger2) ? 10f : Has(Stronger1) ? 4f : 1f;   // how tough it can make him
    public bool ToughensAll => Has(Stronger2);                                                     // past level I: muscle and bone too, not just skin
    public float WiderRadius => Has(Wider2) ? 0.05f : Has(Wider1) ? 0.025f : 0f;                  // metres round what it heals that toughens too
    public float Speed => Has(Better3) ? 3.5f : Has(Better2) ? 2f : 1f;                            // how fast everything heals
    // how deep it can heal: 0 skin, 1 muscle near the surface, 3 deep muscle and bone, 4 everything (and lost limbs)
    public int Depth => Has(Profound2) ? 4 : Has(Profound1) ? 3 : Has(Better1) ? 1 : 0;
    public bool RegrowLimbs => Has(Profound2);
    public bool PrimalLimbs => Has(Primal);
    // Stronger turns his blood into a fluid that hardens fast. Its level picks the colour of both his blood and the armour
    // it hardens into (one palette, the shader uses the same one): 0 none (red blood), I cement, II dark cement,
    // III obsidian, Primal darker obsidian (and shinier)
    public const float ShadeI = 0.25f, ShadeII = 0.5f, ShadeIII = 0.75f, ShadePrimal = 1f;
    public float FluidShade => Has(Primal) ? ShadePrimal : Has(Stronger3) ? ShadeIII : Has(Stronger2) ? ShadeII : Has(Stronger1) ? ShadeI : 0f;
    public static readonly Color Cement = new Color(0.62f, 0.62f, 0.6f), DarkCement = new Color(0.32f, 0.32f, 0.31f),
        Obsidian = new Color(0.07f, 0.07f, 0.085f), PrimalBlack = new Color(0.025f, 0.025f, 0.032f);
    public static Color FluidColour(float shade)
    {
        Color c = shade <= ShadeII ? Color.Lerp(Cement, DarkCement, Mathf.InverseLerp(ShadeI, ShadeII, shade))
                : shade <= ShadeIII ? Color.Lerp(DarkCement, Obsidian, Mathf.InverseLerp(ShadeII, ShadeIII, shade))
                : Color.Lerp(Obsidian, PrimalBlack, Mathf.InverseLerp(ShadeIII, ShadePrimal, shade));
        c.a = 1f;
        return c;
    }
    float shownFluid = -1f;
    // the blood everywhere (drops, the floor, on him) takes the fluid's colour
    void ShowFluid()
    {
        float f = Chosen == "" ? 0f : FluidShade;
        if (f == shownFluid) return;
        shownFluid = f;
        Shader.SetGlobalFloat("_HL_FluidOn", f > 0f ? 1f : 0f);
        if (f > 0f)
        {
            // the same colour as the armour it turns into; where it pools thick it's only a touch darker
            Color a = FluidColour(f), b = a * 0.85f; b.a = 1f;
            Shader.SetGlobalColor("_HL_FluidA", a);
            Shader.SetGlobalColor("_HL_FluidB", b);
            Shader.SetGlobalFloat("_HL_FluidShade", f);
            BloodFX.DropColour = a;
        }
        else BloodFX.DropColour = BloodFX.Fresh;
    }

    [Tooltip("Upgrade points to spend in the tree")] public int points = 0;
    [Tooltip("Lets O give you an upgrade point (for testing)")] public bool cheatKey = true;

    public static HumanPowers Instance { get; private set; }
    public static bool MenuOpen => (Instance != null && Instance.open != Menu.None) || GameSettings.IsOpen || BiomeAtlas.IsOpen;   // (the graphics settings and the biome atlas pause the game too)
    public static int ClosedFrame = -1;          // the frame a menu closed (so its key doesn't also do something else)
    public string Chosen { get; private set; } = "";

    class Node
    {
        public string id, name, desc; public string[] needs; public Vector2 pos; public bool unlocked;
        public Node(string i, string n, string d, Vector2 p, params string[] req) { id = i; name = n; desc = d; pos = p; needs = req; }
    }
    class Power { public string id, name, blurb, keys = ""; public Color colour; public readonly List<Node> nodes = new List<Node>(); }
    readonly List<Power> powers = new List<Power>();
    Power current;                                    // the one you chose
    List<Node> nodes => current != null ? current.nodes : powers[0].nodes;
    enum Menu { None, Choose, Tree }
    Menu open;
    float savedScale = 1f; bool savedLocked = true;
    GUIStyle titleStyle, nameStyle, bodyStyle, smallStyle, centreStyle, tipName, tipBody, cardName, cardBody;
    Texture2D white;

    // ---------------------------------------------------------------- the tree
    // pos: x across (0 = middle), y up the tree (0 = the bottom). The power sits at the bottom, upgrades grow up.
    // Stronger and Wider (armour) branch off to the left, Better and Profound (speed and depth) to the right, and
    // Primal sits on top, joining the two sides.
    void BuildTree()
    {
        powers.Clear();
        var regen = new Power { id = Regen, name = "Regeneration", colour = new Color(0.45f, 0.95f, 0.55f),
            blurb = "Your body puts itself back together. Starts with bruises and skin-deep cuts; upgrades turn your blood into armour, heal faster and deeper, and regrow limbs." };
        powers.Add(regen);
        var nodes = regen.nodes;
        nodes.Add(new Node(Regen, "Regeneration",
            "Your body puts itself back together, starting 1.5 seconds after the last hit. Bruises fade, dents pop back out and skin-deep cuts and grazes close up. Blood on you soaks back in so you can watch it heal, and limbs you lose disappear once you look away from them (with Stronger, they melt into goo). Only the skin: anything deeper stays open.",
            new Vector2(0f, 0f)));

        nodes.Add(new Node(Stronger1, "Stronger I",
            "Your blood becomes a grey fluid that hardens fast and strong. What you regenerate comes back as armour, up to 4x tougher: cuts and bullets go a quarter as deep and hurt a quarter as much there. It hardens as light grey cement. Skin only, and bruises just heal (they never make armour).",
            new Vector2(-1.5f, 1f), Regen));
        nodes.Add(new Node(Stronger2, "Stronger II",
            "Armour up to 10x, and now everything you regenerate toughens, muscle and bone included. Your blood and armour turn dark grey.",
            new Vector2(-2f, 2f), Stronger1));
        nodes.Add(new Node(Stronger3, "Stronger III",
            "Armour up to 25x. Your blood runs black and hardens into glassy obsidian. Bullets barely scratch it. Scraping along the ground, hardened armour throws sparks (more the harder it is).",
            new Vector2(-2f, 3f), Stronger2));
        nodes.Add(new Node(Wider1, "Wider I",
            "When you regenerate stronger, the armour spreads past the wound: about 2.5 cm all round what healed toughens too.",
            new Vector2(-1f, 2f), Stronger1));
        nodes.Add(new Node(Wider2, "Wider II",
            "The armour spreads about 5 cm round every wound that heals. A few hits and whole patches of you turn to stone.",
            new Vector2(-1f, 3f), Wider1));

        nodes.Add(new Node(Better1, "Better I",
            "Regenerate muscle too: wounds into the muscle under the skin grow back, slower than skin (deep muscle and bone still need Profound).",
            new Vector2(1.5f, 1f), Regen));
        nodes.Add(new Node(Better2, "Better II",
            "Everything regenerates 2x faster: skin, muscle, bone, bruises, the lot.",
            new Vector2(1f, 2f), Better1));
        nodes.Add(new Node(Better3, "Better III",
            "Everything regenerates 3.5x faster. Wounds close almost as fast as they open.",
            new Vector2(1f, 3f), Better2));
        nodes.Add(new Node(Profound1, "Profound I",
            "Regenerate deep: deep muscle and bone grow back, and broken bones mend.",
            new Vector2(2f, 2f), Better1));
        nodes.Add(new Node(Profound2, "Profound II",
            "No limits. Lost limbs slowly grow back out of the stump (as cement or obsidian if you have Stronger), limbs broken off part way regrow past the break, nothing is too deep.",
            new Vector2(2f, 3f), Profound1));

        nodes.Add(new Node(Primal, "Primal Regeneration",
            "Your fluid goes blacker and glassier than obsidian, and it overfills: what heals bulks out a little thicker than before. Limbs you regrow come back at full armour, 25x tough, solid Primal stone from the stump to the fingertips.",
            new Vector2(0f, 4f), Stronger3, Profound2));

        // ---- Elastic: Reach and Slingshot on the left, Bounce and Wrap on the right, Rubber Titan on top
        var el = new Power { id = Elastic, name = "Elastic", colour = new Color(1f, 0.55f, 0.85f),
            blurb = "Your body stretches like rubber. Shoot your arms out to grab and punch from far away, fling yourself about, and bounce off everything." };
        powers.Add(el);
        nodes = el.nodes;
        nodes.Add(new Node(Elastic, "Elastic",
            "Your arms stretch. Hold a mouse button to reach and that hand shoots out up to 3 m to where you aim, grabs whatever it touches, and snaps back when you let go. F throws a rubber punch: your fist flies out and back.",
            new Vector2(0f, 0f)));
        nodes.Add(new Node(Reach1, "Reach I", "Your arms stretch up to 5 m.", new Vector2(-1.5f, 1f), Elastic));
        nodes.Add(new Node(Reach2, "Reach II", "Up to 8 m. Holding on to something pulls it in towards you.", new Vector2(-2f, 2f), Reach1));
        nodes.Add(new Node(Reach3, "Reach III", "Up to 12 m, and your hands can grab walls, pillars and ledges: hold on and you're pulled in, so you can swing about the arena.", new Vector2(-2f, 3f), Reach2));
        nodes.Add(new Node(Sling1, "Slingshot I", "Hold E to stretch back, let go to fire yourself where you aim. The longer you hold, the further you fly.", new Vector2(-1f, 2f), Reach1));
        nodes.Add(new Node(Sling2, "Slingshot II", "Holding something with a hand? E flings it instead: loose limbs, people.", new Vector2(-1f, 3f), Sling1));
        nodes.Add(new Node(Bounce1, "Bounce I", "No more fall damage: you land like a rubber ball and bounce off the ground and walls.", new Vector2(1.5f, 1f), Elastic));
        nodes.Add(new Node(Bounce2, "Bounce II", "Punches, blasts and knocks do half the damage: your rubber body soaks them up.", new Vector2(1f, 2f), Bounce1));
        nodes.Add(new Node(Bounce3, "Bounce III", "Bullets bounce off you and fly off somewhere else.", new Vector2(1f, 3f), Bounce2));
        nodes.Add(new Node(Wrap1, "Wrap I", "Grab anything that can move (people, loose limbs) and you can yank it about: sweep your aim to swing it on the end of your arm, let go mid-swing to throw it. Your grip can't be broken. 7.5 s rest after a throw.", new Vector2(2f, 2f), Bounce1));
        nodes.Add(new Node(Wrap2, "Wrap II", "Yanking is twice as strong: a faster swing and a harder throw. Holding on to a wall, Z rips a chunk out of it to swing and throw (only when the throw is ready; it uses it up).", new Vector2(2f, 3f), Wrap1));
        nodes.Add(new Node(Titan, "Rubber Titan", "Press X to balloon out for 10 seconds: your arms reach half as far again and every punch launches what it hits. 20 second cooldown.", new Vector2(0f, 4f), Reach3, Bounce3));
        regen.keys = "heals by itself"; el.keys = "LMB/RMB stretch and grab   F rubber punch   E slingshot   X Rubber Titan";

        HumanPowerTrees.AddAll(this);   // every other power
    }

    // a power with the usual tree shape (HumanPowerTrees). n = name, description pairs in the order: the power, its left
    // branch (3), the left side branch (2), the right branch (3), the right side branch (2), the top.
    public void Define(string id, string name, Color colour, string blurb, string keys, string[] n)
    {
        var pw = new Power { id = id, name = name, colour = colour, blurb = blurb, keys = keys };
        string[] ids = { id, id + ".a1", id + ".a2", id + ".a3", id + ".as1", id + ".as2", id + ".b1", id + ".b2", id + ".b3", id + ".bs1", id + ".bs2", id + ".cap" };
        Vector2[] pos = { new Vector2(0f, 0f), new Vector2(-1.5f, 1f), new Vector2(-2f, 2f), new Vector2(-2f, 3f), new Vector2(-1f, 2f), new Vector2(-1f, 3f),
                          new Vector2(1.5f, 1f), new Vector2(1f, 2f), new Vector2(1f, 3f), new Vector2(2f, 2f), new Vector2(2f, 3f), new Vector2(0f, 4f) };
        string[][] req = { new string[0], new[] { ids[0] }, new[] { ids[1] }, new[] { ids[2] }, new[] { ids[1] }, new[] { ids[4] },
                           new[] { ids[0] }, new[] { ids[6] }, new[] { ids[7] }, new[] { ids[6] }, new[] { ids[9] }, new[] { ids[3], ids[8] } };
        for (int i = 0; i < 12; i++) pw.nodes.Add(new Node(ids[i], n[i * 2], n[i * 2 + 1], pos[i], req[i]));
        powers.Add(pw);
    }
    public string Keys => current != null ? current.keys : "";

    // what Elastic's unlocked upgrades add up to (HumanElastic reads these)
    public float ReachDistance => !Has(Elastic) ? 0f : Has(Reach3) ? 12f : Has(Reach2) ? 8f : Has(Reach1) ? 5f : 3f;
    public bool PullIn => Has(Reach2);
    public bool GrabWalls => Has(Reach3);
    public int BounceLevel => Has(Bounce3) ? 3 : Has(Bounce2) ? 2 : Has(Bounce1) ? 1 : 0;

    public bool Has(string id) { foreach (var pw in powers) foreach (var n in pw.nodes) if (n.id == id) return n.unlocked; return false; }
    public string PowerName => current != null ? current.name : "";

    void Choose(Power pw)
    {
        PowerBehaviour.WakeAll();   // the power scripts that were switched off (not chosen) check again
        // choosing again (F4): clear what you had and give the points back
        foreach (var o in powers) foreach (var n in o.nodes) { if (n.unlocked && n.needs.Length > 0) points++; n.unlocked = false; }
        current = pw; Chosen = pw.id; pw.nodes[0].unlocked = true;
        Close();
    }

    bool CanUnlock(Node n)
    {
        if (n.unlocked || points <= 0) return false;
        foreach (var r in n.needs) if (!Has(r)) return false;
        return true;
    }

    void Unlock(Node n) { if (!CanUnlock(n)) return; points--; n.unlocked = true; }

    // ---------------------------------------------------------------- opening and closing (the game pauses)
    void Awake() { Instance = this; BuildTree(); }
    void OnDestroy()
    {
        if (Instance != this) return;
        if (open != Menu.None) Time.timeScale = savedScale;
        Instance = null;
        Shader.SetGlobalFloat("_HL_FluidOn", 0f);
        BloodFX.DropColour = BloodFX.Fresh;
    }

    // (in the prologue he has no power he knows of: no picking one, no tree, plain punches)
    void Start() { if (Chosen == "" && !Prologue.LocksSandbox) Open(Menu.Choose); }

    void Open(Menu m)
    {
        if (open == Menu.None)
        {
            savedScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            savedLocked = m == Menu.Choose || Cursor.lockState == CursorLockMode.Locked;   // after choosing, straight into the game
        }
        open = m;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
    }

    void Close()
    {
        open = Menu.None;
        Time.timeScale = savedScale;
        Cursor.lockState = savedLocked ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !savedLocked;
        ClosedFrame = Time.frameCount;
    }

    void Update()
    {
        ShowFluid();
        var k = Keyboard.current; if (k == null) return;
        if (Prologue.LocksSandbox) return;   // the prologue: the power menu, tree and test points are off
        if (cheatKey && k.oKey.wasPressedThisFrame) points++;
        if (open == Menu.None && !GameSettings.IsOpen)
        {
            if (k.tKey.wasPressedThisFrame && Chosen != "" && ClosedFrame != Time.frameCount) Open(Menu.Tree);
            if (k.f4Key.wasPressedThisFrame) Open(Menu.Choose);
        }
        else if (open == Menu.Choose && Chosen != "" && k.escapeKey.wasPressedThisFrame) Close();
        else if (open == Menu.Tree && (k.tKey.wasPressedThisFrame || k.escapeKey.wasPressedThisFrame)) Close();
        if (open != Menu.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
    }

    // ---------------------------------------------------------------- drawing
    const float H = 900f;        // everything is laid out on a screen 900 tall, then scaled to the real one
    float W;

    void Styles()
    {
        if (white != null) return;
        white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply();
        titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        nameStyle = new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter, wordWrap = true };
        bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.UpperCenter, wordWrap = true };
        smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.UpperLeft };
        centreStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        tipName = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft, wordWrap = true };
        tipBody = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.UpperLeft, wordWrap = true };
        cardName = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter, wordWrap = true };
        cardBody = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.UpperCenter, wordWrap = true };
        foreach (var st in new[] { titleStyle, nameStyle, bodyStyle, smallStyle, centreStyle, tipName, tipBody, cardName, cardBody }) st.normal.textColor = Color.white;
    }

    void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, white); GUI.color = Color.white; }
    void Frame(Rect r, Color c, float w)
    {
        Fill(new Rect(r.x, r.y, r.width, w), c); Fill(new Rect(r.x, r.yMax - w, r.width, w), c);
        Fill(new Rect(r.x, r.y, w, r.height), c); Fill(new Rect(r.xMax - w, r.y, w, r.height), c);
    }

    void OnGUI()
    {
        Styles();
        float s = Screen.height / H;
        W = Screen.width / s;
        var keep = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        if (open == Menu.None) Hint();
        else
        {
            Fill(new Rect(0, 0, W, H), new Color(0.03f, 0.03f, 0.05f, 0.82f));
            if (open == Menu.Choose) ChooseScreen(); else TreeScreen();
        }
        GUI.matrix = keep;
    }

    void Hint()
    {
        if (Chosen == "") return;
        string t = (points > 0 ? $"T  power tree   ({points} upgrade point{(points > 1 ? "s" : "")} to spend)" : "T  power tree") + "   F4 change power";
        Fill(new Rect(10, H - 40, 470, 30), new Color(0f, 0f, 0f, 0.45f));
        GUI.color = points > 0 ? new Color(1f, 0.85f, 0.3f) : Color.white;
        GUI.Label(new Rect(20, H - 35, 460, 26), t, smallStyle);
        GUI.color = Color.white;
    }

    void ChooseScreen()
    {
        GUI.Label(new Rect(0, 30, W, 50), "CHOOSE YOUR POWER", titleStyle);
        GUI.Label(new Rect(0, 78, W, 30), Chosen == "" ? "You'll unlock the rest of its tree one upgrade at a time." : "Choosing again clears your upgrades and gives the points back.   Esc: keep what you have", centreStyle);
        // a grid of cards, as many across as fit
        float gap = 12f, cw = 196f;
        int cols = Mathf.Max(4, Mathf.FloorToInt((W - 60f + gap) / (cw + gap)));
        int rows = (powers.Count + cols - 1) / cols;
        float ch = Mathf.Min(150f, (H - 250f) / rows - gap);
        float x0 = W / 2f - (cols * cw + (cols - 1) * gap) / 2f, y0 = 120f;
        Power hover = null;
        for (int i = 0; i < powers.Count; i++)
        {
            var pw = powers[i];
            Rect a = new Rect(x0 + (i % cols) * (cw + gap), y0 + (i / cols) * (ch + gap), cw, ch);
            bool over = a.Contains(Event.current.mousePosition), mine = pw == current;
            if (over) hover = pw;
            Fill(a, new Color(pw.colour.r * 0.2f, pw.colour.g * 0.2f, pw.colour.b * 0.2f, 0.95f) * (over ? 1.6f : 1f));
            Frame(a, pw.colour, over || mine ? 4f : 2f);
            GUI.Label(new Rect(a.x + 8, a.y + 10, cw - 16, 28), pw.name.ToUpper(), cardName);
            GUI.Label(new Rect(a.x + 10, a.y + 38, cw - 20, ch - 60), pw.blurb, cardBody);
            if (mine) { GUI.color = pw.colour; GUI.Label(new Rect(a.x, a.yMax - 24, cw, 20), "your power", cardBody); GUI.color = Color.white; }
            if (GUI.Button(a, GUIContent.none, GUIStyle.none)) Choose(pw);
        }
        // what the one under the mouse does
        if (hover != null)
        {
            Rect r = new Rect(60, H - 110, W - 120, 90);
            Fill(r, new Color(0.05f, 0.05f, 0.07f, 0.97f)); Frame(r, hover.colour, 2f);
            GUI.Label(new Rect(r.x + 16, r.y + 8, r.width - 32, 26), hover.name, tipName);
            GUI.Label(new Rect(r.x + 16, r.y + 34, r.width - 32, 24), hover.blurb, tipBody);
            GUI.color = new Color(1f, 0.85f, 0.4f);
            GUI.Label(new Rect(r.x + 16, r.y + 58, r.width - 32, 24), "Keys: " + hover.keys, tipBody);
            GUI.color = Color.white;
        }
    }

    void TreeScreen()
    {
        GUI.Label(new Rect(30, 20, 400, 50), PowerName.ToUpper(), titleStyle);
        GUI.color = new Color(1f, 0.85f, 0.4f);
        GUI.Label(new Rect(0, 72, W, 26), "Keys: " + Keys, centreStyle);
        GUI.color = Color.white;
        GUI.color = points > 0 ? new Color(1f, 0.85f, 0.3f) : Color.white;
        GUI.Label(new Rect(W - 430, 30, 400, 30), $"Upgrade points: {points}" + (cheatKey ? "   (O: +1, testing)" : ""), centreStyle);
        GUI.color = Color.white;

        // where each node goes on screen
        float nw = 180f, nh = 64f, cx = W / 2f, baseY = 740f, stepY = 160f, stepX = 210f;
        Rect RectOf(Node n) => new Rect(cx + n.pos.x * stepX - nw / 2f, baseY - n.pos.y * stepY, nw, nh);

        // branches first (behind the boxes): up from the parent, across, up into the child
        foreach (var n in nodes)
            foreach (var r in n.needs)
            {
                var par = nodes.Find(x => x.id == r); if (par == null) continue;
                Rect a = RectOf(par), b = RectOf(n);
                float midY = (a.y + b.yMax) / 2f, w = 4f;
                Color c = n.unlocked ? new Color(0.45f, 0.95f, 0.55f) : par.unlocked ? new Color(0.8f, 0.8f, 0.8f, 0.7f) : new Color(0.4f, 0.4f, 0.45f, 0.6f);
                Fill(new Rect(a.center.x - w / 2f, midY, w, a.y - midY), c);
                Fill(new Rect(Mathf.Min(a.center.x, b.center.x) - w / 2f, midY - w / 2f, Mathf.Abs(a.center.x - b.center.x) + w, w), c);
                Fill(new Rect(b.center.x - w / 2f, b.yMax, w, midY - b.yMax), c);
            }

        Node hover = null; Rect hoverRect = default;
        foreach (var n in nodes)
        {
            Rect r = RectOf(n);
            bool can = CanUnlock(n), over = r.Contains(Event.current.mousePosition);
            if (over) { hover = n; hoverRect = r; }
            bool primal = n.needs.Length > 1;   // the final upgrade
            Color bg = n.unlocked ? new Color(0.12f, 0.24f, 0.15f, 0.97f) : can ? new Color(0.25f, 0.21f, 0.08f, 0.97f) : new Color(0.11f, 0.11f, 0.13f, 0.95f);
            Color edge = n.unlocked ? new Color(0.45f, 0.95f, 0.55f) : can ? new Color(1f, 0.82f, 0.3f) : primal ? new Color(0.6f, 0.45f, 0.85f) : new Color(0.38f, 0.38f, 0.42f);
            if (over) bg *= 1.35f;
            Fill(r, bg); Frame(r, edge, over ? 4f : 2f);
            GUI.color = n.unlocked || can ? Color.white : new Color(1f, 1f, 1f, 0.6f);
            GUI.Label(new Rect(r.x + 6, r.y + 9, nw - 12, 26), n.name, nameStyle);
            string status = n.unlocked ? "UNLOCKED" : can ? "Click: 1 point" : "Locked";
            GUI.color = n.unlocked ? new Color(0.45f, 0.95f, 0.55f) : can ? new Color(1f, 0.82f, 0.3f) : new Color(0.7f, 0.7f, 0.75f);
            GUI.Label(new Rect(r.x, r.yMax - 28, nw, 22), status, centreStyle);
            GUI.color = Color.white;
            if (can && GUI.Button(r, GUIContent.none, GUIStyle.none)) Unlock(n);
        }
        if (hover != null) Tooltip(hover, hoverRect);

        GUI.Label(new Rect(0, H - 45, W, 30), "Hover over an upgrade to see what it does.   T or Esc to close", centreStyle);
    }

    // what an upgrade does, next to the mouse
    void Tooltip(Node n, Rect over)
    {
        float tw = 340f;
        string need = "";
        if (!n.unlocked)
        {
            var missing = new List<string>();
            foreach (var req in n.needs) if (!Has(req)) missing.Add(nodes.Find(x => x.id == req).name);
            need = missing.Count > 0 ? "Needs " + string.Join(" and ", missing) + " first." : points > 0 ? "Click to unlock (1 upgrade point)." : "Needs 1 upgrade point.";
        }
        float th = 52f + tipBody.CalcHeight(new GUIContent(n.desc), tw - 24f) + (need != "" ? 34f : 8f);
        Vector2 m = Event.current.mousePosition;
        float x = m.x + 18f, y = m.y + 14f;
        if (x + tw > W - 10f) x = m.x - tw - 18f;
        if (y + th > H - 10f) y = H - 10f - th;
        Rect r = new Rect(x, y, tw, th);
        Fill(r, new Color(0.05f, 0.05f, 0.07f, 0.97f));
        Frame(r, n.unlocked ? new Color(0.45f, 0.95f, 0.55f) : new Color(0.75f, 0.75f, 0.8f), 2f);
        GUI.Label(new Rect(x + 12, y + 10, tw - 24, 26), n.name, tipName);
        float bh = tipBody.CalcHeight(new GUIContent(n.desc), tw - 24f);
        GUI.Label(new Rect(x + 12, y + 40, tw - 24, bh), n.desc, tipBody);
        if (need != "")
        {
            GUI.color = new Color(1f, 0.82f, 0.3f);
            GUI.Label(new Rect(x + 12, y + 46 + bh, tw - 24, 24), need, tipBody);
            GUI.color = Color.white;
        }
    }
}
