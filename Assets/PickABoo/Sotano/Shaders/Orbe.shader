// Orbe de un jefe: nucleo casi blanco que se vuelve de color hacia el borde, con vetas que giran despacio.
// Es emisivo: no usa ni necesita luces. El color se cambia en el material.
Shader "PickABoo/Orbe"
{
    Properties
    {
        [HDR] _Color ("Color del borde", Color) = (0.1, 0.4, 1, 1)
        [HDR] _Nucleo ("Color del nucleo", Color) = (1, 1, 1, 1)
        _Potencia ("Nucleo (mayor = mas pequeno)", Range(0.5, 8)) = 2.5
        _Pulso ("Latido", Range(0, 0.5)) = 0.1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" "RenderType" = "Opaque" }
        Pass
        {
            Name "Orbe"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color, _Nucleo;
                half _Potencia, _Pulso;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewWS : TEXCOORD1; float3 dirOS : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert (Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 posWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.viewWS = GetWorldSpaceViewDir(posWS);
                o.dirOS = i.normalOS;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half ndv = saturate(dot(normalize(i.normalWS), normalize(i.viewWS)));
                float3 d = i.dirOS * 4.0;
                half veta = sin(d.y * 1.7 + _Time.y * 0.7 + 1.6 * sin(d.x * 1.3 + _Time.y * 0.45) + 1.4 * sin(d.z * 1.5 - _Time.y * 0.35));
                half nucleo = saturate(pow(ndv, _Potencia) + 0.14h * veta * ndv);
                half latido = 1.0h + _Pulso * sin(_Time.y * 2.2);
                half3 c = lerp(_Color.rgb * (0.55h + 0.45h * ndv), _Nucleo.rgb, nucleo) * latido;
                return half4(c, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color, _Nucleo;
                half _Potencia, _Pulso;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert (Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                return o;
            }
            half4 frag (Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    Fallback Off
}
