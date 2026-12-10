using System.Collections.Generic;
using UnityEngine;

// Intestines spilling out of a torn-open belly. Created automatically by StickmanController. You don't add this yourself.
// A chain of short, soft segments joined end to end: it slides out of the wound, hangs from the body and swings
// with every move, drips and smears blood, tears loose if it's yanked hard enough, and settles in the blood on the floor.
public class Entrails : MonoBehaviour
{
    [Tooltip("Most entrail segments in the world at once. The oldest chains disappear past this")]
    public static int MaxSegments = 320;
    private static readonly List<Entrails> chains = new List<Entrails>();
    private static Sprite segSprite, segSpriteDark, colonSprite, colonSpriteDark;

    private readonly List<Rigidbody2D> segs = new List<Rigidbody2D>();
    private HingeJoint2D anchorJoint;
    private float bornTime, dripT;

    private static int TotalSegments()
    {
        int n = 0;
        foreach (Entrails c in chains) if (c != null) n += c.segs.Count;
        return n;
    }

    // Spills a coil of intestine from 'at' on 'body', pushing out along 'outward'
    // colon = the large intestine: shorter, much thicker, darker, with pouched segments
    public static void Spill(Rigidbody2D body, Vector2 at, Vector2 outward, float pixelSize, int layer, SpriteRenderer look, IList<Collider2D> ignore, bool colon = false)
    {
        pixelSize *= Mathf.Max(1, StickmanBlood.CurrentDetail);           // sized by the body's old pixel, whatever its detail
        int count = colon ? Random.Range(7, 11) : Random.Range(16, 24);   // small intestine: long enough to hang from the belly to the floor
        while (chains.Count > 0 && TotalSegments() + count > MaxSegments)
        {
            Entrails old = chains[0];
            chains.RemoveAt(0);
            if (old != null) Destroy(old.gameObject);
        }
        MakeSprites();

        var root = new GameObject("Entrails");
        root.layer = layer;
        var e = root.AddComponent<Entrails>();
        e.bornTime = Time.time;
        chains.Add(e);

        float spacing = pixelSize * (colon ? 4.5f : 3f);
        float radius = pixelSize * (colon ? 2.8f : 1.9f);
        if (outward.sqrMagnitude < 1e-4f) outward = Vector2.down;
        outward.Normalize();
        Vector2 side = new Vector2(-outward.y, outward.x);
        Vector2 pos = at;
        Rigidbody2D prev = null;
        var mat = new PhysicsMaterial2D("Guts") { friction = 0.6f, bounciness = 0f };
        var cols = new List<Collider2D>();
        for (int k = 0; k < count; k++)
        {
            var go = new GameObject("Gut");
            go.layer = layer;
            go.transform.SetParent(root.transform, true);
            // Coiled in the belly: the chain starts bunched and curls out
            float curl = Mathf.Sin(k * 1.3f) * spacing * 0.8f;
            pos = at + outward * (spacing * 0.5f * k * 0.6f) + side * curl;
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = colon ? (k % 2 == 1 ? colonSpriteDark : colonSprite) : (k % 3 == 2 ? segSpriteDark : segSprite);
            if (look != null)
            {
                sr.sharedMaterial = StickmanBlood.Unlit(look.sharedMaterial);
                sr.sortingLayerID = look.sortingLayerID;
                sr.sortingOrder = look.sortingOrder + 1;          // in front of the body: spilling out of it
            }
            go.transform.localScale = Vector3.one * (pixelSize * 32f);   // the sprite is made at 32 pixels per unit

            var rb = go.AddComponent<Rigidbody2D>(); CollisionBubbles.Watch(rb);
            rb.mass = colon ? 0.09f : 0.05f;
            rb.linearDamping = 0.6f;
            rb.angularDamping = 2f;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.linearVelocity = body.linearVelocity + outward * Random.Range(0.8f, 1.8f) + Random.insideUnitCircle * 0.4f;
            var col = go.AddComponent<CircleCollider2D>();
            col.radius = radius / go.transform.localScale.x;
            col.sharedMaterial = mat;
            cols.Add(col);

            var j = go.AddComponent<HingeJoint2D>();
            j.autoConfigureConnectedAnchor = false;
            j.anchor = Vector2.zero;
            if (prev == null)
            {
                // Still attached inside the body
                j.connectedBody = body;
                j.connectedAnchor = body.transform.InverseTransformPoint(at);
                j.breakForce = 18f;                              // yanked hard enough, it tears loose
                e.anchorJoint = j;
            }
            else
            {
                j.connectedBody = prev;
                Vector2 mid = Vector2.Lerp(prev.transform.position, pos, 0.5f);   // the joint sits halfway between the two
                j.connectedAnchor = prev.transform.InverseTransformPoint(mid);
                j.anchor = go.transform.InverseTransformPoint(mid);
                j.useLimits = true;
                j.limits = new JointAngleLimits2D { min = -40f, max = 40f };   // soft, but it holds a curve
                j.breakForce = 60f;
            }
            j.enableCollision = false;
            e.segs.Add(rb);
            prev = rb;
        }
        // Don't tangle with the body it came out of, or with itself
        foreach (Collider2D c in cols)
        {
            if (ignore != null) foreach (Collider2D b in ignore) if (b != null) Physics2D.IgnoreCollision(c, b);
            foreach (Collider2D c2 in cols) if (c2 != c) Physics2D.IgnoreCollision(c, c2);
        }
        if (BloodSystem.Instance != null) BloodSystem.Instance.Spray(at, outward + Vector2.down * 0.3f, 0.35f, body.linearVelocity, 40f);
    }

    // A loop of intestine: pink, rounded, with a wet highlight and a darker underside (32 pixels per unit)
    private static void MakeSprites()
    {
        if (segSprite != null) return;
        segSprite = Make(new Color(0.78f, 0.45f, 0.45f), new Color(0.52f, 0.22f, 0.26f), 6);
        segSpriteDark = Make(new Color(0.66f, 0.34f, 0.36f), new Color(0.44f, 0.17f, 0.2f), 6);
        colonSprite = Make(new Color(0.7f, 0.42f, 0.38f), new Color(0.46f, 0.22f, 0.22f), 9);
        colonSpriteDark = Make(new Color(0.6f, 0.34f, 0.32f), new Color(0.4f, 0.17f, 0.18f), 9);
    }

    private static Sprite Make(Color body, Color shade, int s)
    {
        // A fat, rounded loop of bowel: dark crease along the bottom and one end, a bright wet shine on top
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var px = new Color[s * s];
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float half = (s - 1) * 0.5f;
                float dx = (x - half) / (s * 0.5f), dy = (y - half) / (s * 0.4f);
                if (dx * dx + dy * dy > 1.05f) { px[y * s + x] = Color.clear; continue; }
                Color c = y <= 1 ? shade : body;
                if (x == 0 || x == s - 1) c = Color.Lerp(c, shade, 0.6f);                // where it folds into the next loop
                if (y == Mathf.RoundToInt(s * 0.7f) && x >= s / 3 && x <= s / 2) c = Color.Lerp(body, Color.white, 0.4f); // wet shine
                px[y * s + x] = c;
            }
        tex.SetPixels(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 32f, 0, SpriteMeshType.FullRect);
    }

    private void OnDestroy() => chains.Remove(this);

    // Cut or burst the gut segments near a point (the chain comes apart there)
    public static bool DamageAt(Vector2 at, float radius)
    {
        bool any = false;
        foreach (Entrails e in chains.ToArray())
        {
            if (e == null) continue;
            foreach (Rigidbody2D s in e.segs.ToArray())
            {
                if (s == null || Vector2.Distance(s.position, at) > radius) continue;
                if (BloodSystem.Instance != null) BloodSystem.Instance.Spray(s.position, Vector2.up, 0.15f, s.linearVelocity, 80f);
                e.segs.Remove(s);
                Destroy(s.gameObject);
                any = true;
            }
        }
        return any;
    }

    // An explosion throws the guts around, and shreds the ones right in it
    public static void BlastAll(Vector2 center, float reach, float force)
    {
        DamageAt(center, reach * 0.3f);
        foreach (Entrails e in chains.ToArray())
        {
            if (e == null) continue;
            foreach (Rigidbody2D s in e.segs)
            {
                if (s == null) continue;
                float d = Vector2.Distance(s.position, center);
                if (d > reach) continue;
                s.AddForce(((s.position - center).normalized + Vector2.up * 0.3f) * force * (1f - d / reach) * s.mass, ForceMode2D.Impulse);
            }
        }
    }

    // Drips for a while, smears where it drags along the ground
    private void FixedUpdate()
    {
        using var perf = PerfLog.Time(this, "FixedUpdate");
        segs.RemoveAll(r => r == null);
        if (segs.Count == 0) { Destroy(gameObject); return; }
        if (segs[0].position.y < -100f) { Destroy(gameObject); return; }
        if (BloodSystem.Instance == null) return;
        float age = Time.time - bornTime;
        if (age > 25f) return;
        dripT -= Time.fixedDeltaTime;
        if (dripT > 0f) return;
        dripT = Random.Range(0.25f, 0.8f) * (1f + age * 0.15f);         // slows to an ooze
        Rigidbody2D s = segs[Random.Range(0, segs.Count)];
        if (s.linearVelocity.sqrMagnitude < 0.05f) BloodSystem.Instance.Pour(s.position, 1);
        else BloodSystem.Instance.Emit(s.position, s.linearVelocity * 0.4f, 1, false, 0.5f);
    }
}
