using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Freezes one character for a moment. Global time scale is never touched, so other
    /// players keep moving when this becomes multiplayer.
    /// </summary>
    public sealed class HitStop : MonoBehaviour
    {
        float _until;

        public bool IsFrozen => Time.time < _until;
        /// <summary>Moves on real time while the world is slowed, for a cutscene.</summary>
        public bool Unscaled { get; set; }
        public float DeltaTime => Unscaled ? Mathf.Min(Time.unscaledDeltaTime, 0.05f) : IsFrozen ? 0f : Time.deltaTime;

        public void Play(float seconds) => _until = Mathf.Max(_until, Time.time + seconds);
    }
}
