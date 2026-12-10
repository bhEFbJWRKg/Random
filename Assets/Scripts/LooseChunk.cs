using System.Collections.Generic;
using UnityEngine;

// A piece of the world that's been cut loose (a wall with nothing under it, a roof whose walls are gone).
// It falls with real physics, hurts and crushes whoever it lands on, dents the ground when it's heavy and fast,
// and once it has come to rest it becomes part of the world again (no cost after that).
// Made by World. You don't add this yourself.
public class LooseChunk : MonoBehaviour
{
    private static readonly List<LooseChunk> all = new List<LooseChunk>();

    private World world;
    private Rigidbody2D rb;
    private SpriteRenderer sr;
    private Texture2D tex;
    private int w, h, count;
    private Vector2Int origin;                     // world pixel of the texture's corner when it broke off
    private byte[] mat;
    private Color32[] col;
    private float still, born;
    private readonly Dictionary<StickmanController, float> lastHit = new Dictionary<StickmanController, float>();

    public static void ClearAll()
    {
        foreach (LooseChunk c in all.ToArray()) if (c != null) Destroy(c.gameObject);
        all.Clear();
    }

    public static void Spawn(World world, List<Vector2Int> cells, List<byte> mats, List<Color32> cols, int most)
    {
        // too many falling at once: the oldest crumbles away
        while (all.Count >= Mathf.Max(1, most))
        {
            LooseChunk old = all[0];
            all.RemoveAt(0);
            if (old != null) old.Crumble();
        }
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (Vector2Int c in cells) { minX = Mathf.Min(minX, c.x); minY = Mathf.Min(minY, c.y); maxX = Mathf.Max(maxX, c.x); maxY = Mathf.Max(maxY, c.y); }
        int w = maxX - minX + 1, h = maxY - minY + 1;
        var go = new GameObject("Falling piece");
        go.layer = world.gameObject.layer;
        var lc = go.AddComponent<LooseChunk>();
        lc.world = world; lc.w = w; lc.h = h; lc.origin = new Vector2Int(minX, minY); lc.count = cells.Count;
        lc.mat = new byte[w * h]; lc.col = new Color32[w * h];
        float kg = 0f, area = 1f / (world.Settings.ppm * world.Settings.ppm);
        for (int k = 0; k < cells.Count; k++)
        {
            int i = (cells[k].y - minY) * w + cells[k].x - minX;
            lc.mat[i] = mats[k]; lc.col[i] = cols[k];
            kg += WorldGen.Density(mats[k]) * area;
        }
        go.transform.position = new Vector3(minX / world.PPU, minY / world.PPU, 0f);
        lc.tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        lc.tex.SetPixels32(lc.col);
        lc.tex.Apply();
        lc.sr = go.AddComponent<SpriteRenderer>();
        lc.sr.sprite = Sprite.Create(lc.tex, new Rect(0, 0, w, h), Vector2.zero, world.PPU, 0, SpriteMeshType.FullRect);
        SpriteRenderer template = world.GetComponentInChildren<SpriteRenderer>();
        if (template != null) { lc.sr.sharedMaterial = template.sharedMaterial; lc.sr.sortingLayerID = template.sortingLayerID; lc.sr.sortingOrder = template.sortingOrder + 1; }
        lc.BuildCollider();
        lc.rb = go.AddComponent<Rigidbody2D>(); CollisionBubbles.Watch(lc.rb);   // (ground under it from its first step)
        lc.rb.mass = Mathf.Max(1f, kg);
        lc.rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        lc.rb.angularDamping = 0.3f;
        lc.rb.linearVelocity = Vector2.down * 0.2f;
        lc.born = Time.time;
        all.Add(lc);
    }

    // Its outline: the outer edge of its pixels (cells of 2x2), as polygons
    private void BuildCollider()
    {
        const int cell = 2;
        int n = Mathf.CeilToInt(w / (float)cell), m = Mathf.CeilToInt(h / (float)cell);
        bool S(int x, int y)
        {
            if (x < 0 || y < 0 || x >= n || y >= m) return false;
            int cnt = 0;
            for (int dy = 0; dy < cell; dy++) for (int dx = 0; dx < cell; dx++)
                {
                    int px = x * cell + dx, py = y * cell + dy;
                    if (px < w && py < h && mat[py * w + px] != 0) cnt++;
                }
            return cnt > 0;
        }
        int W = n + 1;
        var outs = new Dictionary<int, List<int>>();
        var edges = new List<(int a, int b)>();
        void AddE(int a, int b) { if (!outs.TryGetValue(a, out var l)) outs[a] = l = new List<int>(); l.Add(edges.Count); edges.Add((a, b)); }
        for (int y = 0; y < m; y++)
            for (int x = 0; x < n; x++)
            {
                if (!S(x, y)) continue;
                if (!S(x, y - 1)) AddE(y * W + x, y * W + x + 1);
                if (!S(x + 1, y)) AddE(y * W + x + 1, (y + 1) * W + x + 1);
                if (!S(x, y + 1)) AddE((y + 1) * W + x + 1, (y + 1) * W + x);
                if (!S(x - 1, y)) AddE((y + 1) * W + x, y * W + x);
            }
        var used = new bool[edges.Count];
        var paths = new List<Vector2[]>();
        float scale = cell / world.PPU;
        for (int id = 0; id < edges.Count; id++)
        {
            if (used[id]) continue;
            var pts = new List<Vector2>();
            int cur = id;
            while (cur >= 0 && !used[cur])
            {
                used[cur] = true;
                var (a, b) = edges[cur];
                pts.Add(new Vector2(a % W, a / W));
                cur = -1;
                if (outs.TryGetValue(b, out var l)) foreach (int nid in l) if (!used[nid]) { cur = nid; break; }
            }
            // keep only outer outlines (counter-clockwise); holes don't matter for something falling
            float areaSigned = 0f;
            for (int k = 0; k < pts.Count; k++) { Vector2 p0 = pts[k], p1 = pts[(k + 1) % pts.Count]; areaSigned += p0.x * p1.y - p1.x * p0.y; }
            if (areaSigned <= 0f || pts.Count < 3) continue;
            // drop points in the middle of straight runs
            var keep = new List<Vector2>();
            for (int k = 0; k < pts.Count; k++)
            {
                Vector2 p0 = pts[(k - 1 + pts.Count) % pts.Count], p1 = pts[k], p2 = pts[(k + 1) % pts.Count];
                if (Mathf.Abs((p1.x - p0.x) * (p2.y - p1.y) - (p1.y - p0.y) * (p2.x - p1.x)) > 0.01f) keep.Add(p1 * scale);
            }
            if (keep.Count >= 3) paths.Add(keep.ToArray());
        }
        var pc = gameObject.AddComponent<PolygonCollider2D>();
        pc.pathCount = paths.Count;
        for (int k = 0; k < paths.Count; k++) pc.SetPath(k, paths[k]);
        pc.sharedMaterial = new PhysicsMaterial2D("Rubble") { friction = 0.8f, bounciness = 0.05f };
    }

    private void FixedUpdate()
    {
        using var perf = PerfLog.Time(this, "FixedUpdate");
        if (rb == null) return;
        if (transform.position.y < -500f) { Destroy(gameObject); return; }
        still = rb.linearVelocity.sqrMagnitude < 0.01f * world.UnitsPerMetre && Mathf.Abs(rb.angularVelocity) < 6f ? still + Time.fixedDeltaTime : 0f;
        if (still > 1.2f && Time.time - born > 1f) Settle();
    }

    // At rest: its pixels go back into the world where it lies (rotated as it landed), and this object goes
    private void Settle()
    {
        var cells = new List<Vector2Int>(count);
        var mats = new List<byte>(count);
        float ppu = world.PPU;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                byte m = mat[y * w + x];
                if (m == 0) continue;
                Vector2 wp = transform.TransformPoint(new Vector2((x + 0.5f) / ppu, (y + 0.5f) / ppu));
                cells.Add(world.ToPx(wp));
                mats.Add(m);
            }
        world.Put(cells, mats);
        all.Remove(this);
        Destroy(gameObject);
    }

    public void Crumble()
    {
        var bits = new List<(Vector2, Color32)>();
        for (int y = 0; y < h; y += 2)
            for (int x = 0; x < w; x += 2)
                if (mat[y * w + x] != 0) bits.Add((transform.TransformPoint(new Vector2((x + 0.5f) / world.PPU, (y + 0.5f) / world.PPU)), col[y * w + x]));
        WorldFX.Debris(bits, transform.position, 0.4f);
        all.Remove(this);
        Destroy(gameObject);
    }

    // Is this world point one of its pixels? (and which colour)
    public bool PixelAt(Vector2 world, out int i)
    {
        Vector2 local = transform.InverseTransformPoint(world);
        int x = Mathf.FloorToInt(local.x * this.world.PPU), y = Mathf.FloorToInt(local.y * this.world.PPU);
        i = y * w + x;
        return x >= 0 && y >= 0 && x < w && y < h && mat[i] != 0;
    }

    // Blood landing on it stains it (and stays on it when it settles: only while it's falling)
    public void PaintBlood(Vector2 point, Vector2 velocity, Color32 blood, int size)
    {
        Vector2 local = transform.InverseTransformPoint(point);
        int cx = Mathf.FloorToInt(local.x * world.PPU), cy = Mathf.FloorToInt(local.y * world.PPU);
        int r = Mathf.Max(1, size);
        bool any = false;
        for (int y = cy - r; y <= cy + r; y++)
            for (int x = cx - r; x <= cx + r; x++)
            {
                if (x < 0 || y < 0 || x >= w || y >= h || mat[y * w + x] == 0) continue;
                col[y * w + x] = Color32.Lerp(col[y * w + x], blood, 0.7f);
                any = true;
            }
        if (any) { tex.SetPixels32(col); tex.Apply(); }
    }

    private void OnCollisionEnter2D(Collision2D c)
    {
        if (c.contactCount == 0) return;
        Vector2 point = c.GetContact(0).point;
        StickmanController s = StickmanController.FromCollider(c.collider);
        float upm = world.UnitsPerMetre;
        if (s != null)
        {
            float speed = rb.linearVelocity.magnitude / upm;                 // m/s
            if (speed < 2f) return;
            if (lastHit.TryGetValue(s, out float t) && Time.time - t < 0.3f) return;
            lastHit[s] = Time.time;
            float damage = speed * rb.mass * 0.02f;
            Vector2 push = rb.linearVelocity * Mathf.Clamp01(rb.mass / (rb.mass + 80f));
            WorldFX.Later(() => { if (s != null) s.TakeHit(push, damage, point); });
            return;
        }
    }

    // Resting on him: crushed
    private void OnCollisionStay2D(Collision2D c)
    {
        if (rb.mass < 40f || c.contactCount == 0) return;
        StickmanController s = StickmanController.FromCollider(c.collider);
        if (s == null) return;
        Vector2 point = c.GetContact(0).point;
        if (point.y > rb.worldCenterOfMass.y) return;                       // only what's under it
        float dmg = rb.mass * 0.05f * Time.fixedDeltaTime;
        WorldFX.Later(() => { if (s != null) s.Crush(dmg, point); });
    }

    private void OnDestroy()
    {
        all.Remove(this);
        if (tex != null) Destroy(tex);
    }
}
