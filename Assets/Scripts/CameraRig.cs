using UnityEngine;

// Sets the camera up by itself when you press Play, so it always works:
//   one camera (any others are switched off), orthographic (flat 2D), looking straight at the game from in front,
//   following the player (CameraFollow is added if it's missing), no Pixel Perfect Camera fighting it.
// If there's no camera at all, it makes one. You don't add this anywhere.
[DefaultExecutionOrder(-200)]
public class CameraRig : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (FindFirstObjectByType<CameraRig>() != null) return;
        new GameObject("Camera rig").AddComponent<CameraRig>();
    }

    [Tooltip("How much of the world you see, top to bottom, in metres")]
    [SerializeField] private float viewHeightMetres = 9f;

    private Camera cam;
    private float nextCheck;
    private bool sized;

    private void Start() => Fix();

    private void LateUpdate()
    {
        using var perf = PerfLog.Time(this, "LateUpdate");
        if (Time.unscaledTime < nextCheck && cam != null && cam.enabled) return;
        nextCheck = Time.unscaledTime + 1f;                     // checked every second (in case a camera gets added or changed)
        Fix();
    }

    private void Fix()
    {
        // the camera to use: the one tagged MainCamera, or any
        Camera[] all = FindObjectsByType<Camera>(FindObjectsSortMode.None);
        Camera pick = Camera.main;
        if (pick == null && all != null) foreach (Camera c in all) if (c != null) { pick = c; break; }
        if (pick == null)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            pick = go.AddComponent<Camera>();
            Debug.Log("[Camera] There was no camera: made one.");
        }
        if (all != null) foreach (Camera c in all) if (c != null && c != pick && c.enabled) { c.enabled = false; Debug.Log($"[Camera] Switched off the extra camera \"{c.name}\" (two cameras fight)."); }
        cam = pick;
        cam.enabled = true;
        if (cam.tag != "MainCamera") cam.tag = "MainCamera";

        // flat 2D, in front of everything, facing it straight on
        float upm = World.Instance != null ? World.Instance.UnitsPerMetre : WorldCoordinates.UnitsPerMeter;
        if (!cam.orthographic) { cam.orthographic = true; sized = false; Debug.Log("[Camera] Was perspective: made it orthographic."); }
        if (!sized)
        {
            float want = viewHeightMetres * 0.5f * upm;
            // keep your own zoom if it's a sensible one, otherwise set it
            if (cam.orthographicSize < want * 0.3f || cam.orthographicSize > want * 4f) cam.orthographicSize = want;
            sized = true;
        }
        Vector3 p = cam.transform.position;
        if (Mathf.Abs(p.z + 10f) > 0.01f) cam.transform.position = new Vector3(p.x, p.y, -10f);   // in front of the world (z 0), well inside what it draws
        cam.transform.rotation = Quaternion.identity;
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = 1000f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.62f, 0.66f, 0.68f);   // a plain sky colour (no picture behind the world)

        // a Pixel Perfect Camera (from the 2D package) overrides the zoom and snaps the view: take it off
        foreach (MonoBehaviour m in cam.GetComponents<MonoBehaviour>())
            if (m != null && m.GetType().Name.Contains("PixelPerfectCamera")) { Destroy(m); Debug.Log("[Camera] Removed the Pixel Perfect Camera."); }

        // following the player
        if (cam.GetComponent<CameraFollow>() == null) cam.gameObject.AddComponent<CameraFollow>();
    }
}
