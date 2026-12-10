using System.Collections.Generic;
using UnityEngine;

// The sky and the distance: an overcast sky, and two layers of far-off silhouettes (a ruined skyline over the city,
// treelines and hills over the forest) that scroll slower than the world, so it has depth. Made from the world's seed.
// Created by World. You don't add this anywhere.
[DefaultExecutionOrder(320)]   // after the camera has moved
public class Backdrop : MonoBehaviour
{
    private sealed class Layer
    {
        public float follow, rise, tileW, haze;
        public int index;
        public readonly Dictionary<int, SpriteRenderer> tiles = new Dictionary<int, SpriteRenderer>();
    }

    private World world;
    private Camera cam;
    private SpriteRenderer sky;
    private Texture2D skyTex;
    private readonly List<Layer> layers = new List<Layer>();
    private readonly Stack<SpriteRenderer> spare = new Stack<SpriteRenderer>();
    private Material mat;
    private int sortingLayer, seedUsed;

    private static readonly Color SkyTop = new Color(0.47f, 0.53f, 0.58f), SkyLow = new Color(0.74f, 0.73f, 0.66f);

    public static void Attach(World w)
    {
        Backdrop b = w.GetComponent<Backdrop>();
        if (b == null) b = w.gameObject.AddComponent<Backdrop>();
        b.world = w;
    }

    private void Start()
    {
        SpriteRenderer template = GetComponentInChildren<SpriteRenderer>();
        if (template != null) { mat = template.sharedMaterial; sortingLayer = template.sortingLayerID; }
        skyTex = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        for (int y = 0; y < 64; y++) skyTex.SetPixel(0, y, Color.Lerp(SkyLow, SkyTop, Mathf.Pow(y / 63f, 0.7f)));
        skyTex.Apply();
        sky = new GameObject("Sky").AddComponent<SpriteRenderer>();
        sky.transform.SetParent(transform, false);
        sky.sprite = Sprite.Create(skyTex, new Rect(0, 0, 1, 64), new Vector2(0.5f, 0.5f), 1f);
        Look(sky, -300);
        layers.Add(new Layer { follow = 0.9f, rise = 0.92f, tileW = 60f, haze = 0.72f, index = 0 });
        layers.Add(new Layer { follow = 0.72f, rise = 0.8f, tileW = 45f, haze = 0.48f, index = 1 });
    }

    private void Look(SpriteRenderer sr, int order)
    {
        if (mat != null) sr.sharedMaterial = mat;
        sr.sortingLayerID = sortingLayer;
        sr.sortingOrder = order;
    }

    private void LateUpdate()
    {
        using var perf = PerfLog.Time(this, "LateUpdate");
        if (world == null || world.Settings == null) return;
        if (cam == null) cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
        if (cam == null || !cam.orthographic) return;
        if (seedUsed != world.Seed) { foreach (Layer l in layers) { foreach (var kv in l.tiles) Recycle(kv.Value); l.tiles.Clear(); } seedUsed = world.Seed; }
        float hh = cam.orthographicSize, hw = hh * cam.aspect, upm = world.UnitsPerMetre;
        Vector2 c = cam.transform.position;
        cam.backgroundColor = SkyLow;
        sky.transform.position = new Vector3(c.x, c.y, 0f);
        sky.transform.localScale = new Vector3(hw * 2.2f, hh * 2.2f / 64f, 1f);

        foreach (Layer l in layers)
        {
            if (world.Settings.testMap) { foreach (var kv in l.tiles) Recycle(kv.Value); l.tiles.Clear(); continue; }   // just sky on the test map
            float tw = l.tileW * upm;
            float shift = c.x * l.follow;                    // how far this layer has slid along with the camera
            int k0 = Mathf.FloorToInt((c.x - hw - shift) / tw), k1 = Mathf.FloorToInt((c.x + hw - shift) / tw);
            var drop = new List<int>();
            foreach (var kv in l.tiles) if (kv.Key < k0 - 1 || kv.Key > k1 + 1) drop.Add(kv.Key);
            foreach (int k in drop) { Recycle(l.tiles[k]); l.tiles.Remove(k); }
            float baseY = (-1.5f * upm) * (1f - l.rise) + c.y * l.rise - hh * 0.15f * (l.index == 0 ? 0.2f : 0f);
            for (int k = k0; k <= k1; k++)
            {
                if (!l.tiles.TryGetValue(k, out SpriteRenderer sr)) l.tiles[k] = sr = MakeTile(l, k);
                sr.transform.position = new Vector3(k * tw + shift, baseY - (c.y * l.rise - c.y) * 0f, 0f);
            }
        }
    }

    private void Recycle(SpriteRenderer sr)
    {
        sr.gameObject.SetActive(false);
        if (sr.sprite != null) { Destroy(sr.sprite.texture); Destroy(sr.sprite); sr.sprite = null; }
        spare.Push(sr);
    }

    // One tile of distant silhouettes, drawn coarsely (4 world pixels per pixel: it's far away)
    private SpriteRenderer MakeTile(Layer l, int k)
    {
        SpriteRenderer sr = spare.Count > 0 ? spare.Pop() : null;
        if (sr == null) { sr = new GameObject("Distance").AddComponent<SpriteRenderer>(); sr.transform.SetParent(transform, false); Look(sr, -250 + l.index * 10); }
        sr.gameObject.SetActive(true);
        WorldGen.Settings s = world.Settings;
        float ppmTile = s.ppm / 4f;
        int W = Mathf.CeilToInt(l.tileW * ppmTile), H = Mathf.CeilToInt(40f * ppmTile);
        var px = new Color32[W * H];
        int seed = s.seed + 5000 + l.index * 977;
        // which biome sits behind this stretch of the world
        float worldX = (k + 0.5f) * l.tileW / Mathf.Max(0.05f, 1f - l.follow);
        float forest = WorldGen.Forest(s, worldX);
        Color hazeC = Color.Lerp(SkyLow, SkyTop, 0.25f);
        Color far = l.index == 0 ? new Color(0.36f, 0.38f, 0.4f) : new Color(0.24f, 0.25f, 0.26f);
        Color tree = l.index == 0 ? new Color(0.3f, 0.36f, 0.32f) : new Color(0.18f, 0.24f, 0.18f);
        for (int x = 0; x < W; x++)
        {
            float xm = (k * l.tileW) + x / ppmTile;              // metres along this layer
            // the city: blocks of buildings, ruined tops, a few lit windows
            int blockI = Mathf.FloorToInt(xm / (l.index == 0 ? 14f : 9f));
            float blockH = (l.index == 0 ? 10f : 6f) + WorldGen.Hash(blockI, 1, seed) * (l.index == 0 ? 26f : 14f);
            if (WorldGen.Hash(blockI, 2, seed) < 0.15f) blockH *= 0.35f;
            float inBlock = Mathf.Repeat(xm, l.index == 0 ? 14f : 9f) / (l.index == 0 ? 14f : 9f);
            float ruin = WorldGen.Hash(blockI, 3, seed) < 0.45f ? (WorldGen.Noise1(xm * 1.5f, seed) - 0.5f) * 5f * inBlock : 0f;
            float cityTop = (inBlock < 0.08f || inBlock > 0.95f) ? 0f : blockH + ruin;
            // the forest: rolling hills with a ragged treeline on them
            float hill = 3f + WorldGen.Fbm1(xm / 60f, seed + 1, 3) * 10f;
            float trees = hill + 4f + WorldGen.Noise1(xm / 1.8f, seed + 2) * 3f + (WorldGen.Hash(Mathf.FloorToInt(xm / 1.3f), 0, seed + 3) < 0.3f ? 2.5f : 0f);
            for (int y = 0; y < H; y++)
            {
                float ym = y / ppmTile;
                Color c = default;
                if (forest < 0.5f)
                {
                    if (ym < cityTop)
                    {
                        c = far;
                        bool window = (x % 3 == 1) && (y % 4 == 2) && ym < cityTop - 1f && WorldGen.Hash(x, y, seed + 7) < 0.06f;
                        if (window) c = new Color(0.62f, 0.55f, 0.36f);
                    }
                }
                else
                {
                    if (ym < hill) c = Color.Lerp(far, tree, 0.4f);
                    else if (ym < trees) c = tree;
                }
                if (c.a <= 0f) continue;
                c = Color.Lerp(c, hazeC, l.haze * (1f - ym / 60f) * 0.6f);
                c.a = 1f;
                px[y * W + x] = c;
            }
        }
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels32(px);
        tex.Apply();
        sr.sprite = Sprite.Create(tex, new Rect(0, 0, W, H), Vector2.zero, ppmTile / world.UnitsPerMetre, 0, SpriteMeshType.FullRect);
        return sr;
    }
}
