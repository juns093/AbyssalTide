using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Makes a struck body show its weight: it rattles during hit stop, then bends away and springs back.</summary>
    [RequireComponent(typeof(Health), typeof(HitStop))]
    public sealed class HitRecoil : MonoBehaviour
    {
        const float Stiffness = 260f;
        const float Damping = 16f;

        [SerializeField] Transform visual;
        [SerializeField] float rattle = 0.09f;
        [Tooltip("Degrees per second of bend for each second of hit stop.")]
        [SerializeField] float bend = 5200f;
        [SerializeField] float maxBend = 32f;

        Health _health;
        HitStop _hitStop;
        Vector3 _restPosition, _restScale, _axis;
        Quaternion _restRotation;
        float _angle, _velocity, _squash;

        void Awake()
        {
            _health = GetComponent<Health>();
            _hitStop = GetComponent<HitStop>();
            _restPosition = visual.localPosition;
            _restRotation = visual.localRotation;
            _restScale = visual.localScale;
        }

        void OnEnable() => _health.Damaged += OnDamaged;

        void OnDisable()
        {
            _health.Damaged -= OnDamaged;
            _angle = _velocity = _squash = 0f;
            visual.SetLocalPositionAndRotation(_restPosition, _restRotation);
            visual.localScale = _restScale;
        }

        void OnDamaged(DamageInfo info)
        {
            if (info.Attacker == null) return;
            Vector3 away = transform.position - info.Attacker.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.001f) away = transform.forward;
            // A blade drags the body along its path as well.
            Vector3 push = away.normalized + new Vector3(info.Cut.x, 0f, info.Cut.z);
            _axis = transform.InverseTransformDirection(Vector3.Cross(Vector3.up, push.normalized));
            _velocity += Mathf.Max(0.03f, info.HitStop) * bend;
            _squash = 1f;
        }

        void LateUpdate()
        {
            Vector3 position = _restPosition;
            if (_hitStop.IsFrozen)
            {
                Vector2 jitter = Random.insideUnitCircle * rattle;
                position += new Vector3(jitter.x, 0f, jitter.y);
            }
            else
            {
                float dt = Mathf.Min(Time.deltaTime, 1f / 30f); // Keeps the spring stable on slow frames.
                _velocity += (-Stiffness * _angle - Damping * _velocity) * dt;
                _angle = Mathf.Clamp(_angle + _velocity * dt, -maxBend, maxBend);
                _squash = Mathf.MoveTowards(_squash, 0f, 7f * dt);
            }

            visual.SetLocalPositionAndRotation(position, Quaternion.AngleAxis(_angle, _axis) * _restRotation);
            visual.localScale = Vector3.Scale(_restScale, new Vector3(1f + 0.12f * _squash, 1f - 0.12f * _squash, 1f + 0.12f * _squash));
        }
    }
}
