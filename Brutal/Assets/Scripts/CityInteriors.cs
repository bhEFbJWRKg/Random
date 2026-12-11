// INTERIORS: the inside of every city building, made from its seed together with the rest of its cubes (on a worker
// thread, from CityBuildings.Shape.Building), so no two are alike, and laid out for what the building is for
// (CityMap.Role). All 20 cm cubes like the rest, breakable.
//  - The plan (Plan): every storey's shape seen from above (CityFacades), its walls two cubes thick, its floors two
//    cubes thick (the floor you stand on is the slab's top cube), and where the stairs and the lift go.
//  - Stairs: every building of two storeys or more has a switchback stairwell against its back wall (or wherever its
//    shape leaves room for one all the way up): a flight up to a landing halfway, a second flight back up beside it.
//    Steps one cube high (20 cm), two deep (40 cm). The slabs are open above the flights (a full storey of headroom),
//    and it goes on up to a stair hut on the roof (not on pitched roofs).
//  - Lift: towers, and anything of 8 storeys or more: a shaft beside the stairs, steel doors on every floor, its
//    machine room on the roof.
//  - Inside, by role and floor: offices (lobby; open plan or offices), apartments (lobby with mailboxes; a corridor
//    with flats off it, each a small home), hotels (lobby; a corridor of rooms, each with its bathroom), hospitals
//    (reception and waiting room; operating theatres; wards of beds), police (front desk, cells with bars; offices,
//    an interrogation room, the armoury), fire stations (the engines in the garage; the crew's beds and kitchen above),
//    schools (classrooms off a corridor, desks in rows facing the board), banks (counters behind glass, the vault),
//    shops, supermarkets (aisles, checkouts, fridges), restaurants (tables, the bar, the kitchen), houses (one home a
//    floor), warehouses (racks of crates) and factories (machines, conveyors).
//  - Plants have real leaves (the nature world's: see-through, no collision).
// Plan coordinates: u runs along the street front, w from the front (0) to the back (D - 1).
using System.Collections.Generic;
using UnityEngine;

public static class CityInteriors
{
    // the palette (CityBuildings.Shape.Building puts the colours in this order)
    public const byte Wall = 1, Trim = 2, Glass = 3, RoofV = 4, Helipad = 5, White = 6, Dark = 7, Machine = 8, Floor = 9, Plaster = 10,
        Wood = 11, FabricA = 12, FabricB = 13, Steel = 14, Accent = 15, Earth = 16, Stairs = 17, GoodsA = 18, GoodsB = 19, GoodsC = 20,
        SignBoard = 21, SignText = 22, Base = 23, Board = 24, Red = 25, Tile = 26, Sheet = 27, Leaf = 200;
    // (28 lawn, 29 a planting bed, 30 to 59 the building's 30 paints: CityLooks; 70 to 199 what it's built of:
    // CityConstruction; 200 to 204 leaves, 205 to 209 flowers: CityLooks)
    public const byte LeafFrom = Leaf;   // (VoxelWorld: values from here up are leaves)
    public const int CoreW = 13, LiftW = 10;
    const int Landing = 5, Entry = 4, DoorH = 11;

    public struct Rect { public int u0, w0, u1, w1; public Rect(int a, int b, int c, int d) { u0 = a; w0 = b; u1 = c; w1 = d; } public int Area => (u1 - u0 + 1) * (w1 - w0 + 1); public int SU => u1 - u0 + 1; public int SW => w1 - w0 + 1; }

    public class Plan
    {
        public int nx, ny, ny0, nz, U, D, front, roof, n;
        public int[] storeys;
        public CityMap.Building b;
        public CityMap.Form form;
        public System.Random rng;
        public byte[] cells;
        // per storey: inside its outline; how far in from the outside (1 the outer face); which way the nearest outside
        // is (0 -w, 1 +w, 2 -u, 3 +u); a corner (outside near on two sides); inside its walls (where the rooms are)
        public bool[][] mask, corner, inner;
        public byte[][] dist, norm, side;  // (side: how far along the face to its end, for solid ends)
        public int wallT = 2;              // how thick its walls are (cubes)
        public Rect[] bound;               // the box round each storey's inside
        public bool[] cur;                 // writes and reads are kept to this (a storey's inside) while it's filled
        public bool core, lift, roofAccess;
        public int c0, wb, wr, back, e0;   // stairwell from u c0 to c0 + 12, its entry wall at w wb, flights from wr, its back at back; lift from u e0
        public int hutH;
        public int doorU, doorW;           // the street door: its middle, and the first cube of the facade there
        public int bayStart, bayCount, bayW, bayGap;   // a fire station's garage doors (CityFacades.Entrance)

        public int Slab(int s) => s >= n ? roof : storeys[s];
        public int FloorY(int s) => Slab(s) + 1;          // the cube you stand on
        public int Top(int s) => Slab(s + 1);             // the next slab's lowest cube

        public void XZ(int u, int w, out int x, out int z)
        {
            switch (front)
            {
                case 0: x = u; z = w; break;
                case 2: x = nx - 1 - u; z = nz - 1 - w; break;
                case 1: x = nx - 1 - w; z = u; break;
                default: x = w; z = nz - 1 - u; break;
            }
        }
        public bool InGrid(int u, int y, int w) => u >= 0 && w >= 0 && u < U && w < D && y >= 0 && y < ny;
        public int Idx(int u, int y, int w) { XZ(u, w, out int x, out int z); return (z * ny + y) * nx + x; }
        bool Allowed(int u, int w) => cur == null || cur[w * U + u];
        public byte Get(int u, int y, int w) => !InGrid(u, y, w) || !Allowed(u, w) ? (byte)1 : cells[Idx(u, y, w)];
        public void Set(int u, int y, int w, byte v) { if (InGrid(u, y, w) && Allowed(u, w)) cells[Idx(u, y, w)] = v; }
        public byte GetRaw(int u, int y, int w) => InGrid(u, y, w) ? cells[Idx(u, y, w)] : (byte)0;
        public void SetRaw(int u, int y, int w, byte v) { if (InGrid(u, y, w)) cells[Idx(u, y, w)] = v; }
        public void Fill(int u0, int y0, int w0, int u1, int y1, int w1, byte v)
        {
            for (int y = y0; y <= y1; y++) for (int w = w0; w <= w1; w++) for (int u = u0; u <= u1; u++) Set(u, y, w, v);
        }
        public void FillRaw(int u0, int y0, int w0, int u1, int y1, int w1, byte v)
        {
            for (int y = y0; y <= y1; y++) for (int w = w0; w <= w1; w++) for (int u = u0; u <= u1; u++) SetRaw(u, y, w, v);
        }
        public bool Mask(int s, int u, int w) => u >= 0 && w >= 0 && u < U && w < D && mask[s][w * U + u];
        public bool Inner(int s, int u, int w) => u >= 0 && w >= 0 && u < U && w < D && inner[s][w * U + u];
    }

    // ------------------------------------------------------------------ the plan
    public static Plan MakePlan(CityMap.Building b, int nx, int ny0, int nz, int[] storeys, int roof)
    {
        var p = new Plan { b = b, nx = nx, ny0 = ny0, ny = ny0, nz = nz, front = b.front, roof = roof, storeys = storeys, n = storeys.Length, form = b.form, rng = new System.Random(b.seed * 31 + 7), wallT = Mathf.Clamp(b.wallCubes, 2, 4) };
        p.U = b.front == 0 || b.front == 2 ? nx : nz;
        p.D = b.front == 0 || b.front == 2 ? nz : nx;
        CityFacades.Outline(p);
        bool tall = b.district != CityMap.District.Industry && p.n >= 2;
        if (tall && !PlaceCore(p) && p.wallT > 2)
        {
            // thick walls leave no room for the stairs: ordinary ones
            p.wallT = 2;
            CityFacades.Outline(p);
        }
        if (tall && !p.core && p.form == CityMap.Form.Custom && b.look != null && !b.look.calm)
        {
            // its shape leaves no room for stairs all the way up: the same shape calmed down (no lean, no turn, no
            // spiral, a gentler profile)
            b.look.calm = true;
            CityFacades.Outline(p);
            PlaceCore(p);
        }
        if (tall && !p.core && !PlaceCore(p) && p.form != CityMap.Form.Box && p.form != CityMap.Form.Real)   // (a real building keeps its real outline)
        {
            // its shape leaves no room for stairs all the way up: a plain block instead
            p.form = CityMap.Form.Box;
            CityFacades.Outline(p);
            PlaceCore(p);
        }
        p.roofAccess = p.core && !b.pitched && b.crown != CityMap.Crown.Spire && b.crown != CityMap.Crown.Pinnacle;   // (a spire takes the roof)
        p.hutH = Mathf.Max(14, p.Top(p.n - 1) - p.FloorY(p.n - 1) + 1);
        int need = roof + 7;
        if (p.roofAccess) need = Mathf.Max(need, roof + 2 + p.hutH + 1);
        need = Mathf.Max(need, CityFacades.RoofNeeds(p));
        p.ny = Mathf.Max(ny0, need);
        // the street door: the middle of the front, where the outline starts there
        p.doorU = p.U / 2; p.doorW = -1;
        for (int k = 0; k < p.U / 2 && p.doorW < 0; k++)
            foreach (int u in new[] { p.U / 2 - k, p.U / 2 + k })
                if (p.doorW < 0 && u >= 0 && u < p.U)
                    for (int w = 0; w < p.D; w++) if (p.Mask(0, u, w) && !p.corner[0][w * p.U + u] && p.norm[0][w * p.U + u] == 0) { p.doorU = u; p.doorW = w; break; }
        if (p.doorW < 0) p.doorW = CityFacades.Margin;
        return p;
    }

    // the stairwell goes where there's room for it inside every storey, as far back as it can; the lift beside it
    static bool PlaceCore(Plan p)
    {
        p.core = p.lift = false;
        int n = p.n, U = p.U, D = p.D;
        var all = new bool[U * D];
        for (int i = 0; i < all.Length; i++) { bool a = true; for (int s = 0; s < n && a; s++) a = p.inner[s][i]; all[i] = a; }
        int bmax = 0;
        for (int s = 0; s < n; s++) { int h = p.FloorY(s + 1) - p.FloorY(s); bmax = Mathf.Max(bmax, h - h / 2); }
        int length = 1 + Entry + 2 * (bmax - 1) + Landing;
        bool wantLift = p.b.district == CityMap.District.Towers || n >= 8;
        bool fromLeft = p.rng.Next(2) == 0;
        for (int k = 0; k + CoreW <= U; k++)
        {
            int c0 = fromLeft ? k : U - CoreW - k;
            // its back: the furthest back row the whole width fits in
            int back = -1;
            for (int w = D - 1; w >= 0 && back < 0; w--)
            {
                bool ok = true;
                for (int u = c0; u < c0 + CoreW && ok; u++) ok = All(all, U, D, u, w);
                if (ok) back = w;
            }
            if (back < 0) continue;
            int wb = back - length + 1;
            bool fits = wb >= 0;
            for (int w = wb; w <= back && fits; w++) for (int u = c0; u < c0 + CoreW && fits; u++) fits = All(all, U, D, u, w);
            for (int w = wb - 6; w < wb && fits; w++) for (int u = c0 + 1; u < c0 + CoreW - 1 && fits; u++) fits = All(all, U, D, u, w);   // room to walk in
            if (!fits) continue;
            p.core = true; p.c0 = c0; p.back = back; p.wb = wb; p.wr = wb + 1 + Entry;
            if (wantLift)
                foreach (int e0 in new[] { c0 + CoreW, c0 - LiftW })
                {
                    bool lf = true;
                    for (int w = back - LiftW + 1; w <= back && lf; w++) for (int u = e0; u < e0 + LiftW && lf; u++) lf = All(all, U, D, u, w);
                    for (int w = back - LiftW - 5; w <= back - LiftW && lf; w++) for (int u = e0 + 1; u < e0 + LiftW - 1 && lf; u++) lf = All(all, U, D, u, w);
                    if (lf) { p.lift = true; p.e0 = e0; break; }
                }
            return true;
        }
        return false;
    }

    static bool All(bool[] all, int U, int D, int u, int w) => u >= 0 && w >= 0 && u < U && w < D && all[w * U + u];

    // the interior's colours (palette values 9 to 30), from the building's own seed
    public static Color[] Colours(CityMap.Building b)
    {
        var r = new System.Random(b.seed * 17 + 3);
        Color[] floors;
        switch (b.role)
        {
            case CityMap.Role.Office: case CityMap.Role.Bank: floors = new[] { new Color(0.82f, 0.8f, 0.76f), new Color(0.42f, 0.46f, 0.52f), new Color(0.55f, 0.55f, 0.58f) }; break;
            case CityMap.Role.Hospital: floors = new[] { new Color(0.86f, 0.9f, 0.88f), new Color(0.78f, 0.86f, 0.9f) }; break;
            case CityMap.Role.Police: floors = new[] { new Color(0.6f, 0.62f, 0.64f), new Color(0.5f, 0.52f, 0.56f) }; break;
            case CityMap.Role.Hotel: floors = new[] { new Color(0.55f, 0.22f, 0.24f), new Color(0.2f, 0.42f, 0.45f), new Color(0.72f, 0.64f, 0.5f) }; break;
            case CityMap.Role.School: floors = new[] { new Color(0.72f, 0.6f, 0.42f), new Color(0.6f, 0.68f, 0.62f) }; break;
            case CityMap.Role.Supermarket: case CityMap.Role.Shop: floors = new[] { new Color(0.9f, 0.9f, 0.88f), new Color(0.78f, 0.74f, 0.66f) }; break;
            case CityMap.Role.Restaurant: floors = new[] { new Color(0.55f, 0.36f, 0.24f), new Color(0.62f, 0.3f, 0.25f) }; break;
            case CityMap.Role.Apartments: case CityMap.Role.House: floors = new[] { new Color(0.66f, 0.5f, 0.34f), new Color(0.5f, 0.36f, 0.24f), new Color(0.78f, 0.66f, 0.5f) }; break;
            default: floors = new[] { new Color(0.52f, 0.52f, 0.5f) }; break;
        }
        Color floor = Pick(r, floors);
        Color plaster = Pick(r, new[] { new Color(0.93f, 0.92f, 0.88f), new Color(0.9f, 0.88f, 0.82f), new Color(0.86f, 0.9f, 0.92f), new Color(0.94f, 0.88f, 0.84f), new Color(0.88f, 0.92f, 0.86f) });
        if (b.role == CityMap.Role.Hospital) plaster = new Color(0.9f, 0.95f, 0.94f);
        Color wood = Pick(r, new[] { new Color(0.55f, 0.38f, 0.24f), new Color(0.7f, 0.54f, 0.36f), new Color(0.4f, 0.27f, 0.18f), new Color(0.8f, 0.68f, 0.5f) });
        Color[] fabrics = { new Color(0.75f, 0.2f, 0.22f), new Color(0.2f, 0.42f, 0.7f), new Color(0.28f, 0.55f, 0.36f), new Color(0.88f, 0.66f, 0.2f), new Color(0.45f, 0.3f, 0.6f), new Color(0.3f, 0.32f, 0.36f), new Color(0.9f, 0.5f, 0.35f), new Color(0.25f, 0.6f, 0.65f) };
        Color[] goods = { new Color(0.92f, 0.3f, 0.25f), new Color(0.98f, 0.8f, 0.2f), new Color(0.25f, 0.55f, 0.9f), new Color(0.35f, 0.75f, 0.35f), new Color(0.95f, 0.55f, 0.15f), new Color(0.85f, 0.4f, 0.75f), new Color(0.95f, 0.95f, 0.92f) };
        Color tile = Pick(r, new[] { new Color(0.62f, 0.3f, 0.22f), new Color(0.35f, 0.36f, 0.4f), new Color(0.5f, 0.28f, 0.22f), new Color(0.3f, 0.42f, 0.38f) });
        Color stone = b.facade == CityMap.Facade.Brick ? new Color(0.62f, 0.6f, 0.56f) : new Color(b.wall.r * 0.7f, b.wall.g * 0.7f, b.wall.b * 0.7f);
        Color sheet = b.role == CityMap.Role.Hospital ? new Color(0.7f, 0.85f, 0.88f) : new Color(0.95f, 0.95f, 0.93f);
        var c = new Color[209];
        c[8] = floor; c[9] = plaster; c[10] = wood; c[11] = Pick(r, fabrics); c[12] = Pick(r, fabrics);
        c[13] = new Color(0.62f, 0.64f, 0.66f); c[14] = b.accent; c[15] = new Color(0.42f, 0.29f, 0.2f); c[16] = new Color(0.74f, 0.73f, 0.7f);
        c[17] = Pick(r, goods); c[18] = Pick(r, goods); c[19] = Pick(r, goods);
        c[20] = b.role == CityMap.Role.Hospital ? new Color(0.95f, 0.95f, 0.95f) : b.role == CityMap.Role.Police ? new Color(0.12f, 0.24f, 0.55f) : new Color(0.12f, 0.12f, 0.14f);   // the sign's board
        c[21] = b.role == CityMap.Role.Hospital ? b.accent : new Color(0.97f, 0.97f, 0.95f);                                                                              // its letters
        c[22] = stone; c[23] = new Color(0.16f, 0.3f, 0.22f); c[24] = new Color(0.78f, 0.1f, 0.08f); c[25] = tile; c[26] = sheet;
        c[27] = c[28] = new Color(0.5f, 0.5f, 0.5f);
        c[29] = Pick(r, new[] { new Color(0.24f, 0.52f, 0.2f), new Color(0.3f, 0.58f, 0.24f), new Color(0.2f, 0.46f, 0.22f) });
        CityLooks.Colours(b, c);   // lawn, bed, its paints, its leaves and flowers
        return c;   // (the first 8 are the building's own, filled in by CityBuildings)
    }
    static Color Pick(System.Random r, Color[] from) => from[r.Next(from.Length)];

    // ------------------------------------------------------------------ every storey
    enum Kind { Lobby, Offices, Flats, HotelRooms, Wards, Theatres, HospitalFront, PoliceFront, PoliceOffices, Garage, Crew, Classrooms, BankHall, Shop, Supermarket, Restaurant, Home, Warehouse, Factory }

    static Kind KindOf(CityMap.Role r, int s)
    {
        switch (r)
        {
            case CityMap.Role.Office: return s == 0 ? Kind.Lobby : Kind.Offices;
            case CityMap.Role.Apartments: return s == 0 ? Kind.Lobby : Kind.Flats;
            case CityMap.Role.Hotel: return s == 0 ? Kind.Lobby : Kind.HotelRooms;
            case CityMap.Role.Hospital: return s == 0 ? Kind.HospitalFront : s == 1 ? Kind.Theatres : Kind.Wards;
            case CityMap.Role.Police: return s == 0 ? Kind.PoliceFront : Kind.PoliceOffices;
            case CityMap.Role.FireStation: return s == 0 ? Kind.Garage : Kind.Crew;
            case CityMap.Role.School: return Kind.Classrooms;
            case CityMap.Role.Bank: return s == 0 ? Kind.BankHall : Kind.Offices;
            case CityMap.Role.Shop: return s == 0 ? Kind.Shop : Kind.Home;
            case CityMap.Role.Supermarket: return s == 0 ? Kind.Supermarket : Kind.Home;
            case CityMap.Role.Restaurant: return s == 0 ? Kind.Restaurant : Kind.Home;
            case CityMap.Role.House: return Kind.Home;
            case CityMap.Role.Factory: return Kind.Factory;
            default: return Kind.Warehouse;
        }
    }

    public static void Fill(byte[] cells, Plan p)
    {
        p.cells = cells;
        for (int s = 0; s < p.n; s++)
        {
            int y0 = p.FloorY(s), y1 = p.Top(s);
            if (y1 - y0 < 6) continue;
            p.cur = p.inner[s];
            var ib = p.bound[s];
            if (ib.u1 < ib.u0) { p.cur = null; continue; }
            // the floor inside (its own colour)
            p.Fill(ib.u0, y0, ib.w0, ib.u1, y0, ib.w1, Floor);
            var keep = new bool[p.U * p.D];   // no furniture here (doorways, in front of doors, the stairs)
            Kind kind = KindOf(p.b.role, s);
            Layout(p, s, kind, ib, y0, y1, keep);
            p.cur = null;
        }
    }

    // the street door, the stairs and the lift, then the rooms
    static void Layout(Plan p, int s, Kind kind, Rect ib, int y0, int y1, bool[] keep)
    {
        var rng = p.rng;
        var rooms = new List<Rect>();
        var front = new List<Rect>();    // corridor layouts: the rooms off the corridor
        bool corridor = p.core && (kind == Kind.Flats || kind == Kind.HotelRooms || kind == Kind.Wards || kind == Kind.Theatres || kind == Kind.Classrooms
            || kind == Kind.PoliceFront || kind == Kind.BankHall) && p.wb - 10 - ib.w0 >= 14;
        if (corridor)
        {
            // a corridor across the building in front of the stairs; rooms off it in front, and behind it either side of the stairs
            int cw0 = p.wb - 8, cw1 = p.wb - 1;
            int unit = kind == Kind.Flats ? 34 + rng.Next(12) : kind == Kind.HotelRooms ? 18 + rng.Next(6) : kind == Kind.Wards ? 26 + rng.Next(8)
                : kind == Kind.Theatres ? 30 : kind == Kind.Classrooms ? 40 + rng.Next(8) : kind == Kind.PoliceFront ? 14 : 30;
            bool openFront = kind == Kind.PoliceFront || kind == Kind.BankHall;   // the public hall at the front, the cells / the vault behind
            var frontZone = new Rect(ib.u0, ib.w0, ib.u1, cw0 - 2);
            p.Fill(ib.u0, y0 + 1, cw0 - 1, ib.u1, y1 - 1, cw0 - 1, Plaster);                // the corridor's front wall
            p.Fill(ib.u0, y0 + 1, cw1 + 1, ib.u1, y1 - 1, cw1 + 1, Plaster);                // and its back wall (the stairs' own wall is in it)
            if (openFront) { rooms.Add(frontZone); Opening(p, keep, false, cw0 - 1, ib.u0 + 4, ib.u1 - 4, y0, 12); }
            else Units(p, frontZone, unit, true, cw0 - 1, y0, y1, keep, front);
            var backZone = new Rect(ib.u0, cw1 + 2, ib.u1, ib.w1);
            Units(p, backZone, kind == Kind.PoliceFront ? 12 : unit, false, cw1 + 1, y0, y1, keep, front);
            for (int w = cw0; w <= cw1; w++) for (int u = ib.u0; u <= ib.u1; u++) Keep(p, keep, u, w);
        }
        else
        {
            bool open = kind == Kind.Lobby || kind == Kind.Shop || kind == Kind.Supermarket || kind == Kind.Restaurant || kind == Kind.Warehouse || kind == Kind.Factory
                || kind == Kind.Garage || kind == Kind.HospitalFront || kind == Kind.PoliceFront || kind == Kind.BankHall || (kind == Kind.Offices && rng.Next(2) == 0);
            if (open) rooms.Add(ib);
            else
            {
                int min = kind == Kind.Home ? 16 : 14, max = kind == Kind.Offices ? 40 : kind == Kind.Crew ? 36 : 38;
                Split(p, ib, y0, y1, min, max, rooms, keep, 0);
            }
            if (kind == Kind.Restaurant) Kitchen(p, ib, y0, y1, keep, rooms);
        }
        // the street door: a way in, kept clear
        if (s == 0 && kind != Kind.Garage) Clear(p, keep, p.doorU - 6, p.doorW, p.doorU + 5, p.doorW + 12, y0, y1);
        if (p.core) Core(p, s, y0, y1, keep);
        if (p.lift) Lift(p, s, y0, y1, keep);
        // what's in the rooms
        if (corridor)
        {
            foreach (var r in rooms) Furnish(p, r, y0, y1, keep, kind, 0);
            int i = 0;
            foreach (var u in front) FurnishUnit(p, u, y0, y1, keep, kind, i++);
        }
        else if (kind == Kind.Home || kind == Kind.Crew) FurnishHome(p, rooms, y0, y1, keep, kind == Kind.Crew);
        else foreach (var r in rooms) Furnish(p, r, y0, y1, keep, kind, 0);
    }

    // rooms in a row off the corridor: walls between them, each with its door onto the corridor
    static void Units(Plan p, Rect zone, int unit, bool frontSide, int corridorWall, int y0, int y1, bool[] keep, List<Rect> into)
    {
        if (zone.SW < 10 || zone.SU < 10) return;
        int u = zone.u0;
        while (u <= zone.u1)
        {
            int u1 = Mathf.Min(zone.u1, u + unit - 1);
            if (zone.u1 - u1 < unit / 2) u1 = zone.u1;
            var r = new Rect(u, zone.w0, u1, zone.w1);
            // skip the stairs and the lift (behind the corridor)
            bool blocked = !frontSide && p.core && Overlaps(r, p.c0, p.c0 + CoreW - 1) || !frontSide && p.lift && Overlaps(r, p.e0, p.e0 + LiftW - 1);
            if (blocked)
            {
                // the part beside them only
                int lo = p.c0, hi = p.c0 + CoreW - 1;
                if (p.lift) { lo = Mathf.Min(lo, p.e0); hi = Mathf.Max(hi, p.e0 + LiftW - 1); }
                if (lo - 1 - r.u0 >= 12) Add(p, new Rect(r.u0, r.w0, lo - 2, r.w1), frontSide, corridorWall, y0, y1, keep, into);
                if (r.u1 - (hi + 1) >= 12) Add(p, new Rect(hi + 2, r.w0, r.u1, r.w1), frontSide, corridorWall, y0, y1, keep, into);
            }
            else Add(p, r, frontSide, corridorWall, y0, y1, keep, into);
            u = u1 + 2;
        }
    }
    static bool Overlaps(Rect r, int a, int b) => r.u0 <= b + 1 && r.u1 >= a - 1;
    static void Add(Plan p, Rect r, bool frontSide, int corridorWall, int y0, int y1, bool[] keep, List<Rect> into)
    {
        if (r.SU < 10 || r.SW < 10) return;
        if (r.u1 + 1 <= p.U - 1) p.Fill(r.u1 + 1, y0 + 1, r.w0, r.u1 + 1, y1 - 1, r.w1, Plaster);   // the wall to the next one
        // its door onto the corridor, near one end
        int d0 = p.rng.Next(2) == 0 ? r.u0 + 2 : r.u1 - 6;
        for (int u = d0; u < d0 + 5; u++) for (int y = y0 + 1; y <= y0 + DoorH; y++) p.Set(u, y, corridorWall, 0);
        for (int u = d0 - 1; u < d0 + 6; u++) for (int o = -4; o <= 4; o++) Keep(p, keep, u, corridorWall + o);
        into.Add(r);
    }

    // a wide opening in a wall across (for open fronts onto the corridor)
    static void Opening(Plan p, bool[] keep, bool wallAtU, int at, int a0, int a1, int y0, int h)
    {
        for (int i = a0; i <= a1; i++) for (int y = y0 + 1; y <= y0 + h; y++) { if (wallAtU) p.Set(at, y, i, 0); else p.Set(i, y, at, 0); }
    }

    // split a floor into rooms: a wall across the longer side, with a doorway in it, again and again
    static void Split(Plan p, Rect r, int y0, int y1, int min, int max, List<Rect> rooms, bool[] keep, int depth)
    {
        int su = r.SU, sw = r.SW;
        bool canU = su >= 2 * min + 1, canW = sw >= 2 * min + 1;
        if ((su <= max && sw <= max) || (!canU && !canW) || depth > 8) { rooms.Add(r); return; }
        bool acrossU = canU && (!canW || su >= sw);
        var rng = p.rng;
        if (acrossU)
        {
            int cut = r.u0 + min + rng.Next(su - 2 * min);
            p.Fill(cut, y0 + 1, r.w0, cut, y1 - 1, r.w1, Plaster);
            Door(p, keep, true, cut, r.w0, r.w1, y0, rng);
            Split(p, new Rect(r.u0, r.w0, cut - 1, r.w1), y0, y1, min, max, rooms, keep, depth + 1);
            Split(p, new Rect(cut + 1, r.w0, r.u1, r.w1), y0, y1, min, max, rooms, keep, depth + 1);
        }
        else
        {
            int cut = r.w0 + min + rng.Next(sw - 2 * min);
            p.Fill(r.u0, y0 + 1, cut, r.u1, y1 - 1, cut, Plaster);
            Door(p, keep, false, cut, r.u0, r.u1, y0, rng);
            Split(p, new Rect(r.u0, r.w0, r.u1, cut - 1), y0, y1, min, max, rooms, keep, depth + 1);
            Split(p, new Rect(r.u0, cut + 1, r.u1, r.w1), y0, y1, min, max, rooms, keep, depth + 1);
        }
    }

    // a doorway (1 m wide, 2.2 m high) somewhere along a wall, nothing put in front of it either side; long walls get two
    static void Door(Plan p, bool[] keep, bool wallAtU, int at, int a0, int a1, int y0, System.Random rng)
    {
        int len = a1 - a0 + 1, count = len > 34 ? 2 : 1;
        for (int k = 0; k < count; k++)
        {
            int lo = a0 + 1 + k * len / count, hi = a0 + (k + 1) * len / count - 6;
            if (hi < lo) hi = lo;
            int st = lo + rng.Next(hi - lo + 1);
            for (int i = st; i < st + 5 && i <= a1; i++)
                for (int y = y0 + 1; y <= y0 + DoorH; y++)
                    if (wallAtU) p.Set(at, y, i, 0); else p.Set(i, y, at, 0);
            for (int i = st - 1; i < st + 6; i++)
                for (int o = -4; o <= 4; o++)
                    if (wallAtU) Keep(p, keep, at + o, i); else Keep(p, keep, i, at + o);
        }
    }

    static void Keep(Plan p, bool[] keep, int u, int w) { if (u >= 0 && w >= 0 && u < p.U && w < p.D) keep[w * p.U + u] = true; }

    // an area that must stay a way through: any wall across it is cut open (door height), and nothing's put there
    static void Clear(Plan p, bool[] keep, int u0, int w0, int u1, int w1, int y0, int y1)
    {
        for (int w = Mathf.Max(0, w0); w <= Mathf.Min(p.D - 1, w1); w++)
            for (int u = Mathf.Max(0, u0); u <= Mathf.Min(p.U - 1, u1); u++)
            {
                Keep(p, keep, u, w);
                for (int y = y0 + 1; y <= Mathf.Min(y1 - 1, y0 + DoorH); y++) if (p.Get(u, y, w) == Plaster) p.Set(u, y, w, 0);
            }
    }

    // a restaurant's kitchen: a wall across the back third, a doorway, steel counters and the stove inside
    static void Kitchen(Plan p, Rect ib, int y0, int y1, bool[] keep, List<Rect> rooms)
    {
        if (ib.SW < 40) return;
        int cut = ib.w1 - ib.SW / 3;
        if (p.core) cut = Mathf.Min(cut, p.wb - 8);
        if (cut - ib.w0 < 20) return;
        p.Fill(ib.u0, y0 + 1, cut, ib.u1, y1 - 1, cut, Plaster);
        Door(p, keep, false, cut, ib.u0, ib.u1, y0, p.rng);
        rooms.Clear();
        rooms.Add(new Rect(ib.u0, ib.w0, ib.u1, cut - 1));
        var k = new Rect(ib.u0, cut + 1, ib.u1, ib.w1);
        int ceiling = y1 - y0 - 2;
        for (int i = 0; i < 4; i++) Against(p, keep, k, y0, ceiling, Counter(8 + p.rng.Next(6), Steel));
        Against(p, keep, k, y0, ceiling, Stove());
        Against(p, keep, k, y0, ceiling, Stove());
        Against(p, keep, k, y0, ceiling, Fridge());
    }

    // ------------------------------------------------------------------ the stairwell (one storey of it)
    static void Core(Plan p, int s, int y0, int y1, bool[] keep)
    {
        int c0 = p.c0, c1 = c0 + CoreW - 1, wb = p.wb, wr = p.wr, back = p.back;
        int h = p.FloorY(s + 1) - y0, a = h / 2, b = h - a;
        bool flights = s < p.n - 1 || p.roofAccess;
        // empty inside, walls round it, a wide doorway into it
        p.Fill(c0 + 1, y0 + 1, wb + 1, c1 - 1, y1 - 1, back - 1, 0);
        p.Fill(c0, y0 + 1, wb, c0, y1 - 1, back, Plaster);
        p.Fill(c1, y0 + 1, wb, c1, y1 - 1, back, Plaster);
        p.Fill(c0, y0 + 1, wb, c1, y1 - 1, wb, Plaster);
        p.Fill(c0, y0 + 1, back, c1, y1 - 1, back, Plaster);
        p.Fill(c0 + 2, y0 + 1, wb, c1 - 2, y0 + DoorH, wb, 0);
        // the slab under this storey is open over the flights (the headroom of the flights below), both its cubes; the
        // flights below that reach up into it stay
        if (s > 0)
            for (int y = p.Slab(s); y <= y0; y++)
                for (int w = wr; w <= back - 1; w++) for (int u = c0 + 1; u <= c1 - 1; u++) if (p.Get(u, y, w) != Stairs) p.Set(u, y, w, 0);
        if (!flights) { Reserve(p, keep, c0, wb, c1, back); Clear(p, keep, c0 + 1, wb - 6, c1 - 1, wb - 1, y0, y1); return; }
        int uA0 = c0 + 1, uA1 = c0 + 5, uD = c0 + 6, uB0 = c0 + 7, uB1 = c0 + 11, inside = back - 1;
        // the first flight: up toward the back, one cube a step, each step two deep (and two thick, so it holds)
        for (int i = 1; i < a; i++) { int w = wr + 2 * (i - 1); p.Fill(uA0, y0 + i - 1, w, uA1, y0 + i, w + 1, Stairs); }
        // the landing halfway up, the whole width at the back
        int wlA = wr + 2 * (a - 1), wlB = wr + 2 * (b - 1);
        p.Fill(uA0, y0 + a - 1, wlA, uA1, y0 + a, inside, Stairs);
        p.Fill(uD, y0 + a - 1, wlB, uB1, y0 + a, inside, Stairs);
        // the second flight: back toward the doorway beside the first, up to the next floor
        for (int j = 1; j < b; j++) { int w = wr + 2 * (b - 1 - j); p.Fill(uB0, y0 + a + j - 1, w, uB1, y0 + a + j, w + 1, Stairs); }
        // the wall between the two flights (open at the landing and the entry)
        p.Fill(uD, y0 + 1, wr, uD, y1 - 1, wlB - 1, Plaster);
        Reserve(p, keep, c0, wb, c1, back);
        Clear(p, keep, c0 + 1, wb - 6, c1 - 1, wb - 1, y0, y1);
    }
    static void Reserve(Plan p, bool[] keep, int u0, int w0, int u1, int w1) { for (int w = w0; w <= w1; w++) for (int u = u0; u <= u1; u++) Keep(p, keep, u, w); }

    // the lift shaft (one storey of it): steel doors on its front, an empty shaft behind, open down through the slabs
    static void Lift(Plan p, int s, int y0, int y1, bool[] keep)
    {
        int e0 = p.e0, e1 = e0 + LiftW - 1, f = p.back - LiftW + 1, back = p.back;
        p.Fill(e0 + 1, y0 + 1, f + 1, e1 - 1, y1 - 1, back - 1, 0);
        p.Fill(e0, y0 + 1, f, e0, y1 - 1, back, Plaster);
        p.Fill(e1, y0 + 1, f, e1, y1 - 1, back, Plaster);
        p.Fill(e0, y0 + 1, f, e1, y1 - 1, f, Plaster);
        p.Fill(e0, y0 + 1, back, e1, y1 - 1, back, Plaster);
        p.Fill(e0 + 2, y0 + 1, f, e1 - 2, y0 + DoorH, f, Steel);
        p.Fill(e0 + 4, y0 + 1, f, e0 + 5, y0 + DoorH, f, Dark);   // the gap between its two doors
        if (s > 0) p.Fill(e0 + 1, p.Slab(s), f + 1, e1 - 1, y0, back - 1, 0);
        Reserve(p, keep, e0, f, e1, back);
        Clear(p, keep, e0 + 1, f - 5, e1 - 1, f - 1, y0, y1);
    }

    // ------------------------------------------------------------------ on the roof: the stair hut and the lift's machine room
    public static void Roof(byte[] cells, Plan p)
    {
        p.cells = cells; p.cur = null;
        int ry = p.roof, top = ry + 1;   // the roof's slab is ry and ry + 1
        if (p.core && p.roofAccess)
        {
            int c0 = p.c0, c1 = c0 + CoreW - 1, wb = p.wb, back = p.back, roofTop = top + p.hutH;
            for (int y = ry; y <= top; y++)
                for (int w = p.wr; w <= back - 1; w++) for (int u = c0 + 1; u <= c1 - 1; u++) if (p.GetRaw(u, y, w) != Stairs) p.SetRaw(u, y, w, 0);
            p.FillRaw(c0, top + 1, wb, c1, roofTop - 1, back, Wall);                // the hut, in the building's own wall colour
            p.FillRaw(c0 + 1, top + 1, wb + 1, c1 - 1, roofTop - 1, back - 1, 0);
            p.FillRaw(c0, roofTop, wb, c1, roofTop, back, RoofV);
            p.FillRaw(c0 + 3, top + 1, wb, c1 - 3, top + DoorH, wb, 0);             // its door out onto the roof
            for (int w = wb - 5; w < wb; w++)                                        // nothing in the way of it (inside the parapet)
                for (int u = c0 + 2; u <= c1 - 2; u++)
                    if (p.Inner(p.n - 1, u, w)) for (int y = top + 1; y <= top + 8; y++) p.SetRaw(u, y, w, 0);
        }
        if (p.lift)
        {
            int e0 = p.e0, f = p.back - LiftW + 1;
            p.FillRaw(e0, top + 1, f, e0 + LiftW - 1, top + 8, p.back, Machine);
        }
    }

    // the stairs, the lift and the hut on the roof (CityFacades keeps the helipad and machinery off them)
    public static bool OnCore(Plan p, int u, int w)
    {
        if (p.core && u >= p.c0 - 1 && u <= p.c0 + CoreW && w >= p.wb - 6 && w <= p.back + 1) return true;
        if (p.lift && u >= p.e0 - 1 && u <= p.e0 + LiftW && w >= p.back - LiftW - 5 && w <= p.back + 1) return true;
        return false;
    }

    // ------------------------------------------------------------------ furniture
    // a piece is a few boxes in its own frame: x along the wall it stands against, z out from that wall, y up
    struct Box { public int x0, y0, z0, x1, y1, z1; public byte v; public Box(int x0, int y0, int z0, int x1, int y1, int z1, byte v) { this.x0 = x0; this.y0 = y0; this.z0 = z0; this.x1 = x1; this.y1 = y1; this.z1 = z1; this.v = v; } }

    // a home's rooms: the biggest the living room, then the kitchen, two bedrooms, the smallest the bathroom, others a
    // study or a dining room (the fire crew's: their kitchen and a dormitory of beds)
    static void FurnishHome(Plan p, List<Rect> rooms, int y0, int y1, bool[] keep, bool crew)
    {
        if (rooms.Count == 0) return;
        rooms.Sort((a, c) => c.Area.CompareTo(a.Area));
        for (int i = 0; i < rooms.Count; i++)
        {
            var r = rooms[i];
            int ceiling = y1 - y0 - 2;
            if (crew)
            {
                if (i == 0) { for (int k = 0; k < Mathf.Clamp(r.Area / 180, 2, 8); k++) Against(p, keep, r, y0, ceiling, Bed(6)); Against(p, keep, r, y0, ceiling, Locker(8)); }
                else if (i == 1) { Against(p, keep, r, y0, ceiling, KitchenUnit(10)); Against(p, keep, r, y0, ceiling, Fridge()); Middle(p, keep, r, y0, ceiling, Table(10, 5, 4)); }
                else if (i == rooms.Count - 1) Bathroom(p, keep, r, y0, ceiling);
                else { Against(p, keep, r, y0, ceiling, Sofa(10)); Against(p, keep, r, y0, ceiling, Shelf(8, 9)); }
                continue;
            }
            int role = rooms.Count >= 3 && i == rooms.Count - 1 ? -1 : i;
            HomeRoom(p, keep, r, y0, ceiling, role);
        }
    }

    static void HomeRoom(Plan p, bool[] keep, Rect r, int y0, int ceiling, int role)
    {
        var rng = p.rng; int area = r.Area;
        if (role == 0)
        {
            Against(p, keep, r, y0, ceiling, Sofa(9 + rng.Next(4)));
            Middle(p, keep, r, y0, ceiling, Table(6, 4, 0));
            Against(p, keep, r, y0, ceiling, Shelf(7 + rng.Next(5), 10));
            Against(p, keep, r, y0, ceiling, Television());
            Against(p, keep, r, y0, ceiling, Plant());
        }
        else if (role == 1)
        {
            Against(p, keep, r, y0, ceiling, KitchenUnit(8 + rng.Next(6)));
            Against(p, keep, r, y0, ceiling, KitchenUnit(6 + rng.Next(4)));
            Against(p, keep, r, y0, ceiling, Fridge());
            Middle(p, keep, r, y0, ceiling, Table(7, 5, 3));
        }
        else if (role < 0) Bathroom(p, keep, r, y0, ceiling);
        else if (role >= 4)
        {
            if (role % 2 == 0) { Against(p, keep, r, y0, ceiling, Desk(6)); Against(p, keep, r, y0, ceiling, Shelf(8 + rng.Next(5), 10)); Against(p, keep, r, y0, ceiling, Plant()); }
            else { Middle(p, keep, r, y0, ceiling, Table(9, 5, 3)); Against(p, keep, r, y0, ceiling, Shelf(6 + rng.Next(4), 8)); Against(p, keep, r, y0, ceiling, Plant()); }
        }
        else
        {
            Against(p, keep, r, y0, ceiling, Bed(area > 400 ? 9 : 6));
            Against(p, keep, r, y0, ceiling, Wardrobe());
            Against(p, keep, r, y0, ceiling, Nightstand());
            if (area > 500) Against(p, keep, r, y0, ceiling, Desk(5));
        }
    }

    static void Bathroom(Plan p, bool[] keep, Rect r, int y0, int ceiling)
    {
        Against(p, keep, r, y0, ceiling, Bathtub());
        Against(p, keep, r, y0, ceiling, Toilet());
        Against(p, keep, r, y0, ceiling, Sink());
    }

    // a room off a corridor
    static void FurnishUnit(Plan p, Rect r, int y0, int y1, bool[] keep, Kind kind, int index)
    {
        var rng = p.rng; int ceiling = y1 - y0 - 2;
        switch (kind)
        {
            case Kind.Flats:
            {
                // a flat: split into its rooms, a small home
                var rooms = new List<Rect>();
                Split(p, r, y0, y1, 12, Mathf.Max(20, r.SU * 2 / 3), rooms, keep, 0);
                FurnishHome(p, rooms, y0, y1, keep, false);
                break;
            }
            case Kind.HotelRooms:
            {
                // a hotel room with its bathroom at the corridor end
                if (r.SW > 30)
                {
                    bool atFront = r.w0 > p.wb;   // (rooms behind the corridor have it at their front)
                    int cut = atFront ? r.w0 + 12 : r.w1 - 12;
                    p.Fill(r.u0, y0 + 1, cut, r.u1, y1 - 1, cut, Plaster);
                    Door(p, keep, false, cut, r.u0, r.u1, y0, rng);
                    var bath = atFront ? new Rect(r.u0, r.w0, r.u1, cut - 1) : new Rect(r.u0, cut + 1, r.u1, r.w1);
                    var bed = atFront ? new Rect(r.u0, cut + 1, r.u1, r.w1) : new Rect(r.u0, r.w0, r.u1, cut - 1);
                    Bathroom(p, keep, bath, y0, ceiling);
                    r = bed;
                }
                Against(p, keep, r, y0, ceiling, Bed(rng.Next(3) == 0 ? 10 : 8));
                Against(p, keep, r, y0, ceiling, Nightstand());
                Against(p, keep, r, y0, ceiling, Nightstand());
                Against(p, keep, r, y0, ceiling, Wardrobe());
                Against(p, keep, r, y0, ceiling, Television());
                if (r.Area > 500) Against(p, keep, r, y0, ceiling, Sofa(7));
                break;
            }
            case Kind.Wards:
            {
                // a ward: beds along the walls, each with its drip stand and a screen
                int beds = Mathf.Clamp(r.Area / 200, 1, 4);
                for (int i = 0; i < beds; i++) Against(p, keep, r, y0, ceiling, HospitalBed());
                Against(p, keep, r, y0, ceiling, Cabinet());
                Against(p, keep, r, y0, ceiling, Sink());
                Against(p, keep, r, y0, ceiling, Plant());
                break;
            }
            case Kind.Theatres:
                if (index % 3 == 2) goto case Kind.Wards;
                // an operating theatre: the table in the middle under its lamp, machines and cabinets round the walls
                Middle(p, keep, r, y0, ceiling, OperatingTable(ceiling));
                Against(p, keep, r, y0, ceiling, Monitor());
                Against(p, keep, r, y0, ceiling, Cabinet());
                Against(p, keep, r, y0, ceiling, Cabinet());
                Against(p, keep, r, y0, ceiling, Sink());
                break;
            case Kind.Classrooms:
            {
                // the board on one wall, the teacher's desk in front of it, the pupils' desks in rows facing it
                int side = Against(p, keep, r, y0, ceiling, Chalkboard(Mathf.Min(18, (side0(r) - 6))));
                if (side < 0) side = 0;
                for (int row = 0; row < 6; row++)
                    for (int col = 0; col < 6; col++)
                    {
                        int along = 4 + col * 7, from = 10 + row * 7;
                        Desks(p, keep, r, y0, ceiling, side, along, from, PupilDesk());
                    }
                Against(p, keep, r, y0, ceiling, Shelf(8, 9));
                Against(p, keep, r, y0, ceiling, Plant());
                break;
            }
            case Kind.PoliceFront:
            {
                // a cell: bars across its front onto the corridor, a bench inside
                bool atFront = r.w0 > p.wb;
                int barW = atFront ? r.w0 - 1 : r.w1 + 1;
                for (int u = r.u0; u <= r.u1; u++)
                    for (int y = y0 + 1; y < y1; y++) p.Set(u, y, barW, (u - r.u0) % 2 == 0 ? Steel : (byte)0);
                for (int u = r.u0 + 3; u <= r.u0 + 7 && u <= r.u1; u++) for (int y = y0 + 1; y < y1; y++) p.Set(u, y, barW, Steel);   // the door (shut)
                Against(p, keep, r, y0, ceiling, Bench(8));
                Against(p, keep, r, y0, ceiling, Toilet());
                break;
            }
            case Kind.BankHall:
            {
                // the vault: steel inside, a round steel door, gold and cash on shelves
                if (index == 0)
                {
                    for (int u = r.u0; u <= r.u1; u++) for (int w = r.w0; w <= r.w1; w++)
                        if (u == r.u0 || u == r.u1 || w == r.w0 || w == r.w1) for (int y = y0 + 1; y < y1; y++) if (p.Get(u, y, w) == 0) p.Set(u, y, w, Steel);
                    for (int i = 0; i < 6; i++) Against(p, keep, r, y0, ceiling, Vault());
                }
                else { Against(p, keep, r, y0, ceiling, Desk(6)); Against(p, keep, r, y0, ceiling, Cabinet()); Against(p, keep, r, y0, ceiling, Plant()); }
                break;
            }
            default:
                Furnish(p, r, y0, y1, keep, kind, index);
                break;
        }
    }
    static int side0(Rect r) => Mathf.Min(r.SU, r.SW);

    // desks in a grid facing the wall on `side` (their chairs away from it)
    static void Desks(Plan p, bool[] keep, Rect r, int y0, int ceiling, int side, int along, int from, List<Box> piece)
    {
        int u, w;
        switch (side)
        {
            case 0: u = r.u0 + along; w = r.w0 + from; break;
            case 1: u = r.u1 - along; w = r.w1 - from; break;
            case 2: u = r.u0 + from; w = r.w1 - along; break;
            default: u = r.u1 - from; w = r.w0 + along; break;
        }
        Put(p, keep, r, y0, ceiling, piece, u, w, side);
    }

    static void Furnish(Plan p, Rect r, int y0, int y1, bool[] keep, Kind kind, int index)
    {
        var rng = p.rng;
        int area = r.Area, ceiling = y1 - y0 - 2;
        int su = r.SU, sw = r.SW;
        if (su < 6 || sw < 6) return;
        switch (kind)
        {
            case Kind.Offices: case Kind.PoliceOffices:
                if (kind == Kind.PoliceOffices && area < 500 && index == 0 && rng.Next(3) == 0)
                {
                    // an interrogation room: a table, two chairs, nothing else
                    Middle(p, keep, r, y0, ceiling, Table(6, 4, 1));
                    break;
                }
                if (area > 1600)
                {
                    // open plan: desks in rows, a chair at each, plants and cabinets round the walls
                    for (int w = r.w0 + 4; w + 7 < r.w1 - 2; w += 10)
                        for (int u = r.u0 + 4; u + 7 < r.u1 - 2; u += 10)
                            Put(p, keep, r, y0, ceiling, Desk(6 + rng.Next(2)), u, w, 0);
                    for (int i = 0; i < 4; i++) Against(p, keep, r, y0, ceiling, Plant());
                    for (int i = 0; i < 3; i++) Against(p, keep, r, y0, ceiling, Cabinet());
                }
                else
                {
                    int desks = Mathf.Clamp(area / 260, 1, 4);
                    for (int i = 0; i < desks; i++) Against(p, keep, r, y0, ceiling, Desk(6 + rng.Next(3)));
                    Against(p, keep, r, y0, ceiling, kind == Kind.PoliceOffices && rng.Next(2) == 0 ? GunRack() : Shelf(8 + rng.Next(5), 9));
                    if (rng.Next(2) == 0) Against(p, keep, r, y0, ceiling, Cabinet());
                    Against(p, keep, r, y0, ceiling, Plant());
                }
                break;
            case Kind.Lobby:
            {
                // a reception desk facing the way in, plants, benches and a sofa round the walls (mailboxes in flats)
                int cw = Mathf.Min(16, su / 3);
                Put(p, keep, r, y0, ceiling, Counter(cw, Wood), p.doorU - cw / 2, p.doorW + 14, 0);
                for (int i = 0; i < 6; i++) Against(p, keep, r, y0, ceiling, Plant());
                for (int i = 0; i < 3; i++) Against(p, keep, r, y0, ceiling, Bench(8 + rng.Next(5)));
                Against(p, keep, r, y0, ceiling, Sofa(10));
                if (p.b.role == CityMap.Role.Apartments) { Against(p, keep, r, y0, ceiling, Mailboxes()); Against(p, keep, r, y0, ceiling, Mailboxes()); }
                break;
            }
            case Kind.HospitalFront:
            {
                // reception, rows of waiting seats, and a few beds for the emergencies along the back
                Put(p, keep, r, y0, ceiling, Counter(14, White), p.doorU - 7, p.doorW + 14, 0);
                for (int row = 0; row < 3; row++)
                    for (int k = 0; k < 3; k++)
                        Put(p, keep, r, y0, ceiling, Seats(8), r.u0 + 6 + k * 12, p.doorW + 22 + row * 5, 0);
                for (int i = 0; i < 5; i++) Against(p, keep, r, y0, ceiling, HospitalBed());
                for (int i = 0; i < 4; i++) Against(p, keep, r, y0, ceiling, Plant());
                break;
            }
            case Kind.PoliceFront: case Kind.BankHall:
            {
                // the front desk (the bank's counters behind glass), benches to wait on
                int cw = Mathf.Min(su - 10, kind == Kind.BankHall ? 30 : 16);
                Put(p, keep, r, y0, ceiling, kind == Kind.BankHall ? GlassCounter(cw) : Counter(cw, Dark), p.doorU - cw / 2, Mathf.Min(p.doorW + 16, r.w1 - 6), 0);
                for (int i = 0; i < 3; i++) Against(p, keep, r, y0, ceiling, Bench(8));
                for (int i = 0; i < 3; i++) Against(p, keep, r, y0, ceiling, Plant());
                break;
            }
            case Kind.Shop:
            {
                Put(p, keep, r, y0, ceiling, Counter(8 + rng.Next(5), Dark), r.u0 + 2, r.w0 + 4, 0);
                int len = Mathf.Max(6, su - 12);
                for (int w = r.w0 + 14; w + 2 < r.w1 - 4; w += 8) Put(p, keep, r, y0, ceiling, Shelf(len, 8), r.u0 + 6, w, 0);
                for (int i = 0; i < 4; i++) Against(p, keep, r, y0, ceiling, Shelf(6 + rng.Next(6), 10));
                break;
            }
            case Kind.Supermarket:
            {
                // checkouts by the door, long aisles of shelves running back, fridges along the walls
                for (int k = 0; k < 4; k++) Put(p, keep, r, y0, ceiling, Checkout(), r.u0 + 4 + k * 8, r.w0 + 8, 0);
                for (int u = r.u0 + 6; u + 2 < r.u1 - 4; u += 8)
                    Put(p, keep, r, y0, ceiling, Shelf(Mathf.Max(8, Mathf.Min(40, sw - 26)), 9), u, r.w0 + 18, 2);
                for (int i = 0; i < 8; i++) Against(p, keep, r, y0, ceiling, GlassFridge());
                break;
            }
            case Kind.Restaurant:
            {
                // tables with chairs, a bar along a wall, plants
                for (int w = r.w0 + 5; w + 9 < r.w1 - 2; w += 11)
                    for (int u = r.u0 + 5; u + 9 < r.u1 - 2; u += 12)
                        Put(p, keep, r, y0, ceiling, Table(5, 4, 2), u, w, 0);
                Against(p, keep, r, y0, ceiling, Counter(12, Wood));
                for (int i = 0; i < 4; i++) Against(p, keep, r, y0, ceiling, Plant());
                break;
            }
            case Kind.Garage:
            {
                // the fire engines, nose to the doors; lockers and hoses round the walls
                // (one behind each door)
                for (int k = 0; k < p.bayCount; k++) Put(p, keep, r, y0, ceiling, FireEngine(), p.bayStart + k * (p.bayW + p.bayGap) + (p.bayW - 12) / 2, r.w0 + 1, 0);
                for (int i = 0; i < 4; i++) Against(p, keep, r, y0, ceiling, Locker(6));
                break;
            }
            case Kind.Warehouse:
            {
                int len = Mathf.Max(8, Mathf.Min(24, su - 12));
                for (int w = r.w0 + 9; w + 4 < r.w1 - 6; w += 12)
                    for (int u = r.u0 + 6; u + len < r.u1 - 4; u += len + 8)
                        Put(p, keep, r, y0, ceiling, Rack(len, Mathf.Min(16, ceiling - 1)), u, w, 0);
                for (int i = 0; i < 10; i++) Middle(p, keep, r, y0, ceiling, Crates());
                break;
            }
            case Kind.Factory:
            {
                // machines in rows, conveyors between them, racks along the walls
                for (int w = r.w0 + 8; w + 12 < r.w1 - 6; w += 20)
                {
                    for (int u = r.u0 + 6; u + 12 < r.u1 - 6; u += 22) Put(p, keep, r, y0, ceiling, MachinePiece(Mathf.Min(10, ceiling - 2)), u, w, 0);
                    Put(p, keep, r, y0, ceiling, Conveyor(Mathf.Max(8, su - 16)), r.u0 + 8, w + 14, 0);
                }
                for (int i = 0; i < 4; i++) Against(p, keep, r, y0, ceiling, Rack(14, Mathf.Min(14, ceiling - 1)));
                break;
            }
            default:
                for (int i = 0; i < 3; i++) Against(p, keep, r, y0, ceiling, Plant());
                break;
        }
    }

    // put a piece against a wall of the room (tries a few spots); the side it went on, or -1
    static int Against(Plan p, bool[] keep, Rect r, int y0, int ceiling, List<Box> piece)
    {
        Size(piece, out int px, out int py, out int pz);
        if (py > ceiling) return -1;
        var rng = p.rng;
        for (int t = 0; t < 16; t++)
        {
            int side = rng.Next(4);
            bool alongU = side < 2;
            int len = alongU ? r.SU : r.SW;
            if (len < px + 2) continue;
            int at = (alongU ? r.u0 : r.w0) + 1 + rng.Next(len - px - 1);
            int u, w;
            switch (side)
            {
                case 0: u = at; w = r.w0; break;              // against the front-side wall, facing +w
                case 1: u = at + px - 1; w = r.w1; break;     // against the back-side wall, facing -w
                case 2: u = r.u0; w = at + px - 1; break;     // against the low-u wall, facing +u
                default: u = r.u1; w = at; break;             // against the high-u wall, facing -u
            }
            // (only against a real wall: the cube behind it is solid)
            Map(u, w, side, 0, -1, out int bu, out int bw);
            if (p.Get(bu, y0 + 2, bw) == 0) continue;
            if (Put(p, keep, r, y0, ceiling, piece, u, w, side)) return side;
        }
        return -1;
    }

    // put a piece out in the room, away from the walls
    static void Middle(Plan p, bool[] keep, Rect r, int y0, int ceiling, List<Box> piece)
    {
        Size(piece, out int px, out int py, out int pz);
        if (r.SU < px + 8 || r.SW < pz + 8 || py > ceiling) return;
        for (int t = 0; t < 10; t++)
        {
            int u = r.u0 + 4 + p.rng.Next(r.SU - px - 7), w = r.w0 + 4 + p.rng.Next(r.SW - pz - 7);
            if (Put(p, keep, r, y0, ceiling, piece, u, w, 0)) return;
        }
    }

    // place a piece with its frame's corner at (u, w), facing one of four ways; only if every cube of it is free
    static bool Put(Plan p, bool[] keep, Rect r, int y0, int ceiling, List<Box> piece, int u, int w, int side)
    {
        Size(piece, out int px, out int py, out int pz);
        if (py > ceiling) return false;
        for (int z = 0; z < pz; z++)
            for (int x = 0; x < px; x++)
            {
                Map(u, w, side, x, z, out int pu, out int pw);
                if (pu < r.u0 || pw < r.w0 || pu > r.u1 || pw > r.w1) return false;
                if (keep[pw * p.U + pu]) return false;
                for (int y = 1; y <= py; y++) if (p.Get(pu, y0 + y, pw) != 0) return false;
            }
        foreach (var bx in piece)
            for (int z = bx.z0; z <= bx.z1; z++)
                for (int x = bx.x0; x <= bx.x1; x++)
                {
                    Map(u, w, side, x, z, out int pu, out int pw);
                    for (int y = bx.y0; y <= bx.y1; y++) p.Set(pu, y0 + 1 + y, pw, bx.v);
                }
        // a little room round it so the next piece doesn't jam against it
        for (int z = -1; z <= pz; z++) for (int x = -1; x <= px; x++) { Map(u, w, side, x, z, out int pu, out int pw); Keep(p, keep, pu, pw); }
        return true;
    }

    // where a piece's frame (x, z) lands in the plan, its corner at (u, w), facing one of four ways
    static void Map(int u, int w, int side, int x, int z, out int pu, out int pw)
    {
        switch (side)
        {
            case 0: pu = u + x; pw = w + z; break;
            case 1: pu = u - x; pw = w - z; break;
            case 2: pu = u + z; pw = w - x; break;
            default: pu = u - z; pw = w + x; break;
        }
    }

    static void Size(List<Box> piece, out int x, out int y, out int z)
    {
        x = y = z = 0;
        foreach (var b in piece) { x = Mathf.Max(x, b.x1 + 1); y = Mathf.Max(y, b.y1 + 1); z = Mathf.Max(z, b.z1 + 1); }
    }

    // ---- the pieces (frame: x along the wall, z out from it, y up from the floor)
    static List<Box> L(params Box[] b) => new List<Box>(b);
    static List<Box> Desk(int wdt) => L(new Box(0, 3, 0, wdt - 1, 3, 2, Wood),
        new Box(0, 0, 0, 0, 2, 0, Dark), new Box(wdt - 1, 0, 0, wdt - 1, 2, 0, Dark), new Box(0, 0, 2, 0, 2, 2, Dark), new Box(wdt - 1, 0, 2, wdt - 1, 2, 2, Dark),
        new Box(wdt / 2 - 1, 0, 4, wdt / 2, 1, 5, Dark), new Box(wdt / 2 - 1, 2, 5, wdt / 2, 4, 5, Dark), new Box(1, 4, 0, 2, 5, 0, Dark));
    static List<Box> PupilDesk() => L(new Box(0, 3, 0, 3, 3, 1, Wood), new Box(0, 0, 0, 0, 2, 0, Steel), new Box(3, 0, 0, 3, 2, 0, Steel), new Box(1, 0, 3, 2, 1, 4, Wood), new Box(1, 2, 4, 2, 3, 4, Wood));
    static List<Box> Table(int wdt, int dep, int chairs)
    {
        var l = L(new Box(1, 3, 1, wdt, 3, dep, Wood), new Box(1, 0, 1, 1, 2, 1, Wood), new Box(wdt, 0, 1, wdt, 2, 1, Wood), new Box(1, 0, dep, 1, 2, dep, Wood), new Box(wdt, 0, dep, wdt, 2, dep, Wood));
        for (int i = 0; i < chairs; i++)
        {
            int x = 2 + i * Mathf.Max(2, (wdt - 2) / Mathf.Max(1, chairs));
            if (x + 1 > wdt) break;
            l.Add(new Box(x, 0, 0, x + 1, 1, 0, Dark)); l.Add(new Box(x, 0, dep + 1, x + 1, 1, dep + 1, Dark));
        }
        return l;
    }
    static List<Box> Bed(int wdt) => L(new Box(0, 0, 0, wdt - 1, 1, 10, Wood), new Box(0, 2, 0, wdt - 1, 2, 10, Sheet), new Box(0, 2, 4, wdt - 1, 3, 10, FabricA),
        new Box(1, 3, 1, wdt - 2, 3, 2, White), new Box(0, 0, 0, wdt - 1, 5, 0, Wood));
    static List<Box> HospitalBed() => L(new Box(0, 0, 0, 0, 2, 0, Steel), new Box(5, 0, 0, 5, 2, 0, Steel), new Box(0, 0, 10, 0, 2, 10, Steel), new Box(5, 0, 10, 5, 2, 10, Steel),
        new Box(0, 2, 0, 5, 2, 10, Steel), new Box(0, 3, 0, 5, 3, 10, Sheet), new Box(1, 4, 1, 4, 4, 2, White), new Box(0, 3, 0, 5, 5, 0, Steel),
        new Box(7, 0, 1, 7, 9, 1, Steel), new Box(7, 9, 1, 8, 10, 1, Glass), new Box(6, 0, 4, 6, 8, 9, FabricB));
    static List<Box> OperatingTable(int ceiling)
    {
        int lamp = Mathf.Max(8, ceiling - 1);
        return L(new Box(2, 0, 2, 3, 2, 3, Steel), new Box(0, 3, 0, 5, 3, 9, Steel), new Box(0, 4, 0, 5, 4, 9, Sheet),
            new Box(2, lamp, 3, 3, lamp, 6, White), new Box(1, lamp - 1, 2, 4, lamp - 1, 7, Steel));
    }
    static List<Box> Monitor() => L(new Box(0, 0, 0, 2, 3, 2, Steel), new Box(0, 4, 0, 2, 6, 1, Dark), new Box(1, 5, 1, 1, 5, 1, GoodsC));
    static List<Box> Nightstand() => L(new Box(0, 0, 0, 2, 2, 2, Wood), new Box(1, 3, 1, 1, 3, 1, GoodsA));
    static List<Box> Wardrobe() => L(new Box(0, 0, 0, 5, 9, 2, Wood), new Box(2, 1, 2, 3, 8, 2, Dark));
    static List<Box> Television() => L(new Box(0, 0, 0, 7, 2, 2, Wood), new Box(1, 3, 0, 6, 6, 0, Dark));
    static List<Box> Sofa(int wdt) => L(new Box(0, 0, 0, wdt - 1, 1, 3, FabricB), new Box(0, 2, 0, wdt - 1, 4, 0, FabricB),
        new Box(0, 2, 1, 0, 3, 3, FabricB), new Box(wdt - 1, 2, 1, wdt - 1, 3, 3, FabricB));
    static List<Box> Seats(int wdt) => L(new Box(0, 0, 0, wdt - 1, 1, 1, Steel), new Box(0, 2, 0, wdt - 1, 2, 1, FabricA), new Box(0, 3, 0, wdt - 1, 4, 0, FabricA));
    // a plant: a pot, a stem and a bush of real leaves (the nature world's)
    static List<Box> Plant() => L(new Box(0, 0, 0, 2, 1, 2, Earth), new Box(1, 2, 1, 1, 3, 1, Wood), new Box(0, 4, 0, 2, 6, 2, Leaf), new Box(1, 7, 1, 1, 7, 1, Leaf));
    static List<Box> Cabinet() => L(new Box(0, 0, 0, 2, 6, 1, Steel), new Box(1, 2, 1, 1, 2, 1, Dark), new Box(1, 5, 1, 1, 5, 1, Dark));
    static List<Box> Locker(int wdt) { var l = L(new Box(0, 0, 0, wdt - 1, 9, 2, Steel)); for (int x = 1; x < wdt; x += 2) l.Add(new Box(x, 1, 2, x, 8, 2, Dark)); return l; }
    static List<Box> GunRack() => L(new Box(0, 0, 0, 7, 9, 1, Dark), new Box(1, 2, 1, 1, 8, 1, Steel), new Box(3, 2, 1, 3, 8, 1, Steel), new Box(5, 2, 1, 5, 8, 1, Steel));
    static List<Box> Bench(int wdt) => L(new Box(0, 0, 0, wdt - 1, 1, 1, Dark));
    static List<Box> Mailboxes() { var l = L(new Box(0, 2, 0, 9, 8, 0, Steel)); for (int x = 1; x < 9; x += 2) for (int y = 3; y < 8; y += 2) l.Add(new Box(x, y, 0, x, y, 0, Dark)); return l; }
    static List<Box> Fridge() => L(new Box(0, 0, 0, 2, 9, 2, White), new Box(2, 3, 2, 2, 6, 2, Steel));
    static List<Box> GlassFridge() => L(new Box(0, 0, 0, 5, 9, 1, White), new Box(0, 1, 2, 5, 8, 2, Glass), new Box(1, 2, 1, 4, 2, 1, GoodsA), new Box(1, 5, 1, 4, 5, 1, GoodsB));
    static List<Box> Stove() => L(new Box(0, 0, 0, 3, 3, 2, Dark), new Box(0, 4, 0, 3, 4, 2, Steel), new Box(0, 7, 0, 3, 9, 1, Steel));
    static List<Box> Counter(int wdt, byte body) => L(new Box(0, 0, 0, wdt - 1, 3, 2, body), new Box(0, 4, 0, wdt - 1, 4, 2, White), new Box(1, 5, 1, 2, 5, 1, GoodsB));
    static List<Box> GlassCounter(int wdt) => L(new Box(0, 0, 0, wdt - 1, 3, 2, Wood), new Box(0, 4, 0, wdt - 1, 4, 2, White), new Box(0, 5, 1, wdt - 1, 9, 1, Glass));
    static List<Box> Checkout() => L(new Box(0, 0, 0, 2, 3, 5, Dark), new Box(0, 4, 0, 2, 4, 5, Steel), new Box(1, 5, 4, 1, 7, 4, Steel));
    static List<Box> KitchenUnit(int wdt) => L(new Box(0, 0, 0, wdt - 1, 3, 2, White), new Box(0, 4, 0, wdt - 1, 4, 2, Wood), new Box(0, 7, 0, wdt - 1, 9, 1, Wood), new Box(1, 4, 1, 2, 4, 1, Steel));
    static List<Box> Toilet() => L(new Box(0, 0, 1, 1, 1, 3, White), new Box(0, 0, 0, 1, 3, 0, White));
    static List<Box> Sink() => L(new Box(0, 0, 0, 1, 2, 1, White), new Box(0, 3, 0, 2, 3, 1, White), new Box(1, 3, 1, 1, 3, 1, Steel));
    static List<Box> Bathtub() => L(new Box(0, 0, 0, 4, 0, 9, White), new Box(0, 1, 0, 0, 2, 9, White), new Box(4, 1, 0, 4, 2, 9, White),
        new Box(1, 1, 0, 3, 2, 0, White), new Box(1, 1, 9, 3, 2, 9, White), new Box(2, 3, 0, 2, 3, 0, Steel));
    static List<Box> Chalkboard(int wdt) => L(new Box(0, 4, 0, Mathf.Max(6, wdt) - 1, 9, 0, Board), new Box(0, 3, 0, Mathf.Max(6, wdt) - 1, 3, 0, Wood));
    static List<Box> Vault() => L(new Box(0, 0, 0, 5, 7, 1, Steel), new Box(1, 1, 1, 2, 1, 1, Accent), new Box(3, 1, 1, 4, 2, 1, Accent), new Box(1, 4, 1, 4, 4, 1, GoodsC));
    static List<Box> MachinePiece(int h) => L(new Box(0, 0, 0, 11, h - 1, 7, Machine), new Box(0, h - 3, 0, 11, h - 3, 7, Accent), new Box(2, 2, 7, 4, 4, 7, Dark), new Box(8, h, 2, 9, h, 3, Steel));
    static List<Box> Conveyor(int len) => L(new Box(0, 0, 0, len - 1, 2, 2, Steel), new Box(0, 3, 0, len - 1, 3, 2, Dark), new Box(3, 4, 0, 5, 5, 2, Wood), new Box(len / 2, 4, 0, len / 2 + 2, 5, 2, Wood));
    static List<Box> FireEngine()
    {
        // 2.4 m wide, 7 m long, 3 m high: the cab in front with its windscreen, the body, the ladder on top, the wheels
        return L(new Box(0, 1, 0, 11, 13, 34, Red), new Box(0, 0, 3, 11, 2, 5, Dark), new Box(0, 0, 14, 11, 2, 16, Dark), new Box(0, 0, 28, 11, 2, 30, Dark),
            new Box(1, 8, 0, 10, 12, 0, Glass), new Box(0, 8, 2, 0, 12, 7, Glass), new Box(11, 8, 2, 11, 12, 7, Glass),
            new Box(0, 5, 0, 11, 5, 34, White), new Box(3, 14, 10, 8, 14, 33, Steel), new Box(4, 13, 0, 7, 13, 1, Accent));
    }
    static List<Box> Shelf(int wdt, int hgt)
    {
        var l = L(new Box(0, 0, 0, 0, hgt - 1, 1, Wood), new Box(wdt - 1, 0, 0, wdt - 1, hgt - 1, 1, Wood));
        for (int y = 0; y < hgt; y += 3)
        {
            l.Add(new Box(1, y, 0, wdt - 2, y, 1, Wood));
            if (y + 1 < hgt)
                for (int x = 1; x < wdt - 1; x++)
                {
                    int k = (x * 7 + y * 3) % 5;
                    if (k == 4) continue;   // a gap now and then
                    l.Add(new Box(x, y + 1, 0, x, Mathf.Min(hgt - 1, y + 1 + (k == 0 ? 1 : 0)), 1, k == 0 ? GoodsA : k == 1 ? GoodsB : GoodsC));
                }
        }
        return l;
    }
    static List<Box> Rack(int wdt, int hgt)
    {
        var l = new List<Box>();
        for (int x = 0; x < wdt; x += 6) l.Add(new Box(x, 0, 0, x, hgt - 1, 3, Steel));
        l.Add(new Box(wdt - 1, 0, 0, wdt - 1, hgt - 1, 3, Steel));
        for (int y = 0; y < hgt; y += 5)
        {
            l.Add(new Box(0, y, 0, wdt - 1, y, 3, Steel));
            for (int x = 1; x + 2 < wdt; x += 4)
                if ((x + y) % 3 != 0 && y + 3 < hgt) l.Add(new Box(x, y + 1, 0, x + 2, y + 3, 3, (x + y) % 2 == 0 ? Wood : GoodsA));
        }
        return l;
    }
    static List<Box> Crates() => L(new Box(0, 0, 0, 3, 3, 3, Wood), new Box(4, 0, 0, 7, 3, 3, Wood), new Box(0, 4, 0, 3, 7, 3, Wood));
}
