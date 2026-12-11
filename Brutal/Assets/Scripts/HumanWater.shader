// The lakes and rivers (VoxelTerrain makes the flat surfaces, VoxelHorizon the far ones). Clear and turquoise where
// it's shallow, deep blue-green further out (from how much water the eye looks through, read from the depth texture),
// fading to nothing right at the shore with a thin moving line of foam; the sky reflected off it, more the flatter you
// look across it; small waves rolling across it; the sun (or the moon) glinting off them; the same haze and valley mist
// as the land, so far water melts into the sky the same way.
// Waterfalls (uv.y 1: the hanging sheets VoxelTerrain makes over a cliff): white water streaming down, thinner and
// clearer between the streaks, foaming at the lip. Flowing water over a ledge (uv.y 0.5): fast and foamy.
// Needs the camera's depth texture (GameSettings switches it on). Keep it in Assets/Resources/Shaders.
Shader "Human/Water"
{
    Properties
    {
        _Shallow ("Shallow water", Color) = (0.22, 0.52, 0.50, 1)
        _Deep ("Deep water", Color) = (0.03, 0.14, 0.20, 1)
        _FarClip ("Far water: not drawn this close to the camera (m, 0 off)", Float) = 0
        _NearClip ("Near water: not drawn further than this from the camera (m, 0 off)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float4 _Shallow, _Deep;
            float _FarClip, _NearClip;
            float4 _HL_Dir, _HL_Col, _HL_Sky, _HL_Fog, _HL_SkyTop, _HL_SkyHor, _HL_SunDir, _HL_Mist;
            float _HL_Plain, _HL_Night;

            float h21 (float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float n2 (float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(h21(i), h21(i + float2(1, 0)), f.x), lerp(h21(i + float2(0, 1)), h21(i + float2(1, 1)), f.x), f.y);
            }
            // the slope of the waves here: a few long swells from the wind's side and fine ripples on top
            // fp: how many metres one pixel covers here. A wave smaller than a few pixels fades out (left in, it would
            // shimmer into stripes in the distance)
            float2 Slope (float2 p, float t, float fp)
            {
                float2 g = 0;
                float2 dirs[4] = { float2(0.87, 0.49), float2(0.6, -0.8), float2(-0.3, 0.95), float2(0.98, -0.2) };
                float lens[4] = { 3.1, 1.7, 1.1, 0.6 };
                float amps[4] = { 0.06, 0.045, 0.03, 0.02 };
                [unroll] for (int k = 0; k < 4; k++)
                {
                    float w = 6.2831 / lens[k];
                    float ph = dot(p, dirs[k]) * w - t * sqrt(9.8 * w) * 0.45;
                    g += dirs[k] * cos(ph) * amps[k] * w * saturate(1.0 - fp * 5.0 / lens[k]);
                }
                // ripples: small noise rolling with the wind
                float2 q = p * 2.7 + t * float2(0.35, 0.2);
                float e = 0.05, c = n2(q);
                g += float2(n2(q + float2(e, 0)) - c, n2(q + float2(0, e)) - c) / e * 0.025 * saturate(1.0 - fp * 12.0);
                return g;
            }

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; float4 cs : TEXCOORD1; float3 wn : TEXCOORD2; float2 uv : TEXCOORD3; };
            v2f vert (appdata v)
            {
                v2f o;
                o.wpos = TransformObjectToWorld(v.vertex.xyz);
                o.pos = TransformWorldToHClip(o.wpos);
                o.cs = o.pos;
                o.wn = TransformObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                return o;
            }

            // the haze over a colour, the same as the land's
            float3 Haze (float3 col, float3 wpos, float3 V, float dist)
            {
                if (_HL_Fog.a <= 0) return col;
                float fd = dist * _HL_Fog.a;
                if (_HL_Plain > 0.5) return lerp(col, _HL_Fog.rgb, 1 - exp(-fd * fd));
                float f = fd / 1.75;
                float3 toP = wpos - _WorldSpaceCameraPos;
                f *= 1.0 + 0.15 * saturate(-toP.y / 30.0) - 0.15 * saturate(toP.y / 40.0);
                float3 dir = -V;
                float3 fogCol = _HL_SkyTop.a > 0 ? lerp(_HL_SkyHor.rgb, _HL_SkyTop.rgb, pow(saturate(dir.y), 0.5)) : _HL_Fog.rgb;
                float3 Ls = normalize((_HL_SunDir.w > 0.5 ? _HL_SunDir.xyz : _HL_Dir.xyz) + float3(0, 1e-4, 0));
                float low = 1.0 - saturate(abs(dir.y) * 3.0);
                fogCol = lerp(fogCol, fogCol * 0.8 + _HL_Col.rgb * float3(1.0, 0.86, 0.62) * 0.3, pow(saturate(dot(dir, Ls)), 6.0) * 0.6 * low * saturate(Ls.y * 12.0 + 0.6));
                return lerp(col, fogCol, 1.0 - exp(-4.0 * f * f * f * f));
            }

            // ice (the frozen lands' lakes and rivers, uv.y 0.25): pale and milky blue, cracked into plates, the sky glinting
            // off it, the snow drifted onto it in patches; nearly solid
            float4 Ice (v2f i, float3 V, float dist)
            {
                float2 p = i.wpos.xz;
                // the cracks: where two cells of a jittered grid meet (the edge of the nearest point)
                float2 g = floor(p * 0.45), f = frac(p * 0.45);
                float d1 = 9, d2 = 9;
                for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
                {
                    float2 o = float2(x, y), c = o + float2(h21(g + o), h21(g + o + 17.3)) * 0.8 + 0.1;
                    float d = length(c - f);
                    if (d < d1) { d2 = d1; d1 = d; } else if (d < d2) d2 = d;
                }
                float crack = 1.0 - smoothstep(0.0, 0.06, d2 - d1);
                float snow = smoothstep(0.55, 0.75, n2(p * 0.25) * 0.7 + n2(p * 1.3) * 0.3);
                float3 L = normalize(_HL_Dir.xyz + float3(0, 1e-4, 0));
                float3 lightC = _HL_Sky.rgb * 0.9 + _HL_Col.rgb * saturate(L.y) * 0.8;
                float3 ice = float3(0.62, 0.8, 0.9) * (0.85 + 0.15 * n2(p * 0.8));
                float3 col = lerp(ice, float3(0.93, 0.95, 0.98), snow) * lightC;
                col *= 1.0 - crack * 0.35 * (1.0 - snow);
                float3 R = reflect(-V, float3(0, 1, 0));
                float fres = 0.04 + 0.5 * pow(1.0 - saturate(V.y), 5.0);
                col = lerp(col, lerp(_HL_SkyHor.rgb, _HL_SkyTop.rgb, pow(saturate(R.y), 0.5)), fres * (1.0 - snow));
                float3 H = normalize(L + V);
                col += _HL_Col.rgb * pow(saturate(H.y), 300.0) * 1.5 * (1.0 - snow);
                return float4(Haze(col, i.wpos, V, dist), 0.97);
            }

            // a waterfall's sheet: streaks of white water pouring down, clearer between them, a foaming lip
            float4 Fall (v2f i, float3 V, float dist)
            {
                float t = _Time.y;
                float3 N = normalize(i.wn);
                float across = dot(i.wpos.xz, normalize(float2(-N.z, N.x)));
                float fallen = i.uv.x;
                float speed = 4.0 + sqrt(max(fallen, 0.0)) * 2.5;              // (faster the further it has fallen)
                float s1 = n2(float2(across * 2.2, fallen * 0.35 - t * speed * 0.35));
                float s2 = n2(float2(across * 6.0 + 9.0, fallen * 0.9 - t * speed * 0.9));
                float streak = saturate(s1 * 0.65 + s2 * 0.45);
                float white = smoothstep(0.35, 0.8, streak);
                float lip = 1.0 - smoothstep(0.0, 1.2, fallen);
                float3 L = normalize(_HL_Dir.xyz + float3(0, 1e-4, 0));
                float3 lightC = _HL_Sky.rgb * 0.95 + _HL_Col.rgb * (0.35 + 0.4 * saturate(dot(N, L)));
                float3 col = lerp(_Shallow.rgb * lightC * 1.2, lightC * 1.08, saturate(white + lip * 0.7));
                float alpha = saturate(0.55 + white * 0.4 + lip * 0.4);
                col = Haze(col, i.wpos, V, dist);
                return float4(col, alpha);
            }

            float4 frag (v2f i) : SV_Target
            {
                float flat = length(i.wpos.xz - _WorldSpaceCameraPos.xz);
                if (_FarClip > 0) clip(flat - _FarClip);
                if (_NearClip > 0) clip(_NearClip - flat);   // (past this the far horizon's water takes over: never both)
                float3 toP = i.wpos - _WorldSpaceCameraPos;
                float dist = length(toP);
                float3 V = -toP / max(dist, 1e-3);
                float t = _Time.y;
                bool plain = _HL_Plain > 0.5;
                if (i.uv.y > 0.75) return Fall(i, V, dist);
                if (i.uv.y > 0.15 && i.uv.y < 0.35) return Ice(i, V, dist);
                bool flowing = i.uv.y > 0.25;   // (a thin flow over a ledge, between two drops of a waterfall)

                // how much water the eye looks through to the bottom (the ground behind, from the depth texture)
                float2 uv = GetNormalizedScreenSpaceUV(i.pos);
                float sceneEye = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float through = max(0.0, sceneEye - i.cs.w);
                float depth = through * saturate(V.y + 0.05);   // (about how deep it is straight down)

                // the waves (calmer far away, where they'd only shimmer)
                float calm = saturate(1.0 - dist / 160.0);
                float fp = max(length(ddx(i.wpos.xz)), length(ddy(i.wpos.xz)));
                float2 g = plain ? float2(0, 0) : Slope(i.wpos.xz, t, fp) * (0.25 + 0.75 * calm);
                float3 N = normalize(float3(-g.x, 1.0, -g.y));

                // the water's own colour: clear and light in the shallows, deep further out, lit by the sky and the sun
                float deepness = 1.0 - exp(-depth * 0.55);
                float3 body = lerp(_Shallow.rgb, _Deep.rgb, deepness);
                float3 L = normalize(_HL_Dir.xyz + float3(0, 1e-4, 0));
                float sh = 1.0;
            #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                sh = lerp(MainLightRealtimeShadow(TransformWorldToShadowCoord(i.wpos)), 1.0, GetMainLightShadowFade(i.wpos));
            #endif
                body *= _HL_Sky.rgb * 0.9 + _HL_Col.rgb * saturate(L.y) * (0.35 + 0.65 * sh) * 0.75;

                // the sky reflected off it: more the flatter you look across it
                float3 R = reflect(-V, N);
                R.y = abs(R.y);
                float3 sky = lerp(_HL_SkyHor.rgb, _HL_SkyTop.rgb, pow(saturate(R.y), 0.5));
                float fres = 0.02 + 0.98 * pow(1.0 - saturate(dot(N, V)), 5.0);
                fres = saturate(fres * 1.15);
                float3 col = lerp(body, sky, fres);
                // the sun (or moon) glinting off the waves
                float3 H = normalize(L + V);
                float spec = pow(saturate(dot(N, H)), 400.0) * 6.0 + pow(saturate(dot(N, H)), 60.0) * 0.25;
                col += _HL_Col.rgb * spec * sh * saturate(L.y * 6.0);

                // how see-through it is: you can see the bottom in the shallows, not out in the deep; right at the shore
                // it fades to nothing, with a thin line of foam lapping back and forth
                float alpha = lerp(0.45, 0.94, deepness);
                if (flowing)
                {
                    // fast shallow water: white streaks rushing over the ledge
                    float rush = smoothstep(0.45, 0.75, n2(i.wpos.xz * 1.6 + t * 3.0) * 0.6 + n2(i.wpos.xz * 4.0 - t * 4.5) * 0.4);
                    col = lerp(col, _HL_Sky.rgb * 0.9 + _HL_Col.rgb * 0.45 * sh, rush * 0.8);
                    alpha = max(alpha, 0.6 + rush * 0.3);
                }
                alpha = max(alpha, fres);
                if (!flowing) alpha *= saturate(through / 0.35);
                if (!plain)
                {
                    float lap = 0.5 + 0.5 * sin(t * 1.4 + n2(i.wpos.xz * 0.7) * 6.0);
                    float edge = 1.0 - smoothstep(0.0, 0.18 + 0.12 * lap, depth);
                    float bits = smoothstep(0.45, 0.7, n2(i.wpos.xz * 3.5 + t * float2(0.2, 0.1)));
                    float foam = edge * bits * saturate(through * 6.0) * calm * saturate(1.0 - fp * 4.0);
                    col = lerp(col, (_HL_Sky.rgb * 0.8 + _HL_Col.rgb * 0.5 * sh) * 1.05, foam * 0.8);
                    alpha = max(alpha, foam * 0.85);
                }

                // the same haze as the land, and the valley mist lying over it
                if (_HL_Fog.a > 0)
                {
                    float fd = dist * _HL_Fog.a;
                    if (!plain)
                    {
                        float f = fd / 1.75;
                        f *= 1.0 + 0.15 * saturate(-toP.y / 30.0) - 0.15 * saturate(toP.y / 40.0);
                        float3 dir = -V;
                        float3 fogCol = _HL_SkyTop.a > 0 ? lerp(_HL_SkyHor.rgb, _HL_SkyTop.rgb, pow(saturate(dir.y), 0.5)) : _HL_Fog.rgb;
                        float3 Ls = normalize((_HL_SunDir.w > 0.5 ? _HL_SunDir.xyz : _HL_Dir.xyz) + float3(0, 1e-4, 0));
                        float sunUp = saturate(Ls.y * 12.0 + 0.6);
                        float low = 1.0 - saturate(abs(dir.y) * 3.0);
                        fogCol = lerp(fogCol, fogCol * 0.8 + _HL_Col.rgb * float3(1.0, 0.86, 0.62) * 0.3, pow(saturate(dot(dir, Ls)), 6.0) * 0.6 * low * sunUp);
                        float k = 1.0 - exp(-4.0 * f * f * f * f);
                        col = lerp(col, fogCol, k);
                        alpha = lerp(alpha, saturate(alpha * 4.0), k);   // (far water doesn't show the ground through it)
                        if (_HL_Mist.x > 0.001)
                        {
                            float hp = saturate((_HL_Mist.y - i.wpos.y) / 6.0), he = saturate((_HL_Mist.y - _WorldSpaceCameraPos.y) / 6.0);
                            float drift = 0.65 + 0.7 * n2(i.wpos.xz * 0.035 + t * float2(0.025, 0.01));
                            float m = saturate((hp * 0.8 + he * 0.2) * drift * _HL_Mist.x * (1.0 - exp(-dist / 45.0)));
                            float3 mistCol = lerp(_HL_SkyHor.rgb, _HL_SkyTop.rgb, 0.15) * 0.92 + _HL_Col.rgb * (0.08 + 0.35 * pow(saturate(dot(-V, L)), 5.0));
                            col = lerp(col, mistCol, m * 0.85);
                        }
                    }
                    else col = lerp(col, _HL_Fog.rgb, 1 - exp(-fd * fd));
                }
                return float4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
