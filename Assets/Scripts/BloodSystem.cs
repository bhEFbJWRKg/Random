using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Blood in the world: flying drops, and the blood they leave behind, which behaves like a liquid.
// Put this on an empty GameObject in your scene (for example "Blood") at position 0,0,0.
// Anything calls BloodSystem.Instance.Spray(...) to make blood.
//
// How it behaves:
//   Drops fly with real gravity and air drag. Fast, glancing drops streak in the direction they flew; slow ones leave
//   round dots; hard hits throw a fine mist; drops landing fast in a puddle splash a little back up.
//   Blood on the ground is a liquid film: where there's more than a thin coat, it flows. It spreads sideways across flat
//   ground, runs downhill, pools in dips, runs down walls, and drips off edges and overhangs.
//   It thickens and stops flowing as it clots (about 30 s), then dries from red to dark brown.
//   Rubble soaks it up instead of letting it run.
//   When the ground under a stain is destroyed or breaks away, the blood goes with the falling piece, or falls itself.
public class BloodSystem : MonoBehaviour
{
    public static BloodSystem Instance { get; private set; }

    [Header("How much blood")]
    [Tooltip("Multiplies every spray. 0 = no blood, 1 = normal, 3 = a lot")]
    [SerializeField, Range(0f, 5f)] private float bloodAmount = 1f;
    [Tooltip("Drops in the smallest spray (a light hit)")]
    [SerializeField] private int dropsPerSprayMin = 6;
    [Tooltip("Drops in the biggest spray (a heavy hit)")]
    [SerializeField] private int dropsPerSprayMax = 70;
    [Tooltip("Multiplies how fast and far the blood flies")]
    [SerializeField, Range(0f, 3f)] private float sprayForce = 1f;
    [Tooltip("Chance a drop is a bigger 2-pixel drop")]
    [SerializeField, Range(0f, 1f)] private float bigDropChance = 0.25f;
    [Tooltip("Hard hits also throw a fine mist: extra tiny drops, as a share of the spray")]
    [SerializeField, Range(0f, 1f)] private float mistShare = 0.4f;

    [Header("Droplets")]
    [Tooltip("Most drops in the air at once (older ones get reused)")]
    [SerializeField] private int maxDrops = 1200;
    [SerializeField] private float airDrag = 0.5f;
    [SerializeField] private float dropLifetime = 8f;
    [SerializeField] private int dropSortingOrder = 20;

    [Header("Liquid")]
    [Tooltip("Match your terrain's Pixels Per Unit")]
    [SerializeField] private int pixelsPerUnit = 32;
    [SerializeField] private int chunkSize = 128;
    [Tooltip("Seconds until blood clots and stops flowing. Real blood takes minutes; a thin film stops much sooner")]
    [SerializeField] private float clotTime = 30f;
    [Tooltip("How fast blood flows, 0..1")]
    [SerializeField, Range(0.05f, 1f)] private float fluidity = 0.8f;
    [Tooltip("Times per second the liquid moves")]
    [SerializeField] private float flowRate = 14f;
    [Tooltip("Most liquid pixels moved per step (keeps big floods cheap)")]
    [SerializeField] private int maxFlowPerStep = 2500;
    [Tooltip("How far a fast drop streaks along a surface, per unit of speed")]
    [SerializeField] private float streakPerSpeed = 0.7f;
    [SerializeField] private int maxStreak = 9;
    [Tooltip("Seconds for blood to dry dark brown (pools take 3 times longer)")]
    [SerializeField] private float dryTime = 60f;
    [SerializeField] private int stainSortingOrder = 1;

    [Header("Colours")]
    [SerializeField] private Color freshBlood = new Color(0.48f, 0.02f, 0.04f);
    [SerializeField] private Color driedBlood = new Color(0.22f, 0.06f, 0.04f);
    [Tooltip("Fresh pools catch the light")]
    [SerializeField] private Color wetSheen = new Color(0.62f, 0.07f, 0.08f);
    [Tooltip("Blood soaked into rubble is darker and duller")]
    [SerializeField] private Color soakedBlood = new Color(0.3f, 0.05f, 0.04f);
    [SerializeField, Range(0f, 0.3f)] private float colorVariation = 0.1f;

    [Header("What blood sticks to")]
    [Tooltip("Blood stains colliders without a moving Rigidbody2D (floors, walls, static props), falling chunks, and the stickman")]
    [SerializeField] private LayerMask surfaces = ~0;

    [Header("Testing")]
    [Tooltip("Press B to spray blood at the mouse")]
    [SerializeField] private bool testKey = true;

    // ================= Data =================
    private struct Drop
    {
        public Vector2 pos, vel;
        public float life, vol;     // vol: how much blood it carries (1 = a normal drop)
        public int size;
        public Color32 color;
        public bool alive, mist;
    }

    private class Chunk
    {
        public Vector2Int key;
        public Texture2D tex;
        public Color32[] px, fresh;
        public float[] vol, at;      // how much blood is on each pixel (1 = a thin coat), and when it got there
        public bool[] soaked;        // soaked into rubble
        public bool dirty, wet;
    }

    private class Run { public Vector2 pos, inward; public int left; public float budget; public Color32 color; }   // budget: the blood it carries

    private Drop[] drops;
    private SpriteRenderer[] dropRenderers;
    private int nextDrop;

    private readonly Dictionary<Vector2Int, Chunk> chunks = new Dictionary<Vector2Int, Chunk>();
    private readonly HashSet<Vector2Int> liquid = new HashSet<Vector2Int>();   // pixels with blood that can still move
    private readonly List<Vector2Int> flowList = new List<Vector2Int>();
    private readonly List<Run> runs = new List<Run>();
    private readonly List<Chunk> chunkList = new List<Chunk>();
    private readonly RaycastHit2D[] hitBuffer = new RaycastHit2D[12];
    private readonly Collider2D[] overlapBuffer = new Collider2D[8];
    private ContactFilter2D filter;

    private Sprite pixelSprite;
    private Material spriteMaterial;
    private int sortingLayer;
    private Camera cam;
    private float dryTimer, flowTimer, runTimer;
    private int dryNext;
    private int checkChunk, checkIndex;
    private float Px => 1f / pixelsPerUnit;
    // world units per metre (the stickman sets it)
    private static float Scale => World.Instance != null && World.Instance.Settings != null ? World.Instance.UnitsPerMetre : WorldCoordinates.UnitsPerMeter;

    [Tooltip("How much blood comes out of a wound at once (0.35 = a realistic amount)")]
    [SerializeField, Range(0f, 1f)] private float sprayScale = 0.35f;

    // A drop of blood is one pixel of the world (it was a fixed 32 to a unit: in a world sized to the stickman that made
    // every drop about 9 cm across). Matched once the world knows its scale, before any blood is on the ground
    private void MatchWorldPixels()
    {
        World w = World.Instance;
        if (w == null || w.Settings == null) return;
        int want = Mathf.Max(8, Mathf.RoundToInt(w.PPU));
        if (want == pixelsPerUnit || chunks.Count > 0) return;
        pixelsPerUnit = want;
        if (pixelSprite != null) { Sprite old = pixelSprite; pixelSprite = Sprite.Create(old.texture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), pixelsPerUnit); }
        if (dropRenderers != null) foreach (SpriteRenderer r in dropRenderers) if (r != null) r.sprite = pixelSprite;
    }
    private static float Gravity => 9.81f * WorldCoordinates.UnitsPerMeter;

    // ================= Setup =================
    private void Awake()
    {
        Instance = this;
        filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(surfaces);

        SpriteRenderer template = FindFirstObjectByType<SpriteRenderer>();
        if (template != null) { spriteMaterial = template.sharedMaterial; sortingLayer = template.sortingLayerID; }

        var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();
        pixelSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), pixelsPerUnit);

        drops = new Drop[maxDrops];
        dropRenderers = new SpriteRenderer[maxDrops];
        var pool = new GameObject("Blood Drops").transform;
        pool.SetParent(transform, false);
        for (int i = 0; i < maxDrops; i++)
        {
            var go = new GameObject("Drop");
            go.transform.SetParent(pool, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = pixelSprite;
            ApplyLook(sr, dropSortingOrder);
            sr.enabled = false;
            dropRenderers[i] = sr;
        }
        cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void ApplyLook(SpriteRenderer sr, int order)
    {
        if (spriteMaterial != null) sr.sharedMaterial = spriteMaterial;
        sr.sortingLayerID = sortingLayer;
        sr.sortingOrder = order;
    }

    // ================= Public =================
    // A burst of blood.
    // direction: where it flies. amount: about 0..1, bigger = more drops, faster, plus a fine mist.
    // inheritVelocity: the velocity of whatever is bleeding. spread: cone half-angle in degrees (180 = every way).
    public void Spray(Vector2 origin, Vector2 direction, float amount, Vector2 inheritVelocity = default, float spread = 35f)
    {
        amount = Mathf.Clamp01(amount);
        if (amount <= 0.002f) return;                                   // nothing to spray (a dry corpse)
        int count = Mathf.RoundToInt(Mathf.Lerp(dropsPerSprayMin, dropsPerSprayMax, amount) * bloodAmount * sprayScale);
        if (count <= 0) return;
        float speed = Mathf.Lerp(3f, 9f, amount) * sprayForce * Scale;   // m/s, in the world's units
        if (direction.sqrMagnitude < 1e-4f) direction = Vector2.up;
        float baseAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

        for (int i = 0; i < count; i++)
        {
            float a = (baseAngle + Random.Range(-spread, spread)) * Mathf.Deg2Rad;
            float s = speed * Random.Range(0.35f, 1f);
            Vector2 v = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * s + inheritVelocity;
            Emit(origin + Random.insideUnitCircle * 0.05f * Scale, v, Random.value < bigDropChance ? 2 : 1);
        }
        // Mist: hard hits atomise some of the blood into fine, fast specks
        int mist = amount > 0.45f ? Mathf.RoundToInt(count * mistShare * Mathf.InverseLerp(0.45f, 1f, amount)) : 0;
        for (int i = 0; i < mist; i++)
        {
            float a = (baseAngle + Random.Range(-spread * 1.6f, spread * 1.6f)) * Mathf.Deg2Rad;
            Vector2 v = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * speed * Random.Range(0.6f, 1.4f) + inheritVelocity;
            Emit(origin + Random.insideUnitCircle * 0.05f * Scale, v, 1, true);
        }
    }

    // A single drop. size is in pixels (1 or 2). mist = a fine speck that leaves just a dot
    public void Emit(Vector2 position, Vector2 velocity, int size = 1, bool mist = false, float volume = 1f)
    {
        if (volume <= 0.02f) return;
        int slot = nextDrop;
        for (int n = 0; n < drops.Length; n++)
        {
            int i = (nextDrop + n) % drops.Length;
            if (!drops[i].alive) { slot = i; break; }
        }
        nextDrop = (slot + 1) % drops.Length;

        Color c = Variant();
        drops[slot] = new Drop { pos = position, vel = velocity, life = dropLifetime, vol = volume, size = Mathf.Clamp(size, 1, 3), color = c, alive = true, mist = mist };
        SpriteRenderer sr = dropRenderers[slot];
        sr.color = c;
        sr.transform.localScale = Vector3.one * drops[slot].size;
        sr.transform.position = position;
        sr.enabled = true;
    }

    // Blood pouring straight onto the ground under a bleeding body. The liquid then spreads by itself.
    // Returns false if there's no ground close below (then it should drip instead)
    public bool Pour(Vector2 from, int pixels)
    {
        if (!CastSurface(from, Vector2.down, 0.6f, out RaycastHit2D hit, out _, out _, out _)) return false;
        PaintSurface(hit.point, -hit.normal, Variant(), pixels);
        return true;
    }

    // A bloody limb dragged along the ground
    public void Smear(Vector2 point, Vector2 normal, float strength)
    {
        if (Random.value > strength) return;
        Vector2 inward = -normal;
        if (!IsSolid(point + inward * (2f * Px)) && IsSolid(point - inward * (2f * Px))) inward = -inward; // whichever side is the ground
        PaintSurface(point, inward, Variant(), 0.6f);
    }

    // A bloody footprint: a short heel-to-toe line, fainter with every step
    public void Footprint(Vector2 point, bool facingRight, float strength)
    {
        Vector2 dir = facingRight ? Vector2.right : Vector2.left;
        int len = Random.Range(3, 5);
        for (int k = 0; k < len; k++)
            if (Random.value < strength) PaintSurface(point + dir * ((k - 1) * Px) + Vector2.up * Px, Vector2.down, Variant(), 0.4f);
    }

    // Is there wet blood here? (stepping in it)
    public bool WetAt(Vector2 world, float radius = 0.06f)
    {
        int r = Mathf.CeilToInt(radius * pixelsPerUnit);
        Vector2Int c = ToPx(world);
        for (int y = c.y - r; y <= c.y + r; y++)
            for (int x = c.x - r; x <= c.x + r; x++)
            {
                if (!TryGet(new Vector2Int(x, y), out Chunk ch, out int i)) continue;
                if (ch.vol[i] > 0.5f && Time.time - ch.at[i] < dryTime * 2f) return true;
            }
        return false;
    }

    // Takes the blood off one pixel (for terrain that breaks away: the blood goes with the piece)
    public bool Take(Vector2 world, out Color32 color, out float amount)
    {
        color = default; amount = 0f;
        Vector2Int p = ToPx(world);
        if (!TryGet(p, out Chunk ch, out int i) || ch.vol[i] <= 0f) return false;
        color = ch.px[i];
        color.a = 255;
        amount = ch.vol[i];
        Clear(ch, i, p);
        return true;
    }

    // Removes blood stains inside a circle (used when terrain is blown away)
    public void Erase(Vector2 center, float radius)
    {
        int r = Mathf.CeilToInt(radius * pixelsPerUnit) + 1;
        Vector2Int c = ToPx(center);
        float rp = radius * pixelsPerUnit + 1f;
        for (int y = c.y - r; y <= c.y + r; y++)
            for (int x = c.x - r; x <= c.x + r; x++)
            {
                if ((x - c.x) * (x - c.x) + (y - c.y) * (y - c.y) > rp * rp) continue;
                var p = new Vector2Int(x, y);
                if (TryGet(p, out Chunk ch, out int i) && ch.vol[i] > 0f) Clear(ch, i, p);
            }
    }

    // ================= Drops =================
    private void Update()
    {
        using var perf = PerfLog.Time(this, "Update");
        MatchWorldPixels();
        if (!testKey || cam == null) return;
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (kb != null && mouse != null && kb.bKey.wasPressedThisFrame)
        {
            Vector2 at = cam.ScreenToWorldPoint(mouse.position.ReadValue());
            Spray(at, Random.insideUnitCircle.normalized + Vector2.up * 0.6f, Random.Range(0.4f, 1f));
        }
    }

    private void FixedUpdate()
    {
        using var perf = PerfLog.Time(this, "FixedUpdate");
        float dt = Time.fixedDeltaTime, g = Gravity;
        for (int i = 0; i < drops.Length; i++)
        {
            if (!drops[i].alive) continue;
            ref Drop d = ref drops[i];

            d.life -= dt;
            if (d.life <= 0f) { Kill(i); continue; }

            d.vel.y -= g * dt;
            d.vel *= 1f - airDrag * (d.mist ? 3f : 1f) * dt;     // mist slows down fast in the air

            Vector2 step = d.vel * dt;
            float dist = step.magnitude;
            if (dist < 1e-5f) { d.pos += step; continue; }
            bool landed = CastSurface(d.pos, step / dist, dist, out RaycastHit2D hit, out StickmanBodyPart body, out Vector2 bodyPoint, out LooseChunk chunk);

            // Flying blood can stick to a stickman (not the drops that just left him): splatter on his body
            if (body != null && body.owner != null && body.owner.Blood != null && dropLifetime - d.life > 0.06f
                && (!landed || (bodyPoint - d.pos).sqrMagnitude < (hit.point - d.pos).sqrMagnitude)
                && Random.value < body.owner.Blood.DropStickChance)
            {
                body.owner.Blood.Splash(bodyPoint, d.vel, d.size);
                Kill(i);
                continue;
            }
            if (landed)
            {
                if (chunk != null) chunk.PaintBlood(hit.point, d.vel, d.color, d.mist ? 1 : d.size);
                else Splat(hit.point, hit.normal, d.vel, d.size, d.color, d.mist, d.vol);
                Kill(i);
                continue;
            }
            d.pos += step;
        }
    }

    private void Kill(int i)
    {
        drops[i].alive = false;
        dropRenderers[i].enabled = false;
    }

    // ================= What a drop hits =================
    // Blood stains colliders that don't move: no Rigidbody2D, or a Static one. The stickman is handled as splatter
    // on his body, and falling chunks are stained through the chunk itself.
    private static bool IsSurface(Collider2D c) =>
        c != null && (c.attachedRigidbody == null || c.attachedRigidbody.bodyType == RigidbodyType2D.Static);

    private bool CastSurface(Vector2 from, Vector2 dir, float dist, out RaycastHit2D best, out StickmanBodyPart body, out Vector2 bodyPoint, out LooseChunk chunk)
    {
        best = default;
        body = null;
        chunk = null;
        bodyPoint = default;
        bool found = false;
        float bestDist = float.MaxValue, bodyDist = float.MaxValue;
        CollisionBubbles.Ray(from, dir, dist);
        int n = Physics2D.Raycast(from, dir, filter, hitBuffer, dist);
        for (int i = 0; i < n; i++)
        {
            Collider2D c = hitBuffer[i].collider;
            if (c == null) continue;
            if (hitBuffer[i].distance > 0f && hitBuffer[i].distance < bodyDist && c.TryGetComponent(out StickmanBodyPart bp))
            {
                bodyDist = hitBuffer[i].distance;
                body = bp;
                bodyPoint = hitBuffer[i].point;
            }
            LooseChunk fc = c.attachedRigidbody != null ? c.attachedRigidbody.GetComponent<LooseChunk>() : null;
            if ((!IsSurface(c) && fc == null) || hitBuffer[i].distance >= bestDist) continue;
            bestDist = hitBuffer[i].distance;
            best = hitBuffer[i];
            chunk = fc;
            found = true;
        }
        return found;
    }

    // Solid ground at this point? Destructible terrain is read straight from its pixel grid (fast and exact)
    private bool IsSolid(Vector2 p)
    {
        if (World.SolidAt(p)) return true;
        return OtherSolid(p);
    }

    // Any other solid, non-moving collider here (walls and props that aren't destructible terrain)
    private bool OtherSolid(Vector2 p)
    {
        CollisionBubbles.Area(p, 0.05f);
        int n = Physics2D.OverlapPoint(p, filter, overlapBuffer);
        for (int i = 0; i < n; i++)
            if (IsSurface(overlapBuffer[i]) && overlapBuffer[i].GetComponent<WorldImpacts>() == null) return true;   // (the world itself is read from its pixels)
        return false;
    }

    private bool SolidPx(Vector2Int p) => IsSolid(Center(p));

    private bool RubbleAt(Vector2 p)
    {
        WorldGen.M m = World.MaterialAt(p);
        return m == WorldGen.M.Rubble || m == WorldGen.M.Gravel;
    }

    // ================= Stains =================
    // A drop hits a surface. Fast, glancing drops streak in the direction they flew and throw a few satellite
    // specks; slow drops leave a round dot; mist leaves a single speck; fast drops into a puddle splash.
    // vol scales how much blood it leaves, so a drip that left a pool puts back exactly what it took
    private void Splat(Vector2 point, Vector2 normal, Vector2 vel, int size, Color32 color, bool mist, float vol = 1f)
    {
        Vector2 inward = -normal;
        Vector2 tangent = new Vector2(-normal.y, normal.x);
        float along = Vector2.Dot(vel, tangent);
        float impact = Mathf.Abs(Vector2.Dot(vel, normal));
        float dir = along >= 0f ? 1f : -1f;

        if (mist) { PaintSurface(point, inward, color, 0.35f * vol); return; }

        // Landing fast in a puddle throws a little of it back up
        if (impact > 5f && FindSurface(point, inward, out Vector2 q) && TryGet(ToPx(q), out Chunk pc, out int pi) && pc.vol[pi] > 1.2f
            && Time.time - pc.at[pi] < clotTime && Random.value < 0.5f)
        {
            for (int k = Random.Range(1, 3); k > 0; k--)
            {
                Emit(point + normal * (Px * 1.5f), (normal * impact * 0.25f + tangent * Random.Range(-1.5f, 1.5f)), 1, false, 0.2f);
                Move(pc, pi, ToPx(q), 0.2f);                           // the splash comes out of the puddle
            }
        }

        int streak = Mathf.Min(maxStreak, Mathf.RoundToInt(Mathf.Abs(along) * streakPerSpeed));
        int blob = size - 1 + (impact > 7f ? 1 : 0);
        for (int s = -blob; s <= streak + blob; s++)
        {
            if (s > blob && Random.value < (float)s / (streak + blob + 1) * 0.55f) continue;   // the streak thins toward its end
            PaintSurface(point + tangent * (dir * s * Px), inward, color, (s <= blob ? 1f : 0.8f) * vol);
        }
        // Satellites: a fast drop flicks a couple of specks further along
        if (vel.magnitude > 8f)
            for (int k = Random.Range(0, 3); k > 0; k--)
                PaintSurface(point + tangent * (dir * (streak + Random.Range(2, 6)) * Px), inward, color, 0.4f * vol);
    }

    // Puts blood on the surface pixel under 'p'. The liquid simulation takes it from there
    private void PaintSurface(Vector2 p, Vector2 inward, Color32 color, float amount)
    {
        if (!FindSurface(p, inward, out Vector2 q)) return;
        Add(ToPx(q), color, amount);
    }

    // First solid pixel from p going inward (the surface)
    private bool FindSurface(Vector2 p, Vector2 inward, out Vector2 q)
    {
        for (int d = 0; d < 6; d++)
        {
            q = p + inward * (d * Px * 0.9f);
            if (IsSolid(q)) return true;
        }
        q = p;
        return false;
    }

    private void Add(Vector2Int p, Color32 color, float amount)
    {
        if (amount <= 0f) return;
        Chunk ch = GetChunk(new Vector2Int(FloorDiv(p.x, chunkSize), FloorDiv(p.y, chunkSize)));
        int i = Index(ch, p);
        if (ch.vol[i] <= 0f)
        {
            ch.fresh[i] = color;
            ch.soaked[i] = RubbleAt(Center(p));
        }
        else ch.fresh[i] = Color32.Lerp(ch.fresh[i], color, 0.5f);           // fresh blood over old blood
        ch.vol[i] = Mathf.Min(12f, ch.vol[i] + amount);
        ch.at[i] = Time.time;
        ch.px[i] = Shade(ch, i, 0f);
        ch.dirty = true;
        ch.wet = true;
        if (ch.vol[i] > 1f) liquid.Add(p);
    }

    private void Clear(Chunk ch, int i, Vector2Int p)
    {
        ch.px[i] = default;
        ch.vol[i] = 0f;
        ch.dirty = true;
        liquid.Remove(p);
    }

    // Colour of a stain pixel: fresh red (a wet glint on pools), browning as it dries. Thin spatter is see-through
    private Color32 Shade(Chunk ch, int i, float age)
    {
        Color baseCol = ch.soaked[i] ? Color.Lerp(ch.fresh[i], soakedBlood, 0.6f) : (Color)ch.fresh[i];
        Color c = Color.Lerp(baseCol, driedBlood, Mathf.Clamp01(age));
        // A fresh pool is wet: its top surface catches the light, and deep pools are darker in the middle
        bool surface = i + chunkSize >= ch.vol.Length || ch.vol[i + chunkSize] <= 0f;
        if (age < 0.4f && ch.vol[i] > 1.3f && !ch.soaked[i] && (surface || (i * 7919) % 17 == 0)) c = Color.Lerp(wetSheen, c, age / 0.4f + (surface ? 0f : 0.4f));
        // Thickness: the deeper the blood, the darker; thin edges stay lighter and see-through
        else if (!surface) c = Color.Lerp(c, driedBlood, Mathf.InverseLerp(1.2f, 4f, ch.vol[i]) * 0.4f);
        c.a = Mathf.Clamp01(0.5f + ch.vol[i] * 0.4f);
        return c;
    }

    // Everything emitted between BeginTint and EndTint has this colour instead of the normal blood colour:
    // bright arterial blood, darker venous blood, decomposition fluid
    private Color tint;
    private bool tinted;
    public void BeginTint(Color c) { tint = c; tinted = true; }
    public void EndTint() { tinted = false; }

    private Color Variant()
    {
        float shade = 1f + Random.Range(-colorVariation, colorVariation);
        Color c = (tinted ? tint : freshBlood) * shade;
        c.a = 1f;
        return c;
    }

    // ================= The liquid =================
    private void LateUpdate()
    {
        using var perf = PerfLog.Time(this, "LateUpdate");
        for (int i = 0; i < drops.Length; i++)
            if (drops[i].alive) dropRenderers[i].transform.position = drops[i].pos;

        float dt = Time.deltaTime;
        flowTimer += dt;
        if (flowTimer >= 1f / Mathf.Max(1f, flowRate)) { flowTimer = 0f; using (PerfLog.Section("Blood: flow")) Flow(); }
        using (PerfLog.Section("Blood: runs")) StepRuns(dt);
        using (PerfLog.Section("Blood: ground check")) CheckGround();

        // Drying: every stain browns with its own age (checked twice a second, it's slow anyway)
        // (overwhelmed 5: the stained chunks take turns over the half second, one a tick. All of them in one frame was a
        // hitch twice a second once there was a lot of blood about)
        dryTimer -= dt;
        if (dryTimer <= 0f && chunkList.Count > 0)
        using (PerfLog.Section("Blood: drying"))
        {
            dryTimer = 0.5f / chunkList.Count;
            Chunk ch = chunkList[dryNext++ % chunkList.Count];
            if (ch.wet)
            {
                bool stillWet = false;
                for (int i = 0; i < ch.px.Length; i++)
                {
                    if (ch.vol[i] <= 0f) continue;
                    float time = dryTime * Mathf.Lerp(1f, 3f, Mathf.Clamp01((ch.vol[i] - 1f) / 2f));   // pools dry slower
                    float age = (Time.time - ch.at[i]) / time;
                    if (age < 1f) stillWet = true;
                    ch.px[i] = Shade(ch, i, age);
                }
                ch.wet = stillWet;
                ch.dirty = true;
            }
        }

        using var up = PerfLog.Section("Blood: uploads");
        foreach (Chunk ch in chunkList)
        {
            if (!ch.dirty) continue;
            ch.tex.SetPixels32(ch.px);
            ch.tex.Apply(false);
            ch.dirty = false;
        }
    }

    // Every pixel holding more than a thin coat shares the extra with its neighbours along the surface:
    // downhill first, then sideways across flat ground. Off an edge it drips; on a wall it runs down.
    // Clotting slowly takes away its ability to move.
    private void Flow()
    {
        if (liquid.Count == 0) return;
        flowList.Clear();
        foreach (Vector2Int p in liquid) { flowList.Add(p); if (flowList.Count >= maxFlowPerStep) break; }

        foreach (Vector2Int p in flowList)
        {
            if (!TryGet(p, out Chunk ch, out int i)) { liquid.Remove(p); continue; }
            float vol = ch.vol[i];
            float mobility = (1f - (Time.time - ch.at[i]) / Mathf.Max(1f, clotTime)) * fluidity * (ch.soaked[i] ? 0.15f : 1f);
            if (vol <= 1.02f || mobility <= 0f) { liquid.Remove(p); continue; }
            float extra = vol - 1f;

            var up = new Vector2Int(p.x, p.y + 1);
            if (SolidPx(up))
            {
                // Not the top of the ground: it's on a wall (or under something). Excess runs down the wall
                bool airLeft = !SolidPx(new Vector2Int(p.x - 1, p.y)), airRight = !SolidPx(new Vector2Int(p.x + 1, p.y));
                if ((airLeft || airRight) && extra > 0.3f && runs.Count < 300)
                {
                    Vector2 inward = airLeft ? Vector2.right : Vector2.left;
                    runs.Add(new Run { pos = Center(p) - inward * Px, inward = inward, left = Random.Range(4, 14), budget = extra * 0.7f, color = ch.fresh[i] });
                    Move(ch, i, p, extra * 0.7f);
                }
                else liquid.Remove(p);
                continue;
            }

            // On top of the ground: look left and right, in random order
            int first = Random.value < 0.5f ? -1 : 1;
            for (int side = 0; side < 2 && extra > 0.02f; side++)
            {
                int dx = side == 0 ? first : -first;
                var level = new Vector2Int(p.x + dx, p.y);
                var down = new Vector2Int(p.x + dx, p.y - 1);
                var upStep = new Vector2Int(p.x + dx, p.y + 1);
                if (!SolidPx(level))
                {
                    if (SolidPx(down))
                    {
                        // Downhill: most of the extra runs down the slope
                        float move = extra * 0.6f * mobility;
                        Give(ch, i, p, down, move);
                        extra -= move;
                    }
                    else if (extra > 0.35f)
                    {
                        // An edge: it drips off
                        float drip = Mathf.Min(0.6f, ch.vol[i] - 0.2f);
                        Emit(Center(level), new Vector2(dx * 0.4f, 0f), 1, false, drip);   // carries exactly what it took
                        Move(ch, i, p, drip);
                        extra -= drip;
                    }
                }
                else if (!SolidPx(upStep))
                {
                    // Flat: share with the neighbour until they're level
                    float other = VolAt(level);
                    if (vol > other + 0.15f)
                    {
                        float move = Mathf.Min(extra, (vol - other) * 0.5f * mobility);
                        Give(ch, i, p, level, move);
                        extra -= move;
                    }
                }
                else if (vol > 2.2f)
                {
                    // A step up: only a deep pool rises over it
                    float move = (vol - 2.2f) * 0.3f * mobility;
                    Give(ch, i, p, upStep, move);
                    extra -= move;
                }
            }
        }
    }

    private float VolAt(Vector2Int p) => TryGet(p, out Chunk ch, out int i) ? ch.vol[i] : 0f;

    private void Give(Chunk from, int i, Vector2Int p, Vector2Int to, float amount)
    {
        if (amount <= 0f) return;
        Color32 c = from.fresh[i];
        float at = from.at[i];
        Move(from, i, p, amount);
        Add(to, c, amount);
        if (TryGet(to, out Chunk tc, out int ti)) tc.at[ti] = at;   // flowing blood keeps its age, so it still clots on time
    }

    private void Move(Chunk ch, int i, Vector2Int p, float amount)
    {
        ch.vol[i] = Mathf.Max(0.2f, ch.vol[i] - amount);   // a stain always stays behind
        ch.px[i] = Shade(ch, i, 0f);
        ch.dirty = true;
        if (ch.vol[i] <= 1.02f) liquid.Remove(p);
    }

    // Trails running down walls, one pixel at a time
    private void StepRuns(float dt)
    {
        runTimer += dt;
        if (runTimer < 0.07f) return;
        runTimer = 0f;
        for (int k = runs.Count - 1; k >= 0; k--)
        {
            Run r = runs[k];
            Vector2 below = r.pos + Vector2.down * Px;
            if (IsSolid(below))
            {
                PaintSurface(r.pos, Vector2.down, r.color, r.budget);     // reached a floor: whatever's left pools there
                runs.RemoveAt(k);
                continue;
            }
            r.pos = below;
            if (!FindSurface(r.pos, r.inward, out Vector2 q) || Vector2.Distance(q, r.pos) > 3f * Px)
            {
                Emit(r.pos, Vector2.zero, 1, false, r.budget);            // the wall ends (an overhang): what's left drips off
                runs.RemoveAt(k);
                continue;
            }
            // Leaves a thin trail (under a full coat, so the trail itself never starts flowing again)
            float leave = --r.left <= 0 ? r.budget : Mathf.Min(r.budget, Mathf.Max(0.05f, 0.95f - VolAt(ToPx(q))));
            Add(ToPx(q), r.color, leave);
            r.budget -= leave;
            if (r.left <= 0 || r.budget <= 0.01f) runs.RemoveAt(k);
        }
    }

    // Blood only exists on solid ground: when the ground under a stain is gone (dug, blown up, crumbled away),
    // the blood falls. Checks a slice of the stains every frame, so it's always cheap
    private void CheckGround()
    {
        if (chunkList.Count == 0) return;
        int budget = 3000;
        while (budget > 0)
        {
            if (checkChunk >= chunkList.Count) { checkChunk = 0; checkIndex = 0; }
            Chunk ch = chunkList[checkChunk];
            int n = ch.vol.Length;
            for (; checkIndex < n && budget > 0; checkIndex++, budget--)
            {
                int i = checkIndex;
                if (ch.vol[i] <= 0f) continue;
                var p = new Vector2Int(ch.key.x * chunkSize + i % chunkSize, ch.key.y * chunkSize + i / chunkSize);
                Vector2 w = Center(p);
                bool onTerrain = false, solid = false;
                if (World.Loaded(w)) { onTerrain = true; solid = World.SolidAt(w); }
                if (!onTerrain || solid || OtherSolid(w)) continue;
                if (ch.vol[i] > 0.3f) Emit(w, Vector2.zero, 1, false, ch.vol[i]);
                Clear(ch, i, p);
            }
            if (checkIndex >= n) { checkChunk++; checkIndex = 0; }
            if (budget > 0 && checkChunk >= chunkList.Count) break;
        }
    }

    // ================= Pixels and chunks =================
    private Vector2Int ToPx(Vector2 world) => new Vector2Int(Mathf.FloorToInt(world.x * pixelsPerUnit), Mathf.FloorToInt(world.y * pixelsPerUnit));
    private Vector2 Center(Vector2Int p) => new Vector2((p.x + 0.5f) * Px, (p.y + 0.5f) * Px);
    private int Index(Chunk ch, Vector2Int p) => (p.y - ch.key.y * chunkSize) * chunkSize + (p.x - ch.key.x * chunkSize);

    private bool TryGet(Vector2Int p, out Chunk ch, out int i)
    {
        i = 0;
        if (!chunks.TryGetValue(new Vector2Int(FloorDiv(p.x, chunkSize), FloorDiv(p.y, chunkSize)), out ch)) return false;
        i = Index(ch, p);
        return true;
    }

    private Chunk GetChunk(Vector2Int key)
    {
        if (chunks.TryGetValue(key, out Chunk ch)) return ch;
        int n = chunkSize * chunkSize;
        ch = new Chunk { key = key, px = new Color32[n], fresh = new Color32[n], vol = new float[n], at = new float[n], soaked = new bool[n] };
        ch.tex = new Texture2D(chunkSize, chunkSize, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        ch.tex.SetPixels32(ch.px);
        ch.tex.Apply(false);

        var go = new GameObject($"Blood Stains {key.x},{key.y}");
        go.transform.SetParent(transform, false);
        go.transform.position = new Vector3(key.x * chunkSize / (float)pixelsPerUnit, key.y * chunkSize / (float)pixelsPerUnit, 0f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = Sprite.Create(ch.tex, new Rect(0, 0, chunkSize, chunkSize), Vector2.zero, pixelsPerUnit, 0, SpriteMeshType.FullRect);
        ApplyLook(sr, stainSortingOrder);

        chunks[key] = ch;
        chunkList.Add(ch);
        return ch;
    }

    private static int FloorDiv(int a, int b) => a >= 0 ? a / b : (a - b + 1) / b;
}
