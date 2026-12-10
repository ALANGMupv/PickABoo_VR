// Portal de vórtice brillante (Boobert): disco que gira con vetas en remolino, borde ondulante muy brillante
// y halo. Se dibuja en un quad que mira al jugador. Sin luces; transparente premultiplicado.
Shader "PickABoo/PortalVortice"
{
    Properties
    {
        [HDR] _ColorCentro ("Color del centro", Color) = (0.05, 0.25, 1.2, 1)
        [HDR] _ColorBorde ("Color del borde", Color) = (0.6, 1.6, 3, 1)
        _Abierto ("Abierto (lo controla el script)", Range(0, 1.3)) = 1
        _Brillo ("Brillo extra (aviso)", Range(0, 3)) = 0
        _Giro ("Velocidad de giro", Range(0, 12)) = 2.5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "PortalVortice"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ColorCentro, _ColorBorde;
                half _Abierto, _Brillo, _Giro;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert (Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv;
                return o;
            }

            float Hash (float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Ruido (float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash(i), b = Hash(i + float2(1, 0)), c = Hash(i + float2(0, 1)), d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm (float2 p)
            {
                float v = 0.0, a = 0.5;
                for (int k = 0; k < 4; k++) { v += a * Ruido(p); p = p * 2.03 + 17.1; a *= 0.5; }
                return v;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.uv * 2.0 - 1.0;            // -1..1
                float r = length(uv) * 1.15;              // el quad deja sitio al halo
                float a = atan2(uv.y, uv.x);
                float t = _Time.y;

                // borde ondulante que se mueve
                float onda = 0.045 * sin(a * 5.0 + t * 3.1) + 0.03 * sin(a * 9.0 - t * 4.3) + 0.05 * (Ruido(float2(a * 2.0 + t * 1.5, t)) - 0.5);
                float borde = max(0.001, (0.9 + onda) * _Abierto);
                float dentro = 1.0 - smoothstep(borde - 0.04, borde, r);

                // remolino: vetas que giran hacia dentro (ruido sobre cos/sin para no tener costura)
                float giro = a + (1.0 - r / borde) * 5.0 - t * _Giro;
                float2 p = float2(cos(giro), sin(giro)) * (r / borde) * 3.0;
                float vetas = Fbm(p + float2(t * 0.3, -t * 0.2));
                vetas = smoothstep(0.3, 0.85, vetas);
                float rn = saturate(r / borde);

                float3 col = lerp(_ColorCentro.rgb, _ColorBorde.rgb * 0.75, rn * rn);
                col *= 0.55 + 1.1 * vetas;
                col += _ColorBorde.rgb * exp(-rn * 7.0) * 0.6;                 // ojo brillante en el centro
                float aro = exp(-abs(r - borde) * 22.0);                         // borde muy brillante
                float halo = exp(-max(r - borde, 0.0) * 14.0) * (1.0 - dentro);
                col = col * dentro + (_ColorBorde.rgb * 1.4 + 0.4) * aro + _ColorBorde.rgb * halo * 0.45;
                col *= 1.0 + _Brillo;

                // fuera del aura todo a 0: sin recuadro en el borde del quad
                float fin = (1.0 - smoothstep(borde + 0.08, borde + 0.22, r)) * step(r, 1.05);
                float alfa = saturate(dentro * 0.92 + aro * 0.6 + halo * 0.3) * fin;
                float on = step(0.001, _Abierto);
                return half4(col * fin * on, alfa * on);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
