// The one look for everything made of Ooze's slime: his liquid body, the blob he slides on, drips, globs, the wave,
// puddles and drops of it. All of them draw with this one material (HumanGoo.shader), never with the body shader's
// special modes, so the slime can't come out a different colour when other parts of the game change.
using UnityEngine;

public static class SlimeLook
{
    static Material mat; static float nextTry = -1f;
    // made when first needed, and again whenever it's gone (Unity throws away materials made in play when play stops)
    public static Material Mat
    {
        get
        {
            if (mat != null) return mat;
            if (Time.realtimeSinceStartup < nextTry && nextTry - Time.realtimeSinceStartup < 2f) return null;
            nextTry = Time.realtimeSinceStartup + 1f;
            var sh = Shader.Find("Human/Goo");
            if (sh != null) mat = new Material(sh) { name = "Slime", enableInstancing = true };
            return mat;
        }
    }
    // the colour it falls back to without the shader (a plain tinted puddle)
    public static readonly Color Fallback = new Color(0.02f, 0.62f, 0.02f);
}
