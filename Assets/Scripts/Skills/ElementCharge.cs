using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// The gunner's passive: basic shots of an element leave a charge on the enemy, growing with every hit.
    /// The next skill that hits it sets the charge off for extra damage. Shown as one glow in front of the body,
    /// apart from the marks that circle it. Added to an enemy the first time it is charged.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public sealed class ElementCharge : MonoBehaviour
    {
        const float Height = 1.15f, Forward = 0.45f, BaseSize = 1.1f, SizePerStack = 0.22f, Pulse = 9f;

        Health _health;
        Transform _glow, _view;
        float _expiresAt;

        public int Stacks { get; private set; }
        /// <summary>Index of the element the charge has, in the gunner's list.</summary>
        public int Element { get; private set; }

        /// <summary>Adds one stack. A shot of another element takes the charge over.</summary>
        public static void Add(Health target, int element, GameObject glow, int max, float lifetime)
        {
            if (target.IsDead) return;
            if (!target.TryGetComponent(out ElementCharge charge)) charge = target.gameObject.AddComponent<ElementCharge>();
            if (charge.Stacks > 0 && charge.Element != element) charge.Take();
            charge.Element = element;
            charge.Stacks = Mathf.Min(charge.Stacks + 1, max);
            charge._expiresAt = Time.time + lifetime;
            if (charge._glow == null && glow != null) charge._glow = Instantiate(glow, target.transform, false).transform;
            charge.LateUpdate();
        }

        /// <summary>Removes the charge and returns how many stacks it had.</summary>
        public int Take()
        {
            int stacks = Stacks;
            Stacks = 0;
            if (_glow != null) Destroy(_glow.gameObject);
            _glow = null;
            return stacks;
        }

        void Awake() => _health = GetComponent<Health>();
        void OnEnable() => _health.Died += Clear;

        void OnDisable()
        {
            _health.Died -= Clear;
            Clear();
        }

        void Clear() => Take();

        void LateUpdate()
        {
            if (Stacks == 0) return;
            if (Time.time >= _expiresAt)
            {
                Clear();
                return;
            }
            if (_glow == null) return;

            if (_view == null && Camera.main != null) _view = Camera.main.transform;
            Vector3 towardsView = _view != null ? _view.position - transform.position : transform.forward;
            towardsView.y = 0f;
            Vector3 scale = transform.lossyScale;
            Vector3 position = transform.position + Vector3.up * (Height * scale.y) + towardsView.normalized * (Forward * scale.x);
            float size = (BaseSize + SizePerStack * Stacks) * (1f + 0.08f * Mathf.Sin(Time.time * Pulse));
            _glow.SetPositionAndRotation(position, _view != null ? _view.rotation : Quaternion.identity);
            // The glow sits under the enemy, so undo its scale.
            _glow.localScale = new Vector3(size / scale.x, size / scale.y, size / scale.z);
        }
    }
}
