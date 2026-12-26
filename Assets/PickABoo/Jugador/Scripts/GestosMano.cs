using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

namespace PickABoo.Jugador
{
    /// <summary>
    /// Lo que hace cada gesto de una mano detectada por las gafas (sin mando). Los gestos los reconocen los
    /// StaticHandGesture hijos (Hand Shape / Hand Pose, como en el PDF "09-detección de manos" del profesor),
    /// que llaman a estos métodos desde sus eventos. El teletransporte lleva su propio gesto (TeleportHandGesture).
    /// Va en Left/Right Hand junto a <see cref="ManoMando"/>.
    /// </summary>
    public class GestosMano : MonoBehaviour
    {
        public ManoMando mano;
        [Tooltip("Raíz del teletransporte por gesto. Se apaga si la mano está ocupada o no se puede mover el jugador")]
        public GameObject teletransporte;
        [Tooltip("Mueve el rayo del teletransporte (la muestra lo congela mientras se elige la dirección)")]
        public TrackedPoseDriver seguimientoRayo;
        [Tooltip("Mientras se mantiene el gesto de girar, segundos entre un giro y el siguiente")]
        public float repeticionGiro = 0.7f;

        XROrigin m_Origen;
        SnapTurnProvider m_Giro;
        TeleportationProvider m_Teletransporte;
        int m_Sentido;
        float m_SiguienteGiro;

        void Awake()
        {
            m_Origen = GetComponentInParent<XROrigin>();
            m_Giro = m_Origen.GetComponentInChildren<SnapTurnProvider>(true);
            m_Teletransporte = m_Origen.GetComponentInChildren<TeleportationProvider>(true);
        }

        void OnEnable() => ApagarTeletransporte(); // por si se perdió la mano a mitad de un teletransporte
        void OnDisable() => m_Sentido = 0;

        void Update()
        {
            // en pausa, en el viaje guiado y en el vídeo 360 el proveedor está desactivado
            bool puede = !mano.Ocupada && m_Teletransporte && m_Teletransporte.isActiveAndEnabled;
            if (puede != teletransporte.activeSelf)
            {
                if (puede) teletransporte.SetActive(true); else ApagarTeletransporte();
            }

            if (m_Sentido != 0 && Time.time >= m_SiguienteGiro) Girar();
        }

        void ApagarTeletransporte()
        {
            teletransporte.SetActive(false);
            // el gesto de la muestra apaga el agarre mientras apunta y solo lo devuelve al cancelar
            if (mano.interactor) mano.interactor.enabled = true;
            if (seguimientoRayo) seguimientoRayo.enabled = true;
        }

        void Girar()
        {
            m_SiguienteGiro = Time.time + repeticionGiro;
            if (mano.Ocupada || !m_Giro || !m_Giro.isActiveAndEnabled) return;
            m_Origen.RotateAroundCameraUsingOriginUp(m_Sentido * m_Giro.turnAmount);
        }

        /// <summary>Pulgar hacia fuera: gira hacia el lado de esta mano.</summary>
        public void GirarHaciaFuera() => EmpezarGiro(mano.derecha ? 1 : -1);
        /// <summary>Pulgar hacia dentro: gira hacia el lado contrario.</summary>
        public void GirarHaciaDentro() => EmpezarGiro(mano.derecha ? -1 : 1);
        public void PararGiro() => m_Sentido = 0;

        void EmpezarGiro(int sentido) { m_Sentido = sentido; m_SiguienteGiro = 0f; }

        /// <summary>Cuernos (o el gesto de menú de las gafas): abre o cierra el menú de pausa.</summary>
        public void Pausa()
        {
            if (mano.Ocupada) return;
            var pausa = FindFirstObjectByType<MenuPausa.MenuPausa>();
            if (pausa) pausa.Alternar();
        }

        /// <summary>Pulgar arriba: usa lo que sostiene la otra mano (jugar en el móvil, pasar página del libro).</summary>
        public void UsarObjeto()
        {
            foreach (var otra in m_Origen.GetComponentsInChildren<ManoMando>())
                if (otra.derecha != mano.derecha && otra.Ocupada) { otra.Activar(); break; }
        }
    }
}
