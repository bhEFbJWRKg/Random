// DUST: one soft puff (Dust.cs draws them all at once, instanced): a round blob facing you, thickest in the middle,
// fading out at its edge and as it ages. Its colour and how see-through it is come per puff (_Col).
// Keep it with HumanLowPoly (in Assets/Scripts, or Assets/Resources for a built game).
Shader "Human/Dust"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Dust"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Col)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };

            V vert (A v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                V o;
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.pos = TransformWorldToHClip(TransformObjectToWorld(v.pos.xyz));
                o.uv = v.uv * 2 - 1;
                return o;
            }

            float4 frag (V i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 c = UNITY_ACCESS_INSTANCED_PROP(Props, _Col);
                float r = dot(i.uv, i.uv);
                if (r > 1) discard;
                float a = (1 - r) * (1 - r);
                // (a little lumpy, so a cloud of them doesn't read as circles)
                a *= 0.75 + 0.25 * sin(i.uv.x * 5.3 + i.uv.y * 3.1);
                // lit roughly: brighter where the sun is, a touch darker underneath
                float3 col = c.rgb * (0.55 + 0.45 * saturate(_MainLightPosition.y * 0.5 + 0.5)) * (0.85 + 0.15 * i.uv.y);
                return float4(col, saturate(a * c.a));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
