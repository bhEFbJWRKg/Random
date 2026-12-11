// VOXEL TRACE: the city's buildings drawn the way Teardown draws its world. No mesh of faces: each block of 32 cubes a
// side is a 3D texture (one byte a cube, its palette value), drawn as one box, and every pixel of the box follows its
// view ray through the cubes (one cube at a time, like walking a grid) until it hits one. So a building is ready as
// soon as its cubes are copied to the graphics card, and knocking a hole in it only copies that block again.
// Lit exactly like the city's other surfaces (HumanLowPoly's ground in the city): the sun with its shadows, the sky
// fill, the ambient occlusion, the haze. Casts its shadows the same way (the sun's rays through the cubes).
// Glass: up close (nearer than _HL_GlassNear, VoxelWorld.GlassNear) the solid passes look through it and draw what's
// behind plainly, and the "Glass" pass (a second material, drawn after everything solid) draws the pane over it,
// see-through like HumanGlass. Further off a pane is solid: drawn as dark reflecting glass, nothing behind it traced.
// Per block (VoxelWorld sets them): _Vox the cubes, _VoxMin/_VoxMax the box drawn (in cubes), _Pal the colours,
// _VoxInfo x the glass value, y leaves from, z how far the glass is set in from each side (cubes), w 1 with glass.
// Keep it with HumanLowPoly (in Assets/Scripts, or Assets/Resources for a built game).
Shader "Human/VoxelTrace"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Faces drawn (back with the camera inside)", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "VoxelTrace.hlsl"
        ENDHLSL

        // ---- what you see
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull] ZWrite On
            HLSLPROGRAM
            #pragma vertex vertCam
            #pragma fragment frag
            #pragma target 4.5
            #pragma multi_compile_local _ VOX_INSIDE
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Matter.hlsl"

            float SunShadow (float3 wpos)
            {
            #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                float s = MainLightRealtimeShadow(TransformWorldToShadowCoord(wpos));
                return lerp(s, 1.0, GetMainLightShadowFade(wpos));
            #else
                return 1.0;
            #endif
            }
            void Occlusion (float4 screenPos, inout float indirect, inout float direct)
            {
            #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(screenPos));
                indirect = ao.indirectAmbientOcclusion; direct = ao.directAmbientOcclusion;
            #endif
            }
            // the air between the eye and a point: the valley mist and the sun's rays (as HumanLowPoly)
            float3 Air (float3 lit, float3 wpos, float4 spos, float3 L)
            {
                float3 toP = wpos - _WorldSpaceCameraPos;
                float dist = length(toP);
                float3 dir = toP / max(dist, 1e-3);
                float toSun = saturate(dot(dir, L));
                if (_HL_Mist.x > 0.001)
                {
                    float hp = saturate((_HL_Mist.y - wpos.y) / 6.0), he = saturate((_HL_Mist.y - _WorldSpaceCameraPos.y) / 6.0);
                    float drift = 0.65 + 0.7 * vnoise(float3(wpos.xz * 0.035 + _Time.y * float2(0.025, 0.01), 2.0));
                    float m = (hp * 0.8 + he * 0.2) * drift * _HL_Mist.x * (1.0 - exp(-dist / 45.0));
                    float3 mistCol = lerp(_HL_SkyHor.rgb, _HL_SkyTop.rgb, 0.15) * 0.92 + _HL_Col.rgb * (0.08 + 0.35 * pow(toSun, 5.0));
                    lit = lerp(lit, mistCol, saturate(m) * 0.85);
                }
            #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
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

            // a window from further off than _HL_GlassNear: a solid pane (the rooms behind it aren't traced or drawn):
            // dark glass tinted its colour, the sky reflected more the flatter you look, the sun's glint
            float3 Window (int v, float3 N, float3 V, float3 L, float3 wpos)
            {
                float facing = saturate(dot(N, V));
                float fres = 0.08 + 0.92 * pow(1.0 - facing, 5.0);
                float3 R = reflect(-V, N);
                float3 horizon = _HL_Fog.a > 0 ? _HL_Fog.rgb : _HL_Sky.rgb * 1.1;
                float3 sky = lerp(horizon, _HL_Sky.rgb * 1.25, saturate(R.y * 1.5));
                if (R.y < 0) sky = lerp(horizon, horizon * 0.45, saturate(-R.y * 3.0));
                float3 room = Colour(v) * 0.22 * (0.5 + 0.5 * (_HL_Col.rgb * 0.5 + _HL_Sky.rgb * 0.5));   // (the dim room behind it)
                float sh = SunShadow(wpos);
                float glint = _HL_Plain > 0.5 ? 0.0 : pow(saturate(dot(R, L)), 300.0) * 4.0 * sh;
                return lerp(room, sky, saturate(fres + 0.12)) + _HL_Col.rgb * glint;
            }

            float4 frag (v2f i, out float depth : DEPTH_OUT) : SV_Target
            {
                Hit h;
                if (!CamTrace(i, false, h)) discard;
                float3 wpos = TransformObjectToWorld(h.o);
                depth = DepthOf(wpos);
                float3 N = normalize(TransformObjectToWorldNormal(h.n));
                float3 L = normalize(_HL_Dir.xyz + float3(0, 1e-4, 0));
                float3 V = normalize(_WorldSpaceCameraPos - wpos);
                float3 lit;
                if (h.v == (int)_VoxInfo.x && _VoxInfo.w > 0.5) lit = Window(h.v, N, V, L, wpos);
                else if (h.through > 0.5)
                {
                    // seen through a near window: drawn plain (its colour, the sun and the sky; no material, shadows,
                    // occlusion or haze of the air): the glass in front of it softens it anyway
                    float3 albedo = h.broken > 0.5 ? CoreColour(h.v) * 0.92 : Colour(h.v);
                    float3 amb = lerp(_HL_Gnd.rgb, _HL_Sky.rgb, N.y * 0.5 + 0.5);
                    lit = albedo * (_HL_Col.rgb * saturate(dot(N, L)) * 0.6 + amb * 0.75);
                }
                else
                {
                    // the city's surfaces: the cube's colour, broad soft weathering, a fine grain close up
                    // an untouched face shows the cube's finish (paint, stucco, drywall, tile); a face that damage opened shows
                    // its core (block, grout and rebar, studs and insulation, concrete)
                    bool opened = h.broken > 0.5;
                    float3 albedo = opened ? CoreColour(h.v) * 0.92 : Colour(h.v);
                    if (_HL_Plain < 0.5)
                    {
                        float wear = vnoise(wpos * 0.11) * 0.6 + vnoise(wpos * 0.43 + 7.0) * 0.4;
                        float closeBy = saturate(1.0 - length(wpos - _WorldSpaceCameraPos) / 40.0);
                        float grain = (vnoise(wpos * 9.0) - 0.5) * 0.07 * closeBy;
                        albedo *= (0.93 + 0.1 * wear) * (1.0 + grain);
                    }
                    // what it's made of (Matter.hlsl, the palette's second row): brick courses, concrete, tile, wood, metal...
                    float matGloss = 0;
                    if (_HL_Plain < 0.5) albedo = MatterLook(albedo, opened ? CoreMatterOf(h.v) : MatterOf(h.v), wpos, N, V, length(wpos - _WorldSpaceCameraPos), matGloss);

                    float ndl = dot(N, L);
                    float diff = saturate((ndl + 0.4) / 1.4);
                    diff = diff * diff * (3 - 2 * diff);
                    float sh = SunShadow(wpos);
                    if (_HL_Plain < 0.5)
                    {
                        float2 cp = wpos.xz * 0.03 + _Time.y * float2(0.08, 0.032);
                        float cn = vnoise(float3(cp, 0.0)) * 0.65 + vnoise(float3(cp * 2.3, 1.7)) * 0.35;
                        sh *= 1.0 - 0.42 * smoothstep(0.5, 0.68, cn);
                    }
                    float aoInd = 1, aoDir = 1;
                    Occlusion(i.pos, aoInd, aoDir);
                    diff *= sh * aoDir;
                    float3 amb = lerp(_HL_Gnd.rgb, _HL_Sky.rgb, N.y * 0.5 + 0.5) * aoInd;
                    lit = albedo * (_HL_Col.rgb * diff + amb * float3(0.58, 0.50, 0.52) * 1.25);
                    lit += MatterShine(matGloss, N, L, V, _HL_Col.rgb, sh);
                    float edge = 1 - saturate(dot(N, V));
                    if (_HL_Plain < 0.5)
                    {
                        lit += albedo * _HL_Sky.rgb * (1.0 - sh) * saturate(ndl + 0.3) * 0.06 * aoInd;
                        lit += _HL_Sky.rgb * pow(edge, 4.0) * 0.12 * aoInd;
                    }
                }

                // the distance haze (as HumanLowPoly)
                if (_HL_Fog.a > 0)
                {
                    float3 toP = wpos - _WorldSpaceCameraPos;
                    float dist = length(toP);
                    float fd = dist * _HL_Fog.a;
                    if (_HL_Plain < 0.5)
                    {
                        float f = fd / 1.75;
                        f *= 1.0 + 0.15 * saturate(-toP.y / 30.0) - 0.15 * saturate(toP.y / 40.0);
                        lit = lerp(lit, lit * float3(0.84, 0.94, 1.1) + _HL_Fog.rgb * 0.04, saturate(f * 1.4) * 0.45);
                        float3 dir = toP / max(dist, 1e-3);
                        float3 fogCol = _HL_SkyTop.a > 0 ? lerp(_HL_SkyHor.rgb, _HL_SkyTop.rgb, pow(saturate(dir.y), 0.5)) : _HL_Fog.rgb;
                        float low = 1.0 - saturate(abs(dir.y) * 3.0);
                        float3 Ls = normalize((_HL_SunDir.w > 0.5 ? _HL_SunDir.xyz : _HL_Dir.xyz) + float3(0, 1e-4, 0));
                        float sunUp = saturate(Ls.y * 12.0 + 0.6);
                        float toSun = saturate(dot(dir, Ls));
                        fogCol = lerp(fogCol, fogCol * 0.8 + _HL_Col.rgb * float3(1.0, 0.86, 0.62) * 0.3, pow(toSun, 6.0) * 0.6 * low * sunUp);
                        lit = lerp(lit, fogCol, 1.0 - exp(-4.0 * f * f * f * f));
                    }
                    else lit = lerp(lit, _HL_Fog.rgb, 1 - exp(-fd * fd));
                }
                if (_HL_Plain < 0.5 && h.through < 0.5) lit = Air(lit, wpos, i.pos, L);
                return float4(lit, 1);
            }
            ENDHLSL
        }

        // ---- the sun's shadows: the light's rays through the cubes
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;   // (URP fills it in: the way to the light)
            struct v2s { float4 pos : SV_POSITION; float3 opos : TEXCOORD0; };
            v2s vert (appdata v)
            {
                v2s o;
                o.opos = v.vertex.xyz;
                o.pos = TransformObjectToHClip(v.vertex.xyz);
                return o;
            }
            half4 frag (v2s i, out float depth : SV_Depth) : SV_Target
            {
                float3 rd = normalize(TransformWorldToObjectDir(-_LightDirection));
                Hit h;
                if (!March(i.opos / VH - rd * 0.5, rd, false, h)) discard;
                float3 wpos = TransformObjectToWorld(h.o), wn = normalize(TransformObjectToWorldNormal(h.n));
                float4 c = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(wpos, wn, _LightDirection)));
                depth = c.z / c.w;
                return 0;
            }
            ENDHLSL
        }

        // ---- how far away each pixel is (the depth texture: ambient occlusion and other screen effects read it)
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vertCam
            #pragma fragment frag
            #pragma target 4.5
            #pragma multi_compile_local _ VOX_INSIDE
            half frag (v2f i, out float depth : DEPTH_OUT) : SV_Target
            {
                Hit h;
                if (!CamTrace(i, false, h)) discard;
                depth = DepthOf(TransformObjectToWorld(h.o));
                return depth;
            }
            ENDHLSL
        }

        // ---- depth and which way each pixel faces (what the ambient occlusion works from)
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vertCam
            #pragma fragment frag
            #pragma target 4.5
            #pragma multi_compile_local _ VOX_INSIDE
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 frag (v2f i, out float depth : DEPTH_OUT) : SV_Target
            {
                Hit h;
                if (!CamTrace(i, false, h)) discard;
                depth = DepthOf(TransformObjectToWorld(h.o));
                float3 n = normalize(TransformObjectToWorldNormal(h.n));
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = PackNormalOctQuadEncode(n);
                return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0.0);
            #else
                return half4(n, 0.0);
            #endif
            }
            ENDHLSL
        }
    }

    Fallback Off
}
