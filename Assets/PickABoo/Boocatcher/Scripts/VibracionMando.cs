using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PickABoo.Captura
{
    /// <summary>
    /// Vibración del mando que sujeta algo. <see cref="Pulso"/> es un golpe suelto;
    /// <see cref="Continuo"/> se llama cada frame y mantiene una vibración (se reenvía cada poco).
    /// Un pulso no lo tapa la vibración continua hasta que termina.
    /// </summary>
    public static class VibracionMando
    {
        const float k_Intervalo = 0.05f;   // cada cuánto se reenvía la vibración continua
        const float k_Duracion = 0.08f;    // un poco más que el intervalo para que no haya huecos

        static readonly Dictionary<HapticImpulsePlayer, float> s_Libre = new Dictionary<HapticImpulsePlayer, float>();

        public static HapticImpulsePlayer Buscar(IXRInteractor interactor) =>
            interactor != null && interactor.transform != null ? interactor.transform.GetComponentInParent<HapticImpulsePlayer>() : null;

        public static void Pulso(IXRInteractor interactor, float amplitud, float duracion)
        {
            var h = Buscar(interactor);
            if (h == null || amplitud <= 0f) return;
            h.SendHapticImpulse(Mathf.Clamp01(amplitud), duracion);
            s_Libre[h] = Time.unscaledTime + duracion;
        }

        public static void Continuo(IXRInteractor interactor, float amplitud)
        {
            var h = Buscar(interactor);
            if (h == null || amplitud <= 0.01f) return;
            float ahora = Time.unscaledTime;
            if (s_Libre.TryGetValue(h, out var libre) && ahora < libre) return;
            h.SendHapticImpulse(Mathf.Clamp01(amplitud), k_Duracion);
            s_Libre[h] = ahora + k_Intervalo;
        }
    }
}
