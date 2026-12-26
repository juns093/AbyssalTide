using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Plays one sound when an effect appears, slightly different every time.</summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class EffectSound : MonoBehaviour
    {
        const float MinInterval = 0.045f;
        static readonly Dictionary<AudioClip, float> s_lastPlayed = new Dictionary<AudioClip, float>();

        [SerializeField] AudioClip[] clips;
        [SerializeField, Range(0f, 0.5f)] float pitchSpread = 0.1f;

        // Played as the effect appears, not a frame later.
        void OnEnable()
        {
            if (clips == null || clips.Length == 0) return;
            AudioClip clip = clips[Random.Range(0, clips.Length)];
            // Hitting a crowd should not stack the same sound into a wall of noise.
            if (s_lastPlayed.TryGetValue(clip, out float last) && Time.time >= last && Time.time - last < MinInterval) return;
            s_lastPlayed[clip] = Time.time;

            AudioSource source = GetComponent<AudioSource>();
            source.clip = clip;
            source.pitch = 1f + Random.Range(-pitchSpread, pitchSpread);
            SoundStart.Play(source);
        }
    }
}
