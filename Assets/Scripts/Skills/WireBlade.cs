using System;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// The short sword thrown on a wire. It flies straight, sticks in the first enemy it meets and stays there on
    /// its wire for a while, then is pulled back to the hand. A wall or the end of the wire sends it back at once.
    /// </summary>
    public sealed class WireBlade : MonoBehaviour
    {
        const float HitRadius = 0.35f, ReturnTime = 0.18f, WireWidth = 0.025f, Sag = 0.35f;
        const int WireJoints = 12;

        Health _owner;
        Transform _hand, _model;
        LineRenderer _wire;
        Vector3 _direction, _returnFrom;
        float _speed, _left, _returnTime = -1f, _letGoAt;
        DamageInfo _damage;
        Action<Health> _stuck;
        Action _back;

        /// <summary>The enemy it is stuck in, or null.</summary>
        public Health Target { get; private set; }

        /// <param name="model">The sword to show, blade along its Z axis with the grip at the origin.</param>
        /// <param name="hand">Where the wire starts, followed every frame.</param>
        /// <param name="hold">How long it stays in an enemy before coming back by itself.</param>
        /// <param name="stuck">Called once the blade is in an enemy.</param>
        /// <param name="back">Called when the blade is back in the hand and gone.</param>
        public static WireBlade Throw(GameObject model, Material wire, Transform hand, Vector3 from, Vector3 direction,
            float range, float speed, float hold, Health owner, DamageInfo damage, Action<Health> stuck, Action back)
        {
            var blade = new GameObject("Wire Blade").AddComponent<WireBlade>();
            blade.transform.SetPositionAndRotation(from, Quaternion.LookRotation(direction));
            if (model != null)
            {
                blade._model = Instantiate(model, blade.transform, false).transform;
                foreach (Collider collider in blade._model.GetComponentsInChildren<Collider>()) Destroy(collider);
            }
            blade._wire = blade.gameObject.AddComponent<LineRenderer>();
            blade._wire.sharedMaterial = wire;
            blade._wire.positionCount = WireJoints;
            blade._wire.widthMultiplier = WireWidth;
            blade._wire.numCapVertices = 1;
            blade._wire.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            blade._hand = hand;
            blade._direction = direction.normalized;
            blade._left = range;
            blade._speed = speed;
            blade._letGoAt = hold; // Counted from the moment it sticks.
            blade._owner = owner;
            blade._damage = damage;
            blade._stuck = stuck;
            blade._back = back;
            blade.DrawWire();
            return blade;
        }

        /// <summary>Stays in the enemy at least this much longer.</summary>
        public void Hold(float seconds) => _letGoAt = Mathf.Max(_letGoAt, Time.time + seconds);

        /// <summary>Pulls the blade back to the hand.</summary>
        public void Recall()
        {
            if (_returnTime >= 0f) return;
            transform.SetParent(null, true);
            Target = null;
            _returnFrom = transform.position;
            _returnTime = 0f;
        }

        void LateUpdate()
        {
            if (_hand == null || _owner == null || _owner.IsDead)
            {
                Destroy(gameObject);
                return;
            }
            if (_returnTime >= 0f) Return();
            else if (Target != null)
            {
                if (Target.IsDead || !Target.gameObject.activeInHierarchy || Time.time >= _letGoAt) Recall();
            }
            else Fly();
            if (this != null) DrawWire();
        }

        void Fly()
        {
            float step = Mathf.Min(_speed * Time.deltaTime, _left);
            _left -= step;
            Vector3 from = transform.position;
            foreach (RaycastHit hit in Physics.SphereCastAll(from, HitRadius, _direction, step, ~0, QueryTriggerInteraction.Ignore))
            {
                Health health = hit.collider.GetComponentInParent<Health>();
                if (health == _owner) continue;
                if (health == null)
                {
                    // Not through walls; whatever is right at the start is the thrower's own ship or ground.
                    if (hit.distance <= 0f) continue;
                    transform.position = from + _direction * hit.distance;
                    Recall();
                    return;
                }
                if (health.Team == _owner.Team || health.IsDead) continue;
                Stick(health, hit.distance > 0f ? from + _direction * hit.distance : hit.collider.ClosestPoint(from));
                return;
            }
            transform.position = from + _direction * step;
            if (_left <= 0f) Recall();
        }

        void Stick(Health target, Vector3 point)
        {
            Target = target;
            transform.position = point;
            transform.SetParent(target.transform, true);
            _letGoAt += Time.time;
            DamageSystem.Deal(target, _damage);
            _stuck?.Invoke(target);
        }

        void Return()
        {
            _returnTime += Time.deltaTime;
            float t = Mathf.Clamp01(_returnTime / ReturnTime);
            transform.position = Vector3.Lerp(_returnFrom, _hand.position, t * t);
            if (t < 1f) return;
            _back?.Invoke();
            Destroy(gameObject);
        }

        /// <summary>From the hand to the hilt, sagging a little while it is slack.</summary>
        void DrawWire()
        {
            Vector3 start = _hand.position, end = transform.position;
            float slack = Target != null ? 1f : 0.3f;
            float sag = Mathf.Min(Sag, Vector3.Distance(start, end) * 0.05f) * slack;
            for (int i = 0; i < WireJoints; i++)
            {
                float t = i / (WireJoints - 1f);
                _wire.SetPosition(i, Vector3.Lerp(start, end, t) + Vector3.down * (4f * sag * t * (1f - t)));
            }
        }
    }
}
