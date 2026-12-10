using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// The stickman's skills. Added automatically by StickmanController, or add it to the Player yourself.
// Every skill has 10 levels and gets better by DOING it: sprint to get faster, keep trying tic tacs
// against a wall until they start working, take falls to toughen your bones, and so on.
//
// Debug Mode: tick it, then each skill uses its own checkbox and slider instead of what you've earned.
// Right-click the component (or use its three-dot menu) for Max All, Reset All, Turn All On, Turn All Off.
// In the Game view, press K to show the skills panel.
public class Skills : MonoBehaviour
{
    public enum Id
    {
        TicTac, SafetyRoll,                                     // Parkour
        Sprinting, Jumping, Endurance,                          // Athletics
        Toughness, Clotting, IronBones, PainTolerance, HardHead, // Survival
        Balance, CatchYourself, QuickRecovery, KipUp,           // Reflexes
    }

    [System.Serializable]
    public class Skill
    {
        [Tooltip("Debug Mode only: is this skill on? Off = level 0")]
        public bool debugOn = true;
        [Tooltip("Debug Mode only: the level to use")]
        [Range(0, 10)] public int debugLevel = 10;
        [Tooltip("Earned by practicing. Set by the game while playing")]
        [Range(0, 10)] public int level;
        [Tooltip("Practice so far (experience). Every level needs more than the last")]
        public float practice;

        [System.NonSerialized] public string name, branch, what, howToTrain;
        [System.NonSerialized] public float perLevel;
    }

    [Header("Debug")]
    [Tooltip("On: every skill uses its Debug On checkbox and Debug Level instead of the level you've earned")]
    [SerializeField] private bool debugMode = false;
    [Tooltip("Multiplies how fast every skill is learned. Turn it up to test levelling")]
    [SerializeField, Range(0.1f, 50f)] private float learningSpeed = 1f;
    [Tooltip("Each level needs this many times more practice than the one before. 1.55 = level 10 takes about 140x the practice of level 1")]
    [SerializeField, Range(1f, 3f)] private float levelGrowth = 1.55f;
    [Tooltip("Print a message in the Console when a skill levels up")]
    [SerializeField] private bool logLevelUps = true;
    [Tooltip("Press K in the Game view to show the skills panel")]
    [SerializeField] private bool showPanel = false;

    [Header("Parkour")]
    [Tooltip("Push off a wall with one foot for a bit of extra height. Practice: jump into a wall and press jump again")]
    public Skill ticTac = new Skill();
    [Tooltip("Hold S (or Down) as you land from a height to roll out of it. Practice: land from heights while holding S")]
    public Skill safetyRoll = new Skill();

    [Header("Athletics")]
    [Tooltip("Top speed and how fast you build up to it. Practice: sprint")]
    public Skill sprinting = new Skill();
    [Tooltip("Jump height (55 cm untrained, 80 cm at level 10). Practice: jump")]
    public Skill jumping = new Skill();
    [Tooltip("More stamina and faster recovery. Practice: use stamina")]
    public Skill endurance = new Skill();

    [Header("Survival")]
    [Tooltip("Takes less damage from everything. Practice: get hurt and live")]
    public Skill toughness = new Skill();
    [Tooltip("Wounds bleed less and stop sooner. Practice: bleed")]
    public Skill clotting = new Skill();
    [Tooltip("Fewer broken bones, less fall damage. Practice: take hard landings and big hits")]
    public Skill ironBones = new Skill();
    [Tooltip("Shrugs off hits that would drop him. Practice: take hits")]
    public Skill painTolerance = new Skill();
    [Tooltip("Harder to knock out. Practice: take hits to the head")]
    public Skill hardHead = new Skill();

    [Header("Reflexes")]
    [Tooltip("Fights to stay on his feet after a hit. Practice: get staggered")]
    public Skill balance = new Skill();
    [Tooltip("Braces and reaches for the ground when going down. Practice: get knocked over")]
    public Skill catchYourself = new Skill();
    [Tooltip("Gets back up faster. Practice: get up")]
    public Skill quickRecovery = new Skill();
    [Tooltip("Springs up off his back. Practice: get up from lying on your back")]
    public Skill kipUp = new Skill();

    private readonly Dictionary<Id, Skill> all = new Dictionary<Id, Skill>();
    private GUIStyle style;
    public bool DebugMode => debugMode;

    private void Awake()
    {
        Define(Id.TicTac, ticTac, "Tic Tac", "Parkour", "Push off a wall for extra height", "jump into a wall, then press jump again", 25f);
        Define(Id.SafetyRoll, safetyRoll, "Safety Roll", "Parkour", "Roll out of hard landings (hold S)", "land from a height while holding S", 15f);
        Define(Id.Sprinting, sprinting, "Sprinting", "Athletics", "Top speed and build-up", "sprint", 90f);
        Define(Id.Jumping, jumping, "Jumping", "Athletics", "Jump height", "jump", 60f);
        Define(Id.Endurance, endurance, "Endurance", "Athletics", "Stamina and recovery", "use stamina", 150f);
        Define(Id.Toughness, toughness, "Toughness", "Survival", "Less damage", "get hurt", 150f);
        Define(Id.Clotting, clotting, "Clotting", "Survival", "Bleed less", "bleed", 40f);
        Define(Id.IronBones, ironBones, "Iron Bones", "Survival", "Fewer fractures, softer falls", "take hard landings and hits", 60f);
        Define(Id.PainTolerance, painTolerance, "Pain Tolerance", "Survival", "Stay up after hits", "take hits", 80f);
        Define(Id.HardHead, hardHead, "Hard Head", "Survival", "Resist knockouts", "take hits to the head", 40f);
        Define(Id.Balance, balance, "Balance", "Reflexes", "Stay on your feet", "get staggered", 20f);
        Define(Id.CatchYourself, catchYourself, "Catch Yourself", "Reflexes", "Brace when falling", "get knocked over", 15f);
        Define(Id.QuickRecovery, quickRecovery, "Quick Recovery", "Reflexes", "Get up faster", "get up", 20f);
        Define(Id.KipUp, kipUp, "Kip Up", "Reflexes", "Spring up off your back", "get up from your back", 15f);
    }

    private void Define(Id id, Skill s, string name, string branch, string what, string train, float perLevel)
    {
        s.name = name; s.branch = branch; s.what = what; s.howToTrain = train; s.perLevel = perLevel;
        s.level = LevelFor(s);
        all[id] = s;
    }

    // Total practice needed to reach a level: each level costs Level Growth times more than the last
    public float PracticeFor(Skill s, int level)
    {
        float total = 0f, step = s.perLevel;
        for (int i = 0; i < Mathf.Clamp(level, 0, 10); i++) { total += step; step *= levelGrowth; }
        return total;
    }

    private int LevelFor(Skill s)
    {
        int lvl = 0;
        while (lvl < 10 && s.practice >= PracticeFor(s, lvl + 1)) lvl++;
        return lvl;
    }

    // Set from the Skill Stats inspector (or anything else). In Debug Mode this sets the debug level instead
    public void SetLevel(Id id, int level)
    {
        Skill s = Get(id);
        if (s == null) return;
        level = Mathf.Clamp(level, 0, 10);
        if (debugMode) { s.debugLevel = level; return; }
        s.practice = PracticeFor(s, level);
        s.level = level;
    }

    public void SetPractice(Id id, float practice)
    {
        Skill s = Get(id);
        if (s == null) return;
        s.practice = Mathf.Clamp(practice, 0f, PracticeFor(s, 10));
        s.level = LevelFor(s);
    }

    public IEnumerable<Id> AllIds => all.Keys;

    // ================= Use these from other scripts =================
    public Skill Get(Id id) => all.TryGetValue(id, out Skill s) ? s : null;

    // 0..10
    public int Level(Id id)
    {
        Skill s = Get(id);
        if (s == null) return 0;
        if (debugMode) return s.debugOn ? s.debugLevel : 0;
        return s.level;
    }

    // 0..1, smooth: includes progress toward the next level, so skills improve gradually instead of in jumps
    public float Amount(Id id)
    {
        Skill s = Get(id);
        if (s == null) return 0f;
        if (debugMode) return s.debugOn ? s.debugLevel / 10f : 0f;
        if (s.level >= 10) return 1f;
        float from = PracticeFor(s, s.level), to = PracticeFor(s, s.level + 1);
        return (s.level + Mathf.Clamp01((s.practice - from) / Mathf.Max(0.001f, to - from))) / 10f;
    }

    // Doing the thing. Amount is roughly "one try" or "one second of it"
    public void Practice(Id id, float amount)
    {
        Skill s = Get(id);
        if (s == null || amount <= 0f || s.level >= 10) return;
        s.practice = Mathf.Min(PracticeFor(s, 10), s.practice + amount * learningSpeed);
        int lvl = LevelFor(s);
        if (lvl == s.level) return;
        s.level = lvl;
        if (logLevelUps) Debug.Log($"[Skills] {s.name} is now level {lvl}!" + (debugMode ? " (Debug Mode is on, so debug levels are being used)" : ""), this);
    }

    // ================= Debug menu =================
    [ContextMenu("Debug: Max All (level 10)")]
    private void MaxAll() { foreach (Skill s in Fields()) { s.debugOn = true; s.debugLevel = 10; } debugMode = true; }
    [ContextMenu("Debug: Reset All (level 0)")]
    private void ResetAll() { foreach (Skill s in Fields()) { s.debugLevel = 0; s.practice = 0f; s.level = 0; } }
    [ContextMenu("Debug: Turn All On")]
    private void AllOn() { foreach (Skill s in Fields()) s.debugOn = true; debugMode = true; }
    [ContextMenu("Debug: Turn All Off")]
    private void AllOff() { foreach (Skill s in Fields()) s.debugOn = false; debugMode = true; }

    private IEnumerable<Skill> Fields()
    {
        yield return ticTac; yield return safetyRoll; yield return sprinting; yield return jumping; yield return endurance;
        yield return toughness; yield return clotting; yield return ironBones; yield return painTolerance; yield return hardHead;
        yield return balance; yield return catchYourself; yield return quickRecovery; yield return kipUp;
    }

    // ================= On-screen panel (K) =================
    private void Update()
    {
        using var perf = PerfLog.Time(this, "Update");
        Keyboard kb = Keyboard.current;
        StickmanController owner = GetComponent<StickmanController>();
        if (owner != null && !owner.IsPlayer) return;             // only the player's skills get the K panel
        if (kb != null && kb.kKey.wasPressedThisFrame) showPanel = !showPanel;
    }

    private Vector2 scroll;

    private void OnGUI()
    {
        if (!showPanel) return;
        StickmanController owner = GetComponent<StickmanController>();
        if (owner != null && !owner.IsPlayer) return;
        if (style == null) style = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true };
        const float row = 19f, w = 420f;
        int rows = all.Count + 4 + 1;                            // skills, branch titles, header
        float contentH = rows * row + 10f;
        Rect box = new Rect(10, 250, w, Mathf.Min(contentH + 30f, Screen.height - 260f));
        GUI.Box(box, GUIContent.none);
        GUI.Label(new Rect(box.x + 10, box.y + 5, w, row),
            (debugMode ? "<b>SKILLS</b>  <color=yellow>(Debug Mode)</color>" : "<b>SKILLS</b>") + "   K to hide, scroll for more", style);

        Rect view = new Rect(box.x, box.y + 28f, w, box.height - 32f);
        scroll = GUI.BeginScrollView(view, scroll, new Rect(0, 0, w - 20f, contentH));
        float y = 0f;
        string branch = null;
        foreach (var pair in all)
        {
            Skill s = pair.Value;
            if (s.branch != branch) { branch = s.branch; GUI.Label(new Rect(10, y, w, row), $"<color=#9ad>{branch}</color>", style); y += row; }
            int lvl = Level(pair.Key);
            GUI.Label(new Rect(20, y, 130, row), s.name, style);
            Rect bar = new Rect(150, y + 4, 130, 10);
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = new Color(0.4f, 0.8f, 1f);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * (Amount(pair.Key) * 10f - lvl), bar.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            string next = s.level >= 10 ? "max" : $"{s.practice:0}/{PracticeFor(s, s.level + 1):0}";
            GUI.Label(new Rect(290, y, 40, row), $"<b>{lvl}</b>", style);
            GUI.Label(new Rect(315, y, 100, row), $"<color=#aaa>{next}</color>", style);
            y += row;
        }
        GUI.EndScrollView();
    }
}