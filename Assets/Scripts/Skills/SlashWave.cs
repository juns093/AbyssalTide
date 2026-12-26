using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>A cut that leaves the blade: flies straight on through everyone in its way and stops at walls.</summary>
    public sealed class SlashWave : MonoBehaviour
    {
        const float WallRadius = 0.15f;

        [Tooltip("Seconds the crescent takes to fade after it has stopped.")]
        [SerializeField] float fadeTime = 0.15f;

        readonly HashSet<Health> _struck = new HashSet<Health>();
        DamageInfo _hit;
        Vector3 _direction;
        float _speed, _left, _radius, _knockback;
        bool _flying;

        public void Fly(Vector3 direction, float range, float speed, float radius, float knockback, in DamageInfo hit)
        {
            _direction = direction;
            _left = range;
            _speed = speed;
            _radius = radius;
            _knockback = knockback;
            _hit = hit;
            _flying = true;
        }

        void Update()
        {
            if (!_flying) return;

            float step = Mathf.Min(_speed * Time.deltaTime, _left);
            if (step <= 0f) return;
            Vector3 from = transform.position;
            bool blocked = HitsWall(from, step);
            Vector3 to = from + _direction * step;
            DamageSystem.DealInCapsule(from, to, _radius, from - _direction, _knockback, _hit, _struck);

            transform.position = to;
            _left -= step;
            if (!blocked && _left > 0f) return;
            _flying = false;
            Destroy(gameObject, fadeTime);
        }

        bool HitsWall(Vector3 from, float step) =>
            AimQuery.SphereCast(new Ray(from, _direction), WallRadius, step, _hit.Attacker.transform, out _, ignoreCharacters: true);
    }
}
