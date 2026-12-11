using System.Collections.Generic;
using UnityEngine;

// Everything you can find, what's where, and the cupboards, fridges, lockers and crates it's in.
// Containers appear by themselves in the world's buildings (and bins along the streets). You don't add any of this.
// What's in a container is decided by the world's seed, so every player finds the same things; once someone takes
// something, that's shared too (WorldSync).

// ================= Items =================
public enum ItemUse { None, Eat, Drink, Bandage, Heal, FirstAid }

public sealed class ItemDef
{
    public string id, name, info;
    public int stack = 1;
    public float kg;
    public ItemUse use;
    public float amount;                    // how much food, healing...
    public Texture2D icon;
}

public struct ItemStack
{
    public string id;
    public int count;
    public ItemStack(string id, int count) { this.id = id; this.count = count; }
    public ItemDef Def => Items.Get(id);
    public bool Empty => string.IsNullOrEmpty(id) || count <= 0;
}

public static class Items
{
    private static Dictionary<string, ItemDef> defs;

    public static ItemDef Get(string id)
    {
        if (defs == null) Build();
        return id != null && defs.TryGetValue(id, out ItemDef d) ? d : null;
    }

    public static IEnumerable<ItemDef> All { get { if (defs == null) Build(); return defs.Values; } }

    private enum Ic { Can, Bottle, Bag, Box, Roll, Kit, Jerry, Bar, Blade, Plate, Cell, Torch, Coil, Pills }

    private static void Add(string id, string name, string info, int stack, float kg, ItemUse use, float amount, Ic icon, int c1, int c2)
    {
        defs[id] = new ItemDef { id = id, name = name, info = info, stack = stack, kg = kg, use = use, amount = amount, icon = Icon(icon, c1, c2) };
    }

    private static void Build()
    {
        defs = new Dictionary<string, ItemDef>();
        Add("beans", "Canned beans", "Eat: a proper meal.", 6, 0.45f, ItemUse.Eat, 35f, Ic.Can, 0xB04A2A, 0xC8C0B0);
        Add("soup", "Canned soup", "Eat.", 6, 0.4f, ItemUse.Eat, 28f, Ic.Can, 0x2A6AB0, 0xC8C0B0);
        Add("tuna", "Tinned tuna", "Eat.", 8, 0.2f, ItemUse.Eat, 20f, Ic.Can, 0x3A8AC8, 0xE0D8C8);
        Add("chips", "Bag of chips", "Eat: not very filling.", 4, 0.15f, ItemUse.Eat, 12f, Ic.Bag, 0xE0B020, 0xC83020);
        Add("cereal", "Cereal", "Eat.", 3, 0.5f, ItemUse.Eat, 25f, Ic.Box, 0xD8A030, 0x4A8AC8);
        Add("water", "Bottle of water", "Drink.", 4, 0.5f, ItemUse.Drink, 8f, Ic.Bottle, 0x8AC0E0, 0x2A6AB0);
        Add("soda", "Can of soda", "Drink: sugar.", 6, 0.35f, ItemUse.Drink, 10f, Ic.Can, 0xC82A2A, 0xE8E8E8);
        Add("bandage", "Bandage", "Use: stops most bleeding.", 6, 0.05f, ItemUse.Bandage, 0.8f, Ic.Roll, 0xEDE8DE, 0xC8C0B0);
        Add("painkillers", "Painkillers", "Use: heals a little.", 4, 0.05f, ItemUse.Heal, 10f, Ic.Pills, 0xE8E8E2, 0xC83030);
        Add("antibiotics", "Antibiotics", "Use: heals.", 4, 0.05f, ItemUse.Heal, 18f, Ic.Pills, 0xE8E8E2, 0x2E9A4A);
        Add("firstaid", "First aid kit", "Use: heals a lot and stops bleeding.", 2, 0.6f, ItemUse.FirstAid, 45f, Ic.Kit, 0xC83030, 0xF0F0F0);
        Add("gascan", "Gas can", "Fuel for cars.", 1, 5f, ItemUse.None, 0f, Ic.Jerry, 0xC83020, 0x3A3A3A);
        Add("scrap", "Scrap metal", "For repairs.", 10, 0.5f, ItemUse.None, 0f, Ic.Plate, 0x8A9096, 0x5E646A);
        Add("tape", "Duct tape", "For repairs.", 5, 0.2f, ItemUse.None, 0f, Ic.Roll, 0x9AA0A6, 0x6E7478);
        Add("nails", "Box of nails", "For building.", 5, 0.4f, ItemUse.None, 0f, Ic.Box, 0x8A8E92, 0x5A4A3A);
        Add("rope", "Rope", "", 3, 0.6f, ItemUse.None, 0f, Ic.Coil, 0xB89A62, 0x7A6038);
        Add("batteries", "Batteries", "", 8, 0.1f, ItemUse.None, 0f, Ic.Cell, 0x2A2A2A, 0xC8A030);
        Add("flashlight", "Flashlight", "", 1, 0.3f, ItemUse.None, 0f, Ic.Torch, 0x3A3A3E, 0xE8E0A0);
        Add("matches", "Matches", "", 5, 0.05f, ItemUse.None, 0f, Ic.Box, 0xC83020, 0xE8D8B0);
        Add("knife", "Kitchen knife", "A weapon (not usable yet).", 1, 0.25f, ItemUse.None, 0f, Ic.Blade, 0xC8CCD0, 0x3A2A1A);
        Add("crowbar", "Crowbar", "A weapon (not usable yet).", 1, 1.5f, ItemUse.None, 0f, Ic.Bar, 0xB02020, 0x3A3A3A);
        Add("hammer", "Hammer", "A tool and a weapon (not usable yet).", 1, 0.7f, ItemUse.None, 0f, Ic.Bar, 0x6E6A64, 0x8A5A30);
        Add("wrench", "Wrench", "For repairs.", 1, 0.5f, ItemUse.None, 0f, Ic.Bar, 0x9AA0A6, 0x6E7478);
    }

    // A 16x16 picture for each item, drawn here
    private static Texture2D Icon(Ic kind, int c1, int c2)
    {
        const int N = 16;
        var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[N * N];
        Color32 A = Col(c1), B = Col(c2), D = Dark(A), O = new Color32(20, 18, 16, 255);
        void P(int x, int y, Color32 c) { if (x >= 0 && y >= 0 && x < N && y < N) px[y * N + x] = c; }
        void Rect(int x0, int y0, int x1, int y1, Color32 c) { for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) P(x, y, c); }
        void Box(int x0, int y0, int x1, int y1, Color32 c)
        {
            Rect(x0, y0, x1, y1, O); Rect(x0 + 1, y0 + 1, x1 - 1, y1 - 1, c);
            Rect(x0 + 1, y0 + 1, x0 + 1, y1 - 1, Light(c)); Rect(x1 - 1, y0 + 1, x1 - 1, y1 - 1, Dark(c));
        }
        switch (kind)
        {
            case Ic.Can: Box(4, 2, 11, 13, A); Rect(5, 6, 10, 9, B); Rect(5, 12, 10, 12, new Color32(200, 200, 205, 255)); break;
            case Ic.Bottle: Box(5, 1, 10, 11, A); Box(6, 11, 9, 14, A); Rect(6, 14, 9, 15, B); Rect(6, 4, 9, 7, B); break;
            case Ic.Bag: Box(3, 2, 12, 13, A); Rect(4, 6, 11, 9, B); Rect(3, 13, 12, 14, D); break;
            case Ic.Box: Box(3, 3, 12, 12, A); Rect(4, 7, 11, 8, B); break;
            case Ic.Pills: Box(5, 2, 10, 11, A); Box(4, 11, 11, 14, B); Rect(6, 5, 9, 8, B); break;
            case Ic.Roll: for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float dx = x - 7.5f, dy = y - 7.5f, r = dx * dx + dy * dy; if (r < 42f) P(x, y, r > 32f ? O : r < 6f ? O : r < 12f ? D : A); } break;
            case Ic.Kit: Box(2, 3, 13, 12, A); Rect(7, 5, 8, 10, B); Rect(5, 7, 10, 8, B); Rect(6, 12, 9, 13, O); break;
            case Ic.Jerry: Box(3, 1, 12, 12, A); Rect(5, 12, 7, 14, O); Rect(9, 12, 12, 13, B); Rect(5, 5, 10, 6, D); break;
            case Ic.Bar: for (int k = 0; k < 12; k++) { P(2 + k, 2 + k, A); P(3 + k, 2 + k, A); P(2 + k, 3 + k, D); } Rect(12, 12, 14, 13, B); Rect(2, 2, 3, 4, B); break;
            case Ic.Blade: for (int k = 0; k < 8; k++) { P(3 + k, 3 + k, A); P(4 + k, 3 + k, Light(A)); } Rect(11, 11, 13, 13, B); break;
            case Ic.Plate: for (int y = 3; y < 13; y++) for (int x = 2 + (y % 3); x < 14 - (y % 2); x++) P(x, y, (x + y) % 4 == 0 ? B : A); break;
            case Ic.Cell: Box(5, 2, 10, 13, A); Rect(6, 10, 9, 12, B); Rect(7, 13, 8, 14, B); break;
            case Ic.Torch: Box(2, 6, 11, 10, A); Box(11, 5, 14, 11, A); Rect(12, 6, 13, 10, B); break;
            case Ic.Coil: for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float dx = x - 7.5f, dy = y - 7.5f, r = dx * dx + dy * dy; if (r < 42f && r > 8f) P(x, y, ((int)r % 7) < 3 ? D : A); } break;
        }
        t.SetPixels32(px);
        t.Apply();
        return t;
    }

    private static Color32 Col(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    private static Color32 Dark(Color32 c) => new Color32((byte)(c.r * 0.65f), (byte)(c.g * 0.65f), (byte)(c.b * 0.65f), 255);
    private static Color32 Light(Color32 c) => new Color32((byte)Mathf.Min(255, c.r + 40), (byte)Mathf.Min(255, c.g + 40), (byte)Mathf.Min(255, c.b + 40), 255);

    // ================= What's where =================
    private struct Pick { public string id; public int min, max; public float weight; public Pick(string id, float w, int min = 1, int max = 1) { this.id = id; weight = w; this.min = min; this.max = max; } }

    private static Pick[] Table(WorldGen.Box box, WorldGen.B where)
    {
        switch (box)
        {
            case WorldGen.Box.Fridge: return new[] { new Pick("water", 3, 1, 2), new Pick("soda", 3, 1, 3), new Pick("tuna", 1) };
            case WorldGen.Box.Shelf:
                if (where == WorldGen.B.Hardware) return new[] { new Pick("nails", 3), new Pick("tape", 3), new Pick("rope", 2), new Pick("batteries", 2, 1, 4), new Pick("hammer", 1), new Pick("wrench", 1), new Pick("flashlight", 1) };
                if (where == WorldGen.B.GasStation) return new[] { new Pick("chips", 3), new Pick("soda", 3, 1, 2), new Pick("water", 2), new Pick("gascan", 2), new Pick("matches", 2), new Pick("batteries", 1, 1, 2) };
                return new[] { new Pick("beans", 3, 1, 2), new Pick("soup", 3, 1, 2), new Pick("tuna", 2, 1, 3), new Pick("chips", 2), new Pick("cereal", 2), new Pick("water", 2, 1, 2), new Pick("soda", 2) };
            case WorldGen.Box.Medicine: return new[] { new Pick("bandage", 4, 1, 3), new Pick("painkillers", 3, 1, 2), new Pick("antibiotics", 2), new Pick("firstaid", 1) };
            case WorldGen.Box.Locker: return new[] { new Pick("flashlight", 2), new Pick("batteries", 2, 1, 3), new Pick("bandage", 2), new Pick("crowbar", 0.8f) };
            case WorldGen.Box.Crate: return new[] { new Pick("scrap", 3, 1, 4), new Pick("nails", 2), new Pick("rope", 2), new Pick("gascan", 1), new Pick("tape", 2), new Pick("crowbar", 0.5f) };
            case WorldGen.Box.Toolbox: return new[] { new Pick("wrench", 2), new Pick("hammer", 2), new Pick("tape", 3), new Pick("nails", 2), new Pick("scrap", 1, 1, 2) };
            case WorldGen.Box.Counter: return new[] { new Pick("chips", 2), new Pick("matches", 2), new Pick("batteries", 2, 1, 2), new Pick("painkillers", 1), new Pick("soda", 2) };
            case WorldGen.Box.Wardrobe: return new[] { new Pick("bandage", 2), new Pick("flashlight", 1), new Pick("matches", 1), new Pick("rope", 1) };
            case WorldGen.Box.Trash: return new[] { new Pick("scrap", 2), new Pick("tape", 1), new Pick("chips", 1), new Pick("batteries", 1) };
            default: return new[] { new Pick("beans", 2), new Pick("painkillers", 1), new Pick("knife", 1), new Pick("matches", 1), new Pick("batteries", 1) };
        }
    }

    // What's in a container the first time anyone opens it (the same for everyone with this seed)
    public static List<ItemStack> Roll(int seed, WorldGen.Container c)
    {
        var list = new List<ItemStack>();
        Pick[] t = Table(c.box, c.where);
        float total = 0f;
        foreach (Pick p in t) total += p.weight;
        float h(int k) => WorldGen.Hash(c.id, k, seed + 9000);
        int count = h(0) < 0.18f ? 0 : 1 + (int)(h(1) * (c.box == WorldGen.Box.Trash ? 1.5f : 3.2f));   // some have been emptied already
        for (int k = 0; k < count; k++)
        {
            float r = h(10 + k) * total;
            foreach (Pick p in t)
            {
                if ((r -= p.weight) > 0f) continue;
                int n = p.min + (int)(h(30 + k) * (p.max - p.min + 1));
                Merge(list, p.id, Mathf.Clamp(n, p.min, p.max));
                break;
            }
        }
        return list;
    }

    // Puts items into a list, stacking where it can. Returns how many didn't fit (no slot limit if slots <= 0)
    public static int Merge(List<ItemStack> list, string id, int count, int slots = 0)
    {
        ItemDef d = Get(id);
        if (d == null) return count;
        for (int i = 0; i < list.Count && count > 0; i++)
        {
            if (list[i].id != id || list[i].count >= d.stack) continue;
            int take = Mathf.Min(count, d.stack - list[i].count);
            list[i] = new ItemStack(id, list[i].count + take);
            count -= take;
        }
        while (count > 0 && (slots <= 0 || list.Count < slots))
        {
            int take = Mathf.Min(count, d.stack);
            list.Add(new ItemStack(id, take));
            count -= take;
        }
        return count;
    }
}

// ================= Containers in the world =================
public static class LootSpots
{
    private static readonly Dictionary<int, List<ItemStack>> contents = new Dictionary<int, List<ItemStack>>();
    private static readonly Dictionary<int, LootContainer> live = new Dictionary<int, LootContainer>();
    public static event System.Action<int, List<ItemStack>> Changed;     // a container's contents changed here (WorldSync sends it)

    public static void Reset()
    {
        foreach (var kv in live) if (kv.Value != null) Object.Destroy(kv.Value.gameObject);
        live.Clear();
        contents.Clear();
    }

    public static IEnumerable<KeyValuePair<int, List<ItemStack>>> Opened => contents;

    // What's in it now
    public static List<ItemStack> Contents(World w, WorldGen.Container c)
    {
        if (!contents.TryGetValue(c.id, out List<ItemStack> l)) contents[c.id] = l = Items.Roll(w.Seed, c);
        return l;
    }

    public static void SetContents(int id, List<ItemStack> items, bool local)
    {
        contents[id] = items;
        if (local) Changed?.Invoke(id, items);
    }

    public static void ChunkLoaded(World w, Vector2Int key)
    {
        float cu = w.Settings.chunk / w.Settings.ppm;                         // a chunk's width in metres
        float x0 = key.x * cu, x1 = x0 + cu, y0 = key.y * cu, y1 = y0 + cu;
        foreach (WorldGen.Container c in WorldGen.ContainersIn(w.Settings, x0, x1))
        {
            if (c.y < y0 || c.y >= y1 || live.ContainsKey(c.id)) continue;
            live[c.id] = LootContainer.Make(w, c);
        }
    }

    private static readonly List<int> pruneScratch = new List<int>();
    public static void Prune(World w)
    {
        var drop = pruneScratch; drop.Clear();   // (reused: called whenever chunks are put away)
        foreach (var kv in live)
            if (kv.Value == null || !World.Loaded(kv.Value.transform.position + Vector3.up * 0.1f)) drop.Add(kv.Key);
        foreach (int id in drop) { if (live[id] != null) Object.Destroy(live[id].gameObject); live.Remove(id); }
    }

    // The container nearest this point, within reach (world units)
    public static LootContainer Nearest(Vector2 p, float reach)
    {
        LootContainer best = null;
        float bd = reach;
        foreach (var kv in live)
        {
            if (kv.Value == null) continue;
            float d = Vector2.Distance(kv.Value.Centre, p);
            if (d < bd) { bd = d; best = kv.Value; }
        }
        return best;
    }
}

// A fridge, shelf, locker, crate... standing in a building. Drawn here at the world's pixel size.
public class LootContainer : MonoBehaviour
{
    public WorldGen.Container info;
    private SpriteRenderer sr;
    private static readonly Dictionary<WorldGen.Box, Sprite> sprites = new Dictionary<WorldGen.Box, Sprite>();
    private static float spritePpu;

    public Vector2 Centre => sr != null ? (Vector2)sr.bounds.center : (Vector2)transform.position;
    public string Name
    {
        get
        {
            switch (info.box)
            {
                case WorldGen.Box.Medicine: return "Medicine cabinet";
                case WorldGen.Box.Trash: return "Bin";
                case WorldGen.Box.Toolbox: return "Toolbox";
                default: return info.box.ToString();
            }
        }
    }

    public static LootContainer Make(World w, WorldGen.Container c)
    {
        var go = new GameObject(c.box.ToString());
        go.transform.SetParent(w.transform, false);
        go.transform.position = new Vector3(c.x * w.UnitsPerMetre, c.y * w.UnitsPerMetre, 0f);
        var lc = go.AddComponent<LootContainer>();
        lc.info = c;
        lc.sr = go.AddComponent<SpriteRenderer>();
        lc.sr.sprite = Art(w, c.box);
        SpriteRenderer template = w.GetComponentInChildren<SpriteRenderer>();
        if (template != null) { lc.sr.sharedMaterial = template.sharedMaterial; lc.sr.sortingLayerID = template.sortingLayerID; }
        lc.sr.sortingOrder = -6;                                               // in front of the walls, behind people
        return lc;
    }

    // Each kind drawn once, in metres, at the world's pixels per metre
    private static Sprite Art(World w, WorldGen.Box box)
    {
        if (!Mathf.Approximately(spritePpu, w.PPU)) { sprites.Clear(); spritePpu = w.PPU; }
        if (sprites.TryGetValue(box, out Sprite s)) return s;
        float ppm = w.Settings.ppm;
        float wm, hm;
        switch (box)
        {
            case WorldGen.Box.Fridge: wm = 0.75f; hm = 1.8f; break;
            case WorldGen.Box.Shelf: wm = 1.2f; hm = 1.7f; break;
            case WorldGen.Box.Locker: wm = 0.55f; hm = 1.9f; break;
            case WorldGen.Box.Crate: wm = 1.0f; hm = 0.8f; break;
            case WorldGen.Box.Counter: wm = 1.4f; hm = 1.0f; break;
            case WorldGen.Box.Medicine: wm = 0.9f; hm = 1.5f; break;
            case WorldGen.Box.Toolbox: wm = 0.6f; hm = 0.35f; break;
            case WorldGen.Box.Wardrobe: wm = 1.0f; hm = 1.95f; break;
            case WorldGen.Box.Trash: wm = 0.6f; hm = 0.9f; break;
            default: wm = 0.9f; hm = 0.9f; break;
        }
        int W = Mathf.Max(4, Mathf.RoundToInt(wm * ppm)), H = Mathf.Max(4, Mathf.RoundToInt(hm * ppm));
        var px = new Color32[W * H];
        Color32 C(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        Color32 body, dark, light;
        switch (box)
        {
            case WorldGen.Box.Fridge: body = C(0xC8CCC6); break;
            case WorldGen.Box.Locker: body = C(0x5A6E82); break;
            case WorldGen.Box.Crate: body = C(0x9A7A4A); break;
            case WorldGen.Box.Medicine: body = C(0xE2E4DE); break;
            case WorldGen.Box.Toolbox: body = C(0xB02A20); break;
            case WorldGen.Box.Trash: body = C(0x3E5A3A); break;
            case WorldGen.Box.Shelf: body = C(0x7A7E82); break;
            default: body = C(0x6A4A2E); break;
        }
        dark = new Color32((byte)(body.r * 0.62f), (byte)(body.g * 0.62f), (byte)(body.b * 0.62f), 255);
        light = new Color32((byte)Mathf.Min(255, body.r + 30), (byte)Mathf.Min(255, body.g + 30), (byte)Mathf.Min(255, body.b + 30), 255);
        float h = 0f;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                bool edge = x == 0 || y == 0 || x == W - 1 || y == H - 1;
                Color32 c = edge ? dark : x < 2 ? light : x > W - 3 ? dark : body;
                float u = x / (float)W, v = y / (float)H;
                switch (box)
                {
                    case WorldGen.Box.Fridge: if (Mathf.Abs(v - 0.68f) < 0.012f) c = dark; if (u > 0.82f && u < 0.88f && (v > 0.4f && v < 0.6f || v > 0.75f && v < 0.9f)) c = C(0x8A8E8A); break;
                    case WorldGen.Box.Locker: if (Mathf.Abs(u - 0.5f) < 0.03f) c = dark; if (v > 0.8f && v < 0.9f && ((x / 2) % 2 == 0)) c = dark; break;
                    case WorldGen.Box.Crate: if (y % Mathf.Max(3, H / 4) == 0 || Mathf.Abs(u - v) < 0.04f) c = dark; break;
                    case WorldGen.Box.Shelf: if (!edge && x > 1 && x < W - 2) { int row = H / 4; c = y % row < 2 ? body : C(0x2E2A26); if (y % row >= 2 && y % row < row - 2) { h = WorldGen.Hash(x / 3, y / row, 77); if (h > 0.5f) c = h > 0.8f ? C(0xC84A3A) : h > 0.65f ? C(0xE8C04A) : C(0x4A8AC8); } } break;
                    case WorldGen.Box.Medicine: if (Mathf.Abs(u - 0.5f) < 0.02f) c = dark; if (Mathf.Abs(u - 0.5f) < 0.16f && Mathf.Abs(v - 0.72f) < 0.04f || Mathf.Abs(u - 0.5f) < 0.05f && Mathf.Abs(v - 0.72f) < 0.12f) c = C(0x2E9A4A); break;
                    case WorldGen.Box.Counter: if (v > 0.9f) c = C(0x4A3A2A); else if (Mathf.Abs(v - 0.55f) < 0.02f) c = dark; break;
                    case WorldGen.Box.Toolbox: if (v > 0.8f && (u < 0.3f || u > 0.7f)) c = default; if (v > 0.55f && v < 0.62f) c = C(0x2A2A2A); break;
                    case WorldGen.Box.Trash: if (v > 0.88f) c = dark; else if ((x % 4) == 0) c = dark; break;
                    case WorldGen.Box.Wardrobe: if (Mathf.Abs(u - 0.5f) < 0.02f) c = dark; if (Mathf.Abs(u - 0.43f) < 0.03f && Mathf.Abs(v - 0.5f) < 0.04f || Mathf.Abs(u - 0.57f) < 0.03f && Mathf.Abs(v - 0.5f) < 0.04f) c = C(0xC8A84A); break;
                    case WorldGen.Box.Cabinet: if (Mathf.Abs(v - 0.5f) < 0.02f) c = dark; if (Mathf.Abs(u - 0.5f) < 0.06f && (Mathf.Abs(v - 0.3f) < 0.03f || Mathf.Abs(v - 0.75f) < 0.03f)) c = C(0xC8A84A); break;
                }
                px[y * W + x] = c;
            }
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels32(px);
        tex.Apply();
        s = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0f), w.PPU, 0, SpriteMeshType.FullRect);
        sprites[box] = s;
        return s;
    }
}
