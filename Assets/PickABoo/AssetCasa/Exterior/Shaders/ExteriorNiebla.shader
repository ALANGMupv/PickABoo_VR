// Shader sin iluminación para el exterior de la casa con niebla propia.
// La niebla global de Unity (RenderSettings.fog) también enturbiaría el interior,
// así que la niebla solo la aplican los materiales que usan este shader.
// - Niebla exponencial por distancia a la cámara (a partir de _InicioNiebla).
// - Niebla de altura: más densa a ras de suelo (_SueloY) y se diluye con la altura.
// Compatible con XR single-pass instanced.
Shader "PickABoo/ExteriorNiebla"
{
    Properties
    {
        [MainTexture] _BaseMap ("Textura", 2D) = "white" {}
        [MainColor] _BaseColor ("Color", Color) = (1, 1, 1, 1)
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Recorte alpha", Float) = 0
        _Cutoff ("Umbral recorte", Range(0, 1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2

        [Header(Niebla)]
        _ColorNiebla ("Color niebla", Color) = (0.11, 0.13, 0.17, 1)
        _DensidadNiebla ("Densidad", Range(0, 0.3)) = 0.045
        _InicioNiebla ("Inicio (m)", Float) = 2
        _SueloY ("Altura del suelo", Float) = -0.8
        _AlturaNiebla ("Caída con la altura (m)", Float) = 3
        _FuerzaAltura ("Extra a ras de suelo", Range(0, 5)) = 1.5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff;
            half4 _ColorNiebla;
            float _DensidadNiebla;
            float _InicioNiebla;
            float _SueloY;
            float _AlturaNiebla;
            float _FuerzaAltura;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        struct Attributes
        {
            float4 positionOS : POSITION;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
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
            o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            return o;
        }

        half4 Muestra(Varyings i)
        {
            half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
            #if defined(_ALPHATEST_ON)
                clip(c.a - _Cutoff);
            #endif
            return c;
        }
        ENDHLSL

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ALPHATEST_ON

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 c = Muestra(i);

                float dist = max(distance(i.positionWS, _WorldSpaceCameraPos) - _InicioNiebla, 0);
                float altura = exp(-max(i.positionWS.y - _SueloY, 0) / max(_AlturaNiebla, 0.01));
                float niebla = 1 - exp(-dist * _DensidadNiebla * (1 + altura * _FuerzaAltura));

                c.rgb = lerp(c.rgb, _ColorNiebla.rgb, saturate(niebla));
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDepth
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ALPHATEST_ON

            half FragDepth(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                Muestra(i);
                return 0;
            }
            ENDHLSL
        }
    }
}
