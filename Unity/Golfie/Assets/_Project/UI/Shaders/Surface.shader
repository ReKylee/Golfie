// One procedural shader for every clubhouse material: leather, card stock, brass, enamel,
// grass, sand, water, holes and soft shadows. Use it on an Image without a sprite; the shape,
// relief, grain, stitching and outline come from the material, the colour from the Image.
Shader "Golfie/UI/Surface"
{
    Properties
    {
        [PerRendererData] _MainTex ("Unused", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        [Header(Shape)]
        [Enum(Rounded Box,0,Ellipse,1)] _Shape ("Shape", Float) = 0
        _Radius ("Corner Radius (large = pill or circle)", Float) = 24
        _Softness ("Softness (for shadows)", Float) = 0

        [Header(Relief)]
        _Bevel ("Bevel Width", Float) = 8
        _BevelStrength ("Bevel Strength (negative = recessed)", Range(-2, 2)) = 1
        _Occlusion ("Edge Occlusion", Range(0, 1)) = 0
        _LightDir ("Light Direction", Vector) = (-0.45, 0.9, 0, 0)
        _Gradient ("Top Light Gradient", Range(0, 0.5)) = 0.08
        _Sheen ("Metal Sheen", Range(0, 1)) = 0
        _Specular ("Specular", Range(0, 2)) = 0
        _Gloss ("Gloss", Range(1, 64)) = 8

        [Header(Grain)]
        [KeywordEnum(None, Paper, Leather, Metal, Felt)] _Grain ("Grain", Float) = 0
        _GrainScale ("Grain Scale", Float) = 4
        _GrainStrength ("Grain Strength", Range(0, 1)) = 0.15

        [Header(Stitching and Outline)]
        _StitchColor ("Stitch Color", Color) = (0.93, 0.87, 0.73, 1)
        _StitchInset ("Stitch Inset", Float) = 12
        _StitchWidth ("Stitch Width (0 = none)", Float) = 0
        _StitchDash ("Stitch Dash Length (0 = solid line)", Float) = 10
        _OutlineColor ("Outline Color", Color) = (0, 0, 0, 0.5)
        _Outline ("Outline Width", Float) = 0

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
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }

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
            #pragma shader_feature_local _GRAIN_NONE _GRAIN_PAPER _GRAIN_LEATHER _GRAIN_METAL _GRAIN_FELT

            #include "GolfieUI.cginc"

            half4 _Color;
            float _Shape, _Radius, _Softness;
            float _Bevel, _BevelStrength, _Occlusion, _Gradient, _Sheen, _Specular, _Gloss;
            float4 _LightDir;
            float _GrainScale, _GrainStrength;
            half4 _StitchColor, _OutlineColor;
            float _StitchInset, _StitchWidth, _StitchDash, _Outline;

            v2f vert(appdata_t v) { return GolfieVert(v, _Color); }

            float Shape(float2 p, float2 halfSize, float radius)
            {
                return _Shape > 0.5 ? SdEllipse(p, halfSize) : SdRoundBox(p, halfSize, radius);
            }

            half4 frag(v2f i) : SV_Target
            {
                float2 axisU, axisV;
                float2 size = RectAxes(i.uv, i.local.xy, axisU, axisV);
                float px = PixelSize(i.local.xy);
                float2 halfSize = max(size * 0.5 - _Softness, 0.5);
                float2 p = (i.uv - 0.5) * size;
                float radius = min(_Radius, min(halfSize.x, halfSize.y));
                float d = Shape(p, halfSize, radius);

                float coverage = _Softness > 0
                    ? 1 - smoothstep(-_Softness, _Softness, d)
                    : saturate(0.5 - d / px);

                half3 col = i.color.rgb;

                // Relief: tilt the surface along the distance gradient inside the bevel and light it from the top left.
                float e = 0.75;
                float2 g = float2(Shape(p + float2(e, 0), halfSize, radius) - Shape(p - float2(e, 0), halfSize, radius),
                                  Shape(p + float2(0, e), halfSize, radius) - Shape(p - float2(0, e), halfSize, radius));
                g /= max(length(g), 1e-5);
                g = g.x * axisU + g.y * axisV; // into canvas space, so rotated elements keep the screen's light
                float t = saturate(-d / max(_Bevel, 1e-3));
                float2 tilt = g * cos(t * 1.5708) * _BevelStrength;
                float lit = dot(tilt, normalize(_LightDir.xy));
                col *= 1 + lit * 0.55;
                col *= lerp(1 - _Occlusion, 1, t);
                col *= 1 + (i.uv.y - 0.5) * 2 * _Gradient;
                col *= 1 + _Sheen * (exp(-Sq((i.uv.y - 0.72) * 5)) * 0.8 - (1 - i.uv.y) * 0.4);
                col += _Specular * pow(saturate(lit), _Gloss);

                #if defined(_GRAIN_PAPER)
                    float paper = Fbm(p / _GrainScale) - 0.47 + (ValueNoise(p * float2(1.0, 0.15) / _GrainScale) - 0.5) * 0.5;
                    col *= 1 + paper * _GrainStrength;
                #elif defined(_GRAIN_LEATHER)
                    float pebble = (0.42 - Cells(p / _GrainScale)) * 0.9 + (Fbm(p / (_GrainScale * 7)) - 0.47) * 0.6;
                    col *= 1 + pebble * _GrainStrength;
                #elif defined(_GRAIN_METAL)
                    float brushed = ValueNoise(p * float2(0.03, 1) / _GrainScale) + ValueNoise(p * float2(0.008, 0.25) / _GrainScale) - 1;
                    col *= 1 + brushed * _GrainStrength;
                #elif defined(_GRAIN_FELT)
                    float felt = ValueNoise(p / _GrainScale) * 0.6 + ValueNoise(p / (_GrainScale * 0.4)) * 0.4 - 0.5;
                    col *= 1 + felt * _GrainStrength;
                #endif

                if (_StitchWidth > 0)
                {
                    // Distance along the edge: the box uses the nearer side, the ellipse its angle.
                    float along = _Shape > 0.5
                        ? atan2(p.y, p.x) * (halfSize.x + halfSize.y) * 0.5
                        : (abs(p.x) - halfSize.x > abs(p.y) - halfSize.y ? p.y : p.x);
                    float f = abs(frac(along / max(_StitchDash, 1e-3)) - 0.5);
                    float dash = _StitchDash > 0 ? saturate((0.3 - f) * _StitchDash / px) : 1;
                    float thread = _StitchDash > 0 ? 0.75 + 0.35 * saturate(1 - f / 0.3) : 1;
                    float band = abs(d + _StitchInset) - _StitchWidth * 0.5;
                    col *= 1 - 0.3 * saturate(0.5 - (band - 1.2) / px) * dash;
                    col = lerp(col, _StitchColor.rgb * thread, saturate(0.5 - band / px) * dash * _StitchColor.a);
                }

                if (_Outline > 0)
                {
                    float edge = saturate(0.5 - (abs(d + _Outline * 0.5) - _Outline * 0.5) / px);
                    col = lerp(col, _OutlineColor.rgb, edge * _OutlineColor.a);
                }

                return GolfieFinish(half4(col, coverage * i.color.a), i);
            }
        ENDCG
        }
    }
}
