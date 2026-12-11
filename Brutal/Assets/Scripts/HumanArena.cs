// The arena: a simple square of concrete, 40 m across, walled in on all four sides and roofed over, with pillars and
// low walls to duck behind. The floor (VoxelFloor) and everything standing on it (VoxelWorld) can be broken. HumanSandbox builds it when the scene starts (or call HumanArena.Build() yourself).
using UnityEngine;

public static class HumanArena
{
    public const float Half = 20f;        // the floor inside the walls runs from -20 to 20 m on both sides
    public const float WallHeight = 10f, WallThick = 0.6f, PillarHeight = 4f, RoofThick = 0.5f;

    static readonly Color RoofCol = new Color(0.55f, 0.55f, 0.57f), FloorCol = new Color(0.62f, 0.6f, 0.56f), WallCol = new Color(0.5f, 0.5f, 0.52f);
    static readonly Color PillarCol = new Color(0.56f, 0.54f, 0.5f), CoverCol = new Color(0.52f, 0.48f, 0.44f);

    public static GameObject Build()
    {
        var old = GameObject.Find("Arena");
        if (old != null) Object.Destroy(old);
        var root = new GameObject("Arena").transform;
        blocks.Clear();

        float outer = Half + WallThick;
        // under the voxel floor (VoxelFloor, made below): a solid base as deep as the floor can be dug
        float baseTop = VoxelFloor.Bottom - 0.01f;
        Block(root, "Floor Base", new Vector3(0f, baseTop - 0.5f, 0f), new Vector3(outer * 2f, 1f, outer * 2f), FloorCol * 0.8f);
        // under the walls, where the voxel floor doesn't reach: floor level, as before
        Block(root, "Floor Edge", new Vector3(0f, (baseTop) / 2f, Half + WallThick / 2f), new Vector3(outer * 2f, -baseTop, WallThick), WallCol);
        Block(root, "Floor Edge", new Vector3(0f, (baseTop) / 2f, -Half - WallThick / 2f), new Vector3(outer * 2f, -baseTop, WallThick), WallCol);
        Block(root, "Floor Edge", new Vector3(Half + WallThick / 2f, (baseTop) / 2f, 0f), new Vector3(WallThick, -baseTop, Half * 2f), WallCol);
        Block(root, "Floor Edge", new Vector3(-Half - WallThick / 2f, (baseTop) / 2f, 0f), new Vector3(WallThick, -baseTop, Half * 2f), WallCol);

        // everything standing on the floor is breakable voxels (VoxelWorld): the walls, pillars, cover and the roof
        var solid = new System.Collections.Generic.List<(Vector3, Vector3)>();
        void Stand(string n, Vector3 c, Vector3 size, Color col, VoxelWorld.Anchor anchor, bool shadows = true)
        {
            VoxelWorld.Box(root, n, c, size, col, anchor, shadows);
            if (anchor == VoxelWorld.Anchor.Bottom && size.x < 10f && size.z < 10f) solid.Add((c, size));
        }
        // the walls round the outside
        float wy = WallHeight / 2f, wc = Half + WallThick / 2f;
        Stand("Wall N", new Vector3(0f, wy, wc), new Vector3(outer * 2f, WallHeight, WallThick), WallCol, VoxelWorld.Anchor.Bottom);
        Stand("Wall S", new Vector3(0f, wy, -wc), new Vector3(outer * 2f, WallHeight, WallThick), WallCol, VoxelWorld.Anchor.Bottom);
        Stand("Wall E", new Vector3(wc, wy, 0f), new Vector3(WallThick, WallHeight, Half * 2f), WallCol, VoxelWorld.Anchor.Bottom);
        Stand("Wall W", new Vector3(-wc, wy, 0f), new Vector3(WallThick, WallHeight, Half * 2f), WallCol, VoxelWorld.Anchor.Bottom);
        // eight pillars: an inner ring of four, and one near the middle of each wall
        for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                Stand("Pillar", new Vector3(x * 8f, PillarHeight / 2f, z * 8f), new Vector3(1.2f, PillarHeight, 1.2f), PillarCol, VoxelWorld.Anchor.Bottom);
        Stand("Pillar", new Vector3(0f, PillarHeight / 2f, 15f), new Vector3(1.2f, PillarHeight, 1.2f), PillarCol, VoxelWorld.Anchor.Bottom);
        Stand("Pillar", new Vector3(0f, PillarHeight / 2f, -15f), new Vector3(1.2f, PillarHeight, 1.2f), PillarCol, VoxelWorld.Anchor.Bottom);
        Stand("Pillar", new Vector3(15f, PillarHeight / 2f, 0f), new Vector3(1.2f, PillarHeight, 1.2f), PillarCol, VoxelWorld.Anchor.Bottom);
        Stand("Pillar", new Vector3(-15f, PillarHeight / 2f, 0f), new Vector3(1.2f, PillarHeight, 1.2f), PillarCol, VoxelWorld.Anchor.Bottom);
        // low walls, waist high, to take cover behind
        Stand("Cover", new Vector3(0f, 0.6f, 10f), new Vector3(4f, 1.2f, 0.4f), CoverCol, VoxelWorld.Anchor.Bottom);
        Stand("Cover", new Vector3(0f, 0.6f, -10f), new Vector3(4f, 1.2f, 0.4f), CoverCol, VoxelWorld.Anchor.Bottom);
        Stand("Cover", new Vector3(10f, 0.6f, 0f), new Vector3(0.4f, 1.2f, 4f), CoverCol, VoxelWorld.Anchor.Bottom);
        Stand("Cover", new Vector3(-10f, 0.6f, 0f), new Vector3(0.4f, 1.2f, 4f), CoverCol, VoxelWorld.Anchor.Bottom);
        for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Stand("Cover", new Vector3(x * 14.5f, 0.6f, z * 13f), new Vector3(3f, 1.2f, 0.4f), CoverCol, VoxelWorld.Anchor.Bottom);
                Stand("Cover", new Vector3(x * 13f, 0.6f, z * 14.5f), new Vector3(0.4f, 1.2f, 3f), CoverCol, VoxelWorld.Anchor.Bottom);
            }
        // the roof, held up all round its edges; it casts no shadow, so the arena stays lit as before
        Stand("Roof", new Vector3(0f, WallHeight + 0.3f, 0f), new Vector3(outer * 2f, 0.6f, outer * 2f), RoofCol, VoxelWorld.Anchor.Edges, false);
        // the floor: voxels that big impacts dig craters into (not under pillars or cover)
        VoxelFloor.Build(root, FloorCol, solid);

        // what's left (the base under the floor and under the walls) is drawn as one mesh; each keeps its own collider
        var mesh = Merge();
        var look = new GameObject("Arena Mesh");
        look.transform.SetParent(root, false);
        look.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = look.AddComponent<MeshRenderer>();
        mr.sharedMaterial = VoxelTerrain.Material;   // (the ground's material: same look, shared)

        return root.gameObject;
    }

    static readonly System.Collections.Generic.List<(Vector3 pos, Vector3 size, Color col)> blocks = new System.Collections.Generic.List<(Vector3, Vector3, Color)>();

    static Mesh Merge()
    {
        var cube = HumanGore.CubeMesh();
        var cv = cube.vertices; var cn = cube.normals; var ct = cube.triangles;
        var V = new System.Collections.Generic.List<Vector3>(); var N = new System.Collections.Generic.List<Vector3>();
        var C = new System.Collections.Generic.List<Color>(); var T = new System.Collections.Generic.List<int>();
        foreach (var (pos, size, col) in blocks)
        {
            int start = V.Count;
            for (int i = 0; i < cv.Length; i++) { V.Add(pos + Vector3.Scale(cv[i], size)); N.Add(cn[i]); C.Add(col); }
            foreach (var t in ct) T.Add(start + t);
        }
        var m = new Mesh { name = "Arena" };
        m.SetVertices(V); m.SetNormals(N); m.SetColors(C); m.SetTriangles(T, 0);
        m.RecalculateBounds();
        return m;
    }

    static GameObject Block(Transform root, string n, Vector3 pos, Vector3 size, Color col)
    {
        var go = new GameObject(n);
        go.transform.SetParent(root, false);
        go.transform.localPosition = pos;
        go.AddComponent<BoxCollider>().size = size;
        blocks.Add((pos, size, col));
        return go;
    }
}
