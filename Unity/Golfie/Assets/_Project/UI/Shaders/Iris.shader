Shader "Golfie/UI/Iris"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI Texture", 2D) = "white" {}
        _Feather ("Edge Feather (canvas units)", Range(0, 128)) = 8
        [HideInInspector] _Circle ("Center and size", Vector) = (0,0,1,1)
        [HideInInspector] _Radius ("Radius", Float) = 0
    }
    SubShader
    {
        Tags
        {
            "Queue"="Transparent" "RenderType"="Transparent"
        }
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

            float4 _Circle;
            float _Radius;
            float _Feather;

            struct Varyings {
                float4 position : SV_POSITION;
                float2 offset : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings vert(appdata_full v) {
                Varyings o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.offset = v.texcoord.xy * _Circle.zw - _Circle.xy;
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target {
                // Feather inward so a zero radius always covers the center.
                UNITY_BRANCH
                if (_Feather > 0.0)
                    i.color.a *= smoothstep(-_Feather, 0.0, length(i.offset) - _Radius);
                else
                    i.color.a *= step(_Radius * _Radius, dot(i.offset, i.offset));
                return i.color;
            }
            ENDCG
        }
    }
}