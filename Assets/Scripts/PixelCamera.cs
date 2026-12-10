using UnityEngine;
using UnityEngine.InputSystem;

// A pixel-perfect camera: every pixel of the world is drawn as an exact square of screen pixels (Zoom of them across),
// never blurry or uneven, and the camera moves in whole pixels so nothing shimmers as it follows him.
// Mouse wheel zooms in and out (in whole steps, so it stays pixel perfect).
// Finds your camera by itself (or makes one if the scene has none) and keeps it orthographic, in front of the world.
// Works with CameraFollow (that one aims, this one snaps). You don't add this anywhere: it adds itself.
[DefaultExecutionOrder(260)]   // after CameraFollow has moved the camera
public class PixelCamera : MonoBehaviour
{
    // Where the mouse is in the game world (on the plane the game is on, z = 0). Works with a perspective camera too:
    // ScreenToWorldPoint at depth 0 returns the camera's own position for those
    public static Vector2 MouseWorld(Camera c, Vector2 screen)
    {
        float depth = c.orthographic ? 0f : Mathf.Abs(c.transform.position.z);
        return c.ScreenToWorldPoint(new Vector3(screen.x, screen.y, depth));
    }

    [Tooltip("How many screen pixels each world pixel takes. Higher = closer")]
    [Range(1, 12)] public int zoom = 4;
    [Tooltip("Mouse wheel zooms in and out")]
    public bool wheelZoom = true;

    private Camera cam;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (FindFirstObjectByType<PixelCamera>() != null) return;
        Camera c = Camera.main;
        if (c == null) c = FindFirstObjectByType<Camera>();
        if (c == null)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            c = go.AddComponent<Camera>();
            c.transform.position = new Vector3(0f, 0f, -10f);
            Debug.Log("[Camera] The scene had no camera: made one.");
        }
        c.gameObject.AddComponent<PixelCamera>();
        if (c.GetComponent<CameraFollow>() == null) c.gameObject.AddComponent<CameraFollow>();
    }

    private void Awake()
    {
        cam = GetComponent<Camera>();
        if (cam.tag != "MainCamera") cam.tag = "MainCamera";
        cam.orthographic = true;
        // a Pixel Perfect Camera component from the 2D package fights this one: take it off
        foreach (MonoBehaviour m in GetComponents<MonoBehaviour>())
            if (m != null && m != this && m.GetType().Name.Contains("PixelPerfectCamera")) { Destroy(m); Debug.Log("[Camera] Took off the Pixel Perfect Camera component (this script does it)."); }
    }

    // World pixels per world unit (the ground's pixels; the body is drawn finer, at its detail level)
    private static float WorldPPU => World.Instance != null ? World.Instance.PPU : 48f;

    private void LateUpdate()
    {
        using var perf = PerfLog.Time(this, "LateUpdate");
        if (cam == null) return;
        if (wheelZoom && Mouse.current != null)
        {
            float wheel = Mouse.current.scroll.ReadValue().y;
            if (wheel > 0.1f) zoom = Mathf.Min(12, zoom + 1);
            else if (wheel < -0.1f) zoom = Mathf.Max(1, zoom - 1);
        }
        float ppu = WorldPPU;
        int z = Mathf.Clamp(zoom, 1, 12);
        if (!cam.orthographic) cam.orthographic = true;
        // the view is exactly (screen pixels / zoom) world pixels tall
        cam.orthographicSize = Screen.height / (2f * ppu * z);
        // snapped to whole screen pixels (an odd screen size puts the centre between two: nudge half a pixel)
        Vector3 p = cam.transform.position;
        float step = 1f / (ppu * z);
        float x = Mathf.Round(p.x / step) * step, y = Mathf.Round(p.y / step) * step;
        if ((Screen.width & 1) == 1) x += step * 0.5f;
        if ((Screen.height & 1) == 1) y += step * 0.5f;
        cam.transform.position = new Vector3(x, y, p.z > -1f ? -10f : p.z);
    }
}
