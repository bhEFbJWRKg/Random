// GLASS: the see-through glass of the city's windows (VoxelWorld draws an object's glass cubes with this, in a pass of
// their own after everything solid). Tinted by the glass's colour, it lets you see in (rooms, people, furniture) and
// out, and like real glass it reflects more the flatter you look at it: the sky in it, and the sun's glint.
// It doesn't cast shadows (the sun comes in through the windows).
// Keep it with HumanLowPoly (in Assets/Scripts, or Assets/Resources for a built game).
Shader "Human/Glass"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Glass"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _HL_Dir, _HL_Col, _HL_Sky, _HL_Fog;
            float _HL_Plain;

            struct A { float4 pos : POSITION; float3 nrm : NORMAL; float4 col : COLOR; };
            struct V { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; float3 wn : TEXCOORD1; float4 col : COLOR; };

            V vert (A v)
            {
                V o;
                o.wpos = TransformObjectToWorld(v.pos.xyz);
                o.pos = TransformWorldToHClip(o.wpos);
                o.wn = TransformObjectToWorldNormal(v.nrm);
                o.col = v.col;
                return o;
            }

            float4 frag (V i) : SV_Target
            {
                float3 N = normalize(i.wn);
                float3 toEye = _WorldSpaceCameraPos - i.wpos;
                float dist = length(toEye);
                float3 E = toEye / max(dist, 1e-4);
                float3 L = normalize(_HL_Dir.xyz + float3(0, 1e-4, 0));
                float facing = saturate(dot(N, E));
                // how much it reflects: a little looking straight at it, a lot looking along it (Schlick)
                float fres = 0.06 + 0.94 * pow(1.0 - facing, 5.0);
                // what it reflects: the sky (brighter and bluer up high, the haze colour toward the horizon), the sun's glint
                float3 R = reflect(-E, N);
                float3 horizon = _HL_Fog.a > 0 ? _HL_Fog.rgb : _HL_Sky.rgb * 1.1;
                float3 sky = lerp(horizon, _HL_Sky.rgb * 1.25, saturate(R.y * 1.5));
                if (R.y < 0) sky = lerp(horizon, horizon * 0.45, saturate(-R.y * 3.0));   // (the ground, darker, below the horizon)
                float glint = _HL_Plain > 0.5 ? 0.0 : pow(saturate(dot(R, L)), 300.0) * 4.0;
                // its own tint, a little lit by the day
                float3 tint = i.col.rgb * (0.35 + 0.65 * (_HL_Col.rgb * 0.5 + _HL_Sky.rgb * 0.5));
                float3 rgb = lerp(tint, sky, fres) + _HL_Col.rgb * glint;
                float alpha = saturate(0.18 + 0.55 * fres + glint);
                // the distance haze, like everything else
                if (_HL_Fog.a > 0)
                {
                    // (the same haze as HumanLowPoly's: only toward the edge of what's made, or the plain one on MAX LOW)
                    float fd = dist * _HL_Fog.a, f = fd / 1.75;
                    float h = _HL_Plain > 0.5 ? 1 - exp(-fd * fd) : 1.0 - exp(-4.0 * f * f * f * f);
                    rgb = lerp(rgb, _HL_Fog.rgb, h);
                    alpha = lerp(alpha, 1.0, h);
                }
                return float4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
