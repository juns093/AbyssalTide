using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Over-the-shoulder camera that slides in when something blocks the view.</summary>
    public sealed class ShoulderCamera : MonoBehaviour
    {
        static readonly RaycastHit[] s_hits = new RaycastHit[16];

        [SerializeField] Transform target;
        [SerializeField] PlayerInputReader input;
        [SerializeField] float pivotHeight = 1.6f;
        [SerializeField] float shoulderOffset = 0.75f;
        [SerializeField] float distance = 3.4f;
        [SerializeField] float collisionRadius = 0.2f;
        [SerializeField] float returnSpeed = 8f;

        float _currentDistance;

        void OnEnable() => _currentDistance = distance;

        void LateUpdate()
        {
            Quaternion rotation = Quaternion.Euler(input.Pitch, input.Yaw, 0f);
            Vector3 pivot = target.position + Vector3.up * pivotHeight;

            Vector3 right = rotation * Vector3.right;
            Vector3 shoulder = pivot + right * FreeDistance(pivot, right, shoulderOffset);

            Vector3 back = rotation * Vector3.back;
            float free = FreeDistance(shoulder, back, distance);
            // Snap in so walls never cover the view, ease out so it does not pop.
            _currentDistance = free < _currentDistance
                ? free
                : Mathf.MoveTowards(_currentDistance, free, returnSpeed * Time.deltaTime);

            transform.SetPositionAndRotation(shoulder + back * _currentDistance, rotation);
        }

        /// <summary>Where this camera would stand looking this way, walls allowed for, at once without easing.</summary>
        public Pose ViewFor(float yaw, float pitch)
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 pivot = target.position + Vector3.up * pivotHeight;
            Vector3 right = rotation * Vector3.right;
            Vector3 shoulder = pivot + right * FreeDistance(pivot, right, shoulderOffset);
            Vector3 back = rotation * Vector3.back;
            return new Pose(shoulder + back * FreeDistance(shoulder, back, distance), rotation);
        }

        float FreeDistance(Vector3 origin, Vector3 direction, float max)
        {
            int count = Physics.SphereCastNonAlloc(origin, collisionRadius, direction, s_hits, max,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float free = max;
            for (int i = 0; i < count; i++)
            {
                // Characters walk through the view without pushing the camera.
                if (s_hits[i].collider is CharacterController) continue;
                // Already inside it at the start, such as a ship's rail the player leans on: it cannot be seen past anyway.
                if (s_hits[i].distance <= 0f && s_hits[i].point == Vector3.zero) continue;
                free = Mathf.Min(free, s_hits[i].distance);
            }
            return free;
        }
    }
}
