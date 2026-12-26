using System;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Repeats a small hit on one target a few times. A new shock replaces the old one.</summary>
    public sealed class ShockOverTime : MonoBehaviour
    {
        Health _target;
        Func<bool> _hit;
        int _left;
        float _interval, _nextAt;

        public static void Begin(Health target, int hits, float interval, Func<bool> hit)
        {
            if (!target.TryGetComponent(out ShockOverTime shock)) shock = target.gameObject.AddComponent<ShockOverTime>();
            shock._target = target;
            shock._hit = hit;
            shock._left = hits;
            shock._interval = interval;
            shock._nextAt = Time.time + interval;
            shock.enabled = true;
        }

        void Update()
        {
            if (_left <= 0 || _target == null || _target.IsDead)
            {
                enabled = false;
                return;
            }
            if (Time.time < _nextAt) return;
            _nextAt += _interval;
            _left--;
            _hit();
        }
    }
}
