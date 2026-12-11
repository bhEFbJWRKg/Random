// Speed's afterimages: glowing copies of him, brightest round the edges, each one its own colour and drawn all in one
// go (GPU instancing). The side facing the way he ran is brightest, the trailing side smears away in fine streaks.
// Put it with the other shaders (Assets/Scripts, or Assets/Resources for a built game).
Shader "Human/Ghost"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Cull Back
            ZWrite Off
            Blend SrcAlpha One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)   // a = how strong
                UNITY_DEFINE_INSTANCED_PROP(float4, _Dir)     // xyz the way he was running, w how much it smears
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 v : TEXCOORD1; float3 w : TEXCOORD2; float along : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID };

            v2f vert (appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 w = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 c = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
                float4 d = UNITY_ACCESS_INSTANCED_PROP(Props, _Dir);
                o.pos = UnityWorldToClipPos(w);
                o.n = UnityObjectToWorldNormal(v.normal);
                o.v = _WorldSpaceCameraPos - w;
                o.w = w;
                o.along = dot(w - c, d.xyz);
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 col = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                float4 d = UNITY_ACCESS_INSTANCED_PROP(Props, _Dir);
                float3 N = normalize(i.n), V = normalize(i.v);
                float edge = 1 - saturate(abs(dot(N, V)));
                float rim = edge * edge;
                float smear = saturate(d.w);
                // the leading side bright, the trailing side fading out
                float lead = lerp(1, saturate(0.55 + i.along * 5.0), smear);
                // fine streaks running the way he went
                float3 side = cross(d.xyz, float3(0, 1, 0));
                side = dot(side, side) > 1e-4 ? normalize(side) : float3(1, 0, 0);
                float bands = lerp(1, 0.6 + 0.4 * sin(dot(i.w, side) * 80.0 + i.w.y * 50.0), smear);
                float a = col.a * (0.3 + 1.7 * rim) * lead * bands;
                float3 c = col.rgb * (0.75 + 1.5 * rim) + rim * rim * 0.5;
                return float4(c, saturate(a));
            }
            ENDCG
        }
    }
}
