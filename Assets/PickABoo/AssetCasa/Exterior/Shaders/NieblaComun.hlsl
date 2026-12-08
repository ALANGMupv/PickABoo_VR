// Niebla compartida por los shaders del exterior (ExteriorNiebla, SueloExterior, NieblaParticula).
// Los valores son globales y los fija el componente AjustesNiebla (en el objeto Exterior),
// así árboles, suelo y partículas usan siempre la misma niebla.
// Solo la aplican los materiales del exterior: el interior de la casa no se ve afectado.
#ifndef PICKABOO_NIEBLA_COMUN_INCLUDED
#define PICKABOO_NIEBLA_COMUN_INCLUDED

half4 _PB_ColorNiebla;      // rgb: color de la niebla
float4 _PB_NieblaParams;    // x: densidad, y: inicio (m), z: altura del suelo, w: caída con la altura (m)
float4 _PB_NieblaParams2;   // x: extra a ras de suelo

// Cantidad de niebla (0..1) para un punto del mundo.
float FactorNiebla(float3 posWS)
{
    float dist = max(distance(posWS, _WorldSpaceCameraPos) - _PB_NieblaParams.y, 0);
    float altura = exp(-max(posWS.y - _PB_NieblaParams.z, 0) / max(_PB_NieblaParams.w, 0.01));
    return saturate(1 - exp(-dist * _PB_NieblaParams.x * (1 + altura * _PB_NieblaParams2.x)));
}

half3 AplicarNiebla(half3 color, float3 posWS)
{
    return lerp(color, _PB_ColorNiebla.rgb, FactorNiebla(posWS));
}

#endif
