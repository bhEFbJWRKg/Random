using System.Collections.Generic;
using UnityEngine;

// Flying debris and dust from the world breaking. A fixed pool of little pixel sprites, moved by hand
// (no physics bodies), so even a big blast costs almost nothing. Created automatically. You don't add this yourself.
// Also runs small jobs on the next frame (things that can't happen inside a physics callback).
[DefaultExecutionOrder(310)]
public class WorldFX : MonoBehaviour
{
    private const int Max = 700;

    private struct Bit { public Vector2 pos, vel; public float life, size, spin; public bool dust, alive; }
    private readonly Bit[] bits = new Bit[Max];
    private readonly SpriteRenderer[] views = new SpriteRenderer[Max];
    private int next;
    private Sprite pixel;
    private readonly List<System.Action> later = new List<System.Action>(), running = new List<System.Action>();

    private static WorldFX instance;
    private static WorldFX I
    {
        get
        {
            if (instance == null) instance = new GameObject("World FX").AddComponent<WorldFX>();
            return instance;
        }
    }

    // Runs on the next frame
    public static void Later(System.Action a) { if (a != null) I.later.Add(a); }

    private void Awake()
    {
        instance = this;
        var tex = new Texture2D(1, 1) { filterMode = FilterMode.Point };
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();
        pixel = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        World w = World.Instance;
        SpriteRenderer template = w != null ? w.GetComponentInChildren<SpriteRenderer>() : null;
        for (int i = 0; i < Max; i++)
        {
            var go = new GameObject("bit");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = pixel;
            if (template != null) { sr.sharedMaterial = template.sharedMaterial; sr.sortingLayerID = template.sortingLayerID; }
            sr.sortingOrder = 5;
            sr.enabled = false;
            views[i] = sr;
        }
    }

    // Pieces of what was destroyed fly out from the middle of it
    public static void Debris(List<(Vector2 pos, Color32 col)> from, Vector2 centre, float power)
    {
        if (from == null || from.Count == 0) return;
        World w = World.Instance;
        float upm = w != null ? w.UnitsPerMetre : 1f, px = w != null ? w.PixelSize : 0.03f;
        int take = Mathf.Min(from.Count, 140);
        for (int k = 0; k < take; k++)
        {
            var (pos, col) = from[Random.Range(0, from.Count)];
            Vector2 away = pos - centre;
            away = away.sqrMagnitude > 1e-6f ? away.normalized : Random.insideUnitCircle.normalized;
            Vector2 vel = (away * Random.Range(1f, 6f) * Mathf.Clamp(power, 0.3f, 4f) + Vector2.up * Random.Range(0f, 4f)) * upm;
            I.Spawn(pos, vel, col, px * Random.Range(1f, 2.6f), Random.Range(0.8f, 2.2f), false);
        }
    }

    // A puff of dust that drifts up and fades
    public static void Dust(Vector2 at, float radius, int count)
    {
        World w = World.Instance;
        float upm = w != null ? w.UnitsPerMetre : 1f, px = w != null ? w.PixelSize : 0.03f;
        for (int k = 0; k < count; k++)
        {
            Vector2 p = at + Random.insideUnitCircle * radius;
            Color32 c = new Color32(130, 122, 110, 110);
            I.Spawn(p, (Random.insideUnitCircle * 0.6f + Vector2.up * 0.4f) * upm, c, px * Random.Range(4f, 9f), Random.Range(0.8f, 1.8f), true);
        }
    }

    private void Spawn(Vector2 pos, Vector2 vel, Color32 col, float size, float life, bool dust)
    {
        int i = next;
        next = (next + 1) % Max;
        bits[i] = new Bit { pos = pos, vel = vel, life = life, size = size, spin = Random.Range(-360f, 360f), dust = dust, alive = true };
        SpriteRenderer sr = views[i];
        sr.color = col;
        sr.transform.position = pos;
        sr.transform.localScale = Vector3.one * size;
        sr.enabled = true;
    }

    private void Update()
    {
        using var perf = PerfLog.Time(this, "Update");
        if (later.Count > 0)
        {
            running.Clear(); running.AddRange(later); later.Clear();
            foreach (System.Action a in running) { try { a(); } catch (System.Exception e) { Debug.LogException(e); } }
        }
        float dt = Time.deltaTime;
        World w = World.Instance;
        float g = 9.81f * (w != null ? w.UnitsPerMetre : 1f);
        for (int i = 0; i < Max; i++)
        {
            if (!bits[i].alive) continue;
            ref Bit b = ref bits[i];
            b.life -= dt;
            SpriteRenderer sr = views[i];
            if (b.life <= 0f) { b.alive = false; sr.enabled = false; continue; }
            if (b.dust)
            {
                b.vel *= 1f - 1.5f * dt;
                b.pos += b.vel * dt;
                b.size *= 1f + 0.6f * dt;
                Color c = sr.color; c.a = Mathf.Min(c.a, b.life * 0.35f); sr.color = c;
            }
            else
            {
                b.vel.y -= g * dt;
                Vector2 np = b.pos + b.vel * dt;
                if (World.SolidAt(np)) { b.vel = new Vector2(b.vel.x * 0.3f, -b.vel.y * 0.2f); if (b.vel.sqrMagnitude < 0.05f) b.vel = Vector2.zero; }
                else b.pos = np;
                if (b.life < 0.4f) { Color c = sr.color; c.a = b.life / 0.4f; sr.color = c; }
            }
            sr.transform.position = b.pos;
            sr.transform.localScale = Vector3.one * b.size;
        }
    }
}
