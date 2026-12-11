// Ooze, liquid: his body as glossy green slime, like a toy slime: vivid green, deep green in the shade, bright
// yellow-green where lit, hot sharp highlights and bright sky streaks, wavy folds crawling down him like slime
// sliding off, a light rim, only the tiniest bit see-through, and wobbling. Underneath (wherever he faces
// down) it sags as if it's dripping off him. Lit by the same light as everything else (HumanLight's globals).
// Everything made of slime uses this one shader (his body, the blob, drips, globs, the wave, puddles, drops: see
// SlimeLook.cs), so the slime always looks the same and nothing else in the game can change it.
// Put it in Assets/Resources with the other shaders so a built game keeps it.
Shader "Human/Goo"
{
    Properties
    {
        _Col ("Colour (a = how solid)", Color) = (0.02, 0.66, 0.02, 0.95)
        _Dark ("Colour in the shade", Color) = (0.0, 0.2, 0.01, 1)
        _Light ("Colour where it's lit", Color) = (0.32, 0.98, 0.1, 1)
        _Wobble ("Wobble, metres", Float) = 0.006
        _Droop ("Sag underneath, metres", Float) = 0.02
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            ZWrite On
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float4 _Col, _Dark, _Light; float _Wobble, _Droop;
            float4 _HL_Dir, _HL_Col, _HL_Sky, _HL_Gnd;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 wn : TEXCOORD0; float3 wpos : TEXCOORD1; };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 w = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 n = UnityObjectToWorldNormal(v.normal);
                float t = _Time.y;
                float wob = sin(t * 4.1 + dot(w, float3(9.0, 7.0, 11.0))) * 0.6 + sin(t * 2.3 + dot(w, float3(-5.0, 13.0, 6.0))) * 0.4;
                w += n * wob * _Wobble;
                // sagging: the underside hangs down, more in lumps
                float lump = 0.5 + 0.5 * sin(dot(w, float3(23.0, 5.0, 19.0)) + t * 0.7);
                w.y -= _Droop * saturate(-n.y) * (0.4 + 0.8 * lump);
                o.wpos = w; o.wn = n;
                o.pos = mul(UNITY_MATRIX_VP, float4(w, 1));
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                // glossy green slime, like a toy: deep green in the shade, vivid green, bright yellow-green where the
                // light hits, a hot sharp highlight, a soft bright sheen, the sky reflected in bright streaks along the
                // top, a light rim round the edge, and just a little see-through
                float3 N = normalize(i.wn);
                float3 L = normalize(_HL_Dir.xyz + float3(0, 1e-4, 0));
                float3 V = normalize(_WorldSpaceCameraPos - i.wpos);
                // flowing folds: ripples running across him that crawl slowly downwards, wavy, like slime sliding off;
                // they bend the surface so the highlights come out as long glossy streaks along each fold
                float3 p = i.wpos;
                float ph = p.y * 34.0 + sin(p.x * 8.0 + p.z * 6.0) * 2.6 + sin(p.x * 3.0 - p.z * 5.0) * 1.4 + _Time.y * 1.6;
                float fold = sin(ph);
                float3 up = float3(0, 1, 0) - N * N.y;
                N = normalize(N + up * cos(ph) * 0.45);
                float lum = dot(_HL_Col.rgb, float3(0.3, 0.59, 0.11));
                float d = saturate(dot(N, L) * 0.6 + 0.4);
                float3 col = d < 0.5 ? lerp(_Dark.rgb, _Col.rgb, smoothstep(0.0, 0.5, d)) : lerp(_Col.rgb, _Light.rgb, smoothstep(0.5, 1.0, d));
                col *= 0.75 + 0.35 * saturate(lum);
                col *= 1.0 - 0.18 * smoothstep(0.4, 1.0, -fold);          // darker down in each fold
                // light glowing through it from behind
                col += _Light.rgb * pow(saturate(dot(V, -L)), 4.0) * 0.25;
                // the shine
                float3 H = normalize(L + V);
                float nh = saturate(dot(N, H));
                col += _HL_Col.rgb * (pow(nh, 260.0) * 2.6 + pow(nh, 45.0) * 0.32);
                // the sky in it: a bright band where it reflects up, a dark line at the horizon
                float3 R = reflect(-V, N);
                col += _Light.rgb * smoothstep(0.25, 0.7, R.y) * 0.15;
                col *= 1.0 - 0.15 * (1.0 - smoothstep(-0.08, 0.08, R.y)) * smoothstep(-0.6, -0.1, R.y);
                // a light rim round the edge
                float fres = pow(1.0 - saturate(dot(N, V)), 3.0);
                col += _Light.rgb * fres * 0.3;
                float a = saturate(_Col.a + fres * 0.05);
                return float4(col, a);
            }
            ENDCG
        }
    }
    Fallback "Legacy Shaders/VertexLit"
}
