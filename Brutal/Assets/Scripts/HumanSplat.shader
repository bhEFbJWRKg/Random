// Paints blood onto the floor's blood map on the graphics card (BloodFX uses it): each splat is a little quad drawn
// straight into the map, adding blood, with the same soft ragged edge the old painting had. Footprint dots are hard
// little discs. Keep it next to HumanLowPoly.shader (in Resources for a built game).
Shader "Hidden/HumanSplat"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Blend One One
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            // where a point of the map (0..1 each way) is drawn, so that reading the map at that uv gets it back on every
            // graphics API: straight to the screen, flipped upside down where textures start at the top (Direct3D,
            // Vulkan, Metal). (Going through the matrices left it mirrored north to south on Direct3D 12.)
            float4 MapPos (float2 m)
            {
                float4 p = float4(m.x * 2.0 - 1.0, m.y * 2.0 - 1.0, 0.5, 1.0);
            #if UNITY_UV_STARTS_AT_TOP
                p.y = -p.y;
            #endif
                return p;
            }

            // uv0: (corner x, corner y, radius in texels, seed). uv1: (centre x, centre y in texels, amount, dot)
            struct appdata { float4 vertex : POSITION; float4 a : TEXCOORD0; float4 b : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; float4 a : TEXCOORD0; float4 b : TEXCOORD1; };

            v2f vert (appdata v) { v2f o; o.pos = MapPos(v.vertex.xy); o.a = v.a; o.b = v.b; return o; }

            float h3 (float3 p) { float v = sin(p.x * 127.1 + p.y * 311.7 + p.z * 74.7) * 43758.5453; return v - floor(v); }
            float noise3 (float3 p)
            {
                float3 i = floor(p), f = p - i; f = f * f * (3 - 2 * f);
                float a = lerp(h3(i), h3(i + float3(1, 0, 0)), f.x), b = lerp(h3(i + float3(0, 1, 0)), h3(i + float3(1, 1, 0)), f.x);
                float c = lerp(h3(i + float3(0, 0, 1)), h3(i + float3(1, 0, 1)), f.x), d = lerp(h3(i + float3(0, 1, 1)), h3(i + float3(1, 1, 1)), f.x);
                return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
            }

            float4 frag (v2f i) : SV_Target
            {
                float r = i.a.z, seed = i.a.w, amount = i.b.z;
                float2 local = i.a.xy * (i.b.w > 0.5 ? 1.0 : 1.6) * r;     // texels from the centre
                float2 texel = i.b.xy + local;
                float d = length(local) / r;
                float w;
                if (i.b.w > 0.5) w = d <= 1 ? amount : 0;                  // a footprint dot: a hard little disc
                else
                {
                    // a splat: soft middle, ragged edge
                    float edge = 0.75 + 0.5 * noise3(float3(texel.x * 0.35, texel.y * 0.35, seed));
                    if (d > edge * 1.5) discard;
                    w = saturate((edge - d) / 0.35 + 0.3) * amount;
                }
                return float4(w * 150.0 / 255.0, 0, 0, 0);
            }
            ENDCG
        }

        // pass 1: the map shifted along (BloodFX, when it follows the camera): drawn like the splats (a quad over the
        // whole map, positions 0..1), each texel taking the old map's texel _Shift further on; off the old map is empty
        Pass
        {
            Blend One Zero
            CGPROGRAM
            #pragma vertex vert2
            #pragma fragment frag2
            #include "UnityCG.cginc"
            sampler2D _ShiftSrc; float4 _Shift;
            float4 MapPos (float2 m)
            {
                float4 p = float4(m.x * 2.0 - 1.0, m.y * 2.0 - 1.0, 0.5, 1.0);
            #if UNITY_UV_STARTS_AT_TOP
                p.y = -p.y;
            #endif
                return p;
            }
            struct a2 { float4 vertex : POSITION; };
            struct v2 { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2 vert2 (a2 v) { v2 o; o.pos = MapPos(v.vertex.xy); o.uv = v.vertex.xy; return o; }
            float4 frag2 (v2 i) : SV_Target
            {
                float2 uv = i.uv + _Shift.xy;
                if (uv.x < 0 || uv.y < 0 || uv.x > 1 || uv.y > 1) return 0;
                return tex2Dlod(_ShiftSrc, float4(uv, 0, 0));
            }
            ENDCG
        }
    }
}