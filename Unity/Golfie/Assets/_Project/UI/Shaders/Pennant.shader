Shader "Golfie/UI/Pennant"
{
    Properties
    {
        [PerRendererData] _MainTex ("Pennant", 2D) = "white" {}
        _Flutter ("Tip Travel", Range(0, 0.25)) = 0.14
        _Speed ("Waves Per Second", Range(0, 2)) = 0.85
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Speed, _Flutter;

            struct v2f
            {
                float4 vertex : SV_POSITION;
                half4 color : COLOR;
                float3 uv : TEXCOORD0;
            };

            v2f vert(appdata_full v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv.xy = v.texcoord.xy;
                // Offset the two banks of the course without tying the wind to scrolling.
                o.uv.z = UNITY_TWO_PI * (v.texcoord.x - frac(_Time.y * _Speed)) + v.vertex.x * 0.006;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                half wave, fold;
                sincos(i.uv.z, wave, fold);
                float travel = saturate((i.uv.x - 0.1) / 0.9) * _Flutter;
                half4 cloth = tex2D(_MainTex, i.uv.xy - float2(0, wave * travel)) * i.color;
                cloth.rgb *= 1 + fold * travel;
                return cloth;
            }
            ENDCG
        }
    }
}
