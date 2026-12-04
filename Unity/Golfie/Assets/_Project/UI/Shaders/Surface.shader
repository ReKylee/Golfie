// Use on a sprite-less Image. The material defines the shape, relief and finish.
// Add PositionAsUV1 to a centred Image to preserve its local measurements during animation.
Shader "Golfie/UI/Surface"
{
    Properties
    {
        [PerRendererData] _MainTex ("Unused", 2D) = "white" {}
        [HideInInspector] [NoScaleOffset] [NonModifiableTextureData] _NoiseTex ("Grain", 2D) = "gray" {}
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

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            float4 _ClipRect;
            int _UIVertexColorAlwaysGammaSpace;
            half4 _Color;
            sampler2D _NoiseTex;
            float _Shape, _Radius, _Softness;
            float _Bevel, _BevelStrength, _Occlusion, _Gradient, _Sheen, _Specular, _Gloss;
            float4 _LightDir;
            float _GrainScale, _GrainStrength;
            half4 _StitchColor, _OutlineColor;
            float _StitchInset, _StitchWidth, _StitchDash, _Outline;

            struct v2f
            {
                float4 vertex : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 canvas : TEXCOORD1;
                float2 size : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata_full v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.canvas = v.vertex.xy;
                o.uv = v.texcoord.xy;
                // PositionAsUV1 supplies untransformed corners. Ordinary Images send zero.
                o.size = 2 * abs(v.texcoord1.xy);
                if (_UIVertexColorAlwaysGammaSpace && !IsGammaSpace())
                    v.color.rgb = UIGammaToLinear(v.color.rgb);
                o.color = v.color * _Color;
                return o;
            }

            // Reuse the ellipse gradient or corner offset when lighting the bevel.
            float ShapeDistance(float2 p, float2 halfSize, float radius, out float2 rim)
            {
                if (_Shape > 0.5)
                {
                    float2 unit = p / halfSize;
                    rim = unit / halfSize;
                    float k = length(unit);
                    float gradient = length(rim);
                    return gradient > 1e-8 ? k * (k - 1) / gradient : -min(halfSize.x, halfSize.y);
                }

                rim = abs(p) - halfSize + radius;
                return length(max(rim, 0)) + min(max(rim.x, rim.y), 0) - radius;
            }

            // Walk one quadrant from the top to the side and mirror it. Whole repeats
            // per half-perimeter join cleanly at the axes, even on a pill or an ellipse.
            float StitchPhase(float2 p, float2 halfSize, float radius)
            {
                float2 h = max(halfSize - _StitchInset, 0.5);
                float quarter, along;
                if (_Shape > 0.5)
                {
                    float2 q = abs(p) / h;
                    float k = (h.x - h.y) / (h.x + h.y);
                    quarter = UNITY_HALF_PI * (h.x + h.y) * 0.5 * (1 + k * k * 0.25);
                    // First harmonic of ellipse arc length, exact for a circle.
                    along = (atan2(q.x, q.y) + k * q.x * q.y / max(dot(q, q), 1e-5)) * UNITY_INV_HALF_PI;
                }
                else
                {
                    float r = max(0, radius - _StitchInset);
                    float2 side = h - r;
                    float2 q = abs(p) - side;
                    quarter = side.x + side.y + r * UNITY_HALF_PI;
                    UNITY_BRANCH
                    if (min(q.x, q.y) > 0)
                        along = side.x + r * atan2(q.x, q.y);
                    else
                        along = q.x < q.y ? abs(p.x) : quarter - abs(p.y);
                    along /= quarter;
                }
                float repeats = max(1, floor(2 * quarter / _StitchDash + 0.5));
                return abs(frac(along * repeats * 0.5) - 0.5);
            }

            half4 frag(v2f i) : SV_Target
            {
                // Screen-aligned canvas with rotating UI quads. UV gradients give the
                // screen length of each edge without inverting the full transform.
                float2 ux = ddx(i.uv), uy = ddy(i.uv);
                float2 dx = ddx(i.canvas), dy = ddy(i.canvas);
                float2 pixels = rsqrt(max(ux * ux + uy * uy, 1e-12));
                float2 size = i.size.x > 0 ? i.size : pixels * length(dx);
                float px = max(size.x / pixels.x, 1e-4);
                float2 halfSize = max(size * 0.5 - _Softness, 0.5);
                float2 p = (i.uv - 0.5) * size;
                float radius = min(_Radius, min(halfSize.x, halfSize.y));
                float2 rim;
                float d = ShapeDistance(p, halfSize, radius, rim);

                float coverage = _Softness > 0
                    ? 1 - smoothstep(-_Softness, _Softness, d)
                    : saturate(0.5 - d / px);

                half3 col = i.color.rgb;

                float t = saturate(-d / max(_Bevel, 1e-3));
                half highlight = 0;
                UNITY_BRANCH
                if (_BevelStrength != 0 && t < 1 && coverage > 0)
                {
                    if (_Shape <= 0.5)
                        rim = sign(p) * (max(rim.x, rim.y) > 0 ? max(rim, 0) : step(rim.yx, rim));
                    float2 g = rim * rsqrt(max(dot(rim, rim), 1e-20));
                    // Keep the light in canvas space when a plate rotates.
                    float2 light = (ux * dot(dx, _LightDir.xy) + uy * dot(dy, _LightDir.xy)) * pixels;
                    float lit = dot(g, normalize(light))
                              * cos(t * UNITY_HALF_PI) * _BevelStrength;
                    col *= 1 + lit * 0.55;
                    if (_Specular != 0)
                        highlight = _Specular * pow(saturate(lit), _Gloss);
                }
                col *= lerp(1 - _Occlusion, 1, t);
                col *= 1 + (i.uv.y - 0.5) * 2 * _Gradient;
                if (_Sheen != 0)
                {
                    float sheen = (i.uv.y - 0.72) * 5;
                    col *= 1 + _Sheen * (exp(-sheen * sheen) * 0.8 - (1 - i.uv.y) * 0.4);
                }
                col += highlight;

                #if defined(_GRAIN_PAPER) || defined(_GRAIN_LEATHER) || defined(_GRAIN_METAL) || defined(_GRAIN_FELT)
                    // Grain.tif packs fine grain, broad variation and leather cells.
                    // Subtract the weighted channel means (0.5, 0.47, 0.42).
                    float2 uv = p / (64 * _GrainScale);
                    #if defined(_GRAIN_PAPER)
                        half grain = tex2D(_NoiseTex, uv * 2).g + tex2D(_NoiseTex, uv * float2(1, 0.15)).r * 0.5h - 0.72h;
                    #elif defined(_GRAIN_LEATHER)
                        half grain = tex2D(_NoiseTex, uv / 3.5).g * 0.6h - tex2D(_NoiseTex, uv).b * 0.9h + 0.096h;
                    #elif defined(_GRAIN_METAL)
                        half grain = tex2D(_NoiseTex, uv * float2(0.03, 1)).r + tex2D(_NoiseTex, uv * float2(0.008, 0.25)).r - 1;
                    #elif defined(_GRAIN_FELT)
                        half grain = lerp(tex2D(_NoiseTex, uv).r, tex2D(_NoiseTex, uv * 2.5).r, 0.4h) - 0.5h;
                    #endif
                    col *= 1 + grain * _GrainStrength;
                #endif

                float band = abs(d + _StitchInset) - _StitchWidth * 0.5;
                UNITY_BRANCH
                if (_StitchWidth > 0 && band < 1.2 + 0.5 * px)
                {
                    half dash = 1, thread = 1;
                    UNITY_BRANCH
                    if (_StitchDash > 0)
                    {
                        float f = StitchPhase(p, halfSize, radius);
                        dash = saturate((0.3 - f) * _StitchDash / px);
                        thread = 0.75 + 0.35 * saturate(1 - f / 0.3);
                    }
                    col *= 1 - 0.3 * saturate(0.5 - (band - 1.2) / px) * dash;
                    col = lerp(col, _StitchColor.rgb * thread, saturate(0.5 - band / px) * dash * _StitchColor.a);
                }

                if (_Outline > 0)
                {
                    float edge = saturate(0.5 - (abs(d + _Outline * 0.5) - _Outline * 0.5) / px);
                    col = lerp(col, _OutlineColor.rgb, edge * _OutlineColor.a);
                }

                half alpha = coverage * i.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                alpha *= UnityGet2DClipping(i.canvas, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(alpha - 0.001);
                #endif
                return half4(col * alpha, alpha);
            }
        ENDCG
        }
    }
}
