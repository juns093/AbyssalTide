using System;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Thrown along an arc. Goes off on the first thing it touches and tells its thrower where.</summary>
    public sealed class ElementBomb : MonoBehaviour
    {
        const float Gravity = 22f, Radius = 0.16f, MaxFlight = 3f, Tumble = 540f;

        Transform _owner;
        Vector3 _velocity;
        Action<Vector3> _explode;
        float _time;

        public void Throw(Transform owner, Vector3 target, float speed, Action<Vector3> explode)
        {
            _owner = owner;
            _explode = explode;
            Vector3 gap = target - transform.position;
            float flight = Mathf.Clamp(gap.magnitude / speed, 0.2f, 1.2f);
            _velocity = gap / flight + Vector3.up * (0.5f * Gravity * flight);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (_explode == null || dt <= 0f) return;
            _time += dt;

            _velocity += Vector3.down * (Gravity * dt);
            Vector3 step = _velocity * dt;
            if (AimQuery.SphereCast(new Ray(transform.position, step), Radius, step.magnitude, _owner, out Vector3 point))
            {
                Explode(point);
                return;
            }

            transform.position += step;
            transform.Rotate(Tumble * dt, 0f, 0f, UnityEngine.Space.Self);
            if (_time >= MaxFlight) Explode(transform.position);
        }

        void Explode(Vector3 point)
        {
            Action<Vector3> explode = _explode;
            _explode = null;
            // Leave the trail behind to fade on its own.
            foreach (TrailRenderer trail in GetComponentsInChildren<TrailRenderer>())
            {
                trail.transform.SetParent(null, true);
                trail.autodestruct = true;
            }
            Destroy(gameObject);
            explode(point);
        }
    }
}
