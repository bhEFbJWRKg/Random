// CITY MEMORY: the city remembers its buildings on the disk instead of making them again.
// When a building goes down because you've gone too far from it, its cubes are written to a file (on a worker thread,
// squeezed with Deflate), damage and all. When you come back it's read from that file instead of being worked out
// again from the map: the disk does the work the processor used to, and the holes you blew in it are still there.
// The files live in a folder of their own for this play (in Unity's temporary cache folder) and are all deleted when
// the game stops; a folder left by a game that crashed is cleared out the next time.
// What it's doing shows on screen (top right): how many buildings are on the disk, how much room they take, how many
// came back from it, and how many of those came back damaged.
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UnityEngine;

public class CityMemory
{
    const int Magic = 0x4D454D43, Version = 2;   // "CMEM" (2: build 183, buildings built in layers, leaves moved to 200)
    readonly string dir;
    readonly HashSet<int> onDisk = new HashSet<int>();                       // (main thread)
    readonly Dictionary<int, Task> writing = new Dictionary<int, Task>();    // (main thread)
    readonly ConcurrentDictionary<int, long> sizes = new ConcurrentDictionary<int, long>();
    public int Saved => onDisk.Count;
    public int loaded, loadedDamaged, damagedSaved;
    public long Bytes { get { long b = 0; foreach (var kv in sizes) b += kv.Value; return b; } }
    public float lastLoadMs, lastMakeMs;
    public bool Off;

    public CityMemory()
    {
        string root = Path.Combine(Application.temporaryCachePath, "CityMemory");
        try
        {
            // (a game that crashed left its folder: gone)
            if (Directory.Exists(root)) foreach (var old in Directory.GetDirectories(root)) try { Directory.Delete(old, true); } catch { }
            dir = Path.Combine(root, System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
        }
        catch (System.Exception e) { Off = true; Debug.LogWarning("City memory: can't use the disk (" + e.Message + "), buildings will be made again instead"); }
    }

    string PathOf(int index) => Path.Combine(dir, "b" + index + ".cube");
    public bool Has(int index) => !Off && onDisk.Contains(index);
    public Task Pending(int index) => writing.TryGetValue(index, out var t) && !t.IsCompleted ? t : null;

    // a building going down: its cubes as they are now, written out on a worker thread
    public void Save(int index, VoxelWorld v, CityBuildings.Cubes shape)
    {
        if (Off || v == null) return;
        var cells = v.RawCells; var scars = v.Scars(); bool damaged = v.Damaged;
        if (cells == null || shape.palette == null) return;
        var before = Pending(index);
        string path = PathOf(index);
        var t = Task.Run(() =>
        {
            before?.Wait();
            try
            {
                using (var f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                using (var z = new DeflateStream(f, System.IO.Compression.CompressionLevel.Fastest))
                using (var w = new BinaryWriter(z))
                {
                    w.Write(Magic); w.Write(Version);
                    w.Write(shape.nx); w.Write(shape.ny); w.Write(shape.nz);
                    w.Write(shape.min.x); w.Write(shape.min.y); w.Write(shape.min.z);
                    w.Write(shape.glass); w.Write(shape.leafFrom); w.Write(shape.glassThick);
                    w.Write(shape.palette.Length);
                    foreach (var c in shape.palette) { w.Write(c.r); w.Write(c.g); w.Write(c.b); w.Write(c.a); }
                    w.Write(cells.Length); w.Write(cells);
                    w.Write(scars != null ? scars.Length : 0);
                    if (scars != null) foreach (int s in scars) w.Write(s);
                }
                sizes[index] = new FileInfo(path).Length;
            }
            catch (System.Exception e) { Debug.LogWarning("City memory: couldn't write building " + index + ": " + e.Message); }
        });
        writing[index] = t;
        onDisk.Add(index);
        if (damaged) damagedSaved++;
    }

    // read back (on a worker thread): false if it isn't there or can't be read (then it's made again as usual)
    public bool TryLoad(int index, out CityBuildings.Cubes cu, out int[] scars)
    {
        cu = default; scars = null;
        string path = PathOf(index);
        if (Off || !File.Exists(path)) return false;
        try
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
            using (var z = new DeflateStream(f, CompressionMode.Decompress))
            using (var r = new BinaryReader(z))
            {
                if (r.ReadInt32() != Magic || r.ReadInt32() != Version) return false;
                cu.nx = r.ReadInt32(); cu.ny = r.ReadInt32(); cu.nz = r.ReadInt32();
                cu.min = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                cu.glass = r.ReadByte(); cu.leafFrom = r.ReadByte(); cu.glassThick = r.ReadSingle();
                cu.palette = new Color[r.ReadInt32()];
                for (int i = 0; i < cu.palette.Length; i++) cu.palette[i] = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                int n = r.ReadInt32();
                cu.cells = r.ReadBytes(n);
                if (cu.cells.Length != n || n != cu.nx * cu.ny * cu.nz) return false;
                int ns = r.ReadInt32();
                if (ns > 0) { scars = new int[ns]; for (int i = 0; i < ns; i++) scars[i] = r.ReadInt32(); }
            }
            return true;
        }
        catch { return false; }
    }

    // the game's stopping: wait (a moment) for what's still being written, then delete the lot
    public void Clear()
    {
        if (Off || dir == null) return;
        var list = new List<Task>(writing.Values);
        try { Task.WaitAll(list.ToArray(), 3000); } catch { }
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (System.Exception e) { Debug.LogWarning("City memory: couldn't delete " + dir + ": " + e.Message); }
        onDisk.Clear(); writing.Clear(); sizes.Clear();
        Off = true;
    }
}
