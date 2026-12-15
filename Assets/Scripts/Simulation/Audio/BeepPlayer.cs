using UnityEngine;

namespace TechnicalAssessment.Simulation.Audio
{
    /// <summary>
    /// The meter's sounds: a high confirmation beep when a reading is recorded, and a low error
    /// buzz (plus a short vibration on phones) when the probes are on the wrong wires.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public sealed class BeepPlayer : MonoBehaviour
    {
        [SerializeField] private AudioClip beep;
        [SerializeField, Range(0f, 1f)] private float volume = 0.9f;

        [Header("Wrong placement")]
        [SerializeField] private AudioClip errorBuzz;
        [SerializeField, Range(0f, 1f)] private float errorVolume = 0.8f;

        [Tooltip("Also vibrate the phone on a wrong placement (mobile only).")]
        [SerializeField] private bool vibrateOnError = true;

        private AudioSource source;

        private void Awake()
        {
            source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f; // UI-style sound, same loudness wherever the camera is
        }

        public void Play()
        {
            if (beep != null) source.PlayOneShot(beep, volume);
        }

        public void PlayError()
        {
            if (errorBuzz != null) source.PlayOneShot(errorBuzz, errorVolume);
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            if (vibrateOnError) Handheld.Vibrate();
#endif
        }
    }
}
