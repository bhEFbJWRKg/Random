using UnityEngine;

// The world's coordinate system. Created automatically, or add it to any GameObject to change the settings.
// Y = 0 is the surface. Positive Y is up in the sky, negative Y is underground.
// Use it from other scripts (a terrain generator, for example):
//   WorldCoordinates.SurfaceY              world height of the surface
//   WorldCoordinates.ToBlock(worldPos)     world position -> block coordinates (x, y), y = 0 at the surface
//   WorldCoordinates.ToWorld(block)        block coordinates -> world position (centre of the block)
//   WorldCoordinates.Depth(worldPos)       how far underground (negative = above the surface)
[DefaultExecutionOrder(-50)]
public class WorldCoordinates : MonoBehaviour
{
    [Tooltip("World height of the surface (Y = 0). Ignored if Auto Detect Surface is on")]
    [SerializeField] private float surfaceY = 0f;
    [Tooltip("On start, the surface is set to the ground right under the stickman. Turn off once your terrain is generated at a known height")]
    [SerializeField] private bool autoDetectSurface = true;
    [Tooltip("World units per metre. 1.43 makes the stickman (2.5 units tall) a 1.75 m person. The readout, movement and falls all use this")]
    [SerializeField] private float unitsPerMeter = 1.43f;

    [Header("Readout")]
    [Tooltip("Show the stickman's coordinates in the top right of the Game view")]
    [SerializeField] private bool showCoordinates = true;
    [Tooltip("Draw the surface line and a grid in the Scene view")]
    [SerializeField] private bool showGizmos = true;
    [SerializeField] private int gizmoGridEvery = 10;

    private static WorldCoordinates instance;
    private StickmanController player;
    private GUIStyle style;

    public static WorldCoordinates Instance
    {
        get
        {
            if (instance == null) instance = FindFirstObjectByType<WorldCoordinates>();
            if (instance == null) instance = new GameObject("World Coordinates").AddComponent<WorldCoordinates>();
            return instance;
        }
    }

    public static float SurfaceY => Instance.surfaceY;
    public static float UnitsPerMeter => Mathf.Max(0.01f, Instance.unitsPerMeter);
    public static float UnitsPerBlock => UnitsPerMeter; // 1 block = 1 metre

    public static Vector2Int ToBlock(Vector2 world) =>
        new Vector2Int(Mathf.FloorToInt(world.x / UnitsPerBlock), Mathf.FloorToInt((world.y - SurfaceY) / UnitsPerBlock));

    public static Vector2 ToWorld(Vector2Int block) =>
        new Vector2((block.x + 0.5f) * UnitsPerBlock, SurfaceY + (block.y + 0.5f) * UnitsPerBlock);

    // A generated world sets its own surface (and stops it being detected from where the stickman stands)
    public static void SetSurface(float y)
    {
        Instance.surfaceY = y;
        Instance.autoDetectSurface = false;
    }

    public static float Depth(Vector2 world) => SurfaceY - world.y;
    public static float Height(Vector2 world) => world.y - SurfaceY;

    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(this); return; }
        instance = this;
    }

    private System.Collections.IEnumerator Start()
    {
        if (!autoDetectSurface) yield break;
        // Wait for the stickman (in multiplayer he only appears once you've joined), then a moment for the terrain and his body
        while ((player = StickmanController.Player) == null || !player.IsReady) yield return null;
        yield return null;
        yield return new WaitForFixedUpdate();
        yield return null;
        DetectSurface();
    }

    // Ground right under the stickman becomes Y = 0
    [ContextMenu("Detect Surface Now")]
    public void DetectSurface()
    {
        if (player == null) player = StickmanController.Player;
        if (player == null) return;
        Vector2 from = player.SmoothPosition;
        float best = float.MaxValue;
        CollisionBubbles.Ray(from, Vector2.down, 50f);
        foreach (RaycastHit2D hit in Physics2D.RaycastAll(from, Vector2.down, 50f))
        {
            if (hit.collider == null || hit.collider.isTrigger || StickmanController.FromCollider(hit.collider) == player) continue;
            if (hit.collider.attachedRigidbody != null && hit.collider.attachedRigidbody.bodyType == RigidbodyType2D.Dynamic) continue;
            if (hit.distance < best) { best = hit.distance; surfaceY = hit.point.y; }
        }
        if (best < float.MaxValue) Debug.Log($"[World] Surface (Y = 0) set to world height {surfaceY:0.##}", this);
    }

    private void OnGUI()
    {
        if (!DebugOverlay.Show()) return;                       // hidden unless F3
        if (player == null) player = StickmanController.Player;
        if (!showCoordinates || player == null) return;
        if (style == null) style = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true, alignment = TextAnchor.UpperRight };
        Vector2 p = player.SmoothPosition;
        Vector2Int b = ToBlock(p);
        float depth = Depth(p) / UnitsPerBlock;
        string where = depth > 0.5f ? $"{depth:0} m underground" : depth < -0.5f ? $"{-depth:0} m up" : "surface";
        Rect r = new Rect(Screen.width - 260, 10, 250, 44);
        GUI.Box(r, GUIContent.none);
        GUI.Label(new Rect(r.x, r.y + 4, r.width - 10, r.height), $"<b>X {b.x}   Y {b.y}</b>\n{where}", style);
    }

    private void OnDrawGizmos()
    {
        if (!showGizmos) return;
        float s = Mathf.Max(0.01f, unitsPerMeter) * Mathf.Max(1, gizmoGridEvery);
        Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.9f);
        Gizmos.DrawLine(new Vector3(-10000f, surfaceY), new Vector3(10000f, surfaceY)); // the surface
        Gizmos.color = new Color(1f, 1f, 1f, 0.08f);
        for (int i = -20; i <= 20; i++)
        {
            Gizmos.DrawLine(new Vector3(-200f, surfaceY + i * s), new Vector3(200f, surfaceY + i * s));
            Gizmos.DrawLine(new Vector3(i * s, surfaceY - 200f), new Vector3(i * s, surfaceY + 200f));
        }
    }
}
