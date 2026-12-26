using System;
using PickABoo.Sonido;
using PickABoo.UI;
using UnityEngine;
using UnityEngine.XR;

namespace PickABoo.Sotano
{
    /// <summary>
    /// Escalera del sótano por la que no se puede volver a subir: una pared invisible frena al jugador y,
    /// al acercarse, aparece un cartel con una frase burlona distinta cada vez.
    /// Con el acceso de prueba de <see cref="PuertaSotano"/> activo, el cartel también deja volver a la casa.
    /// </summary>
    public class EscaleraCerrada : MonoBehaviour
    {
        [Serializable]
        public struct Frase
        {
            public string titulo;
            [TextArea] public string mensaje;
        }

        [Tooltip("Zona (en local) en la que se enseña el cartel")]
        public Bounds zona = new Bounds(Vector3.zero, new Vector3(2, 3, 1));
        [Tooltip("Cuánto hay que alejarse de la zona para que se cierre solo")]
        public float margenSalida = 0.35f;
        public DialogoConfirmacion dialogo;
        [Tooltip("Dónde flota el cartel. La altura se ajusta a la de los ojos")]
        public Transform puntoCartel;
        public Frase[] frases =
        {
            new Frase { titulo = "¿Ya te vas?", mensaje = "¡Si Boogie acaba de llegar!" },
            new Frase { titulo = "Esta escalera solo baja", mensaje = "Cosas de fantasmas." },
            new Frase { titulo = "Prohibido huir", mensaje = "Firmado: Boogie." },
            new Frase { titulo = "Buen intento", mensaje = "Los peldaños también están de su parte." },
        };

        static int s_Siguiente; // estático: sigue la ronda de frases aunque el sótano se vuelva a cargar
        bool m_Dentro;

        void Update()
        {
            var cam = Camera.main;
            if (!cam || !dialogo) return;
            float distancia = Mathf.Sqrt(zona.SqrDistance(transform.InverseTransformPoint(cam.transform.position)));

            if (!m_Dentro && distancia <= 0f) { m_Dentro = true; Avisar(cam.transform); }
            else if (m_Dentro && distancia > margenSalida) { m_Dentro = false; dialogo.Cerrar(); }

            if (dialogo.Abierto) Orientar(cam.transform);
        }

        void Avisar(Transform cabeza)
        {
            if (frases.Length == 0) return;
            var frase = frases[s_Siguiente++ % frases.Length];
            var puerta = PuertaSotano.Instancia;
            bool prueba = puerta && puerta.accesoDePrueba;
            dialogo.botonAceptar.gameObject.SetActive(prueba);
            Orientar(cabeza);
            dialogo.Preguntar(frase.titulo, frase.mensaje, "Volver (prueba)", () => { if (puerta) puerta.VolverACasa(); });
            AudioDemo.Efecto("sonidoCrujidoMadera", puntoCartel.position, 0.5f);
            Vibrar(XRNode.LeftHand);
            Vibrar(XRNode.RightHand);
        }

        void Orientar(Transform cabeza)
        {
            Vector3 pos = puntoCartel.position;
            pos.y = cabeza.position.y - 0.05f;
            Vector3 mirada = Vector3.ProjectOnPlane(pos - cabeza.position, Vector3.up);
            if (mirada.sqrMagnitude < 0.01f) return;
            dialogo.transform.parent.SetPositionAndRotation(pos, Quaternion.LookRotation(mirada));
        }

        static void Vibrar(XRNode mano)
        {
            var mando = InputDevices.GetDeviceAtXRNode(mano);
            if (mando.isValid) mando.SendHapticImpulse(0, 0.35f, 0.12f);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.5f);
            Gizmos.DrawWireCube(zona.center, zona.size);
        }
    }
}
