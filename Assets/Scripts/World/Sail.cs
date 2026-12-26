using UnityEngine;

namespace AbyssalTide
{
    /// <summary>A sail the ship sets and furls.</summary>
    public abstract class Sail : MonoBehaviour
    {
        /// <summary>0 furled under the yard, 1 fully set.</summary>
        public float Level { get; set; }
        /// <summary>0 hanging slack, 1 full of wind.</summary>
        public float Fill { get; set; } = 1f;
    }
}
