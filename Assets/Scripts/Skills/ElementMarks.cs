using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    public enum GunElement { Fire, Ice, Electric }

    /// <summary>
    /// Marks that special rounds leave on an enemy, circling it as small sparks until a headshot or the
    /// bombardment sets them off. Added to an enemy the first time it is marked.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public sealed class ElementMarks : MonoBehaviour
    {
        const float TurnSpeed = 110f, Radius = 0.62f, Height = 1.25f;

        static readonly List<ElementMarks> s_all = new List<ElementMarks>();

        readonly List<Transform> _sparks = new List<Transform>();
        float _expiresAt, _angle;
        Transform _view;

        public static IReadOnlyList<ElementMarks> All => s_all;
        public Health Health { get; private set; }
        public int Count => _sparks.Count;

        public static int CountOn(Health target) => target.TryGetComponent(out ElementMarks marks) ? marks.Count : 0;

        public static void Add(Health target, GameObject spark, int amount, int max, float lifetime)
        {
            if (target.IsDead) return;
            if (!target.TryGetComponent(out ElementMarks marks)) marks = target.gameObject.AddComponent<ElementMarks>();
            marks._expiresAt = Time.time + lifetime;
            for (int i = 0; i < amount && marks.Count < max; i++)
                marks._sparks.Add(Instantiate(spark, target.transform, false).transform);
            marks.LateUpdate();
        }

        /// <summary>Removes every mark and returns how many there were.</summary>
        public int Take()
        {
            int count = Count;
            foreach (Transform spark in _sparks)
                if (spark != null) Destroy(spark.gameObject);
            _sparks.Clear();
            return count;
        }

        void Awake() => Health = GetComponent<Health>();

        void OnEnable()
        {
            s_all.Add(this);
            Health.Died += Clear;
        }

        void OnDisable()
        {
            s_all.Remove(this);
            Health.Died -= Clear;
            Clear();
        }

        void Clear() => Take();

        void LateUpdate()
        {
            if (Count == 0) return;
            if (Time.time >= _expiresAt)
            {
                Clear();
                return;
            }

            if (_view == null && Camera.main != null) _view = Camera.main.transform;
            _angle += TurnSpeed * Time.deltaTime;
            for (int i = 0; i < _sparks.Count; i++)
            {
                float angle = _angle + i * 360f / _sparks.Count;
                Vector3 side = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * Radius;
                side.y = Height + Mathf.Sin((angle + i * 70f) * Mathf.Deg2Rad) * 0.16f;
                Vector3 position = transform.position + Vector3.Scale(side, transform.lossyScale);
                _sparks[i].SetPositionAndRotation(position, _view != null ? _view.rotation : Quaternion.identity);
            }
        }
    }
}
