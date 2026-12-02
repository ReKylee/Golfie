// The level map's course: a winding fairway with mowing stripes, a darker rough and patchy grass.
// The fairway's centre line is x = _WaveAmp * sin(2 pi y / _WaveLength), with y measured up from
// the bottom of the rect, so the map's holes can be laid out along it.
Shader "Golfie/UI/Fairway"
{
    Properties
    {
        [PerRendererData] _MainTex ("Unused", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _ColorA ("Stripe Light", Color) = (0.45, 0.68, 0.30, 1)
        _ColorB ("Stripe Dark", Color) = (0.38, 0.60, 0.26, 1)
        _Rough ("Rough", Color) = (0.22, 0.40, 0.17, 1)
        _StripeWidth ("Stripe Width", Float) = 110
        _StripeSlant ("Stripe Slant", Float) = 0.3
        _FairwayWidth ("Fairway Half Width", Float) = 330
        _WaveAmp ("Wave Amplitude", Float) = 150
        _WaveLength ("Wave Length", Float) = 1700
        _Patch ("Patchiness", Range(0, 1)) = 0.25

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
        CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            #include "GolfieUI.cginc"

            half4 _Color, _ColorA, _ColorB, _Rough;
            float _StripeWidth, _StripeSlant, _FairwayWidth, _WaveAmp, _WaveLength, _Patch;

            v2f vert(appdata_t v) { return GolfieVert(v, _Color); }

            half4 frag(v2f i) : SV_Target
            {
                float2 size = RectSize(i.uv, i.local.xy);
                float px = PixelSize(i.local.xy);
                float2 p = float2((i.uv.x - 0.5) * size.x, i.uv.y * size.y);

                float centre = _WaveAmp * sin(p.y * 6.28318 / _WaveLength);
                float edge = abs(p.x - centre) - _FairwayWidth + (Fbm(p / 90) - 0.47) * 70;

                float stripe = abs(frac((p.y + p.x * _StripeSlant) / (2 * _StripeWidth)) - 0.5) * 2;
                float mown = saturate((stripe - 0.5) * _StripeWidth / px + 0.5);
                half3 fairway = lerp(_ColorA.rgb, _ColorB.rgb, mown);

                half3 rough = _Rough.rgb * (1 + (ValueNoise(p / 3) - 0.5) * 0.3 + (Fbm(p / 70) - 0.47) * 0.5);
                half3 col = lerp(fairway, rough, smoothstep(-5, 5, edge));
                col *= 1 - 0.2 * exp(-Sq(edge / 16));                 // first cut along the fairway's edge
                col *= 1 + (Fbm(p / 300) - 0.47) * _Patch;
                col *= 1 + (ValueNoise(p / 1.7) - 0.5) * 0.07;         // blades
                col *= i.color.rgb;

                return GolfieFinish(half4(col, i.color.a), i);
            }
        ENDCG
        }
    }
}
