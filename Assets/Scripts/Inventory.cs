using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Your backpack. Press E to open and close it (Esc closes it too).
// Standing next to a fridge, cupboard, locker, crate or bin, its contents show beside yours:
//   click an item in it to take it, click one of yours to put it in.
//   Right-click one of yours to use it (eat, drink, bandage, heal).
// Added to your stickman automatically. You don't need to add it yourself.
public class Inventory : MonoBehaviour
{
    [Tooltip("Slots in the backpack")]
    [SerializeField] private int slots = 24;
    [Tooltip("Most weight you can carry, kg")]
    [SerializeField] private float maxKg = 25f;
    [Tooltip("How far away you can reach into a container, metres")]
    [SerializeField] private float reachMetres = 1.4f;

    public static bool IsOpen { get; private set; }
    public readonly List<ItemStack> items = new List<ItemStack>();

    private StickmanController me;
    private LootContainer near;
    private string message = "";
    private float messageUntil;
    private GUIStyle title, small, count, tip;
    private Texture2D panel, slotTex, slotHover;

    // Gives the player a backpack (once there is a player)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        var go = new GameObject("Inventory boot");
        go.AddComponent<InventoryBoot>();
    }

    private void Awake() => me = GetComponent<StickmanController>();

    public float Kg
    {
        get { float k = 0f; foreach (ItemStack s in items) { ItemDef d = s.Def; if (d != null) k += d.kg * s.count; } return k; }
    }

    // Adds items; returns how many didn't fit
    public int Add(string id, int count)
    {
        ItemDef d = Items.Get(id);
        if (d == null) return count;
        int canByWeight = d.kg > 0f ? Mathf.FloorToInt((maxKg - Kg) / d.kg + 1e-4f) : count;
        int give = Mathf.Min(count, Mathf.Max(0, canByWeight));
        int left = Items.Merge(items, id, give, slots);
        return count - give + left;
    }

    public int CountOf(string id) { int n = 0; foreach (ItemStack s in items) if (s.id == id) n += s.count; return n; }

    // Takes up to this many out of the backpack; returns how many it got
    public int Take(string id, int count)
    {
        int got = 0;
        for (int i = items.Count - 1; i >= 0 && got < count; i--)
        {
            if (items[i].id != id) continue;
            int t = Mathf.Min(count - got, items[i].count);
            got += t;
            if (t >= items[i].count) items.RemoveAt(i); else items[i] = new ItemStack(id, items[i].count - t);
        }
        return got;
    }

    private void Update()
    {
        using var perf = PerfLog.Time(this, "Update");
        if (me == null || StickmanController.Player != me) return;
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.eKey.wasPressedThisFrame) IsOpen = !IsOpen && !me.IsDead;
            if (kb.escapeKey.wasPressedThisFrame) IsOpen = false;
        }
        if (me.IsDead) IsOpen = false;
        World w = World.Instance;
        near = w != null && w.Ready ? LootSpots.Nearest(me.SmoothPosition, reachMetres * w.UnitsPerMetre) : null;
    }

    private void OnDisable() { if (StickmanController.Player == me) IsOpen = false; }

    // ================= Using things =================
    private void Use(int i)
    {
        ItemStack s = items[i];
        ItemDef d = s.Def;
        if (d == null) return;
        switch (d.use)
        {
            case ItemUse.Eat: me.Eat(d.amount); Say($"Ate the {d.name.ToLower()}."); break;
            case ItemUse.Drink: me.Eat(d.amount); me.SetBreath(me.MaxStamina); Say($"Drank the {d.name.ToLower()}."); break;
            case ItemUse.Bandage: me.Bandage(d.amount); Say("Bandaged the wounds."); break;
            case ItemUse.Heal: me.Heal(d.amount); Say($"Took the {d.name.ToLower()}."); break;
            case ItemUse.FirstAid: me.Heal(d.amount); me.Bandage(1f); Say("Patched up with the first aid kit."); break;
            default: Say($"{d.name}: can't use that yet."); return;
        }
        if (s.count <= 1) items.RemoveAt(i); else items[i] = new ItemStack(s.id, s.count - 1);
    }

    private void Take(List<ItemStack> from, int i)
    {
        ItemStack s = from[i];
        int left = Add(s.id, s.count);
        if (left == s.count) { Say(Kg >= maxKg - 0.01f ? "Too heavy." : "No room."); return; }
        if (left > 0) from[i] = new ItemStack(s.id, left); else from.RemoveAt(i);
        LootSpots.SetContents(near.info.id, from, true);
    }

    private void Put(int i, List<ItemStack> into)
    {
        ItemStack s = items[i];
        if (into.Count >= 12 && !into.Exists(x => x.id == s.id)) { Say("It's full."); return; }
        Items.Merge(into, s.id, s.count);
        items.RemoveAt(i);
        LootSpots.SetContents(near.info.id, into, true);
    }

    private void Say(string m) { message = m; messageUntil = Time.time + 2.5f; }

    // ================= Drawing it =================
    private void Styles()
    {
        if (title != null) return;
        title = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.92f, 0.9f, 0.85f) } };
        small = new GUIStyle(GUI.skin.label) { fontSize = 12, normal = { textColor = new Color(0.75f, 0.73f, 0.68f) }, wordWrap = true };
        count = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerRight, normal = { textColor = Color.white } };
        tip = new GUIStyle(GUI.skin.box) { fontSize = 13, alignment = TextAnchor.UpperLeft, wordWrap = true, normal = { textColor = Color.white } };
        panel = Flat(new Color(0.08f, 0.08f, 0.09f, 0.92f));
        slotTex = Flat(new Color(0.2f, 0.2f, 0.21f, 1f));
        slotHover = Flat(new Color(0.33f, 0.31f, 0.27f, 1f));
    }

    private static Texture2D Flat(Color c) { var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t; }

    private void OnGUI()
    {
        if (me == null || StickmanController.Player != me) return;
        Styles();
        // a hint when you're next to something to search
        if (!IsOpen)
        {
            if (near != null) GUI.Label(new Rect(Screen.width * 0.5f - 120, Screen.height - 70, 240, 24), $"E: search the {near.Name.ToLower()}", title);
            if (Time.time < messageUntil) GUI.Label(new Rect(Screen.width * 0.5f - 160, Screen.height - 44, 320, 24), message, small);
            return;
        }
        const int S = 56, Pad = 6, Cols = 6;
        string hover = null;
        Event ev = Event.current;

        // the backpack
        int rows = Mathf.CeilToInt(slots / (float)Cols);
        float pw = Cols * (S + Pad) + Pad + 20, ph = rows * (S + Pad) + 90;
        float px = Screen.width * 0.5f - (near != null ? pw + 10 : pw * 0.5f), py = Screen.height * 0.5f - ph * 0.5f;
        GUI.DrawTexture(new Rect(px, py, pw, ph), panel);
        GUI.Label(new Rect(px + 14, py + 8, pw, 24), "Backpack", title);
        GUI.Label(new Rect(px + 14, py + 30, pw - 28, 20), $"{Kg:0.0} / {maxKg:0} kg      Right-click: use      Click: put away", small);
        for (int i = 0; i < slots; i++)
        {
            var r = new Rect(px + 10 + Pad + (i % Cols) * (S + Pad), py + 56 + (i / Cols) * (S + Pad), S, S);
            bool over = r.Contains(ev.mousePosition);
            GUI.DrawTexture(r, over ? slotHover : slotTex);
            if (i >= items.Count) continue;
            ItemStack s = items[i];
            ItemDef d = s.Def;
            if (d == null) continue;
            GUI.DrawTexture(new Rect(r.x + 6, r.y + 6, S - 12, S - 12), d.icon, ScaleMode.ScaleToFit);
            if (s.count > 1) GUI.Label(new Rect(r.x, r.y, S - 4, S - 2), s.count.ToString(), count);
            if (over)
            {
                hover = $"<b>{d.name}</b>\n{d.info}\n{d.kg * s.count:0.##} kg";
                if (ev.type == EventType.MouseDown)
                {
                    if (ev.button == 1) Use(i);
                    else if (ev.button == 0 && near != null) Put(i, LootSpots.Contents(World.Instance, near.info));
                    ev.Use();
                    break;
                }
            }
        }

        // the container you're next to
        if (near != null)
        {
            List<ItemStack> inside = LootSpots.Contents(World.Instance, near.info);
            float cw = 4 * (S + Pad) + Pad + 20, ch = 3 * (S + Pad) + 90;
            float cx = Screen.width * 0.5f + 10, cy = Screen.height * 0.5f - ch * 0.5f;
            GUI.DrawTexture(new Rect(cx, cy, cw, ch), panel);
            GUI.Label(new Rect(cx + 14, cy + 8, cw, 24), near.Name, title);
            GUI.Label(new Rect(cx + 14, cy + 30, cw - 28, 20), inside.Count == 0 ? "Empty." : "Click: take", small);
            for (int i = 0; i < 12; i++)
            {
                var r = new Rect(cx + 10 + Pad + (i % 4) * (S + Pad), cy + 56 + (i / 4) * (S + Pad), S, S);
                bool over = r.Contains(ev.mousePosition);
                GUI.DrawTexture(r, over ? slotHover : slotTex);
                if (i >= inside.Count) continue;
                ItemStack s = inside[i];
                ItemDef d = s.Def;
                if (d == null) continue;
                GUI.DrawTexture(new Rect(r.x + 6, r.y + 6, S - 12, S - 12), d.icon, ScaleMode.ScaleToFit);
                if (s.count > 1) GUI.Label(new Rect(r.x, r.y, S - 4, S - 2), s.count.ToString(), count);
                if (over)
                {
                    hover = $"<b>{d.name}</b>\n{d.info}\n{d.kg * s.count:0.##} kg";
                    if (ev.type == EventType.MouseDown && ev.button == 0) { Take(inside, i); ev.Use(); break; }
                }
            }
        }
        if (hover != null)
        {
            tip.richText = true;
            var m = ev.mousePosition;
            GUI.Box(new Rect(m.x + 16, m.y + 10, 220, 64), hover, tip);
        }
        if (Time.time < messageUntil) GUI.Label(new Rect(px + 14, py + ph - 26, pw - 28, 20), message, small);
    }
}

// Waits for the player's stickman and gives him a backpack
public class InventoryBoot : MonoBehaviour
{
    private void Update()
    {
        StickmanController p = StickmanController.Player;
        if (p == null) return;
        Inventory inv = p.GetComponent<Inventory>();
        if (inv == null) inv = p.gameObject.AddComponent<Inventory>();
    }
}
