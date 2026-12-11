// BLOOD DECAL: blood stains on anything that isn't the ground or him (walls, the buildings' floors and furniture,
// rocks, trees), drawn by BloodFX as flat quads lying on the surface, all of them in one instanced draw. Each stain is
// worked out here: a ragged splat (a few lobes, little satellite drops round it), thicker in the middle. Fresh blood is
// bright red and wet (it reflects the sky and catches the sun); over a few minutes it darkens toward brown-black and
// goes dull. Lit like the rest of the world (the sun, its shadows, the sky), and fades into the haze.
// Per stain (_Info): x seed, y when it landed (s, game time), z how thick (1 a drop, more a pool), w its radius (m).
// Keep it with HumanLowPoly (in Assets/Scripts, or Assets/Resources for a built game).
Shader "Human/BloodDecal"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Stain"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Offset -2, -2
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float4 _HL_Dir, _HL_Col, _HL_Sky, _HL_Gnd, _HL_Fog;
            float _HL_Plain, _HL_Now, _HL_FluidOn;
            float4 _HL_FluidA, _HL_FluidB;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Info)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct A { float4 pos : POSITION; float3 nrm : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; float3 wn : TEXCOORD1; float2 uv : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };

            float h21 (float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float n21 (float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(h21(i), h21(i + float2(1, 0)), f.x), lerp(h21(i + float2(0, 1)), h21(i + float2(1, 1)), f.x), f.y);
            }

            V vert (A v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                V o;
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.wpos = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(o.wpos);
                o.wn = TransformObjectToWorldNormal(v.nrm);
                o.uv = v.uv;
                return o;
            }

            float4 frag (V i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 info = UNITY_ACCESS_INSTANCED_PROP(Props, _Info);
                float seed = info.x, age = max(0.0, _HL_Now - info.y), thick = info.z, rad = info.w;
                float2 uv = i.uv;
                float d = length(uv);
                // the outline: a blob with a few lobes, ragged at the edge; little drops flung round it
                float ang = atan2(uv.y, uv.x);
                float lobes = 0.72 + 0.16 * sin(ang * 3.0 + seed) + 0.1 * sin(ang * 5.0 + seed * 1.7) + 0.12 * (n21(float2(ang * 2.2, seed)) - 0.5);
                float rag = (n21(uv * 9.0 + seed) - 0.5) * 0.12;
                float body = saturate((lobes + rag - d) / 0.07);
                float2 sp = uv * 4.5 + seed * 3.1;
                float sat = step(0.86, h21(floor(sp))) * step(length(frac(sp) - 0.5), 0.22) * step(0.55, d);   // (the little drops)
                float cover = max(body, sat * 0.9);
                if (cover <= 0.01) discard;
                // how much is there: thick in the middle of a pool, thin at its edge
                float depth = saturate(body * (0.55 + 0.45 * saturate(1.0 - d / max(lobes, 0.1))) * thick);

                // fresh: bright and wet; drying over minutes: darker, browner, dull
                float dry = saturate(age / 240.0);
                float3 fresh = _HL_FluidOn > 0.5 ? _HL_FluidA.rgb : float3(0.42, 0.015, 0.02);
                float3 old = _HL_FluidOn > 0.5 ? _HL_FluidB.rgb : float3(0.17, 0.02, 0.015);
                float3 albedo = lerp(fresh, old, dry) * lerp(1.0, 0.62, depth);
                float wet = lerp(1.0, 0.25, dry) * saturate(0.5 + depth);

                float3 N = normalize(i.wn);
                float3 L = normalize(_HL_Dir.xyz + float3(0, 1e-4, 0));
                float3 Vw = normalize(_WorldSpaceCameraPos - i.wpos);
                float sh = 1.0;
            #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                sh = lerp(MainLightRealtimeShadow(TransformWorldToShadowCoord(i.wpos)), 1.0, GetMainLightShadowFade(i.wpos));
            #endif
                float diff = saturate((dot(N, L) + 0.4) / 1.4);
                float3 amb = lerp(_HL_Gnd.rgb, _HL_Sky.rgb, N.y * 0.5 + 0.5);
                float3 lit = albedo * (_HL_Col.rgb * diff * sh + amb * 0.72);
                // wet: the sky in it (more looking along it) and the sun's glint
                float3 H = normalize(L + Vw);
                float fres = 0.04 + 0.96 * pow(1.0 - saturate(dot(N, Vw)), 5.0);
                float3 R = reflect(-Vw, N);
                float3 env = lerp(_HL_Gnd.rgb * 0.25, _HL_Sky.rgb * 1.1, smoothstep(-0.1, 0.4, R.y));
                lit = lerp(lit, env, saturate(fres * wet) * 0.75);
                lit += _HL_Col.rgb * (pow(saturate(dot(N, H)), 90.0) * 1.4 + pow(saturate(dot(N, H)), 18.0) * 0.08) * wet * sh;

                if (_HL_Fog.a > 0)
                {
                    float fd = length(i.wpos - _WorldSpaceCameraPos) * _HL_Fog.a, f = fd / 1.75;
                    float hz = _HL_Plain > 0.5 ? 1 - exp(-fd * fd) : 1.0 - exp(-4.0 * f * f * f * f);
                    lit = lerp(lit, _HL_Fog.rgb, hz);
                }
                return float4(lit, saturate(cover * (0.85 + 0.15 * depth)));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
