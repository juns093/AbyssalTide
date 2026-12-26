using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// A dock a ship can tie up at away from home. It sits where the dock leaves the shore, facing out to sea along
    /// it. A ship anchored close alongside is hauled in with its gangway reaching onto the planks, on whichever side
    /// of the dock it came up.
    /// </summary>
    public sealed class Berth : MonoBehaviour
    {
        static readonly List<Berth> s_all = new List<Berth>();
        public static IReadOnlyList<Berth> All => s_all;

        [Tooltip("Metres the dock reaches out from here.")]
        [SerializeField] float length = 30f;

        public void Setup(float dockLength) => length = dockLength;

        void OnEnable() => s_all.Add(this);
        void OnDisable() => s_all.Remove(this);

        /// <summary>
        /// Where a ship lies alongside: its gangway's foot (in the ship's own space) comes down on the middle of the
        /// planks near the outer end, and its middle lies on the side of the dock it is on now.
        /// </summary>
        public void PoseFor(Vector3 foot, Vector3 shipNow, float height, out Vector3 position, out float yaw)
        {
            Vector3 along = transform.forward;
            along.y = 0f;
            along.Normalize();
            Vector3 across = new Vector3(along.z, 0f, -along.x);
            float side = Vector3.Dot(shipNow - transform.position, across) >= 0f ? 1f : -1f;
            // The gangway's side of the ship must face the dock: towards -side * across.
            Vector3 forward = Mathf.Sign(foot.x) * side < 0f ? along : -along;
            yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Vector3 flatFoot = turn * new Vector3(foot.x, 0f, foot.z);
            // The ship's middle a little short of the dock's end, so it lies mostly along the planks.
            float middle = length - 4f;
            float landing = Mathf.Clamp(middle + Vector3.Dot(flatFoot, along), 3f, length - 1f);
            Vector3 onDock = transform.position + along * landing;
            position = onDock - flatFoot;
            position.y = height;
        }
    }
}
