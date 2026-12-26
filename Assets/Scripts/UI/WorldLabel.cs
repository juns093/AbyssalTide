using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Names a greybox object on screen until it has real art.</summary>
    public sealed class WorldLabel : MonoBehaviour
    {
        public string Text = "Label";
        [Min(0f)] public float VisibleDistance = 35f;
    }
}
