// Matter.hlsl: the look of each material (Matter.cs's ids), drawn over a cube's own colour: brick courses with
// mortar, concrete's speckle and pores and its formwork lines, asphalt's stones, wood's grain and planks, brushed
// metal that shines, tile with grout, soil in clumps, grass, sand ripples, gravel, rock in layers, plaster, fabric's
// weave, snow that glitters. Shared by HumanLowPoly (the ground, trees, rocks, the arena) and VoxelTrace (the city's
// buildings). It needs vnoise() and hash() from the shader that includes it. Keep it beside them.
// All of it fades out with distance (dist, m) so nothing fine shimmers far off.
#ifndef MATTER_INCLUDED
#define MATTER_INCLUDED

// the two directions across a face that looks along n (cubes' faces are always along an axis)
float2 FaceUV (float3 p, float3 n)
{
    float3 a = abs(n);
    return a.y > 0.5 ? p.xz : (a.x > 0.5 ? p.zy : p.xy);
}
// a line pattern: 1 on the lines (width w, as a part of each step), 0 between
float Lines (float x, float w) { float f = frac(x); return 1.0 - smoothstep(0.0, w, min(f, 1.0 - f)); }

// albedo: the cube's colour; m: Matter.M; p: world position; n: face normal; v: toward the eye.
// gloss (out): how much it shines (0 matte .. 1 polished metal)
float3 MatterLook (float3 albedo, int m, float3 p, float3 n, float3 v, float dist, out float gloss)
{
    gloss = 0;
    if (m <= 0 || m > 45) return albedo;
    float near = saturate(1.0 - dist / 45.0), fine = saturate(1.0 - dist / 14.0);
    if (near <= 0) { if (m == 21 || m == 22) gloss = m == 21 ? 0.5 : 0.35; return albedo; }
    float2 uv = FaceUV(p, n);
    bool top = n.y > 0.5, side = abs(n.y) < 0.5;
    float3 c = albedo;
    float lum = dot(albedo, float3(0.3, 0.59, 0.11));
    if (m == 18)        // brick: 215 x 65 mm, 10 mm mortar joints, each course shifted half a brick
    {
        if (side)
        {
            float row = floor(uv.y / 0.075);
            float bx = uv.x / 0.225 + row * 0.5;
            float id = hash(float3(floor(bx), row, 7.1));
            float mortar = max(Lines(uv.y / 0.075, 0.07), Lines(bx, 0.022));
            c *= 0.84 + 0.3 * id + 0.08 * (vnoise(p * 40.0) - 0.5) * fine;
            c = lerp(c, float3(0.62, 0.6, 0.56) * (0.85 + 0.15 * lum), mortar * near);
        }
        else c *= 0.9 + 0.2 * vnoise(p * 30.0) * near;
    }
    else if (m == 16 || m == 29)   // concrete (and compacted fill): speckled, small pores, stains; formwork lines on walls
    {
        float spk = vnoise(p * 55.0), pore = step(0.93, hash(floor(p * 70.0)));
        c *= (0.92 + 0.14 * spk * fine) * (1.0 - 0.25 * pore * fine);
        c *= 0.93 + 0.12 * vnoise(p * 1.3 + 3.0);
        if (side && m == 16) c *= 1.0 - 0.07 * Lines(uv.y / 1.2, 0.012) * near - 0.04 * Lines(uv.x / 2.4, 0.006) * near;
        if (m == 29) c *= 0.9 + 0.2 * step(0.75, hash(floor(p * 25.0)));
    }
    else if (m == 15)   // asphalt: dark binder, light and dark stones of aggregate showing through, worn patches
    {
        float st = hash(floor(p * 90.0)), st2 = hash(floor(p * 33.0) + 5.0);
        c *= 0.85 + 0.25 * st * fine + 0.12 * step(0.86, st2) * near;
        c *= 0.92 + 0.14 * vnoise(p * 0.6);
    }
    else if (m == 17)   // pavers: 200 x 100 mm, sand joints, each a little different
    {
        float2 q = uv / float2(0.2, 0.1);
        q.x += floor(q.y) * 0.5;
        float id = hash(float3(floor(q), 3.3));
        float joint = max(Lines(q.y, 0.06), Lines(q.x, 0.03));
        c *= 0.88 + 0.22 * id;
        c = lerp(c, c * 0.6 + float3(0.08, 0.07, 0.05), joint * near);
    }
    else if (m == 20)   // wood: grain along the planks (150 mm wide), a darker gap between, knots now and then
    {
        float2 q = top ? uv : float2(uv.y, uv.x);
        float plank = floor(q.y / 0.15);
        float g = vnoise(float3(q.x * 4.0, q.y * 90.0, plank * 3.1));
        float knot = smoothstep(0.92, 0.98, vnoise(float3(q.x * 6.0, q.y * 6.0, plank)));
        c *= (0.86 + 0.22 * g * fine) * (0.9 + 0.18 * hash(float3(plank, 1.7, 0.0)));
        c *= 1.0 - 0.35 * knot * fine;
        c *= 1.0 - 0.35 * Lines(q.y / 0.15, 0.03) * near;
        gloss = 0.08;
    }
    else if (m == 21 || m == 22)   // steel, aluminium: brushed streaks, and it shines
    {
        float br = vnoise(float3(uv.x * 4.0, uv.y * 300.0, 1.0));
        c *= 0.9 + 0.16 * br * fine;
        if (m == 21) c *= 0.9 + 0.15 * vnoise(p * 2.0);   // (a bit of rust and wear)
        gloss = m == 21 ? 0.5 : 0.35;
    }
    else if (m == 24)   // ceramic tile: 300 mm squares, light grout, glazed
    {
        float2 q = uv / 0.3;
        float grout = max(Lines(q.x, 0.025), Lines(q.y, 0.025));
        c *= 0.95 + 0.08 * hash(float3(floor(q), 9.0));
        c = lerp(c, float3(0.78, 0.77, 0.74), grout * near);
        gloss = 0.3 * (1.0 - grout);
    }
    else if (m == 19)   // plaster and board: smooth, a faint stipple
        c *= 0.97 + 0.05 * vnoise(p * 80.0) * fine + 0.03 * vnoise(p * 3.0);
    else if (m == 25)   // fabric: a fine weave
    {
        float w = Lines(uv.x * 220.0, 0.35) * Lines(uv.y * 220.0 + 0.5, 0.35);
        c *= 0.9 + 0.15 * w * fine * fine + 0.08 * vnoise(p * 9.0);
    }
    else if (m == 26)   // plastic: smooth, a soft shine
    { c *= 0.97 + 0.04 * vnoise(p * 20.0); gloss = 0.2; }
    else if (m == 1)    // turf: blades of grass on top (short streaks), the soil showing on the sides
    {
        if (top)
        {
            float bl = hash(floor(p * float3(120.0, 1.0, 40.0)));
            c *= 0.82 + 0.3 * bl * fine + 0.08 * vnoise(p * 4.0);
        }
        else c = lerp(c, c * float3(0.75, 0.6, 0.45) + float3(0.08, 0.05, 0.02), 0.6 * near);
    }
    else if (m == 2 || m == 3 || m == 4)   // soil: clumps and crumbs, darker bits of organic matter; clay smoother
    {
        float cl = vnoise(p * (m == 4 ? 8.0 : 16.0)), crumb = hash(floor(p * 60.0));
        c *= (0.84 + 0.26 * cl) * (1.0 - (m == 4 ? 0.04 : 0.12) * step(0.8, crumb) * fine);
        if (m == 4 && top) c *= 1.0 - 0.18 * Lines(vnoise(p * 3.0) * 6.0, 0.05) * near;   // (dried clay's cracks)
    }
    else if (m == 5)    // mud: dark, wet, smooth
    { c *= 0.85 + 0.12 * vnoise(p * 6.0); gloss = 0.25; }
    else if (m == 6)    // sand: fine grains; wind ripples on top
    {
        c *= 0.93 + 0.12 * hash(floor(p * 150.0)) * fine;
        if (top) c *= 0.95 + 0.08 * sin(p.x * 14.0 + p.z * 5.0 + vnoise(p * 0.8) * 6.0) * near;
    }
    else if (m == 7)    // gravel: stones of every grey
    {
        float s1 = hash(floor(p * 28.0)), s2 = hash(floor(p * 28.0 + 0.5) + 2.0);
        c *= 0.72 + 0.5 * lerp(s1, s2, 0.5);
    }
    else if (m == 8)    // snow: soft, glitters as you move
    {
        c *= 0.97 + 0.04 * vnoise(p * 6.0);
        float gl = hash(floor(p * 220.0) + floor(v * 6.0));
        c += step(0.997, gl) * 1.5 * fine;
    }
    else if (m == 9)    // salt crust: crystals and polygon cracks
    {
        c *= 0.95 + 0.07 * hash(floor(p * 100.0)) * fine;
        if (top) c *= 1.0 - 0.2 * Lines(vnoise(p * 1.5) * 4.0, 0.04) * near;
        gloss = 0.1;
    }
    else if (m >= 10 && m <= 13)   // rock: layered (sandstone strongly, slate in fine dark sheets), speckled granite
    {
        float layers = vnoise(float3(p.x * 0.4, p.y * (m == 12 ? 14.0 : 5.0), p.z * 0.4));
        float spk = hash(floor(p * 80.0));
        if (m == 11) c *= (0.85 + 0.2 * layers * 0.4) * (1.0 + (spk > 0.85 ? 0.25 : spk < 0.12 ? -0.35 : 0.0) * fine);
        else c *= 0.8 + 0.3 * layers + 0.05 * (spk - 0.5) * fine;
        if (m == 13) c *= 1.0 - 0.15 * step(0.96, hash(floor(p * 18.0))) * near;   // (fossil pits)
    }
    else if (m == 14)   // crystal: facets that catch the light
    { c *= 0.85 + 0.3 * hash(floor(p * 12.0)); gloss = 0.6; }
    else if (m == 27 || m == 28)   // leaves, plant flesh: a little mottled
        c *= 0.88 + 0.22 * vnoise(p * 18.0);
    // ---- construction (Matter.cs 30 up)
    else if (m == 30 || m == 31)   // concrete block (CMU): 400 x 200 mm units, 10 mm joints, running bond; hollow cells or grout and rebar
    {
        float row = floor(uv.y / 0.2);
        float bx = uv.x / 0.4 + row * 0.5;
        float joint = max(Lines(uv.y / 0.2, 0.05), Lines(bx, 0.025));
        c *= 0.9 + 0.12 * hash(float3(floor(bx), row, 3.7)) + 0.1 * (vnoise(p * 60.0) - 0.5) * fine;
        float2 cellQ = float2(frac(bx) * 2.0, frac(uv.y / 0.2));   // two cells to a block
        float hole = step(0.18, frac(cellQ.x)) * step(frac(cellQ.x), 0.82) * step(0.2, cellQ.y) * step(cellQ.y, 0.8);
        if (m == 30) c *= 1.0 - 0.55 * hole * near * (top ? 1.0 : 0.0);   // (looking down into the hollow cells)
        if (m == 31) { float bar = 1.0 - smoothstep(0.0, 0.012, length(frac(uv / 0.2) - 0.5)); c = lerp(c, float3(0.36, 0.2, 0.12), bar * near * (top ? 1.0 : 0.6)); }
        c = lerp(c, c * 0.8 + 0.06, joint * near);
    }
    else if (m == 32)   // reinforced concrete: concrete with rebar ends and runs showing where it broke (150 mm grid)
    {
        float spk = vnoise(p * 55.0), pore = step(0.93, hash(floor(p * 70.0)));
        c *= (0.92 + 0.14 * spk * fine) * (1.0 - 0.25 * pore * fine);
        float2 q = frac(uv / 0.15) - 0.5;
        float bar = 1.0 - smoothstep(0.0, 0.08, min(abs(q.x), abs(q.y)));
        c = lerp(c, float3(0.38, 0.22, 0.14), bar * 0.6 * fine);
    }
    else if (m == 33)   // stucco: sand-float texture, trowel swirls
    {
        c *= 0.95 + 0.08 * vnoise(p * 120.0) * fine + 0.04 * vnoise(p * 9.0) + 0.03 * Lines(vnoise(p * 2.0) * 5.0, 0.2) * near;
    }
    else if (m == 34 || m == 35)   // batt insulation, mineral wool: fluffy fibres
    {
        c *= 0.8 + 0.3 * vnoise(p * 70.0) * fine + 0.1 * vnoise(p * 12.0);
    }
    else if (m == 36)   // foam board: closed cells, a foil face
    {
        c *= 0.94 + 0.06 * step(0.6, hash(floor(p * 150.0))) * fine; gloss = side ? 0.25 : 0.05;
    }
    else if (m == 37)   // plywood / OSB: pressed strands
    {
        float2 q = uv * float2(18.0, 50.0);
        c *= 0.82 + 0.3 * hash(float3(floor(q), 2.2)) * fine + 0.06 * vnoise(p * 20.0);
    }
    else if (m == 38 || m == 39)   // clay barrel tile, concrete roof tile: courses of rounded tiles down the slope
    {
        float2 q = uv / float2(0.25, 0.33);
        float barrel = 0.5 + 0.5 * cos(frac(q.x) * 6.2831);
        c *= (m == 38 ? 0.78 : 0.86) + 0.28 * barrel * near + 0.08 * hash(float3(floor(q), 4.4));
        c *= 1.0 - 0.3 * Lines(q.y, 0.05) * near;
        gloss = m == 38 ? 0.12 : 0.05;
    }
    else if (m == 40)   // asphalt shingles: tabs in offset courses, granules
    {
        float row = floor(uv.y / 0.14);
        float tab = uv.x / 0.33 + row * 0.5;
        c *= 0.85 + 0.2 * hash(float3(floor(tab), row, 8.8)) + 0.12 * hash(floor(p * 200.0)) * fine;
        c *= 1.0 - 0.3 * Lines(uv.y / 0.14, 0.05) * near;
    }
    else if (m == 41)   // roof membrane: smooth, welded seams every 3 m, a soft shine
    { c *= 0.97 + 0.04 * vnoise(p * 6.0); c *= 1.0 - 0.08 * Lines(uv.x / 3.0, 0.01) * near; gloss = 0.15; }
    else if (m == 42)   // ceiling tile: 600 mm squares in a T-bar grid, fissured
    {
        float2 q = uv / 0.6;
        float grid = max(Lines(q.x, 0.02), Lines(q.y, 0.02));
        c *= 0.92 + 0.1 * step(0.55, vnoise(p * 90.0)) * fine;
        c = lerp(c, float3(0.92, 0.92, 0.9), grid * near);
    }
    else if (m == 43)   // sheet metal: galvanized, ribs or seams
    { c *= 0.88 + 0.1 * vnoise(float3(uv.x * 2.0, uv.y * 200.0, 3.0)) * fine; c *= 1.0 - 0.15 * Lines(uv.x / 0.2, 0.05) * near; gloss = 0.4; }
    else if (m == 44)   // composite slab: concrete on ribbed steel deck (ribs 150 mm apart under it)
    {
        c *= 0.92 + 0.14 * vnoise(p * 55.0) * fine;
        if (n.y < -0.5) { c = lerp(c, float3(0.6, 0.62, 0.64), 0.7); c *= 1.0 - 0.3 * Lines(uv.x / 0.15, 0.2) * near; gloss = 0.3; }
    }
    else if (m == 45)   // wood framing (studs, joists, trusses): sawn lumber, grade stamps, rough grain along it
    {
        float2 q = side ? float2(uv.y, uv.x) : uv;
        c *= 0.86 + 0.18 * vnoise(float3(q.x * 3.0, q.y * 60.0, 2.0)) * fine;
    }
    return lerp(albedo, c, near);
}

// the shine on top of the light: a sun highlight as tight as it is glossy
float3 MatterShine (float gloss, float3 n, float3 l, float3 v, float3 sun, float shadow)
{
    if (gloss <= 0) return 0;
    float3 h = normalize(l + v);
    return sun * pow(saturate(dot(n, h)), lerp(12.0, 90.0, gloss)) * gloss * shadow;
}
#endif
