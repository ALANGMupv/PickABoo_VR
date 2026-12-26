using System.Collections.Generic;
using PickABoo.Menu;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

namespace PickABoo.Jugador
{
    /// <summary>
    /// Lo que hace cada gesto de una mano detectada por las gafas (sin mando). Los gestos los reconocen los
    /// <see cref="GestoEstable"/> hijos (Hand Shape / Hand Pose, como en el PDF "09-detección de
    /// manos" del profesor), que llaman a estos métodos desde sus eventos. El teletransporte lleva su propio gesto
    /// (<see cref="TeletransporteMano"/>).
    /// Solo actúa un gesto a la vez: mientras se apunta para teletransportarse, justo después de cualquier gesto o con
    /// algo en la mano, los demás no cuentan (ver <see cref="Puede"/>).
    /// Va en Left/Right Hand junto a <see cref="ManoMando"/>.
    /// </summary>
    public class GestosMano : MonoBehaviour
    {
        public ManoMando mano;
        public PellizcoEstable pellizco;
        [Tooltip("Desde dónde apunta la mano (Aim Pose)")]
        public Transform apuntado;
        [Tooltip("Raíz del teletransporte por gesto. Se apaga si la mano está ocupada o no se puede mover el jugador")]
        public GameObject teletransporte;
        [Tooltip("Segundos sin admitir otro gesto después de girar")]
        public float pausaEntreGiros = 0.35f;
        [Tooltip("Segundos mínimos entre abrir y cerrar la pausa por gestos (de cualquier mano)")]
        public float pausaEntrePausas = 1f;

        XROrigin m_Origen;
        SnapTurnProvider m_Giro;
        TeleportationProvider m_Teletransporte;
        TeletransporteMano m_Rayo;
        // comunes a las dos manos
        static readonly List<GestosMano> s_Manos = new List<GestosMano>();
        static float s_LibreDesde, s_SiguientePausa;

        void Awake()
        {
            s_LibreDesde = s_SiguientePausa = 0f;
            m_Origen = GetComponentInParent<XROrigin>();
            m_Rayo = teletransporte.GetComponent<TeletransporteMano>();
            m_Giro = m_Origen.GetComponentInChildren<SnapTurnProvider>(true);
            m_Teletransporte = m_Origen.GetComponentInChildren<TeleportationProvider>(true);
        }

        void OnEnable()
        {
            s_Manos.Add(this);
            teletransporte.SetActive(false); // por si se perdió la mano a mitad de un teletransporte
        }

        void OnDisable() => s_Manos.Remove(this);

        /// <summary>Durante estos segundos ninguna mano admite gestos.</summary>
        public static void Reservar(float segundos) => s_LibreDesde = Mathf.Max(s_LibreDesde, Time.unscaledTime + segundos);

        /// <summary>
        /// Moverse (girar, pausa, teletransporte): solo con las dos manos libres.
        /// Usar: solo si la otra mano sostiene algo. Ninguno de los dos mientras alguna mano apunta para teletransportarse.
        /// Pausa: basta con que esta mano esté libre y ninguna esté pellizcando el destino.
        /// </summary>
        public bool Puede(GestoEstable.Grupo grupo)
        {
            if (Time.unscaledTime < s_LibreDesde) return false;
            bool otraOcupada = false;
            foreach (var m in s_Manos)
            {
                if (grupo == GestoEstable.Grupo.Pausa ? m.m_Rayo.Viajando : m.m_Rayo.Apuntando) return false;
                if (m != this && m.mano.Ocupada) otraOcupada = true;
            }
            if (grupo == GestoEstable.Grupo.Pausa) return !mano.Ocupada;
            return !mano.Ocupada && otraOcupada == (grupo == GestoEstable.Grupo.Usar);
        }

        void Update()
        {
            // en pausa, en el viaje guiado y en el vídeo 360 el proveedor está desactivado
            bool puede = !mano.Ocupada && m_Teletransporte && m_Teletransporte.isActiveAndEnabled;
            if (puede != teletransporte.activeSelf) teletransporte.SetActive(puede);
            if (pellizco.ReadWasPerformedThisFrame()) TocarLibro();
        }

        /// <summary>Pulgar hacia fuera: gira hacia el lado de esta mano.</summary>
        public void GirarHaciaFuera() => Girar(mano.derecha ? 1 : -1);
        /// <summary>Pulgar hacia dentro: gira hacia el lado contrario.</summary>
        public void GirarHaciaDentro() => Girar(mano.derecha ? -1 : 1);

        // Un giro por gesto: para volver a girar hay que deshacerlo y repetirlo
        void Girar(int sentido)
        {
            if (!m_Giro || !m_Giro.isActiveAndEnabled) return;
            Reservar(pausaEntreGiros);
            m_Origen.RotateAroundCameraUsingOriginUp(sentido * m_Giro.turnAmount);
        }

        /// <summary>Cuernos: abre o cierra el menú de pausa.</summary>
        public void Pausa()
        {
            if (Time.unscaledTime < s_SiguientePausa) return;
            var pausa = FindFirstObjectByType<MenuPausa.MenuPausa>();
            if (!pausa) return;
            s_SiguientePausa = Time.unscaledTime + pausaEntrePausas;
            Reservar(0.6f);
            pausa.Alternar();
        }

        /// <summary>Gesto de menú de las gafas (palma izquierda hacia la cara y pellizco). Solo con las dos manos libres.</summary>
        public void PausaGafas() { if (Puede(GestoEstable.Grupo.Moverse)) Pausa(); }

        // El libro que sostiene la otra mano, si lo hay
        LibroInstrucciones LibroEnLaOtra()
        {
            foreach (var m in s_Manos)
                if (m != this && m.mano.Objeto && m.mano.Objeto.TryGetComponent(out LibroInstrucciones libro)) return libro;
            return null;
        }

        // Pellizcar una página (tocándola o apuntándola): la derecha avanza y la izquierda retrocede
        void TocarLibro()
        {
            if (mano.Ocupada) return;
            var libro = LibroEnLaOtra();
            if (!libro) return;
            Vector3 punto = m_Origen.CameraFloorOffsetObject.transform.TransformPoint(pellizco.Punto);
            if (libro.PasarDonde(punto, new Ray(apuntado.position, apuntado.forward))) Reservar(0.6f);
        }

        /// <summary>Pulgar arriba: usa lo que sostiene la otra mano (jugar en el móvil, pasar página del libro).</summary>
        public void UsarObjeto()
        {
            foreach (var otra in m_Origen.GetComponentsInChildren<ManoMando>())
                if (otra.derecha != mano.derecha && otra.Ocupada) { otra.Activar(); break; }
        }

        /// <summary>Pulgar abajo: vuelve a la página anterior si la otra mano sostiene el libro.</summary>
        public void VolverAtras()
        {
            var libro = LibroEnLaOtra();
            if (libro) libro.Anterior();
        }
    }
}
