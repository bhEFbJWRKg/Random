// Matte, faceted look for the low-poly stickman, his gore, the ground, trees and buildings. Lit from one world light
// (the scene's sun, fed in by HumanLight) with sky and ground fill.
// Universal Render Pipeline: it takes the sun's shadows (and casts its own), and the screen-space ambient occlusion
// darkens it in the gaps and corners. How sharp, how far and whether they're on at all comes from the settings (F2).
// Skin: a warm glow where light turns to shade, shade colours that follow the skin tone (no orange or purple on darker
// skin), soft darkening toward the edges instead of an outline, faint skin texture that never changes.
// Vertex colour = what each spot is made of (alpha 1 skin, otherwise the exposed layer inside him: fat, muscle, bone,
// marrow, organs). _Paint = blood (r) and bruising (g) soaked into him, _Tough = how tough regeneration has made him, a 3D texture read per pixel. The ground reads
// its blood from a painted map. _Layer = one of his inner layers on its own (F3: muscle, skeleton, brain).
// Keep it in Assets/Resources (a built game leaves out shaders nothing points at).
Shader "Human/LowPoly"
{
    Properties
    {
        _Skin ("Skin", Color) = (0.86, 0.66, 0.52, 1)
        _Base ("Ground colour", Color) = (0.62, 0.6, 0.56, 1)
        _Tint ("Tint (decals, chunks, blood)", Color) = (1, 1, 1, 1)
        _Dark ("How dark his skin is", Float) = 0
        _Decal ("Decal mode", Float) = 0
        _Ground ("Ground mode", Float) = 0
        _Layer ("Inner layer mode (F3)", Float) = 0
        _Prop ("Wood mode (crates)", Float) = 0
        _Weapon ("Weapon mode (vertex colour, alpha below 0.75 = metal)", Float) = 0
        _Goo ("Goo mode (melting limbs)", Float) = 0
        _BoneMat ("Bone mode (Bone Blades: blades, spines, armour plates)", Float) = 0
        _Dissolve ("Dissolve (0 solid, 1 gone)", Float) = 0
        _Inflate ("Puff out along the normals, metres (Rubber Titan)", Float) = 0
        _FxCol ("Power colour over him (rgb, a = how much)", Color) = (0, 0, 0, 0)
        _FxGlow ("Power glow (fire, lightning); alpha = how metallic (iron, metal)", Color) = (0, 0, 0, 0)
        _Sway ("Sways in the wind (1 grass, 2 a tree's crown)", Float) = 0
        _SwayBase ("Tree: the height the sway starts from (world)", Float) = 0
        _FarClip ("Far land: not drawn this close to the camera (m, 0 off)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        // ---- shared by every pass: the properties, the noise, and the shape (puffed out, bent along a curve)
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // Every material setting sits in one block (UnityPerMaterial). That lets Unity's SRP Batcher draw everything
        // sharing a material (the ground, trees, rocks, buildings) without setting the material up again per object.
        // _Tint and _Base can differ per object and still draw together in one batch (GPU instancing: blood drops,
        // grass, debris): drawn that way they come from the per-instance buffer instead.
        CBUFFER_START(UnityPerMaterial)
            float4 _Skin;
            float _BoneMat;
            float _Dark, _Decal, _Ground, _Layer, _Prop, _Goo, _Dissolve, _Inflate, _Weapon;
            float4 _FxCol, _FxGlow;   // powers: stone, ice, wood, metal, goo, char over him, and fire or lightning glowing on him
            float _Sway, _SwayBase, _FarClip;
        #ifndef UNITY_INSTANCING_ENABLED
            float4 _Tint, _Base;
        #endif
        CBUFFER_END
        #ifdef UNITY_INSTANCING_ENABLED
        UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_DEFINE_INSTANCED_PROP(float4, _Tint)
            UNITY_DEFINE_INSTANCED_PROP(float4, _Base)
        UNITY_INSTANCING_BUFFER_END(Props)
        #endif
        // Elastic: the part is drawn bent along a curve (the stretched arm hanging like a rope). The bone runs from
        // _BendA along _BendAx (w = its length) in the part's own space; _BendE1/_BendE2 are two directions across it.
        // _BendP are 9 points along the curve in the world, _BendT the way the curve runs there, _BendR the world
        // direction _BendE1 turns into. _BendG.x = how thick (1 normal, smaller when stretched), _BendG.y = world scale.
        float _Bend;
        float4 _BendA, _BendAx, _BendE1, _BendE2, _BendG;
        float4 _BendP[9], _BendT[9], _BendR[9];
        float4 _HL_Dir, _HL_Col, _HL_Sky, _HL_Gnd;
        float4 _HL_Fog;   // the world's distance haze: rgb its colour, a one over how far (0 off)
        float _HL_Plain;  // 1 on the MAX LOW graphics setting: none of the extra touches (cube shading, cool shade, sun haze)
        float _HL_City;   // 1 in the city (CityBuildings): its ground and buildings get smooth real surfaces (no checker, no cube shading)
        float4 _GrassTint;   // the grass's colour by biome (VoxelTerrain, per column; alpha 0: none)
        // grass pushed aside by people walking through it: up to 6 (xyz where their feet are, w how wide)
        float4 _HL_Push[6]; float _HL_PushN;
        float4 _HL_SunDir;  // the way to the sun (w 1 when set): at night the world's light (_HL_Dir) is the moon
        float4 _HL_Mist;   // the valley mist: x how thick (0 none), y the height its top lies at
        float4 _HL_Rays;   // the sun's rays through the air: x how strong (0 off), y how far they're looked for (m), z steps
        float4 _HL_SkyTop, _HL_SkyHor;   // the sky overhead and at the horizon (GameSettings), so the haze matches the sky
        TEXTURE3D(_Paint); SAMPLER(sampler_Paint);
        float4 _PaintMin, _PaintSize;
        TEXTURE3D(_Tough); SAMPLER(sampler_Tough);
        float4 _ToughMin, _ToughSize;
        float _ToughOn;
        TEXTURE2D(_HL_Blood); SAMPLER(sampler_HL_Blood);
        float4 _HL_BloodRect;
        float _HL_BloodOn;
        // Stronger: his blood is the hardening fluid (grey to black), not red
        float _HL_FluidOn;
        float4 _HL_FluidA, _HL_FluidB;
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

        // where a corner of the part ends up: puffed out (Rubber Titan), then bent along the curve (Elastic)
        struct Shaped { float3 wpos; float3 wn; float3 opos; };
        // tree: from the mesh's second uv (x the height its crown sways from, y 1 = a tree), so trees share one
        // material and need no settings of their own
        Shaped Shape (float3 vtx, float3 nrm, float2 tree)
        {
            Shaped s;
            vtx += nrm * _Inflate;   // Rubber Titan: he balloons out
            s.opos = vtx;
            s.wpos = TransformObjectToWorld(vtx);
            s.wn = TransformObjectToWorldNormal(nrm);
            if (_Sway > 0.5 && _Sway < 1.5 && _HL_Plain < 0.5)
            {
                // grass in the wind: the whole tuft tilts from its base (each corner moved by how high up it is, so it
                // leans rather than stretches), with slow gusts rolling across the land as waves and a little flutter
                float3 root = TransformObjectToWorld(float3(0, 0, 0));
                float up = max(0.0, s.wpos.y - root.y);   // (metres above the tuft's base)
                float t = _Time.y;
                float gust = 0.5 + 0.5 * sin(dot(root.xz, float2(0.11, 0.07)) - t * 1.3);
                float flutter = sin(t * 3.1 + root.x * 1.7 + root.z * 1.3) * 0.25 + sin(t * 5.3 + root.z * 2.9) * 0.1;
                float lean = 0.06 + gust * gust * 0.22 + flutter * 0.12;   // (how far the top goes per metre up)
                s.wpos.xz += normalize(float2(0.8, 0.45)) * lean * up;
                // and pressed aside round anyone walking through it: the tuft (by its base, not each corner) tilts away
                // from them and squats down a little; never more than a lean
                float2 bend = 0;
                float press = 0;
                for (int p = 0; p < 6; p++)
                {
                    if ((float)p >= _HL_PushN) break;
                    float4 ps = _HL_Push[p];
                    float2 away = root.xz - ps.xz;
                    float dl = length(away);
                    float near = saturate(1.0 - dl / ps.w) * saturate(1.0 - abs(root.y - ps.y) / 1.2);
                    near = near * near * (3.0 - 2.0 * near);
                    bend += (dl > 1e-3 ? away / dl : float2(1, 0)) * near;
                    press = max(press, near);
                }
                float bl = length(bend);
                if (bl > 1.0) bend /= bl;
                s.wpos.xz += bend * up * 0.9;
                s.wpos.y -= up * press * 0.45;
            }
            else if ((_Sway > 1.5 || (_Ground > 0.5 && tree.y > 0.5)) && _HL_Plain < 0.5)
            {
                float swayBase = _Sway > 1.5 ? _SwayBase : tree.x;
                // a tree's crown in the wind: the trunk stays put at the bottom, the top leans with slow gusts and the
                // leaves flutter. (Moved by where each corner is in the world, so corners that meet stay together.)
                float t = _Time.y;
                float k = saturate((s.wpos.y - swayBase) / 4.0); k *= k;
                float gust = 0.5 + 0.5 * sin(dot(s.wpos.xz, float2(0.045, 0.03)) - t * 0.8);
                float rock = sin(t * 1.25 + swayBase * 2.7 + s.wpos.x * 0.05) * 0.5 + 0.5;
                float2 wind = normalize(float2(0.8, 0.45));
                s.wpos.xz += wind * k * (0.04 + 0.12 * gust * gust) * (0.6 + 0.4 * rock);
                float flutter = sin(t * 4.3 + dot(s.wpos, float3(2.3, 1.9, 2.7))) * 0.5 + sin(t * 6.9 + dot(s.wpos, float3(-3.1, 2.2, 1.7))) * 0.5;
                s.wpos += float3(wind.x, 0.4, wind.y) * flutter * k * 0.025;
            }
            if (_Bend > 0.5)
            {
                // Elastic: same shape, laid along the curve: stretched lengthwise, a little thinner across
                float3 d = vtx - _BendA.xyz;
                float along = dot(d, _BendAx.xyz);
                float tc = saturate(along / max(_BendAx.w, 1e-4));
                float f = tc * 8.0; int i0 = min((int)f, 7); float fr = f - i0;
                float3 P = lerp(_BendP[i0].xyz, _BendP[i0 + 1].xyz, fr);
                float3 T = normalize(lerp(_BendT[i0].xyz, _BendT[i0 + 1].xyz, fr));
                float3 R = lerp(_BendR[i0].xyz, _BendR[i0 + 1].xyz, fr);
                R = normalize(R - T * dot(R, T)); float3 U = cross(T, R);
                float3 across = d - _BendAx.xyz * along;
                float beyond = along - tc * _BendAx.w;               // the rounded ends past the bone stay their size
                s.wpos = P + (R * dot(across, _BendE1.xyz) + U * dot(across, _BendE2.xyz)) * _BendG.x + T * beyond * _BendG.y;
                s.wn = normalize(R * dot(nrm, _BendE1.xyz) + U * dot(nrm, _BendE2.xyz) + T * dot(nrm, _BendAx.xyz));
            }
            return s;
        }
        // a lost limb dissolving away, speck by speck
        void Dissolve (float3 opos) { if (_Dissolve > 0) clip(hash(floor(opos * 150.0)) - _Dissolve); }
        // leaves (faces of the world's voxel objects with alpha 0.5, VoxelWorld): see-through in little square holes,
        // like Minecraft's, four to a cube's side; the leaves inside show through them
        void LeafCut (float3 opos, float3 onrm, float a)
        {
            if (_Ground > 0.5 && abs(a - 0.5) < 0.1) clip(hash(floor(opos * 20.0 - onrm * 0.25) + 17.3) - 0.36);
        }
        // the far land (VoxelHorizon): not drawn where the real ground is made, round the camera
        void FarCut (float3 wpos) { if (_FarClip > 0) clip(length(wpos.xz - _WorldSpaceCameraPos.xz) - _FarClip); }
        ENDHLSL

        // ---- what you see
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Matter.hlsl"

            // the sun's shadow here (1 lit, 0 in shadow), fading out at the edge of the shadow distance
            float SunShadow (float3 wpos)
            {
            #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                float s = MainLightRealtimeShadow(TransformWorldToShadowCoord(wpos));
                return lerp(s, 1.0, GetMainLightShadowFade(wpos));
            #else
                return 1.0;
            #endif
            }
            // ambient occlusion from the screen (when it's on): how much of the sky fill and of the sun gets into a spot
            void Occlusion (float4 screenPos, inout float indirect, inout float direct)
            {
            #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(screenPos));
                indirect = ao.indirectAmbientOcclusion; direct = ao.directAmbientOcclusion;
            #endif
            }

            // what the air between the eye and a point adds: the low mist lying in the valleys and over the water (thick
            // at dawn and dusk), and the sun's rays: the shadow map looked up at a few points along the way, so the air
            // in the sun glows (most when looking toward it) and the shade of trees cuts it into shafts
            float3 Air (float3 lit, float3 wpos, float4 spos, float3 L)
            {
                float3 toP = wpos - _WorldSpaceCameraPos;
                float dist = length(toP);
                float3 dir = toP / max(dist, 1e-3);
                float toSun = saturate(dot(dir, L));
                if (_HL_Mist.x > 0.001)
                {
                    // how much of the way there runs through it: by how far under the mist's top the point and the eye are
                    float hp = saturate((_HL_Mist.y - wpos.y) / 6.0), he = saturate((_HL_Mist.y - _WorldSpaceCameraPos.y) / 6.0);
                    float drift = 0.65 + 0.7 * vnoise(float3(wpos.xz * 0.035 + _Time.y * float2(0.025, 0.01), 2.0));
                    float m = (hp * 0.8 + he * 0.2) * drift * _HL_Mist.x * (1.0 - exp(-dist / 45.0));
                    float3 mistCol = lerp(_HL_SkyHor.rgb, _HL_SkyTop.rgb, 0.15) * 0.92 + _HL_Col.rgb * (0.08 + 0.35 * pow(toSun, 5.0));
                    lit = lerp(lit, mistCol, saturate(m) * 0.85);
                }
            #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                // (only looking toward the sun, where they show: everywhere else it's skipped entirely; and one plain look
                // at the shadow map per point, not the soft filter, which cost several times as much)
                if (_HL_Rays.x > 0.001 && toSun > 0.55)
                {
                    float len = min(dist, _HL_Rays.y);
                    int steps = (int)_HL_Rays.z;
                    float jit = frac(52.9829189 * frac(dot(spos.xy, float2(0.06711056, 0.00583715))) + _Time.y * 7.31);
                    float inSun = 0;
                    for (int k = 0; k < 8; k++)
                    {
                        if (k >= steps) break;
                        float3 q = _WorldSpaceCameraPos + dir * len * ((k + jit) / steps);
                        float3 sc = TransformWorldToShadowCoord(q).xyz;
                        inSun += (sc.z <= 0.0 || sc.z >= 1.0) ? 1.0 : SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, sc);
                    }
                    inSun /= max(steps, 1);
                    float phase = pow(toSun, 8.0) * 1.2 + pow(toSun, 40.0) * 1.5;
                    float glow = inSun * phase * (len / _HL_Rays.y) * _HL_Rays.x;
                    lit += _HL_Col.rgb * float3(1.0, 0.9, 0.72) * glow * 0.22;
                }
            #endif
                return lit;
            }

            // muscle fibres: fine streaks running along the muscle (dir), with the odd darker bundle between them
            float Fibres (float3 p, float3 dir)
            {
                float3 q = p - dir * dot(p, dir);
                float fine = vnoise(q * 520.0), bundle = vnoise(q * 160.0);
                return 0.82 + 0.22 * fine + 0.16 * (bundle - 0.5) - 0.12 * smoothstep(0.78, 0.95, bundle);
            }

            // (normal.w and uv2: what a cube is made of, Matter.M, for the ground's look: the ground's own chunks keep it
            // in the normal's spare 4th byte, voxel objects in uv2 with where the block sits in the object)
            struct appdata { float4 vertex : POSITION; float4 normal : NORMAL; float4 color : COLOR; float2 uv : TEXCOORD0; float3 fib : TEXCOORD1; float4 uv2 : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; float3 wn : TEXCOORD1; float4 col : TEXCOORD2; float3 opos : TEXCOORD3; float2 dmg : TEXCOORD4; float3 fib : TEXCOORD5; float3 onrm : TEXCOORD6; nointerpolation float4 mat : TEXCOORD7; UNITY_VERTEX_INPUT_INSTANCE_ID };

            v2f vert (appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                Shaped s = Shape(v.vertex.xyz, v.normal.xyz, v.fib.xy);
                o.wpos = s.wpos;
                o.pos = TransformWorldToHClip(s.wpos);
                o.wn = s.wn;
                o.col = v.color;
                o.opos = s.opos;
                o.dmg = v.uv;
                o.fib = v.fib;
                o.onrm = v.normal.xyz;
                // (a voxel object's: 100 + its material, in its own space; uv2 of 200 + a material: one drawn in the world's
                // space, like the arena's floor; the ground's from the normal's 4th byte, 1 on meshes without one)
                o.mat = v.uv2.x > 199.5 ? float4(v.uv2.x - 200.0, 0, 0, 0)
                      : v.uv2.x > 0.5 ? float4(v.uv2.x + 100.0, v.uv2.yzw)
                      : float4(v.normal.w < 0.99 ? round(v.normal.w * 127.0) : 0.0, 0, 0, 0);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                Dissolve(i.opos);
                FarCut(i.wpos);
                LeafCut(i.opos, i.onrm, i.col.a);
                float4 tint = UNITY_ACCESS_INSTANCED_PROP(Props, _Tint), baseCol = UNITY_ACCESS_INSTANCED_PROP(Props, _Base);
                float3 N = normalize(i.wn);
                float3 L = normalize(_HL_Dir.xyz + float3(0, 1e-4, 0));
                float3 V = normalize(_WorldSpaceCameraPos - i.wpos);
                float n = hash(floor(i.opos * 90.0));
                float3 albedo; float skinAmt = 0, wet = 0, matGloss = 0;

                if (_BoneMat > 0.5)
                {
                    // bone (Bone Blades): white to light grey from the vertex colour, mottled, fine growth lines running
                    // along it (fib = which way), tiny pores, darker in the creases (alpha = how open a spot is)
                    float3 d = length(i.fib) > 0.5 ? normalize(i.fib) : float3(0, 1, 0);
                    float along = dot(i.opos, d);
                    float3 acr = i.opos - d * along;
                    float lines = vnoise(acr * 150.0 + d * along * 8.0);
                    float pores = smoothstep(0.74, 0.92, vnoise(i.opos * 280.0));
                    float mott = vnoise(i.opos * 28.0);
                    albedo = i.col.rgb * baseCol.rgb * (0.9 + 0.14 * mott);
                    albedo *= (1.0 - 0.09 * smoothstep(0.55, 0.85, lines)) * (1.0 - 0.16 * pores);
                    albedo *= lerp(0.5, 1.0, saturate(i.col.a));
                    wet = 0.2;
                }
                else if (_Goo > 0.5)
                {
                    // goo (a lost limb melting away): one glossy colour, lumpy
                    albedo = tint.rgb * (0.85 + 0.3 * vnoise(i.wpos * 60.0));
                    wet = 1.2;
                }
                else if (_Weapon > 0.5)
                {
                    // weapons: the model's own colours; metal (alpha below 0.75) gets brushed streaks along the blade
                    // (its own y) and shines, the rest (wood, grip wrap, paint) stays matte
                    float metalW = i.col.a < 0.75 ? 1.0 : 0.0;
                    float brushedW = 0.9 + 0.2 * vnoise(float3(i.opos.x * 300.0, i.opos.y * 6.0, i.opos.z * 300.0));
                    albedo = i.col.rgb * lerp(0.95 + 0.1 * vnoise(i.opos * 60.0), brushedW, metalW);
                    wet = metalW * 1.6;
                    if (_Sway > 0.5 && _Sway < 1.5 && _HL_Plain < 0.5)
                    {
                        // the grass: richer green, like the ground under it
                        float lumG = dot(albedo, float3(0.299, 0.587, 0.114));
                        albedo = max(0.0, lerp(lumG.xxx, albedo, 1.1)) * 1.04;   // (a shade lighter than the ground under it, like real tufts)
                        if (_GrassTint.a > 0.5) albedo *= _GrassTint.rgb;        // (the biome's tint: golden savanna, olive tundra...)
                        albedo.r *= 0.94;
                    }
                }
                else if (_Prop > 0.5)
                {
                    // wood: grain running along the piece's length (its own x), a few darker streaks, matte
                    // merged crates keep each plank's own coordinates in fib, so the grain still runs along every plank
                    float3 q = dot(i.fib, i.fib) > 0.01 ? i.fib : i.opos;
                    float grain = vnoise(float3(q.x * 3.0, q.y * 45.0, q.z * 45.0));
                    float streak = vnoise(float3(q.x * 1.5, q.y * 9.0, q.z * 9.0) + 11.0);
                    albedo = baseCol.rgb * i.col.rgb * (0.86 + 0.2 * grain) * (1.0 - 0.18 * smoothstep(0.6, 0.9, streak));
                    wet = 0;
                }
                else if (_Layer > 0.5)
                {
                    // one of his inner layers (F3): the colour of what it is, alpha = how wet it shines, plus his blood
                    albedo = i.col.rgb * (0.92 + 0.16 * vnoise(i.opos * 140.0));
                    float fl = length(i.fib);
                    if (fl > 0.5) albedo *= Fibres(i.opos, i.fib / fl);
                    wet = i.col.a;
                    float bl = SAMPLE_TEXTURE3D(_Paint, sampler_Paint, (i.opos - _PaintMin.xyz) / max(_PaintSize.xyz, 1e-4)).r;
                    float bb = smoothstep(0.18, 0.34, bl + (vnoise(i.opos * 220.0) - 0.5) * 0.14) * (wet < 0.2 ? 0.4 : 1.0);
                    albedo = lerp(albedo, _HL_FluidOn > 0.5 ? _HL_FluidB.rgb : float3(0.32, 0.01, 0.015), bb * 0.9);
                    wet = max(wet, bb);
                }
                else if (_Decal > 0.5)
                {
                    albedo = i.col.rgb * tint.rgb;
                    wet = 0.6;
                }
                else if (_Ground > 0.5)
                {
                    float2 c = floor(i.wpos.xz);
                    float check = frac((c.x + c.y) * 0.5) * 2.0;
                    albedo = baseCol.rgb * i.col.rgb * (0.93 + 0.07 * check) * (0.97 + 0.06 * hash(floor(i.wpos * 6.0)));
                    if (_HL_City > 0.5)
                    {
                        // the city: a real surface, no tiles. Broad soft weathering over metres, and a fine grain like
                        // concrete or asphalt (it fades with distance so it never shimmers)
                        albedo = baseCol.rgb * i.col.rgb;
                        if (_HL_Plain < 0.5)
                        {
                            float wear = vnoise(i.wpos * 0.11) * 0.6 + vnoise(i.wpos * 0.43 + 7.0) * 0.4;
                            float closeBy = saturate(1.0 - length(i.wpos - _WorldSpaceCameraPos) / 40.0);
                            float grain = (vnoise(i.wpos * 9.0) - 0.5) * 0.07 * closeBy;
                            albedo *= (0.93 + 0.1 * wear) * (1.0 + grain);
                        }
                    }
                    else if (_HL_Plain < 0.5)
                    {
                        // every 20 cm cube a shade of its own (the cell is found a hair inside the face, so a face
                        // reads as its own cube), and broad soft patches across the land so big areas never look flat
                        float hc = hash(floor(i.wpos * 5.0 - N * 0.02) + 3.1);
                        float blotch = vnoise(i.wpos * 0.08) * 0.6 + vnoise(i.wpos * 0.31 + 5.0) * 0.4;
                        albedo *= (0.94 + 0.12 * hc) * (0.9 + 0.2 * blotch);
                        // the little outline where cubes meet on a face (only the two directions across it)
                        float3 fc = frac(i.wpos * 5.0), de = min(fc, 1.0 - fc), an = abs(N);
                        float ce = an.x > 0.5 ? min(de.y, de.z) : (an.y > 0.5 ? min(de.x, de.z) : min(de.x, de.y));
                        albedo *= 0.9 + 0.1 * smoothstep(0.0, 0.08, ce);
                        albedo *= 1.0 + 0.06 * saturate(N.y);   // tops catch a little more light
                        // richer colour: grass greener, earth browner, nothing washed out
                        float lum = dot(albedo, float3(0.299, 0.587, 0.114));
                        albedo = max(0.0, lerp(lum.xxx, albedo, 1.12)) * 0.92;
                        // green a touch less yellow
                        albedo.r *= 1.0 - 0.08 * saturate((albedo.g - max(albedo.r, albedo.b)) * 6.0);
                    }
                    // what it's made of (Matter.hlsl): brick, concrete, asphalt, wood, metal, soil, grass, rock...
                    // (on a voxel object in its own space, so the pattern moves with a loose piece)
                    if (_HL_Plain < 0.5 && i.mat.x > 0.5)
                    {
                        bool obj = i.mat.x > 99.5;
                        int mid = (int)round(obj ? i.mat.x - 100.0 : i.mat.x);
                        float3 mp = obj ? i.opos + i.mat.yzw : i.wpos, mn = obj ? normalize(i.onrm) : N;
                        albedo = MatterLook(albedo, mid, mp, mn, V, length(i.wpos - _WorldSpaceCameraPos), matGloss);
                    }
                    // blood painted on the ground: thin smears go brown-red, puddles go deep and glossy
                    if (_HL_BloodOn > 0.5)
                    {
                        float2 buv = (i.wpos.xz - _HL_BloodRect.xy) / _HL_BloodRect.zw;
                        float4 bm = SAMPLE_TEXTURE2D(_HL_Blood, sampler_HL_Blood, buv);
                        float amt = (buv.x > 0 && buv.y > 0 && buv.x < 1 && buv.y < 1) ? bm.r : 0;
                        amt *= saturate(N.y * 3.0 - 1.5);   // only on floors and tops, not down the walls
                        float cover = smoothstep(0.08, 0.3, amt);
                        float3 bcol = _HL_FluidOn > 0.5 ? lerp(_HL_FluidA.rgb, _HL_FluidB.rgb, saturate(amt * 1.4))
                                                        : lerp(float3(0.44, 0.02, 0.025), float3(0.2, 0.006, 0.01), saturate(amt * 1.4));
                        albedo = lerp(albedo, bcol, cover);
                        wet = cover * (0.6 + 0.4 * saturate(amt * 1.5));   // (blood on the ground is wet even where it's thin)
                    }
                }
                else
                {
                    // vertex colour: what this spot is made of. alpha 1 = skin, otherwise the exposed layer underneath
                    // (fat, muscle, bone, marrow, organs) from the solid body
                    float sk = i.col.a;
                    float3 skin = _Skin.rgb * (1 + (n - 0.5) * 0.07 * (1 - _Dark * 0.6));
                    // exposed inside: the layer's own colour, glistening and stained dark with blood
                    float3 tissue = i.col.rgb * (0.8 + 0.4 * vnoise(i.opos * 85.0));
                    float fl = length(i.fib);
                    if (fl > 0.5) tissue *= Fibres(i.opos, i.fib / fl);
                    tissue = lerp(tissue, tissue * float3(0.7, 0.35, 0.35), 0.35 * (1 - i.col.a));
                    albedo = lerp(tissue, skin, sk);
                    skinAmt = sk;
                    // bruise: darker and a touch purple, relative to the skin underneath
                    float2 pnt = SAMPLE_TEXTURE3D(_Paint, sampler_Paint, (i.opos - _PaintMin.xyz) / max(_PaintSize.xyz, 1e-4)).rg;
                    // toughened by regeneration: the skin gets darker the tougher it is (2x is about a quarter darker)
                    float armour = 0;
                    if (_ToughOn > 0.5)
                    {
                        // regeneration armour, by the Stronger level it hardened at (the same palette as his blood, see
                        // HumanPowers.FluidColour): 0.25 cement, 0.5 dark cement, 0.75 obsidian, 1 Primal (darker, shinier)
                        float tg = saturate(SAMPLE_TEXTURE3D(_Tough, sampler_Tough, (i.opos - _ToughMin.xyz) / max(_ToughSize.xyz, 1e-4)).r);
                        // healed spots show the armour colour whatever layer the healed surface came from (skin, or
                        // muscle that grew back): only toughened spots have a value here, open wounds have none
                        armour = smoothstep(0.03, 0.15, tg);
                        float grit = vnoise(i.opos * 160.0), pit = vnoise(i.opos * 45.0 + 7.0);
                        float3 c1 = float3(0.62, 0.62, 0.6), c2 = float3(0.32, 0.32, 0.31), c3 = float3(0.07, 0.07, 0.085), c4 = float3(0.025, 0.025, 0.032);
                        float3 stone = tg <= 0.5 ? lerp(c1, c2, saturate((tg - 0.25) * 4.0)) : tg <= 0.75 ? lerp(c2, c3, (tg - 0.5) * 4.0) : lerp(c3, c4, (tg - 0.75) * 4.0);
                        float glass = smoothstep(0.55, 0.75, tg), primal = smoothstep(0.85, 1.0, tg);
                        stone *= lerp(0.85 + 0.27 * grit, 0.95 + 0.1 * grit, glass);                 // cement is gritty, obsidian smooth
                        stone *= 1.0 - 0.12 * smoothstep(0.65, 0.8, pit) * (1.0 - glass);            // and pitted
                        albedo = lerp(albedo, stone, armour);
                        skinAmt *= 1 - armour;                                  // stone doesn't glow like skin
                        wet = (glass * 1.0 + primal * 1.6) * armour;   // obsidian shines, Primal most
                    }
                    float bz = smoothstep(0.05, 0.6, pnt.y);
                    albedo = lerp(albedo, albedo * lerp(float3(0.62, 0.42, 0.5), float3(0.75, 0.62, 0.68), _Dark), bz * sk * 0.85);
                    float f = 0;
                    // blood painted on him: a crisp, slightly ragged edge like drawn paint
                    float b = smoothstep(0.18, 0.34, pnt.x + (vnoise(i.opos * 220.0) - 0.5) * 0.14);
                    // thin blood is bright red, where it's pooled thick it's nearly black-red
                    float3 bloodThin = _HL_FluidOn > 0.5 ? _HL_FluidA.rgb : float3(0.42, 0.012, 0.02), bloodThick = _HL_FluidOn > 0.5 ? _HL_FluidB.rgb : float3(0.16, 0.0, 0.008);
                    float3 blood = lerp(bloodThin, bloodThick, saturate((pnt.x - 0.3) * 1.6)) * (0.85 + 0.3 * vnoise(i.opos * 60.0));
                    albedo = lerp(albedo, blood, b * 0.97);
                    skinAmt *= 1 - b;
                    wet = max(wet, b * 1.3 + f * 0.5 + (1 - sk) * 1.0);
                }

                float ndl = dot(N, L);
                float wrap = 0.4;
                float diff = saturate((ndl + wrap) / (1 + wrap));
                diff = diff * diff * (3 - 2 * diff);
                // the sun's shadows (URP's shadow map) and the ambient occlusion (darker in the gaps and corners)
                float sh = SunShadow(i.wpos);
                if (_HL_Plain < 0.5)
                {
                    // the shadows of clouds drifting over the land (and him): big soft patches moving with the wind
                    float2 cp = i.wpos.xz * 0.03 + _Time.y * float2(0.08, 0.032);
                    float cn = vnoise(float3(cp, 0.0)) * 0.65 + vnoise(float3(cp * 2.3, 1.7)) * 0.35;
                    sh *= 1.0 - 0.42 * smoothstep(0.5, 0.68, cn);
                }
                float aoInd = 1, aoDir = 1;
                Occlusion(i.pos, aoInd, aoDir);
                diff *= sh * aoDir;

                float3 amb = lerp(_HL_Gnd.rgb, _HL_Sky.rgb, N.y * 0.5 + 0.5) * aoInd;
                // shade keeps the hue of the skin, just deeper, so dark skin stays dark brown
                float3 shadeTint = lerp(float3(0.58, 0.50, 0.52), float3(0.62, 0.58, 0.58), _Dark);
                float3 lit = albedo * (_HL_Col.rgb * diff + amb * shadeTint * 1.25);

                // warm glow just inside the shadow line, like light passing through skin
                float glow = exp(-ndl * ndl * 14.0) * 0.16 * skinAmt * (1 - _Dark * 0.55) * sh;
                lit += albedo * _HL_Col.rgb * glow * float3(1.0, 0.45, 0.32);

                // bounce light from the ground onto his underside
                lit += albedo * _HL_Gnd.rgb * saturate(-N.y) * 0.25 * (1 - _Ground);

                // edge darkening instead of an outline
                float edge = 1 - saturate(dot(N, V));
                lit *= 1 - 0.3 * edge * edge * (1 - _Ground);

                // wet shine on blood and flesh only
                float3 H = normalize(L + V);
                lit += (_HL_Col.rgb * pow(saturate(dot(N, H)), 70.0) * wet * 0.55 + _HL_Col.rgb * pow(saturate(dot(N, H)), 12.0) * wet * 0.06) * sh;
                lit += MatterShine(matGloss, N, L, V, _HL_Col.rgb, sh);   // (metal, tile, wet mud: their shine)
                // blood on the ground: wet, so it mirrors the sky (most looking along it), like a real puddle
                if (_Ground > 0.5 && wet > 0.01)
                {
                    float3 Rb = reflect(-V, N);
                    float frb = 0.04 + 0.96 * pow(1.0 - saturate(dot(N, V)), 5.0);
                    float3 envb = lerp(_HL_Gnd.rgb * 0.25, _HL_Sky.rgb * 1.1, smoothstep(-0.1, 0.4, Rb.y));
                    lit = lerp(lit, envb, saturate(frb * wet) * 0.7);
                }
                // weapon metal: the sky and floor round it reflected, split at the horizon
                if (_Weapon > 0.5 && i.col.a < 0.75)
                {
                    float3 Rw = reflect(-V, N);
                    lit += lerp(_HL_Gnd.rgb * 0.15, _HL_Sky.rgb * 0.8, smoothstep(-0.12, 0.3, Rw.y)) * (0.35 + albedo);
                }

                // powers: a material over him (lit like the rest of him) and a glow on top
                if (_FxCol.a > 0.001)
                {
                    float3 fxLit = _FxCol.rgb * (_HL_Col.rgb * diff + amb * 1.1) * (1 - 0.3 * edge * edge);
                    fxLit += _HL_Col.rgb * pow(saturate(dot(N, H)), 40.0) * 0.35 * _FxCol.a * saturate(1 - _FxCol.r * 0.5);
                    // metal (_FxGlow.a = how metallic): reflects the sky and ground round it, with a tight bright highlight
                    float metal = saturate(_FxGlow.a);
                    if (metal > 0.001)
                    {
                        // dark polished steel: almost no colour of its own, it shows what's round it. Reflections split
                        // hard at the horizon (dark floor below, bright sky above), with a few big soft bright patches
                        // (like the lights in a studio), fine brushed streaks along the limb, and a sharp hot highlight.
                        float3 Rf = reflect(-V, N);
                        float horizon = smoothstep(-0.12, 0.3, Rf.y);
                        float3 env = lerp(_HL_Gnd.rgb * 0.12, _HL_Sky.rgb * 1.5, horizon);
                        float3 k1 = normalize(float3(0.45, 0.55, 0.5)), k2 = normalize(float3(-0.6, 0.35, 0.45)), k3 = normalize(float3(0.1, 0.25, -0.9));
                        float soft = pow(saturate(dot(Rf, k1)), 10.0) * 1.3 + pow(saturate(dot(Rf, k2)), 8.0) * 0.7 + pow(saturate(dot(Rf, k3)), 6.0) * 0.35;
                        float brushed = 0.82 + 0.36 * vnoise(float3(i.opos.x * 8.0, i.opos.y * 260.0, i.opos.z * 8.0));
                        float3 steel = _FxCol.rgb * (env + soft * _HL_Col.rgb) * brushed;
                        steel += _FxCol.rgb * diff * 0.12;                                                   // a little light of its own
                        steel += _HL_Col.rgb * (pow(saturate(dot(N, H)), 140.0) * 3.0 + pow(saturate(dot(N, H)), 30.0) * 0.35) * metal;
                        steel *= 1.0 - 0.35 * edge * edge * (1 - horizon);                                    // darker round the edges, like the ball
                        fxLit = lerp(fxLit, steel, metal);
                    }
                    lit = lerp(lit, fxLit, saturate(_FxCol.a));
                }
                lit += _FxGlow.rgb * (0.6 + 0.4 * edge);
                // the world's glowing cubes (alpha 0.8: the crystals deep in the caves), lit from within
                if (_Ground > 0.5 && i.col.a > 0.7 && i.col.a < 0.9) lit += albedo * (1.3 + 0.3 * sin(_Time.y * 1.7 + dot(i.wpos, float3(0.7, 1.3, 0.9))));

                if (_HL_Plain < 0.5)
                {
                    // cool sky light in the shade, warm sun in the light: shadows pick up the blue of the sky
                    lit += albedo * _HL_Sky.rgb * (1.0 - sh) * saturate(ndl + 0.3) * 0.06 * aoInd;
                    // a soft sheen of sky on the world's faces seen edge on
                    lit += _HL_Sky.rgb * pow(edge, 4.0) * 0.12 * aoInd * _Ground;
                    // on him (and everything not the world): a soft rim of sky light round his shaded edges, so he
                    // stands out from what's behind him
                    lit += (albedo * 0.6 + 0.12) * _HL_Sky.rgb * pow(edge, 3.0) * saturate(0.6 - ndl * 0.6) * 0.35 * aoInd * (1.0 - _Ground);
                }

                // distance haze (the open world): far things fade into the sky, so the edge of the world never shows
                if (_HL_Fog.a > 0)
                {
                    float3 toP = i.wpos - _WorldSpaceCameraPos;
                    float dist = length(toP);
                    float fd = dist * _HL_Fog.a;
                    if (_HL_Plain < 0.5)
                    {
                        // clear and full of colour near and in the middle distance: the haze only really comes in
                        // toward the edge of what's made (fd is about 1.75 there), where it hides it completely
                        float f = fd / 1.75;
                        // thicker low down in the valleys, thinner up high
                        f *= 1.0 + 0.15 * saturate(-toP.y / 30.0) - 0.15 * saturate(toP.y / 40.0);
                        // further things turn a little bluer first (the air between), not whiter
                        lit = lerp(lit, lit * float3(0.84, 0.94, 1.1) + _HL_Fog.rgb * 0.04, saturate(f * 1.4) * 0.45);
                        // the haze is the colour of the sky right behind the thing (worked out the same way as the
                        // sky shader), so a far hill fades into exactly the sky around it: no pale wall at the horizon
                        float3 dir = toP / max(dist, 1e-3);
                        float3 fogCol = _HL_SkyTop.a > 0 ? lerp(_HL_SkyHor.rgb, _HL_SkyTop.rgb, pow(saturate(dir.y), 0.5)) : _HL_Fog.rgb;
                        // toward the sun the haze is a touch warmer with its light (the sky does the same at the horizon)
                        float toSun = saturate(dot(dir, L));
                        float low = 1.0 - saturate(abs(dir.y) * 3.0);
                        // (the sun's direction for the glow, the same as the sky's: at night the light is the moon's and the sun's down)
                        float3 Ls = normalize((_HL_SunDir.w > 0.5 ? _HL_SunDir.xyz : _HL_Dir.xyz) + float3(0, 1e-4, 0));
                        float sunUp = saturate(Ls.y * 12.0 + 0.6);
                        toSun = saturate(dot(dir, Ls));
                        fogCol = lerp(fogCol, fogCol * 0.8 + _HL_Col.rgb * float3(1.0, 0.86, 0.62) * 0.3, pow(toSun, 6.0) * 0.6 * low * sunUp);
                        lit = lerp(lit, fogCol, 1.0 - exp(-4.0 * f * f * f * f));
                    }
                    else lit = lerp(lit, _HL_Fog.rgb, 1 - exp(-fd * fd));
                }
                if (_HL_Plain < 0.5) lit = Air(lit, i.wpos, i.pos, L);
                return float4(lit, 1);
            }
            ENDHLSL
        }

        // ---- the shape the sun's shadows are made from
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;   // (URP fills these in for the light being drawn)
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; float3 fib : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 opos : TEXCOORD0; float4 leaf : TEXCOORD1; };
            v2f vert (appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                Shaped s = Shape(v.vertex.xyz, v.normal, v.fib.xy);
                o.leaf = float4(v.normal, v.color.a);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 toLight = normalize(_LightPosition - s.wpos);
            #else
                float3 toLight = _LightDirection;
            #endif
                // pushed back a little along the light and the surface (URP's shadow bias), so faces don't shadow themselves
                o.pos = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(s.wpos, s.wn, toLight)));
                o.opos = s.opos;
                return o;
            }
            half4 frag (v2f i) : SV_Target { Dissolve(i.opos); LeafCut(i.opos, i.leaf.xyz, i.leaf.w); return 0; }
            ENDHLSL
        }

        // ---- how far away each pixel is (the depth texture: ambient occlusion and other screen effects read it)
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; float3 fib : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 opos : TEXCOORD0; float3 wpos : TEXCOORD1; float4 leaf : TEXCOORD2; };
            v2f vert (appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                Shaped s = Shape(v.vertex.xyz, v.normal, v.fib.xy);
                o.pos = TransformWorldToHClip(s.wpos);
                o.opos = s.opos; o.wpos = s.wpos; o.leaf = float4(v.normal, v.color.a);
                return o;
            }
            half frag (v2f i) : SV_Target { Dissolve(i.opos); FarCut(i.wpos); LeafCut(i.opos, i.leaf.xyz, i.leaf.w); return i.pos.z; }
            ENDHLSL
        }

        // ---- depth and which way each pixel faces (what the ambient occlusion works from)
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; float3 fib : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 wn : TEXCOORD0; float3 opos : TEXCOORD1; float3 wpos : TEXCOORD2; float4 leaf : TEXCOORD3; };
            v2f vert (appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                Shaped s = Shape(v.vertex.xyz, v.normal, v.fib.xy);
                o.pos = TransformWorldToHClip(s.wpos);
                o.wn = s.wn;
                o.opos = s.opos; o.wpos = s.wpos; o.leaf = float4(v.normal, v.color.a);
                return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                Dissolve(i.opos); FarCut(i.wpos); LeafCut(i.opos, i.leaf.xyz, i.leaf.w);
                float3 n = normalize(i.wn);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = PackNormalOctQuadEncode(n);
                return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0.0);
            #else
                return half4(n, 0.0);
            #endif
            }
            ENDHLSL
        }

        // ---- how far each pixel moved since the last frame (the temporal anti-aliasing (TAA) lines frames up with it,
        // so a stickman flying past doesn't leave a smear). Drawn by URP only for things that moved.
        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ZWrite On ColorMask RG Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            // (the same includes and matrices URP's own motion vector shader uses)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UnityInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; float3 fib : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float4 now : TEXCOORD0; float4 was : TEXCOORD1; float3 opos : TEXCOORD2; float4 leaf : TEXCOORD3; };
            v2f vert (appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                Shaped s = Shape(v.vertex.xyz, v.normal, v.fib.xy);
                o.pos = TransformWorldToHClip(s.wpos);
                o.now = mul(_NonJitteredViewProjMatrix, float4(s.wpos, 1.0));
                // last frame: where the part's own transform had it (the bend and the puff are taken as they are now)
                float3 prevW = mul(UNITY_PREV_MATRIX_M, float4(s.opos, 1.0)).xyz;
                if (_Bend > 0.5) prevW = s.wpos;
                o.was = mul(_PrevViewProjMatrix, float4(prevW, 1.0));
                o.opos = s.opos; o.leaf = float4(v.normal, v.color.a);
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                Dissolve(i.opos); LeafCut(i.opos, i.leaf.xyz, i.leaf.w);
                return float4(CalcNdcMotionVectorFromCsPositions(i.now, i.was), 0, 0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
