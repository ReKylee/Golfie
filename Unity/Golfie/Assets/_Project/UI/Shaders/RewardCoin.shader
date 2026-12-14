Shader "Golfie/UI/Reward Coin"
{
    Properties
    {
        _BaseColor ("Brass", Color) = (1, 0.74, 0.28, 1)
        _InlayColor ("Champagne", Color) = (1, 0.91, 0.65, 1)
        _LightDirection ("Key Light Direction", Vector) = (-0.37, 0.61, -0.70, 0)
    }

    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Back
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _InlayColor, _LightDirection;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                half3 normal = TransformObjectToWorldNormal(v.normalOS);
                half3 light = normalize(_LightDirection.xyz);
                half3 halfway = normalize(light + half3(0, 0, -1));
                half diffuse = saturate(dot(normal, light));
                half specular = pow(saturate(dot(normal, halfway)), 24);
                // Vertex red distinguishes the inlay from the brass rim on the shared mesh.
                o.color = lerp(_BaseColor, _InlayColor, v.color.r);
                o.color.rgb = o.color.rgb * (0.38h + 0.78h * diffuse) + specular * 0.56h;
                o.color.a *= v.color.a;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return i.color;
            }
            ENDHLSL
        }
    }
}
