// Partículas de niebla del exterior. Más calidad que el shader de partículas estándar sin necesitar
// la textura de profundidad (cara en Quest):
// - El ruido se desplaza en coordenadas de mundo, así la niebla "fluye" y no se ven sprites repetidos.
// - Se desvanece al acercarse a la cámara y contra el suelo (evita el corte duro del billboard con el suelo).
// - Se funde con la niebla de distancia compartida (NieblaComun.hlsl), igual que árboles y suelo.
Shader "PickABoo/NieblaParticula"
{
    Properties
    {
        [MainTexture] _BaseMap ("Forma (alpha)", 2D) = "white" {}
        _RuidoMap ("Ruido", 2D) = "gray" {}
        [MainColor] _BaseColor ("Color", Color) = (0.55, 0.6, 0.7, 0.35)
        _EscalaRuido ("Metros por repetición del ruido", Float) = 9
        _VelocidadRuido ("Velocidad del ruido (xz)", Vector) = (0.12, 0.05, -0.07, 0.03)
        _Erosion ("Erosión por ruido", Range(0, 1)) = 0.75
        _FundidoSuelo ("Fundido contra el suelo (m)", Float) = 0.6
        _CercaInicio ("Desaparece a menos de (m)", Float) = 1.0
        _CercaRango ("Rango del fundido cercano (m)", Float) = 3.0
        _Brillo ("Brillo con la niebla lejana", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        Pass
        {
            Name "Niebla"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "NieblaComun.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _RuidoMap_ST;
                half4 _BaseColor;
                float _EscalaRuido;
                float4 _VelocidadRuido;
                half _Erosion;
                float _FundidoSuelo;
                float _CercaInicio;
                float _CercaRango;
                half _Brillo;
            CBUFFER_END

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_RuidoMap); SAMPLER(sampler_RuidoMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.color = input.color;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half forma = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a;

                // Dos capas de ruido en mundo que se desplazan en direcciones distintas
                float2 xz = i.positionWS.xz + i.positionWS.y * 0.5;
                half n1 = SAMPLE_TEXTURE2D(_RuidoMap, sampler_RuidoMap, xz / _EscalaRuido + _Time.y * _VelocidadRuido.xy).r;
                half n2 = SAMPLE_TEXTURE2D(_RuidoMap, sampler_RuidoMap, xz / (_EscalaRuido * 0.43) + _Time.y * _VelocidadRuido.zw).r;
                half ruido = saturate(n1 * 0.65 + n2 * 0.35);
                half densidad = forma * lerp(1, saturate(ruido * 1.8 - 0.25), _Erosion);

                // Fundidos: contra el suelo y cerca de la cámara
                float suelo = saturate((i.positionWS.y - _PB_NieblaParams.z) / max(_FundidoSuelo, 0.01));
                float dist = distance(i.positionWS, _WorldSpaceCameraPos);
                float cerca = saturate((dist - _CercaInicio) / max(_CercaRango, 0.01));

                half alpha = densidad * suelo * cerca * _BaseColor.a * i.color.a;

                // A lo lejos toma el color de la niebla (un poco más clara para que se lea el volumen)
                half3 col = _BaseColor.rgb * i.color.rgb;
                half3 lejos = lerp(_PB_ColorNiebla.rgb, col, _Brillo);
                col = lerp(col, lejos, FactorNiebla(i.positionWS));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
