using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// The arms of a body by themselves, moved by the same bones, drawn only for the eyes they belong to. Cut out of
    /// the body's mesh by the menu AbyssalTide/Bake First Person Arms.
    /// </summary>
    [RequireComponent(typeof(SkinnedMeshRenderer))]
    public sealed class FirstPersonArms : MonoBehaviour
    {
        public void Show(bool shown) => GetComponent<SkinnedMeshRenderer>().enabled = shown;
    }
}
