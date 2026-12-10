using System.Collections.Generic;
using UnityEngine;

// Flies around a corpse. Added and removed automatically by StickmanController, you don't add this yourself.
// They find a body within minutes, swarm it while it bloats and rots, land on it and take off again,
// and drift away once there's little left but bone.
public class CorpseFlies : MonoBehaviour
{
    private class Fly
    {
        public Transform t;
        public SpriteRenderer sr;
        public Vector2 pos, vel;
        public float turnT, landT, restT;
        public Vector2 landAt;
        public bool landed;
    }

    private readonly List<Fly> flies = new List<Fly>();
    private Rigidbody2D target;
    private float pixel = 1f / 64f, amount;
    private int maxFlies = 14;
    private static Sprite dot;
    private Collider2D[] body;

    public void Setup(Rigidbody2D torso, float pixelSize, int most)
    {
        target = torso;
        pixel = pixelSize * Mathf.Max(1, StickmanBlood.CurrentDetail);   // a fly stays the size of a fly at any detail
        maxFlies = most;
        body = GetComponentsInChildren<Collider2D>();
    }

    // 0 = none, 1 = a full swarm
    public void SetAmount(float k) => amount = Mathf.Clamp01(k);

    private void Update()
    {
        using var perf = PerfLog.Time(this, "Update");
        if (target == null) return;
        int want = Mathf.RoundToInt(maxFlies * amount);
        while (flies.Count < want) flies.Add(MakeFly());
        for (int i = flies.Count - 1; i >= want; i--)
        {
            Fly f = flies[i];
            // Leaving: fly off and disappear
            f.landed = false;
            f.vel += (f.pos - target.position).normalized * 2f * Time.deltaTime;
            f.pos += f.vel * Time.deltaTime;
            if ((f.pos - target.position).sqrMagnitude > 9f) { Destroy(f.t.gameObject); flies.RemoveAt(i); continue; }
            Place(f);
        }

        float dt = Time.deltaTime;
        Vector2 home = target.position;
        for (int i = 0; i < Mathf.Min(want, flies.Count); i++)
        {
            Fly f = flies[i];
            if (f.landed)
            {
                // Sitting on the body, the odd twitch
                f.restT -= dt;
                if (Random.value < dt * 2f) f.pos = f.landAt + Random.insideUnitCircle * pixel;
                if (f.restT <= 0f) { f.landed = false; f.vel = Random.insideUnitCircle.normalized * Random.Range(0.3f, 0.7f); }
                Place(f);
                continue;
            }
            // Buzzing: lazy, wandering loops with the odd change of direction, always circling back to the body
            f.turnT -= dt;
            if (f.turnT <= 0f)
            {
                f.turnT = Random.Range(0.15f, 0.45f);
                Vector2 toBody = home - f.pos;
                f.vel = Vector2.Lerp(Random.insideUnitCircle.normalized * Random.Range(0.35f, 0.9f), toBody * 0.8f, toBody.magnitude > 0.5f ? 0.5f : 0.15f);
            }
            f.pos += f.vel * dt;
            // Now and then one lands somewhere on him
            f.landT -= dt;
            if (f.landT <= 0f)
            {
                f.landT = Random.Range(1f, 3f);
                if (body != null && body.Length > 0)
                {
                    Collider2D c = body[Random.Range(0, body.Length)];
                    if (c != null && c.enabled)
                    {
                        Bounds b = c.bounds;
                        Vector2 spot = c.ClosestPoint(new Vector2(Random.Range(b.min.x, b.max.x), b.max.y + 0.2f));
                        f.landAt = spot;
                        f.pos = spot;
                        f.landed = true;
                        f.restT = Random.Range(1.5f, 5f);
                    }
                }
            }
            Place(f);
        }
    }

    // Snapped to the pixel grid, so a fly is one crisp pixel like everything else
    private void Place(Fly f)
    {
        Vector2 p = new Vector2(Mathf.Round(f.pos.x / pixel) * pixel, Mathf.Round(f.pos.y / pixel) * pixel);
        f.t.position = new Vector3(p.x, p.y, -0.01f);
    }

    private Fly MakeFly()
    {
        if (dot == null)
        {
            var tex = new Texture2D(1, 1) { filterMode = FilterMode.Point };
            tex.SetPixel(0, 0, Color.white);
            tex.Apply();
            dot = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        }
        var go = new GameObject("Fly");
        go.transform.SetParent(transform, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = dot;
        sr.color = new Color(0.07f, 0.07f, 0.06f);
        go.transform.localScale = Vector3.one * (pixel / Mathf.Max(1e-5f, transform.lossyScale.x));
        SpriteRenderer look = target != null ? target.GetComponent<SpriteRenderer>() : null;
        if (look != null) { sr.sortingLayerID = look.sortingLayerID; sr.sortingOrder = look.sortingOrder + 20; }
        // They arrive from somewhere off to the side
        Vector2 from = (target != null ? target.position : (Vector2)transform.position) + Random.insideUnitCircle.normalized * Random.Range(1.5f, 3f);
        var f = new Fly { t = go.transform, sr = sr, pos = from, turnT = 0f, landT = Random.Range(1f, 4f) };
        Place(f);
        return f;
    }

    private void OnDestroy()
    {
        foreach (Fly f in flies) if (f.t != null) Destroy(f.t.gameObject);
        flies.Clear();
    }
}
