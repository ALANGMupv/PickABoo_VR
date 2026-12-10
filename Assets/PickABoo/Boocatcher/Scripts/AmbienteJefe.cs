using System.Collections.Generic;
using StealthGame;
using UnityEngine;

namespace PickABoo.Captura
{
    /// <summary>
    /// Luces de la sala durante una pelea de jefe: parpadeo fuerte en la entrada, sala en penumbra
    /// con un tinte del color del jefe durante la pelea, y todo como estaba al acabar.
    /// Respeta las <see cref="LightFlicker"/> de la casa (les escala su rango de intensidad).
    /// </summary>
    public static class AmbienteJefe
    {
        struct Luz { public float intensidad; public Color color; }
        struct Parpadeo { public float min, max; }

        static readonly Dictionary<Light, Luz> s_Luces = new Dictionary<Light, Luz>();
        static readonly Dictionary<LightFlicker, Parpadeo> s_Parpadeos = new Dictionary<LightFlicker, Parpadeo>();
        static Color s_Ambiente;
        static bool s_Guardado;

        public static bool Activo => s_Guardado;

        /// <summary>Guarda cómo están las luces (una vez por pelea).</summary>
        public static void Guardar()
        {
            if (s_Guardado) return;
            s_Luces.Clear();
            s_Parpadeos.Clear();
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type != LightType.Directional || l.intensity > 0f) s_Luces[l] = new Luz { intensidad = l.intensity, color = l.color };
            foreach (var p in Object.FindObjectsByType<LightFlicker>(FindObjectsSortMode.None))
                s_Parpadeos[p] = new Parpadeo { min = p.lightIntensityMin, max = p.lightIntensityMax };
            s_Ambiente = RenderSettings.ambientLight;
            s_Guardado = true;
        }

        /// <summary>factor 1 = como estaban; tinte se mezcla en el color de las luces.</summary>
        public static void Fijar(float factor, Color tinte, float mezclaTinte)
        {
            if (!s_Guardado) return;
            foreach (var kv in s_Luces)
            {
                if (kv.Key == null) continue;
                kv.Key.intensity = kv.Value.intensidad * factor;
                kv.Key.color = Color.Lerp(kv.Value.color, tinte, mezclaTinte);
            }
            foreach (var kv in s_Parpadeos)
            {
                if (kv.Key == null) continue;
                kv.Key.lightIntensityMin = kv.Value.min * factor;
                kv.Key.lightIntensityMax = kv.Value.max * factor;
            }
            RenderSettings.ambientLight = Color.Lerp(s_Ambiente, s_Ambiente * tinte, mezclaTinte) * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(factor));
        }

        /// <summary>Deja todo como estaba.</summary>
        public static void Restaurar()
        {
            if (!s_Guardado) return;
            foreach (var kv in s_Luces)
                if (kv.Key != null) { kv.Key.intensity = kv.Value.intensidad; kv.Key.color = kv.Value.color; }
            foreach (var kv in s_Parpadeos)
                if (kv.Key != null) { kv.Key.lightIntensityMin = kv.Value.min; kv.Key.lightIntensityMax = kv.Value.max; }
            RenderSettings.ambientLight = s_Ambiente;
            s_Luces.Clear();
            s_Parpadeos.Clear();
            s_Guardado = false;
        }
    }
}
