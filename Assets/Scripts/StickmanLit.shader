// Gives the stickman soft, matte depth with no outline. Each body part carries a map of which way every pixel of its round
// surface faces (made by StickmanBlood), and this lights it from one fixed direction in the world: the top of
// him always lit, his underside always in a warm shade, however he turns or tumbles. No shine, nothing glossy.
// Anything else drawn with this material (with _Lit left at 0) looks exactly like a normal sprite.
// Put this file anywhere in Assets. For a built game, keep it in a folder called Resources.
Shader "Stickman/Lit"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [MaterialToggle] PixelSnap ("Pixel snap", Float) = 0
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
        [PerRendererData] _NormalTex ("Normals", 2D) = "bump" {}
        [PerRendererData] _Lit ("Lit", Float) = 0
        [PerRendererData] _AxisX ("World direction of the sprite's x", Vector) = (1,0,0,0)
        [PerRendererData] _AxisY ("World direction of the sprite's y", Vector) = (0,1,0,0)
        [PerRendererData] _Far ("Far limb", Float) = 0
        [PerRendererData] _Soft ("Soft joint", Float) = 0
        [PerRendererData] _Smooth ("Smooth edges", Float) = 0
        [PerRendererData] _Dark ("How dark his skin is", Float) = 0
        [PerRendererData] _TexInfo ("Width, height, tube centre, tube half width (pixels)", Vector) = (1,1,0,1)
        [PerRendererData] _CreaseA ("Crease at the top joint: y, depth and side", Vector) = (0,0,0,0)
        [PerRendererData] _CreaseB ("Crease at the bottom joint: y, depth and side", Vector) = (0,0,0,0)
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
        CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment LitFrag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ PIXELSNAP_ON
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"

            sampler2D _NormalTex;
            float _Lit;
            float4 _AxisX, _AxisY;
            float _Far, _Soft, _Smooth, _Dark;
            float4 _TexInfo, _CreaseA, _CreaseB;
            // set for everyone by StickmanBlood
            float4 _StickLightDir;   // xyz = towards the light, w = how strong the depth is
            float4 _StickShade;      // the colour the shaded side turns
            float4 _StickLight;      // the colour the lit side turns
            float4 _StickExtra;      // x = light glowing through the skin, y = light bouncing up off the ground, z = darker edges

            // a crease on the inside of a bent joint: a short dark fold running in from the edge
            float Crease(float2 p, float4 cr)
            {
                if (abs(cr.y) < 0.001 || cr.x < 0.0) return 0.0;
                float hw = max(_TexInfo.w, 1.0);
                float u = (p.x - _TexInfo.z) / hw;
                float dy = (p.y - cr.x) / hw;
                return exp(-dy * dy * 3.0) * pow(saturate(u * sign(cr.y)), 1.6) * abs(cr.y);
            }

            fixed4 LitFrag(v2f IN) : SV_Target
            {
                fixed4 c = SampleSpriteTexture(IN.texcoord) * IN.color;
                if (_Lit > 0.001 && c.a > 0.001)
                {
                    float4 nt = tex2D(_NormalTex, IN.texcoord);
                    float2 nxy = nt.rg * 2.0 - 1.0;
                    float3 n = float3(nxy, sqrt(saturate(1.0 - dot(nxy, nxy))));
                    float3 wn = normalize(float3(n.x * _AxisX.xy + n.y * _AxisY.xy, n.z));
                    float3 L = normalize(_StickLightDir.xyz);
                    // soft, wrapped light: matte skin, no hard edge between light and shade
                    float t = saturate(dot(wn, L) * 0.5 + 0.5);
                    float facing = L.z * 0.5 + 0.5;                          // a pixel facing you keeps its own colour
                    float a = saturate((facing - t) / max(facing, 0.01));
                    float b = saturate((t - facing) / max(1.0 - facing, 0.01));
                    float k = _StickLightDir.w * _Lit;
                    // darker skin keeps its own colour in shade and light (the warm and purple shifts are for lighter skin)
                    float3 shadeTint = lerp(_StickShade.rgb, dot(_StickShade.rgb, float3(0.333, 0.333, 0.334)).xxx * float3(1.02, 0.99, 0.99), _Dark * 0.75);
                    float3 lightTint = lerp(_StickLight.rgb, dot(_StickLight.rgb, float3(0.333, 0.333, 0.334)).xxx, _Dark * 0.75);
                    float3 col = c.rgb * lerp(float3(1, 1, 1), shadeTint, a * k) * lerp(float3(1, 1, 1), lightTint, b * k);
                    // light glowing red through the skin where light turns into shade (in proportion to his own colour)
                    col += c.rgb * float3(0.13, 0.015, -0.035) * (4.0 * a * (1.0 - a)) * _StickExtra.x * k * (1.0 - 0.5 * _Dark);
                    // warm light bouncing up off the ground onto his undersides
                    float under = saturate(-wn.y);
                    col += c.rgb * float3(0.12, 0.09, 0.05) * under * under * _StickExtra.y * k;
                    // edges darken as they turn away from you, so he stands out without an outline
                    col *= 1.0 - 0.38 * pow(1.0 - n.z, 2.2) * _StickExtra.z * k;
                    // creases on the inside of bent joints
                    float2 p = IN.texcoord * _TexInfo.xy;
                    float cr = saturate(Crease(p, _CreaseA) + Crease(p, _CreaseB));
                    col *= 1.0 - 0.5 * cr * _Lit;
                    // the far arm and leg: darker and softer, like they're further away
                    float g = dot(col, float3(0.333, 0.333, 0.334));
                    float3 farCol = (col * 0.85 + g * 0.15) * 0.78 * float3(1.0, 1.01, 1.05);
                    col = lerp(col, farCol, _Far);
                    c.rgb = saturate(col);
                    // the end that goes into the part above fades into it
                    c.a *= lerp(1.0, nt.a, _Soft);
                    // smooth edges
                    c.a *= lerp(1.0, nt.b, _Smooth);
                }
                c.rgb *= c.a;
                return c;
            }
        ENDCG
        }
    }
    Fallback "Sprites/Default"
}
