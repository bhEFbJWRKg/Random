// SPARK: one hot streak (Sparks.cs draws them all at once, instanced). Added on top of the picture (it glows): white-hot
// when it's thrown off, cooling through yellow and orange to a dull red as it dies (_Heat, 1 new to 0 spent).
// Keep it with HumanLowPoly (in Assets/Scripts, or Assets/Resources for a built game).
Shader "Human/Spark"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Spark"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float, _Heat)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct A { float4 pos : POSITION; float3 nrm : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float3 wn : TEXCOORD0; float3 wpos : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };

            V vert (A v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                V o;
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.wpos = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(o.wpos);
                o.wn = TransformObjectToWorldNormal(v.nrm);
                return o;
            }

            float4 frag (V i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float h = saturate(UNITY_ACCESS_INSTANCED_PROP(Props, _Heat));
                float3 col = h > 0.66 ? lerp(float3(1.0, 0.75, 0.25), float3(1.0, 0.97, 0.85), (h - 0.66) / 0.34)
                           : h > 0.33 ? lerp(float3(1.0, 0.35, 0.05), float3(1.0, 0.75, 0.25), (h - 0.33) / 0.33)
                           : lerp(float3(0.35, 0.03, 0.0), float3(1.0, 0.35, 0.05), h / 0.33);
                // brightest through the middle of the streak (facing you), softer at its edges
                float face = saturate(dot(normalize(i.wn), normalize(_WorldSpaceCameraPos - i.wpos)));
                return float4(col * (0.6 + 2.4 * h) * (0.35 + 0.65 * face), 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
