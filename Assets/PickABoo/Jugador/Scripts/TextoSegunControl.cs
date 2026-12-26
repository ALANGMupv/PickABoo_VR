using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs;

namespace PickABoo.Jugador
{
    /// <summary>Cambia una indicación según se juegue con mandos o con las manos.</summary>
    [RequireComponent(typeof(TMP_Text))]
    public class TextoSegunControl : MonoBehaviour
    {
        [TextArea] public string conMandos;
        [TextArea] public string conManos;

        TMP_Text m_Texto;
        bool m_Manos;

        void Awake() { m_Texto = GetComponent<TMP_Text>(); }
        void OnEnable() => Poner(ConManos);
        void Update() { if (ConManos != m_Manos) Poner(ConManos); }

        static bool ConManos => XRInputModalityManager.currentInputMode.Value == XRInputModalityManager.InputMode.TrackedHand;

        void Poner(bool manos)
        {
            m_Manos = manos;
            m_Texto.text = manos ? conManos : conMandos;
        }
    }
}
