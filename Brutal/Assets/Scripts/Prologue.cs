// THE PROLOGUE. This file: Scene 1, the fake world, and its clock. When the third gunshot wakes him, PrologueStory
// takes over (Scenes 2 to 15).
//
// Active time: the clock only runs while you're actually playing. Any key, mouse button or mouse movement counts as
// playing; nothing for 5 seconds (idleAfter) and it stops until you touch something again. The power tree being open
// stops it too.
//
// The gunshots: three, at set active times (gunshotAt, in seconds: 1:00, 2:00 and 3:00). If he has stood still for 3
// seconds (no movement keys, not moving) inside the last 10 seconds before the next one is due, it comes early, right
// then. Each is louder than the last; the third is at normal volume with a faint effect still on it, and it wakes him
// up: the screen goes black and Scene 2 starts. The third is due at 3:00, so Scene 1 never runs longer than 3 active
// minutes.
//
// Sound: Assets/Resources/Sounds/Gunshot1, Gunshot2 and Gunshot3 are his gunshot already made faint and underwater
// (he's unconscious in his capsule), each louder than the last, the third louder than the original: they play exactly
// as they are. A single file named Gunshot instead gets the loudness and muffle below put on it as it plays. With
// none there, a small note shows on screen instead so you can still test the timing.
//
// The cracks (PrologueCracks) run off this clock too.
//
// Testing: F6 shows the clock, F7 adds 30 seconds to it, F8 starts Scene 1 again. F5 skips to the next scene.
using UnityEngine;
using UnityEngine.InputSystem;

public class Prologue : MonoBehaviour
{
    public static Prologue Main { get; private set; }
    public static float ActiveTime => Main != null ? Main.active : 0f;   // (the cracks will use this)
    public static bool LocksSandbox => Main != null;                     // spawn keys and the power menu are off while it runs
    public bool Running => !waking;                                      // Scene 1 still going (not woken up yet)
    PrologueCracks cracks;

    [Tooltip("Active seconds when the three gunshots are due (the third wakes him; it's also the 5 minute limit)")]
    public float[] gunshotAt = { 60f, 120f, 180f };
    [Tooltip("No input for this many seconds and he's away: the clock stops")] public float idleAfter = 5f;
    [Tooltip("Inside this many seconds before a gunshot is due...")] public float earlyWindow = 10f;
    [Tooltip("...standing still this long fires it early")] public float earlyStill = 3f;

    static readonly float[] Volume = { 0.25f, 0.55f, 1f };
    static readonly float[] Muffle = { 700f, 1800f, 6000f };   // low-pass cutoff (Hz): far off and dull, then nearer, then nearly clear

    float active, lastInput = -999f, still;
    int shots;
    bool waking; float wakeT; bool handedOver;
    HumanMotion player;
    AudioSource src; AudioLowPassFilter lowPass;
    readonly AudioClip[] clips = new AudioClip[3];
    readonly bool[] ready = new bool[3];   // a clip made for that shot: played as it is
    bool showClock;
    string note; float noteUntil;
    Texture2D white; GUIStyle small, big;

    void Awake()
    {
        Main = this;
        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false; src.spatialBlend = 0f;
        lowPass = gameObject.AddComponent<AudioLowPassFilter>();
        lowPass.cutoffFrequency = 22000f;
        cracks = gameObject.AddComponent<PrologueCracks>();
        var any = Resources.Load<AudioClip>("Sounds/Gunshot");
        for (int i = 0; i < 3; i++)
        {
            var own = Resources.Load<AudioClip>("Sounds/Gunshot" + (i + 1));
            ready[i] = own != null; clips[i] = own ?? any;
        }
    }

    void OnDestroy() { if (Main == this) Main = null; }

    public void Restart()
    {
        if (handedOver) return;   // (past Scene 1: F8 doesn't go back)
        active = 0f; still = 0f; shots = 0; waking = false; wakeT = 0f; lastInput = Time.time;
        if (player != null) player.noControl = false;
        if (cracks != null) cracks.Restart();
    }

    void Update()
    {
        var k = Keyboard.current; var m = Mouse.current;
        if (k != null)
        {
            if (k.f6Key.wasPressedThisFrame) showClock = !showClock;
            if (k.f7Key.wasPressedThisFrame && !waking) active += 30f;
            if (k.f8Key.wasPressedThisFrame) Restart();
        }
        if (player == null) player = FindPlayer();
        if (k != null && k.f5Key.wasPressedThisFrame && !waking) { shots = 2; Gunshot(); }   // (testing: straight to waking up)
        if (waking)
        {
            wakeT += Time.unscaledDeltaTime;
            if (!handedOver && wakeT > 1.6f) { handedOver = true; PrologueStory.Begin(gameObject); }
            return;
        }
        if (HumanPowers.MenuOpen) return;

        // playing, or away?
        bool input = (k != null && k.anyKey.isPressed)
                  || (m != null && (m.leftButton.isPressed || m.rightButton.isPressed || m.delta.ReadValue().sqrMagnitude > 0.5f));
        if (input) lastInput = Time.time;
        if (Time.time - lastInput < idleAfter) active += Time.deltaTime;

        // standing still: no movement keys and not moving
        bool moving = player != null && (player.Wish.sqrMagnitude > 0.01f || player.Speed > 0.4f);
        still = player != null && !moving ? still + Time.deltaTime : 0f;

        if (shots < 3)
        {
            float due = gunshotAt[Mathf.Min(shots, gunshotAt.Length - 1)];
            if (active >= due || (active >= due - earlyWindow && still >= earlyStill)) Gunshot();
        }
    }

    static HumanMotion FindPlayer()
    {
        foreach (var hm in FindObjectsByType<HumanMotion>(FindObjectsInactive.Exclude))
            if (hm.playerControlled) return hm;
        return null;
    }

    void Gunshot()
    {
        int i = shots++;
        var clip = clips[i];
        if (clip != null)
        {
            lowPass.cutoffFrequency = ready[i] ? 22000f : Muffle[i];
            src.PlayOneShot(clip, ready[i] ? 1f : Volume[i]);
        }
        else Say($"(gunshot {i + 1} of 3: no sound yet, put one in Assets/Resources/Sounds named Gunshot)");
        if (i == 2) { waking = true; wakeT = 0f; }   // the third wakes him
    }

    public void Say(string s) { note = s; noteUntil = Time.unscaledTime + 3f; }

    void OnGUI()
    {
        if (white == null) { white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply(); }
        if (small == null) { small = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter }; small.normal.textColor = Color.white; }
        if (big == null) { big = new GUIStyle(small) { fontSize = 18 }; }

        if (waking && !handedOver)
        {
            // he wakes: the world goes black
            GUI.color = new Color(0f, 0f, 0f, Mathf.Clamp01(wakeT / 1.2f));
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), white);
            GUI.color = Color.white;
        }
        if (Time.unscaledTime < noteUntil) GUI.Label(new Rect(0, 40, Screen.width, 24), note, small);
        if (showClock)
        {
            string next = shots < 3 ? $"gunshot {shots + 1} due at {Clock(gunshotAt[Mathf.Min(shots, gunshotAt.Length - 1)])}" : "awake";
            bool away = Time.time - lastInput >= idleAfter;
            GUI.Label(new Rect(0, 12, Screen.width, 24), $"Scene 1   active {Clock(active)} / {Clock(gunshotAt[gunshotAt.Length - 1])}   {next}   still {still:0.0} s{(away ? "   AWAY (clock stopped)" : "")}", small);
        }
    }

    static string Clock(float s) => $"{Mathf.FloorToInt(s / 60f)}:{Mathf.FloorToInt(s % 60f):00}";
}
