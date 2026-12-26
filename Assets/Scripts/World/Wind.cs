using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// The wind over the sea: it keeps to one way, picked at random, for twenty minutes, then turns to another; it
    /// wavers a little all the while and comes in gusts. A ship sails fastest with the wind on its
    /// quarter, well enough with it abeam or right behind, and hardly at all heading into it.
    /// </summary>
    public static class Wind
    {
        /// <summary>How long the wind keeps to one way before it turns to another, picked at random.</summary>
        const float Spell = 20f * 60f;
        /// <summary>How long the turn from one way to the next takes.</summary>
        const float Turn = 90f;

        static float s_seed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Begin() => s_seed = Random.Range(0f, 1000f);

        /// <summary>The way of one spell, in degrees: the same every time it is asked for.</summary>
        static float WayOf(int spell)
        {
            float h = Mathf.Sin((spell + s_seed) * 12.9898f) * 43758.5453f;
            return (h - Mathf.Floor(h)) * 360f;
        }

        /// <summary>Where it blows towards now, in degrees from north (+z).</summary>
        public static float Angle
        {
            get
            {
                float t = Time.time;
                int spell = Mathf.FloorToInt(t / Spell);
                float into = t - spell * Spell;
                float way = WayOf(spell);
                // Turns the short way round from the last spell's way, early in this one.
                if (spell > 0 && into < Turn)
                    way = WayOf(spell - 1) + Mathf.DeltaAngle(WayOf(spell - 1), way) * Mathf.SmoothStep(0f, 1f, into / Turn);
                return way + 8f * Mathf.Sin(t / 47f + 1.3f) + 4f * Mathf.Sin(t / 13f);
            }
        }

        /// <summary>The way it blows, level.</summary>
        public static Vector3 Direction => Quaternion.Euler(0f, Angle, 0f) * Vector3.forward;

        /// <summary>0.7 in a lull to 1 in a gust.</summary>
        public static float Strength
        {
            get
            {
                float t = Time.time;
                return Mathf.Clamp01(0.85f + 0.1f * Mathf.Sin(t / 23f) + 0.06f * Mathf.Sin(t / 7.3f + 2f));
            }
        }

        /// <summary>
        /// Share of a ship's top speed with its bow pointing this way: 0.12 head to wind, rising through a close reach
        /// to the most on the quarter, a little less dead before it.
        /// </summary>
        public static float PointOfSail(Vector3 bow)
        {
            bow.y = 0f;
            float off = Vector3.Angle(bow, -Direction); // 0: the wind comes from right ahead.
            if (off < 30f) return 0.12f;
            if (off < 55f) return Mathf.Lerp(0.12f, 0.6f, (off - 30f) / 25f);
            if (off < 95f) return Mathf.Lerp(0.6f, 0.9f, (off - 55f) / 40f);
            if (off < 140f) return Mathf.Lerp(0.9f, 1f, (off - 95f) / 45f);
            return Mathf.Lerp(1f, 0.85f, (off - 140f) / 40f);
        }
    }
}
