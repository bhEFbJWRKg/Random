// The sky (a skybox): blue overhead fading to the haze colour at the horizon, so the far hills melt into it with no
// seam, a little darker below the horizon, and the sun: a soft wide glow round it and a small bright disc.
// Clouds: soft drifting ones, lit from the sun's side, with bright edges toward it, thinning out into the haze near the
// horizon; toward the sun the horizon glows warm, the same way the world's haze does (so the far hills still melt in).
// MAX LOW (GameSettings) leaves both out.
// At night (_HL_Night, GameSettings' time of day): stars, twinkling and hidden by the clouds, and the moon; the
// clouds go dark grey-blue lit faintly by it. The sun is drawn where _HL_SunDir says (the world's light, _HL_Dir, is
// the moon's at night).
// GameSettings sets its colours (the horizon is always the world's haze colour) and puts it in RenderSettings.skybox.
// Keep it in Assets/Resources.
Shader "Human/Sky"
{
    Properties
    {
        _Zenith ("Sky overhead", Color) = (0.26, 0.45, 0.78, 1)
        _Horizon ("Horizon (the haze colour)", Color) = (0.70, 0.79, 0.88, 1)
        _Below ("Below the horizon", Color) = (0.55, 0.60, 0.64, 1)
        _SunCol ("Sun glow", Color) = (1.0, 0.86, 0.62, 1)
        _SunSize ("Sun disc size", Float) = 0.9996
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _Zenith, _Horizon, _Below, _SunCol;
            float _SunSize;
            float4 _HL_Dir;   // the way to the sun (HumanLight)
            float4 _HL_Col;   // the sun's light (HumanLight)
            float _HL_Plain;  // 1 on MAX LOW: no clouds, no warm horizon
            float4 _HL_SunDir;   // the way to the sun (w 1 when set; otherwise the world's light is the sun)
            float4 _HL_Moon;     // the way to the moon, w how much it shows
            float _HL_Night;     // 0 day, 1 full night: the stars

            float h21 (float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float n2 (float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(h21(i), h21(i + float2(1, 0)), f.x), lerp(h21(i + float2(0, 1)), h21(i + float2(1, 1)), f.x), f.y);
            }
            // a few layers of noise, each finer and fainter: billowy shapes
            float fbm (float2 p)
            {
                float v = 0.0, a = 0.5;
                for (int k = 0; k < 4; k++) { v += a * n2(p); p = p * 2.03 + float2(17.1, 9.2); a *= 0.5; }
                return v;
            }
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = TransformObjectToHClip(v.vertex.xyz);
                o.dir = v.vertex.xyz;
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float y = d.y;
                // overhead blue to the horizon: most of the change happens low down, like a real sky
                float3 col = lerp(_Horizon.rgb, _Zenith.rgb, pow(saturate(y), 0.5));
                // below the horizon (only seen past the edge of the world): the haze, a little darker further down
                col = y < 0 ? lerp(_Horizon.rgb, _Below.rgb, saturate(-y * 4.0)) : col;
                // the sun: a broad warm glow, a tighter bright one, and the disc
                float3 L = normalize((_HL_SunDir.w > 0.5 ? _HL_SunDir.xyz : _HL_Dir.xyz) + float3(0, 1e-4, 0));
                float sunUp = saturate(L.y * 12.0 + 0.6);   // (the sun's glow sinks with it below the horizon)
                float s = saturate(dot(d, L));
                float cover = 0.0;
                if (_HL_Plain < 0.5)
                {
                    // toward the sun the horizon glows warm, matching the world's haze
                    float low = 1.0 - saturate(abs(y) * 3.0);
                    col = lerp(col, col * 0.8 + _HL_Col.rgb * float3(1.0, 0.86, 0.62) * 0.3, pow(s, 6.0) * 0.6 * low * sunUp);   // (exactly as the world's haze does it)
                    if (y > 0.0)
                    {
                        // clouds on a flat layer overhead, drifting slowly
                        float2 uv = d.xz / (y + 0.12) * 0.9 + _Time.y * float2(0.01, 0.004);
                        float c = fbm(uv);
                        cover = smoothstep(0.48, 0.6, c) * smoothstep(0.03, 0.25, y);   // thin out into the haze low down
                        // lit: a grey-blue base, white tops, and bright edges toward the sun
                        float tops = saturate(0.5 + 2.2 * (c - fbm(uv + L.xz * 0.06)));
                        float3 white = lerp(float3(1.0, 1.0, 1.0) * 1.05, lerp(_Horizon.rgb, _Zenith.rgb, 0.5) * 1.6 + 0.02, _HL_Night);
                        float3 cloud = lerp(lerp(_Horizon.rgb, _Zenith.rgb, 0.35) * 0.72, white, tops);
                        cloud += _SunCol.rgb * pow(s, 10.0) * 0.6 * (1.0 - smoothstep(0.6, 0.85, c)) * sunUp;
                        col = lerp(col, cloud, cover * 0.9);
                        // high thin streaks far above them (mares' tails), only in the clear sky
                        float2 hu = d.xz / (y + 0.05) * 0.35 + _Time.y * float2(0.004, 0.0015);
                        float2 sq = float2(hu.x * 0.8 + hu.y * 0.6, -hu.x * 0.6 + hu.y * 0.8);   // turned a little
                        float wisp = smoothstep(0.42, 0.75, n2(float2(sq.x * 0.5, sq.y * 6.0)) * 0.7 + n2(sq * 3.0) * 0.3);
                        col += float3(1.0, 0.98, 0.95) * wisp * 0.3 * smoothstep(0.1, 0.45, y) * (1.0 - cover) * (1.0 - 0.9 * _HL_Night);
                    }
                }
                if (_HL_Night > 0.01 && y > -0.02)
                {
                    // the stars: one at a random spot in some of the cells of a grid of directions, a few bright, most
                    // faint, each twinkling at its own pace; fewer down in the haze near the horizon
                    float3 g = d * 260.0, c0 = floor(g), f = frac(g) - 0.5;
                    float pick = frac(sin(dot(c0, float3(12.9898, 78.233, 37.719))) * 43758.5453);
                    float3 off = frac(sin(c0 * float3(17.13, 31.71, 11.37) + pick * 9.1) * 1234.5) - 0.5;
                    float r = length(f - off * 0.6);
                    float bright = pow(frac(pick * 17.0), 3.0) * 1.6 + 0.25;
                    float twinkle = 0.7 + 0.3 * sin(_Time.y * (2.0 + pick * 5.0) + pick * 40.0);
                    float star = step(0.975, pick) * smoothstep(0.16, 0.02, r) * bright * twinkle;
                    float3 tint = lerp(float3(0.75, 0.85, 1.0), float3(1.0, 0.88, 0.75), frac(pick * 31.0));
                    // and the faint band of the galaxy across the sky
                    float band = exp(-pow(dot(d, normalize(float3(0.3, 0.55, -0.78))) * 4.0, 2.0)) * n2(d.xz * 9.0 + d.y * 4.0);
                    col += (tint * star + float3(0.5, 0.55, 0.75) * band * 0.035) * _HL_Night * smoothstep(-0.02, 0.25, y) * (1.0 - cover);
                }
                if (_HL_Moon.w > 0.01)
                {
                    // the moon: a pale disc with darker seas on it and a soft halo
                    float3 M = normalize(_HL_Moon.xyz);
                    float m = dot(d, M);
                    float3 side = normalize(cross(M, float3(0, 1, 0))), upm = cross(side, M);
                    float2 mp = float2(dot(d, side), dot(d, upm)) / 0.028;   // (the disc is about 3 degrees across)
                    float disc = smoothstep(1.0, 0.92, length(mp)) * step(0.0, m);
                    float seas = 0.78 + 0.22 * smoothstep(0.35, 0.65, n2(mp * 2.2 + 3.0));
                    float3 moonCol = float3(0.92, 0.94, 1.0) * seas * 1.4;
                    float halo = pow(saturate(m), 400.0) * 0.25 + pow(saturate(m), 30.0) * 0.06;
                    col = lerp(col, moonCol, disc * (1.0 - cover * 0.85) * _HL_Moon.w);
                    col += float3(0.6, 0.7, 0.95) * halo * _HL_Moon.w;
                }
                float glow = pow(s, 6.0) * 0.18 + pow(s, 48.0) * 0.35;
                float disc = smoothstep(_SunSize, _SunSize + 0.00015, s) * 2.5;
                col += _SunCol.rgb * (glow * sunUp + disc * (1.0 - cover) * saturate(L.y * 20.0 + 1.0)) * saturate(y * 8.0 + 1.0);   // (clouds hide the disc)
                return float4(col, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
