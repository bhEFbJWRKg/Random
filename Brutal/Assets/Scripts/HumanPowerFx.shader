// See-through glow for the powers' effects: force field bubbles, fireballs, flames, frost, lightning, water, wind,
// portals, swarm pieces and the shimmer you see of yourself when invisible. Brighter round the edges (like a bubble),
// _Color.a sets how solid it is, _Add 1 makes it glow (adds light) instead of covering what's behind.
// Put this file anywhere in Assets. For a built game, keep it in a folder called Resources.
Shader "Human/PowerFx"
{
    Properties
    {
        _Color ("Colour (a = how solid)", Color) = (1, 1, 1, 0.5)
        _Rim ("Edge brightness", Float) = 1
        _Add ("Glow (0 cover, 1 add light)", Float) = 0
        _Swirl ("Swirl (portals)", Float) = 0
        _Disk ("Glowing disc (Neutron Star), the turn speed", Float) = 0
        _Hot ("Disc colour near the middle", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            float4 _Color;
            float _Rim, _Add, _Swirl, _Disk;
            float4 _Hot;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 v : TEXCOORD1; float3 o : TEXCOORD2; };

            v2f vert (appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                float3 w = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = UnityWorldToClipPos(w);
                o.n = UnityObjectToWorldNormal(v.normal);
                o.v = _WorldSpaceCameraPos - w;
                o.o = v.vertex.xyz;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float3 N = normalize(i.n), V = normalize(i.v);
                float edge = 1 - abs(dot(N, V));
                float a = _Color.a * lerp(1, 0.35 + 1.4 * edge * edge, saturate(_Rim));
                float3 c = _Color.rgb * (1 + edge * 0.6 * _Rim);
                if (_Swirl > 0)
                {
                    // a spinning spiral for portals (on a flat disc, x and z across)
                    float r = length(i.o.xz) * 2, ang = atan2(i.o.z, i.o.x);
                    float s = 0.5 + 0.5 * sin(ang * 3 + r * 9 - _Time.y * 6);
                    c *= 0.6 + 0.8 * s; a = _Color.a * saturate(1.2 - r * 0.6) * (0.5 + 0.5 * s) + 0.35 * smoothstep(0.85, 1.0, r);
                }
                if (_Disk != 0)
                {
                    // a disc of glowing matter falling in (on a flat ring, x and z across, outer radius 1): white hot
                    // near the middle, cooling to _Color further out, in streaks that wind in as it turns
                    float r = length(i.o.xz), ang = atan2(i.o.z, i.o.x);
                    float t = _Time.y * _Disk;
                    float arms = 0.5 + 0.5 * sin(ang * 3.0 + log(max(r, 0.05)) * 7.0 - t * 3.0);
                    float fine = 0.5 + 0.5 * sin(ang * 11.0 + r * 40.0 - t * 7.0);
                    float heat = saturate(1.25 - r * 1.3);
                    c = lerp(_Color.rgb, _Hot.rgb, heat * heat) * (0.55 + 0.7 * arms + 0.25 * fine) * (1.0 + heat * 2.0);
                    a = _Color.a * smoothstep(1.0, 0.75, r) * smoothstep(0.08, 0.22, r) * (0.45 + 0.55 * arms);
                }
                // glowing effects add light; the rest cover what's behind them
                c *= lerp(1, 1.6, _Add);
                return float4(c, saturate(a));
            }
            ENDCG
        }
    }
}
