using System.Collections.Generic;
using UnityEngine;

// Like Minecraft: when you press Play, everybody is held still (frozen in the air, not falling) while the world is made
// under them, with a "Generating world" screen. Once the ground at your spawn exists, with its colliders, you're put on it
// and let go. Anyone else waits the same way until the ground under them is made.
// Made by itself. You don't add this anywhere.
[DefaultExecutionOrder(-1000)]   // before anything moves, every physics step
public class WorldLoading : MonoBehaviour
{
    private static WorldLoading instance;
    private readonly Dictionary<StickmanController, List<Rigidbody2D>> held = new Dictionary<StickmanController, List<Rigidbody2D>>();
    private readonly HashSet<StickmanController> released = new HashSet<StickmanController>();
    private GUIStyle big, small;
    private Texture2D dark;
    private float started;

    // The player is still waiting for the world
    public static bool Busy => instance != null && !instance.playerIn;
    private bool playerIn;
    private int falls;
    private float shownUntil;
    private string waiting = "", problem;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (instance != null) return;
        instance = new GameObject("World loading").AddComponent<WorldLoading>();
    }

    private void Awake() { instance = this; started = Time.realtimeSinceStartup; }

    private void FixedUpdate() => Hold();
    private void Update() { Hold(); Release(); Rescue(); }

    // A safety net: fallen far below the ground somehow (through a hole in the world)? Back to the start
    private void Rescue()
    {
        World w = World.Instance;
        StickmanController p = StickmanController.Player;
        if (!playerIn || w == null || !w.Ready || p == null || !p.IsReady) return;
        Vector2 at = p.Position;
        if (at.y > w.GroundAt(at.x) - 8f * w.UnitsPerMetre) return;
        falls++;
        problem = falls >= 2 ? "He keeps falling through the ground. Check Edit > Project Settings > Physics 2D > Layer Collision Matrix: his layer must collide with the ground's layer (see the Console)." : null;
        Debug.LogWarning("[World] Fell through the world: put back at the start");
        PlaceOnGround(p, w.SpawnFor(WorldSync.LocalIndex).x);
        CameraFollow.Snap();
    }

    // Everyone not let go yet: switched off in the physics (so they can't fall)
    private void Hold()
    {
        foreach (StickmanController sc in StickmanController.All)
        {
            if (sc == null || released.Contains(sc)) continue;
            if (!held.TryGetValue(sc, out List<Rigidbody2D> list)) held[sc] = list = new List<Rigidbody2D>();
            foreach (Rigidbody2D rb in sc.GetComponentsInChildren<Rigidbody2D>())
                if (rb.simulated) { rb.simulated = false; list.Add(rb); }
        }
    }

    private void Release()
    {
        World w = World.Instance;
        if (StickmanController.All.Count == 0) { waiting = "No stickman in the scene. Put your Player (with RagdollBuilder and StickmanController on it) in the scene."; return; }
        if (w == null || !w.Ready || w.Settings == null) { waiting = "Measuring the stickman and making the world"; return; }
        float upm = w.UnitsPerMetre;
        var go = new List<StickmanController>();
        foreach (var kv in held)
        {
            StickmanController sc = kv.Key;
            if (sc == null) { go.Add(sc); continue; }
            if (!sc.IsReady) { if (sc == StickmanController.Player) waiting = "Setting up his body"; continue; }
            bool player = sc == StickmanController.Player;
            Vector2 at = player ? w.SpawnFor(WorldSync.LocalIndex) : new Vector2(sc.SmoothPosition.x, w.GroundAt(sc.SmoothPosition.x) + 1.2f * upm);
            if (!GroundBelow(at, 4f * upm)) { if (player) waiting = $"Waiting for the ground under the spawn ({at.x:0.0}, {at.y:0.0})"; continue; }   // not made yet: keep waiting
            foreach (Rigidbody2D rb in kv.Value) if (rb != null) rb.simulated = true;
            // his limbs are small and quick: checked continuously, so a fast foot can't pass through the ground between steps
            foreach (Rigidbody2D rb in sc.GetComponentsInChildren<Rigidbody2D>()) rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            PlaceOnGround(sc, at.x);
            go.Add(sc);
            if (player) { playerIn = true; CameraFollow.Snap(); shownUntil = Time.realtimeSinceStartup + 12f; Debug.Log($"[World] Ready: you're in ({Time.realtimeSinceStartup - started:0.0} s)"); }
        }
        foreach (StickmanController sc in go) { held.Remove(sc); if (sc != null) released.Add(sc); }
    }

    // Puts him standing on the real surface at x: finds the top of the ground there (from the world's pixels) and sets
    // his lowest foot just above it, however tall he is
    public static void PlaceOnGround(StickmanController sc, float x)
    {
        World w = World.Instance;
        if (sc == null || w == null || !sc.IsReady) return;
        float upm = w.UnitsPerMetre, px = w.PixelSize;
        float top = w.GroundAt(x) + 30f * upm, surface = w.GroundAt(x);
        for (float y = top; y > top - 80f * upm; y -= px)
            if (World.SolidAt(new Vector2(x, y))) { surface = y + px; break; }
        // how far his torso is above the bottom of his feet right now
        float lowest = float.MaxValue;
        foreach (SpriteRenderer r in sc.GetComponentsInChildren<SpriteRenderer>())   // (the pictures: always up to date, even frozen)
            if (r != null && r.enabled && r.sprite != null && r.name.StartsWith("Foot")) lowest = Mathf.Min(lowest, r.bounds.min.y);
        if (lowest == float.MaxValue)
            foreach (SpriteRenderer r in sc.GetComponentsInChildren<SpriteRenderer>())
                if (r != null && r.enabled && r.sprite != null) lowest = Mathf.Min(lowest, r.bounds.min.y);
        float above = lowest < float.MaxValue ? sc.Position.y - lowest : 1f * upm;
        if (above < 0.3f * upm || above > 2f * upm) above = 1f * upm;       // (a measurement that makes no sense for a person)
        sc.Teleport(new Vector2(x, surface + above + 0.03f * upm));
        Debug.Log($"[World] Put {sc.name} on the ground at ({x:0.00}, {surface:0.00}): torso {above:0.00} units above his feet, now at ({sc.Position.x:0.00}, {sc.Position.y:0.00})");
    }

    // For the first few seconds: where he is and where the camera is looking (so a lost camera is easy to spot)
    private void Where()
    {
        if (Time.realtimeSinceStartup > shownUntil || small == null) return;
        StickmanController p = StickmanController.Player;
        Camera c = Camera.main;
        if (p == null) return;
        string cs = c == null ? "no camera" : $"camera at ({c.transform.position.x:0.00}, {c.transform.position.y:0.00}, {c.transform.position.z:0.0}), {(c.orthographic ? "orthographic" : "PERSPECTIVE")} size {c.orthographicSize:0.00}";
        var st = new GUIStyle(small) { alignment = TextAnchor.UpperLeft, normal = { textColor = Color.black } };
        GUI.Label(new Rect(10, Screen.height - 40, Screen.width, 20), $"player at ({p.Position.x:0.00}, {p.Position.y:0.00})   {cs}", st);
    }

    // Solid ground with a collider under this point (not a person)
    private static bool GroundBelow(Vector2 p, float reach)
    {
        CollisionBubbles.Ray(p, Vector2.down, reach);
        RaycastHit2D[] hits = Physics2D.RaycastAll(p, Vector2.down, reach);
        if (hits == null) return false;
        foreach (RaycastHit2D h in hits)
            if (h.collider != null && !h.collider.isTrigger && StickmanController.FromCollider(h.collider) == null) return true;
        return false;
    }

    private void OnGUI()
    {
        if (problem != null)
        {
            if (small == null) return;
            GUI.Label(new Rect(0, 40, Screen.width, 24), problem, small);
        }
        if (playerIn) { Where(); return; }
        if (big == null)
        {
            dark = new Texture2D(1, 1); dark.SetPixel(0, 0, new Color(0.07f, 0.075f, 0.08f, 1f)); dark.Apply();
            big = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.92f, 0.9f, 0.85f) } };
            small = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.65f, 0.63f, 0.6f) } };
        }
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), dark);
        int dots = 1 + (int)(Time.realtimeSinceStartup * 2f) % 3;
        GUI.Label(new Rect(0, Screen.height * 0.5f - 30, Screen.width, 40), "Generating world" + new string('.', dots), big);
        World w = World.Instance;
        string sub = Time.realtimeSinceStartup - started > 3f ? waiting : w == null || w.Settings == null ? "" : $"seed {w.Seed}";
        GUI.Label(new Rect(0, Screen.height * 0.5f + 12, Screen.width, 24), sub, small);
    }
}
