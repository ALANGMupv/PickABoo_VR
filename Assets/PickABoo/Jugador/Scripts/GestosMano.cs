using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

namespace PickABoo.Jugador
{
    /// <summary>
    /// Lo que hace cada gesto de una mano detectada por las gafas (sin mando). Los gestos los reconocen los
    /// StaticHandGesture y <see cref="GestoEstable"/> hijos (Hand Shape / Hand Pose, como en el PDF "09-detección de
    /// manos" del profesor), que llaman a estos métodos desde sus eventos. El teletransporte lleva su propio gesto
    /// (<see cref="TeletransporteMano"/>).
    /// Va en Left/Right Hand junto a <see cref="ManoMando"/>.
    /// </summary>
    public class GestosMano : MonoBehaviour
    {
        public ManoMando mano;
        [Tooltip("Raíz del teletransporte por gesto. Se apaga si la mano está ocupada o no se puede mover el jugador")]
        public GameObject teletransporte;
        [Tooltip("Segundos mínimos entre un giro y el siguiente")]
        public float pausaEntreGiros = 0.4f;
        [Tooltip("Segundos mínimos entre abrir y cerrar la pausa por gestos (de cualquier mano)")]
        public float pausaEntrePausas = 1f;

        XROrigin m_Origen;
        SnapTurnProvider m_Giro;
        TeleportationProvider m_Teletransporte;
        TeletransporteMano m_Rayo;
        static float s_SiguienteGiro, s_SiguientePausa; // comunes a las dos manos

        void Awake()
        {
            s_SiguienteGiro = s_SiguientePausa = 0f;
            m_Origen = GetComponentInParent<XROrigin>();
            m_Rayo = teletransporte.GetComponent<TeletransporteMano>();
            m_Giro = m_Origen.GetComponentInChildren<SnapTurnProvider>(true);
            m_Teletransporte = m_Origen.GetComponentInChildren<TeleportationProvider>(true);
        }

        void OnEnable() => teletransporte.SetActive(false); // por si se perdió la mano a mitad de un teletransporte

        void Update()
        {
            // en pausa, en el viaje guiado y en el vídeo 360 el proveedor está desactivado
            bool puede = !mano.Ocupada && m_Teletransporte && m_Teletransporte.isActiveAndEnabled;
            if (puede != teletransporte.activeSelf) teletransporte.SetActive(puede);
        }

        /// <summary>Pulgar hacia fuera: gira hacia el lado de esta mano.</summary>
        public void GirarHaciaFuera() => Girar(mano.derecha ? 1 : -1);
        /// <summary>Pulgar hacia dentro: gira hacia el lado contrario.</summary>
        public void GirarHaciaDentro() => Girar(mano.derecha ? -1 : 1);

        // Un giro por gesto: para volver a girar hay que deshacerlo y repetirlo
        void Girar(int sentido)
        {
            if (Time.unscaledTime < s_SiguienteGiro || mano.Ocupada || !m_Giro || !m_Giro.isActiveAndEnabled) return;
            s_SiguienteGiro = Time.unscaledTime + pausaEntreGiros;
            m_Origen.RotateAroundCameraUsingOriginUp(sentido * m_Giro.turnAmount);
        }

        /// <summary>Cuernos (o el gesto de menú de las gafas): abre o cierra el menú de pausa.</summary>
        public void Pausa()
        {
            // apuntando para teletransportarse, el pellizco puede parecerse al gesto de menú de las gafas
            if (mano.Ocupada || m_Rayo.Apuntando || Time.unscaledTime < s_SiguientePausa) return;
            var pausa = FindFirstObjectByType<MenuPausa.MenuPausa>();
            if (!pausa) return;
            s_SiguientePausa = Time.unscaledTime + pausaEntrePausas;
            pausa.Alternar();
        }

        /// <summary>Pulgar arriba: usa lo que sostiene la otra mano (jugar en el móvil, pasar página del libro).</summary>
        public void UsarObjeto()
        {
            foreach (var otra in m_Origen.GetComponentsInChildren<ManoMando>())
                if (otra.derecha != mano.derecha && otra.Ocupada) { otra.Activar(); break; }
        }
    }
}
