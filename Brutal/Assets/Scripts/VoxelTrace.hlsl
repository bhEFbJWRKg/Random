// VoxelTrace.hlsl: what Human/VoxelTrace and Human/VoxelTraceGlass share: the cubes of a block, and following a
// ray through them (see VoxelTrace.shader). Keep it beside them.
#ifndef VOXEL_TRACE_INCLUDED
#define VOXEL_TRACE_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#define VH 0.2   // a cube's size (m): VoxelWorld.H

Texture3D<float> _Vox;
Texture2D<float4> _Pal;
float4 _VoxMin, _VoxMax, _VoxInfo;

float4 _HL_Dir, _HL_Col, _HL_Sky, _HL_Gnd, _HL_Fog, _HL_SunDir, _HL_Mist, _HL_Rays, _HL_SkyTop, _HL_SkyHor;
float _HL_Plain;
float _HL_GlassNear;   // (m) glass nearer than this is seen through; further, it's solid (VoxelWorld.GlassNear)

float h31 (float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7))) * 43758.5453); }
float vnoise (float3 p)
{
    float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
    return lerp(lerp(lerp(h31(i), h31(i + float3(1,0,0)), f.x), lerp(h31(i + float3(0,1,0)), h31(i + float3(1,1,0)), f.x), f.y),
                lerp(lerp(h31(i + float3(0,0,1)), h31(i + float3(1,0,1)), f.x), lerp(h31(i + float3(0,1,1)), h31(i + float3(1,1,1)), f.x), f.y), f.z);
}
float hash (float3 p)
{
    p = frac(p * 0.3183099 + 0.1); p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

// what a ray hit: where (the block's own space, m), which way the face looks, the cube's value, and whether
// the cube in front of it was knocked out (the face is broken: drawn darker, like the meshes were)
// through: it was seen through a near window (drawn plainly); cell: which cube (the block's cubes)
struct Hit { float3 o; float3 n; int v; float broken; float through; int3 cell; };

int Cube (int3 c) { return (int)round(_Vox.Load(int4(c - (int3)_VoxMin.xyz, 0)) * 255.0); }

// follow a ray (ro, rd in cubes, the block's own space) through the block's cubes. glassStops: glass counts as
// a hit (the glass pass); otherwise a pane is looked through if its cube is within seeGlass (cubes) of ro, and is a
// hit further off. Leaves have little holes, like everywhere else.
bool MarchG (float3 ro, float3 rd, bool glassStops, float seeGlass, out Hit h)
{
    h = (Hit)0;
    if (abs(rd.x) < 1e-6) rd.x = 1e-6;
    if (abs(rd.y) < 1e-6) rd.y = 1e-6;
    if (abs(rd.z) < 1e-6) rd.z = 1e-6;
    float3 inv = 1.0 / rd;
    float3 t0 = (_VoxMin.xyz - ro) * inv, t1 = (_VoxMax.xyz - ro) * inv;
    float3 tn = min(t0, t1), tf = max(t0, t1);
    float tIn = max(max(tn.x, tn.y), tn.z), tOut = min(min(tf.x, tf.y), tf.z);
    if (tIn > tOut || tOut < 0) return false;
    int axis = tn.x >= tn.y && tn.x >= tn.z ? 0 : (tn.y >= tn.z ? 1 : 2);
    if (tIn < 0) axis = -1;   // (the ray starts inside the box)
    float t = max(tIn, 0);
    int3 lo = (int3)_VoxMin.xyz, hi = (int3)_VoxMax.xyz;
    int3 c = clamp((int3)floor(ro + rd * (t + 1e-3)), lo, hi - 1);
    int3 st = int3(rd.x > 0 ? 1 : -1, rd.y > 0 ? 1 : -1, rd.z > 0 ? 1 : -1);
    float3 tMax = ((float3)c + float3(st > 0) - ro) * inv;
    float3 tDel = abs(inv);
    int prev = 0;
    int glassV = (int)_VoxInfo.x, leafV = (int)_VoxInfo.y;
    [loop] for (int k = 0; k < 200; k++)   // (a block is 64 cubes a side: a ray crosses at most 192)
    {
        int v = Cube(c);
        bool solid = v != 0 && v != 255;
        float3 n = axis == 0 ? float3(-st.x, 0, 0) : axis == 1 ? float3(0, -st.y, 0) : axis == 2 ? float3(0, 0, -st.z) : -normalize(rd);
        if (solid && _VoxInfo.w > 0.5 && v == glassV && !glassStops)
        {
            float3 dc = (float3)c + 0.5 - ro;
            if (dot(dc, dc) < seeGlass * seeGlass) { solid = false; h.through = 1; }
        }
        if (solid && leafV > 0 && v >= leafV && hash(floor((ro + rd * t) * (VH * 20.0) - n * 0.25) + 17.3) < 0.36) solid = false;
        if (solid)
        {
            // a pane thinner than its cube: its face set in from the cube's side
            if (v == glassV && _VoxInfo.w > 0.5 && axis >= 0) t += _VoxInfo.z / max(abs(dot(rd, -n)), 0.05);
            h.o = (ro + rd * t) * VH; h.n = n; h.v = v; h.broken = prev == 255 ? 1 : 0; h.cell = c;
            return true;
        }
        prev = v;
        if (tMax.x < tMax.y && tMax.x < tMax.z) { axis = 0; t = tMax.x; tMax.x += tDel.x; c.x += st.x; }
        else if (tMax.y < tMax.z) { axis = 1; t = tMax.y; tMax.y += tDel.y; c.y += st.y; }
        else { axis = 2; t = tMax.z; tMax.z += tDel.z; c.z += st.z; }
        if (any(c < lo) || any(c >= hi)) return false;
    }
    return false;
}

// (the sun's rays look through every pane)
bool March (float3 ro, float3 rd, bool glassStops, out Hit h) { return MarchG(ro, rd, glassStops, 1e9, h); }

// is this glass cube near enough to see through (the camera's passes)?
bool NearPane (int3 cell, float3 camCubes) { float3 d = (float3)cell + 0.5 - camCubes; return dot(d, d) < (_HL_GlassNear / VH) * (_HL_GlassNear / VH); }

float3 Colour (int v) { return _Pal.Load(int3(v, 0, 0)).rgb; }
// what that cube value is made of (Matter.M: the palette's second row)
int MatterOf (int v) { return (int)round(_Pal.Load(int3(v, 1, 0)).r * 255.0); }
// a cube's core: what's inside it under the finish (the block under the stucco, the studs and insulation behind the
// drywall, the rebar in the concrete). Drawn on faces that damage opened (the palette's third and fourth rows)
float3 CoreColour (int v) { return _Pal.Load(int3(v, 2, 0)).rgb; }
int CoreMatterOf (int v) { return (int)round(_Pal.Load(int3(v, 3, 0)).r * 255.0); }

// the box, for the camera's passes: its faces toward the camera, and each pixel traces the camera's ray. With
// the camera inside a block's box (or so near the near plane would cut it), VoxelWorld gives that block the
// other material (VOX_INSIDE): its far faces instead, which cover the whole view through it.
struct appdata { float4 vertex : POSITION; };
// (the position read as "noperspective centroid": D3D needs that when a pass promises its depth only goes one way)
struct v2f { noperspective centroid float4 pos : SV_POSITION; float3 opos : TEXCOORD0; };
v2f vertCam (appdata v)
{
    v2f o;
    o.opos = v.vertex.xyz;
    o.pos = TransformObjectToHClip(v.vertex.xyz);
    return o;
}
// trace the camera's ray through this pixel (false: it missed every cube)
bool CamTrace (v2f i, bool glassStops, out Hit h)
{
    float3 cam = TransformWorldToObject(_WorldSpaceCameraPos);
    return MarchG(cam / VH, normalize(i.opos - cam), glassStops, _HL_GlassNear / VH, h);
}
float DepthOf (float3 wpos) { float4 c = TransformWorldToHClip(wpos); return c.z / c.w; }

// (the hit is always behind the box face drawn, so the GPU may still skip pixels hidden by what's in front;
// not so from inside, where the far faces are drawn)
#if defined(VOX_INSIDE)
    #define DEPTH_OUT SV_Depth
#elif UNITY_REVERSED_Z
    #define DEPTH_OUT SV_DepthLessEqual
#else
    #define DEPTH_OUT SV_DepthGreaterEqual
#endif

#endif
