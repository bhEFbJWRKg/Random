using UnityEngine;

// Mech: how each material (Matter.M) behaves under load, from published test data and design codes, for Impacts.
// Every value is for the material as one 20 cm cube of the game holds it (a cube of hollow block wall is the wall,
// webs, cells and all; a cube of stud wall is studs at 16 in with the cavity between).
//
//   E    Young's modulus (Pa)                       nu  Poisson's ratio
//   fc   compressive strength (Pa)                  ft  tensile / flexural strength, modulus of rupture (Pa)
//   fv   shear strength for punching (Pa)           Gf  fracture energy: work to open a crack, per m2 of crack (J/m2)
//   rho  reinforcement ratio (steel area / area)    fy  that steel's yield strength (Pa)
//   q    bearing capacity, for ground (Pa; 0: rock or pavement, 1.7 fc as ACI 318 22.8 bearing)
//
// Sources (values rounded):
//   Concrete: fib Model Code 2010 (fctm = 0.3 fck^(2/3), Ecm = 21.5 (fcm/10)^(1/3) GPa, Gf = 73 fcm^0.18 N/m);
//     punching shear ACI 318 22.6.5 (vc = 0.33 sqrt(f'c) MPa).
//   Concrete masonry: TMS 402/602 (f'm 1500 to 2000 psi on the net area, about half on the whole face; Em = 900 f'm;
//     flexural tension normal to bed joints, Type S mortar: 33 psi hollow, 86 psi grouted allowable, about 2.5x that
//     at rupture; unreinforced shear about 0.3 MPa). Mortar joint fracture energy 5 to 20 N/m (Lourenco 1996).
//   Grouted cells: a #5 bar (200 mm2) in each 200 x 200 mm cell, 0.5%; ASTM A615 Grade 60 (fy 420 MPa, 9% elongation).
//   Clay brick masonry: TMS 402 (f'm about 15 MPa, flexural tension about 0.6 MPa).
//   Stucco: ASTM C926 portland cement plaster (as a mortar: about 10 MPa compression, 1.5 MPa flexure).
//   Gypsum board: ASTM C1396 (flexure about 2 to 3 MPa; paper faces make it tough: about 150 N/m).
//   Wood: USDA Wood Handbook (southern pine: E 11 to 13 GPa along the grain, bending 50 to 90 MPa, shear 6 to 10);
//     work of fracture across the grain about 10 kJ/m2 (Ashby, Materials Selection).
//   Structural steel: ASTM A36 / A992 (fy 250 to 345, fu 400 to 450 MPa); toughness K about 100+ MPa sqrt(m), so
//     G = K^2 / E about 50 to 100 kJ/m2. Aluminium 6063-T6: fy about 215 MPa, K about 30 MPa sqrt(m).
//   Glass: laminated impact glass (Florida Building Code, high velocity hurricane zone): annealed glass ruptures at
//     about 45 MPa; the PVB interlayer then holds the pieces (see its Gf below). Panes are 12 mm (Impacts).
//   Rock: typical lab values (granite 150 MPa, limestone 60, sandstone 50). Asphalt concrete at impact rates: E about
//     5 GPa, 1 MPa tension, fracture energy 200 to 500 N/m.
//   Soils: bearing capacity and elastic modulus, typical ranges (Bowles, Foundation Analysis and Design): loose and
//     organic 0.05 to 0.1 MPa, packed subsoil 0.3, gravel 0.5; E 2 MPa (mud) to 100 MPa (gravel).
//   Insulation: manufacturers' data (polyiso 25 psi compression; mineral wool and batts a few kPa).
//   Mixed cubes (a stud wall, sheet metal ducts): the solid's values times how much of the cube it fills (studs 20%,
//     0.5 mm sheet 0.5%).
public struct Mech
{
    public float E, nu, fc, ft, fv, Gf, rho, fy, q;

    static readonly Mech[] all = Make();
    public static Mech Of(Matter.M m) => all[(int)m];

    // E in GPa, strengths in MPa, Gf in J/m2, fy in MPa, q in MPa
    static Mech V(float eGPa, float nu, float fc, float ft, float fv, float gf, float rho = 0f, float fy = 0f, float q = 0f)
        => new Mech { E = eGPa * 1e9f, nu = nu, fc = fc * 1e6f, ft = ft * 1e6f, fv = fv * 1e6f, Gf = gf, rho = rho, fy = fy * 1e6f, q = q * 1e6f };

    static Mech[] Make()
    {
        var a = new Mech[(int)Matter.M.Count];
        for (int i = 0; i < a.Length; i++) a[i] = V(1f, 0.3f, 10f, 1f, 1f, 50f);   // (anything left out)
        void S(Matter.M m, Mech x) => a[(int)m] = x;
        S(Matter.M.None,      V(0.001f, 0.3f, 0.001f, 0.001f, 0.001f, 1f));
        S(Matter.M.Turf,      V(0.01f, 0.3f, 0.1f, 0.01f, 0.03f, 50f, q: 0.1f));
        S(Matter.M.Topsoil,   V(0.01f, 0.3f, 0.08f, 0.005f, 0.02f, 30f, q: 0.08f));
        S(Matter.M.Soil,      V(0.05f, 0.3f, 0.3f, 0.02f, 0.05f, 50f, q: 0.3f));
        S(Matter.M.Clay,      V(0.02f, 0.35f, 0.2f, 0.03f, 0.05f, 80f, q: 0.2f));
        S(Matter.M.Mud,       V(0.002f, 0.45f, 0.03f, 0.003f, 0.01f, 10f, q: 0.03f));
        S(Matter.M.Sand,      V(0.03f, 0.3f, 0.2f, 0.001f, 0.05f, 10f, q: 0.2f));
        S(Matter.M.Gravel,    V(0.1f, 0.3f, 0.5f, 0.001f, 0.1f, 10f, q: 0.5f));
        S(Matter.M.Snow,      V(0.005f, 0.25f, 0.05f, 0.01f, 0.02f, 20f, q: 0.05f));
        S(Matter.M.Fill,      V(0.08f, 0.3f, 0.4f, 0.02f, 0.1f, 50f, q: 0.4f));
        S(Matter.M.Salt,      V(20f, 0.25f, 20f, 2f, 3f, 10f));
        S(Matter.M.Sandstone, V(15f, 0.25f, 50f, 4f, 8f, 60f));
        S(Matter.M.Granite,   V(50f, 0.25f, 150f, 10f, 20f, 120f));
        S(Matter.M.Slate,     V(40f, 0.25f, 120f, 10f, 15f, 100f));
        S(Matter.M.Limestone, V(40f, 0.25f, 60f, 5f, 10f, 80f));
        S(Matter.M.Quartz,    V(90f, 0.17f, 1100f, 50f, 50f, 10f));
        S(Matter.M.Asphalt,   V(5f, 0.35f, 5f, 1f, 1.5f, 300f));
        S(Matter.M.Concrete,  V(31f, 0.2f, 30f, 2.9f, 1.8f, 140f));
        S(Matter.M.Pavers,    V(40f, 0.2f, 55f, 4f, 2.4f, 150f));
        S(Matter.M.Brick,     V(13.5f, 0.2f, 15f, 0.6f, 0.4f, 15f));
        S(Matter.M.Gypsum,    V(2.5f, 0.3f, 5f, 2f, 1.5f, 150f));
        S(Matter.M.Wood,      V(11f, 0.35f, 40f, 40f, 6f, 10000f));
        S(Matter.M.Steel,     V(200f, 0.3f, 250f, 400f, 240f, 100000f));
        S(Matter.M.Aluminium, V(69f, 0.33f, 200f, 240f, 140f, 15000f));
        S(Matter.M.Glass,     V(70f, 0.22f, 1000f, 45f, 30f, 25000f));   // (Gf: the PVB interlayer stretching and tearing once the glass has cracked, over the pane's 12 mm; set so the Miami-Dade TAS 201 missile, a 4.1 kg 2x4 at 15.2 m/s, cracks the pane and is held, as certified impact glass does)
        S(Matter.M.Ceramic,   V(50f, 0.25f, 250f, 35f, 20f, 50f));
        S(Matter.M.Fabric,    V(0.001f, 0.4f, 0.1f, 0.1f, 0.1f, 500f));
        S(Matter.M.Plastic,   V(2.5f, 0.35f, 60f, 40f, 30f, 5000f));
        S(Matter.M.Leaves,    V(0.001f, 0.3f, 0.01f, 0.01f, 0.01f, 5f));
        S(Matter.M.PlantFlesh,V(0.01f, 0.3f, 0.5f, 0.3f, 0.2f, 100f));
        // construction (CityConstruction)
        S(Matter.M.Cmu,               V(4.6f, 0.2f, 5f, 0.55f, 0.3f, 12f));
        S(Matter.M.GroutedCmu,        V(12.4f, 0.2f, 13.8f, 1.5f, 0.8f, 40f, rho: 0.005f, fy: 420f));
        S(Matter.M.ReinforcedConcrete,V(34f, 0.2f, 35f, 3.2f, 1.95f, 145f, rho: 0.01f, fy: 420f));
        S(Matter.M.Stucco,            V(10f, 0.2f, 10f, 1.5f, 1f, 30f));
        S(Matter.M.Batt,              V(0.00002f, 0.1f, 0.005f, 0.005f, 0.003f, 30f));
        S(Matter.M.MineralWool,       V(0.0005f, 0.1f, 0.03f, 0.01f, 0.01f, 50f));
        S(Matter.M.Foam,              V(0.004f, 0.2f, 0.17f, 0.2f, 0.1f, 100f));
        S(Matter.M.Plywood,           V(8f, 0.3f, 30f, 30f, 6f, 8000f));
        S(Matter.M.ClayTile,          V(20f, 0.2f, 40f, 8f, 4f, 20f));
        S(Matter.M.ConcreteTile,      V(25f, 0.2f, 35f, 4f, 2f, 60f));
        S(Matter.M.Shingle,           V(0.5f, 0.35f, 2f, 1f, 1f, 500f));
        S(Matter.M.Membrane,          V(0.05f, 0.4f, 10f, 10f, 5f, 20000f));
        S(Matter.M.CeilingTile,       V(0.1f, 0.2f, 0.5f, 0.6f, 0.3f, 30f));
        S(Matter.M.SheetMetal,        V(1f, 0.3f, 1.25f, 2f, 1.2f, 500f));
        S(Matter.M.CompositeSlab,     V(30f, 0.2f, 30f, 2.9f, 1.8f, 140f, rho: 0.015f, fy: 280f));
        S(Matter.M.Framing,           V(2.2f, 0.35f, 8f, 8f, 1.2f, 2000f));
        return a;
    }

    // strength at the rate it's loaded (rate: strain rate, 1/s): quasi-brittle materials (concrete, masonry, stone,
    // stucco, roof tile) by the CEB-FIP Model Code 1990 dynamic increase factors; steel and aluminium by Cowper-Symonds
    // (mild steel D 40.4/s, q 5; aluminium D 6500/s, q 4); everything else as tested
    public static float Dif(Matter.M m, float rate, bool tension)
    {
        var x = Of(m);
        if (m == Matter.M.Steel || m == Matter.M.SheetMetal) return 1f + Mathf.Pow(Mathf.Max(rate, 0f) / 40.4f, 0.2f);
        if (m == Matter.M.Aluminium) return 1f + Mathf.Pow(Mathf.Max(rate, 0f) / 6500f, 0.25f);
        if (!Cementitious(m)) return 1f;
        float fcm = x.fc / 1e6f;
        if (tension)
        {
            float d = 1f / (10f + 6f * fcm / 10f), s = 3e-6f, r = Mathf.Max(rate, s);
            return r <= 30f ? Mathf.Pow(r / s, 1.016f * d) : Mathf.Pow(10f, 7.11f * d - 2.33f) * Mathf.Pow(r / s, 1f / 3f);
        }
        else
        {
            float al = 1f / (5f + 9f * fcm / 10f), s = 30e-6f, r = Mathf.Max(rate, s);
            return r <= 30f ? Mathf.Pow(r / s, 1.026f * al) : Mathf.Pow(10f, 6.156f * al - 2f) * Mathf.Pow(r / s, 1f / 3f);
        }
    }
    // concrete, masonry, mortar and stone: what the CEB-FIP rate factors were measured on
    public static bool Cementitious(Matter.M m)
    {
        switch (m)
        {
            case Matter.M.Concrete: case Matter.M.Pavers: case Matter.M.ReinforcedConcrete: case Matter.M.CompositeSlab:
            case Matter.M.Cmu: case Matter.M.GroutedCmu: case Matter.M.Brick: case Matter.M.Stucco:
            case Matter.M.ClayTile: case Matter.M.ConcreteTile:
            case Matter.M.Sandstone: case Matter.M.Granite: case Matter.M.Slate: case Matter.M.Limestone:
                return true;
            default: return false;
        }
    }
}
