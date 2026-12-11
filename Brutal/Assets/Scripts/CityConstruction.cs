using UnityEngine;

// CityConstruction: how each building in the city is really put together, the way they are built in Miami.
//
// Every cube has two layers: its finish (what you see: stucco, paint, drywall, tile, brick) and its core (what's under
// it: hollow block, grouted block with rebar, a concrete column or beam, studs and insulation, plywood). The finish is
// drawn on untouched faces; the core on faces that damage opened, and the core is what the cube physically is (its
// weight, strength, what a bullet does in it, its dust). Spec() works out both from the building alone (so a building
// read back from the disk gets the same). Build() runs after the building is made and puts in its structure:
//
//   CBS (concrete block and stucco: most houses, low shops, small apartment blocks): 8 in block walls, cells grouted
//     with #5 rebar at every corner, both sides of every opening and every 48 in (6 cubes); a poured tie beam round the
//     top of every storey's walls (2 cubes, 16 in) and over every opening (the lintel); stucco outside, furring with
//     foil or foam and drywall inside; a slab on grade; upper floors on wood floor trusses with plywood (houses) or a
//     concrete slab; a hip roof of trusses every 24 in (3 cubes) with plywood, underlayment and tile or shingles, an
//     overhang with aluminium fascia and vented soffit, blown insulation on the ceiling.
//   Wood frame (old houses): studs and batts, plywood sheathing, painted siding, a gabled roof of shingles.
//   Concrete frame (towers, hospitals, schools, police, mid-rise): columns at the corners and every 6 m, beams round
//     every floor, flat slabs, a concrete core round the stairs and lift, block infill, columns inside on an 8 m grid.
//   Steel frame (some glass offices): steel columns and beams, concrete on steel deck, curtain wall.
//   Masonry commercial (shops, restaurants, banks): block walls, steel bar joists and deck, a membrane roof on foam.
//   Tilt-up (warehouses, factories): concrete wall panels, steel columns inside, joists and deck, a membrane roof.
//
// Inside: stud partitions (wood in houses, steel studs elsewhere, sound batts between flats), gypsum or tile ceilings
// with sprinkler heads and air diffusers, the core walls in concrete or grouted block.
//
// Palette values (CityInteriors' 1 to 59 stay what they are): 70 to 104 the grouted cell / column of each of 35 wall
// values, 105 to 139 the beam / lintel of each, 140 up the fixed parts below.
public static class CityConstruction
{
    public enum Kind { Cbs, WoodFrame, ConcreteFrame, SteelFrame, Masonry, TiltUp }
    public enum Cover { BarrelTile, FlatTile, Shingle, Membrane }

    public const byte S0 = 70, B0 = 105;   // + the source's number (Sources)
    public const byte Ceiling = 140, TopCeiling = 141, AtticInsul = 142, RoofTop = 143, FloorUp = 144,
        Truss = 146, Fascia = 147, Soffit = 148, Partition = 149, CoreWall = 150, Column = 151, Sprinkler = 152, Diffuser = 153,
        RoofCover = 155;
    const byte Wall = CityInteriors.Wall, Trim = CityInteriors.Trim, Glass = CityInteriors.Glass, RoofV = CityInteriors.RoofV,
        Floor = CityInteriors.Floor, Plaster = CityInteriors.Plaster, Accent = CityInteriors.Accent, Base = CityInteriors.Base;

    // the wall values that get a structural twin: wall, trim, accent, base, plaster, the 30 paints
    static readonly byte[] Sources = MakeSources();
    static readonly sbyte[] SrcOf = MakeSrcOf();
    static byte[] MakeSources()
    {
        var s = new byte[35];
        s[0] = Wall; s[1] = Trim; s[2] = Accent; s[3] = Base; s[4] = Plaster;
        for (int k = 0; k < 30; k++) s[5 + k] = (byte)(CityLooks.Paint0 + k);
        return s;
    }
    static sbyte[] MakeSrcOf()
    {
        var a = new sbyte[256];
        for (int i = 0; i < 256; i++) a[i] = -1;
        for (int k = 0; k < Sources.Length; k++) a[Sources[k]] = (sbyte)k;
        return a;
    }
    static bool IsStructure(byte v) => v >= S0 && v < B0 + 35;

    // ------------------------------------------------------------------ what it is
    public static Kind KindOf(CityMap.Building b)
    {
        switch (b.role)
        {
            case CityMap.Role.House: return b.facade != CityMap.Facade.Brick && b.pitched && H01(b.seed, 1) < 0.2f ? Kind.WoodFrame : Kind.Cbs;
            case CityMap.Role.Warehouse: case CityMap.Role.Factory: return Kind.TiltUp;
            case CityMap.Role.Shop: case CityMap.Role.Restaurant: case CityMap.Role.Supermarket: case CityMap.Role.Bank:
                return b.floors <= 2 ? Kind.Masonry : Kind.ConcreteFrame;
            case CityMap.Role.Office: return b.facade == CityMap.Facade.Curtain && H01(b.seed, 2) < 0.5f ? Kind.SteelFrame : Kind.ConcreteFrame;
            case CityMap.Role.Apartments: case CityMap.Role.Hotel: return b.floors <= 3 ? Kind.Cbs : Kind.ConcreteFrame;
            default: return Kind.ConcreteFrame;
        }
    }
    public static Cover CoverOf(CityMap.Building b)
    {
        if (!b.pitched) return Cover.Membrane;
        if (KindOf(b) == Kind.WoodFrame) return Cover.Shingle;
        float h = H01(b.seed, 3);
        return h < 0.45f ? Cover.BarrelTile : h < 0.8f ? Cover.FlatTile : Cover.Shingle;
    }
    public static bool Gabled(CityMap.Building b) => KindOf(b) == Kind.WoodFrame;
    static bool Residential(CityMap.Building b) => b.role == CityMap.Role.House || b.role == CityMap.Role.Apartments || b.role == CityMap.Role.Hotel;
    static bool Frame(Kind k) => k == Kind.ConcreteFrame || k == Kind.SteelFrame;

    static float H01(int a, int b) { unchecked { uint h = (uint)(a * 73856093 ^ b * 19349663) * 2654435761u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return (h & 0xFFFFFF) / 16777216f; } }

    // ------------------------------------------------------------------ its colours (after CityBuildings sets the first 8)
    static readonly Color Lumber = new Color(0.82f, 0.68f, 0.47f), White = new Color(0.94f, 0.94f, 0.92f);
    static readonly Color[] Barrel = { new Color(0.72f, 0.38f, 0.25f), new Color(0.78f, 0.47f, 0.3f), new Color(0.66f, 0.34f, 0.24f), new Color(0.8f, 0.55f, 0.38f) };
    static readonly Color[] Flat = { new Color(0.55f, 0.55f, 0.53f), new Color(0.86f, 0.85f, 0.8f), new Color(0.45f, 0.35f, 0.3f), new Color(0.62f, 0.5f, 0.42f) };
    static readonly Color[] Shingles = { new Color(0.3f, 0.3f, 0.31f), new Color(0.42f, 0.38f, 0.34f), new Color(0.24f, 0.26f, 0.3f), new Color(0.5f, 0.48f, 0.45f) };
    public static void Colours(CityMap.Building b, Color[] pal)
    {
        var k = KindOf(b);
        for (int i = 0; i < Sources.Length; i++) { var c = pal[Sources[i] - 1]; pal[S0 + i - 1] = c; pal[B0 + i - 1] = c; }
        Color plaster = pal[Plaster - 1];
        int pick = (int)(H01(b.seed, 4) * 3.99f);
        var cover = CoverOf(b);
        pal[RoofCover - 1] = cover == Cover.BarrelTile ? Barrel[pick] : cover == Cover.FlatTile ? Flat[pick] : cover == Cover.Shingle ? Shingles[pick] : pal[RoofV - 1];
        pal[Ceiling - 1] = White;
        pal[TopCeiling - 1] = k == Kind.TiltUp ? new Color(0.72f, 0.73f, 0.74f) : White;   // (a warehouse: the deck and joists, bare)
        pal[AtticInsul - 1] = new Color(0.93f, 0.88f, 0.74f);                                // blown fibreglass
        pal[RoofTop - 1] = k == Kind.Masonry || k == Kind.TiltUp || Frame(k) ? new Color(0.9f, 0.9f, 0.88f) : pal[RoofV - 1];   // white TPO
        pal[FloorUp - 1] = pal[Floor - 1];
        pal[Truss - 1] = Lumber;
        pal[Fascia - 1] = White; pal[Soffit - 1] = new Color(0.9f, 0.9f, 0.88f);
        pal[Partition - 1] = plaster; pal[CoreWall - 1] = plaster; pal[Column - 1] = plaster;
        pal[Sprinkler - 1] = new Color(0.78f, 0.62f, 0.3f);
        pal[Diffuser - 1] = new Color(0.86f, 0.87f, 0.88f);
    }

    // ------------------------------------------------------------------ finish and core of every value
    public class Layers { public Matter.M[] finish, core; public Color[] coreCol; }
    static readonly Color Cmu = new Color(0.6f, 0.6f, 0.58f), Grout = new Color(0.52f, 0.52f, 0.5f), Rc = new Color(0.6f, 0.59f, 0.56f),
        FoamC = new Color(0.88f, 0.82f, 0.56f), BattC = new Color(0.93f, 0.72f, 0.66f), Wood = new Color(0.8f, 0.66f, 0.45f),
        Ply = new Color(0.76f, 0.62f, 0.42f), SteelC = new Color(0.45f, 0.27f, 0.22f), Sheet = new Color(0.7f, 0.72f, 0.74f),
        Wool = new Color(0.75f, 0.7f, 0.55f), Gyp = new Color(0.88f, 0.87f, 0.84f);

    public static Layers Spec(CityMap.Building b)
    {
        var k = KindOf(b); var cover = CoverOf(b);
        bool brick = b.facade == CityMap.Facade.Brick, curtain = b.facade == CityMap.Facade.Curtain;
        var L = new Layers { finish = (Matter.M[])(brick ? Matter.BrickBuilding : Matter.ConcreteBuilding).Clone(), coreCol = new Color[256] };
        L.core = (Matter.M[])L.finish.Clone();
        void Set(int v, Matter.M fin, Matter.M core, Color cc) { L.finish[v] = fin; L.core[v] = core; L.coreCol[v] = cc; }

        // the walls: outside skin over the wall's body
        Matter.M skin = brick ? Matter.M.Brick : k == Kind.WoodFrame ? Matter.M.Wood : k == Kind.TiltUp ? Matter.M.Concrete : Matter.M.Stucco;
        Matter.M body; Color bodyC;
        switch (k)
        {
            case Kind.WoodFrame: body = Matter.M.Framing; bodyC = Wood; break;
            case Kind.TiltUp: body = Matter.M.ReinforcedConcrete; bodyC = Rc; break;
            case Kind.SteelFrame: body = Matter.M.MineralWool; bodyC = Wool; break;
            default: body = Matter.M.Cmu; bodyC = Cmu; break;
        }
        // its inside skin: drywall over furring and foam (block), over batts (studs)
        Matter.M lining = k == Kind.WoodFrame || k == Kind.SteelFrame ? Matter.M.Batt : Matter.M.Foam;
        Color liningC = lining == Matter.M.Batt ? BattC : FoamC;
        // the grouted cells / columns and the tie beams / beams
        Matter.M col = k == Kind.Cbs || k == Kind.Masonry ? Matter.M.GroutedCmu : k == Kind.SteelFrame ? Matter.M.Steel : k == Kind.WoodFrame ? Matter.M.Framing : Matter.M.ReinforcedConcrete;
        Color colC = col == Matter.M.GroutedCmu ? Grout : col == Matter.M.Steel ? SteelC : col == Matter.M.Framing ? Wood : Rc;
        Matter.M beam = k == Kind.SteelFrame ? Matter.M.Steel : k == Kind.WoodFrame ? Matter.M.Framing : Matter.M.ReinforcedConcrete;
        Color beamC = beam == Matter.M.Steel ? SteelC : beam == Matter.M.Framing ? Wood : Rc;
        Matter.M slab = k == Kind.SteelFrame ? Matter.M.CompositeSlab : Matter.M.ReinforcedConcrete;

        for (int i = 0; i < Sources.Length; i++)
        {
            int v = Sources[i];
            Matter.M fin; Matter.M core; Color cc;
            if (v == Plaster) { fin = Matter.M.Gypsum; core = lining; cc = liningC; }
            else if (v == Trim) { fin = curtain ? Matter.M.Aluminium : brick ? Matter.M.Concrete : skin; core = curtain ? Matter.M.MineralWool : Matter.M.ReinforcedConcrete; cc = curtain ? Wool : Rc; }
            else if (v == Base) { fin = Matter.M.Concrete; core = body; cc = bodyC; }
            else { fin = skin; core = body; cc = bodyC; }
            Set(v, fin, core, cc);
            Set(S0 + i, fin, col, colC);
            Set(B0 + i, fin, beam, beamC);
        }
        // slabs and floors
        Set(RoofV, Matter.M.Concrete, slab, Rc);
        bool soft = b.role == CityMap.Role.Hospital || b.role == CityMap.Role.School || b.role == CityMap.Role.Police || b.role == CityMap.Role.Office;
        Matter.M floorFin = Residential(b) || b.role == CityMap.Role.Shop || b.role == CityMap.Role.Restaurant || b.role == CityMap.Role.Bank ? Matter.M.Ceramic
            : soft ? Matter.M.Plastic : Matter.M.Concrete;
        Set(Floor, floorFin, slab, Rc);
        Set(FloorUp, floorFin, Matter.M.Plywood, Ply);   // (a house's upper floor: tile on plywood on floor trusses)
        // ceilings
        Matter.M ceil = Residential(b) ? Matter.M.Gypsum : Matter.M.CeilingTile;
        Set(Ceiling, ceil, b.role == CityMap.Role.House ? Matter.M.Framing : slab, b.role == CityMap.Role.House ? Wood : Rc);
        if (b.pitched) Set(TopCeiling, Matter.M.Gypsum, Matter.M.Batt, new Color(0.93f, 0.88f, 0.74f));
        else if (k == Kind.TiltUp) Set(TopCeiling, Matter.M.SheetMetal, Matter.M.Steel, SteelC);           // bare deck on bar joists
        else if (k == Kind.Masonry) Set(TopCeiling, ceil, Matter.M.SheetMetal, Sheet);                      // tile under the joists and deck
        else if (b.role == CityMap.Role.House) Set(TopCeiling, Matter.M.Gypsum, Matter.M.Framing, Wood);
        else Set(TopCeiling, ceil, slab, Rc);
        Set(AtticInsul, Matter.M.Batt, Matter.M.Batt, new Color(0.93f, 0.88f, 0.74f));
        Set(RoofTop, Matter.M.Membrane, Matter.M.Foam, FoamC);   // the membrane on tapered foam
        // the pitched roof
        Matter.M tile = cover == Cover.BarrelTile ? Matter.M.ClayTile : cover == Cover.FlatTile ? Matter.M.ConcreteTile : cover == Cover.Shingle ? Matter.M.Shingle : Matter.M.Membrane;
        Set(RoofCover, tile, Matter.M.Plywood, Ply);
        Set(Truss, Matter.M.Framing, Matter.M.Framing, Wood);
        Set(Fascia, Matter.M.Aluminium, Matter.M.Framing, Wood);
        Set(Soffit, Matter.M.Aluminium, Matter.M.Aluminium, Gyp);
        // inside
        // (the studs carry a partition: wood in houses, steel studs elsewhere, sound batts between them in flats and hotels)
        Matter.M stud = b.role == CityMap.Role.House ? Matter.M.Framing : Matter.M.SheetMetal;
        Set(Partition, Matter.M.Gypsum, stud, stud == Matter.M.Framing ? Wood : Residential(b) ? BattC : Sheet);
        Set(CoreWall, Matter.M.Gypsum, Frame(k) ? Matter.M.ReinforcedConcrete : Matter.M.GroutedCmu, Frame(k) ? Rc : Grout);
        Set(Column, Matter.M.Gypsum, k == Kind.SteelFrame || k == Kind.TiltUp ? Matter.M.Steel : Matter.M.ReinforcedConcrete, k == Kind.SteelFrame || k == Kind.TiltUp ? SteelC : Rc);
        Set(Sprinkler, Matter.M.Steel, Matter.M.Steel, SteelC);
        Set(Diffuser, Matter.M.Aluminium, Matter.M.SheetMetal, Sheet);
        return L;
    }

    // ------------------------------------------------------------------ its structure
    public static void Build(byte[] cells, CityInteriors.Plan p)
    {
        p.cells = cells; p.cur = null;
        var b = p.b; var k = KindOf(b);
        int U = p.U, D = p.D, n = p.n, t = p.wallT;
        bool frame = Frame(k), house = b.role == CityMap.Role.House;
        int every = k == Kind.Cbs || k == Kind.Masonry ? 6 : frame ? 30 : 0;   // grouted cells every 48 in; columns every 6 m
        int beamH = frame ? 3 : k == Kind.WoodFrame ? 1 : 2;                   // a 600 mm beam; a 16 in tie beam; a doubled top plate
        bool woodFloors = house && n > 1;
        for (int s = 0; s < n; s++)
        {
            int sb = p.Slab(s), f = sb + 1, top = p.Top(s);
            var mk = p.mask[s]; var dist = p.dist[s]; var nrm = p.norm[s]; var cor = p.corner[s];
            // the walls: grouted cells / columns, the tie beam / beams, lintels over the openings
            for (int i = 0; i < U * D; i++)
            {
                if (!mk[i] || dist[i] > t) continue;
                int u = i % U, w = i / U, nm = nrm[i];
                int du = nm < 2 ? 1 : 0, dw = nm < 2 ? 0 : 1, a = nm < 2 ? u : w;
                bool open = Open(p, u, w, f, top);
                bool jamb = !open && (Face(p, s, u - du, w - dw, nm, t) && Open(p, u - du, w - dw, f, top) || Face(p, s, u + du, w + dw, nm, t) && Open(p, u + du, w + dw, f, top));
                bool column = !open && (cor[i] || jamb || every > 0 && a % every == 0);
                int lintel = open ? HighestOpening(p, u, w, f, top) : int.MaxValue;
                for (int y = f + 1; y < top; y++)
                {
                    byte v = p.GetRaw(u, y, w); int si = SrcOf[v];
                    if (si < 0) continue;
                    if (column) p.SetRaw(u, y, w, (byte)(S0 + si));
                    else if (y >= top - beamH || y > lintel) p.SetRaw(u, y, w, (byte)(B0 + si));
                }
            }
            // the floor: its edge is a beam (the bond beam a slab sits on); a ceiling under it, the floor on it
            if (s > 0)
            {
                var below = p.mask[s - 1]; var dBelow = p.dist[s - 1];
                for (int i = 0; i < U * D; i++)
                {
                    if (!mk[i] && !below[i]) continue;
                    int u = i % U, w = i / U;
                    bool edge = (mk[i] && dist[i] <= t) || (below[i] && dBelow[i] <= t);
                    for (int y = sb; y <= f; y++)
                    {
                        byte v = p.GetRaw(u, y, w);
                        if (edge) { int si = SrcOf[v]; if (si >= 0) p.SetRaw(u, y, w, (byte)(B0 + si)); continue; }
                        if (y == sb && v == RoofV && below[i]) p.SetRaw(u, y, w, CeilingAt(u, w, house));
                        else if (y == f && mk[i] && woodFloors && (v == RoofV || v == Floor)) p.SetRaw(u, y, w, FloorUp);
                    }
                }
            }
            // inside: partitions (studs), the core's walls (concrete or grouted block)
            for (int i = 0; i < U * D; i++)
            {
                if (!mk[i] || dist[i] <= t) continue;
                int u = i % U, w = i / U;
                bool core = OnCore(p, u, w);
                for (int y = f + 1; y < top; y++)
                    if (p.GetRaw(u, y, w) == Plaster) p.SetRaw(u, y, w, core ? CoreWall : Partition);
            }
            // a frame's columns inside, on its grid, where the floor is open round them
            if (frame || k == Kind.TiltUp) Columns(p, s, f, top, k == Kind.ConcreteFrame ? 3 : 2, k == Kind.TiltUp ? 45 : 40);
        }
        // the roof: the top floor's ceiling, insulation (an attic's) or the membrane on foam, its edge a beam
        {
            int ry = p.roof, last = n - 1;
            var mk = p.mask[last]; var dist = p.dist[last];
            for (int i = 0; i < U * D; i++)
            {
                if (!mk[i]) continue;
                int u = i % U, w = i / U;
                bool edge = dist[i] <= t;
                for (int y = ry; y <= ry + 1; y++)
                {
                    byte v = p.GetRaw(u, y, w);
                    if (edge) { int si = SrcOf[v]; if (si >= 0) p.SetRaw(u, y, w, (byte)(B0 + si)); continue; }
                    if (v != RoofV) continue;
                    if (y == ry) p.SetRaw(u, y, w, b.pitched ? TopCeiling : TopCeilingAt(u, w, house, k));
                    else p.SetRaw(u, y, w, b.pitched ? AtticInsul : RoofTop);
                }
            }
        }
    }

    // a ceiling cube: sprinkler heads every 3 m and air diffusers (not in houses' sprinklers)
    static byte CeilingAt(int u, int w, bool house)
    {
        if (!house && u % 15 == 7 && w % 15 == 7) return Sprinkler;
        if (u % 20 >= 3 && u % 20 <= 4 && w % 20 >= 3 && w % 20 <= 4) return Diffuser;
        return Ceiling;
    }
    static byte TopCeilingAt(int u, int w, bool house, Kind k)
    {
        byte c = CeilingAt(u, w, house);
        return c == Ceiling || k == Kind.TiltUp && c == Diffuser ? TopCeiling : c;
    }

    // is this column of wall open anywhere (a window, a door, a shop front)?
    static bool Open(CityInteriors.Plan p, int u, int w, int f, int top)
    {
        for (int y = f + 1; y < top; y++) { byte v = p.GetRaw(u, y, w); if (SrcOf[v] < 0 && !IsStructure(v)) return true; }
        return false;
    }
    static int HighestOpening(CityInteriors.Plan p, int u, int w, int f, int top)
    {
        for (int y = top - 1; y > f; y--) { byte v = p.GetRaw(u, y, w); if (SrcOf[v] < 0 && !IsStructure(v)) return y; }
        return int.MaxValue;
    }
    // is (u, w) wall on the same face?
    static bool Face(CityInteriors.Plan p, int s, int u, int w, int nm, int t)
    {
        if (u < 0 || w < 0 || u >= p.U || w >= p.D) return false;
        int i = w * p.U + u;
        return p.mask[s][i] && p.dist[s][i] <= t && p.norm[s][i] == nm;
    }
    static bool OnCore(CityInteriors.Plan p, int u, int w)
    {
        if (p.core && u >= p.c0 && u < p.c0 + CityInteriors.CoreW && w >= p.wb && w <= p.back) return true;
        if (p.lift && u >= p.e0 && u < p.e0 + CityInteriors.LiftW && w > p.back - CityInteriors.LiftW && w <= p.back) return true;
        return false;
    }

    // columns inside on a grid (size cubes square, every grid cubes), only where the floor round one is clear
    static void Columns(CityInteriors.Plan p, int s, int f, int top, int size, int grid)
    {
        var mk = p.mask[s]; var dist = p.dist[s];
        for (int cw = grid / 2; cw + size < p.D; cw += grid)
            for (int cu = grid / 2; cu + size < p.U; cu += grid)
            {
                bool clear = true;
                for (int w = cw - 2; w < cw + size + 2 && clear; w++)
                    for (int u = cu - 2; u < cu + size + 2 && clear; u++)
                    {
                        if (u < 0 || w < 0 || u >= p.U || w >= p.D) { clear = false; break; }
                        int i = w * p.U + u;
                        if (!mk[i] || dist[i] <= p.wallT + 2 || OnCore(p, u, w)) { clear = false; break; }
                        for (int y = f + 1; y < top; y++) if (p.GetRaw(u, y, w) != 0) { clear = false; break; }
                    }
                if (!clear) continue;
                p.FillRaw(cu, f + 1, cw, cu + size - 1, top - 1, cw + size - 1, Column);
            }
    }
}
