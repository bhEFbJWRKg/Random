using System.Collections.Generic;
using UnityEngine;

// Every organ as its own high-resolution picture (the same drawing as inside the body, see Anatomy), at real scale next to the body (a heart is about the size of a fist).
// They're spawned as Gibs: they fly out with force, tumble, trail blood, bounce once and settle in the pool.
// Used by StickmanController when a body is torn open. You don't add this yourself.
public static class Organs
{
    public enum Kind { Heart, LungLeft, LungRight, Liver, Stomach, KidneyLeft, KidneyRight, Spleen, Bladder, Brain, EyeLeft, EyeRight }

    // Throw this organ out of 'at' (one body, one of each: the caller keeps track)
    public static void Spawn(Kind kind, Vector2 at, Vector2 baseVelocity, Vector2 away, float force, float pixelSize, int layer, SpriteRenderer look)
    {
        int art;
        switch (kind)
        {
            case Kind.Heart: art = 0; break;
            case Kind.LungLeft: case Kind.LungRight: art = 1; break;
            case Kind.Liver: art = 2; break;
            case Kind.Stomach: art = 3; break;
            case Kind.KidneyLeft: case Kind.KidneyRight: art = 4; break;
            case Kind.Spleen: art = 5; break;
            case Kind.Bladder: art = 6; break;
            case Kind.Brain: art = 7; break;
            default: art = 8; break;
        }
        bool mirror = kind == Kind.LungRight || kind == Kind.KidneyRight || kind == Kind.EyeRight;
        var cells = new List<Vector2Int>();
        var colors = new List<Color32>();
        // drawn at the body's detail, so it's as sharp as the body it came out of (pixelSize is already the body's pixel)
        Anatomy.OrganPicture(art, StickmanBlood.CurrentDetail, mirror, cells, colors);
        if (away.sqrMagnitude < 1e-4f) away = Random.insideUnitCircle.normalized;
        Gib.SpawnPixels(cells, colors, at, pixelSize, Random.Range(0f, 360f), at - away.normalized * 0.2f, baseVelocity, force, layer, look);
    }
}
