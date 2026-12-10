using UnityEngine;
using UnityEngine.InputSystem;

// A testing tool for the gore. Put it on any GameObject in your scene (the Camera is fine), press Play,
// point the mouse at a body part, and press:
//   1  a cut           (a normal wound)
//   2  a deep wound    (goes down to the muscle and bone)
//   3  tear it off     (dismember the limb under the mouse: shows the stump)
//   4  blow it apart   (the part bursts into meat, bone shards and, from the trunk, organs and entrails)
//   5  open the belly  (the guts spill out)
//   6  tear in half    (torn apart at the waist: two halves, entrails and organs from the break)
//   R  revive (when he's dead)
// It works on whichever stickman is closest to the mouse (the player, a dummy, a corpse).
// Aim at a loose organ, piece of meat or the guts and 1, 2 and 4 cut, tear or burst that instead.
public class GoreTester : MonoBehaviour
{
    [Tooltip("Keep the target alive so you can keep testing on him (health is topped up after every key)")]
    [SerializeField] private bool keepAlive = true;
    [Tooltip("Show the key list in the top right of the Game view")]
    [SerializeField] private bool showHelp = true;

    private Camera cam;
    private GUIStyle style;
    private string last = "";

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (kb == null || mouse == null) return;
        if (cam == null) cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();   // any camera, tagged or not
        if (cam == null) { last = "No camera found"; return; }
        Vector2 at = PixelCamera.MouseWorld(cam, mouse.position.ReadValue());

        // The number row or the number pad
        int key = kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame ? 1
                : kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame ? 2
                : kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame ? 3
                : kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame ? 4
                : kb.digit5Key.wasPressedThisFrame || kb.numpad5Key.wasPressedThisFrame ? 5
                : kb.digit6Key.wasPressedThisFrame || kb.numpad6Key.wasPressedThisFrame ? 6 : 0;
        if (key == 0) return;

        // A loose organ, piece of meat or loop of gut under the mouse gets it instead
        Gib gib = Gib.Nearest(at, 0.25f);
        if (gib != null && (key == 1 || key == 2 || key == 4))
        {
            if (key == 4) gib.Burst(Vector2.up * 3f); else gib.Damage(at, key == 1 ? 22f : 55f, Vector2.up);
            last = key == 4 ? "Burst a piece" : "Cut a piece";
            return;
        }
        if ((key == 1 || key == 2 || key == 4) && Entrails.DamageAt(at, key == 4 ? 0.3f : 0.12f)) { last = "Cut the guts"; return; }

        StickmanController target = Closest(at);
        if (target == null) { last = "No stickman near the mouse"; return; }
        string part = target.PartNameAt(at);
        switch (key)
        {
            case 1: target.TestWound(at, 22f); last = $"Cut: {part}"; break;
            case 2: target.TestWound(at, 55f); last = $"Deep wound: {part}"; break;
            case 3: target.TestSever(at); last = $"Tore off: {part}"; break;
            case 4: target.TestGib(at); last = $"Blew apart: {part}"; break;
            case 5: target.TestDisembowel(); last = "Opened the belly"; break;
            case 6: target.TestRupture(at); last = "Tore him in half"; break;
        }
        if (keepAlive && key != 4 && key != 6 && !target.IsDead) target.SetHealth(target.MaxHealth);
    }

    private static StickmanController Closest(Vector2 at)
    {
        StickmanController best = null;
        float bestD = 3f;
        foreach (StickmanController s in StickmanController.All)
        {
            if (s == null || !s.IsReady) continue;
            float d = Vector2.Distance(s.SmoothPosition, at);
            if (d < bestD) { bestD = d; best = s; }
        }
        return best;
    }

    private void OnGUI()
    {
        if (!DebugOverlay.Show() || !showHelp) return;          // hidden unless F3
        if (style == null) style = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true };
        Rect r = new Rect(Screen.width - 260, 64, 250, 150);
        GUI.Box(r, GUIContent.none);
        GUI.Label(new Rect(r.x + 8, r.y + 4, r.width - 12, r.height),
            "<b>Gore test</b> (aim with the mouse)\n1 cut   2 deep wound\n3 tear off   4 blow apart\n5 open the belly   6 tear in half\nE explosion   R revive\n" +
            (last.Length > 0 ? $"<color=#ffcc66>{last}</color>" : ""), style);
    }
}
