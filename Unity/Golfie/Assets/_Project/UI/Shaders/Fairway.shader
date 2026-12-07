// PositionAsUV1 puts the course origin at the bottom of the scroll content.
// Local coordinates stay fixed when the strip grows or the Canvas scales.
Shader "Golfie/UI/Fairway"
{
    Properties
    {
        [PerRendererData] _MainTex ("Banks and bunkers", 2D) = "black" {}
        [NonModifiableTextureData] [HideInInspector] [NoScaleOffset] _NoiseTex ("Grain", 2D) = "gray" {}
        _ColorA ("Stripe Light", Color) = (0.52, 0.68, 0.39, 1)
        _ColorB ("Stripe Dark", Color) = (0.46, 0.625, 0.335, 1)
        _Rough ("Rough", Color) = (0.235, 0.425, 0.31, 1)
        _StripeWidth ("Stripe Width", Float) = 90
        _StripeSlant ("Stripe Slant", Float) = 0.2
        _FairwayWidth ("Fairway Half Width", Float) = 220
        _WaveAmp ("Hole Offset", Float) = 170
        _WaveLength ("Distance Between Two Same-Side Holes", Float) = 880
        _Relief ("Hill Relief", Range(0, 2)) = 1
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex, _NoiseTex;
            half4 _ColorA, _ColorB, _Rough;
            float _StripeWidth, _StripeSlant, _FairwayWidth, _WaveAmp, _WaveLength, _Relief;

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float3 course : TEXCOORD0;
                half4 color : COLOR;
            };

            v2f vert(appdata_full v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.course.xy = v.texcoord1.xy;
                // The background spans [-H, 2H] for elastic scrolling. Keep
                // the two rows of HUD clearance at the top free of hazards.
                float height = v.texcoord1.y * (v.texcoord.y > 0.5 ? 0.5 : -1);
                o.course.z = floor(height * (2 / _WaveLength)) - 2;
                o.color = v.color;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float2 p = i.course.xy;
                float row = p.y * (2 / _WaveLength);
                float side = 1 - 4 * frac(floor(row) * 0.5);
                float bend = sin(row * UNITY_PI);

                // Directional height difference toward the light, plus a domed
                // approach to each green. The dome fades to zero at both row edges.
                float2 hillUV = p / float2(17000, 11400);
                half2 hill = tex2D(_NoiseTex, hillUV).rg;
                half sunward = tex2D(_NoiseTex, hillUV + float2(-0.0024, 0.0033)).r;
                float2 d = float2((p.x - side * _WaveAmp) / 320, 2 * frac(row) - 1);
                float dome = saturate(1 - dot(d, d));
                float height = ((hill.r - 0.5) * 74 + dome * dome * 52) * _Relief;
                half slope = ((hill.r - sunward) * 0.85 + dot(d, float2(-0.48, 0.82)) * dome) * _Relief;

                // Six patch patterns. Shift by a pair each cycle to keep their twill
                // and lighting facing the same way on alternating holes.
                // 720 x 440 atlas cells start 80 units below their green.
                float lane = row - 140.0 / 440;
                float hole = floor(lane);
                float facing = 1 - 4 * frac(hole * 0.5);
                float index = max(hole - 1, 0);
                float pair = fmod(floor(index * 0.5) + floor(index / 6), 3);
                bool inPlay = hole >= 1 && hole < i.course.z + 0.5;
                bool pond = (pair == 0 && facing > 0) || (pair == 2 && facing < 0);

                float centre = _WaveAmp * bend * 0.85;
                float width = _FairwayWidth - 38 + 72 * bend * bend - (hill.g - 0.47) * 100;
                float edge = abs(p.x - centre) - width;
                if (inPlay && pond)
                {
                    // A wider approach below the pond tapers into the next bend.
                    float dy = (frac(lane) * 440 - 280) / 110;
                    float shoulder = _WaveAmp + 270 - (180 + 40 * dy) * dy * dy;
                    float bank = facing * centre + width;
                    float blend = saturate(1 - abs(bank - shoulder) / 156);
                    bank = max(bank, shoulder) + 39 * blend * blend;
                    edge = max(facing * p.x - bank, facing * (centre - p.x) - width);
                }

                float mowing = (p.y + p.x * _StripeSlant - height) / (2 * _StripeWidth);
                half stripe = smoothstep(0.225, 0.275, abs(frac(mowing) - 0.5));
                half3 fairway = lerp(_ColorA.rgb, _ColorB.rgb, stripe);

                // Padded diamond quilting beneath the trees, bound with a narrow
                // raised welt. The seams follow the cloth as it slopes.
                float2 bias = float2(p.x / 136, (p.y - height * 0.4) / 100);
                half2 quilt = abs(frac(bias.x + float2(bias.y, -bias.y)) - 0.5);
                half hem = 0.5h - max(quilt.x, quilt.y);
                half nap = tex2D(_NoiseTex, p / 163).r - 0.5h;
                half3 rough = _Rough.rgb * (0.85h + 0.18h * smoothstep(0, 0.21h, hem));
                rough *= 1 - 0.18h * saturate(1 - hem * 37);
                half3 grass = lerp(fairway, rough, smoothstep(-2, 2, edge));
                grass *= 1 + clamp(slope, -0.44h, 0.46h) * half3(0.82, 0.69, 0.52);
                grass *= 1 - 0.28h * saturate(1 - abs(edge - 5) / 24);
                grass = lerp(grass, _ColorA.rgb * 1.10h, saturate(1 - abs(edge + 2) / 5));
                grass *= 1 + nap * 0.46h;

                float2 uv = float2((facing * p.x - _WaveAmp + 400) / 720, frac(lane));
                UNITY_BRANCH
                if (inPlay && uv.x > 0 && uv.x < 1)
                {
                    uv = (uv + float2((1 + facing) * 0.5, pair)) / float2(2, 3);
                    half4 bank = tex2Dlod(_MainTex, float4(uv, 0, 0));
                    grass = lerp(grass, bank.rgb, bank.a);
                }
                return half4(grass * i.color.rgb, i.color.a);
            }
            ENDCG
        }
    }
}
