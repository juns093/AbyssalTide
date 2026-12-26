using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// While the gunner's eye potion works, whatever flies or falls at the player crawls: projectiles near the player
    /// move at a fraction of their speed. Only the player's own view of things slows; nothing else does.
    /// </summary>
    public static class BulletTime
    {
        const float Reach = 30f;
        static float s_until = float.NegativeInfinity, s_scale = 1f;

        public static bool Active => Time.time < s_until;

        public static void Begin(float seconds, float scale)
        {
            s_until = Time.time + seconds;
            s_scale = scale;
        }

        public static void End() => s_until = float.NegativeInfinity;

        /// <summary>How fast something at this point moves just now: slowed only near the player.</summary>
        public static float ScaleAt(Vector3 point)
        {
            if (!Active) return 1f;
            PlayerCharacter player = PlayerCharacter.Local;
            if (player == null || (player.transform.position - point).sqrMagnitude > Reach * Reach) return 1f;
            return s_scale;
        }
    }
}
