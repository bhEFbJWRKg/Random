using UnityEngine;

// Put this on your Main Camera. It finds the stickman by itself.
// Smooth follow, look-ahead in the direction he's moving, platformer-style vertical framing,
// looks down when he falls, follows his body when he ragdolls, and shakes on big impacts.
[DefaultExecutionOrder(200)] // after the stickman has moved
public class CameraFollow : MonoBehaviour
{
    [Header("Target")]
    [Tooltip("Leave empty to find the stickman automatically")]
    [SerializeField] private StickmanController target;
    [Tooltip("Where he sits on screen. Positive Y = camera sits above him, so you see more of what's ahead")]
    [SerializeField] private Vector2 offset = new Vector2(0f, 0.6f);

    [Header("Smoothing (seconds to catch up, lower = tighter)")]
    [SerializeField] private float smoothX = 0.18f;
    [SerializeField] private float smoothY = 0.3f;
    [Tooltip("Smoothing while he's ragdolling. Higher = the camera stays calm while he tumbles")]
    [SerializeField] private float ragdollSmooth = 0.35f;

    [Header("Look-ahead")]
    [Tooltip("How far ahead the camera looks at full sprint, metres")]
    [SerializeField] private float lookAhead = 2.5f;
    [Tooltip("Speed that gives the full look-ahead, m/s")]
    [SerializeField] private float lookAheadFullSpeed = 10f;
    [Tooltip("Seconds for the look-ahead to swing over when he turns around. Slow = no whiplash")]
    [SerializeField] private float lookAheadSmooth = 0.7f;

    [Header("Vertical framing")]
    [Tooltip("While he's jumping, the camera holds its height unless he goes this far above where he took off")]
    [SerializeField] private float jumpDeadZone = 1.5f;
    [Tooltip("Falling faster than this makes the camera look down to show where he'll land")]
    [SerializeField] private float lookDownSpeed = 8f;
    [SerializeField] private float lookDownDistance = 2.5f;

    [Header("Screen shake")]
    [SerializeField] private bool shake = true;
    [Tooltip("Biggest shake, in metres")]
    [SerializeField] private float maxShake = 0.35f;
    [Tooltip("Slight rotation when shaking, in degrees. Keep 0 for crisp pixel art")]
    [SerializeField] private float maxShakeAngle = 0f;
    [SerializeField] private float shakeFrequency = 25f;
    [Tooltip("How fast the shake dies down")]
    [SerializeField] private float shakeDecay = 1.6f;

    [Header("Level bounds (optional)")]
    [SerializeField] private bool useBounds = false;
    [Tooltip("The camera never shows past this area")]
    [SerializeField] private Rect bounds = new Rect(-50f, -20f, 100f, 60f);

    [Header("Pixel art")]
    [Tooltip("Snap the camera to whole pixels so sprites don't shimmer. Leave off if your Pixel Perfect Camera already snaps")]
    [SerializeField] private bool snapToPixels = false;
    [SerializeField] private int pixelsPerUnit = 64;

    private static CameraFollow instance;
    private Camera cam;
    private Vector2 focus, velocity;
    private float ahead, aheadVel, groundY, lookDown, lookDownVel, trauma;
    private bool started;

    // Call from anywhere: CameraFollow.Shake(0.5f). 0..1, adds up and fades out.
    public static void Shake(float amount)
    {
        if (instance != null) instance.trauma = Mathf.Clamp01(instance.trauma + amount);
    }

    // Jump straight to him next frame (after he's been put somewhere new) instead of gliding over
    public static void Snap()
    {
        if (instance == null) return;
        instance.started = false;
        instance.velocity = Vector2.zero;
        instance.ahead = instance.aheadVel = instance.lookDown = instance.lookDownVel = 0f;
    }

    private void Awake()
    {
        instance = this;
        cam = GetComponent<Camera>();
    }

    private void LateUpdate()
    {
        using var perf = PerfLog.Time(this, "LateUpdate");
        if (target == null)
        {
            target = StickmanController.Player;
            if (target == null) return;
        }

        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        float k = M;                                                       // distances here are in metres
        Vector2 pos = target.SmoothPosition;
        Vector2 vel = target.Velocity;
        bool ragdoll = target.IsRagdoll;

        if (!started)
        {
            started = true;
            groundY = pos.y;
            focus = pos + offset * k;
            Place(focus, dt);
            return;
        }

        // ----- vertical: hold height during jumps, like a good platformer -----
        if (target.IsGrounded || ragdoll) groundY = pos.y;
        else if (pos.y < groundY) groundY = pos.y;                         // dropped below where he jumped from: follow down
        else if (pos.y > groundY + jumpDeadZone * k) groundY = pos.y - jumpDeadZone * k; // jumped up onto something high
        float y = ragdoll ? pos.y : groundY;

        // Falling fast: look down so you can see where he lands
        float down = vel.y < -lookDownSpeed * k ? Mathf.Clamp01((-vel.y - lookDownSpeed * k) / (lookDownSpeed * k)) * lookDownDistance * k : 0f;
        lookDown = Mathf.SmoothDamp(lookDown, down, ref lookDownVel, 0.4f);

        // ----- horizontal look-ahead in the direction he's moving -----
        float aheadTarget = ragdoll ? 0f : Mathf.Clamp(vel.x / Mathf.Max(0.1f, lookAheadFullSpeed * k), -1f, 1f) * lookAhead * k;
        ahead = Mathf.SmoothDamp(ahead, aheadTarget, ref aheadVel, lookAheadSmooth);

        Vector2 goal = new Vector2(pos.x + ahead, y - lookDown) + offset * k;
        float sx = ragdoll ? ragdollSmooth : smoothX;
        float sy = ragdoll ? ragdollSmooth : smoothY;
        focus.x = Mathf.SmoothDamp(focus.x, goal.x, ref velocity.x, sx);
        focus.y = Mathf.SmoothDamp(focus.y, goal.y, ref velocity.y, sy);

        // Never let him leave the screen, however fast he goes
        if (cam != null && cam.orthographic)
        {
            float h = cam.orthographicSize * 0.8f, w = h * cam.aspect;
            focus.x = Mathf.Clamp(focus.x, pos.x - w, pos.x + w);
            focus.y = Mathf.Clamp(focus.y, pos.y - h, pos.y + h);
        }
        Place(focus, dt);
    }

    // World units per metre (the game measures the stickman to set its scale)
    private static float M => World.Instance != null ? World.Instance.UnitsPerMetre : WorldCoordinates.UnitsPerMeter;

    private void Place(Vector2 p, float dt)
    {
        // Shake: strength is trauma squared, so small bumps are subtle and big ones are violent
        float angle = 0f;
        if (shake && trauma > 0f)
        {
            float s = trauma * trauma, t = Time.time * shakeFrequency;
            p += new Vector2(Mathf.PerlinNoise(t, 0f) * 2f - 1f, Mathf.PerlinNoise(0f, t) * 2f - 1f) * maxShake * M * s;
            angle = (Mathf.PerlinNoise(t, t) * 2f - 1f) * maxShakeAngle * s;
            trauma = Mathf.MoveTowards(trauma, 0f, shakeDecay * dt);
        }

        if (useBounds && World.Instance == null && cam != null && cam.orthographic)   // (an endless world has no edges)
        {
            float h = cam.orthographicSize, w = h * cam.aspect;
            p.x = bounds.width > w * 2f ? Mathf.Clamp(p.x, bounds.xMin + w, bounds.xMax - w) : bounds.center.x;
            p.y = bounds.height > h * 2f ? Mathf.Clamp(p.y, bounds.yMin + h, bounds.yMax - h) : bounds.center.y;
        }

        if (snapToPixels && pixelsPerUnit > 0)
        {
            p.x = Mathf.Round(p.x * pixelsPerUnit) / pixelsPerUnit;
            p.y = Mathf.Round(p.y * pixelsPerUnit) / pixelsPerUnit;
        }

        transform.position = new Vector3(p.x, p.y, transform.position.z);
        transform.rotation = Quaternion.Euler(0f, 0f, angle);
    }

    private void OnDrawGizmosSelected()
    {
        if (!useBounds) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(bounds.center, bounds.size);
    }
}
