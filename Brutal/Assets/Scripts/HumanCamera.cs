// Third person, behind him. The mouse swings the camera round him and scroll zooms.
// Tab (or Esc) frees the mouse pointer so you can point at things and grab them: then hold Right mouse to swing the
// camera, scroll zooms (while you're not dragging something). Tab again locks the mouse.
// Put it on the camera (HumanSandbox does).
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

public class HumanCamera : MonoBehaviour
{
    public enum ViewMode { Third, First, ThirdFront }

    public HumanBody target;
    public ViewMode view = ViewMode.Third;
    public float sensitivity = 0.12f;
    public static bool MouseTaken;               // a weapon is using the mouse for a swing: the camera holds still
    public float distance = 3.2f, minDistance = 1.2f, maxDistance = 7f;
    public float shoulderOffset = 0f;            // 0 keeps him right under the dot in the middle of the screen
    public float followSharpness = 14f;
    public float collisionRadius = 0.2f;
    [HideInInspector] public float scale = 1f;   // Giant: the camera backs off as he grows

    public static HumanCamera Main { get; private set; }
    public ViewMode View => view;
    public float Yaw { get; private set; }
    public float Pitch { get; private set; } = 10f;   // + = looking down
    public Vector3 Forward => Quaternion.Euler(Pitch, Yaw, 0f) * Vector3.forward;

    Camera cam;
    static readonly RaycastHit[] camHits = new RaycastHit[32];   // reused every frame: no garbage
    Vector3 pivot; bool pivotSet;
    float shownDistance;
    ViewMode applied = (ViewMode)(-1);

    void Awake()
    {
        Main = this;
        cam = GetComponent<Camera>();
        shownDistance = distance;
        Yaw = transform.eulerAngles.y;
    }

    void Start() { Lock(true); }

    void Lock(bool on)
    {
        Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !on;
    }

    void LateUpdate()
    {

        using var perf = PerfLog.Time(this, "LateUpdate");
        var k = Keyboard.current; var m = Mouse.current;
        // the power tree is open (or just closed this frame): the mouse is the menu's
        if (HumanPowers.MenuOpen || HumanPowers.ClosedFrame == Time.frameCount) { k = null; m = null; }
        // Tab (or Esc) frees the mouse pointer, Tab again locks it
        if (k != null && k.tabKey.wasPressedThisFrame) Lock(Cursor.lockState != CursorLockMode.Locked);
        if (k != null && k.escapeKey.wasPressedThisFrame) Lock(false);
        bool locked = Cursor.lockState == CursorLockMode.Locked;

        if (m != null)
        {
            // the mouse swings the camera round him (with the pointer free: while Right mouse is held)
            if ((locked || m.rightButton.isPressed) && !MouseTaken)
            {
                Vector2 md = m.delta.ReadValue() * sensitivity;
                Yaw += md.x; Pitch = Mathf.Clamp(Pitch - md.y, -85f, 85f);
            }
            float sc = m.scroll.ReadValue().y;
            if ((locked || !m.leftButton.isPressed) && Mathf.Abs(sc) > 0.01f) distance = Mathf.Clamp(distance - Mathf.Sign(sc) * 0.4f, minDistance, maxDistance);
        }

        if (target == null || target.parts == null) return;
        var head = target[Bone.Head]; var chest = target[Bone.Chest];
        if (applied != view || view == ViewMode.First) { ShowHead(view != ViewMode.First); applied = view; }

        var health = target.GetComponent<HumanHealth>();
        bool out_ = health != null && (health.IsDead || health.Unconscious);
        // no screen effects when he's hurt: the view always stays clear

        if (view == ViewMode.First && !head.severed)
        {
            if (cam != null) cam.nearClipPlane = 0.03f;
            Vector3 eye = head.World(new Vector3(0f, 14f * HumanBody.P, 10f * HumanBody.P));
            transform.position = eye;
            Quaternion look = Quaternion.Euler(Pitch, Yaw, 0f);
            // out cold or dead: you see whatever his head is pointed at
            transform.rotation = out_ ? Quaternion.Slerp(look, head.t.rotation, 0.9f) : look;
            return;
        }

        if (cam != null) cam.nearClipPlane = 0.1f;
        Vector3 want = (head.severed ? chest.t.position : chest.t.position + Vector3.up * 0.35f * scale);
        pivot = pivotSet ? Vector3.Lerp(pivot, want, 1f - Mathf.Exp(-followSharpness * Time.deltaTime)) : want;
        pivotSet = true;

        bool front = view == ViewMode.ThirdFront;
        Quaternion rot = Quaternion.Euler(front ? -Pitch : Pitch, front ? Yaw + 180f : Yaw, 0f);
        Vector3 side = rot * Vector3.right * (front ? 0f : shoulderOffset);
        Vector3 back = -(rot * Vector3.forward);
        float d = distance * scale;
        // keep the camera out of walls, but not out of him
        CollisionBubbles.Ray(pivot + side, back, distance * scale, collisionRadius);   // (walls behind him get their colliders)
        int count = Physics.SphereCastNonAlloc(pivot + side, collisionRadius, back, camHits, distance * scale, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++) { var h = camHits[i]; if (HumanBody.BodyOf(h.collider) == null && h.rigidbody == null && h.distance > 0f) d = Mathf.Min(d, h.distance); }   // walls and pillars, not him or bits flying about
        shownDistance = d < shownDistance ? d : Mathf.Lerp(shownDistance, d, 1f - Mathf.Exp(-6f * Time.deltaTime));
        transform.position = pivot + side + back * shownDistance;
        transform.rotation = rot;
        // shaking (big impacts): a quick jitter that dies away
        if (shake > 0.001f)
        {
            float t = Time.time * 38f;
            transform.position += rot * new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0f) * shake * 0.5f;
            transform.rotation *= Quaternion.Euler((Mathf.PerlinNoise(t, 5f) - 0.5f) * shake * 4f, 0f, (Mathf.PerlinNoise(9f, t) - 0.5f) * shake * 5f);
            shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * (1.5f + shake * 2f));
        }
    }

    // put the camera straight onto this view (the prologue's air teleport snapping back)
    public void SetView(float yaw, float pitch) { Yaw = yaw; Pitch = pitch; pivotSet = false; shownDistance = distance; }

    float shake;
    // shake the camera (0.2 a bump, 1 a big hit), less the further it happened from the camera
    public void Shake(float amount, Vector3 at)
    {
        float d = Vector3.Distance(at, transform.position);
        shake = Mathf.Min(1.5f, Mathf.Max(shake, amount * Mathf.Clamp01(1.3f - d / 30f)));
    }

    void ShowHead(bool show)
    {
        var head = target[Bone.Head];
        foreach (var r in head.t.GetComponentsInChildren<Renderer>(true))
            r.shadowCastingMode = show ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
    }
}
