using UnityEngine.XR.Hands;
using UnityEngine.XR.Hands.Gestures;

namespace PickABoo.Jugador
{
    /// <summary>
    /// Cuernos (pausa): índice y meñique más estirados que el corazón y el anular. Compara unos dedos con otros en vez
    /// de exigir un valor fijo a cada uno, porque las gafas ven el meñique más o menos doblado según la postura.
    /// </summary>
    public static class FormaCuernos
    {
        public static bool Es(XRHand mano)
        {
            if (!Curva(mano, XRHandFingerID.Index, out float indice) || !Curva(mano, XRHandFingerID.Middle, out float corazon) ||
                !Curva(mano, XRHandFingerID.Ring, out float anular) || !Curva(mano, XRHandFingerID.Little, out float menique)) return false;
            return indice < 0.6f && menique < 0.82f && corazon > 0.45f && anular > 0.4f
                && corazon - indice > 0.2f && anular - menique > 0.18f;
        }

        // 0: estirado, 1: cerrado
        public static bool Curva(XRHand mano, XRHandFingerID dedo, out float curva) =>
            mano.CalculateFingerShape(dedo, XRFingerShapeTypes.FullCurl).TryGetFullCurl(out curva);
    }
}
