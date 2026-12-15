using UnityEngine;

namespace TechnicalAssessment.Simulation.Audio
{
    /// <summary>Plays the meter's confirmation beep.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public sealed class BeepPlayer : MonoBehaviour
    {
        [SerializeField] private AudioClip beep;
        [SerializeField, Range(0f, 1f)] private float volume = 0.9f;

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
    }
}
