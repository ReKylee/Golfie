// Silent-film iris: covers everything outside a circle. Animate _Radius (canvas units) and
// _Center (0-1 across the rect) on a material instance.
Shader "Golfie/UI/Iris"
{
    Properties
    {
        [PerRendererData] _MainTex ("Unused", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Center ("Centre (0-1)", Vector) = (0.5, 0.5, 0, 0)
        _Radius ("Radius", Float) = 3000
        _Feather ("Feather", Float) = 10

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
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

            #include "GolfieUI.cginc"

            half4 _Color;
            float4 _Center;
            float _Radius, _Feather;

            v2f vert(appdata_t v) { return GolfieVert(v, _Color); }

            half4 frag(v2f i) : SV_Target
            {
                float2 size = RectSize(i.uv, i.local.xy);
                float d = length((i.uv - _Center.xy) * size) - _Radius;
                // A soft warm ring inside the edge, like light falling off in an old lens.
                half3 col = lerp(i.color.rgb, half3(0.16, 0.1, 0.05), exp(-Sq((d + _Feather * 3) / (_Feather * 3))) * 0.6);
                half a = saturate(smoothstep(-_Feather, _Feather, d) + exp(-Sq((d + _Feather * 3) / (_Feather * 3))) * 0.35);
                return GolfieFinish(half4(col, a * i.color.a), i);
            }
        ENDCG
        }
    }
}
