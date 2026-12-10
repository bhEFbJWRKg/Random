using System.Collections.Generic;
using UnityEngine;

// A piece of meat from a body part that got blown apart. Created automatically. You don't add this yourself.
// Each piece is made from the body part's real pixels (skin, muscle and bone), flies off with the blast,
// bleeds for a few seconds, and splats blood wherever it hits.
public class Gib : MonoBehaviour
{
    [Tooltip("Most meat pieces in the world at once. The oldest disappear past this")]
    public static int MaxGibs = 160;
    // How wet pieces spawned right now are: 1 = fresh and bloody, 0 = bone dry (a decomposed body). Set it, spawn, set it back
    public static float NextWet = 1f;
    private float wet = 1f;
    private static readonly List<Gib> all = new List<Gib>();

    private Rigidbody2D rb;
    // Its pixels, kept so it can be cut, crushed, split and burst just like the body
    private int w, h, count, layer;
    private int d = 1;                                  // pixels per old pixel (StickmanBlood's detail): sizes scale by it
    private bool[] solid;
    private Color32[] col;
    private Texture2D tex;
    private Vector2 pivotPx;
    private float pixelSize;
    private BoxCollider2D box;
    private SpriteRenderer look;
    private bool dying;
    private float bleedLeft, dripT, stillT, trailLeft = 1.5f, trailT;
    private bool settled;

    public enum Piece { Bone, Meat, Organ, Bowel }

    // Loose anatomy flying out of a wound: shards of bone, chunks of meat, pieces of organ.
    // They have weight, tumble, bleed, and come to rest in the blood instead of vanishing
    public static void Pieces(Vector2 at, Vector2 baseVelocity, float force, float pixelSize, int layer, SpriteRenderer look, int bones, int meat, int organs)
    {
        for (int k = 0; k < bones + meat + organs; k++)
        {
            Piece kind = k < bones ? Piece.Bone : k < bones + meat ? Piece.Meat : (Random.value < 0.35f ? Piece.Bowel : Piece.Organ);
            var cells = new List<Vector2Int>();
            var colors = new List<Color32>();
            Anatomy.Piece((int)kind, StickmanBlood.CurrentDetail, cells, colors);
            var world = new List<Vector2>(cells.Count);
            foreach (Vector2Int c in cells) world.Add(at + new Vector2(c.x, c.y) * pixelSize);
            var mine = new List<int>(cells.Count);
            for (int i = 0; i < cells.Count; i++) mine.Add(i);
            Spawn(mine, world, colors, cells, pixelSize, Random.Range(0f, 360f), at - Random.insideUnitCircle * 0.1f, baseVelocity, force, layer, look);
        }
    }

    // A piece made from given pixels (cells in a grid, any order). Used for the hand-drawn organs
    public static void SpawnPixels(List<Vector2Int> cells, List<Color32> colors, Vector2 at, float pixelSize, float angle,
                                   Vector2 from, Vector2 baseVelocity, float force, int layer, SpriteRenderer look)
    {
        if (cells.Count == 0) return;
        var world = new List<Vector2>(cells.Count);
        foreach (Vector2Int c in cells) world.Add(at + new Vector2(c.x, c.y) * pixelSize);
        var mine = new List<int>(cells.Count);
        for (int i = 0; i < cells.Count; i++) mine.Add(i);
        Spawn(mine, world, colors, cells, pixelSize, angle, from, baseVelocity, force, layer, look);
    }

    // Splits the pixels into a handful of chunks and throws them away from 'from'
    public static void Burst(List<Vector2> world, List<Color32> colors, List<Vector2Int> cells, float pixelSize, float angle,
                             Vector2 from, Vector2 baseVelocity, float force, int layer, SpriteRenderer look)
    {
        int n = world.Count;
        if (n == 0) return;
        int pieces = Mathf.Clamp(n / 14, 3, 10);

        // Seeds spread through the part; every pixel joins the nearest one, giving jagged chunks
        var seeds = new List<Vector2Int>();
        for (int k = 0; k < pieces; k++) seeds.Add(cells[Random.Range(0, n)]);
        var owner = new int[n];
        for (int i = 0; i < n; i++)
        {
            int best = 0; float bestD = float.MaxValue;
            for (int k = 0; k < seeds.Count; k++)
            {
                int dx = cells[i].x - seeds[k].x, dy = cells[i].y - seeds[k].y;
                float d = dx * dx + dy * dy + Random.value * 4f;   // a little noise for ragged edges
                if (d < bestD) { bestD = d; best = k; }
            }
            owner[i] = best;
        }

        for (int k = 0; k < seeds.Count; k++)
        {
            var mine = new List<int>();
            for (int i = 0; i < n; i++) if (owner[i] == k) mine.Add(i);
            if (mine.Count < 2) continue;
            Spawn(mine, world, colors, cells, pixelSize, angle, from, baseVelocity, force, layer, look);
        }
    }

    private static void Spawn(List<int> mine, List<Vector2> world, List<Color32> colors, List<Vector2Int> cells, float pixelSize, float angle,
                              Vector2 from, Vector2 baseVelocity, float force, int layer, SpriteRenderer look)
    {
        while (all.Count >= Mathf.Max(1, MaxGibs))
        {
            Gib old = all[0];
            all.RemoveAt(0);
            if (old != null) Destroy(old.gameObject);
        }

        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        Vector2 center = Vector2.zero, avgCell = Vector2.zero;
        foreach (int i in mine)
        {
            Vector2Int c = cells[i];
            minX = Mathf.Min(minX, c.x); minY = Mathf.Min(minY, c.y);
            maxX = Mathf.Max(maxX, c.x); maxY = Mathf.Max(maxY, c.y);
            center += world[i];
            avgCell += new Vector2(c.x, c.y);
        }
        center /= mine.Count;
        avgCell /= mine.Count;
        int w = maxX - minX + 1, h = maxY - minY + 1;

        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels32(new Color32[w * h]);
        foreach (int i in mine) tex.SetPixel(cells[i].x - minX, cells[i].y - minY, colors[i]);
        tex.Apply();

        var go = new GameObject("Gib");
        go.layer = layer;
        go.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, 0f, angle));
        var sr = go.AddComponent<SpriteRenderer>();
        Vector2 pivot = new Vector2((avgCell.x - minX + 0.5f) / w, (avgCell.y - minY + 0.5f) / h);
        sr.sprite = Sprite.Create(tex, new Rect(0, 0, w, h), pivot, 1f / pixelSize, 0, SpriteMeshType.FullRect);
        if (look != null)
        {
            sr.sharedMaterial = StickmanBlood.Unlit(look.sharedMaterial);
            sr.sortingLayerID = look.sortingLayerID;
            sr.sortingOrder = look.sortingOrder;
        }

        var rb = go.AddComponent<Rigidbody2D>(); CollisionBubbles.Watch(rb);
        int dt = Mathf.Max(1, StickmanBlood.CurrentDetail);
        rb.mass = Mathf.Max(0.03f, mine.Count * 0.004f / (dt * dt));
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.angularDamping = 0.5f;
        var box = go.AddComponent<BoxCollider2D>();
        box.size = new Vector2(w, h) * pixelSize * 0.8f;
        box.offset = new Vector2((w * 0.5f - pivot.x * w), (h * 0.5f - pivot.y * h)) * pixelSize;
        box.sharedMaterial = new PhysicsMaterial2D("Gib") { friction = 0.9f, bounciness = 0.3f };   // one light bounce (then it goes dead, see below)

        Vector2 away = center - from;
        away = away.sqrMagnitude > 1e-4f ? away.normalized : Random.insideUnitCircle.normalized;
        rb.linearVelocity = baseVelocity + (away + Vector2.up * 0.3f) * force * Random.Range(0.5f, 1.2f) + Random.insideUnitCircle * 2f;
        rb.angularVelocity = Random.Range(-720f, 720f);

        var gib = go.AddComponent<Gib>();
        gib.rb = rb;
        gib.d = dt;
        gib.wet = Mathf.Clamp01(NextWet);
        gib.bleedLeft = Random.Range(2f, 5f) * gib.wet;
        gib.trailLeft = 1.5f * gib.wet;
        gib.w = w; gib.h = h; gib.count = mine.Count; gib.layer = layer; gib.look = look;
        gib.solid = new bool[w * h];
        gib.col = new Color32[w * h];
        foreach (int i in mine)
        {
            int k = (cells[i].y - minY) * w + (cells[i].x - minX);
            gib.solid[k] = true;
            gib.col[k] = colors[i];
        }
        gib.tex = tex;
        gib.pivotPx = new Vector2(pivot.x * w, pivot.y * h);
        gib.pixelSize = pixelSize;
        gib.box = box;
        all.Add(gib);
    }

    // ================= Destruction =================
    private static readonly Color32 Torn = new Color(0.36f, 0.03f, 0.05f);

    // The closest piece to a point (within reach), for testing
    public static Gib Nearest(Vector2 p, float reach)
    {
        Gib best = null;
        float bestD = reach;
        foreach (Gib g in all)
        {
            if (g == null || g.dying) continue;
            float d = Vector2.Distance(g.rb.position, p);
            if (d < bestD) { bestD = d; best = g; }
        }
        return best;
    }

    // An explosion: every piece in reach is thrown, and the close ones are torn up or burst
    public static void BlastAll(Vector2 center, float reach, float force, float damage)
    {
        foreach (Gib g in all.ToArray())
        {
            if (g == null || g.dying) continue;
            Vector2 p = g.rb.position;
            float d = Vector2.Distance(p, center);
            if (d > reach) continue;
            float k = 1f - d / reach;
            Vector2 dir = ((p - center).normalized + Vector2.up * 0.4f).normalized;
            g.rb.AddForce(dir * force * k * g.rb.mass, ForceMode2D.Impulse);
            g.Damage(Vector2.MoveTowards(p, center, 0.03f), damage * k * k * 2.5f, dir * force * k);   // soft tissue: blasts tear it apart
        }
    }

    // Tear into it here. Pixels in the wound are destroyed, the edge goes dark and bloody,
    // and if it comes apart, the pieces fly off as pieces of their own
    public void Damage(Vector2 world, float amount, Vector2 push)
    {
        if (this == null || dying || solid == null || amount <= 0f) return;
        Vector2 local = transform.InverseTransformPoint(world);
        float cx = local.x / pixelSize + pivotPx.x, cy = local.y / pixelSize + pivotPx.y;
        float r = Mathf.Clamp(0.5f + amount * 0.05f, 0.5f, 6f) * d;
        int ri = Mathf.CeilToInt(r + 1.5f * d), removed = 0;
        for (int y = Mathf.Max(0, Mathf.FloorToInt(cy) - ri); y <= Mathf.Min(h - 1, Mathf.FloorToInt(cy) + ri); y++)
            for (int x = Mathf.Max(0, Mathf.FloorToInt(cx) - ri); x <= Mathf.Min(w - 1, Mathf.FloorToInt(cx) + ri); x++)
            {
                int i = y * w + x;
                if (!solid[i]) continue;
                float dd = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                if (dd <= r && (dd < r * 0.7f || Random.value > 0.4f)) { solid[i] = false; removed++; }
                else if (dd <= r + 1.5f * this.d && wet > 0.05f) col[i] = Color32.Lerp(col[i], Torn, 0.5f * wet);   // torn, bloody edge
            }
        if (BloodSystem.Instance != null && removed > 0 && wet > 0.05f)
            BloodSystem.Instance.Spray(world, push.sqrMagnitude > 0.01f ? push.normalized : Vector2.up, Mathf.Clamp01(removed * 0.03f / (d * d)) * wet, rb.linearVelocity, 70f);
        count -= removed;
        if (removed > 0) Split(push); else Redraw();
    }

    // Burst it completely: torn through the middle into scraps
    public void Burst(Vector2 push)
    {
        if (dying) return;
        Vector2 c = transform.TransformPoint((new Vector2(w, h) * 0.5f - pivotPx) * pixelSize);
        Damage(c, 45f + Mathf.Max(w, h) * 4f, push);
    }

    // Whatever's still joined together stays as one piece; anything cut loose becomes its own piece
    private void Split(Vector2 push)
    {
        var seen = new bool[w * h];
        var pieces = new List<List<int>>();
        var stack = new Stack<int>();
        for (int i = 0; i < solid.Length; i++)
        {
            if (!solid[i] || seen[i]) continue;
            var piece = new List<int>();
            seen[i] = true; stack.Push(i);
            while (stack.Count > 0)
            {
                int j = stack.Pop();
                piece.Add(j);
                int x = j % w, y = j / w;
                if (x > 0 && solid[j - 1] && !seen[j - 1]) { seen[j - 1] = true; stack.Push(j - 1); }
                if (x < w - 1 && solid[j + 1] && !seen[j + 1]) { seen[j + 1] = true; stack.Push(j + 1); }
                if (y > 0 && solid[j - w] && !seen[j - w]) { seen[j - w] = true; stack.Push(j - w); }
                if (y < h - 1 && solid[j + w] && !seen[j + w]) { seen[j + w] = true; stack.Push(j + w); }
            }
            pieces.Add(piece);
        }
        pieces.Sort((a, b) => b.Count.CompareTo(a.Count));
        for (int p = 0; p < pieces.Count; p++)
        {
            List<int> piece = pieces[p];
            if (p == 0 && piece.Count >= 3) continue;              // the biggest part stays this piece
            foreach (int j in piece) solid[j] = false;
            if (piece.Count < 3 * d * d)
            {
                // Scraps too small to be a piece: a spatter of blood (or just dust, from dry bone)
                if (BloodSystem.Instance != null && Random.value < wet)
                    foreach (int j in piece) BloodSystem.Instance.Emit(PixelWorld(j), rb.linearVelocity + Random.insideUnitCircle * 2f, 1, false, 0.5f);
                continue;
            }
            var world = new List<Vector2>(piece.Count);
            var colors = new List<Color32>(piece.Count);
            var cells = new List<Vector2Int>(piece.Count);
            var mine = new List<int>(piece.Count);
            foreach (int j in piece)
            {
                mine.Add(cells.Count);
                world.Add(PixelWorld(j));
                colors.Add(col[j]);
                cells.Add(new Vector2Int(j % w, j / w));
            }
            float before = NextWet;
            NextWet = wet;                                       // the pieces are as wet as what they broke off
            Spawn(mine, world, colors, cells, pixelSize, transform.eulerAngles.z, (Vector2)transform.position, rb.linearVelocity,
                  Mathf.Clamp(push.magnitude * 0.5f, 1f, 6f), layer, look);
            NextWet = before;
        }
        count = pieces.Count > 0 && pieces[0].Count >= 3 * d * d ? pieces[0].Count : 0;
        if (count == 0) { dying = true; Destroy(gameObject); return; }
        rb.mass = Mathf.Max(0.03f, count * 0.004f / (d * d));
        Redraw();
    }

    private Vector2 PixelWorld(int i) => transform.TransformPoint((new Vector2(i % w + 0.5f, i / w + 0.5f) - pivotPx) * pixelSize);

    private void Redraw()
    {
        var px = new Color32[w * h];
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int i = 0; i < px.Length; i++)
        {
            if (!solid[i]) continue;
            px[i] = col[i];
            int x = i % w, y = i / w;
            minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
            minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
        }
        tex.SetPixels32(px);
        tex.Apply();
        if (maxX < 0 || box == null) return;
        box.size = new Vector2(maxX - minX + 1, maxY - minY + 1) * pixelSize * 0.85f;
        box.offset = (new Vector2((minX + maxX + 1) * 0.5f, (minY + maxY + 1) * 0.5f) - pivotPx) * pixelSize;
    }

    private void OnDestroy() => all.Remove(this);

    // Hitting something leaves a splat of blood
    private bool bounced;

    private void OnCollisionEnter2D(Collision2D c)
    {
        // First hit: it bounces once. After that it's dead weight: no more bounce, it slides to a stop and stays
        if (!bounced)
        {
            bounced = true;
            Collider2D own = GetComponent<Collider2D>();
            if (own != null) own.sharedMaterial = new PhysicsMaterial2D("Gib settled") { friction = 1f, bounciness = 0f };
            if (rb != null) { rb.linearDamping = 1.2f; rb.angularDamping = 4f; }
        }
        if (c.contactCount == 0 || BloodSystem.Instance == null) return;
        float speed = c.relativeVelocity.magnitude;
        if (speed < 1.5f) return;
        ContactPoint2D cp = c.GetContact(0);
        // Soft tissue hitting something hard (or something hard hitting it) splits and squashes
        float safe = 7f;
        if (speed > safe) Damage(cp.point, Mathf.Pow(speed - safe, 1.5f) * 4f, c.relativeVelocity * 0.3f);
        if (dying || rb == null) return;
        int drops = Mathf.RoundToInt(Mathf.Clamp(Mathf.RoundToInt(speed * 0.4f), 1, 5) * wet);
        for (int i = 0; i < drops; i++)
            BloodSystem.Instance.Emit(cp.point + cp.normal * 0.03f, rb.linearVelocity * 0.3f + Random.insideUnitCircle, 1);
    }

    // Bleeds for a few seconds after being torn off
    private void FixedUpdate()
    {
        using var perf = PerfLog.Time(this, "FixedUpdate");
        if (transform.position.y < -100f) { Destroy(gameObject); return; }
        // Came to rest: it lies in a little pool of its own blood
        if (!settled)
        {
            stillT = rb.linearVelocity.sqrMagnitude < 0.02f ? stillT + Time.fixedDeltaTime : 0f;
            if (stillT > 0.8f)
            {
                settled = true;
                if (BloodSystem.Instance != null && bleedLeft > 0f) BloodSystem.Instance.Pour(rb.position, 2);
            }
        }
        if (BloodSystem.Instance == null) return;
        // Flying fast: it leaves a trail of blood through the air
        if (!settled && trailLeft > 0f && rb.linearVelocity.sqrMagnitude > 6f)
        {
            trailLeft -= Time.fixedDeltaTime;
            trailT -= Time.fixedDeltaTime;
            if (trailT <= 0f)
            {
                trailT = 0.035f;
                BloodSystem.Instance.Emit(rb.position, rb.linearVelocity * 0.25f + Random.insideUnitCircle * 0.3f, 1, false, 0.35f);
            }
        }
        if (bleedLeft <= 0f) return;
        bleedLeft -= Time.fixedDeltaTime;
        dripT -= Time.fixedDeltaTime;
        if (dripT > 0f) return;
        dripT = Random.Range(0.15f, 0.5f);
        BloodSystem.Instance.Emit(rb.position, rb.linearVelocity * 0.5f, 1);
    }
}
