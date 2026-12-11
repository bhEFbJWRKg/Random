// VOXEL TRACE GLASS: the near windows of the traced buildings (nearer than _HL_GlassNear; further ones are drawn
// solid by Human/VoxelTrace), drawn after everything solid. Each
// pixel follows the camera's ray through the block's cubes: if the first thing it meets is glass, that pane is drawn
// see-through like HumanGlass (tinted, reflecting the sky more the flatter you look, the sun's glint); otherwise
// nothing. The block's far faces are drawn (they cover it from outside and from inside), and the depth written
// is the pane's own, so whatever stands in front of it hides it properly.
// Keep it with VoxelTrace.shader and VoxelTrace.hlsl.
Shader "Human/VoxelTraceGlass"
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
            ZWrite Off ZTest LEqual
            Cull Front
            HLSLPROGRAM
            #pragma vertex vertCam
            #pragma fragment frag
            #pragma target 4.5
            #include "VoxelTrace.hlsl"

            float4 frag (v2f i, out float depth : SV_Depth) : SV_Target
            {
                Hit h;
                if (!CamTrace(i, true, h) || h.v != (int)_VoxInfo.x) discard;
                if (!NearPane(h.cell, TransformWorldToObject(_WorldSpaceCameraPos) / VH)) discard;   // (further off it's drawn solid: VoxelTrace)
                float3 wpos = TransformObjectToWorld(h.o);
                depth = DepthOf(wpos);
                float3 N = normalize(TransformObjectToWorldNormal(h.n));
                float3 toEye = _WorldSpaceCameraPos - wpos;
                float dist = length(toEye);
                float3 E = toEye / max(dist, 1e-4);
                float3 L = normalize(_HL_Dir.xyz + float3(0, 1e-4, 0));
                float facing = saturate(dot(N, E));
                float fres = 0.06 + 0.94 * pow(1.0 - facing, 5.0);
                float3 R = reflect(-E, N);
                float3 horizon = _HL_Fog.a > 0 ? _HL_Fog.rgb : _HL_Sky.rgb * 1.1;
                float3 sky = lerp(horizon, _HL_Sky.rgb * 1.25, saturate(R.y * 1.5));
                if (R.y < 0) sky = lerp(horizon, horizon * 0.45, saturate(-R.y * 3.0));
                float glint = _HL_Plain > 0.5 ? 0.0 : pow(saturate(dot(R, L)), 300.0) * 4.0;
                float3 tint = Colour(h.v) * (0.35 + 0.65 * (_HL_Col.rgb * 0.5 + _HL_Sky.rgb * 0.5));
                float3 rgb = lerp(tint, sky, fres) + _HL_Col.rgb * glint;
                float alpha = saturate(0.3 + 0.55 * fres + glint);   // (less see-through than it was)
                if (_HL_Fog.a > 0)
                {
                    float fd = dist * _HL_Fog.a, f = fd / 1.75;
                    float hz = _HL_Plain > 0.5 ? 1 - exp(-fd * fd) : 1.0 - exp(-4.0 * f * f * f * f);
                    rgb = lerp(rgb, _HL_Fog.rgb, hz);
                    alpha = lerp(alpha, 1.0, hz);
                }
                return float4(rgb, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
