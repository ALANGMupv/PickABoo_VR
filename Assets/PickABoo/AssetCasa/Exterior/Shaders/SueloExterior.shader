// Suelo del exterior: tierra con hojarasca proyectada en coordenadas de mundo (no depende de las UV del plano)
// y una variación a gran escala que mezcla dos tonos (barro oscuro / hierba seca) para romper la repetición.
// Usa la niebla compartida (NieblaComun.hlsl).
Shader "PickABoo/SueloExterior"
{
    Properties
    {
        [MainTexture] _BaseMap ("Textura de detalle", 2D) = "white" {}
        _Escala ("Metros por repetición", Float) = 4
        _RuidoMap ("Ruido de variación", 2D) = "gray" {}
        _EscalaRuido ("Metros por repetición del ruido", Float) = 30
        [MainColor] _ColorA ("Tono A (barro)", Color) = (0.55, 0.57, 0.64, 1)
        _ColorB ("Tono B (hierba seca)", Color) = (0.62, 0.62, 0.58, 1)
        _Contraste ("Contraste de la variación", Range(0.5, 6)) = 2.5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "NieblaComun.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _RuidoMap_ST;
            float _Escala;
            float _EscalaRuido;
            half4 _ColorA;
            half4 _ColorB;
            half _Contraste;
        CBUFFER_END

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_RuidoMap); SAMPLER(sampler_RuidoMap);

        struct Attributes
        {
            float4 positionOS : POSITION;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings Vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 xz = i.positionWS.xz;
                // Dos muestras de detalle a escalas distintas y giradas para que no se note la repetición
                half3 d1 = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, xz / _Escala).rgb;
                float2 xzr = float2(xz.x * 0.8 - xz.y * 0.6, xz.x * 0.6 + xz.y * 0.8);
                half3 d2 = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, xzr / (_Escala * 2.7) + 0.37).rgb;
                half3 detalle = lerp(d1, d2, 0.35);

                half r = SAMPLE_TEXTURE2D(_RuidoMap, sampler_RuidoMap, xz / _EscalaRuido).r;
                half r2 = SAMPLE_TEXTURE2D(_RuidoMap, sampler_RuidoMap, xzr / (_EscalaRuido * 0.37) + 0.5).r;
                half mezcla = saturate((r * 0.7 + r2 * 0.3 - 0.5) * _Contraste + 0.5);
                half3 tono = lerp(_ColorA.rgb, _ColorB.rgb, mezcla);
                half brillo = lerp(0.8, 1.15, r2);

                half3 c = detalle * tono * brillo;
                return half4(AplicarNiebla(c, i.positionWS), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDepth
            #pragma multi_compile_instancing
            half FragDepth(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
