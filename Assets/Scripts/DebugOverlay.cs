using UnityEngine;
using UnityEngine.InputSystem;

// The test read-outs on screen (health and body stats, the gore test keys, the coordinates) are hidden.
// Press F3 in the Game view to show or hide them. You don't add this anywhere.
public static class DebugOverlay
{
    public static bool Visible;
    private static int checkedFrame = -1;

    // Call at the top of OnGUI: handles F3 (once per frame, however many scripts call it)
    public static bool Show()
    {
        if (checkedFrame != Time.frameCount)
        {
            checkedFrame = Time.frameCount;
            if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame) Visible = !Visible;
        }
        return Visible;
    }
}
