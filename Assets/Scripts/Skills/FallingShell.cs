using System;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>One shell of a bombardment: waits its turn, drops on its target and reports where it landed.</summary>
    public sealed class FallingShell : MonoBehaviour
    {
        static readonly Vector3 Approach = new Vector3(-3.5f, 15f, -5f);

        [Tooltip("Seconds from appearing in the sky to landing.")]
        [SerializeField] float fallTime = 0.3f;
        [Tooltip("Everything that is seen falling. Hidden until its turn.")]
        [SerializeField] GameObject shell;

        Transform _target;
        Vector3 _landing, _approach;
        Action<Vector3> _land;
        float _time;

        public void Drop(Transform target, Quaternion facing, float delay, Action<Vector3> land)
        {
            _target = target;
            _landing = AimQuery.GroundBelow(target.position);
            _approach = facing * Approach;
            _land = land;
            _time = -delay;
            shell.SetActive(false);
        }

        void Update()
        {
            if (_land == null) return;
            _time += Time.deltaTime;
            if (_time < 0f) return;

            if (_target != null) _landing = AimQuery.GroundBelow(_target.position);
            float left = Mathf.Max(0f, 1f - _time / fallTime);
            transform.SetPositionAndRotation(_landing + _approach * left, Quaternion.LookRotation(-_approach));
            shell.SetActive(true);
            if (left > 0f) return;

            Action<Vector3> land = _land;
            _land = null;
            land(_landing);
            Destroy(gameObject);
        }
    }
}
