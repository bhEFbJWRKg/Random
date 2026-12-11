// Blueprints: buildings and things made from 3D models (voxelize.py turns a model into a .bytes blueprint), built in
// the world as breakable voxel objects like the trees and rocks. Blow a wall out of a house and what it held up falls.
//
// Where they go: Assets/Resources/Blueprints/name.bytes (make the folders if they aren't there). Every blueprint in
// that folder is found at the start.
// Test key 9: builds the next blueprint where you're aiming, facing you (each press, the next one).
// Standing one up on the hills: the ground where it stands is cleared to its floor (cut flat), and under it, down to
// the lowest ground round it, a stone footing is added, so no corner hangs in the air. Trees, bushes and rocks in its
// way go.
//
// The file (VXB1): "VXB1", its size in cubes (x, y, z as ushorts), the cube size (a float, 0.2), how many colours
// (a byte), the colours (RGB bytes), then the cubes run-length packed (a colour number, 0 for empty, then how many in
// a row as a ushort), x fastest, then y, then z.
using System.Collections.Generic;
using UnityEngine;

public static class VoxelBlueprint
{
    public class Print
    {
        public string name; public int nx, ny, nz; public float cube;
        public Color[] palette; public byte[] cells;   // cells[(z * ny + y) * nx + x]: 0 empty, else palette[value - 1]
    }

    static List<Print> all;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { all = null; next = 0; }

    // every blueprint in Resources/Blueprints
    public static List<Print> All
    {
        get
        {
            if (all != null) return all;
            all = new List<Print>();
            foreach (var t in Resources.LoadAll<TextAsset>("Blueprints"))
            {
                var p = Read(t.name, t.bytes);
                if (p != null) all.Add(p); else Debug.LogWarning("Blueprint " + t.name + " isn't a VXB1 blueprint (make it with voxelize.py)");
            }
            return all;
        }
    }
    public static Print Get(string name) { foreach (var p in All) if (p.name == name) return p; return null; }

    public static Print Read(string name, byte[] b)
    {
        if (b == null || b.Length < 15 || b[0] != 'V' || b[1] != 'X' || b[2] != 'B' || b[3] != '1') return null;
        var p = new Print { name = name };
        p.nx = System.BitConverter.ToUInt16(b, 4); p.ny = System.BitConverter.ToUInt16(b, 6); p.nz = System.BitConverter.ToUInt16(b, 8);
        p.cube = System.BitConverter.ToSingle(b, 10);
        int np = b[14];
        p.palette = new Color[np];
        for (int i = 0; i < np; i++) p.palette[i] = new Color(b[15 + i * 3] / 255f, b[16 + i * 3] / 255f, b[17 + i * 3] / 255f);
        p.cells = new byte[p.nx * p.ny * p.nz];
        int o = 15 + np * 3, k = 0;
        while (o + 2 < b.Length && k < p.cells.Length)
        {
            byte v = b[o]; int run = System.BitConverter.ToUInt16(b, o + 1); o += 3;
            for (int r = 0; r < run && k < p.cells.Length; r++) p.cells[k++] = v;
        }
        if (Mathf.Abs(p.cube - VoxelWorld.H) > 0.001f) Debug.LogWarning($"Blueprint {name} is made of {p.cube} m cubes; the game's are {VoxelWorld.H} m (it'll be built at that size)");
        return p;
    }

    // a quarter turn (round the up axis) of the cubes, turns times
    static byte[] Turn(Print p, int turns, out int nx, out int nz)
    {
        nx = p.nx; nz = p.nz;
        var c = p.cells;
        turns = ((turns % 4) + 4) % 4;
        for (int t = 0; t < turns; t++)
        {
            int ox = nx, oz = nz;
            var r = new byte[c.Length];
            for (int z = 0; z < oz; z++) for (int y = 0; y < p.ny; y++) for (int x = 0; x < ox; x++)
                    {
                        // (x, z) goes to (z, ox - 1 - x): a quarter turn
                        int rx = z, rz = ox - 1 - x;
                        r[(rz * p.ny + y) * oz + rx] = c[(z * p.ny + y) * ox + x];
                    }
            c = r; nx = oz; nz = ox;
        }
        return c;
    }

    static readonly Color Footing = new Color(0.46f, 0.44f, 0.41f);
    static readonly RaycastHit[] rays = new RaycastHit[16];

    // the ground (not plants, people or loose things) under a point, or null
    static bool GroundAt(Vector3 at, out float y)
    {
        y = 0f;
        CollisionBubbles.Ray(at + Vector3.up * 40f, Vector3.down, 120f);
        int n = Physics.RaycastNonAlloc(at + Vector3.up * 40f, Vector3.down, rays, 120f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity; bool any = false;
        for (int i = 0; i < n; i++)
        {
            var c = rays[i].collider;
            if (c == null || !(VoxelTerrain.Owns(c) || c.GetComponentInParent<VoxelFloor>() != null)) continue;
            if (rays[i].point.y > best) { best = rays[i].point.y; any = true; }
        }
        y = best;
        return any;
    }

    // build it standing on the ground at `at` (the middle of its footprint), turned `turns` quarter turns
    public static VoxelWorld Place(Print p, Vector3 at, int turns, Transform parent = null)
    {
        if (p == null) return null;
        float H = VoxelWorld.H;
        bool side = (((turns % 4) + 4) % 4) % 2 == 1;
        float W = (side ? p.nz : p.nx) * H, D = (side ? p.nx : p.nz) * H;
        // where the ground is under it: its floor at the middle height, the footing down to the lowest
        var hs = new List<float>();
        for (int k = 0; k < 9; k++)
        {
            Vector3 q = at + new Vector3(((k % 3) - 1) * W * 0.45f, 0f, ((k / 3) - 1) * D * 0.45f);
            if (GroundAt(q, out float gy)) hs.Add(gy);
        }
        if (hs.Count == 0) hs.Add(at.y);
        hs.Sort();
        return Build(p, at, turns, parent, hs[hs.Count / 2], hs[0]);
    }

    // build it with its floor at `floor` and its stone footing reaching down to `low` (villages work these out from
    // the land itself, so a village is built the same every time you come back to it)
    // the box of ground a building clears (its middle and half its size): flat at its floor, as wide as it is when turned.
    // VoxelTerrain asks for it before the ground there is made, so the ground comes out already cleared.
    public static bool ClearArea(Print p, Vector3 at, int turns, float floor, out Vector3 mid, out Vector3 half)
    {
        mid = half = Vector3.zero;
        if (p == null) return false;
        float H = VoxelWorld.H;
        bool sideways = (((turns % 4) + 4) % 4) % 2 == 1;
        int nx = sideways ? p.nz : p.nx, nz = sideways ? p.nx : p.nz;
        mid = new Vector3(at.x, floor + p.ny * H * 0.5f, at.z) + Vector3.up * 0.02f;
        half = new Vector3(nx * H * 0.5f + 0.1f, p.ny * H * 0.5f, nz * H * 0.5f + 0.1f);
        return true;
    }

    public static VoxelWorld Build(Print p, Vector3 at, int turns, Transform parent, float floor, float low)
    {
        if (p == null) return null;
        float H = VoxelWorld.H;
        var cells = Turn(p, turns, out int nx, out int nz);
        int ny = p.ny;
        float W = nx * H, D = nz * H;
        int R = Mathf.Clamp(Mathf.CeilToInt((floor - low) / H) + 1, 1, 20);   // footing rows (at least one, sunk in)
        // the ground in its way cleared, flat at its floor (and what grows there goes)
        Vector3 mid = new Vector3(at.x, floor + ny * H * 0.5f, at.z);
        // (exactly the box ClearArea gives: the ground made after it was asked for already has it, so nothing redraws)
        ClearArea(p, at, turns, floor, out Vector3 cm, out Vector3 ch);
        VoxelTerrain.ClearBox(cm, ch);
        var box = new Bounds(mid, new Vector3(W, ny * H, D));
        for (int i = VoxelWorld.All.Count - 1; i >= 0; i--)
        {
            var v = VoxelWorld.All[i];
            if (v == null || v.Loose) continue;
            string n = v.name;
            if (n != "Tree" && n != "Pine" && n != "Bush" && n != "Rock") continue;
            var r = v.GetComponentInChildren<Renderer>();
            if (r != null && r.bounds.Intersects(box)) Object.Destroy(v.gameObject);
        }
        // the footing: stone under everything on its bottom layer, down into the ground
        int nyAll = ny + R;
        var full = new byte[nx * nyAll * nz];
        byte stone = (byte)(p.palette.Length + 1);
        for (int z = 0; z < nz; z++)
            for (int x = 0; x < nx; x++)
            {
                bool under = cells[(z * ny + 0) * nx + x] != 0 || (ny > 1 && cells[(z * ny + 1) * nx + x] != 0);
                if (under) for (int y = 0; y < R; y++) full[(z * nyAll + y) * nx + x] = stone;
                for (int y = 0; y < ny; y++) full[(z * nyAll + y + R) * nx + x] = cells[(z * ny + y) * nx + x];
            }
        var pal = new Color[p.palette.Length + 1];
        System.Array.Copy(p.palette, pal, p.palette.Length); pal[pal.Length - 1] = Footing;
        Vector3 min = new Vector3(at.x - W * 0.5f, floor - R * H, at.z - D * 0.5f);
        return VoxelWorld.Shape(parent, p.name, min, nx, nyAll, nz, full, pal, VoxelWorld.Anchor.Bottom, true);
    }

    // test key 9: the next one, where you're aiming, its front facing you
    static int next;
    public static string PlaceNext(Vector3 at, Vector3 lookDir)
    {
        var list = All;
        if (list.Count == 0) return "no blueprints: put .bytes files from voxelize.py in Assets/Resources/Blueprints";
        var p = list[next % list.Count]; next++;
        // its front (the model's -Z) toward you: a quarter turn for every 90 degrees you're looking round
        float yaw = Mathf.Atan2(lookDir.x, lookDir.z) * Mathf.Rad2Deg;
        int turns = Mathf.RoundToInt(yaw / 90f);
        Place(p, at, turns);
        return "built " + p.name;
    }
}
