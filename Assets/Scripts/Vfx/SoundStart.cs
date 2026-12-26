using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Starts sounds where they actually begin. Many swing and hit sounds open with a few dozen milliseconds of near
    /// silence or a slow swell, which on top of the audio buffer makes them land late against what is seen; the quiet
    /// opening is skipped so the sound starts as the effect appears.
    /// </summary>
    public static class SoundStart
    {
        // Where the sound is taken to begin: its loudness first reaches this share of its loudest.
        const float Threshold = 0.3f;
        // Started a little before that, so the onset itself is kept.
        const float Before = 0.008f;
        // Never more than this is cut, so slow swells keep their build.
        const float Longest = 0.08f;
        // Loudness is judged over this long, so one stray sample does not count.
        const float Window = 0.005f;

        static readonly Dictionary<AudioClip, int> s_skip = new Dictionary<AudioClip, int>();

        /// <summary>Plays the source's clip from where it is heard.</summary>
        public static void Play(AudioSource source)
        {
            if (source == null || source.clip == null) return;
            int skip = SkipOf(source.clip);
            source.Play();
            if (skip > 0) source.timeSamples = skip;
        }

        /// <summary>How many samples of quiet opening the clip has, worked out once per clip.</summary>
        static int SkipOf(AudioClip clip)
        {
            if (s_skip.TryGetValue(clip, out int skip)) return skip;
            if (clip.loadState != AudioDataLoadState.Loaded)
            {
                // Not ready yet: it plays from the start this once.
                clip.LoadAudioData();
                return 0;
            }

            int channels = Mathf.Max(1, clip.channels), frames = clip.samples;
            var data = new float[frames * channels];
            if (!clip.GetData(data, 0))
            {
                s_skip[clip] = 0;
                return 0;
            }

            // A short running average of the loudness, one value per frame.
            int window = Mathf.Max(1, Mathf.RoundToInt(clip.frequency * Window));
            var loud = new float[frames];
            float sum = 0f, loudest = 0f;
            for (int i = 0; i < frames; i++)
            {
                float peak = 0f;
                for (int c = 0; c < channels; c++) peak = Mathf.Max(peak, Mathf.Abs(data[i * channels + c]));
                loud[i] = peak;
                sum += peak;
                if (i >= window) sum -= loud[i - window];
                float average = sum / Mathf.Min(i + 1, window);
                loudest = Mathf.Max(loudest, average);
            }

            skip = 0;
            if (loudest > 0f)
            {
                sum = 0f;
                for (int i = 0; i < frames; i++)
                {
                    sum += loud[i];
                    if (i >= window) sum -= loud[i - window];
                    if (sum / Mathf.Min(i + 1, window) < loudest * Threshold) continue;
                    // The window trails the onset by its own length.
                    int onset = i - window - Mathf.RoundToInt(clip.frequency * Before);
                    skip = Mathf.Clamp(onset, 0, Mathf.RoundToInt(clip.frequency * Longest));
                    break;
                }
            }
            s_skip[clip] = skip;
            return skip;
        }
    }
}
