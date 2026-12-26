using UnityEngine;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>Shows where the marked place is: a pin over it, or at the edge of the screen with an arrow towards it.</summary>
    public sealed class WaypointIndicator : MonoBehaviour
    {
        const float Height = 2.4f;
        // Share of the half screen the pin may use before it is held back.
        static readonly Vector2 Reach = new Vector2(0.86f, 0.74f);

        [SerializeField] Waypoint waypoint;
        [SerializeField] Camera view;
        [Tooltip("Placed from the middle of this object's own rectangle, which fills the screen.")]
        [SerializeField] RectTransform pin;
        [SerializeField] RectTransform arrow;
        [SerializeField] float arrowDistance = 44f;
        [SerializeField] Text distance;

        void LateUpdate()
        {
            pin.gameObject.SetActive(waypoint.IsSet);
            if (!waypoint.IsSet) return;

            Vector3 seen = view.WorldToViewportPoint(waypoint.Position + Vector3.up * Height);
            var place = new Vector2(seen.x * 2f - 1f, seen.y * 2f - 1f);
            bool behind = seen.z <= 0f;
            if (behind) place = -place;

            var held = new Vector2(place.x / Reach.x, place.y / Reach.y);
            bool outside = behind || held.sqrMagnitude > 1f;
            // Straight behind there is no direction left; point down, as in "turn around".
            if (outside) place = (held.sqrMagnitude > 1e-4f ? held.normalized : Vector2.down) * Reach;

            Vector2 half = ((RectTransform)transform).rect.size * 0.5f;
            pin.anchoredPosition = place * half;
            distance.text = Mathf.RoundToInt(waypoint.Distance) + "m";

            arrow.gameObject.SetActive(outside);
            if (!outside) return;
            Vector2 towards = (place * half).normalized;
            arrow.anchoredPosition = towards * arrowDistance;
            arrow.localRotation = Quaternion.FromToRotation(Vector3.up, towards);
        }
    }
}
